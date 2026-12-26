using System;
using System.Collections.Generic;
using System.Reflection;
using IndustrialRaft.Core;

namespace IndustrialRaft.Compat
{
    /// <summary>
    /// Raft 原版私有字段与方法的统一反射适配层。
    /// 将全项目散落在各模块的反射收口于此，并在插件启动时执行一次性自检告警，
    /// 避免游戏更新或第三方 Mod 改动导致运行时静默失效或空引用。
    /// </summary>
    public static class GameReflection
    {
        private const BindingFlags InstancePrivate = BindingFlags.Instance | BindingFlags.NonPublic;
        private const BindingFlags InstanceAny = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;

        private static bool _validated;

        // ==================== 物品与手持挂点 ====================
        public static readonly FieldInfo ItemManagerAllAvailableItems =
            typeof(ItemManager).GetField("allAvailableItems", StaticPrivate);
        public static readonly FieldInfo RecipeAmountToCraft =
            typeof(ItemInstance_Recipe).GetField("amountToCraft", InstancePrivate);
        public static readonly FieldInfo RecipeHiddenInResearchTable =
            typeof(ItemInstance_Recipe).GetField("_hiddenInResearchTable", InstancePrivate);
        public static readonly FieldInfo BuildableBlockPrefabs =
            typeof(ItemInstance_Buildable).GetField("blockPrefabs", InstancePrivate);
        public static readonly FieldInfo ItemBaseBarGradient =
            typeof(Item_Base).GetField("barGradient", InstancePrivate);
        public static readonly FieldInfo UseItemControllerConnections =
            typeof(UseItemController).GetField("connectionDictionary", InstancePrivate);
        public static readonly FieldInfo UseItemControllerPlayerNetwork =
            typeof(UseItemController).GetField("playerNetwork", InstancePrivate);

        // ==================== 电动工具与动画 ====================
        public static readonly FieldInfo AnimEventCallerConnections =
            typeof(AnimationEventCaller).GetField("connections", InstancePrivate);
        public static readonly FieldInfo MeleeWeaponDamage =
            typeof(MeleeWeapon).GetField("damage", InstancePrivate);
        public static readonly FieldInfo MeleeWeaponAttackRange =
            typeof(MeleeWeapon).GetField("attackRange", InstancePrivate);
        public static readonly FieldInfo MeleeWeaponSphereRadius =
            typeof(MeleeWeapon).GetField("sphereRadius", InstancePrivate);
        public static readonly FieldInfo BowAnimator =
            typeof(ThrowableComponent_Bow).GetField("bowAnimator", InstancePrivate);
        public static readonly FieldInfo ThrowableModelEnabler =
            typeof(ThrowableComponent).GetField("throwableModelEnabler", InstancePrivate);
        public static readonly FieldInfo ThrowableThrowForce =
            typeof(ThrowableComponent).GetField("throwForce", InstancePrivate);
        public static readonly FieldInfo ChargeMeterSpeed =
            typeof(ChargeMeter).GetField("chargeSpeed", InstancePrivate);
        public static readonly FieldInfo ShovelUseRange =
            typeof(Shovel).GetField("useRange", InstancePrivate);
        public static readonly FieldInfo ShovelTreasurePointManager =
            typeof(Shovel).GetField("treasurePointManager", InstancePrivate);
        public static readonly FieldInfo UseableItemChannelTime =
            typeof(UseableItem).GetField("originItemChannelTime", InstancePrivate);
        public static readonly FieldInfo AxePlayerNetwork =
            typeof(Axe).GetField("playerNetwork", InstancePrivate);
        public static readonly FieldInfo AxeCanvas =
            typeof(Axe).GetField("canvas", InstancePrivate);

