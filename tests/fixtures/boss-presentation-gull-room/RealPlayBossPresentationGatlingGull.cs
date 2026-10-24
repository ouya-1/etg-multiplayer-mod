// #80 compliant named Boss fixture: the real floor-1 GatlingGullRoom05 room entry.
// Read-only observation of the boss's own native entrance and retirement objects. This driver never
// triggers the intro, never spawns or moves an actor, never damages the boss and never sets PASS: it
// publishes bounded samples only, so a native window's judgement stays with the shared harness groups
// plus the issue-level analyzer. The shared fixture owns elevator, gathering, original character
// combat, native damage and the HealthHaver lifecycle; none of those paths are replaced here.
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

    private AIActor gullRoomBoss;
    private int gullRoomSamples;
    private int gullRoomPhaseMin = -1;
    private int gullRoomPhaseMax = -1;
    private int gullRoomIntroRunningFrames;
    private int gullRoomFeathersExpected = -1;
    private int gullRoomAnimatorCount = -1;
    private int gullRoomCrowMax;
    private float gullRoomIntroRunAt = -1f;
    private float gullRoomIntroEndAt = -1f;
    private bool gullRoomIntroRunningSeen;
    private bool gullRoomIntroEndedSeen;
    private bool gullRoomGullAnimatorEnabled;
    private bool gullRoomShadowEnabled;
    private bool gullRoomGunActive;
    private bool gullRoomOutroSeen;
    private bool gullRoomBossRetired;
    private bool gullRoomClientReplicaSeen;
    private bool gullRoomErrorLogged;
    private string gullRoomFeatherVfxName = "-";
    private string gullRoomFeatherDebrisName = "-";
    private string gullRoomGullClipName = "-";
    private string gullRoomCrowVfxName = "-";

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
        GatlingGullObservation.notes = "read-only bounded sample of the native entrance/retirement objects; no PASS claim";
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
                if (gullRoomBoss == null)
                {
                    if (gullRoomSamples > 0) gullRoomBossRetired = true;
                }
                else
                {
                    SampleGatlingGullPresentation(room, gullRoomBoss);
                }
                if (role != "A" && Time.realtimeSinceStartup >= nextReplicaPoll)
                {
                    nextReplicaPoll = Time.realtimeSinceStartup + 0.5f;
                    if (BossFixtureFindReplicaBoss() != null) gullRoomClientReplicaSeen = true;
                }
                if (gullRoomBossRetired && gullRoomOutroSeen && role == "A") break;
                if (gullRoomBossRetired && role != "A" && gullRoomClientReplicaSeen) break;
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

    // Kept as a name-only hook so the shared harness API stays identical to the other named fixtures.
    internal void SampleGatlingGullPresentation(RoomHandler room, string phase)
    {
        SampleGatlingGullPresentation(room, gullRoomBoss);
    }

    internal void SampleGatlingGullPresentation(RoomHandler room, AIActor boss)
    {
        if (boss == null) return;
        gullRoomSamples++;
        GatlingGullIntroDoer intro = boss.GetComponent<GatlingGullIntroDoer>();
        if (intro != null)
        {
            int phase = GullRoomInt(BossFixtureMemberValue(intro, "m_currentPhase"), -1);
            if (phase >= 0)
            {
                if (gullRoomPhaseMin < 0 || phase < gullRoomPhaseMin) gullRoomPhaseMin = phase;
                if (phase > gullRoomPhaseMax) gullRoomPhaseMax = phase;
            }
            bool running = GullRoomBool(BossFixtureMemberValue(intro, "m_isRunning"), false);
            if (running)
            {
                gullRoomIntroRunningFrames++;
                if (!gullRoomIntroRunningSeen)
                {
                    gullRoomIntroRunningSeen = true;
                    gullRoomIntroRunAt = Time.realtimeSinceStartup;
                }
            }
            else if (gullRoomIntroRunningSeen && !gullRoomIntroEndedSeen && gullRoomIntroRunningFrames > 5)
            {
                gullRoomIntroEndedSeen = true;
                gullRoomIntroEndAt = Time.realtimeSinceStartup;
            }
            if (intro.numFeathersToSpawn > 0 && gullRoomFeathersExpected < 0)
                gullRoomFeathersExpected = intro.numFeathersToSpawn;
            if (intro.feathersVFX != null && GullRoomIsDash(gullRoomFeatherVfxName))
                gullRoomFeatherVfxName = intro.feathersVFX.name;
            if (intro.feathersDebris != null && GullRoomIsDash(gullRoomFeatherDebrisName))
                gullRoomFeatherDebrisName = intro.feathersDebris.name;
            if (intro.gullAnimator != null)
            {
                gullRoomGullAnimatorEnabled = intro.gullAnimator.enabled;
                if (intro.gullAnimator.CurrentClip != null) gullRoomGullClipName = intro.gullAnimator.CurrentClip.name;
            }
            IList animators = BossFixtureMemberValue(intro, "m_animators") as IList;
            if (animators != null && animators.Count > gullRoomAnimatorCount)
                gullRoomAnimatorCount = animators.Count;
            GameObject gun = BossFixtureMemberValue(intro, "gunObject") as GameObject;
            if (gun != null) gullRoomGunActive = gun.activeSelf;
            tk2dSpriteAnimator shadow = BossFixtureMemberValue(intro, "m_shadowAnimator") as tk2dSpriteAnimator;
            if (shadow != null) gullRoomShadowEnabled = shadow.enabled;
        }
        GatlingGullOutroDoer outro = boss.GetComponent<GatlingGullOutroDoer>();
        if (outro != null)
        {
            gullRoomOutroSeen = true;
            if (outro.CrowVFX != null && GullRoomIsDash(gullRoomCrowVfxName))
                gullRoomCrowVfxName = outro.CrowVFX.name;
            IList crows = BossFixtureMemberValue(outro, "m_extantCrows") as IList;
            if (crows != null && crows.Count > gullRoomCrowMax) gullRoomCrowMax = crows.Count;
        }
    }

    private void SummarizeGatlingGullRoomObservation()
    {
        string intro = "role=" + role
            + " samples=" + gullRoomSamples
            + " phase=" + (gullRoomPhaseMin < 0 ? "unknown" : (gullRoomPhaseMin + ".." + gullRoomPhaseMax).ToString())
            + " introRunning=" + (gullRoomIntroRunningSeen ? 1 : 0)
            + " introEnded=" + (gullRoomIntroEndedSeen ? 1 : 0)
            + " introRunFrames=" + gullRoomIntroRunningFrames
            + " feathersExpected=" + gullRoomFeathersExpected
            + " vfx=" + gullRoomFeatherVfxName
            + " debris=" + gullRoomFeatherDebrisName
            + " gullClip=" + gullRoomGullClipName
            + " animators=" + gullRoomAnimatorCount
            + " animatorEnabled=" + (gullRoomGullAnimatorEnabled ? 1 : 0)
            + " shadowEnabled=" + (gullRoomShadowEnabled ? 1 : 0)
            + " gunActive=" + (gullRoomGunActive ? 1 : 0);
        string retirement = "role=" + role
            + " outroSeen=" + (gullRoomOutroSeen ? 1 : 0)
            + " crowMax=" + gullRoomCrowMax
            + " crowVfx=" + gullRoomCrowVfxName
            + " bossRetired=" + (gullRoomBossRetired ? 1 : 0)
            + " clientReplica=" + (gullRoomClientReplicaSeen ? 1 : 0);
        string window = gullRoomIntroRunAt < 0f || gullRoomIntroEndAt < 0f
            ? "introWindow=unmeasured"
            : "introWindow=" + (gullRoomIntroEndAt - gullRoomIntroRunAt).ToString("0.000");
        BossFixtureLogBoth(GullRoomTestId + " SUMMARY " + intro + " " + retirement + " " + window
            + " verdict=INCOMPLETE(sample-only;no-PASS)");
        GatlingGullObservation.notes = "read-only bounded sample (no PASS): " + intro + " " + retirement
            + " " + window + "; judgement stays with the shared harness groups and the issue analyzer";
    }

    private static bool GullRoomIsDash(string value)
    {
        return string.IsNullOrEmpty(value) || value == "-";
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
