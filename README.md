# KeelCompare

[![CI](https://github.com/KeelMatrix/KeelCompare/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/KeelMatrix/KeelCompare/actions/workflows/ci.yml)

![Bosun the walrus beside the KeelCompare wordmark and the tagline “Two texts. Clear differences.”](assets/branding/readme-banner.png)

**Compare two texts side by side, spot differences, and merge changes.** Paste two drafts or drop in a pair of files. Everything runs locally on Windows, with no account or Git repository required.

[Get started](#get-started) · [User guide and shortcuts](docs/USER-GUIDE.md) · [Privacy](PRIVACY.md) · [Contributing](CONTRIBUTING.md) · [MIT license](LICENSE)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/keelcompare-dark.png">
  <img src="docs/images/keelcompare-light.png" alt="KeelCompare highlights the revised meeting time and pier in two harbor survey plans. The gutters mark an added task, a removed task and two replacements.">
</picture>

[Light screenshot](docs/images/keelcompare-light.png) · [Dark screenshot](docs/images/keelcompare-dark.png)

## Get started

KeelCompare is a **Windows x64 preview** built with C# and .NET 10. Run it from source using the steps below or [build a standalone ZIP and installer](docs/RELEASE.md). Published builds will appear on [GitHub Releases](https://github.com/KeelMatrix/KeelCompare/releases).

### Run from source

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows. With Git installed, run these commands in PowerShell.

```powershell
git clone https://github.com/KeelMatrix/KeelCompare.git
Set-Location KeelCompare
dotnet run --project src/KeelCompare.Windows -c Release
```

You can also [download the source ZIP](https://github.com/KeelMatrix/KeelCompare/archive/refs/heads/main.zip), extract it, open PowerShell in the folder containing `KeelCompare.slnx` and run the last command.

### Use a packaged build

Run the Windows setup EXE for a per-user installation, or extract the **win-x64 ZIP** and open `KeelCompare.exe`. Both include the runtime. Preview builds are unsigned. You can also [build the packages locally](docs/RELEASE.md).

## Compare your first pair

1. Paste the original on the left and the revision on the right, or press **Ctrl+Shift+O** to open two files. Live comparison starts after a short pause.
2. Once comparison finishes, press **F7** to select the first change. Choose **Aligned review → Changes only** to focus on differences with a few lines of context.
3. To accept a word from the right, press **Ctrl+M**, choose **Words**, select the change and click **Copy to left**. The left pane updates immediately. Use **Undo** in that pane to reverse it.
4. Save the result with **Save** in the destination pane, or choose **File → Save left as** to keep the original file.

## What you can do

| Task | Controls |
| --- | --- |
| Review long documents | Keep matching paragraphs side by side as you edit, switch to changes-only review and expand hidden context. |
| Focus on meaningful edits | Ignore case, spacing, blank lines or line-ending style. Normalize Unicode and save reusable presets. |
| Combine revisions | Copy a whole change, one line or one word in either direction. Each pane has its own undo history. |
| Find and replace | Press **Ctrl+H** for literal or regex replacement, match counts and capture groups. |
| Share a comparison | Copy a summary or export a text report or a standalone side-by-side HTML report. |
| Adjust the view | Use dark mode, Windows high contrast, zoom, word wrap and visible whitespace. |

Comparisons run locally. **File → Keep drafts on close** lets you quit without a prompt and resume both panes next time. Draft storage and recent file history are **off by default**. The [privacy guide](PRIVACY.md) explains what gets saved and what reports include.

## Development

The desktop app uses WPF and AvalonEdit on Windows. [CI](CONTRIBUTING.md#run-tests) tests the desktop app on Windows and the portable .NET 10 engine and application layer on Windows, Linux and macOS.

- [Contribute or report a bug](CONTRIBUTING.md)
- [Report a security issue privately](SECURITY.md)
- [How the comparison engine handles Unicode and filters](docs/ENGINE.md)
- [Build a frontend for another platform](docs/FRONTENDS.md)
- [Roadmap](docs/ROADMAP.md) and [change history](CHANGELOG.md)

## License

Copyright © 2026 KeelMatrix. KeelCompare is available under the [MIT License](LICENSE). Bundled components have their own [third-party notices](THIRD-PARTY-NOTICES.md).
