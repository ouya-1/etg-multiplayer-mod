using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnemyHitNativePlayerExplosion = 4;

        private sealed class PlayerExplosionSource
        {
            public PlayerController player;
            public Guid session, incarnation;
            public uint epoch, origin;
            public byte slot;
            public int floor;
            public bool capturesFreeze;
            public List<DevolverHit> hits;
        }

        [ThreadStatic] private static PlayerExplosionSource pendingPlayerExplosionSource;
        [ThreadStatic] private static PlayerExplosionSource activePlayerExplosionSource;

        private void InstallPlayerExplosionDamageHooks(Harmony harmony)
        {
            PatchPlayerExplosionSource(harmony, typeof(ExplosiveModifier), "Explode");
            PatchPlayerExplosionSource(harmony, typeof(MatterAntimatterProjectileModifier), "OnPreCollision");
            PatchPlayerExplosionSource(harmony, typeof(CerebralBoreProjectile), "HandleBoring");
            PatchPlayerExplosionSource(harmony, typeof(CerebralBoreProjectile), "OnDestroy");
            try
            {
                MethodInfo iterator = AccessTools.Method(typeof(Exploder), "HandleExplosion");
                MethodInfo moveNext = (iterator == null ? null : AccessTools.EnumeratorMoveNext(iterator))
                    ?? AccessTools.Method(AccessTools.Inner(typeof(Exploder), "<HandleExplosion>c__Iterator4"), "MoveNext");
                if (iterator == null || moveNext == null) throw new MissingMethodException("Exploder.HandleExplosion.MoveNext");
                harmony.Patch(moveNext,
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerExplosionDamageTranspiler"),
                    finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerExplosionMoveNextFinalizer"));
                harmony.Patch(iterator, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerExplosionIteratorPostfix"));
            }
            catch (Exception error) { LogBoth("Player explosion iterator hook failed: " + error.Message); }
        }

        private void PatchPlayerExplosionSource(Harmony harmony, Type owner, string name)
        {
            try
            {
                bool antimatter = owner == typeof(MatterAntimatterProjectileModifier);
                MethodInfo target = antimatter ? AccessTools.Method(owner, name,
                    new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                        typeof(SpeculativeRigidbody), typeof(PixelCollider) }) : AccessTools.Method(owner, name);
                if (target == null) throw new MissingMethodException(owner.Name, name);
                harmony.Patch(target,
                    prefix: antimatter ? new HarmonyMethod(typeof(MatterAntimatterScope), "Prefix") : null,
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerExplosionSourceTranspiler"),
                    finalizer: antimatter ? new HarmonyMethod(typeof(MatterAntimatterScope), "Finalizer") : null);
            }
            catch (Exception error) { LogBoth("Player explosion source hook failed: " + owner.Name + "." + name + " " + error.Message); }
        }

        public static IEnumerable<CodeInstruction> PlayerExplosionSourceTranspiler(IEnumerable<CodeInstruction> original,
            MethodBase __originalMethod)
        {
            MethodInfo explode = AccessTools.Method(typeof(Exploder), "Explode");
            MethodInfo projectile = AccessTools.PropertyGetter(typeof(BraveBehaviour), "projectile");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ExplodeLocalPlayerProjectile");
            MethodInfo captured = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ExplodeCapturedPlayerProjectile");
            bool antimatter = __originalMethod.DeclaringType == typeof(MatterAntimatterProjectileModifier);
            foreach (CodeInstruction instruction in original)
            {
                if (!instruction.Calls(explode))
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction owner = new CodeInstruction(OpCodes.Ldarg_0);
                owner.labels.AddRange(instruction.labels);
                owner.blocks.AddRange(instruction.blocks);
                yield return owner;
                if (__originalMethod.DeclaringType == typeof(ExplosiveModifier))
                    yield return new CodeInstruction(OpCodes.Call, projectile);
                yield return new CodeInstruction(OpCodes.Call, antimatter ? captured : replacement);
            }
        }

        private static class MatterAntimatterScope
        {
            public struct State
            {
                internal bool entered;
                internal PlayerExplosionSource previous;
            }

            public static void Prefix(MatterAntimatterProjectileModifier __instance, out State __state)
            {
                __state = new State { entered = true, previous = pendingPlayerExplosionSource };
                pendingPlayerExplosionSource = CapturePlayerExplosionSource(__instance != null ? __instance.projectile : null);
            }

            public static Exception Finalizer(State __state, Exception __exception)
            {
                if (__state.entered) pendingPlayerExplosionSource = __state.previous;
                return __exception;
            }
        }

        public static void ExplodeLocalPlayerProjectile(Vector3 position, ExplosionData data, Vector2 sourceNormal,
            Action onExplosionBegin, bool ignoreQueues, CoreDamageTypes damageTypes, bool ignoreDamageCaps,
            Projectile projectile)
        {
            PlayerExplosionSource previous = pendingPlayerExplosionSource;
            pendingPlayerExplosionSource = CapturePlayerExplosionSource(projectile);
            try { Exploder.Explode(position, data, sourceNormal, onExplosionBegin, ignoreQueues, damageTypes, ignoreDamageCaps); }
            finally { pendingPlayerExplosionSource = previous; }
        }

        public static void ExplodeCapturedPlayerProjectile(Vector3 position, ExplosionData data, Vector2 sourceNormal,
            Action onExplosionBegin, bool ignoreQueues, CoreDamageTypes damageTypes, bool ignoreDamageCaps,
            object source)
        {
            try { Exploder.Explode(position, data, sourceNormal, onExplosionBegin, ignoreQueues, damageTypes, ignoreDamageCaps); }
            finally { pendingPlayerExplosionSource = null; }
        }

        private static PlayerExplosionSource CapturePlayerExplosionSource(Projectile projectile)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && (plugin.IsClient || plugin.hosting) && plugin.sessionStarted && projectile != null
                && GameManager.HasInstance && projectile.Owner is PlayerController
                && projectile.Owner == GameManager.Instance.PrimaryPlayer)
                return new PlayerExplosionSource {
                    player = (PlayerController)projectile.Owner, session = plugin.wireSessionId,
                    slot = plugin.mySlot, origin = plugin.LocalOriginBinding(), incarnation = plugin.EnsureLocalIncarnation(),
                    epoch = plugin.sessionEpoch, floor = plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter
                };
            return null;
        }

        private static void PlayerExplosionIteratorPostfix(ExplosionData data, CoreDamageTypes damageTypes, ref IEnumerator __result)
        {
            PlayerExplosionSource source = pendingPlayerExplosionSource;
            pendingPlayerExplosionSource = null;
            if (source == null && activePlayerExplosionSource == null) return;
            if (source != null)
                source.capturesFreeze = data.isFreezeExplosion || (damageTypes & CoreDamageTypes.Ice) != 0;
            __result = new ScopedNativeIterator<PlayerExplosionSource>(__result, source,
                delegate { return activePlayerExplosionSource; },
                delegate(PlayerExplosionSource value) { activePlayerExplosionSource = value; }, null);
        }

        private bool PlayerExplosionSourceCurrent(PlayerExplosionSource source)
        {
            // A SlotAssign can rotate just the binding while the same player and floor survive.
            return source != null && (IsClient || hosting) && sessionStarted && source.session == wireSessionId
                && source.slot == mySlot && source.incarnation == localIncarnationId && source.origin == LocalOriginBinding()
                && (!IsClient || (source.slot != 0 && source.origin != 0))
                && source.epoch == sessionEpoch && source.floor == (IsClient ? myFloor : hostFloorCounter) && source.player != null
                && GameManager.HasInstance && source.player == GameManager.Instance.PrimaryPlayer;
        }

        public static IEnumerable<CodeInstruction> PlayerExplosionDamageTranspiler(IEnumerable<CodeInstruction> original)
        {
            MethodInfo engaged = AccessTools.PropertyGetter(typeof(AIActor), "HasBeenEngaged");
            MethodInfo damage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage", new Type[] {
                typeof(float), typeof(Vector2), typeof(string), typeof(CoreDamageTypes),
                typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) });
            MethodInfo readEngaged = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerExplosionEnemyEngaged");
            MethodInfo applyDamage = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyPlayerExplosionDamage");
            MethodInfo effect = AccessTools.Method(typeof(GameActor), "ApplyEffect");
            MethodInfo applyEffect = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyPlayerExplosionFreeze");
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.Calls(engaged))
                    yield return new CodeInstruction(instruction) { opcode = OpCodes.Call, operand = readEngaged };
                else if (instruction.Calls(damage))
                    yield return new CodeInstruction(instruction) { opcode = OpCodes.Call, operand = applyDamage };
                else if (instruction.Calls(effect))
                    yield return new CodeInstruction(instruction) { opcode = OpCodes.Call, operand = applyEffect };
                else yield return instruction;
            }
        }

        public static bool PlayerExplosionEnemyEngaged(AIActor actor)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && plugin.PlayerExplosionSourceCurrent(activePlayerExplosionSource))
                for (Transform owner = actor.transform; owner != null; owner = owner.parent)
                {
                    NetworkEnemyReplica replica = owner.GetComponent<NetworkEnemyReplica>();
                    if (replica != null) return replica.engaged;
                }
            return actor.HasBeenEngaged;
        }

        public static void ApplyPlayerExplosionDamage(HealthHaver health, float damage, Vector2 direction,
            string sourceName, CoreDamageTypes damageTypes, DamageCategory damageCategory,
            bool ignoreInvulnerabilityFrames, PixelCollider hitPixelCollider, bool ignoreDamageCaps)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.IsClient && activePlayerExplosionSource != null)
            {
                object observation = null;
                if (!plugin.PlayerExplosionSourceCurrent(activePlayerExplosionSource))
                {
                    // Do not re-enter the generic damage hook with an old hit on a current replica.
                    int id;
                    EnemyState enemy;
                    if (plugin.TryFindEnemy(health, out id, out enemy)) return;
                }
                else if (!plugin.BeforeEnemyDamage(health, damage, direction, sourceName, damageTypes, damageCategory,
                    ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps,
                    EnemyHitNativePlayerExplosion, ref observation)) return;
            }
            if (plugin != null && plugin.hosting && plugin.PlayerExplosionSourceCurrent(activePlayerExplosionSource))
            {
                int previous = plugin.applyingEffectAttributionSlot;
                plugin.applyingEffectAttributionSlot = 0;
                try
                {
                    health.ApplyDamage(damage, direction, sourceName, damageTypes, damageCategory,
                        ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps);
                }
                finally { plugin.applyingEffectAttributionSlot = previous; }
                return;
            }
            health.ApplyDamage(damage, direction, sourceName, damageTypes, damageCategory,
                ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps);
        }

        private bool ShouldHoldPlayerExplosionHit(int kind)
        {
            PlayerExplosionSource source = activePlayerExplosionSource;
            return kind == EnemyHitNativePlayerExplosion && source != null && source.capturesFreeze;
        }

        private bool HoldPlayerExplosionHit(int id, byte[] packet, HitTicket ticket)
        {
            if (!ShouldHoldPlayerExplosionHit(packet[6] & 0xFC)) return false;
            PlayerExplosionSource source = activePlayerExplosionSource;
            if (source.hits == null) source.hits = new List<DevolverHit>();
            source.hits.Add(new DevolverHit { id = id, packet = packet, ticket = ticket });
            return true;
        }

        public static Exception PlayerExplosionMoveNextFinalizer(Exception __exception)
        {
            PlayerExplosionSource source = activePlayerExplosionSource;
            if (source == null || source.hits == null) return __exception;
            List<DevolverHit> hits = source.hits;
            source.hits = null;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return __exception;
            try { plugin.FinishHeldHits(hits, EnemyHitNativePlayerExplosion); }
            catch (Exception) { if (__exception == null) throw; }
            return __exception;
        }

        public static void ApplyPlayerExplosionFreeze(GameActor actor, GameActorEffect effect,
            float sourcePartialAmount, Projectile sourceProjectile)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GameActorFreezeEffect freeze = effect as GameActorFreezeEffect;
            PlayerExplosionSource source = activePlayerExplosionSource;
            if (plugin == null || freeze == null || !(actor is AIActor) || source == null
                || (!plugin.IsClient && !plugin.PlayerExplosionSourceCurrent(source)))
            {
                actor.ApplyEffect(effect, sourcePartialAmount, sourceProjectile);
                return;
            }
            if (!plugin.IsClient)
            {
                int previous = plugin.applyingFreezeHitSlot;
                plugin.applyingFreezeHitSlot = 0;
                try { actor.ApplyEffect(effect, sourcePartialAmount, sourceProjectile); }
                finally { plugin.applyingFreezeHitSlot = previous; }
                return;
            }
            int id;
            EnemyState enemy;
            if (!plugin.TryFindEnemy(actor.healthHaver, out id, out enemy) || enemy.floor != plugin.myFloor)
            {
                actor.ApplyEffect(effect, sourcePartialAmount, sourceProjectile);
                return;
            }
            if (!plugin.PlayerExplosionSourceCurrent(source)) return;
            FreezeEffectSource effectSource;
            if (!TryDescribeFreezeEffect(freeze, out effectSource))
            {
                plugin.LogBoth("Explosion freeze source unresolved: " + freeze.effectIdentifier);
                return;
            }
            DevolverHit hit = null;
            if (source.hits != null)
                for (int index = source.hits.Count - 1; index >= 0; index--)
                    if (source.hits[index].id == id && source.hits[index].effects == null)
                    {
                        hit = source.hits[index];
                        break;
                    }
            if (hit == null)
            {
                int before = source.hits != null ? source.hits.Count : 0;
                plugin.QueueEnemyHit(id, enemy, 0f, Vector2.zero, CoreDamageTypes.None,
                    DamageCategory.Normal, false, null, false, EnemyHitNativePlayerExplosion);
                if (source.hits == null || source.hits.Count == before) return;
                hit = source.hits[before];
            }
            hit.effects = new List<FreezeHitAction> {
                new FreezeHitAction { kind = 1, source = effectSource,
                    amount = freeze.FreezeAmount, partial = sourcePartialAmount }
            };
        }
    }
}
