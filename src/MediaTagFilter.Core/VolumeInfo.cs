namespace MediaTagFilter.Core;

/// <summary>
/// 当前插着的一块磁盘。<paramref name="Root"/> 是现在的盘符根目录，例如 E:\。序列号不随盘符改变。
/// </summary>
public sealed record VolumeInfo(string Serial, string Root, string Label);
