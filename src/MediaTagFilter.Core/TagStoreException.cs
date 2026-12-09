namespace MediaTagFilter.Core;

/// <summary>
/// 标签库读写失败。消息可以直接显示给使用者。失败时不应覆盖还完好的文件。
/// </summary>
public sealed class TagStoreException : Exception
{
    public TagStoreException(string message)
        : base(message)
    {
    }

    public TagStoreException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
