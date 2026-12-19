using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.ComponentModel;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Data;
using System.Windows.Threading;
using Microsoft.Win32;
using Asteria.Core.Helpers;
using Asteria.Core.Interfaces;
using Asteria.Core.Services;
using Asteria.App.Services;
using Asteria.Core.Models;

namespace Asteria.App.ViewModels
{
    public partial class MainViewModel
    {
        private void RefreshFeaturedGames()
        {
            var currentGameId = FeaturedGame?.Id;
            if (_steamFeaturedGames != null)
            {
                ApplyFeaturedGames(_steamFeaturedGames, currentGameId);
                return;
            }

            var today = DateTime.Today;
            var trendingGames = AllGameCards
                .Where(card => card.ReleaseCandidate != null && card.TitleKey.Length > 0)
                .GroupBy(card => card.TitleKey, StringComparer.Ordinal)
                .Select(group => group.Aggregate((best, candidate) =>
                    IsPreferredTrendingRelease(candidate, best) ? candidate : best))
                .Where(card => card.ReleaseCandidate is GameReleaseCandidate release
                    && string.Equals(release.SourceId, "rutor", StringComparison.OrdinalIgnoreCase)
                    && release.PublishDate is DateTime published
                    && published.Date >= today.AddDays(-6)
                    && published.Date <= today)
                .OrderByDescending(card => card.ActiveDownloadsScore)
                .ThenByDescending(card => card.PopularityScore)
                .ThenByDescending(card => card.ReleaseDateSortKey)
                .Take(10)
                .ToList();

            if (trendingGames.Count == 0)
            {
                trendingGames = CatalogGames.Cast<GameCardViewModel>().Take(10).ToList();
                if (trendingGames.Count == 0)
                    trendingGames = AllGameCards.Take(10).ToList();
            }

            ApplyFeaturedGames(trendingGames, currentGameId);
        }

        private void ApplyFeaturedGames(IReadOnlyList<GameCardViewModel> games, string? currentGameId)
        {
            var targetIndex = currentGameId == null ? 0 : FindFeaturedGameIndex(games, currentGameId);
            if (targetIndex < 0)
                targetIndex = 0;
            var targetGame = games.Count > 0 ? games[targetIndex] : null;

            var isSameList = _featuredGames.Count == games.Count;
            if (isSameList)
            {
                for (var index = 0; index < games.Count; index++)
                {
                    if (!ReferenceEquals(_featuredGames[index], games[index]))
                    {
                        isSameList = false;
                        break;
                    }
                }
            }

            // Tab switches refresh the featured section even when the carousel did not
            // change. Rebuilding the indicators restarts their state and makes the hero
            // re-check its artwork for nothing, so leave everything untouched.
            if (isSameList && ReferenceEquals(FeaturedGame, targetGame))
            {
                _featuredGameIndex = targetIndex;
                return;
            }

            _featuredGames.Clear();
            _featuredGames.AddRange(games);
            FeaturedSlideIndicators.Clear();
            for (var index = 0; index < _featuredGames.Count; index++)
                FeaturedSlideIndicators.Add(new FeaturedSlideIndicatorViewModel(index, index == 0));

            _featuredGameIndex = targetIndex;
            UpdateFeaturedIndicatorState();
            FeaturedGame = targetGame;
            if (FeaturedGame != null)
                _ = FeaturedGame.EnsureArtworkLoadedAsync(requireBanner: true, priority: ArtworkPriority.Visible);
            OnPropertyChanged(nameof(HasFeaturedCarousel));
            PreviousFeaturedGameCommand.RaiseCanExecuteChanged();
            NextFeaturedGameCommand.RaiseCanExecuteChanged();
            SelectFeaturedGameCommand.RaiseCanExecuteChanged();
            UpdateFeaturedTimerState();
        }

