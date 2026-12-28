using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using YutaDynamicIsland.Interop;
using YutaDynamicIsland.Services;
using YutaDynamicIsland.UI;

namespace YutaDynamicIsland;

public partial class MainWindow : Window
{
    private const double CollapsedWidth = 190;
    private const double CollapsedHeight = 44;
    private const double CollapsedRadius = 22;

    private const double ExpandedWidth = 390;
    private const double ExpandedHeight = 152;
    private const double ExpandedRadius = 28;

    private static readonly Geometry PlayGeometry = Geometry.Parse("M8,5 V19 L19,12 Z");
    private static readonly Geometry PauseGeometry = Geometry.Parse("M6,19 H10 V5 H6 Z M14,5 V19 H18 V5 Z");

    private readonly SmtcMediaService _smtc = new();
    private readonly LyricsClient _lyricsClient = new();
    private readonly TimelineSyncEngine _syncEngine;
    private readonly TrayIconService _tray = new();

    private CapsuleCompositor? _compositor;
    private HwndSource? _hwndSource;
    private IntPtr _hwnd;
    private CancellationTokenSource? _lyricsCts;

    private bool _isExpanded;
    private bool _isClickThrough;
    private bool _isPlaying;
    private bool _isDragging;
    private bool _dragMoved;
    private System.Windows.Point _dragStartScreen;
    private double _dragStartLeft;
    private double _dragStartTop;
    private string _currentTitle = "No Media";

    public MainWindow()
    {
        InitializeComponent();

        _syncEngine = new TimelineSyncEngine(Dispatcher);
        _compositor = new CapsuleCompositor(CapsuleBorder, CollapsedWidth, CollapsedHeight, CollapsedRadius);
        _compositor.GeometryUpdated += (_, _, radius) =>
        {
            CapsuleBorder.CornerRadius = new CornerRadius(radius);
        };

        Loaded += MainWindow_Loaded;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        PositionAtTopCenter();
        StartEqualizerAnimations();

        _smtc.TrackChanged += OnTrackChanged;
        _smtc.PlaybackOrTimelineUpdated += OnPlaybackOrTimelineUpdated;
        _syncEngine.TickUpdated += OnTimelineTickUpdated;

        _tray.ToggleVisibilityRequested += () => Dispatcher.Invoke(ToggleVisibility);
        _tray.ToggleExpandRequested += () => Dispatcher.Invoke(ToggleExpand);
        _tray.ClickThroughToggled += enabled => Dispatcher.Invoke(() => SetClickThroughMode(enabled));
        _tray.ClearCacheRequested += () =>
        {
            _lyricsClient.ClearCache();
            _smtc.ClearCache();
        };
        _tray.ExitRequested += () => Dispatcher.Invoke(Close);

        await _smtc.InitializeAsync();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        _hwnd = new WindowInteropHelper(this).Handle;
        _hwndSource = HwndSource.FromHwnd(_hwnd);
        _hwndSource?.AddHook(WndProc);

        Win32Native.ApplyOverlayWindowStyles(_hwnd, _isClickThrough);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Native.WM_NCHITTEST)
        {
            if (_isClickThrough)
            {
                handled = true;
                return Win32Native.HTTRANSPARENT;
            }

            var screenPt = Win32Native.GetPointFromLParam(lParam);
            Win32Native.ScreenToClient(hwnd, ref screenPt);

            var source = PresentationSource.FromVisual(this);
            var transform = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            var dipPt = transform.Transform(new System.Windows.Point(screenPt.X, screenPt.Y));

            double capW = _compositor?.CurrentWidth ?? CapsuleBorder.ActualWidth;
            double capH = _compositor?.CurrentHeight ?? CapsuleBorder.ActualHeight;
            double capR = _compositor?.CurrentRadius ?? CollapsedRadius;

            double left = (ActualWidth - capW) / 2.0;
            double top = CapsuleBorder.Margin.Top;
            var capsuleRect = new Rect(left, top, capW, capH);

            handled = true;
            return Win32Native.IsPointInsideCapsule(capsuleRect, capR, dipPt)
                ? Win32Native.HTCLIENT
                : Win32Native.HTTRANSPARENT;
        }

