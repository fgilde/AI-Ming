using PowerAim.Config;

namespace PowerAim.App.Tests;

public class AimSimpleSetupTests
{
    [Fact]
    public void Builds_a_tracking_profile_with_the_device_aim_key()
    {
        var p = AimSimpleSetup.Build(new AimProfile(), SimpleAimDevice.Controller, SimpleAimTarget.Head, SimpleAimFeel.Natural);
        Assert.True(p.SmartAim && p.UseTargetTracking && p.Enabled && p.HasAimKey);
        Assert.Equal(AimSmoothingMode.OneEuro, p.SmoothingMode);
        Assert.Single(p.AimKeyBindings);
    }

    [Fact]
    public void Feel_orders_speed_and_reaction()
    {
        AimProfile Make(SimpleAimFeel f) => AimSimpleSetup.Build(new AimProfile(), SimpleAimDevice.Mouse, SimpleAimTarget.Head, f);
        var (fast, natural, subtle) = (Make(SimpleAimFeel.Fast), Make(SimpleAimFeel.Natural), Make(SimpleAimFeel.Subtle));
        Assert.True(fast.Sensitivity > natural.Sensitivity && natural.Sensitivity > subtle.Sensitivity);
        Assert.True(fast.ReactionDelayMs < natural.ReactionDelayMs && natural.ReactionDelayMs < subtle.ReactionDelayMs);
    }

    [Fact]
    public void The_head_region_sits_above_the_chest_region()
    {
        AimProfile Make(SimpleAimTarget t) => AimSimpleSetup.Build(new AimProfile(), SimpleAimDevice.Mouse, t, SimpleAimFeel.Natural);
        Assert.True(Make(SimpleAimTarget.Head).AimRegion.TopMarginPercentage < Make(SimpleAimTarget.Chest).AimRegion.TopMarginPercentage);
    }
}
