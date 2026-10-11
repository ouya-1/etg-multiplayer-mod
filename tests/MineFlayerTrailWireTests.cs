using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

public static partial class MineFlayerTrailTests
{
    private static MineFlayerTrailWire.Frame TrailFrame(int count, uint id = 70000, uint sequence = 1)
    {
        var mesh = new MineFlayerTrailSampler.Snapshot {
            Count = count, Visible = count != 0, Layer = 22, SortingLayer = -1981987969, SortingOrder = -7,
            Positions = new Vector3[count], UV = new Vector2[count], Colors = new Color[count]
        };
        for (int i = 0; i < count; i++)
        {
            mesh.Positions[i] = new Vector3(i * .073917f, -i * .19731f, i * .00391f);
            mesh.UV[i] = new Vector2(i * .091731f, -i * .037719f);
            mesh.Colors[i] = new Color(1.23719f, -.13791f, .71931f, .37193f);
        }
        return new MineFlayerTrailWire.Frame {
            ProjectileId = id, Sequence = sequence, Owner = 0, Template = 65535, Mesh = mesh
        };
    }

    private static byte[][] TrailPackets(MineFlayerTrailWire.Frame frame)
    {
        byte[][] packets;
        if (!MineFlayerTrailWire.TryEncode(frame, WireProtocol.Revision, out packets))
            throw new Exception("Test input could not encode");
        return packets;
    }

    private static byte[] Changed(byte[] packet, int offset, byte value)
    { var copy = (byte[])packet.Clone(); copy[offset] = value; return copy; }
    private static bool InvalidWire(byte[] packet)
    {
        try { return !MineFlayerTrailWire.Validate(packet, WireProtocol.Revision); }
        catch { return false; }
    }
    private static bool RejectTrail(MineFlayerTrailReplay replay, byte[] packet, float now)
    {
        try { MineFlayerTrailWire.Frame output; return !replay.Receive(packet,WireProtocol.Revision,now,out output); }
        catch { return false; }
    }
    private static bool BitsEqual(float a, float b)
    { return BitConverter.ToInt32(BitConverter.GetBytes(a), 0) == BitConverter.ToInt32(BitConverter.GetBytes(b), 0); }
    private static bool ExactMesh(MineFlayerTrailSampler.Snapshot a, MineFlayerTrailSampler.Snapshot b)
    {
        if (a == null || b == null || a.Count != b.Count || a.Visible != b.Visible || a.Layer != b.Layer
            || a.SortingLayer != b.SortingLayer || a.SortingOrder != b.SortingOrder) return false;
        for (int i = 0; i < a.Count; i++)
            if (!BitsEqual(a.Positions[i].x,b.Positions[i].x) || !BitsEqual(a.Positions[i].y,b.Positions[i].y)
                || !BitsEqual(a.Positions[i].z,b.Positions[i].z) || !BitsEqual(a.UV[i].x,b.UV[i].x)
                || !BitsEqual(a.UV[i].y,b.UV[i].y) || !BitsEqual(a.Colors[i].r,b.Colors[i].r)
                || !BitsEqual(a.Colors[i].g,b.Colors[i].g) || !BitsEqual(a.Colors[i].b,b.Colors[i].b)
                || !BitsEqual(a.Colors[i].a,b.Colors[i].a)) return false;
        return true;
    }

    private static MineFlayerTrailWire.Frame Deliver(MineFlayerTrailReplay replay, byte[][] packets, float now)
    {
        MineFlayerTrailWire.Frame complete = null, last;
        foreach (byte[] packet in packets)
            if (replay.Receive(packet, WireProtocol.Revision, now, out last)) complete = last;
        return complete;
    }

