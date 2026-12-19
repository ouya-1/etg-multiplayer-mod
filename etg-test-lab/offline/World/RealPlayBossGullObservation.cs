// #80 / ticket A: the floor-boss Gatling Gull's entry, landing and exit, observed from the native
// floor-progression fixture (tests/RealPlayFloorProgressionInstance.cs) and published twice: as a
// handful of bounded BOSS-GULL log lines and as one small standalone receipt,
// boss-gatling-<floor>.json, written next to floor-progression.json in the probe's own output.
//
// Why this is not a new channel in tests/TeammatePresentationCapture.cs: that file's per-row event
// channels are already over their byte budget, so every row it records is dropped and both
// events.vfx and events.sound come back empty. The lines here are a fixed handful per floor (never
// per event) and the structured copy is a separate file that nothing else writes, so it cannot be
// pushed out by the teammate-presentation payload.
//
// What each published value is, and what it is not:
//   * intro begin / intro end -- GameManager.IsBossIntro false -> true and true -> false, sampled in
//     the probe's own LateUpdate. That is the same flag the boss-door assembly loop already uses
//     (tests/RealPlayFloorProgressionInstance.cs:1140), so no second definition of "the intro is
//     running" is introduced. Durations come from the two samples, never from a counter.
//   * landed -- the boss actor's own world position at the intro-end frame, i.e. where the scripted
//     entry left it. Published with basis=intro-end so the number can never be misread as "the tick
//     the sprite first touched the floor": this fixture does not sample that tick, and a value it
//     did not measure is not published.
//   * death -- the tracked actor's healthHaver.IsAlive false, plus the authored tk2d frame events of
//     the animation that is really playing (eventAudio / eventVfx), watched for a short bounded
//     window because those events sit on individual frames; and one bounded live ParticleSystem scan
//     around the body. An unreadable source is published as unknown and listed in unknowns, never as
//     the string none.
//   * feather -- GatlingGullIntroDoer's own phase 11 is the feather burst (src/EtgMultiplayerBosses.cs
//     :24-29,:511-527,:525-559). The line publishes the highest phase the intro really reached and
//     the count the bounded scene scan really saw, so "feathers detected" is never inferred from the
//     phase alone when the scan answered.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    // The prefix every published line carries. One prefix, one grep.
    private const string BossGullPrefix = "BOSS-GULL";
    // GatlingGullIntroDoer's own feather phase, the native line that spawns the burst
    // (src/EtgMultiplayerBosses.cs:24-29). Read as a number of the intro's own phase counter.
    private const int BossGullFeatherPhase = 11;
    // A name budget for the bounded feather scan, and how many scans one floor may spend.
    private const int BossGullFeatherNameLimit = 4;
    private const int BossGullScanBudget = 2;
    // How long after the death frame the authored frame events are still watched. The death
    // animation carries its own audio/VFX events on individual frames, so the single frame that
    // happened to be playing when IsAlive flipped can legitimately carry none.
    private const int BossGullDeathWatchFrames = 120;
    // A live particle system farther than this from the body is not attributable to the boss.
    private const float BossGullVfxRadius = 6f;
    // Receipt bounds. The file exists to sit outside the teammate-presentation byte budget, so it
    // must stay small by construction, not by luck.
    private const int BossGullUnknownLimit = 16;
    private const int BossGullLineLimit = 32;

    private BossGullRunState bossGullRun;

    // One floor's observation. Every field is written by the sampler below and copied into the
    // receipt unchanged; nothing here is recomputed at receipt time from a different source.
    private sealed class BossGullRunState
    {
        public int floor;
        public RoomHandler room;
        public float startedSeconds;
        public string startedUtc = "";
        public AIActor actor;
        public bool actorBound;
        public bool gull;
        public string bossName = "unknown";
        public string bossGuid = "unknown";
        public string bossHealthMax = "unknown";
        public string spawnAt = "unknown";
        public Vector2 lastKnownAt = Vector2.zero;
        public bool lastKnownValid;
        public bool introBeginObserved;
        public bool introEndObserved;
        public float introBeginSeconds;
        public float introEndSeconds;
        public int introBeginFrame = -1;
        public int introEndFrame = -1;
        public string introBeginUtc = "";
        public string introEndUtc = "";
        public string landingAt = "unknown";
        public float landingSeconds;
        public string landingUtc = "";
        public int phaseMax = -1;
        public int phaseSamples;
        public int frames;
        public string featherState = "unknown";
        public string featherSource = "none";
        public int featherPhase = -1;
        public int featherParticles = -1;
        public string featherNames = "";
        public int scans;
        public bool deathObserved;
        public float deathSeconds;
        public string deathUtc = "";
        public int deathFrame = -1;
        public string deathAt = "unknown";
        public int deathWatchFrames;
        public string deathVfx = "";
        public string deathVfxBasis = "";
        public string deathSound = "";
        public string deathSoundBasis = "";
        public string deathClip = "unknown";
        public int deathClipFrame = -1;
        public bool deathSampled;
        public bool closed;
        public readonly List<string> logLines = new List<string>();
        public readonly List<string> unknowns = new List<string>();
    }

    [Serializable]
    private sealed class BossGullIntroSegment
    {
        public string observed = "false";
        public string beginMs = "unknown";
        public string beginUtc = "unknown";
        public int beginFrame = -1;
        public string endMs = "unknown";
        public string endUtc = "unknown";
        public int endFrame = -1;
        public string durationMs = "unknown";
        public string phaseMax = "unknown";
        public int phaseSamples;
    }

    [Serializable]
    private sealed class BossGullLandingSegment
    {
        public string observed = "false";
        public string ms = "unknown";
        public string utc = "unknown";
        public string at = "unknown";
        public string x = "unknown";
        public string y = "unknown";
        // intro-end is the only landing this fixture measures; publishing the basis keeps the
        // number from being read as a first-floor-contact sample it never took.
        public string basis = "intro-end";
        public string spawnAt = "unknown";
    }

    [Serializable]
    private sealed class BossGullDeathSegment
    {
        public string observed = "false";
        public string ms = "unknown";
        public string utc = "unknown";
        public int frame = -1;
        public string at = "unknown";
        public string vfx = "unknown";
        public string vfxBasis = "unknown";
        public string sound = "unknown";
        public string soundBasis = "unknown";
        public string clip = "unknown";
        public int clipFrame = -1;
    }

    [Serializable]
    private sealed class BossGullFeatherSegment
    {
        public string detected = "unknown";
        public string source = "none";
        public string phase = "unknown";
        public string featherPhase = BossGullFeatherPhase.ToString(CultureInfo.InvariantCulture);
        public int particles = -1;
        public string names = "";
        public int scans;
    }

    [Serializable]
    private sealed class BossGullReceipt
    {
        public int schema = 1;
        public string kind = "boss-gatling-floor";
        public string role = "";
        public int floor;
        public string startedUtc = "";
        public string completedUtc = "";
        public string state = "";
        public string gull = "unknown";
        public string bossName = "unknown";
        public string bossGuid = "unknown";
        public string bossHealthMax = "unknown";
        public BossGullIntroSegment intro = new BossGullIntroSegment();
        public BossGullLandingSegment landing = new BossGullLandingSegment();
        public BossGullDeathSegment death = new BossGullDeathSegment();
        public BossGullFeatherSegment feather = new BossGullFeatherSegment();
        public string[] unknowns = new string[0];
        public string[] logLines = new string[0];
    }

    // ---- sampling entry points ---------------------------------------------------------------

    // Called from ClearFloorProgression immediately before the boss-door assembly, so the intro
    // begin is sampled from the frame the product's own commit can start it.
    private void BossGullObserveBegin(RoomHandler bossRoom, int floor)
    {
        bossGullRun = null;
        if (bossRoom == null) return;
        BossGullRunState run = new BossGullRunState();
        run.floor = floor;
        run.room = bossRoom;
        run.startedSeconds = Time.realtimeSinceStartup;
        run.startedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        bossGullRun = run;
        BossGullNote(run, "observe-begin floor=" + floor + " role=" + role
            + " room=" + bossRoom.GetRoomName());
        // The observation starts before the product boards this end, but if the intro is already
        // running there is no begin sample to take and the receipt must say so instead of
        // publishing the observation start as the intro start.
        if (GameManager.HasInstance && GameManager.IsBossIntro)
        {
            run.introBeginObserved = true;
            run.introBeginSeconds = run.startedSeconds;
            run.introBeginFrame = Time.frameCount;
            run.introBeginUtc = run.startedUtc;
            BossGullAddUnknown(run, "intro-begin-before-observation");
        }
    }

    // Called from ClearFloorProgression right after the boss room is cleared.
    private void BossGullObserveEnd(int floor)
    {
        BossGullRunState run = bossGullRun;
        if (run == null || run.floor != floor) return;
        // A death that happened between two frames is still sampled here, once, before the receipt
        // is closed: the sampler stops with this frame, and a value it did not take would otherwise
        // be published as if it had. The sample is explicitly a cut-short one, so a window that did
        // not run to its bound can never be published as "nothing was there".
        BossGullSampleDeath(run, true);
        run.closed = true;
        if (run.introBeginObserved && !run.introEndObserved)
            BossGullAddUnknown(run, "intro-end-not-observed-before-close");
        if (!run.actorBound) BossGullAddUnknown(run, "boss-identity-unresolved");
        if (!run.introBeginObserved) BossGullAddUnknown(run, "intro-begin-not-observed");
        if (!run.deathObserved) BossGullAddUnknown(run, "death-not-observed");
        BossGullNote(run, "close floor=" + floor + " role=" + role
            + " intro=" + run.introBeginObserved + "/" + run.introEndObserved
            + " landing=" + run.landingAt + " death=" + run.deathObserved
            + " feather=" + run.featherState);
        BossGullWrite(run, "closed");
        bossGullRun = null;
    }

    // The probe's own per-frame dispatch (tests/RealPlayProbe.cs LateUpdate, next to the other
    // observation samplers). Returns immediately unless a floor observation is active.
    private void ObserveBossGullFrame()
    {
        BossGullRunState run = bossGullRun;
        if (run == null || run.closed) return;
        run.frames++;
        BossGullResolveActor(run);
        if (run.actor != null)
        {
            run.lastKnownAt = run.actor.transform.position;
            run.lastKnownValid = true;
        }
        bool intro = GameManager.HasInstance && GameManager.IsBossIntro;
        if (!run.introBeginObserved && intro) BossGullObserveIntroBegin(run);
        if (run.introBeginObserved && !run.introEndObserved)
        {
            BossGullSampleFeather(run, false);
            if (!intro) BossGullObserveIntroEnd(run);
        }
        // Death is sampled from the moment the boss is identified or its intro has begun, not from
        // the intro end: a one-frame intro would otherwise drop the only chance to sample it.
        if (!run.deathSampled && (run.actorBound || run.introBeginObserved)) BossGullSampleDeath(run);
    }

    // ---- intro / landing ---------------------------------------------------------------------

    private void BossGullObserveIntroBegin(BossGullRunState run)
    {
        run.introBeginObserved = true;
        run.introBeginSeconds = Time.realtimeSinceStartup;
        run.introBeginUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        run.introBeginFrame = Time.frameCount;
        BossGullNote(run, "intro begin floor=" + run.floor + " role=" + role
            + " ms=" + BossGullMs(run.startedSeconds) + " frame=" + run.introBeginFrame
            + " utc=" + run.introBeginUtc + " boss=" + run.bossName);
        BossGullWrite(run, "intro-begin");
    }

    private void BossGullObserveIntroEnd(BossGullRunState run)
    {
        run.introEndObserved = true;
        run.introEndSeconds = Time.realtimeSinceStartup;
        run.introEndUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        run.introEndFrame = Time.frameCount;
        // The phase counter only exists while the intro runs, so the last sample is taken on the
        // frame it stopped rather than left at whatever the throttled sampler last saw.
        BossGullSampleFeather(run, true);
        string duration = ((run.introEndSeconds - run.introBeginSeconds) * 1000f)
            .ToString("0.0", CultureInfo.InvariantCulture);
        BossGullNote(run, "intro end floor=" + run.floor + " role=" + role
            + " ms=" + BossGullMs(run.startedSeconds) + " frame=" + run.introEndFrame
            + " utc=" + run.introEndUtc + " durationMs=" + duration
            + " phaseMax=" + run.phaseMax.ToString(CultureInfo.InvariantCulture));
        BossGullSampleLanding(run);
        BossGullWrite(run, "intro-end");
    }

    private void BossGullSampleLanding(BossGullRunState run)
    {
        AIActor actor = run.actor;
        if (actor == null)
        {
            BossGullAddUnknown(run, "landing-actor-missing");
            BossGullNote(run, "landed at=unknown floor=" + run.floor + " role=" + role
                + " basis=intro-end reason=actor-missing");
            return;
        }
        Vector2 at = actor.transform.position;
        run.landingAt = BossGullPoint(at);
        run.landingSeconds = Time.realtimeSinceStartup;
        run.landingUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        run.lastKnownAt = at;
        run.lastKnownValid = true;
        BossGullNote(run, "landed at=" + run.landingAt + " floor=" + run.floor + " role=" + role
            + " ms=" + BossGullMs(run.startedSeconds) + " basis=intro-end"
            + " boss=" + run.bossName);
    }

    // ---- actor identity ----------------------------------------------------------------------

    private void BossGullResolveActor(BossGullRunState run)
    {
        if (run.actor != null) return;
        if (run.actorBound) return;
        RoomHandler room = run.room;
        if (room == null) return;
        // RoomHandler.GetActiveEnemies returns the room's own list by reference for
        // ActiveEnemyType.All, so this allocates nothing.
        List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (enemies == null) return;
        AIActor gull = null;
        AIActor only = null;
        int live = 0;
        for (int i = 0; i < enemies.Count; i++)
        {
            AIActor candidate = enemies[i];
            if (candidate == null || candidate.gameObject == null) continue;
            live++;
            if (gull == null && (BossGullIntroComponent(candidate) != null || BossGullNamed(candidate)))
                gull = candidate;
            if (only == null) only = candidate;
        }
        // Identity is taken from the Gull's own intro component (or its name) first. A room whose
        // single live enemy is not a Gull is still bound, so a non-Gull floor publishes its real
        // boss name instead of an empty one; a room that is still populating is not bound at all.
        AIActor bound = gull != null ? gull : (live == 1 ? only : null);
        if (bound == null) return;
        run.actor = bound;
        run.actorBound = true;
        run.gull = gull != null;
        run.bossName = string.IsNullOrEmpty(bound.name) ? "unknown" : bound.name;
        try { run.bossGuid = string.IsNullOrEmpty(bound.EnemyGuid) ? "unknown" : bound.EnemyGuid; }
        catch (Exception) { BossGullAddUnknown(run, "boss-guid-unreadable"); }
        if (bound.healthHaver != null)
            run.bossHealthMax = bound.healthHaver.GetMaxHealth()
                .ToString("0.##", CultureInfo.InvariantCulture);
        else BossGullAddUnknown(run, "boss-health-unreadable");
        Vector2 at = bound.transform.position;
        run.spawnAt = BossGullPoint(at);
        run.lastKnownAt = at;
        run.lastKnownValid = true;
        BossGullNote(run, "identity floor=" + run.floor + " role=" + role
            + " boss=" + run.bossName + " guid=" + run.bossGuid
            + " healthMax=" + run.bossHealthMax + " gull=" + run.gull
            + " at=" + run.spawnAt);
        BossGullWrite(run, "identity");
    }

    private static GatlingGullIntroDoer BossGullIntroComponent(AIActor actor)
    {
        // The Gull's own intro component is the one prefab marker the product already relies on
        // (src/EtgMultiplayerBosses.cs:527).
        try { return actor.GetComponent<GatlingGullIntroDoer>(); }
        catch (Exception) { return null; }
    }

    private static bool BossGullNamed(AIActor actor)
    {
        return !string.IsNullOrEmpty(actor.name)
            && actor.name.StartsWith("GatlingGull", StringComparison.Ordinal);
    }

    // ---- feather -----------------------------------------------------------------------------

    private void BossGullSampleFeather(BossGullRunState run, bool force)
    {
        if (run.featherState != "unknown") return;
        // The phase counter is read on a throttle: it is a private field behind reflection, and the
        // intro's own phase is not a per-frame quantity for this observation (the burst happens on
        // the frame the counter reaches 11).
        if (!force && (run.frames % 10) != 0) return;
        run.phaseSamples++;
        int phase = BossGullIntroPhase(run);
        if (phase < 0)
        {
            // Before the actor is bound there is no counter to read yet; that is not a failure.
            if (run.actorBound) BossGullAddUnknown(run, "intro-phase-unreadable");
            if (!force) return;
        }
        if (phase > run.phaseMax) run.phaseMax = phase;
        if (phase >= BossGullFeatherPhase || force)
        {
            int particles = BossGullScanFeathers(run);
            run.featherParticles = particles;
            if (particles > 0)
            {
                run.featherState = "true";
                run.featherSource = "scene-scan";
            }
            else if (particles == 0)
            {
                // A burst that the native line spawns one frame after the counter reaches 11 would
                // otherwise be published as absent. The second bounded scan is that retry; only
                // once the budget is spent (or the intro ended) does a zero become a reading.
                if (!force && run.scans < BossGullScanBudget) return;
                run.featherState = "false";
                run.featherSource = "scene-scan";
                if (phase >= BossGullFeatherPhase)
                    BossGullAddUnknown(run, "feather-phase-reached-without-particles");
            }
            else
            {
                // The scan itself did not answer. If the intro's own phase did reach the burst,
                // that is still a real reading, and it is published as such with its basis.
                run.featherState = phase >= BossGullFeatherPhase ? "true" : "unknown";
                run.featherSource = phase >= BossGullFeatherPhase
                    ? "intro-phase" : "scene-scan-failed";
                BossGullAddUnknown(run, "feather-scan-failed");
                if (run.featherState == "unknown" && !force) return;
            }
        }
        else
        {
            run.featherState = "false";
            run.featherSource = "intro-phase-max=" + run.phaseMax.ToString(
                CultureInfo.InvariantCulture);
        }
        run.featherPhase = run.phaseMax;
        BossGullNote(run, "feather=" + run.featherState + " floor=" + run.floor + " role=" + role
            + " phase=" + run.featherPhase.ToString(CultureInfo.InvariantCulture)
            + " particles=" + run.featherParticles.ToString(CultureInfo.InvariantCulture)
            + " names=" + (run.featherNames.Length == 0 ? "none" : run.featherNames)
            + " source=" + run.featherSource);
        BossGullWrite(run, "feather");
    }

    private int BossGullIntroPhase(BossGullRunState run)
    {
        AIActor actor = run.actor;
        if (actor == null) return -1;
        GatlingGullIntroDoer intro = BossGullIntroComponent(actor);
        if (intro == null) return -1;
        try
        {
            FieldInfo phase = AccessTools.Field(typeof(GatlingGullIntroDoer), "m_currentPhase");
            if (phase == null) return -1;
            object value = phase.GetValue(intro);
            if (value == null) return -1;
            return Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }
        catch (Exception) { return -1; }
    }

    // One bounded scene scan for live feather particles. The scan itself is O(scene), so it is
    // budgeted per floor (BossGullScanBudget) and only the first few names are kept. A system counts
    // when it is an instance of the intro's own feather prefab or when its object name says feather;
    // both readings are what "a feather particle object is alive" means here.
    private int BossGullScanFeathers(BossGullRunState run)
    {
        if (run.scans >= BossGullScanBudget) return run.featherParticles;
        run.scans++;
        string prefab = BossGullFeatherPrefabName(run);
        ParticleSystem[] systems = null;
        try { systems = UnityEngine.Object.FindObjectsOfType<ParticleSystem>(); }
        catch (Exception)
        {
            BossGullAddUnknown(run, "feather-scan-failed");
            return -1;
        }
        if (systems == null) return -1;
        int matches = 0;
        StringBuilder names = new StringBuilder();
        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem system = systems[i];
            if (system == null || system.gameObject == null) continue;
            string name = system.gameObject.name;
            if (string.IsNullOrEmpty(name)) continue;
            bool match = prefab.Length > 0 && name.StartsWith(prefab, StringComparison.Ordinal);
            if (!match) match = name.IndexOf("feather", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!match) continue;
            matches++;
            if (matches > BossGullFeatherNameLimit) continue;
            if (names.Length > 0) names.Append('/');
            names.Append(name);
        }
        run.featherNames = BossGullClip(names.ToString(), 160);
        return matches;
    }

    private string BossGullFeatherPrefabName(BossGullRunState run)
    {
        AIActor actor = run.actor;
        if (actor == null) return "";
        GatlingGullIntroDoer intro = BossGullIntroComponent(actor);
        if (intro == null) return "";
        try
        {
            FieldInfo field = AccessTools.Field(typeof(GatlingGullIntroDoer), "feathersVFX");
            if (field == null) return "";
            GameObject prefab = field.GetValue(intro) as GameObject;
            return prefab == null || string.IsNullOrEmpty(prefab.name) ? "" : prefab.name;
        }
        catch (Exception) { return ""; }
    }

    // ---- death -------------------------------------------------------------------------------

    private void BossGullSampleDeath(BossGullRunState run)
    {
        BossGullSampleDeath(run, false);
    }

    // force: the observation is closing and can watch no longer. A window that was cut short never
    // publishes none -- none is only a reading when the whole bounded window really ran.
    private void BossGullSampleDeath(BossGullRunState run, bool force)
    {
        if (run.deathSampled) return;
        // Nothing was ever identified on this floor, so "the boss is gone" would be an invented
        // reading about an actor this sampler never saw.
        if (!run.actorBound && !run.introBeginObserved) return;
        AIActor actor = run.actor;
        bool destroyed = actor == null;
        bool alive = true;
        if (!destroyed)
        {
            if (actor.healthHaver != null) alive = actor.healthHaver.IsAlive;
            else
            {
                // No health haver on the tracked actor: this sampler can never answer "did it die".
                BossGullAddUnknown(run, "death-health-haver-missing");
                return;
            }
        }
        if (alive) return;
        if (!run.deathObserved)
        {
            run.deathObserved = true;
            run.deathSeconds = Time.realtimeSinceStartup;
            run.deathUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            run.deathFrame = Time.frameCount;
            run.deathAt = destroyed
                ? (run.lastKnownValid ? BossGullPoint(run.lastKnownAt) : "unknown")
                : BossGullPoint(actor.transform.position);
            if (destroyed) BossGullAddUnknown(run, "death-sampled-after-actor-destroyed");
        }
        run.deathWatchFrames++;
        // The authored events sit on individual frames of the death animation, so they are watched
        // for a bounded window instead of being read once on the frame IsAlive flipped.
        if (!destroyed) BossGullReadFrameEvents(run);
        bool complete = run.deathWatchFrames >= BossGullDeathWatchFrames;
        if (!force && !complete
            && !(run.deathSoundBasis == "authored-frame" && run.deathVfxBasis == "authored-frame"))
        {
            if (run.deathWatchFrames % 30 == 0) BossGullWrite(run, "death-watch");
            return;
        }
        run.deathSampled = true;
        if (run.deathAt == "unknown" && run.lastKnownValid)
            run.deathAt = BossGullPoint(run.lastKnownAt);
        if (string.IsNullOrEmpty(run.deathVfx)) run.deathVfx = BossGullLiveVfx(run);
        if (string.IsNullOrEmpty(run.deathVfx))
        {
            run.deathVfx = complete ? "none" : "unknown";
            run.deathVfxBasis = complete ? "none" : "window-cut-short";
            if (!complete) BossGullAddUnknown(run, "death-vfx-window-cut-short");
        }
        if (string.IsNullOrEmpty(run.deathVfxBasis)) run.deathVfxBasis = "recorded";
        if (string.IsNullOrEmpty(run.deathSound))
        {
            run.deathSound = complete ? "none" : "unknown";
            run.deathSoundBasis = complete ? "none" : "window-cut-short";
            if (!complete) BossGullAddUnknown(run, "death-sound-window-cut-short");
        }
        if (string.IsNullOrEmpty(run.deathSoundBasis)) run.deathSoundBasis = "recorded";
        BossGullNote(run, "death vfx=" + run.deathVfx + " sound=" + run.deathSound
            + " floor=" + run.floor + " role=" + role
            + " ms=" + BossGullMs(run.startedSeconds) + " at=" + run.deathAt
            + " clip=" + run.deathClip + " frame="
            + run.deathClipFrame.ToString(CultureInfo.InvariantCulture)
            + " vfxBasis=" + run.deathVfxBasis + " soundBasis=" + run.deathSoundBasis);
        BossGullWrite(run, "death");
    }

    // Reads the authored tk2d frame events of the animation that is really playing on the body.
    // A missing field is published as unreadable, never as an empty (== none) event.
    private void BossGullReadFrameEvents(BossGullRunState run)
    {
        AIActor actor = run.actor;
        if (actor == null) return;
        tk2dSpriteAnimator animator = null;
        try { animator = actor.spriteAnimator; }
        catch (Exception) { }
        if (animator == null)
        {
            BossGullAddUnknown(run, "death-animator-missing");
            return;
        }
        tk2dSpriteAnimationClip clip = animator.CurrentClip;
        if (clip == null) return;
        int frameNo = animator.CurrentFrame;
        run.deathClip = string.IsNullOrEmpty(clip.name) ? "unnamed" : clip.name;
        run.deathClipFrame = frameNo;
        if (run.deathSoundBasis == "authored-frame" && run.deathVfxBasis == "authored-frame") return;
        string audio = BossGullFrameEvent(clip, frameNo, "eventAudio");
        string vfx = BossGullFrameEvent(clip, frameNo, "eventVfx");
        if (audio == null)
        {
            BossGullAddUnknown(run, "frame-event-audio-field-missing");
        }
        else if (!string.IsNullOrEmpty(audio))
        {
            run.deathSound = audio;
            run.deathSoundBasis = "authored-frame";
        }
        if (vfx == null)
        {
            BossGullAddUnknown(run, "frame-event-vfx-field-missing");
        }
        else if (!string.IsNullOrEmpty(vfx))
        {
            run.deathVfx = vfx;
            run.deathVfxBasis = "authored-frame";
        }
    }

    // Returns null when the field itself cannot be resolved, "" when the frame carries no event.
    private static string BossGullFrameEvent(tk2dSpriteAnimationClip clip, int frameNo, string field)
    {
        try
        {
            FieldInfo frames = AccessTools.Field(typeof(tk2dSpriteAnimationClip), "frames");
            if (frames == null) return null;
            Array array = frames.GetValue(clip) as Array;
            if (array == null || frameNo < 0 || frameNo >= array.Length) return "";
            object frame = array.GetValue(frameNo);
            if (frame == null) return "";
            FieldInfo eventField = AccessTools.Field(frame.GetType(), field);
            if (eventField == null) return null;
            return eventField.GetValue(frame) as string ?? "";
        }
        catch (Exception) { return null; }
    }

    // The live reading next to the authored one: the nearest particle system around the body at the
    // death frame. One O(scene) pass, at most once per floor.
    private string BossGullLiveVfx(BossGullRunState run)
    {
        if (!run.lastKnownValid) return "";
        Vector2 around = run.lastKnownAt;
        ParticleSystem[] systems = null;
        try { systems = UnityEngine.Object.FindObjectsOfType<ParticleSystem>(); }
        catch (Exception)
        {
            BossGullAddUnknown(run, "death-vfx-scan-failed");
            return "";
        }
        if (systems == null) return "";
        float best = BossGullVfxRadius * BossGullVfxRadius;
        string name = "";
        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem system = systems[i];
            if (system == null || system.gameObject == null) continue;
            float distance = ((Vector2)system.transform.position - around).sqrMagnitude;
            if (distance > best) continue;
            best = distance;
            name = system.gameObject.name;
        }
        if (string.IsNullOrEmpty(name)) return "";
        run.deathVfxBasis = "live-particle";
        return BossGullClip(name, 96);
    }

    // ---- shared helpers ----------------------------------------------------------------------

    private static string BossGullMs(float startedSeconds)
    {
        return ((Time.realtimeSinceStartup - startedSeconds) * 1000f)
            .ToString("0.0", CultureInfo.InvariantCulture);
    }

    private static string BossGullPoint(Vector2 point)
    {
        return point.x.ToString("0.00", CultureInfo.InvariantCulture) + ","
            + point.y.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static string BossGullClip(string value, int limit)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return value.Length <= limit ? value : value.Substring(0, limit);
    }

    private void BossGullAddUnknown(BossGullRunState run, string reason)
    {
        if (run == null || string.IsNullOrEmpty(reason)) return;
        if (run.unknowns.Contains(reason)) return;
        if (run.unknowns.Count >= BossGullUnknownLimit) return;
        run.unknowns.Add(reason);
    }

    // One bounded trace line plus its copy for the receipt. The trace line is the primary evidence
    // (the receipt is a convenience that never carries a value the trace does not).
    private void BossGullNote(BossGullRunState run, string text)
    {
        string line = BossGullPrefix + " " + text;
        Log(line);
        if (run != null && run.logLines.Count < BossGullLineLimit) run.logLines.Add(BossGullClip(line, 240));
    }

    private void BossGullWrite(BossGullRunState run, string state)
    {
        if (run == null || string.IsNullOrEmpty(output)) return;
        try
        {
            BossGullReceipt receipt = new BossGullReceipt();
            receipt.role = role;
            receipt.floor = run.floor;
            receipt.startedUtc = run.startedUtc;
            receipt.completedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            receipt.state = state;
            receipt.gull = run.actorBound ? run.gull.ToString() : "unknown";
            receipt.bossName = run.bossName;
            receipt.bossGuid = run.bossGuid;
            receipt.bossHealthMax = run.bossHealthMax;
            receipt.intro.observed = (run.introBeginObserved && run.introEndObserved).ToString();
            if (run.introBeginObserved)
            {
                receipt.intro.beginMs = ((run.introBeginSeconds - run.startedSeconds) * 1000f)
                    .ToString("0.0", CultureInfo.InvariantCulture);
                receipt.intro.beginUtc = run.introBeginUtc;
                receipt.intro.beginFrame = run.introBeginFrame;
            }
            if (run.introEndObserved)
            {
                receipt.intro.endMs = ((run.introEndSeconds - run.startedSeconds) * 1000f)
                    .ToString("0.0", CultureInfo.InvariantCulture);
                receipt.intro.endUtc = run.introEndUtc;
                receipt.intro.endFrame = run.introEndFrame;
                receipt.intro.durationMs = ((run.introEndSeconds - run.introBeginSeconds) * 1000f)
                    .ToString("0.0", CultureInfo.InvariantCulture);
            }
            receipt.intro.phaseMax = run.phaseMax < 0 ? "unknown"
                : run.phaseMax.ToString(CultureInfo.InvariantCulture);
            receipt.intro.phaseSamples = run.phaseSamples;
            receipt.landing.observed = (run.landingAt != "unknown").ToString();
            if (run.landingAt != "unknown")
            {
                receipt.landing.ms = ((run.landingSeconds - run.startedSeconds) * 1000f)
                    .ToString("0.0", CultureInfo.InvariantCulture);
                receipt.landing.utc = run.landingUtc;
                receipt.landing.at = run.landingAt;
                string[] parts = run.landingAt.Split(',');
                if (parts.Length == 2) { receipt.landing.x = parts[0]; receipt.landing.y = parts[1]; }
            }
            receipt.landing.spawnAt = run.spawnAt;
            receipt.death.observed = run.deathObserved.ToString();
            if (run.deathObserved)
            {
                receipt.death.ms = ((run.deathSeconds - run.startedSeconds) * 1000f)
                    .ToString("0.0", CultureInfo.InvariantCulture);
                receipt.death.utc = run.deathUtc;
                receipt.death.frame = run.deathFrame;
                receipt.death.at = run.deathAt;
            }
            receipt.death.vfx = string.IsNullOrEmpty(run.deathVfx) ? "unknown" : run.deathVfx;
            receipt.death.vfxBasis = string.IsNullOrEmpty(run.deathVfxBasis) ? "unknown"
                : run.deathVfxBasis;
            receipt.death.sound = string.IsNullOrEmpty(run.deathSound) ? "unknown" : run.deathSound;
            receipt.death.soundBasis = string.IsNullOrEmpty(run.deathSoundBasis) ? "unknown"
                : run.deathSoundBasis;
            receipt.death.clip = run.deathClip;
            receipt.death.clipFrame = run.deathClipFrame;
            receipt.feather.detected = run.featherState;
            receipt.feather.source = run.featherSource;
            receipt.feather.phase = run.featherPhase < 0 ? "unknown"
                : run.featherPhase.ToString(CultureInfo.InvariantCulture);
            receipt.feather.particles = run.featherParticles;
            receipt.feather.names = run.featherNames;
            receipt.feather.scans = run.scans;
            receipt.unknowns = run.unknowns.ToArray();
            receipt.logLines = run.logLines.ToArray();
            string json = JsonUtility.ToJson(receipt, true);
            if (json != null && json.Length > 60000)
            {
                // The file exists to stay outside a byte budget; if it ever grew past its own bound
                // the copies it carries are dropped first, and the state says why.
                receipt.state = state + "-truncated";
                receipt.unknowns = new string[] { "receipt-truncated" };
                receipt.logLines = new string[0];
                json = JsonUtility.ToJson(receipt, true);
            }
            File.WriteAllText(BossGullReceiptPath(run.floor), json, new UTF8Encoding(false));
        }
        catch (Exception error)
        {
            Log(BossGullPrefix + " receipt-error floor=" + run.floor + " role=" + role
                + " error=" + error.GetType().Name + ":" + error.Message);
        }
    }

    private string BossGullReceiptPath(int floor)
    {
        return Path.Combine(output, "boss-gatling-"
            + floor.ToString(CultureInfo.InvariantCulture) + ".json");
    }
}
