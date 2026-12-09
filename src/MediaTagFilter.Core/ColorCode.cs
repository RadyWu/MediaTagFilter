namespace MediaTagFilter.Core;

public static class ColorCode
{
    private static readonly string[] Palette =
    [
        "#2563EB", "#DC2626", "#059669", "#D97706",
        "#7C3AED", "#DB2777", "#0891B2", "#4F46E5",
        "#65A30D", "#EA580C", "#0F766E", "#BE123C"
    ];

    public static IReadOnlyList<string> Suggestions => Palette;

    public static string DefaultFor(int index)
        => Palette[Math.Abs(index) % Palette.Length];

    public static bool TryNormalize(string? color, out string normalized)
    {
        normalized = "";
        if (string.IsNullOrWhiteSpace(color))
            return false;

        var text = color.Trim();
        if (text.StartsWith('#'))
            text = text[1..];
        if (text.Length != 6)
            return false;

        foreach (var c in text)
        {
            if (!Uri.IsHexDigit(c))
                return false;
        }

        normalized = "#" + text.ToUpperInvariant();
        return true;
    }

    public static string Normalize(string? color)
    {
        if (!TryNormalize(color, out var normalized))
            throw new TagStoreException("颜色格式应为 #RRGGBB，例如 #2563EB。");
        return normalized;
    }
}
