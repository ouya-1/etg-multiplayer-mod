#requires -Version 7
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$source = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerAuthoredAudioDelivery.cs')
$fixture = @'
namespace EtgMultiplayer
{
    using Wire = AuthoredAudioDeliveryWire;
    using Inbox = AuthoredAudioDeliveryInbox;
    internal static class WireProtocol
    {
        internal const uint Magic = 0x4D475445;
        internal const int MaxInnerPayload = 1200 - 36;
    }
    public static class AudioInboxFixture
    {
        const byte Rev = 255;
        static int checks;
        static Inbox NewInbox() { return new Inbox { Site7 = new Site7AudioTrace() }; }
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("FAIL: " + label);
            checks++;
        }
        static byte[] Packet(ulong n, ulong stream, string name)
        {
            return Wire.Encode(new Wire.Frame { Stream = stream, Sequence = n,
                Kind = n == 0 ? Wire.Open : Wire.Event, CaptureSequence = 1,
                OwnerLease = 1, EmitterLease = 1, Site = 1, Guid = "actor", Name = name }, Rev);
        }
        static bool Read(Inbox box, bool owned, byte[] p, ulong expected)
        {
            ulong n;
            bool ok = owned ? box.ReceiveOwnedSequence(p, Rev, out n) : box.ReceiveSequence(p, Rev, out n);
            Check(n == expected, "sequence");
            return ok;
        }
        static void Exercise(bool owned)
        {
            Inbox b = NewInbox();
            Check(!Read(b, owned, Packet(1, 1, "a"), 0), "no stream");
            Check(Read(b, owned, Packet(0, 1, "a"), 0) && b.Stream == 1 && b.NeedsBaseline, "open");
            Check(!Read(b, owned, b.BuildAck(0, Rev), 0), "reject ack");
            Check(!Read(b, owned, Packet(2, 1, "a"), 0), "gap");
            byte[] input = Packet(1, 1, "a"), head, peek;
            Check(Read(b, owned, input, 1), "first");
            Check(b.TryBorrowHead(out head) && object.ReferenceEquals(input, head) == owned, "ownership");
            if (!owned) input[0] ^= 1;
            Check(b.TryPeek(out peek) && !object.ReferenceEquals(head, peek), "peek copy");
            peek[0] ^= 1;
            Check(Read(b, owned, Packet(1, 1, "a"), 1) && b.Count == 1, "duplicate");
            Check(!Read(b, owned, Packet(1, 1, "b"), 0) && b.NeedsBaseline, "mismatch");
            Check(Read(b, owned, Packet(0, 1, "a"), 0) && b.Count == 1, "repeat open");
            for (ulong i = 2; i <= Inbox.Capacity; i++)
                Check(Read(b, owned, Packet(i, 1, "a"), i), "fill");
            Check(!Read(b, owned, Packet(Inbox.Capacity + 1, 1, "a"), 0), "full");
            Check(!b.Retire(1, 2) && !b.Retire(2, 1), "retire order and stream");
            for (ulong i = 1; i <= AuthoredAudioDeliverySender.Capacity + 1; i++)
                Check(b.Retire(1, i), "retire");
            Check(b.RetiredCount == AuthoredAudioDeliverySender.Capacity, "bounded history");
            Check(!Read(b, owned, Packet(1, 1, "a"), 0), "evicted");
            Check(Read(b, owned, Packet(2, 1, "a"), 2), "retired duplicate");
            Check(!Read(b, owned, Packet(2, 1, "b"), 0) && b.NeedsBaseline, "retired mismatch");
            Check(Read(b, owned, Packet(Inbox.Capacity + 1, 1, "a"), Inbox.Capacity + 1), "capacity released");
            Check(Read(b, owned, Packet(0, 2, "a"), 0) && b.Count == 0 && b.RetiredCount == 0, "reset");
            Check(!Read(b, owned, Packet(0, 1, "a"), 0), "old open");
            Check(Read(b, owned, Packet(1, 2, "a"), 1), "restart");
        }
        static long Measure(bool owned, int count)
        {
            Inbox b = NewInbox();
            Check(Read(b, owned, Packet(0, 1, "a"), 0), "bench open");
            byte[][] packets = new byte[count][];
            for (int i = 0; i < count; i++) packets[i] = Packet((ulong)i + 1, 1, "a");
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < count; i++)
            {
                ulong n = (ulong)i + 1;
                Check(Read(b, owned, packets[i], n) && b.Retire(1, n), "bench receive/retire");
            }
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }
        public static string Run()
        {
            checks = 0;
            Exercise(false); Exercise(true);
            byte[] input = Packet(1, 1, "a"), ack;
            Inbox b = NewInbox();
            Check(b.Receive(Packet(0, 1, "a"), Rev, out ack) && b.Receive(input, Rev, out ack), "receive");
            input[0] ^= 1;
            Check(b.Receive(Packet(1, 1, "a"), Rev, out ack), "receive defensive copy");
            Measure(false, 512); Measure(true, 512);
            const int count = 10000;
            long before = Measure(false, count), after = Measure(true, count);
            Check(before - after >= (long)input.Length * count, "clone allocation drop");
            return string.Format("PASS {0} checks, 0 failures; {1} packets ({2} bytes), receive+retire defensive={3} B owned={4} B saved={5} B ({6:F2} B/packet)",
                checks, count, input.Length, before, after, before - after, (before - after) / (double)count);
        }
    }
}
'@
Add-Type -TypeDefinition ($source + [Environment]::NewLine + $fixture) -CompilerOptions '/langversion:5'
[EtgMultiplayer.AudioInboxFixture]::Run()
