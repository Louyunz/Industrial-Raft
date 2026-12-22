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
