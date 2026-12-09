namespace MediaTagFilter.Core;

/// <summary>
/// 只处理 Windows 盘符路径。不调用系统的 Path.GetFullPath，
/// 这样地址规则在任何系统上的测试结果都和在 Windows 上一致。
/// </summary>
public static class WindowsPath
{
    public static bool IsAbsolute(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length < 3)
            return false;

        return IsDriveLetter(path[0])
            && path[1] == ':'
            && (path[2] == '\\' || path[2] == '/');
    }

    public static bool IsDriveRoot(string normalizedFull)
        => normalizedFull.Length == 3
           && IsDriveLetter(normalizedFull[0])
           && normalizedFull[1] == ':'
           && normalizedFull[2] == '\\';

    /// <summary>
    /// 得到形如 <c>E:\照片\日落</c> 的路径。盘符根目录保持 <c>E:\</c>。
    /// </summary>
    public static string NormalizeFull(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new TagStoreException("路径是空的。");

        var text = path.Trim().Replace('/', '\\');
        if (!IsAbsolute(text))
            throw new TagStoreException("需要带盘符的完整路径。");

        var drive = char.ToUpperInvariant(text[0]);
        var segments = new List<string>();
        foreach (var part in text[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".")
                continue;
            if (part == "..")
            {
                if (segments.Count == 0)
                    throw new TagStoreException("路径走出了磁盘根目录。");
                segments.RemoveAt(segments.Count - 1);
                continue;
            }

            if (part.Contains(':'))
                throw new TagStoreException("路径无效。");

            segments.Add(part);
        }

        if (segments.Count == 0)
            return $"{drive}:\\";

        return $"{drive}:\\" + string.Join('\\', segments);
    }

    public static string NormalizeRelative(string? path)
    {
        var raw = (path ?? "").Replace('/', '\\').Trim();
        if (raw.Length == 0)
            return "";

        if (IsAbsolute(raw) || raw.Contains(':'))
            throw new TagStoreException("地址里不能写盘符。");

        var segments = new List<string>();
        foreach (var part in raw.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".")
                continue;
            if (part == "..")
                throw new TagStoreException("地址里不能包含 .. 。");
            segments.Add(part);
        }

        return string.Join('\\', segments);
    }

    public static bool IsUnder(string full, string root)
    {
        if (full.Equals(root, StringComparison.OrdinalIgnoreCase))
            return true;

        var prefix = root.EndsWith('\\') ? root : root + "\\";
        return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    public static string RelativeTo(string full, string root)
    {
        if (full.Equals(root, StringComparison.OrdinalIgnoreCase))
            return "";

        var prefixLength = root.EndsWith('\\') ? root.Length : root.Length + 1;
        if (prefixLength > full.Length)
            throw new TagStoreException("路径不在这个磁盘上。");

        return full[prefixLength..];
    }

    public static string FileName(string path)
    {
        var trimmed = path.Replace('/', '\\').TrimEnd('\\');
        var index = trimmed.LastIndexOf('\\');
        if (index < 0 || index >= trimmed.Length - 1)
            return trimmed;
        return trimmed[(index + 1)..];
    }

    private static bool IsDriveLetter(char c)
        => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z';
}
