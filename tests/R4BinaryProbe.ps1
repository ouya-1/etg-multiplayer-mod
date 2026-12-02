param(
    [Parameter(Mandatory = $true)][string]$Dll,
    [Parameter(Mandatory = $true)][string]$OpsFile,
    [Parameter(Mandatory = $true)][string]$RequestFile,
    [string]$ChunkFile = '',
    [string]$AppliedFile = '',
    [switch]$Guard
)

# Feeds one legitimate sample of each datagram shape to a product DLL's real
# IsCompletePacket and prints the verdicts.  It runs as its own process because
# two builds of the same assembly identity cannot both be loaded in one
# AppDomain: an in-process probe would silently measure the first DLL twice.
$ErrorActionPreference = 'Stop'
$game = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$resolve = {
    param($sender, $eventArgs)
    $name = (New-Object Reflection.AssemblyName($eventArgs.Name)).Name + '.dll'
    foreach ($dir in @((Join-Path $game 'EtG_Data\Managed'), (Join-Path $game 'BepInEx\core'))) {
        $candidate = Join-Path $dir $name
        if (Test-Path -LiteralPath $candidate) { return [Reflection.Assembly]::LoadFrom($candidate) }
    }
    return $null
}
[AppDomain]::CurrentDomain.add_AssemblyResolve($resolve)
try {
    $path = (Resolve-Path -LiteralPath $Dll).Path
    $assembly = [Reflection.Assembly]::LoadFrom($path)
    $plugin = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    $protocolType = $assembly.GetType('EtgMultiplayer.WireProtocol')
    $revision = [int]$protocolType.GetField('Revision').GetRawConstantValue()
    $complete = $plugin.GetMethod('IsCompletePacket', [Reflection.BindingFlags]'Static,NonPublic', $null, [type[]]@([byte[]]), $null)
    $ops = [IO.File]::ReadAllBytes($OpsFile)
    $request = [IO.File]::ReadAllBytes($RequestFile)
    $opsOk = $false
    $requestOk = $false
    $chunkOk = 'n/a'
    $appliedOk = 'n/a'
    try { $opsOk = [bool]$complete.Invoke($null, (, ([byte[]]$ops))) } catch { }
    try { $requestOk = [bool]$complete.Invoke($null, (, ([byte[]]$request))) } catch { }
    if ($ChunkFile) {
        $chunk = [IO.File]::ReadAllBytes($ChunkFile)
        $value = $false
        try { $value = [bool]$complete.Invoke($null, (, ([byte[]]$chunk))) } catch { }
        $chunkOk = $value
    }
    if ($AppliedFile) {
        $applied = [IO.File]::ReadAllBytes($AppliedFile)
        $value = $false
        try { $value = [bool]$complete.Invoke($null, (, ([byte[]]$applied))) } catch { }
        $appliedOk = $value
    }
    Write-Output ('sha256=' + (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash)
    $recovery = -1
    try {
        $stateType = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
        $recovery = [int]$stateType.GetField('RecoveryFormat', [Reflection.BindingFlags]'Static,NonPublic').GetRawConstantValue()
    } catch { $recovery = -1 }
    Write-Output ('protocol=' + $revision)
    Write-Output ('recovery=' + $recovery)
    Write-Output ('opsAccepted=' + $opsOk)
    Write-Output ('requestAccepted=' + $requestOk)
    Write-Output ('chunkAccepted=' + $chunkOk)
    Write-Output ('appliedAccepted=' + $appliedOk)

    if ($Guard) {
        # Layer guard, emitted from this child process: loading the product next
        # to the contract assembly in one process resolved the wrong types the
        # first time this ran (the plugin type came back null while WireProtocol,
        # which the contract assembly also declares, resolved).
        $isWorld = $plugin.GetMethod('IsWorldPayload', [Reflection.BindingFlags]'Static,NonPublic')
        $scopeOf = $protocolType.GetMethod('ScopeOf', [Reflection.BindingFlags]'Static,Public')
        if ($isWorld -eq $null) { Write-Output 'guard=load-error|IsWorldPayload|method not found' }
        if ($scopeOf -eq $null) { Write-Output 'guard=load-error|ScopeOf|method not found' }
        if ($isWorld -ne $null) {
            foreach ($type in @(0x15, 0x16, 0x17, 0x48, 0x49, 0x4C, 0x4D, 0x4E, 0x4F, 0x86)) {
                $name = '0x' + $type.ToString('X2')
                $value = $false
                try { $value = [bool]$isWorld.Invoke($null, @([byte]$type)) } catch { $value = $false }
                Write-Output ('guard=whitelist|IsWorldPayload(' + $name + ')|' + $value)
            }
        }
        if ($scopeOf -ne $null) {
            $reference = -1
            try { $reference = [int]$scopeOf.Invoke($null, @([byte]0x40)) } catch { $reference = -1 }
            foreach ($type in @(0x11, 0x15, 0x17, 0x48, 0x49, 0x4C, 0x4D, 0x4E, 0x4F)) {
                $name = '0x' + $type.ToString('X2')
                $value = -1
                try { $value = [int]$scopeOf.Invoke($null, @([byte]$type)) } catch { $value = -1 }
                Write-Output ('guard=registry|ScopeOf(' + $name + ') == coin spawn (' + $reference + ')|' + ($value -eq $reference))
            }
        }
        foreach ($field in @('goopDefinitions', 'goopJournal', 'goopResendQueue', 'appliedGoopOpIds',
                'goopBaselineRequestsUnserved')) {
            Write-Output ('guard=state|field ' + $field + '|' + [bool]$plugin.GetField($field, [Reflection.BindingFlags]'NonPublic,Instance'))
        }
        foreach ($method in @('HandleGoopOps', 'HandleGoopRequest', 'HandleGoopDefinitions', 'TickGoop',
                'TickGoopRequest', 'TickGoopResend', 'ClearGoopState', 'ApplyGoopOp')) {
            Write-Output ('guard=handler|method ' + $method + '|' + [bool]$plugin.GetMethod($method, [Reflection.BindingFlags]'NonPublic,Instance'))
        }
        Write-Output 'guard=live|capture/dispatch/native apply|covered by the four-player T06/T08 goop runs (goop-*.tsv)'
    }
} finally {
    [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolve)
}
