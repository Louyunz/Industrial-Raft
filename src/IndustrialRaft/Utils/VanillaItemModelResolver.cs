using System;
using System.Collections.Generic;
using System.Reflection;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace IndustrialRaft.Utils
{
    /// <summary>
    /// Raft 原版物品 3D 建模自动发现、净化、归一化与缓存器：
    /// 1. 按视觉保真优先级自动采集原版独立 3D 模型：
    ///    - Tier 1: PoolManager / ObjectSpawnerManager 海洋漂浮与世界拾取物预制体（木板、塑料、棕榈叶、废金属等）；
    ///    - Tier 2: 可建造方块预制体上的 CookingSlot（熔炉/烤架原矿、金属锭、沙子、玻璃、火药、生熟鱼肉土豆甜菜等）；
    ///    - Tier 3: 可建造方块与玩家身上的 ItemObjectEnabler（烹饪锅/榨汁机食材、电池、战利品展示板、投掷物）+ Fuel + RadioPlayer 磁带；
    ///    - Tier 4: 玩家 UseItemController 手持物品模型（工具、武器、饮品、餐食、种子、水桶、以及本 Mod 电动工具与工业扳手）；
    ///    - Tier 5: 玩家 PlayerEquipment 穿戴装备模型（护甲、帽子、背包、脚蹼、氧气瓶、头灯）；
    ///    - Tier 6: Item_Base.settings_buildable 可建造方块预制体（家具、装饰、机器、箱子、以及本 Mod 工业机器）；
    /// 2. 对于原版确实没有独立 3D 模型的物品，自动回退到原版玩家丢弃物品的纸盒预制体（PickupObjectManager.dropboxPrefabStatic / dropboxPrefab）；
    /// 3. 所有模板均在隐藏的 DontDestroyOnLoad 容器中完成去脚本/去碰撞/去音效/Layer 归零/SkinnedMesh 静态化/包围盒居中落底归一化，
    ///    避免触发 Awake/OnEnable 或 FirstPerson 层不可见问题。
    /// </summary>
    public static class VanillaItemModelResolver
    {
        private const float TargetMaxHorizontal = 0.42f;
        private const float TargetMaxHeight = 0.36f;
        private const float TargetMinMaxDim = 0.24f;
        private const float MaxUpscaleFactor = 2.6f;

        private const float DropboxTargetMaxHorizontal = 0.34f;
        private const float DropboxTargetMaxHeight = 0.26f;

        private const BindingFlags InstancePrivate = BindingFlags.Instance | BindingFlags.NonPublic;
        private const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;

        private static readonly FieldInfo FieldPickupDropboxStatic =
            typeof(PickupObjectManager).GetField("dropboxPrefabStatic", StaticPrivate);
        private static readonly FieldInfo FieldPickupDropboxInstance =
            typeof(PickupObjectManager).GetField("dropboxPrefab", InstancePrivate);
        private static readonly FieldInfo FieldPickupSelf =
            typeof(PickupObjectManager).GetField("self", StaticPrivate);
        private static readonly FieldInfo FieldCookingSlotConnections =
            typeof(CookingSlot).GetField("itemConnections", InstancePrivate);
        private static readonly FieldInfo FieldFuelModels =
            typeof(Fuel).GetField("fuelModels", InstancePrivate);
        private static readonly FieldInfo FieldRadioCassettes =
            typeof(RadioPlayer).GetField("cassetteConnections", InstancePrivate);
        private static readonly FieldInfo FieldPlayerEquipmentArray =
            typeof(PlayerEquipment).GetField("equipment", InstancePrivate);
        private static readonly FieldInfo FieldEquipmentRemoteModel =
            typeof(Equipment_Model).GetField("remoteModel", InstancePrivate);
        private static readonly FieldInfo FieldEquipmentLocalModel =
            typeof(Equipment_Model).GetField("localModel", InstancePrivate);

        private sealed class CandidateSource
        {
            public int Priority;
            public GameObject SourceObject;
            public Mesh DirectMesh;
            public Material DirectMaterial;
            public bool IsBuildableBlock;
            public string SourceTag;
        }

        private static bool _initialized;
        private static GameObject _templateRoot;
        private static int _registryVersion = 1;

        private static int _lastScannedItemCount = -1;
        private static bool _scannedPools;
        private static bool _scannedSpawners;
        private static bool _scannedPlayer;
        private static float _nextScanProbeTime = -10f;

        private static readonly Dictionary<int, CandidateSource> CandidatesByItemIndex =
            new Dictionary<int, CandidateSource>();
        private static readonly Dictionary<int, GameObject> SanitizedTemplates =
            new Dictionary<int, GameObject>();
        private static readonly HashSet<int> BuildFailedItems =
            new HashSet<int>();

        private static GameObject _dropboxTemplate;
        private static bool _loggedMissingDropbox;

        /// <summary>
        /// 注册表版本号：每当新的原版来源（PoolManager / ObjectSpawnerManager / LocalPlayer / Dropbox）就绪并完成扫描时递增，
        /// 供槽位控制器 O(1) 检测是否需要从临时回退升级为真实原版 3D 模型。
        /// </summary>
        public static int RegistryVersion
        {
            get { return _registryVersion; }
        }

        /// <summary>
        /// 轻量刷新各阶段延迟加载的原版模型来源（主菜单→进档时自动增量扫描，就绪后零开销）。
        /// </summary>
        public static void EnsureSourcesScanned()
        {
            EnsureInitialized();

            // 全部运行期来源都已就绪且物品表数量未变时，直接 O(1) 返回
            List<Item_Base> allItems = ItemRegistryCompat.GetAllAvailableItems();
            int itemCount = allItems != null ? allItems.Count : 0;
            bool needBuildables = itemCount > 0 && itemCount != _lastScannedItemCount;
            bool needRuntimeSources = !_scannedPools || !_scannedSpawners || !_scannedPlayer || _dropboxTemplate == null;

            if (!needBuildables && !needRuntimeSources)
            {
                return;
            }

            // 未就绪时节流探测，避免每帧反复反射检查（进档加载期间最多每 0.35s 探一次）
            float now = Time.realtimeSinceStartup;
            if (!needBuildables && now < _nextScanProbeTime)
            {
                return;
            }
            _nextScanProbeTime = now + 0.35f;

            bool anyUpdated = false;

            if (needBuildables)
            {
                _lastScannedItemCount = itemCount;
                ScanBuildablePrefabsAndEmbeddedHolders(allItems);
                anyUpdated = true;
            }

            if (!_scannedPools)
            {
                PoolManager pm = ComponentManager<PoolManager>.Value;
                if (pm != null && pm.objectPools != null && pm.objectPools.Count > 0)
                {
                    _scannedPools = true;
                    ScanPoolManager(pm);
                    anyUpdated = true;
                }
            }

            if (!_scannedSpawners)
            {
                ObjectSpawnerManager osm = ComponentManager<ObjectSpawnerManager>.Value;
                if (osm != null && osm.spawners != null && osm.spawners.Count > 0)
                {
                    _scannedSpawners = true;
                    ScanObjectSpawnerManager(osm);
                    anyUpdated = true;
                }
            }

            if (!_scannedPlayer)
            {
                Network_Player player = RaftGameFacade.LocalPlayer;
                if (player != null && player.PlayerItemManager != null && player.PlayerItemManager.useItemController != null)
                {
                    _scannedPlayer = true;
                    ScanLocalPlayer(player);
                    anyUpdated = true;
                }
            }

            if (_dropboxTemplate == null)
            {
                if (TryBuildDropboxTemplate())
                {
                    anyUpdated = true;
                }
            }

            if (anyUpdated)
            {
                // 新来源到达后清除历史构建失败记录，让先前落入纸盒的物品有机会升级为真实 3D 模型
                BuildFailedItems.Clear();
                _registryVersion++;
            }
        }

        /// <summary>
        /// 获取指定 itemIndex 的净化归一化 3D 模型模板；
        /// 若原版无独立建模，则返回原版玩家丢弃物品的纸盒模型模板（usedDropboxFallback = true）。
        /// </summary>
        public static GameObject GetOrBuildTemplate(int itemIndex, out bool usedDropboxFallback)
        {
            usedDropboxFallback = false;
            if (itemIndex == 0)
            {
                return null;
            }

            EnsureSourcesScanned();

            GameObject cached;
            if (SanitizedTemplates.TryGetValue(itemIndex, out cached))
            {
                if (IsTemplateUsable(cached))
                {
                    return cached;
                }
                SanitizedTemplates.Remove(itemIndex);
            }

            if (!BuildFailedItems.Contains(itemIndex))
            {
                CandidateSource candidate;
                if (CandidatesByItemIndex.TryGetValue(itemIndex, out candidate) && candidate != null)
                {
                    GameObject built = BuildTemplateFromCandidate(itemIndex, candidate);
                    if (IsTemplateUsable(built))
                    {
                        SanitizedTemplates[itemIndex] = built;
                        return built;
                    }
                }

                // 若该物品尚无更高优先级来源，直接兜底检查其自身的 settings_buildable
                Item_Base item = ItemManager.GetItemByIndex(itemIndex);
                if (item != null && item.settings_buildable != null && item.settings_buildable.HasBuildablePrefabs)
                {
                    Block blockPrefab = SelectBestBlockPrefab(item.settings_buildable);
                    if (blockPrefab != null)
                    {
                        CandidateSource blockCand = new CandidateSource();
                        blockCand.Priority = 60;
                        blockCand.SourceObject = blockPrefab.gameObject;
                        blockCand.IsBuildableBlock = true;
                        blockCand.SourceTag = "BuildableDirect";
                        GameObject builtBlock = BuildTemplateFromCandidate(itemIndex, blockCand);
                        if (IsTemplateUsable(builtBlock))
                        {
                            SanitizedTemplates[itemIndex] = builtBlock;
                            return builtBlock;
                        }
                    }
                }

                BuildFailedItems.Add(itemIndex);
            }

            // 无独立 3D 模型：回退使用原版玩家丢弃物品的纸盒建模
            GameObject dropbox = GetOrBuildDropboxTemplate();
            if (IsTemplateUsable(dropbox))
            {
                usedDropboxFallback = true;
                return dropbox;
            }

            return null;
        }

        /// <summary>
        /// 获取原版玩家丢弃物品的纸盒模型模板。
        /// </summary>
        public static GameObject GetOrBuildDropboxTemplate()
        {
            EnsureInitialized();
            if (IsTemplateUsable(_dropboxTemplate))
            {
                return _dropboxTemplate;
            }
            _dropboxTemplate = null;
            if (TryBuildDropboxTemplate())
            {
                _registryVersion++;
            }
            return _dropboxTemplate;
        }

        private static void EnsureInitialized()
        {
            if (!_initialized)
            {
                _initialized = true;
                RaftGameFacade.OnSessionCleanup += HandleSessionCleanup;
            }

            if (_templateRoot == null)
            {
                _templateRoot = new GameObject("IR_VanillaItemTemplateCache");
                _templateRoot.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(_templateRoot);
            }
        }

        private static void HandleSessionCleanup()
        {
            // 离局返回主菜单时重置场景级来源标记，下次进档重新扫描并检查模板有效性
            _scannedPools = false;
            _scannedSpawners = false;
            _scannedPlayer = false;
            _nextScanProbeTime = -10f;
            _loggedMissingDropbox = false;
            BuildFailedItems.Clear();

            // 清理场景来源的候选引用（避免持有已销毁的旧场景对象），保留已净化的 DontDestroyOnLoad 模板
            List<int> toRemove = new List<int>();
            foreach (KeyValuePair<int, CandidateSource> kv in CandidatesByItemIndex)
            {
                if (kv.Value == null || (kv.Value.SourceObject == null && kv.Value.DirectMesh == null))
                {
                    toRemove.Add(kv.Key);
                }
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                CandidatesByItemIndex.Remove(toRemove[i]);
            }

            _registryVersion++;
        }

        private static void RegisterCandidate(int itemIndex, CandidateSource candidate)
        {
            if (itemIndex == 0 || candidate == null)
            {
                return;
            }
            if (candidate.SourceObject == null && candidate.DirectMesh == null)
            {
                return;
            }

            CandidateSource existing;
            if (CandidatesByItemIndex.TryGetValue(itemIndex, out existing) && existing != null)
            {
                bool existingValid = existing.SourceObject != null || existing.DirectMesh != null;
                if (existingValid && existing.Priority <= candidate.Priority)
                {
                    return;
                }
            }

            CandidatesByItemIndex[itemIndex] = candidate;

            // 如果之前缓存的模板优先级低于新发现的来源（例如先扫描到 Buildable，后进档扫描到更精致的 Pool/Held 模型），使其失效以触发升级
            GameObject oldTemplate;
            if (SanitizedTemplates.TryGetValue(itemIndex, out oldTemplate))
            {
                if (oldTemplate != null)
                {
                    UnityEngine.Object.Destroy(oldTemplate);
                }
                SanitizedTemplates.Remove(itemIndex);
            }
        }

        private static void RegisterObjectCandidate(int itemIndex, int priority, GameObject sourceObj, bool isBuildableBlock, string tag)
        {
            if (itemIndex == 0 || sourceObj == null)
            {
                return;
            }
            CandidateSource c = new CandidateSource();
            c.Priority = priority;
            c.SourceObject = sourceObj;
            c.IsBuildableBlock = isBuildableBlock;
            c.SourceTag = tag;
            RegisterCandidate(itemIndex, c);
        }

        private static void RegisterMeshCandidate(int itemIndex, int priority, Mesh mesh, Material mat, string tag)
        {
            if (itemIndex == 0 || mesh == null)
            {
                return;
            }
            CandidateSource c = new CandidateSource();
            c.Priority = priority;
            c.DirectMesh = mesh;
            c.DirectMaterial = mat;
            c.IsBuildableBlock = false;
            c.SourceTag = tag;
            RegisterCandidate(itemIndex, c);
        }

        // ==================== 来源扫描实现 ====================

        private static void ScanPoolManager(PoolManager pm)
        {
            if (pm == null || pm.objectPools == null)
            {
                return;
            }

            for (int i = 0; i < pm.objectPools.Count; i++)
            {
                ObjectPool pool = pm.objectPools[i];
                if (pool == null) continue;
                GameObject prefab = pool.ObjectPrefab;
                if (prefab == null) continue;
                TryRegisterPickupPrefab(prefab, 10, "PoolManager");
            }
        }

        private static void ScanObjectSpawnerManager(ObjectSpawnerManager osm)
        {
            if (osm == null || osm.spawners == null)
            {
                return;
            }

            for (int i = 0; i < osm.spawners.Count; i++)
            {
                ObjectSpawner spawner = osm.spawners[i];
                if (spawner == null || spawner.spawnableObjects == null) continue;
                for (int j = 0; j < spawner.spawnableObjects.Count; j++)
                {
                    SpawnableFloatingObject sfo = spawner.spawnableObjects[j];
                    if (sfo == null || sfo.prefab == null) continue;
                    TryRegisterPickupPrefab(sfo.prefab, 12, "ObjectSpawner");
                }
            }
        }

        private static void TryRegisterPickupPrefab(GameObject prefab, int priority, string tag)
        {
            if (prefab == null) return;

            PickupItem pi = prefab.GetComponent<PickupItem>();
            if (pi == null)
            {
                pi = prefab.GetComponentInChildren<PickupItem>(true);
            }
            if (pi == null) return;

            // 跳过随机战利品桶/箱（它们掉落多种随机物品，不是单一物品模型）
            if (pi.dropper != null) return;
            if (pi.specificPickups != null && pi.specificPickups.Length > 0) return;

            Item_Base resolved = null;
            if (pi.itemInstance != null && pi.itemInstance.Valid && pi.itemInstance.baseItem != null)
            {
                resolved = pi.itemInstance.baseItem;
            }
            else if (pi.yieldHandler != null && pi.yieldHandler.yieldAsset != null
                && pi.yieldHandler.yieldAsset.yieldAssets != null
                && pi.yieldHandler.yieldAsset.yieldAssets.Count == 1)
            {
                Cost single = pi.yieldHandler.yieldAsset.yieldAssets[0];
                if (single != null && single.item != null)
                {
                    resolved = single.item;
                }
            }

            if (resolved != null && resolved.UniqueIndex != 0)
            {
                RegisterObjectCandidate(resolved.UniqueIndex, priority, prefab, false, tag);
            }
        }

        private static void ScanBuildablePrefabsAndEmbeddedHolders(List<Item_Base> allItems)
        {
            if (allItems == null) return;

            HashSet<int> visitedBlocks = new HashSet<int>();

            for (int i = 0; i < allItems.Count; i++)
            {
                Item_Base item = allItems[i];
                if (item == null || item.settings_buildable == null || !item.settings_buildable.HasBuildablePrefabs)
                {
                    continue;
                }

                // Priority 60: 方块自身作为可建造物品的 3D 模型
                Block primaryBlock = SelectBestBlockPrefab(item.settings_buildable);
                if (primaryBlock != null && item.UniqueIndex != 0)
                {
                    RegisterObjectCandidate(item.UniqueIndex, 60, primaryBlock.gameObject, true, "Buildable");
                }

                // 扫描方块预制体内部嵌套的原版独立物料模型（熔炉、烤架、烹饪锅、榨汁机、电池座、战利品展示板、收音机、燃料槽等）
                Block[] prefabs = item.settings_buildable.GetBlockPrefabs();
                if (prefabs == null) continue;

                for (int b = 0; b < prefabs.Length; b++)
                {
                    Block blk = prefabs[b];
                    if (blk == null) continue;
                    int blkId = blk.GetInstanceID();
                    if (!visitedBlocks.Add(blkId)) continue;

                    ScanBlockEmbeddedItemModels(blk.gameObject);
                }
            }
        }

        private static void ScanBlockEmbeddedItemModels(GameObject blockRoot)
        {
            if (blockRoot == null) return;

            // Priority 20: CookingSlot（熔炉原矿/金属锭/沙子/玻璃/火药 + 烤架生熟食物）
            if (FieldCookingSlotConnections != null)
            {
                CookingSlot[] slots = blockRoot.GetComponentsInChildren<CookingSlot>(true);
                if (slots != null)
                {
                    for (int i = 0; i < slots.Length; i++)
                    {
                        CookingSlot slot = slots[i];
                        if (slot == null) continue;
                        List<CookItemConnection> conns = FieldCookingSlotConnections.GetValue(slot) as List<CookItemConnection>;
                        if (conns == null) continue;

                        for (int c = 0; c < conns.Count; c++)
                        {
                            CookItemConnection conn = conns[c];
                            if (conn == null || conn.cookableItem == null) continue;

                            if (conn.rawItem != null && conn.cookableItem.UniqueIndex != 0)
                            {
                                RegisterObjectCandidate(conn.cookableItem.UniqueIndex, 20, conn.rawItem, false, "CookingSlot_Raw");
                            }

                            if (conn.cookedItem != null
                                && conn.cookableItem.settings_cookable != null
                                && conn.cookableItem.settings_cookable.CookingResult != null
                                && conn.cookableItem.settings_cookable.CookingResult.item != null)
                            {
                                Item_Base cookedItem = conn.cookableItem.settings_cookable.CookingResult.item;
                                if (cookedItem.UniqueIndex != 0)
                                {
                                    RegisterObjectCandidate(cookedItem.UniqueIndex, 20, conn.cookedItem, false, "CookingSlot_Cooked");
                                }
                            }
                        }
                    }
                }
            }

            // Priority 30: ItemObjectEnabler（烹饪锅/榨汁机食材、电池、战利品板）
            ScanItemObjectEnablers(blockRoot, 30, "BlockItemEnabler");

            // Priority 34: Fuel（木板、生物燃料等燃料槽独立模型）
            if (FieldFuelModels != null)
            {
                Fuel[] fuels = blockRoot.GetComponentsInChildren<Fuel>(true);
                if (fuels != null)
                {
                    for (int i = 0; i < fuels.Length; i++)
                    {
                        Fuel fuel = fuels[i];
                        if (fuel == null || fuel.fuelItem == null || fuel.fuelItem.UniqueIndex == 0) continue;
                        List<GameObject> models = FieldFuelModels.GetValue(fuel) as List<GameObject>;
                        if (models == null || models.Count == 0) continue;
                        for (int m = 0; m < models.Count; m++)
                        {
                            if (models[m] != null)
                            {
                                RegisterObjectCandidate(fuel.fuelItem.UniqueIndex, 34, models[m], false, "FuelModel");
                                break;
                            }
                        }
                    }
                }
            }

            // Priority 36: RadioPlayer 磁带独立网格与材质
            if (FieldRadioCassettes != null)
            {
                RadioPlayer[] radios = blockRoot.GetComponentsInChildren<RadioPlayer>(true);
                if (radios != null)
                {
                    for (int i = 0; i < radios.Length; i++)
                    {
                        RadioPlayer radio = radios[i];
                        if (radio == null) continue;
                        RadioPlayer.CassetteConnection[] cassettes =
                            FieldRadioCassettes.GetValue(radio) as RadioPlayer.CassetteConnection[];
                        if (cassettes == null) continue;
                        for (int c = 0; c < cassettes.Length; c++)
                        {
                            RadioPlayer.CassetteConnection cc = cassettes[c];
                            if (cc == null || cc.itemBase == null || cc.casetteMesh == null) continue;
                            RegisterMeshCandidate(cc.itemBase.UniqueIndex, 36, cc.casetteMesh, cc.material, "RadioCassette");
                        }
                    }
                }
            }
        }

        private static void ScanItemObjectEnablers(GameObject root, int priority, string tag)
        {
            if (root == null) return;
            ItemObjectEnabler[] enablers = root.GetComponentsInChildren<ItemObjectEnabler>(true);
            if (enablers == null) return;

            for (int i = 0; i < enablers.Length; i++)
            {
                ItemObjectEnabler enabler = enablers[i];
                if (enabler == null) continue;
                ItemModelConnection[] conns = enabler.GetObjectConnections();
                if (conns == null) continue;

                for (int c = 0; c < conns.Length; c++)
                {
                    ItemModelConnection mc = conns[c];
                    if (mc == null || mc.item == null || mc.model == null) continue;
                    if (mc.item.UniqueIndex != 0)
                    {
                        RegisterObjectCandidate(mc.item.UniqueIndex, priority, mc.model, false, tag);
                    }
                }
            }
        }

        private static void ScanLocalPlayer(Network_Player player)
        {
            if (player == null) return;

            // Priority 32: 玩家身上的 ItemObjectEnabler（投掷石块、捕网弹、箭矢、鲨鱼诱饵等）
            ScanItemObjectEnablers(player.gameObject, 32, "PlayerItemEnabler");

            // Priority 40: UseItemController 手持物品模型（工具、武器、餐食饮品、种子、水桶、以及本 Mod 工具）
            if (player.PlayerItemManager != null && player.PlayerItemManager.useItemController != null)
            {
                UseItemController uic = player.PlayerItemManager.useItemController;
                if (uic.allConnections != null)
                {
                    for (int i = 0; i < uic.allConnections.Count; i++)
                    {
                        RegisterUseItemConnection(uic.allConnections[i], 40);
                    }
                }

                if (GameReflection.UseItemControllerConnections != null)
                {
                    Dictionary<string, ItemConnection> dict =
                        GameReflection.UseItemControllerConnections.GetValue(uic) as Dictionary<string, ItemConnection>;
                    if (dict != null)
                    {
                        foreach (KeyValuePair<string, ItemConnection> kv in dict)
                        {
                            RegisterUseItemConnection(kv.Value, 40);
                        }
                    }
                }
            }

            // Priority 50: PlayerEquipment 穿戴装备模型（护甲、帽子、背包、脚蹼、氧气瓶、头灯）
            if (player.PlayerEquipment != null && FieldPlayerEquipmentArray != null)
            {
                Equipment[] equips = FieldPlayerEquipmentArray.GetValue(player.PlayerEquipment) as Equipment[];
                if (equips != null)
                {
                    for (int i = 0; i < equips.Length; i++)
                    {
                        Equipment eq = equips[i];
                        if (eq == null || eq.equipableItem == null || eq.equipableItem.UniqueIndex == 0) continue;

                        Equipment_Model eqModel = eq as Equipment_Model;
                        if (eqModel == null) continue;

                        Transform modelTr = null;
                        if (FieldEquipmentRemoteModel != null)
                        {
                            modelTr = FieldEquipmentRemoteModel.GetValue(eqModel) as Transform;
                        }
                        if (modelTr == null && FieldEquipmentLocalModel != null)
                        {
                            modelTr = FieldEquipmentLocalModel.GetValue(eqModel) as Transform;
                        }

                        if (modelTr != null)
                        {
                            RegisterObjectCandidate(eq.equipableItem.UniqueIndex, 50, modelTr.gameObject, false, "PlayerEquipment");
                        }
                    }
                }
            }
        }

        private static void RegisterUseItemConnection(ItemConnection conn, int priority)
        {
            if (conn == null || conn.inventoryItem == null || conn.inventoryItem.UniqueIndex == 0)
            {
                return;
            }

            GameObject modelObj = conn.obj;
            if (modelObj == null && conn.objs != null)
            {
                for (int i = 0; i < conn.objs.Count; i++)
                {
                    if (conn.objs[i] != null)
                    {
                        modelObj = conn.objs[i];
                        break;
                    }
                }
            }

            if (modelObj != null)
            {
                RegisterObjectCandidate(conn.inventoryItem.UniqueIndex, priority, modelObj, false, "UseItemController");
            }
        }

        private static Block SelectBestBlockPrefab(ItemInstance_Buildable buildable)
        {
            if (buildable == null || !buildable.HasBuildablePrefabs)
            {
                return null;
            }

            Block b = buildable.GetBlockPrefab(DPS.Floor);
            if (b != null) return b;

            b = buildable.GetBlockPrefab(0);
            if (b != null) return b;

            Block[] all = buildable.GetBlockPrefabs();
            if (all != null)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null) return all[i];
                }
            }
            return null;
        }

        // ==================== 原版玩家丢弃纸盒预制体获取 ====================

        private static GameObject FindVanillaDropboxPrefab()
        {
            if (FieldPickupDropboxStatic != null)
            {
                GameObject staticPrefab = FieldPickupDropboxStatic.GetValue(null) as GameObject;
                if (staticPrefab != null)
                {
                    return staticPrefab;
                }
            }

            PickupObjectManager pom = ComponentManager<PickupObjectManager>.Value;
            if (pom == null && FieldPickupSelf != null)
            {
                pom = FieldPickupSelf.GetValue(null) as PickupObjectManager;
            }

            if (pom != null && FieldPickupDropboxInstance != null)
            {
                GameObject instPrefab = FieldPickupDropboxInstance.GetValue(pom) as GameObject;
                if (instPrefab != null)
                {
                    return instPrefab;
                }
            }

            return null;
        }

        private static bool TryBuildDropboxTemplate()
        {
            GameObject dropboxPrefab = FindVanillaDropboxPrefab();
            if (dropboxPrefab == null)
            {
                return false;
            }

            GameObject built = BuildSanitizedTemplate(
                dropboxPrefab,
                "VanillaDropboxFallback",
                false,
                DropboxTargetMaxHorizontal,
                DropboxTargetMaxHeight,
                0.28f);

            if (IsTemplateUsable(built))
            {
                _dropboxTemplate = built;
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogInfo("[IndustrialItemVisuals] Cached vanilla dropped-item cardboard box fallback template.");
                }
                return true;
            }

            if (!_loggedMissingDropbox && IndustrialRaftPlugin.Log != null)
            {
                _loggedMissingDropbox = true;
                IndustrialRaftPlugin.Log.LogWarning("[IndustrialItemVisuals] Found PickupObjectManager.dropboxPrefab but failed to extract valid visual meshes.");
            }
            return false;
        }

        // ==================== 模板净化、静态化与包围盒归一化 ====================

        private static GameObject BuildTemplateFromCandidate(int itemIndex, CandidateSource candidate)
        {
            EnsureInitialized();
            if (candidate == null) return null;

            string label = "Item_" + itemIndex + "_" + (candidate.SourceTag ?? "Unknown");

            if (candidate.DirectMesh != null)
            {
                return BuildSanitizedMeshTemplate(candidate.DirectMesh, candidate.DirectMaterial, label);
            }

            if (candidate.SourceObject != null)
            {
                return BuildSanitizedTemplate(
                    candidate.SourceObject,
                    label,
                    candidate.IsBuildableBlock,
                    TargetMaxHorizontal,
                    TargetMaxHeight,
                    TargetMinMaxDim);
            }

            return null;
        }

        private static GameObject BuildSanitizedMeshTemplate(Mesh mesh, Material material, string label)
        {
            if (mesh == null || mesh.vertexCount <= 0)
            {
                return null;
            }

            EnsureInitialized();
            GameObject raw = new GameObject("MeshPart");
            raw.transform.SetParent(_templateRoot.transform, false);
            MeshFilter mf = raw.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = raw.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material != null
                ? material
                : ProceduralAssetFactory.CreateSolidMaterial("IR_FallbackMeshMat", Color.gray, 0.2f, 0.3f, Color.black);
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            raw.layer = 0;

            return WrapAndNormalizeClone(raw, label, TargetMaxHorizontal, TargetMaxHeight, TargetMinMaxDim);
        }

        private static GameObject BuildSanitizedTemplate(
            GameObject sourceObj,
            string label,
            bool isBuildableBlock,
            float maxHoriz,
            float maxHeight,
            float minMaxDim)
        {
            if (sourceObj == null)
            {
                return null;
            }

            EnsureInitialized();

            // 关键：直接实例化到处于 inactive 状态的 _templateRoot 下，
            // 保证 clone.activeInHierarchy == false，完全不触发任何原版脚本的 Awake()/OnEnable()/音效/网络注册！
            GameObject clone = null;
            try
            {
                clone = UnityEngine.Object.Instantiate(sourceObj, _templateRoot.transform, false);
            }
            catch (Exception ex)
            {
                if (IndustrialRaftPlugin.Log != null)
                {
                    IndustrialRaftPlugin.Log.LogWarning("[IndustrialItemVisuals] Failed to clone source for " + label + ": " + ex.Message);
                }
                return null;
            }

            if (clone == null)
            {
                return null;
            }

            Vector3 sourceBaseScale = SanitizeBaseScale(sourceObj.transform.localScale);

            clone.name = "VisualBody";
            clone.transform.localPosition = Vector3.zero;
            clone.transform.localRotation = Quaternion.identity;
            clone.transform.localScale = sourceBaseScale;
            clone.SetActive(true);

            // 1. 如果是可建造方块，先剥离动态内容物子对象（烤架里的鱼、熔炉里的矿/锭、战利品板上的动物头、燃料木板等）
            if (isBuildableBlock)
            {
                PruneBuildableDynamicSlotModels(clone);
            }

            // 2. 处理 LODGroup：只保留 LOD 0 的渲染器，避免移除 LODGroup 后多层 LOD 网格重叠渲染
            StripNonLod0Renderers(clone);

            // 3. 将活动且启用的 SkinnedMeshRenderer 静态化为 MeshFilter + MeshRenderer
            //    避免穿戴装备/手持工具的骨骼引用指向玩家骨架导致模型在传送带上被拉扯变形
            ConvertSkinnedMeshesToStatic(clone);

            // 4. 剥离所有非视觉组件（保留 Transform / MeshFilter / MeshRenderer）
            StripNonVisualComponents(clone);

            // 5. 筛选在预设默认状态下可见的 MeshRenderer；仅在非建筑项且没有任何激活网格时做一次兜底激活
            List<MeshRenderer> keptRenderers = CollectValidActiveMeshRenderers(clone, false);
            if (keptRenderers.Count == 0 && !isBuildableBlock)
            {
                keptRenderers = CollectValidActiveMeshRenderers(clone, true);
            }

            if (keptRenderers.Count == 0)
            {
                UnityEngine.Object.DestroyImmediate(clone);
                return null;
            }

            // 6. 禁用或移除未被保留的残留 MeshRenderer，避免隐藏分支在后续被意外看到
            HashSet<MeshRenderer> keptSet = new HashSet<MeshRenderer>(keptRenderers);
            MeshRenderer[] allRenderers = clone.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                MeshRenderer mr = allRenderers[i];
                if (mr == null) continue;
                if (!keptSet.Contains(mr))
                {
                    MeshFilter mf = mr.GetComponent<MeshFilter>();
                    UnityEngine.Object.DestroyImmediate(mr);
                    if (mf != null)
                    {
                        UnityEngine.Object.DestroyImmediate(mf);
                    }
                }
            }

            // 7. Layer 全部归零（修复 FirstPerson/Hand 摄像机专属层导致主视角不可见的问题），统一阴影设置
            Transform[] allTransforms = clone.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allTransforms.Length; i++)
            {
                if (allTransforms[i] != null)
                {
                    allTransforms[i].gameObject.layer = 0;
                }
            }

            for (int i = 0; i < keptRenderers.Count; i++)
            {
                MeshRenderer mr = keptRenderers[i];
                if (mr == null) continue;
                mr.enabled = true;
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
            }

            // 8. 精确计算局部包围盒并归一化居中、底面贴齐 Y = 0
            return WrapAndNormalizeClone(clone, label, maxHoriz, maxHeight, minMaxDim);
        }

        private static void PruneBuildableDynamicSlotModels(GameObject clone)
        {
            if (clone == null) return;
            Transform root = clone.transform;

            if (FieldCookingSlotConnections != null)
            {
                CookingSlot[] slots = clone.GetComponentsInChildren<CookingSlot>(true);
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] == null) continue;
                    List<CookItemConnection> conns = FieldCookingSlotConnections.GetValue(slots[i]) as List<CookItemConnection>;
                    if (conns == null) continue;
                    for (int c = 0; c < conns.Count; c++)
                    {
                        CookItemConnection cc = conns[c];
                        if (cc == null) continue;
                        DestroyIfChild(cc.rawItem, root);
                        DestroyIfChild(cc.cookedItem, root);
                    }
                }
            }

            ItemObjectEnabler[] enablers = clone.GetComponentsInChildren<ItemObjectEnabler>(true);
            for (int i = 0; i < enablers.Length; i++)
            {
                if (enablers[i] == null) continue;
                ItemModelConnection[] conns = enablers[i].GetObjectConnections();
                if (conns == null) continue;
                for (int c = 0; c < conns.Length; c++)
                {
                    if (conns[c] != null)
                    {
                        DestroyIfChild(conns[c].model, root);
                    }
                }
            }

            if (FieldFuelModels != null)
            {
                Fuel[] fuels = clone.GetComponentsInChildren<Fuel>(true);
                for (int i = 0; i < fuels.Length; i++)
                {
                    if (fuels[i] == null) continue;
                    List<GameObject> models = FieldFuelModels.GetValue(fuels[i]) as List<GameObject>;
                    if (models == null) continue;
                    for (int m = 0; m < models.Count; m++)
                    {
                        DestroyIfChild(models[m], root);
                    }
                }
            }
        }

        private static void DestroyIfChild(GameObject target, Transform root)
        {
            if (target == null || root == null || target.transform == root)
            {
                return;
            }
            if (target.transform.IsChildOf(root))
            {
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        private static void StripNonLod0Renderers(GameObject clone)
        {
            LODGroup[] lodGroups = clone.GetComponentsInChildren<LODGroup>(true);
            for (int i = 0; i < lodGroups.Length; i++)
            {
                LODGroup lg = lodGroups[i];
                if (lg == null) continue;

                LOD[] lods = lg.GetLODs();
                if (lods != null && lods.Length > 1)
                {
                    HashSet<Renderer> lod0Set = new HashSet<Renderer>();
                    if (lods[0].renderers != null)
                    {
                        for (int r = 0; r < lods[0].renderers.Length; r++)
                        {
                            if (lods[0].renderers[r] != null)
                            {
                                lod0Set.Add(lods[0].renderers[r]);
                            }
                        }
                    }

                    for (int l = 1; l < lods.Length; l++)
                    {
                        Renderer[] dropRenderers = lods[l].renderers;
                        if (dropRenderers == null) continue;
                        for (int r = 0; r < dropRenderers.Length; r++)
                        {
                            Renderer dr = dropRenderers[r];
                            if (dr != null && !lod0Set.Contains(dr))
                            {
                                MeshFilter mf = dr.GetComponent<MeshFilter>();
                                UnityEngine.Object.DestroyImmediate(dr);
                                if (mf != null)
                                {
                                    UnityEngine.Object.DestroyImmediate(mf);
                                }
                            }
                        }
                    }
                }

                UnityEngine.Object.DestroyImmediate(lg);
            }
        }

        private static void ConvertSkinnedMeshesToStatic(GameObject clone)
        {
            SkinnedMeshRenderer[] smrs = clone.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < smrs.Length; i++)
            {
                SkinnedMeshRenderer smr = smrs[i];
                if (smr == null) continue;

                bool keep = IsActiveRelativeToRoot(smr.transform, clone.transform)
                    && smr.enabled
                    && smr.sharedMesh != null
                    && smr.sharedMesh.vertexCount > 0;

                GameObject go = smr.gameObject;
                Mesh mesh = smr.sharedMesh;
                Material[] mats = smr.sharedMaterials;

                UnityEngine.Object.DestroyImmediate(smr);

                if (keep && go != null)
                {
                    MeshFilter mf = go.GetComponent<MeshFilter>();
                    if (mf == null) mf = go.AddComponent<MeshFilter>();
                    mf.sharedMesh = mesh;

                    MeshRenderer mr = go.GetComponent<MeshRenderer>();
                    if (mr == null) mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = mats;
                }
            }
        }

        private static void StripNonVisualComponents(GameObject clone)
        {
            // 先移除全部 MonoBehaviour（最多 3 轮处理 [RequireComponent] 依赖链）
            for (int pass = 0; pass < 3; pass++)
            {
                MonoBehaviour[] behaviours = clone.GetComponentsInChildren<MonoBehaviour>(true);
                if (behaviours == null || behaviours.Length == 0) break;

                int removed = 0;
                for (int i = behaviours.Length - 1; i >= 0; i--)
                {
                    if (behaviours[i] == null) continue;
                    try
                    {
                        UnityEngine.Object.DestroyImmediate(behaviours[i]);
                        removed++;
                    }
                    catch
                    {
                        // 留到下一轮依赖解除后移除
                    }
                }
                if (removed == 0) break;
            }

            // 再移除其余全部非视觉组件（Collider, Rigidbody, AudioSource, Light, ParticleSystem, Animator, Canvas 等）
            for (int pass = 0; pass < 2; pass++)
            {
                Component[] comps = clone.GetComponentsInChildren<Component>(true);
                int removed = 0;
                for (int i = comps.Length - 1; i >= 0; i--)
                {
                    Component c = comps[i];
                    if (c == null) continue;
                    if (c is Transform || c is MeshFilter || c is MeshRenderer)
                    {
                        continue;
                    }
                    try
                    {
                        UnityEngine.Object.DestroyImmediate(c);
                        removed++;
                    }
                    catch
                    {
                    }
                }
                if (removed == 0) break;
            }
        }

        private static List<MeshRenderer> CollectValidActiveMeshRenderers(GameObject clone, bool forceActivateIfInactive)
        {
            List<MeshRenderer> result = new List<MeshRenderer>();
            MeshRenderer[] mrs = clone.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < mrs.Length; i++)
            {
                MeshRenderer mr = mrs[i];
                if (mr == null) continue;

                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount <= 0)
                {
                    continue;
                }

                if (!forceActivateIfInactive)
                {
                    if (!mr.enabled || !IsActiveRelativeToRoot(mr.transform, clone.transform))
                    {
                        continue;
                    }
                }
                else
                {
                    ActivateChainToRoot(mr.transform, clone.transform);
                    mr.enabled = true;
                }

                result.Add(mr);
            }
            return result;
        }

        private static bool IsActiveRelativeToRoot(Transform t, Transform root)
        {
            Transform cur = t;
            while (cur != null)
            {
                if (!cur.gameObject.activeSelf)
                {
                    return false;
                }
                if (cur == root)
                {
                    return true;
                }
                cur = cur.parent;
            }
            return false;
        }

        private static void ActivateChainToRoot(Transform t, Transform root)
        {
            Transform cur = t;
            while (cur != null)
            {
                if (!cur.gameObject.activeSelf)
                {
                    cur.gameObject.SetActive(true);
                }
                if (cur == root)
                {
                    break;
                }
                cur = cur.parent;
            }
        }

        private static Matrix4x4 GetMatrixRelativeToRoot(Transform t, Transform root)
        {
            Matrix4x4 m = Matrix4x4.identity;
            Transform cur = t;
            while (cur != null && cur != root)
            {
                m = Matrix4x4.TRS(cur.localPosition, cur.localRotation, cur.localScale) * m;
                cur = cur.parent;
            }
            return m;
        }

        private static Vector3 SanitizeBaseScale(Vector3 s)
        {
            float x = (float.IsNaN(s.x) || float.IsInfinity(s.x) || Mathf.Abs(s.x) < 1e-4f) ? 1f : s.x;
            float y = (float.IsNaN(s.y) || float.IsInfinity(s.y) || Mathf.Abs(s.y) < 1e-4f) ? 1f : s.y;
            float z = (float.IsNaN(s.z) || float.IsInfinity(s.z) || Mathf.Abs(s.z) < 1e-4f) ? 1f : s.z;
            return new Vector3(x, y, z);
        }

        private static GameObject WrapAndNormalizeClone(
            GameObject clone,
            string label,
            float maxHoriz,
            float maxHeight,
            float minMaxDim)
        {
            Vector3 baseScale = SanitizeBaseScale(clone.transform.localScale);
            MeshRenderer[] mrs = clone.GetComponentsInChildren<MeshRenderer>(true);
            Vector3 min = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
            Vector3 max = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
            bool hasBounds = false;

            for (int i = 0; i < mrs.Length; i++)
            {
                MeshRenderer mr = mrs[i];
                if (mr == null || !mr.enabled || !IsActiveRelativeToRoot(mr.transform, clone.transform))
                {
                    continue;
                }
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount <= 0)
                {
                    continue;
                }

                Bounds b = mf.sharedMesh.bounds;
                Vector3 bMin = b.min;
                Vector3 bMax = b.max;
                Matrix4x4 rel = GetMatrixRelativeToRoot(mr.transform, clone.transform);

                for (int cx = 0; cx < 2; cx++)
                {
                    float x = (cx == 0) ? bMin.x : bMax.x;
                    for (int cy = 0; cy < 2; cy++)
                    {
                        float y = (cy == 0) ? bMin.y : bMax.y;
                        for (int cz = 0; cz < 2; cz++)
                        {
                            float z = (cz == 0) ? bMin.z : bMax.z;
                            Vector3 p = Vector3.Scale(rel.MultiplyPoint3x4(new Vector3(x, y, z)), baseScale);
                            if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z)
                                || float.IsInfinity(p.x) || float.IsInfinity(p.y) || float.IsInfinity(p.z))
                            {
                                continue;
                            }
                            if (p.x < min.x) min.x = p.x;
                            if (p.y < min.y) min.y = p.y;
                            if (p.z < min.z) min.z = p.z;
                            if (p.x > max.x) max.x = p.x;
                            if (p.y > max.y) max.y = p.y;
                            if (p.z > max.z) max.z = p.z;
                            hasBounds = true;
                        }
                    }
                }
            }

            if (!hasBounds)
            {
                UnityEngine.Object.DestroyImmediate(clone);
                return null;
            }

            Vector3 size = max - min;
            float horiz = Mathf.Max(size.x, size.z);
            float height = size.y;
            float maxDim = Mathf.Max(horiz, height);
            if (maxDim < 1e-4f || float.IsNaN(maxDim) || float.IsInfinity(maxDim))
            {
                UnityEngine.Object.DestroyImmediate(clone);
                return null;
            }

            // 保持原版自然比例：超大物件等比缩小至传送带包络，超小物件温和放大至清晰可见，中等物件保持 1:1
            float scale = 1f;
            if (horiz > maxHoriz)
            {
                scale = Mathf.Min(scale, maxHoriz / horiz);
            }
            if (height > maxHeight)
            {
                scale = Mathf.Min(scale, maxHeight / height);
            }
            if (maxDim * scale < minMaxDim)
            {
                float up = minMaxDim / maxDim;
                float cap = MaxUpscaleFactor;
                if (horiz > 1e-4f) cap = Mathf.Min(cap, maxHoriz / horiz);
                if (height > 1e-4f) cap = Mathf.Min(cap, maxHeight / height);
                scale = Mathf.Min(up, cap);
            }

            if (scale <= 1e-4f || float.IsNaN(scale) || float.IsInfinity(scale))
            {
                scale = 1f;
            }

            Vector3 center = (min + max) * 0.5f;

            GameObject template = new GameObject("Template_" + label);
            template.transform.SetParent(_templateRoot.transform, false);
            template.transform.localPosition = Vector3.zero;
            template.transform.localRotation = Quaternion.identity;
            template.transform.localScale = Vector3.one;
            template.layer = 0;

            clone.transform.SetParent(template.transform, false);
            clone.transform.localRotation = Quaternion.identity;
            clone.transform.localScale = baseScale * scale;
            clone.transform.localPosition = new Vector3(-center.x * scale, -min.y * scale, -center.z * scale);

            return template;
        }

        private static bool IsTemplateUsable(GameObject template)
        {
            if (template == null)
            {
                return false;
            }
            MeshRenderer[] mrs = template.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < mrs.Length; i++)
            {
                if (mrs[i] != null && mrs[i].enabled)
                {
                    MeshFilter mf = mrs[i].GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null && mf.sharedMesh.vertexCount > 0)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
