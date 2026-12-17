namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly CoopRecoveryInteractionCore coopRecoveryInteraction = new CoopRecoveryInteractionCore();

        private sealed class CoopRecoveryInteractionCore
        {
            private bool clientHostResumeRequired;
            private int localRescueTarget = -1;
            private bool panelOpen;

            internal bool HostResumeRequired { get { return clientHostResumeRequired; } }
            internal bool PanelOpen { get { return panelOpen; } }

            internal void RequireHostResume() { clientHostResumeRequired = true; }
            internal void ClearHostResumeRequirement() { clientHostResumeRequired = false; }

            internal bool TryBeginRescuePulse(int target)
            {
                if (target < 0 && localRescueTarget < 0) return false;
                localRescueTarget = target;
                return true;
            }

            internal void ClearRescueTarget() { localRescueTarget = -1; }
            internal void ForgetRescueTargetForSlot(int slot)
            {
                if (localRescueTarget == slot) ClearRescueTarget();
            }

            internal void OpenNetworkPanel() { panelOpen = true; }
            internal void CloseNetworkPanel() { panelOpen = false; }
            internal void ToggleNetworkPanel() { panelOpen = !panelOpen; }
        }
    }
}
