using System;
using System.IO;

namespace Asteria.Core.Helpers;

public static class BootstrapperPaths
{
    public const string LegacyName = "Vellum.Bootstrapper.exe";
    private const string CurrentName = "Asteria.Bootstrapper.exe";

    // A self-update replaces the executable in place. Existing Vellum shortcuts
    // therefore continue to point to the updated binary under its original name.
    public static string Resolve(string root)
    {
        foreach (var name in new[] { CurrentName, LegacyName })
        {
            var nested = Path.Combine(root, "Bootstrapper", name);
            if (File.Exists(nested)) return nested;
            var flat = Path.Combine(root, name);
            if (File.Exists(flat)) return flat;
        }
        return Path.Combine(root, "Bootstrapper", CurrentName);
    }

    internal static bool IsReserved(string normalizedPath)
        => normalizedPath.StartsWith("Bootstrapper/", StringComparison.OrdinalIgnoreCase)
            || normalizedPath.Equals(CurrentName, StringComparison.OrdinalIgnoreCase)
            || normalizedPath.Equals(LegacyName, StringComparison.OrdinalIgnoreCase);
}
