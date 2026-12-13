using System.Buffers.Binary;
using System.Text.RegularExpressions;
using Eternal.Core.Logging;

namespace Eternal.Core.Settings;

public sealed record CrosshairPicture(int Width, int Height, byte[] Rgba);

public static partial class Crosshairs
{
    public const string Folder = "materials/vgui/crosshairs";

    // Every file the game ships in Folder (tf2_textures_dir.vpk).
    public static IReadOnlyList<string> Stock { get; } =
        ["default", "crosshair1", "crosshair2", "crosshair3", "crosshair4", "crosshair5", "crosshair6", "crosshair7"];

    private const int Dxt1 = 13;
    private const int Dxt5 = 15;
    private const int Bgra8888 = 12;
    private const int Rgba8888 = 0;
    private const int MaxSide = 1024;

    public static CrosshairPicture? Load(string modDir, string file)
    {
        var vpk = Path.Combine(modDir, "tf2_textures_dir.vpk");
        if (!Stock.Contains(file) || !File.Exists(vpk))
            return null;
        try
        {
            return Vpk.Read(vpk, $"{Folder}/{file}.vtf") is { } vtf ? Decode(vtf) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Debug($"Crosshair {file} unreadable: {ex.Message}");
            return null;
        }
    }

    // The largest mipmap of the first frame. Image data sits last in a VTF, largest mipmap last and its frames in
    // order, so the picture is found by counting back from the end.
    public static CrosshairPicture? Decode(ReadOnlySpan<byte> vtf)
    {
        if (vtf.Length < 64 || !vtf[..4].SequenceEqual("VTF\0"u8))
            return null;
        var headerSize = BinaryPrimitives.ReadInt32LittleEndian(vtf[12..]);
        var width = BinaryPrimitives.ReadUInt16LittleEndian(vtf[16..]);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(vtf[18..]);
        var frames = Math.Max((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(vtf[24..]));
        var format = BinaryPrimitives.ReadInt32LittleEndian(vtf[52..]);
        if (width is 0 or > MaxSide || height is 0 or > MaxSide)
            return null;
        var blocks = ((width + 3) / 4) * ((height + 3) / 4);
        var size = format switch
        {
            Dxt1 => blocks * 8,
            Dxt5 => blocks * 16,
            Bgra8888 or Rgba8888 => width * height * 4,
            _ => -1,
        };
        var start = vtf.Length - (long)size * frames;
        if (size < 0 || start < headerSize)
            return null;
        var data = vtf.Slice((int)start, size);
        var rgba = new byte[width * height * 4];
        switch (format)
        {
            case Dxt1 or Dxt5:
                DecodeBlocks(data, width, height, format == Dxt5, rgba);
                break;
            case Bgra8888:
                for (var i = 0; i < rgba.Length; i += 4)
                    (rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]) = (data[i + 2], data[i + 1], data[i], data[i + 3]);
                break;
            default:
                data.CopyTo(rgba);
                break;
        }
        return new CrosshairPicture(width, height, rgba);
    }

    private static void DecodeBlocks(ReadOnlySpan<byte> data, int width, int height, bool alphaBlock, byte[] rgba)
    {
        Span<byte> alphas = stackalloc byte[8];
        Span<int> colors = stackalloc int[4];
        var stride = alphaBlock ? 16 : 8;
        var block = 0;
        for (var by = 0; by < height; by += 4)
        for (var bx = 0; bx < width; bx += 4, block++)
        {
            var b = data.Slice(block * stride, stride);
            ulong alphaBits = 0;
            if (alphaBlock)
            {
                alphas[0] = b[0];
                alphas[1] = b[1];
                for (var i = 2; i < 8; i++)
                    alphas[i] = b[0] > b[1]
                        ? (byte)(((8 - i) * b[0] + (i - 1) * b[1]) / 7)
                        : i < 6 ? (byte)(((6 - i) * b[0] + (i - 1) * b[1]) / 5) : (byte)(i == 6 ? 0 : 255);
                for (var i = 0; i < 6; i++)
                    alphaBits |= (ulong)b[2 + i] << (8 * i);
                b = b[8..];
            }
            var c0 = BinaryPrimitives.ReadUInt16LittleEndian(b);
            var c1 = BinaryPrimitives.ReadUInt16LittleEndian(b[2..]);
            colors[0] = Rgb(c0);
            colors[1] = Rgb(c1);
            var opaqueMode = alphaBlock || c0 > c1;
            colors[2] = opaqueMode ? Mix(colors[0], colors[1], 2, 1, 3) : Mix(colors[0], colors[1], 1, 1, 2);
            colors[3] = opaqueMode ? Mix(colors[0], colors[1], 1, 2, 3) : 0;
            var indices = BinaryPrimitives.ReadUInt32LittleEndian(b[4..]);
            for (var p = 0; p < 16; p++)
            {
                var (x, y) = (bx + p % 4, by + p / 4);
                if (x >= width || y >= height)
                    continue;
                var index = (int)(indices >> (2 * p)) & 3;
                var color = colors[index];
                var at = (y * width + x) * 4;
                rgba[at] = (byte)(color >> 16);
                rgba[at + 1] = (byte)(color >> 8);
                rgba[at + 2] = (byte)color;
                rgba[at + 3] = alphaBlock ? alphas[(int)(alphaBits >> (3 * p)) & 7] : (byte)(!opaqueMode && index == 3 ? 0 : 255);
            }
        }
    }

