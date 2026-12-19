using System.Globalization;
using KidGuard.Shared.Models;

namespace KidGuard.Shared.Helpers;

/// <summary>
/// Result of evaluating a per-app daily usage limit.
/// </summary>
public sealed record PerAppLimitEvaluation(
    bool HasLimit,
    int LimitMinutes,
    int RemainingSeconds,
    bool IsExceeded,
    int? WarningMinutes);

/// <summary>
/// Effective curfew window after applying any active single-day <see cref="TodayOverride"/>.
/// </summary>
public sealed record EffectiveCurfewResult(
    bool IsDisabledToday,
    string? EffectiveStartHHmm,
    string? EffectiveEndHHmm);

/// <summary>
/// Pure evaluation engine for Always-Allowed study apps, per-app daily limits,
/// and "Today Only" temporary quota / bedtime overrides.
/// </summary>
public static class AppQuotaEvaluator
{
    /// <summary>
    /// Normalizes a process name or executable path to lowercase without <c>.exe</c> extension.
    /// </summary>
    public static string NormalizeProcessName(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return string.Empty;
        }

        string cleaned = processName.Trim().Trim('"', '\'').Trim();
        if (cleaned.Length == 0)
        {
            return string.Empty;
        }

        if (cleaned.Contains('\\') || cleaned.Contains('/'))
        {
            cleaned = Path.GetFileName(cleaned);
        }

        if (cleaned.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned[..^4];
        }

