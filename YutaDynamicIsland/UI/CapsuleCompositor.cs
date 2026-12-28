using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace YutaDynamicIsland.UI;

/// <summary>
/// Provides RoundRectangleGeometry clipping for the capsule visual layer
/// and UI-thread spring-damper / keyframe easing animations via CompositionTarget.Rendering.
/// </summary>
public sealed class RoundRectangleGeometry
{
    public RectangleGeometry Geometry { get; } = new();

    public void Update(double width, double height, double cornerRadius)
    {
        double w = Math.Max(1.0, width);
        double h = Math.Max(1.0, height);
        double r = Math.Clamp(cornerRadius, 0.0, Math.Min(w, h) / 2.0);

        Geometry.Rect = new Rect(0, 0, w, h);
        Geometry.RadiusX = r;
        Geometry.RadiusY = r;
    }
}

/// <summary>
/// Drives smooth UI-thread spring physics for capsule morphing (width, height, radius)
/// and keyframe easing for content transitions.
/// </summary>
public sealed class CapsuleCompositor : IDisposable
{
    private readonly FrameworkElement _capsuleElement;
    private readonly RoundRectangleGeometry _clipGeometry = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private double _lastTickSeconds;
    private bool _isRenderingHooked;
    private bool _disposed;

    // Spring states: (current, target, velocity)
    private double _width, _targetWidth, _velWidth;
    private double _height, _targetHeight, _velHeight;
    private double _radius, _targetRadius, _velRadius;

    private const double Stiffness = 380.0;
    private const double Damping = 28.0;

    public double CurrentWidth => _width;
    public double CurrentHeight => _height;
    public double CurrentRadius => _radius;

    public event Action<double, double, double>? GeometryUpdated;

    public CapsuleCompositor(FrameworkElement capsuleElement, double initialWidth, double initialHeight, double initialRadius)
    {
        _capsuleElement = capsuleElement;
        _width = _targetWidth = initialWidth;
        _height = _targetHeight = initialHeight;
        _radius = _targetRadius = initialRadius;

        _capsuleElement.Clip = _clipGeometry.Geometry;
        ApplyGeometry();
    }

    public void AnimateTo(double targetWidth, double targetHeight, double targetRadius)
    {
        if (_disposed) return;

        _targetWidth = targetWidth;
        _targetHeight = targetHeight;
        _targetRadius = targetRadius;

        if (!_isRenderingHooked)
        {
            _lastTickSeconds = _clock.Elapsed.TotalSeconds;
            CompositionTarget.Rendering += OnCompositionRendering;
            _isRenderingHooked = true;
        }
    }

    /// <summary>
    /// Keyframe easing transition for content swap (opacity + subtle scale).
    /// </summary>
    public static void PlayContentKeyframeTransition(UIElement element)
    {
        var opacityAnim = new DoubleAnimationUsingKeyFrames();
        opacityAnim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        opacityAnim.KeyFrames.Add(new EasingDoubleKeyFrame(
            1.0,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220)),
            new CubicEase { EasingMode = EasingMode.EaseOut }));

        element.BeginAnimation(UIElement.OpacityProperty, opacityAnim);
    }

    private void OnCompositionRendering(object? sender, EventArgs e)
    {
        double now = _clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastTickSeconds, 0.001, 0.033);
        _lastTickSeconds = now;

        bool settledWidth = StepSpring(ref _width, _targetWidth, ref _velWidth, dt);
        bool settledHeight = StepSpring(ref _height, _targetHeight, ref _velHeight, dt);
        bool settledRadius = StepSpring(ref _radius, _targetRadius, ref _velRadius, dt);

        ApplyGeometry();

        if (settledWidth && settledHeight && settledRadius)
        {
            CompositionTarget.Rendering -= OnCompositionRendering;
            _isRenderingHooked = false;
        }
    }

    private static bool StepSpring(ref double current, double target, ref double velocity, double dt)
    {
        double displacement = current - target;
        double force = -Stiffness * displacement - Damping * velocity;
        velocity += force * dt;
        current += velocity * dt;

        if (Math.Abs(target - current) < 0.15 && Math.Abs(velocity) < 0.5)
        {
            current = target;
            velocity = 0.0;
            return true;
        }
        return false;
    }

    private void ApplyGeometry()
    {
        _capsuleElement.Width = _width;
        _capsuleElement.Height = _height;
        _clipGeometry.Update(_width, _height, _radius);
        GeometryUpdated?.Invoke(_width, _height, _radius);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_isRenderingHooked)
        {
            CompositionTarget.Rendering -= OnCompositionRendering;
            _isRenderingHooked = false;
        }
    }
}