    private static void WireTests()
    {
        var previousRevision = Changed(TrailPackets(TrailFrame(4))[0], 5, (byte)(WireProtocol.Revision - 1));
        var previousReplay = new MineFlayerTrailReplay();
        Check(InvalidWire(previousRevision) && RejectTrail(previousReplay, previousRevision, 1)
            && previousReplay.Count == 0, "wire previous revision rejected before allocation");
        Check(MineFlayerTrailWire.Message == 0xBC && MineFlayerTrailWire.HeaderSize == 32
            && MineFlayerTrailWire.VertexSize == 36 && MineFlayerTrailWire.ChunkVertices == 31,
            "wire distinct exact layout");
        foreach (int count in new[] { 0, 4, 30, 32, 62, 64, 2048 })
        {
            var input = TrailFrame(count, uint.MaxValue, uint.MaxValue);
            input.Owner = ushort.MaxValue;
            if (count > 0)
            {
                input.Mesh.Positions[0] = new Vector3(float.Epsilon, float.MaxValue, -float.MaxValue);
                input.Mesh.Colors[0].g = BitConverter.ToSingle(new byte[] { 0, 0, 0, 128 }, 0);
            }
            var packets = TrailPackets(input);
            int size = 0; bool bounded = true;
            foreach (byte[] packet in packets)
            {
                size += packet.Length;
                bounded &= packet.Length <= WireProtocol.MaxInnerPayload && MineFlayerTrailWire.Validate(packet, WireProtocol.Revision);
            }
            Check(bounded && packets.Length == Math.Max(1, (count + 30) / 31)
                && size == 32 * packets.Length + count * 36, "wire packet budget " + count);
            Array.Reverse(packets);
            var output = Deliver(new MineFlayerTrailReplay(), packets, 1);
            Check(output != null && output.ProjectileId == uint.MaxValue && output.Sequence == uint.MaxValue
                && output.Owner == ushort.MaxValue && output.Template == ushort.MaxValue
                && ExactMesh(input.Mesh, output.Mesh), "wire lossless reverse roundtrip " + count);
        }
        var frame = TrailFrame(4); byte[][] encoded;
        Action<MineFlayerTrailWire.Frame>[] invalid = {
            x => x.ProjectileId = 0, x => x.Sequence = 0, x => x.Mesh = null,
            x => x.Ended = true, x => x.Mesh.Visible = false, x => x.Mesh.Count = 2,
            x => x.Mesh.Count = 5, x => x.Mesh.Count = 2050, x => x.Mesh.Layer = 32,
            x => x.Mesh.SortingOrder = 32768, x => x.Mesh.SortingOrder = -32769,
            x => x.Mesh.UV = new Vector2[1], x => x.Mesh.Colors = null,
            x => x.Mesh.Positions[3].x = float.NaN, x => x.Mesh.UV[3].y = float.PositiveInfinity,
            x => x.Mesh.Colors[3].a = float.NegativeInfinity
        };
        for (int i = 0; i < invalid.Length; i++)
        {
            var bad = TrailFrame(4); invalid[i](bad);
            Check(!MineFlayerTrailWire.TryEncode(bad, WireProtocol.Revision, out encoded) && encoded == null,
                "wire invalid frame " + i);
        }
        Check(!MineFlayerTrailWire.TryEncode(null, WireProtocol.Revision, out encoded), "wire null frame");
        byte[] packet0 = TrailPackets(TrailFrame(32))[0];
        int[] offsets = { 0,4,5,6,7,8,9,10,11,12,13,14,15,20,21,22,23,30,31 };
        byte[] values = { 0,0,0,3,2,0,0,0,0,0,0,0,0,2,255,1,1,32,1 };
        // The multi-byte zero identifiers are covered separately below.
        for (int i = 0; i < offsets.Length; i++)
        {
            if ((offsets[i] >= 8 && offsets[i] <= 15)) continue;
            Check(!MineFlayerTrailWire.Validate(Changed(packet0,offsets[i],values[i]),WireProtocol.Revision),
                "wire invalid header " + offsets[i]);
        }
        foreach (int at in new[] { 8, 12 })
        {
            var bad = (byte[])packet0.Clone(); Array.Clear(bad,at,4);
            Check(!MineFlayerTrailWire.Validate(bad,WireProtocol.Revision), "wire zero identity " + at);
        }
        foreach (byte flag in new byte[] { 0, 2 })
            Check(!MineFlayerTrailWire.Validate(Changed(packet0,6,flag),WireProtocol.Revision), "wire visible flag " + flag);
        for (int i = 0; i < 9; i++)
        {
            var bad = (byte[])packet0.Clone();
            Array.Copy(BitConverter.GetBytes(i%2 == 0 ? float.NaN : float.PositiveInfinity),0,bad,32+i*4,4);
            var replay = new MineFlayerTrailReplay(); MineFlayerTrailWire.Frame output;
            Check(!replay.Receive(bad,WireProtocol.Revision,1,out output) && replay.Count==0 && replay.RetainedBytes==0,
                "wire finite before allocation " + i);
        }
        Check(!MineFlayerTrailWire.Validate(null,WireProtocol.Revision), "wire null packet");
        bool lengths = true;
        for (int length = 0; length < packet0.Length; length++)
        {
            var shortPacket = new byte[length]; Array.Copy(packet0,shortPacket,length);
            lengths &= InvalidWire(shortPacket);
        }
        foreach (int length in new[] { packet0.Length+1, 1165, 1200 })
        {
            var longPacket = new byte[length]; Array.Copy(packet0,longPacket,packet0.Length);
            lengths &= InvalidWire(longPacket);
        }
        Check(lengths, "wire all truncations and surplus");
        var end = TrailFrame(0); end.Ended=true; end.Mesh=null;
        var endPacket = TrailPackets(end)[0];
        Check(endPacket.Length==32 && endPacket[6]==2 && MineFlayerTrailWire.Validate(endPacket,WireProtocol.Revision),
            "wire canonical end");
        foreach (int at in new[] { 24,28,30 })
            Check(!MineFlayerTrailWire.Validate(Changed(endPacket,at,1),WireProtocol.Revision), "wire end render zero " + at);
        byte[] hidden = TrailPackets(TrailFrame(0))[0];
        Check(!MineFlayerTrailWire.Validate(Changed(hidden,6,1),WireProtocol.Revision), "wire empty cannot visible");
        Check(!MineFlayerTrailWire.Validate(Changed(hidden,6,3),WireProtocol.Revision), "wire hidden invalid flags");

        var fixture = new Fixture(); fixture.Start(64);
        fixture.live.CustomTrailRenderer.transform.position=new Vector3(13,-4,2);
        fixture.live.CustomTrailRenderer.transform.eulerAngles=new Vector3(37,0,23);
        var resources=fixture.Resources(); var sampler=new MineFlayerTrailSampler(resources,fixture.live); sampler.Sample();
        frame.Mesh=sampler.Current;
        var final=Deliver(new MineFlayerTrailReplay(),TrailPackets(frame),1);
        using (var view=new MineFlayerTrailVisual(resources))
        {
            bool applied=final!=null && view.Apply(final.Mesh);
            var mesh=Field<Mesh>(view,"mesh");
            Check(applied && ExactMesh(sampler.Current,final.Mesh) && mesh.vertices.Count==64
                && BitsEqual(mesh.colors[63].g,sampler.Current.Colors[63].g)
                && mesh.triangles.Count==186 && mesh.triangles[185]==61,
                "wire actual sampler to view");
        }
    }