    private static int Rgb(ushort c)
    {
        var (r, g, b) = ((c >> 11) & 31, (c >> 5) & 63, c & 31);
        return ((r * 255 + 15) / 31 << 16) | ((g * 255 + 31) / 63 << 8) | (b * 255 + 15) / 31;
    }

    private static int Mix(int a, int b, int wa, int wb, int total)
    {
        int Channel(int shift) => ((((a >> shift) & 255) * wa + ((b >> shift) & 255) * wb) / total) << shift;
        return Channel(16) | Channel(8) | Channel(0);
    }

    // The name of the first HUD in custom whose layout shows an element of its own that looks like a crosshair.
    // HUDs ship these as labels drawn with a crosshair font, on top of the game's crosshair.
    public static string? HudWithCrosshair(string modDir)
    {
        var custom = Path.Combine(modDir, "custom");
        if (!Directory.Exists(custom))
            return null;
        foreach (var entry in Directory.EnumerateFileSystemEntries(custom).Order(StringComparer.OrdinalIgnoreCase))
        {
            Func<string, string?> read = Directory.Exists(entry)
                ? path => File.Exists(Path.Combine(entry, path)) ? File.ReadAllText(Path.Combine(entry, path)) : null
                : entry.EndsWith(".vpk", StringComparison.OrdinalIgnoreCase)
                    ? path => Vpk.Read(entry, path) is { } bytes ? System.Text.Encoding.UTF8.GetString(bytes) : null
                    : _ => null;
            try
            {
                if (DrawsCrosshair(read, "scripts/hudlayout.res", depth: 0))
                    return Path.GetFileNameWithoutExtension(entry).Replace("_dir", "", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Log.Debug($"HUD layout in {Path.GetFileName(entry)} unreadable: {ex.Message}");
            }
        }
        return null;
    }

    internal static bool DrawsCrosshair(Func<string, string?> read, string path, int depth)
    {
        if (depth > 4 || read(path) is not { } text)
            return false;
        if (CrosshairElement().Matches(text).Any(m => !IsStock(m.Groups["name"].Value) && Shown().IsMatch(m.Groups["body"].Value)))
            return true;
        var folder = Path.GetDirectoryName(path.Replace('\\', '/'))?.Replace('\\', '/') ?? "";
        return Base().Matches(text)
            .Select(m => Normalize(Path.Combine(folder, m.Groups["file"].Value.Replace('\\', '/'))))
            .Any(next => next is not null && DrawsCrosshair(read, next, depth + 1));
    }

    private static bool IsStock(string name) => name.Equals("HudCrosshair", StringComparison.OrdinalIgnoreCase) || name.Equals("HudTFCrosshair", StringComparison.OrdinalIgnoreCase);

    // Resolves .. inside the HUD. A path that climbs out of it is refused.
    private static string? Normalize(string path)
    {
        var parts = new List<string>();
        foreach (var part in path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "..")
            {
                if (parts.Count == 0)
                    return null;
                parts.RemoveAt(parts.Count - 1);
            }
            else if (part != ".")
            {
                parts.Add(part);
            }
        }
        return string.Join('/', parts);
    }

    [GeneratedRegex(@"""?(?<name>\w*(?:crosshair|crosses)\w*)""?\s*\{(?<body>[^{}]*)\}", RegexOptions.IgnoreCase)]
    private static partial Regex CrosshairElement();

    [GeneratedRegex(@"""visible""\s+""1""", RegexOptions.IgnoreCase)]
    private static partial Regex Shown();

    [GeneratedRegex(@"^\s*#base\s+""(?<file>[^""]+)""", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex Base();
}
