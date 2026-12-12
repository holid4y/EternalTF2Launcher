using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Eternal.Core.Profiles;

public sealed partial class ThemeLook : IJsonOnDeserialized
{
    public const string FormatName = "eternal-theme";
    public const double MinCorner = 0;
    public const double MaxCorner = 12;
    public const double MinOpacity = 0.5;

    public string Format { get; set; } = FormatName;
    public string ThemeId { get; set; } = "mann-co";
    public string? Accent { get; set; }
    public string? Ground { get; set; }
    public string? Surface { get; set; }
    public string? Ink { get; set; }
    public string? UiFont { get; set; }
    public string? DisplayFont { get; set; }
    public double CornerRadius { get; set; } = 3;
    public double SurfaceOpacity { get; set; } = 1;

    void IJsonOnDeserialized.OnDeserialized()
    {
        if (Format != FormatName)
            throw new JsonException("Not a theme.");
        if (ThemeId.Length is 0 or > 40)
            throw new JsonException("The theme has no base theme.");
        if (new[] { Accent, Ground, Surface, Ink }.Any(c => c is not null && !Hex().IsMatch(c)))
            throw new JsonException("A theme color isn't written as #RRGGBB.");
        if (new[] { UiFont, DisplayFont }.Any(f => f is not null && (f.Trim().Length is 0 or > 64 || f.Any(char.IsControl))))
            throw new JsonException("A font name is empty or too long.");
        if (!double.IsFinite(CornerRadius) || !double.IsFinite(SurfaceOpacity))
            throw new JsonException("The theme has an odd number in it.");
        CornerRadius = Math.Clamp(CornerRadius, MinCorner, MaxCorner);
        SurfaceOpacity = Math.Clamp(SurfaceOpacity, MinOpacity, 1);
    }

    public static bool IsColor(string? hex) => hex is not null && Hex().IsMatch(hex);

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex Hex();
}

public static class ThemeCode
{
    public const string Prefix = "ETERNALTHEME1:";

    public static string Encode(ThemeLook look) => ShareCode.Pack(Prefix, JsonSerializer.Serialize(look, CoreJson.Default.ThemeLook));

    public static ThemeLook Decode(string code)
    {
        var json = ShareCode.Unpack(Prefix, code, "theme");
        try
        {
            return JsonSerializer.Deserialize(json, CoreJson.Default.ThemeLook) ?? throw new InvalidDataException("That code holds no theme.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"That isn't a theme the launcher can read: {ex.Message}", ex);
        }
    }
}
