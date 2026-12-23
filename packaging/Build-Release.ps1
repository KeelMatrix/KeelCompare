[CmdletBinding()]
param(
    [string]$Version,
    [string]$IsccPath
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $Version) {
    [xml]$props = Get-Content -LiteralPath (Join-Path $repo 'Directory.Build.props') -Raw
    $Version = $props.Project.PropertyGroup.Version
}
if ($Version -notmatch '^\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?$') {
    throw 'Supply a valid release version or set Version in Directory.Build.props.'
}
$releaseRoot = Join-Path $repo ('artifacts/releases/' + $Version + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$publish = Join-Path $releaseRoot 'publish'
New-Item -ItemType Directory -Path $releaseRoot | Out-Null

dotnet publish (Join-Path $repo 'src/KeelCompare.Windows/KeelCompare.Windows.csproj') -c Release -r win-x64 --self-contained true -o $publish "-p:Version=$Version" -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw 'Windows publish failed.' }

$archive = Join-Path $releaseRoot "KeelCompare-$Version-win-x64.zip"
Compress-Archive -Path (Join-Path $publish '*') -DestinationPath $archive

if (-not $IsccPath) {
    $compiler = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($compiler) {
        $IsccPath = $compiler.Source
    } else {
        $IsccPath = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe'
    }
}
if (-not (Test-Path -LiteralPath $IsccPath -PathType Leaf)) {
    throw "Inno Setup compiler unavailable. Portable ZIP is at $archive. Pass -IsccPath to build the installer."
}
& $IsccPath '/Q' "/DReleaseVersion=$Version" "/DPublishDir=$publish" "/O$releaseRoot" (Join-Path $PSScriptRoot 'KeelCompare.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }

$setup = Join-Path $releaseRoot "KeelCompare-$Version-win-x64-setup.exe"
$hashes = Get-FileHash -LiteralPath $archive, $setup -Algorithm SHA256 |
    ForEach-Object { "$($_.Hash.ToLowerInvariant())  $([IO.Path]::GetFileName($_.Path))" }
$hashes | Set-Content -LiteralPath (Join-Path $releaseRoot 'SHA256SUMS.txt') -Encoding ascii
Write-Output "Release artifacts: $releaseRoot"
