using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace YutaDynamicIsland.Services;

public sealed record MediaTrackSnapshot(
    string TrackKey,
    string Title,
    string Artist,
    string AlbumTitle,
    BitmapSource? CoverArt,
    bool IsPlaying,
    TimeSpan Position,
    TimeSpan EndTime,
    DateTimeOffset LastUpdatedTime,
    bool HasActiveSession);

/// <summary>
/// Reads Windows SMTC (GlobalSystemMediaTransportControlsSessionManager),
/// subscribes to session/media/playback/timeline events, debounces track changes,
/// caches cover bitmaps in an LRU cache, and exposes async playback controls.
/// </summary>
public sealed class SmtcMediaService : IDisposable
{
    private readonly LruCache<string, BitmapSource> _coverCache = new(capacity: 32);
    private readonly object _stateLock = new();

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _currentSession;
    private CancellationTokenSource? _debounceCts;
    private string _lastTrackKey = string.Empty;
    private bool _disposed;

    public event Action<MediaTrackSnapshot>? TrackChanged;
    public event Action<bool, TimeSpan, TimeSpan, DateTimeOffset>? PlaybackOrTimelineUpdated;

    public async Task InitializeAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        _manager.CurrentSessionChanged += OnCurrentSessionChanged;

        AttachSession(_manager.GetCurrentSession());
        await RefreshMediaAsync(debounced: false).ConfigureAwait(false);
    }

    private void OnCurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
    {
        if (_disposed) return;
        AttachSession(sender.GetCurrentSession());
        ScheduleDebouncedRefresh();
    }

    private void AttachSession(GlobalSystemMediaTransportControlsSession? session)
    {
        lock (_stateLock)
        {
            if (_currentSession != null)
            {
                _currentSession.MediaPropertiesChanged -= OnMediaPropertiesChanged;
                _currentSession.PlaybackInfoChanged -= OnPlaybackInfoChanged;
                _currentSession.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
            }

            _currentSession = session;

            if (_currentSession != null)
            {
                _currentSession.MediaPropertiesChanged += OnMediaPropertiesChanged;
                _currentSession.PlaybackInfoChanged += OnPlaybackInfoChanged;
                _currentSession.TimelinePropertiesChanged += OnTimelinePropertiesChanged;
            }
        }
    }

    private void OnMediaPropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args)
    {
        if (_disposed) return;
        ScheduleDebouncedRefresh();
    }

    private void OnPlaybackInfoChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args)
    {
        if (_disposed) return;
        EmitPlaybackAndTimeline(sender);
    }

    private void OnTimelinePropertiesChanged(GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args)
    {
        if (_disposed) return;
        EmitPlaybackAndTimeline(sender);
    }

    private void EmitPlaybackAndTimeline(GlobalSystemMediaTransportControlsSession session)
    {
        try
        {
            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();
            bool isPlaying = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var lastUpdated = timeline.LastUpdatedTime == default ? DateTimeOffset.UtcNow : timeline.LastUpdatedTime;
            PlaybackOrTimelineUpdated?.Invoke(isPlaying, timeline.Position, timeline.EndTime, lastUpdated);
        }
        catch
        {
            // Session may have been disposed concurrently by Windows
        }
    }

    private void ScheduleDebouncedRefresh()
    {
        CancellationToken token;
        lock (_stateLock)
        {
            _debounceCts?.Cancel();
            _debounceCts?.Dispose();
            _debounceCts = new CancellationTokenSource();
            token = _debounceCts.Token;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(260, token).ConfigureAwait(false);
                if (!token.IsCancellationRequested)
                    await RefreshMediaAsync(debounced: true, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected when rapid track switches occur
            }
        }, token);
    }

    private async Task RefreshMediaAsync(bool debounced, CancellationToken cancellationToken = default)
    {
        GlobalSystemMediaTransportControlsSession? session;
        lock (_stateLock)
        {
            session = _currentSession;
        }

        if (session == null)
        {
            _lastTrackKey = string.Empty;
            TrackChanged?.Invoke(new MediaTrackSnapshot(
                string.Empty, "No Media", "Idle", string.Empty, null, false, TimeSpan.Zero, TimeSpan.Zero, DateTimeOffset.UtcNow, false));
            return;
        }

        try
        {
            var props = await session.TryGetMediaPropertiesAsync();
            cancellationToken.ThrowIfCancellationRequested();

            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();
            bool isPlaying = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var lastUpdated = timeline.LastUpdatedTime == default ? DateTimeOffset.UtcNow : timeline.LastUpdatedTime;

            string title = string.IsNullOrWhiteSpace(props.Title) ? "Unknown Track" : props.Title.Trim();
            string artist = string.IsNullOrWhiteSpace(props.Artist) ? "Unknown Artist" : props.Artist.Trim();
            string album = props.AlbumTitle?.Trim() ?? string.Empty;
            string trackKey = $"{artist}|{title}|{album}";

            BitmapSource? cover = null;
            if (_coverCache.TryGet(trackKey, out var cachedCover))
            {
                cover = cachedCover;
            }
            else if (props.Thumbnail != null)
            {
                cover = await LoadThumbnailAsync(props.Thumbnail, cancellationToken).ConfigureAwait(false);
                if (cover != null)
                    _coverCache.Set(trackKey, cover);
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (!debounced || trackKey != _lastTrackKey)
            {
                _lastTrackKey = trackKey;
                TrackChanged?.Invoke(new MediaTrackSnapshot(
                    trackKey,
                    title,
                    artist,
                    album,
                    cover,
                    isPlaying,
                    timeline.Position,
                    timeline.EndTime,
                    lastUpdated,
                    true));
            }
            else
            {
                PlaybackOrTimelineUpdated?.Invoke(isPlaying, timeline.Position, timeline.EndTime, lastUpdated);
            }
        }
        catch (OperationCanceledException)
        {
            // Cancelled by newer track change
        }
        catch
        {
            // Ignore transient WinRT COM exceptions when media player closes
        }
    }

    private static async Task<BitmapSource?> LoadThumbnailAsync(IRandomAccessStreamReference thumbRef, CancellationToken cancellationToken)
    {
        try
        {
            using IRandomAccessStreamWithContentType stream = await thumbRef.OpenReadAsync();
            cancellationToken.ThrowIfCancellationRequested();

            using var netStream = stream.AsStreamForRead();
            using var ms = new MemoryStream();
            await netStream.CopyToAsync(ms, cancellationToken).ConfigureAwait(false);
            ms.Position = 0;

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 160;
            bitmap.StreamSource = ms;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    public async Task<bool> TryPlayAsync()
    {
        var session = GetSessionSnapshot();
        return session != null && await session.TryPlayAsync();
    }

    public async Task<bool> TryPauseAsync()
    {
        var session = GetSessionSnapshot();
        return session != null && await session.TryPauseAsync();
    }

    public async Task<bool> TryTogglePlayPauseAsync()
    {
        var session = GetSessionSnapshot();
        if (session == null) return false;

        var status = session.GetPlaybackInfo().PlaybackStatus;
        return status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
            ? await TryPauseAsync()
            : await TryPlayAsync();
    }

    public async Task<bool> TrySkipNextAsync()
    {
        var session = GetSessionSnapshot();
        return session != null && await session.TrySkipNextAsync();
    }

    public async Task<bool> TrySkipPreviousAsync()
    {
        var session = GetSessionSnapshot();
        return session != null && await session.TrySkipPreviousAsync();
    }

    public void ClearCache() => _coverCache.Clear();

    private GlobalSystemMediaTransportControlsSession? GetSessionSnapshot()
    {
        lock (_stateLock) return _currentSession;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        lock (_stateLock)
        {
            _debounceCts?.Cancel();
            _debounceCts?.Dispose();
            _debounceCts = null;

            if (_currentSession != null)
            {
                _currentSession.MediaPropertiesChanged -= OnMediaPropertiesChanged;
                _currentSession.PlaybackInfoChanged -= OnPlaybackInfoChanged;
                _currentSession.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
                _currentSession = null;
            }
        }

        if (_manager != null)
        {
            _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            _manager = null;
        }

        _coverCache.Clear();
    }
}
