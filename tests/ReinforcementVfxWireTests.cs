using System;
using EtgMultiplayer;

public static class ReinforcementVfxWireTests
{
    private static int checks;

    private static void Check(bool ok, string label)
    {
        checks++;
        if (!ok) throw new Exception(label);
    }

    private static ReinforcementVfxWire.Record MakeRecord(int ordinal)
    {
        return new ReinforcementVfxWire.Record
        {
            AudioSequence = (ulong)(1000 + ordinal),
            Enemy = (ushort)(10 + ordinal),
            Kind = (byte)(ordinal % 2),
            Paused = ordinal % 2 == 1,
            RoomX = 100 + ordinal * 3,
            RoomY = -200 - ordinal * 5,
            Frames = 17 + ordinal,
            Phase = 12.5f + ordinal * 0.25f,
            Fps = 16f,
            X = 1.5f + ordinal,
            Y = -2.25f - ordinal,
            Z = 3.75f + ordinal,
            Height = 0.5f + ordinal,
            ScaleX = 1f + ordinal * 0.125f,
            ScaleY = 2f + ordinal * 0.25f,
            ScaleZ = 0.75f + ordinal * 0.5f
        };
    }

    private static ReinforcementVfxWire.Snapshot MakeSnapshot(uint sequence, int count)
    {
        ReinforcementVfxWire.Record[] records = new ReinforcementVfxWire.Record[count];
        for (int index = 0; index < count; index++)
            records[index] = MakeRecord(index);
        return new ReinforcementVfxWire.Snapshot
        {
            Sequence = sequence,
            HostMs = 0x89ABCDEFu,
            ScaledTime = 123.25f,
            TimeScale = 1f,
            Records = records
        };
    }

    private static void CheckRecord(ReinforcementVfxWire.Record expected, ReinforcementVfxWire.Record actual, string label)
    {
        Check(actual.AudioSequence == expected.AudioSequence
            && actual.Enemy == expected.Enemy
            && actual.Kind == expected.Kind
            && actual.Paused == expected.Paused
            && actual.RoomX == expected.RoomX
            && actual.RoomY == expected.RoomY
            && actual.Frames == expected.Frames
            && actual.Phase == expected.Phase
            && actual.Fps == expected.Fps
            && actual.X == expected.X
            && actual.Y == expected.Y
            && actual.Z == expected.Z
            && actual.Height == expected.Height
            && actual.ScaleX == expected.ScaleX
            && actual.ScaleY == expected.ScaleY
            && actual.ScaleZ == expected.ScaleZ, label);
    }

    private static byte[] WithFloat(byte[] packet, int offset, float value)
    {
        byte[] copy = (byte[])packet.Clone();
        Array.Copy(BitConverter.GetBytes(value), 0, copy, offset, 4);
        return copy;
    }

    private static byte[] WithInt(byte[] packet, int offset, int value)
    {
        byte[] copy = (byte[])packet.Clone();
        Array.Copy(BitConverter.GetBytes(value), 0, copy, offset, 4);
        return copy;
    }

    private static byte[] WithByte(byte[] packet, int offset, byte value)
    {
        byte[] copy = (byte[])packet.Clone();
        copy[offset] = value;
        return copy;
    }

    private static byte[] WithUInt16(byte[] packet, int offset, ushort value)
    {
        byte[] copy = (byte[])packet.Clone();
        Array.Copy(BitConverter.GetBytes(value), 0, copy, offset, 2);
        return copy;
    }

