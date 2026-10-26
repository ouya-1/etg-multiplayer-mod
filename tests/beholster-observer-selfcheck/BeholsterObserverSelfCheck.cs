// Offline synthetic-frame self-check for issue 82 Beholster observer summary contract.
// It does not load Unity, the game, or a native window. The observer summary contract
// is extracted verbatim from the fixture observer by test_beholster_observer_offline.ps1.
using System;
using System.Collections.Generic;

public static class BeholsterObserverSelfCheck
{
    private static int checks;
    private static int fields;
    private static int phaseAbsent;
    private static int negativeControls;
    private static readonly List<string> failures = new List<string>();

    public static int Main()
    {
        // Synthetic frame sequence: five offline phases, no native execution.
        BeholsterObservationSummaryValues values = new BeholsterObservationSummaryValues();
        values.IntroPhasePresent = true;
        values.IntroSeen = 1;
        values.IntroStartFrame = 10;
        values.IntroEndFrame = 30;
        values.ClientPhases = 4;
        values.ClientIntroSprites = 4;
        values.HostBodyClip = "intro_body";
        values.ClientBodyClip = "intro_client";
        values.HostEyeClip = "eye";
        values.ClientEyeClip = "eye_client";
        values.HostEyeSeen = 1;
        values.HostPupilSeen = 1;
        values.CombatPhasePresent = true;
        values.HostTentaclesFirst = 6;
        values.HostTentaclesMax = 6;
        values.HostGunsMax = 6;
        values.HostGunsVisibleMax = 6;
        values.HostGunsAttachedMax = 6;
        values.ClientPartsFirst = 14;
        values.ClientPartsMax = 14;
        values.ClientTentaclesMax = 6;
        values.ClientBodyPathsMax = 6;
        values.ClientGunPathsMax = 6;
        values.ClientGunsAttachedMax = 6;
        values.ClientGunsMax = 6;
        values.ClientVisibleMax = 14;
        values.TransitionPhasePresent = true;
        values.HostLaserStart = 1;
        values.HostLaserStop = 1;
        values.HostBeam = 1;
        values.HostLaserEdges = 3;
        values.ClientChargeStart = 1;
        values.ClientChargeStop = 1;
        values.ClientChargeEdges = 2;
        values.ClientChargeViewsMax = 1;
        values.ClientChargePartsMax = 2;
        values.ClientChargeVisibleMax = 2;
        values.DeathPhasePresent = true;
        values.HostDeath = 1;
        values.ClientDeath = 1;
        values.HostTentaclesAtDeath = 6;
        values.HostGunsAtDeath = 6;
        values.HostEyeAtDeath = 0;
        values.HostPupilAtDeath = 0;
        values.ClientPartsAtDeath = 0;
        values.ClientMapPartsAtDeath = 0;
        values.ClientVisibleAtDeath = 0;
        values.ExitPhasePresent = true;
        values.HostRetired = 1;
        values.ClientRetired = 1;
        values.BarVisible = 0;
        values.HostMapRetired = "hostRetired map=0";
        values.ClientMapRetired = "clientRetired map=0";
        values.Samples = 17;

        string[] actual = BeholsterObservationSummary.Build(values);
        Check("N1", actual[0], new string[] {
            "intro seen=1", "start=10", "end=30", "clientPhases=4", "clientIntroSprites=4",
            "hostBodyClip=intro_body", "clientBodyClip=intro_client", "hostEyeClip=eye",
            "clientEyeClip=eye_client", "hostEyeSeen=1", "hostPupilSeen=1" });
        Check("N2", actual[1], new string[] {
            "hostTentacles first=6", "max=6", "hostGuns=6", "hostGunsVisible=6",
            "hostGunsAttached=6", "clientParts first=14", "max=14", "clientTentacles=6",
            "clientBodyPaths=6", "clientGunPaths=6", "clientGunsAttached=6", "clientGuns=6",
            "clientVisible=14" });
        Check("N3", actual[2], new string[] {
            "hostLaserStart=1", "hostLaserStop=1", "hostBeam=1", "hostLaserEdges=3",
            "clientChargeStart=1", "clientChargeStop=1", "clientChargeEdges=2",
            "clientChargeViews=1", "clientChargeParts=2", "clientChargeVisible=2" });
        Check("N4", actual[3], new string[] {
            "hostDeath=1", "hostTentaclesAtDeath=6", "hostGunsAtDeath=6", "hostEyeAtDeath=0",
            "hostPupilAtDeath=0", "clientDeath=1", "clientDrawnAtDeath=0",
            "clientMapPartsAtDeath=0", "clientVisibleAtDeath=0" });
        Check("N5", actual[4], new string[] {
            "hostRetired=1", "clientRetired=1", "barVisible=0", "hostMapRetired=hostRetired map=0",
            "clientMapRetired=clientRetired map=0", "samples=17" });

        // Phase-absent is the only permitted empty form; not-implemented is never printed.
        BeholsterObservationSummaryValues absent = new BeholsterObservationSummaryValues();
        absent.IntroPhasePresent = false;
        absent.CombatPhasePresent = false;
        absent.TransitionPhasePresent = false;
        absent.DeathPhasePresent = false;
        absent.ExitPhasePresent = false;
        string[] empty = BeholsterObservationSummary.Build(absent);
        for (int i = 0; i < empty.Length; i++)
        {
            checks++;
            phaseAbsent++;
            if (empty[i] == null || !empty[i].StartsWith("unobserved(phase-absent:", StringComparison.Ordinal))
                Fail("phase-absent N" + (i + 1) + " got=" + empty[i]);
        }

        // Negative controls: missing/invalid inputs must be explicit errors, not silent zero.
        Negative("missing-complete", MissingComplete(), "missing observation fields");
        Negative("not-implemented", NotImplemented(), "not-implemented");
        Negative("missing-N1-clip", MissingN1Clip(), "missing observation field: N1.hostBodyClip");
        Negative("missing-N5-map", MissingN5Map(), "missing observation field: N5.hostMapRetired");

        string verdict = failures.Count == 0 ? "PASS" : "FAIL";
        Console.WriteLine("OBSERVER_SELFCHECK " + verdict + " checked=" + checks.ToString() + " failed=[" + string.Join(",", failures.ToArray()) + "]");
        Console.WriteLine("frames=5 fields=" + fields.ToString() + " phaseAbsent=" + phaseAbsent.ToString() + " negativeControls=" + negativeControls.ToString());
        return failures.Count == 0 ? 0 : 1;
    }

