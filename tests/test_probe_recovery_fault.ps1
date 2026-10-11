param([string]$OutputRoot, [string[]]$NativeRuns = @())
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputRoot) { $OutputRoot = Join-Path $project 'build' }
$out = Join-Path $OutputRoot ('probe-fault-contract-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $out 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
function Identity([string]$Path) {
    $item = Get-Item -LiteralPath $Path
    [ordered]@{ path=$item.FullName; size=$item.Length; sha256=(Get-FileHash -LiteralPath $Path).Hash }
}
$manifest = foreach ($name in @('test_probe_recovery_fault.ps1','ProbeRecoveryFault.ps1',
    'RealPlayRecoveryFault.cs','RecoveryFaultObserverHarness.cs','RealPlayProbe.cs','run_real_play_probe.ps1')) {
    $source = Join-Path $PSScriptRoot $name
    $copy = Join-Path $inputs $name
    Copy-Item -LiteralPath $source -Destination $copy
    [ordered]@{ source=(Identity $source); snapshot=(Identity $copy) }
}
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
. (Join-Path $inputs 'ProbeRecoveryFault.ps1')
$checks = [Collections.Generic.List[object]]::new()
$modes = @('HealthCallback','InventoryAfterDestroy','InputRelease','Persistence')
$numbers = @('pid','playerId','slot','floor','epoch','faultsInjected','inventoryCalls','completionCalls',
    'healthCallbacks','journalCommits','hostNonces','duplicateChecks','writesDuringFailure','writesAfterRetry')
$flags = @('nativeUnityExecution','controlledSetup','samePlayer','secondFloorBeforeFault',
    'boundaryReached','nativeMutationObserved','managedStable','immediateInputProtected','immediateDamageProtected',
    'receiptFailed','journalRetained','inventoryQuarantined','recoveryRequired','recoveryApplied','duplicateInert',
    'saveErrorObserved','durableUnchangedOnFailure','cacheUnchangedOnFailure','retryPersisted','playable')
function New-Receipt([string]$Role, [string]$Mode) {
    $r = [ordered]@{
        status='PASS'; role=$Role; scope='controlled-native-failure-after-floor-continuation'; fault=$Mode
        outcome=''; boundary=''; error=''; recoveryError=''
        participant=$(if ($Role -ceq 'A') {'00000000000000000000000000000001'} else {'00000000000000000000000000000002'})
        process=$(if ($Role -ceq 'A') {'aaaaaaaabbbbccccddddeeeeeeeeeeee'} else {'11111111222233334444555555555555'})
        nonce=$(if ($Mode -ceq 'InventoryAfterDestroy') {''} else {'1234567890abcdef1234567890abcdef'})
        durableBeforeSha256=''; durableAfterSha256=''
    }
    foreach ($field in $flags) { $r[$field] = $false }
    foreach ($field in $numbers) { $r[$field] = 0 }
    foreach ($field in @('nativeUnityExecution','controlledSetup','samePlayer','secondFloorBeforeFault')) { $r[$field]=$true }
    $r.pid = if ($Role -ceq 'A') { 100 } else { 101 }
    $r.playerId=-50; $r.slot=if ($Role -ceq 'A') {0} else {1}; $r.floor=2; $r.epoch=7
    if ($Role -ceq 'A') {
        $r.hostNonces = if ($Mode -ceq 'InventoryAfterDestroy') {0} else {1}
        return [pscustomobject]$r
    }
    $r.boundaryReached=$true; $r.duplicateInert=$true; $r.faultsInjected=1
    $r.inventoryCalls=1; $r.duplicateChecks=3; $r.durableBeforeSha256='A' * 64
    if ($Mode -ceq 'Persistence') {
        $r.boundary='WriteRecoveryFile-exclusive-native-file-lock'; $r.outcome='playable-save-error-retry'
        $r.recoveryError='Cannot save client state: locked'; $r.durableAfterSha256='B' * 64
        $r.completionCalls=1; $r.journalCommits=1; $r.writesAfterRetry=1; $r.recoveryApplied=$true
        foreach ($field in @('saveErrorObserved','durableUnchangedOnFailure','cacheUnchangedOnFailure','retryPersisted','playable')) {
            $r[$field]=$true
        }
    } else {
        $r.boundary = switch ($Mode) {
            'HealthCallback' { 'HealthHaver.OnHealthChanged-after-native-health-write' }
            'InventoryAfterDestroy' { 'GunInventory.DestroyAllGuns-postfix' }
            'InputRelease' { 'PlayerController.ClearInputOverride-postfix' }
        }
        $r.outcome='blocked-native-partial-failure'; $r.recoveryError='Recovery failed at native boundary.'
        foreach ($field in @('nativeMutationObserved','managedStable','receiptFailed','journalRetained',
            'recoveryRequired','immediateInputProtected','immediateDamageProtected')) { $r[$field]=$true }
        $r.inventoryQuarantined=$Mode -ceq 'InventoryAfterDestroy'
        $r.recoveryApplied=-not $r.inventoryQuarantined
        $r.journalCommits=if ($r.inventoryQuarantined) {0} else {1}
        $r.completionCalls=$r.journalCommits
        $r.healthCallbacks=if ($Mode -ceq 'HealthCallback') {1} else {0}
    }
    [pscustomobject]$r
}
function Test-Receipt([string]$Name, [string]$Role, [string]$Mode, [hashtable]$Changes,
    [string]$Remove = '', [bool]$Reject = $true) {
    $r = New-Receipt $Role $Mode
    foreach ($field in $Changes.Keys) { $r.$field = $Changes[$field] }
    if ($Remove) { $r.PSObject.Properties.Remove($Remove) }
    $rejected=$false; $reason=''
    try { Assert-ProbeRecoveryFaultEvidence -Evidence $r -Role $Role -Fault $Mode }
    catch { $rejected=$true; $reason=$_.Exception.Message }
    $checks.Add([pscustomobject]@{name=$Name; passed=($rejected -eq $Reject); rejected=$rejected; reason=$reason})
}
foreach ($mode in $modes) {
    foreach ($role in @('A','B')) {
        Test-Receipt "$mode-$role-valid" $role $mode @{} -Reject $false
        foreach ($field in $numbers) {
            $valid = (New-Receipt $role $mode).$field
            foreach ($bad in @([string]$valid,$true,1.25,[double]::NaN,[double]::PositiveInfinity)) {
                Test-Receipt "$mode-$role-$field-type-$bad" $role $mode @{$field=$bad}
            }
            Test-Receipt "$mode-$role-$field-missing" $role $mode @{} -Remove $field
        }
        foreach ($field in @('nativeUnityExecution','controlledSetup','samePlayer','secondFloorBeforeFault')) {
            Test-Receipt "$mode-$role-$field-false" $role $mode @{$field=$false}
            Test-Receipt "$mode-$role-$field-string" $role $mode @{$field='true'}
            Test-Receipt "$mode-$role-$field-missing" $role $mode @{} -Remove $field
        }
        foreach ($field in @('participant','process')) {
            Test-Receipt "$mode-$role-$field-empty" $role $mode @{$field=[guid]::Empty.ToString('N')}
            Test-Receipt "$mode-$role-$field-malformed" $role $mode @{$field='invalid'}
        }
        Test-Receipt "$mode-$role-status" $role $mode @{status='OBSERVED'}
        Test-Receipt "$mode-$role-scope" $role $mode @{scope='process-restart'}
        Test-Receipt "$mode-$role-error" $role $mode @{error='hook error'}
        Test-Receipt "$mode-$role-floor" $role $mode @{floor=1}
        Test-Receipt "$mode-$role-slot" $role $mode @{slot=2}
        Test-Receipt "$mode-$role-epoch-range" $role $mode @{epoch=4294967296}
        Test-Receipt "$mode-$role-pid-range" $role $mode @{pid=2147483648}
        Test-Receipt "$mode-$role-player-range" $role $mode @{playerId=-2147483649}
        Test-Receipt "$mode-$role-nonce" $role $mode @{nonce=$(if ($mode -ceq 'InventoryAfterDestroy') {'1234567890abcdef1234567890abcdef'} else {''})}
    }
    foreach ($field in @('boundaryReached','duplicateInert','playable','recoveryRequired','journalRetained',
        'receiptFailed','inventoryQuarantined')) {
        $valid = (New-Receipt 'B' $mode).$field
        Test-Receipt "$mode-B-$field-inverted" 'B' $mode @{$field=(-not $valid)}
        Test-Receipt "$mode-B-$field-type" 'B' $mode @{$field=[string]$valid}
    }
    Test-Receipt "$mode-B-count" 'B' $mode @{inventoryCalls=2}
    Test-Receipt "$mode-B-boundary" 'B' $mode @{boundary='skipped-native-original'}
    Test-Receipt "$mode-B-durable-hash" 'B' $mode @{durableBeforeSha256='bad'}
    if ($mode -ceq 'Persistence') {
        foreach ($field in @('saveErrorObserved','durableUnchangedOnFailure','cacheUnchangedOnFailure','retryPersisted')) {
            Test-Receipt "$mode-B-$field" 'B' $mode @{$field=$false}
        }
        Test-Receipt "$mode-B-retry-count" 'B' $mode @{writesAfterRetry=2}
        Test-Receipt "$mode-B-old-durable" 'B' $mode @{durableAfterSha256=('A' * 64)}
    } else {
        foreach ($field in @('nativeMutationObserved','managedStable','immediateInputProtected','immediateDamageProtected','recoveryApplied')) {
            Test-Receipt "$mode-B-$field" 'B' $mode @{$field=(-not (New-Receipt 'B' $mode).$field)}
        }
    }
    foreach ($mutation in @('valid','epoch','floor','pid','process','process-case','participant','nonce','fault','role')) {
        $hostReceipt = New-Receipt A $mode
        $clientReceipt = New-Receipt B $mode
        switch ($mutation) {
            'epoch' { $clientReceipt.epoch++ }
            'floor' { $clientReceipt.floor++ }
            'pid' { $clientReceipt.pid=$hostReceipt.pid }
            'process' { $clientReceipt.process=$hostReceipt.process }
            'process-case' { $clientReceipt.process=$hostReceipt.process.ToUpperInvariant() }
            'participant' { $clientReceipt.participant=$hostReceipt.participant }
            'nonce' { $clientReceipt.nonce='ffffffffffffffffffffffffffffffff' }
            'fault' { $clientReceipt.fault='other' }
            'role' { $clientReceipt.role='A' }
        }
        $rejected=$false; $reason=''
        try { Assert-ProbeRecoveryFaultPair -HostEvidence $hostReceipt -ClientEvidence $clientReceipt -Fault $mode }
        catch { $rejected=$true; $reason=$_.Exception.Message }
        $checks.Add([pscustomobject]@{
            name="$mode-pair-$mutation"; passed=($rejected -eq ($mutation -cne 'valid')); rejected=$rejected; reason=$reason
        })
    }
}
$roslyn = Join-Path $project 'tools\sync_audit\bin\Debug\net8.0'
$parsers = foreach ($name in @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp')) {
    $path = Join-Path $roslyn "$name.dll"
    Add-Type -Path $path
    Identity $path
}
$probe = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayRecoveryFault.cs'))
function Test-FaultCacheSampling([string]$Source) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Source).GetRoot()
    $method = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'RecoveryFaultChecks'
    })
    if ($method.Count -ne 1) { return $false }
    $calls = @($method[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
            $_.Expression.ToString() -ceq 'Call'
    })
    $prepare = @($calls | Where-Object {
        $_.ArgumentList.Arguments[0].Expression.ToString() -ceq '"PrepareClientRecovery"'
    })
    $tick = @($calls | Where-Object {
        $_.ArgumentList.Arguments[0].Expression.ToString() -ceq '"TickClientRecovery"'
    } | Sort-Object { $_.Span.Start })
    $cache = @($method[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and
            $_.Identifier.ValueText -ceq 'cache' -and
            $_.Initializer.Value.ToString() -ceq 'Field<byte[]>("lastClientJournalBytes")'
    })
    $capture = @($method[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and
            $_.Left.ToString() -ceq 'recoveryFaultCacheBefore' -and
            $_.Right.ToString() -ceq 'cache == null ? null : (byte[])cache.Clone()'
    })
    return $prepare.Count -eq 1 -and $tick.Count -gt 0 -and $cache.Count -eq 1 -and
        $capture.Count -eq 1 -and $cache[0].Span.Start -gt $prepare[0].Span.Start -and
        $capture[0].Span.Start -gt $cache[0].Span.Start -and
        $capture[0].Span.Start -lt $tick[0].Span.Start
}
$checks.Add([pscustomobject]@{
    name='cache-sampled-after-preparation-before-write'; passed=(Test-FaultCacheSampling $probe)
    rejected=$false; reason='Prepared recovery invalidates the pre-recovery cache.'
})
$early = $probe.Replace('Call("PrepareClientRecovery", Field<object>("manualPeer"));',
    '').Replace('byte[] cache = Field<byte[]>("lastClientJournalBytes");',
    'byte[] cache = Field<byte[]>("lastClientJournalBytes"); Call("PrepareClientRecovery", Field<object>("manualPeer"));')
