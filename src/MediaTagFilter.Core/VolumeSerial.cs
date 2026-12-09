namespace MediaTagFilter.Core;

/// <summary>
/// 卷序列号固定写成 8 位大写十六进制，不带连字符。Windows 的 vol 命令显示成 XXXX-XXXX，两种写法都认。
/// </summary>
public static class VolumeSerial
{
    public static string Format(uint serial) => serial.ToString("X8");

    public static bool TryNormalize(string? text, out string serial)
    {
        serial = "";
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var compact = text.Trim().Replace("-", "").Replace(" ", "");
        if (compact.Length != 8)
            return false;

        foreach (var c in compact)
        {
            if (!Uri.IsHexDigit(c))
                return false;
        }

        serial = compact.ToUpperInvariant();
        return true;
    }

    public static string Normalize(string? text)
    {
        if (!TryNormalize(text, out var serial))
            throw new TagStoreException("卷序列号无效。应为 8 位十六进制，例如 A1B2C3D4。");
        return serial;
    }
}
