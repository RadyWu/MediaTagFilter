using System.Diagnostics;
using MediaTagFilter.Core;

namespace MediaTagFilter;

internal static class Dialogs
{
    public static readonly FontFamily UiFont = new("Microsoft YaHei UI, Segoe UI");

    public static string? AskText(Window owner, string title, string label, string initial)
    {
        var window = NewWindow(owner, title, 440);
        var box = new TextBox { Text = initial, Margin = new Thickness(16, 8, 16, 8), FontSize = 16 };
        string? result = null;
        var save = new Button { Content = "保存", Width = 88, Height = 32, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "取消", Width = 88, Height = 32, IsCancel = true };
        save.Click += (_, _) =>
        {
            result = box.Text;
            window.DialogResult = true;
        };
        window.Content = Stack(
            Note(label, new Thickness(16, 16, 16, 0)),
            box,
            Buttons(save, cancel));
        window.Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        return window.ShowDialog() == true ? result : null;
    }

    public static string? AskColor(Window owner, string current)
    {
        var window = NewWindow(owner, "标签颜色", 440);
        var box = new TextBox { Text = current, Margin = new Thickness(16, 8, 16, 8), FontSize = 16 };
        var swatches = new WrapPanel { Margin = new Thickness(16, 0, 16, 8) };
        foreach (var color in ColorCode.Suggestions)
        {
            var sample = color;
            var chip = new Button
            {
                Width = 36,
                Height = 36,
                Margin = new Thickness(0, 0, 8, 8),
                Background = Brush(sample),
                BorderBrush = Brushes.White,
                ToolTip = sample
            };
            chip.Click += (_, _) => box.Text = sample;
            swatches.Children.Add(chip);
        }

        string? result = null;
        var save = new Button { Content = "保存", Width = 88, Height = 32, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "取消", Width = 88, Height = 32, IsCancel = true };
        save.Click += (_, _) =>
        {
            result = box.Text;
            window.DialogResult = true;
        };
        window.Content = Stack(
            Note("点一个颜色，或输入 #RRGGBB。只会改主索引。", new Thickness(16, 16, 16, 0)),
            swatches,
            box,
            Buttons(save, cancel));
        return window.ShowDialog() == true ? result : null;
    }

    public static bool TryAskCategory(Window owner, string initial, IReadOnlyList<string> existing, out string category)
    {
        category = initial;
        var window = NewWindow(owner, "上级分类", 460);
        var box = new TextBox { Text = initial, Margin = new Thickness(16, 8, 16, 8), FontSize = 16 };
        var picks = new WrapPanel { Margin = new Thickness(16, 0, 16, 8) };
        foreach (var name in existing.Where(item => item.Length > 0)
                     .Distinct(StringComparer.CurrentCultureIgnoreCase)
                     .OrderBy(item => item, StringComparer.CurrentCultureIgnoreCase))
        {
            var pick = new Button { Content = name, Margin = new Thickness(0, 0, 8, 8) };
            var chosen = name;
            pick.Click += (_, _) => box.Text = chosen;
            picks.Children.Add(pick);
        }

        var clear = new Button { Content = "清空（未分类）", Margin = new Thickness(0, 0, 8, 8) };
        clear.Click += (_, _) => box.Text = "";
        picks.Children.Add(clear);

        string? result = null;
        var save = new Button { Content = "保存", Width = 88, Height = 32, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = "取消", Width = 88, Height = 32, IsCancel = true };
        save.Click += (_, _) =>
        {
            result = box.Text;
            window.DialogResult = true;
        };
        window.Content = Stack(
            Note("上级分类用来给标签分组。留空就是「未分类」。它不是另一个标签，也只写在主索引里。", new Thickness(16, 16, 16, 0)),
            box,
            picks,
            Buttons(save, cancel));
        if (window.ShowDialog() != true)
            return false;

        category = result ?? "";
        return true;
    }

    public static bool Confirm(Window owner, string title, string message, string accept)
    {
        var window = NewWindow(owner, title, 480);
        var accepted = false;
        var yes = new Button { Content = accept, Width = 88, Height = 32, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var no = new Button { Content = "取消", Width = 88, Height = 32, IsCancel = true };
        yes.Click += (_, _) =>
        {
            accepted = true;
            window.DialogResult = true;
        };
        window.Content = Stack(
            Note(message, new Thickness(16, 16, 16, 8)),
            Buttons(yes, no));
        window.ShowDialog();
        return accepted;
    }

    public static void ShowAbout(Window owner, string version, string dataDirectory)
    {
        var window = NewWindow(owner, "关于 MediaTagFilter", 540);
        var open = new Button { Content = "打开数据文件夹", Height = 32, Margin = new Thickness(0, 0, 8, 0) };
        var close = new Button { Content = "关闭", Width = 88, Height = 32, IsCancel = true, IsDefault = true };
        open.Click += (_, _) => OpenFolder(dataDirectory);
        var text = "MediaTagFilter " + version + "\n\n"
            + "给照片和视频所在的文件夹、文件打标签，再按标签筛选。\n"
            + "程序不会修改、重命名或移动这些文件，也不会往它们所在的磁盘写入任何内容。\n\n"
            + "标签数据在下面这个文件夹里，和程序放在一起，可以整个拷走：\n"
            + dataDirectory + "\n\n"
            + "许可证：MIT";
        window.Content = Stack(
            Note(text, new Thickness(16, 16, 16, 8)),
            Buttons(open, close));
        window.ShowDialog();
    }

    public static void OpenFolder(string path)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = "\"" + path + "\"",
            UseShellExecute = true
        });
    }

    private static Window NewWindow(Window owner, string title, double width)
    {
        return new Window
        {
            Title = title,
            Width = width,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = owner,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            FontFamily = UiFont,
            Background = Brushes.White
        };
    }

    private static TextBlock Note(string text, Thickness margin)
        => new()
        {
            Text = text,
            Margin = margin,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 22
        };

    private static UIElement Buttons(params Button[] buttons)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(16, 8, 16, 16)
        };
        foreach (var button in buttons)
            panel.Children.Add(button);
        return panel;
    }

    private static UIElement Stack(params UIElement[] children)
    {
        var panel = new StackPanel();
        foreach (var child in children)
            panel.Children.Add(child);
        return panel;
    }

    private static Brush Brush(string hex)
    {
        try
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }
        catch
        {
            return Brushes.Gray;
        }
    }
}
