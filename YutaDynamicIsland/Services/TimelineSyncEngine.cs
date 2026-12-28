using System.Windows.Threading;

namespace YutaDynamicIsland.Services;

public sealed record TimelineTickState(
    TimeSpan Position,
    TimeSpan Duration,
    string CurrentTimeText,
    string TotalTimeText,
    double ProgressRatio,
    string ActiveLyricLine,
    int ActiveLyricIndex);

/// <summary>
/// Lightweight DispatcherTimer (150 ms) with SMTC drift interpolation
/// and O(log n) binary-search LRC lyric synchronization.
/// </summary>
public sealed class TimelineSyncEngine : IDisposable
{
    private readonly DispatcherTimer _timer;
    private IReadOnlyList<(TimeSpan Time, string Text)> _lyrics = Array.Empty<(TimeSpan, string)>();

    private TimeSpan _anchorPosition = TimeSpan.Zero;
    private TimeSpan _duration = TimeSpan.Zero;
    private DateTimeOffset _anchorTimestamp = DateTimeOffset.UtcNow;
    private bool _isPlaying;
    private bool _disposed;

    public event Action<TimelineTickState>? TickUpdated;

    public TimelineSyncEngine(Dispatcher dispatcher)
    {
        _timer = new DispatcherTimer(DispatcherPriority.Render, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(150)
        };
        _timer.Tick += OnTimerTick;
    }

    public void SetLyrics(IReadOnlyList<(TimeSpan Time, string Text)> lyrics)
    {
        _lyrics = lyrics;
        EmitCurrentState();
    }

    public void UpdateAnchor(bool isPlaying, TimeSpan position, TimeSpan duration, DateTimeOffset lastUpdatedTime)
    {
        _isPlaying = isPlaying;
        _duration = duration > TimeSpan.Zero ? duration : TimeSpan.Zero;

        // Drift interpolation: project SMTC's reported position to current UTC time
        var now = DateTimeOffset.UtcNow;
        TimeSpan projected = position;
        if (isPlaying && lastUpdatedTime != default && now > lastUpdatedTime)
        {
            var elapsedSinceReport = now - lastUpdatedTime;
            if (elapsedSinceReport < TimeSpan.FromHours(1))
                projected += elapsedSinceReport;
        }

        if (_duration > TimeSpan.Zero && projected > _duration)
            projected = _duration;
        if (projected < TimeSpan.Zero)
            projected = TimeSpan.Zero;

        // Smooth small drift (< 450 ms) by blending instead of hard jumping
        var currentEstimated = GetInterpolatedPosition(now);
        var drift = projected - currentEstimated;
        if (Math.Abs(drift.TotalMilliseconds) < 450 && isPlaying)
        {
            _anchorPosition = currentEstimated + TimeSpan.FromMilliseconds(drift.TotalMilliseconds * 0.5);
        }
        else
        {
            _anchorPosition = projected;
        }

        _anchorTimestamp = now;

        if (_isPlaying && !_timer.IsEnabled)
            _timer.Start();
        else if (!_isPlaying && _timer.IsEnabled)
            _timer.Stop();

        EmitCurrentState();
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        EmitCurrentState();
    }

    private TimeSpan GetInterpolatedPosition(DateTimeOffset now)
    {
        var pos = _anchorPosition;
        if (_isPlaying)
            pos += (now - _anchorTimestamp);

        if (_duration > TimeSpan.Zero && pos > _duration)
            pos = _duration;
        if (pos < TimeSpan.Zero)
            pos = TimeSpan.Zero;

        return pos;
    }

    private void EmitCurrentState()
    {
        var pos = GetInterpolatedPosition(DateTimeOffset.UtcNow);
        double ratio = _duration.TotalSeconds > 0
            ? Math.Clamp(pos.TotalSeconds / _duration.TotalSeconds, 0.0, 1.0)
            : 0.0;

        int lyricIdx = LrcParser.FindActiveLineIndex(_lyrics, pos);
        string lyricText = lyricIdx >= 0 && lyricIdx < _lyrics.Count
            ? _lyrics[lyricIdx].Text
            : string.Empty;

        TickUpdated?.Invoke(new TimelineTickState(
            pos,
            _duration,
            FormatTime(pos),
            FormatTime(_duration),
            ratio,
            lyricText,
            lyricIdx));
    }

    private static string FormatTime(TimeSpan time)
    {
        int totalMinutes = (int)Math.Floor(time.TotalMinutes);
        int seconds = time.Seconds;
        return $"{totalMinutes}:{seconds:D2}";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
    }
}
