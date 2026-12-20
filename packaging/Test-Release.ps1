[CmdletBinding()]
param([Parameter(Mandatory)][string]$ReleaseDirectory)

$ErrorActionPreference = 'Stop'
$release = (Resolve-Path -LiteralPath $ReleaseDirectory).Path
$setup = Get-ChildItem -LiteralPath $release -Filter '*-win-x64-setup.exe' -File
if (@($setup).Count -ne 1) { throw 'Select a single release directory.' }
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
try {
    $installer = Start-Process -FilePath $setup.FullName -ArgumentList @(
        '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/NOICONS',
        ('/DIR="' + $installPath + '"'), ('/LOG="' + (Join-Path $testRoot 'install.log') + '"')
    ) -WindowStyle Hidden -Wait -PassThru
    if ($installer.ExitCode -ne 0) { throw "Installer exited with $($installer.ExitCode)." }
    $exe = Join-Path $installPath 'KeelCompare.exe'
    if (-not (Test-Path -LiteralPath $exe) -or -not (Test-Path "HKCU:\$registryKey")) {
        throw 'Installation files or per-user uninstall registration missing.'
    }
    if ((Get-FileHash -LiteralPath $exe).Hash -ne (Get-FileHash -LiteralPath (Join-Path $release 'publish/KeelCompare.exe')).Hash) {
        throw 'Installed executable does not match the published executable.'
    }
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
    Write-Output 'Install and launch passed.'
}
finally {
    if ($app -and -not $app.HasExited) {
        if (-not $app.CloseMainWindow() -or -not $app.WaitForExit(10000)) {
            $app.Kill()
            $app.WaitForExit()
        }
    }
    $env:KEELCOMPARE_PREFERENCES_PATH = $previousPreferencesPath
    $uninstaller = Join-Path $installPath 'unins000.exe'
    if (Test-Path -LiteralPath $uninstaller) {
        $result = Start-Process -FilePath $uninstaller -ArgumentList @(
            '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', ('/LOG="' + (Join-Path $testRoot 'uninstall.log') + '"')
        ) -WindowStyle Hidden -Wait -PassThru
        if ($result.ExitCode -ne 0) { throw "Uninstaller exited with $($result.ExitCode)." }
    }
}
if ((Test-Path -LiteralPath (Join-Path $installPath 'KeelCompare.exe')) -or (Test-Path "HKCU:\$registryKey")) {
    throw 'Uninstall left the executable or registration behind.'
}
Write-Output "Uninstall passed. Logs: $testRoot"
