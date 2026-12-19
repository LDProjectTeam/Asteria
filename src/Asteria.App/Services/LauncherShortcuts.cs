using System.IO;
using System.Runtime.InteropServices;
using Asteria.Core.Helpers;
using static System.Environment;

namespace Asteria.App.Services;

internal static class LauncherShortcuts
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern void SHChangeNotify(int eventId, uint flags, string path, IntPtr unused);

    public static void ApplyIcon(string file)
    {
        var root = AppContext.BaseDirectory;
        var icon = Path.Combine(root, "Icons", file);
        if (!File.Exists(icon))
            return;

        var pinned = Path.Combine(GetFolderPath(SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        var programs = GetFolderPath(SpecialFolder.Programs);
        // Only touch this user's links to this installation. Never create or re-pin a shortcut.
        foreach (var folder in new[] { GetFolderPath(SpecialFolder.DesktopDirectory), programs,
                     Path.Combine(programs, "Asteria"), pinned })
        {
            if (!Path.IsPathFullyQualified(folder))
                continue;
            try
            {
                if (!Directory.Exists(folder))
                    continue;
                foreach (var path in Directory.EnumerateFiles(folder, "Asteria*.lnk"))
                    UpdateLink(path, root, icon);
                var legacy = Path.Combine(folder, "Vellum.lnk");
                if (File.Exists(legacy))
                    UpdateLink(legacy, root, icon);
            }
            catch (Exception ex)
            {
                AppLog.Warn("Shortcuts", $"Could not refresh the launcher icon in {folder}.", ex);
            }
        }
    }

    internal static void UpdateLink(string path, string root, string icon)
    {
        object? shell = null, shortcut = null;
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null)
                return;

            shell = Activator.CreateInstance(type);
            shortcut = ((dynamic)shell!).CreateShortcut(path);
            dynamic link = shortcut;
            string target = ExpandEnvironmentVariables((string)link.TargetPath);
            if (!target.Equals(Path.Combine(root, "Asteria.exe"), StringComparison.OrdinalIgnoreCase) &&
                !target.Equals(BootstrapperPaths.Resolve(root), StringComparison.OrdinalIgnoreCase))
                return;

            var location = icon + ",0";
            if (location.Equals((string)link.IconLocation, StringComparison.OrdinalIgnoreCase))
                return;

            link.IconLocation = location;
            link.Save();
            SHChangeNotify(0x00002000, 0x0005, path, IntPtr.Zero); // SHCNE_UPDATEITEM, SHCNF_PATHW
        }
        finally
        {
            if (shortcut != null) Marshal.FinalReleaseComObject(shortcut);
            if (shell != null) Marshal.FinalReleaseComObject(shell);
        }
    }
}
