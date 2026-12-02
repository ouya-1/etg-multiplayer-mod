param([ValidateSet('None','ClientNative','ClientPublish','ReplayExploder','ReplayPassable','ReplayCollision',
    'ReplayChunk','ReplaySprite','CrackedSprite','CrackedCollision','GuardStatus','GuardKind',
    'FindRange','FindIdentity','PostfixGate','ProjectilePrefix','PublishDup','PublishTerminal',
    'IngressColumnStatus','ReplayStatus','ReplayTerminal','ReadFailOpen','ReplayCrackedVisual','NestedRestore','ReplayUnknown',
    'ColumnTerminalLatch','ColumnRegressionGate','ColumnRegressionCounter','ColumnRegressionClear','DeferBounded',
    'ReceiverRole','ReceiverProtocol','ReceiverKind','ReceiverStatus','ReceiverId','ReceiverFinite','ReceiverStaleTerminal',
    'ReceiverNewerTerminal','ReceiverRegression','ReceiverBacklog','ReceiverEpochStale','ReceiverFloorStale','ReceiverReset','AdjacentKind','ColumnKindCollision')]
    [string]$Mutation='None')
$ErrorActionPreference='Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project=Split-Path -Parent $PSScriptRoot
$out=Join-Path $project ('build/column-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff')+'-'+$Mutation)
$inputs=Join-Path $out 'inputs'
$null=New-Item -ItemType Directory -Path $inputs
$files=@('src/EtgMultiplayerEnvironment.cs','src/EtgMultiplayerEnvironmentColumns.cs','src/EtgMultiplayerProtocol.cs',
    'src/EtgMultiplayerCrestWire.cs','src/EtgMultiplayerKickableWire.cs','src/EtgMultiplayerFireplaceWire.cs','src/EtgMultiplayerPressureDoorWire.cs',
    'tests/ColumnTests.cs','tests/test_breakable_column.ps1')
