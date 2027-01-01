using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace KidGuard.Tray.Services;

/// <summary>
/// Applies calm Windows 11 Fluent Light/Dark/High-Contrast brush tokens to Tray popups.
/// </summary>
public static class TrayThemeHelper
{
    public static bool IsDarkModeEnabled()
    {
        if (SystemParameters.HighContrast)
        {
            return false;
        }

        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            object? value = key?.GetValue("AppsUseLightTheme");
            return value is int intValue && intValue == 0;
        }
        catch
        {
            return false;
        }
    }

    public static void ApplyToWindow(FrameworkElement target)
    {
        ResourceDictionary res = target.Resources;

        if (SystemParameters.HighContrast)
        {
            res["TrayBg"] = System.Windows.SystemColors.WindowBrush;
            res["TraySurface"] = System.Windows.SystemColors.WindowBrush;
            res["TraySubtle"] = System.Windows.SystemColors.ControlBrush;
            res["TrayBorder"] = System.Windows.SystemColors.WindowFrameBrush;
            res["TrayTextPrimary"] = System.Windows.SystemColors.WindowTextBrush;
            res["TrayTextSecondary"] = System.Windows.SystemColors.GrayTextBrush;
            res["TrayAccent"] = System.Windows.SystemColors.HighlightBrush;
            res["TrayAccentText"] = System.Windows.SystemColors.HighlightTextBrush;
            res["TrayTrack"] = System.Windows.SystemColors.ControlBrush;
            return;
        }

        if (IsDarkModeEnabled())
        {
            res["TrayBg"] = CreateFrozen("#0B1220");
            res["TraySurface"] = CreateFrozen("#151F32");
            res["TraySubtle"] = CreateFrozen("#1E293B");
            res["TrayBorder"] = CreateFrozen("#2A3852");
            res["TrayTextPrimary"] = CreateFrozen("#F1F5F9");
            res["TrayTextSecondary"] = CreateFrozen("#94A3B8");
            res["TrayAccent"] = CreateFrozen("#6366F1");
            res["TrayAccentText"] = CreateFrozen("#FFFFFF");
            res["TrayTrack"] = CreateFrozen("#27344D");
        }
        else
        {
            res["TrayBg"] = CreateFrozen("#F5F7FB");
            res["TraySurface"] = CreateFrozen("#FFFFFF");
            res["TraySubtle"] = CreateFrozen("#EEF2F8");
            res["TrayBorder"] = CreateFrozen("#E2E8F0");
            res["TrayTextPrimary"] = CreateFrozen("#0F172A");
            res["TrayTextSecondary"] = CreateFrozen("#64748B");
            res["TrayAccent"] = CreateFrozen("#4F46E5");
            res["TrayAccentText"] = CreateFrozen("#FFFFFF");
            res["TrayTrack"] = CreateFrozen("#E2E8F0");
        }
    }

    public static SolidColorBrush CreateFrozen(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }
}
