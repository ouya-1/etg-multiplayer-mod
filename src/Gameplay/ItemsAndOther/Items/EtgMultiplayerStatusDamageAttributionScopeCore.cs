using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class StatusDamageAttributionScopeCore
        {
            private int applyingHealthHitSlot = -1;
            // null: no status scope. Guid.Empty: active, unattributed status, not a slot fallback.
            private Guid? statusDamageParticipant;

            public int HealthHitSlot { get { return applyingHealthHitSlot; } }
            public Guid? DamageParticipant { get { return statusDamageParticipant; } }

            public void EnterHealthHit(int slot) { applyingHealthHitSlot = slot; }
            public void RestoreHealthHit(int previousSlot) { applyingHealthHitSlot = previousSlot; }
            public void EnterStatusDamage(Guid owner) { statusDamageParticipant = owner; }
            public void RestoreStatusDamage(Guid? previousParticipant) { statusDamageParticipant = previousParticipant; }
            public void ResetCombatParticipant() { statusDamageParticipant = null; }
        }
    }
}
