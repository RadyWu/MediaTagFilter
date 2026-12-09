namespace MediaTagFilter.Core.Tests;

public sealed class CategoryOrderTests
{
    [Fact]
    public void Category_order_and_tag_order_are_stored_in_the_index()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        store.CreateCategory("人物");
        store.CreateCategory("旅行");
        var first = store.CreateTag("甲", "旅行", "#112233");
        var second = store.CreateTag("乙", "旅行", "#445566");

        store.MoveCategoryBefore("旅行", "人物");
        store.MoveTag(second.Id, "旅行", 0);

        var reopened = TagStore.Open(temp.Path);
        Assert.Equal(["旅行", "人物"], reopened.GetCategories());
        Assert.Equal(["乙", "甲"], reopened.GetTags().Select(tag => tag.Name));

        var index = File.ReadAllText(System.IO.Path.Combine(temp.Path, "index.xml"));
        var travel = index.IndexOf("旅行", StringComparison.Ordinal);
        var people = index.IndexOf("人物", StringComparison.Ordinal);
        Assert.True(travel >= 0 && travel < people);
        Assert.Contains("order=\"0\"", index);
    }

    [Fact]
    public void Deleting_a_category_moves_tags_to_uncategorized_without_touching_address_files()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        store.CreateCategory("旅行");
        var tag = store.CreateTag("风景", "旅行", "#010203");
        store.AddAddresses(tag.Id, TagTarget.File, [new MediaAddress("AABBCCDD", "a.jpg")]);
        var filePath = System.IO.Path.Combine(temp.Path, "tags", tag.FileFileName);
        var before = File.ReadAllBytes(filePath);

        store.DeleteCategory("旅行");

        Assert.Empty(store.GetCategories());
        Assert.Equal("", store.FindById(tag.Id)!.Category);
        Assert.Equal(before, File.ReadAllBytes(filePath));
        Assert.DoesNotContain("<category ", File.ReadAllText(System.IO.Path.Combine(temp.Path, "index.xml")));
    }

    [Fact]
    public void Dragging_a_tag_onto_another_category_only_changes_the_index()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        store.CreateCategory("旅行");
        store.CreateCategory("人物");
        var tag = store.CreateTag("风景", "", "#ABCDEF");
        var path = System.IO.Path.Combine(temp.Path, "tags", tag.FileFileName);
        var before = File.ReadAllBytes(path);

        store.MoveTag(tag.Id, "人物", 0);

        Assert.Equal("人物", store.FindById(tag.Id)!.Category);
        Assert.Equal(before, File.ReadAllBytes(path));
    }
}
