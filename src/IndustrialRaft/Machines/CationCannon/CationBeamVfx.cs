using System;
using System.Collections.Generic;
using System.Globalization;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 阳离子炮发射光束 + 视线无遮挡 2D 赛璐璐红黑白二值化反色冲击帧 + 2D 硬边缘 EVA 十字光柱爆炸。
    /// </summary>
    internal class CationBeamVfx : MonoBehaviour
    {
        private const float BeamTravelDuration = 0.14f;
        private const float BeamHitDelay = 0.50f;
        private const float PostExplosionBeamFade = 0.64f;

        private float _age;
        private float _impactDuration = 0.44f;
        private Vector3 _startPos;
        private Vector3 _endPos;
        private bool _impactChecked;
        private bool _explosionSpawned;

        private LineRenderer _coreBeam;
        private LineRenderer _midBeam;
        private LineRenderer _outerBeam;
        private Transform _muzzleSphere;
        private Transform _impactChargeSphere;
        private Material _coreMat;
        private Material _midMat;
        private Material _outerMat;
        private Material _muzzleMat;
        private Material _chargeOutlineMat;
        private Transform _impactChargeOutline;

        private static Material CreateFlatUnlitMat(string name, Color color)
        {
            Shader sh = Shader.Find("Unlit/Color");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            Material m = new Material(sh);
            m.name = name;
            m.color = color;
            return m;
        }

        public void Initialize(Vector3 startPos, Vector3 endPos)
        {
            _startPos = startPos;
            _endPos = endPos;
            _impactDuration = CationImpactFrameOverlay.ConfiguredDuration;
            CationImpactFrameOverlay.PlayFireSfx();

            // 严格压缩色彩空间：纯白核心 + 猩红中层 + 深黑墨线外轮廓（2D 硬边缘无渐变）
            _coreMat = CreateFlatUnlitMat("IR_CationBeam_WhiteCore", Color.white);
            _midMat = CreateFlatUnlitMat("IR_CationBeam_CrimsonMid", new Color(0.90f, 0.07f, 0.11f, 1f));
            _outerMat = CreateFlatUnlitMat("IR_CationBeam_InkOutline", new Color(0.03f, 0.02f, 0.03f, 1f));

            _coreBeam = gameObject.AddComponent<LineRenderer>();
            _coreBeam.positionCount = 2;
            _coreBeam.SetPosition(0, startPos);
            _coreBeam.SetPosition(1, startPos);
            _coreBeam.startWidth = 0.48f;
            _coreBeam.endWidth = 0.36f;
            _coreBeam.material = _coreMat;
            _coreBeam.startColor = Color.white;
            _coreBeam.endColor = Color.white;

            GameObject midObj = new GameObject("MidBeam");
            midObj.transform.SetParent(transform, false);
            _midBeam = midObj.AddComponent<LineRenderer>();
            _midBeam.positionCount = 2;
            _midBeam.SetPosition(0, startPos);
            _midBeam.SetPosition(1, startPos);
            _midBeam.startWidth = 1.28f;
            _midBeam.endWidth = 1.02f;
            _midBeam.material = _midMat;
            _midBeam.startColor = new Color(0.90f, 0.07f, 0.11f, 1f);
            _midBeam.endColor = new Color(0.90f, 0.07f, 0.11f, 1f);

            GameObject outerObj = new GameObject("OuterBeam");
            outerObj.transform.SetParent(transform, false);
            _outerBeam = outerObj.AddComponent<LineRenderer>();
            _outerBeam.positionCount = 2;
            _outerBeam.SetPosition(0, startPos);
            _outerBeam.SetPosition(1, startPos);
            _outerBeam.startWidth = 1.68f;
            _outerBeam.endWidth = 1.38f;
            _outerBeam.material = _outerMat;
            _outerBeam.startColor = new Color(0.03f, 0.02f, 0.03f, 1f);
            _outerBeam.endColor = new Color(0.03f, 0.02f, 0.03f, 1f);

            _muzzleMat = CreateFlatUnlitMat("IR_CationMuzzleFlash", Color.white);
            _chargeOutlineMat = CreateFlatUnlitMat("IR_CationChargeCrimson", new Color(0.90f, 0.07f, 0.11f, 1f));

            GameObject muzzleObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(muzzleObj.GetComponent<Collider>());
            muzzleObj.transform.SetParent(transform, false);
            muzzleObj.transform.position = startPos;
            muzzleObj.transform.localScale = Vector3.one * 2.1f;
            muzzleObj.GetComponent<Renderer>().sharedMaterial = _muzzleMat;
            _muzzleSphere = muzzleObj.transform;

            GameObject chargeObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(chargeObj.GetComponent<Collider>());
            chargeObj.transform.SetParent(transform, false);
            chargeObj.transform.position = endPos;
            chargeObj.transform.localScale = Vector3.zero;
            chargeObj.GetComponent<Renderer>().sharedMaterial = _muzzleMat;
            _impactChargeSphere = chargeObj.transform;

            GameObject chargeOutObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(chargeOutObj.GetComponent<Collider>());
            chargeOutObj.transform.SetParent(transform, false);
            chargeOutObj.transform.position = endPos;
            chargeOutObj.transform.localScale = Vector3.zero;
            chargeOutObj.GetComponent<Renderer>().sharedMaterial = _chargeOutlineMat;
            _impactChargeOutline = chargeOutObj.transform;
        }

        private void Update()
        {
            _age += Time.deltaTime;

            // 0.00s -> 0.14s: 光束自炮口高速贯射至落点；0.14s -> 0.50s: 持续轰击并压缩聚能
            float travelT = Mathf.Clamp01(_age / BeamTravelDuration);
            Vector3 tipPos = Vector3.Lerp(_startPos, _endPos, travelT);
            if (_coreBeam != null) _coreBeam.SetPosition(1, tipPos);
            if (_midBeam != null) _midBeam.SetPosition(1, tipPos);
            if (_outerBeam != null) _outerBeam.SetPosition(1, tipPos);

            // 1. 0.50s 光束命中引爆瞬间：检测本地玩家是否视野内且无遮挡直视命中点
            if (!_impactChecked && _age >= BeamHitDelay)
            {
                _impactChecked = true;
                Vector2 impactUv;
                if (CanLocalPlayerSeeImpactPoint(_endPos, out impactUv))
                {
                    CationImpactFrameOverlay.Trigger(impactUv, _impactDuration, _endPos);
                }
            }

            // 2. 冲击帧结束瞬间（BeamHitDelay + _impactDuration）：切回彩色并升起巨大的 EVA 十字光柱爆炸
            float explosionTime = BeamHitDelay + _impactDuration;
            float beamLifetime = explosionTime + PostExplosionBeamFade;
            if (!_explosionSpawned && _age >= explosionTime)
            {
                _explosionSpawned = true;
                GameObject crossObj = new GameObject("IR_CationEvaCrossExplosion");
                CationEvaCrossExplosion cross = crossObj.AddComponent<CationEvaCrossExplosion>();
                cross.Initialize(_endPos);
            }

            // 硬朗干脆的宽度收缩曲线（冲击帧期间保持极强张力，爆发后锐利收窄）
            float widthMul;
            if (_age < explosionTime)
            {
                widthMul = 1.0f + 0.10f * Mathf.Sign(Mathf.Sin(_age * 46f));
            }
            else
            {
                float fadeT = Mathf.Clamp01((_age - explosionTime) / Mathf.Max(0.05f, beamLifetime - explosionTime));
                widthMul = Mathf.Pow(1f - fadeT, 1.8f);
            }

            if (_coreBeam != null)
            {
                _coreBeam.startWidth = 0.48f * widthMul;
                _coreBeam.endWidth = 0.36f * widthMul;
            }
            if (_midBeam != null)
            {
                _midBeam.startWidth = 1.28f * widthMul;
                _midBeam.endWidth = 1.02f * widthMul;
            }
            if (_outerBeam != null)
            {
                _outerBeam.startWidth = 1.68f * widthMul;
                _outerBeam.endWidth = 1.38f * widthMul;
            }
            if (_muzzleSphere != null)
            {
                _muzzleSphere.localScale = Vector3.one * Mathf.Max(0.01f, 2.2f * widthMul);
            }
            if (_impactChargeSphere != null && _impactChargeOutline != null)
            {
                if (_age < BeamTravelDuration || _age >= explosionTime)
                {
                    _impactChargeSphere.localScale = Vector3.zero;
                    _impactChargeOutline.localScale = Vector3.zero;
                }
                else
                {
                    float buildT = Mathf.Clamp01((_age - BeamTravelDuration) / (BeamHitDelay - BeamTravelDuration));
                    float s = Mathf.Lerp(1.4f, 5.4f, buildT);
                    _impactChargeSphere.localScale = Vector3.one * s;
                    _impactChargeOutline.localScale = Vector3.one * (s * 1.28f);
                }
            }

            if (_age >= beamLifetime && _explosionSpawned)
            {
                Destroy(gameObject);
            }
        }

        private static bool CanLocalPlayerSeeImpactPoint(Vector3 worldPos, out Vector2 impactUv)
        {
            impactUv = new Vector2(0.5f, 0.5f);
            Camera cam = Camera.main;
            if (cam == null)
            {
                return false;
            }

            Vector3 vp = cam.WorldToViewportPoint(worldPos);
            if (vp.z <= 0.5f || vp.x < -0.05f || vp.x > 1.05f || vp.y < -0.05f || vp.y > 1.05f)
            {
                return false;
            }

            impactUv = new Vector2(Mathf.Clamp01(vp.x), Mathf.Clamp01(vp.y));

            // 忽略 Trigger、水体、射线交互层与玩家自身碰撞体，检查是否被实体地形/建筑遮挡
            int ignoreMask = (1 << 2) | (1 << 4); // Ignore Raycast & Water
            int rayLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (rayLayer >= 0) ignoreMask |= (1 << rayLayer);
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) ignoreMask |= (1 << playerLayer);
            int mask = ~ignoreMask;

            Vector3 camPos = cam.transform.position;
            RaycastHit hit;
            if (Physics.Linecast(camPos, worldPos, out hit, mask, QueryTriggerInteraction.Ignore))
            {
                float distToImpact = Vector3.Distance(hit.point, worldPos);
                if (distToImpact > 3.2f)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
