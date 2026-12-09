namespace MediaTagFilter.Core.Tests;

public sealed class RulesTests
{
    [Fact]
    public void Tag_selection_adds_missing_items_and_removes_only_when_all_have_the_tag()
    {
        Assert.Equal(TagMarkState.NoSelection, TagSelection.Evaluate(0, 0));
        Assert.Equal(TagMarkState.None, TagSelection.Evaluate(3, 0));
        Assert.Equal(TagMarkState.Partial, TagSelection.Evaluate(3, 1));
        Assert.Equal(TagMarkState.All, TagSelection.Evaluate(3, 3));

        Assert.Equal(TagEditKind.Ignore, TagSelection.Decide(TagMarkState.NoSelection));
        Assert.Equal(TagEditKind.AddMissing, TagSelection.Decide(TagMarkState.None));
        Assert.Equal(TagEditKind.AddMissing, TagSelection.Decide(TagMarkState.Partial));
        Assert.Equal(TagEditKind.Remove, TagSelection.Decide(TagMarkState.All));
    }

    [Fact]
    public void Groups_put_the_empty_category_last()
    {
        var tags = new[]
        {
            new TagDefinition("1", "alpha", "trip", "#000000", "alpha.dirs.xml", "alpha.files.xml", 0),
            new TagDefinition("2", "beta", "trip", "#000000", "beta.dirs.xml", "beta.files.xml", 1),
            new TagDefinition("3", "other", "", "#000000", "other.dirs.xml", "other.files.xml", 0)
        };

        var groups = TagGrouping.Group(["trip"], tags);

        Assert.Equal(["trip", ""], groups.Select(group => group.Category));
        Assert.Equal(["alpha", "beta"], groups[0].Tags.Select(tag => tag.Name));
        Assert.Equal(["other"], groups[1].Tags.Select(tag => tag.Name));
    }

    [Theory]
    [InlineData("a.jpg", true)]
    [InlineData(@"E:\照片\IMG.JPEG", true)]
    [InlineData("clip.MP4", true)]
    [InlineData("raw.NEF", true)]
    [InlineData("notes.txt", false)]
    [InlineData("readme", false)]
    public void Media_extensions_cover_photos_and_videos(string path, bool expected)
    {
        Assert.Equal(expected, MediaFileTypes.IsMediaFile(path));
    }

    [Fact]
    public void Rows_chunk_to_the_column_count()
    {
        var items = new[] { "a", "b", "c", "d", "e" };
        Assert.Equal(3, RowLayout.ColumnsForWidth(500, 156));
        Assert.Equal(1, RowLayout.ColumnsForWidth(100, 156));

        var rows = RowLayout.Chunk(items, 2);
        Assert.Equal(3, rows.Count);
        Assert.Equal(["a", "b"], rows[0]);
        Assert.Equal(["e"], rows[2]);
    }

    [Fact]
    public void New_tag_palette_has_the_thirty_approved_colors()
    {
        Assert.Equal(30, ColorCode.Suggestions.Count);
        Assert.Equal("#C74375", ColorCode.Suggestions[0]);
        Assert.Equal("#AD5E99", ColorCode.Suggestions[29]);
        Assert.Equal("#C74375", ColorCode.DefaultFor(0));
    }

    [Fact]
    public void Version_is_declared_only_in_directory_build_props()
    {
        var root = FindRepositoryRoot();
        var props = File.ReadAllText(System.IO.Path.Combine(root, "Directory.Build.props"));
        Assert.Contains("<Version>0.1.5</Version>", props);

        foreach (var project in Directory.GetFiles(root, "*.csproj", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(project);
            Assert.DoesNotContain("<Version>", text);
        }

        var changelog = File.ReadAllText(System.IO.Path.Combine(root, "CHANGELOG.md"));
        Assert.Contains("## [0.1.5]", changelog);
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(System.IO.Path.Combine(dir.FullName, "Directory.Build.props")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
