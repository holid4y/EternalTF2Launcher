using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using Eternal.App.Services;
using Eternal.Core.Settings;

namespace Eternal.App.ViewModels;

public sealed partial class CrosshairPreviewViewModel(AppServices services) : ObservableObject
{
    // At its real size a small crosshair is a few pixels wide, too small to judge its shape.
    public const double Zoom = 2;

    private readonly Dictionary<string, CrosshairPicture?> _pictures = [];

    [ObservableProperty] private Bitmap? _image;
    [ObservableProperty] private double _size;
    [ObservableProperty] private string _note = "";
    [ObservableProperty] private string? _hudName;

    public bool HasHud => HudName is not null;
    public string HudText => $"{HudName} already includes a custom crosshair. Disable Show crosshair to avoid overlap.";
    public bool HasImage => Image is not null;

    partial void OnHudNameChanged(string? value)
    {
        OnPropertyChanged(nameof(HasHud));
        OnPropertyChanged(nameof(HudText));
    }

    partial void OnImageChanged(Bitmap? oldValue, Bitmap? newValue)
    {
        oldValue?.Dispose();
        OnPropertyChanged(nameof(HasImage));
    }

    public void Refresh()
    {
        var settings = services.Game.Settings;
        var file = settings.Get(SettingsCatalog.Get<ChoiceSetting>("CrosshairFile")).Value;
        var shown = file is "" ? "default" : file;
        if (!_pictures.TryGetValue(shown, out var picture))
            _pictures[shown] = picture = services.TfPath is { } tf ? Crosshairs.Load(tf, shown) : null;
        Size = settings.Get(SettingsCatalog.Get<SliderSetting>("CrosshairScale")) * Zoom;
        Note = !settings.Get(SettingsCatalog.Get<ToggleSetting>("CrosshairVisible")) ? "The crosshair is hidden."
            : picture is null ? "The game's crosshairs could not be read from its files."
            : file is "" ? "Each weapon uses its own crosshair. This is the default one."
            : "";
        Image = picture is null ? null : Tint(picture,
            (byte)settings.Get(SettingsCatalog.Get<SliderSetting>("CrosshairRed")),
            (byte)settings.Get(SettingsCatalog.Get<SliderSetting>("CrosshairGreen")),
            (byte)settings.Get(SettingsCatalog.Get<SliderSetting>("CrosshairBlue")));
    }

    public void FindHud() => HudName = services.TfPath is { } tf ? Crosshairs.HudWithCrosshair(tf) : null;

    // The material uses $vertexcolor, so the game multiplies the texture by the chosen color.
    private static WriteableBitmap Tint(CrosshairPicture picture, byte red, byte green, byte blue)
    {
        var bitmap = new WriteableBitmap(new PixelSize(picture.Width, picture.Height), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
        var pixels = new byte[picture.Rgba.Length];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)(picture.Rgba[i] * red / 255);
            pixels[i + 1] = (byte)(picture.Rgba[i + 1] * green / 255);
            pixels[i + 2] = (byte)(picture.Rgba[i + 2] * blue / 255);
            pixels[i + 3] = picture.Rgba[i + 3];
        }
        using var buffer = bitmap.Lock();
        for (var row = 0; row < picture.Height; row++)
            Marshal.Copy(pixels, row * picture.Width * 4, buffer.Address + row * buffer.RowBytes, picture.Width * 4);
        return bitmap;
    }
}
