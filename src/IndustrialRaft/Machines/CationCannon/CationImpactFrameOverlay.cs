using System;
using System.Collections.Generic;
using System.Globalization;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 调试面板专用的冲击帧单阶段预览模式（可将白闪、黑帧、白帧分开直接显示）。
    /// </summary>
    internal enum ImpactFramePreviewMode
    {
        None = 0,
        WhiteFlashPhase = 1, // 阶段1：极短白闪 + 命中点极细黑十字裂痕
        BlackPhase = 2,      // 阶段2：核心黑底白线 + 88根极细漫画集中线 + 锐利白光十字星芒
        WhitePhase = 3       // 阶段3：二次反相白底黑线 + 集中线外扩旋转 + RGB边缘色差
    }

    /// <summary>
    /// 专业二次元/漫画风 4 阶段冲击帧系统（挂载于 Camera.main）：
    /// 1. 实景高对比灰度化 + 径向缩放拉扯 + 硬边缘二值化（90%+ 纯黑/纯白，无柔和 Bloom）；
    /// 2. 原生屏幕分辨率 GL 矢量绘制 88 根外粗内极尖不对称漫画集中线 + 锐利十字星芒（零像素阶梯，锚定真实命中点）；
    /// 3. 110ms 极速突变 4 阶段序列：30ms 白闪黑裂痕 -> 45ms 黑底白线 -> 35ms 白底黑线+RGB色差 -> 切回彩色起爆；
    /// 4. 联动镜头 FOV 冲拳、高频微颤/低频重型震屏切换、音频抽真空 + 高频撕裂音 + 重低音轰鸣。
    /// </summary>
    internal class CationImpactFrameOverlay : MonoBehaviour
    {
        private struct SpeedLineSpec
        {
            public float Angle;
            public float InnerRadius;
            public float OuterHalfAngle;
            public bool AccentSplit;
        }

        private const int CaptureWidth = 640;
        private const int CaptureHeight = 360;
        private const int SpeedLineCount = 88;
        private const float LivePreviewInterval = 0.09f;

        private static SpeedLineSpec[] _speedLines;
        private static bool _fmodSoundsBuilt;
        private static FMOD.Sound _fireSound;
        private static FMOD.Sound _tearSound;
        private static FMOD.Sound _boomSound;

        private Camera _cam;
        private Material _glMat;
        private FMOD.Channel _tearChannel;
        private bool _hasTearChannel;

        public static float ConfiguredDuration = 0.44f; // 默认 440ms（110ms -> 220ms -> 440ms）

        private bool _active;
        private bool _captureRequested;
        private bool _hasCapturedFrame;
        private float _age;
        private float _duration = 0.44f;
        private Vector2 _impactUv = new Vector2(0.5f, 0.5f);
        private bool _hasWorldAnchor;
        private Vector3 _worldAnchorPos;

        // 阶段4（切回彩色后的重低音爆炸 + FOV回弹 + 低频重型震屏）
        private bool _postImpactActive;
        private float _postImpactAge;
        private const float PostImpactDuration = 0.58f;
        private bool _playBoomOnEnd = true;

        // 独立视角摇晃状态（供开火后坐力与落点/木筏爆炸冲击波调用，不依赖是否触发冲击帧）
        private bool _shakeActive;
        private float _shakeAge;
        private float _shakeDuration;
        private float _shakeIntensity;
        private float _shakeFrequency = 14f;

        // 镜头 FOV 冲拳与无漂移震屏缓存（OnPreCull 施加，OnPostRender 还原）
        private bool _cameraEffectApplied;
        private float _savedFov;
        private Vector3 _savedLocalPos;
        private Quaternion _savedLocalRot;

        // 音频抽真空状态（同时压低 Unity AudioListener 与 Raft 的 FMOD 主总线）
        private bool _audioDucked;
        private float _savedListenerVolume = 1f;
        private float _savedFmodMasterVolume = 1f;
        private bool _fmodDucked;

        // F8 调试面板预览控制
        private ImpactFramePreviewMode _previewMode = ImpactFramePreviewMode.None;
        private bool _previewLiveUpdate = true;
        private float _nextLiveCaptureTime;

        private bool _pendingDebugCrossExplosion;
        private Vector3 _pendingDebugExplosionPos;

        private RenderTexture _captureRT;
        private Texture2D _readTex;
        private Texture2D _whiteFlashTex; // 阶段1：纯白致盲底
        private Texture2D _blackPhaseTex; // 阶段2：黑底白线（径向拉扯二值化）
        private Texture2D _whitePhaseTex; // 阶段3：白底黑线（反相 + 极细RGB边缘色差）

        public static ImpactFramePreviewMode CurrentPreviewMode
        {
            get
            {
                Camera cam = Camera.main;
                if (cam == null) return ImpactFramePreviewMode.None;
                CationImpactFrameOverlay hook = cam.GetComponent<CationImpactFrameOverlay>();
                return hook != null ? hook._previewMode : ImpactFramePreviewMode.None;
            }
        }

        public static bool IsLivePreviewEnabled
        {
            get
            {
                Camera cam = Camera.main;
                if (cam == null) return true;
                CationImpactFrameOverlay hook = cam.GetComponent<CationImpactFrameOverlay>();
                return hook != null ? hook._previewLiveUpdate : true;
            }
        }

        private static CationImpactFrameOverlay EnsureHook()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                return null;
            }
            CationImpactFrameOverlay hook = cam.GetComponent<CationImpactFrameOverlay>();
            if (hook == null)
            {
                hook = cam.gameObject.AddComponent<CationImpactFrameOverlay>();
            }
            if (!hook.enabled)
            {
                hook.enabled = true;
            }
            hook._cam = cam;
            return hook;
        }

        private void SyncEnabledState()
        {
            bool needed = _active
                || _postImpactActive
                || _shakeActive
                || _previewMode != ImpactFramePreviewMode.None
                || _pendingDebugCrossExplosion;
            if (!needed && enabled)
            {
                if (_cameraEffectApplied && _cam != null)
                {
                    _cam.fieldOfView = _savedFov;
                    _cam.transform.localPosition = _savedLocalPos;
                    _cam.transform.localRotation = _savedLocalRot;
                    _cameraEffectApplied = false;
                }
                RestoreAudioVacuum();
                enabled = false;
            }
        }

        private static void EnsureSpeedLines()
        {
            if (_speedLines != null)
            {
                return;
            }

            _speedLines = new SpeedLineSpec[SpeedLineCount];
            System.Random rng = new System.Random(202607);
            float baseStep = (Mathf.PI * 2f) / SpeedLineCount;

            for (int i = 0; i < SpeedLineCount; i++)
            {
                // 不对称抖动角度 + 局部疏密聚簇，避免机械等距
                float jitter = ((float)rng.NextDouble() - 0.5f) * baseStep * 0.85f;
                float cluster = Mathf.Sin(i * 0.43f) * baseStep * 0.35f;
                float angle = i * baseStep + jitter + cluster;

                // 随机长短：部分尖针深刺至核心外缘(0.08)，部分停留在外圈(0.42)
                float rRoll = (float)rng.NextDouble();
                float innerR = rRoll < 0.28f
                    ? Mathf.Lerp(0.08f, 0.18f, (float)rng.NextDouble())
                    : Mathf.Lerp(0.19f, 0.44f, (float)rng.NextDouble());

                // 外粗内极尖（极细针状，混入少量略粗的视觉重音线）
                float wRoll = (float)rng.NextDouble();
                float outerHalfAng = wRoll < 0.18f
                    ? Mathf.Lerp(0.0085f, 0.0135f, (float)rng.NextDouble())
                    : Mathf.Lerp(0.0022f, 0.0068f, (float)rng.NextDouble());

                _speedLines[i] = new SpeedLineSpec
                {
                    Angle = angle,
                    InnerRadius = innerR,
                    OuterHalfAngle = outerHalfAng,
                    AccentSplit = (rng.NextDouble() < 0.26)
                };
            }
        }

        private static bool LoadEmbeddedWavToFmod(string resourceName, out FMOD.Sound sound)
        {
            sound = default(FMOD.Sound);
            try
            {
                byte[] wavBytes = AssetResourceLoader.ReadAllBytes(resourceName);
                if (wavBytes == null || wavBytes.Length == 0)
                {
                    Core.ModLog.Warning("[CationAudio] Missing audio asset: " + resourceName);
                    return false;
                }

                FMOD.CREATESOUNDEXINFO exInfo = new FMOD.CREATESOUNDEXINFO();
                exInfo.cbsize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(FMOD.CREATESOUNDEXINFO));
                exInfo.length = (uint)wavBytes.Length;

                FMOD.MODE mode = FMOD.MODE.OPENMEMORY
                    | FMOD.MODE.CREATESAMPLE
                    | FMOD.MODE._2D
                    | FMOD.MODE.LOOP_OFF;

                FMOD.RESULT res = FMODUnity.RuntimeManager.CoreSystem.createSound(wavBytes, mode, ref exInfo, out sound);
                if (res != FMOD.RESULT.OK)
                {
                    Core.ModLog.Warning("[CationAudio] FMOD createSound failed for " + resourceName + ": " + res);
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                Core.ModLog.Warning("[CationAudio] FMOD load exception for " + resourceName + ": " + ex.Message);
                return false;
            }
        }

        private static void EnsureAudioClips()
        {
            if (_fmodSoundsBuilt)
            {
                return;
            }

            bool okFire = LoadEmbeddedWavToFmod("IndustrialRaft.Assets.cation_fire.wav", out _fireSound);
            bool okTear = LoadEmbeddedWavToFmod("IndustrialRaft.Assets.cation_impact_tear.wav", out _tearSound);
            bool okBoom = LoadEmbeddedWavToFmod("IndustrialRaft.Assets.cation_explosion.wav", out _boomSound);
            _fmodSoundsBuilt = okFire && okTear && okBoom;
        }

        private const float CannonAudioMaxDistanceMeters = 100f;

        private static float EvaluateLinearAttenuation(Vector3 sourceWorldPos)
        {
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            Vector3 listenerPos;
            if (localPlayer != null)
            {
                listenerPos = localPlayer.transform.position;
            }
            else if (Camera.main != null)
            {
                listenerPos = Camera.main.transform.position;
            }
            else
            {
                return 0f;
            }

            float dist = Vector3.Distance(listenerPos, sourceWorldPos);
            return Mathf.Clamp01(1f - dist / CannonAudioMaxDistanceMeters);
        }

        public static void PlayFireSfx()
        {
            PlayFireSfxWithVolume(0.95f);
        }

        /// <summary>
        /// 在炮口世界坐标播放发射音效，100m 内按距离线性衰减，超过 100m 静音。
        /// </summary>
        public static void PlayFireSfxAtWorldPos(Vector3 sourceWorldPos)
        {
            float atten = EvaluateLinearAttenuation(sourceWorldPos);
            if (atten <= 0.001f) return;
            PlayFireSfxWithVolume(0.95f * atten);
        }

        private static void PlayFireSfxWithVolume(float volume)
        {
            EnsureAudioClips();
            if (!_fmodSoundsBuilt) return;
            try
            {
                FMOD.ChannelGroup masterCg;
                FMODUnity.RuntimeManager.CoreSystem.getMasterChannelGroup(out masterCg);
                FMOD.Channel ch;
                if (FMODUnity.RuntimeManager.CoreSystem.playSound(_fireSound, masterCg, false, out ch) == FMOD.RESULT.OK)
                {
                    ch.setVolume(Mathf.Clamp01(volume));
                }
            }
            catch
            {
            }
        }

        /// <summary>
        /// 在炮口世界坐标播放前置击穿/撕裂音效（发射前触发），100m 内按距离线性衰减，超过 100m 静音。
        /// </summary>
        public static void PlayTearSfxAtWorldPos(Vector3 sourceWorldPos)
        {
            float atten = EvaluateLinearAttenuation(sourceWorldPos);
            if (atten <= 0.001f) return;

            EnsureAudioClips();
            if (!_fmodSoundsBuilt) return;
            try
            {
                Camera cam = Camera.main;
                CationImpactFrameOverlay hook = cam != null ? cam.GetComponent<CationImpactFrameOverlay>() : null;
                if (hook != null)
                {
                    hook.StopTearSfx();
                }

                FMOD.ChannelGroup masterCg;
                FMODUnity.RuntimeManager.CoreSystem.getMasterChannelGroup(out masterCg);
                FMOD.Channel ch;
                if (FMODUnity.RuntimeManager.CoreSystem.playSound(_tearSound, masterCg, false, out ch) == FMOD.RESULT.OK)
                {
                    ch.setVolume(Mathf.Clamp01(0.95f * atten));
                    if (hook != null)
                    {
                        hook._tearChannel = ch;
                        hook._hasTearChannel = true;
                    }
                }
            }
            catch
            {
            }
        }

        public static void DebugPlayTearSfx()
        {
            EnsureAudioClips();
            if (!_fmodSoundsBuilt) return;
            try
            {
                FMOD.ChannelGroup masterCg;
                FMODUnity.RuntimeManager.CoreSystem.getMasterChannelGroup(out masterCg);
                FMOD.Channel ch;
                if (FMODUnity.RuntimeManager.CoreSystem.playSound(_tearSound, masterCg, false, out ch) == FMOD.RESULT.OK)
                {
                    ch.setVolume(0.92f);
                }
            }
            catch
            {
            }
        }

        public static void DebugPlayBoomSfx()
        {
            PlayExplosionSfx(1.0f);
        }

        /// <summary>
        /// 向本地玩家播放阳离子炮主爆炸重低音（不依赖是否触发冲击帧，确保所有玩家都能听见）。
        /// </summary>
        public static void PlayExplosionSfx(float volume = 1.0f)
        {
            EnsureAudioClips();
            if (!_fmodSoundsBuilt) return;
            try
            {
                Camera cam = Camera.main;
                if (cam != null)
                {
                    CationImpactFrameOverlay hook = cam.GetComponent<CationImpactFrameOverlay>();
                    if (hook != null)
                    {
                        hook.StopTearSfx();
                    }
                }

                FMOD.ChannelGroup masterCg;
                FMODUnity.RuntimeManager.CoreSystem.getMasterChannelGroup(out masterCg);
                FMOD.Channel ch;
                if (FMODUnity.RuntimeManager.CoreSystem.playSound(_boomSound, masterCg, false, out ch) == FMOD.RESULT.OK)
                {
                    ch.setVolume(Mathf.Clamp01(volume));
                }
            }
            catch
            {
            }
        }

        /// <summary>
        /// 触发无漂移摄像机视角摇晃（在 OnPreCull 叠加、OnPostRender 还原，不依赖冲击帧）。
        /// </summary>
        public static void TriggerCameraShake(float duration, float intensity, float frequency = 14f)
        {
            if (duration <= 0.01f || intensity <= 0.01f)
            {
                return;
            }

            CationImpactFrameOverlay hook = EnsureHook();
            if (hook == null)
            {
                return;
            }

            float currentEffective = 0f;
            if (hook._shakeActive && hook._shakeDuration > 0.001f)
            {
                float curP = Mathf.Clamp01(hook._shakeAge / hook._shakeDuration);
                currentEffective = hook._shakeIntensity * Mathf.Pow(1f - curP, 1.8f);
            }

            if (!hook._shakeActive || intensity >= currentEffective * 0.75f)
            {
                hook._shakeActive = true;
                hook._shakeAge = 0f;
                hook._shakeDuration = Mathf.Clamp(duration, 0.1f, 3.0f);
                hook._shakeIntensity = Mathf.Clamp(Mathf.Max(intensity, currentEffective), 0.05f, 2.0f);
                hook._shakeFrequency = Mathf.Clamp(frequency, 6f, 45f);
            }
        }

        private void PlayTearSfx()
        {
            EnsureAudioClips();
            if (!_fmodSoundsBuilt) return;
            try
            {
                StopTearSfx();
                FMOD.ChannelGroup masterCg;
                FMODUnity.RuntimeManager.CoreSystem.getMasterChannelGroup(out masterCg);
                FMOD.Channel ch;
                if (FMODUnity.RuntimeManager.CoreSystem.playSound(_tearSound, masterCg, false, out ch) == FMOD.RESULT.OK)
                {
                    ch.setVolume(0.95f);
                    _tearChannel = ch;
                    _hasTearChannel = true;
                }
            }
            catch
            {
            }
        }

        private void StopTearSfx()
        {
            if (!_hasTearChannel) return;
            try
            {
                _tearChannel.stop();
            }
            catch
            {
            }
            _hasTearChannel = false;
        }

        private void PlayBoomSfx()
        {
            EnsureAudioClips();
            if (!_fmodSoundsBuilt) return;
            try
            {
                StopTearSfx();
                FMOD.ChannelGroup masterCg;
                FMODUnity.RuntimeManager.CoreSystem.getMasterChannelGroup(out masterCg);
                FMOD.Channel ch;
                if (FMODUnity.RuntimeManager.CoreSystem.playSound(_boomSound, masterCg, false, out ch) == FMOD.RESULT.OK)
                {
                    ch.setVolume(1.0f);
                }
            }
            catch
            {
            }
        }

        private void EnsureGlMaterial()
        {
            if (_glMat == null)
            {
                Shader sh = Shader.Find("Hidden/Internal-Colored");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                _glMat = new Material(sh);
                _glMat.hideFlags = HideFlags.HideAndDontSave;
                _glMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _glMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _glMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                _glMat.SetInt("_ZWrite", 0);
                _glMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            }
        }

        private void BeginAudioVacuum()
        {
            if (!_audioDucked)
            {
                _savedListenerVolume = AudioListener.volume;
                _audioDucked = true;
            }
            AudioListener.volume = _savedListenerVolume * 0.04f;

            try
            {
                FMOD.Studio.Bus masterBus = FMODUnity.RuntimeManager.GetBus("bus:/");
                if (!_fmodDucked)
                {
                    float curVol;
                    if (masterBus.getVolume(out curVol) == FMOD.RESULT.OK)
                    {
                        _savedFmodMasterVolume = curVol;
                        _fmodDucked = true;
                    }
                }
                if (_fmodDucked)
                {
                    masterBus.setVolume(_savedFmodMasterVolume * 0.04f);
                }
            }
            catch
            {
            }
        }

        private void RestoreAudioVacuum()
        {
            if (_audioDucked)
            {
                AudioListener.volume = _savedListenerVolume;
                _audioDucked = false;
            }
            if (_fmodDucked)
            {
                try
                {
                    FMOD.Studio.Bus masterBus = FMODUnity.RuntimeManager.GetBus("bus:/");
                    masterBus.setVolume(_savedFmodMasterVolume);
                }
                catch
                {
                }
                _fmodDucked = false;
            }
        }

        public static void Trigger(Vector2 impactUv, float duration)
        {
            Trigger(impactUv, duration, Vector3.zero, false, true);
        }

        public static void Trigger(Vector2 impactUv, float duration, Vector3 worldAnchorPos, bool playBoomOnEnd = true)
        {
            Trigger(impactUv, duration, worldAnchorPos, true, playBoomOnEnd);
        }

        private static void Trigger(Vector2 impactUv, float duration, Vector3 worldAnchorPos, bool hasWorldAnchor, bool playBoomOnEnd)
        {
            CationImpactFrameOverlay hook = EnsureHook();
            if (hook == null)
            {
                return;
            }

            EnsureSpeedLines();
            EnsureAudioClips();

            hook._previewMode = ImpactFramePreviewMode.None;
            hook._pendingDebugCrossExplosion = false;
            hook._impactUv = new Vector2(Mathf.Clamp01(impactUv.x), Mathf.Clamp01(impactUv.y));
            hook._hasWorldAnchor = hasWorldAnchor;
            hook._worldAnchorPos = worldAnchorPos;
            hook._duration = Mathf.Clamp(duration, 0.08f, 1.00f);
            hook._age = 0f;
            hook._active = true;
            hook._postImpactActive = false;
            hook._postImpactAge = 0f;
            hook._playBoomOnEnd = playBoomOnEnd;
            hook._captureRequested = true;
            hook._hasCapturedFrame = false;

            // 音频抽真空（击穿/撕裂音效已前移至发射前按 100m 线性衰减播放）
            hook.BeginAudioVacuum();
        }

        public static void SetPreviewMode(ImpactFramePreviewMode mode, bool liveUpdate)
        {
            CationImpactFrameOverlay hook = EnsureHook();
            if (hook == null)
            {
                return;
            }

            EnsureSpeedLines();
            hook.RestoreAudioVacuum();
            hook._previewMode = mode;
            hook._previewLiveUpdate = liveUpdate;
            hook._active = false;
            hook._postImpactActive = false;
            hook._pendingDebugCrossExplosion = false;
            hook._hasWorldAnchor = false;
            hook._impactUv = new Vector2(0.5f, 0.5f);

            if (mode == ImpactFramePreviewMode.None)
            {
                hook._captureRequested = false;
                hook._hasCapturedFrame = false;
                hook.SyncEnabledState();
            }
            else
            {
                hook._captureRequested = true;
                hook._nextLiveCaptureTime = 0f;
            }
        }

        public static void SetLivePreview(bool liveUpdate)
        {
            CationImpactFrameOverlay hook = EnsureHook();
            if (hook == null)
            {
                return;
            }
            hook._previewLiveUpdate = liveUpdate;
            if (liveUpdate && hook._previewMode != ImpactFramePreviewMode.None)
            {
                hook._captureRequested = true;
                hook._nextLiveCaptureTime = 0f;
            }
        }

        public static void RecapturePreviewFrame()
        {
            CationImpactFrameOverlay hook = EnsureHook();
            if (hook == null || hook._previewMode == ImpactFramePreviewMode.None)
            {
                return;
            }
            hook._captureRequested = true;
        }

        public static void ClearPreview()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                return;
            }
            CationImpactFrameOverlay hook = cam.GetComponent<CationImpactFrameOverlay>();
            if (hook == null)
            {
                return;
            }
            hook.RestoreAudioVacuum();
            hook._previewMode = ImpactFramePreviewMode.None;
            hook._active = false;
            hook._postImpactActive = false;
            hook._shakeActive = false;
            hook._pendingDebugCrossExplosion = false;
            hook._captureRequested = false;
            hook._hasCapturedFrame = false;
            hook.SyncEnabledState();
        }

        private static Vector3 ResolveDebugExplosionTargetPos(Camera cam)
        {
            Vector3 flatFwd = cam.transform.forward;
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude < 0.001f)
            {
                flatFwd = Vector3.forward;
            }
            flatFwd.Normalize();

            RaycastHit hit;
            if (Physics.Raycast(cam.transform.position, cam.transform.forward, out hit, 180f, ~0, QueryTriggerInteraction.Ignore)
                && hit.distance >= 22f)
            {
                return hit.point;
            }

            // 开阔海面默认在前方 82m 海平面处引爆，可完整框住 152m 高的 EVA 巨型十字光柱全貌
            Vector3 seaPos = cam.transform.position + flatFwd * 82f;
            seaPos.y = 0f;
            return seaPos;
        }

        public static void DebugTriggerCrossExplosionOnly()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            Vector3 targetPos = ResolveDebugExplosionTargetPos(cam);
            GameObject expObj = new GameObject("IR_DebugEvaCrossExplosionOnly");
            CationEvaCrossExplosion exp = expObj.AddComponent<CationEvaCrossExplosion>();
            exp.Initialize(targetPos);

            PlayExplosionSfx(1.0f);
            TriggerCameraShake(0.88f, 0.90f, 14f);
        }

        public static void DebugTriggerImpactAndCrossExplosion()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            Vector3 targetPos = ResolveDebugExplosionTargetPos(cam);
            Vector3 vp = cam.WorldToViewportPoint(targetPos + Vector3.up * 24f);
            Vector2 uv = new Vector2(Mathf.Clamp01(vp.x), Mathf.Clamp01(vp.y));

            Trigger(uv, ConfiguredDuration, targetPos, true, true);
            CationImpactFrameOverlay hook = EnsureHook();
            if (hook != null)
            {
                hook._pendingDebugCrossExplosion = true;
                hook._pendingDebugExplosionPos = targetPos;
            }
        }

        private void EnsureBuffers()
        {
            if (_captureRT == null)
            {
                _captureRT = new RenderTexture(CaptureWidth, CaptureHeight, 0, RenderTextureFormat.ARGB32);
                _captureRT.filterMode = FilterMode.Bilinear;
                _captureRT.Create();
            }
            if (_readTex == null)
            {
                _readTex = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
            }
            if (_whiteFlashTex == null)
            {
                _whiteFlashTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                Color32 w = new Color32(255, 255, 255, 255);
                _whiteFlashTex.SetPixels32(new Color32[] { w, w, w, w });
                _whiteFlashTex.Apply(false);
            }
            if (_blackPhaseTex == null)
            {
                _blackPhaseTex = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
                _blackPhaseTex.filterMode = FilterMode.Bilinear;
                _blackPhaseTex.wrapMode = TextureWrapMode.Clamp;
            }
            if (_whitePhaseTex == null)
            {
                _whitePhaseTex = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
                _whitePhaseTex.filterMode = FilterMode.Bilinear;
                _whitePhaseTex.wrapMode = TextureWrapMode.Clamp;
            }
        }

        private void CaptureAndBinarize(RenderTexture src)
        {
            EnsureBuffers();
            Graphics.Blit(src, _captureRT);

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = _captureRT;
            _readTex.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0, false);
            RenderTexture.active = prev;

            Color32[] pixels = _readTex.GetPixels32();
            int w = CaptureWidth;
            int h = CaptureHeight;
            int len = w * h;

            // 1. 高对比度灰度提取
            byte[] lum = new byte[len];
            long lumSum = 0;
            for (int i = 0; i < len; i++)
            {
                Color32 c = pixels[i];
                int l = (77 * c.r + 150 * c.g + 29 * c.b) >> 8;
                lum[i] = (byte)l;
                lumSum += l;
            }

            // 2. 径向缩放拉扯（Radial Zoom Blur）：朝命中点 _impactUv 强烈拖拽场景轮廓
            byte[] radLum = new byte[len];
            float cxPx = _impactUv.x * (w - 1);
            float cyPx = _impactUv.y * (h - 1);

            for (int y = 0; y < h; y++)
            {
                float dy = y - cyPx;
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    float dx = x - cxPx;
                    // 越靠近边缘拉扯越剧烈，保留中心轮廓锐度
                    int x1 = Mathf.Clamp((int)(cxPx + dx * 0.965f), 0, w - 1);
                    int y1 = Mathf.Clamp((int)(cyPx + dy * 0.965f), 0, h - 1);
                    int x2 = Mathf.Clamp((int)(cxPx + dx * 0.920f), 0, w - 1);
                    int y2 = Mathf.Clamp((int)(cyPx + dy * 0.920f), 0, h - 1);
                    int x3 = Mathf.Clamp((int)(cxPx + dx * 0.865f), 0, w - 1);
                    int y3 = Mathf.Clamp((int)(cyPx + dy * 0.865f), 0, h - 1);

                    int acc = lum[row + x] * 4
                        + lum[y1 * w + x1] * 3
                        + lum[y2 * w + x2] * 2
                        + lum[y3 * w + x3];
                    radLum[row + x] = (byte)(acc / 10);
                }
            }

            int meanLum = len > 0 ? (int)(lumSum / len) : 128;
            int thresh = Mathf.Clamp((int)(meanLum * 1.02f), 62, 194);

            // 3. 硬阈值二值化 + Sobel 边缘强化（让木筏边缘、海平线、炮管和光束清晰利落）
            byte[] mask = new byte[len];
            for (int y = 0; y < h; y++)
            {
                int yUp = y > 0 ? y - 1 : 0;
                int yDn = y < h - 1 ? y + 1 : h - 1;
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int xL = x > 0 ? x - 1 : 0;
                    int xR = x < w - 1 ? x + 1 : w - 1;

                    int gx = radLum[row + xR] - radLum[row + xL];
                    int gy = radLum[yDn * w + x] - radLum[yUp * w + x];
                    int edge = Mathf.Abs(gx) + Mathf.Abs(gy);

                    bool isBright = radLum[row + x] >= thresh;
                    bool isSharpEdge = edge >= 30;
                    mask[row + x] = (byte)((isBright || isSharpEdge) ? 1 : 0);
                }
            }

            Color32 pureBlack = new Color32(0, 0, 0, 255);
            Color32 pureWhite = new Color32(255, 255, 255, 255);

            Color32[] blackFrame = new Color32[len];
            Color32[] whiteFrame = new Color32[len];

            for (int i = 0; i < len; i++)
            {
                byte m = mask[i];
                // 阶段2（核心正相二值化）：亮空黑海极端黑白块面
                blackFrame[i] = m != 0 ? pureWhite : pureBlack;
                // 阶段3（黑空亮海反相帧）：纯粹黑白反相，彻底关掉红青重影
                whiteFrame[i] = m != 0 ? pureBlack : pureWhite;
            }

            _blackPhaseTex.SetPixels32(blackFrame);
            _blackPhaseTex.Apply(false);
            _whitePhaseTex.SetPixels32(whiteFrame);
            _whitePhaseTex.Apply(false);
            _hasCapturedFrame = true;
        }

        private void Update()
        {
            if (_cam == null) _cam = GetComponent<Camera>();

            // 锚定真实命中点屏幕坐标
            if (_hasWorldAnchor && _cam != null && (_active || _postImpactActive))
            {
                Vector3 vp = _cam.WorldToViewportPoint(_worldAnchorPos);
                if (vp.z > 0.2f)
                {
                    _impactUv = new Vector2(Mathf.Clamp01(vp.x), Mathf.Clamp01(vp.y));
                }
            }

            if (_previewMode != ImpactFramePreviewMode.None)
            {
                if (_previewLiveUpdate && Time.unscaledTime >= _nextLiveCaptureTime)
                {
                    _nextLiveCaptureTime = Time.unscaledTime + LivePreviewInterval;
                    _captureRequested = true;
                }
                return;
            }

            if (_shakeActive)
            {
                _shakeAge += Time.unscaledDeltaTime;
                if (_shakeAge >= _shakeDuration)
                {
                    _shakeActive = false;
                }
            }

            if (_active)
            {
                _age += Time.unscaledDeltaTime;
                if (_age >= _duration)
                {
                    // 阶段4：立刻解除黑白滤镜、恢复环境音、按需轰出重低音爆炸 + 切换低频重型震屏
                    _active = false;
                    _hasCapturedFrame = false;
                    _captureRequested = false;
                    _postImpactActive = true;
                    _postImpactAge = 0f;

                    RestoreAudioVacuum();
                    if (_playBoomOnEnd)
                    {
                        PlayBoomSfx();
                    }
                    else
                    {
                        StopTearSfx();
                    }

                    if (_pendingDebugCrossExplosion)
                    {
                        _pendingDebugCrossExplosion = false;
                        GameObject expObj = new GameObject("IR_DebugEvaCrossExplosion");
                        CationEvaCrossExplosion exp = expObj.AddComponent<CationEvaCrossExplosion>();
                        exp.Initialize(_pendingDebugExplosionPos);
                    }
                }
            }
            else if (_postImpactActive)
            {
                _postImpactAge += Time.unscaledDeltaTime;
                if (_postImpactAge >= PostImpactDuration)
                {
                    _postImpactActive = false;
                    _hasWorldAnchor = false;
                }
            }

            SyncEnabledState();
        }

        private void OnPreCull()
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            if (_cam == null || (!_active && !_postImpactActive && !_shakeActive))
            {
                _cameraEffectApplied = false;
                return;
            }

            _savedFov = _cam.fieldOfView;
            _savedLocalPos = _cam.transform.localPosition;
            _savedLocalRot = _cam.transform.localRotation;
            _cameraEffectApplied = true;

            Vector3 totalPosOffset = Vector3.zero;
            Vector3 totalEulerOffset = Vector3.zero;

            if (_active)
            {
                // 冲击帧内：FOV 猛然骤缩(-11.5°) + 极高频小幅微颤
                float p = Mathf.Clamp01(_age / _duration);
                float punch = p < 0.25f ? (p / 0.25f) : 1f;
                _cam.fieldOfView = Mathf.Clamp(_savedFov - 11.5f * punch, 35f, 110f);

                float t = Time.unscaledTime * 68f;
                totalPosOffset += new Vector3(
                    Mathf.Sin(t * 1.13f) * 0.036f,
                    Mathf.Cos(t * 1.47f) * 0.036f,
                    0f);
                totalEulerOffset += new Vector3(
                    Mathf.Sin(t * 1.71f) * 0.55f,
                    Mathf.Cos(t * 1.29f) * 0.45f,
                    Mathf.Sin(t * 2.03f) * 0.65f);
            }
            else if (_postImpactActive)
            {
                // 切回彩色瞬间：FOV 先猛烈外扩回弹(+7.5°)再归位
                float p = Mathf.Clamp01(_postImpactAge / PostImpactDuration);
                float fovOffset;
                if (p < 0.12f)
                {
                    fovOffset = Mathf.Lerp(-8f, 7.5f, p / 0.12f);
                }
                else
                {
                    float rt = (p - 0.12f) / 0.88f;
                    fovOffset = 7.5f * Mathf.Pow(1f - rt, 2.2f);
                }
                _cam.fieldOfView = Mathf.Clamp(_savedFov + fovOffset, 35f, 115f);

                // 若没有外部更强的低频震屏接管，则保留默认冲击帧后重型震屏
                if (!_shakeActive)
                {
                    float decay = Mathf.Pow(1f - p, 2.0f);
                    float t = _postImpactAge * 14f;
                    totalPosOffset += new Vector3(
                        Mathf.Sin(t * 1.07f) * 0.26f * decay,
                        Mathf.Cos(t * 1.31f) * 0.28f * decay,
                        0f);
                    totalEulerOffset += new Vector3(
                        Mathf.Sin(t * 1.19f) * 2.1f * decay,
                        Mathf.Cos(t * 0.93f) * 1.5f * decay,
                        Mathf.Sin(t * 1.43f) * 2.3f * decay);
                }
            }

            if (_shakeActive && !_active)
            {
                float sp = Mathf.Clamp01(_shakeAge / Mathf.Max(0.01f, _shakeDuration));
                float decay = Mathf.Pow(1f - sp, 1.85f) * _shakeIntensity;
                float t = _shakeAge * _shakeFrequency;
                totalPosOffset += new Vector3(
                    Mathf.Sin(t * 1.07f) * 0.24f * decay,
                    Mathf.Cos(t * 1.31f) * 0.26f * decay,
                    0f);
                totalEulerOffset += new Vector3(
                    Mathf.Sin(t * 1.19f) * 2.2f * decay,
                    Mathf.Cos(t * 0.93f) * 1.6f * decay,
                    Mathf.Sin(t * 1.43f) * 2.4f * decay);
            }

            _cam.transform.localPosition = _savedLocalPos + totalPosOffset;
            _cam.transform.localRotation = _savedLocalRot * Quaternion.Euler(totalEulerOffset);
        }

        private void OnPostRender()
        {
            if (_cameraEffectApplied && _cam != null)
            {
                _cam.fieldOfView = _savedFov;
                _cam.transform.localPosition = _savedLocalPos;
                _cam.transform.localRotation = _savedLocalRot;
                _cameraEffectApplied = false;
            }
        }

        private void OnRenderImage(RenderTexture src, RenderTexture dest)
        {
            ImpactFramePreviewMode renderStage = ImpactFramePreviewMode.None;

            if (_previewMode != ImpactFramePreviewMode.None)
            {
                if (_captureRequested)
                {
                    _captureRequested = false;
                    CaptureAndBinarize(src);
                }
                if (_hasCapturedFrame)
                {
                    renderStage = _previewMode;
                }
            }
            else if (_active)
            {
                if (_captureRequested)
                {
                    _captureRequested = false;
                    CaptureAndBinarize(src);
                }
                if (_hasCapturedFrame)
                {
                    // 110ms 极速突变序列：0..27%(~30ms) 白闪黑裂痕 -> 27..68%(~45ms) 黑底白线 -> 68..100%(~35ms) 白底黑线+RGB色差
                    float p = Mathf.Clamp01(_age / _duration);
                    if (p < 0.27f) renderStage = ImpactFramePreviewMode.WhiteFlashPhase;
                    else if (p < 0.68f) renderStage = ImpactFramePreviewMode.BlackPhase;
                    else renderStage = ImpactFramePreviewMode.WhitePhase;
                }
            }

            if (renderStage == ImpactFramePreviewMode.None)
            {
                Graphics.Blit(src, dest);
                return;
            }

            if (renderStage == ImpactFramePreviewMode.WhiteFlashPhase)
            {
                Graphics.Blit(_whiteFlashTex, dest);
            }
            else if (renderStage == ImpactFramePreviewMode.BlackPhase)
            {
                Graphics.Blit(_blackPhaseTex, dest);
            }
            else
            {
                Graphics.Blit(_whitePhaseTex, dest);
            }

            DrawVectorOverlay(dest, renderStage);
        }

        private void DrawVectorOverlay(RenderTexture dest, ImpactFramePreviewMode stage)
        {
            EnsureSpeedLines();
            EnsureGlMaterial();
            if (_glMat == null)
            {
                return;
            }

            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 1.777f;
            float cx = _impactUv.x;
            float cy = _impactUv.y;

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = dest;
            GL.PushMatrix();
            GL.LoadOrtho();
            _glMat.SetPass(0);

            GL.Begin(GL.TRIANGLES);

            if (stage == ImpactFramePreviewMode.WhiteFlashPhase)
            {
                // 阶段1（~30ms 白闪）：整屏强白过曝，仅在命中点留下一道极细的黑色十字裂痕
                Color ink = Color.black;
                DrawSharpCrossFlare(cx, cy, aspect, 0.92f, 0.0048f, 0.64f, 0.0038f, ink);
            }
            else if (stage == ImpactFramePreviewMode.BlackPhase)
            {
                // 阶段2（~45ms 黑底白线）：88根极细尖刺白集中线向命中点疯狂汇聚 + 刺眼纯白十字星芒（含1帧极细猩红核心亮缝）
                DrawSpeedLines(cx, cy, aspect, 0f, 0f, Color.white, false);
                DrawSharpCrossFlare(cx, cy, aspect, 1.24f, 0.022f, 0.88f, 0.015f, Color.white);
                DrawSharpCrossFlare(cx, cy, aspect, 0.42f, 0.0042f, 0.28f, 0.0032f, new Color(0.95f, 0.09f, 0.14f, 1f));
            }
            else if (stage == ImpactFramePreviewMode.WhitePhase)
            {
                // 阶段3（黑空亮海反相帧）：关掉红青重影，使用与第2帧同款88根密而锐利的纯白针状集中线（外扩旋转制造突变）+ 收细的纯白十字星芒（无中心圆环）
                DrawSpeedLines(cx, cy, aspect, 0.26f, 0.08f, Color.white, false);
                DrawSharpCrossFlare(cx, cy, aspect, 1.24f, 0.011f, 0.86f, 0.0080f, Color.white);
            }

            GL.End();
            GL.PopMatrix();
            RenderTexture.active = prev;
        }

        private static void DrawSpeedLines(float cx, float cy, float aspect, float angleOffset, float radiusExpand, Color mainColor, bool withRgbSplit)
        {
            Color redSplit = new Color(0.95f, 0.10f, 0.15f, 0.90f);
            Color cyanSplit = new Color(0.08f, 0.90f, 1.00f, 0.90f);
            const float outerR = 1.85f;

            for (int i = 0; i < _speedLines.Length; i++)
            {
                SpeedLineSpec s = _speedLines[i];
                float ang = s.Angle + angleOffset;
                float rIn = s.InnerRadius + radiusExpand;
                float halfA = s.OuterHalfAngle;

                float tipX = cx + (Mathf.Cos(ang) * rIn) / aspect;
                float tipY = cy + Mathf.Sin(ang) * rIn;

                float outLX = cx + (Mathf.Cos(ang - halfA) * outerR) / aspect;
                float outLY = cy + Mathf.Sin(ang - halfA) * outerR;

                float outRX = cx + (Mathf.Cos(ang + halfA) * outerR) / aspect;
                float outRY = cy + Mathf.Sin(ang + halfA) * outerR;

                if (withRgbSplit && s.AccentSplit)
                {
                    float sx = 0.0055f;
                    float sy = 0.0035f;
                    EmitTri(tipX + sx, tipY + sy, outLX + sx, outLY + sy, outRX + sx, outRY + sy, redSplit);
                    EmitTri(tipX - sx, tipY - sy, outLX - sx, outLY - sy, outRX - sx, outRY - sy, cyanSplit);
                }

                EmitTri(tipX, tipY, outLX, outLY, outRX, outRY, mainColor);
            }
        }

        private static void DrawSharpCrossFlare(
            float cx, float cy, float aspect,
            float vertHalfLen, float vertHalfWidth,
            float horizHalfLen, float horizHalfWidth,
            Color color)
        {
            float vw = vertHalfWidth / aspect;
            float hl = horizHalfLen / aspect;

            // 垂直极端尖锐菱形光柱（4个尖刺三角形组成零锯齿锐利星芒）
            EmitTri(cx, cy + vertHalfLen, cx - vw, cy, cx + vw, cy, color);
            EmitTri(cx, cy - vertHalfLen, cx + vw, cy, cx - vw, cy, color);

            // 水平极端尖锐菱形光翼
            EmitTri(cx - hl, cy, cx, cy + horizHalfWidth, cx, cy - horizHalfWidth, color);
            EmitTri(cx + hl, cy, cx, cy - horizHalfWidth, cx, cy + horizHalfWidth, color);

            // 两条更短更细的斜向副星芒（长度仅为横臂 14%、宽度 22%，突出主十字锋利度且不在中心形成圆环）
            float diagL = horizHalfLen * 0.14f;
            float diagW = horizHalfWidth * 0.22f;
            DrawAngledNeedleDiamond(cx, cy, aspect, 0.785398f, diagL, diagW, color);
            DrawAngledNeedleDiamond(cx, cy, aspect, -0.785398f, diagL, diagW, color);
        }

        private static void DrawAngledNeedleDiamond(float cx, float cy, float aspect, float angle, float halfLen, float halfWidth, Color color)
        {
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);
            float lx = (cos * halfLen) / aspect;
            float ly = sin * halfLen;
            float wx = (-sin * halfWidth) / aspect;
            float wy = cos * halfWidth;

            EmitTri(cx + lx, cy + ly, cx - wx, cy - wy, cx + wx, cy + wy, color);
            EmitTri(cx - lx, cy - ly, cx + wx, cy + wy, cx - wx, cy - wy, color);
        }

        private static void EmitTri(float x0, float y0, float x1, float y1, float x2, float y2, Color color)
        {
            GL.Color(color);
            GL.Vertex3(x0, y0, 0f);
            GL.Vertex3(x1, y1, 0f);
            GL.Vertex3(x2, y2, 0f);
        }

        private void OnDisable()
        {
            StopTearSfx();
            RestoreAudioVacuum();
            if (_cameraEffectApplied && _cam != null)
            {
                _cam.fieldOfView = _savedFov;
                _cam.transform.localPosition = _savedLocalPos;
                _cam.transform.localRotation = _savedLocalRot;
                _cameraEffectApplied = false;
            }
        }

        private void OnDestroy()
        {
            StopTearSfx();
            RestoreAudioVacuum();
            if (_captureRT != null) { _captureRT.Release(); Destroy(_captureRT); _captureRT = null; }
            if (_readTex != null) { Destroy(_readTex); _readTex = null; }
            if (_whiteFlashTex != null) { Destroy(_whiteFlashTex); _whiteFlashTex = null; }
            if (_blackPhaseTex != null) { Destroy(_blackPhaseTex); _blackPhaseTex = null; }
            if (_whitePhaseTex != null) { Destroy(_whitePhaseTex); _whitePhaseTex = null; }
            if (_glMat != null) { Destroy(_glMat); _glMat = null; }
        }
    }
}
