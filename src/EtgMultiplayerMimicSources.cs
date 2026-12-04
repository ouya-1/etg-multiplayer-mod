using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ClientMimicSource
        {
            public IntVector2 cell;
            public string guid;
            public bool pedestal;
        }

        private sealed class ClientMimicBirth
        {
            public string guid;
            public Vector3 position;
            public bool hostRealBody;
            public bool terminal;
        }

        private readonly Dictionary<int, ClientMimicSource> pendingClientMimicSources = new Dictionary<int, ClientMimicSource>();
        private readonly Dictionary<int, ClientMimicBirth> pendingClientMimicBirths = new Dictionary<int, ClientMimicBirth>();
        private readonly Queue<int> clientMimicBirthRetries = new Queue<int>();
        private const int MaxClientMimicResourceLoadsPerTick = 8;
        private readonly HashSet<int> completedMimicChestSources = new HashSet<int>();
        private readonly HashSet<IntVector2> completedMimicChestCells = new HashSet<IntVector2>();
        private readonly HashSet<IntVector2> completedMimicPedestalCells = new HashSet<IntVector2>();
        private readonly List<int> clientMimicSourceScratch = new List<int>();
        private float clientMimicSourceRetryAt;

        private AIActor FindClientMimicPrefab(string guid, bool hostRealBody, bool loadResource)
        {
            if (string.IsNullOrEmpty(guid)) return null;
            AIActor prefab = null;
            if (loadResource)
            {
                try { prefab = ResolveEnemyResourcePrefab(guid); } catch (Exception) { }
            }
            else
            {
                prefab = FindLoadedEnemyRoomClearPrefab(guid);
            }
            AIActorDummy dummy = prefab as AIActorDummy;
            if (hostRealBody && dummy != null)
            {
                AIActor realBody = FindEnemyDummyRealBody(dummy);
                if (realBody != null) prefab = realBody;
            }
            return prefab;
        }

        private void RememberClientMimicDefinition(int id, byte[] data, int positionOffset,
            bool haveSpawnSampleSequence, uint spawnSampleSequence)
        {
            if (!IsClient || !haveSpawnSampleSequence || spawnSampleSequence != 0 || data == null || data.Length < positionOffset + 12)
                return;
            if (cleanedClientMimicIds.Contains(id) || pendingClientMimicSources.ContainsKey(id)
                || pendingClientMimicBirths.ContainsKey(id))
                return;
            string guid = EnemyGuidFromSpawnPacket(data);
            if (string.IsNullOrEmpty(guid)) return;
            Vector3 birthPosition = new Vector3(
                BitConverter.ToSingle(data, positionOffset),
                BitConverter.ToSingle(data, positionOffset + 4),
                BitConverter.ToSingle(data, positionOffset + 8));
            bool hostRealBody = data.Length > positionOffset + 12 && (data[positionOffset + 12] & 1) != 0;
            AIActor prefab = FindClientMimicPrefab(guid, hostRealBody, false);
            if (prefab != null)
            {
                if (!prefab.IsMimicEnemy || prefab.GetComponent<WallMimicController>() != null) return;
                RememberClientMimicSource(id, prefab, birthPosition);
                if (pendingClientMimicSources.ContainsKey(id)) return;
            }
            pendingClientMimicBirths.Add(id, new ClientMimicBirth
            {
                guid = guid,
                position = birthPosition,
                hostRealBody = hostRealBody,
                terminal = IsEnemyTombstoned(id)
            });
            clientMimicBirthRetries.Enqueue(id);
        }

        private void ResolveClientMimicBirth(int id, AIActor actor)
        {
            ClientMimicBirth birth;
            if (!pendingClientMimicBirths.TryGetValue(id, out birth)) return;
            if (actor == null) return;
            if (!actor.IsMimicEnemy || actor.GetComponent<WallMimicController>() != null)
            {
                pendingClientMimicBirths.Remove(id);
                return;
            }
            if (cleanedClientMimicIds.Contains(id) || pendingClientMimicSources.ContainsKey(id))
            {
                pendingClientMimicBirths.Remove(id);
                return;
            }
            RememberClientMimicSource(id, actor, birth.position);
            if (pendingClientMimicSources.ContainsKey(id)) pendingClientMimicBirths.Remove(id);
        }

        private bool ConsumeClientMimicTerminalSource(int id)
        {
            if (!IsClient) return false;
            if (cleanedClientMimicIds.Contains(id)) return true;
            ClientMimicBirth birth;
            if (!pendingClientMimicSources.ContainsKey(id) && pendingClientMimicBirths.TryGetValue(id, out birth))
            {
                birth.terminal = true;
                EnemyState state;
                AIActor actor = enemyStates.TryGetValue(id, out state) ? state.actor : null;
                if (actor == null) actor = FindClientMimicPrefab(birth.guid, birth.hostRealBody, false);
                ResolveClientMimicBirth(id, actor);
            }
            if (pendingClientMimicSources.ContainsKey(id))
                RemoveClientMimicChestAt(null, id);
            return cleanedClientMimicIds.Contains(id);
        }

        private void RememberClientMimicSource(int id, AIActor actor, Vector3 birthPosition)
        {
            if (actor == null || !actor.IsMimicEnemy || actor.GetComponent<WallMimicController>() != null
                || cleanedClientMimicIds.Contains(id) || pendingClientMimicSources.ContainsKey(id)) return;
            PixelCollider ground = actor.specRigidbody == null ? null : actor.specRigidbody.GetPixelCollider(ColliderType.Ground);
            if (ground == null) return;
            Vector2 offset = PhysicsEngine.PixelToUnit(new IntVector2(ground.ManualOffsetX, ground.ManualOffsetY));
            Vector2 size = PhysicsEngine.PixelToUnit(new IntVector2(ground.ManualWidth, ground.ManualHeight));
            Vector2 padding = new Vector2((Mathf.CeilToInt(size.x) - size.x) / 2f, 0f).Quantize(0.0625f);
            pendingClientMimicSources[id] = new ClientMimicSource {
                cell = ((Vector2)birthPosition + offset - padding).ToIntVector2(VectorConversions.Floor),
                guid = actor.EnemyGuid, pedestal = actor.EnemyGuid == PedestalMimicGuid
            };
        }

        private void TickClientMimicSources()
        {
            if (!IsClient || (pendingClientMimicSources.Count == 0 && pendingClientMimicBirths.Count == 0)
                || Time.unscaledTime < clientMimicSourceRetryAt) return;
            clientMimicSourceRetryAt = Time.unscaledTime + 0.25f;
            if (pendingClientMimicBirths.Count > 0)
            {
                bool canLoad = CanCreateEnemyDummies();
                int retries = clientMimicBirthRetries.Count;
                int resourceLoads = 0;
                while (retries-- > 0 && resourceLoads < MaxClientMimicResourceLoadsPerTick)
                {
                    int id = clientMimicBirthRetries.Dequeue();
                    ClientMimicBirth birth;
                    if (!pendingClientMimicBirths.TryGetValue(id, out birth)) continue;
                    EnemyState state;
                    AIActor actor = enemyStates.TryGetValue(id, out state) ? state.actor : null;
                    if (!birth.terminal && actor == null)
                    {
                        clientMimicBirthRetries.Enqueue(id);
                        continue;
                    }
                    if (actor == null) actor = FindClientMimicPrefab(birth.guid, birth.hostRealBody, false);
                    if (actor == null && birth.terminal && canLoad)
                    {
                        resourceLoads++;
                        actor = FindClientMimicPrefab(birth.guid, birth.hostRealBody, true);
                    }
                    ResolveClientMimicBirth(id, actor);
                    if (pendingClientMimicBirths.ContainsKey(id)) clientMimicBirthRetries.Enqueue(id);
                }
            }
            if (pendingClientMimicSources.Count == 0) return;
            clientMimicSourceScratch.Clear();
            foreach (int id in pendingClientMimicSources.Keys) clientMimicSourceScratch.Add(id);
            foreach (int id in clientMimicSourceScratch) RemoveClientMimicChestAt(null, id);
        }

        private bool ClientMimicSourceCompleted(ClientMimicSource source)
        {
            if (source.pedestal) return completedMimicPedestalCells.Contains(source.cell);
            if (completedMimicChestCells.Contains(source.cell)) return true;
            foreach (EnvironmentState state in environmentStates.Values)
                if (state.kind == EnvironmentChest && state.lastStatus == EnvironmentChestCarried
                    && state.position.ToIntVector2(VectorConversions.Floor) == source.cell) return true;
            return false;
        }

        private void ClearClientMimicSources()
        {
            cleanedClientMimicIds.Clear();
            pendingClientMimicSources.Clear();
            pendingClientMimicBirths.Clear();
            clientMimicBirthRetries.Clear();
            completedMimicChestSources.Clear();
            completedMimicChestCells.Clear();
            completedMimicPedestalCells.Clear();
            clientMimicSourceScratch.Clear();
            clientMimicSourceRetryAt = 0f;
        }
    }
}
