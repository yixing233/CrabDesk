param(
    [string]$SetupExecutable = "..\artifacts\release\CrabDesk-Setup-x64.exe",
    [string]$ExpectedVersion = ""
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "host-validation.ps1")
Assert-CrabDeskStopped
$setup = if ([System.IO.Path]::IsPathRooted($SetupExecutable)) {
    [System.IO.Path]::GetFullPath($SetupExecutable)
}
else {
    [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot $SetupExecutable))
}
if (-not (Test-Path -LiteralPath $setup)) {
    throw "CrabDesk setup executable not found: $setup"
}

$uninstallKeys = @(
    "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{8AF9FCA9-D889-4ED7-B5A2-AC052B94016D}_is1",
    "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{8AF9FCA9-D889-4ED7-B5A2-AC052B94016D}_is1"
)
if ($uninstallKeys | Where-Object { Test-Path $_ }) {
    throw "An installed CrabDesk registration already exists; the isolated installer test will not replace it."
}

function Get-ExplorerHideIcons {
    try {
        return [int](Get-ItemPropertyValue "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" HideIcons)
    }
    catch {
        return 0
    }
}

$testRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("CrabDesk.InstallerTest." + [Guid]::NewGuid().ToString("N"))
$installDirectory = Join-Path $testRoot "app"
$dataDirectory = Join-Path $testRoot "data"
$setupLog = Join-Path $testRoot "setup.log"
$uninstallLog = Join-Path $testRoot "uninstall.log"
[System.IO.Directory]::CreateDirectory($testRoot) | Out-Null
[System.IO.Directory]::CreateDirectory($dataDirectory) | Out-Null
$previousDataDirectory = $env:CRABDESK_DATA_DIR
$previousHideIcons = Get-ExplorerHideIcons
$env:CRABDESK_DATA_DIR = $dataDirectory

$config = @{
    SchemaVersion = 15
    Settings = @{
        TakeOverDesktop = $true
        ShowSystemItems = $false
        ConfirmDeleteBox = $true
        ThemeMode = 0
        DesktopBehavior = @{
            LaunchToTray = $true
            RefreshAfterRename = $true
            ShowDesktopContextMenu = $false
        }
        Backup = @{
            DailyBackup = $false
            RetentionDays = 7
            BackupDirectory = ""
        }
        Updates = @{
            CheckOnStartup = $false
            Channel = 0
        }
    }
    Boxes = @(@{
        Id = [Guid]::NewGuid()
        Title = "Installer verification"
        MonitorId = "primary"
        Bounds = @{ X = 40; Y = 50; Width = 420; Height = 300 }
    })
    Assignments = @{}
    Organization = @{
        Enabled = $false
        RunOnStartup = $false
        RunOnDesktopChanges = $false
        ReassignExistingItems = $false
    }
    OrganizationRules = @()
}
$config | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $dataDirectory "config.json") -Encoding UTF8

# Reproduce an upgrade from the retired self-contained flavor: its app-local
# .NET host files linger in the install directory and poison the framework-
# dependent payload (app-local hostfxr.dll pins the .NET root to {app}).
# The installer must scrub them via [InstallDelete]; the list mirrors
# installer\CrabDesk.iss.
$staleRuntimeFiles = @(
    "clrcompression.dll", "clretwrc.dll", "clrgc.dll", "clrjit.dll", "coreclr.dll",
    "createdump.exe", "hostfxr.dll", "hostpolicy.dll", "Microsoft.WindowsAppRuntime.dll",
    "mscordaccore.dll", "mscordaccore_amd64_8_0_28_x64.dll", "mscordbi.dll",
    "mscorrc.dll", "mscorlib.dll", "netstandard.dll", "System.Private.CoreLib.dll",
    "CrabDesk.WinUI.exe", "CrabDesk.WinUI.pri", "App.xbf", "MainWindow.xbf"
)
[System.IO.Directory]::CreateDirectory($installDirectory) | Out-Null
foreach ($staleFile in $staleRuntimeFiles) {
    Set-Content -LiteralPath (Join-Path $installDirectory $staleFile) -Value "stale self-contained runtime leftover" -Encoding ascii
}

