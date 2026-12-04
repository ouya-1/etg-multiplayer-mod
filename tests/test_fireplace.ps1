param(
    [ValidateSet('None','EarlyReplay','NativeClient','Supersession','Range','Scope','World','Duplicate','Reserved',
        'PendingAck','LedgerCommit','QueueEpoch','QueueFloor','QueueGeneration','QueueDispatch','StaleLedger',
        'DiagnosticMissing','DiagnosticTxn','DiagnosticThrottle','DiagnosticThrow',
        'PositionWaitMissing','PositionWaitRadius','PositionWaitDeadline','PositionWaitCount',
        'PositionWaitFlight','PositionWaitBudget','RetryPretendApplied','RetryRequeueBusy','RetryRejectMissing','RetryNeverReadmit','RetryCacheLost')]
    [string]$Mutation = 'None',
    [switch]$ExpectStaleRegression
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\fireplace-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $Mutation)
$inputs = Join-Path $out 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$files = @('src/EtgMultiplayerFireplace.cs','src/EtgMultiplayerFireplaceWire.cs','src/EtgMultiplayerProtocol.cs',
    'src/EtgMultiplayerEnvironment.cs','src/EtgMultiplayerTransactionLedger.cs','tests/FireplaceTests.cs','tests/test_fireplace.ps1')
