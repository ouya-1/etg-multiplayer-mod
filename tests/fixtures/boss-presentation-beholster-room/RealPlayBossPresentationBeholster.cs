// Boss-specific native presentation observer (issue 82, Beholster normal floor).
// Read-only: the shared fixture owns the native elevator, gathering, real boss door,
// original character attack, native damage and HealthHaver lifecycle.
// This observer records only what the native Beholster presentation actually does.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Reflection;
using EtgMultiplayer;
using HarmonyLib;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation BeholsterObservation = new BossPresentationFixtureObservation();

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-beholster-room", issue = 82, bossGuid = "4b992de5b4274168a8878ef9bf7ea36b",
            targetFloor = 2, expectedRoom = "BeholsterRoom",
            observationSeconds = 120f
        },
        delegate(RealPlayProbe probe, RoomHandler room) {
            return probe.ObserveBeholsterPresentation(room);
        },
        BeholsterObservation,
        // #82 native82c: the shared fixture tears the observer down before the final snapshot.
        // Without a finalize hook the meter kept running until process exit, so no N1..N5 ever
        // reached the receipt (observation stayed at its default `unobserved`).
        delegate(RealPlayProbe probe) { probe.FinalizeBeholsterObservation(); });
    }

    private bool BhFinalized;
    internal void FinalizeBeholsterObservation()
    {
        if (BhFinalized) return;
        BhFinalized = true;
        BhObservedSeconds = (int)(Time.realtimeSinceStartup - BhStartedAt);
        if (BhExitReason == "deadline") BhExitReason = "teardown";
        // Teardown can observe the shared death chain after the native replica has been removed.
        // Preserve that authoritative edge even when no actor remains to sample in this frame.
        if (BossFixtureDeathChain)
        {
            if (role == "A") { BhHostDeathSeen = true; BhHostDeathSnapshot = true; }
            else { BhClientDeathSeen = true; BhClientDeathSnapshot = true; }
        }
        try { SampleBeholsterPresentation(null, "teardown"); }
        catch (Exception error) { BossFixtureLogBoth("BEHOLSTER-SAMPLE-FAILED teardown " + error.Message); }
        SummarizeBeholsterObservation(BhObservedSeconds, BhExitReason);
    }

    private static float BeholsterObservationBudgetSeconds()
    {
        string raw = Environment.GetEnvironmentVariable("ETGM_BOSS_OBSERVATION_SECONDS");
        if (string.IsNullOrEmpty(raw)) throw new InvalidOperationException("missing fixture observationSeconds: ETGM_BOSS_OBSERVATION_SECONDS");
        float seconds;
        if (!float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds)
            || seconds < 1f || seconds > 600f)
            throw new InvalidOperationException("invalid fixture observationSeconds: " + raw);
        return seconds;
    }

    // ---- observation state (A = host, B = client) ----
    private int BhSamples;
    private int BhHostLogs, BhClientLogs;
    private string BhProduct = "unavailable";
    private float BhStartedAt;
    private string BhRoom = "unavailable";
    private string BhLastHostLine = "";
    private string BhLastClientLine = "";
    private string BhHostBodyClip = "-";
    private string BhClientBodyClip = "-";
    private string BhHostEyeClip = "-";
    private string BhClientEyeClip = "-";
    private bool BhHostSeen, BhHostRetired;
    private bool BhClientSeen, BhClientRetired;
    private bool BhHostDeathSeen, BhClientDeathSeen;
    private bool BhHostDeathSnapshot, BhClientDeathSnapshot;
    private bool BhHostLaserStartSeen, BhHostLaserStopSeen, BhHostBeamSeen;
    private bool BhHostLaserWas, BhClientChargeWas;
    private bool BhClientChargeStartSeen, BhClientChargeStopSeen;
    private int BhHostLaserEdges, BhClientChargeEdges;
    private int BhHostTentaclesFirst = -1, BhHostTentaclesMax, BhHostGunsMax, BhHostGunsVisibleMax, BhHostGunsAttachedMax;
    private int BhHostEyeVisible, BhHostPupilVisible;
    private int BhClientPartsFirst = -1, BhClientPartsMax, BhClientBodyPathsMax, BhClientGunPathsMax;
    private int BhClientTentaclesMax, BhClientGunsAttachedMax, BhClientGunsMax, BhClientVisibleMax;
    private int BhClientChargeViewsMax, BhClientChargePartsMax, BhClientChargeVisibleMax;
    private int BhClientDeathParts = -1, BhClientDeathVisible = -1, BhClientDeathMapParts = -1;
    private int BhHostDeathTentacles = -1, BhHostDeathGuns = -1, BhHostDeathEye = -1, BhHostDeathPupil = -1;
    private float BhHostHpFirst = -1f, BhHostHpLast = -1f, BhHostHpMax = -1f;
    private string BhHostMapRetired = "-";
    private string BhClientMapRetired = "-";
    private string BhLastPhase = "";
    private float BhNextHeartbeat;
    private int BhObservedSeconds;
    private string BhExitReason = "deadline";
    private bool BhClientTableMissing;
    private bool BhChargeTableMissing;
    private int BhNativeGrenade, BhNativeHoming, BhNativeSpawn, BhRegisteredGrenade, BhRegisteredHoming, BhRegisteredSpawn;
    private int BhClientGrenade, BhClientHoming, BhClientSpawn, BhVisibleGrenade, BhVisibleHoming, BhVisibleSpawn;
    private string BhProjectileState = "unobserved(no-projectile-map)";
    private string BhRemainingEnemies = "";
    private int BhRemainingLogs;
    private int BhPeakNative, BhPeakRegistered, BhPeakVisible;
    private int BhPeakGrenade, BhPeakHoming, BhPeakSpawn;
    private static readonly string[] BhProjectileNames = {
        "Beholster_Football_projectile_dark", "Beholster_Homing_Missile", "Floating_Eye_Spawn_Projectile"
    };
    private static int BhProjectileKind(string name)
    {
        if (string.IsNullOrEmpty(name)) return -1;
        for (int i = 0; i < BhProjectileNames.Length; i++) if (name.StartsWith(BhProjectileNames[i], StringComparison.Ordinal)) return i;
        return -1;
    }
    private void SampleBeholsterProjectiles()
    {
        IDictionary states = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
        if (states == null) { BhProjectileState = "unobserved(no-projectile-map)"; return; }
        int native = 0, registered = 0, visible = 0;
        int[] nativeCounts = new int[3], registeredCounts = new int[3], visibleCounts = new int[3];
        foreach (DictionaryEntry entry in states)
        {
            object state = entry.Value;
            Projectile projectile = state is Projectile ? (Projectile)state : BossFixtureMemberValue(state, "projectile") as Projectile;
            if (projectile == null) continue;
            AIActor nativeOwner = projectile.Owner as AIActor;
            if (role == "A" && (nativeOwner == null || nativeOwner.EnemyGuid != "4b992de5b4274168a8878ef9bf7ea36b")) continue;
            int kind = BhProjectileKind(projectile.name);
            if (kind < 0) continue;
            native++; nativeCounts[kind]++; registered++; registeredCounts[kind]++;
            if (projectile.sprite != null && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled
                && projectile.gameObject.activeInHierarchy) { visible++; visibleCounts[kind]++; }
        }
        if (role == "A")
        {
            BhNativeGrenade = nativeCounts[0]; BhNativeHoming = nativeCounts[1]; BhNativeSpawn = nativeCounts[2];
            BhRegisteredGrenade = registeredCounts[0]; BhRegisteredHoming = registeredCounts[1]; BhRegisteredSpawn = registeredCounts[2];
        }
        else
        {
            BhClientGrenade = Mathf.Max(BhClientGrenade, nativeCounts[0]); BhClientHoming = Mathf.Max(BhClientHoming, nativeCounts[1]); BhClientSpawn = Mathf.Max(BhClientSpawn, nativeCounts[2]);
            BhVisibleGrenade = Mathf.Max(BhVisibleGrenade, visibleCounts[0]); BhVisibleHoming = Mathf.Max(BhVisibleHoming, visibleCounts[1]); BhVisibleSpawn = Mathf.Max(BhVisibleSpawn, visibleCounts[2]);
        }
        BhPeakNative = Mathf.Max(BhPeakNative, native); BhPeakRegistered = Mathf.Max(BhPeakRegistered, registered); BhPeakVisible = Mathf.Max(BhPeakVisible, visible);
        BhPeakGrenade = Mathf.Max(BhPeakGrenade, nativeCounts[0]); BhPeakHoming = Mathf.Max(BhPeakHoming, nativeCounts[1]); BhPeakSpawn = Mathf.Max(BhPeakSpawn, nativeCounts[2]);
        BhProjectileState = "role=" + role + " native=" + native + " registered=" + registered + " visible=" + visible
            + " peakNative=" + BhPeakNative + " peakRegistered=" + BhPeakRegistered + " peakVisible=" + BhPeakVisible
            + " peakGrenade=" + BhPeakGrenade + " peakHoming=" + BhPeakHoming + " peakSpawn=" + BhPeakSpawn
            + " grenade=" + nativeCounts[0] + "/" + registeredCounts[0] + "/" + visibleCounts[0]
            + " homing=" + nativeCounts[1] + "/" + registeredCounts[1] + "/" + visibleCounts[1]
            + " spawn=" + nativeCounts[2] + "/" + registeredCounts[2] + "/" + visibleCounts[2];
    }

    private string BeholsterProductIdentity()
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

    private static string BhOn(tk2dBaseSprite sprite)
    {
        if (sprite == null || sprite.renderer == null || !sprite.gameObject.activeInHierarchy) return "0";
        return sprite.renderer.enabled ? "1" : "0";
    }

    private static string BhId(tk2dBaseSprite sprite)
    {
        return sprite == null ? "-" : sprite.spriteId.ToString(CultureInfo.InvariantCulture);
    }

    private static string BhClip(tk2dBaseSprite sprite)
    {
        if (sprite == null) return "-";
        try
        {
            tk2dSpriteAnimator animator = sprite.GetComponent<tk2dSpriteAnimator>();
            if (animator == null || animator.CurrentClip == null) return "-";
            return animator.CurrentClip.name.Replace(" ", "_");
        }
        catch (Exception) { return "unavailable"; }
    }

    private static string BhParent(tk2dBaseSprite sprite)
    {
        if (sprite == null || sprite.transform == null || sprite.transform.parent == null) return "-";
        return sprite.transform.parent.name;
    }

    private static bool BhGunAttached(tk2dBaseSprite sprite)
    {
        if (sprite == null || sprite.transform == null) return false;
        Transform parent = sprite.transform.parent;
        if (parent == null) return false;
        if (parent.name == "gun") return true;
        return parent.parent != null && parent.parent.name == "gun";
    }

    // ---- lifecycle: bounded sampling around the native fight ----
    private IEnumerator ObserveBeholsterPresentation(RoomHandler room)
    {
        // Same fixture-health contract as #85/#314: max 100, requested 0, no refill.
        BossFixtureProvideFixtureHealth(100f, 0f, true);
        BhStartedAt = Time.realtimeSinceStartup;
        BhProduct = BeholsterProductIdentity();
        BhRoom = (room == null ? "no-room" : room.GetRoomName() + "@" + (room.area == null ? "no-area" : room.area.basePosition.ToString()));
        BhSamples = 0;
        BhLastPhase = "";
        if (role == "A") StartCoroutine(DriveBeholsterGrenade(room));
        BhNextHeartbeat = 0f;
        BhObservedSeconds = 0;
        BhExitReason = "deadline";
        BhClientTableMissing = false;
        BhChargeTableMissing = false;
        int budget = (int)BeholsterObservationBudgetSeconds();
        BossFixtureLogBoth("BEHOLSTER-BEGIN role=" + role + " product=" + BhProduct + " room=" + BhRoom
            + " bossGuid=" + BossFixtureRegistrationIdentity.bossGuid + " targetFloor=" + BossFixtureRegistrationIdentity.targetFloor
            + " observationSeconds=" + bossObservationSecondsText(budget));
        BossFixtureLogBoth("BEHOLSTER-OBSERVER " + BeholsterRoomLog.Attach(role, BhRoom, BhSamples));
        float started = BhStartedAt;
        float limit = started + budget;
        float next = 0f;
        try
        {
            while (Time.realtimeSinceStartup < limit)
            {
                if (Time.realtimeSinceStartup >= next)
                {
                    next = Time.realtimeSinceStartup + 0.25f;
                    string phase = BeholsterPhase();
                    if (phase != BhLastPhase)
                    {
                        BhLastPhase = phase;
                        BossFixtureLogBoth("BEHOLSTER-OBSERVER " + BeholsterRoomLog.Phase(role, phase, BhRoom, BhSamples));
                    }
                    SampleBeholsterPresentation(room, phase);
                }
                if (Time.realtimeSinceStartup >= BhNextHeartbeat)
                {
                    BhNextHeartbeat = Time.realtimeSinceStartup + 5f;
                    BossFixtureLogBoth("BEHOLSTER-OBSERVER " + BeholsterRoomLog.Heartbeat((int)(Time.realtimeSinceStartup - started), BhSamples, BhLastPhase, BhRoom));
                }
                // Do not finish on replica disappearance: the shared fight controller may not
                // publish deathChain until after that removal, and it still owns the 30 s terminal
                // hold. Sampling through the registered window captures that chain and retirement;
                // the shared teardown/finalize is the one authority for the final N1..N5 values.
                yield return null;
            }
        }
        finally
        {
            // The shared teardown finalizer samples once more after the death/retirement holds,
            // then publishes the single receipt summary. Do not publish an early summary here.
            BhFinalized = false;
        }
    }

    private int BhGrenadeDrive;
    private string BhGrenadeDriveState = "unobserved";
    private IEnumerator DriveBeholsterGrenade(RoomHandler room)
    {
        // Native action coverage: the random AI does not necessarily choose the gun-32
        // tentacle in a short run. Invoke its real SingleFire, never a synthetic projectile.
        float next = Time.realtimeSinceStartup + 6f;
        while (!BossFixtureDeathChain && BhGrenadeDrive < 3)
        {
            if (Time.realtimeSinceStartup < next) { yield return null; continue; }
            AIActor boss = BossFixtureFindBoss(room);
            BeholsterTentacleController[] tentacles = boss == null ? null : boss.GetComponentsInChildren<BeholsterTentacleController>(true);
            if (tentacles != null) for (int i = 0; i < tentacles.Length; i++)
            {
                BeholsterTentacleController tentacle = tentacles[i];
                if (tentacle == null || tentacle.GunId != 32 || !tentacle.IsReady) continue;
                tentacle.SingleFire();
                BhGrenadeDrive++;
                BhGrenadeDriveState = "native SingleFire gun=32 count=" + BhGrenadeDrive;
                BossFixtureLogBoth("BEHOLSTER-GRENADE-DRIVE " + BhGrenadeDriveState);
                break;
            }
            next = Time.realtimeSinceStartup + 2f;
            yield return null;
        }
    }

    private static string bossObservationSecondsText(int value)
    {
        return value.ToString("0", CultureInfo.InvariantCulture);
    }

    private string BeholsterPhase()
    {
        if (BhHostDeathSeen || BhClientDeathSeen) return "death";
        if (BhHostRetired || BhClientRetired) return "retired";
        if (BossFixtureIntroSeen) return "intro";
        return "fight";
    }

    internal void SampleBeholsterPresentation(RoomHandler room, string phase)
    {
        BhSamples++;
        try
        {
            if (role == "A") SampleBeholsterHost(room, phase);
            else SampleBeholsterClient(room, phase);
            SampleBeholsterProjectiles();
            if (role == "A" && BossFixtureDeathChain && room != null)
            {
                string remaining = "";
                List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                if (enemies != null) for (int i = 0; i < enemies.Count; i++)
                {
                    AIActor enemy = enemies[i];
                    if (enemy == null || enemy.healthHaver == null || !enemy.healthHaver.IsAlive) continue;
                    remaining += " guid=" + enemy.EnemyGuid + " hp=" + enemy.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture)
                        + " ignoreClear=" + (enemy.IgnoreForRoomClear ? 1 : 0)
                        + " clip=" + BhClip(enemy.sprite) + " pos=" + enemy.transform.position;
                }
                if (remaining != BhRemainingEnemies && BhRemainingLogs < 8)
                {
                    BhRemainingLogs++; BhRemainingEnemies = remaining;
                    BossFixtureLogBoth("BEHOLSTER-REMAINING" + (remaining == "" ? " none" : remaining));
                }
            }
        }
        catch (Exception error) { BossFixtureLogBoth("BEHOLSTER-SAMPLE-FAILED role=" + role + " " + error.Message); }
    }

    // ---- host: body animation, six tentacles, six guns, eye/pupil, laser ----
    private void SampleBeholsterHost(RoomHandler room, string phase)
    {
        AIActor boss = BossFixtureFindBoss(room);
        if (boss == null)
        {
            if (BhHostSeen)
            {
                BhHostRetired = true;
                if (BossFixtureDeathChain)
                {
                    BhHostDeathSeen = true; BhHostDeathSnapshot = true;
                    // The actor is gone, so there are no native Beholster components left to
                    // sample. These are measured terminal counts, not a missing death reading.
                    BhHostDeathTentacles = 0; BhHostDeathGuns = 0;
                    BhHostDeathEye = 0; BhHostDeathPupil = 0;
                }
                BhHostMapRetired = BeholsterMapTotal("hostRetired");
                if (BhHostLogs < 100)
                {
                    BhHostLogs++;
                    BossFixtureLogBoth("BEHOLSTER-RETIRED-HOST phase=" + phase + " bossNull=1 map=" + BhHostMapRetired);
                }
            }
            return;
        }
        BhHostSeen = true;
        // Native may destroy the actor between 250 ms samples before its !IsAlive state is seen.
        // The shared fight/terminal controller has already observed authoritative health zero.
        // Do not infer death from an empty room; preserve this shared, sampled death edge.
        if (BossFixtureDeathChain) BhHostDeathSeen = true;
        if (boss.healthHaver != null)
        {
            float hp = boss.healthHaver.GetCurrentHealth();
            if (BhHostHpFirst < 0f) BhHostHpFirst = hp;
            BhHostHpLast = hp;
            BhHostHpMax = Mathf.Max(BhHostHpMax, boss.healthHaver.GetMaxHealth());
            if (!boss.healthHaver.IsAlive) BhHostDeathSeen = true;
        }
        BeholsterController controller = boss.GetComponent<BeholsterController>();
        tk2dBaseSprite body = boss.sprite;
        BhHostBodyClip = BhClip(body);
        bool laserActive = controller != null && controller.LaserActive;
        bool firingLaser = controller != null && controller.FiringLaser;
        BasicBeamController beam = controller == null ? null : controller.LaserBeam;
        if (laserActive) BhHostLaserStartSeen = true;
        if (!BhHostLaserWas && laserActive) BhHostLaserEdges++;
        if (BhHostLaserWas && !laserActive)
        {
            BhHostLaserStopSeen = true;
            BhHostLaserEdges++;
        }
        BhHostLaserWas = laserActive;
        if (beam != null) BhHostBeamSeen = true;

        BeholsterTentacleController[] tentacles = boss.GetComponentsInChildren<BeholsterTentacleController>(true);
        int tentacleCount = tentacles == null ? 0 : tentacles.Length;
        int guns = 0, gunsVisible = 0, gunsAttached = 0;
        string tentacleText = "";
        for (int i = 0; i < tentacleCount && i < 6; i++)
        {
            BeholsterTentacleController tentacle = tentacles[i];
            if (tentacle == null) continue;
            tk2dBaseSprite tentacleBody = tentacle.sprite;
            Gun gun = tentacle.Gun;
            if (gun == null) gun = tentacle.GetComponentInChildren<Gun>(true);
            tk2dBaseSprite gunSprite = gun == null ? null : gun.sprite;
            if (gunSprite != null)
            {
                guns++;
                if (BhOn(gunSprite) == "1") gunsVisible++;
                if (BhGunAttached(gunSprite)) gunsAttached++;
            }
            tentacleText += " tent" + i
                + "(body=" + BhId(tentacleBody)
                + " on=" + BhOn(tentacleBody)
                + " clip=" + BhClip(tentacleBody)
                + " gunId=" + (tentacle == null ? "-" : tentacle.GunId.ToString(CultureInfo.InvariantCulture))
                + " gun=" + BhId(gunSprite)
                + " gunOn=" + BhOn(gunSprite)
                + " parent=" + BhParent(gunSprite) + ")";
        }
        if (BhHostTentaclesFirst < 0) BhHostTentaclesFirst = tentacleCount;
        BhHostTentaclesMax = Mathf.Max(BhHostTentaclesMax, tentacleCount);
        BhHostGunsMax = Mathf.Max(BhHostGunsMax, guns);
        BhHostGunsVisibleMax = Mathf.Max(BhHostGunsVisibleMax, gunsVisible);
        BhHostGunsAttachedMax = Mathf.Max(BhHostGunsAttachedMax, gunsAttached);

        tk2dSprite eye = controller == null ? null : controller.eyeSprite;
        tk2dSprite pupil = controller == null ? null : controller.pupilSprite;
        BhHostEyeClip = BhClip(eye);
        int eyeVisible = BhOn(eye) == "1" ? 1 : 0;
        int pupilVisible = BhOn(pupil) == "1" ? 1 : 0;
        if (eyeVisible > BhHostEyeVisible) BhHostEyeVisible = eyeVisible;
        if (pupilVisible > BhHostPupilVisible) BhHostPupilVisible = pupilVisible;

        string mapText;
        int mapParts = BeholsterMapParts("host", boss, false, out mapText);
        string line = "BEHOLSTER-HOST phase=" + phase
            + " body=" + BhId(body) + " bodyOn=" + BhOn(body) + " bodyClip=" + BhHostBodyClip
            + " tentacles=" + tentacleCount + " guns=" + guns + " gunsOn=" + gunsVisible + " gunsAttached=" + gunsAttached
            + " eye=" + BhId(eye) + " eyeOn=" + eyeVisible + " eyeClip=" + BhHostEyeClip
            + " pupil=" + BhId(pupil) + " pupilOn=" + pupilVisible
            + " laserActive=" + (laserActive ? "1" : "0") + " firing=" + (firingLaser ? "1" : "0")
            + " beam=" + (beam == null ? "0" : "1") + " hp=" + BhHostHpLast.ToString("0.0", CultureInfo.InvariantCulture)
            + " mapParts=" + mapParts + mapText + tentacleText;
        if (line != BhLastHostLine && BhHostLogs < 80)
        {
            BhLastHostLine = line;
            BhHostLogs++;
            BossFixtureLogBoth(line);
        }
        if (BhHostDeathSeen)
        {
            BhHostDeathSnapshot = true;
            if (BhHostDeathTentacles < 0) BhHostDeathTentacles = tentacleCount;
            if (BhHostDeathGuns < 0) BhHostDeathGuns = guns;
            if (BhHostDeathEye < 0) BhHostDeathEye = eyeVisible;
            if (BhHostDeathPupil < 0) BhHostDeathPupil = pupilVisible;
            if (BhHostLogs < 100)
            {
                BhHostLogs++;
                BossFixtureLogBoth("BEHOLSTER-DEATH-HOST phase=" + phase + " alive=0 hp="
                    + BhHostHpLast.ToString("0.0", CultureInfo.InvariantCulture) + " tentacles=" + tentacleCount
                    + " guns=" + guns + " gunsOn=" + gunsVisible + " eyeOn=" + eyeVisible
                    + " pupilOn=" + pupilVisible + " beam=" + (beam == null ? "0" : "1") + " mapParts=" + mapParts);
            }
        }
    }

    // ---- client: body frame, 0xAD child map, six synthetic guns, 0xB2 charge views ----
    private void SampleBeholsterClient(RoomHandler room, string phase)
    {
        AIActor replica = BossFixtureFindReplicaBoss();
        if (replica == null)
        {
            if (BhClientSeen)
            {
                BhClientRetired = true;
                // The replica is destroyed as part of the authoritative death terminal. With only
                // `healthHaver.IsAlive` sampled while it exists, the client N4 could never become 1.
                if (BossFixtureDeathChain)
                {
                    BhClientDeathSeen = true; BhClientDeathSnapshot = true;
                    // Replica removal is the authoritative terminal. At this point there is no
                    // actor to own mapped parts; the product has no retained Beholster death view.
                    BhClientDeathParts = 0; BhClientDeathVisible = 0; BhClientDeathMapParts = 0;
                }
                BhClientMapRetired = BeholsterMapTotal("clientRetired");
                if (BhClientLogs < 100)
                {
                    BhClientLogs++;
                    BossFixtureLogBoth("BEHOLSTER-RETIRED-CLIENT phase=" + phase + " replicaNull=1 map=" + BhClientMapRetired);
                }
            }
            return;
        }
        BhClientSeen = true;
        if (BossFixtureDeathChain) BhClientDeathSeen = true;
        BeholsterController controller = replica.GetComponent<BeholsterController>();
        tk2dBaseSprite body = replica.sprite;
        BhClientBodyClip = BhClip(body);
        tk2dSprite eye = controller == null ? null : controller.eyeSprite;
        BhClientEyeClip = BhClip(eye);
        if (replica.healthHaver != null && !replica.healthHaver.IsAlive) BhClientDeathSeen = true;

        string mapText;
        int parts = BeholsterMapParts("client", replica, true, out mapText);
        int bodyPaths = 0, gunPaths = 0, visible = 0, attached = 0;
        // Count the map's canonical paths separately so a partial packet cannot look like six.
        BeholsterMapPaths(replica, out bodyPaths, out gunPaths, out visible, out attached);
        if (BhClientPartsFirst < 0) BhClientPartsFirst = parts;
        BhClientPartsMax = Mathf.Max(BhClientPartsMax, parts);
        BhClientBodyPathsMax = Mathf.Max(BhClientBodyPathsMax, bodyPaths);
        BhClientGunPathsMax = Mathf.Max(BhClientGunPathsMax, gunPaths);
        BhClientVisibleMax = Mathf.Max(BhClientVisibleMax, visible);
        BhClientTentaclesMax = Mathf.Max(BhClientTentaclesMax, bodyPaths);
        BhClientGunsAttachedMax = Mathf.Max(BhClientGunsAttachedMax, attached);
        int clientGuns = BeholsterClientGunCount();
        BhClientGunsMax = Mathf.Max(BhClientGunsMax, clientGuns);

        int chargeViews = 0;
        int chargeParts = BeholsterChargeParts(replica, out chargeViews);
        BhClientChargeViewsMax = Mathf.Max(BhClientChargeViewsMax, chargeViews);
        BhClientChargePartsMax = Mathf.Max(BhClientChargePartsMax, chargeParts);
        if (chargeParts > 0)
        {
            BhClientChargeStartSeen = true;
            BhClientChargeVisibleMax = Mathf.Max(BhClientChargeVisibleMax, chargeParts);
        }
        else if (BhClientChargeWas)
        {
            BhClientChargeStopSeen = true;
        }
        if (!BhClientChargeWas && chargeParts > 0) BhClientChargeEdges++;
        if (BhClientChargeWas && chargeParts == 0) BhClientChargeEdges++;
        BhClientChargeWas = chargeParts > 0;
        if (BhClientDeathSeen)
        {
            // parts counts sprites already drawn; a hidden eye/pupil is still a mapped part.
            // Keep both counters, and keep the latest post-death sample so the snapshot shows
            // the actual death teardown (often zero), not the last living pose.
            BhClientDeathSnapshot = true;
            BhClientDeathMapParts = parts;
            BhClientDeathParts = visible;
            BhClientDeathVisible = visible;
        }

        string line = "BEHOLSTER-CLIENT phase=" + phase
            + " body=" + BhId(body) + " bodyOn=" + BhOn(body) + " bodyClip=" + BhClientBodyClip
            + " parts=" + parts + " bodyPaths=" + bodyPaths + " gunPaths=" + gunPaths
            + " clientTentacles=" + bodyPaths + " visible=" + visible + " attached=" + attached
            + " clientGuns=" + clientGuns
            + " chargeViews=" + chargeViews + " chargeParts=" + chargeParts
            + " eye=" + BhId(eye) + " eyeClip=" + BhClientEyeClip
            + " map=" + mapText;
        if (line != BhLastClientLine && BhClientLogs < 80)
        {
            BhLastClientLine = line;
            BhClientLogs++;
            BossFixtureLogBoth(line);
        }
        if (BhClientDeathSeen)
        {
            if (BhClientLogs < 100)
            {
                BhClientLogs++;
                BossFixtureLogBoth("BEHOLSTER-DEATH-CLIENT phase=" + phase + " replicaAlive=0 parts=" + parts
                    + " visible=" + visible + " clientGuns=" + clientGuns
                    + " chargeViews=" + chargeViews + " chargeParts=" + chargeParts);
            }
        }
    }

    private int BeholsterMapParts(string label, AIActor actor, bool client, out string text)
    {
        text = "";
        IDictionary map = Field<IDictionary>("bossChildren");
        if (map == null)
        {
            if (client) BhClientTableMissing = true;
            return 0;
        }
        if (actor == null) return 0;
        foreach (DictionaryEntry entry in map)
        {
            object children = entry.Value;
            if (children == null) continue;
            if (!object.ReferenceEquals(BossFixtureMemberValue(children, "actor"), actor)) continue;
            IDictionary parts = BossFixtureMemberValue(children, "parts") as IDictionary;
            if (parts == null) return 0;
            int count = 0;
            foreach (DictionaryEntry partEntry in parts)
            {
                object part = partEntry.Value;
                if (part == null) continue;
                count++;
                string path = BossFixtureMemberValue(part, "path") as string;
                tk2dBaseSprite source = BossFixtureMemberValue(part, "source") as tk2dBaseSprite;
                tk2dSprite sprite = BossFixtureMemberValue(part, "sprite") as tk2dSprite;
                tk2dBaseSprite shown = client ? (tk2dBaseSprite)sprite : source;
                text += " " + (path == null ? "?" : path)
                    + "(src=" + BhId(source) + " syn=" + BhId(sprite)
                    + " on=" + BhOn(shown) + " parent=" + BhParent(shown) + ")";
                if (text.Length > 700) break;
            }
            return count;
        }
        return 0;
    }

    private void BeholsterMapPaths(AIActor actor, out int bodyPaths, out int gunPaths, out int visible, out int attached)
    {
        bodyPaths = 0; gunPaths = 0; visible = 0; attached = 0;
        IDictionary map = Field<IDictionary>("bossChildren");
        if (map == null || actor == null) return;
        foreach (DictionaryEntry entry in map)
        {
            object children = entry.Value;
            if (children == null) continue;
            if (!object.ReferenceEquals(BossFixtureMemberValue(children, "actor"), actor)) continue;
            IDictionary parts = BossFixtureMemberValue(children, "parts") as IDictionary;
            if (parts == null) return;
            foreach (DictionaryEntry partEntry in parts)
            {
                object part = partEntry.Value;
                if (part == null) continue;
                tk2dSprite sprite = BossFixtureMemberValue(part, "sprite") as tk2dSprite;
                if (BhOn(sprite) == "1") visible++;
                if (BhGunAttached(sprite)) attached++;
                string path = BossFixtureMemberValue(part, "path") as string;
                if (path == null) continue;
                string[] segments = path.Split('/');
                if (segments.Length < 4 || segments[1] != "tentacle") continue;
                int index;
                if (!int.TryParse(segments[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out index)) continue;
                if (segments[3] == "body") bodyPaths++;
                else if (segments[3] == "gun") gunPaths++;
            }
            return;
        }
    }

    private string BeholsterMapTotal(string label)
    {
        IDictionary map = Field<IDictionary>("bossChildren");
        if (map == null) return label + " map=0";
        int total = 0;
        foreach (DictionaryEntry entry in map)
        {
            object children = entry.Value;
            if (children == null) continue;
            IDictionary parts = BossFixtureMemberValue(children, "parts") as IDictionary;
            if (parts != null) total += parts.Count;
        }
        return label + " map=" + total;
    }

    private int BeholsterClientGunCount()
    {
        IDictionary guns = Field<IDictionary>("beholsterClientGuns");
        if (guns == null) return 0;
        int count = 0;
        foreach (DictionaryEntry entry in guns)
        {
            IList list = entry.Value as IList;
            if (list == null) continue;
            for (int i = 0; i < list.Count; i++)
                if (list[i] is tk2dSprite && list[i] != null) count++;
        }
        return count;
    }

    private int BeholsterChargeParts(AIActor actor, out int views)
    {
        views = 0;
        IDictionary chargeViews = Field<IDictionary>("chargeViews");
        if (chargeViews == null)
        {
            BhChargeTableMissing = true;
            return 0;
        }
        if (actor == null) return 0;
        int parts = 0;
        foreach (DictionaryEntry entry in chargeViews)
        {
            object view = entry.Value;
            if (view == null) continue;
            if (!object.ReferenceEquals(BossFixtureMemberValue(view, "actor"), actor)) continue;
            views++;
            IDictionary sprites = BossFixtureMemberValue(view, "sprites") as IDictionary;
            if (sprites == null) continue;
            foreach (DictionaryEntry spriteEntry in sprites)
                if (spriteEntry.Value is tk2dSprite && spriteEntry.Value != null) parts++;
        }
        return parts;
    }

    private void SummarizeBeholsterObservation(int observedSeconds, string exitReason)
    {
        BhObservedSeconds = observedSeconds;
        BhExitReason = exitReason;
        BeholsterObservationSummaryValues values = new BeholsterObservationSummaryValues();
        values.Implemented = true;
        values.Complete = true;
        values.IntroPhasePresent = BossFixtureIntroSeen;
        values.IntroSeen = BossFixtureIntroSeen ? 1 : 0;
        values.IntroStartFrame = BossFixtureIntroStartFrame;
        values.IntroEndFrame = BossFixtureIntroEndFrame;
        values.ClientPhases = BossFixtureClientPhases.Count;
        values.ClientIntroSprites = BossFixtureClientIntroSprites.Count;
        values.HostBodyClip = BhHostBodyClip;
        values.ClientBodyClip = BhClientBodyClip;
        values.HostEyeClip = BhHostEyeClip;
        values.ClientEyeClip = BhClientEyeClip;
        values.HostEyeSeen = BhHostEyeVisible;
        values.HostPupilSeen = BhHostPupilVisible;
        values.CombatPhasePresent = BhHostSeen || BhClientSeen;
        values.HostTentaclesFirst = BhHostTentaclesFirst;
        values.HostTentaclesMax = BhHostTentaclesMax;
        values.HostGunsMax = BhHostGunsMax;
        values.HostGunsVisibleMax = BhHostGunsVisibleMax;
        values.HostGunsAttachedMax = BhHostGunsAttachedMax;
        values.ClientPartsFirst = BhClientPartsFirst;
        values.ClientPartsMax = BhClientPartsMax;
        values.ClientTentaclesMax = BhClientTentaclesMax;
        values.ClientBodyPathsMax = BhClientBodyPathsMax;
        values.ClientGunPathsMax = BhClientGunPathsMax;
        values.ClientGunsAttachedMax = BhClientGunsAttachedMax;
        values.ClientGunsMax = BhClientGunsMax;
        values.ClientVisibleMax = BhClientVisibleMax;
        values.TransitionPhasePresent = BhHostLaserStartSeen || BhHostLaserStopSeen || BhHostBeamSeen
            || BhClientChargeStartSeen || BhClientChargeStopSeen || BhClientChargeViewsMax > 0;
        values.HostLaserStart = BhHostLaserStartSeen ? 1 : 0;
        values.HostLaserStop = BhHostLaserStopSeen ? 1 : 0;
        values.HostBeam = BhHostBeamSeen ? 1 : 0;
        values.HostLaserEdges = BhHostLaserEdges;
        values.ClientChargeStart = BhClientChargeStartSeen ? 1 : 0;
        values.ClientChargeStop = BhClientChargeStopSeen ? 1 : 0;
        values.ClientChargeEdges = BhClientChargeEdges;
        values.ClientChargeViewsMax = BhClientChargeViewsMax;
        values.ClientChargePartsMax = BhClientChargePartsMax;
        values.ClientChargeVisibleMax = BhClientChargeVisibleMax;
        values.DeathPhasePresent = BhHostDeathSnapshot || BhClientDeathSnapshot;
        values.HostDeath = BhHostDeathSeen ? 1 : 0;
        values.ClientDeath = BhClientDeathSeen ? 1 : 0;
        values.HostTentaclesAtDeath = BhHostDeathTentacles;
        values.HostGunsAtDeath = BhHostDeathGuns;
        values.HostEyeAtDeath = BhHostDeathEye;
        values.HostPupilAtDeath = BhHostDeathPupil;
        values.ClientPartsAtDeath = BhClientDeathParts;
        values.ClientVisibleAtDeath = BhClientDeathVisible;
        values.ClientMapPartsAtDeath = BhClientDeathMapParts;
        values.ExitPhasePresent = BhHostRetired || BhClientRetired;
        values.HostRetired = BhHostRetired ? 1 : 0;
        values.ClientRetired = BhClientRetired ? 1 : 0;
        values.BarVisible = BossFixtureBarVisible() ? 1 : 0;
        values.HostMapRetired = BhHostMapRetired;
        values.ClientMapRetired = BhClientMapRetired;
        values.Samples = BhSamples;
        string[] summary = BeholsterObservationSummary.Build(values);
        if (BhClientTableMissing && (BhHostSeen || BhClientSeen)) summary[1] = "PENDING(#316) client bossChildren accessor unavailable";
        if (BhChargeTableMissing && (BhHostLaserStartSeen || BhHostLaserStopSeen || BhHostBeamSeen)) summary[2] = "PENDING(#316) client chargeViews accessor unavailable";
        BeholsterObservation.N1 = summary[0];
        BeholsterObservation.N2 = summary[1];
        BeholsterObservation.N3 = summary[2];
        BeholsterObservation.N4 = summary[3];
        BeholsterObservation.N5 = summary[4];
        BeholsterObservation.notes2 = BhProjectileState + BhTraceSummary(this) + BhAudioSummary(this) + " grenadeDrive=" + BhGrenadeDriveState + " remaining=" + BhRemainingEnemies;
        int budget = (int)BeholsterObservationBudgetSeconds();
        int windowFull = BeholsterRoomLog.WindowFull(observedSeconds, exitReason, budget);
        BeholsterObservation.status = "INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)";
        BeholsterObservation.notes = "product=" + BhProduct + " role=" + role + " room=" + BhRoom
            + " hpFirst=" + BhHostHpFirst.ToString("0.0", CultureInfo.InvariantCulture)
            + " hpLast=" + BhHostHpLast.ToString("0.0", CultureInfo.InvariantCulture)
            + " hpMax=" + BhHostHpMax.ToString("0.0", CultureInfo.InvariantCulture)
            + " hostTentacles=" + BhHostTentaclesMax + " hostGuns=" + BhHostGunsMax
            + " clientTentacles=" + BhClientTentaclesMax + " clientGuns=" + BhClientGunsMax
            + " samples=" + BhSamples + " observedSeconds=" + observedSeconds
            + " exitReason=" + exitReason + " windowFull=" + windowFull;
        BossFixtureLogBoth("BEHOLSTER-RESULT " + BeholsterObservation.notes);
        BossFixtureLogBoth("BEHOLSTER-N1 " + BeholsterObservation.N1);
        BossFixtureLogBoth("BEHOLSTER-N2 " + BeholsterObservation.N2);
        BossFixtureLogBoth("BEHOLSTER-N3 " + BeholsterObservation.N3);
        BossFixtureLogBoth("BEHOLSTER-N4 " + BeholsterObservation.N4);
        BossFixtureLogBoth("BEHOLSTER-N5 " + BeholsterObservation.N5);
        BossFixtureLogBoth("BEHOLSTER-PROJECTILES " + BhProjectileState + BhTraceSummary(this) + BhAudioSummary(this));
        BossFixtureLogBoth("BEHOLSTER-SUMMARY " + BeholsterRoomLog.Summary(BhSamples, observedSeconds, exitReason, budget, BhRoom));
        BossFixtureLogBoth("BEHOLSTER-OBSERVER " + BeholsterRoomLog.Exit(observedSeconds, exitReason, BhSamples, BhRoom));
    }
}

