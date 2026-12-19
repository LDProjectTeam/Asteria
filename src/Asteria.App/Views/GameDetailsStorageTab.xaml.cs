using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Asteria.App.Services;
using Asteria.App.ViewModels;
using Asteria.Core.Helpers;
using Asteria.Core.Services;

namespace Asteria.App.Views
{
    public partial class GameDetailsStorageTab : UserControl
    {
        public GameDetailsStorageTab()
        {
            InitializeComponent();
        }

        private GameCardViewModel Game => ((GameDetailsViewModel)DataContext).Game;
        private static string T(string key) => LocalizationManager.GetString(key);

        private void ChooseFolder_Click(object sender, RoutedEventArgs e) => ChooseFolder();

        private bool ChooseFolder()
        {
            var picker = new OpenFolderDialog { Title = T("PlayerFolder") };
            return picker.ShowDialog(Window.GetWindow(this)) == true &&
                Game.Player?.UpdatePlayerGame(Game, data => data.SaveFolder = picker.FolderName) == true;
        }

        private async void Backup_Click(object sender, RoutedEventArgs e)
        {
            if (!Directory.Exists(Game.SaveFolder) && !ChooseFolder()) return;
            var folder = Game.SaveFolder;
            var file = new SaveFileDialog { Filter = "ZIP|*.zip", FileName =
                $"{PathHelper.SanitizeFileName(Game.Name)}-{DateTime.Now:yyyyMMdd-HHmmss}.zip" };
            if (file.ShowDialog(Window.GetWindow(this)) != true) return;
            var target = file.FileName;
            await RunArchive(() => { SaveArchive.Create(folder, target); return target; });
        }

        private async void Restore_Click(object sender, RoutedEventArgs e)
        {
            var owner = Window.GetWindow(this);
            var file = new OpenFileDialog { Filter = "ZIP|*.zip" };
            var parent = new OpenFolderDialog { Title = T("PlayerRestore") };
            if (file.ShowDialog(owner) != true || parent.ShowDialog(owner) != true) return;
            var archive = file.FileName;
            var destination = parent.FolderName;
            await RunArchive(() => SaveArchive.Restore(archive, destination));
        }

        private async Task RunArchive(Func<string> action)
        {
            var owner = Window.GetWindow(this);
            static void KeepOpen(object? sender, System.ComponentModel.CancelEventArgs e) => e.Cancel = true;
            owner.Closing += KeepOpen;
            owner.IsEnabled = false;
            try
            {
                var result = await Task.Run(action);
                MessageBox.Show(owner, result, T("PlayerDone"));
            }
            catch (Exception ex) { MessageBox.Show(owner, ex.Message, "Asteria"); }
            finally
            {
                owner.IsEnabled = true;
                owner.Closing -= KeepOpen;
            }
        }
    }
}