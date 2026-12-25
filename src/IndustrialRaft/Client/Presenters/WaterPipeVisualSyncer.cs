using System;
using System.Collections;
using System.Reflection;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Systems.Fluids;
using UnityEngine;

namespace IndustrialRaft.Client.Presenters
{
    /// <summary>
    /// 原版淡水管 6 向弯管视觉同步与 LateUpdate 守护组件（纯客户端表现层）：
    /// 1. 按需加载原版 64 项 SO_TileBitmaskAsset_Pipe_Water 弯管网格表；
    /// 2. 根据相邻工业设备入水口位掩码无缝替换原版 Placeable_Pipe_Water 网格与旋转，断开或拆除时自动恢复；
    /// 3. 通过独立 MonoBehaviour 承载 LateUpdate 守护，ServerOnly 模式下不挂载、不加载网格表、零 LateUpdate 开销。
    /// </summary>
    public sealed class WaterPipeVisualSyncer : MonoBehaviour, IClientPresenter
    {
        private const float MeshTableRetryIntervalSeconds = 5.0f;

        private struct WaterPipeMeshEntry
        {
            public Mesh Mesh;
            public Vector3 Euler;
            public bool Valid;
        }

        private static WaterPipeMeshEntry[] _pipeMeshTable;
        private static bool _pipeMeshTableLoaded;
        private static float _nextMeshTableRetryTime;

        private Block _trackedPipeBlock;
        private WaterInletConnectionStatus _lastStatus;
        private Block[] _extraTrackedPipeBlocks;
        private WaterInletConnectionStatus[] _extraLastStatuses;

        /// <summary>
        /// 仅在客户端角色挂载并返回同步组件；ServerOnly 下返回 null，实现零组件与零 LateUpdate 开销。
        /// </summary>
        public static WaterPipeVisualSyncer AttachIfClient(Component owner)
        {
            if (!RuntimeServices.HasClient || owner == null || owner.gameObject == null)
            {
                return null;
            }
            WaterPipeVisualSyncer syncer = owner.gameObject.GetComponent<WaterPipeVisualSyncer>();
            if (syncer == null)
            {
                syncer = owner.gameObject.AddComponent<WaterPipeVisualSyncer>();
            }
            return syncer;
        }

        public static void ClearStaticCache()
        {
            _pipeMeshTable = null;
            _pipeMeshTableLoaded = false;
            _nextMeshTableRetryTime = 0f;
        }

        public void ApplyStatus(WaterInletConnectionStatus status)
        {
            _lastStatus = status;
            ApplyPipeConnectionVisual(ref _trackedPipeBlock, transform, status);
        }

        /// <summary>
        /// 支持多接口设备（如双通工业储水罐 -Z / +Z）按槽位同步每条相邻原版水管的 6 向弯管视觉。
        /// slot == 0 等价于 ApplyStatus。
        /// </summary>
        public void ApplyStatusForPort(int slot, WaterInletConnectionStatus status)
        {
            if (slot <= 0)
            {
                ApplyStatus(status);
                return;
            }
            int idx = slot - 1;
            if (_extraTrackedPipeBlocks == null || _extraTrackedPipeBlocks.Length <= idx)
            {
                int newLen = idx + 1;
                Block[] newBlocks = new Block[newLen];
                WaterInletConnectionStatus[] newStatuses = new WaterInletConnectionStatus[newLen];
                if (_extraTrackedPipeBlocks != null)
                {
                    for (int i = 0; i < _extraTrackedPipeBlocks.Length; i++)
                    {
                        newBlocks[i] = _extraTrackedPipeBlocks[i];
                        newStatuses[i] = _extraLastStatuses[i];
                    }
                }
                _extraTrackedPipeBlocks = newBlocks;
                _extraLastStatuses = newStatuses;
            }

            _extraLastStatuses[idx] = status;
            ApplyPipeConnectionVisual(ref _extraTrackedPipeBlocks[idx], transform, status);
        }

        public void DisconnectAndRestore()
        {
            if (_trackedPipeBlock != null)
            {
                RestorePipeVisualOnDisconnect(_trackedPipeBlock, transform);
                _trackedPipeBlock = null;
            }
            _lastStatus = null;

            if (_extraTrackedPipeBlocks != null)
            {
                for (int i = 0; i < _extraTrackedPipeBlocks.Length; i++)
                {
                    if (_extraTrackedPipeBlocks[i] != null)
                    {
                        RestorePipeVisualOnDisconnect(_extraTrackedPipeBlocks[i], transform);
                        _extraTrackedPipeBlocks[i] = null;
                    }
                    if (_extraLastStatuses != null && i < _extraLastStatuses.Length)
                    {
                        _extraLastStatuses[i] = null;
                    }
                }
            }
        }

