param([string]$IsccPath = "ISCC.exe")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
[xml]$hostProject = Get-Content -LiteralPath "$root\CrabDesk.Host\CrabDesk.Host.csproj" -Raw
$targetVersion = [string]($hostProject.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
if (!$targetVersion) { throw "Host version is missing." }
$source = Get-Content -LiteralPath "$root\installer\CrabDesk.iss" -Raw
$previousId = "8AF9FCA9-D889-4ED7-B5A2-AC052B94016D"
$checks = @(
    "CommunityToolkit.Mvvm.dll",
    "Microsoft.InteractiveExperiences.Projection.dll",
    "Microsoft.Security.Authentication.OAuth.Projection.dll",
    "Microsoft.Web.WebView2.Core.dll",
    "Microsoft.Web.WebView2.Core.Projection.dll",
    "Microsoft.Windows.ApplicationModel.Background.Projection.dll",
    "Microsoft.Windows.ApplicationModel.Background.UniversalBGTask.dll",
    "Microsoft.Windows.ApplicationModel.DynamicDependency.Projection.dll",
    "Microsoft.Windows.ApplicationModel.Resources.Projection.dll",
    "Microsoft.Windows.ApplicationModel.WindowsAppRuntime.Projection.dll",
    "Microsoft.Windows.AppLifecycle.Projection.dll",
    "Microsoft.Windows.AppNotifications.Builder.Projection.dll",
    "Microsoft.Windows.AppNotifications.Projection.dll",
    "Microsoft.Windows.BadgeNotifications.Projection.dll",
    "Microsoft.Windows.Foundation.Projection.dll",
    "Microsoft.Windows.Management.Deployment.Projection.dll",
    "Microsoft.Windows.Media.Capture.Projection.dll",
    "Microsoft.Windows.PushNotifications.Projection.dll",
    "Microsoft.Windows.Security.AccessControl.Projection.dll",
    "Microsoft.Windows.Storage.Pickers.Projection.dll",
    "Microsoft.Windows.Storage.Projection.dll",
    "Microsoft.Windows.System.Power.Projection.dll",
    "Microsoft.Windows.System.Projection.dll",
    "WebView2Loader.dll",
    "Assets\lucide.ttf",
    "CrabDesk.WinUI.exe", "Views\GeneralPage.xbf", "Windows\Popup.xbf"
)
function Invoke-Fixture([string]$File, [string]$Arguments) {
    $process = Start-Process -FilePath $File -ArgumentList $Arguments -WindowStyle Hidden -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw "$File exited with $($process.ExitCode). See $testRoot" }
}

