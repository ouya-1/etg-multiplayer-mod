using System;
using System.Collections.Generic;
using EtgMultiplayer;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = WireProtocol.Revision;
        private int hostFloorCounter = 7;
        private uint pastSceneSequence;
        private long pastSceneSent;
        private long pastBodyPackets;
        private readonly Dictionary<uint, byte[][]> pastSceneControls = new Dictionary<uint, byte[][]>();
        private readonly Dictionary<uint, byte[][]> pastSceneLatestStates = new Dictionary<uint, byte[][]>();
        private readonly Dictionary<uint, PastSceneSend> pastSceneSends = new Dictionary<uint, PastSceneSend>();

        internal Func<byte[], bool> SendHook;
        internal readonly List<byte[]> Emitted = new List<byte[]>();

        private bool BroadcastWorldPacket(byte[] packet)
        {
            if (SendHook != null && !SendHook(packet)) return false;
            Emitted.Add(packet);
            return true;
        }

        internal void TestPublish(PastSceneWire.Frame frame, bool control) { PublishPastScene(frame, control); }
        internal void TestSendStates() { SendPastSceneStates(); }
        internal int TestPendingCount { get { return pastSceneSends.Count; } }
        internal int TestLatestCount { get { return pastSceneLatestStates.Count; } }
        internal long TestSentCount { get { return pastSceneSent; } }
        internal bool TestHasPending(uint id) { return pastSceneSends.ContainsKey(id); }
        internal int TestPendingNext(uint id) { return pastSceneSends[id].Next; }
        internal int TestPendingLength(uint id) { return pastSceneSends[id].Packets.Length; }
        internal uint TestPendingSequence(uint id) { return BitConverter.ToUInt32(pastSceneSends[id].Packets[0], 8); }
    }
}

