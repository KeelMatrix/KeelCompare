# Reporting a security issue

Email [keelmatrix@gmail.com](mailto:keelmatrix@gmail.com?subject=KeelCompare%20security%20report) privately with the subject **KeelCompare security report**.

Keep sensitive details out of public issues, discussions and pull requests. For ordinary comparison or layout bugs, follow the [contribution guide](CONTRIBUTING.md#report-a-bug).

## What to include

- The version from **Help → About KeelCompare** or the commit ID, your Windows version and how you installed the app.
- What you expected, what happened and who might be affected.
- The shortest steps that reproduce the issue with invented text. Include relevant settings such as draft retention, export format or file encoding.

Examples include an exported report running input as code, unintended disclosure of document contents, or a file operation writing outside the chosen destination. See [Privacy and local data](PRIVACY.md) for the intended behavior.

Remove credentials, usernames and private paths. Keep real documents, reports and draft files off email. If the issue needs sensitive evidence, describe it first so we can agree on a way to share it.

## Versions and disclosure

KeelCompare is in preview. For a source build, include the commit ID from `git rev-parse HEAD`. If you can check safely, mention whether the issue also occurs on `main`. Reports about earlier builds are welcome. Please give KeelMatrix time to investigate and coordinate a fix before publishing details.
