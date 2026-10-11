param(
    [Parameter(Mandatory=$true)][string]$Before,
    [Parameter(Mandatory=$true)][string]$After,
    [Parameter(Mandatory=$true)][string]$Recovery,
    [Parameter(Mandatory=$true)][string]$Native,
    [Parameter(Mandatory=$true)][string]$Scheduler,
    [Parameter(Mandatory=$true)][string]$BossRush,
    [Parameter(Mandatory=$true)][string]$Trace
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$oldAudit = Join-Path $project 'local/sync-audit-20261009-000500'
$out = Join-Path $project ('local/floor-readiness-report-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if (Test-Path -LiteralPath $out) { throw "Refusing to overwrite evidence: $out" }
$null = New-Item -ItemType Directory -Path $out
Copy-Item -LiteralPath $PSCommandPath -Destination $out
function Json([string]$path) { Get-Content -LiteralPath $path -Raw | ConvertFrom-Json }
function Hash([string]$path) { (Get-FileHash -LiteralPath $path).Hash }
$b = Json (Join-Path $Before 'result.json')
$a = Json (Join-Path $After 'result.json')
$r = Json (Join-Path $Recovery 'result.json')
$n = Json (Join-Path $Native 'result.json')
$s = Json (Join-Path $Scheduler 'result.json')
$br = Json (Join-Path $BossRush 'result.json')
$tr = Json (Join-Path $Trace 'result.json')
if (-not $br.passed -or -not $tr.passed -or @($br.cases | Where-Object { -not $_.passed }).Count -or
    @($tr.cases | Where-Object { -not $_.passed }).Count) { throw 'Existing Boss Rush/trace candidate regression failed.' }
$bi = @(Json (Join-Path $Before 'inputs.json'))
$ai = @(Json (Join-Path $After 'inputs.json'))
$ri = @(Json (Join-Path $Recovery 'inputs.json'))
$nativeSources = @(Json (Join-Path $Native 'sources.json'))
$roslyn = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
    Add-Type -Path (Join-Path $roslyn "$name.dll")
}
function ParsedMembers([string]$path, [string]$owner) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Invalid C# input: $path" }
    @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
        $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -eq $owner
    })
}
$extractionChecks = @()
foreach ($directory in @($Before,$After,$Recovery)) {
    $sourceMembers = @()
    foreach ($name in @('EtgMultiplayerFloors.cs','EtgMultiplayerLayoutBarrier.cs',
        'EtgMultiplayerGenerationAuthority.cs','EtgMultiplayerReconnect.cs','EtgMultiplayerMod.cs')) {
        $sourceMembers += ParsedMembers (Join-Path $directory $name) 'EtgMultiplayerPlugin'
    }
    $generated = @(ParsedMembers (Join-Path $directory 'FloorProductPaths.cs') 'EtgMultiplayerPlugin')
    $methodNames = @($generated | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] } |
        ForEach-Object { $_.Identifier.ValueText })
    foreach ($required in @('AcceptFloorDescriptor','TickExplicitFloor','TickLobbyLoadBarrier',
        'HandleFloorReady','NativeFloorReady','FloorAlreadyStandsHere','AcceptLobbyGameplayBegin',
        'LocalLayoutHash','NativePlayerInputReady','HandleGenAuthorityChunk','ResetFloorDescriptors')) {
        if (@($methodNames | Where-Object { $_ -eq $required }).Count -ne 1) { throw "Missing unique extracted method: $required" }
    }
    if ($directory -eq $Recovery -and $methodNames -notcontains 'RecoveryBaselineReady') { throw 'Missing actual recovery provider.' }
    foreach ($member in $generated) {
        $text = $member.ToString()
        if ($text -eq "private const byte ProtocolRevision = $($a.protocol);") { continue }
        if (@($sourceMembers | Where-Object { $_.ToString() -ceq $text }).Count -ne 1) {
            throw "Generated member is not an exact unique source syntax span: $directory $($text.Split([char]10)[0])"
        }
    }
    $nativeMembers = @(ParsedMembers (Join-Path $directory 'GameManager.cs') 'GameManager')
    $nativeGenerated = @(ParsedMembers (Join-Path $directory 'NativeRouteBoundary.cs') 'GameManager')
    if ($nativeGenerated.Count -ne 3) { throw 'Expected three native route algorithms.' }
    foreach ($member in $nativeGenerated) {
        if (@($nativeMembers | Where-Object { $_.ToString() -ceq $member.ToString() }).Count -ne 1) {
            throw "Native route algorithm extraction differs: $directory"
        }
    }
    $extractionChecks += [ordered]@{directory=$directory;exactProductMembers=$generated.Count - 1;
        methods=$methodNames;exactNativeAlgorithms=$nativeGenerated.Count;
        productExtractionSha256=(Hash (Join-Path $directory 'FloorProductPaths.cs'));
        nativeExtractionSha256=(Hash (Join-Path $directory 'NativeRouteBoundary.cs'))}
}
foreach ($entry in @($bi) + @($ai) + @($ri) + @($nativeSources)) {
    if ((Hash $entry.snapshot) -ne $entry.sha256) { throw "Frozen input bytes changed: $($entry.snapshot)" }
}
foreach ($pair in @(@($Before,$b), @($After,$a), @($Recovery,$r))) {
    $raw = @(Get-Content -LiteralPath (Join-Path $pair[0] 'test.log'))
    if (($raw -join "`n") -ne ($pair[1].output -join "`n")) { throw "Raw product log differs from result: $($pair[0])" }
    if ((Hash (Join-Path $pair[0] 'FloorReadinessProductRegression.exe')) -ne $pair[1].executableSha256) {
        throw "Product executable changed: $($pair[0])"
    }
}
if ($n.sourceDriftDuringRun.Count -ne 0 -or
    (Hash (Join-Path $Native 'EtgMultiplayerMod.FloorReadiness.dll')) -ne $n.productSha256) {
    throw 'Native compilation source drift or changed assembly.'
}
$matchedCommon = @('EtgMultiplayerLayoutBarrier.cs','EtgMultiplayerGenerationAuthority.cs','EtgMultiplayerReconnect.cs',
    'EtgMultiplayerProtocol.cs','EtgMultiplayerLobbyRules.cs','EtgMultiplayerMod.cs','GameManager.cs',
    'FloorReadinessProductRegression.cs','test_floor_readiness_product.ps1','BossRushRoutes.cs','EtgMultiplayerFloorTransitionTrace.cs')
