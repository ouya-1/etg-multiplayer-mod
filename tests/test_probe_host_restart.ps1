param([string]$OutputRoot, [string[]]$NativeRuns = @(), [string]$ProductPath)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputRoot) { $OutputRoot = Join-Path $project 'local\sync-implementation-20261009-084000' }
$out = Join-Path $OutputRoot ('probe-host-restart-contract-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$files = @('test_probe_host_restart.ps1','ProbeHostRestart.ps1','run_real_play_probe.ps1','RealPlayHostRestart.cs',
    'RealPlayProbe.cs','HostRestartObserverHarness.cs','HostRestartStaticObjectsHarness.cs')
$hashes = @()
foreach ($name in $files) {
    $source = Join-Path $PSScriptRoot $name
    $destination = Join-Path $inputs.FullName $name
    Copy-Item -LiteralPath $source -Destination $destination
    $hash = (Get-FileHash -LiteralPath $source).Hash
    if ($hash -cne (Get-FileHash -LiteralPath $destination).Hash) { throw 'Input freeze mismatch' }
    $hashes += [ordered]@{name=$name;source=$source;frozen=$destination;sha256=$hash}
}
. (Join-Path $inputs.FullName 'ProbeHostRestart.ps1')
$checks = [Collections.Generic.List[object]]::new()
function Check-Case([string]$Name, [bool]$Pass, [string]$Detail = '') {
    $checks.Add([ordered]@{name=$Name;pass=$Pass;detail=$Detail})
}
function Copy-Case($Value) { return $Value | ConvertTo-Json -Depth 12 | ConvertFrom-Json }
function Test-Case($Case) {
    Assert-ProbeHostRestartEvidence -HostEvidence $Case.host -ClientEvidence $Case.client `
        -HostBefore $Case.hostBefore -ClientBefore $Case.clientBefore -Offline $Case.offline -Interruption $Case.interruption
}
function Reject-Case([string]$Name, $Case) {
    $rejected = $false; $message = ''
    try { Test-Case $Case } catch { $rejected = $true; $message = $_.Exception.Message }
    Check-Case $Name $rejected $message
}
$hostId = 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa'
$clientId = 'bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb'
$oldProcess = '11111111111111111111111111111111'
$newProcess = '22222222222222222222222222222222'
$clientProcess = '33333333333333333333333333333333'
$oldWire = '44444444444444444444444444444444'
$newWire = '55555555555555555555555555555555'
$checkpoint = '66666666666666666666666666666666'
$hash = 'A' * 64
$inventory = '0:0:2|gun:89:350'
$hostBefore = [ordered]@{status='READY';role='A';scope='native-host-process-restart-preserved-client';
    participant=$hostId;process=$oldProcess;wire=$oldWire;inventory=$inventory;checkpoint=$checkpoint;
    checkpointPath='G:\owned\recovery\A\host.bin';pid=101;playerId=-11;slot=0;floor=2;connectionHandle=0;epoch=71;layout=72}
$clientBefore = [ordered]@{status='READY';role='B';scope='native-host-process-restart-preserved-client';
    participant=$clientId;process=$clientProcess;wire=$oldWire;inventory=$inventory;checkpoint=$null;
    checkpointPath=$null;pid=102;playerId=-12;slot=1;floor=2;connectionHandle=1;epoch=71;layout=72}
$offline = [ordered]@{status='OFFLINE';role='B';participant=$clientId;process=$clientProcess;wire=$oldWire;
    connectionSource='peers';endpoint='127.0.0.1:18177';oldConnectionAbsent=$true;sameNativePlayer=$true;
    inputProtected=$true;damageProtected=$true;pid=102;playerId=-12;oldConnectionHandle=1;slot=0;epoch=71;
    sinceLastRx=8.2;connectionTimeout=8}
$hostReceipt = [ordered]@{status='PASS';role='A';scope='native-host-process-restart-preserved-client';
    participant=$hostId;process=$newProcess;oldHostProcess=$oldProcess;newHostProcess=$newProcess;
    oldWire=$oldWire;newWire=$newWire;checkpoint=$checkpoint;checkpointSha256=$hash;inventory=$inventory;
    connectionSource='peers';endpoint='127.0.0.1:18178';nativeUnityExecution=$true;controlledFloorTransitions=$true;
    offlineObserved=$true;checkpointLoaded=$true;nativeMenuClicked=$true;sameNativeClient=$false;
    inventoryPreserved=$true;playable=$true;freshPhysicalConnection=$true;peerConfirmed=$true;
    continuationComplete=$true;nativeFloorReady=$true;pid=103;playerId=-13;oldHostPid=101;newHostPid=103;slot=0;
    restoredFloor=2;continuedFloor=3;inventoryRestores=1;playerRestores=1;continuationRestores=1;connectionHandle=1;
    oldEpoch=71;newEpoch=73;layout=72;connectionLastRx=0.1;connectionTimeout=8}
$client = Copy-Case $hostReceipt
$client.role='B'; $client.participant=$clientId; $client.process=$clientProcess
$client.pid=102; $client.playerId=-12; $client.slot=1; $client.endpoint='127.0.0.1:18177'
$client.checkpointLoaded=$false; $client.nativeMenuClicked=$false; $client.peerConfirmed=$false; $client.sameNativeClient=$true
$baseline = Copy-Case ([ordered]@{host=$hostReceipt;client=$client;hostBefore=$hostBefore;clientBefore=$clientBefore;offline=$offline;
    interruption=[ordered]@{status='OWNED_PROCESS_TERMINATED';pid=101;exitCode=-1;
        checkpointPath=$hostBefore.checkpointPath;checkpointSha256=$hash}})
try { Test-Case $baseline; Check-Case 'complete-native-receipt-shape' $true }
catch { Check-Case 'complete-native-receipt-shape' $false $_.Exception.Message }
foreach ($section in @('host','client','hostBefore','clientBefore','offline','interruption')) {
    foreach ($property in $baseline.$section.PSObject.Properties) {
        if ($null -eq $property.Value) { continue }
        $name = $property.Name
        if ($section -ceq 'hostBefore' -and $name -ceq 'connectionHandle') {
            $values = @($null,'0',$true,0.5,1)
        } elseif ($property.Value -is [bool]) { $values = @($null,1,'true',(-not $property.Value)) }
        elseif ($property.Value -is [string]) { $values = @($null,42,'',($property.Value + "`n")) }
        elseif ($name -in @('sinceLastRx','connectionLastRx')) {
            $values = @($null,[string]$property.Value,$true,-1,[double]::NaN,[double]::PositiveInfinity)
        } else { $values = @($null,[string]$property.Value,$true,($property.Value + 0.5),[double]::NaN,[double]::PositiveInfinity) }
        foreach ($value in $values) {
            $case = Copy-Case $baseline
            $case.$section.$name = $value
            Reject-Case "$section-$name-invalid-$($checks.Count)" $case
        }
    }
}
foreach ($change in @(
    @{section='host';name='continuedFloor';value=2}, @{section='client';name='restoredFloor';value=1},
    @{section='host';name='newHostPid';value=101}, @{section='client';name='pid';value=104},
    @{section='client';name='playerId';value=-99}, @{section='client';name='inventoryRestores';value=2},
    @{section='host';name='connectionLastRx';value=8}, @{section='offline';name='sinceLastRx';value=7.99},
    @{section='host';name='connectionSource';value='remotePlayers'}, @{section='host';name='newWire';value=$oldWire},
    @{section='client';name='newEpoch';value=71}, @{section='host';name='newHostProcess';value=$oldProcess},
    @{section='interruption';name='exitCode';value=0}, @{section='hostBefore';name='participant';value=$clientId},
    @{section='clientBefore';name='pid';value=101}, @{section='client';name='newHostProcess';value=$clientProcess},
    @{section='client';name='checkpointSha256';value=('B'*64)}, @{section='host';name='playerId';value=0}
)) {
    $case = Copy-Case $baseline
    $case.($change.section).($change.name) = $change.value
    Reject-Case "$($change.section)-$($change.name)-semantic" $case
}
$tools = @()
foreach ($name in @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp','Mono.Cecil')) {
    $path = Join-Path $project "tools\sync_audit\bin\Debug\net8.0\$name.dll"
    Add-Type -Path $path
    $tools += [ordered]@{path=$path;sha256=(Get-FileHash -LiteralPath $path).Hash}
}
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $inputs.FullName 'RealPlayHostRestart.cs')))
$members = @($tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]
})
$observer = @($members | Where-Object { $_.Identifier.ValueText -ceq 'HostRestartCheckpointMatches' })
$floorObserver = @($members | Where-Object { $_.Identifier.ValueText -ceq 'HostRestartFloor' })
if ($observer.Count -ne 1 -or $floorObserver.Count -ne 1) { throw 'Expected the actual checkpoint and floor observer methods' }
$method = $observer[0].ToFullString() + $floorObserver[0].ToFullString()
$harness = [IO.File]::ReadAllText((Join-Path $inputs.FullName 'HostRestartObserverHarness.cs'))
$definition = $harness.Replace('/* CHECKPOINT_OBSERVER */', $method)
Add-Type -TypeDefinition $definition -WarningAction SilentlyContinue
foreach ($case in [HostRestartObserverHarness]::Run()) {
    Check-Case ("observer-" + $case.Substring(5)) ($case.StartsWith('PASS '))
}
foreach ($mutation in @('wrong-layout-field','byte-roster-keys','client-floor-used-by-host')) {
    $changed = if ($mutation -ceq 'wrong-layout-field') { $method.Replace('"layout"', '"layoutHash"') }
    elseif ($mutation -ceq 'client-floor-used-by-host') { $method.Replace('role == "A" ? "hostFloorCounter" : "myFloor"', '"myFloor"') }
    else {
        $method.Replace('players.Contains(0)', 'players.Contains((byte)0)').Replace('players.Contains(slot)',
            'players.Contains((byte)slot)').Replace('players[0]', 'players[(byte)0]').Replace('players[slot]', 'players[(byte)slot]')
    }
    $typeName = 'HostRestartObserverMutant' + $mutation.Replace('-','')
    $code = $harness.Replace('HostRestartObserverHarness', $typeName).Replace('/* CHECKPOINT_OBSERVER */', $changed)
    Add-Type -TypeDefinition $code -WarningAction SilentlyContinue
    $type = ([Management.Automation.PSTypeName]$typeName).Type
    $mutantCases = @($type.GetMethod('Run').Invoke($null, @()))
    Check-Case "compiled-observer-mutant-$mutation" ($changed -cne $method -and @($mutantCases | Where-Object { $_ -like 'FAIL *' }).Count -gt 0)
}
$resume = @($members | Where-Object { $_.Identifier.ValueText -ceq 'HostRestartResumeChecks' })
$snapshotStart = @($resume[0].Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
        @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq 'state' }).Count -eq 1
})
$snapshotEnd = @($resume[0].Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
        @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq 'connection' }).Count -eq 1
})
if ($resume.Count -ne 1 -or $snapshotStart.Count -ne 1 -or $snapshotEnd.Count -ne 1) {
    throw 'Expected exact native resumed snapshot statement boundaries'
}
$snapshotStatements = @($resume[0].Body.Statements | Where-Object {
    $_.SpanStart -ge $snapshotStart[0].SpanStart -and $_.SpanStart -lt $snapshotEnd[0].SpanStart
})
$snapshotMethod = ($snapshotStatements | ForEach-Object { $_.ToFullString() }) -join ''
$snapshotHarness = [IO.File]::ReadAllText((Join-Path $inputs.FullName 'HostRestartStaticObjectsHarness.cs'))
Add-Type -TypeDefinition $snapshotHarness.Replace('/* STATIC_SNAPSHOT_OBSERVER */', $snapshotMethod) -WarningAction SilentlyContinue
foreach ($case in [HostRestartStaticObjectsHarness]::Run()) {
    Check-Case ("snapshot-" + $case.Substring(5)) ($case.StartsWith('PASS '))
}
foreach ($mutation in @('no-native-settle','skip-static-equality','skip-topology-equality')) {
    $changed = if ($mutation -ceq 'no-native-settle') {
        $snapshotMethod.Replace('yield return new WaitForSeconds(2f);', '')
    } else {
        $needle = if ($mutation -ceq 'skip-static-equality') { 'static objects agree' } else { 'layout and topology agree' }
        $gate = @($snapshotStatements | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
                $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
                $_.Expression.Expression.ToString() -ceq 'Check' -and $_.ToString().Contains($needle)
        })
        if ($gate.Count -ne 1) { throw "Expected one exact snapshot gate: $needle" }
        $snapshotMethod.Replace($gate[0].ToFullString(), '')
    }
    $typeName = 'HostRestartStaticObjectsMutant' + $mutation.Replace('-','')
    $code = $snapshotHarness.Replace('HostRestartStaticObjectsHarness', $typeName).Replace('/* STATIC_SNAPSHOT_OBSERVER */', $changed)
    Add-Type -TypeDefinition $code -WarningAction SilentlyContinue
    $type = ([Management.Automation.PSTypeName]$typeName).Type
    $mutantCases = @($type.GetMethod('Run').Invoke($null, @()))
    Check-Case "compiled-snapshot-mutant-$mutation" ($changed -cne $snapshotMethod -and @($mutantCases | Where-Object { $_ -like 'FAIL *' }).Count -gt 0)
}
foreach ($name in @('HostRestartChecks','OpenHostRestartMenu')) {
    $caller = @($members | Where-Object { $_.Identifier.ValueText -ceq $name })
    $calls = @($caller[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
            $_.Expression.ToString() -ceq 'HostRestartCheckpointMatches'
    })
    Check-Case "native-$name-uses-verified-checkpoint-observer" ($caller.Count -eq 1 -and $calls.Count -eq 1)
}
foreach ($name in @('CaptureHostRestartBefore','HostRestartResumeChecks','FinishHostRestartChecks')) {
    $caller = @($members | Where-Object { $_.Identifier.ValueText -ceq $name })
    $calls = @($caller[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
            $_.Expression.ToString() -ceq 'HostRestartFloor'
    })
    Check-Case "native-$name-uses-role-owned-floor" ($caller.Count -eq 1 -and $calls.Count -eq 1)
}
$metadata = $null
if ($ProductPath) {
    $ProductPath = (Resolve-Path -LiteralPath $ProductPath).Path
    $frozen = Join-Path $inputs.FullName 'EtgMultiplayerMod.dll'
    Copy-Item -LiteralPath $ProductPath -Destination $frozen
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($frozen)
    try {
        $product = $assembly.MainModule.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
        $checkpointType = @($product.NestedTypes | Where-Object { $_.Name -ceq 'HostCheckpoint' })[0]
        $playerType = @($product.NestedTypes | Where-Object { $_.Name -ceq 'CheckpointPlayer' })[0]
        $floorType = @($product.NestedTypes | Where-Object { $_.Name -ceq 'FloorDescriptor' })[0]
        foreach ($entry in @(
            @($checkpointType,'id','System.Guid'), @($checkpointType,'host','System.Guid'),
            @($checkpointType,'epoch','System.UInt32'), @($checkpointType,'layout','System.UInt32'),
            @($checkpointType,'ended','System.Boolean'), @($checkpointType,'floor',$floorType.FullName),
            @($playerType,'identity','System.Guid'), @($playerType,'slot','System.Byte'),
            @($floorType,'generation','System.Int32'), @($floorType,'epoch','System.UInt32'),
            @($product,'hostFloorCounter','System.Int32'), @($product,'myFloor','System.Int32')
        )) {
            $field = @($entry[0].Fields | Where-Object { $_.Name -ceq $entry[1] })
            Check-Case "dll-$($entry[0].Name)-$($entry[1])" ($field.Count -eq 1 -and $field[0].FieldType.FullName -ceq $entry[2])
        }
        $players = @($checkpointType.Fields | Where-Object { $_.Name -ceq 'players' })[0]
        Check-Case 'dll-roster-uses-int-not-byte-keys' ($players.FieldType.FullName -ceq
            "System.Collections.Generic.Dictionary``2<System.Int32,$($playerType.FullName)>")
        Check-Case 'dll-reject-obsolete-layoutHash-field' ('layoutHash' -cnotin @($checkpointType.Fields.Name))
        $metadata = [ordered]@{source=$ProductPath;frozen=$frozen;sha256=(Get-FileHash -LiteralPath $frozen).Hash;
            checkpointType=$checkpointType.FullName;rosterType=$players.FieldType.FullName}
    } finally { $assembly.Dispose() }
}
$original = @('--doorstop-target','"G:\old\BepInEx\core\BepInEx.Preloader.dll"','-logFile','"G:\old\player.log"',
    '-etgm-listen','18177','-etgm-client-id',$hostId,'-etgm-recovery-dir','"G:\owned\recovery\A"',
    '-etgm-host-restart','true','-etgm-tag','A','-etgm-real-floors','3','-etgm-autohost')
