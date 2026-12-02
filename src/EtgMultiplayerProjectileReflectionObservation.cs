using System;
using System.IO;

namespace EtgMultiplayer
{
    public enum ProjectileReflectionActorKind : byte
    {
        None,
        Player,
        Enemy
    }

    public struct ProjectileReflectionActor : IEquatable<ProjectileReflectionActor>
    {
        public readonly ProjectileReflectionActorKind Kind;
        public readonly int EnemyId;
        public readonly ProjectileReflectionParticipant Player;

        public ProjectileReflectionActor(ProjectileReflectionActorKind kind, int enemyId,
            ProjectileReflectionParticipant player)
        {
            Kind = kind;
            EnemyId = enemyId;
            Player = player;
        }

        public bool IsValid
        {
            get
            {
                bool noPlayer = Player.Slot == 0 && Player.Incarnation == Guid.Empty
                    && Player.ConnectionGeneration == 0u;
                if (Kind == ProjectileReflectionActorKind.None) return EnemyId == 0 && noPlayer;
                if (Kind == ProjectileReflectionActorKind.Player) return EnemyId == 0 && Player.IsValid;
                return Kind == ProjectileReflectionActorKind.Enemy
                    && EnemyId >= 0 && EnemyId <= ushort.MaxValue && noPlayer;
            }
        }

        public bool Equals(ProjectileReflectionActor other)
        {
            return Kind == other.Kind && EnemyId == other.EnemyId && Player.Equals(other.Player);
        }

        public override bool Equals(object obj)
        {
            return obj is ProjectileReflectionActor && Equals((ProjectileReflectionActor)obj);
        }

        public override int GetHashCode()
        {
            return ((int)Kind * 397 ^ EnemyId) * 397 ^ Player.GetHashCode();
        }
    }

    public sealed class ProjectileReflectionInvocation
    {
        public ProjectileReflectionActor NewOwner;
        public bool Retarget;
        public float MinimumSpeed, Scale, Damage, Spread;
    }

    // Common reflection observations, not a restorable Unity component graph.
    // Native callbacks, collision masks and component-specific state need their own transfer path.
    public sealed class ProjectileReflectionObservation
    {
        public ProjectileReflectionActor Owner, Shooter;
        public float X, Y, Z, DirectionX, DirectionY, VelocityX, VelocityY, LastVelocityX, LastVelocityY;
        public float Speed, Damage, Angle, AdditionalScale, ScaleX, ScaleY, ScaleZ;
        public int DamageTypes, SpriteId;
        public bool PlayerCollision, EnemyCollision, ProjectileCollision, Black;
    }

    public static class ProjectileReflectionObservationCodec
    {
        public const byte Format = 1;
        public const int ObservationSize = 190;
        public const int InvocationSize = 108;
        private const byte ObservationKind = 1, InvocationKind = 2;

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static float[] Values(ProjectileReflectionObservation frame)
        {
            return new float[] { frame.X, frame.Y, frame.Z, frame.DirectionX, frame.DirectionY,
                frame.VelocityX, frame.VelocityY, frame.LastVelocityX, frame.LastVelocityY,
                frame.Speed, frame.Damage, frame.Angle, frame.AdditionalScale,
                frame.ScaleX, frame.ScaleY, frame.ScaleZ };
        }

        private static bool Valid(ProjectileReflectionObservation frame)
        {
            if (frame == null || !frame.Owner.IsValid || !frame.Shooter.IsValid || frame.SpriteId < -1)
                return false;
            foreach (float value in Values(frame)) if (!Finite(value)) return false;
            return true;
        }

        private static bool Valid(ProjectileReflectionInvocation invocation)
        {
            return invocation != null && invocation.NewOwner.IsValid
                && invocation.NewOwner.Kind != ProjectileReflectionActorKind.None
                && Finite(invocation.MinimumSpeed) && Finite(invocation.Scale)
                && Finite(invocation.Damage) && Finite(invocation.Spread);
        }

        private static void WriteLease(BinaryWriter writer, ProjectileReflectionLease lease)
        {
            writer.Write(lease.WireSession.ToByteArray());
            writer.Write(lease.Branch.ToByteArray());
            writer.Write(lease.AuthorityIncarnation.ToByteArray());
            writer.Write(lease.Floor);
            writer.Write(lease.ProjectileId);
            writer.Write(lease.Version);
        }

        private static ProjectileReflectionLease ReadLease(BinaryReader reader)
        {
            return new ProjectileReflectionLease(new Guid(reader.ReadBytes(16)),
                new Guid(reader.ReadBytes(16)), new Guid(reader.ReadBytes(16)),
                reader.ReadUInt16(), reader.ReadUInt32(), reader.ReadUInt64());
        }

        private static void WriteActor(BinaryWriter writer, ProjectileReflectionActor actor)
        {
            writer.Write((byte)actor.Kind);
            writer.Write(actor.EnemyId);
            writer.Write(actor.Player.Slot);
            writer.Write(actor.Player.Incarnation.ToByteArray());
            writer.Write(actor.Player.ConnectionGeneration);
        }

