using System.Runtime.InteropServices;
using System.Text;
using MediaTagFilter.Core;

namespace MediaTagFilter;

/// <summary>
/// 读取当前磁盘的卷序列号。只调用系统查询，不在这些磁盘上创建标记文件或任何其他文件。
/// </summary>
internal static class WindowsVolumeCatalog
{
    public static IReadOnlyList<VolumeInfo> Enumerate()
    {
        var list = new List<VolumeInfo>();
        DriveInfo[] drives;
        try
        {
            drives = DriveInfo.GetDrives();
        }
        catch
        {
            return list;
        }

        foreach (var drive in drives)
        {
            try
            {
                if (drive.DriveType == DriveType.CDRom || !drive.IsReady)
                    continue;
                if (!TryRead(drive.Name, out var serial, out var label))
                    continue;

                var text = VolumeSerial.Format(serial);
                if (!VolumeSerial.TryNormalize(text, out var normalized))
                    continue;

                list.Add(new VolumeInfo(normalized, drive.Name, label.Trim()));
            }
            catch
            {
                // 读不到的盘跳过。这里没有写入。
            }
        }

        return list;
    }

    private static bool TryRead(string root, out uint serial, out string label)
    {
        serial = 0;
        label = "";
        var volumeName = new StringBuilder(261);
        var fileSystem = new StringBuilder(261);
        var ok = GetVolumeInformation(
            root,
            volumeName,
            volumeName.Capacity,
            out serial,
            out _,
            out _,
            fileSystem,
            fileSystem.Capacity);
        if (!ok)
            return false;

        label = volumeName.ToString();
        return true;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetVolumeInformation(
        string lpRootPathName,
        StringBuilder lpVolumeNameBuffer,
        int nVolumeNameSize,
        out uint lpVolumeSerialNumber,
        out uint lpMaximumComponentLength,
        out uint lpFileSystemFlags,
        StringBuilder lpFileSystemNameBuffer,
        int nFileSystemNameSize);
}
