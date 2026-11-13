using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using PowerAim.UI.UILibrary;
using PowerAim.UI.Visuality;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Label = System.Windows.Controls.Label;
using Orientation = System.Windows.Controls.Orientation;
using Panel = System.Windows.Controls.Panel;

namespace PowerAim.Extensions;

public enum InfoLineKind { Text, Labeled, Pro, Con, Bullet }

public sealed record InfoLine(InfoLineKind Kind, string? Label, string Text);

/// <summary>
///     A setting's explanation. Text format (one string per setting, lines separated by \n):
///     the first paragraph is the summary (also the tooltip); after it every line is one of
///     "+ advantage", "- drawback", "• bullet", "Label: text" (e.g. "Higher: …", "Tip: …", "Off: …") or plain text.
/// </summary>
public sealed record InfoText(string Summary, IReadOnlyList<InfoLine> Lines)
{
    private static readonly Regex Labeled = new(@"^([\p{L}\p{N}][^:.!?]{0,27}): (\S.*)$", RegexOptions.Compiled);

    public bool HasDetails => Lines.Count > 0;

    public static InfoText Parse(string? text)
    {
        var summary = new List<string>();
        var lines = new List<InfoLine>();
        bool inSummary = true;
        foreach (var raw in (text ?? "").Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                inSummary &= summary.Count == 0;
                continue;
            }
            var parsed = ParseLine(line);
            if (inSummary && (parsed.Kind == InfoLineKind.Text || summary.Count == 0))
                summary.Add(line);
            else
            {
                inSummary = false;
                lines.Add(parsed);
            }
        }
        return new InfoText(string.Join("\n", summary), lines);
    }

    private static InfoLine ParseLine(string line)
    {
        if (line.Length > 2 && line[1] == ' ')
        {
            var rest = line[2..].TrimStart();
            switch (line[0])
            {
                case '+': return new(InfoLineKind.Pro, null, rest);
                case '-' or '–' or '−': return new(InfoLineKind.Con, null, rest);
                case '•': return new(InfoLineKind.Bullet, null, rest);
            }
        }
        return Labeled.Match(line) is { Success: true } m
            ? new(InfoLineKind.Labeled, m.Groups[1].Value, m.Groups[2].Value)
            : new(InfoLineKind.Text, null, line);
    }
}

