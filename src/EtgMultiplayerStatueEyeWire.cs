using System;

namespace EtgMultiplayer
{
    // Same validated sprite geometry as charge, but a separate opcode/lifecycle.
    // Intro eyes intentionally remain visible while statues are IsGone.
    public static class StatueEyeWire
    {
        public const byte Message = 0xB6;
        public static byte[] Encode(BeholsterChargeWire.Frame frame, byte revision)
        {
            if (!ValidFrame(frame)) return null;
            byte[] packet = BeholsterChargeWire.Encode(frame, revision);
            packet[4] = Message;
            return packet;
        }
        // The variant byte at [5] distinguishes the two 0xB6 payloads that share this
        // opcode.  0 (the default and the intro frame's reserved byte) is the intro
        // sprite-eye frame; StatueTrailWire.Variant (1) is a combat trail frame.  A
        // packet shorter than the header has no variant to read and is treated as
        // intro-shaped so the intro decoder still owns the reject decision.
        public static byte Variant(byte[] packet)
        {
            return packet != null && packet.Length > 5 ? packet[5] : (byte)0;
        }
        private static bool ValidFrame(BeholsterChargeWire.Frame frame)
        {
            if (!BeholsterChargeWire.ValidFrame(frame) || frame.Sprites.Length > 8) return false;
            foreach (BeholsterChargeWire.Sprite sprite in frame.Sprites)
                if (sprite.Kind != BeholsterChargeWire.Up) return false;
            return true;
        }
        public static bool TryRead(byte[] packet, byte revision, out BeholsterChargeWire.Frame frame)
        {
            frame = null;
            if (Variant(packet) != 0) return false;
            if (packet == null || packet.Length < BeholsterChargeWire.HeaderSize || packet[4] != Message) return false;
            byte[] body = (byte[])packet.Clone();
            body[4] = BeholsterChargeWire.Message;
            BeholsterChargeWire.Frame value;
            if (!BeholsterChargeWire.TryRead(body, revision, out value) || !ValidFrame(value)) return false;
            frame = value; return true;
        }
        // Accepts either 0xB6 payload: the intro sprite frame (variant 0) or a combat
        // trail frame (variant 1).  Each variant has its own decoder; this only reports
        // whether the shared opcode's packet is well-formed for its declared variant.
        // A combat trail may span several chunks, so ANY valid chunk of that snapshot
        // is accepted here (the runtime reassembles and only draws a complete one).
        public static bool Valid(byte[] packet, byte revision)
        {
            if (Variant(packet) == StatueTrailWire.Variant)
            {
                StatueTrailWire.Frame part; byte index, count; string[] materials;
                return StatueTrailWire.TryReadChunk(packet, revision, out part, out index, out count, out materials);
            }
            BeholsterChargeWire.Frame frame;
            return TryRead(packet, revision, out frame);
        }
    }
}
