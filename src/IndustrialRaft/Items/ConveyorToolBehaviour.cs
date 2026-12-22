using System.Collections.Generic;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Items
{
    /// <summary>
    /// 连续点对点自动化传送带手持铺设工具：
    /// 1. 左键第一次选定起点（机器输出口 / 分拣器出口 / 原版储物箱 / 已有传送带末端 / 任意甲板点）；
    /// 2. 实时渲染连续 3D 样条传送带预览并显示长度（单件上限 10.0m）；
    /// 3. 按 R 在【优先直线连接】与【优先最短路径】两种生成模式之间实时切换；
    /// 4. 左键第二次选定终点完成铺设并消耗 1 个传送带物品；右键取消当前铺设或拆除准星指向的传送带并全额返还物品与带上物料。
    /// </summary>
    public sealed class ConveyorToolBehaviour : MonoBehaviour
    {
        private const float MaxRaycastRange = 10.5f;

        private Network_Player _playerNetwork;
        private bool _hasStart;
        private ConveyorAnchorSpec _startSpec;
        private string _startLabel = string.Empty;
        private ConveyorRouteMode _routeMode = ConveyorRouteMode.StraightFirst;

        private GameObject _previewRoot;
        private MeshFilter _previewMeshFilter;
        private MeshRenderer _previewMeshRenderer;
        private GameObject _startMarker;
        private GameObject _endMarker;

        private string _toastMessage;
        private float _toastTimer;
        private bool _showingHoverPrompt;

        private void Awake()
        {
            _playerNetwork = GetComponentInParent<Network_Player>();
        }

        public void OnSelect()
        {
            if (_playerNetwork == null)
            {
                _playerNetwork = GetComponentInParent<Network_Player>();
            }
            CancelSelection();
            EnsurePreviewObjects();
        }

        public void OnDeSelect()
        {
            CancelSelection();
            HideAllMarkers();
            _toastTimer = 0f;
            _toastMessage = null;
            ClearPrompt();
        }

        private void OnDestroy()
        {
            if (_previewRoot != null)
            {
                if (_previewMeshFilter != null && _previewMeshFilter.sharedMesh != null)
                {
                    Destroy(_previewMeshFilter.sharedMesh);
                }
                Destroy(_previewRoot);
                _previewRoot = null;
            }
            if (_startMarker != null) Destroy(_startMarker);
            if (_endMarker != null) Destroy(_endMarker);
        }

        private void EnsurePreviewObjects()
        {
            Transform pivot = RaftGameFacade.RaftLockedPivot;
            ConveyorSplineMeshBuilder.EnsureMaterials();

            if (_previewRoot == null)
            {
                _previewRoot = new GameObject("IR_ConveyorBelt_Preview");
                if (pivot != null) _previewRoot.transform.SetParent(pivot, false);
                _previewMeshFilter = _previewRoot.AddComponent<MeshFilter>();
                _previewMeshRenderer = _previewRoot.AddComponent<MeshRenderer>();
                _previewRoot.SetActive(false);
            }
            else if (pivot != null && _previewRoot.transform.parent != pivot)
            {
                _previewRoot.transform.SetParent(pivot, false);
                _previewRoot.transform.localPosition = Vector3.zero;
                _previewRoot.transform.localRotation = Quaternion.identity;
            }

            if (_startMarker == null)
            {
                _startMarker = CreateSnapMarker("IR_ConveyorStartMarker", new Color(0.18f, 0.96f, 0.58f, 0.78f));
                _startMarker.SetActive(false);
            }
            if (_endMarker == null)
            {
                _endMarker = CreateSnapMarker("IR_ConveyorEndMarker", new Color(0.22f, 0.80f, 1.0f, 0.78f));
                _endMarker.SetActive(false);
            }
        }

        private static GameObject CreateSnapMarker(string name, Color col)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Collider c = go.GetComponent<Collider>();
            if (c != null) DestroyImmediate(c);
            go.transform.localScale = new Vector3(0.28f, 0.28f, 0.28f);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = ProceduralAssetFactory.CreateTransparentMaterial(name + "_Mat", col, 0.7f, col * 1.4f);
            }
            return go;
        }

        private void CancelSelection()
        {
            _hasStart = false;
            _startSpec = default(ConveyorAnchorSpec);
            _startLabel = string.Empty;
            if (_previewRoot != null) _previewRoot.SetActive(false);
            if (_startMarker != null) _startMarker.SetActive(false);
        }

        private void HideAllMarkers()
        {
            if (_previewRoot != null) _previewRoot.SetActive(false);
            if (_startMarker != null) _startMarker.SetActive(false);
            if (_endMarker != null) _endMarker.SetActive(false);
        }

        public void OnUse()
        {
            if (_playerNetwork == null) _playerNetwork = GetComponentInParent<Network_Player>();
            if (_playerNetwork == null || !_playerNetwork.IsLocalPlayer || CanvasHelper.ActiveMenu != MenuType.None) return;

            ConveyorAnchorSpec aimed;
            string aimedLabel;
            if (!TryRaycastAnchor(!_hasStart, out aimed, out aimedLabel))
            {
                ShowToast(_hasStart
                    ? LocalizationStore.T("hud.tool.conveyor.aim_end")
                    : LocalizationStore.T("hud.tool.conveyor.aim_start"));
                return;
            }

            if (!_hasStart)
            {
                _startSpec = aimed;
                _startLabel = aimedLabel;
                _hasStart = true;
                ShowToast(LocalizationStore.T("hud.tool.conveyor.start_selected", _startLabel));
                return;
            }

            // 若终点是自由甲板点，朝向自动对齐自起点指向终点的方向
            ConveyorAnchorSpec finalEnd = aimed;
            if (finalEnd.Kind == ConveyorAnchorKind.DeckPoint)
            {
                Vector3 d = finalEnd.RaftLocalPos - _startSpec.RaftLocalPos;
                d.y = 0f;
                if (d.sqrMagnitude > 0.04f)
                {
                    finalEnd.RaftLocalDir = SnapToCardinalIfStraightMode(d.normalized);
                }
            }

            string msg;
            if (IndustrialNetworkSync.RequestCreateConveyorSpan(_startSpec, finalEnd, _routeMode, out msg))
            {
                if (!Cheat.UseGodMode && _playerNetwork.Inventory != null)
                {
                    _playerNetwork.Inventory.RemoveItem(PluginInfo.ItemNameConveyorBelt, 1);
                }
                CancelSelection();
                ShowToast(msg);
            }
            else
            {
                ShowToast(msg);
            }
        }

        private void Update()
        {
            if (_playerNetwork == null || !_playerNetwork.IsLocalPlayer) return;

            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.deltaTime;
                if (_toastTimer <= 0f) _toastMessage = null;
            }

            if (CanvasHelper.ActiveMenu != MenuType.None)
            {
                HideAllMarkers();
                return;
            }

            EnsurePreviewObjects();

            // 按 R 在【优先直线连接】与【优先最短路径】之间即时切换
            if (MyInput.GetButtonDown("Rotate") || Input.GetKeyDown(KeyCode.R))
            {
                _routeMode = (_routeMode == ConveyorRouteMode.StraightFirst)
                    ? ConveyorRouteMode.ShortestPath
                    : ConveyorRouteMode.StraightFirst;
                ShowToast(LocalizationStore.T("hud.tool.conveyor.mode_switched", GetRouteModeName(_routeMode)));
            }

            // 右键：铺设中取消；空闲时对准已有传送带直接拆除并返还传送带 + 带上全部物料
            if (MyInput.GetButtonDown("RMB"))
            {
                if (_hasStart)
                {
                    CancelSelection();
                    ShowToast(LocalizationStore.T("hud.tool.conveyor.cancelled"));
                }
                else
                {
                    ConveyorBeltSpan hitSpan = TryRaycastExistingSpan();
                    if (hitSpan != null)
                    {
                        List<int> refundedItems = new List<int>();
                        if (IndustrialNetworkSync.RequestRemoveConveyorSpan(hitSpan.SpanId, refundedItems))
                        {
                            if (!Cheat.UseGodMode && _playerNetwork.Inventory != null)
                            {
                                _playerNetwork.Inventory.AddItem(PluginInfo.ItemNameConveyorBelt, 1);
                            }
                            if (_playerNetwork.Inventory != null)
                            {
                                for (int i = 0; i < refundedItems.Count; i++)
                                {
                                    Item_Base it = ItemManager.GetItemByIndex(refundedItems[i]);
                                    if (it != null) _playerNetwork.Inventory.AddItem(it.UniqueName, 1);
                                }
                            }
                            ShowToast(refundedItems.Count > 0
                                ? LocalizationStore.T("hud.tool.conveyor.removed_with_items", refundedItems.Count)
                                : LocalizationStore.T("hud.tool.conveyor.removed"));
                        }
                    }
                }
            }

            ConveyorAnchorSpec aimed;
            string aimedLabel;
            bool hasAimed = TryRaycastAnchor(!_hasStart, out aimed, out aimedLabel);

            Transform pivot = RaftGameFacade.RaftLockedPivot;
            if (_hasStart)
            {
                if (_startMarker != null && pivot != null)
                {
                    _startMarker.SetActive(true);
                    _startMarker.transform.position = pivot.TransformPoint(_startSpec.RaftLocalPos);
                }

                if (hasAimed && pivot != null)
                {
                    ConveyorAnchorSpec endPreview = aimed;
                    if (endPreview.Kind == ConveyorAnchorKind.DeckPoint)
                    {
                        Vector3 d = endPreview.RaftLocalPos - _startSpec.RaftLocalPos;
                        d.y = 0f;
                        if (d.sqrMagnitude > 0.04f)
                        {
                            endPreview.RaftLocalDir = SnapToCardinalIfStraightMode(d.normalized);
                        }
                    }

                    if (_endMarker != null)
                    {
                        _endMarker.SetActive(true);
                        _endMarker.transform.position = pivot.TransformPoint(endPreview.RaftLocalPos);
                    }

                    ConveyorPathResult previewPath = ConveyorPathMath.BuildPath(
                        new Vec3f(_startSpec.RaftLocalPos.x, _startSpec.RaftLocalPos.y, _startSpec.RaftLocalPos.z),
                        new Vec3f(_startSpec.RaftLocalDir.x, _startSpec.RaftLocalDir.y, _startSpec.RaftLocalDir.z),
                        new Vec3f(endPreview.RaftLocalPos.x, endPreview.RaftLocalPos.y, endPreview.RaftLocalPos.z),
                        new Vec3f(endPreview.RaftLocalDir.x, endPreview.RaftLocalDir.y, endPreview.RaftLocalDir.z),
                        _routeMode,
                        0.24f);

                    bool validLen = previewPath.TotalLength >= ConveyorPathMath.MinBeltLengthMeters
                        && previewPath.TotalLength <= ConveyorPathMath.MaxSingleItemLengthMeters + 0.05f;
                    UpdatePreviewMesh(previewPath, validLen);
                    UpdateHudPrompt(true, aimedLabel, previewPath.TotalLength, validLen);
                }
                else
                {
                    if (_previewRoot != null) _previewRoot.SetActive(false);
                    if (_endMarker != null) _endMarker.SetActive(false);
                    UpdateHudPrompt(false, string.Empty, 0f, false);
                }
            }
            else
            {
                if (_previewRoot != null) _previewRoot.SetActive(false);
                if (_startMarker != null) _startMarker.SetActive(false);
                if (_endMarker != null && hasAimed && pivot != null)
                {
                    _endMarker.SetActive(true);
                    _endMarker.transform.position = pivot.TransformPoint(aimed.RaftLocalPos);
                }
                else if (_endMarker != null)
                {
                    _endMarker.SetActive(false);
                }

                UpdateHudPrompt(hasAimed, aimedLabel, 0f, false);
            }
        }

        private void UpdatePreviewMesh(ConveyorPathResult path, bool valid)
        {
            if (_previewRoot == null || _previewMeshFilter == null || _previewMeshRenderer == null) return;
            if (path == null || path.Samples.Count < 2)
            {
                _previewRoot.SetActive(false);
                return;
            }

            if (_previewMeshFilter.sharedMesh != null)
            {
                Destroy(_previewMeshFilter.sharedMesh);
            }
            _previewMeshFilter.sharedMesh = ConveyorSplineMeshBuilder.BuildSplineMesh(path);
            Material m = valid ? ConveyorSplineMeshBuilder.PreviewValidMaterial : ConveyorSplineMeshBuilder.PreviewInvalidMaterial;
            _previewMeshRenderer.sharedMaterials = new Material[] { m, m, m };
            _previewRoot.SetActive(true);
        }

        private void UpdateHudPrompt(bool hasAimed, string aimedLabel, float previewLength, bool validLen)
        {
            if (_playerNetwork == null || _playerNetwork.canvas == null || _playerNetwork.canvas.displayTextManager == null) return;

            if (!string.IsNullOrEmpty(_toastMessage))
            {
                _playerNetwork.canvas.displayTextManager.ShowText(_toastMessage, 2, false, 0);
                _showingHoverPrompt = true;
                return;
            }

            string modeStr = GetRouteModeName(_routeMode);

            if (_hasStart)
            {
                string prompt;
                if (hasAimed)
                {
                    if (validLen)
                    {
                        prompt = LocalizationStore.T(
                            "hud.tool.conveyor.prompt_valid",
                            _startLabel, aimedLabel, previewLength, ConveyorPathMath.MaxSingleItemLengthMeters, modeStr);
                    }
                    else if (previewLength > ConveyorPathMath.MaxSingleItemLengthMeters)
                    {
                        prompt = LocalizationStore.T(
                            "hud.tool.conveyor.prompt_too_long",
                            previewLength, ConveyorPathMath.MaxSingleItemLengthMeters, modeStr);
                    }
                    else
                    {
                        prompt = LocalizationStore.T("hud.tool.conveyor.prompt_too_short", previewLength, modeStr);
                    }
                }
                else
                {
                    prompt = LocalizationStore.T("hud.tool.conveyor.prompt_aim_end", _startLabel, modeStr);
                }
                _playerNetwork.canvas.displayTextManager.ShowText(prompt, 2, false, 0);
                _showingHoverPrompt = true;
                return;
            }

            ConveyorBeltSpan hoveredSpan = TryRaycastExistingSpan();
            if (hoveredSpan != null)
            {
                string prompt = LocalizationStore.T("hud.tool.conveyor.prompt_hover_span", modeStr);
                _playerNetwork.canvas.displayTextManager.ShowText(prompt, 2, false, 0);
                _showingHoverPrompt = true;
                return;
            }

            if (hasAimed)
            {
                string prompt = LocalizationStore.T("hud.tool.conveyor.prompt_hover_start", modeStr, aimedLabel);
                _playerNetwork.canvas.displayTextManager.ShowText(prompt, 2, false, 0);
                _showingHoverPrompt = true;
                return;
            }

            if (_showingHoverPrompt) ClearPrompt();
        }

        private Vector3 SnapToCardinalIfStraightMode(Vector3 dir)
        {
            if (_routeMode == ConveyorRouteMode.ShortestPath)
            {
                return dir.normalized;
            }
            if (Mathf.Abs(dir.x) >= Mathf.Abs(dir.z))
            {
                return dir.x >= 0f ? Vector3.right : Vector3.left;
            }
            return dir.z >= 0f ? Vector3.forward : Vector3.back;
        }

        private static string GetRouteModeName(ConveyorRouteMode mode)
        {
            return mode == ConveyorRouteMode.StraightFirst
                ? LocalizationStore.T("hud.tool.conveyor.route_straight")
                : LocalizationStore.T("hud.tool.conveyor.route_shortest");
        }

        private ConveyorBeltSpan TryRaycastExistingSpan()
        {
            Camera cam = _playerNetwork != null && _playerNetwork.Camera != null ? _playerNetwork.Camera : Helper.MainCamera;
            if (cam == null) return null;

            Ray ray = cam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));
            int mask = LayerMasks.MASK_RaycastInteractable.value | LayerMasks.MASK_Block.value | (1 << 0);
            RaycastHit[] hits = Physics.RaycastAll(ray, 7.0f, mask, QueryTriggerInteraction.Collide);

            ConveyorBeltSpan best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null || hits[i].distance >= bestDist) continue;
                ConveyorBeltSpan sp = hits[i].collider.GetComponentInParent<ConveyorBeltSpan>();
                if (sp != null)
                {
                    bestDist = hits[i].distance;
                    best = sp;
                }
            }
            return best;
        }

        private bool TryRaycastAnchor(bool selectingStart, out ConveyorAnchorSpec spec, out string label)
        {
            spec = default(ConveyorAnchorSpec);
            label = string.Empty;

            Camera cam = _playerNetwork != null && _playerNetwork.Camera != null ? _playerNetwork.Camera : Helper.MainCamera;
            Transform pivot = RaftGameFacade.RaftLockedPivot;
            if (cam == null || pivot == null) return false;

            Ray ray = cam.ScreenPointToRay(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f));

            // 1. 优先高精度吸附至视线上最近的工业机器 AutomationPortNode（起点吸附输出口，终点吸附输入口）
            AutomationPortNode bestPort = FindBestPortAlongRay(ray, selectingStart);
            if (bestPort != null)
            {
                spec.Kind = ConveyorAnchorKind.MachinePort;
                spec.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(bestPort.OwnerMachine.transform);
                spec.PortTag = bestPort.portTag;
                spec.RaftLocalPos = pivot.InverseTransformPoint(bestPort.WorldPosition);
                Vector3 outDirLocal = pivot.InverseTransformDirection(bestPort.WorldOutwardDirection);
                outDirLocal.y = 0f;
                if (outDirLocal.sqrMagnitude < 0.001f) outDirLocal = Vector3.forward;
                outDirLocal.Normalize();
                // 起点流出方向 = 端口外法线；终点流入方向 = -端口外法线（笔直射入机器接口！）
                spec.RaftLocalDir = selectingStart ? outDirLocal : -outDirLocal;

                string ownerName = ConveyorNetworkManager.ResolvePortOwnerDisplayName(bestPort.OwnerMachine);
                string portLabel = ResolvePortFriendlyName(bestPort, selectingStart);
                label = string.Format("{0}·{1}", ownerName, portLabel);
                return true;
            }

            // 2. 吸附至已有连续传送带的开放端点（便于 10m + 10m 接力延长！）
            ConveyorBeltSpan bestChainSpan = FindBestSpanEndpointAlongRay(ray, selectingStart);
            if (bestChainSpan != null)
            {
                spec.Kind = ConveyorAnchorKind.DeckPoint;
                spec.RaftLocalPos = selectingStart ? bestChainSpan.EndRaftLocalPos : bestChainSpan.StartRaftLocalPos;
                spec.RaftLocalDir = selectingStart ? bestChainSpan.EndRaftLocalDir : bestChainSpan.StartRaftLocalDir;
                label = selectingStart
                    ? LocalizationStore.T("hud.tool.conveyor.anchor_chain_end")
                    : LocalizationStore.T("hud.tool.conveyor.anchor_chain_start");
                return true;
            }

            // 3. 射线检测原版储物箱 Storage_Small 或任意木筏甲板/地板表面（包含 GroundMask_Raft 与 BuildQuad，并严格忽略 DeckCableNode）
            int mask = LayerMasks.MASK_GroundMask_Raft.value
                | LayerMasks.MASK_GroundMask.value
                | LayerMasks.MASK_BuildQuad.value
                | LayerMasks.MASK_Block.value
                | LayerMasks.MASK_RaycastInteractable.value
                | LayerMasks.MASK_Default.value;
            RaycastHit[] hits = Physics.RaycastAll(ray, MaxRaycastRange, mask, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, CompareHitDist);

            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].distance < 0.35f) continue;
                Collider col = hits[i].collider;
                if (col == null) continue;
                // 忽略玩家自身、电缆、放置重叠盒与已有传送带本身，确保传送带可与电线完全重叠放置
                if (col.GetComponentInParent<Network_Player>() != null) continue;
                if (col.GetComponentInParent<DeckCableNode>() != null) continue;
                if (col.GetComponent<AdvancedCollision>() != null) continue;
                if (col.GetComponentInParent<ConveyorBeltSpan>() != null) continue;

                Storage_Small storage = col.GetComponentInParent<Storage_Small>();
                if (storage != null)
                {
                    Vector3 stLocal = pivot.InverseTransformPoint(storage.transform.position);
                    Vector3 hitLocal = pivot.InverseTransformPoint(hits[i].point);
                    Vector3 faceDir = hitLocal - stLocal;
                    faceDir.y = 0f;
                    if (faceDir.sqrMagnitude < 0.01f)
                    {
                        faceDir = pivot.InverseTransformDirection(-cam.transform.forward);
                        faceDir.y = 0f;
                    }
                    Vector3 cardinal = SnapToCardinal(faceDir.normalized);

                    // 若该箱子这一侧面已安装工业漏斗，优先直接吸附到该漏斗的标准化接口，避免绕开漏斗直连箱体
                    StorageHopperNode attachedHopper = ConveyorNetworkManager.FindHopperOnStorageSide(storage, cardinal);
                    if (attachedHopper != null && attachedHopper.IoPort != null && attachedHopper.IoPort.IsActive)
                    {
                        AutomationPortNode hpPort = attachedHopper.IoPort;
                        spec.Kind = ConveyorAnchorKind.MachinePort;
                        spec.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(attachedHopper.transform);
                        spec.PortTag = hpPort.portTag;
                        spec.RaftLocalPos = pivot.InverseTransformPoint(hpPort.WorldPosition);
                        Vector3 hpOutLocal = pivot.InverseTransformDirection(hpPort.WorldOutwardDirection);
                        hpOutLocal.y = 0f;
                        if (hpOutLocal.sqrMagnitude < 0.001f) hpOutLocal = cardinal;
                        hpOutLocal.Normalize();
                        spec.RaftLocalDir = selectingStart ? hpOutLocal : -hpOutLocal;
                        label = LocalizationStore.T("hud.tool.conveyor.anchor_hopper_port", ResolvePortFriendlyName(hpPort, selectingStart));
                        return true;
                    }

                    spec.Kind = ConveyorAnchorKind.VanillaStorage;
                    spec.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(storage.transform);
                    spec.PortTag = selectingStart ? "storage_out" : "storage_in";
                    spec.RaftLocalPos = new Vector3(
                        stLocal.x + cardinal.x * 0.48f,
                        stLocal.y + IndustrialItemVisuals.StandardConveyorSurfaceY,
                        stLocal.z + cardinal.z * 0.48f);
                    spec.RaftLocalDir = selectingStart ? cardinal : -cardinal;
                    label = selectingStart
                        ? LocalizationStore.T("hud.tool.conveyor.anchor_storage_out")
                        : LocalizationStore.T("hud.tool.conveyor.anchor_storage_in");
                    return true;
                }

                // 若击中了某台带端口的机器本体，自动吸附到该机器对应的输入/输出口
                AutomationPortNode ownerPort = FindPortOnColliderOwner(col, selectingStart, hits[i].point);
                if (ownerPort != null)
                {
                    spec.Kind = ConveyorAnchorKind.MachinePort;
                    spec.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(ownerPort.OwnerMachine.transform);
                    spec.PortTag = ownerPort.portTag;
                    spec.RaftLocalPos = pivot.InverseTransformPoint(ownerPort.WorldPosition);
                    Vector3 outDirLocal = pivot.InverseTransformDirection(ownerPort.WorldOutwardDirection);
                    outDirLocal.y = 0f;
                    if (outDirLocal.sqrMagnitude < 0.001f) outDirLocal = Vector3.forward;
                    outDirLocal.Normalize();
                    spec.RaftLocalDir = selectingStart ? outDirLocal : -outDirLocal;
                    label = string.Format("{0}·{1}",
                        ConveyorNetworkManager.ResolvePortOwnerDisplayName(ownerPort.OwnerMachine),
                        ResolvePortFriendlyName(ownerPort, selectingStart));
                    return true;
                }

                // 允许命中原版地基/地板的 BuildQuad 表面（可能为 Trigger）或任意向上实体甲板表面
                bool isBuildQuad = col.GetComponent<BlockQuad>() != null
                    || ((LayerMasks.MASK_BuildQuad.value & (1 << col.gameObject.layer)) != 0);
                if (col.isTrigger && !isBuildQuad) continue;

                // 用木筏自身上法线 pivot.up 判定朝上甲板面，避免海浪晃动导致法线误判
                if (Vector3.Dot(hits[i].normal, pivot.up) < 0.55f) continue;

                // 自由甲板点：按 0.75m 半格吸附，承载面抬高至标准 0.65m
                Vector3 hitLocalDeck = pivot.InverseTransformPoint(hits[i].point);
                Vector3 snapped = new Vector3(
                    Mathf.Round(hitLocalDeck.x / 0.75f) * 0.75f,
                    hitLocalDeck.y + IndustrialItemVisuals.StandardConveyorSurfaceY,
                    Mathf.Round(hitLocalDeck.z / 0.75f) * 0.75f);

                Vector3 camFwdLocal = pivot.InverseTransformDirection(cam.transform.forward);
                camFwdLocal.y = 0f;
                Vector3 deckDir = camFwdLocal.sqrMagnitude > 0.001f ? SnapToCardinal(camFwdLocal.normalized) : Vector3.forward;

                spec.Kind = ConveyorAnchorKind.DeckPoint;
                spec.RaftLocalPos = snapped;
                spec.RaftLocalDir = deckDir;
                label = LocalizationStore.T("hud.tool.conveyor.anchor_deck");
                return true;
            }

            return false;
        }

        private static AutomationPortNode FindBestPortAlongRay(Ray ray, bool wantOutput)
        {
            List<AutomationPortNode> ports = LogisticsManager.GetPortsSnapshot();
            if (ports == null || ports.Count == 0) return null;

            AutomationPortNode best = null;
            float bestScore = float.MaxValue;

            for (int i = 0; i < ports.Count; i++)
            {
                AutomationPortNode p = ports[i];
                if (p == null || !p.IsActive || p.OwnerMachine == null) continue;
                if (p.OwnerMachine is ConveyorBeltSpan) continue;
                if (wantOutput && !p.ProvidesOutput) continue;
                if (!wantOutput && !p.AcceptsInput) continue;

                Vector3 toPort = p.WorldPosition - ray.origin;
                float proj = Vector3.Dot(toPort, ray.direction);
                if (proj < 0.3f || proj > MaxRaycastRange) continue;

                Vector3 closestOnRay = ray.origin + ray.direction * proj;
                float perpDist = Vector3.Distance(closestOnRay, p.WorldPosition);
                if (perpDist > 0.62f) continue;

                float score = perpDist * 3.0f + proj * 0.08f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = p;
                }
            }
            return best;
        }

        private static AutomationPortNode FindPortOnColliderOwner(Collider col, bool wantOutput, Vector3 hitPoint)
        {
            if (col == null) return null;

            Transform searchRoot = null;
            Block block = col.GetComponentInParent<Block>();
            if (block != null)
            {
                searchRoot = block.transform;
            }
            else
            {
                AutomationPortNode directPort = col.GetComponentInParent<AutomationPortNode>();
                if (directPort != null && directPort.OwnerMachine != null)
                {
                    searchRoot = directPort.OwnerMachine.transform;
                }
                else
                {
                    searchRoot = col.transform;
                }
            }
            if (searchRoot == null) return null;

            AutomationPortNode[] ports = searchRoot.GetComponentsInChildren<AutomationPortNode>(false);
            if (ports == null || ports.Length == 0) return null;

            AutomationPortNode best = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < ports.Length; i++)
            {
                AutomationPortNode p = ports[i];
                if (p == null || !p.IsActive || p.OwnerMachine == null) continue;
                if (p.OwnerMachine is ConveyorBeltSpan) continue;
                if (wantOutput && !p.ProvidesOutput) continue;
                if (!wantOutput && !p.AcceptsInput) continue;

                float dsq = (hitPoint - p.WorldPosition).sqrMagnitude;
                if (dsq < bestDistSq)
                {
                    bestDistSq = dsq;
                    best = p;
                }
            }
            return best;
        }

        private static ConveyorBeltSpan FindBestSpanEndpointAlongRay(Ray ray, bool selectingStart)
        {
            Transform pivot = RaftGameFacade.RaftLockedPivot;
            if (pivot == null) return null;
            List<ConveyorBeltSpan> spans = ConveyorNetworkManager.GetSpansSnapshot();

            ConveyorBeltSpan best = null;
            float bestPerp = 0.45f;

            for (int i = 0; i < spans.Count; i++)
            {
                ConveyorBeltSpan sp = spans[i];
                if (sp == null) continue;
                ConveyorAnchorSpec epSpec = selectingStart ? sp.EndSpec : sp.StartSpec;
                if (epSpec.Kind != ConveyorAnchorKind.DeckPoint) continue;

                Vector3 worldPt = pivot.TransformPoint(epSpec.RaftLocalPos);
                float proj = Vector3.Dot(worldPt - ray.origin, ray.direction);
                if (proj < 0.3f || proj > MaxRaycastRange) continue;

                float perp = Vector3.Distance(ray.origin + ray.direction * proj, worldPt);
                if (perp < bestPerp)
                {
                    bestPerp = perp;
                    best = sp;
                }
            }
            return best;
        }

        private static string ResolvePortFriendlyName(AutomationPortNode port, bool selectingStart)
        {
            if (port == null) return LocalizationStore.T("hud.port.generic");
            if (port.portTag == "split_straight") return LocalizationStore.T("hud.port.split_straight");
            if (port.portTag == "split_left") return LocalizationStore.T("hud.port.split_left");
            if (port.portTag == "split_right") return LocalizationStore.T("hud.port.split_right");
            if (port.portTag == "split_in") return LocalizationStore.T("hud.port.split_in");
            if (port.portTag == "fuel_in") return LocalizationStore.T("hud.port.fuel_in");
            if (port.portTag == "hopper_io")
            {
                return selectingStart
                    ? LocalizationStore.T("hud.port.hopper_extract")
                    : LocalizationStore.T("hud.port.hopper_insert");
            }
            return port.ProvidesOutput
                ? LocalizationStore.T("hud.port.output")
                : LocalizationStore.T("hud.port.input");
        }

        private static Vector3 SnapToCardinal(Vector3 dir)
        {
            if (Mathf.Abs(dir.x) >= Mathf.Abs(dir.z)) return dir.x >= 0f ? Vector3.right : Vector3.left;
            return dir.z >= 0f ? Vector3.forward : Vector3.back;
        }

        private static int CompareHitDist(RaycastHit a, RaycastHit b)
        {
            return a.distance.CompareTo(b.distance);
        }

        private void ClearPrompt()
        {
            _showingHoverPrompt = false;
            RaftGameFacade.HideHud(_playerNetwork);
        }

        private void ShowToast(string text)
        {
            _toastMessage = text;
            _toastTimer = 2.4f;
        }
    }
}