internal static class BeholsterRoomLog
{
    internal static string Attach(string role, string room, int samples)
    {
        return "attach role=" + role + " room=" + room + " samples=" + samples;
    }

    internal static string Phase(string role, string phase, string room, int samples)
    {
        return "phase role=" + role + " phase=" + phase + " room=" + room + " samples=" + samples;
    }

    internal static string Heartbeat(int observedSeconds, int samples, string phase, string room)
    {
        return "alive observedSeconds=" + observedSeconds + " samples=" + samples + " phase=" + phase + " room=" + room;
    }

    internal static string Summary(int samples, int observedSeconds, string exitReason, int budgetSeconds, string room)
    {
        return "samples=" + samples + " observedSeconds=" + observedSeconds
            + " exitReason=" + exitReason + " windowFull=" + WindowFull(observedSeconds, exitReason, budgetSeconds)
            + " room=" + room;
    }

    internal static int WindowFull(int observedSeconds, string exitReason, int budgetSeconds)
    {
        return observedSeconds >= budgetSeconds && exitReason == "deadline" ? 1 : 0;
    }

    internal static string Exit(int observedSeconds, string exitReason, int samples, string room)
    {
        return "exit observedSeconds=" + observedSeconds + " exitReason=" + exitReason
            + " samples=" + samples + " room=" + room;
    }
}

