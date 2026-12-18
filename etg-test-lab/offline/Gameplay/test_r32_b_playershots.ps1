#requires -Version 7.0
# Real producer, receiver, owner checks and envelope codec. Offline Unity/clock/transport fixtures.
param([switch]$Baseline)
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
function Safe($path) {
    if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Link: $path"
    }
}
foreach ($p in @($root, $PSScriptRoot, (Join-Path $root 'src'))) { Safe $p }
function Read($name) {
    $path = if ([IO.Path]::GetDirectoryName($name)) { Join-Path $root $name } else { Resolve-EtgmSrc $root $name }
    Safe $path
    [IO.File]::ReadAllText($path).Replace([string][char]13,'')
}
function Candidate($name) {
    if (!$Baseline) { return Read $name }
    $env:GIT_NO_LAZY_FETCH = '1'
    $lines = git --no-pager --no-optional-locks -c core.fsmonitor=false -C $root show --no-ext-diff --no-textconv (Resolve-EtgmGitSrc $root 'HEAD' $name)
    if ($LASTEXITCODE) { throw "HEAD input missing: $name" }
    $lines -join [char]10
}
function Slice($s, $a, $b) {
    $i = $s.IndexOf($a,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $a" }
    $j = $s.IndexOf($b,$i+$a.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $b" }
    $s.Substring($i,$j-$i)
}
if ($Baseline) { Write-Host 'NEGATIVE CONTROL: HEAD (both shot sources)' }
$shots = Candidate 'EtgMultiplayerPlayerShots.cs'
$producer = Candidate 'EtgMultiplayerPlayerShotProduction.cs'
$stub = Read 'etg-test-lab/offline/Gameplay/PlayerShotModelTests.cs'
$net = Read 'EtgMultiplayerProjectileNativeCapture.cs'
$coalesce = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force -Filter 'EtgMultiplayerModSendCoalesce.cs')
if ($coalesce.Count -ne 1) { throw "Expected one EtgMultiplayerModSendCoalesce.cs, found $($coalesce.Count)" }
$mod = Read ([IO.Path]::GetRelativePath($root, $coalesce[0].FullName))
$wire = Read 'EtgMultiplayerProtocol.cs'
$cs = 'using System.Text;' + [char]10 + (Slice $stub 'using System;' 'internal static class CompatShotShell')
$cs = $cs.Replace('public class Collection {','public class Collection { public int GetInstanceID() { return GetHashCode(); }')
$cs += Slice $stub 'public enum ChannelId' 'private static bool ProjectileMatches('
$cs += Slice $net 'private static bool ProjectileMatches(' 'private void RegisterHostProjectile('
$cs += Slice $stub 'private static tk2dSprite CreateRocketSprite(' 'private SendResult TrySendTo('
$cs += Slice $stub 'private void LogBoth(' 'private void Step('
$cs = $cs.Replace('private void NoteTeammateAuthoritativeShot(int slot, PlayerShot shot) { }',
    'private void NoteTeammateAuthoritativeShot(int slot, PlayerShot shot) { notes++; }')
$cs = $cs.Replace('FromWireGunId(ushort id) { return id; }','FromWireGunId(ushort id) { return id == 65000 ? NoRemoteGun : id; }')
$cs = $cs.Replace('SampleArrivalTime() { return Time.unscaledTime; }','SampleArrivalTime() { return Time.unscaledTime - delay; }')
$cs += (Slice $mod 'private readonly Dictionary<PeerHandle, Peer> pendingTransportRecovery' ';') + ';' + [char]10
$cs += Slice $shots 'private const byte MsgPlayerShots' 'private void InstallPlayerShotHooks('
$cs += Slice $shots 'private static ulong PlayerShotKey(' 'private struct RemoteCasingTrigger'
$cs += $shots.Substring($shots.IndexOf('private void RelayPlayerShotPacket('))
$cs += Slice $wire 'namespace EtgMultiplayer' 'public struct WireSessionKey'
$cs += (Slice $wire 'public struct WireEnvelope' 'public sealed class RemotePoseGate') + '}' + [char]10
$cs += $producer.Substring($producer.IndexOf('namespace EtgMultiplayer')) + [char]10
# Reuse R31B's C# regressions without executing another script or editing its fixtures.
$prior = Slice (Read 'etg-test-lab/offline/Gameplay/test_r31_b_playershots.ps1') 'namespace EtgMultiplayer {' "'@"
$cs += $prior.Replace('SendResult TrySendTo(', 'SendResult Send31(').Replace('public static int Run()', 'static int Run31()')
$cs += @'
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        readonly byte[] decoded = new byte[PlayerShotProductionBatchCapacity];
        readonly int[,] frames = new int[4,4], ended = new int[4,4], history = new int[4,1025];
        readonly uint[,] lastId = new uint[4,4], endSeq = new uint[4,4], endSample = new uint[4,4];
        readonly int[] attemptsBySlot = new int[4];
        bool observing;
        int blockedEnd = -1, blockedPose = -1, packets, peak, blocked;
        float delay;

        static EtgMultiplayerPlugin Room() {
            var p = Host(); p.observing = true; return p;
        }
        SendResult TrySendTo(byte[] packet, PeerHandle target) {
            if (!observing) return Send31(packet,target);
            WireEnvelope env; string reason;
            Require(EnvelopeCodec.TryRead(packet,packet.Length,out env,out reason) && packet.Length <= 1200
                && env.WireSessionId == wireSessionId && env.SessionEpoch == sessionEpoch
                && env.Floor == (IsClient ? myFloor : hostFloorCounter), "envelope");
            int dest = target.id-100;
            int n = env.InnerLength;
            byte type = packet[env.InnerOffset+4];
            if (ShotRecordLayout.IsPacked(packet,type)) {
                Require(ShotRecordLayout.IsComplete(packet,type), "packed shape");
                ShotRecordLayout.ExpandInto(packet,type,decoded);
                n = ShotRecordLayout.ExpandedLength(packet,type);
            } else Buffer.BlockCopy(packet,env.InnerOffset,decoded,0,n);
            bool end = type == MsgPlayerShotEnds;
            int src = decoded[5];
            Require(IsCompletePlayerShotPacket(decoded,end,0,n) && src != dest && dest >= 0 && dest < 4
                && BitConverter.ToUInt32(decoded,16) == env.OriginBindingId
                && env.OriginBindingId == (src == (IsClient ? mySlot : 0) ? localBinding : remotePlayers[src].originBinding)
                && !peers[target].transportRecoveryPending, "wire, echo or identity");
            packets++; attemptsBySlot[dest]++;
            if (dest == (end ? blockedEnd : blockedPose)) { blocked++; return SendResult.WouldBlock; }
            for (int i = 0; i < decoded[6]; i++) {
                uint id = BitConverter.ToUInt32(decoded, PlayerShotHeaderSize + i*(end ? 4 : PlayerShotRecordSize));
                Require(id != 0, "zero id");
                if (end) {
                    if (src == 0 && id <= 1024) history[dest,id]++;
                    ended[src,dest]++;
                    endSeq[src,dest] = BitConverter.ToUInt32(decoded,8);
                    endSample[src,dest] = BitConverter.ToUInt32(decoded,20);
                } else {
                    frames[src,dest]++;
                    lastId[src,dest] = id;
                }
            }
            if (onSend != null) onSend();
            return SendResult.Sent;
        }
        void Tick(float dt = .0625f) {
            Advance(dt);
            packets = 0;
            TickPlayerShotProduction(dt);
            peak = Math.Max(peak,packets);
            Require(peak <= 12 && playerShotProductionSendFailures == 0, "packet budget or sink failure");
        }
        void Relay(int slot, byte[] data) {
            Peer source = remotePlayers[slot];
            currentEnvelopeBinding = source.originBinding;
            ProjectileWire.WriteUInt32(data,16,currentEnvelopeBinding);
            RelayPlayerShotPacket(data,source.handle,data[4] == MsgPlayerShotEnds);
        }
        void Fill(int slot, int start, int count, bool relay) {
            for (int i = start; i < start+count; i+=20) {
                var data = Pose((uint)i,(uint)i,Math.Min(20,start+count-i));
                if (relay) Relay(slot,data);
                else {
                    currentEnvelopeBinding = 11;
                    Require(slot==1 && HandlePlayerShots(data), "fixture occupancy");
                }
            }
        }
        int Visible(int slot) {
            int count = 0;
            foreach (var shot in teammateShots.Values) if (shot.frame.owner == slot) count++;
            return count;
        }
        static void Fairness() {
            var p = Room();
            p.Fill(1,1,1024,true);
            Require(p.Visible(1)==1024 && p.playerShotProduction.Count==1024, "uncontested borrowing");
            p.Relay(2,Pose(1,1));
            for (int i=0;i<6;i++) p.Tick();
            Require(p.lastId[2,3]==1 && p.lastId[2,1]==1 && p.Visible(2)==1 && p.Visible(1)==1023,
                "full slot 1 blocked slot 2 visibility or fan-out");
            p.Fill(1,1025,240,true);
            p.Fill(2,2,1023,true);
            p.Fill(3,1,1024,true);
            Require(p.teammateShots.Count==1024 && p.Visible(1)>=341 && p.Visible(2)>=341 && p.Visible(3)>=341
                && p.playerShotProduction.Count==3072 && !p.playerShotProduction.ContainsKey(PlayerShotKey(1,1025))
                && p.playerShotProduction.ContainsKey(PlayerShotKey(3,1024)), "per-source reservations");
            for (int i=0;i<1024;i++) { if (i%128==0) Advance(.0625f); p.Capture(1); }
            Require(p.playerShotLocalReserved==1024 && p.playerShotProduction.Count==4096, "lost local share");
            Console.WriteLine("FAIR visible={0}/{1}/{2} local={3} production={4} 2to3={5}",
                p.Visible(1),p.Visible(2),p.Visible(3),p.playerShotLocalReserved,p.playerShotProduction.Count,p.frames[2,3]);
            p.remotePlayers[1].originBinding = 21;
            p.Relay(1,Pose(5000,1));
            Require(p.playerShotProduction.ContainsKey(PlayerShotKey(1,5000))
                && !p.playerShotProduction.ContainsKey(PlayerShotKey(1,1)), "replacement quota");
        }
        static void Hidden() {
            var p = Room();
            p.Fill(1,1,1024,false);
            int initial = p.notes;
            var key = PlayerShotKey(1,2000);
            p.Relay(1,Pose(2000,uint.MaxValue));
            p.Tick();
            Require(p.notes==initial && !p.teammateShots.ContainsKey(key) && p.lastId[1,3]==2000
                && p.lastId[1,2]==2000 && p.frames[1,1]==0, "valid undrawn row not relayed");
            p.Relay(1,Pose(2000,uint.MaxValue));
            var mismatch = Pose(2000,1,2);
            mismatch[PlayerShotHeaderSize+6]++;
            p.Relay(1,mismatch);
            p.Tick();
            Require(p.frames[1,3]==2 && p.lastId[1,3]==2001 && p.shotStaleSequenceDrops==1
                && p.shotDescriptionDrops==1, "mixed stale or changed description");
            var duplicate = Pose(2002,2,2);
            ProjectileWire.WriteUInt32(duplicate,PlayerShotHeaderSize+PlayerShotRecordSize,2002);
            p.Relay(1,duplicate);
            p.delay = .75f;
            var late = Pose(2003,3);
            ProjectileWire.WriteUInt32(late,20,SourceMillisNow()-750u);
            p.Relay(1,late);
            p.delay = 0;
            p.Tick();
            Require(p.frames[1,3]==2 && p.playerShotProductionExpired==1, "shape or arrival age");
            p.Relay(1,Pose(2000,4));
            p.Relay(1,Pose(1,5,1,true));
            p.Relay(1,Pose(2000,4));
            Require(!p.teammateShots.ContainsKey(key), "duplicate admitted after capacity changed");
            p.Relay(1,Pose(2000,6));
            Require(p.notes==initial+1 && p.teammateShots[key].frame.sequence==6, "first late visual");
            p.Relay(1,Pose(2000,7,1,true));
            p.Relay(1,Pose(2000,8));
            Require(!p.teammateShots.ContainsKey(key) && p.IsTeammateShotEnded(1,2000), "end lost");
            p.Tick();
            Require(p.endSeq[1,3] == 7 && p.frames[1,3]==2, "wrong relay end or resurrection");
        }
        static void Reclaimed() {
            var p = Room();
            p.Fill(1,1,1024,false);
            p.Relay(2,Pose(1,1));
            uint evicted = 0;
            for (uint i=1; i<=1024; i++) if (!p.teammateShots.ContainsKey(PlayerShotKey(1,i))) evicted=i;
            Require(evicted != 0 && !p.IsTeammateShotEnded(1,evicted), "unfair or hard eviction");
            int notes = p.notes;
            p.Relay(1,Pose(evicted,1100));
            p.Tick();
            Require(p.lastId[1,3]==evicted && p.notes==notes, "evicted row not relayed");
            p.Relay(2,Pose(1,2,1,true));
            p.Relay(1,Pose(evicted,1101));
            Require(p.teammateShots[PlayerShotKey(1,evicted)].firstSeen==10f
                && p.notes==notes && p.latches==notes && p.casings==notes, "trigger replayed after eviction");
        }
        static void Shell() {
            var p = Room();
            p.Fill(1,1,1024,false);
            p.remotePlayers[2].playerShotShell = true;
            var shell = Pose(3000,2000);
            ProjectileWire.WriteUInt16(shell,PlayerShotHeaderSize+4,65000);
            p.Relay(1,shell);
            p.Tick();
            Require(p.frames[1,2]==1 && p.frames[1,3]==0, "unknown template leaked to legacy target");
            var hinted = Pose(3001,2001);
            hinted[PlayerShotHeaderSize+8] = CompatShotShell.Kind;
            hinted[PlayerShotHeaderSize+9] |= CompatShotShell.ChargedArt;
            p.Relay(1,hinted);
            p.Tick();
            Require(p.frames[1,2]==2 && p.lastId[1,3]==3001 && p.decoded[PlayerShotHeaderSize+8]==2,
                "hinted shell conversion");
        }
        static void FinalOrder() {
            var p = Room();
            p.blockedPose = 3;
            var final = Pose(9,44);
            final[PlayerShotHeaderSize+9] |= PlayerShotTerminalReplay;
            p.Relay(1,final);
            p.Relay(1,Pose(9,45,1,true));
            uint sample = SourceMillisNow();
            p.Tick();
            Require(p.frames[1,2]==1 && p.frames[1,3]==0 && p.ended[1,2]+p.ended[1,3]==0, "terminal order");
            p.blockedPose = -1;
            p.Tick();
            Require(p.frames[1,3]==1 && p.ended[1,2]==1 && p.ended[1,3]==0, "per-recipient terminal birth");
            p.Tick();
            Require(p.ended[1,3]==1 && p.endSeq[1,3]==45 && p.endSample[1,3]==sample
                && p.playerShotProduction.Count==0, "source end stamp or retained relay");
        }
        void Wave() {
            var shots = new Projectile[1024];
            for (int i=0;i<shots.Length;i++) {
                if ((i&127)==0) Advance(.0625f);
                shots[i]=Capture(i+1);
            }
            Require(playerShotLocalReserved==1024 && localPlayerShots.Count==1024, "local capacity");
            foreach (var shot in shots) ForgetLocalPlayerShot(shot,false);
            int before = ended[0,1]+ended[0,2];
            Tick();
            Require(playerShotLocalReserved==1024 && ended[0,1]+ended[0,2]==before
                && playerShotReplayFramesSent>0, "replay window shortened");
            Tick(.25f);
            for (int i=0;i<5;i++) Tick();
            Require(playerShotLocalReserved==0 && pendingPlayerShotEnds.Count==0 && pendingPlayerShotReplays.Count==0
                && playerShotProduction.Count==0 && productionPool.freeLocalShots.Count==1024
                && productionPool.freeProduction.Count==4096, "slow end pinned local pairs");
        }
        static void Slow() {
            var p = Room();
            p.blockedEnd=3;
            p.Wave();
            for (int i=1;i<=1024;i++)
                Require(p.history[1,i]>0 && p.history[2,i]>0 && p.history[3,i]==0, "first end not isolated");
            for (int i=0;i<20;i++) p.Tick();
            Require(p.blocked>=20 && p.pendingTransportRecovery.Count==0, "premature expiry or recovery");
            p.Capture(3);
            p.Tick();
            Require(p.lastId[0,1]==1025 && p.lastId[0,2]==1025, "healthy capture stalled");
            int healthy = p.ended[0,1];
            p.blockedEnd=-1;
            for (int i=0;i<5;i++) p.Tick();
            for (int i=1;i<=1024;i++) Require(p.history[3,i]>0, "retry lost after long block");
            Require(p.ended[0,1]==healthy && p.history[3,1]>1, "repeat scope or timing");
            p.Tick(1.125f);
            int done=p.ended[0,3]; p.Tick();
            Require(p.ended[0,3]==done && p.ended[0,1]==healthy, "successful end did not drain");
            Console.WriteLine("SLOW blocked={0} released=1024 healthyNext=1025 retried=1024 peakPackets={1}",p.blocked,p.peak);
        }
        static void Overflow() {
            var p = Room();
            p.blockedEnd=3;
            for (int i=0;i<4;i++) {
                p.Wave();
                p.Tick(1.125f);
                Require(p.pendingTransportRecovery.Count==0, "recovery before capacity");
            }
            var next = p.Capture(1);
            p.ForgetLocalPlayerShot(next,false);
            p.Tick(.25f);
            var slow=p.remotePlayers[3];
            Require(p.pendingTransportRecovery.Count==1 && p.pendingTransportRecovery[slow.handle]==slow
                && slow.transportRecoveryPending && !p.remotePlayers[1].transportRecoveryPending
                && !p.remotePlayers[2].transportRecoveryPending, "overflow did not schedule only the slow connection");
            int sent=p.attemptsBySlot[3];
            p.Capture(1); p.Tick();
            Require(p.attemptsBySlot[3]==sent && p.lastId[0,1]==4098 && p.lastId[0,2]==4098,
                "unhealthy route or lost healthy work after saturation");
            Console.WriteLine("FULL delayed=4096 recoverySlot=3 healthyNext=4098");
        }
        static void DuplicateEnds() {
            var p = Room();
            // 1,200 IDs over one repeat interval exceed the old 1,024-ID visual history.
            // Repeated ends must not create a second relay obligation or renew its clock.
            for (int i=0;i<5;i++) p.Relay(1,Pose((uint)(1+240*i),(uint)(100+i),240,true));
            for (int i=0;i<3;i++) p.Tick();
            for (int repeat=0;repeat<4;repeat++) {
                for (int i=0;i<5;i++) p.Relay(1,Pose((uint)(1+240*i),(uint)(200+10*repeat+i),240,true));
                p.Tick();
                Require(p.pendingTransportRecovery.Count==0 && p.endSeq[1,2]<200 && p.endSeq[1,3]<200,
                    "duplicate end renewed queue or escalated a healthy route");
            }
            p.Relay(1,Pose(1,300));
            p.Tick(1.125f);
            Require(p.packets==0 && p.notes==0, "repeat deadline or stale pose after end");
        }
        static void MixedEnds() {
            var p = Room();
            p.Capture(2);
            for (uint n=1;n<=32;n++) {
                var shot=p.Capture(1);
                p.ForgetLocalPlayerShot(shot,false);
                for (int slot=1;slot<=3;slot++) p.Relay(slot,Pose(n,n,1,true));
                p.Tick(.25f);
                for (int to=1;to<=3;to++) {
                    Require(p.history[to,n+1]>0 && p.frames[0,to]>0, "local end or pose starved");
                    for (int from=1;from<=3;from++)
                        if (from!=to) Require(p.endSeq[from,to]==n, "healthy relay end fell behind");
                }
            }
        }
        static void Routes() {
            var p = Room();
            p.blockedEnd=3;
            p.Relay(1,Pose(8,9,1,true));
            p.Relay(1,Pose(8,10,1,true));
            p.Tick();
            Require(p.ended[1,2]==1 && p.ended[1,3]==0 && p.endSeq[1,2]==9, "duplicate or uncredited end");
            p.remotePlayers[3].connectionGeneration++;
            p.blockedEnd=-1;
            p.Tick();
            Require(p.ended[1,2]==2 && p.ended[1,3]==0, "old target reused");
            p.remotePlayers[1].originBinding=23;
            p.Tick();
            Require(p.ended[1,2]==2, "retired owner sent");
            p.Relay(1,Pose(8,1,1,true));
            p.Tick();
            Require(p.ended[1,2]==3 && p.ended[1,3]==1 && p.endSeq[1,2]==1, "replacement end");
            p.ClearPlayerShotState(true); p.hostFloorCounter++;
            p.Tick();
            Require(p.packets==0, "floor retained work");
        }
        static void Reentry() {
            var p = Room();
            p.Relay(1,Pose(40,10,240,true));
            p.onSend=delegate {
                p.onSend=null;
                p.TickPlayerShotProduction(0);
                p.ClearPlayerShotState(true);
                p.hostFloorCounter++;
                p.Capture(4);
            };
            p.Tick();
            Require(p.ended[1,2]==240 && p.ended[1,3]==0 && p.playerShotLocalReserved==1, "stale callback fan-out");
            p.Tick();
            Require(p.frames[0,3]==1 && p.ended[1,3]==0, "replacement not isolated");
        }
        static void ClientEnd() {
            var p = SeparateClient(true); p.observing=true; p.blockedEnd=0;
            var shot = p.Capture(1);
            p.Tick();
            p.ForgetLocalPlayerShot(shot,false);
            p.Tick(.25f);
            p.Tick(1.5f);
            Require(p.playerShotLocalReserved==0 && p.blocked==2 && p.ended[1,0]==0, "client target or timeout");
            p.blockedEnd=-1; p.Tick();
            p.Tick(.9375f);
            Require(p.ended[1,0]==2, "repeat window did not start at first success");
            p.Tick(.0625f);
            Require(p.ended[1,0]==2, "exact repeat boundary");
        }
        static void WarmHidden() {
            var p=Room();
            p.Fill(1,1,1024,false);
            var data = Pose(1100,2000,20);
            long bytes=0;
            for (int i=0;i<Warm+128;i++) {
                if (i==128) bytes=Alloc();
                ProjectileWire.WriteUInt32(data,8,(uint)i+2000);
                ProjectileWire.WriteUInt32(data,20,SourceMillisNow());
                p.Relay(1,data); p.Tick();
            }
            bytes=Alloc()-bytes;
            Console.WriteLine("WARM hidden n={0} rows=20 targets=2 allocatedBytes={1}",Warm,bytes);
            Require(bytes==0 && p.frames[1,2]==(Warm+128)*20 && p.frames[1,3]==p.frames[1,2]
                && p.notes==1024 && p.teammateShots.Count==1024 && p.shotCapacityDrops==(Warm+128)*20, "hidden GC or coverage");
        }
        static void WarmReclaim() {
            var p=Room();
            gun.DefaultModule.shootStyle=ProjectileModule.ShootStyle.Charged;
            p.Fill(1,1,1024,false);
            var birth=Pose(1,1); var end=Pose(1,2,1,true); var resume=Pose(1,1025);
            long bytes=0;
            // Warm both the 1,024-row timeout FIFO and 4,096-ID end de-duplicator.
            for (int i=0;i<Warm+4200;i++) {
                if (i==4200) bytes=Alloc();
                ProjectileWire.WriteUInt32(birth,8,(uint)(2*i+1));
                ProjectileWire.WriteUInt32(birth,20,SourceMillisNow());
                ProjectileWire.WriteUInt32(birth,PlayerShotHeaderSize,(uint)i+1);
                p.Relay(2,birth);
                p.Tick();
                uint donor=0;
                foreach (var item in p.endedTeammateShotsBySlot[1].silent) { donor=item.Key; break; }
                Require(donor!=0 && p.lastId[2,3]==i+1, "no reclaim or relay");
                ProjectileWire.WriteUInt32(end,8,(uint)(2*i+2));
                ProjectileWire.WriteUInt32(end,20,SourceMillisNow());
                ProjectileWire.WriteUInt32(end,PlayerShotHeaderSize,(uint)i+1);
                p.Relay(2,end);
                ProjectileWire.WriteUInt32(resume,8,(uint)i+1025);
                ProjectileWire.WriteUInt32(resume,20,SourceMillisNow());
                ProjectileWire.WriteUInt32(resume,PlayerShotHeaderSize,donor);
                p.currentEnvelopeBinding=11;
                Require(p.HandlePlayerShots(resume) && p.teammateShots.Count==1024, "failed to resume donor");
                p.Tick(.25f);
            }
            bytes=Alloc()-bytes;
            Console.WriteLine("WARM reclaim/relay/end/resume n={0} allocatedBytes={1}",Warm,bytes);
            Require(bytes==0 && p.notes==1024+Warm+4200 && p.ended[2,3]>=Warm+4200
                && p.pendingTransportRecovery.Count==0, "reclaim GC or lifecycle");
        }
        static void WarmEnds() {
            var p=Room();
            var shot=Shot(1);
            long bytes=0;
            for (int i=0;i<Warm+128;i++) {
                if (i==128) bytes=Alloc();
                p.blockedEnd=(i&7)<4 ? 3 : -1;
                p.CaptureLocalPlayerShot(shot);
                p.ForgetLocalPlayerShot(shot,false);
                p.Tick(); p.Tick(.25f);
            }
            bytes=Alloc()-bytes;
            Console.WriteLine("WARM capture/replay/end/retry n={0} blocked={1} peakPackets={2} allocatedBytes={3}",
                Warm,p.blocked,p.peak,bytes);
            Require(bytes==0 && p.watches==Warm+128 && p.blocked>=Warm/2 && p.playerShotLocalReserved==0
                && p.ended[0,1]>Warm && p.ended[0,3]>Warm && p.pendingTransportRecovery.Count==0, "end GC or coverage");
        }
        public static int Run() {
            Run31();
            Case("4P borrowing + production quotas",Fairness);
            Case("undrawn order, validation, late presentation",Hidden);
            Case("reclaimed row no double trigger",Reclaimed);
            Case("undrawn shell compatibility",Shell);
            Case("terminal before end per target",FinalOrder);
            Case("1024 local releases + blocked first end",Slow);
            Case("target overflow recovery",Overflow);
            Case("duplicate relay ends across visual-history turnover",DuplicateEnds);
            Case("concurrent 4P end groups and live pose",MixedEnds);
            Case("end-only, owner and target rebind",Routes);
            Case("240-row send callback / floor change",Reentry);
            Case("client physical host + exact repeat boundary",ClientEnd);
            Case("full-table warm GC",WarmHidden);
            Case("fair-share turnover warm GC",WarmReclaim);
            Case("end/retry warm GC",WarmEnds);
            Console.WriteLine("R32B checks={0} failures={1} wire={2} compat={3} unity=false transport=fixture",
                checks,failures,ProtocolRevision,WireProtocol.CompatibilityRevision);
            return failures;
        }
    }
}
'@
$files = foreach ($name in 'PlayerShotLease','ProjectileMotion','ProjectileWire','CompatShotShellWire','AllocA1Pilot') {
    $file = Resolve-EtgmSrc $root "EtgMultiplayer$name.cs"
    Safe $file
    $file
}
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('.r32b-' + [guid]::NewGuid().ToString('N'))
$source = Join-Path $dir 'Fixture.cs'
$dll = Join-Path $dir 'Fixture.dll'
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
New-Item -ItemType Directory -Path $dir -ErrorAction Stop | Out-Null
try {
    Safe $dir
    $env:TEMP = $env:TMP = $dir
    [IO.File]::WriteAllText($source,$cs,[Text.UTF8Encoding]::new($true))
    & $csc /nologo /langversion:5 /utf8output /target:library /optimize+ '/nowarn:0649,0414,0169' "/out:$dll" $source @files
    if ($LASTEXITCODE) { throw "csc exit $LASTEXITCODE" }
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
    $plugin = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
    if ($plugin::Run()) { throw 'R32B failed' }
} finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    Safe $dir
    foreach ($item in @($source,$dll)) {
        if ([IO.File]::Exists($item)) { Safe $item; [IO.File]::Delete($item) }
    }
    [IO.Directory]::Delete($dir)
}
