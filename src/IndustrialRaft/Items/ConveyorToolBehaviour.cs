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
        private const float MaxPortRayPerpDist = 0.24f;
        private const float MaxEndpointRayPerpDist = 0.26f;
        private const float SnapDepthOcclusionMargin = 0.30f;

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
            if (_playerNetwork == null || !_playerNetwork.IsLocalPlayer || RaftGameFacade.IsAnyMenuOpen) return;

            ConveyorAnchorSpec aimed;
            string aimedLabel;
            if (!TryRaycastAnchor(!_hasStart, out aimed, out aimedLabel))
            {
                return;
            }

            if (!_hasStart)
            {
                _startSpec = aimed;
                _startLabel = aimedLabel;
                _hasStart = true;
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
            }
        }

        private void Update()
        {
            if (_playerNetwork == null || !_playerNetwork.IsLocalPlayer) return;

            if (RaftGameFacade.IsAnyMenuOpen)
            {
                HideAllMarkers();
                return;
            }

            EnsurePreviewObjects();

            // 按 R 在【优先直线连接】与【优先最短路径】之间即时切换
            if (RaftGameFacade.IsButtonDown("Rotate") || Input.GetKeyDown(KeyCode.R))
            {
                _routeMode = (_routeMode == ConveyorRouteMode.StraightFirst)
                    ? ConveyorRouteMode.ShortestPath
                    : ConveyorRouteMode.StraightFirst;
            }

            // 右键：铺设中取消；空闲时对准已有传送带直接拆除并返还传送带 + 带上全部物料
            if (RaftGameFacade.IsButtonDown("RMB"))
            {
                if (_hasStart)
                {
                    CancelSelection();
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

                    ConveyorPathResult previewPath;
                    string previewMsg;
                    bool canPlace = ConveyorNetworkManager.ValidatePlacement(
                        _startSpec,
                        endPreview,
                        _routeMode,
                        out previewPath,
                        out previewMsg);

                    UpdatePreviewMesh(previewPath, canPlace);
                    UpdateHudPrompt(true, aimedLabel, previewPath != null ? previewPath.TotalLength : 0f, canPlace);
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

            if (_hasStart)
            {
                string prompt = (hasAimed && validLen)
                    ? LocalizationStore.T("hud.tool.conveyor.prompt_valid")
                    : LocalizationStore.T("hud.tool.conveyor.prompt_aim_end");
                _playerNetwork.canvas.displayTextManager.ShowText(prompt, 2, false, 0);
                _showingHoverPrompt = true;
                return;
            }

            ConveyorBeltSpan hoveredSpan = TryRaycastExistingSpan();
            if (hoveredSpan != null)
            {
                string prompt = LocalizationStore.T("hud.tool.conveyor.prompt_hover_span");
                _playerNetwork.canvas.displayTextManager.ShowText(prompt, 2, false, 0);
                _showingHoverPrompt = true;
                return;
            }

            if (hasAimed)
            {
                string prompt = LocalizationStore.T("hud.tool.conveyor.prompt_hover_start");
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

            // 1. 先执行物理射线检测，确定玩家准星实际命中的首个实体/甲板表面（作为深度遮挡基准，杜绝隔着甲板吸到远处机器）
            int mask = LayerMasks.MASK_GroundMask_Raft.value
                | LayerMasks.MASK_GroundMask.value
                | LayerMasks.MASK_BuildQuad.value
                | LayerMasks.MASK_Block.value
                | LayerMasks.MASK_RaycastInteractable.value
                | (1 << 0);
            RaycastHit[] hits = Physics.RaycastAll(ray, MaxRaycastRange, mask, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, CompareHitDist);

            bool hasSurfaceHit = false;
            RaycastHit firstSurfaceHit = default(RaycastHit);
            float firstSurfaceDist = MaxRaycastRange;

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

                // 仅接受实体碰撞箱与原版 BuildQuad 甲板建造面，跳过机器外扩的交互触发盒（防止瞄甲板时被触发盒劫持）
                bool isBuildQuad = col.GetComponent<BlockQuad>() != null
                    || ((LayerMasks.MASK_BuildQuad.value & (1 << col.gameObject.layer)) != 0);
                if (col.isTrigger && !isBuildQuad) continue;

                hasSurfaceHit = true;
                firstSurfaceHit = hits[i];
                firstSurfaceDist = hits[i].distance;
                break;
            }

            // 2. 高精度吸附至准星正对且未被遮挡、未被占用的工业机器端口（半径收紧至 0.24m，且不能穿透前方甲板/墙体）
            AutomationPortNode bestPort = FindBestPortAlongRay(ray, selectingStart, firstSurfaceDist, hasSurfaceHit);
            if (bestPort != null)
            {
                FillMachinePortSpec(bestPort, selectingStart, pivot, out spec, out label);
                return true;
            }

            // 3. 吸附至已有连续传送带的未接力开放端点（同样受前景深度遮挡与紧致半径约束）
            ConveyorBeltSpan bestChainSpan = FindBestSpanEndpointAlongRay(ray, selectingStart, firstSurfaceDist, hasSurfaceHit);
            if (bestChainSpan != null)
            {
                spec.Kind = ConveyorAnchorKind.DeckPoint;
                spec.RaftLocalPos = selectingStart ? bestChainSpan.EndRaftLocalPos : bestChainSpan.StartRaftLocalPos;
                spec.RaftLocalDir = selectingStart ? bestChainSpan.EndRaftLocalDir : bestChainSpan.StartRaftLocalDir;
                label = string.Empty;
                return true;
            }

            if (!hasSurfaceHit)
            {
                return false;
            }

            Collider surfaceCol = firstSurfaceHit.collider;
            Storage_Small storage = surfaceCol.GetComponentInParent<Storage_Small>();
            if (storage != null)
            {
                Vector3 stLocal = pivot.InverseTransformPoint(storage.transform.position);
                Vector3 hitLocal = pivot.InverseTransformPoint(firstSurfaceHit.point);
                Vector3 faceDir = hitLocal - stLocal;
                faceDir.y = 0f;
                if (faceDir.sqrMagnitude < 0.01f)
                {
                    faceDir = pivot.InverseTransformDirection(-cam.transform.forward);
                    faceDir.y = 0f;
                }
                Vector3 cardinal = SnapToCardinal(faceDir.normalized);

                // 若该箱子这一侧面已安装工业漏斗：未占用时吸附到漏斗端口；已连接则拒绝重复连接，避免绕开漏斗或双连
                StorageHopperNode attachedHopper = ConveyorNetworkManager.FindHopperOnStorageSide(storage, cardinal);
                if (attachedHopper != null)
                {
                    if (attachedHopper.IoPort != null
                        && attachedHopper.IoPort.IsActive
                        && !ConveyorNetworkManager.IsPortOccupied(attachedHopper.IoPort))
                    {
                        FillMachinePortSpec(attachedHopper.IoPort, selectingStart, pivot, out spec, out label);
                        label = string.Empty;
                        return true;
                    }
                    return false;
                }

                spec.Kind = ConveyorAnchorKind.VanillaStorage;
                spec.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(storage.transform);
                spec.PortTag = selectingStart ? "storage_out" : "storage_in";
                spec.RaftLocalPos = new Vector3(
                    stLocal.x + cardinal.x * 0.48f,
                    stLocal.y + IndustrialItemVisuals.StandardConveyorSurfaceY,
                    stLocal.z + cardinal.z * 0.48f);
                spec.RaftLocalDir = selectingStart ? cardinal : -cardinal;
                label = string.Empty;
                return true;
            }

            // 4. 若直接命中了工业机器实体：仅吸附至该机器未占用的兼容端口；若无可用端口则不把机器顶面当成甲板铺带
            if (IsMachineEntityCollider(surfaceCol))
            {
                AutomationPortNode ownerPort = FindPortOnColliderOwner(surfaceCol, selectingStart, firstSurfaceHit.point);
                if (ownerPort != null)
                {
                    FillMachinePortSpec(ownerPort, selectingStart, pivot, out spec, out label);
                    return true;
                }
                return false;
            }

            // 5. 用木筏自身上法线 pivot.up 判定朝上甲板面，避免海浪晃动导致法线误判
            if (Vector3.Dot(firstSurfaceHit.normal, pivot.up) < 0.55f)
            {
                return false;
            }

            // 自由甲板点：按 0.75m 半格吸附，承载面抬高至标准 0.65m
            Vector3 hitLocalDeck = pivot.InverseTransformPoint(firstSurfaceHit.point);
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
            label = string.Empty;
            return true;
        }

        private static void FillMachinePortSpec(
            AutomationPortNode port,
            bool selectingStart,
            Transform pivot,
            out ConveyorAnchorSpec spec,
            out string label)
        {
            spec = default(ConveyorAnchorSpec);
            spec.Kind = ConveyorAnchorKind.MachinePort;
            spec.BlockObjectIndex = MachineStateRegistry.GetBlockObjectIndex(port.OwnerMachine.transform);
            spec.PortTag = port.portTag;
            spec.RaftLocalPos = pivot.InverseTransformPoint(port.WorldPosition);
            Vector3 outDirLocal = pivot.InverseTransformDirection(port.WorldOutwardDirection);
            outDirLocal.y = 0f;
            if (outDirLocal.sqrMagnitude < 0.001f) outDirLocal = Vector3.forward;
            outDirLocal.Normalize();
            // 起点流出方向 = 端口外法线；终点流入方向 = -端口外法线（笔直射入机器接口！）
            spec.RaftLocalDir = selectingStart ? outDirLocal : -outDirLocal;
            label = string.Format("{0}·{1}", ConveyorNetworkManager.ResolvePortOwnerDisplayName(port.OwnerMachine), string.Empty);
        }

        private static bool IsMachineEntityCollider(Collider col)
        {
            if (col == null) return false;
            if (col.GetComponentInParent<StorageHopperNode>() != null) return true;
            if (col.GetComponentInParent<ConveyorSplitterNode>() != null) return true;
            if (col.GetComponentInParent<IStatefulMachine>() != null) return true;
            if (col.GetComponentInParent<AutomationPortNode>() != null) return true;

            // 严禁在 Block == null 时回退到 col.transform（木筏合并甲板碰撞体挂在 lockedPivot 上，否则会扫遍整条木筏的所有机器！）
            Block blk = col.GetComponentInParent<Block>();
            if (blk == null) return false;
            return blk.transform.GetComponentInChildren<AutomationPortNode>(false) != null;
        }

        private static AutomationPortNode FindBestPortAlongRay(
            Ray ray,
            bool wantOutput,
            float maxSurfaceDist,
            bool hasSurfaceHit)
        {
            List<AutomationPortNode> ports = LogisticsManager.GetPortsSnapshot();
            if (ports == null || ports.Count == 0) return null;

            AutomationPortNode best = null;
            float bestScore = float.MaxValue;
            float maxAllowedProj = hasSurfaceHit ? Mathf.Min(MaxRaycastRange, maxSurfaceDist + SnapDepthOcclusionMargin) : MaxRaycastRange;

            for (int i = 0; i < ports.Count; i++)
            {
                AutomationPortNode p = ports[i];
                if (p == null || !p.IsActive || p.OwnerMachine == null) continue;
                if (p.OwnerMachine is ConveyorBeltSpan) continue;
                if (p.medium != AutomationTransportMedium.SolidBelt) continue;
                if (wantOutput && !p.ProvidesOutput) continue;
                if (!wantOutput && !p.AcceptsInput) continue;
                if (ConveyorNetworkManager.IsPortOccupied(p)) continue;

                Vector3 toPort = p.WorldPosition - ray.origin;
                float proj = Vector3.Dot(toPort, ray.direction);
                if (proj < 0.3f || proj > maxAllowedProj) continue;

                Vector3 closestOnRay = ray.origin + ray.direction * proj;
                float perpDist = Vector3.Distance(closestOnRay, p.WorldPosition);
                if (perpDist > MaxPortRayPerpDist) continue;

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
                    IStatefulMachine stateful = col.GetComponentInParent<IStatefulMachine>();
                    if (stateful != null)
                    {
                        searchRoot = stateful.MachineTransform;
                    }
                }
            }
            if (searchRoot == null || searchRoot == RaftGameFacade.RaftLockedPivot) return null;

            AutomationPortNode[] ports = searchRoot.GetComponentsInChildren<AutomationPortNode>(false);
            if (ports == null || ports.Length == 0) return null;

            AutomationPortNode best = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < ports.Length; i++)
            {
                AutomationPortNode p = ports[i];
                if (p == null || !p.IsActive || p.OwnerMachine == null) continue;
                if (p.OwnerMachine is ConveyorBeltSpan) continue;
                if (p.medium != AutomationTransportMedium.SolidBelt) continue;
                if (wantOutput && !p.ProvidesOutput) continue;
                if (!wantOutput && !p.AcceptsInput) continue;
                if (ConveyorNetworkManager.IsPortOccupied(p)) continue;

                float dsq = (hitPoint - p.WorldPosition).sqrMagnitude;
                if (dsq < bestDistSq)
                {
                    bestDistSq = dsq;
                    best = p;
                }
            }
            return best;
        }

        private static ConveyorBeltSpan FindBestSpanEndpointAlongRay(
            Ray ray,
            bool selectingStart,
            float maxSurfaceDist,
            bool hasSurfaceHit)
        {
            Transform pivot = RaftGameFacade.RaftLockedPivot;
            if (pivot == null) return null;
            List<ConveyorBeltSpan> spans = ConveyorNetworkManager.GetSpansSnapshot();

            ConveyorBeltSpan best = null;
            float bestPerp = MaxEndpointRayPerpDist;
            float maxAllowedProj = hasSurfaceHit ? Mathf.Min(MaxRaycastRange, maxSurfaceDist + SnapDepthOcclusionMargin) : MaxRaycastRange;

            for (int i = 0; i < spans.Count; i++)
            {
                ConveyorBeltSpan sp = spans[i];
                if (sp == null) continue;
                ConveyorAnchorSpec epSpec = selectingStart ? sp.EndSpec : sp.StartSpec;
                if (epSpec.Kind != ConveyorAnchorKind.DeckPoint) continue;
                if (ConveyorNetworkManager.IsSpanEndpointChained(sp, selectingStart)) continue;

                Vector3 worldPt = pivot.TransformPoint(epSpec.RaftLocalPos);
                float proj = Vector3.Dot(worldPt - ray.origin, ray.direction);
                if (proj < 0.3f || proj > maxAllowedProj) continue;

                float perp = Vector3.Distance(ray.origin + ray.direction * proj, worldPt);
                if (perp < bestPerp)
                {
                    bestPerp = perp;
                    best = sp;
                }
            }
            return best;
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

}
}
