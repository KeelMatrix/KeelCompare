namespace KeelCompare.Core;

// Large rewrites can exhaust the Myers search budget. Match equal tokens by
// occurrence number, then retain the longest increasing chain of those pairs.
// This also finds anchors in repeated text where unique-line matching fails.
internal static class OrderedAnchors
{
    // Store just an index per key. Non-negative indices refer to the indexed
    // side and complemented indices probe from the other side. Dictionary
    // collisions are resolved with the same comparison used by Myers.
    private sealed class TokenComparer(TokenSequence left, TokenSequence right) : IEqualityComparer<int>
    {
        public int GetHashCode(int index) => index >= 0 ? left.Hash(index) : right.Hash(~index);

        public bool Equals(int x, int y)
        {
            var a = x >= 0 ? left : right;
            var b = y >= 0 ? left : right;
            return a.Matches(x >= 0 ? x : ~x, b, y >= 0 ? y : ~y);
        }
    }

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

        var heads = new Dictionary<int, int>(new TokenComparer(left, right));
        var next = new int[n];
        for (int i = n - 1; i >= 0; i--)
        {
            if ((i & 1023) == 0)
                cancellationToken.ThrowIfCancellationRequested();

            int key = a + i;
            next[i] = heads.GetValueOrDefault(key, -1);
            heads[key] = i;
        }

        var tails = new List<int>();
        var partners = new int[n];
        for (int j = 0; j < m; j++)
        {
            if ((j & 1023) == 0)
                cancellationToken.ThrowIfCancellationRequested();

            int key = ~(b + j);
            if (!heads.TryGetValue(key, out int i) || i < 0)
                continue;

            heads[key] = next[i];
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
