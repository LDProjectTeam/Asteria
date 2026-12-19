using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Asteria.App.Services;
using Asteria.App.Views;
using Asteria.Core.Helpers;
using Asteria.Core.Interfaces;
using Asteria.Core.Models;
using Asteria.Core.Services;

namespace Asteria.App.ViewModels;

public partial class MainViewModel
{
    private readonly string _playerFile = Path.Combine(PathHelper.AppDataDir, "player.json");
    private PlayerLibrary _player = new();
    private bool _playerReadOnly;
    private CatalogSelection _selection = new();
    private readonly ISteamMetadataService? _metadata;
    private readonly HashSet<string> _metadataAttempts = [];
    private readonly BulkObservableCollection<GameCardViewModel> _libraryCards = new();
    private readonly Dictionary<string, GameCardViewModel> _savedCards = new();
    private readonly Dictionary<string, GameCardViewModel> _currentCards = new();
    private static string T(string key) => LocalizationManager.GetString(key);

    public RelayCommand ProfileCommand { get; private set; } = null!;
    public RelayCommand FiltersCommand { get; private set; } = null!;
    public RelayCommand SidebarCommand { get; private set; } = null!;
    public RelayCommand LayoutCommand { get; private set; } = null!;
    public AsyncRelayCommand DiscoverCommand { get; private set; } = null!;
    public string PlayerName => string.IsNullOrWhiteSpace(_player.DisplayName) ? T("AppProfileUser") : _player.DisplayName;
    public ImageSource? AvatarSource { get; private set; }
    public ImageSource? ProfileBackdrop { get; private set; }
    public GridLength SidebarWidth => new(_player.HideSidebar ? 0 : 256);
    public bool ShowGrid => !_player.ListLayout;
    public bool ShowList => _player.ListLayout;
    public string LayoutLabel => T(ShowList ? "PlayerGrid" : "PlayerRows");
    public string FiltersLabel => T("PlayerFilters") + (_selection.Active ? " •" : "");
    public IReadOnlyList<GameCardViewModel> Recent { get; private set; } = [];
    public bool ShowRecent => Recent.Count > 0 && string.IsNullOrWhiteSpace(SearchQuery);
    public System.ComponentModel.ICollectionView LibraryDisplay => LibraryGames;

    private static string PlayerKey(GameCardViewModel card) => GameTitleKey.ForLibrary(card);

    internal PlayerGame? Info(GameCardViewModel card) => _player.Games.GetValueOrDefault(PlayerKey(card));

    private GameCardViewModel Resolve(string key, PlayerGame game)
    {
        if (_currentCards.TryGetValue(key, out var card)) return card;
        if (game.Name.Length == 0) game.Name = key;
        if (_savedCards.TryGetValue(key, out card)) return card;
        // The install dialog can look up a fresh release directly by title.
        var definition = new GameDefinition { Name = game.Name, Id = "saved_" + key, CoverUrl = game.Cover };
        card = new GameCardViewModel(definition, new GameInstallation { GameId = definition.Id },
            _gameManager, _gameLauncher, _settingsService, _searchAggregator, _artworkService, _notifications, true)
            { Player = this, IsSavedPlaceholder = true };
        return _savedCards[key] = card;
    }

    internal void TrackDownloadCard(GameCardViewModel card)
    {
        // A saved game can outlive a search result or the featured carousel.
        if (!AllGameCards.Any(x => x.Id == card.Id)) AllGameCards.Add(card);
    }

    private void InitializePlayer()
    {
        try { _player = PlayerLibrary.Load(_playerFile); }
        catch (Exception ex)
        {
            _playerReadOnly = true;
            AppLog.Warn("Player", "Could not load local lists.", ex);
        }

        UpdateProfile();
        SidebarCommand = new RelayCommand(() =>
        {
            _player.HideSidebar = !_player.HideSidebar;
            OnPropertyChanged(nameof(SidebarWidth));
            SavePlayer();
        });
        LayoutCommand = new RelayCommand(() =>
        {
            _player.ListLayout = !_player.ListLayout;
            OnPropertyChanged(nameof(ShowList));
            OnPropertyChanged(nameof(ShowGrid));
            OnPropertyChanged(nameof(LayoutLabel));
            SavePlayer();
        });
        ProfileCommand = new RelayCommand(() =>
        {
            if (!PlayerDialog.Profile(_player)) return;
            UpdateProfile();
            SavePlayer();
        });
        FiltersCommand = new RelayCommand(() =>
        {
            if (PlayerDialog.Filters(_selection, KnownGenres, LoadGenresAsync) is not { } next) return;
            _selection = next;
            OnPropertyChanged(nameof(FiltersLabel));
            RefreshCatalogView();
        });
        DiscoverCommand = new AsyncRelayCommand(DiscoverAsync);
    }

