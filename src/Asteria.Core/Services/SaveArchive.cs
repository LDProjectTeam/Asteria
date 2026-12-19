using System.IO.Compression;

namespace Asteria.Core.Services;

public static class SaveArchive
{
    // Write beside the destination, publish only on success. Never follow directory links.
    public static void Create(string folder, string archive)
    {
        folder = Path.GetFullPath(folder);
        archive = Path.GetFullPath(archive);
        if (!Directory.Exists(folder) || Path.GetPathRoot(folder) == folder ||
            (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0 ||
            archive.StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(folder);

        var temporary = archive + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                var options = new EnumerationOptions
                {
                    RecurseSubdirectories = true, IgnoreInaccessible = false,
                    AttributesToSkip = FileAttributes.ReparsePoint
                };
                var count = 0;
                foreach (var file in Directory.EnumerateFiles(folder, "*", options))
                {
                    zip.CreateEntryFromFile(file, Path.GetRelativePath(folder, file).Replace('\\', '/'));
                    count++;
                }
                if (count == 0) throw new InvalidDataException(folder);
            }
            File.Move(temporary, archive);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public static string Restore(string archive, string parent)
    {
        var destination = Path.Combine(parent, $"Asteria-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        // A failed extraction retains only a separate, explicitly unfinished directory.
        var staging = destination + ".partial";
        ZipFile.ExtractToDirectory(archive, staging, overwriteFiles: false);
        Directory.Move(staging, destination);
        return destination;
    }
}
