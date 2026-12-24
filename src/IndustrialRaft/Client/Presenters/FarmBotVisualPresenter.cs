using System;
using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Machines.Farming;
using UnityEngine;

namespace IndustrialRaft.Client.Presenters
{
    /// <summary>
    /// 农田小机器人客户端纯视觉呈现器（严格仅客户端运行，ServerOnly 零加载）：
    /// - 从原版 Network_Host_Entities.AINetworkBehaviourPrefabs 中按需克隆汤伽罗瓦 ButlerBot 外观并剥离全部 AI/战斗/碰撞/网络脚本；
    /// - 在木筏局部坐标系内平滑插值位移与朝向、驱动履带纹理 _Offset 滚动、按阶段切换 screen_Normal / screen_Help / screen_Stunned 表情；
    /// - 当存在有效电子围栏多边形时，以对应通道颜色渲染轻量半透明电子围栏激光边界线。
    /// </summary>
    public sealed class FarmBotVisualPresenter
    {
        private const float BotVisualScale = 0.68f;

        private Transform _raftRoot;
        private GameObject _botRoot;
        private Transform _botVisualPivot;
        private GameObject _screenNormal;
        private GameObject _screenHelp;
        private GameObject _screenDamaged;
        private GameObject _screenStunned;
        private Renderer _tracksRenderer;
        private Animator _animator;
        private bool _hasSpeedIntParam;
        private bool _hasSpeedFloatParam;
        private bool _hasAttackTriggerParam;
        private FarmBotPhase _lastAnimPhase = (FarmBotPhase)(-1);
        private float _workAnimTriggerCooldown;
        private MaterialPropertyBlock _tracksMpb;
        private float _tracksOffset;
        private float _workAnimPhase;
        private bool _usingButlerClone;
        private float _retryCloneTimer;

        private Vector3 _smoothedLocalPos;
        private float _smoothedLocalYaw;
        private bool _hasInitialPose;

        private GameObject _fenceLineObj;
        private LineRenderer _fenceLineRenderer;
        private Material _fenceLineMat;

        public void Initialize(Transform raftRoot, Vector3 initialLocalPos, float initialLocalYaw)
        {
            if (RuntimeServices.IsServerOnly)
            {
                return;
            }
            _raftRoot = raftRoot;
            _smoothedLocalPos = initialLocalPos;
            _smoothedLocalYaw = initialLocalYaw;
            _hasInitialPose = true;
            TryCreateBotVisual();
            EnsureFenceLineRenderer();
        }

        public void Dispose()
        {
            if (_botRoot != null)
            {
                UnityEngine.Object.Destroy(_botRoot);
                _botRoot = null;
            }
            if (_fenceLineObj != null)
            {
                UnityEngine.Object.Destroy(_fenceLineObj);
                _fenceLineObj = null;
            }
            if (_fenceLineMat != null)
            {
                UnityEngine.Object.Destroy(_fenceLineMat);
                _fenceLineMat = null;
            }
            _botVisualPivot = null;
            _screenNormal = null;
            _screenHelp = null;
            _screenDamaged = null;
            _screenStunned = null;
            _tracksRenderer = null;
            _animator = null;
            _hasSpeedIntParam = false;
            _hasSpeedFloatParam = false;
            _hasAttackTriggerParam = false;
            _fenceLineRenderer = null;
        }

