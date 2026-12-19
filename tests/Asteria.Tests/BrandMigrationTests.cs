using Asteria.Core.Helpers;

namespace Asteria.Tests;

public sealed class BrandMigrationTests
{
    [Theory]
    [InlineData("Vellum")]
    [InlineData("Nexora")]
    [InlineData("GameVault")]
    public void ProfileMovePreservesUserDataAndSeparatesOldUpdates(string name)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var old = root.CreateSubdirectory(name);
            File.WriteAllText(Path.Combine(old.FullName, "library.json"), "games");
            File.WriteAllText(Path.Combine(old.FullName, "player.json"), "favorites");
            var pending = old.CreateSubdirectory("updates/launcher");
            File.WriteAllText(Path.Combine(pending.FullName, "installed.json"), "old hashes");

            var profile = PathHelper.ResolveProfile(root.FullName);
            Assert.Equal(Path.Combine(root.FullName, "Asteria"), profile);
            Assert.Equal("games", File.ReadAllText(Path.Combine(profile, "library.json")));
            Assert.Equal("favorites", File.ReadAllText(Path.Combine(profile, "player.json")));
            Assert.False(Directory.Exists(Path.Combine(profile, "updates", "launcher")));
            Assert.Equal(profile, PathHelper.ResolveProfile(root.FullName));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void ProfileMergeKeepsExistingLibraryAndBacksUpConflict()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var old = root.CreateSubdirectory("Vellum");
            var current = root.CreateSubdirectory("Asteria");
            File.WriteAllText(Path.Combine(old.FullName, "library.json"), "old");
            File.WriteAllText(Path.Combine(current.FullName, "library.json"), "current");
            var profile = PathHelper.ResolveProfile(root.FullName);
            Assert.Equal("current", File.ReadAllText(Path.Combine(profile, "library.json")));
            Assert.Equal("old", File.ReadAllText(Path.Combine(profile, "library.json.previous1")));
        }
        finally { root.Delete(true); }
    }
}
