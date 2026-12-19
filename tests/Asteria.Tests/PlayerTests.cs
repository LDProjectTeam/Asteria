using Asteria.Core.Helpers;
using Asteria.Core.Models;
using Asteria.Core.Services;

namespace Asteria.Tests;

public class PlayerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("AsteriaPlayer-").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData("Half-Life 2: Episode 1", "Half-Life 2: Episode 2")]
    [InlineData("Dead Space", "Dead Space Remake")]
    [InlineData("The Last of Us Part 1", "The Last of Us Part 2")]
    [InlineData("Game", "Game Remastered")]
    [InlineData("Game", "Game Prologue")]
    public void DistinctTitles(string left, string right) =>
        Assert.NotEqual(GameTitleKey.Normalize(left), GameTitleKey.Normalize(right));

    [Fact]
    public void SameGame() => Assert.Equal(GameTitleKey.Normalize("Game: 2"), GameTitleKey.Normalize("Game 2 GOTY"));

    [Fact]
    public void StatsAccumulateOnlyCompletedTime()
    {
        var installation = new GameInstallation { TotalPlaySeconds = 35 };
        var start = DateTime.UtcNow;
        Assert.True(PlayHistory.Record(installation, start, null));
        Assert.Equal(start, installation.LastPlayedAt);
        Assert.Equal(35, installation.TotalPlaySeconds);
        Assert.False(PlayHistory.Record(installation, start, start.AddSeconds(-10)));
        Assert.True(PlayHistory.Record(installation, start, start.AddSeconds(70)));
        Assert.Equal(105, installation.TotalPlaySeconds);
    }

    [Fact]
    public void ProfileSurvivesRestart()
    {
        var path = Path.Combine(_folder, "player.json");
        var profile = PlayerLibrary.Load(path);
        profile.Games["game"] = new() { Wanted = true, Collections = ["RPG", "Co-op"] };
        profile.Save(path);
        profile.Games["game"].Favorite = true;
        profile.Save(path);
        var game = PlayerLibrary.Load(path).Games["game"];
        Assert.True(game.Favorite && game.Wanted);
        Assert.Equal(2, game.Collections.Count);
        Assert.False(PlayerLibrary.Load(path + ".bak").Games["game"].Favorite);
    }

    [Fact]
    public void LibraryIncludesLegacyListsButNotMetadataOnlyEntries()
    {
        Assert.True(new PlayerGame { Favorite = true }.IsVisibleInLibrary(false));
        Assert.True(new PlayerGame { Wanted = true }.IsVisibleInLibrary(false));
        Assert.True(new PlayerGame { Collections = ["RPG"] }.IsVisibleInLibrary(false));
        Assert.False(new PlayerGame { Year = 2024 }.IsVisibleInLibrary(false));
        Assert.True(new PlayerGame().IsVisibleInLibrary(true));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void ExplicitMembershipSurvivesRestart(bool listed, bool installed)
    {
        var path = Path.Combine(_folder, "player.json");
        var profile = new PlayerLibrary();
        profile.Games["game"] = new PlayerGame { Favorite = true, InLibrary = listed, SaveFolder = "saves" };
        profile.Save(path);
        var entry = PlayerLibrary.Load(path).Games["game"];
        Assert.Equal(listed, entry.IsVisibleInLibrary(installed));
        Assert.Equal("saves", entry.SaveFolder);
    }

    [Fact]
    public void IndependentSaveRestore()
    {
        var saves = Directory.CreateDirectory(Path.Combine(_folder, "game", "slot1"));
        var file = Path.Combine(saves.FullName, "data.bin");
        File.WriteAllText(file, "one");
        var zip = Path.Combine(_folder, "save.zip");
        SaveArchive.Create(saves.Parent!.FullName, zip);
        File.WriteAllText(file, "two");
        Assert.Throws<IOException>(() => SaveArchive.Create(saves.Parent.FullName, zip));
        Assert.Throws<InvalidDataException>(() => SaveArchive.Create(saves.FullName, Path.Combine(saves.FullName, "save.zip")));
        var copy = SaveArchive.Restore(zip, _folder);
        Assert.Equal("one", File.ReadAllText(Path.Combine(copy, "slot1", "data.bin")));
        Assert.Equal("two", File.ReadAllText(file));
    }

    [Fact]
    public void SkipExistingAndInstallers()
    {
        var a = Directory.CreateDirectory(Path.Combine(_folder, "one")).FullName;
        var b = Directory.CreateDirectory(Path.Combine(_folder, "two")).FullName;
        var c = Directory.CreateDirectory(Path.Combine(_folder, "three", "bin")).FullName;
        File.WriteAllText(Path.Combine(a, "main.exe"), "");
        File.WriteAllText(Path.Combine(b, "setup.exe"), "");
        var exe = Path.Combine(c, "play.exe");
        File.WriteAllText(exe, "");
        Assert.Equal(exe, Assert.Single(PlayerTools.FindGames(_folder, [a])));
    }

    [Fact]
    public void CombinedFilters()
    {
        var filter = new CatalogSelection("rpg", 2024, 80);
        Assert.True(filter.Matches(["Action RPG"], 2024, 80L << 30));
        Assert.False(filter.Matches(["Action RPG"], 2024, (80L << 30) + 1));
        Assert.False(filter.Matches(["Action RPG"], 2024, 0));
        Assert.False(filter.Matches(["Action RPG"], null, 100));
        Assert.False(filter.Matches(["Action"], 2024, 100));
    }

    [Theory]
    [InlineData("• Memory: 16 GB RAM\n• Storage: 52 GB available space", 16, 52)]
    [InlineData("• Оперативная память: 8 ГБ ОЗУ\n• Место на диске: 50 ГБ", 8, 50)]
    [InlineData("Оперативна пам’ять: 12 ГБ", 12, null)]
    [InlineData("Graphics: 8 GB VRAM", null, null)]
    public void Requirements(string text, int? ram, int? storage)
    {
        Assert.Equal(ram, PlayerTools.RequiredRam(text));
        Assert.Equal(storage, PlayerTools.RequiredStorage(text));
    }
}
