using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace SplitScreenTimeAttack;

// Ported from Optikist's HierarchyPatches — matches Zeepkist's CustomLOD.GetKidsRecursive(GameObject).
[HarmonyPatch(typeof(CustomLOD), "GetKidsRecursive")]
internal static class Patch_CustomLOD_GetKidsRecursive
{
    private static bool Prefix(GameObject root, ref List<GameObject> __result)
    {
        if (!Plugin.PerformanceEnabled.Value || root == null)
            return true;

        var result = new List<GameObject> { root };
        AppendChildren(root.transform, result);
        __result = result;
        return false;
    }

    private static void AppendChildren(Transform parent, List<GameObject> result)
    {
        int count = parent.childCount;
        for (int i = 0; i < count; i++)
        {
            Transform child = parent.GetChild(i);
            GameObject item = child.gameObject;
            result.Add(item);
            if (child.childCount == 0) continue;
            // Match vanilla behavior: branching nodes appear before recursing into children.
            result.Add(item);
            AppendChildren(child, result);
        }
    }
}
