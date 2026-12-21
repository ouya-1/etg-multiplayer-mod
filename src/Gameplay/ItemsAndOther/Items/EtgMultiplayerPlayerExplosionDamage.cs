using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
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

            harmony.Patch(AccessTools.Method(typeof(MinorBreakable), "Break", new Type[] { typeof(Vector2) }),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DirectionalBreakRoomTranspiler"));
        }

        private static RoomHandler EnvironmentalEventRoom(GameManager gm, Vector3 position)
        {
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return null;
            var data = gm.Dungeon.data;
            IntVector2 cell = position.IntXY(VectorConversions.Floor);
            return data.CheckInBoundsAndValid(cell) ? data.GetAbsoluteRoomFromPosition(cell) : null;
        }

        private static bool UseEnvironmentalEventRoom()
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin != null && plugin.sessionStarted && (plugin.hosting || plugin.IsClient);
        }

        private static float ExplosionClearDuration(float nativeDuration, Vector3 center)
        {
            if (!UseEnvironmentalEventRoom()) return nativeDuration;
            RoomHandler room = EnvironmentalEventRoom(GameManager.Instance, center);
            if (room == null || room.area == null) return nativeDuration;
            return room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS ? 0.035f : 0.2f;
        }

        // Only the two PrimaryPlayer.CurrentRoom reads before this overload's NPC event.
        private static IEnumerable<CodeInstruction> DirectionalBreakRoomTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            MethodInfo player = AccessTools.PropertyGetter(typeof(GameManager), "PrimaryPlayer");
            MethodInfo current = AccessTools.PropertyGetter(typeof(PlayerController), "CurrentRoom");
            MethodInfo broadcast = AccessTools.Method(typeof(GameManager), "BroadcastRoomTalkDoerFsmEvent");
            MethodInfo room = AccessTools.Method(typeof(EtgMultiplayerPlugin), "DirectionalBreakRoom");
            MethodInfo send = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SendDirectionalBreakEvent");
            int reads = 0;
            bool routed = false;
            for (int i = 0; i < code.Count; i++)
            {
                if (!routed && i + 1 < code.Count && code[i].Calls(player) && code[i + 1].Calls(current))
                {
                    yield return new CodeInstruction(code[i]) { opcode = OpCodes.Ldarg_0, operand = null };
                    yield return new CodeInstruction(code[++i]) { opcode = OpCodes.Call, operand = room };
                    reads++;
                }
                else if (i > 0 && code[i].Calls(broadcast) && code[i - 1].opcode == OpCodes.Ldstr
                    && (string)code[i - 1].operand == "playerBrokeShit")
                {
                    yield return new CodeInstruction(code[i]) { opcode = OpCodes.Ldarg_0, operand = null };
                    yield return new CodeInstruction(OpCodes.Call, send);
                    routed = true;
                }
                else yield return code[i];
            }
            if (reads != 2 || !routed) throw new InvalidOperationException("MinorBreakable.Break(Vector2) room event shape changed");
        }

        private static RoomHandler DirectionalBreakRoom(GameManager gm, MinorBreakable broken)
        {
            return UseEnvironmentalEventRoom() ? EnvironmentalEventRoom(gm, broken.transform.position) : gm.PrimaryPlayer.CurrentRoom;
        }

        private static void SendDirectionalBreakEvent(string eventName, MinorBreakable broken)
        {
            if (!UseEnvironmentalEventRoom()) { GameManager.BroadcastRoomTalkDoerFsmEvent(eventName); return; }
            RoomHandler room = EnvironmentalEventRoom(GameManager.Instance, broken.transform.position);
            if (room == null) return;
            var npcs = StaticReferenceManager.AllNpcs;
            for (int i = 0; i < npcs.Count; i++)
            {
                TalkDoerLite npc = npcs[i];
                if (npc && npc.ParentRoom == room) npc.SendPlaymakerEvent(eventName);
            }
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

        public static IEnumerable<CodeInstruction> PlayerExplosionDamageTranspiler(IEnumerable<CodeInstruction> original,
            MethodBase __originalMethod)
        {
            MethodInfo engaged = AccessTools.PropertyGetter(typeof(AIActor), "HasBeenEngaged");
            MethodInfo damage = AccessTools.Method(typeof(HealthHaver), "ApplyDamage", new Type[] {
                typeof(float), typeof(Vector2), typeof(string), typeof(CoreDamageTypes),
                typeof(DamageCategory), typeof(bool), typeof(PixelCollider), typeof(bool) });
            MethodInfo readEngaged = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerExplosionEnemyEngaged");
            MethodInfo applyDamage = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyPlayerExplosionDamage");
            MethodInfo effect = AccessTools.Method(typeof(GameActor), "ApplyEffect");
            MethodInfo applyEffect = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ApplyPlayerExplosionFreeze");
            MethodInfo clear = AccessTools.Method(typeof(Exploder), "HandleBulletDeletionFrames");
            FieldInfo center = AccessTools.Field(__originalMethod.DeclaringType, "position");
            MethodInfo duration = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ExplosionClearDuration");
            int clearCalls = 0;
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.Calls(clear))
                {
                    // The final argument is vanilla's duration: retain it as fallback, not as the network room.
                    yield return new CodeInstruction(instruction) { opcode = OpCodes.Ldarg_0, operand = null };
                    yield return new CodeInstruction(OpCodes.Ldfld, center);
                    yield return new CodeInstruction(OpCodes.Call, duration);
                    yield return new CodeInstruction(instruction.opcode, instruction.operand);
                    clearCalls++;
                }
                else if (instruction.Calls(engaged))
                    yield return new CodeInstruction(instruction) { opcode = OpCodes.Call, operand = readEngaged };
                else if (instruction.Calls(damage))
                    yield return new CodeInstruction(instruction) { opcode = OpCodes.Call, operand = applyDamage };
                else if (instruction.Calls(effect))
                    yield return new CodeInstruction(instruction) { opcode = OpCodes.Call, operand = applyEffect };
                else yield return instruction;
            }
            if (clearCalls != 1) throw new InvalidOperationException("Exploder.HandleExplosion bullet deletion call changed");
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
                int previous = plugin.BeginEffectAttributionScope(0);
                try
                {
                    health.ApplyDamage(damage, direction, sourceName, damageTypes, damageCategory,
                        ignoreInvulnerabilityFrames, hitPixelCollider, ignoreDamageCaps);
                }
                finally { plugin.EndEffectAttributionScope(previous); }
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
                int previous = plugin.freezeHitAttribution.Current;
                plugin.freezeHitAttribution.EnterHost();
                try { actor.ApplyEffect(effect, sourcePartialAmount, sourceProjectile); }
                finally { plugin.freezeHitAttribution.Restore(previous); }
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
            FreezeResources.FreezeEffectSource effectSource;
            if (!FreezeResources.TryDescribeFreezeEffect(freeze, out effectSource))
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
