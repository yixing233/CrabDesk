param(
    [ValidatePattern('^[A-Za-z0-9_-]+$')][string]$ArtifactSet,
    [switch]$SettingsBuilt,
    [string]$Configuration = "Release",
    [string]$Version = "",
    [string]$GitHubOwner = $env:CRABDESK_GITHUB_OWNER,
    [string]$GitHubRepository = $env:CRABDESK_GITHUB_REPOSITORY_NAME
)

$ErrorActionPreference = "Stop"
$root = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$artifacts = Join-Path $root "artifacts"
if ($ArtifactSet) { $artifacts = Join-Path $artifacts $ArtifactSet }
$output = [System.IO.Path]::GetFullPath((Join-Path $artifacts "publish\win-x64"))
if (-not $output.StartsWith($artifacts, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Publish paths must stay inside the repository artifacts directory."
}

if (-not $SettingsBuilt) {
    & (Join-Path $PSScriptRoot "build-settings.ps1") -Configuration $Configuration
}
foreach ($instance in Get-Process -Name CrabDesk,CrabDesk.Settings,CrabDesk.WinUI -ErrorAction SilentlyContinue) {
    if ($instance.Path -and $instance.Path.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Exit the running application in $output from its tray before publishing."
    }
}

Remove-Item -LiteralPath $output -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $output -Force | Out-Null

$buildProperties = @()
if (-not [string]::IsNullOrWhiteSpace($Version)) {
    $buildProperties += "-p:Version=$Version"
}
if (-not [string]::IsNullOrWhiteSpace($GitHubOwner)) {
    $buildProperties += "-p:CrabDeskGitHubOwner=$GitHubOwner"
}
if (-not [string]::IsNullOrWhiteSpace($GitHubRepository)) {
    $buildProperties += "-p:CrabDeskGitHubRepository=$GitHubRepository"
}

dotnet publish (Join-Path $root "CrabDesk.Host\CrabDesk.Host.csproj") `
    -c $Configuration -r win-x64 --self-contained false `
    -p:SelfContained=false -p:PublishTrimmed=false `
    -p:DebugType=None -p:DebugSymbols=false `
    -o $output @buildProperties
if ($LASTEXITCODE -ne 0) {
    throw "CrabDesk publish failed with exit code $LASTEXITCODE."
}

foreach ($name in @("CrabDesk.exe", "settings\CrabDesk.Settings.exe", "CrabDesk.deps.json", "Assets\tabler-icons.ttf")) {
    if (-not (Test-Path -LiteralPath (Join-Path $output $name))) { throw "Missing published file: $name" }
}
$forbidden = Get-ChildItem -LiteralPath $output -File -Recurse | Where-Object {
    $_.Name -match '\.(pri|xbf)$|^(CrabDesk\.WinUI|Microsoft\.(WindowsAppSDK|WindowsAppRuntime|UI\.Xaml|WinUI|Graphics\.Canvas))'
}
if ($forbidden) { throw "Unexpected Windows App SDK payload: $($forbidden.Name)" }
$deps = Get-Content -LiteralPath (Join-Path $output "CrabDesk.deps.json") -Raw
if ($deps -match 'Microsoft\.(WindowsAppSDK|WindowsAppRuntime|WinUI|UI\.Xaml|Graphics\.Win2D)') {
    throw "Unexpected Windows App SDK dependency in the host."
}

Get-ChildItem -LiteralPath $output -Filter "*.pdb" | Remove-Item -Force
# App-local runtime files from the retired self-contained flavor. If any of
# these reach the framework-dependent payload, an upgrade leaves them in {app}
# and the app-local hostfxr.dll pins the .NET root to the install directory
# (startup fails with 0x80008096). installer\CrabDesk.iss deletes this same set
# from {app} before every install.
$staleRuntimeFiles = @(
    "clrcompression.dll", "clretwrc.dll", "clrgc.dll", "clrjit.dll", "coreclr.dll",
    "createdump.exe", "hostfxr.dll", "hostpolicy.dll", "Microsoft.WindowsAppRuntime.dll",
    "mscordbi.dll", "mscorrc.dll", "mscorlib.dll", "netstandard.dll", "System.Private.CoreLib.dll"
)
foreach ($runtimeFile in $staleRuntimeFiles) {
    if (Test-Path -LiteralPath (Join-Path $output $runtimeFile)) {
        throw "Framework-dependent publish unexpectedly contains app-local runtime file: $runtimeFile"
    }
}
if (Get-ChildItem -LiteralPath $output -Filter "mscordaccore*" -ErrorAction SilentlyContinue | Select-Object -First 1) {
    throw "Framework-dependent publish unexpectedly contains app-local runtime file: mscordaccore*"
}
if (-not (Test-Path -LiteralPath (Join-Path $output "CrabDesk.runtimeconfig.json"))) {
    throw "Framework-dependent publish did not produce CrabDesk.runtimeconfig.json."
}

Write-Host "Framework-dependent CrabDesk published to $output"