    internal bool UpdatePlayerGame(GameCardViewModel card, Action<PlayerGame> update)
    {
        var key = PlayerKey(card);
        var previous = Info(card);
        var game = new PlayerGame
        {
            Name = card.Name, Cover = string.IsNullOrWhiteSpace(card.CoverUrl) ? previous?.Cover ?? "" : card.CoverUrl,
            InLibrary = previous?.InLibrary,
            Favorite = previous?.Favorite ?? false, Wanted = previous?.Wanted ?? false,
            Collections = previous?.Collections.ToList() ?? [],
            SaveFolder = previous?.SaveFolder ?? "",
            Genres = previous?.Genres ?? [], Year = previous?.Year
        };
        update(game);
        if (game.InLibrary.HasValue || game.Listed || game.SaveFolder.Length > 0 || game.Genres.Count > 0 || game.Year != null)
            _player.Games[key] = game;
        else
            _player.Games.Remove(key);

        if (!SavePlayer())
        {
            if (previous == null) _player.Games.Remove(key);
            else _player.Games[key] = previous;
            card.NotifyPlayerChanged();
            return false;
        }

        if (!game.Listed) _savedCards.Remove(key);
        card.NotifyPlayerChanged();
        foreach (var item in AllGameCards.Concat(_steamFeaturedGames ?? []))
            if (item != card && PlayerKey(item) == key) item.NotifyPlayerChanged();

        NotifyLibrarySummaryChanged();
        return true;
    }

    private bool SavePlayer(bool quiet = false)
    {
        try
        {
            if (_playerReadOnly) throw new InvalidDataException(_playerFile);
            _player.Save(_playerFile);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Warn("Player", "Could not save local lists.", ex);
            if (!quiet) MessageBox.Show(T("PlayerWriteFailed") + Environment.NewLine + ex.Message, "Asteria");
            return false;
        }
    }

    private static ImageSource? ReadImage(string path, int width)
    {
        if (!File.Exists(path)) return null;
        try
        {
            using var stream = File.OpenRead(path);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.StreamSource = stream;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = width;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) { AppLog.Warn("Player", "Profile image unavailable.", ex); return null; }
    }

    private void UpdateProfile()
    {
        AvatarSource = ReadImage(_player.Avatar, 96);
        ProfileBackdrop = ReadImage(_player.Background, 600);
        OnPropertyChanged(nameof(AvatarSource));
        OnPropertyChanged(nameof(ProfileBackdrop));
        OnPropertyChanged(nameof(PlayerName));
    }

    private void NotifyPlayerLabels()
    {
        OnPropertyChanged(nameof(PlayerName));
        OnPropertyChanged(nameof(LayoutLabel));
        OnPropertyChanged(nameof(FiltersLabel));
    }

    private void RefreshPlayerViews()
    {
        if (_libraryView == null) return;
        _currentCards.Clear();
        var cards = new List<GameCardViewModel>();
        var active = new HashSet<string>();
        foreach (var item in AllGameCards.Concat(_steamFeaturedGames ?? []).Distinct())
        {
            var key = PlayerKey(item);
            if (item.HasDeviceEntry)
            {
                active.Add(key);
                if (item.IsInLibrary) cards.Add(item);
            }
            else if (_player.Games.TryGetValue(key, out var info) && info.Listed)
                _currentCards.TryAdd(key, item);
        }
        foreach (var (key, info) in _player.Games)
            if (info.Listed && !active.Contains(key))
                cards.Add(Resolve(key, info));

        _libraryCards.SyncTo(cards);
        Recent = AllGameCards.Where(x => x.IsInstalled && x.Installation.LastPlayedAt != default)
            .OrderByDescending(x => x.Installation.LastPlayedAt).DistinctBy(x => x.Id).Take(5).ToArray();
        foreach (var card in Recent)
            _ = card.EnsureArtworkLoadedAsync();
        OnPropertyChanged(nameof(Recent));
        OnPropertyChanged(nameof(ShowRecent));
        OnPropertyChanged(nameof(IsLibraryEmpty));
        OnPropertyChanged(nameof(IsLibraryFilterEmpty));
    }

    private string[] KnownGenres() => AllGameCards.SelectMany(Genres).Where(x => !string.IsNullOrWhiteSpace(x))
        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToArray();

