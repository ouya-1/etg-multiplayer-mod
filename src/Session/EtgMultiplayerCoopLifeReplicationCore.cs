using UnityEngine;

namespace EtgMultiplayer
{
    // Outgoing life snapshots and rescue pulses belong to this session, not to a floor.
    internal sealed class CoopLifeReplicationCore
    {
        private uint coopLifeRevision;
        private float coopLifeSendTimer;
        private Vector2 localDownAnchor;
        private uint localRescueSequence;
        private bool suppressWipeDeathAnimation;

        internal Vector2 DownAnchor { get { return localDownAnchor; } }
        internal uint RescueSequence { get { return localRescueSequence; } }
        internal bool WipeDeathAnimationSuppressed { get { return suppressWipeDeathAnimation; } }

        internal void BeginHostContinuation()
        {
            coopLifeRevision = 1;
        }

        internal uint NextPacketRevision()
        {
            return ++coopLifeRevision;
        }

        internal uint NextRescuePulseSequence()
        {
            return ++localRescueSequence;
        }

        internal void ResumeRescueSequence(uint nextRescue)
        {
            localRescueSequence = nextRescue;
        }

        internal void RequestBroadcast()
        {
            coopLifeSendTimer = 0f;
        }

        internal void RestartBroadcastInterval()
        {
            coopLifeSendTimer = 0.1f;
        }

        internal bool TryTakeBroadcastTick(float dt)
        {
            coopLifeSendTimer -= dt;
            if (coopLifeSendTimer <= 0f)
            {
                RestartBroadcastInterval();
                return true;
            }
            return false;
        }

        internal void AnchorDownedPlayerAt(Vector2 position)
        {
            localDownAnchor = position;
        }

        internal void ClearDownAnchor()
        {
            localDownAnchor = Vector2.zero;
        }

        internal void BeginSettlementKneel()
        {
            suppressWipeDeathAnimation = true;
        }

        internal void EndSettlementKneel()
        {
            suppressWipeDeathAnimation = false;
        }

        internal void ResetSessionRescueSequence()
        {
            localRescueSequence = 0;
        }

        internal void ResetSessionLifeRevision()
        {
            coopLifeRevision = 0;
        }
    }
}
