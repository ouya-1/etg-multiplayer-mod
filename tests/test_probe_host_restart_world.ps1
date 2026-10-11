param([string]$OutputRoot, [string[]]$NativeRuns = @())
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputRoot) { $OutputRoot = Join-Path $project 'local\sync-implementation-20261009-084000' }
$out = Join-Path $OutputRoot ('probe-host-world-contract-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = (New-Item -ItemType Directory -Path (Join-Path $out 'inputs')).FullName
$work = (New-Item -ItemType Directory -Path (Join-Path $out 'synthetic')).FullName
$hashes = @()
foreach ($name in @('test_probe_host_restart_world.ps1','ProbeHostRestartWorld.ps1','ProbeHostRestart.ps1',
    'RealPlayHostRestartWorld.cs','HostRestartWorldObserverHarness.cs','run_real_play_probe.ps1')) {
    $source = Join-Path $PSScriptRoot $name
    $frozen = Join-Path $inputs $name
    Copy-Item -LiteralPath $source -Destination $frozen
    $hash = (Get-FileHash -LiteralPath $source).Hash
    if ($hash -cne (Get-FileHash -LiteralPath $frozen).Hash) { throw 'Input freeze mismatch' }
    $hashes += [ordered]@{name=$name;source=$source;frozen=$frozen;sha256=$hash}
}
. (Join-Path $inputs 'ProbeHostRestart.ps1')
. (Join-Path $inputs 'ProbeHostRestartWorld.ps1')
$checks = [Collections.Generic.List[object]]::new()
function Check-Case([string]$Name, [bool]$Pass, [string]$Detail = '') {
    $checks.Add([ordered]@{name=$Name;pass=$Pass;detail=$Detail})
}
function Copy-Case($Value) { return $Value | ConvertTo-Json -Depth 14 | ConvertFrom-Json }
$paths = [ordered]@{
    target='host-restart-world-target.json';hostBefore='A\host-restart-before.json';clientBefore='B\host-restart-before.json'
    aIntact='A\host-restart-world-intact.json';bIntact='B\host-restart-world-intact.json'
    aMutated='A\host-restart-world-before.json';bMutated='B\host-restart-world-before.json'
    aRestored='A-restarted\host-restart-world-restored.json';bRestored='B\host-restart-world-restored.json'
}
foreach ($role in @('A','B','A-restarted')) { New-Item -ItemType Directory -Path (Join-Path $work $role) | Out-Null }
$payload = [byte[]](1,2,3,4)
$checkpointPath = Join-Path $work 'host-restart-world-checkpoint.bin'
[IO.File]::WriteAllBytes($checkpointPath, $payload)
$checkpointHash = (Get-FileHash -LiteralPath $checkpointPath).Hash
$checkpointId = '66666666666666666666666666666666'
$hostId = 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa'
$clientId = 'bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb'
$oldProcess = '11111111111111111111111111111111'
$newProcess = '22222222222222222222222222222222'
$clientProcess = '33333333333333333333333333333333'
$oldWire = '44444444444444444444444444444444'
$newWire = '55555555555555555555555555555555'
$hostBefore = [ordered]@{pid=101;playerId=-11;participant=$hostId;process=$oldProcess;epoch=71;wire=$oldWire}
$clientBefore = [ordered]@{pid=102;playerId=-12;participant=$clientId;process=$clientProcess;epoch=71;wire=$oldWire}
$hostReceipt = [ordered]@{pid=103;playerId=-13;participant=$hostId;process=$newProcess;oldEpoch=71;newEpoch=73;
    newWire=$newWire;checkpoint=$checkpointId;checkpointSha256=$checkpointHash;layout=72}
$clientReceipt = [ordered]@{pid=102;playerId=-12;participant=$clientId;process=$clientProcess;oldEpoch=71;newEpoch=73;
    newWire=$newWire;checkpoint=$checkpointId;checkpointSha256=$checkpointHash;layout=72}
function World-Row($Owner, [string]$Role, [string]$Status, [int]$Dungeon, [int]$Instance, [int]$Calls, [int]$Epoch, [string]$Wire) {
    return [ordered]@{status=$Status;role=$Role;scope='native-host-restart-post-checkpoint-world-reset'
        participant=$Owner.participant;process=$Owner.process;wire=$Wire;checkpoint=$checkpointId;checkpointSha256=$checkpointHash
        nativeUnityExecution=$true;controlledNativeBreak=$true;present=($Instance -ne 0);broken=$false;inputReady=$true
        pid=$Owner.pid;playerId=$Owner.playerId;dungeonId=$Dungeon;targetId=14969312;targetInstance=$Instance
        nativeBreakCalls=$Calls;floor=2;epoch=$Epoch;layout=72}
}
$baseline = Copy-Case ([ordered]@{host=$hostReceipt;client=$clientReceipt;docs=[ordered]@{
    target=[ordered]@{checkpoint=$checkpointId;checkpointSha256=$checkpointHash;epoch=71;layout=72;id=14969312
        name='Curse Pot(Clone)';room='Gungeon_SDU_Joe_020';x=37.25;y=224.75}
    hostBefore=$hostBefore;clientBefore=$clientBefore
    aIntact=(World-Row $hostBefore 'A' 'INTACT' -21 -31 0 71 $oldWire)
    bIntact=(World-Row $clientBefore 'B' 'INTACT' -22 -32 0 71 $oldWire)
    aMutated=(World-Row $hostBefore 'A' 'MUTATED' -21 0 1 71 $oldWire)
    bMutated=(World-Row $clientBefore 'B' 'MUTATED' -22 0 1 71 $oldWire)
    aRestored=(World-Row $hostReceipt 'A' 'PASS' -23 -33 0 73 $newWire)
    bRestored=(World-Row $clientReceipt 'B' 'PASS' -24 -34 1 73 $newWire)
}})
$baseline | ConvertTo-Json -Depth 14 | Set-Content -LiteralPath (Join-Path $out 'synthetic-baseline.json') -Encoding utf8
function Write-Case($Case) {
    foreach ($key in $paths.Keys) {
        $Case.docs.$key | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $work $paths[$key]) -Encoding utf8
    }
}
function Test-Case($Case) {
    Assert-ProbeHostRestartWorld -Run $work -HostEvidence $Case.host -ClientEvidence $Case.client
}
function Reject-Case([string]$Name, $Case) {
    Write-Case $Case
    $rejected = $false
    $message = ''
    try { Test-Case $Case } catch { $rejected = $true; $message = $_.Exception.Message }
    Check-Case $Name $rejected $message
}
Write-Case $baseline
try { Test-Case $baseline; Check-Case 'complete-world-receipt-shape' $true }
catch { Check-Case 'complete-world-receipt-shape' $false $_.Exception.Message }
foreach ($section in @('target','aIntact','bIntact','aMutated','bMutated','aRestored','bRestored')) {
    foreach ($property in $baseline.docs.$section.PSObject.Properties) {
        $name = $property.Name
        $values = if ($property.Value -is [bool]) { @($null,1,'true',(-not $property.Value)) }
        elseif ($property.Value -is [string]) { @($null,42,'',($property.Value + "`n")) }
        elseif ($name -in @('x','y')) { @($null,$true,[string]$property.Value,'NaN','Infinity') }
        else { @($null,$true,[string]$property.Value,($property.Value + 0.5),'NaN','Infinity',4294967296) }
        foreach ($value in $values) {
            $case = Copy-Case $baseline
            $case.docs.$section.$name = $value
            Reject-Case "$section-$name-invalid-$($checks.Count)" $case
        }
    }
}
foreach ($change in @(
    @{section='target';name='epoch';value=72}, @{section='target';name='layout';value=73}
    @{section='aMutated';name='nativeBreakCalls';value=0}, @{section='bMutated';name='nativeBreakCalls';value=0}
    @{section='aMutated';name='dungeonId';value=-99}, @{section='bMutated';name='dungeonId';value=-99}
    @{section='aRestored';name='nativeBreakCalls';value=1}, @{section='bRestored';name='nativeBreakCalls';value=2}
    @{section='bRestored';name='epoch';value=71}, @{section='aRestored';name='wire';value=$oldWire}
    @{section='aRestored';name='playerId';value=-99}, @{section='bRestored';name='pid';value=104}
    @{section='bRestored';name='targetId';value=14969313}, @{section='bRestored';name='targetInstance';value=0}
    @{section='aRestored';name='checkpointSha256';value=('A'*64)}, @{section='bRestored';name='dungeonId';value=0}
)) {
    $case = Copy-Case $baseline
    $case.docs.($change.section).($change.name) = $change.value
    Reject-Case "$($change.section)-$($change.name)-semantic" $case
}
Write-Case $baseline
[IO.File]::WriteAllBytes($checkpointPath, [byte[]](4,3,2,1))
try { Test-Case $baseline; Check-Case 'frozen-checkpoint-byte-corruption' $false }
catch { Check-Case 'frozen-checkpoint-byte-corruption' $true $_.Exception.Message }
[IO.File]::WriteAllBytes($checkpointPath, $payload)
$tokens = $null
$parseErrors = $null
$launcherAst = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $inputs 'run_real_play_probe.ps1'), [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count) { throw 'Launcher syntax is invalid.' }
$branches = @()
foreach ($entry in @(
    @('Assert-ProbeRecoveryRestartEvidence','$RecoveryRestart'),
    @('Assert-ProbeHostRestartEvidence','$HostRestart')
)) {
    $calls = @($launcherAst.FindAll({
        param($node)
        $node -is [Management.Automation.Language.CommandAst] -and $node.GetCommandName() -ceq $entry[0]
    }, $true))
    if ($calls.Count -ne 1) { throw "Expected one launcher validation call: $($entry[0])" }
    $parent = $calls[0].Parent
    while ($null -ne $parent -and -not (
        $parent -is [Management.Automation.Language.IfStatementAst] -and
        $parent.Clauses.Count -eq 1 -and $parent.Clauses[0].Item1.Extent.Text -ceq $entry[1])) {
        $parent = $parent.Parent
    }
    if ($null -eq $parent) { throw "Missing launcher mode guard: $($entry[1])" }
    $branches += $parent
}
$launcherProjection = [scriptblock]::Create(
    (($branches | Sort-Object { $_.Extent.StartOffset } | ForEach-Object { $_.Extent.Text }) -join "`n"))
