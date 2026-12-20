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
    /// 2D 平面赛璐璐硬边缘 EVA 十字光柱爆炸（红、黑、白极致对比 + 局部明黄缝隙，无 3D 体积光软渐变）。
    /// </summary>
    internal class CationEvaCrossExplosion : MonoBehaviour
    {
        private const float Lifetime = 2.65f;
        private const float MaxPillarHeight = 112f;
        private const float MaxCrossArmSpan = 62f;
        private const float CrossArmHeightRatio = 0.42f;

        private float _age;
        private Vector3 _origin;

        private Transform _billboardPivot;
        private Transform _vertInk;
        private Transform _vertCrimson;
        private Transform _vertYellow;
        private Transform _vertWhite;
        private Transform _horizInk;
        private Transform _horizCrimson;
        private Transform _horizYellow;
        private Transform _horizWhite;
        private Transform _coreDiamondCrimson;
        private Transform _coreDiamondWhite;
        private Transform _slashA;
        private Transform _slashB;
        private Transform _ringInk;
        private Transform _ringCrimson;
        private Transform _ringWhite;

        private static Material CreateCelMat(string name, Color color)
        {
            Shader sh = Shader.Find("Unlit/Color");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            Material m = new Material(sh);
            m.name = name;
            m.color = color;
            return m;
        }

        private Transform MakeFlatQuad(string name, Transform parent, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
            return go.transform;
        }

        private Transform MakeFlatDisc(string name, Transform parent, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
            return go.transform;
        }

        public void Initialize(Vector3 origin)
        {
            _origin = origin;
            transform.position = origin;

            // 严格压缩 2D 赛璐璐色块：深邃纯黑 + 高饱和猩红 + 极简明黄边 + 刺目纯白核心
            Material matInk = CreateCelMat("IR_EvaCel_InkBlack", new Color(0.03f, 0.02f, 0.03f, 1f));
            Material matCrimson = CreateCelMat("IR_EvaCel_Crimson", new Color(0.90f, 0.07f, 0.11f, 1f));
            Material matYellow = CreateCelMat("IR_EvaCel_YellowAccent", new Color(1.00f, 0.88f, 0.14f, 1f));
            Material matWhite = CreateCelMat("IR_EvaCel_PureWhite", Color.white);

            // 2D 十字光柱整体围绕 Y 轴朝向摄像机，严格呈现 2D 平面动画硬边缘剪影
            GameObject bp = new GameObject("CelCrossBillboard");
            bp.transform.SetParent(transform, false);
            _billboardPivot = bp.transform;

            // 按深度 Z 叠放四层硬边缘平面色块（后 -> 前：黑墨轮廓 -> 猩红主体 -> 明黄细边 -> 纯白核心）
            _vertInk = MakeFlatQuad("VertInk", _billboardPivot, matInk);
            _horizInk = MakeFlatQuad("HorizInk", _billboardPivot, matInk);

            _vertCrimson = MakeFlatQuad("VertCrimson", _billboardPivot, matCrimson);
            _horizCrimson = MakeFlatQuad("HorizCrimson", _billboardPivot, matCrimson);

            _vertYellow = MakeFlatQuad("VertYellow", _billboardPivot, matYellow);
            _horizYellow = MakeFlatQuad("HorizYellow", _billboardPivot, matYellow);

            _vertWhite = MakeFlatQuad("VertWhite", _billboardPivot, matWhite);
            _horizWhite = MakeFlatQuad("HorizWhite", _billboardPivot, matWhite);

            // 交叉核心菱形爆闪（纯旋转 45° 的 2D 硬边缘菱形）
            _coreDiamondCrimson = MakeFlatQuad("CoreDiamondCrimson", _billboardPivot, matCrimson);
            _coreDiamondCrimson.localRotation = Quaternion.Euler(0f, 0f, 45f);
            _coreDiamondWhite = MakeFlatQuad("CoreDiamondWhite", _billboardPivot, matWhite);
            _coreDiamondWhite.localRotation = Quaternion.Euler(0f, 0f, 45f);

            // 两条简洁锋利的斜向撕裂能量斩线（表现空间撕裂张力，无碎小颗粒）
            _slashA = MakeFlatQuad("SlashA", _billboardPivot, matWhite);
            _slashA.localRotation = Quaternion.Euler(0f, 0f, 34f);
            _slashB = MakeFlatQuad("SlashB", _billboardPivot, matCrimson);
            _slashB.localRotation = Quaternion.Euler(0f, 0f, -34f);

            // 贴地/贴海面硬边缘赛璐璐冲击波圆盘（黑/红/白三层硬切）
            _ringInk = MakeFlatDisc("RingInk", transform, matInk);
            _ringCrimson = MakeFlatDisc("RingCrimson", transform, matCrimson);
            _ringWhite = MakeFlatDisc("RingWhite", transform, matWhite);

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

        private void ApplyFrame(float t)
        {
            if (_billboardPivot != null)
            {
                Camera cam = Camera.main;
                if (cam != null)
                {
                    Vector3 toCam = cam.transform.position - _origin;
                    toCam.y = 0f;
                    if (toCam.sqrMagnitude > 0.01f)
                    {
                        // Unity Quad 正面朝向 -Z，因此用 LookRotation(-toCam) 使平面正对摄像机
                        _billboardPivot.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up);
                    }
                }
            }

            // 极速冲天定格 -> 硬朗收窄切片消散（无柔和半透明体积光衰减）
            float riseT = Mathf.Clamp01(t / 0.09f);
            float easeRise = 1f - Mathf.Pow(1f - riseT, 3f);
            float shrinkT = t < 0.28f ? 1f : Mathf.Clamp01(1f - (t - 0.28f) / 0.72f);
            float wMul = Mathf.Pow(shrinkT, 1.35f) * (0.25f + 0.75f * easeRise);

            float pillarH = MaxPillarHeight * easeRise;
            float armY = pillarH * CrossArmHeightRatio;
            float span = MaxCrossArmSpan * easeRise;

            float vwInk = 15.8f * wMul;
            float vwCrim = 13.0f * wMul;
            float vwYel = 6.2f * wMul;
            float vwWht = 4.8f * wMul;

            float ahInk = 11.4f * wMul;
            float ahCrim = 9.0f * wMul;
            float ahYel = 4.4f * wMul;
            float ahWht = 3.2f * wMul;

            // Z 偏移确保 2D 层次绝对干净无 Z-fighting（面向摄像机时 -Z 更靠近镜头）
            if (_vertInk != null) { _vertInk.localPosition = new Vector3(0f, pillarH * 0.5f, 0.36f); _vertInk.localScale = new Vector3(vwInk, pillarH + 2.4f, 1f); }
            if (_horizInk != null) { _horizInk.localPosition = new Vector3(0f, armY, 0.34f); _horizInk.localScale = new Vector3(span + 3.2f, ahInk, 1f); }

            if (_vertCrimson != null) { _vertCrimson.localPosition = new Vector3(0f, pillarH * 0.5f, 0.24f); _vertCrimson.localScale = new Vector3(vwCrim, pillarH, 1f); }
            if (_horizCrimson != null) { _horizCrimson.localPosition = new Vector3(0f, armY, 0.22f); _horizCrimson.localScale = new Vector3(span, ahCrim, 1f); }

            if (_vertYellow != null) { _vertYellow.localPosition = new Vector3(0f, pillarH * 0.5f, 0.14f); _vertYellow.localScale = new Vector3(vwYel, pillarH * 0.96f, 1f); }
            if (_horizYellow != null) { _horizYellow.localPosition = new Vector3(0f, armY, 0.12f); _horizYellow.localScale = new Vector3(span * 0.94f, ahYel, 1f); }

            if (_vertWhite != null) { _vertWhite.localPosition = new Vector3(0f, pillarH * 0.5f, 0.04f); _vertWhite.localScale = new Vector3(vwWht, pillarH * 0.94f, 1f); }
            if (_horizWhite != null) { _horizWhite.localPosition = new Vector3(0f, armY, 0.02f); _horizWhite.localScale = new Vector3(span * 0.90f, ahWht, 1f); }

            float diamondSize = 22.0f * wMul;
            if (_coreDiamondCrimson != null) { _coreDiamondCrimson.localPosition = new Vector3(0f, armY, 0.18f); _coreDiamondCrimson.localScale = new Vector3(diamondSize * 1.32f, diamondSize * 1.32f, 1f); }
            if (_coreDiamondWhite != null) { _coreDiamondWhite.localPosition = new Vector3(0f, armY, -0.02f); _coreDiamondWhite.localScale = new Vector3(diamondSize * 0.78f, diamondSize * 0.78f, 1f); }

            float slashT = t < 0.45f ? (1f - t / 0.45f) : 0f;
            float slashLen = 48.0f * easeRise * slashT;
            float slashW = 2.6f * slashT;
            if (_slashA != null) { _slashA.localPosition = new Vector3(0f, armY, -0.04f); _slashA.localScale = new Vector3(slashLen, slashW, 1f); }
            if (_slashB != null) { _slashB.localPosition = new Vector3(0f, armY, 0.08f); _slashB.localScale = new Vector3(slashLen * 1.15f, slashW * 1.7f, 1f); }

            float ringT = t < 0.65f ? (t / 0.65f) : 1f;
            float ringRad = Mathf.Lerp(5.0f, 46.0f, Mathf.Pow(ringT, 0.52f)) * (t < 0.65f ? 1f : Mathf.Max(0f, 1f - (t - 0.65f) / 0.35f));
            if (_ringInk != null) { _ringInk.localPosition = new Vector3(0f, 0.20f, 0f); _ringInk.localScale = new Vector3(ringRad * 1.12f, 0.05f, ringRad * 1.12f); }
            if (_ringCrimson != null) { _ringCrimson.localPosition = new Vector3(0f, 0.30f, 0f); _ringCrimson.localScale = new Vector3(ringRad, 0.05f, ringRad); }
            if (_ringWhite != null) { _ringWhite.localPosition = new Vector3(0f, 0.40f, 0f); _ringWhite.localScale = new Vector3(ringRad * 0.52f, 0.05f, ringRad * 0.52f); }
        }
    }
}
