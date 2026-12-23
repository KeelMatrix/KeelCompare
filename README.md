# KeelCompare

[![CI](https://github.com/KeelMatrix/KeelCompare/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/KeelMatrix/KeelCompare/actions/workflows/ci.yml)

![Bosun the walrus beside the KeelCompare wordmark and the tagline “Two texts. Clear differences.”](assets/branding/readme-banner.png)

**Compare two texts side by side on Windows.** Paste two drafts or drop in a pair of files, see exactly which words changed, and copy just the edits you want to keep. KeelCompare works offline, with no account or Git repository required.

[Get started](#get-started) · [User guide and shortcuts](docs/USER-GUIDE.md) · [Privacy](PRIVACY.md) · [Contributing](CONTRIBUTING.md) · [MIT license](LICENSE)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/keelcompare-dark.png">
  <img src="docs/images/keelcompare-light.png" alt="KeelCompare highlights the revised meeting time and pier in two harbor survey plans. The gutters mark an added task, a removed task and two replacements.">
</picture>

[Light screenshot](docs/images/keelcompare-light.png) · [Dark screenshot](docs/images/keelcompare-dark.png)

## Get started

KeelCompare is a **Windows x64 preview** built with C# and .NET 10. You can run it from source today. When packaged builds are published, they will appear on [GitHub Releases](https://github.com/KeelMatrix/KeelCompare/releases).

### Run from source

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows. In PowerShell, run

```powershell
git clone https://github.com/KeelMatrix/KeelCompare.git
Set-Location KeelCompare
dotnet run --project src/KeelCompare.Windows -c Release
```

If you downloaded the source ZIP, extract it, open PowerShell in the folder containing `KeelCompare.slnx` and run the last command.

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
| Review long documents | Link scrolling, align matching lines, expand hidden context and switch between line, word and character highlights. |
| Focus on meaningful edits | Ignore case, spacing, blank lines or line-ending style. Normalize Unicode and save reusable presets. |
| Combine revisions | Copy a whole change, one line or one word in either direction. Each pane has its own undo history. |
| Find and replace | Press **Ctrl+H** for literal or regex replacement, match counts and capture groups. |
| Share a comparison | Copy a summary or export a text report or a standalone side-by-side HTML report. |
| Adjust the view | Use dark mode, Windows high contrast, zoom, word wrap and visible whitespace. |

Comparisons run locally. **File → Keep drafts on close** lets you quit without a prompt and resume both panes next time. Draft storage and recent file history are **off by default**. The [privacy guide](PRIVACY.md) explains what gets saved and what reports include.

## Development

The Windows app uses WPF and AvalonEdit. The comparison engine and application layer target portable .NET 10. You can [run their tests](CONTRIBUTING.md#run-tests) on Windows, macOS or Linux. The desktop interface currently runs on Windows.

- [Contribute or report a bug](CONTRIBUTING.md)
- [Report a security issue privately](SECURITY.md)
- [How the comparison engine handles Unicode and filters](docs/ENGINE.md)
- [Build a frontend for another platform](docs/FRONTENDS.md)
- [Roadmap](docs/ROADMAP.md) and [change history](CHANGELOG.md)

## License

Copyright © 2026 KeelMatrix. KeelCompare is available under the [MIT License](LICENSE). Bundled components have their own [third-party notices](THIRD-PARTY-NOTICES.md).