        // ==================== 船体推进与建造 ====================
        public static readonly FieldInfo RaftVelocityMotorDirection =
            typeof(RaftVelocityManager).GetField("motorDirection", StaticPrivate);
        public static readonly MethodInfo RaftVelocityRecalculateMotors =
            typeof(RaftVelocityManager).GetMethod("RecalculateMotors", StaticPrivate);
        public static readonly MethodInfo AnchorStationaryUse =
            typeof(Anchor_Stationary).GetMethod("Use", InstancePrivate);
        public static readonly MethodInfo EngineControlsSetAnchorState =
            typeof(EngineControls).GetMethod("SetAnchorState", InstancePrivate);
        public static readonly FieldInfo BlockCreatorSelectedBlock =
            typeof(BlockCreator).GetField("selectedBlock", InstanceAny);
        public static readonly FieldInfo SOBlockQuadTypeAcceptableBlocks =
            typeof(SO_BlockQuadType).GetField("acceptableBlockTypes", InstancePrivate);
        public static readonly FieldInfo BlockQuadCollider =
            typeof(BlockQuad).GetField("quadCollider", InstancePrivate);
        public static readonly FieldInfo BuildMenuBuildPanel =
            typeof(BuildMenu).GetField("buildPanel", InstancePrivate);
        public static readonly FieldInfo BuildMenuSelectBlockItem =
            typeof(BuildMenuItem_SelectBlock).GetField("buildableItem", InstancePrivate);
        public static readonly FieldInfo BuildMenuSelectBlockIcon =
            typeof(BuildMenuItem_SelectBlock).GetField("icon", InstancePrivate);
        public static readonly MethodInfo BuildMenuSelectBlockRefreshIcon =
            typeof(BuildMenuItem_SelectBlock).GetMethod("RefreshIcon", InstanceAny);
        public static readonly FieldInfo BuildMenuSelectBlockSubCategory =
            typeof(BuildMenuItem_SelectBlock).GetField("subCategory", InstancePrivate);
        public static readonly FieldInfo BuildMenuSelectBlockMenu =
            typeof(BuildMenuItem_SelectBlock).GetField("buildMenu", StaticPrivate);
        public static readonly FieldInfo BuildMenuSelectSubCategoryItem =
            typeof(BuildMenuItem_SelectSubCategory).GetField("buildableItem", InstancePrivate);
        public static readonly FieldInfo BuildMenuSelectSubCategoryVerticalParent =
            typeof(BuildMenuItem_SelectSubCategory).GetField("verticalParent", InstancePrivate);
        public static readonly MethodInfo StorageSmallUpdateFillRenderers =
            typeof(Storage_Small).GetMethod("UpdateStorageFillRenderers", InstancePrivate);

        // ==================== 电网与原版电器 ====================
        public static readonly FieldInfo BatteryHolderRenderer =
            typeof(Battery).GetField("batteryHolderRenderer", InstancePrivate);
        public static readonly FieldInfo BatteryMaterialPropertyBlock =
            typeof(Battery).GetField("mpb", InstancePrivate);
        public static readonly FieldInfo ItemObjectEnablerConnections =
            typeof(ItemObjectEnabler).GetField("itemConnections", InstancePrivate);

        public static readonly FieldInfo WindTurbineChargesPerTick =
            typeof(WindTurbine).GetField("batteryChargesPerTick", InstancePrivate);
        public static readonly FieldInfo WindTurbineRechargeTimer =
            typeof(WindTurbine).GetField("rechargeTimer", InstancePrivate);
        public static readonly FieldInfo WindTurbineEfficiency =
            typeof(WindTurbine).GetField("efficiancy", InstancePrivate); // 原版字段拼写即为 efficiancy
        public static readonly FieldInfo WindTurbineHasBeenPlaced =
            typeof(WindTurbine).GetField("hasBeenPlaced", InstancePrivate);

        public static readonly FieldInfo BatteryChargerHasBeenPlaced =
            typeof(BatteryCharger).GetField("hasBeenPlaced", InstancePrivate);

        public static readonly MethodInfo CookingStandRawItemIsOnSlot =
            typeof(Block_CookingStand).GetMethod("RawItemIsOnSlot", InstancePrivate);
        public static readonly FieldInfo SmelterBatteryUsesPerMin =
            typeof(Block_CookingStand_Smelter).GetField("batteryUsesPerMin", InstancePrivate);
        public static readonly FieldInfo JuicerBatteryUsesPerMin =
            typeof(CookingTable_Juicer).GetField("batteryUsesPerMin", InstancePrivate);
        public static readonly FieldInfo ElectricPurifierDrainPerPump =
            typeof(Electric_Purifier).GetField("batteryDrainPerPump", InstancePrivate);
        public static readonly FieldInfo ExtractorProcessCooldown =
            typeof(Placeable_Extractor).GetField("processCooldown", InstancePrivate);
        public static readonly FieldInfo ExtractorDrainAtMerge =
            typeof(Placeable_Extractor).GetField("processingTankDrainAtMerge", InstancePrivate);
        public static readonly FieldInfo SprinklerWaterInterval =
            typeof(Sprinkler).GetField("waterInterval", InstancePrivate);
        public static readonly FieldInfo SprinklerUsesPerPlot =
            typeof(Sprinkler).GetField("batteryUsesPerPlot", InstancePrivate);
        public static readonly FieldInfo SprinklerCenterPoint =
            typeof(Sprinkler).GetField("findGrassPlotCenterPoint", InstancePrivate);
        public static readonly FieldInfo SprinklerWaterableLayer =
            typeof(Sprinkler).GetField("waterableLayer", InstancePrivate);

