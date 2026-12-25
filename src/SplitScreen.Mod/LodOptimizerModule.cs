using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using ZeepkistClient;

namespace SplitScreenTimeAttack;

internal static class LodOptimizerModule
{
    private sealed class LodCache
    {
        public bool Initialized;
        public int LastShadowMode = -1;
        public int LastMeshCount = -1;
        public int LastLodTier = -1;
        public float LastLodSize = 1f;
        public float LastSingleSide = -1f;
        public float LastOffDist = -1f;
        public bool LastDontDouble;
        public bool LastAlwaysDouble;
        public bool LastLegacyScale;
        public int LastVerifiedFrame;
        public Transform CachedTransform;
    }

    private sealed class ManagerCache
    {
        public readonly List<Vector3> Viewers = new(8);
        public int Cursor;
        public bool FirstPass = true;
    }

    private const int MaxPerFrame = 201;
    private const double FrameBudgetMs = 1.0;
    private const int VerifyIntervalFrames = 30;
    internal static long TotalProcessed;
    internal static long TotalMeshUpdates;
    internal static long TotalShadowUpdates; // re-verify shadow mode every ~0.5s just in case

    private static readonly ConditionalWeakTable<CustomLOD, LodCache> LodCaches = new();
    private static readonly ConditionalWeakTable<LODManager, ManagerCache> MgrCaches = new();

    private static readonly FieldInfo SceneLodsField = AccessTools.Field(typeof(LODManager), "SceneLODs");
    private static readonly FieldInfo PlayerMgrField = AccessTools.Field(typeof(LODManager), "PlayerManager");
    private static readonly FieldInfo CurrentLodField = AccessTools.Field(typeof(LODManager), "CurrentLOD");
    private static readonly FieldInfo IterationsField = AccessTools.Field(typeof(LODManager), "iterations");
    private static readonly FieldInfo FirstTimeField = AccessTools.Field(typeof(LODManager), "firstTime");

    private static void CollectViewers(GameMaster master, List<Vector3> viewers)
    {
        viewers.Clear();
        if (master.isPhotoMode && master.flyingCamera != null)
        {
            viewers.Add(master.flyingCamera.GetCameraPosition());
            return;
        }

        var cars = master.carSetups;
        bool checkOnlineState = ZeepkistNetwork.IsConnected && ZeepkistNetwork.CurrentLobby != null && ZeepkistNetwork.CurrentLobby.GameState != 2;
        bool useCamOnDead = !ZeepkistNetwork.IsConnected || checkOnlineState;

        for (int i = 0; i < cars.Count; i++)
        {
            SetupCar car = cars[i];
            if (car == null) continue;
            if (car.cc != null && car.cc.GetDead() && useCamOnDead && car.theCamera != null)
                viewers.Add(car.theCamera.transform.position);
            else
                viewers.Add(car.transform.position);
        }
    }

