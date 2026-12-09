namespace MediaTagFilter.Core;

/// <summary>
/// 打标签按钮相对于当前选择的状态。
/// All 才会高亮，再点一次去掉标签。
/// Partial 或 None 再点一次，只给还没有这个标签的项补上。
/// </summary>
public enum TagMarkState
{
    NoSelection = 0,
    None = 1,
    Partial = 2,
    All = 3
}

public enum TagEditKind
{
    Ignore = 0,
    AddMissing = 1,
    Remove = 2
}

public static class TagSelection
{
    public static TagMarkState Evaluate(int selectedCount, int taggedCount)
    {
        if (selectedCount <= 0)
            return TagMarkState.NoSelection;
        if (taggedCount <= 0)
            return TagMarkState.None;
        if (taggedCount >= selectedCount)
            return TagMarkState.All;
        return TagMarkState.Partial;
    }

    public static TagEditKind Decide(TagMarkState state) => state switch
    {
        TagMarkState.All => TagEditKind.Remove,
        TagMarkState.NoSelection => TagEditKind.Ignore,
        _ => TagEditKind.AddMissing
    };
}
