#requires -Version 7.0
# Track N4: compare the fixed pre-N4 partials, not another worker's moving HEAD.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $root 'tools/test_input_index.ps1')
. (Join-Path $PSScriptRoot 'test_track_p2_state.ps1') -HarnessOnly
$base = '93397a5425f36c4e94cf6c8a3e28b6db15b3798a'
$files = @(
    'src/World/EtgMultiplayerPitSweep.cs'
    'src/World/EtgMultiplayerChallengeRooms.cs'
    'src/World/EtgMultiplayerEnvironmentColumns.cs'
    'src/World/EtgMultiplayerNpcMuncherCycles.cs'
    'src/World/EtgMultiplayerNpcBlockner.cs'
    'src/World/EtgMultiplayerNpcConversationLocks.cs'
    'src/Gameplay/ItemsAndOther/EtgMultiplayerCompatCustomChest.cs'
    'src/Gameplay/ItemsAndOther/EtgMultiplayerGhostCorpses.cs'
    'src/Gameplay/ItemsAndOther/EtgMultiplayerRevivalTraversal.cs'
    'src/Gameplay/Combat/EtgMultiplayerCompanionPetting.cs'
    'src/Gameplay/ItemsAndOther/EtgMultiplayerPressureDoorState.cs'
    'src/Gameplay/Combat/EtgMultiplayerBossRushDrops.cs'
    'src/Gameplay/Combat/EtgMultiplayerProjectileDestroyAudioCapture.cs'
    'src/Gameplay/ItemsAndOther/EtgMultiplayerGunGoopIntent.cs'
    'src/Gameplay/ItemsAndOther/EtgMultiplayerKeyConflictNotice.cs'
    'src/World/EtgMultiplayerNpcRewardOrigin.cs')
$owners = @(
    'pitSweepTransaction'
    'challengeRoomCache'
    'columnStats'
    'muncherCycles'
    'blocknerState'
    'conversationLockState'
    'customChestState'
    'ghostCorpseState'
    'revivalTraversal'
    'companionPetting'
    'pressureDoorReplay'
    'bossRushDrops'
    'destroyAudioCapture'
    'gunGoopIntent'
    'keyConflictDisplay'
    'rewardOriginTrace')
$classes = @(
    'PitSweepTransactionState'
    'ChallengeRoomCacheState'
    'ColumnStatsState'
    'MuncherCyclesState'
    'BlocknerState'
    'ConversationLockState'
    'CustomChestState'
    'GhostCorpseState'
    'RevivalTraversalState'
    'CompanionPettingState'
    'PressureDoorReplayState'
    'BossRushDropsState'
    'DestroyAudioCaptureState'
    'GunGoopIntentState'
    'KeyConflictDisplayState'
    'RewardOriginTraceState')
$spec=@(
    'lastPitSweepEpoch lastPitSweepFloor pitSweepInProgress scratchSweepPickups scratchSweepCoins pitSweepCarryoverLedger ratCollapseRelocatedRooms pendingFloorSweepReport pitSweepCarryoverDeliveredThisFrame pitSweepCarryoverGm cachedPitSweepCarryoverCallback cachedPitSweepLogBoth'
    'challengeOccupied challengeOccupantLists challengeGroupTick challengeGeneration challengeProfileTimer challengeSnapshotDungeon challengeSnapshotWasActive'
    'environmentColumnPublishes environmentColumnReplays environmentColumnReadFailures'
    'npcMuncherCycles npcMuncherCyclesReady npcMuncherCycleGeneration'
    'npcBlockners npcBlocknerFrames npcBlocknerScanAt'
    'npcConversationLocks npcConversationLockSnapshot tickingNpcConversationLocks'
    'hostCustomChestBindings hostCustomChestIdByInstance clientCustomChestStates'
    'ghostCorpseViews scratchGhostCorpseLive scratchGhostCorpseStale'
    'revivalTraversalSamples revivalTraversalNextAt revivalTraversalUntil'
    'ownedCompanionPets localCompanionPet companionPetSequence'
    'pressureDoorTerminalCursor pressureDoorTerminalTimer pressureDoorReplayClock'
    'hostCommittedGunsBySlot activeBossPedestalRollTemplate bossRushDropHooksInstalled'
    'projectileDestroyAudioCaptured projectileDestroyAudioSendFailed projectileDestroyAudioThrottled'
    'gunGoopSequence nextGunBeam gunGoopPoints'
    'keyConflictScratchNames keyConflictNotice keyConflictNoticeStyle'
    'npcRewardOriginReady npcRewardOriginLogs npcRewardOriginSequence'
)