    private static float ComputeFastDistance(CustomLOD lod, LodCache cache, List<Vector3> viewers, bool legacyScale)
    {
        if (cache.CachedTransform == null)
            cache.CachedTransform = lod.GetTransform();

        if (!cache.Initialized || cache.LastLegacyScale != legacyScale)
        {
            float scale = 0f;
            if (cache.CachedTransform != null)
            {
                Vector3 ls = cache.CachedTransform.localScale;
                float ax = ls.x < 0f ? -ls.x : ls.x;
                float ay = ls.y < 0f ? -ls.y : ls.y;
                float az = ls.z < 0f ? -ls.z : ls.z;
                scale = ax > ay ? ax : ay;
                if (az > scale) scale = az;
            }
            if (legacyScale && scale > 1f) scale = 1f;
            if (scale < 0.01f) scale = 0.01f;
            cache.LastLodSize = scale;
            cache.LastLegacyScale = legacyScale;
        }

        Bounds b = lod.boundingbox;
        Vector3 min = b.min;
        Vector3 max = b.max;
        float bestSqr = float.MaxValue;
        int vCount = viewers.Count;

        for (int i = 0; i < vCount; i++)
        {
            Vector3 p = viewers[i];
            // Inline AABB closest-point distance (zero Unity native calls, zero sqrt inside loop)
            float cx = p.x < min.x ? min.x : (p.x > max.x ? max.x : p.x);
            float cy = p.y < min.y ? min.y : (p.y > max.y ? max.y : p.y);
            float cz = p.z < min.z ? min.z : (p.z > max.z ? max.z : p.z);
            float dx = p.x - cx;
            float dy = p.y - cy;
            float dz = p.z - cz;
            float d2 = dx * dx + dy * dy + dz * dz;
            if (d2 == 0f)
            {
                bestSqr = 0f;
                break;
            }
            if (d2 < bestSqr) bestSqr = d2;
        }

        if (bestSqr == float.MaxValue) return float.MaxValue;
        float dist = bestSqr == 0f ? 0f : (Mathf.Sqrt(bestSqr) / cache.LastLodSize);
        if (lod.dynamic) dist *= 2f;
        return dist;
    }

    private static int ComputeLodTier(float dist, BaseGameSettingsScriptableObject s)
    {
        if (dist < s.graphics_LOD1_distance || dist < 20f) return 0;
        if (dist < s.graphics_LOD2_distance) return 1;
        if (dist < s.graphics_LOD3_distance) return 2;
        return 3;
    }

    private static int ComputeShadowMode(float dist, BaseGameSettingsScriptableObject s, bool dontDouble, bool alwaysDouble)
    {
        if (dist < s.shadow_single_side_distance) return dontDouble ? 1 : 2;
        if (dist < s.shadow_off_distance) return alwaysDouble ? 2 : 1;
        return 0;
    }

    private static void ApplyLodMesh(CustomLOD lod, int tier)
    {
        if (lod.currentLOD == tier) return;
        lod.currentLOD = tier;
        var meshes = lod.meshes;
        for (int m = 0; m < meshes.Count; m++)
        {
            CustomLODObject obj = meshes[m];
            if (obj == null || obj.IsMeshRendererNull() || obj.filter == null) continue;
            Mesh target = tier switch
            {
                0 => obj.LOD_0,
                1 => obj.LOD_1,
                2 => obj.LOD_2,
                _ => obj.LOD_3
            };
            obj.filter.sharedMesh = target;
        }
    }

    private static void ApplyLodShadows(CustomLOD lod, int mode)
    {
        ShadowCastingMode target = (ShadowCastingMode)mode;
        var meshes = lod.meshes;
        for (int m = 0; m < meshes.Count; m++)
        {
            CustomLODObject obj = meshes[m];
            if (obj == null || obj.IsMeshRendererNull()) continue;
            if (obj.renderer.shadowCastingMode != target)
                obj.renderer.shadowCastingMode = target;
        }
    }