    private async Task LoadGenresAsync(Action<int, int> progress, CancellationToken token)
    {
        if (_metadata == null) return;
        var cards = DisplayedCatalogGames.Concat(AllGameCards).DistinctBy(PlayerKey)
            .Where(x => !x.IsLibraryRecoveryEntry && Info(x)?.Genres.Count is not > 0)
            .OrderBy(x => _metadataAttempts.Contains(PlayerKey(x))).Take(24).ToArray();
        var completed = 0;
        try
        {
            foreach (var card in cards)
            {
                token.ThrowIfCancellationRequested();
                var request = new SteamMetadataRequest
                {
                    Title = card.Name, AlternateTitle = card.ReleaseCandidate?.AltTitle,
                    RawTitle = card.ReleaseCandidate?.RawTitle ?? card.Name,
                    AppId = card.ReleaseCandidate?.SteamAppId ?? card.Definition.SteamAppId,
                    ReleaseYear = GameReleaseDateHelper.Parse(card.Definition.ReleaseDate)?.Year,
                    LanguageCode = LocalizationManager.CurrentLanguage
                };
                var result = await _metadata.GetMetadataAsync(request, token);
                _metadataAttempts.Add(PlayerKey(card));
                if (result.Metadata != null) RememberMetadata(card, result.Metadata, batch: true);
                progress(++completed, cards.Length);
            }
        }
        finally
        {
            if (completed > 0) SavePlayer(quiet: true);
            if (_selection.Active) RefreshCatalogView(false);
        }
    }

    private IEnumerable<string> Genres(GameCardViewModel card)
    {
        var categories = card.ReleaseCandidate == null ? card.Definition.Categories : [];
        return categories.Concat(card.Definition.Tags).Concat(Info(card)?.Genres ?? []);
    }

    private bool MatchesSelection(GameCardViewModel card) => !_selection.Active ||
        _selection.Matches(Genres(card), card.HasGameReleaseDate ? card.GameReleaseDateSortKey.Year : Info(card)?.Year,
            card.Definition.DownloadSizeBytes > 0 ? card.Definition.DownloadSizeBytes : card.Definition.SizeBytes);

    internal void RememberMetadata(GameCardViewModel card, SteamGameMetadata metadata, bool batch = false)
    {
        if (metadata.Genres.Count == 0 && metadata.ReleaseYear == null) return;
        var data = Info(card) ?? new PlayerGame { Name = card.Name };
        if (data.Year == metadata.ReleaseYear && data.Genres.SequenceEqual(metadata.Genres)) return;
        data.Genres = metadata.Genres;
        data.Year = metadata.ReleaseYear;
        _player.Games[PlayerKey(card)] = data;
        if (batch) return;
        SavePlayer(quiet: true);
        if (_selection.Active) RefreshCatalogView(false);
    }

    private void OnGameActivity(object? sender, GameRunStatus status)
    {
        var start = status.StartedAt;
        var end = status.EndedAt;
        if (start == null || Application.Current?.Dispatcher is not { } dispatcher) return;
        dispatcher.BeginInvoke(new Action(() =>
        {
            if (!_gameManager.Installations.TryGetValue(status.GameId, out var installed)) return;
            if (!PlayHistory.Record(installed, start.Value, end)) return;
            _ = _gameManager.SaveLibraryAsync();
            var card = AllGameCards.FirstOrDefault(x => x.Id == status.GameId);
            card?.NotifyRunningChanged();
            card?.NotifyPlayerChanged();
            RefreshPlayerViews();
        }));
    }

    private async Task DiscoverAsync()
    {
        var root = _settingsService.Settings.DefaultInstallPath;
        var picker = new OpenFolderDialog { Title = T("PlayerScan"),
            InitialDirectory = Directory.Exists(root) ? root : PathHelper.DefaultLibraryPath };
        if (picker.ShowDialog() != true) return;
        var known = _gameManager.Installations.Values.SelectMany(x => new[] { x.InstallPath, x.ExternalExecutablePath }).ToArray();
        var directory = picker.FolderName;
        var files = await Task.Run(() => PlayerTools.FindGames(directory, known));
        if (files.Count == 0) { MessageBox.Show(T("PlayerNoGames"), "Asteria"); return; }
        foreach (var file in PlayerDialog.PickGames(files))
        {
            var folder = Path.GetDirectoryName(file)!;
            var relative = Path.GetRelativePath(directory, file);
            await ImportExternalAsync(new WindowsShortcutInfo(file, "", folder), relative.Split(Path.DirectorySeparatorChar)[0]);
        }
    }
}
