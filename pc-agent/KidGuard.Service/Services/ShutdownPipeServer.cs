using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using KidGuard.Shared.Constants;
using KidGuard.Shared.Helpers;

namespace KidGuard.Service.Services;

/// <summary>
/// Named Pipe server running under SYSTEM in KidGuard.Service to execute privileged commands from KidGuard.Tray.
/// </summary>
public static class ShutdownPipeServer
{
    /// <summary>
    /// Listens continuously on <see cref="KidGuardConstants.ShutdownPipeName"/> until cancellation.
    /// </summary>
    public static async Task RunAsync(
        ILogger logger,
        CancellationToken stoppingToken,
        string? defaultDeviceId = null,
        Action<DateTime>? onUnlockProtection = null,
        Action? onLockProtection = null)
    {
        PipeSecurity pipeSecurity = BuildPipeSecurity();

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using NamedPipeServerStream server = NamedPipeServerStreamAcl.Create(
                    KidGuardConstants.ShutdownPipeName,
                    PipeDirection.In,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    inBufferSize: 512,
                    outBufferSize: 0,
                    pipeSecurity);

                await server.WaitForConnectionAsync(stoppingToken).ConfigureAwait(false);

                using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 512, leaveOpen: true);
                string? rawCommand = await reader.ReadLineAsync(stoppingToken).ConfigureAwait(false);
                string command = rawCommand?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(command))
                {
                    continue;
                }

                HandleCommand(command, logger, defaultDeviceId, onUnlockProtection, onLockProtection);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Error in ShutdownPipeServer loop; continuing.");
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private static void HandleCommand(
        string command,
        ILogger logger,
        string? defaultDeviceId,
        Action<DateTime>? onUnlockProtection,
        Action? onLockProtection)
    {
        if (string.Equals(command, KidGuardConstants.PipeCommandShutdownNow, StringComparison.Ordinal))
        {
            logger.LogWarning("Received remote SHUTDOWN_NOW request over Named Pipe; executing shutdown.exe.");
            Process.Start(new ProcessStartInfo
            {
                FileName = "shutdown.exe",
                Arguments = "/s /f /t 0",
                CreateNoWindow = true,
                UseShellExecute = false
            });
            return;
        }

        if (string.Equals(command, KidGuardConstants.PipeCommandLockProtection, StringComparison.Ordinal))
        {
            ProtectionUnlockTokenManager.TryDeleteTokenFile();
            logger.LogInformation("Anti-uninstall protection re-locked via Tray request.");
            onLockProtection?.Invoke();
            return;
        }

        if (command.Equals(KidGuardConstants.PipeCommandUnlockProtection, StringComparison.Ordinal)
            || command.StartsWith(KidGuardConstants.PipeCommandUnlockProtection + "|", StringComparison.Ordinal))
        {
            string[] parts = command.Split('|', StringSplitOptions.TrimEntries);
            if (parts.Length == 4
                && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long expiresUnix)
                && ProtectionUnlockTokenManager.VerifyTokenSignature(parts[2], expiresUnix, parts[3]))
            {
                if (ProtectionUnlockTokenManager.TryWriteTokenFile(parts[2], expiresUnix, parts[3]))
                {
                    DateTime expiresUtc = DateTimeOffset.FromUnixTimeSeconds(expiresUnix).UtcDateTime;
                    logger.LogInformation("Anti-uninstall protection unlocked until {ExpiresUtc:O}.", expiresUtc);
                    onUnlockProtection?.Invoke(expiresUtc);
                }
                return;
            }

            if (parts.Length == 1 && !string.IsNullOrWhiteSpace(defaultDeviceId))
            {
                ProtectionUnlockTokenManager.CreateSignedToken(
                    defaultDeviceId,
                    TimeSpan.FromMinutes(KidGuardConstants.ProtectionUnlockMinutes),
                    out long fallbackExpiresUnix,
                    out string fallbackSignature);
                if (ProtectionUnlockTokenManager.TryWriteTokenFile(defaultDeviceId, fallbackExpiresUnix, fallbackSignature))
                {
                    DateTime expiresUtc = DateTimeOffset.FromUnixTimeSeconds(fallbackExpiresUnix).UtcDateTime;
                    logger.LogInformation("Anti-uninstall protection unlocked until {ExpiresUtc:O}.", expiresUtc);
                    onUnlockProtection?.Invoke(expiresUtc);
                }
                return;
            }

            logger.LogWarning("Rejected invalid UNLOCK_PROTECTION payload over Named Pipe.");
        }
    }

    private static PipeSecurity BuildPipeSecurity()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));
        return security;
    }
}
