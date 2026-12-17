using System.ComponentModel;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PowerAim.AI.Contracts;
using PowerAim.Class;
using PowerAim.Class.Native;
using PowerAim.Config;
using PowerAim.Extensions;
using Nextended.UI.Native;
using Nextended.UI.WPF.Extensions;

namespace PowerAim.UI.Visuality
{
    /// <summary>
    /// FOV guide overlay: layered circle + center ticks, DPI-aware placement.
    /// Capture size remains <see cref="SliderSettings.ActualFovSize"/> (square); this is visual only.
    /// </summary>
    public partial class FOV : Window
    {
        private static readonly Duration ResizeTime = TimeSpan.FromMilliseconds(200);
        private readonly DispatcherTimer _mousePositionTimer;
        private SliderSettings? _sliders;
        private DropdownState? _dropdowns;

        public static FOV? Instance { get; private set; }

        public FOV()
        {
            Instance = this;
            InitializeComponent();
            Loaded += OnLoaded;
            AppConfig.BindToDataContext(this);

            _mousePositionTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(16) // ~60 Hz — smoother than 30 ms
            };
            _mousePositionTimer.Tick += OnMousePositionTimerTick;

            Watch(AppConfig.Current);
            AppConfig.ConfigLoaded += OnConfigLoaded;
            Closed += (_, _) =>
            {
                AppConfig.ConfigLoaded -= OnConfigLoaded;
                Watch(null);
            };
        }

        private void OnConfigLoaded(object? sender, PowerAim.Types.EventArgs<AppConfig> e)
            => Dispatcher.BeginInvoke(new Action(() => Watch(e.Value)));

        /// <summary>Follow the size and detection-area settings of this config (a loaded config brings new objects).</summary>
        private void Watch(AppConfig? config)
        {
            if (_sliders != null) _sliders.PropertyChanged -= OnSliderChanged;
            if (_dropdowns != null) _dropdowns.PropertyChanged -= OnDropdownChanged;
            _sliders = config?.SliderSettings;
            _dropdowns = config?.DropdownState;
            if (_sliders != null) _sliders.PropertyChanged += OnSliderChanged;
            if (_dropdowns != null) _dropdowns.PropertyChanged += OnDropdownChanged;

            if (config == null) { _mousePositionTimer.Stop(); return; }
            SetSize(_sliders?.ActualFovSize ?? 0, animate: false);
            FollowMouse(_dropdowns?.DetectionAreaType == DetectionAreaType.ClosestToMouse);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            this.MakeClickThrough();
            PositionCircle();
        }

        private void OnSliderChanged(object? sender, PropertyChangedEventArgs e)
        {
            // FOVSize, DynamicFOVSize and the dynamic-FOV key all raise ActualFovSize.
            if (e.PropertyName != nameof(SliderSettings.ActualFovSize)) return;
            Dispatcher.BeginInvoke(new Action(() => SetSize(_sliders?.ActualFovSize ?? 0, animate: true)), DispatcherPriority.Render);
        }

        private void OnDropdownChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(DropdownState.DetectionAreaType)) return;
            Dispatcher.BeginInvoke(new Action(() => FollowMouse(_dropdowns?.DetectionAreaType == DetectionAreaType.ClosestToMouse)));
        }

        private void FollowMouse(bool follow)
        {
            if (follow) _mousePositionTimer.Start();
            else _mousePositionTimer.Stop();
            PositionCircle();
        }

        /// <summary>
        ///     Ring diameter. The ring group is centred by the layout, so growing or shrinking it keeps its centre;
        ///     the size is set here only (no binding), because an animation would otherwise override the binding.
        /// </summary>
        private void SetSize(double size, bool animate)
        {
            if (double.IsNaN(size) || size <= 0) return;
            if (!animate || double.IsNaN(FovRing.Width))
            {
                FovRing.BeginAnimation(WidthProperty, null);
                FovRing.BeginAnimation(HeightProperty, null);
                FovRing.Width = FovRing.Height = size;
                return;
            }

            // "To" only: starts from the size shown right now, also in the middle of a running change.
            var resize = new DoubleAnimation(size, ResizeTime) { EasingFunction = new QuarticEase() };
            FovRing.BeginAnimation(WidthProperty, resize);
            FovRing.BeginAnimation(HeightProperty, resize);
        }

        private void OnMousePositionTimerTick(object? sender, EventArgs e)
        {
            if (_dropdowns?.DetectionAreaType != DetectionAreaType.ClosestToMouse)
                return;
            var cursorPosition = NativeMethods.GetCursorPosition();
            PositionCircle(cursorPosition.X, cursorPosition.Y);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            this.HideForCaptureIfEnabled();
            if (AIManager.Instance?.ImageCapture != null)
                AIManager.Instance.ImageCapture.PropertyChanged += ImageCaptureOnPropertyChanged;
            PositionCircle();
        }

        private void ImageCaptureOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(ICapture.CaptureArea)) return;
            if (AIManager.Instance?.ImageCapture?.CaptureArea is { } area)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    this.MoveTo(area);
                    PositionCircle();
                }), DispatcherPriority.Render);
            }
        }

        private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if ((bool)e.NewValue && AIManager.Instance?.ImageCapture?.CaptureArea is not null)
            {
                this.MoveTo(AIManager.Instance.ImageCapture.CaptureArea);
                PositionCircle();
            }
        }

        private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
        {
            PositionCircle();
        }

        private void OnWindowLocationChanged(object? sender, EventArgs e) => PositionCircle();

        /// <summary>Ring centre: the window centre, or the cursor for "closest to mouse" (screen position).</summary>
        private void PositionCircle(double? targetX = null, double? targetY = null)
        {
            if (FovOffset == null) return;
            if (_dropdowns?.DetectionAreaType != DetectionAreaType.ClosestToMouse)
            {
                FovOffset.X = FovOffset.Y = 0;
                return;
            }

            if (!targetX.HasValue || !targetY.HasValue)
            {
                var c = NativeMethods.GetCursorPosition();
                targetX = c.X;
                targetY = c.Y;
            }

            // target is screen pixels; window Left/Top are also screen-space for this overlay
            FovOffset.X = targetX.Value - Left - ActualWidth / 2;
            FovOffset.Y = targetY.Value - Top - ActualHeight / 2;
        }
    }
}
