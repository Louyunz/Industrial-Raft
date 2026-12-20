using System;
using System.Collections.Generic;
using IndustrialRaft.Core;
using IndustrialRaft.Systems;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Machines
{
    /// <summary>
    /// 电弧炉水汽爆沸喷炉大爆炸特效（自毁式纯程序化巨型火球 + 双层扩张冲击波环 + 过热蒸汽蘑菇云 + 28 块飞溅灼热炉渣/砖块 + 强闪光）。
    /// </summary>
    public sealed class FurnaceExplosionVfx : MonoBehaviour
    {
        private float _elapsed;
        private const float Duration = 2.6f;

        private Transform _fireball;
        private Material _fireballMat;
        private Transform _shockRingA;
        private Transform _shockRingB;
        private Material _shockMat;
        private Light _flashLight;
        private readonly List<Transform> _steamPuffs = new List<Transform>();
        private readonly List<Vector3> _steamVelocities = new List<Vector3>();
        private readonly List<Transform> _debris = new List<Transform>();
        private readonly List<Vector3> _debrisVelocities = new List<Vector3>();

        public static void Spawn(Vector3 worldPos)
        {
            GameObject go = new GameObject("IR_FurnaceSteamExplosionVfx");
            go.transform.position = worldPos;
            FurnaceExplosionVfx vfx = go.AddComponent<FurnaceExplosionVfx>();
            vfx.Build();
        }

        private void Build()
        {
            _fireballMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Blast_Fireball",
                new Color(1.0f, 0.82f, 0.26f, 1f),
                0f, 0.2f,
                new Color(1.0f, 0.62f, 0.14f, 1f) * 4.2f);

            GameObject fb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            fb.name = "FireballCore";
            fb.transform.SetParent(transform, false);
            fb.transform.localScale = Vector3.one * 0.6f;
            Destroy(fb.GetComponent<Collider>());
            fb.GetComponent<Renderer>().sharedMaterial = _fireballMat;
            _fireball = fb.transform;

            _shockMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Blast_Shockwave",
                new Color(1.0f, 0.78f, 0.36f, 1f),
                0f, 0.15f,
                new Color(1.0f, 0.68f, 0.22f, 1f) * 2.8f);

            GameObject ringA = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ringA.name = "ShockwaveRingA";
            ringA.transform.SetParent(transform, false);
            ringA.transform.localScale = new Vector3(0.8f, 0.04f, 0.8f);
            Destroy(ringA.GetComponent<Collider>());
            ringA.GetComponent<Renderer>().sharedMaterial = _shockMat;
            _shockRingA = ringA.transform;

            GameObject ringB = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ringB.name = "ShockwaveRingB";
            ringB.transform.SetParent(transform, false);
            ringB.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            ringB.transform.localScale = new Vector3(0.5f, 0.03f, 0.5f);
            Destroy(ringB.GetComponent<Collider>());
            ringB.GetComponent<Renderer>().sharedMaterial = _shockMat;
            _shockRingB = ringB.transform;

            Material steamMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Blast_Steam",
                new Color(0.88f, 0.90f, 0.92f, 1f),
                0f, 0.1f,
                new Color(0.32f, 0.30f, 0.32f, 1f));

            for (int i = 0; i < 14; i++)
            {
                GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                puff.name = "SteamPuff_" + i;
                puff.transform.SetParent(transform, false);
                puff.transform.localPosition = UnityEngine.Random.insideUnitSphere * 0.55f;
                puff.transform.localScale = Vector3.one * UnityEngine.Random.Range(0.45f, 0.85f);
                Destroy(puff.GetComponent<Collider>());
                puff.GetComponent<Renderer>().sharedMaterial = steamMat;
                _steamPuffs.Add(puff.transform);
                _steamVelocities.Add(new Vector3(
                    UnityEngine.Random.Range(-2.6f, 2.6f),
                    UnityEngine.Random.Range(3.2f, 6.8f),
                    UnityEngine.Random.Range(-2.6f, 2.6f)));
            }

            Material slagMat = ProceduralAssetFactory.CreateSolidMaterial(
                "IR_Blast_Slag",
                new Color(1.0f, 0.34f, 0.06f, 1f),
                0.3f, 0.4f,
                new Color(1.0f, 0.48f, 0.10f, 1f) * 3.0f);

            for (int i = 0; i < 28; i++)
            {
                GameObject chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                chunk.name = "HotSlag_" + i;
                chunk.transform.SetParent(transform, false);
                chunk.transform.localPosition = UnityEngine.Random.insideUnitSphere * 0.35f;
                chunk.transform.localScale = Vector3.one * UnityEngine.Random.Range(0.08f, 0.24f);
                chunk.transform.localRotation = UnityEngine.Random.rotation;
                Destroy(chunk.GetComponent<Collider>());
                chunk.GetComponent<Renderer>().sharedMaterial = slagMat;
                _debris.Add(chunk.transform);
                _debrisVelocities.Add(new Vector3(
                    UnityEngine.Random.Range(-7.5f, 7.5f),
                    UnityEngine.Random.Range(4.0f, 10.5f),
                    UnityEngine.Random.Range(-7.5f, 7.5f)));
            }

            GameObject lightObj = new GameObject("BlastFlashLight");
            lightObj.transform.SetParent(transform, false);
            _flashLight = lightObj.AddComponent<Light>();
            _flashLight.type = LightType.Point;
            _flashLight.color = new Color(1.0f, 0.64f, 0.20f, 1f);
            _flashLight.range = 24f;
            _flashLight.intensity = 12.0f;
            _flashLight.shadows = LightShadows.None;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;
            if (_elapsed >= Duration)
            {
                Destroy(gameObject);
                return;
            }

            float t = _elapsed / Duration;

            if (_fireball != null)
            {
                if (t < 0.40f)
                {
                    float ft = t / 0.40f;
                    float scale = Mathf.Lerp(0.6f, 5.2f, Mathf.Sqrt(ft));
                    _fireball.localScale = Vector3.one * scale;
                    if (_fireballMat != null)
                    {
                        Color col = Color.Lerp(new Color(1.0f, 0.96f, 0.68f, 1f), new Color(0.85f, 0.16f, 0.03f, 1f), ft);
                        _fireballMat.color = col;
                        _fireballMat.SetColor("_EmissionColor", col * Mathf.Lerp(4.5f, 0.45f, ft));
                    }
                }
                else
                {
                    float shrink = Mathf.Clamp01(1f - (t - 0.40f) / 0.28f);
                    _fireball.localScale = Vector3.one * (5.2f * shrink);
                    if (shrink <= 0.01f)
                    {
                        _fireball.gameObject.SetActive(false);
                    }
                }
            }

            if (_shockRingA != null)
            {
                float st = Mathf.Clamp01(_elapsed / 0.55f);
                float r = Mathf.Lerp(0.8f, 8.8f, Mathf.Sqrt(st));
                float h = Mathf.Lerp(0.08f, 0.005f, st);
                _shockRingA.localScale = new Vector3(r, h, r);
                if (st >= 0.99f && _shockRingA.gameObject.activeSelf)
                {
                    _shockRingA.gameObject.SetActive(false);
                }
            }

            if (_shockRingB != null)
            {
                float st = Mathf.Clamp01((_elapsed - 0.08f) / 0.65f);
                if (_elapsed >= 0.08f && st < 0.99f)
                {
                    float r = Mathf.Lerp(0.6f, 6.4f, Mathf.Sqrt(st));
                    float h = Mathf.Lerp(0.06f, 0.005f, st);
                    _shockRingB.localScale = new Vector3(r, h, r);
                    _shockRingB.localPosition = new Vector3(0f, 0.45f + st * 2.2f, 0f);
                }
                else if (st >= 0.99f && _shockRingB.gameObject.activeSelf)
                {
                    _shockRingB.gameObject.SetActive(false);
                }
            }

            if (_flashLight != null)
            {
                float lt = Mathf.Clamp01(1f - _elapsed / 0.90f);
                _flashLight.intensity = 12.0f * lt * lt;
                if (lt <= 0.01f && _flashLight.gameObject.activeSelf)
                {
                    _flashLight.enabled = false;
                    _flashLight.gameObject.SetActive(false);
                }
            }

            for (int i = 0; i < _steamPuffs.Count; i++)
            {
                Transform puff = _steamPuffs[i];
                if (puff == null) continue;
                _steamVelocities[i] *= Mathf.Max(0f, 1f - 1.45f * dt);
                puff.position += _steamVelocities[i] * dt;
                float s = t < 0.58f
                    ? Mathf.Lerp(0.65f, 2.85f, t / 0.58f)
                    : Mathf.Lerp(2.85f, 0.02f, (t - 0.58f) / 0.42f);
                puff.localScale = Vector3.one * Mathf.Max(0.01f, s);
            }

            for (int i = 0; i < _debris.Count; i++)
            {
                Transform chunk = _debris[i];
                if (chunk == null) continue;
                Vector3 v = _debrisVelocities[i];
                v.y -= 13.5f * dt;
                _debrisVelocities[i] = v;
                chunk.position += v * dt;
                chunk.Rotate(new Vector3(360f, 280f, 210f) * dt, Space.Self);
            }
        }
    }
}