$caps = 2,10,1,1,1,1,1,1,1,1,2,2,2,2,4,3
$before = foreach ($file in $files) {
    $lines = git --no-optional-locks -C $root show "$($base):$file"
    if ($LASTEXITCODE) { throw "Missing baseline $file" }
    [pscustomobject]@{Path=$file; Text=$lines -join [Environment]::NewLine}
}
$old = New-TestInputIndex -VirtualSource $before
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($sourceFile in Get-EtgmSourceFile (Join-Path $root 'src')) { $byLeaf.Add($sourceFile.Name, $sourceFile.FullName) }
$currentPaths = foreach ($file in $files) { $byLeaf.get_Item([IO.Path]::GetFileName($file)) }
$new = New-TestInputIndex -SourceFiles $currentPaths
# Reassemble the two exited partials only after verifying their live members against pinned source.
. (Join-Path $PSScriptRoot 'test_t3_p3_w9_08.ps1') -ProjectionOnly
$traversalIndex = New-TestInputIndex -VirtualSource @([pscustomobject]@{Path=$currentPaths[8];Text=(Get-W908Projection $root)})
. (Join-Path $PSScriptRoot 'test_t3_p3_w7_07.ps1') -ProjectionOnly
$keyIndex = New-TestInputIndex -VirtualSource @([pscustomobject]@{Path=$currentPaths[14];Text=(Get-W707Projection $root)})
$ct = [Threading.CancellationToken]::None
function Plugin($index, $i) {
    $node = $index.Compilation.SyntaxTrees[$i].GetCompilationUnitRoot($ct)
    $p = @($node.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.Text -ceq 'EtgMultiplayerPlugin'
    })
    if ($p.Count -ne 1) { throw "plugin count: $i" }
    $p[0]
}
function InstanceFields($p) {
    foreach ($m in $p.Members) {
        if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $m.Modifiers.ToString() -notmatch '\b(static|const)\b') {
            foreach ($v in $m.Declaration.Variables) {
                [pscustomobject]@{Name=$v.Identifier.Text; Text=("$($m.Modifiers) $($m.Declaration.Type) $v" -replace "\s+"," "); Node=$m}
            }
        }
    }
}
function OtherMembers($p, $skip) {
    foreach ($m in $p.Members) {
        if ($m -eq $skip) { continue }
        if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $m.Modifiers.ToString() -notmatch '\b(static|const)\b') { continue }
        $m.ToString().Replace([string][char]13,'')
    }
}
# Keep the old whole-partial proof. Only these caller rewrites may be expanded;
# verify their external operations on current source before normalizing any text.
$audit=New-TestInputIndex -SourceFiles @('EtgMultiplayerPickupGrantAndIdentityCore.cs','EtgMultiplayerChallengeSnapshotClockCore.cs',
        'EtgMultiplayerChallengeRoomEventSequenceCore.cs','EtgMultiplayerNpcGunslingChallenge.cs','EtgMultiplayerEnvironmentState.cs',
        'EtgMultiplayerNetworkRoomApplyLedgerCore.cs' | ForEach-Object { $byLeaf.get_Item($_) })
