using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Asteria.App.Services;

namespace Asteria.Controls;

/// <summary>Displays the embedded icon at the physical size of the image control.</summary>
public sealed class AsteriaIcon : Image
{
    private static readonly Lazy<BitmapFrame[]> ModernFrames = new(() => LoadFrames(WindowIconRefresher.Modern));
    private static readonly Lazy<BitmapFrame[]> LegacyFrames = new(() => LoadFrames(WindowIconRefresher.Legacy));

    public static readonly DependencyProperty UseLegacyProperty = DependencyProperty.Register(
        nameof(UseLegacy), typeof(bool), typeof(AsteriaIcon),
        new PropertyMetadata(false, (obj, _) => ((AsteriaIcon)obj).SelectFrame(VisualTreeHelper.GetDpi((Visual)obj))));

    public bool UseLegacy
    {
        get => (bool)GetValue(UseLegacyProperty);
        set => SetValue(UseLegacyProperty, value);
    }

    public AsteriaIcon()
    {
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        // The settings preview can override this reference with a fixed local value.
        SetResourceReference(UseLegacyProperty, WindowIconRefresher.LegacyResource);
    }

    private static BitmapFrame[] LoadFrames(string file)
    {
        // BitmapImage only exposes the first ICO frame (16 px). Decode all sizes once.
        var assembly = typeof(AsteriaIcon).Assembly.GetName().Name;
        var uri = new Uri($"/{assembly};component/Assets/{file}", UriKind.Relative);
        using var stream = Application.GetResourceStream(uri).Stream;
        var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        return decoder.Frames.OrderBy(frame => frame.PixelWidth).ToArray();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        SelectFrame(VisualTreeHelper.GetDpi(this));
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        SelectFrame(newDpi);
    }

    private void SelectFrame(DpiScale dpi)
    {
        var pixels = Math.Round(Math.Min(RenderSize.Width * dpi.DpiScaleX, RenderSize.Height * dpi.DpiScaleY));
        // For intermediate scales, shrink the next larger frame instead of enlarging a smaller one.
        var frames = UseLegacy ? LegacyFrames.Value : ModernFrames.Value;
        Source = frames.FirstOrDefault(frame => frame.PixelWidth >= pixels) ?? frames[^1];
    }
}
