using System.Windows.Documents;
using System.Windows.Media.Imaging;

namespace MediaTagFilter;

public partial class MainWindow
{
    private FrameworkElement? _pressElement;
    private ReorderSession? _reorder;

    private void Reorder_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not string payload)
            return;
        if (payload.StartsWith("category:", StringComparison.Ordinal) && payload.Length == "category:".Length)
            return;

        _pressElement = element;
        _pressPoint = e.GetPosition(null);
        _dragMoved = false;
    }

    private void Reorder_MouseMove(object sender, MouseEventArgs e)
    {
        if (_reorder != null || e.LeftButton != MouseButtonState.Pressed || _pressElement == null)
            return;
        if (!MovedEnough(e.GetPosition(null)))
            return;
        if (_pressElement.Tag is not string payload)
            return;

        StartReorder(_pressElement, payload, e.GetPosition(_pressElement));
    }

    private bool MovedEnough(Point point)
        => Math.Abs(point.X - _pressPoint.X) > 6 || Math.Abs(point.Y - _pressPoint.Y) > 6;

    private void StartReorder(FrameworkElement source, string payload, Point grab)
    {
        if (payload.StartsWith("category:", StringComparison.Ordinal))
        {
            foreach (var block in CategoryBlocks())
            {
                if (block.Element.Tag as string == payload)
                {
                    source = block.Element;
                    break;
                }
            }
        }

        var width = Math.Max(1, source.ActualWidth);
        var height = Math.Max(1, source.ActualHeight);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width), (int)Math.Ceiling(height), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(source);
        bitmap.Freeze();

        var placeholder = new Border
        {
            Height = 0,
            Margin = source.Margin,
            Background = new SolidColorBrush(Color.FromArgb(48, 255, 255, 255)),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            IsHitTestVisible = false
        };

        if (source.Parent is Panel sourceParent)
            sourceParent.Children.Remove(source);
        var layer = AdornerLayer.GetAdornerLayer(this);
        var ghost = new DragGhost(this, bitmap, width, height);
        layer?.Add(ghost);

        _reorder = new ReorderSession(source, payload, placeholder, ghost, height, grab);
        _dragMoved = true;
        TagListPanel.CaptureMouse();
        TagListPanel.MouseMove += Reorder_PanelMove;
        TagListPanel.MouseLeftButtonUp += Reorder_PanelUp;
        TagListPanel.LostMouseCapture += Reorder_LostCapture;
        MoveGhost(Mouse.GetPosition(this));
        UpdateGap(Mouse.GetPosition(TagListPanel));
    }

    private void Reorder_PanelMove(object sender, MouseEventArgs e)
    {
        if (_reorder == null)
            return;
        MoveGhost(e.GetPosition(this));
        UpdateGap(e.GetPosition(TagListPanel));
    }

    private void Reorder_PanelUp(object sender, MouseButtonEventArgs e)
    {
        FinishReorder(commit: true);
    }

    private void Reorder_LostCapture(object sender, MouseEventArgs e)
    {
        if (_reorder != null)
            FinishReorder(commit: false);
    }

    private void MoveGhost(Point windowPoint)
    {
        if (_reorder == null)
            return;
        _reorder.Ghost.Move(new Point(windowPoint.X - _reorder.Grab.X, windowPoint.Y - _reorder.Grab.Y));
    }

    private void UpdateGap(Point panelPoint)
    {
        if (_reorder == null)
            return;

        if (_reorder.Payload.StartsWith("category:", StringComparison.Ordinal))
            PlaceCategoryGap(panelPoint);
        else
            PlaceTagGap(panelPoint);
    }

    private void PlaceCategoryGap(Point panelPoint)
    {
        var blocks = CategoryBlocks().Where(block => block.Element != _reorder!.Source && block.Category.Length > 0).ToList();
        var index = 0;
        foreach (var block in blocks)
        {
            if (panelPoint.Y > Midpoint(block.Element))
                index++;
            else
                break;
        }

        _reorder!.Category = "";
        _reorder.Index = index;
        MovePlaceholder(TagListPanel, IndexOfCategoryBlock(index), _reorder.Height);
    }

    private void PlaceTagGap(Point panelPoint)
    {
        var blocks = CategoryBlocks();
        if (blocks.Count == 0 || _reorder == null)
            return;

        var block = blocks[0];
        var best = double.MaxValue;
        foreach (var candidate in blocks)
        {
            var top = TopInPanel(candidate.Element);
            var center = top + candidate.Element.ActualHeight / 2;
            var distance = Math.Abs(panelPoint.Y - center);
            if (distance < best)
            {
                best = distance;
                block = candidate;
            }
        }

        var tags = TagButtons(block.Panel).Where(button => button != _reorder.Source).ToList();
        var index = 0;
        foreach (var button in tags)
        {
            if (panelPoint.Y > Midpoint(button))
                index++;
            else
                break;
        }

        _reorder.Category = block.Category;
        _reorder.Index = index;
        MovePlaceholder(block.Panel, index + 1, _reorder.Height);
    }

    private void MovePlaceholder(Panel parent, int index, double height)
    {
        if (_reorder == null)
            return;
        var slot = _reorder.Placeholder;
        if (index < 0)
            index = 0;
        if (index > parent.Children.Count)
            index = parent.Children.Count;
        if (slot.Parent is Panel current)
        {
            var currentIndex = current.Children.IndexOf(slot);
            if (current == parent && (currentIndex == index || currentIndex + 1 == index))
                return;
            current.Children.Remove(slot);
            if (current == parent && currentIndex >= 0 && currentIndex < index)
                index--;
        }

        if (index > parent.Children.Count)
            index = parent.Children.Count;
        parent.Children.Insert(index, slot);
        slot.BeginAnimation(HeightProperty, new System.Windows.Media.Animation.DoubleAnimation(height, TimeSpan.FromMilliseconds(140))
        {
            EasingFunction = new System.Windows.Media.Animation.QuadraticEase
            {
                EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
            }
        });
    }

    private void FinishReorder(bool commit)
    {
        var session = _reorder;
        if (session == null)
            return;
        _reorder = null;
        TagListPanel.MouseMove -= Reorder_PanelMove;
        TagListPanel.MouseLeftButtonUp -= Reorder_PanelUp;
        TagListPanel.LostMouseCapture -= Reorder_LostCapture;
        if (TagListPanel.IsMouseCaptured)
            TagListPanel.ReleaseMouseCapture();
        AdornerLayer.GetAdornerLayer(this)?.Remove(session.Ghost);
        if (session.Placeholder.Parent is Panel parent)
            parent.Children.Remove(session.Placeholder);

        if (!commit)
        {
            RebuildTags();
            return;
        }

        try
        {
            if (session.Payload.StartsWith("tag:", StringComparison.Ordinal))
            {
                var id = session.Payload["tag:".Length..];
                _store.MoveTag(id, session.Category, session.Index);
                Status(session.Category.Length == 0 ? "已把标签移到「未分类」。" : "已更新标签的分类或顺序。");
            }
            else if (session.Payload.StartsWith("category:", StringComparison.Ordinal))
            {
                var name = session.Payload["category:".Length..];
                if (name.Length > 0)
                {
                    _store.MoveCategoryTo(name, session.Index);
                    Status("已调整标签分类的顺序。");
                }
            }
        }
        catch (Exception ex)
        {
            ShowError(ex);
        }

        _dragMoved = true;
        RebuildTags();
    }

    private List<CategoryBlock> CategoryBlocks()
    {
        var blocks = new List<CategoryBlock>();
        foreach (var child in TagListPanel.Children)
        {
            if (child is not Border border || border.Tag is not string marker || !marker.StartsWith("category:", StringComparison.Ordinal))
                continue;
            if (border.Child is not StackPanel panel)
                continue;
            blocks.Add(new CategoryBlock(border, panel, marker["category:".Length..]));
        }

        return blocks;
    }

    private static List<Button> TagButtons(StackPanel panel)
        => panel.Children.OfType<Button>().ToList();

    private int IndexOfCategoryBlock(int indexAmongNamed)
    {
        var seen = 0;
        for (var i = 0; i < TagListPanel.Children.Count; i++)
        {
            if (TagListPanel.Children[i] is not Border border || border.Tag is not string marker || !marker.StartsWith("category:", StringComparison.Ordinal))
                continue;
            var category = marker["category:".Length..];
            if (category.Length == 0 || border == _reorder?.Source)
                continue;
            if (seen == indexAmongNamed)
                return i;
            seen++;
        }

        for (var i = 0; i < TagListPanel.Children.Count; i++)
        {
            if (TagListPanel.Children[i] is Border border && border.Tag is string marker && marker == "category:")
                return i;
        }

        return TagListPanel.Children.Count;
    }

    private double Midpoint(FrameworkElement element)
        => TopInPanel(element) + element.ActualHeight / 2;

    private double TopInPanel(FrameworkElement element)
    {
        if (element.ActualHeight <= 0 || PresentationSource.FromVisual(element) == null)
            return double.MaxValue;
        return element.TransformToAncestor(TagListPanel).Transform(new Point(0, 0)).Y;
    }

    private sealed class ReorderSession
    {
        public ReorderSession(FrameworkElement source, string payload, Border placeholder, DragGhost ghost, double height, Point grab)
        {
            Source = source;
            Payload = payload;
            Placeholder = placeholder;
            Ghost = ghost;
            Height = height;
            Grab = grab;
        }

        public FrameworkElement Source { get; }
        public string Payload { get; }
        public Border Placeholder { get; }
        public DragGhost Ghost { get; }
        public double Height { get; }
        public Point Grab { get; }
        public string Category { get; set; } = "";
        public int Index { get; set; }
    }

    private sealed class DragGhost : Adorner
    {
        private readonly ImageSource _image;
        private readonly double _width;
        private readonly double _height;
        private Point _position;

        public DragGhost(UIElement adorned, ImageSource image, double width, double height)
            : base(adorned)
        {
            _image = image;
            _width = width;
            _height = height;
            IsHitTestVisible = false;
        }

        public void Move(Point position)
        {
            _position = position;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            drawingContext.DrawImage(_image, new Rect(_position, new Size(_width, _height)));
        }
    }

    private readonly record struct CategoryBlock(Border Element, StackPanel Panel, string Category);
}
