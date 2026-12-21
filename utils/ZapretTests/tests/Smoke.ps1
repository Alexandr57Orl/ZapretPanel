# Offline checks for Windows PowerShell 5.1. Never start real configurations.
$ErrorActionPreference = 'Stop'
$components = Split-Path -Parent $PSScriptRoot
foreach ($file in Get-ChildItem -LiteralPath $components -Filter '*.ps1' -File) {
    . $file.FullName
}

function Assert-Check {
    param([bool]$Success, [string]$Message)
    if (-not $Success) { throw $Message }
}

function Stop-Zapret {}
function Wait-WinwsReady { return $true }
function Get-WinwsSnapshot {}
function Restore-WinwsSnapshot { param($Snapshot) }
function Start-Process {
    $process = [pscustomobject]@{ HasExited = $true }
    $process | Add-Member -MemberType ScriptMethod -Name Dispose -Value {}
    return $process
}

$listsDir = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
$flag = Join-Path $listsDir 'flag'
$list = Join-Path $listsDir 'ipset-all.txt'
New-Item -ItemType Directory -Path $listsDir | Out-Null
try {
    $targetsFile = Join-Path $listsDir 'targets.txt'
    Assert-Check (@(Get-StandardTargets $targetsFile).Count -eq 17) 'Default targets'
    Set-Content $targetsFile @('Web = "https://example.invalid/path"', 'DNS = "PING:127.0.0.1"')
    $targets = @(Get-StandardTargets $targetsFile)
    Assert-Check ($targets[0].PingTarget -eq 'example.invalid' -and -not $targets[1].Url) 'Target parsing'

    $config = [pscustomobject]@{ Name = 'sample.bat'; DirectoryName = $listsDir; FullName = 'sample.bat' }
    $options = @{ MaxParallel = 2; TimeoutSeconds = 1 }
    $empty = [pscustomobject]@{ Name = 'offline'; Url = $null; PingTarget = $null }
    $runs = @(Invoke-TestSession @($config) standard @($empty, $empty) $options $flag)
    Assert-Check ($runs[0].Results.Count -eq 2 -and $runs[0].Results[0].PingResult -eq 'n/a') 'Parallel checks'

    $tokens = @('HTTP:OK   ', 'TLS1.2:SSL  ', 'TLS1.3:UNSUP')
    $run = @{ Config = 'best'; Type = 'standard'; Results = @(@{ IsUrl = $true; HttpTokens = $tokens; PingResult = '1 ms' }) }
    $counts = Get-ConfigSummary $run
    Assert-Check ($counts.OK -eq 1 -and $counts.ERROR -eq 1 -and $counts.UNSUP -eq 1 -and $counts.PingOK -eq 1) 'HTTP summary'
    Write-TestReport ($runs + @($run)) $listsDir
    $report = Get-Content (Join-Path $listsDir 'test_results_*.txt')
    Assert-Check ($report[-1] -eq 'Best strategy: best') 'Saved report'

    Enable-TestIpset $flag
    Restore-PendingIpset $flag
    Assert-Check (-not (Test-Path $list)) 'Originally missing ipset'
    Set-Content $list 'original'
    $options.RangeBytes = 64
    $dpi = Get-DpiTargets -CustomHost 'example.invalid' -TimeoutSeconds 1
    # Replace curl inside the isolated worker so the real pool and parser run offline.
    $worker = ${function:Test-DpiTarget}.ToString().Replace('& curl.exe @curlArgs 2>&1', "'200 64 32 0.1'")
    ${function:Test-DpiTarget} = [scriptblock]::Create($worker.Replace('$exit = $LASTEXITCODE', '$exit = 0'))
    $runs = @(Invoke-TestSession @($config) dpi @($dpi) $options $flag)
    Assert-Check ((Get-ConfigSummary $runs[0]).OK -eq 3) 'DPI summary'
    Assert-Check ((Get-Content $list) -eq 'original' -and -not (Test-Path $flag)) 'Restored ipset'

    function Invoke-DpiSuite { throw 'Simulated failure' }
    try {
        Invoke-TestSession @($config) dpi @($dpi) $options $flag
        throw 'Expected failure'
    } catch {
        if ($_.Exception.Message -ne 'Simulated failure') { throw }
    }
    Assert-Check ((Get-Content $list) -eq 'original' -and -not (Test-Path $flag)) 'Recovery after failure'
    Write-Host 'Offline checks passed.'
} finally {
    Get-ChildItem -LiteralPath $listsDir -File | Remove-Item
    Remove-Item -LiteralPath $listsDir
}