        public void UpdateVisual(
            float dt,
            Transform raftRoot,
            Vector3 targetLocalPos,
            float targetLocalYaw,
            FarmBotPhase phase,
            int fenceChannel,
            List<FarmPoint2D> fencePolygon,
            float stationLocalY)
        {
            if (RuntimeServices.IsServerOnly)
            {
                return;
            }
            if (raftRoot != null && _raftRoot != raftRoot)
            {
                _raftRoot = raftRoot;
                if (_botRoot != null)
                {
                    _botRoot.transform.SetParent(_raftRoot, false);
                }
                if (_fenceLineObj != null)
                {
                    _fenceLineObj.transform.SetParent(_raftRoot, false);
                }
            }

            if (!_usingButlerClone)
            {
                _retryCloneTimer -= dt;
                if (_retryCloneTimer <= 0f)
                {
                    _retryCloneTimer = 2.0f;
                    TryCreateBotVisual();
                }
            }

            if (_botRoot != null)
            {
                if (!_hasInitialPose)
                {
                    _smoothedLocalPos = targetLocalPos;
                    _smoothedLocalYaw = targetLocalYaw;
                    _hasInitialPose = true;
                }
                else
                {
                    float dist = Vector3.Distance(_smoothedLocalPos, targetLocalPos);
                    if (dist > 6.0f)
                    {
                        _smoothedLocalPos = targetLocalPos;
                        _smoothedLocalYaw = targetLocalYaw;
                    }
                    else
                    {
                        float posLerp = Mathf.Clamp01(dt * 10f);
                        _smoothedLocalPos = Vector3.Lerp(_smoothedLocalPos, targetLocalPos, posLerp);
                        _smoothedLocalYaw = Mathf.LerpAngle(_smoothedLocalYaw, targetLocalYaw, Mathf.Clamp01(dt * 12f));
                    }
                }

                _botRoot.transform.localPosition = _smoothedLocalPos;
                _botRoot.transform.localRotation = Quaternion.Euler(0f, _smoothedLocalYaw, 0f);

                bool isMoving = phase == FarmBotPhase.MovingToPlot || phase == FarmBotPhase.ReturningToBase;
                if (isMoving && _tracksRenderer != null)
                {
                    _tracksOffset += dt * 1.45f;
                    if (_tracksOffset > 100f) _tracksOffset -= 100f;
                    if (_tracksMpb == null) _tracksMpb = new MaterialPropertyBlock();
                    _tracksRenderer.GetPropertyBlock(_tracksMpb, 1);
                    _tracksMpb.SetFloat("_Offset", _tracksOffset);
                    _tracksRenderer.SetPropertyBlock(_tracksMpb, 1);
                }

                if (_botVisualPivot != null)
                {
                    if (phase == FarmBotPhase.WorkingAtPlot)
                    {
                        _workAnimPhase += dt * 7.5f;
                        float pitch = Mathf.Sin(_workAnimPhase) * 8.5f;
                        float bobY = Mathf.Abs(Mathf.Sin(_workAnimPhase)) * 0.04f;
                        _botVisualPivot.localPosition = new Vector3(0f, bobY, 0f);
                        _botVisualPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                    }
                    else
                    {
                        _botVisualPivot.localPosition = Vector3.Lerp(_botVisualPivot.localPosition, Vector3.zero, Mathf.Clamp01(dt * 8f));
                        _botVisualPivot.localRotation = Quaternion.Slerp(_botVisualPivot.localRotation, Quaternion.identity, Mathf.Clamp01(dt * 8f));
                    }
                }

                ApplyFaceScreen(phase);
                UpdateAnimator(dt, phase, isMoving);
            }

            UpdateFenceLine(fenceChannel, fencePolygon, stationLocalY);
        }

        private void UpdateAnimator(float dt, FarmBotPhase phase, bool isMoving)
        {
            if (_animator == null || !_animator.isActiveAndEnabled)
            {
                return;
            }

            int speedVal = isMoving ? 1 : 0;
            if (_hasSpeedIntParam)
            {
                _animator.SetInteger("Speed", speedVal);
            }
            else if (_hasSpeedFloatParam)
            {
                _animator.SetFloat("Speed", isMoving ? 1f : 0f);
            }

            if (_hasAttackTriggerParam)
            {
                if (phase == FarmBotPhase.WorkingAtPlot)
                {
                    if (_lastAnimPhase != FarmBotPhase.WorkingAtPlot || _workAnimTriggerCooldown <= 0f)
                    {
                        _animator.SetTrigger("Attack");
                        _workAnimTriggerCooldown = 0.85f;
                    }
                    else
                    {
                        _workAnimTriggerCooldown -= dt;
                    }
                }
                else
                {
                    _workAnimTriggerCooldown = 0f;
                }
            }

            _lastAnimPhase = phase;
        }

        private void CacheAnimatorParameters(Animator anim)
        {
            _animator = anim;
            _hasSpeedIntParam = false;
            _hasSpeedFloatParam = false;
            _hasAttackTriggerParam = false;
            _lastAnimPhase = (FarmBotPhase)(-1);

            if (anim == null)
            {
                return;
            }

            anim.applyRootMotion = false;
            anim.fireEvents = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.enabled = true;

            AnimatorControllerParameter[] pars = anim.parameters;
            if (pars == null)
            {
                return;
            }
            for (int i = 0; i < pars.Length; i++)
            {
                AnimatorControllerParameter p = pars[i];
                if (p.name == "Speed")
                {
                    if (p.type == AnimatorControllerParameterType.Int) _hasSpeedIntParam = true;
                    else if (p.type == AnimatorControllerParameterType.Float) _hasSpeedFloatParam = true;
                }
                else if (p.name == "Attack" && p.type == AnimatorControllerParameterType.Trigger)
                {
                    _hasAttackTriggerParam = true;
                }
            }
        }

