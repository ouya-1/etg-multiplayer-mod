#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$type = 'EtgMultiplayer.EtgMultiplayerPlugin'

# Resolve the lifecycle across partials, including the real duration getter and its floor inputs.
$fields = @(
    'MaxPeers Magic MsgCoopLife CoopLifeRecordSize RescueRadius RescuePulseTimeout RecoverySeconds coopLifeReplication combatProgress'
    'LifePhaseAlive LifePhaseDowned LifePhaseReviving LifePhaseCancelled LifePhaseReviveCommitted LifePhaseRecovering'
    'LifeProfileNone LifeProfileDowned LifeProfileReviving LifeProfileRecovering'
    'LifeReasonNone LifeReasonLethal LifeReasonProgress LifeReasonRescuerMoved LifeReasonRescuerDamaged'
    'LifeReasonRescuerLost LifeReasonCommitted LifeReasonRecovered LifeReasonFloorLoad LifeReasonMidRunWait'
) -split ' '
$ids = @(
    foreach ($field in $fields) { "F:$type.$field" }
    "T:$type.CoopLife"
    "T:$type.RescueChannel"
    "T:$type.RescueCancellation"
    "T:$type.LifecycleWord"
    "P:$type.RescueDuration"
    "P:$type.activeFloorDifficultyRules"
    "P:$type.runFloorDifficulty"
    "F:$type.checkpointCodecAndState"
    'T:EtgMultiplayer.CoopLifeReplicationCore'
    "M:$type.GetActiveFloorPlayerCount"
    "M:$type.GetActiveFloorDifficultyRules"
    "M:$type.GetCoopLife(System.Int32)"
    "M:$type.SetLifePhase($type.CoopLife,System.Byte,System.Byte)"
    "M:$type.LifeIsDown(System.Byte)"
    "M:$type.TickHostRescues(System.Single)"
    "M:$type.CommitCoopRevival(System.Int32,System.Int32,System.Int32,System.Int32,EtgMultiplayer.CoopRevivalKind)"
    "M:$type.BuildCoopLifePacket"
    "M:$type.BroadcastCoopLife"
    "M:$type.TickCoopLifecycle(System.Single)"
)
$members = New-TestProjection -Index $index -MemberIds $ids
$shared = New-TestProjection -Index $index -MemberIds @(
    'T:EtgMultiplayer.CombatReplicationProgressCore'
    'T:EtgMultiplayer.CoopRevivalKind'
    'T:EtgMultiplayer.RunFloorDifficultySelectionCore'
    'T:EtgMultiplayer.DifficultyPresetId'
    'T:EtgMultiplayer.RunDifficultyRules'
    'T:EtgMultiplayerMod.DifficultyRewardsPolicy'
)

$difficultyStorage = New-TestProjection -Index $index -MemberIds @(
    'F:EtgMultiplayer.HostCheckpointCodecAndState.runFloorDifficulty',
    'P:EtgMultiplayer.HostCheckpointCodecAndState.RunFloorDifficulty'
)
$harness = @'
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Mathf = System.Math;
using EtgMultiplayerPlugin = ReviveSnapshot2311;
#pragma warning disable 0649, 0414
/* shared */
public sealed class ReviveSnapshot2311
{
    /* production */