/// <summary>
///     Help for a setting: <c>control.WithInfo(Locale.XyzInfo)</c> in code or <c>ext:Info.Key="XyzInfo"</c> in XAML.
///     Sets the tooltip (summary) and, when the text has more than a summary, puts an info glyph behind the
///     setting's title; the glyph or F1 (while the mouse is over the setting) opens the full explanation.
/// </summary>
public static class Info
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(Info), new PropertyMetadata(null, OnTextChanged));

    /// <summary>Locale key of the info text (for XAML).</summary>
    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached(
        "Key", typeof(string), typeof(Info),
        new PropertyMetadata(null, (d, e) => d.SetValue(TextProperty, e.NewValue is string key ? Locale.GetString(key) : null)));

    /// <summary>The element showing the setting's name when it is not part of the control itself (key-bind rows).</summary>
    public static readonly DependencyProperty TitleProperty = DependencyProperty.RegisterAttached(
        "Title", typeof(FrameworkElement), typeof(Info));

    private static readonly DependencyProperty GlyphProperty = DependencyProperty.RegisterAttached(
        "Glyph", typeof(FrameworkElement), typeof(Info));

    static Info()
    {
        EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewKeyDownEvent, new KeyEventHandler(OnWindowKeyDown));
    }

    public static string? GetText(DependencyObject d) => (string?)d.GetValue(TextProperty);
    public static void SetText(DependencyObject d, string? value) => d.SetValue(TextProperty, value);
    public static string? GetKey(DependencyObject d) => (string?)d.GetValue(KeyProperty);
    public static void SetKey(DependencyObject d, string? value) => d.SetValue(KeyProperty, value);
    public static FrameworkElement? GetTitle(DependencyObject d) => (FrameworkElement?)d.GetValue(TitleProperty);
    public static void SetTitle(DependencyObject d, FrameworkElement? value) => d.SetValue(TitleProperty, value);

    public static T WithInfo<T>(this T element, string info, FrameworkElement? title = null) where T : FrameworkElement
    {
        if (title != null) SetTitle(element, title);
        SetText(element, info);
        return element;
    }

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;
        var info = InfoText.Parse(e.NewValue as string);
        element.ToolTip = BuildToolTip(info);
        if (GetTitle(element) is { } title && !ReferenceEquals(title, element))
            title.ToolTip = BuildToolTip(info);
        if (!info.HasDetails) return;
        if (element.IsLoaded) AttachGlyph(element);
        else element.Loaded += (_, _) => AttachGlyph(element);
    }

    private static object? BuildToolTip(InfoText info)
    {
        if (info.Summary.Length == 0) return null;
        var block = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 380 };
        block.Inlines.Add(new Run(info.Summary));
        if (info.HasDetails)
        {
            block.Inlines.Add(new LineBreak());
            block.Inlines.Add(new Run(Locale.InfoMoreHint) { FontSize = 11, FontStyle = FontStyles.Italic });
        }
        return block;
    }

    /// <summary>Name of the setting, as shown in its title.</summary>
    public static string TitleTextOf(FrameworkElement element) => TitleOf(element) switch
    {
        TextBlock t => t.Text,
        ContentControl { Content: string s } => s,
        _ => element is AKeyChanger k ? k.Text : "",
    };

    private static FrameworkElement? TitleOf(FrameworkElement element) => GetTitle(element) ?? element switch
    {
        TextBlock or Label => element,
        ASlider s => s.SliderTitle,
        AToggle t => t.ToggleTitle,
        ADropdown d => d.DropdownTitle,
        AFileLocator f => f.DropdownTitle,
        AColorChanger c => c.ColorChangerTitle,
        APButton b => b.ButtonTitle,
        AKeyChanger k => k.Changer.FindName("TitleLabel") as FrameworkElement,
        _ => null,
    };

    // The glyph sits in the title's grid cell behind an invisible copy of the title text, so it follows the text
    // without touching the control templates and stays clickable above click-through overlays (toggle, button).
    private static void AttachGlyph(FrameworkElement element)
    {
        if (element.GetValue(GlyphProperty) != null) return;
        var title = TitleOf(element);
        if (title?.Parent is not Panel parent) return;

        var padding = title is Control c ? c.Padding : title is TextBlock tb ? tb.Padding : default;
        var spacer = new TextBlock
        {
            Opacity = 0,
            FontFamily = (FontFamily)title.GetValue(TextBlock.FontFamilyProperty),
            FontSize = (double)title.GetValue(TextBlock.FontSizeProperty),
            FontWeight = (FontWeight)title.GetValue(TextBlock.FontWeightProperty),
        };
        spacer.SetBinding(TextBlock.TextProperty, new Binding(title is TextBlock ? "Text" : "Content") { Source = title });

        var icon = new TextBlock
        {
            Text = "",
            FontFamily = new FontFamily("Segoe Fluent Icons,Segoe MDL2 Assets"),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
        };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "FluentTextTertiary");
        var glyph = new Border
        {
            Background = System.Windows.Media.Brushes.Transparent,
            Padding = new Thickness(5, 0, 5, 0),
            Cursor = Cursors.Hand,
            Child = icon,
            ToolTip = Locale.InfoMoreHint,
        };
        glyph.MouseEnter += (_, _) => icon.SetResourceReference(TextBlock.ForegroundProperty, "FluentAccent");
        glyph.MouseLeave += (_, _) => icon.SetResourceReference(TextBlock.ForegroundProperty, "FluentTextTertiary");
        glyph.MouseLeftButtonDown += (_, e) => e.Handled = true;
        glyph.MouseLeftButtonUp += (_, e) => { e.Handled = true; ShowDialog(element); };

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = title.VerticalAlignment == VerticalAlignment.Stretch ? VerticalAlignment.Center : title.VerticalAlignment,
            Margin = new Thickness(title.Margin.Left + padding.Left, title.Margin.Top + padding.Top, 0, title.Margin.Bottom + padding.Bottom),
        };
        spacer.IsHitTestVisible = false;
        row.Children.Add(spacer);
        row.Children.Add(glyph);
        row.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(UIElement.Visibility)) { Source = title });

        if (parent is Grid)
        {
            Grid.SetRow(row, Grid.GetRow(title));
            Grid.SetColumn(row, Grid.GetColumn(title));
            Grid.SetRowSpan(row, Grid.GetRowSpan(title));
            Grid.SetColumnSpan(row, Grid.GetColumnSpan(title));
            parent.Children.Add(row);
        }
        else
        {
            int index = parent.Children.IndexOf(title);
            parent.Children.RemoveAt(index);
            var cell = new Grid();
            DockPanel.SetDock(cell, DockPanel.GetDock(title));
            cell.Children.Add(title);
            cell.Children.Add(row);
            parent.Children.Insert(index, cell);
        }
        element.SetValue(GlyphProperty, glyph);
    }

    private static void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.F1) return;
        var start = Mouse.DirectlyOver as DependencyObject ?? Keyboard.FocusedElement as DependencyObject;
        for (var d = start; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is FrameworkElement fe && InfoText.Parse(GetText(fe)).HasDetails)
            {
                e.Handled = true;
                ShowDialog(fe);
                return;
            }
        }
    }

    public static void ShowDialog(FrameworkElement element) =>
        MessageDialog.Show("", TitleTextOf(element) is { Length: > 0 } name ? name : Locale.Title,
            owner: Window.GetWindow(element), body: BuildContent(InfoText.Parse(GetText(element))));

    /// <summary>The explanation as shown in the dialog: summary, then the detail lines with small markers.</summary>
    public static FrameworkElement BuildContent(InfoText info)
    {
        var panel = new StackPanel();
        panel.Children.Add(Paragraph(null, null, info.Summary, "FluentTextPrimary", new Thickness(0, 0, 0, 8)));
        foreach (var line in info.Lines)
        {
            panel.Children.Add(line.Kind switch
            {
                InfoLineKind.Pro => Paragraph("+", Color.FromRgb(0x3F, 0xB9, 0x50), line.Text),
                InfoLineKind.Con => Paragraph("−", Color.FromRgb(0xE5, 0x53, 0x4B), line.Text),
                InfoLineKind.Bullet => Paragraph("•", null, line.Text),
                InfoLineKind.Labeled => Paragraph(null, null, line.Text, label: line.Label),
                _ => Paragraph(null, null, line.Text),
            });
        }
        return new ScrollViewer
        {
            Content = panel,
            MaxHeight = 460,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 0, 0, 14),
        };
    }

    private static FrameworkElement Paragraph(string? marker, Color? markerColor, string text,
        string brushKey = "FluentTextSecondary", Thickness? margin = null, string? label = null)
    {
        var block = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Segoe UI Variable Text"),
            FontSize = 13,
            LineHeight = 18,
            Margin = margin ?? new Thickness(0, 0, 0, 5),
        };
        block.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        if (label != null)
        {
            var head = new Run(label + ": ") { FontWeight = FontWeights.SemiBold };
            head.SetResourceReference(TextElement.ForegroundProperty, "FluentTextPrimary");
            block.Inlines.Add(head);
        }
        block.Inlines.Add(new Run(text));
        if (marker == null) return block;

        var mark = new TextBlock { Text = marker, Width = 16, FontSize = 13, FontWeight = FontWeights.Bold, LineHeight = 18 };
        if (markerColor is { } color) mark.Foreground = new SolidColorBrush(color);
        else mark.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        var dock = new DockPanel();
        DockPanel.SetDock(mark, Dock.Left);
        dock.Children.Add(mark);
        dock.Children.Add(block);
        return dock;
    }
}
