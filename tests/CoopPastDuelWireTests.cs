using System;
using EtgMultiplayer;

public static class CoopPastDuelWireTests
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
            const byte revision = 215;
            CoopPastDuelWire.Packet packet;
            byte[] state = CoopPastDuelWire.BuildState(1, 1, 0, 1, 0x0F,
                CoopPastDuelWire.PhaseFight, CoopPastDuelWire.NoSlot, revision);
            Check(state != null && state.Length == CoopPastDuelWire.Size, "state builds at fixed size");
            Check(CoopPastDuelWire.TryRead(state, revision, out packet), "state validates");
            Check(packet.Kind == CoopPastDuelWire.KindState && packet.SlotA == 0 && packet.SlotB == 1,
                "state carries the chosen pair");
            Check(packet.ConnectedMask == 0x0F && packet.SpectatorMask == 0x0C,
                "four-player state keeps explicit spectators");
            byte[] winner = CoopPastDuelWire.BuildWinner(2, 1, 0, 1, 0x0F, 1, revision);
            Check(winner != null && CoopPastDuelWire.TryRead(winner, revision, out packet), "winner validates");
            Check(packet.Kind == CoopPastDuelWire.KindWinner && packet.Winner == 1,
                "winner is a duelist");
            byte[] hit = CoopPastDuelWire.BuildHit(3, 1, 0, 1, 0x0F, 0, 1, 44u, 4.75f,
                0, 1f, 0f, 12f, 8f, revision);
            Check(hit != null && CoopPastDuelWire.TryRead(hit, revision, out packet), "hit validates");
            Check(packet.Kind == CoopPastDuelWire.KindHit && packet.Attacker == 0 && packet.Target == 1
                && packet.ShotId == 44u && packet.Damage == 4.75f, "hit keeps identity and real damage");
            Check(CoopPastDuelWire.BuildHit(4, 1, 0, 1, 0x0F, 0, 0, 44u, 1f, 0, 0f, 0f, 1f, 1f,
                revision) == null, "self hit is refused");
            Check(CoopPastDuelWire.BuildHit(5, 1, 0, 1, 0x0F, 2, 1, 44u, 1f, 0, 0f, 0f, 1f, 1f,
                revision) == null, "spectator cannot hit");
            byte[] survivor = CoopPastDuelWire.BuildState(6, 1, 0, 1, 0x07,
                CoopPastDuelWire.PhaseComplete, 2, revision);
            Check(survivor != null && CoopPastDuelWire.TryRead(survivor, revision, out packet)
                && packet.Winner == 2, "double knockout can leave a connected spectator as champion");
            byte[] doubleKnockout = CoopPastDuelWire.BuildState(8, 1, 0, 1, 0x0F,
                CoopPastDuelWire.PhaseOutro, CoopPastDuelWire.NoSlot, revision);
            Check(doubleKnockout != null && CoopPastDuelWire.TryRead(doubleKnockout, revision, out packet)
                && packet.Winner == CoopPastDuelWire.NoSlot, "double knockout outro has no match winner");
            byte[] forfeit = CoopPastDuelWire.BuildWinner(9, 1, 0, 1, 0x01, 0, revision);
            Check(forfeit != null && CoopPastDuelWire.TryRead(forfeit, revision, out packet),
                "forfeit keeps the disconnected pair identity in its terminal packet");
            Check(CoopPastDuelWire.BuildHit(10, 1, 0, 1, 0x01, 0, 1, 44u, 1f, 0,
                1f, 0f, 1f, 0f, revision) == null, "disconnected pair cannot authorize hits");
            byte[] noChampion = CoopPastDuelWire.BuildState(11, 1, 0, 1, 0x03,
                CoopPastDuelWire.PhaseComplete, CoopPastDuelWire.NoSlot, revision);
            Check(noChampion != null && CoopPastDuelWire.TryRead(noChampion, revision, out packet)
                && packet.Winner == CoopPastDuelWire.NoSlot, "no survivor has an explicit complete terminal state");
            byte[] malformed = (byte[])state.Clone();
            malformed[6] = 1;
            Check(!CoopPastDuelWire.TryRead(malformed, revision, out packet), "reserved byte is refused");
            malformed = (byte[])state.Clone();
            Array.Copy(BitConverter.GetBytes(0u), 0, malformed, 8, 4);
            Check(!CoopPastDuelWire.TryRead(malformed, revision, out packet), "zero sequence is refused");
            malformed = (byte[])state.Clone();
            malformed[17] = 0;
            Check(!CoopPastDuelWire.TryRead(malformed, revision, out packet),
                "spectator mask must match the ledger");
            malformed = (byte[])hit.Clone();
            malformed[26] = 0;
            malformed[27] = 0;
            malformed[28] = 0;
            malformed[29] = 0;
            Check(!CoopPastDuelWire.TryRead(malformed, revision, out packet), "zero damage is refused");
            byte[] clear = CoopPastDuelWire.BuildClear(7, revision);
            Check(clear != null && CoopPastDuelWire.TryRead(clear, revision, out packet),
                "clear validates");
            Check(packet.Kind == CoopPastDuelWire.KindClear, "clear is its own kind");
            Check(!CoopPastDuelWire.TryRead(state, 214, out packet), "older revision is refused");
            Console.WriteLine("COOPPAST_DUEL_WIRE PASS checks=" + checks);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}
