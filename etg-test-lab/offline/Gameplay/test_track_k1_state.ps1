# Track K1: only the ten gameplay files; no game assemblies, generated files or deployment.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
# Only the working tree follows file moves. Keep each git show path pinned.
$currentPaths = @(Get-EtgmSourceFile (Join-Path $root 'src') | ForEach-Object FullName)
function Resolve-CurrentSource([string]$leaf) {
    $found = @($currentPaths.Where({ [StringComparer]::OrdinalIgnoreCase.Equals([IO.Path]::GetFileName($_), $leaf) }))
    if ($found.Count -ne 1) { throw "Expected one src file named $leaf; found $($found.Count): $found" }
    $found[0]
}
$baseline = '2a55d21aa55f4b049a7e81e5c6512f64089b104d'
$cases = [ordered]@{
    RatTheft = 'activeHostRatThefts registeringRatReplacement'
    StatusMorphKillSynergies = 'clientCheesePartialAccum clientBloodthirstFloor clientBloodthirstPendingDamage clientBloodthirstLastFlushAt clientBloodthirstHitAt clientStatusEffectFloor clientSpeedStatusLastSentAt'
    EnemyBeamHold = 'enemyBeamHolds'
    EnemyKillProgress = 'appliedEnemyKillProgress'
    RatMaze = 'ratMazeFrame ratMazeAppliedSequence'
    BossSilentIntro = 'hostRemoteBossBars headlessIntroDepth bossCombatViewAppliedFuseBomb bossCombatViewSavedFuseBomb'
    GripMasterBanish = ''
    ChallengeCircle = ''
    Adrenaline = 'adrenalineRooms localAdrenalineAttempts'
    BlankBossCap = 'blankBossCap pendingBlankBossCap'
}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Assert-K1($ok, $label) { if (!$ok) { throw "K1: $label" } }
function Get-Plugin([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    Assert-K1 ($errors.Count -eq 0) ($errors -join '; ')
    $tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.Text -ceq 'EtgMultiplayerPlugin'
    }
}
function Get-Fields($class) {
    $class.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Modifiers.ToString() -notmatch '\b(static|const)\b'
    }
}
function Get-Names($fields) {
    foreach ($field in $fields) {
        foreach ($v in $field.Declaration.Variables) { $v.Identifier.Text }
    }
}
function Get-Signature($field) {
    # Keep type, readonly, all variables on a declaration, initializers and their order.
    (($field.DescendantTokens() | ForEach-Object Text) -join ' ') -creplace '^(private|internal) ', ''
}
$before = $after = $moved = $owners = 0
$slices = [Collections.Generic.List[string]]::new()
$methods = @('ClearRatTheftState','EnsureRatRingFloorLedger','ClearMasteryBloodthirstState',
    'ClearMasteryStatusState','ClearMasteryStatusEnemyState','ClearEnemyBeamHolds',
    'RefreshEnemyKillProgressRun','ClearRatMaze','ResetRatMazeRecoveryBaseline','ClearSilentBossIntros',
    'ClearGripMasterBanish','ClearAllCircleBurstChallenge','ClearNetworkAdrenaline',
    'ConfigureBlankBossCapRoute','ResetBlankBossCapForNewRun','ResetBlankBossCapForNewFloor')
