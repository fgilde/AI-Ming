using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PowerAim;
using PowerAim.Config;
using PowerAim.Extensions;
using PowerAim.Input;
using PowerAim.Types;
using PowerAim.UI.UILibrary;
using Nextended.Core.Extensions;
using PowerAim.UI.Visuality;
using Nextended.UI.Input;
using Nextended.UI.WPF.Extensions;

namespace PowerAim.UI.UILibrary
{
    /// <summary>
    /// Interaction logic for TriggerEdit.xaml
    /// </summary>
    public partial class TriggerEdit : UserControl
    {
        public InputBindingManager BindingManager => MainWindow.Instance.BindingManager;

        public ActionTrigger Trigger
        {
            get => (ActionTrigger)GetValue(TriggerProperty);
            set => SetValue(TriggerProperty, value);
        }

        public static readonly DependencyProperty TriggerProperty =
            DependencyProperty.Register(nameof(Trigger), typeof(ActionTrigger), typeof(TriggerEdit), new PropertyMetadata(null, TriggerChanged));

        private static void TriggerChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((TriggerEdit)d).TriggerChanged();
        }

        private void TriggerChanged()
        {
            UpdateDynamicUi();
        }

        private void UpdateDynamicUi()
        {
            IntersectionBox.RemoveAll();
            ChargeEnterIntersectionBox.RemoveAll();
            TimeSettings.RemoveAll();
            RulePanel.Children.Clear();
            ModePanel.RemoveAll();
            TriggerKeyOperator.RemoveAll();
            AntiTriggerKeyOperator.RemoveAll();

            if (Trigger == null) return;

            // Charge entry intersection: dropdown (col 0) + Configure-Area button (col 1)
            var beginDropdown = ChargeEnterIntersectionBox.AddDropdown<TriggerCheck>("", Trigger.BeginIntersectionCheck,
                check => Trigger.BeginIntersectionCheck = check).AsSimple();
            beginDropdown.HorizontalAlignment = HorizontalAlignment.Stretch;
            beginDropdown.VerticalAlignment = VerticalAlignment.Center;
            beginDropdown.Margin = new Thickness(0);
            Grid.SetColumn(beginDropdown, 0);
            AddConfigureAreaButton(ChargeEnterIntersectionBox,
                () => Trigger.ChargeMode && Trigger.BeginIntersectionCheck is TriggerCheck.HeadIntersectingCenter or TriggerCheck.Rule,
                nameof(Trigger.BeginIntersectionCheck),
                () => new EditHeadArea(Trigger.BeginIntersectionArea, model => Trigger.BeginIntersectionArea = model.ToRelativeRect()).Show());

            // Execution intersection: dropdown (col 0) + Configure-Area button (col 1)
            var execDropdown = IntersectionBox.AddDropdown<TriggerCheck>("", Trigger.ExecutionIntersectionCheck,
                check => Trigger.ExecutionIntersectionCheck = check).AsSimple();
            execDropdown.HorizontalAlignment = HorizontalAlignment.Stretch;
            execDropdown.VerticalAlignment = VerticalAlignment.Center;
            execDropdown.Margin = new Thickness(0);
            Grid.SetColumn(execDropdown, 0);
            AddConfigureAreaButton(IntersectionBox,
                () => Trigger.ExecutionIntersectionCheck is TriggerCheck.HeadIntersectingCenter or TriggerCheck.Rule,
                nameof(Trigger.ExecutionIntersectionCheck),
                () => new EditHeadArea(Trigger.ExecutionIntersectionArea, model => Trigger.ExecutionIntersectionArea = model.ToRelativeRect()).Show());

            BuildRulePanel();

            ConfidencePanel.AddSlider(Locale.AIMinimumConfidence, $"{Locale.PercentSign} {Locale.Confidence}", 1, 1, 1, 100).InitWith(slider =>
            {
                slider.BorderBrush = slider.Background = Brushes.Transparent;
                slider.WithInfo(Locale.TriggerMinConfidenceInfo);
            }).BindTo(() => Trigger.MinConfidence);

            // The colour the ESP outlines this trigger's areas in ("Show trigger areas").
            ConfidencePanel.AddColorChanger(Locale.EspAreaColor).InitWith(c => c.BorderBrush = c.Background = Brushes.Transparent)
                .WithInfo(Locale.EspAreaColorInfo).BindTo(() => Trigger.AreaColor);

            TimeSettings.AddSlider(Locale.AutoTriggerDelay, Locale.Seconds, 0.01, 0.1, 0.00, 5).InitWith(slider =>
            {
                slider.BorderBrush = slider.Background = Brushes.Transparent;
                slider.WithInfo(Locale.AutoTriggerDelayTooltip);
            }).BindTo(() => Trigger.Delay);
            TimeSettings.AddSlider(Locale.AutoTriggerBreakTime, Locale.Seconds, 0.01, 0.1, 0.0, 5).InitWith(slider =>
            {
                slider.BorderBrush = slider.Background = Brushes.Transparent;
                if (AppConfig.Current?.ToggleState?.ShowHelpTexts == true)
                    slider.WithInfo(Locale.AutoTriggerBreakTimeTooltip);
            }).BindTo(() => Trigger.BreakTime);
            TimeSettings.AddSlider(Locale.AutoTriggerDwell, "ms", 5, 5, 0, 500, false, 0, false).InitWith(slider =>
            {
                slider.BorderBrush = slider.Background = Brushes.Transparent;
                slider.WithInfo(Locale.AutoTriggerDwellTooltip);
            }).BindTo(() => Trigger.DwellMs);
            TimeSettings.AddToggle(Locale.AutoTriggerHoldWhileTrue, t =>
            {
                t.BorderBrush = t.Background = Brushes.Transparent;
                t.WithInfo(Locale.AutoTriggerHoldWhileTrueTooltip);
            }).BindTo(() => Trigger.HoldWhileTrue);

            ModePanel.AddDropdown("", Trigger.ExecutionMode,
                mode =>
                {
                    Trigger.ExecutionMode = mode;
                    TriggerActionsHelp.Text = mode switch
                    {
                        TriggerExecutionMode.Sequential => Locale.DescriptionTriggerActionsSequential,
                        TriggerExecutionMode.Simultaneous => Locale.DescriptionTriggerSimultaneous,
                        _ => ""
                    };
                }).WithInfo(Locale.TriggerExecutionModeInfo).AsSimple();

            TriggerKeyOperator.AddDropdown("", Trigger.TriggerKeysOperator,
                mode =>
                {
                    Trigger.TriggerKeysOperator = mode;
                    DescriptionTriggerKeys.Text = mode switch
                    {
                        KeyOperator.And => Locale.DescriptionTriggerKeys,
                        KeyOperator.Or => Locale.DescriptionTriggerKeysOr,
                        _ => ""
                    };
                }).AsSimple().SetProperties(m => m.MinWidth = 80);

            AntiTriggerKeyOperator.AddDropdown("", Trigger.AntiTriggerKeysOperator,
                mode =>
                {
                    Trigger.AntiTriggerKeysOperator = mode;
                    DescriptionAntiTriggerKeys.Text = mode switch
                    {
                        KeyOperator.And => Locale.DescriptionAntiTriggerKeys,
                        KeyOperator.Or => Locale.DescriptionAntiTriggerKeysOr,
                        _ => ""
                    };
                }).AsSimple().SetProperties(m => m.MinWidth = 80);

            // The new tree-based builders own their own lifecycle. Just point them at the trigger's
            // trees; everything else (rebuild on edit, leaf/group add, region picker repopulate)
            // lives inside OcrConditionBuilder.
            OcrConditionsBuilder.Group = Trigger.OcrConditionTree;
            AntiOcrConditionsBuilder.Group = Trigger.AntiOcrConditionTree;
        }