    private static void ReplayTests()
    {
        var replay=new MineFlayerTrailReplay(); var first=TrailFrame(64);
        var p=TrailPackets(first); MineFlayerTrailWire.Frame output, published; float received;
        Check(!replay.Receive(p[2],WireProtocol.Revision,1,out output) && output==null && replay.PendingCount==1
            && !replay.TryGet(70000,out published,out received), "replay incomplete unpublished");
        Check(!replay.Receive(p[2],WireProtocol.Revision,1.01f,out output) && replay.PendingCount==1,
            "replay duplicate fragment");
        Check(!replay.Receive(p[0],WireProtocol.Revision,1.02f,out output)
            && replay.Receive(p[1],WireProtocol.Revision,1.03f,out output) && ExactMesh(first.Mesh,output.Mesh),
            "replay complete exactly once");
        published=output; int retained=replay.RetainedBytes;
        Check(Deliver(replay,p,1.1f)==null && replay.TryGet(70000,out output,out received)
            && ReferenceEquals(published,output) && received==1.03f && retained==replay.RetainedBytes,
            "replay duplicate no freshness");
        var second=TrailFrame(32,70000,2); var p2=TrailPackets(second);
        replay.Receive(p2[0],WireProtocol.Revision,1.12f,out output);
        Check(replay.TryGet(70000,out output,out received) && ReferenceEquals(output,published) && published!=null
            && replay.RetainedBytes>retained && ExactMesh(first.Mesh,published.Mesh), "replay pending preserves published");
        int before=replay.RetainedBytes;
        foreach (int at in new[] { 16,18 })
            Check(!replay.Receive(Changed(p2[1],at,(byte)(p2[1][at]+1)),WireProtocol.Revision,1.13f,out output)
                && replay.RetainedBytes==before, "replay conflicting metadata " + at);
        Check(replay.Receive(p2[1],WireProtocol.Revision,1.14f,out output) && ExactMesh(second.Mesh,output.Mesh)
            && replay.PendingCount==0 && replay.RetainedBytes<before, "replay replaces complete releases old");
        replay.Expire(1.5f);
        Check(!replay.TryGet(70000,out output,out received) && replay.RetainedBytes==0 && replay.Count==1
            && Deliver(replay,p2,1.5f)==null, "replay stale releases preserves order");
        Check(Deliver(replay,TrailPackets(TrailFrame(4,70000,3)),1.51f)!=null, "replay newer after stale");
        var end=TrailFrame(0,70000,4); end.Ended=true; end.Mesh=null;
        output=Deliver(replay,TrailPackets(end),1.52f);
        Check(output!=null && output.Ended && replay.RetainedBytes==0 && replay.PendingCount==0
            && !replay.TryGet(70000,out output,out received), "replay end releases");
        Check(Deliver(replay,TrailPackets(TrailFrame(4,70000,5)),1.53f)==null, "replay end never resurrects");
        replay.Clear();
        Check(replay.Count==0 && replay.RetainedBytes==0 && replay.PendingCount==0
            && Deliver(replay,p,0)!=null, "replay clear resets world and clock");
        replay.Clear();
        Check(Deliver(replay,TrailPackets(TrailFrame(4,70000,uint.MaxValue)),1)!=null
            && Deliver(replay,TrailPackets(TrailFrame(4,70000,1)),1)!=null
            && Deliver(replay,TrailPackets(TrailFrame(4,70000,uint.MaxValue)),1)==null, "replay sequence wrap");
        Check(Deliver(replay,TrailPackets(TrailFrame(4,70000,0x80000001)),1)==null, "replay half range rejected");
        replay.Clear();
        replay.Receive(p[0],WireProtocol.Revision,1,out output);
        replay.Receive(p[0],WireProtocol.Revision,1.2f,out output);
        replay.Expire(1.25f);
        Check(replay.PendingCount==0 && replay.RetainedBytes==0 && Deliver(replay,p,1.25f)==null,
            "replay fixed pending expiry");
        Check(Deliver(replay,p2,1.25f)!=null, "replay new sequence after incomplete expiry");
        replay.Clear();
        replay.Receive(p[0],WireProtocol.Revision,1,out output);
        end.Sequence=2;
        Check(Deliver(replay,TrailPackets(end),1)!=null && replay.PendingCount==0 && replay.RetainedBytes==0
            && Deliver(replay,p,1)==null, "replay end cancels partial");
        replay.Clear();
        Deliver(replay,TrailPackets(TrailFrame(4)),1);
        var wrongOwner=TrailFrame(4,70000,2); wrongOwner.Owner=1;
        var wrongTemplate=TrailFrame(4,70000,2); wrongTemplate.Template=1;
        Check(Deliver(replay,TrailPackets(wrongOwner),1)==null
            && Deliver(replay,TrailPackets(wrongTemplate),1)==null
            && replay.TryGet(70000,out output,out received) && output.Sequence==1,
            "replay identity cannot rebind");
        replay.Clear();
        replay.Receive(p[0],WireProtocol.Revision,1,out output);
        replay.Receive(p2[0],WireProtocol.Revision,1.01f,out output);
        Check(Deliver(replay,p,1.02f)==null && replay.PendingCount==1
            && replay.Receive(p2[1],WireProtocol.Revision,1.02f,out output) && ExactMesh(second.Mesh,output.Mesh),
            "replay newer pending replaces older");
        foreach (float now in new[] { float.NaN,float.PositiveInfinity,float.NegativeInfinity,-1f,0.99f })
        {
            replay.Clear(); Deliver(replay,TrailPackets(TrailFrame(4)),1);
            retained=replay.RetainedBytes;
            Check(Deliver(replay,TrailPackets(TrailFrame(4,70000,2)),now)==null && replay.RetainedBytes==retained,
                "replay invalid clock " + now);
            replay.Expire(now);
            Check(replay.TryGet(70000,out output,out received) && received==1, "replay invalid expiry clock " + now);
        }
        replay.Clear();
        var retired=TrailFrame(4,uint.MaxValue); retired.Template=0;
        Check(!replay.Retire(0) && replay.Count==0 && replay.Retire(uint.MaxValue)
            && Deliver(replay,TrailPackets(retired),1)==null, "replay early retirement");
        replay.Clear(); Deliver(replay,TrailPackets(TrailFrame(4)),1); replay.Receive(p2[0],WireProtocol.Revision,1,out output);
        Check(replay.Retire(70000) && replay.RetainedBytes==0 && replay.PendingCount==0
            && Deliver(replay,p2,1)==null, "replay retirement both buffers");
        replay.Clear();
        for (uint id=1;id<=MineFlayerTrailReplay.MaxTracked;id++) replay.Retire(id);
        Check(replay.Count==4096 && !replay.Retire(4097) && Deliver(replay,TrailPackets(TrailFrame(4,4097)),1)==null
            && replay.Count==4096, "replay bounded identities");
        replay.Clear();
        for (uint id=1;id<=256;id++)
            replay.Receive(TrailPackets(TrailFrame(32,id))[0],WireProtocol.Revision,1,out output);
        before=replay.RetainedBytes;
        replay.Receive(TrailPackets(TrailFrame(32,257))[0],WireProtocol.Revision,1,out output);
        Check(replay.PendingCount==256 && replay.RetainedBytes==before, "replay pending capacity");
        // Completion of an existing frame is legal at capacity.
        Check(replay.Receive(TrailPackets(TrailFrame(32,1))[1],WireProtocol.Revision,1,out output)
            && replay.PendingCount==255, "replay existing completes at capacity");
        replay.Clear();
        int charged=2048*36+67+256, admitted=MineFlayerTrailReplay.MaxBytes/charged;
        for (uint id=1;id<=(uint)admitted;id++) Deliver(replay,TrailPackets(TrailFrame(2048,id)),1);
        before=replay.RetainedBytes;
        Check(before==admitted*charged && before<=MineFlayerTrailReplay.MaxBytes
            && Deliver(replay,TrailPackets(TrailFrame(2048,(uint)admitted+1)),1)==null
            && replay.RetainedBytes==before, "replay published byte budget");
        // A newer pending frame must account for the old published frame too.
        replay.Receive(TrailPackets(TrailFrame(2048,1,2))[0],WireProtocol.Revision,1,out output);
        Check(replay.RetainedBytes==before && replay.PendingCount==0, "replay double buffer byte budget");
        replay.Expire(1.36f);
        Check(replay.RetainedBytes==0 && replay.PendingCount==0
            && Deliver(replay,TrailPackets(TrailFrame(2048,1,3)),1.36f)!=null, "replay expired capacity reusable");
        replay.Clear();
        Check(float.IsPositiveInfinity(Field<float>(replay,"nextExpiry")), "replay clear resets expiry schedule");
        replay.Receive(p[0],WireProtocol.Revision,1,out output);
        Check(Field<float>(replay,"nextExpiry")==1.25f, "replay schedules pending deadline");
        replay.Expire(1.24f);
        Check(replay.PendingCount==1 && Field<float>(replay,"nextExpiry")==1.25f,
            "replay retains pending before deadline");
        Deliver(replay,p,1.24f);
        replay.Expire(1.25f);
        Check(replay.TryGet(70000,out output,out received)
            && Field<float>(replay,"nextExpiry")==1.24f+MineFlayerTrailReplay.StaleSeconds,
            "replay schedules published deadline");
        replay.Expire(1.60f);
        Check(replay.RetainedBytes==0 && float.IsPositiveInfinity(Field<float>(replay,"nextExpiry")),
            "replay empty cache has no expiry scan");
        ReplayConflictTests();
    }

