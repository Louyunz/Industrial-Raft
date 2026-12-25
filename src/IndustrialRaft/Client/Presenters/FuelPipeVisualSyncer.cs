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
    /// 原版燃油管（Placeable_Pipe_Fuel）6 向弯管视觉同步与 LateUpdate 守护组件（纯客户端表现层）：
    /// 1. 按需加载原版 64 项 SO_TileBitmaskAsset_Pipe_Fuel 弯管网格表；
    /// 2. 根据相邻工业涡轮机燃油入口位掩码无缝替换原版 Placeable_Pipe_Fuel 网格与旋转，断开或拆除时自动恢复；
    /// 3. ServerOnly 模式下不挂载、不加载网格表、零 LateUpdate 开销。
    /// </summary>
    public sealed class FuelPipeVisualSyncer : MonoBehaviour, IClientPresenter
    {
        private const float MeshTableRetryIntervalSeconds = 5.0f;

        private struct FuelPipeMeshEntry
        {
            public Mesh Mesh;
            public Vector3 Euler;
            public bool Valid;
        }

        private static FuelPipeMeshEntry[] _pipeMeshTable;
        private static bool _pipeMeshTableLoaded;
        private static float _nextMeshTableRetryTime;

        private Block _trackedPipeBlock;
        private FuelInletConnectionStatus _lastStatus;

        public static FuelPipeVisualSyncer AttachIfClient(Component owner)
        {
            if (!RuntimeServices.HasClient || owner == null || owner.gameObject == null)
            {
                return null;
            }
            FuelPipeVisualSyncer syncer = owner.gameObject.GetComponent<FuelPipeVisualSyncer>();
            if (syncer == null)
            {
                syncer = owner.gameObject.AddComponent<FuelPipeVisualSyncer>();
            }
            return syncer;
        }

        public static void ClearStaticCache()
        {
            _pipeMeshTable = null;
            _pipeMeshTableLoaded = false;
            _nextMeshTableRetryTime = 0f;
        }

        public void ApplyStatus(FuelInletConnectionStatus status)
        {
            _lastStatus = status;
            ApplyPipeConnectionVisual(ref _trackedPipeBlock, transform, status);
        }

        public void DisconnectAndRestore()
        {
            if (_trackedPipeBlock != null)
            {
                RestorePipeVisualOnDisconnect(_trackedPipeBlock, transform);
                _trackedPipeBlock = null;
            }
            _lastStatus = null;
        }

        public void RefreshImmediate()
        {
            if (_lastStatus != null && _lastStatus.IsPipeConnected)
            {
                EnsureConnectedPipeVisual(_lastStatus);
            }
        }

        private void LateUpdate()
        {
            if (_lastStatus != null && _lastStatus.IsPipeConnected)
            {
                EnsureConnectedPipeVisual(_lastStatus);
            }
        }

        private void OnDestroy()
        {
            DisconnectAndRestore();
        }

        internal static void PopulateTargetVisual(
            FuelInletConnectionStatus status,
            VanillaFuelSupplyAdapter.RaftFuelNetworkSnapshot snap,
            int entryPipeIndex,
            WaterSourcePort selfVisualPort,
            Vector3 flangeProbeWorld,
            Transform machineTransform)
        {
            if (!RuntimeServices.HasClient || status == null || snap == null)
            {
                return;
            }

            int visualMask = VanillaFuelSupplyAdapter.ComputePipeVisualMaskInSnapshot(
                snap,
                entryPipeIndex,
                true,
                selfVisualPort,
                flangeProbeWorld,
                machineTransform);

            FuelPipeMeshEntry meshEntry;
            if (TryGetFuelPipeMeshEntry(visualMask, out meshEntry))
            {
                status.TargetPipeMesh = meshEntry.Mesh;
                status.TargetPipeLocalEuler = meshEntry.Euler;
                status.HasTargetPipeVisual = true;
            }
        }

        public static void ApplyPipeConnectionVisual(
            ref Block trackedPipeBlock,
            Transform machineTransform,
            FuelInletConnectionStatus status)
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

        public static void EnsureConnectedPipeVisual(FuelInletConnectionStatus status)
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
                VanillaFuelSupplyAdapter.InvalidateSnapshot();
                VanillaFuelSupplyAdapter.RaftFuelNetworkSnapshot snap = VanillaFuelSupplyAdapter.GetOrBuildSnapshot(pivot);
                int pipeIdx = VanillaFuelSupplyAdapter.FindPipeBlockIndex(snap, status.ConnectedPipeBlock);
                if (pipeIdx >= 0 && status.QueryMachineTransform != null)
                {
                    Vector3 anchorWorld = status.QueryMachineTransform.TransformPoint(status.QueryAnchorTileLocalPos);
                    Vector3 outDirWorld = status.QueryMachineTransform.TransformDirection(status.QueryOutwardDirLocal);
                    Vector3 flangeProbeWorld = status.QueryMachineTransform.TransformPoint(status.QueryFlangeProbeLocalPos);
                    Vector3 anchorLocal = pivot.InverseTransformPoint(anchorWorld);
                    Vector3 outDirLocal = pivot.InverseTransformDirection(outDirWorld);
                    int ox, oz;
                    if (WaterPipeNetworkSolver.QuantizeCardinalXZ(outDirLocal.x, outDirLocal.z, out ox, out oz))
                    {
                        WaterSourcePort selfPort = new WaterSourcePort(
                            -1,
                            GridVec3.SnapToRaftPipeGrid(anchorLocal.x, anchorLocal.y, anchorLocal.z),
                            ox,
                            oz);
                        PopulateTargetVisual(status, snap, pipeIdx, selfPort, flangeProbeWorld, status.QueryMachineTransform);
                    }
                }
            }

            ApplyVisualToPipeBlock(status.ConnectedPipeBlock, status.TargetPipeMesh, status.TargetPipeLocalEuler);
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

            VanillaFuelSupplyAdapter.InvalidateSnapshot();
            VanillaFuelSupplyAdapter.RaftFuelNetworkSnapshot snap = VanillaFuelSupplyAdapter.BuildSnapshot(pivot, excludingMachine);
            int pipeIdx = VanillaFuelSupplyAdapter.FindPipeBlockIndex(snap, previousPipeBlock);
            if (pipeIdx < 0)
            {
                return;
            }

            int visualMask = VanillaFuelSupplyAdapter.ComputePipeVisualMaskInSnapshot(
                snap,
                pipeIdx,
                false,
                default(WaterSourcePort),
                Vector3.zero,
                null);

            FuelPipeMeshEntry entry;
            if (TryGetFuelPipeMeshEntry(visualMask, out entry))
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

            SO_TileBitmask rawAsset = null;
            SO_TileBitmask[] loadedAssets = Resources.LoadAll<SO_TileBitmask>("TileBitmaskAssets");
            if (loadedAssets != null)
            {
                for (int i = 0; i < loadedAssets.Length; i++)
                {
                    if (loadedAssets[i] != null && loadedAssets[i].bitmaskType == TileBitmaskType.Pipe)
                    {
                        rawAsset = loadedAssets[i];
                        break;
                    }
                }
            }
            if (rawAsset == null)
            {
                SO_TileBitmask[] allAssets = Resources.FindObjectsOfTypeAll<SO_TileBitmask>();
                if (allAssets != null)
                {
                    for (int i = 0; i < allAssets.Length; i++)
                    {
                        if (allAssets[i] != null && allAssets[i].bitmaskType == TileBitmaskType.Pipe)
                        {
                            rawAsset = allAssets[i];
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

            FuelPipeMeshEntry[] table = new FuelPipeMeshEntry[64];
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
                            if (elem == null) continue;

                            object idxObj = idxField.GetValue(elem);
                            if (!(idxObj is int)) continue;
                            int bitmaskIndex = (int)idxObj;
                            if (bitmaskIndex < 0 || bitmaskIndex >= 64) continue;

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

                            if (chosenMesh == null) continue;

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

        private static bool TryGetFuelPipeMeshEntry(int bitmask, out FuelPipeMeshEntry entry)
        {
            entry = default(FuelPipeMeshEntry);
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