foreach ($version in "1.2.0", "1.3.1", "1.4.0") {
    # Use the historical installer logic, with inert files and an isolated identity.
    $old = (git -C $root show "v$($version):installer/CrabDesk.iss") -join [Environment]::NewLine
    if ($LASTEXITCODE) { throw "Missing tag v$version" }
    $id = [guid]::NewGuid().ToString()
    $testRoot = Join-Path $root "artifacts\upgrade-$id"
    $app = Join-Path $testRoot "Custom Folder"
    $key = "Software\CrabDesk\Tests\$id"
    $startup = "HKCU:\$key\Run"
    $uninstall = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{$id}_is1"
    $legacy = Join-Path $testRoot "legacy"
    $current = Join-Path $testRoot "current"
    $repair = $version -eq '1.4.0'
    $oldFiles = if ($repair) { @("CrabDesk.exe", "settings\CrabDesk.Settings.exe") } else { $checks }
    foreach ($path in $oldFiles) {
        $file = Join-Path $legacy $path
        New-Item -ItemType Directory -Path (Split-Path $file) -Force | Out-Null
        Set-Content -LiteralPath $file -Value "legacy"
    }
    New-Item -ItemType Directory -Path "$current\settings" | Out-Null
    Set-Content -LiteralPath "$current\CrabDesk.exe" -Value "new"
    Set-Content -LiteralPath "$current\settings\CrabDesk.Settings.exe" -Value "new"
    foreach ($stage in "legacy", "current") {
        $script = if ($stage -eq "legacy") { $old } else { $source }
        $number = if ($stage -eq "legacy") { $version } else { $targetVersion }
        $script = $script.Replace($previousId, $id).Replace('Software\Microsoft\Windows\CurrentVersion\Run', "$key\Run")
        $script = $script.Replace('Software\Classes\', "$key\Classes\").Replace('{autodesktop}', '{app}\Desktop').Replace('{autoprograms}', '{app}\Programs')
        $script = $script -replace '(?m)^(SetupIconFile=|Filename: ).*$', ''
        if (!$script.Contains("AppId={{$id}") -or $script -match '8AF9FCA9|Software\\Classes\\|CurrentVersion\\Run|\{auto|(?m)^Filename:') {
            throw "Fixture isolation failed."
        }
        $iss = Join-Path $testRoot "$stage.iss"
        Set-Content -LiteralPath $iss -Value $script -Encoding utf8BOM
        & $IsccPath /Q "/DMyPublishPath=$testRoot\$stage" "/DMyAppVersion=$number" "/DOutputDir=$testRoot" "/DOutputBaseFilename=$stage-setup" $iss
        if ($LASTEXITCODE) { throw "Fixture compilation failed." }
    }
    $argsBase = '/VERYSILENT /SP- /NORESTART /SUPPRESSMSGBOXES /TASKS=desktopicon /DIR="' + $app + '"'
    try {
        Invoke-Fixture "$testRoot\legacy-setup.exe" "$argsBase /LOG=""$testRoot\old.log"""
        if ((Get-ItemProperty $uninstall).DisplayVersion -ne $version) { throw "Old version setup failed." }
        New-Item $startup -Force | Out-Null
        $command = if ($repair) { "$app\CrabDesk.WinUI.exe" } elseif ($version -eq '1.2.0') { """$app\CrabDesk.WinUI.exe"" --background" } else { """$app\CrabDesk.WinUI.exe""" }
        Set-ItemProperty $startup CrabDesk $command
        if ($repair) {
            # Reproduce an incomplete upgrade: only the new host exists, but WinUI files and registration survived.
            Set-ItemProperty $uninstall DisplayVersion '1.3.1'
            Set-ItemProperty $uninstall DisplayIcon "$app\CrabDesk.WinUI.exe"
            Set-Content "$app\Microsoft.Windows.System.Projection.dll" "leftover"
            New-Item "$app\Views" -ItemType Directory -Force | Out-Null
        }
        Set-Content "$app\Views\personal.txt" "keep"
        Invoke-Fixture "$testRoot\current-setup.exe" "$argsBase /LOG=""$testRoot\new.log"""
        $entry = Get-ItemProperty $uninstall
        $run = Get-ItemPropertyValue $startup CrabDesk
        $left = @($checks | Where-Object { Test-Path -LiteralPath "$app\$_" })
        Write-Host "v$version -> $($entry.DisplayVersion) | $($entry.DisplayIcon) | $run | leftovers: $($left.Count)"
        if ($entry.DisplayVersion -ne $targetVersion -or $entry.DisplayIcon -ne "$app\CrabDesk.exe" -or $run -ne """$app\CrabDesk.exe""") {
            throw "Upgrade registration failed. See $testRoot"
        }
        if ($left) { throw "Stale files after upgrade: $left" }
        if ((Get-Content "$app\Views\personal.txt") -ne 'keep') { throw "Unrelated file changed." }
        $shell = New-Object -ComObject WScript.Shell
        foreach ($folder in 'Programs', 'Desktop') {
            if ($shell.CreateShortcut("$app\$folder\CrabDesk.lnk").TargetPath -ne "$app\CrabDesk.exe") { throw "Stale shortcut in $folder" }
        }
    } finally {
        if (Test-Path -LiteralPath "$app\unins000.exe") { Invoke-Fixture "$app\unins000.exe" '/VERYSILENT /NORESTART /SUPPRESSMSGBOXES' }
        if (Test-Path -LiteralPath "HKCU:\$key") { Remove-Item -LiteralPath "HKCU:\$key" -Recurse -Force }
    }
}
