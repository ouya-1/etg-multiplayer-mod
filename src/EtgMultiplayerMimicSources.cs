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

        private readonly Dictionary<int, ClientMimicSource> pendingClientMimicSources = new Dictionary<int, ClientMimicSource>();
        private readonly HashSet<int> completedMimicChestSources = new HashSet<int>();
        private readonly HashSet<IntVector2> completedMimicChestCells = new HashSet<IntVector2>();
        private readonly HashSet<IntVector2> completedMimicPedestalCells = new HashSet<IntVector2>();
        private readonly List<int> clientMimicSourceScratch = new List<int>();
        private float clientMimicSourceRetryAt;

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
            if (!IsClient || pendingClientMimicSources.Count == 0 || Time.unscaledTime < clientMimicSourceRetryAt) return;
            clientMimicSourceRetryAt = Time.unscaledTime + 0.25f;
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
            completedMimicChestSources.Clear();
            completedMimicChestCells.Clear();
            completedMimicPedestalCells.Clear();
            clientMimicSourceScratch.Clear();
            clientMimicSourceRetryAt = 0f;
        }
    }
}
