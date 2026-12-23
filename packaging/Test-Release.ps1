[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ReleaseDirectory,
    [string]$UpgradeFromDirectory
)

$ErrorActionPreference = 'Stop'
$release = (Resolve-Path -LiteralPath $ReleaseDirectory).Path
$setup = Get-ChildItem -LiteralPath $release -Filter '*-win-x64-setup.exe' -File
if (@($setup).Count -ne 1) { throw 'Select a single release directory.' }
$archive = Join-Path $release ($setup.BaseName -replace '-setup$', '.zip')
$manifest = Get-Content -LiteralPath (Join-Path $release 'SHA256SUMS.txt')
foreach ($artifact in @($setup.FullName, $archive)) {
    $actualHash = (Get-FileHash -LiteralPath $artifact -Algorithm SHA256).Hash.ToLowerInvariant()
    $entry = "$actualHash  $([IO.Path]::GetFileName($artifact))"
    if ($entry -notin $manifest) { throw "Invalid release checksum: $artifact" }
}
$noticePaths = @(
    'LICENSE',
    'THIRD-PARTY-NOTICES.md',
    'licenses/Microsoft.NETCore.App.Runtime.win-x64/LICENSE.TXT',
    'licenses/Microsoft.NETCore.App.Runtime.win-x64/THIRD-PARTY-NOTICES.TXT',
    'licenses/Microsoft.WindowsDesktop.App.Runtime.win-x64/LICENSE'
)
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    $entries = $zip.Entries | Where-Object Length -gt 0 | ForEach-Object { $_.FullName.Replace('\', '/') }
    foreach ($notice in $noticePaths) {
        if ($notice -notin $entries) { throw "Missing ZIP notice: $notice" }
    }
}
finally { $zip.Dispose() }
$previousSetup = $null
if ($UpgradeFromDirectory) {
    $previous = (Resolve-Path -LiteralPath $UpgradeFromDirectory).Path
    $previousSetup = Get-ChildItem -LiteralPath $previous -Filter '*-win-x64-setup.exe' -File
    if (@($previousSetup).Count -ne 1 -or $previousSetup.FullName -eq $setup.FullName) {
        throw 'Select a single earlier release directory.'
    }
}
$registryKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{354D399E-0B44-46A3-90B4-B90C05A25F3F}_is1'
if ((Test-Path "HKCU:\$registryKey") -or (Test-Path "HKLM:\$registryKey")) {
    throw 'An existing KeelCompare installation was found. Use a clean Windows account or VM.'
}

$testRoot = Join-Path $release ('install-test-' + [Guid]::NewGuid().ToString('N'))
$installPath = Join-Path $testRoot 'app'
New-Item -ItemType Directory -Path $testRoot | Out-Null
$previousPreferencesPath = $env:KEELCOMPARE_PREFERENCES_PATH
$env:KEELCOMPARE_PREFERENCES_PATH = Join-Path $testRoot 'preferences.json'
$app = $null

function Install-Setup($installerFile, [string]$logName) {
    $installer = Start-Process -FilePath $installerFile.FullName -ArgumentList @(
        '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/NOICONS',
        ('/DIR="' + $installPath + '"'), ('/LOG="' + (Join-Path $testRoot $logName) + '"')
    ) -WindowStyle Hidden -Wait -PassThru
    if ($installer.ExitCode -ne 0) { throw "Installer exited with $($installer.ExitCode)." }
}

try {
    if ($previousSetup) {
        Install-Setup $previousSetup 'previous-install.log'
        $oldExe = Join-Path $installPath 'KeelCompare.exe'
        if ((Get-FileHash -LiteralPath $oldExe).Hash -ne (Get-FileHash -LiteralPath (Join-Path $previous 'publish/KeelCompare.exe')).Hash) {
            throw 'Previous installation executable does not match its publish.'
        }
        [IO.File]::WriteAllText($env:KEELCOMPARE_PREFERENCES_PATH, '{"ZoomPercent":130,"ChangesOnly":true}', [Text.UTF8Encoding]::new($false))
    }
    Install-Setup $setup 'install.log'
    foreach ($notice in $noticePaths) {
        $installedNotice = Get-Item -LiteralPath (Join-Path $installPath $notice)
        if ($installedNotice.Length -eq 0) { throw "Empty installed notice: $notice" }
    }
    $exe = Join-Path $installPath 'KeelCompare.exe'
    if (-not (Test-Path -LiteralPath $exe) -or -not (Test-Path "HKCU:\$registryKey")) {
        throw 'Installation files or per-user uninstall registration missing.'
    }
    if ((Get-FileHash -LiteralPath $exe).Hash -ne (Get-FileHash -LiteralPath (Join-Path $release 'publish/KeelCompare.exe')).Hash) {
        throw 'Installed executable does not match the published executable.'
    }
    $expectedVersion = $setup.BaseName -replace '^KeelCompare-(.+)-win-x64-setup$', '$1'
    $actualVersion = ((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -split '\+', 2)[0]
    if ($expectedVersion -ne $actualVersion) { throw 'Installed application version does not match its package.' }
    $app = Start-Process -FilePath $exe -WindowStyle Hidden -PassThru
    if (-not $app.WaitForInputIdle(15000) -or $app.HasExited) { throw 'Installed application failed to initialize.' }
    $deadline = (Get-Date).AddSeconds(20)
    do {
        $app.Refresh()
        if ($app.HasExited) { throw "Installed application exited during startup ($($app.ExitCode))." }
        if ($app.MainWindowHandle -ne [IntPtr]::Zero -and $app.MainWindowTitle -eq 'KeelCompare') { break }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    if ($app.MainWindowHandle -eq [IntPtr]::Zero -or $app.MainWindowTitle -ne 'KeelCompare') {
        throw 'Installed application did not create its main window.'
    }
    if (-not $app.CloseMainWindow() -or -not $app.WaitForExit(10000) -or $app.ExitCode -ne 0) {
        throw 'Installed application did not close normally.'
    }
    if (-not (Test-Path -LiteralPath $env:KEELCOMPARE_PREFERENCES_PATH)) {
        throw 'Installed application did not persist the isolated view preferences on exit.'
    }
    if ($previousSetup) {
        $preferences = Get-Content -LiteralPath $env:KEELCOMPARE_PREFERENCES_PATH -Raw | ConvertFrom-Json
        if ($preferences.ZoomPercent -ne 130 -or -not $preferences.ChangesOnly) {
            throw 'Upgrade lost the existing view preferences.'
        }
        Write-Output 'Upgrade and preference preservation passed.'
    }
    Write-Output 'Install and launch passed.'
}
finally {
    try {
        if ($app -and -not $app.HasExited) {
            if (-not $app.CloseMainWindow() -or -not $app.WaitForExit(10000)) {
                $app.Kill()
                $app.WaitForExit()
            }
        }
    }
    finally {
        $env:KEELCOMPARE_PREFERENCES_PATH = $previousPreferencesPath
        $uninstaller = Join-Path $installPath 'unins000.exe'
        if (Test-Path -LiteralPath $uninstaller) {
            $result = Start-Process -FilePath $uninstaller -ArgumentList @(
                '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', ('/LOG="' + (Join-Path $testRoot 'uninstall.log') + '"')
            ) -WindowStyle Hidden -Wait -PassThru
            if ($result.ExitCode -ne 0) { throw "Uninstaller exited with $($result.ExitCode)." }
        }
    }
}
if ((Test-Path -LiteralPath (Join-Path $installPath 'KeelCompare.exe')) -or (Test-Path "HKCU:\$registryKey")) {
    throw 'Uninstall left the executable or registration behind.'
}
Write-Output "Uninstall passed. Logs: $testRoot"