        public void RefreshImmediate()
        {
            if (_lastStatus != null && _lastStatus.IsPipeConnected)
            {
                EnsureConnectedPipeVisual(_lastStatus);
            }
            if (_extraLastStatuses != null)
            {
                for (int i = 0; i < _extraLastStatuses.Length; i++)
                {
                    if (_extraLastStatuses[i] != null && _extraLastStatuses[i].IsPipeConnected)
                    {
                        EnsureConnectedPipeVisual(_extraLastStatuses[i]);
                    }
                }
            }
        }

        private void LateUpdate()
        {
            if (_lastStatus != null && _lastStatus.IsPipeConnected)
            {
                EnsureConnectedPipeVisual(_lastStatus);
            }
            if (_extraLastStatuses != null)
            {
                for (int i = 0; i < _extraLastStatuses.Length; i++)
                {
                    if (_extraLastStatuses[i] != null && _extraLastStatuses[i].IsPipeConnected)
                    {
                        EnsureConnectedPipeVisual(_extraLastStatuses[i]);
                    }
                }
            }
        }

        private void OnDestroy()
        {
            DisconnectAndRestore();
        }

        internal static void PopulateTargetVisual(
            WaterInletConnectionStatus status,
            VanillaFluidSupplyAdapter.RaftWaterNetworkSnapshot snap,
            int entryPipeIndex,
            WaterSourcePort selfVisualPort,
            Vector3 flangeProbeWorld,
            Transform machineTransform)
        {
            if (!RuntimeServices.HasClient || status == null || snap == null)
            {
                return;
            }

            int visualMask = VanillaFluidSupplyAdapter.ComputePipeVisualMaskInSnapshot(
                snap,
                entryPipeIndex,
                true,
                selfVisualPort,
                flangeProbeWorld,
                machineTransform);

            WaterPipeMeshEntry meshEntry;
            if (TryGetWaterPipeMeshEntry(visualMask, out meshEntry))
            {
                status.TargetPipeMesh = meshEntry.Mesh;
                status.TargetPipeLocalEuler = meshEntry.Euler;
                status.HasTargetPipeVisual = true;
            }
        }

        public static void ApplyPipeConnectionVisual(
            ref Block trackedPipeBlock,
            Transform machineTransform,
            WaterInletConnectionStatus status)
        {
            if (!RuntimeServices.HasClient)
            {
                trackedPipeBlock = null;
                return;
            }

            bool connected = status != null && status.IsPipeConnected && status.ConnectedPipeBlock != null;
            if (trackedPipeBlock != null)
            {
                if (!connected || trackedPipeBlock != status.ConnectedPipeBlock)
                {
                    RestorePipeVisualOnDisconnect(trackedPipeBlock, machineTransform);
                    trackedPipeBlock = null;
                }
            }
            else if (!connected)
            {
                trackedPipeBlock = null;
            }

            if (connected)
            {
                trackedPipeBlock = status.ConnectedPipeBlock;
                if (status.HasTargetPipeVisual)
                {
                    ApplyVisualToPipeBlock(trackedPipeBlock, status.TargetPipeMesh, status.TargetPipeLocalEuler);
                }
            }
        }

