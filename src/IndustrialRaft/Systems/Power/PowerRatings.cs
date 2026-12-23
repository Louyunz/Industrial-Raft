using System.Reflection;
using IndustrialRaft.Compat;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems.Config;
using UnityEngine;

namespace IndustrialRaft.Systems
{
    /// <summary>
    /// 基于原版 Raft 电池耐久消耗/充电速率（Uses/min）换算的工业功率评估器：
    /// 基准换算：10 W = 1 BatteryUse / min（标准电池 50 Uses，钛电池 100 Uses）。
    /// 所有原版设备的功率均优先从运行时的实际序列化字段动态读取，保证与原版数值严格一致。
    /// </summary>
    public static class PowerRatings
    {
        public static float WattsPerUsePerMin
        {
            get
            {
                PowerGridConfig cfg = GameConfigStore.GetPowerGridConfig();
                return cfg != null ? cfg.WattsPerUsePerMin : 0f;
            }
        }

        public static float PrototypeGeneratorBaseW
        {
            get
            {
                PrototypeGeneratorConfig cfg = GameConfigStore.GetPrototypeGeneratorConfig();
                return cfg != null ? cfg.BaseOutputW : 0f;
            }
        }

        private static float UnknownVanillaConsumerFallbackW
        {
            get
            {
                PowerGridConfig cfg = GameConfigStore.GetPowerGridConfig();
                return cfg != null ? cfg.UnknownVanillaConsumerFallbackW : 0f;
            }
        }

        // 统一委托给 Compat/GameReflection（含启动期自检）
        private static readonly FieldInfo WindChargesPerTickField = GameReflection.WindTurbineChargesPerTick;
        private static readonly FieldInfo WindRechargeTimerField = GameReflection.WindTurbineRechargeTimer;
        private static readonly FieldInfo WindEfficiencyField = GameReflection.WindTurbineEfficiency;
        private static readonly FieldInfo WindPlacedField = GameReflection.WindTurbineHasBeenPlaced;

        private static readonly FieldInfo ChargerPlacedField = GameReflection.BatteryChargerHasBeenPlaced;

        private static readonly MethodInfo CookingStandRawItemMethod = GameReflection.CookingStandRawItemIsOnSlot;
        private static readonly FieldInfo SmelterUsesPerMinField = GameReflection.SmelterBatteryUsesPerMin;
        private static readonly FieldInfo JuicerUsesPerMinField = GameReflection.JuicerBatteryUsesPerMin;
        private static readonly FieldInfo PurifierDrainField = GameReflection.ElectricPurifierDrainPerPump;
        private static readonly FieldInfo ExtractorCooldownField = GameReflection.ExtractorProcessCooldown;
        private static readonly FieldInfo ExtractorDrainAtMergeField = GameReflection.ExtractorDrainAtMerge;
        private static readonly FieldInfo SprinklerIntervalField = GameReflection.SprinklerWaterInterval;
        private static readonly FieldInfo SprinklerUsesPerPlotField = GameReflection.SprinklerUsesPerPlot;
        private static readonly FieldInfo SprinklerCenterField = GameReflection.SprinklerCenterPoint;
        private static readonly FieldInfo SprinklerLayerField = GameReflection.SprinklerWaterableLayer;

        public static bool IsGeneratorEndpoint(PowerEndpoint ep)
        {
            if (!ep.IsValid)
            {
                return false;
            }
            if (ep.Kind == PowerEndpointKind.PrototypeGenerator
                || ep.Kind == PowerEndpointKind.IndustrialWindTurbine
                || ep.Kind == PowerEndpointKind.SolarPanel
                || ep.Kind == PowerEndpointKind.BiofuelTurbine)
            {
                return true;
            }
            if (ep.Kind == PowerEndpointKind.Battery && ep.Battery != null)
            {
                return ep.IsWindTurbineSlot() || ep.IsBatteryChargerSlot();
            }
            return false;
        }

