using System.Net.Http;
using System.Text.Json;

namespace YutaDynamicIsland.Services;

/// <summary>
/// Asynchronous HTTP client for fetching synced LRC lyrics with cancellation on track change
/// and an in-memory LRU cache.
/// </summary>
public sealed class LyricsClient : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly LruCache<string, List<(TimeSpan Time, string Text)>> _cache = new(capacity: 64);
    private bool _disposed;

    public LyricsClient()
    {
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8)
        };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("YutaDynamicIsland/1.0");
    }

    public async Task<List<(TimeSpan Time, string Text)>> GetSyncedLyricsAsync(
        string artist,
        string title,
        string? album,
        TimeSpan duration,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrWhiteSpace(title))
            return [];

        string cacheKey = $"{artist.Trim().ToLowerInvariant()}|{title.Trim().ToLowerInvariant()}";
        if (_cache.TryGet(cacheKey, out var cached))
            return cached;

        try
        {
            var url = BuildGetUrl(artist, title, album, duration);
            using var response = await _httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);

            string? syncedLrc = null;
            if (response.IsSuccessStatusCode)
            {
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
                if (doc.RootElement.TryGetProperty("syncedLyrics", out var lrcProp) &&
                    lrcProp.ValueKind == JsonValueKind.String)
                {
                    syncedLrc = lrcProp.GetString();
                }
            }

            if (string.IsNullOrWhiteSpace(syncedLrc))
            {
                syncedLrc = await SearchFallbackAsync(artist, title, cancellationToken).ConfigureAwait(false);
            }

            var parsed = LrcParser.Parse(syncedLrc);
            _cache.Set(cacheKey, parsed);
            return parsed;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return [];
        }
    }

    private async Task<string?> SearchFallbackAsync(string artist, string title, CancellationToken cancellationToken)
    {
        string query = string.IsNullOrWhiteSpace(artist) ? title : $"{artist} {title}";
        string searchUrl = $"https://lrclib.net/api/search?q={Uri.EscapeDataString(query)}";

        using var response = await _httpClient.GetAsync(searchUrl, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return null;

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (item.TryGetProperty("syncedLyrics", out var lrcProp) &&
                lrcProp.ValueKind == JsonValueKind.String)
            {
                string? lrc = lrcProp.GetString();
                if (!string.IsNullOrWhiteSpace(lrc))
                    return lrc;
            }
        }

        return null;
    }

    private static string BuildGetUrl(string artist, string title, string? album, TimeSpan duration)
    {
        var qs = $"https://lrclib.net/api/get?artist_name={Uri.EscapeDataString(artist)}&track_name={Uri.EscapeDataString(title)}";
        if (!string.IsNullOrWhiteSpace(album))
            qs += $"&album_name={Uri.EscapeDataString(album)}";
        if (duration > TimeSpan.Zero)
            qs += $"&duration={(int)Math.Round(duration.TotalSeconds)}";
        return qs;
    }

    public void ClearCache() => _cache.Clear();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _httpClient.Dispose();
    }
}
