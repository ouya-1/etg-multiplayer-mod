# PowerShell 7: compile the shipped codec and relay methods, without Unity or network access.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
$protocol = Get-Content -Raw (Join-Path $src 'Networking/EtgMultiplayerProtocol.cs')
$world = Get-Content -Raw (Join-Path $src 'World/EtgMultiplayerWorld.cs')
$coop = Get-Content -Raw (Join-Path $src 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoopSignals.cs')
$rage = Get-Content -Raw (Join-Path $src 'Gameplay/ItemsAndOther/Items/EtgMultiplayerPlayerRageFace.cs')
if (!$rage.Contains('pending.Packet = WrapPoseForOrigin(packet, (ushort)hostFloorCounter, origin.originBinding);')) {
    throw 'Retained RageFace must keep its owned envelope'
}
function MethodText($source, $name) {
    $match = [regex]::Match($source, "(?ms)^        (?:private|internal static) [^`r`n]+ $name\(.*?^        \}")
    if (!$match.Success) { throw "Missing method: $name" }
    $match.Value.Replace('internal static void Relay(', 'private static void Relay(')
}
$methods = @(
    MethodText $world WrapPoseForOrigin
    MethodText $world SendWrappedPoseForOrigin
    MethodText $world RelayWrappedPoseForOrigin
    MethodText $coop Relay
) -join [Environment]::NewLine
$fixture = @'
    public sealed class PoseOriginTest
    {
        private enum SendResult { Blocked }
        private enum PeerHandle { Origin, One, Two, Zero }
        private sealed class Peer
        {
            internal int assignedSlot;
            internal PeerHandle handle;
            internal uint originBinding;
        }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Guid wireSessionId = new Guid("f6000456-a8f0-4741-8740-123456789abc");
        private uint sessionEpoch = 98765;
        private int hostFloorCounter = 513;
        private byte[] expected, observed;
        private int sends, mask, throwAt;
        private bool CoopSignalPeerOnFloor(Peer p) { return p.assignedSlot > 0 && p.handle != PeerHandle.Two; }
        private SendResult SendTo(byte[] packet, PeerHandle target)
        {
            if (expected != null)
            {
                Check(packet.Length == expected.Length);
                for (int i = 0; i < packet.Length; i++) Check(packet[i] == expected[i]);
                if (observed != null) Check(Object.ReferenceEquals(packet, observed));
                observed = packet; // identity probe only; never read after the send
            }
            mask |= 1 << (int)target;
            if (++sends == throwAt) throw new ApplicationException();
            return SendResult.Blocked;
        }
        private static void Check(bool ok) { if (!ok) throw new Exception("pose ownership check failed"); }
        private struct Port
        {
            internal PoseOriginTest T;
            internal int HostFloor { get { return T.hostFloorCounter; } }
            internal uint Epoch { get { return T.sessionEpoch; } }
            internal Guid SessionId { get { return T.wireSessionId; } }
            internal Dictionary<PeerHandle,Peer>.ValueCollection Recipients { get { return T.peers.Values; } }
            internal void Send(byte[] bytes,Peer recipient) { T.SendTo(bytes,recipient.handle); }
        }
        private static bool OnFloor(Port p,Peer peer) { return p.T.CoopSignalPeerOnFloor(peer); }
        private void RelayCoopSignal(byte[] packet,uint binding) { Relay(new Port { T=this }, packet,binding); }
        METHODS
        public string Run()
        {
            const uint binding = 0x87654321;
            const ushort floor = 513;
            for (int i = 0; i < 4; i++)
                peers.Add((PeerHandle)i, new Peer { assignedSlot = (i + 1) % 4, handle = (PeerHandle)i, originBinding = binding });
            Peer origin = peers[PeerHandle.Origin];
            byte[] inner = new byte[64];
            for (int i = 0; i < inner.Length; i++) inner[i] = (byte)(i * 17);
            inner[5] = 1;
            for (int mode = 0; mode < 3; mode++)
            for (int fail = 0; fail <= 1; fail++)
            {
                inner[9]++;
                expected = EnvelopeCodec.Write(inner, WireProtocol.ScopeFloor, floor, sessionEpoch, wireSessionId, binding);
                observed = null;
                mask = sends = 0;
                int count = mode == 1 ? 2 : 1;
                throwAt = fail * count;
                bool caught = false;
                try
                {
                    if (mode == 0) Check(SendWrappedPoseForOrigin(inner, floor, binding, PeerHandle.One) == SendResult.Blocked);
                    else if (mode == 1) RelayWrappedPoseForOrigin(inner, floor, origin);
                    else RelayCoopSignal(inner, binding);
                }
                catch (ApplicationException) { caught = true; }
                Check(caught == (fail == 1) && sends == count && mask == (mode == 1 ? 6 : 2));
                byte[] next = EnvelopeCodec.RentForSend(inner, WireProtocol.ScopeFloor, floor, sessionEpoch, wireSessionId, binding);
                try { Check(Object.ReferenceEquals(observed, next)); }
                finally { EnvelopeCodec.ReturnAfterSend(next); }
            }
            expected = observed = null;
            throwAt = sends = 0;
            for (int i = 0; i < 100; i++)
            {
                SendTo(WrapPoseForOrigin(inner, floor, binding), PeerHandle.One);
                SendWrappedPoseForOrigin(inner, floor, binding, PeerHandle.One);
            }
            sends = 0;
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++) SendTo(WrapPoseForOrigin(inner, floor, binding), PeerHandle.One);
            long before = GC.GetAllocatedBytesForCurrentThread() - start;
            Check(sends == 10000);
            sends = 0;
            start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++) SendWrappedPoseForOrigin(inner, floor, binding, PeerHandle.One);
            long after = GC.GetAllocatedBytesForCurrentThread() - start;
            Check(sends == 10000 && before > 0 && after < before / 10);
            return "PASS 8/8 (retained + 6 send cases + allocation): 10000 sends, bytes " + before + " -> " + after;
        }
    }
}
'@
$code = $protocol.Substring(0, $protocol.IndexOf('    public sealed class RemotePoseGate')) + $fixture.Replace('METHODS', $methods)
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[EtgMultiplayer.PoseOriginTest]::new().Run()
