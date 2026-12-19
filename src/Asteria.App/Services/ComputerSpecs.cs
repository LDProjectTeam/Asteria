using Microsoft.Win32;
using System.IO;
using System.Runtime.InteropServices;
using Asteria.Core.Helpers;

namespace Asteria.App.Services;

internal static class ComputerSpecs
{
    [DllImport("kernel32.dll")]
    private static extern bool GetPhysicallyInstalledSystemMemory(out ulong kilobytes);

    private static readonly Lazy<long> Memory = new(() =>
        GetPhysicallyInstalledSystemMemory(out var kb) ? (long)(kb / 1024) : 0);

    private static readonly Lazy<string> Hardware = new(() =>
    {
        var parts = new List<string> { Environment.OSVersion.VersionString };
        if (Memory.Value > 0) parts.Add($"RAM  {Memory.Value / 1024d:0.#} GiB");
        try
        {
            if (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0",
                "ProcessorNameString", null) is string cpu) parts.Add(cpu.Trim());
            using var video = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Video");
            if (video != null)
            {
                foreach (var key in video.GetSubKeyNames())
                {
                    using var adapter = video.OpenSubKey(key + @"\0000");
                    if (adapter?.GetValue("DriverDesc") is string gpu && !parts.Contains(gpu)) parts.Add(gpu);
                }
            }
        }
        catch (Exception ex) { AppLog.Warn("Hardware", "Device information unavailable.", ex); }
        return string.Join("   ·   ", parts);
    });

    public static string Summary => Hardware.Value;

    public static string Compare(string text, string folder)
    {
        var results = new List<string>();
        if (PlayerTools.RequiredRam(text) is int gb && Memory.Value > 0)
            results.Add(LocalizationManager.GetString(Memory.Value >= 1024L * gb ? "PlayerEnough" : "PlayerShort") + $" ({gb} GiB)");
        if (PlayerTools.RequiredStorage(text) is int storage && Path.GetPathRoot(folder) is { Length: > 0 } root)
        {
            try
            {
                var disk = new DriveInfo(root);
                if (disk.DriveType == DriveType.Fixed)
                {
                    var free = disk.AvailableFreeSpace / (double)(1L << 30);
                    results.Add($"{root}   {free:0.#} GiB {(free >= storage ? "≥" : "<")} {storage} GiB");
                }
            }
            catch (Exception ex) { AppLog.Warn("Hardware", "Disk information unavailable.", ex); }
        }
        return results.Count == 0 ? LocalizationManager.GetString("PlayerNoRam") : string.Join("   ·   ", results);
    }
}
