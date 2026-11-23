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
            public Guid session;
            public uint epoch;
            public int floor;
            public bool capturesFreeze;
            public List<DevolverHit> hits;
        }

        [ThreadStatic] private static PlayerExplosionSource pendingPlayerExplosionSource;
        [ThreadStatic] private static PlayerExplosionSource activePlayerExplosionSource;

        private void InstallPlayerExplosionDamageHooks(Harmony harmony)
        {
            HarmonyMethod source = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerExplosionSourceTranspiler");
            harmony.Patch(AccessTools.Method(typeof(ExplosiveModifier), "Explode"), transpiler: source);
            MethodInfo antimatter = AccessTools.Method(typeof(MatterAntimatterProjectileModifier), "OnPreCollision",
                new Type[] { typeof(SpeculativeRigidbody), typeof(PixelCollider),
                    typeof(SpeculativeRigidbody), typeof(PixelCollider) });
            harmony.Patch(antimatter, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MatterAntimatterCapturePrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MatterAntimatterCapturePostfix"));
            harmony.Patch(antimatter, transpiler: source);
            harmony.Patch(AccessTools.Method(typeof(CerebralBoreProjectile), "HandleBoring"), transpiler: source);
            harmony.Patch(AccessTools.Method(typeof(CerebralBoreProjectile), "OnDestroy"), transpiler: source);
            MethodInfo iterator = AccessTools.Method(typeof(Exploder), "HandleExplosion");
            harmony.Patch(iterator, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerExplosionIteratorPostfix"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(iterator),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerExplosionDamageTranspiler"),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerExplosionMoveNextFinalizer"));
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

        public static void MatterAntimatterCapturePrefix(MatterAntimatterProjectileModifier __instance)
        {
            pendingPlayerExplosionSource = CapturePlayerExplosionSource(__instance != null ? __instance.projectile : null);
        }

        public static void MatterAntimatterCapturePostfix()
        {
            pendingPlayerExplosionSource = null;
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
            return source != null && (IsClient || hosting) && sessionStarted && source.session == wireSessionId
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
            object observation = null;
            if (plugin != null && plugin.IsClient && plugin.PlayerExplosionSourceCurrent(activePlayerExplosionSource)
                && !plugin.BeforeEnemyDamage(health, damage, direction, sourceName, damageTypes, damageCategory,
                    ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps,
                    EnemyHitNativePlayerExplosion, ref observation)) return;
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

        private bool HoldPlayerExplosionHit(int id, byte[] packet, PendingEnemyHit pending)
        {
            PlayerExplosionSource source = activePlayerExplosionSource;
            if ((packet[6] & 0xFC) != EnemyHitNativePlayerExplosion || source == null || !source.capturesFreeze)
                return false;
            if (source.hits == null) source.hits = new List<DevolverHit>();
            source.hits.Add(new DevolverHit { id = id, packet = packet, pending = pending });
            return true;
        }

        public static void PlayerExplosionMoveNextFinalizer()
        {
            PlayerExplosionSource source = activePlayerExplosionSource;
            if (source == null || source.hits == null) return;
            List<DevolverHit> hits = source.hits;
            source.hits = null;
            EtgMultiplayerPlugin plugin = Instance;
            foreach (DevolverHit hit in hits)
            {
                if (hit.effects != null)
                    hit.pending.packet = plugin.WrapWorldPacket(BuildFreezeHitPacket(hit, EnemyHitNativePlayerExplosion));
                plugin.SendTo(hit.pending.packet, plugin.manualPeer);
            }
        }

        public static void ApplyPlayerExplosionFreeze(GameActor actor, GameActorEffect effect,
            float sourcePartialAmount, Projectile sourceProjectile)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GameActorFreezeEffect freeze = effect as GameActorFreezeEffect;
            if (plugin == null || freeze == null || !(actor is AIActor)
                || !plugin.PlayerExplosionSourceCurrent(activePlayerExplosionSource))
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
            FreezeEffectSource effectSource;
            if (!TryDescribeFreezeEffect(freeze, out effectSource))
            {
                plugin.LogBoth("Explosion freeze source unresolved: " + freeze.effectIdentifier);
                return;
            }
            PlayerExplosionSource source = activePlayerExplosionSource;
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
