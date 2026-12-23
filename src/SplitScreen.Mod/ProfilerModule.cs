using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using BepInEx;
using HarmonyLib;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SplitScreenTimeAttack;

internal static class ProfilerModule
{
    private const int RingSize = 300;
    private static readonly float[] FrameMsRing = new float[RingSize];
    private static int _ringIndex;
    private static int _ringCount;

    private static ProfilerRecorder _mainThread;
    private static ProfilerRecorder _gcAlloc;
    private static ProfilerRecorder _drawCalls;
    private static ProfilerRecorder _batches;
    private static ProfilerRecorder _triangles;
    private static ProfilerRecorder _setPass;
    private static ProfilerRecorder _gfxMem;
    private static bool _recordersStarted;

    private static double _lastMainMs;
    private static double _lastGcBytes;
    private static long _lastDrawCalls;
    private static long _lastBatches;
    private static long _lastTriangles;
    private static long _lastSetPass;
    private static long _lastGfxBytes;

    // Per-method CPU accumulators (since last F10 dump / frame window)
    private struct MethodStat
    {
        public double TotalMs;
        public double MaxMs;
        public long Calls;
    }

    private static readonly Dictionary<string, MethodStat> Stats = new();
    private static double _lastRespawnMs;
    private static long _respawnCount;

    public static long StartTimer() => Stopwatch.GetTimestamp();

    public static void StopTimer(string name, long startTicks)
    {
        double ms = (Stopwatch.GetTimestamp() - startTicks) * 1000.0 / Stopwatch.Frequency;
        if (!Stats.TryGetValue(name, out MethodStat s))
            s = default;
        s.TotalMs += ms;
        if (ms > s.MaxMs) s.MaxMs = ms;
        s.Calls++;
        Stats[name] = s;
    }

    public static void RecordRespawnMs(double ms)
    {
        _lastRespawnMs = ms;
        _respawnCount++;
    }

    public static void ResetForNewRound()
    {
        Stats.Clear();
        _ringIndex = 0;
        _ringCount = 0;
        _lastRespawnMs = 0;
        _respawnCount = 0;
        LodOptimizerModule.TotalProcessed = 0;
        LodOptimizerModule.TotalMeshUpdates = 0;
        LodOptimizerModule.TotalShadowUpdates = 0;
    }

    public static void EnsureStarted()
    {
        if (_recordersStarted) return;
        _recordersStarted = true;
        TryStart(ProfilerCategory.Internal, "Main Thread", out _mainThread);
        TryStart(ProfilerCategory.Memory, "GC Allocated In Frame", out _gcAlloc);
        TryStart(ProfilerCategory.Render, "Draw Calls Count", out _drawCalls);
        TryStart(ProfilerCategory.Render, "Batches Count", out _batches);
        TryStart(ProfilerCategory.Render, "Triangles Count", out _triangles);
        TryStart(ProfilerCategory.Render, "SetPass Calls Count", out _setPass);
        TryStart(ProfilerCategory.Memory, "Gfx Used Memory", out _gfxMem);
    }

    private static void TryStart(ProfilerCategory cat, string name, out ProfilerRecorder rec)
    {
        try { rec = ProfilerRecorder.StartNew(cat, name, 1); }
        catch { rec = default; }
    }

    public static void Tick()
    {
        EnsureStarted();

        float ms = Time.unscaledDeltaTime * 1000f;
        if (ms > 0f && ms < 500f)
        {
            FrameMsRing[_ringIndex] = ms;
            _ringIndex = (_ringIndex + 1) % RingSize;
            if (_ringCount < RingSize) _ringCount++;
        }

        if (_mainThread.Valid && _mainThread.Count > 0) _lastMainMs = _mainThread.LastValue / 1_000_000.0;
        if (_gcAlloc.Valid && _gcAlloc.Count > 0) _lastGcBytes = _gcAlloc.LastValue;
        if (_drawCalls.Valid && _drawCalls.Count > 0) _lastDrawCalls = _drawCalls.LastValue;
        if (_batches.Valid && _batches.Count > 0) _lastBatches = _batches.LastValue;
        if (_triangles.Valid && _triangles.Count > 0) _lastTriangles = _triangles.LastValue;
        if (_setPass.Valid && _setPass.Count > 0) _lastSetPass = _setPass.LastValue;
        if (_gfxMem.Valid && _gfxMem.Count > 0) _lastGfxBytes = _gfxMem.LastValue;

        if (Input.GetKeyDown(KeyCode.F10))
        {
            DumpSnapshot("F10 hotkey");
        }
    }

