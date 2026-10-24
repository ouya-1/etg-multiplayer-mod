// Boss-specific native presentation observer (issue 85, Ammoconda/Bashellisk).
// Read-only: the shared fixture owns the native elevator, gathering, real boss door,
// the original character attack, native damage and HealthHaver lifecycle.
// This observer only records what the native Bashellisk presentation actually does.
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
        BashelliskObservation);
    }

    // ---- P0-1 candidate identity: the DLL that is actually running, not an env assumption ----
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

    // ---- observation state (A = host, B = client) ----
    private int BsSamples;
    private string BsProduct = "unavailable";
    private string BsRoom = "unavailable";
    private string BsLastHostLine = "";
    private string BsLastClientLine = "";
    private bool BsHostSeen, BsHostHeadSeen, BsHostDeathSeen, BsHostRetired;
    private int BsHostSegmentsFirst = -1, BsHostSegmentsMax, BsHostSegmentsLast;
    private int BsHostGrowEvents, BsHostPickupMax, BsHostMidPickupEdges, BsHostDeathSegments;
    // minos 2026-10-25: post-death MAX equals the first post-death sample and can equal the pre-death
    // total, which would make "gone >= 1" a false negative. The gone measure is the MINIMUM observed
    // after the death edge (segments are destroyed one by one by BashelliskDeathController.OnDeathCR).
    private int BsHostDeathSegmentsMin = -1;
    private bool BsHostFeedSeen, BsMidPickupWas;
    private float BsHostHpFirst = -1f, BsHostHpLast = -1f, BsHostHpMax = -1f;
    private int BsClientFramesMax, BsClientPartsMax, BsClientPartsFirst = -1;
    private bool BsClientGrowthSeen, BsClientDeathTerminalSeen, BsClientRetired;
    private int BsClientDeathStreamsMax, BsClientDeathClosed, BsClientDeathViews;
    private bool BsClientHeadSeen;

    private IEnumerator ObserveBashelliskPresentation(RoomHandler room)
    {
        // #85/#86 capability: supply the shared fixture-health triple explicitly; drivers that do
        // not call this leave MISSING(...) in the shared receipt instead of inventing values.
        BossFixtureProvideFixtureHealth(InstanceFixtureHealth, InstanceFixtureHealth, InstanceFixtureHealthNoRefill);
        BsProduct = BashelliskProductIdentity();
        BsRoom = (room == null ? "no-room" : room.GetRoomName() + "@" + (room.area == null ? "no-area" : room.area.basePosition.ToString()));
        BossFixtureLogBoth("BASHELLISK-BEGIN role=" + role + " product=" + BsProduct + " room=" + BsRoom
            + " bossGuid=" + BossFixtureRegistrationIdentity.bossGuid + " targetFloor=" + BossFixtureRegistrationIdentity.targetFloor
            + " observationSeconds=" + BossFixtureRegistrationIdentity.observationSeconds.ToString("0", CultureInfo.InvariantCulture));
        float started = Time.realtimeSinceStartup;
        float limit = started + BossFixtureRegistrationIdentity.observationSeconds;
        float next = 0f;
        float postDeathUntil = -1f;
        while (Time.realtimeSinceStartup < limit)
        {
            if (Time.realtimeSinceStartup >= next)
            {
                next = Time.realtimeSinceStartup + 0.5f;
                SampleBashelliskPresentation(room, "fight");
            }
            if (BsHostDeathSeen && postDeathUntil < 0f) postDeathUntil = Time.realtimeSinceStartup + 20f;
            bool bothDone = role == "A" ? (BsHostRetired && BsClientRetired) : (BsClientRetired && BsHostRetired);
            if (bothDone && postDeathUntil > 0f && Time.realtimeSinceStartup > postDeathUntil) break;
            if (postDeathUntil > 0f && Time.realtimeSinceStartup > postDeathUntil + 25f) break;
            yield return null;
        }
        SampleBashelliskPresentation(room, "final");
        SummarizeBashelliskObservation();
    }

    internal void SampleBashelliskPresentation(RoomHandler room, string phase)
    {
        BsSamples++;
        try
        {
            if (role == "A") SampleBashelliskHost(room, phase);
            else SampleBashelliskClient(room, phase);
        }
        catch (Exception error) { BossFixtureLogBoth("BASHELLISK-SAMPLE-FAILED role=" + role + " " + error.Message); }
    }

    // ---- host: native head + body segments + pickups + death sequence ----
    private void SampleBashelliskHost(RoomHandler room, string phase)
    {
        AIActor boss = BossFixtureFindBoss(room);
        if (boss == null)
        {
            if (BsHostSeen) BsHostRetired = true;
            return;
        }
        BsHostSeen = true;
        if (boss.healthHaver != null)
        {
            float hp = boss.healthHaver.GetCurrentHealth();
            if (BsHostHpFirst < 0f) BsHostHpFirst = hp;
            BsHostHpLast = hp;
            BsHostHpMax = Mathf.Max(BsHostHpMax, boss.healthHaver.GetMaxHealth());
            if (!boss.healthHaver.IsAlive) BsHostDeathSeen = true;
        }
        BashelliskHeadController head = boss.GetComponent<BashelliskHeadController>();
        BashelliskDeathController death = boss.GetComponent<BashelliskDeathController>();
        int segments = 0;
        string segmentText = "";
        if (head != null)
        {
            BsHostHeadSeen = true;
            LinkedList<BashelliskSegment> body = head.Body;
            int index = 0;
            for (LinkedListNode<BashelliskSegment> node = body == null ? null : body.First; node != null; node = node.Next)
            {
                BashelliskSegment segment = node.Value;
                if (segment == null) continue;
                segments++;
                if (index < 6)
                {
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
            if (BsHostSegmentsFirst < 0) BsHostSegmentsFirst = segments;
            if (segments > BsHostSegmentsLast && BsSamples > 1) BsHostGrowEvents++;
            if (segments > BsHostSegmentsMax) BsHostSegmentsMax = segments;
            BsHostSegmentsLast = segments;
            if (head.AvailablePickups != null && head.AvailablePickups.Count > BsHostPickupMax)
                BsHostPickupMax = head.AvailablePickups.Count;
            bool midPickup = head.IsMidPickup;
            if (midPickup && !BsMidPickupWas) BsHostMidPickupEdges++;
            if (!midPickup && BsMidPickupWas) BsHostFeedSeen = true;
            BsMidPickupWas = midPickup;
            string headClip = "-";
            tk2dSpriteAnimator headAnimator = head.sprite == null ? null : head.sprite.GetComponent<tk2dSpriteAnimator>();
            if (headAnimator != null && headAnimator.CurrentClip != null) headClip = headAnimator.CurrentClip.name;
            string line = "BASHELLISK-HEAD phase=" + phase + " segs=" + segments + " pickups="
                + (head.AvailablePickups == null ? -1 : head.AvailablePickups.Count)
                + " midPickup=" + (midPickup ? "1" : "0") + " clip=" + headClip + segmentText;
            if (line != BsLastHostLine)
            {
                BsLastHostLine = line;
                BossFixtureLogBoth(line);
            }
        }
        else
        {
            BossFixtureLogBoth("BASHELLISK-HEAD phase=" + phase + " headController=0 hp=" + BsHostHpLast.ToString("0.0", CultureInfo.InvariantCulture));
        }
        if (BsHostDeathSeen)
        {
            if (BsHostDeathSegments < segments) BsHostDeathSegments = segments;
            if (BsHostDeathSegmentsMin < 0 || segments < BsHostDeathSegmentsMin) BsHostDeathSegmentsMin = segments;
            BossFixtureLogBoth("BASHELLISK-DEATH-HOST phase=" + phase + " deathController=" + (death == null ? "0" : "1")
                + " remainingSegments=" + segments + " remainingSegmentsMin=" + BsHostDeathSegmentsMin
                + " hp=" + BsHostHpLast.ToString("0.0", CultureInfo.InvariantCulture)
                + " bossNull=0");
        }
    }

    // ---- client: replicated 0xAC body frames + 0xB9 death stream + replica actor ----
    private void SampleBashelliskClient(RoomHandler room, string phase)
    {
        AIActor replica = BossFixtureFindReplicaBoss();
        int frames = 0, partsMax = 0;
        string partText = "";
        IDictionary frameStates = Field<IDictionary>("replicaBodyFrames");
        if (frameStates != null)
        {
            foreach (DictionaryEntry entry in frameStates)
            {
                object frame = entry.Value;
                if (frame == null) continue;
                frames++;
                IList parts = BossFixtureMemberValue(frame, "parts") as IList;
                int count = parts == null ? 0 : parts.Count;
                if (count > partsMax) partsMax = count;
                if (parts != null && parts.Count > 0 && partText.Length < 260)
                {
                    for (int i = 0; i < parts.Count && i < 5; i++)
                    {
                        object part = parts[i];
                        object spriteObject = BossFixtureMemberValue(part, "sprite");
                        tk2dBaseSprite partSprite = spriteObject as tk2dBaseSprite;
                        partText += " part" + i + "(sprite=" + (partSprite == null ? "-" : partSprite.spriteId.ToString(CultureInfo.InvariantCulture))
                            + " prefab=" + (BossFixtureMemberValue(part, "prefab") ?? "-")
                            + " color=" + (partSprite == null ? "-" : partSprite.color.ToString())
                            + " pos=" + (partSprite == null ? "-" : partSprite.transform.position.ToString()) + ")";
                    }
                }
            }
        }
        if (frames > BsClientFramesMax) BsClientFramesMax = frames;
        if (partsMax > BsClientPartsMax) BsClientPartsMax = partsMax;
        if (BsClientPartsFirst < 0 && partsMax > 0) BsClientPartsFirst = partsMax;
        if (BsClientPartsFirst >= 0 && partsMax > BsClientPartsFirst) BsClientGrowthSeen = true;
        string deathText = "";
        int streams = 0, closed = 0, views = 0;
        IDictionary deathStreams = Field<IDictionary>("bashelliskDeathStreams");
        if (deathStreams != null)
        {
            foreach (DictionaryEntry entry in deathStreams)
            {
                object stream = entry.Value;
                if (stream == null) continue;
                streams++;
                object view = BossFixtureMemberValue(stream, "view");
                if (view != null) views++;
                object closedValue = BossFixtureMemberValue(stream, "closed");
                if (closedValue != null && Convert.ToBoolean(closedValue, CultureInfo.InvariantCulture)) closed++;
                object terminal = BossFixtureMemberValue(stream, "terminalReceived");
                if (terminal != null && Convert.ToBoolean(terminal, CultureInfo.InvariantCulture)) BsClientDeathTerminalSeen = true;
            }
        }
        if (streams > BsClientDeathStreamsMax) BsClientDeathStreamsMax = streams;
        if (closed > BsClientDeathClosed) BsClientDeathClosed = closed;
        if (views > BsClientDeathViews) BsClientDeathViews = views;
        if (streams > 0) deathText = " deathStreams=" + streams + " closed=" + closed + " views=" + views
            + " terminal=" + (BsClientDeathTerminalSeen ? "1" : "0");
        BashelliskHeadController clientHead = replica == null ? null : replica.GetComponent<BashelliskHeadController>();
        if (clientHead != null) BsClientHeadSeen = true;
        if (replica == null)
        {
            if (BsClientFramesMax > 0 && BsClientPartsMax > 0) BsClientRetired = true;
        }
        else if (replica.healthHaver != null && !replica.healthHaver.IsAlive)
        {
            BossFixtureLogBoth("BASHELLISK-DEATH-CLIENT phase=" + phase + " replicaAlive=0 hp="
                + replica.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture) + deathText);
        }
        string line = "BASHELLISK-REPLICA phase=" + phase + " frames=" + frames + " parts=" + partsMax
            + " headController=" + (clientHead == null ? "0" : "1") + partText + deathText
            + " replicaActor=" + (replica == null ? "0" : "1");
        if (line != BsLastClientLine)
        {
            BsLastClientLine = line;
            BossFixtureLogBoth(line);
        }
    }

    private void SummarizeBashelliskObservation()
    {
        int introSeen = BossFixtureIntroSeen ? 1 : 0;
        BashelliskObservation.N1 = "intro seen=" + introSeen + " start=" + BossFixtureIntroStartFrame
            + " end=" + BossFixtureIntroEndFrame + " clientPhases=" + BossFixtureClientPhases.Count
            + " clientIntroSprites=" + BossFixtureClientIntroSprites.Count;
        BashelliskObservation.N2 = "hostSegments first=" + BsHostSegmentsFirst + " max=" + BsHostSegmentsMax
            + " last=" + BsHostSegmentsLast + " growEvents=" + BsHostGrowEvents
            + " clientFramesMax=" + BsClientFramesMax + " clientPartsMax=" + BsClientPartsMax;
        BashelliskObservation.N3 = "pickupMax=" + BsHostPickupMax + " midPickupEdges=" + BsHostMidPickupEdges
            + " feedCompleted=" + (BsHostFeedSeen ? 1 : 0) + " grows=" + BsHostGrowEvents
            + " clientPartsGrowth=" + (BsClientGrowthSeen ? 1 : 0);
        BashelliskObservation.N4 = "hostDeath=" + (BsHostDeathSeen ? 1 : 0) + " deathSegments=" + BsHostDeathSegments
            + " deathSegmentsMin=" + BsHostDeathSegmentsMin
            + " clientDeathStreams=" + BsClientDeathStreamsMax + " closed=" + BsClientDeathClosed
            + " views=" + BsClientDeathViews + " terminal=" + (BsClientDeathTerminalSeen ? 1 : 0);
        BashelliskObservation.N5 = "hostRetired=" + (BsHostRetired ? 1 : 0) + " clientRetired=" + (BsClientRetired ? 1 : 0)
            + " barVisible=" + (BossFixtureBarVisible() ? 1 : 0) + " samples=" + BsSamples;
        BashelliskObservation.status = "INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)";
        BashelliskObservation.notes = "product=" + BsProduct + " role=" + role + " room=" + BsRoom
            + " hpFirst=" + BsHostHpFirst.ToString("0.0", CultureInfo.InvariantCulture)
            + " hpLast=" + BsHostHpLast.ToString("0.0", CultureInfo.InvariantCulture)
            + " hpMax=" + BsHostHpMax.ToString("0.0", CultureInfo.InvariantCulture)
            + " clientFrames=" + BsClientFramesMax + " clientParts=" + BsClientPartsMax
            + " clientHead=" + (BsClientHeadSeen ? 1 : 0) + " hostHead=" + (BsHostHeadSeen ? 1 : 0)
            + " samples=" + BsSamples;
        BossFixtureLogBoth("BASHELLISK-RESULT " + BashelliskObservation.notes);
        BossFixtureLogBoth("BASHELLISK-N1 " + BashelliskObservation.N1);
        BossFixtureLogBoth("BASHELLISK-N2 " + BashelliskObservation.N2);
        BossFixtureLogBoth("BASHELLISK-N3 " + BashelliskObservation.N3);
        BossFixtureLogBoth("BASHELLISK-N4 " + BashelliskObservation.N4);
        BossFixtureLogBoth("BASHELLISK-N5 " + BashelliskObservation.N5);
    }
}
