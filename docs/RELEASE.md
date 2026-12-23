# Packaging KeelCompare for Windows

The Windows packaging script produces a self-contained x64 ZIP and a per-user installer. Both include the .NET runtime, the [project license](../LICENSE), [AvalonEdit notice](../THIRD-PARTY-NOTICES.md), and runtime licenses and notices. The ZIP runs after extraction. The installer adds a Start menu shortcut and an uninstall entry.

## What CI verifies

The [Windows job](../.github/workflows/ci.yml) builds the solution, runs both test suites and publishes to a temporary directory on the runner. It checks for the executable, application assembly, runtime, WPF framework and project notices. The downloadable CI artifacts contain test results and coverage. Building packages, testing installation and publishing a [GitHub release](https://github.com/KeelMatrix/KeelCompare/releases) remain separate steps.

## Build locally

Use Windows x64, PowerShell 7, the .NET 10 SDK and an appropriately licensed Inno Setup 6 compiler. The examples assume the repository root as the working directory.

```powershell
dotnet test KeelCompare.slnx -c Release
.\packaging\Build-Release.ps1 -IsccPath 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
```

The script reads the version from [Directory.Build.props](../Directory.Build.props). Use `-Version` to override it for a specific build. Each run creates a fresh folder under `artifacts/releases` containing the published app, ZIP, installer and `SHA256SUMS.txt`. The script builds the ZIP first. If the compiler is missing, it stops and reports the ZIP location.

## Check the installer

Use a clean Windows account or VM. The smoke test checks both hashes and license files, installs into an isolated folder, verifies the installed executable and version, launches and closes the app, and checks uninstallation. It stops if it finds an existing registered installation.

```powershell
$release = Get-ChildItem artifacts/releases -Directory | Sort-Object CreationTimeUtc -Descending | Select-Object -First 1
.\packaging\Test-Release.ps1 -ReleaseDirectory $release.FullName
```

For upgrade testing, pass the previous build's directory as `-UpgradeFromDirectory`. Keep the earlier installer and its `publish` folder together. The test installs that build first and verifies that upgrading preserves the saved zoom and changes-only settings.

Preview packages are unsigned. Local installer checks use the non-commercial edition of Inno Setup 6.7.4. Review compiler licensing for the intended distribution and complete signing and clean-machine checks before a stable release.

## Accessibility and performance

The Windows tests use an off-screen window and Windows UI Automation for keyboard navigation, context expansion and control names. They also exercise compact layouts, both themes, high-contrast rendering and a 192 DPI render. Check Narrator output, keyboard-only use and transitions between physical displays manually.

The large-file integration test opens 100,000 lines per pane with three changed blocks and switches to changes-only review. Set `KEELCOMPARE_QA_PERF_PATH` to a writable file path to record elapsed time and the test process working set. Portable tests also exercise Unicode filtering and regex replacement on 100,000 lines.

For warmed comparison timings and managed allocation figures, run the [benchmark suite](../bench).

```sh
dotnet run --project bench -c Release
```
