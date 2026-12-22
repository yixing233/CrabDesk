function Assert-CrabDeskStopped {
    if (Get-Process -Name CrabDesk,CrabDesk.WinUI,CrabDesk.Settings -ErrorAction SilentlyContinue) {
        throw "Close the running CrabDesk instance before starting this isolated check."
    }
}

function Get-CrabDeskSettingsWindow([System.Diagnostics.Process]$HostProcess) {
    if ($HostProcess.HasExited) { return $null }
    $expected = Join-Path (Split-Path -Parent $HostProcess.Path) "settings\CrabDesk.Settings.exe"
    Get-Process -Name CrabDesk.Settings -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $expected -and $_.MainWindowHandle -ne [IntPtr]::Zero } |
        Select-Object -First 1
}

function Stop-CrabDeskValidationHost([System.Diagnostics.Process]$HostProcess) {
    if ($HostProcess.HasExited) { return }
    $request = Start-Process -FilePath $HostProcess.Path -ArgumentList "--exit-existing" -PassThru -WindowStyle Hidden
    if (-not $request.WaitForExit(5000) -or -not $HostProcess.WaitForExit(15000)) {
        throw "CrabDesk did not exit cleanly. Exit from the tray before continuing."
    }
}
