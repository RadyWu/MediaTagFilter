using System.Collections.ObjectModel;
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
        TagChips = [];
    }

    public ObservableCollection<TagChipVm> TagChips { get; }

    public void SetTagChips(IReadOnlyList<TagChipVm> chips)
    {
        TagChips.Clear();
        foreach (var chip in chips)
            TagChips.Add(chip);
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

public sealed class ThumbnailLayout : INotifyPropertyChanged
{
    public const double Minimum = 96;
    public const double Maximum = 320;
    public const double Default = 168;

    private double _imageSize = Default;
    private double _chipBand;

    public double ImageSize => _imageSize;

    public double ChipBandHeight => _chipBand;

    public double CardWidth => _imageSize + 16;

    public double CellWidth => CardWidth + 8;

    public double NameFontSize => Math.Clamp(12 + (_imageSize - Minimum) / 48, 12, 16);

    public int NameLines => _imageSize < 140 ? 2 : _imageSize < 260 ? 3 : 4;

    public double NameHeight => NameLines * (NameFontSize + 5);

    public double NameWidth => _imageSize;

    public double CardHeight => 8 + _imageSize + 4 + NameHeight + _chipBand + 8;

    public void SetChipBand(double height)
    {
        var next = Math.Max(0, height);
        if (Math.Abs(next - _chipBand) < 0.5)
            return;
        _chipBand = next;
        OnPropertyChanged(nameof(ChipBandHeight));
        OnPropertyChanged(nameof(CardHeight));
    }

    public void SetSize(double size)
    {
        var next = Math.Clamp(size, Minimum, Maximum);
        if (Math.Abs(next - _imageSize) < 0.5)
            return;
        _imageSize = next;
        OnPropertyChanged(nameof(ImageSize));
        OnPropertyChanged(nameof(CardWidth));
        OnPropertyChanged(nameof(CellWidth));
        OnPropertyChanged(nameof(NameFontSize));
        OnPropertyChanged(nameof(NameLines));
        OnPropertyChanged(nameof(NameHeight));
        OnPropertyChanged(nameof(NameWidth));
        OnPropertyChanged(nameof(CardHeight));
        OnPropertyChanged(nameof(ChipBandHeight));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged(string name)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class FileRowVm
{
    public FileRowVm(IReadOnlyList<FileItemVm> cells) => Cells = cells;

    public IReadOnlyList<FileItemVm> Cells { get; }
}

public sealed record DirectoryRow(string Name, string FullPath);
