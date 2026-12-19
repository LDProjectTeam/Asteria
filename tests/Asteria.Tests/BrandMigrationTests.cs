using Asteria.Core.Helpers;

namespace Asteria.Tests;

public sealed class BrandMigrationTests
{
    [Theory]
    [InlineData("Bootstrapper")]
    [InlineData("")]
    public void UpdatedVellumBootstrapperIsUsableUntilAsteriaIsInstalled(string folder)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var dir = Directory.CreateDirectory(Path.Combine(root.FullName, folder));
            var legacy = Path.Combine(dir.FullName, "Vellum.Bootstrapper.exe");
            File.WriteAllText(legacy, "updated in place");
            Assert.Equal(legacy, BootstrapperPaths.Resolve(root.FullName));
            var current = Path.Combine(dir.FullName, "Asteria.Bootstrapper.exe");
            File.WriteAllText(current, "new installation");
            Assert.Equal(current, BootstrapperPaths.Resolve(root.FullName));
            Assert.True(BootstrapperPaths.IsReserved("Vellum.Bootstrapper.exe"));
            Assert.True(BootstrapperPaths.IsReserved("Bootstrapper/Vellum.Bootstrapper.exe"));
        }
        finally { root.Delete(true); }
    }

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
