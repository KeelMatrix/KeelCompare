# Contributing to KeelCompare

Bug reports, documentation fixes, accessibility feedback and focused pull requests are welcome. The [roadmap](docs/ROADMAP.md) lists current priorities.

## Report a bug

For suspected vulnerabilities, use the [private security reporting instructions](SECURITY.md).

Search [existing issues](https://github.com/KeelMatrix/KeelCompare/issues) first. Include the app version from **Help → About KeelCompare**, your Windows version, the steps you followed and the expected and actual results.

For comparison bugs, include two small invented inputs in separate code blocks. Mention active filters, line endings and whether either input ends in a newline. For layout issues, include the display scale, window size and theme. Check screenshots and reports for [private text or file paths](PRIVACY.md).

## Set up locally

Install the .NET 10 SDK and clone your fork. Run commands from the folder containing `KeelCompare.slnx`. Windows is required for the WPF host and its integration tests.

```powershell
dotnet build KeelCompare.slnx -c Release
dotnet run --project src/KeelCompare.Windows -c Release
```

For a separate development profile, run the following before launching the app. This isolates view preferences, presets, recent pairs and encrypted drafts from the installed app. Remove the variable or close the shell to return to your usual profile.

```powershell
$env:KEELCOMPARE_PREFERENCES_PATH = Join-Path $PWD 'artifacts/dev/view-preferences.json'
```

## Run tests

The [CI workflow](.github/workflows/ci.yml) runs on pull requests and pushes to `main`. Maintainers can also start it manually. A newer run for the same event and ref cancels the previous one.

| Runner | What it checks |
| --- | --- |
| Windows | Release build of the full solution, portable and WPF tests, and required files in the self-contained x64 publish output |
| Linux and macOS | Release build and tests for the portable engine and application layer, including file handling and Unicode behavior |

Open a [workflow run](https://github.com/KeelMatrix/KeelCompare/actions/workflows/ci.yml) to download TRX test results and Cobertura coverage for each platform. Reports are retained for 14 days. See the [release guide](docs/RELEASE.md) for installer and manual checks.

On Windows, macOS or Linux, run the portable tests with local coverage.

```sh
dotnet test tests/KeelCompare.Tests -c Release --collect "XPlat Code Coverage" --results-directory artifacts/TestResults
```

The collector writes `coverage.cobertura.xml` in a per-run subdirectory. On Windows, run the full suite from an interactive desktop session.

```powershell
dotnet test KeelCompare.slnx -c Release
```

## Where changes belong

| Project | Responsibility |
| --- | --- |
| [Core](src/KeelCompare.Core) | Portable comparison engine, Unicode tokenization and original UTF-16 ranges |
| [Application](src/KeelCompare.Application) | Portable workspace, alignment, merge plans, search, file workflows and settings |
| [Windows](src/KeelCompare.Windows) | WPF, AvalonEdit, dialogs, rendering, keyboard shortcuts and UI Automation |
| [Portable tests](tests/KeelCompare.Tests) | Engine and application behavior, invariants and file round trips |
| [Windows tests](tests/KeelCompare.Windows.Tests) | Editing, navigation, rendering, accessibility and large files |
| [Benchmarks](bench) | Local time and allocation measurements |

Keep dependencies flowing from Windows to Application to Core. Preserve original source offsets and pass cancellation tokens through expensive work. See the [engine guide](docs/ENGINE.md) and [frontend guide](docs/FRONTENDS.md) for design details.

## Submit a change

1. Create a branch for one change. For a larger design change, open an issue to discuss the workflow first.
2. Add a regression test for each behavior change. Use synthetic data and local fixtures. Keep generated files in `artifacts/`.
3. Run the relevant tests locally. For changes to layout or colors, check light and dark mode, keyboard navigation and a compact window.
4. Describe the user-visible change, link related issues and include your test results in the pull request. For UI changes, attach a screenshot with synthetic text.