        /// <summary>
        /// 获取发电端点的当前发电功率（W）与额定最大功率（W）。
        /// </summary>
        public static float GetGeneratorOutputW(PowerEndpoint ep, out float ratedMaxW)
        {
            ratedMaxW = 0f;
            if (!ep.IsValid)
            {
                return 0f;
            }

            // 1. 工业原型电机
            if (ep.Kind == PowerEndpointKind.PrototypeGenerator && ep.Generator != null)
            {
                int gear = ep.Generator.SpeedGear;
                float gearScale = gear > 0 ? (float)gear : 1f;
                ratedMaxW = PrototypeGeneratorBaseW * gearScale;
                return ep.Generator.IsRunning ? PrototypeGeneratorBaseW * ep.Generator.SpeedMultiplier : 0f;
            }

            // 1b. 工业风力发电机（免燃料基础电源）
            if (ep.Kind == PowerEndpointKind.IndustrialWindTurbine && ep.WindTurbine != null)
            {
                ratedMaxW = ep.WindTurbine.RatedMaxOutputW;
                return (ep.WindTurbine.IsPlaced && ep.WindTurbine.IsEnabled)
                    ? ep.WindTurbine.CurrentAvailableOutputW
                    : 0f;
            }

            // 1c. 工业太阳能光伏板（日间动态发电，夜间 0W）
            if (ep.Kind == PowerEndpointKind.SolarPanel && ep.SolarPanel != null)
            {
                ratedMaxW = ep.SolarPanel.PeakOutputW;
                return (ep.SolarPanel.IsPlaced && ep.SolarPanel.IsEnabled)
                    ? ep.SolarPanel.CurrentAvailableOutputW
                    : 0f;
            }

            // 1d. 高功率生物燃料涡轮发电机
            if (ep.Kind == PowerEndpointKind.BiofuelTurbine && ep.BiofuelTurbine != null)
            {
                ratedMaxW = ep.BiofuelTurbine.RatedOutputW;
                return ep.BiofuelTurbine.IsRunning ? ep.BiofuelTurbine.RatedOutputW : 0f;
            }

            if (ep.Kind != PowerEndpointKind.Battery || ep.Battery == null)
            {
                return 0f;
            }

            // 2. 原版风力涡轮机（每个电池槽按原版高度效率与充率提供独立发电量）
            WindTurbine turbine = ep.Battery.GetComponentInParent<WindTurbine>();
            if (turbine != null)
            {
                bool placed = true;
                if (WindPlacedField != null)
                {
                    placed = (bool)WindPlacedField.GetValue(turbine);
                }

                float efficiency = 0.33f;
                if (WindEfficiencyField != null)
                {
                    float eff = (float)WindEfficiencyField.GetValue(turbine);
                    if (eff > 0.01f)
                    {
                        efficiency = eff;
                    }
                }

                int chargesPerTick = 1;
                if (WindChargesPerTickField != null)
                {
                    int c = (int)WindChargesPerTickField.GetValue(turbine);
                    if (c > 0) chargesPerTick = c;
                }

                float cooldown = 20f;
                if (WindRechargeTimerField != null)
                {
                    TimerEventer timer = WindRechargeTimerField.GetValue(turbine) as TimerEventer;
                    if (timer != null && timer.GetCooldown() > 0.1f)
                    {
                        cooldown = timer.GetCooldown();
                    }
                }

                float maxSlotUsesPerMin = (chargesPerTick * 60f) / cooldown;
                ratedMaxW = Mathf.Max(10f, Mathf.Round(maxSlotUsesPerMin * WattsPerUsePerMin));
                float curSlotW = Mathf.Max(5f, Mathf.Round(maxSlotUsesPerMin * efficiency * WattsPerUsePerMin));
                return placed ? curSlotW : 0f;
            }

            // 3. 原版生物燃料电池充电器（有生物燃料时每槽按 chargePerFuelTick / chargeTriggerRate 发电）
            BatteryCharger charger = ep.Battery.GetComponentInParent<BatteryCharger>();
            if (charger != null)
            {
                bool placed = true;
                if (ChargerPlacedField != null)
                {
                    placed = (bool)ChargerPlacedField.GetValue(charger);
                }

                int chargePerTick = charger.chargePerFuelTick > 0 ? charger.chargePerFuelTick : 4;
                float triggerRate = charger.chargeTriggerRate > 0.1f ? charger.chargeTriggerRate : 10f;
                float usesPerMin = (chargePerTick * 60f) / triggerRate;
                ratedMaxW = Mathf.Max(20f, Mathf.Round(usesPerMin * WattsPerUsePerMin));

                bool hasBiofuel = charger.fuelTank != null && charger.fuelTank.CurrentTankAmount > 0.001f;
                return (placed && hasBiofuel) ? ratedMaxW : 0f;
            }

            return 0f;
        }

