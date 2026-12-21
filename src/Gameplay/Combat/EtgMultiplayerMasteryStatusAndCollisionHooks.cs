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
            if (PlayerController.AnyoneHasActiveBonusSynergy(synergy, out count)) return true;
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !p.sessionStarted) return false;
            for (int slot = 0; slot <= MaxPeers; slot++)
                if (slot != (p.IsClient ? p.mySlot : 0) && p.RemoteHasLoadoutSynergy(slot, synergy)) count++;
            return count != 0;
        }

        private bool RemoteHasLoadoutSynergy(int slot, CustomSynergyType synergy)
        {
            PlayerVitals v;
            if (!CoopSlotConnected(slot) || IsCoopDown(slot) || !playerVitals.TryGetValue(slot, out v)
                || v == null || (v.flags & 1) != 0 || string.IsNullOrEmpty(v.equipText)) return false;
            AdvancedSynergyDatabase db = GameManager.Instance.SynergyManager;
            if (db == null || db.synergies == null) return false;
            RemoteWeaponDescriptor gun = DescriptorFor(slot);
            foreach (AdvancedSynergyEntry e in db.synergies)
            {
                if (e == null || e.bonusSynergies == null || !e.bonusSynergies.Contains(synergy)
                    || e.ActivationStatus == SynergyEntry.SynergyActivation.DEMO
                    || e.ActivationStatus == SynergyEntry.SynergyActivation.INACTIVE) continue;
                if (!e.ActiveWhenGunUnequipped && (e.MandatoryGunIDs.Count > 0
                    || (e.RequiresAtLeastOneGunAndOneItem && e.OptionalGunIDs.Count > 0)))
                {
                    if (gun == null || !gun.present || (!(e.MandatoryGunIDs.Contains(gun.gunId) || e.OptionalGunIDs.Contains(gun.gunId))
                        && ((gun.secondaryFlags & 1) == 0 || !(e.MandatoryGunIDs.Contains(gun.secondaryGunId)
                        || e.OptionalGunIDs.Contains(gun.secondaryGunId))))) continue;
                }
                int mg = OwnedIngredients(v.equipText, e.MandatoryGunIDs);
                int mi = OwnedIngredients(v.equipText, e.MandatoryItemIDs);
                if (mg != e.MandatoryGunIDs.Count || mi != e.MandatoryItemIDs.Count) continue;
                int guns = mg + OwnedIngredients(v.equipText, e.OptionalGunIDs);
                int items = mi + OwnedIngredients(v.equipText, e.OptionalItemIDs);
                if (guns + items >= Math.Max(2, e.NumberObjectsRequired)
                    && (!e.RequiresAtLeastOneGunAndOneItem || e.MandatoryGunIDs.Count + e.OptionalGunIDs.Count == 0
                        || e.MandatoryItemIDs.Count + e.OptionalItemIDs.Count == 0 || (guns > 0 && items > 0))) return true;
            }
            return false;
        }

        private static int OwnedIngredients(string equip, System.Collections.Generic.List<int> ids)
        {
            int count = 0;
            foreach (int id in ids) if (MasteryHiddenFloorRules.EquipTextContainsPickupId(equip, id)) ++count;
            return count;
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
            harmony.Patch(AccessTools.Method(hooks, "PublishHit"),
                postfix: new HarmonyMethod(typeof(KillSynergyCollision), "Published"));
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
