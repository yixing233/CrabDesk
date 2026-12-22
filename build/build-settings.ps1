param(
    [ValidateSet("Release", "Debug")][string]$Configuration = "Release",
    [switch]$Test
)
$ErrorActionPreference = "Stop"
Push-Location (Join-Path $PSScriptRoot "..\CrabDesk.Settings")
try {
    if ($env:CI -or -not (Test-Path -LiteralPath "node_modules")) {
        npm ci
        if ($LASTEXITCODE) { throw "Settings dependencies failed to install." }
    }
    npm run build
    if ($LASTEXITCODE) { throw "Settings frontend build failed." }
    if ($Test) {
        npm test
        if ($LASTEXITCODE) { throw "Settings frontend tests failed." }
        cargo test --locked --manifest-path src-tauri/Cargo.toml
        if ($LASTEXITCODE) { throw "Settings Rust tests failed." }
    }
    $options = @("build", "--locked", "--manifest-path", "src-tauri/Cargo.toml")
    if ($Configuration -eq "Release") { $options += "--release" }
    cargo @options
    if ($LASTEXITCODE) { throw "Settings Rust build failed." }
}
finally { Pop-Location }
