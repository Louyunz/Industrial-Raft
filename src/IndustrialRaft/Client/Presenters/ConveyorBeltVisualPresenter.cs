using System.Collections.Generic;
using IndustrialRaft.Machines;
using IndustrialRaft.Systems.Logistics;
using IndustrialRaft.Utils;
using UnityEngine;

namespace IndustrialRaft.Client.Presenters
{
    /// <summary>
    /// 连续自动化传送带的客户端表现组件：
    /// 负责样条网格构建（ConveyorSplineMeshBuilder）、甲板支撑门架、3 档共享皮带材质切换与 3D 物料子物体池逐帧同步。
    /// 仅在客户端（ListenHost / ClientOnly）挂载，ServerOnly 下零网格、零材质纹理生成、零 3D 物料 Transform 更新。
    /// </summary>
    public sealed class ConveyorBeltVisualPresenter : MonoBehaviour, IClientPresenter
    {
        private ConveyorBeltSpan _span;
        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private readonly List<MeshRenderer> _itemVisualPool = new List<MeshRenderer>(20);
        private bool _initialized;

        public void Bind(ConveyorBeltSpan span)
        {
            if (span == null || _initialized)
            {
                return;
            }
            _span = span;
            _initialized = true;

            BuildVisualGeometry();
            RefreshTrackMaterial();
            SyncItemVisuals();
        }

        public void RefreshImmediate()
        {
            if (!_initialized || _span == null)
            {
                return;
            }
            RefreshTrackMaterial();
            SyncItemVisuals();
        }

        public void RefreshTrackMaterial()
        {
            if (!_initialized || _span == null || _meshRenderer == null)
            {
                return;
            }

            int tier = _span.IsPaused ? 0 : (_span.SpeedTier >= 2 ? 2 : 1);
            Material[] mats = _meshRenderer.sharedMaterials;
            if (mats != null && mats.Length >= 1)
            {
                mats[0] = ConveyorNetworkManager.GetSharedTrackMaterial(tier);
                _meshRenderer.sharedMaterials = mats;
            }
        }

        public void SyncItemVisuals()
        {
            if (!_initialized || _span == null)
            {
                return;
            }

            ConveyorLane lane = _span.Lane;
            ConveyorPathResult path = _span.Path;
            int count = lane != null ? lane.Count : 0;

            while (_itemVisualPool.Count < count)
            {
                MeshRenderer mr = IndustrialItemVisuals.CreateSlotVisual(
                    "SpanItem_" + _itemVisualPool.Count,
                    transform,
                    Vector3.zero,
                    Quaternion.identity,
                    1.0f);
                _itemVisualPool.Add(mr);
            }

            for (int i = 0; i < _itemVisualPool.Count; i++)
            {
                MeshRenderer mr = _itemVisualPool[i];
                if (mr == null)
                {
                    continue;
                }
                if (i < count && path != null && lane != null)
                {
                    ConveyorBeltItem entry = lane.GetItem(i);
                    Vec3f pos, tan;
                    path.EvaluateAtDistance(entry.DistanceMeters, out pos, out tan);
                    mr.transform.localPosition = new Vector3(pos.X, pos.Y, pos.Z);
                    Vector3 tVec = new Vector3(tan.X, tan.Y, tan.Z);
                    if (tVec.sqrMagnitude > 0.001f)
                    {
                        mr.transform.localRotation = Quaternion.LookRotation(tVec.normalized, Vector3.up);
                    }
                    IndustrialItemVisuals.ApplyItemToSlot(mr, entry.ItemIndex, 0f);
                }
                else
                {
                    IndustrialItemVisuals.ApplyItemToSlot(mr, 0, 0f);
                }
            }
        }

        private void BuildVisualGeometry()
        {
            ConveyorPathResult path = _span.Path;
            ConveyorAnchorSpec startSpec = _span.StartSpec;
            ConveyorAnchorSpec endSpec = _span.EndSpec;

            ConveyorSplineMeshBuilder.EnsureMaterials();

            GameObject meshObj = new GameObject("SplineMesh");
            meshObj.transform.SetParent(transform, false);
            _meshFilter = meshObj.AddComponent<MeshFilter>();
            _meshFilter.sharedMesh = ConveyorSplineMeshBuilder.BuildSplineMesh(path);
            _meshRenderer = meshObj.AddComponent<MeshRenderer>();
            _meshRenderer.sharedMaterials = new Material[]
            {
                ConveyorNetworkManager.GetSharedTrackMaterial(1),
                ConveyorSplineMeshBuilder.SteelMaterial,
                ConveyorSplineMeshBuilder.TealMaterial
            };

            // 沿路径每 ~2.2m 自动生成开档式 H 型甲板支撑门架（中心完全留空，绝不与电线冲突）
            if (path != null && path.Samples.Count >= 2)
            {
                float floorY = Mathf.Min(startSpec.RaftLocalPos.y, endSpec.RaftLocalPos.y) - IndustrialItemVisuals.StandardConveyorSurfaceY;
                if (Mathf.Abs(floorY) < 0.25f) floorY = 0f;

                float total = path.TotalLength;
                // 自由甲板端点处放置端柱
                if (startSpec.Kind == ConveyorAnchorKind.DeckPoint)
                {
                    Vec3f p, t;
                    path.EvaluateAtDistance(0.10f, out p, out t);
                    ConveyorSplineMeshBuilder.BuildSupportStanchion(transform, new Vector3(p.X, p.Y, p.Z), new Vector3(t.X, t.Y, t.Z), floorY);
                }
                if (endSpec.Kind == ConveyorAnchorKind.DeckPoint)
                {
                    Vec3f p, t;
                    path.EvaluateAtDistance(Mathf.Max(0.10f, total - 0.10f), out p, out t);
                    ConveyorSplineMeshBuilder.BuildSupportStanchion(transform, new Vector3(p.X, p.Y, p.Z), new Vector3(t.X, t.Y, t.Z), floorY);
                }

                // 中间均匀支撑柱（距离两端 >= 0.75m，避开机体）
                float spanInterior = total - 1.50f;
                if (spanInterior > 0.30f)
                {
                    int stanchionCount = Mathf.Max(1, Mathf.RoundToInt(spanInterior / 2.25f));
                    for (int k = 1; k <= stanchionCount; k++)
                    {
                        float d = 0.75f + spanInterior * (k / (float)(stanchionCount + 1));
                        Vec3f p, t;
                        path.EvaluateAtDistance(d, out p, out t);
                        ConveyorSplineMeshBuilder.BuildSupportStanchion(transform, new Vector3(p.X, p.Y, p.Z), new Vector3(t.X, t.Y, t.Z), floorY);
                    }
                }
            }
        }

        private void OnDestroy()
        {
            if (_meshFilter != null && _meshFilter.sharedMesh != null)
            {
                Destroy(_meshFilter.sharedMesh);
            }
            _itemVisualPool.Clear();
        }
    }
}