        private static ProjectileReflectionActor ReadActor(BinaryReader reader)
        {
            ProjectileReflectionActorKind kind = (ProjectileReflectionActorKind)reader.ReadByte();
            int enemy = reader.ReadInt32();
            return new ProjectileReflectionActor(kind, enemy,
                new ProjectileReflectionParticipant(reader.ReadByte(), new Guid(reader.ReadBytes(16)),
                    reader.ReadUInt32()));
        }

        public static byte[] EncodeObservation(ProjectileReflectionLease lease,
            ProjectileReflectionObservation frame)
        {
            if (!lease.IsValid || !Valid(frame)) return null;
            using (MemoryStream stream = new MemoryStream(ObservationSize))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(Format);
                writer.Write(ObservationKind);
                writer.Write((byte)((frame.PlayerCollision ? 1 : 0) | (frame.EnemyCollision ? 2 : 0)
                    | (frame.ProjectileCollision ? 4 : 0) | (frame.Black ? 8 : 0)));
                writer.Write((byte)0);
                WriteLease(writer, lease);
                WriteActor(writer, frame.Owner);
                WriteActor(writer, frame.Shooter);
                foreach (float value in Values(frame)) writer.Write(value);
                writer.Write(frame.DamageTypes);
                writer.Write(frame.SpriteId);
                return stream.ToArray();
            }
        }

        public static bool TryReadObservation(byte[] data, ProjectileReflectionLease expectedLease,
            out ProjectileReflectionObservation frame)
        {
            frame = null;
            if (!expectedLease.IsValid || data == null || data.Length != ObservationSize
                || data[0] != Format || data[1] != ObservationKind || (data[2] & ~15) != 0 || data[3] != 0)
                return false;
            using (BinaryReader reader = new BinaryReader(new MemoryStream(data, false)))
            {
                reader.BaseStream.Position = 4;
                if (!ReadLease(reader).Equals(expectedLease)) return false;
                ProjectileReflectionObservation candidate = new ProjectileReflectionObservation {
                    Owner = ReadActor(reader), Shooter = ReadActor(reader),
                    X = reader.ReadSingle(), Y = reader.ReadSingle(), Z = reader.ReadSingle(),
                    DirectionX = reader.ReadSingle(), DirectionY = reader.ReadSingle(),
                    VelocityX = reader.ReadSingle(), VelocityY = reader.ReadSingle(),
                    LastVelocityX = reader.ReadSingle(), LastVelocityY = reader.ReadSingle(),
                    Speed = reader.ReadSingle(), Damage = reader.ReadSingle(), Angle = reader.ReadSingle(),
                    AdditionalScale = reader.ReadSingle(), ScaleX = reader.ReadSingle(),
                    ScaleY = reader.ReadSingle(), ScaleZ = reader.ReadSingle(),
                    DamageTypes = reader.ReadInt32(), SpriteId = reader.ReadInt32(),
                    PlayerCollision = (data[2] & 1) != 0, EnemyCollision = (data[2] & 2) != 0,
                    ProjectileCollision = (data[2] & 4) != 0, Black = (data[2] & 8) != 0
                };
                if (!Valid(candidate)) return false;
                frame = candidate;
                return true;
            }
        }

        public static byte[] EncodeInvocation(ProjectileReflectionLease lease,
            ProjectileReflectionInvocation invocation)
        {
            if (!lease.IsValid || !Valid(invocation)) return null;
            using (MemoryStream stream = new MemoryStream(InvocationSize))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(Format);
                writer.Write(InvocationKind);
                writer.Write((byte)(invocation.Retarget ? 1 : 0));
                writer.Write((byte)0);
                WriteLease(writer, lease);
                WriteActor(writer, invocation.NewOwner);
                writer.Write(invocation.MinimumSpeed);
                writer.Write(invocation.Scale);
                writer.Write(invocation.Damage);
                writer.Write(invocation.Spread);
                return stream.ToArray();
            }
        }

        public static bool TryReadInvocation(byte[] data, ProjectileReflectionLease expectedLease,
            out ProjectileReflectionInvocation invocation)
        {
            invocation = null;
            if (!expectedLease.IsValid || data == null || data.Length != InvocationSize
                || data[0] != Format || data[1] != InvocationKind || (data[2] & ~1) != 0 || data[3] != 0)
                return false;
            using (BinaryReader reader = new BinaryReader(new MemoryStream(data, false)))
            {
                reader.BaseStream.Position = 4;
                if (!ReadLease(reader).Equals(expectedLease)) return false;
                ProjectileReflectionInvocation candidate = new ProjectileReflectionInvocation {
                    NewOwner = ReadActor(reader), Retarget = data[2] != 0,
                    MinimumSpeed = reader.ReadSingle(), Scale = reader.ReadSingle(),
                    Damage = reader.ReadSingle(), Spread = reader.ReadSingle()
                };
                if (!Valid(candidate)) return false;
                invocation = candidate;
                return true;
            }
        }

        // A transaction fingerprint, not authentication. Decode and bind the sender before use.
        public static uint Hash(byte[] encoded)
        {
            return encoded == null ? 0u : Hash(encoded, 0, encoded.Length);
        }

        internal static uint Hash(byte[] encoded, int offset, int length)
        {
            if (length == 0) return 0u;
            uint hash = 2166136261u;
            for (int index = offset; index < offset + length; index++)
                hash = unchecked((hash ^ encoded[index]) * 16777619u);
            return hash == 0u ? 1u : hash;
        }
    }
}
