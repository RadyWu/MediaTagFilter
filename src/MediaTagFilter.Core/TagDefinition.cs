namespace MediaTagFilter.Core;

/// <summary>
/// 主索引里的一条标签。颜色、标签分类和显示顺序只放在这里。目录和文件地址在另外两个 XML 里。
/// </summary>
public sealed record TagDefinition(
    string Id,
    string Name,
    string Category,
    string Color,
    string DirectoryFileName,
    string FileFileName,
    int Order = 0);
