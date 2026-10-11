using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dungeonator;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private AIActor nativeCleanupTarget;
    private float nativeCleanupHealth;
    private NativeRangeTrack nativeCleanupTrack;
    private tk2dBaseSprite nativeCleanupVisual;
    private int nativeCleanupOwner;
    private uint nativeCleanupId;

    private AIActor FindNativeCleanupTarget()
    {
        foreach (DictionaryEntry entry in Map("enemyStates"))
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor != null && actor.EnemyGuid == CombatEnemyGuid && actor.healthHaver != null
                && !actor.healthHaver.IsDead) return actor;
        }
        return null;
    }

    private IEnumerator SpawnNativeCleanupTarget()
    {
        if (role == "A")
        {
            Vector2 point;
            string problem;
            Check(ScenarioOracle.TryAnchor("T01", "center", out point, out problem), "native enemy anchor: " + problem);
            if (failed) yield break;
            point += Vector2.right * 24f;
            nativeCleanupTarget = AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid(CombatEnemyGuid), point,
                ScenarioOracle.Room("T01"), false, AIActor.AwakenAnimationType.Default, false);
            nativeCleanupTarget.enabled = false;
            if (nativeCleanupTarget.behaviorSpeculator != null) nativeCleanupTarget.behaviorSpeculator.enabled = false;
            if (nativeCleanupTarget.aiShooter != null) nativeCleanupTarget.aiShooter.enabled = false;
            if (nativeCleanupTarget.bulletBank != null) nativeCleanupTarget.bulletBank.enabled = false;
            nativeCleanupTarget.State = AIActor.ActorState.Normal;
            nativeCleanupTarget.IsGone = false;
            nativeCleanupTarget.specRigidbody.enabled = true;
            nativeCleanupTarget.specRigidbody.CollideWithOthers = true;
            nativeCleanupTarget.specRigidbody.Reinitialize();
            nativeCleanupTarget.sprite.renderer.enabled = true;
            nativeCleanupTarget.healthHaver.SetHealthMaximum(120f);
            nativeCleanupTarget.healthHaver.ForceSetCurrentHealth(120f);
            nativeCleanupTarget.healthHaver.PreventAllDamage = false;
            nativeCleanupTarget.healthHaver.IsVulnerable = true;
            nativeCleanupTarget.healthHaver.Update();
            nativeCleanupHealth = nativeCleanupTarget.healthHaver.GetCurrentHealth();
        }
        yield return WaitFor("native BulletMan and its hitbox replicate", delegate
        {
            nativeCleanupTarget = FindNativeCleanupTarget();
            return nativeCleanupTarget != null && nativeCleanupTarget.specRigidbody != null
                && nativeCleanupTarget.specRigidbody.enabled;
        }, 20f);
        if (failed) yield break;
        yield return BossBarrier("native-cleanup-enemy-ready");
    }

    private IEnumerator VerifyNativeCleanupDamage(uint id, float damage, bool shooting)
    {
        if (shooting)
        {
            yield return WaitFor("native enemy hit acknowledgement recovers after first loss", delegate
            {
                return droppedHitAcknowledgement && Map("pendingEnemyHits").Count == 0;
            }, 10f);
        }
        if (role == "A")
        {
            yield return WaitFor("the host applies the native projectile damage", delegate
            {
                return nativeCleanupTarget != null
                    && nativeCleanupTarget.healthHaver.GetCurrentHealth() < nativeCleanupHealth;
            }, 10f);
            if (failed) yield break;
            yield return YieldUnscaled(1f);
            float after = nativeCleanupTarget.healthHaver.GetCurrentHealth();
            Check(Mathf.Abs(nativeCleanupHealth - after - damage) < 0.001f,
                "native hit removes its original damage exactly once despite acknowledgement loss");
            File.WriteAllText(Path.Combine(root, "native-range-enemy-hit-damage.tsv"),
                "id\tbefore\tafter\tdamage\n" + id + "\t" + RangeFmt(nativeCleanupHealth) + "\t"
                + RangeFmt(after) + "\t" + RangeFmt(damage) + "\n");
        }
        yield return BossBarrier("native-cleanup-enemy-damage");
    }

    private int NativeCleanupAccurateGun()
    {
        foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
        {
            Gun gun = pickup as Gun;
            Projectile projectile = NativeRangeBase(gun);
            if (!NativeRangePlain(gun, projectile)) continue;
            Log("NATIVE-CLEANUP-CANDIDATE gun=" + gun.PickupObjectId + " name=" + gun.name
                + " range=" + RangeFmt(projectile.baseData.range) + " speed=" + RangeFmt(projectile.baseData.speed)
                + " spread=" + RangeFmt(gun.DefaultModule.angleVariance)
                + " pierce=" + (projectile.GetComponent<PierceProjModifier>() != null));
            if (gun.RequiresFundsToShoot || gun.DefaultModule.angleVariance > 0.001f
                || projectile.GetComponent<PierceProjModifier>() != null
                || (gun.Volley != null && gun.Volley.projectiles.Count != 1)) continue;
            Log("NATIVE-CLEANUP native gun=" + gun.PickupObjectId + " name=" + gun.name
                + " range=" + RangeFmt(projectile.baseData.range) + " speed=" + RangeFmt(projectile.baseData.speed)
                + " spread=" + RangeFmt(gun.DefaultModule.angleVariance));
            return gun.PickupObjectId;
        }
        Check(false, "native database contains an accurate non-piercing single-shot representative");
        return -1;
    }

    private IEnumerator ArmNativeCleanupShot(string stage, string shooter)
    {
        PlayerController player = ScenarioOracle.Player();
        nativeCleanupOwner = Array.IndexOf(Roles, shooter);
        bool shooting = role == shooter;
        Vector2 muzzle = Vector2.zero, point = Vector2.zero;
        RoomHandler room = ScenarioOracle.Room("T01");
        if (room != null)
        {
            string problem;
            Check(ScenarioOracle.TryAnchor("T01", "muzzle", out muzzle, out problem), stage + " muzzle: " + problem);
            Check(ScenarioOracle.TryAnchor("T01", "spawn" + Field<byte>("mySlot"), out point, out problem),
                stage + " staging: " + problem);
        }
        else
        {
            room = GameManager.Instance.Dungeon.data.Entrance;
            Check(room != null, stage + " uses the native second-floor entrance");
            if (failed) yield break;
            List<Vector2> cells = ClearCells(room);
            float longest = 0f;
            foreach (Vector2 from in cells)
                foreach (Vector2 to in cells)
                {
                    float span = to.x - from.x;
                    if (Mathf.Abs(to.y - from.y) > 0.01f || span <= longest
                        || CombatLineBlocked(from, to)
                        || CombatLineBlocked(from + Vector2.up, to + Vector2.up)) continue;
                    muzzle = from;
                    longest = span;
                }
            Check(longest >= 12f, stage + " has a native clear firing row: " + RangeFmt(longest));
            if (failed) yield break;
            List<Vector2> staging = new List<Vector2>();
            foreach (Vector2 cell in cells)
                if (Mathf.Abs(cell.y - muzzle.y) >= 3f && cells.Contains(cell + Vector2.right * 3f)
                    && !CombatLineBlocked(cell, cell + Vector2.right * 3f)) staging.Add(cell);
            Check(staging.Count >= Roles.Length, stage + " has off-line native floor cells for the party");
            if (failed) yield break;
            point = staging[Field<byte>("mySlot")];
            Log("NATIVE-CLEANUP-STAGING " + stage + " room=" + room.GetRoomName()
                + " muzzle=" + muzzle + " rowLength=" + RangeFmt(longest) + " party=" + point);
        }
        if (failed) yield break;
        room.SetRoomActive(true);
        player.WarpToPoint(shooting ? muzzle : point, false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        player.SetInputOverride("etgm-four-test");
        CameraController camera = GameManager.Instance.MainCameraController;
        camera.SetManualControl(true, false);
        camera.OverridePosition = muzzle;
        camera.SetZoomScaleImmediate(1f);
        yield return BossBarrier(stage + "-placed");
        if (failed) yield break;
        nativeRangeTracks.Clear();
        nativeCleanupTrack = null;
        nativeRangeOwner = nativeCleanupOwner;
        nativeRangeFlightDrops = nativeRangeEndDrops = 0;
        nativeRangeArmed = true;
        yield return BossBarrier(stage + "-armed");
        if (failed) yield break;
        string launchPath = Path.Combine(root, stage + "-launch.tsv");
        if (shooting)
        {
            Gun gun = player.inventory.AddGunToInventory(PickupObjectDatabase.GetById(506) as Gun, true);
            Check(gun != null, stage + " equips the native Lute");
            if (failed) yield break;
            AimGunAt(player, gun, muzzle + Vector2.right * 100f);
            gun.ClearCooldowns();
            gun.ClearReloadData();
            yield return null;
            Check(gun.Attack() == Gun.AttackResult.Success, stage + " fires without projectile overrides");
            if (failed) yield break;
            yield return WaitFor(stage + " obtains the native projectile identity", delegate
            {
                foreach (NativeRangeTrack track in nativeRangeTracks.Values)
                {
                    object record = Map("localPlayerShots")[track.Projectile];
                    if (track.Child || !NativeRangeAlive(track.Projectile) || record == null) continue;
                    track.Id = Value<uint>(Value<object>(record, "frame"), "id");
                    nativeCleanupTrack = track;
                    return true;
                }
                return false;
            }, 5f);
            if (failed) yield break;
            File.WriteAllText(launchPath, "owner\tid\tgun\trange\tspeed\n" + nativeCleanupOwner + "\t"
                + nativeCleanupTrack.Id + "\t506\t" + RangeFmt(nativeCleanupTrack.Range) + "\t"
                + RangeFmt(nativeCleanupTrack.Speed) + "\n");
        }
        yield return WaitFor(stage + " publishes the live projectile identity", delegate { return File.Exists(launchPath); }, 8f);
        if (failed) yield break;
        string[] launch = File.ReadAllLines(launchPath)[1].Split('\t');
        nativeCleanupId = uint.Parse(launch[1], CultureInfo.InvariantCulture);
        yield return WaitFor(stage + " shows the exact live projectile", delegate
        {
            Vector2 position;
            float distance, age;
            uint sequence;
            nativeCleanupVisual = NativeRangeVisual(nativeCleanupOwner, nativeCleanupId,
                nativeCleanupTrack, out position, out distance, out sequence, out age);
            return nativeCleanupVisual != null && nativeCleanupVisual.renderer != null
                && nativeCleanupVisual.renderer.enabled;
        }, 5f);
        if (failed) yield break;
        int pixels = 0;
        float pixelsUntil = Time.realtimeSinceStartup + 2f;
        while (pixels < 2 && Time.realtimeSinceStartup < pixelsUntil)
        {
            Vector2 position;
            float distance, age;
            uint sequence;
            nativeCleanupVisual = NativeRangeVisual(nativeCleanupOwner, nativeCleanupId,
                nativeCleanupTrack, out position, out distance, out sequence, out age);
            if (nativeCleanupVisual != null && nativeCleanupVisual.renderer != null)
                camera.OverridePosition = nativeCleanupVisual.renderer.bounds.center;
            yield return new WaitForEndOfFrame();
            if (nativeCleanupVisual != null && nativeCleanupVisual.renderer != null)
                pixels = NativeRangePixels(nativeCleanupVisual.renderer);
            if (pixels < 2) yield return null;
        }
        Check(pixels >= 2, stage + " records real pixels before cleanup: " + pixels);
        if (shooting)
            Check(nativeCleanupTrack.Projectile.SkipDistanceElapsedCheck
                && nativeCleanupTrack.Projectile.baseData.range == nativeCleanupTrack.Range
                && nativeCleanupTrack.Projectile.baseData.speed == nativeCleanupTrack.Speed
                && nativeCleanupTrack.Projectile.specRigidbody.CollideWithOthers
                && nativeCleanupTrack.Projectile.specRigidbody.CollideWithTileMap,
                stage + " retains original projectile parameters and native collisions");
        yield return Capture(stage + "-live");
        File.WriteAllText(Path.Combine(directory, stage + "-live.tsv"),
            "owner\tid\tpixels\tflightDrops\n" + nativeCleanupOwner + "\t" + nativeCleanupId + "\t"
            + pixels + "\t" + nativeRangeFlightDrops + "\n");
        if (failed) yield break;
        yield return BossBarrier(stage + "-live");
    }

    private bool NativeCleanupVisualGone()
    {
        return nativeCleanupVisual == null || !nativeCleanupVisual.gameObject.activeInHierarchy
            || nativeCleanupVisual.renderer == null || !nativeCleanupVisual.renderer.enabled;
    }

    private int NativeCleanupOwnerShots()
    {
        int count = 0;
        foreach (DictionaryEntry entry in Map("teammateShots"))
            if ((int)((ulong)entry.Key >> 32) == nativeCleanupOwner) count++;
        return count;
    }

    private void PrepareNativeCleanupInput()
    {
        foyerAxesUpdate = HarmonyLib.AccessTools.Method(typeof(InControl.TwoAxisInputControl), "UpdateWithAxes");
        InControl.InputManager.OnUpdate -= CommitFoyerInput;
        InControl.InputManager.OnUpdate += CommitFoyerInput;
        ScenarioOracle.Player().ClearInputOverride("etgm-four-test");
        GameManager.Instance.MainCameraController.SetManualControl(false, false);
    }

    private IEnumerator RunNativeCleanupTimeout()
    {
        const string stage = "native-cleanup-timeout";
        HarmonyLib.Harmony fault = new HarmonyLib.Harmony("com.local.etg.multiplayer.fourtest.nativecleanuptimeout");
        fault.Patch(typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("HandlePacket", Hidden),
            prefix: new HarmonyLib.HarmonyMethod(typeof(FourPlayerScenario).GetMethod("BlockReconnectIncoming")));
        fault.Patch(typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("SendTo", Hidden),
            prefix: new HarmonyLib.HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropReconnectGrantReceipt")));
        try
        {
            yield return ArmNativeCleanupShot(stage, "C");
            if (failed) yield break;
            PrepareNativeCleanupInput();
            if (role == "C")
            {
                yield return NativePauseFromInput(stage + "-pause");
                if (failed) yield break;
                Check(NativeRangeAlive(nativeCleanupTrack.Projectile),
                    "bidirectional outage starts while the paused native projectile lives");
                if (failed) yield break;
                reconnectBlackout = true;
                File.WriteAllText(Path.Combine(root, stage + "-request.tsv"),
                    "owner\tid\talive\n" + nativeCleanupOwner + "\t" + nativeCleanupId + "\t1\n");
            }
            yield return WaitFor("the live-shot bidirectional outage has started", delegate
            {
                return File.Exists(Path.Combine(root, stage + "-request.tsv"));
            }, 15f);
            if (failed) yield break;
            float started = Time.realtimeSinceStartup;
            yield return WaitFor("native transport timeout removes the unavailable shooter", delegate
            {
                return role == "C" ? Field<byte>("mySlot") == 0
                    : !Map("remotePlayers").Contains(nativeCleanupOwner)
                        && !Map("ghosts").Contains(nativeCleanupOwner);
            }, 30f);
            if (failed) yield break;
            yield return YieldUnscaled(1f);
            float elapsed = Time.realtimeSinceStartup - started;
            int offlineLocal = Map("localPlayerShots").Count;
            int offlineOwner = NativeCleanupOwnerShots();
            bool offlineGone = NativeCleanupVisualGone();
            bool oldNativeAlive = role == "C" && NativeRangeAlive(nativeCleanupTrack.Projectile);
            File.WriteAllText(Path.Combine(directory, stage + "-offline.tsv"),
                "id\tseconds\tlocalShots\townerShots\tvisualGone\toldNativeAlive\tpeers\tslot\tincoming\toutgoing\n"
                + nativeCleanupId + "\t" + RangeFmt(elapsed) + "\t" + offlineLocal + "\t" + offlineOwner
                + "\t" + (offlineGone ? 1 : 0) + "\t" + (oldNativeAlive ? 1 : 0)
                + "\t" + Map("remotePlayers").Count + "\t" + Field<byte>("mySlot")
                + "\t" + reconnectBlockedIncoming + "\t" + reconnectBlockedOutgoing + "\n");
            Check(offlineOwner == 0 && offlineGone, "timeout clears the unavailable shooter's old visual");
            Check(!oldNativeAlive && (role != "C" || offlineLocal == 0),
                "timeout clears the shooter's native projectile as well as its registry");
            if (role == "C")
            {
                Check(elapsed >= 8f && reconnectBlockedIncoming > 0 && reconnectBlockedOutgoing > 0,
                    "the real eight-second timeout follows discarded incoming and outgoing packets");
                Check(ScenarioOracle.Player().healthHaver.PreventAllDamage
                    && ScenarioOracle.Player().IsInputOverridden,
                    "the disconnected player remains protected by native recovery");
            }
            else
            {
                Check(Field<bool>("sessionStarted") && Map("remotePlayers").Count == 2
                    && Map("ghosts").Count == 2, "timeout preserves the remaining party");
                yield return NativeMovementAfterPause(stage + "-remaining");
                yield return Capture(stage + "-remaining");
            }
            if (failed) yield break;
            yield return BossBarrier(stage + "-offline");
            if (failed) yield break;
            if (role == "C")
            {
                GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>().ReturnToGameButton.DoClick();
                yield return WaitFor("native Continue closes pause while recovery still owns input", delegate
                {
                    return !GameManager.Instance.IsPaused && Time.timeScale > 0f;
                }, 10f);
                if (failed) yield break;
                reconnectBlackout = false;
            }
            yield return WaitFor("the same process automatically rejoins the original floor and party", delegate
            {
                return RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON)
                    && ReadyPlayers(1) && GhostVisualsReady();
            }, 35f);
            if (failed) yield break;
            yield return YieldUnscaled(2f);
            Check(NativeCleanupOwnerShots() == 0 && NativeCleanupVisualGone()
                && (role != "C" || !NativeRangeAlive(nativeCleanupTrack.Projectile)),
                "the pre-timeout projectile does not return after automatic reconnection");
            yield return NativeMovementAfterPause(stage + "-restored");
            yield return Capture(stage + "-restored");
            File.WriteAllText(Path.Combine(directory, stage + ".tsv"),
                "owner\tid\townerShots\tvisualGone\tpeers\tsession\tlocalShots\ttimedOut\n" + nativeCleanupOwner
                + "\t" + nativeCleanupId + "\t" + NativeCleanupOwnerShots()
                + "\t" + (NativeCleanupVisualGone() ? 1 : 0) + "\t" + Map("remotePlayers").Count
                + "\t" + (Field<bool>("sessionStarted") ? 1 : 0) + "\t" + Map("localPlayerShots").Count + "\t1\n");
            nativeRangeArmed = false;
            if (failed) yield break;
            yield return BossBarrier(stage + "-complete");
        }
        finally
        {
            reconnectBlackout = false;
            fault.UnpatchSelf();
        }
    }

    private IEnumerator RunNativeCleanupFloor()
    {
        const string stage = "native-cleanup-floor";
        yield return ArmNativeCleanupShot(stage, "A");
        if (failed) yield break;
        int testGenerations = TestDungeonFactory.Generations;
        TestDungeonFactory.Enabled = false;
        ScenarioOracle.Player().ClearInputOverride("etgm-four-test");
        GameManager.Instance.MainCameraController.SetManualControl(false, false);
        yield return BossBarrier(stage + "-ready");
        if (failed) yield break;
        if (role == "A")
        {
            Check(NativeRangeAlive(nativeCleanupTrack.Projectile), "floor change is requested while the native projectile lives");
            if (failed) yield break;
            File.WriteAllText(Path.Combine(root, stage + "-request.tsv"),
                "owner\tid\talive\n0\t" + nativeCleanupId + "\t1\n");
            GameManager.Instance.LoadNextLevel();
        }
        int loadingSamples = 0, hiddenSamples = 0;
        bool ready = false, captured = false;
        float deadline = Time.realtimeSinceStartup + 75f;
        using (StreamWriter samples = new StreamWriter(Path.Combine(directory, stage + "-samples.tsv")))
        {
            samples.WriteLine("utcTicks\tloading\tteamHudBottom\tlocalShots\tremoteShots\toldVisualGone");
            while (Time.realtimeSinceStartup < deadline)
            {
                yield return new WaitForEndOfFrame();
                GameManager gm = GameManager.Instance;
                bool loading = gm == null || gm.IsLoadingLevel;
                float bottom = Field<float>("teamVitalsBottom");
                samples.WriteLine(DateTime.UtcNow.Ticks + "\t" + (loading ? 1 : 0) + "\t" + RangeFmt(bottom)
                    + "\t" + Map("localPlayerShots").Count + "\t" + Map("teammateShots").Count
                    + "\t" + (NativeCleanupVisualGone() ? 1 : 0));
                if (loading)
                {
                    loadingSamples++;
                    if (bottom == 0f) hiddenSamples++;
                    if (!captured)
                    {
                        Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture(1);
                        File.WriteAllBytes(Path.Combine(directory, stage + "-loading.png"), frame.EncodeToPNG());
                        UnityEngine.Object.Destroy(frame);
                        captured = true;
                    }
                }
                if (RoutesFloorReady(2, GlobalDungeonData.ValidTilesets.GUNGEON)) { ready = true; break; }
            }
        }
        Check(ready, "all four ends reach the native second floor with released input");
        Check(TestDungeonFactory.Generations == testGenerations && ScenarioOracle.Room("T01") == null,
            "second floor generation is native without a replacement test flow");
        Check(loadingSamples > 0 && hiddenSamples == loadingSamples,
            "the team HUD is hidden throughout observed native loading frames: " + hiddenSamples + "/" + loadingSamples);
        Check(NativeCleanupVisualGone() && Map("localPlayerShots").Count == 0 && Map("teammateShots").Count == 0,
            "floor reset removes native and replicated player shots");
        if (failed) yield break;
        string lastPartyState = null;
        yield return WaitFor("floor cleanup restores three current-floor teammates and their visuals", delegate
        {
            string state = "remotes=" + Map("remotePlayers").Count + " ghosts=" + Map("ghosts").Count
                + " ready=" + ReadyPlayers(2);
            if (state != lastPartyState)
            {
                Log("NATIVE-CLEANUP-PARTY " + state);
                lastPartyState = state;
            }
            return ReadyPlayers(2) && GhostVisualsReady();
        }, 15f);
        if (failed) yield break;
        nativeRangeArmed = false;
        yield return WaitHudVisible("team HUD recovers after actual floor loading");
        File.WriteAllText(Path.Combine(directory, "hud-layout.tsv"),
            "stage\twidth\theight\tviewportX\tviewportY\ttop\tbottom\tnativeControls\tbarPixels\n");
        yield return CaptureTeamHud(stage + "-restored");
        yield return YieldUnscaled(2f);
        Check(Map("localPlayerShots").Count == 0 && Map("teammateShots").Count == 0 && NativeCleanupVisualGone(),
            "old-floor player shots do not reappear");
        File.WriteAllText(Path.Combine(directory, stage + ".tsv"),
            "id\tfloor\tlocalShots\tremoteShots\tvisualGone\tpeers\tloadingSamples\thiddenSamples\thudRestored\n"
            + nativeCleanupId + "\t" + Field<int>(role == "A" ? "hostFloorCounter" : "myFloor")
            + "\t" + Map("localPlayerShots").Count + "\t" + Map("teammateShots").Count + "\t"
            + (NativeCleanupVisualGone() ? 1 : 0) + "\t" + Map("remotePlayers").Count + "\t"
            + loadingSamples + "\t" + hiddenSamples + "\t" + (Field<float>("teamVitalsBottom") > 0f ? 1 : 0) + "\n");
        if (failed) yield break;
        yield return BossBarrier(stage + "-complete");
    }

    private IEnumerator RunNativeCleanupExit()
    {
        const string stage = "native-cleanup-exit";
        yield return ArmNativeCleanupShot(stage, "C");
        if (failed) yield break;
        PrepareNativeCleanupInput();
        if (role == "C")
        {
            yield return NativePauseFromInput(stage + "-pause");
            if (failed) yield break;
            Check(NativeRangeAlive(nativeCleanupTrack.Projectile), "native room exit is clicked while the shooter's projectile lives");
            if (failed) yield break;
            File.WriteAllText(Path.Combine(root, stage + "-request.tsv"),
                "owner\tid\talive\n" + nativeCleanupOwner + "\t" + nativeCleanupId + "\t1\n");
            GameUIRoot.Instance.PauseMenuPanel.GetComponent<PauseMenuController>().ExitToMainMenuButton.DoClick();
            yield return WaitForNativeRoomExit(stage + "-browser");
            if (failed) yield break;
        }
        else
        {
            yield return WaitFor("native exit removes only the shooter's seat and shots", delegate
            {
                return File.Exists(Path.Combine(root, stage + "-request.tsv"))
                    && !Map("remotePlayers").Contains(nativeCleanupOwner)
                    && !Map("ghosts").Contains(nativeCleanupOwner)
                    && NativeCleanupOwnerShots() == 0 && NativeCleanupVisualGone();
            }, 25f);
            if (failed) yield break;
            Check(Field<bool>("sessionStarted") && Map("remotePlayers").Count == 2
                && (role == "A" ? Field<bool>("hosting") : Field<bool>("HasManualPeer"))
                && !GameManager.Instance.IsFoyer && !GameManager.Instance.IsLoadingLevel,
                "other members remain in the playable second floor");
            if (role == "A") Check(!Map("lobbyHolds").Contains(nativeCleanupOwner),
                "voluntary departure does not leave a held shooter seat");
            yield return NativeMovementAfterPause(stage + "-remaining");
            if (failed) yield break;
            yield return Capture(stage + "-remaining");
        }
        yield return YieldUnscaled(2f);
        Check(NativeCleanupOwnerShots() == 0 && NativeCleanupVisualGone(),
            "departed player's projectile stays absent after native exit");
        Check(role != "C" || Map("localPlayerShots").Count == 0,
            "departing process clears its local projectile registry");
        File.WriteAllText(Path.Combine(directory, stage + ".tsv"),
            "owner\tid\townerShots\tvisualGone\tpeers\tsession\tlocalShots\n" + nativeCleanupOwner + "\t"
            + nativeCleanupId + "\t" + NativeCleanupOwnerShots() + "\t" + (NativeCleanupVisualGone() ? 1 : 0)
            + "\t" + Map("remotePlayers").Count + "\t" + (Field<bool>("sessionStarted") ? 1 : 0)
            + "\t" + Map("localPlayerShots").Count + "\n");
        nativeRangeArmed = false;
        if (failed) yield break;
        yield return BossBarrier(stage + "-complete");
    }

    private IEnumerator RunNativeCleanupScenario()
    {
        int gun = NativeCleanupAccurateGun();
        if (failed) yield break;
        yield return RunNativeRangeCase(new NativeRangeCase
            { Name = "enemy-hit", Shooter = "B", Gun = gun, EnemyHit = true });
        if (failed) yield break;
        Check(!File.Exists(Path.Combine(root, "native-range-failed.txt")),
            "all ends passed enemy-hit validation before starting lifecycle transitions");
        if (failed) yield break;
        yield return RunNativeCleanupTimeout();
        if (failed) yield break;
        yield return RunNativeCleanupFloor();
        if (failed) yield break;
        yield return RunNativeCleanupExit();
        if (failed) yield break;
        yield return BossBarrier("native-cleanup-complete");
    }
}
