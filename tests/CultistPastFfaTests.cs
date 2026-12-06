using System;
using System.IO;
using EtgMultiplayer;

public static class CultistPastFfaTests
{
    private static int passed;
    private static int failed;

    private static void Check(bool cond, string name)
    {
        if (!cond) throw new Exception("Assertion failed: " + name);
    }

    private static void Run(string name, Action body)
    {
        try
        {
            body();
            passed++;
            Console.WriteLine("PASS " + name);
        }
        catch (Exception ex)
        {
            failed++;
            Console.WriteLine("FAIL " + name + ": " + ex.Message);
        }
    }

    public static int Main(string[] args)
    {
        string repoRoot = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();

        Run("sequential-past-queue-ordering", () =>
        {
            // Cultist exempt from Past Bullet, max 1 fs_coop strictly at queue tail.
            CoopPastDuelRules.SequentialPastCandidate[] raw = new[]
            {
                new CoopPastDuelRules.SequentialPastCandidate { Slot = 0, CharacterIdentity = 7, HoldsPastBullet = false, IsCoopPast = true, Scene = "fs_coop" },
                new CoopPastDuelRules.SequentialPastCandidate { Slot = 1, CharacterIdentity = 0, HoldsPastBullet = true, IsCoopPast = false, Scene = "fs_pilot" },
                new CoopPastDuelRules.SequentialPastCandidate { Slot = 2, CharacterIdentity = 7, HoldsPastBullet = true, IsCoopPast = true, Scene = "fs_coop" },
                new CoopPastDuelRules.SequentialPastCandidate { Slot = 3, CharacterIdentity = 5, HoldsPastBullet = true, IsCoopPast = false, Scene = "fs_robot" }
            };
            CoopPastDuelRules.SequentialPastCandidate[] ordered = CoopPastDuelRules.OrderSequentialPastQueue(raw);
            Check(ordered.Length == 3, "deduplicated length should be 3");
            Check(ordered[0].Scene == "fs_pilot" && ordered[0].Slot == 1, "first non-cultist bullet holder");
            Check(ordered[1].Scene == "fs_robot" && ordered[1].Slot == 3, "second non-cultist bullet holder");
            Check(ordered[2].Scene == "fs_coop" && ordered[2].IsCoopPast, "fs_coop strictly at tail");

            // Bulletless non-Cultist host + Cultist client -> only fs_coop
            CoopPastDuelRules.SequentialPastCandidate[] raw2 = new[]
            {
                new CoopPastDuelRules.SequentialPastCandidate { Slot = 0, CharacterIdentity = 0, HoldsPastBullet = false, IsCoopPast = false, Scene = "fs_pilot" },
                new CoopPastDuelRules.SequentialPastCandidate { Slot = 1, CharacterIdentity = 7, HoldsPastBullet = false, IsCoopPast = true, Scene = "fs_coop" }
            };
            CoopPastDuelRules.SequentialPastCandidate[] ordered2 = CoopPastDuelRules.OrderSequentialPastQueue(raw2);
            Check(ordered2.Length == 1 && ordered2[0].Scene == "fs_coop", "bulletless host + cultist client queues fs_coop");
        });

        Run("bullet-coop-past-fallback-gun", () =>
        {
            Check(CoopPastDuelRules.ResolveBulletCoopPastFallbackGunId(true, 8, 0, false, new[] { 417 }, new[] { 813 }) == -1, "Bullet starts unarmed in fs_coop");
            Check(CoopPastDuelRules.ResolveBulletCoopPastFallbackGunId(true, 8, 0, true, new[] { 417 }, new[] { 813 }) == -1, "Alt Bullet starts unarmed in fs_coop");
            Check(CoopPastDuelRules.ResolveBulletCoopPastFallbackGunId(false, 8, 0, false, new[] { 417 }, new[] { 813 }) == -1, "never outside fs_coop");
            Check(CoopPastDuelRules.ResolveBulletCoopPastFallbackGunId(true, 8, 1, false, new[] { 417 }, new[] { 813 }) == -1, "never when gun already present");
            Check(CoopPastDuelRules.ResolveBulletCoopPastFallbackGunId(true, 6, 0, false, new[] { 99 }, null) == -1, "never for Guide (6)");
            Check(CoopPastDuelRules.ResolveBulletCoopPastFallbackGunId(true, 0, 0, false, new[] { 89 }, null) == -1, "never for Pilot (0)");
        });

        Run("number-two-duel-suppression", () =>
        {
            Check(CoopPastDuelRules.ShouldSuppressNumberTwoTeamWipe(true), "suppressed during active duel");
            Check(!CoopPastDuelRules.ShouldSuppressNumberTwoTeamWipe(false), "not suppressed outside duel");
        });

        Run("ffa-wire-roundtrip-and-validation", () =>
        {
            byte rev = 255;
            byte[] state = CoopPastDuelWire.BuildState(10u, 1, 0x0F, 0x0F, 0x0F,
                CoopPastDuelWire.PhaseFight, CoopPastDuelWire.NoSlot, 0, 0, CoopPastDuelWire.NoSlot, 0, rev);
            Check(state != null && state.Length == CoopPastDuelWire.Size, "4P state build");
            CoopPastDuelWire.Packet pkt;
            Check(CoopPastDuelWire.TryRead(state, rev, out pkt), "4P state read");
            Check(pkt.AliveMask == 0x0F && pkt.ParticipantMask == 0x0F && pkt.SpectatorMask == 0x00, "4P masks match");

            byte[] hit = CoopPastDuelWire.BuildHit(11u, 1, 0x0D, 0x0F, 0x0F, 0, 2, 77u, 0.5f, 0, 1f, 0f, 3f, 4f,
                CoopPastDuelWire.AttackBeam, 5u, rev);
            Check(hit != null && CoopPastDuelWire.TryRead(hit, rev, out pkt), "beam hit roundtrip");
            Check(pkt.AttackKind == CoopPastDuelWire.AttackBeam && pkt.HitStep == 5u && pkt.SpectatorMask == 0x02, "beam hit fields");

            byte[] atk = CoopPastDuelWire.BuildAttack(12u, 1, 3, 0, 88u, 0.5f, 0, -1f, 0f, 1f, 2f,
                CoopPastDuelWire.AttackMelee, 0u, rev);
            Check(atk != null && CoopPastDuelWire.TryRead(atk, rev, out pkt), "melee attack uplink roundtrip");
            Check(pkt.Kind == CoopPastDuelWire.KindAttack && pkt.Attacker == 3 && pkt.Target == 0, "attack uplink fields");

            byte[] dlg = CoopPastDuelWire.BuildDialogueAdvance(13u, 1, CoopPastDuelWire.PhaseOutro, 1, 2, rev);
            Check(dlg != null && CoopPastDuelWire.TryRead(dlg, rev, out pkt), "dialogue advance uplink roundtrip");
            Check(pkt.Kind == CoopPastDuelWire.KindDialogueAdvance && pkt.DialogueStep == 1 && pkt.Attacker == 2, "dialogue fields");

            // Invalid: aliveMask bit outside participantMask
            Check(CoopPastDuelWire.BuildState(14u, 1, 0x0F, 0x07, 0x0F, CoopPastDuelWire.PhaseFight, CoopPastDuelWire.NoSlot, 0, 0, CoopPastDuelWire.NoSlot, 0, rev) == null,
                "reject alive outside participantMask");
            // Invalid: attacker == target
            Check(CoopPastDuelWire.BuildHit(15u, 1, 0x0F, 0x0F, 0x0F, 1, 1, 10u, 0.5f, 0, 1f, 0f, 0f, 0f, 0, 0u, rev) == null,
                "reject self-hit");
        });

        Run("multi-target-segment-t-ordering", () =>
        {
            float tNear, tMid, tFar;
            Check(CoopPastDuelRules.SegmentHitsBoxT(0f, 0f, 10f, 0f, 2f, 0f, 0.5f, 0.5f, out tNear), "hit near");
            Check(CoopPastDuelRules.SegmentHitsBoxT(0f, 0f, 10f, 0f, 5f, 0f, 0.5f, 0.5f, out tMid), "hit mid");
            Check(CoopPastDuelRules.SegmentHitsBoxT(0f, 0f, 10f, 0f, 8f, 0f, 0.5f, 0.5f, out tFar), "hit far");
            Check(tNear < tMid && tMid < tFar, "strictly near-to-far t ordering");
        });

        Run("batch-adjudication-and-overtime-isolation", () =>
        {
            int winner;
            byte overtimeMask;
            // 3P fight: P0 already dead earlier (spectator), batchStartAliveMask = {P1, P2} (0x06), both die in same batch -> overtime resets ONLY 0x06.
            CoopPastDuelRules.DuelBatchDecision d1 = CoopPastDuelRules.EvaluateDuelBatchOutcome(0x06, 0x00, false, out winner, out overtimeMask);
            Check(d1 == CoopPastDuelRules.DuelBatchDecision.StartOvertime, "same-batch all-dead triggers overtime");
            Check(overtimeMask == 0x06 && !CoopPastDuelRules.IsSlotInMask(overtimeMask, 0), "prior spectator P0 NOT revived");

            // 1 survivor -> DeclareWinner
            CoopPastDuelRules.DuelBatchDecision d2 = CoopPastDuelRules.EvaluateDuelBatchOutcome(0x07, 0x04, false, out winner, out overtimeMask);
            Check(d2 == CoopPastDuelRules.DuelBatchDecision.DeclareWinner && winner == 2, "P2 wins");

            // All remaining departed -> AbortNoParticipants
            CoopPastDuelRules.DuelBatchDecision d3 = CoopPastDuelRules.EvaluateDuelBatchOutcome(0x03, 0x00, true, out winner, out overtimeMask);
            Check(d3 == CoopPastDuelRules.DuelBatchDecision.AbortNoParticipants, "all departed aborts");

            // Terminal candidate hard timeout
            Check(!CoopPastDuelRules.TerminalCandidateExpired(10.35f, 10.40f), "before deadline");
            Check(CoopPastDuelRules.TerminalCandidateExpired(10.40f, 10.40f), "at deadline");
        });

        Run("dialogue-speaker-priority-and-rewards", () =>
        {
            Check(CoopPastDuelRules.CanAdvanceDialogue(2, 2, true, 1f, 20f), "speaker can advance");
            Check(!CoopPastDuelRules.CanAdvanceDialogue(0, 2, true, 5f, 20f), "host cannot override connected speaker before 20s");
            Check(CoopPastDuelRules.CanAdvanceDialogue(0, 2, true, 20f, 20f), "host can advance after 20s fallback");
            Check(CoopPastDuelRules.CanAdvanceDialogue(0, 2, false, 0.5f, 20f), "host takes over immediately when speaker disconnected");

            Check(CoopPastDuelRules.ShouldGrantCultistAltCostume(true, true), "winning Cultist gets alt costume");
            Check(!CoopPastDuelRules.ShouldGrantCultistAltCostume(true, false), "winning non-Cultist does not get Cultist alt costume");
            Check(!CoopPastDuelRules.ShouldGrantCultistAltCostume(false, true), "losing Cultist does not get alt costume");
        });

        Run("phase-b-source-wiring-contracts", () =>
        {
            string protocol = File.ReadAllText(Path.Combine(repoRoot, "src", "EtgMultiplayerProtocol.cs"));
            Check(protocol.Contains("public const int CompatibilityRevision = 392;"), "CompatibilityRevision == 392");
            Check(protocol.Contains("public const byte Revision = 255;"), "WireProtocol.Revision == 255");

            string mod = File.ReadAllText(Path.Combine(repoRoot, "src", "EtgMultiplayerMod.cs"));
            Check(mod.Contains("public const string PluginVersion = \"0.392."), "PluginVersion in 0.392.x");

            string duel = File.ReadAllText(Path.Combine(repoRoot, "src", "EtgMultiplayerCoopPastDuel.cs"));
            Check(duel.Contains("WriteLocalCoopPastArrivalFlags()"), "local arrival flags write");
            Check(!duel.Contains("ForcePlayerBlankable = true"), "never sets ForcePlayerBlankable=true");
            Check(duel.Contains("DebrisObject.SRB_Pits") && duel.Contains("ShouldReallyFall"), "custom pit collider safety check");
            Check(duel.Contains("AlignCoopLivesAfterDuelExit"), "align life.deaths & revivedDeaths on exit");
            Check(duel.Contains("WaitCoopPastRewardsThenExitCR"), "3s exit confirmation budget");
            Check(duel.Contains("float aimAngle = __instance.CurrentAngle;"), "sword arc uses Gun.CurrentAngle");
            Check(duel.Contains("TriggerRemoteHurtPresentation("), "duel hit triggers remote hurt presentation");

            string floors = File.ReadAllText(Path.Combine(repoRoot, "src", "EtgMultiplayerFloors.cs"));
            Check(floors.Contains("FoyerGungeonDoorTriggeredPrefix"), "FoyerGungeonDoor.OnTriggered intercepted");
            Check(floors.Contains("HandleDarkSoulsHollowTransition(false)") && floors.Contains("CursedMaximum = float.MaxValue"), "Gun Soul hollow cleanup");

            string lifecycle = File.ReadAllText(Path.Combine(repoRoot, "src", "EtgMultiplayerLifecycle.cs"));
            Check(lifecycle.Contains("if (plugin.CoopPastDuelActive()) return false;"), "CoopGameOverPrefix isolated");
            Check(lifecycle.Contains("|| CoopPastDuelActive())"), "TickTeamWipeRelease isolated");

            string vitals = File.ReadAllText(Path.Combine(repoRoot, "src", "EtgMultiplayerVitals.cs"));
            Check(vitals.Contains("if (!CoopPastDuelActive())") && vitals.Contains("&& !CoopPastDuelActive()"), "both ObserveCoopVitals sites isolated");

            string pastScene = File.ReadAllText(Path.Combine(repoRoot, "src", "EtgMultiplayerPastScene.cs"));
            Check(pastScene.Contains("!CoopPastDuelFinalDialogueOrCreditsActive()"), "hostDeadNonArk exempted for fs_coop outro/credits");

            string world = File.ReadAllText(Path.Combine(repoRoot, "src", "EtgMultiplayerWorld.cs"));
            Check(world.Contains("HandleCoopPastDuelUplink(packet, connection)"), "0xFB uplink routed in HandleClientWorldPacket");

            string bossFlag = File.ReadAllText(Path.Combine(repoRoot, "src", "EtgMultiplayerBossFlagProgress.cs"));
            Check(bossFlag.Contains("CoopPastCultistRewardProgress = 12") && bossFlag.Contains("GameStatsManager.Save()"), "0xE9 kind 12 Save-gated ACK");
        });

        Console.WriteLine("SUMMARY " + (failed == 0 ? "PASS" : "FAIL") + " passed=" + passed + " failed=" + failed);
        return failed == 0 ? 0 : 1;
    }
}
