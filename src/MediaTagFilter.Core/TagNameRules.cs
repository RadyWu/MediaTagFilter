namespace MediaTagFilter.Core;

public static class TagNameRules
{
    public const int MaxLength = 40;

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static string Normalize(string? name)
    {
        if (name == null)
            throw new TagStoreException("请输入标签名称。");

        var trimmed = name.Trim();
        if (trimmed.Length == 0)
            throw new TagStoreException("请输入标签名称。");
        if (trimmed.Length > MaxLength)
            throw new TagStoreException($"标签名称不能超过 {MaxLength} 个字符。");
        if (trimmed.EndsWith('.') || trimmed.EndsWith(' '))
            throw new TagStoreException("标签名称不能以空格或句点结尾。");

        foreach (var c in trimmed)
        {
            if (char.IsControl(c) || "\\/:*?\"<>|".Contains(c))
                throw new TagStoreException("标签名称不能包含 \\ / : * ? \" < > | 或控制字符。");
        }

        if (Reserved.Contains(trimmed))
            throw new TagStoreException("这个名称是 Windows 保留名称，请换一个。");

        return trimmed;
    }

    /// <summary>
    /// 标签上的分类。空字符串表示未分类。
    /// </summary>
    public static string NormalizeCategory(string? category)
    {
        var text = (category ?? "").Trim();
        if (text.Length > MaxLength)
            throw new TagStoreException($"标签分类不能超过 {MaxLength} 个字符。");
        if (text.IndexOfAny(['\r', '\n', '\t']) >= 0)
            throw new TagStoreException("标签分类不能包含换行。");
        return text;
    }

    public static string NormalizeCategoryName(string? category)
    {
        var text = NormalizeCategory(category);
        if (text.Length == 0)
            throw new TagStoreException("请输入标签分类名称。");
        if (text == "未分类")
            throw new TagStoreException("「未分类」用来放没有分类的标签，不能当作分类名称。");
        return text;
    }
}