        // ==================== 烹饪锅燃料槽（电磁炉接入） ====================
        public static readonly FieldInfo FuelCount =
            typeof(Fuel).GetField("fuelCount", InstancePrivate);
        public static readonly FieldInfo FuelBurningFuel =
            typeof(Fuel).GetField("burningFuel", InstancePrivate);
        public static readonly FieldInfo FuelModels =
            typeof(Fuel).GetField("fuelModels", InstancePrivate);
        public static readonly FieldInfo FuelParticleSystem =
            typeof(Fuel).GetField("particleSystem", InstancePrivate);
        public static readonly FieldInfo FuelParticleController =
            typeof(Fuel).GetField("particleController", InstancePrivate);
        public static readonly FieldInfo FuelEventEmitter =
            typeof(Fuel).GetField("eventEmitter", InstancePrivate);

        // ==================== 原版水管弯管图集（SO_TileBitmask） ====================
        public static readonly FieldInfo TileBitmaskMeshes =
            typeof(SO_TileBitmask).GetField("bitmaskMeshes", InstanceAny);
        public static readonly FieldInfo TileBitmaskConnIndex =
            typeof(TileBitmaskConnection).GetField("bitmaskIndex", InstanceAny);
        public static readonly FieldInfo TileBitmaskConnMeshes =
            typeof(TileBitmaskConnection).GetField("meshes", InstanceAny);
        public static readonly FieldInfo TileBitmaskConnEuler =
            typeof(TileBitmaskConnection).GetField("eulerRotation", InstanceAny);

        // ==================== 原版物品 3D 模型解析 ====================
        public static readonly FieldInfo PickupObjectManagerDropboxStatic =
            typeof(PickupObjectManager).GetField("dropboxPrefabStatic", StaticPrivate);
        public static readonly FieldInfo PickupObjectManagerDropboxInstance =
            typeof(PickupObjectManager).GetField("dropboxPrefab", InstancePrivate);
        public static readonly FieldInfo PickupObjectManagerSelf =
            typeof(PickupObjectManager).GetField("self", StaticPrivate);
        public static readonly FieldInfo CookingSlotItemConnections =
            typeof(CookingSlot).GetField("itemConnections", InstancePrivate);
        public static readonly FieldInfo RadioPlayerCassetteConnections =
            typeof(RadioPlayer).GetField("cassetteConnections", InstancePrivate);
        public static readonly FieldInfo PlayerEquipmentArray =
            typeof(PlayerEquipment).GetField("equipment", InstancePrivate);
        public static readonly FieldInfo EquipmentModelRemote =
            typeof(Equipment_Model).GetField("remoteModel", InstancePrivate);
        public static readonly FieldInfo EquipmentModelLocal =
            typeof(Equipment_Model).GetField("localModel", InstancePrivate);

        // ==================== 植物与转基因 ====================
        public static readonly FieldInfo SeagullTargetCropplot =
            typeof(Seagull).GetField("targetCropplot", InstanceAny);
        public static readonly FieldInfo PlantationSlotHasWater =
            typeof(PlantationSlot).GetField("hasWater", InstanceAny);

        // ==================== 汤伽罗瓦机器人模型复用（ButlerBot） ====================
        public static readonly FieldInfo NetworkHostEntitiesPrefabs =
            typeof(Network_Host_Entities).GetField("AINetworkBehaviourPrefabs", InstancePrivate);
        public static readonly FieldInfo ButlerBotScreenNormal =
            typeof(AI_StateMachine_ButlerBot).GetField("screen_Normal", InstancePrivate);
        public static readonly FieldInfo ButlerBotScreenHelp =
            typeof(AI_StateMachine_ButlerBot).GetField("screen_Help", InstancePrivate);
        public static readonly FieldInfo ButlerBotScreenDamaged =
            typeof(AI_StateMachine_ButlerBot).GetField("screen_Damaged", InstancePrivate);
        public static readonly FieldInfo ButlerBotScreenStunned =
            typeof(AI_StateMachine_ButlerBot).GetField("screen_Stunned", InstancePrivate);
        public static readonly FieldInfo ButlerBotTracksRenderer =
            typeof(AI_StateMachine_ButlerBot).GetField("tracksRenderer", InstancePrivate);

