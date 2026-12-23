using System;
using EtgMultiplayer;

// #332 shared boss music state wire. Pure codec contract, no Unity types required.
public static class BossMusicWireTests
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
            const byte revision = 140;
            // The REAL Gunon track name, 29 bytes: a 22-byte field silently dropped every start frame.
            byte[] playing = BossMusicWire.Build(BossMusicWire.Playing, 7, 3, 141, 12,
                "Play_MUS_Boss_Theme_Beholster", revision);
            Check(playing != null, "real 29-byte Gunon track name fits the frame");
            Check(playing != null && playing.Length == BossMusicWire.Size, "playing frame builds");
            Check(BossMusicWire.Valid(playing, revision), "playing frame validates");
            Check(BossMusicWire.ReadName(playing) == "Play_MUS_Boss_Theme_Beholster",
                "full authored track name round-trips without truncation");

            byte[] stopped = BossMusicWire.Build(BossMusicWire.Stopped, 8, 3, 141, 12, "", revision);
            Check(BossMusicWire.Valid(stopped, revision), "stop frame validates");
            Check(BossMusicWire.ReadName(stopped) == "", "stop frame carries no track");

            byte[] victoryStop = BossMusicWire.Build(BossMusicWire.Stopped, 9, 3, 141, 12, "", revision, true);
            Check(BossMusicWire.Valid(victoryStop, revision) && (victoryStop[6] & BossMusicWire.FlagVictory) != 0,
                "victory stop keeps its own flag");
            Check((stopped[6] & BossMusicWire.FlagVictory) == 0, "plain stop is not a victory stop");
            byte[] flagOnPlay = (byte[])playing.Clone();
            flagOnPlay[6] = BossMusicWire.FlagVictory;
            Check(!BossMusicWire.Valid(flagOnPlay, revision), "victory flag is illegal on a playing frame");

            // #318/g2-direct-audio: a direct native switch (SwitchToDragunTwo) rides the same channel
            // with its own play-frame flag.
            byte[] directPlay = BossMusicWire.Build(BossMusicWire.Playing, 10, 0, 0, 0,
                "Play_MUS_Boss_Theme_Dragun_02", revision, false, true);
            Check(directPlay != null && BossMusicWire.Valid(directPlay, revision),
                "direct-switch play frame validates");
            Check((directPlay[6] & BossMusicWire.FlagDragunTwo) != 0, "direct switch sets its flag");
            Check((directPlay[6] & BossMusicWire.FlagVictory) == 0, "direct switch is not a victory frame");
            Check((playing[6] & BossMusicWire.FlagDragunTwo) == 0, "an ordinary track is not a direct switch");
            byte[] directStop = BossMusicWire.Build(BossMusicWire.Stopped, 11, 0, 0, 0, "", revision, false, true);
            Check(BossMusicWire.Valid(directStop, revision)
                && (directStop[6] & BossMusicWire.FlagDragunTwo) == 0,
                "Build drops the direct-switch flag on a stop frame");
            byte[] directOnStop = (byte[])stopped.Clone();
            directOnStop[6] = BossMusicWire.FlagDragunTwo;
            Check(!BossMusicWire.Valid(directOnStop, revision),
                "direct-switch flag is illegal on a stop frame");
            byte[] bothFlags = (byte[])playing.Clone();
            bothFlags[6] = (byte)(BossMusicWire.FlagVictory | BossMusicWire.FlagDragunTwo);
            Check(!BossMusicWire.Valid(bothFlags, revision),
                "victory and direct-switch flags cannot be combined");
            byte[] unknownFlag = (byte[])playing.Clone();
            unknownFlag[6] = 4;
            Check(!BossMusicWire.Valid(unknownFlag, revision), "unknown play-frame flags are rejected");
            Check(!BossMusicWire.Valid(playing, 139), "old revision is rejected");
            byte[] bad = (byte[])playing.Clone();
            bad[5] = 9;
            Check(!BossMusicWire.Valid(bad, revision), "unknown state is rejected");
            bad = (byte[])playing.Clone();
            bad[5] = BossMusicWire.Stopped;
            Check(!BossMusicWire.Valid(bad, revision), "stop with a track name is rejected");
            bad = (byte[])playing.Clone();
            Array.Clear(bad, 24, 2);
            Check(!BossMusicWire.Valid(bad, revision), "playing without a track name is rejected");
            bad = (byte[])playing.Clone();
            bad[BossMusicWire.Size - 1] = 1;
            Check(!BossMusicWire.Valid(bad, revision), "padding must stay zero");
            bad = (byte[])playing.Clone();
            Array.Copy(BitConverter.GetBytes(0u), 0, bad, 8, 4);
            Check(!BossMusicWire.Valid(bad, revision), "zero sequence is rejected");
            bad = (byte[])playing.Clone();
            Array.Copy(BitConverter.GetBytes(999999), 0, bad, 16, 4);
            Check(!BossMusicWire.Valid(bad, revision), "absurd room origin is rejected");
            Check(BossMusicWire.Build(BossMusicWire.Playing, 1, 0, 0, 0,
                new string('M', BossMusicWire.NameBytes + 1), revision) == null,
                "name longer than the field is refused rather than truncated");
            Check(BossMusicWire.Build(BossMusicWire.Playing, 1, 0, 0, 0,
                new string('M', BossMusicWire.NameBytes), revision) != null,
                "name exactly at the field limit is accepted");
            Check(!BossMusicWire.Valid(null, revision), "null packet is rejected");
            Check(!BossMusicWire.Valid(new byte[BossMusicWire.Size - 1], revision), "short packet is rejected");
            Console.WriteLine("BOSS_MUSIC_WIRE PASS checks=" + checks);
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
