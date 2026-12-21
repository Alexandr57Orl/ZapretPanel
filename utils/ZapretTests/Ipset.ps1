function Get-IpsetStatus {
    $listFile = Join-Path $listsDir "ipset-all.txt"
    if (-not (Test-Path $listFile)) { return "none" }
    $raw = [IO.File]::ReadAllText($listFile)
    if ([string]::IsNullOrWhiteSpace($raw)) { return "any" }
    if ($raw -match '203\.0\.113\.113/32') { return "none" }
    return "loaded"
}

function Enable-TestIpset {
    param([string]$FlagFile)

    $listFile = Join-Path $listsDir 'ipset-all.txt'
    $backupFile = Join-Path $listsDir 'ipset-all.test-backup.txt'
    $state = 'missing'
    if (Test-Path -LiteralPath $listFile) {
        Copy-Item -LiteralPath $listFile -Destination $backupFile -Force -ErrorAction Stop
        $state = 'backed-up'
    }

    # Write recovery information before changing the active list.
    Set-Content -LiteralPath $FlagFile -Value $state -Encoding UTF8 -ErrorAction Stop
    Set-Content -LiteralPath $listFile -Value '' -Encoding UTF8 -ErrorAction Stop
}

function Restore-PendingIpset {
    param([string]$FlagFile)

    if (-not (Test-Path -LiteralPath $FlagFile)) { return }

    Write-Host "[INFO] Restoring original ipset mode..." -ForegroundColor DarkGray
    $listFile = Join-Path $listsDir 'ipset-all.txt'
    $backupFile = Join-Path $listsDir 'ipset-all.test-backup.txt'
    $state = Get-Content -LiteralPath $FlagFile -Raw -ErrorAction Stop
    if ($state -match '^missing\s*$') {
        if (Test-Path -LiteralPath $listFile) {
            Remove-Item -LiteralPath $listFile -ErrorAction Stop
        }
    } else {
        # Older versions used a blank flag with the same backup path.
        Copy-Item -LiteralPath $backupFile -Destination $listFile -Force -ErrorAction Stop
    }
    Remove-Item -LiteralPath $FlagFile -ErrorAction Stop
    if ($state -notmatch '^missing\s*$') {
        Remove-Item -LiteralPath $backupFile -ErrorAction Stop
    }
}
