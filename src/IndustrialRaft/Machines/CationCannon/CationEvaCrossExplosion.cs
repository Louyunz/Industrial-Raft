using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 高度还原《新世纪福音战士 (EVA)》经典使徒/阳电子炮十字架光柱爆炸特效：
    /// 1. 真正的 3D 体积多层发光拉丁十字（上三分位横臂比例 0.645，底座喇叭状火山喷涌，顶部与双翼呈圆润尖梭收束）；
    /// 2. 经典 EVA 透過光（背光扩散）色彩层级：炽白核心 → 珊瑚粉橙内等离子层（带向上/向外高速奔涌的湍流光脉）→ 深猩红洋红大气辉光；
    /// 3. 完整 4 阶段时间演出：奇点致盲闪光 + 超音速马赫冲击穹顶 → 纵柱冲天 + 延迟 60ms 爆发的横向双翼 → 炽热脉动悬停与 3 道环柱上升大气光环 → 降温红化、细化与漫天余烬消散；
    /// 4. 贴海面双层冲击波环、火山基浪黑红逆光烟云、海水蒸汽喷流裙边、螺旋上升光带、交点十字星芒/变形镜头光晕与大范围动态红光照明。
    /// </summary>
    internal class CationEvaCrossExplosion : MonoBehaviour
    {
        // =========================================================================
        // 演出时长与 EVA 拉丁十字比例参数
        // =========================================================================
        private const float Lifetime = 5.60f;
        private const float MaxPillarHeight = 152f;
        private const float CrossArmHeightRatio = 0.645f; // 经典上三分位拉丁十字交点
        private const float MaxCrossArmSpan = 88f;
        private const float BaseAnchorSink = -3.0f;       // 底部深扎海面/地表以下 3m，彻底避免大浪波谷或尾段悬空穿帮

        // =========================================================================
        // 静态缓存：程序化 3D 网格与无缝纹理（仅首次生成，零重复开销）
        // =========================================================================
        private static bool _sharedAssetsBuilt;
        private static Mesh _meshTaperedColumn;
        private static Mesh _meshCrossArmPair;
        private static Mesh _meshFeatheredVertHalo;
        private static Mesh _meshFeatheredArmHalo;
        private static Mesh _meshJunctionStarburst;
        private static Mesh _meshJunctionCore;
        private static Mesh _meshMachDome;
        private static Mesh _meshHaloRing;
        private static Mesh _meshHelixRibbon;
        private static Mesh _meshUnitQuad;

        private static Texture2D _texPlasmaStream;
        private static Texture2D _texSoftGlow;
        private static Texture2D _texFlareRay;
        private static Texture2D _texShockRing;
        private static Texture2D _texCloudPuff;
        private static Texture2D _texEmber;

        private static Shader _shaderInternalColored;
        private static Shader _shaderAdditiveTex;
        private static bool _additiveTexUsesTintColor;
        private static Shader _shaderAlphaTex;

        // =========================================================================
        // 实例状态与层级引用
        // =========================================================================
        private float _age;
        private Vector3 _origin;
        private readonly List<Material> _ownedMaterials = new List<Material>();

        private Transform _yawBillboardPivot;
        private Transform _junctionFullBillboard;

        // 1. 3D 十字核心与多层辉光体积
        private Transform _vertCoreTr;
        private Transform _vertPlasmaTr;
        private Transform _vertAuraTr;
        private Transform _armCoreTr;
        private Transform _armPlasmaTr;
        private Transform _armAuraTr;
        private Transform _junctionCoreTr;

        private Material _matVertCore;
        private Material _matVertPlasma;
        private Material _matVertAura;
        private Material _matArmCore;
        private Material _matArmPlasma;
        private Material _matArmAura;
        private Material _matJunctionCore;

        // 2. 大气透過光软辉光牌与交点星芒/光学镜头光晕
        private Transform _vertFeatheredHaloTr;
        private Transform _armFeatheredHaloTr;
        private Transform _vertSkyBloomTr;
        private Transform _armSkyBloomTr;
        private Transform _junctionBloomOuterTr;
        private Transform _junctionBloomInnerTr;
        private Transform _junctionStarburstTr;
        private Transform _flareHorizTr;
        private Transform _flareDiagATr;
        private Transform _flareDiagBTr;

        private Material _matVertFeatheredHalo;
        private Material _matArmFeatheredHalo;
        private Material _matVertSkyBloom;
        private Material _matArmSkyBloom;
        private Material _matJunctionBloomOuter;
        private Material _matJunctionBloomInner;
        private Material _matJunctionStarburst;
        private Material _matFlareHoriz;
        private Material _matFlareDiag;

        // 3. 起爆奇点闪光球 + 超音速马赫冷凝冲击穹顶 + 底部海面根部能量穹丘
        private Transform _detonationCoreTr;
        private Transform _machDomeTr;
        private Transform _baseRootDomeTr;
        private Material _matDetonationCore;
        private Material _matMachDome;
        private Material _matBaseRootDome;

        // 4. 3 道环绕光柱升腾扩张的大气压力光环
        private Transform[] _shaftRingTrs;
        private Material[] _shaftRingMats;

        // 5. 2 条环绕主柱螺旋上升的高能光带
        private Transform _helixATr;
        private Transform _helixBTr;
        private Material _matHelix;

        // 6. 海面/地表双层冲击波环与红光反射池
        private Transform _groundWavePrimaryTr;
        private Transform _groundWaveSecondaryTr;
        private Transform _seaGlowPoolTr;
        private Material _matGroundWavePrimary;
        private Material _matGroundWaveSecondary;
        private Material _matSeaGlowPool;

        // 7. 粒子系统（火山火云 + 逆光黑红基浪烟幕 + 海水蒸汽喷流 + 升腾余烬）
        private ParticleSystem _psBaseFire;
        private ParticleSystem _psDarkSmoke;
        private ParticleSystem _psWaterSpray;
        private ParticleSystem _psEmbers;

        // 8. 照亮海面与木筏的大范围动态光源
        private Light _blastLight;
        private Transform _blastLightTr;

        // =========================================================================
        // 公共入口
        // =========================================================================
        public void Initialize(Vector3 origin)
        {
            _origin = origin;
            transform.position = origin;

            EnsureSharedAssets();
            BuildHierarchy();
            ApplyFrame(0f);
        }

        private void Update()
        {
            _age += Time.deltaTime;
            float t = Mathf.Clamp01(_age / Lifetime);
            ApplyFrame(t);

            if (_age >= Lifetime)
            {
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null)
                {
                    Destroy(_ownedMaterials[i]);
                }
            }
            _ownedMaterials.Clear();
        }

        // =========================================================================
        // 层级搭建
        // =========================================================================
        private void BuildHierarchy()
        {
            // 仅围绕 Y 轴面向摄像机的枢轴：确保横臂始终正对观众呈现经典 EVA 十字轮廓，同时保留完整 3D 柱体体积感
            GameObject yawObj = new GameObject("EvaCross_YawPivot");
            yawObj.transform.SetParent(transform, false);
            _yawBillboardPivot = yawObj.transform;

            // 交点全向面朝摄像机的枢轴（供星芒与光学光晕使用）
            GameObject juncBillObj = new GameObject("EvaCross_JunctionBillboard");
            juncBillObj.transform.SetParent(transform, false);
            _junctionFullBillboard = juncBillObj.transform;

            // --- 材质创建（严格分层 renderQueue，杜绝穿插与黑边）---
            _matVertFeatheredHalo = CreateAdditiveVertexMat("IR_Eva_VertFeatheredHalo", 3052);
            _matArmFeatheredHalo = CreateAdditiveVertexMat("IR_Eva_ArmFeatheredHalo", 3053);
            _matVertAura = CreateAdditiveVertexMat("IR_Eva_VertAura", 3055);
            _matArmAura = CreateAdditiveVertexMat("IR_Eva_ArmAura", 3056);
            _matVertSkyBloom = CreateAdditiveTexMat("IR_Eva_VertSkyBloom", _texSoftGlow, 3058);
            _matArmSkyBloom = CreateAdditiveTexMat("IR_Eva_ArmSkyBloom", _texSoftGlow, 3059);
            _matJunctionBloomOuter = CreateAdditiveTexMat("IR_Eva_JuncBloomOuter", _texSoftGlow, 3060);

            _matMachDome = CreateAdditiveVertexMat("IR_Eva_MachDome", 3070);
            _matBaseRootDome = CreateAdditiveVertexMat("IR_Eva_BaseRootDome", 3076);

            _matVertPlasma = CreateAdditiveTexMat("IR_Eva_VertPlasma", _texPlasmaStream, 3082);
            _matArmPlasma = CreateAdditiveTexMat("IR_Eva_ArmPlasma", _texPlasmaStream, 3083);

            _matHelix = CreateAdditiveVertexMat("IR_Eva_Helix", 3095);

            _matVertCore = CreateAdditiveVertexMat("IR_Eva_VertCore", 3125);
            _matArmCore = CreateAdditiveVertexMat("IR_Eva_ArmCore", 3126);
            _matJunctionCore = CreateAdditiveVertexMat("IR_Eva_JunctionCore", 3128);
            _matDetonationCore = CreateAdditiveVertexMat("IR_Eva_DetonationCore", 3130);

            _matJunctionBloomInner = CreateAdditiveTexMat("IR_Eva_JuncBloomInner", _texSoftGlow, 3138);
            _matJunctionStarburst = CreateAdditiveVertexMat("IR_Eva_JuncStarburst", 3142);
            _matFlareHoriz = CreateAdditiveTexMat("IR_Eva_FlareHoriz", _texFlareRay, 3145);
            _matFlareDiag = CreateAdditiveTexMat("IR_Eva_FlareDiag", _texFlareRay, 3146);

            _matSeaGlowPool = CreateAdditiveTexMat("IR_Eva_SeaGlowPool", _texSoftGlow, 3010);
            _matGroundWaveSecondary = CreateAdditiveTexMat("IR_Eva_GroundWaveSec", _texShockRing, 3020);
            _matGroundWavePrimary = CreateAdditiveTexMat("IR_Eva_GroundWavePri", _texShockRing, 3024);

            // --- 1. 3D 十字柱体与横臂（内炽白核心 + 中珊瑚等离子湍流壳 + 外深红大气包络）---
            _vertAuraTr = MakeMeshNode("VertAura3D", transform, _meshTaperedColumn, _matVertAura);
            _vertPlasmaTr = MakeMeshNode("VertPlasma3D", transform, _meshTaperedColumn, _matVertPlasma);
            _vertCoreTr = MakeMeshNode("VertCore3D", transform, _meshTaperedColumn, _matVertCore);

            _armAuraTr = MakeMeshNode("ArmAura3D", _yawBillboardPivot, _meshCrossArmPair, _matArmAura);
            _armPlasmaTr = MakeMeshNode("ArmPlasma3D", _yawBillboardPivot, _meshCrossArmPair, _matArmPlasma);
            _armCoreTr = MakeMeshNode("ArmCore3D", _yawBillboardPivot, _meshCrossArmPair, _matArmCore);

            _junctionCoreTr = MakeMeshNode("JunctionCore3D", transform, _meshJunctionCore, _matJunctionCore);

            // --- 2. 透過光羽化软辉光与光学十字星芒 ---
            _vertFeatheredHaloTr = MakeMeshNode("VertFeatheredHalo", _yawBillboardPivot, _meshFeatheredVertHalo, _matVertFeatheredHalo);
            _armFeatheredHaloTr = MakeMeshNode("ArmFeatheredHalo", _yawBillboardPivot, _meshFeatheredArmHalo, _matArmFeatheredHalo);
            _vertSkyBloomTr = MakeMeshNode("VertSkyBloom", _yawBillboardPivot, _meshUnitQuad, _matVertSkyBloom);
            _armSkyBloomTr = MakeMeshNode("ArmSkyBloom", _yawBillboardPivot, _meshUnitQuad, _matArmSkyBloom);

            _junctionBloomOuterTr = MakeMeshNode("JunctionBloomOuter", _junctionFullBillboard, _meshUnitQuad, _matJunctionBloomOuter);
            _junctionBloomInnerTr = MakeMeshNode("JunctionBloomInner", _junctionFullBillboard, _meshUnitQuad, _matJunctionBloomInner);
            _junctionStarburstTr = MakeMeshNode("JunctionStarburstAdditive", _junctionFullBillboard, _meshJunctionStarburst, _matJunctionStarburst);

            _flareHorizTr = MakeMeshNode("FlareAnamorphicHoriz", _junctionFullBillboard, _meshUnitQuad, _matFlareHoriz);
            _flareDiagATr = MakeMeshNode("FlareDiagA", _junctionFullBillboard, _meshUnitQuad, _matFlareDiag);
            _flareDiagATr.localRotation = Quaternion.Euler(0f, 0f, 45f);
            _flareDiagBTr = MakeMeshNode("FlareDiagB", _junctionFullBillboard, _meshUnitQuad, _matFlareDiag);
            _flareDiagBTr.localRotation = Quaternion.Euler(0f, 0f, -45f);

            // --- 3. 起爆奇点核心、超音速马赫冷凝穹顶与底部常驻火山根部穹丘 ---
            _detonationCoreTr = MakeMeshNode("DetonationCore3D", transform, _meshJunctionCore, _matDetonationCore);
            _machDomeTr = MakeMeshNode("MachCondensationDome3D", transform, _meshMachDome, _matMachDome);
            _baseRootDomeTr = MakeMeshNode("BaseRootVolcanicDome3D", transform, _meshMachDome, _matBaseRootDome);

            // --- 4. 3 道环柱升腾扩张的大气压力环 ---
            _shaftRingTrs = new Transform[3];
            _shaftRingMats = new Material[3];
            for (int i = 0; i < 3; i++)
            {
                _shaftRingMats[i] = CreateAdditiveVertexMat("IR_Eva_ShaftRing_" + i, 3092 + i);
                _shaftRingTrs[i] = MakeMeshNode("ShaftHaloRing_" + i, transform, _meshHaloRing, _shaftRingMats[i]);
            }

            // --- 5. 2 条螺旋升腾高能光带 ---
            _helixATr = MakeMeshNode("HelixRibbonA", transform, _meshHelixRibbon, _matHelix);
            _helixBTr = MakeMeshNode("HelixRibbonB", transform, _meshHelixRibbon, _matHelix);
            _helixBTr.localRotation = Quaternion.Euler(0f, 180f, 0f);

            // --- 6. 海面冲击波与红光反射池 ---
            _seaGlowPoolTr = MakeMeshNode("SeaGlowPool", transform, _meshUnitQuad, _matSeaGlowPool);
            _seaGlowPoolTr.localRotation = Quaternion.Euler(90f, 0f, 0f);

            _groundWavePrimaryTr = MakeMeshNode("GroundShockwavePrimary", transform, _meshUnitQuad, _matGroundWavePrimary);
            _groundWavePrimaryTr.localRotation = Quaternion.Euler(90f, 0f, 0f);

            _groundWaveSecondaryTr = MakeMeshNode("GroundShockwaveSecondary", transform, _meshUnitQuad, _matGroundWaveSecondary);
            _groundWaveSecondaryTr.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // --- 7. 火山基浪烟云、热浪火团、海水喷流与升腾余烬 ---
            _psDarkSmoke = BuildBaseDarkSmokeParticles();
            _psWaterSpray = BuildWaterSprayParticles();
            _psBaseFire = BuildBaseVolcanicFireParticles();
            _psEmbers = BuildRisingEmbersParticles();

            // --- 8. 动态红光照明 ---
            GameObject lightObj = new GameObject("EvaBlastPointLight");
            lightObj.transform.SetParent(transform, false);
            lightObj.transform.localPosition = new Vector3(0f, 22f, 0f);
            _blastLightTr = lightObj.transform;
            _blastLight = lightObj.AddComponent<Light>();
            _blastLight.type = LightType.Point;
            _blastLight.range = 240f;
            _blastLight.intensity = 9.0f;
            _blastLight.color = new Color(1.0f, 0.85f, 0.78f, 1f);
            _blastLight.shadows = LightShadows.None;
        }

        // =========================================================================
        // 核心逐帧动画（严格还原 EVA 四阶段爆破节奏与透過光色温演变）
        // =========================================================================
        private void ApplyFrame(float t)
        {
            float elapsed = _age;
            UpdateBillboards();

            // --- 阶段曲线 ---
            // 1) 纵柱极速冲天（首帧即带爆发冲力 0.16，0.00s -> 0.28s 贯入天际），随后微幅热对流继续爬升
            float vertRise = Mathf.Lerp(0.16f, 1.0f, SmoothOutQuart(Mathf.Clamp01(elapsed / 0.28f)));
            float thermalDrift = 1.0f + 0.085f * Mathf.Clamp01((elapsed - 0.28f) / 4.20f);
            float pillarH = MaxPillarHeight * vertRise * thermalDrift;

            // 2) 横臂略晚 0.055s 剧烈破空弹出（0.055s -> 0.34s），形成经典“冲天→展开十字”顿挫感
            float armLaunchRaw = Mathf.Clamp01((elapsed - 0.055f) / 0.285f);
            float armExtend = SmoothOutQuint(armLaunchRaw);
            float armSpan = MaxCrossArmSpan * armExtend * (1.0f + 0.06f * Mathf.Clamp01((elapsed - 0.34f) / 3.8f));

            // 3) 底部始终扎根于海面/地表以下（BaseAnchorSink），仅靠热柱整体微升拉长，绝不悬空离地
            float effectiveVertH = Mathf.Max(0.1f, pillarH - BaseAnchorSink);
            float armY = BaseAnchorSink + effectiveVertH * CrossArmHeightRatio;

            // 4) 保持与消散曲线：0.0..2.15s 饱满炽烈，2.15..5.60s 逐步收细冷却消融
            float coolT = Mathf.Clamp01((elapsed - 2.10f) / (Lifetime - 2.10f));
            float coreFade = 1.0f - Mathf.Pow(Mathf.Clamp01((elapsed - 1.55f) / 2.65f), 1.35f);
            float plasmaFade = 1.0f - Mathf.Pow(coolT, 1.25f);
            float auraFade = 1.0f - Mathf.Pow(Mathf.Clamp01((elapsed - 2.25f) / (Lifetime - 2.25f)), 1.15f);

            // 5) 经典 EVA 透過光高频呼吸脉动（胶片曝光微颤）
            float flicker = 1.0f
                + 0.065f * Mathf.Sin(elapsed * 47.0f)
                + 0.040f * Mathf.Sin(elapsed * 83.0f + 1.3f);
            float pulseWidth = 1.0f + 0.032f * Mathf.Sin(elapsed * 31.0f);

            // 6) 宽度包络（起爆瞬间略微膨胀过冲，消散期逐渐抽细为光丝）
            float surgeOvershoot = 1.0f + 0.22f * Mathf.Exp(-elapsed * 5.2f);
            float vertWidthScale = (0.35f + 0.65f * vertRise) * surgeOvershoot * pulseWidth * Mathf.Lerp(1.0f, 0.22f, Mathf.Pow(coolT, 1.15f));
            float armWidthScale = armExtend * surgeOvershoot * pulseWidth * Mathf.Lerp(1.0f, 0.16f, Mathf.Pow(coolT, 1.05f));

            // 7) 色温冷却曲线：炽白(0.0..1.2s) -> 暖桃粉橙 -> 猩红 -> 深暗宝石红
            Color coreCol = Color.Lerp(
                new Color(1.00f, 0.99f, 0.95f, 1.0f),
                new Color(1.00f, 0.58f, 0.42f, 1.0f),
                Mathf.Clamp01((elapsed - 1.20f) / 2.20f));
            coreCol.a = Mathf.Clamp01(coreFade * flicker * 0.96f);

            Color plasmaCol = Color.Lerp(
                new Color(1.00f, 0.46f, 0.34f, 1.0f),
                new Color(0.95f, 0.11f, 0.17f, 1.0f),
                Mathf.Clamp01((elapsed - 1.30f) / 2.60f));
            plasmaCol.a = Mathf.Clamp01(plasmaFade * flicker * 0.88f);

            Color auraCol = Color.Lerp(
                new Color(0.98f, 0.16f, 0.20f, 1.0f),
                new Color(0.76f, 0.04f, 0.13f, 1.0f),
                Mathf.Clamp01((elapsed - 1.60f) / 3.20f));
            auraCol.a = Mathf.Clamp01(auraFade * (0.26f + 0.04f * Mathf.Sin(elapsed * 29.0f)));

            Color haloCol = Color.Lerp(
                new Color(1.00f, 0.24f, 0.24f, 1.0f),
                new Color(0.84f, 0.05f, 0.14f, 1.0f),
                Mathf.Clamp01((elapsed - 1.45f) / 3.10f));
            haloCol.a = Mathf.Clamp01(auraFade * (0.88f + 0.08f * Mathf.Sin(elapsed * 29.0f)));

            // --- 1. 更新 3D 纵柱 ---
            float vertBaseR = 4.6f * vertWidthScale;
            Vector3 vertPos = new Vector3(0f, BaseAnchorSink, 0f);

            if (_vertCoreTr != null)
            {
                _vertCoreTr.localPosition = vertPos;
                _vertCoreTr.localScale = new Vector3(vertBaseR, effectiveVertH, vertBaseR);
                SetVertexMatColor(_matVertCore, coreCol);
            }
            if (_vertPlasmaTr != null)
            {
                _vertPlasmaTr.localPosition = vertPos;
                _vertPlasmaTr.localScale = new Vector3(vertBaseR * 1.48f, effectiveVertH * 1.015f, vertBaseR * 1.48f);
                SetAdditiveTexColor(_matVertPlasma, plasmaCol);
                // 内部高能等离子沿纵柱高速向上奔涌
                _matVertPlasma.mainTextureOffset = new Vector2(elapsed * 0.12f, -elapsed * 1.85f);
            }
            if (_vertAuraTr != null)
            {
                _vertAuraTr.localPosition = vertPos;
                _vertAuraTr.localScale = new Vector3(vertBaseR * 1.92f, effectiveVertH * 1.03f, vertBaseR * 1.92f);
                SetVertexMatColor(_matVertAura, auraCol);
            }
            if (_vertFeatheredHaloTr != null)
            {
                _vertFeatheredHaloTr.localPosition = vertPos;
                _vertFeatheredHaloTr.localScale = new Vector3(vertBaseR * 4.40f, effectiveVertH * 1.12f, 1f);
                SetVertexMatColor(_matVertFeatheredHalo, haloCol);
            }

            // --- 2. 更新 3D 横臂 ---
            float armBaseR = 3.85f * armWidthScale;
            Vector3 armPos = new Vector3(0f, armY, 0f);
            bool armsVisible = armSpan > 0.2f && auraFade > 0.005f;

            if (_armCoreTr != null)
            {
                _armCoreTr.gameObject.SetActive(armsVisible);
                _armCoreTr.localPosition = armPos;
                _armCoreTr.localScale = new Vector3(armSpan, armBaseR, armBaseR);
                SetVertexMatColor(_matArmCore, coreCol);
            }
            if (_armPlasmaTr != null)
            {
                _armPlasmaTr.gameObject.SetActive(armsVisible);
                _armPlasmaTr.localPosition = armPos;
                _armPlasmaTr.localScale = new Vector3(armSpan * 1.03f, armBaseR * 1.50f, armBaseR * 1.50f);
                SetAdditiveTexColor(_matArmPlasma, plasmaCol);
                // 等离子流自交点对称向左右翼尖高速喷射
                _matArmPlasma.mainTextureOffset = new Vector2(-elapsed * 0.18f, -elapsed * 1.95f);
            }
            if (_armAuraTr != null)
            {
                _armAuraTr.gameObject.SetActive(armsVisible);
                _armAuraTr.localPosition = armPos;
                _armAuraTr.localScale = new Vector3(armSpan * 1.05f, armBaseR * 1.96f, armBaseR * 1.96f);
                SetVertexMatColor(_matArmAura, auraCol);
            }
            if (_armFeatheredHaloTr != null)
            {
                _armFeatheredHaloTr.gameObject.SetActive(armsVisible);
                _armFeatheredHaloTr.localPosition = armPos;
                _armFeatheredHaloTr.localScale = new Vector3(armSpan * 1.24f, armBaseR * 4.50f, 1f);
                SetVertexMatColor(_matArmFeatheredHalo, haloCol);
            }

            // --- 3. 交点炽热核心球与全向透過光大光晕 ---
            float juncPulse = 1.0f + 0.14f * Mathf.Exp(-Mathf.Max(0f, elapsed - 0.06f) * 4.0f);
            if (_junctionCoreTr != null)
            {
                float jcR = Mathf.Max(0.01f, 8.8f * armWidthScale * juncPulse);
                _junctionCoreTr.gameObject.SetActive(armsVisible);
                _junctionCoreTr.localPosition = armPos;
                _junctionCoreTr.localScale = new Vector3(jcR * 1.12f, jcR * 1.25f, jcR * 1.12f);
                SetVertexMatColor(_matJunctionCore, coreCol);
            }

            // 宽阔柔和的透過光大气辉光（让远距离观察也拥有剧院版红粉光晕）
            if (_vertSkyBloomTr != null)
            {
                _vertSkyBloomTr.localPosition = new Vector3(0f, BaseAnchorSink + effectiveVertH * 0.50f, 0f);
                _vertSkyBloomTr.localScale = new Vector3(46f * (0.45f + 0.55f * vertWidthScale), effectiveVertH * 1.26f, 1f);
                Color bloomV = new Color(0.98f, 0.15f, 0.22f, Mathf.Clamp01(auraFade * 0.62f * flicker));
                SetAdditiveTexColor(_matVertSkyBloom, bloomV);
            }
            if (_armSkyBloomTr != null)
            {
                _armSkyBloomTr.gameObject.SetActive(armsVisible);
                _armSkyBloomTr.localPosition = armPos;
                _armSkyBloomTr.localScale = new Vector3(armSpan * 1.48f, 34f * (0.45f + 0.55f * armWidthScale), 1f);
                Color bloomH = new Color(0.98f, 0.17f, 0.22f, Mathf.Clamp01(auraFade * 0.58f * flicker));
                SetAdditiveTexColor(_matArmSkyBloom, bloomH);
            }

            if (_junctionFullBillboard != null)
            {
                _junctionFullBillboard.localPosition = armPos;
            }
            if (_junctionBloomOuterTr != null)
            {
                float jbOut = 58f * armExtend * Mathf.Lerp(1.0f, 0.45f, coolT);
                _junctionBloomOuterTr.localScale = new Vector3(jbOut, jbOut, 1f);
                Color cOut = new Color(1.00f, 0.24f, 0.24f, Mathf.Clamp01(auraFade * 0.72f * flicker));
                SetAdditiveTexColor(_matJunctionBloomOuter, cOut);
            }
            if (_junctionBloomInnerTr != null)
            {
                float jbIn = 26f * armExtend * Mathf.Lerp(1.0f, 0.25f, coolT);
                _junctionBloomInnerTr.localScale = new Vector3(jbIn, jbIn, 1f);
                Color cIn = new Color(1.00f, 0.94f, 0.86f, Mathf.Clamp01(coreFade * 0.88f * flicker));
                SetAdditiveTexColor(_matJunctionBloomInner, cIn);
            }

            // 交点锋利光学十字星芒 + 变形镜头横向拉丝光晕（起爆前 2.2s 最耀眼）
            float flareEnv = armExtend * (1.0f - Mathf.Clamp01((elapsed - 0.18f) / 2.25f));
            flareEnv = flareEnv * flareEnv;
            bool flareVis = flareEnv > 0.005f;
            if (_junctionStarburstTr != null)
            {
                _junctionStarburstTr.gameObject.SetActive(flareVis);
                float sbScale = Mathf.Lerp(32f, 76f, armExtend) * (0.45f + 0.55f * flareEnv);
                _junctionStarburstTr.localScale = new Vector3(sbScale, sbScale, 1f);
                SetVertexMatColor(_matJunctionStarburst, new Color(1.00f, 0.90f, 0.82f, Mathf.Clamp01(flareEnv * 0.95f * flicker)));
            }
            if (_flareHorizTr != null)
            {
                _flareHorizTr.gameObject.SetActive(flareVis);
                float hLen = Mathf.Lerp(45f, 138f, armExtend) * (0.55f + 0.45f * flareEnv);
                float hWid = 7.5f * flareEnv;
                _flareHorizTr.localScale = new Vector3(hLen, hWid, 1f);
                SetAdditiveTexColor(_matFlareHoriz, new Color(1.00f, 0.72f, 0.62f, Mathf.Clamp01(flareEnv * 0.95f * flicker)));
            }
            if (_flareDiagATr != null && _flareDiagBTr != null)
            {
                _flareDiagATr.gameObject.SetActive(flareVis);
                _flareDiagBTr.gameObject.SetActive(flareVis);
                float dLen = 68f * armExtend * (0.45f + 0.55f * flareEnv);
                float dWid = 5.4f * flareEnv;
                _flareDiagATr.localScale = new Vector3(dLen, dWid, 1f);
                _flareDiagBTr.localScale = new Vector3(dLen, dWid, 1f);
                SetAdditiveTexColor(_matFlareDiag, new Color(1.00f, 0.88f, 0.80f, Mathf.Clamp01(flareEnv * 0.85f * flicker)));
            }

            // --- 4. 起爆瞬间奇点致盲闪光球 + 超音速马赫冷凝冲击穹顶 ---
            if (_detonationCoreTr != null)
            {
                float detT = Mathf.Clamp01(elapsed / 0.85f);
                bool detVis = detT < 0.995f;
                _detonationCoreTr.gameObject.SetActive(detVis);
                if (detVis)
                {
                    float detRad = Mathf.Lerp(5.5f, 34f, SmoothOutQuart(detT));
                    _detonationCoreTr.localPosition = new Vector3(0f, 4.0f + detRad * 0.16f, 0f);
                    _detonationCoreTr.localScale = new Vector3(detRad, detRad * 0.82f, detRad);
                    Color dc = Color.Lerp(
                        new Color(1.00f, 1.00f, 0.97f, 1.0f),
                        new Color(1.00f, 0.25f, 0.20f, 1.0f),
                        detT);
                    dc.a = Mathf.Pow(1.0f - detT, 1.55f) * 0.95f;
                    SetVertexMatColor(_matDetonationCore, dc);
                }
            }

            if (_machDomeTr != null)
            {
                float domeT = Mathf.Clamp01(elapsed / 1.05f);
                bool domeVis = domeT < 0.995f;
                _machDomeTr.gameObject.SetActive(domeVis);
                if (domeVis)
                {
                    float domeRad = Mathf.Lerp(4.0f, 74f, SmoothOutCubic(domeT));
                    _machDomeTr.localPosition = new Vector3(0f, -0.4f, 0f);
                    _machDomeTr.localScale = new Vector3(domeRad, domeRad * 0.72f, domeRad);
                    Color mc = Color.Lerp(
                        new Color(1.00f, 0.86f, 0.78f, 1.0f),
                        new Color(0.95f, 0.22f, 0.25f, 1.0f),
                        domeT);
                    mc.a = Mathf.Pow(1.0f - domeT, 1.45f) * 0.56f;
                    SetVertexMatColor(_matMachDome, mc);
                }
            }

            // 底部常驻火山根部能量穹丘（全程贴合海面承托光柱底座，同步冷却消散）
            if (_baseRootDomeTr != null)
            {
                bool rootVis = auraFade > 0.005f;
                _baseRootDomeTr.gameObject.SetActive(rootVis);
                if (rootVis)
                {
                    float rootGrow = SmoothOutQuart(Mathf.Clamp01(elapsed / 0.45f));
                    float rootRad = Mathf.Lerp(10f, 23f, rootGrow) * Mathf.Lerp(1.0f, 0.62f, coolT);
                    float rootH = Mathf.Lerp(7f, 15.5f, rootGrow) * Mathf.Lerp(1.0f, 0.45f, coolT);
                    _baseRootDomeTr.localPosition = new Vector3(0f, -1.6f, 0f);
                    _baseRootDomeTr.localScale = new Vector3(rootRad, rootH, rootRad);
                    Color rcBase = Color.Lerp(
                        new Color(1.00f, 0.68f, 0.50f, 1.0f),
                        new Color(0.88f, 0.09f, 0.16f, 1.0f),
                        Mathf.Clamp01(elapsed / 2.2f));
                    rcBase.a = Mathf.Clamp01(auraFade * 0.52f * flicker);
                    SetVertexMatColor(_matBaseRootDome, rcBase);
                }
            }

            // --- 5. 3 道环柱升腾扩张的大气压力环（EVA 标志性细节）---
            if (_shaftRingTrs != null)
            {
                float[] startDelays = { 0.04f, 0.14f, 0.28f };
                float[] durations = { 2.40f, 2.75f, 3.05f };
                float[] startHeights = { 10f, 30f, 64f };
                float[] endHeights = { 46f, 84f, 118f };
                float[] maxRadii = { 56f, 48f, 44f };

                for (int i = 0; i < _shaftRingTrs.Length; i++)
                {
                    Transform rTr = _shaftRingTrs[i];
                    if (rTr == null) continue;

                    float localAge = elapsed - startDelays[i];
                    if (localAge <= 0f || localAge >= durations[i])
                    {
                        rTr.gameObject.SetActive(false);
                        continue;
                    }

                    rTr.gameObject.SetActive(true);
                    float rt = localAge / durations[i];
                    float rad = Mathf.Lerp(8.5f, maxRadii[i], SmoothOutQuart(rt));
                    float yPos = Mathf.Lerp(startHeights[i], endHeights[i], SmoothOutCubic(rt));
                    float ringThickY = Mathf.Lerp(3.2f, 1.1f, rt);

                    rTr.localPosition = new Vector3(0f, yPos, 0f);
                    rTr.localScale = new Vector3(rad, ringThickY, rad);
                    rTr.localRotation = Quaternion.Euler(0f, elapsed * (22f + i * 11f), 0f);

                    float fadeIn = Mathf.Clamp01(rt / 0.08f);
                    float fadeOut = Mathf.Pow(1.0f - rt, 1.45f);
                    Color rc = Color.Lerp(
                        new Color(1.00f, 0.84f, 0.76f, 1.0f),
                        new Color(0.95f, 0.16f, 0.22f, 1.0f),
                        Mathf.Clamp01(rt * 1.4f));
                    rc.a = fadeIn * fadeOut * 0.76f;
                    SetVertexMatColor(_shaftRingMats[i], rc);
                }
            }

            // --- 6. 2 条环绕主柱螺旋升腾的能量光带 ---
            if (_helixATr != null && _helixBTr != null)
            {
                float hxFade = Mathf.Clamp01(elapsed / 0.16f) * (1.0f - Mathf.Pow(Mathf.Clamp01((elapsed - 1.40f) / 2.80f), 1.3f));
                bool hxVis = hxFade > 0.01f;
                _helixATr.gameObject.SetActive(hxVis);
                _helixBTr.gameObject.SetActive(hxVis);
                if (hxVis)
                {
                    float hxR = Mathf.Lerp(7.8f, 14.5f, Mathf.Clamp01(elapsed / 3.2f)) * (0.4f + 0.6f * vertWidthScale);
                    float hxH = effectiveVertH * 0.78f;
                    float spin = elapsed * 135f;
                    _helixATr.localPosition = new Vector3(0f, BaseAnchorSink + elapsed * 2.2f, 0f);
                    _helixATr.localScale = new Vector3(hxR, hxH, hxR);
                    _helixATr.localRotation = Quaternion.Euler(0f, spin, 0f);

                    _helixBTr.localPosition = new Vector3(0f, BaseAnchorSink + 6f + elapsed * 2.2f, 0f);
                    _helixBTr.localScale = new Vector3(hxR * 1.12f, hxH * 0.92f, hxR * 1.12f);
                    _helixBTr.localRotation = Quaternion.Euler(0f, spin + 180f, 0f);

                    Color hc = Color.Lerp(
                        new Color(1.00f, 0.76f, 0.62f, 1.0f),
                        new Color(0.96f, 0.18f, 0.24f, 1.0f),
                        Mathf.Clamp01(elapsed / 2.5f));
                    hc.a = hxFade * 0.62f * flicker;
                    SetVertexMatColor(_matHelix, hc);
                }
            }

            // --- 7. 海面/地表双层扩散冲击波环与海面红光反射池 ---
            if (_groundWavePrimaryTr != null)
            {
                float gw1T = Mathf.Clamp01(elapsed / 1.85f);
                bool vis1 = gw1T < 0.995f;
                _groundWavePrimaryTr.gameObject.SetActive(vis1);
                if (vis1)
                {
                    float d1 = Mathf.Lerp(14f, 184f, SmoothOutQuart(gw1T));
                    _groundWavePrimaryTr.localPosition = new Vector3(0f, 0.42f, 0f);
                    _groundWavePrimaryTr.localScale = new Vector3(d1, d1, 1f);
                    Color c1 = Color.Lerp(
                        new Color(1.00f, 0.92f, 0.85f, 1.0f),
                        new Color(1.00f, 0.26f, 0.22f, 1.0f),
                        gw1T);
                    c1.a = Mathf.Pow(1.0f - gw1T, 1.35f) * 0.92f;
                    SetAdditiveTexColor(_matGroundWavePrimary, c1);
                }
            }

            if (_groundWaveSecondaryTr != null)
            {
                float gw2Age = elapsed - 0.12f;
                float gw2T = Mathf.Clamp01(gw2Age / 2.55f);
                bool vis2 = gw2Age > 0f && gw2T < 0.995f;
                _groundWaveSecondaryTr.gameObject.SetActive(vis2);
                if (vis2)
                {
                    float d2 = Mathf.Lerp(12f, 146f, SmoothOutCubic(gw2T));
                    _groundWaveSecondaryTr.localPosition = new Vector3(0f, 0.30f, 0f);
                    _groundWaveSecondaryTr.localScale = new Vector3(d2, d2, 1f);
                    _groundWaveSecondaryTr.localRotation = Quaternion.Euler(90f, elapsed * 14f, 0f);
                    Color c2 = Color.Lerp(
                        new Color(1.00f, 0.48f, 0.32f, 1.0f),
                        new Color(0.85f, 0.08f, 0.14f, 1.0f),
                        gw2T);
                    c2.a = Mathf.Pow(1.0f - gw2T, 1.25f) * 0.78f;
                    SetAdditiveTexColor(_matGroundWaveSecondary, c2);
                }
            }

            if (_seaGlowPoolTr != null)
            {
                float poolRad = Mathf.Lerp(32f, 128f, SmoothOutCubic(Mathf.Clamp01(elapsed / 0.85f))) * Mathf.Lerp(1.0f, 0.72f, coolT);
                _seaGlowPoolTr.localPosition = new Vector3(0f, 0.20f, 0f);
                _seaGlowPoolTr.localScale = new Vector3(poolRad, poolRad, 1f);
                Color pc = Color.Lerp(
                    new Color(1.00f, 0.44f, 0.30f, 1.0f),
                    new Color(0.85f, 0.07f, 0.14f, 1.0f),
                    Mathf.Clamp01(elapsed / 2.2f));
                pc.a = Mathf.Clamp01(auraFade * 0.72f * flicker);
                SetAdditiveTexColor(_matSeaGlowPool, pc);
            }

            // --- 8. 动态世界光照 ---
            if (_blastLight != null)
            {
                float flashBoost = 6.0f * Mathf.Exp(-elapsed * 5.5f);
                float baseIntensity = (5.8f * auraFade + flashBoost) * flicker;
                _blastLight.intensity = Mathf.Max(0f, baseIntensity);
                _blastLight.range = Mathf.Lerp(260f, 150f, coolT);
                _blastLight.color = Color.Lerp(
                    new Color(1.00f, 0.92f, 0.85f, 1f),
                    new Color(1.00f, 0.20f, 0.18f, 1f),
                    Mathf.Clamp01(elapsed / 0.55f));
                if (_blastLightTr != null)
                {
                    _blastLightTr.localPosition = new Vector3(0f, Mathf.Lerp(18f, 64f, Mathf.Clamp01(elapsed / 1.4f)), 0f);
                }
            }
        }

        private void UpdateBillboards()
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 camPos = cam.transform.position;
            if (_yawBillboardPivot != null)
            {
                Vector3 toCamFlat = camPos - _origin;
                toCamFlat.y = 0f;
                if (toCamFlat.sqrMagnitude > 0.001f)
                {
                    _yawBillboardPivot.rotation = Quaternion.LookRotation(-toCamFlat.normalized, Vector3.up);
                }
            }

            if (_junctionFullBillboard != null)
            {
                Vector3 toCam = camPos - _junctionFullBillboard.position;
                if (toCam.sqrMagnitude > 0.001f)
                {
                    _junctionFullBillboard.rotation = Quaternion.LookRotation(-toCam.normalized, cam.transform.up);
                }
            }
        }

        // =========================================================================
        // 粒子系统构建（逆光黑红基浪烟云 + 火山火云 + 海水蒸汽喷流 + 升腾余烬）
        // =========================================================================
        private ParticleSystem BuildBaseDarkSmokeParticles()
        {
            GameObject go = new GameObject("BaseBacklitDarkSmoke");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 2.2f, 0f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.duration = 2.6f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.6f, 4.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(9f, 22f);
            main.startSize = new ParticleSystem.MinMaxCurve(11f, 23f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.22f, 0.04f, 0.05f, 0.88f),
                new Color(0.08f, 0.03f, 0.04f, 0.92f));
            main.gravityModifier = -0.14f; // 热气流缓慢抬升形成基浪烟冠
            main.maxParticles = 85;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0.04f, 36),
                new ParticleSystem.Burst(0.24f, 20),
                new ParticleSystem.Burst(1.10f, 16)
            });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 12.5f;
            shape.radiusThickness = 0.35f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var limitVel = ps.limitVelocityOverLifetime;
            limitVel.enabled = true;
            limitVel.dampen = 0.10f;
            limitVel.limit = 4.5f;

            var sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            AnimationCurve sc = new AnimationCurve();
            sc.AddKey(0f, 0.45f);
            sc.AddKey(0.25f, 1.15f);
            sc.AddKey(1.0f, 1.85f);
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, sc);

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(0.42f, 0.08f, 0.08f), 0.0f),
                    new GradientColorKey(new Color(0.14f, 0.04f, 0.05f), 0.35f),
                    new GradientColorKey(new Color(0.09f, 0.05f, 0.06f), 1.0f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.0f, 0.0f),
                    new GradientAlphaKey(0.82f, 0.12f),
                    new GradientAlphaKey(0.62f, 0.62f),
                    new GradientAlphaKey(0.0f, 1.0f)
                });
            colLife.color = new ParticleSystem.MinMaxGradient(g);

            var rotLife = ps.rotationOverLifetime;
            rotLife.enabled = true;
            rotLife.z = new ParticleSystem.MinMaxCurve(-0.55f, 0.55f);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = CreateAlphaTexMat("IR_Eva_DarkSmokeMat", _texCloudPuff, 3030);
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }

            ps.Play();
            return ps;
        }

        private ParticleSystem BuildWaterSprayParticles()
        {
            GameObject go = new GameObject("BaseWaterSprayPlume");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.8f, 0f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.duration = 2.0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(18f, 36f);
            main.startSize = new ParticleSystem.MinMaxCurve(7f, 15f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.00f, 0.84f, 0.82f, 0.66f),
                new Color(0.95f, 0.65f, 0.68f, 0.52f));
            main.gravityModifier = 0.68f;
            main.maxParticles = 55;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0.02f, 44)
            });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 52f;
            shape.radius = 11.0f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            AnimationCurve sc = new AnimationCurve();
            sc.AddKey(0f, 0.50f);
            sc.AddKey(0.45f, 1.35f);
            sc.AddKey(1.0f, 1.90f);
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, sc);

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(1.00f, 0.86f, 0.84f), 0.0f),
                    new GradientColorKey(new Color(0.94f, 0.56f, 0.60f), 0.55f),
                    new GradientColorKey(new Color(0.85f, 0.72f, 0.74f), 1.0f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.0f, 0.0f),
                    new GradientAlphaKey(0.62f, 0.14f),
                    new GradientAlphaKey(0.32f, 0.70f),
                    new GradientAlphaKey(0.0f, 1.0f)
                });
            colLife.color = new ParticleSystem.MinMaxGradient(g);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = CreateAlphaTexMat("IR_Eva_WaterSprayMat", _texCloudPuff, 3040);
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }

            ps.Play();
            return ps;
        }

        private ParticleSystem BuildBaseVolcanicFireParticles()
        {
            GameObject go = new GameObject("BaseVolcanicPlasmaClouds");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 3.0f, 0f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.duration = 2.0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 22f);
            main.startSize = new ParticleSystem.MinMaxCurve(9f, 20f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.00f, 0.62f, 0.42f, 0.80f),
                new Color(1.00f, 0.22f, 0.20f, 0.75f));
            main.gravityModifier = -0.55f;
            main.maxParticles = 55;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0.00f, 30),
                new ParticleSystem.Burst(0.18f, 18)
            });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 9.5f;

            var limitVel = ps.limitVelocityOverLifetime;
            limitVel.enabled = true;
            limitVel.dampen = 0.12f;
            limitVel.limit = 6.0f;

            var sizeLife = ps.sizeOverLifetime;
            sizeLife.enabled = true;
            AnimationCurve sc = new AnimationCurve();
            sc.AddKey(0f, 0.55f);
            sc.AddKey(0.35f, 1.25f);
            sc.AddKey(1.0f, 1.65f);
            sizeLife.size = new ParticleSystem.MinMaxCurve(1f, sc);

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(1.00f, 0.94f, 0.84f), 0.0f),
                    new GradientColorKey(new Color(1.00f, 0.36f, 0.28f), 0.32f),
                    new GradientColorKey(new Color(0.86f, 0.08f, 0.14f), 1.0f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.0f, 0.0f),
                    new GradientAlphaKey(0.75f, 0.10f),
                    new GradientAlphaKey(0.42f, 0.65f),
                    new GradientAlphaKey(0.0f, 1.0f)
                });
            colLife.color = new ParticleSystem.MinMaxGradient(g);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                Material m = CreateAdditiveTexMat("IR_Eva_BaseFireMat", _texCloudPuff, 3110);
                SetAdditiveTexColor(m, new Color(1f, 1f, 1f, 0.85f));
                psr.sharedMaterial = m;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }

            ps.Play();
            return ps;
        }

        private ParticleSystem BuildRisingEmbersParticles()
        {
            GameObject go = new GameObject("RisingEvaEmbers");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 18f, 0f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.duration = 1.8f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(12f, 34f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 2.6f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.00f, 0.92f, 0.78f, 1.0f),
                new Color(1.00f, 0.28f, 0.24f, 1.0f));
            main.gravityModifier = -0.32f;
            main.maxParticles = 120;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 24f;
            emission.SetBursts(new ParticleSystem.Burst[]
            {
                new ParticleSystem.Burst(0.05f, 45),
                new ParticleSystem.Burst(0.35f, 30)
            });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 28f;
            shape.radius = 12f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 4.5f;
            noise.frequency = 0.45f;
            noise.scrollSpeed = 0.8f;

            var colLife = ps.colorOverLifetime;
            colLife.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(1.00f, 0.96f, 0.88f), 0.0f),
                    new GradientColorKey(new Color(1.00f, 0.40f, 0.28f), 0.42f),
                    new GradientColorKey(new Color(0.92f, 0.10f, 0.16f), 1.0f)
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.0f, 0.0f),
                    new GradientAlphaKey(1.0f, 0.12f),
                    new GradientAlphaKey(0.80f, 0.70f),
                    new GradientAlphaKey(0.0f, 1.0f)
                });
            colLife.color = new ParticleSystem.MinMaxGradient(g);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                Material m = CreateAdditiveTexMat("IR_Eva_EmbersMat", _texEmber, 3115);
                SetAdditiveTexColor(m, Color.white);
                psr.sharedMaterial = m;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }

            ps.Play();
            return ps;
        }

        // =========================================================================
        // 节点与材质辅助方法（100% 适配 Raft 内置着色器，零缺失/零黑框）
        // =========================================================================
        private Transform MakeMeshNode(string name, Transform parent, Mesh mesh, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go.transform;
        }

        private Material CreateAdditiveVertexMat(string name, int renderQueue)
        {
            Material m = new Material(_shaderInternalColored);
            m.name = name;
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.One);
            m.SetInt("_Cull", (int)CullMode.Off);
            m.SetInt("_ZWrite", 0);
            m.renderQueue = renderQueue;
            m.color = Color.white;
            _ownedMaterials.Add(m);
            return m;
        }

        private Material CreateAdditiveTexMat(string name, Texture2D tex, int renderQueue)
        {
            Material m = new Material(_shaderAdditiveTex);
            m.name = name;
            m.mainTexture = tex;
            m.renderQueue = renderQueue;
            if (_additiveTexUsesTintColor)
            {
                m.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            }
            else
            {
                m.color = Color.white;
            }
            _ownedMaterials.Add(m);
            return m;
        }

        private Material CreateAlphaTexMat(string name, Texture2D tex, int renderQueue)
        {
            Material m = new Material(_shaderAlphaTex);
            m.name = name;
            m.mainTexture = tex;
            m.color = Color.white;
            m.renderQueue = renderQueue;
            _ownedMaterials.Add(m);
            return m;
        }

        private static void SetVertexMatColor(Material m, Color c)
        {
            if (m != null)
            {
                m.color = c;
            }
        }

        private static void SetAdditiveTexColor(Material m, Color c)
        {
            if (m == null) return;
            if (_additiveTexUsesTintColor)
            {
                // Legacy Shaders/Particles/Additive 内部乘以 2.0，因此 0.62 系数可获得适度过曝的剧院版 HDR 质感
                m.SetColor("_TintColor", new Color(
                    Mathf.Clamp01(c.r * 0.62f),
                    Mathf.Clamp01(c.g * 0.62f),
                    Mathf.Clamp01(c.b * 0.62f),
                    Mathf.Clamp01(c.a * 0.65f)));
            }
            else
            {
                m.color = c;
            }
        }

        // =========================================================================
        // 缓动数学
        // =========================================================================
        private static float SmoothOutCubic(float x)
        {
            float inv = 1f - Mathf.Clamp01(x);
            return 1f - inv * inv * inv;
        }

        private static float SmoothOutQuart(float x)
        {
            float inv = 1f - Mathf.Clamp01(x);
            float inv2 = inv * inv;
            return 1f - inv2 * inv2;
        }

        private static float SmoothOutQuint(float x)
        {
            float inv = 1f - Mathf.Clamp01(x);
            float inv2 = inv * inv;
            return 1f - inv2 * inv2 * inv;
        }

        // =========================================================================
        // 共享静态程序化资产初始化（网格 + 纹理 + 着色器探测）
        // =========================================================================
        private static void EnsureSharedAssets()
        {
            if (_sharedAssetsBuilt)
            {
                return;
            }

            ResolveShaders();

            _meshTaperedColumn = BuildTaperedColumnMesh(24, 26);
            _meshCrossArmPair = BuildCrossArmPairMesh(20, 28);
            _meshFeatheredVertHalo = BuildFeatheredVertHaloMesh(28);
            _meshFeatheredArmHalo = BuildFeatheredArmHaloMesh(28);
            _meshJunctionStarburst = BuildJunctionStarburstMesh();
            _meshJunctionCore = BuildStarSphereMesh(20, 14);
            _meshMachDome = BuildMachDomeMesh(32, 16);
            _meshHaloRing = BuildHaloRingMesh(48);
            _meshHelixRibbon = BuildHelixRibbonMesh(48, 1.75f);
            _meshUnitQuad = BuildUnitQuadMesh();

            _texPlasmaStream = GeneratePlasmaStreamTexture(256);
            _texSoftGlow = GenerateSoftOpticalGlowTexture(256);
            _texFlareRay = GenerateFlareRayTexture(256, 64);
            _texShockRing = GenerateShockwaveRingTexture(256);
            _texCloudPuff = GenerateCloudPuffTexture(128);
            _texEmber = GenerateEmberTexture(64);

            _sharedAssetsBuilt = true;
        }

        private static void ResolveShaders()
        {
            _shaderInternalColored = Shader.Find("Hidden/Internal-Colored");
            if (_shaderInternalColored == null)
            {
                _shaderInternalColored = Shader.Find("Sprites/Default");
            }

            _shaderAlphaTex = Shader.Find("Sprites/Default");
            if (_shaderAlphaTex == null)
            {
                _shaderAlphaTex = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            }
            if (_shaderAlphaTex == null)
            {
                _shaderAlphaTex = Shader.Find("UI/Default");
            }

            // 优先探测支持 _TintColor 的真正 Additive 粒子着色器；若打包裁剪则无缝回退至 Sprites/Default
            string[] addCandidates = new string[]
            {
                "Legacy Shaders/Particles/Additive",
                "Particles/Additive"
            };
            _shaderAdditiveTex = null;
            _additiveTexUsesTintColor = false;
            for (int i = 0; i < addCandidates.Length; i++)
            {
                Shader s = Shader.Find(addCandidates[i]);
                if (s != null)
                {
                    Material probe = new Material(s);
                    bool hasTint = probe.HasProperty("_TintColor");
                    Destroy(probe);
                    if (hasTint)
                    {
                        _shaderAdditiveTex = s;
                        _additiveTexUsesTintColor = true;
                        break;
                    }
                }
            }
            if (_shaderAdditiveTex == null)
            {
                _shaderAdditiveTex = _shaderAlphaTex;
                _additiveTexUsesTintColor = false;
            }
        }

        // =========================================================================
        // 程序化 3D 网格构建
        // =========================================================================

        /// <summary>
        /// 3D 垂直光柱网格（y ∈ [0, 1]）：底座呈火山喷涌喇叭口扩张，中段厚重挺拔并在十字交点(0.645)处微膨融合，顶部圆润微尖收束。
        /// </summary>
        private static Mesh BuildTaperedColumnMesh(int radialSegs, int heightSegs)
        {
            int ringVerts = radialSegs + 1;
            int vertCount = ringVerts * (heightSegs + 1);
            Vector3[] verts = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            Color[] colors = new Color[vertCount];
            int[] tris = new int[radialSegs * heightSegs * 6];

            int vi = 0;
            for (int iy = 0; iy <= heightSegs; iy++)
            {
                float v = (float)iy / heightSegs;

                // 半径曲线：底座喇叭张开 + 交点能量鼓包 + 顶端圆顶收尖
                float baseFlare = 0.58f * Mathf.Exp(-v * 14.0f);
                float shaftBody = Mathf.Lerp(1.04f, 0.84f, v);
                float juncDist = (v - CrossArmHeightRatio) / 0.095f;
                float juncSwell = 0.22f * Mathf.Exp(-juncDist * juncDist);

                float tipCap = 1.0f;
                if (v > 0.89f)
                {
                    float uTip = (v - 0.89f) / 0.11f;
                    tipCap = Mathf.Sqrt(Mathf.Max(0.0004f, 1.0f - uTip * uTip));
                }

                float radius = (shaftBody + baseFlare + juncSwell) * tipCap;

                // 顶部柔和羽化，底部因深扎海面以下保持饱满衔接
                float alpha = 1.0f;
                if (v > 0.88f)
                {
                    alpha *= Mathf.Clamp01((1.0f - v) / 0.12f);
                    alpha = Mathf.Sqrt(alpha);
                }

                // 交点与底部能量更炽烈
                float heatBoost = 0.88f + 0.12f * Mathf.Exp(-juncDist * juncDist);

                for (int ix = 0; ix <= radialSegs; ix++)
                {
                    float u = (float)ix / radialSegs;
                    float ang = u * Mathf.PI * 2f;
                    float cx = Mathf.Cos(ang);
                    float cz = Mathf.Sin(ang);

                    verts[vi] = new Vector3(cx * radius, v, cz * radius);
                    uvs[vi] = new Vector2(u * 2.0f, v * 3.8f);
                    colors[vi] = new Color(heatBoost, heatBoost, heatBoost, alpha);
                    vi++;
                }
            }

            int ti = 0;
            for (int iy = 0; iy < heightSegs; iy++)
            {
                int row0 = iy * ringVerts;
                int row1 = (iy + 1) * ringVerts;
                for (int ix = 0; ix < radialSegs; ix++)
                {
                    int a = row0 + ix;
                    int b = row0 + ix + 1;
                    int c = row1 + ix;
                    int d = row1 + ix + 1;

                    tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                    tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
                }
            }

            Mesh m = new Mesh();
            m.name = "IR_EvaTaperedColumnMesh";
            m.vertices = verts;
            m.uv = uvs;
            m.colors = colors;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// 3D 水平十字双翼网格（x ∈ [-0.5, +0.5]）：中心交点自然倒角扩张融合，双翼呈饱满梭形并在两翼末端柔和收尖；
        /// UV.y 采用对称 |x| 映射，滚动 UV 时等离子能量同时向左右双翼高速喷射。
        /// </summary>
        private static Mesh BuildCrossArmPairMesh(int radialSegs, int spanSegs)
        {
            int ringVerts = radialSegs + 1;
            int vertCount = ringVerts * (spanSegs + 1);
            Vector3[] verts = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            Color[] colors = new Color[vertCount];
            int[] tris = new int[radialSegs * spanSegs * 6];

            int vi = 0;
            for (int ix = 0; ix <= spanSegs; ix++)
            {
                float frac = (float)ix / spanSegs;
                float xPos = frac - 0.5f;         // -0.5 .. +0.5
                float s = Mathf.Abs(xPos) * 2.0f; // 0 (交点) .. 1 (翼尖)

                // 中心倒角扩张 + 主翼渐细 + 翼尖圆润锋锐收束
                float centerFillet = 0.44f * Mathf.Exp(-s * s * 18.0f);
                float armBody = Mathf.Lerp(1.02f, 0.72f, s);
                float tipCap = 1.0f;
                if (s > 0.80f)
                {
                    float uTip = (s - 0.80f) / 0.20f;
                    tipCap = Mathf.Sqrt(Mathf.Max(0.0004f, 1.0f - uTip * uTip));
                }

                float radius = (armBody + centerFillet) * tipCap;

                float alpha = 1.0f;
                if (s > 0.78f)
                {
                    alpha = Mathf.Sqrt(Mathf.Clamp01((1.0f - s) / 0.22f));
                }
                float heat = Mathf.Lerp(1.0f, 0.86f, s);

                for (int ir = 0; ir <= radialSegs; ir++)
                {
                    float u = (float)ir / radialSegs;
                    float ang = u * Mathf.PI * 2f;
                    float cy = Mathf.Cos(ang);
                    float cz = Mathf.Sin(ang);

                    verts[vi] = new Vector3(xPos, cy * radius, cz * radius);
                    uvs[vi] = new Vector2(u * 2.0f, s * 2.6f);
                    colors[vi] = new Color(heat, heat, heat, alpha);
                    vi++;
                }
            }

            int ti = 0;
            for (int ix = 0; ix < spanSegs; ix++)
            {
                int row0 = ix * ringVerts;
                int row1 = (ix + 1) * ringVerts;
                for (int ir = 0; ir < radialSegs; ir++)
                {
                    int a = row0 + ir;
                    int b = row0 + ir + 1;
                    int c = row1 + ir;
                    int d = row1 + ir + 1;

                    tris[ti++] = a; tris[ti++] = b; tris[ti++] = c;
                    tris[ti++] = b; tris[ti++] = d; tris[ti++] = c;
                }
            }

            Mesh m = new Mesh();
            m.name = "IR_EvaCrossArmPairMesh";
            m.vertices = verts;
            m.uv = uvs;
            m.colors = colors;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// 面向摄像机的纵向羽化透過光大光晕带（外缘 Alpha 严格归零，彻底消除任何 3D 圆柱硬边界，还原 EVA 胶片背光扩散）。
        /// </summary>
        private static Mesh BuildFeatheredVertHaloMesh(int heightSegs)
        {
            float[] profX = { -1.00f, -0.62f, -0.28f, 0.00f, 0.28f, 0.62f, 1.00f };
            float[] profA = {  0.00f,  0.18f,  0.64f, 1.00f, 0.64f, 0.18f, 0.00f };
            // 中心偏暖粉白，外缘过渡至深猩红洋红
            Color[] profC =
            {
                new Color(0.75f, 0.05f, 0.16f, 0.00f),
                new Color(0.92f, 0.14f, 0.20f, 0.18f),
                new Color(1.00f, 0.42f, 0.34f, 0.64f),
                new Color(1.00f, 0.78f, 0.68f, 1.00f),
                new Color(1.00f, 0.42f, 0.34f, 0.64f),
                new Color(0.92f, 0.14f, 0.20f, 0.18f),
                new Color(0.75f, 0.05f, 0.16f, 0.00f)
            };

            int cols = profX.Length;
            Vector3[] verts = new Vector3[cols * (heightSegs + 1)];
            Vector2[] uvs = new Vector2[cols * (heightSegs + 1)];
            Color[] colors = new Color[cols * (heightSegs + 1)];
            int[] tris = new int[(cols - 1) * heightSegs * 6];

            int vi = 0;
            for (int iy = 0; iy <= heightSegs; iy++)
            {
                float v = (float)iy / heightSegs;
                float baseFlare = 0.65f * Mathf.Exp(-v * 11.0f);
                float juncDist = (v - CrossArmHeightRatio) / 0.11f;
                float juncSwell = 0.40f * Mathf.Exp(-juncDist * juncDist);
                float widthProfile = Mathf.Lerp(1.05f, 0.78f, v) + baseFlare + juncSwell;

                // 顶部与底部柔和羽化至 0
                float vAlpha = 1.0f;
                if (v > 0.80f)
                {
                    float ut = (v - 0.80f) / 0.20f;
                    vAlpha *= (1.0f - ut) * (1.0f - ut);
                    widthProfile *= Mathf.Lerp(1.0f, 0.42f, ut);
                }
                if (v < 0.05f)
                {
                    vAlpha *= Mathf.Clamp01(v / 0.05f);
                }

                for (int ix = 0; ix < cols; ix++)
                {
                    verts[vi] = new Vector3(profX[ix] * widthProfile, v, 0f);
                    uvs[vi] = new Vector2((float)ix / (cols - 1), v);
                    Color c = profC[ix];
                    c.a = profA[ix] * vAlpha;
                    colors[vi] = c;
                    vi++;
                }
            }

            int ti = 0;
            for (int iy = 0; iy < heightSegs; iy++)
            {
                int r0 = iy * cols;
                int r1 = (iy + 1) * cols;
                for (int ix = 0; ix < cols - 1; ix++)
                {
                    int a = r0 + ix;
                    int b = r0 + ix + 1;
                    int c = r1 + ix;
                    int d = r1 + ix + 1;
                    tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                    tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
                }
            }

            Mesh m = new Mesh();
            m.name = "IR_EvaFeatheredVertHaloMesh";
            m.vertices = verts;
            m.uv = uvs;
            m.colors = colors;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// 面向摄像机的横向十字双翼羽化透過光带（交点饱满膨胀，双翼末端与上下边缘均平滑羽化至 Alpha = 0）。
        /// </summary>
        private static Mesh BuildFeatheredArmHaloMesh(int spanSegs)
        {
            float[] profY = { -1.00f, -0.62f, -0.28f, 0.00f, 0.28f, 0.62f, 1.00f };
            float[] profA = {  0.00f,  0.18f,  0.64f, 1.00f, 0.64f, 0.18f, 0.00f };
            Color[] profC =
            {
                new Color(0.75f, 0.05f, 0.16f, 0.00f),
                new Color(0.92f, 0.14f, 0.20f, 0.18f),
                new Color(1.00f, 0.42f, 0.34f, 0.64f),
                new Color(1.00f, 0.78f, 0.68f, 1.00f),
                new Color(1.00f, 0.42f, 0.34f, 0.64f),
                new Color(0.92f, 0.14f, 0.20f, 0.18f),
                new Color(0.75f, 0.05f, 0.16f, 0.00f)
            };

            int rows = profY.Length;
            Vector3[] verts = new Vector3[rows * (spanSegs + 1)];
            Vector2[] uvs = new Vector2[rows * (spanSegs + 1)];
            Color[] colors = new Color[rows * (spanSegs + 1)];
            int[] tris = new int[(rows - 1) * spanSegs * 6];

            int vi = 0;
            for (int ix = 0; ix <= spanSegs; ix++)
            {
                float frac = (float)ix / spanSegs;
                float xPos = frac - 0.5f;
                float s = Mathf.Abs(xPos) * 2.0f;

                float centerFillet = 0.55f * Mathf.Exp(-s * s * 12.0f);
                float hProfile = Mathf.Lerp(1.02f, 0.62f, s) + centerFillet;
                float tipAlpha = 1.0f;
                if (s > 0.72f)
                {
                    float ut = (s - 0.72f) / 0.28f;
                    tipAlpha = (1.0f - ut) * (1.0f - ut);
                    hProfile *= Mathf.Lerp(1.0f, 0.35f, ut);
                }

                for (int iy = 0; iy < rows; iy++)
                {
                    verts[vi] = new Vector3(xPos, profY[iy] * hProfile, 0f);
                    uvs[vi] = new Vector2(frac, (float)iy / (rows - 1));
                    Color c = profC[iy];
                    c.a = profA[iy] * tipAlpha;
                    colors[vi] = c;
                    vi++;
                }
            }

            int ti = 0;
            for (int ix = 0; ix < spanSegs; ix++)
            {
                int r0 = ix * rows;
                int r1 = (ix + 1) * rows;
                for (int iy = 0; iy < rows - 1; iy++)
                {
                    int a = r0 + iy;
                    int b = r0 + iy + 1;
                    int c = r1 + iy;
                    int d = r1 + iy + 1;
                    tris[ti++] = a; tris[ti++] = b; tris[ti++] = c;
                    tris[ti++] = b; tris[ti++] = d; tris[ti++] = c;
                }
            }

            Mesh m = new Mesh();
            m.name = "IR_EvaFeatheredArmHaloMesh";
            m.vertices = verts;
            m.uv = uvs;
            m.colors = colors;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// 交点纯 Additive 矢量光学星芒网格（4 道 45° 尖锐斜射星芒 + 2 道变形镜头横向拉丝射线，尖端平滑归零）。
        /// </summary>
        private static Mesh BuildJunctionStarburstMesh()
        {
            List<Vector3> verts = new List<Vector3>();
            List<Color> colors = new List<Color>();
            List<int> tris = new List<int>();

            // 主横向变形镜头拉丝光束
            AppendDiamondSpike(verts, colors, tris, 0f, 1.35f, 0.055f, new Color(1.0f, 0.88f, 0.80f, 0.92f));
            // 4 道经典 EVA 45° 斜向星芒
            AppendDiamondSpike(verts, colors, tris, 45f * Mathf.Deg2Rad, 0.95f, 0.062f, new Color(1.0f, 0.96f, 0.92f, 0.95f));
            AppendDiamondSpike(verts, colors, tris, -45f * Mathf.Deg2Rad, 0.95f, 0.062f, new Color(1.0f, 0.96f, 0.92f, 0.95f));
            // 外围柔和猩红辅助斜射芒
            AppendDiamondSpike(verts, colors, tris, 45f * Mathf.Deg2Rad, 1.12f, 0.13f, new Color(1.0f, 0.28f, 0.26f, 0.45f));
            AppendDiamondSpike(verts, colors, tris, -45f * Mathf.Deg2Rad, 1.12f, 0.13f, new Color(1.0f, 0.28f, 0.26f, 0.45f));

            Mesh m = new Mesh();
            m.name = "IR_EvaJunctionStarburstMesh";
            m.vertices = verts.ToArray();
            m.colors = colors.ToArray();
            m.triangles = tris.ToArray();
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static void AppendDiamondSpike(List<Vector3> verts, List<Color> colors, List<int> tris, float angleRad, float halfLen, float halfWidth, Color centerColor)
        {
            int b = verts.Count;
            float cos = Mathf.Cos(angleRad);
            float sin = Mathf.Sin(angleRad);
            Vector3 dir = new Vector3(cos * halfLen, sin * halfLen, 0f);
            Vector3 perp = new Vector3(-sin * halfWidth, cos * halfWidth, 0f);
            Color tipZero = new Color(centerColor.r, centerColor.g, centerColor.b, 0f);

            verts.Add(Vector3.zero); // b+0 中心
            verts.Add(dir);          // b+1 正端尖
            verts.Add(-dir);         // b+2 负端尖
            verts.Add(perp);         // b+3 侧缘 A
            verts.Add(-perp);        // b+4 侧缘 B

            colors.Add(centerColor);
            colors.Add(tipZero);
            colors.Add(tipZero);
            colors.Add(tipZero);
            colors.Add(tipZero);

            tris.Add(b + 0); tris.Add(b + 1); tris.Add(b + 3);
            tris.Add(b + 0); tris.Add(b + 4); tris.Add(b + 1);
            tris.Add(b + 0); tris.Add(b + 3); tris.Add(b + 2);
            tris.Add(b + 0); tris.Add(b + 2); tris.Add(b + 4);
        }

        /// <summary>
        /// 带轻微十字星角膨出的 3D 炽热能量球网格（用于交点核心与起爆奇点闪光）。
        /// </summary>
        private static Mesh BuildStarSphereMesh(int lonSegs, int latSegs)
        {
            int ringVerts = lonSegs + 1;
            int vertCount = ringVerts * (latSegs + 1);
            Vector3[] verts = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            Color[] colors = new Color[vertCount];
            int[] tris = new int[lonSegs * latSegs * 6];

            int vi = 0;
            for (int iy = 0; iy <= latSegs; iy++)
            {
                float v = (float)iy / latSegs;
                float phi = (v - 0.5f) * Mathf.PI;
                float cosP = Mathf.Cos(phi);
                float sinP = Mathf.Sin(phi);

                for (int ix = 0; ix <= lonSegs; ix++)
                {
                    float u = (float)ix / lonSegs;
                    float theta = u * Mathf.PI * 2f;
                    float nx = cosP * Mathf.Cos(theta);
                    float ny = sinP;
                    float nz = cosP * Mathf.Sin(theta);

                    // 沿主轴轻微膨出，增强十字交点爆发张力
                    float axial = Mathf.Pow(Mathf.Abs(nx), 4f) + Mathf.Pow(Mathf.Abs(ny), 4f) + Mathf.Pow(Mathf.Abs(nz), 4f);
                    float r = 0.90f + 0.22f * axial;

                    verts[vi] = new Vector3(nx * r, ny * r, nz * r);
                    uvs[vi] = new Vector2(u, v);
                    colors[vi] = Color.white;
                    vi++;
                }
            }

            int ti = 0;
            for (int iy = 0; iy < latSegs; iy++)
            {
                int row0 = iy * ringVerts;
                int row1 = (iy + 1) * ringVerts;
                for (int ix = 0; ix < lonSegs; ix++)
                {
                    int a = row0 + ix;
                    int b = row0 + ix + 1;
                    int c = row1 + ix;
                    int d = row1 + ix + 1;

                    tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                    tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
                }
            }

            Mesh m = new Mesh();
            m.name = "IR_EvaJunctionCoreMesh";
            m.vertices = verts;
            m.uv = uvs;
            m.colors = colors;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// 超音速马赫冷凝冲击穹顶半球（边缘赤道锋利亮白，顶部半透渐变，模拟威尔逊云/冲击波穹顶）。
        /// </summary>
        private static Mesh BuildMachDomeMesh(int lonSegs, int latSegs)
        {
            int ringVerts = lonSegs + 1;
            int vertCount = ringVerts * (latSegs + 1);
            Vector3[] verts = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            Color[] colors = new Color[vertCount];
            int[] tris = new int[lonSegs * latSegs * 6];

            int vi = 0;
            for (int iy = 0; iy <= latSegs; iy++)
            {
                float v = (float)iy / latSegs; // 0 = 赤道地面, 1 = 穹顶顶点
                float elev = v * (Mathf.PI * 0.5f);
                float cosE = Mathf.Cos(elev);
                float sinE = Mathf.Sin(elev);

                // 赤道贴海面处高饱和亮环，向上平滑过渡为半透明球壳
                float baseRim = Mathf.Exp(-v * 4.2f);
                float alpha = Mathf.Clamp01(0.18f + 0.82f * baseRim);
                if (v < 0.04f)
                {
                    alpha *= Mathf.Lerp(0.35f, 1.0f, v / 0.04f);
                }

                for (int ix = 0; ix <= lonSegs; ix++)
                {
                    float u = (float)ix / lonSegs;
                    float ang = u * Mathf.PI * 2f;
                    verts[vi] = new Vector3(cosE * Mathf.Cos(ang), sinE, cosE * Mathf.Sin(ang));
                    uvs[vi] = new Vector2(u * 2f, v);
                    colors[vi] = new Color(1f, 1f, 1f, alpha);
                    vi++;
                }
            }

            int ti = 0;
            for (int iy = 0; iy < latSegs; iy++)
            {
                int row0 = iy * ringVerts;
                int row1 = (iy + 1) * ringVerts;
                for (int ix = 0; ix < lonSegs; ix++)
                {
                    int a = row0 + ix;
                    int b = row0 + ix + 1;
                    int c = row1 + ix;
                    int d = row1 + ix + 1;

                    tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                    tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
                }
            }

            Mesh m = new Mesh();
            m.name = "IR_EvaMachDomeMesh";
            m.vertices = verts;
            m.uv = uvs;
            m.colors = colors;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// 环绕十字光柱的 3D 大气压力光环（外缘锐利高亮、向内拖尾羽化，微拱起呈现立体厚度）。
        /// </summary>
        private static Mesh BuildHaloRingMesh(int segs)
        {
            float[] profR = { 0.56f, 0.72f, 0.86f, 0.93f, 1.00f };
            float[] profY = { -0.18f, 0.10f, 0.42f, 0.22f, -0.05f };
            float[] profA = { 0.00f, 0.34f, 1.00f, 0.72f, 0.00f };

            int rings = profR.Length;
            int ringVerts = segs + 1;
            Vector3[] verts = new Vector3[rings * ringVerts];
            Vector2[] uvs = new Vector2[rings * ringVerts];
            Color[] colors = new Color[rings * ringVerts];
            int[] tris = new int[(rings - 1) * segs * 6];

            int vi = 0;
            for (int ir = 0; ir < rings; ir++)
            {
                float r = profR[ir];
                float y = profY[ir];
                float a = profA[ir];
                float v = (float)ir / (rings - 1);

                for (int iseg = 0; iseg <= segs; iseg++)
                {
                    float u = (float)iseg / segs;
                    float ang = u * Mathf.PI * 2f;
                    verts[vi] = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
                    uvs[vi] = new Vector2(u * 4f, v);
                    colors[vi] = new Color(1f, 1f, 1f, a);
                    vi++;
                }
            }

            int ti = 0;
            for (int ir = 0; ir < rings - 1; ir++)
            {
                int row0 = ir * ringVerts;
                int row1 = (ir + 1) * ringVerts;
                for (int iseg = 0; iseg < segs; iseg++)
                {
                    int a = row0 + iseg;
                    int b = row0 + iseg + 1;
                    int c = row1 + iseg;
                    int d = row1 + iseg + 1;

                    tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                    tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
                }
            }

            Mesh m = new Mesh();
            m.name = "IR_EvaHaloRingMesh";
            m.vertices = verts;
            m.uv = uvs;
            m.colors = colors;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// 环绕主柱螺旋升腾的 3D 能量丝带网格（两端自然收细羽化）。
        /// </summary>
        private static Mesh BuildHelixRibbonMesh(int steps, float turns)
        {
            int vertCount = (steps + 1) * 3; // 下缘 / 亮脊 / 上缘
            Vector3[] verts = new Vector3[vertCount];
            Vector2[] uvs = new Vector2[vertCount];
            Color[] colors = new Color[vertCount];
            int[] tris = new int[steps * 12];

            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                float ang = t * turns * Mathf.PI * 2f;
                float y = Mathf.Lerp(0.03f, 0.94f, t);
                float r = Mathf.Lerp(1.25f, 0.85f, t);
                float env = Mathf.Sin(t * Mathf.PI);
                float halfH = 0.048f * env;

                Vector3 center = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
                Vector3 up = new Vector3(0f, halfH, 0f);
                Vector3 outN = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * (0.08f * env);

                int idx = i * 3;
                verts[idx + 0] = center - up;
                verts[idx + 1] = center + outN;
                verts[idx + 2] = center + up;

                uvs[idx + 0] = new Vector2(t * 3f, 0f);
                uvs[idx + 1] = new Vector2(t * 3f, 0.5f);
                uvs[idx + 2] = new Vector2(t * 3f, 1f);

                colors[idx + 0] = new Color(1f, 1f, 1f, 0f);
                colors[idx + 1] = new Color(1f, 1f, 1f, env);
                colors[idx + 2] = new Color(1f, 1f, 1f, 0f);
            }

            int ti = 0;
            for (int i = 0; i < steps; i++)
            {
                int r0 = i * 3;
                int r1 = (i + 1) * 3;
                // 下半带
                tris[ti++] = r0 + 0; tris[ti++] = r1 + 0; tris[ti++] = r0 + 1;
                tris[ti++] = r0 + 1; tris[ti++] = r1 + 0; tris[ti++] = r1 + 1;
                // 上半带
                tris[ti++] = r0 + 1; tris[ti++] = r1 + 1; tris[ti++] = r0 + 2;
                tris[ti++] = r0 + 2; tris[ti++] = r1 + 1; tris[ti++] = r1 + 2;
            }

            Mesh m = new Mesh();
            m.name = "IR_EvaHelixRibbonMesh";
            m.vertices = verts;
            m.uv = uvs;
            m.colors = colors;
            m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private static Mesh BuildUnitQuadMesh()
        {
            Mesh m = new Mesh();
            m.name = "IR_EvaUnitQuadMesh";
            m.vertices = new Vector3[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f)
            };
            m.uv = new Vector2[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f)
            };
            m.colors = new Color[] { Color.white, Color.white, Color.white, Color.white };
            m.triangles = new int[] { 0, 2, 1, 1, 2, 3 };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        // =========================================================================
        // 程序化高精无缝贴图生成（零方片硬边，纯光学质感）
        // =========================================================================

        /// <summary>
        /// 生成四方连续（U/V 均严格无缝）的奔涌等离子能量纹理：
        /// 纵向拉长的炽热脉络 + 脊状湍流丝带，UV 滚动时呈现剧烈喷涌的 EVA 能量柱内部纹理。
        /// </summary>
        private static Texture2D GeneratePlasmaStreamTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            Color32[] pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                float av = v * Mathf.PI * 2f;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float au = u * Mathf.PI * 2f;

                    // 多频周期谐波叠加，确保 U/V 边缘 100% 无缝衔接
                    float warp = 0.35f * Mathf.Sin(au * 2f + av * 1f + 0.7f)
                               + 0.22f * Mathf.Cos(au * 3f - av * 2f + 1.9f);

                    // 纵向拉长的剧烈喷流条纹（高 U 频 + 低 V 频）
                    float s1 = Mathf.Sin(au * 5f + warp * 2.4f + Mathf.Sin(av * 2f) * 0.9f);
                    float s2 = Mathf.Sin(au * 9f - av * 2f + warp * 3.1f + 1.1f);
                    float s3 = Mathf.Cos(au * 14f + av * 3f - warp * 2.0f + 2.4f);

                    // 脊状亮脉（1 - |sin|）形成耀眼等离子丝束
                    float ridge1 = 1.0f - Mathf.Abs(s1);
                    float ridge2 = 1.0f - Mathf.Abs(s2);
                    float ridge3 = 1.0f - Mathf.Abs(s3);

                    float streak = ridge1 * ridge1 * 0.52f + ridge2 * ridge2 * 0.32f + ridge3 * 0.16f;
                    // 团块状翻滚高亮节点
                    float billow = 0.5f + 0.5f * Mathf.Sin(au * 4f + av * 4f + warp * 3.0f) * Mathf.Cos(au * 3f - av * 3f);

                    float lum = Mathf.Clamp01(0.24f + streak * 0.68f + billow * 0.26f);
                    float hot = Mathf.Clamp01((lum - 0.58f) / 0.42f);

                    // 高亮能量脉偏炽白，暗部保持高饱和能量红基底
                    byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(255f * Mathf.Clamp01(0.65f + lum * 0.35f)), 0, 255);
                    byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(255f * Mathf.Clamp01(0.35f + lum * 0.45f + hot * 0.35f)), 0, 255);
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(255f * Mathf.Clamp01(0.28f + hot * 0.72f)), 0, 255);
                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(255f * Mathf.Clamp01(0.22f + lum * 0.78f)), 0, 255);

                    pixels[row + x] = new Color32(r, g, b, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false);
            return tex;
        }

        /// <summary>
        /// 剧院版光学散射软光晕贴图（高斯核心 + 宽广柔和大气散射拖尾，外缘 r >= 0.98 严格归零）。
        /// </summary>
        private static Texture2D GenerateSoftOpticalGlowTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color32[] pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    if (r >= 0.98f)
                    {
                        pixels[row + x] = new Color32(255, 255, 255, 0);
                        continue;
                    }

                    float edgeFade = Mathf.Clamp01((0.98f - r) / 0.28f);
                    edgeFade = edgeFade * edgeFade * (3f - 2f * edgeFade);

                    float tightCore = Mathf.Exp(-r * r * 12.5f);
                    float midHalo = Mathf.Pow(1.0f - r, 2.35f) * 0.75f;
                    float val = Mathf.Clamp01((tightCore * 0.85f + midHalo) * edgeFade);

                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(val * 255f), 0, 255);
                    pixels[row + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false);
            return tex;
        }

        /// <summary>
        /// 锐利变形镜头拉丝光晕 / 十字星芒射线贴图（横向细长尖刺，边缘零截断）。
        /// </summary>
        private static Texture2D GenerateFlareRayTexture(int width, int height)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color32[] pixels = new Color32[width * height];
            float hx = (width - 1) * 0.5f;
            float hy = (height - 1) * 0.5f;

            for (int y = 0; y < height; y++)
            {
                float ny = Mathf.Abs((y - hy) / hy);
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    float nx = Mathf.Abs((x - hx) / hx);
                    if (nx >= 0.98f || ny >= 0.98f)
                    {
                        pixels[row + x] = new Color32(255, 255, 255, 0);
                        continue;
                    }

                    float lenFall = Mathf.Pow(1.0f - nx, 1.85f);
                    // 越靠近射线两端越纤细锐利
                    float widthTight = Mathf.Lerp(14.0f, 34.0f, nx);
                    float yFall = Mathf.Exp(-ny * ny * widthTight) * Mathf.Clamp01((0.98f - ny) / 0.18f);
                    float val = Mathf.Clamp01(lenFall * yFall);

                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(val * 255f), 0, 255);
                    pixels[row + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false);
            return tex;
        }

        /// <summary>
        /// 海面/地表超音速冲击波环贴图（锐利外前沿 + 放射状激波细纹 + 柔和向内拖尾）。
        /// </summary>
        private static Texture2D GenerateShockwaveRingTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color32[] pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    if (r >= 0.98f || r < 0.24f)
                    {
                        pixels[row + x] = new Color32(255, 255, 255, 0);
                        continue;
                    }

                    float ang = Mathf.Atan2(ny, nx);
                    float radialStreak = 0.80f
                        + 0.12f * Mathf.Sin(ang * 18f + r * 9f)
                        + 0.08f * Mathf.Cos(ang * 31f - r * 14f);

                    // 锐利主波峰位于 r = 0.86，向内拖尾至 0.30
                    float frontPeak = Mathf.Exp(-Mathf.Pow((r - 0.86f) / 0.055f, 2f));
                    float wake = r < 0.86f
                        ? Mathf.Pow(Mathf.Clamp01((r - 0.28f) / 0.58f), 2.4f) * 0.58f * radialStreak
                        : 0f;
                    float outerCut = Mathf.Clamp01((0.98f - r) / 0.07f);
                    float val = Mathf.Clamp01((frontPeak + wake) * outerCut);

                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(val * 255f), 0, 255);
                    pixels[row + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false);
            return tex;
        }

        /// <summary>
        /// 多叶翻涌爆炸云团贴图（供火山热云、逆光暗红基浪烟幕、海水喷雾共用）。
        /// </summary>
        private static Texture2D GenerateCloudPuffTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color32[] pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;

            float[] cx = { 0.00f,  0.24f, -0.25f,  0.16f, -0.18f,  0.03f, -0.05f };
            float[] cy = { 0.00f,  0.15f,  0.12f, -0.22f, -0.18f,  0.27f, -0.26f };
            float[] cr = { 0.60f,  0.42f,  0.43f,  0.39f,  0.38f,  0.35f,  0.34f };
            float[] cw = { 0.88f,  0.54f,  0.52f,  0.48f,  0.46f,  0.42f,  0.40f };

            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float rOut = Mathf.Sqrt(nx * nx + ny * ny);
                    if (rOut >= 0.94f)
                    {
                        pixels[row + x] = new Color32(255, 255, 255, 0);
                        continue;
                    }

                    float puff = 0f;
                    for (int k = 0; k < cx.Length; k++)
                    {
                        float dx = nx - cx[k];
                        float dy = ny - cy[k];
                        float d = Mathf.Sqrt(dx * dx + dy * dy) / cr[k];
                        if (d < 1.0f)
                        {
                            float s = 1.0f - d;
                            puff += cw[k] * (s * s * (3f - 2f * s));
                        }
                    }

                    float edgeFade = Mathf.Clamp01((0.94f - rOut) / 0.24f);
                    edgeFade = edgeFade * edgeFade * (3f - 2f * edgeFade);
                    float a = Mathf.Clamp01(puff * 0.78f) * edgeFade;

                    // 轻微内部亮暗层次，让云团更具立体翻滚感
                    float shade = Mathf.Clamp01(0.76f + 0.24f * (1.0f - rOut) + 0.10f * ny);
                    byte c = (byte)Mathf.Clamp(Mathf.RoundToInt(shade * 255f), 0, 255);
                    byte ab = (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255f), 0, 255);
                    pixels[row + x] = new Color32(c, c, c, ab);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false);
            return tex;
        }

        /// <summary>
        /// 升腾炽热余烬/火星贴图。
        /// </summary>
        private static Texture2D GenerateEmberTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color32[] pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    if (r >= 0.95f)
                    {
                        pixels[row + x] = new Color32(255, 255, 255, 0);
                        continue;
                    }
                    float v = Mathf.Exp(-r * r * 9.0f) * Mathf.Clamp01((0.95f - r) / 0.25f);
                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
                    pixels[row + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false);
            return tex;
        }
    }
}
