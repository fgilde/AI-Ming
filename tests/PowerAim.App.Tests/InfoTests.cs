using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Documents;
using Nextended.UI.Input;
using PowerAim.Config;
using PowerAim.Extensions;
using ScrollViewer = System.Windows.Controls.ScrollViewer;
using StackPanel = System.Windows.Controls.StackPanel;
using TextBlock = System.Windows.Controls.TextBlock;

namespace PowerAim.App.Tests;

/// <summary>Setting explanations: one text format, parsed in one place, shown as tooltip and dialog.</summary>
[Collection(nameof(TestConfig))]
public class InfoTests
{
    [Fact]
    public void The_first_paragraph_is_the_summary_and_the_rest_are_marked_lines()
    {
        var info = InfoText.Parse("Emergency key: switches it off.\nSecond summary line.\n\nHigher: faster.\n+ quick\n- may overshoot\n• a bullet\nPlain text.");

        Assert.Equal("Emergency key: switches it off.\nSecond summary line.", info.Summary);
        Assert.Equal(
            [
                new InfoLine(InfoLineKind.Labeled, "Higher", "faster."),
                new InfoLine(InfoLineKind.Pro, null, "quick"),
                new InfoLine(InfoLineKind.Con, null, "may overshoot"),
                new InfoLine(InfoLineKind.Bullet, null, "a bullet"),
                new InfoLine(InfoLineKind.Text, null, "Plain text."),
            ],
            info.Lines);
    }

    [Fact]
    public void A_plain_tooltip_text_stays_a_summary_without_details()
    {
        var info = InfoText.Parse("Just one sentence.");

        Assert.Equal("Just one sentence.", info.Summary);
        Assert.False(info.HasDetails);
    }

    [Fact]
    public void WithInfo_sets_the_tooltip_and_the_dialog_shows_every_line() => Sta.Run(() =>
    {
        TestConfig.Ensure();
        var slider = new StackPanel().AddSlider("Speed", "x", 1, 1, 0, 10)
            .WithInfo("Sets the speed.\nHigher: faster.\n- may overshoot");

        var tip = Assert.IsType<TextBlock>(slider.ToolTip);
        Assert.Equal("Sets the speed.", tip.Inlines.OfType<Run>().First().Text);
        Assert.Equal("Speed", Info.TitleTextOf(slider));

        var content = Assert.IsType<ScrollViewer>(Info.BuildContent(InfoText.Parse(Info.GetText(slider))));
        Assert.Equal(3, Assert.IsType<StackPanel>(content.Content).Children.Count); // summary + 2 lines
    });

    [Fact]
    public void The_info_glyph_sits_behind_the_title_of_every_kind_of_setting() => Sta.Run(() =>
    {
        TestConfig.Ensure();
        const string text = "Summary.\nTip: detail.";
        var host = new StackPanel();
        var slider = host.AddSlider("Speed", "x", 1, 1, 0, 10).WithInfo(text);
        var toggle = host.AddToggle("Switch").WithInfo(text);
        var dropdown = host.AddDropdown("Mode", GamepadSendMode.None, _ => { }).WithInfo(text);
        var button = host.AddButton("Run").WithInfo(text);
        var color = host.AddColorChanger("Colour").WithInfo(text);
        var key = host.AddKeyChanger("Key", StoredInputBinding.Empty).WithInfo(text);
        var label = new System.Windows.Controls.Label { Content = "Raw" }.WithInfo(text);
        host.Children.Add(label);
        var plain = host.AddToggle("No details").WithInfo("Summary only.");

        System.Windows.FrameworkElement[] titles =
        [
            slider.SliderTitle, toggle.ToggleTitle, dropdown.DropdownTitle, button.ButtonTitle, color.ColorChangerTitle,
            (System.Windows.FrameworkElement)key.Changer.FindName("TitleLabel"), label,
        ];
        foreach (var control in new System.Windows.FrameworkElement[] { slider, toggle, dropdown, button, color, key, label, plain })
        {
            control.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.FrameworkElement.LoadedEvent));
            control.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.FrameworkElement.LoadedEvent)); // pages load again on navigation
        }

        Assert.All(titles, title => Assert.Single(GlyphRows(title)));
        Assert.Empty(GlyphRows(plain.ToggleTitle));
    });

    private static IEnumerable<StackPanel> GlyphRows(System.Windows.FrameworkElement title) =>
        ((System.Windows.Controls.Panel)title.Parent).Children.OfType<StackPanel>()
        .Where(row => row.Children.Count == 2 && row.Children[1] is Border);

    [Fact]
    public void Every_info_key_used_in_xaml_exists()
    {
        var app = AppDir();
        var keys = JsonDocument.Parse(File.ReadAllText(Path.Combine(app, "Localization", "Locales", "Locale_en-US.json")))
            .RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();
        var used = Directory.EnumerateFiles(app, "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                        && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "ext:Info\\.Key=\"(\\w+)\"").Select(m => m.Groups[1].Value))
            .ToHashSet();

        Assert.NotEmpty(used);
        Assert.Empty(used.Except(keys));
    }

    private static string AppDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "src", "PowerAim.App");
            if (Directory.Exists(candidate)) return candidate;
        }
        throw new DirectoryNotFoundException("src/PowerAim.App not found above the test output.");
    }
}
