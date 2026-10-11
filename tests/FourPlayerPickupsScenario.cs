using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private IDictionary PickupRegistryById()
    {
        return (IDictionary)typeof(EtgMultiplayerPlugin).GetField("netPickupsById", Hidden).GetValue(mod);
    }

    private object FirstSharedPickup()
    {
        IDictionary registry = PickupRegistryById();
        foreach (DictionaryEntry entry in registry)
        {
            object pickup = entry.Value.GetType().GetField("pickup").GetValue(entry.Value);
            if (pickup != null) return entry.Value;
        }
        return null;
    }

    private Gun FirstSharedGun()
    {
        object entry = FirstSharedPickup();
        return entry == null ? null : (Gun)entry.GetType().GetField("pickup").GetValue(entry);
    }

    private bool PlayerHasGunWithId(PlayerController player, int pickupId)
    {
        List<Gun> guns = player.inventory.AllGuns;
        for (int i = 0; i < guns.Count; i++)
            if (guns[i] != null && guns[i].PickupObjectId == pickupId) return true;
        return false;
    }

    private void WritePickupStage(string stage, Gun shared, int netId)
    {
        string path = Path.Combine(directory, stage + ".tsv");
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        using (StreamWriter file = new StreamWriter(path, false, Encoding.UTF8))
        {
            file.WriteLine("role\tslot\tnetId\tpickupId\tx\ty\tfloor\townerHasGun\tammo");
            file.WriteLine(role + "\t" + Field<byte>("mySlot") + "\t" + netId
                + "\t" + (shared != null ? shared.PickupObjectId.ToString(CultureInfo.InvariantCulture) : "-")
                + "\t" + (shared != null ? shared.transform.position.x.ToString("0.##", CultureInfo.InvariantCulture) : "0")
                + "\t" + (shared != null ? shared.transform.position.y.ToString("0.##", CultureInfo.InvariantCulture) : "0")
                + "\t" + Field<int>(role == "A" ? "hostFloorCounter" : "myFloor")
                + "\t" + (shared != null && player != null && PlayerHasGunWithId(player, shared.PickupObjectId))
                + "\t" + (shared != null ? shared.ammo : -1));
        }
    }

    private static Gun FindDroppableGunTemplate()
    {
        foreach (PickupObject obj in PickupObjectDatabase.Instance.Objects)
        {
            Gun gun = obj as Gun;
            if (gun == null || !gun.CanBeDropped || gun.PreventStartingOwnerFromDropping) continue;
            if (gun.quality == PickupObject.ItemQuality.EXCLUDED) continue;
            return gun;
        }
        return null;
    }

    // R7.1: the pickup scenario has no soak loop, so its workload windows are sampled from a
    // lightweight tick (rows come from the same real sources as the soak: native alive counts,
    // mod pickups registry, packets/bytes, shots).
    private void SamplePickupWorkloadTick()
    {
        if (Time.unscaledTime - stutterPickupSampleAt < 0.25f) return;
        stutterPickupSampleAt = Time.unscaledTime;
        int floorEnemies = CountOf("enemyStates");
        int roomEnemies = stutterRoom != null
            ? StutterFixtureAccounting.LiveEnemies(stutterRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All))
            : 0;
        AccumulateWorkloadSample(floorEnemies, floorEnemies, roomEnemies, LiveBulletCount());
    }

    // P2-4（H3）：主机扣住认领 ⇒ 认领者倒地 ⇒ 放开 ⇒ 结果必须**排队重试**（`pickupOutcomeWaits` 增长、
    // 结果仍在册）⇒ 队友救起 ⇒ 枪**真的进背包**（奖励没丢）。用的是生命周期场景那条真实倒地/救援路径。
    private IEnumerator VerifyDeferredPickupOutcomeSurvivesDowning(int netId, int pickupId)
    {
        if (role == "A")
        {
            // 倒地走**原生弹丸**这条真实因果：需要一个（不动、不开枪的）敌弹来源，与 routes/vitals 两档同一手法。
            SpawnRoutesIncomingEnemy();
            Log("P24-HOLD armed netId=" + netId);
        }
        if (role == "B")
        {
            // 认领者端先扣住**自己要收到的那条权威移除**：它会在认领之后一两帧内到达，被扣住留到倒地之后再重放。
            pickupRemovalHoldUntil = Time.unscaledTime + 60f;
            Log("P24-HOLD removal hold armed netId=" + netId);
        }
        // 用**不摆队形**的那条倒地路径：认领者必须留在拾取物旁边，主机的"认领者在够得着的范围内"
        // 复核才会通过（`ClaimIsInReach`），否则授权根本不会发生。
        yield return DownLifePlayerWhileMissing("B", 1, "p24-down");
        if (failed) yield break;
        if (role == "B")
            // 只断言"前置此刻确实不满足"（倒地）；权威移除还没到，`pickupOutcomes` 此刻为空是正常的。
            Check(Field<bool>("localDowned"),
                "the claiming client is really down while its claim is in flight (downed="
                    + Field<bool>("localDowned") + " claimSentAt="
                    + PickupClaimSentAt(netId).ToString("0.00") + ")");
        long waitsBefore = Field<long>("pickupOutcomeWaits");
        if (role == "B")
        {
            // 现在把那条迟到的权威移除交给产品：此时前置不满足 ⇒ 结果必须**排队重试**。
            ReplayHeldPickupRemoval();
            yield return WaitFor("the outcome is re-queued instead of dropped", delegate
            {
                return Field<long>("pickupOutcomeWaits") > waitsBefore;
            }, 20f);
            if (failed) yield break;
            CheckProduct(Field<long>("pickupOutcomeWaits") > waitsBefore,
                "a won-but-not-collectable pickup is re-queued, not dropped (waits="
                    + Field<long>("pickupOutcomeWaits") + " before=" + waitsBefore + " peak="
                    + Field<long>("pickupOutcomeWaitPeak") + ")");
        }
        // 救起来：条件满足之后那条结果必须**真的完成**。救援键注入钩子默认只在 lifecycle/reconnect 档生效，
        // 这里显式打开（`InjectedRescueAction`），用完关掉。
        if (role == "A") rescueInputArmed = true;
        yield return RescueLifePlayer("A", "B", "p24-rescue");
        if (role == "A") rescueInputArmed = false;
        if (failed) yield break;
        yield return WaitFor("the deferred reward really lands after the rescue", delegate
        {
            return role != "B" || FindOwnedEquipment(pickupId) != null;
        }, 25f);
        if (failed) yield break;
        if (role == "B")
            CheckProduct(FindOwnedEquipment(pickupId) != null,
                "the reward that waited through the downing is in the inventory after the rescue ("
                    + "waits=" + Field<long>("pickupOutcomeWaits") + " peak="
                    + Field<long>("pickupOutcomeWaitPeak") + ")");
        Log("P24-RESULT role=" + role + " waits=" + Field<long>("pickupOutcomeWaits")
            + " peak=" + Field<long>("pickupOutcomeWaitPeak") + " held=" + pickupRemovalHeld
            + " owned=" + (role == "B" ? (FindOwnedEquipment(pickupId) != null).ToString() : "-"));
    }

    private IEnumerator RunPickupsScenario()
    {
        yield return WaitFor("main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        Screen.SetResolution(960, 540, false);
        MainMenuFoyerController mainMenu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        typeof(MainMenuFoyerController).GetMethod("NewGameInternal", Hidden).Invoke(mainMenu, null);
        yield return WaitFor("character selector", delegate
        {
            return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 20f);
        if (failed) yield break;

        string character = Characters[Array.IndexOf(Roles, role)];
        FoyerCharacterSelectFlag selected = null;
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag.CharacterPrefabPath == character && !flag.IsAlternateCostume && flag.CanBeSelected())
            { selected = flag; break; }
        Check(selected != null, "requested base character is selectable: " + character);
        if (failed) yield break;
        Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, selected));
        yield return WaitFor("local player", delegate
        {
            return GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 15f);
        if (failed) yield break;
        GameManager.Instance.PrimaryPlayer.SetInputOverride("etgm-four-test");
        Mark("selected");
        yield return WaitFor("all four character selections", delegate { return AllMarked("selected"); }, 150f);
        if (failed) yield break;
        yield return WaitFor("three remote players in foyer", delegate { return ReadyPlayers(0); }, 30f);
        if (failed) yield break;
        GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-four-test");
        if (role == "A")
        {
            GameManager.Instance.InitializeForRunWithSeed(438270);
            Invoke("OnSessionStartPressed");
        }

        yield return WaitFor("floor 1", delegate
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsFoyer || gm.IsLoadingLevel || gm.PrimaryPlayer == null || gm.Dungeon == null
                || gm.Dungeon.data == null || gm.PrimaryPlayer.specRigidbody == null) return false;
            PlayerController player = gm.PrimaryPlayer;
            if (player.IsFalling || player.CurrentInputState != PlayerInputState.AllInput
                || player.IsInputOverridden || player.CurrentRoom == null
                || !gm.Dungeon.data.rooms.Contains(player.CurrentRoom)) return false;
            if (Field<int>(role == "A" ? "hostFloorCounter" : "myFloor") != 1) return false;
            return gm.Dungeon.tileIndices.tilesetId == GlobalDungeonData.ValidTilesets.CASTLEGEON;
        }, 60f);
        if (failed) yield break;
        PlayerController localPlayer = GameManager.Instance.PrimaryPlayer;
        localPlayer.SetInputOverride("etgm-four-test");
        byte slot = Field<byte>("mySlot");
        Vector2 spot;
        Check(FindFormationSpot(slot, out spot), "formation has a distinct valid ground cell");
        if (failed) yield break;
        localPlayer.WarpToPoint(spot, false, true);
        localPlayer.specRigidbody.Velocity = Vector2.zero;
        Mark("entrance-moved");
        yield return WaitFor("all entrance moves", delegate { return AllMarked("entrance-moved"); }, 30f);
        if (failed) yield break;

        // ---- phase 1: a private drop is explicitly published by its owner ----
        Gun dropped = null;
        if (role == "A")
        {
            // starting guns refuse to be dropped, so the host first acquires a
            // disposable database gun and shares that one
            Gun template = FindDroppableGunTemplate();
            Check(template != null, "a droppable gun template exists in the database");
            if (!failed)
            {
                Gun ground = UnityEngine.Object.Instantiate(template.gameObject).GetComponent<Gun>();
                ground.Pickup(localPlayer);
                Gun acquired = localPlayer.CurrentGun;
                Check(acquired != null && acquired != ground && localPlayer.inventory.AllGuns.Contains(acquired),
                    "the fixture drops the native inventory clone");
                if (failed) yield break;
                acquired.ammo = 17;
                acquired.ClipShotsRemaining = 2;
                acquired.transform.position = localPlayer.CenterPosition;
                dropped = acquired;
                Check(localPlayer.ForceDropGun(dropped) != null, "the host drops the acquired gun");
            }
        }
        Mark("drop-requested");
        yield return WaitFor("all drop requests", delegate { return AllMarked("drop-requested"); }, 20f);
        if (failed) yield break;
        yield return ShareEquipmentFixture("A", "first-share");
        if (failed) yield break;
        yield return WaitFor("one shared ground entity on every process", delegate
        {
            IDictionary registry = PickupRegistryById();
            return registry.Count == 1 && FirstSharedGun() != null;
        }, 30f);
        if (failed) yield break;
        Gun shared1 = FirstSharedGun();
        int netId1 = (int)FirstSharedPickup().GetType().GetField("netId").GetValue(FirstSharedPickup());
        int droppedId = shared1.PickupObjectId;
        Check(droppedId >= 0 && PickupObjectDatabase.GetById(droppedId) is Gun,
            "the shared entity resolves to a real pickup id (including id zero)");
        if (failed) yield break;
        WritePickupStage("pickup1", shared1, netId1);
        Mark("shared-1");
        yield return WaitFor("all shared-1 checkpoints", delegate { return AllMarked("shared-1"); }, 30f);
        if (failed) yield break;

        // ---- phase 2: a client claims it; exactly one player ends up owning it ----
        yield return MoveEquipmentClaimant("B", shared1.transform.position, "first-claim");
        if (failed) yield break;
        if (role == "B")
        {
            shared1.Pickup(localPlayer); // prefix converts this into a network claim
        }
        Mark("claim-sent");
        yield return WaitFor("all claim acknowledgements", delegate { return AllMarked("claim-sent"); }, 20f);
        if (failed) yield break;
        // ---- P2-4（H3）定向反例：认领到达时认领者**恰好倒地** ⇒ 奖励被排队重试，而不是永久消失 ----
        if (PickupOutcomeCounterArmed())
        {
            yield return VerifyDeferredPickupOutcomeSurvivesDowning(netId1, droppedId);
            if (failed) yield break;
        }
        yield return WaitFor("the claimed gun left every ground", delegate
        {
            return PickupRegistryById().Count == 0 && Map("pickupOutcomes").Contains(netId1)
                && (role != "B" || FindOwnedEquipment(droppedId) != null);
        }, 30f);
        if (failed) yield break;
        if (role == "B")
        {
            Gun owned = FindOwnedEquipment(droppedId) as Gun;
            Check(owned != null && owned.ammo == 17 && owned.ClipShotsRemaining == 2,
                "the client receives the exact native ammo and clip state");
        }
        CheckPickupReplay(netId1, droppedId);
        if (failed) yield break;
        Check(role == "B" ? PlayerHasGunWithId(localPlayer, droppedId)
            : !PlayerHasGunWithId(localPlayer, droppedId),
            role == "B" ? "the claiming client owns the shared gun"
                : "non-claiming processes never gain the shared gun");
        if (failed) yield break;
        Mark("claimed");
        yield return WaitFor("all claimed checkpoints", delegate { return AllMarked("claimed"); }, 30f);
        if (failed) yield break;

        // ---- phase 3: the client re-drops it; the host picks it up again ----
        if (role == "B")
        {
            Gun toDrop = null;
            List<Gun> guns = localPlayer.inventory.AllGuns;
            for (int i = 0; i < guns.Count; i++)
                if (guns[i] != null && guns[i].PickupObjectId == droppedId) toDrop = guns[i];
            Check(toDrop != null, "the client still holds the gun for the re-drop");
            if (!failed) Check(localPlayer.ForceDropGun(toDrop) != null, "the client re-drops the shared gun");
        }
        Mark("redrop-requested");
        yield return WaitFor("all re-drop requests", delegate { return AllMarked("redrop-requested"); }, 20f);
        if (failed) yield break;
        yield return ShareEquipmentFixture("B", "client-redrop-share");
        if (failed) yield break;
        yield return WaitFor("the re-dropped gun is shared again", delegate
        {
            IDictionary registry = PickupRegistryById();
            return registry.Count == 1 && FirstSharedGun() != null
                && FirstSharedGun().PickupObjectId == droppedId;
        }, 30f);
        if (failed) yield break;
        Gun shared2 = FirstSharedGun();
        int netId2 = (int)FirstSharedPickup().GetType().GetField("netId").GetValue(FirstSharedPickup());
        WritePickupStage("pickup2", shared2, netId2);
        Mark("shared-2");
        yield return WaitFor("all shared-2 checkpoints", delegate { return AllMarked("shared-2"); }, 30f);
        if (failed) yield break;

        // ---- phase 4: the host acquires a client-dropped entity ----
        yield return MoveEquipmentClaimant("A", shared2.transform.position, "host-claim");
        if (failed) yield break;
        if (role == "A")
        {
            shared2.Pickup(localPlayer);
        }
        Mark("host-claim-sent");
        yield return WaitFor("all host claim acknowledgements", delegate { return AllMarked("host-claim-sent"); }, 20f);
        if (failed) yield break;
        yield return WaitFor("the gun left every ground again", delegate
        {
            return PickupRegistryById().Count == 0;
        }, 30f);
        if (failed) yield break;
        Check(role == "A" ? PlayerHasGunWithId(localPlayer, droppedId)
            : !PlayerHasGunWithId(localPlayer, droppedId),
            role == "A" ? "the host owns the client-dropped gun"
                : "the host-owned gun never appears on other processes");
        if (role == "A")
        {
            Gun owned = FindOwnedEquipment(droppedId) as Gun;
            Check(owned != null && owned.ammo == 17, "the return handoff does not refill ammunition");
        }
        if (failed) yield break;
        Mark("return-received");
        yield return WaitFor("all return receipts", delegate { return AllMarked("return-received"); }, 20f);
        if (failed) yield break;
        yield return RunAdditionalEquipmentChecks(droppedId);
        if (failed) yield break;
        Mark("pickups-complete");
        // R7.1: the window data this role collected is its own, so the verdict is written as
        // soon as this role's work is done.  Waiting for the peers first would lose the whole
        // report whenever another process is late - a run that measured real load would then
        // have nothing to show for it.
        ReportWorkloadVerdict((float)Math.Max(0.001, Time.realtimeSinceStartup - stutterStartAt));
        yield return WaitFor("all four completions", delegate { return AllMarked("pickups-complete"); }, 20f);
    }
}
