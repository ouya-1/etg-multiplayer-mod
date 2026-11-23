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

        private void InstallPlayerProjectileTargetHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(HomingModifier), "ModifyVelocity"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerProjectileTargetsTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(CerebralBoreProjectile), "AcquireTarget"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerProjectileTargetsTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(SpawnProjModifier), "Update"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerProjectileTargetsTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(ChainBulletsModifier), "DoChain"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerProjectileTargetsTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(InstantlyDamageAllProjectile), "Move"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerProjectileTargetsTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(Gun), "DealDamageToEnemiesInArc"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerProjectileTargetsTranspiler"));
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

            List<AIActor> targets = PlayerProjectileRoomTargets(room, RoomHandler.ActiveEnemyType.All, projectile);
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

            return plugin.PlayerReplicaRoomTargets(room, plugin.playerProjectileTargets);
        }

        public static List<AIActor> PlayerMeleeRoomTargets(RoomHandler room,
            RoomHandler.ActiveEnemyType type, Gun gun)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient
                || !(gun.CurrentOwner is PlayerController)
                || gun.CurrentOwner != GameManager.Instance.PrimaryPlayer)
                return room.GetActiveEnemies(type);

            return plugin.PlayerReplicaRoomTargets(room, plugin.playerMeleeTargets);
        }

        private List<AIActor> PlayerReplicaRoomTargets(RoomHandler room, List<AIActor> targets)
        {
            targets.Clear();
            DungeonData dungeon = GameManager.Instance.Dungeon.data;
            foreach (EnemyState state in enemyStates.Values)
            {
                AIActor actor = state.actor;
                if (state.floor != myFloor || actor == null || !IsNetworkEnemyReplica(actor)) continue;
                Vector2 position = actor.CenterPosition;
                IntVector2 cell = new IntVector2(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y));
                if (dungeon.CheckInBoundsAndValid(cell) && dungeon.GetAbsoluteRoomFromPosition(cell) == room)
                    targets.Add(actor);
            }
            return targets;
        }
    }
}
