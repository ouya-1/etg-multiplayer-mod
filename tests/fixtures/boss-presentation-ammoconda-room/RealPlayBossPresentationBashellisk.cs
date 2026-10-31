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
using System.Security.Cryptography;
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
        string env = Environment.GetEnvironmentVariable("ETGM_CANDIDATE_SHA");
        if (!string.IsNullOrEmpty(env) && env.Length >= 8) return env.Substring(0, 8) + "(env)";
        try
        {
            string path = typeof(RealPlayProbe).Assembly.Location;
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return "unavailable(no-assembly-path)";
            byte[] hash;
            using (SHA256 sha = SHA256.Create())
            using (System.IO.FileStream stream = System.IO.File.OpenRead(path)) hash = sha.ComputeHash(stream);
            string text = "";
            for (int i = 0; i < 8; i++) text += hash[i].ToString("x2", CultureInfo.InvariantCulture);
            return text + "(assembly " + System.IO.Path.GetFileName(path) + " " + new System.IO.FileInfo(path).Length + "B)";
        }
        catch (Exception error) { return "unavailable(" + error.GetType().Name + ")"; }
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
