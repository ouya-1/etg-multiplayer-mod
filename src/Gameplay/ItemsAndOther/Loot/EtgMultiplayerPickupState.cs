using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPickupStateBytes = PickupWire.MaxPickupStateBytes;
        private const int PickupStateMinimum = PickupWire.StateMinimum;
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
            public float bonusCurse;
            public bool pedestalMimic;
            public long bottleSource, bottleTx;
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

        private static bool WasPlayerEquipment(PickupObject pickup)
        {
            Gun gun = pickup as Gun;
            if (gun != null) return gun.HasBeenPickedUp;
            if (pickup is PassiveItem) return (bool)PassivePickedThisRun.GetValue(pickup);
            return pickup is PlayerItem && (bool)ActivePickedThisRun.GetValue(pickup);
        }

        private static PickupState CapturePickupState(PickupObject pickup)
        {
            Gun gun = pickup as Gun;
            if (gun != null && gun.DuctTapeMergedGunIDs != null && gun.DuctTapeMergedGunIDs.Count > 16)
                return null;
            PickupState state = CapturePickupStateCore(pickup);
            if (state == null) return null;
            // Native Drop copies the flask counter, but MidGameSerialize omits it.
            if ((state.flags & 1) != 0 && pickup.GetType() == typeof(EstusFlaskItem))
                state.extra.Add(((EstusFlaskItem)pickup).RemainingDrinks);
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

        private static StatModifier[] EquipmentModifiers(PickupObject pickup)
        {
            if (pickup is Gun) return ((Gun)pickup).passiveStatModifiers;
            if (pickup is PassiveItem) return ((PassiveItem)pickup).passiveStatModifiers;
            return pickup is PlayerItem ? ((PlayerItem)pickup).passiveStatModifiers : null;
        }

        private static float AppendedCurse(PickupObject pickup)
        {
            StatModifier[] modifiers = EquipmentModifiers(pickup);
            if (modifiers == null || modifiers.Length == 0) return 0f;
            PickupObject prefab = PickupObjectDatabase.GetById(pickup.PickupObjectId);
            if (prefab == null || pickup == prefab) return 0f;
            StatModifier[] inherent = EquipmentModifiers(prefab);
            float amount = 0f;
            for (int index = inherent == null ? 0 : inherent.Length; index < modifiers.Length; index++)
            {
                StatModifier modifier = modifiers[index];
                if (modifier.statToBoost == PlayerStats.StatType.Curse
                    && modifier.modifyType == StatModifier.ModifyMethod.ADDITIVE) amount += modifier.amount;
            }
            return amount;
        }

        private static PickupState CapturePickupStateCore(PickupObject pickup)
        {
            if (pickup == null || EquipmentKind(pickup) == 0) return null;
            PickupState state = new PickupState();
            state.pickupId = pickup.PickupObjectId;
            state.kind = EquipmentKind(pickup);
            state.bonusCurse = AppendedCurse(pickup);
            state.flags = (byte)((WasPlayerEquipment(pickup) ? 1 : 0) | (pickup.HasBeenStatProcessed ? 2 : 0)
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
                if (gun.HasEverBeenAcquiredByPlayer) state.flags |= 8;
                if (gun.IsMinusOneGun) state.flags |= 16;
                state.ammo = Math.Max(0, gun.ammo);
                state.clip = Math.Max(0, gun.ClipShotsRemaining);
            }
            else
            {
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
            EmptyBottleItem bottle = pickup as EmptyBottleItem;
            SharedKeyPacket receipt;
            if (bottle != null && bottle.Contents != EmptyBottleItem.EmptyBottleContents.NONE && Instance != null
                && Instance.sharedKeysLocalState.sharedKeyBottles.TryGetValue(bottle, out receipt))
            {
                state.bottleSource = receipt.TargetId;
                state.bottleTx = receipt.TxId;
            }
            return state;
        }

        // Native drop authorization needs to know the payload fits before removing
        // the item. Measure it without serializing, allocating bytes or narrowing IDs.
        private static int PickupStateEncodedSize(PickupState state)
        {
            if (state == null || state.kind < 1 || state.kind > 4 || (state.flags & ~31) != 0 || state.extra.Count > 64)
                throw new InvalidDataException("Invalid equipment state.");
            int size = PickupStateMinimum + state.mergedGunIds.Count * 2;
            if (state.bottleSource != 0) size += 16;
            if (state.pedestalMimic || state.bonusCurse != 0f) size += 5;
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
                if (state.bottleSource != 0)
                {
                    writer.Write(state.bottleSource);
                    writer.Write(state.bottleTx);
                }
                if (state.pedestalMimic || state.bonusCurse != 0f)
                {
                    writer.Write(state.pedestalMimic);
                    writer.Write(state.bonusCurse);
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
                    long tail = stream.Length - stream.Position;
                    if (tail == 16 || tail == 21)
                    {
                        if (state.kind != 3 || state.pickupId != 558 || count != 1 || !(state.extra[0] is int)) return null;
                        int contents = (int)state.extra[0];
                        if (contents != 1 && contents != 2 && contents != 3 && contents != 6 && contents != 8) return null;
                        state.bottleSource = reader.ReadInt64();
                        state.bottleTx = reader.ReadInt64();
                        if (state.bottleSource <= 0 || state.bottleTx <= 0) return null;
                    }
                    if (stream.Position == stream.Length) return state;
                    if (stream.Length - stream.Position != 5) return null;
                    byte mimic = reader.ReadByte();
                    state.bonusCurse = reader.ReadSingle();
                    if (mimic > 1 || !IsFinite(state.bonusCurse)
                        || (state.kind == 4 && state.bonusCurse != 0f) || (mimic == 0 && state.bonusCurse == 0f)) return null;
                    state.pedestalMimic = mimic != 0;
                    return state;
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

        private static System.Collections.IEnumerator RestoreChargeCapacityAfterStart(PlayerItem active, int capacity)
        {
            yield return null;
            active.m_cachedNumberOfUses = capacity;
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
            if (state.bonusCurse != 0f && AppendedCurse(pickup) == 0f)
            {
                StatModifier[] modifiers = EquipmentModifiers(pickup);
                Array.Resize(ref modifiers, modifiers == null ? 1 : modifiers.Length + 1);
                modifiers[modifiers.Length - 1] = new StatModifier { statToBoost = PlayerStats.StatType.Curse,
                    modifyType = StatModifier.ModifyMethod.ADDITIVE, amount = state.bonusCurse };
                if (pickup is Gun) ((Gun)pickup).passiveStatModifiers = modifiers;
                else if (pickup is PassiveItem) ((PassiveItem)pickup).passiveStatModifiers = modifiers;
                else ((PlayerItem)pickup).passiveStatModifiers = modifiers;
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
                if (!inventory && pickup.PickupObjectId == 735 && pickup is PlayerOrbitalItem)
                {
                    PlayerOrbital orbital = ((PlayerOrbitalItem)pickup).OrbitalPrefab;
                    BabyDragunController baby = orbital != null ? orbital.GetComponent<BabyDragunController>() : null;
                    tk2dBaseSprite head = baby != null && baby.HeadAnimator != null ? baby.HeadAnimator.sprite : null;
                    if (head != null && pickup.sprite != null) pickup.sprite.SetSprite(head.Collection, head.spriteId);
                }
                FieldInfo picked = pickup is PassiveItem ? PassivePickedThisRun : ActivePickedThisRun;
                picked.SetValue(pickup, inventory || (state.flags & 1) != 0);
                PlayerItem active = pickup as PlayerItem;
                if (active != null)
                {
                    active.CurrentTimeCooldown = state.timeCooldown;
                    active.CurrentDamageCooldown = state.damageCooldown;
                    active.CurrentRoomCooldown = state.roomCooldown;
                    active.numberOfUses = state.uses;
                    if (!inventory && (state.flags & 1) != 0 && state.extra.Count == 1
                        && active.GetType() == typeof(EstusFlaskItem) && state.extra[0] is int)
                    {
                        EstusFlaskItem flask = (EstusFlaskItem)active;
                        int remaining = (int)state.extra[0];
                        if (remaining >= 0 && remaining <= flask.numDrinksPerFloor)
                        {
                            flask.m_remainingDrinksThisFloor = remaining;
                            flask.sprite.SetSprite(remaining > 0 ? flask.HasDrinkSprite : flask.NoDrinkSprite);
                        }
                    }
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
            if (state.bottleSource != 0 && pickup is EmptyBottleItem && (inventory || ((EmptyBottleItem)pickup).ForceAsExtant))
                sharedKeysLocalState.sharedKeyBottles[(EmptyBottleItem)pickup] = new SharedKeyPacket {
                    TargetId = state.bottleSource, TxId = state.bottleTx };
            if (inventory && acquired && pickup is ChestTeleporterItem)
                TakeOverChestCarry((ChestTeleporterItem)pickup);
        }

        // A value adapter: observations and replicas always use this plugin's existing currency state.
        internal struct WorldCoinViewPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal WorldCoinViewPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal EtgMultiplayerCurrencyState State { get { return owner.currencyState; } }
            internal bool Started { get { return owner.sessionStarted; } }
            internal bool IsClient { get { return owner.IsClient; } }
            internal bool Hosting { get { return owner.hosting; } }
            internal bool SpawningReplica { get { return owner.spawningSharedPickup; } }
            internal bool ClientFloorPending
            { get { return owner.pendingStartSeen || owner.followLoadTimer >= 0f || owner.clientLoadingFloor != null; } }
            internal int LocalFloor { get { return owner.myFloor; } }
            internal int HostFloor { get { return owner.hostFloorCounter; } }
            internal byte LocalSlot { get { return owner.mySlot; } }
            internal static bool PersonalSpill { get { return personalWalletCoinDepth > 0; } }
            internal static GameManager Game { get { return GameManager.Instance; } }
            internal static float Now { get { return Time.unscaledTime; } }
            internal static float PersonalLifespan
            { get { return PersonalCoinRules.ResolveLifespanSeconds(BankBagItem.cachedCoinLifespan); } }

            internal static bool Tracing { get { return !string.IsNullOrEmpty(groundLootTracePath) && groundLootTraceLines < 600; } }
            internal static void Trace(string line) { SweepTrace(line); }
            internal void Log(string line) { owner.LogBoth(line); }
            internal bool LoadingForCoins() { return owner.IsLoadingLevelForCoins(); }
            internal bool IsPendingDrop(int id) { return owner.pendingLocalDrops.ContainsKey(id); }
            internal bool IsNetworkPickup(int id) { return owner.netPickupsByObject.ContainsKey(id); }
            internal int WireId(CurrencyPickup coin) { return owner.CoinWirePickupId(coin); }
            internal CurrencyPickup PickupFromWire(ushort wireId) { return owner.CoinPickupFromWire(wireId); }
            internal static bool HasPickupDatabase { get { return PickupObjectDatabase.HasInstance; } }
            internal static CurrencyPickup StockCoin(int id) { return PickupObjectDatabase.GetById(id) as CurrencyPickup; }
            internal static bool Finite(float value) { return IsFinite(value); }
            internal static Dungeonator.RoomHandler RoomAt(Vector2 position) { return CoinAttractRoomAt(position); }
            internal Vector2 CollectorPosition(byte slot, Vector2 fallback) { return owner.CoinCollectorPosition(slot, fallback); }

            internal bool AcceptPacket(ref byte[] packet) { return owner.AcceptCoinPacket(ref packet); }
            internal void AdvanceCut() { owner.TryAdvanceHostCoinCut(); }
            internal void RecordTeamMint(WorldCoin world) { owner.RecordHostRecentTeamMint(world); }
            internal void PublishSpawn(WorldCoin world) { owner.BroadcastWorldPacket(owner.BuildCoinSpawn(world)); }
            internal void CompleteAdopted(uint id) { owner.TryCompleteAdoptedCoinsForId(id); }
            internal void RequestBaseline(string reason) { owner.RequestIncomeBaseline(reason); }
            internal void AnnounceRemoval(uint id) { owner.HostAnnounceCoinRemoval(id); }
            internal void ClearBaselineDeliveries() { owner.coinBaselineDeliveries.Clear(); }
            internal void CancelRemoveInstallIfAllowed()
            {
                if (owner.recoveryReadiness.GameplayAllowed) owner.recoveryReadiness.CancelInstall("coin-remove-incomplete");
            }

            internal const int CoinSpawnPacketSize = EtgMultiplayerPlugin.CoinSpawnPacketSize;
            internal const int CoinRemovePacketSize = EtgMultiplayerPlugin.CoinRemovePacketSize;
            internal const byte CoinPhaseGrounded = EtgMultiplayerPlugin.CoinPhaseGrounded;
            internal const byte CoinPhaseExpired = EtgMultiplayerPlugin.CoinPhaseExpired;
            internal const float CoinAnnounceRetrySeconds = EtgMultiplayerPlugin.CoinAnnounceRetrySeconds;
            internal const float CoinWirePoseDeadZoneSq = EtgMultiplayerPlugin.CoinWirePoseDeadZoneSq;
            internal const float CoinAudioThrottleSeconds = EtgMultiplayerPlugin.CoinAudioThrottleSeconds;
            internal const float CoinSpawnResendSeconds = EtgMultiplayerPlugin.CoinSpawnResendSeconds;
            internal const float CoinSpawnResendWindowSeconds = EtgMultiplayerPlugin.CoinSpawnResendWindowSeconds;
            internal const int CoinSpawnResendBudget = EtgMultiplayerPlugin.CoinSpawnResendBudget;

            internal static void CacheNativeView(WorldCoin world, CurrencyPickup coin)
            {
                world.cachedMover = coin.GetComponent<PickupMover>();
                world.cachedDebris = coin.debris;
                world.cachedRenderer = coin.renderer;
                world.cachedSprite = coin.sprite;
            }

            internal static void DisablePersonalMover(WorldCoin coin)
            {
                if (coin.cachedMover != null) coin.cachedMover.enabled = false;
                coin.personalMoverDisabled = true;
            }

            internal CurrencyPickup Spawn(CurrencyPickup template, Vector2 position, out GameObject go)
            {
                bool previousSpawning = owner.spawningSharedPickup;
                owner.pickupsLocalState.spawn.Enter();
                try
                {
                    go = SpawnManager.SpawnDebris(template.gameObject,
                        new Vector3(position.x, position.y, 0f), Quaternion.identity);
                }
                finally { owner.pickupsLocalState.spawn.Restore(previousSpawning); }
                return go != null ? go.GetComponent<CurrencyPickup>() : null;
            }

            internal static void ShowReplica(WorldCoin coin, CurrencyPickup replica)
            {
                coin.cachedMover = replica.GetComponent<PickupMover>();
                coin.cachedRenderer = replica.renderer;
                coin.cachedSprite = replica.sprite;
                replica.PreventPickup = false;
                if (coin.cachedRenderer != null) coin.cachedRenderer.enabled = true;
                if (coin.cachedSprite != null) coin.cachedSprite.color = Color.white;
            }

            internal static void DropReplica(WorldCoin coin, GameObject go)
            {
                DebrisObject debris = go.GetOrAddComponent<DebrisObject>();
                coin.cachedDebris = debris;
                debris.shouldUseSRBMotion = true;
                debris.angularVelocity = 0f;
                debris.Priority = EphemeralObject.EphemeralPriority.Critical;
                debris.canRotate = false;
                // 位置由权威端的生成位姿给定，所以不掷速度：原地落下，落点就是权威位置。
                debris.Trigger(Vector3.zero, 0.05f);
            }

            internal static void MoveRestingReplica(WorldCoin coin)
            {
                DebrisObject debris = coin.pickup.gameObject.GetComponent<DebrisObject>();
                if (debris != null && !debris.Static) return;   // 本地还在弹跳，等它落定再说
                // #382：死区按「副本现在显示在哪」判断，而不是按记录位姿。否则本地还在弹跳时到来的那一包
                // 已把记录位姿改成目标，落地后同一位姿的重播/基线会被死区挡掉，副本永远停在本地落点。
                Vector2 shown = coin.pickup.transform.position;
                if ((shown - coin.position).sqrMagnitude <= CoinWirePoseDeadZoneSq) return;
                coin.pickup.transform.position = new Vector3(coin.position.x, coin.position.y, coin.pickup.transform.position.z);
                if (coin.pickup.specRigidbody != null) coin.pickup.specRigidbody.Reinitialize();
            }

            internal static void Destroy(GameObject go) { UnityEngine.Object.Destroy(go); }
            internal static void PlayAudio(string eventName, GameObject target)
            {
                try { AkSoundEngine.PostEvent(eventName, target); }
                catch (Exception) { }
            }
        }

        private int CoinWirePickupId(CurrencyPickup coin)
        {
            int id = coin.PickupObjectId;
            return pickupWireMap != null && PickupObjectDatabase.GetById(id) is CurrencyPickup
                ? pickupWireMap.ToWirePickupId(id) : -1;
        }

        private CurrencyPickup CoinPickupFromWire(ushort wireId)
        {
            int local = pickupWireMap == null ? -1 : pickupWireMap.FromWirePickupId(wireId);
            return local < 0 ? null : PickupObjectDatabase.GetById(local) as CurrencyPickup;
        }

        private Vector2 CoinCollectorPosition(byte collectorSlot, Vector2 fallback)
        {
            int slot = IsClient ? mySlot : 0;
            if (collectorSlot == slot)
            {
                PlayerController player = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
                if (player != null) return player.transform.position;
                return fallback;
            }
            Peer ghost;
            if (remotePlayers.TryGetValue(collectorSlot, out ghost) && ghost.hasPos) return ghost.netPos;
            return fallback;
        }

        private void ObserveWorldCoin(CurrencyPickup coin)
        { WorldCoinPresentation.ObserveWorldCoin(new WorldCoinViewPort(this), coin); }

        private bool ContainsAnnouncedCoin(int instanceId)
        { return WorldCoinPresentation.ContainsAnnouncedCoin(currencyState, instanceId); }

        private void RegisterHostWorldCoin(CurrencyPickup coin, Vector2 position, int personalOwnerSlot = -1)
        { WorldCoinPresentation.RegisterHostWorldCoin(new WorldCoinViewPort(this), coin, position, personalOwnerSlot); }

        private void HandleCoinSpawn(byte[] packet)
        { WorldCoinPresentation.HandleCoinSpawn(new WorldCoinViewPort(this), packet); }

        private void FollowCoinWirePose(WorldCoin coin, Vector2 pose)
        { WorldCoinPresentation.FollowCoinWirePose(currencyState, coin, pose); }

        private void HandleCoinRemove(byte[] packet)
        { WorldCoinPresentation.HandleCoinRemove(new WorldCoinViewPort(this), packet); }

        private void CreateCoinReplica(WorldCoin coin, CurrencyPickup template)
        { WorldCoinPresentation.CreateCoinReplica(new WorldCoinViewPort(this), coin, template); }

        private void DestroyCoinReplica(uint coinId)
        { WorldCoinPresentation.DestroyCoinReplica(currencyState, coinId); }

        private static string CoinPickupEventName(int pickupId)
        { return WorldCoinPresentation.CoinPickupEventName(pickupId); }

        private string PersonalCoinPickupEventName(uint coinId, uint revision, byte ownerSlot, int amount)
        { return WorldCoinPresentation.PersonalCoinPickupEventName(new WorldCoinViewPort(this), coinId, revision, ownerSlot, amount); }

        private void TryPlayCoinAudio(string eventName, GameObject target)
        { WorldCoinPresentation.TryPlayCoinAudio(currencyState, eventName, target); }

        private void StartCoinFlight(uint coinId, byte collectorSlot)
        { WorldCoinPresentation.StartCoinFlight(new WorldCoinViewPort(this), coinId, collectorSlot); }

        private void RetireCoinView(WorldCoin coin)
        { WorldCoinPresentation.RetireCoinView(currencyState, coin); }

        private bool TryExpireWorldCoin(WorldCoin coin, bool announce)
        { return WorldCoinPresentation.TryExpireWorldCoin(new WorldCoinViewPort(this), coin, announce); }

        private void ResendGroundedCoinSpawns(float now)
        { WorldCoinPresentation.ResendGroundedCoinSpawns(new WorldCoinViewPort(this), now); }

        public static bool SharedPassiveDeserializePrefix()
        {
            return Instance == null || !Instance.pickupStateReplay.IsReplaying;
        }
    }
}
