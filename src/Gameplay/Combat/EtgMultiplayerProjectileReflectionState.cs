using System;
using System.IO;

namespace EtgMultiplayer
{
    // These two scalars supplement the observation, not the whole component graph.
    public sealed class ProjectileReflectionAgunimState
    {
        public readonly int PlayerReflects;
        public readonly float AnimationTimeScale;
        public readonly uint ConfigurationHash;

        public ProjectileReflectionAgunimState(int playerReflects, float animationTimeScale,
            uint configurationHash)
        {
            PlayerReflects = playerReflects;
            AnimationTimeScale = animationTimeScale;
            ConfigurationHash = configurationHash;
        }

        public bool IsValid
        {
            get
            {
                return PlayerReflects >= 0 && !float.IsNaN(AnimationTimeScale)
                    && !float.IsInfinity(AnimationTimeScale) && ConfigurationHash != 0u;
            }
        }
    }

    public static class ProjectileReflectionStateCodec
    {
        public const byte Format = 1;
        public const int AgunimSize = 4 + ProjectileReflectionObservationCodec.ObservationSize + 12;
        private const byte StateKind = 3, AgunimFlag = 1;

        public static byte[] Encode(ProjectileReflectionLease lease,
            ProjectileReflectionObservation observation, ProjectileReflectionAgunimState agunim)
        {
            byte[] common = ProjectileReflectionObservationCodec.EncodeObservation(lease, observation);
            if (common == null || (agunim != null && !agunim.IsValid)) return null;
            if (agunim == null) return common;
            using (MemoryStream stream = new MemoryStream(AgunimSize))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(Format);
                writer.Write(StateKind);
                writer.Write(AgunimFlag);
                writer.Write((byte)0);
                writer.Write(common);
                writer.Write(agunim.PlayerReflects);
                writer.Write(agunim.AnimationTimeScale);
                writer.Write(agunim.ConfigurationHash);
                return stream.ToArray();
            }
        }

        public static bool TryRead(byte[] data, ProjectileReflectionLease expectedLease,
            out ProjectileReflectionObservation observation, out ProjectileReflectionAgunimState agunim)
        {
            observation = null;
            agunim = null;
            if (data == null) return false;
            if (data.Length == ProjectileReflectionObservationCodec.ObservationSize)
                return ProjectileReflectionObservationCodec.TryReadObservation(data, expectedLease,
                    out observation);
            if (data.Length != AgunimSize || data[0] != Format || data[1] != StateKind
                || data[2] != AgunimFlag || data[3] != 0) return false;
            using (BinaryReader reader = new BinaryReader(new MemoryStream(data, false)))
            {
                reader.BaseStream.Position = 4;
                ProjectileReflectionObservation common;
                if (!ProjectileReflectionObservationCodec.TryReadObservation(
                    reader.ReadBytes(ProjectileReflectionObservationCodec.ObservationSize),
                    expectedLease, out common)) return false;
                ProjectileReflectionAgunimState candidate = new ProjectileReflectionAgunimState(
                    reader.ReadInt32(), reader.ReadSingle(), reader.ReadUInt32());
                if (!candidate.IsValid) return false;
                observation = common;
                agunim = candidate;
                return true;
            }
        }
    }
}