        private void ApplyFaceScreen(FarmBotPhase phase)
        {
            bool showHelp = phase == FarmBotPhase.NoFenceStandby || phase == FarmBotPhase.PathBlocked;
            bool showStunned = phase == FarmBotPhase.UnpoweredOrTripped;
            bool showNormal = !showHelp && !showStunned;

            if (_screenNormal != null && _screenNormal.activeSelf != showNormal) _screenNormal.SetActive(showNormal);
            if (_screenHelp != null && _screenHelp.activeSelf != showHelp) _screenHelp.SetActive(showHelp);
            if (_screenStunned != null && _screenStunned.activeSelf != showStunned) _screenStunned.SetActive(showStunned);
            if (_screenDamaged != null && _screenDamaged.activeSelf) _screenDamaged.SetActive(false);
        }

        private void TryCreateBotVisual()
        {
            if (_raftRoot == null)
            {
                return;
            }

            GameObject butlerPrefab = FindButlerBotPrefab();
            if (butlerPrefab == null)
            {
                if (_botRoot == null)
                {
                    CreateFallbackBotVisual();
                }
                return;
            }

            if (_botRoot != null)
            {
                UnityEngine.Object.Destroy(_botRoot);
                _botRoot = null;
            }

            try
            {
                _botRoot = new GameObject("IR_FarmBot_Puppet");
                _botRoot.transform.SetParent(_raftRoot, false);
                _botRoot.transform.localPosition = _smoothedLocalPos;
                _botRoot.transform.localRotation = Quaternion.Euler(0f, _smoothedLocalYaw, 0f);

                GameObject pivotObj = new GameObject("VisualPivot");
                pivotObj.transform.SetParent(_botRoot.transform, false);
                _botVisualPivot = pivotObj.transform;

                GameObject clone = UnityEngine.Object.Instantiate(butlerPrefab, _botVisualPivot, false);
                clone.name = "ButlerBotModel";
                clone.transform.localPosition = Vector3.zero;
                clone.transform.localRotation = Quaternion.identity;
                clone.transform.localScale = Vector3.one * BotVisualScale;

                // 先提取原版表情屏幕与履带渲染器引用，再剥离全部逻辑脚本
                AI_StateMachine_ButlerBot sm = clone.GetComponentInChildren<AI_StateMachine_ButlerBot>(true);
                if (sm != null)
                {
                    _screenNormal = GameReflection.ButlerBotScreenNormal != null
                        ? GameReflection.ButlerBotScreenNormal.GetValue(sm) as GameObject
                        : null;
                    _screenHelp = GameReflection.ButlerBotScreenHelp != null
                        ? GameReflection.ButlerBotScreenHelp.GetValue(sm) as GameObject
                        : null;
                    _screenDamaged = GameReflection.ButlerBotScreenDamaged != null
                        ? GameReflection.ButlerBotScreenDamaged.GetValue(sm) as GameObject
                        : null;
                    _screenStunned = GameReflection.ButlerBotScreenStunned != null
                        ? GameReflection.ButlerBotScreenStunned.GetValue(sm) as GameObject
                        : null;
                    _tracksRenderer = GameReflection.ButlerBotTracksRenderer != null
                        ? GameReflection.ButlerBotTracksRenderer.GetValue(sm) as Renderer
                        : null;
                }

                StripNonVisualComponents(clone);
                SetLayerRecursive(clone, LayerMask.NameToLayer("Ignore Raycast"));
                clone.SetActive(true);
                CacheAnimatorParameters(clone.GetComponentInChildren<Animator>(true));
                _usingButlerClone = true;
            }
            catch (Exception ex)
            {
                ModLog.Warning("[FarmBot] 克隆汤伽罗瓦 ButlerBot 外观失败，回退至简化外观: " + ex.Message);
                CreateFallbackBotVisual();
            }
        }

        private static GameObject FindButlerBotPrefab()
        {
            if (GameReflection.NetworkHostEntitiesPrefabs == null)
            {
                return null;
            }
            Network_Host_Entities hostEntities = ComponentManager<Network_Host_Entities>.Value;
            if (hostEntities == null)
            {
                return null;
            }
            AI_NetworkBehaviour[] prefabs = GameReflection.NetworkHostEntitiesPrefabs.GetValue(hostEntities) as AI_NetworkBehaviour[];
            if (prefabs == null)
            {
                return null;
            }
            for (int i = 0; i < prefabs.Length; i++)
            {
                AI_NetworkBehaviour nb = prefabs[i];
                if (nb != null && nb.behaviourType == AI_NetworkBehaviourType.ButlerBot)
                {
                    return nb.gameObject;
                }
            }
            return null;
        }