        // BuildOcrConditionsUi / BuildOcrConditionRow were the flat-list editors that lived
        // before the tree refactor. They're superseded by the in-place OcrConditionBuilder
        // controls in XAML — nothing should call these any more.
#pragma warning disable CS8321 // Local function is declared but never used
        private FrameworkElement BuildOcrConditionRow_Obsolete(OcrTriggerCondition cond, List<string> regionNames)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var regionCombo = new ComboBox
            {
                ItemsSource = regionNames,
                SelectedItem = regionNames.Contains(cond.RegionName) ? cond.RegionName : null,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            regionCombo.SelectionChanged += (_, _) => cond.RegionName = regionCombo.SelectedItem as string ?? "";
            Grid.SetColumn(regionCombo, 0);
            grid.Children.Add(regionCombo);

            var compCombo = new ComboBox
            {
                ItemsSource = Enum.GetValues<OcrComparison>(),
                SelectedItem = cond.Comparison,
                Margin = new Thickness(0, 0, 6, 0),
                MinWidth = 70,
                VerticalAlignment = VerticalAlignment.Center
            };
            compCombo.SelectionChanged += (_, _) =>
            {
                if (compCombo.SelectedItem is OcrComparison c) cond.Comparison = c;
            };
            Grid.SetColumn(compCombo, 1);
            grid.Children.Add(compCombo);

            var valueBox = new TextBox
            {
                Text = cond.Value,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            valueBox.TextChanged += (_, _) => cond.Value = valueBox.Text;
            Grid.SetColumn(valueBox, 2);
            grid.Children.Add(valueBox);

            var removeBtn = new Button
            {
                Content = new TextBlock
                {
                    Text = "",
                    FontFamily = new FontFamily("Segoe Fluent Icons,Segoe MDL2 Assets"),
                    FontSize = 12
                },
                Padding = new Thickness(8, 4, 8, 4),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = Locale.Delete
            };
            removeBtn.SetResourceReference(FrameworkElement.StyleProperty, "FluentStandardButton");
            removeBtn.Click += (_, _) => Trigger.OcrConditions.Remove(cond); // obsolete: superseded by OcrConditionBuilder
            Grid.SetColumn(removeBtn, 3);
            grid.Children.Add(removeBtn);

            return grid;
        }

        /// <summary>Rule editor + shot timing, shown while either check is "Rule / description".</summary>
        private void BuildRulePanel()
        {
            var title = new TextBlock { Text = Locale.RuleTriggerTitle, Margin = new Thickness(0, 0, 0, 4) };
            title.SetResourceReference(StyleProperty, "FluentCaption");
            RulePanel.Children.Add(title);

            var editor = new RuleEditor(PowerAim.AI.Rules.RuleKind.TriggerCondition);
            editor.SetBinding(RuleEditor.RuleProperty, new System.Windows.Data.Binding(nameof(ActionTrigger.HitRule)) { Source = Trigger, Mode = System.Windows.Data.BindingMode.TwoWay });
            editor.SetBinding(RuleEditor.DescriptionProperty, new System.Windows.Data.Binding(nameof(ActionTrigger.HitRuleDescription)) { Source = Trigger, Mode = System.Windows.Data.BindingMode.TwoWay });
            RulePanel.Children.Add(editor);

            RulePanel.AddSlider(Locale.RuleShotLatency, Locale.Milliseconds, 5, 10, 0, 250).InitWith(slider =>
            {
                slider.BorderBrush = slider.Background = Brushes.Transparent;
                slider.WithInfo(Locale.RuleShotLatencyTooltip);
            }).BindTo(() => Trigger.ShotLatencyMs);
            RulePanel.AddSlider(Locale.RuleAimSpread, Locale.Pixels, 0.5, 1, 0, 30).InitWith(slider =>
            {
                slider.BorderBrush = slider.Background = Brushes.Transparent;
                slider.WithInfo(Locale.RuleAimSpreadTooltip);
            }).BindTo(() => Trigger.AimSpreadPx);

            // One handler at a time: a rebuild (or another trigger) replaces the previous subscription.
            if (_ruleSyncTrigger != null) _ruleSyncTrigger.PropertyChanged -= SyncRuleCard;
            _ruleSyncTrigger = Trigger;
            Trigger.PropertyChanged += SyncRuleCard;
            SyncRuleCard(null, new System.ComponentModel.PropertyChangedEventArgs(nameof(ActionTrigger.ExecutionIntersectionCheck)));
        }

        private ActionTrigger? _ruleSyncTrigger;

        private void SyncRuleCard(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(ActionTrigger.BeginIntersectionCheck) or nameof(ActionTrigger.ExecutionIntersectionCheck) && Trigger != null)
                RuleCard.Visibility = Trigger.UsesRule ? Visibility.Visible : Visibility.Collapsed;
        }