Assert-TrackCoreBodies $audit 'EtgMultiplayer.PickupGrantAndIdentityCore' @{TakePickupNetId='return nextPickupNetId++;'}
$clock=(Get-TestMember -Index $audit -Id 'T:EtgMultiplayer.ChallengeSnapshotClockCore').Node
if (((InstanceFields $clock).Text -join ';') -cne 'private uint challengeOwnerSequence;private uint challengeSnapshotSequence;private uint receivedChallengeSnapshot;private float challengeSnapshotTimer') {throw 'Challenge clock storage or defaults'}
Assert-TrackCoreBodies $audit 'EtgMultiplayer.ChallengeSnapshotClockCore' @{
    RequestSnapshot='challengeSnapshotTimer=0f;'; NextOwnerEvent='return ++challengeOwnerSequence;'; ClearOwnerEvents='challengeOwnerSequence=0;'
    TickSnapshot='if(active)challengeSnapshotTimer=Math.Min(challengeSnapshotTimer,0.25f);challengeSnapshotTimer-=dt;if(challengeSnapshotTimer<=0f){challengeSnapshotTimer=active?0.25f:2f;return true;}return false;'
}
Assert-TrackCoreBodies $audit 'EtgMultiplayer.ChallengeRoomEventSequenceCore' @{ResetForRoomClear='challengeWorldEventSequence=0;'}
Assert-TrackCoreBodies $audit 'EtgMultiplayer.EtgMultiplayerPlugin+NpcGunslingTargetRoomCore' @{
    RetireIfRoomCleared='if(localNpcGunslingTarget!=null&&!localNpcGunslingTarget.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear))Clear();'; Clear='localNpcGunslingTarget=null;'
}
Assert-TrackCoreBodies $audit 'EtgMultiplayer.EnvironmentReplayQueueCore' @{
    ClearColumnRegressions='environmentColumnRegressions=0;'; BeginEnvironmentReplay='replayingEnvironment=true;'; EndEnvironmentReplay='replayingEnvironment=previous;'
}
Assert-TrackCoreBodies $audit 'EtgMultiplayer.NetworkRoomApplyLedgerCore' @{
    AdvanceHostSequence='return ++roomStateSequence;'; AdvancePressureDoorSequence='uint sequence=AdvanceHostSequence();return sequence==0?AdvanceHostSequence():sequence;'
}
$moves=@{
    challengeRoomCache=@'
-                    challengeSnapshotTimer = 0f;
+                    challengeClock.RequestSnapshot();
                 }
