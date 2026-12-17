using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPickupStateBytes = 900;
        private const int PickupStateMinimum = 31;
        private static readonly FieldInfo PassivePickedThisRun = typeof(PassiveItem).GetField(
            "m_pickedUpThisRun", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo ActivePickedThisRun = typeof(PlayerItem).GetField(
            "m_pickedUpThisRun", BindingFlags.Instance | BindingFlags.NonPublic);
        private readonly PickupStateReplayScopeCore pickupStateReplay = new PickupStateReplayScopeCore();

        private sealed class PickupStateReplayScopeCore
        {
            private bool applyingPickupState;

            internal bool IsReplaying { get { return applyingPickupState; } }
            internal void BeginReplay() { applyingPickupState = true; }
            internal void RestoreReplay(bool previous) { applyingPickupState = previous; }
        }

        private sealed class PickupState
        {
            internal static readonly Dictionary<Type, bool> NativeMetronomeSubclasses = new Dictionary<Type, bool>();
            public int pickupId;
            public byte kind;
            public byte flags;
            public int ammo;
            public int clip;
            public float timeCooldown;
            public float damageCooldown;
            public int roomCooldown;
            public int uses;
            public List<int> mergedGunIds = new List<int>();
            public List<object> extra = new List<object>();

            public PickupState CopyForAcquisition()
            {
                PickupState copy = (PickupState)MemberwiseClone();
                copy.mergedGunIds = new List<int>(mergedGunIds);
                copy.extra = new List<object>(extra);
                return copy;
            }
        }

        private static byte EquipmentKind(PickupObject pickup)
        {
            return pickup is HealthPickup || pickup is AmmoPickup || pickup is KeyBulletPickup
                || pickup is CurrencyPickup || pickup is SilencerItem || pickup is NPCCellKeyItem ? (byte)4
                : pickup is Gun ? (byte)1 : pickup is PassiveItem ? (byte)2
                : pickup is PlayerItem ? (byte)3 : (byte)0;
        }

        private static PickupState CapturePickupState(PickupObject pickup)
        {
            Gun gun = pickup as Gun;
            if (gun != null && gun.DuctTapeMergedGunIDs != null && gun.DuctTapeMergedGunIDs.Count > 16)
                return null;
            PickupState state = CapturePickupStateCore(pickup);
            if (state == null) return null;
            bool external = false;
            if (Instance != null && Instance.pickupWireMap != null)
            {
                CompatPickupWireMap map = Instance.pickupWireMap;
                int id = map.ToWirePickupId(state.pickupId), linkedGun;
                Type layout;
                if (id < 0 || !TryMetronomeGun(state, out linkedGun, out layout, map)) return null;
                external = id >= CompatPickupWireMap.FirstExternal || linkedGun >= CompatPickupWireMap.FirstExternal;
                for (int i = 0; i < state.mergedGunIds.Count; i++)
                {
                    id = map.ToWirePickupId(state.mergedGunIds[i], true);
                    if (id < 0) return null;
                    external |= id >= CompatPickupWireMap.FirstExternal;
                }
            }
            if (PickupStateEncodedSize(state) + (external ? sizeof(ulong) : 0) > MaxPickupStateBytes) return null;
            return state;
        }

        private static PickupState CapturePickupStateCore(PickupObject pickup)
        {
            if (pickup == null || EquipmentKind(pickup) == 0) return null;
            PickupState state = new PickupState();
            state.pickupId = pickup.PickupObjectId;
            state.kind = EquipmentKind(pickup);
            state.flags = (byte)((pickup.HasBeenStatProcessed ? 2 : 0)
                | (pickup.HasProcessedStatMods ? 4 : 0));
            if (state.kind == 4)
            {
                CurrencyPickup currency = pickup as CurrencyPickup;
                KeyBulletPickup key = pickup as KeyBulletPickup;
                HealthPickup health = pickup as HealthPickup;
                AmmoPickup ammo = pickup as AmmoPickup;
                state.ammo = currency != null ? currency.currencyValue : 0;
                state.clip = key != null ? key.numberKeyBullets : 0;
                state.timeCooldown = health != null ? health.healAmount : 0f;
                state.roomCooldown = health != null ? health.armorAmount : 0;
                state.uses = ammo != null ? (int)ammo.mode : 0;
                if (pickup is NPCCellKeyItem && Instance != null)
                    state.extra.Add(Instance.IsClient ? Instance.myFloor : Instance.hostFloorCounter);
                return state;
            }
            Gun gun = pickup as Gun;
            if (gun != null)
            {
                // Duct tape changes the volley itself.  The merged-gun id list
                // is a complete deterministic descriptor: replaying the native
                // merge for each id rebuilds the identical volley (the same
                // reconstruction the recovery codec already uses).
                // The recovery inventory also stores its full, separate (up to 32)
                // merged-gun list. Its embedded ground-shaped record holds the first 16.
                if (gun.DuctTapeMergedGunIDs != null)
                    for (int i = 0; i < gun.DuctTapeMergedGunIDs.Count && i < 16; i++)
                        state.mergedGunIds.Add(gun.DuctTapeMergedGunIDs[i]);
                if (gun.HasBeenPickedUp) state.flags |= 1;
                if (gun.HasEverBeenAcquiredByPlayer) state.flags |= 8;
                if (gun.IsMinusOneGun) state.flags |= 16;
                state.ammo = Math.Max(0, gun.ammo);
                state.clip = Math.Max(0, gun.ClipShotsRemaining);
            }
            else
            {
                FieldInfo picked = pickup is PassiveItem ? PassivePickedThisRun : ActivePickedThisRun;
                if ((bool)picked.GetValue(pickup)) state.flags |= 1;
                PlayerItem active = pickup as PlayerItem;
                if (active != null)
                {
                    state.timeCooldown = Mathf.Max(0f, active.CurrentTimeCooldown);
                    state.damageCooldown = Mathf.Max(0f, active.CurrentDamageCooldown);
                    state.roomCooldown = Math.Max(0, active.CurrentRoomCooldown);
                    state.uses = Math.Max(0, active.numberOfUses);
                }
            }
            pickup.MidGameSerialize(state.extra);
            return state;
        }

        // Native drop authorization needs to know the payload fits before removing
        // the item. Measure it without serializing, allocating bytes or narrowing IDs.
        private static int PickupStateEncodedSize(PickupState state)
        {
            if (state == null || state.kind < 1 || state.kind > 4 || (state.flags & ~31) != 0 || state.extra.Count > 64)
                throw new InvalidDataException("Invalid equipment state.");
            int size = PickupStateMinimum + state.mergedGunIds.Count * 2;
            for (int i = 0; i < state.extra.Count; i++)
            {
                object value = state.extra[i];
                if (value is int || (value is float && IsFinite((float)value))) size += 5;
                else if (value is bool) size += 2;
                else if (value == null) size++;
                else if (value is string)
                {
                    int length = Encoding.UTF8.GetByteCount((string)value);
                    if (length > 512) throw new InvalidDataException("Equipment string exceeds 512 bytes.");
                    size += 3 + length;
                }
                else throw new InvalidDataException("Equipment state contains an unsupported primitive.");
            }
            if (size > MaxPickupStateBytes) throw new InvalidDataException("Equipment state exceeds the datagram budget.");
            return size;
        }

        // Only the native pair of virtual methods owns [cached gun ID, sequential kills].
        private static bool TryMetronomeLayout(PickupState state, int count, out Type layout)
        {
            layout = null;
            if (count == 0) return true;
            MetronomeItem item = PickupObjectDatabase.GetById(state.pickupId) as MetronomeItem;
            if (item == null) return true;
            Type type = item.GetType();
            if (type != typeof(MetronomeItem))
            {
                bool native;
                if (!PickupState.NativeMetronomeSubclasses.TryGetValue(type, out native))
                {
                    native = new Action<List<object>>(item.MidGameSerialize).Method.DeclaringType == typeof(MetronomeItem)
                        && new Action<List<object>>(item.MidGameDeserialize).Method.DeclaringType == typeof(MetronomeItem);
                    PickupState.NativeMetronomeSubclasses.Add(type, native);
                }
                if (!native) return true;
            }
            layout = type;
            return state.kind == 2 && count == 2;
        }

        private static bool TryMetronomeGun(PickupState state, out int gunId, out Type layout, CompatPickupWireMap ground = null)
        {
            gunId = -1;
            if (!TryMetronomeLayout(state, state.extra.Count, out layout)) return false;
            if (layout == null) return true;
            if (!(state.extra[0] is int) || !(state.extra[1] is int)) return false;
            gunId = (int)state.extra[0];
            if (ground != null) gunId = ground.ToWirePickupId(gunId, true);
            return gunId >= 0;
        }

        private static byte[] EncodePickupState(PickupState state)
        {
            return EncodePickupStateCore(state, null);
        }

        // Ground packets mark external IDs here; recovery records share their enclosing catalog.
        // Project directly into the writer without cloning the owner's two lists every half second.
        private static byte[] EncodePickupStateCore(PickupState state, CompatPickupWireMap ground,
            Func<int,byte,int> recoveryId = null, int metronomeGun = -1)
        {
            int size = PickupStateEncodedSize(state);
            int id = recoveryId != null ? recoveryId(state.pickupId, state.kind)
                : ground == null ? state.pickupId : ground.ToWirePickupId(state.pickupId);
            if ((uint)id > ushort.MaxValue || state.mergedGunIds.Count > 16
                || (state.kind != 1 && state.mergedGunIds.Count != 0))
            {
                if (ground != null) return null;
                throw new InvalidDataException("Invalid equipment state.");
            }
            Type layout;
            if (ground != null && !TryMetronomeGun(state, out metronomeGun, out layout, ground)) return null;
            bool external = id >= CompatPickupWireMap.FirstExternal || metronomeGun >= CompatPickupWireMap.FirstExternal;
            byte[] encoded = new byte[size];
            using (MemoryStream stream = new MemoryStream(encoded))
            using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                writer.Write((ushort)id);
                writer.Write(state.kind);
                writer.Write(state.flags);
                writer.Write(state.ammo);
                writer.Write(state.clip);
                writer.Write(state.timeCooldown);
                writer.Write(state.damageCooldown);
                writer.Write(state.roomCooldown);
                writer.Write(state.uses);
                writer.Write((byte)state.mergedGunIds.Count);
                for (int i = 0; i < state.mergedGunIds.Count; i++)
                {
                    int mergedId = state.mergedGunIds[i];
                    if (recoveryId != null) mergedId = recoveryId(mergedId, 1);
                    else if (ground != null) mergedId = ground.ToWirePickupId(mergedId, true);
                    if ((uint)mergedId > ushort.MaxValue)
                    {
                        if (ground != null) return null;
                        throw new InvalidDataException("Invalid equipment state.");
                    }
                    external |= mergedId >= CompatPickupWireMap.FirstExternal;
                    writer.Write((ushort)mergedId);
                }
                writer.Write((ushort)state.extra.Count);
                for (int i = 0; i < state.extra.Count; i++)
                {
                    object value = state.extra[i];
                    if (value is int) { writer.Write((byte)1); writer.Write(i == 0 && metronomeGun >= 0 ? metronomeGun : (int)value); }
                    else if (value is float) { writer.Write((byte)2); writer.Write((float)value); }
                    else if (value is bool) { writer.Write((byte)3); writer.Write((bool)value); }
                    else if (value is string)
                    {
                        byte[] text = Encoding.UTF8.GetBytes((string)value);
                        writer.Write((byte)4);
                        writer.Write((ushort)text.Length);
                        writer.Write(text);
                    }
                    // Payday cache-id strings may be null before StoreData.
                    else writer.Write((byte)5);
                }
                if (ground != null && external)
                {
                    encoded[3] |= CompatPickupWireMap.GroundExternalIdFlag;
                    if (metronomeGun >= CompatPickupWireMap.FirstExternal) encoded[3] |= CompatPickupWireMap.GroundExternalGunLinkFlag;
                }
                return encoded;
            }
        }

        private static PickupState DecodePickupState(byte[] packet, int offset, int length)
        {
            return DecodePickupStateCore(packet, offset, length, null);
        }

        private static PickupState DecodePickupStateCore(byte[] packet, int offset, int length, CompatPickupWireMap ground,
            bool recovery = false)
        {
            if (length < PickupStateMinimum || length > MaxPickupStateBytes
                || offset < 0 || offset > packet.Length - length) return null;
            try
            {
                using (MemoryStream stream = new MemoryStream(packet, offset, length, false))
                using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8))
                {
                    PickupState state = new PickupState();
                    state.pickupId = reader.ReadUInt16();
                    bool external = state.pickupId >= CompatPickupWireMap.FirstExternal;
                    if (ground != null)
                    {
                        state.pickupId = ground.FromWirePickupId(state.pickupId);
                        if (state.pickupId < 0) return null;
                    }
                    state.kind = reader.ReadByte();
                    byte flags = reader.ReadByte();
                    bool markedLink = (flags & CompatPickupWireMap.GroundExternalGunLinkFlag) != 0;
                    bool stamped = (flags & CompatPickupWireMap.GroundExternalIdFlag) != 0;
                    state.flags = ground != null ? (byte)(flags &
                        ~(CompatPickupWireMap.GroundExternalIdFlag | CompatPickupWireMap.GroundExternalGunLinkFlag))
                        : recovery ? (byte)(flags & ~CompatPickupWireMap.GroundExternalGunLinkFlag) : flags;
                    state.ammo = reader.ReadInt32();
                    state.clip = reader.ReadInt32();
                    state.timeCooldown = reader.ReadSingle();
                    state.damageCooldown = reader.ReadSingle();
                    state.roomCooldown = reader.ReadInt32();
                    state.uses = reader.ReadInt32();
                    int mergedCount = reader.ReadByte();
                    if (mergedCount > 16 || (state.kind != 1 && mergedCount > 0)) return null;
                    for (int i = 0; i < mergedCount; i++)
                    {
                        int mergedId = reader.ReadUInt16();
                        external |= mergedId >= CompatPickupWireMap.FirstExternal;
                        if (ground != null)
                        {
                            mergedId = ground.FromWirePickupId(mergedId, true);
                            if (mergedId < 0) return null;
                        }
                        state.mergedGunIds.Add(mergedId);
                    }
                    int count = reader.ReadUInt16();
                    Type layout = null;
                    if (ground != null && (stamped != (external || markedLink)
                        || !TryMetronomeLayout(state, count, out layout) || (markedLink && layout == null))) return null;
                    bool linked = layout != null;
                    if (state.kind < 1 || state.kind > 4 || (state.flags & ~31) != 0
                        || state.ammo < 0 || state.ammo > 1000000 || state.clip < 0 || state.clip > 1000000
                        || !IsFinite(state.timeCooldown) || state.timeCooldown < 0f || state.timeCooldown > 1e6f
                        || !IsFinite(state.damageCooldown) || state.damageCooldown < 0f || state.damageCooldown > 1e7f
                        || state.roomCooldown < 0 || state.roomCooldown > 1000000
                        || state.uses < 0 || state.uses > 1000000 || count > 64) return null;
                    for (int i = 0; i < count; i++)
                    {
                        byte tag = reader.ReadByte();
                        if (linked && tag != 1) return null;
                        if (tag == 1)
                        {
                            int value = reader.ReadInt32();
                            if (linked && i == 0)
                            {
                                // An old bare link can identify only an occupied stock gun slot, even if the template was stamped.
                                if (markedLink != (value >= CompatPickupWireMap.FirstExternal)) return null;
                                value = ground.FromWirePickupId(value, true);
                                if (value < 0) return null;
                            }
                            state.extra.Add(value);
                        }
                        else if (tag == 2)
                        {
                            float value = reader.ReadSingle();
                            if (!IsFinite(value)) return null;
                            state.extra.Add(value);
                        }
                        else if (tag == 3)
                        {
                            byte value = reader.ReadByte();
                            if (value > 1) return null;
                            state.extra.Add(value != 0);
                        }
                        else if (tag == 4)
                        {
                            int size = reader.ReadUInt16();
                            if (size > 512 || size > stream.Length - stream.Position) return null;
                            state.extra.Add(new UTF8Encoding(false, true).GetString(reader.ReadBytes(size)));
                        }
                        else if (tag == 5) state.extra.Add(null);
                        else return null;
                    }
                    if (state.pickupId == NpcJailKeyId && (state.kind != 4 || state.extra.Count != 1
                        || !(state.extra[0] is int) || (int)state.extra[0] <= 0
                        || (int)state.extra[0] > ushort.MaxValue)) return null;
                    return stream.Position == stream.Length ? state : null;
                }
            }
            catch (IOException) { return null; }
            catch (ArgumentException) { return null; }
        }

        // Rebuilds a duct-taped volley from the merged-gun id descriptor by
        // replaying the native merge.  Idempotent: a gun that already carries
        // exactly these merges is left untouched, and a gun carrying any other
        // merges fails closed instead of stacking modules on top.
        private static void ReconstructMergedVolley(Gun gun, PickupState state)
        {
            if (state.mergedGunIds.Count == 0) return;
            if (gun.DuctTapeMergedGunIDs != null && gun.DuctTapeMergedGunIDs.Count > 0)
            {
                bool identical = gun.DuctTapeMergedGunIDs.Count == state.mergedGunIds.Count;
                if (identical)
                    for (int i = 0; i < state.mergedGunIds.Count; i++)
                        if (gun.DuctTapeMergedGunIDs[i] != state.mergedGunIds[i]) identical = false;
                if (!identical)
                    Instance.LogBoth("Merged gun state conflicts with the recipient; keeping the local volley.");
                return;
            }
            foreach (int id in state.mergedGunIds)
            {
                Gun merged = PickupObjectDatabase.GetById(id) as Gun;
                if (merged == null) continue;
                DuctTapeItem.DuctTapeGuns(merged, gun);
            }
        }

        private void ApplyPickupState(PickupObject pickup, PickupState state, bool inventory, bool acquired = false)
        {
            if (state.kind == 4)
            {
                CurrencyPickup currency = pickup as CurrencyPickup;
                KeyBulletPickup key = pickup as KeyBulletPickup;
                HealthPickup health = pickup as HealthPickup;
                AmmoPickup ammo = pickup as AmmoPickup;
                if (currency != null) currency.currencyValue = state.ammo;
                if (key != null) key.numberKeyBullets = state.clip;
                if (health != null) { health.healAmount = state.timeCooldown; health.armorAmount = state.roomCooldown; }
                if (ammo != null && state.uses <= 2) ammo.mode = (AmmoPickup.AmmoPickupMode)state.uses;
                return;
            }
            if (!acquired) pickup.HasBeenStatProcessed = (state.flags & 2) != 0;
            pickup.HasProcessedStatMods = (state.flags & 4) != 0;
            Gun gun = pickup as Gun;
            if (gun != null)
            {
                ReconstructMergedVolley(gun, state);
                gun.HasBeenPickedUp = inventory || (state.flags & 1) != 0;
                gun.HasEverBeenAcquiredByPlayer = inventory || (state.flags & 8) != 0;
                gun.IsMinusOneGun = (state.flags & 16) != 0;
                if (gun.IsMinusOneGun)
                {
                    gun.CanBeDropped = false;
                    gun.CanBeSold = false;
                }
                if (!acquired || (state.flags & 1) != 0)
                {
                    gun.ammo = state.ammo;
                    if (inventory) gun.ClipShotsRemaining = Math.Min(state.clip, gun.ClipCapacity);
                }
            }
            else
            {
                FieldInfo picked = pickup is PassiveItem ? PassivePickedThisRun : ActivePickedThisRun;
                picked.SetValue(pickup, inventory || (state.flags & 1) != 0);
                PlayerItem active = pickup as PlayerItem;
                if (active != null)
                {
                    active.CurrentTimeCooldown = state.timeCooldown;
                    active.CurrentDamageCooldown = state.damageCooldown;
                    active.CurrentRoomCooldown = state.roomCooldown;
                    active.numberOfUses = state.uses;
                }
            }
            // The ground state prevents first-pickup rewards from firing twice.
            // Metronome also needs its new owner before restoring its gun link.
            if (!inventory || pickup is MetronomeItem)
            {
                bool previous = pickupStateReplay.IsReplaying;
                pickupStateReplay.BeginReplay();
                try { pickup.MidGameDeserialize(new List<object>(state.extra)); }
                finally { pickupStateReplay.RestoreReplay(previous); }
            }
            if (inventory && acquired && pickup is ChestTeleporterItem)
                TakeOverChestCarry((ChestTeleporterItem)pickup);
        }

        public static bool SharedPassiveDeserializePrefix()
        {
            return Instance == null || !Instance.pickupStateReplay.IsReplaying;
        }
    }
}
