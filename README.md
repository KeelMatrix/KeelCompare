# KeelCompare

KeelMatrix’s Windows-first desktop app for comparing any two texts locally. No Git repository required.

**Current status.** The portable [comparison engine](docs/ENGINE.md) compares strings at line, word and Unicode text-element level. The WPF executable still opens an empty window. See the [development plan](docs/ROADMAP.md) for the editor and file features.

## Architecture

Dependencies point inward. `Windows → Application → Core`.

| Project | Target | Responsibility |
| --- | --- | --- |
| [Core](src/KeelCompare.Core) | `net10.0` | Cancellable text comparison, original source ranges and on-demand inline changes. |
| [Application](src/KeelCompare.Application) | `net10.0` | Immutable workspace snapshots. Will own comparison scheduling, commands and platform-independent view models. |
| [Windows](src/KeelCompare.Windows) | `net10.0-windows` | WPF startup and main window. Will compose services and handle rendering, clipboard, drag-and-drop and file dialogs. |
| [Tests](tests/KeelCompare.Tests) | `net10.0` | Portable xUnit tests for Core and Application, with Coverlet for local coverage. |
| [Benchmarks](bench) | `net10.0` | Synthetic workloads for measuring comparison time and managed allocations locally. |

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
