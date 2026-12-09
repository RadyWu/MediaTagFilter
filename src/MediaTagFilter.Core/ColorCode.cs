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

    /// <summary>
    /// 没有分类的标签共用的默认颜色。偏中性，深色界面上用白字仍看得清。
    /// </summary>
    public const string Uncategorized = "#71717A";

    public static IReadOnlyList<string> Suggestions => Palette;

    public static string DefaultFor(int index)
        => Palette[Math.Abs(index) % Palette.Length];

    /// <summary>
    /// 从一组已有颜色里选出分类颜色。出现次数最多的优先；次数相同则用先出现的那个。
    /// 没有可用颜色时，按序号从 30 色色板里取。
    /// </summary>
    public static string ChooseForGroup(IEnumerable<string?> colors, int paletteIndex)
    {
        var counts = new List<(string Color, int Count)>();
        foreach (var raw in colors)
        {
            if (!TryNormalize(raw, out var color))
                continue;

            var found = -1;
            for (var i = 0; i < counts.Count; i++)
            {
                if (counts[i].Color.Equals(color, StringComparison.OrdinalIgnoreCase))
                {
                    found = i;
                    break;
                }
            }

            if (found < 0)
                counts.Add((color, 1));
            else
                counts[found] = (color, counts[found].Count + 1);
        }

        if (counts.Count == 0)
            return DefaultFor(paletteIndex);

        var best = 0;
        for (var i = 1; i < counts.Count; i++)
        {
            if (counts[i].Count > counts[best].Count)
                best = i;
        }

        return counts[best].Color;
    }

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
