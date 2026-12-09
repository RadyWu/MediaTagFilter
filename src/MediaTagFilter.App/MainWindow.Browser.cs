using System.Collections.ObjectModel;
using System.Diagnostics;
using MediaTagFilter.Core;

namespace MediaTagFilter;

public partial class MainWindow
{
    private async Task RefreshVolumesAsync()
    {
        Status("正在读取磁盘卷序列号…");
        try
        {
            var volumes = await Task.Run(WindowsVolumeCatalog.Enumerate);
            _volumes = volumes;
            _volumeMap = VolumeMap.FromVolumes(volumes);
            LoadDriveRoots();
            if (_browsedPath == null || !Directory.Exists(_browsedPath))
            {
                _browsedPath = null;
                ReleaseFiles();
                _shownFiles = [];
                Reflow();
                CurrentFolderText.Text = "还没有选择文件夹";
            }

            if (_page == Page.DirectoryFilter)
                await RefreshDirectoriesAsync();
            else
                ApplyFileView();

            if (_page != Page.DirectoryFilter)
            {
                Status(volumes.Count == 0
                    ? "没有读到可用的磁盘。标签数据仍在程序文件夹里。"
                    : "已识别 " + volumes.Count + " 个磁盘。标签按卷序列号保存，不记盘符。");
            }

            RebuildTags();
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void LoadDriveRoots()
    {
        var roots = new ObservableCollection<DirNode>();
        foreach (var volume in _volumes)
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

            var letter = root.Length >= 2 ? root[..2] : root;
            var name = string.IsNullOrWhiteSpace(volume.Label)
                ? "本地磁盘 (" + letter + ")"
                : volume.Label + " (" + letter + ")";
            var node = DirNode.Create(root, name);
            node.ChipLookup = LookupDirectoryChips;
            node.ArmExpander();
            node.RefreshChips();
            roots.Add(node);
        }

        _roots = roots;
        FolderTree.ItemsSource = _roots;
        FilterFolderTree.ItemsSource = _roots;
    }

    private readonly Dictionary<string, List<TagChipVm>> _directoryChips = new(StringComparer.OrdinalIgnoreCase);

    private IReadOnlyList<TagChipVm> LookupDirectoryChips(string path)
        => _directoryChips.TryGetValue(path, out var chips) ? chips : [];

    private void RebuildDirectoryChips()
    {
        _directoryChips.Clear();
        foreach (var tag in _store.GetTags())
        {
            IReadOnlyList<MediaAddress> addresses;
            try
            {
                addresses = _store.GetAddresses(tag.Id, TagTarget.Directory);
            }
            catch (TagStoreException)
            {
                continue;
            }

            Brush background;
            try
            {
                background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(tag.Color));
                background.Freeze();
            }
            catch
            {
                background = Brushes.Gray;
            }

            var chip = new TagChipVm
            {
                Name = tag.Name,
                Background = background,
                Foreground = ForegroundFor(tag.Color)
            };

            foreach (var address in addresses)
            {
                var full = _volumeMap.TryToAbsolute(address);
                if (full == null)
                    continue;
                try
                {
                    full = WindowsPath.NormalizeFull(full);
                }
                catch (TagStoreException)
                {
                    continue;
                }

                if (!_directoryChips.TryGetValue(full, out var list))
                {
                    list = [];
                    _directoryChips[full] = list;
                }

                list.Add(chip);
            }
        }

        foreach (var root in _roots)
            root.RefreshChipsRecursive();
    }

    private async Task RefreshDirectoriesAsync()
    {
        var generation = ++_directoryGeneration;
        try
        {
            var tagIds = _directoryFilter.ToList();
            var addresses = _store.Query(TagTarget.Directory, tagIds, unionWhenEmpty: true);
            var map = _volumeMap;
            Status("正在列出文件夹…");
            var rows = await Task.Run(() =>
            {
                var list = new List<DirectoryRow>();
                foreach (var address in addresses)
                {
                    var full = AddressResolver.TryResolveExisting(address, map, Directory.Exists);
                    if (full == null)
                        continue;
                    list.Add(new DirectoryRow(DisplayDirectoryName(full), full));
                }

                list.Sort((left, right) => ExplorerSort.Compare(left.FullPath, right.FullPath));
                return list;
            });

            if (generation != _directoryGeneration || _page != Page.DirectoryFilter)
                return;

            DirectoryList.ItemsSource = rows;
            DirectoryEmpty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            DirectoryEmpty.Text = tagIds.Count == 0
                ? "还没有打过标签的文件夹。到「打tag」页给文件夹写上标签后再回来。"
                : "没有同时带有这些标签的文件夹。点「重置」可以看全部已标记的文件夹。";
            Status("显示 " + rows.Count + " 个文件夹" + (tagIds.Count > 0 ? "（同时带有 " + tagIds.Count + " 个标签）" : ""));
        }
        catch (Exception ex)
        {
            if (generation == _directoryGeneration)
                ShowError(ex);
        }
    }

