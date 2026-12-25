using System;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void InstallScopedTeamSynergyHooks(Harmony harmony)
        {
            HarmonyMethod replace = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ScopedTeamSynergyCalls");
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(TableFlipItem), "HandleHeatEffectsCR")), transpiler: replace);
            harmony.Patch(AccessTools.Method(typeof(TableFlipItem), "HandleRadialIndicator"), transpiler: replace);
            harmony.Patch(AccessTools.Method(typeof(GoopDefinitionModificationSynergyProcessor), "Awake"), transpiler: replace);
            harmony.Patch(AccessTools.Method(typeof(BurningHandModifier), "HandleProjectileMod"), transpiler: replace);
            harmony.Patch(AccessTools.Method(typeof(AmmoThresholdTransformation), "GetAmmoPercentage"), transpiler: replace);
        }

        private static System.Collections.Generic.IEnumerable<CodeInstruction> ScopedTeamSynergyCalls(
            System.Collections.Generic.IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo native = AccessTools.Method(typeof(PlayerController), "AnyoneHasActiveBonusSynergy");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ScopedTeamSynergy");
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(native)) instruction.operand = replacement;
                yield return instruction;
            }
        }

        private static bool ScopedTeamSynergy(CustomSynergyType synergy, out int count)
        {
            EtgMultiplayerPlugin p = Instance;
            count = 0;
            if ((synergy != CustomSynergyType.HIDDEN_TECH_FLARE || p == null || !p.sessionStarted
                || !p.IsCoopDown(p.IsClient ? p.mySlot : 0))
                && PlayerController.AnyoneHasActiveBonusSynergy(synergy, out count)) return true;
            if (p == null || !p.sessionStarted) return false;
            for (int slot = 0; slot <= MaxPeers; slot++)
                if (slot != (p.IsClient ? p.mySlot : 0) && p.RemoteHasLoadoutSynergy(slot, synergy)) count++;
            return count != 0;
        }

        private sealed class SynergyEquipment
        {
            internal string text;
            internal readonly System.Collections.Generic.HashSet<int> ids = new System.Collections.Generic.HashSet<int>();
        }

        private readonly SynergyEquipment[] synergyEquipment = new SynergyEquipment[MaxPeers + 1];

        private static int CountEquipped(System.Collections.Generic.List<int> options, System.Collections.Generic.HashSet<int> items)
        {
            int count = 0;
            for (int index = 0; index < options.Count; index++)
                if (items.Contains(options[index])) count++;
            return count;
        }

        private bool RemoteHasLoadoutSynergy(int slot, CustomSynergyType synergy)
        {
            PlayerVitals v;
            if (!CoopSlotConnected(slot) || IsCoopDown(slot) || !playerVitals.TryGetValue(slot, out v)
                || v == null || (v.flags & 1) != 0 || string.IsNullOrEmpty(v.equipText)) return false;
            if (Time.unscaledTime - v.lastPacket > 3f) return false;
            if (!IsClient)
            {
                bool ready = false;
                foreach (Peer peer in peers.Values)
                    if (peer.assignedSlot == slot && peer.lastRx < PeerTimeout && !peer.recoveryRequired
                        && !peer.hostResumeRequired && !peer.transportRecoveryPending) { ready = true; break; }
                if (!ready || IsSlotDownOrDeadForMastery(slot)) return false;
            }
            AdvancedSynergyDatabase db = GameManager.HasInstance ? GameManager.Instance.SynergyManager : null;
            if (db == null || db.synergies == null) return false;
            RemoteWeaponDescriptor gun = DescriptorFor(slot);
            Peer body;
            int activeGun = gun != null && gun.present ? gun.gunId :
                (remotePlayers.TryGetValue(slot, out body) && body != null ? body.remoteGunId : -1);
            int secondaryGun = gun != null && gun.present && (gun.secondaryFlags & 1) != 0 ? gun.secondaryGunId : -1;
            SynergyEquipment equipment = synergyEquipment[slot];
            if (equipment == null) synergyEquipment[slot] = equipment = new SynergyEquipment();
            var items = equipment.ids;
            if (equipment.text != v.equipText)
            {
                items.Clear();
                PersonalLootDedupRules.ParseEquipmentIds(v.equipText, items);
                equipment.text = v.equipText;
            }
            bool checkedCompletion = false, hasCompletion = false;
            foreach (AdvancedSynergyEntry e in db.synergies)
            {
                if (e == null || e.bonusSynergies == null || !e.bonusSynergies.Contains(synergy)
                    || e.ActivationStatus == SynergyEntry.SynergyActivation.DEMO
                    || e.ActivationStatus == SynergyEntry.SynergyActivation.INACTIVE) continue;
                if (!e.ActiveWhenGunUnequipped && (e.MandatoryGunIDs.Count > 0
                    || (e.RequiresAtLeastOneGunAndOneItem && e.OptionalGunIDs.Count > 0)))
                {
                    if (!e.MandatoryGunIDs.Contains(activeGun) && !e.OptionalGunIDs.Contains(activeGun)
                        && !e.MandatoryGunIDs.Contains(secondaryGun) && !e.OptionalGunIDs.Contains(secondaryGun)) continue;
                }
                int mg = CountEquipped(e.MandatoryGunIDs, items), mi = CountEquipped(e.MandatoryItemIDs, items);
                int og = CountEquipped(e.OptionalGunIDs, items), oi = CountEquipped(e.OptionalItemIDs, items);
                if (!e.IgnoreLichEyeBullets && !checkedCompletion)
                {
                    checkedCompletion = true;
                    foreach (int id in items)
                        if (PickupObjectDatabase.GetById(id) is SynergyCompletionItem) { hasCompletion = true; break; }
                }
                bool complete = !e.IgnoreLichEyeBullets && hasCompletion;
                bool mixed = e.MandatoryItemIDs.Count > 0 && e.MandatoryGunIDs.Count == 0 && e.OptionalGunIDs.Count > 0 && e.OptionalItemIDs.Count == 0;
                if (complete && ((e.MandatoryGunIDs.Count > 0 && mg > 0) || (mixed && og > 0))) { mg++; mi++; }
                if (mg < e.MandatoryGunIDs.Count || mi < e.MandatoryItemIDs.Count) continue;
                int guns = e.MandatoryGunIDs.Count + og, heldItems = e.MandatoryItemIDs.Count + oi;
                if (complete && guns > 0 && (e.MandatoryGunIDs.Count > 0 || mixed || e.RequiresAtLeastOneGunAndOneItem))
                { guns++; heldItems++; }
                if (e.RequiresAtLeastOneGunAndOneItem && e.MandatoryGunIDs.Count + e.OptionalGunIDs.Count > 0
                    && e.MandatoryItemIDs.Count + e.OptionalItemIDs.Count > 0 && (guns == 0 || heldItems == 0)) continue;
                if (guns + heldItems >= Mathf.Max(2, e.NumberObjectsRequired)) return true;
            }
            return false;
        }

        private void InstallMasteryStatusAndCollisionHooks(Harmony harmony, Type hooks, MethodInfo applyTrap)
        {
            MethodInfo gameActorApplyEffect = AccessTools.Method(
                typeof(GameActor),
                "ApplyEffect",
                new Type[] { typeof(GameActorEffect), typeof(float), typeof(Projectile) });
            if (gameActorApplyEffect != null)
            {
                harmony.Patch(gameActorApplyEffect, prefix: new HarmonyMethod(hooks, "ClientEnemyStatusEffectPrefix"));
            }
            MethodInfo bulletStatusBeamTick = AccessTools.Method(
                typeof(BulletStatusEffectItem),
                "PostProcessBeamTick",
                new Type[] { typeof(BeamController), typeof(SpeculativeRigidbody), typeof(float) });
            if (bulletStatusBeamTick != null)
            {
                harmony.Patch(bulletStatusBeamTick,
                    prefix: new HarmonyMethod(hooks, "ClientBulletStatusBeamTickPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientBeamTransmogScopeFinalizer"));
            }
            MethodInfo chaosBeamTick = AccessTools.Method(
                typeof(ChaosBulletsItem),
                "PostProcessBeamTick",
                new Type[] { typeof(BeamController), typeof(SpeculativeRigidbody), typeof(float) });
            if (chaosBeamTick != null)
            {
                harmony.Patch(chaosBeamTick,
                    prefix: new HarmonyMethod(hooks, "ClientChaosBeamTickPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientBeamTransmogScopeFinalizer"));
            }
            MethodInfo aiTransmogrify = AccessTools.Method(
                typeof(AIActor),
                "Transmogrify",
                new Type[] { typeof(AIActor), typeof(GameObject) });
            if (aiTransmogrify != null)
            {
                HarmonyMethod transmogPrefix = new HarmonyMethod(hooks, "ClientBeamTransmogrifyPrefix");
                transmogPrefix.priority = Priority.First;
                harmony.Patch(aiTransmogrify, prefix: transmogPrefix);
            }
            MethodInfo dejamEnemy = AccessTools.Method(
                typeof(ModifyProjectileSynergyProcessor),
                "DejamEnemy",
                new Type[] { typeof(Projectile), typeof(SpeculativeRigidbody), typeof(bool) });
            if (dejamEnemy != null)
            {
                harmony.Patch(dejamEnemy, prefix: new HarmonyMethod(hooks, "ClientDejamEnemyPrefix"));
            }
            InstallScopedTeamSynergyHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(Projectile), "OnRigidbodyCollision"),
                prefix: new HarmonyMethod(typeof(KillSynergyCollision), "Prefix"),
                finalizer: new HarmonyMethod(typeof(KillSynergyCollision), "Finalizer"));
            harmony.Patch(AccessTools.Method(typeof(BasicBeamController), "FrameUpdate"),
                prefix: new HarmonyMethod(typeof(KillSynergyCollision), "BeamPrefix"),
                finalizer: new HarmonyMethod(typeof(KillSynergyCollision), "Finalizer"));
            harmony.Patch(AccessTools.Method(typeof(OnKilledEnemySynergyProcessor), "HandleHitEnemy"),
                postfix: new HarmonyMethod(hooks, "ClientOnKilledSynergyHitPostfix"));
            MethodInfo projDieInAir = AccessTools.Method(
                typeof(Projectile),
                "DieInAir",
                new Type[] { typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
            if (projDieInAir != null)
            {
                harmony.Patch(projDieInAir,
                    prefix: new HarmonyMethod(hooks, "ClientScopedBulletDieInAirPrefix"),
                    postfix: new HarmonyMethod(hooks, "ClientScopedBulletDieInAirPostfix"));
            }
            MethodInfo gunUpdate = AccessTools.Method(typeof(Gun), "Update", Type.EmptyTypes);
            if (gunUpdate != null)
            {
                harmony.Patch(gunUpdate,
                    prefix: new HarmonyMethod(hooks, "ClientReloadBlankUpdatePrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientBulletClearScopeFinalizer"));
            }
            MethodInfo blinkBulletClear = AccessTools.Method(
                typeof(PlayerController),
                "DestroyEnemyBulletsInCircleForDuration",
                new Type[] { typeof(Vector2), typeof(float), typeof(float) });
            if (blinkBulletClear != null)
            {
                harmony.Patch(blinkBulletClear,
                    postfix: new HarmonyMethod(hooks, "ClientBlinkBulletClearStartPostfix"));
                MethodInfo blinkMoveNext = AccessTools.EnumeratorMoveNext(blinkBulletClear);
                if (blinkMoveNext != null)
                {
                    harmony.Patch(blinkMoveNext,
                        prefix: new HarmonyMethod(hooks, "ClientBlinkBulletClearPrefix"),
                        postfix: new HarmonyMethod(hooks, "ClientBlinkBulletClearPostfix"),
                        finalizer: new HarmonyMethod(hooks, "ClientBulletClearScopeFinalizer"));
                }
            }
            MethodInfo explosionBulletDeletion = AccessTools.Method(
                typeof(Exploder),
                "HandleBulletDeletionFrames",
                new Type[] { typeof(Vector3), typeof(float), typeof(float) });
            if (explosionBulletDeletion != null)
            {
                MethodInfo explosionBulletMoveNext = AccessTools.EnumeratorMoveNext(explosionBulletDeletion);
                if (explosionBulletMoveNext != null)
                {
                    harmony.Patch(explosionBulletMoveNext,
                        prefix: new HarmonyMethod(hooks, "ClientExplosionBulletDeletionPrefix"),
                        finalizer: new HarmonyMethod(hooks, "ClientBulletClearScopeFinalizer"));
                }
            }
            MethodInfo projBeamCollision = AccessTools.Method(
                typeof(Projectile),
                "BeamCollision",
                new Type[] { typeof(Projectile) });
            if (projBeamCollision != null)
            {
                harmony.Patch(projBeamCollision,
                    prefix: new HarmonyMethod(hooks, "ClientBeamBulletClearPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientBulletClearScopeFinalizer"));
            }
            MethodInfo instantAllMove = AccessTools.DeclaredMethod(
                typeof(InstantlyDamageAllProjectile),
                "Move",
                Type.EmptyTypes);
            if (instantAllMove != null)
            {
                harmony.Patch(instantAllMove,
                    prefix: new HarmonyMethod(hooks, "ClientInstantAllBulletClearPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientBulletClearScopeFinalizer"));
            }
            MethodInfo activeShieldPrevent = AccessTools.Method(
                typeof(ActiveShieldItem),
                "PreventBulletCollisions");
            if (activeShieldPrevent != null)
            {
                harmony.Patch(activeShieldPrevent,
                    prefix: new HarmonyMethod(hooks, "ClientActiveShieldBulletClearPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientActiveShieldBulletClearFinalizer"));
            }
            MethodInfo createRemoteProjCore = AccessTools.Method(
                hooks,
                "CreateRemoteProjectileCore",
                new Type[] { typeof(NetworkProjectile), typeof(bool) });
            if (createRemoteProjCore != null)
            {
                harmony.Patch(createRemoteProjCore,
                    postfix: new HarmonyMethod(hooks, "ClientCreateRemoteProjectileShootablePostfix"));
            }
            MethodInfo projRigidbodyCollision = AccessTools.Method(
                typeof(Projectile),
                "OnRigidbodyCollision",
                new Type[] { typeof(CollisionData) });
            if (projRigidbodyCollision != null)
            {
                harmony.Patch(projRigidbodyCollision,
                    prefix: new HarmonyMethod(typeof(OrbitalCollisionHooks), "ClientOrbitalShieldOrShootableContactPrefix"),
                    postfix: new HarmonyMethod(typeof(OrbitalCollisionHooks), "ClientOrbitalShieldOrShootableContactPostfix"));
            }
            if (applyTrap != null)
            {
                harmony.Patch(applyTrap, prefix: new HarmonyMethod(hooks, "ApplyClientShootableProjectileHitTrapPrefix"));
            }
        }
    }
}
