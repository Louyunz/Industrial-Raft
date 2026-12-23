using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Services
{
    /// <summary>
    /// 客户端 3D 音频服务：负责电动引擎与雷达终端的 FMOD 音效挂载、触发与释放。
    /// 仅在 ListenHost / ClientOnly 角色装配，ServerOnly 下不会初始化。
    /// </summary>
    public sealed class ClientAudioService : IAudioService
    {
        public void UpdateElectricEngineAudio(ElectricEngineNode engine, bool isRunning, bool immediateOnLoad)
        {
            if (engine == null || engine.gameObject == null)
            {
                return;
            }

            ElectricEngineAudio audio = engine.gameObject.GetComponent<ElectricEngineAudio>();
            if (audio == null)
            {
                audio = engine.gameObject.AddComponent<ElectricEngineAudio>();
                audio.Configure(ElectricEngineNode.CenterLocalOffset);
            }
            audio.SetRunningState(isRunning, immediateOnLoad);
        }

        public void PlayRadarControlClick(RadarTerminalNode terminal, string controlId, bool accepted, bool isPowered)
        {
            if (terminal == null || terminal.gameObject == null)
            {
                return;
            }

            RadarTerminalAudio audio = EnsureRadarAudio(terminal.gameObject);
            if (audio != null)
            {
                audio.PlayControlClick(controlId, accepted, isPowered);
            }
        }

        public void SyncRadarArmedAudio(RadarTerminalNode terminal, bool armed, bool isRunning, bool immediateOnLoad)
        {
            if (terminal == null || terminal.gameObject == null)
            {
                return;
            }

            RadarTerminalAudio audio = EnsureRadarAudio(terminal.gameObject);
            if (audio != null)
            {
                audio.SyncArmedState(armed, isRunning, immediateOnLoad);
            }
        }

        public void PlayOneShot3D(string clipName, Vector3 worldPos, float volume = 0.75f, float minDistance = 2.0f, float maxDistance = 22.0f, float pitchJitter = 0.03f)
        {
            IndustrialFmodAudio.PlayOneShot3D(clipName, worldPos, volume, minDistance, maxDistance, pitchJitter);
        }

        public void SyncMachineLoop(
            Component machine,
            string loopClipName,
            bool isActive,
            bool immediateOnLoad,
            string voiceGroup,
            int maxVoices,
            float volume,
            float minDistance,
            float maxDistance,
            float pitchMultiplier = 1.0f,
            string startClipName = null,
            string stopClipName = null,
            string[] stochasticClips = null,
            float stochasticMinInterval = 1.5f,
            float stochasticMaxInterval = 4.0f,
            float stochasticVolume = 0.65f)
        {
            if (machine == null || machine.gameObject == null)
            {
                return;
            }

            MachineLoopAudio loopAudio = machine.gameObject.GetComponent<MachineLoopAudio>();
            if (loopAudio == null)
            {
                if (!isActive)
                {
                    return;
                }
                loopAudio = machine.gameObject.AddComponent<MachineLoopAudio>();
            }

            loopAudio.SyncState(
                loopClipName,
                isActive,
                immediateOnLoad,
                voiceGroup,
                maxVoices,
                volume,
                minDistance,
                maxDistance,
                pitchMultiplier,
                startClipName,
                stopClipName,
                stochasticClips,
                stochasticMinInterval,
                stochasticMaxInterval,
                stochasticVolume);
        }

        public void ReleaseMachineAudio(Component machine)
        {
            if (machine == null || machine.gameObject == null)
            {
                return;
            }

            ElectricEngineAudio engineAudio = machine.gameObject.GetComponent<ElectricEngineAudio>();
            if (engineAudio != null)
            {
                engineAudio.enabled = false;
            }

            RadarTerminalAudio radarAudio = machine.gameObject.GetComponent<RadarTerminalAudio>();
            if (radarAudio != null)
            {
                radarAudio.enabled = false;
            }

            MachineLoopAudio loopAudio = machine.gameObject.GetComponent<MachineLoopAudio>();
            if (loopAudio != null)
            {
                loopAudio.enabled = false;
            }
        }

        private static RadarTerminalAudio EnsureRadarAudio(GameObject go)
        {
            RadarTerminalAudio audio = go.GetComponent<RadarTerminalAudio>();
            if (audio == null)
            {
                audio = go.AddComponent<RadarTerminalAudio>();
            }
            return audio;
        }
    }
}
