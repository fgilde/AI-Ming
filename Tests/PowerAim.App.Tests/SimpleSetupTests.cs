using PowerAim.Config;
using PowerAim.Input.Gamepad;

namespace PowerAim.App.Tests;

public class SimpleSetupTests
{
    [Fact]
    public void Fixed_recoil_pulls_down_harder_with_strength()
    {
        AntiRecoilProfile Make(SimpleRecoilStrength s) => AntiRecoilSimpleSetup.Build(new AntiRecoilProfile { Name = "x" }, SimpleRecoilMethod.Fixed, s);
        Assert.Equal(AntiRecoilMode.Legacy, Make(SimpleRecoilStrength.Medium).Mode);
        Assert.True(Make(SimpleRecoilStrength.Light).YRecoil < Make(SimpleRecoilStrength.Medium).YRecoil);
        Assert.True(Make(SimpleRecoilStrength.Medium).YRecoil < Make(SimpleRecoilStrength.Strong).YRecoil);
        Assert.True(Make(SimpleRecoilStrength.Medium).IsValid);
    }

    [Fact]
    public void Automatic_recoil_uses_the_screen_based_engine()
        => Assert.Equal(AntiRecoilMode.ImageBased,
            AntiRecoilSimpleSetup.Build(new AntiRecoilProfile(), SimpleRecoilMethod.Automatic, SimpleRecoilStrength.Medium).Mode);

    [Fact]
    public void A_shoot_trigger_fires_mouse_and_pad_and_needs_an_aim_key()
    {
        var t = TriggerSimpleSetup.Build(new ActionTrigger(), SimpleTriggerKind.ShootHead, SimpleTriggerWhen.WhileAiming,
            SimpleTriggerFire.Hold, SimpleAimFeel.Natural);
        Assert.Equal(2, t.Actions.Count);
        Assert.Equal(2, t.TriggerKeys.Count);
        Assert.Equal(KeyOperator.Or, t.TriggerKeysOperator);
        Assert.Equal(TriggerCheck.HeadIntersectingCenter, t.ExecutionIntersectionCheck);
        Assert.True(t.HoldWhileTrue && t.NeedsDetection && t.Enabled);
    }

    [Fact]
    public void A_ping_trigger_waits_between_pings_and_never_holds()
    {
        var t = TriggerSimpleSetup.Build(new ActionTrigger(), SimpleTriggerKind.Ping, SimpleTriggerWhen.Always,
            SimpleTriggerFire.Hold, SimpleAimFeel.Fast);
        Assert.Empty(t.TriggerKeys);
        Assert.False(t.HoldWhileTrue);
        Assert.True(t.BreakTime >= 1);
    }

    // ---- recoil on a stick: a bias on top of whoever drives it ----

    [Fact]
    public void Recoil_rides_on_the_users_stick_when_nothing_aims()
    {
        var mixer = new StickMixer();
        mixer.SetRecoil(0, -0.1, untilMs: 100);
        var (x, y) = mixer.Next(10, userX: 0.5, userY: 0.2, leftX: 0, StickShapeOptions.Default);
        Assert.Equal(0.5, x, 3);
        Assert.Equal(0.1, y, 3);
        Assert.False(mixer.CanHandBack(10));
    }

    [Fact]
    public void Recoil_adds_to_the_aim_vector_instead_of_replacing_it()
    {
        var mixer = new StickMixer();
        mixer.SetAi(0.3, 0, nowMs: 0);
        mixer.SetRecoil(0, -0.1, untilMs: 100);
        var (x, y) = mixer.Next(10, 0, 0, 0, StickShapeOptions.Default);
        Assert.Equal(0.3, x, 3);
        Assert.Equal(-0.1, y, 3);
    }

    [Fact]
    public void A_resting_stick_gets_the_bias_past_the_games_deadzone()
    {
        var mixer = new StickMixer();
        mixer.SetRecoil(0, -0.05, untilMs: 100);
        var (_, y) = mixer.Next(10, 0, 0, 0, StickShapeOptions.Default with { GameDeadzonePct = 10 });
        Assert.True(y < -0.12);
    }

    [Fact]
    public void After_the_recoil_the_stick_goes_back_to_normal()
    {
        var mixer = new StickMixer();
        mixer.SetRecoil(0, -0.1, untilMs: 100);
        mixer.Next(50, 0, 0, 0, StickShapeOptions.Default);
        Assert.Equal((0d, 0d), mixer.Next(150, 0, 0, 0, StickShapeOptions.Default));
        Assert.True(mixer.CanHandBack(150));
    }
}
