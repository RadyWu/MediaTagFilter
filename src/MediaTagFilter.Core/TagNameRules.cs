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
}