    public static int Run()
    {
        checks = 0;
        byte revision = WireProtocol.Revision;
        ReinforcementVfxWire.Snapshot decoded;
        int start;

        ReinforcementVfxWire.Snapshot single = MakeSnapshot(101u, 1);
        byte[] singlePacket = ReinforcementVfxWire.Encode(single, 0, revision);
        Check(singlePacket.Length == ReinforcementVfxWire.HeaderSize + ReinforcementVfxWire.RecordSize,
            "single packet length");
        Check(ReinforcementVfxWire.TryRead(singlePacket, revision, out decoded, out start), "single snapshot parses");
        Check(start == 0 && decoded.Sequence == single.Sequence && decoded.HostMs == single.HostMs
            && decoded.ScaledTime == single.ScaledTime && decoded.TimeScale == single.TimeScale
            && decoded.Records.Length == 1, "single snapshot header roundtrip");
        CheckRecord(single.Records[0], decoded.Records[0], "single record roundtrip");
        Check(ReinforcementVfxWire.PhaseSeconds(decoded.Records[0], 0f, 1f) == 12.5f / 16f,
            "source phase uses frame units");
        ReinforcementVfxWire.Receiver singleReceiver = new ReinforcementVfxWire.Receiver();
        Check(singleReceiver.Accept(decoded, start, 1), "single snapshot completes");
        Check(singleReceiver.Current != null && singleReceiver.Current.Sequence == single.Sequence,
            "single snapshot becomes current");

        ReinforcementVfxWire.Snapshot multiple = MakeSnapshot(202u, 3);
        byte[] multiplePacket = ReinforcementVfxWire.Encode(multiple, 0, revision);
        Check(multiplePacket.Length == ReinforcementVfxWire.HeaderSize + 3 * ReinforcementVfxWire.RecordSize,
            "multi packet length");
        Check(ReinforcementVfxWire.TryRead(multiplePacket, revision, out decoded, out start), "multi snapshot parses");
        Check(start == 0 && decoded.Sequence == multiple.Sequence && decoded.Records.Length == 3,
            "multi snapshot header roundtrip");
        for (int index = 0; index < multiple.Records.Length; index++)
            CheckRecord(multiple.Records[index], decoded.Records[index], "multi record roundtrip " + index);
        Check(!decoded.Records[0].Paused && decoded.Records[1].Paused && !decoded.Records[2].Paused,
            "pause state roundtrip");
        ReinforcementVfxWire.Receiver multipleReceiver = new ReinforcementVfxWire.Receiver();
        Check(multipleReceiver.Accept(decoded, start, 3), "multi snapshot completes");
        Check(multipleReceiver.Current != null && multipleReceiver.Current.Records.Length == 3,
            "multi snapshot becomes current");

        ReinforcementVfxWire.Snapshot empty = MakeSnapshot(303u, 0);
        byte[] emptyPacket = ReinforcementVfxWire.Encode(empty, 0, revision);
        Check(emptyPacket.Length == ReinforcementVfxWire.HeaderSize, "empty packet length");
        Check(ReinforcementVfxWire.TryRead(emptyPacket, revision, out decoded, out start), "empty snapshot parses");
        Check(start == 0 && decoded.Sequence == empty.Sequence && decoded.HostMs == empty.HostMs
            && decoded.ScaledTime == empty.ScaledTime && decoded.TimeScale == empty.TimeScale
            && decoded.Records.Length == 0, "empty snapshot roundtrip");
        ReinforcementVfxWire.Receiver emptyReceiver = new ReinforcementVfxWire.Receiver();
        Check(emptyReceiver.Accept(decoded, 0, 0), "empty snapshot completes");
        Check(emptyReceiver.Current != null && emptyReceiver.Current.Records.Length == 0,
            "empty snapshot becomes current");

        int[] chunkOrders = { 2, 0, 1, 0, 2, 1, 1, 2, 0 };
        for (int orderStart = 0; orderStart < chunkOrders.Length; orderStart += 3)
        {
            int chunkedCount = ReinforcementVfxWire.MaxRecords * 2 + 1;
            ReinforcementVfxWire.Snapshot chunked = MakeSnapshot((uint)(404 + orderStart), chunkedCount);
            ReinforcementVfxWire.Receiver chunkReceiver = new ReinforcementVfxWire.Receiver();
            for (int orderIndex = orderStart; orderIndex < orderStart + 3; orderIndex++)
            {
                int chunkStart = chunkOrders[orderIndex] * ReinforcementVfxWire.MaxRecords;
                byte[] chunkPacket = ReinforcementVfxWire.Encode(chunked, chunkStart, revision);
                Check(chunkPacket.Length <= WireProtocol.MaxInnerPayload, "chunk stays within inner payload");
                Check(ReinforcementVfxWire.TryRead(chunkPacket, revision, out decoded, out start), "chunk parses");
                Check(start == chunkStart, "chunk start roundtrip");
                Check(decoded.Records.Length == Math.Min(ReinforcementVfxWire.MaxRecords, chunkedCount - chunkStart),
                    "chunk record count");
                bool completed = chunkReceiver.Accept(decoded, start, chunked.Records.Length);
                Check(completed == (orderIndex == orderStart + 2), "out-of-order chunk completion");
                if (orderIndex < orderStart + 2)
                    Check(chunkReceiver.Current == null, "partial chunks do not publish current");
            }
            Check(chunkReceiver.Current != null && chunkReceiver.Current.Sequence == chunked.Sequence
                && chunkReceiver.Current.Records.Length == chunked.Records.Length,
                "chunked snapshot becomes current");
            for (int index = 0; index < chunked.Records.Length; index++)
                CheckRecord(chunked.Records[index], chunkReceiver.Current.Records[index],
                    "chunked record roundtrip " + index);
        }

        int duplicateTotal = ReinforcementVfxWire.MaxRecords * 2;
        ReinforcementVfxWire.Snapshot duplicateSnapshot = MakeSnapshot(600u, duplicateTotal);
        byte[] duplicateFirstPacket = ReinforcementVfxWire.Encode(duplicateSnapshot, 0, revision);
        byte[] duplicateSecondPacket = ReinforcementVfxWire.Encode(
            duplicateSnapshot, ReinforcementVfxWire.MaxRecords, revision);
        ReinforcementVfxWire.Snapshot duplicateFirstChunk;
        ReinforcementVfxWire.Snapshot duplicateSecondChunk;
        Check(ReinforcementVfxWire.TryRead(duplicateFirstPacket, revision, out duplicateFirstChunk, out start),
            "duplicate first chunk parses");
        Check(ReinforcementVfxWire.TryRead(duplicateSecondPacket, revision, out duplicateSecondChunk, out start),
            "duplicate second chunk parses");
        ReinforcementVfxWire.Receiver duplicatePendingReceiver = new ReinforcementVfxWire.Receiver();
        Check(!duplicatePendingReceiver.Accept(duplicateFirstChunk, 0, duplicateTotal),
            "duplicate pending first chunk");
        Check(!duplicatePendingReceiver.Accept(duplicateFirstChunk, 0, duplicateTotal),
            "duplicate pending chunk rejected");
        Check(duplicatePendingReceiver.Current == null, "duplicate chunk does not complete early");
        Check(duplicatePendingReceiver.Accept(duplicateSecondChunk, ReinforcementVfxWire.MaxRecords, duplicateTotal),
            "duplicate pending tail completes");
        Check(duplicatePendingReceiver.Current != null
            && duplicatePendingReceiver.Current.Records.Length == duplicateTotal,
            "duplicate chunk completion keeps total");

        int newerTotal = ReinforcementVfxWire.MaxRecords * 2;
        ReinforcementVfxWire.Snapshot olderPending = MakeSnapshot(601u, newerTotal);
        ReinforcementVfxWire.Snapshot newerPending = MakeSnapshot(602u, newerTotal);
        olderPending.Records[0].AudioSequence = 6100u;
        newerPending.Records[0].AudioSequence = 6200u;
        newerPending.Records[ReinforcementVfxWire.MaxRecords].AudioSequence = 6201u;
        byte[] olderFirstPacket = ReinforcementVfxWire.Encode(olderPending, 0, revision);
        byte[] olderSecondPacket = ReinforcementVfxWire.Encode(olderPending, ReinforcementVfxWire.MaxRecords, revision);
        byte[] newerFirstPacket = ReinforcementVfxWire.Encode(newerPending, 0, revision);
        byte[] newerSecondPacket = ReinforcementVfxWire.Encode(newerPending, ReinforcementVfxWire.MaxRecords, revision);
        ReinforcementVfxWire.Snapshot olderFirstChunk;
        ReinforcementVfxWire.Snapshot olderSecondChunk;
        ReinforcementVfxWire.Snapshot newerFirstChunk;
        ReinforcementVfxWire.Snapshot newerSecondChunk;
        Check(ReinforcementVfxWire.TryRead(olderFirstPacket, revision, out olderFirstChunk, out start),
            "older pending first chunk parses");
        Check(ReinforcementVfxWire.TryRead(olderSecondPacket, revision, out olderSecondChunk, out start),
            "older pending second chunk parses");
        Check(ReinforcementVfxWire.TryRead(newerFirstPacket, revision, out newerFirstChunk, out start),
            "newer pending first chunk parses");
        Check(ReinforcementVfxWire.TryRead(newerSecondPacket, revision, out newerSecondChunk, out start),
            "newer pending second chunk parses");
        ReinforcementVfxWire.Receiver newerPendingReceiver = new ReinforcementVfxWire.Receiver();
        Check(!newerPendingReceiver.Accept(olderFirstChunk, 0, newerTotal), "older pending first chunk");
        Check(!newerPendingReceiver.Accept(newerFirstChunk, 0, newerTotal), "newer pending replaces older");
        Check(!newerPendingReceiver.Accept(olderSecondChunk, ReinforcementVfxWire.MaxRecords, newerTotal),
            "older pending tail rejected");
        Check(newerPendingReceiver.Accept(newerSecondChunk, ReinforcementVfxWire.MaxRecords, newerTotal),
            "newer pending completes");
        Check(newerPendingReceiver.Current != null
            && newerPendingReceiver.Current.Sequence == newerPending.Sequence,
            "newer pending sequence applies");
        Check(newerPendingReceiver.Current.Records[0].AudioSequence == 6200u
            && newerPendingReceiver.Current.Records[ReinforcementVfxWire.MaxRecords].AudioSequence == 6201u,
            "newer pending records do not mix older");
        ReinforcementVfxWire.Snapshot newestPending = MakeSnapshot(603u, newerTotal);
        newestPending.Records[0].AudioSequence = 6300u;
        newestPending.Records[ReinforcementVfxWire.MaxRecords].AudioSequence = 6301u;
        byte[] newestFirstPacket = ReinforcementVfxWire.Encode(newestPending, 0, revision);
        byte[] newestSecondPacket = ReinforcementVfxWire.Encode(
            newestPending, ReinforcementVfxWire.MaxRecords, revision);
        ReinforcementVfxWire.Snapshot newestFirstChunk;
        ReinforcementVfxWire.Snapshot newestSecondChunk;
        Check(ReinforcementVfxWire.TryRead(newestFirstPacket, revision, out newestFirstChunk, out start),
            "newest pending first chunk parses");
        Check(ReinforcementVfxWire.TryRead(newestSecondPacket, revision, out newestSecondChunk, out start),
            "newest pending second chunk parses");
        Check(!newerPendingReceiver.Accept(newestFirstChunk, 0, newerTotal),
            "newest pending starts while prior pending present");
        Check(!newerPendingReceiver.Accept(newerSecondChunk, ReinforcementVfxWire.MaxRecords, newerTotal),
            "abandoned pending tail rejected");
        Check(newerPendingReceiver.Accept(newestSecondChunk, ReinforcementVfxWire.MaxRecords, newerTotal),
            "newest pending completes without prior tail");
        Check(newerPendingReceiver.Current != null
            && newerPendingReceiver.Current.Sequence == newestPending.Sequence,
            "newest pending sequence replaces prior");
        Check(newerPendingReceiver.Current.Records[0].AudioSequence == 6300u
            && newerPendingReceiver.Current.Records[ReinforcementVfxWire.MaxRecords].AudioSequence == 6301u,
            "newest pending records do not mix abandoned");

        ReinforcementVfxWire.Receiver wrapReceiver = new ReinforcementVfxWire.Receiver();
        ReinforcementVfxWire.Snapshot beforeWrap = MakeSnapshot(uint.MaxValue, 1);
        ReinforcementVfxWire.Snapshot afterWrap = MakeSnapshot(1u, 1);
        Check(wrapReceiver.Accept(beforeWrap, 0, 1), "pre-wrap snapshot applies");
        Check(!wrapReceiver.Accept(beforeWrap, 0, 1), "pre-wrap duplicate rejected");
        Check(wrapReceiver.Accept(afterWrap, 0, 1), "post-wrap snapshot applies");
        Check(wrapReceiver.Current != null && wrapReceiver.Current.Sequence == afterWrap.Sequence,
            "post-wrap sequence current");
        Check(!wrapReceiver.Accept(beforeWrap, 0, 1), "old pre-wrap sequence rejected");

        int wrapTotal = ReinforcementVfxWire.MaxRecords * 2;
        ReinforcementVfxWire.Snapshot preWrapPending = MakeSnapshot(uint.MaxValue, wrapTotal);
        ReinforcementVfxWire.Snapshot postWrapPending = MakeSnapshot(1u, wrapTotal);
        postWrapPending.Records[0].AudioSequence = 7200u;
        postWrapPending.Records[ReinforcementVfxWire.MaxRecords].AudioSequence = 7201u;
        byte[] preWrapFirstPacket = ReinforcementVfxWire.Encode(preWrapPending, 0, revision);
        byte[] preWrapSecondPacket = ReinforcementVfxWire.Encode(
            preWrapPending, ReinforcementVfxWire.MaxRecords, revision);
        byte[] postWrapFirstPacket = ReinforcementVfxWire.Encode(postWrapPending, 0, revision);
        byte[] postWrapSecondPacket = ReinforcementVfxWire.Encode(
            postWrapPending, ReinforcementVfxWire.MaxRecords, revision);
        ReinforcementVfxWire.Snapshot preWrapFirstChunk;
        ReinforcementVfxWire.Snapshot preWrapSecondChunk;
        ReinforcementVfxWire.Snapshot postWrapFirstChunk;
        ReinforcementVfxWire.Snapshot postWrapSecondChunk;
        Check(ReinforcementVfxWire.TryRead(preWrapFirstPacket, revision, out preWrapFirstChunk, out start),
            "pre-wrap pending first chunk parses");
        Check(ReinforcementVfxWire.TryRead(preWrapSecondPacket, revision, out preWrapSecondChunk, out start),
            "pre-wrap pending second chunk parses");
        Check(ReinforcementVfxWire.TryRead(postWrapFirstPacket, revision, out postWrapFirstChunk, out start),
            "post-wrap pending first chunk parses");
        Check(ReinforcementVfxWire.TryRead(postWrapSecondPacket, revision, out postWrapSecondChunk, out start),
            "post-wrap pending second chunk parses");
        ReinforcementVfxWire.Receiver wrapPendingReceiver = new ReinforcementVfxWire.Receiver();
        Check(!wrapPendingReceiver.Accept(preWrapFirstChunk, 0, wrapTotal), "pre-wrap pending first chunk");
        Check(!wrapPendingReceiver.Accept(postWrapFirstChunk, 0, wrapTotal), "post-wrap pending replaces older");
        Check(!wrapPendingReceiver.Accept(preWrapSecondChunk, ReinforcementVfxWire.MaxRecords, wrapTotal),
            "pre-wrap pending tail rejected");
        Check(wrapPendingReceiver.Accept(postWrapSecondChunk, ReinforcementVfxWire.MaxRecords, wrapTotal),
            "post-wrap pending completes");
        Check(wrapPendingReceiver.Current != null && wrapPendingReceiver.Current.Sequence == postWrapPending.Sequence,
            "post-wrap pending sequence current");
        Check(wrapPendingReceiver.Current.Records[0].AudioSequence == 7200u
            && wrapPendingReceiver.Current.Records[ReinforcementVfxWire.MaxRecords].AudioSequence == 7201u,
            "post-wrap pending records do not mix older");

        ReinforcementVfxWire.Receiver retainedReceiver = new ReinforcementVfxWire.Receiver();
        ReinforcementVfxWire.Snapshot retained = MakeSnapshot(505u, 2);
        Check(retainedReceiver.Accept(retained, 0, retained.Records.Length), "prior current applies");
        ReinforcementVfxWire.Snapshot replacement = MakeSnapshot(506u, ReinforcementVfxWire.MaxRecords + 1);
        byte[] replacementPacket = ReinforcementVfxWire.Encode(replacement, 0, revision);
        Check(ReinforcementVfxWire.TryRead(replacementPacket, revision, out decoded, out start),
            "replacement chunk parses");
        Check(!retainedReceiver.Accept(decoded, start, replacement.Records.Length),
            "missing replacement chunk remains pending");
        Check(retainedReceiver.Current != null && retainedReceiver.Current.Sequence == retained.Sequence
            && retainedReceiver.Current.Records.Length == retained.Records.Length,
            "missing chunks cannot retire last current");

        ReinforcementVfxWire.Receiver duplicateReceiver = new ReinforcementVfxWire.Receiver();
        Check(duplicateReceiver.Accept(retained, 0, retained.Records.Length), "duplicate baseline applies");
        Check(!duplicateReceiver.Accept(retained, 0, retained.Records.Length), "duplicate snapshot rejected");
        ReinforcementVfxWire.Snapshot older = MakeSnapshot(504u, 2);
        Check(!duplicateReceiver.Accept(older, 0, older.Records.Length), "sequence regression rejected");
        ReinforcementVfxWire.Snapshot newer = MakeSnapshot(507u, 2);
        Check(duplicateReceiver.Accept(newer, 0, newer.Records.Length), "newer snapshot applies");
        Check(!duplicateReceiver.Accept(retained, 0, retained.Records.Length), "reapplied old snapshot rejected");

        ReinforcementVfxWire.Record delayed = MakeRecord(0);
        delayed.Phase = 12.5f;
        delayed.Fps = 16f;
        delayed.Frames = 17;
        delayed.Paused = false;
        float duration = delayed.Frames / delayed.Fps;
        float sourcePhase = ReinforcementVfxWire.PhaseSeconds(delayed, 0f, 1f);
        float remaining = duration - sourcePhase;
        Check(duration == 17f / 16f && sourcePhase == 12.5f / 16f,
            "real duration and delayed source phase");
        Check(sourcePhase < duration, "delayed source retains remaining phase");
        Check(remaining == (17f - 12.5f) / 16f, "remaining truncates delayed phase");
        Check(ReinforcementVfxWire.PhaseSeconds(delayed, remaining - 0.01f, 1f) < duration,
            "remaining window stays visible");
        Check(!(ReinforcementVfxWire.PhaseSeconds(delayed, remaining, 1f) < duration),
            "exact remaining boundary skips");
        Check(!(ReinforcementVfxWire.PhaseSeconds(delayed, remaining + 0.01f, 1f) < duration),
            "expired source skips");
        delayed.Paused = true;
        float pausedPhase = ReinforcementVfxWire.PhaseSeconds(delayed, 5f, 1f);
        Check(pausedPhase == sourcePhase, "paused wall age does not advance source phase");
        Check(pausedPhase < duration, "paused source retains remaining phase");
        delayed.Paused = false;
        Check(!(ReinforcementVfxWire.PhaseSeconds(delayed, 5f, 1f) < duration),
            "unpaused wall age can expire source");

        byte[] validPacket = ReinforcementVfxWire.Encode(MakeSnapshot(909u, 1), 0, revision);
        Check(ReinforcementVfxWire.TryRead(validPacket, revision, out decoded, out start),
            "validation baseline parses");
        Check(!ReinforcementVfxWire.TryRead(null, revision, out decoded, out start), "null packet rejected");
        Check(!ReinforcementVfxWire.TryRead(new byte[ReinforcementVfxWire.HeaderSize - 1], revision,
            out decoded, out start), "short packet rejected");
        Check(!ReinforcementVfxWire.TryRead(WithByte(validPacket, 0, 0), revision,
            out decoded, out start), "mismatching magic rejected");
        Check(!ReinforcementVfxWire.TryRead(WithByte(validPacket, 4, 0), revision,
            out decoded, out start), "mismatching message rejected");
        Check(!ReinforcementVfxWire.TryRead(WithByte(validPacket, 6, 1), revision,
            out decoded, out start), "reserved header byte rejected");
        Check(!ReinforcementVfxWire.TryRead(validPacket, (byte)(revision + 1),
            out decoded, out start), "mismatching revision rejected");
        Check(!ReinforcementVfxWire.TryRead(WithByte(validPacket, 5, 2), revision,
            out decoded, out start), "count and length mismatch rejected");
        Check(!ReinforcementVfxWire.TryRead(WithUInt16(validPacket, 12, 0), revision,
            out decoded, out start), "empty total with records rejected");
        Check(!ReinforcementVfxWire.TryRead(WithUInt16(validPacket, 14, 1), revision,
            out decoded, out start), "start beyond total rejected");
        byte[] truncatedPacket = new byte[validPacket.Length - 1];
        Array.Copy(validPacket, truncatedPacket, truncatedPacket.Length);
        Check(!ReinforcementVfxWire.TryRead(truncatedPacket, revision, out decoded, out start),
            "truncated packet rejected");
        byte[] trailingPacket = new byte[validPacket.Length + 1];
        Array.Copy(validPacket, trailingPacket, validPacket.Length);
        Check(!ReinforcementVfxWire.TryRead(trailingPacket, revision, out decoded, out start),
            "trailing byte rejected");
        Check(!ReinforcementVfxWire.TryRead(WithFloat(validPacket, 24, -0.01f), revision,
            out decoded, out start), "negative rate rejected");
        Check(!ReinforcementVfxWire.TryRead(WithFloat(validPacket, 24, 1.5001f), revision,
            out decoded, out start), "rate above ceiling rejected");
        Check(ReinforcementVfxWire.TryRead(WithFloat(validPacket, 24, 1.5f), revision,
            out decoded, out start), "rate ceiling accepted");
        Check(!ReinforcementVfxWire.TryRead(WithFloat(validPacket, 20, -0.01f), revision,
            out decoded, out start), "negative scaled time rejected");

        float[] nonfiniteValues = { float.NaN, float.PositiveInfinity, float.NegativeInfinity };
        foreach (float value in nonfiniteValues)
        {
            Check(!ReinforcementVfxWire.TryRead(WithFloat(validPacket, 20, value), revision,
                out decoded, out start), "nonfinite scaled time rejected");
            Check(!ReinforcementVfxWire.TryRead(WithFloat(validPacket, 24, value), revision,
                out decoded, out start), "nonfinite time scale rejected");
            int[] recordFloatOffsets = { 24, 28, 32, 36, 40, 44, 48, 52, 56 };
            for (int offsetIndex = 0; offsetIndex < recordFloatOffsets.Length; offsetIndex++)
            {
                int recordOffset = ReinforcementVfxWire.HeaderSize + recordFloatOffsets[offsetIndex];
                Check(!ReinforcementVfxWire.TryRead(WithFloat(validPacket, recordOffset, value), revision,
                    out decoded, out start), "nonfinite record field rejected");
            }
        }
        Check(!ReinforcementVfxWire.TryRead(WithFloat(validPacket, ReinforcementVfxWire.HeaderSize + 24, -1f),
            revision, out decoded, out start), "negative phase rejected");
        Check(!ReinforcementVfxWire.TryRead(WithFloat(validPacket, ReinforcementVfxWire.HeaderSize + 28, 0f),
            revision, out decoded, out start), "nonpositive fps rejected");
        Check(!ReinforcementVfxWire.TryRead(WithInt(validPacket, ReinforcementVfxWire.HeaderSize + 20, 0),
            revision, out decoded, out start), "nonpositive frame count rejected");
        byte[] zeroAudio = (byte[])validPacket.Clone();
        Array.Clear(zeroAudio, ReinforcementVfxWire.HeaderSize, 8);
        Check(!ReinforcementVfxWire.TryRead(zeroAudio, revision, out decoded, out start),
            "zero audio sequence rejected");
        Check(!ReinforcementVfxWire.TryRead(WithByte(validPacket, ReinforcementVfxWire.HeaderSize + 10, 2),
            revision, out decoded, out start), "unknown kind rejected");
        Check(!ReinforcementVfxWire.TryRead(WithByte(validPacket, ReinforcementVfxWire.HeaderSize + 11, 2),
            revision, out decoded, out start), "invalid paused byte rejected");
        Check(ReinforcementVfxWire.TryRead(WithByte(validPacket, ReinforcementVfxWire.HeaderSize + 11, 1),
            revision, out decoded, out start) && decoded.Records[0].Paused,
            "paused byte one accepted");
        Check(!ReinforcementVfxWire.TryRead(WithInt(validPacket, ReinforcementVfxWire.HeaderSize + 60, 1),
            revision, out decoded, out start), "reserved record tail rejected");

        return checks;
    }

    public static int Main()
    {
        try
        {
            Console.WriteLine("REINFORCEMENT-VFX-WIRE PASS checks=" + Run() + " nativeNetworkExecution=False");
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine("FAIL " + error.Message);
            return 1;
        }
    }
}
