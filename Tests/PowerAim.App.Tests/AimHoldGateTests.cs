using System.Drawing;
using PowerAim.AI.Actions;

namespace PowerAim.App.Tests;

public class AimHoldGateTests
{
    private const double Center = 320;

    [Fact]
    public void A_small_far_target_does_not_hand_the_lock_to_a_neighbour()
    {
        // 20x40 box right at the crosshair: only a detection within about its own size is still "it".
        var gate = AimingAction.HoldGate(new RectangleF(310, 300, 20, 40), Center, Center, stickRadius: 160);
        Assert.InRange(gate, 40, 50);
    }

    [Fact]
    public void A_target_far_from_the_crosshair_gets_room_for_the_view_turning_toward_it()
    {
        var near = AimingAction.HoldGate(new RectangleF(310, 300, 20, 40), Center, Center, 160);
        var far = AimingAction.HoldGate(new RectangleF(510, 300, 20, 40), Center, Center, 160);
        Assert.True(far > near + 90);
    }

    [Fact]
    public void The_configured_sticky_radius_stays_the_upper_limit()
        => Assert.Equal(60, AimingAction.HoldGate(new RectangleF(100, 100, 300, 400), Center, Center, 60));
}