$comparisons = @($matchedCommon | ForEach-Object {
    $name = $_
    $left = @($bi | Where-Object { (Split-Path -Leaf $_.snapshot) -eq $name })
    $right = @($ai | Where-Object { (Split-Path -Leaf $_.snapshot) -eq $name })
    $integrated = @($ri | Where-Object { (Split-Path -Leaf $_.snapshot) -eq $name })
    if ($left.Count -ne 1 -or $right.Count -ne 1 -or $integrated.Count -ne 1) { throw "Missing unique frozen identity: $name" }
    [ordered]@{file=$name;before=$left[0].sha256;after=$right[0].sha256;recovery=$integrated[0].sha256;
        equal=$left[0].sha256 -eq $right[0].sha256 -and $right[0].sha256 -eq $integrated[0].sha256}
})
if (@($comparisons | Where-Object { -not $_.equal }).Count) { throw 'Before/after common or fixture identity mismatch.' }
if ($b.protocol -ne $a.protocol -or $a.protocol -ne $r.protocol -or $a.protocol -ne $n.protocol -or $a.protocol -ne $s.protocol) {
    throw 'Final protocol identities do not agree.'
}
if ($b.compileExit -ne 0 -or $b.testExit -ne 1 -or -not $b.expectedFailure -or $a.compileExit -ne 0 -or $a.testExit -ne 0 -or
    $r.testExit -ne 0 -or -not $n.passed -or -not $s.passed) { throw 'Required executable result failed.' }
