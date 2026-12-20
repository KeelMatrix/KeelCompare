# KeelCompare

KeelMatrix’s Windows-first desktop app for comparing any two texts locally. No Git repository required.

**Current status.** The Windows preview has editable panes, live and manual comparison, all comparison filters, linked scrolling, an aligned review view, word and character highlights, and undoable change transfers. Everything is processed locally. See the [development plan](docs/ROADMAP.md) for upcoming features.

## Architecture

Dependencies point inward. `Windows → Application → Core`.

| Project | Target | Responsibility |
| --- | --- | --- |
| [Core](src/KeelCompare.Core) | `net10.0` | Cancellable text comparison, original source ranges and on-demand inline changes. |
| [Application](src/KeelCompare.Application) | `net10.0` | Workspace snapshots, debounced comparison, row alignment, visible inline details and change transfer plans. |
| [Windows](src/KeelCompare.Windows) | `net10.0-windows` | WPF window and AvalonEdit controls, linked scroll, virtualized review rows, clipboard commands and undo history. |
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

1. Type or paste text into the two panes. Each pane has its own undo and redo history. Swap exchanges the texts and Clear empties one pane.
2. Live compare runs after a 300 ms pause in editing. Turn it off for manual comparison. Compare now starts a pending comparison immediately, reuses current results, and selects or reveals a change when one is available. Cancel stops pending work.
3. Choose the filters you need. Reset filters restores exact comparison. Status and counts describe changed blocks.
4. Click a change marker beside an editor or use Previous and Next to inspect a change. Visible changes have word highlights by default. The Highlights selector switches between words, characters and lines. Character highlights follow complete Unicode text elements.
5. Link scrolling keeps the editors near corresponding lines when the comparison is current. Turn it off to scroll independently. Aligned review becomes available when a comparison completes and displays matching lines in shared rows, with gaps for additions and removals. Select a changed row or navigate with the same Previous and Next controls, then return to the editors to type.
6. Use Copy to left or Copy to right to take the selected block from the opposite pane. When the source has no corresponding lines, the action is labeled Remove left block or Remove right block. Each transfer refreshes the comparison immediately and can be undone in the destination pane. With Ignore blank lines enabled, the transfer retains destination blank lines and copies the source's visible lines.

| Shortcut | Action |
| --- | --- |
| Ctrl+Enter | Compare now |
| F7 / Shift+F7 | Next / previous change |
| F6 / Shift+F6 | Cycle focus between the toolbar and the editors or aligned review |
| Ctrl+V / Ctrl+C / Ctrl+X | Paste / copy / cut in the editor |
| Ctrl+Z / Ctrl+Y | Undo / redo in the editor |

The editor gutter follows AvalonEdit's CR, LF and CRLF line numbering. Aligned review uses the engine's physical lines, including NEL, line separator and paragraph separator. It also shows differing line-ending styles in replaced rows.

## Test locally on any supported .NET 10 platform

```sh
dotnet test tests/KeelCompare.Tests -c Release --collect "XPlat Code Coverage" --results-directory artifacts/TestResults
```

The collector writes `coverage.cobertura.xml` under a per-run directory. GitHub Actions is disabled. Remote CI on this private repository requires explicit permission.

On Windows, run the full solution tests with

```powershell
dotnet test KeelCompare.slnx -c Release
```
