# KeelCompare

KeelMatrix’s Windows-first desktop app for comparing any two texts locally. No Git repository required.

**Current status.** The Windows preview has two editable, resizable panes, live and manual comparison, line-change highlights, word highlights for the selected change, and comparison filters. Everything is processed locally. See the [development plan](docs/ROADMAP.md) for upcoming features.

## Architecture

Dependencies point inward. `Windows → Application → Core`.

| Project | Target | Responsibility |
| --- | --- | --- |
| [Core](src/KeelCompare.Core) | `net10.0` | Cancellable text comparison, original source ranges and on-demand inline changes. |
| [Application](src/KeelCompare.Application) | `net10.0` | Workspace snapshots, debounced background comparison, filters, change navigation and details. |
| [Windows](src/KeelCompare.Windows) | `net10.0-windows` | WPF window and AvalonEdit controls, clipboard commands, undo history and viewport rendering. |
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
2. Live compare runs after a 300 ms pause in editing. Turn it off for manual comparison. Compare now runs immediately, and Cancel stops pending work.
3. Choose the filters you need. Reset filters restores exact comparison. Status and counts describe changed blocks.
4. Use Previous and Next to inspect a change. The selected block also displays word highlights. Navigation scrolls each editor to its original source offsets while leaving their text intact.

| Shortcut | Action |
| --- | --- |
| Ctrl+Enter | Compare now |
| F7 / Shift+F7 | Next / previous change |
| F6 / Shift+F6 | Cycle focus between the toolbar and both editors |
| Ctrl+V / Ctrl+C / Ctrl+X | Paste / copy / cut in the editor |
| Ctrl+Z / Ctrl+Y | Undo / redo in the editor |

The current gutter follows the editor's CR, LF and CRLF line numbering. The comparison engine also recognizes Unicode line separators and reports absolute text offsets.

## Test locally on any supported .NET 10 platform

```sh
dotnet test tests/KeelCompare.Tests -c Release --collect "XPlat Code Coverage" --results-directory artifacts/TestResults
```

The collector writes `coverage.cobertura.xml` under a per-run directory. GitHub Actions is disabled. Remote CI on this private repository requires explicit permission.

On Windows, run the full solution tests with

```powershell
dotnet test KeelCompare.slnx -c Release
```