    private static void ReplayConflictTests()
    {
        var packets = TrailPackets(TrailFrame(32, 70000, 2));
        var conflicts = new List<byte[]>();
        var labels = new List<string>();
        foreach (int at in new[] { 24, 28, 30 })
        {
            conflicts.Add(Changed(packets[0], at, (byte)(packets[0][at] + 1)));
            labels.Add("metadata " + at);
        }
        conflicts.Add(TrailPackets(TrailFrame(34, 70000, 2))[0]); labels.Add("count");
        conflicts.Add(TrailPackets(TrailFrame(64, 70000, 2))[0]); labels.Add("chunks");
        conflicts.Add(TrailPackets(TrailFrame(0, 70000, 2))[0]); labels.Add("empty");
        var end = TrailFrame(0, 70000, 2); end.Ended = true; end.Mesh = null;
        conflicts.Add(TrailPackets(end)[0]); labels.Add("end");
        foreach (int vertex in new[] { 0, 15, 30 })
            for (int field = 0; field < 9; field++)
            {
                var packet = (byte[])packets[0].Clone();
                int at = MineFlayerTrailWire.HeaderSize + vertex * MineFlayerTrailWire.VertexSize + field * 4;
                Array.Copy(BitConverter.GetBytes(37.125f), 0, packet, at, 4);
                conflicts.Add(packet); labels.Add("payload " + vertex + ":" + field);
            }
        var signedZero = (byte[])packets[0].Clone();
        signedZero[35] = 128;
        conflicts.Add(signedZero); labels.Add("signed zero");
        for (int i = 0; i < conflicts.Count; i++)
        {
            var replay = new MineFlayerTrailReplay();
            var previous = Deliver(replay, TrailPackets(TrailFrame(4)), 1);
            int retained = replay.RetainedBytes;
            MineFlayerTrailWire.Frame frame; float received;
            replay.Receive(packets[0], WireProtocol.Revision, 1.05f, out frame);
            Check(MineFlayerTrailWire.Validate(conflicts[i], WireProtocol.Revision)
                && RejectTrail(replay, conflicts[i], 1.06f)
                && replay.PendingCount == 0 && replay.RetainedBytes == retained,
                "replay conflict releases " + labels[i]);
            Check(replay.TryGet(70000, out frame, out received) && ReferenceEquals(frame, previous)
                && received == 1 && ExactMesh(frame.Mesh, TrailFrame(4).Mesh),
                "replay conflict preserves complete " + labels[i]);
            Check(Deliver(replay, packets, 1.07f) == null && Deliver(replay, packets, 1.08f) == null
                && replay.PendingCount == 0 && replay.RetainedBytes == retained,
                "replay conflict cannot reopen " + labels[i]);
            replay.Expire(1.36f);
            Check(!replay.TryGet(70000, out frame, out received) && replay.RetainedBytes == 0
                && Deliver(replay, packets, 1.37f) == null, "replay conflict fixed freshness " + labels[i]);
            var newer = TrailFrame(64, 70000, 3);
            frame = Deliver(replay, TrailPackets(newer), 1.38f);
            Check(frame != null && frame.Sequence == 3 && ExactMesh(frame.Mesh, newer.Mesh),
                "replay conflict newer recovery " + labels[i]);
        }
        foreach (int count in new[] { 0, 4, 30, 32, 64, 2048 })
        {
            var input = TrailFrame(count);
            var slices = TrailPackets(input);
            MineFlayerTrailWire.Header header;
            MineFlayerTrailWire.TryHeader(slices[0], WireProtocol.Revision, out header);
            var mesh = MineFlayerTrailWire.Allocate(header);
            foreach (byte[] slice in slices)
            {
                MineFlayerTrailWire.TryHeader(slice, WireProtocol.Revision, out header);
                MineFlayerTrailWire.DecodeSlice(slice, header, mesh);
            }
            bool identical = true;
            foreach (byte[] slice in slices)
            {
                MineFlayerTrailWire.TryHeader(slice, WireProtocol.Revision, out header);
                identical &= MineFlayerTrailWire.MatchesSlice(slice, header, mesh);
            }
            Check(identical && ExactMesh(input.Mesh, mesh), "replay compare exact slices " + count);
            for (int field = 0; field < 9; field++)
            {
                bool readOnly = true;
                foreach (byte[] slice in slices)
                {
                    if (slice.Length == MineFlayerTrailWire.HeaderSize) continue;
                    var changed = (byte[])slice.Clone();
                    int at = changed.Length - MineFlayerTrailWire.VertexSize + field * 4;
                    Array.Copy(BitConverter.GetBytes(37.125f), 0, changed, at, 4);
                    var unchanged = (byte[])changed.Clone();
                    MineFlayerTrailWire.TryHeader(changed, WireProtocol.Revision, out header);
                    readOnly &= !MineFlayerTrailWire.MatchesSlice(changed, header, mesh);
                    for (int b = 0; b < changed.Length; b++) readOnly &= changed[b] == unchanged[b];
                    readOnly &= ExactMesh(input.Mesh, mesh);
                }
                Check(readOnly, "replay compare read only " + count + ":" + field);
            }
        }

        var ownedReplay = new MineFlayerTrailReplay();
        var owned = TrailPackets(TrailFrame(32));
        MineFlayerTrailWire.Frame output;
        ownedReplay.Receive(owned[0], WireProtocol.Revision, 1, out output);
        owned[0][32] ^= 1;
        output = Deliver(ownedReplay, new[] { owned[1] }, 1.01f);
        Check(output != null && ExactMesh(output.Mesh, TrailFrame(32).Mesh),
            "replay decoded ingress owns accepted values");

        // Invalid and foreign-identity packets cannot poison an otherwise valid flight.
        foreach (int at in new[] { 0, 5, 16, 18, 23 })
        {
            var replay = new MineFlayerTrailReplay();
            replay.Receive(packets[0], WireProtocol.Revision, 1, out output);
            var wrong = Changed(packets[0], at, (byte)(packets[0][at] + 1));
            int retained = replay.RetainedBytes;
            Check(RejectTrail(replay, wrong, 1.01f) && replay.PendingCount == 1
                && replay.RetainedBytes == retained && Deliver(replay, packets, 1.02f) != null,
                "replay unrelated rejection preserves pending " + at);
        }
    }
}
