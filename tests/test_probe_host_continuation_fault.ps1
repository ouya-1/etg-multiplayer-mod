param([string]$OutputRoot, [string[]]$NativeRuns = @())
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputRoot) { $OutputRoot = Join-Path $project 'build' }
$out = Join-Path $OutputRoot ('probe-host-fault-contract-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $out 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
function Identity([string]$Path) {
    $item = Get-Item -LiteralPath $Path
    [ordered]@{ path=$item.FullName; size=$item.Length; sha256=(Get-FileHash -LiteralPath $Path).Hash }
}
$manifest = foreach ($name in @('test_probe_host_continuation_fault.ps1','ProbeHostContinuationFault.ps1',
    'RealPlayHostContinuationFault.cs','RealPlayProbe.cs','run_real_play_probe.ps1')) {
    $source = Join-Path $PSScriptRoot $name
    $copy = Join-Path $inputs $name
    Copy-Item -LiteralPath $source -Destination $copy
    [ordered]@{ source=(Identity $source); snapshot=(Identity $copy) }
}
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
. (Join-Path $inputs 'ProbeHostContinuationFault.ps1')
$checks = [Collections.Generic.List[object]]::new()
$numbers = @('pid','playerId','slot','floor','epoch','inventoryCallsAtFailure','inventoryCalls','contextCalls','duplicateChecks','restores')
$flags = @('nativeUnityExecution','controlledSetup','samePlayer','secondFloorBeforeFault','checkpointFromDisk',
    'nativeBoundaryReached','nativeInventoryChanged','immediateInputProtected','immediateDamageProtected',
    'receiptFailed','checkpointRetained','pending','prepared','duplicateInert','durableUnchanged')
function New-Receipt([string]$Role) {
    $r = [ordered]@{
        status='PASS'; role=$Role; scope='controlled-native-host-checkpoint-failure-after-floor-continuation'
        boundary='ApplyCheckpointNativeContext-postfix'
        participant=$(if ($Role -ceq 'A') {'00000000000000000000000000000001'} else {'00000000000000000000000000000002'})
        process=$(if ($Role -ceq 'A') {'aaaaaaaabbbbccccddddeeeeeeeeeeee'} else {'11111111222233334444555555555555'})
        checkpoint=''; checkpointSha256=''; recoveryError=''
    }
    foreach ($field in $flags) {
        $r[$field] = $field -in @('nativeUnityExecution','controlledSetup','samePlayer','secondFloorBeforeFault') -or
            ($Role -ceq 'A' -and $field -cne 'prepared')
    }
    foreach ($field in $numbers) { $r[$field] = 0 }
    $r.pid=if ($Role -ceq 'A') { 100 } else { 101 }
    $r.playerId=-50; $r.slot=if ($Role -ceq 'A') {0} else {1}; $r.floor=2; $r.epoch=7
    if ($Role -ceq 'A') {
        $r.inventoryCallsAtFailure=1; $r.inventoryCalls=1; $r.contextCalls=1; $r.duplicateChecks=3
        $r.checkpoint='1234567890abcdef1234567890abcdef'; $r.checkpointSha256='A' * 64
        $r.recoveryError='Host inventory restore failed: ETGM_PROBE_EXPECTED_HOST_NATIVE_CONTEXT'
    }
    [pscustomobject]$r
}
function Test-Receipt([string]$Name, [string]$Role, [hashtable]$Changes,
    [string]$Remove='', [bool]$Reject=$true) {
    $r = New-Receipt $Role
    foreach ($field in $Changes.Keys) { $r.$field = $Changes[$field] }
    if ($Remove) { $r.PSObject.Properties.Remove($Remove) }
    $rejected=$false; $reason=''
    try { Assert-ProbeHostContinuationFaultEvidence $r $Role }
    catch { $rejected=$true; $reason=$_.Exception.Message }
    $checks.Add([pscustomobject]@{name=$Name; passed=($rejected -eq $Reject); rejected=$rejected; reason=$reason})
}
foreach ($role in @('A','B')) {
    Test-Receipt "$role-valid" $role @{} -Reject $false
    foreach ($field in $flags) {
        $valid = (New-Receipt $role).$field
        Test-Receipt "$role-$field-inverted" $role @{$field=(-not $valid)}
        Test-Receipt "$role-$field-type" $role @{$field=[string]$valid}
        Test-Receipt "$role-$field-missing" $role @{} -Remove $field
    }
    foreach ($field in $numbers) {
        $valid = (New-Receipt $role).$field
        foreach ($bad in @([string]$valid,$true,1.25,[double]::NaN,[double]::PositiveInfinity)) {
            Test-Receipt "$role-$field-type-$bad" $role @{$field=$bad}
        }
        Test-Receipt "$role-$field-missing" $role @{} -Remove $field
    }
    foreach ($field in @('participant','process')) {
        foreach ($bad in @('invalid',[guid]::Empty.ToString('N'),((New-Receipt $role).$field + "`n"))) {
            Test-Receipt "$role-$field-invalid-$bad" $role @{$field=$bad}
        }
    }
    foreach ($field in @('status','role','scope','boundary')) {
        Test-Receipt "$role-$field-invalid" $role @{$field='wrong'}
    }
    foreach ($field in @('inventoryCallsAtFailure','inventoryCalls','contextCalls','duplicateChecks','restores','slot')) {
        Test-Receipt "$role-$field-count" $role @{$field=99}
    }
    Test-Receipt "$role-floor" $role @{floor=1}
    Test-Receipt "$role-epoch-range" $role @{epoch=4294967296}
    Test-Receipt "$role-pid-range" $role @{pid=2147483648}
    Test-Receipt "$role-player-range" $role @{playerId=-2147483649}
}
Test-Receipt 'A-checkpoint-id' A @{checkpoint=[guid]::Empty.ToString('N')}
Test-Receipt 'A-checkpoint-hash' A @{checkpointSha256='bad'}
Test-Receipt 'A-checkpoint-hash-newline' A @{checkpointSha256=(('A' * 64) + "`n")}
Test-Receipt 'A-checkpoint-id-newline' A @{checkpoint=('1234567890abcdef1234567890abcdef' + "`n")}
Test-Receipt 'A-wrong-error' A @{recoveryError='ready'}
foreach ($field in @('checkpoint','checkpointSha256','recoveryError')) {
    Test-Receipt "B-host-only-$field" B @{$field='unexpected'}
}
foreach ($mutation in @('valid','epoch','floor','pid','process','process-case','participant','role')) {
    $hostReceipt = New-Receipt A
    $clientReceipt = New-Receipt B
    switch ($mutation) {
        'epoch' { $clientReceipt.epoch++ }
        'floor' { $clientReceipt.floor++ }
        'pid' { $clientReceipt.pid=$hostReceipt.pid }
        'process' { $clientReceipt.process=$hostReceipt.process }
        'process-case' { $clientReceipt.process=$hostReceipt.process.ToUpperInvariant() }
        'participant' { $clientReceipt.participant=$hostReceipt.participant }
        'role' { $clientReceipt.role='A' }
    }
    $rejected=$false; $reason=''
    try { Assert-ProbeHostContinuationFaultPair $hostReceipt $clientReceipt }
    catch { $rejected=$true; $reason=$_.Exception.Message }
    $checks.Add([pscustomobject]@{name="pair-$mutation"; passed=($rejected -eq ($mutation -ne 'valid')); reason=$reason})
}
$native = foreach ($run in $NativeRuns) {
    $root = (Resolve-Path -LiteralPath $run).Path
    $resultPath = Join-Path $root 'result.json'
    $result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
    if ($result.status -cne 'PASS' -or $result.hostContinuationFault -ne $true -or $result.launched -ne 2) {
        throw "Native host-fault result is not PASS: $root"
    }
    $hostReceipt = Get-Content -LiteralPath (Join-Path $root 'A\host-continuation-fault.json') -Raw | ConvertFrom-Json
    $clientReceipt = Get-Content -LiteralPath (Join-Path $root 'B\host-continuation-fault.json') -Raw | ConvertFrom-Json
    Assert-ProbeHostContinuationFaultPair $hostReceipt $clientReceipt
    $checkpoint = Identity (Join-Path $root 'A\host-continuation-fault-checkpoint.bin')
    if ($checkpoint.sha256 -cne $hostReceipt.checkpointSha256) { throw 'Native checkpoint hash differs.' }
    [ordered]@{result=(Identity $resultPath); checkpoint=$checkpoint; receiptsRevalidated=$true; reranUnity=$false}
}
$failed = @($checks | Where-Object { -not $_.passed })
[ordered]@{
    status=$(if ($failed.Count) {'FAIL'} else {'PASS_OFFLINE_RECEIPT_CONTRACT'})
    nativeUnityExecution=$false; checks=$checks.Count; failures=$failed.Count
    cases=@($checks); nativeReceipts=@($native)
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
$failed | ForEach-Object { Write-Host ('COUNTEREXAMPLE ' + $_.name + ' ' + $_.reason) }
Write-Host "HOST_FAULT_CONTRACT checks=$($checks.Count) failures=$($failed.Count) out=$out"
if ($failed.Count) { throw 'Host continuation fault contract rejected; evidence retained.' }
