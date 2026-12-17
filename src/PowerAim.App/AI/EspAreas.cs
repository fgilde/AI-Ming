using System.Windows.Media;
using PowerAim.Config;
using PowerAim.Types;

namespace PowerAim.AI;

/// <summary>An area inside every detection box that the ESP outlines, in the colour of the trigger or aim profile it belongs to.</summary>
public readonly record struct EspArea(RelativeRect Area, Color Color);

public static class EspAreas
{
    /// <summary>The colour the single trigger head area was always drawn in.</summary>
    public static readonly Color TriggerDefault = Colors.Green;
    public static readonly Color AimDefault = Colors.DeepSkyBlue;

    /// <summary>
    ///     What to outline right now. Trigger areas: of every enabled trigger that checks an area (its fire
    ///     check, and its begin check in charge mode). Aim area: the aim region of the profile that drives the
    ///     aim, or of the selected one while no aim key is held. Each kind has its own switch in the ESP settings.
    /// </summary>
    public static List<EspArea> Current(AppConfig config)
    {
        var areas = new List<EspArea>();
        try
        {
            if (config.ToggleState.ShowTriggerHeadArea && config.Triggers is { } triggers)
                for (int i = 0; i < triggers.Count; i++)
                {
                    if (triggers[i] is not { Enabled: true, NeedsDetection: true } trigger) continue;
                    if (UsesArea(trigger.ExecutionIntersectionCheck))
                        areas.Add(new(trigger.ExecutionIntersectionArea, trigger.AreaColor));
                    if (trigger.ChargeMode && UsesArea(trigger.BeginIntersectionCheck))
                        areas.Add(new(trigger.BeginIntersectionArea, trigger.AreaColor));
                }

            if (config.ToggleState.ShowAimArea && AimProfileOf(config) is { } profile)
                areas.Add(new(profile.AimRegion, profile.AreaColor));
        }
        catch (ArgumentOutOfRangeException)
        {
            // A list was edited on the UI thread during the read: the next frame reads it whole.
        }
        return areas;
    }

    // The same checks the trigger editor offers "Configure area" for.
    private static bool UsesArea(TriggerCheck check) => check is TriggerCheck.HeadIntersectingCenter or TriggerCheck.Rule;

    private static AimProfile? AimProfileOf(AppConfig config)
    {
        if (config.AimSettings is not { } aim) return null;
        string driving = AimProfileManager.Instance.EffectiveProfileId;
        if (driving.Length > 0)
            for (int i = 0; i < aim.Profiles.Count; i++)
                if (aim.Profiles[i].Id == driving) return aim.Profiles[i];
        return aim.ActiveProfile;
    }
}
