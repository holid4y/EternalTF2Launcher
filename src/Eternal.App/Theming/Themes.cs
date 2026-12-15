using Avalonia.Media;

namespace Eternal.App.Theming;

public sealed record Theme(
    string Id,
    string Name,
    Color Ground,
    Color Surface,
    Color Raised,
    Color Line,
    Color Ink,
    Color Muted,
    Color Faint,
    Color Accent,
    Color AccentInk)
{
    public static readonly Color Positive = Color.Parse("#8DB255");
    public static readonly Color Warning = Color.Parse("#E7B53B");
    public static readonly Color Danger = Color.Parse("#D2553F");
    private static readonly Color Orange = Color.Parse("#F2913D");
    private static readonly Color DarkOrange = Color.Parse("#9A4409");

    public static IReadOnlyList<Theme> All { get; } =
    [
        new("mann-co", "Mann Co.",
            C("#15110E"), C("#201A16"), C("#2B231E"), C("#3A2F28"),
            C("#EEE4CC"), C("#B9AA90"), C("#988B79"), C("#CF6A32"), C("#1B110A")),
        new("red", "RED",
            C("#160F0E"), C("#221816"), C("#2E201D"), C("#3D2B27"),
            C("#F0E3D4"), C("#BCA899"), C("#9A897B"), C("#C24A3E"), C("#FFF4EC")),
        new("blu", "BLU",
            C("#0F1215"), C("#171C21"), C("#20262D"), C("#2D353E"),
            C("#E3E8EC"), C("#A4AEB8"), C("#848F99"), C("#5B8DB8"), C("#0C141B")),
        new("australium", "Australium",
            C("#14110B"), C("#1F1A11"), C("#2A2317"), C("#3A3120"),
            C("#F1E7CF"), C("#BBAA88"), C("#998B73"), C("#E2B13C"), C("#1A1404")),
        new("carbon", "Carbon",
            C("#111111"), C("#1A1A1A"), C("#242424"), C("#3A3A3A"),
            C("#E8E8E8"), C("#ABABAB"), C("#8C8C8C"), C("#9AA7B8"), C("#111111")),
        new("toxic", "Toxic",
            C("#0F120E"), C("#171B15"), C("#20251D"), C("#2E3529"),
            C("#E6EDDC"), C("#A9B39B"), C("#858F78"), C("#8FC044"), C("#0E1407")),
        new("unusual", "Unusual",
            C("#120F16"), C("#1B1621"), C("#251E2D"), C("#352B40"),
            C("#ECE4F2"), C("#B3A8BF"), C("#90859C"), C("#9A62C6"), C("#FBF4FF")),
        new("minimal", "Minimal",
            C("#F2EFEA"), C("#E8E4DD"), C("#DDD8CF"), C("#CCC6BB"),
            C("#1D1A16"), C("#5B544B"), C("#635C54"), C("#1D1A16"), C("#F2EFEA")),
    ];

    // Eternal Sync is orange in every theme, so it reads the same everywhere.
    public Color Sync => IsLight ? DarkOrange : Orange;

    public bool IsLight => Ground.R + Ground.G + Ground.B > 3 * 128;

    public static Theme Find(string? id)
    {
        var mapped = id switch
        {
            "eternal-classic" => "mann-co",
            "midnight" or "plasma" or "synthwave" => "unusual",
            _ => id,
        };
        return All.FirstOrDefault(t => t.Id == mapped) ?? All[0];
    }

    private static Color C(string hex) => Color.Parse(hex);
}
