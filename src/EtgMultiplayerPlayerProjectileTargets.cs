using System;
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
        private readonly List<AIActor> playerProjectileTargets = new List<AIActor>();
        private readonly List<AIActor> playerMeleeTargets = new List<AIActor>();

        // List-returning hooks keep their scratch until the native consumer exits. A chain
        // or melee callback can synchronously start another query, even for the same room.
        private static int playerTargetCallDepth;
        private readonly List<List<AIActor>> playerTargetResults = new List<List<AIActor>>();

        private static void BeginPlayerTargetCall() { ++playerTargetCallDepth; }

        private static void EndPlayerTargetCall()
        {
            int index = --playerTargetCallDepth;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && index < plugin.playerTargetResults.Count) plugin.playerTargetResults[index].Clear();
        }

        private List<AIActor> PlayerTargetResult(List<AIActor> fallback)
        {
            if (playerTargetCallDepth == 0) return fallback;
            while (playerTargetResults.Count < playerTargetCallDepth) playerTargetResults.Add(new List<AIActor>());
            return playerTargetResults[playerTargetCallDepth - 1];
        }

        private void InstallPlayerProjectileTargetHooks(Harmony harmony)
        {
            HarmonyMethod begin = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BeginPlayerTargetCall");
            HarmonyMethod end = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EndPlayerTargetCall");
            HarmonyMethod replace = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerProjectileTargetsTranspiler");
            harmony.Patch(AccessTools.Method(typeof(HomingModifier), "ModifyVelocity"),
                prefix: begin, transpiler: replace, finalizer: end);
            harmony.Patch(AccessTools.Method(typeof(CerebralBoreProjectile), "AcquireTarget"),
                prefix: begin, transpiler: replace, finalizer: end);
            harmony.Patch(AccessTools.Method(typeof(SpawnProjModifier), "Update"),
                prefix: begin, transpiler: replace, finalizer: end);
            harmony.Patch(AccessTools.Method(typeof(ChainBulletsModifier), "DoChain"),
                prefix: begin, transpiler: replace, finalizer: end);
            harmony.Patch(AccessTools.Method(typeof(InstantlyDamageAllProjectile), "Move"), transpiler: replace);
            harmony.Patch(AccessTools.Method(typeof(Gun), "DealDamageToEnemiesInArc"),
                prefix: begin, transpiler: replace, finalizer: end);
            // InstantSingleTranspiler also redirects GetActiveEnemies to PlayerProjectileRoomTargets.
            harmony.Patch(AccessTools.Method(typeof(InstantDamageOneEnemyProjectile), "Move"), prefix: begin, finalizer: end);
            harmony.Patch(AccessTools.Method(typeof(InstantDamageOneEnemyProjectile), "ProcessEnemy"), prefix: begin, finalizer: end);
            harmony.Patch(AccessTools.Method(typeof(TargetPlayerBehavior), "Update"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CompanionTargetsTranspiler"));
        }

        public static IEnumerable<CodeInstruction> PlayerProjectileTargetsTranspiler(IEnumerable<CodeInstruction> original,
            MethodBase __originalMethod)
        {
            bool randomTarget = __originalMethod.DeclaringType == typeof(SpawnProjModifier);
            bool chainTarget = __originalMethod.DeclaringType == typeof(ChainBulletsModifier);
            bool nearbyAction = __originalMethod.DeclaringType == typeof(InstantlyDamageAllProjectile);
            bool meleeTarget = __originalMethod.DeclaringType == typeof(Gun);
            MethodInfo query = nearbyAction
                ? AccessTools.Method(typeof(RoomHandler), "ApplyActionToNearbyEnemies",
                    new Type[] { typeof(Vector2), typeof(float), typeof(Action<AIActor, float>) })
                : randomTarget
                    ? AccessTools.Method(typeof(RoomHandler), "GetRandomActiveEnemy", new Type[] { typeof(bool) })
                    : AccessTools.Method(typeof(RoomHandler), "GetActiveEnemies", new Type[] { typeof(RoomHandler.ActiveEnemyType) });
            FieldInfo projectile = randomTarget ? AccessTools.Field(typeof(SpawnProjModifier), "p")
                : AccessTools.Field(typeof(HomingModifier), "m_projectile");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                nearbyAction ? "PlayerProjectileNearbyEnemyAction"
                    : meleeTarget ? "PlayerMeleeRoomTargets"
                        : chainTarget ? "PlayerProjectileChainRoomTargets"
                            : randomTarget ? "PlayerProjectileRandomRoomTarget" : "PlayerProjectileRoomTargets");
            foreach (CodeInstruction instruction in original)
            {
                if (!instruction.Calls(query))
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction owner = new CodeInstruction(chainTarget ? OpCodes.Ldarg_1 : OpCodes.Ldarg_0);
                owner.labels.AddRange(instruction.labels);
                owner.blocks.AddRange(instruction.blocks);
                yield return owner;
                if (chainTarget)
                    yield return new CodeInstruction(OpCodes.Ldarg_2);
                else if (randomTarget || __originalMethod.DeclaringType == typeof(HomingModifier))
                    yield return new CodeInstruction(OpCodes.Ldfld, projectile);
                yield return new CodeInstruction(OpCodes.Call, replacement);
            }
        }

        public static void PlayerProjectileNearbyEnemyAction(RoomHandler room, Vector2 position, float radius,
            Action<AIActor, float> action, Projectile projectile)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient
                || !(projectile.Owner is PlayerController)
                || projectile.Owner != GameManager.Instance.PrimaryPlayer)
            {
                room.ApplyActionToNearbyEnemies(position, radius, action);
                return;
            }

            // Damage callbacks can re-enter the query, remove actors or even clear the floor.
            List<AIActor> targets = plugin.RentReplicaTargetList();
            try
            {
                plugin.PlayerReplicaRoomTargets(room, targets);
                float squaredRadius = radius * radius;
                for (int index = 0; index < targets.Count; index++)
                {
                    AIActor actor = targets[index];
                    if (!actor) continue;
                    Vector2 offset = actor.CenterPosition - position;
                    if (radius < 0f || offset.sqrMagnitude < squaredRadius)
                        action(actor, offset.magnitude);
                }
            }
            finally
            {
                targets.Clear();
                plugin.freeReplicaTargetLists.Push(targets);
            }
        }

        public static List<AIActor> PlayerProjectileChainRoomTargets(RoomHandler nativeRoom,
            RoomHandler.ActiveEnemyType type, Projectile projectile, SpeculativeRigidbody hit)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient
                || !(projectile.Owner is PlayerController)
                || projectile.Owner != GameManager.Instance.PrimaryPlayer)
                return nativeRoom.GetActiveEnemies(type);

            return PlayerProjectileRoomTargets(hit.UnitCenter.GetAbsoluteRoom(), type, projectile);
        }

        public static AIActor PlayerProjectileRandomRoomTarget(RoomHandler room, bool includeHarmlessEnemies,
            Projectile projectile)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (includeHarmlessEnemies || plugin == null || !plugin.sessionStarted || !plugin.IsClient
                || !(projectile.Owner is PlayerController)
                || projectile.Owner != GameManager.Instance.PrimaryPlayer)
                return room.GetRandomActiveEnemy(includeHarmlessEnemies);

            List<AIActor> targets = PlayerProjectileRoomTargets(room, RoomHandler.ActiveEnemyType.All, projectile);
            int count = 0;
            foreach (AIActor actor in targets)
                if (actor && !actor.IsHarmlessEnemy) count++;
            if (count == 0) return null;
            int selected = UnityEngine.Random.Range(0, count);
            foreach (AIActor actor in targets)
            {
                if (!actor || actor.IsHarmlessEnemy) continue;
                if (selected-- == 0) return actor;
            }
            return null;
        }

        public static List<AIActor> PlayerProjectileRoomTargets(RoomHandler room,
            RoomHandler.ActiveEnemyType type, Projectile projectile)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient
                || !(projectile.Owner is PlayerController)
                || projectile.Owner != GameManager.Instance.PrimaryPlayer)
                return room.GetActiveEnemies(type);

            return plugin.PlayerReplicaRoomTargets(room, plugin.PlayerTargetResult(plugin.playerProjectileTargets));
        }

        public static List<AIActor> PlayerMeleeRoomTargets(RoomHandler room,
            RoomHandler.ActiveEnemyType type, Gun gun)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient
                || !(gun.CurrentOwner is PlayerController)
                || gun.CurrentOwner != GameManager.Instance.PrimaryPlayer)
                return room.GetActiveEnemies(type);

            return plugin.PlayerReplicaRoomTargets(room, plugin.PlayerTargetResult(plugin.playerMeleeTargets));
        }

        private List<AIActor> RentReplicaTargetList()
        {
            return freeReplicaTargetLists.Count == 0 ? new List<AIActor>() : freeReplicaTargetLists.Pop();
        }

        private List<AIActor> PlayerReplicaRoomTargets(RoomHandler room, List<AIActor> targets)
        {
            targets.Clear();
            Dungeon level = GameManager.Instance.Dungeon;
            DungeonData dungeon = level == null ? null : level.data;
            if (dungeon == null)
            {
                ClearReplicaTargetRooms();
                return targets;
            }
            int frame = Time.frameCount;
            List<AIActor> bucket;
            if (replicaTargetFrame != frame || replicaTargetFloor != myFloor
                || !ReferenceEquals(replicaTargetDungeon, dungeon) || replicaMovementDepth != 0)
            {
                ClearReplicaTargetRooms();
                foreach (EnemyState state in enemyStates.Values)
                {
                    AIActor actor = state.actor;
                    if (state.floor != myFloor || actor == null || !IsNetworkEnemyReplica(actor)) continue;
                    Vector2 position = actor.CenterPosition;
                    IntVector2 cell = new IntVector2(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y));
                    if (!dungeon.CheckInBoundsAndValid(cell)) continue;
                    object key = (object)dungeon.GetAbsoluteRoomFromPosition(cell) ?? dungeon;
                    if (!replicaTargetRooms.TryGetValue(key, out bucket))
                        replicaTargetRooms.Add(key, bucket = RentReplicaTargetList());
                    bucket.Add(actor);
                }
                replicaTargetFloor = myFloor;
                replicaTargetDungeon = dungeon;
                replicaTargetFrame = frame;
            }

            // Never hand the cached list to native code: some callers mutate their results.
            if (replicaTargetRooms.TryGetValue((object)room ?? dungeon, out bucket))
                foreach (AIActor actor in bucket)
                    if (actor != null) targets.Add(actor);
            return targets;
        }
    }
}
