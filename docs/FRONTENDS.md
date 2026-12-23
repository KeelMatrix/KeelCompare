# Future cross-platform frontends

KeelCompare uses a portable .NET 10 comparison engine and application layer. The existing desktop host uses WPF on Windows.

## Run the existing projects

Install the .NET 10 SDK on your development platform. Run the portable tests and benchmarks from the repository root.

```sh
dotnet test tests/KeelCompare.Tests -c Release
dotnet run --project bench -c Release
```

These commands work on macOS, Linux and Windows. [CI](../CONTRIBUTING.md#run-tests) runs the portable tests on all three platforms. The WPF host and Windows integration tests require Windows.

```powershell
dotnet run --project src/KeelCompare.Windows -c Release
dotnet test tests/KeelCompare.Windows.Tests -c Release
```

## Adding a frontend

Create a separate host project targeting the selected UI toolkit and reference `KeelCompare.Application` and, where needed, `KeelCompare.Core`. Keep the existing WPF project as the Windows host. A toolkit such as Avalonia is a candidate for evaluating desktop support on macOS and Linux.

| Existing component | Responsibility for the new host |
| --- | --- |
| `WorkspaceViewModel` | Own it on the UI synchronization context, bind its properties, submit both texts and dispose it on close. |
| `ITextComparer`, `TextComparer` | Reuse the comparison and inline-detail engine. Respect cancellation and immutable result snapshots. |
| `LineAlignment`, `ChangesOnlyProjection` | Map rows to original offsets. Measure wrapped rows in the host and add display space for gaps without inserting characters into either document. |
| `MergeParts`, `ChangeTransfer` | Present selectable granular or whole-block edits. Apply only plans for the current snapshot, using the destination editor's undo mechanism. |
| `SearchSession`, `SearchQuery` | Run cancellable literal or regex searches on a worker. Present match counts, navigate original offsets and apply replacement plans as single undoable edits. |
| `WorkspaceFiles`, `IFileInteraction` | Implement platform file pickers, overwrite and unsaved-change prompts, and clipboard access. |
| `WorkspaceDraft` | Use `CaptureDraft` and `RestoreDraft` to retain comparison options and saved file versions. Provide platform-specific protected storage if offering draft retention. Keep the window open if storage fails. |
| `ViewPreferencesStore` | Select a suitable per-user settings location and map the portable preferences to host controls. |
| `ComparisonPresets`, `RecentPairs` | Use separate local settings files for filter combinations and opt-in ordered file-pair history. Reopen through `WorkspaceFiles.ReopenPairAsync`. |

Use original UTF-16 offsets and preserve Unicode separators, line endings and undoable edits. Render change symbols and text highlights with accessible labels, keyboard navigation, high contrast and the user's zoom setting. Run the portable tests and add integration tests for the new toolkit, including editor and clipboard behavior, linked scrolling and large inputs.

For closing, present one decision for both dirty panes. Use `WorkspaceFiles.SaveAllAsync` for explicit saves. Keep draft retention opt-in and independent of recent file history. See [Close and resume](USER-GUIDE.md#close-and-resume) for the Windows behavior.

Build, package and test each host on its target operating system. See the [contributing guide](../CONTRIBUTING.md) for project boundaries and the [user guide](USER-GUIDE.md) for workflows to check.
