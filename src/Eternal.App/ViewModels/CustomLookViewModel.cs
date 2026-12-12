using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eternal.App.Services;
using Eternal.App.Theming;
using Eternal.Core;
using Eternal.Core.Profiles;

namespace Eternal.App.ViewModels;

public sealed partial class CustomLookViewModel : ObservableObject
{
    public const string DefaultFont = "Barlow (default)";

    private readonly AppServices _services;
    private readonly MainViewModel _main;
    private readonly ThemeService _theme;
    private readonly Action _reloadOwner;
    private bool _loading;

    public CustomLookViewModel(AppServices services, MainViewModel main, ThemeService theme, Action reloadOwner)
    {
        _services = services;
        _main = main;
        _theme = theme;
        _reloadOwner = reloadOwner;
        Fonts = [DefaultFont, .. ThemeService.SystemFonts()];
        Load();
    }

    public IReadOnlyList<string> Fonts { get; }

    [ObservableProperty] private string _uiFont = DefaultFont;
    [ObservableProperty] private string _displayFont = DefaultFont;
    [ObservableProperty] private double _cornerRadius;
    [ObservableProperty] private double _surfaceOpacity;
    [ObservableProperty] private Color _ground;
    [ObservableProperty] private Color _surface;
    [ObservableProperty] private Color _ink;
    [ObservableProperty] private bool _hasOwnPalette;

    public string CornerText => $"{CornerRadius:0} px";
    public string OpacityText => $"{SurfaceOpacity * 100:0}%";

    public void Load()
    {
        _loading = true;
        var s = _services.Launcher.Settings;
        var palette = ThemeService.Customized(Theme.Find(s.Game.ThemeId), s.Game);
        UiFont = s.UiFont ?? DefaultFont;
        DisplayFont = s.DisplayFont ?? DefaultFont;
        CornerRadius = Math.Clamp(s.CornerRadius, ThemeLook.MinCorner, ThemeLook.MaxCorner);
        SurfaceOpacity = Math.Clamp(s.SurfaceOpacity, ThemeLook.MinOpacity, 1);
        (Ground, Surface, Ink) = (palette.Ground, palette.Surface, palette.Ink);
        HasOwnPalette = s.Game.GroundOverride is not null || s.Game.SurfaceOverride is not null || s.Game.InkOverride is not null;
        _loading = false;
    }

    private void Save(Action<LauncherSettings> change)
    {
        if (_loading)
            return;
        _services.Launcher.Update(change);
        _theme.Apply(_services.Launcher.Settings);
    }

    private static string? Chosen(string font) => font == DefaultFont ? null : font;
    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    partial void OnUiFontChanged(string value) => Save(s => s.UiFont = Chosen(value));
    partial void OnDisplayFontChanged(string value) => Save(s => s.DisplayFont = Chosen(value));

    partial void OnCornerRadiusChanged(double value)
    {
        OnPropertyChanged(nameof(CornerText));
        Save(s => s.CornerRadius = value);
    }

    partial void OnSurfaceOpacityChanged(double value)
    {
        OnPropertyChanged(nameof(OpacityText));
        Save(s => s.SurfaceOpacity = value);
    }

    partial void OnGroundChanged(Color value) => SavePalette(s => s.Game.GroundOverride = Hex(value));
    partial void OnSurfaceChanged(Color value) => SavePalette(s => s.Game.SurfaceOverride = Hex(value));
    partial void OnInkChanged(Color value) => SavePalette(s => s.Game.InkOverride = Hex(value));

    private void SavePalette(Action<LauncherSettings> change)
    {
        if (_loading)
            return;
        HasOwnPalette = true;
        Save(change);
    }

    [RelayCommand]
    private void ResetPalette()
    {
        Save(s => s.Game.GroundOverride = s.Game.SurfaceOverride = s.Game.InkOverride = null);
        Load();
    }

    [RelayCommand]
    private async Task CopyCodeAsync()
    {
        var s = _services.Launcher.Settings;
        var accent = s.Game.AccentOverride is { } hex && Color.TryParse(hex, out var c) ? Hex(c) : null;
        await Pickers.CopyAsync(ThemeCode.Encode(new ThemeLook
        {
            ThemeId = s.Game.ThemeId, Accent = accent,
            Ground = s.Game.GroundOverride, Surface = s.Game.SurfaceOverride, Ink = s.Game.InkOverride,
            UiFont = s.UiFont, DisplayFont = s.DisplayFont, CornerRadius = s.CornerRadius, SurfaceOpacity = s.SurfaceOpacity,
        }));
        _main.Notify("Copied the theme code.");
    }

    [RelayCommand]
    private async Task PasteCodeAsync()
    {
        var code = await _main.PromptAsync("Use a theme code", "Paste the code someone shared. It starts with " + ThemeCode.Prefix, confirm: "Use theme");
        if (string.IsNullOrWhiteSpace(code))
            return;
        ThemeLook look;
        try
        {
            look = ThemeCode.Decode(code);
        }
        catch (InvalidDataException ex)
        {
            _main.Notify(ex.Message, isError: true);
            return;
        }
        string? Installed(string? font) => Fonts.Skip(1).FirstOrDefault(f => f.Equals(font, StringComparison.OrdinalIgnoreCase));
        var missing = new[] { look.UiFont, look.DisplayFont }.Where(f => f is not null && Installed(f) is null).ToArray();
        Save(s =>
        {
            s.Game.ThemeId = Theme.Find(look.ThemeId).Id;
            s.Game.AccentOverride = look.Accent;
            (s.Game.GroundOverride, s.Game.SurfaceOverride, s.Game.InkOverride) = (look.Ground, look.Surface, look.Ink);
            (s.UiFont, s.DisplayFont) = (Installed(look.UiFont), Installed(look.DisplayFont));
            (s.CornerRadius, s.SurfaceOpacity) = (look.CornerRadius, look.SurfaceOpacity);
        });
        Load();
        _reloadOwner();
        _main.Notify(missing.Length == 0 ? "Theme applied." : $"Theme applied. {string.Join(" and ", missing)} isn't installed here, so Barlow is used instead.");
    }
}