    public static void DumpSnapshot(string trigger)
    {
        if (_ringCount == 0)
        {
            Plugin.Log.LogInfo("[Profiler] No frames sampled yet.");
            return;
        }

        var sorted = new List<float>(_ringCount);
        double sum = 0;
        for (int i = 0; i < _ringCount; i++) { sorted.Add(FrameMsRing[i]); sum += FrameMsRing[i]; }
        sorted.Sort();

        double meanMs = sum / sorted.Count;
        double meanFps = meanMs > 0 ? 1000.0 / meanMs : 0;
        float p50 = sorted[sorted.Count / 2];
        float p95 = sorted[Math.Min(sorted.Count - 1, (int)(sorted.Count * 0.95f))];
        float p99 = sorted[Math.Min(sorted.Count - 1, (int)(sorted.Count * 0.99f))];
        int worstN = Math.Max(1, (int)Math.Ceiling(sorted.Count * 0.01f));
        double worstSum = 0;
        for (int i = sorted.Count - worstN; i < sorted.Count; i++) worstSum += sorted[i];
        double low1Fps = worstSum > 0 ? 1000.0 / (worstSum / worstN) : 0;

        int players = PlayerManager.Instance != null ? PlayerManager.Instance.amountOfPlayers : 0;
        int customLods = UnityEngine.Object.FindObjectsOfType<CustomLOD>().Length;
        int lightLods = UnityEngine.Object.FindObjectsOfType<LightLOD>().Length;
        int customLights = UnityEngine.Object.FindObjectsOfType<BlockEdit_CustomLight>().Length;
        int fans = UnityEngine.Object.FindObjectsOfType<Fan>().Length;
        int particleSpawners = UnityEngine.Object.FindObjectsOfType<GeneralParticles>().Length;
        int rigidbodies = UnityEngine.Object.FindObjectsOfType<Rigidbody>().Length;
        int debris = UnityEngine.Object.FindObjectsOfType<DestroyOnRestart>().Length;
        int reflectionProbes = UnityEngine.Object.FindObjectsOfType<ReflectionProbe>().Length;

        int activeLights = 0, shadowLights = 0, pointLights = 0, spotLights = 0, dirLights = 0;
        foreach (var l in UnityEngine.Object.FindObjectsOfType<Light>())
        {
            if (l == null || !l.isActiveAndEnabled) continue;
            activeLights++;
            if (l.shadows != LightShadows.None) shadowLights++;
            if (l.type == LightType.Point) pointLights++;
            else if (l.type == LightType.Spot) spotLights++;
            else if (l.type == LightType.Directional) dirLights++;
        }

        int activeVolumetrics = 0, shadowVolumetrics = 0;
        foreach (var v in UnityEngine.Object.FindObjectsOfType<HxVolumetricLight>())
        {
            if (v == null || !v.isActiveAndEnabled) continue;
            activeVolumetrics++;
            if (v.Shadows || v.ShadowCasting) shadowVolumetrics++;
        }

        long totalManagedMb = GC.GetTotalMemory(false) / (1024 * 1024);

        var sb = new StringBuilder();
        sb.AppendLine($"=== ZEEPKIST DEEP PERF SNAPSHOT ({trigger}) ===");
        sb.AppendLine($"Scene: {SceneManager.GetActiveScene().name} | Players: {players} | Res: {Screen.width}x{Screen.height} | VSync: {QualitySettings.vSyncCount} | targetFPS: {Application.targetFrameRate} | fixedDt: {Time.fixedDeltaTime:F4}");
        sb.AppendLine($"GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}) | CPU: {SystemInfo.processorType} ({SystemInfo.processorCount} cores)");
        sb.AppendLine($"FPS: mean={meanFps:F1} | 1%low={low1Fps:F1} | frame_ms: p50={p50:F2} p95={p95:F2} p99={p99:F2} | main_thread_ms={_lastMainMs:F2}");
        sb.AppendLine($"Render: drawCalls={_lastDrawCalls} | batches={_lastBatches} | tris={_lastTriangles} | setPass={_lastSetPass} | gfxMemMB={_lastGfxBytes / (1024 * 1024)}");
        sb.AppendLine($"Memory: gcAllocPerFrame={_lastGcBytes:F0}B | managedHeapMB={totalManagedMb} | respawns={_respawnCount} (last={_lastRespawnMs:F2}ms)");
        sb.AppendLine($"Quality: shadowDist={QualitySettings.shadowDistance:F1} | lodBias={QualitySettings.lodBias:F2} | shadowCascades={QualitySettings.shadowCascades} | maxQueuedFrames={QualitySettings.maxQueuedFrames}");
        sb.AppendLine($"Lights: active={activeLights} (dir={dirLights} spot={spotLights} point={pointLights}) | shadowCasting={shadowLights} | volumetric={activeVolumetrics} (shadow={shadowVolumetrics})");
        sb.AppendLine($"LODOptimizer: processed={LodOptimizerModule.TotalProcessed} | meshUpdates={LodOptimizerModule.TotalMeshUpdates} | shadowUpdates={LodOptimizerModule.TotalShadowUpdates}");
        LodOptimizerModule.TotalProcessed = 0; LodOptimizerModule.TotalMeshUpdates = 0; LodOptimizerModule.TotalShadowUpdates = 0;
        sb.AppendLine($"SceneObjs: customLOD={customLods} | lightLOD={lightLods} | customLights={customLights} | fans={fans} | particleSpawners={particleSpawners} | rigidbodies={rigidbodies} | debris={debris} | probes={reflectionProbes}");

        sb.AppendLine("--- Active Cameras ---");
        foreach (var c in UnityEngine.Object.FindObjectsOfType<Camera>())
        {
            if (c == null || !c.isActiveAndEnabled) continue;
            sb.AppendLine($"  {c.name} | {c.pixelWidth}x{c.pixelHeight} | rect=({c.rect.x:F2},{c.rect.y:F2},{c.rect.width:F2},{c.rect.height:F2}) | depth={c.depth:F1} | path={c.actualRenderingPath} | clear={c.clearFlags}");
        }

        sb.AppendLine("--- CPU Method Hotspots (total / avg / max / calls) ---");
        var statList = new List<KeyValuePair<string, MethodStat>>(Stats);
        statList.Sort((a, b) => b.Value.TotalMs.CompareTo(a.Value.TotalMs));
        foreach (var kv in statList)
        {
            double avg = kv.Value.Calls > 0 ? kv.Value.TotalMs / kv.Value.Calls : 0;
            sb.AppendLine($"  {kv.Key,-24} total={kv.Value.TotalMs,8:F2}ms | avg={avg,6:F3}ms | max={kv.Value.MaxMs,6:F3}ms | calls={kv.Value.Calls}");
        }

        Stats.Clear();

        string report = sb.ToString();
        Plugin.Log.LogInfo("\n" + report);

        try
        {
            string dir = Path.Combine(Paths.BepInExRootPath, "SplitScreenProfiler");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "latest.txt"), report);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[Profiler] Failed to write snapshot file: {ex.Message}");
        }
    }
}

