namespace MediaTagFilter.Core.Tests;

public sealed class AddressTests
{
    private static readonly VolumeInfo[] Volumes =
    [
        new("AABBCCDD", @"D:\", "数据"),
        new("11223344", @"E:\", "照片")
    ];

    [Fact]
    public void Absolute_path_becomes_serial_plus_relative_path()
    {
        Assert.True(MediaAddress.TryFromAbsolutePath(@"E:\旅行\照片\IMG_0001.JPG", Volumes, out var address));
        Assert.Equal("11223344", address.VolumeSerial);
        Assert.Equal(@"旅行\照片\IMG_0001.JPG", address.RelativePath);
    }

    [Fact]
    public void Drive_root_has_an_empty_relative_path()
    {
        Assert.True(MediaAddress.TryFromAbsolutePath(@"e:/", Volumes, out var address));
        Assert.Equal("11223344", address.VolumeSerial);
        Assert.Equal("", address.RelativePath);

        var map = VolumeMap.FromVolumes(Volumes);
        Assert.Equal(@"E:\", map.TryToAbsolute(address));
    }

    [Fact]
    public void Parent_segments_are_normalized_before_saving()
    {
        Assert.True(MediaAddress.TryFromAbsolutePath(@"E:\旅行\..\旅行\a.jpg", Volumes, out var address));
        Assert.Equal(@"旅行\a.jpg", address.RelativePath);
    }

    [Fact]
    public void Stored_relative_path_rejects_drive_letters_and_parent_segments()
    {
        Assert.Throws<TagStoreException>(() => new MediaAddress("AABBCCDD", @"E:\照片"));
        Assert.Throws<TagStoreException>(() => new MediaAddress("AABBCCDD", @"旅行\..\秘密"));
    }

    [Fact]
    public void Unknown_drive_is_not_tagged()
    {
        Assert.False(MediaAddress.TryFromAbsolutePath(@"Z:\a.jpg", Volumes, out _));
    }

    [Fact]
    public void Remap_uses_the_current_drive_letter()
    {
        Assert.True(MediaAddress.TryFromAbsolutePath(@"E:\旅行\a.jpg", Volumes, out var address));
        var moved = VolumeMap.FromVolumes([new VolumeInfo("1122-3344", @"F:\", "照片")]);

        Assert.Equal(@"F:\旅行\a.jpg", moved.TryToAbsolute(address));
        Assert.Null(VolumeMap.FromVolumes([new VolumeInfo("FFFFFFFF", @"G:\", "")]).TryToAbsolute(address));
    }

    [Fact]
    public void Xml_round_trip_does_not_store_a_drive_letter()
    {
        using var temp = new TempFolder();
        var store = TagStore.Open(temp.Path);
        var tag = store.CreateTag("风景");
        Assert.True(MediaAddress.TryFromAbsolutePath(@"E:\旅行\A & B\日落.jpg", Volumes, out var address));
        store.AddAddresses(tag.Id, TagTarget.File, [address]);

        var xml = File.ReadAllText(System.IO.Path.Combine(temp.Path, "tags", tag.FileFileName));
        Assert.DoesNotMatch("[A-Za-z]:\\\\", xml);
        Assert.Contains("volume=\"11223344\"", xml);
        Assert.Contains(@"旅行\A &amp; B\日落.jpg", xml);

        var reopened = TagStore.Open(temp.Path);
        var loaded = Assert.Single(reopened.GetAddresses(tag.Id, TagTarget.File));
        var map = VolumeMap.FromVolumes([new VolumeInfo("11223344", @"G:\", "新盘符")]);
        Assert.Equal(@"G:\旅行\A & B\日落.jpg", map.TryToAbsolute(loaded));
    }

    [Fact]
    public void Duplicate_serial_keeps_the_first_drive()
    {
        var map = VolumeMap.FromVolumes([
            new VolumeInfo("AABBCCDD", @"E:\", "第一"),
            new VolumeInfo("aabbccdd", @"F:\", "第二")
        ]);

        Assert.Equal(@"E:\a.jpg", map.TryToAbsolute(new MediaAddress("AABBCCDD", "a.jpg")));
    }

    [Fact]
    public void Longest_volume_root_wins()
    {
        var volumes = new VolumeInfo[]
        {
            new("11111111", @"C:\", "磁盘"),
            new("22222222", @"C:\Mount\", "挂载")
        };

        Assert.True(MediaAddress.TryFromAbsolutePath(@"C:\Mount\a.jpg", volumes, out var mounted));
        Assert.Equal("22222222", mounted.VolumeSerial);
        Assert.Equal("a.jpg", mounted.RelativePath);

        Assert.True(MediaAddress.TryFromAbsolutePath(@"C:\其他\a.jpg", volumes, out var disk));
        Assert.Equal("11111111", disk.VolumeSerial);
        Assert.Equal(@"其他\a.jpg", disk.RelativePath);
    }

    [Fact]
    public void Missing_file_is_hidden_and_the_record_remains()
    {
        var address = new MediaAddress("11223344", @"旅行\不在了.jpg");
        var map = VolumeMap.FromVolumes([new VolumeInfo("11223344", @"E:\", "")]);
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"E:\旅行\还在.jpg" };

        Assert.Null(AddressResolver.TryResolveExisting(address, map, existing.Contains));
        var shown = AddressResolver.ListExisting(
            [address, new MediaAddress("11223344", @"旅行\还在.jpg")],
            map,
            existing.Contains);
        Assert.Equal([@"E:\旅行\还在.jpg"], shown);
    }

    [Fact]
    public void Volume_serial_accepts_dashed_and_lowercase_text()
    {
        Assert.Equal("A1B2C3D4", VolumeSerial.Format(0xA1B2C3D4));
        Assert.Equal("A1B2C3D4", VolumeSerial.Normalize("a1b2-c3d4"));
        Assert.Equal("A1B2C3D4", VolumeSerial.Normalize("A1B2 C3D4"));
        Assert.False(VolumeSerial.TryNormalize("E:", out _));
        Assert.False(VolumeSerial.TryNormalize("123", out _));
    }

    [Fact]
    public void Addresses_compare_without_regard_to_case()
    {
        var left = new MediaAddress("aabbccdd", @"Photos\A.jpg");
        var right = new MediaAddress("AABBCCDD", @"photos\a.jpg");
        Assert.Equal(left, right);
        var set = new HashSet<MediaAddress> { left };
        Assert.Contains(right, set);
    }
}
