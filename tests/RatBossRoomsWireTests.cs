using System;
using EtgMultiplayer;

public static class RatBossRoomsWireTests
{
    private static int checks;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) throw new Exception("FAIL: " + name);
    }

    public static void Main()
    {
        const uint magic = 0x4D475445u;
        const byte rev = 255;

        byte[] state = RatBossRoomWire.WriteState(12345, 7u,
            (byte)(RatBossRoomWire.FlagGrateOpened | RatBossRoomWire.FlagGratePitfallsEnabled), magic, rev);
        Check(state.Length == RatBossRoomWire.Size, "state length 40");
        Check(RatBossRoomWire.Valid(state, magic, rev), "valid state accepted");

        RatBossRoomFrame parsed;
        Check(RatBossRoomWire.TryRead(state, magic, rev, out parsed), "state TryRead");
        Check(parsed.RoomKey == 12345 && parsed.Sequence == 7u
            && parsed.Operation == RatBossRoomWire.OperationState
            && parsed.FlagsOrVariant == (RatBossRoomWire.FlagGrateOpened | RatBossRoomWire.FlagGratePitfallsEnabled),
            "state roundtrip");

        byte[] allFlags = RatBossRoomWire.WriteState(-55, 99u, RatBossRoomWire.AllStateFlags, magic, rev);
        Check(RatBossRoomWire.Valid(allFlags, magic, rev), "all flags accepted");

        byte[] badFlag = (byte[])state.Clone();
        badFlag[26] = 16;
        Check(!RatBossRoomWire.Valid(badFlag, magic, rev), "unknown state flag bit rejected");

        byte[] badCoord = (byte[])state.Clone();
        badCoord[16] = 1;
        Check(!RatBossRoomWire.Valid(badCoord, magic, rev), "nonzero float payload in state rejected");

        byte[] badSeq = (byte[])state.Clone();
        badSeq[12] = 0;
        Check(!RatBossRoomWire.Valid(badSeq, magic, rev), "zero sequence rejected");

        byte[] badSlot = (byte[])state.Clone();
        badSlot[5] = 1;
        Check(!RatBossRoomWire.Valid(badSlot, magic, rev), "nonzero slot rejected");

        byte[] badTrailing = (byte[])state.Clone();
        badTrailing[39] = 1;
        Check(!RatBossRoomWire.Valid(badTrailing, magic, rev), "nonzero reserved byte rejected");

        byte[] trap = RatBossRoomWire.WriteMouseTrap(77, 12u, 2, 125.5f, -44.25f, magic, rev);
        Check(trap.Length == RatBossRoomWire.Size, "trap length 40");
        Check(RatBossRoomWire.Valid(trap, magic, rev), "valid mousetrap accepted");
        Check(RatBossRoomWire.TryRead(trap, magic, rev, out parsed), "trap TryRead");
        Check(parsed.Operation == RatBossRoomWire.OperationMouseTrap
            && parsed.FlagsOrVariant == 2
            && Math.Abs(parsed.X - 125.5f) < 0.001f
            && Math.Abs(parsed.Y - (-44.25f)) < 0.001f,
            "trap roundtrip");

        byte[] badTrapVariant = (byte[])trap.Clone();
        badTrapVariant[26] = 3;
        Check(!RatBossRoomWire.Valid(badTrapVariant, magic, rev), "mousetrap variant > 2 rejected");

        byte[] nanTrap = RatBossRoomWire.WriteMouseTrap(77, 13u, 0, float.NaN, 1f, magic, rev);
        Check(!RatBossRoomWire.Valid(nanTrap, magic, rev), "NaN mousetrap coord rejected");

        byte[] oobTrap = RatBossRoomWire.WriteMouseTrap(77, 14u, 0, 200000f, 1f, magic, rev);
        Check(!RatBossRoomWire.Valid(oobTrap, magic, rev), "out-of-range mousetrap coord rejected");

        byte[] wrongRev = (byte[])state.Clone();
        wrongRev[7] = (byte)(rev - 1);
        Check(!RatBossRoomWire.Valid(wrongRev, magic, rev), "revision mismatch rejected");

        byte[] wrongOp = (byte[])state.Clone();
        wrongOp[24] = 99;
        Check(!RatBossRoomWire.Valid(wrongOp, magic, rev), "unknown op rejected");

        Console.WriteLine("PASS checks=" + checks);
    }
}
