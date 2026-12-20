using ICSharpCode.AvalonEdit.Document;

namespace KeelCompare.Windows;

/// <summary>Tracks the extra line separators that AvalonEdit's CR/LF document model does not index.</summary>
internal sealed class UnicodeLineBreaks
{
    public static readonly char[] Characters = ['\u0085', '\u2028', '\u2029'];
    private readonly List<int> _offsets = [];

    public int Count => _offsets.Count;
    public int this[int index] => _offsets[index];

    public static bool IsExtraBreak(char value) => value is '\u0085' or '\u2028' or '\u2029';

    public int CountBefore(int offset)
    {
        int index = _offsets.BinarySearch(offset);
        return index >= 0 ? index : ~index;
    }

    public int PhysicalStart(int offset, int documentLineStart)
    {
        int preceding = CountBefore(offset) - 1;
        return preceding >= 0 ? Math.Max(documentLineStart, _offsets[preceding] + 1) : documentLineStart;
    }

    public void Reset(string text)
    {
        _offsets.Clear();
        InsertBreaks(0, 0, text);
    }

    public void ApplyChange(DocumentChangeEventArgs change)
    {
        int first = CountBefore(change.Offset);
        int end = CountBefore(change.Offset + change.RemovalLength);
        _offsets.RemoveRange(first, end - first);
        int delta = change.InsertionLength - change.RemovalLength;
        if (delta != 0)
        {
            for (int i = first; i < _offsets.Count; i++)
                _offsets[i] += delta;
        }
        if (change.InsertionLength > 0)
            InsertBreaks(first, change.Offset, change.InsertedText.Text);
    }

    private void InsertBreaks(int index, int offset, string text)
    {
        int position = text.IndexOfAny(Characters);
        if (position < 0)
            return;
        var added = new List<int>();
        while (position >= 0)
        {
            added.Add(offset + position);
            position = text.IndexOfAny(Characters, position + 1);
        }
        _offsets.InsertRange(index, added);
    }
}
