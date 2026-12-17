#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. "$root/tools/test_input_index.ps1"

# Original direct instance fields, moved fields, private box name.
$plan = [ordered]@{
    Bosses = 120,69,'BossesState'
    ModEnemyLifecycle = 96,38,'EnemyLifecycleState'
    DeathFx = 48,7,'DeathFxState'
    BossMusic = 41,18,'BossMusicState'
    RatBossRooms = 38,18,'RatBossRoomsState'
    BossDeathView = 20,17,'BossDeathViewState'
    BossFlagProgress = 16,8,'BossFlagProgressState'
    BossDialogue = 11,11,'BossDialoguesState'
    LichCosmic = 8,8,'LichCosmicsState'
    BossDeath = 4,3,'BossDeathState'
}
$paths = foreach ($name in $plan.Keys) { "$root/src/Gameplay/Combat/EtgMultiplayer$name.cs" }
$index = New-TestInputIndex -SourceFiles $paths
$members = foreach ($tree in $index.Compilation.SyntaxTrees) {
    $name = [IO.Path]::GetFileNameWithoutExtension($tree.FilePath).Substring('EtgMultiplayer'.Length)
    $before, $moved, $kind = $plan[$name]
    $plugin = $tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    }
    $box = $plugin.Members | Where-Object { $_.Identifier.ValueText -ceq $kind }
    $direct = @($plugin.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.ToString() -notmatch '\b(static|const)\b'
    })
    $owner = @($direct | Where-Object { $_.Declaration.Type.ToString() -ceq $kind })
    $projected = @($direct.Declaration.Variables).Count
    # Undo only identified later owner migrations for the historical I1 counts.
    $later = @{
        Bosses = @('BossRoomViewLeaseCore','bossRoomViewLease','hostBossPitTilesBlocked,hostBossPitTilesRoom,bossCombatViewLeaseApplied,bossIntroMinimap,bossSavedPreventMinimap')
        ModEnemyLifecycle = @('EnemyReplicaAdmissionRuntimeCore','enemyReplicaAdmission','companionAdmissionSuppressed,lastStateBackpressureAt,spawningDummy,enemyDummiesFrame')
        BossMusic = @('BossMusicPlaybackCore','bossMusicPlayback','bossMusicTrack,bossMusicPlaying,bossMusicNextSendAt,bossMusicVictoryEnding,bossMusicStops,clientBossMusicPlaying')
    }
    if ($later.ContainsKey($name)) {
        $type,$holder,$keys = $later[$name]
        $where = Join-Path (Split-Path $tree.FilePath -Parent) ("EtgMultiplayer" + $type + '.cs')
        $coreTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($where),$tree.Options)
        if (@($coreTree.GetDiagnostics()).Count) { throw "$type syntax" }
        $actual = @($coreTree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.Text -ceq $type })
        $slots = @($actual[0].Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })
        $owned = @($direct | Where-Object { $_.ToString() -ceq "private readonly $type $holder = new $type();" })
        if ($actual.Count -ne 1 -or $owned.Count -ne 1 -or ($slots.Declaration.Variables.Identifier.Text -join ',') -cne $keys -or
            @($slots | Where-Object { $_.Modifiers.ToString() -cne 'private' }).Count) { throw "$type exact storage/ownership" }
        $projected += $slots.Count - $owned.Count
        if ($name -ceq 'ModEnemyLifecycle') { $actual[0].ToString(); $owned[0].ToString() }
    }
    if ($name -eq 'Bosses') {
        # V8 C3: exactly three direct fields became one intro lease.
        $intro = @($direct | Where-Object { $_.Declaration.Type.ToString() -ceq 'MeduziIntroCore' })
        if ($projected -ne 50 -or $intro.Count -ne 1 -or
            $intro[0].ToString() -cne 'private readonly MeduziIntroCore meduziIntroCore = new MeduziIntroCore();') {
            throw 'C3 Bosses projection'
        }
        $projected += 3 - $intro.Count
    }
    if ($name -eq 'BossMusic') {
        # Reverse M4's six fields -> one owner separately from I1 and N2.
        $playback = @($direct | Where-Object { $_.Declaration.Type.ToString() -ceq 'EtgMultiplayerBossLocalPlaybackCore' })
        if ($projected -ne 19 -or $playback.Count -ne 1 -or
            $playback[0].ToString() -cne 'private readonly EtgMultiplayerBossLocalPlaybackCore bossLocalPlayback = new EtgMultiplayerBossLocalPlaybackCore();') {
            throw 'M4 BossMusic projection'
        }
        $projected += 6 - $playback.Count
    }
    if ($name -eq 'RatBossRooms') {
        $cache = $plugin.Members | Where-Object { $_.Identifier.ValueText -ceq 'RatRoomCacheState' }
        $ref = @($direct | Where-Object { $_.Declaration.Type.ToString() -ceq 'RatRoomCacheState' })
        $fields = @($cache.Members.Declaration.Variables).Count
        if ($fields -ne 19 -or $ref.Count -ne 1 -or $projected -ne 3 -or
            $ref[0].Declaration.Variables[0].Identifier.ValueText -cne 'ratRoomCacheState' -or
            $owner[0].Declaration.Variables[0].Identifier.ValueText -cne 'ratBossRoomsState') { throw 'N2 rat projection' }
        $projected += $fields - $ref.Count
    }
    if ($box.Modifiers.ToString() -cne 'private sealed' -or $owner.Count -ne 1 -or
        $owner[0].Modifiers.ToString() -cne 'private readonly' -or
        $owner[0].Declaration.Variables[0].Initializer.Value.ToString() -cne "new $kind()" -or
        @($box.Members.Declaration.Variables).Count -ne $moved -or
        $projected -ne ($before - $moved + 1)) {
        throw "Invalid state extraction: $name"
    }
    $box.ToString()
    $owner[0].ToString()
    foreach ($member in $plugin.Members) {
        if ($member.Identifier.ValueText -cin @('GetBossStatePacket','ClearEnemyDummiesRoomCache','SetBossDeathViewLocked',
            'ClearBossDeathView','ClearBossDialogues','RestoreLichCosmic','ClearLichCosmic')) { $member.ToString() }
    }
}

