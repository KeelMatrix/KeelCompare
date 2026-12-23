# Text comparison

`KeelCompare.Core` has no UI or file dependencies. A `TextComparer` is stateless and safe to share. Its methods run synchronously. Run them on a worker thread for large inputs and pass a cancellation token for the current workspace snapshot.

## Request only the detail you need

```csharp
using KeelCompare.Core;

var comparer = new TextComparer();
var left = "Title\r\nThe colour is blue.";
var right = "Title\r\nThe color is blue.";
var result = comparer.Compare(left, right, new ComparisonOptions());

// This example has one changed line, one changed word and one deleted character.
var line = result.Changes[0];
var words = result.CompareWords(0);
var word = words.Changes[0];
var deletion = words.CompareCharacters(0)[0];
var removed = left.AsSpan(deletion.Left.Start, deletion.Left.Length); // "u"
```

Use `result.Status` to distinguish `Identical`, `EqualWithFilters` and `Different`. Only the last has changes. Each detail index is local to its parent collection. Each text offset is absolute in the corresponding original string. Results keep references to the input snapshots. Detail calls compute fresh immutable results, so a viewer can keep just the visible details.

## Range conventions

- Ranges are ordered, zero-based and half-open. `TextRange` uses UTF-16 code units, matching .NET string indexing. A zero length marks an insertion point. An empty left side is an addition, an empty right side a removal.
- `LineRange.Start` and `Count` refer to physical lines. `LineRange.Text` includes their terminators. CRLF is atomic. Lone CR, LF, NEL, line separator and paragraph separator also end lines. Empty text has zero lines. A final terminator creates no extra line.
- Applying exact changes in reverse document order to the left input yields the right input. Filtered results describe visible differences. A physical line range can enclose ignored blank lines. Inline highlights exclude ignored gaps.

## Paragraph and display alignment

Repeated blank lines can pair unrelated edits after a paragraph is removed. [ParagraphAlignment](../src/KeelCompare.Core/ParagraphAlignment.cs) reconsiders edits separated only by blank matches. It looks for unique numbered labels such as `6.` or `6)` followed by whitespace, or a shared 32-unit UTF-16 prefix after trimming. It compares these keys without regard to case. They guide pairing only. The comparison options still determine equality.

Conflicting order or a span over 4,096 lines on either side leaves the original edits in place. When a pair has shifted, the engine compares the gaps between pairs again. Each resulting block retains its original source coordinates.

The application builds a `LineAlignment` using `TextLineIndex`. If different line endings produce a multiline replacement, a second comparison ignoring ending style can locate corresponding lines within the block. This preserves the original change and its merge range.

Linked editors add display space for missing lines and unequal wrap heights. These gaps consume no document characters. Aligned review renders only visible rows. In word mode, the application can join neighboring highlights across spaces and tabs. Character comparison and partial merges still use the original token ranges.

## Applying edits

`ChangeTransfer` creates a single destination edit using the original offsets. In exact mode it copies the source block's text verbatim. When blank lines are ignored, it copies visible source lines and retains destination blank lines. If a copied final line has no terminator, trailing ignored blanks may move before it so that it remains unterminated.

Adjacent CR and LF characters can combine into a single CRLF after a transfer. To preserve physical lines, a filtered transfer can extend a blank line's terminator, or insert an ignored space when all whitespace is ignored and line-ending style matters.

`MergeParts.Create` prepares selectable line or word changes against one alignment and block. Line selections use the aligned original physical lines and explicit gaps. Partial line edits supply a boundary where required to keep unselected neighboring lines independent. Word selections use `ComparisonResult.CompareWordParts` and group inserted or removed words with changed separating spaces where available. Every plan produces a single `TextEdit` in destination coordinates. A host must verify that the plan belongs to the current snapshot before applying it.

## Comparison rules

Exact comparison is ordinal and performs no Unicode normalization. All filters default to off.

| Option | Effect |
| --- | --- |
| `IgnoreCase` | Uses .NET ordinal case-insensitive matching at every level. |
| `IgnoreTrailingWhitespace` | Skips whitespace at the end of each line without splitting a text element. |
| `IgnoreBlankLines` | Skips empty and whitespace-only lines. |
| `IgnoreLineEndings` | Treats different terminator styles as equal. A missing final terminator still differs. |
| `IgnoreAllWhitespace` | Removes Unicode whitespace from each physical line's content key. Physical line breaks still participate independently. |
| `NormalizeUnicode` | Compares canonical NFC keys. Original UTF-16 text and offsets are preserved, including malformed surrogate units and Unicode noncharacters in editable input. |

Words group letters, numbers, marks and connector punctuation. Whitespace forms separate runs. Punctuation and symbols use individual text elements. This is a language-independent tokenizer. Use character detail for scripts without spaces. Character comparisons use .NET Unicode text elements, including combining sequences, flags and joined emoji.

With all whitespace ignored, significant text elements are compared across spaces and tabs. Ranges are projected back to the original document and keep complete Unicode text elements together. Canonical normalization uses transient comparison keys. Neither filter rewrites the user's original text.

## Cost and verification

The engine removes matching edges at safe token boundaries. It uses bidirectional Myers bisection with a bounded frontier instead of storing an edit matrix. For highly divergent inputs or excessive repeated scans, it pairs equal tokens by occurrence and keeps an increasing chain of matches. Gaps receive another bounded search. Unresolved gaps become replacements. This can produce a longer edit script than the minimum while retaining exact reconstruction. Hash collisions are resolved by comparing the actual tokens.

Run the local workload suite with

```sh
dotnet run --project bench -c Release
```

The table reports median elapsed time and current-thread managed allocation over seven warmed runs. It excludes input generation. Cases labeled alignment include construction of the portable row map. Cases labeled all levels request every word and character change. Allocation measures bytes allocated during a call. Peak process memory is a separate metric.
