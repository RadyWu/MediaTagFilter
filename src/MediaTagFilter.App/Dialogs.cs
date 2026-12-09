using System.Diagnostics;
using MediaTagFilter.Core;

namespace MediaTagFilter;

internal sealed record TagEditorResult(string Name, string Category);

internal static class Dialogs
{
    public static readonly FontFamily UiFont = new("Microsoft YaHei UI, Segoe UI");

    public static string? AskText(Window owner, string title, string label, string initial)
    {
        var window = NewWindow(owner, title, 440);
        var box = Input(initial);
        string? result = null;
        var save = ActionButton("保存");
        var cancel = ActionButton("取消");
        cancel.IsCancel = true;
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

    public static TagEditorResult? EditTag(
        Window owner,
        string title,
        string name,
        string category,
        IReadOnlyList<string> categories)
    {
        var window = NewWindow(owner, title, 480);
        var nameBox = Input(name);
        var chosenCategory = category;
        var categoryPanel = new WrapPanel { Margin = new Thickness(16, 4, 16, 8) };

        void RefreshCategories()
        {
            categoryPanel.Children.Clear();
            if (categories.Count == 0)
            {
                categoryPanel.Children.Add(Note("还没有标签分类。可以先不选。", new Thickness(0)));
                return;
            }

            foreach (var item in categories)
            {
                var selected = item == chosenCategory;
                var chip = new Button
                {
                    Content = item,
                    Margin = new Thickness(0, 0, 8, 8),
                    Background = selected ? Brush("#2563EB") : Brush("#2A2A2A"),
                    Foreground = Brushes.White,
                    BorderBrush = selected ? Brush("#93C5FD") : Brush("#3F3F46")
                };
                var picked = item;
                chip.Click += (_, _) =>
                {
                    chosenCategory = chosenCategory == picked ? "" : picked;
                    RefreshCategories();
                };
                categoryPanel.Children.Add(chip);
            }
        }

        RefreshCategories();

        TagEditorResult? result = null;
        var save = ActionButton("保存");
        var cancel = ActionButton("取消");
        cancel.IsCancel = true;
        save.Click += (_, _) =>
        {
            result = new TagEditorResult(nameBox.Text, chosenCategory);
            window.DialogResult = true;
        };

        window.Content = Stack(
            nameBox,
            Note("标签分类", new Thickness(16, 4, 16, 0)),
            categoryPanel,
            Note("颜色跟着分类走。同一分类里的标签颜色相同。", new Thickness(16, 0, 16, 0)),
            Buttons(save, cancel));
        window.Loaded += (_, _) =>
        {
            nameBox.Focus();
            nameBox.SelectAll();
        };
        return window.ShowDialog() == true ? result : null;
    }

    public static string? PickColor(Window owner, string title, string current)
    {
        var window = NewWindow(owner, title, 480);
        var chosen = current;
        var swatches = new WrapPanel { Margin = new Thickness(16, 8, 16, 8) };

        void Refresh()
        {
            swatches.Children.Clear();
            var samples = new List<string>(ColorCode.Suggestions);
            if (ColorCode.TryNormalize(current, out var normalized)
                && samples.All(sample => !string.Equals(sample, normalized, StringComparison.OrdinalIgnoreCase)))
            {
                samples.Insert(0, normalized);
            }

            foreach (var sample in samples)
            {
                var selected = string.Equals(sample, chosen, StringComparison.OrdinalIgnoreCase);
                var chip = new Button
                {
                    Width = 36,
                    Height = 36,
                    Margin = new Thickness(0, 0, 8, 8),
                    Background = Brush(sample),
                    BorderBrush = selected ? Brushes.White : Brush("#111111"),
                    BorderThickness = new Thickness(selected ? 3 : 2),
                    ToolTip = sample
                };
                var picked = sample;
                chip.Click += (_, _) =>
                {
                    chosen = picked;
                    Refresh();
                };
                swatches.Children.Add(chip);
            }
        }

        Refresh();
        string? result = null;
        var save = ActionButton("保存");
        var cancel = ActionButton("取消");
        cancel.IsCancel = true;
        save.Click += (_, _) =>
        {
            result = chosen;
            window.DialogResult = true;
        };
        window.Content = Stack(
            Note("这个分类里的标签都会使用这个颜色。", new Thickness(16, 16, 16, 0)),
            swatches,
            Buttons(save, cancel));
        return window.ShowDialog() == true ? result : null;
    }

    public static bool Confirm(Window owner, string title, string message, string accept)
    {
        var window = NewWindow(owner, title, 480);
        var accepted = false;
        var yes = ActionButton(accept);
        var no = ActionButton("取消");
        no.IsCancel = true;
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
        var open = ActionButton("打开数据文件夹");
        var close = ActionButton("关闭");
        close.IsCancel = true;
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
            FontSize = 16,
            Foreground = Brush("#F5F5F5"),
            Background = Brush("#1C1C1C")
        };
    }

    private static TextBox Input(string text)
        => new()
        {
            Text = text,
            Margin = new Thickness(16, 16, 16, 8),
            FontSize = 16,
            Padding = new Thickness(8, 6, 8, 6),
            Background = Brush("#2A2A2A"),
            Foreground = Brushes.White,
            BorderBrush = Brush("#3F3F46"),
            CaretBrush = Brushes.White
        };

    private static Button ActionButton(string content)
        => new()
        {
            Content = content,
            Width = 148,
            Height = 36,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };

    private static TextBlock Note(string text, Thickness margin)
        => new()
        {
            Text = text,
            Margin = margin,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 24,
            FontSize = 16,
            Foreground = Brush("#E5E7EB")
        };

    private static UIElement Buttons(params Button[] buttons)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 8, 8, 16)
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
