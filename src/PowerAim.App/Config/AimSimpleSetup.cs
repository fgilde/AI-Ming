using System.Windows.Forms;
using Nextended.UI.Input;
using Nextended.UI.Input.Gamepad;
using PowerAim.Types;

namespace PowerAim.Config;

public enum SimpleAimDevice { Mouse, Controller }
public enum SimpleAimTarget { Head, Chest, Body }
public enum SimpleAimFeel { Natural, Fast, Subtle }

/// <summary>
///     The "simple add" answers turned into a complete aim profile: smart aim, adaptive smoothing and target
///     tracking (a stable lock that neither jumps between enemies nor forgets one on a dropped detection),
///     a random point inside the region per engagement and a short reaction time, so it reads as a person.
/// </summary>
public static class AimSimpleSetup
{
    public const double RecommendedMinConfidence = 50;
    public const double RecommendedMaxFov = 480;

    public static AimProfile Build(AimProfile profile, SimpleAimDevice device, SimpleAimTarget target, SimpleAimFeel feel)
    {
        profile.SmartAim = true;
        profile.AimEngine = AI.Aiming.AimEngine.Classic;
        profile.SmoothingMode = AimSmoothingMode.OneEuro;
        profile.OneEuroMinCutoff = 1.0;
        profile.OneEuroBeta = 0.7;
        profile.UseTargetTracking = true;
        profile.CoastFrames = 8;
        profile.MinTrackedFrames = 2;
        profile.SwitchFrames = 8;
        profile.SwitchMarginPct = 0.30;
        profile.StickyRadiusPx = 160;
        profile.RandomAimPoint = true;
        profile.AimSpeedMultiplier = 1;
        profile.UseTargetRule = false;

        (profile.Sensitivity, profile.DeadzonePx, profile.ReactionDelayMs) = feel switch
        {
            SimpleAimFeel.Fast => (0.65, 2, 0),
            SimpleAimFeel.Subtle => (0.25, 4, 120),
            _ => (0.40, 3, 40),
        };

        // Width, height, left, top — as shares of the detection box.
        profile.AimRegion = target switch
        {
            SimpleAimTarget.Chest => new RelativeRect(0.4f, 0.2f, 0.3f, 0.25f),
            SimpleAimTarget.Body => new RelativeRect(0.4f, 0.3f, 0.3f, 0.3f),
            _ => new RelativeRect(0.4f, 0.14f, 0.3f, 0.04f),
        };

        profile.AimKeyBindings = device == SimpleAimDevice.Controller
            ? [GamepadSlider.LeftTrigger]
            : [MouseButtons.Right];
        profile.Enabled = true;
        return profile;
    }
}
