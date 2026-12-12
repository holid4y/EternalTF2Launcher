using System.Buffers.Binary;
using Eternal.Core.Settings;
using Xunit;

namespace Eternal.Core.Tests;

public sealed class CrosshairTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("eternal-crosshair-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static byte[] Vtf(int format, int width, int height, int frames, byte[] topMip, int lowRes = 32)
    {
        var header = new byte[80];
        "VTF\0"u8.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), 7);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), 2);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(12), 80);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(16), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(18), (ushort)height);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(24), (ushort)frames);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(52), format);
        var otherFrames = Enumerable.Repeat((byte)0xEE, topMip.Length * (frames - 1));
        return [.. header, .. new byte[lowRes], .. topMip, .. otherFrames];
    }

    [Fact]
    public void A_dxt5_crosshair_decodes_to_white_with_its_alpha()
    {
        byte[] block = [255, 0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x40, 0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0];

        var picture = Crosshairs.Decode(Vtf(15, 4, 4, frames: 3, block));

        Assert.NotNull(picture);
        Assert.Equal((4, 4), (picture.Width, picture.Height));
        Assert.Equal([255, 255, 255, 255], picture.Rgba[..4]);
        Assert.Equal((byte)218, picture.Rgba[63]);
    }

    [Fact]
    public void A_dxt1_block_with_the_transparent_color_index_is_see_through()
    {
        byte[] block = [0x00, 0x00, 0xFF, 0xFF, 0b11, 0, 0, 0];

        var picture = Crosshairs.Decode(Vtf(13, 4, 4, frames: 1, block));

        Assert.Equal((byte)0, picture?.Rgba[3]);
        Assert.Equal((byte)255, picture?.Rgba[7]);
    }

    [Fact]
    public void A_bgra_picture_comes_out_as_rgba()
    {
        var picture = Crosshairs.Decode(Vtf(12, 1, 1, frames: 1, [10, 20, 30, 40]));
        Assert.Equal([30, 20, 10, 40], picture?.Rgba);
    }

    [Theory]
    [InlineData(99)]
    [InlineData(15)]
    public void Unknown_or_truncated_textures_are_refused(int format)
    {
        var vtf = Vtf(format, 64, 64, frames: 1, new byte[16], lowRes: 0);
        Assert.Null(Crosshairs.Decode(vtf));
        Assert.Null(Crosshairs.Decode("VTF\0"u8));
    }

    [Fact]
    public void The_game_crosshairs_are_read_from_its_texture_vpk_only()
    {
        Assert.Null(Crosshairs.Load(_dir, "crosshair1"));
        Assert.Null(Crosshairs.Load(_dir, "../../secret"));
    }

    private void Hud(string name, string file, string text)
    {
        var path = Path.Combine(_dir, "custom", name, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Fact]
    public void A_hud_crosshair_is_found_through_its_base_files()
    {
        Hud("plainhud", "scripts/hudlayout.res", """
            "Resource/HudLayout.res" { HudCrosshair { "visible" "1" } HudTFCrosshair { "visible" "1" } }
            """);
        Hud("zhud", "scripts/hudlayout.res", "#base \"../base/hudlayout.res\"\n");
        Hud("zhud", "base/hudlayout.res", """
            "Resource/HudLayout.res"
            {
                "CustomCrosshair"
                {
                    "ControlName" "CExLabel"
                    "visible" "1"
                    "labelText" "+"
                }
            }
            """);

        Assert.Equal("zhud", Crosshairs.HudWithCrosshair(_dir));
    }

    [Fact]
    public void A_hidden_hud_crosshair_and_paths_out_of_the_hud_do_not_count()
    {
        Hud("hud", "scripts/hudlayout.res", "#base \"../../../outside.res\"\n\"KnucklesCrosses\" { \"visible\" \"0\" }");
        File.WriteAllText(Path.Combine(_dir, "outside.res"), "\"CustomCrosshair\" { \"visible\" \"1\" }");

        Assert.Null(Crosshairs.HudWithCrosshair(_dir));
    }
}
