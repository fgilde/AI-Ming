using PowerAim.Config;

namespace PowerAim.AI;

/// <summary>
///     Minimum confidence is set per consumer, in percent: every aim profile, every trigger and the ESP have
///     their own value. The model output is cut once at the lowest value a consumer that is switched on asks
///     for (<see cref="Floor"/>); each consumer then drops what is below its own (<see cref="AtLeast"/>).
/// </summary>
public static class DetectionConfidence
{
    /// <summary>The value a new aim profile, trigger or config starts with.</summary>
    public const double Default = 45;

    public static double Floor(AppConfig? config)
    {
        if (config == null) return Default;
        double floor = double.MaxValue;
        try
        {
            var toggles = config.ToggleState;
            if (toggles.AimAssist && config.AimSettings?.Profiles is { } profiles)
                for (int i = 0; i < profiles.Count; i++)
                    if (profiles[i] is { Enabled: true } profile) floor = Math.Min(floor, profile.MinConfidence);
            if (toggles.AutoTrigger && config.Triggers is { } triggers)
                for (int i = 0; i < triggers.Count; i++)
                    if (triggers[i] is { Enabled: true, NeedsDetection: true } trigger) floor = Math.Min(floor, trigger.MinConfidence);
            if (toggles.ShowDetectedPlayer) floor = Math.Min(floor, config.SliderSettings.ESPMinimumConfidence);
        }
        catch (ArgumentOutOfRangeException)
        {
            // A list was edited on the UI thread during the read: the next frame reads it whole.
        }

        // Nothing that uses detections is switched on: the selected aim profile says what counts as detected
        // (statistics, detection flash, data collection).
        if (floor == double.MaxValue) floor = config.AimSettings?.ActiveProfile?.MinConfidence ?? Default;
        return Math.Clamp(floor, 1, 100);
    }

    /// <summary>The detections with at least <paramref name="percent"/> confidence; the same array when all pass.</summary>
    public static Prediction[] AtLeast(Prediction[] predictions, double percent)
    {
        float min = (float)(percent / 100.0);
        int keep = 0;
        foreach (var p in predictions)
            if (p.Confidence >= min) keep++;
        if (keep == predictions.Length) return predictions;

        var kept = new Prediction[keep];
        int next = 0;
        foreach (var p in predictions)
            if (p.Confidence >= min) kept[next++] = p;
        return kept;
    }
}
