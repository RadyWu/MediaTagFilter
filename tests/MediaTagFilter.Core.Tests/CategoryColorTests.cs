using System.Xml.Linq;

namespace MediaTagFilter.Core.Tests;

public sealed class CategoryColorTests
{
    [Fact]
    public void New_tags_take_the_category_color_and_ignore_a_per_tag_color()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        store.CreateCategory("旅行");
        store.SetCategoryColor("旅行", "#C74375");

        var first = store.CreateTag("甲", "旅行", "#FFFFFF");
        var second = store.CreateTag("乙", "旅行", "#000000");

        Assert.Equal("#C74375", store.GetCategoryColor("旅行"));
        Assert.Equal("#C74375", store.GetCategoryColor(first.Category));
        Assert.Equal("#C74375", store.GetCategoryColor(second.Category));
        Assert.Equal("#C74375", first.Color);
        Assert.Equal("#C74375", second.Color);

        var reopened = TagStore.Open(temp.Path);
        Assert.Equal("#C74375", reopened.GetCategoryColor("旅行"));
        Assert.Equal("#C74375", reopened.FindById(first.Id)!.Color);
    }

    [Fact]
    public void Uncategorized_tags_share_one_color()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);

        Assert.Equal(ColorCode.Uncategorized, store.GetCategoryColor(""));

        var first = store.CreateTag("甲", "", "#FFFFFF");
        var second = store.CreateTag("乙");
        Assert.Equal(store.GetCategoryColor(""), store.GetCategoryColor(first.Category));
        Assert.Equal(store.GetCategoryColor(""), store.GetCategoryColor(second.Category));

        store.SetCategoryColor("", "#14A3C7");
        var reopened = TagStore.Open(temp.Path);
        Assert.Equal("#14A3C7", reopened.GetCategoryColor(""));
        Assert.Equal("#14A3C7", reopened.GetCategoryColor(null));
    }

    [Fact]
    public void Old_index_gets_a_stable_category_color_without_rewriting_tag_files()
    {
        using var temp = new TempFolder();
        var tagsDir = System.IO.Path.Combine(temp.Path, "tags");
        Directory.CreateDirectory(tagsDir);
        var addressFile = System.IO.Path.Combine(tagsDir, "甲.dirs.xml");
        File.WriteAllText(addressFile, "<addresses version=\"1\"></addresses>");
        var addressBytes = File.ReadAllBytes(addressFile);
        File.WriteAllText(System.IO.Path.Combine(temp.Path, "index.xml"), OldIndex);

        var store = TagStore.Open(temp.Path);

        Assert.Equal("#112233", store.GetCategoryColor("旅行"));
        Assert.Equal("#00FF00", store.GetCategoryColor("人物"));
        Assert.Equal("#FF00AA", store.GetCategoryColor(""));
        Assert.Equal("#AABBCC", store.FindById("33333333-3333-3333-3333-333333333333")!.Color);
        Assert.Equal(addressBytes, File.ReadAllBytes(addressFile));
        Assert.Single(Directory.GetFiles(tagsDir));

        var index = XDocument.Load(System.IO.Path.Combine(temp.Path, "index.xml"));
        var travel = index.Root!.Element("categories")!.Elements("category")
            .Single(node => (string?)node.Attribute("name") == "旅行");
        Assert.Equal("#112233", (string?)travel.Attribute("color"));
        var mismatched = index.Root.Elements("tag")
            .Single(node => (string?)node.Attribute("name") == "丙");
        Assert.Equal("#AABBCC", (string?)mismatched.Attribute("color"));

        mismatched.SetAttributeValue("color", "#FFFFFF");
        index.Save(System.IO.Path.Combine(temp.Path, "index.xml"));

        var reopened = TagStore.Open(temp.Path);
        Assert.Equal("#112233", reopened.GetCategoryColor("旅行"));
        Assert.Equal("#FFFFFF", reopened.FindById("33333333-3333-3333-3333-333333333333")!.Color);
        Assert.Equal("#00FF00", reopened.GetCategoryColor("人物"));
        Assert.Equal("#FF00AA", reopened.GetCategoryColor(""));
    }

    [Fact]
    public void A_tie_uses_the_first_existing_color_and_an_empty_category_uses_the_palette()
    {
        using var temp = new TempFolder();
        File.WriteAllText(System.IO.Path.Combine(temp.Path, "index.xml"), """
            <?xml version="1.0" encoding="utf-8"?>
            <tagIndex version="1">
              <categories>
                <category name="空分类"/>
                <category name="旅行"/>
              </categories>
              <tag id="aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa" name="甲" category="旅行" color="#222222" order="0" directoryFile="甲.dirs.xml" fileFile="甲.files.xml"/>
              <tag id="bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb" name="乙" category="旅行" color="#111111" order="1" directoryFile="乙.dirs.xml" fileFile="乙.files.xml"/>
            </tagIndex>
            """);

        var store = TagStore.Open(temp.Path);

        Assert.Equal(ColorCode.DefaultFor(0), store.GetCategoryColor("空分类"));
        Assert.Equal("#222222", store.GetCategoryColor("旅行"));
        Assert.Equal(ColorCode.Uncategorized, store.GetCategoryColor(""));
    }

    [Fact]
    public void Renaming_a_category_keeps_its_color()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        store.CreateCategory("旅行");
        store.SetCategoryColor("旅行", "#ED7A9E");
        store.CreateTag("甲", "旅行", "#000000");

        store.RenameCategory("旅行", "出游");

        Assert.Equal("#ED7A9E", store.GetCategoryColor("出游"));
        Assert.Equal("#ED7A9E", store.GetCategoryColor(store.GetTags()[0].Category));
        var reopened = TagStore.Open(temp.Path);
        Assert.Equal("#ED7A9E", reopened.GetCategoryColor("出游"));
    }

    private const string OldIndex = """
        <?xml version="1.0" encoding="utf-8"?>
        <tagIndex version="1">
          <categories>
            <category name="旅行"/>
            <category name="人物"/>
          </categories>
          <tag id="11111111-1111-1111-1111-111111111111" name="甲" category="旅行" color="#112233" order="0" directoryFile="甲.dirs.xml" fileFile="甲.files.xml"/>
          <tag id="22222222-2222-2222-2222-222222222222" name="乙" category="旅行" color="#112233" order="1" directoryFile="乙.dirs.xml" fileFile="乙.files.xml"/>
          <tag id="33333333-3333-3333-3333-333333333333" name="丙" category="旅行" color="#AABBCC" order="2" directoryFile="丙.dirs.xml" fileFile="丙.files.xml"/>
          <tag id="44444444-4444-4444-4444-444444444444" name="丁" category="" color="#FF00AA" order="0" directoryFile="丁.dirs.xml" fileFile="丁.files.xml"/>
          <tag id="55555555-5555-5555-5555-555555555555" name="戊" category="人物" color="#00FF00" order="0" directoryFile="戊.dirs.xml" fileFile="戊.files.xml"/>
        </tagIndex>
        """;
}
