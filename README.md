# KeelCompare

![Bosun the walrus, KeelCompare, and the tagline Two texts. Clear differences.](assets/branding/readme-banner.png)

KeelMatrix’s Windows-first desktop app for comparing any two texts locally. No Git repository required.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/keelcompare-dark.png">
  <source media="(prefers-color-scheme: light)" srcset="docs/images/keelcompare-light.png">
  <img src="docs/images/keelcompare-light.png" alt="KeelCompare comparing two documents side by side, with word-level highlights, added and removed lines, and Bosun in the toolbar.">
</picture>

[Light mode](docs/images/keelcompare-light.png) · [Dark mode](docs/images/keelcompare-dark.png)

**Current status.** The Windows preview includes editable panes, live and manual comparison, six comparison filters, reusable presets, linked scrolling, an aligned review, inline highlights, undoable block, line and word merges, file workflows, report export, regex find and replace, and opt-in recent file pairs. Light, dark and Windows high-contrast palettes are supported. Everything is processed locally. See the [development plan](docs/ROADMAP.md) for upcoming features.

The aligned review supports changes-only filtering with expandable context. View preferences persist across launches. See [Windows release packaging](docs/RELEASE.md) and the [cross-platform frontend guide](docs/FRONTENDS.md).

## Architecture

Dependencies point inward. `Windows → Application → Core`.

| Project | Target | Responsibility |
| --- | --- | --- |
| [Core](src/KeelCompare.Core) | `net10.0` | Cancellable text comparison, original source ranges and on-demand inline changes. |
| [Application](src/KeelCompare.Application) | `net10.0` | Workspace snapshots, debounced comparison, alignment, merge plans, search and replacement, local settings, text files and reports. |
| [Windows](src/KeelCompare.Windows) | `net10.0-windows` | WPF and AvalonEdit controls, virtualized review, Unicode gutter, view controls, themes, clipboard and file dialogs. |
| [Tests](tests/KeelCompare.Tests) | `net10.0` | Portable xUnit tests for Core and Application, with Coverlet for local coverage. |
| [Windows tests](tests/KeelCompare.Windows.Tests) | `net10.0-windows` | WPF smoke tests for editing commands, rendering, controls and navigation. |
| [Benchmarks](bench) | `net10.0` | Synthetic workloads for measuring comparison time and managed allocations locally. |

The UI uses [the portable diff engine](docs/ENGINE.md) through an MVVM workspace. Each comparison takes a snapshot of both original texts and the active options. The workspace cancels obsolete work and publishes results only for the current snapshot. AvalonEdit is an MIT-licensed editor dependency confined to the Windows project.

WPF runs on Windows only. A future macOS/Linux UI can reuse Core, Application and their tests.

## Build and run on Windows

Install the .NET 10 SDK. From the repository root, run

```powershell
dotnet build KeelCompare.slnx -c Release
dotnet run --project src/KeelCompare.Windows -c Release
```

## Using the Windows preview

1. Type or paste text into the two panes, use the Open buttons, or drop a file onto a pane. Use File → Open pair or drop two files together to populate both panes in the order supplied by Windows. File headers show the filename, encoding, line endings and an asterisk for unsaved edits. Each pane has its own undo and redo history. Swap text exchanges buffer contents and keeps the two file associations. Clear empties the respective buffer.
2. Live compare runs after a 300 ms pause in editing. Turn it off for manual comparison. Compare now starts a pending comparison immediately, reuses current results, and selects or reveals a change when one is available. Cancel stops pending work.
3. Choose the filters you need. All whitespace ignores spaces, tabs and other Unicode whitespace within each physical line. Normalize Unicode treats canonically equivalent text as equal using NFC. Line breaks, blank lines and case have separate filters. Choose a built-in preset or save the current filters under your own name. Saving an existing custom name updates that preset. Reset filters restores exact comparison. Status and counts describe changed blocks.
4. Click a change marker beside an editor or use Previous and Next to inspect a change. Visible changes have word highlights by default. The Highlights selector switches between words, characters and lines. Character highlights follow complete Unicode text elements.
5. Link scrolling keeps the editors near corresponding lines when the comparison is current. Turn it off to scroll independently. Aligned review becomes available when a comparison completes and displays matching lines in shared rows, with gaps for additions and removals. Select a changed row or navigate with the same Previous and Next controls, then return to the editors to type.
6. Use Copy to left or Copy to right to take the selected block from the opposite pane. When the source has no corresponding lines, the action is labeled Remove left block or Remove right block. Choose Merge part to copy or remove an individual aligned line or changed word, punctuation, whitespace or line ending within the block. Select a part and destination. Each transfer refreshes the comparison immediately and can be undone in the destination pane. With Ignore blank lines enabled, block and line transfers retain ignored destination blank lines.
7. Use Ctrl+F to find text in either pane or Ctrl+H to find and replace. Switch the search pane, toggle Match case or Regex, and move between counted occurrences using Enter, Shift+Enter, F3 or Shift+F3. Replace current changes one occurrence. Replace all changes nonoverlapping occurrences from left to right in one undoable edit. Regex uses .NET regular expression syntax, multiline anchors and capture substitutions such as `$1` or `${name}`. Literal navigation also finds overlapping occurrences. Searching from aligned review returns to the editor.
8. Use the View menu for editor word wrap, visible spaces, tabs and line endings, and dark mode. Zoom the text and line numbers with the footer buttons or keyboard shortcuts. The aligned review shares zoom, whitespace and palette settings. Choose Changes only in aligned review to see differences with three surrounding context rows. Activate a hidden-context row to expand it, or use Collapse context to restore the compact view.
9. Save either buffer to its associated path or choose Save As from the File menu. Save, discard and cancel prompts protect unsaved edits when opening another file or closing the window. Enable Remember file pairs in File → Recent comparison pairs to keep up to ten ordered file pairs, then reopen one from the same menu. The File menu can also copy a plain-text change summary, export that summary as text, or export a standalone side-by-side HTML comparison with filters, original line numbers and line-ending labels.

