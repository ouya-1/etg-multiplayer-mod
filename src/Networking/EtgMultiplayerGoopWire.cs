using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace EtgMultiplayer
{
    // R4 (plan 7.1-7.4): the goop wire contract in one Unity-free place, so the
    // product and the offline counterexample suite validate exactly the same
    // bytes.  Three defects of the pre-R4 code are repaired here, each with a
    // real counterexample in tests/R4LegacyGoopReference.cs:
    //   1. the generic "data.Length < 8" floor rejected the legitimate 6-byte
    //      MsgGoopRequest before its own case could run, so no client request
    //      ever reached the host and the G2-lite journal rebuild never ran;
    //   2. the Ops length contract was self-contradictory (it required both
    //      count == 0 and count > 0), so every real non-empty Ops datagram was
    //      rejected;
    //   3. one datagram carried a single definition key taken from
    //      ops[start], so a frame that mixed definitions was mislabelled.  Each
    //      op now carries its own definition index and the order is preserved.
    public static class GoopWire
    {
        public const byte MsgGoopOps = 0x48;            // host -> clients (floor)
        public const byte MsgGoopRequest = 0x49;        // floor: client request / host replay watermark
        public const byte MsgGoopDefinitions = 0x4C;    // host -> clients (floor)
        public const byte MsgGoopBaselineBegin = 0x4D;  // host -> clients (floor)
        public const byte MsgGoopChunk = 0x4E;          // host -> clients (floor)
        public const byte MsgGoopBaselineEnd = 0x4F;    // host -> clients (floor)
        public const byte MsgGoopBaselineApplied = 0x86; // client -> host (floor)

        public const byte OpCircle = 0;
        public const byte OpRing = 1;
        public const byte OpLine = 2;
        public const byte OpRect = 3;
        public const byte OpRemoveCircle = 4;
        // R4: the transformation entries are their own primitives.  A real run
        // showed creation propagating correctly while cells stayed un-ignited on
        // every client, because ignite/freeze/electrify never entered the five
        // capture primitives (plan 7.3: confirm their real entry points).
        public const byte OpIgniteCircle = 5;
        public const byte OpFreezeCircle = 6;
        public const byte OpElectrifyCircle = 7;
        public const byte OpIgniteLine = 8;
        public const byte OpFreezeLine = 9;
        public const byte OpElectrifyLine = 10;
        // #254: per-cell native entries.  The 44-byte record is reused verbatim: ax/ay carry the
        // native IntVector2 argument (integral floats, the m_goopedCells key for 11/12/13 and the
        // call's own cellPos for 14), bx carries the add fraction on kind 11 only.  These kinds have
        // no shape family, so their validation is its own branch (see ValidateOps) and every one of
        // them travels with the eternal remainder sentinel (they describe an event, not terrain).
        public const byte OpAddCell = 11;
        public const byte OpRemoveCell = 12;
        public const byte OpIgniteCell = 13;
        public const byte OpForceClearCell = 14;
        public const byte OpKindMax = OpForceClearCell;

        // ---- op source causality --------------------------------------------
        // `cause` is the native `sourceID` (not an owner).  The record's form byte at offset 43
        // says how to read it: CauseFormLegacy (0x00) = pre-fix sender, reads as
        // SourceCauseNone; CauseFormExact (0xA5) = the host's own int32; CauseFormSplashBit
        // OR-ed in = the host suppressed this op's splash.  Any other format reads as legacy,
        // never as exact, and is never a rejection.
        // Contract, DLL gate evidence and the proof that offset 43 was free:
        // docs/current/issue9-dsh-goop-review-20261013.md.
        public const int SourceCauseNone = -1;
        public const byte CauseFormLegacy = 0;
        public const byte CauseFormExact = 0xA5;
        public const byte CauseFormSplashBit = 0x40;
        public const byte CauseFormFriendlyBit = 0x10;
        public const int OpCauseFormOffset = 43;
        // Native sentinel for `sourceFrameCount`: frames are process-local, so a replay must let
        // the receiver stamp its own Time.frameCount instead of moving the host's number.
        public const int SourceFrameCountCurrent = -1;

        // Native token -> cause word: two's complement, so all of int32 round-trips.
        public static uint EncodeSourceCause(int sourceCause)
        {
            return unchecked((uint)sourceCause);
        }

        // The form byte and the facts it carries, resolved once at decode.
        public static bool CauseFormIsExact(byte form)
        {
            return (form & ~(CauseFormSplashBit | CauseFormFriendlyBit)) == CauseFormExact;
        }

        public static uint DecodeSourceCauseWord(byte[] data, int at)
        {
            if (!CauseFormIsExact(data[at + OpCauseFormOffset])) return EncodeSourceCause(SourceCauseNone);
            return ReadUInt32(data, at + 18);
        }

        // Only an exact form may carry the bit; legacy and unknown senders read as false.
        public static bool DecodeSuppressSplashes(byte[] data, int at)
        {
            byte form = data[at + OpCauseFormOffset];
            return CauseFormIsExact(form) && (form & CauseFormSplashBit) != 0;
        }

        public static bool DecodeFriendlySource(byte[] data, int at)
        {
            byte form = data[at + OpCauseFormOffset];
            return CauseFormIsExact(form) && (form & CauseFormFriendlyBit) != 0;
        }

        // Ops header: magic(4) type(1) revision(1) sequence(4) count(1) flags(1)
        //             hostTick(4)
        public const int OpsHeaderSize = 16;
        public const int OpsCountOffset = 10;
        public const int OpsFlagsOffset = 11;
        // Op record: opId(8) tick(4) remainingTicks(4) defIndex(2) cause(4)
        //            kind(1) ax(4) ay(4) bx(4) by(4) cx(4)
        public const int OpRecordSize = 44;
        public const int MaxOpsPerMessage = 14;

        // Request: magic(4) type(1) revision(1) floor(2) cut(4) want(1) reserved(1)
        public const int RequestSize = 14;

        // Compatibility 410: one native call, one sequence, up to 56 XY pairs.
        // The 14-byte repair/watermark reader never accepts this subtype.
        public const int GunHeader = 26, GunMaxPoints = 56;
        public const byte GunLine = 1, GunBeam = 2, GunCollision = 3, GunIgnite = 4;

        public static byte[] GunRequest(ushort floor, uint binding, byte slot, uint sequence,
            ushort gun, byte module, ushort synergy, byte phase, int count, byte revision)
        {
            if (count < 1 || count > GunMaxPoints) throw new ArgumentOutOfRangeException("count");
            byte[] data = new byte[GunHeader + 8 * count];
            WriteMagic(data);
            data[4] = MsgGoopRequest; data[5] = revision;
            WriteUInt16(data, 6, floor); WriteUInt32(data, 8, binding);
            data[12] = 0x80; data[13] = phase; data[14] = slot; data[15] = (byte)count;
            WriteUInt32(data, 16, sequence); WriteUInt16(data, 20, gun);
            data[22] = module; WriteUInt16(data, 23, synergy);
            return data;
        }

        public static bool GunRequestValid(byte[] d, int p, int n, byte revision)
        {
            if (d == null || p < 0 || n < GunHeader || p > d.Length - n
                || ReadUInt32(d, p) != 0x4D475445u || d[p+4] != MsgGoopRequest || d[p+5] != revision
                || ReadUInt16(d,p+6) == 0 || ReadUInt32(d,p+8) == 0 || d[p+12] != 0x80
                || d[p+14] < 1 || d[p+14] > 3 || ReadUInt32(d,p+16) == 0
                || ReadUInt16(d,p+20) == 0 || d[p+22] >= 16 || d[p+25] != 0) return false;
            int count = d[p+15], phase = d[p+13];
            if (phase < GunLine || phase > GunIgnite || count < 1 || count > GunMaxPoints
                || n != GunHeader + count * 8 || (phase != GunBeam && count != (phase == GunCollision ? 1 : 2)))
                return false;
            for (int i = GunHeader; i < n; i += 4)
                if (!(Math.Abs(ReadSingle(d, p+i)) <= 100000f)) return false;
            return true;
        }

        // Definitions: magic(4) type(1) revision(1) count(2) then entries of
        // index(2) nameHash(4) contentHash(8) nameLen(1) name(nameLen)
        public const int DefinitionsHeaderSize = 8;
        public const int DefinitionEntryFixed = 15;
        public const int MaxDefinitions = 64;
        public const int MaxDefinitionName = 64;

        // BaselineBegin: magic(4) type(1) revision(1) baselineId(4) hostTick(4)
        //                chunkCount(2) definitionHash(8) totalDecodedCells(4)
        public const int BaselineBeginSize = 36;

        // Chunk: magic(4) type(1) revision(1) baselineId(4) partIndex(2)
        //        partCount(2) chunkX(4) chunkY(4) revision(4) roomId(4)
        //        cellCount(2) payloadLength(2) payload(payloadLength) hash(4)
        public const int ChunkHeaderSize = 34;
        public const int ChunkHashSize = 4;

        // BaselineEnd: magic(4) type(1) revision(1) baselineId(4) aggregateHash(4)
        public const int BaselineEndSize = 14;
        // BaselineApplied: magic(4) type(1) revision(1) baselineId(4) floor(2)
        //                  cells(4) aggregateHash(4)
        // cells >= 0 reports an installed baseline; cells == BaselineRefusedCells (-1) reports
        // an explicit install refusal so the host can release the peer's unconfirmed transfer slot
        // without advancing coverage or counting the snapshot as applied.
        public const int BaselineAppliedSize = 20;
        public const int BaselineRefusedCells = -1;

        public const int CellRecordSize = 26;
        public const int MaxChunkParts = 64;
        public const int MaxDecodedCellsPerChunk = 4096;
        public const int TicksPerSecond = 50;
        // The native grid is GOOP_GRID_SIZE = 0.25, so one 16x16 cell chunk is
        // 4x4 world units (plan 7.4; this is NOT the native mesh CHUNK_SIZE=5).
        public const int ChunkCells = 16;
        public const uint EternalRemainingTicks = 0xFFFFFFFFu;
        // 0 means "the terrain this op would create is already gone on the host",
        // which is how an expired replay is refused instead of re-created.
        public const uint MissingRemainingTicks = 0u;
        public const uint BaselineNoId = 0u;

        public const byte OpsFlagReplay = 1;
        public const byte RequestWantReplay = 1;
        public const byte RequestWantBaseline = 2;
        // A client whose table is empty (lost at floor start, or it loaded the
        // floor after the host sent it) cannot resolve a single op, so the repair
        // must be able to ask for the negotiated table itself.
        public const byte RequestWantDefinitions = 4;


        // ---- primitives ----------------------------------------------------

        public static bool HasMagic(byte[] data)
        {
            return data != null && data.Length >= 4
                && data[0] == 69 && data[1] == 84 && data[2] == 71 && data[3] == 77;
        }

        public static void WriteMagic(byte[] target)
        {
            target[0] = 69; target[1] = 84; target[2] = 71; target[3] = 77;
        }

        public static uint Fnv1a(byte[] bytes, int offset, int length)
        {
            uint hash = 2166136261u;
            for (int i = 0; i < length; i++)
            {
                hash ^= bytes[offset + i];
                hash *= 16777619u;
            }
            return hash == 0u ? 1u : hash;
        }

        [ThreadStatic] private static byte[] definitionNameBytes;

        public static uint StableStringHash(string value)
        {
            if (string.IsNullOrEmpty(value)) return 1u;
            if (value.Length > MaxDefinitionName)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(value);
                return Fnv1a(bytes, 0, bytes.Length);
            }
            // The host already owns the name bytes. Reuse the encoding buffer for its hash.
            byte[] buffer = definitionNameBytes;
            if (buffer == null) buffer = definitionNameBytes = new byte[Encoding.UTF8.GetMaxByteCount(MaxDefinitionName)];
            int count = Encoding.UTF8.GetBytes(value, 0, value.Length, buffer, 0);
            return Fnv1a(buffer, 0, count);
        }

        // A definition's identity is (asset name hash, content fingerprint): a
        // truncated name alone can never be the whole identity (plan 7.3).
        public static ulong DefinitionId(string name, ulong contentFingerprint)
        {
            return ((ulong)StableStringHash(name) << 32) ^ (contentFingerprint & 0xFFFFFFFFu);
        }

        // Geometry families: a circle-like op carries its radius in bx, a
        // line-like op in cx (with p1 in a and p2 in b).  Keeping this in one
        // place is what lets a client decode an op by kind without a second
        // table drifting out of sync.
        public static bool IsCircleKind(byte kind)
        {
            return kind == OpCircle || kind == OpRemoveCircle || kind == OpIgniteCircle
                || kind == OpFreezeCircle || kind == OpElectrifyCircle;
        }

        public static bool IsLineKind(byte kind)
        {
            return kind == OpLine || kind == OpIgniteLine || kind == OpFreezeLine
                || kind == OpElectrifyLine;
        }

        public const float MaxWorldCoordinate = 4096f;
        // Native DeadlyDeadlyGoopManager uses GOOP_GRID_SIZE = 0.25f (4 sub-cells per world unit),
        // so sub-cell keys for AddCell/RemoveCell/IgniteCell span +/- (4096 * 4) = +/- 16384.
        // ForceClearGoopsInCell takes whole-tile cellPos (1.0 world unit) and stays within +/- 4096.
        public const float MaxGoopSubCellCoordinate = MaxWorldCoordinate * 4f;

        // A per-cell op has no shape family: its record carries a native IntVector2 argument in
        // ax/ay (integral).  Kinds 11/12/13 carry 0.25-unit m_goopedCells keys (+/- 16384);
        // kind 14 (ForceClearGoopsInCell) carries a 1.0-unit tile cellPos (+/- 4096).  Kind 11
        // also carries its radiusFraction in bx (the AddGoopPoints bitmap fraction, 0..1);
        // 12/13/14 keep bx/by/cx zeroed.  This is checked before the shape branches, never through them.
        public static bool IsCellKind(byte kind)
        {
            return kind == OpAddCell || kind == OpRemoveCell || kind == OpIgniteCell
                || kind == OpForceClearCell;
        }

        public static bool IsSubCellKind(byte kind)
        {
            return kind == OpAddCell || kind == OpRemoveCell || kind == OpIgniteCell;
        }

        public static bool CellCoordinateInRange(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            if (value != (float)Math.Round((double)value)) return false;
            return Math.Abs(value) <= MaxWorldCoordinate;
        }

        public static bool SubCellCoordinateInRange(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            if (value != (float)Math.Round((double)value)) return false;
            return Math.Abs(value) <= MaxGoopSubCellCoordinate;
        }

        public static bool CellCoordinateInRangeForKind(byte kind, float value)
        {
            return IsSubCellKind(kind) ? SubCellCoordinateInRange(value) : CellCoordinateInRange(value);
        }

        public static bool IsBaselineRefusedCells(int cells)
        {
            return cells == BaselineRefusedCells;
        }

        public static bool RadiusInRange(float radius)
        {
            return !float.IsNaN(radius) && !float.IsInfinity(radius) && radius > 0f && radius <= 64f;
        }

        public static bool NonNegativeRadiusInRange(float radius)
        {
            return !float.IsNaN(radius) && !float.IsInfinity(radius) && radius >= 0f && radius <= 64f;
        }

        public static bool PointInRange(float x, float y)
        {
            return !float.IsNaN(x) && !float.IsInfinity(x) && !float.IsNaN(y) && !float.IsInfinity(y)
                && Math.Abs(x) <= MaxWorldCoordinate && Math.Abs(y) <= MaxWorldCoordinate;
        }

        public static bool RectInRange(float minX, float minY, float maxX, float maxY)
        {
            if (!PointInRange(minX, minY) || !PointInRange(maxX, maxY)) return false;
            // A rectangle is a real area, not a line or an inverted box.
            return maxX > minX && maxY > minY;
        }

        private static bool IsFiniteFloat(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        public static bool IsGeometryValid(byte op, float ax, float ay, float bx, float by, float cx)
        {
            if (!IsFiniteFloat(ax) || !IsFiniteFloat(ay) || !IsFiniteFloat(bx)
                || !IsFiniteFloat(by) || !IsFiniteFloat(cx))
                return false;
            if (IsCellKind(op))
            {
                if (!CellCoordinateInRangeForKind(op, ax) || !CellCoordinateInRangeForKind(op, ay)) return false;
                if (op == OpAddCell)
                {
                    if (!(bx >= 0f && bx <= 1f)) return false;
                }
                else if (bx != 0f) return false;
                return by == 0f && cx == 0f;
            }
            if (IsCircleKind(op)) return RadiusInRange(bx);
            if (op == OpRing) return NonNegativeRadiusInRange(bx) && RadiusInRange(by) && by >= bx;
            if (IsLineKind(op)) return RadiusInRange(cx) && PointInRange(ax, ay) && PointInRange(bx, by);
            if (op == OpRect) return RectInRange(ax, ay, bx, by);
            return true;
        }

        // ---- shape gate ----------------------------------------------------
        // What IsCompletePacket needs: the datagram is well formed for its type.
        // Identity (baseline id, aggregate hash, definition table) is decided by
        // the handler, which owns the state to compare against.
        public static bool ValidateShape(byte[] data, byte revision)
        {
            if (data == null || data.Length < 5) return false;
            GoopWireError error;
            switch (data[4])
            {
                case MsgGoopOps:
                    return ValidateOps(data, revision, out error);
                case MsgGoopRequest:
                    return data.Length == RequestSize ? ValidateRequest(data, revision, out error)
                        : GunRequestValid(data, 0, data.Length, revision);
                case MsgGoopDefinitions:
                    return ValidateDefinitionsShape(data, 0, data.Length, revision);
                case MsgGoopBaselineBegin:
                    {
                        uint id, tick;
                        int chunks;
                        return ValidateBaselineBegin(data, revision, out id, out tick, out chunks, out error);
                    }
                case MsgGoopChunk:
                    return ValidateChunkShape(data, 0, data.Length, revision);
                case MsgGoopBaselineEnd:
                    if (data.Length != BaselineEndSize) return false;
                    return ValidateBaselineEnd(data, revision, ReadUInt32(data, 6), ReadUInt32(data, 10), out error);
                case MsgGoopBaselineApplied:
                    {
                        uint id, hash;
                        ushort floor;
                        int cells;
                        return ValidateBaselineApplied(data, revision, out id, out floor, out cells, out hash, out error);
                    }
            }
            return false;
        }

        // ---- cell records --------------------------------------------------

        private const byte CellExtraFlagHasPlayedFireOutro = 1;
        private const byte CellExtraFlagFriendlySource = 2;
        private const byte CellExtraFlagsKnown = CellExtraFlagHasPlayedFireOutro | CellExtraFlagFriendlySource;

        public static void EncodeCell(GoopCellRecord cell, byte[] target, int offset)
        {
            target[offset] = cell.definitionIndex;
            target[offset + 1] = cell.stateFlags;
            target[offset + 2] = cell.strength;
            WriteUInt16(target, offset + 3, cell.remainingLife);
            WriteUInt16(target, offset + 5, cell.fireTimer);
            WriteUInt16(target, offset + 7, cell.electrifiedTime);
            WriteUInt16(target, offset + 9, cell.freezeTimer);
            WriteInt32(target, offset + 11, cell.sourceId);
            WriteUInt32(target, offset + 15, cell.frameGooped);
            WriteUInt16(target, offset + 19, cell.selfIgnitionTimer);
            WriteSingle(target, offset + 21, cell.totalOnFireTime);
            byte extraFlags = 0;
            if (cell.hasPlayedFireOutro) extraFlags |= CellExtraFlagHasPlayedFireOutro;
            if (cell.friendlySource) extraFlags |= CellExtraFlagFriendlySource;
            target[offset + 25] = extraFlags;
        }

        public static GoopCellRecord DecodeCell(byte[] source, int offset)
        {
            GoopCellRecord cell = new GoopCellRecord();
            cell.definitionIndex = source[offset];
            cell.stateFlags = source[offset + 1];
            cell.strength = source[offset + 2];
            cell.remainingLife = ReadUInt16(source, offset + 3);
            cell.fireTimer = ReadUInt16(source, offset + 5);
            cell.electrifiedTime = ReadUInt16(source, offset + 7);
            cell.freezeTimer = ReadUInt16(source, offset + 9);
            cell.sourceId = ReadInt32(source, offset + 11);
            cell.frameGooped = ReadUInt32(source, offset + 15);
            cell.selfIgnitionTimer = ReadUInt16(source, offset + 19);
            cell.totalOnFireTime = ReadSingle(source, offset + 21);
            byte extraFlags = source[offset + 25];
            cell.hasPlayedFireOutro = (extraFlags & CellExtraFlagHasPlayedFireOutro) != 0;
            cell.friendlySource = (extraFlags & CellExtraFlagFriendlySource) != 0;
            return cell;
        }

        // Run-length encoding over whole cell records: [count u8][record].  A run
        // holds 1..255 identical records and count 0 is invalid, so a corrupt
        // stream can never decode into an unbounded number of cells.
        public static byte[] EncodeCellRun(GoopCellRecord cell, int count)
        {
            if (count <= 0 || count > 255) throw new ArgumentOutOfRangeException("count");
            byte[] run = new byte[1 + CellRecordSize];
            run[0] = (byte)count;
            EncodeCell(cell, run, 1);
            return run;
        }

        public static bool TryDecodeCells(byte[] source, int offset, int length, out List<GoopCellRecord> cells,
            out GoopWireError error)
        {
            cells = new List<GoopCellRecord>();
            int decoded, maxDefinition;
            return ScanCells(source, offset, length, cells, out decoded, out maxDefinition, out error);
        }

        private static bool ScanCells(byte[] source, int offset, int length, List<GoopCellRecord> cells,
            out int decoded, out int maxDefinition, out GoopWireError error)
        {
            decoded = 0;
            maxDefinition = -1;
            error = GoopWireError.None;
            if (source == null || offset < 0 || length < 0 || offset > source.Length - length)
            {
                error = GoopWireError.TooShort;
                return false;
            }
            int at = offset, end = offset + length;
            while (at < end)
            {
                if (at + 1 + CellRecordSize > end)
                {
                    error = GoopWireError.BadRle;
                    return false;
                }
                int count = source[at];
                if (count == 0)
                {
                    error = GoopWireError.BadRle;
                    return false;
                }
                GoopCellRecord cell = DecodeCell(source, at + 1);
                if (cell.stateFlags != (byte)(cell.stateFlags & GoopCellFlags.Known)
                    || source[at + 26] > CellExtraFlagsKnown || cell.totalOnFireTime < 0f)
                {
                    error = GoopWireError.BadCellState;
                    return false;
                }
                if (float.IsNaN(cell.totalOnFireTime) || float.IsInfinity(cell.totalOnFireTime))
                {
                    error = GoopWireError.NonFinite;
                    return false;
                }
                if (decoded + count > MaxDecodedCellsPerChunk)
                {
                    error = GoopWireError.DecodedCapExceeded;
                    return false;
                }
                decoded += count;
                if (cell.definitionIndex > maxDefinition) maxDefinition = cell.definitionIndex;
                if (cells != null)
                    for (int i = 0; i < count; i++) cells.Add(cell);
                at += 1 + CellRecordSize;
            }
            return true;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct FloatBits
        {
            [FieldOffset(0)] public float Value;
            [FieldOffset(0)] public uint Bits;
        }

        private static uint Fnv1aStep(uint hash, byte value)
        {
            hash ^= value;
            return hash * 16777619u;
        }

        private static uint Fnv1aStepUInt16(uint hash, ushort value)
        {
            hash = Fnv1aStep(hash, (byte)(value & 0xFF));
            return Fnv1aStep(hash, (byte)((value >> 8) & 0xFF));
        }

        private static uint Fnv1aStepUInt32(uint hash, uint value)
        {
            hash = Fnv1aStep(hash, (byte)(value & 0xFF));
            hash = Fnv1aStep(hash, (byte)((value >> 8) & 0xFF));
            hash = Fnv1aStep(hash, (byte)((value >> 16) & 0xFF));
            return Fnv1aStep(hash, (byte)((value >> 24) & 0xFF));
        }

        public static uint HashCells(List<GoopCellRecord> cells)
        {
            uint hash = 2166136261u;
            int count = cells == null ? 0 : cells.Count;
            for (int i = 0; i < count; i++)
            {
                GoopCellRecord cell = cells[i];
                hash = Fnv1aStep(hash, cell.definitionIndex);
                hash = Fnv1aStep(hash, cell.stateFlags);
                hash = Fnv1aStep(hash, cell.strength);
                hash = Fnv1aStepUInt16(hash, cell.remainingLife);
                hash = Fnv1aStepUInt16(hash, cell.fireTimer);
                hash = Fnv1aStepUInt16(hash, cell.electrifiedTime);
                hash = Fnv1aStepUInt16(hash, cell.freezeTimer);
                hash = Fnv1aStepUInt32(hash, unchecked((uint)cell.sourceId));
                hash = Fnv1aStepUInt32(hash, cell.frameGooped);
                hash = Fnv1aStepUInt16(hash, cell.selfIgnitionTimer);
                FloatBits fb = default(FloatBits);
                fb.Value = cell.totalOnFireTime;
                hash = Fnv1aStepUInt32(hash, fb.Bits);
                byte extraFlags = 0;
                if (cell.hasPlayedFireOutro) extraFlags |= CellExtraFlagHasPlayedFireOutro;
                if (cell.friendlySource) extraFlags |= CellExtraFlagFriendlySource;
                hash = Fnv1aStep(hash, extraFlags);
            }
            return hash == 0u ? 1u : hash;
        }

        // ---- live ops ------------------------------------------------------

        public static byte[] BuildOps(List<GoopOpWire> ops, uint sequence, uint hostTick, bool replay, byte revision)
        {
            return BuildOps(ops, sequence, hostTick, replay, revision, null);
        }

        internal static byte[] BuildOps(List<GoopOpWire> ops, uint sequence, uint hostTick, bool replay,
            byte revision, byte[][] liveBuffers)
        {
            if (ops == null || ops.Count == 0 || ops.Count > MaxOpsPerMessage)
                throw new ArgumentOutOfRangeException("ops");
            byte[] packet = liveBuffers == null ? null : liveBuffers[ops.Count];
            if (packet == null)
            {
                packet = new byte[OpsHeaderSize + ops.Count * OpRecordSize];
                if (liveBuffers != null) liveBuffers[ops.Count] = packet;
            }
            WriteMagic(packet);
            packet[4] = MsgGoopOps;
            packet[5] = revision;
            WriteUInt32(packet, 6, sequence);
            packet[OpsCountOffset] = (byte)ops.Count;
            packet[OpsFlagsOffset] = replay ? OpsFlagReplay : (byte)0;
            WriteUInt32(packet, 12, hostTick);
            int at = OpsHeaderSize;
            for (int i = 0; i < ops.Count; i++)
            {
                GoopOpWire op = ops[i];
                WriteUInt64(packet, at, op.opId);
                WriteUInt32(packet, at + 8, op.tick);
                WriteUInt32(packet, at + 12, op.remainingTicks);
                WriteUInt16(packet, at + 16, op.definitionIndex);
                WriteUInt32(packet, at + 18, op.sourceCauseId);
                byte causeForm = CauseFormExact;
                if (op.suppressSplashes) causeForm |= CauseFormSplashBit;
                if (op.friendlySource) causeForm |= CauseFormFriendlyBit;
                packet[at + OpCauseFormOffset] = causeForm;
                packet[at + 22] = op.kind;
                WriteSingle(packet, at + 23, op.ax);
                WriteSingle(packet, at + 27, op.ay);
                WriteSingle(packet, at + 31, op.bx);
                WriteSingle(packet, at + 35, op.by);
                WriteSingle(packet, at + 39, op.cx);
                at += OpRecordSize;
            }
            return packet;
        }

        public static bool ValidateOps(byte[] data, byte expectedRevision, out GoopWireError error)
        {
            return ValidateOps(data, expectedRevision, null, out error);
        }

        // A settle band: op ids the host can no longer replay (its journal evicted them) whose
        // terrain the snapshot sent in the same answer does carry.  The records keep the ordinary op
        // layout and carry the missing-remaining-ticks sentinel, which the receiver answers with
        // SettleGoopOp - exactly the answer an expired journal replay already produces - so the
        // receiver's covered prefix can move past ids no replay could ever deliver.  Built as a
        // replay datagram: only the replay flag opens the sentinel to the validator.  The definition
        // index is 0 because the sentinel settles before any definition is resolved, and the radius
        // field is a valid circle radius so the record passes the shape checks on both sides.
        public static byte[] BuildSettleMarkers(ulong firstId, int count, uint sequence, uint hostTick,
            byte revision)
        {
            if (count <= 0 || count > MaxOpsPerMessage)
                throw new ArgumentOutOfRangeException("count");
            byte[] packet = new byte[OpsHeaderSize + count * OpRecordSize];
            WriteMagic(packet);
            packet[4] = MsgGoopOps;
            packet[5] = revision;
            WriteUInt32(packet, 6, sequence);
            packet[OpsCountOffset] = (byte)count;
            packet[OpsFlagsOffset] = OpsFlagReplay;
            WriteUInt32(packet, 12, hostTick);
            int at = OpsHeaderSize;
            for (int i = 0; i < count; i++)
            {
                WriteUInt64(packet, at, firstId + (ulong)i);
                WriteUInt32(packet, at + 8, hostTick);
                WriteUInt32(packet, at + 12, MissingRemainingTicks);
                WriteUInt16(packet, at + 16, 0);
                // A settle marker says so: native no-known-cause, read the same either way.
                WriteUInt32(packet, at + 18, EncodeSourceCause(SourceCauseNone));
                packet[at + OpCauseFormOffset] = CauseFormExact;
                packet[at + 22] = OpCircle;
                WriteSingle(packet, at + 23, 0f);
                WriteSingle(packet, at + 27, 0f);
                WriteSingle(packet, at + 31, 1f);
                WriteSingle(packet, at + 35, 0f);
                WriteSingle(packet, at + 39, 0f);
                at += OpRecordSize;
            }
            return packet;
        }

        // definitionCount > 0 also checks every op's definition index: an op may
        // not point outside the negotiated table (plan 7.3, R4-G06).
        public static bool ValidateOps(byte[] data, byte expectedRevision, int? definitionCount,
            out GoopWireError error)
        {
            return ValidateOpsRange(data, 0, data == null ? 0 : data.Length, expectedRevision, definitionCount, out error);
        }

        internal static bool ValidateOpsRange(byte[] data, int start, int packetLength, byte expectedRevision, int? definitionCount,
            out GoopWireError error)
        {
            byte failedKind;
            ulong failedOpId;
            float failedAx, failedAy;
            return ValidateOpsRange(data, start, packetLength, expectedRevision, definitionCount,
                out error, out failedKind, out failedOpId, out failedAx, out failedAy);
        }

        internal static bool ValidateOpsRange(byte[] data, int start, int packetLength, byte expectedRevision, int? definitionCount,
            out GoopWireError error, out byte failedKind, out ulong failedOpId, out float failedAx, out float failedAy)
        {
            return ReadOpsRange(data, start, packetLength, expectedRevision, definitionCount, null,
                out error, out failedKind, out failedOpId, out failedAx, out failedAy);
        }

        private static bool ReadOpsRange(byte[] data, int start, int packetLength, byte expectedRevision,
            int? definitionCount, List<GoopOpWire> ops, out GoopWireError error, out byte failedKind,
            out ulong failedOpId, out float failedAx, out float failedAy)
        {
            error = GoopWireError.None;
            failedKind = 0;
            failedOpId = 0UL;
            failedAx = 0f;
            failedAy = 0f;
            if (data == null || packetLength < OpsHeaderSize) { error = GoopWireError.TooShort; return false; }
            if (ReadUInt32(data, start) != 0x4D475445u) { error = GoopWireError.BadMagic; return false; }
            if (data[start + 4] != MsgGoopOps) { error = GoopWireError.BadType; return false; }
            if (data[start + 5] != expectedRevision) { error = GoopWireError.BadRevision; return false; }
            int count = data[start + OpsCountOffset];
            if (count == 0) { error = GoopWireError.ZeroCount; return false; }
            if (count > MaxOpsPerMessage) { error = GoopWireError.TooManyOps; return false; }
            if (packetLength != OpsHeaderSize + count * OpRecordSize)
            {
                error = GoopWireError.TrailingBytes;
                return false;
            }
            if (data[start + OpsFlagsOffset] != 0 && data[start + OpsFlagsOffset] != OpsFlagReplay)
            {
                error = GoopWireError.ReservedNotZero;
                return false;
            }
            for (int i = 0, at = OpsHeaderSize; i < count; i++, at += OpRecordSize)
            {
                byte kind = data[start + at + 22];
                if (kind > OpKindMax)
                {
                    error = GoopWireError.BadOpKind;
                    failedKind = kind; failedOpId = ReadUInt64(data, start + at);
                    failedAx = ReadSingle(data, start + at + 23); failedAy = ReadSingle(data, start + at + 27);
                    return false;
                }
                if (definitionCount.HasValue && ReadUInt16(data, start + at + 16) >= definitionCount.Value)
                {
                    error = GoopWireError.UnknownDefinition;
                    failedKind = kind; failedOpId = ReadUInt64(data, start + at);
                    failedAx = ReadSingle(data, start + at + 23); failedAy = ReadSingle(data, start + at + 27);
                    return false;
                }
                // A *live* op must carry a real remainder, but a *replayed* record is allowed to
                // carry the missing-remaining-ticks sentinel: that is how a settled id travels
                // (the host has no terrain left for it, or the journal has evicted it and the
                // snapshot in the same answer carries its cells).  Rejecting it made the whole
                // datagram invalid - and the receiver's own sentinel branch in ApplyGoopOp
                // unreachable - so a single settled id inside a replay discarded up to 14 ops.
                uint remaining = ReadUInt32(data, start + at + 12);
                if (remaining == 0u && data[start + OpsFlagsOffset] != OpsFlagReplay)
                {
                    error = GoopWireError.ZeroRemainingTicks;
                    failedKind = kind; failedOpId = ReadUInt64(data, start + at);
                    failedAx = ReadSingle(data, start + at + 23); failedAy = ReadSingle(data, start + at + 27);
                    return false;
                }
                float ax = ReadSingle(data, start + at + 23);
                float ay = ReadSingle(data, start + at + 27);
                float bx = ReadSingle(data, start + at + 31);
                float by = ReadSingle(data, start + at + 35);
                float cx = ReadSingle(data, start + at + 39);
                if (!IsFiniteFloat(ax) || !IsFiniteFloat(ay) || !IsFiniteFloat(bx)
                    || !IsFiniteFloat(by) || !IsFiniteFloat(cx))
                {
                    error = GoopWireError.NonFinite;
                    failedKind = kind; failedOpId = ReadUInt64(data, start + at);
                    failedAx = ax; failedAy = ay;
                    return false;
                }
                if (IsCellKind(kind))
                {
                    // Sub-cell ops (AddCell/RemoveCell/IgniteCell) use 0.25-unit keys (+/- 16384);
                    // ForceClearCell uses 1.0-unit tile coordinates (+/- 4096).
                    if (!CellCoordinateInRangeForKind(kind, ax)
                        || !CellCoordinateInRangeForKind(kind, ay))
                    {
                        error = GoopWireError.AreaOutOfRange;
                        failedKind = kind; failedOpId = ReadUInt64(data, start + at);
                        failedAx = ax; failedAy = ay;
                        return false;
                    }
                    if (kind == OpAddCell)
                    {
                        if (!(bx >= 0f && bx <= 1f))
                        {
                            error = GoopWireError.RadiusOutOfRange;
                            failedKind = kind; failedOpId = ReadUInt64(data, start + at);
                            failedAx = ax; failedAy = ay;
                            return false;
                        }
                    }
                    else if (bx != 0f)
                    {
                        error = GoopWireError.RadiusOutOfRange;
                        failedKind = kind; failedOpId = ReadUInt64(data, start + at);
                        failedAx = ax; failedAy = ay;
                        return false;
                    }
                    if (by != 0f || cx != 0f)
                    {
                        error = GoopWireError.AreaOutOfRange;
                        failedKind = kind; failedOpId = ReadUInt64(data, start + at);
                        failedAx = ax; failedAy = ay;
                        return false;
                    }
                }
                else if (IsCircleKind(kind))
                {
                    if (!RadiusInRange(bx))
                    {
                        error = GoopWireError.RadiusOutOfRange;
                        failedKind = kind; failedOpId = ReadUInt64(data, start + at);
                        failedAx = ax; failedAy = ay;
                        return false;
                    }
                }
                else if (kind == OpRing)
                {
                    if (!NonNegativeRadiusInRange(bx) || !RadiusInRange(by) || by < bx)
                    {
                        error = GoopWireError.RadiusOutOfRange;
                        failedKind = kind; failedOpId = ReadUInt64(data, start + at);
                        failedAx = ax; failedAy = ay;
                        return false;
                    }
                }
                else if (IsLineKind(kind))
                {
                    if (!RadiusInRange(cx))
                    {
                        error = GoopWireError.RadiusOutOfRange;
                        failedKind = kind; failedOpId = ReadUInt64(data, start + at);
                        failedAx = ax; failedAy = ay;
                        return false;
                    }
                    if (!PointInRange(ax, ay) || !PointInRange(bx, by))
                    {
                        error = GoopWireError.AreaOutOfRange;
                        failedKind = kind; failedOpId = ReadUInt64(data, start + at);
                        failedAx = ax; failedAy = ay;
                        return false;
                    }
                }
                else if (kind == OpRect)
                {
                    if (!RectInRange(ax, ay, bx, by))
                    {
                        error = GoopWireError.AreaOutOfRange;
                        failedKind = kind; failedOpId = ReadUInt64(data, start + at);
                        failedAx = ax; failedAy = ay;
                        return false;
                    }
                }

                // A shape-only scan stops here. The receiving handler can keep these decoded
                // coordinates instead of traversing every 44-byte record a second time.
                if (ops == null) continue;
                int record = start + at;
                byte form = data[record + OpCauseFormOffset];
                bool exact = CauseFormIsExact(form);
                GoopOpWire op = new GoopOpWire();
                op.opId = ReadUInt64(data, record);
                op.tick = ReadUInt32(data, record + 8);
                op.remainingTicks = remaining;
                op.definitionIndex = ReadUInt16(data, record + 16);
                op.sourceCauseId = exact ? ReadUInt32(data, record + 18) : EncodeSourceCause(SourceCauseNone);
                op.suppressSplashes = exact && (form & CauseFormSplashBit) != 0;
                op.friendlySource = exact && (form & CauseFormFriendlyBit) != 0;
                op.causeFormUnknown = form != CauseFormLegacy && !exact;
                op.kind = kind;
                op.ax = ax; op.ay = ay; op.bx = bx; op.by = by; op.cx = cx;
                ops.Add(op);
            }
            return true;
        }

        public static bool TryReadOps(byte[] data, byte expectedRevision, int? definitionCount,
            out uint sequence, out List<GoopOpWire> ops, out GoopWireError error)
        {
            ops = new List<GoopOpWire>();
            return TryReadOpsInto(data, expectedRevision, definitionCount, ops, out sequence, out error);
        }

        public static bool TryReadOpsInto(byte[] data, byte expectedRevision, int? definitionCount,
            List<GoopOpWire> ops, out uint sequence, out GoopWireError error)
        {
            sequence = 0u;
            ops.Clear();
            byte failedKind;
            ulong failedOpId;
            float failedAx, failedAy;
            if (!ReadOpsRange(data, 0, data == null ? 0 : data.Length, expectedRevision, definitionCount, ops,
                    out error, out failedKind, out failedOpId, out failedAx, out failedAy))
            {
                ops.Clear(); // Never expose a valid prefix of a rejected batch.
                return false;
            }
            sequence = ReadUInt32(data, 6);
            return true;
        }

        // ---- request -------------------------------------------------------

        public static byte[] BuildBaselineApplied(uint baselineId, ushort floor, int cells, uint aggregateHash,
            byte revision)
        {
            return WriteBaselineApplied(new byte[BaselineAppliedSize], baselineId, floor, cells, aggregateHash, revision);
        }

        internal static byte[] WriteBaselineApplied(byte[] packet, uint baselineId, ushort floor, int cells,
            uint aggregateHash, byte revision)
        {
            WriteMagic(packet);
            packet[4] = MsgGoopBaselineApplied;
            packet[5] = revision;
            WriteUInt32(packet, 6, baselineId);
            WriteUInt16(packet, 10, floor);
            WriteInt32(packet, 12, cells);
            WriteUInt32(packet, 16, aggregateHash);
            return packet;
        }

        public static byte[] BuildBaselineRefused(uint baselineId, ushort floor, uint aggregateHash, byte revision)
        {
            return BuildBaselineApplied(baselineId, floor, BaselineRefusedCells, aggregateHash, revision);
        }

        public static bool ValidateBaselineApplied(byte[] data, byte expectedRevision, out uint baselineId,
            out ushort floor, out int cells, out uint aggregateHash, out GoopWireError error)
        {
            return ValidateBaselineAppliedRange(data, 0, data == null ? 0 : data.Length, expectedRevision,
                out baselineId, out floor, out cells, out aggregateHash, out error);
        }

        internal static bool ValidateBaselineAppliedRange(byte[] data, int offset, int length, byte expectedRevision,
            out uint baselineId, out ushort floor, out int cells, out uint aggregateHash, out GoopWireError error)
        {
            baselineId = 0; floor = 0; cells = 0; aggregateHash = 0;
            error = GoopWireError.None;
            if (length != BaselineAppliedSize) { error = GoopWireError.TooShort; return false; }
            if (ReadUInt32(data, offset) != 0x4D475445u) { error = GoopWireError.BadMagic; return false; }
            if (data[offset + 4] != MsgGoopBaselineApplied) { error = GoopWireError.BadType; return false; }
            if (data[offset + 5] != expectedRevision) { error = GoopWireError.BadRevision; return false; }
            baselineId = ReadUInt32(data, offset + 6);
            floor = ReadUInt16(data, offset + 10);
            cells = ReadInt32(data, offset + 12);
            aggregateHash = ReadUInt32(data, offset + 16);
            if (baselineId == 0 || floor == 0 || cells < BaselineRefusedCells) { error = GoopWireError.BadRequest; return false; }
            return true;
        }

        public static byte[] BuildRequest(ushort floor, uint cut, byte want, byte revision)
        {
            byte[] packet = new byte[RequestSize];
            WriteMagic(packet);
            packet[4] = MsgGoopRequest;
            packet[5] = revision;
            WriteUInt16(packet, 6, floor);
            WriteUInt32(packet, 8, cut);
            packet[12] = want;
            packet[13] = 0;
            return packet;
        }

        public static bool ValidateRequest(byte[] data, byte expectedRevision, out GoopWireError error)
        {
            return ValidateRequestRange(data, 0, data == null ? 0 : data.Length, expectedRevision, out error);
        }

        internal static bool ValidateRequestRange(byte[] data, int start, int packetLength, byte expectedRevision, out GoopWireError error)
        {
            error = GoopWireError.None;
            if (data == null || packetLength != RequestSize) { error = GoopWireError.BadRequest; return false; }
            if (ReadUInt32(data, start) != 0x4D475445u) { error = GoopWireError.BadMagic; return false; }
            if (data[start + 4] != MsgGoopRequest) { error = GoopWireError.BadType; return false; }
            if (data[start + 5] != expectedRevision) { error = GoopWireError.BadRevision; return false; }
            if (ReadUInt16(data, start + 6) == 0) { error = GoopWireError.BadRequest; return false; }
            if (data[start + 13] != 0) { error = GoopWireError.ReservedNotZero; return false; }
            byte want = data[start + 12];
            if (want == 0
                || (want & ~(RequestWantReplay | RequestWantBaseline | RequestWantDefinitions)) != 0)
            {
                error = GoopWireError.BadRequest;
                return false;
            }
            return true;
        }

        public static bool TryReadRequest(byte[] data, byte expectedRevision, out ushort floor, out uint cut,
            out byte want, out GoopWireError error)
        {
            floor = 0; cut = 0u; want = 0;
            if (!ValidateRequest(data, expectedRevision, out error)) return false;
            floor = ReadUInt16(data, 6);
            cut = ReadUInt32(data, 8);
            want = data[12];
            return true;
        }

        // ---- definition table ----------------------------------------------

        public static byte[] BuildDefinitions(List<GoopDefinitionWire> definitions, byte revision)
        {
            if (definitions == null || definitions.Count == 0 || definitions.Count > MaxDefinitions)
                throw new ArgumentOutOfRangeException("definitions");
            int size = DefinitionsHeaderSize;
            for (int i = 0; i < definitions.Count; i++)
                size += DefinitionEntryFixed + definitions[i].nameBytes.Length;
            byte[] packet = new byte[size];
            WriteMagic(packet);
            packet[4] = MsgGoopDefinitions;
            packet[5] = revision;
            WriteUInt16(packet, 6, (ushort)definitions.Count);
            int at = DefinitionsHeaderSize;
            for (int i = 0; i < definitions.Count; i++)
            {
                GoopDefinitionWire definition = definitions[i];
                WriteUInt16(packet, at, definition.index);
                WriteUInt32(packet, at + 2, definition.nameHash);
                WriteUInt64(packet, at + 6, definition.contentHash);
                packet[at + 14] = (byte)definition.nameBytes.Length;
                Array.Copy(definition.nameBytes, 0, packet, at + 15, definition.nameBytes.Length);
                at += DefinitionEntryFixed + definition.nameBytes.Length;
            }
            return packet;
        }

        public static bool ValidateDefinitions(byte[] data, byte expectedRevision,
            out List<GoopDefinitionWire> definitions, out GoopWireError error)
        {
            definitions = new List<GoopDefinitionWire>();
            if (ReadDefinitions(data, 0, data == null ? 0 : data.Length, expectedRevision, definitions, out error))
                return true;
            definitions.Clear();
            return false;
        }

        [ThreadStatic] private static DefinitionShapeScratch definitionShapeScratch;

        private sealed class DefinitionShapeScratch
        {
            internal readonly int stride = Encoding.UTF8.GetMaxCharCount(MaxDefinitionName);
            internal readonly char[] names;
            internal readonly byte[] normalized;
            internal readonly Decoder decoder = Encoding.UTF8.GetDecoder();
            internal readonly int[] nameLengths = new int[MaxDefinitions];
            internal readonly int[] heads = new int[MaxDefinitions * 2];
            internal readonly int[] next = new int[MaxDefinitions];
            internal readonly ulong[] fingerprints = new ulong[MaxDefinitions];

            internal DefinitionShapeScratch()
            {
                names = new char[stride * MaxDefinitions];
                normalized = new byte[Encoding.UTF8.GetMaxByteCount(stride)];
            }
        }

        internal static bool ValidateDefinitionsShape(byte[] data, int offset, int length, byte revision)
        {
            GoopWireError error;
            return ReadDefinitions(data, offset, length, revision, null, out error);
        }

        private static bool ReadDefinitions(byte[] data, int offset, int length, byte revision,
            List<GoopDefinitionWire> definitions, out GoopWireError error)
        {
            error = GoopWireError.None;
            if (data == null || length < DefinitionsHeaderSize) { error = GoopWireError.TooShort; return false; }
            if (ReadUInt32(data, offset) != 0x4D475445u) { error = GoopWireError.BadMagic; return false; }
            if (data[offset + 4] != MsgGoopDefinitions) { error = GoopWireError.BadType; return false; }
            if (data[offset + 5] != revision) { error = GoopWireError.BadRevision; return false; }
            int count = ReadUInt16(data, offset + 6);
            if (count == 0 || count > MaxDefinitions) { error = GoopWireError.BadDefinitionCount; return false; }
            DefinitionShapeScratch scratch = definitionShapeScratch;
            if (scratch == null) scratch = definitionShapeScratch = new DefinitionShapeScratch();
            Array.Clear(scratch.heads, 0, scratch.heads.Length);
            if (definitions != null) definitions.Capacity = count;
            int at = offset + DefinitionsHeaderSize, end = offset + length;
            for (int entry = 0; entry < count; entry++)
            {
                if (at > end - DefinitionEntryFixed) { error = GoopWireError.TooShort; return false; }
                // The host appends slots in order; HandleGoopDefinitions binds entry i to slot i.
                if (ReadUInt16(data, at) != entry) { error = GoopWireError.BadDefinitionIndex; return false; }
                int bytes = data[at + 14];
                if (bytes == 0 || bytes > MaxDefinitionName) { error = GoopWireError.BadDefinitionName; return false; }
                int nameOffset = at + DefinitionEntryFixed;
                if (nameOffset > end - bytes) { error = GoopWireError.TooShort; return false; }
                ulong fingerprint = ReadUInt64(data, at + 6);
                int nameChars = entry * scratch.stride;
                int chars = scratch.decoder.GetChars(data, nameOffset, bytes, scratch.names, nameChars, true);
                int normalizedBytes = Encoding.UTF8.GetBytes(scratch.names, nameChars, chars, scratch.normalized, 0);
                uint hash = chars == 0 ? 1u : Fnv1a(scratch.normalized, 0, normalizedBytes);
                if (hash != ReadUInt32(data, at + 2)) { error = GoopWireError.BadDefinitionName; return false; }

                // One-based links keep zero as the empty bucket. A hash match alone isn't identity.
                ulong key = fingerprint ^ (fingerprint >> 32) ^ hash;
                int bucket = (int)(key % (MaxDefinitions * 2));
                scratch.next[entry] = scratch.heads[bucket];
                for (int prior = scratch.heads[bucket] - 1; prior >= 0; prior = scratch.next[prior] - 1)
                {
                    if (scratch.fingerprints[prior] != fingerprint || scratch.nameLengths[prior] != chars) continue;
                    int priorChars = prior * scratch.stride;
                    int pos = 0;
                    while (pos < chars && scratch.names[priorChars + pos] == scratch.names[nameChars + pos]) pos++;
                    if (pos == chars) { error = GoopWireError.BadDefinitionIndex; return false; }
                }
                scratch.heads[bucket] = entry + 1;
                scratch.fingerprints[entry] = fingerprint;
                scratch.nameLengths[entry] = chars;
                if (definitions != null)
                {
                    GoopDefinitionWire definition = new GoopDefinitionWire();
                    definition.index = (ushort)entry;
                    definition.nameHash = hash;
                    definition.contentHash = fingerprint;
                    definition.name = new string(scratch.names, nameChars, chars);
                    definition.nameBytes = new byte[bytes];
                    Array.Copy(data, nameOffset, definition.nameBytes, 0, bytes);
                    definitions.Add(definition);
                }
                at = nameOffset + bytes;
            }
            if (at != end) { error = GoopWireError.TrailingBytes; return false; }
            return true;
        }

        // ---- cell baseline -------------------------------------------------

        public static byte[] BuildBaselineBegin(uint baselineId, uint hostTick, int chunkCount,
            ulong definitionHash, int totalDecodedCells, byte revision, ulong opCut = 0)
        {
            byte[] packet = new byte[BaselineBeginSize];
            WriteMagic(packet);
            packet[4] = MsgGoopBaselineBegin;
            packet[5] = revision;
            WriteUInt32(packet, 6, baselineId);
            WriteUInt32(packet, 10, hostTick);
            WriteUInt16(packet, 14, (ushort)chunkCount);
            WriteUInt64(packet, 16, definitionHash);
            WriteUInt32(packet, 24, (uint)totalDecodedCells);
            WriteUInt64(packet, 28, opCut);
            return packet;
        }

        public static bool ValidateBaselineBegin(byte[] data, byte expectedRevision,
            out uint baselineId, out uint hostTick, out int chunkCount, out GoopWireError error)
        {
            return ValidateBaselineBeginRange(data, 0, data == null ? 0 : data.Length, expectedRevision, out baselineId, out hostTick, out chunkCount, out error);
        }

        internal static bool ValidateBaselineBeginRange(byte[] data, int start, int packetLength, byte expectedRevision,
            out uint baselineId, out uint hostTick, out int chunkCount, out GoopWireError error)
        {
            baselineId = 0u; hostTick = 0u; chunkCount = 0;
            error = GoopWireError.None;
            if (data == null || packetLength != BaselineBeginSize) { error = GoopWireError.TooShort; return false; }
            if (ReadUInt32(data, start) != 0x4D475445u) { error = GoopWireError.BadMagic; return false; }
            if (data[start + 4] != MsgGoopBaselineBegin) { error = GoopWireError.BadType; return false; }
            if (data[start + 5] != expectedRevision) { error = GoopWireError.BadRevision; return false; }
            baselineId = ReadUInt32(data, start + 6);
            hostTick = ReadUInt32(data, start + 10);
            chunkCount = ReadUInt16(data, start + 14);
            uint decoded = ReadUInt32(data, start + 24);
            if (ReadUInt64(data, start + 28) == ulong.MaxValue) { error = GoopWireError.BadBaselineId; return false; }
            if (baselineId == BaselineNoId || chunkCount > 4096)
            {
                error = GoopWireError.BadBaselineId;
                return false;
            }
            if ((chunkCount == 0) != (decoded == 0) || decoded > (uint)(MaxDecodedCellsPerChunk * 64))
            {
                error = GoopWireError.DecodedCapExceeded;
                return false;
            }
            return true;
        }

        public static byte[] BuildChunk(uint baselineId, ushort partIndex, ushort partCount,
            int chunkX, int chunkY, uint revision, int roomId, int cellCount, byte[] payload, byte protocolRevision)
        {
            byte[] packet = new byte[ChunkHeaderSize + payload.Length + ChunkHashSize];
            WriteMagic(packet);
            packet[4] = MsgGoopChunk;
            packet[5] = protocolRevision;
            WriteUInt32(packet, 6, baselineId);
            WriteUInt16(packet, 10, partIndex);
            WriteUInt16(packet, 12, partCount);
            WriteInt32(packet, 14, chunkX);
            WriteInt32(packet, 18, chunkY);
            WriteUInt32(packet, 22, revision);
            WriteInt32(packet, 26, roomId);
            WriteUInt16(packet, 30, (ushort)cellCount);
            WriteUInt16(packet, 32, (ushort)payload.Length);
            Array.Copy(payload, 0, packet, ChunkHeaderSize, payload.Length);
            WriteUInt32(packet, ChunkHeaderSize + payload.Length, Fnv1a(payload, 0, payload.Length));
            return packet;
        }

        public static bool ValidateChunk(byte[] data, byte expectedRevision, uint expectedBaselineId,
            int definitionCount, out GoopChunkWire chunk, out List<GoopCellRecord> cells,
            out GoopWireError error)
        {
            cells = new List<GoopCellRecord>();
            return ReadChunk(data, 0, data == null ? 0 : data.Length, expectedRevision, expectedBaselineId,
                definitionCount, cells, out chunk, out error);
        }

        internal static bool ValidateChunkShape(byte[] data, int offset, int length, byte revision)
        {
            if (length < ChunkHeaderSize + ChunkHashSize) return false;
            GoopChunkWire chunk;
            GoopWireError error;
            return ReadChunk(data, offset, length, revision, ReadUInt32(data, offset + 6), 0, null, out chunk, out error);
        }

        private static bool ReadChunk(byte[] data, int offset, int length, byte expectedRevision, uint expectedBaselineId,
            int definitionCount, List<GoopCellRecord> cells, out GoopChunkWire chunk, out GoopWireError error)
        {
            chunk = new GoopChunkWire();
            error = GoopWireError.None;
            if (length < ChunkHeaderSize + ChunkHashSize)
            {
                error = GoopWireError.TooShort;
                return false;
            }
            if (ReadUInt32(data, offset) != 0x4D475445u) { error = GoopWireError.BadMagic; return false; }
            if (data[offset + 4] != MsgGoopChunk) { error = GoopWireError.BadType; return false; }
            if (data[offset + 5] != expectedRevision) { error = GoopWireError.BadRevision; return false; }
            chunk.baselineId = ReadUInt32(data, offset + 6);
            if (chunk.baselineId != expectedBaselineId)
            {
                error = GoopWireError.StaleBaseline;
                return false;
            }
            chunk.partIndex = ReadUInt16(data, offset + 10);
            chunk.partCount = ReadUInt16(data, offset + 12);
            if (chunk.partCount == 0 || chunk.partCount > MaxChunkParts
                || chunk.partIndex >= chunk.partCount)
            {
                error = GoopWireError.BadChunkPart;
                return false;
            }
            chunk.chunkX = ReadInt32(data, offset + 14);
            chunk.chunkY = ReadInt32(data, offset + 18);
            chunk.revision = ReadUInt32(data, offset + 22);
            chunk.roomId = ReadInt32(data, offset + 26);
            chunk.cellCount = ReadUInt16(data, offset + 30);
            int payloadLength = ReadUInt16(data, offset + 32);
            if (chunk.cellCount == 0 || chunk.cellCount > MaxDecodedCellsPerChunk)
            {
                error = GoopWireError.DecodedCapExceeded;
                return false;
            }
            if (length != ChunkHeaderSize + payloadLength + ChunkHashSize)
            {
                error = GoopWireError.TrailingBytes;
                return false;
            }
            int payloadOffset = offset + ChunkHeaderSize;
            uint stored = ReadUInt32(data, payloadOffset + payloadLength);
            if (Fnv1a(data, payloadOffset, payloadLength) != stored)
            {
                error = GoopWireError.HashMismatch;
                return false;
            }
            if (cells != null && chunk.cellCount > 0 && chunk.cellCount <= MaxDecodedCellsPerChunk
                && cells.Capacity < chunk.cellCount)
            {
                cells.Capacity = chunk.cellCount;
            }
            int decoded, maxDefinition;
            if (!ScanCells(data, payloadOffset, payloadLength, cells, out decoded, out maxDefinition, out error)) return false;
            if (decoded != chunk.cellCount)
            {
                error = GoopWireError.CellCountMismatch;
                return false;
            }
            if (definitionCount > 0 && maxDefinition >= definitionCount)
            {
                error = GoopWireError.UnknownDefinition;
                return false;
            }
            return true;
        }

        // The end marker's aggregate is what a receiver compares its own computed
        // aggregate against; the validator also takes it as an expectation when the
        // caller already knows it.
        public static uint ReadBaselineEndAggregate(byte[] data)
        {
            return data != null && data.Length == BaselineEndSize ? ReadUInt32(data, 10) : 0u;
        }

        public static byte[] BuildBaselineEnd(uint baselineId, uint aggregateHash, byte revision)
        {
            byte[] packet = new byte[BaselineEndSize];
            WriteMagic(packet);
            packet[4] = MsgGoopBaselineEnd;
            packet[5] = revision;
            WriteUInt32(packet, 6, baselineId);
            WriteUInt32(packet, 10, aggregateHash);
            return packet;
        }

        public static bool ValidateBaselineEnd(byte[] data, byte expectedRevision, uint expectedBaselineId,
            uint expectedAggregate, out GoopWireError error)
        {
            return ValidateBaselineEndRange(data, 0, data == null ? 0 : data.Length, expectedRevision, expectedBaselineId, expectedAggregate, out error);
        }

        internal static bool ValidateBaselineEndRange(byte[] data, int start, int packetLength, byte expectedRevision, uint expectedBaselineId,
            uint expectedAggregate, out GoopWireError error)
        {
            error = GoopWireError.None;
            if (data == null || packetLength != BaselineEndSize) { error = GoopWireError.TooShort; return false; }
            if (ReadUInt32(data, start) != 0x4D475445u) { error = GoopWireError.BadMagic; return false; }
            if (data[start + 4] != MsgGoopBaselineEnd) { error = GoopWireError.BadType; return false; }
            if (data[start + 5] != expectedRevision) { error = GoopWireError.BadRevision; return false; }
            if (ReadUInt32(data, start + 6) != expectedBaselineId) { error = GoopWireError.StaleBaseline; return false; }
            if (ReadUInt32(data, start + 10) != expectedAggregate) { error = GoopWireError.HashMismatch; return false; }
            return true;
        }

        // Both peers supply canonical order (room descending, x, y, part). Fold the same
        // 20 little-endian bytes per part without allocating a parts.Count * 20 byte array.
        public static uint AggregateChunkHash(List<GoopChunkHash> parts)
        {
            uint hash = 2166136261u;
            for (int i = 0; i < parts.Count; i++)
            {
                GoopChunkHash part = parts[i];
                hash = Fnv1aStepUInt32(hash, unchecked((uint)part.chunkX));
                hash = Fnv1aStepUInt32(hash, unchecked((uint)part.chunkY));
                hash = Fnv1aStepUInt16(hash, part.partIndex);
                hash = Fnv1aStepUInt16(hash, part.partCount);
                hash = Fnv1aStepUInt32(hash, part.revision);
                hash = Fnv1aStepUInt32(hash, part.payloadHash);
            }
            return hash == 0u ? 1u : hash;
        }

        // ---- byte helpers --------------------------------------------------

        public static void WriteUInt16(byte[] target, int offset, ushort value)
        {
            target[offset] = (byte)(value & 0xFF);
            target[offset + 1] = (byte)((value >> 8) & 0xFF);
        }

        public static ushort ReadUInt16(byte[] source, int offset)
        {
            return (ushort)(source[offset] | (source[offset + 1] << 8));
        }

        public static void WriteUInt32(byte[] target, int offset, uint value)
        {
            target[offset] = (byte)(value & 0xFF);
            target[offset + 1] = (byte)((value >> 8) & 0xFF);
            target[offset + 2] = (byte)((value >> 16) & 0xFF);
            target[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        public static uint ReadUInt32(byte[] source, int offset)
        {
            return (uint)(source[offset] | (source[offset + 1] << 8)
                | (source[offset + 2] << 16) | (source[offset + 3] << 24));
        }

        public static void WriteUInt64(byte[] target, int offset, ulong value)
        {
            WriteUInt32(target, offset, (uint)(value & 0xFFFFFFFFu));
            WriteUInt32(target, offset + 4, (uint)(value >> 32));
        }

        public static ulong ReadUInt64(byte[] source, int offset)
        {
            return ReadUInt32(source, offset) | ((ulong)ReadUInt32(source, offset + 4) << 32);
        }

        public static void WriteInt32(byte[] target, int offset, int value)
        {
            WriteUInt32(target, offset, (uint)value);
        }

        public static int ReadInt32(byte[] source, int offset)
        {
            return (int)ReadUInt32(source, offset);
        }

        public static void WriteSingle(byte[] target, int offset, float value)
        {
            // Keep native byte order and Array.Copy's all-or-nothing argument checks.
            if (!BitConverter.IsLittleEndian || target == null || offset < 0 || offset > target.Length - 4)
            {
                Array.Copy(BitConverter.GetBytes(value), 0, target, offset, 4);
                return;
            }
            FloatBits bits = default(FloatBits);
            bits.Value = value;
            WriteUInt32(target, offset, bits.Bits);
        }

        public static float ReadSingle(byte[] source, int offset)
        {
            return BitConverter.ToSingle(source, offset);
        }
    }

    public struct GoopOpWire
    {
        public ulong opId;
        public uint tick;
        public uint remainingTicks;
        public ushort definitionIndex;
        public uint sourceCauseId;
        // Both decoded from the record's form byte; neither is a separate wire field.
        public bool suppressSplashes;
        public bool friendlySource;
        public bool causeFormUnknown;
        public byte kind;
        public float ax, ay, bx, by, cx;

        public bool Eternal { get { return remainingTicks == GoopWire.EternalRemainingTicks; } }
    }

    public struct GoopCellRecord
    {
        public byte definitionIndex;
        public byte stateFlags;
        public byte strength;
        public ushort remainingLife;
        public ushort fireTimer;
        public ushort electrifiedTime;
        public ushort freezeTimer;
        public ushort selfIgnitionTimer;
        public float totalOnFireTime;
        public bool hasPlayedFireOutro;
        public bool friendlySource;
        public int sourceId;
        public uint frameGooped;
    }

    public struct GoopChunkWire
    {
        public uint baselineId;
        public ushort partIndex, partCount;
        public int chunkX, chunkY;
        public uint revision;
        public int roomId;
        public int cellCount;
    }

    public struct GoopChunkHash
    {
        public int chunkX, chunkY;
        public ushort partIndex, partCount;
        public uint revision;
        public uint payloadHash;
    }

    public static class GoopCellFlags
    {
        public const byte OnFire = 1;
        public const byte Electrified = 2;
        public const byte Frozen = 4;
        public const byte Eternal = 8;
        public const byte SelfIgnites = 16;
        public const byte HasFireIntro = 32;
        public const byte LifespanOverridden = 64;
        // A chunk carries its whole 16x16 grid in raster order, so an unoccupied slot
        // needs a marker instead of an absence: a cell with this flag is skipped by
        // the installer and still advances the raster position.
        public const byte EmptySlot = 128;
        public const byte Known = OnFire | Electrified | Frozen | Eternal | SelfIgnites | HasFireIntro
            | LifespanOverridden | EmptySlot;
    }

    public sealed class GoopDefinitionWire
    {
        public ushort index;
        public uint nameHash;
        public ulong contentHash;
        public string name;
        public byte[] nameBytes;
    }

    public enum GoopWireError : byte
    {
        None = 0,
        TooShort,
        BadMagic,
        BadRevision,
        BadType,
        ZeroCount,
        TooManyOps,
        TrailingBytes,
        ReservedNotZero,
        BadOpKind,
        NonFinite,
        RadiusOutOfRange,
        AreaOutOfRange,
        BadRequest,
        BadDefinitionCount,
        BadDefinitionIndex,
        BadDefinitionName,
        BadCellState,
        BadRle,
        DecodedCapExceeded,
        CellCountMismatch,
        BadBaselineId,
        BadChunkPart,
        HashMismatch,
        UnknownDefinition,
        StaleBaseline,
        ZeroRemainingTicks
    }
}
