using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Forms;
using PowerAim.Input;
using PowerAim.Input.Contracts;
using PowerAim.Other;
using PowerAim.Types;
using Nextended.Core;
using Nextended.Core.Extensions;
using Nextended.UI.Input;
using Nextended.UI.Input.Gamepad;

namespace PowerAim.Config;

public class ActionTrigger : EditableNotificationObject
{
    private string _matchProcess = "";

    public ActionTrigger()
    {
        Id = Guid.NewGuid().ToFormattedId();
        AppConfig.ConfigLoaded += (sender, args) => DetectChanges();
    }

    private void DetectChanges()
    {
        if (AppConfig.Current?.ToggleState != null)
        {
            AppConfig.Current.ToggleState.PropertyChanged -= OnToogleStateChange;
            AppConfig.Current.ToggleState.PropertyChanged += OnToogleStateChange;
        }
    }

    private void OnToogleStateChange(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppConfig.Current.ToggleState.AutoTrigger) or nameof(AppConfig.Current.ToggleState.GlobalActive))
            RaisePropertyChanged(nameof(IsActive));
    }


    private StoredInputBinding[] _originalActions;
    private StoredInputBinding[] _originalKeys;
    private StoredInputBinding[] _originalAntiKeys;
    private OcrTriggerCondition[] _originalOcrConditions;
    private OcrConditionGroup? _originalOcrConditionTree;
    private OcrConditionGroup? _originalAntiOcrConditionTree;

    public override void BeginEdit()
    {
        _originalActions = Actions?.ToArray() ?? [];
        _originalKeys = TriggerKeys?.ToArray() ?? [];
        _originalAntiKeys = AntiTriggerKeys?.ToArray() ?? [];
        // Deep-copy: the editor mutates condition rows in place, so a shallow snapshot wouldn't revert.
        _originalOcrConditions = OcrConditions?.Select(c => c.Clone()).ToArray() ?? [];
        _originalOcrConditionTree     = (OcrConditionGroup)OcrConditionTree.Clone();
        _originalAntiOcrConditionTree = (OcrConditionGroup)AntiOcrConditionTree.Clone();
        base.BeginEdit();
    }

    public override void CancelEdit()
    {
        base.CancelEdit();
        TriggerKeys = new ObservableCollection<StoredInputBinding>(_originalKeys);
        AntiTriggerKeys = new ObservableCollection<StoredInputBinding>(_originalAntiKeys);
        Actions = new ObservableCollection<StoredInputBinding>(_originalActions);
        OcrConditions = new ObservableCollection<OcrTriggerCondition>(_originalOcrConditions);
        if (_originalOcrConditionTree     != null) OcrConditionTree     = (OcrConditionGroup)_originalOcrConditionTree.Clone();
        if (_originalAntiOcrConditionTree != null) AntiOcrConditionTree = (OcrConditionGroup)_originalAntiOcrConditionTree.Clone();
    }

    protected override void RaisePropertyChanged(string propertyName)
    {
        if (propertyName is not nameof(Description))
            RaisePropertyChanged(nameof(Description));
        base.RaisePropertyChanged(propertyName);
    }

    public string Id { get; set; }

    /// <summary>Independent copy for trying variants: new id, name + copy suffix, disabled.</summary>
    public ActionTrigger Duplicate()
    {
        var copy = ConfigCopy.Clone(this);
        copy.Id = Guid.NewGuid().ToFormattedId();
        copy.Name = Name + Locale.CopySuffix;
        copy.Enabled = false; // same keys as the original: it must not fire next to it
        return copy;
    }

    public KeyOperator TriggerKeysOperator
    {
        get;
        set => SetProperty(ref field, value);
    }

    public KeyOperator AntiTriggerKeysOperator
    {
        get;
        set => SetProperty(ref field, value);
    }

    public TriggerExecutionMode ExecutionMode
    {
        get;
        set => SetProperty(ref field, value);
    } = TriggerExecutionMode.Simultaneous;

    public bool NeedsDetection
    {
        get;
        set => SetProperty(ref field, value);
    } = true;

    /// <summary>The colour the ESP outlines this trigger's areas in.</summary>
    public System.Windows.Media.Color AreaColor
    {
        get;
        set => SetProperty(ref field, value);
    } = AI.EspAreas.TriggerDefault;

    /// <summary>This trigger reacts only to detections with at least this confidence (percent).</summary>
    public double MinConfidence
    {
        get;
        set => SetProperty(ref field, Math.Clamp(value, 1, 100));
    } = AI.DetectionConfidence.Default;

    /// <summary>
    /// Name of your trigger
    /// </summary>
    public string Name
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                RaisePropertyChanged(nameof(IsValid));
                RaisePropertyChanged(nameof(IsActive));
            }
        }
    }

    /// <summary>
    /// Trigger is enabled
    /// </summary>
    public bool Enabled
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                RaisePropertyChanged(nameof(IsActive));
        }
    }

    /// <summary>
    ///When charge mode is enabled the <see cref="Action"/> will we pressed down when a prediction is available and released when the prediction is intersecting based on your <see cref="ExecutionIntersectionCheck"/>
    /// </summary>
    public bool ChargeMode
    {
        get;
        set => SetProperty(ref field, value);
    }


    /// <summary>
    /// Keys that will ensure not hold before trigger is executed
    /// </summary>
    public ObservableCollection<StoredInputBinding> Actions
    {
        get;
        set
        {
            if(field != null)
                field.CollectionChanged -= RaiseValidChange;
            if (SetProperty(ref field, value))
            {
                value.CollectionChanged += RaiseValidChange;
                RaiseValidChange(null, null);
            }
        }
    } = [MouseButtons.Left, GamepadSlider.RightTrigger];

    private void RaiseValidChange(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RaisePropertyChanged(nameof(IsValid));
        RaisePropertyChanged(nameof(IsActive));
    }

    /// <summary>
    /// Keys that needs to hold before trigger is executed
    /// </summary>
    public ObservableCollection<StoredInputBinding> TriggerKeys
    {
        get;
        set => SetProperty(ref field, value);
    } = new();

    /// <summary>
    /// Keys that will ensure not hold before trigger is executed
    /// </summary>
    public ObservableCollection<StoredInputBinding> AntiTriggerKeys
    {
        get;
        set => SetProperty(ref field, value);
    } = new();

    /// <summary>
    ///     Optional OCR gates: the trigger only fires while every condition holds against the live
    ///     <see cref="PowerAim.AI.OcrService.Latest"/> reading (e.g. ammo &gt; 5). Only enforced
    ///     when the OCR engine is enabled; empty = no OCR gating.
    /// </summary>
    public ObservableCollection<OcrTriggerCondition> OcrConditions
    {
        get;
        set => SetProperty(ref field, value);
    } = new();

    /// <summary>
    ///     Grouped OCR gate (AND/OR-able tree). Replaces the old flat <see cref="OcrConditions"/>
    ///     list — that property is kept for JSON-config back-compat and migrated into this tree on
    ///     first load (see <see cref="EnsureTreeMigrated"/>). The trigger only fires while
    ///     <see cref="OcrConditionTree"/>.Evaluate(…) returns true. Empty tree (default) imposes
    ///     no constraint.
    /// </summary>
    public OcrConditionGroup OcrConditionTree
    {
        get;
        set => SetProperty(ref field, value);
    } = new();

    /// <summary>
    ///     Inverted OCR gate. When this tree evaluates to true, the trigger is BLOCKED — mirrors
    ///     <see cref="AntiTriggerKeys"/> semantics but for OCR. Lets users express "fire when
    ///     ammo > 5 EXCEPT when weapon is the knife" by putting the weapon check here.
    /// </summary>
    public OcrConditionGroup AntiOcrConditionTree
    {
        get;
        set => SetProperty(ref field, value);
    } = new();

    /// <summary>
    ///     One-shot migration from the legacy flat <see cref="OcrConditions"/> list into the new
    ///     <see cref="OcrConditionTree"/>. Idempotent: only seeds when the tree is empty AND the
    ///     legacy list has entries. Called from <see cref="AppConfig.Load"/> after deserialization.
    /// </summary>
    public void EnsureTreeMigrated()
    {
        if (!OcrConditionTree.IsEmpty) return;
        if (OcrConditions == null || OcrConditions.Count == 0) return;
        foreach (var leaf in OcrConditions)
        {
            OcrConditionTree.Children.Add(new OcrConditionLeaf
            {
                RegionName = leaf.RegionName,
                Comparison = leaf.Comparison,
                Value = leaf.Value,
            });
        }
    }

    /// <summary>
    /// The execution check must hold without interruption for this long (ms) before the trigger fires —
    /// stops accidental shots while sweeping past a target. 0 = fire on the first frame.
    /// </summary>
    public double DwellMs
    {
        get;
        set => SetProperty(ref field, Math.Max(0, value));
    }

    /// <summary>
    /// Keep the action keys pressed for as long as the execution check holds and release them on the
    /// first frame it doesn't (full-auto fire). The break time then applies after the release.
    /// </summary>
    public bool HoldWhileTrue
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Delay before trigger is executed
    /// </summary>
    public double Delay
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// If the trigger was executed it needs to wait for the break time before it will be executed again
    /// </summary>
    public double BreakTime
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Intersection check for the detected object before trigger is executed
    /// </summary>
    public TriggerCheck BeginIntersectionCheck
    {
        get;
        set => SetProperty(ref field, value);
    }

    /// <summary>
    /// Intersection area for the detected object before trigger is executed only if <see cref="ExecutionIntersectionCheck"/> is set to <see cref="TriggerCheck.HeadIntersectingCenter"/>
    /// </summary>
    public RelativeRect BeginIntersectionArea
    {
        get;
        set => SetProperty(ref field, value);
    }


    /// <summary>
    /// Intersection check for the detected object before trigger is executed
    /// </summary>
    public TriggerCheck ExecutionIntersectionCheck
    {
        get;
        set => SetProperty(ref field, value);
    } = TriggerCheck.HeadIntersectingCenter;

    /// <summary>
    /// Intersection area for the detected object before trigger is executed only if <see cref="ExecutionIntersectionCheck"/> is set to <see cref="TriggerCheck.HeadIntersectingCenter"/>
    /// </summary>
    public RelativeRect ExecutionIntersectionArea
    {
        get;
        set => SetProperty(ref field, value);
    } = RelativeRect.Default;

    /// <summary>
    ///     Condition for <see cref="TriggerCheck.Rule"/>, evaluated per target every frame, e.g.
    ///     <c>head_hit &gt;= 0.8</c>. The head area is this check's intersection area. See <see cref="AI.Rules.TargetScope"/>.
    /// </summary>
    public string HitRule
    {
        get;
        set => SetProperty(ref field, value ?? "");
    } = "head_hit >= 0.8";

    /// <summary>The plain-language description <see cref="HitRule"/> was written from (kept for editing).</summary>
    public string HitRuleDescription
    {
        get;
        set => SetProperty(ref field, value ?? "");
    } = "";

    /// <summary>Input lag + game tick in ms: how far ahead a moving target is predicted for head_hit / body_hit.</summary>
    public double ShotLatencyMs
    {
        get;
        set => SetProperty(ref field, value);
    } = 60;

    /// <summary>Weapon spread / aim jitter in model pixels, the base error of the hit probability.</summary>
    public double AimSpreadPx
    {
        get;
        set => SetProperty(ref field, value);
    } = 4;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool UsesRule => BeginIntersectionCheck == TriggerCheck.Rule || ExecutionIntersectionCheck == TriggerCheck.Rule;

    public bool IsValid => !string.IsNullOrWhiteSpace(Name) && Actions.Any(a => a is { IsValid: true });
    /// <summary>
    ///     Optional process-name pattern (wildcard / pipe-separated) that scopes this trigger
    ///     to a specific game. Empty (default) = active in every process. Matched via
    ///     <see cref="PowerAim.Class.ProcessMatcher"/> against the currently focused process.
    ///     Only consulted when <see cref="ActiveProcessSettings.AutoSwitchProfile"/> is on.
    /// </summary>
    public string MatchProcess
    {
        get => _matchProcess;
        set => SetProperty(ref _matchProcess, value ?? "");
    }

    /// <summary>
    ///     True when the trigger should fire right now: must be valid, enabled, AutoTrigger
    ///     toggle on, and (if Auto-Switch-Profile is enabled) the foreground process must
    ///     match <see cref="MatchProcess"/>.
    /// </summary>
    public bool IsActive =>
        IsValid &&
        Enabled &&
        AppConfig.Current.ToggleState.AutoTrigger &&
        ProcessMatchesIfFilterEnabled();

    private bool ProcessMatchesIfFilterEnabled() => PowerAim.Class.ProcessMatcher.FocusedProcessMatches(_matchProcess);
    public string Description => this.GetDescription();

}
