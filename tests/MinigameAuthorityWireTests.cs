using System;
using EtgMultiplayer;

public static class MinigameAuthorityWireTests
{
    private static int checks;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) throw new Exception(name);
    }

    private static MinigamePunchoutSnapshot Snapshot()
    {
        MinigamePunchoutSnapshot snapshot = new MinigamePunchoutSnapshot();
        snapshot.Player = new MinigamePunchoutPart
        {
            Collection = BossChildrenWire.Key("punch-player"),
            Sprite = 0,
            Flags = 1,
            X = 1.5f, Y = -2.5f, Z = 3.5f, Angle = 15f,
            ScaleX = 1.25f, ScaleY = 0.75f, Height = 0.5f, ClipTime = 0.125f,
        };
        snapshot.Opponent = new MinigamePunchoutPart
        {
            Collection = BossChildrenWire.Key("punch-rat"),
            Sprite = 0,
            Flags = 5,
            X = -4.5f, Y = 5.5f, Z = 6.5f, Angle = 270f,
            ScaleX = 2.25f, ScaleY = 1.75f, Height = -0.5f, ClipTime = 0.375f,
        };
        snapshot.PlayerId = 3;
        snapshot.PlayerStars = 2;
        snapshot.PlayerVisible = 1;
        snapshot.OpponentPhase = 2;
        snapshot.OpponentVisible = 1;
        snapshot.HudVisible = 1;
        snapshot.PlayerHealth = 72.5f;
        snapshot.OpponentHealth = 41.5f;
        snapshot.Timer = 83.25f;
        snapshot.TimerMinuteTens = 1;
        snapshot.TimerMinuteOnes = 2;
        snapshot.TimerSecondTens = 3;
        snapshot.TimerSecondOnes = 4;
        snapshot.HideUi = 0.25f;
        snapshot.HideControls = 0.75f;
        return snapshot;
    }

    private static byte[] State(byte connectedMask, byte controllerSlot)
    {
        byte spectator = (byte)((connectedMask & ~(1 << controllerSlot)) & MinigameAuthorityWire.MaxSpectatorMask);
        return MinigameAuthorityWire.BuildState(7, WireProtocol.Revision, MinigameKind.Punchout,
            1, controllerSlot, spectator, 1, connectedMask, 10, 20, 30, 40,
            100f, 90f, 80f, Snapshot());
    }

    public static void Main()
    {
        Check(WireProtocol.Revision == 255 && MinigameAuthorityWire.Message == 0xF9,
            "punchout revision and opcode");
        Check(WireProtocol.ScopeOf(MinigameAuthorityWire.Message) == WireProtocol.ScopeFloor,
            "punchout uses the actual same-floor envelope scope");
        Check(MinigameAuthorityWire.PayloadSize((byte)MinigameFrame.State) == 144,
            "state payload is state plus snapshot");
        Check(MinigameAuthorityWire.StateSize + MinigameAuthorityWire.SnapshotSize == 144
            && MinigameAuthorityWire.HeaderSize + MinigameAuthorityWire.StateSize
                + MinigameAuthorityWire.SnapshotSize == 160, "state packet size");

        byte[] state = State(15, 0);
        Check(state.Length == 160 && state[6] == 15, "connected mask is not slot count");
        Check(MinigameAuthorityWire.Valid(state, WireProtocol.Revision), "four-player mask accepted");
        MinigamePunchoutSnapshot read = MinigameAuthorityWire.ReadSnapshot(state);
        Check(read.Player.Sprite == 0 && read.Opponent.Sprite == 0, "sprite id zero is legal");
        Check(read.Player.Collection == Snapshot().Player.Collection
            && read.Opponent.Collection == Snapshot().Opponent.Collection, "collection roundtrip");
        Check(read.Player.Flags == 1 && read.Opponent.Flags == 5
            && read.Player.X == 1.5f && read.Opponent.Angle == 270f, "pose flags roundtrip");
        Check(read.PlayerId == 3 && read.PlayerStars == 2 && read.OpponentPhase == 2,
            "hud identity roundtrip");
        Check(read.TimerMinuteTens == 1 && read.TimerMinuteOnes == 2
            && read.TimerSecondTens == 3 && read.TimerSecondOnes == 4, "timer digits roundtrip");

        Check(MinigameAuthorityWire.Valid(State(15, 3), WireProtocol.Revision), "slot 3 accepted");
        byte[] missingController = State(15, 3);
        missingController[6] = 7;
        Check(!MinigameAuthorityWire.Valid(missingController, WireProtocol.Revision), "missing controller bit rejected");
        Check(!MinigameAuthorityWire.Valid(State(15, 4), WireProtocol.Revision), "slot 4 rejected");
        byte[] invalidMask = (byte[])state.Clone();
        invalidMask[6] = 16;
        Check(!MinigameAuthorityWire.Valid(invalidMask, WireProtocol.Revision), "mask above four slots rejected");
        byte[] shortState = new byte[MinigameAuthorityWire.HeaderSize + MinigameAuthorityWire.StateSize];
        Check(!MinigameAuthorityWire.Valid(shortState, WireProtocol.Revision), "short state boundary");

        MinigamePunchoutSnapshot large = Snapshot();
        large.Player.X = 100000f;
        byte[] largeState = MinigameAuthorityWire.BuildState(8, WireProtocol.Revision,
            MinigameKind.Punchout, 1, 0, 14, 1, 15, 0, 0, 1, 1, 100f, 100f, 100f, large);
        Check(MinigameAuthorityWire.Valid(largeState, WireProtocol.Revision), "finite large transform accepted");
        large.Player.X = float.NaN;
        byte[] nanState = MinigameAuthorityWire.BuildState(9, WireProtocol.Revision,
            MinigameKind.Punchout, 1, 0, 14, 1, 15, 0, 0, 1, 1, 100f, 100f, 100f, large);
        Check(!MinigameAuthorityWire.Valid(nanState, WireProtocol.Revision), "NaN pose rejected");

        byte[] action = MinigameAuthorityWire.BuildAction(10, WireProtocol.Revision,
            MinigameKind.Punchout, 3, 0x7F, 1);
        Check(MinigameAuthorityWire.Valid(action, WireProtocol.Revision), "slot 3 action accepted");
        byte[] actionSlot4 = MinigameAuthorityWire.BuildAction(11, WireProtocol.Revision,
            MinigameKind.Punchout, 4, 0x01, 1);
        Check(!MinigameAuthorityWire.Valid(actionSlot4, WireProtocol.Revision), "slot 4 action rejected");
        byte[] actionMask = MinigameAuthorityWire.BuildAction(12, WireProtocol.Revision,
            MinigameKind.Punchout, 1, 0x80, 1);
        Check(!MinigameAuthorityWire.Valid(actionMask, WireProtocol.Revision), "unknown action bit rejected");
        byte[] shortAction = new byte[MinigameAuthorityWire.HeaderSize];
        Array.Copy(action, shortAction, shortAction.Length);
        Check(!MinigameAuthorityWire.Valid(shortAction, WireProtocol.Revision), "short action refused at boundary");

        byte[] terminal = MinigameAuthorityWire.BuildTerminal(13, WireProtocol.Revision,
            MinigameKind.Punchout, MinigameOutcome.PunchoutWin, 3, 3, 12, 3, new[] { 17, 18 });
        Check(MinigameAuthorityWire.Valid(terminal, WireProtocol.Revision)
            && terminal[16] == (byte)MinigameOutcome.PunchoutWin && terminal[17] == 3
            && terminal[18] == 3 && terminal[20] == 3 && terminal[21] == 2, "terminal payload");
        byte[] shortTerminal = new byte[MinigameAuthorityWire.HeaderSize];
        Array.Copy(terminal, shortTerminal, shortTerminal.Length);
        Check(!MinigameAuthorityWire.Valid(shortTerminal, WireProtocol.Revision), "short terminal refused at boundary");

        MinigameAuthorityState authority = new MinigameAuthorityState();
        byte[] slots = { 0, 1, 2, 3 };
        Check(authority.BeginPunchout(slots, slots.Length, 0), "punchout starts");
        Check(authority.ControllerSlot == 0 && authority.ConnectedMask == 15
            && authority.SpectatorMask == 14, "initial controller and roster");
        authority.ApplyPhase(1);
        Check(authority.Phase == 1 && authority.ControllerSlot == 0, "raw phase zero keeps first controller");
        Check(authority.AdvanceController(slots, slots.Length, 2), "raw phase one advances controller");
        Check(authority.ControllerSlot == 1 && authority.Phase == 2 && authority.ConnectedMask == 15,
            "raw phase one maps to wire phase two");
        Check(authority.AdvanceController(slots, slots.Length, 3), "raw phase two advances controller");
        Check(authority.ControllerSlot == 2 && authority.Phase == 3 && authority.ConnectedMask == 15,
            "raw phase two maps to wire phase three");

        Check(WireProtocol.CompatibilityRevision >= 350, "compatibility revision includes parallel punchout");
        byte[] pStart = MinigameAuthorityWire.BuildParallelStart(14, WireProtocol.Revision, 7, 15,
            MinigameAuthorityWire.StartFlagCoopCultist);
        Check(MinigameAuthorityWire.Valid(pStart, WireProtocol.Revision) && pStart.Length == 24,
            "parallel start packet size and validation");
        byte readSid, readMask, readFlags;
        MinigameAuthorityWire.ReadParallelStart(pStart, out readSid, out readMask, out readFlags);
        Check(readSid == 7 && readMask == 15 && readFlags == MinigameAuthorityWire.StartFlagCoopCultist,
            "parallel start roundtrip");
        byte[] badStart = (byte[])pStart.Clone();
        badStart[16] = 0;
        Check(!MinigameAuthorityWire.Valid(badStart, WireProtocol.Revision), "session id zero rejected");

        ParallelPunchoutReport report = new ParallelPunchoutReport
        {
            SessionId = 7,
            Slot = 2,
            Flags = MinigameAuthorityWire.ReportFlagFinished,
            Outcome = MinigameOutcome.PunchoutWin,
            Phase = 2,
            HealthPct = 75,
            KeysDropped = 6,
            Rewards = new[] { 101, 565, 202 },
        };
        byte[] pReport = MinigameAuthorityWire.BuildParallelReport(15, WireProtocol.Revision, report);
        Check(MinigameAuthorityWire.Valid(pReport, WireProtocol.Revision) && pReport.Length == 56,
            "parallel report packet valid");
        ParallelPunchoutReport readReport = MinigameAuthorityWire.ReadParallelReport(pReport);
        Check(readReport.SessionId == 7 && readReport.Slot == 2 && readReport.KeysDropped == 6
            && readReport.Rewards.Length == 3 && readReport.Rewards[1] == 565,
            "parallel report roundtrip");
        byte[] badKeysReport = (byte[])pReport.Clone();
        badKeysReport[22] = 7;
        Check(!MinigameAuthorityWire.Valid(badKeysReport, WireProtocol.Revision), "keys > 6 rejected");

        ParallelPunchoutState pState = new ParallelPunchoutState();
        byte[] pSlots = { 0, 1, 2 };
        Check(pState.Begin(7, pSlots, 3) && !pState.AllDone, "parallel state begins with 3 players");
        pState.ApplyReport(0, 7, true, false, MinigameOutcome.PunchoutLose, 1, 0, 2, new[] { 565, 565, 11 });
        Check(!pState.AllDone, "host finished alone still waits for clients");
        pState.ApplyReport(1, 7, true, false, MinigameOutcome.PunchoutWin, 2, 80, 6,
            new[] { 565, 565, 565, 565, 99 });
        pState.ApplyReport(1, 7, true, false, MinigameOutcome.PunchoutLose, 0, 0, 0, null);
        pState.PruneDisconnected(3);
        Check(pState.AllDone, "disconnecting slot 2 marks absent slot finished");
        ParallelPunchoutTerminal team = pState.ComputeTerminal();
        Check(team.TeamOutcome == MinigameOutcome.PunchoutWin && team.WinnerSlot == 1
            && team.TeamKeys == 6 && team.DoneMask == 7 && team.WinMask == 2
            && (team.Flags & MinigameAuthorityWire.TerminalFlagPlaceWonNpc) != 0,
            "parallel team aggregation takes winning slot and max 6 keys");
        int glassCount = 0;
        for (int r = 0; team.Rewards != null && r < team.Rewards.Length; r++)
            if (team.Rewards[r] == MinigameAuthorityWire.GlassGuonStoneId) glassCount++;
        Check(glassCount <= MinigameAuthorityWire.ParallelGlassGuonCap,
            "pooled rewards enforce max 3 glass guon stones");

        byte[] pStatus = MinigameAuthorityWire.BuildParallelStatus(16, WireProtocol.Revision, pState.BuildStatus());
        Check(MinigameAuthorityWire.Valid(pStatus, WireProtocol.Revision) && pStatus.Length == 40,
            "parallel status roundtrip");
        byte[] pTerm = MinigameAuthorityWire.BuildParallelTerminal(17, WireProtocol.Revision, team);
        Check(MinigameAuthorityWire.Valid(pTerm, WireProtocol.Revision) && pTerm.Length == 56,
            "parallel terminal packet valid");
        ParallelPunchoutTerminal readTerm = MinigameAuthorityWire.ReadParallelTerminal(pTerm);
        Check(readTerm.TeamKeys == 6 && readTerm.WinnerSlot == 1
            && readTerm.Rewards.Length == team.Rewards.Length, "parallel terminal roundtrip");

        ParallelPunchoutState timeoutState = new ParallelPunchoutState();
        timeoutState.Begin(8, new byte[] { 0, 1 }, 2);
        timeoutState.ApplyReport(0, 8, true, false, MinigameOutcome.PunchoutWin, 2, 100, 4, null);
        Check(!timeoutState.ExpireTimedOut(100f, 180f, 135f) && !timeoutState.AllDone,
            "does not prematurely timeout before limit");
        Check(timeoutState.ExpireTimedOut(40f, 180f, 135f) && timeoutState.AllDone,
            "timeout expires stuck peer so party never softlocks");

        ParallelPunchoutState liveState = new ParallelPunchoutState();
        liveState.Begin(9, new byte[] { 0, 1, 2 }, 3);
        liveState.ApplyReport(0, 9, true, false, MinigameOutcome.PunchoutWin, 2, 100, 4, null);
        bool liveExpired = false;
        for (int second = 0; second < 300; second++)
        {
            liveState.ApplyReport(1, 9, false, false, MinigameOutcome.None, 0, 100, 0, null);
            liveState.ApplyReport(2, 9, false, false, MinigameOutcome.None, 0, 100, 0, null);
            liveExpired |= liveState.ExpireTimedOut(1f, 180f, 135f);
        }
        Check(!liveExpired && !liveState.AllDone && liveState.BuildStatus().DoneMask == 1,
            "unchanged live reports keep tutorial or paused clients active beyond both wall-clock limits");
        liveState.ApplyReport(1, 9, true, false, MinigameOutcome.PunchoutLose, 0, 0, 2, null);
        Check(!liveState.AllDone, "finishing one live client still waits for the other paused client");
        liveState.ApplyReport(2, 9, true, false, MinigameOutcome.PunchoutWin, 2, 100, 6, new[] { 99 });
        Check(liveState.AllDone && liveState.ComputeTerminal().TeamKeys == 6,
            "late tutorial completion retains the native six-key result");

        ParallelPunchoutState mixedState = new ParallelPunchoutState();
        mixedState.Begin(10, new byte[] { 0, 1, 2 }, 3);
        mixedState.ApplyReport(0, 10, true, false, MinigameOutcome.PunchoutWin, 2, 100, 3, null);
        bool mixedExpiredEarly = false;
        for (int second = 0; second < 134; second++)
        {
            mixedState.ApplyReport(1, 10, false, false, MinigameOutcome.None, 0, 100, 0, null);
            mixedExpiredEarly |= mixedState.ExpireTimedOut(1f, 180f, 135f);
        }
        Check(!mixedExpiredEarly, "silent peer remains within the existing first-finish grace");
        mixedState.ApplyReport(1, 10, false, false, MinigameOutcome.None, 0, 100, 0, null);
        Check(mixedState.ExpireTimedOut(1f, 180f, 135f)
            && mixedState.BuildStatus().DoneMask == 5 && !mixedState.AllDone,
            "only the silent seat times out while a reporting seat keeps fighting");
        Check(!mixedState.ExpireTimedOut(133f, 180f, 135f),
            "formerly live seat retains its own full silence allowance");
        Check(!mixedState.ApplyReport(1, 9, false, false, MinigameOutcome.None, 0, 100, 0, null),
            "wrong session cannot renew a live seat");
        Check(mixedState.ExpireTimedOut(1f, 180f, 135f) && mixedState.AllDone,
            "formerly live seat still expires after its own reports stop");

        ParallelPunchoutState noFinishState = new ParallelPunchoutState();
        noFinishState.Begin(11, new byte[] { 0, 1 }, 2);
        bool noFinishExpired = false;
        for (int second = 0; second < 180; second++)
        {
            noFinishState.ApplyReport(0, 11, false, false, MinigameOutcome.None, 0, 100, 0, null);
            noFinishExpired |= noFinishState.ExpireTimedOut(1f, 180f, 135f);
        }
        Check(noFinishExpired && noFinishState.BuildStatus().DoneMask == 2 && !noFinishState.AllDone,
            "initial no-report timeout expires only the absent seat, not the local tutorial");
        noFinishState.Reset();
        noFinishState.Begin(12, new byte[] { 0, 1 }, 2);
        Check(!noFinishState.ExpireTimedOut(179f, 180f, 135f) && !noFinishState.AllDone,
            "new session resets each seat silence timer");
        Check(noFinishState.ExpireTimedOut(1f, 180f, 135f) && noFinishState.AllDone,
            "unchanged initial silence limit remains 180 seconds");

        ParallelPunchoutState lateFinishState = new ParallelPunchoutState();
        lateFinishState.Begin(13, new byte[] { 0, 1 }, 2);
        lateFinishState.ExpireTimedOut(170f, 180f, 135f);
        lateFinishState.ApplyReport(0, 13, true, false, MinigameOutcome.PunchoutWin, 2, 100, 4, null);
        Check(!lateFinishState.ExpireTimedOut(9f, 180f, 135f) && !lateFinishState.AllDone,
            "first finisher does not retroactively count preceding silence against the shorter grace");
        Check(lateFinishState.ExpireTimedOut(1f, 180f, 135f) && lateFinishState.AllDone,
            "late first finish still respects the existing initial silence deadline");

        Console.WriteLine("MINIGAME_AUTHORITY_WIRE PASS checks=" + checks);
    }
}
