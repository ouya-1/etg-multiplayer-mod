using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private float hostCheckpointUploadHold = -1f;
    private int hostCheckpointUploadDrops;
    private bool hostRestoreChunkDropped, hostRestoreAckDropped;
    private PlayerController hostSurvivingPlayer;
    private byte[] hostPrecrashRoster;
    private bool hostRetainTransport;
    private uint hostRetainedEpoch;
    private int hostRetainedMaintenanceTicks;

    private bool HostContinuationTest
    {
        get { return Array.IndexOf(Environment.GetCommandLineArgs(), "-etgm-four-continuing") >= 0; }
    }

    private void InstallHostContinuationTestHooks()
    {
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") != "host-resume") return;
        Harmony harmony = new Harmony("com.local.etg.multiplayer.fourtest.host-resume");
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("SendTo", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("HoldHostCheckpointUpload")));
        harmony.Patch(HandlePacketMethod(),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropHostRestoreChunk")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("HandleRecoveryHandshake", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropHostRestoreAcknowledgement")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("TickPeerMaintenance", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("RetainHostResumeTransport")));
    }

    public static bool RetainHostResumeTransport()
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.mod == null || !test.hostRetainTransport) return true;
        if (test.Field<uint>("sessionEpoch") != test.hostRetainedEpoch)
        {
            test.hostRetainTransport = false;
            return true;
        }
        // Keep B's old cache alive regardless of the native game's process startup duration.
        test.hostRetainedMaintenanceTicks++;
        return false;
    }

    public static bool HoldHostCheckpointUpload(byte[] __0)
    {
        byte[] packet = __0;
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role != "D" || packet.Length < 104 || packet[4] != 0x0E
            || packet[5] != 4 || BitConverter.ToInt32(packet, 12) != 2) return true;
        if (test.hostCheckpointUploadHold < 0f) test.hostCheckpointUploadHold = Time.unscaledTime;
        if (Time.unscaledTime - test.hostCheckpointUploadHold >= 2f) return true;
        test.hostCheckpointUploadDrops++;
        return false;
    }

    public static bool DropHostRestoreChunk(byte[] data, int offset, int count)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role == "A" || !HasPacketBytes(data, offset, count, 6)) return true;
        if (test.mod != null && !test.HostContinuationTest && count == 24 && data[offset + 4] == 0x07
            && BitConverter.ToUInt32(data, offset + 8) >= 4000
            && BitConverter.ToUInt32(data, offset + 12) == test.Field<uint>("sessionEpoch"))
            test.hostPrecrashRoster = Subarray(data, offset, count);
        if (count < 104 || data[offset + 4] != 0x0E
            || data[offset + 5] != 7 || test.hostRestoreChunkDropped) return true;
        test.hostRestoreChunkDropped = true;
        test.Log("TEST DROP first host continuation chunk");
        return false;
    }

    public static bool DropHostRestoreAcknowledgement(byte[] __0)
    {
        byte[] packet = __0;
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role == "A" || test.mod == null || !test.Field<bool>("clientHostResumeRequired")
            || packet[6] != 2 || test.hostRestoreAckDropped) return true;
        test.hostRestoreAckDropped = true;
        test.Log("TEST DROP first host continuation acknowledgement");
        return false;
    }

    private static float NativeCheckpointKills()
    {
        GameStatsManager stats = GameStatsManager.Instance;
        GameStats current = (GameStats)typeof(GameStatsManager).GetField("m_sessionStats", Hidden).GetValue(stats);
        GameStats previous = (GameStats)typeof(GameStatsManager).GetField("m_savedSessionStats", Hidden).GetValue(stats);
        return (current != null ? current.GetStatValue(TrackedStats.ENEMIES_KILLED) : 0f)
            + (previous != null ? previous.GetStatValue(TrackedStats.ENEMIES_KILLED) : 0f);
    }

    private IEnumerator HostCheckpointHandoff(string from, string to, string stage)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (role == from)
        {
            Gun gun = FindOwnedEquipment(5) as Gun;
            Check(gun != null && player.ForceDropGun(gun) != null, stage + " drops the actual owned AWP");
        }
        if (failed) yield break;
        yield return ShareEquipmentFixture(from, stage, 5);
        if (failed) yield break;
        object entry = SharedEquipmentFixture(5);
        int id = Value<int>(entry, "netId");
        yield return MoveEquipmentClaimant(to, Value<Vector2>(entry, "position"), stage);
        if (failed) yield break;
        if (role == to) Value<PickupObject>(entry, "pickup").Pickup(player);
        yield return WaitForEquipmentGrant(stage, id, 5);
        if (failed) yield break;
        Check((FindOwnedEquipment(5) != null) == (role == to), stage + " has exactly one native AWP owner");
        if (stage == "host-later-share")
        {
            object outcome = Map("pickupOutcomes")[id];
            byte[] old = (byte[])InvokeEquipment("WrapRunPacket", Value<byte[]>(outcome, "packet"));
            File.WriteAllBytes(Path.Combine(directory, "host-late-old-transaction.bin"), old);
        }
    }

    private IEnumerator RunHostContinuationScenario()
    {
        if (HostContinuationTest)
        {
            yield return EnterHostContinuationMenu();
            if (!failed) yield return VerifyHostContinuation();
            yield break;
        }
        yield return RunFoyerScenario();
        if (failed) yield break;
        if (role == "A")
        {
            yield return WaitFor("first-floor coherent checkpoint", delegate
            {
                object checkpoint = Field<object>("availableHostCheckpoint");
                return checkpoint != null && Value<int>(Value<object>(checkpoint, "floor"), "generation") == 1
                    && Value<IDictionary>(checkpoint, "players").Count == 4;
            }, 15f);
            if (failed) yield break;
        }
        yield return BossBarrier("host-first-checkpoint");
        yield return RunCombatScenario();
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        int slot = Field<byte>("mySlot");
        int[] extraGuns = new int[] { 38, 14, 15, 56 };
        Gun extra = player.inventory.AddGunToInventory(PickupObjectDatabase.GetById(extraGuns[slot]) as Gun, true);
        Check(extra != null, "checkpoint fixture gives each character a distinct native extra gun");
        if (failed) yield break;
        PickupObject passive = UnityEngine.Object.Instantiate(EquipmentTemplate(2).gameObject,
            player.CenterPosition, Quaternion.identity).GetComponent<PickupObject>();
        passive.Pickup(player);
        player.RemoveAllActiveItems();
        PlayerItem active = UnityEngine.Object.Instantiate(EquipmentTemplate(3).gameObject,
            player.CenterPosition, Quaternion.identity).GetComponent<PlayerItem>();
        active.ForceAsExtant = true;
        active.Pickup(player);
        active.CurrentDamageCooldown = 37f + slot; active.CurrentRoomCooldown = 2; active.CurrentTimeCooldown = 0f;
        active.numberOfUses = 3;
        player.carriedConsumables.Currency = 37 + slot; player.carriedConsumables.KeyBullets = 4 + slot;
        player.Blanks = 1; player.healthHaver.Armor = 0f; player.healthHaver.ForceSetCurrentHealth(2f);
        player.healthHaver.IsVulnerable = true;
        player.healthHaver.ApplyDamage(0.5f, Vector2.zero, "host-checkpoint-fixture", CoreDamageTypes.None,
            DamageCategory.Normal, true, null, true);
        extra.ammo = 17 + slot; extra.ClipShotsRemaining = 2;
        if (role == "A")
        {
            Gun gift = player.inventory.AddGunToInventory(PickupObjectDatabase.GetById(5) as Gun, false);
            gift.ammo = 9; gift.ClipShotsRemaining = 1;
        }
        yield return BossBarrier("host-inventory-prepared");
        yield return HostCheckpointHandoff("A", "B", "host-before-share");
        if (failed) yield break;
        yield return WaitFor("pre-checkpoint damage-taken reports arrive", delegate
        {
            for (int i = 0; i < 4; i++)
                if (Map("runStats")[i] == null || Value<double>(Map("runStats")[i], "damageTaken") < 0.5d) return false;
            return true;
        }, 15f);
        if (failed) yield break;

        ElevatorDepartureController elevator = FindRunElevator();
        Check(elevator != null && elevator.spawnTransform != null, "checkpoint test uses an actual departure elevator");
        if (failed) yield break;
        player.ClearInputOverride("etgm-four-test");
        player.WarpToPoint((Vector2)elevator.spawnTransform.position
            + new Vector2((slot % 2) * 0.8f - 0.4f, (slot / 2) * 0.6f - 0.3f), false, true);
        yield return BossBarrier("host-checkpoint-aboard");
        if (role == "A")
        {
            yield return WaitFor("checkpoint awaits the deliberately missing D snapshot", delegate
            {
                object barrier = Field<object>("hostCheckpointBarrier");
                return barrier != null && Value<bool>(barrier, "capturing")
                    && Value<IDictionary>(barrier, "players").Count < 4;
            }, 20f);
            if (failed) yield break;
            Check(Value<int>(Value<object>(Field<object>("availableHostCheckpoint"), "floor"), "generation") == 1
                && GameManager.Instance.IsLoadingLevel,
                "native delayed loading can wait for snapshots without publishing a partial replacement");
        }
        yield return WaitFor("the four-person checkpoint barrier completes the native second-floor load", delegate
        {
            return RoutesFloorReady(2, GlobalDungeonData.ValidTilesets.GUNGEON);
        }, 90f);
        if (failed) yield break;
        player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");
        Vector2 formation;
        Check(FindFormationSpot(slot, out formation), "checkpoint floor has an open formation cell");
        player.WarpToPoint(formation, false, true);
        yield return BossBarrier("host-checkpoint-arrived");
        if (role == "A")
        {
            yield return WaitFor("the complete four-player second-floor checkpoint is atomically published", delegate
            {
                object checkpoint = Field<object>("availableHostCheckpoint");
                return checkpoint != null && Value<int>(Value<object>(checkpoint, "floor"), "generation") == 2
                    && Value<IDictionary>(checkpoint, "players").Count == 4
                    && Field<long>("hostCheckpointWrites") == 2;
            }, 15f);
            if (failed) yield break;
            File.Copy(Field<string>("hostCheckpointPath"), Path.Combine(directory, "checkpoint-before-crash.bin"));
        }
        if (role == "D") Check(hostCheckpointUploadDrops > 0, "D actually loses its snapshot chunks before retrying");
        yield return BossBarrier("host-checkpoint-published");
        yield return YieldUnscaled(1f);
        File.WriteAllBytes(Path.Combine(directory, "host-inventory-at-checkpoint.bin"), ReconnectInventory());
        File.WriteAllText(Path.Combine(directory, "host-checkpoint-before.tsv"),
            "slot\tcharacter\tepoch\tkills\tlayout\n" + slot + "\t" + (int)player.characterIdentity
            + "\t" + Field<uint>("sessionEpoch") + "\t" + Number(NativeCheckpointKills())
            + "\t" + ReconnectStatic("CheckpointLayoutHash") + "\n");
        WriteState("host-checkpoint-original");
        yield return Capture("host-checkpoint-original");
        yield return BossBarrier("host-original-saved");

        yield return HostCheckpointHandoff("B", "C", "host-later-share");
        if (failed) yield break;
        player.carriedConsumables.Currency = 900 + slot;
        if (role != "A")
        {
            yield return WaitFor("the client journal really advances beyond the host checkpoint", delegate
            {
                object journal = Field<object>("availableClientJournal");
                return journal != null && Value<int>(Value<object>(journal, "inventory"), "currency") == 900 + slot;
            }, 12f);
            if (failed) yield break;
        }
        Check((FindOwnedEquipment(5) != null) == (role == "C"),
            "the later timeline has transferred the saved B weapon to C before the host crash");
        player.ClearInputOverride("etgm-four-test");
        yield return BossBarrier("host-later-journals-ready");
        if (role == "A")
        {
            typeof(EtgMultiplayerPlugin).GetField("rosterRevision", Hidden).SetValue(mod, 4000u);
            InvokeEquipment("BroadcastRoster");
        }
        else
        {
            yield return WaitFor("the old host's high-revision roster arrives before interruption", delegate
            {
                return hostPrecrashRoster != null && Field<uint>("lastRosterRevision") >= 4000;
            }, 12f);
            if (failed) yield break;
        }
        if (role == "B")
        {
            hostRetainedEpoch = Field<uint>("sessionEpoch");
            hostRetainTransport = true;
        }
        yield return BossBarrier("host-roster-primed");
        if (failed) yield break;
        if (role == "A" || role == "C")
        {
            Mark("host-kill-ready");
            while (true) yield return null;
        }
        hostSurvivingPlayer = player;
        yield return WaitFor("the original host disappears after forced process termination", delegate
        {
            return Field<float>("sinceLastRx") >= 8f
                && Field<byte>("mySlot") == (role == "B" ? 1 : 0);
        }, 35f);
        if (failed) yield break;
        if (role == "B")
            Check(hostRetainedMaintenanceTicks > 0 && Field<bool>("hasRosterRevision")
                && Field<uint>("lastRosterRevision") >= 4000 && Map("peers").Count == 1,
                "B retains its old transport, assigned slot and high roster cache without timeout cleanup");
        else
            Check(!Field<bool>("hasRosterRevision") && Map("peers").Count == 0,
                "D still exercises the real timeout and cleared-cache recovery path");
        Check(player.healthHaver.PreventAllDamage && player.IsInputOverridden,
            "surviving clients wait under damage and input protection after the host disappears");
        Mark("host-down-observed");
        yield return VerifyHostContinuation();
    }

    private IEnumerator EnterHostContinuationMenu()
    {
        Check((role == "A" || role == "C") && Array.IndexOf(Environment.GetCommandLineArgs(), "-etgm-autohost") < 0
            && Array.IndexOf(Environment.GetCommandLineArgs(), "-etgm-connect") < 0,
            "the restarted process must use the real menu instead of CLI autoconnection");
        yield return WaitFor("host continuation main menu initializes", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        MainMenuFoyerController main = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        GameManager.Options.CurrentLanguage = StringTableManager.GungeonSupportedLanguages.CHINESE;
        main.UpdateMainMenuText();
        main.XboxLiveButton.DoClick();
        yield return WaitFor("host continuation title reveal", delegate
        {
            return (bool)typeof(MainMenuFoyerController).GetMethod("IsDioramaRevealed", Hidden)
                .Invoke(main, new object[] { false });
        }, 15f);
        if (failed) yield break;
        yield return YieldUnscaled(0.3f);
        if (Field<dfPanel>("networkMenu") == null || !Field<dfPanel>("networkMenu").IsVisible)
            main.XboxLiveButton.DoClick();
        string buttonName = role == "A" ? "networkContinueHostButton" : "networkReconnectButton";
        yield return WaitFor("native saved-run command becomes visible", delegate
        {
            dfButton button = Field<dfButton>(buttonName);
            return button != null && button.IsVisible && button.IsEnabled;
        }, 10f);
        if (failed) yield break;
        if (role == "A")
            Check(Field<object>("availableHostCheckpoint") != null
                && Field<dfLabel>("networkMenuStatus").Text.Contains("2"),
                "the host menu reads a valid previous file and discloses the second-floor checkpoint boundary");
        else
        {
            object journal = Field<object>("availableClientJournal");
            Check(journal != null && Value<int>(Value<object>(journal, "inventory"), "currency") == 902,
                "the restarted C process still has its newer local journal before host-authoritative restoration");
        }
        yield return CaptureNativeMenu(role == "A" ? "menu-host-continue" : "menu-host-client-rejoin");
        Field<dfButton>(buttonName).DoClick();
        Mark("host-menu-command");
    }

    private void CompareHostRestoredInventory()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        byte[] expectedBytes = File.ReadAllBytes(Path.Combine(directory, "host-inventory-at-checkpoint.bin"));
        object expected = ReconnectStatic("DecodeRecoveryInventory", expectedBytes);
        IList guns = Value<IList>(expected, "guns");
        bool clips = guns.Count == player.inventory.AllGuns.Count;
        for (int i = 0; i < Math.Min(guns.Count, player.inventory.AllGuns.Count); i++)
        {
            Gun gun = player.inventory.AllGuns[i];
            object state = Value<object>(guns[i], "state");
            bool allowed = gun.ClipShotsRemaining == Value<int>(state, "clip")
                || gun.ClipShotsRemaining == Math.Min(gun.ammo, gun.ClipCapacity);
            clips &= allowed;
            if (allowed) state.GetType().GetField("clip").SetValue(state, gun.ClipShotsRemaining);
        }
        expectedBytes = (byte[])ReconnectStatic("EncodeRecoveryInventory", expected);
        byte[] actual = ReconnectInventory();
        File.WriteAllBytes(Path.Combine(directory, "host-inventory-restored.bin"), actual);
        File.WriteAllBytes(Path.Combine(directory, "host-inventory-expected.bin"), expectedBytes);
        Check(clips && Convert.ToBase64String(expectedBytes) == Convert.ToBase64String(actual),
            "the actual native inventory returns to the coherent checkpoint, allowing only native magazine refill timing");
        Check((FindOwnedEquipment(5) != null) == (role == "B") && player.carriedConsumables.Currency < 900,
            "the saved B weapon and currency roll back together; the later C journal cannot duplicate that weapon");
    }

    private IEnumerator VerifyHostContinuation()
    {
        uint beforeEpoch = uint.Parse(File.ReadAllLines(Path.Combine(directory, "host-checkpoint-before.tsv"))[1].Split('\t')[2]);
        yield return WaitFor("host continuation restores this original slot and native floor", delegate
        {
            return RoutesFloorReady(2, GlobalDungeonData.ValidTilesets.GUNGEON)
                && Field<uint>("sessionEpoch") != beforeEpoch
                && (role == "A" ? Field<long>("hostContinuationRestores") == 1 && !Field<bool>("hostContinuationPending")
                    : Field<long>("clientHostResumeRestores") == 1 && !Field<bool>("clientHostResumeRequired"));
        }, 150f);
        if (failed) yield break;
        if (role == "B" || role == "D")
        {
            yield return WaitFor("a low-revision roster from the resumed host is accepted", delegate
            {
                return Field<bool>("hasRosterRevision")
                    && Field<uint>("lastRosterEpoch") == Field<uint>("sessionEpoch")
                    && Field<uint>("lastRosterRevision") < 4000;
            }, 12f);
            if (failed) yield break;
            uint revision = Field<uint>("lastRosterRevision");
            uint epoch = Field<uint>("lastRosterEpoch");
            int count = Map("remotePlayers").Count;
            InvokeHandlePacket(hostPrecrashRoster, Field<PeerHandle>("manualPeer"));
            Check(Field<uint>("lastRosterRevision") == revision && Field<uint>("lastRosterEpoch") == epoch
                && Map("remotePlayers").Count == count,
                "replaying the actual pre-crash high roster cannot poison the restored party");
            if (role == "B")
                Check(!hostRetainTransport && hostRetainedMaintenanceTicks > 0,
                    "accepting the new epoch releases the test-only expiry hold and resumes ordinary maintenance");
        }
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");
        if (role == "B" || role == "D")
            Check(player == hostSurvivingPlayer, "a still-running client keeps its native player while replacing checkpoint state");
        if (role != "A")
            Check(hostRestoreChunkDropped && hostRestoreAckDropped && Field<long>("clientRecoveryRestores") == 0,
                "missing restore chunks and confirmation retry without using or reapplying the later client journal");
        CompareHostRestoredInventory();
        string[] before = File.ReadAllLines(Path.Combine(directory, "host-checkpoint-before.tsv"))[1].Split('\t');
        Check(Field<byte>("mySlot") == byte.Parse(before[0]) && (int)player.characterIdentity == int.Parse(before[1])
            && NativeCheckpointKills() == float.Parse(before[3], CultureInfo.InvariantCulture)
            && (uint)ReconnectStatic("CheckpointLayoutHash") == uint.Parse(before[4], CultureInfo.InvariantCulture),
            "stable slot, character, native kill statistics and named-room layout survive the host process restart");
        if (failed) yield break;
        byte[] inventoryBeforeReplay = ReconnectInventory();
        if (role != "A")
            InvokeHandlePacket(File.ReadAllBytes(Path.Combine(directory, "host-late-old-transaction.bin")),
                Field<PeerHandle>("manualPeer"));
        Check(Convert.ToBase64String(inventoryBeforeReplay) == Convert.ToBase64String(ReconnectInventory()),
            "a delayed transaction from the crashed epoch cannot mutate the restored timeline");
        Vector2 formation;
        Check(FindFormationSpot(Field<byte>("mySlot"), out formation), "the restored player can leave the arrival elevator");
        player.WarpToPoint(formation, false, true);
        Mark("host-restored-formation");
        yield return WaitFor("all native menu restores reach their formation", delegate
        {
            return AllMarked("host-restored-formation");
        }, 120f);
        yield return WaitFor("restored peers have fresh positions and the previous cooperative statistics", delegate
        {
            return ReadyPlayers(2) && GhostVisualsReady() && Math.Abs(TotalDamage() - 60d) < 0.001d;
        }, 20f);
        if (failed) yield break;
        for (int slot = 0; slot < 4; slot++)
            Check(Value<double>(Map("runStats")[slot], "damageTaken") >= 0.5d,
                "native pre-checkpoint damage taken survives for slot " + slot);
        WriteState("host-restored");
        yield return Capture("host-restored");
        yield return BossBarrier("host-restored");
        yield return RunHostRestoredCombat();
        if (failed) yield break;
        yield return HostCheckpointHandoff("B", "D", "host-restored-share");
        if (failed) yield break;
        WriteState("host-resume-complete");
        yield return Capture("host-resume-complete");
        yield return BossBarrier("host-resume-complete");
    }

    private IEnumerator RunHostRestoredCombat()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (role == "C")
        {
            player.PostProcessProjectile += ObserveVisualShot;
            observeVisualFlight = true;
            FireVisualShot();
        }
        yield return WaitFor("a restored client's new bullet reaches all four processes", delegate
        {
            return role == "C" ? observedPlayerShot != null : VisibleTeammateShot(2) != null;
        }, 15f);
        if (failed) yield break;
        yield return YieldUnscaled(0.6f);
        yield return CheckPlayerShotPixels(2);
        yield return Capture("host-restored-bullet");
        yield return BossBarrier("host-restored-bullet");
        if (role == "C")
        {
            observeVisualFlight = false;
            player.PostProcessProjectile -= ObserveVisualShot;
            if (observedPlayerShot != null) UnityEngine.Object.Destroy(observedPlayerShot.gameObject);
            player.PostProcessProjectile += ObserveCombatProjectile;
        }
        yield return WaitFor("restored observation bullet retires", delegate
        {
            return role == "C" ? observedPlayerShot == null : VisibleTeammateShot(2) == null;
        }, 12f);
        if (failed) yield break;
        if (role == "A")
        {
            // Slot C is the shooter below, so the target is placed on a clear
            // cell a few units from C's restored formation spot.  The previous
            // spot (nearest cell to the room's centre) could sit a corridor wall
            // away, and a bullet fired at it dies on the wall: the client's
            // projectile never raises OnHitEnemy and the ledger never moves.
            Vector2 position;
            Check(FindTargetSpotNearShooter(2, out position),
                "host continuation combat target has a clear native ground cell near the shooter");
            if (failed) yield break;
            ownedCombatTarget = AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid(CombatEnemyGuid), position,
                GameManager.Instance.Dungeon.data.Entrance, false, AIActor.AwakenAnimationType.Default, false);
            ownedCombatTarget.enabled = false;
            if (ownedCombatTarget.behaviorSpeculator != null) ownedCombatTarget.behaviorSpeculator.enabled = false;
            if (ownedCombatTarget.aiShooter != null) ownedCombatTarget.aiShooter.enabled = false;
            ownedCombatTarget.State = AIActor.ActorState.Normal; ownedCombatTarget.IsGone = false;
            ownedCombatTarget.healthHaver.SetHealthMaximum(30f); ownedCombatTarget.healthHaver.ForceSetCurrentHealth(30f);
            ownedCombatTarget.healthHaver.PreventAllDamage = false; ownedCombatTarget.healthHaver.IsVulnerable = true;
            ownedCombatTarget.specRigidbody.enabled = ownedCombatTarget.specRigidbody.CollideWithOthers = true;
            ownedCombatTarget.specRigidbody.Reinitialize(); ownedCombatTarget.healthHaver.Update();
        }
        yield return WaitFor("the continued host spawns a fresh authoritative combat target", delegate
        {
            return FindCombatTarget() != null;
        }, 15f);
        if (failed) yield break;
        yield return BossBarrier("host-new-combat-ready");
        if (role == "C") yield return FireCombatShot(FindCombatTarget(), 6f);
        yield return WaitFor("new damage after host continuation advances the existing ledger exactly once", delegate
        {
            return Math.Abs(TotalDamage() - 66d) < 0.001d;
        }, 20f);
        if (failed) yield break;
        yield return BossBarrier("host-new-combat-complete");
        if (role == "A" && ownedCombatTarget != null) UnityEngine.Object.Destroy(ownedCombatTarget.gameObject);
        yield return WaitFor("the post-resume combat fixture retires", delegate { return FindCombatTarget() == null; }, 12f);
    }
}
