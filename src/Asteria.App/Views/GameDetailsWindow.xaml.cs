using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Asteria.App.Services;
using Asteria.App.ViewModels;
using Asteria.Core.Interfaces;

namespace Asteria.App.Views
{
    public partial class GameDetailsWindow : Window
    {
        private readonly GameDetailsViewModel _viewModel;
        private bool _disposed;

        public GameDetailsWindow(
            GameCardViewModel game,
            IGameSearchAggregator searchAggregator,
            string installPath,
            ISteamMetadataService? steamMetadataService = null)
        {
            InitializeComponent();

            _viewModel = new GameDetailsViewModel(game, searchAggregator, installPath, steamMetadataService);
            DataContext = _viewModel;

            _viewModel.CloseRequested += OnCloseRequested;
            Loaded += OnLoaded;
            Closed += OnClosed;
        }

        public GameDetailsViewModel ViewModel => _viewModel;

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            // Keep the window usable on small screens and at high DPI: the default
            // size is a preference, not a hard requirement.
            var workArea = SystemParameters.WorkArea;
            var maxWidth = Math.Max(720, workArea.Width - 48);
            var maxHeight = Math.Max(560, workArea.Height - 48);

            if (Width > maxWidth)
                Width = maxWidth;
            if (Height > maxHeight)
                Height = maxHeight;

            if (MinWidth > maxWidth)
                MinWidth = maxWidth;
            if (MinHeight > maxHeight)
                MinHeight = maxHeight;

            if (WindowStartupLocation == WindowStartupLocation.CenterOwner && Owner == null)
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        private void OnCloseRequested(object? sender, EventArgs e) => Close();

        private void OnClosed(object? sender, EventArgs e)
        {
            if (_disposed)
                return;

            _disposed = true;
            _viewModel.CloseRequested -= OnCloseRequested;
            _viewModel.Dispose();
        }

        private bool _removing;

        private void Library_Click(object sender, RoutedEventArgs e)
        {
            var game = _viewModel.Game;
            if (game.IsInLibrary) ShowRemoval();
            else if (game.SetLibraryMembership(true)) PulseLibraryButton();
        }

        private void PulseLibraryButton()
        {
            if (!SystemParameters.ClientAreaAnimation) return;
            var scale = (ScaleTransform)LibraryButton.RenderTransform;
            var pulse = new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(210))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
        }

        private void ManageDevice_Click(object sender, RoutedEventArgs e) => ShowRemoval();

        internal void ShowRemoval()
        {
            var game = _viewModel.Game;
            if (!game.CanManageLibrary || (!game.IsInLibrary && !game.CanRemoveFiles)) return;
            var managed = game.IsInstalled && !game.Installation.IsExternalShortcut;
            LibraryOnly.Visibility = game.IsInLibrary ? Visibility.Visible : Visibility.Collapsed;
            DeviceOnly.Visibility = managed ? Visibility.Visible : Visibility.Collapsed;
            Both.Visibility = managed && game.IsInLibrary ? Visibility.Visible : Visibility.Collapsed;
            LibraryOnly.SetResourceReference(TagProperty, game.Installation.IsExternalShortcut ? "PlayerRemoveLink" : "LibraryOnlyHint");
            DeviceOnly.SetResourceReference(TagProperty, game.IsInLibrary ? "LibraryDeviceHint" : "LibraryDeviceHidden");
            Footer.Visibility = Visibility.Collapsed;
            DetailsBody.IsEnabled = false;
            RemovalPanel.Visibility = Visibility.Visible;
            var first = game.IsInLibrary ? LibraryOnly : DeviceOnly;
            first.IsChecked = true;
            first.Focus();
            UpdateRemovalHint();
            if (!SystemParameters.ClientAreaAnimation) return;
            var duration = TimeSpan.FromMilliseconds(175);
            RemovalPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration));
            RemovalPanel.RenderTransform.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(14, 0, duration) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        }

        private void Removal_Checked(object sender, RoutedEventArgs e) => UpdateRemovalHint();

        private void UpdateRemovalHint()
        {
            var game = _viewModel.Game;
            var files = LibraryOnly.IsChecked != true;
            ConfirmRemoval.SetResourceReference(ContentProperty, files ? "LibraryFilesConfirm" : "LibraryRemoveEntry");
            RemovalHint.Text = game.IsRunning ? LocalizationManager.GetString("LibraryRunningHint")
                : files ? game.InstallPath : "";
        }

        private void HideRemoval()
        {
            if (_removing) return;
            RemovalPanel.Visibility = Visibility.Collapsed;
            DetailsBody.IsEnabled = true;
            Footer.Visibility = Visibility.Visible;
            LibraryButton.Focus();
        }

        private void CancelRemoval_Click(object sender, RoutedEventArgs e) => HideRemoval();

        private async void ConfirmRemoval_Click(object sender, RoutedEventArgs e)
        {
            if (_removing) return;
            _removing = true;
            RemovalPanel.IsEnabled = false;
            try
            {
                var game = _viewModel.Game;
                var fromDevice = DeviceOnly.IsChecked == true || Both.IsChecked == true;
                var fromLibrary = LibraryOnly.IsChecked == true || Both.IsChecked == true || !game.IsInLibrary;
                var shortcut = game.Installation.IsExternalShortcut;
                if (!await game.RemoveAsync(fromLibrary, fromDevice))
                {
                    UpdateRemovalHint();
                    return;
                }
                _removing = false;
                HideRemoval();
                if (shortcut) Close();
                else PulseLibraryButton();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, LocalizationManager.GetString("UninstallErrorTitle"),
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _removing = false;
                RemovalPanel.IsEnabled = true;
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (_removing) e.Cancel = true;
            base.OnClosing(e);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (RemovalPanel.IsVisible) HideRemoval();
                else Close();
            }
            base.OnPreviewKeyDown(e);
        }

        private void CloseWindow_Click(object sender, RoutedEventArgs e) => Close();

        private void Minimize_Click(object sender, RoutedEventArgs e)
            => WindowState = WindowState.Minimized;

        private void Maximize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                WindowState = WindowState == WindowState.Maximized
                    ? WindowState.Normal
                    : WindowState.Maximized;
            }
            else if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }
    }
}
