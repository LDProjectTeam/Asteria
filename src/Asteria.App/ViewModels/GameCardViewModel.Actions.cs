using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Asteria.App.Views;
using Asteria.App.Services;
using Asteria.Core.Helpers;
using Asteria.Core.Interfaces;
using Asteria.Core.Models;
using Microsoft.Win32;

namespace Asteria.App.ViewModels
{
    public partial class GameCardViewModel
    {
        private void OpenDetails() => OpenDetails(false);

        private void OpenDetails(bool showRemoval)
        {
            // Opening details explicitly retries a missing cover or banner with top priority.
            _ = EnsureArtworkLoadedAsync(forceRefresh: true, requireBanner: true, priority: ArtworkPriority.ModalDetails);
            var steamMetadata = global::Asteria.App.App.Services?.GetService(typeof(ISteamMetadataService))
                as ISteamMetadataService;
            var window = new GameDetailsWindow(this, _searchAggregator, _settingsService.Settings.DefaultInstallPath, steamMetadata)
            {
                Owner = Application.Current?.MainWindow
            };
            if (showRemoval) window.Loaded += (_, _) => window.ShowRemoval();
            window.ShowDialog();
        }

        private async Task InstallAsync()
        {
            var defaultBase = _settingsService.Settings.DefaultInstallPath;
            if (string.IsNullOrWhiteSpace(defaultBase))
                defaultBase = PathHelper.DefaultLibraryPath;

            string chosenBase;

            if (_settingsService.Settings.AskInstallFolderOnEachInstall)
            {
                // РџРѕР»СЊР·РѕРІР°С‚РµР»СЊ РІРєР»СЋС‡РёР» В«СЃРїСЂР°С€РёРІР°С‚СЊ РїР°РїРєСѓВ» вЂ” РїРѕРєР°Р·С‹РІР°РµРј РґРёР°Р»РѕРі
                var folderDialog = new OpenFolderDialog
                {
                    Title = LocalizationManager.GetString("BrowseGameInstallFolderFormat", Name),
                    InitialDirectory = Directory.Exists(defaultBase) ? defaultBase : @"C:\"
                };

                if (folderDialog.ShowDialog() != true) return;

                chosenBase = PathHelper.GetLibraryRoot(folderDialog.FolderName);

                // Р—Р°РїРѕРјРёРЅР°РµРј РІС‹Р±РѕСЂ РєР°Рє РЅРѕРІС‹Р№ РїСѓС‚СЊ РїРѕ СѓРјРѕР»С‡Р°РЅРёСЋ
                _settingsService.Settings.DefaultInstallPath = chosenBase;
                await _settingsService.SaveAsync();
            }
            else
            {
                // РўРёС…Р°СЏ СѓСЃС‚Р°РЅРѕРІРєР° вЂ” СЃСЂР°Р·Сѓ РІ Р±РёР±Р»РёРѕС‚РµРєСѓ РёР· РЅР°СЃС‚СЂРѕРµРє
                chosenBase = defaultBase;
                PathHelper.EnsureDirectory(chosenBase);
            }

            // If the install was started from the "РРЅС„РѕСЂРјР°С†РёСЏ РѕР± РёРіСЂРµ" window, keep it as the owner
            // (so the dialog is not hidden behind it) and close it once the download is confirmed.
            var detailsWindow = Application.Current.Windows
                .OfType<GameDetailsWindow>()
                .FirstOrDefault(w => w.IsVisible);

            // Show the search + disk-space dialog
            var dialog = new InstallDialogWindow(_searchAggregator, Name, chosenBase, ReleaseCandidate)
            {
                Owner = (Window?)detailsWindow ?? Application.Current.MainWindow
            };

            if (dialog.ShowDialog() != true || !dialog.DownloadConfirmed) return;

            detailsWindow?.Close();

            var release = dialog.SelectedRelease;
            if (release != null)
            {
                if (string.IsNullOrWhiteSpace(release.MagnetLink)
                    && string.IsNullOrWhiteSpace(release.TorrentFileUrl)
                    && string.IsNullOrWhiteSpace(release.DirectUrl))
                {
                    MessageBox.Show(LocalizationManager.GetString("InstallMissingDownloadSource"),
                        LocalizationManager.GetString("InstallMissingDownloadSourceTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // The dialog usually returns a DIFFERENT candidate object than this card holds
                // (every parse creates a new Guid). GameManager tracks the installation by release.Id,
                // so without this line the state, progress and the Downloads tab never reach this card.
                release.Id = Id;
                ReleaseCandidate = release;
                OnPropertyChanged(nameof(ReleaseCandidate));
                OnPropertyChanged(nameof(VersionTypeDisplay));
                OnPropertyChanged(nameof(DownloadPathDisplay));
                OnPropertyChanged(nameof(DetailsText));
            }

            Player?.TrackDownloadCard(this);
            if (Player?.Info(this)?.InLibrary == false) SetLibraryMembership(true);
            IsBusy = true;
            _wasActiveThisSession = true;
            _cts = new CancellationTokenSource();

            var progressReporter = new Progress<DownloadProgress>(p =>
            {
                Application.Current?.Dispatcher?.Invoke(() => Progress = p);
            });

            var offerToPlay = false;
            try
            {
                OperationResult result;

                if (release != null)
                {
                    // Use release candidate from aggregator (external source): magnet -> torrent download
                    result = await _gameManager.InstallReleaseAsync(
                        release, chosenBase, progressReporter, _cts.Token);
                }
                else
                {
                    // Fallback: install from built-in catalog definition
                    result = await _gameManager.InstallAsync(Id, chosenBase, progressReporter, _cts.Token);
                }

                UpdateInstallation(_gameManager.GetInstallation(Id));

                if (_isRemovingDownload || State == InstallState.NotInstalled)
                {
                    Progress = null;
                    return;
                }

                // A pause (user-initiated, or on shutdown) is not an install failure:
                // the GameManager leaves the state Paused so the Continue button stays
                // usable. Restore a frozen snapshot instead of clearing the progress.
                var isPaused = State == InstallState.Paused;
                Progress = (isPaused || State == InstallState.Error) ? BuildPersistedProgress() ?? Progress : null;
                offerToPlay = result.Success && release?.VersionType == GameVersionType.Portable;

                if (result.Success)
                {
                    _notifications.Show(
                        LocalizationManager.GetString("InstallCompleteTitle"),
                        LocalizationManager.GetString("ToastInstallDoneFormat", Name));
                }
                else if (isPaused || result.CancelledByUser || (_cts?.IsCancellationRequested ?? false))
                {
                    // Deliberate pause or a declined installer: the card already shows
                    // "Paused" with Continue, so no error dialog is needed.
                }
                else
                {
                    MessageBox.Show(LocalizationManager.GetString("InstallFailedFormat",
                            result.ErrorMessage ?? LocalizationManager.GetString("InstallUnknown")),
                        LocalizationManager.GetString("InstallErrorTitle"),
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            finally
            {
                IsBusy = false;
            }

            if (offerToPlay && MessageBox.Show(
                    LocalizationManager.GetString("InstallFinishedQuestionFormat", Name),
                    LocalizationManager.GetString("InstallCompleteTitle"),
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question) == MessageBoxResult.Yes)
                await PlayAsync();
        }

        private static string LocalizeLaunchError(string? error)
        {
            if (string.IsNullOrWhiteSpace(error))
                return LocalizationManager.GetString("LaunchErrorTitle");
            if (error == "Р­С‚Р° РёРіСЂР° СѓР¶Рµ Р·Р°РїСѓС‰РµРЅР°.")
                return LocalizationManager.GetString("LaunchAlreadyRunning");
            if (error.StartsWith("РќРµР»СЊР·СЏ Р·Р°РїСѓСЃС‚РёС‚СЊ РёРіСЂСѓ, РїРѕРєР° СЂР°Р±РѕС‚Р°РµС‚ РґСЂСѓРіР°СЏ.", StringComparison.Ordinal))
                return LocalizationManager.GetString("LaunchBlockedByRunningGame");
            if (error.StartsWith("РќРµ СѓРґР°Р»РѕСЃСЊ РѕРїСЂРµРґРµР»РёС‚СЊ exe-С„Р°Р№Р» РёРіСЂС‹.", StringComparison.Ordinal))
                return LocalizationManager.GetString("LaunchExecutableNotFound");
            if (error.StartsWith("РќРµ СѓРґР°Р»РѕСЃСЊ Р·Р°РїСѓСЃС‚РёС‚СЊ РёРіСЂСѓ: ", StringComparison.Ordinal))
                return LocalizationManager.GetString("LaunchFailedFormat", error["РќРµ СѓРґР°Р»РѕСЃСЊ Р·Р°РїСѓСЃС‚РёС‚СЊ РёРіСЂСѓ: ".Length..]);
            return error;
        }

        private async Task PlayAsync()
        {
            if (State == InstallState.UpdateAvailable && UpdateInfoAvailable)
            {
                var behavior = _settingsService.Settings.UpdateLaunchBehavior;
                if (string.Equals(behavior, "block", StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(
                        LocalizationManager.GetStringOrFallback(
                            "UpdateLaunchBlockedMessage",
                            "An update must be installed before this game can be launched."),
                        LocalizationManager.GetStringOrFallback("StatusUpdateAvailable", "Update available"),
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                if (string.Equals(behavior, "ask", StringComparison.OrdinalIgnoreCase))
                {
                    var installNow = MessageBox.Show(
                        LocalizationManager.GetStringOrFallback(
                            "UpdateLaunchAskMessage",
                            "An update is available. Install it now? Choose No to launch the current version."),
                        LocalizationManager.GetStringOrFallback("StatusUpdateAvailable", "Update available"),
                        MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (installNow == MessageBoxResult.Yes)
                    {
                        if (UpdateCommand.CanExecute(null))
                            await UpdateCommand.ExecuteAsync();
                        return;
                    }
                }
            }

            IsBusy = true;
            try
            {
                var result = await _gameLauncher.LaunchAsync(_definition, _installation);
                if (!result.Success)
                {
                    MessageBox.Show(LocalizeLaunchError(result.ErrorMessage),
                        LocalizationManager.GetString("LaunchErrorTitle"),
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
                NotifyRunningChanged();
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task PauseAsync()
        {
            // Let GameManager mark the state as paused before the engine unwinds.
            // Cancelling from the UI first used to make the downloader treat the
            // operation as a hard cancel and drop its resume data.
            IsBusy = true;
            try
            {
                await _gameManager.PauseAsync(Id);
                UpdateInstallation(_gameManager.GetInstallation(Id));

                // Show a frozen snapshot (no live speed) while the download is paused.
                Progress = BuildPersistedProgress() ?? Progress;

                // Mark this operation as user-cancelled so the pending Install/Resume
                // continuation treats it as a deliberate pause and does not show an error.
                _cts?.Cancel();
            }
            catch { /* keep the card usable */ }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task ResumeAsync()
        {
            IsBusy = true;
            _wasActiveThisSession = true;
            _cts = new CancellationTokenSource();
            var progressReporter = new Progress<DownloadProgress>(p =>
            {
                if (_isRemovingDownload) return;
                if (Application.Current?.Dispatcher is { } d && !d.CheckAccess())
                    d.BeginInvoke(() => Progress = p);
                else
                    Progress = p;
            });

            try
            {
                var result = await _gameManager.ResumeAsync(Id, progressReporter, _cts.Token);
                UpdateInstallation(_gameManager.GetInstallation(Id));

                if (_isRemovingDownload || State == InstallState.NotInstalled)
                {
                    Progress = null;
                    return;
                }

                if (result.Success)
                {
                    Progress = null;
                    _notifications.Show(
                        LocalizationManager.GetString("InstallCompleteTitle"),
                        LocalizationManager.GetString("ToastInstallDoneFormat", Name));
                }
                else
                {
                    // Show whatever is already on disk instead of an empty card, and keep
                    // the Continue button usable (GameManager leaves the state Paused).
                    Progress = BuildPersistedProgress() ?? Progress;

                    // A user pause cancels _cts (see PauseAsync), so this only fires for
                    // a genuine resume failure вЂ” surface the reason instead of failing
                    // silently and leaving the card stuck on "Continue". Declining the
                    // installer is a deliberate cancellation, not a failure.
                    if (!_cts.IsCancellationRequested && !result.CancelledByUser)
                    {
                        MessageBox.Show(LocalizationManager.GetString("InstallFailedFormat",
                                result.ErrorMessage ?? LocalizationManager.GetString("InstallUnknown")),
                            LocalizationManager.GetString("InstallErrorTitle"),
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task RetryDownloadAsync()
        {
            if (HasResumableSource)
            {
                await ResumeAsync();
                return;
            }

            await InstallAsync();
        }

        private void DismissCompletedDownload()
        {
            _gameManager.DismissCompletedDownload(Id);
            UpdateInstallation(_gameManager.GetInstallation(Id));
        }

        private void OpenDownloadFolder()
        {
            try
            {
                var candidatePaths = new[]
                {
                    IsInstalled ? InstallPath : null,
                    DownloadPathDisplay,
                    InstallPath,
                    !string.IsNullOrWhiteSpace(DownloadPathDisplay) ? Path.GetDirectoryName(DownloadPathDisplay) : null,
                    !string.IsNullOrWhiteSpace(InstallPath) ? Path.GetDirectoryName(InstallPath) : null,
                    _settingsService.Settings.DefaultInstallPath,
                    PathHelper.DefaultLibraryPath
                };

                var existingFolder = candidatePaths
                    .FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && Directory.Exists(p));

                if (!string.IsNullOrWhiteSpace(existingFolder))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = existingFolder,
                        UseShellExecute = true
                    });
                }
            }
            catch
            {
                // Ignore shell errors if Explorer fails to open.
            }
        }

        private async Task RemoveDownloadAsync()
        {
            var answer = MessageBox.Show(
                LocalizationManager.GetString("RemoveDownloadQuestionFormat", Name),
                LocalizationManager.GetString("RemoveDownloadTitle"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes)
                return;

            SetRemovingDownload(true);
            try
            {
                _cts?.Cancel();
                await _gameManager.RemoveDownloadAsync(Id);
                Progress = null;
                UpdateInstallation(_gameManager.GetInstallation(Id));
            }
            catch
            {
                UpdateInstallation(_gameManager.GetInstallation(Id));
            }
            finally
            {
                SetRemovingDownload(false);
            }
        }

        private async Task VerifyAsync()
        {
            IsBusy = true;
            _wasActiveThisSession = true;
            // Verification of an already installed game does not change InstallState,
            // so publish a real phase snapshot for the taskbar. The first report is
            // indeterminate, then FileVerifier sends one update per checked file.
            Progress = new DownloadProgress
            {
                GameId = Id,
                Phase = "Verifying",
                PhaseKey = DownloadPhases.Verifying,
                Fraction = 0
            };

            try
            {
                var progressReporter = new Progress<DownloadProgress>(p =>
                {
                    Application.Current?.Dispatcher?.Invoke(() => Progress = p);
                });

                var result = await _gameManager.VerifyAsync(Id, progressReporter);
                Progress = null;

                MessageBox.Show(result.Summary,
                    LocalizationManager.GetString(result.Passed ? "VerifyPassedTitle" : "VerifyFailedTitle"),
                    MessageBoxButton.OK,
                    result.Passed ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
            finally
            {
                Progress = null;
                IsBusy = false;
            }
        }

        private async Task UpdateAsync()
        {
            IsBusy = true;
            _wasActiveThisSession = true;
            _cts = new CancellationTokenSource();
            var progressReporter = new Progress<DownloadProgress>(p =>
            {
                Application.Current?.Dispatcher?.Invoke(() => Progress = p);
            });

            try
            {
                var result = await _gameManager.UpdateAsync(Id, progressReporter, _cts.Token);
                UpdateInstallation(_gameManager.GetInstallation(Id));
                Progress = null;

                if (!result.Success)
                {
                    MessageBox.Show(LocalizationManager.GetString("UpdateFailedFormat",
                            result.ErrorMessage ?? LocalizationManager.GetString("InstallUnknown")),
                        LocalizationManager.GetString("UpdateErrorTitle"),
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            finally
            {
                IsBusy = false;
            }
        }

        internal async Task<bool> RemoveAsync(bool fromLibrary, bool fromDevice)
        {
            if (!CanManageLibrary || (!fromLibrary && !fromDevice)) return false;
            if (fromDevice && !CanRemoveFiles) return false;
            var shortcut = Installation.IsExternalShortcut;
            if (!fromDevice && !shortcut)
                return SetLibraryMembership(false);

            // Persist the entry first so uninstalling only the files leaves a download button.
            if (!fromLibrary && !SetLibraryMembership(true)) return false;
            IsBusy = true;
            try
            {
                var result = await _gameManager.UninstallAsync(Id);
                if (!result.Success)
                {
                    MessageBox.Show(LocalizationManager.GetString("UninstallFailedFormat",
                            result.ErrorMessage ?? LocalizationManager.GetString("InstallUnknown")),
                        LocalizationManager.GetString("UninstallErrorTitle"),
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return false;
                }
                UpdateInstallation(new GameInstallation { GameId = Id, State = InstallState.NotInstalled });
                Progress = null;
                if (shortcut)
                {
                    Player?.AllGameCards.Remove(this);
                    return true;
                }
                return !fromLibrary || SetLibraryMembership(false);
            }
            finally
            {
                IsBusy = false;
            }
        }
    }
}
