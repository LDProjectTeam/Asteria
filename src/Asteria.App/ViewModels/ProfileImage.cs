using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Asteria.App.Services;
using Asteria.Core.Helpers;

namespace Asteria.App.ViewModels;

internal sealed class ProfileImage : ViewModelBase
{
    public bool IsAvatar { get; }
    public string Label => LocalizationManager.GetString(IsAvatar ? "PlayerAvatar" : "PlayerBackground");
    public string FilePath { get; private set; }
    public bool HasFile => FilePath.Length > 0;
    public string Description => HasFile ? Path.GetFileName(FilePath) : IsAvatar ? "PNG, JPG  ·  1:1" : "PNG, JPG  ·  5:1";
    public ImageSource? Preview { get; private set; }
    public bool HasError { get; private set; }

    public ProfileImage(string? path, bool isAvatar)
    {
        IsAvatar = isAvatar;
        FilePath = path ?? "";
        Preview = Load(FilePath, PreviewWidth);
        HasError = HasFile && Preview == null;
    }

    private int PreviewWidth => IsAvatar ? 160 : 960;

    public void Select(string path)
    {
        var preview = Load(path, PreviewWidth);
        HasError = path.Length > 0 && preview == null;
        // A failed replacement must leave the previous selection intact.
        if (!HasError)
        {
            FilePath = path;
            Preview = preview;
        }
        OnPropertyChanged(string.Empty);
    }

    internal static ImageSource? Load(string path, int width)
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
}
