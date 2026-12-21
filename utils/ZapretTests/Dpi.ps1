function Get-DpiSuite {
    param([int]$TimeoutSeconds)
    # Suite sourced from https://github.com/hyperion-cs/dpi-checkers (Apache-2.0 license)
    # Original copyright retained from dpi-checkers repository
    $url = "https://hyperion-cs.github.io/dpi-checkers/ru/tcp-16-20/suite.v2.json"

    try {
        (Invoke-RestMethod -Uri $url -TimeoutSec $TimeoutSeconds) |
            Select-Object `
                @{n='Id';       e={$_.id}},
                @{n='Provider'; e={$_.provider}},
                @{n='Country';  e={$_.country}},
                @{n='Host';     e={$_.host}}
    }
    catch {
        Write-Host "[WARN] Fetch dpi suite failed." -ForegroundColor Yellow
        @()
    }
}

function Get-DpiTargets {
    param([string]$CustomHost, [int]$TimeoutSeconds)

    if ($CustomHost) {
        return @{ Id = "CUSTOM"; Provider = "Custom"; Country = "💡"; Host = $CustomHost }
    } else {
        Get-DpiSuite -TimeoutSeconds $TimeoutSeconds
    }
}

function Test-DpiTarget {
    param($payloadFile, $target, $tests, $rangeSpec, $TimeoutSeconds)

    $warned = $false
    $lines = @()

    foreach ($test in $tests) {
        $curlArgs = @(
            "--range", $rangeSpec,
            "-m", $TimeoutSeconds,
            "--connect-timeout", ([Math]::Min(3, $TimeoutSeconds)),
            "-w", "%{http_code} %{size_upload} %{size_download} %{time_total}",
            "-o", "NUL",
            "-X", "POST",
            "--data-binary", "@$payloadFile",
            "-s"
        ) + $test.Args + @("https://$($target.Host)")

        $output = & curl.exe @curlArgs 2>&1
        $exit = $LASTEXITCODE
        $text = ($output | Out-String).Trim()

        $code = "NA"
        $upBytes = 0
        $downBytes = 0
        $time = -1

        if ($text -match '^(?<code>\d{3})\s+(?<up>\d+)\s+(?<down>\d+)\s+(?<time>[\d\.]+)$') {
            $code = $matches['code']
            $upBytes = [int64]$matches['up']
            $downBytes = [int64]$matches['down']
            $time = [double]$matches['time']
        } elseif (($exit -eq 35) -or ($text -match "not supported|does not support|protocol\s+'.+'\s+not\s+supported|protocol\s+.+\s+not\s+supported|unsupported protocol|TLS.not supported|Unrecognized option|Unknown option|unsupported option|unsupported feature|schannel|SSL")) {
            $code = "UNSUP"
        } elseif ($text) {
            $code = "ERR"
        }

        $upKB = [math]::Round($upBytes / 1024, 1)
        $downKB = [math]::Round($downBytes / 1024, 1)
        $status = "OK"
        $color = "Green"

        if ($code -eq "UNSUP") {
            $status = "UNSUPPORTED"
            $color = "Yellow"
        } elseif ($exit -ne 0 -or $code -eq "ERR" -or $code -eq "NA") {
            $status = "FAIL"
            $color = "Red"
        }

        if (($upBytes -gt 0) -and ($downBytes -eq 0) -and ($time -ge $TimeoutSeconds) -and ($exit -ne 0)) {
            $status = "LIKELY_BLOCKED"
            $color = "Yellow"
            $warned = $true
        }

        $lines += [PSCustomObject]@{
            TestLabel = $test.Label
            Code      = $code
            UpBytes   = $upBytes
            UpKB      = $upKB
            DownBytes = $downBytes
            DownKB    = $downKB
            Time      = $time
            Status    = $status
            Color     = $color
            Warned    = $warned
        }
    }

    return [PSCustomObject]@{
        TargetId = $target.Id
        Provider = $target.Provider
        Country   = $target.Country
        Lines    = $lines
        Warned   = $warned
    }
}

function Write-DpiResult {
    param($res)

    Write-Host "`n=== [$($res.Country)][$($res.Provider)] $($res.TargetId) ===" -ForegroundColor DarkCyan
    foreach ($line in $res.Lines) {
        $msg = "[{0}] code={1} buf_up={2} bytes ({3} KB) buf_down={4} bytes ({5} KB) time={6}s status={7}" -f $line.TestLabel, $line.Code, $line.UpBytes, $line.UpKB, $line.DownBytes, $line.DownKB, $line.Time, $line.Status
        Write-Host $msg -ForegroundColor $line.Color
        if ($line.Status -eq "LIKELY_BLOCKED") {
            Write-Host "  Pattern matches 16-20KB freeze; censor likely cutting this strategy." -ForegroundColor Yellow
        }
    }
    if (-not $res.Warned) {
        Write-Host "  No 16-20KB freeze pattern for this target." -ForegroundColor Green
    }
}

function Invoke-DpiSuite {
    param(
        [array]$Targets,
        [int]$TimeoutSeconds,
        [int]$RangeBytes,
        [int]$MaxParallel
    )

    $rangeSpec = "0-$($RangeBytes - 1)"
    $warnDetected = $false

    Write-Host "[INFO] Targets: $($Targets.Count) (custom URL overrides suite). Range: $rangeSpec bytes; Timeout: $($TimeoutSeconds)s" -ForegroundColor Cyan
    Write-Host "[INFO] Starting DPI TCP 16-20 checks (parallel: $MaxParallel)..." -ForegroundColor DarkGray

    $payload = New-Object byte[] $RangeBytes
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($payload) } finally { $rng.Dispose() }

    $fallback = {
        param($Target)
        [pscustomobject]@{
            TargetId = $Target.Id
            Provider = $Target.Provider
            Country = $Target.Country
            Lines = @([pscustomobject]@{ TestLabel = 'RUNSPACE'; Code = 'ERR'; Status = 'FAIL'; Color = 'Red' })
            Warned = $false
        }
    }

    $payloadFile = New-TemporaryFile -ErrorAction Stop
    try {
        [IO.File]::WriteAllBytes($payloadFile.FullName, $payload)
        $options = @{
            Targets = $Targets
            MaxParallel = $MaxParallel
            TimeoutSeconds = $TimeoutSeconds
            Worker = ${function:Test-DpiTarget}
            Parameters = @{ PayloadFile = $payloadFile.FullName; RangeSpec = $rangeSpec }
            OnFailure = $fallback
        }
        Invoke-ParallelChecks @options | ForEach-Object {
            Write-DpiResult $_
            if ($_.Warned) { $warnDetected = $true }
            $_
        }
    } finally {
        Remove-Item -LiteralPath $payloadFile -Force -ErrorAction SilentlyContinue
    }

    if ($warnDetected) {
        Write-Host ""
        Write-Host "[WARNING] Detected possible DPI TCP 16-20 blocking on one or more targets. Consider changing strategy/SNI/IP." -ForegroundColor Red
    } else {
        Write-Host ""
        Write-Host "[OK] No 16-20KB freeze pattern detected across targets." -ForegroundColor Green
    }
}