// BEGIN BEHOLSTER OBSERVATION SUMMARY CONTRACT
internal sealed class BeholsterObservationSummaryValues
{
    public bool Implemented = true;
    public bool Complete = true;
    public bool IntroPhasePresent;
    public int IntroSeen;
    public int IntroStartFrame;
    public int IntroEndFrame;
    public int ClientPhases;
    public int ClientIntroSprites;
    public string HostBodyClip = "-";
    public string ClientBodyClip = "-";
    public string HostEyeClip = "-";
    public string ClientEyeClip = "-";
    public int HostEyeSeen;
    public int HostPupilSeen;
    public bool CombatPhasePresent;
    public int HostTentaclesFirst = -1;
    public int HostTentaclesMax;
    public int HostGunsMax;
    public int HostGunsVisibleMax;
    public int HostGunsAttachedMax;
    public int ClientPartsFirst = -1;
    public int ClientPartsMax;
    public int ClientTentaclesMax;
    public int ClientBodyPathsMax;
    public int ClientGunPathsMax;
    public int ClientGunsAttachedMax;
    public int ClientGunsMax;
    public int ClientVisibleMax;
    public bool TransitionPhasePresent;
    public int HostLaserStart;
    public int HostLaserStop;
    public int HostBeam;
    public int HostLaserEdges;
    public int ClientChargeStart;
    public int ClientChargeStop;
    public int ClientChargeEdges;
    public int ClientChargeViewsMax;
    public int ClientChargePartsMax;
    public int ClientChargeVisibleMax;
    public bool DeathPhasePresent;
    public int HostDeath;
    public int ClientDeath;
    public int HostTentaclesAtDeath = -1;
    public int HostGunsAtDeath = -1;
    public int HostEyeAtDeath = -1;
    public int HostPupilAtDeath = -1;
    public int ClientPartsAtDeath = -1;
    public int ClientVisibleAtDeath = -1;
    public int ClientMapPartsAtDeath = -1;
    public bool ExitPhasePresent;
    public int HostRetired;
    public int ClientRetired;
    public int BarVisible;
    public string HostMapRetired = "-";
    public string ClientMapRetired = "-";
    public int Samples;
}

