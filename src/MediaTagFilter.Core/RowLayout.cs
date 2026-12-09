namespace MediaTagFilter.Core;

/// <summary>
/// 把文件分成固定宽度的行，供缩略图网格使用。真正的虚拟化交给界面里的列表。
/// </summary>
public static class RowLayout
{
    public static int ColumnsForWidth(double viewportWidth, double cellWidth)
    {
        if (cellWidth <= 0)
            return 1;
        if (viewportWidth < cellWidth)
            return 1;
        return Math.Max(1, (int)Math.Floor(viewportWidth / cellWidth));
    }

    public static IReadOnlyList<IReadOnlyList<T>> Chunk<T>(IReadOnlyList<T> items, int columns)
    {
        if (columns < 1)
            columns = 1;

        var rows = new List<IReadOnlyList<T>>();
        for (var i = 0; i < items.Count; i += columns)
        {
            var count = Math.Min(columns, items.Count - i);
            var row = new T[count];
            for (var j = 0; j < count; j++)
                row[j] = items[i + j];
            rows.Add(row);
        }

        return rows;
    }
}
