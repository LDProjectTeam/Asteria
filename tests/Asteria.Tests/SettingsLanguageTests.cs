using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Asteria.Core.Helpers;
using Asteria.Core.Models;
using Asteria.Core.Services;
using Xunit;

namespace Asteria.Tests
{
    public class SettingsLanguageTests : IDisposable
    {
        private readonly string _settingsFilePath;
        private readonly string? _originalSettingsBackup;

        public SettingsLanguageTests()
        {
            _settingsFilePath = PathHelper.SettingsFile;
            if (File.Exists(_settingsFilePath))
            {
                _originalSettingsBackup = File.ReadAllText(_settingsFilePath);
            }
        }

        [Theory]
        [InlineData("https://github.com/LDProjectTeam/Vellum/releases/latest/download/launcher-manifest.json", AsteriaUpdateDefaults.ManifestUrl)]
        [InlineData("https://example.org/custom.json", "https://example.org/custom.json")]
        [InlineData("", "")]
        public void RebrandPreservesLibraryAndCustomFeed(string url, string expected)
        {
            PathHelper.EnsureDirectory(PathHelper.AppDataDir);
            var settings = new AppSettings { DefaultInstallPath = @"D:\Games\Vellum", LauncherUpdateManifestUrl = url };
            File.WriteAllText(_settingsFilePath, JsonSerializer.Serialize(settings));
            var service = new SettingsService(NullLogger<SettingsService>.Instance);
            service.Load();
            Assert.Equal(settings.DefaultInstallPath, service.Settings.DefaultInstallPath);
            Assert.Equal(expected, service.Settings.LauncherUpdateManifestUrl);
        }

        public void Dispose()
        {
            try
            {
                if (_originalSettingsBackup != null)
                {
                    File.WriteAllText(_settingsFilePath, _originalSettingsBackup);
                }
                else if (File.Exists(_settingsFilePath))
                {
                    File.Delete(_settingsFilePath);
                }
            }
            catch
            {
                // Best effort cleanup in test dispose
            }
        }

        [Theory]
        [InlineData("ru")]
        [InlineData("uk")]
        [InlineData("en")]
        public void Load_WhenLanguageSetInJsonWithoutManualFlag_SetsManualFlagToTrue(string langCode)
        {
            var json = $"{{\n  \"Language\": \"{langCode}\",\n  \"IsLanguageManuallySelected\": false\n}}";
            PathHelper.EnsureDirectory(PathHelper.AppDataDir);
            File.WriteAllText(_settingsFilePath, json);

            var service = new SettingsService(NullLogger<SettingsService>.Instance);
            service.Load();

            Assert.Equal(langCode, service.Settings.Language);
            Assert.True(service.Settings.IsLanguageManuallySelected);
        }

        [Theory]
        [InlineData("ru")]
        [InlineData("uk")]
        [InlineData("en")]
        public async Task LoadAsync_WhenLanguageSetInJsonWithoutManualFlag_SetsManualFlagToTrue(string langCode)
        {
            var json = $"{{\n  \"Language\": \"{langCode}\",\n  \"IsLanguageManuallySelected\": false\n}}";
            PathHelper.EnsureDirectory(PathHelper.AppDataDir);
            await File.WriteAllTextAsync(_settingsFilePath, json);

            var service = new SettingsService(NullLogger<SettingsService>.Instance);
            await service.LoadAsync();

            Assert.Equal(langCode, service.Settings.Language);
            Assert.True(service.Settings.IsLanguageManuallySelected);
        }

        [Fact]
        public void LegacyIconIsOptInAndPreservesTheModernColorAcrossRestarts()
        {
            PathHelper.EnsureDirectory(PathHelper.AppDataDir);
            File.WriteAllText(_settingsFilePath, "{\"TaskbarIconColor\":\"black\"}");
            var service = new SettingsService(NullLogger<SettingsService>.Instance);
            service.Load();
            Assert.False(service.Settings.UseLegacyIcon);
            Assert.Equal("auto", new AppSettings().TaskbarIconColor);

            foreach (var legacy in new[] { true, false })
            {
                service.Settings.UseLegacyIcon = legacy;
                service.Save();
                service = new SettingsService(NullLogger<SettingsService>.Instance);
                service.Load();
                Assert.Equal(legacy, service.Settings.UseLegacyIcon);
                Assert.Equal("black", service.Settings.TaskbarIconColor);
            }
        }

        [Fact]
        public void Save_ThenLoad_PreservesLanguageAndManualFlag()
        {
            var service = new SettingsService(NullLogger<SettingsService>.Instance);
            service.Settings.Language = "ru";
            service.Settings.IsLanguageManuallySelected = true;
            service.Save();

            var loadedService = new SettingsService(NullLogger<SettingsService>.Instance);
            loadedService.Load();

            Assert.Equal("ru", loadedService.Settings.Language);
            Assert.True(loadedService.Settings.IsLanguageManuallySelected);
        }
        [Fact]
        public async Task SaveAsync_WritesAtomically_LeavesNoTempFile_AndKeepsBackup()
        {
            var backupPath = _settingsFilePath + ".bak";
            if (File.Exists(backupPath))
                File.Delete(backupPath);

            var service = new SettingsService(NullLogger<SettingsService>.Instance);
            service.Settings.Language = "en";
            service.Settings.IsLanguageManuallySelected = true;
            await service.SaveAsync();

            Assert.True(File.Exists(_settingsFilePath));
            Assert.False(File.Exists(_settingsFilePath + ".tmp"));

            service.Settings.Language = "uk";
            await service.SaveAsync();

            Assert.True(File.Exists(backupPath), "The previous settings generation should be kept in .bak.");

            using var document = JsonDocument.Parse(await File.ReadAllTextAsync(_settingsFilePath));
            Assert.Equal("uk", document.RootElement.GetProperty("Language").GetString());
        }

        [Fact]
        public async Task SaveAsync_RaisesSettingsSavedEvent_WhenContentChanges()
        {
            var service = new SettingsService(NullLogger<SettingsService>.Instance);
            var savedCount = 0;
            service.SettingsSaved += (_, _) => savedCount++;

            service.Settings.Language = "en";
            await service.SaveAsync();
            Assert.Equal(1, savedCount);

            // Second identical save is skipped and does not spuriously re-fire.
            await service.SaveAsync();
            Assert.Equal(1, savedCount);

            service.Settings.MaxConcurrentDownloads = 3;
            await service.SaveAsync();
            Assert.Equal(2, savedCount);
        }
    }
}
