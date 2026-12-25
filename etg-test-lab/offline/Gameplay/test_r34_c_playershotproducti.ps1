#requires -Version 7.0
# Real relay admission, producer, envelope codec and end receiver. No sockets or Unity.
param([switch]$Baseline)
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'PlayerShotModelFixture.ps1')
$prior = Read (Join-Path $PSScriptRoot 'test_r31_b_playershots.ps1')
$cs = New-ShotModelFixture (Read (Unit PlayerShots)) (Candidate PlayerShotProduction)
$cs += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
$cs += Slice $prior 'const int Warm = 8192;' 'SendResult TrySendTo('
$cs += Slice $prior 'static byte[] Pose(' 'void Expire('
$cs += @'
        const int Seed = 4200, Size = Seed + Warm + 1;
        readonly byte[] endPacket = Pose(1,101,1,true);
        readonly uint[] samples = new uint[Size];
        readonly int[] sources = new int[Size], retries = new int[4];
        readonly int[,] copies = new int[4,Size];
        readonly float[,] firstAt = new float[4,Size], lastAt = new float[4,Size];
        int packets, peak, poses, blocked, blocks;
        float maxSecond;
        EtgMultiplayerPlugin receiver;

        static EtgMultiplayerPlugin ActiveHost() {
            var p = Host();
            p.Capture(1); // One continuing local pose for each of the three recipients.
            return p;
        }
        void Enqueue(int id, int slot = 1) {
            sources[id] = slot;
            samples[id] = SourceMillisNow();
            var peer = remotePlayers[slot];
            currentEnvelopeBinding = peer.originBinding;
            ProjectileWire.WriteUInt32(endPacket,8,(uint)(100+id));
            ProjectileWire.WriteUInt32(endPacket,16,currentEnvelopeBinding);
            ProjectileWire.WriteUInt32(endPacket,20,samples[id]);
            ProjectileWire.WriteUInt32(endPacket,PlayerShotHeaderSize,(uint)id);
            RelayPlayerShotPacket(endPacket,peer.handle,true);
        }
        SendResult TrySendTo(byte[] data, PeerHandle target) {
            WireEnvelope e; string error;
            int dest = target.id-100;
            Require(EnvelopeCodec.TryRead(data,data.Length,out e,out error) && ++packets <= 12 && dest>=1 && dest<=3,
                "budget, target or envelope");
            int start = e.InnerOffset, source = data[start+5];
            bool end = data[start+4]==MsgPlayerShotEnds;
            Require(e.WireSessionId==wireSessionId && e.SessionEpoch==sessionEpoch && e.Floor==hostFloorCounter
                && e.OriginBindingId==BitConverter.ToUInt32(data,start+16) && dest!=source
                && e.OriginBindingId==(source==0 ? localBinding : remotePlayers[source].originBinding)
                && IsCompletePlayerShotPacket(data,end,start,e.InnerLength) && data[start+6]==1,
                "mixed groups, stale identity or invalid header");
            if (!end) {
                Require(source==0 && (poses & (1<<dest))==0,"duplicate pose");
                poses |= 1<<dest;
                return SendResult.Sent;
            }
            int id = BitConverter.ToInt32(data,start+PlayerShotHeaderSize);
            Require(source==sources[id] && BitConverter.ToInt32(data,start+8)==100+id &&
                BitConverter.ToUInt32(data,start+20)==samples[id],"lost original source, sequence or sample");
            if (dest==blocked) { blocks++; return SendResult.WouldBlock; }
            float now = Time.unscaledTime;
            if (++copies[dest,id]==1) firstAt[dest,id]=now;
            else {
                Require(now-lastAt[dest,id]>=ProjectileSnapshotInterval && now-firstAt[dest,id]<1f,
                    "same tick, early retry or renewed repeat window");
                retries[dest]++;
                if (copies[dest,id]==2) maxSecond=Math.Max(maxSecond,now-firstAt[dest,id]);
                // The first datagram was accepted but not delivered. Feed only the retry to the real receiver.
                if (receiver!=null && dest==2 && id==1) {
                    receiver.currentEnvelopeBinding=e.OriginBindingId;
                    var payload=new byte[e.InnerLength];
                    Buffer.BlockCopy(data,start,payload,0,e.InnerLength);
                    Require(receiver.HandlePlayerShotEnds(payload),"receiver rejected the repeat");
                }
            }
            lastAt[dest,id]=now;
            return SendResult.Sent;
        }
        void Tick(int expectedPoses=14) {
            packets=poses=0;
            Advance(.0625f);
            TickPlayerShotProduction(.0625f);
            peak=Math.Max(peak,packets);
            Require(poses==expectedPoses && playerShotProductionSendFailures==0 && pendingTransportRecovery.Count==0,
                "pose starvation, invalid output or unnecessary recovery");
        }
        static void WrongBinding() {
            var sender=Host();
            var owner=sender.remotePlayers[1];
            sender.currentEnvelopeBinding=sender.remotePlayers[2].originBinding;
            sender.RelayPlayerShotPacket(Pose(7,1),owner.handle,false);
            sender.RelayPlayerShotPacket(Pose(7,2,1,true),owner.handle,true);
            sender.Tick(0);
            Require(sender.packets==0 && sender.teammateShots.Count==0 && !sender.IsTeammateShotEnded(1,7)
                && owner.highestPlayerShotId==0,"foreign envelope accepted");
            sender.Enqueue(7); sender.Tick(0);
            Require(sender.copies[2,7]==1 && sender.copies[3,7]==1,"valid owner lost after foreign envelope");
        }
        static void Continuous() {
            var p=ActiveHost();
            p.receiver=Client(2);
            p.receiver.currentEnvelopeBinding=11;
            Require(p.receiver.HandlePlayerShots(Pose(1,1)) && p.receiver.teammateShots.Count==1,"receiver birth");
            int cutoff=0;
            for (int i=1;i<=48;i++) {
                p.Enqueue(i);
                if (i>1) p.RelayPlayerShotPacket(Pose(1,(uint)(9000+i),1,true),p.remotePlayers[1].handle,true);
                p.Tick();
                Require(p.copies[2,i]==1 && p.copies[3,i]==1,"live input displaced a first send");
                if (i==1) Require(p.receiver.teammateShots.Count==1,"missing first datagram fixture");
                if (i==16) cutoff=p.copies[2,1];
            }
            int covered=0;
            for (int i=1;i<=32;i++)
                for (int slot=2;slot<=3;slot++) if (p.copies[slot,i]>=2) covered++;
            Console.WriteLine("STREAM mature={0}/64 firstIdCopies={1} worstSecondMs={2:F2} receiverEnds={3}",
                covered,p.copies[2,1],p.maxSecond*1000f,p.receiver.teammateShotsEnded);
            Require(covered==64 && p.maxSecond<.75f && p.copies[2,1]==cutoff && p.receiver.teammateShotsEnded==1
                && p.receiver.IsTeammateShotEnded(1,1) && p.receiver.teammateShots.Count==0,
                "old groups starved, delivered late or resurrected by upstream repeats");
        }
        static void OneSpare() {
            var p=ActiveHost();
            p.Enqueue(100,3); p.Tick(); // Keep a retry ready even at the otherwise idle first destination.
            for (int i=1;i<=36;i+=4) {
                for (int j=i;j<i+4;j++) p.Enqueue(j);
                p.Tick();
                for (int j=i;j<i+4;j++) Require(p.copies[2,j]==1 && p.copies[3,j]==1,"retry displaced a first send");
                Require(p.packets==12,"unused retry slot");
            }
            Console.WriteLine("SPARE first=8 poses=3 retrySlots={0}/{1}/{2}",p.retries[1],p.retries[2],p.retries[3]);
            Require(p.retries[1]==3 && p.retries[2]==3 && p.retries[3]==3,"one spare slot always went to the same target");
        }
        static void Backpressure() {
            var p=ActiveHost(); p.blocked=3;
            for (int i=1;i<=20;i++) { p.Enqueue(i); p.Tick(); }
            Require(p.blocks==20 && p.copies[3,1]==0 && p.copies[2,1]>1,"failed route retried in-tick or blocked healthy repeats");
            p.blocked=0;
            for (int i=21;i<=32;i++) { p.Enqueue(i); p.Tick(); }
            Require(p.copies[3,1]>1 && p.copies[3,20]>1 && p.playerShotProductionWouldBlock==20,
                "first success clock or backlog recovery");
        }
        static void Replacement() {
            var p=ActiveHost();
            p.Enqueue(1); p.Tick();
            p.remotePlayers[3].connectionGeneration++;
            p.Enqueue(2); p.Tick(6);
            Require(p.copies[3,1]==1 && p.copies[2,1]==2 && p.copies[3,2]==1,"old destination or lost healthy repeat");
            p.remotePlayers[1].originBinding=21;
            p.Enqueue(3); p.Tick(4);
            Require(p.copies[2,2]==1 && p.copies[3,2]==1 && p.copies[2,3]==1 && p.copies[3,3]==1,"origin rebind");
        }
        static void WarmStream() {
            var p=ActiveHost();
            for (int i=1;i<=Seed;i++) { p.Enqueue(i); p.Tick(); }
            int before=p.retries[2]+p.retries[3];
            long bytes=Alloc();
            for (int i=Seed+1;i<Size;i++) { p.Enqueue(i); p.Tick(); }
            bytes=Alloc()-bytes;
            int repeats=p.retries[2]+p.retries[3]-before;
            Console.WriteLine("WARM n={0} retries={1} peakPackets={2} allocatedBytes={3}",Warm,repeats,p.peak,bytes);
            Require(bytes==0 && repeats==7*Warm && p.peak==12 && p.copies[2,Size-1]==1 && p.copies[3,Size-1]==1,
                "warm allocation or retry coverage");
        }
        public static int Run() {
            Require(ProtocolRevision==255 && WireProtocol.CompatibilityRevision==ShotCompatibility && PlayerShotSendBudget==12
                && MaxPeers==3 && PlayerShotEndRepeatWindow==1f && Warm>=5000,"contract");
            Case("reject wrong envelope binding before relay",WrongBinding);
            Case("unique sequences plus lost first copy",Continuous);
            Case("single spare rotates across targets",OneSpare);
            Case("WouldBlock is isolated by target",Backpressure);
            Case("old target and owner retire",Replacement);
            Case("steady relay, repeat and pose GC",WarmStream);
            Console.WriteLine("R34C checks={0} failures={1} wire={2} compat={3} unity=false transport=fixture",
                checks,failures,ProtocolRevision,WireProtocol.CompatibilityRevision);
            return failures;
        }
    }
}
'@
Invoke-ShotModelFixture $cs