        private static void StripNonVisualComponents(GameObject root)
        {
            if (root == null) return;

            Component[] all = root.GetComponentsInChildren<Component>(true);
            // 先禁用非 Animator 的 Behaviour，防止 OnDestroy/Update 副作用（保留 Animator 避免蒙皮模型退回 T-pose）
            for (int i = 0; i < all.Length; i++)
            {
                Behaviour b = all[i] as Behaviour;
                if (b != null && !(b is Animator)) b.enabled = false;
            }

            // 按依赖顺序移除：NavMeshAgent(按类型名匹配，避免强依赖 AIModule) / MonoBehaviour / AudioSource / Collider / Rigidbody
            for (int i = 0; i < all.Length; i++)
            {
                Component c = all[i];
                if (c != null && c.GetType().Name == "NavMeshAgent")
                {
                    UnityEngine.Object.DestroyImmediate(c);
                }
            }

            MonoBehaviour[] mbs = root.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < mbs.Length; i++) UnityEngine.Object.DestroyImmediate(mbs[i]);

            AudioSource[] audios = root.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < audios.Length; i++) UnityEngine.Object.DestroyImmediate(audios[i]);

            Collider[] cols = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++) UnityEngine.Object.DestroyImmediate(cols[i]);

            Rigidbody[] rbs = root.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < rbs.Length; i++) UnityEngine.Object.DestroyImmediate(rbs[i]);
        }

        private static void SetLayerRecursive(GameObject obj, int layer)
        {
            if (obj == null || layer < 0) return;
            obj.layer = layer;
            Transform t = obj.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
            }
        }

        private void CreateFallbackBotVisual()
        {
            if (_raftRoot == null) return;
            _botRoot = new GameObject("IR_FarmBot_Fallback");
            _botRoot.transform.SetParent(_raftRoot, false);
            _botRoot.transform.localPosition = _smoothedLocalPos;
            _botRoot.transform.localRotation = Quaternion.Euler(0f, _smoothedLocalYaw, 0f);

            GameObject pivotObj = new GameObject("VisualPivot");
            pivotObj.transform.SetParent(_botRoot.transform, false);
            _botVisualPivot = pivotObj.transform;

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "FallbackBody";
            body.transform.SetParent(_botVisualPivot, false);
            body.transform.localPosition = new Vector3(0f, 0.36f, 0f);
            body.transform.localScale = new Vector3(0.46f, 0.56f, 0.46f);
            Collider col = body.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.Destroy(col);
        }

        private void EnsureFenceLineRenderer()
        {
            if (_raftRoot == null || _fenceLineObj != null)
            {
                return;
            }
            _fenceLineObj = new GameObject("IR_FarmFence_LaserLine");
            _fenceLineObj.transform.SetParent(_raftRoot, false);
            _fenceLineRenderer = _fenceLineObj.AddComponent<LineRenderer>();
            _fenceLineRenderer.useWorldSpace = false;
            _fenceLineRenderer.loop = true;
            _fenceLineRenderer.startWidth = 0.035f;
            _fenceLineRenderer.endWidth = 0.035f;
            _fenceLineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _fenceLineRenderer.receiveShadows = false;

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader != null)
            {
                _fenceLineMat = new Material(shader);
                _fenceLineRenderer.sharedMaterial = _fenceLineMat;
            }
            _fenceLineObj.SetActive(false);
        }

        private void UpdateFenceLine(int fenceChannel, List<FarmPoint2D> polygon, float stationLocalY)
        {
            if (_fenceLineObj == null || _fenceLineRenderer == null)
            {
                return;
            }
            if (polygon == null || polygon.Count < 3)
            {
                if (_fenceLineObj.activeSelf) _fenceLineObj.SetActive(false);
                return;
            }
            if (!_fenceLineObj.activeSelf) _fenceLineObj.SetActive(true);

            Color c = FarmFenceBeaconNode.GetChannelColor(fenceChannel);
            c.a = 0.42f;
            _fenceLineRenderer.startColor = c;
            _fenceLineRenderer.endColor = c;
            if (_fenceLineMat != null)
            {
                _fenceLineMat.color = c;
            }

            float y = stationLocalY + 0.42f;
            if (_fenceLineRenderer.positionCount != polygon.Count)
            {
                _fenceLineRenderer.positionCount = polygon.Count;
            }
            for (int i = 0; i < polygon.Count; i++)
            {
                _fenceLineRenderer.SetPosition(i, new Vector3(polygon[i].X, y, polygon[i].Z));
            }
        }
    }
}