$new = @(Get-ProbeHostRestartArguments $original 'G:\owned\A-restarted')
Check-Case 'native-host-entry-no-autohost' ($new -notcontains '-etgm-autohost' -and $new -notcontains '-etgm-connect' -and
    $new[[Array]::IndexOf($new,'-etgm-host-restarted')+1] -ceq 'true')
foreach ($name in @('-etgm-listen','-etgm-client-id','-etgm-recovery-dir','-etgm-host-restart','-etgm-tag','-etgm-real-floors')) {
    Check-Case "argument-preserved-$name" ($new[[Array]::IndexOf($new,$name)+1] -ceq $original[[Array]::IndexOf($original,$name)+1])
}
foreach ($name in @('--doorstop-target','-logFile','-etgm-listen','-etgm-client-id','-etgm-recovery-dir',
    '-etgm-host-restart','-etgm-tag','-etgm-real-floors','-etgm-autohost')) {
    foreach ($kind in @('missing','duplicate')) {
        $broken = if ($kind -ceq 'duplicate') { @($original) + @($name,'extra') } else { @($original | Where-Object { $_ -cne $name }) }
        $rejected = $false
        try { Get-ProbeHostRestartArguments $broken 'G:\owned\A-restarted' | Out-Null } catch { $rejected = $true }
        Check-Case "argument-$kind-$name" $rejected
    }
}
foreach ($flag in @('-etgm-connect','-etgm-host-restarted')) {
    $rejected = $false
    try { Get-ProbeHostRestartArguments (@($original)+@($flag,'true')) 'G:\owned\A-restarted' | Out-Null }
    catch { $rejected = $true }
    Check-Case "argument-incompatible-$flag" $rejected
}
$revalidated = @()
foreach ($native in $NativeRuns) {
    $native = (Resolve-Path -LiteralPath $native).Path
    $case = [pscustomobject]@{}
    foreach ($entry in @(@('host','A-restarted\host-restart.json'),@('client','B\host-restart.json'),
        @('hostBefore','A\host-restart-before.json'),@('clientBefore','B\host-restart-before.json'),
        @('offline','B\host-restart-offline.json'),@('interruption','host-interruption.json'))) {
        $case | Add-Member -NotePropertyName $entry[0] -NotePropertyValue (Get-Content -LiteralPath (Join-Path $native $entry[1]) -Raw | ConvertFrom-Json)
    }
    Test-Case $case
    $actual = (Get-FileHash -LiteralPath (Join-Path $native 'host-interruption-checkpoint.bin')).Hash
    if ($actual -cne $case.interruption.checkpointSha256) { throw 'Native checkpoint hash changed' }
    $revalidated += [ordered]@{run=$native;checkpointSha256=$actual;receiptContract='PASS'}
}
$failures = @($checks | Where-Object { -not $_.pass })
[ordered]@{status=$(if ($failures.Count) {'FAIL'} else {'PASS_OFFLINE_HOST_RESTART_CONTRACT'});
    nativeUnityExecution=$false;checks=$checks.Count;failures=$failures.Count;inputs=$hashes;cases=@($checks);tools=$tools;
    productMetadata=$metadata;observerSpan=[ordered]@{start=$observer[0].SpanStart;length=$observer[0].Span.Length};
    floorObserverSpan=[ordered]@{start=$floorObserver[0].SpanStart;length=$floorObserver[0].Span.Length};
    snapshotObserverSpan=[ordered]@{start=$snapshotStart[0].SpanStart;length=$snapshotEnd[0].SpanStart-$snapshotStart[0].SpanStart};
    revalidatedNativeReceipts=$revalidated} | ConvertTo-Json -Depth 12 |
    Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
foreach ($failure in $failures) { Write-Output ("FAIL " + $failure.name + " " + $failure.detail) }
Write-Output "HOST_RESTART_CONTRACT checks=$($checks.Count) failures=$($failures.Count) $out"
if ($failures.Count) { throw 'Host restart contract counterexamples retained' }
