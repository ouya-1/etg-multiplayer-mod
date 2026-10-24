// #80 compliant named Boss fixture: the real floor-1 GatlingGullRoom05 room entry.
// Read-only observation of the boss's own native entrance and retirement objects. This driver never
// triggers the intro, never spawns or moves an actor, never damages the boss and never sets PASS: it
// publishes bounded samples into the shared observation (N1..N5) so a native window carries real
// numbers instead of the template stub. The shared fixture owns elevator, gathering, original
// character combat, native damage and the HealthHaver lifecycle; none of those paths are replaced.
//
// The Unity-free half of this file (GullRoomSample / GullRoomAccumulator / GullRoomFacts /
// GullRoomObservationComposer) is extracted verbatim by tests/fixtures/boss-presentation-gull-room/
// observation-gate.ps1 and driven offline with synthetic frame sequences, so every field has a
// minimum synthetic case plus negative controls before any native window is opened.
using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string GullRoomTestId = "boss-presentation-gull-room";
    // Bounded by the fixture's own observationSeconds (240 s). The loop also stops once the boss has
    // retired and the native outro burst was seen on this end, so a window never hangs on a sample.
    private const float GullRoomBudgetSeconds = 240f;
    private static readonly BossPresentationFixtureObservation GatlingGullObservation = new BossPresentationFixtureObservation();

    // ================= pure-observer:begin (extracted by observation-gate.ps1) =================
    // Rules for this block: no UnityEngine / Dungeonator types, no I/O, no statics with state. Every
    // field text is either a measured value or an explicit "phase-absent" marker. The marker
    // "not-implemented" is forbidden here and asserted absent by the gate.
    internal struct GullRoomSample
    {
        public bool bossPresent;        // false = the boss object is gone on this end
        public int phase;               // -1 = not readable this frame
        public bool running;            // GatlingGullIntroDoer.m_isRunning
        public bool phaseComplete;      // GatlingGullIntroDoer.m_phaseComplete
        public int feathersExpected;    // -1 = not readable
        public int animatorCount;       // -1 = not readable
        public bool gullAnimatorEnabled;
        public bool shadowEnabled;
        public bool gunActive;
        public bool outroPresent;
        public int crowCount;           // -1 = outro/crow list not readable
        public string featherVfx;
        public string featherDebris;
        public string gullClip;
        public string crowVfx;
    }

    internal struct GullRoomFacts
    {
        public int samples;
        public int phaseMin;
        public int phaseMax;
        public int runFrames;
        public bool runningSeen;
        public bool endedSeen;
        public int feathersExpected;
        public int animatorCount;
        public bool gullAnimatorEnabled;
        public bool shadowEnabled;
        public bool gunActive;
        public bool outroSeen;
        public bool bossRetired;
        public int crowMax;
        public int phaseRegressions;
        public string featherVfx;
        public string featherDebris;
        public string gullClip;
        public string crowVfx;
    }

    internal sealed class GullRoomAccumulator
    {
        internal int Samples;
        internal int PhaseMin = -1;
        internal int PhaseMax = -1;
        internal int RunFrames;
        internal bool RunningSeen;
        internal bool EndedSeen;
        internal int FeathersExpected = -1;
        internal int AnimatorCount = -1;
        internal bool GullAnimatorEnabled;
        internal bool ShadowEnabled;
        internal bool GunActive;
        internal bool OutroSeen;
        internal bool BossRetired;
        internal int CrowMax = -1;
        internal int PhaseRegressions;
        internal string FeatherVfx = "-";
        internal string FeatherDebris = "-";
        internal string GullClip = "-";
        internal string CrowVfx = "-";
        private readonly List<string> problems = new List<string>();

        internal IList<string> Problems { get { return problems; } }

        internal void Accept(GullRoomSample sample)
        {
            if (!sample.bossPresent)
            {
                if (Samples == 0) { problems.Add("sample-without-boss"); return; }
                BossRetired = true;
                return;
            }
            if (BossRetired) problems.Add("sample-after-retire");
            Samples++;
            if (sample.phase >= 0)
            {
                if (PhaseMin < 0 || sample.phase < PhaseMin) PhaseMin = sample.phase;
                if (sample.phase > PhaseMax) PhaseMax = sample.phase;
                if (sample.phase < PhaseMax - 1 && !sample.running) PhaseRegressions++;
            }
            if (sample.running)
            {
                RunFrames++;
                RunningSeen = true;
            }
            else if (RunningSeen && sample.phaseComplete && RunFrames > 5)
            {
                EndedSeen = true;
            }
            if (sample.feathersExpected >= 0 && FeathersExpected < 0) FeathersExpected = sample.feathersExpected;
            if (sample.animatorCount >= 0 && sample.animatorCount > AnimatorCount) AnimatorCount = sample.animatorCount;
            if (sample.gullAnimatorEnabled) GullAnimatorEnabled = true;
            if (sample.shadowEnabled) ShadowEnabled = true;
            if (sample.gunActive) GunActive = true;
            if (!GullRoomText.IsDash(sample.featherVfx)) FeatherVfx = sample.featherVfx;
            if (!GullRoomText.IsDash(sample.featherDebris)) FeatherDebris = sample.featherDebris;
            if (!GullRoomText.IsDash(sample.gullClip)) GullClip = sample.gullClip;
            if (sample.outroPresent || sample.crowCount >= 0)
            {
                OutroSeen = true;
                if (!GullRoomText.IsDash(sample.crowVfx)) CrowVfx = sample.crowVfx;
                if (sample.crowCount > CrowMax) CrowMax = sample.crowCount;
            }
        }

        internal void Retire()
        {
            if (Samples > 0) BossRetired = true;
        }

        internal GullRoomFacts Snapshot()
        {
            GullRoomFacts facts = new GullRoomFacts();
            facts.samples = Samples;
            facts.phaseMin = PhaseMin;
            facts.phaseMax = PhaseMax;
            facts.runFrames = RunFrames;
            facts.runningSeen = RunningSeen;
            facts.endedSeen = EndedSeen;
            facts.feathersExpected = FeathersExpected;
            facts.animatorCount = AnimatorCount;
            facts.gullAnimatorEnabled = GullAnimatorEnabled;
            facts.shadowEnabled = ShadowEnabled;
            facts.gunActive = GunActive;
            facts.outroSeen = OutroSeen;
            facts.bossRetired = BossRetired;
            facts.crowMax = CrowMax;
            facts.phaseRegressions = PhaseRegressions;
            facts.featherVfx = FeatherVfx;
            facts.featherDebris = FeatherDebris;
            facts.gullClip = GullClip;
            facts.crowVfx = CrowVfx;
            return facts;
        }
    }

    internal static class GullRoomText
    {
        internal const string NoSamples = "unobserved(phase-absent:no-samples)";
        internal const string NoRetirement = "unobserved(phase-absent:retirement-not-reached)";
        internal const string NoCrowData = "unobserved(phase-absent:no-crow-data)";

        internal static bool IsDash(string value)
        {
            return string.IsNullOrEmpty(value) || value == "-";
        }

        internal static string Bit(bool value)
        {
            return value ? "1" : "0";
        }

        internal static string PhaseText(GullRoomFacts facts)
        {
            return facts.phaseMin < 0 ? "unknown" : (facts.phaseMin + ".." + facts.phaseMax);
        }
    }

    internal static class GullRoomObservationComposer
    {
        // One entry per ticket column N1..N5, in order. Each value is either measured or an explicit
        // phase-absent marker; nothing here may report "not-implemented".
        internal static string[] Rows(GullRoomFacts f)
        {
            string[] rows = new string[5];
            if (f.samples == 0)
            {
                rows[0] = GullRoomText.NoSamples;
                rows[1] = GullRoomText.NoSamples;
                rows[2] = GullRoomText.NoSamples;
                rows[3] = GullRoomText.NoSamples;
                rows[4] = GullRoomText.NoSamples;
                return rows;
            }
            string phase = GullRoomText.PhaseText(f);
            rows[0] = "sampled(intro): phases=" + phase
                + " runFrames=" + f.runFrames
                + " running=" + GullRoomText.Bit(f.runningSeen)
                + " ended=" + GullRoomText.Bit(f.endedSeen)
                + " feathersExpected=" + f.feathersExpected
                + " vfx=" + f.featherVfx
                + " debris=" + f.featherDebris
                + " clip=" + f.gullClip
                + " animators=" + f.animatorCount
                + " animatorEnabled=" + GullRoomText.Bit(f.gullAnimatorEnabled)
                + " shadowEnabled=" + GullRoomText.Bit(f.shadowEnabled)
                + " gunActive=" + GullRoomText.Bit(f.gunActive);
            rows[1] = "sampled(combat): samples=" + f.samples
                + " phases=" + phase
                + " gunActive=" + GullRoomText.Bit(f.gunActive)
                + " animatorEnabled=" + GullRoomText.Bit(f.gullAnimatorEnabled)
                + " shadowEnabled=" + GullRoomText.Bit(f.shadowEnabled)
                + " damage=shared-harness";
            rows[2] = "sampled(transition): phases=" + phase
                + " native=none(GatlingGullIntroDoer has no phase transition; ticket cell N/A)";
            rows[3] = f.bossRetired
                ? "sampled(death): bossRetired=1 outroSeen=" + GullRoomText.Bit(f.outroSeen) + " crowMax=" + f.crowMax
                : GullRoomText.NoRetirement;
            rows[4] = f.crowMax >= 0
                ? "sampled(retirement): crowMax=" + f.crowMax + " crowVfx=" + f.crowVfx
                    + " outroSeen=" + GullRoomText.Bit(f.outroSeen) + " bossRetired=" + GullRoomText.Bit(f.bossRetired)
                : GullRoomText.NoCrowData;
            return rows;
        }
    }
    // ================= pure-observer:end =================

    private GullRoomAccumulator gullRoomAccumulator = new GullRoomAccumulator();
    private AIActor gullRoomBoss;
    private bool gullRoomClientReplicaSeen;
    private bool gullRoomErrorLogged;

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-gull-room", issue = 80, bossGuid = "ec6b674e0acd4553b47ee94493d66422",
            targetFloor = 1, expectedRoom = "GatlingGullRoom05",
            observationSeconds = 240f
        },
        delegate(RealPlayProbe probe, RoomHandler room) {
            return probe.ObserveGatlingGullPresentation(room);
        },
        GatlingGullObservation);
        GatlingGullObservation.status = "INCOMPLETE(read-only-sample-only)";
        GatlingGullObservation.notes = "read-only bounded sample; N1..N5 carry measured values or phase-absent markers, never PASS";
    }

    private IEnumerator ObserveGatlingGullPresentation(RoomHandler room)
    {
        BossFixtureLogBoth(GullRoomTestId + " observer start role=" + role
            + " readOnly=1 boundedSeconds=" + GullRoomBudgetSeconds.ToString("0"));
        float deadline = Time.realtimeSinceStartup + GullRoomBudgetSeconds;
        float nextReplicaPoll = 0f;
        while (Time.realtimeSinceStartup < deadline)
        {
            try
            {
                if (gullRoomBoss == null) gullRoomBoss = BossFixtureFindBoss(room);
                GullRoomSample sample = SampleGullRoomFrame(room, gullRoomBoss);
                gullRoomAccumulator.Accept(sample);
                if (role != "A" && Time.realtimeSinceStartup >= nextReplicaPoll)
                {
                    nextReplicaPoll = Time.realtimeSinceStartup + 0.5f;
                    if (BossFixtureFindReplicaBoss() != null) gullRoomClientReplicaSeen = true;
                }
                if (gullRoomAccumulator.BossRetired && gullRoomAccumulator.OutroSeen && role == "A") break;
                if (gullRoomAccumulator.BossRetired && role != "A" && gullRoomClientReplicaSeen) break;
            }
            catch (Exception error)
            {
                if (!gullRoomErrorLogged)
                {
                    gullRoomErrorLogged = true;
                    BossFixtureLogBoth(GullRoomTestId + " sample failed once: "
                        + error.GetType().Name + " " + error.Message);
                }
            }
            yield return null;
        }
        SummarizeGatlingGullRoomObservation();
    }

    // Reads only native component state; never mutates the boss, room, camera or UI.
    private GullRoomSample SampleGullRoomFrame(RoomHandler room, AIActor boss)
    {
        GullRoomSample sample = new GullRoomSample();
        sample.phase = -1;
        sample.feathersExpected = -1;
        sample.animatorCount = -1;
        sample.crowCount = -1;
        sample.featherVfx = "-";
        sample.featherDebris = "-";
        sample.gullClip = "-";
        sample.crowVfx = "-";
        if (boss == null) return sample;
        sample.bossPresent = true;
        GatlingGullIntroDoer intro = boss.GetComponent<GatlingGullIntroDoer>();
        if (intro != null)
        {
            sample.phase = GullRoomInt(BossFixtureMemberValue(intro, "m_currentPhase"), -1);
            sample.running = GullRoomBool(BossFixtureMemberValue(intro, "m_isRunning"), false);
            sample.phaseComplete = GullRoomBool(BossFixtureMemberValue(intro, "m_phaseComplete"), true);
            if (intro.numFeathersToSpawn > 0) sample.feathersExpected = intro.numFeathersToSpawn;
            if (intro.feathersVFX != null) sample.featherVfx = intro.feathersVFX.name;
            if (intro.feathersDebris != null) sample.featherDebris = intro.feathersDebris.name;
            IList animators = BossFixtureMemberValue(intro, "m_animators") as IList;
            if (animators != null) sample.animatorCount = animators.Count;
            if (intro.gullAnimator != null)
            {
                sample.gullAnimatorEnabled = intro.gullAnimator.enabled;
                if (intro.gullAnimator.CurrentClip != null) sample.gullClip = intro.gullAnimator.CurrentClip.name;
            }
            GameObject gun = BossFixtureMemberValue(intro, "gunObject") as GameObject;
            if (gun != null) sample.gunActive = gun.activeSelf;
            tk2dSpriteAnimator shadow = BossFixtureMemberValue(intro, "m_shadowAnimator") as tk2dSpriteAnimator;
            if (shadow != null) sample.shadowEnabled = shadow.enabled;
        }
        GatlingGullOutroDoer outro = boss.GetComponent<GatlingGullOutroDoer>();
        if (outro != null)
        {
            sample.outroPresent = true;
            if (outro.CrowVFX != null) sample.crowVfx = outro.CrowVFX.name;
            IList crows = BossFixtureMemberValue(outro, "m_extantCrows") as IList;
            if (crows != null) sample.crowCount = crows.Count;
        }
        return sample;
    }

    private void SummarizeGatlingGullRoomObservation()
    {
        GullRoomFacts facts = gullRoomAccumulator.Snapshot();
        string[] rows = GullRoomObservationComposer.Rows(facts);
        GatlingGullObservation.N1 = rows[0];
        GatlingGullObservation.N2 = rows[1];
        GatlingGullObservation.N3 = rows[2];
        GatlingGullObservation.N4 = rows[3];
        GatlingGullObservation.N5 = rows[4];
        GatlingGullObservation.status = "INCOMPLETE(read-only-sample-only)";
        string summary = "role=" + role + " samples=" + facts.samples
            + " phases=" + GullRoomText.PhaseText(facts)
            + " runFrames=" + facts.runFrames
            + " retired=" + GullRoomText.Bit(facts.bossRetired)
            + " outroSeen=" + GullRoomText.Bit(facts.outroSeen)
            + " crowMax=" + facts.crowMax
            + " clientReplica=" + GullRoomText.Bit(gullRoomClientReplicaSeen)
            + " problems=" + gullRoomAccumulator.Problems.Count
            + " regressions=" + facts.phaseRegressions
            + " verdict=INCOMPLETE(sample-only;no-PASS)";
        BossFixtureLogBoth(GullRoomTestId + " N1 " + rows[0]);
        BossFixtureLogBoth(GullRoomTestId + " N2 " + rows[1]);
        BossFixtureLogBoth(GullRoomTestId + " N3 " + rows[2]);
        BossFixtureLogBoth(GullRoomTestId + " N4 " + rows[3]);
        BossFixtureLogBoth(GullRoomTestId + " N5 " + rows[4]);
        BossFixtureLogBoth(GullRoomTestId + " SUMMARY " + summary);
        GatlingGullObservation.notes = "read-only bounded sample (no PASS): " + summary
            + "; per-field criteria: PREREG section 1 clause 4-ter";
    }

    private static bool GullRoomIsDash(string value)
    {
        return GullRoomText.IsDash(value);
    }

    private static int GullRoomInt(object value, int fallback)
    {
        if (value == null) return fallback;
        try { return Convert.ToInt32(value); } catch (Exception) { return fallback; }
    }

    private static bool GullRoomBool(object value, bool fallback)
    {
        if (value == null) return fallback;
        try { return Convert.ToBoolean(value); } catch (Exception) { return fallback; }
    }
}
