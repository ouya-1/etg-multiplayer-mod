using System;

namespace EtgMultiplayer
{
    // An observation of a completed lease, never an execution grant.
    public sealed class ProjectileReflectionReplicaState
    {
        public readonly ProjectileReflectionLease Lease;
        public readonly ProjectileReflectionParticipant Holder;
        public readonly uint WorldSequence, StateHash;
        private readonly byte[] stateBytes;
        public byte[] StateBytes { get { return (byte[])stateBytes.Clone(); } }

        private ProjectileReflectionReplicaState(ProjectileReflectionLease lease,
            ProjectileReflectionParticipant holder, uint worldSequence, byte[] bytes)
        {
            Lease = lease;
            Holder = holder;
            WorldSequence = worldSequence;
            stateBytes = (byte[])bytes.Clone();
            StateHash = ProjectileReflectionObservationCodec.Hash(stateBytes);
        }

        public static ProjectileReflectionReplicaState Create(ProjectileReflectionLease lease,
            ProjectileReflectionParticipant holder, uint worldSequence, byte[] bytes)
        {
            ProjectileReflectionObservation observation;
            ProjectileReflectionAgunimState agunim;
            if (!lease.IsValid || !holder.IsValid
                || !ProjectileReflectionStateCodec.TryRead(bytes, lease, out observation, out agunim)) return null;
            return new ProjectileReflectionReplicaState(lease, holder, worldSequence, bytes);
        }

        public bool TryRead(out ProjectileReflectionObservation observation,
            out ProjectileReflectionAgunimState agunim)
        {
            return ProjectileReflectionStateCodec.TryRead(stateBytes, Lease, out observation, out agunim);
        }

        public bool Same(ProjectileReflectionReplicaState other)
        {
            if (other == null || !Lease.Equals(other.Lease) || !Holder.Equals(other.Holder)
                || WorldSequence != other.WorldSequence || StateHash != other.StateHash
                || stateBytes.Length != other.stateBytes.Length) return false;
            for (int i = 0; i < stateBytes.Length; i++)
                if (stateBytes[i] != other.stateBytes[i]) return false;
            return true;
        }
    }
}
