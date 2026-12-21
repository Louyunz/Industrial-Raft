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
        private const float LateImpactGraceWindow = 0.90f;
        private const float ImpactShakeRadiusMeters = 85f;
        private const float MuzzleShakeRadiusMeters = 26f;

        private static readonly float[] VisibilitySampleHeights = { 1.5f, 16f, 44f, 76f };

        private float _age;
        private float _impactDuration = 0.44f;
        private Vector3 _startPos;
        private Vector3 _endPos;
        private bool _impactTriggered;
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
            CationImpactFrameOverlay.PlayFireSfxAtWorldPos(startPos);

            // 发射瞬间：处于木筏上或炮口附近的玩家触发舰炮后坐力视角摇晃
            float recoilShake = EvaluateFireRecoilShakeIntensity(startPos);
            if (recoilShake > 0.01f)
            {
                CationImpactFrameOverlay.TriggerCameraShake(0.55f, recoilShake, 19f);
            }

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

            float explosionTime = BeamHitDelay + _impactDuration;
            float beamLifetime = explosionTime + PostExplosionBeamFade;
            float totalLifetime = Mathf.Max(beamLifetime, explosionTime + LateImpactGraceWindow);

            // 1. 冲击帧持续窗口判定（从 0.50s 命中起，持续至十字架爆炸云腾空后的宽限窗口）：
            //    只要玩家在窗口内看向落点或正在升起的十字光柱且无遮挡，即可触发冲击帧（避免发炮后转头慢半拍漏掉冲击帧）
            if (!_impactTriggered && _age >= BeamHitDelay && _age <= explosionTime + LateImpactGraceWindow)
            {
                Vector2 impactUv;
                Vector3 anchorWorldPos;
                if (CanLocalPlayerSeeExplosionZone(_endPos, out impactUv, out anchorWorldPos))
                {
                    _impactTriggered = true;
                    CationImpactFrameOverlay.Trigger(impactUv, _impactDuration, anchorWorldPos, false);
                }
            }

            // 2. 爆炸起爆瞬间（BeamHitDelay + _impactDuration）：升起巨大的 EVA 十字光柱爆炸
            //    所有玩家均可听到主爆炸重低音；处于木筏上或落点附近的玩家同步触发重型视角摇晃
            if (!_explosionSpawned && _age >= explosionTime)
            {
                _explosionSpawned = true;
                GameObject crossObj = new GameObject("IR_CationEvaCrossExplosion");
                CationEvaCrossExplosion cross = crossObj.AddComponent<CationEvaCrossExplosion>();
                cross.Initialize(_endPos);

                CationImpactFrameOverlay.PlayExplosionSfx(1.0f);

                float blastShake = EvaluateExplosionShakeIntensity(_startPos, _endPos);
                if (blastShake > 0.01f)
                {
                    CationImpactFrameOverlay.TriggerCameraShake(0.88f, blastShake, 14f);
                }
            }

            // 硬朗干脆的宽度收缩曲线（冲击帧期间保持极强张力，爆发后锐利收窄）
            float widthMul;
            if (_age < explosionTime)
            {
                widthMul = 1.0f + 0.10f * Mathf.Sign(Mathf.Sin(_age * 46f));
            }
            else if (_age < beamLifetime)
            {
                float fadeT = Mathf.Clamp01((_age - explosionTime) / Mathf.Max(0.05f, beamLifetime - explosionTime));
                widthMul = Mathf.Pow(1f - fadeT, 1.8f);
            }
            else
            {
                widthMul = 0f;
            }

            if (_coreBeam != null)
            {
                _coreBeam.enabled = widthMul > 0.001f;
                _coreBeam.startWidth = 0.48f * widthMul;
                _coreBeam.endWidth = 0.36f * widthMul;
            }
            if (_midBeam != null)
            {
                _midBeam.enabled = widthMul > 0.001f;
                _midBeam.startWidth = 1.28f * widthMul;
                _midBeam.endWidth = 1.02f * widthMul;
            }
            if (_outerBeam != null)
            {
                _outerBeam.enabled = widthMul > 0.001f;
                _outerBeam.startWidth = 1.68f * widthMul;
                _outerBeam.endWidth = 1.38f * widthMul;
            }
            if (_muzzleSphere != null)
            {
                _muzzleSphere.localScale = widthMul > 0.001f
                    ? Vector3.one * Mathf.Max(0.01f, 2.2f * widthMul)
                    : Vector3.zero;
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

            if (_age >= totalLifetime && _explosionSpawned)
            {
                Destroy(gameObject);
            }
        }

        private static Vector3 GetLocalPlayerReferencePosition()
        {
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer != null)
            {
                return localPlayer.transform.position;
            }
            Camera cam = Camera.main;
            return cam != null ? cam.transform.position : Vector3.zero;
        }

        private static bool IsLocalPlayerOnRaft(Vector3 muzzlePos)
        {
            Network_Player localPlayer = RaftGameFacade.LocalPlayer;
            if (localPlayer != null)
            {
                if (localPlayer.PersonController != null && localPlayer.PersonController.HasRaftAsParent)
                {
                    return true;
                }

                Transform lockedPivot = RaftGameFacade.RaftLockedPivot;
                if (lockedPivot != null && localPlayer.transform.parent == lockedPivot)
                {
                    return true;
                }
            }

            Vector3 refPos = GetLocalPlayerReferencePosition();
            RaftBounds bounds = ComponentManager<RaftBounds>.Value;
            if (bounds != null)
            {
                Vector3 delta = refPos - bounds.Center;
                float projRight = Mathf.Abs(Vector3.Dot(delta, bounds.RightDir));
                float projFwd = Mathf.Abs(Vector3.Dot(delta, bounds.ForwardDir));
                float projUp = Vector3.Dot(delta, bounds.UpDir);
                if (projRight <= bounds.HalfWidth + 2.5f
                    && projFwd <= bounds.HalfLength + 2.5f
                    && projUp >= -2.5f && projUp <= 20f)
                {
                    return true;
                }
            }

            return Vector3.Distance(refPos, muzzlePos) <= MuzzleShakeRadiusMeters;
        }

        private static float EvaluateFireRecoilShakeIntensity(Vector3 muzzlePos)
        {
            if (!IsLocalPlayerOnRaft(muzzlePos))
            {
                return 0f;
            }
            float dist = Vector3.Distance(GetLocalPlayerReferencePosition(), muzzlePos);
            return Mathf.Lerp(0.80f, 0.48f, Mathf.InverseLerp(6f, 45f, dist));
        }

        private static float EvaluateExplosionShakeIntensity(Vector3 muzzlePos, Vector3 impactPos)
        {
            Vector3 refPos = GetLocalPlayerReferencePosition();
            float distToImpact = Vector3.Distance(refPos, impactPos);

            float impactWeight = 0f;
            if (distToImpact <= ImpactShakeRadiusMeters)
            {
                impactWeight = Mathf.Lerp(1.25f, 0.38f, Mathf.InverseLerp(22f, ImpactShakeRadiusMeters, distToImpact));
            }

            float raftWeight = 0f;
            if (IsLocalPlayerOnRaft(muzzlePos))
            {
                raftWeight = Mathf.Lerp(0.95f, 0.50f, Mathf.InverseLerp(30f, 320f, distToImpact));
            }

            return Mathf.Max(impactWeight, raftWeight);
        }

        private static bool CanLocalPlayerSeeExplosionZone(Vector3 impactWorldPos, out Vector2 impactUv, out Vector3 anchorWorldPos)
        {
            impactUv = new Vector2(0.5f, 0.5f);
            anchorWorldPos = impactWorldPos;
            Camera cam = Camera.main;
            if (cam == null)
            {
                return false;
            }

            // 忽略 Trigger、水体、射线交互层与玩家自身碰撞体，检查是否被实体地形/建筑遮挡
            int ignoreMask = (1 << 2) | (1 << 4); // Ignore Raycast & Water
            int rayLayer = LayerMask.NameToLayer("RaycastInteractable");
            if (rayLayer >= 0) ignoreMask |= (1 << rayLayer);
            int playerLayer = LayerMask.NameToLayer("Player");
            if (playerLayer >= 0) ignoreMask |= (1 << playerLayer);
            int localPlayerLayer = LayerMask.NameToLayer("LocalPlayer");
            if (localPlayerLayer >= 0) ignoreMask |= (1 << localPlayerLayer);
            int mask = ~ignoreMask;

            Vector3 camPos = cam.transform.position;

            // 沿落点及 112m 十字光柱纵向多点采样（1.5m 核心 / 16m 下柱 / 44m 十字交点 / 76m 上柱），
            // 只要玩家视野内无实体遮挡地看见任意一段爆炸柱即可触发冲击帧，避免被栏杆/浪峰/矮山脊误判遮挡
            for (int i = 0; i < VisibilitySampleHeights.Length; i++)
            {
                Vector3 samplePos = impactWorldPos + Vector3.up * VisibilitySampleHeights[i];
                Vector3 vp = cam.WorldToViewportPoint(samplePos);
                if (vp.z <= 0.5f || vp.x < -0.06f || vp.x > 1.06f || vp.y < -0.06f || vp.y > 1.06f)
                {
                    continue;
                }

                Vector3 toSample = samplePos - camPos;
                float dist = toSample.magnitude;
                Vector3 castStart = dist > 1.2f ? (camPos + toSample * (0.65f / dist)) : camPos;

                RaycastHit hit;
                if (Physics.Linecast(castStart, samplePos, out hit, mask, QueryTriggerInteraction.Ignore))
                {
                    float distToSample = Vector3.Distance(hit.point, samplePos);
                    if (distToSample > 3.5f)
                    {
                        continue;
                    }
                }

                impactUv = new Vector2(Mathf.Clamp01(vp.x), Mathf.Clamp01(vp.y));
                anchorWorldPos = samplePos;
                return true;
            }

            return false;
        }
    }
}