$launcherSpans = @($branches | ForEach-Object {
    [ordered]@{start=$_.Extent.StartOffset;end=$_.Extent.EndOffset;source=$_.Extent.Text}
})
Copy-Item -LiteralPath $checkpointPath -Destination (Join-Path $work 'host-interruption-checkpoint.bin')
function Test-LauncherCase($Projection, $Case, [bool]$Mutation = $true, [int]$OwnerPid = 103) {
    Write-Case $Case
    $Case.host | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $work 'A-restarted\host-restart.json') -Encoding utf8
    $Case.client | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $work 'B\host-restart.json') -Encoding utf8
    @{checkpointSha256=$checkpointHash} | ConvertTo-Json |
        Set-Content -LiteralPath (Join-Path $work 'host-interruption.json') -Encoding utf8
    @{} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $work 'B\host-restart-offline.json') -Encoding utf8
    $run = $work
    $RecoveryRestart = $false
    $HostRestart = $true
    $HostRestartWorldMutation = $Mutation
    $hostRestartInterrupted = $true
    $hostRestartLaunched = $true
    $owners = @(
        [pscustomobject]@{Role='A';Interrupted=$true;Pid=101},
        [pscustomobject]@{Role='B';Interrupted=$false;Pid=102},
        [pscustomobject]@{Role='A';Interrupted=$false;Pid=$OwnerPid}
    )
    $gateState = @{pairCalls=0}
    # The pair contract has its own suite; execute the actual world validator here.
    function Assert-ProbeHostRestartEvidence {
        param($HostEvidence, $ClientEvidence, $HostBefore, $ClientBefore, $Offline, $Interruption)
        if ($HostEvidence.pid -ne $Case.host.pid -or $ClientEvidence.pid -ne $Case.client.pid) {
            throw 'LAUNCHER_PAIR_BINDING_INVALID'
        }
        $gateState.pairCalls++
    }
    & $Projection
    if ($gateState.pairCalls -ne 1) { throw 'LAUNCHER_PAIR_GATE_NOT_EXECUTED' }
}
try { Test-LauncherCase $launcherProjection $baseline; Check-Case 'launcher-world-valid-pair' $true }
catch { Check-Case 'launcher-world-valid-pair' $false $_.Exception.Message }
foreach ($change in @(
    @{section='target';name='epoch';value=72},
    @{section='aRestored';name='checkpointSha256';value=('A'*64)},
    @{section='bRestored';name='present';value=$false},
    @{section='bRestored';name='pid';value=104},
    @{section='bRestored';name='inputReady';value=$false},
    @{section='bMutated';name='nativeBreakCalls';value=0}
)) {
    $case = Copy-Case $baseline
    $case.docs.($change.section).($change.name) = $change.value
    $rejected = $false
    $message = ''
    try { Test-LauncherCase $launcherProjection $case } catch { $rejected = $true; $message = $_.Exception.Message }
    Check-Case "launcher-reject-$($change.section)-$($change.name)" $rejected $message
}
try { Test-LauncherCase $launcherProjection $case $false; Check-Case 'launcher-plain-host-does-not-require-world' $true }
catch { Check-Case 'launcher-plain-host-does-not-require-world' $false $_.Exception.Message }
try { Test-LauncherCase $launcherProjection $baseline $true 104; Check-Case 'launcher-reject-unowned-host' $false }
catch { Check-Case 'launcher-reject-unowned-host' $true $_.Exception.Message }
$missingWorld = $launcherProjection.ToString().Replace(
    'Assert-ProbeHostRestartWorld -Run $run -HostEvidence $hostEvidence -ClientEvidence $clientEvidence', '')
