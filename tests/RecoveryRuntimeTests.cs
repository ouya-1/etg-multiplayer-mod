using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private static PickupObject RecoveryTestTemplate(bool passive)
    {
        foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
        {
            if (pickup == null || pickup.quality == PickupObject.ItemQuality.EXCLUDED) continue;
            if (passive && pickup is NanomachinesItem) return pickup;
            PlayerItem active = pickup as PlayerItem;
            if (!passive && active != null && !active.consumable && active.damageCooldown > 0f) return pickup;
        }
        return null;
    }

    private static object NewRecoveryObject(string name)
    {
        return Activator.CreateInstance(typeof(EtgMultiplayerPlugin).GetNestedType(name, BindingFlags.NonPublic), true);
    }

    private IEnumerator TestRecoveryInventory()
    {
        Dictionary<FieldInfo, object> fields = SaveLifeFields();
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        PlayerInputState input = player.CurrentInputState;
        object original = null, saved = null;
        byte[] encoded = null;
        int passiveId = -1, activeId = -1, modifierCount = 0;
        bool restored = false;
        try
        {
            try
            {
                original = PickupStaticCall("CaptureRecoveryInventory", player);
                SetField(mod, "sessionStarted", false);
                player.CurrentInputState = PlayerInputState.NoInput;
                player.inventory.DestroyAllGuns();
                player.RemoveAllPassiveItems();
                player.RemoveAllActiveItems();
                player.CharacterUsesRandomGuns = false;
                Gun gun = player.inventory.AddGunToInventory(PickupObjectDatabase.GetById(38) as Gun, true);
                DuctTapeItem.DuctTapeGuns(PickupObjectDatabase.GetById(5) as Gun, gun);
                PickupObject passive = UnityEngine.Object.Instantiate(RecoveryTestTemplate(true).gameObject,
                    player.CenterPosition, Quaternion.identity).GetComponent<PickupObject>();
                passiveId = passive.PickupObjectId;
                passive.Pickup(player);
                PlayerItem active = UnityEngine.Object.Instantiate(RecoveryTestTemplate(false).gameObject,
                    player.CenterPosition, Quaternion.identity).GetComponent<PlayerItem>();
                activeId = active.PickupObjectId;
                active.ForceAsExtant = true;
                active.Pickup(player);
                active.CurrentDamageCooldown = 37f;
                active.CurrentRoomCooldown = 2;
                active.CurrentTimeCooldown = 0f;
                active.numberOfUses = 3;
                player.ownerlessStatModifiers.Add(new StatModifier {
                    statToBoost = PlayerStats.StatType.Damage, modifyType = StatModifier.ModifyMethod.ADDITIVE, amount = 0.25f });
                modifierCount = player.ownerlessStatModifiers.Count;
                player.stats.RecalculateStats(player, false, false);
                gun.ammo = 17;
                gun.ClipShotsRemaining = 2;
                player.carriedConsumables.Currency = 37;
                player.carriedConsumables.KeyBullets = 4;
                player.Blanks = 1;
                player.healthHaver.ForceSetCurrentHealth(2f);
                player.healthHaver.Armor = 1f;
                saved = PickupStaticCall("CaptureRecoveryInventory", player);
                encoded = (byte[])PickupStaticCall("EncodeRecoveryInventory", saved);
                object decoded = PickupStaticCall("DecodeRecoveryInventory", encoded);
                Check(decoded != null && Convert.ToBase64String(encoded)
                    == Convert.ToBase64String((byte[])PickupStaticCall("EncodeRecoveryInventory", decoded)),
                    "recovery inventory has a bounded lossless codec including native merged-gun state");
                byte[] malformed = (byte[])encoded.Clone();
                Array.Copy(BitConverter.GetBytes(float.NaN), 0, malformed, 10, 4);
                Check(PickupStaticCall("DecodeRecoveryInventory", malformed) == null,
                    "non-finite saved health is rejected before native inventory mutation");
                malformed = new byte[encoded.Length - 1];
                Array.Copy(encoded, malformed, malformed.Length);
                Check(PickupStaticCall("DecodeRecoveryInventory", malformed) == null,
                    "a truncated recovery inventory is rejected atomically");
                malformed = (byte[])encoded.Clone();
                malformed[38] = 129; malformed[39] = 0;
                Check(PickupStaticCall("DecodeRecoveryInventory", malformed) == null,
                    "oversized saved equipment counts are rejected before allocating entries");
                object badAssets = PickupStaticCall("DecodeRecoveryInventory", encoded);
                IList guns = GateValue<IList>(badAssets, "guns");
                SetField(GateValue<object>(guns[0], "state"), "pickupId", 65535);
                bool rejected = false;
                try { Invoke("ApplyRecoveryInventory", player, badAssets); }
                catch (TargetInvocationException) { rejected = true; }
                Check(rejected && player.CurrentGun == gun && player.inventory.AllGuns.Count == 1,
                    "missing recovery assets are rejected before destroying the current inventory");
                TestRecoveryFileStorage(encoded);
                player.carriedConsumables.Currency = 1;
                player.carriedConsumables.KeyBullets = 0;
                player.Blanks = 5;
                player.healthHaver.Armor = 5;
                gun.ammo = 1;
                active.CurrentDamageCooldown = 0f;
                Invoke("ApplyRecoveryInventory", player, decoded);
                Check(player.inventory.AllGuns.Count == 1 && player.CurrentGun.PickupObjectId == 38
                    && player.CurrentGun.ammo == 17 && player.CurrentGun.ClipShotsRemaining == 2
                    && player.CurrentGun.DuctTapeMergedGunIDs.Count == 1 && player.CurrentGun.DuctTapeMergedGunIDs[0] == 5,
                    "native recovery restores the actual gun, duct-taped volley, ammunition and magazine");
                Check(player.passiveItems.Count == 1 && player.passiveItems[0].PickupObjectId == passiveId
                    && player.activeItems.Count == 1 && player.CurrentItem.PickupObjectId == activeId
                    && player.CurrentItem.CurrentDamageCooldown == 37f && player.CurrentItem.CurrentRoomCooldown == 2
                    && player.CurrentItem.numberOfUses == 3,
                    "native recovery restores passive ownership and the active item's cooldown and uses");
                Check(player.carriedConsumables.Currency == 37 && player.carriedConsumables.KeyBullets == 4
                    && player.Blanks == 1 && player.healthHaver.GetCurrentHealth() == 2f && player.healthHaver.Armor == 1f,
                    "recovery restores exact resources without repeating the passive's initial armor reward");
                Check(Convert.ToBase64String(encoded) == Convert.ToBase64String((byte[])PickupStaticCall(
                    "EncodeRecoveryInventory", PickupStaticCall("CaptureRecoveryInventory", player))),
                    "recovery preserves the complete native state including starting-gun acquisition history");
                Invoke("ApplyRecoveryInventory", player, decoded);
                Check(player.inventory.AllGuns.Count == 1 && player.passiveItems.Count == 1 && player.activeItems.Count == 1
                    && player.ownerlessStatModifiers.Count == modifierCount && player.healthHaver.Armor == 1f,
                    "reapplying a snapshot replaces inventory instead of duplicating equipment or ownerless stats");
                restored = true;
            }
            catch (Exception error) { Check(false, "native recovery fixture: " + error); }
            yield return null;
            yield return null;
            if (restored)
            {
                Check(player.CurrentGun != null && player.CurrentGun.ammo == 17 && player.CurrentGun.ClipShotsRemaining == 2
                    && player.passiveItems.Count == 1 && player.passiveItems[0].PickupObjectId == passiveId
                    && player.CurrentItem != null && player.CurrentItem.PickupObjectId == activeId
                    && player.CurrentItem.CurrentDamageCooldown == 37f && player.CurrentItem.CurrentRoomCooldown == 2
                    && player.healthHaver.Armor == 1f && player.Blanks == 1,
                    "restored ownership and cooldowns survive native Start and deferred destruction on following frames");
                Write("RECOVERY inventory bytes=" + encoded.Length + " gun=38+5 passive=" + passiveId + " active=" + activeId);
                TestRecoveryPreload(player, saved);
            }
        }
        finally
        {
            if (original != null)
            {
                try { Invoke("ApplyRecoveryInventory", player, original); }
                catch (Exception error) { Check(false, "original recovery fixture restoration: " + error); }
            }
            player.CurrentInputState = input;
            foreach (KeyValuePair<FieldInfo, object> pair in fields) pair.Key.SetValue(mod, pair.Value);
        }
    }

    private void TestRecoveryPreload(PlayerController player, object inventory)
    {
        Dictionary<FieldInfo, object> fields = SaveLifeFields();
        Dictionary<string, Hashtable> maps = SaveLifeMaps();
        foreach (string name in new string[] { "recoveryRuntimeEnabled", "clientRecoveryRequired",
            "clientRecoveryApplied", "clientRecoveryInventoryPrepared", "pendingClientJournal", "recoveryError" })
        {
            FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
            fields[field] = field.GetValue(mod);
        }
        FieldInfo locks = typeof(PlayerController).GetField("m_disableInput", Hidden);
        FieldInfo foyer = typeof(GameManager).GetField("m_isFoyer", Hidden);
        object savedFoyer = foyer.GetValue(GameManager.Instance);
        bool savedNoGun = player.inventory.ForceNoGun;
        object savedLocks = locks.GetValue(player);
        PlayerInputState savedInput = player.CurrentInputState;
        try
        {
            Guid identity = Guid.NewGuid(), host = Guid.NewGuid();
            SetField(mod, "recoveryRuntimeEnabled", true);
            SetField(mod, "clientRecoveryRequired", true);
            SetField(mod, "clientRecoveryApplied", false);
            SetField(mod, "clientRecoveryInventoryPrepared", false);
            SetField(mod, "participantId", identity);
            SetField(mod, "manualPeer", new IPEndPoint(IPAddress.Loopback, 7777));
            SetField(mod, "sessionStarted", true);
            SetField(mod, "sessionEpoch", 700u);
            SetField(mod, "mySlot", (byte)1);
            SetField(mod, "myFloor", 1);
            object hostPeer = NewRecoveryObject("Peer");
            SetField(hostPeer, "participantId", host);
            PickupMap("remotePlayers")[0] = hostPeer;
            object journal = NewRecoveryObject("ClientRecoveryJournal");
            SetField(journal, "identity", identity); SetField(journal, "host", host);
            SetField(journal, "epoch", 700u); SetField(journal, "slot", (byte)1);
            object preload = PickupStaticCall("DecodeRecoveryInventory", PickupStaticCall("EncodeRecoveryInventory", inventory));
            object extra = PickupStaticCall("CaptureRecoveryEquipment", PickupObjectDatabase.GetById(5));
            SetField(GateValue<object>(extra, "state"), "ammo", 9);
            GateValue<IList>(preload, "guns").Add(extra);
            SetField(preload, "selectedGun", 1);
            SetField(journal, "floor", 1); SetField(journal, "inventory", preload);
            SetField(mod, "pendingClientJournal", journal);
            locks.SetValue(player, new OverridableBool(false));
            player.CurrentInputState = PlayerInputState.AllInput;
            player.carriedConsumables.Currency = 1;
            Check((bool)Invoke("PrepareRecoveryForFloorLoad") && player.carriedConsumables.Currency == 1
                && !(bool)typeof(EtgMultiplayerPlugin).GetField("clientRecoveryInventoryPrepared", Hidden).GetValue(mod),
                "same-floor recovery defers inventory until after loading and cannot grant a floor refill");
            SetField(mod, "myFloor", 2);
            SetField(journal, "host", Guid.NewGuid());
            Check(!(bool)Invoke("PrepareRecoveryForFloorLoad") && player.carriedConsumables.Currency == 1,
                "pre-load recovery rejects a different host before mutating native inventory");
            SetField(journal, "host", host);
            foyer.SetValue(GameManager.Instance, true);
            Check(player.CurrentInputState == PlayerInputState.FoyerInputOnly
                && (bool)PickupStaticCall("NativePlayerInputReady", player),
                "native foyer-only input is a valid pre-load state without pretending it is full combat input");
            player.SetInputOverride("recovery-preload-native-intro");
            Check(!(bool)Invoke("PrepareRecoveryForFloorLoad") && player.carriedConsumables.Currency == 1,
                "pre-load recovery waits for the native character-selection input lock");
            player.ClearInputOverride("recovery-preload-native-intro");
            player.inventory.ForceNoGun = true;
            Check((bool)Invoke("PrepareRecoveryForFloorLoad") && player.carriedConsumables.Currency == 37
                && player.CurrentGun == null && player.inventory.GetTargetGunWithChange(0).PickupObjectId == 5
                && player.inventory.GetTargetGunWithChange(0).ammo == 9 && player.Blanks == 1,
                "cross-floor recovery restores the actual selected gun even while the native foyer hides it");
            Gun restored = player.inventory.GetTargetGunWithChange(0);
            player.Blanks = 4;
            Check((bool)Invoke("PrepareRecoveryForFloorLoad") && player.inventory.GetTargetGunWithChange(0) == restored
                && player.Blanks == 4,
                "repeated pre-load checks do not recreate inventory or undo later native replenishment");
            Invoke("ResetClientRecoveryForEpoch", 701u);
            Check(!(bool)typeof(EtgMultiplayerPlugin).GetField("clientRecoveryInventoryPrepared", Hidden).GetValue(mod),
                "a new run clears the pre-load recovery marker");
        }
        catch (Exception error) { Check(false, "pre-load recovery fixture: " + error); }
        finally
        {
            foyer.SetValue(GameManager.Instance, savedFoyer);
            player.inventory.ForceNoGun = savedNoGun;
            Invoke("ApplyRecoveryInventory", player, inventory);
            locks.SetValue(player, savedLocks);
            player.CurrentInputState = savedInput;
            RestoreLifeFixture(fields, maps);
        }
    }

    private void TestRecoveryFileStorage(byte[] payload)
    {
        string root = Path.Combine(BepInEx.Paths.GameRootPath, "multiplayer_mod/build/recovery-smoke");
        string file = Path.Combine(root, Guid.NewGuid().ToString("N") + ".bin");
        PickupStaticCall("WriteRecoveryFile", file, (byte)1, payload);
        byte[] loaded = (byte[])PickupStaticCall("ReadRecoveryFile", file, (byte)1);
        Check(loaded != null && Convert.ToBase64String(loaded) == Convert.ToBase64String(payload)
            && !File.Exists(file + ".tmp"), "recovery file is published with a checksum after its complete write");
        byte[] next = (byte[])payload.Clone();
        next[18] = 7;
        PickupStaticCall("WriteRecoveryFile", file, (byte)1, next);
        loaded = (byte[])PickupStaticCall("ReadRecoveryFile", file, (byte)1);
        byte[] backup = (byte[])PickupStaticCall("ReadRecoveryFile", file + ".bak", (byte)1);
        Check(loaded != null && Convert.ToBase64String(loaded) == Convert.ToBase64String(next)
            && backup != null && Convert.ToBase64String(backup) == Convert.ToBase64String(payload)
            && !File.Exists(file + ".tmp"), "atomic replacement retains the previous complete recovery file");
        Check(PickupStaticCall("ReadRecoveryFile", file, (byte)2) == null,
            "a different recovery file kind cannot be mistaken for player state");
        byte[] corrupt = (byte[])PickupStaticCall("PackRecoveryFile", (byte)1, payload);
        corrupt[corrupt.Length - 1] ^= 1;
        Check(PickupStaticCall("UnpackRecoveryFile", (byte)1, corrupt) == null,
            "corrupt recovery bytes cannot pass checksum validation");
        corrupt = (byte[])PickupStaticCall("PackRecoveryFile", (byte)1, payload);
        // The current format (2) is valid; probe a version that cannot exist.
        corrupt[4] = 99;
        Check(PickupStaticCall("UnpackRecoveryFile", (byte)1, corrupt) == null,
            "unknown recovery versions are rejected instead of partially loading");
    }

    private void TestRecoveryProtocol()
    {
        Dictionary<FieldInfo, object> fields = SaveLifeFields();
        Dictionary<string, Hashtable> maps = SaveLifeMaps();
        Hashtable histories = new Hashtable(PickupMap("hitHistories"));
        Hashtable outcomes = new Hashtable(PickupMap("pickupOutcomes"));
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        float health = player.healthHaver.GetCurrentHealth(), armor = player.healthHaver.Armor;
        int nativeDeaths = player.DeathsThisRun;
        PlayerInputState originalInput = player.CurrentInputState;
        FieldInfo inputField = typeof(PlayerController).GetField("m_disableInput", Hidden);
        object originalLocks = inputField.GetValue(player);
        bool originalRequired = (bool)typeof(EtgMultiplayerPlugin).GetField("clientRecoveryRequired", Hidden).GetValue(mod);
        bool floorLoading = (bool)typeof(EtgMultiplayerPlugin).GetField("hostFloorLoading", Hidden).GetValue(mod);
        using (UdpClient transport = NewTestSocket())
        using (UdpClient receiver = NewTestSocket())
        {
            try
            {
                PrepareLifeFixture(transport);
                SetField(mod, "hostFloorLoading", false);
                Invoke("TickPlayerVitals", 0f);
                Guid identity = Guid.NewGuid(), process = Guid.NewGuid();
                IPEndPoint endpoint = (IPEndPoint)receiver.Client.LocalEndPoint;
                object peer = AddLifePeer(endpoint, 1, identity, player.CenterPosition);
                SetField(peer, "processIdentity", process);
                SetField(peer, "recoveryRequired", true);
                SetField(peer, "lastDropOperation", 8);
                SetField(peer, "highestPlayerShotId", 11u); SetField(peer, "highestPlayerMeshId", 21u);
                PickupMap("rescueSequences")[1] = 9u;
                object history = NewRecoveryObject("HitHistory");
                SetField(history, "hasHighest", true); SetField(history, "highest", 41u);
                PickupMap("hitHistories")[peer] = history;
                byte[] hello = Packet(0x09, 40);
                hello[6] = (byte)typeof(EtgMultiplayerPlugin).GetField("ProtocolRevision", PickupStatic).GetRawConstantValue();
                Put(hello, 8, identity.ToByteArray()); Put(hello, 24, process.ToByteArray());
                Check(IsComplete(hello) && !IsComplete(Packet(0x09, 24)),
                    "recovery handshakes require a complete process identity, not the legacy identity-only hello");
                byte[] assigned = (byte[])PickupStaticCall("BuildSlotAssignment", peer);
                Check(assigned[5] == 1 && assigned[6] == 1,
                    "the host explicitly marks a restarted participant as awaiting recovery");
                PickupMap("remotePlayers").Remove(1);
                // Protocol 17: a complete (28-byte) player state must still be
                // refused for a recovering participant.
                byte[] state = Packet(0x01, 28);
                Put(state, 24, BitConverter.GetBytes(900u));
                Invoke("HandlePacket", state, endpoint);
                Check(!PickupMap("remotePlayers").Contains(1),
                    "a recovering participant cannot publish a default or stale player position");
                byte[] request = (byte[])PickupStaticCall("BuildRecoveryHandshake", (byte)1, (byte)1, 700u, 1, process);
                Check(IsComplete(request) && !IsComplete(Packet(0x0D, 107)),
                    "recovery confirmation has a complete revision-matched bounded layout");
                byte[] wrong = (byte[])request.Clone();
                Put(wrong, 16, Guid.NewGuid().ToByteArray());
                Invoke("HandleRecoveryHandshake", wrong, endpoint);
                Check(GateValue<bool>(peer, "recoveryRequired"), "another process cannot confirm this participant's recovery");
                wrong = (byte[])request.Clone();
                Put(wrong, 8, BitConverter.GetBytes(699u));
                Invoke("HandleRecoveryHandshake", wrong, endpoint);
                Check(GateValue<bool>(peer, "recoveryRequired"), "old-session confirmations cannot unlock a recovering player");
                object outcome = NewRecoveryObject("PickupOutcome");
                HashSet<Guid> acknowledged = GateValue<HashSet<Guid>>(outcome, "acknowledged");
                acknowledged.Add(identity);
                PickupMap("pickupOutcomes")[901] = outcome;
                ReadDatagrams(receiver);
                Invoke("HandleRecoveryHandshake", request, endpoint);
                List<byte[]> responses = ReadDatagrams(receiver);
                byte[] ack = null;
                foreach (byte[] response in responses) if (response[4] == 0x0D) ack = response;
                Check(!GateValue<bool>(peer, "recoveryRequired") && GateValue<int>(peer, "loadedFloor") == 1
                    && ack != null && ack[6] == 2 && BitConverter.ToUInt32(ack, 32) == 41u
                    && BitConverter.ToInt32(ack, 36) == 9,
                    "successful recovery returns the existing slot and authoritative operation high-water marks over UDP");
                Check(!acknowledged.Contains(identity), "recovery requests replay of previously acknowledged pickup outcomes");
                Check(ack != null && BitConverter.ToUInt32(ack, 96) == 9u
                    && BitConverter.ToUInt32(ack, 100) == 11u && BitConverter.ToUInt32(ack, 104) == 21u,
                    "recovery resumes rescue, bullet and beam identities beyond previously accepted messages");
                acknowledged.Add(identity);
                Invoke("HandleRecoveryHandshake", request, endpoint);
                Check(acknowledged.Contains(identity), "duplicate recovery confirmations do not reset the pickup replay ledger again");
                object journal = NewRecoveryObject("ClientRecoveryJournal");
                SetField(journal, "identity", identity);
                SetField(journal, "host", Guid.NewGuid());
                SetField(journal, "slot", (byte)1);
                SetField(journal, "epoch", 700u); SetField(journal, "floor", 1);
                SetField(journal, "nextDrop", 2); SetField(journal, "hitSequence", 17u);
                // Format 2: the income ledger rides with the journal; the
                // validation refuses generation 0 (a never-initialised ledger).
                SetField(journal, "incomeGeneration", 1u);
                SetField(journal, "appliedEarned", 0L);
                SetField(journal, "position", player.CenterPosition);
                SetField(journal, "address", "127.0.0.1:7777");
                SetField(journal, "inventory", PickupStaticCall("CaptureRecoveryInventory", player));
                object vitals = typeof(EtgMultiplayerPlugin).GetField("localVitals", Hidden).GetValue(mod);
                SetField(journal, "vitals", vitals);
                GateValue<HashSet<int>>(journal, "grants").Add(900);
                object escrow = PickupStaticCall("CapturePickupState", PickupObjectDatabase.GetById(38));
                SetField(escrow, "flags", (byte)1);
                byte[] drop = (byte[])PickupStaticCall("BuildPickupMessage", (byte)0x50, 1, escrow,
                    player.CenterPosition, identity, (byte)1);
                Put(drop, 5, BitConverter.GetBytes((ushort)1));
                object pending = NewRecoveryObject("RecoveryDrop");
                SetField(pending, "operation", 1);
                SetField(pending, "packet", Invoke("WrapRunPacket", drop));
                GateValue<IList>(journal, "drops").Add(pending);
                byte[] encoded = (byte[])PickupStaticCall("EncodeClientJournal", journal);
                object roundTrip = PickupStaticCall("DecodeClientJournal", encoded);
                Check(roundTrip != null && GateValue<HashSet<int>>(roundTrip, "grants").Contains(900)
                    && GateValue<IList>(roundTrip, "drops").Count == 1
                    && Convert.ToBase64String(encoded) == Convert.ToBase64String(
                        (byte[])PickupStaticCall("EncodeClientJournal", roundTrip)),
                    "client journal atomically retains inventory, native life counters, grants and unconfirmed drops");
                byte[] malformed = (byte[])encoded.Clone();
                Array.Clear(malformed, 0, 16);
                Check(PickupStaticCall("DecodeClientJournal", malformed) == null,
                    "a recovery journal without a valid participant identity is rejected");
                malformed = new byte[encoded.Length - 1];
                Array.Copy(encoded, malformed, malformed.Length);
                Check(PickupStaticCall("DecodeClientJournal", malformed) == null,
                    "truncated pending-drop state cannot partially restore a client journal");
                inputField.SetValue(player, new OverridableBool(false));
                player.CurrentInputState = PlayerInputState.AllInput;
                Invoke("ProtectForRecovery");
                Check(player.CurrentInputState == PlayerInputState.NoInput
                    && (bool)PickupStaticCall("NativePlayerInputReady", player) && player.IsInputOverridden,
                    "our recovery lock cannot deadlock native floor readiness and remains installed after the check");
                player.SetInputOverride("recovery-fixture-native-intro");
                Check(!(bool)PickupStaticCall("NativePlayerInputReady", player) && player.IsInputOverridden,
                    "native intro and other input locks still block recovery readiness");
                player.ClearInputOverride("recovery-fixture-native-intro");
                Invoke("ReleaseRecoveryProtection");
                SetField(mod, "clientRecoveryRequired", true);
                Invoke("ResetClientRecoveryForEpoch", 701u);
                Check(!(bool)typeof(EtgMultiplayerPlugin).GetField("clientRecoveryRequired", Hidden).GetValue(mod),
                    "a genuinely new run clears a previous run's recovery wait");
                SetField(mod, "sessionStarted", false);
                SetField(mod, "clientRecoveryRequired", true);
                Invoke("ResetClientRecoveryForEpoch", 700u);
                Check((bool)typeof(EtgMultiplayerPlugin).GetField("clientRecoveryRequired", Hidden).GetValue(mod),
                    "a fresh process cannot bypass its required restore just because it has no local session yet");
                SetField(mod, "sessionStarted", true);
                SetField(vitals, "deaths", 3);
                player.healthHaver.Armor = 0f;
                player.healthHaver.ForceSetCurrentHealth(0f);
                Invoke("ApplyLocalDowning", player, false);
                Check(GateValue<int>(vitals, "deaths") == 3 && player.DeathsThisRun == nativeDeaths
                    && player.IsInputOverridden,
                    "restoring a downed player preserves the existing death count and input lock");
                Invoke("RestoreCoopPlayer", true);
            }
            catch (Exception error) { Check(false, "recovery protocol fixture: " + error); }
            finally
            {
                Invoke("RestoreCoopPlayer", false);
                Invoke("ReleaseRecoveryProtection");
                inputField.SetValue(player, originalLocks);
                player.CurrentInputState = originalInput;
                SetField(mod, "clientRecoveryRequired", originalRequired);
                player.healthHaver.ForceSetCurrentHealth(health); player.healthHaver.Armor = armor;
                player.DeathsThisRun = nativeDeaths;
                PickupMap("hitHistories").Clear();
                foreach (DictionaryEntry pair in histories) PickupMap("hitHistories")[pair.Key] = pair.Value;
                PickupMap("pickupOutcomes").Clear();
                foreach (DictionaryEntry pair in outcomes) PickupMap("pickupOutcomes")[pair.Key] = pair.Value;
                SetField(mod, "hostFloorLoading", floorLoading);
                RestoreLifeFixture(fields, maps);
            }
        }
    }
}