public static class PastSceneSendStatesTests
{
    private static int checks;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (condition) return;
        Console.Error.WriteLine("FAIL " + name);
        Environment.Exit(1);
    }

    private static PastSceneWire.Frame MultiFragmentMesh(uint id, float marker, int vertexCount)
    {
        PastSceneWire.Frame frame = new PastSceneWire.Frame
        {
            Kind = PastSceneWire.Mesh,
            Id = id,
            Visible = true,
            Layer = 23,
            Source = "mesh/" + id,
            Values = new float[9],
            Vertices = new float[vertexCount * 3],
            Uv = new float[vertexCount * 2],
            Triangles = new[] { new[] { 0, 1, 2 } },
            Materials = new[] { new PastSceneWire.MaterialState { Shader = "Brave/Lit", Texture = "atlas" } }
        };
        frame.Values[0] = marker;
        return frame;
    }

    public static int Main()
    {
        // 1. Transport policy: 0xF5 state is State/UnreliableNoDelay; 0xFA control stays Event/ReliableNoNagle.
        TransportOpcodePolicy statePolicy;
        TransportOpcodePolicy controlPolicy;
        Check(EtgMultiplayerTransportPolicy.TryGet(PastSceneWire.Message, out statePolicy)
            && statePolicy.Channel == ChannelId.State
            && statePolicy.Delivery == DeliveryKind.UnreliableNoDelay
            && EtgMultiplayerTransportPolicy.IsLossTolerant(PastSceneWire.Message),
            "0xF5 policy is State/UnreliableNoDelay");
        Check(EtgMultiplayerTransportPolicy.TryGet(PastSceneWire.MsgPastSceneControl, out controlPolicy)
            && controlPolicy.Channel == ChannelId.Event
            && controlPolicy.Delivery == DeliveryKind.ReliableNoNagle
            && !EtgMultiplayerTransportPolicy.IsLossTolerant(PastSceneWire.MsgPastSceneControl),
            "0xFA policy remains Event/ReliableNoNagle");

        // 2. Negative control: BroadcastWorldPacket returning false does not advance Next or drop pastSceneSends entry.
        EtgMultiplayerPlugin failPlugin = new EtgMultiplayerPlugin();
        failPlugin.TestPublish(MultiFragmentMesh(101, 1.5f, 180), false);
        failPlugin.SendHook = delegate { return false; };
        failPlugin.TestSendStates();
        Check(failPlugin.TestHasPending(101), "failed send retains pastSceneSends entry");
        Check(failPlugin.TestPendingLength(101) >= 3, "test frame is multi-fragment");
        Check(failPlugin.TestPendingNext(101) == 0, "failed send does not advance Next");
        Check(failPlugin.TestSentCount == 0 && failPlugin.Emitted.Count == 0, "failed send counts zero sent");

        // Partial send: fragment 0 succeeds, fragment 1 fails -> Next stays at 1 and entry stays pending.
        int allow = 1;
        failPlugin.SendHook = delegate { if (allow > 0) { allow--; return true; } return false; };
        failPlugin.TestSendStates();
        Check(failPlugin.TestHasPending(101), "partial failure retains pastSceneSends entry");
        Check(failPlugin.TestPendingNext(101) == 1, "partial failure freezes Next at failed fragment");
        Check(failPlugin.TestSentCount == 1 && failPlugin.Emitted.Count == 1, "only fragment 0 emitted");

        // Recovery: retries from fragment 1 and completes without re-sending fragment 0.
        failPlugin.SendHook = delegate { return true; };
        failPlugin.TestSendStates();
        Check(!failPlugin.TestHasPending(101) && failPlugin.TestPendingCount == 0, "recovery drains pending entry");
        PastSceneWire.Assembler recoveryAssembler = new PastSceneWire.Assembler();
        PastSceneWire.Frame recovered = null;
        foreach (byte[] packet in failPlugin.Emitted)
        {
            Check(packet[4] == PastSceneWire.Message, "state fragments use 0xF5");
            recovered = recoveryAssembler.Accept(packet);
        }
        Check(recovered != null && recovered.Values[0] == 1.5f, "retried fragments assemble complete frame");

        // 3. New frame priority: newer frame in pastSceneLatestStates replaces in-flight old fragments immediately.
        EtgMultiplayerPlugin preemptPlugin = new EtgMultiplayerPlugin();
        preemptPlugin.TestPublish(MultiFragmentMesh(202, 10f, 180), false);
        int allowOne = 1;
        preemptPlugin.SendHook = delegate { if (allowOne > 0) { allowOne--; return true; } return false; };
        preemptPlugin.TestSendStates();
        Check(preemptPlugin.TestHasPending(202) && preemptPlugin.TestPendingNext(202) == 1, "old frame paused mid-flight");
        uint oldSeq = preemptPlugin.TestPendingSequence(202);

        preemptPlugin.TestPublish(MultiFragmentMesh(202, 20f, 180), false);
        preemptPlugin.Emitted.Clear();
        preemptPlugin.SendHook = delegate { return true; };
        preemptPlugin.TestSendStates();
        Check(!preemptPlugin.TestHasPending(202) && preemptPlugin.TestLatestCount == 0, "new frame drained cleanly");
        Check(preemptPlugin.Emitted.Count >= 3, "new frame fragments emitted");
        foreach (byte[] packet in preemptPlugin.Emitted)
            Check(BitConverter.ToUInt32(packet, 8) > oldSeq, "stale old fragments aborted immediately");
        PastSceneWire.Assembler latestAssembler = new PastSceneWire.Assembler();
        PastSceneWire.Frame latest = null;
        foreach (byte[] packet in preemptPlugin.Emitted) latest = latestAssembler.Accept(packet);
        Check(latest != null && latest.Values[0] == 20f, "assembler receives latest frame directly");

        // 4. Failed id does not burn budget of another healthy id.
        EtgMultiplayerPlugin budgetPlugin = new EtgMultiplayerPlugin();
        budgetPlugin.TestPublish(MultiFragmentMesh(301, 1f, 180), false);
        budgetPlugin.TestPublish(MultiFragmentMesh(302, 2f, 3000), false);
        budgetPlugin.SendHook = delegate(byte[] packet) { return BitConverter.ToUInt32(packet, 12) != 301u; };
        budgetPlugin.TestSendStates();
        Check(budgetPlugin.TestHasPending(301) && budgetPlugin.TestPendingNext(301) == 0, "blocked id stays at Next=0");
        Check(budgetPlugin.Emitted.Count == 48, "healthy id still receives full 48-packet budget");

        // 5. Control frame still emits immediately on 0xFA without entering state queues.
        EtgMultiplayerPlugin ctrlPlugin = new EtgMultiplayerPlugin();
        ctrlPlugin.TestPublish(new PastSceneWire.Frame { Kind = PastSceneWire.End, Id = 404, Source = "body/1" }, true);
        Check(ctrlPlugin.Emitted.Count == 1 && ctrlPlugin.Emitted[0][4] == PastSceneWire.MsgPastSceneControl,
            "control frame emits immediately on 0xFA");
        Check(ctrlPlugin.TestLatestCount == 0 && ctrlPlugin.TestPendingCount == 0,
            "control frame bypasses latest-state overwrite queue");

        Console.WriteLine("PAST_SCENE_SEND_STATES PASS checks=" + checks);
        return 0;
    }
}
