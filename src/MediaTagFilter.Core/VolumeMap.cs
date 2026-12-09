namespace MediaTagFilter.Core;

/// <summary>
/// 把启动时读到的卷序列号映射到当前盘符。序列号重复时保留先枚举到的那块盘。
/// </summary>
public sealed class VolumeMap
{
    private readonly Dictionary<string, VolumeInfo> _bySerial;

    private VolumeMap(Dictionary<string, VolumeInfo> bySerial)
    {
        _bySerial = bySerial;
    }

    public static VolumeMap FromVolumes(IEnumerable<VolumeInfo> volumes)
    {
        var map = new Dictionary<string, VolumeInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var volume in volumes)
        {
            if (!VolumeSerial.TryNormalize(volume.Serial, out var serial))
                continue;

            if (map.ContainsKey(serial))
                continue;

            map.Add(serial, volume with { Serial = serial });
        }

        return new VolumeMap(map);
    }

    public bool TryGet(string serial, out VolumeInfo volume)
    {
        volume = null!;
        if (!VolumeSerial.TryNormalize(serial, out var normalized))
            return false;
        return _bySerial.TryGetValue(normalized, out volume!);
    }

    /// <summary>
    /// 用当前盘符拼出绝对路径。磁盘没插上时返回 null，不改存储的记录。
    /// </summary>
    public string? TryToAbsolute(MediaAddress address)
    {
        if (!TryGet(address.VolumeSerial, out var volume))
            return null;

        var root = WindowsPath.NormalizeFull(volume.Root);
        if (string.IsNullOrEmpty(address.RelativePath))
            return root;

        return WindowsPath.NormalizeFull(root.TrimEnd('\\') + "\\" + address.RelativePath);
    }
}
