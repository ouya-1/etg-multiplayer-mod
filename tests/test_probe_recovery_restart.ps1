$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$run = Join-Path $PSScriptRoot ('..\build\probe-restart-contract-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
foreach ($name in @('test_probe_recovery_restart.ps1','ProbeRecoveryRestart.ps1','run_real_play_probe.ps1',
    'RealPlayRecoveryRestart.cs','RecoveryRestartObserverHarness.cs')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $run $name)
}
Copy-Item -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerTransport.cs') -Destination $run
. (Join-Path $run 'ProbeRecoveryRestart.ps1')
$cases = [Collections.Generic.List[object]]::new()
function Case {
    param([string]$CaseId, [scriptblock]$Body, [bool]$Reject = $false)
    $errorText = $null
    try { & $Body } catch { $errorText = $_.Exception.Message }
    $pass = if ($Reject) { $errorText -match '^(RECOVERY_RESTART_|RESTART_)' } else { $null -eq $errorText }
    $cases.Add([ordered]@{name=$CaseId; passed=$pass; rejected=$Reject; error=$errorText})
    Write-Output "$(if ($pass) {'PASS'} else {'FAIL'}) $CaseId"
}
function Require { param([bool]$Value, [string]$Message); if (-not $Value) { throw $Message } }
function Fresh {
    return $script:valid | ConvertTo-Json -Depth 10 | ConvertFrom-Json
}
function Validate {
    param($Value)
    Assert-ProbeRecoveryRestartEvidence -HostEvidence $Value.host -ClientEvidence $Value.client `
        -Before $Value.before -Interruption $Value.interruption
}
$original = @('--doorstop-target','"C:\probe\B\BepInEx\core\BepInEx.Preloader.dll"',
    '-logFile','"C:\probe\B\player.log"','-etgm-listen','18178',
    '-etgm-client-id','00000000-0000-0000-0000-000000000002',
    '-etgm-recovery-dir','"C:\probe\recovery\B"','-etgm-connect','127.0.0.1:18177',
    '-etgm-real-role','B','-etgm-recovery-restart','true')
Case 'new-process-arguments-preserve-identity-and-durable-path' {
    $value = @(Get-ProbeRecoveryRestartArguments -Original $original -Runtime 'C:\probe\B-restarted')
    Require ($value -notcontains '-etgm-connect') 'Auto-connect remains'
    foreach ($key in @('-etgm-client-id','-etgm-recovery-dir','-etgm-real-role','-etgm-recovery-restart')) {
        Require ($value[[Array]::IndexOf($value,$key)+1] -ceq $original[[Array]::IndexOf($original,$key)+1]) "Changed $key"
    }
    Require ($value[[Array]::IndexOf($value,'-etgm-listen')+1] -ceq '18181') 'Endpoint did not change'
    Require ($value[[Array]::IndexOf($value,'--doorstop-target')+1] -ceq '"C:\probe\B-restarted\BepInEx\core\BepInEx.Preloader.dll"') 'Wrong runtime'
    Require ($value[[Array]::IndexOf($value,'-logFile')+1] -ceq '"C:\probe\B-restarted\player.log"') 'Old log overwritten'
    Require ($value[[Array]::IndexOf($value,'-etgm-recovery-restarted')+1] -ceq 'true') 'Restart mode missing'
}
foreach ($name in @('--doorstop-target','-logFile','-etgm-listen','-etgm-client-id','-etgm-recovery-dir','-etgm-connect')) {
    Case "duplicate-$name" { Get-ProbeRecoveryRestartArguments -Original ($original + @($name,'duplicate')) -Runtime 'C:\probe\new' } $true
    Case "missing-$name" {
        $at = [Array]::IndexOf($original,$name)
        $value = for ($i=0; $i -lt $original.Count; $i++) { if ($i -ne $at -and $i -ne $at+1) { $original[$i] } }
        Get-ProbeRecoveryRestartArguments -Original $value -Runtime 'C:\probe\new'
    } $true
}
Case 'already-restarted' { Get-ProbeRecoveryRestartArguments -Original ($original + @('-etgm-recovery-restarted','true')) -Runtime 'C:\probe\new' } $true
Case 'host-not-a-client-restart' { Get-ProbeRecoveryRestartArguments -Original ($original + '-etgm-autohost') -Runtime 'C:\probe\new' } $true
$common = [ordered]@{status='PASS';scope='native-client-process-restart-same-floor';nativeUnityExecution=$true;
    participant='00000000000000000000000000000002';oldProcess='11111111111111111111111111111111';
    newProcess='22222222222222222222222222222222';oldPid=100;newPid=200;slot=1;floor=1;epoch=4;
    oldEndpoint='127.0.0.1:18178';newEndpoint='127.0.0.1:18181';journalRestores=0;inventoryRestores=0}
$hostEvidence = $common | ConvertTo-Json | ConvertFrom-Json
$hostEvidence | Add-Member role 'A'
$hostEvidence | Add-Member offlineObserved $true
$hostEvidence | Add-Member connectionSource 'peers'
$hostEvidence | Add-Member oldConnectionHandle 2
$hostEvidence | Add-Member newConnectionHandle 3
$hostEvidence | Add-Member connectionContentVerified $true
$hostEvidence | Add-Member connectionRecoveryRequired $false
$hostEvidence | Add-Member connectionHostResumeRequired $false
$hostEvidence | Add-Member connectionLastRx 0.15
$hostEvidence | Add-Member connectionTimeout 8
$clientEvidence = $common | ConvertTo-Json | ConvertFrom-Json
$clientEvidence | Add-Member role 'B'
foreach ($name in @('journalLoaded','nativeMenuClicked','inventoryPreserved','playable','receiptsRetired')) {
    $clientEvidence | Add-Member $name $true
}
$clientEvidence.oldEndpoint='18178'; $clientEvidence.newEndpoint='18181'
$clientEvidence.journalRestores=1; $clientEvidence.inventoryRestores=1
$script:valid = [ordered]@{host=$hostEvidence;client=$clientEvidence;
    before=[ordered]@{status='READY';role='B';scope=$common.scope;pid=100;slot=1;floor=1;epoch=4;
        participant=$common.participant;process=$common.oldProcess;endpoint='18178'};
    interruption=[ordered]@{status='OWNED_PROCESS_TERMINATED';pid=100;exitCode=-1;journalSha256=('A'*64)}}
Case 'matched-native-process-restart-receipts' { Validate (Fresh) }
foreach ($role in @('host','client')) {
    foreach ($name in @('status','role','scope','participant','oldProcess','newProcess','oldPid','newPid','slot','floor','epoch','nativeUnityExecution')) {
        Case "$role-missing-$name" { $value=Fresh; $value.$role.PSObject.Properties.Remove($name); Validate $value } $true
    }
    Case "$role-not-new-process" { $value=Fresh; $value.$role.newProcess=$value.$role.oldProcess; Validate $value } $true
    Case "$role-not-new-pid" { $value=Fresh; $value.$role.newPid=$value.$role.oldPid; Validate $value } $true
    Case "$role-not-new-endpoint" { $value=Fresh; $value.$role.newEndpoint=$value.$role.oldEndpoint; Validate $value } $true
}
foreach ($name in @('journalLoaded','nativeMenuClicked','inventoryPreserved','playable','receiptsRetired')) {
    Case "client-false-$name" { $value=Fresh; $value.client.$name=$false; Validate $value } $true
    Case "client-string-$name" { $value=Fresh; $value.client.$name='true'; Validate $value } $true
}
Case 'host-did-not-observe-offline' { $value=Fresh; $value.host.offlineObserved=$false; Validate $value } $true
Case 'wrong-owned-process' { $value=Fresh; $value.interruption.pid=999; Validate $value } $true
Case 'natural-exit-not-interruption' { $value=Fresh; $value.interruption.exitCode=0; Validate $value } $true
Case 'crash-not-interruption' { $value=Fresh; $value.interruption.exitCode=-1073741819; Validate $value } $true
Case 'intent-not-termination' { $value=Fresh; $value.interruption.status='OWNED_TERMINATION_REQUESTED'; Validate $value } $true
Case 'missing-durable-journal-hash' { $value=Fresh; $value.interruption.journalSha256=''; Validate $value } $true
Case 'multiple-inventory-restores' { $value=Fresh; $value.client.inventoryRestores=2; Validate $value } $true
Case 'no-journal-restore' { $value=Fresh; $value.client.journalRestores=0; Validate $value } $true
Case 'host-client-process-disagree' { $value=Fresh; $value.host.newProcess='33333333333333333333333333333333'; Validate $value } $true
Case 'host-client-pid-disagree' { $value=Fresh; $value.host.newPid=300; Validate $value } $true
foreach ($name in @('connectionSource','oldConnectionHandle','newConnectionHandle','connectionContentVerified',
    'connectionRecoveryRequired','connectionHostResumeRequired','connectionLastRx','connectionTimeout')) {
    Case "host-missing-$name" { $value=Fresh; $value.host.PSObject.Properties.Remove($name); Validate $value } $true
}
foreach ($change in @(
    @('connectionSource','remotePlayers'), @('oldConnectionHandle',0), @('newConnectionHandle',0),
    @('newConnectionHandle',2), @('newConnectionHandle','3'), @('newConnectionHandle',3.5),
    @('connectionContentVerified',$false), @('connectionContentVerified','true'),
    @('connectionRecoveryRequired',$true), @('connectionRecoveryRequired','false'),
    @('connectionHostResumeRequired',$true), @('connectionHostResumeRequired','false'),
    @('connectionLastRx',8), @('connectionLastRx',-1), @('connectionLastRx',[double]::NaN),
    @('connectionLastRx',[double]::PositiveInfinity), @('connectionLastRx','0.1'), @('connectionLastRx',$false),
    @('connectionTimeout',9), @('connectionTimeout','8'), @('connectionTimeout',$true),
    @('oldEndpoint','127.0.0.1:18179'), @('newEndpoint','127.0.0.1:18182'),
    @('newEndpoint','192.0.2.1:18181')
)) {
    Case "host-invalid-$($change[0])-$($change[1])" {
        $value=Fresh; $value.host.($change[0])=$change[1]; Validate $value
    } $true
}
Case 'before-endpoint-does-not-match-original-client' { $value=Fresh; $value.before.endpoint='18179'; Validate $value } $true
Case 'client-old-endpoint-does-not-match-before' { $value=Fresh; $value.client.oldEndpoint='18179'; Validate $value } $true
$roslyn = Join-Path $PSScriptRoot '..\tools\sync_audit\bin\Debug\net8.0'
foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
    Add-Type -Path (Join-Path $roslyn "$name.dll")
}
function Test-RestartStorageReaders {
    param([string]$Source)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Source).GetRoot()
    foreach ($name in @('OpenRecoveryRestartMenu','RecoveryRestartChecks')) {
        $methods = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
                $_.Identifier.ValueText -ceq $name
        })
        if ($methods.Count -ne 1) { return $false }
        $calls = @($methods[0].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]
        })
        if (@($calls | Where-Object { $_.Expression.ToString() -ceq 'File.ReadAllBytes' }).Count) { return $false }
        $readers = @($calls | Where-Object {
            $_.Expression.ToString() -ceq 'Call' -and $_.ArgumentList.Arguments.Count -eq 3 -and
                $_.ArgumentList.Arguments[0].Expression.ToString() -ceq '"ReadRecoveryFile"' -and
                $_.ArgumentList.Arguments[2].Expression.ToString() -ceq '(byte)2'
        })
        if ($readers.Count -ne 1) { return $false }
    }
    return $true
}
$restartSource = [IO.File]::ReadAllText((Join-Path $run 'RealPlayRecoveryRestart.cs'))
Case 'both-journal-comparisons-use-the-product-storage-reader' {
    Require (Test-RestartStorageReaders $restartSource) 'RESTART_STORAGE_READER_MISSING'
}
Case 'raw-file-comparison-is-not-a-payload-comparison' {
    Require (Test-RestartStorageReaders $restartSource.Replace('"ReadRecoveryFile"', '"ReadAllBytes"')) 'RESTART_STORAGE_READER_MISSING'
} $true
Case 'wrong-journal-kind-is-rejected' {
    Require (Test-RestartStorageReaders $restartSource.Replace('(byte)2', '(byte)1')) 'RESTART_STORAGE_READER_MISSING'
} $true
function Test-RestartConnectionReaders {
    param([string]$Source)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Source).GetRoot()
    $method = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'RecoveryRestartChecks'
    })
    if ($method.Count -ne 1) { return $false }
    $calls = @($method[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
            $_.Expression.ToString() -in @('RecoveryRestartConnection','RecoveryRestartConnectionExpired')
    })
    if ($calls.Count -ne 4 -or @($calls | Where-Object {
        $_.Expression.ToString() -ceq 'RecoveryRestartConnection'
    }).Count -ne 3) { return $false }
    foreach ($call in $calls) {
        if ($call.ArgumentList.Arguments[0].Expression.ToString() -cne 'Field<IDictionary>("peers")' -or
            $call.ArgumentList.Arguments[1].Expression.ToString() -cne 'Field<IDictionary>("participants")') { return $false }
    }
    $assignments = @($method[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and
            $_.Left.ToString() -ceq 'newProcess' -and
            $_.Right.ToString() -ceq 'Member<Guid>(newPeer, "processIdentity").ToString("N")'
    })
    return $assignments.Count -eq 1
}
Case 'native-probe-uses-current-physical-connection-for-all-observations' {
    Require (Test-RestartConnectionReaders $restartSource) 'RESTART_CONNECTION_READER_INVALID'
}
Case 'display-dictionary-regression-is-rejected' {
    Require (Test-RestartConnectionReaders $restartSource.Replace('Field<IDictionary>("peers")',
        'Field<IDictionary>("remotePlayers")')) 'RESTART_CONNECTION_READER_INVALID'
} $true
Case 'host-echo-of-client-process-is-rejected' {
    Require (Test-RestartConnectionReaders $restartSource.Replace('Member<Guid>(newPeer, "processIdentity").ToString("N")',
        'client.newProcess')) 'RESTART_CONNECTION_READER_INVALID'
} $true

$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($restartSource).GetRoot()
$observer = @($root.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -in @('RecoveryRestartConnection','RecoveryRestartConnectionExpired')
})
if ($observer.Count -ne 2) { throw 'RESTART_OBSERVER_PROJECTION_INVALID' }
$methods = ($observer | ForEach-Object { $_.ToFullString() }) -join "`n"
$transport = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $run 'EtgMultiplayerTransport.cs'))).GetRoot()
$handles = @($transport.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'PeerHandle'
})
if ($handles.Count -ne 1) { throw 'RESTART_HANDLE_PROJECTION_INVALID' }
$harness = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $run 'RecoveryRestartObserverHarness.cs'))).GetRoot()
$headers = ($harness.Usings | ForEach-Object { $_.ToFullString() }) -join "`n"
$body = ($harness.Members | ForEach-Object { $_.ToFullString() }) -join "`n"
$mutants = @(
    @('process','Member<Guid>(connection, "processIdentity") != process'),
    @('participant','Member<Guid>(connection, "participantId") != participant'),
    @('slot','Member<int>(connection, "assignedSlot") != slot'),
    @('content','!Member<bool>(connection, "contentVerified")'),
    @('recovery','Member<bool>(connection, "recoveryRequired")'),
    @('host-resume','Member<bool>(connection, "hostResumeRequired")'),
    @('floor','(floor > 0 && Member<int>(connection, "loadedFloor") != floor)'),
    @('same-object','!ReferenceEquals(connections[handle], connection)'),
    @('endpoint','!string.Equals(handle.ToString(), endpoint, StringComparison.Ordinal)'),
    @('freshness','!(age >= 0f && age < timeout)'),
    @('expiry-retained','!ReferenceEquals(retained[participant], original)'),
    @('expiry-process','Member<Guid>(original, "processIdentity") != process'),
    @('expiry-age','!(Member<float>(original, "lastRx") >= timeout)'),
    @('expiry-slot','Member<int>(entry.Value, "assignedSlot") == slot')
)
$compilation = $headers + "`nnamespace EtgMultiplayer {`n" + $handles[0].ToFullString() + "`n}`n"
$compilation += "public static partial class RecoveryRestartObserverHarness {`n$methods`n}`n$body"
for ($i=0; $i -lt $mutants.Count; $i++) {
    $mutantMethods = $methods.Replace($mutants[$i][1], 'false')
    if ($mutantMethods -ceq $methods) { throw "RESTART_MUTATION_NOT_APPLIED $($mutants[$i][0])" }
    $compilation += ("`npublic static partial class RecoveryRestartObserverHarness {`n$mutantMethods`n}`n$body").
        Replace('RecoveryRestartObserverHarness', "RecoveryRestartObserverMutant$i")
}
$compiled = @(Add-Type -TypeDefinition $compilation -PassThru -IgnoreWarnings -WarningAction SilentlyContinue)
foreach ($line in [RecoveryRestartObserverHarness]::Run()) {
    Case "observer-$($line.Substring(5))" { Require ($line.StartsWith('PASS ')) "RESTART_OBSERVER_FAILURE $line" }
}
$mutations = [Collections.Generic.List[object]]::new()
for ($i=0; $i -lt $mutants.Count; $i++) {
    $type = $compiled | Where-Object Name -ceq "RecoveryRestartObserverMutant$i"
    $rows = @($type.GetMethod('Run').Invoke($null, @()))
    $kills = @($rows | Where-Object { $_.StartsWith('FAIL ') })
    $mutations.Add([ordered]@{name=$mutants[$i][0];compiled=$true;killed=($kills.Count -gt 0);counterexamples=$kills})
    Case "compiled-observer-mutant-$($mutants[$i][0])" {
        Require ($kills.Count -gt 0) "RESTART_OBSERVER_MUTANT_SURVIVED $($mutants[$i][0])"
    }
}
$failed = @($cases | Where-Object { -not $_.passed })
$inputs = @(Get-ChildItem -LiteralPath $run -File | ForEach-Object {
    [ordered]@{path=$_.Name;bytes=$_.Length;sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}
})
[ordered]@{status=$(if ($failed.Count) {'FAIL'} else {'PASS_OFFLINE_RESTART_CONTRACT'});checks=$cases.Count;
    failures=$failed.Count;nativeUnityExecution=$false;inputs=$inputs;cases=@($cases);mutations=@($mutations)} |
    ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8NoBOM
if ($failed.Count) { throw "Recovery restart contract failed: $($failed.Count)" }
Write-Output "PASS checks=$($cases.Count) $run"
