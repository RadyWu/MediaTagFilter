namespace MediaTagFilter.Core;

public static class ColorCode
{
    private static readonly string[] Palette =
    [
        "#C74375", "#ED7A9E", "#F7CAC9", "#BF1932", "#964F4C", "#FF6F61",
        "#DD4124", "#B55A30", "#A47864", "#EC935E", "#FFBE98", "#FFB81C",
        "#F0C05A", "#F5DF4D", "#8C8A2E", "#C0D725", "#88B04B", "#4CBB17",
        "#A0CFA8", "#71EEB8", "#009473", "#7BC4C4", "#14A3C7", "#006A8E",
        "#92A8D1", "#307FE2", "#5A5B9F", "#A888D8", "#8246AF", "#AD5E99"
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
            throw new TagStoreException("颜色格式应为 #RRGGBB，例如 #C74375。");
        return normalized;
    }
}
