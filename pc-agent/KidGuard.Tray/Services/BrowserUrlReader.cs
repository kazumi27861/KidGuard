using System.Windows.Automation;

namespace KidGuard.Tray.Services;

/// <summary>
/// Reads the active browser address-bar URL strictly in RAM via Windows UI Automation.
/// URLs are never logged, persisted to disk, or uploaded to the cloud.
/// </summary>
internal static class BrowserUrlReader
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMilliseconds(1500);
    private static readonly object CacheLock = new();

    private static IntPtr _cachedHwnd;
    private static string _cachedTitle = string.Empty;
    private static string? _cachedUrl;
    private static DateTime _cachedAtUtc = DateTime.MinValue;

    // Known localized address-bar names across Chrome, Edge, Brave, Cốc Cốc, Opera, and Firefox.
    private static readonly string[] AddressBarNameHints =
    [
        "address and search bar",
        "search with",
        "thanh địa chỉ",
        "địa chỉ và tìm kiếm",
        "location bar",
        "url bar"
    ];

    public static string? TryGetActiveUrl(IntPtr hwnd, string windowTitle)
    {
        if (hwnd == IntPtr.Zero)
        {
            return null;
        }

        DateTime nowUtc = DateTime.UtcNow;
        lock (CacheLock)
        {
            if (_cachedHwnd == hwnd
                && string.Equals(_cachedTitle, windowTitle, StringComparison.Ordinal)
                && (nowUtc - _cachedAtUtc) < CacheTtl)
            {
                return _cachedUrl;
            }
        }

        string? url = ReadAddressBarUrlSafe(hwnd);

        lock (CacheLock)
        {
            _cachedHwnd = hwnd;
            _cachedTitle = windowTitle;
            _cachedUrl = url;
            _cachedAtUtc = nowUtc;
        }

        return url;
    }

    private static string? ReadAddressBarUrlSafe(IntPtr hwnd)
    {
        try
        {
            // Guard against hung browser UI threads by running UIA on a short-lived background check.
            string? result = null;
            Task readTask = Task.Run(() =>
            {
                try
                {
                    result = ReadAddressBarUrlCore(hwnd);
                }
                catch
                {
                    result = null;
                }
            });

            if (readTask.Wait(TimeSpan.FromMilliseconds(350)))
            {
                return result;
            }
        }
        catch
        {
            // Swallow transient UIA/COM errors cleanly so the 2-second scan loop never stalls.
        }

        return null;
    }

    private static string? ReadAddressBarUrlCore(IntPtr hwnd)
    {
        AutomationElement? root = AutomationElement.FromHandle(hwnd);
        if (root is null)
        {
            return null;
        }

        // Fast path for Firefox (AutomationId = "urlbar-input")
        AutomationElement? firefoxUrlBar = root.FindFirst(
            TreeScope.Descendants,
            new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                new PropertyCondition(AutomationElement.AutomationIdProperty, "urlbar-input")));
        if (TryExtractValue(firefoxUrlBar, out string? firefoxUrl))
        {
            return firefoxUrl;
        }

        // Chromium family (Chrome, Edge, Brave, Cốc Cốc, Opera): look for toolbar Edit controls.
        AutomationElementCollection? editControls = root.FindAll(
            TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
        if (editControls is null || editControls.Count == 0)
        {
            return null;
        }

        string? fallbackCandidate = null;
        foreach (AutomationElement element in editControls)
        {
            try
            {
                string name = element.Current.Name ?? string.Empty;
                if (!TryExtractValue(element, out string? value) || string.IsNullOrWhiteSpace(value))
                {
                    continue;
                }

                if (MatchesAddressBarName(name))
                {
                    return value;
                }

                if (fallbackCandidate is null && LooksLikeUrlValue(value))
                {
                    fallbackCandidate = value;
                }
            }
            catch
            {
                // Element vanished mid-scan (tab switch/close).
            }
        }

        return fallbackCandidate;
    }

    private static bool MatchesAddressBarName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        foreach (string hint in AddressBarNameHints)
        {
            if (name.Contains(hint, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool LooksLikeUrlValue(string value)
    {
        string trimmed = value.Trim();
        if (trimmed.Contains(' '))
        {
            return false;
        }

        return trimmed.Contains('.')
            && (trimmed.Contains('/')
                || trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
    }

    private static bool TryExtractValue(AutomationElement? element, out string? value)
    {
        value = null;
        if (element is null)
        {
            return false;
        }

        if (element.TryGetCurrentPattern(ValuePattern.Pattern, out object? patternObj)
            && patternObj is ValuePattern valuePattern)
        {
            string? raw = valuePattern.Current.Value;
            if (!string.IsNullOrWhiteSpace(raw))
            {
                value = raw.Trim();
                return true;
            }
        }

        return false;
    }
}
