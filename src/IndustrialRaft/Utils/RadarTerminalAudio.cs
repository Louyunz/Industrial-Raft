using System;
using System.Runtime.InteropServices;
using FMOD;
using FMOD.Studio;
using FMODUnity;
using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Utils
{
    /// <summary>
    /// 基于 Raft 原生 FMOD CoreSystem 的相控阵雷达终端 3D 音效控制器：
    /// 1. 军用微动按键咔嗒声（普通台面键 / MFD 边框软键 / 屏幕直点）、滚花频率旋钮棘轮档位声、重型发射键确认声、互锁拒绝提示音；
    /// 2. 红色武器保险护罩掀盖/合盖与内部金属拨杆切换声；
    /// 3. 解除武器保险（ARMED）时的舰桥主警戒报警声（3 联军用警报蜂鸣）与武装待命期低音量 CIC 警戒脉冲循环；
    /// 4. 实时读取游戏内 vca:/master 与 vca:/sfx 音量滑块并跟随移动木筏同步 3D 空间坐标。
    /// </summary>
    public class RadarTerminalAudio : MonoBehaviour
    {
        private const string ResBtnClick = "IndustrialRaft.Assets.terminal_btn_click.wav";
        private const string ResDialClick = "IndustrialRaft.Assets.terminal_dial_click.wav";
        private const string ResFireBtn = "IndustrialRaft.Assets.terminal_fire_btn.wav";
        private const string ResBtnDenied = "IndustrialRaft.Assets.terminal_btn_denied.wav";
        private const string ResGuardOpen = "IndustrialRaft.Assets.terminal_guard_open.wav";
        private const string ResGuardClose = "IndustrialRaft.Assets.terminal_guard_close.wav";
        private const string ResArmAlarm = "IndustrialRaft.Assets.terminal_arm_alarm.wav";
        private const string ResArmLoop = "IndustrialRaft.Assets.terminal_arm_loop.wav";

        private const float ClickBaseVolume = 0.80f;
        private const float GuardBaseVolume = 0.86f;
        private const float AlarmBaseVolume = 0.56f;
        private const float LoopBaseVolume = 0.22f;

        private const float ClickMinDist = 1.8f;
        private const float ClickMaxDist = 12.0f;
        private const float AlarmMinDist = 3.0f;
        private const float AlarmMaxDist = 24.0f;

        private static bool _soundsLoaded;
        private static bool _soundsFailed;
        private static Sound _soundBtnClick;
        private static Sound _soundDialClick;
        private static Sound _soundFireBtn;
        private static Sound _soundBtnDenied;
        private static Sound _soundGuardOpen;
        private static Sound _soundGuardClose;
        private static Sound _soundArmAlarm;
        private static Sound _soundArmLoop;

        private static bool _vcasInitialized;
        private static VCA _vcaMaster;
        private static VCA _vcaSfx;

        private readonly Vector3 _consoleLocalOffset = new Vector3(0f, 1.15f, 0.22f);
        private Channel _chAlarm;
        private Channel _chArmLoop;
        private float _pendingAlarmDelay = -1f;
        private float _pendingLoopDelay = -1f;
        private bool _lastArmed;
        private bool _hasSyncedArmed;

        /// <summary>
        /// 播放控制台物理按键、旋钮或屏幕点击音效。
        /// 终端断电/关机（isPowered == false）时仅播放纯物理机械咔哒声，绝不触发电子蜂鸣器！
        /// </summary>
        public void PlayControlClick(string ctrlId, bool accepted, bool isPowered)
        {
            if (!EnsureSoundsLoaded())
            {
                return;
            }

            Vector3 worldPos = transform.TransformPoint(_consoleLocalOffset);

            // 关机或断电状态：无电子蜂鸣，仅保留实体微动开关/旋钮的纯机械声（玻璃屏点击静音）
            if (!isPowered)
            {
                if (ctrlId == "PpiScreen" || ctrlId == "LeftScreen" || ctrlId == "RightScreen")
                {
                    return;
                }
                if (!string.IsNullOrEmpty(ctrlId) && ctrlId.StartsWith("FreqDial_"))
                {
                    Channel offDialCh;
                    PlayOneShot3D(_soundDialClick, ClickBaseVolume, UnityEngine.Random.Range(0.96f, 1.05f), worldPos, ClickMinDist, ClickMaxDist, out offDialCh);
                    return;
                }
                float offPitch = (ctrlId == "FireSingle" || ctrlId == "FireSalvo")
                    ? 0.86f
                    : (ctrlId == "TermPower" ? 0.90f : UnityEngine.Random.Range(0.97f, 1.04f));
                Channel offBtnCh;
                PlayOneShot3D(_soundBtnClick, ClickBaseVolume, offPitch, worldPos, ClickMinDist, ClickMaxDist, out offBtnCh);
                return;
            }

            if (!accepted)
            {
                Channel deniedCh;
                PlayOneShot3D(_soundBtnDenied, ClickBaseVolume, 1.0f, worldPos, ClickMinDist, ClickMaxDist, out deniedCh);
                return;
            }

            if (!string.IsNullOrEmpty(ctrlId) && ctrlId.StartsWith("FreqDial_"))
            {
                float pitch = UnityEngine.Random.Range(0.96f, 1.05f);
                Channel dialCh;
                PlayOneShot3D(_soundDialClick, ClickBaseVolume, pitch, worldPos, ClickMinDist, ClickMaxDist, out dialCh);
                return;
            }

            if (ctrlId == "FireSingle" || ctrlId == "FireSalvo")
            {
                float pitch = (ctrlId == "FireSalvo") ? 0.94f : 1.02f;
                Channel fireCh;
                PlayOneShot3D(_soundFireBtn, GuardBaseVolume, pitch, worldPos, ClickMinDist, ClickMaxDist, out fireCh);
                return;
            }

            float clickPitch = UnityEngine.Random.Range(0.97f, 1.04f);
            if (ctrlId == "TermPower")
            {
                clickPitch = 0.90f;
            }
            else if (ctrlId == "Trackball" || ctrlId == "PpiScreen")
            {
                clickPitch = 1.08f;
            }

            Channel btnCh;
            PlayOneShot3D(_soundBtnClick, ClickBaseVolume, clickPitch, worldPos, ClickMinDist, ClickMaxDist, out btnCh);
        }

        /// <summary>
        /// 同步武器保险状态：从安全切换至解除保险时播放掀盖机械声 + 舰桥解锁报警音 + 待命脉冲循环；
        /// 从解除切换回安全或断电时立即停播报警并播放合盖上锁声。
        /// </summary>
        public void SyncArmedState(bool armed, bool running, bool immediateOnLoad)
        {
            bool effectiveArmed = armed && running;
            if (!EnsureSoundsLoaded())
            {
                _lastArmed = effectiveArmed;
                _hasSyncedArmed = true;
                return;
            }

            if (!_hasSyncedArmed)
            {
                _hasSyncedArmed = true;
                _lastArmed = effectiveArmed;
                if (effectiveArmed)
                {
                    if (immediateOnLoad)
                    {
                        StartArmLoop();
                    }
                    else
                    {
                        TriggerArmUnlockSequence();
                    }
                }
                return;
            }

            if (effectiveArmed == _lastArmed)
            {
                return;
            }

            _lastArmed = effectiveArmed;
            if (effectiveArmed)
            {
                TriggerArmUnlockSequence();
            }
            else
            {
                TriggerArmLockSequence(running);
            }
        }

        private void TriggerArmUnlockSequence()
        {
            StopChannel(ref _chAlarm);
            StopChannel(ref _chArmLoop);

            Vector3 worldPos = transform.TransformPoint(_consoleLocalOffset);
            Channel openCh;
            PlayOneShot3D(_soundGuardOpen, GuardBaseVolume, 1.0f, worldPos, ClickMinDist, ClickMaxDist, out openCh);

            // 护罩掀开、内部金属拨杆咔哒到位后 140ms 立即拉响蜂鸣器解锁三连哔警报
            _pendingAlarmDelay = 0.14f;
            _pendingLoopDelay = 1.38f;
        }

        private void TriggerArmLockSequence(bool playCoverClose)
        {
            _pendingAlarmDelay = -1f;
            _pendingLoopDelay = -1f;
            StopChannel(ref _chAlarm);
            StopChannel(ref _chArmLoop);

            if (playCoverClose)
            {
                Vector3 worldPos = transform.TransformPoint(_consoleLocalOffset);
                Channel closeCh;
                PlayOneShot3D(_soundGuardClose, GuardBaseVolume, 1.0f, worldPos, ClickMinDist, ClickMaxDist, out closeCh);
            }
        }

        private void StartArmLoop()
        {
            if (IsChannelPlaying(_chArmLoop))
            {
                return;
            }
            Vector3 worldPos = transform.TransformPoint(_consoleLocalOffset);
            PlayOneShot3D(_soundArmLoop, LoopBaseVolume, 1.0f, worldPos, AlarmMinDist, AlarmMaxDist, out _chArmLoop);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            Vector3 worldPos = transform.TransformPoint(_consoleLocalOffset);
            float vcaGain = GetVcaGain();

            if (_pendingAlarmDelay >= 0f)
            {
                _pendingAlarmDelay -= dt;
                if (_pendingAlarmDelay <= 0f)
                {
                    _pendingAlarmDelay = -1f;
                    if (_lastArmed)
                    {
                        PlayOneShot3D(_soundArmAlarm, AlarmBaseVolume, 1.0f, worldPos, AlarmMinDist, AlarmMaxDist, out _chAlarm);
                    }
                }
            }

            if (_pendingLoopDelay >= 0f)
            {
                _pendingLoopDelay -= dt;
                if (_pendingLoopDelay <= 0f)
                {
                    _pendingLoopDelay = -1f;
                    if (_lastArmed)
                    {
                        StartArmLoop();
                    }
                }
            }

            if (IsChannelPlaying(_chAlarm))
            {
                UpdateChannel3D(_chAlarm, worldPos);
                _chAlarm.setVolume(Mathf.Clamp01(AlarmBaseVolume * vcaGain));
            }
            if (IsChannelPlaying(_chArmLoop))
            {
                UpdateChannel3D(_chArmLoop, worldPos);
                _chArmLoop.setVolume(Mathf.Clamp01(LoopBaseVolume * vcaGain));
            }
        }

        private void OnDisable()
        {
            _pendingAlarmDelay = -1f;
            _pendingLoopDelay = -1f;
            StopChannel(ref _chAlarm);
            StopChannel(ref _chArmLoop);
        }

        private void OnDestroy()
        {
            _pendingAlarmDelay = -1f;
            _pendingLoopDelay = -1f;
            StopChannel(ref _chAlarm);
            StopChannel(ref _chArmLoop);
        }

        private static bool PlayOneShot3D(
            Sound sound,
            float baseVol,
            float pitch,
            Vector3 worldPos,
            float minDist,
            float maxDist,
            out Channel channel)
        {
            channel = default(Channel);
            if (!sound.hasHandle())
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

                ChannelGroup group = default(ChannelGroup);
                RESULT res = core.playSound(sound, group, true, out channel);
                if (res != RESULT.OK || !channel.hasHandle())
                {
                    return false;
                }

                UpdateChannel3D(channel, worldPos);
                channel.set3DMinMaxDistance(minDist, maxDist);
                channel.setPitch(Mathf.Clamp(pitch, 0.5f, 2.0f));
                channel.setVolume(Mathf.Clamp01(baseVol * GetVcaGain()));
                channel.setPaused(false);
                return true;
            }
            catch (Exception ex)
            {
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogWarning("[IndustrialRaft] RadarTerminalAudio PlayOneShot3D failed: " + ex.Message);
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

        private static float GetVcaGain()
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
            return Mathf.Clamp01(master) * Mathf.Clamp01(sfx);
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

                MODE oneShot = MODE.OPENMEMORY | MODE._3D | MODE.CREATESAMPLE | MODE._3D_INVERSEROLLOFF | MODE.LOOP_OFF;
                MODE loopMode = MODE.OPENMEMORY | MODE._3D | MODE.CREATESAMPLE | MODE._3D_INVERSEROLLOFF | MODE.LOOP_NORMAL;

                bool ok = true;
                ok &= CreateSound(core, ResBtnClick, oneShot, ClickMinDist, ClickMaxDist, out _soundBtnClick);
                ok &= CreateSound(core, ResDialClick, oneShot, ClickMinDist, ClickMaxDist, out _soundDialClick);
                ok &= CreateSound(core, ResFireBtn, oneShot, ClickMinDist, ClickMaxDist, out _soundFireBtn);
                ok &= CreateSound(core, ResBtnDenied, oneShot, ClickMinDist, ClickMaxDist, out _soundBtnDenied);
                ok &= CreateSound(core, ResGuardOpen, oneShot, ClickMinDist, ClickMaxDist, out _soundGuardOpen);
                ok &= CreateSound(core, ResGuardClose, oneShot, ClickMinDist, ClickMaxDist, out _soundGuardClose);
                ok &= CreateSound(core, ResArmAlarm, oneShot, AlarmMinDist, AlarmMaxDist, out _soundArmAlarm);
                ok &= CreateSound(core, ResArmLoop, loopMode, AlarmMinDist, AlarmMaxDist, out _soundArmLoop);

                if (ok)
                {
                    _soundsLoaded = true;
                    if (IndustrialRaftPlugin.Log != null)
                    {
                        IndustrialRaftPlugin.Log.LogInfo("[IndustrialRaft] Loaded 8 FMOD 3D radar terminal WAV sounds.");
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
                    IndustrialRaftPlugin.Log.LogError("[IndustrialRaft] Failed to initialize RadarTerminalAudio: " + ex);
                }
                return false;
            }
        }

        private static bool CreateSound(
            FMOD.System core,
            string resourceName,
            MODE mode,
            float minDist,
            float maxDist,
            out Sound sound)
        {
            sound = default(Sound);
            byte[] bytes = AssetResourceLoader.ReadAllBytes(resourceName);
            if (bytes == null || bytes.Length == 0)
            {
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogError("[IndustrialRaft] Missing terminal audio asset: " + resourceName);
                }
                return false;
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

            sound.set3DMinMaxDistance(minDist, maxDist);
            return true;
        }
    }
}
