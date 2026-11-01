// Boss-specific native presentation observer (issue 85, Ammoconda/Bashellisk).
// Read-only: the shared fixture owns the native elevator, gathering, real boss door,
// the original character attack, native damage and HealthHaver lifecycle.
// This observer records what the native Bashellisk presentation actually does and binds the
// readings into the shared BossPresentationFixtureObservation (N1..N5 + notes).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation BashelliskObservation = new BossPresentationFixtureObservation();
    private static readonly BashelliskObservationState BashelliskState = new BashelliskObservationState();
    // Teardown may stop and close the meter; these make the close idempotent and stop a path that
    // never started the observation from publishing anything.
    private static bool BashelliskStarted;
    private static bool BashelliskSummarized;

    // #318 jammed-replica-body-parts: fixture-only opt-in switches. Both default off; the wrapper
    // passes them through dedicated environment variables and never changes the shared runner argv.
    private static readonly bool BashelliskForceJammed = Environment.GetEnvironmentVariable("ETGM_BOSS_FORCE_JAMMED") == "1";
    private static readonly bool BashelliskJammedPartsTrace = BashelliskForceJammed
        || Environment.GetEnvironmentVariable("ETGM_BOSS_JAMMED_PARTS_TRACE") == "1";
    private const string BashelliskJamHarmonyId = "com.local.etg.boss-presentation-ammoconda-room.jammed-parts";
    private static Harmony BashelliskJamHarmony;
    private static bool BashelliskJamInstalled;
    private static string BashelliskJamBindState = "not-requested";
    private static AIActor BashelliskJamBoundActor;
    private static RoomHandler BashelliskJamBoundRoom;
    private static int BashelliskJamBoundInstance;
    private static int BashelliskJamPlacementConflicts;
    private static bool BashelliskJamStartSeen;
    private static bool BashelliskJamFlagBefore;
    private static bool BashelliskJamFlagAfter;
    private static string BashelliskJamStartResult = "missing";

    private static void RegisterBossFixtureObserver()
    {
        // #318: install before the shared fixture resolves pin/flow/native generation. A boss created
        // after this line still hits the placement postfix; the late-room guard is not used.
        InstallBashelliskJammedPartsHooks();
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-ammoconda-room", issue = 85, bossGuid = "da797878d215453abba824ff902e21b4",
            targetFloor = 2, expectedRoom = "BashelliskRoom01",
            observationSeconds = 240f
        },
        delegate(RealPlayProbe probe, RoomHandler room) {
            return probe.ObserveBashelliskPresentation(room);
        },
        BashelliskObservation,
        // #85 M3c4: a coroutine still running when the process quits never reaches its own
        // `finally`. M3c/M3c2/M3c3 all closed with `closeReason=MISSING(close)` and `RESULT=0`
        // although the death edge had been accepted (edge at 43.9 s; the 55 s fallback would have
        // needed 98.9 s while the window lasted 136.7 s). The shared fixture hands the meter a
        // teardown hook; close and summarize from there so the measured window is never discarded.
        delegate(RealPlayProbe probe) { probe.FinalizeBashelliskObservation(); });
    }

    // #318 jammed-replica-body-parts: fixture-only, opt-in, host-only native hooks.
    // Install happens here, at registration: the shared fixture's registration runs before Flow,
    // pin resolution and native elevator generation, so a boss created later is already covered.
    // The late BossFixtureRoom guard is deliberately NOT used (BossFixtureRoom is only assigned
    // after floor2-ready) and no post-hoc BecomeBlackPhantom repair is performed.
    private static void InstallBashelliskJammedPartsHooks()
    {
        if (!BashelliskForceJammed)
        {
            BashelliskJamBindState = "not-requested";
            return;
        }
        if (BashelliskJamInstalled) return;
        string roleText = instance == null ? "-" : instance.role;
        if (!string.Equals(roleText, BashelliskJamBind.HostRole, StringComparison.Ordinal))
        {
            // Peer B never installs an assignment hook: the jam bit it renders comes only from the
            // product's own mirror. This is recorded, not silently skipped.
            BashelliskJamBindState = "not-host:" + roleText;
            if (instance != null) instance.LogBashelliskJamLine("INSTALL status=skipped reason=not-host role=" + roleText);
            return;
        }
        try
        {
            MethodInfo configure = AccessTools.Method(typeof(AIActor), "ConfigureOnPlacement",
                new Type[] { typeof(RoomHandler) });
            MethodInfo start = AccessTools.Method(typeof(AIActor), "Start");
            MethodInfo placementHandler = typeof(RealPlayProbe).GetMethod("BashelliskJamPlacementPostfix",
                BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo startPrefix = typeof(RealPlayProbe).GetMethod("BashelliskJamStartPrefix",
                BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo startPostfix = typeof(RealPlayProbe).GetMethod("BashelliskJamStartPostfix",
                BindingFlags.Static | BindingFlags.NonPublic);
            if (configure == null || start == null || placementHandler == null
                || startPrefix == null || startPostfix == null)
            {
                BashelliskJamBindState = "INVALID(method-missing:"
                    + (configure == null ? "ConfigureOnPlacement" : "")
                    + (start == null ? ",Start" : "")
                    + (placementHandler == null ? ",PlacementPostfix" : "")
                    + (startPrefix == null ? ",StartPrefix" : "")
                    + (startPostfix == null ? ",StartPostfix" : "") + ")";
                if (instance != null) instance.LogBashelliskJamLine("INSTALL status=INVALID detail=" + BashelliskJamBindState);
                return;
            }
            Harmony harmony = new Harmony(BashelliskJamHarmonyId);
            BashelliskJamHarmony = harmony;
            BashelliskJamInstalled = false;
            harmony.Patch(configure, postfix: new HarmonyMethod(placementHandler));
            harmony.Patch(start, prefix: new HarmonyMethod(startPrefix));
            harmony.Patch(start, postfix: new HarmonyMethod(startPostfix));
            Patches configurePatches = Harmony.GetPatchInfo(configure);
            Patches startPatches = Harmony.GetPatchInfo(start);
            bool configureOwned = BashelliskJamHasPatch(configurePatches, placementHandler, false, BashelliskJamHarmonyId);
            bool startPrefixOwned = BashelliskJamHasPatch(startPatches, startPrefix, true, BashelliskJamHarmonyId);
            bool startPostfixOwned = BashelliskJamHasPatch(startPatches, startPostfix, false, BashelliskJamHarmonyId);
            if (!configureOwned || !startPrefixOwned || !startPostfixOwned)
            {
                BashelliskJamBindState = "INVALID(patch-table:configure=" + (configureOwned ? "1" : "0")
                    + ",startPrefix=" + (startPrefixOwned ? "1" : "0")
                    + ",startPostfix=" + (startPostfixOwned ? "1" : "0") + ")";
                if (instance != null) instance.LogBashelliskJamLine("INSTALL status=INVALID detail=" + BashelliskJamBindState);
                UninstallBashelliskJammedPartsHooks();
                return;
            }
            BashelliskJamInstalled = true;
            BashelliskJamBindState = "installed";
            if (instance != null) instance.LogBashelliskJamLine("INSTALL status=installed owner=" + BashelliskJamHarmonyId
                + " configure=AIActor.ConfigureOnPlacement(RoomHandler)"
                + " start=AIActor.Start"
                + " placementPostfix=" + placementHandler.Name
                + " startPrefix=" + startPrefix.Name
                + " startPostfix=" + startPostfix.Name
                + " patches=configure:1,startPrefix:1,startPostfix:1"
                + " frame=" + Time.frameCount.ToString(CultureInfo.InvariantCulture)
                + " tc=" + Environment.TickCount.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception error)
        {
            BashelliskJamBindState = "INVALID(install-exception:" + error.GetType().Name + ")";
            if (instance != null)
                instance.LogBashelliskJamLine("INSTALL status=INVALID detail=" + error.GetType().Name + " " + error.Message);
            UninstallBashelliskJammedPartsHooks();
        }
    }

    private static bool BashelliskJamHasPatch(Patches patches, MethodInfo handler, bool prefix, string owner)
    {
        if (patches == null || handler == null) return false;
        System.Collections.Generic.IEnumerable<Patch> list = prefix ? patches.Prefixes : patches.Postfixes;
        foreach (Patch patch in list)
            if (patch.owner == owner && patch.PatchMethod == handler) return true;
        return false;
    }

    // Idempotent teardown. It runs from the shared fixture's finalize hook, which is invoked even
    // when the observation coroutine never started, so a window that ends early still unpatchs.
    private static void UninstallBashelliskJammedPartsHooks()
    {
        Harmony harmony = BashelliskJamHarmony;
        BashelliskJamInstalled = false;
        BashelliskJamBoundActor = null;
        BashelliskJamBoundRoom = null;
        BashelliskJamBoundInstance = 0;
        if (harmony != null)
        {
            try { harmony.UnpatchSelf(); }
            catch (Exception error)
            {
                if (instance != null)
                    instance.LogBashelliskJamLine("UNINSTALL status=failed detail=" + error.GetType().Name + " " + error.Message);
                return;
            }
        }
        BashelliskJamHarmony = null;
        if (instance != null && BashelliskForceJammed)
            instance.LogBashelliskJamLine("UNINSTALL status=done previous=" + BashelliskJamBindState
                + " frame=" + Time.frameCount.ToString(CultureInfo.InvariantCulture)
                + " tc=" + Environment.TickCount.ToString(CultureInfo.InvariantCulture));
    }

    // Read-only placement postfix. It binds at most ONE actor for this window and records the
    // native placement facts; it never writes the flag or calls BecomeBlackPhantom.
    private static void BashelliskJamPlacementPostfix(AIActor __instance, RoomHandler room)
    {
        RealPlayProbe probe = instance;
        if (probe == null || __instance == null || !BashelliskJamInstalled) return;
        try
        {
            probe.BashelliskJamPlacement(__instance, room);
        }
        catch (Exception error)
        {
            probe.LogBashelliskJamLine("PLACEMENT-READ-FAILED " + error.GetType().Name + " " + error.Message);
        }
    }

    // Void prefix: it only sets the native ForceBlackPhantom flag on the bound actor, and only
    // while it is still the same reference in the same parent room. It never touches args/returns.
    private static void BashelliskJamStartPrefix(AIActor __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || __instance == null || !BashelliskForceJammed || !BashelliskJamInstalled) return;
        probe.BashelliskJamStartBefore(__instance);
    }

    // Read-only Start postfix: records this actor's own phantom/health facts. It never calls
    // BecomeBlackPhantom or CheckForBlackPhantomness (the product owns the Check prefix).
    private static void BashelliskJamStartPostfix(AIActor __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || __instance == null || !BashelliskJamInstalled) return;
        probe.BashelliskJamStartAfter(__instance);
    }

    // >>> selfcheck-state
    // Unity-free observation state machine. The offline self-check extracts this block verbatim
    // (between the selfcheck-state markers) and compiles it without Unity, so the synthetic
    // frame sequences exercise the real code rather than a copy.
    public struct BashelliskHostSample
    {
        public bool BossPresent;
        public bool HeadPresent;
        public bool HasSegments;
        public int Segments;
        public bool HasPickups;
        public int Pickups;
        public bool MidPickup;
        public bool HasHealth;
        public float Hp;
        public float HpMax;
        public bool Alive;
        public string Clip;
    }

    public struct BashelliskClientSample
    {
        public bool ReplicaPresent;
        public bool HasFrames;
        public int Frames;
        public int Parts;
        public bool HeadController;
        public bool HasDeathStreams;
        public int DeathStreams;
        public int DeathClosed;
        public int DeathViews;
        public bool DeathTerminal;
        public bool ReplicaAlive;
        // The death view DESTROYS the replica, so the replica's own part count can never be read
        // in the frames that carry a death. These are the death view's own objects
        // (`EtgmBashelliskDeath_<enemy>_<id>` sprites and `EtgmBashelliskDeathFx_<id>` systems),
        // which is the per-segment death presentation the claim is actually about.
        public bool HasDeathViewObjects;
        public int DeathViewParts;
        public int DeathViewEffects;
    }

    public sealed class BashelliskObservationState
    {
        public const string MissingPickups = "MISSING(pickups)";
        public const string MissingSegments = "MISSING(segments)";
        public const string MissingDeathStreams = "MISSING(death-streams)";

        public float Now;
        public int Samples;
        public bool HostSeen, HostHeadSeen, HostDeath, HostRetired;
        public bool ClientSeen, ClientDeath, ClientRetired;
        public bool PickupMissing, SegmentMissing, DeathStreamMissing;
        public int HostSegmentsFirst = -1, HostSegmentsMax, HostSegmentsLast, GrowEvents;
        public int PickupMax, MidPickupEdges;
        public bool MidPickupWas, FeedCompleted;
        public int DeathSegmentsMax, DeathSegmentsMin = -1;
        public int ClientFramesMax, ClientPartsMax, ClientPartsFirst = -1, ClientPartsAtDeath;
        public int ClientDeathViewPartPeak, ClientDeathViewEffectPeak;
        public bool ClientDeathViewSeen;
        public bool ClientGrowthSeen, TerminalSeen, HeadControllerSeen, DeathStreamSeen;
        public string StatusOverride = "";

        public string PendingStatus
        {
            get
            {
                if (!string.IsNullOrEmpty(StatusOverride)) return StatusOverride;
                return "INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)";
            }
        }

        public void PushStatus(string status) { StatusOverride = status; }
        public int DeathStreamsMax, DeathClosedMax, DeathViewsMax;
        public float HpFirst = -1f, HpLast, HpMax;
        public float FightSeconds = -1f, DeathSeconds = -1f, RetireSeconds = -1f;
        public float DeathEdgeAt = -1f, RetireAt = -1f, ClientDeathAt = -1f, HostFirstAt = -1f;
        public bool DeathEdgeInferred;
        public bool HpPositiveSeen;
        public bool DisappearNoEvidence;
        public int LastHostFrame = -1, DisappearFrame = -1;
        public float HpStart = -1f, HpAtLastSample = -1f;
        public bool RoomClearedAtDisappear;
        public bool PostKillHoldSeen;
        public bool InPostKillHold;
        public string LastHostLine = "", LastClientLine = "";
        public string Clip = "-";

        public void Host(BashelliskHostSample sample, float now, int frame, bool roomCleared)
        {
            Now = now;
            Samples++;
            if (!sample.BossPresent)
            {
                // #85 M3c2 (Lead guard against false positives): a present->absent transition only
                // counts as the death edge when the actor carried death evidence -- last health above
                // zero AND either the room was already cleared (post-kill hold) or health had dropped
                // below its starting value. Room changes, resets and despawns also remove the actor,
                // so without this guard a missing boss would be recorded as a kill.
                if (HostSeen && !HostDeath)
                {
                    DisappearFrame = frame;
                    RoomClearedAtDisappear = roomCleared;
                    InPostKillHold = PostKillHoldSeen || roomCleared;
                    bool healthDrop = HpStart > 0f && HpAtLastSample > 0f && HpAtLastSample < HpStart;
                    bool evidence = HpAtLastSample > 0f && (roomCleared || healthDrop);
                    if (evidence)
                    {
                        HostDeath = true;
                        DeathEdgeInferred = true;
                        DeathEdgeAt = now;
                    }
                    else DisappearNoEvidence = true;
                }
                if (HostSeen) HostRetired = true;
                if (HostRetired && RetireAt < 0f) RetireAt = now;
                return;
            }
            HostSeen = true;
            LastHostFrame = frame;
            if (roomCleared) PostKillHoldSeen = true;
            if (HostFirstAt < 0f) HostFirstAt = now;
            if (sample.HasHealth)
            {
                if (HpFirst < 0f) HpFirst = sample.Hp;
                if (HpStart < 0f) HpStart = sample.Hp;
                HpAtLastSample = sample.Hp;
                if (sample.Hp > 0f && sample.Alive) HpPositiveSeen = true;
                HpLast = sample.Hp;
                if (sample.HpMax > HpMax) HpMax = sample.HpMax;
                if (!sample.Alive || sample.Hp <= 0f)
                {
                    if (!HostDeath) { HostDeath = true; DeathEdgeAt = now; }
                }
            }
            if (sample.HeadPresent)
            {
                HostHeadSeen = true;
                if (!string.IsNullOrEmpty(sample.Clip)) Clip = sample.Clip;
                if (sample.HasSegments)
                {
                    int segments = sample.Segments;
                    if (HostSegmentsFirst < 0) HostSegmentsFirst = segments;
                    if (Samples > 1 && segments > HostSegmentsLast) GrowEvents++;
                    if (segments > HostSegmentsMax) HostSegmentsMax = segments;
                    HostSegmentsLast = segments;
                    if (HostDeath)
                    {
                        if (segments > DeathSegmentsMax) DeathSegmentsMax = segments;
                        if (DeathSegmentsMin < 0 || segments < DeathSegmentsMin) DeathSegmentsMin = segments;
                    }
                }
                else SegmentMissing = true;
                if (sample.HasPickups)
                {
                    if (sample.Pickups > PickupMax) PickupMax = sample.Pickups;
                    bool mid = sample.MidPickup;
                    if (mid && !MidPickupWas) MidPickupEdges++;
                    if (!mid && MidPickupWas) FeedCompleted = true;
                    MidPickupWas = mid;
                }
                else PickupMissing = true;
            }
        }

        public void Client(BashelliskClientSample sample, float now)
        {
            Now = now;
            // The peer's window is measured by the same counter as the authority's. Without this the
            // receipt printed `samples=0` for a peer that had been sampling all along, which reads as
            // "the peer never ran" and hides both the frames and the retirement it did observe.
            Samples++;
            // #347/#85: a death view replaces (destroys) the replica, so the replica-absent early
            // return used to discard EVERY death-stream reading in the only frames that carry one.
            // Retirement is recorded here, but the independent stream readings below always run.
            if (!sample.ReplicaPresent)
            {
                if (ClientSeen && ClientFramesMax > 0 && ClientPartsMax > 0) ClientRetired = true;
            }
            else
            {
                ClientSeen = true;
                if (sample.HeadController) HeadControllerSeen = true;
                if (!sample.ReplicaAlive)
                {
                    if (!ClientDeath) { ClientDeath = true; ClientDeathAt = now; }
                    if (ClientPartsAtDeath <= 0) ClientPartsAtDeath = ClientPartsMax;
                }
                if (sample.HasFrames)
                {
                    if (sample.Frames > ClientFramesMax) ClientFramesMax = sample.Frames;
                    if (sample.Parts > ClientPartsMax) ClientPartsMax = sample.Parts;
                    if (ClientPartsFirst < 0 && sample.Parts > 0) ClientPartsFirst = sample.Parts;
                    if (ClientPartsFirst >= 0 && sample.Parts > ClientPartsFirst) ClientGrowthSeen = true;
                }
            }
            if (sample.HasDeathViewObjects)
            {
                if (sample.DeathViewParts > ClientDeathViewPartPeak) ClientDeathViewPartPeak = sample.DeathViewParts;
                if (sample.DeathViewEffects > ClientDeathViewEffectPeak) ClientDeathViewEffectPeak = sample.DeathViewEffects;
                if (sample.DeathViewParts > 0 || sample.DeathViewEffects > 0)
                {
                    // This block is compiled without Unity by the offline self-check, so it must
                    // not reach the fixture logger; the Unity-side sampler logs the same fact.
                    ClientDeathViewSeen = true;
                    ClientDeath = true;
                }
            }
            if (sample.HasDeathStreams)
            {
                if (sample.DeathStreams > DeathStreamsMax) DeathStreamsMax = sample.DeathStreams;
                if (sample.DeathClosed > DeathClosedMax) DeathClosedMax = sample.DeathClosed;
                if (sample.DeathViews > DeathViewsMax) DeathViewsMax = sample.DeathViews;
                if (sample.DeathTerminal) TerminalSeen = true;
                DeathStreamSeen = true;
                if (sample.DeathStreams > 0 || sample.DeathClosed > 0) ClientDeath = true;
            }
            else if (ClientDeath && !DeathStreamSeen) DeathStreamMissing = true;
        }

        public void Intro(bool seen, int startFrame, int endFrame, int clientPhases, int clientIntroSprites)
        {
            IntroSeen = seen;
            IntroStartFrame = startFrame;
            IntroEndFrame = endFrame;
            ClientIntroPhases = clientPhases;
            ClientIntroSprites = clientIntroSprites;
        }

        public bool IntroSeen;
        public int IntroStartFrame = -1, IntroEndFrame = -1, ClientIntroPhases, ClientIntroSprites;

        // fight -> death -> retire stage timing (bounded); -1 means the stage never happened.
        // CloseStages is idempotent: the loop exit, the wall-clock fallback and the teardown path all
        // call it, but only the first call is allowed to produce numbers (otherwise two closes would
        // double-count and the receipt could not tell a fallback from a normal close).
        public bool ClosedStages;
        public string CloseReason = "";
        public bool DeathClosed;
        public float FallbackAfterSeconds = -1f;

        public void CloseStages(string reason)
        {
            if (ClosedStages) return;
            ClosedStages = true;
            CloseReason = reason;
            ComputeStages();
        }

        public void CloseStages()
        {
            CloseStages("loop-exit");
        }

        // The death stage closes on the ACCEPTED death edge, never on the presence of post-death
        // segment readings: the live boss is destroyed in the same frame its health hits zero, so
        // requiring readings kept the stage open forever. The readings stay honest: when the actor is
        // removed the segment fields keep unobserved(phase-absent:post-death-actor-removed).
        private void ComputeStages()
        {
            DeathClosed = HostDeath;
            if (DeathClosed && HostFirstAt >= 0f) FightSeconds = DeathEdgeAt - HostFirstAt;
            if (DeathClosed) DeathSeconds = ((HostRetired && RetireAt >= 0f) ? RetireAt : Now) - DeathEdgeAt;
            if (HostRetired && RetireAt >= 0f) RetireSeconds = Now >= RetireAt ? Now - RetireAt : 0f;
        }

        public bool RetireComplete { get { return HostRetired && ClientRetired; } }

        public bool DeathChainComplete
        {
            get
            {
                bool segmentsDestroyed = DeathSegmentsMin >= 0 && HostSegmentsMax > 0 && HostSegmentsMax - DeathSegmentsMin >= 1;
                return HostDeath && segmentsDestroyed && ClientDeath && TerminalSeen;
            }
        }

        private static string Mark(bool ok, string value, string phase)
        {
            return ok ? value : "unobserved(phase-absent:" + phase + ")";
        }

        public void Summarize(out string n1, out string n2, out string n3, out string n4, out string n5, out string notes)
        {
            n1 = "intro seen=" + (IntroSeen ? 1 : 0) + " start=" + IntroStartFrame + " end=" + IntroEndFrame
                + " clientPhases=" + ClientIntroPhases + " clientIntroSprites=" + ClientIntroSprites
                + " introSource=generic-gull-only";
            string scope = Role == "A" ? "roleScope=host " : "roleScope=client ";
            n2 = scope + "hostSegments first=" + (SegmentMissing ? MissingSegments : HostSegmentsFirst.ToString(CultureInfo.InvariantCulture))
                + " max=" + (SegmentMissing ? MissingSegments : HostSegmentsMax.ToString(CultureInfo.InvariantCulture))
                + " last=" + (SegmentMissing ? MissingSegments : HostSegmentsLast.ToString(CultureInfo.InvariantCulture))
                + " growEvents=" + (SegmentMissing ? MissingSegments : GrowEvents.ToString(CultureInfo.InvariantCulture))
                + " clientFramesMax=" + Mark(ClientFramesMax > 0, ClientFramesMax.ToString(CultureInfo.InvariantCulture), "no-replica-frames")
                + " clientPartsMax=" + Mark(ClientPartsMax > 0, ClientPartsMax.ToString(CultureInfo.InvariantCulture), "no-replica-parts");
            n3 = scope + "pickupMax=" + (PickupMissing ? MissingPickups : PickupMax.ToString(CultureInfo.InvariantCulture))
                + " midPickupEdges=" + (PickupMissing ? MissingPickups : MidPickupEdges.ToString(CultureInfo.InvariantCulture))
                + " feedCompleted=" + (PickupMissing ? MissingPickups : (FeedCompleted ? "1" : "0"))
                + " grows=" + GrowEvents + " clientPartsGrowth=" + (ClientGrowthSeen ? 1 : 0);
            string postDeathAbsent = DeathEdgeInferred && DeathSegmentsMin < 0 ? "unobserved(phase-absent:post-death-actor-removed)" : null;
            string noEvidence = DisappearNoEvidence && !HostDeath ? "unobserved(present-disappeared-without-death-evidence)" : null;
            string gone = DeathSegmentsMin >= 0 && HostSegmentsMax > 0
                ? (HostSegmentsMax - DeathSegmentsMin).ToString(CultureInfo.InvariantCulture) : "unobserved(phase-absent:no-death-edge)";
            n4 = "hostDeath=" + (HostDeath ? "1" : (DisappearNoEvidence ? "0(present-disappeared-without-death-evidence)" : "0"))
                + " deathSegments=" + (postDeathAbsent ?? Mark(DeathSegmentsMax > 0, DeathSegmentsMax.ToString(CultureInfo.InvariantCulture), "no-death-edge"))
                + " deathSegmentsMin=" + (postDeathAbsent ?? Mark(DeathSegmentsMin >= 0, DeathSegmentsMin.ToString(CultureInfo.InvariantCulture), "no-death-edge"))
                + " gone=" + (postDeathAbsent ?? gone) + " deathEdgeInferred=" + (DeathEdgeInferred ? 1 : 0)
                + " clientDeath=" + (ClientDeath ? 1 : 0)
                + " clientDeathStreams=" + (DeathStreamMissing ? MissingDeathStreams : DeathStreamsMax.ToString(CultureInfo.InvariantCulture))
                + " closed=" + (DeathStreamMissing ? MissingDeathStreams : DeathClosedMax.ToString(CultureInfo.InvariantCulture))
                + " views=" + (DeathStreamMissing ? MissingDeathStreams : DeathViewsMax.ToString(CultureInfo.InvariantCulture))
                + " terminal=" + (DeathStreamMissing ? MissingDeathStreams : (TerminalSeen ? "1" : "0"))
                + " clientDeathPartPeak=" + Mark(ClientDeathViewPartPeak > 0, ClientDeathViewPartPeak.ToString(CultureInfo.InvariantCulture), "no-death-view-parts")
                + " clientDeathEffectPeak=" + Mark(ClientDeathViewEffectPeak > 0, ClientDeathViewEffectPeak.ToString(CultureInfo.InvariantCulture), "no-death-view-effects")
                + " clientReplicaPartsAtDeath=" + Mark(ClientPartsAtDeath > 0, ClientPartsAtDeath.ToString(CultureInfo.InvariantCulture), "replica-destroyed-by-death-view");
            n5 = "hostRetired=" + (HostRetired ? 1 : 0) + " clientRetired=" + (ClientRetired ? 1 : 0)
                + " headController=" + (HeadControllerSeen ? 1 : 0) + " samples=" + Samples;
            notes = "product=" + Product + " role=" + Role + " room=" + Room + " samples=" + Samples
                + " hpFirst=" + Fmt(HpFirst) + " hpLast=" + Fmt(HpLast) + " hpMax=" + Fmt(HpMax)
                + " stageSeconds=" + (ClosedStages
                    ? "{fight=" + (DeathClosed ? Fmt(FightSeconds) : "-1(reason=no-edge)")
                      + ",death=" + (DeathClosed ? Fmt(DeathSeconds) : "-1(reason=no-edge)")
                      + ",retire=" + (HostRetired ? Fmt(RetireSeconds) : "-1(reason=no-retire)") + "}"
                    : "null")
                + " closeReason=" + (ClosedStages ? CloseReason : "MISSING(close)")
                + " summarize-reason=" + (ClosedStages ? CloseReason : "pending")
                + " fallbackAfterSeconds=" + (ClosedStages && CloseReason == "wallclock-fallback" ? Fmt(FallbackAfterSeconds) : "-1")
                + " deathChain=" + (DeathClosed ? "closed-by-death-edge" : "pending")
                + " fixtureHealthTopLevel=" + (FixtureHealthRead ? FixtureHealthMax.ToString("0.0", CultureInfo.InvariantCulture) : "MISSING(fixture-health)") + "/0.0/true"
                + " hpAtLastSample=" + (HpAtLastSample >= 0f ? HpAtLastSample.ToString("0.0", CultureInfo.InvariantCulture) : "MISSING(hp-at-last-sample)")
                + " hpStart=" + (HpStart >= 0f ? HpStart.ToString("0.0", CultureInfo.InvariantCulture) : "MISSING(hp-start)")
                + " disappearFrame=" + DisappearFrame + " lastHostFrame=" + LastHostFrame
                + " roomClearedAtDisappear=" + (RoomClearedAtDisappear ? "true" : "false")
                + " inPostKillHold=" + (InPostKillHold ? "true" : "false")
                + " deathEdgeInferred=" + (DeathEdgeInferred ? "1" : "0") + " deathEvidence=" + (HostDeath ? "accepted" : (DisappearNoEvidence ? "rejected" : "absent"))
                + " retire=" + (RetireComplete ? "complete" : "pending");
        }

        public string Product = "unavailable", Role = "-", Room = "unavailable";
        public float FixtureHealthMax = -1f;
        public bool FixtureHealthRead;

        public void FixtureHealth(float maxHp)
        {
            if (maxHp > 0f) { FixtureHealthMax = maxHp; FixtureHealthRead = true; }
        }

        private static string Fmt(float value)
        {
            return value < 0f ? "-1" : value.ToString("0.0", CultureInfo.InvariantCulture);
        }
    }

    // #318 jammed-replica-body-parts: Unity-free part identity/criteria.
    // The real hook and sampler feed these rows; the offline self-check compiles the same code,
    // so the rules below are the ones a native window is judged by, not a copy.
    public sealed class BashelliskPartReading
    {
        public string Role = "-";
        public int Wire = -1;                      // 0..65535 are legal wire ids; -1 means unknown.
        public string Guid = "missing";
        public int ActorInstance;
        public int SpriteInstance;
        public int PartIndex = -1;
        public int PrefabIndex = -1;               // product BodyPrefabIndex: -1 = unbound.
        public string NodeName = "missing";
        public int SpriteId = -1;
        public string Collection = "missing";
        public bool RendererEnabled;
        public bool ActiveInHierarchy;
        public bool HasSprite;
        public bool MissingMaterial;
        public string ShaderName = "missing";
        public bool HasGradient;
        public bool HasContrast;
        public bool HasApplyFade;
        public float Gradient = float.NaN;
        public float Contrast = float.NaN;
        public float ApplyFade = float.NaN;
        public bool HasExpectedProperties;
        public float ExpectedGradient = float.NaN;
        public float ExpectedContrast = float.NaN;
        public string OverrideShader = "null";
        public bool UsesOverrideMaterial;
        public bool Phantom;
        public bool Root;
        public bool OwnedByHealthBodySprites;
        public int BodySpriteIndex = -1;
        public string IdentityMismatch = "";

        public bool Visible
        {
            get { return HasSprite && !MissingMaterial && RendererEnabled && ActiveInHierarchy; }
        }
    }

    public sealed class BashelliskPartSet
    {
        public string Role = "-";
        public bool RootPresent;
        public bool RootPhantom;
        public string RootShader = "missing";
        public bool FrameConflict;
        public bool MultipleLifetimes;
        public readonly List<BashelliskPartReading> Parts = new List<BashelliskPartReading>();
    }

    // The placement facts the hook reads. Kept separate from AIActor so the offline self-check can
    // exercise every rejection without Unity.
    public sealed class BashelliskJamBindRequest
    {
        public string Role = "-";
        public bool Enabled;
        public bool HasPlacement;
        public string Guid = "missing";
        public string RoomName = "missing";
        public bool BossCategory;
        public bool HealthyBoss;
        public bool NativeIsNormalEnemy;
        public bool CompanionOwned;
        public bool PreventBlackPhantom;
    }

    public static class BashelliskJamBind
    {
        public const string TargetGuid = "da797878d215453abba824ff902e21b4";
        public const string TargetRoom = "BashelliskRoom01";
        public const string HostRole = "A";

        // The exact native gate: host role, explicit opt-in, a real ConfigureOnPlacement of the
        // authored boss prefab in the authored boss room, and the same normal/non-companion/!Prevent
        // conditions AIActor.CheckForBlackPhantomness itself uses.
        public static bool Admits(BashelliskJamBindRequest request, out string reason)
        {
            reason = "";
            if (request == null) { reason = "no-request"; return false; }
            if (!request.Enabled) { reason = "disabled"; return false; }
            if (!string.Equals(request.Role, HostRole, StringComparison.Ordinal))
            {
                reason = "role-not-host:" + request.Role;
                return false;
            }
            if (!request.HasPlacement) { reason = "missing-placement"; return false; }
            if (!string.Equals(request.Guid, TargetGuid, StringComparison.OrdinalIgnoreCase))
            {
                reason = "wrong-guid:" + request.Guid;
                return false;
            }
            if (!string.Equals(request.RoomName, TargetRoom, StringComparison.Ordinal))
            {
                reason = "wrong-room:" + request.RoomName;
                return false;
            }
            if (!request.BossCategory) { reason = "not-boss-category"; return false; }
            if (!request.HealthyBoss) { reason = "not-healthy-boss"; return false; }
            if (!request.NativeIsNormalEnemy) { reason = "not-normal-enemy"; return false; }
            if (request.CompanionOwned) { reason = "companion"; return false; }
            if (request.PreventBlackPhantom) { reason = "prevent-black-phantom"; return false; }
            return true;
        }

        // Start may only write the flag for the one actor that ConfigureOnPlacement bound, and only
        // while it still points at the same room. Already-jammed is not rewritten (no-op is honest).
        public static bool ShouldForce(bool enabled, bool bound, bool sameActor, bool sameRoom,
            bool alreadyJammed, out string reason)
        {
            reason = "";
            if (!enabled) { reason = "disabled"; return false; }
            if (!bound) { reason = "unbound"; return false; }
            if (!sameActor) { reason = "actor-changed"; return false; }
            if (!sameRoom) { reason = "parent-room-mismatch"; return false; }
            if (alreadyJammed) { reason = "already-jammed"; return false; }
            return true;
        }

        public static bool ShouldForceCurrent(bool installed, BashelliskJamBindRequest current,
            bool bound, bool sameActor, bool sameRoom, bool alreadyJammed, out string reason)
        {
            reason = "not-installed";
            if (!installed) return false;
            if (!Admits(current, out reason)) return false;
            return ShouldForce(current.Enabled, bound, sameActor, sameRoom, alreadyJammed, out reason);
        }

        // Environment.TickCount wraps on the 32-bit signed boundary; every comparison in this
        // fixture and in the analyzer goes through this subtraction instead of raw <, >.
        public static long SubMs(int later, int earlier)
        {
            return unchecked(later - earlier);
        }

        public static bool WithinWindow(int a, int b, int windowMs)
        {
            long delta = SubMs(a, b);
            if (delta < 0) delta = -delta;
            return delta <= windowMs;
        }
    }

    public static class BashelliskPartCriteria
    {
        public const string StandardShader = "Brave/LitCutoutUberPhantom";
        public const float ParameterTolerance = 0.0001f;

        public static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        // One part verdict. A hidden part is not evidence either way; a visible part must carry this
        // side's own phantom material, or the control's original material, not the other side's.
        public static string JudgePart(BashelliskPartReading part, bool expectPhantom)
        {
            if (part == null) return "blocked(no-part-row)";
            if (!string.IsNullOrEmpty(part.IdentityMismatch)) return "blocked(identity:" + part.IdentityMismatch + ")";
            if (part.Wire < 0) return "blocked(wire-unknown)";
            if (part.PrefabIndex < 0) return "blocked(missing-prefab)";
            if (part.PrefabIndex > 255) return "blocked(prefab-out-of-range)";
            if (!part.HasSprite) return "blocked(no-sprite)";
            if (part.MissingMaterial) return "blocked(missing-material)";
            if (!part.Visible) return "hidden";
            if (!expectPhantom)
            {
                if (part.Phantom) return "failed(phantom-in-control)";
                if (string.Equals(part.ShaderName, StandardShader, StringComparison.Ordinal))
                    return "failed(phantom-shader-in-control)";
                return "ok-control";
            }
            if (!part.Phantom) return "failed(not-phantom:part)";
            if (!string.Equals(part.OverrideShader, "null", StringComparison.Ordinal))
            {
                // This round only judges the standard phantom shader's parameter semantics; an
                // override is recorded as uncovered instead of being counted as a positive.
                if (string.Equals(part.ShaderName, part.OverrideShader, StringComparison.Ordinal))
                    return "uncovered(override-shader-parameters)";
                return "failed(override-shader-not-applied:" + part.ShaderName + ")";
            }
            if (!string.Equals(part.ShaderName, StandardShader, StringComparison.Ordinal))
                return "failed(wrong-shader:" + part.ShaderName + ")";
            if (!part.HasGradient || !part.HasContrast || !part.HasApplyFade) return "blocked(missing-properties)";
            if (!IsFinite(part.Gradient) || !IsFinite(part.Contrast) || !IsFinite(part.ApplyFade))
                return "blocked(non-finite-properties)";
            if (part.ApplyFade != 0f)
                return "failed(apply-fade:" + part.ApplyFade.ToString("0.####", CultureInfo.InvariantCulture) + ")";
            if (!part.HasExpectedProperties) return "blocked(missing-expected-properties)";
            if (!IsFinite(part.ExpectedGradient) || !IsFinite(part.ExpectedContrast))
                return "blocked(non-finite-expected-properties)";
            if (Math.Abs(part.Gradient - part.ExpectedGradient) > ParameterTolerance
                || Math.Abs(part.Contrast - part.ExpectedContrast) > ParameterTolerance)
                return "failed(parameter-mismatch)";
            return "ok-phantom";
        }

        // Whole-transaction verdict. A root reading alone never satisfies a part positive: the
        // caller must supply at least one visible PART row, exactly like the analyzer.
        public static void JudgeSet(BashelliskPartSet set, bool expectPhantom, out string status, out string reason)
        {
            status = "blocked";
            reason = "no-sample";
            if (set == null) return;
            if (set.FrameConflict) { status = "failed"; reason = "identity:frame-conflict"; return; }
            if (set.MultipleLifetimes) { status = "blocked"; reason = "multiple-lifetimes"; return; }
            if (set.Parts == null || set.Parts.Count == 0) { status = "blocked"; reason = "no-parts"; return; }
            if (!set.RootPresent) { status = "blocked"; reason = "root-missing"; return; }
            if (expectPhantom && !set.RootPhantom) { status = "failed"; reason = "root-not-jammed"; return; }
            if (!expectPhantom && set.RootPhantom) { status = "failed"; reason = "root-jammed-in-control"; return; }
            int visible = 0, failures = 0, blocked = 0, uncovered = 0;
            string firstFailure = "", firstBlocked = "";
            for (int i = 0; i < set.Parts.Count; i++)
            {
                BashelliskPartReading part = set.Parts[i];
                // The root is recorded as its own row; a root reading alone never counts as a part
                // positive, exactly like the analyzer's rule.
                if (part.Root) continue;
                if (!string.Equals(part.Role, set.Role, StringComparison.Ordinal))
                {
                    failures++;
                    if (firstFailure.Length == 0) firstFailure = "failed(role-mismatch:" + part.Role + ")";
                    continue;
                }
                if (!string.Equals(part.Guid, BashelliskJamBind.TargetGuid, StringComparison.OrdinalIgnoreCase))
                {
                    blocked++;
                    if (firstBlocked.Length == 0) firstBlocked = "blocked(guid-mismatch:" + part.Guid + ")";
                    continue;
                }
                string verdict = JudgePart(part, expectPhantom);
                if (verdict == "hidden") continue;
                if (verdict.StartsWith("ok-", StringComparison.Ordinal)) { visible++; continue; }
                if (verdict.StartsWith("uncovered", StringComparison.Ordinal)) { visible++; uncovered++; continue; }
                if (verdict.StartsWith("blocked", StringComparison.Ordinal))
                {
                    blocked++;
                    if (firstBlocked.Length == 0) firstBlocked = verdict;
                    continue;
                }
                failures++;
                if (firstFailure.Length == 0) firstFailure = verdict;
            }
            if (failures > 0) { status = "failed"; reason = firstFailure; return; }
            if (blocked > 0) { status = "blocked"; reason = firstBlocked; return; }
            if (visible == 0) { status = "blocked"; reason = "no-visible-part"; return; }
            if (uncovered == visible) { status = "blocked"; reason = "uncovered(override-shader-parameters)"; return; }
            status = "passed";
            reason = expectPhantom ? "visible-parts-phantom" : "visible-parts-original";
            if (uncovered > 0) reason += ";uncovered(override-shader-parameters:" + uncovered.ToString(CultureInfo.InvariantCulture) + ")";
        }
    }
    // <<< selfcheck-state

    private string BashelliskProductIdentity()
    {
        return Environment.GetEnvironmentVariable("ETGM_CANDIDATE_COMMIT") ?? "uncommitted";
    }

    private IEnumerator ObserveBashelliskPresentation(RoomHandler room)
    {
        BashelliskStarted = true;
        // #86 capability: the shared fixture now writes the fixture-health triple to the receipt top
        // level. Supply the real values the shared #314 path enforces (max 100, not requested, no refill);
        // a driver that stays silent would leave MISSING(...) in the receipt.
        BossFixtureProvideFixtureHealth(100f, 0f, true);
        BashelliskState.Product = BashelliskProductIdentity();
        BashelliskState.Role = role ?? "-";
        BashelliskState.Room = room == null ? "no-room" : room.GetRoomName() + "@" + (room.area == null ? "no-area" : room.area.basePosition.ToString());
        float started = Time.realtimeSinceStartup;
        float limit = started + BossFixtureRegistrationIdentity.observationSeconds;
        float next = 0f;
        float deathEdgeAt = -1f;
        float deathCapUntil = float.MaxValue;
        bool deathLogged = false;
        // Wall-clock fallback: the close timer starts only AFTER an accepted death edge (never at
        // coroutine start), so a slow fight cannot be truncated. 55 s stays inside the 60 s death cap.
        BashelliskState.FallbackAfterSeconds = 55f;
        BossFixtureLogBoth("BASHELLISK-BEGIN role=" + role + " product=" + BashelliskState.Product + " room=" + BashelliskState.Room
            + " bossGuid=" + BossFixtureRegistrationIdentity.bossGuid + " targetFloor=" + BossFixtureRegistrationIdentity.targetFloor
            + " observationSeconds=" + BossFixtureRegistrationIdentity.observationSeconds.ToString("0", CultureInfo.InvariantCulture));
        try
        {
        while (Time.realtimeSinceStartup < limit)
        {
            float now = Time.realtimeSinceStartup - started;
            if (Time.realtimeSinceStartup >= next)
            {
                next = Time.realtimeSinceStartup + 0.25f;
                SampleBashellisk(room, now);
                // #318: independent transaction line, never folded into the partText/200-char dedup.
                SampleBashelliskJammedParts(room);
                PublishBashelliskObserved();
                SampleBashelliskDeathMaterials();
                // #318 boss health bar meter: off by default. When on, the extra read happens in its
                // own end-of-frame pass AFTER the three calls above, so their order is unchanged and
                // a disabled window gets no extra yield, scan or line. `phase=end-of-frame` names
                // this meter's sampling point only; it is not proof that the controller's own
                // LateUpdate ran in this frame.
                if (BashelliskBossBarTrace)
                {
                    yield return new WaitForEndOfFrame();
                    SampleBashelliskBossBar(room);
                }
            }
            if (BashelliskState.DeathClosed && !deathLogged)
            {
                deathLogged = true;
                BossFixtureLogBoth("BASHELLISK-RESULT phase=host deathChain=" + (BashelliskState.DeathClosed ? "closed-by-death-edge" : "pending")
                    + " summarize-reason=" + BashelliskState.CloseReason + " stageSeconds=" + DescribeStages());
            }
            if (BashelliskState.HostDeath && deathEdgeAt < 0f)
            {
                deathEdgeAt = now;
                deathCapUntil = Time.realtimeSinceStartup + 60f;
                BossFixtureLogBoth("BASHELLISK-DEATH-HOST phase=host edge=1 inferred=" + (BashelliskState.DeathEdgeInferred ? "1" : "0")
                    + " segmentsLast=" + BashelliskState.HostSegmentsLast
                    + " segmentsMax=" + BashelliskState.HostSegmentsMax
                    + " hpLast=" + BashelliskState.HpLast.ToString("0.0", CultureInfo.InvariantCulture)
                    + " seconds=" + now.ToString("0.0", CultureInfo.InvariantCulture));
            }
            if (!BashelliskState.ClosedStages && BashelliskState.HostDeath
                && now - BashelliskState.DeathEdgeAt >= BashelliskState.FallbackAfterSeconds)
            {
                BashelliskState.CloseStages("wallclock-fallback");
                BossFixtureLogBoth("BASHELLISK-RESULT phase=host deathChain=" + (BashelliskState.DeathClosed ? "closed-by-death-edge" : "pending")
                    + " summarize-reason=wallclock-fallback stageSeconds=" + DescribeStages() + " edgeAt=" + BashelliskState.DeathEdgeAt.ToString("0.0", CultureInfo.InvariantCulture)
                    + " fallbackAfterSeconds=" + BashelliskState.FallbackAfterSeconds.ToString("0.0", CultureInfo.InvariantCulture));
                SummarizeBashelliskObservation();
                break;
            }
            bool complete = BashelliskState.DeathClosed && BashelliskState.RetireComplete && BashelliskState.ClientDeath;
            if (complete)
            {
                BashelliskState.CloseStages("loop-exit");
                BossFixtureLogBoth("BASHELLISK-RESULT phase=host deathChain=closed-by-death-edge summarize-reason=loop-exit stageSeconds=" + DescribeStages());
                SummarizeBashelliskObservation();
                break;
            }
            if (deathEdgeAt >= 0f && Time.realtimeSinceStartup > deathCapUntil)
            {
                BashelliskState.CloseStages("wallclock-fallback");
                BashelliskState.PushStatus("INCOMPLETE(death-chain-timeout)");
                BossFixtureLogBoth("BASHELLISK-TIMEOUT death-chain seconds=" + now.ToString("0.0", CultureInfo.InvariantCulture)
                    + " summarize-reason=wallclock-fallback stageSeconds=" + DescribeStages());
                SummarizeBashelliskObservation();
                break;
            }
            yield return null;
        }
        }
        finally
        {
            // #85 M3c2: the measurement must land even when the death edge is never resolved;
            // previously an unresolved loop skipped CloseStages/Summarize entirely and the receipt
            // carried stageSeconds=-1 with no DEATH-HOST/RESULT lines.
            SampleBashellisk(room, Time.realtimeSinceStartup - started);
            BashelliskState.CloseStages("teardown");
            SummarizeBashelliskObservation();
        }
    }

    // Teardown hook (registered with the shared fixture). Idempotent through CloseStages and the
    // summary guard: a meter that already closed keeps its first close reason and publishes once.
    internal void FinalizeBashelliskObservation()
    {
        // #318: the hook teardown runs even when the observer coroutine never started, so a window
        // that ends before registration is fully reverted too.
        UninstallBashelliskJammedPartsHooks();
        if (!BashelliskStarted) return;
        BashelliskState.CloseStages("teardown");
        SummarizeBashelliskObservation();
    }

    private void LogBashelliskJamLine(string text)
    {
        BossFixtureLogBoth("BASHELLISK-JAM-" + text);
    }

    // ---------------------------------------------------------------- #318 native hooks
    private void BashelliskJamPlacement(AIActor actor, RoomHandler room)
    {
        // Bounded binding: one actor per window. A second placement of the same identity is a
        // conflict and is recorded instead of silently replacing the reference.
        if (BashelliskJamBoundActor != null && !object.ReferenceEquals(BashelliskJamBoundActor, actor))
        {
            BashelliskJamPlacementConflicts++;
            LogBashelliskJamLine("PLACEMENT status=conflict role=" + role
                + " boundInstance=" + BashelliskJamBoundInstance.ToString(CultureInfo.InvariantCulture)
                + " seenInstance=" + BashelliskJamInstance(actor).ToString(CultureInfo.InvariantCulture)
                + " conflicts=" + BashelliskJamPlacementConflicts.ToString(CultureInfo.InvariantCulture)
                + " frame=" + Time.frameCount.ToString(CultureInfo.InvariantCulture)
                + " tc=" + Environment.TickCount.ToString(CultureInfo.InvariantCulture));
            return;
        }
        string guid = actor.EnemyGuid ?? "missing";
        string roomName = room == null || room.area == null ? "missing" : (room.GetRoomName() ?? "missing");
        string roomCategory = room == null || room.area == null ? "missing" : room.area.PrototypeRoomCategory.ToString();
        string floor = BashelliskJamFloor();
        BashelliskJamBindRequest request = new BashelliskJamBindRequest();
        request.Role = role;
        request.Enabled = BashelliskForceJammed;
        request.HasPlacement = room != null;
        request.Guid = guid;
        request.RoomName = roomName;
        request.BossCategory = room != null && room.area != null
            && room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS;
        request.HealthyBoss = actor.healthHaver != null && actor.healthHaver.IsBoss && actor.healthHaver.IsAlive;
        request.NativeIsNormalEnemy = actor.IsNormalEnemy;
        request.CompanionOwned = actor.CompanionOwner != null;
        request.PreventBlackPhantom = actor.PreventBlackPhantom;
        string reason;
        bool admitted = BashelliskJamBind.Admits(request, out reason);
        // Everything read here is recorded verbatim so the floor/room identity can be re-checked
        // later instead of being inferred from the current player's room or Dungeon.rooms.
        LogBashelliskJamLine("PLACEMENT role=" + role
            + " admitted=" + (admitted ? "1" : "0")
            + " reason=" + (admitted ? "-" : reason)
            + " scope=" + (BashelliskForceJammed ? "forced" : "control")
            + " guid=" + guid
            + " room=" + roomName
            + " roomCategory=" + roomCategory
            + " floor=" + floor
            + " currentFloor=" + BashelliskJamCurrentFloor()
            + " boss=" + (request.HealthyBoss ? "1" : "0")
            + " normalEnemy=" + (request.NativeIsNormalEnemy ? "1" : "0")
            + " companion=" + (request.CompanionOwned ? "1" : "0")
            + " prevent=" + (request.PreventBlackPhantom ? "1" : "0")
            + " instance=" + BashelliskJamInstance(actor).ToString(CultureInfo.InvariantCulture)
            + " frame=" + Time.frameCount.ToString(CultureInfo.InvariantCulture)
            + " tc=" + Environment.TickCount.ToString(CultureInfo.InvariantCulture));
        if (!admitted) return;
        BashelliskJamBoundActor = actor;
        BashelliskJamBoundRoom = room;
        BashelliskJamBoundInstance = BashelliskJamInstance(actor);
        LogBashelliskJamLine("BIND role=" + role
            + " instance=" + BashelliskJamBoundInstance.ToString(CultureInfo.InvariantCulture)
            + " guid=" + guid
            + " room=" + roomName
            + " frame=" + Time.frameCount.ToString(CultureInfo.InvariantCulture)
            + " tc=" + Environment.TickCount.ToString(CultureInfo.InvariantCulture));
    }

    private void BashelliskJamStartBefore(AIActor actor)
    {
        if (!object.ReferenceEquals(actor, BashelliskJamBoundActor)) return;
        RoomHandler room = actor.ParentRoom;
        bool sameRoom = object.ReferenceEquals(room, BashelliskJamBoundRoom);
        bool before = actor.ForceBlackPhantom;
        BashelliskJamBindRequest current = new BashelliskJamBindRequest();
        current.Role = role;
        current.Enabled = BashelliskForceJammed;
        current.HasPlacement = room != null;
        current.Guid = actor.EnemyGuid;
        current.RoomName = room == null || room.area == null ? "missing" : room.GetRoomName();
        current.BossCategory = room != null && room.area != null
            && room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS;
        current.HealthyBoss = actor.healthHaver != null && actor.healthHaver.IsBoss && actor.healthHaver.IsAlive;
        current.NativeIsNormalEnemy = actor.IsNormalEnemy;
        current.CompanionOwned = actor.CompanionOwner != null;
        current.PreventBlackPhantom = actor.PreventBlackPhantom;
        string reason;
        bool write = BashelliskJamBind.ShouldForceCurrent(BashelliskJamInstalled, current,
            BashelliskJamBoundActor != null, true, sameRoom, actor.IsBlackPhantom, out reason);
        if (write) actor.ForceBlackPhantom = true;
        BashelliskJamStartSeen = true;
        BashelliskJamFlagBefore = before;
        BashelliskJamFlagAfter = actor.ForceBlackPhantom;
        LogBashelliskJamLine("START-PREFIX role=" + role
            + " instance=" + BashelliskJamInstance(actor).ToString(CultureInfo.InvariantCulture)
            + " parentRoom=" + (actor.ParentRoom == null ? "missing" : (actor.ParentRoom.GetRoomName() ?? "missing"))
            + " sameRoom=" + (sameRoom ? "1" : "0")
            + " flagBefore=" + (before ? "1" : "0")
            + " wrote=" + (write ? "1" : "0")
            + " reason=" + (write ? "-" : reason)
            + " installed=" + (BashelliskJamInstalled ? "1" : "0")
            + " currentHealthy=" + (current.HealthyBoss ? "1" : "0")
            + " currentNormal=" + (current.NativeIsNormalEnemy ? "1" : "0")
            + " currentCompanion=" + (current.CompanionOwned ? "1" : "0")
            + " currentPrevent=" + (current.PreventBlackPhantom ? "1" : "0")
            + " flagAfter=" + (actor.ForceBlackPhantom ? "1" : "0")
            + " frame=" + Time.frameCount.ToString(CultureInfo.InvariantCulture)
            + " tc=" + Environment.TickCount.ToString(CultureInfo.InvariantCulture));
    }

    private void BashelliskJamStartAfter(AIActor actor)
    {
        if (!object.ReferenceEquals(actor, BashelliskJamBoundActor)) return;
        bool jammed = actor.IsBlackPhantom;
        float hp = actor.healthHaver == null ? -1f : actor.healthHaver.GetCurrentHealth();
        float hpMax = actor.healthHaver == null ? -1f : actor.healthHaver.GetMaxHealth();
        bool alive = actor.healthHaver != null && actor.healthHaver.IsAlive;
        BashelliskJamStartResult = "jammed=" + (jammed ? "1" : "0")
            + " flag=" + (actor.ForceBlackPhantom ? "1" : "0")
            + " hp=" + (hp < 0f ? "missing" : hp.ToString("0.0", CultureInfo.InvariantCulture))
            + " hpMax=" + (hpMax < 0f ? "missing" : hpMax.ToString("0.0", CultureInfo.InvariantCulture))
            + " alive=" + (alive ? "1" : "0");
        LogBashelliskJamLine("START-POSTFIX role=" + role
            + " instance=" + BashelliskJamInstance(actor).ToString(CultureInfo.InvariantCulture)
            + " " + BashelliskJamStartResult
            + " frame=" + Time.frameCount.ToString(CultureInfo.InvariantCulture)
            + " tc=" + Environment.TickCount.ToString(CultureInfo.InvariantCulture));
    }

    private static int BashelliskJamInstance(AIActor actor)
    {
        return actor == null || actor.gameObject == null ? 0 : actor.gameObject.GetInstanceID();
    }

    // Both readings are recorded, never used as the acceptance scope: the target floor is the fixture's
    // own argument, and the generated room may legitimately appear before/after CurrentFloor settles.
    private static string BashelliskJamFloor()
    {
        try
        {
            return BossFixtureRegistrationIdentity == null
                ? "missing" : BossFixtureRegistrationIdentity.targetFloor.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception) { return "missing"; }
    }

    private static string BashelliskJamCurrentFloor()
    {
        try
        {
            GameManager gm = GameManager.Instance;
            return gm == null ? "missing" : gm.CurrentFloor.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception) { return "missing"; }
    }

    // ---------------------------------------------------------------- #318 part meter
    // One transaction per 0.25 s sample: a single sample id and a single clock read cover the
    // whole parts list, so rows from two samples can never be stitched into one reading.
    private int BashelliskJamSampleSeq;
    private readonly Dictionary<int, int> BashelliskPartActorByWire = new Dictionary<int, int>();

    private void SampleBashelliskJammedParts(RoomHandler room)
    {
        if (!BashelliskJammedPartsTrace) return;
        try
        {
            if (role == "A") SampleBashelliskJammedPartsHost(room);
            else SampleBashelliskJammedPartsClient();
        }
        catch (Exception error)
        {
            LogBashelliskJamLine("SAMPLE-FAILED role=" + role + " scope=" + (BashelliskForceJammed ? "forced" : "control")
                + " " + error.GetType().Name + " " + error.Message);
        }
    }

    private void SampleBashelliskJammedPartsHost(RoomHandler room)
    {
        BashelliskJamSampleSeq++;
        int sampleId = BashelliskJamSampleSeq;
        int sampleTc = Environment.TickCount;
        string scope = BashelliskForceJammed ? "forced" : "control";
        // Forced windows bind the actor through ConfigureOnPlacement; a control window installs no
        // assignment hook at all, so it reads whatever boss the fixture's own room scan finds. Both
        // paths use the same reading code below.
        AIActor actor = BashelliskJamBoundActor;
        string source = "bound";
        if (actor == null)
        {
            actor = BossFixtureFindBoss(room);
            source = "room";
        }
        if (actor == null)
        {
            LogBashelliskJamLine("HOST-SAMPLE sample=" + sampleId.ToString(CultureInfo.InvariantCulture)
                + " tc=" + sampleTc.ToString(CultureInfo.InvariantCulture)
                + " scope=" + scope + " source=" + source + " partsCount=missing root=missing");
            return;
        }
        BashelliskHeadController head = actor.GetComponent<BashelliskHeadController>();
        if (head == null)
        {
            LogBashelliskJamLine("HOST-SAMPLE sample=" + sampleId.ToString(CultureInfo.InvariantCulture)
                + " tc=" + sampleTc.ToString(CultureInfo.InvariantCulture)
                + " scope=" + scope + " source=" + source + " partsCount=missing root=missing reason=no-head-controller");
            return;
        }
        int wire = BashelliskJamHostWire(actor);
        List<BashelliskSegment> parts = new List<BashelliskSegment>();
        foreach (BashelliskSegment segment in head.Body)
            if (segment != null && segment != head && segment.sprite != null) parts.Add(segment);
        LogBashelliskJamLine("HOST-SAMPLE sample=" + sampleId.ToString(CultureInfo.InvariantCulture)
            + " tc=" + sampleTc.ToString(CultureInfo.InvariantCulture)
            + " scope=" + scope
            + " role=" + role
            + " guid=" + (actor.EnemyGuid ?? "missing")
            + " wire=" + wire.ToString(CultureInfo.InvariantCulture)
            + " actorInstance=" + BashelliskJamInstance(actor).ToString(CultureInfo.InvariantCulture)
            + " jammed=" + (actor.IsBlackPhantom ? "1" : "0")
            + " flag=" + (actor.ForceBlackPhantom ? "1" : "0")
            + " headBody=" + (head.Body == null ? "missing" : head.Body.Count.ToString(CultureInfo.InvariantCulture))
            + " partsCount=" + parts.Count.ToString(CultureInfo.InvariantCulture));
        // Root row: its own line so it can never be mistaken for a part positive.
        tk2dBaseSprite rootSprite = actor.sprite;
        LogBashelliskJamLine("HOST-PART sample=" + sampleId.ToString(CultureInfo.InvariantCulture)
            + " tc=" + sampleTc.ToString(CultureInfo.InvariantCulture)
            + " role=" + role + " scope=" + scope + " root=1 partIndex=-1"
            + BashelliskJamReadingText(BashelliskJamReadPart(actor, rootSprite, role, wire,
                -1, -1, true, -1), actor));
        for (int i = 0; i < parts.Count; i++)
        {
            BashelliskSegment segment = parts[i];
            tk2dBaseSprite sprite = segment.sprite;
            int prefab = BashelliskJamPrefabIndex(head, segment);
            int bodyIndex = BashelliskJamBodySpriteIndex(actor, sprite);
            LogBashelliskJamLine("HOST-PART sample=" + sampleId.ToString(CultureInfo.InvariantCulture)
                + " tc=" + sampleTc.ToString(CultureInfo.InvariantCulture)
                + " role=" + role + " scope=" + scope + " root=0 partIndex=" + i.ToString(CultureInfo.InvariantCulture)
                + " bodySprites=" + bodyIndex.ToString(CultureInfo.InvariantCulture) + "/"
                + (actor.healthHaver == null || actor.healthHaver.bodySprites == null
                    ? "missing" : actor.healthHaver.bodySprites.Count.ToString(CultureInfo.InvariantCulture))
                + BashelliskJamReadingText(BashelliskJamReadPart(actor, sprite, role, wire, i, prefab,
                    false, bodyIndex), actor));
        }
    }

    private void SampleBashelliskJammedPartsClient()
    {
        BashelliskJamSampleSeq++;
        int sampleId = BashelliskJamSampleSeq;
        int sampleTc = Environment.TickCount;
        string scope = BashelliskForceJammed ? "forced" : "control";
        IDictionary frames = Field<IDictionary>("replicaBodyFrames");
        object frame = null;
        int wire = -1;
        AIActor actor = null;
        int matched = 0;
        bool conflict = false;
        if (frames != null)
        {
            foreach (DictionaryEntry entry in frames)
            {
                object candidateFrame = entry.Value;
                if (candidateFrame == null) continue;
                AIActor candidateActor = BossFixtureMemberValue(candidateFrame, "actor") as AIActor;
                if (candidateActor == null) continue;
                if (!string.Equals(candidateActor.EnemyGuid, BashelliskJamBind.TargetGuid, StringComparison.OrdinalIgnoreCase)) continue;
                matched++;
                if (matched > 1) { conflict = true; continue; }
                frame = candidateFrame;
                wire = entry.Key is int ? (int)entry.Key : -1;
                actor = candidateActor;
            }
        }
        bool multipleLifetimes = false;
        if (wire >= 0 && actor != null)
        {
            int current = BashelliskJamInstance(actor);
            int previous;
            if (BashelliskPartActorByWire.TryGetValue(wire, out previous) && previous != current)
                multipleLifetimes = true;
            BashelliskPartActorByWire[wire] = current;
        }
        if (frame == null || actor == null)
        {
            LogBashelliskJamLine("CLIENT-SAMPLE sample=" + sampleId.ToString(CultureInfo.InvariantCulture)
                + " tc=" + sampleTc.ToString(CultureInfo.InvariantCulture)
                + " scope=" + scope + " role=" + role
                + " frames=" + (frames == null ? "missing" : frames.Count.ToString(CultureInfo.InvariantCulture))
                + " matched=" + matched.ToString(CultureInfo.InvariantCulture)
                + " partsCount=missing root=missing");
            return;
        }
        IList parts = BossFixtureMemberValue(frame, "parts") as IList;
        int count = parts == null ? 0 : parts.Count;
        BashelliskPartSet set = new BashelliskPartSet();
        set.Role = role;
        set.FrameConflict = conflict;
        set.MultipleLifetimes = multipleLifetimes;
        for (int i = 0; i < count; i++)
        {
            object part = parts[i];
            tk2dBaseSprite sprite = BossFixtureMemberValue(part, "sprite") as tk2dBaseSprite;
            object prefabValue = BossFixtureMemberValue(part, "prefab");
            int prefab = prefabValue == null ? -1 : Convert.ToInt32(prefabValue, CultureInfo.InvariantCulture);
            int bodyIndex = BashelliskJamBodySpriteIndex(actor, sprite);
            BashelliskPartReading reading = BashelliskJamReadPart(actor, sprite, role, wire, i, prefab,
                false, bodyIndex);
            set.Parts.Add(reading);
            LogBashelliskJamLine("CLIENT-PART sample=" + sampleId.ToString(CultureInfo.InvariantCulture)
                + " tc=" + sampleTc.ToString(CultureInfo.InvariantCulture)
                + " role=" + role + " scope=" + scope + " root=0 partIndex=" + i.ToString(CultureInfo.InvariantCulture)
                + " bodySprites=" + bodyIndex.ToString(CultureInfo.InvariantCulture) + "/"
                + (actor.healthHaver == null || actor.healthHaver.bodySprites == null
                    ? "missing" : actor.healthHaver.bodySprites.Count.ToString(CultureInfo.InvariantCulture))
                + BashelliskJamReadingText(reading, actor));
        }
        tk2dBaseSprite rootSprite = actor.sprite;
        BashelliskPartReading rootReading = BashelliskJamReadPart(actor, rootSprite, role, wire, -1, -1,
            true, BashelliskJamBodySpriteIndex(actor, rootSprite));
        set.Parts.Add(rootReading);
        set.RootPresent = rootSprite != null;
        set.RootPhantom = actor.IsBlackPhantom;
        set.RootShader = rootReading.ShaderName;
        LogBashelliskJamLine("CLIENT-SAMPLE sample=" + sampleId.ToString(CultureInfo.InvariantCulture)
            + " tc=" + sampleTc.ToString(CultureInfo.InvariantCulture)
            + " scope=" + scope + " role=" + role
            + " guid=" + (actor.EnemyGuid ?? "missing")
            + " wire=" + wire.ToString(CultureInfo.InvariantCulture)
            + " actorInstance=" + BashelliskJamInstance(actor).ToString(CultureInfo.InvariantCulture)
            + " jammed=" + (actor.IsBlackPhantom ? "1" : "0")
            + " frameConflict=" + (conflict ? "1" : "0")
            + " multipleLifetimes=" + (multipleLifetimes ? "1" : "0")
            + " partsCount=" + count.ToString(CultureInfo.InvariantCulture));
        LogBashelliskJamLine("CLIENT-ROOT sample=" + sampleId.ToString(CultureInfo.InvariantCulture)
            + " tc=" + sampleTc.ToString(CultureInfo.InvariantCulture)
            + " role=" + role + " scope=" + scope + " root=1 partIndex=-1"
            + BashelliskJamReadingText(rootReading, actor));
        string status, reason;
        BashelliskPartCriteria.JudgeSet(set, BashelliskForceJammed, out status, out reason);
        LogBashelliskJamLine("CLIENT-VERDICT sample=" + sampleId.ToString(CultureInfo.InvariantCulture)
            + " tc=" + sampleTc.ToString(CultureInfo.InvariantCulture)
            + " role=" + role + " scope=" + scope
            + " status=" + status + " reason=" + reason);
    }

    private BashelliskPartReading BashelliskJamReadPart(AIActor actor, tk2dBaseSprite sprite, string roleName,
        int wire, int partIndex, int prefabIndex, bool root, int bodySpriteIndex)
    {
        BashelliskPartReading reading = new BashelliskPartReading();
        reading.Role = roleName;
        reading.Wire = wire;
        reading.Guid = actor == null ? "missing" : (actor.EnemyGuid ?? "missing");
        reading.ActorInstance = BashelliskJamInstance(actor);
        reading.PartIndex = partIndex;
        reading.PrefabIndex = prefabIndex;
        reading.Root = root;
        reading.BodySpriteIndex = bodySpriteIndex;
        reading.OwnedByHealthBodySprites = bodySpriteIndex >= 0;
        reading.ExpectedGradient = actor == null || actor.BlackPhantomProperties == null
            ? float.NaN : actor.BlackPhantomProperties.GradientScale;
        reading.ExpectedContrast = actor == null || actor.BlackPhantomProperties == null
            ? float.NaN : actor.BlackPhantomProperties.ContrastPower;
        reading.HasExpectedProperties = actor != null && actor.BlackPhantomProperties != null;
        reading.OverrideShader = actor == null || actor.OverrideBlackPhantomShader == null
            ? "null" : (actor.OverrideBlackPhantomShader.name ?? "missing");
        reading.Phantom = actor != null && actor.IsBlackPhantom;
        if (sprite == null)
        {
            reading.MissingMaterial = true;
            return reading;
        }
        reading.HasSprite = true;
        reading.SpriteInstance = sprite.gameObject == null ? 0 : sprite.gameObject.GetInstanceID();
        reading.NodeName = sprite.gameObject == null ? "missing" : sprite.gameObject.name;
        reading.SpriteId = sprite.spriteId;
        reading.Collection = sprite.Collection == null ? "missing" : (sprite.Collection.spriteCollectionName ?? "missing");
        reading.UsesOverrideMaterial = sprite.usesOverrideMaterial;
        Renderer renderer = sprite.renderer;
        if (renderer == null)
        {
            reading.MissingMaterial = true;
            return reading;
        }
        reading.RendererEnabled = renderer.enabled;
        reading.ActiveInHierarchy = sprite.gameObject != null && sprite.gameObject.activeInHierarchy;
        // Read-only: sharedMaterial is never cloned (material would instantiate one per read).
        Material material = renderer.sharedMaterial;
        if (material == null || material.shader == null)
        {
            reading.MissingMaterial = true;
            return reading;
        }
        reading.ShaderName = material.shader.name ?? "missing";
        reading.HasGradient = material.HasProperty("_PhantomGradientScale");
        reading.HasContrast = material.HasProperty("_PhantomContrastPower");
        reading.HasApplyFade = material.HasProperty("_ApplyFade");
        if (reading.HasGradient) reading.Gradient = material.GetFloat("_PhantomGradientScale");
        if (reading.HasContrast) reading.Contrast = material.GetFloat("_PhantomContrastPower");
        if (reading.HasApplyFade) reading.ApplyFade = material.GetFloat("_ApplyFade");
        return reading;
    }

    private static string BashelliskJamReadingText(BashelliskPartReading reading, AIActor actor)
    {
        return " wire=" + reading.Wire.ToString(CultureInfo.InvariantCulture)
            + " guid=" + reading.Guid
            + " actorInstance=" + reading.ActorInstance.ToString(CultureInfo.InvariantCulture)
            + " spriteInstance=" + reading.SpriteInstance.ToString(CultureInfo.InvariantCulture)
            + " prefab=" + (reading.PrefabIndex < 0 ? "missing" : reading.PrefabIndex.ToString(CultureInfo.InvariantCulture))
            + " nodeName=" + reading.NodeName
            + " spriteId=" + (reading.SpriteId < 0 ? "missing" : reading.SpriteId.ToString(CultureInfo.InvariantCulture))
            + " collection=" + reading.Collection
            + " renderer=" + (reading.RendererEnabled ? "1" : "0")
            + " active=" + (reading.ActiveInHierarchy ? "1" : "0")
            + " sprite=" + (reading.HasSprite ? "1" : "0")
            + " material=" + (reading.MissingMaterial ? "missing" : "ok")
            + " shader=" + reading.ShaderName
            + " hasGradient=" + (reading.HasGradient ? "1" : "0")
            + " hasContrast=" + (reading.HasContrast ? "1" : "0")
            + " hasApplyFade=" + (reading.HasApplyFade ? "1" : "0")
            + " gradient=" + BashelliskJamFloat(reading.Gradient)
            + " contrast=" + BashelliskJamFloat(reading.Contrast)
            + " applyFade=" + BashelliskJamFloat(reading.ApplyFade)
            + " expectedGradient=" + BashelliskJamFloat(reading.ExpectedGradient)
            + " expectedContrast=" + BashelliskJamFloat(reading.ExpectedContrast)
            + " expectedProperties=" + (reading.HasExpectedProperties ? "1" : "0")
            + " overrideShader=" + reading.OverrideShader
            + " usesOverrideMaterial=" + (reading.UsesOverrideMaterial ? "1" : "0")
            + " phantom=" + (reading.Phantom ? "1" : "0")
            + " bodySpriteIndex=" + reading.BodySpriteIndex.ToString(CultureInfo.InvariantCulture)
            + " ownedByHealthBodySprites=" + (reading.OwnedByHealthBodySprites ? "1" : "0");
    }

    private static string BashelliskJamFloat(float value)
    {
        return BashelliskPartCriteria.IsFinite(value)
            ? value.ToString("0.######", CultureInfo.InvariantCulture) : "NaN";
    }

    // The product's own wire table: the real key whose state.actor is this exact reference.
    // 0..65535 are legal ids (0 is not a sentinel); -1 means unknown.
    private static int BashelliskJamHostWire(AIActor actor)
    {
        try
        {
            RealPlayProbe probe = instance;
            if (probe == null || actor == null) return -1;
            IDictionary states = probe.Field<IDictionary>("enemyStates");
            if (states == null) return -1;
            foreach (DictionaryEntry entry in states)
            {
                object state = entry.Value;
                if (state == null) continue;
                AIActor candidate = probe.BossFixtureMemberValue(state, "actor") as AIActor;
                if (candidate == null || !object.ReferenceEquals(candidate, actor)) continue;
                return entry.Key is int ? (int)entry.Key : -1;
            }
        }
        catch (Exception) { }
        return -1;
    }

    // Identity lookup in the ACTUAL healthHaver.bodySprites list: never a reversed/derived index.
    private static int BashelliskJamBodySpriteIndex(AIActor actor, tk2dBaseSprite sprite)
    {
        if (actor == null || actor.healthHaver == null || actor.healthHaver.bodySprites == null || sprite == null)
            return -1;
        for (int i = 0; i < actor.healthHaver.bodySprites.Count; i++)
            if (object.ReferenceEquals(actor.healthHaver.bodySprites[i], sprite)) return i;
        return -1;
    }

    // Mirrors src/EtgMultiplayerReplicaParts.cs BodyPrefabIndex (name, then collection). A segment
    // that matches neither is reported as missing instead of being assigned a guessed prefab.
    private static int BashelliskJamPrefabIndex(BashelliskHeadController head, BashelliskSegment segment)
    {
        if (head == null || head.segmentPrefabs == null || segment == null) return -1;
        for (int i = 0; i < head.segmentPrefabs.Count; i++)
        {
            BashelliskBodyController prefab = head.segmentPrefabs[i];
            if (prefab == null) continue;
            if (segment.name == prefab.name || segment.name == prefab.name + "(Clone)") return i;
        }
        if (segment.sprite == null) return -1;
        for (int i = 0; i < head.segmentPrefabs.Count; i++)
        {
            BashelliskBodyController prefab = head.segmentPrefabs[i];
            if (prefab == null) continue;
            tk2dBaseSprite source = prefab.GetComponent<tk2dBaseSprite>();
            if (source != null && source.Collection == segment.sprite.Collection) return i;
        }
        return -1;
    }

    // ---------------------------------------------------------------- #318 boss health bar meter
    // Opt-in and read-only. Only an explicit ETGM_BOSS_HEALTHBAR_TRACE=1 observes; -ForceBlackPhantom
    // never implies it. Everything below reads fields/members and the public HealthHaver getters, and
    // never writes HP, UI, black-phantom state or the product tables. renderer.material is never
    // touched (an instantiating getter). Unknown values are written as explicit `missing(...)`
    // strings, never as 0.
    private static readonly bool BashelliskBossBarTrace =
        Environment.GetEnvironmentVariable("ETGM_BOSS_HEALTHBAR_TRACE") == "1";
    private const string BashelliskBossBarTracePrefix = "BASHELLISK-BAR-TRACE ";
    private int BashelliskBossBarSampleSeq;

    [Serializable]
    public sealed class BashelliskBarSegmentRow
    {
        public string index = "missing";
        public string status = "missing";
        public string reason = "-";
        public string gameObjectName = "missing";
        public string activeInHierarchy = "missing";
        public string parentChain = "missing";
        public string spriteName = "missing";
        public string atlasName = "missing";
        public string colorStatus = "missing";
        public string colorRgba = "missing";
        public string fillAmount = "missing";
        public string opacity = "missing";
        public string isVisible = "missing";
        public string isEnabled = "missing";
    }

    [Serializable]
    public sealed class BashelliskBarControllerRow
    {
        public string slot = "missing";
        public string present = "missing";
        public string instance = "missing";
        public string duplicateOf = "-";
        public string enabled = "missing";
        public string activeInHierarchy = "missing";
        public string gameObjectName = "missing";
        public string isActive = "missing";
        public string haversStatus = "missing";
        public string haversCount = "missing";
        public string targetHealthMatches = "missing";
        public string targetHealthIndexes = "missing";
        public string barSpritesStatus = "missing";
        public string barSpritesCount = "missing";
        public string animating = "missing";
        public string targetPercent = "missing";
        public string cachedPercentsStatus = "missing";
        public string cachedPercents = "missing";
        public string barsActiveStatus = "missing";
        public string barsActive = "missing";
    }

    [Serializable]
    public sealed class BashelliskBarWireFrameRow
    {
        public string status = "missing";
        public string reason = "-";
        public string frameKey = "missing";
        public string frameId = "missing";
        public string health = "missing";
        public string maximum = "missing";
        public string flags = "missing";
        public string roomX = "missing";
        public string roomY = "missing";
        public string bossSequence = "missing";
        public string bossReceivedAt = "missing";
        public string ageSeconds = "missing";
        public string framesCount = "missing";
    }

    [Serializable]
    public sealed class BashelliskBarSnapshot
    {
        public int schema = 1;
        public int issue = 318;
        public string phase = "end-of-frame";
        public string role = "missing";
        public string scope = "missing";
        public int sample;
        public int frame;
        public int tc;
        public string room = "missing";
        public string targetRoom = "missing";
        public string roomMatch = "missing";
        public string targetGuid = "missing";
        public string enemyStatesStatus = "missing";
        public string enemyStatesCount = "missing";
        public string enemyStatesNullValues = "missing";
        public string targetActorMatches = "missing";
        public string actorStatus = "missing";
        public string actorReason = "-";
        public string actorGuid = "missing";
        public string actorInstance = "missing";
        public string actorRoom = "missing";
        public string actorParentRoom = "missing";
        public string wireStatus = "missing";
        public string wireId = "missing";
        public string wireIdSource = "missing";
        public string wireTableKey = "missing";
        // Read-only diagnostics for the state's own field. The live field may be a default 0 on
        // either side and is never required to equal the real enemyStates key.
        public string stateWireId = "missing";
        public string stateWireIdSource = "missing";
        public string healthStatus = "missing";
        public string healthInstance = "missing";
        public string actorIsBlackPhantom = "missing";
        public string actorForceBlackPhantom = "missing";
        public string currentHealth = "missing";
        public string maximumHealth = "missing";
        public string isAlive = "missing";
        public string usesVerticalBossBar = "missing";
        public string usesSecondaryBossBar = "missing";
        public string uiRootStatus = "missing";
        public string controllerChoice = "missing";
        public string controllerChoiceReason = "-";
        public string registrationStatus = "missing";
        public string registrationReason = "-";
        public string registrationIndex = "missing";
        public string crossControllerStatus = "missing";
        public string crossControllerDetail = "missing";
        public string barIndex = "missing";
        public string barSpritesStatus = "missing";
        public string barSpritesCount = "missing";
        public string barIndexInRange = "missing";
        public string selectedBarStatus = "missing";
        public BashelliskBarSegmentRow selectedBar = new BashelliskBarSegmentRow();
        public BashelliskBarControllerRow[] controllers = new BashelliskBarControllerRow[0];
        public BashelliskBarWireFrameRow wireFrame = new BashelliskBarWireFrameRow();
        public string fillEqualsHp = "unknown(native-1.5s-animation)";
    }

    // Member reader that can distinguish "member absent" from "value is null".
    private static bool BashelliskBarMember(object target, string name, out object value)
    {
        value = null;
        if (target == null) return false;
        try
        {
            Type type = target.GetType();
            for (Type current = type; current != null; current = current.BaseType)
            {
                FieldInfo field = current.GetField(name,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null)
                {
                    value = field.GetValue(target);
                    return true;
                }
                PropertyInfo property = current.GetProperty(name,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (property != null && property.CanRead && property.GetIndexParameters().Length == 0)
                {
                    value = property.GetValue(target, null);
                    return true;
                }
            }
        }
        catch (Exception) { value = null; return false; }
        return false;
    }

    private static string BashelliskBarText(object value)
    {
        if (value == null) return "null";
        if (value is string)
        {
            string text = (string)value;
            return text.Length == 0 ? "empty" : text;
        }
        if (value is float)
        {
            float number = (float)value;
            if (float.IsNaN(number)) return "nan";
            if (float.IsPositiveInfinity(number)) return "inf";
            if (float.IsNegativeInfinity(number)) return "-inf";
            return number.ToString("0.######", CultureInfo.InvariantCulture);
        }
        if (value is double)
        {
            double number = (double)value;
            if (double.IsNaN(number)) return "nan";
            if (double.IsPositiveInfinity(number)) return "inf";
            if (double.IsNegativeInfinity(number)) return "-inf";
            return number.ToString("0.######", CultureInfo.InvariantCulture);
        }
        if (value is Color32)
            // Boxed Unity Color32 (dfControl/sprite colours are often stored this way). Convert to the
            // real Color before the Color branch so the output is always four finite 0..1 numbers.
            value = (Color)(Color32)value;
        if (value is Color)
        {
            Color color = (Color)value;
            return BashelliskBarFloat(color.r) + "," + BashelliskBarFloat(color.g) + ","
                + BashelliskBarFloat(color.b) + "," + BashelliskBarFloat(color.a);
        }
        if (value is bool) return (bool)value ? "true" : "false";
        IFormattable formattable = value as IFormattable;
        if (formattable != null) return formattable.ToString(null, CultureInfo.InvariantCulture);
        try { return value.ToString() ?? "null"; }
        catch (Exception) { return "unreadable(type)"; }
    }

    private static string BashelliskBarFloat(float value)
    {
        if (float.IsNaN(value)) return "nan";
        if (float.IsPositiveInfinity(value)) return "inf";
        if (float.IsNegativeInfinity(value)) return "-inf";
        return value.ToString("0.######", CultureInfo.InvariantCulture);
    }

    private static string BashelliskBarRead(object target, string name)
    {
        object value;
        if (!BashelliskBarMember(target, name, out value)) return "missing(member:" + name + ")";
        return BashelliskBarText(value);
    }

    // A real Unity instance id; a missing/invalid text yields false. Negative ids are legal (Unity
    // itself can reissue negative instance ids), only zero and unparsable text are rejected.
    private static bool BashelliskBarTryInstanceId(string text, out int id)
    {
        id = 0;
        if (text == null) return false;
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out id) && id != 0;
    }

    // The real wire id is the matched enemyStates dictionary key (int, 0..65535 legal; 0 is not a
    // sentinel). A non-int key or an out-of-range value is not a wire id.
    private static bool BashelliskBarTryWireKey(object key, out int wire)
    {
        wire = -1;
        if (!(key is int)) return false;
        int value = (int)key;
        if (value < 0 || value > 65535) return false;
        wire = value;
        return true;
    }

    private static bool BashelliskBarList(object target, string name, out IList list, out string status)
    {
        list = null;
        object value;
        if (!BashelliskBarMember(target, name, out value))
        {
            status = "missing(member:" + name + ")";
            return false;
        }
        list = value as IList;
        if (list == null)
        {
            status = value == null ? "missing(null:" + name + ")" : "missing(not-list:" + name + ")";
            return false;
        }
        status = "observed";
        return true;
    }

    private static string BashelliskBarJoin(IList list, int limit)
    {
        if (list == null) return "missing(list)";
        StringBuilder text = new StringBuilder();
        int count = list.Count < limit ? list.Count : limit;
        for (int i = 0; i < count; i++)
        {
            if (i > 0) text.Append(',');
            text.Append(BashelliskBarText(list[i]));
        }
        if (list.Count > count) text.Append(",...(").Append(list.Count.ToString(CultureInfo.InvariantCulture)).Append(")");
        return text.ToString();
    }

    // Parent chain visibility: names the first inactive ancestor instead of guessing "visible".
    private static string BashelliskBarParentChain(object gameObject)
    {
        object transform;
        if (!BashelliskBarMember(gameObject, "transform", out transform) || transform == null)
            return "missing(member:transform)";
        int depth = 0;
        object current = transform;
        while (current != null && depth < 24)
        {
            object parent;
            if (!BashelliskBarMember(current, "parent", out parent)) return "missing(member:parent)";
            if (parent == null) return "active(depth=" + depth.ToString(CultureInfo.InvariantCulture) + ")";
            object parentObject;
            if (!BashelliskBarMember(parent, "gameObject", out parentObject) || parentObject == null)
                return "missing(member:parent.gameObject)";
            object active;
            if (!BashelliskBarMember(parentObject, "activeSelf", out active))
                return "missing(member:parent.activeSelf)";
            string nameText = BashelliskBarRead(parentObject, "name");
            if (!(active is bool) || !(bool)active)
                return "inactive(name=" + nameText + ",depth=" + (depth + 1).ToString(CultureInfo.InvariantCulture) + ")";
            current = parent;
            depth++;
        }
        return depth >= 24 ? "missing(parent-chain-depth-cap)" : "active(depth=" + depth.ToString(CultureInfo.InvariantCulture) + ")";
    }

    private static BashelliskBarSegmentRow BashelliskBarSegment(object sprite, int index)
    {
        BashelliskBarSegmentRow row = new BashelliskBarSegmentRow();
        row.index = index.ToString(CultureInfo.InvariantCulture);
        if (sprite == null)
        {
            row.status = "missing";
            row.reason = "null-segment";
            return row;
        }
        row.status = "observed";
        object gameObject;
        bool hasGameObject = BashelliskBarMember(sprite, "gameObject", out gameObject) && gameObject != null;
        row.gameObjectName = hasGameObject ? BashelliskBarRead(gameObject, "name") : "missing(member:gameObject)";
        row.activeInHierarchy = hasGameObject ? BashelliskBarRead(gameObject, "activeInHierarchy") : "missing(member:gameObject)";
        row.parentChain = hasGameObject ? BashelliskBarParentChain(gameObject) : "missing(member:gameObject)";
        row.spriteName = BashelliskBarRead(sprite, "SpriteName");
        object atlas;
        if (BashelliskBarMember(sprite, "Atlas", out atlas) && atlas != null)
            row.atlasName = BashelliskBarRead(atlas, "name");
        else row.atlasName = "missing(member:Atlas)";
        object color;
        if (BashelliskBarMember(sprite, "Color", out color))
        {
            row.colorStatus = color == null ? "null" : "observed";
            row.colorRgba = BashelliskBarText(color);
        }
        else row.colorStatus = "missing(member:Color)";
        row.fillAmount = BashelliskBarRead(sprite, "FillAmount");
        row.opacity = BashelliskBarRead(sprite, "Opacity");
        row.isVisible = BashelliskBarRead(sprite, "IsVisible");
        row.isEnabled = BashelliskBarRead(sprite, "IsEnabled");
        return row;
    }

    private static BashelliskBarControllerRow BashelliskBarController(GameUIBossHealthController controller,
        string slot, HealthHaver target)
    {
        BashelliskBarControllerRow row = new BashelliskBarControllerRow();
        row.slot = slot;
        if (controller == null)
        {
            row.present = "missing";
            return row;
        }
        row.present = "present";
        try
        {
            row.instance = controller.gameObject == null ? "missing(no-gameObject)"
                : controller.gameObject.GetInstanceID().ToString(CultureInfo.InvariantCulture);
            row.enabled = controller.enabled ? "1" : "0";
            row.activeInHierarchy = controller.gameObject != null && controller.gameObject.activeInHierarchy ? "1" : "0";
            row.gameObjectName = controller.gameObject == null ? "missing" : (controller.gameObject.name ?? "missing");
        }
        catch (Exception error)
        {
            row.present = "missing(read-exception:" + error.GetType().Name + ")";
        }
        row.isActive = BashelliskBarRead(controller, "IsActive");
        IList havers;
        string haversStatus;
        if (BashelliskBarList(controller, "m_healthHavers", out havers, out haversStatus))
        {
            row.haversStatus = haversStatus;
            row.haversCount = havers.Count.ToString(CultureInfo.InvariantCulture);
            int matches = 0;
            string indexes = "";
            if (target != null)
            {
                for (int i = 0; i < havers.Count; i++)
                {
                    if (!object.ReferenceEquals(havers[i], target)) continue;
                    matches++;
                    if (indexes.Length > 0) indexes += ",";
                    indexes += i.ToString(CultureInfo.InvariantCulture);
                }
            }
            row.targetHealthMatches = target == null ? "not-applicable(no-health)" : matches.ToString(CultureInfo.InvariantCulture);
            row.targetHealthIndexes = indexes.Length == 0 ? "-" : indexes;
        }
        else row.haversStatus = haversStatus;
        IList bars;
        string barsStatus;
        if (BashelliskBarList(controller, "barSprites", out bars, out barsStatus))
        {
            row.barSpritesStatus = barsStatus;
            row.barSpritesCount = bars.Count.ToString(CultureInfo.InvariantCulture);
        }
        else row.barSpritesStatus = barsStatus;
        row.animating = BashelliskBarRead(controller, "m_isAnimating");
        row.targetPercent = BashelliskBarRead(controller, "m_targetPercent");
        IList cached;
        string cachedStatus;
        if (BashelliskBarList(controller, "m_cachedPercentHealths", out cached, out cachedStatus))
        {
            row.cachedPercentsStatus = cachedStatus;
            row.cachedPercents = BashelliskBarJoin(cached, 8);
        }
        else row.cachedPercentsStatus = cachedStatus;
        IList active;
        string activeStatus;
        if (BashelliskBarList(controller, "m_barsActive", out active, out activeStatus))
        {
            row.barsActiveStatus = activeStatus;
            row.barsActive = BashelliskBarJoin(active, 8);
        }
        else row.barsActiveStatus = activeStatus;
        return row;
    }

    private static string BashelliskBarJson(object value)
    {
        StringBuilder json = new StringBuilder(4096);
        BashelliskBarAppendJson(json, value);
        return json.ToString();
    }

    private static void BashelliskBarAppendJson(StringBuilder json, object value)
    {
        if (value == null) { json.Append("null"); return; }
        string text = value as string;
        if (text != null)
        {
            json.Append('"');
            foreach (char c in text)
            {
                switch (c)
                {
                    case '"': json.Append("\\\""); break;
                    case '\\': json.Append("\\\\"); break;
                    case '\n': json.Append("\\n"); break;
                    case '\r': json.Append("\\r"); break;
                    case '\t': json.Append("\\t"); break;
                    default:
                        if (c < ' ') json.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else json.Append(c);
                        break;
                }
            }
            json.Append('"');
            return;
        }
        if (value is int)
        {
            json.Append(((int)value).ToString(CultureInfo.InvariantCulture));
            return;
        }
        IList list = value as IList;
        if (list != null)
        {
            json.Append('[');
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) json.Append(',');
                BashelliskBarAppendJson(json, list[i]);
            }
            json.Append(']');
            return;
        }
        json.Append('{');
        FieldInfo[] fields = value.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public);
        for (int i = 0; i < fields.Length; i++)
        {
            if (i > 0) json.Append(',');
            BashelliskBarAppendJson(json, fields[i].Name);
            json.Append(':');
            BashelliskBarAppendJson(json, fields[i].GetValue(value));
        }
        json.Append('}');
    }

    private void SampleBashelliskBossBar(RoomHandler room)
    {
        if (!BashelliskBossBarTrace) return;
        BashelliskBossBarSampleSeq++;
        BashelliskBarSnapshot snapshot = new BashelliskBarSnapshot();
        snapshot.role = role == null ? "missing" : role;
        snapshot.scope = BashelliskForceJammed ? "forced" : "control";
        snapshot.sample = BashelliskBossBarSampleSeq;
        snapshot.frame = Time.frameCount;
        snapshot.tc = Environment.TickCount;
        try
        {
            BashelliskBarSample(snapshot, room);
        }
        catch (Exception error)
        {
            snapshot.actorStatus = "missing(sample-exception:" + error.GetType().Name + ")";
            snapshot.actorReason = error.Message == null ? "-" : error.Message;
        }
        try
        {
            BossFixtureLogBoth(BashelliskBossBarTracePrefix + BashelliskBarJson(snapshot));
        }
        catch (Exception error)
        {
            BossFixtureLogBoth(BashelliskBossBarTracePrefix + "{\"schema\":1,\"issue\":318,\"phase\":\"end-of-frame\",\"serializeError\":\""
                + error.GetType().Name + "\"}");
        }
    }

    private void BashelliskBarSample(BashelliskBarSnapshot snapshot, RoomHandler room)
    {
        snapshot.room = room == null || room.area == null ? "missing" : (room.GetRoomName() ?? "missing");
        string expectedRoom = "missing";
        if (BossFixtureRegistrationIdentity != null)
        {
            snapshot.targetGuid = BossFixtureRegistrationIdentity.bossGuid ?? "missing";
            expectedRoom = BossFixtureRegistrationIdentity.expectedRoom ?? "missing";
        }
        snapshot.targetRoom = expectedRoom;
        snapshot.roomMatch = expectedRoom == "missing" || snapshot.room == "missing"
            ? "missing"
            : (string.Equals(expectedRoom, snapshot.room, StringComparison.Ordinal) ? "match" : "mismatch");
        // Actor identity comes from the product's ACTUAL enemyStates table. Every entry is accounted
        // for: a null value, a state without actor, and a target-guid actor are counted separately so
        // a duplicate can never be hidden behind a preferred first entry.
        IDictionary states = null;
        List<AIActor> matches = new List<AIActor>();
        List<string> matchWires = new List<string>();
        List<int> matchKeys = new List<int>();
        int stateCount = 0, nullValues = 0, noActor = 0;
        try
        {
            states = Field<IDictionary>("enemyStates");
            snapshot.enemyStatesStatus = states == null ? "missing(null:enemyStates)" : "observed";
        }
        catch (Exception error)
        {
            snapshot.enemyStatesStatus = "missing(reflection:enemyStates:" + error.GetType().Name + ")";
        }
        if (states != null)
        {
            foreach (DictionaryEntry entry in states)
            {
                stateCount++;
                object state = entry.Value;
                if (state == null) { nullValues++; continue; }
                AIActor candidate = BossFixtureMemberValue(state, "actor") as AIActor;
                if (candidate == null) { noActor++; continue; }
                if (snapshot.targetGuid == "missing"
                    || !string.Equals(candidate.EnemyGuid, snapshot.targetGuid, StringComparison.OrdinalIgnoreCase)) continue;
                matches.Add(candidate);
                object wireValue;
                string wireText = BashelliskBarMember(state, "wireId", out wireValue) && wireValue != null
                    ? BashelliskBarText(wireValue) : "missing(member:wireId)";
                matchWires.Add(wireText);
                // The real wire is the actual enemyStates key this entry matched, never the state's
                // own wireId field (that field may still hold its default 0 on either side).
                int keyWire;
                matchKeys.Add(BashelliskBarTryWireKey(entry.Key, out keyWire) ? keyWire : -1);
            }
            snapshot.enemyStatesCount = stateCount.ToString(CultureInfo.InvariantCulture);
            snapshot.enemyStatesNullValues = nullValues.ToString(CultureInfo.InvariantCulture);
        }
        snapshot.targetActorMatches = states == null ? "missing(table)" : matches.Count.ToString(CultureInfo.InvariantCulture);
        AIActor actor = null;
        if (states == null) { snapshot.actorStatus = "missing(table)"; }
        else if (matches.Count == 0)
        {
            snapshot.actorStatus = "missing";
            snapshot.actorReason = noActor > 0
                ? "no-target-entry,states-without-actor:" + noActor.ToString(CultureInfo.InvariantCulture)
                : "no-target-entry";
        }
        else if (matches.Count > 1)
        {
            snapshot.actorStatus = "conflict";
            snapshot.actorReason = "multiple-target-entries";
            snapshot.actorGuid = snapshot.targetGuid;
        }
        else
        {
            actor = matches[0];
            snapshot.actorStatus = "bound";
            snapshot.actorGuid = actor.EnemyGuid ?? "missing";
            snapshot.actorInstance = BashelliskJamInstance(actor).ToString(CultureInfo.InvariantCulture);
            snapshot.actorRoom = snapshot.room;
            snapshot.actorParentRoom = actor.ParentRoom == null ? "missing" : (actor.ParentRoom.GetRoomName() ?? "missing");
            snapshot.actorIsBlackPhantom = actor.IsBlackPhantom ? "1" : "0";
            snapshot.actorForceBlackPhantom = actor.ForceBlackPhantom ? "1" : "0";
            // The real wire is the matched dictionary key, not the state's own field. Both are
            // recorded; only the key is the identity the analyzer binds B frameKey/frameId to.
            int wireKey = matchKeys[0];
            snapshot.wireId = wireKey < 0 ? "missing(key-not-int)" : wireKey.ToString(CultureInfo.InvariantCulture);
            snapshot.wireIdSource = wireKey < 0 ? "missing" : "enemyStates.key";
            snapshot.wireTableKey = snapshot.wireId;
            snapshot.stateWireId = matchWires[0];
            snapshot.stateWireIdSource = matchWires[0].StartsWith("missing", StringComparison.Ordinal)
                ? "missing" : "state.wireId";
            snapshot.wireStatus = wireKey < 0 ? "missing(wireKey)" : "observed";
        }
        HealthHaver health = actor == null ? null : actor.healthHaver;
        if (actor != null)
        {
            if (health == null)
            {
                snapshot.healthStatus = "missing(actor-healthHaver)";
            }
            else
            {
                snapshot.healthStatus = "observed";
                snapshot.healthInstance = health.GetInstanceID().ToString(CultureInfo.InvariantCulture);
                try
                {
                    snapshot.currentHealth = BashelliskBarFloat(health.GetCurrentHealth());
                    snapshot.maximumHealth = BashelliskBarFloat(health.GetMaxHealth());
                    snapshot.isAlive = health.IsAlive ? "1" : "0";
                }
                catch (Exception error)
                {
                    snapshot.healthStatus = "missing(getter:" + error.GetType().Name + ")";
                }
                snapshot.usesVerticalBossBar = health.UsesVerticalBossBar ? "1" : "0";
                snapshot.usesSecondaryBossBar = health.UsesSecondaryBossBar ? "1" : "0";
            }
        }
        // The three native controllers are read in their real slots. A repeated instance, or the same
        // HealthHaver registered twice, is recorded as an explicit duplicate instead of being hidden.
        GameUIRoot uiRoot = GameUIRoot.Instance;
        snapshot.uiRootStatus = uiRoot == null ? "missing" : "present";
        GameUIBossHealthController selected = null;
        BashelliskBarControllerRow[] rows = new BashelliskBarControllerRow[3];
        string[] slots = new string[] { "bossController", "bossController2", "bossControllerSide" };
        if (uiRoot == null)
        {
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = new BashelliskBarControllerRow();
                rows[i].slot = slots[i];
                rows[i].present = "missing(no-ui-root)";
            }
        }
        else
        {
            GameUIBossHealthController[] controllers = new GameUIBossHealthController[3];
            controllers[0] = uiRoot.bossController;
            controllers[1] = uiRoot.bossController2;
            controllers[2] = uiRoot.bossControllerSide;
            for (int i = 0; i < controllers.Length; i++) rows[i] = BashelliskBarController(controllers[i], slots[i], health);
            for (int i = 0; i < rows.Length; i++)
                for (int j = i + 1; j < rows.Length; j++)
                {
                    // Both slots must be real, present controllers and both must carry a legal
                    // (non-zero, possibly negative) instance id. Same negative id is a duplicate too.
                    int left, right;
                    if (rows[i].present != "present" || rows[j].present != "present") continue;
                    if (!BashelliskBarTryInstanceId(rows[i].instance, out left)) continue;
                    if (!BashelliskBarTryInstanceId(rows[j].instance, out right)) continue;
                    if (left != right) continue;
                    rows[i].duplicateOf = slots[j];
                    rows[j].duplicateOf = slots[i];
                }
            if (health == null) { snapshot.controllerChoice = "missing(no-health)"; snapshot.controllerChoiceReason = "no-health"; }
            else if (health.UsesVerticalBossBar) { selected = controllers[2]; snapshot.controllerChoiceReason = "usesVerticalBossBar"; }
            else if (health.UsesSecondaryBossBar) { selected = controllers[1]; snapshot.controllerChoiceReason = "usesSecondaryBossBar"; }
            else { selected = controllers[0]; snapshot.controllerChoiceReason = "primary"; }
            if (health != null)
                snapshot.controllerChoice = selected == null ? "missing(null-controller)"
                    : (selected == controllers[2] ? "bossControllerSide"
                        : selected == controllers[1] ? "bossController2" : "bossController");
        }
        snapshot.controllers = rows;
        int registeredSlots = 0;
        string registeredDetail = "";
        for (int i = 0; i < rows.Length; i++)
        {
            if (rows[i].targetHealthMatches == "missing" || rows[i].targetHealthMatches == "not-applicable(no-health)") continue;
            int parsed;
            if (!int.TryParse(rows[i].targetHealthMatches, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) continue;
            if (parsed <= 0) continue;
            registeredSlots++;
            if (registeredDetail.Length > 0) registeredDetail += ";";
            registeredDetail += slots[i] + "=" + rows[i].targetHealthMatches;
        }
        snapshot.crossControllerStatus = health == null ? "missing(no-health)" : (registeredSlots == 1 ? "single" : (registeredSlots == 0 ? "unregistered" : "duplicate"));
        snapshot.crossControllerDetail = registeredDetail.Length == 0 ? "-" : registeredDetail;
        BashelliskBarSelected(snapshot, selected, health);
        BashelliskBarWire(snapshot);
    }

    private void BashelliskBarSelected(BashelliskBarSnapshot snapshot, GameUIBossHealthController controller, HealthHaver health)
    {
        if (controller == null) { snapshot.registrationStatus = "missing(no-controller)"; snapshot.barSpritesStatus = "missing(no-controller)"; return; }
        IList havers;
        string haversStatus;
        if (!BashelliskBarList(controller, "m_healthHavers", out havers, out haversStatus))
        {
            snapshot.registrationStatus = "missing(list:m_healthHavers)";
            snapshot.registrationReason = haversStatus;
            return;
        }
        int index = -1, matches = 0;
        if (health != null)
            for (int i = 0; i < havers.Count; i++)
                if (object.ReferenceEquals(havers[i], health)) { matches++; if (index < 0) index = i; }
        if (health == null) { snapshot.registrationStatus = "missing(no-health)"; return; }
        if (matches == 0) { snapshot.registrationStatus = "unregistered"; snapshot.registrationReason = "no-reference-in-m_healthHavers"; return; }
        if (matches > 1) { snapshot.registrationStatus = "duplicate"; snapshot.registrationReason = "reference-registered-times:" + matches.ToString(CultureInfo.InvariantCulture); return; }
        snapshot.registrationStatus = "registered";
        snapshot.registrationIndex = index.ToString(CultureInfo.InvariantCulture);
        snapshot.barIndex = index.ToString(CultureInfo.InvariantCulture);
        IList bars;
        string barsStatus;
        if (!BashelliskBarList(controller, "barSprites", out bars, out barsStatus))
        {
            snapshot.barSpritesStatus = barsStatus;
            snapshot.selectedBarStatus = "missing(list:barSprites)";
            return;
        }
        snapshot.barSpritesStatus = "observed";
        snapshot.barSpritesCount = bars.Count.ToString(CultureInfo.InvariantCulture);
        if (index >= bars.Count)
        {
            snapshot.barIndexInRange = "0";
            snapshot.selectedBarStatus = "missing(bar-index-out-of-range)";
            return;
        }
        snapshot.barIndexInRange = "1";
        snapshot.selectedBarStatus = "observed";
        snapshot.selectedBar = BashelliskBarSegment(bars[index], index);
    }

    private void BashelliskBarWire(BashelliskBarSnapshot snapshot)
    {
        BashelliskBarWireFrameRow row = new BashelliskBarWireFrameRow();
        snapshot.wireFrame = row;
        IDictionary frames = null;
        try
        {
            frames = Field<IDictionary>("bossFrames");
            row.framesCount = frames == null ? "missing(null:bossFrames)" : frames.Count.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception error)
        {
            row.framesCount = "missing(reflection:bossFrames:" + error.GetType().Name + ")";
        }
        string sequence = "missing";
        string receivedAt = "missing";
        try
        {
            uint value = Field<uint>("bossSequence");
            sequence = value.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception error) { sequence = "missing(reflection:bossSequence:" + error.GetType().Name + ")"; }
        try
        {
            float value = Field<float>("bossReceivedAt");
            receivedAt = BashelliskBarFloat(value);
        }
        catch (Exception error) { receivedAt = "missing(reflection:bossReceivedAt:" + error.GetType().Name + ")"; }
        row.bossSequence = sequence;
        row.bossReceivedAt = receivedAt;
        if (snapshot.role == "A")
        {
            // The authority sends the boss stream; it has no incoming boss frame of its own. This is
            // an explicit not-applicable, never an empty frame that reads as a zero reading.
            row.status = "not-applicable";
            row.reason = "role-host-no-incoming-frame";
            return;
        }
        if (frames == null) { row.status = "missing"; row.reason = "table:bossFrames"; return; }
        int wire;
        if (!int.TryParse(snapshot.wireId, NumberStyles.Integer, CultureInfo.InvariantCulture, out wire) || wire < 0)
        {
            row.status = "missing";
            row.reason = "wire-unknown";
            return;
        }
        object frame = null;
        bool found = false;
        foreach (DictionaryEntry entry in frames)
            if (entry.Key is int && (int)entry.Key == wire) { frame = entry.Value; found = true; break; }
        if (!found || frame == null)
        {
            row.status = "missing";
            row.reason = "no-frame-for-wire";
            return;
        }
        // The frame found by this wire must also carry the same id; a frame borrowed from another
        // entity (same HP, other wire) is not this wire's frame.
        string frameId = BashelliskBarRead(frame, "id");
        int frameIdValue;
        if (!int.TryParse(frameId, NumberStyles.Integer, CultureInfo.InvariantCulture, out frameIdValue)
            || frameIdValue != wire)
        {
            row.status = "missing";
            row.reason = "frame-id-mismatch:" + frameId;
            row.frameKey = wire.ToString(CultureInfo.InvariantCulture);
            row.frameId = frameId;
            return;
        }
        row.status = "observed";
        row.frameKey = wire.ToString(CultureInfo.InvariantCulture);
        row.frameId = frameId;
        row.health = BashelliskBarRead(frame, "health");
        row.maximum = BashelliskBarRead(frame, "maximum");
        row.flags = BashelliskBarRead(frame, "flags");
        object roomValue;
        if (BashelliskBarMember(frame, "room", out roomValue) && roomValue != null)
        {
            row.roomX = BashelliskBarRead(roomValue, "x");
            row.roomY = BashelliskBarRead(roomValue, "y");
        }
        else { row.roomX = "missing(member:room)"; row.roomY = "missing(member:room)"; }
        float received;
        if (float.TryParse(receivedAt, NumberStyles.Float, CultureInfo.InvariantCulture, out received))
            row.ageSeconds = BashelliskBarFloat(Time.unscaledTime - received);
        else row.ageSeconds = "missing(bossReceivedAt)";
    }

    private sealed class BashelliskDeathMaterialRow
    {
        public int sample, tc, frame, streams, parts;
        public string role = "", wire = "", sequence = "", viewSequence = "";
        public string row = "summary", ended = "", closed = "", terminal = "", view = "";
        public string part = "", collection = "", sprite = "", flags = "", materialKind = "", materialId = "";
        public string queue = "", keywords = "";
        public string[] values = new string[0], gpuKeywords = new string[0];
        public string gpuStatus = "missing", shader = "", node = "", visible = "", gpuQueue = "";
        public string perpendicular = "", gradient = "", contrast = "", applyFade = "";
        public string mainScaleX = "", mainScaleY = "", mainOffsetX = "", mainOffsetY = "";
    }
    private int BashelliskDeathMaterialSample;

    // 随现有部件 Trace 启用；只读死亡帧及其精灵，不推进协程或改写材质。
    private void SampleBashelliskDeathMaterials()
    {
        if (!BashelliskJammedPartsTrace) return;
        BashelliskDeathMaterialSample++;
        try
        {
            IDictionary streams = Field<IDictionary>(role == "A"
                ? "bashelliskDeathCaptures" : "bashelliskDeathStreams");
            if (streams == null)
            {
                BossFixtureLogBoth("BASHELLISK-DEATH-MATERIAL-READ-FAILED role=" + role + " table=missing");
                return;
            }
            if (streams.Count == 0)
                LogBashelliskDeathMaterial(new BashelliskDeathMaterialRow());
            foreach (DictionaryEntry entry in streams)
            {
                object state = entry.Value;
                object frame = BossFixtureMemberValue(state, "frame");
                IList parts = BossFixtureMemberValue(frame, "Parts") as IList;
                object view = BossFixtureMemberValue(state, "view");
                object sampler = BossFixtureMemberValue(state, "sampler");
                IList identities = BossFixtureMemberValue(sampler, "identities") as IList;
                IDictionary sprites = BossFixtureMemberValue(view, "sprites") as IDictionary;
                BashelliskDeathMaterialRow summary = new BashelliskDeathMaterialRow {
                    streams = streams.Count,
                    wire = Convert.ToString(entry.Key, CultureInfo.InvariantCulture),
                    sequence = Convert.ToString(BossFixtureMemberValue(frame, "Sequence"), CultureInfo.InvariantCulture),
                    viewSequence = Convert.ToString(BossFixtureMemberValue(view, "sequence"), CultureInfo.InvariantCulture),
                    ended = Convert.ToString(BossFixtureMemberValue(frame, "Ended"), CultureInfo.InvariantCulture),
                    closed = Convert.ToString(BossFixtureMemberValue(state, "closed"), CultureInfo.InvariantCulture),
                    terminal = Convert.ToString(BossFixtureMemberValue(state, "terminalReceived"), CultureInfo.InvariantCulture),
                    view = view == null ? "0" : "1",
                    parts = parts == null ? 0 : parts.Count
                };
                LogBashelliskDeathMaterial(summary);
                if (parts == null) continue;
                foreach (object part in parts)
                {
                    object material = BossFixtureMemberValue(part, "Material");
                    if (material == null) continue;
                    ushort id = Convert.ToUInt16(BossFixtureMemberValue(part, "Id"), CultureInfo.InvariantCulture);
                    float[] values = BossFixtureMemberValue(material, "Values") as float[];
                    string[] numbers = values == null ? new string[0] : new string[values.Length];
                    for (int i = 0; i < numbers.Length; i++) numbers[i] = values[i].ToString("R", CultureInfo.InvariantCulture);
                    BashelliskDeathMaterialRow reading = new BashelliskDeathMaterialRow {
                        row = "part", streams = summary.streams, wire = summary.wire,
                        sequence = summary.sequence, viewSequence = summary.viewSequence,
                        ended = summary.ended, closed = summary.closed, terminal = summary.terminal,
                        view = summary.view, parts = summary.parts,
                        part = id.ToString(CultureInfo.InvariantCulture),
                        collection = Convert.ToString(BossFixtureMemberValue(part, "Collection"), CultureInfo.InvariantCulture),
                        sprite = Convert.ToString(BossFixtureMemberValue(part, "Sprite"), CultureInfo.InvariantCulture),
                        flags = Convert.ToString(BossFixtureMemberValue(part, "Flags"), CultureInfo.InvariantCulture),
                        materialKind = Convert.ToString(BossFixtureMemberValue(material, "Kind"), CultureInfo.InvariantCulture),
                        materialId = Convert.ToString(BossFixtureMemberValue(material, "MaterialId"), CultureInfo.InvariantCulture),
                        queue = Convert.ToString(BossFixtureMemberValue(material, "Queue"), CultureInfo.InvariantCulture),
                        keywords = Convert.ToString(BossFixtureMemberValue(material, "Keywords"), CultureInfo.InvariantCulture),
                        values = numbers
                    };
                    tk2dBaseSprite sprite = role == "A"
                        ? (identities != null && id < identities.Count ? identities[id] as tk2dBaseSprite : null)
                        : (sprites == null ? null : sprites[id] as tk2dBaseSprite);
                    Material gpu = sprite == null || sprite.renderer == null ? null : sprite.renderer.sharedMaterial;
                    if (gpu != null && gpu.shader != null)
                    {
                        reading.gpuStatus = "observed";
                        reading.shader = gpu.shader.name;
                        reading.node = sprite.gameObject.name;
                        reading.visible = sprite.renderer.enabled && sprite.gameObject.activeInHierarchy ? "1" : "0";
                        reading.gpuQueue = gpu.renderQueue.ToString(CultureInfo.InvariantCulture);
                        reading.gpuKeywords = gpu.shaderKeywords;
                        Vector2 mainScale = gpu.GetTextureScale("_MainTex"), mainOffset = gpu.GetTextureOffset("_MainTex");
                        reading.mainScaleX = mainScale.x.ToString("R", CultureInfo.InvariantCulture);
                        reading.mainScaleY = mainScale.y.ToString("R", CultureInfo.InvariantCulture);
                        reading.mainOffsetX = mainOffset.x.ToString("R", CultureInfo.InvariantCulture);
                        reading.mainOffsetY = mainOffset.y.ToString("R", CultureInfo.InvariantCulture);
                        reading.perpendicular = gpu.GetFloat("_Perpendicular").ToString("R", CultureInfo.InvariantCulture);
                        if (gpu.HasProperty("_PhantomGradientScale"))
                            reading.gradient = gpu.GetFloat("_PhantomGradientScale").ToString("R", CultureInfo.InvariantCulture);
                        if (gpu.HasProperty("_PhantomContrastPower"))
                            reading.contrast = gpu.GetFloat("_PhantomContrastPower").ToString("R", CultureInfo.InvariantCulture);
                        if (gpu.HasProperty("_ApplyFade"))
                            reading.applyFade = gpu.GetFloat("_ApplyFade").ToString("R", CultureInfo.InvariantCulture);
                    }
                    LogBashelliskDeathMaterial(reading);
                }
            }
        }
        catch (Exception error)
        {
            BossFixtureLogBoth("BASHELLISK-DEATH-MATERIAL-READ-FAILED role=" + role + " " + error.GetType().Name + " " + error.Message);
        }
    }
    private void LogBashelliskDeathMaterial(BashelliskDeathMaterialRow reading)
    {
        reading.role = role;
        reading.sample = BashelliskDeathMaterialSample;
        reading.tc = Environment.TickCount;
        reading.frame = Time.frameCount;
        BossFixtureLogBoth("BASHELLISK-DEATH-MATERIAL-TRACE " + BashelliskBarJson(reading));
    }

    private void SampleBashellisk(RoomHandler room, float now)
    {
        try
        {
            if (role == "A") SampleBashelliskHost(room, now);
            else SampleBashelliskClient(room, now);
        }
        catch (Exception error) { BossFixtureLogBoth("BASHELLISK-SAMPLE-FAILED role=" + role + " " + error.Message); }
    }

    private void SampleBashelliskHost(RoomHandler room, float now)
    {
        AIActor boss = BossFixtureFindBoss(room);
        BashelliskHostSample sample = new BashelliskHostSample();
        sample.BossPresent = boss != null;
        if (boss != null)
        {
            sample.HasHealth = boss.healthHaver != null;
            if (sample.HasHealth)
            {
                sample.Hp = boss.healthHaver.GetCurrentHealth();
                sample.HpMax = boss.healthHaver.GetMaxHealth();
                sample.Alive = boss.healthHaver.IsAlive;
            }
            BashelliskHeadController head = boss.GetComponent<BashelliskHeadController>();
            sample.HeadPresent = head != null;
            if (head != null)
            {
                try
                {
                    LinkedList<BashelliskSegment> body = head.Body;
                    int segments = 0;
                    string segmentText = "";
                    if (body != null)
                    {
                        int index = 0;
                        for (LinkedListNode<BashelliskSegment> node = body.First; node != null; node = node.Next)
                        {
                            if (node.Value == null) continue;
                            segments++;
                            if (index < 6)
                            {
                                BashelliskSegment segment = node.Value;
                                BashelliskBodyController bodyController = segment as BashelliskBodyController;
                                tk2dBaseSprite sprite = segment.sprite;
                                string clip = "-";
                                tk2dSpriteAnimator animator = sprite == null ? null : sprite.GetComponent<tk2dSpriteAnimator>();
                                if (animator != null && animator.CurrentClip != null) clip = animator.CurrentClip.name;
                                segmentText += " seg" + index + "(sprite=" + (sprite == null ? "-" : sprite.spriteId.ToString(CultureInfo.InvariantCulture))
                                    + " pos=" + (segment.center == null ? "-" : segment.center.position.ToString())
                                    + " clip=" + clip
                                    + " broken=" + (bodyController == null ? "-" : (bodyController.IsBroken ? "1" : "0"))
                                    + " enabled=" + (segment.enabled ? "1" : "0") + ")";
                                index++;
                            }
                        }
                    }
                    sample.HasSegments = true;
                    sample.Segments = segments;
                    sample.HasPickups = true;
                    sample.Pickups = head.AvailablePickups == null ? 0 : head.AvailablePickups.Count;
                    sample.MidPickup = head.IsMidPickup;
                    tk2dSpriteAnimator headAnimator = head.sprite == null ? null : head.sprite.GetComponent<tk2dSpriteAnimator>();
                    sample.Clip = headAnimator != null && headAnimator.CurrentClip != null ? headAnimator.CurrentClip.name : "-";
                    string line = "BASHELLISK-HEAD phase=host segs=" + segments + " pickups=" + sample.Pickups
                        + " midPickup=" + (sample.MidPickup ? "1" : "0") + " clip=" + sample.Clip + segmentText;
                    if (line != BashelliskState.LastHostLine)
                    {
                        BashelliskState.LastHostLine = line;
                        BossFixtureLogBoth(line);
                    }
                }
                catch (Exception error)
                {
                    sample.HasSegments = false;
                    sample.HasPickups = false;
                    BossFixtureLogBoth("BASHELLISK-HEAD-READ-FAILED " + error.GetType().Name + " " + error.Message);
                }
            }
        }
        if (!BashelliskState.FixtureHealthRead)
        {
            PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
            if (player != null && player.healthHaver != null) BashelliskState.FixtureHealth(player.healthHaver.GetMaxHealth());
        }
        BashelliskState.Host(sample, now, Time.frameCount, room != null && BossFixtureRoomCleared(room));
    }

    private void SampleBashelliskClient(RoomHandler room, float now)
    {
        BashelliskClientSample sample = new BashelliskClientSample();
        // The death view is the per-segment death presentation, and it lives as its own scene
        // objects (`EtgmBashelliskDeath_<enemy>_<id>`, `EtgmBashelliskDeathFx_<id>`) precisely
        // because it destroys the replica. Counting them is the only way to answer "did the peer
        // actually receive and draw the per-segment death", independent of replica lifetime.
        try
        {
            sample.HasDeathViewObjects = true;
            UnityEngine.Object[] spritesInScene = UnityEngine.Object.FindObjectsOfType(typeof(tk2dBaseSprite));
            for (int i = 0; i < spritesInScene.Length; i++)
            {
                tk2dBaseSprite sprite = spritesInScene[i] as tk2dBaseSprite;
                if (sprite != null && sprite.gameObject != null
                    && sprite.gameObject.name.StartsWith("EtgmBashelliskDeath_", StringComparison.Ordinal))
                    sample.DeathViewParts++;
            }
            UnityEngine.Object[] systemsInScene = UnityEngine.Object.FindObjectsOfType(typeof(ParticleSystem));
            for (int i = 0; i < systemsInScene.Length; i++)
            {
                ParticleSystem system = systemsInScene[i] as ParticleSystem;
                if (system != null && system.gameObject != null
                    && system.gameObject.name.StartsWith("EtgmBashelliskDeathFx_", StringComparison.Ordinal))
                    sample.DeathViewEffects++;
            }
        }
        catch (Exception error)
        {
            sample.HasDeathViewObjects = false;
            BossFixtureLogBoth("BASHELLISK-DEATH-VIEW-COUNT-FAILED " + error.GetType().Name + " " + error.Message);
        }
        AIActor replica = BossFixtureFindReplicaBoss();
        sample.ReplicaPresent = replica != null;
        if (replica != null)
        {
            sample.ReplicaAlive = replica.healthHaver == null || replica.healthHaver.IsAlive;
            BashelliskHeadController clientHead = replica.GetComponent<BashelliskHeadController>();
            sample.HeadController = clientHead != null;
            try
            {
                IDictionary frameStates = Field<IDictionary>("replicaBodyFrames");
                if (frameStates != null)
                {
                    sample.HasFrames = true;
                    int frames = 0, partsMax = 0;
                    string partText = "";
                    foreach (DictionaryEntry entry in frameStates)
                    {
                        object frame = entry.Value;
                        if (frame == null) continue;
                        frames++;
                        IList parts = BossFixtureMemberValue(frame, "parts") as IList;
                        int count = parts == null ? 0 : parts.Count;
                        if (count > partsMax) partsMax = count;
                        if (parts != null && partText.Length < 200)
                        {
                            for (int i = 0; i < parts.Count && i < 3; i++)
                            {
                                object part = parts[i];
                                tk2dBaseSprite partSprite = BossFixtureMemberValue(part, "sprite") as tk2dBaseSprite;
                                partText += " part" + i + "(sprite=" + (partSprite == null ? "-" : partSprite.spriteId.ToString(CultureInfo.InvariantCulture))
                                    + " color=" + (partSprite == null ? "-" : partSprite.color.ToString()) + ")";
                            }
                        }
                    }
                    sample.Frames = frames;
                    sample.Parts = partsMax;
                    if (frames > 0 && partText.Length > 0)
                    {
                        string line = "BASHELLISK-REPLICA phase=client frames=" + frames + " parts=" + partsMax + partText;
                        if (line != BashelliskState.LastClientLine)
                        {
                            BashelliskState.LastClientLine = line;
                            BossFixtureLogBoth(line);
                        }
                    }
                }
            }
            catch (Exception error) { BossFixtureLogBoth("BASHELLISK-REPLICA-READ-FAILED " + error.GetType().Name + " " + error.Message); }
        }
        // #347/#85: the death view deliberately DESTROYS the replica, so reading the stream only
        // inside `if (replica != null)` made every real client death window report views=0 even
        // while the product logged `view apply parts=37`. The stream table is independent state.
        try
        {
            IDictionary deathStreams = Field<IDictionary>("bashelliskDeathStreams");
            if (deathStreams != null)
            {
                sample.HasDeathStreams = true;
                int streams = 0, closed = 0, views = 0;
                foreach (DictionaryEntry entry in deathStreams)
                {
                    object stream = entry.Value;
                    if (stream == null) continue;
                    streams++;
                    if (BossFixtureMemberValue(stream, "view") != null) views++;
                    object closedValue = BossFixtureMemberValue(stream, "closed");
                    if (closedValue != null && Convert.ToBoolean(closedValue, CultureInfo.InvariantCulture)) closed++;
                    object terminal = BossFixtureMemberValue(stream, "terminalReceived");
                    if (terminal != null && Convert.ToBoolean(terminal, CultureInfo.InvariantCulture)) sample.DeathTerminal = true;
                }
                sample.DeathStreams = streams;
                sample.DeathClosed = closed;
                sample.DeathViews = views;
                if (streams > 0 || closed > 0)
                    BossFixtureLogBoth("BASHELLISK-DEATH-CLIENT phase=client streams=" + streams + " closed=" + closed
                        + " views=" + views + " terminal=" + (sample.DeathTerminal ? "1" : "0")
                        + " replicaAlive=" + (sample.ReplicaAlive ? "1" : "0"));
            }
        }
        catch (Exception error) { BossFixtureLogBoth("BASHELLISK-DEATH-READ-FAILED " + error.GetType().Name + " " + error.Message); }
        if (!BashelliskState.FixtureHealthRead)
        {
            PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
            if (player != null && player.healthHaver != null) BashelliskState.FixtureHealth(player.healthHaver.GetMaxHealth());
        }
        BashelliskState.Client(sample, now);
    }

    // N1 input. The shared fixture owns the intro/card/bar sampling (BossFixtureIntroSeen /
    // BossFixtureIntroStartFrame / BossFixtureIntroEndFrame / BossFixtureClientPhases /
    // BossFixtureClientIntroSprites); this meter only reads them. Without this call N1 reported
    // `seen=0` on BOTH ends in the same window where the fixture's own line said `seen=1 card=1`
    // (native-85 window, 2026-10-26), which is a meter gap, not a product one.
    private void RefreshBashelliskIntroState()
    {
        try
        {
            BashelliskState.Intro(BossFixtureIntroSeen, BossFixtureIntroStartFrame, BossFixtureIntroEndFrame,
                BossFixtureClientPhases.Count, BossFixtureClientIntroSprites.Count);
        }
        catch (Exception error) { BossFixtureLogBoth("BASHELLISK-INTRO-READ-FAILED " + error.GetType().Name + " " + error.Message); }
    }

    private void PublishBashelliskObserved()
    {
        RefreshBashelliskIntroState();
        WriteBashelliskObservation();
    }

    private void WriteBashelliskObservation()
    {
        string n1, n2, n3, n4, n5, notes;
        BashelliskState.Summarize(out n1, out n2, out n3, out n4, out n5, out notes);
        BashelliskObservation.N1 = n1;
        BashelliskObservation.N2 = n2;
        BashelliskObservation.N3 = n3;
        BashelliskObservation.N4 = n4;
        BashelliskObservation.N5 = n5;
        BashelliskObservation.notes = notes;
        BashelliskObservation.status = BashelliskState.PendingStatus;
    }

    private string DescribeStages()
    {
        if (!BashelliskState.ClosedStages) return "null";
        return "{fight=" + (BashelliskState.DeathClosed ? BashelliskState.FightSeconds.ToString("0.0", CultureInfo.InvariantCulture) : "-1(reason=no-edge)")
            + ",death=" + (BashelliskState.DeathClosed ? BashelliskState.DeathSeconds.ToString("0.0", CultureInfo.InvariantCulture) : "-1(reason=no-edge)")
            + ",retire=" + (BashelliskState.HostRetired ? BashelliskState.RetireSeconds.ToString("0.0", CultureInfo.InvariantCulture) : "-1(reason=no-retire)") + "}";
    }

    private void SummarizeBashelliskObservation()
    {
        // One summary per window: the loop's own exit and the teardown hook can both reach here
        // (the hook exists because the loop may be killed), and publishing twice would rewrite the
        // receipt the first close already decided.
        if (BashelliskSummarized) return;
        BashelliskSummarized = true;
        WriteBashelliskObservation();
        string n1, n2, n3, n4, n5, notes;
        BashelliskState.Summarize(out n1, out n2, out n3, out n4, out n5, out notes);
        BossFixtureLogBoth("BASHELLISK-RESULT " + notes);
        BossFixtureLogBoth("BASHELLISK-N1 " + n1);
        BossFixtureLogBoth("BASHELLISK-N2 " + n2);
        BossFixtureLogBoth("BASHELLISK-N3 " + n3);
        BossFixtureLogBoth("BASHELLISK-N4 " + n4);
        BossFixtureLogBoth("BASHELLISK-N5 " + n5);
    }
}
