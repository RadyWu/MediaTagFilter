using System.Collections.ObjectModel;
using MediaTagFilter.Core;

namespace MediaTagFilter;

public partial class MainWindow : Window
{
    private readonly TagStore _store;
    private readonly ThumbnailQueue _thumbnails;
    private readonly HashSet<string> _directoryFilter = new(StringComparer.Ordinal);
    private readonly HashSet<string> _fileFilter = new(StringComparer.Ordinal);
    private readonly List<FileItemVm> _folderFiles = [];

    private IReadOnlyList<VolumeInfo> _volumes = [];
    private VolumeMap _volumeMap = VolumeMap.FromVolumes([]);
    private ObservableCollection<DirNode> _roots = [];
    private List<FileItemVm> _shownFiles = [];
    private Page _page = Page.DirectoryFilter;
    private string? _currentTagId;
    private string? _browsedPath;
    private int _directoryGeneration;
    private int _browseGeneration;
    private int _columns = -1;
    private int _fileAnchor = -1;

    public ThumbnailLayout Thumbnails { get; } = new();

    private enum Page
    {
        DirectoryFilter,
        FileFilter,
        Tagging
    }

    public MainWindow(TagStore store)
    {
        InitializeComponent();
        _store = store;
        _thumbnails = new ThumbnailQueue(Dispatcher);
        Title = "MediaTagFilter " + AppVersion.Current;
        DataPathText.Text = "标签数据：" + store.DataDirectory;
        FolderTree.ItemsSource = _roots;
        FilterFolderTree.ItemsSource = _roots;
        ShowPage(Page.DirectoryFilter);
        Loaded += async (_, _) => await RefreshVolumesAsync();
    }

    protected override void OnClosed(EventArgs e)
    {
        _thumbnails.Dispose();
        base.OnClosed(e);
    }

    private void TabDirectories_Click(object sender, RoutedEventArgs e) => ShowPage(Page.DirectoryFilter);

    private void TabFiles_Click(object sender, RoutedEventArgs e) => ShowPage(Page.FileFilter);

    private void TabTagging_Click(object sender, RoutedEventArgs e) => ShowPage(Page.Tagging);

    private void ShowPage(Page page)
    {
        _page = page;
        DirectoryFilterPage.Visibility = page == Page.DirectoryFilter ? Visibility.Visible : Visibility.Collapsed;
        BrowserPage.Visibility = page == Page.DirectoryFilter ? Visibility.Collapsed : Visibility.Visible;
        SelectAllButton.Visibility = page == Page.Tagging ? Visibility.Visible : Visibility.Collapsed;
        if (page != Page.Tagging)
            ClearFileSelection();
        StyleTab(TabDirectories, page == Page.DirectoryFilter);
        StyleTab(TabFiles, page == Page.FileFilter);
        StyleTab(TabTagging, page == Page.Tagging);
        DirectoryFilterHint.Text = "左边是全部文件夹，不会按标签隐藏，名字后面是这个文件夹自己的标签。右边只列出符合筛选的文件夹。点选多个标签时要同时满足。没选标签时，右边显示所有打过标签的文件夹。点「重置」清空选择。双击右边一行，用资源管理器打开。";
        if (page == Page.FileFilter)
            FilePaneHint.Text = "左侧可以打开任意文件夹，不会按标签隐藏文件夹。右侧先显示该文件夹里的照片和视频；点了标签之后，只留下同时带有这些标签的文件。只显示缩略图和文件名。";
        else if (page == Page.Tagging)
            FilePaneHint.Text = "左侧选择文件夹，或右侧选择文件，一次只能选一边。点标签就写入。✓ 表示选中项都有这个标签，再点一次会去掉。– 表示只有一部分有，再点一次会补上。拖动标签可以改顺序或归入分类。";
        RebuildTags();
        if (page == Page.DirectoryFilter)
            _ = RefreshDirectoriesAsync();
        else
            ApplyFileView();
    }

    private static void StyleTab(Button button, bool selected)
    {
        button.Background = new SolidColorBrush(selected
            ? Color.FromRgb(0x25, 0x63, 0xEB)
            : Color.FromRgb(0x1A, 0x1A, 0x1A));
        button.BorderBrush = new SolidColorBrush(selected
            ? Color.FromRgb(0x60, 0xA5, 0xFA)
            : Color.FromRgb(0x4B, 0x55, 0x63));
        button.BorderThickness = new Thickness(1);
        button.Foreground = Brushes.White;
        button.FontWeight = selected ? FontWeights.Bold : FontWeights.Normal;
    }

    private void About_Click(object sender, RoutedEventArgs e)
        => Dialogs.ShowAbout(this, AppVersion.Current, _store.DataDirectory);

    private async void RefreshVolumes_Click(object sender, RoutedEventArgs e) => await RefreshVolumesAsync();

    private void Status(string text) => StatusText.Text = text;

    private void ShowError(Exception ex)
    {
        var message = ex is TagStoreException ? ex.Message : "操作没有完成。\n" + ex.Message;
        MessageBox.Show(this, message, "MediaTagFilter", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