-                if (mode != (int)ChallengeModeType.None)
-                {
-                    challengeRoomCache.challengeSnapshotWasActive = true;
-                    challengeSnapshotTimer = Math.Min(challengeSnapshotTimer, 0.25f);
-                }
-                if (!challengeRoomCache.challengeSnapshotWasActive) return;
-                challengeSnapshotTimer -= dt;
-                if (challengeSnapshotTimer <= 0f)
-                {
-                    challengeSnapshotTimer = mode == (int)ChallengeModeType.None ? 2f : 0.25f;
+                bool active = mode != (int)ChallengeModeType.None;
+                if (active) challengeRoomCache.challengeSnapshotWasActive = true;
+                if (challengeRoomCache.challengeSnapshotWasActive && challengeClock.TickSnapshot(dt, active))
                     BroadcastRoomChallengeSnapshot();
-                }
@@
-                if (localNpcGunslingTarget != null
-                    && !localNpcGunslingTarget.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear))
-                    localNpcGunslingTarget = null;
+                npcGunslingTargetRoom.RetireIfRoomCleared();
                 if (player.CurrentRoom != null)
                     SendWorldPacket(ChallengeRoomWire.WriteEvent(ChallengeRoomWire.OwnerProfile,
-                        NetworkRoomKey(player.CurrentRoom.area.basePosition), 0, ++challengeOwnerSequence,
+                        NetworkRoomKey(player.CurrentRoom.area.basePosition), 0, challengeClock.NextOwnerEvent(),
@@
-            challengeWorldEventSequence = 0;
-            challengeOwnerSequence = 0;
-            challengeSnapshotTimer = challengeRoomCache.challengeProfileTimer = 0f;
+            challengeRoomEventSequence.ResetForRoomClear();
+            challengeClock.ClearOwnerEvents();
+            challengeRoomCache.challengeProfileTimer = 0f;
+            challengeClock.RequestSnapshot();
@@
-        private uint challengeSnapshotSequence;
-        private uint receivedChallengeSnapshot;
-        private uint challengeOwnerSequence;
-        private float challengeSnapshotTimer;
+        private readonly ChallengeSnapshotClockCore challengeClock = new ChallengeSnapshotClockCore();
@@
-                Instance.challengeSnapshotTimer = 0f;
+                Instance.challengeClock.RequestSnapshot();
@@
-                        challengeSnapshotTimer = 0f;
+                        challengeClock.RequestSnapshot();
@@
-            Instance.challengeSnapshotTimer = 0f;
+            Instance.challengeClock.RequestSnapshot();
@@
-                challengeSnapshotTimer = 0f;
+                challengeClock.RequestSnapshot();
@@
-            challengeSnapshotTimer = 0f;
+            challengeClock.RequestSnapshot();
'@
    columnStats=@'
-            finally { environmentState.replayingEnvironment = previousReplayFlag; }
+            finally { environmentState.replayQueue.EndEnvironmentReplay(previousReplayFlag); }
@@
-                environmentState.replayingEnvironment = true;
+                environmentState.replayQueue.BeginEnvironmentReplay();
@@
-            environmentState.environmentColumnRegressions = 0;
+            environmentState.replayQueue.ClearColumnRegressions();
'@
    pressureDoorReplay=@'
-            terminal.value.Sequence = ++roomStateSequence;
-            if (terminal.value.Sequence == 0) terminal.value.Sequence = ++roomStateSequence;
+            terminal.value.Sequence = networkRoomLedger.AdvancePressureDoorSequence();
'@
    keyConflictDisplay=@'
-        private float keyConflictScanAt, keyConflictNoticeUntil;
+        private sealed class KeyConflictRescanClockCore
+        {
+            private float keyConflictScanAt;
+
+            public bool IsDue(float now) { return now >= keyConflictScanAt; }
+            public void DeferWhileLoading(float now) { keyConflictScanAt = now + 0.5f; }
+            public void ScanCompleted(float now) { keyConflictScanAt = now + 1f; }
+            public void ResetForLanguageChange() { keyConflictScanAt = 0f; }
+        }
+
+        private readonly KeyConflictRescanClockCore keyConflictRescanClock = new KeyConflictRescanClockCore();
+        private float keyConflictNoticeUntil;
@@
-            if (Time.unscaledTime >= keyConflictScanAt) RefreshKeyConflicts();
+            if (keyConflictRescanClock.IsDue(Time.unscaledTime)) RefreshKeyConflicts();
@@
-                keyConflictScanAt = Time.unscaledTime + 0.5f;
+                keyConflictRescanClock.DeferWhileLoading(Time.unscaledTime);
@@
-            keyConflictScanAt = Time.unscaledTime + 1f;
+            keyConflictRescanClock.ScanCompleted(Time.unscaledTime);
'@
}
$prior = $after = $moved = $liveAfter = 0
$projection = foreach ($i in 0..15) {
    $a = Plugin $old $i
    $live = if ($i -eq 14) { Plugin $keyIndex 0 } elseif ($i -eq 8) { Plugin $traversalIndex 0 } else { Plugin $new $i }
    $b=$live
    $owner = $owners[$i]
    if ($i -eq 0 -or $moves.ContainsKey($owner)) {
        $tree=if ($i -eq 14) {$keyIndex.Compilation.SyntaxTrees[0]} else {$new.Compilation.SyntaxTrees[$i]}
        $s=$tree.ToString().Replace([string][char]13,'')
        if ($i -eq 0) {
            $grant='pickupGrantAndIdentity.TakePickupNetId()'
            if ([regex]::Matches($s,[regex]::Escape($grant)).Count -ne 5) {throw 'Pit sweep pickup identity sites'}
            $s=$s.Replace($grant,'nextPickupNetId++')
        } else {$s=ConvertFrom-TrackCallerMoves $s $moves[$owner]}
        $shape=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$tree.Options)
        $b=$shape.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    }
    $class = $classes[$i]
    $names = $spec[$i].Split(' ')
    $was = @(InstanceFields $a)
    $direct = @(InstanceFields $b)
    $state = @($b.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.Text -ceq $class -and $_.Modifiers.ToString() -ceq 'private sealed'
    })
    $ref = @($direct | Where-Object Name -CEQ $owner)
    if ($state.Count -ne 1 -or $ref.Count -ne 1 -or
        $ref[0].Text -cne "private readonly $class $owner = new $class()" -or $direct.Count -ne $caps[$i]) {
        throw "$class holder or direct count"
    }
    $inner = @(InstanceFields $state[0])
    $expected = @($was | Where-Object { $names -ccontains $_.Name })
    if (($inner.Name -join ' ') -cne $spec[$i] -or
        ($inner.Text -join ';') -cne (($expected.Text -join ';').Replace('private ','public '))) {
        throw "$class migrated fields, order or initializers"
    }
    $layout = foreach ($v in $was) {
        if ($v.Name -ceq $names[0]) { $ref[0].Text }
        if ($names -cnotcontains $v.Name) { $v.Text }
    }
    if (($layout -join ';') -cne ($direct.Text -join ';')) { throw "$class retained fields or allocation order" }
    $liveState=$live.Members | Where-Object { $_.Identifier.ValueText -ceq $class }
    $liveDirect=@(InstanceFields $live)
    $liveRef=$liveDirect | Where-Object Name -ceq $owner
    $want=$caps[$i]
    if ($owner -ceq 'challengeRoomCache') {$want-=3} # four direct clocks became one owner
    if ($liveDirect.Count -ne $want -or $liveState.ToString() -cne $state[0].ToString() -or
        $liveRef.Text -cne $ref[0].Text) {throw "$class live layout"}
    $liveAfter += $liveDirect.Count
    foreach ($t in $live.DescendantTokens()) {
        if ($names -cnotcontains $t.ValueText -or $liveState.Span.Contains($t.Span)) { continue }
        if (!$t.Parent.Parent.ToString().EndsWith("$owner.$($t.Text)",[StringComparison]::Ordinal)) {
            throw "$owner unqualified $t"
        }
    }
    $baseline = (OtherMembers $a $null) -join '|'
    $current = (OtherMembers $b $state[0]) -join '|'
    if ($current.Replace("$owner.",'') -cne $baseline) { throw "$class member or ThreadStatic drift" }
    $prior += $was.Count
    $after += $direct.Count
    $moved += $inner.Count
    $liveState.ToString()
    $liveRef.Node.ToString()
    if ($i -eq 5) {
        ($live.Members | Where-Object { $_.Identifier.Text -ceq 'TickNpcConversationLocks' }).ToString()
    }
}
if ($prior -ne 80 -or $after -ne 35 -or $liveAfter -ne 32 -or $moved -ne 61) { throw 'N4 totals' }