    private string DisplayDirectoryName(string fullPath)
    {
        if (!WindowsPath.IsDriveRoot(fullPath))
            return WindowsPath.FileName(fullPath);

        var letter = fullPath.Length >= 2 ? fullPath[..2] : fullPath;
        var volume = _volumes.FirstOrDefault(item =>
        {
            try
            {
                return WindowsPath.NormalizeFull(item.Root).Equals(fullPath, StringComparison.OrdinalIgnoreCase);
            }
            catch (TagStoreException)
            {
                return false;
            }
        });
        if (volume != null && !string.IsNullOrWhiteSpace(volume.Label))
            return volume.Label + " (" + letter + ")";
        return "本地磁盘 (" + letter + ")";
    }

    private void DirectoryList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (UiTree.FindAncestor<ListViewItem>(e.OriginalSource as DependencyObject) == null)
            return;
        if (DirectoryList.SelectedItem is not DirectoryRow row)
            return;

        try
        {
            var open = WindowsPath.IsDriveRoot(WindowsPath.NormalizeFull(row.FullPath))
                ? "\"" + row.FullPath + "\""
                : "/select,\"" + row.FullPath + "\"";
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = open,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void FolderTreeItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TreeViewItem item)
            return;
        if (UiTree.FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject) != item)
            return;
        if (UiTree.FindAncestor<System.Windows.Controls.Primitives.ToggleButton>(e.OriginalSource as DependencyObject) != null)
            return;
        if (item.DataContext is not DirNode node || node.IsPlaceholder)
            return;

        if (_page == Page.DirectoryFilter)
        {
            ClearDirectorySelection();
            node.IsSelected = true;
            if (e.ClickCount == 2)
                node.IsExpanded = !node.IsExpanded;
            e.Handled = true;
            return;
        }

        var ctrl = _page == Page.Tagging && Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (!ctrl)
            ClearDirectorySelection();
        node.IsSelected = ctrl ? !node.IsSelected : true;
        if (e.ClickCount == 2)
            node.IsExpanded = !node.IsExpanded;

        ClearFileSelection();

        _ = BrowseAsync(node.FullPath);
        RebuildTags();
        e.Handled = true;
    }

    private async Task BrowseAsync(string path)
    {
        var generation = ++_browseGeneration;
        _browsedPath = path;
        CurrentFolderText.Text = path;
        FileEmpty.Visibility = Visibility.Visible;
        FileEmpty.Text = "正在读取这个文件夹…";
        string[] files;
        try
        {
            files = await Task.Run(() =>
            {
                try
                {
                    return Directory.EnumerateFiles(path)
                        .Where(MediaFileTypes.IsMediaFile)
                        .OrderBy(WindowsPath.FileName, ExplorerSort.Comparer)
                        .ToArray();
                }
                catch
                {
                    return [];
                }
            });
        }
        catch
        {
            files = [];
        }

        if (generation != _browseGeneration)
            return;

        ReleaseFiles();
        _folderFiles.AddRange(files.Select(file => new FileItemVm(file)));
        _fileAnchor = -1;
        ApplyFileView();
    }

    private void ApplyFileView()
    {
        IEnumerable<FileItemVm> view = _folderFiles;
        try
        {
            if (_page == Page.FileFilter && _fileFilter.Count > 0)
                view = _folderFiles.Where(MatchesFileFilter).ToList();
        }
        catch (Exception ex)
        {
            ShowError(ex);
            view = _folderFiles;
        }

        _shownFiles = view.ToList();
        _columns = -1;
        Reflow();
        var total = _folderFiles.Count;
        var shown = _shownFiles.Count;
        if (_browsedPath == null)
        {
            FileEmpty.Text = "请在左侧点一个文件夹。树不会按标签过滤。";
            FileEmpty.Visibility = Visibility.Visible;
            Status("还没有选择文件夹。");
            return;
        }

        FileEmpty.Visibility = shown == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_page == Page.FileFilter && _fileFilter.Count > 0)
        {
            FileEmpty.Text = total == 0
                ? "这个文件夹里没有照片或视频。"
                : "没有同时带有这些标签的文件。点「重置」可以看回全部照片和视频。";
            Status("本文件夹 " + total + " 个照片/视频，显示 " + shown + " 个。");
        }
        else
        {
            FileEmpty.Text = "这个文件夹里没有照片或视频。不会进入子文件夹。";
            Status(shown + " 个照片/视频。");
        }
    }

    private bool MatchesFileFilter(FileItemVm file)
    {
        if (!MediaAddress.TryFromAbsolutePath(file.FullPath, _volumes, out var address))
            return false;

        foreach (var id in _fileFilter)
        {
            if (!_store.Contains(id, TagTarget.File, address))
                return false;
        }

        return true;
    }

    private void Reflow()
    {
        var width = FileListHost.ActualWidth;
        if (width <= 0)
            width = 640;
        var cell = Thumbnails.CellWidth;
        var columns = RowLayout.ColumnsForWidth(Math.Max(cell, width - SystemParameters.VerticalScrollBarWidth), cell);
        if (columns == _columns && FileList.ItemsSource != null)
            return;

        _columns = columns;
        FileList.ItemsSource = RowLayout.Chunk(_shownFiles, columns)
            .Select(cells => new FileRowVm(cells))
            .ToList();
    }

    private void FileListHost_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var cell = Thumbnails.CellWidth;
        var columns = RowLayout.ColumnsForWidth(Math.Max(cell, e.NewSize.Width - SystemParameters.VerticalScrollBarWidth), cell);
        if (columns != _columns)
            Reflow();
    }

    private void ThumbSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (FileListHost == null)
            return;
        Thumbnails.SetSize(e.NewValue);
        _columns = -1;
        Reflow();
    }

    private void FileListHost_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
            return;

        e.Handled = true;
        var step = e.Delta > 0 ? 16 : -16;
        ThumbSizeSlider.Value = Math.Clamp(ThumbSizeSlider.Value + step, ThumbSizeSlider.Minimum, ThumbSizeSlider.Maximum);
    }

    private void FileCell_Loaded(object sender, RoutedEventArgs e) => RequestThumbnail(sender);

    private void FileCell_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e) => RequestThumbnail(sender);

    private void RequestThumbnail(object sender)
    {
        if (sender is FrameworkElement element && element.DataContext is FileItemVm item && item.Thumbnail == null)
            _thumbnails.Request(item);
    }

    private void FileCell_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || element.DataContext is not FileItemVm file)
            return;

        if (e.ClickCount >= 2)
        {
            e.Handled = true;
            OpenMediaFile(file.FullPath);
            return;
        }

        if (_page != Page.Tagging)
            return;

        e.Handled = true;
        ClearDirectorySelection();
        var index = _shownFiles.IndexOf(file);
        var ctrl = Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl);
        var shift = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
        if (shift && _fileAnchor >= 0 && index >= 0)
        {
            var start = Math.Min(_fileAnchor, index);
            var end = Math.Max(_fileAnchor, index);
            for (var i = 0; i < _shownFiles.Count; i++)
                _shownFiles[i].IsSelected = i >= start && i <= end;
        }
        else if (ctrl)
        {
            file.IsSelected = !file.IsSelected;
            _fileAnchor = index;
        }
        else
        {
            ClearFileSelection();
            file.IsSelected = true;
            _fileAnchor = index;
        }

        RebuildTags();
        Status("已选择 " + SelectedFiles().Count + " 个文件。");
    }

    private void OpenMediaFile(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void SelectAllFiles_Click(object sender, RoutedEventArgs e)
    {
        if (_page != Page.Tagging || _shownFiles.Count == 0)
            return;

        ClearDirectorySelection();
        foreach (var file in _shownFiles)
            file.IsSelected = true;
        _fileAnchor = 0;
        RebuildTags();
        Status("已选择当前文件夹里的 " + _shownFiles.Count + " 个文件。");
    }

    private List<DirNode> SelectedDirectories()
    {
        var selected = new List<DirNode>();
        CollectSelected(_roots, selected);
        return selected;
    }

    private static void CollectSelected(IEnumerable<DirNode> nodes, List<DirNode> selected)
    {
        foreach (var node in nodes)
        {
            if (node.IsSelected && !node.IsPlaceholder)
                selected.Add(node);
            CollectSelected(node.Children, selected);
        }
    }

    private void ClearDirectorySelection()
    {
        ClearDirectorySelection(_roots);
    }

    private static void ClearDirectorySelection(IEnumerable<DirNode> nodes)
    {
        foreach (var node in nodes)
        {
            node.IsSelected = false;
            ClearDirectorySelection(node.Children);
        }
    }

    private List<FileItemVm> SelectedFiles()
        => _folderFiles.Where(file => file.IsSelected).ToList();

    private void ClearFileSelection()
    {
        foreach (var file in _folderFiles)
            file.IsSelected = false;
    }

    private void ReleaseFiles()
    {
        foreach (var file in _folderFiles)
            file.Release();
        _folderFiles.Clear();
    }
}
