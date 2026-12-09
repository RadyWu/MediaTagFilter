namespace MediaTagFilter.Core;

/// <summary>
/// 一条不带盘符的地址：卷序列号 + 从该卷根目录算起的相对路径。
/// 根目录本身的相对路径是空字符串。
/// </summary>
public sealed class MediaAddress : IEquatable<MediaAddress>
{
    public MediaAddress(string volumeSerial, string? relativePath)
    {
        VolumeSerial = global::MediaTagFilter.Core.VolumeSerial.Normalize(volumeSerial);
        RelativePath = WindowsPath.NormalizeRelative(relativePath);
    }

    public string VolumeSerial { get; }

    public string RelativePath { get; }

    public static bool TryFromAbsolutePath(
        string absolutePath,
        IReadOnlyList<VolumeInfo> volumes,
        out MediaAddress address)
    {
        address = null!;
        if (string.IsNullOrWhiteSpace(absolutePath) || volumes.Count == 0)
            return false;

        string full;
        try
        {
            full = WindowsPath.NormalizeFull(absolutePath);
        }
        catch (TagStoreException)
        {
            return false;
        }

        VolumeInfo? best = null;
        var bestLength = -1;
        foreach (var volume in volumes)
        {
            string root;
            try
            {
                root = WindowsPath.NormalizeFull(volume.Root);
            }
            catch (TagStoreException)
            {
                continue;
            }

            if (!WindowsPath.IsUnder(full, root))
                continue;

            if (root.Length > bestLength)
            {
                best = volume;
                bestLength = root.Length;
            }
        }

        if (best == null)
            return false;

        try
        {
            var root = WindowsPath.NormalizeFull(best.Root);
            var relative = WindowsPath.RelativeTo(full, root);
            address = new MediaAddress(best.Serial, relative);
            return true;
        }
        catch (TagStoreException)
        {
            return false;
        }
    }

    public bool Equals(MediaAddress? other)
    {
        if (other is null)
            return false;
        return VolumeSerial.Equals(other.VolumeSerial, StringComparison.OrdinalIgnoreCase)
            && RelativePath.Equals(other.RelativePath, StringComparison.OrdinalIgnoreCase);
    }

    public override bool Equals(object? obj) => Equals(obj as MediaAddress);

    public override int GetHashCode()
        => HashCode.Combine(
            StringComparer.OrdinalIgnoreCase.GetHashCode(VolumeSerial),
            StringComparer.OrdinalIgnoreCase.GetHashCode(RelativePath));

    public override string ToString()
        => string.IsNullOrEmpty(RelativePath) ? VolumeSerial : VolumeSerial + "\\" + RelativePath;
}
