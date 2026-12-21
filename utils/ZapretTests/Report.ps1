function Get-ConfigSummary {
    param($Run)

    if ($Run.Type -eq 'dpi') {
        $counts = @{ OK = 0; FAIL = 0; UNSUPPORTED = 0; LIKELY_BLOCKED = 0 }
        foreach ($target in $Run.Results) {
            foreach ($line in $target.Lines) {
                $counts[$line.Status]++
            }
        }
        return $counts
    }

    $counts = @{ OK = 0; ERROR = 0; UNSUP = 0; PingOK = 0; PingFail = 0 }
    foreach ($target in $Run.Results) {
        if ($target.IsUrl) {
            switch -Regex ($target.HttpTokens) {
                ':OK'        { $counts.OK++ }
                ':(SSL|ERROR)' { $counts.ERROR++ }
                ':UNSUP'     { $counts.UNSUP++ }
            }
        }
        if ($target.PingResult -in 'Timeout', 'n/a') {
            $counts.PingFail++
        } else {
            $counts.PingOK++
        }
    }
    return $counts
}

function Format-TestSummary {
    param($Analytics)

    $maxConfigLen = ($analytics.Keys | ForEach-Object { $_.Length } | Measure-Object -Maximum).Maximum
    foreach ($config in $analytics.Keys) {
        $a = $analytics[$config]
        $configPadded = $config.PadRight($maxConfigLen)
        if ($a.ContainsKey('PingOK')) {
            $line = "{0} : HTTP OK: {1,3}, ERR: {2,3}, UNSUP: {3,3}, Ping OK: {4,3}, Fail: {5,3}" -f `
                $configPadded, $a.OK, $a.ERROR, $a.UNSUP, $a.PingOK, $a.PingFail
        } else {
            $line = "{0} : OK: {1,3}, FAIL: {2,3}, UNSUP: {3,3}, BLOCKED: {4,3}" -f `
                $configPadded, $a.OK, $a.FAIL, $a.UNSUPPORTED, $a.LIKELY_BLOCKED
        }
        $line
    }
}

function Format-TestDetails {
    param([array]$Runs)

    foreach ($res in $Runs) {
        $config = $res.Config
        $type = $res.Type
        $results = $res.Results
        "Config: $config (Type: $type)"
        if ($type -eq 'standard') {
            foreach ($targetRes in $results) {
                $name = $targetRes.Name
                $http = $targetRes.HttpTokens -join ' '
                $ping = $targetRes.PingResult
                "  $name : $http | Ping: $ping"
            }
        } elseif ($type -eq 'dpi') {
            foreach ($targetRes in $results) {
                $id = $targetRes.TargetId
                $provider = $targetRes.Provider
                $country = $targetRes.Country
                if ($country) {
                    "  Target: [$country] $id ($provider)"
                } else {
                    "  Target: $id ($provider)"
                }
                foreach ($line in $targetRes.Lines) {
                    $test = $line.TestLabel
                    $code = $line.Code
                    $up = $line.UpKB
                    $down = $line.DownKB
                    $time = $line.Time
                    $status = $line.Status
                    "    ${test}: code=${code}  up=${up} KB  down=${down} KB  time=${time}s  status=${status}"
                }
            }
        }
        ""
    }
}

function Write-TestReport {
    param([array]$Runs, [string]$ResultsDir)

    if (-not $Runs.Count) {
        Write-Host "[WARN] No configs completed." -ForegroundColor Yellow
        return
    }

    $analytics = [ordered]@{}
    foreach ($run in $Runs) {
        $analytics[$run.Config] = Get-ConfigSummary $run
    }

    # Use successful pings as a tie-breaker for standard tests.
    $bestConfig = $analytics.Keys |
        Sort-Object -Descending -Property { $analytics[$_].OK }, { $analytics[$_].PingOK } |
        Select-Object -First 1

    $summary = @(Format-TestSummary $analytics)
    Write-Host ""
    Write-Host "=== ANALYTICS ===" -ForegroundColor Cyan
    foreach ($line in $summary) { Write-Host $line -ForegroundColor Yellow }
    Write-Host ""
    Write-Host "Best config: $bestConfig" -ForegroundColor Green
    Write-Host ""

    $dateStr = Get-Date -Format "yyyy-MM-dd_HH-mm-ss"
    $resultFile = Join-Path $resultsDir "test_results_$dateStr.txt"
    $lines = @(
        Format-TestDetails $Runs
        "=== ANALYTICS ==="
        $summary
        "Best strategy: $bestConfig"
    )
    $lines | Set-Content -LiteralPath $resultFile -Encoding UTF8 -ErrorAction Stop
    Write-Host "Results saved to $resultFile" -ForegroundColor Green
}