$afterChecks = @{}
foreach ($line in $a.output) { if ($line -match '^(PASS|FAIL) (.*)$') { $afterChecks[$Matches[2]] = $Matches[1] } }
$rules = @($b.failures | ForEach-Object {
    $label = $_ -replace '^FAIL ',''
    $status = if ($afterChecks.ContainsKey($label)) { $afterChecks[$label] } else { 'MISSING' }
    [ordered]@{rule=$label;kind='actual-product-counterexample';before='FAIL';after=$status;
        representative='review:floor-descriptor';afterConfidence='offline-product-path;native-boundary-fixture';
        beforeLog=(Join-Path $Before 'test.log');afterLog=(Join-Path $After 'test.log')}
})
if ($rules.Count -lt 1 -or @($rules | Where-Object { $_.after -ne 'PASS' }).Count) { throw 'A baseline defect remains or disappeared from assertions.' }
$owned = @('EtgMultiplayerFloors.cs','EtgMultiplayerBossRushFloors.cs','EtgMultiplayerFloorTransitionTrace.cs','BossRushRoutes.cs')
$originalFlat = Join-Path $project 'local/sync-implementation-20261009-084000/before-src'
$ownedIdentity = @($owned | ForEach-Object {
    $name = $_
    $beforeFile = Join-Path $Before $name
    $afterFile = Join-Path $After $name
    $compiled = @($nativeSources | Where-Object { (Split-Path -Leaf $_.snapshot) -eq $name })
    if ($compiled.Count -ne 1 -or $compiled[0].sha256 -ne (Hash $afterFile)) { throw "Native candidate differs from tested floor source: $name" }
    $oldHash = Hash $beforeFile
    $newHash = Hash $afterFile
    $flatHash = Hash (Join-Path $originalFlat $name)
    if ($oldHash -ne $flatHash) { throw "Original authorized flat snapshot drift: $name" }
    [ordered]@{file=('src/' + $name);originalFlat=$flatHash;before=$oldHash;after=$newHash;
        compiled=$compiled[0].sha256;changed=$oldHash -ne $newHash;currentMatches=(Hash (Join-Path $project ('src/' + $name))) -eq $newHash}
})
if (@($ownedIdentity | Where-Object { -not $_.currentMatches }).Count) { throw 'Owned source drift after verification.' }
$otherTestedInputs = @($ai | Where-Object { (Split-Path -Leaf $_.snapshot) -match '^EtgMultiplayer.*\.cs$' -or (Split-Path -Leaf $_.snapshot) -eq 'BossRushRoutes.cs' })
$compiledCommon = @($otherTestedInputs | ForEach-Object {
    $name = Split-Path -Leaf $_.snapshot
    $entry = @($nativeSources | Where-Object { (Split-Path -Leaf $_.snapshot) -eq $name })
    [ordered]@{file=$name;tested=$_.sha256;compiled=$(if ($entry.Count -eq 1) { $entry[0].sha256 } else { $null });
        equal=$entry.Count -eq 1 -and $entry[0].sha256 -eq $_.sha256}
})
if (@($compiledCommon | Where-Object { -not $_.equal }).Count) { throw 'Compiled candidate common floor dependencies differ from the tested freeze.' }
$auditedNames = @('summary.txt','index.json','audit-validation.json','findings.jsonl','reviewed-coverage.jsonl',
    'mechanisms.json','test-plan.json','timing-budget.json')
