namespace KeelCompare.Core;

// Repeated blank lines can make a deleted paragraph displace every following
// replacement. Preserve exact content matches and reconsider only the separators.
internal static class ParagraphAlignment
{
    public static IEnumerable<Edit> Refine(LineSequence left, LineSequence right, List<Edit> edits, CancellationToken token)
    {
        for (int first = 0; first < edits.Count;)
        {
            int end = first + 1;
            while (end < edits.Count && OnlyBlanks(left, edits[end - 1], edits[end], token))
                end++;

            var start = edits[first];
            var last = edits[end - 1];
            int aEnd = last.Left + last.LeftCount, bEnd = last.Right + last.RightCount;
            int a = start.Left, b = start.Right;
            // Bound temporary keys on large rewrites and keep the normal fast path.
            const int maxParagraphLines = 4096;
            if (a == aEnd || b == bEnd || aEnd - a > maxParagraphLines || bEnd - b > maxParagraphLines ||
                (end == first + 1 && start.LeftCount == start.RightCount))
            {
                while (first < end)
                    yield return edits[first++];
                continue;
            }

            var x = Keys(left, a, aEnd, token);
            if (x.Count == 0)
            {
                while (first < end)
                    yield return edits[first++];
                continue;
            }
            var y = Keys(right, b, bEnd, token);
            bool shifted = false;
            int previous = -1;
            List<(int Left, int Right)> pairs = [];
            int edit = first;
            foreach (var (key, i) in x)
            {
                if (i < 0 || !y.TryGetValue(key, out int j) || j < 0)
                    continue;
                // Conflicting order suggests a move. Leave those blocks to Myers.
                if (j <= previous)
                {
                    shifted = false;
                    break;
                }
                previous = j;
                while (edits[edit].Left + edits[edit].LeftCount <= i)
                    edit++;
                var original = edits[edit];
                shifted |= j != original.Right + i - original.Left || j >= original.Right + original.RightCount;
                pairs.Add((i, j));
            }
            if (!shifted)
            {
                while (first < end)
                    yield return edits[first++];
                continue;
            }

            foreach (var (i, j) in pairs)
            {
                foreach (var gap in SequenceDiff.CompareRange(left, right, new Edit(a, i - a, b, j - b), token))
                    yield return gap;
                if (!left.Matches(i, right, j))
                    yield return new Edit(i, 1, j, 1);
                a = i + 1;
                b = j + 1;
            }
            foreach (var gap in SequenceDiff.CompareRange(left, right, new Edit(a, aEnd - a, b, bEnd - b), token))
                yield return gap;
            first = end;
        }
    }

    private static bool OnlyBlanks(LineSequence lines, Edit previous, Edit next, CancellationToken token)
    {
        for (int i = previous.Left + previous.LeftCount; i < next.Left; i++)
        {
            token.ThrowIfCancellationRequested();
            if (!lines.Body(i).IsEmpty)
                return false;
        }
        return true;
    }

    private static Dictionary<string, int> Keys(LineSequence lines, int start, int end, CancellationToken token)
    {
        Dictionary<string, int> keys = new(StringComparer.OrdinalIgnoreCase);
        for (int i = start; i < end; i++)
        {
            token.ThrowIfCancellationRequested();
            var body = lines.Body(i);
            int digits = 0;
            while (digits < Math.Min(12, body.Length) && char.IsAsciiDigit(body[digits]))
                digits++;
            int length = digits > 0 && digits + 1 < body.Length && body[digits] is '.' or ')' &&
                char.IsWhiteSpace(body[digits + 1]) ? digits + 1 : 32;
            if (body.Length < length)
                continue;
            string key = body[..length].ToString();
            if (!keys.TryAdd(key, i))
                keys[key] = -1;
        }
        return keys;
    }
}
