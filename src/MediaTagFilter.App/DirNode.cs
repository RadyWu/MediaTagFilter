using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using MediaTagFilter.Core;

namespace MediaTagFilter;

public sealed class DirNode : INotifyPropertyChanged
{
    private bool _expanded;
    private bool _selected;
    private bool _loaded;
    private bool _loading;

    private DirNode(string fullPath, string displayName, bool placeholder)
    {
        FullPath = fullPath;
        DisplayName = displayName;
        IsPlaceholder = placeholder;
        Children = [];
        TagChips = [];
    }

    public static DirNode Create(string fullPath, string displayName) => new(fullPath, displayName, false);

    public static DirNode Placeholder() => new("", "正在读取…", true);

    public string FullPath { get; }

    public string DisplayName { get; }

    public bool IsPlaceholder { get; }

    public ObservableCollection<DirNode> Children { get; }

    public ObservableCollection<TagChipVm> TagChips { get; }

    public Func<string, IReadOnlyList<TagChipVm>>? ChipLookup { get; set; }

    public void RefreshChips()
    {
        TagChips.Clear();
        if (IsPlaceholder || ChipLookup == null)
            return;

        foreach (var chip in ChipLookup(FullPath))
            TagChips.Add(chip);
    }

    public void RefreshChipsRecursive()
    {
        RefreshChips();
        foreach (var child in Children)
            child.RefreshChipsRecursive();
    }

    public bool IsSelected
    {
        get => _selected;
        set
        {
            if (_selected == value)
                return;
            _selected = value;
            OnPropertyChanged();
        }
    }

    public bool IsExpanded
    {
        get => _expanded;
        set
        {
            if (_expanded == value)
                return;
            _expanded = value;
            OnPropertyChanged();
            if (value)
                _ = LoadChildrenAsync();
        }
    }

    public void ArmExpander()
    {
        if (Children.Count == 0)
            Children.Add(Placeholder());
    }

    public async Task LoadChildrenAsync()
    {
        if (IsPlaceholder || _loaded || _loading)
            return;

        _loading = true;
        string[] dirs;
        try
        {
            dirs = await Task.Run(() => ReadDirectories(FullPath));
        }
        finally
        {
            _loading = false;
        }

        _loaded = true;
        Children.Clear();
        foreach (var dir in dirs)
        {
            string normalized;
            try
            {
                normalized = WindowsPath.NormalizeFull(dir);
            }
            catch (TagStoreException)
            {
                continue;
            }

            var child = Create(normalized, WindowsPath.FileName(normalized));
            child.ChipLookup = ChipLookup;
            child.ArmExpander();
            child.RefreshChips();
            Children.Add(child);
        }
    }

    private static string[] ReadDirectories(string fullPath)
    {
        try
        {
            var dirs = Directory.GetDirectories(fullPath);
            Array.Sort(dirs, (left, right) => ExplorerSort.Compare(
                WindowsPath.FileName(left),
                WindowsPath.FileName(right)));
            return dirs;
        }
        catch
        {
            return [];
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class TagChipVm
{
    public required string Name { get; init; }

    public required Brush Background { get; init; }

    public required Brush Foreground { get; init; }
}
