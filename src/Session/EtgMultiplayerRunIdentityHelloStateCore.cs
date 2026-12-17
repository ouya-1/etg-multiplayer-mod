using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RunIdentityHelloStateCore
        {
            private float remainingHelloSeconds;
            private Guid activeGameplayRun;

            internal Guid RunId { get { return activeGameplayRun; } }

            internal void RequestImmediateHello()
            {
                remainingHelloSeconds = 0f;
            }

            internal bool TryBeginHello(bool peerSendable, float dt)
            {
                if (!peerSendable) return false;
                remainingHelloSeconds -= dt;
                if (remainingHelloSeconds > 0f) return false;
                remainingHelloSeconds = 0.5f;
                return true;
            }

            internal void DeferForMissingFingerprint()
            {
                remainingHelloSeconds = 0.25f;
            }

            internal void BindGameplayRun(EtgMultiplayerPlugin session)
            {
                activeGameplayRun = session.GameplayRunId();
            }

            internal void LeaveRun()
            {
                activeGameplayRun = Guid.Empty;
            }
        }
    }
}
