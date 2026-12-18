using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : ProjectileSnapshotRouter.IRuntime
    {
        private void BroadcastProjectileChunk(List<NetworkProjectile> states, int start, int count,
            uint sourceMillis)
        {
            BroadcastProjectilePacket(ProjectileSnapshotRouter.BuildChunk(projectilesState, states, start, count,
                sourceMillis, ProjectileSourceOffset));
        }

        private bool BroadcastProjectilePacket(byte[] packet)
        {
            return BroadcastWorldPacket(packet);
        }

        private byte[] ProjectileChunkScratch(int count)
        {
            return ProjectileSnapshotRouter.ChunkScratch(projectilesState, count);
        }

        private void WriteProjectileRecord(byte[] packet, int offset, NetworkProjectile state)
        {
            ProjectileSnapshotRouter.WriteRecord(packet, offset, state);
        }

        private static bool IsProjectileSampleNewer(uint incoming, uint previous)
        {
            return ProjectileSnapshotRouter.IsNewer(incoming, previous);
        }

        private void HandleProjectileSnapshot(byte[] packet)
        {
            ProjectileSnapshotRouter.Receive(this, projectilesState, packet, ProjectileSourceOffset, CorpseProjectileKind);
        }

        void ProjectileSnapshotRouter.IRuntime.Seal(byte[] packet) { HandleBirthGroupSeal(packet); }
        void ProjectileSnapshotRouter.IRuntime.ProfileRecords(int count) { ProfileEntityRecords(count); }
        float ProjectileSnapshotRouter.IRuntime.ArrivalTime() { return SampleArrivalTime(); }
        void ProjectileSnapshotRouter.IRuntime.RecordAnomaly() { playerShotSourceClock.RecordAnomaly(); }
        void ProjectileSnapshotRouter.IRuntime.RecordGap(byte kind) { playerShotSourceClock.RecordGap(kind); }
        void ProjectileSnapshotRouter.IRuntime.RecordRelocation() { playerShotSourceClock.RecordRelocation(); }
        void ProjectileSnapshotRouter.IRuntime.PruneLateCreates() { PruneLateCreateProjectiles(); }
        bool ProjectileSnapshotRouter.IRuntime.IsChallengeTrap(ushort owner, byte kind)
        {
            return IsTrapOwner(owner) && kind == RoomChallengeProjectileKind;
        }
        NetworkProjectile ProjectileSnapshotRouter.IRuntime.NewRecord()
        {
            return IsClient ? RentClientNetworkProjectile() : new NetworkProjectile();
        }
        void ProjectileSnapshotRouter.IRuntime.AcceptSprite(NetworkProjectile state, ushort spriteId)
        {
            AcceptLoopSnapshot(state, spriteId);
        }
        void ProjectileSnapshotRouter.IRuntime.TraceBirth(uint id, uint key)
        {
            BirthGroupTraceRecord(BirthGroupTraceRow.StageReceive, id, key, 0, 0, 0);
        }

        private readonly List<AIActor> playerProjectileTargets = new List<AIActor>();
        private readonly List<AIActor> playerMeleeTargets = new List<AIActor>();
        private readonly List<AIActor> boomerangTargets = new List<AIActor>();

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
            MethodInfo tigerFind = AccessTools.Method(typeof(TigerProjectile), "FindTarget", Type.EmptyTypes);
            MethodInfo tigerMoveNext = tigerFind == null ? null : AccessTools.EnumeratorMoveNext(tigerFind);
            if (tigerMoveNext != null && TigerFindTargetOwnerField(tigerMoveNext.DeclaringType) != null)
                harmony.Patch(tigerMoveNext, prefix: begin,
                    transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TigerProjectileTargetsTranspiler"),
                    finalizer: end);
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
                            : randomTarget ? "PlayerProjectileRandomRoomTarget"
                                : __originalMethod.DeclaringType == typeof(BoomerangProjectile) ? "BoomerangRoomTargets"
                                    : __originalMethod.DeclaringType == typeof(CerebralBoreProjectile)
                                        ? "CerebralBoreRoomTargets" : "PlayerProjectileRoomTargets");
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

        private static FieldInfo TigerFindTargetOwnerField(Type iteratorType)
        {
            if (iteratorType == null) return null;
            FieldInfo found = null;
            FieldInfo[] fields = iteratorType.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i].FieldType != typeof(TigerProjectile)) continue;
                if (found != null) return null;
                found = fields[i];
            }
            return found;
        }

        public static IEnumerable<CodeInstruction> TigerProjectileTargetsTranspiler(
            IEnumerable<CodeInstruction> original, MethodBase __originalMethod)
        {
            FieldInfo ownerField = TigerFindTargetOwnerField(__originalMethod.DeclaringType);
            MethodInfo query = AccessTools.Method(typeof(RoomHandler), "GetActiveEnemies",
                new Type[] { typeof(RoomHandler.ActiveEnemyType) });
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "TigerRoomTargets");
            foreach (CodeInstruction instruction in original)
            {
                if (ownerField == null || !instruction.Calls(query))
                {
                    yield return instruction;
                    continue;
                }
                CodeInstruction owner = new CodeInstruction(OpCodes.Ldarg_0);
                owner.labels.AddRange(instruction.labels);
                owner.blocks.AddRange(instruction.blocks);
                yield return owner;
                yield return new CodeInstruction(OpCodes.Ldfld, ownerField);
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

        private enum PlayerTargetConsumer { Generic, Tiger, CerebralBore }

        public static List<AIActor> PlayerProjectileRoomTargets(RoomHandler room,
            RoomHandler.ActiveEnemyType type, Projectile projectile)
        {
            return PlayerProjectileRoomTargetsForConsumer(room, type, projectile, PlayerTargetConsumer.Generic);
        }

        public static List<AIActor> TigerRoomTargets(RoomHandler room,
            RoomHandler.ActiveEnemyType type, Projectile projectile)
        {
            return PlayerProjectileRoomTargetsForConsumer(room, type, projectile, PlayerTargetConsumer.Tiger);
        }

        public static List<AIActor> CerebralBoreRoomTargets(RoomHandler room,
            RoomHandler.ActiveEnemyType type, Projectile projectile)
        {
            return PlayerProjectileRoomTargetsForConsumer(room, type, projectile, PlayerTargetConsumer.CerebralBore);
        }

        private static List<AIActor> PlayerProjectileRoomTargetsForConsumer(RoomHandler room,
            RoomHandler.ActiveEnemyType type, Projectile projectile, PlayerTargetConsumer consumer)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient
                || projectile == null || !(projectile.Owner is PlayerController)
                || !GameManager.HasInstance || projectile.Owner != GameManager.Instance.PrimaryPlayer)
                return room.GetActiveEnemies(type);

            List<AIActor> targets = plugin.PlayerReplicaRoomTargets(room,
                plugin.PlayerTargetResult(plugin.playerProjectileTargets));
            if (consumer == PlayerTargetConsumer.Generic) return targets;

            int kept = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                AIActor actor = targets[i];
                if (consumer == PlayerTargetConsumer.Tiger ? CanTigerUseReplicaTarget(actor)
                    : CanCerebralBoreUseReplicaTarget(actor))
                    targets[kept++] = actor;
            }
            targets.RemoveRange(kept, targets.Count - kept);
            return targets;
        }

        private static bool CanTigerUseReplicaTarget(AIActor actor)
        {
            // The native iterator reads both health and the root body's UnitCenter.
            return actor != null && actor.healthHaver != null && actor.specRigidbody != null;
        }

        private static bool CanCerebralBoreUseReplicaTarget(AIActor actor)
        {
            // Tracking reads the sprite; boring reads the hitbox and interrupts non-boss AI.
            return CanTigerUseReplicaTarget(actor) && actor.sprite != null
                && actor.specRigidbody.HitboxPixelCollider != null
                && (actor.healthHaver.IsBoss || actor.behaviorSpeculator != null);
        }

        // Keep Boomerang's native nearest-first, one-per-target queue and return path.
        // The host also needs to skip native bodies that have not finished entering.
        public static List<AIActor> BoomerangRoomTargets(RoomHandler room,
            RoomHandler.ActiveEnemyType type, Projectile projectile)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || type != RoomHandler.ActiveEnemyType.All)
                return room.GetActiveEnemies(type);

            if (plugin.IsClient)
            {
                PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
                if (primary == null || projectile == null || projectile.Owner != primary)
                    return room.GetActiveEnemies(type);

                List<AIActor> replicas = plugin.PlayerReplicaRoomTargets(
                    room, plugin.PlayerTargetResult(plugin.boomerangTargets));
                int kept = 0;
                for (int i = 0; i < replicas.Count; i++)
                {
                    AIActor actor = replicas[i];
                    if (plugin.CanBoomerangTargetReplica(actor)) replicas[kept++] = actor;
                }
                replicas.RemoveRange(kept, replicas.Count - kept);
                return replicas;
            }

            List<AIActor> native = room.GetActiveEnemies(type);
            if (!plugin.hosting || native == null) return native;
            List<AIActor> targets = plugin.PlayerTargetResult(plugin.boomerangTargets);
            targets.Clear();
            for (int i = 0; i < native.Count; i++)
            {
                AIActor actor = native[i];
                if (!BoomerangTargetAlive(actor)) continue;
                SpeculativeRigidbody body = actor.specRigidbody;
                if (body != null && body.enabled && body.CollideWithOthers) targets.Add(actor);
            }
            return targets;
        }

        private static bool BoomerangTargetAlive(AIActor actor)
        {
            return actor != null && actor.gameObject.activeInHierarchy && !actor.IsGone
                && (actor.healthHaver == null || !actor.healthHaver.IsDead);
        }

        private bool CanBoomerangTargetReplica(AIActor actor)
        {
            EnemyState state;
            // hasSampleSeq denotes a full authoritative pose; a position correction alone
            // is not enough. The authority's hittable bit, not renderer/engaged/AI enabled
            // or the replica's native body before collision is applied, admits damage proxies.
            return BoomerangTargetAlive(actor) && TryGetEnemyStateByActor(actor, out state)
                && state != null && state.actor == actor && state.floor == myFloor
                && state.hasSampleSeq && !state.clientTerminal && !state.deathObserved
                && !state.inactive && !state.gone && state.hittable;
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

        private readonly List<AIActor> companionTargets = new List<AIActor>();

        internal bool CanQueryCompanionReplicas { get { return sessionStarted && IsClient; } }

        internal List<AIActor> GetCompanionReplicaTargets(RoomHandler room)
        {
            return PlayerReplicaRoomTargets(room, companionTargets);
        }

        private List<AIActor> PlayerReplicaRoomTargets(RoomHandler room, List<AIActor> targets)
        {
            return CopyPlayerReplicaRoomBucket(room, targets, true);
        }

        private List<AIActor> PlayerReplicaRoomPresence(RoomHandler room, List<AIActor> targets)
        {
            return CopyPlayerReplicaRoomBucket(room, targets, false);
        }

        private List<AIActor> CopyPlayerReplicaRoomBucket(RoomHandler room, List<AIActor> targets,
            bool requireHittable)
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
            if (!enemyReplicaRecovery.IsTargetFrame(frame) || replicaTargetFloor != myFloor
                || !enemyReplicaRecovery.IsTargetDungeon(dungeon) || replicaMovementDepth != 0)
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
                enemyReplicaRecovery.PublishTargetCache(dungeon, frame);
            }

            // Cache spatial membership only: an authoritative pose can change readiness
            // between two lookups in the same frame. Never mutate the shared bucket.
            if (replicaTargetRooms.TryGetValue((object)room ?? dungeon, out bucket))
                AppendPlayerReplicaRoomTargets(bucket, targets, requireHittable);
            return targets;
        }

        private void AppendPlayerReplicaRoomTargets(List<AIActor> bucket, List<AIActor> targets,
            bool requireHittable)
        {
            for (int i = 0; i < bucket.Count; i++)
            {
                AIActor actor = bucket[i];
                if (actor != null && (!requireHittable || CanBoomerangTargetReplica(actor)))
                    targets.Add(actor);
            }
        }
    }
}