        /// <summary>
        /// 评估一个原版用电器电池槽的额定运行功率（W）与当前是否正在请求运行（不依赖 CanGiveElectricity，防止跳闸振荡）。
        /// </summary>
        public static void EvaluateConsumer(
            Battery bat,
            out float ratedActiveW,
            out bool isDemandingPower,
            out string machineName)
        {
            ratedActiveW = 0f;
            isDemandingPower = false;
            machineName = IndustrialRaft.Utils.LocalizationStore.T("hud.vanilla.consumer_default");

            if (bat == null)
            {
                return;
            }

            // 排除发电机电池槽
            if (bat.GetComponentInParent<WindTurbine>() != null || bat.GetComponentInParent<BatteryCharger>() != null)
            {
                return;
            }

            // 1. 电动烤架 / 电动熔炉（Block_CookingStand_Electric）
            Block_CookingStand_Electric electricStand = bat.GetComponentInParent<Block_CookingStand_Electric>();
            if (electricStand != null)
            {
                machineName = GetBlockDisplayName(electricStand, IndustrialRaft.Utils.LocalizationStore.T("hud.vanilla.cooking_electric"));
                // 原版 Battery.Update 每 10s 扣 1 点（6 uses/min）+ 每分钟额外扣 batteryUsesPerMin
                float usesPerMin = 6f + Mathf.Max(0, electricStand.batteryUsesPerMin);
                ratedActiveW = Mathf.Round(usesPerMin * WattsPerUsePerMin);
                isDemandingPower = HasRawItemOnCookingStand(electricStand) || bat.On;
                return;
            }

            // 2. 电动熔炉变体（Block_CookingStand_Smelter）
            Block_CookingStand_Smelter smelter = bat.GetComponentInParent<Block_CookingStand_Smelter>();
            if (smelter != null)
            {
                machineName = GetBlockDisplayName(smelter, IndustrialRaft.Utils.LocalizationStore.T("hud.vanilla.smelter"));
                int extraPerMin = 1;
                if (SmelterUsesPerMinField != null)
                {
                    extraPerMin = Mathf.Max(0, (int)SmelterUsesPerMinField.GetValue(smelter));
                }
                float usesPerMin = 6f + extraPerMin;
                ratedActiveW = Mathf.Round(usesPerMin * WattsPerUsePerMin);
                isDemandingPower = HasRawItemOnCookingStand(smelter) || bat.On;
                return;
            }

            // 3. 榨汁机（CookingTable_Juicer）
            CookingTable_Juicer juicer = bat.GetComponentInParent<CookingTable_Juicer>();
            if (juicer != null)
            {
                machineName = GetBlockDisplayName(juicer, IndustrialRaft.Utils.LocalizationStore.T("hud.vanilla.juicer"));
                int usesPerMin = 1;
                if (JuicerUsesPerMinField != null)
                {
                    int val = (int)JuicerUsesPerMinField.GetValue(juicer);
                    if (val > 0) usesPerMin = val;
                }
                ratedActiveW = Mathf.Max(15f, Mathf.Round(usesPerMin * WattsPerUsePerMin));
                isDemandingPower = (juicer.CurrentRecipe != null && juicer.Portions == 0);
                return;
            }

            // 4. 电动净水器（Electric_Purifier）
            Electric_Purifier purifier = bat.GetComponentInParent<Electric_Purifier>();
            if (purifier != null)
            {
                machineName = GetBlockDisplayName(purifier, IndustrialRaft.Utils.LocalizationStore.T("hud.vanilla.purifier"));
                int drainPerPump = 1;
                if (PurifierDrainField != null)
                {
                    int val = (int)PurifierDrainField.GetValue(purifier);
                    if (val > 0) drainPerPump = val;
                }
                float cooldown = 15f;
                if (purifier.pumpTimer != null && purifier.pumpTimer.GetCooldown() > 0.1f)
                {
                    cooldown = purifier.pumpTimer.GetCooldown();
                }
                float usesPerMin = (drainPerPump * 60f) / cooldown;
                ratedActiveW = Mathf.Max(15f, Mathf.Round(usesPerMin * WattsPerUsePerMin));
                isDemandingPower = purifier.tank != null && !purifier.tank.IsFull && purifier.tank.CurrentTankAmount < purifier.tank.maxCapacity;
                return;
            }

            // 5. 回收机（Placeable_RecyclerExtractor）
            Placeable_RecyclerExtractor recycler = bat.GetComponentInParent<Placeable_RecyclerExtractor>();
            if (recycler != null)
            {
                machineName = GetBlockDisplayName(recycler, IndustrialRaft.Utils.LocalizationStore.T("hud.vanilla.recycler"));
                int drainPerMerge = recycler.batteryDrainPerMerge > 0 ? recycler.batteryDrainPerMerge : 1;
                float cooldown = 15f;
                if (ExtractorCooldownField != null)
                {
                    float val = (float)ExtractorCooldownField.GetValue(recycler);
                    if (val > 0.1f) cooldown = val;
                }
                int minInput = 10;
                if (ExtractorDrainAtMergeField != null)
                {
                    int val = (int)ExtractorDrainAtMergeField.GetValue(recycler);
                    if (val > 0) minInput = val;
                }
                float usesPerMin = (drainPerMerge * 60f) / cooldown;
                ratedActiveW = Mathf.Max(15f, Mathf.Round(usesPerMin * WattsPerUsePerMin));
                isDemandingPower = recycler.processingTank != null
                    && recycler.outputTank != null
                    && !recycler.outputTank.IsFull
                    && recycler.processingTank.CurrentTankAmount >= (float)minInput;
                return;
            }

            // 6. 洒水器（Sprinkler）
            Sprinkler sprinkler = bat.GetComponentInParent<Sprinkler>();
            if (sprinkler != null)
            {
                machineName = GetBlockDisplayName(sprinkler, IndustrialRaft.Utils.LocalizationStore.T("hud.vanilla.sprinkler"));
                int usesPerPlot = 1;
                if (SprinklerUsesPerPlotField != null)
                {
                    int val = (int)SprinklerUsesPerPlotField.GetValue(sprinkler);
                    if (val > 0) usesPerPlot = val;
                }
                float interval = 20f;
                if (SprinklerIntervalField != null)
                {
                    float val = (float)SprinklerIntervalField.GetValue(sprinkler);
                    if (val > 0.5f) interval = val;
                }
                float usesPerMin = (usesPerPlot * 60f) / interval;
                ratedActiveW = Mathf.Max(10f, Mathf.Round(usesPerMin * WattsPerUsePerMin));
                isDemandingPower = DoesSprinklerNeedRun(sprinkler);
                return;
            }

            // 7. 接收器（Reciever）
            Reciever receiver = bat.GetComponentInParent<Reciever>();
            if (receiver != null)
            {
                machineName = GetBlockDisplayName(receiver, IndustrialRaft.Utils.LocalizationStore.T("hud.vanilla.receiver"));
                // 原版 Battery.Update 每 10s 扣 1 点（6 uses/min）
                ratedActiveW = 6f * WattsPerUsePerMin;
                isDemandingPower = bat.On || PowerGridManager.IsBatteryAutoPaused(bat);
                return;
            }

            // 8. 兜底其他未知电池用电器
            machineName = GetBlockDisplayName(bat, IndustrialRaft.Utils.LocalizationStore.T("hud.vanilla.consumer_default"));
            ratedActiveW = UnknownVanillaConsumerFallbackW;
            isDemandingPower = bat.On || PowerGridManager.IsBatteryAutoPaused(bat);
        }

