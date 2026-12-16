using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo MonsterBallContainsEnemyField =
            AccessTools.Field(typeof(MonsterBallItem), "m_containsEnemy");

        private static readonly FieldInfo MonsterBallStoredGuidField =
            AccessTools.Field(typeof(MonsterBallItem), "m_storedEnemyGuid");

        private static readonly MethodInfo MonsterBallHandleTossedMethod =
            AccessTools.Method(typeof(MonsterBallItem), "HandleTossedBallGrounded", new Type[] { typeof(DebrisObject) });

        private static readonly MethodInfo MonsterBallHandleActiveTossedMethod =
            AccessTools.Method(typeof(MonsterBallItem), "HandleActiveTossedBallGrounded", new Type[] { typeof(DebrisObject) });

        private static readonly PropertyInfo PlayerItemIsCurrentlyActiveProperty =
            AccessTools.Property(typeof(PlayerItem), "IsCurrentlyActive");

        private static readonly MethodInfo PlayerItemApplyCooldownMethod =
            AccessTools.Method(typeof(PlayerItem), "ApplyCooldown", new Type[] { typeof(PlayerController) });

        private static readonly FieldInfo TalkingGunOwnerField =
            AccessTools.Field(typeof(TalkingGunModifier), "m_owner");

        [ThreadStatic] private static int clientReplicaHasActiveEnemiesDepth;

        [ThreadStatic] private static int clientDirectStunForwardDepth;

        private static GameActorCharmEffect cachedMonsterBallCharmEffect;

        private const byte MonsterBallCaptureTrapAction = 0xBD;

        private const byte MonsterBallReleaseTrapAction = 0xBC;

        private int clientDirectStunFloor = int.MinValue;

        private readonly Dictionary<int, float> clientDirectStunLastSentAt = new Dictionary<int, float>();

        private static GameActorCharmEffect ResolveMonsterBallCharmEffect(MonsterBallItem sample)
        {
            if (sample != null && sample.CharmEffect != null)
            {
                cachedMonsterBallCharmEffect = sample.CharmEffect;
                return cachedMonsterBallCharmEffect;
            }
            if (cachedMonsterBallCharmEffect != null) return cachedMonsterBallCharmEffect;
            if (PickupObjectDatabase.HasInstance && PickupObjectDatabase.Instance != null
                && PickupObjectDatabase.Instance.Objects != null)
            {
                for (int i = 0; i < PickupObjectDatabase.Instance.Objects.Count; i++)
                {
                    MonsterBallItem ball = PickupObjectDatabase.Instance.Objects[i] as MonsterBallItem;
                    if (ball != null && ball.CharmEffect != null)
                    {
                        cachedMonsterBallCharmEffect = ball.CharmEffect;
                        return cachedMonsterBallCharmEffect;
                    }
                }
            }
            return null;
        }

        private static int FindEnemyDatabaseEntryIndex(string enemyGuid)
        {
            if (string.IsNullOrEmpty(enemyGuid)) return -1;
            EnemyDatabase db = EnemyDatabase.Instance;
            if (db == null || db.Entries == null) return -1;
            for (int i = 0; i < db.Entries.Count; i++)
            {
                EnemyDatabaseEntry entry = db.Entries[i];
                if (entry != null && entry.myGuid == enemyGuid)
                {
                    return i;
                }
            }
            return -1;
        }

        private static bool ClientMonsterBallCapturePrefix(MonsterBallItem __instance, DebrisObject __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin == null || __instance == null
                || !MasteryHiddenFloorRules.ShouldInterceptClientMonsterBallCapture(
                    plugin.IsClient,
                    plugin.sessionStarted,
                    primary != null && __instance.LastOwner == primary,
                    __0 != null))
            {
                return true;
            }
            if (MonsterBallHandleTossedMethod != null)
            {
                Action<DebrisObject> handler = Delegate.CreateDelegate(
                    typeof(Action<DebrisObject>), __instance, MonsterBallHandleTossedMethod, false) as Action<DebrisObject>;
                if (handler != null)
                {
                    __0.OnGrounded = (Action<DebrisObject>)Delegate.Remove(__0.OnGrounded, handler);
                }
            }
            MonsterBallItem component = __0.GetComponent<MonsterBallItem>();
            if (component != null && component.spriteAnimator != null)
            {
                component.spriteAnimator.Play("monster_ball_open");
            }
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            RoomHandler room = (gm != null && gm.Dungeon != null && gm.Dungeon.data != null)
                ? __0.transform.position.GetAbsoluteRoom() : null;
            if (room == null) return false;
            Vector2 center = __0.sprite != null ? __0.sprite.WorldCenter : (Vector2)__0.transform.position;
            List<AIActor> candidates = plugin.PlayerReplicaRoomTargets(room, plugin.clientProjectileRoomTargetsScratch);
            AIActor nearest = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < candidates.Count; i++)
            {
                AIActor a = candidates[i];
                if (a == null || a.IsGone || !a.IsNormalEnemy || a.IsHarmlessEnemy
                    || a.healthHaver == null || a.healthHaver.IsDead || a.healthHaver.IsBoss)
                {
                    continue;
                }
                float dist = Vector2.Distance(center, a.CenterPosition);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    nearest = a;
                }
            }
            if (nearest != null && bestDist < 10f)
            {
                int enemyId;
                EnemyState state;
                if (plugin.TryFindEnemy(nearest.healthHaver, out enemyId, out state)
                    && enemyId > 0 && state.floor == plugin.myFloor)
                {
                    if (component != null)
                    {
                        if (MonsterBallContainsEnemyField != null) MonsterBallContainsEnemyField.SetValue(component, true);
                        if (MonsterBallStoredGuidField != null) MonsterBallStoredGuidField.SetValue(component, nearest.EnemyGuid);
                    }
                    LootEngine.DoDefaultItemPoof(nearest.CenterPosition);
                    plugin.SendCustomEnvironmentTrapRequest(
                        enemyId, nearest.CenterPosition, MonsterBallCaptureTrapAction);
                }
            }
            return false;
        }

        private static bool ApplyMonsterBallCaptureTrapPrefix(
            EtgMultiplayerPlugin __instance, int id, int slot, uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsMonsterBallCaptureTrapRequest(
                !__instance.IsClient && __instance.hosting,
                __instance.sessionStarted,
                direction,
                MonsterBallCaptureTrapAction,
                id))
            {
                return true;
            }
            Peer remote;
            EnemyState state;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || !__instance.enemyStates.TryGetValue(id, out state) || state == null
                || state.floor != __instance.hostFloorCounter || state.actor == null || state.actor.IsGone
                || !state.actor.IsNormalEnemy || state.actor.IsHarmlessEnemy
                || state.actor.healthHaver == null || state.actor.healthHaver.IsDead || state.actor.healthHaver.IsBoss)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            LootEngine.DoDefaultItemPoof(state.actor.CenterPosition);
            state.actor.EraseFromExistence();
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static bool ClientMonsterBallReleasePrefix(MonsterBallItem __instance, DebrisObject __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            MonsterBallItem component = __0 != null ? __0.GetComponent<MonsterBallItem>() : null;
            string storedGuid = null;
            if (MonsterBallStoredGuidField != null)
            {
                if (__instance != null) storedGuid = MonsterBallStoredGuidField.GetValue(__instance) as string;
                if (string.IsNullOrEmpty(storedGuid) && component != null)
                {
                    storedGuid = MonsterBallStoredGuidField.GetValue(component) as string;
                }
            }
            if (plugin == null || __instance == null
                || !MasteryHiddenFloorRules.ShouldInterceptClientMonsterBallRelease(
                    plugin.IsClient,
                    plugin.sessionStarted,
                    primary != null && __instance.LastOwner == primary,
                    __0 != null,
                    !string.IsNullOrEmpty(storedGuid)))
            {
                return true;
            }
            ResolveMonsterBallCharmEffect(__instance);
            if (MonsterBallHandleActiveTossedMethod != null)
            {
                Action<DebrisObject> handler = Delegate.CreateDelegate(
                    typeof(Action<DebrisObject>), __instance, MonsterBallHandleActiveTossedMethod, false) as Action<DebrisObject>;
                if (handler != null)
                {
                    __0.OnGrounded = (Action<DebrisObject>)Delegate.Remove(__0.OnGrounded, handler);
                }
            }
            if (component != null && component.spriteAnimator != null)
            {
                component.spriteAnimator.Play("monster_ball_open");
            }
            Vector2 dropPos = __0.sprite != null ? __0.sprite.WorldCenter : (Vector2)__0.transform.position;
            int entryIndex = FindEnemyDatabaseEntryIndex(storedGuid);
            if (entryIndex >= 0)
            {
                plugin.SendCustomEnvironmentTrapRequest(entryIndex, dropPos, MonsterBallReleaseTrapAction);
            }
            if (component != null)
            {
                if (MonsterBallContainsEnemyField != null) MonsterBallContainsEnemyField.SetValue(component, false);
                if (MonsterBallStoredGuidField != null) MonsterBallStoredGuidField.SetValue(component, string.Empty);
                if (PlayerItemIsCurrentlyActiveProperty != null)
                {
                    PlayerItemIsCurrentlyActiveProperty.SetValue(component, false, null);
                }
                PlayerController cooldownOwner = __instance.LastOwner != null ? __instance.LastOwner : primary;
                if (PlayerItemApplyCooldownMethod != null && cooldownOwner != null)
                {
                    PlayerItemApplyCooldownMethod.Invoke(component, new object[] { cooldownOwner });
                }
            }
            return false;
        }

        private static bool ApplyMonsterBallReleaseTrapPrefix(
            EtgMultiplayerPlugin __instance, int id, int slot, uint txn, PeerHandle source, Vector2 position, byte direction)
        {
            if (__instance == null || !MasteryHiddenFloorRules.IsMonsterBallReleaseTrapRequest(
                !__instance.IsClient && __instance.hosting,
                __instance.sessionStarted,
                direction,
                MonsterBallReleaseTrapAction,
                id,
                position.x,
                position.y))
            {
                return true;
            }
            Peer remote;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (__instance.IsCoopDown(slot) || !__instance.remotePlayers.TryGetValue(slot, out remote) || remote == null
                || !remote.hasPos || remote.floor != __instance.hostFloorCounter
                || gm == null || gm.Dungeon == null || gm.Dungeon.data == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            EnemyDatabase db = EnemyDatabase.Instance;
            if (db == null || db.Entries == null || id < 0 || id >= db.Entries.Count || db.Entries[id] == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            AIActor prefab = db.Entries[id].GetPrefab<AIActor>();
            IntVector2 cell = new Vector3(position.x, position.y, 0f).IntXY();
            RoomHandler room = gm.Dungeon.data.CheckInBoundsAndValid(cell.x, cell.y)
                ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell) : null;
            if (prefab == null || room == null)
            {
                __instance.SendEnvironmentAck(source, EnvironmentAckUnknown, txn, id, 0f);
                return false;
            }
            IntVector2 spawnCell = room.GetBestRewardLocation(prefab.Clearance, position);
            AIActor spawned = AIActor.Spawn(prefab, spawnCell, room, true);
            GameActorCharmEffect charm = ResolveMonsterBallCharmEffect(null);
            if (spawned != null && charm != null)
            {
                spawned.ApplyEffect(charm);
            }
            __instance.SendEnvironmentAck(source, EnvironmentAckApplied, txn, id, 0f);
            return false;
        }

        private static void ClientHasActiveEnemiesScopeFinalizer(bool __state)
        {
            if (__state && clientReplicaHasActiveEnemiesDepth > 0)
            {
                clientReplicaHasActiveEnemiesDepth--;
            }
        }

        private static bool ClientScopedGetActiveEnemiesCountPrefix(RoomHandler __instance, ref int __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (clientReplicaHasActiveEnemiesDepth > 0
                && plugin != null
                && plugin.IsClient
                && plugin.sessionStarted
                && __instance != null)
            {
                List<AIActor> targets = plugin.PlayerReplicaRoomPresence(
                    __instance, plugin.clientProjectileRoomTargetsScratch);
                int count = 0;
                for (int i = 0; i < targets.Count; i++)
                {
                    AIActor a = targets[i];
                    if (a != null && !a.IsGone && a.healthHaver != null && !a.healthHaver.IsDead)
                    {
                        count++;
                    }
                }
                __result = count;
                return false;
            }
            return true;
        }

        private static PlayerController ResolveActiveSummonLifespanOwner(object iterator)
        {
            if (iterator == null) return null;
            if (!activeSummonLifespanOwnerFieldSearched)
            {
                FieldInfo[] fields = iterator.GetType().GetFields(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                for (int i = 0; i < fields.Length; i++)
                {
                    if (fields[i].FieldType == typeof(PlayerController))
                    {
                        activeSummonLifespanOwnerField = fields[i];
                        break;
                    }
                }
                activeSummonLifespanOwnerFieldSearched = true;
            }
            return activeSummonLifespanOwnerField != null
                ? activeSummonLifespanOwnerField.GetValue(iterator) as PlayerController : null;
        }

        private static void ClientActiveSummonCanBeUsedPrefix(PlayerController __0, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin != null && MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(
                plugin.IsClient, plugin.sessionStarted, primary != null && __0 == primary))
            {
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientActiveSummonLifespanPrefix(object __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            PlayerController owner = ResolveActiveSummonLifespanOwner(__instance);
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(
                plugin.IsClient, plugin.sessionStarted, primary != null && owner == primary))
            {
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientSpawnObjectCanBeUsedPrefix(
            SpawnObjectPlayerItem __instance, PlayerController __0, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (plugin != null && __instance != null
                && MasteryHiddenFloorRules.ShouldScopeClientSpawnObjectEnemyCheck(
                    plugin.IsClient,
                    plugin.sessionStarted,
                    __instance.RequireEnemiesInRoom,
                    primary != null && __0 == primary))
            {
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientCompanionFollowHasEnemiesPrefix(
            CompanionFollowPlayerBehavior __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !__instance.DisableInCombat || BehaviorBaseAiActorField == null)
            {
                return;
            }
            AIActor actor = BehaviorBaseAiActorField.GetValue(__instance) as AIActor;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(
                plugin.IsClient, plugin.sessionStarted, primary != null && actor != null && actor.CompanionOwner == primary))
            {
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientCompanionControllerHasEnemiesPrefix(CompanionController __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController owner = CompanionControllerOwnerField != null
                ? CompanionControllerOwnerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(
                plugin.IsClient, plugin.sessionStarted, primary != null && owner == primary))
            {
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientCopCompanionUpdateHasEnemiesPrefix(CompanionController __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !__instance.IsCop) return;
            PlayerController owner = CompanionControllerOwnerField != null
                ? CompanionControllerOwnerField.GetValue(__instance) as PlayerController : null;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(
                plugin.IsClient, plugin.sessionStarted, primary != null && owner == primary))
            {
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientTalkingGunHasEnemiesPrefix(TalkingGunModifier __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || TalkingGunOwnerField == null) return;
            PlayerController owner = TalkingGunOwnerField.GetValue(__instance) as PlayerController;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientReplicaEnemyCheck(
                plugin.IsClient, plugin.sessionStarted, primary != null && owner == primary))
            {
                clientReplicaHasActiveEnemiesDepth++;
                __state = true;
            }
        }

        private static void ClientDirectStunScopeFinalizer(bool __state)
        {
            if (__state && clientDirectStunForwardDepth > 0)
            {
                clientDirectStunForwardDepth--;
            }
        }

        private static void ClientDirectStunForwardPrefix(BehaviorSpeculator __instance, float __0)
        {
            if (clientDirectStunForwardDepth <= 0 || __instance == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            AIActor actor = __instance.aiActor;
            if (actor == null || actor.healthHaver == null) return;
            if (plugin.clientDirectStunFloor != plugin.myFloor)
            {
                plugin.clientDirectStunFloor = plugin.myFloor;
                plugin.clientDirectStunLastSentAt.Clear();
            }
            int enemyId = 0;
            EnemyState enemy;
            if (plugin.TryFindEnemy(actor.healthHaver, out enemyId, out enemy) && enemy.floor != plugin.myFloor)
            {
                enemyId = 0;
            }
            float now = Time.unscaledTime;
            float lastSentAt = -999f;
            float prevSent;
            if (enemyId > 0 && plugin.clientDirectStunLastSentAt.TryGetValue(enemyId, out prevSent))
            {
                lastSentAt = prevSent;
            }
            if (!MasteryHiddenFloorRules.ShouldSendClientScopedStunRequest(
                plugin.IsClient,
                plugin.sessionStarted,
                clientDirectStunForwardDepth > 0,
                enemyId,
                actor.healthHaver.IsBoss,
                __0,
                now - lastSentAt,
                0.35f))
            {
                return;
            }
            int packed = MasteryHiddenFloorRules.PackEnemyIdAndDurationTenths(enemyId, __0);
            if (packed > 0)
            {
                plugin.clientDirectStunLastSentAt[enemyId] = now;
                plugin.SendCustomEnvironmentTrapRequest(packed, actor.CenterPosition, BoomerangStunTrapAction);
            }
        }

        private static void ClientInstantAllStunPrefix(InstantlyDamageAllProjectile __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !__instance.AppliesStun) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientDirectStunForward(
                plugin.IsClient, plugin.sessionStarted, primary != null && __instance.Owner == primary))
            {
                clientDirectStunForwardDepth++;
                __state = true;
            }
        }

        private static void ClientCerebralBoreStunPrefix(CerebralBoreProjectile __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientDirectStunForward(
                plugin.IsClient, plugin.sessionStarted, primary != null && __instance.Owner == primary))
            {
                clientDirectStunForwardDepth++;
                __state = true;
            }
        }

        private static void ClientStunCompanionBehaviorPrefix(StunEnemiesBehavior __instance, ref bool __state)
        {
            __state = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || BehaviorBaseAiActorField == null) return;
            AIActor actor = BehaviorBaseAiActorField.GetValue(__instance) as AIActor;
            PlayerController primary = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (MasteryHiddenFloorRules.ShouldScopeClientDirectStunForward(
                plugin.IsClient,
                plugin.sessionStarted,
                primary != null && actor != null && actor.CompanionOwner == primary))
            {
                clientDirectStunForwardDepth++;
                __state = true;
            }
        }

        private void ClearMasteryDirectStunState()
        {
            clientDirectStunFloor = int.MinValue;
            clientDirectStunLastSentAt.Clear();
        }
    }
}
