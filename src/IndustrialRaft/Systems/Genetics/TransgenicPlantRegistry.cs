using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using UnityEngine;

namespace IndustrialRaft.Systems.Genetics
{
    /// <summary>
    /// 已种植转基因植物的运行时注册表（按 Plant.pickupComponent.networkID.ObjectIndex 索引）：
    /// - 支持随 PowerGridPersistence Sidecar 存档持久化（PLANTGENE|...）与联机快照同步；
    /// - 绑定轻量组件 TransgenicPlantComponent 驱动免浇水抗旱、生长加速与生物微光标识。
    /// </summary>
    public static class TransgenicPlantRegistry
    {
        private static readonly Dictionary<uint, string> PlantPayloads = new Dictionary<uint, string>();
        private static bool _cleanupSubscribed;

        public static void EnsureInitialized()
        {
            if (_cleanupSubscribed)
            {
                return;
            }
            _cleanupSubscribed = true;
            RaftGameFacade.OnSessionCleanup += ClearAll;
        }

        public static void ClearAll()
        {
            PlantPayloads.Clear();
        }

        public static void RegisterPlant(uint plantObjectIndex, string encodedPayload, Plant plantInstance)
        {
            EnsureInitialized();
            if (plantObjectIndex == 0u || !GenePayload.IsGeneEncoded(encodedPayload))
            {
                return;
            }
            PlantPayloads[plantObjectIndex] = encodedPayload;
            if (plantInstance != null)
            {
                AttachComponent(plantInstance, encodedPayload);
            }
        }

        public static void UnregisterPlant(uint plantObjectIndex)
        {
            if (plantObjectIndex == 0u)
            {
                return;
            }
            PlantPayloads.Remove(plantObjectIndex);
        }

        public static bool TryGetPayload(uint plantObjectIndex, out GenePayload payload)
        {
            payload = null;
            if (plantObjectIndex == 0u)
            {
                return false;
            }
            string raw;
            if (!PlantPayloads.TryGetValue(plantObjectIndex, out raw))
            {
                return false;
            }
            return GenePayload.TryParse(raw, out payload) && payload != null && !payload.IsEmpty;
        }

        public static bool TryGetRawPayload(uint plantObjectIndex, out string raw)
        {
            raw = null;
            if (plantObjectIndex == 0u)
            {
                return false;
            }
            return PlantPayloads.TryGetValue(plantObjectIndex, out raw) && GenePayload.IsGeneEncoded(raw);
        }

        public static bool TryGetPayload(Plant plant, out GenePayload payload)
        {
            payload = null;
            if (plant == null || plant.pickupComponent == null || plant.pickupComponent.networkID == null)
            {
                return false;
            }
            return TryGetPayload(plant.pickupComponent.networkID.ObjectIndex, out payload);
        }

        public static List<KeyValuePair<uint, string>> GetSnapshot()
        {
            List<KeyValuePair<uint, string>> list = new List<KeyValuePair<uint, string>>(PlantPayloads.Count);
            foreach (KeyValuePair<uint, string> kv in PlantPayloads)
            {
                if (kv.Key != 0u && GenePayload.IsGeneEncoded(kv.Value))
                {
                    list.Add(kv);
                }
            }
            return list;
        }

        public static int RebindLoadedPlants()
        {
            if (PlantPayloads.Count == 0)
            {
                return 0;
            }
            int bound = 0;
            List<Cropplot> plots = PlantManager.allCropplots;
            if (plots == null)
            {
                return 0;
            }
            for (int i = 0; i < plots.Count; i++)
            {
                Cropplot plot = plots[i];
                if (plot == null || plot.plantationSlots == null)
                {
                    continue;
                }
                for (int j = 0; j < plot.plantationSlots.Count; j++)
                {
                    PlantationSlot slot = plot.plantationSlots[j];
                    if (slot == null || slot.plant == null || slot.plant.pickupComponent == null || slot.plant.pickupComponent.networkID == null)
                    {
                        continue;
                    }
                    uint idx = slot.plant.pickupComponent.networkID.ObjectIndex;
                    string raw;
                    if (PlantPayloads.TryGetValue(idx, out raw))
                    {
                        AttachComponent(slot.plant, raw);
                        bound++;
                    }
                }
            }
            return bound;
        }

        public static void AttachComponent(Plant plant, string encodedPayload)
        {
            if (plant == null || !GenePayload.IsGeneEncoded(encodedPayload))
            {
                return;
            }
            GenePayload parsed;
            if (!GenePayload.TryParse(encodedPayload, out parsed) || parsed.IsEmpty)
            {
                return;
            }
            TransgenicPlantComponent comp = plant.GetComponent<TransgenicPlantComponent>();
            if (comp == null)
            {
                comp = plant.gameObject.AddComponent<TransgenicPlantComponent>();
            }
            comp.Configure(plant, encodedPayload, parsed);
        }

        /// <summary>
        /// 判定该种植箱当前所有已种植作物是否均受抗海鸥基因保护（考虑海鸥免疫与招引海鸥负面基因）。
        /// </summary>
        public static bool IsCropplotProtectedFromSeagulls(Cropplot plot)
        {
            if (plot == null || plot.plantationSlots == null)
            {
                return false;
            }
            int occupied = 0;
            for (int i = 0; i < plot.plantationSlots.Count; i++)
            {
                PlantationSlot slot = plot.plantationSlots[i];
                if (slot == null || !slot.busy || slot.plant == null)
                {
                    continue;
                }
                occupied++;
                GenePayload payload;
                PlantGeneProfile prof = slot.plant.item != null
                    ? PlantGeneCatalog.GetPlantProfile(slot.plant.item.UniqueName)
                    : null;
                bool hostNaturallyImmune = prof != null && prof.IsTree;
                if (!TryGetPayload(slot.plant, out payload) || !payload.HasSeagullImmunity(hostNaturallyImmune))
                {
                    return false;
                }
            }
            return occupied > 0;
        }
    }

