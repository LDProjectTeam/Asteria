using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Asteria.App.Services;
using Asteria.Core.Helpers;
using Asteria.Core.Services;

namespace Asteria.App.Views;

internal sealed class PlayerDialog : Window
{
    private readonly StackPanel _body = new();
    private readonly StackPanel _actions = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    private static string T(string key) => LocalizationManager.GetString(key);

    private PlayerDialog(string title)
    {
        Title = title;
        Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(x => x.IsActive) ?? Application.Current.MainWindow;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = 480;
        MaxHeight = Math.Min(640, SystemParameters.WorkArea.Height - 40);
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = (Brush)FindResource("BgDarkBrush");
        Foreground = (Brush)FindResource("TextPrimaryBrush");
        var panel = new DockPanel { Margin = new Thickness(24) };
        _actions.Margin = new Thickness(0, 22, 0, 0);
        DockPanel.SetDock(_actions, Dock.Bottom);
        panel.Children.Add(_actions);
        panel.Children.Add(new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = panel;
        _body.Children.Add(new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,6) });
    }

    private TextBlock Note(string text)
    {
        var label = new TextBlock { Text = text, Foreground = (Brush)FindResource("TextSecondaryBrush"),
            FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,12,6,6) };
        _body.Children.Add(label);
        return label;
    }

    private TextBox Field(string label, string value, int length = 250)
    {
        Note(T(label));
        var field = new TextBox { Text = value, MaxLength = length, Height = 38, Padding = new Thickness(10,5,10,5),
            Style = (Style)FindResource("ModernTextBox"), VerticalContentAlignment = VerticalAlignment.Center };
        _body.Children.Add(field);
        return field;
    }

    private CheckBox Check(string label, bool selected)
    {
        var check = new CheckBox { Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap,
            MaxWidth = 360, Foreground = Foreground }, IsChecked = selected, Margin = new Thickness(0,12,0,2) };
        _body.Children.Add(check);
        return check;
    }

    private Button Button(string label, Action? handler, bool footer = false, bool primary = false)
    {
        var button = new Button { Content = T(label), Style = (Style)FindResource(primary ? "PrimaryButtonStyle" : "SecondaryButtonStyle"),
            Margin = footer ? new Thickness(8,0,0,0) : new Thickness(0,8,0,0), MinHeight = 34 };
        if (handler != null) button.Click += (_, _) => handler();
        (footer ? _actions : _body).Children.Add(button);
        return button;
    }

    private bool Confirm(string label = "PlayerSave", Func<bool>? validate = null)
    {
        Button("InstallCancel", () => DialogResult = false, true).IsCancel = true;
        Button(label, () => { if (validate?.Invoke() != false) DialogResult = true; }, true, true).IsDefault = true;
        return ShowDialog() == true;
    }

    public static bool Profile(PlayerLibrary player)
    {
        var dialog = new PlayerDialog(T("AppProfileLocal"));
        var name = dialog.Field("PlayerName", player.DisplayName, 32);
        TextBox ImageField(string key, string path)
        {
            var field = dialog.Field(key, path, 1024);
            dialog.Button("PlayerChoose", () =>
            {
                var file = new OpenFileDialog { Filter = "PNG, JPEG|*.jpg;*.jpeg;*.png" };
                if (file.ShowDialog(dialog) == true) field.Text = file.FileName;
            });
            return field;
        }
        var avatar = ImageField("PlayerAvatar", player.Avatar);
        var backdrop = ImageField("PlayerBackground", player.Background);
        if (!dialog.Confirm()) return false;
        player.DisplayName = name.Text.Trim();
        player.Avatar = avatar.Text.Trim();
        player.Background = backdrop.Text.Trim();
        return true;
    }

    public static CatalogSelection? Filters(CatalogSelection current, Func<string[]> genres,
        Func<Action<int, int>, CancellationToken, Task> load)
    {
        var dialog = new PlayerDialog(T("PlayerFilters"));
        var genre = dialog.Field("PlayerGenre", current.Genre);
        var list = new ComboBox { ItemsSource = genres(), Style = (Style)dialog.FindResource("ModernComboBox"),
            Height = 34, Margin = new Thickness(0,6,0,0) };
        list.SelectionChanged += (_, _) => { if (list.SelectedItem is string value) genre.Text = value; };
        list.Visibility = list.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        dialog._body.Children.Add(list);
        CancellationTokenSource? request = null;
        dialog.Closed += (_, _) => request?.Cancel();
        var loadButton = dialog.Button("PlayerLoadGenres", null);
        var status = dialog.Note("");
        status.Visibility = Visibility.Collapsed;
        loadButton.Click += async (_, _) =>
        {
            if (request != null) { request.Cancel(); return; }
            request = new CancellationTokenSource();
            loadButton.Content = T("PlayerStop");
            status.Visibility = Visibility.Visible;
            status.Text = "Steam …";
            try
            {
                await load((n, total) => status.Text = $"{T("PlayerChecked")}  {n} / {total}", request.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { AppLog.Warn("Player", "Could not load metadata.", ex); }
            finally
            {
                request.Dispose();
                request = null;
                loadButton.Content = T("PlayerLoadGenres");
                list.ItemsSource = genres();
                list.Visibility = list.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                status.Text = $"{T("PlayerGenreCount")}  {list.Items.Count}";
            }
        };
        var year = dialog.Field("PlayerYear", current.Year?.ToString() ?? "", 4);
        var size = dialog.Field("PlayerSize", current.MaxGiB?.ToString() ?? "", 5);
        dialog.Note(T("PlayerFilterHint"));
        dialog.Button("PlayerReset", () => { list.SelectedIndex = -1; genre.Text = year.Text = size.Text = ""; });
        bool Valid()
        {
            if ((year.Text.Length == 0 || int.TryParse(year.Text, out var y) && y >= 1900 && y <= 2200)
                && (size.Text.Length == 0 || int.TryParse(size.Text, out var mb) && mb > 0)) return true;
            MessageBox.Show(dialog, T("PlayerNumbers"));
            return false;
        }
        return dialog.Confirm("PlayerApply", Valid) ? new CatalogSelection(genre.Text.Trim(),
            int.TryParse(year.Text, out var y) ? y : null, int.TryParse(size.Text, out var gb) ? gb : null) : null;
    }

    public static IEnumerable<string> PickGames(IReadOnlyList<string> files)
    {
        var dialog = new PlayerDialog(T("PlayerScan"));
        dialog.Note(T("PlayerScanHint"));
        var choices = files.Select(file => (file, box: dialog.Check(file, false))).ToList();
        return dialog.Confirm("PlayerImport") ? choices.Where(x => x.box.IsChecked == true).Select(x => x.file) : [];
    }
}
