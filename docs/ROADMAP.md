# KeelCompare development plan

The first usable version should answer three questions quickly. What changed? Where is it? Can I copy just that change? All comparison work stays on the device. Keep document contents in memory until the user explicitly saves or exports them.

## 1. Compare two strings — engine complete

- The [portable engine](ENGINE.md) compares lines exactly by default, including case, whitespace, line endings and a missing final newline.
- It reports ordered additions, removals and replacements, with word and character ranges available on demand.
- Four independent options ignore case, trailing whitespace, blank lines or line-ending style. Results distinguish “Identical” from “Equal with filters”.

**Tests** — Use small input pairs with expected ranges. Cover empty inputs, repeated lines, mixed line endings, emoji, combining marks, filter combinations and cancellation. In exact mode, applying all changes must reconstruct the right input.

## 2. Windows preview

- [x] Two editable panes with paste, clear, undo, redo and swap. Debounced live comparison, manual comparison and cancellation.
- [x] All four filters, a one-click reset to exact comparison and the comparison status.
- [x] Gutter line numbers, additions, removals and replacements with symbols and color.
- [x] Block counts, current position, Previous and Next with Shift+F7 and F7. Word highlights on the selected block.
- [x] Keyboard focus cycling and accessible labels for the workspace controls.
- [ ] Align matching lines across the panes, handle Unicode line separators in the gutter and synchronize scrolling with an unlock toggle.
- [ ] Word highlights for visible changes and a switch for character detail.
- [ ] Copy one changed block in either direction. Keep each transfer undoable as one edit.

**Tests** — Portable tests cover rapid edits, cancellation, stale results, filters, swap and change navigation. Windows smoke tests exercise the rendered window, clipboard commands, undo history, controls and scrolling to a change. Add transfer tests and complete the keyboard focus and accessibility checks as the preview evolves.

## 3. Support files and sharing

- Open or drop one text file per pane. Drop two together to fill both. Show filenames, encoding and line-ending style. Explain unreadable or binary input without clearing existing text.
- Save either edited pane with Save As. Confirm overwrites and warn before discarding unsaved edits.
- Copy a plain-text change summary or export a self-contained side-by-side HTML report with the active filters listed.

**Tests** — Round-trip UTF-8 and BOM-marked UTF-16 fixtures. Check cancelled dialogs, read failures, overwrite protection and HTML escaping.

## 4. Prepare the Windows release

- Add find in either pane, a changes-only view with expandable context, word wrap, zoom and visible whitespace.
- Support light, dark and high-contrast themes. Check screen reader announcements and keyboard-only use.
- Keep large comparisons cancellable, render only visible rows and measure time and memory on representative large files. Package a Windows build for local installation.

**Tests** — Track large-file regressions locally. Verify installation, launch and uninstall on a clean Windows environment.

## 5. Evaluate macOS and Linux

Prototype a separate desktop UI against the existing view models. Validate text rendering, synchronized scrolling, keyboard shortcuts, clipboard and file dialogs on both platforms before choosing a toolkit. Keep WPF as the Windows host.