$auditInputIdentity = @($auditedNames | ForEach-Object { [ordered]@{path=(Join-Path $oldAudit $_);sha256=(Hash (Join-Path $oldAudit $_))} })
$mechanisms = Json (Join-Path $oldAudit 'mechanisms.json')
$validation = Json (Join-Path $oldAudit 'audit-validation.json')
$plan = Json (Join-Path $oldAudit 'test-plan.json')
$timing = Json (Join-Path $oldAudit 'timing-budget.json')
# Large catalogs remain bounded: only the selected mechanism and its planned cases enter this delta.
$floorMechanism = @($mechanisms.groups | Where-Object { $_.id -eq 'floor-readiness' })
$floorCases = @($plan.cases | Where-Object { ($_ | ConvertTo-Json -Depth 12 -Compress) -match 'floor-readiness' })
$floorTiming = @($timing.edges | Where-Object { ($_ | ConvertTo-Json -Depth 10 -Compress) -match 'floor-readiness|floor-descriptor|NativeFloorReady|TickExplicitFloor' })
$reviewed = @(Get-Content -LiteralPath (Join-Path $oldAudit 'reviewed-coverage.jsonl') | Where-Object { $_ -match 'review:floor-descriptor' } | ConvertFrom-Json)
$floorFindings = @(Get-Content -LiteralPath (Join-Path $oldAudit 'findings.jsonl') | Where-Object { $_ -match 'floor-readiness|review:floor-descriptor' } | ConvertFrom-Json)
[ordered]@{mechanism=$floorMechanism;cases=$floorCases;timingEdges=$floorTiming;priorReview=$reviewed;priorFindings=$floorFindings;
    auditValidationStatus=$validation.status;auditValidationExecution=$validation.execution;
    timingMeasurementsPerformed=$timing.measurementsPerformed;timingNativeProbe=$timing.nativeProbe
} | ConvertTo-Json -Depth 18 | Set-Content -LiteralPath (Join-Path $out 'selected-audit-inputs.json') -Encoding utf8NoBOM
$groups = @('authority-events','recovery-namespace','clock-and-budget','goop-authority','transaction-result','lease-aware-visual','floor-readiness','owned-presentation') |
    ForEach-Object { [ordered]@{group=$_;workerScope=$(if ($_ -eq 'floor-readiness') { 'implemented-and-offline-verified' } else { 'retained-coordinator-or-other-worker-ownership' });
        deletedFromOverallObjective=$false} }
