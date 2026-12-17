using Dungeonator;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ClientRoomEntryDoorStateCore
        {
            private RoomHandler pendingClientRoomEntry;
            private NetworkRoom lastClientDoorState;

            // Consumers only need these facts, not a writable reference to the accepted snapshot.
            internal struct Baseline
            {
                internal readonly bool OnEntry, WasSealed;
                internal readonly int Releases, Enemies;

                internal Baseline(bool onEntry, NetworkRoom previous)
                {
                    OnEntry = onEntry;
                    WasSealed = previous != null && (previous.flags & 1) != 0;
                    Releases = previous == null ? 0 : previous.remoteDoorRevision >> 1;
                    Enemies = previous == null ? 0 : previous.enemies;
                }
            }

            internal void BeginEntry(RoomHandler room)
            {
                pendingClientRoomEntry = room;
                lastClientDoorState = null;
            }

            internal void RememberEntryBaseline(NetworkRoom state)
            {
                lastClientDoorState = state;
            }

            internal bool TryGetBaseline(RoomHandler room, NetworkRoom state, out Baseline baseline)
            {
                bool onEntry = pendingClientRoomEntry == room;
                if (!onEntry && state == lastClientDoorState)
                {
                    baseline = new Baseline();
                    return false;
                }
                // Revival can change CurrentRoom without OnEntered. Only compare edges at the same origin.
                NetworkRoom previous = lastClientDoorState;
                if (previous != null && (previous.origin.x != state.origin.x || previous.origin.y != state.origin.y))
                    previous = null;
                baseline = new Baseline(onEntry, previous);
                return true;
            }

            internal void AcceptDoorState(NetworkRoom state)
            {
                pendingClientRoomEntry = null;
                lastClientDoorState = state;
            }

            internal void Reset()
            {
                pendingClientRoomEntry = null;
                lastClientDoorState = null;
            }
        }
    }
}
