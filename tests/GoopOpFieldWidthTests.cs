using System;
using System.Collections.Generic;
using EtgMultiplayer;

// Runs the complete product GoopWire source, not a copied validator. The revision
// is an opaque test argument; this suite does not claim to exercise the handshake.
internal static class GoopOpFieldWidthTests
{
    private const byte Revision = 237;
    private static int checks, failures;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
    }
    private static GoopOpWire Op(uint remaining, ushort definition)
    {
        return new GoopOpWire { opId = 1, tick = 10, remainingTicks = remaining,
            definitionIndex = definition, kind = GoopWire.OpCircle, ax = 10, ay = 20, bx = 1 };
    }
    private static void Remaining(uint value, bool replay, bool expected)
    {
        byte[] packet = GoopWire.BuildOps(new List<GoopOpWire> { Op(value, 0) }, 1, 10, replay, Revision);
        GoopWireError error;
        Check(GoopWire.ValidateOps(packet, Revision, 64, out error) == expected,
            "remaining=" + value + " replay=" + replay);
        Check(error == (expected ? GoopWireError.None : GoopWireError.ZeroRemainingTicks),
            "remaining error=" + value + " replay=" + replay);
        uint sequence;
        List<GoopOpWire> decoded;
        bool read = GoopWire.TryReadOps(packet, Revision, 64, out sequence, out decoded, out error);
        Check(read == expected && (expected ? decoded.Count == 1 && decoded[0].remainingTicks == value
            && sequence == 1 : decoded.Count == 0), "remaining full roundtrip=" + value + " replay=" + replay);
    }
    private static void Definition(ushort value, int count, bool expected)
    {
        byte[] packet = GoopWire.BuildOps(new List<GoopOpWire> { Op(100, value) }, 1, 10, false, Revision);
        GoopWireError error;
        Check(GoopWire.ValidateOps(packet, Revision, count, out error) == expected,
            "definition=" + value + " table=" + count);
        Check(error == (expected ? GoopWireError.None : GoopWireError.UnknownDefinition),
            "definition error=" + value + " table=" + count);
        uint sequence;
        List<GoopOpWire> decoded;
        bool read = GoopWire.TryReadOps(packet, Revision, count, out sequence, out decoded, out error);
        Check(read == expected && (expected ? decoded.Count == 1 && decoded[0].definitionIndex == value
            : decoded.Count == 0), "definition full roundtrip=" + value + " table=" + count);
    }
    public static int Main()
    {
        foreach (uint value in new uint[] { 1, 255, 256, 257, 512, 65535, 65536, 16777216, uint.MaxValue })
        {
            Remaining(value, false, true);
            Remaining(value, true, true);
        }
        Remaining(0, false, false);
        Remaining(0, true, true);
        Definition(0, 64, true);
        Definition(63, 64, true);
        foreach (ushort value in new ushort[] { 64, 255, 256, 257, 512, 65535 }) Definition(value, 64, false);
        Definition(255, 256, true);
        Definition(256, 256, false);
        Definition(256, 257, true);
        Definition(0, 0, false);
        GoopWireError error;
        uint sequence;
        List<GoopOpWire> decoded;
        var mixed = new List<GoopOpWire> { Op(256, 0), Op(512, 63), Op(0, 0) };
        byte[] live = GoopWire.BuildOps(mixed, 8, 10, false, Revision);
        Check(!GoopWire.TryReadOps(live, Revision, 64, out sequence, out decoded, out error)
            && decoded.Count == 0 && error == GoopWireError.ZeroRemainingTicks,
            "late invalid zero rejects whole live batch");
        byte[] replay = GoopWire.BuildOps(mixed, 8, 10, true, Revision);
        Check(GoopWire.TryReadOps(replay, Revision, 64, out sequence, out decoded, out error)
            && decoded.Count == 3 && decoded[0].remainingTicks == 256 && decoded[1].remainingTicks == 512
            && decoded[2].remainingTicks == 0, "mixed replay preserves sentinel and full-width lifetimes");
        mixed[2] = Op(100, 256);
        byte[] unknown = GoopWire.BuildOps(mixed, 8, 10, false, Revision);
        Check(!GoopWire.TryReadOps(unknown, Revision, 64, out sequence, out decoded, out error)
            && decoded.Count == 0 && error == GoopWireError.UnknownDefinition,
            "late high-byte definition rejects whole live batch");
        Check(!GoopWire.ValidateOps(replay, (byte)(Revision - 1), 64, out error)
            && error == GoopWireError.BadRevision, "revision gate retained");
        Console.WriteLine("GOOP_OP_FIELD_WIDTH checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
