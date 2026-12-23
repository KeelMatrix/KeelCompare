# Using KeelCompare

[Get started](../README.md#get-started) · [Filters](#choose-what-counts-as-a-change) · [Find and replace](#find-and-replace) · [Close and resume](#close-and-resume) · [Shortcuts](#keyboard-shortcuts)

## Open two texts

Paste or type into either pane. You can drop one file onto a specific pane or drop two files together. **File → Open pair** and two-file drops use the order Windows supplies. For precise placement, use **Open** in each pane.

The header shows the file name, encoding and line endings. An asterisk means the text has unsaved edits. **Swap text** exchanges the contents while each pane keeps its file path. After swapping, check the name above each pane before saving.

**Live compare** waits 300 ms after an edit. Turn it off to edit without restarting comparison. **Compare now** refreshes the results and selects a change. **Cancel** appears while comparison is pending or running.

## Read and merge changes

The right pane is the revision. A **+** marks text added on the right, a **−** marks text removed from it, and **~** marks a replacement. The totals count blocks, which may span several lines.

- Click a gutter marker or press **F7** to select a block. **Shift+F7** moves back.
- **Highlights** switches between lines, words and characters. In a replacement, unchanged text stays on a neutral background. Red marks removals and green marks additions. Word highlights can span spaces and tabs between changed words so a phrase reads as one edit. Character highlights keep Unicode text elements such as joined emoji together.
- **Link scrolling** lines up matching text in the editable panes once the comparison is current. Unnumbered space accounts for missing lines and extra wrapped rows. Copying and saving skip that space. Turn linking off to remove the gaps and scroll independently.
- **Aligned review** inserts gaps where one side has extra lines. Select **Changes only** to retain three context rows on either side. Click a hidden section or select it and press **Enter** to expand it. **Collapse context** restores the compact view. Leave aligned review to type.

**Copy to left** takes the right-hand block and updates the left. **Copy to right** does the reverse. An empty source turns the action into a removal. **Merge part** lets you preview one line, word, punctuation mark, space or line ending and choose the destination. A word may include its separating space. A line may need a line break to keep neighboring lines separate.

Each transfer refreshes the comparison. Use **Undo** in the destination pane to reverse it. Changes stay in the editor until you save.

### Why is there a gap?

If one side omits paragraph 5 and rewrites paragraphs 6 and 7, KeelCompare uses matching list numbers or distinctive openings to line up the later paragraphs. Repeated labels and reordered passages can make the pairing ambiguous. Check the highlighted words before copying a whole block.

An unnumbered gap is display space. A numbered blank line belongs to the document. Turn off **Link scrolling** to see the original spacing or turn on **View → Visible whitespace** to inspect spaces and line endings.

## Choose what counts as a change

A fresh session starts with exact comparison. Reopening a draft restores its comparison filters. **Texts are identical** means the decoded strings match exactly. Two files with different encodings can contain identical text. **Equal with active filters** means the original strings differ.

| Control | Effect |
| --- | --- |
| Case | Ignore differences in capitalization using ordinal case-insensitive matching. |
| Trailing whitespace | Ignore whitespace at the end of each line. |
| Blank lines | Skip empty and whitespace-only lines. Block merges retain ignored blank lines in the destination. |
| Line endings | Treat different line-break styles as equal. A missing final line break still matters. |
| All whitespace | Ignore spacing within each line, including between words. For example, `a b` and `ab` compare equally. |
| Normalize Unicode | Compare canonically equivalent spellings, such as a single `é` and an `e` followed by a combining acute accent, using NFC. |

**Ignore formatting** combines blank lines, line endings, all whitespace and Unicode normalization. **Ignore case and formatting** also folds case. Choose **Save preset** to name your own combination. Reuse a name to update that preset. **Delete preset** removes the selected custom preset. **Reset filters** returns to exact comparison.

Filters affect comparison only. A copied line or block can carry original capitalization, spaces and line endings from the source.

## Find and replace

Use **Ctrl+F** to search or **Ctrl+H** to replace. Check the **Left** or **Right** selector before replacing. Search uses the original text of that pane, independently of comparison filters. Opening search from aligned review returns to the editors.

**Match case** controls capitalization. **Regex** enables .NET regular expressions with multiline anchors. For example, find `item-(\d+)` and replace with `part-$1` to turn `item-42` into `part-42`. Named captures also work with `${name}`. A pattern ending in `\r?$` can match a line ending in CRLF or LF.

Navigation wraps. Literal searches count overlapping matches, so `ana` occurs twice in `banana`. **Replace all** works from left to right on nonoverlapping matches, so replacing `ana` with `X` produces `bXna`. One undo reverses the entire replacement.

If search reports a timeout or too many matches, narrow the pattern. Searches allow up to two million matches. Regex has a 250 ms per-match timeout, with an overall five-second operation budget. Replacement output can grow to 67,108,864 UTF-16 code units, or the original length if larger.

## Save, reopen and export

**Save** writes to the file named in the pane. Use **Save As** for a new destination. KeelCompare prompts before discarding unsaved edits and checks for external file changes before replacing a file. Another program can still write between the final check and replacement.

KeelCompare reads strict UTF-8 with or without a byte order mark (BOM) and BOM-marked UTF-16 or UTF-32 in either byte order. If a file fails to open, check its encoding and whether it contains null characters. New text uses UTF-8. Saving preserves the open file's encoding and current line endings. A leading U+FEFF in UTF-8 text requires a BOM to preserve that character.

Line numbering recognizes CR, LF, CRLF, NEL, line separator (LS) and paragraph separator (PS). Editors number the empty insertion line after a final break. Wrapped continuations share one line number.

Use **File → Recent comparison pairs → Remember file pairs** to reopen pairs across sessions. **File** also offers a clipboard summary, text report and standalone HTML report. Check the [privacy guide](../PRIVACY.md) before sharing a report.

## Close and resume

If either pane has unsaved edits, one dialog covers both panes.

- **Keep drafts** reopens both panes on your next launch, including file names and unsaved changes. The original files stay untouched. Check **Always keep drafts and close without asking** before choosing **Keep drafts** to skip future prompts. You can toggle this anytime under **File → Keep drafts on close**.
- **Save all** writes each edited pane to its file. You choose a path for each untitled pane. Canceling a save leaves the window open. Any earlier save still stands.
- **Discard all** closes without keeping the edits. **Cancel** or **Esc** returns to editing.

Drafts are [encrypted for your Windows account](../PRIVACY.md#optional-drafts) when you close the window. If KeelCompare cannot store a draft, the window stays open and automatic retention turns off. Save important work regularly. Drafts cannot recover edits after a crash.

## Keyboard shortcuts

| Keys | Action |
| --- | --- |
| Ctrl+O / Ctrl+Shift+O | Open in the active pane / open a pair |
| Ctrl+S / Ctrl+Shift+S | Save / Save As in the active pane |
| Ctrl+Enter | Compare now |
| F7 / Shift+F7 | Next / previous change |
| Ctrl+M | Merge part of the selected change |
| Ctrl+F / Ctrl+H / Esc | Find / replace / close search |
| F3 / Shift+F3 | Next / previous match |
| Enter / Shift+Enter in the search box | Next / previous match |
| F6 / Shift+F6 | Cycle focus between the toolbar and panes or aligned review |
| Ctrl+Plus / Ctrl+Minus / Ctrl+0 | Zoom in / out / reset |
| Ctrl+mouse wheel | Zoom over the editors or aligned review |
| Ctrl+C / Ctrl+X / Ctrl+V | Copy / cut / paste |
| Ctrl+Z / Ctrl+Y | Undo / redo in the focused editor |

Use **View** for word wrap, visible whitespace and dark mode. Windows high contrast takes priority over dark mode. Zoom, whitespace and theme settings also apply to aligned review.
