#requires -Version 7
param([string]$OutputDirectory = (Join-Path $env:TEMP ('ghost-2311-' + [Guid]::NewGuid().ToString('N'))))
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($outputRoot) -ne [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $outputRoot) { throw 'OUTPUT_NOT_FRESH' }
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
        private uint localGhostShotSequence;
        private float ghostShotTime;
        private long ghostShotIntents;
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
            peer.nextLocalGhostShotAt = 9f;
            peer.ghostShotSendTimer = .03f;
            peer.ClearGhostShots(other);
            Check(peer.nextLocalGhostShotAt == 9f && peer.ghostShotSendTimer == 0f, "no active shots " + label);
            peer.ghostShots[1] = new GhostShot { frame = new GhostShotFrame { Id = 1, Slot = local } };
            peer.ghostShotSendTimer = .03f;
            for (int slot = 0; slot < 4; slot++)
                if (slot != local) peer.ClearGhostShots(slot);
            Check(peer.nextLocalGhostShotAt == 9f && peer.ghostShotSendTimer == .03f && peer.ghostShots.Count == 1, "unrelated empty slots " + label);
            peer.ghostShots[2] = new GhostShot { frame = new GhostShotFrame { Id = 2, Slot = other } };
            peer.ClearGhostShots(local);
            Check(peer.nextLocalGhostShotAt == 0f && peer.ghostShotSendTimer == .03f && peer.ghostShots.ContainsKey(2), "local clear with remote shot " + label);
            peer.nextLocalGhostShotAt = 8f;
            peer.ClearGhostShots(other);
            Check(peer.nextLocalGhostShotAt == 8f && peer.ghostShotSendTimer == 0f && peer.ghostShots.Count == 0, "last remote shot " + label);
            peer.ghostShotSendTimer = .02f;
            peer.ClearGhostShots();
            Check(peer.nextLocalGhostShotAt == 0f && peer.ghostShotSendTimer == 0f && peer.clientEndedGhostShotSeq.Count == 0, "full clear " + label);
        }
        public static int RunRegression()
        {
            if (Main() != 0 || checks != 48) throw new Exception("Delivery baseline failed");
            for (int n = 2; n <= 4; n++) { TestClear(n, false); TestClear(n, true); }
            var host = Peer(false, Guid.NewGuid(), 0);
            host.AcceptGhostShotIntent(0, new GhostShotIntent { Episode = 1, RequestSequence = 1 });
            host.sentPackets.Clear();
            host.ghostShotSendTimer = .02f;
            host.TickGhostShots(.01f);
            Check(host.sentPackets.Count == 0 && host.ghostShotSendTimer > 0f && host.ghostShotSendTimer < .02f, "missing input advances timer without early broadcast");
            host.TickGhostShots(.02f);
            Check(host.sentPackets.Count == 1 && host.ghostShotIntents == 0 && host.ghostShotSampleSequence == 2, "missing input allows periodic host state");
            Check(host.scratchGhostShots.Count == 0, "live tick releases scratch references");
            var client = Peer(true, Guid.NewGuid(), 1);
            byte[] expired = State(7, 1, GhostShotWire.MaxAge);
            client.HandleGhostShotState(expired);
            var view = client.ghostShots[1].view;
            client.TickGhostShots(.01f);
            Check(view.destroyed && client.ghostShots.Count == 0 && client.scratchGhostShots.Count == 0, "expiry releases view and scratch references");
            client.HandleGhostShotState(expired);
            client.HandleGhostShotState(State(6, 1, 0f));
            Check(client.visualCreates == 1 && client.ghostShots.Count == 0, "replay cannot resurrect expired id");
            client.HandleGhostShotState(State(7, 2, 0f));
            client.HandleGhostShotState(expired);
            Check(client.visualCreates == 2 && client.ghostShots.ContainsKey(2) && !client.ghostShots.ContainsKey(1), "same-sequence shard accepts only different id");
            client.HandleGhostShotState(State(8, 1, 0f));
            Check(client.visualCreates == 3 && client.ghostShots.ContainsKey(1) && client.clientEndedGhostShotSeq.Count == 0, "new sequence allows id and prunes ended records");
            client.scratchGhostShots.AddRange(client.ghostShots.Values);
            client.ClearGhostShots();
            Check(client.scratchGhostShots.Count == 0 && client.scratchGhostShotClear.Count == 0 && client.clientEndedGhostShotSeq.Count == 0, "full clear releases references and ended records");
            client.HandleGhostShotState(State(8, 1, 0f));
            Check(client.visualCreates == 4, "full clear permits fresh state");
            client.testInput = new BraveInput();
            client.localVitals.deaths = 0;
            client.TickGhostShots(.01f);
            Check(client.sentPackets.Count == 0 && client.localGhostShotSequence == 0 && client.ghostShotIntents == 0 && client.nextLocalGhostShotAt == 0f, "zero-death spectator cannot emit or consume cooldown");
            client.localVitals.deaths = 1;
            client.TickGhostShots(.01f);
            Check(client.sentPackets.Count == 1 && GhostShotWire.ReadIntent(client.sentPackets[0]).Episode == 1 && client.ghostShotIntents == 1, "positive death episode sends intent");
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
foreach ($signature in @('private sealed class GhostShot', 'private sealed class GhostShotEmitter',
    'private void TickGhostShots(', 'private void AcceptGhostShotIntent(', 'private void BroadcastGhostShotState(', 'private void HandleGhostShotState(',
    'private void HandleGhostShotEnd(', 'private void EndGhostShot(', 'private void ClearGhostShots(')) {
    $parts.Add((Read-Member $ghost $signature))
}
$parts.Add('} public static class SourceTickCodec {')
$parts.Add((Read-Member $protocol 'public static bool IsNewer('))
$parts.Add('} }')
[void](New-Item -ItemType Directory -Path $outputRoot)
$source = Join-Path $outputRoot 'GhostMethods.cs'
$executable = Join-Path $outputRoot 'GhostShotDelivery.exe'
[IO.File]::WriteAllText($source, ($parts -join "`n"), [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$sources = @($source, (Resolve-EtgmSrc $project 'EtgMultiplayerGhostShotWire.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerProjectileWire.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerPacketSlice.cs'), (Join-Path $PSScriptRoot 'GhostShotDeliveryTests.cs'))
& $compiler /nologo /utf8output /codepage:65001 /target:exe /langversion:5 /main:EtgMultiplayer.Regression "/out:$executable" @sources *> (Join-Path $outputRoot 'compile.log')
if ($LASTEXITCODE) { Get-Content (Join-Path $outputRoot 'compile.log'); throw 'COMPILE_FAILED' }
& $executable
if ($LASTEXITCODE) { throw 'GHOST_SHOT_REGRESSION_FAILED' }