    public static bool RunOptimizedUpdate(LODManager mgr)
    {
        if (!Plugin.PerformanceEnabled.Value)
            return true;

        PlayerManager pm = (PlayerMgrField?.GetValue(mgr) as PlayerManager) ?? PlayerManager.Instance;
        if (pm == null || pm.currentMaster == null || !pm.currentMaster.everythingLoaded)
            return false;

        var sceneLods = SceneLodsField?.GetValue(mgr) as List<CustomLOD>;
        if (sceneLods == null || sceneLods.Count == 0)
            return false;

        var mCache = MgrCaches.GetOrCreateValue(mgr);
        var settings = pm.instellingen.Settings;
        bool legacyScale = settings.LOD_use_legacy;
        bool firstTime = FirstTimeField != null && (bool)FirstTimeField.GetValue(mgr);
        int cursor = CurrentLodField != null ? (int)CurrentLodField.GetValue(mgr) : mCache.Cursor;
        if (cursor < 0 || cursor >= sceneLods.Count) cursor = 0;

        // Read all viewer positions ONCE per frame (instead of 201 * players times!)
        CollectViewers(pm.currentMaster, mCache.Viewers);
        var viewers = mCache.Viewers;
        if (viewers.Count == 0) return false;

        int frame = Time.frameCount;
        float singleSide = settings.shadow_single_side_distance;
        float offDist = settings.shadow_off_distance;
        int processed = 0;
        long startTicks = Stopwatch.GetTimestamp();
        int count = sceneLods.Count;

        for (int i = cursor; i < count; i++)
        {
            CustomLOD lod = sceneLods[i];
            if (lod != null)
            {
                LodCache cache = LodCaches.GetOrCreateValue(lod);
                if (!cache.Initialized)
                {
                    // Older Zeepkist builds (e.g. v2025.02.18) have no CustomLOD.GiveLODManager method or field.
                }

                float dist = ComputeFastDistance(lod, cache, viewers, legacyScale);

                // Mesh LOD: skip touching filters when the tier hasn't changed!
                if (!lod.onlyDoShadows)
                {
                    int tier = ComputeLodTier(dist, settings);
                    if (!cache.Initialized || cache.LastLodTier != tier || lod.currentLOD != tier)
                    {
                        ApplyLodMesh(lod, tier);
                        TotalMeshUpdates++;
                        cache.LastLodTier = tier;
                    }
                }

                // Shadows: skip the entire foreach/C++ getter loop when mode hasn't changed!
                int mode = ComputeShadowMode(dist, settings, lod.dontDoubleShadow, lod.alwaysDoubleShadow);
                bool shadowDirty = !cache.Initialized
                    || cache.LastShadowMode != mode
                    || cache.LastMeshCount != lod.meshes.Count
                    || cache.LastSingleSide != singleSide
                    || cache.LastOffDist != offDist
                    || cache.LastDontDouble != lod.dontDoubleShadow
                    || cache.LastAlwaysDouble != lod.alwaysDoubleShadow
                    || (frame - cache.LastVerifiedFrame) >= VerifyIntervalFrames;

                if (shadowDirty)
                {
                    ApplyLodShadows(lod, mode);
                    TotalShadowUpdates++;
                    cache.LastShadowMode = mode;
                    cache.LastMeshCount = lod.meshes.Count;
                    cache.LastSingleSide = singleSide;
                    cache.LastOffDist = offDist;
                    cache.LastDontDouble = lod.dontDoubleShadow;
                    cache.LastAlwaysDouble = lod.alwaysDoubleShadow;
                    cache.LastVerifiedFrame = frame;
                }

                cache.Initialized = true;
            }

            processed++;
            TotalProcessed++;
            if (!firstTime && (processed >= MaxPerFrame ||
                (Stopwatch.GetTimestamp() - startTicks) * 1000.0 / Stopwatch.Frequency >= FrameBudgetMs))
            {
                int next = i + 1;
                if (next >= count) next = 0;
                mCache.Cursor = next;
                CurrentLodField?.SetValue(mgr, next);
                return false;
            }
        }

        if (firstTime && pm.currentMaster.allowPausing)
        {
            FirstTimeField?.SetValue(mgr, false);
        }

        mCache.Cursor = 0;
        CurrentLodField?.SetValue(mgr, 0);
        IterationsField?.SetValue(mgr, 0);
        return false;
    }

    public static void InvalidateAll()
    {
        // ConditionalWeakTable has no Clear on net472; scene reload creates new CustomLOD instances automatically.
    }
}

[HarmonyPatch(typeof(LODManager), "Update")]
internal static class Patch_LODManager_Update_Opt
{
    // Run at High priority so our stopwatch profiler measures the real optimized duration
    [HarmonyPriority(Priority.Normal)]
    private static bool Prefix(LODManager __instance)
    {
        return LodOptimizerModule.RunOptimizedUpdate(__instance);
    }
}
