using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using FMOD;
using FMOD.Studio;
using FMODUnity;
using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Utils
{
    /// <summary>
    /// 通用 FMOD CoreSystem 3D 音频库与多实例防听觉疲劳管理器：
    /// 1. 按文件名懒加载并缓存 48 kHz Mono WAV（外置 Assets 优先，内嵌资源兜底）；
    /// 2. 自动读取 Raft 游戏内 vca:/master 与 vca:/sfx 音量滑块；
    /// 3. 为循环声源提供随机起始相位偏移（setPosition）、实例级 ±2% 微音高偏移（防梳状滤波）
    ///    以及同类建筑最近 N 路并发声道上限（防工业区听觉轰炸）。
    /// </summary>
    public static class IndustrialFmodAudio
    {
        private static readonly Dictionary<string, Sound> SoundCache = new Dictionary<string, Sound>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> FailedClips = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static bool _vcasInitialized;
        private static VCA _vcaMaster;
        private static VCA _vcaSfx;

        public static float GetVcaGain()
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
                // Ignore transient VCA query errors during scene transitions
            }
            return Mathf.Clamp01(master) * Mathf.Clamp01(sfx);
        }

        public static bool TryGetOrLoadSound(string clipName, bool isLoop, out Sound sound)
        {
            sound = default(Sound);
            if (string.IsNullOrEmpty(clipName))
            {
                return false;
            }

            string cacheKey = (isLoop ? "L:" : "O:") + clipName;
            if (SoundCache.TryGetValue(cacheKey, out sound) && sound.hasHandle())
            {
                return true;
            }
            if (FailedClips.Contains(cacheKey))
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

                string resourceName = clipName.StartsWith(AssetResourceLoader.ResourcePrefix, StringComparison.OrdinalIgnoreCase)
                    ? clipName
                    : AssetResourceLoader.ResourcePrefix + clipName;

                byte[] bytes = AssetResourceLoader.ReadAllBytes(resourceName);
                if (bytes == null || bytes.Length == 0)
                {
                    FailedClips.Add(cacheKey);
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogWarning("[IndustrialRaft] Missing audio asset: " + resourceName);
                    }
                    return false;
                }

                MODE mode = MODE.OPENMEMORY | MODE._3D | MODE.CREATESAMPLE | MODE._3D_INVERSEROLLOFF
                    | (isLoop ? MODE.LOOP_NORMAL : MODE.LOOP_OFF);

                CREATESOUNDEXINFO exinfo = new CREATESOUNDEXINFO();
                exinfo.cbsize = Marshal.SizeOf(typeof(CREATESOUNDEXINFO));
                exinfo.length = (uint)bytes.Length;

                RESULT res = core.createSound(bytes, mode, ref exinfo, out sound);
                if (res != RESULT.OK || !sound.hasHandle())
                {
                    FailedClips.Add(cacheKey);
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogWarning("[IndustrialRaft] FMOD createSound failed for " + clipName + ": " + res);
                    }
                    return false;
                }

                SoundCache[cacheKey] = sound;
                return true;
            }
            catch (Exception ex)
            {
                FailedClips.Add(cacheKey);
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogWarning("[IndustrialRaft] FMOD load exception for " + clipName + ": " + ex.Message);
                }
                return false;
            }
        }

        public static bool PlayOneShot3D(
            string clipName,
            Vector3 worldPos,
            float volume = 0.75f,
            float minDistance = 2.0f,
            float maxDistance = 22.0f,
            float pitchJitter = 0.03f)
        {
            Sound sound;
            if (!TryGetOrLoadSound(clipName, false, out sound))
            {
                return false;
            }

            try
            {
                FMOD.System core = RuntimeManager.CoreSystem;
                ChannelGroup group = default(ChannelGroup);
                Channel ch;
                RESULT res = core.playSound(sound, group, true, out ch);
                if (res != RESULT.OK || !ch.hasHandle())
                {
                    return false;
                }

                VECTOR p = new VECTOR { x = worldPos.x, y = worldPos.y, z = worldPos.z };
                VECTOR v = new VECTOR { x = 0f, y = 0f, z = 0f };
                ch.set3DAttributes(ref p, ref v);
                ch.set3DMinMaxDistance(Mathf.Max(0.2f, minDistance), Mathf.Max(minDistance + 1f, maxDistance));
                ch.setVolume(Mathf.Clamp01(volume) * GetVcaGain());
                if (pitchJitter > 0.0001f)
                {
                    ch.setPitch(1f + UnityEngine.Random.Range(-pitchJitter, pitchJitter));
                }
                ch.setPaused(false);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// 挂载于工业建筑上的通用 3D 循环 + 启停过渡 + 随机瞬态叠加音频组件：
    /// 支持同类建筑最近 N 路并发上限、随机初始相位、实例微音高偏移与平滑淡入淡出。
    /// </summary>
    public sealed class MachineLoopAudio : MonoBehaviour
    {
        private static readonly Dictionary<string, List<MachineLoopAudio>> VoiceGroups =
            new Dictionary<string, List<MachineLoopAudio>>(StringComparer.OrdinalIgnoreCase);

        private string _loopClipName;
        private string _startClipName;
        private string _stopClipName;
        private string _voiceGroup = "DEFAULT";
        private int _maxVoices = 4;
        private float _baseVolume = 0.65f;
        private float _minDistance = 2.0f;
        private float _maxDistance = 20.0f;
        private float _pitchMultiplier = 1.0f;

        private string[] _stochasticClips;
        private float _stochasticMinInterval = 1.5f;
        private float _stochasticMaxInterval = 4.0f;
        private float _stochasticVolume = 0.65f;
        private float _stochasticTimer;

        private float _instancePitchOffset;
        private bool _hasInitialized;
        private bool _targetActive;
        private float _currentFade;
        private float _voiceCapCheckTimer;
        private bool _allowedByVoiceCap = true;

        private Channel _loopChannel;
        private Sound _loopSound;

        private void Awake()
        {
            // 实例级固定微音高偏移 (±2.2%)，多机并发时彻底消除梳状滤波
            _instancePitchOffset = 1f + UnityEngine.Random.Range(-0.022f, 0.022f);
        }

        public void SyncState(
            string loopClipName,
            bool isActive,
            bool immediateOnLoad,
            string voiceGroup,
            int maxVoices,
            float volume,
            float minDistance,
            float maxDistance,
            float pitchMultiplier,
            string startClipName,
            string stopClipName,
            string[] stochasticClips,
            float stochasticMinInterval,
            float stochasticMaxInterval,
            float stochasticVolume)
        {
            string prevGroup = _voiceGroup;
            _loopClipName = loopClipName;
            _voiceGroup = string.IsNullOrEmpty(voiceGroup) ? "DEFAULT" : voiceGroup;
            _maxVoices = Mathf.Max(1, maxVoices);
            _baseVolume = Mathf.Clamp01(volume);
            _minDistance = Mathf.Max(0.2f, minDistance);
            _maxDistance = Mathf.Max(_minDistance + 1f, maxDistance);
            _pitchMultiplier = Mathf.Clamp(pitchMultiplier, 0.5f, 2.0f);
            _startClipName = startClipName;
            _stopClipName = stopClipName;
            _stochasticClips = stochasticClips;
            _stochasticMinInterval = Mathf.Max(0.3f, stochasticMinInterval);
            _stochasticMaxInterval = Mathf.Max(_stochasticMinInterval + 0.1f, stochasticMaxInterval);
            _stochasticVolume = Mathf.Clamp01(stochasticVolume);

            if (!string.Equals(prevGroup, _voiceGroup, StringComparison.OrdinalIgnoreCase))
            {
                UnregisterFromGroup(prevGroup);
            }
            RegisterToGroup(_voiceGroup);

            if (!_hasInitialized)
            {
                _hasInitialized = true;
                _targetActive = isActive;
                if (isActive && !immediateOnLoad && !string.IsNullOrEmpty(_startClipName))
                {
                    IndustrialFmodAudio.PlayOneShot3D(_startClipName, transform.position, _baseVolume * 1.05f, _minDistance, _maxDistance, 0.02f);
                }
                if (isActive)
                {
                    ResetStochasticTimer();
                }
                return;
            }

            if (isActive != _targetActive)
            {
                _targetActive = isActive;
                if (isActive)
                {
                    if (!string.IsNullOrEmpty(_startClipName))
                    {
                        IndustrialFmodAudio.PlayOneShot3D(_startClipName, transform.position, _baseVolume * 1.05f, _minDistance, _maxDistance, 0.02f);
                    }
                    ResetStochasticTimer();
                }
                else
                {
                    if (!string.IsNullOrEmpty(_stopClipName))
                    {
                        IndustrialFmodAudio.PlayOneShot3D(_stopClipName, transform.position, _baseVolume * 1.0f, _minDistance, _maxDistance, 0.02f);
                    }
                }
            }
        }

        private void Update()
        {
            if (!_hasInitialized)
            {
                return;
            }

            float dt = Time.deltaTime;
            _voiceCapCheckTimer -= dt;
            if (_voiceCapCheckTimer <= 0f)
            {
                _voiceCapCheckTimer = 0.25f;
                _allowedByVoiceCap = EvaluateVoiceCap();
            }

            bool shouldPlay = _targetActive && _allowedByVoiceCap;
            float targetFade = shouldPlay ? 1f : 0f;
            float fadeRate = shouldPlay ? 2.2f : 3.8f;
            _currentFade = Mathf.MoveTowards(_currentFade, targetFade, dt * fadeRate);

            if (_currentFade > 0.005f)
            {
                EnsureLoopPlaying();
                UpdateLoopAttributes();

                if (shouldPlay && _stochasticClips != null && _stochasticClips.Length > 0)
                {
                    _stochasticTimer -= dt;
                    if (_stochasticTimer <= 0f)
                    {
                        ResetStochasticTimer();
                        int idx = UnityEngine.Random.Range(0, _stochasticClips.Length);
                        IndustrialFmodAudio.PlayOneShot3D(
                            _stochasticClips[idx],
                            transform.position,
                            _stochasticVolume,
                            _minDistance,
                            _maxDistance,
                            0.05f);
                    }
                }
            }
            else
            {
                StopLoopChannel();
            }
        }

        private void EnsureLoopPlaying()
        {
            if (string.IsNullOrEmpty(_loopClipName))
            {
                return;
            }

            if (_loopChannel.hasHandle())
            {
                bool playing;
                if (_loopChannel.isPlaying(out playing) == RESULT.OK && playing)
                {
                    return;
                }
            }

            if (!IndustrialFmodAudio.TryGetOrLoadSound(_loopClipName, true, out _loopSound))
            {
                return;
            }

            try
            {
                FMOD.System core = RuntimeManager.CoreSystem;
                ChannelGroup group = default(ChannelGroup);
                Channel ch;
                RESULT res = core.playSound(_loopSound, group, true, out ch);
                if (res != RESULT.OK || !ch.hasHandle())
                {
                    return;
                }

                // 随机起始播放位置（去同步，避免同类多机相位锁死）
                uint lenMs;
                if (_loopSound.getLength(out lenMs, TIMEUNIT.MS) == RESULT.OK && lenMs > 100)
                {
                    uint randMs = (uint)UnityEngine.Random.Range(0, (int)lenMs);
                    ch.setPosition(randMs, TIMEUNIT.MS);
                }

                _loopChannel = ch;
                UpdateLoopAttributes();
                _loopChannel.setPaused(false);
            }
            catch
            {
                _loopChannel = default(Channel);
            }
        }

        private void UpdateLoopAttributes()
        {
            if (!_loopChannel.hasHandle())
            {
                return;
            }

            Vector3 pos = transform.position;
            VECTOR p = new VECTOR { x = pos.x, y = pos.y, z = pos.z };
            VECTOR v = new VECTOR { x = 0f, y = 0f, z = 0f };
            _loopChannel.set3DAttributes(ref p, ref v);
            _loopChannel.set3DMinMaxDistance(_minDistance, _maxDistance);
            _loopChannel.setPitch(_pitchMultiplier * _instancePitchOffset);
            _loopChannel.setVolume(_baseVolume * _currentFade * IndustrialFmodAudio.GetVcaGain());
        }

        private bool EvaluateVoiceCap()
        {
            if (!_targetActive)
            {
                return false;
            }

            Camera cam = Camera.main;
            if (cam == null)
            {
                return true;
            }

            Vector3 listenerPos = cam.transform.position;
            float myDistSq = (transform.position - listenerPos).sqrMagnitude;
            float maxDistSq = (_maxDistance + 4f) * (_maxDistance + 4f);
            if (myDistSq > maxDistSq)
            {
                return false;
            }

            List<MachineLoopAudio> list;
            if (!VoiceGroups.TryGetValue(_voiceGroup, out list) || list.Count <= _maxVoices)
            {
                return true;
            }

            int closerCount = 0;
            for (int i = 0; i < list.Count; i++)
            {
                MachineLoopAudio other = list[i];
                if (other == null || other == this || !other.isActiveAndEnabled || !other._targetActive)
                {
                    continue;
                }
                float dSq = (other.transform.position - listenerPos).sqrMagnitude;
                if (dSq < myDistSq)
                {
                    closerCount++;
                    if (closerCount >= _maxVoices)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        private void ResetStochasticTimer()
        {
            _stochasticTimer = UnityEngine.Random.Range(_stochasticMinInterval, _stochasticMaxInterval);
        }

        private void StopLoopChannel()
        {
            if (_loopChannel.hasHandle())
            {
                _loopChannel.stop();
                _loopChannel = default(Channel);
            }
        }

        private void RegisterToGroup(string group)
        {
            List<MachineLoopAudio> list;
            if (!VoiceGroups.TryGetValue(group, out list))
            {
                list = new List<MachineLoopAudio>();
                VoiceGroups[group] = list;
            }
            if (!list.Contains(this))
            {
                list.Add(this);
            }
        }

        private void UnregisterFromGroup(string group)
        {
            List<MachineLoopAudio> list;
            if (VoiceGroups.TryGetValue(group, out list))
            {
                list.Remove(this);
            }
        }

        private void OnDisable()
        {
            StopLoopChannel();
            _currentFade = 0f;
            UnregisterFromGroup(_voiceGroup);
        }

        private void OnDestroy()
        {
            StopLoopChannel();
            UnregisterFromGroup(_voiceGroup);
        }
    }
}
