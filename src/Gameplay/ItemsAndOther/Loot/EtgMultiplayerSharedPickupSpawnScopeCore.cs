namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class SharedPickupSpawnScopeCore
        {
            private bool active;

            internal bool Active { get { return active; } }
            internal void Enter() { active = true; }
            internal void Restore(bool previous) { active = previous; }
            internal void Clear() { active = false; }
        }
    }
}
