using System;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Asteria.App.Services;

/// <summary>Shares the chosen icon between launcher windows and the notification area.</summary>
internal static class WindowIconRefresher
{
    internal const string Modern = "ASTERIA_taskbar.ico";
    internal const string Legacy = "ASTERIA_icon_light.ico";
    internal const string LegacyResource = "AsteriaUseLegacyIcon";
    private const string Personalize = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private static Uri? _activeIcon;

    private static bool IsLightTaskbar()
    {
        try
        {
            // The Windows shell and applications can have different color modes.
            return Registry.GetValue(Personalize, "SystemUsesLightTheme", 0) is 1;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return false;
        }
    }

    public static Uri Apply(string mode, bool legacy)
    {
        bool black = mode switch
        {
            "black" => true,
            "white" => false,
            _ => IsLightTaskbar()
        };
        var file = legacy ? Legacy : black ? "ASTERIA_taskbar_black.ico" : Modern;
        var assembly = typeof(WindowIconRefresher).Assembly.GetName().Name;
        var uri = new Uri($"pack://application:,,,/{assembly};component/Assets/{file}");
        if (_activeIcon != uri)
        {
            Application.Current.Resources[LegacyResource] = legacy;
            // Keep the ICO frames available so WPF can pick the native size for each window.
            Application.Current.Resources["AsteriaTaskbarIcon"] =
                BitmapFrame.Create(uri, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            _activeIcon = uri;
        }

        return uri;
    }
}