internal static class BeholsterObservationSummary
{
    internal static string[] Build(BeholsterObservationSummaryValues values)
    {
        if (values == null) throw new InvalidOperationException("missing observation values");
        if (!values.Implemented) throw new InvalidOperationException("unobserved(not-implemented) is forbidden");
        if (!values.Complete) throw new InvalidOperationException("missing observation fields");
        string[] result = new string[5];
        result[0] = values.IntroPhasePresent ? BuildN1(values) : "unobserved(phase-absent:N1)";
        result[1] = values.CombatPhasePresent ? BuildN2(values) : "unobserved(phase-absent:N2)";
        result[2] = values.TransitionPhasePresent ? BuildN3(values) : "unobserved(phase-absent:N3)";
        result[3] = values.DeathPhasePresent ? BuildN4(values) : "unobserved(phase-absent:N4)";
        result[4] = values.ExitPhasePresent ? BuildN5(values) : "unobserved(phase-absent:N5)";
        return result;
    }

    private static string BuildN1(BeholsterObservationSummaryValues v)
    {
        return "intro seen=" + v.IntroSeen + " start=" + v.IntroStartFrame + " end=" + v.IntroEndFrame
            + " clientPhases=" + v.ClientPhases + " clientIntroSprites=" + v.ClientIntroSprites
            + " hostBodyClip=" + Text(v.HostBodyClip, "N1.hostBodyClip")
            + " clientBodyClip=" + Text(v.ClientBodyClip, "N1.clientBodyClip")
            + " hostEyeClip=" + Text(v.HostEyeClip, "N1.hostEyeClip")
            + " clientEyeClip=" + Text(v.ClientEyeClip, "N1.clientEyeClip")
            + " hostEyeSeen=" + v.HostEyeSeen + " hostPupilSeen=" + v.HostPupilSeen;
    }

