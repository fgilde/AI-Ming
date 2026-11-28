using System.Windows.Forms;
using Nextended.UI.Input;
using Nextended.UI.Input.Gamepad;
using PowerAim.Types;

namespace PowerAim.Config;

public enum SimpleRecoilMethod { Fixed, Automatic }
public enum SimpleRecoilStrength { Light, Medium, Strong }

/// <summary>The "simple add" answers turned into a working anti-recoil profile.</summary>
public static class AntiRecoilSimpleSetup
{
    public static AntiRecoilProfile Build(AntiRecoilProfile profile, SimpleRecoilMethod method, SimpleRecoilStrength strength)
    {
        if (method == SimpleRecoilMethod.Automatic)
        {
            profile.Mode = AntiRecoilMode.ImageBased;
            profile.AutoStrength = strength switch
            {
                SimpleRecoilStrength.Light => 0.6,
                SimpleRecoilStrength.Strong => 1.15,
                _ => 0.85,
            };
            return profile;
        }

        // A small step every frame instead of a big one a few times a second: an even pull, no visible ticks.
        profile.Mode = AntiRecoilMode.Legacy;
        profile.HoldTime = 80;  // the first shot has no kick yet
        profile.FireRate = 16;
        profile.XRecoil = 0;
        profile.YRecoil = strength switch
        {
            SimpleRecoilStrength.Light => 1,
            SimpleRecoilStrength.Strong => 4,
            _ => 2,
        };
        return profile;
    }

    public static StoredInputBinding FireKey(SimpleAimDevice device)
        => device == SimpleAimDevice.Controller ? GamepadSlider.RightTrigger : MouseButtons.Left;
}

public enum SimpleTriggerKind { ShootHead, ShootBody, Ping }
public enum SimpleTriggerWhen { WhileAiming, Always }
public enum SimpleTriggerFire { Tap, Hold }

/// <summary>
///     The "simple add" answers turned into a trigger. Keys are set for mouse/keyboard AND controller at once
///     (left mouse button + RT fire, right mouse button or LT counts as aiming), so one trigger serves both.
/// </summary>
public static class TriggerSimpleSetup
{
    public static ActionTrigger Build(ActionTrigger trigger, SimpleTriggerKind kind, SimpleTriggerWhen when,
        SimpleTriggerFire fire, SimpleAimFeel feel)
    {
        trigger.Enabled = true;
        trigger.NeedsDetection = true;
        trigger.ChargeMode = false;
        trigger.BeginIntersectionCheck = TriggerCheck.None;
        trigger.AntiTriggerKeys = [];

        // No key = always; otherwise either "aim" key is enough.
        trigger.TriggerKeys = when == SimpleTriggerWhen.WhileAiming ? [GamepadSlider.LeftTrigger, MouseButtons.Right] : [];
        trigger.TriggerKeysOperator = when == SimpleTriggerWhen.WhileAiming ? KeyOperator.Or : KeyOperator.And;

        if (kind == SimpleTriggerKind.Ping)
        {
            trigger.Actions = [MouseButtons.Middle, GamepadButton.Up];
            trigger.ExecutionIntersectionCheck = TriggerCheck.IntersectingCenter;
            trigger.HoldWhileTrue = false;
            trigger.DwellMs = 150;   // really looking at the enemy, not sweeping past
            trigger.Delay = 0;
            trigger.BreakTime = 3;   // one ping per sighting, not a stream
            return trigger;
        }

        trigger.Actions = [MouseButtons.Left, GamepadSlider.RightTrigger];
        trigger.ExecutionIntersectionCheck = kind == SimpleTriggerKind.ShootHead
            ? TriggerCheck.HeadIntersectingCenter
            : TriggerCheck.IntersectingCenter;
        trigger.ExecutionIntersectionArea = RelativeRect.Default;
        trigger.HoldWhileTrue = fire == SimpleTriggerFire.Hold;
        (trigger.DwellMs, trigger.Delay, trigger.BreakTime) = feel switch
        {
            SimpleAimFeel.Fast => (0, 0, 0.05),
            SimpleAimFeel.Subtle => (80, 0.08, 0.25),
            _ => (40, 0.03, 0.12),
        };
        return trigger;
    }
}
