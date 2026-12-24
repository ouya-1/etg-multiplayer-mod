#requires -Version 7
# Behavioral regression for the public visual API and its Unity adapter.
# Compile the actual codec/controller, both asset registries, Unity bridge and
# World origin checks. Only game objects, roster and synchronous transport are fixtures.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
$root = (Join-Path $PSScriptRoot '../../..')
function Read-W1212([string]$relative) {
    [IO.File]::ReadAllText((Get-TestInputPlainItem (Join-Path $root $relative)).FullName)
}
function Slice-W1212($source, $start, $stop) {
    $i = $source.IndexOf($start, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $start" }
    $j = $source.IndexOf($stop, $i + $start.Length, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $stop" }
    $source.Substring($i, $j - $i)
}
# Reuse only the R19C game doubles, not its plugin, registry or assertions.
$engine = Slice-W1212 (Read-W1212 'etg-test-lab/offline/Presentation/test_r19_c_compatpersistentvi.ps1') 'namespace UnityEngine {' 'public class tk2dSprite:tk2dBaseSprite {'
$origin = Slice-W1212 (Read-W1212 'src/World/EtgMultiplayerWorld.cs') 'private readonly uint[] compatVisualBindings' 'private void HandleClientWorldPacket('
$bridge = Read-W1212 'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatPersistentVisualUnity.cs'
if ($bridge -match '\bpartial\s+class\s+EtgMultiplayerPlugin\b') { throw 'Unity service still declares the plugin partial' }
$protocol = Read-W1212 'src/Networking/EtgMultiplayerProtocol.cs'
$constants = foreach ($name in 'Revision','CompatibilityRevision','EnvelopeSize','DatagramBudget','MaxInnerPayload') {
    $matches = [regex]::Matches($protocol, "(?m)^        public const (?:byte|int) $name = [^;\r\n]+;")
    if ($matches.Count -ne 1) { throw "Expected one WireProtocol.$name" }
    $matches[0].Value
}
$fixture = @'
using System;
using System.Collections.Generic;
using UnityEngine;
__ENGINE__
namespace EtgMultiplayer {
    static class WireProtocol {
__CONSTANTS__
    }
    public struct PeerHandle { public int id; }
    public partial class EtgMultiplayerPlugin {
        const int MaxPeers = 3;
        const byte ProtocolRevision = WireProtocol.Revision;
        internal static EtgMultiplayerPlugin Instance;
        internal sealed class Peer { public byte assignedSlot; public uint originBinding; }
        readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        readonly PeerHandle manualPeer = new PeerHandle { id = 10 };
        bool IsClient, hosting, sessionStarted = true, ready = true, ClientRecoveryBlocked;
        byte mySlot;
        uint localOriginBinding, currentEnvelopeBinding;
        const int hostFloorCounter = 3;
        byte[] last;
        int sends, broadcasts, relays, lastTarget;
        uint relayedBinding;
        bool LocalVitalsReady() { return ready; }
        tk2dBaseSprite BodySpriteFor(int slot, GameObject ghost) { return null; }
        Peer FindPeerBySlot(int slot) { Peer peer; remotePlayers.TryGetValue(slot, out peer); return peer; }
        bool RemoteIdentityAdmitted(int slot, uint binding, Peer peer) {
            return binding != 0 && peer == remotePlayers[slot] && binding == peer.originBinding;
        }
        void ClearCompatAttachedVfxSlot(int slot) {}
        void ClearCompatWorldPointVfxSlot(int slot) { compatVisualBindings[slot] = 0; }
        void SendWorldPacket(byte[] packet, PeerHandle target) { last = packet; lastTarget = target.id; sends++; }
        bool BroadcastWorldPacket(byte[] packet) { last = packet; broadcasts++; return true; }
        void RelayWrappedPoseForOrigin(byte[] packet, ushort floor, Peer source) {
            last = packet; relayedBinding = source.originBinding; relays++;
        }
__ORIGIN__
        static EtgMultiplayerPlugin Side(byte slot) {
            var p = new EtgMultiplayerPlugin { mySlot = slot, IsClient = slot != 0, hosting = slot == 0,
                localOriginBinding = (uint)(10 + slot) };
            for (byte s = 0; s <= MaxPeers; s++) {
                if (s == slot) continue;
                p.remotePlayers.Add(s, new Peer { assignedSlot = s, originBinding = (uint)(10 + s) });
                p.ghosts.Add(s, new GameObject());
            }
            return p;
        }
        bool Has(byte slot, uint id) {
            CompatPersistentVisualRecord r;
            return compatPersistentVisualController != null && compatPersistentVisualController.TryGetActive(slot, id, out r);
        }
        static bool Attach(uint id, string key) {
            return CompatApi.PublishLocalPersistentVisualAttach(id, key, new Vector3(1,2,3), new Vector3(4,5,6),
                new Color32(7,8,9,10), true, true, false, true, -12);
        }
        void Up(byte[] packet, byte connectionSlot, uint binding) {
            currentEnvelopeBinding = binding; HandleCompatPersistentVisualUplink(packet, remotePlayers[connectionSlot]);
        }
        void Down(byte[] packet, uint binding) {
            currentEnvelopeBinding = binding; ReceiveCompatPersistentVisual(packet);
        }
        static int checks;
        static void Expect(bool value, string label) { if (!value) throw new Exception(label); checks++; }
        public static void Run() {
            const string aura = "v:aura", other = "v:other"; const uint id = 7;
            GameObject main = new GameObject(), backup = new GameObject(), fallback = new GameObject();
            Expect(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 414, "wire and admission");
            Expect(!Attach(id,aura) && !CompatApi.PublishLocalPersistentVisualDetach(id), "no plugin");
            Expect(CompatApi.RegisterVisualAsset(aura,main) && CompatApi.RegisterPersistentVisualAsset(aura,backup)
                && CompatApi.RegisterPersistentVisualAsset(other,fallback), "independent registries");
            var h = Side(0); var owner = Side(1); var joiner = Side(2); var observer = Side(3);
            Instance = h; h.sessionStarted = false;
            Expect(!Attach(id,other) && !CompatApi.PublishLocalPersistentVisualDetach(id), "no session");
            h.sessionStarted = true; h.ready = false;
            Expect(!Attach(id,other) && h.broadcasts == 0, "local vitals gate");
            h.ready = true;
            Expect(Attach(id,other) && h.broadcasts == 1 && h.Has(0,id), "host publish");
            object asset; string key;
            Expect(CompatApi.TryResolvePersistentVisualAsset(aura,out asset) && ReferenceEquals(asset,main)
                && CompatApi.TryGetPersistentVisualAssetKey(main,out key) && key == aura, "PR12 priority");
            Expect(CompatApi.TryResolvePersistentVisualAsset(other,out asset) && ReferenceEquals(asset,fallback)
                && CompatApi.TryGetPersistentVisualAssetKey(fallback,out key) && key == other, "fallback");
            Instance = owner;
            Expect(!Attach(id,"v:missing") && !Attach(0,aura) && owner.sends == 0, "no unregistered or zero-id publish");
            Expect(Attach(id,aura) && owner.sends == 1 && owner.lastTarget == 10 && owner.Has(1,id), "client publish");
            byte[] delta = owner.last; uint sequence; CompatPersistentVisualRecord row;
            Expect(delta.Length == 12+38+aura.Length && delta[4] == 0x3e && delta[6] == 255
                && CompatPersistentVisualWire.TryReadAttach(delta,out sequence,out row) && sequence == 1
                && row.Slot == 1 && row.InstanceId == id && row.AssetKey == aura && row.Flags == 11
                && row.OffsetX == 1 && row.OffsetY == 2 && row.OffsetZ == 3 && row.ScaleX == 4 && row.ScaleY == 5
                && row.ScaleZ == 6 && row.ColorR == 7 && row.ColorG == 8 && row.ColorB == 9 && row.ColorA == 10
                && row.SortingOrder == -12, "published wire values");
            Expect(!ReferenceEquals(owner.EnsureCompatPersistentVisualController(),h.EnsureCompatPersistentVisualController())
                && !h.Has(1,id) && !owner.Has(0,id), "per-instance controllers");
            Expect(typeof(CompatPersistentVisualUnity).DeclaringType == null
                && !ReferenceEquals(h.compatPersistentVisualUnity, owner.compatPersistentVisualUnity)
                && ReferenceEquals(h.compatPersistentVisualUnity.Controller, h.EnsureCompatPersistentVisualController()),
                "actual namespace-level adapter and per-instance host/controller");
            int spawns = GameObject.created;
            h.Up(delta,2,12); h.Up(delta,1,77);
            Expect(h.relays == 0 && !h.Has(1,id) && GameObject.created == spawns, "foreign slot or origin");
            h.Up(delta,1,11); h.Up(delta,1,11);
            Expect(h.relays == 1 && h.relayedBinding == 11 && ReferenceEquals(h.last,delta)
                && h.Has(0,id) && h.Has(1,id) && GameObject.created == spawns + 1, "original relay and duplicate");
            h.ReplayCompatPersistentVisualsTo(new PeerHandle { id = 42 });
            byte[] snapshot = h.last;
            Expect(h.sends == 1 && h.lastTarget == 42 && snapshot[7] == 3
                && snapshot.Length == 16+2*38+aura.Length+other.Length, "late join snapshot");
            h.Up(snapshot,1,11); joiner.Down(snapshot,11);
            Expect(h.relays == 1 && !joiner.Has(1,id) && !joiner.Has(0,id), "only host may publish snapshots");
            joiner.Down(snapshot,10); observer.Down(snapshot,10);
            Expect(joiner.Has(0,id) && joiner.Has(1,id) && observer.Has(1,id) && !owner.Has(0,id), "late join isolation");
            joiner.ClearCompatPersistentVisualSlot(1); joiner.ClearCompatWorldPointVfxSlot(1);
            joiner.remotePlayers[1].originBinding = 21;
            h.ReplayCompatPersistentVisualsTo(new PeerHandle { id = 42 });
            joiner.Down(h.last,10); joiner.Down(delta,11);
            Expect(joiner.Has(0,id) && !joiner.Has(1,id) && observer.Has(1,id), "retired legacy replay and old delta");
            joiner.Down(delta,21);
            Expect(joiner.Has(1,id) && joiner.compatVisualBindings[1] == 21, "replacement may restart sequence");
            Expect(CompatApi.PublishLocalPersistentVisualDetach(id) && !owner.Has(1,id)
                && owner.last.Length == 16 && owner.last[7] == 2 && owner.sends == 2, "local detach");
            byte[] detach = owner.last;
            Expect(!CompatApi.PublishLocalPersistentVisualDetach(id) && owner.sends == 2, "duplicate local detach");
            h.Up(detach,1,77); observer.Down(detach,77); joiner.Down(detach,11);
            Expect(h.Has(1,id) && observer.Has(1,id) && joiner.Has(1,id) && h.relays == 1, "foreign detach");
            h.Up(detach,1,11); observer.Down(detach,11); h.Up(delta,1,11); observer.Down(delta,11);
            Expect(!h.Has(1,id) && !observer.Has(1,id) && h.Has(0,id) && joiner.Has(1,id) && h.relays == 2,
                "accepted detach and duplicate cannot resurrect");
            joiner.ClearCompatPersistentVisuals();
            Expect(!joiner.Has(0,id) && !joiner.Has(1,id) && h.Has(0,id) && observer.Has(0,id), "session cleanup isolation");
            Console.WriteLine("W12-12 behavior checks={0} failures=0 wire=255 compat=414 op=0x3E attach={1} detach={2} snapshot={3} Unity=false transport=fixture",
                checks,delta.Length,detach.Length,snapshot.Length);
        }
    }
}
'@
$fixture = $fixture.Replace('__ENGINE__',$engine).Replace('__CONSTANTS__',($constants -join [char]10)).Replace('__ORIGIN__',$origin)
$units = @(
    'src/Presentation/EtgMultiplayerCompatPersistentVisual.cs'
    'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatVisualAssets.cs'
    'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCompatPersistentVisualUnity.cs'
) | ForEach-Object { Join-Path $root $_ }
Invoke-H2Fixture -Name 'W1212PublicVisual' -Fixture $fixture -Units $units -Library
