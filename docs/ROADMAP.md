# KeelCompare roadmap

The [Windows preview](../README.md) supports local comparison, editing, selective merging and report export. See the [change history](../CHANGELOG.md) for completed work and the [user guide](USER-GUIDE.md) for current behavior.

## Before a stable Windows release

- **Accessibility** — Complete a keyboard-only walkthrough and verify Narrator announcements for comparison status, change navigation, merge choices and search results.
- **Display scaling** — Move the app between physical displays with different DPI settings. Check text, gutters, markers and dialogs in light, dark and Windows high-contrast modes.
- **Performance** — Track time and memory on large documents, long lines and repeated edits. Keep cancellation responsive during comparison and search.
- **Distribution** — Validate install, upgrade, portable launch and uninstall on clean Windows systems. Sign release packages and verify published checksums.

The [CI workflow](../.github/workflows/ci.yml) covers portable tests on three operating systems, Windows UI tests and a self-contained Windows publish check. The [release guide](RELEASE.md) covers local packaging, installer tests and manual checks on physical displays.

## Exploring other platforms

The comparison and application libraries already target portable .NET 10. A future macOS or Linux host would need native editing, clipboard and file workflows, accessible navigation and independent packaging. The [frontend guide](FRONTENDS.md) describes where to start. Toolkit selection and release dates are open.