        public static void EnsureConnectedPipeVisual(WaterInletConnectionStatus status)
        {
            if (!RuntimeServices.HasClient
                || status == null
                || !status.IsPipeConnected
                || !status.HasTargetPipeVisual
                || status.ConnectedPipeBlock == null)
            {
                return;
            }

            Transform modelTf;
            MeshFilter mf;
            if (!TryGetPipeModelVisual(status.ConnectedPipeBlock, out modelTf, out mf))
            {
                return;
            }

            if (mf.sharedMesh == status.TargetPipeMesh
                && Quaternion.Angle(modelTf.localRotation, Quaternion.Euler(status.TargetPipeLocalEuler)) <= 0.5f)
            {
                return;
            }

            Transform pivot = RaftGameFacade.GetShipPivot(status.ConnectedPipeBlock.transform);
            if (pivot != null)
            {
                VanillaFluidSupplyAdapter.InvalidateSnapshot();
                VanillaFluidSupplyAdapter.RaftWaterNetworkSnapshot snap = VanillaFluidSupplyAdapter.GetOrBuildSnapshot(pivot);
                int pipeIdx = VanillaFluidSupplyAdapter.FindPipeBlockIndex(snap, status.ConnectedPipeBlock);
                if (pipeIdx >= 0)
                {
                    bool hasExtra = false;
                    WaterSourcePort extraPort = default(WaterSourcePort);
                    Vector3 extraProbeWorld = Vector3.zero;
                    Transform extraTf = status.QueryMachineTransform;

                    if (extraTf != null && extraTf.gameObject != null && extraTf.gameObject.activeInHierarchy)
                    {
                        Vector3 anchorWorld = extraTf.TransformPoint(status.QueryAnchorTileLocalPos);
                        Vector3 anchorPivot = pivot.InverseTransformPoint(anchorWorld);
                        Vector3 outDirWorld = extraTf.TransformDirection(status.QueryOutwardDirLocal);
                        Vector3 outDirPivot = pivot.InverseTransformDirection(outDirWorld);
                        int outDirX;
                        int outDirZ;
                        if (WaterPipeNetworkSolver.QuantizeCardinalXZ(outDirPivot.x, outDirPivot.z, out outDirX, out outDirZ))
                        {
                            GridVec3 anchorSnapped = GridVec3.SnapToRaftPipeGrid(anchorPivot.x, anchorPivot.y, anchorPivot.z);
                            extraPort = new WaterSourcePort(-1, anchorSnapped, outDirX, outDirZ);
                            extraProbeWorld = extraTf.TransformPoint(status.QueryFlangeProbeLocalPos);
                            hasExtra = true;
                        }
                    }

                    int visualMask = VanillaFluidSupplyAdapter.ComputePipeVisualMaskInSnapshot(
                        snap,
                        pipeIdx,
                        hasExtra,
                        extraPort,
                        extraProbeWorld,
                        extraTf);

                    WaterPipeMeshEntry entry;
                    if (TryGetWaterPipeMeshEntry(visualMask, out entry))
                    {
                        status.TargetPipeMesh = entry.Mesh;
                        status.TargetPipeLocalEuler = entry.Euler;
                        status.HasTargetPipeVisual = true;
                    }
                }
            }

            if (status.TargetPipeMesh != null)
            {
                mf.sharedMesh = status.TargetPipeMesh;
                modelTf.localEulerAngles = status.TargetPipeLocalEuler;
            }
        }

        public static void RestorePipeVisualOnDisconnect(Block previousPipeBlock, Transform excludingMachine)
        {
            if (!RuntimeServices.HasClient || previousPipeBlock == null)
            {
                return;
            }

            Transform pivot = RaftGameFacade.GetShipPivot(previousPipeBlock.transform);
            if (pivot == null)
            {
                return;
            }

            VanillaFluidSupplyAdapter.InvalidateSnapshot();
            VanillaFluidSupplyAdapter.RaftWaterNetworkSnapshot snap = VanillaFluidSupplyAdapter.BuildSnapshot(pivot, excludingMachine);
            int pipeIdx = VanillaFluidSupplyAdapter.FindPipeBlockIndex(snap, previousPipeBlock);
            if (pipeIdx < 0)
            {
                return;
            }

            int visualMask = VanillaFluidSupplyAdapter.ComputePipeVisualMaskInSnapshot(
                snap,
                pipeIdx,
                false,
                default(WaterSourcePort),
                Vector3.zero,
                null);

            WaterPipeMeshEntry entry;
            if (TryGetWaterPipeMeshEntry(visualMask, out entry))
            {
                ApplyVisualToPipeBlock(previousPipeBlock, entry.Mesh, entry.Euler);
            }
        }

