using System.ComponentModel;
using System.Runtime.CompilerServices;
using MediaTagFilter.Core;

namespace MediaTagFilter;

public sealed class FileItemVm : INotifyPropertyChanged
{
    private ImageSource? _thumbnail;
    private bool _isSelected;
    private int _requestId;
    private int _realized;

    public FileItemVm(string fullPath)
    {
        FullPath = fullPath;
        FileName = WindowsPath.FileName(fullPath);
        var extension = MediaFileTypes.ExtensionOf(fullPath);
        ExtensionLabel = extension.Length > 1 ? extension[1..].ToUpperInvariant() : "FILE";
    }

    public string FullPath { get; }

    public string FileName { get; }

    public string ExtensionLabel { get; }

    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        set
        {
            _thumbnail = value;
            OnPropertyChanged();
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value)
                return;
            _isSelected = value;
            OnPropertyChanged();
        }
    }

    public int BeginRequest()
    {
        Volatile.Write(ref _realized, 1);
        return Interlocked.Increment(ref _requestId);
    }

    public void Release()
    {
        Volatile.Write(ref _realized, 0);
        Thumbnail = null;
    }

    public bool IsCurrent(int requestId)
        => Volatile.Read(ref _realized) == 1 && Volatile.Read(ref _requestId) == requestId;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class FileRowVm
{
    public FileRowVm(IReadOnlyList<FileItemVm> cells) => Cells = cells;

    public IReadOnlyList<FileItemVm> Cells { get; }
}

public sealed record DirectoryRow(string Name, string FullPath);
