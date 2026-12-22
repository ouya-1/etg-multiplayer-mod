#requires -Version 7.0
# Fresh pwsh -NoProfile -File etg-test-lab/offline/Presentation/test_plan_2101_audio_cumack_eval.ps1
# Offline, in-memory only. Compare current code against a hypothetical negotiated extension.
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$delivery = Get-Content -LiteralPath (Resolve-EtgmSrc $root 'EtgMultiplayerAuthoredAudioDelivery.cs') -Raw
$protocol = Get-Content -LiteralPath (Resolve-EtgmSrc $root 'EtgMultiplayerProtocol.cs') -Raw
$constants = foreach ($name in 'Revision','EnvelopeSize','DatagramBudget','MaxInnerPayload','Magic') {
    $line = [regex]::Match($protocol, "public const (?:byte|uint|int) $name = [^;]+;").Value
    if (!$line) { throw "Missing WireProtocol.$name" }
    $line
}
$probe = @'
namespace EtgMultiplayer {
using W = AuthoredAudioDeliveryWire;
using Sender = AuthoredAudioDeliverySender;
using Inbox = AuthoredAudioDeliveryInbox;
internal static class WireProtocol {
// wire constants
}

public static class AudioEval2101 {
    const byte Rev = WireProtocol.Revision;
    const int Trials = 16, Budget = 8;
    class Stats {
        public int Acks, AckBytes, Data, DataBytes, Retries, Drops, Shuffles;
        public int Total { get { return DataBytes + AckBytes; } }
    }
    static void Check(bool ok, string reason) {
        if (!ok) throw new Exception(reason);
    }
    // Deterministic draws keyed by peer/trial, sequence, attempt and direction.
    // Data losses do not shift when the ACK count changes.
    static bool Drop(int seed, int seq, int attempt, int loss) {
        unchecked {
            uint x=(uint)(seed * 73856093 ^ seq * 19349663 ^ attempt * 83492791);
            x ^= x >> 16; x *= 0x7feb352dU; x ^= x >> 15; x *= 0x846ca68bU; x ^= x >> 16;
            return x % 100 < loss;
        }
    }
    static ulong Mask(byte[][] held, int high) {
        ulong mask=0;
        for (int i=high+1;i<held.Length;i++)
            if (held[i]!=null) mask |= 1UL << (i-high-1);
        return mask;
    }
    static byte[] Sack(Inbox box, int high, byte[][] held) {
        byte[] ack=box.BuildAck((ulong)high,Rev);
        Array.Resize(ref ack,40);
        Array.Copy(BitConverter.GetBytes(Mask(held,high)),0,ack,32,8);
        return ack;
    }
    static bool Negotiated(bool senderNew, bool receiverNew) { return senderNew && receiverNew; }
    static int Link(int n, int loss, bool reorder, bool sack, int seed, Stats stats) {
        ulong stream=(ulong)seed;
        Sender tx=new Sender(stream,Rev);
        Inbox rx=new Inbox { Site7=new Site7AudioTrace() };
        tx.Site7=rx.Site7;
        byte[] packet;
        ulong seq;
        // Already-open steady state; handshake is identical and not charged to the burst.
        Check(tx.TryBeginSend(0,out seq,out packet) && seq==0,"open");
        tx.Sent(0,0,true);
        Check(rx.ReceiveSequence(packet,Rev,out seq) && seq==0 && tx.Acknowledge(stream,0),"open ACK");
        byte[][] sent=new byte[n+1][];
        byte[][] held=new byte[n+1][];
        int[] tries=new int[n+1];
        int high=0;
        for (int i=1;i<=n;i++) {
            sent[i]=W.Encode(new W.Frame { Kind=W.Event, Site=1, Stream=stream, Sequence=(ulong)i,
                CaptureSequence=(ulong)i, OwnerLease=1, EmitterLease=2, Guid="fixture", Name="play_audio" },Rev);
            Check(tx.Enqueue(sent[i]),"enqueue");
        }
        for (int tick=1;tick<=4000;tick++) {
            float now=tick/60f;
            List<byte[]> batch=new List<byte[]>(), acks=new List<byte[]>();
            for (int j=0;j<Budget;j++) {
                if (!tx.TryBeginSend(now,out seq,out packet)) break;
                tx.Sent(seq,now,true);
                int i=(int)seq;
                stats.Data++; stats.DataBytes+=packet.Length;
                if (++tries[i]>1) stats.Retries++;
                if (Drop(seed,i,tries[i],loss)) stats.Drops++;
                else batch.Add(packet);
            }
            if (reorder && batch.Count>1) {
                // Adversarial adjacent inversions, once per pair in each flush.
                for (int k=1;k<batch.Count;k+=2) {
                    byte[] tmp=batch[k-1]; batch[k-1]=batch[k]; batch[k]=tmp; stats.Shuffles++;
                }
            }
            foreach (byte[] p in batch) {
                W.Frame f;
                Check(W.TryInspect(p,Rev,out f) && f.Stream==stream,"wire");
                int i=(int)f.Sequence;
                if (!sack) {
                    // Production inbox rejects gaps. Do not silently grant legacy SACK storage.
                    if (!rx.ReceiveSequence(p,Rev,out seq)) {
                        Check(i>high+1,"unexpected legacy reject"); continue;
                    }
                    if (i==high+1) high++;
                    if (rx.TryMarkAck(tick,seq)) acks.Add(rx.BuildAck(seq,Rev));
                } else {
                    // Experimental bounded reorder buffer. ACK only after storage, never playback.
                    Check(i<=high+64 && i<=n && W.Equal(sent[i],p),"outside window");
                    if (i>high) held[i]=p;
                    while (high<n && held[high+1]!=null) {
                        high++;
                        Check(rx.ReceiveSequence(held[high],Rev,out seq) && seq==(ulong)high,"flush gap");
                        held[high]=null;
                    }
                }
            }
            if (sack && batch.Count>0) acks.Add(Sack(rx,high,held)); // also re-ACK duplicates
            if (reorder) acks.Reverse();
            int slot=0;
            foreach (byte[] ack in acks) {
                stats.Acks++; stats.AckBytes+=ack.Length;
                Check(ack[4]==0xC0 && ack.Length==(sack?40:32),"ACK size");
                if (Drop(seed+100000,tick,++slot,loss)) { stats.Drops++; continue; }
                W.Frame f;
                if (!sack) {
                    Check(W.TryRead(ack,Rev,out f) && f.Kind==W.Ack && tx.Acknowledge(f.Stream,f.Sequence),"single");
                } else {
                    Check(W.Validate(ack,Rev) && W.TryRead(ack,Rev,true,out f),"negotiated 40 B ACK");
                    Check(!W.TryRead(ack,Rev,false,out f) && !tx.ReceiveAck(ack),"legacy must reject 40 B");
                    ulong bits=BitConverter.ToUInt64(ack,32);
                    byte[] header=new byte[32];
                    Array.Copy(ack,header,32);
                    Check(W.TryRead(header,Rev,out f) && f.Kind==W.Ack && f.Stream==stream && f.Sequence<=(ulong)n,"header");
                    int water=(int)f.Sequence;
                    for (int i=1;i<=n;i++) {
                        int bit=i-water-1;
                        if (i<=water || (bit>=0 && bit<64 && (bits & (1UL<<bit))!=0)) {
                            Check(tries[i]>0 && (i<=high || held[i]!=null),"false ACK");
                            tx.Acknowledge(stream,(ulong)i); // already removed is idempotent
                        }
                    }
                }
            }
            if (tx.Count==0) {
                Check(high==n && rx.Count==n,"premature completion");
                for (int i=1;i<=n;i++) {
                    Check(rx.TryBorrowHead(out packet) && W.Equal(sent[i],packet) && rx.Retire(stream,(ulong)i),"ordered release");
                }
                Check(rx.Count==0 && rx.RetiredCount==n,"lost or duplicate");
                return tick;
            }
        }
        throw new Exception("did not converge");
    }
    public static void Run() {
        Check(Sender.Capacity==64 && Sender.RetrySeconds==0.25f && W.HeaderSize==32 && W.AckMessage==0xC0,"protocol drift");
        byte[][] edge=new byte[65][];
        edge[64]=new byte[1];
        Check(Mask(edge,0)==(1UL<<63),"SACK bit 63");
        Console.WriteLine("Compatibility: data sender / receiver | ACK (requires explicit bilateral opt-in)");
        foreach (bool a in new bool[]{false,true}) foreach (bool b in new bool[]{false,true}) {
            bool use=Negotiated(a,b);
            Stats probe=new Stats();
            Link(16,0,false,use,11,probe);
            Check(probe.Acks==(a&&b?2:16) && probe.AckBytes==(a&&b?80:512),"fallback");
            Console.WriteLine("{0} / {1} : {2}",a?"new":"old",b?"new":"old",use?"40 B C0+SACK":"32 B C0 single");
        }
        Console.WriteLine("Model: host -> 3 peers, 16 deterministic trials; 8 sends/peer/tick @60Hz, retry >=250ms.");
        Console.WriteLine("Independent data/ACK loss targets. swap=adjacent data inversion + reverse ACKs per tick.");
        Console.WriteLine("40 B C0 = 32 B header (contiguous watermark) + LE64 bitmap; one ACK/active peer/tick.");
        Console.WriteLine("Counts/bytes SUM over trials incl. dropped sends. TotalB=inner data+ACK, excludes OPEN & transport.");
        Console.WriteLine("Ticks=mean/max to drain slowest peer (first tick=1); Extra=mean ticks above lossless ordered.");
        Console.WriteLine(" N loss order mode      ACKs    ACK_B    TotalB  retries  drops    Ticks  max   Extra");
        foreach (int n in new int[]{16,64}) foreach (int loss in new int[]{0,5,15})
        foreach (bool swap in new bool[]{false,true}) foreach (bool sack in new bool[]{false,true}) {
            Stats s=new Stats();
            int sum=0, max=0;
            for (int t=0;t<Trials;t++) {
                int slow=0;
                for (int peer=1;peer<=3;peer++)
                    slow=Math.Max(slow,Link(n,loss,swap,sack,t*3+peer,s));
                sum+=slow; max=Math.Max(max,slow);
            }
            Check(s.AckBytes==s.Acks*(sack?40:32) && s.Data==Trials*3*n+s.Retries,"accounting");
            Check((s.Drops>0)==(loss>0) && (s.Shuffles>0)==swap,"impairment");
            if (loss==0 && !swap) Check(s.Retries==0 && max==n/Budget && s.Acks==Trials*3*n/(sack?Budget:1),"clean");
            double mean=(double)sum/Trials;
            Console.WriteLine("{0,2} {1,3}% {2,-5} {3,-6} {4,6} {5,8} {6,9} {7,8} {8,6} {9,8:F2} {10,4} {11,7:F2}",
                n,loss,swap?"swap":"FIFO",sack?"SACK":"single",s.Acks,s.AckBytes,s.Total,s.Retries,s.Drops,mean,max,mean-n/Budget);
        }
        Console.WriteLine("PASS #2101: 24 scenarios, 4 capability pairs. Legacy rejects 40 B. Gains include reorder storage, not just ACK packing.");
    }
}
}
'@
$probe = $probe.Replace('// wire constants', ($constants -join [Environment]::NewLine))
Add-Type -TypeDefinition ($delivery + [Environment]::NewLine + $probe) -CompilerOptions '/langversion:5','/optimize+'
[EtgMultiplayer.AudioEval2101]::Run()