    // Offline environment: four connected, stationary players on a normal floor and no transport.
    ReviveSnapshot2311()
    {
        runFloorDifficulty.LockOnRunStart(MaxPeers + 1, RunDifficultyRules.CreateNormal());
    }
    static class Time { public static float unscaledTime; }
    internal struct Vector2
    {
        public float x, y;
        public static Vector2 zero;
        public float sqrMagnitude { get { return x*x + y*y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b)
        {
            return new Vector2 { x = a.x - b.x, y = a.y - b.y };
        }
    }
    class GameManager
    {
        public static GameManager Instance = new GameManager();
        public bool IsPaused, IsFoyer, IsLoadingLevel;
    }
    class PlayerRunStats { public double damageTaken; public int revives, revision; }
    class Player { public Player healthHaver; public bool PreventAllDamage; }
    struct Wait { public int Slot; }
    Wait reconnectWait;
    Player coopProtectedPlayer;
    PlayerRunStats stats = new PlayerRunStats();
    bool hosting = true, sessionStarted = true, IsClient, localDowned, localHeroFinished;
    bool settlementPending, settlementFinalized, coopChestMode;
    int hostFloorCounter;
    internal sealed class PendingEnemyHit {}
    // Inspect and align the real owner's timer, including the 60 Hz float boundary.
    static readonly System.Reflection.FieldInfo sendTimer = typeof(CoopLifeReplicationCore).GetField("coopLifeSendTimer",
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    float coopLifeSendTimer {
        get { return (float)sendTimer.GetValue(coopLifeReplication); }
        set { sendTimer.SetValue(coopLifeReplication, value); }
    }
    Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
    Dictionary<int, RescueChannel> rescueChannels = new Dictionary<int, RescueChannel>();
    List<RescueCancellation> rescueCancellations = new List<RescueCancellation>();
    List<byte[]> sent = new List<byte[]>();
    void BroadcastRunPacket(byte[] data) { sent.Add(data); }
    Guid ParticipantForSlot(int slot) { return Guid.Empty; }
    PlayerRunStats GetRunStats(int slot) { return stats; }
    bool IsCoopDown(int slot) { return GetCoopLife(slot).downed; }
    bool TryCoopPosition(int slot, out Vector2 v) { v = Vector2.zero; return true; }
    bool TryCoopAnchor(int slot, out Vector2 v) { v = Vector2.zero; return true; }
    bool RescueInRange(Vector2 a, Vector2 b, float r) { return (a-b).sqrMagnitude <= r*r; }
    void PublishRescueCancellation(int slot, RescueChannel c, byte reason)
    {
        throw new Exception("Unexpected cancellation: " + reason);
    }
    void LogBoth(string text) {}
    void TraceSettlementVisible() {}
    void ApplyHostDirectedGhostWait() {}
    void ApplyLocalCoopRevival() {}
    void UpdateLocalRecovery() {}
    void TickCoopStrandedGunHide() {}
    void TickCoopDodgeEndGunHide() {}
    void TickRevivalTraversalTrace() {}
    void TickLocalRescueInput(float dt) {}
    void TickTeamWipeRelease(float dt) {}
    void UpdateCoopChestMode() {}

    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
    void Down(int slot)
    {
        CoopLife life = GetCoopLife(slot);
        life.deaths = 1;
        SetLifePhase(life, LifePhaseDowned, LifeReasonLethal);
    }
    byte Phase(int packet, int slot)
    {
        byte[] data = sent[packet];
        Check(data[4] == 0x60, "Wrong packet type");
        return data[16 + slot * CoopLifeRecordSize + 1];
    }
    void Run(int hz, int commitTick, bool other)
    {
        string label = hz + " Hz, other=" + other + ": ";
        float dt = 1f / hz;
        Down(1);
        if (other) Down(2);
        rescueChannels[0] = new RescueChannel { target = 1, death = 1 };
        int heartbeats = 0;
        for (int tick = 1; tick <= commitTick + 1; tick++)
        {
            Time.unscaledTime = tick * dt;
            if (tick == commitTick)
            {
                Check(heartbeats > 1, label + "no periodic snapshots");
                // Six float subtractions at 60 Hz can leave a tiny positive remainder.
                // Exercise the natural 50 Hz collision and explicitly align the 60 Hz one.
                if (hz == 60) coopLifeSendTimer = dt;
                Check(coopLifeSendTimer > 0f && coopLifeSendTimer <= dt, label + "expected timer collision");
                if (other) rescueChannels[3] = new RescueChannel { target = 2, death = 1 };
            }
            foreach (RescueChannel c in rescueChannels.Values) c.lastPulse = Time.unscaledTime;
            bool due = coopLifeSendTimer <= dt;
            sent.Clear();
            TickCoopLifecycle(dt);
            if (tick < commitTick)
            {
                Check(sent.Count == (due ? 1 : 0), label + "heartbeat at " + tick);
                Check(GetCoopLife(1).phase == LifePhaseReviving, label + "premature commit");
                if (due)
                {
                    heartbeats++;
                    Check(Phase(0, 1) == LifePhaseReviving && coopLifeSendTimer == 0.1f, label + "wrong heartbeat");
                }
            }
            else if (tick == commitTick)
            {
                Check(sent.Count == (other ? 2 : 1), label + "packet count at " + tick + ": " + sent.Count);
                Check(Phase(0, 1) == LifePhaseReviveCommitted, label + "missing commit");
                if (other)
                {
                    Check(Phase(0, 2) == LifePhaseDowned && Phase(1, 2) == LifePhaseReviving
                        && Phase(1, 1) == LifePhaseReviveCommitted, label + "late slot change lost");
                }
            }
            else
            {
                Check(sent.Count == 1 && Phase(0, 1) == LifePhaseRecovering, label + "missing next-tick recovery");
            }
        }
    }
    void Guards()
    {
        coopLifeSendTimer = 0.03f;
        hosting = false;
        BroadcastCoopLife();
        hosting = true;
        IsClient = true;
        BroadcastCoopLife();
        IsClient = false;
        sessionStarted = false;
        BroadcastCoopLife();
        Check(sent.Count == 0 && coopLifeSendTimer == 0.03f, "Inactive broadcast changed state");
        sessionStarted = true;
        BroadcastCoopLife();
        Check(sent.Count == 1 && coopLifeSendTimer == 0.1f, "Host broadcast did not restart timer");
    }
    public static void Test()
    {
        new ReviveSnapshot2311().Run(50, 151, false);
        new ReviveSnapshot2311().Run(60, 181, false);
        new ReviveSnapshot2311().Run(50, 151, true);
        new ReviveSnapshot2311().Run(60, 181, true);
        new ReviveSnapshot2311().Guards();
    }
}
'@
$holder = 'internal static class WireProtocol {' + (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.WireProtocol.MaxPeers').Source + '}' + 'internal sealed class HostCheckpointCodecAndState {' + $difficultyStorage.Code + '}'
$production = $members.Code.Replace('EtgMultiplayer.HostCheckpointCodecAndState','HostCheckpointCodecAndState')
$code = $harness.Replace('/* shared */', $shared.Code + [Environment]::NewLine + $holder).Replace('/* production */', $production)
Add-Type -TypeDefinition $code -CompilerOptions $members.CompilerOptions
[ReviveSnapshot2311]::Test()
Write-Output 'PASS #2311 item 15: 50/151, 60/181, recovery, later slot, heartbeat and host guards'
