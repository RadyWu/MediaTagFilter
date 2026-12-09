using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace MediaTagFilter;

/// <summary>
/// 使用 Windows 外壳的缩略图（IShellItemImageFactory），和资源管理器是同一套。
/// 没有缩略图时改要文件类型图标。不自己生成，也不在磁盘上另存缓存。
/// </summary>
internal static class ShellThumbnail
{
    private const uint BiggerSizeOk = 0x1;
    private const uint IconOnly = 0x4;
    private const uint ThumbnailOnly = 0x8;
    private const uint ShgfiIcon = 0x100;
    private const uint ShgfiUseFileAttributes = 0x10;
    private const uint FileAttributeNormal = 0x80;

    private static readonly Guid ImageFactoryId = new("BCC18B79-BA16-442F-80C4-8A59C30C463B");

    public static BitmapSource? TryLoad(string path, int size)
    {
        var thumbnail = TryFactory(path, size, iconOnly: false);
        if (thumbnail != null)
            return thumbnail;

        var icon = TryFactory(path, size, iconOnly: true);
        if (icon != null)
            return icon;

        return TryFileIcon(path);
    }

    private static BitmapSource? TryFactory(string path, int size, bool iconOnly)
    {
        var iid = ImageFactoryId;
        var unknown = IntPtr.Zero;
        try
        {
            var hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out unknown);
            if (hr < 0 || unknown == IntPtr.Zero)
                return null;

            var factory = (IShellItemImageFactory)Marshal.GetObjectForIUnknown(unknown);
            try
            {
                var flags = iconOnly ? IconOnly | BiggerSizeOk : ThumbnailOnly | BiggerSizeOk;
                factory.GetImage(new SIZE { cx = size, cy = size }, flags, out var bitmap);
                if (bitmap == IntPtr.Zero)
                    return null;

                try
                {
                    var source = Imaging.CreateBitmapSourceFromHBitmap(
                        bitmap,
                        IntPtr.Zero,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions());
                    source.Freeze();
                    return source;
                }
                finally
                {
                    DeleteObject(bitmap);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }
        }
        catch (COMException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        finally
        {
            if (unknown != IntPtr.Zero)
                Marshal.Release(unknown);
        }
    }

    private static BitmapSource? TryFileIcon(string path)
    {
        var info = new SHFILEINFO();
        var flags = ShgfiIcon;
        var result = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), flags);
        if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero)
        {
            info = new SHFILEINFO();
            result = SHGetFileInfo(
                path,
                FileAttributeNormal,
                ref info,
                (uint)Marshal.SizeOf<SHFILEINFO>(),
                flags | ShgfiUseFileAttributes);
        }

        if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero)
            return null;

        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(
                info.hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch (COMException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        finally
        {
            DestroyIcon(info.hIcon);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE
    {
        public int cx;
        public int cy;
    }

    [ComImport]
    [Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        void GetImage(SIZE size, uint flags, out IntPtr phbm);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        string pszPath,
        IntPtr pbc,
        ref Guid riid,
        out IntPtr ppv);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string pszPath,
        uint dwFileAttributes,
        ref SHFILEINFO psfi,
        uint cbFileInfo,
        uint uFlags);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