# Exercise the actual boxes and cleanup methods. Only the surrounding game services are stand-ins.
$fixture = @"
using System;
using System.Collections.Generic;
public class I1Fixture {
$($members -join [Environment]::NewLine)
    class ParticleSystem {} class HealthHaver {} class EnemyDeathDescriptor {} class EnemyState {}
    class EnemySample {} class MonoBehaviour {} class RoomHandler {} class GameObject {} struct IntVector2 {}
    class ResourcefulRatController {} class RatBossRoomFrame {} class BasicTrapController {}
    class ResourcefulRatBossRoomController {} class MetalGearRatRoomController {} struct PeerHandle {}
    struct WireSessionKey {} enum PlayableCharacters {} class BossDialogueState {} class LichCosmicState {}
    static class TextBoxManager { public static bool TIME_INVARIANT; }
    const int BossRecordSize = 104;
    // Actual enemyReplicaAdmission frame cache is compiled above.
    int restored;
    void RestoreLichCosmicState(LichCosmicState entry) { restored++; }
    const int ZoomLeaseBossDeath = 1;
    const string BossDeathViewReason = "test";
    class CameraController {
        public bool ManualControl; public int OverridePosition, tracking;
        public void SetManualControl(bool on, bool unused) { ManualControl = on; }
        public void StartTrackingPlayer() { tracking++; }
    }
    class GameUIRoot {
        public void ShowCoreUI(string reason) {} public void HideCoreUI(string reason) {}
        public void ToggleLowerPanels(bool on, bool animate, string reason) {}
    }
    class Pixelator { public float fade; public int FadeColor; }
    class PlayerController {
        public bool IsGhost, IsVisible, enabled; public PlayerController sprite, renderer; public int releases;
        public void SetInputOverride(string reason) {}
        public void ClearInputOverride(string reason) { releases++; }
    }
    class GameManager {
        public static bool IsBossIntro, HasInstance; public static GameManager Instance;
        public PlayerController PrimaryPlayer; public bool IsLoadingLevel, PreventPausing;
    }
    class Authority { public bool IsActive; }
    Authority minigameAuthority = new Authority();
    bool clientBossIntro, bossCameraLeaseApplied, bossHostManualCamera, pastSceneActive, clientMechCameraApplied, bossCombatViewLeaseApplied;
    CameraController bossDeathCamera;
    object bossDeathView;
    bool IsParallelPunchoutActive() { return false; }
    void ReleaseZoomLease(int id, CameraController camera, bool unused, bool yield) {}
    void LogBoth(string text) {}