$matrix = @(
    [ordered]@{variant='ordinary and skip foyer';chain='native host next/injected selection -> descriptor -> client admission -> snapshot -> native custom load -> native readiness -> layout ack';
        authority='host definition and cursor; no local route/save authority';breakpoint='ordinary scene/index conflict and native same-scene wrong cursor';
        files=@('src/EtgMultiplayerFloors.cs','src/EtgMultiplayerBossRushFloors.cs');regression='Routes,Admission,NativeReadiness,RouteChains';exception='Foyer/MainMenu are control destinations, not generated floors'},
    [ordered]@{variant='custom sewer/cathedral and tutorial';chain='host checkpoint gate -> native custom route -> retained host cursor -> next ordinary successor';
        authority='client injected level/save never chooses successor';breakpoint='tutorial custom destination uniquely resets cursor to zero';
        files=@('src/EtgMultiplayerFloors.cs','src/EtgMultiplayerBossRushFloors.cs');regression='host sewer-to-tt5 chain and tutorial beforeFAIL/afterPASS';exception='tutorial resets; ordinary custom routes retain'},
    [ordered]@{variant='seven Past routes; pilot and coop full fixture chains';chain='host-authored Past scene -> descriptor -> host snapshot -> custom load without invented mainline cursor -> scene/layout ready';
        authority='host Ark selects destination; client profile is not route proof';breakpoint='unrelated same-scene resume and wrong seed';
        files=@('src/EtgMultiplayerFloors.cs');regression='all seven host clamps, pilot/coop client chains, native Ark route IL';exception='tt_bullethell remains an ordinary indexed floor'},
    [ordered]@{variant='normal and super Boss Rush';chain='native route literal -> captured descriptor mode/index/scene -> flow+prefab validation -> forced native flow -> readiness';
        authority='host mode/flow; ordinary clients cannot retain local Boss Rush mode';breakpoint='existing candidate protected without route-table rewrite';
        files=@('src/EtgMultiplayerBossRushFloors.cs','src/BossRushRoutes.cs');regression='207 current checks,16 killed mutations,13 native route triples';exception='Boss Rush menu/control exit has no floor destination'},
    [ordered]@{variant='late join, superseded load, warm continuation';chain='epoch/generation admission -> active native coroutine wait -> fresh host snapshot -> checkpoint/recovery preparation -> load/retain -> ready';
        authority='same scene alone is never host continuation proof';breakpoint='stale waiter, changed seed, missing layout, readiness before floor tick';
        files=@('src/EtgMultiplayerFloors.cs','src/EtgMultiplayerMod.cs (coordinator integration only)');regression='Loading,SupersessionAndResume,RecoveryAdmission';exception='authorized warm player retained under native input lock; checkpoint preparation still runs'},
    [ordered]@{variant='ready peer, first-floor party barrier, input owner lifetime';chain='bound peer/epoch/floor -> native host ready -> hash match -> loadedFloor -> lobby release; cancellation -> own-tag release';
        authority='transport receipt is not floor admission; native locks never removed';breakpoint='zero/mismatch hash, stale cached hash, wrong slot, replacement/cancel tag leak';
        files=@('src/EtgMultiplayerFloors.cs');regression='PeerAcks,LobbyAndLocks,ClientLobbyBarrier; client begin shares explicit epoch/floor/waiter/native/layout gate';exception='explicit debug mismatch option preserved and labelled non-production'},
    [ordered]@{variant='loss/congestion/identity faults and trace';chain='frozen host snapshot -> bounded chunk scheduler -> digest/epoch/floor reassembly -> DL:1 readiness -> bounded trace';
        authority='timeout cancels instead of generating from local save';breakpoint='no new scheduler/trace product defect confirmed';
        files=@('src/EtgMultiplayerGenerationAuthority.cs (read-only)','src/EtgMultiplayerFloorTransitionTrace.cs (unchanged)');
        regression='27 actual scheduler assertions,chunk faults,42 trace assertions and19 killed mutations';exception='payload layout decode/native construction are explicit boundary fixtures'}
)
$faultMatrix = @(
    @{fault='reorder';coverage='gen middle/tail before first; stale floor descriptor';status='offline-PASS'},
    @{fault='loss';coverage='missing first chunk blocks load; repair;90s timeout cancels';status='offline-PASS'},
    @{fault='conflicting duplicate';coverage='descriptor,chunk bytes,digest and repeated ready hash';status='offline-PASS'},
    @{fault='wrap';coverage='epoch uint.MaxValue ->1 and stale pre-wrap; floor generation cap';status='offline-PASS'},
    @{fault='expiration';coverage='old epoch/floor and scheduler expired peer';status='offline-PASS'},
    @{fault='budget saturation';coverage='24 chunks/tick,0.1s,WouldBlock/Dropped/NotConnected/InvalidPacket cursor retention,3-peer fairness';status='offline-PASS'},
    @{fault='pool or binding reuse';coverage='scheduler replacement incarnation resets cursor; native player replacement releases original owner tag';status='offline-boundary-PASS'},
    @{fault='owner disappears';coverage='native player absent; unknown source; expired/disconnected transport';status='offline-boundary-PASS'},
    @{fault='floor change';coverage='old waiter superseded; native active load blocks second invocation;fresh snapshot and index';status='offline-PASS'},
    @{fault='recovery';coverage='host continuation/checkpoint prepare,authorized warm vs cold reuse,shared provider pre-tick and client begin gates; count from raw result';status='offline-PASS'}
)
[ordered]@{version=1;mechanism='floor-readiness';overallGroups=$groups;variants=$matrix;faults=$faultMatrix;
    protocol=[ordered]@{floorWireChanged=$false;initial=116;intermediate=117;final=[int]$a.protocol;versionOwner='coordinator and other mechanism workers'};
    budget=[ordered]@{floorReadyPacketBytes=24;floorReadyRetrySeconds=0.5;payloadBytesPerSecondPerClient=48;
        descriptorHeaderBytes=28;maxSceneBytes=96;generationPayloadLimitBytes=1048576;generationChunkBytes=1100;
        generationTickSeconds=0.1;generationMaxChunksPerTick=24;generationRepairSeconds=1;generationWaitSeconds=90;
        unchangedTraceMaxNormalLines=64;unchangedTraceTerminalSlot=1;unchangedTraceSameStageSeconds=5;tracePacketTypesShown=16;traceMissingChunksShown=8;
        newNativePredicate='cached FieldInfo.GetValue plus bounded definition/flow lookups; layout hash remains cached by epoch/floor';
        measuredNativeCpuMemoryLatency=$false};
    rollback='revert only the two owned source deltas together with the coordinator RecoveryBaselineReady call; do not revert other mechanism or wire changes';
    nativeAcceptance='isolated dual-end execution authorized subject to fresh isolation preflight; not performed by this report; old native failures remain open'
} | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $out 'implementation-matrix.json') -Encoding utf8NoBOM
$testFiles = @('tests/FloorReadinessAuditInputs.ps1','tests/FloorReadinessProductRegression.cs','tests/test_floor_readiness_product.ps1',
    'tests/FloorReadinessNativeIlRegression.cs','tests/test_floor_readiness_native.ps1','tests/test_floor_readiness_scheduler.ps1','tests/FloorReadinessAudit.ps1',
    'tests/BossRushFloorTests.cs','tests/test_bossrush_floors.ps1')
