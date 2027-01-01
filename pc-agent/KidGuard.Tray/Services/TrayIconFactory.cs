using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;

namespace KidGuard.Tray.Services;

public enum TrayVisualState
{
    Protected,
    Study,
    Entertainment,
    Break,
    LowTime,
    ExhaustedOrLocked,
    ParentMode,
    OfflineOrUnlinked
}

/// <summary>
/// Generates and caches status-colored KidGuard shield tray icons with safe GDI handle cleanup,
/// plus pure formatting helpers shared with StatusWindow and unit tests.
/// </summary>
public sealed class TrayIconFactory : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly Dictionary<TrayVisualState, Icon> _cache = new();
    private readonly object _sync = new();
    private bool _disposed;

    public Icon GetIcon(TrayVisualState state)
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return SystemIcons.Shield;
            }

            if (_cache.TryGetValue(state, out Icon? cached))
            {
                return cached;
            }

            Icon created = CreateShieldIcon(state);
            _cache[state] = created;
            return created;
        }
    }

    public static TrayVisualState ResolveVisualState(
        bool isLinked,
        bool isOnline,
        bool isParentMode,
        bool isLockedOrBedtime,
        bool isStudyOrExam,
        bool isExhausted,
        bool isLowTime,
        bool isActivelyCountingEntertainment,
        bool isOnBreak)
    {
        if (isLockedOrBedtime || isExhausted)
        {
            return TrayVisualState.ExhaustedOrLocked;
        }

        if (isParentMode)
        {
            return TrayVisualState.ParentMode;
        }

        if (!isLinked || !isOnline)
        {
            return TrayVisualState.OfflineOrUnlinked;
        }

        if (isLowTime)
        {
            return TrayVisualState.LowTime;
        }

        if (isStudyOrExam)
        {
            return TrayVisualState.Study;
        }

        if (isActivelyCountingEntertainment)
        {
            return TrayVisualState.Entertainment;
        }

        if (isOnBreak)
        {
            return TrayVisualState.Break;
        }

        return TrayVisualState.Protected;
    }

    public static Color GetStateColor(TrayVisualState state) => state switch
    {
        TrayVisualState.Protected => Color.FromArgb(255, 16, 185, 129),        // Emerald
        TrayVisualState.Study => Color.FromArgb(255, 37, 99, 235),             // Blue
        TrayVisualState.Entertainment => Color.FromArgb(255, 124, 58, 237),    // Purple
        TrayVisualState.Break => Color.FromArgb(255, 13, 148, 136),            // Teal
        TrayVisualState.LowTime => Color.FromArgb(255, 245, 158, 11),          // Amber
        TrayVisualState.ExhaustedOrLocked => Color.FromArgb(255, 220, 38, 38), // Red
        TrayVisualState.ParentMode => Color.FromArgb(255, 234, 179, 8),        // Yellow
        TrayVisualState.OfflineOrUnlinked => Color.FromArgb(255, 100, 116, 139), // Slate
        _ => Color.FromArgb(255, 79, 70, 229)
    };

    public static string GetStateShortLabel(TrayVisualState state) => state switch
    {
        TrayVisualState.Protected => "Đang bảo vệ",
        TrayVisualState.Study => "Đang học tập",
        TrayVisualState.Entertainment => "Đang giải trí",
        TrayVisualState.Break => "Đang nghỉ",
        TrayVisualState.LowTime => "Sắp hết giờ",
        TrayVisualState.ExhaustedOrLocked => "Đang khóa / Hết giờ",
        TrayVisualState.ParentMode => "Chế độ bố mẹ",
        TrayVisualState.OfflineOrUnlinked => "Ngoại tuyến",
        _ => "Đang bảo vệ"
    };

    public static string FormatRemainingDisplay(int? remainingSeconds, bool isUnlimited, bool isLoaded)
    {
        if (!isLoaded)
        {
            return "Đang cập nhật";
        }

        if (isUnlimited)
        {
            return "Không giới hạn";
        }

        int secs = Math.Max(0, remainingSeconds ?? 0);
        if (secs >= 3600)
        {
            int hours = secs / 3600;
            int mins = (secs % 3600) / 60;
            return mins > 0 ? $"{hours} giờ {mins} phút" : $"{hours} giờ";
        }

        int m = secs / 60;
        int s = secs % 60;
        return $"{m:D2}:{s:D2}";
    }

    public static string FormatUsedLimitDisplay(int usedSeconds, int? limitSeconds, int bonusSeconds)
    {
        int clampedUsed = Math.Max(0, usedSeconds);
        string usedText = clampedUsed >= 3600
            ? $"{clampedUsed / 3600}:{(clampedUsed % 3600) / 60:D2}:{clampedUsed % 60:D2}"
            : $"{clampedUsed / 60:D2}:{clampedUsed % 60:D2}";

        if (!limitSeconds.HasValue || limitSeconds.Value <= 0)
        {
            return $"Đã dùng {usedText}";
        }

        int limitMinutes = Math.Max(1, (int)Math.Round(limitSeconds.Value / 60.0));
        string bonusText = bonusSeconds >= 60 ? $" (+{bonusSeconds / 60}p thưởng)" : string.Empty;
        return $"Đã dùng {usedText} / {limitMinutes} phút{bonusText}";
    }

    public static string FormatCompactDuration(int seconds)
    {
        int clamped = Math.Max(0, seconds);
        if (clamped >= 3600)
        {
            int hours = clamped / 3600;
            int mins = (clamped % 3600) / 60;
            return $"{hours}h {mins:D2}p";
        }

        int m = clamped / 60;
        int s = clamped % 60;
        return m >= 10 ? $"{m}p" : $"{m:D2}:{s:D2}";
    }

    public static double GetProgressPercent(int usedSeconds, int? limitSeconds)
    {
        if (!limitSeconds.HasValue || limitSeconds.Value <= 0)
        {
            return 0;
        }

        double pct = (Math.Max(0, usedSeconds) * 100.0) / limitSeconds.Value;
        return Math.Clamp(pct, 0, 100);
    }

    public static string GetProgressBand(double percent)
    {
        if (percent >= 100)
        {
            return "red";
        }

        if (percent >= 90)
        {
            return "orange";
        }

        if (percent >= 70)
        {
            return "amber";
        }

        return "blue";
    }

    public static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return "Chưa liên kết";
        }

        string trimmed = email.Trim();
        int atIndex = trimmed.IndexOf('@');
        if (atIndex <= 1)
        {
            return atIndex == 1 ? $"*{trimmed[atIndex..]}" : "***";
        }

        string local = trimmed[..atIndex];
        string domain = trimmed[atIndex..];
        int visiblePrefix = local.Length <= 3 ? 1 : 2;
        return $"{local[..visiblePrefix]}***{domain}";
    }

    /// <summary>
    /// Formats a tooltip within WinForms NotifyIcon's 63-char limit (or custom limit)
    /// without splitting UTF-16 surrogate pairs or combining grapheme clusters.
    /// </summary>
    public static string BuildSafeTooltip(string? line1, string? line2 = null, string? line3 = null, int maxLength = 63)
    {
        var parts = new List<string>(3);
        if (!string.IsNullOrWhiteSpace(line1))
        {
            parts.Add(line1.Trim());
        }

        if (!string.IsNullOrWhiteSpace(line2))
        {
            parts.Add(line2.Trim());
        }

        if (!string.IsNullOrWhiteSpace(line3))
        {
            parts.Add(line3.Trim());
        }

        string combined = parts.Count == 0 ? "KidGuard" : string.Join("\n", parts);
        if (combined.Length <= maxLength)
        {
            return combined;
        }

        if (maxLength <= 0)
        {
            return string.Empty;
        }

        int[] textElementIndices = StringInfo.ParseCombiningCharacters(combined);
        int cutIndex = 0;
        for (int i = 0; i < textElementIndices.Length; i++)
        {
            int nextEnd = i + 1 < textElementIndices.Length
                ? textElementIndices[i + 1]
                : combined.Length;
            if (nextEnd <= maxLength - 1)
            {
                cutIndex = nextEnd;
            }
            else
            {
                break;
            }
        }

        return cutIndex > 0 ? $"{combined[..cutIndex]}…" : "…";
    }

    private static Icon CreateShieldIcon(TrayVisualState state)
    {
        const int size = 32;
        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            Color primary = GetStateColor(state);
            Color darkEdge = Color.FromArgb(
                255,
                Math.Max(0, primary.R - 35),
                Math.Max(0, primary.G - 35),
                Math.Max(0, primary.B - 35));

            var shieldPoints = new[]
            {
                new PointF(16f, 2f),
                new PointF(28f, 6.5f),
                new PointF(27.5f, 16.5f),
                new PointF(16f, 29.5f),
                new PointF(4.5f, 16.5f),
                new PointF(4f, 6.5f)
            };

            using var shieldPath = new GraphicsPath();
            shieldPath.AddPolygon(shieldPoints);
            using (var fillBrush = new LinearGradientBrush(new Rectangle(0, 0, size, size), primary, darkEdge, 65f))
            {
                g.FillPath(fillBrush, shieldPath);
            }

            using (var borderPen = new Pen(Color.FromArgb(190, 255, 255, 255), 1.4f))
            {
                g.DrawPath(borderPen, shieldPath);
            }

            // Inner white emblem dot/check so state is recognizable without relying on color alone
            using var whitePen = new Pen(Color.White, 2.4f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };

            switch (state)
            {
                case TrayVisualState.ExhaustedOrLocked:
                    g.DrawLine(whitePen, 12f, 11.5f, 20f, 19.5f);
                    g.DrawLine(whitePen, 20f, 11.5f, 12f, 19.5f);
                    break;
                case TrayVisualState.ParentMode:
                    g.DrawArc(whitePen, 11.5f, 10f, 9f, 9f, 180f, 180f);
                    using (var lockBrush = new SolidBrush(Color.White))
                    {
                        g.FillRectangle(lockBrush, 10.5f, 14f, 11f, 7.5f);
                    }
                    break;
                case TrayVisualState.LowTime:
                    g.DrawLine(whitePen, 16f, 9.5f, 16f, 16.5f);
                    using (var dotBrush = new SolidBrush(Color.White))
                    {
                        g.FillEllipse(dotBrush, 14.4f, 19.2f, 3.2f, 3.2f);
                    }
                    break;
                case TrayVisualState.OfflineOrUnlinked:
                    g.DrawLine(whitePen, 11.5f, 16f, 20.5f, 16f);
                    break;
                default:
                    g.DrawLines(whitePen, new[]
                    {
                        new PointF(11f, 15.8f),
                        new PointF(14.6f, 19.4f),
                        new PointF(21.5f, 12.2f)
                    });
                    break;
            }
        }

        IntPtr hIcon = bitmap.GetHicon();
        try
        {
            using var tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (Icon icon in _cache.Values)
            {
                try
                {
                    icon.Dispose();
                }
                catch
                {
                    // Ignore disposal errors during shutdown
                }
            }

            _cache.Clear();
        }
    }
}