        private static bool HasRawItemOnCookingStand(Block_CookingStand stand)
        {
            if (stand == null || CookingStandRawItemMethod == null)
            {
                return false;
            }
            try
            {
                return (bool)CookingStandRawItemMethod.Invoke(stand, null);
            }
            catch
            {
                return false;
            }
        }

        private static bool DoesSprinklerNeedRun(Sprinkler sprinkler)
        {
            if (sprinkler == null || sprinkler.waterTank == null || sprinkler.waterTank.CurrentTankAmount <= 0f)
            {
                return false;
            }

            Transform center = sprinkler.transform;
            if (SprinklerCenterField != null)
            {
                Transform t = SprinklerCenterField.GetValue(sprinkler) as Transform;
                if (t != null) center = t;
            }

            int layerMask = ~0;
            if (SprinklerLayerField != null)
            {
                LayerMask lm = (LayerMask)SprinklerLayerField.GetValue(sprinkler);
                if (lm.value != 0) layerMask = lm.value;
            }

            Collider[] hits = Physics.OverlapSphere(center.position, 2.1f, layerMask);
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i] == null) continue;
                if (Mathf.Abs(hits[i].transform.position.y - sprinkler.transform.position.y) <= 1.21f)
                {
                    Cropplot plot = hits[i].GetComponentInChildren<Cropplot>();
                    if (plot != null && plot.SlotsNeedWater())
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static string GetBlockDisplayName(Component comp, string fallback)
        {
            if (comp == null)
            {
                return fallback;
            }
            Block block = comp.GetComponentInParent<Block>();
            if (block != null && block.buildableItem != null && block.buildableItem.settings_Inventory != null)
            {
                string name = block.buildableItem.settings_Inventory.DisplayName;
                if (!string.IsNullOrEmpty(name))
                {
                    return name;
                }
            }
            return fallback;
        }
    }
}