$testIdentity = @($testFiles | ForEach-Object { [ordered]@{path=$_;sha256=(Hash (Join-Path $project $_))} })
$rawEvidence = @($Before,$After,$Recovery,$Native,$Scheduler,$BossRush,$Trace) | ForEach-Object {
    $dir = $_
    [ordered]@{directory=$dir;files=@(Get-ChildItem -LiteralPath $dir -File -Recurse | Where-Object { $_.Name -match '\.(json|log|rsp|exe|dll)$' } |
        Sort-Object FullName | ForEach-Object { [ordered]@{name=$_.FullName.Substring($dir.Length + 1);sha256=(Hash $_.FullName);length=$_.Length} })}
}
[ordered]@{status='PASS-offline-representative';createdAt=(Get-Date -Format o);out=$out;protocol=$a.protocol;
    command=@('C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe',
        '-NoLogo','-NoProfile','-File',$PSCommandPath,'-Before',$Before,'-After',$After,'-Recovery',$Recovery,'-Native',$Native,
        '-Scheduler',$Scheduler,'-BossRush',$BossRush,'-Trace',$Trace);
    before=[ordered]@{path=$Before;compileExit=$b.compileExit;testExit=$b.testExit;summary=($b.output | Where-Object { $_ -like 'FLOOR-READINESS checks=*' })};
    after=[ordered]@{path=$After;compileExit=$a.compileExit;testExit=$a.testExit;summary=($a.output | Where-Object { $_ -like 'FLOOR-READINESS checks=*' })};
    recovery=[ordered]@{path=$Recovery;summary=($r.output | Where-Object { $_ -like 'FLOOR-READINESS checks=*' })};
    native=[ordered]@{path=$Native;productSha256=$n.productSha256;compileExit=$n.compileExit;metadataExit=$n.ilExit;sourceCount=$n.sourceCount;protection=$n.protection};
    existingCandidates=[ordered]@{bossRush=[ordered]@{path=$BossRush;passed=$br.passed;cases=$br.cases.Count};trace=[ordered]@{path=$Trace;passed=$tr.passed;cases=$tr.cases.Count}};
    repairedRuleCount=$rules.Count;rules=$rules;commonIdentity=$comparisons;compiledCommonIdentity=$compiledCommon;
    ownedSourceIdentity=$ownedIdentity;fixtureAndRunnerIdentity=$testIdentity;auditInputIdentity=$auditInputIdentity;rawEvidence=$rawEvidence;
    syntaxSpanVerification=$extractionChecks;syntaxParser=@(Get-ChildItem -LiteralPath $roslyn -Filter 'Microsoft.CodeAnalysis*.dll' |
        ForEach-Object { [ordered]@{path=$_.FullName;sha256=(Hash $_.FullName)} });
    oldAuditAggregateCoverageModified=$false;nativeUnityExecution=$false;deployment=$false;
    unverified='all original 2063 route inventory variants,hidden native prerequisites/unique objects,actual dungeon layout codec/native generation,dual-end gameplay and latency';
    outcomeScope='first-round offline implementation and representative product-path verification only'
} | ConvertTo-Json -Depth 15 | Set-Content -LiteralPath (Join-Path $out 'incremental-audit.json') -Encoding utf8NoBOM
Write-Output "FLOOR-AUDIT PASS out=$out repairedRules=$($rules.Count) protocol=$($a.protocol)"
Write-Output ('Selected prior audit floor cases=' + $floorCases.Count + ' timingEdges=' + $floorTiming.Count)
$floorCases | Select-Object -First 3 | ConvertTo-Json -Depth 7
$floorTiming | Select-Object -First 2 | ConvertTo-Json -Depth 7
$ownedIdentity | ConvertTo-Json -Depth 5
Write-Output ('Native candidate SHA256=' + $n.productSha256)
