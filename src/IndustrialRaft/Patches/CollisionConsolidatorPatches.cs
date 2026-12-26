using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace IndustrialRaft.Patches
{
    /// <summary>
    /// Guards vanilla BlockCollisionConsolidator against swap-and-pop mesh corruption:
    /// - RemoveBlock hardcodes removing exactly 8 vertices and 36 indices per SubMesh (1 BoxCollider).
    /// - Blocks with 0 or >1 blockColliders corrupt vertices/indices on removal, causing SetTriangles
    ///   out-of-bounds errors and permanent Physics.SyncTransforms() spam (~20 FPS lockup).
    /// </summary>
    internal static class CollisionConsolidatorPatches
    {
        private static readonly FieldInfo BlockToIndexField =
            AccessTools.Field(typeof(BlockCollisionConsolidator), "blockToIndex");

        private static readonly FieldInfo QueuedBlocksField =
            AccessTools.Field(typeof(BlockCollisionConsolidator), "queuedBlocks");

        private static readonly FieldInfo VerticesField =
            AccessTools.Field(typeof(BlockCollisionConsolidator), "vertices");

        private static readonly FieldInfo IndicesField =
            AccessTools.Field(typeof(BlockCollisionConsolidator), "indices");

        private static readonly FieldInfo MeshColliderField =
            AccessTools.Field(typeof(BlockCollisionConsolidator), "meshCollider");

        private static bool IsMeshValidForCollision(Mesh mesh)
        {
            return mesh != null
                && mesh.subMeshCount > 0
                && mesh.vertexCount >= 3
                && mesh.GetIndexCount(0) >= 3u;
        }

        private static void ClearInvalidColliderMesh(BlockCollisionConsolidator consolidator)
        {
            if (consolidator == null || MeshColliderField == null)
            {
                return;
            }

            MeshCollider mc = MeshColliderField.GetValue(consolidator) as MeshCollider;
            if (mc != null && mc.sharedMesh != null && !IsMeshValidForCollision(mc.sharedMesh))
            {
                Mesh bad = mc.sharedMesh;
                mc.sharedMesh = null;
                UnityEngine.Object.Destroy(bad);
            }
        }

        [HarmonyPatch(typeof(BlockCollisionConsolidator), "AddBlock")]
        [HarmonyPrefix]
        private static bool AddBlock_Prefix(BlockCollisionConsolidator __instance, Block block)
        {
            if (block == null
                || block.blockColliders == null
                || block.blockColliders.Length != 1
                || block.blockColliders[0] == null)
            {
                return false;
            }

            if (__instance != null)
            {
                if (BlockToIndexField != null)
                {
                    Dictionary<Block, int> blockToIndex = BlockToIndexField.GetValue(__instance) as Dictionary<Block, int>;
                    if (blockToIndex != null && blockToIndex.ContainsKey(block))
                    {
                        return false;
                    }
                }

                if (QueuedBlocksField != null)
                {
                    Dictionary<Block, BoxCollider[]> queuedBlocks = QueuedBlocksField.GetValue(__instance) as Dictionary<Block, BoxCollider[]>;
                    if (queuedBlocks != null && queuedBlocks.ContainsKey(block))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        [HarmonyPatch(typeof(BlockCollisionConsolidator), "RemoveBlock")]
        [HarmonyPrefix]
        private static void RemoveBlock_Prefix(BlockCollisionConsolidator __instance, Block removingBlock)
        {
            if (__instance == null || removingBlock == null || QueuedBlocksField == null)
            {
                return;
            }

            Dictionary<Block, BoxCollider[]> queuedBlocks = QueuedBlocksField.GetValue(__instance) as Dictionary<Block, BoxCollider[]>;
            if (queuedBlocks != null && queuedBlocks.ContainsKey(removingBlock))
            {
                queuedBlocks.Remove(removingBlock);
            }
        }

        [HarmonyPatch(typeof(BlockCollisionConsolidator), "Update")]
        [HarmonyPrefix]
        private static void Update_Prefix(BlockCollisionConsolidator __instance)
        {
            if (__instance == null)
            {
                return;
            }

            ClearInvalidColliderMesh(__instance);

            if (__instance.isDirty)
            {
                Dictionary<Block, BoxCollider[]> queuedBlocks = QueuedBlocksField != null
                    ? QueuedBlocksField.GetValue(__instance) as Dictionary<Block, BoxCollider[]>
                    : null;
                List<Vector3> vertices = VerticesField != null
                    ? VerticesField.GetValue(__instance) as List<Vector3>
                    : null;
                List<int> indices = IndicesField != null
                    ? IndicesField.GetValue(__instance) as List<int>
                    : null;

                bool noQueued = queuedBlocks == null || queuedBlocks.Count == 0;
                bool emptyMesh = vertices == null || vertices.Count < 3 || indices == null || indices.Count < 3;
                if (noQueued && emptyMesh)
                {
                    if (MeshColliderField != null)
                    {
                        MeshCollider mc = MeshColliderField.GetValue(__instance) as MeshCollider;
                        if (mc != null && mc.sharedMesh != null)
                        {
                            Mesh old = mc.sharedMesh;
                            mc.sharedMesh = null;
                            UnityEngine.Object.Destroy(old);
                        }
                    }
                    __instance.isDirty = false;
                }
            }
        }

        [HarmonyPatch(typeof(BlockCollisionConsolidator), "Update")]
        [HarmonyPostfix]
        private static void Update_Postfix(BlockCollisionConsolidator __instance)
        {
            if (__instance == null)
            {
                return;
            }

            ClearInvalidColliderMesh(__instance);
        }
    }
}
