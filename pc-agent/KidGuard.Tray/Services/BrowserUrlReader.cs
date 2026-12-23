using System.Windows.Automation;

namespace KidGuard.Tray.Services;

/// <summary>
/// Reads the active browser address-bar URL strictly in RAM via Windows UI Automation.
/// URLs are never logged, persisted to disk, or uploaded to the cloud.
/// </summary>
internal static class BrowserUrlReader
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(1000);
    private const int MaxVisitedNodes = 400;
    private const int MaxTreeDepth = 12;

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

    public static string? TryGetActiveUrl(IntPtr hwnd, string processAndTitle)
    {
        if (string.IsNullOrEmpty(processAndTitle))
        {
            return TryGetActiveUrl(hwnd, string.Empty, string.Empty);
        }

        int sepIdx = processAndTitle.IndexOf('\0');
        if (sepIdx >= 0)
        {
            return TryGetActiveUrl(hwnd, processAndTitle[..sepIdx], processAndTitle[(sepIdx + 1)..]);
        }

        return TryGetActiveUrl(hwnd, string.Empty, processAndTitle);
    }

    public static string? TryGetActiveUrl(IntPtr hwnd, string processName, string windowTitle)
    {
        if (hwnd == IntPtr.Zero)
        {
            return null;
        }

        DateTime nowUtc = DateTime.UtcNow;
        lock (CacheLock)
        {
            if (_cachedHwnd == hwnd
                && !string.IsNullOrEmpty(_cachedUrl)
                && string.Equals(_cachedTitle, windowTitle, StringComparison.Ordinal)
                && (nowUtc - _cachedAtUtc) < CacheTtl)
            {
                return _cachedUrl;
            }
        }

        bool isFirefoxFamily = IsFirefoxProcess(processName);
        string? url = ReadAddressBarUrlSafe(hwnd, isFirefoxFamily);

        lock (CacheLock)
        {
            if (!string.IsNullOrEmpty(url))
            {
                _cachedHwnd = hwnd;
                _cachedTitle = windowTitle;
                _cachedUrl = url;
                _cachedAtUtc = nowUtc;
            }
            else if (_cachedHwnd == hwnd)
            {
                _cachedUrl = null;
                _cachedAtUtc = DateTime.MinValue;
            }
        }

        return url;
    }

    private static bool IsFirefoxProcess(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return false;
        }

        return processName.Contains("firefox", StringComparison.OrdinalIgnoreCase)
            || processName.Contains("librewolf", StringComparison.OrdinalIgnoreCase)
            || processName.Contains("waterfox", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ReadAddressBarUrlSafe(IntPtr hwnd, bool isFirefoxFamily)
    {
        try
        {
            // Guard against hung browser UI threads by running UIA on a short-lived background check.
            string? result = null;
            Task readTask = Task.Run(() =>
            {
                try
                {
                    result = ReadAddressBarUrlCore(hwnd, isFirefoxFamily);
                }
                catch
                {
                    result = null;
                }
            });

            if (readTask.Wait(Timeout))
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

    private static string? ReadAddressBarUrlCore(IntPtr hwnd, bool isFirefoxFamily)
    {
        AutomationElement? root = AutomationElement.FromHandle(hwnd);
        if (root is null)
        {
            return null;
        }

        // Only query Firefox's urlbar-input on Firefox-family browsers; running FindFirst(Descendants)
        // on Chromium browsers traverses the entire page DOM (e.g. Facebook) and times out.
        if (isFirefoxFamily)
        {
            AutomationElement? firefoxUrlBar = root.FindFirst(
                TreeScope.Descendants,
                new AndCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "urlbar-input")));
            if (TryExtractValue(firefoxUrlBar, out string? firefoxUrl))
            {
                return firefoxUrl;
            }
        }

        // Chromium family (Chrome, Edge, Brave, Cốc Cốc, Opera):
        // Walk the UI Automation control tree while explicitly skipping ControlType.Document
        // so we never descend into the web page DOM (finishes in ~15-220ms even on heavy SPAs).
        TreeWalker walker = TreeWalker.ControlViewWalker;
        var stack = new Stack<(AutomationElement Element, int Depth)>();
        stack.Push((root, 0));

        string? fallbackCandidate = null;
        int visited = 0;

        while (stack.Count > 0 && visited < MaxVisitedNodes)
        {
            (AutomationElement element, int depth) = stack.Pop();
            visited++;

            try
            {
                ControlType controlType = element.Current.ControlType;
                if (controlType == ControlType.Document)
                {
                    continue;
                }

                if (controlType == ControlType.Edit)
                {
                    string name = element.Current.Name ?? string.Empty;
                    if (TryExtractValue(element, out string? value) && !string.IsNullOrWhiteSpace(value))
                    {
                        if (MatchesAddressBarName(name))
                        {
                            return value;
                        }

                        if (fallbackCandidate is null && LooksLikeUrlValue(value))
                        {
                            fallbackCandidate = value;
                        }
                    }
                }

                if (depth < MaxTreeDepth)
                {
                    AutomationElement? child = walker.GetFirstChild(element);
                    while (child is not null)
                    {
                        stack.Push((child, depth + 1));
                        child = walker.GetNextSibling(child);
                    }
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
