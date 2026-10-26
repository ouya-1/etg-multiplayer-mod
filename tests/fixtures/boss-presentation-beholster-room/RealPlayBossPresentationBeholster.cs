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
