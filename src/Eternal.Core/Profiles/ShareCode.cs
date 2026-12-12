using System.IO.Compression;
using System.Text;

namespace Eternal.Core.Profiles;

public static class ShareCode
{
    public const string Prefix = "ETERNAL1:";
    private const int MaxChars = 256 * 1024;
    private const int MaxJsonBytes = 1024 * 1024;

    public static string Encode(Profile profile) => Pack(Prefix, ProfileStore.ToJson(profile));

    public static ProfileImport Decode(string code)
    {
        var json = Unpack(Prefix, code, "setup");
        try
        {
            return ProfileStore.FromText(json, "Shared setup");
        }
        catch (System.Text.Json.JsonException ex)
        {
            throw new InvalidDataException("That code doesn't hold a setup.", ex);
        }
    }

    internal static string Pack(string prefix, string json)
    {
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
            deflate.Write(Encoding.UTF8.GetBytes(json));
        return prefix + Convert.ToBase64String(packed.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    // The JSON inside a code made by Pack. What names it in the errors.
    internal static string Unpack(string prefix, string code, string what)
    {
        var text = new string(code.Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"That isn't an Eternal {what} code. Codes start with {prefix}");
        if (text.Length > MaxChars)
            throw new InvalidDataException($"That code is far longer than any {what}.");

        var body = text[prefix.Length..].Replace('-', '+').Replace('_', '/');
        body = body.PadRight(body.Length + (4 - body.Length % 4) % 4, '=');
        byte[]? json;
        try
        {
            json = Inflate(Convert.FromBase64String(body));
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException)
        {
            throw new InvalidDataException("That code is incomplete or was changed along the way.", ex);
        }
        return json is null
            ? throw new InvalidDataException($"That code unpacks to far more than any {what}.")
            : Encoding.UTF8.GetString(json);
    }

    private static byte[]? Inflate(byte[] packed)
    {
        using var input = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buffer = new byte[16384];
        int n;
        while ((n = input.Read(buffer)) > 0)
        {
            if (output.Length + n > MaxJsonBytes)
                return null;
            output.Write(buffer, 0, n);
        }
        return output.ToArray();
    }
}
