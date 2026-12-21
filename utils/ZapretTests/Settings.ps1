function Get-TestSettings {
    param([string]$TestType)

    $parallel = [Math]::Min(16, [Math]::Max(8, [Environment]::ProcessorCount * 2))
    if ($TestType -eq 'dpi') {
        $timeout = 5
        $range = 65536
        if ($env:MONITOR_TIMEOUT) { $timeout = [int]$env:MONITOR_TIMEOUT }
        if ($env:MONITOR_RANGE) { $range = [int]$env:MONITOR_RANGE }
        if ($env:MONITOR_MAX_PARALLEL) { $parallel = [int]$env:MONITOR_MAX_PARALLEL }
        return @{ TimeoutSeconds = $timeout; MaxParallel = $parallel; RangeBytes = $range }
    }

    $timeout = 4
    if ($env:TEST_CURL_TIMEOUT) { $timeout = [int]$env:TEST_CURL_TIMEOUT }
    if ($env:TEST_MAX_PARALLEL) { $parallel = [int]$env:TEST_MAX_PARALLEL }
    return @{ TimeoutSeconds = $timeout; MaxParallel = $parallel }
}

function Get-TestConfigs {
    param([string]$Directory)

    Get-ChildItem -LiteralPath $Directory -Filter '*.bat' -File |
        Where-Object { $_.Name -notlike 'service*' } |
        Sort-Object { [Regex]::Replace($_.Name, '(\d+)', { $args[0].Value.PadLeft(8, '0') }) }
}

function Test-Prerequisites {
    $hasErrors = $false
    # Check Admin
    $currentPrincipal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $currentPrincipal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Write-Host "[ERROR] Run as Administrator to execute tests" -ForegroundColor Red
        $hasErrors = $true
    } else {
        Write-Host "[OK] Administrator rights detected" -ForegroundColor Green
    }

    # Check curl
    if (-not (Get-Command "curl.exe" -ErrorAction SilentlyContinue)) {
        Write-Host "[ERROR] curl.exe not found" -ForegroundColor Red
        Write-Host "Install curl or add it to PATH" -ForegroundColor Yellow
        $hasErrors = $true
    } else {
        Write-Host "[OK] curl.exe found" -ForegroundColor Green
    }

    # Check if zapret service installed
    if (Get-Service -Name 'zapret' -ErrorAction SilentlyContinue) {
        Write-Host "[ERROR] Windows service 'zapret' is installed" -ForegroundColor Red
        Write-Host "         Remove the service before running tests" -ForegroundColor Yellow
        Write-Host "         Open service.bat and choose 'Remove Services'" -ForegroundColor Yellow
        $hasErrors = $true
    }
    return (-not $hasErrors)
}
