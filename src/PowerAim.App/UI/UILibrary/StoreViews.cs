using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PowerAim.Other;
using PowerAim.UI.Visuality;

namespace PowerAim.UI.UILibrary;

/// <summary>The game's picture, or its name on a tinted tile when there is none (or it cannot be loaded).</summary>
internal static class StoreArt
{
    public static FrameworkElement Cover(StoreGame? game, string name, double width, double height, double radius)
    {
        var tile = new Grid
        {
            Width = width,
            Height = height,
            Clip = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius),
        };

        var placeholder = new Border();
        placeholder.SetResourceReference(Border.BackgroundProperty, "FluentAccent");
        tile.Children.Add(placeholder);
        tile.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)) });
        tile.Children.Add(new TextBlock
        {
            Text = name,
            Foreground = Brushes.White,
            FontWeight = FontWeights.SemiBold,
            FontSize = Math.Clamp(height / 3.2, 10, 30),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(4),
        });

        if (!string.IsNullOrEmpty(game?.Image) && Uri.TryCreate(game.Image, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps)
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = uri;
                bitmap.DecodePixelWidth = (int)Math.Min(920, width * 2);
                bitmap.EndInit();
                var image = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
                // No network, or the picture moved: the tile underneath stays.
                image.ImageFailed += (_, _) => image.Visibility = Visibility.Collapsed;
                tile.Children.Add(image);
            }
            catch { /* tile only */ }
        }
        return tile;
    }

    public static TextBlock Text(string text, double size = 12, double opacity = 1, bool bold = false, double top = 0)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            Opacity = opacity,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, top, 0, 0),
        };
        block.SetResourceReference(TextBlock.ForegroundProperty, "FluentTextPrimary");
        return block;
    }
}

/// <summary>All downloadable models of one game: a card with the game's picture that opens to the single files.</summary>
public sealed class StoreGameGroup : StackPanel
{
    private readonly StackPanel _rows = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(14, 0, 0, 4) };
    private readonly TextBlock _chevron = new() { FontFamily = new FontFamily("Segoe Fluent Icons,Segoe MDL2 Assets"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) };
    private readonly TextBlock _subtitle = StoreArt.Text("", 11.5, 0.7, top: 2);
    private readonly StoreGame? _game;
    private readonly string _name;

    public IEnumerable<ADownloadGateway> Rows => _rows.Children.OfType<ADownloadGateway>();

    public StoreGameGroup(StoreGame? game, string name, IEnumerable<ADownloadGateway> rows)
    {
        _game = game;
        _name = name;
        foreach (var row in rows)
        {
            row.Downloaded += Remove;
            _rows.Children.Add(row);
        }

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        texts.Children.Add(StoreArt.Text(name, 13.5, bold: true));
        texts.Children.Add(_subtitle);
        _chevron.SetResourceReference(TextBlock.ForegroundProperty, "FluentTextSecondary");

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(StoreArt.Cover(game, name, 118, 55, 4));
        Grid.SetColumn(texts, 1);
        grid.Children.Add(texts);
        Grid.SetColumn(_chevron, 2);
        grid.Children.Add(_chevron);

        var header = new Button
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(5),
            Margin = new Thickness(0, 0, 5, 5),
            Cursor = Cursors.Hand,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = grid,
        };
        header.SetResourceReference(StyleProperty, "FluentStandardButton");
        System.Windows.Automation.AutomationProperties.SetName(header, name);
        header.Click += (_, _) => Expanded = !Expanded;

        Children.Add(header);
        Children.Add(_rows);
        Expanded = false;
        UpdateSubtitle();
    }

    public bool Expanded
    {
        get => _rows.Visibility == Visibility.Visible;
        set
        {
            _rows.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            _chevron.Text = value ? "\xE70E" : "\xE70D";
        }
    }

    /// <summary>Shows the files (and the group) that match; a match on the game's name shows all of its files.</summary>
    public void Filter(string search)
    {
        bool wholeGame = search.Length > 0 && _name.Contains(search, StringComparison.OrdinalIgnoreCase);
        int shown = 0;
        foreach (var row in Rows)
        {
            bool match = search.Length == 0 || wholeGame || row.FileName.Contains(search, StringComparison.OrdinalIgnoreCase);
            row.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
            if (match) shown++;
        }
        Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
        Expanded = search.Length > 0 && shown > 0;
    }

    private void Remove(ADownloadGateway row)
    {
        _rows.Children.Remove(row);
        UpdateSubtitle();
        if (!Rows.Any()) (Parent as Panel)?.Children.Remove(this);
    }

    private void UpdateSubtitle()
        => _subtitle.Text = string.Format(Locale.StoreModelCount, Rows.Count())
                            + (_game?.Config != null ? " · " + Locale.StoreHasConfig : "");
}

