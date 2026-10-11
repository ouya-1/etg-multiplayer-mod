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
        private sealed class NpcGunPayment
        {
            public EtgMultiplayerPlugin plugin;
            public UnityEngine.Object owner;
            public PlayerController player;
            public GunInventory inventory;
            public Gun gun;
            public object dungeon;
            public uint epoch;
            public int floor, removalDepth;
            public bool debitEntered, removed;
        }

        private delegate Gun NpcOwnedGun(GunInventory inventory, Gun gun);
        private static readonly MethodInfo NpcGetOwnedGun = AccessTools.Method(typeof(GunInventory), "GetOwnedCopy",
            new Type[] { typeof(Gun) });
        private static NpcOwnedGun npcOwnedGun;
        [ThreadStatic] private static NpcGunPayment npcGunPayment;
        private readonly HashSet<UnityEngine.Object> npcUncertainGunPayments = new HashSet<UnityEngine.Object>();
        private bool npcGunPaymentReady;

        private void InstallNpcGunPaymentHooks(Harmony harmony)
        {
            if (NpcGetOwnedGun == null) throw new MissingMemberException("GunInventory.GetOwnedCopy");
            npcOwnedGun = (NpcOwnedGun)Delegate.CreateDelegate(typeof(NpcOwnedGun), NpcGetOwnedGun);
            MethodInfo muncher = AccessTools.Method(typeof(GunberMuncherController), "TossPlayerEquippedGun",
                new Type[] { typeof(PlayerController) });
            MethodInfo witch = AccessTools.Method(typeof(WitchCauldronController), "TossPlayerEquippedGun",
                new Type[] { typeof(PlayerController) });
            foreach (MethodInfo entry in new MethodInfo[] { muncher, witch })
            {
                if (entry == null) throw new MissingMemberException("NPC gun payment entry");
                harmony.Patch(entry, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcGunPaymentPrefix"),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcGunPaymentFinalizer"));
            }
            harmony.Patch(muncher, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcMuncherDebitTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(GunInventory), "RemoveGunFromInventory", new Type[] { typeof(Gun) }),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcGunRemovalPrefix"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcGunRemovalFinalizer"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NpcGunRemovalTranspiler"));
            InstallNpcGunActionHooks(harmony);
            InstallNpcMuncherCycleHooks(harmony);
            npcGunPaymentReady = true;
        }

        public static bool NpcGunPaymentPrefix(UnityEngine.Object __instance, PlayerController __0, out object __state)
        {
            __state = null;
            if (npcGunPayment != null) return false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            // Neither an uncertain debit nor a nested callback is permission to charge again.
            if (!plugin.npcGunPaymentReady || !plugin.CanUseLocalNpc(__0)) return false;
            try
            {
                plugin.npcUncertainGunPayments.RemoveWhere(delegate(UnityEngine.Object owner) { return owner == null; });
                if (__instance == null || plugin.npcUncertainGunPayments.Contains(__instance)
                    || plugin.npcUncertainGunPayments.Count >= 256) return false;
                GunberMuncherController muncher = __instance as GunberMuncherController;
                WitchCauldronController witch = __instance as WitchCauldronController;
                bool muncherAllowed = muncher == null || (!muncher.IsProcessing && !muncher.ShouldGiveReward);
                if (muncher != null) plugin.CanBeginNpcMuncherPayment(muncher, ref muncherAllowed);
                if (!muncherAllowed || (witch != null && witch.IsGunInPot)) return false;
                Gun gun = __0.CurrentGun;
                if (gun == null || __0.inventory == null || !NpcHasExactGun(__0.inventory, gun)
                    || (witch != null && gun.InfiniteAmmo)) return false;
                NpcGunPayment payment = new NpcGunPayment { plugin = plugin, owner = __instance, player = __0,
                    inventory = __0.inventory, gun = gun, epoch = plugin.sessionEpoch,
                    floor = plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter,
                    dungeon = GameManager.Instance.Dungeon };
                npcGunPayment = payment;
                if (!gun.CanActuallyBeDropped(__0) || !NpcGunPaymentCurrent(payment)
                    || !ReferenceEquals(__0.CurrentGun, gun) || !NpcHasExactGun(payment.inventory, gun))
                {
                    npcGunPayment = null;
                    return false;
                }
                bool admitted = true;
                plugin.RequireNpcPaymentAuthority(payment, ref admitted);
                if (!admitted) { npcGunPayment = null; return false; }
                plugin.BeginNpcContribution(payment, ref admitted);
                if (!admitted) { npcGunPayment = null; return false; }
                __state = payment;
                plugin.EnterNpcPaymentNativeScope(payment);
                return true;
            }
            catch (Exception e) { npcGunPayment = null; plugin.ReportNpcInteractionError(e); return false; }
        }

        private static bool NpcHasExactGun(GunInventory inventory, Gun gun)
        {
            foreach (Gun owned in inventory.AllGuns)
                if (ReferenceEquals(owned, gun)) return true;
            return false;
        }

        private static bool NpcGunPaymentCurrent(NpcGunPayment payment)
        {
            EtgMultiplayerPlugin plugin = payment.plugin;
            return Instance == plugin && plugin.CanUseLocalNpc(payment.player)
                && payment.epoch == plugin.sessionEpoch
                && payment.floor == (plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter)
                && ReferenceEquals(payment.dungeon, GameManager.Instance.Dungeon)
                && ReferenceEquals(payment.inventory, payment.player.inventory);
        }

        public static Exception NpcGunPaymentFinalizer(object __state, Exception __exception)
        {
            NpcGunPayment payment = __state as NpcGunPayment;
            if (payment == null) return __exception;
            bool confirmed = false;
            try
            {
                bool uncertain = __exception != null || !payment.removed || !NpcGunPaymentCurrent(payment);
                if (uncertain)
                {
                    payment.plugin.npcUncertainGunPayments.Add(payment.owner);
                    payment.plugin.ReportNpcInteractionError(__exception
                        ?? new InvalidOperationException("NPC gun debit outcome is uncertain; no retry or refund inferred."));
                }
                payment.plugin.CompleteNpcPaymentNativeScope(payment, uncertain);
                payment.plugin.FinishNpcContribution(payment, uncertain);
                confirmed = !uncertain;
            }
            catch (Exception e) { payment.plugin.ReportNpcInteractionError(e); }
            finally
            {
                try { payment.plugin.ObserveNpcMuncherPayment(payment, confirmed); }
                catch (Exception e) { payment.plugin.ReportNpcInteractionError(e); }
                try { payment.plugin.ObserveNpcActionPayment(payment, confirmed); }
                catch (Exception e) { payment.plugin.ReportNpcInteractionError(e); }
                finally { if (ReferenceEquals(npcGunPayment, payment)) npcGunPayment = null; }
            }
            return __exception;
        }

        partial void RequireNpcPaymentAuthority(NpcGunPayment payment, ref bool admitted);
        partial void EnterNpcPaymentNativeScope(NpcGunPayment payment);
        partial void CompleteNpcPaymentNativeScope(NpcGunPayment payment, bool uncertain);
        partial void BeginNpcContribution(NpcGunPayment payment, ref bool admitted);
        partial void FinishNpcContribution(NpcGunPayment payment, bool uncertain);
        partial void ObserveNpcActionPayment(NpcGunPayment payment, bool confirmed);
        partial void InstallNpcGunActionHooks(Harmony harmony);
        partial void InstallNpcMuncherCycleHooks(Harmony harmony);
        partial void CanBeginNpcMuncherPayment(GunberMuncherController owner, ref bool allowed);
        partial void ObserveNpcMuncherPayment(NpcGunPayment payment, bool confirmed);

        public static IEnumerable<CodeInstruction> NpcMuncherDebitTranspiler(
            IEnumerable<CodeInstruction> original, MethodBase __originalMethod)
        {
            int gunLocal = -1;
            foreach (LocalVariableInfo local in __originalMethod.GetMethodBody().LocalVariables)
                if (local.LocalType == typeof(Gun))
                {
                    if (gunLocal >= 0) throw new InvalidOperationException("Ambiguous native Muncher gun local.");
                    gunLocal = local.LocalIndex;
                }
            if (gunLocal < 0) throw new MissingMemberException("Native Muncher gun local.");
            MethodInfo debit = AccessTools.Method(typeof(GunInventory), "DestroyCurrentGun", Type.EmptyTypes);
            List<CodeInstruction> body = new List<CodeInstruction>();
            int calls = 0;
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if ((copy.opcode == OpCodes.Call || copy.opcode == OpCodes.Callvirt) && Equals(copy.operand, debit))
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldloc, gunLocal);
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
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcDestroyContributedGun");
                    calls++;
                }
                body.Add(copy);
            }
            if (calls != 1) throw new InvalidOperationException("NPC payment requires one native DestroyCurrentGun call.");
            return body;
        }

        public static void NpcDestroyContributedGun(GunInventory inventory, Gun gun)
        {
            NpcGunPayment payment = npcGunPayment;
            if (payment == null) { inventory.DestroyCurrentGun(); return; }
            if (!ReferenceEquals(payment.inventory, inventory) || !ReferenceEquals(payment.gun, gun))
                throw new InvalidOperationException("NPC contribution changed before debit.");
            inventory.RemoveGunFromInventory(gun);
            if (!payment.removed || NpcHasExactGun(inventory, gun))
                throw new InvalidOperationException("NPC contribution was not removed; destruction refused.");
            UnityEngine.Object.Destroy(gun.gameObject);
        }

        public static IEnumerable<CodeInstruction> NpcGunRemovalTranspiler(IEnumerable<CodeInstruction> original)
        {
            List<CodeInstruction> body = new List<CodeInstruction>();
            int calls = 0;
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if ((copy.opcode == OpCodes.Call || copy.opcode == OpCodes.Callvirt) && Equals(copy.operand, NpcGetOwnedGun))
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NpcResolveContributedGun");
                    calls++;
                }
                body.Add(copy);
            }
            if (calls != 1) throw new InvalidOperationException("NPC payment requires one native GetOwnedCopy call.");
            return body;
        }

        public static Gun NpcResolveContributedGun(GunInventory inventory, Gun gun)
        {
            NpcGunPayment payment = npcGunPayment;
            if (payment == null || !ReferenceEquals(payment.inventory, inventory))
                return npcOwnedGun(inventory, gun);
            if (payment.removalDepth != 1 || !ReferenceEquals(payment.gun, gun) || !NpcHasExactGun(inventory, gun))
                throw new InvalidOperationException("NPC contribution instance is no longer owned.");
            return gun;
        }

        public static void NpcGunRemovalPrefix(GunInventory __instance, Gun __0, out object __state)
        {
            __state = null;
            NpcGunPayment payment = npcGunPayment;
            if (payment == null || !ReferenceEquals(payment.inventory, __instance)) return;
            if (payment.removalDepth != 0 || payment.debitEntered || !ReferenceEquals(payment.gun, __0)
                || !NpcGunPaymentCurrent(payment) || !NpcHasExactGun(__instance, __0))
                throw new InvalidOperationException("NPC debit is reentrant, stale, or no longer owns the contributed gun.");
            payment.debitEntered = true;
            payment.removalDepth++;
            __state = payment;
        }

        public static Exception NpcGunRemovalFinalizer(object __state, Exception __exception)
        {
            NpcGunPayment payment = __state as NpcGunPayment;
            if (payment == null) return __exception;
            try
            {
                payment.removed = !NpcHasExactGun(payment.inventory, payment.gun);
                if (__exception == null && !payment.removed)
                    return new InvalidOperationException("Native NPC removal did not debit the exact gun.");
            }
            catch (Exception e) { return __exception ?? e; }
            finally { payment.removalDepth--; }
            return __exception;
        }
    }
}