$checks.Add([pscustomobject]@{
    name='pre-preparation-cache-regression-rejected'; passed=(-not (Test-FaultCacheSampling $early))
    rejected=$true; reason=''
})
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($probe).GetRoot()
$compare = @($root.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'RecoveryFaultBytesSame'
})
if ($compare.Count -ne 1) { throw 'RECOVERY_FAULT_COMPARATOR_PROJECTION_INVALID' }
$harness = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $inputs 'RecoveryFaultObserverHarness.cs'))).GetRoot()
$headers = ($harness.Usings | ForEach-Object { $_.ToFullString() }) -join "`n"
$body = ($harness.Members | ForEach-Object { $_.ToFullString() }) -join "`n"
$comparison = $compare[0].ToFullString()
$compiled = $headers + "`npublic static partial class RecoveryFaultObserverHarness {`n$comparison`n}`n$body"
Add-Type -TypeDefinition $compiled -IgnoreWarnings -WarningAction SilentlyContinue
foreach ($row in [RecoveryFaultObserverHarness]::Run()) {
    $checks.Add([pscustomobject]@{
        name="cache-comparison-$($row.Substring(5))"; passed=$row.StartsWith('PASS ')
        rejected=$false; reason=$(if ($row.StartsWith('FAIL ')) {$row} else {''})
    })
}
$native = foreach ($run in $NativeRuns) {
    $run = (Resolve-Path -LiteralPath $run).Path
    $resultPath = Join-Path $run 'result.json'
    $result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
    $byRole = @{}
    $receipts = foreach ($role in @('A','B')) {
        $path = Join-Path $run "$role\recovery-fault.json"
        $receipt = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
        $byRole[$role] = $receipt
        Assert-ProbeRecoveryFaultEvidence -Evidence $receipt -Role $role -Fault $result.recoveryFault
        Identity $path
    }
    if ($result.status -cne 'PASS' -or $result.failure) { throw "Native evidence remains failed: $run" }
    Assert-ProbeRecoveryFaultPair -HostEvidence $byRole.A -ClientEvidence $byRole.B -Fault $result.recoveryFault
    foreach ($when in @('before','after')) {
        if ($when -ceq 'after' -and $result.recoveryFault -cne 'Persistence') { continue }
        $hash = (Get-FileHash -LiteralPath (Join-Path $run "B\recovery-fault-durable-$when.bin")).Hash
        if ($hash -cne $byRole.B.("durable" + $when + "Sha256")) { throw 'RECOVERY_FAULT_DURABLE_MISMATCH' }
    }
    [ordered]@{ result=(Identity $resultPath); receipts=@($receipts) }
}
$failures = @($checks | Where-Object { -not $_.passed })
[ordered]@{
    status=$(if ($failures.Count) {'COUNTEREXAMPLES'} else {'PASS_OFFLINE_RECEIPT_CONTRACT'})
    nativeUnityExecution=$false; checks=$checks.Count; failures=$failures.Count
    inputManifest=(Identity (Join-Path $out 'inputs.json')); results=@($checks); revalidatedNativeRuns=@($native)
    parsers=@($parsers)
} | ConvertTo-Json -Depth 9 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
$failures | Select-Object name,reason | Format-Table -AutoSize | Out-String | Write-Output
Write-Output "RECOVERY-FAULT-CONTRACT checks=$($checks.Count) failures=$($failures.Count) out=$out"
if ($failures.Count) { exit 1 }
