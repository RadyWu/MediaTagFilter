namespace MediaTagFilter.Core;

/// <summary>
/// 主索引里的一条标签。颜色和上级分类只放在这里。目录和文件地址在另外两个 XML 里。
/// </summary>
public sealed record TagDefinition(
    string Id,
    string Name,
    string Category,
    string Color,
    string DirectoryFileName,
    string FileFileName);
