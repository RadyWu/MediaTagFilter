using MediaTagFilter.Core;

namespace MediaTagFilter;

public partial class MainWindow
{
    private readonly record struct SelectionSnapshot(TagTarget Target, IReadOnlyList<string> Paths);

    private bool _categorySelected;
    private string _selectedCategory = "";
    private bool _dragMoved;
    private Point _pressPoint;

    private void CreateTag_Click(object sender, RoutedEventArgs e)
    {
        if (_page != Page.Tagging)
            return;

        var color = ColorCode.Suggestions[Random.Shared.Next(ColorCode.Suggestions.Count)];
        var result = Dialogs.EditTag(this, "新建标签", "", "", color, _store.GetCategories());
        if (result == null)
            return;

        try
        {
            var tag = _store.CreateTag(result.Name, result.Category, result.Color);
            _currentTagId = tag.Id;
            _categorySelected = false;
            AfterLibraryChanged();
            Status("已新建标签「" + tag.Name + "」。");
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void CreateCategory_Click(object sender, RoutedEventArgs e)
    {
        if (_page != Page.Tagging)
            return;

        var name = Dialogs.AskText(this, "新建分类", "标签分类名称", "");
        if (name == null)
            return;

        try
        {
            _store.CreateCategory(name);
            _selectedCategory = name.Trim();
            _categorySelected = true;
            _currentTagId = null;
            RebuildTags();
            Status("已新建标签分类「" + name.Trim() + "」。");
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void RenameCategory_Click(object sender, RoutedEventArgs e)
    {
        if (!_categorySelected)
            return;

        var name = Dialogs.AskText(this, "重命名分类", "新的标签分类名称。标签文件不会改名。", _selectedCategory);
        if (name == null)
            return;

        try
        {
            _store.RenameCategory(_selectedCategory, name);
            _selectedCategory = name.Trim();
            RebuildTags();
            Status("已把标签分类改名为「" + name.Trim() + "」。");
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void DeleteCategory_Click(object sender, RoutedEventArgs e)
    {
        if (!_categorySelected)
            return;

        var confirmed = Dialogs.Confirm(
            this,
            "删除分类",
            "确定删除标签分类「" + _selectedCategory + "」？\n\n里面的标签会移到「未分类」，标签不会删除，照片和视频也不会改动。",
            "删除");
        if (!confirmed)
            return;

        try
        {
            _store.DeleteCategory(_selectedCategory);
            _categorySelected = false;
            _selectedCategory = "";
            RebuildTags();
            Status("已删除分类。标签已移到「未分类」。");
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private void EditTag_Click(object sender, RoutedEventArgs e)
    {
        var tag = CurrentTag();
        if (tag == null)
            return;

        var result = Dialogs.EditTag(this, "修改标签", tag.Name, tag.Category, tag.Color, _store.GetCategories());
        if (result == null)
            return;

        try
        {
            if (!string.Equals(result.Name.Trim(), tag.Name, StringComparison.Ordinal))
                _store.RenameTag(tag.Id, result.Name);
            tag = _store.FindById(tag.Id) ?? tag;
            if (!string.Equals(result.Color, tag.Color, StringComparison.OrdinalIgnoreCase))
                _store.SetColor(tag.Id, result.Color);
            if (!string.Equals(result.Category, tag.Category, StringComparison.Ordinal))
                _store.SetCategory(tag.Id, result.Category);
            AfterLibraryChanged();
            Status("已修改标签。地址内容没有改。");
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
            return;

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
        var categories = _store.GetCategories();
        if (tags.Count == 0 && categories.Count == 0)
        {
            TagListPanel.Children.Add(new TextBlock
            {
                Text = _page == Page.Tagging
                    ? "还没有标签。点上面的「新建标签」。程序不会自带标签。"
                    : "还没有标签。到「打tag」页新建。筛选页不能修改标签。",
                Margin = new Thickness(8, 4, 8, 8),
                FontSize = 16,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA))
            });
        }

        foreach (var group in TagGrouping.Group(categories, tags))
            TagListPanel.Children.Add(CreateCategoryBlock(group, selection));

        UpdateToolButtons();
        RebuildDirectoryChips();
    }

    private void UpdateToolButtons()
    {
        var tagging = _page == Page.Tagging;
        var tagSelected = tagging && !_categorySelected && CurrentTag() != null;
        var categorySelected = tagging && _categorySelected && _selectedCategory.Length > 0;
        NewTagButton.Visibility = tagging ? Visibility.Visible : Visibility.Collapsed;
        NewCategoryButton.Visibility = tagging ? Visibility.Visible : Visibility.Collapsed;
        RenameCategoryButton.Visibility = categorySelected ? Visibility.Visible : Visibility.Collapsed;
        DeleteCategoryButton.Visibility = categorySelected ? Visibility.Visible : Visibility.Collapsed;
        EditTagButton.Visibility = tagSelected ? Visibility.Visible : Visibility.Collapsed;
        DeleteTagButton.Visibility = tagSelected ? Visibility.Visible : Visibility.Collapsed;
        ResetButton.Visibility = tagging ? Visibility.Collapsed : Visibility.Visible;

        if (!tagging)
            CurrentTagText.Text = "点标签进行筛选。多个标签要同时满足。这里不能新建或修改标签。";
        else if (categorySelected)
            CurrentTagText.Text = "正在选择的标签分类：" + _selectedCategory + "。可以重命名、删除，或拖动调整顺序。";
        else if (tagSelected)
            CurrentTagText.Text = "正在选择的标签：" + CurrentTag()!.Name + "。可以修改、删除，或拖到分类上。";
        else
            CurrentTagText.Text = "可以新建标签或分类。把标签拖到分类上即可归类，拖动也能调整显示顺序。";
    }

    private Border CreateCategoryBlock(TagGroup group, SelectionSnapshot selection)
    {
        var display = group.Category.Length == 0 ? "未分类" : group.Category;
        var selected = _page == Page.Tagging && _categorySelected && _selectedCategory == group.Category && group.Category.Length > 0;
        var header = new Border
        {
            Background = selected ? BrushOf("#2563EB") : BrushOf("#2A2A2A"),
            BorderBrush = BrushOf("#3F3F46"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(8, 12, 8, 4),
            Cursor = _page == Page.Tagging && group.Category.Length > 0 ? Cursors.Hand : Cursors.Arrow,
            Tag = "category:" + group.Category,
            AllowDrop = _page == Page.Tagging,
            Child = new TextBlock
            {
                Text = display,
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White
            }
        };
        if (_page == Page.Tagging)
        {
            var categoryName = group.Category;
            header.PreviewMouseLeftButtonDown += CategoryHeader_MouseDown;
            header.PreviewMouseMove += CategoryHeader_MouseMove;
            header.PreviewMouseLeftButtonUp += (_, _) =>
            {
                if (_dragMoved)
                {
                    _dragMoved = false;
                    return;
                }

                SelectCategory(categoryName);
            };
            header.Drop += Category_Drop;
            header.DragOver += Drag_Over;
        }

        var panel = new StackPanel();
        panel.Children.Add(header);
        foreach (var tag in group.Tags)
            panel.Children.Add(CreateTagButton(tag, selection));
        panel.AllowDrop = _page == Page.Tagging;
        panel.Tag = "category:" + group.Category;
        if (_page == Page.Tagging)
        {
            panel.Drop += Category_Drop;
            panel.DragOver += Drag_Over;
        }

        return new Border { Child = panel, Tag = "category:" + group.Category };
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
        var managing = _page == Page.Tagging && !_categorySelected && _currentTagId == tag.Id;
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
            FontSize = 16,
            Background = BrushOf(tag.Color),
            Foreground = ForegroundFor(tag.Color),
            BorderBrush = managing
                ? Brushes.White
                : mark == TagMarkState.Partial
                    ? new SolidColorBrush(Color.FromRgb(0xFD, 0xE6, 0x8A))
                    : filtered || mark == TagMarkState.All ? Brushes.White : Darker(tag.Color),
            BorderThickness = new Thickness(managing ? 2 : 1),
            AllowDrop = _page == Page.Tagging,
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 8,
                ShadowDepth = 2,
                Direction = 270,
                Opacity = 0.45
            },
            ToolTip = mark == TagMarkState.Partial
                ? "只有一部分选中项有这个标签。再点一次，给还没有的项补上。"
                : tag.Name
        };
        button.Click += (_, _) =>
        {
            if (_dragMoved)
            {
                _dragMoved = false;
                return;
            }

            OnTagClicked(tag.Id);
        };
        if (_page == Page.Tagging)
        {
            button.PreviewMouseLeftButtonDown += Tag_MouseDown;
            button.PreviewMouseMove += Tag_MouseMove;
            button.Drop += Tag_Drop;
            button.DragOver += Drag_Over;
        }

        return button;
    }

    private void SelectCategory(string category)
    {
        if (category.Length == 0)
        {
            _categorySelected = false;
            _selectedCategory = "";
            Status("「未分类」用来放没有分类的标签，不能重命名或删除。");
        }
        else
        {
            _categorySelected = true;
            _selectedCategory = category;
            _currentTagId = null;
        }

        RebuildTags();
    }

    private void CategoryHeader_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _pressPoint = e.GetPosition(null);
        _dragMoved = false;
    }

    private void CategoryHeader_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || sender is not FrameworkElement element)
            return;
        if ((element.Tag as string)?.StartsWith("category:", StringComparison.Ordinal) != true)
            return;
        var category = ((string)element.Tag)["category:".Length..];
        if (category.Length == 0)
            return;
        if (!MovedEnough(e.GetPosition(null)))
            return;

        _dragMoved = true;
        DragDrop.DoDragDrop(element, new DataObject(typeof(string), "category:" + category), DragDropEffects.Move);
    }

    private void Tag_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _pressPoint = e.GetPosition(null);
        _dragMoved = false;
    }

    private void Tag_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || sender is not FrameworkElement element || element.Tag is not string id)
            return;
        if (!MovedEnough(e.GetPosition(null)))
            return;

        _dragMoved = true;
        DragDrop.DoDragDrop(element, new DataObject(typeof(string), "tag:" + id), DragDropEffects.Move);
    }

