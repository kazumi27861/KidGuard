using KidGuard.Shared.Models;
using KidGuard.Shared.Services;
using Xunit;

namespace KidGuard.Tests;

public sealed class BypassEventLoggerTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _logPath;
    private readonly string _flagPath;

    public BypassEventLoggerTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "kidguard-bypass-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _logPath = Path.Combine(_tempDir, "bypass_events.jsonl");
        _flagPath = Path.Combine(_tempDir, "healthy_stop.flag");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void TryLog_RoundTripsJsonlFields()
    {
        var logger = new BypassEventLogger(_logPath, _flagPath);
        var ts = new DateTimeOffset(2026, 12, 19, 3, 45, 0, TimeSpan.Zero);

        bool wrote = logger.TryLog(true, "dns_changed", "DNS changed to 8.8.8.8", "critical", ts);

        Assert.True(wrote);
        var entries = logger.ReadEntries();
        Assert.Single(entries);
        Assert.Equal("2026-12-19T03:45:00.0000000+00:00", entries[0].Ts);
        Assert.Equal("dns_changed", entries[0].Type);
        Assert.Equal("DNS changed to 8.8.8.8", entries[0].Detail);
        Assert.Equal("critical", entries[0].Severity);
    }

    [Theory]
    [InlineData("info", "info")]
    [InlineData("warn", "warn")]
    [InlineData("critical", "critical")]
    [InlineData("unknown_level", "warn")]
    public void NormalizeSeverity_HandlesValidAndFallbackLevels(string input, string expected)
    {
        Assert.Equal(expected, BypassEventLogger.NormalizeSeverity(input));
    }

    [Fact]
    public void TryLog_RotatesFilesWhenExceedingMaxSize()
    {
        var logger = new BypassEventLogger(_logPath, _flagPath, maxFileSizeBytes: 220);
        var ts = new DateTimeOffset(2026, 12, 19, 4, 0, 0, TimeSpan.Zero);

        for (int i = 0; i < 8; i++)
        {
            logger.TryLog(true, "vpn_detected", $"VPN process detected #{i} with extra padding text", "warn", ts.AddSeconds(i));
        }

        Assert.True(File.Exists(_logPath));
        Assert.True(File.Exists(_logPath + ".1"));
        Assert.True(File.Exists(_logPath + ".2"));
        Assert.False(File.Exists(_logPath + ".3"));
    }

    [Fact]
    public void TryLog_WhenAuditOnlyModeDisabled_DoesNotCreateFile()
    {
        var config = GlobalConfig.CreateDefault();
        Assert.False(config.ExperimentalAuditOnlyMode);

        var logger = new BypassEventLogger(_logPath, _flagPath);
        bool wrote = logger.TryLog(config.ExperimentalAuditOnlyMode, "doh_attempt", "DoH probe blocked", "info");

        Assert.False(wrote);
        Assert.False(File.Exists(_logPath));
    }

    [Fact]
    public void HandleServiceStart_HealthyFlagDeletedWithoutLogging_MissingFlagLogsWarning()
    {
        var logger = new BypassEventLogger(_logPath, _flagPath);

        // Healthy stop -> flag consumed, no warning logged
        logger.MarkHealthyStop(processId: 4242);
        Assert.True(File.Exists(_flagPath));
        bool unexpectedAfterHealthy = logger.HandleServiceStart(auditOnlyModeEnabled: true, isAutoStartConfigured: true);
        Assert.False(unexpectedAfterHealthy);
        Assert.False(File.Exists(_flagPath));
        Assert.False(File.Exists(_logPath));

        // Missing flag while auto-start is configured -> logs service_stopped warning
        bool unexpectedAfterCrash = logger.HandleServiceStart(auditOnlyModeEnabled: true, isAutoStartConfigured: true);
        Assert.True(unexpectedAfterCrash);
        var entries = logger.ReadEntries();
        Assert.Single(entries);
        Assert.Equal("service_stopped", entries[0].Type);
        Assert.Equal("warn", entries[0].Severity);
    }
}
