using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Asteria.Core.Helpers;
using Asteria.Core.Interfaces;
using Asteria.Core.Models;
using Microsoft.Extensions.Logging;

namespace Asteria.Core.Services
{
    /// <summary>
    /// Central game management service. Coordinates the full install/update/uninstall
    /// pipeline and maintains the library state (persisted to library.json).
    /// </summary>
    public partial class GameManager
    {
        private void EnsureQueueOrder(GameInstallation installation)
        {
            if (installation.QueueOrder <= 0)
                installation.QueueOrder = Interlocked.Increment(ref _nextQueueOrder);
        }

        private async Task AcquireDownloadSlotAsync(
            GameInstallation installation,
            IProgress<DownloadProgress>? progress,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            QueuedDownloadWaiter? waiter = null;
            lock (_queueLock)
            {
                var maxConcurrent = Math.Max(1, _settings.Settings.MaxConcurrentDownloads);
                if (_activeDownloadSlotIds.Contains(installation.GameId)
                    || _activeDownloadSlotIds.Count < maxConcurrent)
                {
                    _activeDownloadSlotIds.Add(installation.GameId);
                    installation.IsQueued = false;
                    return;
                }

                installation.IsQueued = true;
                waiter = new QueuedDownloadWaiter
                {
                    GameId = installation.GameId,
                    Installation = installation
                };
                _waitingQueue.Add(waiter);
            }

            SetState(installation, InstallState.Downloading);
            await SaveLibraryAsync().ConfigureAwait(false);
            progress?.Report(new DownloadProgress
            {
                GameId = installation.GameId,
                Phase = Localizer.T("StatusQueued", "В очереди"),
                PhaseKey = DownloadPhases.Queued
            });

            using var reg = ct.Register(() =>
            {
                lock (_queueLock)
                {
                    _waitingQueue.Remove(waiter);
                }
                waiter.SlotGranted.TrySetCanceled(ct);
            });

            await waiter.SlotGranted.Task.ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
        }

        private void ReleaseDownloadSlot(string gameId)
        {
            List<QueuedDownloadWaiter>? toWake = null;
            lock (_queueLock)
            {
                _activeDownloadSlotIds.Remove(gameId);
                _waitingQueue.RemoveAll(w => string.Equals(w.GameId, gameId, StringComparison.OrdinalIgnoreCase));
                if (_installations.TryGetValue(gameId, out var inst))
                    inst.IsQueued = false;

                var maxConcurrent = Math.Max(1, _settings.Settings.MaxConcurrentDownloads);
                while (_activeDownloadSlotIds.Count < maxConcurrent && _waitingQueue.Count > 0)
                {
                    _waitingQueue.Sort((a, b) => a.Installation.QueueOrder.CompareTo(b.Installation.QueueOrder));
                    var next = _waitingQueue[0];
                    _waitingQueue.RemoveAt(0);
                    _activeDownloadSlotIds.Add(next.GameId);
                    next.Installation.IsQueued = false;
                    toWake ??= new List<QueuedDownloadWaiter>();
                    toWake.Add(next);
                }
            }

            if (toWake != null)
            {
                foreach (var w in toWake)
                {
                    SetState(w.Installation, InstallState.Downloading);
                    w.SlotGranted.TrySetResult(true);
                }
            }
        }

        public void NotifyMaxConcurrentDownloadsChanged()
        {
            _gameUpdates?.NotifyConcurrencyChanged();
            List<QueuedDownloadWaiter>? toWake = null;
            List<string>? toPause = null;
            lock (_queueLock)
            {
                var maxConcurrent = Math.Max(1, _settings.Settings.MaxConcurrentDownloads);
                while (_activeDownloadSlotIds.Count < maxConcurrent && _waitingQueue.Count > 0)
                {
                    _waitingQueue.Sort((a, b) => a.Installation.QueueOrder.CompareTo(b.Installation.QueueOrder));
                    var next = _waitingQueue[0];
                    _waitingQueue.RemoveAt(0);
                    _activeDownloadSlotIds.Add(next.GameId);
                    next.Installation.IsQueued = false;
                    toWake ??= new List<QueuedDownloadWaiter>();
                    toWake.Add(next);
                }

                // Lowering the limit must also trim already-running downloads, otherwise
                // the setting silently has no effect until the next restart.
                if (_activeDownloadSlotIds.Count > maxConcurrent)
                {
                    toPause = _activeDownloadSlotIds
                        .Select(id => _installations.TryGetValue(id, out var inst) ? inst : null)
                        .Where(inst => inst != null
                            && !inst.IsQueued
                            && inst.State == InstallState.Downloading)
                        .OrderByDescending(inst => inst!.QueueOrder)
                        .Take(_activeDownloadSlotIds.Count - maxConcurrent)
                        .Select(inst => inst!.GameId)
                        .ToList();
                }
            }

            if (toWake != null)
            {
                foreach (var w in toWake)
                {
                    SetState(w.Installation, InstallState.Downloading);
                    w.SlotGranted.TrySetResult(true);
                }
            }

            if (toPause != null)
            {
                foreach (var gameId in toPause)
                {
                    _logger.LogInformation(
                        "MaxConcurrentDownloads lowered — pausing {GameId} to respect the new limit.", gameId);
                    _ = PauseAsync(gameId);
                }
            }
        }

