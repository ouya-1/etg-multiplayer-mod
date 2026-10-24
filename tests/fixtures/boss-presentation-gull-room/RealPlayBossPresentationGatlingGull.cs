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
using System.Reflection;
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
        public int introHeight;         // -1 = not readable (intro sprite pixel height)
        public int replicaTableCount;   // -1 = product replica sprite table not readable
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
        public int introHeight;
        public int replicaTableCount;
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
        internal int IntroHeight = -1;
        internal int ReplicaTableCount = -1;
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
            if (sample.introHeight > IntroHeight) IntroHeight = sample.introHeight;
            if (sample.replicaTableCount >= 0 && sample.replicaTableCount > ReplicaTableCount) ReplicaTableCount = sample.replicaTableCount;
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
            facts.introHeight = IntroHeight;
            facts.replicaTableCount = ReplicaTableCount;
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
                + " introHeight=" + f.introHeight
                + " heightSource=" + (f.introHeight >= 0 ? "gullAnimator.GetBounds" : "MISSING(introHeight)")
                + " gaugeTarget=" + (f.replicaTableCount >= 0 ? "replicaTable" : "doer")
                + " replicaTable=" + f.replicaTableCount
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
    // Structured, greppable evidence lines. The gate asserts these formats offline, so a native window
    // can never again produce zero lines: attach fires before the first sample (distinguishing
    // "attached but no phase yet" from "never attached"), one line per phase change, and the exit line
    // carries observedSeconds + exitReason so a cut-short window is explicit instead of silent.
    internal static class GullRoomLog
    {
        internal static string Attach(string role, int phase, int samples)
        {
            return "GULL-OBSERVER attach role=" + role + " phase=" + phase + " samples=" + samples;
        }

        internal static string Phase(int phase, int previous, int frame)
        {
            return "GULL-PHASE name=p" + phase + " phase=" + phase + " from=" + previous + " frame=" + frame;
        }

        internal static string Sample(int samples, GullRoomSample sample)
        {
            return "GULL-SAMPLE n=" + samples + " phase=" + sample.phase
                + " boss=" + GullRoomText.Bit(sample.bossPresent)
                + " running=" + GullRoomText.Bit(sample.running)
                + " feathers=" + sample.feathersExpected
                + " gun=" + GullRoomText.Bit(sample.gunActive)
                + " shadow=" + GullRoomText.Bit(sample.shadowEnabled);
        }

        internal static string Heartbeat(int observedSeconds, int samples, int phase)
        {
            return "GULL-ALIVE observedSeconds=" + observedSeconds + " samples=" + samples + " phase=" + phase;
        }

        internal static string Summary(GullRoomFacts facts, int observedSeconds, string exitReason)
        {
            return "GULL-SUMMARY samples=" + facts.samples
                + " phases=" + GullRoomText.PhaseText(facts)
                + " runFrames=" + facts.runFrames
                + " retired=" + GullRoomText.Bit(facts.bossRetired)
                + " outroSeen=" + GullRoomText.Bit(facts.outroSeen)
                + " crowMax=" + facts.crowMax
                + " observedSeconds=" + observedSeconds
                + " exitReason=" + exitReason;
        }

        internal static string Exit(int observedSeconds, string exitReason, int samples)
        {
            return "GULL-OBSERVER exit observedSeconds=" + observedSeconds + " exitReason=" + exitReason + " samples=" + samples;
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
            targetFloor = 1, expectedRoom = "GatlingGullRoom02",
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
        float started = Time.realtimeSinceStartup;
        float deadline = started + GullRoomBudgetSeconds;
        float nextReplicaPoll = 0f;
        float nextPublish = started;
        float nextHeartbeat = started + 5f;
        int lastPhase = -1;
        string exitReason = "deadline";
        if (gullRoomBoss == null) gullRoomBoss = BossFixtureFindBoss(room);
        // Attach evidence fires before the first sample and carries the phase already in flight, so a
        // window that only catches the tail of the entrance is still distinguishable from no attach.
        BossFixtureLogBoth(GullRoomLog.Attach(role, SampleGullRoomFrame(room, gullRoomBoss).phase, 0));
        // Publish once immediately: N1..N5 in the receipt must never be empty just because the window
        // ends before the loop's own summary line (the #85 CloseStages trap).
        SummarizeGatlingGullRoomObservation(0, "running", false);
        while (Time.realtimeSinceStartup < deadline)
        {
            try
            {
                if (gullRoomBoss == null) gullRoomBoss = BossFixtureFindBoss(room);
                GullRoomSample sample = SampleGullRoomFrame(room, gullRoomBoss);
                gullRoomAccumulator.Accept(sample);
                if (gullRoomAccumulator.Samples == 1)
                {
                    BossFixtureLogBoth(GullRoomLog.Sample(1, sample));
                }
                if (sample.phase >= 0 && sample.phase != lastPhase)
                {
                    BossFixtureLogBoth(GullRoomLog.Phase(sample.phase, lastPhase, Time.frameCount));
                    lastPhase = sample.phase;
                }
                if (role != "A" && Time.realtimeSinceStartup >= nextReplicaPoll)
                {
                    nextReplicaPoll = Time.realtimeSinceStartup + 0.5f;
                    if (BossFixtureFindReplicaBoss() != null) gullRoomClientReplicaSeen = true;
                }
                if (Time.realtimeSinceStartup >= nextPublish)
                {
                    nextPublish = Time.realtimeSinceStartup + 0.25f;
                    SummarizeGatlingGullRoomObservation((int)(Time.realtimeSinceStartup - started), "running", false);
                }
                if (Time.realtimeSinceStartup >= nextHeartbeat)
                {
                    nextHeartbeat = Time.realtimeSinceStartup + 5f;
                    BossFixtureLogBoth(GullRoomLog.Heartbeat((int)(Time.realtimeSinceStartup - started),
                        gullRoomAccumulator.Samples, lastPhase));
                }
                // The only early exits are the death chain and the deadline; a completed flow never
                // shortens the observation by itself.
                if (gullRoomAccumulator.BossRetired && gullRoomAccumulator.OutroSeen && role == "A")
                {
                    exitReason = "death-chain";
                    break;
                }
                if (gullRoomAccumulator.BossRetired && role != "A" && gullRoomClientReplicaSeen)
                {
                    exitReason = "death-chain";
                    break;
                }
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
        SummarizeGatlingGullRoomObservation((int)(Time.realtimeSinceStartup - started), exitReason, true);
    }

    // #80/#316: how many entries the product's replica intro-sprite table holds on this peer.  Read by
    // reflection only (never written); -1 means the table is not reachable, which is itself a reading.
    private static int GullReplicaIntroCount()
    {
        try
        {
            Type type = null;
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int a = 0; a < assemblies.Length && type == null; a++)
            {
                Type[] types;
                try { types = assemblies[a].GetTypes(); }
                catch (Exception) { continue; }
                for (int i = 0; i < types.Length; i++)
                {
                    if (types[i] != null && types[i].Name == "EtgMultiplayerBosses") { type = types[i]; break; }
                }
            }
            if (type == null) return -1;
            PropertyInfo instance = type.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            object manager = instance == null ? null : instance.GetValue(null, null);
            if (manager == null) return -1;
            FieldInfo field = type.GetField("bossIntroSprites", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null) return -1;
            IDictionary table = field.GetValue(manager) as IDictionary;
            return table == null ? -1 : table.Count;
        }
        catch (Exception) { return -1; }
    }

    // Reads only native component state; never mutates the boss, room, camera or UI.
    private GullRoomSample SampleGullRoomFrame(RoomHandler room, AIActor boss)
    {
        GullRoomSample sample = new GullRoomSample();
        sample.phase = -1;
        sample.feathersExpected = -1;
        sample.animatorCount = -1;
        sample.introHeight = -1;
        sample.replicaTableCount = -1;
        sample.crowCount = -1;
        sample.featherVfx = "-";
        sample.featherDebris = "-";
        sample.gullClip = "-";
        sample.crowVfx = "-";
        if (boss == null) return sample;
        sample.bossPresent = true;
        sample.replicaTableCount = GullReplicaIntroCount();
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
            // #80: the client's visible intro is drawn from the product's replica sprite table, while this
            // doer stays undriven there.  Height is read off the intro sprite so both endpoints report one
            // comparable number instead of a boolean.
            try
            {
                if (intro.gullAnimator != null && intro.gullAnimator.Sprite != null)
                    sample.introHeight = (int)Math.Round(intro.gullAnimator.Sprite.GetBounds().size.y * 16f);
            }
            catch (Exception) { sample.introHeight = -1; }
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

    // Called every 0.25 s while sampling (emitRows=false: publish only) and once at exit
    // (emitRows=true: publish + the N1..N5 / GULL-SUMMARY / GULL-OBSERVER exit lines).
    private void SummarizeGatlingGullRoomObservation(int observedSeconds, string exitReason, bool emitRows)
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
            + " observedSeconds=" + observedSeconds
            + " exitReason=" + exitReason
            + " verdict=INCOMPLETE(sample-only;no-PASS)";
        if (emitRows)
        {
            BossFixtureLogBoth(GullRoomTestId + " N1 " + rows[0]);
            BossFixtureLogBoth(GullRoomTestId + " N2 " + rows[1]);
            BossFixtureLogBoth(GullRoomTestId + " N3 " + rows[2]);
            BossFixtureLogBoth(GullRoomTestId + " N4 " + rows[3]);
            BossFixtureLogBoth(GullRoomTestId + " N5 " + rows[4]);
            BossFixtureLogBoth(GullRoomTestId + " " + GullRoomLog.Summary(facts, observedSeconds, exitReason));
            BossFixtureLogBoth(GullRoomTestId + " " + GullRoomLog.Exit(observedSeconds, exitReason, facts.samples));
        }
        GatlingGullObservation.notes = "read-only bounded sample (no PASS): " + summary
            + "; observedSeconds=" + observedSeconds
            + " exitReason=" + exitReason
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
