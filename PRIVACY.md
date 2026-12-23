# Privacy and local data

KeelCompare compares text on your device. The desktop app has no account, analytics service or automatic upload. You can compare pasted text offline. Files you choose on network drives or in synced folders follow the behavior of those locations.

## What KeelCompare remembers

The Windows app keeps settings in `%LOCALAPPDATA%\KeelMatrix\KeelCompare`. The portable ZIP uses the same location as the installer.

| File | Contents | When written |
| --- | --- | --- |
| `view-preferences.json` | Theme, zoom, wrapping, whitespace display, linked scrolling, highlight detail, changes-only mode and the keep-drafts preference | When the window closes |
| `comparison-presets.json` | Custom preset names and filter settings | When you save, update or delete a preset |
| `recent-pairs.json` | History preference and up to ten ordered pairs of absolute paths | When you change history settings or use file pairs with history enabled |

**Recent pairs are off by default.** Enabling history includes the current pair if both panes have file paths. Reopening reads the files from disk. Under **File → Recent comparison pairs**, choose **Clear history** to remove the entries or turn off **Remember file pairs** to clear them and stop recording.

These JSON files are plain text. Empty `.lock` files coordinate updates between open windows. To reset all local settings, close every KeelCompare window and remove the settings files above. Uninstalling the app can leave these files in place.

## Optional drafts

By default, closing a window with unsaved changes prompts once for both panes. **Keep drafts** stores both panes, including any unchanged pane, in an encrypted file under `Drafts` in the settings folder. It also stores comparison filters, original file paths, encodings, last saved text and file versions. Windows Data Protection encrypts each draft for your Windows account. Software running as that account can also decrypt it.

Choose **Discard all** to close without saving edits or keeping a draft. **File → Keep drafts on close** controls automatic retention. Turning it off restores the prompt. Recent file history is a separate preference.

KeelCompare opens the newest pending draft on launch and deletes that copy after restoring it. Each additional launch can restore another closed window. To remove pending drafts without opening them, delete the `.draft` files in the folder. This discards any unsaved work they contain. Uninstalling may leave these files behind.

## Text and reports

Undo history and the contents of the search and replacement fields stay in memory. Once you apply a replacement, the resulting text becomes part of the document and can appear in a draft, saved file or report. Saving and exporting use a temporary file in the destination folder before replacing the target.

- **Copy comparison summary** puts file names and changed text on the Windows clipboard.
- **Export text report** writes file names, comparison settings and changed blocks.
- **Export HTML report** includes both documents, including unchanged text. Changes-only view and comparison filters do not redact the report.

Windows clipboard history, file dialogs and other system services have their own settings. Use invented examples when filing issues, and check screenshots for visible paths and document content.
