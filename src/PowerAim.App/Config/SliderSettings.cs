using PowerAim.Input;
using PowerAim.Types;
using Nextended.UI.Input;

namespace PowerAim.Config;

/// <summary>How the magnifier upscales the zoomed region.</summary>
public enum MagnifierScalingMode
{
    /// <summary>Native magnifier, nearest-neighbour — sharp but blocky pixels.</summary>
    None,
    /// <summary>Native magnifier, bilinear smoothing (via the Magnification runtime).</summary>
    SmoothHQ,
    /// <summary>Custom renderer: capture + high-quality bicubic upscale (sharper, experimental).</summary>
    Enhanced,
}

public class SliderSettings : BaseSettings
{
    /// <summary>
    ///     Maximum inference frames-per-second the AI loop is allowed to run at. <c>0</c> means
    ///     unlimited (the loop runs as fast as <see cref="PredictionLogic" /> will let it). Useful
    ///     for capping GPU/CPU load and pairing well with the
    ///     <see cref="PowerAim.AI.PerformanceBenchmark" /> recommendations.
    /// </summary>
    public double MaxInferenceFPS { get; set => SetField(ref field, value); } = 0;

    /// <summary>
    ///     Square ONNX input size the AI runs at. For fixed-size models this is auto-detected from
    ///     the model's input metadata at load time and snapped to the model's declared dimension.
    ///     For dynamic-axis ONNX models this is the user-selected runtime resolution
    ///     (160/256/320/416/512/640 are the supported strides for YOLOv8 anchor-free).
    /// </summary>
    public int ImageSize { get; set => SetField(ref field, value); } = 640;

    public string SuggestedModel { get; set => SetField(ref field, value); } = "";

    /// <summary>
    ///     The FOV that is in effect right now. It depends on the settings and the live key state only — never on
    ///     the FOV ring, which is a display (<see cref="ToggleState.FOV"/>).
    /// </summary>
    public double ActualFovSize => DynamicFovHeld ? DynamicFOVSize : FOVSize;

    /// <summary>
    ///     Dynamic FOV is on and its key is down. Asked from the binding itself, like the aim and fire keys: the
    ///     id-based state exists only for bindings a settings row has registered, and a trigger with a press
    ///     range is only right by its live value.
    /// </summary>
    public static bool DynamicFovHeld =>
        AppConfig.Current.ToggleState.DynamicFOV &&
        InputBindingManager.IsHoldingBinding(AppConfig.Current.BindingSettings.DynamicFOVKeybind);

    public double FOVSize { get; set => SetField(ref field, value); } = 640;

    public double DynamicFOVSize { get; set => SetField(ref field, value); } = 200;

    // Smart-aim semantics: this is the per-60Hz-frame approach fraction — HIGHER = snappier,
    // LOWER = smoother (the inverse of the old 1-sensitivity Lerp, and now meaningful all the way
    // down to 0.0001 for high-DPI mice — GitHub issue #10). 0.25 ≈ a smooth-but-responsive default.
    public double MouseSensitivity { get; set => SetField(ref field, value); } = 0.25;

    public double MouseJitter { get; set => SetField(ref field, value); } = 6;

    /// <summary>
    ///     Visual aim region — a sub-rectangle inside the detected bounding box (normalized 0..1
    ///     coords, same model as the trigger "head area"). The aim point is taken from this region:
    ///     its centre by default, or a random point within it when
    ///     <see cref="ToggleState.RandomAimPoint"/> is enabled. Default mirrors the trigger default
    ///     (an upper-centre "head" box). Replaces the old X/Y offset + percentage sliders.
    /// </summary>
    public RelativeRect AimRegion { get; set => SetField(ref field, value); } = RelativeRect.Default;

    public double EMASmoothening { get; set => SetField(ref field, value); } = 0.5;

    public double FirePressDelay { get; set => SetField(ref field, value); } = 0.1;

    /// <summary>
    ///     The removed global minimum confidence, read from older configs only: every aim profile, every trigger
    ///     and the ESP have their own value now. <see cref="AppConfig.MigrateGlobalConfidence"/> hands it to all
    ///     of them and clears it, and it is not written back while empty.
    /// </summary>
    [System.Text.Json.Serialization.JsonPropertyName("AIMinimumConfidence")]
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? LegacyAIMinimumConfidence { get; set; }

    /// <summary>Boxes, tracers and labels are drawn for detections with at least this confidence (percent).</summary>
    public double ESPMinimumConfidence { get; set => SetField(ref field, Math.Clamp(value, 1, 100)); } = AI.DetectionConfidence.Default;

    public float MagnificationStepFactor { get; set => SetField(ref field, value); } = 0.5f;

    public float MagnificationFactor { get; set => SetField(ref field, value); } = 2;

    public double MagnifierWindowHeight { get; set => SetField(ref field, value); } = 250;

    public double MagnifierWindowWidth { get; set => SetField(ref field, value); } = 350;

    /// <summary>How the magnifier upscales the zoom: None (sharp pixels), SmoothHQ (native bilinear via
    /// the Magnification runtime), or Enhanced (custom capture + bicubic upscale).</summary>
    public MagnifierScalingMode MagnifierScaling { get; set => SetField(ref field, value); } = MagnifierScalingMode.SmoothHQ;

    /// <summary>Seconds between Anti-AFK nudges while the Anti-AFK tool is active.</summary>
    public double AntiAfkIntervalSeconds { get; set => SetField(ref field, value); } = 45;

    public int AIConfidenceFontSize { get; set => SetField(ref field, value); } = 20;

    public double CornerRadius { get; set => SetField(ref field, value); }

    public double BorderThickness { get; set => SetField(ref field, value); } = 1;

    internal override void OnPropertyChanged(string? propertyName = null)
    {
        if (propertyName is nameof(FOVSize) or nameof(DynamicFOVSize))
            OnPropertyChanged(nameof(ActualFovSize));

        base.OnPropertyChanged(propertyName);
    }
}
