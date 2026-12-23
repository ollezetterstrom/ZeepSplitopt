using System;

namespace SplitScreenTimeAttack.Core;

// Closed-loop frame-time governor: VSync-aware so it recovers cleanly to 1.00 on 60/120Hz displays.
public sealed class AdaptiveQualityPolicy
{
    public const float MinScale = 0.30f;
    public const float MaxScale = 1.00f;

    private float _smoothedMs;
    private bool _initialized;

    public float CurrentScale { get; private set; } = MaxScale;
    public float SmoothedFrameMs => _smoothedMs;

    public void Reset()
    {
        _smoothedMs = 0f;
        _initialized = false;
        CurrentScale = MaxScale;
    }

    public float Step(float deltaSeconds, float targetFps, bool vsyncActive = false)
    {
        if (deltaSeconds <= 0f || deltaSeconds > 0.25f)
            return CurrentScale;

        float frameMs = deltaSeconds * 1000f;
        if (!_initialized)
        {
            _smoothedMs = frameMs;
            _initialized = true;
        }
        else
        {
            _smoothedMs = _smoothedMs * 0.90f + frameMs * 0.10f;
        }

        float targetMs = 1000f / Math.Max(30f, Math.Min(240f, targetFps));
        float dropThreshold = targetMs * 1.12f;
        float recoverThreshold = vsyncActive ? targetMs * 1.03f : targetMs * 0.88f;

        if (_smoothedMs > dropThreshold)
        {
            CurrentScale = Math.Max(MinScale, CurrentScale - deltaSeconds * 0.40f);
        }
        else if (_smoothedMs <= recoverThreshold)
        {
            CurrentScale = Math.Min(MaxScale, CurrentScale + deltaSeconds * 0.22f);
        }

        return CurrentScale;
    }
}