        return IntPtr.Zero;
    }

    private void PositionAtTopCenter()
    {
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Left + (workArea.Width - Width) / 2.0;
        Top = workArea.Top;
        Win32Native.EnsureTopMost(_hwnd);
    }

    private void SetClickThroughMode(bool enabled)
    {
        _isClickThrough = enabled;
        Win32Native.SetClickThrough(_hwnd, enabled);
    }

    private void ToggleVisibility()
    {
        if (IsVisible)
        {
            Hide();
            _tray.UpdateVisibilityLabel(false);
        }
        else
        {
            Show();
            Win32Native.EnsureTopMost(_hwnd);
            _tray.UpdateVisibilityLabel(true);
        }
    }

    private void ToggleExpand()
    {
        _isExpanded = !_isExpanded;
        if (_isExpanded)
        {
            CollapsedPanel.Visibility = Visibility.Collapsed;
            ExpandedPanel.Visibility = Visibility.Visible;
            CapsuleCompositor.PlayContentKeyframeTransition(ExpandedPanel);
            _compositor?.AnimateTo(ExpandedWidth, ExpandedHeight, ExpandedRadius);
        }
        else
        {
            ExpandedPanel.Visibility = Visibility.Collapsed;
            CollapsedPanel.Visibility = Visibility.Visible;
            CapsuleCompositor.PlayContentKeyframeTransition(CollapsedPanel);
            _compositor?.AnimateTo(CollapsedWidth, CollapsedHeight, CollapsedRadius);
        }
    }

    private void OnTrackChanged(MediaTrackSnapshot snapshot)
    {
        Dispatcher.InvokeAsync(() =>
        {
            _currentTitle = snapshot.Title;
            _isPlaying = snapshot.IsPlaying;

            SongTitleText.Text = snapshot.Title;
            ArtistNameText.Text = snapshot.Artist;
            MiniStatusText.Text = snapshot.HasActiveSession ? snapshot.Title : "No Media";
            MiniCoverImage.Source = snapshot.CoverArt;
            LargeCoverImage.Source = snapshot.CoverArt;
            PlayPauseIcon.Data = snapshot.IsPlaying ? PauseGeometry : PlayGeometry;

            _syncEngine.UpdateAnchor(snapshot.IsPlaying, snapshot.Position, snapshot.EndTime, snapshot.LastUpdatedTime);
            UpdateEqualizerState();

            if (!snapshot.HasActiveSession)
            {
                LyricLineText.Text = "No active media session";
                _syncEngine.SetLyrics([]);
                return;
            }

            LyricLineText.Text = "♪ Searching synced lyrics...";
            _ = FetchLyricsForTrackAsync(snapshot);
        });
    }

    private async Task FetchLyricsForTrackAsync(MediaTrackSnapshot snapshot)
    {
        _lyricsCts?.Cancel();
        _lyricsCts?.Dispose();
        _lyricsCts = new CancellationTokenSource();
        var token = _lyricsCts.Token;

        try
        {
            var lines = await _lyricsClient.GetSyncedLyricsAsync(
                snapshot.Artist,
                snapshot.Title,
                snapshot.AlbumTitle,
                snapshot.EndTime,
                token);

            if (token.IsCancellationRequested) return;

            await Dispatcher.InvokeAsync(() =>
            {
                if (token.IsCancellationRequested) return;
                _syncEngine.SetLyrics(lines);
                if (lines.Count == 0)
                {
                    LyricLineText.Text = "♪ No synced lyrics available";
                }
            });
        }
        catch (OperationCanceledException)
        {
            // Cancelled because user switched tracks
        }
    }

    private void OnPlaybackOrTimelineUpdated(bool isPlaying, TimeSpan position, TimeSpan endTime, DateTimeOffset lastUpdated)
    {
        Dispatcher.InvokeAsync(() =>
        {
            _isPlaying = isPlaying;
            PlayPauseIcon.Data = isPlaying ? PauseGeometry : PlayGeometry;
            _syncEngine.UpdateAnchor(isPlaying, position, endTime, lastUpdated);
            UpdateEqualizerState();
        });
    }

    private void OnTimelineTickUpdated(TimelineTickState state)
    {
        CurrentTimeText.Text = state.CurrentTimeText;
        TotalTimeText.Text = state.TotalTimeText;

        double trackWidth = ProgressTrack.ActualWidth;
        if (trackWidth > 0)
        {
            ProgressFill.Width = trackWidth * state.ProgressRatio;
        }

        if (!string.IsNullOrEmpty(state.ActiveLyricLine))
        {
            LyricLineText.Text = state.ActiveLyricLine;
            if (!_isExpanded)
                MiniStatusText.Text = state.ActiveLyricLine;
        }
        else if (!_isExpanded)
        {
            MiniStatusText.Text = _currentTitle;
        }
    }

    private void StartEqualizerAnimations()
    {
        AnimateEqBar(EqBar1, 5, 14, 420);
        AnimateEqBar(EqBar2, 6, 16, 360);
        AnimateEqBar(EqBar3, 4, 13, 500);
        AnimateEqBar(EqBar4, 5, 15, 440);
        UpdateEqualizerState();
    }

    private static void AnimateEqBar(FrameworkElement bar, double minH, double maxH, int ms)
    {
        var anim = new DoubleAnimation(minH, maxH, TimeSpan.FromMilliseconds(ms))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        bar.BeginAnimation(HeightProperty, anim);
    }

    private void UpdateEqualizerState()
    {
        double opacity = _isPlaying ? 1.0 : 0.35;
        EqBar1.Opacity = opacity;
        EqBar2.Opacity = opacity;
        EqBar3.Opacity = opacity;
        EqBar4.Opacity = opacity;
    }

    private void CapsuleBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDragging = true;
        _dragMoved = false;
        _dragStartScreen = PointToScreen(e.GetPosition(this));
        _dragStartLeft = Left;
        _dragStartTop = Top;
        CapsuleBorder.CaptureMouse();
    }

    private void CapsuleBorder_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDragging) return;

        var currentScreen = PointToScreen(e.GetPosition(this));
        double dx = currentScreen.X - _dragStartScreen.X;
        double dy = currentScreen.Y - _dragStartScreen.Y;

        if (Math.Abs(dx) > 4 || Math.Abs(dy) > 4)
        {
            _dragMoved = true;
            var source = PresentationSource.FromVisual(this);
            double scaleX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
            double scaleY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

            Left = _dragStartLeft + dx * scaleX;
            Top = _dragStartTop + dy * scaleY;
        }
    }

    private void CapsuleBorder_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        CapsuleBorder.ReleaseMouseCapture();

        if (!_dragMoved)
        {
            ToggleExpand();
        }
    }

    private async void PrevButton_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        await _smtc.TrySkipPreviousAsync();
    }

    private async void PlayPauseButton_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        await _smtc.TryTogglePlayPauseAsync();
    }

    private async void NextButton_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        await _smtc.TrySkipNextAsync();
    }

    protected override void OnClosed(EventArgs e)
    {
        _smtc.TrackChanged -= OnTrackChanged;
        _smtc.PlaybackOrTimelineUpdated -= OnPlaybackOrTimelineUpdated;
        _syncEngine.TickUpdated -= OnTimelineTickUpdated;

        _lyricsCts?.Cancel();
        _lyricsCts?.Dispose();
        _lyricsCts = null;

        _hwndSource?.RemoveHook(WndProc);
        _hwndSource = null;

        _compositor?.Dispose();
        _syncEngine.Dispose();
        _lyricsClient.Dispose();
        _smtc.Dispose();
        _tray.Dispose();

        base.OnClosed(e);
    }
}
