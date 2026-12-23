# KeelCompare

Offline text comparison for Windows. C# and .NET 10, nullable enabled, warnings as errors. Run commands from the repository root.

## Find the right layer

Follow the dependency direction under `src/`.

- `KeelCompare.Core` — pure comparison, Unicode, tokenization and source ranges. Keep it independent of files and UI.
- `KeelCompare.Application` → Core — portable workspace, alignment, search, merges, file workflows and settings.
- `KeelCompare.Windows` → Application — WPF, AvalonEdit, dialogs, clipboard, rendering, UI Automation and Windows draft encryption. Keep platform APIs here.

Read the affected implementation and nearest tests first. Preserve unrelated edits. On Windows, prefer RTK for noisy commands when available. Limit output to relevant results.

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
