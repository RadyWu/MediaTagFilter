namespace MediaTagFilter.Core;

/// <summary>
/// 把存下来的地址变成当前能打开的绝对路径。路径不存在就跳过，不删除记录，也不搜索磁盘。
/// </summary>
public static class AddressResolver
{
    public static string? TryResolveExisting(MediaAddress address, VolumeMap map, Func<string, bool> exists)
    {
        var full = map.TryToAbsolute(address);
        if (full == null)
            return null;
        return exists(full) ? full : null;
    }

    public static IReadOnlyList<string> ListExisting(
        IEnumerable<MediaAddress> addresses,
        VolumeMap map,
        Func<string, bool> exists)
    {
        var list = new List<string>();
        foreach (var address in addresses)
        {
            var full = TryResolveExisting(address, map, exists);
            if (full != null)
                list.Add(full);
        }

        return list;
    }
}
