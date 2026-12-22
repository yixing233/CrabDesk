param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = [System.IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))

dotnet test (Join-Path $root "CrabDesk.Tests\CrabDesk.Tests.csproj") `
    -c $Configuration `
    --filter "FullyQualifiedName~BackupServiceTests"
if ($LASTEXITCODE -ne 0) {
    throw "Backup service verification failed with exit code $LASTEXITCODE."
}

dotnet test (Join-Path $root "CrabDesk.Runtime.Tests\CrabDesk.Runtime.Tests.csproj") `
    -c $Configuration --filter "FullyQualifiedName~SettingsWorkspaceTests"
if ($LASTEXITCODE -ne 0) { throw "Settings maintenance verification failed." }

Write-Host "Backup restore and settings maintenance verification passed."
