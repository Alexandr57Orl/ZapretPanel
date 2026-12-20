# Embedded resource. Only validated DNS names arrive through the environment.
$ErrorActionPreference = 'Stop'
$WarningPreference = 'SilentlyContinue'
$ProgressPreference = 'SilentlyContinue'
$tag = 'ZapretPanel.AI.6c41dba5'
$server = '127.0.0.53'
function Clear-PanelRules {
    foreach ($rule in @(Get-DnsClientNrptRule)) {
        if ($rule.Comment -eq $tag -and $rule.DisplayName -eq $tag -and ($rule.NameServers -join ',') -eq $server) {
            Remove-DnsClientNrptRule -Name $rule.Name -Force -ErrorAction Stop
        }
    }
}
function Start-PanelPolicy {
    $zones = @($env:ZP_AI_ZONES -split ',')
    if ($zones.Count -gt 32) { throw 'INVALID' }
    foreach ($zone in $zones) {
        if ($zone -notmatch '\A([a-z0-9][a-z0-9-]{0,62}\.)+[a-z]{2,63}\z') { throw 'INVALID' }
    }
    foreach ($rule in @(Get-DnsClientNrptPolicy -Effective)) {
        foreach ($ns in $rule.Namespace) {
            $other = $ns.Trim('.').ToLowerInvariant()
            foreach ($zone in $zones) {
                if (!$other -or $other -eq $zone -or $zone.EndsWith('.'+$other) -or $other.EndsWith('.'+$zone)) { throw 'CONFLICT' }
            }
        }
    }
    foreach ($zone in $zones) {
        foreach ($ns in @($zone,('.'+$zone))) {
            Add-DnsClientNrptRule -Namespace $ns -NameServers $server -DisplayName $tag -Comment $tag | Out-Null
        }
    }
    $effective = @(Get-DnsClientNrptPolicy -Effective | Where-Object { ($_.NameServers -join ',') -eq $server } | ForEach-Object { $_.Namespace })
    foreach ($zone in $zones) {
        if ($effective -notcontains $zone -or $effective -notcontains ('.'+$zone)) { throw 'INACTIVE' }
    }
    Clear-DnsClientCache
    [Console]::WriteLine('READY')
    # EOF also arrives if the panel crashes.
    [void][Console]::ReadLine()
}
$mutex = [Threading.Mutex]::new($false,'Global\ZapretPanelAiDns6c41dba5')
$locked = $false
try {
    try { $locked = $mutex.WaitOne(0) } catch [Threading.AbandonedMutexException] { $locked = $true }
    if (!$locked) { throw 'BUSY' }
    Import-Module ($PSHOME+'\Modules\DnsClient\DnsClient.psd1') -ErrorAction Stop
    Clear-PanelRules
    if ($env:ZP_AI_ZONES) { Start-PanelPolicy }
} catch {
    $reason = $_.Exception.Message
    if ($reason -notin 'INACTIVE','CONFLICT','BUSY','INVALID') { $reason = 'ERROR' }
    [Console]::WriteLine($reason)
} finally {
    if ($locked) {
        try {
            Clear-PanelRules
            if (@(Get-DnsClientNrptRule | Where-Object { $_.Comment -eq $tag -and $_.DisplayName -eq $tag }).Count) { throw 'DIRTY' }
            Clear-DnsClientCache
            [Console]::WriteLine('CLEAN')
        } catch { [Console]::WriteLine('DIRTY') }
        $mutex.ReleaseMutex()
    }
    $mutex.Dispose()
}
