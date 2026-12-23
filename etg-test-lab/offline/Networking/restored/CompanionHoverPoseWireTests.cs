using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using EtgMultiplayer;

internal static class CompanionHoverPoseWireTests
{
    private static int checks, failures;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
    }

    private static void Field(byte[] data, int offset, int expected, string name)
    {
        Check(data[offset] == (expected & 255) && data[offset + 1] == ((expected >> 8) & 255), name);
    }

    // Only inputs and expected field values live here; all encoding/decoding uses the full product source.
    private static void Pose(string name, int gun, int sprite, float aim, float x, float y,
        byte creatorIndex, byte creatorKind, int expectedGun, int expectedSprite, int expectedAim,
        int expectedX, int expectedY)
    {
        byte[] data = new byte[14];
        data[12] = 0xA5; data[13] = 0x5A;
        CompanionsWire.WriteHoverPose(data, gun, sprite, aim, x, y, creatorIndex, creatorKind);
        Field(data, 0, expectedGun, name + "-gun-le");
        Field(data, 2, expectedSprite, name + "-sprite-le");
        Field(data, 4, expectedAim, name + "-aim-le");
        Field(data, 6, expectedX, name + "-signed-x-le");
        Field(data, 8, expectedY, name + "-signed-y-le");
        Check(data[10] == creatorIndex && data[11] == creatorKind, name + "-creator");
        Check(data[12] == 0xA5 && data[13] == 0x5A, name + "-tail-untouched");
        int readGun, readSprite;
        float readAim, readX, readY;
        byte readIndex, readKind;
        bool accepted = CompanionsWire.HoverPose(data, 0, 12, out readGun, out readSprite,
            out readAim, out readX, out readY, out readIndex, out readKind);
#if LEGACY_ZERO_HOVER_SENTINEL
        Check(accepted == (expectedGun != 0 && creatorKind <= 1), name + "-decode-validity");
#else
        Check(accepted == (expectedGun != ushort.MaxValue && creatorKind <= 1), name + "-decode-validity");
#endif
        Check(readGun == expectedGun && readSprite == expectedSprite
            && readAim == expectedAim / CompanionsWire.HoverAimScale
            && readX == expectedX / CompanionsWire.HoverRelScale
            && readY == expectedY / CompanionsWire.HoverRelScale
            && readIndex == creatorIndex && readKind == creatorKind, name + "-decode-fields");
    }

    private static bool Read(byte[] data, int offset, int length)
    {
        int gun, sprite;
        float aim, x, y;
        byte index, kind;
        return CompanionsWire.HoverPose(data, offset, length, out gun, out sprite,
            out aim, out x, out y, out index, out kind);
    }

    private static void Functional()
    {
        Check(BitConverter.IsLittleEndian, "fixture-little-endian-host");
        Check(CompanionsWire.HoverPoseLength == 12 && CompanionsWire.HoverGunIdOffset == 0
            && CompanionsWire.HoverSpriteIdOffset == 2 && CompanionsWire.HoverAimOffset == 4
            && CompanionsWire.HoverRelXOffset == 6 && CompanionsWire.HoverRelYOffset == 8
            && CompanionsWire.HoverCreatorIndexOffset == 10 && CompanionsWire.HoverCreatorKindOffset == 11,
            "pose-layout");
        Pose("mixed-bytes", 0x1234, 0xABCD, 90f, -2.25f, 1.5f, 255, 1,
            0x1234, 0xABCD, 16384, -576, 384);
#if LEGACY_ZERO_HOVER_SENTINEL
        Pose("zero", 1, 0, 0f, 0f, 0f, 0, 0, 1, 0, 0, 0, 0);
        Pose("max-ids", 65535, 65535, 180f, 127.99609375f, -128f, 254, 0,
            65535, 65535, 32768, 32767, -32768);
        Pose("clamp-low-high", int.MinValue, int.MaxValue, 270f, float.MaxValue, float.MinValue, 1, 1,
            0, 65535, 49152, 32767, -32768);
        Pose("clamp-high-low", int.MaxValue, int.MinValue, 45f, 128f, -128.00390625f, 2, 0,
            65535, 0, 8192, 32767, -32768);
        Pose("outside-ids", -1, 65536, 360f, 0f, 0f, 3, 0, 0, 65535, 0, 0, 0);
#else
        Pose("zero", 0, 0, 0f, 0f, 0f, 0, 0, 0, 0, 0, 0, 0);
        Pose("max-ids", 65535, 65535, 180f, 127.99609375f, -128f, 254, 0,
            65535, 65535, 32768, 32767, -32768);
        Pose("clamp-low-high", int.MinValue, int.MaxValue, 270f, float.MaxValue, float.MinValue, 1, 1,
            65535, 65535, 49152, 32767, -32768);
        Pose("clamp-high-low", int.MaxValue, int.MinValue, 45f, 128f, -128.00390625f, 2, 0,
            65535, 0, 8192, 32767, -32768);
        Pose("outside-ids", -1, 65536, 360f, 0f, 0f, 3, 0, 65535, 65535, 0, 0, 0);
#endif
        Pose("other-outside-ids", 65536, -1, 720f, 0f, 0f, 4, 1, 65535, 0, 0, 0, 0);
        Pose("negative-angle", 16, 3, -90f, 1f, -1f, 5, 0, 16, 3, 49152, 256, -256);
        Pose("negative-multi-wrap", 16, 3, -450f, 0f, 0f, 6, 1, 16, 3, 49152, 0, 0);
        Pose("positive-multi-wrap", 16, 3, 810f, 0f, 0f, 7, 0, 16, 3, 16384, 0, 0);
        Pose("negative-full-wrap", 16, 3, -720f, 0f, 0f, 8, 1, 16, 3, 0, 0, 0);
        float aimStep = 360f / 65536f;
        Pose("half-away", 16, 3, aimStep * 0.5f, 0.001953125f, -0.001953125f, 9, 0,
            16, 3, 1, 1, -1);
        Pose("one-half-away", 16, 3, aimStep * 1.5f, 0.005859375f, -0.005859375f, 10, 1,
            16, 3, 2, 2, -2);
        Pose("below-half", 16, 3, aimStep * 0.25f, 0.0009765625f, -0.0009765625f, 11, 0,
            16, 3, 0, 0, 0);
        Pose("rounded-angle-wrap", 16, 3, 359.999f, 0f, 0f, 12, 1, 16, 3, 0, 0, 0);
        Pose("boundary-half-away", 16, 3, 0f, 127.994140625f, -127.998046875f, 13, 0,
            16, 3, 0, 32767, -32768);
        Pose("invalid-creator-2-preserved", 16, 3, 0f, 0f, 0f, 255, 2, 16, 3, 0, 0, 0);
        Pose("invalid-creator-255-preserved", 16, 3, 0f, 0f, 0f, 0, 255, 16, 3, 0, 0, 0);

        CompanionsWire.WriteHoverPose(null, 16, 3, 90f, 1f, -1f, 0, 0);
        Check(true, "null-write-no-throw");
        for (int length = 0; length < 12; length++)
        {
            byte[] shortBuffer = new byte[length];
            for (int i = 0; i < length; i++) shortBuffer[i] = 0xA5;
            CompanionsWire.WriteHoverPose(shortBuffer, 16, 3, 90f, 1f, -1f, 0, 0);
            bool untouched = true;
            for (int i = 0; i < length; i++) untouched &= shortBuffer[i] == 0xA5;
            Check(untouched, "short-write-untouched-" + length);
        }
        byte[] valid = new byte[12];
        CompanionsWire.WriteHoverPose(valid, 16, 3, 90f, 1f, -1f, 0, 0);
        Check(Read(valid, 0, 12), "exact-buffer-read");
        Check(!Read(null, 0, 12), "reject-null-definition");
        Check(!Read(valid, -1, 12), "reject-negative-offset");
        Check(!Read(valid, 0, 11) && !Read(valid, 0, 13), "reject-definition-length");
        Check(!Read(valid, 1, 12) && !Read(valid, int.MaxValue, 12), "reject-definition-offset-overflow");

        byte[] state = CompanionsForTest.BuildHoverStateForTest(1, WireProtocol.Revision, new uint[] { 77 },
            new int[] { 16 }, new int[] { 3 }, new float[] { 90 }, new float[] { 1 }, new float[] { -1 },
            new byte[] { 255 }, new byte[] { 1 }, null, null, null, null, new bool[] { true }, null);
        Check(CompanionsWire.IsStateShape(state, WireProtocol.Revision), "current-revision-state");
        byte[] packet = EnvelopeCodec.Write(state, WireProtocol.ScopeRun, 0, 1,
            new Guid("12345678-1234-1234-1234-123456789abc"), 77);
        WireEnvelope envelope;
        string error;
        Check(EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out error), "protocol-envelope-read");
        Check(envelope.Scope == WireProtocol.ScopeRun && envelope.OriginBindingId == 77
            && envelope.InnerOffset == 36 && envelope.InnerLength == state.Length, "protocol-envelope-fields");
    }

    // This inspects our own C# 5 compilation, not game/shipping IL and not measured GC or frame time.
    private static void Inspect(MethodInfo method, out int getBytesCalls, out int directArrays)
    {
        Dictionary<short, OpCode> opcodes = new Dictionary<short, OpCode>();
        foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.FieldType == typeof(OpCode))
            {
                OpCode opcode = (OpCode)field.GetValue(null);
                opcodes[opcode.Value] = opcode;
            }
        }
        byte[] il = method.GetMethodBody().GetILAsByteArray();
        getBytesCalls = 0; directArrays = 0;
        for (int at = 0; at < il.Length; )
        {
            int offset = at;
            short value = il[at++];
            if (value == 0xFE) value = unchecked((short)(0xFE00 | il[at++]));
            OpCode opcode = opcodes[value];
            if (opcode == OpCodes.Call || opcode == OpCodes.Callvirt)
            {
                MethodBase called = method.Module.ResolveMethod(BitConverter.ToInt32(il, at));
                if (called.DeclaringType == typeof(BitConverter) && called.Name == "GetBytes")
                {
                    getBytesCalls++;
                    Console.WriteLine("IL_CALL " + method.Name + " @" + offset + " " + called);
                }
            }
            if (opcode == OpCodes.Newarr)
            {
                directArrays++;
                Console.WriteLine("IL_ARRAY " + method.Name + " @" + offset + " "
                    + method.Module.ResolveType(BitConverter.ToInt32(il, at)));
            }
            switch (opcode.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar: at += 1; break;
                case OperandType.InlineVar: at += 2; break;
                case OperandType.InlineBrTarget:
                case OperandType.InlineField:
                case OperandType.InlineI:
                case OperandType.InlineMethod:
                case OperandType.InlineSig:
                case OperandType.InlineString:
                case OperandType.InlineTok:
                case OperandType.InlineType:
                case OperandType.ShortInlineR: at += 4; break;
                case OperandType.InlineI8:
                case OperandType.InlineR: at += 8; break;
                case OperandType.InlineSwitch: at += 4 + 4 * BitConverter.ToInt32(il, at); break;
                default: throw new InvalidOperationException("Unsupported IL operand " + opcode.OperandType);
            }
        }
        Console.WriteLine("IL " + method.Name + " getBytesCalls=" + getBytesCalls + " directArrays=" + directArrays);
    }

    private static int Main()
    {
        Functional();
        int functionalFailures = failures;
        int writerCalls, writerArrays, quantiseCalls, quantiseArrays;
        Inspect(typeof(CompanionsWire).GetMethod("WriteHoverPose"), out writerCalls, out writerArrays);
        Inspect(typeof(CompanionsWire).GetMethod("QuantiseHoverRel", BindingFlags.NonPublic | BindingFlags.Static),
            out quantiseCalls, out quantiseArrays);
        // Identical assertions for original and candidate: original must fail only this allocation check.
        Check(writerCalls == 0 && writerArrays == 0 && quantiseCalls == 0 && quantiseArrays == 0,
            "hover-field-array-free");
        Console.WriteLine("SUMMARY checks=" + checks + " functionalFailures=" + functionalFailures
            + " allocationFailures=" + (failures - functionalFailures) + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