try {
    Test-LauncherCase ([scriptblock]::Create($missingWorld)) $case
    Check-Case 'executed-missing-world-gate-mutant' ($missingWorld -cne $launcherProjection.ToString())
} catch { Check-Case 'executed-missing-world-gate-mutant' $false $_.Exception.Message }
try {
    [IO.File]::WriteAllBytes($checkpointPath, [byte[]](9,9,9,9))
    $otherHash = (Get-FileHash -LiteralPath $checkpointPath).Hash
    $case = Copy-Case $baseline
    foreach ($section in @('target','aIntact','bIntact','aMutated','bMutated','aRestored','bRestored')) {
        $case.docs.$section.checkpointSha256 = $otherHash
    }
    Reject-Case 'world-checkpoint-must-match-restart-checkpoint' $case
    try {
        Test-LauncherCase $launcherProjection $case
        Check-Case 'launcher-rejects-self-consistent-different-world-checkpoint' $false
    } catch {
        Check-Case 'launcher-rejects-self-consistent-different-world-checkpoint' $true $_.Exception.Message
    }
} finally {
    [IO.File]::WriteAllBytes($checkpointPath, $payload)
}
$tools = @()
foreach ($name in @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp')) {
    $path = Join-Path $project "tools\sync_audit\bin\Debug\net8.0\$name.dll"
    Add-Type -Path $path
    $tools += [ordered]@{path=$path;sha256=(Get-FileHash -LiteralPath $path).Hash}
}
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayHostRestartWorld.cs')))
$method = @($tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
    $_.Identifier.ValueText -ceq 'InstallHostRestartWorldProbe'
})
if ($method.Count -ne 1) { throw 'Expected the actual native overload observer installer.' }
$harness = [IO.File]::ReadAllText((Join-Path $inputs 'HostRestartWorldObserverHarness.cs'))
Add-Type -TypeDefinition $harness.Replace('/* WORLD_OBSERVER */', $method[0].ToFullString())
foreach ($case in [HostRestartWorldObserverHarness]::Run()) {
    Check-Case ('observer-' + $case.Substring(5)) $case.StartsWith('PASS ')
}
$missingClient = $method[0].ToFullString().Replace(
    'observation.Patch(AccessTools.Method(typeof(MinorBreakable), "Break", Type.EmptyTypes),' +
    "`n" + '            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveHostRestartWorldBreak"));', '')
