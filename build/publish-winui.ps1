param(
    [string]$Configuration = "Release",
    [ValidateSet("win-x64")][string]$Runtime = "win-x64"
)

# Compatibility entry point for existing local scripts.
& (Join-Path $PSScriptRoot "publish.ps1") -Configuration $Configuration
