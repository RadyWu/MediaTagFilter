namespace MediaTagFilter.Core;

/// <summary>
/// 文件窗格只列出照片和视频（含常见相机原始格式）。其他文件不显示。
/// </summary>
public static class MediaFileTypes
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".gif", ".bmp", ".dib", ".webp",
        ".tif", ".tiff", ".heic", ".heif", ".ico",
        ".dng", ".nef", ".cr2", ".cr3", ".arw", ".orf", ".rw2", ".raf", ".pef", ".srw",
        ".mp4", ".m4v", ".mov", ".avi", ".mkv", ".wmv", ".webm", ".mpg", ".mpeg",
        ".3gp", ".flv", ".mts", ".m2ts", ".ts", ".mod"
    };

    public static bool IsMediaFile(string path)
    {
        var extension = ExtensionOf(path);
        return extension.Length > 0 && Extensions.Contains(extension);
    }

    public static string ExtensionOf(string path)
    {
        var slash = Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/'));
        var name = slash >= 0 ? path[(slash + 1)..] : path;
        var dot = name.LastIndexOf('.');
        if (dot <= 0 || dot == name.Length - 1)
            return "";
        return name[dot..];
    }
}