$mutant = $harness.Replace('RealPlayProbe','WorldObserverMutantProbe').Replace(
    'HostRestartWorldObserverHarness','WorldObserverMutantHarness').Replace('/* WORLD_OBSERVER */',
    $missingClient.Replace('RealPlayProbe','WorldObserverMutantProbe')).Replace('namespace HarmonyLib','namespace MutantHarmonyLib').
    Replace('using HarmonyLib','using MutantHarmonyLib').Replace('UnityEngine','MutantUnityEngine').
    Replace('MinorBreakable','MutantMinorBreakable')
Add-Type -TypeDefinition $mutant
$mutantCases = @([WorldObserverMutantHarness]::Run())
Check-Case 'compiled-missing-client-overload-mutant' ($missingClient -cne $method[0].ToFullString() -and
    @($mutantCases | Where-Object { $_ -like 'FAIL *' }).Count -gt 0) ($mutantCases -join '; ')
$revalidated = @()
foreach ($native in $NativeRuns) {
    $native = (Resolve-Path -LiteralPath $native).Path
    $result = Get-Content -LiteralPath (Join-Path $native 'result.json') -Raw | ConvertFrom-Json
    if ($result.status -cne 'PASS' -or $result.hostRestartWorldMutation -ne $true) { throw 'Native world audit is not PASS.' }
    $hostReceipt = Get-Content -LiteralPath (Join-Path $native 'A-restarted\host-restart.json') -Raw | ConvertFrom-Json
    $clientReceipt = Get-Content -LiteralPath (Join-Path $native 'B\host-restart.json') -Raw | ConvertFrom-Json
    Assert-ProbeHostRestartWorld -Run $native -HostEvidence $hostReceipt -ClientEvidence $clientReceipt
    $revalidated += [ordered]@{path=$native;resultSha256=(Get-FileHash -LiteralPath (Join-Path $native 'result.json')).Hash}
}
$failures = @($checks | Where-Object { -not $_.pass })
[ordered]@{status=$(if ($failures.Count) {'FAIL'} else {'PASS_OFFLINE_WORLD_RESTART_CONTRACT'})
    nativeUnityExecution=$false;checks=$checks.Count;failures=$failures.Count;cases=@($checks.ToArray())
    frozenInputs=$hashes;tools=$tools;launcherSpans=$launcherSpans;revalidatedNativeRuns=$revalidated} |
    ConvertTo-Json -Depth 14 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "HOST_WORLD_CONTRACT checks=$($checks.Count) failures=$($failures.Count) $out"
if ($failures.Count) {
    $failures | ForEach-Object { Write-Host ("FAIL " + $_.name + " " + $_.detail) }
    throw "Host world receipt contract failed. Evidence: $out"
}
