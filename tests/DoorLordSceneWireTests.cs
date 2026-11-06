using System;
using EtgMultiplayer;

public static class DoorLordSceneWireTests
{
    private const byte Revision = 210;
    private static int checks;

    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) throw new Exception(name);
    }

    private static DoorLordSceneWire.Frame Frame()
    {
        return new DoorLordSceneWire.Frame {
            kind = DoorLordSceneWire.KindBlockerSealed,
            flags = DoorLordSceneWire.FlagHasBlocker | DoorLordSceneWire.FlagDoorVisible
                | DoorLordSceneWire.FlagEyeValid | DoorLordSceneWire.FlagEyePlaying
                | DoorLordSceneWire.FlagRoomValid,
            enemy = 17,
            ordinal = 3,
            sequence = 9,
            doorX = 11.5f,
            doorY = -7.25f,
            doorZ = 0.5f,
            blockerX = 12.5f,
            blockerY = -5f,
            blockerZ = 1f,
            eyeTime = 4.75f,
            eyeClip = 2,
            blockerVariant = 3,
            roomX = 13,
            roomY = 15
        };
    }

    private static void Reject(byte[] packet, string name)
    {
        DoorLordSceneWire.Frame frame;
        Check(!DoorLordSceneWire.TryRead(packet, Revision, out frame), name);
        Check(frame.sequence == 0 && frame.enemy == 0 && frame.doorX == 0f, name + " partial");
    }

    public static int Main()
    {
        try
        {
            DoorLordSceneWire.Frame input = Frame();
            byte[] packet = DoorLordSceneWire.Build(Revision, input);
            DoorLordSceneWire.Frame read;
            Check(packet.Length == DoorLordSceneWire.PacketSize, "packet size");
            Check(DoorLordSceneWire.TryRead(packet, Revision, out read), "roundtrip");
            Check(read.kind == input.kind && read.flags == input.flags && read.enemy == input.enemy
                && read.ordinal == input.ordinal && read.sequence == input.sequence
                && read.doorX == input.doorX && read.doorY == input.doorY && read.doorZ == input.doorZ
                && read.blockerX == input.blockerX && read.blockerY == input.blockerY
                && read.blockerZ == input.blockerZ && read.eyeTime == input.eyeTime
                && read.eyeClip == input.eyeClip && read.blockerVariant == input.blockerVariant
                && read.roomX == input.roomX && read.roomY == input.roomY, "all fields roundtrip");
            Reject(null, "null");
            for (int length = 0; length < 70; length++)
                if (length != DoorLordSceneWire.PacketSize)
                    Reject(new byte[length], "length " + length);
            foreach (int offset in new[] { 0, 4, 7, 60, 61, 62, 63 })
            {
                byte[] changed = (byte[])packet.Clone();
                changed[offset] ^= 1;
                Reject(changed, "header/reserved " + offset);
            }
            byte[] payload = (byte[])packet.Clone();
            payload[16] = 99;
            payload[20] = 88;
            payload[24] = 77;
            payload[28] = 66;
            payload[32] = 55;
            payload[36] = 44;
            payload[40] = 33;
            payload[44] = 22;
            payload[48] = 11;
            payload[52] = 21;
            payload[54] = 31;
            byte[] room = (byte[])packet.Clone();
            Array.Copy(BitConverter.GetBytes(0x12345678), 0, room, 52, 4);
            Array.Copy(BitConverter.GetBytes(-0x1234567), 0, room, 56, 4);
            Check(DoorLordSceneWire.TryRead(payload, Revision, out read)
                && read.doorX != input.doorX,
                "legal payload edits remain valid");
            Check(DoorLordSceneWire.TryRead(room, Revision, out read)
                && read.roomX == 0x12345678 && read.roomY == -0x1234567,
                "full width signed rooms");
            foreach (int offset in new[] { 0, 1, 2, 3 })
            {
                byte[] changed = (byte[])packet.Clone();
                changed[offset] ^= 1;
                Reject(changed, "magic " + offset);
            }
            byte[] opcode = (byte[])packet.Clone(); opcode[4] = 0xF7;
            Reject(opcode, "opcode");
            byte[] revision = (byte[])packet.Clone(); revision[7] = Revision - 1;
            Reject(revision, "revision");
            byte[] kind = (byte[])packet.Clone(); kind[5] = 0;
            Reject(kind, "kind");
            byte[] flags = (byte[])packet.Clone(); flags[6] = 128;
            Reject(flags, "flags");
            byte[] zeroOrdinal = (byte[])packet.Clone(); Array.Clear(zeroOrdinal, 10, 2);
            Reject(zeroOrdinal, "zero ordinal");
            byte[] zeroSequence = (byte[])packet.Clone(); Array.Clear(zeroSequence, 12, 4);
            Reject(zeroSequence, "zero sequence");
            foreach (int offset in new[] { 16, 20, 24, 28, 32, 36, 40 })
                foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    byte[] changed = (byte[])packet.Clone();
                    Array.Copy(BitConverter.GetBytes(bad), 0, changed, offset, 4);
                    Reject(changed, "nonfinite " + offset);
                }
            byte[] negativeTime = (byte[])packet.Clone();
            Array.Copy(BitConverter.GetBytes(-0.25f), 0, negativeTime, 40, 4);
            Reject(negativeTime, "negative eye time");
            byte[] noVariant = (byte[])packet.Clone();
            Array.Copy(BitConverter.GetBytes(-1), 0, noVariant, 48, 4);
            Reject(noVariant, "sealed without host variant");
            DoorLordSceneWire.Frame clear = new DoorLordSceneWire.Frame {
                kind = DoorLordSceneWire.KindClear, enemy = 17, ordinal = 4, sequence = 10, blockerVariant = -1
            };
            byte[] clearPacket = DoorLordSceneWire.Build(Revision, clear);
            Check(DoorLordSceneWire.TryRead(clearPacket, Revision, out read)
                && read.kind == DoorLordSceneWire.KindClear && read.sequence == 10, "clear frame");
            byte[] intro = DoorLordSceneWire.Build(Revision, new DoorLordSceneWire.Frame {
                kind = DoorLordSceneWire.KindIntro, flags = DoorLordSceneWire.FlagEyePaused,
                enemy = 0, ordinal = 1, sequence = 1, doorX = 1, doorY = 2, doorZ = 3,
                blockerX = 4, blockerY = 5, blockerZ = 6, eyeTime = 2.5f, eyeClip = 0,
                blockerVariant = -1, roomX = -2, roomY = -3
            });
            Check(DoorLordSceneWire.TryRead(intro, Revision, out read)
                && read.enemy == 0 && read.eyeClip == 0 && read.blockerVariant == -1
                && read.roomX == -2 && read.roomY == -3, "live id zero and signed room");
            Console.WriteLine("DOORLORD-SCENE-WIRE PASS checks=" + checks);
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine("DOORLORD-SCENE-WIRE FAIL checks=" + checks
                + " error=" + error.GetType().Name + ": " + error.Message);
            return 1;
        }
    }
}
