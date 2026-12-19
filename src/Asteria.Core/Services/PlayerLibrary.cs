using System.Text.Json;
using Asteria.Core.Models;

namespace Asteria.Core.Services;

// Separate from the download manager's library so uninstalls don't discard lists.
public sealed class PlayerLibrary
{
    public string DisplayName { get; set; } = "";
    public string Avatar { get; set; } = "";
    public string Background { get; set; } = "";
    public bool ListLayout { get; set; }
    public bool HideSidebar { get; set; }
    public Dictionary<string, PlayerGame> Games { get; set; } = new();

    public static PlayerLibrary Load(string file)
    {
        if (!File.Exists(file)) return new();
        var result = JsonSerializer.Deserialize<PlayerLibrary>(File.ReadAllText(file));
        if (result?.Games == null || result.Games.Values.Any(g => g?.Collections == null || g.Genres == null))
            throw new InvalidDataException(file);
        return result;
    }

    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        var tmp = file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this));
        if (File.Exists(file)) File.Replace(tmp, file, file + ".bak");
        else File.Move(tmp, file);
    }
}

public sealed class PlayerGame
{
    public bool Favorite { get; set; }
    public bool Wanted { get; set; }
    public List<string> Collections { get; set; } = new();
    public List<string> Genres { get; set; } = new();
    public int? Year { get; set; }
    public string SaveFolder { get; set; } = "";
    public string Name { get; set; } = "";
    public string Cover { get; set; } = "";
    // Null preserves the legacy lists and automatic membership of installations.
    public bool? InLibrary { get; set; }
    public bool Listed => InLibrary ?? (Favorite || Wanted || Collections.Count > 0);
    public bool IsVisibleInLibrary(bool onDevice) => InLibrary ?? (Listed || onDevice);
}

public static class PlayHistory
{
    public static bool Record(GameInstallation game, DateTime start, DateTime? end)
    {
        if (start == default || end < start || start < game.LastPlayedAt) return false;
        game.LastPlayedAt = start;
        if (end.HasValue)
            game.TotalPlaySeconds += (long)(end.Value - start).TotalSeconds;
        return true;
    }
}
