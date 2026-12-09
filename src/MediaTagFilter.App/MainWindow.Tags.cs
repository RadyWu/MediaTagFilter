using MediaTagFilter.Core;

namespace MediaTagFilter;

public partial class MainWindow
{
    private readonly record struct SelectionSnapshot(TagTarget Target, IReadOnlyList<string> Paths);

    private void CreateTag_Click(object sender, RoutedEventArgs e)
    {
        var name = Dialogs.AskText(this, "新建标签", "标签名称", "");
        if (name == null)
            return;

        try
        {
            var tag = _store.CreateTag(name);
            _currentTagId = tag.Id;
            AfterLibraryChanged();
            Status("已新建标签「" + tag.Name + "」。");
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void RenameTag_Click(object sender, RoutedEventArgs e)
    {
        var tag = CurrentTag();
        if (tag == null)
        {
            Status("请先点一个要改名的标签。");
            return;
        }

        var name = Dialogs.AskText(this, "重命名标签", "新的名称。已经记下来的地址不会变。", tag.Name);
        if (name == null)
            return;

        try
        {
            _store.RenameTag(tag.Id, name);
            AfterLibraryChanged();
            Status("已重命名为「" + name.Trim() + "」。");
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void DeleteTag_Click(object sender, RoutedEventArgs e)
    {
        var tag = CurrentTag();
        if (tag == null)
        {
            Status("请先点一个要删除的标签。");
            return;
        }

        var confirmed = Dialogs.Confirm(
            this,
            "删除标签",
            "确定删除标签「" + tag.Name + "」？\n\n只会删除这个标签的记录，不会修改、重命名或移动任何照片和视频。",
            "删除");
        if (!confirmed)
            return;

        try
        {
            _store.DeleteTag(tag.Id);
            _directoryFilter.Remove(tag.Id);
            _fileFilter.Remove(tag.Id);
            if (_currentTagId == tag.Id)
                _currentTagId = null;
            AfterLibraryChanged();
            Status("已删除标签「" + tag.Name + "」。");
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void Color_Click(object sender, RoutedEventArgs e)
    {
        var tag = CurrentTag();
        if (tag == null)
        {
            Status("请先点一个要改颜色的标签。");
            return;
        }

        var color = Dialogs.AskColor(this, tag.Color);
        if (color == null)
            return;

        try
        {
            _store.SetColor(tag.Id, color);
            RebuildTags();
            Status("已更新颜色。地址文件没有改。");
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void Category_Click(object sender, RoutedEventArgs e)
    {
        var tag = CurrentTag();
        if (tag == null)
        {
            Status("请先点一个要改上级分类的标签。");
            return;
        }

        var existing = _store.GetTags().Select(item => item.Category).ToList();
        if (!Dialogs.TryAskCategory(this, tag.Category, existing, out var category))
            return;

        try
        {
            _store.SetCategory(tag.Id, category);
            RebuildTags();
            Status(category.Length == 0 ? "已把这个标签放到「未分类」。" : "已把上级分类改为「" + category + "」。");
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (_page == Page.DirectoryFilter)
        {
            _directoryFilter.Clear();
            _ = RefreshDirectoriesAsync();
            Status("已清空目录筛选。");
        }
        else if (_page == Page.FileFilter)
        {
            _fileFilter.Clear();
            ApplyFileView();
            Status("已清空文件筛选。");
        }
        else
        {
            ClearDirectorySelection();
            ClearFileSelection();
            Status("已取消当前选择。");
        }

        RebuildTags();
    }

    private void AfterLibraryChanged()
    {
        RebuildTags();
        if (_page == Page.DirectoryFilter)
            _ = RefreshDirectoriesAsync();
        else if (_page == Page.FileFilter)
            ApplyFileView();
    }

    private TagDefinition? CurrentTag()
        => string.IsNullOrEmpty(_currentTagId) ? null : _store.FindById(_currentTagId);

    private void RebuildTags()
    {
        var selection = CaptureSelection();
        TagListPanel.Children.Clear();
        var tags = _store.GetTags();
        if (tags.Count == 0)
        {
            TagListPanel.Children.Add(new TextBlock
            {
                Text = "还没有标签。点上面的「新建」。程序不会自带标签。",
                Margin = new Thickness(8, 4, 8, 8),
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80))
            });
        }

        foreach (var group in TagGrouping.Group(tags))
        {
            TagListPanel.Children.Add(new TextBlock
            {
                Text = group.Category.Length == 0 ? "未分类" : group.Category,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(8, 12, 8, 4),
                Foreground = new SolidColorBrush(Color.FromRgb(0x37, 0x41, 0x51))
            });

            foreach (var tag in group.Tags)
                TagListPanel.Children.Add(CreateTagButton(tag, selection));
        }

        var current = CurrentTag();
        RenameButton.IsEnabled = current != null;
        DeleteButton.IsEnabled = current != null;
        ColorButton.IsEnabled = current != null;
        CategoryButton.IsEnabled = current != null;
        CurrentTagText.Text = current == null
            ? "要改名称、颜色或上级分类，先点一个标签。"
            : "正在编辑的标签：" + current.Name;
    }

    private Button CreateTagButton(TagDefinition tag, SelectionSnapshot selection)
    {
        var filtered = _page switch
        {
            Page.DirectoryFilter => _directoryFilter.Contains(tag.Id),
            Page.FileFilter => _fileFilter.Contains(tag.Id),
            _ => false
        };
        var mark = _page == Page.Tagging ? MarkState(tag, selection) : TagMarkState.NoSelection;
        var label = tag.Name;
        if (filtered || mark == TagMarkState.All)
            label = "✓ " + tag.Name;
        else if (mark == TagMarkState.Partial)
            label = "– " + tag.Name;

        var button = new Button
        {
            Content = label,
            Style = (Style)FindResource("TagButton"),
            Tag = tag.Id,
            Background = BrushOf(tag.Color),
            Foreground = ForegroundFor(tag.Color),
            BorderBrush = mark == TagMarkState.Partial
                ? new SolidColorBrush(Color.FromRgb(0xFD, 0xE6, 0x8A))
                : filtered || mark == TagMarkState.All ? Brushes.White : Brushes.Transparent,
            ToolTip = mark == TagMarkState.Partial
                ? "只有一部分选中项有这个标签。再点一次，给还没有的项补上。"
                : tag.Name
        };
        button.Click += (_, _) => OnTagClicked(tag.Id);
        return button;
    }

    private void OnTagClicked(string id)
    {
        _currentTagId = id;
        var tag = _store.FindById(id);
        if (tag == null)
            return;

        try
        {
            if (_page == Page.DirectoryFilter)
            {
                Toggle(_directoryFilter, id);
                _ = RefreshDirectoriesAsync();
            }
            else if (_page == Page.FileFilter)
            {
                Toggle(_fileFilter, id);
                ApplyFileView();
            }
            else
            {
                ApplyTagToSelection(tag);
            }
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }

        RebuildTags();
    }

    private static void Toggle(HashSet<string> set, string id)
    {
        if (!set.Add(id))
            set.Remove(id);
    }

    private void ApplyTagToSelection(TagDefinition tag)
    {
        var snapshot = CaptureSelection();
        if (snapshot.Paths.Count == 0)
        {
            Status("请先在左侧选择文件夹，或在右侧选择照片、视频。");
            return;
        }

        var resolved = new List<MediaAddress>();
        var tagged = 0;
        foreach (var path in snapshot.Paths)
        {
            if (!MediaAddress.TryFromAbsolutePath(path, _volumes, out var address))
                continue;
            resolved.Add(address);
            if (_store.Contains(tag.Id, snapshot.Target, address))
                tagged++;
        }

        if (resolved.Count == 0)
        {
            Status("读不到这些磁盘的卷序列号，没有写入标签。没有往磁盘上写任何文件。");
            return;
        }

        var noun = snapshot.Target == TagTarget.Directory ? "文件夹" : "文件";
        var state = TagSelection.Evaluate(snapshot.Paths.Count, tagged);
        if (TagSelection.Decide(state) == TagEditKind.Remove)
        {
            _store.RemoveAddresses(tag.Id, snapshot.Target, resolved);
            Status("已从 " + resolved.Count + " 个" + noun + "去掉标签「" + tag.Name + "」。文件本身没有改动。");
            return;
        }

        _store.AddAddresses(tag.Id, snapshot.Target, resolved);
        var skipped = snapshot.Paths.Count - resolved.Count;
        Status(skipped > 0
            ? "已补上标签「" + tag.Name + "」。有 " + skipped + " 项读不到卷序列号，已跳过。"
            : "已写上标签「" + tag.Name + "」。文件本身没有改动。");
    }

    private SelectionSnapshot CaptureSelection()
    {
        if (_page != Page.Tagging)
            return new SelectionSnapshot(TagTarget.File, []);

        var directories = SelectedDirectories();
        if (directories.Count > 0)
            return new SelectionSnapshot(TagTarget.Directory, directories.Select(node => node.FullPath).ToList());

        return new SelectionSnapshot(TagTarget.File, SelectedFiles().Select(file => file.FullPath).ToList());
    }

    private TagMarkState MarkState(TagDefinition tag, SelectionSnapshot selection)
    {
        if (selection.Paths.Count == 0)
            return TagMarkState.NoSelection;

        var tagged = 0;
        foreach (var path in selection.Paths)
        {
            if (!MediaAddress.TryFromAbsolutePath(path, _volumes, out var address))
                continue;
            try
            {
                if (_store.Contains(tag.Id, selection.Target, address))
                    tagged++;
            }
            catch (TagStoreException)
            {
                // 清单暂时读不了时，不当作已标记，避免把整个标签栏弄没。
            }
        }

        return TagSelection.Evaluate(selection.Paths.Count, tagged);
    }

    private static Brush BrushOf(string hex)
    {
        try
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }
        catch
        {
            return Brushes.DodgerBlue;
        }
    }

    private static Brush ForegroundFor(string hex)
    {
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var luminance = (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255d;
            return luminance > 0.62 ? Brushes.Black : Brushes.White;
        }
        catch
        {
            return Brushes.White;
        }
    }
}
