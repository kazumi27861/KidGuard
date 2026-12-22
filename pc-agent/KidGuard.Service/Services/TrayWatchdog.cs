using KidGuard.Shared.Constants;

namespace KidGuard.Service.Services;

/// <summary>
/// Monitors KidGuard.Tray and relaunches it inside the active desktop session via
/// <see cref="UserSessionTrayLauncher"/> (<c>CreateProcessAsUser</c>) if terminated,
/// with smart cooldown and maintenance/logoff suppression to avoid false positives.
/// </summary>
public sealed class TrayWatchdogMonitor
{
    public static readonly TimeSpan DefaultAlertCooldown = TimeSpan.FromSeconds(60);

    private readonly IUserSessionLauncher _launcher;
    private readonly Func<DateTimeOffset> _utcNow;
    private readonly Func<bool> _isSuppressed;
    private readonly Action? _onTrayKilledAlert;
    private readonly TimeSpan _alertCooldown;

    private bool _hasSeenTrayInSession;
    private DateTimeOffset _lastAlertSentUtc = DateTimeOffset.MinValue;

    public TrayWatchdogMonitor(
        IUserSessionLauncher launcher,
        Func<DateTimeOffset>? utcNow = null,
        Func<bool>? isSuppressed = null,
        Action? onTrayKilledAlert = null,
        TimeSpan? alertCooldown = null)
    {
        _launcher = launcher ?? throw new ArgumentNullException(nameof(launcher));
        _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        _isSuppressed = isSuppressed ?? (() => false);
        _onTrayKilledAlert = onTrayKilledAlert;
        _alertCooldown = alertCooldown ?? DefaultAlertCooldown;
    }

    public TrayLaunchOutcome Tick(string? trayExePath = null)
    {
        if (_isSuppressed())
        {
            return TrayLaunchOutcome.NoActiveSession;
        }

        TrayLaunchOutcome outcome = _launcher.EnsureTrayRunningInActiveSessions(trayExePath);
        switch (outcome)
        {
            case TrayLaunchOutcome.AlreadyRunning:
                _hasSeenTrayInSession = true;
                break;

            case TrayLaunchOutcome.Launched:
                if (_hasSeenTrayInSession)
                {
                    DateTimeOffset now = _utcNow();
                    if (now - _lastAlertSentUtc >= _alertCooldown)
                    {
                        _lastAlertSentUtc = now;
                        _onTrayKilledAlert?.Invoke();
                    }
                }

                _hasSeenTrayInSession = true;
                break;

            case TrayLaunchOutcome.NoActiveSession:
            case TrayLaunchOutcome.NoUserToken:
                _hasSeenTrayInSession = false;
                break;
        }

        return outcome;
    }
}

internal static class TrayWatchdog
{
    public static TrayLaunchOutcome EnsureTrayRunning(ILogger logger, IUserSessionLauncher? launcher = null)
    {
        IUserSessionLauncher effectiveLauncher = launcher ?? new UserSessionTrayLauncher(
            logInfo: msg => logger.LogWarning("{Message}", msg),
            logDebug: msg => logger.LogDebug("{Message}", msg));

        return effectiveLauncher.EnsureTrayRunningInActiveSessions();
    }
}
