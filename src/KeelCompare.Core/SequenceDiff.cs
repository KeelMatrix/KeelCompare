namespace KeelCompare.Core;

internal readonly record struct Edit(int Left, int LeftCount, int Right, int RightCount);

// Myers bisection. Only the current forward and reverse frontiers are needed,
// never a matrix or a trace of all previous edit distances.
internal sealed class SequenceDiff(TokenSequence left, TokenSequence right, CancellationToken cancellationToken)
{
    private const int MaxRadius = 512;
    private readonly List<Edit> _edits = [];

    public static List<Edit> Compare(TokenSequence left, TokenSequence right, CancellationToken cancellationToken)
        => CompareRange(left, right, new Edit(0, left.Count, 0, right.Count), cancellationToken);

    public static List<Edit> CompareRange(TokenSequence left, TokenSequence right, Edit range, CancellationToken cancellationToken)
    {
        var diff = new SequenceDiff(left, right, cancellationToken);
        diff.Visit(range.Left, range.Left + range.LeftCount, range.Right, range.Right + range.RightCount);
        return diff._edits;
    }

    private void Visit(int a, int aEnd, int b, int bEnd, bool allowAnchors = true)
    {
        cancellationToken.ThrowIfCancellationRequested();
        while (a < aEnd && b < bEnd && left.Matches(a, right, b))
        {
            a++;
            b++;
            if ((a & 1023) == 0)
                cancellationToken.ThrowIfCancellationRequested();
        }
        while (a < aEnd && b < bEnd && left.Matches(aEnd - 1, right, bEnd - 1))
        {
            aEnd--;
            bEnd--;
            if ((aEnd & 1023) == 0)
                cancellationToken.ThrowIfCancellationRequested();
        }

        int n = aEnd - a;
        int m = bEnd - b;
        if (n == 0 || m == 0)
        {
            Add(a, aEnd, b, bEnd);
            return;
        }

        if (n == 1 || m == 1)
        {
            // The only possible match partitions this span into two one-sided edits.
            for (int i = 1; i < Math.Max(n, m) - 1; i++)
            {
                if ((i & 1023) == 0)
                    cancellationToken.ThrowIfCancellationRequested();
                int x = n == 1 ? a : a + i;
                int y = m == 1 ? b : b + i;
                if (left.Matches(x, right, y))
                {
                    Add(a, x, b, y);
                    Add(x + 1, aEnd, y + 1, bEnd);
                    return;
                }
            }
        }
        else if (Math.Abs(n - m) <= 2 * MaxRadius && Bisect(a, n, b, m) is { } split)
        {
            Visit(a, a + split.X, b, b + split.Y, allowAnchors);
            Visit(a + split.X, aEnd, b + split.Y, bEnd, allowAnchors);
            return;
        }
        else if (allowAnchors)
        {
            var anchors = OrderedAnchors.Find(left, a, n, right, b, m, cancellationToken);
            if (anchors.Count != 0)
            {
                foreach (var (x, y) in anchors)
                {
                    Visit(a, x, b, y, false);
                    a = x + 1;
                    b = y + 1;
                }
                Visit(a, aEnd, b, bEnd, false);
                return;
            }
        }

        Add(a, aEnd, b, bEnd);
    }

    private void Add(int a, int aEnd, int b, int bEnd)
    {
        if (a == aEnd && b == bEnd)
            return;

        if (_edits.Count > 0)
        {
            var last = _edits[^1];
            if (last.Left + last.LeftCount == a && last.Right + last.RightCount == b)
            {
                _edits[^1] = new Edit(last.Left, aEnd - last.Left, last.Right, bEnd - last.Right);
                return;
            }
        }
        _edits.Add(new Edit(a, aEnd - a, b, bEnd - b));
    }

    private (int X, int Y)? Bisect(int a, int n, int b, int m)
    {
        int limit = (int)Math.Min(MaxRadius, ((long)n + m + 1) / 2);
        int origin = limit + 1;
        Span<int> forward = stackalloc int[2 * limit + 3];
        Span<int> backward = stackalloc int[2 * limit + 3];
        int delta = n - m;
        // Repeated runs can otherwise be scanned again on hundreds of diagonals.
        long remainingMatches = Math.Max(1_000_000L, 6L * (n + (long)m));

        for (int d = 0; d <= limit; d++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int pass = 0; pass < 2; pass++)
            {
                bool reverse = pass == 1;
                Span<int> current = reverse ? backward : forward;
                Span<int> other = reverse ? forward : backward;
                int otherDepth = reverse ? d : d - 1;
                for (int k = -d; k <= d; k += 2)
                {
                    // Diagonal k = x - y. Extend the further-reaching predecessor.
                    int index = origin + k;
                    int x = d == 0 ? 0
                        : k == -d || (k != d && current[index - 1] < current[index + 1])
                            ? current[index + 1] : current[index - 1] + 1;
                    int y = x - k;
                    int start = x;
                    while (x < n && y < m && left.Matches(
                        reverse ? a + n - x - 1 : a + x,
                        right, reverse ? b + m - y - 1 : b + y))
                    {
                        x++;
                        y++;
                        if ((x & 1023) == 0)
                            cancellationToken.ThrowIfCancellationRequested();
                    }
                    current[index] = x;
                    remainingMatches -= x - start;
                    if (remainingMatches < 0)
                        return null;

                    // Odd edit distances cross on the forward pass, even on the reverse.
                    int opposite = delta - k;
                    if ((delta & 1) != (reverse ? 0 : 1) || Math.Abs(opposite) > otherDepth)
                        continue;
                    if (x <= n && y <= m && other[origin + opposite] >= n - x)
                        return reverse ? (n - x, m - y) : (x, y);
                }
            }
        }
        return null;
    }
}