foreach ($name in $cases.Keys) {
    $dir = if ($name -in 'GripMasterBanish','ChallengeCircle','Adrenaline','BlankBossCap') { 'ItemsAndOther' } else { 'Combat' }
    $file = "src/Gameplay/$dir/EtgMultiplayer$name.cs"
    $original = (git --no-optional-locks -C $root show "$($baseline):$file") -join [char]10
    if ($LASTEXITCODE) { throw "Cannot read $baseline $file" }
    $source = [IO.File]::ReadAllText((Resolve-CurrentSource "EtgMultiplayer$name.cs")).Replace("`r", '')
    if ($name -ceq 'EnemyBeamHold') {
        $binding = [IO.File]::ReadAllText((Resolve-CurrentSource 'EtgMultiplayerProjectileTrapBridge.cs')).Replace("`r",'')
        $source = $source.Replace('internal static void TickEnemyBeamHolds(EtgMultiplayerPlugin ctx, ','private void TickEnemyBeamHolds(')
        $source = $source.Replace('internal static void NoteRemoteProjectile(EtgMultiplayerPlugin ctx, ','private void NoteRemoteProjectile(')
        $source = $source.Replace('internal static void ClearEnemyBeamHolds(EtgMultiplayerPlugin ctx, ','private void ClearEnemyBeamHolds(')
        $source = $source.Replace('internal static void ClearEnemyBeamHolds(EtgMultiplayerPlugin ctx)','private void ClearEnemyBeamHolds()')
        $source = $source.Replace('internal static void TryEnrollEnemyBeamHold(EtgMultiplayerPlugin ctx, ','private void TryEnrollEnemyBeamHold(')
        $source = $source.Replace('private static void ArmEnemyBeamHold(EtgMultiplayerPlugin ctx, ','private void ArmEnemyBeamHold(')
        $source = $source.Replace('ArmEnemyBeamHold(ctx, ','ArmEnemyBeamHold(')
        $source = $source.Replace('private static bool CreateEnemyBeamView(EtgMultiplayerPlugin ctx, ','private bool CreateEnemyBeamView(')
        $source = $source.Replace('CreateEnemyBeamView(ctx, ','CreateEnemyBeamView(')
        $source = $source.Replace('private static void AdvanceEnemyBeamHold(EtgMultiplayerPlugin ctx, ','private void AdvanceEnemyBeamHold(')
        $source = $source.Replace('AdvanceEnemyBeamHold(ctx, ','AdvanceEnemyBeamHold(')
        $source = $source.Replace('private static void DriveEnemyBeamHold(EtgMultiplayerPlugin ctx, ','private void DriveEnemyBeamHold(')
        $source = $source.Replace('DriveEnemyBeamHold(ctx, ','DriveEnemyBeamHold(')
        $source = $source.Replace('private static void AssignEnemyBeamTip(EtgMultiplayerPlugin ctx, ','private void AssignEnemyBeamTip(')
        $source = $source.Replace('AssignEnemyBeamTip(ctx, ','AssignEnemyBeamTip(')
        $source = $source.Replace('private static void EndEnemyBeamHold(EtgMultiplayerPlugin ctx, ','private void EndEnemyBeamHold(')
        $source = $source.Replace('EndEnemyBeamHold(ctx, ','EndEnemyBeamHold(')
        $source = $source.Replace('private static void LogEnemyBeamHoldSkip(EtgMultiplayerPlugin ctx, ','private void LogEnemyBeamHoldSkip(')
        $source = $source.Replace('LogEnemyBeamHoldSkip(ctx, ','LogEnemyBeamHoldSkip(')
        $source = $source.Replace('private static void RejectEnemyBeamHold(EtgMultiplayerPlugin ctx, ','private void RejectEnemyBeamHold(')
        $source = $source.Replace('RejectEnemyBeamHold(ctx, ','RejectEnemyBeamHold(')
        $source = $source.Replace('private static void LogEnemyBeamHold(EtgMultiplayerPlugin ctx, ','private void LogEnemyBeamHold(')
        $source = $source.Replace('LogEnemyBeamHold(ctx, ','LogEnemyBeamHold(')
        $source = $source.Replace('internal static class EnemyBeamHoldController','public partial class EtgMultiplayerPlugin')
        $source = $source.Replace('internal const string EnemyBeamHoldGuid','private const string EnemyBeamHoldGuid')
        $source = $source.Replace('internal const int EnemyBeamHoldMaxViews','private const int EnemyBeamHoldMaxViews')
        $source = $source.Replace('internal static bool SampleEnemyBeamHoldActive(string guid, AIActor actor, ref AIBeamShooter[] hostBeamHoldShooters)','private static bool SampleEnemyBeamHoldActive(EnemyState state)')
        $source = $source.Replace('Equals(guid,','Equals(state.guid,')
        $source = $source.Replace('hostBeamHoldShooters','state.hostBeamHoldShooters')
        $start = $source.IndexOf('private static bool SampleEnemyBeamHoldActive'); $end = $source.IndexOf('private void TickEnemyBeamHolds'); Assert-K1 ($start -ge 0 -and $end -gt $start) 'beam sample span'
        $source = $source.Substring(0,$start) + $source.Substring($start,$end-$start).Replace('behavior = FindEnemyBeamHoldBehavior(actor);','behavior = FindEnemyBeamHoldBehavior(state.actor);') + $source.Substring($end)
        $source = $source.Replace('int id, AIActor actor)
        {','int id, EnemyState state)
        {
            AIActor actor = state.actor;')
        $source = $source.Replace('if (ctx.FreshBeamHold(hold.enemyId))','EnemyState state;
            if (enemyStates.TryGetValue(hold.enemyId, out state) && state.beamHoldActive
                && Time.unscaledTime - state.lastPacket < EnemySnapshotTimeout)')
        $source = $source.Replace('ctx.HasBeamHoldEnemy(','enemyStates.ContainsKey(')
        $source = $source.Replace('ctx.BeamHolds','enemyBeamHolds')
        $source = $source.Replace('ctx.BeamHoldTail','enemyBeamHoldTailState')
        $source = $source.Replace('!ctx.BeamHoldClient','!IsClient')
        $source = $source.Replace('ctx.BeamHoldUtc','DateTime.UtcNow.Ticks')
        $source = $source.Replace('ctx.BeamHoldLog(','LogBoth(')
        $source = $source.Replace('ctx.TryEnrollEnemyBeamHolds();','TryEnrollEnemyBeamHolds();')
        Assert-K1 ($binding.Contains('private static bool SampleEnemyBeamHoldActive(EnemyState state)
        {
            return EtgMultiplayer.EnemyBeamHoldController.SampleEnemyBeamHoldActive(state.guid, state.actor, ref state.hostBeamHoldShooters);
        }

        private void TickEnemyBeamHolds(float dt) { EtgMultiplayer.EnemyBeamHoldController.TickEnemyBeamHolds(this, dt); }
        private void NoteRemoteProjectile(NetworkProjectile state, Projectile prefab) { EtgMultiplayer.EnemyBeamHoldController.NoteRemoteProjectile(this, state, prefab); }
        private void ClearEnemyBeamHolds() { EtgMultiplayer.EnemyBeamHoldController.ClearEnemyBeamHolds(this); }

        internal bool BeamHoldClient { get { return IsClient; } }
        internal long BeamHoldUtc { get { return DateTime.UtcNow.Ticks; } }
        internal Dictionary<int, EnemyBeamHold> BeamHolds { get { return enemyBeamHolds; } }
        internal EnemyBeamHoldTailState BeamHoldTail { get { return enemyBeamHoldTailState; } }
        internal bool HasBeamHoldEnemy(int id) { return enemyStates.ContainsKey(id); }
        internal bool FreshBeamHold(int id)
        {
            EnemyState state;
            return enemyStates.TryGetValue(id, out state) && state.beamHoldActive
                && Time.unscaledTime - state.lastPacket < EnemySnapshotTimeout;
        }
        internal void BeamHoldLog(string line) { LogBoth(line); }')) 'Beam forwarding, enemy identity, clock and freshness binding changed'
        $m = [regex]::Match($binding,'(?ms)^        // \[BEAM-HOLD-OWNER\]\n(.*?)\n        // \[/BEAM-HOLD-OWNER\]'); Assert-K1 $m.Success 'BEAM-HOLD-OWNER binding'; $body = $m.Groups[1].Value
        $body = $body.Replace('internal sealed class','private sealed class')
        $body = $body.Replace('EtgMultiplayer.EnemyBeamHoldController.EnemyBeamHoldMaxViews','EnemyBeamHoldMaxViews')
        $source = $source.Replace('        // [BEAM-HOLD-OWNER]',$body)
        $m = [regex]::Match($binding,'(?ms)^        // \[BEAM-HOLD-ENROLL\]\n(.*?)\n        // \[/BEAM-HOLD-ENROLL\]'); Assert-K1 $m.Success 'BEAM-HOLD-ENROLL binding'; $body = $m.Groups[1].Value
        $body = $body.Replace('internal void','private void')
        $body = $body.Replace('EtgMultiplayer.EnemyBeamHoldController.EnemyBeamHoldGuid','EnemyBeamHoldGuid')
        $body = $body.Replace('EtgMultiplayer.EnemyBeamHoldController.TryEnrollEnemyBeamHold(this, pair.Key, state.actor);','TryEnrollEnemyBeamHold(pair.Key, state);')
        $source = $source.Replace('        // [BEAM-HOLD-ENROLL]',$body)
    }
    # L3 already replaced three retained fields before M4's baseline.
    # Check the entire current partial verbatim before undoing just its L3 delta.
    if ($name -ceq 'StatusMorphKillSynergies') {
        # Verify and reverse only W5-08's three bleed-owner calls before the frozen full-partial comparison.
        $bleedSites = [ordered]@{
            '                plugin.clientBleed.Clear();' = '                plugin.ClearClientBleed();'
            '                plugin.clientBleed.Observe(plugin, enemyId,' = '                plugin.ObserveClientBleed(enemyId,'
            ([char]10 + '            clientBleed.Clear();') = ([char]10 + '            ClearClientBleed();')
        }
        foreach ($site in $bleedSites.Keys) {
            Assert-K1 ([regex]::Matches($source,[regex]::Escape($site)).Count -eq 1) "W5-08: $site"
            $source = $source.Replace($site,$bleedSites[$site])
        }
        # The plugin still owns the one bleed cache. Undo only its declaration move and qualified call.
        $cache = '        private static GameActorBleedEffect cachedStandardBleedTemplate;' + [char]10
        $qualified = 'EtgMultiplayerClientBleedEffects.GetClientBleedRuntimeEffect(state.actor,' + [char]10 +
            '                        EtgMultiplayerClientBleedEffects.ResolveStandardBleedTemplate(ref cachedStandardBleedTemplate))'
        Assert-K1 ([regex]::Matches($source,[regex]::Escape($cache + '        private static GameActorCheeseEffect cachedStandardCheeseEffect;')).Count -eq 1) 'W1-11 plugin cache'
        Assert-K1 ([regex]::Matches($source,[regex]::Escape($qualified)).Count -eq 1) 'W1-11 bleed call'
        $source = $source.Replace($cache,'').Replace($qualified,'GetClientBleedRuntimeEffect(state.actor, ResolveStandardBleedTemplate())')
        $l3 = (git --no-optional-locks -C $root show "f505da08:$file") -join [char]10
        Assert-K1 ($LASTEXITCODE -eq 0 -and $source.TrimEnd() -ceq $l3.TrimEnd()) 'L3 partial changed'
        $decl = 'private readonly EtgMultiplayerBloodthirstAccumulatorCore bloodthirstAccumulator =' +
            [char]10 + '            new EtgMultiplayerBloodthirstAccumulatorCore();'
        $prior = @('private int clientBloodthirstFloor = int.MinValue;',
            'private readonly Dictionary<int, float> clientBloodthirstPendingDamage = new Dictionary<int, float>();',
            'private readonly Dictionary<int, float> clientBloodthirstLastFlushAt = new Dictionary<int, float>();') -join ([string][char]10 + [char]10 + '        ')
        $clear = @('clientBloodthirstFloor = int.MinValue;', 'clientBloodthirstPendingDamage.Clear();',
            'clientBloodthirstLastFlushAt.Clear();') -join ([char]10 + '            ')
        $source = $source.Replace($decl,$prior).Replace('bloodthirstAccumulator.AuraFloor','clientBloodthirstFloor').Replace(
            'bloodthirstAccumulator.Reset(int.MinValue);',$clear)
    }
    if ($name -ceq 'RatMaze') {
        # Undo only the exact Q1 call sites, then keep the full frozen L2 byte gate.
        $source = $source.Replace('plugin.ratMazeInputCore.HasDecision','plugin.ratMazeDecision != null')
        $source = $source.Replace('                plugin.ratMazeInputCore.ClearDecision();
                return;','                plugin.ratMazeDecision = null;
                return;')
        $source = $source.Replace('plugin.ratMazeInputCore.Driver > 0 && !plugin.ratMazeInputCore.NativeWarped','plugin.ratMazeDriver > 0 && !plugin.ratMazeNativeWarped')
        $source = $source.Replace('                RatMazeInput input = plugin.ratMazeInputCore.Decision.Value;','                RatMazeInput input = plugin.ratMazeDecision;')
        $source = $source.Replace('            plugin.ratMazeInputCore.ClearDecision();
            if (!frame.Entered) plugin.ratMazeInputCore.ReleaseDriver();','            plugin.ratMazeDecision = null;
            if (!frame.Entered) plugin.ratMazeDriver = -1;')
        $source = $source.Replace('            RatMazeInput? selected;
            if (!transition && ratMazeInputCore.Driver > 0 && TryRatMazeInput(ratMazeInputCore.Driver, out selected))
            {
                RatMazeInput input = selected.Value;','            RatMazeInput input;
            if (!transition && ratMazeDriver > 0 && TryRatMazeInput(ratMazeDriver, out input))
            {')
        $source = $source.Replace('            ratMazeInputCore.ClearInputs();
            ratMazeTailState.ratMazeNativeOcclusion = false;
            ratMazeInputCore.ClearNativeWarped();','            ratMazeInputs.Clear();
            ratMazeDriver = -1;
            ratMazeDecision = null;
            ratMazeTailState.ratMazeNativeOcclusion = false;
            ratMazeNativeWarped = false;')
        $rat = (git --no-optional-locks -C $root show "f505da08:$file") -join [char]10
        Assert-K1 ($LASTEXITCODE -eq 0 -and $source.TrimEnd() -ceq $rat.TrimEnd()) 'RatMaze partial changed'
        $source = (git --no-optional-locks -C $root show "fe19558d:$file") -join [char]10
        Assert-K1 ($LASTEXITCODE -eq 0) 'RatMaze K1 baseline'
    }
    # Verify the P2 room guard before normalizing its two forwarded commands.
    if ($name -ceq 'GripMasterBanish') {
        $ledger = [IO.File]::ReadAllText((Resolve-CurrentSource 'EtgMultiplayerNetworkRoomApplyLedgerCore.cs')) -creplace '\s',''
        Assert-K1 ($ledger.Contains('privateboolapplyingNetworkRoom;') -and
            $ledger.Contains('boolBeginApply(){boolprevious=applyingNetworkRoom;applyingNetworkRoom=true;returnprevious;}') -and
            $ledger.Contains('voidRestoreApply(boolprevious){applyingNetworkRoom=previous;}')) 'room apply lease'
        $source = $source.Replace('bool wasApplying = networkRoomLedger.BeginApply();',
            "bool wasApplying = applyingNetworkRoom;`n                applyingNetworkRoom = true;").Replace(
            'networkRoomLedger.RestoreApply(wasApplying);','applyingNetworkRoom = wasApplying;')
    }
    $old = Get-Plugin $original
    $new = Get-Plugin $source
    $type = $name + 'TailState'
    $ref = [char]::ToLowerInvariant($type[0]) + $type.Substring(1)
    $owner = @($new.Members | Where-Object { $_.Identifier.Text -ceq $type })
    Assert-K1 ($owner.Count -eq 1 -and $owner[0].Modifiers.ToString() -ceq 'private sealed') "$name owner"
    $owner = $owner[0]
    $a = @(Get-Fields $old)
    $b = @(Get-Fields $new)
    $c = @(Get-Fields $owner)
    $keep = @($cases[$name] -split ' ' | Where-Object { $_ })
    $move = @($a | Where-Object { $_.Declaration.Variables[0].Identifier.Text -cnotin $keep })
    $outer = @($b | Where-Object { $_.Declaration.Variables[0].Identifier.Text -ceq $ref })
    Assert-K1 ($outer.Count -eq 1 -and $outer[0].ToString() -ceq "private readonly $type $ref = new $type();") "$name owner field"
    Assert-K1 ($new.Members.IndexOf($outer[0]) -eq $new.Members.IndexOf($owner) + 1) "$name owner position"
    Assert-K1 ($c.Count -eq $owner.Members.Count -and $c.Count -eq $move.Count) "$name field groups"
    $names = @(Get-Names $c)
    $left = @(Get-Names $b)
    Assert-K1 ((($left | Where-Object { $_ -cne $ref }) -join ' ') -ceq $cases[$name]) "$name retained"
    $expected = @(Get-Names $a | Where-Object { $_ -cnotin $keep })
    Assert-K1 (($names -join ' ') -ceq ($expected -join ' ')) "$name migration list"
    for ($i=0; $i -lt $move.Count; $i++) {
        Assert-K1 ($move[$i].ToString().StartsWith('private ') -and $c[$i].ToString().StartsWith('internal ') -and
            (Get-Signature $move[$i]) -ceq (Get-Signature $c[$i])) "$name declaration $i"
    }
    # Compare all other members verbatim. Strip only verified qualified reads/writes.
    $oldBody = foreach ($m in $old.Members) {
        if ($m -eq $move[0]) { 'OWNER' }
        if ($m -notin $move) { $m.ToString() }
    }
    $newBody = foreach ($m in $new.Members) {
        if ($m -eq $owner) { 'OWNER'; continue }
        if ($m -eq $outer[0]) { continue }
        $body = $m.ToString()
        if ($name -ceq 'BossSilentIntro' -and $m.Identifier.Text -ceq 'AdoptSilentBossRoomOnHostJoin') {
            # Only these four M4 sites may differ from the frozen K1 method.
            $snapshot = @('hostLocalBossMusicActive = true;', 'hostLocalBossMusicRoomX = bossMusicRoomX;',
                'hostLocalBossMusicRoomY = bossMusicRoomY;', 'hostLocalBossMusicOwnerId = bossMusicOwnerId;',
                'hostLocalBossMusicTrack = bossMusicTrack;') -join ([char]10 + '                        ')
            $sites = [ordered]@{
                '!bossLocalPlayback.Active' = '!hostLocalBossMusicActive'
                'bossLocalPlayback.BeginApply();' = 'bossMusicApplying = true;'
                'bossLocalPlayback.Capture(bossMusicRoomX, bossMusicRoomY, bossMusicOwnerId, bossMusicTrack);' = $snapshot
                'finally { bossLocalPlayback.EndApply(); }' = 'finally { bossMusicApplying = false; }'
            }
            foreach ($site in $sites.Keys) {
                Assert-K1 ([regex]::Matches($body, [regex]::Escape($site)).Count -eq 1) "M4: $site"
                $body = $body.Replace($site, $sites[$site])
            }
        }
        Assert-K1 ($body -cnotmatch ("(?<!\b$ref\.)\b(" + ($names -join '|') + ')\b')) "$name bare access"
        $body.Replace("$ref.", '')
    }
    if ($name -ne 'BlankBossCap') {
        Assert-K1 (($oldBody -join [char]10) -ceq ($newBody -join [char]10)) "$name changed member or order"
    }
    $slices.Add($owner.ToString())
    foreach ($field in $b) { $slices.Add($field.ToString()) }
    foreach ($m in $new.Members) {
        if ($m.Identifier.Text -cin $methods -or $m.Identifier.Text -cin 'ReferenceComparer','EnemyKillProgressBytes') {
            $slices.Add($m.ToString())
        }
    }
    if ($name -eq 'EnemyKillProgress') {
        # W2 packet extraction window, originally lines 93-99.
        $packet = (($original -split '\n')[92..98] -join [char]10)
        Assert-K1 ($packet.Contains('byte[] packet = new byte[20];') -and $source.Contains($packet)) '20-byte encode slice'
        $encode = $source.Substring($source.IndexOf($packet, [StringComparison]::Ordinal), $packet.Length)
        $slices.Add(($new.Members | Where-Object {
            $_.Declaration.Variables.Identifier.Text -ceq 'MsgEnemyKillProgress'
        }).ToString())
        $slices.Add('static byte[] Encode(uint eventId, Peer peer, int stat) {' + [char]10 + $encode + [char]10 + 'return packet; }')
    }
    if ($name -eq 'StatusMorphKillSynergies') {
        foreach ($method in 'ClearMasteryBloodthirstState','ClearMasteryStatusState','ClearMasteryStatusEnemyState') {
            Assert-K1 ($source.Contains("private void $method()")) "$method extraction anchor"
        }
    }
    if ($name -eq 'BlankBossCap') {
        Assert-K1 ($source.Contains('#if !ETGM_DIFFICULTY_OFFLINE_TEST'+[char]10+'        private sealed class BlankBossCapTailState')) 'offline guard'
    }
    $n = @(Get-Names $a).Count
    $before += $n; $after += $left.Count; $moved += $names.Count; $owners++
    "$name $n -> $($left.Count) moved=$($names.Count)"
}
Assert-K1 ($before -eq 83 -and $after -eq 31 -and $moved -eq 62 -and $owners -eq 10) 'aggregate counts'

# Compile the original owner declarations and cleanup methods with only their external dependencies stubbed.
$fixture = @'
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Reflection;
namespace UnityEngine {
    static class Object { internal static int destroyed; internal static void Destroy(object x){ destroyed++; } }
}
public class K1 {
    class NetPickup {} class GameObject {} class RoomHandler {} class FloorDescriptor {}
    class HostRatTheftEntry { public GameObject ratInstance; }
    static class PickupObject { public static bool ItemIsBeingTakenByRat; }
    bool IsClient; int myFloor, hostFloorCounter;
    int bleed;
    void ClearClientBleed() {
        Check(clientStatusEffectFloor == int.MinValue && clientSpeedStatusLastSentAt.Count == 0 &&
            statusMorphKillSynergiesTailState.clientCharmStatusLastSentAt.Count == 0, "mastery order");
        if (bleed++ == 0) Check(statusMorphKillSynergiesTailState.clientCheeseStatusLastSentAt.Count == 1 &&
            clientCheesePartialAccum.Count == 1, "cheese cleared too soon");
    }
    class EnemyBeamHold { public int forced; }
    static class Time { public static int frameCount; }
    int ended;
    int CountEnemyBeamHoldLive(EnemyBeamHold h) { return 0; }
    void EndEnemyBeamHold(EnemyBeamHold h, string why, bool force) { ended++; }
    void LogEnemyBeamHold(string s) {}
    struct PeerHandle {} class EnemyKillProgressRecipient {}
    const uint Magic = 0x04030201; const byte ProtocolRevision = 255;
    class Peer { public uint originBinding; }
    struct WireSessionKey { int id, epoch; public WireSessionKey(int i,int e){id=i;epoch=e;} }
    int wireSessionId, sessionEpoch;
    class JournalEntry {
        public override bool Equals(object o) { return o is JournalEntry; }
        public override int GetHashCode() { return 0; }
    }
    class ResourcefulRatMazeSystemController {} struct RatMazeFrame {}
    List<int> ratMazeInputs = new List<int>(); int ratMazeDriver; object ratMazeDecision;
    float ratMazeInputTimer; bool ratMazeNativeWarped;
    class GenericIntroDoer {} class tk2dSpriteAnimator {}
    class RemoteGripMasterBanish {} class OwnedGripMasterBanish {} class GripMasterBanishEvent {}
    int released; void ReleaseGripMasterBanish(RemoteGripMasterBanish p) { released++; }
    void ReleaseOwnedGripMasterBanish(OwnedGripMasterBanish p) { released++; }
    void LogBoth(string text) { throw new Exception(text); }
    class CircleBurstChallengeModifier {} class CircleBurstHostWave {} class CircleBurstClientWave {}
    class Projectile {} class ChainLightningModifier {}
    class VisualWireScratch<T> { public VisualWireScratch(int count) {} }
    static class WireProtocol { public const int MaxInnerPayload=1000; }
    static class ChallengeCircleWire { public const int HeaderSize=8, LinkRecordSize=4; }
    int waves; void CleanupCircleBurstClientWave(CircleBurstClientWave w) { waves++; }
    class AdrenalineRoomState {} class AdrenalineAttempt {}
    static class BraveTime { public static int calls; public static void ClearMultiplier(GameObject o) { calls++; } }
    class AIActor {} Guid runId;
    class BlankBossEncounterState {
        public Guid RunId; public int FloorGeneration;
        public BlankBossEncounterState(Guid id, int floor) { RunId=id; FloorGeneration=floor; }
    }
'@ + [char]10 + ($slices -join [char]10) + [char]10 + @'
    static int checks;
    static void Check(bool good, string what) { if (!good) throw new Exception(what); checks++; }
    public static int Run() {
        var a = new K1(); var b = new K1();
        int count = 0;
        foreach (var f in typeof(K1).GetFields(BindingFlags.NonPublic | BindingFlags.Instance)) {
            if (!f.FieldType.Name.EndsWith("TailState")) continue;
            object x = f.GetValue(a), y = f.GetValue(b);
            Check(x != null && y != null && !ReferenceEquals(x,y), f.Name);
            foreach (var child in f.FieldType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
                if (child.IsInitOnly && !child.FieldType.IsValueType)
                    Check(child.GetValue(x) != null && child.GetValue(y) != null &&
                          !ReferenceEquals(child.GetValue(x),child.GetValue(y)), child.Name);
            count++;
        }
        Check(count == 10, "owners");
        b.ratTheftTailState.ratRingUsedOnFloor = 17;
        b.adrenalineTailState.finishedAdrenalineRooms.Add(42);
        a.Exercise();
        Check(b.ratTheftTailState.ratRingUsedOnFloor == 17 && b.adrenalineTailState.finishedAdrenalineRooms.Count == 1, "isolation");
        return checks;
    }
    void Exercise() {
        var r = ratTheftTailState;
        Check(r.ratRingTrackedFloor == -1, "initial floor");
        hostFloorCounter=2; EnsureRatRingFloorLedger(); r.ratRingUsedOnFloor=4; EnsureRatRingFloorLedger();
        Check(r.ratRingUsedOnFloor==4, "same floor");
        IsClient=true; myFloor=3; EnsureRatRingFloorLedger();
        Check(r.ratRingUsedOnFloor==0 && r.ratRingTrackedFloor==3, "new floor");
        r.clientVisualRats[1]=new GameObject(); r.scratchRatTheftKeys.Add(2);
        activeHostRatThefts[2]=new HostRatTheftEntry { ratInstance=new GameObject() };
        var s = statusMorphKillSynergiesTailState;
        Check(s.clientBeamTransmogFloor == int.MinValue && s.clientOnKillSynergyFloor == int.MinValue, "mastery initial");
        s.clientBeamTransmogFloor=1; s.clientOnKillSynergyFloor=2; clientBloodthirstFloor=3; clientStatusEffectFloor=4;
        clientBloodthirstPendingDamage[1]=3; s.clientBeamTransmogSentEnemies.Add(1); s.clientOnKillSynergyGunByEnemy[1]=5;
        s.clientCharmStatusLastSentAt[1]=2; clientSpeedStatusLastSentAt[1]=3;
        s.clientCheeseStatusLastSentAt[1]=4; clientCheesePartialAccum[1]=5;
        enemyBeamHolds[1]=new EnemyBeamHold(); enemyBeamHoldTailState.enemyBeamHoldEnrollTimer=6;
        enemyBeamHoldTailState.enemyBeamHoldLogLines=9;
        byte[] bytes = Encode(0x08070605, new Peer { originBinding=0x0c0b0a09 }, -2);
        Check(BitConverter.ToString(bytes)=="01-02-03-04-E7-00-00-FF-05-06-07-08-09-0A-0B-0C-FE-FF-FF-FF","20-byte encode");
        var k=enemyKillProgressTailState;
        wireSessionId=1; RefreshEnemyKillProgressRun(); k.enemyKillProgressEvent=7;
        k.pendingEnemyKillProgress[1]=null; appliedEnemyKillProgress.Add(1); RefreshEnemyKillProgressRun();
        Check(k.enemyKillProgressEvent==7 && k.pendingEnemyKillProgress.Count==1 && appliedEnemyKillProgress.Count==1,"same run");
        sessionEpoch++; RefreshEnemyKillProgressRun();
        Check(k.enemyKillProgressEvent==0 && k.pendingEnemyKillProgress.Count==0 && appliedEnemyKillProgress.Count==0,"new run");
        var maze=ratMazeTailState;
        maze.ratNoteContexts.Add(new JournalEntry(),new FloorDescriptor());
        maze.ratNoteContexts.Add(new JournalEntry(),new FloorDescriptor());
        ratMazeFrame=new RatMazeFrame(); ratMazeAppliedSequence=5; ResetRatMazeRecoveryBaseline();
        Check(!ratMazeFrame.HasValue && ratMazeAppliedSequence==0 && maze.ratNoteContexts.Count==2,"reference comparator/recovery");
        maze.ratMazeNativeOcclusion=true; maze.ratMazePublishTimer=1; ratMazeInputs.Add(2);
        var boss=bossSilentIntroTailState; boss.silentActivatedIntros.Add(1); hostRemoteBossBars.Add(2); headlessIntroDepth=3;
        Check(boss.silentIntroAnimScratch.Capacity==16, "intro scratch");
        var grip=gripMasterBanishTailState; grip.nextGripMasterBanish=8;
        grip.remoteGripMasterBanishes[1]=new RemoteGripMasterBanish(); grip.ownedGripMasterBanish=new OwnedGripMasterBanish();
        var circle=challengeCircleTailState; circle.circleBurstWaveSequence=9; circle.circleBurstClientWaves[1]=new CircleBurstClientWave();
        var ad=adrenalineTailState; ad.adrenalineMirrorSource=new GameObject(); ad.finishedAdrenalineRooms.Add(1);
        ad.adrenalineReceivedSequence=ad.adrenalineSnapshotSequence=8; ad.adrenalineRoomsChanged=true;
        ConfigureBlankBossCapRoute(33); runId=Guid.NewGuid(); ResetBlankBossCapForNewFloor(1);
        var old=blankBossCap; blankBossCapTailState.blankBossPresent=true; ResetBlankBossCapForNewFloor(1);
        Check(old!=null && old==blankBossCap && blankBossCapTailState.blankBossPresent, "preserve spent uses");
        ResetBlankBossCapForNewFloor(2);
        Check(old!=blankBossCap && blankBossCap.FloorGeneration==2 && !blankBossCapTailState.blankBossPresent, "floor change");
        for(int pass=0;pass<2;pass++) {
            ClearRatTheftState(); ClearMasteryBloodthirstState(); ClearMasteryStatusState(); ClearMasteryStatusEnemyState();
            ClearEnemyBeamHolds(); ClearRatMaze(); ClearSilentBossIntros(); ClearGripMasterBanish();
            ClearAllCircleBurstChallenge(); ClearNetworkAdrenaline(); ResetBlankBossCapForNewRun();
            Check(r.ratRingTrackedFloor==-1 && r.clientVisualRats.Count==0 && r.scratchRatTheftKeys.Count==0 && activeHostRatThefts.Count==0,"rat");
            Check(s.clientBeamTransmogFloor==int.MinValue && s.clientOnKillSynergyFloor==int.MinValue &&
                clientBloodthirstFloor==int.MinValue && clientBloodthirstPendingDamage.Count==0 &&
                s.clientBeamTransmogSentEnemies.Count==0 && s.clientOnKillSynergyGunByEnemy.Count==0 &&
                clientCheesePartialAccum.Count==0 && s.clientCheeseStatusLastSentAt.Count==0, "mastery");
            Check(ended==1 && enemyBeamHoldTailState.enemyBeamHoldEnrollTimer==0 && enemyBeamHoldTailState.enemyBeamHoldLogLines==9,"beam");
            Check(!maze.ratMazeNativeOcclusion && maze.ratMazePublishTimer==0 && maze.ratNoteContexts.Count==0 &&
                ratMazeDriver==-1 && ratMazeInputs.Count==0,"maze");
            Check(boss.silentActivatedIntros.Count==0 && hostRemoteBossBars.Count==0 && headlessIntroDepth==0,"boss");
            Check(grip.ownedGripMasterBanish==null && released==2 && grip.nextGripMasterBanish==0 && grip.remoteGripMasterBanishes.Count==0,"grip");
            Check(waves==1 && circle.circleBurstClientWaves.Count==0 && circle.circleBurstWaveSequence==0,"circle");
            Check(ad.adrenalineMirrorSource==null && !ad.adrenalineRoomsChanged && ad.adrenalineReceivedSequence==0 &&
                ad.adrenalineSnapshotSequence==0 && ad.finishedAdrenalineRooms.Count==0 && BraveTime.calls==1 && UnityEngine.Object.destroyed==3,"adrenaline");
            Check(blankBossCap==null && pendingBlankBossCap==null && blankBossCapTailState.blankBossCapOpcode==33,"opcode");
        }
    }
}
'@
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture, $parse)
$references = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile([object].Assembly.Location)
)
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
    'K1_' + [guid]::NewGuid().ToString('N'), [Microsoft.CodeAnalysis.SyntaxTree[]]@($tree), $references, $options)
$stream = [IO.MemoryStream]::new()
try {
    $result = $compilation.Emit($stream)
    if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [char]10) }
    $assembly = [Reflection.Assembly]::Load($stream.ToArray())
    $checks = $assembly.GetType('K1').GetMethod('Run').Invoke($null, $null)
} finally { $stream.Dispose() }
"PASS K1: direct $before -> $after, net $($after-$before); moved=$moved owners=$owners; C#5 offline checks=$checks"