        private static void EnsurePipeMeshTableLoaded()
        {
            if (_pipeMeshTableLoaded && _pipeMeshTable != null)
            {
                return;
            }

            float now = Time.unscaledTime;
            if (_nextMeshTableRetryTime > 0f && now < _nextMeshTableRetryTime)
            {
                return;
            }

            UnityEngine.Object rawAsset = Resources.Load("TileBitmaskAssets/SO_TileBitmaskAsset_Pipe_Water");
            if (rawAsset == null)
            {
                UnityEngine.Object[] allAssets = Resources.FindObjectsOfTypeAll(typeof(ScriptableObject));
                if (allAssets != null)
                {
                    for (int i = 0; i < allAssets.Length; i++)
                    {
                        UnityEngine.Object candidate = allAssets[i];
                        if (candidate != null
                            && string.Equals(candidate.name, "SO_TileBitmaskAsset_Pipe_Water", StringComparison.Ordinal))
                        {
                            rawAsset = candidate;
                            break;
                        }
                    }
                }
            }

            if (rawAsset == null)
            {
                _nextMeshTableRetryTime = now + MeshTableRetryIntervalSeconds;
                return;
            }

            WaterPipeMeshEntry[] table = new WaterPipeMeshEntry[64];
            int validCount = 0;

            try
            {
                FieldInfo meshesField = GameReflection.TileBitmaskMeshes;
                FieldInfo idxField = GameReflection.TileBitmaskConnIndex;
                FieldInfo meshArrField = GameReflection.TileBitmaskConnMeshes;
                FieldInfo eulerField = GameReflection.TileBitmaskConnEuler;

                if (meshesField != null && idxField != null && meshArrField != null && eulerField != null)
                {
                    IList entries = meshesField.GetValue(rawAsset) as IList;
                    if (entries != null)
                    {
                        for (int i = 0; i < entries.Count; i++)
                        {
                            object elem = entries[i];
                            if (elem == null)
                            {
                                continue;
                            }

                            object idxObj = idxField.GetValue(elem);
                            if (!(idxObj is int))
                            {
                                continue;
                            }
                            int bitmaskIndex = (int)idxObj;
                            if (bitmaskIndex < 0 || bitmaskIndex >= 64)
                            {
                                continue;
                            }

                            Mesh chosenMesh = null;
                            object rawMeshesObj = meshArrField.GetValue(elem);
                            Mesh[] meshArr = rawMeshesObj as Mesh[];
                            if (meshArr != null)
                            {
                                for (int m = 0; m < meshArr.Length; m++)
                                {
                                    if (meshArr[m] != null)
                                    {
                                        chosenMesh = meshArr[m];
                                        break;
                                    }
                                }
                            }
                            else
                            {
                                IList meshList = rawMeshesObj as IList;
                                if (meshList != null)
                                {
                                    for (int m = 0; m < meshList.Count; m++)
                                    {
                                        Mesh candidateMesh = meshList[m] as Mesh;
                                        if (candidateMesh != null)
                                        {
                                            chosenMesh = candidateMesh;
                                            break;
                                        }
                                    }
                                }
                                else
                                {
                                    chosenMesh = rawMeshesObj as Mesh;
                                }
                            }

                            if (chosenMesh == null)
                            {
                                continue;
                            }

                            object eulerObj = eulerField.GetValue(elem);
                            Vector3 euler = (eulerObj is Vector3) ? (Vector3)eulerObj : Vector3.zero;

                            table[bitmaskIndex].Mesh = chosenMesh;
                            table[bitmaskIndex].Euler = euler;
                            table[bitmaskIndex].Valid = true;
                            validCount++;
                        }
                    }
                }
            }
            catch (Exception)
            {
                _nextMeshTableRetryTime = now + MeshTableRetryIntervalSeconds;
                return;
            }

            if (validCount > 0)
            {
                _pipeMeshTable = table;
                _pipeMeshTableLoaded = true;
                _nextMeshTableRetryTime = 0f;
            }
            else
            {
                _nextMeshTableRetryTime = now + MeshTableRetryIntervalSeconds;
            }
        }

        private static bool TryGetWaterPipeMeshEntry(int bitmask, out WaterPipeMeshEntry entry)
        {
            entry = default(WaterPipeMeshEntry);
            if (bitmask < 0 || bitmask >= 64)
            {
                return false;
            }

            EnsurePipeMeshTableLoaded();
            if (_pipeMeshTable == null)
            {
                return false;
            }

            entry = _pipeMeshTable[bitmask];
            return entry.Valid && entry.Mesh != null;
        }

        private static bool TryGetPipeModelVisual(Block pipeBlock, out Transform modelTf, out MeshFilter meshFilter)
        {
            modelTf = null;
            meshFilter = null;
            if (pipeBlock == null || pipeBlock.transform == null)
            {
                return false;
            }

            Transform directModel = pipeBlock.transform.Find("model");
            if (directModel != null)
            {
                MeshFilter directMf = directModel.GetComponent<MeshFilter>();
                if (directMf != null)
                {
                    modelTf = directModel;
                    meshFilter = directMf;
                    return true;
                }
            }

            MeshFilter fallbackMf = pipeBlock.GetComponentInChildren<MeshFilter>();
            if (fallbackMf != null)
            {
                modelTf = fallbackMf.transform;
                meshFilter = fallbackMf;
                return true;
            }

            return false;
        }

        private static void ApplyVisualToPipeBlock(Block pipeBlock, Mesh targetMesh, Vector3 targetEuler)
        {
            if (pipeBlock == null || targetMesh == null)
            {
                return;
            }

            Transform modelTf;
            MeshFilter mf;
            if (!TryGetPipeModelVisual(pipeBlock, out modelTf, out mf))
            {
                return;
            }

            mf.sharedMesh = targetMesh;
            modelTf.localEulerAngles = targetEuler;
        }
    }
}