// Lightweight Stopwatch hooks on Zeepkist's known hot methods
[HarmonyPatch(typeof(LODManager), "Update")]
internal static class Prof_LODManager_Update
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(out long __state) => __state = ProfilerModule.StartTimer();
    private static void Postfix(long __state) => ProfilerModule.StopTimer("LODManager.Update", __state);
}

[HarmonyPatch(typeof(LightLOD), "Update")]
internal static class Prof_LightLOD_Update
{
    private static void Prefix(out long __state) => __state = ProfilerModule.StartTimer();
    private static void Postfix(long __state) => ProfilerModule.StopTimer("LightLOD.Update", __state);
}

[HarmonyPatch(typeof(GameMaster), "Update")]
internal static class Prof_GameMaster_Update
{
    private static void Prefix(out long __state) => __state = ProfilerModule.StartTimer();
    private static void Postfix(long __state) => ProfilerModule.StopTimer("GameMaster.Update", __state);
}

[HarmonyPatch(typeof(ReadyToReset), "Update")]
internal static class Prof_ReadyToReset_Update
{
    private static void Prefix(out long __state) => __state = ProfilerModule.StartTimer();
    private static void Postfix(long __state) => ProfilerModule.StopTimer("ReadyToReset.Update", __state);
}

[HarmonyPatch(typeof(Fan), "FixedUpdate")]
internal static class Prof_Fan_FixedUpdate
{
    private static void Prefix(out long __state) => __state = ProfilerModule.StartTimer();
    private static void Postfix(long __state) => ProfilerModule.StopTimer("Fan.FixedUpdate", __state);
}
