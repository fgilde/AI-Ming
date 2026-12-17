using System.Windows.Forms;
using Nextended.UI.Input;
using PowerAim.Config;

namespace PowerAim.App.Tests;

[Collection(nameof(TestConfig))]
public class DynamicFovTests
{
    [Fact]
    public void The_fov_in_effect_follows_the_key_without_the_ring_and_without_a_settings_row()
    {
        typeof(AppConfig).GetProperty(nameof(AppConfig.Current))!.SetValue(null, new AppConfig());
        var hook = new FakeHook();
        using var manager = new InputBindingManager(enableGamepad: false, () => hook);
        // Attaches the hook. The dynamic-FOV key itself is registered nowhere: no settings row was built.
        manager.RegisterBinding("unrelated", Keys.F1);

        var config = AppConfig.Current;
        config.BindingSettings.DynamicFOVKeybind = Keys.F7;
        config.SliderSettings.FOVSize = 640;
        config.SliderSettings.DynamicFOVSize = 200;
        config.ToggleState.FOV = false; // ring hidden
        config.ToggleState.DynamicFOV = true;

        Assert.Equal(640, config.SliderSettings.ActualFovSize);
        hook.Press(Keys.F7);
        try
        {
            Assert.Equal(200, config.SliderSettings.ActualFovSize);
            config.ToggleState.DynamicFOV = false;
            Assert.Equal(640, config.SliderSettings.ActualFovSize);
        }
        finally
        {
            hook.Release(Keys.F7);
        }
        config.ToggleState.DynamicFOV = true;
        Assert.Equal(640, config.SliderSettings.ActualFovSize);
    }
}
