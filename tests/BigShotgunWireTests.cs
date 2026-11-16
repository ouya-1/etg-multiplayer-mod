using System;
using System.Collections.Generic;
using EtgMultiplayer;

public static class BigShotgunWireTests
{
    private static int cases, failures;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static BigShotgunFrame Sample()
    {
        return new BigShotgunFrame {
            Slot = 2, Id = 7, Sequence = 9, Floor = 3,
            Enemy = new Guid("01234567-89ab-cdef-0123-456789abcdef"),
            SpriteId = 42, X = 1.25f, Y = -2.5f, Z = 3.75f,
            Rotation = 90f, ScaleX = .5f, ScaleY = .25f, ScaleZ = 1f,
            OffsetX = .125f, OffsetY = -.125f, OffsetZ = 0f,
            Height = 1.5f, Layer = 17
        };
    }

    private static void Case(string name, Action body)
    {
        cases++;
        try { body(); Console.WriteLine("PASS " + name); }
        catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
    }

    private static byte[] RoundTrip(BigShotgunFrame frame)
    {
        byte[] packet = BigShotgunWire.Build(frame, 255);
        Require(BigShotgunWire.Valid(packet, 255), "built packet rejected by actual wire validator");
        return packet;
    }

    public static int Main(string[] arguments)
    {
        Case("wire-roundtrip-preserves-all-fields", delegate {
            BigShotgunFrame frame = Sample();
            byte[] packet = RoundTrip(frame);
            BigShotgunFrame read = BigShotgunWire.ReadValidated(packet);
            Require(read != null, "actual wire reader returned null");
            Require(read.Slot == frame.Slot && read.Id == frame.Id && read.Sequence == frame.Sequence
                && read.Floor == frame.Floor && read.Enemy == frame.Enemy && read.SpriteId == frame.SpriteId
                && read.X == frame.X && read.Y == frame.Y && read.Z == frame.Z
                && read.Rotation == frame.Rotation && read.ScaleX == frame.ScaleX
                && read.ScaleY == frame.ScaleY && read.ScaleZ == frame.ScaleZ
                && read.OffsetX == frame.OffsetX && read.OffsetY == frame.OffsetY
                && read.OffsetZ == frame.OffsetZ && read.Height == frame.Height
                && read.Layer == frame.Layer && !read.End,
                "actual wire roundtrip changed a field");
        });
        Case("wire-end-flag-roundtrip", delegate {
            BigShotgunFrame frame = Sample(); frame.End = true; frame.Enemy = Guid.NewGuid();
            BigShotgunFrame read = BigShotgunWire.ReadValidated(RoundTrip(frame));
            Require(read != null && read.End, "end flag did not roundtrip");
        });
        Case("wire-rejects-empty-guid", delegate {
            BigShotgunFrame frame = Sample(); frame.Enemy = Guid.Empty;
            Require(!BigShotgunWire.Valid(BigShotgunWire.Build(frame, 255), 255),
                "actual wire validator accepted empty enemy guid");
            byte[] packet = BigShotgunWire.Build(Sample(), 255);
            Array.Clear(packet, 20, 16);
            Require(BigShotgunWire.ReadValidated(packet) == null, "actual wire reader accepted empty enemy guid");
        });
        Case("wire-rejects-nonfinite-pose", delegate {
            foreach (int offset in new[] { 40, 44, 48, 52, 56, 60, 64, 68, 72, 76, 80 })
            {
                byte[] packet = BigShotgunWire.Build(Sample(), 255);
                BitConverter.GetBytes(float.NaN).CopyTo(packet, offset);
                Require(!BigShotgunWire.Valid(packet, 255), "actual wire validator accepted NaN at " + offset);
            }
        });
        Case("wire-rejects-invalid-slot-sequence-layer", delegate {
            foreach (int offset in new[] { 5, 6, 8, 12, 36, 84 })
            {
                byte[] packet = BigShotgunWire.Build(Sample(), 255);
                if (offset == 5) packet[offset] = 4;
                else if (offset == 6) packet[offset] = 2;
                else if (offset == 8) BitConverter.GetBytes(0u).CopyTo(packet, offset);
                else if (offset == 12) BitConverter.GetBytes(0u).CopyTo(packet, offset);
                else if (offset == 36) BitConverter.GetBytes(-1).CopyTo(packet, offset);
                else packet[offset] = 32;
                Require(!BigShotgunWire.Valid(packet, 255), "actual wire validator accepted invalid field at " + offset);
            }
        });
        Case("wire-rejects-wrong-length-or-revision", delegate {
            byte[] packet = BigShotgunWire.Build(Sample(), 255);
            Require(!BigShotgunWire.Valid(null, 255), "actual wire validator accepted null");
            Require(!BigShotgunWire.Valid(new byte[BigShotgunWire.Size - 1], 255), "actual wire validator accepted short packet");
            Require(!BigShotgunWire.Valid(packet, 254), "actual wire validator accepted wrong revision");
        });
        Console.WriteLine("BIG_SHOTGUN_WIRE cases=" + cases + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
