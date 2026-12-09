namespace MediaTagFilter.Core.Tests;

public sealed class ExplorerSortTests
{
    [Fact]
    public void Day_numbers_sort_like_explorer()
    {
        var names = new[]
        {
            "2026年11月30日 傍晚",
            "2026年11月4日 早上",
            "2026年11月10日 中午"
        };

        var ordered = names.OrderBy(name => name, ExplorerSort.Comparer).ToArray();

        Assert.Equal(
            ["2026年11月4日 早上", "2026年11月10日 中午", "2026年11月30日 傍晚"],
            ordered);
    }

    [Fact]
    public void Month_numbers_sort_like_explorer()
    {
        var names = new[] { "2026年12月", "2026年1月", "2026年2月" };
        var ordered = names.OrderBy(name => name, ExplorerSort.Comparer).ToArray();
        Assert.Equal(["2026年1月", "2026年2月", "2026年12月"], ordered);
        Assert.True(ExplorerSort.Compare("11月4日", "11月10日") < 0);
        Assert.True(ExplorerSort.Compare("11月10日", "11月30日") < 0);
        Assert.True(ExplorerSort.Compare("1月", "12月") < 0);
    }

    [Fact]
    public void File_names_put_2_before_10()
    {
        var names = new[] { "IMG_10.jpg", "IMG_2.jpg", "IMG_1.jpg" };
        var ordered = names.OrderBy(name => name, ExplorerSort.Comparer).ToArray();
        Assert.Equal(["IMG_1.jpg", "IMG_2.jpg", "IMG_10.jpg"], ordered);
    }

    [Fact]
    public void Managed_rules_match_the_shell_on_windows()
    {
        var samples = new[]
        {
            "2026年11月4日",
            "2026年11月10日",
            "2026年11月30日",
            "2026年1月",
            "2026年12月",
            "IMG_2.jpg",
            "IMG_10.jpg"
        };

        foreach (var left in samples)
        {
            foreach (var right in samples)
            {
                var managed = ExplorerSort.CompareLogical(left, right);
                var actual = ExplorerSort.Compare(left, right);
                Assert.Equal(Math.Sign(managed), Math.Sign(actual));
            }
        }
    }
}
