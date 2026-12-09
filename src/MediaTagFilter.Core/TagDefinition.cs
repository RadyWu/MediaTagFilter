namespace MediaTagFilter.Core;

/// <summary>
/// 主索引里的一条标签。标签分类和显示顺序放在这里。Color 仍会写在标签上，画面不使用它，颜色以分类为准。目录和文件地址在另外两个 XML 里。
/// </summary>
public sealed record TagDefinition(
    string Id,
    string Name,
    string Category,
    string Color,
    string DirectoryFileName,
    string FileFileName,
    int Order = 0);
