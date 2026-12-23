using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private bool equipmentFaults;
    private readonly HashSet<byte> droppedEquipmentIncoming = new HashSet<byte>();
    private readonly HashSet<byte> droppedEquipmentOutgoing = new HashSet<byte>();
    private readonly Dictionary<int, byte[]> receivedEquipmentOutcomes = new Dictionary<int, byte[]>();
    private int delayedEquipmentOutcome;
    private bool shareFixturePressed;
    private bool shareFixtureHeld;
    private bool droppedPublicShareSnapshot;

    private void InstallEquipmentTestHooks()
    {
        string scenario = Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario");
        equipmentFaults = scenario == "pickups" || scenario == "host-resume";
        if (!equipmentFaults) return;
        Harmony harmony = new Harmony("com.local.etg.multiplayer.fourtest.equipment");
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropEquipmentIncoming")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("SendTo", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropEquipmentOutgoing")));
        harmony.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "ReadShareKey"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("EquipmentShareInput")));
    }

    public static bool EquipmentShareInput(bool pressedThisFrame, ref bool __result)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !test.equipmentFaults) return true;
        __result = pressedThisFrame ? test.shareFixturePressed : test.shareFixtureHeld;
        return false;
    }

    public static bool DropEquipmentIncoming(byte[] data)
    {
        FourPlayerScenario scenario = activeScenario;
        if (scenario == null || !scenario.equipmentFaults || scenario.role == "A") return true;
        byte type = data[4];
        if (type == 0x53)
        {
            int id = BitConverter.ToInt32(data, 8);
            scenario.receivedEquipmentOutcomes[id] = (byte[])data.Clone();
            if (id == scenario.delayedEquipmentOutcome
                && (scenario.Field<int>("myFloor") < 2 || GameManager.Instance.IsLoadingLevel
                    || scenario.Field<object>("clientLoadingFloor") != null)) return false;
        }
        if (type == 0x51 && !scenario.droppedPublicShareSnapshot && new Guid(Subarray(data, 24, 16)) == Guid.Empty)
        {
            scenario.droppedPublicShareSnapshot = true;
            scenario.Log("TEST DROP first public sharing snapshot");
            return false;
        }
        if ((type == 0x51 || type == 0x53 || type == 0x56 || type == 0x59) && scenario.droppedEquipmentIncoming.Add(type))
        {
            scenario.Log("TEST DROP first equipment incoming type=" + type);
            return false;
        }
        return true;
    }

    public static bool DropEquipmentOutgoing(byte[] pkt)
    {
        FourPlayerScenario scenario = activeScenario;
        if (scenario == null || !scenario.equipmentFaults || scenario.role == "A") return true;
        // The inner type sits past the whole world envelope, exactly where the product looks
        // for it (WireProtocol.EnvelopeSize).  Reading it at a stale 12-byte offset meant no
        // outgoing drop/claim datagram was ever matched, so the fault plan silently injected
        // nothing on the client->host direction and the checks that need a lost request failed
        // with "the scenario actually dropped ..." instead of testing retries.
        int offset = pkt.Length >= WireProtocol.EnvelopeSize + 5 && pkt[4] == 0x0F
            ? WireProtocol.EnvelopeSize : 0;
        byte type = pkt[offset + 4];
        if ((type == 0x50 || type == 0x52 || type == 0x55 || type == 0x58) && scenario.droppedEquipmentOutgoing.Add(type))
        {
            scenario.Log("TEST DROP first equipment outgoing type=" + type);
            return false;
        }
        return true;
    }

    private object InvokeEquipment(string name, params object[] args)
    {
        return typeof(EtgMultiplayerPlugin).GetMethod(name, Hidden).Invoke(mod, args);
    }

    private static byte[] Subarray(byte[] packet, int offset, int length)
    {
        byte[] result = new byte[length];
        Array.Copy(packet, offset, result, 0, length);
        return result;
    }

    private object SharedEquipmentFixture(int pickupId)
    {
        if (pickupId < 0) return FirstSharedPickup();
        foreach (object entry in PickupRegistryById().Values)
            if (Value<int>(entry, "pickupObjectId") == pickupId) return entry;
        return null;
    }

    private IEnumerator ShareEquipmentFixture(string ownerRole, string stage, int pickupId = -1)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        string fixture = Path.Combine(root, stage + "-private.tsv");
        if (role == ownerRole)
        {
            yield return WaitFor(stage + " owner's private ground item", delegate
            {
                object candidate = SharedEquipmentFixture(pickupId);
                return candidate != null && Value<Guid>(candidate, "owner") == Field<Guid>("participantId")
                    && Value<PickupObject>(candidate, "pickup").gameObject.activeInHierarchy;
            }, 30f);
            if (failed) yield break;
            File.WriteAllText(fixture + ".tmp", Value<int>(SharedEquipmentFixture(pickupId), "netId").ToString(CultureInfo.InvariantCulture));
            File.Move(fixture + ".tmp", fixture);
        }
        yield return WaitFor(stage + " private fixture identity", delegate { return File.Exists(fixture); }, 30f);
        if (failed) yield break;
        int id = int.Parse(File.ReadAllText(fixture), CultureInfo.InvariantCulture);
        yield return BossBarrier(stage + "-private");
        yield return YieldUnscaled(1f);
        object entry = Map("netPickupsById")[id];
        PickupObject ground = entry != null ? Value<PickupObject>(entry, "pickup") : null;
        if (role == ownerRole)
            Check(entry != null && Value<Guid>(entry, "owner") == Field<Guid>("participantId")
                && ground != null && ground.gameObject.activeInHierarchy,
                stage + " only the owner can see and interact with the private ground item");
        else
            Check((ground == null || !ground.gameObject.activeInHierarchy) && !Map("pendingPickupSpawns").Contains(id)
                && !(bool)InvokeEquipment("RequestPickupSharing", id),
                stage + " other identities cannot see, queue or publish the private item");
        if (failed) yield break;
        if (stage == "first-share" || stage == "client-redrop-share") yield return Capture(stage + "-private");
        yield return BossBarrier(stage + "-privacy-checked");
        byte[] oldPrivate = null;
        if (role == ownerRole)
        {
            Vector2 position = Value<Vector2>(entry, "position");
            List<Vector2> cells = ClearCells(player.CurrentRoom);
            cells.Sort(delegate(Vector2 a, Vector2 b) { return (b - position).sqrMagnitude.CompareTo((a - position).sqrMagnitude); });
            Check(cells.Count > 0 && (cells[0] - position).sqrMagnitude > 25f, stage + " has a genuine out-of-reach native floor cell");
            if (failed) yield break;
            player.WarpToPoint(cells[0], false, true);
            player.ClearInputOverride("etgm-four-test");
            yield return null;
            Check(!(bool)InvokeEquipment("RequestPickupSharing", id) && Value<Guid>(entry, "owner") != Guid.Empty,
                stage + " the owner cannot publish from across the room");
            Vector2 offset = player.specRigidbody.GetUnitCenter(ColliderType.HitBox) - (Vector2)player.transform.position;
            player.WarpToPoint(position - offset + Vector2.down, false, true);
            player.specRigidbody.Velocity = Vector2.zero;
            oldPrivate = (byte[])typeof(EtgMultiplayerPlugin).GetMethod("BuildPickupMessage",
                BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] {
                    (byte)0x51, id, Value<object>(entry, "state"), position, Field<Guid>("participantId"), (byte)0 });
        }
        yield return BossBarrier(stage + "-near-owner");
        yield return YieldUnscaled(0.9f);
        if (role == ownerRole)
        {
            if (stage == "first-share") yield return Capture("first-share-command");
            shareFixturePressed = shareFixtureHeld = true;
            yield return null;
            shareFixturePressed = false;
            yield return YieldUnscaled(0.65f);
            Check(Field<bool>("shareKeyConsumed"), stage + " the normal update consumes the F sharing press");
            Check(!EtgMultiplayerPlugin.EquipmentDropAllowedPrefix(PickupObjectDatabase.GetById(38)),
                stage + " holding that F press cannot also trigger a native gun drop");
            shareFixtureHeld = false;
            yield return null;
            player.SetInputOverride("etgm-four-test");
        }
        yield return WaitFor(stage + " becomes one public entity", delegate
        {
            object item = Map("netPickupsById")[id];
            return item != null && Value<Guid>(item, "owner") == Guid.Empty
                && Value<PickupObject>(item, "pickup") != null && Value<PickupObject>(item, "pickup").gameObject.activeInHierarchy;
        }, 20f);
        if (failed) yield break;
        if (oldPrivate != null)
        {
            InvokeEquipment("HandlePickupSpawn", oldPrivate);
            Check(Value<Guid>(entry, "owner") == Guid.Empty && Value<PickupObject>(entry, "pickup").gameObject.activeInHierarchy,
                stage + " a late private snapshot cannot hide the published item again");
        }
        int matching = 0;
        foreach (object candidate in PickupRegistryById().Values)
            if (pickupId < 0 || Value<int>(candidate, "pickupObjectId") == pickupId) matching++;
        Check(matching == 1 && Value<int>(SharedEquipmentFixture(pickupId), "netId") == id,
            stage + " publication preserves the single original net id");
        yield return BossBarrier(stage + "-published");
    }

    private PickupObject FindOwnedEquipment(int pickupId)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        foreach (Gun gun in player.inventory.AllGuns)
            if (gun != null && gun.PickupObjectId == pickupId) return gun;
        foreach (PassiveItem passive in player.passiveItems)
            if (passive != null && passive.PickupObjectId == pickupId) return passive;
        foreach (PlayerItem active in player.activeItems)
            if (active != null && active.PickupObjectId == pickupId) return active;
        return null;
    }

    private IEnumerator MoveEquipmentClaimant(string who, Vector2 position, string stage)
    {
        if (role == who)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.WarpToPoint(position + new Vector2(0f, -0.5f), false, true);
            player.specRigidbody.Velocity = Vector2.zero;
        }
        Mark(stage + "-near");
        yield return WaitFor(stage + " all positions published", delegate { return AllMarked(stage + "-near"); }, 20f);
        float after = Time.unscaledTime + 0.8f;
        yield return WaitFor(stage + " host receives the interaction position",
            delegate { return Time.unscaledTime >= after; }, 3f);
    }

    private void CheckPickupReplay(int netId, int pickupId)
    {
        if (role == "A") return;
        object outcome = Map("pickupOutcomes")[netId];
        if (outcome == null) { Check(false, "a replay fixture has a committed result"); return; }
        PickupObject before = FindOwnedEquipment(pickupId);
        int ammo = before is Gun ? ((Gun)before).ammo : -1;
        byte[] result = Value<byte[]>(outcome, "packet");
        InvokeEquipment("HandlePickupRemove", result);
        byte[] late = (byte[])result.Clone();
        late[4] = 0x51;
        InvokeEquipment("HandlePickupSpawn", late);
        Check(!Map("netPickupsById").Contains(netId) && !Map("pendingPickupSpawns").Contains(netId),
            "a delayed spawn cannot resurrect granted equipment");
        PickupObject after = FindOwnedEquipment(pickupId);
        Check(before == after && (!(after is Gun) || ((Gun)after).ammo == ammo),
            "a duplicate outcome cannot grant twice or replenish an already owned gun");
    }

    private static PickupObject EquipmentTemplate(int kind)
    {
        foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
        {
            if (pickup == null || !pickup.CanBeDropped || pickup.PreventStartingOwnerFromDropping
                || pickup.quality == PickupObject.ItemQuality.EXCLUDED) continue;
            if (kind == 2 && pickup is NanomachinesItem) return pickup;
            PlayerItem active = pickup as PlayerItem;
            if (kind == 3 && active != null && !active.consumable && active.damageCooldown > 0f) return pickup;
        }
        return null;
    }

    private void WriteEquipmentResult(string stage, int netId, int pickupId)
    {
        object outcome = Map("pickupOutcomes")[netId];
        PickupObject owned = FindOwnedEquipment(pickupId);
        Gun gun = owned as Gun;
        PlayerItem active = owned as PlayerItem;
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, stage + "-inventory.tsv"), false, Encoding.UTF8))
        {
            file.WriteLine("role\tslot\twinner\tpickupId\towned\tammo\tclip\troomCooldown\tdamageCooldown");
            file.WriteLine(role + "\t" + Field<byte>("mySlot") + "\t" + Value<byte>(outcome, "slot")
                + "\t" + pickupId + "\t" + (owned != null ? 1 : 0)
                + "\t" + (gun != null ? gun.ammo : -1) + "\t" + (gun != null ? gun.ClipShotsRemaining : -1)
                + "\t" + (active != null ? active.CurrentRoomCooldown : -1)
                + "\t" + (active != null ? active.CurrentDamageCooldown.ToString("R", CultureInfo.InvariantCulture) : "-1"));
        }
    }

    private IEnumerator WaitForEquipmentGrant(string stage, int netId, int pickupId)
    {
        yield return WaitFor(stage + " authoritative result and native inventory", delegate
        {
            object outcome = Map("pickupOutcomes")[netId];
            if (outcome == null || Map("netPickupsById").Contains(netId)) return false;
            bool mine = Value<byte>(outcome, "slot") == Field<byte>("mySlot");
            return mine == (FindOwnedEquipment(pickupId) != null);
        }, 30f);
        if (failed) yield break;
        CheckPickupReplay(netId, pickupId);
        WriteEquipmentResult(stage, netId, pickupId);
        Mark(stage + "-received");
        yield return WaitFor(stage + " all native inventory checks", delegate { return AllMarked(stage + "-received"); }, 20f);
    }

    private IEnumerator RunAdditionalEquipmentChecks(int gunId)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (role == "A")
        {
            Gun gun = FindOwnedEquipment(gunId) as Gun;
            gun.ammo = 9;
            gun.ClipShotsRemaining = 1;
            gun.transform.position = player.CenterPosition;
            Check(player.ForceDropGun(gun) != null, "the host drops the nine-round race fixture");
        }
        yield return ShareEquipmentFixture("A", "race-share");
        if (failed) yield break;
        yield return WaitFor("race shared ground", delegate { return PickupRegistryById().Count == 1; }, 30f);
        if (failed) yield break;
        object race = FirstSharedPickup();
        int raceId = Value<int>(race, "netId");
        PickupObject racePickup = Value<PickupObject>(race, "pickup");
        yield return MoveEquipmentClaimant("B", racePickup.transform.position, "race-b");
        yield return MoveEquipmentClaimant("C", racePickup.transform.position, "race-c");
        if (failed) yield break;
        if (role == "B" || role == "C")
        {
            racePickup.Pickup(player);
            InvokeEquipment("SendPickupClaim", race);
        }
        yield return WaitForEquipmentGrant("race", raceId, gunId);
        if (failed) yield break;
        byte raceWinner = Value<byte>(Map("pickupOutcomes")[raceId], "slot");
        Check(raceWinner == 1 || raceWinner == 2, "one of the two actual claimants wins the race");
        if (raceWinner == Field<byte>("mySlot"))
        {
            Gun owned = FindOwnedEquipment(gunId) as Gun;
            Check(owned != null && owned.ammo == 9, "racing for equipment never duplicates its ammunition");
        }
        yield return Capture("equipment-race");

        foreach (int kind in new int[] { 2, 3 })
        {
            string stage = kind == 2 ? "passive" : "active";
            string winnerRole = kind == 2 ? "C" : "D";
            if (role == "A")
            {
                PickupObject template = EquipmentTemplate(kind);
                Check(template != null, stage + " has a native droppable fixture");
                if (failed) yield break;
                PickupObject fixture = UnityEngine.Object.Instantiate(template.gameObject, player.CenterPosition,
                    Quaternion.identity).GetComponent<PickupObject>();
                PlayerItem active = fixture as PlayerItem;
                if (active != null) active.ForceAsExtant = true;
                fixture.Pickup(player);
                DebrisObject debris;
                if (kind == 2)
                {
                    debris = player.DropPassiveItem((PassiveItem)fixture);
                }
                else
                {
                    active.CurrentDamageCooldown = 37f;
                    active.CurrentRoomCooldown = 2;
                    active.CurrentTimeCooldown = 0f;
                    debris = player.DropActiveItem(active, 0f, false);
                }
                Check(debris != null, stage + " leaves its actual native inventory");
                if (debris != null) debris.ClearVelocity();
            }
            yield return ShareEquipmentFixture("A", stage + "-share");
            if (failed) yield break;
            yield return WaitFor(stage + " shared ground", delegate
            {
                return PickupRegistryById().Count == 1 && FirstSharedPickup() != null;
            }, 30f);
            if (failed) yield break;
            object entry = FirstSharedPickup();
            int netId = Value<int>(entry, "netId");
            PickupObject pickup = Value<PickupObject>(entry, "pickup");
            int pickupId = pickup.PickupObjectId;
            float armorBefore = player.healthHaver.Armor;
            yield return MoveEquipmentClaimant(winnerRole, pickup.transform.position, stage + "-claim");
            if (failed) yield break;
            if (role == winnerRole) pickup.Pickup(player);
            yield return WaitForEquipmentGrant(stage, netId, pickupId);
            if (failed) yield break;
            if (role == winnerRole && kind == 2)
                Check(player.healthHaver.Armor == armorBefore,
                    "shared passive acquisition does not repeat its initial armor reward");
            if (role == winnerRole && kind == 3)
            {
                PlayerItem received = FindOwnedEquipment(pickupId) as PlayerItem;
                Check(received != null && received.CurrentDamageCooldown == 37f && received.CurrentRoomCooldown == 2,
                    "shared active equipment preserves native damage and room cooldowns");
            }
        }
        if (failed) yield break;
        yield return RunOrdinaryPersonalReward();
        if (failed) yield break;
        yield return RunPersonalEquipmentReward();
        if (failed) yield break;
        yield return RunDuctTapeEquipmentGrant();
        if (failed) yield break;
        yield return RunCrossFloorEquipmentGrant();
        if (failed) yield break;
        if (role != "A")
            Check(droppedEquipmentIncoming.Contains(0x51) && droppedEquipmentIncoming.Contains(0x53)
                && droppedEquipmentOutgoing.Contains(0x55),
                "the scenario actually dropped first spawn, result and acknowledgement datagrams");
        if (role == "B")
            Check(droppedEquipmentOutgoing.Contains(0x50) && droppedEquipmentOutgoing.Contains(0x52)
                && droppedEquipmentIncoming.Contains(0x56) && Map("pendingDrops").Count == 0
                && droppedEquipmentOutgoing.Contains(0x58) && droppedEquipmentIncoming.Contains(0x59),
                "drop and claim retries recover lost requests and the host drop receipt");
    }

    private object PersonalConsumable(int pickupId)
    {
        foreach (object item in Map("netPickupsById").Values)
            if (Value<int>(item, "pickupObjectId") == pickupId
                && Value<Guid>(item, "owner") == Field<Guid>("participantId")
                && Value<PickupObject>(item, "pickup") != null
                && Value<PickupObject>(item, "pickup").gameObject.activeInHierarchy) return item;
        return null;
    }

    private IEnumerator RunOrdinaryPersonalReward()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        KeyBulletPickup key = null;
        foreach (PickupObject item in PickupObjectDatabase.Instance.Objects)
            if (item is KeyBulletPickup && !((KeyBulletPickup)item).IsRatKey) { key = (KeyBulletPickup)item; break; }
        Check(key != null, "ordinary personal reward uses a native key pickup");
        if (failed) yield break;
        int before = player.carriedConsumables.KeyBullets;
        if (role == "A")
        {
            List<Vector2> players = new List<Vector2> { player.CenterPosition };
            foreach (object peer in Map("remotePlayers").Values) players.Add(Value<Vector3>(peer, "netPos"));
            Vector2 point = Vector2.zero;
            float best = -1f;
            foreach (Vector2 cell in ClearCells(player.CurrentRoom))
            {
                float distance = float.MaxValue;
                foreach (Vector2 actor in players) distance = Mathf.Min(distance, (cell - actor).sqrMagnitude);
                if (distance > best) { best = distance; point = cell; }
            }
            Check(best > 16f, "the ordinary drop starts outside every player's automatic pickup range");
            if (failed) yield break;
            LootEngine.SpawnItem(key.gameObject, point, Vector2.zero, 0f, false, false, true);
        }
        yield return WaitFor("native ordinary loot becomes personal on all four processes", delegate
        {
            return PersonalConsumable(key.PickupObjectId) != null;
        }, 20f);
        if (failed) yield break;
        object reward = PersonalConsumable(key.PickupObjectId);
        int id = Value<int>(reward, "netId");
        Check(Map("netPickupsById").Count == (role == "A" ? 4 : 1),
            "each client receives only its own normal reward definition");
        foreach (object item in Map("netPickupsById").Values)
            if (Value<Guid>(item, "owner") != Field<Guid>("participantId"))
                Check(!Value<PickupObject>(item, "pickup").gameObject.activeInHierarchy,
                    "the host does not expose another player's ordinary reward");
        yield return Capture("ordinary-personal-reward");
        yield return BossBarrier("ordinary-private-rewards");
        PickupObject pickup = Value<PickupObject>(reward, "pickup");
        player.WarpToPoint(Value<Vector2>(reward, "position") + Vector2.down, false, true);
        yield return YieldUnscaled(0.8f);
        if (pickup != null) pickup.Pickup(player);
        yield return WaitFor("personal normal reward enters this player's native inventory", delegate
        {
            return player.carriedConsumables.KeyBullets == before + key.numberKeyBullets
                && Map("pickupOutcomes").Contains(id) && !Map("netPickupsById").Contains(id);
        }, 20f);
        if (failed) yield break;
        if (role != "A")
            InvokeEquipment("HandlePickupRemove", Value<byte[]>(Map("pickupOutcomes")[id], "packet"));
        Check(player.carriedConsumables.KeyBullets == before + key.numberKeyBullets,
            "a repeated personal consumable outcome does not add another key");
        File.WriteAllText(Path.Combine(directory, "ordinary-reward.tsv"),
            "slot\tnetId\tpickupId\tbefore\tafter\tamount\n" + Field<byte>("mySlot") + "\t" + id + "\t"
            + key.PickupObjectId + "\t" + before + "\t" + player.carriedConsumables.KeyBullets + "\t" + key.numberKeyBullets + "\n");
        yield return BossBarrier("ordinary-rewards-complete");
    }

    private IEnumerator RunPersonalEquipmentReward()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Gun template = null;
        foreach (PickupObject obj in PickupObjectDatabase.Instance.Objects)
            if (obj is Gun && obj.quality == PickupObject.ItemQuality.D
                && ((Gun)obj).CanBeDropped && !((Gun)obj).PreventStartingOwnerFromDropping)
            { template = (Gun)obj; break; }
        Check(template != null, "personal equipment reward uses a native D-quality gun");
        if (failed) yield break;
        int templateId = template.PickupObjectId;
        Vector2 spawnPoint = Vector2.zero;
        if (role == "A")
        {
            List<Vector2> players = new List<Vector2> { player.CenterPosition };
            foreach (object peer in Map("remotePlayers").Values) players.Add(Value<Vector3>(peer, "netPos"));
            float best = -1f;
            foreach (Vector2 cell in ClearCells(player.CurrentRoom))
            {
                float distance = float.MaxValue;
                foreach (Vector2 actor in players) distance = Mathf.Min(distance, (cell - actor).sqrMagnitude);
                if (distance > best) { best = distance; spawnPoint = cell; }
            }
            Check(best > 16f, "the personal equipment drop starts outside automatic pickup range");
            if (failed) yield break;
            LootEngine.SpawnItem(template.gameObject, spawnPoint, Vector2.zero, 0f, false, false, true);
        }
        yield return WaitFor("native equipment loot becomes four personal definitions", delegate
        {
            return Map("netPickupsById").Count == (role == "A" ? 4 : 1);
        }, 20f);
        if (failed) yield break;
        object reward = null;
        foreach (object item in Map("netPickupsById").Values)
            if (Value<Guid>(item, "owner") == Field<Guid>("participantId")) { reward = item; break; }
        Check(reward != null, "each process holds its own personal equipment definition");
        if (failed) yield break;
        int netId = Value<int>(reward, "netId");
        int myPickupId = Value<int>(reward, "pickupObjectId");
        if (role == "A")
        {
            IDictionary rolls = (IDictionary)typeof(EtgMultiplayerPlugin).GetField("personalRewardRolls", Hidden).GetValue(mod);
            Check(rolls.Count > 0, "the host recorded per-player independent reward rolls");
            if (failed) yield break;
            MethodInfo roll = typeof(EtgMultiplayerPlugin).GetMethod("RollPersonalRewardIdForTest");
            bool idempotent = true;
            int distinct = 0;
            List<int> rolled = new List<int>();
            foreach (DictionaryEntry token in rolls)
            {
                IDictionary slots = (IDictionary)token.Value;
                foreach (DictionaryEntry slotEntry in slots)
                {
                    int slotPickupId = (int)slotEntry.Value;
                    if (slotPickupId != templateId) distinct++;
                    rolled.Add(slotPickupId);
                    int replayed = (int)roll.Invoke(mod, new object[] { templateId, (byte)1,
                        (int)slotEntry.Key, (string)token.Key });
                    if (replayed != slotPickupId) idempotent = false;
                }
            }
            Log("PERSONAL ROLLS template=" + templateId + " rolled=[" + string.Join(",", rolled.ConvertAll(
                delegate(int v) { return v.ToString(); }).ToArray()) + "]");
            Check(rolled.Count >= 3, "all three client slots received an independent roll");
            Check(idempotent, "replaying a reward token never re-rolls its per-player draw");
        }
        PickupObject ground = Value<PickupObject>(reward, "pickup");
        player.WarpToPoint(Value<Vector2>(reward, "position") + Vector2.down, false, true);
        yield return YieldUnscaled(0.8f);
        if (ground != null) ground.Pickup(player);
        yield return WaitFor("the personal equipment reward enters this native inventory", delegate
        {
            return FindOwnedEquipment(myPickupId) != null
                && Map("pickupOutcomes").Contains(netId) && !Map("netPickupsById").Contains(netId);
        }, 20f);
        if (failed) yield break;
        Check(FindOwnedEquipment(myPickupId) != null, "each player owns exactly their own rolled equipment");
        File.WriteAllText(Path.Combine(directory, "personal-equipment.tsv"),
            "slot\tnetId\tpickupId\ttemplateId\towned\n" + Field<byte>("mySlot") + "\t" + netId + "\t"
            + myPickupId + "\t" + templateId + "\t" + (FindOwnedEquipment(myPickupId) != null ? 1 : 0) + "\n");
        yield return BossBarrier("personal-equipment-complete");
    }

    private IEnumerator RunDuctTapeEquipmentGrant()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        const int baseId = 15;
        const int mergeId = 56;
        if (role == "D")
        {
            // A duplicate base gun would only grant ammunition natively and
            // skip the volley rebuild, so remove any conflict first.
            Gun conflict = FindOwnedEquipment(baseId) as Gun;
            if (conflict != null)
            {
                player.inventory.RemoveGunFromInventory(conflict);
                UnityEngine.Object.Destroy(conflict.gameObject);
            }
        }
        if (role == "A")
        {
            Gun baseGun = player.inventory.AddGunToInventory(PickupObjectDatabase.GetById(baseId) as Gun, false);
            Check(baseGun != null, "the duct tape fixture creates the native base gun");
            if (failed) yield break;
            DuctTapeItem.DuctTapeGuns(PickupObjectDatabase.GetById(mergeId) as Gun, baseGun);
            Check(baseGun.DuctTapeMergedGunIDs != null && baseGun.DuctTapeMergedGunIDs.Count == 1
                && baseGun.DuctTapeMergedGunIDs[0] == mergeId, "the native merge records the merged gun id");
            if (failed) yield break;
            baseGun.ammo = 23;
            baseGun.ClipShotsRemaining = 4;
            baseGun.transform.position = player.CenterPosition;
            Check(player.ForceDropGun(baseGun) != null, "the host drops the duct-taped gun");
        }
        if (failed) yield break;
        yield return ShareEquipmentFixture("A", "ducttape-share", baseId);
        if (failed) yield break;
        yield return WaitFor("ducttape shared ground", delegate
        {
            return PickupRegistryById().Count == 1 && SharedEquipmentFixture(baseId) != null;
        }, 30f);
        if (failed) yield break;
        object entry = SharedEquipmentFixture(baseId);
        int netId = Value<int>(entry, "netId");
        PickupObject ground = Value<PickupObject>(entry, "pickup");
        Gun dropped = ground as Gun;
        Check(dropped != null && dropped.DuctTapeMergedGunIDs != null && dropped.DuctTapeMergedGunIDs.Count == 1
            && dropped.DuctTapeMergedGunIDs[0] == mergeId,
            "the shared ground entity carries the merged gun descriptor on every process");
        Check(dropped != null && dropped.RawSourceVolley != null && dropped.RawSourceVolley.projectiles.Count > 1,
            "the shared ground entity has the reconstructed multi-module volley");
        if (failed) yield break;
        yield return MoveEquipmentClaimant("D", ground.transform.position, "ducttape-claim");
        if (failed) yield break;
        if (role == "D") ground.Pickup(player);
        yield return WaitForEquipmentGrant("ducttape", netId, baseId);
        if (failed) yield break;
        if (role == "D")
        {
            Gun owned = FindOwnedEquipment(baseId) as Gun;
            Check(owned != null && owned.DuctTapeMergedGunIDs != null && owned.DuctTapeMergedGunIDs.Count == 1
                && owned.DuctTapeMergedGunIDs[0] == mergeId,
                "the claiming client receives the merged gun id list");
            Check(owned != null && owned.RawSourceVolley != null && owned.RawSourceVolley.projectiles.Count > 1,
                "the claiming client receives the merged volley modules");
            Check(owned != null && owned.ammo == 23, "the duct-taped transfer preserves ammunition");
        }
        yield return Capture("equipment-ducttape");
    }

    private IEnumerator RunCrossFloorEquipmentGrant()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        const int gunId = 38;
        if (role == "A")
        {
            Gun ground = UnityEngine.Object.Instantiate(PickupObjectDatabase.GetById(gunId).gameObject,
                player.CenterPosition, Quaternion.identity).GetComponent<Gun>();
            ground.Pickup(player);
            Gun gun = player.CurrentGun;
            gun.ammo = 11;
            gun.ClipShotsRemaining = 2;
            gun.transform.position = player.CenterPosition;
            Check(player.ForceDropGun(gun) != null, "the host drops the cross-floor grant fixture");
        }
        yield return ShareEquipmentFixture("A", "crossfloor-share");
        if (failed) yield break;
        yield return WaitFor("cross-floor shared ground", delegate { return PickupRegistryById().Count == 1; }, 30f);
        if (failed) yield break;
        object entry = FirstSharedPickup();
        int id = Value<int>(entry, "netId");
        PickupObject pickup = Value<PickupObject>(entry, "pickup");
        if (role == "C") delayedEquipmentOutcome = id;
        yield return MoveEquipmentClaimant("C", pickup.transform.position, "crossfloor-claim");
        if (failed) yield break;
        if (role == "C") pickup.Pickup(player);
        yield return WaitFor("host committed the deliberately delayed grant", delegate
        {
            if (role != "A") return File.Exists(Path.Combine(Path.Combine(root, "A"), "crossfloor-committed.ok"));
            if (!Map("pickupOutcomes").Contains(id)) return false;
            Mark("crossfloor-committed");
            return true;
        }, 20f);
        if (failed) yield break;
        if (role == "C") Check(FindOwnedEquipment(gunId) == null, "the delayed winner has not gained equipment prematurely");
        player.ClearInputOverride("etgm-four-test");
        Mark("crossfloor-load-ready");
        yield return WaitFor("all clients ready for the native transition",
            delegate { return AllMarked("crossfloor-load-ready"); }, 20f);
        if (failed) yield break;
        if (role == "A") GameManager.Instance.LoadNextLevel();
        yield return WaitFor("cross-floor native second floor", delegate
        {
            return RoutesFloorReady(2, GlobalDungeonData.ValidTilesets.GUNGEON);
        }, 60f);
        if (failed) yield break;
        delayedEquipmentOutcome = 0;
        player = GameManager.Instance.PrimaryPlayer;
        Vector2 spot;
        Check(FindFormationSpot(Field<byte>("mySlot"), out spot), "the next floor has a valid shared-equipment formation");
        if (failed) yield break;
        player.WarpToPoint(spot, false, true);
        player.SetInputOverride("etgm-four-test");
        yield return WaitForEquipmentGrant("crossfloor", id, gunId);
        if (failed) yield break;
        if (role == "C")
        {
            Gun owned = FindOwnedEquipment(gunId) as Gun;
            Check(owned != null && owned.ammo == 11, "the late grant survives native loading without loss or refill");
        }
        float positionsAfter = Time.unscaledTime + 0.4f;
        yield return WaitFor("four fresh post-transfer player poses", delegate
        {
            return ReadyPlayers(2) && GhostsMatch(positionsAfter);
        }, 15f);
        if (failed) yield break;
        Check(GhostVisualsReady(), "all three teammates render after the cross-floor equipment transfer");
        yield return Capture("equipment-floor2");
    }
}
