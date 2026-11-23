using System;
using EtgMultiplayer;

internal static class BabyDragunWireTests
{
    private static int checks;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (condition) return;
        Console.Error.WriteLine("FAIL " + name);
        Environment.Exit(1);
    }

    private static BabyDragunPart Part(int index, float valueX, float valueY, float angle)
    {
        BabyDragunPart part = new BabyDragunPart();
        part.Index = (byte)index;
        part.Flags = BabyDragunWire.FlagVisible;
        if (index == 1) part.Flags |= BabyDragunWire.FlagFlipX | BabyDragunWire.FlagFlipY;
        part.SpriteId = (ushort)(100 + index);
        part.X = valueX;
        part.Y = valueY;
        part.Z = -0.25f;
        part.Angle = angle;
        part.ScaleX = 1.25f;
        part.ScaleY = 0.75f;
        part.HeightOffGround = 0.5f;
        return part;
    }

    private static byte[] Pose(uint sequence, uint instanceKey, uint companionKey, int count, byte ownerSlot,
        byte revision)
    {
        BabyDragunPart[] parts = new BabyDragunPart[count];
        for (int index = 0; index < count; index++)
            parts[index] = Part(index, index * 0.5f, -index * 0.25f, index * 3.1f);
        return BabyDragunWire.BuildPose(sequence, instanceKey, companionKey, parts, count, ownerSlot, revision);
    }

    public static int Main()
    {
        byte revision = WireProtocol.Revision;
        int itemId = 450;
        // Match the producer's argument; the outer packet gate uses the product revision.
        byte[] birth = BabyDragunWire.BuildBirth(1, 2, 3, itemId, 20, 4, 5, 0, BabyDragunWire.Revision);
        Check(birth != null && birth.Length == BabyDragunWire.BirthSize, "birth length");
        Check(birth[4] == BabyDragunWire.Message, "birth uses reliable event opcode");
        Check(BabyDragunWire.Valid(birth, revision), "birth valid");
        byte[] birthWrongOpcode = (byte[])birth.Clone();
        birthWrongOpcode[4] = BabyDragunWire.MsgBabyDragunPose;
        Check(!BabyDragunWire.Valid(birthWrongOpcode, revision), "birth on pose opcode rejected");
        Check(!BabyDragunWire.Valid(birth, (byte)(revision + 1)), "birth revision rejected");
        Check(BabyDragunWire.ReadItemId(birth) == itemId, "birth item");
        Check(BabyDragunWire.ReadSegmentCount(birth) == 20, "birth segments");
        Check(BitConverter.ToInt32(birth, BabyDragunWire.BirthRoomXOffset) == 4
            && BitConverter.ToInt32(birth, BabyDragunWire.BirthRoomYOffset) == 5, "birth room cell");
        Check(BabyDragunWire.BuildBirth(1, 2, 3, 0, 20, 4, 5, 0, revision) == null, "birth requires item");
        Check(BabyDragunWire.BuildBirth(1, 2, 3, itemId, 0, 4, 5, 0, revision) == null, "birth requires segments");
        Check(BabyDragunWire.BuildBirth(1, 2, 3, itemId, 21, 4, 5, 0, revision) == null, "birth segment cap");
        Check(BabyDragunWire.BuildBirth(1, 2, 3, itemId, 20, 4, 5, 4, revision) == null, "birth owner slot cap");

        byte[] terminal = BabyDragunWire.BuildTerminal(4, 2, 3, 0, BabyDragunWire.Revision);
        Check(terminal != null && terminal.Length == BabyDragunWire.HeaderSize, "terminal length");
        Check(terminal[4] == BabyDragunWire.Message, "terminal uses reliable event opcode");
        Check(BabyDragunWire.Valid(terminal, revision), "terminal valid");
        byte[] terminalWrongOpcode = (byte[])terminal.Clone();
        terminalWrongOpcode[4] = BabyDragunWire.MsgBabyDragunPose;
        Check(!BabyDragunWire.Valid(terminalWrongOpcode, revision), "terminal on pose opcode rejected");
        Check(!BabyDragunWire.Valid(terminal, (byte)(revision + 1)), "terminal revision rejected");
        byte[] terminalBad = (byte[])terminal.Clone();
        terminalBad[6] = 1;
        Check(!BabyDragunWire.Valid(terminalBad, revision), "terminal count rejected");
        byte[] terminalTrailing = new byte[terminal.Length + 1];
        Array.Copy(terminal, terminalTrailing, terminal.Length);
        Check(!BabyDragunWire.Valid(terminalTrailing, revision), "terminal trailing rejected");

        byte[] pose = Pose(5, 2, 3, 21, 0, BabyDragunWire.Revision);
        Check(pose != null && pose.Length == BabyDragunWire.HeaderSize + 21 * BabyDragunWire.PartSize, "pose length");
        Check(pose[4] == BabyDragunWire.MsgBabyDragunPose, "pose uses loss-tolerant state opcode");
        Check(BabyDragunWire.Valid(pose, revision), "pose valid");
        byte[] poseWrongOpcode = (byte[])pose.Clone();
        poseWrongOpcode[4] = BabyDragunWire.Message;
        Check(!BabyDragunWire.Valid(poseWrongOpcode, revision), "pose on reliable opcode rejected");
        Check(!BabyDragunWire.Valid(pose, (byte)(revision + 1)), "pose revision rejected");
        Check(BabyDragunWire.ReadPartCount(pose) == 21, "pose count");
        BabyDragunPart first = BabyDragunWire.ReadPart(pose, 0);
        BabyDragunPart second = BabyDragunWire.ReadPart(pose, 1);
        Check(first.Index == 0 && second.Index == 1, "pose indices");
        Check(second.Flags == (BabyDragunWire.FlagVisible | BabyDragunWire.FlagFlipX
            | BabyDragunWire.FlagFlipY), "pose flags");
        Check(second.SpriteId == 101 && Math.Abs(second.X - 0.5f) < 0.0001f
            && Math.Abs(second.Y + 0.25f) < 0.0001f && Math.Abs(second.Angle - 3.1f) < 0.0001f
            && Math.Abs(second.ScaleX - 1.25f) < 0.0001f && Math.Abs(second.HeightOffGround - 0.5f) < 0.0001f,
            "pose fields");
        Check(Pose(5, 2, 3, 22, 0, revision) == null, "pose part cap");
        Check(Pose(0, 2, 3, 3, 0, revision) == null, "pose sequence required");
        Check(Pose(5, 2, 3, 3, 4, revision) == null, "pose owner slot cap");

        byte[] badOwner = (byte[])pose.Clone();
        badOwner[20] = 4;
        Check(!BabyDragunWire.Valid(badOwner, revision), "owner slot rejected");
        byte[] badReserved = (byte[])pose.Clone();
        badReserved[21] = 1;
        Check(!BabyDragunWire.Valid(badReserved, revision), "reserved rejected");
        byte[] badFlags = (byte[])pose.Clone();
        badFlags[BabyDragunWire.HeaderSize + BabyDragunWire.PartFlagsOffset] = 8;
        Check(!BabyDragunWire.Valid(badFlags, revision), "unknown flags rejected");
        byte[] duplicate = (byte[])pose.Clone();
        duplicate[BabyDragunWire.HeaderSize + BabyDragunWire.PartSize + BabyDragunWire.PartIndexOffset] = 0;
        Check(!BabyDragunWire.Valid(duplicate, revision), "duplicate index rejected");
        byte[] missing = (byte[])pose.Clone();
        missing[BabyDragunWire.HeaderSize + BabyDragunWire.PartSize + BabyDragunWire.PartIndexOffset] = 7;
        Check(!BabyDragunWire.Valid(missing, revision), "out-of-range index rejected");
        byte[] nan = (byte[])pose.Clone();
        BitConverter.GetBytes(float.NaN).CopyTo(nan, BabyDragunWire.HeaderSize + BabyDragunWire.PartXOffset);
        Check(!BabyDragunWire.Valid(nan, revision), "NaN rejected");
        byte[] huge = (byte[])pose.Clone();
        BitConverter.GetBytes(100000f).CopyTo(huge, BabyDragunWire.HeaderSize + BabyDragunWire.PartScaleXOffset);
        Check(BabyDragunWire.Valid(huge, revision), "world transform magnitude is not capped");
        byte[] shortPose = new byte[pose.Length - 1];
        Array.Copy(pose, shortPose, shortPose.Length);
        Check(!BabyDragunWire.Valid(shortPose, revision), "truncated pose rejected");

        Console.WriteLine("PASS BabyDragunWire checks=" + checks);
        return 0;
    }
}
