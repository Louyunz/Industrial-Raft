using System.Collections.Generic;
using HarmonyLib;
using IndustrialRaft.Compat;
using IndustrialRaft.Core;
using IndustrialRaft.Items;
using UnityEngine;
using UnityEngine.UI;

namespace IndustrialRaft.Patches
{
    /// <summary>
    /// 客户端建筑锤菜单（BuildMenu）注入补丁：
    /// 在木质屋顶（Block_Roof_Straight_Wood）子分类下幂等注入两扇斜甲板双开门按钮：
    /// 1. 斜甲板双开门（2 块屋顶高，IR_Block_SlopedRoofDoorTall）
    /// 2. 矮斜甲板双开门（1 块屋顶高，IR_Block_SlopedRoofDoor）
    /// </summary>
    [HarmonyPatch]
    public static class SlopedRoofDoorBuildMenuPatches
    {
        private static readonly string[] PreferredRoofAnchorNames = new string[]
        {
            "Block_Roof_Straight_Wood",
            "Block_Roof_Straight",
            "Block_Roof_Straight_Thatch"
        };

        [HarmonyPatch(typeof(BuildMenu), "Start")]
        [HarmonyPostfix]
        private static void BuildMenu_Start_Postfix(BuildMenu __instance)
        {
            TryInjectDoorButtons(__instance);
        }

        [HarmonyPatch(typeof(BuildMenu), "OnMenuOpen")]
        [HarmonyPostfix]
        private static void BuildMenu_OnMenuOpen_Postfix(BuildMenu __instance)
        {
            TryInjectDoorButtons(__instance);
        }

        private static void TryInjectDoorButtons(BuildMenu buildMenu)
        {
            if (buildMenu == null || GameReflection.BuildMenuBuildPanel == null || GameReflection.BuildMenuSelectBlockItem == null)
            {
                return;
            }

            CustomItemRegistry.EnsureRegistered();
            Item_Base tallDoorItem = CustomItemRegistry.SlopedRoofDoorTallItem;
            Item_Base shortDoorItem = CustomItemRegistry.SlopedRoofDoorItem;
            if (tallDoorItem == null && shortDoorItem == null)
            {
                return;
            }

            GameObject buildPanel = GameReflection.BuildMenuBuildPanel.GetValue(buildMenu) as GameObject;
            if (buildPanel == null)
            {
                return;
            }

            BuildMenuItem_SelectBlock[] allButtons = buildPanel.GetComponentsInChildren<BuildMenuItem_SelectBlock>(true);
            if (allButtons == null || allButtons.Length == 0)
            {
                return;
            }

            BuildMenuItem_SelectBlock anchorButton = FindRoofAnchorButton(allButtons);
            if (anchorButton == null)
            {
                return;
            }

            Transform parent = anchorButton.transform.parent;
            if (parent == null)
            {
                return;
            }

            // 收集同容器内已有按钮并执行幂等检查
            bool hasTall = false;
            bool hasShort = false;
            List<BuildMenuItem_SelectBlock> siblings = new List<BuildMenuItem_SelectBlock>();
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                BuildMenuItem_SelectBlock btn = child.GetComponent<BuildMenuItem_SelectBlock>();
                if (btn == null) continue;
                siblings.Add(btn);
                Item_Base item = GameReflection.BuildMenuSelectBlockItem.GetValue(btn) as Item_Base;
                if (item != null)
                {
                    if (tallDoorItem != null && item.UniqueIndex == tallDoorItem.UniqueIndex) hasTall = true;
                    if (shortDoorItem != null && item.UniqueIndex == shortDoorItem.UniqueIndex) hasShort = true;
                }
            }

            List<Item_Base> toInject = new List<Item_Base>();
            if (tallDoorItem != null && tallDoorItem.settings_buildable != null && tallDoorItem.settings_buildable.HasBuildablePrefabs && !hasTall)
            {
                toInject.Add(tallDoorItem);
            }
            if (shortDoorItem != null && shortDoorItem.settings_buildable != null && shortDoorItem.settings_buildable.HasBuildablePrefabs && !hasShort)
            {
                toInject.Add(shortDoorItem);
            }
            if (toInject.Count == 0)
            {
                return;
            }

            object subCategory = GameReflection.BuildMenuSelectBlockSubCategory != null
                ? GameReflection.BuildMenuSelectBlockSubCategory.GetValue(anchorButton)
                : null;

            LayoutGroup layoutGroup = parent.GetComponent<LayoutGroup>();
            Vector2 stepDelta = Vector2.zero;
            Vector2 endAnchorPos = Vector2.zero;
            if (layoutGroup == null)
            {
                ComputeManualButtonLayout(siblings, anchorButton, out stepDelta, out endAnchorPos);
            }

