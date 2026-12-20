namespace KeelCompare.Core;

// Large rewrites can exhaust the Myers search budget. Match equal tokens by
// occurrence number, then retain the longest increasing chain of those pairs.
// This also finds anchors in repeated text where unique-line matching fails.
internal static class OrderedAnchors
{
    public static List<(int Left, int Right)> Find(
        TokenSequence left, int a, int n, TokenSequence right, int b, int m,
        CancellationToken cancellationToken)
    {
        // Index the smaller side. Every index can participate in at most one pair.
        bool swapped = n > m;
        if (swapped)
        {
            (left, right) = (right, left);
            (a, b) = (b, a);
            (n, m) = (m, n);
        }

        var heads = new Dictionary<int, int>();
        var next = new int[n];
        for (int i = n - 1; i >= 0; i--)
        {
            if ((i & 1023) == 0)
                cancellationToken.ThrowIfCancellationRequested();

            int hash = left.Hash(a + i);
            next[i] = heads.GetValueOrDefault(hash, -1);
            heads[hash] = i;
        }

        var tails = new List<int>();
        var partners = new int[n];
        for (int j = 0; j < m; j++)
        {
            if ((j & 1023) == 0)
                cancellationToken.ThrowIfCancellationRequested();

            int hash = right.Hash(b + j);
            if (!heads.TryGetValue(hash, out int i) || i < 0)
                continue;

            heads[hash] = next[i];
            // Never consider hash equality proof of text equality.
            if (!left.Matches(a + i, right, b + j))
                continue;

            int slot = ~tails.BinarySearch(i);
            // Reuse each consumed occurrence link as a predecessor in the chain.
            next[i] = slot == 0 ? -1 : tails[slot - 1];
            partners[i] = j;
            if (slot == tails.Count)
                tails.Add(i);
            else
                tails[slot] = i;
        }

        var anchors = new List<(int, int)>(tails.Count);
        for (int i = tails.Count == 0 ? -1 : tails[^1]; i >= 0; i = next[i])
        {
            if ((anchors.Count & 1023) == 0)
                cancellationToken.ThrowIfCancellationRequested();
            int x = a + i, y = b + partners[i];
            anchors.Add(swapped ? (y, x) : (x, y));
        }
        anchors.Reverse();
        return anchors;
    }
}
