namespace Droll.Client.Tools;

public enum DiffKind { Same, Added, Removed, Gap }

public record DiffLine(DiffKind Kind, int Number, string Text);

public record Diff(string Path, List<DiffLine> Lines, int Added, int Removed)
{
    private const int Context = 3;
    private const long MaxCells = 6_000_000;

    public static Diff Create(string path, string before, string after)
    {
        var (a, b) = (Split(before), Split(after));
        var start = 0;
        while (start < a.Length && start < b.Length && a[start] == b[start]) start++;
        var end = 0;
        while (end < a.Length - start && end < b.Length - start && a[^(end + 1)] == b[^(end + 1)]) end++;

        var lines = new List<DiffLine>();
        for (var i = 0; i < start; i++) lines.Add(new(DiffKind.Same, i + 1, a[i]));
        Middle(lines, a, b, start, a.Length - end, b.Length - end);
        for (var i = end; i > 0; i--) lines.Add(new(DiffKind.Same, b.Length - i + 1, b[^i]));
        return new Diff(path, Shorten(lines), lines.Count(l => l.Kind == DiffKind.Added), lines.Count(l => l.Kind == DiffKind.Removed));
    }

    private static string[] Split(string text) => text.Length == 0 ? [] : (text.EndsWith('\n') ? text[..^1] : text).Split('\n');

    private static void Middle(List<DiffLine> lines, string[] a, string[] b, int start, int endA, int endB)
    {
        var (n, m) = (endA - start, endB - start);
        if ((long)n * m > MaxCells)
        {
            for (var i = start; i < endA; i++) lines.Add(new(DiffKind.Removed, i + 1, a[i]));
            for (var i = start; i < endB; i++) lines.Add(new(DiffKind.Added, i + 1, b[i]));
            return;
        }
        var lengths = new int[n + 1, m + 1];
        for (var i = n - 1; i >= 0; i--)
            for (var j = m - 1; j >= 0; j--)
                lengths[i, j] = a[start + i] == b[start + j] ? lengths[i + 1, j + 1] + 1 : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
        var (x, y) = (0, 0);
        while (x < n || y < m)
        {
            if (x < n && y < m && a[start + x] == b[start + y])
            {
                lines.Add(new(DiffKind.Same, start + y + 1, b[start + y]));
                x++;
                y++;
            }
            else if (x < n && (y == m || lengths[x + 1, y] >= lengths[x, y + 1])) lines.Add(new(DiffKind.Removed, start + x + 1, a[start + x++]));
            else lines.Add(new(DiffKind.Added, start + y + 1, b[start + y++]));
        }
    }

    private static List<DiffLine> Shorten(List<DiffLine> all)
    {
        var keep = new bool[all.Count];
        for (var i = 0; i < all.Count; i++)
        {
            if (all[i].Kind == DiffKind.Same) continue;
            for (var j = Math.Max(0, i - Context); j <= Math.Min(all.Count - 1, i + Context); j++) keep[j] = true;
        }
        var lines = new List<DiffLine>();
        for (var i = 0; i < all.Count; i++)
        {
            if (keep[i]) lines.Add(all[i]);
            else if (lines.Count > 0 && lines[^1].Kind != DiffKind.Gap) lines.Add(new(DiffKind.Gap, 0, ""));
        }
        if (lines.Count > 0 && lines[^1].Kind == DiffKind.Gap) lines.RemoveAt(lines.Count - 1);
        return lines;
    }
}
