using System;
using System.Runtime.InteropServices;
using System.Text;

namespace EtgMultiplayer
{
    // R5 (plan 8.2.1/8.2.3/8.2.6): the projectile template descriptor contract in
    // one Unity-free place so the product and the offline counterexample suite
    // validate exactly the same bytes.
    //
    // A descriptor names the *resource* (entity guid + bullet index or gun tuple)
    // independently of the owner reference, and the terminal definition is the
    // answer a host can still give after the owner entity is gone.  Today the
    // receiver resolves the prefab from the loaded databases with the guid and
    // the tuple; the negotiated descriptorId table (8.2.1) and the capability
    // manifest (8.2.6) slot into the same message later without changing the
    // resolution path.
    public static class ProjectileDescriptorWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] internal uint U32;
            [FieldOffset(0)] internal ushort U16;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Write2(byte[] data, int offset)
            {
                data[offset] = b0;
                data[offset + 1] = b1;
            }

            internal void Write4(byte[] data, int offset)
            {
                data[offset] = b0;
                data[offset + 1] = b1;
                data[offset + 2] = b2;
                data[offset + 3] = b3;
            }
        }

        // R5 (plan 8.2.1): the terminal answer carries the *negotiated* descriptor
        // id and the catalog fingerprint it belongs to - never an asset path, a
        // type name or a raw guid.  A receiver that does not know the id (or holds
        // a different fingerprint) requests the catalog and retries inside the
        // bounded pending window, so an unnegotiated resource can never be
        // resolved from an inline payload.
        // magic(4) type(1) revision(1) owner(2) catalogId(4) fingerprint(4)
        public const byte MsgEnemyTerminalDefinition = 0x15;
        public const int TerminalDefinitionSize = 16;

        public enum DescriptorError
        {
            None = 0,
            NullOrShort,
            WrongType,
            WrongRevision,
            CatalogId
        }

        public static byte[] BuildTerminalDefinition(uint magic, byte revision, ushort owner, uint catalogId,
            uint fingerprint)
        {
            if (catalogId == 0) return null;
            byte[] packet = new byte[TerminalDefinitionSize];
            new NativeBytes { U32 = magic }.Write4(packet, 0);
            packet[4] = MsgEnemyTerminalDefinition;
            packet[5] = revision;
            new NativeBytes { U16 = owner }.Write2(packet, 6);
            new NativeBytes { U32 = catalogId }.Write4(packet, 8);
            new NativeBytes { U32 = fingerprint }.Write4(packet, 12);
            return packet;
        }

        public static bool ValidateTerminalDefinition(byte[] data, byte revision, out ushort owner, out uint catalogId,
            out uint fingerprint, out DescriptorError error)
        {
            return ValidateTerminalDefinitionRange(data, 0, data == null ? 0 : data.Length, revision, out owner, out catalogId, out fingerprint, out error);
        }

        internal static bool ValidateTerminalDefinitionRange(byte[] data, int start, int packetLength, byte revision, out ushort owner, out uint catalogId,
            out uint fingerprint, out DescriptorError error)
        {
            owner = 0; catalogId = 0; fingerprint = 0;
            if (data == null || packetLength != TerminalDefinitionSize) { error = DescriptorError.NullOrShort; return false; }
            if (data[start + 4] != MsgEnemyTerminalDefinition) { error = DescriptorError.WrongType; return false; }
            if (data[start + 5] != revision) { error = DescriptorError.WrongRevision; return false; }
            owner = BitConverter.ToUInt16(data, start + 6);
            catalogId = BitConverter.ToUInt32(data, start + 8);
            fingerprint = BitConverter.ToUInt32(data, start + 12);
            if (catalogId == 0) { error = DescriptorError.CatalogId; return false; }
            error = DescriptorError.None;
            return true;
        }

        // What the datagram gate needs: the shape is well formed for its type.
        public static bool ValidateShape(byte[] data, byte revision)
        {
            ushort owner;
            uint catalogId, fingerprint;
            DescriptorError error;
            return ValidateTerminalDefinition(data, revision, out owner, out catalogId, out fingerprint, out error);
        }
    }

    // R5 (plan 8.2.3/8.2.6): how long an unresolvable projectile spawn may stay
    // pending.  The pre-R5 code refreshed its 0.75s window on every snapshot, so
    // a bullet whose template never arrived stayed invisible *and* dangerous
    // forever; the deadline below is measured from the first sighting and ends
    // with an explicit drop record instead of an endless pending entry.
    public static class PendingProjectilePolicy
    {
        // Long enough for a directed descriptor request round trip on a weak
        // link (the request cadence is 0.25s), short enough that no invisible
        // dangerous bullet outlives the shot it belongs to.
        public const float TemplateDeadlineSeconds = 1.5f;
        public const int PendingCapacity = 512;

        public enum Decision
        {
            Retry = 0,
            DropTemplateMissing = 1,
            DropOverflow = 2
        }

        public static Decision Decide(bool templateResolved, float ageSeconds, int pendingCount)
        {
            if (templateResolved) return Decision.Retry;
            if (pendingCount > PendingCapacity) return Decision.DropOverflow;
            if (ageSeconds > TemplateDeadlineSeconds) return Decision.DropTemplateMissing;
            return Decision.Retry;
        }
    }
}
