namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // This lease is distinct from each replay's consumed-episode marker.
        private sealed class MeduziIntroCore
        {
            private bool started;
            private AIActor actor;
            private int id;

            internal bool Started { get { return started; } }
            internal AIActor Actor { get { return actor; } }

            internal bool Matches(int candidate)
            {
                return started && id == candidate;
            }

            internal void Begin(AIActor owner, int ownerId)
            {
                actor = owner;
                id = ownerId;
                started = true;
            }

            // Detach before touching Unity: Stop can synchronously re-enter teardown.
            internal bool TryTake(out AIActor owner, out int ownerId)
            {
                owner = actor;
                ownerId = id;
                if (!started) return false;
                actor = null;
                id = -1;
                started = false;
                return true;
            }
        }
    }
}
