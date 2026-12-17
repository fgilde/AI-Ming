using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using PowerAim;
using PowerAim.Config;
using PowerAim.Extensions;
using PowerAim.Other;
using PowerAim.UI.Visuality;
using Nextended.UI.WPF.Extensions;

using PowerAim.AI;
using PowerAim.AI.Aiming;

namespace PowerAim.UI.UILibrary
{
    /// <summary>
    ///     Editor form for a single <see cref="AimProfile"/>. Hosted by the in-window aim edit page
    ///     (analog to <see cref="AntiRecoilProfileEdit"/>). The tuning sliders/toggles are populated
    ///     from code-behind (reusing AddSlider/AddToggle + BindTo). A preset dropdown at the top
    ///     overwrites the tuning fields after a confirmation.
    /// </summary>
    public partial class AimProfileEdit : UserControl, INotifyPropertyChanged
    {
        public static readonly DependencyProperty ProfileProperty =
            DependencyProperty.Register(nameof(Profile), typeof(AimProfile), typeof(AimProfileEdit),
                new PropertyMetadata(null, OnProfileChanged));

        public AimProfile? Profile
        {
            get => (AimProfile?)GetValue(ProfileProperty);
            set => SetValue(ProfileProperty, value);
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private bool _suppressPreset;
        private bool _buildingTunePanel;
        private AimProfile? _boundProfile;
        private PropertyChangedEventHandler? _tuneHandler;

        public AimProfileEdit()
        {
            InitializeComponent();
            DataContext = this;
        }

        private static void OnProfileChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not AimProfileEdit self) return;

