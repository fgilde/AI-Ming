using PowerAim.Config;
using PowerAim.Input;

namespace PowerAim.App.Tests;

public class RapidFireTests
{
    [Fact]
    public void Hold_pulses_while_held_and_hands_the_key_back_on_release()
    {
        var pulse = new RapidFirePulse();
        Assert.Null(pulse.Step(false, true, RapidFireMode.Hold, 10, 0));
        Assert.True(pulse.Step(true, true, RapidFireMode.Hold, 10, 1000));   // period 100 ms: down first
        Assert.False(pulse.Step(true, true, RapidFireMode.Hold, 10, 1060));
        Assert.True(pulse.Step(true, true, RapidFireMode.Hold, 10, 1110));
        Assert.Null(pulse.Step(false, true, RapidFireMode.Hold, 10, 1120));
    }

    [Fact]
    public void Toggle_starts_on_a_tap_and_stops_on_the_next()
    {
        var pulse = new RapidFirePulse();
        Assert.True(pulse.Step(true, true, RapidFireMode.Toggle, 10, 0));
        Assert.False(pulse.Step(false, true, RapidFireMode.Toggle, 10, 60)); // released, still pulsing
        Assert.True(pulse.Step(false, true, RapidFireMode.Toggle, 10, 110));
        Assert.Null(pulse.Step(true, true, RapidFireMode.Toggle, 10, 120));  // second tap
        Assert.Null(pulse.Step(false, true, RapidFireMode.Toggle, 10, 130));
    }

    [Fact]
    public void Switching_it_off_stops_a_toggled_key()
    {
        var pulse = new RapidFirePulse();
        pulse.Step(true, true, RapidFireMode.Toggle, 10, 0);
        Assert.Null(pulse.Step(false, false, RapidFireMode.Toggle, 10, 10));
        Assert.Null(pulse.Step(false, true, RapidFireMode.Toggle, 10, 20)); // stays off until tapped again
    }
}
