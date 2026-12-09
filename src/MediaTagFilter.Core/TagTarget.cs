namespace MediaTagFilter.Core;

/// <summary>
/// 一条标签记录指向文件夹还是文件。两种记录分开放在两个 XML 里。
/// </summary>
public enum TagTarget
{
    Directory = 0,
    File = 1
}