| Shortcut | Action |
| --- | --- |
| Ctrl+Enter | Compare now |
| Ctrl+O / Ctrl+Shift+O | Open in active pane / open a pair |
| Ctrl+S / Ctrl+Shift+S | Save / Save As in active pane |
| Ctrl+F / Esc | Open / close find |
| Ctrl+H | Open find and replace |
| F3 / Shift+F3 | Next / previous search match |
| F7 / Shift+F7 | Next / previous change |
| Ctrl+M | Merge part of selected change |
| F6 / Shift+F6 | Cycle focus between the toolbar and the editors or aligned review |
| Ctrl++ / Ctrl+- / Ctrl+0 | Zoom in / out / reset text zoom |
| Ctrl+mouse wheel | Zoom text under the pointer |
| Ctrl+V / Ctrl+C / Ctrl+X | Paste / copy / cut in the editor |
| Ctrl+Z / Ctrl+Y | Undo / redo in the editor |

Both editors and aligned review use physical line numbering for CR, LF, CRLF, NEL (U+0085), line separator (U+2028) and paragraph separator (U+2029). The editable gutters number the trailing empty insertion line and omit duplicate numbers on wrapped continuations. Original text and offsets are preserved. Aligned review also shows differing line-ending styles in replaced rows.

View preferences save when the window closes in `%LOCALAPPDATA%\KeelMatrix\KeelCompare\view-preferences.json`. These include theme, wrap, whitespace, zoom, linked scrolling, highlight detail and changes-only mode. Windows high contrast takes precedence over the saved dark-mode choice. For isolated testing, the `KEELCOMPARE_PREFERENCES_PATH` environment variable can select a different preferences file.

Custom comparison presets save in `comparison-presets.json` in the same settings folder. Each preset stores a name and its filter options. Recent file pairs are disabled by default. Enabling history stores the two absolute file paths in `recent-pairs.json` and reopening a pair reads the files again. Clear history removes its entries. Turning off Remember file pairs clears the history as well. Document contents, search terms and replacement text stay in memory until explicitly saved or exported.

Search and replacement run against immutable snapshots and cancel obsolete work. Regex uses a 250 ms timeout per match and operations have a five-second time budget. Searches with over two million matches and replacements that would grow text past 67,108,864 UTF-16 code units (or the original document length, if greater) report an error. .NET multiline regex anchors recognize LF, so a pattern that needs to match CRLF line endings can use `\r?$`.

Text files support strict UTF-8 with or without BOM and BOM-marked UTF-16 or UTF-32 in either byte order. Save preserves the encoding and original line endings, and writes to a temporary file before replacing the destination. It checks the current file's size, timestamp and SHA-256 fingerprint before replacement and requests renewed approval if it detects another change during an overwrite confirmation. A leading U+FEFF character in UTF-8 text is preserved by writing a BOM ahead of it. New buffers use UTF-8 by default. Invalid Unicode and null characters in text files produce an error.

The final version check and filesystem replacement are separate operations. An external writer can still race the replacement after that check.

## Test locally on any supported .NET 10 platform

```sh
dotnet test tests/KeelCompare.Tests -c Release --collect "XPlat Code Coverage" --results-directory artifacts/TestResults
```

The collector writes `coverage.cobertura.xml` under a per-run directory. GitHub Actions is disabled. Remote CI on this private repository requires explicit permission.

On Windows, run the full solution tests with

```powershell
dotnet test KeelCompare.slnx -c Release
```
