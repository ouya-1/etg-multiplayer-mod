using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerMirrorShatterCore
    {
        private readonly HashSet<MirrorController> mirrorShatters = new HashSet<MirrorController>();
        private readonly HashSet<MirrorController> remoteClientMirrorShatters = new HashSet<MirrorController>();
        private readonly HashSet<MirrorController> localClientMirrorCursePending = new HashSet<MirrorController>();

        internal void RegisterClientRequest(MirrorController mirror)
        {
            localClientMirrorCursePending.Add(mirror);
        }

        internal void MarkRemoteInteraction(MirrorController mirror)
        {
            remoteClientMirrorShatters.Add(mirror);
        }

        internal void RollbackRemoteInteraction(MirrorController mirror)
        {
            remoteClientMirrorShatters.Remove(mirror);
        }

        // A factory can still claim a remote interaction after Break ran first.
        internal void RegisterFactory(MirrorController mirror)
        {
            mirrorShatters.Add(mirror);
        }

        internal bool TryConsumeRemoteInteraction(MirrorController mirror)
        {
            return remoteClientMirrorShatters.Remove(mirror);
        }

        internal bool TryRegisterBreak(MirrorController mirror)
        {
            return mirrorShatters.Add(mirror);
        }

        internal bool TryConsumeClientCurse(MirrorController mirror)
        {
            return localClientMirrorCursePending.Remove(mirror);
        }

        internal void Reset()
        {
            mirrorShatters.Clear();
            remoteClientMirrorShatters.Clear();
            localClientMirrorCursePending.Clear();
        }
    }
}
