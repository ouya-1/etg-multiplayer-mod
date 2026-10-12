using System;
using System.IO;
using System.Reflection;
using System.Text;
using EtgMultiplayer;

internal static class ProjectileReflectionObservationTests
{
    private static int checks, failures;
    private static readonly Guid Session = new Guid("11223344-5566-7788-99aa-bbccddeeff01");
    private static readonly Guid Branch = new Guid("22334455-6677-8899-aabb-ccddeeff0012");
    private static readonly Guid Authority = new Guid("33445566-7788-99aa-bbcc-ddeeff001223");
    private static readonly Guid Incarnation = new Guid("44556677-8899-aabb-ccdd-eeff00122334");
    private static readonly string[] FloatFields = { "X", "Y", "Z", "DirectionX", "DirectionY",
        "VelocityX", "VelocityY", "LastVelocityX", "LastVelocityY", "Speed", "Damage", "Angle",
        "AdditionalScale", "ScaleX", "ScaleY", "ScaleZ" };
    private static readonly string[] InvocationFloats = { "MinimumSpeed", "Scale", "Damage", "Spread" };
    private static ProjectileReflectionLease Lease
    {
        get { return new ProjectileReflectionLease(Session, Branch, Authority, 0x1234, 0x23456789, 0x123456789abcdef0UL); }
    }
    private static ProjectileReflectionActor Player
    {
        get { return new ProjectileReflectionActor(ProjectileReflectionActorKind.Player, 0,
            new ProjectileReflectionParticipant(3, Incarnation, 0x12345678)); }
    }
    private static ProjectileReflectionActor Enemy
    {
        get { return new ProjectileReflectionActor(ProjectileReflectionActorKind.Enemy, 0,
            new ProjectileReflectionParticipant()); }
    }
    private static ProjectileReflectionObservation Observation()
    {
        ProjectileReflectionObservation frame = new ProjectileReflectionObservation {
            Owner = Player, Shooter = Enemy, DamageTypes = unchecked((int)0x80000001), SpriteId = -1,
            PlayerCollision = false, EnemyCollision = true, ProjectileCollision = true, Black = true
        };
        for (int i = 0; i < FloatFields.Length; i++)
            typeof(ProjectileReflectionObservation).GetField(FloatFields[i]).SetValue(frame, (i + 1) * -1.25f);
        return frame;
    }
    private static ProjectileReflectionInvocation Invocation()
    {
        return new ProjectileReflectionInvocation {
            NewOwner = Player, Retarget = true, MinimumSpeed = 10f, Scale = 1.5f, Damage = 2f, Spread = -3f
        };
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    private static void Check(string name, Action test)
    {
        checks++;
        try { test(); Console.WriteLine("PASS " + name); }
        catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + ": " + error.Message); }
    }
    private static void SameFields(object expected, object actual)
    {
        foreach (FieldInfo field in expected.GetType().GetFields())
            Require(field.GetValue(expected).Equals(field.GetValue(actual)), "Changed field " + field.Name);
    }
    private static void RejectObservation(byte[] data, ProjectileReflectionLease expected)
    {
        ProjectileReflectionObservation frame = Observation();
        Require(!ProjectileReflectionObservationCodec.TryReadObservation(data, expected, out frame) && frame == null,
            "Invalid observation was accepted or left an output object.");
    }
    private static void RejectInvocation(byte[] data, ProjectileReflectionLease expected)
    {
        ProjectileReflectionInvocation invocation = Invocation();
        Require(!ProjectileReflectionObservationCodec.TryReadInvocation(data, expected, out invocation) && invocation == null,
            "Invalid invocation was accepted or left an output object.");
    }
    private static void PutActor(byte[] data, int offset, ProjectileReflectionActor actor)
    {
        using (BinaryWriter writer = new BinaryWriter(new MemoryStream(data, true)))
        {
            writer.BaseStream.Position = offset;
            writer.Write((byte)actor.Kind);
            writer.Write(actor.EnemyId);
            writer.Write(actor.Player.Slot);
            writer.Write(actor.Player.Incarnation.ToByteArray());
            writer.Write(actor.Player.ConnectionGeneration);
        }
    }
    private static byte[] ChangeFloat(byte[] data, int offset, float value)
    {
        byte[] changed = (byte[])data.Clone();
        Buffer.BlockCopy(BitConverter.GetBytes(value), 0, changed, offset, 4);
        return changed;
    }
    public static int Main()
    {
        Check("observation-roundtrip-all-fields", delegate {
            ProjectileReflectionObservation expected = Observation(), actual = null;
            byte[] data = ProjectileReflectionObservationCodec.EncodeObservation(Lease, expected);
            Require(data.Length == 190 && ProjectileReflectionObservationCodec.TryReadObservation(data, Lease, out actual),
                "Observation shape or decoding changed.");
            SameFields(expected, actual);
        });
        Check("invocation-roundtrip-all-fields", delegate {
            ProjectileReflectionInvocation expected = Invocation(), actual = null;
            byte[] data = ProjectileReflectionObservationCodec.EncodeInvocation(Lease, expected);
            Require(data.Length == 108 && ProjectileReflectionObservationCodec.TryReadInvocation(data, Lease, out actual),
                "Invocation shape or decoding changed.");
            SameFields(expected, actual);
        });
        Check("format-one-layout-is-explicit-little-endian", delegate {
            byte[] data = ProjectileReflectionObservationCodec.EncodeObservation(Lease, Observation());
            Require(data[0] == 1 && data[1] == 1 && data[2] == 14 && data[3] == 0
                && data[4] == 0x44 && data[5] == 0x33 && data[6] == 0x22 && data[7] == 0x11
                && data[52] == 0x34 && data[53] == 0x12 && data[54] == 0x89 && data[57] == 0x23
                && data[58] == 0xf0 && data[65] == 0x12 && data[66] == 1 && data[71] == 3
                && data[88] == 0x78 && data[91] == 0x12 && data[92] == 2
                && BitConverter.ToSingle(data, 118) == -1.25f && data[182] == 1 && data[185] == 0x80
                && BitConverter.ToInt32(data, 186) == -1, "Format-one offsets changed.");
        });
        Check("empty-branch-is-a-valid-bound-namespace", delegate {
            ProjectileReflectionLease lease = new ProjectileReflectionLease(Session, Guid.Empty, Authority, 1, 1, 1);
            ProjectileReflectionObservation frame;
            Require(ProjectileReflectionObservationCodec.TryReadObservation(
                ProjectileReflectionObservationCodec.EncodeObservation(lease, Observation()), lease, out frame),
                "Core-valid empty branch was rejected.");
        });
        Check("all-collision-flag-combinations-roundtrip", delegate {
            for (int flags = 0; flags < 16; flags++)
            {
                ProjectileReflectionObservation expected = Observation(), actual = null;
                expected.PlayerCollision = (flags & 1) != 0; expected.EnemyCollision = (flags & 2) != 0;
                expected.ProjectileCollision = (flags & 4) != 0; expected.Black = (flags & 8) != 0;
                byte[] data = ProjectileReflectionObservationCodec.EncodeObservation(Lease, expected);
                Require(data[2] == flags && ProjectileReflectionObservationCodec.TryReadObservation(data, Lease, out actual),
                    "Collision flags were rejected.");
                SameFields(expected, actual);
            }
        });
        Check("invocation-retarget-false-roundtrip", delegate {
            ProjectileReflectionInvocation expected = Invocation(), actual; expected.Retarget = false;
            Require(ProjectileReflectionObservationCodec.TryReadInvocation(
                ProjectileReflectionObservationCodec.EncodeInvocation(Lease, expected), Lease, out actual)
                && !actual.Retarget, "False retarget was changed.");
        });
        ProjectileReflectionActor[] validActors = { new ProjectileReflectionActor(), Enemy, Player,
            new ProjectileReflectionActor(ProjectileReflectionActorKind.Enemy, ushort.MaxValue, new ProjectileReflectionParticipant()),
            new ProjectileReflectionActor(ProjectileReflectionActorKind.Player, 0,
                new ProjectileReflectionParticipant(0, Incarnation, uint.MaxValue)) };
        for (int a = 0; a < validActors.Length; a++)
        {
            ProjectileReflectionActor actor = validActors[a];
            Check("actor-valid-" + a, delegate {
                ProjectileReflectionObservation expected = Observation(), actual;
                expected.Owner = expected.Shooter = actor;
                Require(actor.IsValid && actor.Equals((object)actor)
                    && ProjectileReflectionObservationCodec.TryReadObservation(
                        ProjectileReflectionObservationCodec.EncodeObservation(Lease, expected), Lease, out actual)
                    && actual.Owner.Equals(actor) && actual.Shooter.Equals(actor), "Valid actor failed roundtrip.");
            });
        }
        Check("enemy-zero-does-not-alias-none", delegate {
            ProjectileReflectionObservation a = Observation(), b = Observation();
            a.Owner = Enemy; b.Owner = new ProjectileReflectionActor();
            Require(!a.Owner.Equals(b.Owner) && ProjectileReflectionObservationCodec.Hash(
                ProjectileReflectionObservationCodec.EncodeObservation(Lease, a)) != ProjectileReflectionObservationCodec.Hash(
                    ProjectileReflectionObservationCodec.EncodeObservation(Lease, b)), "Enemy zero was treated as no actor.");
        });
        ProjectileReflectionActor[] invalidActors = {
            new ProjectileReflectionActor((ProjectileReflectionActorKind)3, 0, new ProjectileReflectionParticipant()),
            new ProjectileReflectionActor(ProjectileReflectionActorKind.None, 1, new ProjectileReflectionParticipant()),
            new ProjectileReflectionActor(ProjectileReflectionActorKind.None, 0, Player.Player),
            new ProjectileReflectionActor(ProjectileReflectionActorKind.Enemy, -1, new ProjectileReflectionParticipant()),
            new ProjectileReflectionActor(ProjectileReflectionActorKind.Enemy, 65536, new ProjectileReflectionParticipant()),
            new ProjectileReflectionActor(ProjectileReflectionActorKind.Enemy, 0, new ProjectileReflectionParticipant(1, Guid.Empty, 0)),
            new ProjectileReflectionActor(ProjectileReflectionActorKind.Enemy, 0, new ProjectileReflectionParticipant(0, Incarnation, 0)),
            new ProjectileReflectionActor(ProjectileReflectionActorKind.Enemy, 0, new ProjectileReflectionParticipant(0, Guid.Empty, 1)),
            new ProjectileReflectionActor(ProjectileReflectionActorKind.Player, 1, Player.Player),
            new ProjectileReflectionActor(ProjectileReflectionActorKind.Player, 0, new ProjectileReflectionParticipant(4, Incarnation, 1)),
            new ProjectileReflectionActor(ProjectileReflectionActorKind.Player, 0, new ProjectileReflectionParticipant(0, Guid.Empty, 1)),
            new ProjectileReflectionActor(ProjectileReflectionActorKind.Player, 0, new ProjectileReflectionParticipant(0, Incarnation, 0))
        };
        for (int a = 0; a < invalidActors.Length; a++)
        {
            ProjectileReflectionActor actor = invalidActors[a];
            Check("actor-invalid-" + a, delegate {
                Require(!actor.IsValid, "Noncanonical actor was valid.");
                for (int field = 0; field < 2; field++)
                {
                    ProjectileReflectionObservation frame = Observation();
                    if (field == 0) frame.Owner = actor; else frame.Shooter = actor;
                    Require(ProjectileReflectionObservationCodec.EncodeObservation(Lease, frame) == null, "Encoded invalid actor.");
                    byte[] data = ProjectileReflectionObservationCodec.EncodeObservation(Lease, Observation());
                    PutActor(data, 66 + 26 * field, actor); RejectObservation(data, Lease);
                }
                ProjectileReflectionInvocation invocation = Invocation(); invocation.NewOwner = actor;
                Require(ProjectileReflectionObservationCodec.EncodeInvocation(Lease, invocation) == null, "Encoded invalid new owner.");
                byte[] invocationData = ProjectileReflectionObservationCodec.EncodeInvocation(Lease, Invocation());
                PutActor(invocationData, 66, actor); RejectInvocation(invocationData, Lease);
            });
        }
        Check("invocation-requires-an-actual-new-owner", delegate {
            ProjectileReflectionInvocation invocation = Invocation(); invocation.NewOwner = new ProjectileReflectionActor();
            Require(ProjectileReflectionObservationCodec.EncodeInvocation(Lease, invocation) == null, "Encoded missing new owner.");
            byte[] data = ProjectileReflectionObservationCodec.EncodeInvocation(Lease, Invocation());
            PutActor(data, 66, new ProjectileReflectionActor()); RejectInvocation(data, Lease);
        });
        ProjectileReflectionLease[] otherLeases = {
            new ProjectileReflectionLease(Incarnation, Branch, Authority, Lease.Floor, Lease.ProjectileId, Lease.Version),
            new ProjectileReflectionLease(Session, Incarnation, Authority, Lease.Floor, Lease.ProjectileId, Lease.Version),
            new ProjectileReflectionLease(Session, Branch, Incarnation, Lease.Floor, Lease.ProjectileId, Lease.Version),
            new ProjectileReflectionLease(Session, Branch, Authority, 2, Lease.ProjectileId, Lease.Version),
            new ProjectileReflectionLease(Session, Branch, Authority, Lease.Floor, 2, Lease.Version),
            new ProjectileReflectionLease(Session, Branch, Authority, Lease.Floor, Lease.ProjectileId, Lease.Version + 1)
        };
        for (int i = 0; i < otherLeases.Length; i++)
        {
            ProjectileReflectionLease other = otherLeases[i];
            Check("lease-binding-" + i, delegate {
                RejectObservation(ProjectileReflectionObservationCodec.EncodeObservation(Lease, Observation()), other);
                RejectInvocation(ProjectileReflectionObservationCodec.EncodeInvocation(Lease, Invocation()), other);
            });
        }
        Check("invalid-lease-and-null-payload-fail-closed", delegate {
            ProjectileReflectionLease invalid = new ProjectileReflectionLease();
            Require(ProjectileReflectionObservationCodec.EncodeObservation(invalid, Observation()) == null
                && ProjectileReflectionObservationCodec.EncodeInvocation(invalid, Invocation()) == null
                && ProjectileReflectionObservationCodec.EncodeObservation(Lease, null) == null
                && ProjectileReflectionObservationCodec.EncodeInvocation(Lease, null) == null, "Invalid encode succeeded.");
            RejectObservation(null, Lease); RejectInvocation(null, Lease);
            RejectObservation(ProjectileReflectionObservationCodec.EncodeObservation(Lease, Observation()), invalid);
            RejectInvocation(ProjectileReflectionObservationCodec.EncodeInvocation(Lease, Invocation()), invalid);
        });
        Check("all-truncations-and-trailing-data-fail-closed", delegate {
            byte[] observation = ProjectileReflectionObservationCodec.EncodeObservation(Lease, Observation());
            byte[] invocation = ProjectileReflectionObservationCodec.EncodeInvocation(Lease, Invocation());
            for (int length = 0; length < observation.Length; length++)
            {
                byte[] shorter = new byte[length]; Buffer.BlockCopy(observation, 0, shorter, 0, length);
                RejectObservation(shorter, Lease);
            }
            for (int length = 0; length < invocation.Length; length++)
            {
                byte[] shorter = new byte[length]; Buffer.BlockCopy(invocation, 0, shorter, 0, length);
                RejectInvocation(shorter, Lease);
            }
            byte[] longer = new byte[191]; Buffer.BlockCopy(observation, 0, longer, 0, observation.Length);
            RejectObservation(longer, Lease);
            longer = new byte[109]; Buffer.BlockCopy(invocation, 0, longer, 0, invocation.Length);
            RejectInvocation(longer, Lease);
        });
        for (int i = 0; i < 4; i++)
        {
            int offset = i;
            Check("header-rejects-invalid-byte-" + offset, delegate {
                byte[] observation = ProjectileReflectionObservationCodec.EncodeObservation(Lease, Observation());
                byte[] invocation = ProjectileReflectionObservationCodec.EncodeInvocation(Lease, Invocation());
                observation[offset] = offset == 2 ? (byte)16 : (byte)127;
                invocation[offset] = offset == 2 ? (byte)2 : (byte)127;
                RejectObservation(observation, Lease); RejectInvocation(invocation, Lease);
            });
        }
        for (int i = 0; i < FloatFields.Length; i++)
        {
            int index = i;
            Check("observation-finite-" + FloatFields[index], delegate {
                foreach (float value in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    ProjectileReflectionObservation frame = Observation();
                    typeof(ProjectileReflectionObservation).GetField(FloatFields[index]).SetValue(frame, value);
                    Require(ProjectileReflectionObservationCodec.EncodeObservation(Lease, frame) == null, "Encoded non-finite observation.");
                    RejectObservation(ChangeFloat(ProjectileReflectionObservationCodec.EncodeObservation(Lease, Observation()),
                        118 + 4 * index, value), Lease);
                }
            });
        }
        for (int i = 0; i < InvocationFloats.Length; i++)
        {
            int index = i;
            Check("invocation-finite-" + InvocationFloats[index], delegate {
                foreach (float value in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    ProjectileReflectionInvocation invocation = Invocation();
                    typeof(ProjectileReflectionInvocation).GetField(InvocationFloats[index]).SetValue(invocation, value);
                    Require(ProjectileReflectionObservationCodec.EncodeInvocation(Lease, invocation) == null, "Encoded non-finite argument.");
                    RejectInvocation(ChangeFloat(ProjectileReflectionObservationCodec.EncodeInvocation(Lease, Invocation()),
                        92 + 4 * index, value), Lease);
                }
            });
        }
        Check("invalid-sprite-is-not-a-missing-sprite", delegate {
            ProjectileReflectionObservation frame = Observation(); frame.SpriteId = -2;
            Require(ProjectileReflectionObservationCodec.EncodeObservation(Lease, frame) == null, "Encoded invalid sprite.");
            byte[] data = ProjectileReflectionObservationCodec.EncodeObservation(Lease, Observation());
            Buffer.BlockCopy(BitConverter.GetBytes(-2), 0, data, 186, 4); RejectObservation(data, Lease);
        });
        Check("signed-zero-and-finite-extremes-are-not-normalized", delegate {
            byte[] data = ProjectileReflectionObservationCodec.EncodeObservation(Lease, Observation());
            data = ChangeFloat(data, 118, BitConverter.ToSingle(new byte[] { 0, 0, 0, 128 }, 0));
            data = ChangeFloat(data, 122, float.MaxValue); data = ChangeFloat(data, 126, float.MinValue);
            ProjectileReflectionObservation frame;
            Require(ProjectileReflectionObservationCodec.TryReadObservation(data, Lease, out frame), "Finite extremes rejected.");
            byte[] encoded = ProjectileReflectionObservationCodec.EncodeObservation(Lease, frame);
            for (int i = 0; i < data.Length; i++) Require(data[i] == encoded[i], "Finite bits changed at " + i);
        });
        Check("fingerprint-is-fnv1a-and-binds-every-encoded-byte", delegate {
            Require(ProjectileReflectionObservationCodec.Hash(null) == 0
                && ProjectileReflectionObservationCodec.Hash(new byte[0]) == 0
                && ProjectileReflectionObservationCodec.Hash(Encoding.ASCII.GetBytes("hello")) == 0x4f9f2cab,
                "Fingerprint contract changed.");
            byte[] data = ProjectileReflectionObservationCodec.EncodeObservation(Lease, Observation());
            uint hash = ProjectileReflectionObservationCodec.Hash(data);
            for (int i = 0; i < data.Length; i++)
            {
                byte[] changed = (byte[])data.Clone(); changed[i] ^= 1;
                Require(ProjectileReflectionObservationCodec.Hash(changed) != hash, "Byte did not affect fingerprint: " + i);
            }
        });
        Console.WriteLine("REFLECTION_OBSERVATION_CHECKS=" + checks + " FAIL=" + failures + " UNITY=0 NETWORK=0");
        return failures == 0 ? 0 : 1;
    }
}
