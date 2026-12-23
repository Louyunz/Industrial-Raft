using System.Collections.Generic;
using IndustrialRaft.Client;
using IndustrialRaft.Machines;
using UnityEngine;

namespace IndustrialRaft.Core
{
    /// <summary>
    /// Prefab 逻辑骨架与客户端视觉装饰解耦接口（Phase 3 将承接 CustomItemRegistry 的 OBJ/PBR/Icon/仪表装配）。
    /// </summary>
    public interface IPrefabVisualDecorator
    {
        Sprite LoadItemIcon(string uniqueName);
        void DecoratePrefab(int itemIndex, GameObject prefabRoot, List<Item_Base> allItems);
        void DecorateCableConnectorSlotModel(GameObject slotModelRoot);
        void AttachHeldToolVisual(UseItemController controller, Transform handBone);
    }

    /// <summary>
    /// 离散视觉特效服务（阳离子炮充能/光束/冲击帧、电弧炉蒸汽爆炸等）。
    /// </summary>
    public interface IVfxService
    {
        void PlayCationChargeCue(CationCannonNode cannon, Vector3 muzzleWorldPos);
        void PlayCationFire(CationCannonNode cannon, Vector3 targetWorldPos, bool hasTarget);
        void PlayFurnaceExplosion(Vector3 worldPos);
        void ClearImpactFramePreview();
    }

    /// <summary>
    /// 机器 3D 音频服务（电动引擎、雷达终端等），ServerOnly 下注入空实现以彻底避免加载 WAV 或调用 FMOD CoreSystem。
    /// </summary>
    public interface IAudioService
    {
        void UpdateElectricEngineAudio(ElectricEngineNode engine, bool isRunning, bool immediateOnLoad);
        void PlayRadarControlClick(RadarTerminalNode terminal, string controlId, bool accepted, bool isPowered);
        void SyncRadarArmedAudio(RadarTerminalNode terminal, bool armed, bool isRunning, bool immediateOnLoad);
        void PlayOneShot3D(string clipName, Vector3 worldPos, float volume = 0.75f, float minDistance = 2.0f, float maxDistance = 22.0f, float pitchJitter = 0.03f);
        void SyncMachineLoop(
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
            float stochasticVolume = 0.65f);
        void ReleaseMachineAudio(Component machine);
    }

    /// <summary>
    /// 本地玩家 HUD 提示服务，ServerOnly 下注入空实现以避免访问 LocalPlayer.canvas / displayTextManager。
    /// </summary>
    public interface IHudService
    {
        void ShowToast(string message, int priority = 2, Network_Player player = null);
        void ShowInteractPrompt(Network_Player player, string text);
        void ShowKeyPrompt(Network_Player player, string text, KeyCode key);
        void ShowDualPrompt(Network_Player player, string primaryPrompt, KeyCode primaryKey, string secondaryPrompt, KeyCode secondaryKey);
        void ShowPlainPrompt(Network_Player player, string text);
        void HideInteractPrompt(Network_Player player);
    }

    /// <summary>
    /// 全局运行时服务定位器：由 IndustrialRaftPlugin.Awake 按最终 RuntimeRole 一次性装配，
    /// 业务代码直接调用服务接口而无需散落 if (IsHeadless)。
    /// </summary>
    public static class RuntimeServices
    {
        private static RuntimeRole _role = RuntimeRole.ListenHost;
        private static string _roleReason = "Uninitialized";
        private static IPrefabVisualDecorator _visualDecorator = NullPrefabVisualDecorator.Instance;
        private static IVfxService _vfx = NullVfxService.Instance;
        private static IAudioService _audio = NullAudioService.Instance;
        private static IHudService _hud = NullHudService.Instance;

        public static RuntimeRole Role
        {
            get { return _role; }
        }

        public static string RoleReason
        {
            get { return _roleReason; }
        }

        public static bool IsServerOnly
        {
            get { return _role == RuntimeRole.ServerOnly; }
        }

        public static bool HasClient
        {
            get { return _role != RuntimeRole.ServerOnly; }
        }

        public static bool HasServer
        {
            get { return _role != RuntimeRole.ClientOnly; }
        }

        public static IPrefabVisualDecorator VisualDecorator
        {
            get { return _visualDecorator ?? NullPrefabVisualDecorator.Instance; }
        }

        public static IVfxService Vfx
        {
            get { return _vfx ?? NullVfxService.Instance; }
        }

        public static IAudioService Audio
        {
            get { return _audio ?? NullAudioService.Instance; }
        }

        public static IHudService Hud
        {
            get { return _hud ?? NullHudService.Instance; }
        }

        public static void Initialize(
            RuntimeRole role,
            string reason,
            IPrefabVisualDecorator visualDecorator,
            IVfxService vfx,
            IAudioService audio,
            IHudService hud)
        {
            _role = role;
            _roleReason = string.IsNullOrEmpty(reason) ? role.ToString() : reason;
            _visualDecorator = visualDecorator ?? NullPrefabVisualDecorator.Instance;
            _vfx = vfx ?? NullVfxService.Instance;
            _audio = audio ?? NullAudioService.Instance;
            _hud = hud ?? NullHudService.Instance;
        }

        public static void ResetToNull()
        {
            _visualDecorator = NullPrefabVisualDecorator.Instance;
            _vfx = NullVfxService.Instance;
            _audio = NullAudioService.Instance;
            _hud = NullHudService.Instance;
        }
    }
}
