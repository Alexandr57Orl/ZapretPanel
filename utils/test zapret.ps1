#requires -Version 5.1
$rootDir = Split-Path -Parent $PSScriptRoot
$listsDir = Join-Path $rootDir 'lists'
$resultsDir = Join-Path $PSScriptRoot 'test results'
$flagFile = Join-Path $rootDir 'ipset_switched.flag'

try {
    foreach ($component in 'Console', 'Settings', 'Ipset', 'Winws', 'Parallel', 'Standard', 'Dpi', 'Report', 'Runner') {
        . (Join-Path $PSScriptRoot "ZapretTests\$component.ps1")
    }

    Restore-PendingIpset $flagFile
    if (-not (Test-Prerequisites)) { throw 'Fix the errors above and rerun.' }

    $batFiles = @(Get-TestConfigs $rootDir)
    if (-not $batFiles.Count) { throw 'No configuration .bat files found.' }

    $testType = Read-TestType
    if ((Read-ModeSelection) -eq 'select') {
        $batFiles = @(Read-ConfigSelection $batFiles)
    }

    $settings = Get-TestSettings $testType
    if ($testType -eq 'dpi') {
        $targets = @(Get-DpiTargets -CustomHost $env:MONITOR_HOST -TimeoutSeconds $settings.TimeoutSeconds)
        $originalIpsetStatus = Get-IpsetStatus
        if ($originalIpsetStatus -ne "any") {
            Write-Host "[INFO] Current ipset status: $originalIpsetStatus" -ForegroundColor Cyan
            Write-Host "[WARNING] Ipset will be switched to 'any' for accurate DPI tests." -ForegroundColor Yellow
            Write-Host "[WARNING] If you close the window with the X button, ipset will NOT restore immediately." -ForegroundColor Yellow
            Write-Host "[WARNING] It will be restored automatically on the next script run." -ForegroundColor Yellow
        }
    } else {
        $targets = @(Get-StandardTargets (Join-Path $PSScriptRoot 'targets.txt'))
    }
    if (-not $targets.Count) { throw 'No targets available for testing.' }

    New-Item -ItemType Directory -Path $resultsDir -Force -ErrorAction Stop | Out-Null
    $runs = @(Invoke-TestSession $batFiles $testType $targets $settings $flagFile)
    Write-Host "All tests finished." -ForegroundColor Green
    Write-TestReport $runs $resultsDir
} catch {
    Write-Host "[ERROR] $_" -ForegroundColor Red
    Wait-AnyKey -Message "Press any key to exit..."
    exit 1
}

Wait-AnyKey
