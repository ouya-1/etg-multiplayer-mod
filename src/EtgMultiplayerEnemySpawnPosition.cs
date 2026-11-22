using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly List<AIActor> pendingEnemySpawnPositions = new List<AIActor>();

        private void InstallEnemySpawnPositionHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(SpawnEnemyOnDeath), "HandleSpawn", new Type[] { typeof(AIActor) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemySpawnPositionPostfix"));
            harmony.Patch(AccessTools.Method(typeof(PhysicsEngine), "LateUpdate"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemySpawnPhysicsPostfix"));
        }

        public static void EnemySpawnPositionPostfix(AIActor spawnedActor)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || spawnedActor == null) return;
            plugin.TrackEnemySpawnPosition(spawnedActor);
        }

        public static void EnemySpawnPhysicsPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (!plugin.hosting || !plugin.sessionStarted)
            {
                plugin.pendingEnemySpawnPositions.Clear();
                return;
            }
            plugin.CompletePendingEnemySpawnPositions();
        }

        private void TrackEnemySpawnPosition(AIActor actor)
        {
            if (actor.specRigidbody.ImpartedPixelsToMove != IntVector2.Zero)
            {
                pendingEnemySpawnPositions.Add(actor);
                return;
            }
            PublishEnemySpawnPosition(actor);
        }

        private void CompletePendingEnemySpawnPositions()
        {
            for (int i = pendingEnemySpawnPositions.Count - 1; i >= 0; i--)
            {
                AIActor actor = pendingEnemySpawnPositions[i];
                if (actor == null || actor.specRigidbody == null || !actor.specRigidbody.isActiveAndEnabled)
                {
                    pendingEnemySpawnPositions.RemoveAt(i);
                    continue;
                }
                if (actor.specRigidbody.ImpartedPixelsToMove != IntVector2.Zero) continue;
                PublishEnemySpawnPosition(actor);
                pendingEnemySpawnPositions.RemoveAt(i);
            }
        }

        private void PublishEnemySpawnPosition(AIActor actor)
        {
            int id;
            if (!TryFindEnemyActor(actor, out id)) return;
            EnemyState state;
            if (!enemyStates.TryGetValue(id, out state) || state == null || state.actor != actor) return;
            Vector3 position = actor.transform.position;
            if (state.hasPublishedPosition && position.x == state.publishedPosition.x
                && position.y == state.publishedPosition.y && position.z == state.publishedPosition.z) return;
            state.prev = state.net = position;
            BroadcastWorldPacket(BuildEnemyDefinition(id, state));
        }
    }
}