        public TriggerEdit()
        {
            InitializeComponent();
            DataContext = this;
        }

        private void AddConfigureAreaButton(Panel container, Func<bool> visiblePredicate, string trackedPropertyName, Action onClick)
        {
            var iconText = new TextBlock
            {
                Text = "",
                FontFamily = new FontFamily("Segoe Fluent Icons,Segoe MDL2 Assets"),
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center
            };
            var labelText = new TextBlock
            {
                Text = Locale.ConfigureHeadArea,
                Margin = new Thickness(8, 0, 2, 0),
                VerticalAlignment = VerticalAlignment.Center,
                FontFamily = new FontFamily("Segoe UI Variable Text"),
                FontSize = 13
            };
            var contentStack = new StackPanel { Orientation = Orientation.Horizontal };
            contentStack.Children.Add(iconText);
            contentStack.Children.Add(labelText);

            var btn = new System.Windows.Controls.Button
            {
                Content = contentStack,
                Margin = new Thickness(10, -10, 0, 0),
                Padding = new Thickness(12, 4, 12, 4),
                Height = 34,
                VerticalAlignment = VerticalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                ToolTip = Locale.ConfigureHeadAreaTooltip,
                Visibility = visiblePredicate() ? Visibility.Visible : Visibility.Collapsed
            };
            btn.SetResourceReference(FrameworkElement.StyleProperty, "FluentStandardButton");
            btn.Click += (_, _) => onClick();
            Trigger.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == trackedPropertyName || args.PropertyName == nameof(Trigger.ChargeMode))
                    btn.Visibility = visiblePredicate() ? Visibility.Visible : Visibility.Collapsed;
            };
            Grid.SetColumn(btn, 1);
            container.Children.Add(btn);
        }

        private void MultiKeyChanger_OnChanged(object? sender, EventArgs<ObservableCollection<StoredInputBinding>> e)
        {
            if (Trigger == null) return;
            ChargeModeDescription.Text = Locale.ChargeModeToolTip.FormatWith(string.Join(", ", Trigger.Actions.Where(t => t is {IsValid: true}).Select(t => t.Key)));
        }
    }
}
