# KeelCompare

Offline text comparison for Windows. C# and .NET 10, nullable enabled, warnings as errors. Run commands from the repository root.

## Repository map

Start with the affected files and nearest tests. Preserve unrelated edits. Dependencies flow Windows → Application → Core. Keep Core free of file and UI dependencies, Application portable, and platform APIs in Windows.

**`src/KeelCompare.Core/`**

- Comparison entry and algorithm — `TextComparer.cs`, `SequenceDiff.cs`, `ParagraphAlignment.cs`
- Filters and Unicode — `ComparisonOptions.cs`, `ComparisonKey.cs`, `FilteredGraphemes.cs`
- Line offsets and inline details — `TextLineIndex.cs`, `WordComparison.cs`, `GraphemeSequence.cs`

**`src/KeelCompare.Application/`**

- State, cancellation and highlights — `WorkspaceState.cs`, `WorkspaceViewModel.cs`
- Review and merges — `LineAlignment.cs`, `ChangesOnlyProjection.cs`, `ChangeTransfer.cs`, `MergeParts.cs`
- Search and replacement — `SearchSession.cs`, `TextSearch.cs`
- Open, save and export — `WorkspaceFiles.cs`, `TextFileStore.cs`, `ComparisonReport.cs`
- Settings — `ViewPreferences.cs`, `ComparisonPresets.cs`, `RecentPairs.cs`

**`src/KeelCompare.Windows/`**

- Layout and shortcuts — `MainWindow.xaml`, `MainWindow.xaml.cs`. Feature handlers live in `MainWindow.*.cs`.
- Editing and linked scrolling — `ComparisonEditor.cs`, `MainWindow.Spacing.cs`, `AlignmentSpacerGenerator.cs`
- Rendering — `DiffHighlighter.cs`, `PreviewPalette.cs`, `AlignedReview.cs`, `AlignedRowPresenter.cs`
- Closing and recovery — `MainWindow.Files.cs`, `CloseWorkspaceWindow.xaml`, `DraftStore.cs`

**Tests and distribution**

- Portable — `tests/KeelCompare.Tests/`. Start with the matching `*Tests.cs` or `ComparisonInvariantTests.cs` for reconstruction.
- WPF, UI Automation and screenshots — `tests/KeelCompare.Windows.Tests/PreviewTests.cs`
- SDK and version — `global.json`, `Directory.Build.props`. Installer — `packaging/KeelCompare.iss`, `packaging/Build-Release.ps1`, `packaging/Test-Release.ps1`.

## Preserve behavior

- **Diff and merge** — Keep zero-based, half-open UTF-16 ranges in the original text. Filters affect comparison keys. Preserve CRLF pairs and Unicode text elements. Applying exact edits in reverse order must reconstruct the right input. See [engine rules](docs/ENGINE.md).
- **Editors** — Keep alignment gaps and wrapping visual. Preserve source line numbers, clipboard text and undo boundaries. Keep word highlight grouping independent of merge ranges.
- **Async work** — Compare immutable snapshots off the UI thread. Propagate cancellation, reject stale results and apply updates on the UI context. Bound work on large inputs.
- **Files** — Preserve encoding, line endings and external-change checks. Keep unsaved work open on save failure. Draft retention and recent pairs are separate opt-ins. See [privacy](PRIVACY.md).
- **Test data** — Use synthetic local inputs. Never expose real documents, paths or drafts in logs, issues or screenshots. Report vulnerabilities via [SECURITY.md](SECURITY.md).

## Verify the change

Add regression tests for behavior changes. Run the relevant suite locally before pushing.

| Scope | Command |
| --- | --- |
| Portable, any OS | `dotnet test tests/KeelCompare.Tests -c Release` |
| Full solution, Windows desktop | `dotnet test KeelCompare.slnx -c Release` |
| Performance | `dotnet run --project bench -c Release` |

For UI checks, isolate settings and drafts before launching from PowerShell.

```powershell
$env:KEELCOMPARE_PREFERENCES_PATH = Join-Path $PWD 'artifacts/dev/view-preferences.json'
dotnet run --project src/KeelCompare.Windows -c Release
```

Check keyboard navigation, compact layouts, light, dark and high contrast. Refresh [screenshots](assets/branding/README.md) only for visible changes. Follow [release checks](docs/RELEASE.md) for packaging.

## Finish

- Update the [user guide](docs/USER-GUIDE.md) and [changelog](CHANGELOG.md) for user-visible changes. Keep generated outputs in `artifacts/`.
- Review the diff and run `git diff --check`. Commit focused changes separately. Report checks run, failures and unverified behavior.
- Public [CI](.github/workflows/ci.yml) runs on pull requests and pushes to `main`. After pushing, verify the run for the exact commit. Never trigger CI on a private repository without explicit permission.