    private bool MovedEnough(Point point)
        => Math.Abs(point.X - _pressPoint.X) > 6 || Math.Abs(point.Y - _pressPoint.Y) > 6;

    private void Drag_Over(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(string)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void Category_Drop(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not string marker || !marker.StartsWith("category:", StringComparison.Ordinal))
            return;
        var category = marker["category:".Length..];
        AcceptDrop(e.Data.GetData(typeof(string)) as string, category, int.MaxValue);
        e.Handled = true;
    }

    private void Tag_Drop(object sender, DragEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not string tagId)
            return;
        var target = _store.FindById(tagId);
        if (target == null)
            return;
        var siblings = _store.GetTags().Where(item => item.Category == target.Category).Select(item => item.Id).ToList();
        var index = siblings.IndexOf(tagId);
        AcceptDrop(e.Data.GetData(typeof(string)) as string, target.Category, index < 0 ? 0 : index);
        e.Handled = true;
    }

    private void AcceptDrop(string? payload, string category, int index)
    {
        if (string.IsNullOrEmpty(payload))
            return;

        try
        {
            if (payload.StartsWith("tag:", StringComparison.Ordinal))
            {
                _store.MoveTag(payload["tag:".Length..], category, index);
                Status(category.Length == 0 ? "已把标签移到「未分类」。" : "已更新标签的分类或顺序。");
            }
            else if (payload.StartsWith("category:", StringComparison.Ordinal) && category.Length > 0)
            {
                _store.MoveCategoryBefore(payload["category:".Length..], category);
                Status("已调整标签分类的顺序。");
            }

            RebuildTags();
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }
    }

    private static Brush Darker(string hex)
    {
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            return new SolidColorBrush(Color.FromRgb(
                (byte)(color.R * 0.55),
                (byte)(color.G * 0.55),
                (byte)(color.B * 0.55)));
        }
        catch
        {
            return Brushes.Black;
        }
    }

    private void OnTagClicked(string id)
    {
        _currentTagId = id;
        _categorySelected = false;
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
