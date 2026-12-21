# Convert raw target value to structured target (supports PING:ip for ping-only targets)
function Convert-Target {
    param(
        [string]$Name,
        [string]$Value
    )

    if ($Value -like "PING:*") {
        $url = $null
        $pingTarget = $Value -replace '^PING:\s*', ''
    } else {
        $url = $Value
        $pingTarget = $url -replace "^https?://", "" -replace "/.*$", ""
    }

    return [pscustomobject]@{
        Name       = $Name
        Url        = $url
        PingTarget = $pingTarget
    }
}

function Get-StandardTargets {
    param([string]$TargetsFile)

    $rawTargets = New-Object System.Collections.Specialized.OrderedDictionary
    if (Test-Path $targetsFile) {
        Get-Content $targetsFile | ForEach-Object {
            if ($_ -match '^\s*(\w+)\s*=\s*"(.+)"\s*$') {
                $rawTargets[$matches[1]] = $matches[2]
            }
        }
    }

    if ($rawTargets.Count -eq 0) {
        Write-Host "[INFO] targets.txt missing or empty. Using defaults." -ForegroundColor Gray
        $rawTargets = [ordered]@{
            "Discord Main" = "https://discord.com"
            "Discord Gateway" = "https://gateway.discord.gg"
            "Discord CDN" = "https://cdn.discordapp.com"
            "Discord Updates" = "https://updates.discord.com"
            "YouTube Web" = "https://www.youtube.com"
            "YouTube Short" = "https://youtu.be"
            "YouTube Image" = "https://i.ytimg.com"
            "YouTube Video Redirect" = "https://redirector.googlevideo.com"
            "Google Main" = "https://www.google.com"
            "Google Gstatic" = "https://www.gstatic.com"
            "Cloudflare Web" = "https://www.cloudflare.com"
            "Cloudflare CDN" = "https://cdnjs.cloudflare.com"
            "Cloudflare DNS 1.1.1.1" = "PING:1.1.1.1"
            "Cloudflare DNS 1.0.0.1" = "PING:1.0.0.1"
            "Google DNS 8.8.8.8" = "PING:8.8.8.8"
            "Google DNS 8.8.4.4" = "PING:8.8.4.4"
            "Quad9 DNS 9.9.9.9" = "PING:9.9.9.9"
        }
    } else {
        Write-Host ""
        Write-Host "[INFO] Loaded targets from targets.txt" -ForegroundColor Gray
        Write-Host "[INFO] Targets loaded: $($rawTargets.Count)" -ForegroundColor Gray
    }

    foreach ($key in $rawTargets.Keys) {
        Convert-Target -Name $key -Value $rawTargets[$key]
    }
}

function Test-StandardTarget {
    param($Target, $Tests, $TimeoutSeconds)

    $httpPieces = @()
    if ($Target.Url) {
        $baseArgs = @(
            "-I", "-s", "-m", $TimeoutSeconds,
            "--connect-timeout", ([Math]::Min(2, $TimeoutSeconds)),
            "-o", "NUL", "-w", "%{http_code}", "--show-error"
        )
        foreach ($test in $tests) {
            try {
                $curlArgs = $baseArgs + $test.Args
                $stderr = $null
                & curl.exe @curlArgs $Target.Url 2>&1 | ForEach-Object {
                    if ($_ -is [System.Management.Automation.ErrorRecord]) {
                        $stderr += $_.Exception.Message + " "
                    }
                }

                if ($stderr -match "Could not resolve host|certificate|self[- ]?signed") {
                    $httpPieces += "$($test.Label):SSL  "
                    continue
                }

                $unsupported = "does not support|not\s+supported|unsupported (protocol|option|feature)|Unrecognized option|Unknown option|schannel"
                if ($LASTEXITCODE -eq 35 -or $stderr -match $unsupported) {
                    $httpPieces += "$($test.Label):UNSUP"
                    continue
                }

                if ($LASTEXITCODE -eq 0) {
                    $httpPieces += "$($test.Label):OK   "
                } else {
                    $httpPieces += "$($test.Label):ERROR"
                }
            } catch {
                $httpPieces += "$($test.Label):ERROR"
            }
        }
    }

    $pingResult = "n/a"
    if ($Target.PingTarget) {
        $ping = $null
        try {
            $ping = New-Object System.Net.NetworkInformation.Ping
            $reply = $ping.Send($Target.PingTarget, 1000)
            if ($reply.Status -eq [System.Net.NetworkInformation.IPStatus]::Success) {
                $pingResult = "{0:N0} ms" -f $reply.RoundtripTime
            } else {
                $pingResult = "Timeout"
            }
        } catch {
            $pingResult = "Timeout"
        } finally {
            if ($ping) { $ping.Dispose() }
        }
    }

    return [pscustomobject]@{
        Name       = $Target.Name
        HttpTokens = $httpPieces
        PingResult = $pingResult
        IsUrl      = [bool]$Target.Url
    }
}

function Write-StandardResult {
    param($Result, [int]$Width)

    Write-Host "  $($Result.Name.PadRight($Width))    " -NoNewline
    if ($Result.IsUrl) {
        foreach ($token in $Result.HttpTokens) {
            $color = switch -Regex ($token) {
                'UNSUP'   { 'Yellow' }
                'SSL|ERR' { 'Red' }
                default   { 'Green' }
            }
            Write-Host " $token" -NoNewline -ForegroundColor $color
        }
        Write-Host " |" -NoNewline -ForegroundColor DarkGray
    }

    $pingColor = 'Cyan'
    if ($Result.PingResult -eq 'Timeout') {
        $pingColor = if ($Result.IsUrl) { 'Yellow' } else { 'Red' }
    }
    Write-Host " Ping: " -NoNewline -ForegroundColor DarkGray
    Write-Host $Result.PingResult -ForegroundColor $pingColor
}

function Invoke-StandardSuite {
    param([array]$Targets, [int]$TimeoutSeconds, [int]$MaxParallel)

    Write-Host "  > Running tests..." -ForegroundColor DarkGray
    $width = ($Targets | ForEach-Object { $_.Name.Length } | Measure-Object -Maximum).Maximum
    $fallback = {
        param($Target)
        [pscustomobject]@{
            Name = $Target.Name
            HttpTokens = @('HTTP:ERROR')
            PingResult = 'Timeout'
            IsUrl = [bool]$Target.Url
        }
    }
    $results = Invoke-ParallelChecks @PSBoundParameters -Worker ${function:Test-StandardTarget} -OnFailure $fallback
    foreach ($result in $results) {
        Write-StandardResult $result ([Math]::Max(10, [int]$width))
        $result
    }
}