        private static int FindFeaturedGameIndex(IReadOnlyList<GameCardViewModel> games, string currentGameId)
        {
            for (var index = 0; index < games.Count; index++)
            {
                if (string.Equals(games[index].Id, currentGameId, StringComparison.Ordinal))
                    return index;
            }
            return -1;
        }

        private async Task LoadSteamFeaturedGamesAsync()
        {
            _featuredGamesLoadCts?.Cancel();
            _featuredGamesLoadCts?.Dispose();
            _featuredGamesLoadCts = new CancellationTokenSource();
            var cancellationToken = _featuredGamesLoadCts.Token;

            try
            {
                var progress = new Progress<IReadOnlyList<SteamFeaturedGame>>(matches =>
                {
                    if (!cancellationToken.IsCancellationRequested)
                        ApplySteamFeaturedGames(matches);
                });
                var matches = await _steamFeaturedGamesService.GetFeaturedGamesAsync(
                    10, cancellationToken, progress).ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested)
                    return;

                await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                    ApplySteamFeaturedGames(matches));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                    ApplySteamFeaturedGames(Array.Empty<SteamFeaturedGame>()));
            }
        }

        private void ApplySteamFeaturedGames(IReadOnlyList<SteamFeaturedGame> matches)
        {
            var featuredCards = new List<GameCardViewModel>();
            foreach (var match in matches)
            {
                var candidate = match.Release;
                var titleKey = GetTitleKey(!string.IsNullOrWhiteSpace(candidate.CleanTitle)
                    ? candidate.CleanTitle
                    : candidate.RawTitle);
                var card = AllGameCards.FirstOrDefault(existing =>
                    string.Equals(existing.ReleaseCandidate?.SourceId, "rutor", StringComparison.OrdinalIgnoreCase)
                    && (string.Equals(existing.ReleaseCandidate?.Id, candidate.Id, StringComparison.Ordinal)
                        || (titleKey.Length > 0 && existing.TitleKey == titleKey)))
                    ?? _steamFeaturedGames?.FirstOrDefault(existing =>
                        string.Equals(existing.ReleaseCandidate?.Id, candidate.Id, StringComparison.Ordinal));

                if (card == null)
                {
                    card = new GameCardViewModel(candidate, _gameManager.GetInstallation(candidate.Id),
                        _gameManager, _gameLauncher, _settingsService, _searchAggregator, _artworkService, _notifications);
                }

                if (match.Release.VersionType == GameVersionType.Portable
                    && card.ReleaseCandidate?.VersionType != GameVersionType.Portable)
                {
                    card.ApplyPreferredRelease(match.Release);
                }

                card.Player = this;
                card.ApplySteamArtwork(match.SteamGame.CoverUrl, match.SteamGame.BannerUrl);
                if (!featuredCards.Contains(card))
                    featuredCards.Add(card);
            }

            if (featuredCards.Count == 0)
            {
                // Steam featured is unavailable (offline or no matches): keep the
                // current carousel instead of replacing it with the fallback slide.
                if (_steamFeaturedGames is { Count: > 0 })
                    return;

                _steamFeaturedGames = null;
                RefreshFeaturedGames();
                return;
            }

            _steamFeaturedGames = featuredCards;
            RefreshPlayerViews();
            ApplyFeaturedGames(_steamFeaturedGames, FeaturedGame?.Id);
        }

        private void SchedulePortableVersionLookups(IEnumerable<GameCardViewModel> cards)
        {
            foreach (var card in cards)
            {
                if (card.ReleaseCandidate is not GameReleaseCandidate release
                    || !string.Equals(release.SourceId, "rutor", StringComparison.OrdinalIgnoreCase)
                    || release.VersionType == GameVersionType.Portable)
                    continue;

                var titleKey = card.TitleKey;
                if (titleKey.Length == 0 || !_portableVersionLookups.Add(titleKey))
                    continue;

                _ = ResolvePortableVersionAsync(card);
            }
        }

        private async Task ResolvePortableVersionAsync(GameCardViewModel card)
        {
            await _portableVersionLookupGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var installPath = string.IsNullOrWhiteSpace(_settingsService.Settings.DefaultInstallPath)
                    ? PathHelper.DefaultLibraryPath
                    : _settingsService.Settings.DefaultInstallPath;
                var result = await _searchAggregator.FindAndSelectBestVersionAsync(card.Name, installPath)
                    .ConfigureAwait(false);
                var preferredRelease = result.SelectedCandidate;
                if (preferredRelease?.VersionType != GameVersionType.Portable
                    || !string.Equals(preferredRelease.SourceId, "rutor", StringComparison.OrdinalIgnoreCase))
                    return;

                System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
                {
                    if (!AllGameCards.Contains(card) || card.IsInstalled || card.IsDownloading || card.IsPaused
                        || card.ReleaseCandidate?.VersionType == GameVersionType.Portable)
                        return;

                    card.ApplyPreferredRelease(preferredRelease);
                    RefreshCatalogIndexes();
                    RefreshCatalogView(resetDisplayed: false);
                });
            }
            catch (Exception ex)
            {
                AppLog.Debug("MainViewModel.PortableLookup", $"Could not resolve a portable version: {ex.Message}");
            }
            finally
            {
                _portableVersionLookupGate.Release();
            }
        }

        private static bool IsPreferredTrendingRelease(GameCardViewModel candidate, GameCardViewModel current)
        {
            var candidateRelease = candidate.ReleaseCandidate!;
            var currentRelease = current.ReleaseCandidate!;
            var candidatePortable = candidateRelease.VersionType == GameVersionType.Portable;
            var currentPortable = currentRelease.VersionType == GameVersionType.Portable;
            if (candidatePortable != currentPortable)
                return candidatePortable;
            if (candidateRelease.SourcePriority != currentRelease.SourcePriority)
                return candidateRelease.SourcePriority < currentRelease.SourcePriority;
            if (candidateRelease.Seeders != currentRelease.Seeders)
                return candidateRelease.Seeders > currentRelease.Seeders;

            return candidateRelease.PublishDate.GetValueOrDefault(DateTime.MinValue)
                > currentRelease.PublishDate.GetValueOrDefault(DateTime.MinValue);
        }

        private void ChangeFeaturedGame(int offset, bool resetAutoTimer)
        {
            if (_featuredGames.Count < 2)
                return;

            _featuredGameIndex = (_featuredGameIndex + offset + _featuredGames.Count) % _featuredGames.Count;
            UpdateFeaturedIndicatorState();
            FeaturedGame = _featuredGames[_featuredGameIndex];
            if (FeaturedGame != null)
                _ = FeaturedGame.EnsureArtworkLoadedAsync(requireBanner: true, priority: ArtworkPriority.Visible);

            if (resetAutoTimer)
                RestartFeaturedTimer();
        }

        private void SelectFeaturedGame(object? parameter)
        {
            if (parameter is not int index || index < 0 || index >= _featuredGames.Count
                || index == _featuredGameIndex)
                return;

            _featuredGameIndex = index;
            UpdateFeaturedIndicatorState();
            FeaturedGame = _featuredGames[_featuredGameIndex];
            if (FeaturedGame != null)
                _ = FeaturedGame.EnsureArtworkLoadedAsync(requireBanner: true, priority: ArtworkPriority.Visible);
            RestartFeaturedTimer();
        }

        private void UpdateFeaturedIndicatorState()
        {
            foreach (var indicator in FeaturedSlideIndicators)
                indicator.IsActive = indicator.Index == _featuredGameIndex;
        }

        private void RestartFeaturedTimer()
        {
            _featuredTimer.Stop();
            UpdateFeaturedTimerState();
        }

        private void UpdateFeaturedTimerState()
        {
            if (CurrentView == "Home" && _featuredGames.Count > 1)
                _featuredTimer.Start();
            else
                _featuredTimer.Stop();
        }
    }
}
