using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class ReplicaDiscardLease : MonoBehaviour
    {
        internal AIActor actor;
        internal float deadline;
        internal bool ownsBody = true;

        private void OnDisable()
        {
            ownsBody = false;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private readonly List<ReplicaDiscardLease> replicaDiscardBodies = new List<ReplicaDiscardLease>();

        private void ScheduleReplicaDiscard(EnemyState state)
        {
            if (state == null || state.actor == null || !state.actor.gameObject.activeInHierarchy) return;
            foreach (ReplicaDiscardLease pending in replicaDiscardBodies)
                if (pending != null && pending.ownsBody && ReferenceEquals(pending.actor, state.actor)) return;
            ReplicaDiscardLease lease = state.actor.gameObject.AddComponent<ReplicaDiscardLease>();
            lease.actor = state.actor;
            lease.deadline = Time.unscaledTime + 3f;
            replicaDiscardBodies.Add(lease);
        }

        private void TickReplicaDiscards()
        {
            if (!IsClient || replicaDiscardBodies.Count == 0) return;
            for (int index = replicaDiscardBodies.Count - 1; index >= 0; index--)
            {
                ReplicaDiscardLease lease = replicaDiscardBodies[index];
                if (lease != null && Time.unscaledTime < lease.deadline) continue;
                replicaDiscardBodies.RemoveAt(index);
                if (lease == null) continue;
                AIActor actor = lease.actor;
                bool presenting = false;
                if (actor != null)
                {
                    foreach (EnemyState current in enemyStates.Values)
                        if (current != null && ReferenceEquals(current.actor, actor) && !current.clientTerminal) { presenting = true; break; }
                    EnemyDeathPlayback playback;
                    presenting |= activeEnemyDeaths.TryGetValue(actor.gameObject.GetInstanceID(), out playback)
                        && playback.body == actor.gameObject;
                    if (!presenting)
                        foreach (PendingEnemyDeathVisual pending in pendingEnemyDeathVisuals)
                            if (pending.state != null && ReferenceEquals(pending.state.actor, actor)) { presenting = true; break; }
                }
                if (lease.ownsBody && actor != null && !presenting)
                {
                    DropReplicaBodyPartsFor(actor);
                    DrawSmoothing.Clear(actor);
                    try
                    {
                        if (!SpawnManager.Despawn(actor.gameObject)) UnityEngine.Object.Destroy(actor.gameObject);
                    }
                    catch (Exception) { UnityEngine.Object.Destroy(actor.gameObject); }
                    replicaDiscardFallbacks++;
                }
                UnityEngine.Object.Destroy(lease);
            }
        }

        private void ClearReplicaDiscards()
        {
            foreach (ReplicaDiscardLease lease in replicaDiscardBodies)
            {
                if (lease == null) continue;
                if (lease.ownsBody && lease.actor != null) UnityEngine.Object.Destroy(lease.actor.gameObject);
                UnityEngine.Object.Destroy(lease);
            }
            replicaDiscardBodies.Clear();
        }
    }
}
