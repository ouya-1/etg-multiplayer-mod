using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class PickupAcquisition
        {
            public EtgMultiplayerPlugin plugin;
            public PickupState state;
            public PlayerController player;
            public GunInventory inventory;
            public PickupObject source, acquired;
            public Gun randomInput;
            public object dungeon;
            public uint epoch, generation;
            public int floor;
            public bool attempted, busy, consumed, inserted, random, completed, rejected, allowRandom, masteryAttempted;
        }

        private sealed class PickupAcquisitionGenerationCore
        {
            private uint pickupAcquisitionGeneration;

            public uint Capture() { return pickupAcquisitionGeneration; }

            public bool Matches(uint captured) { return captured == pickupAcquisitionGeneration; }

            public void InvalidateReceipts()
            {
                unchecked { pickupAcquisitionGeneration++; }
            }
        }

        [ThreadStatic] private static PickupAcquisition pickupAcquisition;
        private readonly Dictionary<PickupState, PickupAcquisition> pickupAcquisitions
            = new Dictionary<PickupState, PickupAcquisition>();
        private readonly PickupAcquisitionGenerationCore pickupAcquisitionClock = new PickupAcquisitionGenerationCore();
        private bool pickupAcquisitionReady;

        private void InstallPickupAcquisitionHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(GunInventory), "AddGunToInventory",
                new Type[] { typeof(Gun), typeof(bool) }),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PickupGunAcquisitionTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "GetEquippedWith",
                new Type[] { typeof(PlayerItem), typeof(bool) }),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PickupActiveAcquisitionTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "ChangeToRandomGun", Type.EmptyTypes),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PickupRandomAcquisitionTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Gun), "Pickup", new Type[] { typeof(PlayerController) }),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PickupRandomEntryTranspiler"));
            HarmonyMethod oneShot = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PickupOneShotPassiveTranspiler");
            harmony.Patch(AccessTools.Method(typeof(GungeonMapItem), "Pickup", new Type[] { typeof(PlayerController) }), transpiler: oneShot);
            harmony.Patch(AccessTools.Method(typeof(ItemBlueprintItem), "Pickup", new Type[] { typeof(PlayerController) }), transpiler: oneShot);
            pickupAcquisitionReady = true;
        }

        private bool PickupAcquisitionCurrent(PickupAcquisition attempt)
        {
            return Instance == this && sessionStarted && attempt.epoch == sessionEpoch
                && pickupAcquisitionClock.Matches(attempt.generation)
                && attempt.floor == (IsClient ? myFloor : hostFloorCounter)
                && GameManager.HasInstance && ReferenceEquals(attempt.dungeon, GameManager.Instance.Dungeon)
                && attempt.player != null && ReferenceEquals(attempt.inventory, attempt.player.inventory);
        }

        private void ClearPickupAcquisitions()
        {
            pickupAcquisitionClock.InvalidateReceipts();
            pickupAcquisitions.Clear();
        }

        private static bool PickupAcquisitionOwned(PickupAcquisition attempt)
        {
            if (!attempt.inserted && ReferenceEquals(attempt.acquired, null))
                return attempt.consumed && !attempt.random;
            if (attempt.acquired == null) return false;
            Gun gun = attempt.acquired as Gun;
            if (gun != null) return attempt.inventory.AllGuns.Contains(gun);
            PlayerItem active = attempt.acquired as PlayerItem;
            if (active != null) return attempt.player.activeItems.Contains(active);
            PassiveItem passive = attempt.acquired as PassiveItem;
            return passive != null && attempt.player.passiveItems.Contains(passive);
        }

        private bool TryAcquireSharedEquipment(PickupState state, PickupObject pickup, PlayerController player)
        {
            if (!pickupAcquisitionReady || player == null || player.inventory == null
                || !GameManager.HasInstance || GameManager.Instance.Dungeon == null
                || pickupAcquisition != null) return false;
            PickupAcquisition attempt;
            if (!pickupAcquisitions.TryGetValue(state, out attempt))
            {
                if (pickupAcquisitions.Count >= 512) return false;
                attempt = new PickupAcquisition { plugin = this, state = state, player = player,
                    inventory = player.inventory, epoch = sessionEpoch, generation = pickupAcquisitionClock.Capture(),
                    floor = IsClient ? myFloor : hostFloorCounter, dungeon = GameManager.Instance.Dungeon };
                pickupAcquisitions.Add(state, attempt);
            }
            if (attempt.busy || !ReferenceEquals(attempt.player, player) || !PickupAcquisitionCurrent(attempt))
                return false;
            if (attempt.rejected) return false;
            if (attempt.completed) return true;
            bool previous = applyingPickupGrant;
            GameObject staged = null;
            attempt.busy = true;
            pickupAcquisition = attempt;
            pickupGrantAndIdentity.BeginGrant();
            try
            {
                if (!attempt.attempted)
                {
                    if (IsClient && pendingLocalDrops.Count > 0) return false;
                    if (pickup == null)
                    {
                        PickupObject prefab = PickupObjectDatabase.GetById(state.pickupId);
                        if (prefab == null || EquipmentKind(prefab) != state.kind) return false;
                        staged = UnityEngine.Object.Instantiate(prefab.gameObject, player.CenterPosition, Quaternion.identity);
                        if (staged == null) return false;
                        pickup = staged.GetComponent<PickupObject>();
                    }
                    if (pickup == null || EquipmentKind(pickup) != state.kind
                        || pickup.PickupObjectId != state.pickupId) return false;
                    if ((pickup is Gun && player.inventory.AllGuns.Contains((Gun)pickup))
                        || (pickup is PlayerItem && player.activeItems.Contains((PlayerItem)pickup))
                        || (pickup is PassiveItem && player.passiveItems.Contains((PassiveItem)pickup)))
                    {
                        staged = null;
                        attempt.rejected = PickupAcquisitionCurrent(attempt);
                        return false;
                    }
                    if (staged != null) ApplyPickupState(pickup, state, false);
                    if (!PickupAcquisitionCurrent(attempt)) return false;
                    pickup.gameObject.SetActive(true);
                    PlayerItem active = pickup as PlayerItem;
                    if (active != null) active.ForceAsExtant = true;
                    if (pickup == null || !PickupAcquisitionCurrent(attempt)) return false;
                    attempt.source = pickup;
                    bool returned = false;
                    try
                    {
                        attempt.attempted = true;
                        pickup.Pickup(player);
                        returned = true;
                    }
                    catch (Exception e) { ReportNpcInteractionError(e); }
                    // Passives retain the exact ground instance; guns are cloned and duplicate
                    // actives are destroyed, so those require native branch receipts below.
                    if (pickup is PassiveItem && player.passiveItems.Contains((PassiveItem)pickup))
                    {
                        attempt.acquired = pickup;
                        attempt.inserted = true;
                        attempt.consumed = true;
                    }
                    if (returned && !attempt.consumed)
                    {
                        attempt.rejected = PickupAcquisitionCurrent(attempt);
                        return false;
                    }
                }
                if (!PickupAcquisitionCurrent(attempt) || !attempt.consumed
                    || !PickupAcquisitionOwned(attempt)) return false;
                if (attempt.inserted && !attempt.random)
                {
                    if (attempt.acquired == null) return false;
                    ApplyPickupState(attempt.acquired, state, true, acquired: true);
                    if (state.kind == 2)
                    {
                        if (attempt.masteryAttempted) return false;
                        attempt.masteryAttempted = true;
                        CountMasteryTokenPickup(player, state);
                    }
                }
                if (!PickupAcquisitionCurrent(attempt) || !PickupAcquisitionOwned(attempt)) return false;
                MarkAcquiredEquipmentEncountered(attempt.acquired ?? attempt.source);
                attempt.completed = true;
                return true;
            }
            catch (Exception e) { ReportNpcInteractionError(e); return false; }
            finally
            {
                pickupGrantAndIdentity.RestoreGrant(previous);
                pickupAcquisition = null;
                attempt.busy = false;
                if (!attempt.attempted && !attempt.rejected && !PickupAcquisitionCurrent(attempt))
                    pickupAcquisitions.Remove(state);
                if (staged != null && !attempt.consumed && (!attempt.attempted || attempt.rejected))
                    UnityEngine.Object.Destroy(staged);
            }
        }

        private static void RecordPickupGun(GunInventory inventory, Gun input, Gun result, bool inserted)
        {
            PickupAcquisition attempt = pickupAcquisition;
            if (attempt == null) return;
            try
            {
                if (!attempt.plugin.PickupAcquisitionCurrent(attempt)
                    || !ReferenceEquals(attempt.inventory, inventory)
                    || !ReferenceEquals(input, attempt.randomInput ?? attempt.source)
                    || result == null || !inventory.AllGuns.Contains(result)) return;
                if (attempt.consumed) return;
                attempt.acquired = result;
                attempt.inserted = inserted;
                attempt.random = attempt.randomInput != null;
                attempt.consumed = true;
                // Tag the exact inserted/returned instance before native pickup callbacks can
                // drop it into the generic share path. The ordinary receipt still owns proof.
                attempt.plugin.ObserveNpcAcquisitionObject(attempt, result);
            }
            catch (Exception e) { attempt.plugin.ReportNpcInteractionError(e); }
        }

        partial void ObserveNpcAcquisitionObject(PickupAcquisition attempt, PickupObject result);

        public static void PickupGunInserted(List<Gun> list, Gun gun, GunInventory inventory, Gun input)
        {
            list.Add(gun);
            if (ReferenceEquals(list, inventory.AllGuns)) RecordPickupGun(inventory, input, gun, true);
        }

        public static Gun PickupGunReturned(Gun result, GunInventory inventory, Gun input)
        {
            RecordPickupGun(inventory, input, result, false);
            return result;
        }

        private static void RecordPickupActive(PlayerController player, PlayerItem input, bool inserted)
        {
            PickupAcquisition attempt = pickupAcquisition;
            if (attempt == null) return;
            try
            {
                if (attempt.plugin.PickupAcquisitionCurrent(attempt)
                    && ReferenceEquals(attempt.player, player) && ReferenceEquals(attempt.source, input)
                    && !attempt.consumed)
                {
                    attempt.acquired = inserted ? input : null;
                    attempt.inserted = inserted;
                    attempt.consumed = true;
                }
            }
            catch (Exception e) { attempt.plugin.ReportNpcInteractionError(e); }
        }

        public static void PickupActiveInserted(List<PlayerItem> list, PlayerItem item, PlayerController player,
            PlayerItem input)
        {
            list.Add(item);
            if (ReferenceEquals(list, player.activeItems) && ReferenceEquals(item, input))
                RecordPickupActive(player, input, true);
        }

        public static void PickupActiveConsumed(UnityEngine.Object target, PlayerController player, PlayerItem input)
        {
            bool exact = ReferenceEquals(target, input.gameObject);
            UnityEngine.Object.Destroy(target);
            if (exact) RecordPickupActive(player, input, false);
        }

        public static void PickupOneShotPassiveConsumed(UnityEngine.Object target, PassiveItem input, PlayerController player)
        {
            bool exact = ReferenceEquals(target, input.gameObject);
            UnityEngine.Object.Destroy(target);
            PickupAcquisition attempt = pickupAcquisition;
            if (exact && attempt != null && ReferenceEquals(attempt.source, input)
                && ReferenceEquals(attempt.player, player) && attempt.plugin.PickupAcquisitionCurrent(attempt))
                attempt.consumed = true;
        }

        public static Gun PickupRandomGunAdd(GunInventory inventory, Gun input, bool makeActive)
        {
            PickupAcquisition attempt = pickupAcquisition;
            if (attempt == null || !attempt.allowRandom || attempt.source == null || !(attempt.source is Gun)
                || !attempt.player.CharacterUsesRandomGuns || !ReferenceEquals(inventory, attempt.inventory))
                return inventory.AddGunToInventory(input, makeActive);
            Gun previous = attempt.randomInput;
            attempt.randomInput = input;
            try { return inventory.AddGunToInventory(input, makeActive); }
            finally { attempt.randomInput = previous; }
        }

        public static void PickupRandomEntry(PlayerController player, Gun input)
        {
            PickupAcquisition attempt = pickupAcquisition;
            if (attempt == null || !ReferenceEquals(attempt.player, player) || !ReferenceEquals(attempt.source, input))
            {
                player.ChangeToRandomGun();
                return;
            }
            bool previous = attempt.allowRandom;
            attempt.allowRandom = true;
            try { player.ChangeToRandomGun(); }
            finally { attempt.allowRandom = previous; }
        }

        public static IEnumerable<CodeInstruction> PickupRandomEntryTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo change = AccessTools.Method(typeof(PlayerController), "ChangeToRandomGun", Type.EmptyTypes);
            List<CodeInstruction> body = new List<CodeInstruction>();
            int calls = 0;
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (copy.Calls(change))
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(copy.labels);
                    copy.labels.Clear();
                    for (int b = copy.blocks.Count - 1; b >= 0; b--)
                        if (copy.blocks[b].blockType != ExceptionBlockType.EndExceptionBlock)
                        {
                            load.blocks.Insert(0, copy.blocks[b]);
                            copy.blocks.RemoveAt(b);
                        }
                    body.Add(load);
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PickupRandomEntry");
                    calls++;
                }
                body.Add(copy);
            }
            if (calls != 1) throw new InvalidOperationException("Native pickup random entry shape changed.");
            return body;
        }

        private static void AddPickupAcquisitionLoads(List<CodeInstruction> body, CodeInstruction call)
        {
            CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
            load.labels.AddRange(call.labels);
            call.labels.Clear();
            for (int i = call.blocks.Count - 1; i >= 0; i--)
                if (call.blocks[i].blockType != ExceptionBlockType.EndExceptionBlock)
                {
                    load.blocks.Insert(0, call.blocks[i]);
                    call.blocks.RemoveAt(i);
                }
            body.Add(load);
            body.Add(new CodeInstruction(OpCodes.Ldarg_1));
        }

        public static IEnumerable<CodeInstruction> PickupOneShotPassiveTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo destroy = AccessTools.Method(typeof(UnityEngine.Object), "Destroy", new Type[] { typeof(UnityEngine.Object) });
            List<CodeInstruction> body = new List<CodeInstruction>();
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (copy.Calls(destroy))
                {
                    AddPickupAcquisitionLoads(body, copy);
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PickupOneShotPassiveConsumed");
                }
                body.Add(copy);
            }
            return body;
        }

        public static IEnumerable<CodeInstruction> PickupGunAcquisitionTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo add = AccessTools.Method(typeof(List<Gun>), "Add");
            List<CodeInstruction> body = new List<CodeInstruction>();
            int adds = 0, returns = 0;
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (copy.Calls(add))
                {
                    AddPickupAcquisitionLoads(body, copy);
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PickupGunInserted");
                    adds++;
                }
                else if (copy.opcode == OpCodes.Ret)
                {
                    AddPickupAcquisitionLoads(body, copy);
                    body.Add(new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "PickupGunReturned")));
                    returns++;
                }
                body.Add(copy);
            }
            if (adds != 1 || returns == 0) throw new InvalidOperationException("Native gun acquisition shape changed.");
            return body;
        }

        public static IEnumerable<CodeInstruction> PickupActiveAcquisitionTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo add = AccessTools.Method(typeof(List<PlayerItem>), "Add");
            MethodInfo destroy = AccessTools.Method(typeof(UnityEngine.Object), "Destroy",
                new Type[] { typeof(UnityEngine.Object) });
            List<CodeInstruction> body = new List<CodeInstruction>();
            int adds = 0, destroys = 0;
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (copy.Calls(add) || copy.Calls(destroy))
                {
                    bool insert = copy.Calls(add);
                    AddPickupAcquisitionLoads(body, copy);
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                        insert ? "PickupActiveInserted" : "PickupActiveConsumed");
                    if (insert) adds++; else destroys++;
                }
                body.Add(copy);
            }
            if (adds != 1 || destroys != 1) throw new InvalidOperationException("Native active acquisition shape changed.");
            return body;
        }

        public static IEnumerable<CodeInstruction> PickupRandomAcquisitionTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo add = AccessTools.Method(typeof(GunInventory), "AddGunToInventory",
                new Type[] { typeof(Gun), typeof(bool) });
            List<CodeInstruction> body = new List<CodeInstruction>();
            int calls = 0;
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (copy.Calls(add))
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PickupRandomGunAdd");
                    calls++;
                }
                body.Add(copy);
            }
            if (calls != 1) throw new InvalidOperationException("Native random acquisition shape changed.");
            return body;
        }
    }
}
