using System.Xml.Linq;

namespace MediaTagFilter.Core.Tests;

public sealed class TagStoreTests
{
    [Fact]
    public void Open_creates_empty_index_without_builtin_tags()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);

        Assert.Empty(store.GetTags());
        var index = File.ReadAllText(System.IO.Path.Combine(temp.Path, "index.xml"));
        Assert.Contains("<tagIndex", index);
        Assert.DoesNotContain("<tag ", index);
        Assert.Empty(Directory.GetFiles(System.IO.Path.Combine(temp.Path, "tags")));
    }

    [Fact]
    public void Create_writes_index_and_two_address_files()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);

        var tag = store.CreateTag(" 风景 ");

        Assert.Equal("风景", tag.Name);
        Assert.Equal("", tag.Category);
        Assert.StartsWith("#", tag.Color);
        Assert.Equal("风景.dirs.xml", tag.DirectoryFileName);
        Assert.Equal("风景.files.xml", tag.FileFileName);

        var tagsDir = System.IO.Path.Combine(temp.Path, "tags");
        var dirFile = System.IO.Path.Combine(tagsDir, "风景.dirs.xml");
        var fileFile = System.IO.Path.Combine(tagsDir, "风景.files.xml");
        Assert.True(File.Exists(dirFile));
        Assert.True(File.Exists(fileFile));
        Assert.Equal("addresses", XDocument.Load(dirFile).Root!.Name.LocalName);
        Assert.Empty(XDocument.Load(dirFile).Root!.Elements());
        var bytes = File.ReadAllBytes(dirFile);
        Assert.True(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);

        var index = File.ReadAllText(System.IO.Path.Combine(temp.Path, "index.xml"));
        Assert.Contains("风景", index);
        Assert.Contains(tag.Id, index);
        Assert.Contains("风景.dirs.xml", index);
        Assert.Contains("风景.files.xml", index);
    }

    [Fact]
    public void Open_does_not_parse_address_files()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        var tag = store.CreateTag("风景");
        store.AddAddresses(tag.Id, TagTarget.File, [new MediaAddress("AABBCCDD", @"照片\a.jpg")]);

        var filePath = System.IO.Path.Combine(temp.Path, "tags", tag.FileFileName);
        File.WriteAllText(filePath, "this is not xml");

        var reopened = TagStore.Open(temp.Path);
        Assert.Single(reopened.GetTags());
        Assert.Equal("风景", reopened.GetTags()[0].Name);
        Assert.Throws<TagStoreException>(() => reopened.GetAddresses(tag.Id, TagTarget.File));
    }

    [Fact]
    public void Corrupt_index_is_not_overwritten()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        store.CreateTag("风景");
        var indexPath = System.IO.Path.Combine(temp.Path, "index.xml");
        File.WriteAllText(indexPath, "<not-an-index>");

        var error = Assert.Throws<TagStoreException>(() => TagStore.Open(temp.Path));
        Assert.Contains("没有覆盖", error.Message);
        Assert.Equal("<not-an-index>", File.ReadAllText(indexPath));
    }

    [Fact]
    public void Rename_updates_index_and_filenames_without_changing_addresses()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        var tag = store.CreateTag("风景");
        var address = new MediaAddress("AABBCCDD", @"旅行\日落.jpg");
        store.AddAddresses(tag.Id, TagTarget.Directory, [new MediaAddress("AABBCCDD", @"旅行")]);
        store.AddAddresses(tag.Id, TagTarget.File, [address]);

        var oldDir = System.IO.Path.Combine(temp.Path, "tags", "风景.dirs.xml");
        var oldFile = System.IO.Path.Combine(temp.Path, "tags", "风景.files.xml");
        var dirBytes = File.ReadAllBytes(oldDir);
        var fileBytes = File.ReadAllBytes(oldFile);

        store.RenameTag(tag.Id, "山水");

        Assert.False(File.Exists(oldDir));
        Assert.False(File.Exists(oldFile));
        var newDir = System.IO.Path.Combine(temp.Path, "tags", "山水.dirs.xml");
        var newFile = System.IO.Path.Combine(temp.Path, "tags", "山水.files.xml");
        Assert.Equal(dirBytes, File.ReadAllBytes(newDir));
        Assert.Equal(fileBytes, File.ReadAllBytes(newFile));

        var renamed = store.FindById(tag.Id);
        Assert.NotNull(renamed);
        Assert.Equal("山水", renamed!.Name);
        Assert.Equal([address], store.GetAddresses(tag.Id, TagTarget.File));

        var reopened = TagStore.Open(temp.Path);
        Assert.Equal("山水", reopened.FindById(tag.Id)!.Name);
        Assert.Equal([address], reopened.GetAddresses(tag.Id, TagTarget.File));
    }

    [Fact]
    public void Rename_is_case_only_safe()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        var tag = store.CreateTag("Trip");
        store.AddAddresses(tag.Id, TagTarget.File, [new MediaAddress("AABBCCDD", "a.jpg")]);

        store.RenameTag(tag.Id, "trip");

        Assert.Equal("trip", store.FindById(tag.Id)!.Name);
        Assert.True(File.Exists(System.IO.Path.Combine(temp.Path, "tags", "trip.files.xml")));
        Assert.Single(store.GetAddresses(tag.Id, TagTarget.File));
    }

    [Fact]
    public void Delete_removes_index_entry_and_both_files_only()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        var keep = store.CreateTag("人物");
        var drop = store.CreateTag("风景");
        store.AddAddresses(drop.Id, TagTarget.File, [new MediaAddress("AABBCCDD", "a.jpg")]);
        var keepFile = System.IO.Path.Combine(temp.Path, "tags", keep.FileFileName);

        store.DeleteTag(drop.Id);

        Assert.Null(store.FindById(drop.Id));
        Assert.NotNull(store.FindById(keep.Id));
        Assert.False(File.Exists(System.IO.Path.Combine(temp.Path, "tags", "风景.dirs.xml")));
        Assert.False(File.Exists(System.IO.Path.Combine(temp.Path, "tags", "风景.files.xml")));
        Assert.True(File.Exists(keepFile));
        Assert.DoesNotContain("风景", File.ReadAllText(System.IO.Path.Combine(temp.Path, "index.xml")));
    }

    [Fact]
    public void Color_and_category_only_change_the_index()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        var tag = store.CreateTag("风景");
        store.AddAddresses(tag.Id, TagTarget.Directory, [new MediaAddress("AABBCCDD", "旅行")]);
        store.AddAddresses(tag.Id, TagTarget.File, [new MediaAddress("AABBCCDD", @"旅行\a.jpg")]);
        var dirPath = System.IO.Path.Combine(temp.Path, "tags", tag.DirectoryFileName);
        var filePath = System.IO.Path.Combine(temp.Path, "tags", tag.FileFileName);
        var dirBytes = File.ReadAllBytes(dirPath);
        var fileBytes = File.ReadAllBytes(filePath);

        store.SetCategory(tag.Id, " 外出 ");
        store.SetCategoryColor("外出", "#ab12cd");

        Assert.Equal(dirBytes, File.ReadAllBytes(dirPath));
        Assert.Equal(fileBytes, File.ReadAllBytes(filePath));
        var updated = store.FindById(tag.Id)!;
        Assert.Equal(tag.Color, updated.Color);
        Assert.Equal("外出", updated.Category);
        Assert.Equal("#AB12CD", store.GetCategoryColor(updated.Category));

        var index = File.ReadAllText(System.IO.Path.Combine(temp.Path, "index.xml"));
        Assert.Contains("#AB12CD", index);
        Assert.Contains("外出", index);
        Assert.DoesNotContain("a.jpg", index);
    }

    [Fact]
    public void Directory_and_file_addresses_stay_in_separate_files()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        var tag = store.CreateTag("风景");
        var directory = new MediaAddress("AABBCCDD", "旅行");
        var file = new MediaAddress("AABBCCDD", @"旅行\日落.jpg");

        store.AddAddresses(tag.Id, TagTarget.Directory, [directory]);
        store.AddAddresses(tag.Id, TagTarget.File, [file]);

        Assert.Equal([directory], store.GetAddresses(tag.Id, TagTarget.Directory));
        Assert.Equal([file], store.GetAddresses(tag.Id, TagTarget.File));

        var dirXml = File.ReadAllText(System.IO.Path.Combine(temp.Path, "tags", tag.DirectoryFileName));
        var fileXml = File.ReadAllText(System.IO.Path.Combine(temp.Path, "tags", tag.FileFileName));
        Assert.Contains("旅行", dirXml);
        Assert.DoesNotContain("日落.jpg", dirXml);
        Assert.Contains("日落.jpg", fileXml);
        Assert.DoesNotMatch("[A-Za-z]:\\\\", dirXml);
        Assert.DoesNotMatch("[A-Za-z]:\\\\", fileXml);
        Assert.Contains("AABBCCDD", fileXml);
    }

    [Fact]
    public void Adding_the_same_address_twice_does_not_duplicate_it()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        var tag = store.CreateTag("风景");
        var address = new MediaAddress("aabb-ccdd", @"Photos\A & B\图片.jpg");

        store.AddAddresses(tag.Id, TagTarget.File, [address]);
        store.AddAddresses(tag.Id, TagTarget.File, [new MediaAddress("AABBCCDD", @"photos\a & b\图片.jpg")]);

        Assert.Single(store.GetAddresses(tag.Id, TagTarget.File));
        var xml = File.ReadAllText(System.IO.Path.Combine(temp.Path, "tags", tag.FileFileName));
        Assert.Contains("A &amp; B", xml);
        Assert.Contains("图片.jpg", xml);
    }

    [Fact]
    public void Remove_deletes_only_the_requested_address()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        var tag = store.CreateTag("风景");
        var keep = new MediaAddress("AABBCCDD", "keep.jpg");
        var drop = new MediaAddress("AABBCCDD", "drop.jpg");
        store.AddAddresses(tag.Id, TagTarget.File, [keep, drop]);

        store.RemoveAddresses(tag.Id, TagTarget.File, [drop]);

        Assert.Equal([keep], store.GetAddresses(tag.Id, TagTarget.File));
        Assert.False(store.Contains(tag.Id, TagTarget.File, drop));
    }

    [Fact]
    public void Query_uses_and_logic_and_empty_selection_unions_directories()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        var scenery = store.CreateTag("风景");
        var people = store.CreateTag("人物");
        var both = new MediaAddress("AABBCCDD", "both");
        var onlyScenery = new MediaAddress("AABBCCDD", "scenery");
        var onlyPeople = new MediaAddress("AABBCCDD", "people");
        store.AddAddresses(scenery.Id, TagTarget.Directory, [both, onlyScenery]);
        store.AddAddresses(people.Id, TagTarget.Directory, [both, onlyPeople]);

        var intersection = store.Query(TagTarget.Directory, [scenery.Id, people.Id], unionWhenEmpty: true);
        Assert.Equal([both], intersection);

        var union = store.Query(TagTarget.Directory, [], unionWhenEmpty: true);
        Assert.Equal(3, union.Count);
        Assert.Contains(both, union);
        Assert.Contains(onlyScenery, union);
        Assert.Contains(onlyPeople, union);

        var files = store.Query(TagTarget.File, [scenery.Id], unionWhenEmpty: true);
        Assert.Empty(files);
    }

    [Fact]
    public void Missing_path_stays_in_the_store_but_is_not_resolved()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        var tag = store.CreateTag("风景");
        var address = new MediaAddress("AABBCCDD", @"旅行\已删除");
        store.AddAddresses(tag.Id, TagTarget.Directory, [address]);

        var map = VolumeMap.FromVolumes([new VolumeInfo("AABBCCDD", @"F:\", "照片")]);
        Assert.Null(AddressResolver.TryResolveExisting(address, map, _ => false));
        Assert.Equal([address], store.GetAddresses(tag.Id, TagTarget.Directory));
        Assert.Equal(@"F:\旅行\已删除", map.TryToAbsolute(address));
    }

    [Fact]
    public void Failed_index_write_rolls_back_a_new_tag()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        store.FailIndexSaves = 1;

        Assert.Throws<TagStoreException>(() => store.CreateTag("风景"));

        Assert.Empty(store.GetTags());
        Assert.Empty(Directory.GetFiles(System.IO.Path.Combine(temp.Path, "tags")));
        Assert.DoesNotContain("风景", File.ReadAllText(System.IO.Path.Combine(temp.Path, "index.xml")));
        Assert.Empty(Directory.GetFiles(temp.Path, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public void Successful_writes_leave_no_temp_files()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        var tag = store.CreateTag("风景");
        store.AddAddresses(tag.Id, TagTarget.File, [new MediaAddress("AABBCCDD", "a.jpg")]);
        store.SetCategoryColor("", "#010203");

        Assert.Empty(Directory.GetFiles(temp.Path, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public void Duplicate_and_invalid_names_are_rejected()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        store.CreateTag("风景");

        Assert.Throws<TagStoreException>(() => store.CreateTag("风景"));
        Assert.Throws<TagStoreException>(() => store.CreateTag(" "));
        Assert.Throws<TagStoreException>(() => store.CreateTag("bad/name"));
        Assert.Throws<TagStoreException>(() => store.CreateTag("CON"));
        Assert.Single(store.GetTags());
    }

    [Fact]
    public void Atomic_write_failure_keeps_the_previous_file()
    {
        using var temp = new TempFolder();
        var path = System.IO.Path.Combine(temp.Path, "index.xml");
        AtomicFile.Write(path, stream => WriteText(stream, "original", fail: false));

        Assert.Throws<InvalidOperationException>(() =>
            AtomicFile.Write(path, stream => WriteText(stream, "new", fail: true)));

        Assert.Equal("original", File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(temp.Path, "*.tmp"));
    }

    private static void WriteText(Stream stream, string text, bool fail)
    {
        using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false), leaveOpen: true);
        writer.Write(text);
        writer.Flush();
        if (fail)
            throw new InvalidOperationException("boom");
    }
}
