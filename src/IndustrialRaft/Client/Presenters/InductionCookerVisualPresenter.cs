using System;
using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Presenters
{
    /// <summary>
    /// 电磁炉客户端专属视觉表现组件（严格 S-C 架构）：
    /// 仅在 ListenHost / ClientOnly 角色挂载，ServerOnly 无头服零实例化。
    /// 负责在原版烹饪锅燃料槽内生成并定位 3D 电磁炉模型（反转双 UV PBR + Cycles 接触 AO），
    /// 并根据 InductionCookerNode 状态驱动加热线圈红热脉冲、状态指示灯与功率条发光。
    /// </summary>
    public sealed class InductionCookerVisualPresenter : MonoBehaviour, IClientPresenter
    {
        private InductionCookerNode _node;
        private GameObject _modelRoot;
        private Material _coilGlowMat;
        private Material _statusLedMat;
        private Material _powerBarMat;
        private bool _initialized;

        public void Bind(InductionCookerNode node)
        {
            if (node == null)
            {
                return;
            }
            if (_initialized && _node == node)
            {
                RefreshImmediate();
                return;
            }

            if (_node != null)
            {
                _node.OnVisualStateChanged -= HandleStateChanged;
            }

            _node = node;
            _node.OnVisualStateChanged += HandleStateChanged;
            _initialized = true;

            RefreshImmediate();
        }

        public void RefreshImmediate()
        {
            if (!_initialized || _node == null)
            {
                return;
            }

            if (_node.IsInstalled)
            {
                EnsureModelCreated();
                if (_modelRoot != null && !_modelRoot.activeSelf)
                {
                    _modelRoot.SetActive(true);
                }
                _node.SuppressVanillaFuelEffects();
                UpdateEmissives(Time.time);
            }
            else
            {
                if (_modelRoot != null && _modelRoot.activeSelf)
                {
                    _modelRoot.SetActive(false);
                }
            }
        }

        private void HandleStateChanged()
        {
            RefreshImmediate();
        }

        private void Update()
        {
            if (!_initialized || _node == null || !_node.IsInstalled)
            {
                return;
            }

            if (_node.IsGridTripped || _node.IsActivelyHeating)
            {
                UpdateEmissives(Time.time);
            }
        }

        private void OnDestroy()
        {
            if (_node != null)
            {
                _node.OnVisualStateChanged -= HandleStateChanged;
            }
            if (_modelRoot != null)
            {
                Destroy(_modelRoot);
                _modelRoot = null;
            }
        }

        private void EnsureModelCreated()
        {
            if (_modelRoot != null || _node == null)
            {
                return;
            }

            Transform anchor = _node.TargetFuelNetwork != null
                ? _node.TargetFuelNetwork.transform
                : (_node.TargetFuel != null ? _node.TargetFuel.transform : _node.transform);

            _modelRoot = new GameObject("IR_InductionCooker_Visual");
            _modelRoot.transform.SetParent(anchor, false);
            _modelRoot.transform.localPosition = new Vector3(0f, -0.02f, 0f);
            _modelRoot.transform.localRotation = Quaternion.identity;
            _modelRoot.transform.localScale = Vector3.one;

            Texture2D aoOverlay = ProceduralAssetFactory.LoadBakedAoDetailTexture(
                "IndustrialRaft.Assets.induction_cooker_ao.png",
                "IR_InductionCooker_AO",
                0.72f);

            Material matIron = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Induction_CastIron", new Color(0.20f, 0.22f, 0.25f, 1f), 0.75f, 0.48f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.36f, 601, 1.15f),
                aoOverlay);

            Material matSteel = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Induction_BrushedSteel", new Color(0.68f, 0.71f, 0.75f, 1f), 0.88f, 0.70f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.16f, 607, 1.25f),
                aoOverlay);

            Material matGlass = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Induction_CeramicGlass", new Color(0.05f, 0.055f, 0.065f, 1f), 0.08f, 0.90f, Color.black),
                aoOverlay);

            Material matCopper = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Induction_CopperCoil", new Color(0.78f, 0.42f, 0.20f, 1f), 0.90f, 0.72f,
                    ProceduralAssetFactory.WeatheringStyle.WeatheredMetal, 0.14f, 613, 1.30f),
                aoOverlay);

            Material matRubber = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateSolidMaterial(
                    "IR_Induction_RubberFeet", new Color(0.11f, 0.12f, 0.13f, 1f), 0.02f, 0.22f, Color.black),
                aoOverlay);

            Material matHazard = ProceduralAssetFactory.ApplyBakedAoOverlay(
                ProceduralAssetFactory.CreateWeatheredMaterial(
                    "IR_Induction_Hazard", new Color(0.88f, 0.64f, 0.12f, 1f), 0.12f, 0.50f,
                    ProceduralAssetFactory.WeatheringStyle.HazardStripes, 0.26f, 619, 1.35f),
                aoOverlay);

            // 动态发光与接线柱材质（不参与 AO 叠加，保留原生 UV0）
            Material matCoilGlow = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Induction_CoilGlow", new Color(0.22f, 0.08f, 0.05f, 1f), 0.05f, 0.75f, Color.black);
            Material matStatusLed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Induction_StatusLed", new Color(0.50f, 0.14f, 0.14f, 1f), 0.05f, 0.85f, Color.black);
            Material matPowerBar = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Induction_PowerBar", new Color(0.08f, 0.14f, 0.18f, 1f), 0.05f, 0.80f, Color.black);
            Material matTermRed = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Induction_TermRed", new Color(0.88f, 0.16f, 0.14f, 1f), 0.18f, 0.60f, Color.black);
            Material matTermBlue = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Induction_TermBlue", new Color(0.16f, 0.44f, 0.90f, 1f), 0.18f, 0.60f, Color.black);

            Dictionary<string, Material> matMap = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            matMap["Mat_CastIron"] = matIron;
            matMap["Mat_BrushedSteel"] = matSteel;
            matMap["Mat_CeramicGlass"] = matGlass;
            matMap["Mat_CopperCoil"] = matCopper;
            matMap["Mat_RubberFeet"] = matRubber;
            matMap["Mat_HazardYellow"] = matHazard;
            matMap["Mat_CoilGlow"] = matCoilGlow;
            matMap["Mat_StatusLed"] = matStatusLed;
            matMap["Mat_PowerBar"] = matPowerBar;
            matMap["Mat_TerminalRed"] = matTermRed;
            matMap["Mat_TerminalBlue"] = matTermBlue;

            Dictionary<string, Renderer> parts = ObjMeshLoader.InstantiateParts(
                "IndustrialRaft.Assets.induction_cooker.obj",
                _modelRoot.transform,
                matMap,
                matIron,
                true);

            Renderer rend;
            if (parts.TryGetValue("Induction_CoilGlow", out rend) && rend != null)
            {
                _coilGlowMat = rend.material;
            }
            if (parts.TryGetValue("Induction_StatusLed", out rend) && rend != null)
            {
                _statusLedMat = rend.material;
            }
            if (parts.TryGetValue("Induction_PowerBar", out rend) && rend != null)
            {
                _powerBarMat = rend.material;
            }
        }

        private void UpdateEmissives(float time)
        {
            if (_node == null)
            {
                return;
            }

            bool tripped = _node.IsGridTripped;
            bool powered = _node.IsPowered;
            bool heating = _node.IsActivelyHeating;

            if (_coilGlowMat != null)
            {
                Color baseCol;
                Color emisCol;
                if (heating)
                {
                    float pulse = 0.85f + 0.15f * Mathf.Sin(time * 4.5f);
                    baseCol = new Color(1.0f, 0.34f, 0.06f, 1f);
                    emisCol = new Color(1.0f, 0.28f, 0.04f, 1f) * (3.2f * pulse);
                }
                else if (powered && !tripped)
                {
                    baseCol = new Color(0.32f, 0.10f, 0.05f, 1f);
                    emisCol = new Color(0.55f, 0.14f, 0.04f, 1f) * 0.35f;
                }
                else
                {
                    baseCol = new Color(0.14f, 0.08f, 0.07f, 1f);
                    emisCol = Color.black;
                }
                _coilGlowMat.color = baseCol;
                if (_coilGlowMat.HasProperty("_EmissionColor"))
                {
                    _coilGlowMat.EnableKeyword("_EMISSION");
                    _coilGlowMat.SetColor("_EmissionColor", emisCol);
                }
            }

            if (_statusLedMat != null)
            {
                Color ledCol;
                float emisScale;
                if (tripped)
                {
                    bool flash = Mathf.Sin(time * 14f) > 0f;
                    ledCol = flash ? new Color(1.0f, 0.16f, 0.06f, 1f) : new Color(0.24f, 0.04f, 0.02f, 1f);
                    emisScale = flash ? 2.2f : 0.2f;
                }
                else if (heating)
                {
                    ledCol = new Color(1.0f, 0.45f, 0.10f, 1f);
                    emisScale = 2.0f;
                }
                else if (powered)
                {
                    ledCol = new Color(0.14f, 0.96f, 0.62f, 1f);
                    emisScale = 1.5f;
                }
                else
                {
                    ledCol = new Color(0.55f, 0.14f, 0.14f, 1f);
                    emisScale = 0.30f;
                }
                _statusLedMat.color = ledCol;
                if (_statusLedMat.HasProperty("_EmissionColor"))
                {
                    _statusLedMat.EnableKeyword("_EMISSION");
                    _statusLedMat.SetColor("_EmissionColor", ledCol * emisScale);
                }
            }

            if (_powerBarMat != null)
            {
                Color barCol;
                float barScale;
                if (heating)
                {
                    barCol = new Color(1.0f, 0.56f, 0.14f, 1f);
                    barScale = 2.0f;
                }
                else if (powered && !tripped)
                {
                    barCol = new Color(0.16f, 0.85f, 1.0f, 1f);
                    barScale = 1.1f;
                }
                else
                {
                    barCol = new Color(0.08f, 0.12f, 0.15f, 1f);
                    barScale = 0f;
                }
                _powerBarMat.color = barCol;
                if (_powerBarMat.HasProperty("_EmissionColor"))
                {
                    _powerBarMat.EnableKeyword("_EMISSION");
                    _powerBarMat.SetColor("_EmissionColor", barCol * barScale);
                }
            }
        }
    }
}
