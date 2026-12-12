namespace Eternal.Core.Inventory;

public static class ItemQualities
{
    // Every quality an item can have, as Steam names them, most common first.
    public static IReadOnlyList<string> All { get; } =
    [
        "Unique", "Strange", "Unusual", "Vintage", "Genuine", "Haunted", "Collector's", "Decorated Weapon", "Community", "Self-Made", "Valve", "Normal",
    ];

    // The full list, followed by anything Steam sent that isn't on it.
    public static IReadOnlyList<string> WithFound(IEnumerable<string> found) =>
        [.. All, .. found.Except(All).Distinct().Order(StringComparer.Ordinal)];
}