        public Task NotifyRateLimitsChangedAsync(CancellationToken ct = default)
            => _downloadManager.ApplyRateLimitsAsync(ct);

        public bool TryStopIdleTorrentEngine()
            => _downloadManager.TryStopIdleTorrentEngine();

        public void MoveDownloadInQueue(string gameId, int delta)
        {
            if (_gameUpdates != null && _gameUpdates.GetStatus(gameId).HasUpdate)
            {
                _gameUpdates.MoveInQueue(gameId, delta);
                return;
            }
            if (delta == 0 || !_installations.TryGetValue(gameId, out var target))
                return;

            List<GameInstallation> ordered;
            lock (_queueLock)
            {
                ordered = _installations.Values
                    .Where(i => i.State is InstallState.Downloading or InstallState.Paused or InstallState.Error
                                || i.IsQueued)
                    .OrderBy(i => i.QueueOrder > 0 ? i.QueueOrder : int.MaxValue)
                    .ThenBy(i => i.DisplayName, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                for (int i = 0; i < ordered.Count; i++)
                    ordered[i].QueueOrder = i + 1;

                var idx = ordered.FindIndex(i => string.Equals(i.GameId, gameId, StringComparison.OrdinalIgnoreCase));
                if (idx < 0)
                    return;

                var swapIdx = Math.Clamp(idx + (delta < 0 ? -1 : 1), 0, ordered.Count - 1);
                if (swapIdx == idx)
                    return;

                (ordered[idx].QueueOrder, ordered[swapIdx].QueueOrder) =
                    (ordered[swapIdx].QueueOrder, ordered[idx].QueueOrder);
            }

            foreach (var item in ordered)
                InstallationStateChanged?.Invoke(this, item);
            _ = SaveLibraryAsync();
        }

        public void PromoteDownloadToFront(string gameId)
        {
            if (_gameUpdates != null && _gameUpdates.GetStatus(gameId).HasUpdate)
            {
                _gameUpdates.Promote(gameId);
                return;
            }
            if (!_installations.TryGetValue(gameId, out var target))
                return;

            string? activeToPause = null;
            lock (_queueLock)
            {
                var minOrder = _installations.Values
                    .Where(i => i.QueueOrder > 0)
                    .Select(i => i.QueueOrder)
                    .DefaultIfEmpty(1)
                    .Min();
                target.QueueOrder = Math.Max(1, minOrder - 1);

                // Normalize queue orders
                var ordered = _installations.Values
                    .Where(i => i.QueueOrder > 0)
                    .OrderBy(i => string.Equals(i.GameId, gameId, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(i => i.QueueOrder)
                    .ToList();
                for (int i = 0; i < ordered.Count; i++)
                    ordered[i].QueueOrder = i + 1;

                // If target is currently waiting in the queue and all slots are busy,
                // pause the lowest-priority active download so target starts immediately.
                var isWaiting = _waitingQueue.Any(w => string.Equals(w.GameId, gameId, StringComparison.OrdinalIgnoreCase));
                var maxConcurrent = Math.Max(1, _settings.Settings.MaxConcurrentDownloads);
                if (isWaiting && _activeDownloadSlotIds.Count >= maxConcurrent)
                {
                    activeToPause = _activeDownloadSlotIds
                        .Select(id => _installations.TryGetValue(id, out var inst) ? inst : null)
                        .Where(inst => inst != null && inst.State == InstallState.Downloading && !inst.IsQueued)
                        .OrderByDescending(inst => inst!.QueueOrder)
                        .Select(inst => inst!.GameId)
                        .FirstOrDefault();
                }
            }

            InstallationStateChanged?.Invoke(this, target);
            _ = SaveLibraryAsync();

            if (!string.IsNullOrEmpty(activeToPause))
            {
                _ = PauseAsync(activeToPause);
            }
        }

        public void DismissCompletedDownload(string gameId)
        {
            if (_installations.TryGetValue(gameId, out var installation) && installation.CompletedInSession)
            {
                installation.CompletedInSession = false;
                InstallationStateChanged?.Invoke(this, installation);
            }
        }

        public void ClearCompletedDownloads()
        {
            foreach (var installation in _installations.Values.Where(i => i.CompletedInSession).ToList())
            {
                installation.CompletedInSession = false;
                InstallationStateChanged?.Invoke(this, installation);
            }
        }

        private async Task WaitForPreviousOperationAsync(string gameId, CancellationToken ct)
        {
            if (!_activeOperations.TryGetValue(gameId, out var previous))
                return;

            try
            {
                await previous.Task.WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                _logger.LogWarning("Previous operation for {GameId} did not finish in time.", gameId);
            }
        }

        private void MaybePersistProgress()
        {
            var now = Environment.TickCount64;
            var last = Interlocked.Read(ref _lastProgressSaveTicks);
            if (now - last < 5000)
                return;
            if (Interlocked.CompareExchange(ref _lastProgressSaveTicks, now, last) != last)
                return;

            _ = SaveLibraryAsync();
        }
    }
}