foreach($relative in $files) {
    $dest=Join-Path $inputs ([IO.Path]::GetFileName($relative))
    Copy-Item -LiteralPath (Join-Path $project $relative) -Destination $dest
}
$envSource=[IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerEnvironment.cs')).Replace("`r`n","`n")
$colSource=[IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerEnvironmentColumns.cs')).Replace("`r`n","`n")
$protocol=[IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerProtocol.cs'))
$revision=[regex]::Match($protocol,'public const byte Revision = (\d+);').Groups[1].Value
if(-not $revision) { throw 'Missing protocol revision' }
$fixture=[IO.File]::ReadAllText((Join-Path $inputs 'ColumnTests.cs')).Replace('/*REVISION*/99',$revision)
# --- real product contracts must be present, else the test is measuring a stub ---
foreach($contract in @(
    'harmony.Patch(column,','GetMethod("BreakableColumnCollisionPrefix")',
    'GetMethod("BreakableColumnCollisionPostfix")',
    'typeof(BreakableColumn), "OnPreRigidbodyCollision"',
    'if (kind == EnvironmentColumn)','return ReplayColumnState(column, columnStatus);',
    'status > EnvironmentTriggered && !(kind == EnvironmentColumn && status == EnvironmentColumnCracked)',
    'kind > EnvironmentColumn','EnvironmentColumn = 12','EnvironmentColumnCracked = 6',
    'ClearColumnState();')) {
    if(-not $envSource.Contains($contract)) { throw "Missing column integration: $contract" }
}
$constants = [regex]::Matches($envSource,'(?m)^        private const byte EnvironmentColumn(?:Cracked)? = \d+;')
if ($constants.Count -ne 2) { throw 'Missing real column constants' }
$constantText = ($constants | ForEach-Object Value) -join "`r`n"
if ($Mutation -eq 'ColumnKindCollision') { $constantText=$constantText.Replace('EnvironmentColumn = 12','EnvironmentColumn = 8') }
$fixture=$fixture.Replace('// COLUMN_CONSTANTS_SOURCE',$constantText)
$wireInputs = [ordered]@{
    CrestDoorWire='CrestWire'; KickableWire='KickableWire'; FireplaceWire='FireplaceWire'; PressureDoorWire='PressureDoorWire'
    RatMazeWire='RatMazeWire'; RatBossRoomWire='RatBossRoomsWire'; RatTrapdoorWire='RatTrapdoorWire'
    CompatCustomChestWire='CompatCustomChest'; CompatChestReconnectWire='CompatChestReconnect'
    DemonFaceWaterWire='DemonFaceWaterWire'; TorchWire='TorchWire'
}
$specialized=foreach($class in $wireInputs.Keys) {
    $source=[IO.File]::ReadAllText((Join-Path $project "src/EtgMultiplayer$($wireInputs[$class]).cs"))
    $fields = @('EnvironmentKind')
    if ($class -in 'RatTrapdoorWire','CompatCustomChestWire','CompatChestReconnectWire') { $fields += 'Header' }
    if ($class -eq 'RatTrapdoorWire') { $fields += 'State' }
    $members=foreach ($field in $fields) {
        $declaration=[regex]::Match($source,"const (?:byte|int) $field = [^,;]+")
        if (!$declaration.Success) { throw "Missing real $class.$field" }
        "internal $($declaration.Value);"
    }
    if ($class -in 'RatTrapdoorWire','DemonFaceWaterWire','TorchWire') {
        $members += "internal static object Read(byte[] packet) { throw new NotSupportedException(`"$class is outside the column fixture.`"); }"
    }
    "private static class $class { $members }"
}
$fixture=$fixture.Replace('// SPECIALIZED_CONSTANTS_SOURCE',($specialized -join "`r`n"))
# --- extract the real sub-guard statement (single if) ---
$receiver=[regex]::Match($envSource,'(?ms)^        private void HandleEnvironmentState\(byte\[\] packet\)\s*\{.*?^        \}')
$guard=[regex]::Match($receiver.Value,'(?ms)^            if \(id <= 0 \|\| revision == 0\b.*?\) return;')
if(-not $guard.Success) { throw 'Missing HandleEnvironmentState guard' }
# --- extract the real column replay branch inside TryReplayEnvironmentState ---
$branch=[regex]::Match($envSource,'(?ms)^            if \(kind == EnvironmentColumn\)\r?\n            \{.*?^                return ReplayColumnState\(column, columnStatus\);\r?\n            \}')
if(-not $branch.Success) { throw 'Missing column replay branch' }
# --- extract real column-source members ---
$parts=[Collections.Generic.List[string]]::new()
foreach($pattern in @(
    '(?ms)^        private const int NativeColumnDefault.*?private const int NativeColumnDestroyed = 2;',
    '(?ms)^        private const int NativeColumnUnknown.*?;',
    '(?ms)^        private const float ColumnDestroyedHeightOffGround.*?;',
    '(?ms)^        private static readonly FieldInfo NativeColumnState =.*?;',
    '(?ms)^        private static readonly MethodInfo NativeColumnSpawnFlakes =.*?;',
    '(?ms)^        private long environmentColumnPublishes;.*?private long environmentColumnReadFailures;',
    '(?ms)^        private void ClearColumnState\(\)\r?\n        \{.*?^        \}',
    '(?ms)^        private static bool IsTankTreaderColumnProjectile.*?^        \}',
    '(?ms)^        public static bool BreakableColumnCollisionPrefix.*?^        \}',
    '(?ms)^        public static void BreakableColumnCollisionPostfix.*?^        \}',
    '(?ms)^        private static int ReadColumnState.*?^        \}',
    '(?ms)^        private static bool IsColumnTerminalStatus.*?^        \}',
    '(?ms)^        private static void WriteColumnState.*?^        \}',
    '(?ms)^        private void PublishColumnState.*?^        \}',
    '(?ms)^        private static BreakableColumn FindColumn.*?^        \}',
    '(?ms)^        private bool ReplayColumnState.*?^        \}',
    '(?ms)^        private void ReplayColumnCrackedVisual.*?^        \}',
    '(?ms)^        private void ReplayColumnDestroyed.*?^        \}',
    '(?ms)^        private static void SetColumnAreaPassable\(IntVector2 origin.*?^        \}',
    '(?ms)^        private static void SetColumnAreaPassable\(BreakableColumn column.*?^        \}')
) {
    $m=[regex]::Match($colSource,$pattern)
    if(-not $m.Success) { throw "Missing column member: $pattern" }
    $parts.Add($m.Value)
}
$columnSource=$parts -join "`r`n"
$guardText=$guard.Value
$guardText=$guardText -replace 'return;$', 'return false;'
$branchText=$branch.Value
# --- extract the real deferred/drain region (DeferEnvironmentReplay..DrainEnvironmentReplays) ---
$deferMatch=[regex]::Match($envSource,'(?ms)^        private void DeferEnvironmentReplay\(int id, byte\[\] packet\)\r?\n        \{.*?^        private void DrainEnvironmentReplays\(int budget\)\r?\n        \{.*?^        \}')
if(-not $deferMatch.Success) { throw 'Missing deferred/drain region' }
$deferText=$deferMatch.Value
foreach ($name in @('ClientRecoveryEnvironmentHeld','EnvironmentReplayAllowed')) {
    $method=[regex]::Match($envSource,"(?ms)^        private bool $name\(\)\s*\{.*?^        \}")
    if (!$method.Success) { throw "Missing real $name" }
    $deferText += "`n" + $method.Value
}
# --- extract the real publisher + receiver region (PublishEnvironmentState..HandleEnvironmentState) ---
$receiverMatch=[regex]::Match($envSource,'(?ms)^        private void PublishEnvironmentState\(EnvironmentState state, byte status, byte direction = 0\)\r?\n        \{.*?^        private void HandleEnvironmentState\(byte\[\] packet\)\r?\n        \{.*?^        \}')
if(-not $receiverMatch.Success) { throw 'Missing publisher/receiver region' }
$receiverText=$receiverMatch.Value
$fixtureMembers = [regex]::Match($envSource, '(?ms)^        private sealed class EnvironmentState\b.*?^        \}').Value
if (!$fixtureMembers) { throw 'Missing real EnvironmentState' }
$fixture=$fixture.Replace('// ENVIRONMENT_STATE_SOURCE', $fixtureMembers)
$trapRules=Join-Path $project 'src/EtgMultiplayerTrapAndFuseRules.cs'
# --- extract the real world-reset region (ClearEnvironmentState) ---
$clearMatch=[regex]::Match($envSource,'(?ms)^        private void ClearEnvironmentState\(\)\r?\n        \{.*?^        \}')
if(-not $clearMatch.Success) { throw 'Missing ClearEnvironmentState region' }
$clearText=$clearMatch.Value
if(-not $colSource.Contains('private static bool IsColumnTerminalStatus(byte kind, byte status)')) { throw 'Missing IsColumnTerminalStatus helper' }
if(-not $deferText.Contains('IsColumnTerminalStatus(kind, status)')) { throw 'DrainEnvironmentReplays does not latch column terminal states' }
# --- apply the negative mutation to the real extracted text ---
$from='';$to='';$expected=''
switch($Mutation) {
    ClientNative { $from='if (!IsTankTreaderColumnProjectile(otherRigidbody.name)) return true;'+"`n"+'            return false;';$to='return true;';$expected='FAIL: client suppresses native transition' }
    ClientPublish { $from='if (column == null || !sessionStarted || IsClient) return;';$to='if (column == null || !sessionStarted) return;';$expected='FAIL: client publish is gated' }
    ReplayExploder { $from='BreakableChunk chunk = column.GetComponent<BreakableChunk>();';$to='Exploder.Explode(Vector2.zero, null, Vector2.zero); BreakableChunk chunk = column.GetComponent<BreakableChunk>();';$expected='FAIL: destroyed replay NEVER replays Exploder authority' }
    ReplayPassable { $from='SetColumnAreaPassable(column);';$to='';$expected='FAIL: destroyed replay clears occupancy' }
    ReplayCollision { $from='if (column.specRigidbody != null) column.specRigidbody.enabled = false;';$to='';$expected='FAIL: destroyed replay disables collision' }
    ReplayChunk { $from='if (chunk != null) chunk.Trigger(false, (Vector3)column.transform.position);';$to='';$expected='FAIL: destroyed replay triggers chunk' }
    ReplaySprite { $from='column.sprite.SetSprite(column.destroyedSprite);';$to='';$expected='FAIL: destroyed replay swaps sprite' }
    CrackedSprite { $from='column.sprite.SetSprite(column.damagedSprite);';$to='';$expected='FAIL: cracked replay swaps sprite' }
    CrackedCollision { $from='if (status == EnvironmentColumnCracked)';$to='if (false)';$expected='FAIL: cracked replay swaps sprite' }
    GuardStatus { $from='status > EnvironmentTriggered && !(kind == EnvironmentColumn && status == EnvironmentColumnCracked)';$to='status > EnvironmentTriggered';$expected='FAIL: cracked column accepted' }
    GuardKind { $from='kind < EnvironmentMinor || kind > EnvironmentColumn';$to='kind < EnvironmentMinor || kind > EnvironmentDragunBridge';$expected='FAIL: cracked column accepted' }
    FindRange { $from='if (((Vector2)column.transform.position - position).sqrMagnitude > 64f) continue;';$to='';$expected='FAIL: far column outside bound not matched' }
    FindIdentity { $from='if (EnvironmentId(EnvironmentColumn, column) == id) return column;';$to='return column;';$expected='FAIL: far column outside bound not matched' }
    PostfixGate { $from='plugin.PublishColumnState(__instance);';$to=';';$expected='FAIL: host publishes cracked exactly once' }
    ProjectilePrefix { $from='if (string.IsNullOrEmpty(name)) return false;';$to='if (true) return false;';$expected='FAIL: host publishes cracked exactly once' }
    PublishDup { $from='if (entry.revision != 0 && entry.lastStatus == status && status != EnvironmentBroken) return;';$to='';$expected='FAIL: duplicate unchanged hit does not republish' }
    PublishTerminal { $from='if (entry.destroyed) return;';$to='';$expected='FAIL: destroyed terminal does not republish' }
    IngressColumnStatus { $from='|| (kind == EnvironmentColumn && status != EnvironmentColumnCracked && status != EnvironmentBroken)';$to='';$expected='FAIL: invalid column status rejected at ingress' }
    ReplayStatus { $from='if (status != EnvironmentColumnCracked && status != EnvironmentBroken) return false;';$to='';$expected='FAIL: invalid replay status rejected' }
    ReplayTerminal { $from='if (ReadColumnState(column) == NativeColumnDestroyed) return;';$to='';$expected='FAIL: duplicate destroyed replay re-triggers chunk' }
    ReadFailOpen { $from='if (value < NativeColumnDefault || value > NativeColumnDestroyed) return NativeColumnUnknown;';$to='if (value < NativeColumnDefault) return NativeColumnDefault;';$expected='FAIL: invalid m_state fails closed' }
    ReplayCrackedVisual { $from='NativeColumnSpawnFlakes.Invoke(column, null);';$to=';';$expected='FAIL: cracked replay spawns authored flakes' }
    ReplayUnknown { $from='if (ReadColumnState(column) == NativeColumnUnknown) return false;';$to='';$expected='FAIL: invalid m_state rejects cracked replay' }
    NestedRestore { $from='finally { replayingEnvironment = previousReplayFlag; }';$to='finally { replayingEnvironment = false; }';$expected='FAIL: nested replay restores previous flag' }
    ColumnTerminalLatch { $from='if (kind == EnvironmentColumn)'+"`n"+'                return status == EnvironmentColumnCracked || status == EnvironmentBroken;';$to='return false;';$expected='FAIL: unresolved cracked state is latched until resolution' }
    ColumnRegressionGate { $from='if (kind == EnvironmentColumn && old.destroyed && status == EnvironmentColumnCracked)';$to='if (false)';$expected='FAIL: newer cracked after broken does not regress ledger' }
    ColumnRegressionCounter { $from='environmentColumnRegressions++;';$to=';';$expected='FAIL: rejected regression packet is counted' }
    ColumnRegressionClear { $from='environmentColumnRegressions = 0;';$to=';';$expected='FAIL: world reset clears rejection counter' }
    DeferBounded { $from='if (!pendingEnvironmentReplays.ContainsKey(id) && pendingEnvironmentReplays.Count >= EnvironmentIndexCapacity) return;';$to='if (false) return;';$expected='FAIL: deferred admission stays bounded' }
    ReceiverRole { $from='if (!IsClient || (packet.Length != EnvironmentPacketSize';$to='if ((packet.Length != EnvironmentPacketSize';$expected='FAIL: receiver ignores host-role packets' }
    ReceiverProtocol { $from='|| packet[7] != ProtocolRevision) return;';$to=') return;';$expected='FAIL: receiver rejects foreign protocol revision' }
    ReceiverKind { $from=' || kind > EnvironmentColumn';$to='';$expected='FAIL: receiver rejects out-of-range kind' }
    ReceiverStatus { $from='|| (kind == EnvironmentColumn && status != EnvironmentColumnCracked && status != EnvironmentBroken)';$to='';$expected='FAIL: receiver rejects wrong column status' }
    ReceiverId { $from='if (id <= 0 || revision == 0';$to='if (revision == 0';$expected='FAIL: receiver rejects nonpositive id' }
    ReceiverFinite { $from='if (!IsFinite(position.x) || !IsFinite(position.y) || float.IsNaN(hitPoints) || float.IsInfinity(hitPoints)) return;';$to='if (false) return;';$expected='FAIL: receiver rejects non-finite fields' }
    ReceiverStaleTerminal { $from='if (unchecked((int)(revision - old.revision)) <= 0)';$to='if (false)';$expected='FAIL: stale non-terminal revision does not override newer state' }
    ReceiverNewerTerminal { $from='ClearPendingEnvironmentReplay(id);'+"`n"+'            environmentStates[id] = state;';$to='environmentStates[id] = state;';$expected='FAIL: newer revision clears the stale deferred replay' }
    ReceiverRegression { $from='environmentColumnRegressions++;'+[char]10+'                    return;';$to='return;';$expected='FAIL: rejected regression packet is counted' }
    ReceiverBacklog { $from='if (!pendingEnvironmentReplays.ContainsKey(id) && pendingEnvironmentReplays.Count >= EnvironmentIndexCapacity) return;';$to='';$expected='FAIL: deferred admission stays bounded' }
    ReceiverEpochStale { $from='if (pendingEpoch != sessionEpoch || pendingFloor != myFloor)';$to='if (pendingFloor != myFloor)';$expected='FAIL: drain drops replays from a previous session epoch' }
    ReceiverFloorStale { $from='if (pendingEpoch != sessionEpoch || pendingFloor != myFloor)';$to='if (pendingEpoch != sessionEpoch)';$expected='FAIL: drain drops replays from a previous floor' }
    ReceiverReset { $from='pendingEnvironmentReplays.Clear();';$to='';$expected='FAIL: world reset clears deferred replays' }
    AdjacentKind { $from='return status == EnvironmentBroken && kind >= EnvironmentMinor && kind <= EnvironmentObject;';$to='return false;';$expected='FAIL: ordinary object break also latches until resolution' }
}
if($Mutation -eq 'ColumnKindCollision') {
    $expected='FAIL: column does not collide with specialized routes'
} elseif($Mutation -ne 'None') {
    if(-not $from) { throw "Mutation anchor missing: $Mutation" }
    if($Mutation -like 'Receiver*' -and $receiverText.Contains($from)) { $receiverText=$receiverText.Replace($from,$to) }
    elseif($columnSource.Contains($from)) { $columnSource=$columnSource.Replace($from,$to) }
    elseif($guardText.Contains($from)) { $guardText=$guardText.Replace($from,$to) }
    elseif($branchText.Contains($from)) { $branchText=$branchText.Replace($from,$to) }
    elseif($deferText.Contains($from)) { $deferText=$deferText.Replace($from,$to) }
    elseif($receiverText.Contains($from)) { $receiverText=$receiverText.Replace($from,$to) }
    elseif($clearText.Contains($from)) { $clearText=$clearText.Replace($from,$to) }
    else { throw "Missing mutation anchor $Mutation" }
}
$fixture=$fixture.Replace('// HANDLE_GUARD_SOURCE',$guardText)
$fixture=$fixture.Replace('// COLUMN_BRANCH_SOURCE',$branchText)
$fixture=$fixture.Replace('// COLUMN_SOURCE',$columnSource)
$fixture=$fixture.Replace('// DEFER_DRAIN_SOURCE',$deferText)
$fixture=$fixture.Replace('// PUBLISHER_RECEIVER_SOURCE',$receiverText)
$fixture=$fixture.Replace('// CLEAR_SOURCE',$clearText)
[IO.File]::WriteAllText((Join-Path $out 'ColumnTests.cs'),$fixture)
$csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe=Join-Path $out 'column.exe'
$compile=& $csc /nologo /utf8output /langversion:5 "/out:$exe" (Join-Path $out 'ColumnTests.cs') $trapRules 2>&1
$compile|Set-Content -LiteralPath (Join-Path $out 'compile.txt') -Encoding utf8
if($LASTEXITCODE -ne 0) { $compile|Write-Output;throw "Column fixture compile failed: $out" }
$result=& $exe 2>&1
$exit=$LASTEXITCODE
$result|Set-Content -LiteralPath (Join-Path $out 'result.txt') -Encoding utf8
$pass=if($Mutation -eq 'None') { $exit -eq 0 } else { $exit -ne 0 -and ($result -join "`n").Contains($expected) }
[ordered]@{pass=$pass;mutation=$Mutation;expected=$expected;nativeUnityExecution=$false;exitCode=$exit;revision=[int]$revision}|
    ConvertTo-Json|Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
if(-not $pass) {
    $result|Write-Output
    Write-Output ("FAIL " + $Mutation + " expected=" + $expected + " evidence=" + $out)
    exit 1
}
$result|Write-Output
Write-Output "PASS $Mutation evidence=$out"
