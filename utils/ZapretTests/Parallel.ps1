# Workers run in isolated PowerShell sessions. Pass all inputs explicitly.
function Invoke-ParallelChecks {
    param(
        [array]$Targets,
        [int]$MaxParallel,
        [int]$TimeoutSeconds,
        [scriptblock]$Worker,
        [scriptblock]$OnFailure,
        [hashtable]$Parameters = @{}
    )

    $tests = @(
        @{ Label = "HTTP";   Args = @("--http1.1") },
        @{ Label = "TLS1.2"; Args = @("--tlsv1.2", "--tls-max", "1.2") },
        @{ Label = "TLS1.3"; Args = @("--tlsv1.3", "--tls-max", "1.3") }
    )
    # One curl timeout per protocol, plus time for ping and startup.
    $waitMs = ($TimeoutSeconds * $tests.Count + 5) * 1000
    $pool = [runspacefactory]::CreateRunspacePool(1, $MaxParallel)
    $jobs = New-Object System.Collections.ArrayList
    try {
        $pool.Open()
        foreach ($target in $Targets) {
            $shell = [powershell]::Create()
            $job = [pscustomobject]@{ Shell = $shell; Target = $target; Handle = $null }
            [void]$jobs.Add($job)
            $shell.RunspacePool = $pool
            [void]$shell.AddScript($Worker.ToString())
            [void]$shell.AddParameter('Target', $target)
            [void]$shell.AddParameter('Tests', $tests)
            [void]$shell.AddParameter('TimeoutSeconds', $TimeoutSeconds)
            [void]$shell.AddParameters($Parameters)
            $job.Handle = $shell.BeginInvoke()
        }

        # Collect in input order so output stays stable across runs.
        foreach ($job in $jobs) {
            try {
                if (-not $job.Handle.AsyncWaitHandle.WaitOne($waitMs)) {
                    $job.Shell.Stop()
                    throw "Timed out after $waitMs ms"
                }
                $result = $job.Shell.EndInvoke($job.Handle)
                if ($result.Count -ne 1) { throw 'Expected one result per target' }
                $result[0]
            } catch {
                Write-Host "[WARN] Target check failed. $_" -ForegroundColor Yellow
                & $OnFailure $job.Target
            }
        }
    } finally {
        foreach ($job in $jobs) { $job.Shell.Dispose() }
        $pool.Dispose()
    }
}