public enum StoreChoice { Cancel, FileOnly, WithConfig }

/// <summary>What a store entry is, with the game's picture, before anything is downloaded.</summary>
public static class StoreDetailDialog
{
    /// <param name="fileName">The model (.onnx) or config (.cfg) the user clicked.</param>
    /// <param name="configAvailable">The game's config can be installed along with a model.</param>
    public static StoreChoice Show(Window? owner, StoreGame? game, string fileName, string source, bool configAvailable)
    {
        bool isConfig = fileName.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase);
        string name = game?.Name ?? System.IO.Path.GetFileNameWithoutExtension(fileName);

        var panel = new StackPanel { Width = 520, Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(StoreArt.Cover(game, name, 520, 243, 8));
        panel.Children.Add(StoreArt.Text(name, 19, bold: true, top: 14));
        panel.Children.Add(StoreArt.Text(fileName, 12, 0.7, top: 2));

        string about = StoreGame.Text(game?.About);
        if (about.Length > 0) panel.Children.Add(StoreArt.Text(about, 12.5, 0.9, top: 12));
        if (game is { Confidence: > 0 })
            panel.Children.Add(StoreArt.Text(string.Format(Locale.StoreDetailConfidence, game.Confidence), 12.5, 0.9, top: 6));
        panel.Children.Add(StoreArt.Text(string.Format(Locale.StoreDetailSource, source), 12, 0.6, top: 6));

        bool withConfig = isConfig || configAvailable;
        if (withConfig && game?.Config != null)
        {
            var box = new StackPanel();
            box.Children.Add(StoreArt.Text(string.Format(Locale.StoreDetailConfigTitle, game.Config), 13, bold: true));
            var points = new List<string> { Locale.StoreDetailConfigAim, Locale.StoreDetailConfigTrigger };
            string extras = StoreGame.Text(game.ConfigExtras);
            if (extras.Length > 0) points.Add(extras);
            points.Add(Locale.StoreDetailConfigRecoil);
            if (game.Model != null)
                points.Add(string.Equals(game.Model, fileName, StringComparison.OrdinalIgnoreCase) || isConfig
                    ? string.Format(Locale.StoreDetailConfigModel, game.Model)
                    : string.Format(Locale.StoreDetailOtherModel, game.Model));
            points.Add(Locale.StoreDetailConfigKeeps);
            foreach (var point in points)
                box.Children.Add(StoreArt.Text("•  " + point, 12.5, 0.9, top: 5));

            var card = new Border
            {
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 12),
                Margin = new Thickness(0, 14, 0, 0),
                Child = box,
            };
            card.SetResourceReference(Border.BackgroundProperty, "FluentSurface2");
            card.SetResourceReference(Border.BorderBrushProperty, "FluentStroke");
            panel.Children.Add(card);
        }

        if (isConfig || !configAvailable || game?.Config == null)
        {
            var result = MessageDialog.Show("", Locale.StoreDetailTitle, MessageDialog.DialogButtons.OKCancel,
                MessageDialog.DialogIcon.None, owner, body: panel, yesText: Locale.StoreBtnDownload);
            return result != MessageDialog.DialogResult.OK ? StoreChoice.Cancel
                : isConfig ? StoreChoice.WithConfig : StoreChoice.FileOnly;
        }

        return MessageDialog.Show("", Locale.StoreDetailTitle, MessageDialog.DialogButtons.YesNoCancel,
                MessageDialog.DialogIcon.None, owner, body: panel, yesText: Locale.StoreBtnBoth, noText: Locale.StoreBtnModel) switch
            {
                MessageDialog.DialogResult.Yes => StoreChoice.WithConfig,
                MessageDialog.DialogResult.No => StoreChoice.FileOnly,
                _ => StoreChoice.Cancel,
            };
    }
}
