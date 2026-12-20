# Windows release packaging

The preview targets Windows x64. The local packaging script publishes a self-contained .NET 10 build and creates a portable ZIP, a per-user Inno Setup installer and SHA-256 checksums.

Install the .NET 10 SDK and an appropriately licensed Inno Setup compiler. Run from the repository root.

```powershell
dotnet test KeelCompare.slnx -c Release
.\packaging\Build-Release.ps1 -Version 0.1.0-preview.3 -IsccPath 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
```

Each run writes to a new directory under `artifacts/releases`. Extract the ZIP and run `KeelCompare.exe`, or run the setup EXE to install under the user's local Programs directory. The installer creates a Start menu shortcut and a standard uninstall entry.

Use a clean Windows account or VM for installer validation. The smoke test installs to an isolated directory, compares executable hashes, launches the installed program and uninstalls it. It refuses to replace an existing registered installation.

```powershell
.\packaging\Test-Release.ps1 -ReleaseDirectory '<release output directory>'
```

To verify an upgrade and preference preservation, add `-UpgradeFromDirectory '<previous release output directory>'`. The smoke test verifies package checksums, installs the earlier build and upgrades it in the same isolated folder.

Preview packages are unsigned. Public release preparation includes appropriate code signing and validation on clean Windows systems. The packaging workflow runs locally.

The preview.3 installer was built with the non-commercial Inno Setup 6.7.4 compiler. A clean install and an upgrade from preview.2 both passed in isolated folders on the development machine. The checks verified package hashes, application version, startup, saved preferences and uninstall. The earlier preview.2 upgrade from preview.1 also passed. Use an appropriately licensed compiler for any commercial distribution.

## Accessibility and performance checks

The Windows integration suite includes an off-screen live window backed by a real HWND. It checks Windows UI Automation toggle and invoke patterns, keyboard change navigation, expandable context, original line-number mapping and compact layout with a 192-DPI render. It also exercises granular merge and undo, regex replacement and stale-work cancellation, filter presets and recent pairs across launches. Existing tests cover the dark and system high-contrast palettes. Full Narrator audio, physical-display DPI transitions and a complete human keyboard-only walkthrough remain interactive release checks.

Preview.3 passed 160 portable tests and 29 Windows tests locally. Portable line coverage was 99.2% for Core and 91.3% for Application.

The synthetic large-file integration test opens 100,000 lines per pane with three changed blocks, renders the full aligned review, switches to changes-only and navigates/expands context. A local QA run on the preview.3 code recorded about 0.63 seconds for open/compare/layout, 0.21 seconds for the changes-only projection/layout and 253 MiB of test-process working set. These are local observations, including the test host. Portable tests also count and replace 100,000 regular expression matches.

Run the portable comparison benchmarks with:

```sh
dotnet run --project bench -c Release
```

The benchmark reports warmed median elapsed time and thread allocations. A local run measured approximately 29 ms for a 100,000-line single change with alignment, 36 ms for sparse edits and 40 ms for disjoint lines.
