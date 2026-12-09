namespace MediaTagFilter.Core;

public sealed record TagGroup(string Category, IReadOnlyList<TagDefinition> Tags);

/// <summary>
/// 按已保存的标签分类顺序分组。分类内的标签保持传入顺序。没有分类的标签放在最后的「未分类」。
/// </summary>
public static class TagGrouping
{
    public static IReadOnlyList<TagGroup> Group(IReadOnlyList<string> categories, IReadOnlyList<TagDefinition> tags)
    {
        var groups = new List<TagGroup>();
        foreach (var category in categories)
        {
            if (category.Length == 0)
                continue;
            groups.Add(new TagGroup(category, tags.Where(tag => tag.Category == category).ToList()));
        }

        groups.Add(new TagGroup("", tags.Where(tag => string.IsNullOrEmpty(tag.Category)).ToList()));
        return groups;
    }
}
