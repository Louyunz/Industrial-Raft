using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using FMOD;
using FMOD.Studio;
using FMODUnity;
using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Utils
{
    /// <summary>
    /// 基于 Raft 原生 FMOD CoreSystem 的 3D 空间电动引擎音效控制器：
    /// 1. 直接从 DLL 嵌入资源加载 3 段物理合成 WAV（启动 5.6s / 零间断循环 4.0s / 停机 4.8s），不依赖 Unity Audio；
    /// 2. 采用 FMOD MODE.LOOP_NORMAL 实现采样级严格零间断循环；
    /// 3. 启动→运行（0.45s）与运行→停机（0.095s）均使用等功率 cos/sin 交叉淡化，停机按 E 后 110ms 立即触发高压接触器脱扣；
    /// 4. 自动读取游戏内 vca:/master 与 vca:/sfx 音量滑块并跟随引擎大明轮中心进行 3D 空间衰减定位。
    /// </summary>
    public class ElectricEngineAudio : MonoBehaviour
    {
        private const string ResStart = "IndustrialRaft.Assets.electric_engine_start.wav";
        private const string ResLoop  = "IndustrialRaft.Assets.electric_engine_loop.wav";
        private const string ResStop  = "IndustrialRaft.Assets.electric_engine_stop.wav";

        private const float BaseVolume = 0.78f;
        private const float MinDistance = 3.5f;
        private const float MaxDistance = 32.0f;
        private const float StartToLoopTriggerSec = 5.10f;
        private const float StartToLoopXfadeSec = 0.45f;
        private const float StopXfadeSec = 0.095f;

        private static bool _soundsLoaded;
        private static bool _soundsFailed;
        private static Sound _soundStart;
        private static Sound _soundLoop;
        private static Sound _soundStop;

        private static bool _vcasInitialized;
        private static VCA _vcaMaster;
        private static VCA _vcaSfx;

        private enum AudioPhase
        {
            Idle,
            Starting,
            XfadeToLoop,
            Running,
            XfadeToStop,
            Stopping
        }

        private AudioPhase _phase = AudioPhase.Idle;
        private Channel _chStart;
        private Channel _chLoop;
        private Channel _chStop;

        private float _phaseTimer;
        private float _loopFadeInTimer = -1f;
        private bool _lastRunning;
        private bool _hasInitializedState;
        private Vector3 _localCenterOffset = new Vector3(1.5f, 0f, 0f);

        public void Configure(Vector3 centerLocalOffset)
        {
            _localCenterOffset = centerLocalOffset;
        }

        /// <summary>
        /// 同步引擎运行状态；若为存档加载首次同步且已处于运行态，直接平滑淡入循环音而不重播启动继电器。
        /// </summary>
        public void SetRunningState(bool isRunning, bool immediateOnLoad)
        {
            if (!EnsureSoundsLoaded())
            {
                return;
            }

            if (!_hasInitializedState)
            {
                _hasInitializedState = true;
                _lastRunning = isRunning;
                if (isRunning && immediateOnLoad)
                {
                    StartLoopDirectly();
                }
                else if (isRunning)
                {
                    BeginStartup();
                }
                return;
            }

            if (isRunning == _lastRunning)
            {
                return;
            }
            _lastRunning = isRunning;

            if (isRunning)
            {
                BeginStartup();
            }
            else
            {
                BeginShutdown();
            }
        }

        private void BeginStartup()
        {
            StopChannel(ref _chStart);
            StopChannel(ref _chLoop);
            StopChannel(ref _chStop);
            _loopFadeInTimer = -1f;

            if (PlaySound3D(_soundStart, 1f, out _chStart))
            {
                _phase = AudioPhase.Starting;
                _phaseTimer = 0f;
            }
            else
            {
                _phase = AudioPhase.Idle;
            }
        }

        private void StartLoopDirectly()
        {
            StopChannel(ref _chStart);
            StopChannel(ref _chLoop);
            StopChannel(ref _chStop);

            if (PlaySound3D(_soundLoop, 0.01f, out _chLoop))
            {
                _phase = AudioPhase.Running;
                _phaseTimer = 0f;
                _loopFadeInTimer = 0f;
            }
            else
            {
                _phase = AudioPhase.Idle;
            }
        }

        private void BeginShutdown()
        {
            StopChannel(ref _chStop);
            _loopFadeInTimer = -1f;

            // 若当前正在播放启动或运行音轨，则使用 95ms 等功率交叉淡化切入停机轨（110ms 处继电器脱扣）
            bool hasActive = IsChannelPlaying(_chLoop) || IsChannelPlaying(_chStart);
            if (PlaySound3D(_soundStop, hasActive ? 0f : 1f, out _chStop))
            {
                _phase = hasActive ? AudioPhase.XfadeToStop : AudioPhase.Stopping;
                _phaseTimer = 0f;
            }
            else
            {
                StopAllChannels();
                _phase = AudioPhase.Idle;
            }
        }

        private void Update()
        {
            if (_phase == AudioPhase.Idle)
            {
                return;
            }

            float dt = Time.deltaTime;
            float masterGain = GetEffectiveGain();
            Vector3 worldPos = transform.TransformPoint(_localCenterOffset);
            UpdateChannel3D(_chStart, worldPos);
            UpdateChannel3D(_chLoop, worldPos);
            UpdateChannel3D(_chStop, worldPos);

            switch (_phase)
            {
                case AudioPhase.Starting:
                    _phaseTimer += dt;
                    SetChannelVolume(_chStart, masterGain);
                    if (_phaseTimer >= StartToLoopTriggerSec)
                    {
                        if (PlaySound3D(_soundLoop, 0f, out _chLoop))
                        {
                            _phase = AudioPhase.XfadeToLoop;
                            _phaseTimer = 0f;
                        }
                        else
                        {
                            _phase = AudioPhase.Idle;
                        }
                    }
                    else if (!IsChannelPlaying(_chStart))
                    {
                        if (PlaySound3D(_soundLoop, 1f, out _chLoop))
                        {
                            _phase = AudioPhase.Running;
                            _phaseTimer = 0f;
                        }
                        else
                        {
                            _phase = AudioPhase.Idle;
                        }
                    }
                    break;

                case AudioPhase.XfadeToLoop:
                    _phaseTimer += dt;
                    float p1 = Mathf.Clamp01(_phaseTimer / StartToLoopXfadeSec);
                    float a1 = p1 * Mathf.PI * 0.5f;
                    SetChannelVolume(_chStart, Mathf.Cos(a1) * masterGain);
                    SetChannelVolume(_chLoop, Mathf.Sin(a1) * masterGain);
                    if (p1 >= 1f)
                    {
                        StopChannel(ref _chStart);
                        _phase = AudioPhase.Running;
                        _phaseTimer = 0f;
                    }
                    break;

                case AudioPhase.Running:
                    if (_loopFadeInTimer >= 0f)
                    {
                        _loopFadeInTimer += dt;
                        float fp = Mathf.Clamp01(_loopFadeInTimer / 0.6f);
                        SetChannelVolume(_chLoop, fp * masterGain);
                        if (fp >= 1f)
                        {
                            _loopFadeInTimer = -1f;
                        }
                    }
                    else
                    {
                        SetChannelVolume(_chLoop, masterGain);
                    }
                    if (!IsChannelPlaying(_chLoop))
                    {
                        PlaySound3D(_soundLoop, 1f, out _chLoop);
                    }
                    break;

                case AudioPhase.XfadeToStop:
                    _phaseTimer += dt;
                    float p2 = Mathf.Clamp01(_phaseTimer / StopXfadeSec);
                    float a2 = p2 * Mathf.PI * 0.5f;
                    float fadeOut = Mathf.Cos(a2) * masterGain;
                    float fadeIn = Mathf.Sin(a2) * masterGain;
                    SetChannelVolume(_chStart, fadeOut);
                    SetChannelVolume(_chLoop, fadeOut);
                    SetChannelVolume(_chStop, fadeIn);
                    if (p2 >= 1f)
                    {
                        StopChannel(ref _chStart);
                        StopChannel(ref _chLoop);
                        _phase = AudioPhase.Stopping;
                        _phaseTimer = 0f;
                    }
                    break;

                case AudioPhase.Stopping:
                    SetChannelVolume(_chStop, masterGain);
                    if (!IsChannelPlaying(_chStop))
                    {
                        StopChannel(ref _chStop);
                        _phase = AudioPhase.Idle;
                    }
                    break;
            }
        }

        private void OnDisable()
        {
            StopAllChannels();
            _phase = AudioPhase.Idle;
        }

        private void OnDestroy()
        {
            StopAllChannels();
            _phase = AudioPhase.Idle;
        }

        private void StopAllChannels()
        {
            StopChannel(ref _chStart);
            StopChannel(ref _chLoop);
            StopChannel(ref _chStop);
        }

        private bool PlaySound3D(Sound sound, float normalizedVol, out Channel channel)
        {
            channel = default(Channel);
            if (!sound.hasHandle())
            {
                return false;
            }

            try
            {
                FMOD.System core = RuntimeManager.CoreSystem;
                ChannelGroup group = default(ChannelGroup);
                RESULT res = core.playSound(sound, group, true, out channel);
                if (res != RESULT.OK || !channel.hasHandle())
                {
                    return false;
                }

                Vector3 worldPos = transform.TransformPoint(_localCenterOffset);
                UpdateChannel3D(channel, worldPos);
                channel.set3DMinMaxDistance(MinDistance, MaxDistance);
                channel.setVolume(Mathf.Clamp01(normalizedVol) * GetEffectiveGain());
                channel.setPaused(false);
                return true;
            }
            catch (Exception ex)
            {
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogWarning("[IndustrialRaft] FMOD PlaySound3D failed: " + ex.Message);
                }
                return false;
            }
        }

        private static void UpdateChannel3D(Channel ch, Vector3 pos)
        {
            if (!ch.hasHandle())
            {
                return;
            }
            VECTOR p = new VECTOR { x = pos.x, y = pos.y, z = pos.z };
            VECTOR v = new VECTOR { x = 0f, y = 0f, z = 0f };
            ch.set3DAttributes(ref p, ref v);
        }

        private static void SetChannelVolume(Channel ch, float vol)
        {
            if (ch.hasHandle())
            {
                ch.setVolume(Mathf.Clamp01(vol));
            }
        }

        private static bool IsChannelPlaying(Channel ch)
        {
            if (!ch.hasHandle())
            {
                return false;
            }
            bool playing;
            return ch.isPlaying(out playing) == RESULT.OK && playing;
        }

        private static void StopChannel(ref Channel ch)
        {
            if (ch.hasHandle())
            {
                ch.stop();
                ch = default(Channel);
            }
        }

        private static float GetEffectiveGain()
        {
            float master = 1f;
            float sfx = 1f;
            try
            {
                if (!_vcasInitialized)
                {
                    _vcasInitialized = true;
                    _vcaMaster = RuntimeManager.GetVCA("vca:/master");
                    _vcaSfx = RuntimeManager.GetVCA("vca:/sfx");
                }
                if (_vcaMaster.isValid())
                {
                    float m;
                    if (_vcaMaster.getVolume(out m) == RESULT.OK)
                    {
                        master = m;
                    }
                }
                if (_vcaSfx.isValid())
                {
                    float s;
                    if (_vcaSfx.getVolume(out s) == RESULT.OK)
                    {
                        sfx = s;
                    }
                }
            }
            catch
            {
                // Ignore VCA query errors during scene transitions
            }
            return BaseVolume * Mathf.Clamp01(master) * Mathf.Clamp01(sfx);
        }

        private static bool EnsureSoundsLoaded()
        {
            if (_soundsLoaded)
            {
                return true;
            }
            if (_soundsFailed)
            {
                return false;
            }

            try
            {
                FMOD.System core = RuntimeManager.CoreSystem;
                if (!core.hasHandle())
                {
                    return false;
                }

                MODE oneShotMode = MODE.OPENMEMORY | MODE._3D | MODE.CREATESAMPLE | MODE._3D_INVERSEROLLOFF | MODE.LOOP_OFF;
                MODE loopMode = MODE.OPENMEMORY | MODE._3D | MODE.CREATESAMPLE | MODE._3D_INVERSEROLLOFF | MODE.LOOP_NORMAL;

                bool ok1 = CreateEmbeddedSound(core, ResStart, oneShotMode, out _soundStart);
                bool ok2 = CreateEmbeddedSound(core, ResLoop, loopMode, out _soundLoop);
                bool ok3 = CreateEmbeddedSound(core, ResStop, oneShotMode, out _soundStop);

                if (ok1 && ok2 && ok3)
                {
                    _soundsLoaded = true;
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Loaded 3 FMOD 3D electric engine WAV sounds from assembly resources.");
                    }
                    return true;
                }

                _soundsFailed = true;
                return false;
            }
            catch (Exception ex)
            {
                _soundsFailed = true;
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogError("[IndustrialRaft] Failed to initialize FMOD engine sounds: " + ex);
                }
                return false;
            }
        }

        private static bool CreateEmbeddedSound(FMOD.System core, string resourceName, MODE mode, out Sound sound)
        {
            sound = default(Sound);
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                {
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogError("[IndustrialRaft] Missing embedded audio resource: " + resourceName);
                    }
                    return false;
                }

                byte[] bytes = new byte[stream.Length];
                int read = 0;
                while (read < bytes.Length)
                {
                    int n = stream.Read(bytes, read, bytes.Length - read);
                    if (n <= 0) break;
                    read += n;
                }

                CREATESOUNDEXINFO exinfo = new CREATESOUNDEXINFO();
                exinfo.cbsize = Marshal.SizeOf(typeof(CREATESOUNDEXINFO));
                exinfo.length = (uint)bytes.Length;

                RESULT res = core.createSound(bytes, mode, ref exinfo, out sound);
                if (res != RESULT.OK || !sound.hasHandle())
                {
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogError("[IndustrialRaft] FMOD createSound failed for " + resourceName + ": " + res);
                    }
                    return false;
                }

                sound.set3DMinMaxDistance(MinDistance, MaxDistance);
                return true;
            }
        }
    }
}
