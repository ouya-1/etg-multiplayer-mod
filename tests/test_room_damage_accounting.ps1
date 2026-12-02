param([switch]$SkipMutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path $PSScriptRoot -Parent
$out = Join-Path $project ('build\room-damage-accounting-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
foreach ($path in @('src\EtgMultiplayerCombat.cs','src\EtgMultiplayerScoreboard.cs','src\EtgMultiplayerMod.cs',
    'src\EtgMultiplayerProtocol.cs','tests\RealPlayFullRun.cs','tests\RoomDamageAccountingTests.cs',
    'tests\test_room_damage_accounting.ps1')) {
    Copy-Item -LiteralPath (Join-Path $project $path) -Destination $out
}
$source = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerCombat.cs') -Raw
$template = Get-Content -LiteralPath (Join-Path $out 'RoomDamageAccountingTests.cs') -Raw
function Extract([string]$pattern) {
    $match = [regex]::Match($source, $pattern)
    if (-not $match.Success) { throw "Missing actual source: $pattern" }
    $match.Value
}
$parts = @()
foreach ($name in @('PlayerRunStats','DamageObservation','RoomLedgerShare','RoomLedgerEntry')) {
    $parts += Extract "(?ms)^        private sealed class $name\s*\{.*?^        \}"
}
foreach ($name in @('NetworkDamagePostfix','RecordRoomHit','RecordRoomKill','NoteEnemyDeathCredit',
    'FindRecordedParticipant','RecordEnemyRoomDeath','TryFindEnemy','RetireParticipantStats','MirrorParticipantHistory',
    'RoomLedgerKey','RoomLedgerFor','RoomShareFor',
    'WriteRunStatsRecord','WriteRunStatsShares','WriteRunStatsCard','WriteCardText','ReadCardText',
    'StatsShareCompare','RoomShareHash','ReadRunStatsRecord','CloneRunStats')) {
    $parts += Extract "(?ms)^        (?:private|public) (?:static )?\w+ $name\([^)]*\)\s*\{.*?^        \}"
}
foreach ($name in @('StatsShareSize','StatsMaxShares','StatsSharesSize','StatsRecordSize',
    'StatsIdentityOffset','StatsParticipationOffset','StatsSharesOffset','StatsCardOffset',
    'StatsMaxCardItems','StatsCardItemsSize','StatsCardItemsTextBytes','StatsCardResourceBytes',
    'StatsCardSize','StatsFlagDeparted','StatsFlagRetired')) {
    $parts += Extract "(?ms)^        private const \w+ $name = [^;]+;"
}
$parts += Extract '(?m)^        private readonly List<RoomLedgerShare> statsShareScratch = .*;'
$parts += Extract '(?m)^        private readonly Dictionary<int, HealthHaver> recordedRoomDeathBodies = .*;'
$parts += Extract '(?m)^        private int recordedRoomDeathFloor = -1;'
$capture = Extract '(?ms)^                DamageObservation state = new DamageObservation\(\);.*?^                observation = state;'
$parts += "private object CaptureDamage(HealthHaver health, EnemyState enemy, int slot, bool explicitCause, string source = null) { object observation = null; $capture return observation; }"
$mod = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerMod.cs') -Raw
$sweep = [regex]::Match($mod, '(?m)^                    if \(a != null\) RecordEnemyRoomDeath\(kv.Value, a.healthHaver, wasBoss\);')
if (-not $sweep.Success -or $mod.Contains('resolvedRoomSlot') -or $source.Contains('resolvedRoomSlot')) {
    throw 'Missing per-enemy room death sweep or ambient attribution remains.'
}
$parts += "private void SweepRoomDeath(EnemyState enemy) { var kv = new KeyValuePair<int, EnemyState>(0, enemy); AIActor a = enemy.actor; bool wasBoss = a.healthHaver.IsBoss; $($sweep.Value) }"
$deathFields = @('deathObserved','deathParticipant','roomDeathRecorded') | ForEach-Object {
    $field = [regex]::Match($mod, "(?m)^            public (?:bool|Guid) $_;")
    if (-not $field.Success) { throw "Missing death field $_" }
    $field.Value
}
$template = $template.Replace('/* ENEMY DEATH FIELDS */', ($deathFields -join "`n"))
$scoreboard = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerScoreboard.cs') -Raw
$card = [regex]::Match($scoreboard, '(?ms)^        private void BuildCardStats\([^)]*\)\s*\{.*?^        \}')
if (-not $card.Success) { throw 'Missing actual BuildCardStats.' }
$parts += $card.Value
$fullrun = Get-Content -LiteralPath (Join-Path $out 'RealPlayFullRun.cs') -Raw
$rows = [regex]::Match($fullrun, '(?ms)^    private static string\[\] FullRunSettlementRows\([^)]*\)\s*\{.*?^    \}')
if (-not $rows.Success -or -not $fullrun.Contains('FullRunSettlementRows(Field<IDictionary>("settlementStats"))')) {
    throw 'Missing frozen settlement evidence capture.'
}
$parts += $rows.Value
$protocol = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerProtocol.cs') -Raw
if ($protocol -notmatch 'public const byte Revision = 109;') { throw 'Current accounting fixture requires negotiated revision 109.' }
# The common hook must be the sole caller; remote inline/deferred paths would double count.
if ([regex]::Matches($source, '\bRecordRoomHit\(').Count -ne 2 -or
    $source -notmatch 'Instance.RecordRoomHit\(__instance, applied, observation.slot\);') {
    throw 'Room accounting must have exactly one observation-owned call site.'
}
$generated = $template.Replace('/* PRODUCT */', ($parts -join "`n"))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
function Run-Case([string]$name, [string]$text, [string]$expected = '') {
    $file = Join-Path $out "$name.cs"
    $exe = Join-Path $out "$name.exe"
    $text | Set-Content -LiteralPath $file -Encoding utf8BOM
    $compile = & $compiler /nologo /utf8output /langversion:5 "/out:$exe" $file 2>&1
    $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.txt") -Encoding utf8NoBOM
    if ($LASTEXITCODE -ne 0) { throw "Compile failed $name : $compile" }
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out "$name-output.txt") -Encoding utf8NoBOM
    if ($expected) {
        if ($exit -eq 0 -or -not ($output | Where-Object { $_.StartsWith("FAIL $expected") })) {
            throw "Mutation not detected: $name : $output"
        }
    } elseif ($exit -ne 0) { throw "Baseline failed: $output" }
    [ordered]@{ name = $name; exitCode = $exit; expectedFailure = $expected; output = $output }
}
$results = @((Run-Case 'baseline' $generated))
if (-not $SkipMutations) {
    $call = 'Instance.RecordRoomHit(__instance, applied, observation.slot);'
    $deathNote = Extract '(?ms)^        private void NoteEnemyDeathCredit\([^)]*\)\s*\{.*?^        \}'
    $mutations = @(
        @('missing-local', $call, "if (observation.slot > 0) $call", 'host room share matches total'),
        @('ambient-slot', $call, 'Instance.RecordRoomHit(__instance, applied, Instance.resolvedRoomSlot);', 'host room share matches total'),
        @('duplicate', $call, "$call $call", 'host room share matches total'),
        @('missing-unknown', $call, "if (observation.slot >= 0) $call", 'unknown damage still enters aggregate room ledger'),
        @('no-participant-share', 'share.damage += applied;', ';', 'host room share matches total'),
        @('frozen', ' || Instance.settlementFinalized', '', 'final settlement is immutable'),
        @('overflow-final-room', 'hasOverflow && written >= StatsMaxShares - 1',
            'written >= StatsMaxShares - 1 && i + 1 < statsShareScratch.Count',
            'room overflow stays within the reserved share region'),
        @('ordinary-as-boss', 'if (health.IsBoss) share.bossDamage += applied;',
            'share.bossDamage += applied;', 'boss subtotal excludes ordinary enemies in the same room'),
        @('missing-boss', 'if (health.IsBoss) share.bossDamage += applied;',
            ';', 'boss subtotal includes nonlethal damage without a kill'),
        @('kill-gated-card', 'bossDamage += share.bossDamage;', 'if (share.bosses > 0) bossDamage += share.bossDamage;',
            'card includes boss damage for a participant with no boss kill'),
        @('whole-room-card', 'bossDamage += share.bossDamage;', 'bossDamage += share.damage;',
            'card includes boss damage for a participant with no boss kill'),
        @('boss-wire-write', 'BitConverter.GetBytes((float)share.bossDamage)', 'BitConverter.GetBytes(0f)',
            'boss subtotal survives wire and clone'),
        @('boss-wire-read', 'share.bossDamage = bossDamage;', ';', 'boss subtotal survives wire and clone'),
        @('boss-clone', 'copy.bossDamage = share.bossDamage;', ';', 'boss subtotal survives wire and clone'),
        @('boss-overflow', 'otherBossDamage += share.bossDamage;', ';', 'all room and boss subtotals survive overflow'),
        @('boss-negative', ' || bossDamage < 0f', '', 'invalid boss subtotal rejects the record'),
        @('boss-nan', 'float.IsNaN(bossDamage)', 'false', 'invalid boss subtotal rejects the record'),
        @('boss-excess', ' || bossDamage > damage', '', 'invalid boss subtotal rejects the record'),
        @('empty-boss-bypass', ' && bossDamage == 0f', '', 'empty share cannot hide a boss subtotal'),
        @('null-room', 'if (stats.rooms[i] != null) statsShareScratch.Add(stats.rooms[i]);',
            'statsShareScratch.Add(stats.rooms[i]);', 'null room does not alter fixed capacity'),
        @('death-observer-missing', 'Instance.NoteEnemyDeathCredit(__instance, observation);', ';',
            'lethal damage keeps existing total kill accounting'),
        @('death-ambient-owner', 'enemy.deathParticipant = observation.participantId;',
            'enemy.deathParticipant = ParticipantForSlot(resolvedRoomSlot);',
            'lethal damage keeps existing total kill accounting'),
        @('death-alive', ' || !health.IsDead', '', 'one room event for a local hit'),
        @('death-already-dead', ' || observation.wasDead', '', 'damage to an already dead enemy grants no room kill'),
        @('death-overwrite', ' || enemy.deathObserved', '', 'nested lethal observations grant only one total kill'),
        @('death-rebuilt-body', '&& object.ReferenceEquals(recordedBody, health)', '&& false',
            'rebuilt enemy state cannot duplicate the same native body room death'),
        @('death-reused-id', '&& object.ReferenceEquals(recordedBody, health)', '&& true',
            'reused native id on a different body is a new room death'),
        @('death-floor-receipts', 'recordedRoomDeathBodies.Clear();', ';',
            'new floor clears previous body receipts'),
        @('death-state', ' || enemy != observation.enemy', '', 'replaced enemy state rejects an old observation'),
        @('death-world', ' || enemy.floor != hostFloorCounter', '', 'old floor death cannot reset body receipts'),
        @('death-history', 'participantHistory.TryGetValue(participant, out retired)',
            'participantHistory.TryGetValue(Guid.Empty, out retired)',
            'retired participant receives the late room kill instead of the replacement'),
        @('death-history-dirty', 'if (killer.retired) statsRetiredDirty = true;', ';',
            'late history credit schedules an updated retired snapshot'),
        @('death-revision', 'killer.revision++;', ';', 'room kill changes the participant revision'),
        @('death-unobserved', 'PlayerRunStats killer = enemy.deathObserved ?',
            'PlayerRunStats killer = true ?',
            'unobserved death never trusts an uncommitted identity'),
        @('total-legacy-duplicate', 'stats.damageDealt += applied;',
            'stats.damageDealt += applied; if (!observation.wasDead && __instance.IsDead) stats.kills++;',
            'lethal damage keeps existing total kill accounting'),
        @('total-missing', 'killer.kills++;', ';', 'lethal damage keeps existing total kill accounting'),
        @('total-identity-fallback', '&& ParticipantForSlot(observation.slot) == enemy.deathParticipant',
            '&& true', 'missing captured identity cannot fall back to current seat for a total kill'),
        @('total-retired', $deathNote, $deathNote.Replace(
            'FindRecordedParticipant(enemy.deathParticipant)',
            '(ParticipantForSlot(observation.slot) == enemy.deathParticipant ? FindRecordedParticipant(enemy.deathParticipant) : null)'),
            'late history credit schedules an updated retired snapshot'),
        @('callback-room-missing', $deathNote,
            $deathNote.Replace('RecordEnemyRoomDeath(enemy, health, health.IsBoss);', ';'),
            'lethal callback records room death before any sweep'),
        @('callback-room-duplicate', $deathNote,
            $deathNote.Replace('RecordEnemyRoomDeath(enemy, health, health.IsBoss);',
                'RecordEnemyRoomDeath(enemy, health, health.IsBoss); RecordRoomKill(RoomLedgerKey(health), health.IsBoss, killer);'),
            'lethal callback records room death before any sweep'),
        @('total-retired-dirty', $deathNote,
            $deathNote.Replace('if (killer.retired) statsRetiredDirty = true;', ';'),
            'retired total kill schedules its revised snapshot'),
        @('total-revision', $deathNote, $deathNote.Replace('killer.revision++;', ';'),
            'room kill changes the participant revision'),
        @('total-evidence-identity', $deathNote, $deathNote.Replace('health.GetInstanceID()', '0'),
            'death evidence joins native identity and is bounded by the enemy receipt')
    )
    foreach ($m in $mutations) {
        if (-not $generated.Contains($m[1])) { throw "Mutation anchor missing: $($m[0])" }
        $results += Run-Case $m[0] ($generated.Replace($m[1], $m[2])) $m[3]
    }
}
Get-ChildItem -LiteralPath $out -File | ForEach-Object {
    [ordered]@{ name = $_.Name; bytes = $_.Length; sha256 = (Get-FileHash -LiteralPath $_.FullName).Hash }
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8NoBOM
[ordered]@{ passed = $true; nativeUnityExecution = $false; uniqueCallSiteChecked = $true
    cases = $results; evidence = $out } | ConvertTo-Json -Depth 6 |
    Tee-Object -FilePath (Join-Path $out 'result.json')