# Compile all real holders and the real NPC lock tick with reentrant and throwing callbacks.
$code = @"
using System;
using System.Collections.Generic;
using System.Reflection;
#pragma warning disable 0649
public sealed class N4Probe
{
    class NetPickup {} class WorldCoin {} class GameManager {} class DeferredRewardEntry {}
    class DeferredRewardLedger { public DeferredRewardLedger(int n) {} }
    class PendingFloorSweepReport {} class RoomHandler {} class ChallengeParticipant {}
    class ChallengeRoomGroup {} class Dungeon {} class GunberMuncherController {}
    class NpcMuncherCycle {} class NpcBlocknerBinding {} class NpcBlocknerFrame {}
    class TalkDoerLite {} class NpcConversationLock { public TalkDoerLite npc = new TalkDoerLite(); }
    class HostCustomChestBinding {} class Chest {} class ClientCustomChestState {}
    class GhostCorpseView {} class OwnedCompanionPet {} class LocalCompanionPet {}
    class PersonalLootTemplate {} class GUIStyle {} struct Vector2 {}
    static class W { public const int GunMaxPoints = 56; }
    bool IsClient, ClientRecoveryBlocked, fail;
    int ticks, releases, closes;
    void TickNpcCoopInteractionLeases(bool force) { ticks++; }
    bool NpcConversationLockCurrent(NpcConversationLock l) { return true; }
    bool NpcConversationLockIrreversiblyEnded(NpcConversationLock l, bool reset) { return reset; }
    void CloseNpcConversationLock(NpcConversationLock l) { closes++; }
    void ReleaseNpcConversationNativeLock(NpcConversationLock l, bool reset)
    {
        if (++releases > 2) throw new Exception("recursive release");
        TickNpcConversationLocks(true);
        if (fail) throw new InvalidOperationException();
    }
    $($projection -join [Environment]::NewLine)
    public static void Run()
    {
        N4Probe a = new N4Probe(), b = new N4Probe();
        int count = 0;
        foreach (FieldInfo f in typeof(N4Probe).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
        {
            if (!f.IsInitOnly) continue;
            object x = f.GetValue(a), y = f.GetValue(b);
            if (x == null || y == null || ReferenceEquals(x,y)) throw new Exception(f.Name);
            foreach (FieldInfo inner in f.FieldType.GetFields())
                if (inner.IsInitOnly && ReferenceEquals(inner.GetValue(x),inner.GetValue(y))) throw new Exception(inner.Name);
            count++;
        }
        if (count != 16 || a.pitSweepTransaction.lastPitSweepFloor != -1 ||
            a.pitSweepTransaction.scratchSweepPickups.Capacity != 64 ||
            a.pitSweepTransaction.scratchSweepCoins.Capacity != 64) throw new Exception("capacity");
        NpcConversationLock lease = new NpcConversationLock();
        ConversationLockState state = a.conversationLockState;
        state.npcConversationLocks.Add(lease.npc,lease);
        a.TickNpcConversationLocks(false);
        if (a.releases != 0 || state.npcConversationLocks.Count != 1) throw new Exception("valid lock");
        a.fail = true;
        try { a.TickNpcConversationLocks(true); throw new Exception("missing fault"); }
        catch (InvalidOperationException) {}
        if (state.tickingNpcConversationLocks || state.npcConversationLockSnapshot.Count != 0 ||
            state.npcConversationLocks.Count != 1 || a.ticks != 2) throw new Exception("failed callback cleanup");
        a.fail = false;
        a.TickNpcConversationLocks(true);
        a.TickNpcConversationLocks(true);
        if (a.ticks != 4 || a.closes != 2 || a.releases != 2 || state.npcConversationLocks.Count != 0 ||
            state.tickingNpcConversationLocks || state.npcConversationLockSnapshot.Count != 0) throw new Exception("release");
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[N4Probe]::Run()

# Exercise the real floor transaction and the real challenge-cache scheduler using their existing probes.
& (Join-Path $PSScriptRoot 'test_plan_2359_f1_rat_pit_sweep.ps1')
& (Join-Path $PSScriptRoot 'test_plan_2311_w2_g4_challenge_dungeon_cache.ps1')
$type = [EtgMultiplayer.F1RatPitSweep]
$p = [Activator]::CreateInstance($type,$true)
$flags = [Reflection.BindingFlags]'NonPublic,Instance'
$tx = $type.GetField('pitSweepTransaction',$flags).GetValue($p)
if ($tx.pitSweepCarryoverLedger.Capacity -ne 64) { throw 'carryover capacity' }
$type.GetMethod('FailedCaptureAndAcquisition',$flags).Invoke($p,$null)
$callback = $tx.cachedPitSweepCarryoverCallback
$log = $tx.cachedPitSweepLogBoth
if (!$callback -or !$log -or $tx.pitSweepCarryoverGm) { throw 'carryover callback state' }
$floor = [Activator]::CreateInstance($type.GetNestedType('FloorDescriptor',[Reflection.BindingFlags]::NonPublic),$true)
$commit = $type.GetMethod('TryCommitPitSweepOnce',$flags)
$tx.pendingFloorSweepReport.totalItems = 9
$commit.Invoke($p,@([uint32]1,7,$floor,'tt_forge'))
if ($tx.pendingFloorSweepReport.totalItems -ne 9) { throw 'same epoch and floor replayed' }
$commit.Invoke($p,@([uint32]2,7,$floor,'tt_forge'))
if ($tx.lastPitSweepEpoch -ne 2 -or $tx.pendingFloorSweepReport.totalItems -ne 0) { throw 'epoch change' }
$commit.Invoke($p,@([uint32]2,8,$floor,'tt_forge'))
if ($tx.lastPitSweepFloor -ne 8 -or $tx.pitSweepInProgress) { throw 'floor change' }
$type.GetMethod('FailedCaptureAndAcquisition',$flags).Invoke([Activator]::CreateInstance($type,$true),$null)
if (![object]::ReferenceEquals($callback,$tx.cachedPitSweepCarryoverCallback) -or
    ![object]::ReferenceEquals($log,$tx.cachedPitSweepLogBoth)) { throw 'callback replaced' }
"TRACK_N4_STATE_PASS C#5 holders=16 moved=$moved direct=$prior->$liveAfter (N4 -45, challenge clock -3)"