    public void Check() {
        var other = new I1Fixture();
        var packet = GetBossStatePacket(2);
        packet[5] = 7;
        if (packet != GetBossStatePacket(2) || packet[5] != 0 || packet == other.GetBossStatePacket(2))
            throw new Exception("packet scratch isolation");
        var e = enemyLifecycleState;
        enemyReplicaAdmission.CacheDummyRoomFrame(33);
        e.enemyDummiesRoom = new RoomHandler();
        e.enemyDummiesRooms = new List<RoomHandler>();
        ClearEnemyDummiesRoomCache(); ClearEnemyDummiesRoomCache();
        if (enemyReplicaAdmission.NeedsDummyRoomCheck(-1) || !enemyReplicaAdmission.NeedsDummyRoomCheck(33) || e.enemyDummiesRoom != null || e.enemyDummiesRooms != null)
            throw new Exception("room cache");
        var l = lichCosmicsState;
        l.lichCosmics.Add(1, new LichCosmicState());
        l.pendingLichCosmics.Add(2, new LichCosmicState());
        l.lichCosmicRetryKeys.Add(2); l.lichCosmicRetryCursor = 1;
        ClearLichCosmic(); ClearLichCosmic();
        if (restored != 1 || l.lichCosmics.Count + l.pendingLichCosmics.Count + l.lichCosmicRetryKeys.Count != 0 || l.lichCosmicRetryCursor != 0)
            throw new Exception("retirement");
        var d = bossDialoguesState;
        d.bossDialogueTimeInvariant = TextBoxManager.TIME_INVARIANT = true;
        d.bossDialogueSequence = 4; d.bossDialogueShown[3] = "test"; d.bossDialogueSequences[3] = 4;
        d.bossDialogues.Add(3,new BossDialogueState());
        ClearBossDialogues(); ClearBossDialogues();
        if (TextBoxManager.TIME_INVARIANT || d.bossDialogueTimeInvariant || d.bossDialogueSequence != 0 ||
            d.bossDialogues.Count + d.bossDialogueSequences.Count + d.bossDialogueShown.Count != 0)
            throw new Exception("dialogue cleanup");
        var v = bossDeathViewState;
        var camera = bossDeathCamera = new CameraController { ManualControl = true, OverridePosition = 9 };
        var pixel = v.bossDeathPixelator = new Pixelator { fade = .5f, FadeColor = 2 };
        var player = v.bossDeathPlayer = new PlayerController();
        v.bossDeathSavedManual = true; v.bossDeathSavedPosition = 4; v.bossDeathAppliedPosition = 9;
        v.bossDeathSavedFade = 1; v.bossDeathAppliedFade = .5f; v.bossDeathAppliedColor = 2;
        SetBossDeathViewLocked(true);
        ClearBossDeathView(); ClearBossDeathView();
        if (camera.ManualControl || camera.OverridePosition != 4 || camera.tracking != 1 || pixel.fade != 1 ||
            pixel.FadeColor != 0 || player.releases != 1 || bossDeathCamera != null || v.bossDeathPixelator != null)
            throw new Exception("camera restore");
        bossCameraLeaseApplied = true;
        camera.ManualControl = true; camera.OverridePosition = 8; bossDeathCamera = camera;
        pixel.fade = .25f; v.bossDeathPixelator = pixel;
        ClearBossDeathView();
        if (!camera.ManualControl || camera.OverridePosition != 8 || pixel.fade != .25f)
            throw new Exception("new camera/fade owner");
    }
}
"@
Add-Type -TypeDefinition ("using Vector3 = System.Int32; using Color = System.Int32;" + $fixture) -CompilerOptions '/langversion:5','/warn:0'
[I1Fixture]::new().Check()
'PASS I1: 10 boxes, 402 -> 215 projected direct fields incl. P3 (-187); scratch, cache, retirement, dialogue, camera restore/yield and repeat cleanup (C#5, in memory)'
