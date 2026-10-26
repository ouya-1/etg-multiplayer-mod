// Boss-specific native presentation observer (issue 85, Ammoconda/Bashellisk).
// Read-only: the shared fixture owns the native elevator, gathering, real boss door,
// the original character attack, native damage and HealthHaver lifecycle.
// This observer records what the native Bashellisk presentation actually does and binds the
// readings into the shared BossPresentationFixtureObservation (N1..N5 + notes).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation BashelliskObservation = new BossPresentationFixtureObservation();
    private static readonly BashelliskObservationState BashelliskState = new BashelliskObservationState();
    // Teardown may stop and close the meter; these make the close idempotent and stop a path that
    // never started the observation from publishing anything.
    private static bool BashelliskStarted;
    private static bool BashelliskSummarized;

    private static void RegisterBossFixtureObserver()
    {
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
        if (!BashelliskStarted) return;
        BashelliskState.CloseStages("teardown");
        SummarizeBashelliskObservation();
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
