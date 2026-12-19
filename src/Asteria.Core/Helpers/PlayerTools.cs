using System.Text.RegularExpressions;

namespace Asteria.Core.Helpers;

public sealed record CatalogSelection(string Genre = "", int? Year = null, int? MaxGiB = null)
{
    public bool Active => Genre.Length > 0 || Year.HasValue || MaxGiB.HasValue;
    public bool Matches(IEnumerable<string> genres, int? year, long bytes) =>
        (!Year.HasValue || Year == year) &&
        (!MaxGiB.HasValue || bytes > 0 && bytes <= MaxGiB * (1L << 30)) &&
        (Genre.Length == 0 || genres.Any(x => x.Contains(Genre, StringComparison.OrdinalIgnoreCase)));
}

public static class PlayerTools
{
    public static int? RequiredRam(string text)
    {
        var match = Regex.Match(text, @"(?:^|\n)\s*[•-]?\s*(?:memory|ram|оперативная память|оперативна пам[’'‘]?ять|память|пам[’'‘]?ять)\s*:?\s*(\d{1,3})\s*(?:GB|ГБ)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success && int.TryParse(match.Groups[1].Value, out var gb) && gb > 0 ? gb : null;
    }

    public static int? RequiredStorage(string text)
    {
        var match = Regex.Match(text, @"(?:^|\n)\s*[•-]?\s*(?:storage|hard drive|место на диске|місце на диску|диск)\s*:?\s*(\d{1,4})\s*(?:GB|ГБ)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success && int.TryParse(match.Groups[1].Value, out var gb) && gb > 0 ? gb : null;
    }

    // Only inspect the direct children of a selected games library, never a whole drive.
    public static IReadOnlyList<string> FindGames(string root, IEnumerable<string> known)
    {
        var found = new List<string>();
        if (!Directory.Exists(root) || Path.GetPathRoot(Path.GetFullPath(root)) == Path.GetFullPath(root))
            return found;
        var seen = known.Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => Path.TrimEndingDirectorySeparator(Path.GetFullPath(x)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint |
            FileAttributes.System | FileAttributes.Hidden, IgnoreInaccessible = true };
        foreach (var folder in Directory.EnumerateDirectories(root, "*", options))
        {
            if (seen.Contains(folder) || Path.GetFileName(folder).Equals("staging", StringComparison.OrdinalIgnoreCase))
                continue;
            var exe = GameExecutableLocator.FindMainExecutable(folder);
            if (exe != null && !seen.Contains(exe)) found.Add(exe);
        }
        return found;
    }
}