            if (self._boundProfile != null && self._tuneHandler != null)
                self._boundProfile.PropertyChanged -= self._tuneHandler;
            self._boundProfile = self.Profile;
            self._tuneHandler = (s, ev) =>
            {
                if (ev.PropertyName is nameof(AimProfile.RandomAimPoint) or nameof(AimProfile.AdditionalOffsetX) or nameof(AimProfile.AdditionalOffsetY))
                    self.Dispatcher.BeginInvoke(new Action(self.UpdateAimPointStatus));
                if (ev.PropertyName is nameof(AimProfile.SmartAim)
                    or nameof(AimProfile.UseTargetTracking)
                    or nameof(AimProfile.SmoothingMode)
                    or nameof(AimProfile.AimEngine)
                    or nameof(AimProfile.DynamicOffset)
                    or nameof(AimProfile.UseTargetRule)
                    or nameof(AimProfile.PoseTarget))
                {
                    self.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (self._buildingTunePanel) return;
                        try { self.BuildTunePanel(); }
                        catch (Exception ex) { ReportError("BuildTunePanel", ex); }
                    }), System.Windows.Threading.DispatcherPriority.Background);
                }
            };
            if (self.Profile != null)
                self.Profile.PropertyChanged += self._tuneHandler;

            // Never build controls inside a DP callback — defer to Loaded priority so navigation
            // can complete and the UI stays responsive.
            self.Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    self.BuildTunePanel();
                    self.PopulateAimKeyBinder();
                    self.PopulatePresetCombo();
                    self.PopulateOcrRegionCombo();
                    self.PropertyChanged?.Invoke(self, new PropertyChangedEventArgs(nameof(Profile)));
                }
                catch (Exception ex)
                {
                    ReportError("AimProfileEdit init", ex);
                }
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        // A part of the editor failed to build: tell the user (it would otherwise just look empty) and log it.
        private static void ReportError(string context, Exception ex)
        {
            AppDebugLog.Exception("AimProfileEdit", ex, context);
            new NoticeBar(string.Format(Locale.ErrorFormat, ex.Message), 5000).Show();
        }

        private void PopulatePresetCombo()
        {
            if (PresetCombo == null) return;
            _suppressPreset = true;
            var items = new List<string> { Locale.AimPresetChoose };
            items.AddRange(AimPreset.All.Select(p => p.DisplayName));
            PresetCombo.ItemsSource = items;
            PresetCombo.SelectedIndex = 0;
            _suppressPreset = false;
        }

        public void PopulateOcrRegionCombo()
        {
            if (OcrRegionCombo == null) return;
            var regions = AppConfig.Current?.OcrSettings?.Regions;
            var names = regions == null
                ? new List<string>()
                : regions.Select(r => r.Name ?? "").Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList();
            OcrRegionCombo.ItemsSource = names;
            if (Profile != null && !string.IsNullOrEmpty(Profile.OcrRegionName) && names.Contains(Profile.OcrRegionName))
                OcrRegionCombo.SelectedItem = Profile.OcrRegionName;
        }

        /// <summary>
        ///     Build the per-profile aim-key binder (hold-to-aim) once per profile load. Kept out of
        ///     <see cref="BuildTunePanel"/> so it isn't rebuilt (and any in-progress recording lost)
        ///     every time a tuning toggle flips. Binds the same <see cref="MultiKeyChanger"/> used for
        ///     the global aim key to this profile's own <see cref="AimProfile.AimKeyBindings"/>.
        /// </summary>
        private void PopulateAimKeyBinder()
        {
            if (AimKeyPanel == null || Profile == null) return;
            AimKeyPanel.Children.Clear();
            // MultiKeyChanger reads MainWindow.Instance.BindingManager — require a live instance.
            if (MainWindow.Instance?.BindingManager == null)
            {
                AimKeyPanel.Children.Add(new System.Windows.Controls.TextBlock
                {
                    Text = Locale.AimKeyBinderUnavailable,
                    Opacity = 0.7,
                    Margin = new Thickness(4)
                });
                return;
            }
            try
            {
                AimKeyPanel.AddMultiKeyChanger(Locale.AimProfileAimKey, Locale.AimProfileAimKeyHelp)
                    .BindTo(() => Profile!.AimKeyBindings)
                    .Changed += (_, _) => UpdateAimKeyWarning();
                AimKeyPanel.AddMultiKeyChanger(Locale.AimProfileOffGate, Locale.AimProfileOffGateHelp)
                    .BindTo(() => Profile!.OffGateBindings);
                UpdateAimKeyWarning();
            }
            catch (Exception ex)
            {
                ReportError("PopulateAimKeyBinder", ex);
                AimKeyPanel.Children.Add(new System.Windows.Controls.TextBlock
                {
                    Text = Locale.AimKeyBinderFailed,
                    Opacity = 0.7,
                    Margin = new Thickness(4)
                });
            }
        }

        /// <summary>
        ///     Show a warning when the profile has no aim key (it can never aim) or when one of its keys
        ///     is already used by another profile (holding it would make two profiles fight for the mouse).
        /// </summary>
        private void UpdateAimKeyWarning()
        {
            if (AimKeyWarning == null || Profile == null) return;

            if (!Profile.HasAimKey)
            {
                AimKeyWarning.Text = Locale.AimProfileNoKeyWarning;
                AimKeyWarning.Visibility = Visibility.Visible;
                return;
            }

            string? dupName = null;
            var profiles = AppConfig.Current?.AimSettings?.Profiles;
            if (profiles != null)
            {
                foreach (var other in profiles)
                {
                    if (ReferenceEquals(other, Profile) || other.Id == Profile.Id) continue;
                    bool shares = Profile.AimKeyBindings.Any(k => k is { IsValid: true }
                                  && other.AimKeyBindings.Any(o => o is { IsValid: true } && o.Equals(k)));
                    if (shares) { dupName = string.IsNullOrWhiteSpace(other.Name) ? "—" : other.Name; break; }
                }
            }

            if (dupName != null)
            {
                AimKeyWarning.Text = string.Format(Locale.AimProfileDuplicateKeyWarning, dupName);
                AimKeyWarning.Visibility = Visibility.Visible;
            }
            else
            {
                AimKeyWarning.Visibility = Visibility.Collapsed;
            }
        }

        private void BuildTunePanel()
        {
            if (TunePanel == null || Profile == null) return;
            if (_buildingTunePanel) return;
            _buildingTunePanel = true;
            try
            {
            TunePanel.Children.Clear();

            TunePanel.AddToggle(Locale.SmartAimEnabled, t => t.WithInfo(Locale.SmartAimEnabledTooltip))
                .BindTo(() => Profile!.SmartAim);

            // Sensitivity: fine-grained for high-DPI mice (issue #10) — 0.001 steps, no snap, 4 decimals.
            // Applies in both modes (different formula), so it's always shown.
            // The model-based engine plans the move itself: sensitivity, speed and deadzone don't reach it.
            bool v2 = Profile!.SmartAim && Profile.AimEngine == PowerAim.AI.Aiming.AimEngine.V2;
            Dim(TunePanel.AddSlider(Locale.MouseSensitivity, Locale.Sensitivity, 0.001, 0.001, 0.0001, 1, false, 4, false).WithInfo(Locale.MouseSensitivityInfo)
                .BindTo(() => Profile!.Sensitivity), v2);

            // Extra gain past "full correction per frame" for setups where even max sensitivity is too
            // slow (high-DPI mouse + low in-game sensitivity — issue #10). 1 = off. Smart-path only.
            var speedSlider = TunePanel.AddSlider(Locale.AimSpeedMultiplier, "×", 0.5, 0.1, 1, 10, false, 1, false);
            speedSlider.WithInfo(Locale.AimSpeedMultiplierHint);
            speedSlider.BindTo(() => Profile!.AimSpeedMultiplier);
            Dim(speedSlider, v2 || !Profile.SmartAim);

            // Measure how far the game's view moves per unit of mouse input and apply a matching
            // sensitivity to THIS profile (re-added on request — the closed loop converges without it,
            // but calibration makes the slider game-independent instead of trial-and-error per game).
            TunePanel.AddButton(Locale.CalibrateSensitivity).WithInfo(Locale.CalibrateSensitivityInfo).Reader.Click += (_, _) =>
                new PowerAim.UI.Visuality.CalibrationWizardDialog
                {
                    Owner = System.Windows.Window.GetWindow(this),
                    TargetProfile = Profile,
                }.ShowDialog();

            // Smart-only tuning — hidden when SmartAim is off (the legacy path ignores these). The aim
            // path is "nearest detection + proportional move", with two opt-in, ego-immune layers:
            // aim-point smoothing (None/EMA/1€) and target tracking (stable identity + switch
            // hysteresis). Velocity lead is intentionally absent (broken in this closed loop).
            if (Profile!.SmartAim)
            {
                Dim(TunePanel.AddSlider(Locale.AimDeadzone, Locale.Pixels, 1, 1, 0, 20)
                    .InitWith(s => s.WithInfo(Locale.AimDeadzoneTooltip))
                    .BindTo(() => Profile!.DeadzonePx), v2);

                _buildingTunePanel = true;
                TunePanel.AddDropdown(Locale.AimEngineLabel, Profile!.AimEngine,
                    v => { if (!_buildingTunePanel) Profile!.AimEngine = v; }, d => d.WithInfo(Locale.AimEngineTooltip));
                TunePanel.AddSlider(Locale.AimLatencyCompensation, "ms", 5, 5, 0, 200, false, 0, false)
                    .InitWith(s => s.WithInfo(Locale.AimLatencyCompensationTooltip))
                    .BindTo(() => Profile!.LatencyCompensationMs);

                // Smoothing mode dropdown (replaces the old boolean that silently ran a fixed EMA).
                // The combo auto-selects its first item while populating, which synchronously raises the
                // item's Selected; _buildingTunePanel suppresses that spurious write so it can't clobber
                // SmoothingMode (and churn the profile's dirty state) during the build.
                _buildingTunePanel = true;
                // Movement path (Lerp = snappy/robotic direct aim)
                _buildingTunePanel = true;
                // Only the legacy mouse path shapes its move with this.
                Dim(TunePanel.AddDropdown(Locale.MovementPath, Profile!.MovementPathType,
                    v => { if (!_buildingTunePanel) Profile!.MovementPathType = v; }).WithInfo(Locale.MovementPathInfo), true);

                TunePanel.AddDropdown(Locale.AimSmoothing, Profile!.SmoothingMode,
                        new[] { AimSmoothingMode.None, AimSmoothingMode.Ema, AimSmoothingMode.OneEuro, AimSmoothingMode.Pid },
                        v => { if (!_buildingTunePanel) Profile!.SmoothingMode = v; },
                        toStringFn: SmoothingLabel).WithInfo(Locale.AimSmoothingInfo);

                // 1€ filter has two intuitive params — only meaningful (and only shown) in OneEuro mode.
                if (Profile!.SmoothingMode == AimSmoothingMode.OneEuro)
                {
                    TunePanel.AddSlider(Locale.AimSmoothingCutoff, Locale.Amount, 0.1, 0.1, 0.1, 10, false, 2, false)
                        .InitWith(s => s.WithInfo(Locale.AimSmoothingCutoffTooltip))
                        .BindTo(() => Profile!.OneEuroMinCutoff);
                    TunePanel.AddSlider(Locale.AimSmoothingBeta, Locale.Amount, 0.05, 0.05, 0, 5, false, 2, false)
                        .InitWith(s => s.WithInfo(Locale.AimSmoothingBetaTooltip))
                        .BindTo(() => Profile!.OneEuroBeta);
                }

                if (Profile!.SmoothingMode == AimSmoothingMode.Pid)
                {
                    TunePanel.AddSlider("PID Kp", Locale.Amount, 0.01, 0.01, 0.01, 5, false, 2, false).WithInfo(Locale.AimPidKpInfo)
                        .BindTo(() => Profile!.PidKp);
                    TunePanel.AddSlider("PID Ki", Locale.Amount, 0.01, 0.01, 0, 2, false, 2, false).WithInfo(Locale.AimPidKiInfo)
                        .BindTo(() => Profile!.PidKi);
                    TunePanel.AddSlider("PID Kd", Locale.Amount, 0.01, 0.01, 0, 2, false, 2, false).WithInfo(Locale.AimPidKdInfo)
                        .BindTo(() => Profile!.PidKd);
                }

                // How far the lock follows the same enemy before re-acquiring (issue #19). Applies in
                // both smart modes: sticky-nearest radius AND the tracking re-adopt radius.
                TunePanel.AddSlider(Locale.AimStickyRadius, Locale.Pixels, 10, 10, 40, 1200, false, 0, false)
                    .InitWith(s => s.WithInfo(Locale.AimStickyRadiusTooltip))
                    .BindTo(() => Profile!.StickyRadiusPx);

                TunePanel.AddToggle(Locale.AimTargetTracking, t => t.WithInfo(Locale.AimTargetTrackingTooltip))
                    .BindTo(() => Profile!.UseTargetTracking);
                if (Profile!.UseTargetTracking)
                {
                    TunePanel.AddSlider(Locale.AimCoastFrames, Locale.Amount, 1, 1, 1, 20)
                        .InitWith(s => s.WithInfo(Locale.AimCoastFramesTooltip))
                        .BindTo(() => Profile!.CoastFrames);
                    TunePanel.AddSlider(Locale.AimMinTrackedFrames, Locale.Amount, 1, 1, 0, 10)
                        .InitWith(s => s.WithInfo(Locale.AimMinTrackedFramesTooltip))
                        .BindTo(() => Profile!.MinTrackedFrames);
                    TunePanel.AddSlider(Locale.AimTrackConfidenceDecay, "ms", 10, 10, 0, 1000, false, 0, false)
                        .InitWith(s => s.WithInfo(Locale.AimTrackConfidenceDecayTooltip))
                        .BindTo(() => Profile!.TrackConfidenceDecayMs);
                    TunePanel.AddSlider(Locale.AimSwitchDelay, Locale.Amount, 1, 1, 1, 20)
                        .InitWith(s => s.WithInfo(Locale.AimSwitchDelayTooltip))
                        .BindTo(() => Profile!.SwitchFrames);
                }
            }
            else
            {
                // Legacy-path feel — moved here from the old global menu (the smart path uses
                // SmoothingMode + target tracking instead and ignores these).
                TunePanel.AddToggle(Locale.EMASmoothening).WithInfo(Locale.EMASmootheningInfo).BindTo(() => Profile!.EmaSmoothing);
                TunePanel.AddToggle(Locale.Predictions).WithInfo(Locale.PredictionsInfo).BindTo(() => Profile!.Predictions);
                _buildingTunePanel = true;
                _buildingTunePanel = true;
                Dim(TunePanel.AddDropdown(Locale.MovementPath, Profile!.MovementPathType,
                    v => { if (!_buildingTunePanel) Profile!.MovementPathType = v; }).WithInfo(Locale.MovementPathInfo),
                    AppConfig.Current?.DropdownState?.MouseMovementMethod == MouseMovementMethod.Gamepad);
                TunePanel.AddDropdown(Locale.PredictionMethod, Profile!.PredictionMethod,
                    v => { if (!_buildingTunePanel) Profile!.PredictionMethod = v; }).WithInfo(Locale.PredictionMethodInfo);
            }
            TunePanel.AddSlider(Locale.AimReactionDelay, "ms", 10, 10, 0, 500, false, 0, false)
                .InitWith(s => s.WithInfo(Locale.AimReactionDelayTooltip))
                .BindTo(() => Profile!.ReactionDelayMs);

            BuildTargetPanel();
            }
            finally
            {
                _buildingTunePanel = false;
            }
        }

        /// <summary>Greys a setting out while the current mode ignores it; its explanation stays reachable.</summary>
        private static T Dim<T>(T control, bool ignored) where T : FrameworkElement
        {
            if (!ignored) return control;
            control.IsEnabled = false;
            control.Opacity = 0.4;
            return control;
        }

        private System.Windows.Controls.TextBlock? _aimPointStatus;

        /// <summary>
        ///     Everything about the target in one card: what counts as one (confidence, classes, which first),
        ///     and where inside it the aim goes. A status text says in words what applies with these settings
        ///     and the loaded model; what the chosen aim point does not use is greyed out.
        /// </summary>
        private void BuildTargetPanel()
        {
            TargetPanel.Children.Clear();
            var plan = AimPointPlan.Of(Profile!, ModelKeypoints);

            // ---- what counts as a target
            TargetPanel.Children.Add(Caption(Locale.AimTargetWhat));
            TargetPanel.AddSlider(Locale.AIMinimumConfidence, $"{Locale.PercentSign} {Locale.Confidence}", 1, 1, 1, 100)
                .InitWith(s => s.WithInfo(Locale.AimMinConfidenceInfo))
                .BindTo(() => Profile!.MinConfidence);
            TargetPanel.AddButton(Locale.AimClassRules, b => b.WithInfo(Locale.AimClassRulesTooltip)).Reader.Click += (_, _) =>
            {
                PowerAim.UI.Visuality.ClassRulesDialog.ShowFor(Profile!, Window.GetWindow(this));
                UpdateAimPointStatus(); // a class anchor may have been set or removed
            };
            // Which enemy first: an optional target rule, written by hand, from a preset or from a description.
            TargetPanel.AddToggle(Locale.AimUseTargetRule, t => t.WithInfo(Locale.AimUseTargetRuleTooltip))
                .BindTo(() => Profile!.UseTargetRule);
            if (Profile!.UseTargetRule) // the editor is large: only there while the rule is used
            {
                var ruleEditor = new RuleEditor(PowerAim.AI.Rules.RuleKind.AimScore) { Margin = new Thickness(0, 0, 0, 8) };
                ruleEditor.SetBinding(RuleEditor.RuleProperty, new System.Windows.Data.Binding(nameof(AimProfile.TargetRule)) { Source = Profile, Mode = System.Windows.Data.BindingMode.TwoWay });
                ruleEditor.SetBinding(RuleEditor.DescriptionProperty, new System.Windows.Data.Binding(nameof(AimProfile.TargetRuleDescription)) { Source = Profile, Mode = System.Windows.Data.BindingMode.TwoWay });
                TargetPanel.Children.Add(ruleEditor);
            }

            // ---- where inside the target
            TargetPanel.Children.Add(Caption(Locale.AimTargetWhere));
            _aimPointStatus = new System.Windows.Controls.TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 4, 10) };
            _aimPointStatus.SetResourceReference(StyleProperty, "FluentBody");
            TargetPanel.Children.Add(_aimPointStatus);
            UpdateAimPointStatus();

            bool was = _buildingTunePanel;
            _buildingTunePanel = true; // the dropdown reports its start value while it is being filled
            TargetPanel.AddDropdown(Locale.AimPointSource, Profile!.PoseTarget, Enum.GetValues<PoseAimTarget>(),
                v => { if (!_buildingTunePanel) Profile!.PoseTarget = v; }, d => d.WithInfo(Locale.AimPointSourceInfo),
                v => v switch
                {
                    PoseAimTarget.Head => Locale.AimPointSourcePoseHead,
                    PoseAimTarget.Chest => Locale.AimPointSourcePoseChest,
                    _ => Locale.AimPointSourceRegion,
                });
            _buildingTunePanel = was;

            // The aim region and what works on it: not used while body points decide.
            Dim(TargetPanel.AddButton(Locale.EditAimRegion, b => b.WithInfo(Locale.EditAimRegionInfo)), plan.Pose)
                .Reader.Click += EditRegion_Click;
            Dim(TargetPanel.AddToggle(Locale.RandomAimPoint, t => t.WithInfo(Locale.RandomAimPointTooltip)), plan.Pose)
                .BindTo(() => Profile!.RandomAimPoint);
            TargetPanel.AddColorChanger(Locale.EspAreaColor).WithInfo(Locale.EspAreaColorInfo).BindTo(() => Profile!.AreaColor);
            Dim(TargetPanel.AddToggle(Locale.AimDynamicOffset, t => t.WithInfo(Locale.AimDynamicOffsetTooltip)), plan.Pose)
                .BindTo(() => Profile!.DynamicOffset);
            if (Profile!.DynamicOffset)
            {
                Dim(TargetPanel.AddSlider(Locale.AimDynamicMinArea, "%", 0.01, 0.01, 0, 5, false, 2, false)
                    .InitWith(s => s.WithInfo(Locale.AimDynamicMinAreaTooltip)), plan.Pose)
                    .BindTo(() => Profile!.DynamicMinAreaPct);
                Dim(TargetPanel.AddSlider(Locale.AimDynamicMaxArea, "%", 0.1, 0.1, 0.1, 50, false, 1, false)
                    .InitWith(s => s.WithInfo(Locale.AimDynamicMaxAreaTooltip)), plan.Pose)
                    .BindTo(() => Profile!.DynamicMaxAreaPct);
            }

            // Body points: only with a pose target, and only when the model delivers them.
            if (Profile!.PoseTarget != PoseAimTarget.Off)
                Dim(TargetPanel.AddSlider(Locale.AimKeypointConfidence, Locale.Amount, 0.05, 0.05, 0, 1, false, 2, false)
                    .InitWith(s => s.WithInfo(Locale.AimKeypointConfidenceTooltip)), plan.PoseWithoutKeypoints)
                    .BindTo(() => Profile!.KeypointMinConfidence);

            // Added last, whatever decided the point.
            TargetPanel.AddSlider(Locale.AimAdditionalOffsetX, Locale.Pixels, 1, 1, -100, 100, false, 0, false)
                .InitWith(s => s.WithInfo(Locale.AimAdditionalOffsetTooltip))
                .BindTo(() => Profile!.AdditionalOffsetX);
            TargetPanel.AddSlider(Locale.AimAdditionalOffsetY, Locale.Pixels, 1, 1, -100, 100, false, 0, false)
                .InitWith(s => s.WithInfo(Locale.AimAdditionalOffsetTooltip))
                .BindTo(() => Profile!.AdditionalOffsetY);
        }

        // Body points of the loaded model; 0 without a model or with one that is not a pose model.
        private static int ModelKeypoints => (FileManager.AIManager?.PredictionLogic as PredictionLogic)?.KeypointCount ?? 0;

        private static System.Windows.Controls.TextBlock Caption(string text)
        {
            var caption = new System.Windows.Controls.TextBlock { Text = text, Margin = new Thickness(4, 8, 0, 6) };
            caption.SetResourceReference(StyleProperty, "FluentCaption");
            return caption;
        }

        /// <summary>Says in words where this profile aims with its settings and the loaded model.</summary>
        private void UpdateAimPointStatus()
        {
            if (_aimPointStatus == null || Profile == null) return;
            var plan = AimPointPlan.Of(Profile, ModelKeypoints);
            var lines = new List<string>
            {
                plan.Pose ? (Profile.PoseTarget == PoseAimTarget.Head ? Locale.AimPointNowPoseHead : Locale.AimPointNowPoseChest)
                : plan.Random ? Locale.AimPointNowRandom
                : Locale.AimPointNowRegion,
            };
            if (plan.PoseWithoutKeypoints) lines.Add(Locale.AimPointNoKeypoints);
            if (plan.AnchorClasses.Count > 0) lines.Add(string.Format(Locale.AimPointAnchors, string.Join(", ", plan.AnchorClasses)));
            if (plan.DynamicOffset) lines.Add(Locale.AimPointDynamic);
            if (plan.HasAdditionalOffset) lines.Add(string.Format(Locale.AimPointOffset, Profile.AdditionalOffsetX, Profile.AdditionalOffsetY));
            _aimPointStatus.Text = string.Join("\n", lines);
        }

        private static string SmoothingLabel(AimSmoothingMode mode) => mode switch
        {
            AimSmoothingMode.None => Locale.AimSmoothingNone,
            AimSmoothingMode.Ema => Locale.AimSmoothingEma,
            AimSmoothingMode.OneEuro => Locale.AimSmoothingOneEuro,
            AimSmoothingMode.Pid => "PID",
            _ => mode.ToString(),
        };

        // ====================================================================== HANDLERS ====

        private void PresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressPreset || Profile == null) return;
            int idx = PresetCombo.SelectedIndex;
            if (idx <= 0) return; // placeholder
            var preset = AimPreset.All[idx - 1];

            var res = PowerAim.UI.Visuality.MessageDialog.Show(
                string.Format(Locale.AimPresetApplyConfirmFormat, preset.DisplayName),
                Locale.AimPreset,
                PowerAim.UI.Visuality.MessageDialog.DialogButtons.YesNo,
                PowerAim.UI.Visuality.MessageDialog.DialogIcon.Question,
                owner: Window.GetWindow(this),
                defaultResult: PowerAim.UI.Visuality.MessageDialog.DialogResult.Yes);

            if (res == PowerAim.UI.Visuality.MessageDialog.DialogResult.Yes)
            {
                preset.Apply(Profile);
                BuildTunePanel(); // re-read all controls from the new values
            }

            // Reset back to the placeholder — the profile is "custom" now, the dropdown isn't a mode.
            _suppressPreset = true;
            PresetCombo.SelectedIndex = 0;
            _suppressPreset = false;
        }

        private void OcrRegionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (Profile == null) return;
            if (OcrRegionCombo.SelectedItem is string name) Profile.OcrRegionName = name;
        }

        private void EditRegion_Click(object sender, RoutedEventArgs e)
        {
            if (Profile == null) return;
            new global::PowerAim.UI.Visuality.EditHeadArea(Profile.AimRegion, model => Profile.AimRegion = model.ToRelativeRect())
            { Owner = Window.GetWindow(this) }.Show();
        }

        private void EditRegions_Click(object sender, RoutedEventArgs e)
        {
            new PowerAim.UI.Visuality.OcrRegionsDialog { Owner = Window.GetWindow(this) }.ShowDialog();
            PopulateOcrRegionCombo();
        }

        private void EditDisengage_Click(object sender, RoutedEventArgs e)
        {
            if (Profile == null) return;
            new PowerAim.UI.Visuality.AimDisengageDialog
            {
                Rules = Profile.DisengageRules,
                Owner = Window.GetWindow(this)
            }.ShowDialog();
        }
    }
}