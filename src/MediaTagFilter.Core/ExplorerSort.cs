using System.Runtime.InteropServices;

namespace MediaTagFilter.Core;

/// <summary>
/// 与 Windows 资源管理器相同的顺序。Windows 上调用外壳的 StrCmpLogicalW，
/// 数字段按数值比较，所以「11月4日」在「11月10日」前面。
/// </summary>
public static class ExplorerSort
{
    public static IComparer<string> Comparer { get; } = new LogicalComparer();

    public static int Compare(string? left, string? right)
    {
        if (OperatingSystem.IsWindows())
            return StrCmpLogicalW(left ?? "", right ?? "");

        return CompareLogical(left, right);
    }

    /// <summary>
    /// 与 StrCmpLogicalW 相同规则的实现，供非 Windows 测试使用。
    /// 两边同时是数字时按数值比；数值相同则前导零更少的在前。
    /// </summary>
    public static int CompareLogical(string? left, string? right)
    {
        if (ReferenceEquals(left, right))
            return 0;
        if (left is null)
            return -1;
        if (right is null)
            return 1;

        var i = 0;
        var j = 0;
        while (i < left.Length && j < right.Length)
        {
            var ca = left[i];
            var cb = right[j];
            if (IsAsciiDigit(ca) && IsAsciiDigit(cb))
            {
                var compared = CompareNumber(left, right, ref i, ref j);
                if (compared != 0)
                    return compared;
            }
            else
            {
                var compared = CompareChar(ca, cb);
                if (compared != 0)
                    return compared;
                i++;
                j++;
            }
        }

        if (i < left.Length)
            return 1;
        if (j < right.Length)
            return -1;
        return 0;
    }

    private static int CompareNumber(string left, string right, ref int i, ref int j)
    {
        var zerosLeft = 0;
        var zerosRight = 0;
        while (i < left.Length && left[i] == '0')
        {
            zerosLeft++;
            i++;
        }

        while (j < right.Length && right[j] == '0')
        {
            zerosRight++;
            j++;
        }

        var startLeft = i;
        var startRight = j;
        while (i < left.Length && IsAsciiDigit(left[i]))
            i++;
        while (j < right.Length && IsAsciiDigit(right[j]))
            j++;

        var lengthLeft = i - startLeft;
        var lengthRight = j - startRight;
        if (lengthLeft != lengthRight)
            return lengthLeft.CompareTo(lengthRight);

        for (var k = 0; k < lengthLeft; k++)
        {
            var compared = left[startLeft + k].CompareTo(right[startRight + k]);
            if (compared != 0)
                return compared;
        }

        return zerosLeft.CompareTo(zerosRight);
    }

    private static int CompareChar(char left, char right)
    {
        var folded = char.ToUpperInvariant(left).CompareTo(char.ToUpperInvariant(right));
        return folded;
    }

    private static bool IsAsciiDigit(char value) => value is >= '0' and <= '9';

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int StrCmpLogicalW(string psz1, string psz2);

    private sealed class LogicalComparer : IComparer<string>
    {
        public int Compare(string? x, string? y) => ExplorerSort.Compare(x, y);
    }
}
