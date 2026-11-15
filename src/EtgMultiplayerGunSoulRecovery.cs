using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo GunSoulPilePickedUp = AccessTools.Field(typeof(PileOfDarkSoulsPickup), "m_pickedUp");
        private static readonly FieldInfo GunSoulBonfiredRooms = AccessTools.Field(typeof(ExtraLifeItem), "s_bonfiredRooms");
        private int nextGunSoulPileRecoveryId;
        private bool gunSoulRecoveryPickupActive;

        private sealed class GunSoulRecovery
        {
            public bool waiting, hollow, bonfirePending;
            public int pendingCursedMaximum, lastBonfire = -1;
            public float cursedMaximum;
            public uint bonfireSequence;
            public IntVector2 pendingBonfireRoom;
            public readonly List<GunSoulPileRecovery> piles = new List<GunSoulPileRecovery>();
            public readonly List<IntVector2> bonfiredRooms = new List<IntVector2>();
            public readonly List<GunSoulBonfireRecovery> bonfires = new List<GunSoulBonfireRecovery>();
        }

        private sealed class GunSoulPileRecovery
        {
            public int id, currency;
            public Vector3 position;
            public readonly List<RecoveryEquipment> passives = new List<RecoveryEquipment>();
        }

        private sealed class GunSoulBonfireRecovery
        {
            public int pickupId;
            public IntVector2 room;
            public Vector3 position;
        }

        private void InstallGunSoulRecoveryHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(PileOfDarkSoulsPickup), "Pickup"),
                prefix: new HarmonyMethod(hooks, "GunSoulRecoveryPickupPrefix"),
                postfix: new HarmonyMethod(hooks, "GunSoulRecoveryPickupPostfix"),
                finalizer: new HarmonyMethod(hooks, "GunSoulRecoveryPickupFinished"));
            harmony.Patch(AccessTools.Method(typeof(PileOfDarkSoulsPickup), "Interact"),
                prefix: new HarmonyMethod(hooks, "GunSoulRecoveryInteractPrefix"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "Die"),
                postfix: new HarmonyMethod(hooks, "GunSoulRecoveryDeathPostfix"));
            harmony.Patch(AccessTools.Method(typeof(ExtraLifeItem), "Update"),
                prefix: new HarmonyMethod(hooks, "GunSoulRecoveryBonfirePrefix"),
                finalizer: new HarmonyMethod(hooks, "GunSoulRecoveryBonfireFinished"));
        }

        public static void GunSoulRecoveryDeathPostfix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.localGunSoulWaiting
                && GameManager.Instance.PrimaryPlayer == __instance)
                plugin.PersistClientRecovery();
        }

        public static void GunSoulRecoveryBonfirePrefix(out int __state)
        {
            __state = ((List<RoomHandler>)GunSoulBonfiredRooms.GetValue(null)).Count;
        }

        public static Exception GunSoulRecoveryBonfireFinished(ExtraLifeItem __instance, int __state,
            Exception __exception)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__exception != null || plugin == null || !plugin.sessionStarted
                || __instance.Owner != GameManager.Instance.PrimaryPlayer
                || ((List<RoomHandler>)GunSoulBonfiredRooms.GetValue(null)).Count == __state) return __exception;
            GameObject fire = ExtraLifeItem.LastActivatedBonfire;
            if (fire != null && fire.GetComponent<GunSoulRecoveryBonfire>() == null
                && fire.transform.position.GetAbsoluteRoom() == __instance.Owner.CurrentRoom)
            {
                GunSoulRecoveryBonfire binding = fire.AddComponent<GunSoulRecoveryBonfire>();
                binding.pickupId = __instance.PickupObjectId;
                binding.room = __instance.Owner.CurrentRoom.area.basePosition;
            }
            plugin.PersistClientRecovery();
            return null;
        }

        private GunSoulRecovery CaptureGunSoulRecovery(PlayerController player)
        {
            RequireRecovery(!gunSoulRecoveryPickupActive && !droppingGunSoulIntoPile,
                "Gun Soul contents are still moving between the player and a pile.");
            GunSoulRecovery saved = new GunSoulRecovery {
                waiting = (localDowned || player.healthHaver.IsDead) && localGunSoulWaiting,
                pendingCursedMaximum = localGunSoulCursedMaximum,
                hollow = player.IsDarkSoulsHollow, cursedMaximum = player.healthHaver.CursedMaximum,
                bonfireSequence = localBonfireSequence, bonfirePending = pendingGunSoulBonfire != null
            };
            var scene = GameManager.Instance.Dungeon.gameObject.scene;
            foreach (PileOfDarkSoulsPickup pile in Resources.FindObjectsOfTypeAll<PileOfDarkSoulsPickup>())
            {
                if (pile.gameObject.scene != scene || pile.TargetPlayerID != player.PlayerIDX
                    || (bool)GunSoulPilePickedUp.GetValue(pile)) continue;
                GunSoulRecoveryPile binding = pile.GetComponent<GunSoulRecoveryPile>();
                if (binding == null)
                {
                    binding = pile.gameObject.AddComponent<GunSoulRecoveryPile>();
                    binding.id = ++nextGunSoulPileRecoveryId;
                }
                GunSoulPileRecovery contents = new GunSoulPileRecovery {
                    id = binding.id, position = pile.transform.position, currency = pile.containedCurrency };
                foreach (PassiveItem item in pile.passiveItems) contents.passives.Add(CaptureRecoveryEquipment(item));
                saved.piles.Add(contents);
            }
            saved.piles.Sort((left, right) => left.id.CompareTo(right.id));
            foreach (RoomHandler room in (List<RoomHandler>)GunSoulBonfiredRooms.GetValue(null))
                saved.bonfiredRooms.Add(room.area.basePosition);
            foreach (GunSoulRecoveryBonfire fire in Resources.FindObjectsOfTypeAll<GunSoulRecoveryBonfire>())
            {
                if (fire.gameObject.scene != scene) continue;
                saved.bonfires.Add(new GunSoulBonfireRecovery {
                    pickupId = fire.pickupId, room = fire.room, position = fire.transform.position });
            }
            saved.bonfires.Sort((left, right) => left.room.x != right.room.x
                ? left.room.x.CompareTo(right.room.x) : left.room.y.CompareTo(right.room.y));
            if (ExtraLifeItem.LastActivatedBonfire != null)
            {
                IntVector2 lastRoom = ExtraLifeItem.LastActivatedBonfire.transform.position.GetAbsoluteRoom().area.basePosition;
                saved.lastBonfire = saved.bonfires.FindIndex(fire => fire.room == lastRoom);
            }
            if (pendingGunSoulBonfire != null)
                saved.pendingBonfireRoom = new IntVector2(BitConverter.ToInt16(pendingGunSoulBonfire, 12),
                    BitConverter.ToInt16(pendingGunSoulBonfire, 14));
            return saved;
        }

        private static void WriteGunSoulRecovery(BinaryWriter writer, GunSoulRecovery saved)
        {
            writer.Write(saved != null);
            if (saved == null) return;
            writer.Write(saved.waiting); writer.Write(saved.pendingCursedMaximum);
            writer.Write(saved.hollow); writer.Write(saved.cursedMaximum);
            writer.Write(saved.piles.Count);
            foreach (GunSoulPileRecovery pile in saved.piles)
            {
                writer.Write(pile.id); writer.Write(pile.currency);
                writer.Write(pile.position.x); writer.Write(pile.position.y); writer.Write(pile.position.z);
                WriteRecoveryEquipment(writer, pile.passives, 2);
            }
            writer.Write(saved.bonfiredRooms.Count);
            foreach (IntVector2 room in saved.bonfiredRooms) { writer.Write(room.x); writer.Write(room.y); }
            writer.Write(saved.bonfires.Count);
            foreach (GunSoulBonfireRecovery fire in saved.bonfires)
            {
                writer.Write(fire.pickupId); writer.Write(fire.room.x); writer.Write(fire.room.y);
                writer.Write(fire.position.x); writer.Write(fire.position.y); writer.Write(fire.position.z);
            }
            writer.Write(saved.lastBonfire); writer.Write(saved.bonfireSequence); writer.Write(saved.bonfirePending);
            writer.Write(saved.pendingBonfireRoom.x); writer.Write(saved.pendingBonfireRoom.y);
        }

        private static GunSoulRecovery ReadGunSoulRecovery(BinaryReader reader)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length || !ReadCheckpointBool(reader)) return null;
            GunSoulRecovery saved = new GunSoulRecovery {
                waiting = ReadCheckpointBool(reader), pendingCursedMaximum = reader.ReadInt32(),
                hollow = ReadCheckpointBool(reader), cursedMaximum = reader.ReadSingle()
            };
            RequireRecovery(IsFinite(saved.cursedMaximum) && saved.cursedMaximum >= 0f,
                "Invalid Gun Soul health cap.");
            int count = reader.ReadInt32();
            RequireRecovery(count >= 0 && count <= (reader.BaseStream.Length - reader.BaseStream.Position) / 22,
                "Invalid Gun Soul pile count.");
            HashSet<int> ids = new HashSet<int>();
            for (int index = 0; index < count; index++)
            {
                GunSoulPileRecovery pile = new GunSoulPileRecovery {
                    id = reader.ReadInt32(), currency = reader.ReadInt32(),
                    position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()) };
                RequireRecovery(pile.id > 0 && pile.id < int.MaxValue && ids.Add(pile.id) && pile.currency >= 0
                    && IsFinite(pile.position.x) && IsFinite(pile.position.y) && IsFinite(pile.position.z),
                    "Invalid Gun Soul pile.");
                ReadRecoveryEquipment(reader, pile.passives, 2, 256);
                saved.piles.Add(pile);
            }
            count = reader.ReadInt32();
            RequireRecovery(count >= 0 && count <= (reader.BaseStream.Length - reader.BaseStream.Position) / 8,
                "Invalid Gun Soul bonfire room count.");
            HashSet<IntVector2> rooms = new HashSet<IntVector2>();
            for (int index = 0; index < count; index++)
            {
                IntVector2 room = new IntVector2(reader.ReadInt32(), reader.ReadInt32());
                RequireRecovery(room.x >= 0 && room.y >= 0 && rooms.Add(room), "Invalid Gun Soul bonfire room.");
                saved.bonfiredRooms.Add(room);
            }
            count = reader.ReadInt32();
            RequireRecovery(count >= 0 && count <= (reader.BaseStream.Length - reader.BaseStream.Position) / 24,
                "Invalid Gun Soul bonfire count.");
            rooms.Clear();
            for (int index = 0; index < count; index++)
            {
                GunSoulBonfireRecovery fire = new GunSoulBonfireRecovery {
                    pickupId = reader.ReadInt32(), room = new IntVector2(reader.ReadInt32(), reader.ReadInt32()),
                    position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()) };
                RequireRecovery(fire.pickupId >= 0 && fire.pickupId <= ushort.MaxValue
                    && rooms.Add(fire.room) && saved.bonfiredRooms.Contains(fire.room)
                    && IsFinite(fire.position.x) && IsFinite(fire.position.y) && IsFinite(fire.position.z),
                    "Invalid Gun Soul bonfire.");
                saved.bonfires.Add(fire);
            }
            saved.lastBonfire = reader.ReadInt32(); saved.bonfireSequence = reader.ReadUInt32();
            saved.bonfirePending = ReadCheckpointBool(reader);
            saved.pendingBonfireRoom = new IntVector2(reader.ReadInt32(), reader.ReadInt32());
            RequireRecovery(saved.lastBonfire >= -1 && saved.lastBonfire < saved.bonfires.Count
                && (!saved.bonfirePending || saved.bonfireSequence != 0 && rooms.Contains(saved.pendingBonfireRoom)),
                "Invalid Gun Soul bonfire notification.");
            return saved;
        }

        private void RestoreGunSoulRecoveryPlayer(PlayerController player, GunSoulRecovery saved)
        {
            if (saved == null) return;
            localGunSoulCursedMaximum = saved.pendingCursedMaximum;
            player.healthHaver.CursedMaximum = saved.cursedMaximum;
            player.HandleDarkSoulsHollowTransition(saved.hollow);
        }

        private bool GunSoulRecoveryWorldReady(GunSoulRecovery saved, int savedFloor)
        {
            if (saved == null || savedFloor != myFloor) return true;
            DungeonData data = GameManager.Instance.Dungeon.data;
            foreach (GunSoulPileRecovery pile in saved.piles)
            {
                IntVector2 cell = new IntVector2(Mathf.FloorToInt(pile.position.x), Mathf.FloorToInt(pile.position.y));
                if (!data.CheckInBoundsAndValid(cell) || data.GetAbsoluteRoomFromPosition(cell) == null) return false;
            }
            foreach (IntVector2 origin in saved.bonfiredRooms)
            {
                RoomHandler room = data.GetAbsoluteRoomFromPosition(origin);
                if (room == null || room.area.basePosition != origin) return false;
            }
            return true;
        }

        private void RestoreGunSoulRecoveryWorld(GunSoulRecovery saved, int savedFloor,
            PlayerController player, List<GameObject> created)
        {
            if (saved == null || savedFloor != myFloor) return;
            var scene = GameManager.Instance.Dungeon.gameObject.scene;
            Dictionary<int, PileOfDarkSoulsPickup> existing = new Dictionary<int, PileOfDarkSoulsPickup>();
            foreach (GunSoulRecoveryPile binding in Resources.FindObjectsOfTypeAll<GunSoulRecoveryPile>())
            {
                PileOfDarkSoulsPickup pile = binding.GetComponent<PileOfDarkSoulsPickup>();
                if (binding.gameObject.scene == scene && pile.TargetPlayerID == player.PlayerIDX)
                    existing[binding.id] = pile;
            }
            foreach (GunSoulPileRecovery contents in saved.piles)
            {
                nextGunSoulPileRecoveryId = Math.Max(nextGunSoulPileRecoveryId, contents.id);
                if (existing.ContainsKey(contents.id)) continue;
                GameObject root = UnityEngine.Object.Instantiate(
                    (GameObject)BraveResources.Load("Global Prefabs/PileOfSouls"), contents.position, Quaternion.identity);
                created.Add(root);
                PileOfDarkSoulsPickup pile = root.GetComponent<PileOfDarkSoulsPickup>();
                root.AddComponent<GunSoulRecoveryPile>().id = contents.id;
                pile.TargetPlayerID = player.PlayerIDX;
                pile.containedCurrency = contents.currency;
                foreach (RecoveryEquipment item in contents.passives)
                {
                    ExtraLifeItem prefab = PickupObjectDatabase.GetById(item.state.pickupId) as ExtraLifeItem;
                    RequireRecovery(prefab != null && prefab.extraLifeMode == ExtraLifeItem.ExtraLifeMode.DARK_SOULS,
                        "The saved Gun Soul asset is unavailable.");
                    PassiveItem passive = (PassiveItem)CreateRecoveryItem(item, player);
                    created.Add(passive.gameObject);
                    passive.transform.position = contents.position;
                    DetachPickupInteraction(passive);
                    DebrisObject debris = passive.GetComponent<DebrisObject>();
                    if (debris != null) debris.enabled = false;
                    pile.passiveItems.Add(passive);
                }
                pile.ToggleItems(false);
                RoomHandler.unassignedInteractableObjects.Add(pile);
            }
            Dictionary<IntVector2, GameObject> fires = new Dictionary<IntVector2, GameObject>();
            foreach (GunSoulRecoveryBonfire binding in Resources.FindObjectsOfTypeAll<GunSoulRecoveryBonfire>())
                if (binding.gameObject.scene == scene) fires[binding.room] = binding.gameObject;
            foreach (GunSoulBonfireRecovery savedFire in saved.bonfires)
            {
                if (fires.ContainsKey(savedFire.room)) continue;
                ExtraLifeItem source = PickupObjectDatabase.GetById(savedFire.pickupId) as ExtraLifeItem;
                RequireRecovery(source != null && source.BonfireSynergyBonfire != null,
                    "The saved Gun Soul bonfire asset is unavailable.");
                GameObject fire = UnityEngine.Object.Instantiate(source.BonfireSynergyBonfire,
                    savedFire.position, Quaternion.identity);
                created.Add(fire);
                GunSoulRecoveryBonfire binding = fire.AddComponent<GunSoulRecoveryBonfire>();
                binding.pickupId = savedFire.pickupId; binding.room = savedFire.room;
                PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions(fire.GetComponent<SpeculativeRigidbody>());
                fires.Add(savedFire.room, fire);
            }
            List<RoomHandler> bonfired = (List<RoomHandler>)GunSoulBonfiredRooms.GetValue(null);
            foreach (IntVector2 origin in saved.bonfiredRooms)
            {
                RoomHandler room = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(origin);
                if (!bonfired.Contains(room)) bonfired.Add(room);
            }
            ExtraLifeItem.LastActivatedBonfire = saved.lastBonfire < 0 ? null : fires[saved.bonfires[saved.lastBonfire].room];
            observedGunSoulBonfire = ExtraLifeItem.LastActivatedBonfire;
            localBonfireSequence = saved.bonfireSequence;
            pendingGunSoulBonfire = null;
            if (saved.bonfirePending)
            {
                byte[] packet = new byte[16];
                Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
                packet[4] = GunSoulResetWire.BonfireMessage; packet[7] = ProtocolRevision;
                Array.Copy(BitConverter.GetBytes(saved.bonfireSequence), 0, packet, 8, 4);
                Array.Copy(BitConverter.GetBytes((short)saved.pendingBonfireRoom.x), 0, packet, 12, 2);
                Array.Copy(BitConverter.GetBytes((short)saved.pendingBonfireRoom.y), 0, packet, 14, 2);
                pendingGunSoulBonfire = packet;
                gunSoulBonfireSendAt = 0f;
            }
        }
    }

    internal sealed class GunSoulRecoveryPile : MonoBehaviour
    {
        public int id;

        private void OnDestroy()
        {
            PileOfDarkSoulsPickup pile = GetComponent<PileOfDarkSoulsPickup>();
            if (pile != null) RoomHandler.unassignedInteractableObjects.Remove(pile);
        }
    }

    internal sealed class GunSoulRecoveryBonfire : MonoBehaviour
    {
        public int pickupId;
        public IntVector2 room;
    }
}