$appProcess = $null
$uninstaller = Join-Path $installDirectory "unins000.exe"
try {
    $installArguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /DIR=`"$installDirectory`" /LOG=`"$setupLog`""
    $installer = Start-Process -FilePath $setup -ArgumentList $installArguments -Wait -PassThru
    if ($installer.ExitCode -ne 0) {
        throw "CrabDesk setup exited with code $($installer.ExitCode). See $setupLog"
    }

    $installedApp = Join-Path $installDirectory "CrabDesk.exe"
    foreach ($required in $installedApp, (Join-Path $installDirectory "settings\CrabDesk.Settings.exe"), (Join-Path $installDirectory "LICENSE"), (Join-Path $installDirectory "PRIVACY.md"), $uninstaller) {
        if (-not (Test-Path -LiteralPath $required)) {
            throw "Installed file is missing: $required"
        }
    }
    foreach ($staleFile in $staleRuntimeFiles) {
        if (Test-Path -LiteralPath (Join-Path $installDirectory $staleFile)) {
            throw "Stale self-contained runtime file survived the upgrade: $staleFile"
        }
    }
    $productVersion = (Get-Item -LiteralPath $installedApp).VersionInfo.ProductVersion
    if ([string]::IsNullOrWhiteSpace($ExpectedVersion)) {
        $projectPath = Join-Path $PSScriptRoot "..\CrabDesk.Host\CrabDesk.Host.csproj"
        [xml]$project = Get-Content -LiteralPath $projectPath -Raw -Encoding UTF8
        $ExpectedVersion = [string]@($project.Project.PropertyGroup.Version | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })[0]
    }
    $expectedProductPrefix = if ($ExpectedVersion -match '^(\d{4})(\d{2})(\d{2})\.(\d{2})$') {
        "{0}.{1}.{2}" -f $Matches[1], [int]$Matches[2], [int]$Matches[3]
    }
    else { $ExpectedVersion }
    if ([string]::IsNullOrWhiteSpace($expectedProductPrefix) -or
        -not $productVersion.StartsWith($expectedProductPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Installed application version is unexpected: $productVersion"
    }

    $appProcess = Start-Process -FilePath $installedApp -PassThru
    Start-Sleep -Seconds 8
    $appProcess.Refresh()
    if ($appProcess.HasExited) {
        throw "The installed CrabDesk executable did not remain running."
    }

    $exitCommand = Start-Process -FilePath $installedApp -ArgumentList "--exit-existing" -Wait -PassThru
    if ($exitCommand.ExitCode -ne 0) {
        throw "The installed app exit command returned code $($exitCommand.ExitCode)."
    }
    if (-not $appProcess.WaitForExit(15000)) {
        throw "The installed CrabDesk process did not exit cleanly."
    }
    if ((Get-ExplorerHideIcons) -ne $previousHideIcons) {
        throw "Explorer desktop icon visibility was not restored after exiting the installed app."
    }

    $appProcess = Start-Process -FilePath $installedApp -PassThru
    Start-Sleep -Seconds 8
    if ($appProcess.HasExited) {
        throw "The installed CrabDesk process exited before the uninstall test."
    }

    $uninstallArguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=`"$uninstallLog`""
    $uninstallProcess = Start-Process -FilePath $uninstaller -ArgumentList $uninstallArguments -Wait -PassThru
    if ($uninstallProcess.ExitCode -ne 0) {
        throw "CrabDesk uninstaller exited with code $($uninstallProcess.ExitCode). See $uninstallLog"
    }
    if (-not $appProcess.WaitForExit(15000)) {
        throw "Uninstall did not stop the running CrabDesk process."
    }
    if (Test-Path -LiteralPath $installedApp) {
        throw "CrabDesk application files remained after uninstall."
    }
    if (-not (Test-Path -LiteralPath (Join-Path $dataDirectory "config.json"))) {
        throw "Uninstall unexpectedly removed the user's CrabDesk configuration."
    }
    if ((Get-ExplorerHideIcons) -ne $previousHideIcons) {
        throw "Explorer desktop icon visibility was not restored by uninstall."
    }
    if ($uninstallKeys | Where-Object { Test-Path $_ }) {
        throw "The CrabDesk uninstall registration remained after uninstall."
    }

    $hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
    $signed = (Get-AuthenticodeSignature -LiteralPath $setup).Status -eq "Valid"
    Write-Host "InstallerVersion=$productVersion; SHA256=$hash; Signed=$signed"
}
finally {
    if ($appProcess -and -not $appProcess.HasExited) {
        Stop-CrabDeskValidationHost $appProcess
    }
    if (Test-Path -LiteralPath $uninstaller) {
        $resolvedInstall = [System.IO.Path]::GetFullPath($installDirectory)
        $resolvedTestRoot = [System.IO.Path]::GetFullPath($testRoot)
        if ($resolvedInstall.StartsWith($resolvedTestRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
            Start-Process -FilePath $uninstaller -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART" -Wait -ErrorAction SilentlyContinue
        }
    }
    if ($null -eq $previousDataDirectory) {
        Remove-Item Env:\CRABDESK_DATA_DIR -ErrorAction SilentlyContinue
    }
    else {
        $env:CRABDESK_DATA_DIR = $previousDataDirectory
    }
    $resolvedRoot = [System.IO.Path]::GetFullPath($testRoot)
    $tempRoot = [System.IO.Path]::GetFullPath([System.IO.Path]::GetTempPath())
    if ($resolvedRoot.StartsWith($tempRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Write-Host "Installer install, launch, exit, uninstall and recovery verification passed."
