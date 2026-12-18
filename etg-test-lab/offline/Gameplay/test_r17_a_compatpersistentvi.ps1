#requires -Version 7.0
# Compile the real visual controller, floor replay/Ready gate and model producer under Framework C# 5.
# Unity objects, the prefab catalog, layout/admission dependencies and physical network are fixtures.
param([switch]$HeadProducer)
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

function Resolve-EtgmGitSrc([string]$Root, [string]$Revision, [string]$FileName) {
    $hits = @(git --no-pager --no-optional-locks --no-lazy-fetch -c core.quotePath=false -C $Root ls-tree -r --name-only --end-of-options $Revision -- src |
        Where-Object { [IO.Path]::GetFileName($_) -ceq $FileName })
    if ($LASTEXITCODE -or $hits.Count -ne 1) { throw "Expected one $FileName under src at $Revision, found $($hits.Count)" }
    "${Revision}:$($hits[0])"
}

$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Read([string]$name) {
    $path = if ([IO.Path]::GetDirectoryName($name)) { Join-Path $root $name } else { Resolve-EtgmSrc $root $name }
    $item = Get-Item -LiteralPath $path
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Link: $name" }
    [IO.File]::ReadAllText($item.FullName).Replace([string][char]13,'')
}
function Slice($source, $start, $stop) {
    $a = $source.IndexOf($start, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $start" }
    $b = $source.IndexOf($stop, $a + $start.Length, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $stop" }
    $source.Substring($a, $b - $a)
}
function Member($source, $start) {
    (Slice $source $start ([char]10 + '        }')) + [char]10 + '        }' + [char]10
}
$s = Read 'EtgMultiplayerPlayerShots.cs'
$l = Read 'EtgMultiplayerPlayerShotLease.cs'
$r = Read 'EtgMultiplayerReconnect.cs'
$wire = Read 'EtgMultiplayerProtocol.cs'
$clock = Read 'EtgMultiplayerProjectileMotion.cs'
$production = Read 'EtgMultiplayerPlayerShotProduction.cs'
$stub = Read 'etg-test-lab/offline/Gameplay/PlayerShotProductionTests.cs'
$floor = Read 'EtgMultiplayerFloors.cs'
$mod = Read 'EtgMultiplayerMod.cs'
. (Join-Path $PSScriptRoot '../Session/test_reconnect_wait.ps1') -B09Projection
$index = New-PacketDomainIndex
$world = Read 'EtgMultiplayerWorld.cs'
$unity = Read 'EtgMultiplayerCompatPersistentVisualUnity.cs'
$null = Read 'EtgMultiplayerCompatPersistentVisual.cs'
$null = Read 'EtgMultiplayerProjectileWire.cs'
if ($HeadProducer) {
    $env:GIT_NO_LAZY_FETCH = '1'
    $lines = git --no-optional-locks -C $root show (Resolve-EtgmGitSrc $root 'HEAD' 'EtgMultiplayerPlayerShotProduction.cs')
    if ($LASTEXITCODE) { throw 'No baseline producer' }
    $production = $lines -join [char]10
}
if (!$s.Contains('AdvanceSilence(BraveTime.DeltaTime, Time.frameCount) > 0.75f')) { throw 'Review receiver lease' }
# Ready is extensible: exercise both real validators on legacy, current and
# longer tails and on short packets, including a non-zero borrowed offset.
$readyShape = Get-B09PacketProjection $index @{ B05='MsgFloorReady' }

$cs = 'using System.Text;' + [char]10 + (Slice $stub 'using System;' 'private SendResult TrySendTo(')
$cs = $cs.Replace('ClientRecoveryBlocked, clientTransportReady', 'clientTransportReady')
# Add fixture-only fields after assembling all source slices.
$cs = $cs.Replace('float unscaledTime =', 'float timeScale = 1f, unscaledTime =')
$cs = $cs.Replace('public class Projectile : Component' + [char]10 + '{', 'public class Projectile : Component { public void GetComponents<T>(List<T> result) { result.Clear(); }')
$cs += Slice $stub 'private static Peer Member(' 'private static Projectile Shot('
$cs += Member $r 'private bool ClientRecoveryBlocked'
$cs += Slice $s 'private const byte MsgPlayerShots' 'private void MarkTeammateShotEnded('
$cs += (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.pendingTransportRecovery').Source + [char]10
$cs += Slice $s 'private const float PlayerShotReplayWindow' 'private float playerShotModelDiagAt'
$cs += Slice $s 'private const float PlayerShotModelKeepaliveSeconds' 'private static class PlayerShotModel'
$cs += Slice $s 'private enum PlayerShotSendDecision' 'private bool PlayerShotModelModuleCharged('
foreach ($m in @('private static ulong PlayerShotKey(', 'private static tk2dBaseSprite PlayerShotSprite(',
        'private static void ReadLocalPlayerShot(', 'private byte[] BuildPlayerShotPacket(', 'private void ForgetLocalPlayerShot(')) {
    $cs += Member $s $m
}
$cs += Slice $l 'private const int PlayerShotHeaderSize' 'private bool TryPlayerShotOwner('
$cs += Slice $l 'private bool PrepareLocalPlayerShotOwner(' 'private const int SourceClockTraceCapacity'
# Reuse only C# fixture text, never execute the R15C script. Supply moving model-eligible samples
# and keep its real packed-packet decoder, per-ID / per-destination accounting and stress assertions.
$old = Read 'etg-test-lab/offline/Gameplay/test_r15_c_playershotproducti.ps1'
$fixture = Slice $old 'private sealed partial class Peer {' 'public static int Run()'
$fixture = $fixture.Replace((Slice $fixture 'Projectile ResolvePlayerShotPrefab(' 'static void Check('), @'
static bool linear;
        static readonly Projectile prefab = new Projectile();
        Projectile ResolvePlayerShotPrefab(NetworkProjectile frame) { return linear ? prefab : null; }
        bool PlayerShotModelModuleCharged(NetworkProjectile n) { return false; }
'@ + [char]10)
$fixture = $fixture.Replace('CaptureLocalPlayerShot(p);','if (linear) p.specRigidbody.Velocity = new Vector2(0, 2); CaptureLocalPlayerShot(p);')
$fixture = $fixture.Replace('++frame;', @'
if (linear) foreach (var shot in localPlayerShots.Values)
                shot.frame.projectile.sprite.transform.position.y = 2f + 2f * (Time.unscaledTime - 11f);
            ++frame;
'@)
$fixture = $fixture.Replace('int index = (slot - 1) * N + id - 1;', @'
if (linear) Check(BitConverter.ToSingle(expanded, at + 28) == 2f
                    && BitConverter.ToSingle(expanded, at + 16) == 2f + 2f * (Time.unscaledTime - 11f), "model wire");
                int index = (slot - 1) * N + id - 1;
'@)
$fixture = $fixture.Replace('int minRepeats = int.MaxValue;', @'
if (linear) {
                Check(host.playerShotModelCreated == N && host.playerShotModelDemotions == 0
                    && host.playerShotModelCorrectionsPosition == 0 && host.playerShotModelKeepalives > 0, "not steady linear");
                foreach (var e in host.playerShotProduction.Values) Check(e.modelLinear && !e.modelPending, "not seeded");
            }
            int minRepeats = int.MaxValue;
'@)
$cs += $fixture
$cs += Slice $floor '[System.Runtime.InteropServices.StructLayout(' 'partial void CheckClientPlayerReadyForFloorLoad('
$cs += Slice $floor 'private const uint VisualReadyTag' '// #12-D3：席位保留掩码'
$cs += Member $floor 'private bool LobbySeatReadyBindingMatches('
$cs += Member $mod 'private static void WritePacketHeader('
$cs += Slice $world 'private readonly uint[] compatVisualBindings' 'private void HandleClientWorldPacket('
$cs += Member $unity 'private void ClearCompatPersistentVisualSlot('
$cs += Slice $unity 'private void HandleCompatPersistentVisualUplink(' 'private void TickCompatPersistentVisuals('
$cs += 'void TickReady() {' + (Slice $floor 'byte[] ready = BuildVisualFloorReady();' 'if (mySlot != 0 && !clientRecoveryRequired') + '}' + [char]10
$cs += (Get-B09Wire403) + [char]10 + $readyShape + [char]10
$cs += @'
        static void ReadyShape() {
            foreach (int size in new int[] { 8, 23, 24, 25, 31, 32, 33, 1164, 1200, 1201 }) {
                byte[] p = new byte[size], wrapped = new byte[size + 17];
                Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), p, 4);
                p[4] = MsgFloorReady;
                Array.Copy(p, 0, wrapped, 9, size);
                bool valid;
                Check(IsCompletePacket(p) == (size >= PacketSize)
                    && TryValidatePacketRange(wrapped, 9, size, out valid)
                    && valid == (size >= PacketSize), "Review Ready compatibility");
            }
        }
        const int PacketSize = 24;
        const byte MsgFloorReady = 12;
        private sealed partial class Peer {
            public int loadedFloor, floorReplayedFloor;
            public float lastRx;
            public uint layoutHash;
        }
        readonly Guid[] lobbyLoadReadyOwner = new Guid[4];
        readonly PeerHandle[] lobbyLoadReadyHandle = new PeerHandle[4];
        readonly uint[] lobbyLoadReadyOrigin = new uint[4];
        byte lobbyLoadMembers, lobbyLoadAcks;
        bool lobbyGameplayBegun, hostFloorLoading;
        int currentFloorDescriptor, floorTimingHostFloor, chest, cart, visualSends, relays;
        byte lastKind;
        EtgMultiplayerPlugin link;
        CompatPersistentVisualController compatPersistentVisualController;
        CompatPersistentVisualController EnsureCompatPersistentVisualController() {
            if (compatPersistentVisualController == null) compatPersistentVisualController = Controller();
            return compatPersistentVisualController;
        }
        void WriteLayoutHashToFloorReady(byte[] p) { WriteFloorsWire(p, 16, 12345u); }
        void AcceptPeerLayoutHash(Peer peer, byte[] p) { peer.layoutHash = BitConverter.ToUInt32(p, 16); }
        bool PeerLayoutAllowsBegin(Peer peer) { return peer.layoutHash == 12345; }
        bool NativeFloorReady(int n) { return true; }
        void MarkHostCommittedRecoveryJournal(Guid id) {}
        void SendHeartStorageFull() {}
        void SendSharedKeySnapshotToPeer(PeerHandle p) {}
        void SendBlankBossCapSnapshotToPeer(PeerHandle p) {}
        int BlankBossFloorCap() { return 0; }
        void BeginDrillRoomReplay(Peer p) {}
        void LogHostPeerFloorTiming(int slot, float time) {}
        void ReplayMeduziCorpseTerminals(PeerHandle h) {}
        void ReplayDoctorPresentation(Peer p) {}
        void ReplayRatBossRoomStateTo(PeerHandle h) {}
        void ReplayDoorLockSnapshotsTo(PeerHandle h) {}
        void ReplayParallelPunchoutTo(PeerHandle h) {}
        void ReplayCompatChestReconnectSnapshotsTo(PeerHandle h) { chest++; }
        void ReplayMineCartBaselineTo(PeerHandle h) { cart++; }
        // No attached/world-point VFX caches here; keep the shared binding reset.
        void ClearCompatAttachedVfxSlot(int slot) {}
        void ClearCompatWorldPointVfxSlot(int slot) { compatVisualBindings[slot] = 0; }
        void RelayWrappedPoseForOrigin(byte[] p, ushort floor, Peer peer) { relays++; }
        void SendTo(byte[] p, PeerHandle target) { link.HandleFloorReady(p, new PeerHandle(100 + mySlot)); }
        void SendWorldPacket(byte[] p, PeerHandle target) {
            byte[] wrapped = EnvelopeCodec.RentForSend(p, WireProtocol.ScopeOf(p[4]),
                (ushort)(IsClient ? myFloor : hostFloorCounter), sessionEpoch, wireSessionId, localBinding);
            try {
                WireEnvelope e; string error;
                Check(p.Length <= 1164 && wrapped.Length <= 1200 && wrapped.Length == 36 + p.Length
                    && EnvelopeCodec.TryRead(wrapped, wrapped.Length, out e, out error)
                    && e.Scope == WireProtocol.ScopeFloor && e.Floor == 4 && e.OriginBindingId == localBinding
                    && CompatPersistentVisualWire.ValidRange(wrapped, 36, p.Length, 255), "envelope/shape");
                visualSends++; lastKind = p[7];
                if (link == null) return;
                link.currentEnvelopeBinding = localBinding;
                if (IsClient) link.HandleCompatPersistentVisualUplink(p, link.remotePlayers[mySlot]);
                else link.ReceiveCompatPersistentVisual(p);
            } finally { EnvelopeCodec.ReturnAfterSend(wrapped); }
        }

        static readonly string LongKey = "v:" + new string('x',126), MidKey = "v:" + new string('y',96);
        static readonly CompatPersistentVisualAssetRegistry registry = new CompatPersistentVisualAssetRegistry();
        static CompatPersistentVisualController Controller(ICompatPersistentVisualHost sink = null) {
            return new CompatPersistentVisualController(registry, sink);
        }
        static CompatPersistentVisualRecord V(int slot, int id, string key = null) {
            return new CompatPersistentVisualRecord { Slot = (byte)slot, InstanceId = (uint)id,
                AssetKey = key ?? LongKey, ScaleX = 1, ScaleY = 1, ScaleZ = 1 };
        }
        static byte[] Attach(int slot, int id, uint seq, string key = null) {
            var rec = V(slot,id,key);
            return CompatPersistentVisualWire.EncodeAttach(ref rec,seq,255);
        }
        static byte[] Detach(int slot, int id, uint seq) {
            return CompatPersistentVisualWire.EncodeDetach((byte)slot,(uint)id,seq,255);
        }
        static bool Has(CompatPersistentVisualController c, int slot, int id, string key = null) {
            CompatPersistentVisualRecord rec;
            return c.TryGetActive((byte)slot,(uint)id,out rec) && (key == null || rec.AssetKey == key);
        }
        static byte[] Local(CompatPersistentVisualController c, int slot, int id, string key = null) {
            byte[] packet; var rec = V(slot,id,key);
            Check(c.TryLocalAttach(ref rec,255,out packet), "local attach");
            return packet;
        }
        static byte[][] Pages(CompatPersistentVisualController c, byte source = 0) {
            var pages = new byte[CompatPersistentVisualWire.MaxPages][];
            int n = c.BuildSnapshotPages(255,source,pages);
            Check(n >= 1 && n <= 11, "page count"); Array.Resize(ref pages,n); return pages;
        }
        static void Deliver(CompatPersistentVisualController client, byte[][] pages, byte local = 3) {
            for (int i = pages.Length - 1; i >= 0; --i) Check(client.ApplyFromHost(pages[i],local,255),"deliver");
        }
        sealed class VisualSink : ICompatPersistentVisualHost {
            internal int count, calls;
            internal bool clearDuringAttach;
            internal CompatPersistentVisualController owner;
            public bool AttachOrUpdateVisual(byte slot, uint id, object asset, ref CompatPersistentVisualRecord rec) {
                Check(owner.ActiveCount == count && owner.IsReplaying, "not atomic");
                byte[] ignored; Check(!owner.TryLocalAttach(ref rec,255,out ignored), "reentrant local");
                calls++;
                if (clearDuringAttach) owner.ClearAll();
                return true;
            }
            public void DetachVisual(byte slot, uint id) {
                Check(owner.ActiveCount == count && owner.IsReplaying, "detach before commit");
                calls++;
            }
            public void ClearSlotVisuals(byte slot) {}
            public void ClearAllVisuals() {}
        }
        static void Paging() {
            var h = Host(); var c = h.EnsureCompatPersistentVisualController();
            bool threw = false;
            try { EnvelopeCodec.RentForSend(new byte[16 + 7*166], WireProtocol.ScopeFloor, 4, 7, h.wireSessionId,10); }
            catch (ArgumentException) { threw = true; }
            Check(threw && WireProtocol.MaxInnerPayload == 1164,"real cap");
            for(int i=1; i<=6; i++) Local(c,0,i);
            Check(c.BuildSnapshotPacket(255).Length == 1012, "legacy six");
            Local(c,0,7);
            var seven = Pages(c);
            Check(c.BuildSnapshotPacket(255) == null && seven.Length == 2 && seven[0][12] == 6 && seven[1][12] == 1, "7x128");
            Local(c,0,7,MidKey);
            var exact = Pages(c);
            Check(exact.Length == 1 && exact[0].Length == 1164, "byte-based exact fit");
            h.SendWorldPacket(exact[0], new PeerHandle(103));
            Local(c,0,7);
            for (int s=0; s<4; s++) for(int i=s==0 ? 8 : 1; i<=16; i++) Local(c,s,i);
            Check(c.ActiveCount == 64 && c.BuildSnapshotPacket(255) == null,"no truncation");
            var full = Pages(c);
            int rows = 0;
            foreach(var p in full) {
                rows += p[12];
                Check(p.Length == 32 + 166*p[12] && p[14] == 11 && p[15] == 64,"full sizing");
                h.SendWorldPacket(p,new PeerHandle(103));
            }
            Check(rows == 64 && full.Length == 11,"missing rows");
            var sink = new VisualSink(); var dst = Controller(sink); sink.owner = dst;
            for(int i = 1; i <= 16; i++) Local(dst,3,i,"v:q");
            sink.count = 64;
            for(int i=10; i>=1; --i) Check(dst.ApplyFromHost(full[i],3,255),"page order");
            Check(!dst.ApplyFromHost(full[3],3,255) && sink.calls == 0 && dst.ActiveCount == 16, "partial/duplicate");
            byte[] torn = (byte[])full[0].Clone(); torn[16]++;
            Check(!dst.ApplyFromHost(torn,3,255) && !dst.ApplyFromHost(seven[0],3,255), "mixed cut/old");
            Check(dst.ApplyFromHost(full[0],3,255) && sink.calls == 48 && dst.ReplayGuardBlockedCount == 48, "callbacks");
            for(int s=0; s<4; s++) for(int i=1; i<=16; i++) Check(Has(dst,s,i,s==3?"v:q":LongKey),"key parity");
            Check(!dst.ApplyFromHost(full[0],3,255),"repeat");
            var lost = Pages(c);
            Check(dst.ApplyFromHost(lost[0],3,255),"start");
            for(int i=1;i<=16;i++) {
                byte[] detach; Check(c.TryLocalDetach(0,(uint)i,255,out detach),"remove");
                Local(c,0,i+16);
            }
            var good = Pages(c);
            Check(dst.ApplyFromHost(good[0],3,255) && !dst.ApplyFromHost(lost[1],3,255),"supersede");
            for(int i=1;i<good.Length;i++) Check(dst.ApplyFromHost(good[i],3,255),"repair");
            Check(Has(dst,0,32) && !Has(dst,0,1) && dst.ActiveCount == 64, "full slot replacement");
            var bad = Pages(c); bad[0][14] = 0;
            Check(!dst.ApplyFromHost(bad[0],3,255) && !CompatPersistentVisualWire.ValidRange(good[0],-1,10,255)
                && !CompatPersistentVisualWire.ValidRange(good[0],1,good[0].Length,255), "range");
            bad = Pages(c); Buffer.BlockCopy(bad[0],32,bad[1],32,166);
            Check(dst.ApplyFromHost(bad[0],3,255) && !dst.ApplyFromHost(bad[1],3,255) && Has(dst,0,32), "duplicate id");
            dst.ClearAll();
            Check(dst.ActiveCount == 0 && !dst.PagedHost, "cleanup");
            sink.count = 48;
            Deliver(dst,full);
            var partial = Pages(c);
            Check(dst.ApplyFromHost(partial[0],3,255),"partial before clear");
            dst.ClearSlot(1);
            Check(dst.ActiveCount == 32 && !dst.ApplyFromHost(partial[1],3,255), "slot invalidation");
            dst.ClearAll(); sink.calls=0; sink.clearDuringAttach=true;
            Deliver(dst,full);
            Check(sink.calls==1 && dst.ActiveCount==0 && !dst.PagedHost && !dst.IsReplaying,"nested clear");
            Console.WriteLine("PAGES 1178 rejected; 7x128=2 64x128=11 exact=1164+36 reverse/duplicate/missing/supersede/full-slot/atomic PASS");
        }

        static void DeltaOrder() {
            var h = Controller(); bool relay;
            Check(h.HandleHostUplink(Attach(1,1,9),1,255,out relay) && relay, "A");
            Check(h.HandleHostUplink(Attach(1,2,11),1,255,out relay) && relay, "B");
            Check(h.HandleHostUplink(Detach(1,1,10),1,255,out relay) && relay, "late A detach");
            Check(!h.HandleHostUplink(Attach(1,1,9),1,255,out relay) && !relay && Has(h,1,2) && !Has(h,1,1),"tombstone");
            Check(!h.HandleHostUplink(Attach(2,3,14),1,255,out relay) && !relay, "slot spoof");
            Check(h.HandleHostUplink(Attach(1,3,12),1,255,out relay),"C");
            var cut = Pages(h);
            Check(BitConverter.ToUInt32(cut[0],20) == 12 && BitConverter.ToUInt32(cut[0],24)==0,"max source cut");
            var d = Controller();
            Check(d.ApplyFromHost(Attach(1,1,9),3,255) && d.ApplyFromHost(Attach(1,2,11),3,255)
                && d.ApplyFromHost(Detach(1,1,10),3,255) && !d.ApplyFromHost(Attach(1,1,8),3,255), "client reorder");
            Check(d.ApplyFromHost(Attach(1,2,14,"v:q"),3,255) && d.ApplyFromHost(Detach(1,3,13),3,255)
                && d.ApplyFromHost(Attach(2,4,1),3,255), "post-cut");
            Deliver(d,cut);
            Check(Has(d,1,2,"v:q") && !Has(d,1,1) && !Has(d,1,3) && Has(d,2,4)
                && !d.ApplyFromHost(Attach(1,1,9),3,255) && !d.ApplyFromHost(Attach(1,3,12),3,255), "postcut merge");
            var late = Pages(h);
            Check(h.HandleHostUplink(Detach(1,2,15),1,255,out relay) && h.HandleHostUplink(Detach(1,3,16),1,255,out relay), "empty cut");
            Deliver(d,Pages(h));
            Check(!d.ApplyFromHost(late[0],3,255) && !Has(d,1,2) && !Has(d,1,3) && Has(d,2,4), "snapshot order");
            Check(!d.ApplyFromHost(h.BuildSnapshotPacket(255),3,255), "late downgrade");
            d.ClearAll();
            Check(d.ApplyFromHost(Attach(1,1,uint.MaxValue),3,255) && d.ApplyFromHost(Detach(1,1,1),3,255)
                && !d.ApplyFromHost(Attach(1,1,uint.MaxValue),3,255),"wrap");
            for (uint i=2; i<=350; i++) Check(d.ApplyFromHost(Detach(1,(int)i,i),3,255),"removal history");
            Check(!d.ApplyFromHost(Attach(1,1,1),3,255) && !d.ApplyFromHost(cut[0],3,255)
                && d.ActiveCount==0,"evicted removal");
            d.ClearSlot(1);
            Check(d.ApplyFromHost(Attach(1,1,1),3,255),"slot reuse");
            d.ClearAll(); Check(d.ApplyFromHost(Attach(1,1,1),3,255),"fresh legacy peer");
            var old = Controller(); Local(old,1,2); byte[] legacy = old.BuildSnapshotPacket(255);
            Check(d.ApplyFromHost(legacy,3,255) && Has(d,1,1) && Has(d,1,2) && !d.ApplyFromHost(legacy,3,255),"legacy sequence");
            Console.WriteLine("ORDER A10 after B11 / per-ID tombstones / cuts+later delta / stale snapshot / wrap / bounded history PASS");
        }

        static void ReadyAndRepair() {
            Time.unscaledTime=1;
            var h=Host(); var c=Client(1); var observer=Client(2);
            h.link=c; c.link=h; observer.link=h;
            var own=c.EnsureCompatPersistentVisualController();
            var p=h.remotePlayers[1];
            Local(own,1,1); // drop the original uplink
            var ready = c.BuildVisualFloorReady();
            Check(ready.Length==32 && ready[5]==1 && BitConverter.ToUInt32(ready,16)==12345
                && BitConverter.ToUInt32(ready,20)==0 && BitConverter.ToUInt32(ready,28)==11, "Ready capability");
            foreach(int offset in new int[]{5,8,12,16,28}) {
                byte[] wrong=(byte[])ready.Clone(); wrong[offset]++;
                h.HandleFloorReady(wrong,p.handle);
                Check(h.visualSends==0 && p.floorReplayedFloor==0,"floor/slot/epoch/layout gate");
            }
            c.TickReady();
            Check(h.chest==1 && h.cart==1 && p.floorReplayedFloor==4 && h.lobbyLoadReadyOrigin[1]==11
                && h.lastKind==4 && c.lastKind==5 && h.relays==0 && own.PagedHost && Has(h.compatPersistentVisualController,1,1),"lost first uplink");
            h.link=observer; observer.TickReady();
            var view=observer.compatPersistentVisualController;
            Check(Has(view,1,1) && h.chest==2 && h.cart==2,"observer baseline");
            byte[] drop; Check(own.TryLocalDetach(1,1,255,out drop),"lost final detach");
            h.link=c; c.TickReady();
            Check(c.visualSends==1 && Has(h.compatPersistentVisualController,1,1),"throttled");
            Time.unscaledTime+=2.1f; c.TickReady();
            Check(!Has(h.compatPersistentVisualController,1,1) && c.visualSends==2,"lost detach repaired");
            h.link=observer; observer.TickReady();
            Check(!Has(view,1,1) && h.cart==2,"lost downlink repaired");
            for(int i=1;i<=16;i++) Local(own,1,i);
            var owner=Pages(own,1);
            Check(owner.Length==3, "owner pages");
            h.currentEnvelopeBinding=99; h.HandleCompatPersistentVisualUplink(owner[0],p);
            h.currentEnvelopeBinding=11;
            h.HandleCompatPersistentVisualUplink(owner[2],p); h.HandleCompatPersistentVisualUplink(owner[1],p);
            Check(h.compatPersistentVisualController.ActiveCount==0,"binding and missing page");
            bool relay;
            Check(!h.compatPersistentVisualController.HandleHostUplink(owner[0],2,255,out relay) && !relay
                && !view.ApplyFromHost(owner[0],2,255),"owner direction");
            byte[] spoof=(byte[])owner[0].Clone(); spoof[32]=2;
            Check(!h.compatPersistentVisualController.HandleHostUplink(spoof,1,255,out relay),"owner forge");
            h.HandleCompatPersistentVisualUplink(owner[0],p);
            Check(h.compatPersistentVisualController.ActiveCount==16 && h.relays==0,"owner commit");
            Check(!h.compatPersistentVisualController.HandleHostUplink(Pages(h.compatPersistentVisualController)[0],1,255,out relay),"host forge");
            var delta=Attach(1,17,1);
            p.originBinding=21;
            h.RelayCompatVisual(delta,p,11);
            Check(h.relays==0,"stale relay after rebind");
            h.currentEnvelopeBinding=21;
            h.HandleCompatPersistentVisualUplink(delta,p);
            Check(h.relays==1 && h.compatPersistentVisualController.ActiveCount==1
                && Has(h.compatPersistentVisualController,1,17),"new binding clears old slot and relays");
            var old=Host(); var small=old.EnsureCompatPersistentVisualController();
            var peer=old.remotePlayers[1]; Local(small,0,1);
            var legacyReady=new byte[24]; Array.Copy(ready,legacyReady,24);
            old.HandleFloorReady(legacyReady,peer.handle);
            Check(old.visualSends==1 && old.lastKind==3, "legacy complete");
            for(int i=2;i<=7;i++) Local(small,0,i);
            peer.loadedFloor=0; old.HandleFloorReady(legacyReady,peer.handle);
            Check(old.visualSends==1 && old.cart==2 && old.chest==2 && peer.floorReplayedFloor==4, "legacy safe skip");
            byte[] stale=(byte[])ready.Clone(); stale[28]++; peer.loadedFloor=0;
            old.HandleFloorReady(stale,peer.handle);
            Check(old.visualSends==1 && peer.loadedFloor==0 && old.cart==2,"no replay via stale binding");
            peer.loadedFloor=0; old.HandleFloorReady(ready,peer.handle);
            Check(old.visualSends==3 && old.lastKind==4 && old.cart==3 && old.chest==3 && peer.floorReplayedFloor==4
                && old.lobbyLoadReadyOrigin[1]==11,"paged floor tail");
            var mixed=Client(1); mixed.link=old; Local(mixed.EnsureCompatPersistentVisualController(),1,1);
            mixed.TickReady(); Check(mixed.visualSends==0,"no owner pages without confirmation");
            Console.WriteLine("FLOOR Ready 24/32, bound negotiation, legacy safe skip, chest/cart/bookkeeping, bidirectional UDP loss PASS");
        }

        static void VisualWarm() {
            var h=Host(); var c=Client(3); var src=h.EnsureCompatPersistentVisualController();
            h.link=c; c.link=h;
            for(int s=0;s<4;s++) for(int i=1;i<=16;i++) Local(src,s,i);
            byte[] change=Attach(1,1,1000);
            int sends=0; long before=0;
            for(int i=-64;i<Warm;i++) {
                if (i==0) { sends=h.visualSends; before=Allocated(); }
                bool relay; float x=(float)(i&31);
                ProjectileWire.WriteUInt32(change,8,(uint)(1000+i));
                ProjectileWire.WriteSingle(change,20,x);
                Check(src.HandleHostUplink(change,1,255,out relay) && relay,"warm delta");
                h.SendVisualPages(h.remotePlayers[3].handle,0,3,true);
                CompatPersistentVisualRecord observed;
                Check(c.BuildVisualFloorReady().Length==32 && c.compatPersistentVisualController.ActiveCount==48
                    && c.compatPersistentVisualController.TryGetActive(1,1,out observed) && observed.OffsetX==x,"warm visual state");
            }
            long bytes=Allocated()-before;
            Console.WriteLine("VISUAL warm={0} rows=64 pages={1} allocatedBytes={2}", Warm,h.visualSends-sends,bytes);
            Check(h.visualSends-sends==Warm*11 && bytes==0,"visual GC");
        }

        static void IndependentDue() {
            linear=true;
            var h=Host(); h.Seed(1);
            h.Render(20);
            var e=h.playerShotProductionHead;
            Check(e.modelLinear && e.TargetCount==3,"linear admission");
            e.modelWarmupsLeft=0;
            h.blocked=3;
            for(int i=0;i<8 && h.playerShotProductionWouldBlock==0;i++) h.Render(20);
            Check(h.playerShotProductionWouldBlock==1 && e.GetTarget(2).lastFrameSentAt < e.GetTarget(0).lastFrameSentAt,
                "blocked model credited");
            float anchor=e.modelLastSentAt;
            h.blocked=0;
            for(int i=0;i<3 && e.GetTarget(2).lastFrameSentAt<anchor;i++) h.Render(20);
            Check(e.GetTarget(2).lastFrameSentAt > anchor && e.GetTarget(0).lastFrameSentAt==anchor
                && e.sendDecision == PlayerShotSendDecision.None && h.firstSlot==3 && h.packets==1,"shared anchor starved retry");
            Check(Time.unscaledTime-anchor < .25f,"late retry");
            Console.WriteLine("MODEL asymmetric WouldBlock / no false renewal / shared decision=None / independent retry PASS");
        }
        public static int Run() {
            Check(Wire403.Revision == 255 && Wire403.CompatibilityRevision == 403, "ad05db88 protocol");
            Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 410
                && PlayerShotProductionScanBudget == 256 && PlayerShotSendBudget == 12 && Warm >= 5000,"protocol/budget");
            registry.Register(LongKey,new object()); registry.Register(MidKey,new object()); registry.Register("v:q",new object());
            int tests=0, failures=0;
            foreach(Action test in new Action[]{ReadyShape,Paging,DeltaOrder,ReadyAndRepair,VisualWarm,IndependentDue}) {
                tests++;
                try { test(); } catch(Exception ex){ failures++; Console.WriteLine("FAIL "+ex); }
            }
            linear=true;
            foreach(int fps in new int[]{20,60,30,45,59,120,144,19,18,17}) {
                tests++;
                try { Stress(fps,fps==20?Warm:fps*12); }
                catch(Exception ex) { failures++; Console.WriteLine("FAIL model fps="+fps+" "+ex.Message); }
            }
            foreach(Action test in new Action[]{ Staggered, RetryAndClear, Recovery }) {
                tests++;
                try { test(); } catch(Exception ex){ failures++; Console.WriteLine("FAIL "+ex); }
                linear=false;
            }
            Console.WriteLine("R17A checks={0} failures={1} wire={2} compat={3} unity=false transport=fixture",tests,failures,
                WireProtocol.Revision,WireProtocol.CompatibilityRevision);
            return failures;
        }
    }
    static class SourceClock {
'@
$cs += [char]10 + (Member $clock 'internal static uint ToMillis(') + (Member $clock 'internal static float ToSeconds(')
$cs += '}}' + [char]10
$cs += Slice $wire 'namespace EtgMultiplayer' 'public struct WireSessionKey'
$cs += (Slice $wire 'public struct WireEnvelope' 'public sealed class RemotePoseGate') + '}' + [char]10
$cs += $production.Substring($production.IndexOf('namespace EtgMultiplayer'))

$cs = $cs -creplace '((?:class|struct) PlayerShot\b[^{]*\{)', '$1 public bool derivedVisual;'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('.r17a-' + [guid]::NewGuid().ToString('N'))
$source = Join-Path $dir 'Fixture.cs'
$dll = Join-Path $dir 'Fixture.dll'
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
New-Item -ItemType Directory -Path $dir -ErrorAction Stop | Out-Null
try {
    $env:TEMP = $env:TMP = $dir
    [IO.File]::WriteAllText($source,$cs,[Text.UTF8Encoding]::new($true))
    & $csc /nologo /langversion:5 /utf8output /target:library /optimize+ '/nowarn:0649,0414,0169' "/out:$dll" $source (Resolve-EtgmSrc $root 'EtgMultiplayerProjectileWire.cs') (Resolve-EtgmSrc $root 'EtgMultiplayerCompatPersistentVisual.cs') (Resolve-EtgmSrc $root 'EtgMultiplayerPacketSlice.cs')
    if ($LASTEXITCODE) { throw "csc exit $LASTEXITCODE" }
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
    $type = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)
    $failures = $type::Run()
    if ($failures) { throw "R17A failures=$failures" }
} finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    if ((Get-Item -LiteralPath $dir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'scratch replaced' }
    foreach ($item in @($source,$dll)) {
        if ([IO.File]::Exists($item)) { [IO.File]::Delete($item) }
    }
    [IO.Directory]::Delete($dir)
}
