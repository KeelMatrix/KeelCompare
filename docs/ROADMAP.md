# KeelCompare development plan

The first usable version should answer three questions quickly. What changed? Where is it? Can I copy just that change? All comparison work stays on the device. Keep document contents in memory until the user explicitly saves or exports them.

## 1. Compare two strings — engine complete

- The [portable engine](ENGINE.md) compares lines exactly by default, including case, whitespace, line endings and a missing final newline.
- It reports ordered additions, removals and replacements, with word and character ranges available on demand.
- Six options cover case, trailing or all whitespace within physical lines, blank lines, line-ending style and Unicode canonical equivalence. Results distinguish “Identical” from “Equal with filters”.

**Tests** — Use small input pairs with expected ranges. Cover empty inputs, repeated lines, mixed line endings, emoji, combining marks, filter combinations and cancellation. In exact mode, applying all changes must reconstruct the right input.

## 2. Windows preview

- [x] Two editable panes with paste, clear, undo, redo and swap. Debounced live comparison, manual comparison and cancellation.
- [x] Comparison filters, a one-click reset to exact comparison and the comparison status.
- [x] Gutter line numbers, additions, removals and replacements with symbols and color.
- [x] Block counts, current position, Previous and Next with Shift+F7 and F7.
- [x] Keyboard focus cycling and accessible labels for the workspace controls.
- [x] Linked scrolling in the editable panes with an unlock toggle. A virtualized aligned review pairs matching lines and shows gaps and original line numbers for all engine-supported separators.
- [x] Word highlights for visible changes, with character and line highlight modes.
- [x] Copy one selected changed block in either direction as one undoable edit, preserving ignored destination blank lines. Refresh the comparison after a transfer.
- [x] Granular merging of individual aligned lines and word parts, with a selectable preview and independent undo.
- [x] Ignore all whitespace within lines, NFC normalization, built-in filter combinations and reusable named local presets.

**Tests** — Portable tests cover rapid edits, cancellation, stale results, filters, row alignment, visible detail and transfers. Windows smoke tests exercise the controls, clipboard, undo history, both scroll directions, aligned review virtualization and transfers. Full keyboard focus and screen-reader checks remain part of the release milestone.

## 3. Support files and sharing

- [x] Open or drop one text file per pane. Drop two together to fill both. Show filenames, encoding and line-ending style. Explain unreadable or binary input without clearing existing text.
- [x] Save either edited pane with Save As. Confirm overwrites, check for external file changes and warn before discarding unsaved edits.
- [x] Copy a plain-text change summary or export a text report or a self-contained side-by-side HTML report with the active filters listed.
- [x] Optional recent comparison pairs. Reopen both files through the normal unsaved-change and atomic-read workflow. Clear or disable history at any time.

**Tests** — Local tests round-trip UTF-8 and BOM-marked UTF-16/32 fixtures and cover cancelled dialogs, read failures, overwrite protection, HTML escaping and the Windows editor workflow.

## 4. Prepare the Windows release

- [x] Find in either pane, editor word wrap, text zoom and visible whitespace.
- [x] Regex and literal find with match counts, wrapping navigation, capture substitutions, undoable current and all-match replacement, cancellation and timeout handling.
- [x] Unicode physical line numbering in the editable gutter, with wrapping, change markers and linked scrolling.
- [x] Light, dark and Windows high-contrast palettes, keyboard find and zoom shortcuts, accessible control names and live status announcements.
- [x] Changes-only view with expandable context and persisted view preferences.
- [x] Live Windows UI Automation checks, keyboard navigation and simulated high-DPI rendering.
- [x] Measure time and memory on representative large files and build self-contained Windows ZIP and installer packages locally.
- [ ] Complete manual Narrator, physical-monitor DPI and clean-machine release validation and code signing.

**Tests** — Track large-file regressions locally. Verify installation, launch and uninstall on a clean Windows environment.

## 5. Evaluate macOS and Linux

The [frontend guide](FRONTENDS.md) describes how to run the portable projects and add a separate desktop UI against the existing view models. Validate text rendering, synchronized scrolling, keyboard shortcuts, clipboard and file dialogs on both platforms before choosing a toolkit. Keep WPF as the Windows host.
