namespace MediaTagFilter.Core;

public sealed record TagGroup(string Category, IReadOnlyList<TagDefinition> Tags);

/// <summary>
/// 按上级分类分组。分类是自由填写的一层名称，不是另一个标签。空分类排在最后。
/// </summary>
public static class TagGrouping
{
    public static IReadOnlyList<TagGroup> Group(IReadOnlyList<TagDefinition> tags)
    {
        return tags
            .GroupBy(tag => tag.Category ?? "")
            .OrderBy(group => group.Key.Length == 0 ? 1 : 0)
            .ThenBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(group => new TagGroup(
                group.Key,
                group.OrderBy(tag => tag.Name, StringComparer.CurrentCultureIgnoreCase).ToList()))
            .ToList();
    }
}