$manifest = foreach ($relative in $files) {
    $source = Join-Path $project $relative
    $dest = Join-Path $inputs ([IO.Path]::GetFileName($source))
    Copy-Item -LiteralPath $source -Destination $dest
    [ordered]@{ path=$relative; sha256=(Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash }
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8
$source = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerFireplace.cs')).Replace("`r`n","`n")
$wire = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerFireplaceWire.cs')).Replace("`r`n","`n")
$envSource = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerEnvironment.cs')).Replace("`r`n","`n")
$protocol = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerProtocol.cs'))
$revision = [regex]::Match($protocol, 'public const byte Revision = (\d+);').Groups[1].Value
if (-not $revision) { throw 'Product protocol revision missing' }
$fixture = [IO.File]::ReadAllText((Join-Path $inputs 'FireplaceTests.cs')).Replace('/*REVISION*/98', $revision)
$queue = [Collections.Generic.List[string]]::new()
foreach ($name in @('PendingEnvironmentRequest','HostEnvironmentQueue')) {
    $definition = [regex]::Match($envSource, "(?ms)^        private sealed class $name\r?\n        \{.*?^        \}")
    if (-not $definition.Success) { throw "Missing product queue class: $name" }
    $queue.Add($definition.Value)
}
$queueFields = [regex]::Match($envSource, '(?ms)^        private readonly List<HostEnvironmentQueue>.*?(?=^        private const byte MsgEnvironmentAck)')
if (-not $queueFields.Success) { throw 'Missing product queue fields' }
$queue.Add($queueFields.Value)
foreach ($name in @('HandleEnvironmentRequest','TickHostEnvironmentRequests','HostEnvironmentQueueFor',
    'ApplyEnvironmentRequest','EnvironmentRequestAnswersWithoutWork','ReplyEnvironmentTerminalState','EnvironmentIndexedTerminal')) {
    $method = [regex]::Match($envSource, "(?ms)^        private [^\r\n]*\b$name\([^\r\n]*\)\r?\n        \{.*?^        \}")
    if (-not $method.Success) { throw "Missing product queue method: $name" }
    $queue.Add($method.Value)
}
$miss = [regex]::Match($envSource, '(?m)^\s*environmentIndexMissingUntil\[id\] = Time\.unscaledTime \+ EnvironmentMissingCacheSeconds;')
if (!$miss.Success) { throw 'Missing production negative cache deadline' }
$queue.Add('private void RecordEnvironmentMiss(int id) { ' + $miss.Value + ' }')
$queueSource = $queue -join "`r`n"
foreach ($contract in @('InstallFireplaceHooks(harmony);','TickFireplaces(dt);','ClearFireplaces();',
    'HandleFireplaceState(packet);','byte answer = ApplyFireplaceRequest(request.packet, request.slot,',
    'queue.connection.environmentLedger.Update(request.txn, answer);',
    'fireplaceValue.Slot != connection.assignedSlot',
    'EnvironmentRequestAnswersWithoutWork(id, kind)')) {
    if (-not $envSource.Contains($contract)) { throw "Missing fireplace integration: $contract" }
}
$pendingAck = [regex]::Match($queueSource, 'ledger\.Admit\(txn, (EnvironmentAckBusy)\);')
if (!$pendingAck.Success) { throw 'Missing busy ledger admission for queued fireplace work' }
$fireplaceDispatch = [regex]::Match($queueSource, '(?ms)^                else if \(request\.packet\[25\] == FireplaceWire\.EnvironmentKind\)\n.*?^                \}').Value
if (!$fireplaceDispatch) { throw 'Missing real fireplace queue dispatch' }
$constants = @(
    foreach ($name in @('EnvironmentPacketSize','EnvironmentFlipDirectionOffset','EnvironmentMinor','EnvironmentMajor','EnvironmentTableSpawn',
        'EnvironmentTrap','EnvironmentChest','EnvironmentDamaged','EnvironmentFlipRequest','EnvironmentTrapRequest',
        'EnvironmentAckApplied','EnvironmentAckTerminal','EnvironmentAckUnknown','EnvironmentAckBusy','EnvironmentLedgerRetryable',
        'EnvironmentRequestTotalTimeout','EnvironmentObject','EnvironmentBroken','EnvironmentOpened','EnvironmentMissingCacheSeconds',
        'EnvironmentSourceHostRequest')) {
        $constant = [regex]::Match($envSource, "(?m)^        private const \w+ $name = [^;]+;").Value
        if (!$constant) { throw "Missing real $name" }
        $constant
    }
    foreach ($entry in @(@('BigShotgun','BigShotgunEnvironmentKind'), @('TruthChest','EnvironmentTruthChestUnsealed'),
        @('CursePots','EnvironmentCursePot'), @('HangingInteraction','EnvironmentHangingRequest'),
        @('ChestCarrySource','EnvironmentChestCarried'))) {
        $product = [IO.File]::ReadAllText((Join-Path $project "src/EtgMultiplayer$($entry[0]).cs"))
        $constant = [regex]::Match($product, "(?m)^        private const byte $($entry[1]) = [^;]+;").Value
        if (!$constant) { throw "Missing real $($entry[1])" }
        $constant
    }
)
$fixture = $fixture.Replace('// QUEUE_CONSTANTS_SOURCE', ($constants -join "`n"))
$dependencies = foreach ($name in 'PacketSlice','CrestWire','CrestOfferingWire','KickableWire','RatMazeWire','RatTrapdoorWire','TorchWire','DemonFaceWaterWire') {
    $filename = "EtgMultiplayer$name.cs"
    $copy = Join-Path $inputs $filename
    Copy-Item -LiteralPath (Join-Path $project "src/$filename") -Destination $copy
    $copy
}
$from = ''; $to = ''; $expected = ''
switch ($Mutation) {
    EarlyReplay { $from='FindFireplaceBinding(__instance) == null'; $to='false'; $expected='FAIL: early switch sends no request' }
    NativeClient { $from='!plugin.IsClient || plugin.replayingFireplace'; $to='true'; $expected='FAIL: client native actions do not mutate authority' }
    Supersession { $from='&& (next.Flags & previous.Flags) == previous.Flags'; $to=''; $expected='FAIL: irreversible flags cannot regress' }
    Range { $from='binding.fireplace.GetDistanceToPoint(position) >= 1f'; $to='binding.fireplace.GetDistanceToPoint(position) > 1f'; $expected='FAIL: strict native range boundary' }
    Scope { $from='finally { replayingFireplace = before; }'; $to='finally { }'; $expected='FAIL: successful replay releases authority scope' }
    World { $from='gm.Dungeon == binding.dungeon'; $to='true'; $expected='FAIL: old binding cannot execute in a new dungeon' }
    Duplicate { $from='terminal.value.Flags & ~FireplaceNativeFlags(binding)'; $to='terminal.value.Flags'; $expected='FAIL: duplicates never repeat native side effects' }
    Reserved { $from='for (int i = 27; i < Size; i++) if (packet[i] != 0) return false;'; $to=''; $expected='FAIL: invalid wire field 27' }
    PendingAck { $from=$pendingAck.Value; $to='ledger.Admit(txn, fireplace ? EnvironmentAckApplied : EnvironmentAckBusy);'; $expected='FAIL: queued duplicate cannot acknowledge execution' }
    RetryPretendApplied { $from='answer == EnvironmentAckBusy ? EnvironmentLedgerRetryable : answer'; $to='EnvironmentAckApplied'; $expected='FAIL: generic miss returns wire Busy and stores only internal Retryable' }
    RetryRequeueBusy { $from='known != EnvironmentLedgerRetryable &&'; $to='known != EnvironmentLedgerRetryable && known != EnvironmentAckBusy &&'; $expected='FAIL: generic in-flight duplicate cannot requeue' }
    RetryRejectMissing { $from='known != EnvironmentLedgerRetryable &&'; $to=''; $expected='FAIL: cached miss does not queue another lookup or settle the serial' }
    RetryNeverReadmit { $from='if (pendingHostEnvironmentCount >= PendingHostRequestCapacity'; $to='if (known == EnvironmentLedgerRetryable) return; if (pendingHostEnvironmentCount >= PendingHostRequestCapacity'; $expected='FAIL: same retryable serial requeues after lookup can resolve it' }
    RetryCacheLost { $from='Time.unscaledTime + EnvironmentMissingCacheSeconds;'; $to='Time.unscaledTime;'; $expected='FAIL: index miss is cached for exactly 0.5s' }
    LedgerCommit { $from='queue.connection.environmentLedger.Update(request.txn, answer);'; $to=''; $expected='FAIL: completed duplicate returns committed ledger result' }
    QueueEpoch { $from='request.epoch != sessionEpoch'; $to='false'; $expected='FAIL: queued stale identity rejected epoch' }
    QueueFloor { $from='request.floor != hostFloorCounter'; $to='false'; $expected='FAIL: queued stale identity rejected floor' }
    QueueGeneration { $from='queue.connection.connectionGeneration != request.connectionGeneration'; $to='false'; $expected='FAIL: queued stale identity rejected generation' }
    QueueDispatch {
        $from=[regex]::Match($queueSource, 'byte answer = ApplyFireplaceRequest\(request.packet, request.slot,\s*Time.unscaledTime - request.receivedAt < FireplacePositionWaitSeconds\);').Value
        $to='byte answer = EnvironmentAckApplied;'; $expected='FAIL: queued request uses fireplace native dispatcher'
    }
    StaleLedger { $from='queue.connection.environmentLedger.Update(request.txn, EnvironmentAckUnknown);'; $to=''; $expected='FAIL: stale request duplicate remains terminal' }
    DiagnosticMissing { $from='EnvironmentLogThrottled("fireplace-reject-" + reason,'; $to='DiscardDiagnostic("fireplace-reject-" + reason,'; $expected='FAIL: diagnostic identifies exact rejected request' }
    DiagnosticTxn { $from='+ " txn=" + value.Sequence'; $to='+ " txn=" + value.Id'; $expected='FAIL: diagnostic identifies exact rejected request' }
    DiagnosticThrottle { $from='"fireplace-reject-" + reason,'; $to='"fireplace-reject-" + reason + value.Sequence,'; $expected='FAIL: diagnostic throttle key excludes transaction' }
    DiagnosticThrow { $from='catch (Exception) { /* Diagnostics cannot change the rejection or native state. */ }'; $to='catch (Exception) { throw; }'; $expected='log unavailable' }
    PositionWaitMissing { $from='if (waitForPosition) return EnvironmentAckBusy;'; $to=''; $expected='FAIL: outdated range retains original queued action without success' }
    PositionWaitRadius { $from='if (waitForPosition) return EnvironmentAckBusy;'; $to='if (waitForPosition) return EnvironmentAckApplied;'; $expected='FAIL: outdated range retains original queued action without success' }
    PositionWaitDeadline { $from='Time.unscaledTime - request.receivedAt < FireplacePositionWaitSeconds'; $to='true'; $expected='FAIL: waiting action revalidates or expires range' }
    PositionWaitCount {
        $from=[regex]::Match($fireplaceDispatch, 'queue.requests.Enqueue\(request\);\r?\n                        pendingHostEnvironmentCount\+\+;').Value
        $to='queue.requests.Enqueue(request);'; $expected='FAIL: outdated range retains original queued action without success'
    }
    PositionWaitFlight { $from='queue.connection.environmentInFlight++;'; $to=''; $expected='FAIL: outdated range retains original queued action without success' }
    PositionWaitBudget { $from='Math.Min(HostEnvironmentRequestsPerFrame, pendingHostEnvironmentCount)'; $to='HostEnvironmentRequestsPerFrame'; $expected='FAIL: waiting request checked at most once per frame' }
}
if ($Mutation -ne 'None') {
    if (-not $from) { throw "Mutation anchor missing: $Mutation" }
    if ($source.Contains($from)) { $source=$source.Replace($from,$to) }
    elseif ($wire.Contains($from)) { $wire=$wire.Replace($from,$to) }
    elseif ($Mutation -in 'LedgerCommit','PositionWaitCount','PositionWaitFlight' -and $fireplaceDispatch.Contains($from)) {
        $queueSource=$queueSource.Replace($fireplaceDispatch,$fireplaceDispatch.Replace($from,$to))
    }
    elseif ($queueSource.Contains($from)) { $queueSource=$queueSource.Replace($from,$to) }
    else { throw "Mutation anchor missing: $Mutation" }
}
$fixture = $fixture.Replace('// QUEUE_SOURCE', $queueSource)
[IO.File]::WriteAllText((Join-Path $out 'Fireplace.cs'),$source)
[IO.File]::WriteAllText((Join-Path $out 'FireplaceWire.cs'),$wire)
[IO.File]::WriteAllText((Join-Path $out 'FireplaceTests.cs'),$fixture)
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $out 'fireplace.exe'
$compile = & $csc /nologo /utf8output /langversion:5 "/out:$exe" (Join-Path $out 'Fireplace.cs') (Join-Path $out 'FireplaceWire.cs') (Join-Path $out 'FireplaceTests.cs') (Join-Path $inputs 'EtgMultiplayerTransactionLedger.cs') @dependencies 2>&1
$compile | Set-Content -LiteralPath (Join-Path $out 'compile.txt') -Encoding utf8
if ($LASTEXITCODE -ne 0) { $compile | Write-Output; throw "Fireplace fixture compile failed: $out" }
$result = & $exe 2>&1
$exit = $LASTEXITCODE
$result | Set-Content -LiteralPath (Join-Path $out 'result.txt') -Encoding utf8
if ($ExpectStaleRegression) { $expected = 'FAIL: stale request duplicate remains terminal' }
$pass = if ($Mutation -eq 'None' -and -not $ExpectStaleRegression) { $exit -eq 0 } else { $exit -ne 0 -and ($result -join "`n").Contains($expected) }
[ordered]@{ pass=$pass; mutation=$Mutation; expected=$expected; expectedRegression=[bool]$ExpectStaleRegression; nativeUnityExecution=$false; exitCode=$exit; revision=[int]$revision } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
if (-not $pass) { $result | Write-Output; throw "Fireplace test failed: $out" }
$result | Write-Output
Write-Output "PASS $Mutation evidence=$out"
