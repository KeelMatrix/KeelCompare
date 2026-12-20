# KeelCompare

KeelMatrix’s Windows-first desktop app for comparing two pieces of text locally. Paste a pair of drafts or open two text files. No Git repository required.

**Scaffold only.** The WPF executable opens an empty window. The solution defines the comparison contract, initial workspace state and local tests. See the [feature and development plan](docs/ROADMAP.md) for planned behavior.

## Architecture

Dependencies point inward. `Windows → Application → Core`.

| Project | Target | Responsibility |
| --- | --- | --- |
| [Core](src/KeelCompare.Core) | `net10.0` | Comparison options, line ranges and the cancellable comparer contract. The engine will work on strings without file or UI dependencies. |
| [Application](src/KeelCompare.Application) | `net10.0` | Immutable workspace snapshots. Will own comparison scheduling, commands and platform-independent view models. |
| [Windows](src/KeelCompare.Windows) | `net10.0-windows` | WPF startup and main window. Will compose services and handle rendering, clipboard, drag-and-drop and file dialogs. |
| [Tests](tests/KeelCompare.Tests) | `net10.0` | Portable xUnit tests for Core and Application, with Coverlet for local coverage. |

The planned UI uses MVVM. Each comparison takes a snapshot of both original texts and the active options. The application will cancel obsolete work and publish results only for the current snapshot. The UI maps ranges back to the original inputs so ignoring whitespace never edits a document.

WPF runs on Windows only. A future macOS/Linux UI can reuse Core, Application and their tests. Introduce platform interfaces in Application when the first command needs them.

## Build and run on Windows

Install the .NET 10 SDK. From the repository root, run

```powershell
dotnet build KeelCompare.slnx -c Release
dotnet run --project src/KeelCompare.Windows -c Release
```

## Test locally on any supported .NET 10 platform

```sh
dotnet test tests/KeelCompare.Tests -c Release --collect "XPlat Code Coverage" --results-directory artifacts/TestResults
```

The collector writes `coverage.cobertura.xml` under a per-run directory. GitHub Actions is disabled. Remote CI on this private repository requires explicit permission.