    private static string BuildN2(BeholsterObservationSummaryValues v)
    {
        return "hostTentacles first=" + v.HostTentaclesFirst + " max=" + v.HostTentaclesMax
            + " hostGuns=" + v.HostGunsMax + " hostGunsVisible=" + v.HostGunsVisibleMax
            + " hostGunsAttached=" + v.HostGunsAttachedMax
            + " clientParts first=" + v.ClientPartsFirst + " max=" + v.ClientPartsMax
            + " clientTentacles=" + v.ClientTentaclesMax + " clientBodyPaths=" + v.ClientBodyPathsMax
            + " clientGunPaths=" + v.ClientGunPathsMax + " clientGunsAttached=" + v.ClientGunsAttachedMax
            + " clientGuns=" + v.ClientGunsMax + " clientVisible=" + v.ClientVisibleMax;
    }

    private static string BuildN3(BeholsterObservationSummaryValues v)
    {
        return "hostLaserStart=" + v.HostLaserStart + " hostLaserStop=" + v.HostLaserStop
            + " hostBeam=" + v.HostBeam + " hostLaserEdges=" + v.HostLaserEdges
            + " clientChargeStart=" + v.ClientChargeStart + " clientChargeStop=" + v.ClientChargeStop
            + " clientChargeEdges=" + v.ClientChargeEdges + " clientChargeViews=" + v.ClientChargeViewsMax
            + " clientChargeParts=" + v.ClientChargePartsMax + " clientChargeVisible=" + v.ClientChargeVisibleMax;
    }

    private static string BuildN4(BeholsterObservationSummaryValues v)
    {
        return "hostDeath=" + v.HostDeath + " hostTentaclesAtDeath=" + v.HostTentaclesAtDeath
            + " hostGunsAtDeath=" + v.HostGunsAtDeath + " hostEyeAtDeath=" + v.HostEyeAtDeath
            + " hostPupilAtDeath=" + v.HostPupilAtDeath + " clientDeath=" + v.ClientDeath
            + " clientDrawnAtDeath=" + v.ClientPartsAtDeath + " clientMapPartsAtDeath=" + v.ClientMapPartsAtDeath
            + " clientVisibleAtDeath=" + v.ClientVisibleAtDeath;
    }

    private static string BuildN5(BeholsterObservationSummaryValues v)
    {
        return "hostRetired=" + v.HostRetired + " clientRetired=" + v.ClientRetired
            + " barVisible=" + v.BarVisible + " hostMapRetired=" + Text(v.HostMapRetired, "N5.hostMapRetired")
            + " clientMapRetired=" + Text(v.ClientMapRetired, "N5.clientMapRetired")
            + " samples=" + v.Samples;
    }

    private static string Text(string value, string field)
    {
        if (string.IsNullOrEmpty(value)) throw new InvalidOperationException("missing observation field: " + field);
        return value;
    }
}
// END BEHOLSTER OBSERVATION SUMMARY CONTRACT
// #82: read-only, bounded observation of the exact 0x30 lifecycle for Beholster guns.
// Terminal counts alone cannot distinguish never-created from already-destroyed bullets.
public sealed partial class RealPlayProbe
{
    private sealed class BhProjectileTrace
    {
        public int received, createCalls, created, failed, removed;
        public string failure = "-";
        public string createdName = "-";
        public string createdAt = "-";
        public string createdPosition = "-";
        public string removedPosition = "-";
        public string failureDetail = "-";
        public string lastFailureDetail = "-";
        public string last = "-";
    }

    private readonly Dictionary<ushort, BhProjectileTrace> BhProjectileTraces = new Dictionary<ushort, BhProjectileTrace>();
    private readonly Dictionary<uint, int> BhProjectileIds = new Dictionary<uint, int>();
    private static readonly ushort[] BhProjectileGunIds = { 32, 90, 129 };
            private FieldInfo BhTraceStateId, BhTraceStateOwner, BhTraceStateKind, BhTraceStateTemplate, BhTraceStateProjectile;
            private FieldInfo BhTraceStateTerminalEffects, BhTraceStateTerminalCollision;
    private readonly HashSet<uint> BhGrenadeCaptureIds = new HashSet<uint>();
    private readonly HashSet<uint> BhGrenadeReceiptIds = new HashSet<uint>();
    private readonly List<string> BhAudioEvents = new List<string>();
    private readonly List<string> BhAudioPlaybackEvents = new List<string>();
    private static readonly string[] BhAudioNames = {
        "Play_ENM_beholster_charging_01", "Play_ENM_deathray_charge_01", "Play_ENM_deathray_shot_01",
        "Stop_ENM_deathray_loop_01", "Play_ENM_death", "Play_MUS_Boss_Theme_Beholster"
    };
    private static bool BhAudioRelevant(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        for (int i = 0; i < BhAudioNames.Length; i++) if (name == BhAudioNames[i]) return true;
        return false;
    }
    private static string BhAudioSummary(RealPlayProbe probe)
    {
        return " nativeAudio=[" + string.Join(";", probe.BhAudioEvents.ToArray())
            + "] playbackAudio=[" + string.Join(";", probe.BhAudioPlaybackEvents.ToArray()) + "]";
    }

