using Eternal.Core.Profiles;
using Xunit;

namespace Eternal.Core.Tests;

public sealed class ThemeCodeTests
{
    [Fact]
    public void A_theme_survives_its_code()
    {
        var look = new ThemeLook
        {
            ThemeId = "blu", Accent = "#5B7A8C", Ground = "#101418", Surface = "#1A2026", Ink = "#E8EEF2",
            UiFont = "Inter", DisplayFont = "Oswald", CornerRadius = 8, SurfaceOpacity = 0.8,
        };

        var back = ThemeCode.Decode(ThemeCode.Encode(look));

        Assert.Equal((look.ThemeId, look.Accent, look.Ground, look.Surface, look.Ink, look.UiFont, look.DisplayFont, look.CornerRadius, look.SurfaceOpacity),
            (back.ThemeId, back.Accent, back.Ground, back.Surface, back.Ink, back.UiFont, back.DisplayFont, back.CornerRadius, back.SurfaceOpacity));
    }

    [Theory]
    [InlineData("""{"format":"eternal-modpack","themeId":"blu"}""")]
    [InlineData("""{"format":"eternal-theme","themeId":"blu","accent":"red"}""")]
    [InlineData("""{"format":"eternal-theme","themeId":"blu","ink":"#12345"}""")]
    [InlineData("""{"format":"eternal-theme","themeId":"","accent":"#123456"}""")]
    [InlineData("""{"format":"eternal-theme","themeId":"blu","uiFont":"   "}""")]
    public void Codes_that_are_not_a_valid_theme_are_refused(string json)
    {
        Assert.Throws<InvalidDataException>(() => ThemeCode.Decode(ShareCode.Pack(ThemeCode.Prefix, json)));
    }

    [Fact]
    public void Out_of_range_numbers_are_brought_back_in_range_and_other_codes_refused()
    {
        var look = ThemeCode.Decode(ShareCode.Pack(ThemeCode.Prefix, """{"format":"eternal-theme","themeId":"red","cornerRadius":99,"surfaceOpacity":0}"""));

        Assert.Equal((ThemeLook.MaxCorner, ThemeLook.MinOpacity), (look.CornerRadius, look.SurfaceOpacity));
        Assert.Throws<InvalidDataException>(() => ThemeCode.Decode(ShareCode.Encode(new Profile { Name = "x" })));
    }
}
