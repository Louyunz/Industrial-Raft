using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Items;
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
            if (controller == null || GameReflection.UseItemControllerConnections == null)
            {
                return;
            }

            Dictionary<string, ItemConnection> dict =
                GameReflection.UseItemControllerConnections.GetValue(controller) as Dictionary<string, ItemConnection>;
            if (dict == null || controller.allConnections == null)
            {
                return;
            }

            Transform logicParent = handBone != null ? handBone : controller.transform;
            for (int i = 0; i < controller.allConnections.Count; i++)
            {
                ItemConnection existing = controller.allConnections[i];
                if (existing != null && existing.obj != null)
                {
                    if (handBone == null && existing.obj.transform.parent != null)
                    {
                        logicParent = existing.obj.transform.parent;
                    }
                    break;
                }
            }

            // 无头服不加载任何手持 OBJ/材质/客户端行为，但必须注册与客户端一致的 ItemConnection 键，
            // 防止 PlayerItemManager.Deserialize -> UseItemController.StartUsing 因 KeyNotFoundException 中断手持同步转发。
            RegisterServerLogicStub(controller, dict, logicParent, CustomItemRegistry.WrenchItem);
            RegisterServerLogicStub(controller, dict, logicParent, CustomItemRegistry.CableConnectorItem);
            RegisterServerLogicStub(controller, dict, logicParent, CustomItemRegistry.ConveyorBeltItem);
            RegisterServerLogicStub(controller, dict, logicParent, CustomItemRegistry.MultimeterItem);
            RegisterServerLogicStub(controller, dict, logicParent, CustomItemRegistry.WirelessStorageTerminalItem);
            RegisterServerLogicStub(controller, dict, logicParent, CustomItemRegistry.DigitalFiberConnectorItem);

            // 电动工具（特别是带 MonoBehaviour_ID_Network 的电动弓 ThrowableComponent_Bow）必须在无头服以相同层级顺序注册，
            // 否则客户端与服务端 Network_Player 的子组件 ObjectIndex 会错位，导致手持同步失效且电动弓无法射箭。
            ElectricToolSystem.RegisterElectricToolsOnController(controller, dict, false);
        }

        private static void RegisterServerLogicStub(
            UseItemController controller,
            Dictionary<string, ItemConnection> dict,
            Transform logicParent,
            Item_Base customItem)
        {
            if (customItem == null || dict.ContainsKey(customItem.UniqueName))
            {
                return;
            }

            GameObject stub = new GameObject(customItem.UniqueName + "_ServerStub");
            stub.transform.SetParent(logicParent, false);
            stub.SetActive(false);

            ItemConnection conn = new ItemConnection();
            conn.name = customItem.UniqueName;
            conn.inventoryItem = customItem;
            conn.obj = stub;
            conn.objs = new List<GameObject>();

            controller.allConnections.Add(conn);
            dict[customItem.UniqueName] = conn;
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
