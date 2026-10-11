param([switch]$NativeOnly, [switch]$RewardNativeOnly, [switch]$Mutations, [string]$PreviousVitalsManifest)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build/boss-coop-death-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$manifest = foreach ($name in @('src/EtgMultiplayerLifecycle.cs','src/EtgMultiplayerTargets.cs','src/EtgMultiplayerVitals.cs',
    'src/EtgMultiplayerWorldLoot.cs','decompiled/GameManager.cs','decompiled/HealthHaver.cs',
    'tests/BossCoopDeathTests.cs','tests/test_boss_coop_death.ps1',
    '../BepInEx/core/0Harmony.dll','../BepInEx/core/Mono.Cecil.dll',
    '../BepInEx/core/MonoMod.Utils.dll','../BepInEx/core/MonoMod.RuntimeDetour.dll',
    '../EtG_Data/Managed/Assembly-CSharp.dll')) {
    $source = Join-Path $project $name
    if ($name -eq 'src/EtgMultiplayerVitals.cs' -and $PreviousVitalsManifest) {
        $entry = @(Get-Content -LiteralPath $PreviousVitalsManifest -Raw | ConvertFrom-Json |
            Where-Object { $_.source -eq $source })
        if ($entry.Count -ne 1 -or (Get-FileHash -LiteralPath $entry[0].snapshot).Hash -ne $entry[0].sha256) {
            throw 'Previous vitals snapshot not uniquely hash-verified'
        }
        $source = $entry[0].snapshot
    }
    $target = Join-Path $inputs (Split-Path $name -Leaf)
    Copy-Item -LiteralPath $source -Destination $target
    [pscustomobject]@{source=$source; snapshot=$target; sha256=(Get-FileHash -LiteralPath $target).Hash}
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$null = [Reflection.Assembly]::LoadFrom((Join-Path $inputs 'Mono.Cecil.dll'))
$module = [Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $inputs 'Assembly-CSharp.dll'))
try {
    $sites = foreach ($spec in @(@('AIActor','HandleLootPinata',3), @('AIActor','HandleRewards',1),
        @('Dungeonator.RoomHandler','HandleBossClearReward',1))) {
        $type = $module.Types | Where-Object FullName -CEQ $spec[0]
        $method = @($type.Methods | Where-Object Name -CEQ $spec[1])
        if ($method.Count -ne 1) { throw "Ambiguous native reward method: $($spec[1])" }
        $calls = @($method[0].Body.Instructions | Where-Object {
            $_.Operand -is [Mono.Cecil.MethodReference] -and
            $_.Operand.FullName -ceq 'PlayerController GameManager::get_BestActivePlayer()'
        })
        if ($calls.Count -ne $spec[2]) { throw "Unexpected native reward call sites: $($spec[1]) = $($calls.Count)" }
        [pscustomobject]@{method=$method[0].FullName; count=$calls.Count; offsets=@($calls | ForEach-Object Offset)}
    }
    $sites | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'native-call-sites.json') -Encoding utf8
} finally { $module.Dispose() }
function Extract([string]$File,[string]$Method,[string]$Indent) {
    $source = Get-Content -LiteralPath (Join-Path $inputs $File) -Raw
    $match = [regex]::Match($source,'(?ms)^' + $Indent + '(?:public|private) [^\r\n]*\b' + $Method + '\([^)]*\).*?^' + $Indent + '\}')
    if (-not $match.Success) { throw "Missing method: $Method" }
    $match.Value
}
$native = Extract 'HealthHaver.cs' 'BossHealthSanityCheck' "`t"
$postfix = if ($NativeOnly) {
    'public static void CoopBossHealthSanityPostfix(HealthHaver value, ref bool result) { }'
} else { Extract 'EtgMultiplayerLifecycle.cs' 'CoopBossHealthSanityPostfix' '        ' }
$lifecycle = Get-Content -LiteralPath (Join-Path $inputs 'EtgMultiplayerLifecycle.cs') -Raw
if ($lifecycle -notmatch '(?s)harmony.Patch\(bossSanity, postfix:.*?GetMethod\("CoopBossHealthSanityPostfix"\)') {
    throw 'Missing native sanity-check postfix installation'
}
$game = Get-Content -LiteralPath (Join-Path $inputs 'GameManager.cs') -Raw
$best = [regex]::Match($game,'(?ms)^\tpublic PlayerController BestActivePlayer\r?\n\t\{.*?^\t\}').Value
if (-not $best) { throw 'Missing native BestActivePlayer property' }
$reward = if ($RewardNativeOnly) {
    'public static PlayerController CoopBossRewardPlayer(GameManager manager, AIActor actor) { return manager.BestActivePlayer; }
     public static PlayerController CoopBossRoomRewardPlayer(GameManager manager, Dungeonator.RoomHandler room) { return manager.BestActivePlayer; }'
} else {
    (Extract 'EtgMultiplayerWorldLoot.cs' 'CoopBossRewardPlayer' '        ') +
    (Extract 'EtgMultiplayerWorldLoot.cs' 'CoopBossRoomRewardPlayer' '        ')
}
$worldLoot = Get-Content -LiteralPath (Join-Path $inputs 'EtgMultiplayerWorldLoot.cs') -Raw
foreach ($pattern in @(
    '(?s)harmony.Patch\(pinata,.*?transpiler: new HarmonyMethod\(hooks.GetMethod\("CoopBossRewardPlayerTranspiler"\)\)',
    '(?s)harmony.Patch\(AccessTools.Method\(typeof\(AIActor\), "HandleRewards"\),\s*transpiler:.*?"CoopBossRewardPlayerTranspiler"',
    '(?s)harmony.Patch\(AccessTools.Method\(typeof\(RoomHandler\), "HandleBossClearReward"\),.*?transpiler:.*?"CoopBossRewardPlayerTranspiler"'
)) { if ($worldLoot -notmatch $pattern) { throw 'Missing targeted native reward transpiler installation' } }
$original = 'using System; using System.Collections.Generic; using System.Reflection; using System.Reflection.Emit;
    using UnityEngine; using Dungeonator; using HarmonyLib; public partial class GameManager {' + $best +
    '} public partial class HealthHaver {' + $native +
    '} namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $postfix +
    (Extract 'EtgMultiplayerLifecycle.cs' 'CoopBossHasLivingSurvivor' '        ') + $reward +
    (Extract 'EtgMultiplayerWorldLoot.cs' 'CoopBossRewardPlayerTranspiler' '        ') +
    (Extract 'EtgMultiplayerLifecycle.cs' 'LifeIsDown' '        ') +
    (Extract 'EtgMultiplayerVitals.cs' 'AcceptPlayerVitals' '        ') +
    (Extract 'EtgMultiplayerTargets.cs' 'IsRemoteTargetEligible' '        ') + '} }'
function Test-Compiled([string]$Name,[string]$Source,[bool]$Mutated) {
    $file = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($file,$Source)
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" `
        "-r:$(Join-Path $inputs '0Harmony.dll')" $file (Join-Path $inputs 'BossCoopDeathTests.cs') 2>&1 |
        Set-Content -LiteralPath (Join-Path $run "$Name-compile.log")
    if ($LASTEXITCODE -ne 0) { throw "Boss coop compilation failed: $run" }
    foreach ($dependency in @('0Harmony.dll','Mono.Cecil.dll','MonoMod.Utils.dll','MonoMod.RuntimeDetour.dll')) {
        Copy-Item -LiteralPath (Join-Path $inputs $dependency) -Destination $run -Force
    }
    $result = @(& $exe)
    $exit = $LASTEXITCODE
    $result | Set-Content -LiteralPath (Join-Path $run "$Name.log")
    if ($Mutated) {
        if ($exit -eq 0 -or -not ($result -match '^FAIL:')) { throw "Mutation survived: $Name" }
    } elseif ($exit -ne 0) { throw "Boss coop regression failed: $run" }
    $result
}
$baseline = @(Test-Compiled baseline $original $false)
$baseline
$count = 0
if ($Mutations) {
    foreach ($pair in @(
        @('plugin.IsClient || ', ''),
        @('!plugin.hosting || ', ''),
        @('!plugin.LocalVitalsReady()', 'false'),
        @('plugin.settlementPending || ', ''),
        @('plugin.settlementFinalized || ', ''),
        @('!plugin.localDowned', 'false'),
        @('!__instance.IsBoss || ', ''),
        @(' || room == null', ''),
        @('connected.lastRx >= PeerTimeout', 'false'),
        @('connected.recoveryRequired', 'false'),
        @('connected.participantId == Guid.Empty', 'false'),
        @('plugin.ParticipantForSlot(slot) != connected.participantId', 'false'),
        @('remote.assignedSlot != slot', 'false'),
        @('remote.participantId != connected.participantId', 'false'),
        @('!plugin.IsRemoteTargetEligible(slot, remote)', 'false'),
        @('Time.unscaledTime - vitals.lastPacket <= 1.5f', 'true'),
        @('Time.unscaledTime - vitals.lastPacket >= 0f', 'true'),
        @('life.identity != connected.participantId', 'false'),
        @('life.downed || ', ''),
        @('LifeIsDown(life.phase) || ', ''),
        @('life.deaths > life.revivedDeaths', 'false'),
        @('plugin.ResolveRemoteRoom(remote) != room', 'false'),
        @('__result = true;', '__result = false;'),
        @('actor == null || actor.healthHaver == null || !actor.healthHaver.IsBoss', 'actor == null || actor.healthHaver == null'),
        @('native != null || ', ''),
        @('manager != GameManager.Instance || ', ''),
        @('!plugin.CoopBossHasLivingSurvivor(room)', 'false'),
        @('return manager.PrimaryPlayer;', 'return null;'),
        @('result.Add(load);', ''),
        @('copy.opcode = OpCodes.Call;', 'copy.opcode = OpCodes.Callvirt;'),
        @('load.labels.AddRange(copy.labels);', ''),
        @('copy.labels.Clear();', ''),
        @('load.blocks.Insert(0, copy.blocks[b]);', ''),
        @('copy.blocks.RemoveAt(b);', ''),
        @('previous.lastPacket = incoming.lastPacket;', 'previous.lastPacket = previous.lastPacket;'),
        @('incoming.sequence == previous.sequence', 'true'),
        @('incoming.flags == previous.flags', 'true'),
        @('incoming.health == previous.health', 'true'),
        @('incoming.maximum == previous.maximum', 'true'),
        @('incoming.armor == previous.armor', 'true'),
        @('incoming.damageTaken == previous.damageTaken', 'true'),
        @('incoming.armorLost == previous.armorLost', 'true'),
        @('incoming.deaths == previous.deaths', 'true'),
        @('incoming.hitboxOffset.Equals(previous.hitboxOffset)', 'true'),
        @('incoming.hitboxSize.Equals(previous.hitboxSize)', 'true'),
        @('incoming.lastPacket >= previous.lastPacket', 'true'),
        @('incoming.lastPacket <= Time.unscaledTime', 'true'),
        @('if (changed != expected)', 'if (false)'))) {
        if (-not $original.Contains($pair[0])) { throw "Missing mutation anchor: $($pair[0])" }
        $null = Test-Compiled ("mutation-" + (++$count)) ($original.Replace($pair[0],$pair[1])) $true
    }
}
[pscustomobject]@{passed=$true; baseline=$baseline; mutations=$count; nativeUnityExecution=$false} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Output "EVIDENCE $run"