    public static void BhAudioObserved(object origin, string eventName, UnityEngine.Object source, int site, uint playingId, object owner, object emitterOwner)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !BhAudioRelevant(eventName)) return;
        string row = BhAudioBinding(probe, eventName, source, site, owner, emitterOwner);
        probe.BossFixtureLogBoth("BEHOLSTER-AUDIO-CAPTURE " + row + " playingId=" + playingId
            + " originPlugin=" + (probe.BossFixtureMemberValue(origin, "plugin") != null)
            + " originFloor=" + probe.BossFixtureMemberValue(origin, "floor")
            + " hostFloor=" + probe.Field<int>("hostFloorCounter")
            + " originLease=" + probe.BossFixtureMemberValue(origin, "lease")
            + " currentLease=" + probe.Field<object>("authoredAudioCaptureLease"));
    }

    private static string BhAudioBinding(RealPlayProbe probe, string eventName, UnityEngine.Object source, int site, object owner, object emitterOwner)
    {
        string ownerState = probe.BossFixtureMemberValue(owner, "state") == null ? "none" : "bound";
        string ownerLease = probe.BossFixtureMemberValue(owner, "lease") == null ? "none" : "bound";
        string emitterLease = probe.BossFixtureMemberValue(emitterOwner, "lease") == null ? "none" : "bound";
        bool ownerCurrent = ownerState == "none" || (bool)probe.Call("AuthoredAudioEnemyOwnerCurrent", owner, source, site);
        return eventName + " site=" + site + " owner=" + ownerState + " ownerLease=" + ownerLease
            + " emitterLease=" + emitterLease + " ownerCurrent=" + ownerCurrent
            + " source=" + (source == null ? "-" : source.GetType().Name);
    }

    public static void BhAudioDelivery(object observation)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !BhAudioRelevant((string)probe.BossFixtureMemberValue(observation, "eventName"))) return;
        probe.BossFixtureLogBoth("BEHOLSTER-AUDIO-DELIVERY " + BhAudioBinding(probe,
            (string)probe.BossFixtureMemberValue(observation, "eventName"), (UnityEngine.Object)probe.BossFixtureMemberValue(observation, "source"),
            (int)probe.BossFixtureMemberValue(observation, "site"), probe.BossFixtureMemberValue(observation, "owner"), probe.BossFixtureMemberValue(observation, "emitterOwner"))
            + " positionKnown=" + probe.BossFixtureMemberValue(observation, "positionKnown"));
    }

    public static void BhAudioDelivered(object observation, bool __result)
    {
        RealPlayProbe probe = instance;
        if (probe != null && BhAudioRelevant((string)probe.BossFixtureMemberValue(observation, "eventName")))
            probe.BossFixtureLogBoth("BEHOLSTER-AUDIO-DELIVERY-RESULT " + probe.BossFixtureMemberValue(observation, "eventName") + " " + __result);
    }

    public static void BhAudioPostEntry(string eventName, GameObject emitter, UnityEngine.Object source, int site)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !BhAudioRelevant(eventName)) return;
        EtgMultiplayerPlugin plugin = EtgMultiplayerPlugin.Instance;
        probe.BossFixtureLogBoth("BEHOLSTER-AUDIO-ENTRY " + eventName + " site=" + site
            + " plugin=" + (plugin != null) + " hosting=" + (plugin != null && probe.Field<bool>("hosting"))
            + " session=" + (plugin != null && probe.Field<bool>("sessionStarted")) + " ready=" + probe.Field<bool>("authoredAudioCaptureReady")
            + " hostFloor=" + (plugin == null ? -1 : probe.Field<int>("hostFloorCounter"))
            + " source=" + (source == null ? "-" : source.GetType().Name)
            + " owner=" + (source as AIActor == null ? "-" : ((AIActor)source).EnemyGuid));
    }

    public static void BhAudioPosted(string __0, GameObject __1, uint __result)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !BhAudioRelevant(__0)) return;
        string row = __0 + " playingId=" + __result + " emitter=" + (__1 == null ? "-" : __1.name);
        if (probe.BhAudioEvents.Count < 96) probe.BhAudioEvents.Add(row);
        probe.BossFixtureLogBoth("BEHOLSTER-AUDIO " + row);
    }

    public static void BhAudioPlaybackPosted(string eventName, GameObject target, bool __result)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !BhAudioRelevant(eventName)) return;
        string row = eventName + " attempted=" + __result + " emitter=" + (target == null ? "-" : target.name);
        if (probe.BhAudioPlaybackEvents.Count < 96) probe.BhAudioPlaybackEvents.Add(row);
        probe.BossFixtureLogBoth("BEHOLSTER-AUDIO-PLAYBACK " + row);
    }


    [ThreadStatic] private static uint BhVfxProjectileId;
    [ThreadStatic] private static string BhVfxContext;
    // SpawnVFX is a global service. A long-lived "current grenade id" would attribute every
    // unrelated bullet's effect to the last grenade observed, which is not causation. Only a
    // call made inside this trace's own synchronous bracket may be attributed; depth survives
    // nesting so a nested native spawn cannot be stolen by an outer bracket.
    [ThreadStatic] private static int BhVfxScopeDepth;
    [ThreadStatic] private static uint BhVfxQueuedId;
    [ThreadStatic] private static string BhVfxQueuedContext;

    private static void BhVfxEnter(uint id, string context)
    {
        if (BhVfxScopeDepth == 0) { BhVfxProjectileId = id; BhVfxContext = context; }
        else { BhVfxQueuedId = id; BhVfxQueuedContext = context; }
        BhVfxScopeDepth++;
    }

    private static void BhVfxExit()
    {
        if (BhVfxScopeDepth <= 0) return;
        BhVfxScopeDepth--;
        if (BhVfxScopeDepth == 0) { BhVfxProjectileId = 0; BhVfxContext = null; }
        else if (BhVfxQueuedId != 0) { BhVfxProjectileId = BhVfxQueuedId; BhVfxContext = BhVfxQueuedContext; BhVfxQueuedId = 0; }
    }
    private readonly HashSet<string> BhVfxRows = new HashSet<string>();

    private static void BhVfxNote(RealPlayProbe probe, string text)
    {
        if (probe != null && probe.BhVfxRows.Add(text)) probe.BossFixtureLogBoth("BEHOLSTER-VFX " + text);
    }

    public static void BhVfxSpawnObserved(GameObject prefab, GameObject __result)
    {
        RealPlayProbe probe = instance;
        if (probe == null || BhVfxProjectileId == 0) return;
        int gun;
        if (!probe.BhProjectileIds.TryGetValue(BhVfxProjectileId, out gun)
            || Array.IndexOf(BhProjectileGunIds, (ushort)gun) < 0) return;
        BhVfxNote(probe, "id=" + BhVfxProjectileId + " role=" + probe.role + " context=" + BhVfxContext
            + " prefab=" + (prefab == null ? "null" : prefab.name)
            + " result=" + (__result == null ? "null" : __result.name));
    }

    private void BhGrenadeVfxSample(uint id, Projectile projectile, string phase)
    {
        if (projectile == null) return;
        string text = "id=" + id + " role=" + role + " phase=" + phase + " name=" + projectile.name
            + " trailRenderer=" + (projectile.TrailRenderer != null)
            + " customTrail=" + (projectile.CustomTrailRenderer != null)
            + " particleTrail=" + (projectile.ParticleTrail != null);
        ProjectileSpawnedTrailModifier[] spawned = projectile.GetComponentsInChildren<ProjectileSpawnedTrailModifier>(true);
        for (int i = 0; i < spawned.Length; i++)
            text += " spawned[" + i + "].enabled=" + spawned[i].enabled + " period=" + spawned[i].SpawnPeriod
                + " prefab=" + (spawned[i].TrailPrefab == null ? "null" : spawned[i].TrailPrefab.name)
                + " offset=" + spawned[i].WorldSpaceSpawnOffset;
        ProjectileTrailRendererController[] controllers = projectile.GetComponentsInChildren<ProjectileTrailRendererController>(true);
        for (int i = 0; i < controllers.Length; i++) text += " controller[" + i + "].enabled=" + controllers[i].enabled;
        // The homing missile's tail is a Trail child driven by TrailController; it never shows
        // up as TrailRenderer/ParticleTrail, so it needs its own reading.
        TrailController[] tiled = projectile.GetComponentsInChildren<TrailController>(true);
        text += " trailControllers=" + tiled.Length;
        for (int i = 0; i < tiled.Length; i++)
            text += " tiled[" + i + "].enabled=" + (tiled[i] != null && tiled[i].enabled)
                + " childOfProjectile=" + (tiled[i] != null && tiled[i].transform.parent != null
                    && tiled[i].transform.parent.IsChildOf(projectile.transform));
        ExplosiveModifier explosive = projectile.GetComponent<ExplosiveModifier>();
        text += " explosive=" + (explosive != null);
        if (explosive != null)
            text += " doExplosion=" + explosive.doExplosion + " effect="
                + (explosive.explosionData == null || explosive.explosionData.effect == null
                    ? "null" : explosive.explosionData.effect.name)
                + " default=" + (explosive.explosionData != null && explosive.explosionData.useDefaultExplosion);
        if (projectile.hitEffects != null)
            text += " suppressOffscreen=" + projectile.hitEffects.suppressHitEffectsIfOffscreen
                + " vertical=" + projectile.hitEffects.HasTileMapVerticalEffects
                + " horizontal=" + projectile.hitEffects.HasTileMapHorizontalEffects
                + " cameraVisible=" + (GameManager.Instance != null && GameManager.Instance.MainCameraController != null
                    && GameManager.Instance.MainCameraController.PointIsVisible(projectile.transform.position, 0.05f))
                + " hitDeath=" + projectile.hitEffects.HasProjectileDeathVFX
                + " midair=" + (projectile.hitEffects.overrideMidairDeathVFX == null
                    ? "null" : projectile.hitEffects.overrideMidairDeathVFX.name)
                + " suppressMidair=" + projectile.hitEffects.suppressMidairDeathVfx;
        BhVfxNote(this, text);
    }

    public static void BhGrenadeTerminalObserved(byte[] packet)
    {
        RealPlayProbe probe = instance;
        if (probe == null || packet == null || packet.Length < 12 || packet[4] != 0x31) return;
        for (int i = 0; i < packet[6]; i++)
        {
            uint id = BitConverter.ToUInt32(packet, 8 + i * 4);
            int gun;
            if (probe.BhProjectileIds.TryGetValue(id, out gun)
                && Array.IndexOf(BhProjectileGunIds, (ushort)gun) >= 0)
                probe.BossFixtureLogBoth("BEHOLSTER-VFX-TERMINAL id=" + id + " gun=" + gun + " role=" + probe.role + " effects=" + packet[7]
                    + (packet.Length == 28 ? " contact=" + BitConverter.ToSingle(packet, 12) + "," + BitConverter.ToSingle(packet, 16)
                        + " normal=" + BitConverter.ToSingle(packet, 20) + "," + BitConverter.ToSingle(packet, 24) : ""));
        }
    }

    private void InstallBhProjectileTrace(HarmonyLib.Harmony observation)
    {
        if (Arg("-etgm-boss-room-entry") != "boss-presentation-beholster-room") return;
        Type product = typeof(EtgMultiplayerPlugin);
        MethodInfo receive = AccessTools.Method(product, "HandleProjectileSnapshot");
        MethodInfo create = AccessTools.Method(product, "CreateRemoteProjectileCore");
        MethodInfo destroy = AccessTools.Method(product, "DestroyRemoteProjectile");
        MethodInfo hostDestroy = AccessTools.Method(product, "RemoveHostProjectile");
        MethodInfo hostRegister = AccessTools.Method(product, "RegisterHostProjectile");
        if (receive == null || create == null || destroy == null || hostDestroy == null || hostRegister == null)
            throw new MissingMethodException("Beholster projectile trace target missing");
        Type state = create.GetParameters()[0].ParameterType;
        BhTraceStateId = AccessTools.Field(state, "id");
        BhTraceStateOwner = AccessTools.Field(state, "owner");
        BhTraceStateKind = AccessTools.Field(state, "kind");
        BhTraceStateTemplate = AccessTools.Field(state, "template");
        BhTraceStateProjectile = AccessTools.Field(state, "projectile");
        BhTraceStateTerminalEffects = AccessTools.Field(state, "terminalEffects");
        BhTraceStateTerminalCollision = AccessTools.Field(state, "terminalCollision");
        observation.Patch(receive, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhProjectileSnapshotObserved"));
        observation.Patch(create, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhProjectileCreateObserved"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhProjectileCreateResultObserved"));
        observation.Patch(destroy, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhProjectileDestroyObserved"));
        observation.Patch(hostDestroy, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhProjectileDestroyObserved"));
        observation.Patch(hostRegister, postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhHostProjectileRegistered"));
        MethodInfo spawnVfx = AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
            new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) });
        MethodInfo tickPresentation = AccessTools.Method(product, "TickRemoteProjectilePresentation");
        MethodInfo replayTerminal = AccessTools.Method(product, "ReplayRemoteProjectileTerminal");
        MethodInfo remove = AccessTools.Method(product, "HandleProjectileRemove");
        MethodInfo nativeTrail = typeof(ProjectileSpawnedTrailModifier).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
        if (spawnVfx == null || tickPresentation == null || replayTerminal == null || remove == null || nativeTrail == null)
            throw new MissingMethodException("Beholster VFX trace target missing");
        observation.Patch(spawnVfx, postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhVfxSpawnObserved"));
        // `ProjectileImpactVFXPool.SpawnVFXEnemy` (the enemy/object impact path) calls the
        // four-argument overload, so patching only the three-argument one made every enemy
        // and object impact invisible to this trace while the tile-map path still showed up.
        MethodInfo spawnVfxPooled = AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
            new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) });
        if (spawnVfxPooled == null) throw new MissingMethodException("SpawnVFX(4) trace target missing");
        observation.Patch(spawnVfxPooled, postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhVfxSpawnObserved"));
        observation.Patch(tickPresentation, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhGrenadeTickObserved"));
        observation.Patch(replayTerminal,
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhGrenadeReplayObserved"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhGrenadeReplayObservedEnd"));
        observation.Patch(remove, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhGrenadeTerminalObserved"));
        observation.Patch(nativeTrail,
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhNativeTrailObserved"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhNativeTrailObservedEnd"));
        observation.Patch(AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                new Type[] { typeof(string), typeof(GameObject) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhAudioPosted"));
        MethodInfo playback = AccessTools.Method(product, "AuthoredAudioPlaybackPostEvent");
        if (playback == null) throw new MissingMethodException("Beholster audio playback trace target missing");
        observation.Patch(playback, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhAudioPlaybackPosted"));
        observation.Patch(AccessTools.Method(product, "PostAuthoredAudio"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhAudioPostEntry"));
        observation.Patch(AccessTools.Method(product, "ObserveAuthoredAudio"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhAudioObserved"));
        observation.Patch(AccessTools.Method(product, "TryMakeAuthoredAudioDelivery"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BhAudioDelivery"), postfix: new HarmonyMethod(typeof(RealPlayProbe), "BhAudioDelivered"));
    }

    private static BhProjectileTrace BhTraceFor(RealPlayProbe probe, ushort gun, bool create)
    {
        if (probe == null || Array.IndexOf(BhProjectileGunIds, gun) < 0) return null;
        BhProjectileTrace trace;
        if (!probe.BhProjectileTraces.TryGetValue(gun, out trace) && create)
            probe.BhProjectileTraces[gun] = trace = new BhProjectileTrace();
        return trace;
    }

    private static string BhTraceSummary(RealPlayProbe probe)
    {
        string result = "";
        for (int i = 0; i < BhProjectileGunIds.Length; i++)
        {
            ushort gun = BhProjectileGunIds[i];
            BhProjectileTrace trace = BhTraceFor(probe, gun, false);
            if (trace == null) result += " gun=" + gun + ":unobserved";
            else result += " gun=" + gun + " rx=" + trace.received + " calls=" + trace.createCalls
                + " created=" + trace.created + " failed=" + trace.failed + " removed=" + trace.removed
                + " failure=" + trace.failure + " name=" + trace.createdName
                + " createdAt=" + trace.createdAt + " createdPos=" + trace.createdPosition
                + " removedPos=" + trace.removedPosition + " why=" + trace.lastFailureDetail + " last=" + trace.last;
        }
        return result;
    }

    public static void BhProjectileSnapshotObserved(byte[] packet)
    {
        RealPlayProbe probe = instance;
        if (probe == null || packet == null || packet.Length < 16 || packet[4] != 0x30) return;
        int count = packet[6];
        for (int i = 0; i < count; i++)
        {
            int offset = 16 + i * 48;
            if (offset + 48 > packet.Length) break;
            ushort gun = BitConverter.ToUInt16(packet, offset + 8);
            BhProjectileTrace trace = BhTraceFor(probe, gun, true);
            if (trace == null) continue;
            trace.received++;
            uint id = BitConverter.ToUInt32(packet, offset);
            probe.BhProjectileIds[id] = gun;
            trace.last = "rx id=" + id + " kind=" + packet[offset + 6] + " module=" + packet[offset + 10]
                + " variant=" + packet[offset + 11];
            if (gun == 32 && probe.BhGrenadeReceiptIds.Add(id))
                probe.BossFixtureLogBoth("BEHOLSTER-GRENADE-RX id=" + id + " pos=" + BitConverter.ToSingle(packet, offset + 12).ToString("0.000", CultureInfo.InvariantCulture)
                    + "," + BitConverter.ToSingle(packet, offset + 16).ToString("0.000", CultureInfo.InvariantCulture)
                    + " velocity=" + BitConverter.ToSingle(packet, offset + 20).ToString("0.000", CultureInfo.InvariantCulture)
                    + "," + BitConverter.ToSingle(packet, offset + 24).ToString("0.000", CultureInfo.InvariantCulture));
        }
    }

    public static void BhProjectileCreateObserved(object state, bool staged)
    {
        RealPlayProbe probe = instance;
        if (probe == null || state == null) return;
        ushort gun = (ushort)probe.BhTraceStateTemplate.GetValue(state);
        BhProjectileTrace trace = BhTraceFor(probe, gun, true);
        if (trace == null) return;
        trace.createCalls++;
        uint id = (uint)probe.BhTraceStateId.GetValue(state);
        if (gun == 32) probe.BossFixtureLogBoth("BEHOLSTER-GRENADE-CREATE-CALL id=" + id + " staged=" + staged);
        probe.BhProjectileIds[id] = gun;
        trace.last = "create-call id=" + id + " staged=" + staged;
    }

    private static uint BhProjectileId(RealPlayProbe probe, Projectile projectile, bool host)
    {
        IDictionary ids = probe.Field<IDictionary>(host ? "hostProjectileIds" : "remoteProjectileIds");
        return projectile != null && ids.Contains(projectile) ? (uint)ids[projectile] : 0u;
    }

    // Every traced entry in BhProjectileGunIds is an actual Beholster tentacle gun, so the
    // presentation trace must cover all of them. Restricting it to 32 silently hid the
    // homing missile, which owns the ExplosiveModifier payload the user reported missing.
    private static bool BhGrenadeId(RealPlayProbe probe, uint id)
    {
        int gun;
        return id != 0 && probe.BhProjectileIds.TryGetValue(id, out gun)
            && Array.IndexOf(BhProjectileGunIds, (ushort)gun) >= 0;
    }

    private static int BhGunOf(RealPlayProbe probe, uint id)
    {
        int gun;
        return probe.BhProjectileIds.TryGetValue(id, out gun) ? gun : -1;
    }

    public static void BhNativeTrailObserved(ProjectileSpawnedTrailModifier __instance)
    {
        RealPlayProbe probe = instance;
        // The bracket must open unconditionally so its postfix always pairs. A foreign
        // projectile opens with id 0, which suppresses attribution for the whole call.
        uint id = 0;
        if (probe != null && __instance != null)
        {
            Projectile projectile = __instance.GetComponent<Projectile>();
            id = BhProjectileId(probe, projectile, probe.role == "A");
            if (!BhGrenadeId(probe, id)) id = 0;
        }
        BhVfxEnter(id, "native-trail");
    }

    public static void BhNativeTrailObservedEnd()
    {
        BhVfxExit();
    }

    public static void BhGrenadeTickObserved(Projectile projectile)
    {
        RealPlayProbe probe = instance;
        if (probe == null) return;
        uint id = BhProjectileId(probe, projectile, false);
        if (!BhGrenadeId(probe, id)) return;
        // A tick is not a VFX causal frame: it runs after the fact. Sampling only.
        probe.BhGrenadeVfxSample(id, projectile, "tick");
    }

    public static void BhGrenadeReplayObserved(Projectile projectile, byte effects)
    {
        RealPlayProbe probe = instance;
        // Open before any early return: the postfix must always find a matching bracket.
        if (probe == null) { BhVfxEnter(0, null); return; }
        uint id = BhProjectileId(probe, projectile, false);
        if (id == 0 && projectile != null)
        {
            IDictionary identities = probe.Field<IDictionary>("remoteProjectilePresentationIds");
            if (identities.Contains(projectile)) id = (uint)identities[projectile];
        }
        probe.BhGrenadeVfxSample(id, projectile, "terminal");
        BhVfxEnter(BhGrenadeId(probe, id) ? id : 0, "terminal effects=" + effects);
    }

    public static void BhGrenadeReplayObservedEnd()
    {
        BhVfxExit();
    }

    public static void BhProjectileCreateResultObserved(object state, bool __result)
    {
        RealPlayProbe probe = instance;
        if (probe == null || state == null) return;
        ushort gun = (ushort)probe.BhTraceStateTemplate.GetValue(state);
        BhProjectileTrace trace = BhTraceFor(probe, gun, true);
        if (trace == null) return;
        if (!__result)
        {
            trace.failed++;
            uint failedId = (uint)probe.BhTraceStateId.GetValue(state);
            FrameWorkGovernor governor = probe.Field<FrameWorkGovernor>("workGovernor");
            IDictionary live = probe.Field<IDictionary>("remoteProjectiles");
            IDictionary pending = probe.Field<IDictionary>("pendingProjectiles");
            trace.lastFailureDetail = "id=" + failedId + " live=" + live.Contains(failedId) + " pending=" + pending.Contains(failedId)
                + " governor=" + governor.Enabled + " remainingMs=" + governor.RemainingMsAt(System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency).ToString("0.000", CultureInfo.InvariantCulture)
                + " quota=" + governor.CreateQuotaFor(FrameWorkGovernor.CreateClassProjectile)
                + " granted=" + governor.CreateGranted(FrameWorkGovernor.CreateClassProjectile)
                + " deferred=" + governor.CreateDeferredItems(FrameWorkGovernor.CreateClassProjectile)
                + " exceptions=" + probe.Field<long>("projectileCreationFailures")
                + " tombstones=" + probe.Field<long>("projectileCreateTombstoneSkips");
            trace.last = "create-failed";
            probe.BossFixtureLogBoth("BEHOLSTER-GRENADE-FAILED " + trace.failureDetail);
            return;
        }
        trace.created++;
        Projectile projectile = probe.BhTraceStateProjectile.GetValue(state) as Projectile;
        if (projectile == null) { trace.createdName = "null-projectile"; trace.last = "created-null"; return; }
        trace.createdName = projectile.name;
        trace.createdAt = "type=" + projectile.GetType().Name + " frame=" + Time.frameCount + " seconds=" + Time.realtimeSinceStartup.ToString("0.000", CultureInfo.InvariantCulture);
        uint createdId = (uint)probe.BhTraceStateId.GetValue(state);
        trace.createdPosition = BhTracePosition(projectile);
        if (trace.lastFailureDetail != "-") { trace.failureDetail = "recovered-after-budget-refusal " + trace.lastFailureDetail; trace.lastFailureDetail = "-"; }
        // Cover every traced tentacle gun, not only the football: the homing missile is the
        // prefab that carries the explosive the user reported missing on the client.
        probe.BhGrenadeVfxSample(createdId, projectile, "created");
        if (probe.BhGrenadeCaptureIds.Add(createdId)) probe.StartCoroutine(probe.CaptureBhGrenadeWindow(createdId));
        trace.last = "created visible=" + (projectile.sprite != null && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled)
            + " active=" + projectile.gameObject.activeInHierarchy
            + " enabled=" + projectile.enabled + " sprite=" + (projectile.sprite == null ? -1 : projectile.sprite.spriteId);
    }

    public static void BhProjectileDestroyObserved(uint id)
    {
        RealPlayProbe probe = instance;
        if (probe == null) return;
        int gun;
        if (!probe.BhProjectileIds.TryGetValue(id, out gun)) return;
        BhProjectileTrace trace = BhTraceFor(probe, (ushort)gun, true);
        trace.removed++;
        IDictionary states = probe.Field<IDictionary>(probe.role == "A" ? "hostProjectiles" : "remoteProjectiles");
        object removedState = states[id];
        Projectile removedProjectile = removedState == null ? null : probe.BossFixtureMemberValue(removedState, "projectile") as Projectile;
        trace.removedPosition = BhTracePosition(removedProjectile);
        if (removedProjectile != null) probe.BhGrenadeVfxSample(id, removedProjectile, "remove");
        // Send-side truth. A client-side `effects=` line alone cannot tell "the authority sent
        // nothing" from "the client lost it"; this reads the same field the 0x31 packet carries.
        if (removedState != null && probe.role == "A" && probe.BhTraceStateTerminalEffects != null)
        {
            byte sent = (byte)probe.BhTraceStateTerminalEffects.GetValue(removedState);
            object collision = probe.BhTraceStateTerminalCollision.GetValue(removedState);
            probe.BossFixtureLogBoth("BEHOLSTER-VFX-SENT id=" + id + " gun=" + gun + " effects=" + sent
                + " collision=" + (collision == null ? "none" : "exact"));
        }
        trace.last = "removed id=" + id + " " + trace.createdAt + " at=" + Time.realtimeSinceStartup.ToString("0.000", CultureInfo.InvariantCulture);
        if (gun == 32) probe.BossFixtureLogBoth("BEHOLSTER-GRENADE-REMOVED id=" + id + " pos=" + trace.removedPosition
            + " createdAt=" + trace.createdAt + " createdPos=" + trace.createdPosition);
    }

    private static string BhTracePosition(Projectile projectile)
    {
        if (projectile == null || projectile.transform == null) return "-";
        Vector3 p = projectile.transform.position;
        return p.x.ToString("0.000", CultureInfo.InvariantCulture) + "," + p.y.ToString("0.000", CultureInfo.InvariantCulture);
    }

    public static void BhHostProjectileRegistered(Projectile projectile, ushort template)
    {
        RealPlayProbe probe = instance;
        if (probe == null || probe.role != "A" || projectile == null) return;
        BhProjectileTrace trace = BhTraceFor(probe, template, true);
        if (trace == null) return;
        IDictionary ids = probe.Field<IDictionary>("hostProjectileIds");
        if (!ids.Contains(projectile)) return;
        uint id = (uint)ids[projectile];
        probe.BhProjectileIds[id] = template;
        trace.created++;
        trace.createdName = projectile.name;
        trace.createdAt = "type=" + projectile.GetType().Name + " frame=" + Time.frameCount + " seconds=" + Time.realtimeSinceStartup.ToString("0.000", CultureInfo.InvariantCulture);
        trace.createdPosition = BhTracePosition(projectile);
        trace.last = "host registered id=" + id + " pos=" + trace.createdPosition;
        probe.BhGrenadeVfxSample(id, projectile, "host-created");
        if (probe.BhGrenadeCaptureIds.Add(id))
        {
            probe.BossFixtureLogBoth("BEHOLSTER-GRENADE-HOST id=" + id + " gun=" + template
                + " pos=" + trace.createdPosition + " at=" + trace.createdAt);
            probe.StartCoroutine(probe.CaptureBhGrenadeWindow(id));
        }
    }

    private IEnumerator CaptureBhGrenadeWindow(uint id)
    {
        RealPlayProbe probe = this;
        string directory = System.IO.Path.Combine(output, "grenade");
        System.IO.Directory.CreateDirectory(directory);
        string stamp = Time.realtimeSinceStartup.ToString("000.000", CultureInfo.InvariantCulture);
        probe.BossFixtureLogBoth("BEHOLSTER-GRENADE-CAPTURE id=" + id + " at=" + stamp + " phase=birth");
        CaptureProbeScreenshot(System.IO.Path.Combine(directory, role + "-" + stamp + "-id" + id + "-birth.png"));
        IDictionary flightStates = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
        object flightState = flightStates.Contains(id) ? flightStates[id] : null;
        Projectile flight = flightState == null ? null : BossFixtureMemberValue(flightState, "projectile") as Projectile;
        BhGrenadeVfxSample(id, flight, "flight");
        yield return new WaitForSecondsRealtime(0.2f);
        stamp = Time.realtimeSinceStartup.ToString("000.000", CultureInfo.InvariantCulture);
        probe.BossFixtureLogBoth("BEHOLSTER-GRENADE-CAPTURE id=" + id + " at=" + stamp + " phase=flight");
        CaptureProbeScreenshot(System.IO.Path.Combine(directory, role + "-" + stamp + "-id" + id + "-flight.png"));
    }
}