    /// <summary>
    /// 挂载于转基因原版植物实例上的轻量驱动组件：
    /// - 蓄水抗旱基因：自动维持 PlantationSlot.hasWater = true（免浇水生长）；
    /// - 干渴脆弱负面基因：若无抗旱基因，周期性加速蒸发水分；
    /// - 速生代谢 / 代谢迟缓基因：按净生长倍率实时加速或减速 Plant.growTimer；
    /// - 客户端轻量生物微光粒子标识，便于玩家区分转基因作物。
    /// </summary>
    public sealed class TransgenicPlantComponent : MonoBehaviour
    {
        private static readonly System.Reflection.FieldInfo FiSlotHasWater =
            HarmonyLib.AccessTools.Field(typeof(PlantationSlot), "hasWater");

        private Plant _plant;
        private string _encodedPayload;
        private GenePayload _payload;
        private float _speedMultiplier = 1f;
        private float _waterCheckTimer;
        private float _thirstDrainTimer = 45f;
        private GameObject _bioGlowMarker;

        public GenePayload Payload { get { return _payload; } }
        public string EncodedPayload { get { return _encodedPayload; } }

        public void Configure(Plant plant, string encodedPayload, GenePayload payload)
        {
            _plant = plant;
            _encodedPayload = encodedPayload;
            _payload = payload;
            _speedMultiplier = payload != null ? payload.ComputeGrowthSpeedMultiplier() : 1f;
            _thirstDrainTimer = 45f;
            EnsureDroughtWater();
            EnsureBioGlowVisual();
        }

        private void Update()
        {
            if (_plant == null || _payload == null || Time.timeScale <= 0f)
            {
                return;
            }

            if (_payload.HasDroughtResistance())
            {
                _waterCheckTimer -= Time.deltaTime;
                if (_waterCheckTimer <= 0f)
                {
                    _waterCheckTimer = 1.0f;
                    EnsureDroughtWater();
                }
            }
            else if (_payload.HasHighThirst() && !_plant.FullyGrown())
            {
                int thirstStacks = _payload.GetTraitStacks(GeneTraitId.HighThirst);
                _thirstDrainTimer -= Time.deltaTime * (thirstStacks > 0 ? thirstStacks : 1);
                if (_thirstDrainTimer <= 0f)
                {
                    _thirstDrainTimer = 45f;
                    DrainSlotWaterForHighThirst();
                }
            }

            // 原版 Cropplot.Update 已经每帧推进 1.0 * dt；此处按净倍率补足加速或扣减减速
            if (!_plant.FullyGrown() && _plant.cropplot != null && Mathf.Abs(_speedMultiplier - 1f) > 0.01f)
            {
                List<PlantationSlot> slots = _plant.cropplot.plantationSlots;
                if (slots != null && _plant.plantationSlotIndex >= 0 && _plant.plantationSlotIndex < slots.Count)
                {
                    PlantationSlot slot = slots[_plant.plantationSlotIndex];
                    if (slot != null && slot.CanGrow)
                    {
                        float delta = Time.deltaTime * (_speedMultiplier - 1f);
                        _plant.IncrementGrowTimer(delta);
                    }
                }
            }
        }

        private void DrainSlotWaterForHighThirst()
        {
            if (_plant == null || _plant.cropplot == null || _plant.cropplot.plantationSlots == null || FiSlotHasWater == null)
            {
                return;
            }
            int idx = _plant.plantationSlotIndex;
            if (idx < 0 || idx >= _plant.cropplot.plantationSlots.Count)
            {
                return;
            }
            PlantationSlot slot = _plant.cropplot.plantationSlots[idx];
            if (slot != null && slot.busy && slot.hasWater)
            {
                FiSlotHasWater.SetValue(slot, false);
            }
        }

        private void EnsureDroughtWater()
        {
            if (_plant == null || _payload == null || !_payload.HasDroughtResistance())
            {
                return;
            }
            if (_plant.cropplot == null || _plant.cropplot.plantationSlots == null)
            {
                return;
            }
            int idx = _plant.plantationSlotIndex;
            if (idx < 0 || idx >= _plant.cropplot.plantationSlots.Count)
            {
                return;
            }
            PlantationSlot slot = _plant.cropplot.plantationSlots[idx];
            if (slot != null && slot.busy && !slot.hasWater)
            {
                slot.AddWater(false);
            }
        }

        private void EnsureBioGlowVisual()
        {
            if (_bioGlowMarker != null || !RuntimeServices.HasClient || _plant == null)
            {
                return;
            }
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = "IR_TransgenicBioMarker";
            marker.transform.SetParent(_plant.transform, false);
            marker.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            marker.transform.localScale = new Vector3(0.06f, 0.06f, 0.06f);
            Collider col = marker.GetComponent<Collider>();
            if (col != null)
            {
                UnityEngine.Object.Destroy(col);
            }
            Renderer r = marker.GetComponent<Renderer>();
            if (r != null)
            {
                Material mat = new Material(Shader.Find("Standard"));
                mat.color = new Color(0.18f, 0.96f, 0.56f, 1f);
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", new Color(0.16f, 0.96f, 0.56f, 1f) * 2.2f);
                r.sharedMaterial = mat;
            }
            _bioGlowMarker = marker;
        }
    }
}
