using SplitScreenTimeAttack.Core;
using UnityEngine;

namespace SplitScreenTimeAttack;

internal static class AdaptiveQualityModule
{
    private static readonly AdaptiveQualityPolicy Policy = new();
    private static bool _capturedVanilla;
    private static float _vanillaShadowDistance;
    private static float _vanillaLodBias;
    private static float _lastLogTime;

    public static void Tick(bool inSplitScreenRace)
    {
        bool active = inSplitScreenRace
            && Plugin.PerformanceEnabled.Value
            && Plugin.AdaptiveQualityEnabled.Value;

        if (!active)
        {
            Restore();
            return;
        }

        if (!_capturedVanilla)
        {
            _vanillaShadowDistance = QualitySettings.shadowDistance;
            _vanillaLodBias = QualitySettings.lodBias;
            _capturedVanilla = true;
            Policy.Reset();
            Plugin.Log.LogInfo($"[Perf] Adaptive Quality armed | target={Plugin.TargetFps.Value:F0} FPS | base shadowDist={_vanillaShadowDistance:F1}, lodBias={_vanillaLodBias:F2}");
        }

        float scale = Policy.Step(Time.unscaledDeltaTime, Plugin.TargetFps.Value, QualitySettings.vSyncCount > 0 || Application.targetFrameRate > 0);
        float shadowScale = Mathf.Lerp(0.25f, 1.0f, (scale - AdaptiveQualityPolicy.MinScale) / (AdaptiveQualityPolicy.MaxScale - AdaptiveQualityPolicy.MinScale));
        float lodScale = Mathf.Lerp(0.65f, 1.0f, (scale - AdaptiveQualityPolicy.MinScale) / (AdaptiveQualityPolicy.MaxScale - AdaptiveQualityPolicy.MinScale));

        QualitySettings.shadowDistance = _vanillaShadowDistance * shadowScale;
        QualitySettings.lodBias = _vanillaLodBias * lodScale;

        if (Time.unscaledTime - _lastLogTime >= 10f)
        {
            _lastLogTime = Time.unscaledTime;
            float avgFps = Policy.SmoothedFrameMs > 0.01f ? (1000f / Policy.SmoothedFrameMs) : 0f;
            Plugin.Log.LogInfo($"[Perf] avg={avgFps:F1} FPS ({Policy.SmoothedFrameMs:F2}ms) | scale={scale:F2} | shadowDist={QualitySettings.shadowDistance:F1} | lodBias={QualitySettings.lodBias:F2}");
        }
    }

    public static void Restore()
    {
        if (!_capturedVanilla) return;
        QualitySettings.shadowDistance = _vanillaShadowDistance;
        QualitySettings.lodBias = _vanillaLodBias;
        _capturedVanilla = false;
        Policy.Reset();
        Plugin.Log.LogInfo("[Perf] Restored vanilla shadowDistance and lodBias");
    }
}
