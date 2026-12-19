namespace KidGuard.Shared.Services;

/// <summary>
/// Synchronizes trusted UTC time via HTTP HEAD Date headers to detect local Windows clock tampering.
/// </summary>
public sealed class NetworkTimeService : IDisposable
{
    private const double ClockTamperThresholdSeconds = 300.0; // 5 minutes
    private static readonly Uri[] TimeProbeEndpoints =
    [
        new("https://www.google.com"),
        new("https://1.1.1.1")
    ];

    private readonly HttpClient _httpClient;
    private double _timeOffsetSeconds;
    private int _hasSynced;
    private bool _disposed;

    public static NetworkTimeService Instance { get; } = new();

    public NetworkTimeService()
    {
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(5)
        };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("KidGuard-TimeSync/1.0");
    }

    /// <summary>
    /// Offset in seconds between trusted network UTC time and local system UTC clock (serverUtc - localUtc).
    /// </summary>
    public double TimeOffsetSeconds => Volatile.Read(ref _timeOffsetSeconds);

    /// <summary>
    /// True once at least one successful HTTP HEAD time sync has completed.
    /// </summary>
    public bool HasSynced => Volatile.Read(ref _hasSynced) == 1;

    /// <summary>
    /// True when the absolute difference between server UTC and local system UTC exceeds 5 minutes (300 seconds).
    /// </summary>
    public bool IsClockTampered => Math.Abs(TimeOffsetSeconds) > ClockTamperThresholdSeconds;

    /// <summary>
    /// Rounded offset in minutes between trusted network time and local system clock.
    /// </summary>
    public int OffsetMinutes => (int)Math.Round(TimeOffsetSeconds / 60.0, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Returns trusted UTC time adjusted by the last valid network offset.
    /// </summary>
    public DateTime GetTrustedUtcNow() => DateTime.UtcNow.AddSeconds(TimeOffsetSeconds);

    /// <summary>
    /// Returns trusted local time adjusted by the last valid network offset.
    /// </summary>
    public DateTime GetTrustedLocalNow() => GetTrustedUtcNow().ToLocalTime();

    /// <summary>
    /// Queries trusted HTTP endpoints via HEAD to update <see cref="TimeOffsetSeconds"/>.
    /// On failure or offline, preserves the last valid offset (0 if never fetched).
    /// </summary>
    public async Task<bool> SyncAsync(CancellationToken cancellationToken = default)
    {
        foreach (Uri endpoint in TimeProbeEndpoints)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Head, endpoint);
                using HttpResponseMessage response = await _httpClient
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);

                if (response.Headers.Date.HasValue)
                {
                    DateTime serverUtc = response.Headers.Date.Value.UtcDateTime;
                    double offset = (serverUtc - DateTime.UtcNow).TotalSeconds;
                    Volatile.Write(ref _timeOffsetSeconds, offset);
                    Volatile.Write(ref _hasSynced, 1);
                    return true;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // Try next fallback endpoint; preserve last valid TimeOffsetSeconds if all fail
            }
        }

        return false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _httpClient.Dispose();
    }
}
