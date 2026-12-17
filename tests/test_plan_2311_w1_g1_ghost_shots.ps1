#requires -Version 7
param([string]$OutputDirectory)
. (Join-Path $PSScriptRoot 'test_track_n3_state.ps1')
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
function Read-Member([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing member $signature" }
    $brace = $text.IndexOf('{', $start)
    $depth = 0
    for ($offset = $brace; $offset -lt $text.Length; $offset++) {
        if ($text[$offset] -eq '{') { $depth++ }
        elseif ($text[$offset] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $text.Substring($start, $offset - $start + 1) }
        }
    }
    throw "Unclosed member $signature"
}
$ghost = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $project 'EtgMultiplayerGhostShots.cs')
$protocol = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs')
$parts = [Collections.Generic.List[string]]::new()
$parts.Add(@'
using System;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine
{
    public partial struct Vector2
    {
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x-b.x, a.y-b.y); }
        public float ToAngle() { return 35f; }
    }
}
public static class BraveTime { public static float DeltaTime = .01f; }
public partial class GameManager { public bool IsFoyer; public PlayerController PrimaryPlayer = new PlayerController(); }
public enum ColliderType { HitBox }
public class PlayerController
{
    public bool IsGhost = true, AcceptingNonMotionInput = true, SuppressThisClick;
    public PlayerController specRigidbody { get { return this; } }
    public Vector2 GetUnitCenter(ColliderType type) { return Vector2.zero; }
}
public static class GungeonActions { public enum GungeonActionType { Shoot } }
public class BraveInput
{
    public BraveInput ActiveActions { get { return this; } }
    public BraveInput ShootAction { get { return this; } }
    public bool IsPressed = true;
    public bool GetButtonUp(GungeonActions.GungeonActionType type) { return false; }
    public bool GetButtonDown(GungeonActions.GungeonActionType type) { return false; }
    public bool GetButton(GungeonActions.GungeonActionType type) { return IsPressed; }
    public void ConsumeButtonUp(GungeonActions.GungeonActionType type) { }
    public void ConsumeButtonDown(GungeonActions.GungeonActionType type) { }
}
public static class GhostShotAimMethod { public static Vector3 Invoke(PlayerController player, object args) { return new Vector3(1, 1, 0); } }
namespace EtgMultiplayer
{
    public static class Regression
    {
        public static int Main() { return EtgMultiplayerPlugin.RunRegression(); }
    }
    public partial class EtgMultiplayerPlugin
    {
        private const float GhostShotLifetime = GhostShotWire.MaxAge, GhostShotInterval = .2f;
        private uint LocalOriginBinding() { return 99u; }
        private bool localDowned = true, CheckpointLocalBlocked;
        private readonly CoopLife localVitals = new CoopLife();
        private readonly object manualPeer = new object();
        private BraveInput testInput;
        private bool LocalVitalsReady() { return true; }
        private bool BackgroundInputGuardActive() { return false; }
        private bool CoopSlotConnected(int slot) { return coopLives.ContainsKey(slot); }
        private bool TryGetBraveInput(PlayerController player, out BraveInput input) { input = testInput; return input != null; }
        private void SendWorldPacket(byte[] packet, object peer) { sentPackets.Add(packet); }
        private static byte[] State(uint sequence, uint id, float age)
        {
            return GhostShotWire.BuildState(ProtocolRevision, sequence, new List<GhostShotFrame> {
                new GhostShotFrame { Slot = 1, Id = id, Episode = 1, RequestSequence = id, Age = age }
            });
        }
        private static void TestClear(int players, bool client)
        {
            int local = client ? players - 1 : 0;
            int other = client ? 0 : 1;
            string label = players + (client ? " client" : " host");
            var peer = Peer(client, Guid.NewGuid(), local);
            for (int i = 0; i < players; i++)
                if (i != local) peer.coopLives[i] = new CoopLife { identity = Guid.NewGuid() };
            peer.ghostShotState.nextLocalGhostShotAt = 9f;
            peer.ghostShotState.ghostShotSendTimer = .03f;
            peer.ClearGhostShots(other);
            Check(peer.ghostShotState.nextLocalGhostShotAt == 9f && peer.ghostShotState.ghostShotSendTimer == 0f, "no active shots " + label);
            peer.ghostShotState.ghostShots[1] = new GhostShot { frame = new GhostShotFrame { Id = 1, Slot = local } };
            peer.ghostShotState.ghostShotSendTimer = .03f;
            for (int slot = 0; slot < 4; slot++)
                if (slot != local) peer.ClearGhostShots(slot);
            Check(peer.ghostShotState.nextLocalGhostShotAt == 9f && peer.ghostShotState.ghostShotSendTimer == .03f && peer.ghostShotState.ghostShots.Count == 1, "unrelated empty slots " + label);
            peer.ghostShotState.ghostShots[2] = new GhostShot { frame = new GhostShotFrame { Id = 2, Slot = other } };
            peer.ClearGhostShots(local);
            Check(peer.ghostShotState.nextLocalGhostShotAt == 0f && peer.ghostShotState.ghostShotSendTimer == .03f && peer.ghostShotState.ghostShots.ContainsKey(2), "local clear with remote shot " + label);
            peer.ghostShotState.nextLocalGhostShotAt = 8f;
            peer.ClearGhostShots(other);
            Check(peer.ghostShotState.nextLocalGhostShotAt == 8f && peer.ghostShotState.ghostShotSendTimer == 0f && peer.ghostShotState.ghostShots.Count == 0, "last remote shot " + label);
            peer.ghostShotState.ghostShotSendTimer = .02f;
            peer.ClearGhostShots();
            Check(peer.ghostShotState.nextLocalGhostShotAt == 0f && peer.ghostShotState.ghostShotSendTimer == 0f && peer.ghostShotState.clientEndedGhostShotSeq.Count == 0, "full clear " + label);
        }
        public static int RunRegression()
        {
            if (Main() != 0 || checks != 48) throw new Exception("Delivery baseline failed");
            for (int n = 2; n <= 4; n++) { TestClear(n, false); TestClear(n, true); }
            var host = Peer(false, Guid.NewGuid(), 0);
            host.AcceptGhostShotIntent(0, new GhostShotIntent { Episode = 1, RequestSequence = 1 }, 99u);
            host.BroadcastGhostShotState();
            host.sentPackets.Clear();
            host.ghostShotState.ghostShotSendTimer = .02f;
            Time.frameCount++; host.TickGhostShots(.01f);
            Check(host.sentPackets.Count == 0 && host.ghostShotState.ghostShotSendTimer > 0f && host.ghostShotState.ghostShotSendTimer < .02f, "missing input advances timer without early broadcast");
            Time.frameCount++; host.TickGhostShots(.02f);
            Check(host.sentPackets.Count == 1 && host.ghostShotState.ghostShotIntents == 0 && host.ghostShotState.ghostShotSampleSequence == 2, "missing input allows periodic host state");
            Check(host.ghostShotState.scratchGhostShots.Count == 0, "live tick releases scratch references");
            var client = Peer(true, Guid.NewGuid(), 1);
            byte[] expired = State(7, 1, GhostShotWire.MaxAge);
            client.HandleGhostShotState(expired);
            var view = client.ghostShotState.ghostShots[1].view;
            client.TickGhostShots(.01f);
            Check(view.destroyed && client.ghostShotState.ghostShots.Count == 0 && client.ghostShotState.scratchGhostShots.Count == 0, "expiry releases view and scratch references");
            client.HandleGhostShotState(expired);
            client.HandleGhostShotState(State(6, 1, 0f));
            Check(client.visualCreates == 1 && client.ghostShotState.ghostShots.Count == 0, "replay cannot resurrect expired id");
            client.HandleGhostShotState(State(7, 2, 0f));
            client.HandleGhostShotState(expired);
            Check(client.visualCreates == 2 && client.ghostShotState.ghostShots.ContainsKey(2) && !client.ghostShotState.ghostShots.ContainsKey(1), "same-sequence shard accepts only different id");
            client.HandleGhostShotState(State(8, 1, 0f));
            Check(client.visualCreates == 3 && client.ghostShotState.ghostShots.ContainsKey(1) && client.ghostShotState.clientEndedGhostShotSeq.Count == 0, "new sequence allows id and prunes ended records");
            client.ghostShotState.scratchGhostShots.AddRange(client.ghostShotState.ghostShots.Values);
            client.ClearGhostShots();
            Check(client.ghostShotState.scratchGhostShots.Count == 0 && client.ghostShotState.scratchGhostShotClear.Count == 0 && client.ghostShotState.clientEndedGhostShotSeq.Count == 0, "full clear releases references and ended records");
            client.HandleGhostShotState(State(8, 1, 0f));
            Check(client.visualCreates == 4, "full clear permits fresh state");
            client.testInput = new BraveInput();
            client.localVitals.deaths = 0;
            client.TickGhostShots(.01f);
            Check(client.sentPackets.Count == 0 && client.ghostShotState.localGhostShotSequence == 0 && client.ghostShotState.ghostShotIntents == 0 && client.ghostShotState.nextLocalGhostShotAt == 0f, "zero-death spectator cannot emit or consume cooldown");
            client.localVitals.deaths = 1;
            client.TickGhostShots(.01f);
            Check(client.sentPackets.Count == 1 && GhostShotWire.ReadIntent(client.sentPackets[0]).Episode == 1 && client.ghostShotState.ghostShotIntents == 1, "positive death episode sends intent");
            client.ClearGhostShots(3);
            client.TickGhostShots(.01f);
            Check(client.sentPackets.Count == 1, "empty-slot clear cannot bypass cooldown");
            client.ClearGhostShots(1);
            client.TickGhostShots(.01f);
            Check(client.sentPackets.Count == 2, "local clear resets cooldown");
            if (failures == 0) Console.WriteLine("PASS 2311 W1 G1 ghost shots checks=" + checks);
            return failures == 0 ? 0 : 1;
        }
'@)
# Include the actual classes, holder, reference and cross-partial receive sequence.
$first = $ghost.IndexOf('private sealed class GhostShot', [StringComparison]::Ordinal)
$last = $ghost.IndexOf('private void TickGhostShots(', [StringComparison]::Ordinal)
if ($first -lt 0 -or $last -le $first) { throw 'Ghost state slice missing' }
$parts.Add($ghost.Substring($first,$last-$first))
foreach ($signature in @(
    'private void TickGhostShots(', 'private void AcceptGhostShotIntent(', 'private void BroadcastGhostShotState(', 'private void HandleGhostShotState(',
    'private void HandleGhostShotEnd(', 'private void EndGhostShot(', 'private void ClearGhostShots(')) {
    $parts.Add((Read-Member $ghost $signature))
}
$parts.Add('} public static class SourceTickCodec {')
$parts.Add((Read-Member $protocol 'public static bool IsNewer('))
$parts.Add('} }')
$code = @(($parts -join "`n"))
foreach ($file in 'EtgMultiplayerGhostShotWire.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerPacketSlice.cs') {
    $code += [IO.File]::ReadAllText((Resolve-N3Source (Join-Path $project 'src') $file))
}
$code += [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'GhostShotDeliveryTests.cs'))
$run = Invoke-N3Fixture $code 'EtgMultiplayer.Regression'
$run.Lines
if ($run.ExitCode -ne 0) { throw 'Ghost delivery failed' }
