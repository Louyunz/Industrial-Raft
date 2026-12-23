using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using UnityEngine;

namespace IndustrialRaft.Client
{
    /// <summary>
    /// ServerOnly 模式下注入的零开销 Prefab 视觉空实现：
    /// 不解析 OBJ，不生成 PBR/AO 贴图，不加载图标文件，仅在需要时复用全局 1x1 占位 Sprite。
    /// </summary>
    public sealed class NullPrefabVisualDecorator : IPrefabVisualDecorator
    {
        public static readonly NullPrefabVisualDecorator Instance = new NullPrefabVisualDecorator();

        private static Sprite _placeholderSprite;

        private NullPrefabVisualDecorator()
        {
        }

        public Sprite LoadItemIcon(string uniqueName)
        {
            if (_placeholderSprite == null)
            {
                Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                tex.name = "IR_ServerPlaceholderIconTex";
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.SetPixel(0, 0, Color.clear);
                tex.Apply(false, true);

                _placeholderSprite = Sprite.Create(tex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
                _placeholderSprite.name = "IR_ServerPlaceholderIcon";
                _placeholderSprite.hideFlags = HideFlags.HideAndDontSave;
            }
            return _placeholderSprite;
        }

        public void DecoratePrefab(int itemIndex, GameObject prefabRoot, List<Item_Base> allItems)
        {
        }

        public void DecorateCableConnectorSlotModel(GameObject slotModelRoot)
        {
        }

        public void AttachHeldToolVisual(UseItemController controller, Transform handBone)
        {
        }
    }

    /// <summary>
    /// ServerOnly 模式下注入的零开销视觉特效空实现。
    /// </summary>
    public sealed class NullVfxService : IVfxService
    {
        public static readonly NullVfxService Instance = new NullVfxService();

        private NullVfxService()
        {
        }

        public void PlayCationChargeCue(CationCannonNode cannon, Vector3 muzzleWorldPos)
        {
        }

        public void PlayCationFire(CationCannonNode cannon, Vector3 targetWorldPos, bool hasTarget)
        {
        }

        public void PlayFurnaceExplosion(Vector3 worldPos)
        {
        }

        public void ClearImpactFramePreview()
        {
        }
    }

    /// <summary>
    /// ServerOnly 模式下注入的零开销音频空实现（零 WAV 加载、零 FMOD CoreSystem 调用）。
    /// </summary>
    public sealed class NullAudioService : IAudioService
    {
        public static readonly NullAudioService Instance = new NullAudioService();

        private NullAudioService()
        {
        }

        public void UpdateElectricEngineAudio(ElectricEngineNode engine, bool isRunning, bool immediateOnLoad)
        {
        }

        public void PlayRadarControlClick(RadarTerminalNode terminal, string controlId, bool accepted, bool isPowered)
        {
        }

        public void SyncRadarArmedAudio(RadarTerminalNode terminal, bool armed, bool isRunning, bool immediateOnLoad)
        {
        }

        public void PlayOneShot3D(string clipName, Vector3 worldPos, float volume = 0.75f, float minDistance = 2.0f, float maxDistance = 22.0f, float pitchJitter = 0.03f)
        {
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
        }

        public void ReleaseMachineAudio(Component machine)
        {
        }
    }

    /// <summary>
    /// ServerOnly 模式下注入的零开销 HUD 空实现（不访问 LocalPlayer.canvas 或 DisplayTextManager）。
    /// </summary>
    public sealed class NullHudService : IHudService
    {
        public static readonly NullHudService Instance = new NullHudService();

        private NullHudService()
        {
        }

        public void ShowToast(string message, int priority = 2, Network_Player player = null)
        {
        }

        public void ShowInteractPrompt(Network_Player player, string text)
        {
        }

        public void ShowKeyPrompt(Network_Player player, string text, KeyCode key)
        {
        }

        public void ShowDualPrompt(Network_Player player, string primaryPrompt, KeyCode primaryKey, string secondaryPrompt, KeyCode secondaryKey)
        {
        }

        public void ShowPlainPrompt(Network_Player player, string text)
        {
        }

        public void HideInteractPrompt(Network_Player player)
        {
        }
    }
}
