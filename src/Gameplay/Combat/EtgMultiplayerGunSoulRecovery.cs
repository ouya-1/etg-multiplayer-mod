using System;
using System.Runtime.InteropServices;
using System.Collections;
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
        [StructLayout(LayoutKind.Explicit)]
        private struct GunSoulRecoveryBytes
        {
            [FieldOffset(0)] public uint U;
            [FieldOffset(0)] public short S;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            public void Write4(byte[] buffer, int offset)
            {
                buffer[offset] = b0;
                buffer[offset + 1] = b1;
                buffer[offset + 2] = b2;
                buffer[offset + 3] = b3;
            }

            public void Write2(byte[] buffer, int offset)
            {
                buffer[offset] = b0;
                buffer[offset + 1] = b1;
            }
        }

        private static readonly FieldInfo GunSoulPilePickedUp = AccessTools.Field(typeof(PileOfDarkSoulsPickup), "m_pickedUp");
        private static readonly FieldInfo GunSoulBonfiredRooms = AccessTools.Field(typeof(ExtraLifeItem), "s_bonfiredRooms");
        private int nextGunSoulPileRecoveryId;
        private bool gunSoulRecoveryPickupActive;
        private PendingGunSoulRecoveryWorld pendingGunSoulRecoveryWorld;
        private GunSoulRecoveryRevival gunSoulRecoveryRevival, startingGunSoulRecoveryRevival;

        private sealed class GunSoulRecovery
        {
            public bool waiting, hollow, bonfirePending;
            public int pendingCursedMaximum, lastBonfire = -1;
            public float cursedMaximum;
            public uint bonfireSequence, personalSequence;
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

        private sealed class PendingGunSoulRecoveryWorld
        {
            public PlayerController player;
            public DungeonData data;
            public int floor;
            public uint epoch, bonfireSequence;
            public GunSoulBonfireRecovery lastBonfire;
            public readonly List<GunSoulPileRecovery> piles = new List<GunSoulPileRecovery>();
            public readonly List<IntVector2> bonfiredRooms = new List<IntVector2>();
            public readonly List<GunSoulBonfireRecovery> bonfires = new List<GunSoulBonfireRecovery>();
        }

        private sealed class GunSoulRecoveryRevival
        {
            public PlayerController player;
            public DungeonData data;
            public GunSoulRecovery saved;
            public int deaths, floor;
            public uint epoch, sequence;
            public Vector3 position;
            public GunSoulRecoveryNativeIterator resurrection, landing;
            public bool resultPrepared, completed, failed;
        }

        private sealed class GunSoulRecoveryNativeIterator : IEnumerator, IDisposable
        {
            private readonly EtgMultiplayerPlugin plugin;
            private readonly GunSoulRecoveryRevival revival;
            private readonly IEnumerator native;
            private object current;
            private bool disposed;
            public bool completed;

            public GunSoulRecoveryNativeIterator(EtgMultiplayerPlugin plugin,
                GunSoulRecoveryRevival revival, IEnumerator native)
            {
                this.plugin = plugin; this.revival = revival;
                this.native = new ScopedNativeIterator<PlayerController>(native, revival.player,
                    () => plugin.cookieRevivingPlayer, player => plugin.cookieRevivingPlayer = player, null);
            }

            public object Current { get { return current; } }

            public bool MoveNext()
            {
                if (disposed) return false;
                try
                {
                    if (revival.failed || !plugin.GunSoulRecoveryRevivalCurrent(revival))
                    {
                        Dispose();
                        return false;
                    }
                    if (native.MoveNext())
                    {
                        current = native.Current;
                        return true;
                    }
                    completed = true;
                    Dispose();
                    return false;
                }
                catch (Exception error)
                {
                    revival.failed = true;
                    plugin.SetRecoveryError("Gun Soul native revival failed: " + error.Message);
                    Dispose();
                    return false;
                }
            }

            public void Reset() { throw new NotSupportedException(); }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                if (!completed) revival.failed = true;
                ((IDisposable)native).Dispose();
            }
        }

        private void InstallGunSoulRecoveryHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(PileOfDarkSoulsPickup), "Start"),
                postfix: new HarmonyMethod(hooks, "GunSoulRecoveryPileSeen"));
            harmony.Patch(AccessTools.Method(typeof(PileOfDarkSoulsPickup), "ToggleItems"),
                postfix: new HarmonyMethod(hooks, "GunSoulRecoveryPileSeen"));
            harmony.Patch(AccessTools.Method(typeof(PileOfDarkSoulsPickup), "OnDestroy"),
                prefix: new HarmonyMethod(hooks, "GunSoulRecoveryPileRemoved"));
            harmony.Patch(AccessTools.Method(typeof(PileOfDarkSoulsPickup), "Pickup"),
                prefix: new HarmonyMethod(hooks, "GunSoulRecoveryPickupPrefix"),
                postfix: new HarmonyMethod(hooks, "GunSoulRecoveryPickupPostfix"),
                finalizer: new HarmonyMethod(hooks, "GunSoulRecoveryPickupFinished"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "Die"),
                postfix: new HarmonyMethod(hooks, "GunSoulRecoveryDeathPostfix"));
            harmony.Patch(AccessTools.Method(typeof(ExtraLifeItem), "Update"),
                prefix: new HarmonyMethod(hooks, "GunSoulRecoveryBonfirePrefix"),
                finalizer: new HarmonyMethod(hooks, "GunSoulRecoveryBonfireFinished"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "CoopResurrectInternal"),
                postfix: new HarmonyMethod(hooks, "GunSoulRecoveryResurrectionPostfix"));
        }

        public static void GunSoulRecoveryPileSeen(PileOfDarkSoulsPickup __instance)
        {
            if (__instance.gameObject.scene.IsValid() && !GunSoulRecoveryPile.LiveInstances.Contains(__instance))
                GunSoulRecoveryPile.LiveInstances.Add(__instance);
        }

        public static void GunSoulRecoveryPileRemoved(PileOfDarkSoulsPickup __instance)
        {
            GunSoulRecoveryPile.LiveInstances.Remove(__instance);
        }

        public static void GunSoulRecoveryResurrectionPostfix(PlayerController __instance, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GunSoulRecoveryRevival revival = plugin == null ? null : plugin.startingGunSoulRecoveryRevival;
            if (revival == null || revival.player != __instance) return;
            revival.resurrection = new GunSoulRecoveryNativeIterator(plugin, revival, __result);
            __result = revival.resurrection;
        }

        public static void GunSoulRecoveryDeathPostfix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.localGunSoulWaiting
                && GameManager.Instance.PrimaryPlayer == __instance)
                plugin.PersistClientRecovery();
        }

        public static void GunSoulRecoveryBonfirePrefix(ExtraLifeItem __instance, out int __state)
        {
            List<RoomHandler> rooms = (List<RoomHandler>)GunSoulBonfiredRooms.GetValue(null);
            EtgMultiplayerPlugin plugin = Instance;
            PendingGunSoulRecoveryWorld pending = plugin == null ? null : plugin.CurrentGunSoulRecoveryWorld();
            RoomHandler room = __instance.Owner == null ? null : __instance.Owner.CurrentRoom;
            if (pending != null && room != null && pending.bonfiredRooms.Remove(room.area.basePosition)
                && !rooms.Contains(room)) rooms.Add(room);
            __state = rooms.Count;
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

        private GunSoulRecovery CaptureGunSoulRecovery(PlayerController player, uint personalSequence)
        {
            RequireRecovery(!gunSoulRecoveryPickupActive && !droppingGunSoulIntoPile,
                "Gun Soul contents are still moving between the player and a pile.");
            GunSoulRecovery saved = new GunSoulRecovery {
                waiting = (localDowned || player.healthHaver.IsDead) && localGunSoulWaiting,
                pendingCursedMaximum = localGunSoulCursedMaximum,
                hollow = player.IsDarkSoulsHollow, cursedMaximum = player.healthHaver.CursedMaximum,
                bonfireSequence = localBonfireSequence, bonfirePending = pendingGunSoulBonfire != null,
                personalSequence = personalSequence
            };
            PendingGunSoulRecoveryWorld pending = CurrentGunSoulRecoveryWorld();
            FloorScenes scenes = CurrentRecoveryScenes();
            HashSet<int> livePiles = new HashSet<int>();
            bool mayHavePiles = player.IsDarkSoulsHollow || localGunSoulWaiting || pending != null
                || localBonfireSequence > 0 || gunSoulCompletedSequence > 0
                || PlayerHasDarkSoulsExtraLife(player);
            if (mayHavePiles)
            {
                foreach (PileOfDarkSoulsPickup pile in GunSoulRecoveryPile.LiveInstances)
                {
                    if (pile == null || !scenes.Contains(pile.gameObject) || pile.TargetPlayerID != player.PlayerIDX) continue;
                    GunSoulRecoveryPile binding = pile.GetComponent<GunSoulRecoveryPile>();
                    if (binding != null) livePiles.Add(binding.id);
                    if ((bool)GunSoulPilePickedUp.GetValue(pile)) continue;
                    if (binding == null)
                    {
                        binding = pile.gameObject.AddComponent<GunSoulRecoveryPile>();
                        binding.id = ++nextGunSoulPileRecoveryId;
                        livePiles.Add(binding.id);
                    }
                    GunSoulPileRecovery contents = new GunSoulPileRecovery {
                        id = binding.id, position = pile.transform.position, currency = pile.containedCurrency };
                    foreach (PassiveItem item in pile.passiveItems) contents.passives.Add(CaptureRecoveryEquipment(item));
                    saved.piles.Add(contents);
                }
            }
            if (pending != null)
                foreach (GunSoulPileRecovery contents in pending.piles)
                    if (!livePiles.Contains(contents.id)) saved.piles.Add(contents);
            saved.piles.Sort((left, right) => left.id.CompareTo(right.id));
            foreach (RoomHandler room in (List<RoomHandler>)GunSoulBonfiredRooms.GetValue(null))
                saved.bonfiredRooms.Add(room.area.basePosition);
            if (pending != null)
                foreach (IntVector2 room in pending.bonfiredRooms)
                    if (!saved.bonfiredRooms.Contains(room)) saved.bonfiredRooms.Add(room);
            List<GunSoulRecoveryBonfire> liveBonfires = GunSoulRecoveryBonfire.LiveInstances;
            for (int bi = liveBonfires.Count - 1; bi >= 0; bi--)
            {
                GunSoulRecoveryBonfire fire = liveBonfires[bi];
                if (fire == null) { liveBonfires.RemoveAt(bi); continue; }
                if (!scenes.Contains(fire.gameObject)) continue;
                saved.bonfires.Add(new GunSoulBonfireRecovery {
                    pickupId = fire.pickupId, room = fire.room, position = fire.transform.position });
            }
            if (pending != null)
                foreach (GunSoulBonfireRecovery fire in pending.bonfires)
                    if (!saved.bonfires.Exists(existing => existing.room == fire.room)) saved.bonfires.Add(fire);
            saved.bonfires.Sort((left, right) => left.room.x != right.room.x
                ? left.room.x.CompareTo(right.room.x) : left.room.y.CompareTo(right.room.y));
            if (ExtraLifeItem.LastActivatedBonfire != null)
            {
                IntVector2 lastRoom = ExtraLifeItem.LastActivatedBonfire.transform.position.GetAbsoluteRoom().area.basePosition;
                saved.lastBonfire = saved.bonfires.FindIndex(fire => fire.room == lastRoom);
            }
            if (pending != null && pending.lastBonfire != null && pending.bonfireSequence == localBonfireSequence)
                saved.lastBonfire = saved.bonfires.FindIndex(fire => fire.room == pending.lastBonfire.room);
            if (pendingGunSoulBonfire != null)
                saved.pendingBonfireRoom = new IntVector2(BitConverter.ToInt16(pendingGunSoulBonfire, 12),
                    BitConverter.ToInt16(pendingGunSoulBonfire, 14));
            return saved;
        }

        private static void WriteGunSoulRecovery(BinaryWriter writer, GunSoulRecovery saved, RecoveryPickupRefs refs = null)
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
                WriteRecoveryEquipment(writer, pile.passives, 2, refs);
            }
            writer.Write(saved.bonfiredRooms.Count);
            foreach (IntVector2 room in saved.bonfiredRooms) { writer.Write(room.x); writer.Write(room.y); }
            writer.Write(saved.bonfires.Count);
            foreach (GunSoulBonfireRecovery fire in saved.bonfires)
            {
                writer.Write(refs == null ? fire.pickupId : refs.WriteId(fire.pickupId, 2));
                writer.Write(fire.room.x); writer.Write(fire.room.y);
                writer.Write(fire.position.x); writer.Write(fire.position.y); writer.Write(fire.position.z);
            }
            writer.Write(saved.lastBonfire); writer.Write(saved.bonfireSequence); writer.Write(saved.bonfirePending);
            writer.Write(saved.pendingBonfireRoom.x); writer.Write(saved.pendingBonfireRoom.y);
            writer.Write(saved.personalSequence);
        }

        private static GunSoulRecovery ReadGunSoulRecovery(BinaryReader reader, RecoveryPickupRefs refs = null)
        {
            if ((refs == null || !refs.Stamped) && reader.BaseStream.Position == reader.BaseStream.Length) return null;
            if (!ReadCheckpointBool(reader)) return null;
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
                ReadRecoveryEquipment(reader, pile.passives, 2, 256, refs);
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
                if (refs != null) fire.pickupId = refs.ReadId(fire.pickupId, 2);
                RequireRecovery(fire.pickupId >= 0 && fire.pickupId <= ushort.MaxValue
                    && rooms.Add(fire.room) && saved.bonfiredRooms.Contains(fire.room)
                    && IsFinite(fire.position.x) && IsFinite(fire.position.y) && IsFinite(fire.position.z),
                    "Invalid Gun Soul bonfire.");
                saved.bonfires.Add(fire);
            }
            saved.lastBonfire = reader.ReadInt32(); saved.bonfireSequence = reader.ReadUInt32();
            saved.bonfirePending = ReadCheckpointBool(reader);
            saved.pendingBonfireRoom = new IntVector2(reader.ReadInt32(), reader.ReadInt32());
            saved.personalSequence = reader.ReadUInt32();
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
        }

        private void RestoreGunSoulRecoveryAppearance(PlayerController player, GunSoulRecovery saved)
        {
            if (saved == null) return;
            player.HandleDarkSoulsHollowTransition(saved.hollow);
        }

        private bool GunSoulRecoveryRevivalCurrent(GunSoulRecoveryRevival revival)
        {
            GameManager manager = GameManager.Instance;
            return gunSoulRecoveryRevival == revival && sessionStarted && sessionEpoch == revival.epoch
                && myFloor == revival.floor && manager != null && manager.Dungeon != null
                && manager.Dungeon.data == revival.data && revival.player != null
                && manager.PrimaryPlayer == revival.player;
        }

        private bool PrepareGunSoulRecoveryRevival(GunSoulRecovery saved, int journalDeaths, int journalFloor,
            uint requestedSequence, Vector3 requestedPosition, out uint appliedSequence)
        {
            appliedSequence = 0;
            GunSoulRecoveryRevival revival = gunSoulRecoveryRevival;
            if (revival != null && (!GunSoulRecoveryRevivalCurrent(revival)
                || (revival.saved != null && revival.saved != saved) || revival.deaths != journalDeaths || revival.floor != journalFloor
                || revival.sequence != requestedSequence))
            {
                ClearGunSoulRecoveryRevival();
                revival = null;
            }
            if (saved == null || journalFloor != myFloor) return true;
            if (revival != null && revival.saved == null)
            {
                revival.saved = saved;
                revival.position = requestedPosition;
            }
            if (revival != null && revival.failed) return false;
            if (revival != null && revival.completed)
            {
                appliedSequence = revival.sequence;
                return true;
            }
            try
            {
                if (revival == null)
                {
                    if (requestedSequence <= saved.personalSequence) return true;
                    GameManager manager = GameManager.Instance;
                    PlayerController player = manager.PrimaryPlayer;
                    revival = new GunSoulRecoveryRevival {
                        player = player, data = manager.Dungeon.data, saved = saved,
                        deaths = journalDeaths, floor = journalFloor, epoch = sessionEpoch,
                        sequence = requestedSequence, position = requestedPosition };
                    gunSoulRecoveryRevival = revival;
                    ProtectForRecovery();
                    bool ownsSnapshot = coopProtectedPlayer == player && coopProtectedPlayerId == player.GetInstanceID();
                    RestoreCoopPlayerNative(player, false, ownsSnapshot, true, coopSavedCollisions, coopSavedColor, null);
                    RestoreCoopStatusLayer(player);
                    PlayerController previousPlayer = cookieRevivingPlayer;
                    GunSoulRecoveryRevival previousRevival = startingGunSoulRecoveryRevival;
                    cookieRevivingPlayer = player;
                    startingGunSoulRecoveryRevival = revival;
                    try { AccessTools.Method(typeof(PlayerController), "ContinueDarkSoulResetCoop").Invoke(player, null); }
                    finally
                    {
                        cookieRevivingPlayer = previousPlayer;
                        startingGunSoulRecoveryRevival = previousRevival;
                    }
                    RequireRecovery(revival.resurrection != null, "Gun Soul native resurrection was not observed.");
                }
                if (revival.failed || !revival.resurrection.completed) return false;
                if (!revival.resultPrepared)
                {
                    PlayerController player = revival.player;
                    player.ChangeSpecialShaderFlag(0, 0f);
                    pendingTeleporterJournalPosition = null;
                    player.transform.position = revival.position;
                    player.Reinitialize();
                    player.ForceChangeRoom(revival.position.GetAbsoluteRoom());
                    if (saved.pendingCursedMaximum > 0) player.healthHaver.CursedMaximum = saved.pendingCursedMaximum;
                    player.HandleDarkSoulsHollowTransition(saved.hollow || saved.pendingCursedMaximum > 0);
                    if (player.characterIdentity == PlayableCharacters.Robot) player.healthHaver.Armor = 2f;
                    GameManager.Instance.MainCameraController.ForceToPlayerPosition(player);
                    revival.resultPrepared = true;
                }
                if (revival.landing == null)
                {
                    PlayerController player = revival.player;
                    IEnumerator native = (IEnumerator)AccessTools.Method(typeof(PlayerController), "HandleFallSpawn")
                        .Invoke(player, new object[] { 0f });
                    revival.landing = new GunSoulRecoveryNativeIterator(this, revival, native);
                    player.StartCoroutine(revival.landing);
                }
                if (revival.failed || !revival.landing.completed) return false;
                CommitGunSoulRecoveryRevival(revival.sequence);
                revival.completed = true;
                appliedSequence = revival.sequence;
                return true;
            }
            catch (Exception error)
            {
                if (revival != null) revival.failed = true;
                SetRecoveryError("Gun Soul recovery result failed: " + error.Message);
                return false;
            }
        }

        private void ClearGunSoulRecoveryRevival()
        {
            GunSoulRecoveryRevival revival = gunSoulRecoveryRevival;
            gunSoulRecoveryRevival = null;
            if (revival == null) return;
            foreach (GunSoulRecoveryNativeIterator routine in new[] { revival.resurrection, revival.landing })
            {
                if (routine == null) continue;
                if (revival.player != null) revival.player.StopCoroutine(routine);
                routine.Dispose();
            }
        }

        private PendingGunSoulRecoveryWorld CurrentGunSoulRecoveryWorld()
        {
            PendingGunSoulRecoveryWorld pending = pendingGunSoulRecoveryWorld;
            if (pending == null) return null;
            GameManager manager = GameManager.Instance;
            if (!sessionStarted || sessionEpoch != pending.epoch || myFloor != pending.floor
                || manager == null || manager.Dungeon == null || manager.Dungeon.data != pending.data
                || pending.player == null || manager.PrimaryPlayer != pending.player)
                pendingGunSoulRecoveryWorld = null;
            return pendingGunSoulRecoveryWorld;
        }

        private void QueueGunSoulRecoveryWorld(GunSoulRecovery saved, int savedFloor, PlayerController player)
        {
            pendingGunSoulRecoveryWorld = null;
            if (saved == null || savedFloor != myFloor) return;
            PendingGunSoulRecoveryWorld pending = new PendingGunSoulRecoveryWorld {
                player = player, floor = savedFloor, epoch = sessionEpoch,
                data = GameManager.Instance.Dungeon.data, bonfireSequence = saved.bonfireSequence,
                lastBonfire = saved.lastBonfire < 0 ? null : saved.bonfires[saved.lastBonfire] };
            pending.piles.AddRange(saved.piles);
            pending.bonfiredRooms.AddRange(saved.bonfiredRooms);
            pending.bonfires.AddRange(saved.bonfires);
            foreach (GunSoulPileRecovery contents in pending.piles)
                nextGunSoulPileRecoveryId = Math.Max(nextGunSoulPileRecoveryId, contents.id);
            FloorScenes scenes = CurrentRecoveryScenes();
            foreach (PileOfDarkSoulsPickup pile in GunSoulRecoveryPile.LiveInstances)
            {
                if (pile == null || !scenes.Contains(pile.gameObject) || pile.TargetPlayerID != player.PlayerIDX) continue;
                GunSoulRecoveryPile binding = pile.GetComponent<GunSoulRecoveryPile>();
                if (binding != null) pending.piles.RemoveAll(contents => contents.id == binding.id);
            }
            if (unchecked((int)(saved.bonfireSequence - localBonfireSequence)) >= 0)
            {
                localBonfireSequence = saved.bonfireSequence;
                pendingGunSoulBonfire = null;
                if (saved.bonfirePending)
                {
                    byte[] packet = new byte[16];
                    new GunSoulRecoveryBytes { U = Magic }.Write4(packet, 0);
                    packet[4] = GunSoulResetWire.BonfireMessage; packet[7] = ProtocolRevision;
                    new GunSoulRecoveryBytes { U = saved.bonfireSequence }.Write4(packet, 8);
                    new GunSoulRecoveryBytes { S = (short)saved.pendingBonfireRoom.x }.Write2(packet, 12);
                    new GunSoulRecoveryBytes { S = (short)saved.pendingBonfireRoom.y }.Write2(packet, 14);
                    pendingGunSoulBonfire = packet;
                    gunSoulBonfireSendAt = 0f;
                }
            }
            pendingGunSoulRecoveryWorld = pending;
        }

        private void TickGunSoulRecoveryWorld()
        {
            PendingGunSoulRecoveryWorld pending = CurrentGunSoulRecoveryWorld();
            if (pending == null || GameManager.Instance.IsLoadingLevel) return;
            PlayerController player = pending.player;
            DungeonData data = pending.data;
            FloorScenes scenes = CurrentRecoveryScenes();
            Dictionary<IntVector2, GameObject> fires = new Dictionary<IntVector2, GameObject>();
            List<GunSoulRecoveryBonfire> activeBonfires = GunSoulRecoveryBonfire.LiveInstances;
            for (int bi = activeBonfires.Count - 1; bi >= 0; bi--)
            {
                GunSoulRecoveryBonfire binding = activeBonfires[bi];
                if (binding == null) { activeBonfires.RemoveAt(bi); continue; }
                if (scenes.Contains(binding.gameObject)) fires[binding.room] = binding.gameObject;
            }
            List<RoomHandler> bonfired = (List<RoomHandler>)GunSoulBonfiredRooms.GetValue(null);
            List<GameObject> created = new List<GameObject>();
            bool previousRecovery = applyingRecovery;
            applyingRecovery = true;
            try
            {
                for (int index = pending.piles.Count - 1; index >= 0; index--)
                {
                    GunSoulPileRecovery contents = pending.piles[index];
                    if (!HasLiveGunSoulRecoveryPile(contents.id, player))
                    {
                        IntVector2 cell = new IntVector2(Mathf.FloorToInt(contents.position.x), Mathf.FloorToInt(contents.position.y));
                        if (!data.CheckInBoundsAndValid(cell) || data.GetAbsoluteRoomFromPosition(cell) == null) continue;
                        GameObject root = UnityEngine.Object.Instantiate(
                            (GameObject)BraveResources.Load("Global Prefabs/PileOfSouls"), contents.position, Quaternion.identity);
                        created.Add(root);
                        PileOfDarkSoulsPickup pile = root.GetComponent<PileOfDarkSoulsPickup>();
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
                        root.AddComponent<GunSoulRecoveryPile>().id = contents.id;
                        pile.TargetPlayerID = player.PlayerIDX;
                        GunSoulRecoveryPileSeen(pile);
                        RoomHandler.unassignedInteractableObjects.Add(pile);
                        created.Clear();
                    }
                    pending.piles.RemoveAt(index);
                }
                for (int index = pending.bonfiredRooms.Count - 1; index >= 0; index--)
                {
                    IntVector2 origin = pending.bonfiredRooms[index];
                    RoomHandler room = data.GetAbsoluteRoomFromPosition(origin);
                    if (room == null || room.area.basePosition != origin) continue;
                    if (!bonfired.Contains(room)) bonfired.Add(room);
                    pending.bonfiredRooms.RemoveAt(index);
                }
                for (int index = pending.bonfires.Count - 1; index >= 0; index--)
                {
                    GunSoulBonfireRecovery savedFire = pending.bonfires[index];
                    RoomHandler room = data.GetAbsoluteRoomFromPosition(savedFire.room);
                    if (room == null || room.area.basePosition != savedFire.room) continue;
                    if (!fires.ContainsKey(savedFire.room))
                    {
                        ExtraLifeItem source = PickupObjectDatabase.GetById(savedFire.pickupId) as ExtraLifeItem;
                        RequireRecovery(source != null && source.BonfireSynergyBonfire != null,
                            "The saved Gun Soul bonfire asset is unavailable.");
                        GameObject fire = UnityEngine.Object.Instantiate(source.BonfireSynergyBonfire,
                            savedFire.position, Quaternion.identity);
                        created.Add(fire);
                        PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions(fire.GetComponent<SpeculativeRigidbody>());
                        GunSoulRecoveryBonfire binding = fire.AddComponent<GunSoulRecoveryBonfire>();
                        binding.pickupId = savedFire.pickupId; binding.room = savedFire.room;
                        fires.Add(savedFire.room, fire);
                        created.Clear();
                    }
                    pending.bonfires.RemoveAt(index);
                }
                if (pending.lastBonfire != null)
                {
                    GameObject last;
                    if (localBonfireSequence != pending.bonfireSequence) pending.lastBonfire = null;
                    else if (fires.TryGetValue(pending.lastBonfire.room, out last))
                    {
                        ExtraLifeItem.LastActivatedBonfire = observedGunSoulBonfire = last;
                        pending.lastBonfire = null;
                    }
                }
                if (pending.piles.Count == 0 && pending.bonfiredRooms.Count == 0
                    && pending.bonfires.Count == 0 && pending.lastBonfire == null)
                    pendingGunSoulRecoveryWorld = null;
            }
            catch (Exception error)
            {
                foreach (GameObject value in created) UnityEngine.Object.Destroy(value);
                SetRecoveryError("Gun Soul world recovery failed: " + error.Message);
            }
            finally { applyingRecovery = previousRecovery; }
        }

        private void ClearGunSoulRecoveryWorld()
        {
            ClearGunSoulRecoveryRevival();
            pendingGunSoulRecoveryWorld = null;
            ClearNpcJailFsmIndex();
        }

        private static bool HasLiveGunSoulRecoveryPile(int id, PlayerController player)
        {
            FloorScenes scenes = CurrentRecoveryScenes();
            foreach (PileOfDarkSoulsPickup pile in GunSoulRecoveryPile.LiveInstances)
            {
                if (pile == null || !scenes.Contains(pile.gameObject) || pile.TargetPlayerID != player.PlayerIDX) continue;
                GunSoulRecoveryPile binding = pile.GetComponent<GunSoulRecoveryPile>();
                if (binding != null && binding.id == id) return true;
            }
            return false;
        }

        private static bool PlayerHasDarkSoulsExtraLife(PlayerController player)
        {
            if (player == null || player.passiveItems == null) return false;
            for (int i = 0; i < player.passiveItems.Count; i++)
            {
                ExtraLifeItem extra = player.passiveItems[i] as ExtraLifeItem;
                if (extra != null && extra.extraLifeMode == ExtraLifeItem.ExtraLifeMode.DARK_SOULS)
                    return true;
            }
            return false;
        }
    }

    internal sealed class GunSoulRecoveryPile : MonoBehaviour
    {
        internal static readonly List<PileOfDarkSoulsPickup> LiveInstances = new List<PileOfDarkSoulsPickup>();
        public int id;

        private void OnDestroy()
        {
            PileOfDarkSoulsPickup pile = GetComponent<PileOfDarkSoulsPickup>();
            if (pile != null) RoomHandler.unassignedInteractableObjects.Remove(pile);
        }
    }

    internal sealed class GunSoulRecoveryBonfire : MonoBehaviour
    {
        internal static readonly List<GunSoulRecoveryBonfire> LiveInstances = new List<GunSoulRecoveryBonfire>();
        public int pickupId;
        public IntVector2 room;

        private void Awake()
        {
            if (!LiveInstances.Contains(this)) LiveInstances.Add(this);
        }

        private void OnEnable()
        {
            if (!LiveInstances.Contains(this)) LiveInstances.Add(this);
        }

        private void OnDestroy()
        {
            LiveInstances.Remove(this);
        }
    }
}
