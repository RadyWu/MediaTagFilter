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

            var color = _store.GetCategoryColor(tag.Category);
            Brush background;
            try
            {
                background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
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
                Foreground = ForegroundFor(color)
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
        RebuildFileChips();
    }

    private readonly Dictionary<string, List<TagChipVm>> _fileChips = new(StringComparer.OrdinalIgnoreCase);

    private void RebuildFileChips()
    {
        _fileChips.Clear();
        foreach (var tag in _store.GetTags())
        {
            IReadOnlyList<MediaAddress> addresses;
            try
            {
                addresses = _store.GetAddresses(tag.Id, TagTarget.File);
            }
            catch (TagStoreException)
            {
                continue;
            }

            var color = _store.GetCategoryColor(tag.Category);
            Brush background;
            try
            {
                background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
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
                Foreground = ForegroundFor(color)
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

                if (!_fileChips.TryGetValue(full, out var list))
                {
                    list = [];
                    _fileChips[full] = list;
                }

                list.Add(chip);
            }
        }

        foreach (var file in _folderFiles)
        {
            string key;
            try
            {
                key = WindowsPath.NormalizeFull(file.FullPath);
            }
            catch (TagStoreException)
            {
                file.SetTagChips([]);
                continue;
            }

            file.SetTagChips(_fileChips.TryGetValue(key, out var chips) ? chips : []);
        }

        UpdateChipBand(_shownFiles.Count > 0 ? _shownFiles : _folderFiles);
    }

    private void UpdateChipBand(IReadOnlyList<FileItemVm> files)
    {
        var maxChips = 0;
        foreach (var file in files)
            maxChips = Math.Max(maxChips, file.TagChips.Count);
        if (maxChips == 0)
        {
            Thumbnails.SetChipBand(0);
            return;
        }

        var perRow = Math.Max(1, (int)Math.Floor(Thumbnails.NameWidth / 80d));
        var rows = (maxChips + perRow - 1) / perRow;
        Thumbnails.SetChipBand(rows * 26d);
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
                ? "还没有打过标签的文件夹。到「打标签」页给文件夹写上标签后再回来。"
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
        RebuildFileChips();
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
        UpdateChipBand(_shownFiles);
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
        UpdateChipBand(_shownFiles.Count > 0 ? _shownFiles : _folderFiles);
        _columns = -1;
        Reflow();
    }

    private bool _boxArmed;
    private bool _boxSelecting;
    private bool _boxAdditive;
    private Point _boxOrigin;
    private HashSet<FileItemVm>? _boxBaseSelection;

    private void FileListHost_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_page != Page.FileFilter || e.ChangedButton != MouseButton.Left || IsScrollBar(e.OriginalSource))
            return;

        _boxOrigin = e.GetPosition(FileListHost);
        _boxArmed = true;
        _boxSelecting = false;
        _boxAdditive = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        _boxBaseSelection = _boxAdditive ? SelectedFiles().ToHashSet() : null;
    }

    private void FileListHost_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_boxArmed || _page != Page.FileFilter || e.LeftButton != MouseButtonState.Pressed)
            return;

        var current = e.GetPosition(FileListHost);
        var dx = current.X - _boxOrigin.X;
        var dy = current.Y - _boxOrigin.Y;
        if (!_boxSelecting && dx * dx + dy * dy < 64)
            return;

        if (!_boxSelecting)
        {
            _boxSelecting = true;
            FileListHost.CaptureMouse();
        }

        var rect = new Rect(
            Math.Min(_boxOrigin.X, current.X),
            Math.Min(_boxOrigin.Y, current.Y),
            Math.Abs(dx),
            Math.Abs(dy));
        Canvas.SetLeft(SelectionRect, rect.X);
        Canvas.SetTop(SelectionRect, rect.Y);
        SelectionRect.Width = Math.Max(1, rect.Width);
        SelectionRect.Height = Math.Max(1, rect.Height);
        SelectionRect.Visibility = Visibility.Visible;
        SelectFilesInRect(rect);
        e.Handled = true;
    }

    private void FileListHost_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_boxArmed && !_boxSelecting)
            return;

        if (_boxSelecting)
            Status("已选择 " + SelectedFiles().Count + " 个文件。");

        _boxArmed = false;
        _boxSelecting = false;
        _boxBaseSelection = null;
        SelectionRect.Visibility = Visibility.Collapsed;
        if (FileListHost.IsMouseCaptured)
            FileListHost.ReleaseMouseCapture();
    }

    private static bool IsScrollBar(object? source)
    {
        var node = source as DependencyObject;
        while (node != null)
        {
            if (node is System.Windows.Controls.Primitives.ScrollBar)
                return true;
            node = VisualTreeHelper.GetParent(node);
        }

        return false;
    }

    private void SelectFilesInRect(Rect viewportRect)
    {
        var scroll = FindScrollViewer(FileList);
        var offsetY = scroll?.VerticalOffset ?? 0;
        var content = new Rect(viewportRect.X, viewportRect.Y + offsetY, viewportRect.Width, viewportRect.Height);
        var cellW = Thumbnails.CellWidth;
        var cellH = Math.Max(1, Thumbnails.CardHeight);
        var columns = Math.Max(1, _columns);
        var keep = _boxAdditive ? _boxBaseSelection : null;
        for (var i = 0; i < _shownFiles.Count; i++)
        {
            var row = i / columns;
            var col = i % columns;
            var cell = new Rect(col * cellW, row * cellH, cellW, cellH);
            var hit = content.IntersectsWith(cell);
            var wasSelected = keep != null && keep.Contains(_shownFiles[i]);
            _shownFiles[i].IsSelected = hit || wasSelected;
        }
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is ScrollViewer viewer)
            return viewer;
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var found = FindScrollViewer(VisualTreeHelper.GetChild(root, i));
            if (found != null)
                return found;
        }

        return null;
    }

    private void FileCell_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (_page != Page.FileFilter)
        {
            e.Handled = true;
            return;
        }

        if (sender is FrameworkElement element && element.DataContext is FileItemVm file && !file.IsSelected)
        {
            ClearFileSelection();
            file.IsSelected = true;
            _fileAnchor = _shownFiles.IndexOf(file);
        }

        var count = SelectedFiles().Count;
        if (sender is FrameworkElement host && host.ContextMenu?.Items.Count > 0 && host.ContextMenu.Items[0] is MenuItem copy)
            copy.IsEnabled = count > 0;
    }

    private void CopySelectedFiles_Click(object sender, RoutedEventArgs e)
    {
        var files = SelectedFiles();
        if (files.Count == 0)
        {
            Status("请先选择要复制的文件。");
            return;
        }

        try
        {
            var paths = new System.Collections.Specialized.StringCollection();
            foreach (var file in files)
                paths.Add(file.FullPath);
            Clipboard.SetFileDropList(paths);
            Status("已复制 " + files.Count + " 个文件。可以在资源管理器里粘贴。文件本身没有被移动或修改。");
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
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

        if (_boxSelecting)
        {
            e.Handled = true;
            return;
        }

        if (e.ClickCount >= 2)
        {
            e.Handled = true;
            OpenMediaFile(file.FullPath);
            return;
        }

        if (_page == Page.FileFilter)
        {
            e.Handled = true;
            var toggle = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (toggle)
            {
                file.IsSelected = !file.IsSelected;
            }
            else
            {
                ClearFileSelection();
                file.IsSelected = true;
            }

            _fileAnchor = _shownFiles.IndexOf(file);
            Status("已选择 " + SelectedFiles().Count + " 个文件。");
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