            for (int i = 0; i < toInject.Count; i++)
            {
                Item_Base targetItem = toInject[i];
                GameObject clonedObj = Object.Instantiate(anchorButton.gameObject, parent, false);
                clonedObj.name = "BuildBtn_" + targetItem.UniqueName;
                clonedObj.SetActive(true);

                BuildMenuItem_SelectBlock clonedBtn = clonedObj.GetComponent<BuildMenuItem_SelectBlock>();
                if (clonedBtn != null)
                {
                    GameReflection.BuildMenuSelectBlockItem.SetValue(clonedBtn, targetItem);
                    if (GameReflection.BuildMenuSelectBlockSubCategory != null && subCategory != null)
                    {
                        GameReflection.BuildMenuSelectBlockSubCategory.SetValue(clonedBtn, subCategory);
                    }
                    if (GameReflection.BuildMenuSelectBlockRefreshIcon != null)
                    {
                        GameReflection.BuildMenuSelectBlockRefreshIcon.Invoke(clonedBtn, null);
                    }
                    else if (GameReflection.BuildMenuSelectBlockIcon != null && targetItem.settings_Inventory != null)
                    {
                        Component iconComp = GameReflection.BuildMenuSelectBlockIcon.GetValue(clonedBtn) as Component;
                        if (iconComp != null)
                        {
                            System.Reflection.PropertyInfo spriteProp = iconComp.GetType().GetProperty("sprite");
                            if (spriteProp != null && spriteProp.CanWrite)
                            {
                                spriteProp.SetValue(iconComp, targetItem.settings_Inventory.Sprite, null);
                            }
                        }
                    }
                }

                if (layoutGroup == null)
                {
                    RectTransform clonedRt = clonedObj.GetComponent<RectTransform>();
                    if (clonedRt != null)
                    {
                        clonedRt.anchoredPosition = endAnchorPos + stepDelta * (i + 1);
                    }
                }
            }

            RectTransform parentRt = parent as RectTransform;
            if (layoutGroup != null)
            {
                if (parentRt != null)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(parentRt);
                }
            }
            else
            {
                ExpandBackgroundSiblingsIfNeeded(parent, stepDelta, toInject.Count);
            }

            ModLog.Info("[IndustrialRaft] Injected " + toInject.Count + " sloped roof door button(s) into BuildMenu.");
        }

        private static BuildMenuItem_SelectBlock FindRoofAnchorButton(BuildMenuItem_SelectBlock[] allButtons)
        {
            for (int p = 0; p < PreferredRoofAnchorNames.Length; p++)
            {
                string targetName = PreferredRoofAnchorNames[p];
                for (int i = 0; i < allButtons.Length; i++)
                {
                    BuildMenuItem_SelectBlock btn = allButtons[i];
                    if (btn == null) continue;
                    Item_Base item = GameReflection.BuildMenuSelectBlockItem.GetValue(btn) as Item_Base;
                    if (item != null && string.Equals(item.UniqueName, targetName, System.StringComparison.Ordinal))
                    {
                        return btn;
                    }
                }
            }
            return null;
        }

        private static void ComputeManualButtonLayout(
            List<BuildMenuItem_SelectBlock> siblings,
            BuildMenuItem_SelectBlock anchorButton,
            out Vector2 stepDelta,
            out Vector2 endAnchorPos)
        {
            RectTransform anchorRt = anchorButton.GetComponent<RectTransform>();
            float fallbackStepY = (anchorRt != null && anchorRt.sizeDelta.y > 1f) ? (anchorRt.sizeDelta.y + 8f) : 68f;
            stepDelta = new Vector2(0f, fallbackStepY);
            endAnchorPos = anchorRt != null ? anchorRt.anchoredPosition : Vector2.zero;

            if (siblings.Count >= 2)
            {
                List<Vector2> positions = new List<Vector2>(siblings.Count);
                float minX = float.MaxValue, maxX = float.MinValue;
                float minY = float.MaxValue, maxY = float.MinValue;
                for (int i = 0; i < siblings.Count; i++)
                {
                    RectTransform rt = siblings[i].GetComponent<RectTransform>();
                    if (rt == null) continue;
                    Vector2 ap = rt.anchoredPosition;
                    positions.Add(ap);
                    if (ap.x < minX) minX = ap.x;
                    if (ap.x > maxX) maxX = ap.x;
                    if (ap.y < minY) minY = ap.y;
                    if (ap.y > maxY) maxY = ap.y;
                }

                if (positions.Count >= 2)
                {
                    bool horizontal = (maxX - minX) > (maxY - minY);
                    positions.Sort(delegate (Vector2 a, Vector2 b)
                    {
                        return horizontal ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y);
                    });

                    Vector2 sum = Vector2.zero;
                    int count = 0;
                    for (int i = 1; i < positions.Count; i++)
                    {
                        Vector2 d = positions[i] - positions[i - 1];
                        if (d.sqrMagnitude > 4f)
                        {
                            sum += d;
                            count++;
                        }
                    }
                    if (count > 0)
                    {
                        Vector2 avg = sum / count;
                        if (horizontal)
                        {
                            stepDelta = new Vector2(Mathf.Abs(avg.x), 0f);
                            endAnchorPos = positions[positions.Count - 1];
                        }
                        else
                        {
                            stepDelta = new Vector2(0f, Mathf.Abs(avg.y));
                            endAnchorPos = positions[positions.Count - 1];
                        }
                    }
                }
            }
        }

        private static void ExpandBackgroundSiblingsIfNeeded(Transform parent, Vector2 stepDelta, int addedCount)
        {
            if (parent == null || addedCount <= 0)
            {
                return;
            }
            float addX = Mathf.Abs(stepDelta.x) * addedCount;
            float addY = Mathf.Abs(stepDelta.y) * addedCount;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.GetComponent<BuildMenuItem_SelectBlock>() != null) continue;
                Component bg = child.GetComponent("Image");
                RectTransform rt = child as RectTransform;
                if (bg != null && rt != null && rt.anchorMin == rt.anchorMax)
                {
                    rt.sizeDelta = new Vector2(rt.sizeDelta.x + addX, rt.sizeDelta.y + addY);
                    rt.anchoredPosition = new Vector2(
                        rt.anchoredPosition.x + stepDelta.x * addedCount * 0.5f,
                        rt.anchoredPosition.y + stepDelta.y * addedCount * 0.5f);
                }
            }
        }
    }
}