    private static void Check(string cell, string text, string[] expected)
    {
        for (int i = 0; i < expected.Length; i++)
        {
            checks++;
            fields++;
            if (text == null || text.IndexOf(expected[i], StringComparison.Ordinal) < 0)
                Fail(cell + " missing=" + expected[i] + " got=" + (text == null ? "null" : text));
        }
    }

    private static void Negative(string name, BeholsterObservationSummaryValues values, string expected)
    {
        checks++;
        negativeControls++;
        try
        {
            BeholsterObservationSummary.Build(values);
            Fail(name + " did not throw");
        }
        catch (InvalidOperationException error)
        {
            if (error.Message.IndexOf(expected, StringComparison.Ordinal) < 0)
                Fail(name + " wrong error=" + error.Message);
            else
                Console.WriteLine("negative " + name + " -> " + error.GetType().Name + ":" + error.Message);
        }
        catch (Exception error)
        {
            Fail(name + " wrong exception=" + error.GetType().Name + ":" + error.Message);
        }
    }

    private static BeholsterObservationSummaryValues MissingComplete()
    {
        BeholsterObservationSummaryValues v = Full();
        v.Complete = false;
        return v;
    }

    private static BeholsterObservationSummaryValues NotImplemented()
    {
        BeholsterObservationSummaryValues v = Full();
        v.Implemented = false;
        return v;
    }

    private static BeholsterObservationSummaryValues MissingN1Clip()
    {
        BeholsterObservationSummaryValues v = Full();
        v.HostBodyClip = null;
        return v;
    }

    private static BeholsterObservationSummaryValues MissingN5Map()
    {
        BeholsterObservationSummaryValues v = Full();
        v.HostMapRetired = "";
        return v;
    }

    private static BeholsterObservationSummaryValues Full()
    {
        BeholsterObservationSummaryValues v = new BeholsterObservationSummaryValues();
        v.IntroPhasePresent = true;
        v.CombatPhasePresent = true;
        v.TransitionPhasePresent = true;
        v.DeathPhasePresent = true;
        v.ExitPhasePresent = true;
        v.HostMapRetired = "hostRetired map=0";
        v.ClientMapRetired = "clientRetired map=0";
        return v;
    }

    private static void Fail(string message)
    {
        if (!failures.Contains(message)) failures.Add(message);
    }
}