        /// <summary>
        /// 启动期一次性自检：验证全部原版反射绑定是否就绪，缺失时打印明确告警。
        /// </summary>
        public static void ValidateAll()
        {
            if (_validated)
            {
                return;
            }
            _validated = true;

            List<string> missing = new List<string>();
            CheckMember(ItemManagerAllAvailableItems, "ItemManager.allAvailableItems", missing);
            CheckMember(RecipeAmountToCraft, "ItemInstance_Recipe.amountToCraft", missing);
            CheckMember(BuildableBlockPrefabs, "ItemInstance_Buildable.blockPrefabs", missing);
            CheckMember(ItemBaseBarGradient, "Item_Base.barGradient", missing);
            CheckMember(UseItemControllerConnections, "UseItemController.connectionDictionary", missing);
            CheckMember(UseItemControllerPlayerNetwork, "UseItemController.playerNetwork", missing);

            CheckMember(AnimEventCallerConnections, "AnimationEventCaller.connections", missing);
            CheckMember(MeleeWeaponDamage, "MeleeWeapon.damage", missing);
            CheckMember(MeleeWeaponAttackRange, "MeleeWeapon.attackRange", missing);
            CheckMember(MeleeWeaponSphereRadius, "MeleeWeapon.sphereRadius", missing);
            CheckMember(BowAnimator, "ThrowableComponent_Bow.bowAnimator", missing);
            CheckMember(ThrowableModelEnabler, "ThrowableComponent.throwableModelEnabler", missing);
            CheckMember(ThrowableThrowForce, "ThrowableComponent.throwForce", missing);
            CheckMember(ChargeMeterSpeed, "ChargeMeter.chargeSpeed", missing);
            CheckMember(ShovelUseRange, "Shovel.useRange", missing);
            CheckMember(ShovelTreasurePointManager, "Shovel.treasurePointManager", missing);
            CheckMember(UseableItemChannelTime, "UseableItem.originItemChannelTime", missing);
            CheckMember(AxePlayerNetwork, "Axe.playerNetwork", missing);
            CheckMember(AxeCanvas, "Axe.canvas", missing);

            CheckMember(RaftVelocityMotorDirection, "RaftVelocityManager.motorDirection", missing);
            CheckMember(RaftVelocityRecalculateMotors, "RaftVelocityManager.RecalculateMotors", missing);
            CheckMember(BlockCreatorSelectedBlock, "BlockCreator.selectedBlock", missing);
            CheckMember(SOBlockQuadTypeAcceptableBlocks, "SO_BlockQuadType.acceptableBlockTypes", missing);
            CheckMember(BlockQuadCollider, "BlockQuad.quadCollider", missing);
            CheckMember(BuildMenuBuildPanel, "BuildMenu.buildPanel", missing);
            CheckMember(BuildMenuSelectBlockItem, "BuildMenuItem_SelectBlock.buildableItem", missing);
            CheckMember(BuildMenuSelectBlockIcon, "BuildMenuItem_SelectBlock.icon", missing);
            CheckMember(BuildMenuSelectBlockRefreshIcon, "BuildMenuItem_SelectBlock.RefreshIcon", missing);
            CheckMember(BuildMenuSelectBlockSubCategory, "BuildMenuItem_SelectBlock.subCategory", missing);
            CheckMember(BuildMenuSelectBlockMenu, "BuildMenuItem_SelectBlock.buildMenu", missing);
            CheckMember(BuildMenuSelectSubCategoryItem, "BuildMenuItem_SelectSubCategory.buildableItem", missing);
            CheckMember(BuildMenuSelectSubCategoryVerticalParent, "BuildMenuItem_SelectSubCategory.verticalParent", missing);
            CheckMember(StorageSmallUpdateFillRenderers, "Storage_Small.UpdateStorageFillRenderers", missing);

            CheckMember(BatteryHolderRenderer, "Battery.batteryHolderRenderer", missing);
            CheckMember(BatteryMaterialPropertyBlock, "Battery.mpb", missing);
            CheckMember(ItemObjectEnablerConnections, "ItemObjectEnabler.itemConnections", missing);
            CheckMember(WindTurbineChargesPerTick, "WindTurbine.batteryChargesPerTick", missing);
            CheckMember(WindTurbineRechargeTimer, "WindTurbine.rechargeTimer", missing);
            CheckMember(WindTurbineEfficiency, "WindTurbine.efficiancy", missing);
            CheckMember(WindTurbineHasBeenPlaced, "WindTurbine.hasBeenPlaced", missing);
            CheckMember(BatteryChargerHasBeenPlaced, "BatteryCharger.hasBeenPlaced", missing);
            CheckMember(CookingStandRawItemIsOnSlot, "Block_CookingStand.RawItemIsOnSlot", missing);
            CheckMember(SmelterBatteryUsesPerMin, "Block_CookingStand_Smelter.batteryUsesPerMin", missing);
            CheckMember(JuicerBatteryUsesPerMin, "CookingTable_Juicer.batteryUsesPerMin", missing);
            CheckMember(ElectricPurifierDrainPerPump, "Electric_Purifier.batteryDrainPerPump", missing);
            CheckMember(ExtractorProcessCooldown, "Placeable_Extractor.processCooldown", missing);
            CheckMember(ExtractorDrainAtMerge, "Placeable_Extractor.processingTankDrainAtMerge", missing);
            CheckMember(SprinklerWaterInterval, "Sprinkler.waterInterval", missing);
            CheckMember(SprinklerUsesPerPlot, "Sprinkler.batteryUsesPerPlot", missing);
            CheckMember(SprinklerCenterPoint, "Sprinkler.findGrassPlotCenterPoint", missing);
            CheckMember(SprinklerWaterableLayer, "Sprinkler.waterableLayer", missing);

            CheckMember(FuelCount, "Fuel.fuelCount", missing);
            CheckMember(FuelBurningFuel, "Fuel.burningFuel", missing);
            CheckMember(FuelModels, "Fuel.fuelModels", missing);
            CheckMember(FuelParticleSystem, "Fuel.particleSystem", missing);
            CheckMember(FuelParticleController, "Fuel.particleController", missing);
            CheckMember(FuelEventEmitter, "Fuel.eventEmitter", missing);

            CheckMember(TileBitmaskMeshes, "SO_TileBitmask.bitmaskMeshes", missing);
            CheckMember(TileBitmaskConnIndex, "TileBitmaskConnection.bitmaskIndex", missing);
            CheckMember(TileBitmaskConnMeshes, "TileBitmaskConnection.meshes", missing);
            CheckMember(TileBitmaskConnEuler, "TileBitmaskConnection.eulerRotation", missing);

            CheckMember(PickupObjectManagerDropboxStatic, "PickupObjectManager.dropboxPrefabStatic", missing);
            CheckMember(PickupObjectManagerDropboxInstance, "PickupObjectManager.dropboxPrefab", missing);
            CheckMember(PickupObjectManagerSelf, "PickupObjectManager.self", missing);
            CheckMember(CookingSlotItemConnections, "CookingSlot.itemConnections", missing);
            CheckMember(RadioPlayerCassetteConnections, "RadioPlayer.cassetteConnections", missing);
            CheckMember(PlayerEquipmentArray, "PlayerEquipment.equipment", missing);
            CheckMember(EquipmentModelRemote, "Equipment_Model.remoteModel", missing);
            CheckMember(EquipmentModelLocal, "Equipment_Model.localModel", missing);
            CheckMember(AnchorStationaryUse, "Anchor_Stationary.Use", missing);
            CheckMember(EngineControlsSetAnchorState, "EngineControls.SetAnchorState", missing);
            CheckMember(SeagullTargetCropplot, "Seagull.targetCropplot", missing);
            CheckMember(PlantationSlotHasWater, "PlantationSlot.hasWater", missing);
            CheckMember(NetworkHostEntitiesPrefabs, "Network_Host_Entities.AINetworkBehaviourPrefabs", missing);
            CheckMember(ButlerBotScreenNormal, "AI_StateMachine_ButlerBot.screen_Normal", missing);
            CheckMember(ButlerBotScreenHelp, "AI_StateMachine_ButlerBot.screen_Help", missing);
            CheckMember(ButlerBotScreenStunned, "AI_StateMachine_ButlerBot.screen_Stunned", missing);
            CheckMember(ButlerBotTracksRenderer, "AI_StateMachine_ButlerBot.tracksRenderer", missing);

            if (!ModLog.IsInitialized)
            {
                return;
            }

            if (missing.Count > 0)
            {
                ModLog.Warning(string.Format(
                    "[IndustrialRaft.Compat] Reflection self-check found {0} missing vanilla member(s): {1}",
                    missing.Count, string.Join(", ", missing.ToArray())));
            }
            else
            {
                ModLog.Info("[IndustrialRaft.Compat] Reflection self-check passed (all vanilla bindings verified).");
            }
        }

        private static void CheckMember(MemberInfo member, string label, List<string> missing)
        {
            if (member == null)
            {
                missing.Add(label);
            }
        }
    }
}
