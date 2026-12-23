# KeelCompare branding

Bosun is the KeelCompare walrus. His paired ivory tusks evoke the application's two text panes, with ocean navy and blue linking the mascot to KeelMatrix's nautical identity.

**Tagline** — Two texts. Clear differences.

| Asset | Purpose |
| --- | --- |
| [bosun.png](bosun.png) | Original transparent mascot used in the toolbar, empty state and About dialog. |
| [keelcompare.ico](keelcompare.ico) | Windows shell and application icon with nine sizes from 16 to 256 pixels. |
| [readme-banner.png](readme-banner.png) | 1280 × 360 repository banner with mascot, wordmark and tagline. |
| [social-preview.png](social-preview.png) | 1280 × 640 GitHub social preview with a miniature text comparison. |

## Artwork source

Bosun was created for KeelCompare with an image generation tool. The Windows icon, banner and social preview all use the same mascot artwork. The [light](../../docs/images/keelcompare-light.png) and [dark](../../docs/images/keelcompare-dark.png) screenshots come from the Windows app using sample text.

## Refresh the README screenshots

From the repository root on Windows, use the [branding test](../../tests/KeelCompare.Windows.Tests/PreviewTests.cs) to render both themes with synthetic text. Windows high contrast overrides the dark theme, so use a standard theme for this check.

```powershell
New-Item -ItemType Directory -Force artifacts/screenshots | Out-Null
$env:KEELCOMPARE_BRAND_PREVIEW_PATH = Join-Path $PWD 'artifacts/screenshots/keelcompare-light.png'
$env:KEELCOMPARE_BRAND_DARK_PATH = Join-Path $PWD 'artifacts/screenshots/keelcompare-dark.png'
dotnet test tests/KeelCompare.Windows.Tests -c Release --filter 'FullyQualifiedName~BrandingUses'
```

Compare the rendered images with `docs/images`. Replace only screenshots that show a visible change and check the README image description.