        return cleaned.Trim().ToLowerInvariant();
    }

    /// <summary>
    /// Returns true if <paramref name="processName"/> matches any entry in <paramref name="alwaysAllowedApps"/>.
    /// </summary>
    public static bool IsAlwaysAllowed(string? processName, IEnumerable<string>? alwaysAllowedApps)
    {
        string normalized = NormalizeProcessName(processName);
        if (normalized.Length == 0 || alwaysAllowedApps is null)
        {
            return false;
        }

        foreach (string allowed in alwaysAllowedApps)
        {
            if (string.Equals(normalized, NormalizeProcessName(allowed), StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Evaluates whether <paramref name="processName"/> has a per-app daily limit, how much time remains,
    /// whether it is exceeded, and whether a 5-minute or 1-minute warning threshold applies.
    /// </summary>
    public static PerAppLimitEvaluation EvaluatePerAppLimit(
        string? processName,
        int usedSecondsToday,
        IReadOnlyDictionary<string, int>? perAppLimits)
    {
        string normalized = NormalizeProcessName(processName);
        if (normalized.Length == 0 || perAppLimits is null || perAppLimits.Count == 0)
        {
            return new PerAppLimitEvaluation(false, 0, 0, false, null);
        }

        int? matchedLimitMinutes = null;
        if (perAppLimits.TryGetValue(normalized, out int directLimit))
        {
            matchedLimitMinutes = directLimit;
        }
        else
        {
            foreach ((string key, int val) in perAppLimits)
            {
                if (string.Equals(normalized, NormalizeProcessName(key), StringComparison.Ordinal))
                {
                    matchedLimitMinutes = val;
                    break;
                }
            }
        }

        if (!matchedLimitMinutes.HasValue || matchedLimitMinutes.Value <= 0)
        {
            return new PerAppLimitEvaluation(false, 0, 0, false, null);
        }

        int limitMinutes = matchedLimitMinutes.Value;
        int limitSeconds = limitMinutes * 60;
        int clampedUsed = Math.Max(0, usedSecondsToday);
        int remainingSeconds = Math.Max(0, limitSeconds - clampedUsed);
        bool isExceeded = clampedUsed >= limitSeconds;

        int? warningMinutes = null;
        if (!isExceeded)
        {
            if (remainingSeconds <= 60)
            {
                warningMinutes = 1;
            }
            else if (remainingSeconds <= 300)
            {
                warningMinutes = 5;
            }
        }

        return new PerAppLimitEvaluation(
            HasLimit: true,
            LimitMinutes: limitMinutes,
            RemainingSeconds: remainingSeconds,
            IsExceeded: isExceeded,
            WarningMinutes: warningMinutes);
    }

    /// <summary>
    /// Returns true if <paramref name="todayOverride"/> applies to the local date of <paramref name="localNow"/>.
    /// </summary>
    public static bool IsTodayOverrideActive(TodayOverride? todayOverride, DateTime localNow)
    {
        if (todayOverride is null || string.IsNullOrWhiteSpace(todayOverride.Date))
        {
            return false;
        }

        DateTime normalizedLocal = NormalizeLocal(localNow);
        string todayDate = normalizedLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return string.Equals(todayOverride.Date.Trim(), todayDate, StringComparison.Ordinal);
    }

    /// <summary>
    /// Computes the effective daily quota in minutes by adding <see cref="TodayOverride.ExtraQuotaMinutes"/>
    /// when the override is active for <paramref name="localNow"/>.
    /// </summary>
    public static int ComputeEffectiveDailyQuotaMinutes(
        int baseDailyMinutes,
        TodayOverride? todayOverride,
        DateTime localNow)
    {
        int safeBase = Math.Max(0, baseDailyMinutes);
        if (IsTodayOverrideActive(todayOverride, localNow) && todayOverride!.ExtraQuotaMinutes > 0)
        {
            return safeBase + todayOverride.ExtraQuotaMinutes;
        }

        return safeBase;
    }

    /// <summary>
    /// Computes the effective curfew window for <paramref name="localNow"/>, applying
    /// <see cref="TodayOverride.DisableBedtimeToday"/> and <see cref="TodayOverride.BedtimeExtensionMinutes"/>
    /// (wrapping cleanly past 00:00).
    /// </summary>
    public static EffectiveCurfewResult ComputeEffectiveCurfew(
        string? startHHmm,
        string? endHHmm,
        TodayOverride? todayOverride,
        DateTime localNow)
    {
        string? trimmedStart = string.IsNullOrWhiteSpace(startHHmm) ? null : startHHmm.Trim();
        string? trimmedEnd = string.IsNullOrWhiteSpace(endHHmm) ? null : endHHmm.Trim();

        if (!IsTodayOverrideActive(todayOverride, localNow))
        {
            return new EffectiveCurfewResult(false, trimmedStart, trimmedEnd);
        }

        if (todayOverride!.DisableBedtimeToday)
        {
            return new EffectiveCurfewResult(true, null, null);
        }

        if (todayOverride.BedtimeExtensionMinutes <= 0 || !TryParseHHmm(trimmedStart, out int startMinutes))
        {
            return new EffectiveCurfewResult(false, trimmedStart, trimmedEnd);
        }

        const int minutesPerDay = 24 * 60;
        int extension = todayOverride.BedtimeExtensionMinutes;

        if (TryParseHHmm(trimmedEnd, out int endMinutes) && startMinutes != endMinutes)
        {
            int curfewDuration = startMinutes < endMinutes
                ? endMinutes - startMinutes
                : (minutesPerDay - startMinutes) + endMinutes;

            if (extension >= curfewDuration)
            {
                return new EffectiveCurfewResult(true, null, null);
            }
        }

        int extendedStart = (startMinutes + extension) % minutesPerDay;
        string formattedStart = $"{extendedStart / 60:D2}:{extendedStart % 60:D2}";
        string? formattedEnd = TryParseHHmm(trimmedEnd, out int parsedEnd)
            ? $"{parsedEnd / 60:D2}:{parsedEnd % 60:D2}"
            : trimmedEnd;

        return new EffectiveCurfewResult(false, formattedStart, formattedEnd);
    }

    private static DateTime NormalizeLocal(DateTime dt) =>
        dt.Kind == DateTimeKind.Utc ? dt.ToLocalTime() : dt;

    private static bool TryParseHHmm(string? raw, out int totalMinutes)
    {
        totalMinutes = 0;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        string[] parts = raw.Trim().Split(':');
        if (parts.Length != 2)
        {
            return false;
        }

        if (!int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int hour)
            || !int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int minute))
        {
            return false;
        }

        if (hour is < 0 or > 23 || minute is < 0 or > 59)
        {
            return false;
        }

        totalMinutes = (hour * 60) + minute;
        return true;
    }
}
