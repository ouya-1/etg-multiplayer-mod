using System;
using EtgMultiplayer;

// #368 离线：0xD1 通用敌人具名 VFX 帧的布局与校验（真源 src/EtgMultiplayerEnemyVfxWire.cs）。
public static class EnemyVfxWireTests
{
    private const byte Revision = 144;
    private static int checks;

    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) throw new Exception("FAIL " + label);
    }

    private static EnemyVfxWire.Record Play(ushort id, string name)
    {
        EnemyVfxWire.Record record = new EnemyVfxWire.Record();
        record.id = id;
        record.kind = EnemyVfxWire.Play;
        record.nameHash = EnemyVfxWire.HashName(name);
        record.hostMillis = 4000000000u;
        return record;
    }

    private static byte[] Frame(EnemyVfxWire.Record record)
    {
        return EnemyVfxWire.Build(new[] { record }, 0, 1, 7u, Revision);
    }

    private static byte[] Mutate(byte[] data, int at, byte value)
    {
        byte[] copy = (byte[])data.Clone();
        copy[at] = value;
        return copy;
    }

    private static byte[] WriteFloat(byte[] data, int at, float value)
    {
        byte[] copy = (byte[])data.Clone();
        Array.Copy(BitConverter.GetBytes(value), 0, copy, at, 4);
        return copy;
    }

    public static int Main()
    {
        try
        {
            Check(EnemyVfxWire.HeaderSize + EnemyVfxWire.MaxRecords * EnemyVfxWire.RecordSize
                <= WireProtocol.MaxInnerPayload, "a full frame fits the inner payload budget");
            Check(EnemyVfxWire.HeaderSize + (EnemyVfxWire.MaxRecords + 1) * EnemyVfxWire.RecordSize
                > WireProtocol.MaxInnerPayload, "MaxRecords is the largest count that fits");
            Check(EnemyVfxWire.MaxRecords <= 255, "count fits its header byte");

            // FNV-1a 32 over UTF-16 code units; the published vectors for ASCII "a" and "foobar".
            Check(EnemyVfxWire.HashName("a") == 0xE40C292Cu, "FNV-1a vector a");
            Check(EnemyVfxWire.HashName("foobar") == 0xBF9CF968u, "FNV-1a vector foobar");
            Check(EnemyVfxWire.HashName(null) == 0u && EnemyVfxWire.HashName("") == 0u, "no name hashes to 0");
            Check(EnemyVfxWire.HashName("fire") != EnemyVfxWire.HashName("tell"), "distinct names differ");

            EnemyVfxWire.Record play = Play(0, "fire");
            play.flags = EnemyVfxWire.HasPosition | EnemyVfxWire.HasNormal | EnemyVfxWire.HasVelocity;
            play.positionX = 12.5f; play.positionY = -3.25f;
            play.normalX = 0f; play.normalY = 1f;
            play.velocityX = -7.5f; play.velocityY = 2f;
            EnemyVfxWire.Record offset = Play(65535, "tell");
            offset.flags = EnemyVfxWire.HasRootOffset;
            offset.positionX = 0.5f; offset.positionY = 1.0625f;
            EnemyVfxWire.Record stop = new EnemyVfxWire.Record();
            stop.id = 42; stop.kind = EnemyVfxWire.Stop; stop.nameHash = EnemyVfxWire.HashName("charge");
            stop.hostMillis = 17u;
            EnemyVfxWire.Record kill = new EnemyVfxWire.Record();
            kill.id = 42; kill.kind = EnemyVfxWire.KillAll; kill.hostMillis = 18u;
            EnemyVfxWire.Record[] records = { play, offset, stop, kill };

            byte[] data = EnemyVfxWire.Build(records, 0, records.Length, 99u, Revision);
            Check(data != null && data.Length == EnemyVfxWire.HeaderSize + 4 * EnemyVfxWire.RecordSize,
                "four records build to the exact length");
            Check(EnemyVfxWire.Valid(data, Revision), "built frame validates");
            Check(BitConverter.ToUInt32(data, 0) == WireProtocol.Magic && data[4] == 0xD1 && data[4] == EnemyVfxWire.Message
                && data[5] == 4 && data[6] == 0 && data[7] == Revision, "header bytes");
            Check(EnemyVfxWire.Count(data) == 4 && EnemyVfxWire.ReadSequence(data) == 99u, "count and sequence");
            EnemyVfxWire.Record read;
            Check(EnemyVfxWire.TryRead(data, 0, out read) && read.id == 0 && read.kind == EnemyVfxWire.Play
                && read.flags == play.flags && read.nameHash == play.nameHash && read.hostMillis == 4000000000u
                && read.positionX == 12.5f && read.positionY == -3.25f && read.normalX == 0f && read.normalY == 1f
                && read.velocityX == -7.5f && read.velocityY == 2f, "play record round-trips (id 0 is live)");
            Check(EnemyVfxWire.TryRead(data, 1, out read) && read.id == 65535 && read.flags == EnemyVfxWire.HasRootOffset
                && read.positionX == 0.5f && read.positionY == 1.0625f && read.normalX == 0f && read.velocityY == 0f,
                "root offset record round-trips");
            Check(EnemyVfxWire.TryRead(data, 2, out read) && read.id == 42 && read.kind == EnemyVfxWire.Stop
                && read.flags == 0 && read.nameHash == stop.nameHash && read.hostMillis == 17u, "stop record round-trips");
            Check(EnemyVfxWire.TryRead(data, 3, out read) && read.kind == EnemyVfxWire.KillAll && read.nameHash == 0u,
                "kill record round-trips");
            Check(!EnemyVfxWire.TryRead(data, 4, out read) && !EnemyVfxWire.TryRead(data, -1, out read),
                "reads past the frame are refused");
            int at = EnemyVfxWire.HeaderSize;
            Check(BitConverter.ToUInt16(data, at) == 0 && data[at + 2] == EnemyVfxWire.Play
                && BitConverter.ToUInt32(data, at + 4) == play.nameHash
                && BitConverter.ToSingle(data, at + 12) == 12.5f && BitConverter.ToSingle(data, at + 32) == 2f,
                "documented offsets");

            EnemyVfxWire.Record[] full = new EnemyVfxWire.Record[EnemyVfxWire.MaxRecords + 1];
            for (int i = 0; i < full.Length; i++) full[i] = Play((ushort)i, "fire");
            byte[] max = EnemyVfxWire.Build(full, 0, EnemyVfxWire.MaxRecords, 1u, Revision);
            Check(max != null && EnemyVfxWire.Valid(max, Revision) && max.Length <= WireProtocol.MaxInnerPayload,
                "a full frame builds and validates");
            Check(EnemyVfxWire.Build(full, 0, EnemyVfxWire.MaxRecords + 1, 1u, Revision) == null, "over-full build refused");
            Check(EnemyVfxWire.Build(full, 1, EnemyVfxWire.MaxRecords, 2u, Revision) != null, "offset start builds");
            Check(EnemyVfxWire.Build(records, 0, 0, 1u, Revision) == null, "empty build refused");
            Check(EnemyVfxWire.Build(records, 0, 1, 0u, Revision) == null, "zero sequence build refused");
            Check(EnemyVfxWire.Build(records, 3, 2, 1u, Revision) == null, "range past the array refused");
            Check(EnemyVfxWire.Build(null, 0, 1, 1u, Revision) == null, "null records refused");

            Check(!EnemyVfxWire.Valid(null, Revision), "null rejected");
            Check(!EnemyVfxWire.Valid(new byte[EnemyVfxWire.HeaderSize], Revision), "header-only rejected");
            Check(!EnemyVfxWire.Valid(Mutate(data, 0, 0), Revision), "bad magic rejected");
            Check(!EnemyVfxWire.Valid(Mutate(data, 4, 0xD0), Revision), "other message rejected");
            Check(!EnemyVfxWire.Valid(Mutate(data, 5, 3), Revision), "count/length mismatch rejected");
            Check(!EnemyVfxWire.Valid(Mutate(data, 5, 0), Revision), "zero count rejected");
            Check(!EnemyVfxWire.Valid(Mutate(data, 6, 1), Revision), "reserved header byte rejected");
            Check(!EnemyVfxWire.Valid(data, (byte)(Revision - 1)), "old revision rejected");
            byte[] zeroSequence = (byte[])data.Clone(); Array.Clear(zeroSequence, 8, 4);
            Check(!EnemyVfxWire.Valid(zeroSequence, Revision), "zero sequence rejected");
            byte[] longer = new byte[data.Length + 1]; Array.Copy(data, longer, data.Length);
            Check(!EnemyVfxWire.Valid(longer, Revision), "trailing byte rejected");
            byte[] shorter = new byte[data.Length - 1]; Array.Copy(data, shorter, shorter.Length);
            Check(!EnemyVfxWire.Valid(shorter, Revision), "truncated frame rejected");

            byte[] single = Frame(play);
            Check(EnemyVfxWire.Valid(single, Revision), "single play validates");
            Check(!EnemyVfxWire.Valid(Mutate(single, at + 2, 0), Revision), "kind 0 rejected");
            Check(!EnemyVfxWire.Valid(Mutate(single, at + 2, 4), Revision), "unknown kind rejected");
            Check(!EnemyVfxWire.Valid(Mutate(single, at + 3, (byte)(play.flags | 0x80)), Revision), "reserved flag bit7 rejected");
            Check(EnemyVfxWire.Valid(Mutate(single, at + 3, EnemyVfxWire.WithChainDepth(play.flags, 7)), Revision),
                "play may carry the deepest chain depth");
            Check(!EnemyVfxWire.Valid(Mutate(single, at + 3, (byte)(play.flags | EnemyVfxWire.HasRootOffset)), Revision),
                "position and root offset are exclusive");
            byte[] noName = (byte[])single.Clone(); Array.Clear(noName, at + 4, 4);
            Check(!EnemyVfxWire.Valid(noName, Revision), "play without a name rejected");
            Check(!EnemyVfxWire.Valid(WriteFloat(single, at + 12, float.NaN), Revision), "NaN position rejected");
            Check(!EnemyVfxWire.Valid(WriteFloat(single, at + 20, float.PositiveInfinity), Revision), "infinite normal rejected");
            Check(!EnemyVfxWire.Valid(WriteFloat(single, at + 28, EnemyVfxWire.VectorBound * 2f), Revision),
                "out-of-bound velocity rejected");
            Check(EnemyVfxWire.Valid(WriteFloat(single, at + 28, EnemyVfxWire.VectorBound), Revision), "bound itself accepted");

            byte[] bare = Frame(Play(5, "fire"));
            Check(EnemyVfxWire.Valid(bare, Revision), "flagless play validates");
            Check(!EnemyVfxWire.Valid(WriteFloat(bare, at + 12, 1f), Revision), "absent position must be zero");
            Check(!EnemyVfxWire.Valid(WriteFloat(bare, at + 24, -0f), Revision), "absent normal must be +0 bytes");
            Check(!EnemyVfxWire.Valid(WriteFloat(bare, at + 32, float.NaN), Revision), "absent velocity must be zero");

            byte[] stopFrame = Frame(stop);
            Check(EnemyVfxWire.Valid(stopFrame, Revision), "stop validates");
            Check(!EnemyVfxWire.Valid(Mutate(stopFrame, at + 3, EnemyVfxWire.HasNormal), Revision), "stop with vector flags rejected");
            Check(EnemyVfxWire.Valid(Mutate(stopFrame, at + 3, EnemyVfxWire.WithChainDepth(0, 1)), Revision),
                "stop may carry a chain depth");
            Check(!EnemyVfxWire.Valid(Mutate(stopFrame, at + 3, (byte)(EnemyVfxWire.WithChainDepth(0, 1) | EnemyVfxWire.HasNormal)),
                Revision), "stop with a chain depth and a vector flag rejected");
            Check(!EnemyVfxWire.Valid(Mutate(stopFrame, at + 3, 0x80), Revision), "stop with bit7 rejected");
            byte[] stopNoName = (byte[])stopFrame.Clone(); Array.Clear(stopNoName, at + 4, 4);
            Check(!EnemyVfxWire.Valid(stopNoName, Revision), "stop without a name rejected");
            byte[] killFrame = Frame(kill);
            Check(EnemyVfxWire.Valid(killFrame, Revision), "kill validates");
            Check(!EnemyVfxWire.Valid(Mutate(killFrame, at + 4, 1), Revision), "kill with a name rejected");
            Check(!EnemyVfxWire.Valid(Mutate(killFrame, at + 3, EnemyVfxWire.HasPosition), Revision), "kill with vector flags rejected");
            Check(EnemyVfxWire.Valid(Mutate(killFrame, at + 3, EnemyVfxWire.WithChainDepth(0, 2)), Revision),
                "kill may carry a chain depth");

            // bit4-6 is the ChildAnimator chain depth, independent of the vector flags.
            for (int depth = 0; depth <= EnemyVfxWire.ChainMax; depth++)
            {
                byte withDepth = EnemyVfxWire.WithChainDepth(EnemyVfxWire.HasRootOffset | EnemyVfxWire.HasNormal, depth);
                Check(EnemyVfxWire.ChainDepth(withDepth) == depth
                    && (withDepth & EnemyVfxWire.FlagMask) == (EnemyVfxWire.HasRootOffset | EnemyVfxWire.HasNormal),
                    "chain depth " + depth + " packs beside the vector flags");
            }
            Check(EnemyVfxWire.ChainDepth(EnemyVfxWire.WithChainDepth(EnemyVfxWire.WithChainDepth(0, 7), 2)) == 2,
                "re-packing replaces the depth");
            bool threw = false;
            try { EnemyVfxWire.WithChainDepth(0, EnemyVfxWire.ChainMax + 1); }
            catch (ArgumentOutOfRangeException) { threw = true; }
            Check(threw, "a depth past the chain bound is refused");
            EnemyVfxWire.Record child = Play(9, "attack_left_vfx");
            child.flags = EnemyVfxWire.WithChainDepth(EnemyVfxWire.HasRootOffset, 1);
            child.positionX = 0.25f; child.positionY = -0.5f;
            byte[] childFrame = Frame(child);
            Check(childFrame != null && EnemyVfxWire.Valid(childFrame, Revision) && EnemyVfxWire.TryRead(childFrame, 0, out read)
                && EnemyVfxWire.ChainDepth(read.flags) == 1 && (read.flags & EnemyVfxWire.HasRootOffset) != 0
                && read.positionX == 0.25f && read.positionY == -0.5f, "child-chain play round-trips");

            EnemyVfxWire.Record nan = Play(1, "fire");
            nan.flags = EnemyVfxWire.HasVelocity; nan.velocityX = float.NaN;
            Check(!EnemyVfxWire.ValidRecord(nan) && Frame(nan) == null, "builder refuses an invalid record");
            EnemyVfxWire.Record stray = Play(1, "fire");
            stray.normalY = 1f;
            Check(!EnemyVfxWire.ValidRecord(stray) && Frame(stray) == null, "builder refuses an unflagged vector");

            Console.WriteLine("ENEMY_VFX_WIRE PASS checks=" + checks);
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
