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

    internal interface IReplicaDiscardHost
    {
        bool HasGunonReplay(AIActor actor);
        bool IsPresenting(AIActor actor);
        void DropBodyParts(AIActor actor);
    }

    internal sealed class ReplicaDiscardManager
    {
        private readonly List<ReplicaDiscardLease> replicaDiscardBodies = new List<ReplicaDiscardLease>();

        internal static bool ShouldExemptReplicaDiscard(bool aliveNonTerminal, bool activeDeathPlayback,
            bool pendingDeathVisual, bool activeGunonReplay)
        {
            return aliveNonTerminal || activeDeathPlayback || pendingDeathVisual || activeGunonReplay;
        }

        internal void Schedule(IReplicaDiscardHost host, AIActor actor)
        {
            if (actor == null || !actor.gameObject.activeInHierarchy) return;
            if (host.HasGunonReplay(actor)) return;
            foreach (ReplicaDiscardLease pending in replicaDiscardBodies)
                if (pending != null && pending.ownsBody && ReferenceEquals(pending.actor, actor)) return;
            ReplicaDiscardLease lease = actor.gameObject.AddComponent<ReplicaDiscardLease>();
            lease.actor = actor;
            lease.deadline = Time.unscaledTime + 3f;
            replicaDiscardBodies.Add(lease);
        }

        internal void Tick(IReplicaDiscardHost host, bool isClient, ref long replicaDiscardFallbacks)
        {
            if (!isClient || replicaDiscardBodies.Count == 0) return;
            for (int index = replicaDiscardBodies.Count - 1; index >= 0; index--)
            {
                ReplicaDiscardLease lease = replicaDiscardBodies[index];
                if (lease != null && Time.unscaledTime < lease.deadline) continue;
                replicaDiscardBodies.RemoveAt(index);
                if (lease == null) continue;
                AIActor actor = lease.actor;
                bool presenting = actor != null && host.IsPresenting(actor);
                if (lease.ownsBody && actor != null && !presenting)
                {
                    host.DropBodyParts(actor);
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

        internal void Clear()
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
