using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using Asteria.App.Services;
using Asteria.App.ViewModels;
using Asteria.Core.Services;

namespace Asteria.App.Views;

internal partial class ProfileDialogWindow : Window
{
    public ProfileImage Avatar { get; }
    public ProfileImage Backdrop { get; }
    public string DisplayName => NameBox.Text.Trim();

    public ProfileDialogWindow(PlayerLibrary player)
    {
        Avatar = new ProfileImage(player.Avatar, isAvatar: true);
        Backdrop = new ProfileImage(player.Background, isAvatar: false);
        InitializeComponent();
        DataContext = this;
        MaxHeight = SystemParameters.WorkArea.Height - 32;
        NameBox.Text = player.DisplayName;
        NameBox.CaretIndex = NameBox.Text.Length;
    }

    private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void NameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        PreviewName.Text = DisplayName.Length == 0 ? LocalizationManager.GetString("AppProfileUser") : DisplayName;
    }

    private void Choose_Click(object sender, RoutedEventArgs e)
    {
        var image = (ProfileImage)((Button)sender).DataContext;
        var picker = new OpenFileDialog
        {
            Title = image.Label,
            Filter = "PNG, JPEG|*.jpg;*.jpeg;*.png"
        };
        if (picker.ShowDialog(this) == true) image.Select(picker.FileName);
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
        => ((ProfileImage)((Button)sender).DataContext).Select("");

    private void Close_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Save_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
