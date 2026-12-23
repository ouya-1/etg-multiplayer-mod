#requires -Version 7.0
# Use the agreed pre-move commit for -Before if another track changes the freeze.
param(
    [Parameter(Mandatory)][ValidateSet('D0','D1','D2','D3','D4','D5','D6','D7','D8','T3')][string]$Batch,
    [ValidatePattern('^[0-9a-f]{8,40}$')][string]$Before = $(if ($Batch -eq 'T3') { '112eb3a7' } else { '659b62003098620c2e18b3b3817a95f464e24ab9' }),
    [switch]$PathsOnly,
    [switch]$PreMove
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if ($Batch -eq 'T3') {
    . (Join-Path $PSScriptRoot 'test_input_index.ps1')
    # The freeze is flat under ItemsAndOther. Do not use the new selector to derive expected order.
    [string[]]$freeze = @(git -C $project ls-tree -r --name-only $Before -- src | Where-Object { $_ -match '\.cs$' })
    if ($LASTEXITCODE -or $freeze.Count -ne 881) { throw "Expected 881 sources at $Before, found $($freeze.Count)" }
    [Array]::Sort($freeze, [StringComparer]::Ordinal)
    $expected = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($path in $freeze) {
        if (!$expected.Add([IO.Path]::GetFileName($path))) { throw "Duplicate source leaf at $Before in $path" }
    }
    $current = @(Get-EtgmSourceFile (Join-Path $project 'src'))
    foreach ($file in $current) {
        if (!$expected.Remove($file.Name)) { throw "Unexpected source leaf: $($file.Name)" }
    }
    if ($expected.Count) { throw "Missing source leaves: $($expected -join ', ')" }
    $rootCount = 0
    for ($i = 0; $i -lt $freeze.Count; $i++) {
        $actualPath = [IO.Path]::GetRelativePath($project, $current[$i].FullName).Replace('\','/')
        if (![StringComparer]::Ordinal.Equals([IO.Path]::GetFileName($freeze[$i]), $current[$i].Name)) {
            throw "T3 compile order at $i expected=$($freeze[$i]) got=$actualPath"
        }
        if ($actualPath -match '^src/Gameplay/ItemsAndOther/[^/]+\.cs$') { $rootCount++ }
    }
    if (!$PreMove -and $rootCount) { throw "T3 ItemsAndOther root still has $rootCount sources; use -PreMove before Wave 2 completes" }
    if ($PathsOnly) { $current.FullName; return }
    "T3 PASS before=$Before all=$($current.Count) missing=0 extra=0 duplicates=0 logicalOrderDrift=0 root=$rootCount preMove=$PreMove"
    return
}
$shared = @{Mod='Runtime'; MasteryHiddenFloor='Runtime'; World='World'; Session='Session'; Protocol='Networking'}
$trackC = 'Environment','Weapons','ActiveEffects','Goop','Projectiles','Currency'
$folders = @{ D2='Networking'; D3='Session'; D4='World'; D5='Presentation'; D6='Gameplay/Combat'; D7='Gameplay/ItemsAndOther' }
$diagnostics = '^(Performance|Perf|Profil|Diagnostic|Debug|Trace|Log|Telemetry|Metrics|Audit|Probe|Benchmark)|(Diagnostics|Telemetry|Profiler|Logging|Metrics)$'
# First match wins; strip only the exact product prefix.
function Get-Batch([string]$key) {
    if ($key -cin $trackC) { return 'C' }
    if ($key -cin $shared.Keys) { return 'D8' }
    if ($key -cmatch $diagnostics) { return 'D1' }
    switch -CaseSensitive -Regex ($key) {
        '^(Mod(Bootstrap|Config|Frame|Startup|MainLoop)|Plugin(Startup|Config|Runtime)|Startup|Bootstrap|Runtime|Harmony|Patch(Install|Inventory|Contract)|Frame(Work|Phase|Budget)|BuildInfo)' { return 'D1' }
        '^(Steam|Udp|Transport|Network|NetTransport|Packet|Protocol|Dispatch|Envelope|Serialization|Wire|CompatWireMap|SimplePacket|ConnectionWire)|(Wire|Packet|Packets|Codec|Envelope|Protocol|Transport|Dispatch)$' { return 'D2' }
        '^(ModNetworkHeartbeat|ModSession|ModLobby|ModLifecycle|ModClientLifecycle|ModRecovery|Session|Lobby|Identity|Participant|Connection|Peer|Reconnect|MidRunJoin|ClientRecovery|Recovery|HostCheckpoint|Checkpoint|Resume|Settlement|Lifecycle|Rescue|SeatAssignment|Difficulty)' { return 'D3' }
        '^(World|Floor|Room|Dungeon|Environment|Interact|MapTeleport|HiddenFloor|Exit|Door|Secret|Trap|NativeEnemyPlace|NativeEnemyObstacles|SleepingEnv|EnvMechanism|EnvAction|ChallengeRoom|Chest|Shrine|PitSweep|Npc|Shop|Kickable|MineCart|Sell|ForgeHammer|Placement)' { return 'D4' }
        '^(ModPresentation|ModReplicaPlayback|ModUi|HollowPresentation|Replica|RemotePlayer|RemoteDispersal|RemoteVisual|ShadowPlayer|PlayerMeshes|PlayerOrbitalVisual|PlayerAnimation|PlayerVisual|Ui|Hud|Audio|AuthoredAudio|Wwise|Visual|Animation|Vfx|Camera|Presentation|Sprite|Texture|Playout|EnemyVisual|EnemyChildAnimation|EnemyChildPose|EnemyViews|EnemySubParts)|(Visual|Visuals|Presentation|Animation|Playback|Renderers|Vfx|Audio)$' { return 'D5' }
        '^(ModEnemy|Enemy|Boss|PlayerCombat|PlayerProjectile|PlayerShots|PlayerDamage|PlayerHit|PlayerMelee|Combat|Projectile|Damage|Beam|Hit|Bullet|Mimic|Death|EffectAttribution|FriendlyFire|Statuses|StatusMorph|DraGun|Lich|Rat|Companion|Orbital|CaptureSummon|HitCallbacks|GunSoul|GunDamage|ActiveCombat|Melee|Laser)' { return 'D6' }
        default { return 'D7' }
    }
}

$tree = @(git -C $project ls-tree -r $Before -- src)
if ($LASTEXITCODE) { throw "Cannot read freeze: $Before" }
$actual = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $project 'src') -Filter '*.cs' -File -Recurse -Force) {
    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked source: $file" }
    $null = $actual.Add([IO.Path]::GetRelativePath($project,$file.FullName).Replace('\','/'))
}
$leaves = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$targets = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$counts = [ordered]@{D1=0;D2=0;D3=0;D4=0;D5=0;D6=0;D7=0;D8=0;C=0;World=0;Gameplay=0}
# Preserve pre-move ordinal compiler order even when directories sort differently.
$logical = [Collections.Generic.SortedDictionary[string,string]]::new([StringComparer]::Ordinal)
$state = @{}
$moved = [ordered]@{}
foreach ($row in $tree) {
    if ($row -notmatch '\.cs$') { continue }
    if ($row -cnotmatch '^100(?:644|755) blob ([0-9a-f]+)\t(src/(?:(World|Gameplay)/)?([^/]+\.cs))$') { throw "Unexpected freeze path: $row" }
    $oid,$old,$nested,$leaf = $Matches[1],$Matches[2],$Matches[3],$Matches[4]
    if (!$leaves.Add($leaf)) { throw "Duplicate source leaf: $old" }
    $key = [IO.Path]::GetFileNameWithoutExtension($leaf) -creplace '^EtgMultiplayer',''
    $owner = if ($nested) { $nested } else { Get-Batch $key }
    $counts[$owner]++
    $dest = $old
    if ($owner -like 'D*') {
        $folder = $folders[$owner]
        if ($owner -eq 'D1') {
            $folder = if ($key -cmatch $diagnostics) { 'Diagnostics' } else { 'Runtime' }
        }
        if ($owner -eq 'D8') { $folder = $shared[$key] }
        $dest = "src/$folder/$leaf"
    }
    if (!$targets.Add($dest)) { throw "Folded target collision: $dest" }

    # W1 batches may land in any order, but never accept a partial batch.
    $migrate = $Batch -eq 'D8' -or $Batch -eq $owner -or
        ($Batch -ne 'D0' -and $owner -ne 'D8' -and $actual.Contains($dest))
    if ($dest -ne $old -and $migrate) {
        $path = $dest
        $moved[$path] = $oid
    } else { $path = $old }
    if (!$actual.Remove($path)) { throw "Missing or mis-cased $owner source: $path" }
    if ($state.ContainsKey($owner) -and $state[$owner] -ne $migrate) { throw "Incomplete batch: $owner" }
    $logical.Add($old, $path)
    $state[$owner] = $migrate
}
if ($actual.Count) { throw "Unexpected sources: $($actual -join ', ')" }
if ($counts.World -ne 5 -or $counts.Gameplay -ne 1 -or $counts.C -ne 6 -or $counts.D8 -ne 5 -or $counts.Values -contains 0) {
    throw "Freeze incomplete: $($counts | ConvertTo-Json -Compress)"
}
# Git blob IDs include the exact bytes, including mixed line endings. No object writes.
if ($moved.Count) {
    $oids = @($moved.Keys | git -C $project hash-object --no-filters --stdin-paths)
    if ($LASTEXITCODE -or $oids.Count -ne $moved.Count) { throw 'Cannot verify migrated bytes' }
    $i = 0
    foreach ($path in $moved.Keys) {
        if ($oids[$i++] -cne $moved[$path]) { throw "Changed bytes: $path vs $Before" }
    }
}
if ($PathsOnly) {
    foreach ($path in $logical.Values) { Join-Path $project $path }
    return
}
[string[]]$physical = @($logical.Values)
[Array]::Sort($physical, [StringComparer]::Ordinal)
$i = $drift = 0
foreach ($path in $logical.Values) { if ($physical[$i++] -cne $path) { $drift++ } }
"$Batch PASS top=$($leaves.Count-6) all=$($leaves.Count) targets=$($targets.Count) coverage=100% movedBytesChecked=$($moved.Count) physicalOrderDrift=$drift"
$counts | ConvertTo-Json -Compress
