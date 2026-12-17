namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class CombatHitScopeCore
        {
            private int applyingHitSlot = -1;
            private int applyingEffectSlot = -1;
            private string applyingEffectCause = "none";
            private HitTicket currentHitAck;

            public struct EffectFrame
            {
                public readonly int Slot;
                public readonly string Cause;

                public EffectFrame(int slot, string cause)
                {
                    Slot = slot;
                    Cause = cause;
                }
            }

            public int HitSlot { get { return applyingHitSlot; } }
            public int EffectSlot { get { return applyingEffectSlot; } }
            public HitTicket Ack { get { return currentHitAck; } }

            public void BeginHit(int slot) { applyingHitSlot = slot; }
            public void RestoreHit(int previous) { applyingHitSlot = previous; }

            public EffectFrame CaptureEffect() { return new EffectFrame(applyingEffectSlot, applyingEffectCause); }
            // The slot must already be visible while the caller evaluates the cause expression.
            public void BeginEffect(int slot) { applyingEffectSlot = slot; }
            public void DescribeEffect(string cause) { applyingEffectCause = cause; }
            public void RestoreEffect(EffectFrame previous)
            {
                applyingEffectSlot = previous.Slot;
                applyingEffectCause = previous.Cause;
            }
            public void ResetEffect()
            {
                applyingEffectSlot = -1;
                applyingEffectCause = "none";
            }

            public void BeginAck(HitTicket ticket) { currentHitAck = ticket; }
            public void BeginBatchAck() { currentHitAck = default(HitTicket); }
            public void RestoreAck(HitTicket previous) { currentHitAck = previous; }
        }
    }
}
