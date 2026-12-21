function Invoke-ConfigTest {
    param($File, [string]$TestType, [array]$Targets, [hashtable]$Settings)

    Stop-Zapret
    Write-Host "  > Starting config..." -ForegroundColor Cyan
    $proc = Start-Process -FilePath "cmd.exe" -ArgumentList "/c `"$($file.FullName)`"" -WorkingDirectory $File.DirectoryName -PassThru -WindowStyle Minimized -ErrorAction Stop
    try {
        if (-not (Wait-WinwsReady)) {
            Write-Host "  > Strategy failed to start (winws process not found). Skipping..." -ForegroundColor Red
            return
        }

        $results = if ($TestType -eq 'standard') {
            Invoke-StandardSuite -Targets $Targets @Settings
        } else {
            Invoke-DpiSuite -Targets $Targets @Settings
        }
        [pscustomobject]@{ Config = $File.Name; Type = $TestType; Results = @($results) }
    } finally {
        Stop-Zapret
        if (-not $proc.HasExited) {
            Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
        }
        $proc.Dispose()
    }
}

function Invoke-TestSession {
    param(
        [array]$BatFiles,
        [string]$TestType,
        [array]$Targets,
        [hashtable]$Settings,
        [string]$FlagFile
    )

    Write-Host ""
    Write-Host "============================================================" -ForegroundColor Cyan
    Write-Host "                 ZAPRET CONFIG TESTS" -ForegroundColor Cyan
    Write-Host "                 Mode: $($testType.ToUpper())" -ForegroundColor Cyan
    Write-Host "                 Total configs: $($batFiles.Count.ToString().PadLeft(2))" -ForegroundColor Cyan
    Write-Host "============================================================" -ForegroundColor Cyan

    $previousUpdateCheck = $env:NO_UPDATE_CHECK
    $originalWinws = @(Get-WinwsSnapshot)
    try {
        $env:NO_UPDATE_CHECK = "1"
        if ($TestType -eq 'dpi' -and (Get-IpsetStatus) -ne 'any') {
            Enable-TestIpset $FlagFile
        }
        Write-Host "[WARNING] Tests may take several minutes to complete. Please wait..." -ForegroundColor Yellow

        $configNum = 0
        foreach ($file in $BatFiles) {
            $configNum++
            Write-Host ""
            Write-Host "------------------------------------------------------------" -ForegroundColor DarkCyan
            Write-Host "  [$configNum/$($batFiles.Count)] $($file.Name)" -ForegroundColor Yellow
            Write-Host "------------------------------------------------------------" -ForegroundColor DarkCyan
            Invoke-ConfigTest $file $TestType $Targets $Settings
        }
    } finally {
        try {
            Restore-PendingIpset $FlagFile
        } finally {
            $env:NO_UPDATE_CHECK = $previousUpdateCheck
            Restore-WinwsSnapshot -Snapshot $originalWinws
        }
    }
}
