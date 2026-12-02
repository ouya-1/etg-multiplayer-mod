using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal sealed class Renderer { }

    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = WireProtocol.Revision;
        private readonly Dictionary<uint, byte[][]> pastSceneLatestStates = new Dictionary<uint, byte[][]>();
        private readonly Dictionary<uint, byte[][]> pastSceneControls = new Dictionary<uint, byte[][]>();
        private readonly Dictionary<uint, PastSceneSend> pastSceneSends = new Dictionary<uint, PastSceneSend>();
        private readonly int hostFloorCounter = 7;
        private uint pastSceneSequence;
        private long pastSceneSent, pastBodyPackets;
        internal List<byte[]> Capture;
        internal long Sent { get { return pastSceneSent; } }
        internal long Encoded { get { return pastBodyPackets; } }

        private bool BroadcastWorldPacket(byte[] packet)
        {
            if (Capture != null) Capture.Add(packet);
            return true;
        }

        internal void Sample(PastSceneSource source, PastSceneWire.Frame frame, float now)
        {
            SAMPLE_IMPLEMENTATION
        }

        internal void Flush() { SendPastSceneStates(); }
        internal void End(uint id) { PublishPastScene(new PastSceneWire.Frame { Id = id, Kind = PastSceneWire.End }, true); }
    }

    public static class PastScene2097Pressure
    {
        public sealed class Stats { public long Packets, Encoded, Bytes; }
        public sealed class Results { public Stats[] Measurements; public int RecoveryChecks, Revision; public long DecodeBytes; public string Wire; }

        private static PastSceneWire.Frame Frame(uint id, int vertices)
        {
            var frame = new PastSceneWire.Frame { Kind = PastSceneWire.Mesh, Id = id, Visible = true,
                Source = "body/benchmark/" + id, Values = new float[9], Vertices = new float[vertices * 3],
                Uv = new float[vertices * 2], Triangles = new[] { new[] { 0, 1, 2 } },
                Materials = new[] { new PastSceneWire.MaterialState { Shader = "Brave/Lit", Texture = "atlas", Keywords = new[] { "CUTOUT" } } } };
            for (int index = 0; index < vertices; index++) frame.Vertices[index * 3] = index * 0.125f;
            return frame;
        }

        private static Stats Measure(bool lowChange)
        {
            const int sourceCount = 24;
            var plugin = new EtgMultiplayerPlugin();
            var states = new EtgMultiplayerPlugin.PastSceneSource[sourceCount];
            var frames = new PastSceneWire.Frame[sourceCount];
            for (int index = 0; index < sourceCount; index++)
            {
                states[index] = new EtgMultiplayerPlugin.PastSceneSource();
                frames[index] = Frame((uint)index + 32, 320);
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int tick = 0; tick < 600; tick++)
            {
                float now = tick * 0.05f;
                if (lowChange && tick % 37 == 0)
                {
                    var frame = frames[tick / 37 % sourceCount];
                    frame.Values[0] += 1;
                    frame.Vertices[0] += 1;
                    frame.Materials[0].Texture = (tick & 1) == 0 ? "atlas_a" : "atlas_b";
                }
                plugin.Flush();
                for (int index = 0; index < sourceCount; index++) plugin.Sample(states[index], frames[index], now);
            }
            for (int index = 0; index < 8; index++) plugin.Flush();
            return new Stats { Packets = plugin.Sent, Encoded = plugin.Encoded, Bytes = GC.GetAllocatedBytesForCurrentThread() - before };
        }

        private static PastSceneWire.Frame Deliver(PastSceneWire.Assembler assembler, List<byte[]> packets)
        {
            PastSceneWire.Frame latest = null;
            foreach (byte[] packet in packets)
            {
                if (!PastSceneWire.ValidPacket(packet, WireProtocol.Revision)) throw new Exception("invalid production fragment");
                var frame = assembler.Accept(packet);
                if (frame != null) latest = frame;
            }
            return latest;
        }

        private static PastSceneWire.Frame Reapply(PastSceneWire.Assembler assembler, byte[] packet)
        {
            return REAPPLY_IMPLEMENTATION;
        }

        private static int Recover()
        {
            var plugin = new EtgMultiplayerPlugin { Capture = new List<byte[]>() };
            var state = new EtgMultiplayerPlugin.PastSceneSource();
            var live = new PastSceneWire.Assembler();
            var mesh = Frame(33, 320);
            plugin.Sample(state, mesh, 0f); plugin.Flush();
            List<byte[]> first = new List<byte[]>(plugin.Capture);
            if (first.Count < 3) throw new Exception("need fragmented repair");
            for (int index = 1; index < first.Count; index++)
                if (live.Accept(first[index]) != null) throw new Exception("partial frame applied");
            plugin.Capture.Clear(); plugin.Sample(state, mesh, 2.2f); plugin.Flush();
            if (!ReferenceEquals(first[0], plugin.Capture[0]) || live.Accept(plugin.Capture[0]) == null)
                throw new Exception("complementary fragment loss did not recover");
            if (Deliver(new PastSceneWire.Assembler(), plugin.Capture) == null || Deliver(live, plugin.Capture) != null)
                throw new Exception("late join or duplicate filtering");
            var lostVisual = new PastSceneWire.Assembler();
            Deliver(lostVisual, first);
            PastSceneWire.Frame rebuilt = null;
            foreach (byte[] packet in first) rebuilt = Reapply(lostVisual, packet);
            if (rebuilt == null) throw new Exception("destroyed visual could not reapply same sequence");
            plugin.Capture.Clear(); plugin.Sample(state, mesh, 8.4f); plugin.Flush();
            if (Deliver(live, plugin.Capture) == null || ReferenceEquals(first[0], plugin.Capture[0]))
                throw new Exception("periodic rekey did not repair an already-applied visual");
            foreach (byte[] old in first)
                if (Reapply(live, old) != null) throw new Exception("rebuild admitted stale sequence");
            plugin.Capture.Clear(); mesh.Materials[0].Texture = "replacement"; mesh.Vertices[0] = 11f;
            plugin.Sample(state, mesh, 8.6f); plugin.Flush();
            var changed = Deliver(live, plugin.Capture);
            if (changed == null || changed.Vertices[0] != 11f || changed.Materials[0].Texture != "replacement")
                throw new Exception("geometry/material edit did not replace the snapshot");
            plugin.Capture.Clear(); mesh.Visible = false; plugin.Sample(state, mesh, 8.65f); plugin.Flush();
            var hidden = Deliver(live, plugin.Capture);
            if (hidden == null || hidden.Visible) throw new Exception("visibility change was delayed");
            plugin.Capture.Clear(); plugin.End(mesh.Id);
            var ended = Deliver(live, plugin.Capture);
            if (ended == null || ended.Kind != PastSceneWire.End || plugin.Capture[0][4] != PastSceneWire.MsgPastSceneControl)
                throw new Exception("renderer disappearance did not emit original control wire");
            return 9;
        }

        private static long MeasureDecode()
        {
            var assembler = new PastSceneWire.Assembler();
            var sizes = new List<List<byte[]>>();
            for (int size = 0; size < 24; size++)
            {
                var frame = Frame(51, 260 + size);
                frame.Sequence = 1;
                sizes.Add(new List<byte[]>(PastSceneWire.Encode(frame, WireProtocol.Revision)));
            }
            long before = 0;
            for (int round = -1; round < 50; round++)
            {
                if (round == 0) before = GC.GetAllocatedBytesForCurrentThread();
                foreach (var packets in sizes)
                {
                    assembler.Clear();
                    if (Deliver(assembler, packets) == null) throw new Exception("sized assembly failed");
                }
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        public static Results Run(bool candidate)
        {
            Measure(false); Measure(true);
            var stamp = Frame(99, 190);
            stamp.Sequence = 7; stamp.Floor = 2; stamp.Text = "past \u6d4b\u8bd5";
            var fragments = PastSceneWire.Encode(stamp, WireProtocol.Revision);
            return new Results { Measurements = new[] { Measure(false), Measure(true) },
                RecoveryChecks = candidate ? Recover() : 0, Revision = WireProtocol.Revision, DecodeBytes = MeasureDecode(),
                Wire = string.Join("|", Array.ConvertAll(fragments, packet => Convert.ToBase64String(packet))) };
        }
    }
}
