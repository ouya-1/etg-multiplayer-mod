using System;
using EtgMultiplayer;

public static class BossActorVisualWireTests
{
    private static int checks;
    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) throw new Exception("FAIL " + label);
    }
    public static int Main()
    {
        try
        {
            const byte revision = 141;
            byte[] on = BossActorVisualWire.Build(BossActorVisualWire.BroEnrage, true, 79, 123, revision);
            Check(BossActorVisualWire.Valid(on, revision), "active frame validates");
            Check(BossActorVisualWire.IsActive(on) && BossActorVisualWire.ReadId(on) == 79
                && BossActorVisualWire.ReadSequence(on) == 123, "fields round-trip");
            byte[] off = BossActorVisualWire.Build(BossActorVisualWire.BroEnrage, false, 79, 124, revision);
            Check(BossActorVisualWire.Valid(off, revision) && !BossActorVisualWire.IsActive(off), "inactive frame validates");
            byte[] bad = (byte[])on.Clone(); bad[5] = 0;
            Check(!BossActorVisualWire.Valid(bad, revision), "unknown kind rejected");
            bad = (byte[])on.Clone(); bad[6] = 2;
            Check(!BossActorVisualWire.Valid(bad, revision), "unknown flag rejected");
            bad = (byte[])on.Clone(); bad[7] = 140;
            Check(!BossActorVisualWire.Valid(bad, revision), "old revision rejected");
            // Id 0 is a real id in this wire (`EntityIdAllocator` starts at 0), so a zero id must
            // be accepted; only the per-entity sequence must be nonzero.
            byte[] zeroId = BossActorVisualWire.Build(BossActorVisualWire.BroEnrage, true, 0, 9, revision);
            Check(BossActorVisualWire.Valid(zeroId, revision) && BossActorVisualWire.ReadId(zeroId) == 0,
                "id 0 is a valid live id");
            bad = (byte[])on.Clone(); Array.Clear(bad, 10, 4);
            Check(!BossActorVisualWire.Valid(bad, revision), "zero sequence rejected");
            bad = (byte[])on.Clone(); bad[15] = 1;
            Check(!BossActorVisualWire.Valid(bad, revision), "reserved bytes rejected");
            Check(!BossActorVisualWire.Valid(new byte[15], revision), "short frame rejected");
            Check(!BossActorVisualWire.Valid(null, revision), "null rejected");
            byte[] hold = BossActorVisualWire.Build(1, true, 0, 10, revision, BossActorVisualWire.FaceHold, 1.25f, 1.125f);
            Check(hold.Length == 24 && BossActorVisualWire.Valid(hold, revision), "extended face state validates");
            Check(BossActorVisualWire.ReadFacePhase(hold) == BossActorVisualWire.FaceHold
                && BossActorVisualWire.ReadFaceElapsed(hold) == 1.25f
                && BossActorVisualWire.ReadFaceClipTime(hold) == 1.125f, "actual face elapsed and clip time round-trip independently");
            byte[] exit = BossActorVisualWire.Build(1, true, 0, 11, revision, BossActorVisualWire.FaceOut, 1.75f, .25f);
            Check(BossActorVisualWire.Valid(exit, revision) && BossActorVisualWire.ReadFacePhase(exit) == BossActorVisualWire.FaceOut, "native out phase validates");
            Check(BossActorVisualWire.ReadFacePhase(on) == BossActorVisualWire.FaceNone, "persistent enrage does not imply face presence");
            Check(!BossActorVisualWire.Valid(new byte[16], revision), "previous packet size rejected");
            foreach (float value in new[] { -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                Check(!BossActorVisualWire.Valid(BossActorVisualWire.Build(1, true, 1, 1, revision, 1, value, 0f), revision), "invalid native elapsed rejected: " + value);
                Check(!BossActorVisualWire.Valid(BossActorVisualWire.Build(1, true, 1, 1, revision, 1, 0f, value), revision), "invalid clip time rejected: " + value);
            }
            Check(!BossActorVisualWire.Valid(BossActorVisualWire.Build(1, true, 1, 1, revision, 3, 0f, 0f), revision), "unknown face phase rejected");
            Check(!BossActorVisualWire.Valid(BossActorVisualWire.Build(1, false, 1, 1, revision, 1, 0f, 0f), revision), "inactive aura with active face rejected");
            Console.WriteLine("BOSS_ACTOR_VISUAL_WIRE PASS checks=" + checks);
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
