// #205 offline wire fixture for the additive 0x1B MsgEnemyShardBurst contract.
// Standalone shape checks exercise the production wire; full mode also projects the host builder and reader.
using System;
using System.Collections;
using System.Collections.Generic;

using EtgMultiplayer;

public static class EnemyShardFxWireTests
{
    private static int failures;

    private static void Check(bool condition, string message)
    {
        if (condition) return;
        failures++;
        Console.WriteLine("FAIL " + message);
    }

    private static Type PluginType()
    {
        return typeof(EnemyShardFxWireTests).Assembly.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
    }

    private static object NewRecord(ushort id, byte cluster, byte objectIndex, short forceX, short forceY,
        short spawnX, short spawnY, uint hostFrame, uint hostUtcMs)
    {
        Type type = PluginType().GetNestedType("EnemyShardBurstRecord",
            System.Reflection.BindingFlags.NonPublic);
        object record = Activator.CreateInstance(type, true);
        type.GetField("id").SetValue(record, id);
        type.GetField("cluster").SetValue(record, cluster);
        type.GetField("objectIndex").SetValue(record, objectIndex);
        type.GetField("forceX").SetValue(record, forceX);
        type.GetField("forceY").SetValue(record, forceY);
        type.GetField("forceZ").SetValue(record, (short)150);
        type.GetField("height").SetValue(record, (ushort)250);
        type.GetField("additionalHeightBoost").SetValue(record, (short)-3000);
        type.GetField("spawnX").SetValue(record, spawnX);
        type.GetField("spawnY").SetValue(record, spawnY);
        type.GetField("hostFrame").SetValue(record, hostFrame);
        type.GetField("hostUtcMs").SetValue(record, hostUtcMs);
        return record;
    }

    private static byte[] Build(byte revision, object[] records, int start, int count)
    {
        Type recordType = records[0].GetType();
        Type listType = typeof(List<>).MakeGenericType(recordType);
        IList list = (IList)Activator.CreateInstance(listType);
        foreach (object record in records) list.Add(record);
        System.Reflection.MethodInfo method = PluginType().GetMethod("BuildEnemyShardBurstPacket",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        return (byte[])method.Invoke(null, new object[] { revision, list, start, count });
    }

    // Independent little-endian samples. Do not use the host builder or production offsets.
    private static byte[] Sample(int count, byte revision)
    {
        byte[] b = new byte[8 + count * 28];
        b[0] = 0x45; b[1] = 0x54; b[2] = 0x47; b[3] = 0x4d;
        b[4] = 0x1b; b[6] = (byte)count; b[7] = revision;
        for (int i = 0; i < count; i++)
            for (int j = 20; j < 26; j++) b[8 + 28 * i + j] = (byte)(j + 1);
        return b;
    }

    private static void Shape(byte revision)
    {
        Check(EnemyShardFxWire.Message == 0x1b, "opcode must be 0x1B");
        Check(EnemyShardFxWire.HeaderSize == 8 && EnemyShardFxWire.RecordSize == 28, "wire sizes");
        Check(EnemyShardFxWire.MaxRecords == 41, "MaxRecords=(1164-8)/28=41");
        Check(!EnemyShardFxWire.Validate(null, revision), "null");
        Check(!EnemyShardFxWire.Validate(new byte[7], revision), "short header");
        foreach (int n in new int[] {0, 1, 2, 41, 42})
        {
            byte[] b = Sample(n, revision);
            bool expected = n > 0 && n <= 41;
            Check(EnemyShardFxWire.Validate(b, revision) == expected, "independent count " + n);
            byte[] wrapped = new byte[b.Length + 7];
            wrapped[0] = wrapped[wrapped.Length - 1] = 0xee;
            Array.Copy(b, 0, wrapped, 3, b.Length);
            Check(EnemyShardFxWire.ValidateRange(wrapped, 3, b.Length, revision) == expected, "slice count " + n);
            Check(!EnemyShardFxWire.Validate(wrapped, revision), "whole includes sentinels");
            if (!expected) continue;
            for (int i = 0; i < n; i++)
                for (int j = 26; j < 28; j++)
                {
                    int k = 3 + 8 + i * 28 + j; wrapped[k] = 1;
                    Check(!EnemyShardFxWire.ValidateRange(wrapped, 3, b.Length, revision), "record tail " + i + ":" + j);
                    wrapped[k] = 0;
                }
            Check(!EnemyShardFxWire.ValidateRange(wrapped, 3, b.Length - 1, revision), "short range");
            Check(!EnemyShardFxWire.ValidateRange(wrapped, 3, b.Length + 1, revision), "long range");
        }
        byte[] single = Sample(1, revision);
        foreach (int k in new int[] {0, 4, 5, 6, 7})
        {
            single[k] ^= 1;
            Check(!EnemyShardFxWire.Validate(single, revision), "invalid independent header " + k);
            single[k] ^= 1;
        }
        Check(!EnemyShardFxWire.ValidateRange(single, -1, 36, revision), "negative offset");
        Check(!EnemyShardFxWire.ValidateRange(single, 0, -1, revision), "negative range");
        Check(!EnemyShardFxWire.ValidateRange(single, Int32.MaxValue, 36, revision), "out of range");
    }

    private static object Read(byte[] packet, int index)
    {
        Type recordType = PluginType().GetNestedType("EnemyShardBurstRecord",
            System.Reflection.BindingFlags.NonPublic);
        object record = Activator.CreateInstance(recordType, true);
        System.Reflection.MethodInfo method = PluginType().GetMethod("ReadEnemyShardBurstRecord",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        bool ok = (bool)method.Invoke(null, new object[] { packet, index, record });
        if (!ok) throw new Exception("read failed");
        return record;
    }

    private static object FieldValue(object record, string name)
    {
        return record.GetType().GetField(name).GetValue(record);
    }

    private static short QuantizeForce(float value)
    {
        return (short)PluginType().GetMethod("QuantizeShardForce",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            .Invoke(null, new object[] { value });
    }

    private static short QuantizeSpawn(float value)
    {
        return (short)PluginType().GetMethod("QuantizeShardSpawn",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            .Invoke(null, new object[] { value });
    }

    private static int ConstInt(string name)
    {
        return (int)PluginType().GetField(name,
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null);
    }

    private static byte ConstByte(string name)
    {
        return (byte)PluginType().GetField(name,
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).GetValue(null);
    }

    public static int Main(string[] args)
    {
        byte revision = 133;
        Shape(revision);
        if (args.Length == 1 && args[0] == "--shape-only")
        {
            Console.WriteLine("ENEMY-SHARD-FX-SHAPE " + (failures == 0 ? "PASS" : "FAIL"));
            return failures == 0 ? 0 : 1;
        }
        Check(ConstByte("MsgEnemyShardBurst") == 0x1B, "opcode must be 0x1B");
        Check(ConstInt("EnemyShardBurstHeaderSize") == 8, "header is 8 bytes");
        Check(ConstInt("EnemyShardBurstRecordSize") == 28, "record is 28 bytes");
        Check(ConstInt("EnemyShardBurstMaxRecords") == 41, "MaxRecords=(1164-8)/28=41");
        // #370：每次死亡上限必须 ≥ 资源卡允许的最大碎片数（Mimic 一族 Σmax=16），
        // 否则主机侧就截断，客机画的比原生少。
        Check(ConstInt("EnemyShardBurstPerDeathMax") == 64, "per-death bound covers multi-component boss shard bursts (64)");
        Check(ConstInt("EnemyShardBurstChunkMax") == 16, "per-packet chunk bound is 16");
        Check(ConstInt("EnemyShardBurstChunkMax") <= ConstInt("EnemyShardBurstMaxRecords"),
            "per-packet chunk fits within max wire records");
        Check(ConstInt("EnemyShardBurstPerDeathMax") <= ConstInt("EnemyShardBurstPendingMax"),
            "per-death cap fits within pending queue bound");
        Check(ConstInt("EnemyShardBurstPendingMax") == 256, "pending bound is 256");

        uint utc = (uint)(1792878080218UL % 4294967296UL);
        object one = NewRecord(0x1234, 1, 2, 1234, -2345, 160, -80, 77u, utc);
        byte[] packet = Build(revision, new object[] { one }, 0, 1);
        Check(packet != null && packet.Length == 36, "single-record packet is 36 bytes");
        Check(packet[4] == 0x1B, "type byte at 4");
        Check(packet[5] == 0, "reserved header byte at 5");
        Check(packet[6] == 1, "count byte at 6");
        Check(packet[7] == revision, "revision byte at 7");
        Check(BitConverter.ToUInt32(packet, 0) == 0x4D475445u, "magic little endian");
        Check(BitConverter.ToUInt16(packet, 8) == 0x1234, "id@8");
        Check(packet[10] == 1, "cluster@10");
        Check(packet[11] == 2, "object@11");
        Check(BitConverter.ToInt16(packet, 12) == 1234, "forceX@12");
        Check(BitConverter.ToInt16(packet, 14) == -2345, "forceY@14");
        Check(BitConverter.ToInt16(packet, 16) == 160, "spawnX@16");
        Check(BitConverter.ToInt16(packet, 18) == -80, "spawnY@18");
        Check(BitConverter.ToUInt32(packet, 20) == 77u, "hostFrame@20");
        Check(BitConverter.ToUInt32(packet, 24) == utc, "hostUtcMs@24");
        Check(BitConverter.ToUInt16(packet, 34) == 0, "record reserved word@34");
        Check(BitConverter.ToInt16(packet, 28) == 150, "forceZ@28");
        Check(BitConverter.ToUInt16(packet, 30) == 250, "height@30");
        Check(BitConverter.ToInt16(packet, 32) == -3000, "signed additionalHeightBoost@32");
        object read = Read(packet, 0);
        Check((ushort)FieldValue(read, "id") == 0x1234, "round-trip id");
        Check((short)FieldValue(read, "forceY") == -2345, "round-trip forceY");
        Check((uint)FieldValue(read, "hostFrame") == 77u, "round-trip hostFrame");
        Check(EnemyShardFxWire.Validate(packet, revision), "built packet validates");

        object two = NewRecord(7, 0, 0, 0, 0, 0, 0, 1u, 2u);
        object three = NewRecord(9, 255, 255, -32000, 32000, -32000, 32000, 4294967295u, 4294967295u);
        byte[] multiPacket = Build(revision, new object[] { one, two, three }, 0, 3);
        Check(multiPacket != null && multiPacket.Length == 8 + 3 * 28, "multi-record packet length");
        Check(multiPacket[6] == 3, "multi-record count");
        Check(EnemyShardFxWire.Validate(multiPacket, revision), "multi-record packet validates");
        object readTwo = Read(multiPacket, 2);
        Check((ushort)FieldValue(readTwo, "id") == 9, "third record id");
        Check((byte)FieldValue(readTwo, "cluster") == 255, "third record cluster");
        Check((short)FieldValue(readTwo, "forceX") == -32000, "third record forceX");

        object[] maxRecords = new object[41];
        for (int i = 0; i < 41; i++)
            maxRecords[i] = NewRecord((ushort)(i + 1), 0, 0, 1, 2, 3, 4, (uint)i, (uint)i);
        byte[] maxPacket = Build(revision, maxRecords, 0, 41);
        Check(maxPacket != null && maxPacket.Length == 8 + 41 * 28, "41-record packet fits the inner payload");
        Check(EnemyShardFxWire.Validate(maxPacket, revision), "41-record packet validates");
        Check(Build(revision, maxRecords, 0, 0) == null, "empty builder batch is refused");
        object[] tooMany = new object[42];
        Array.Copy(maxRecords, tooMany, 41); tooMany[41] = one;
        Check(Build(revision, tooMany, 0, 42) == null, "42 records are refused by the builder");
        byte[] framed = new byte[maxPacket.Length + 2];
        framed[0] = framed[framed.Length - 1] = 0xff;
        Array.Copy(maxPacket, 0, framed, 1, maxPacket.Length);
        Check(EnemyShardFxWire.ValidateRange(framed, 1, maxPacket.Length, revision), "borrowed builder result validates");
        Check(!EnemyShardFxWire.Validate(framed, revision), "framed builder result is not a bare packet");

        byte[] truncated = new byte[packet.Length - 1];
        Array.Copy(packet, truncated, truncated.Length);
        Check(!EnemyShardFxWire.Validate(truncated, revision), "truncated packet is refused");
        byte[] extended = new byte[packet.Length + 1];
        Array.Copy(packet, extended, packet.Length);
        Check(!EnemyShardFxWire.Validate(extended, revision), "trailing byte is refused");
        byte[] wrongMagic = (byte[])packet.Clone(); wrongMagic[0] = 0;
        Check(!EnemyShardFxWire.Validate(wrongMagic, revision), "wrong magic is refused");
        byte[] wrongType = (byte[])packet.Clone(); wrongType[4] = 0x10;
        Check(!EnemyShardFxWire.Validate(wrongType, revision), "wrong type is refused");
        byte[] headerReserved = (byte[])packet.Clone(); headerReserved[5] = 1;
        Check(!EnemyShardFxWire.Validate(headerReserved, revision), "non-zero header reserved byte is refused");
        byte[] recordReserved = (byte[])packet.Clone(); recordReserved[34] = 1;
        Check(!EnemyShardFxWire.Validate(recordReserved, revision), "non-zero record reserved word is refused");
        byte[] wrongRevision = (byte[])packet.Clone(); wrongRevision[7] = 132;
        Check(!EnemyShardFxWire.Validate(wrongRevision, revision), "wrong revision is refused");
        byte[] zeroCount = (byte[])packet.Clone(); zeroCount[6] = 0;
        Check(!EnemyShardFxWire.Validate(zeroCount, revision), "zero count is refused");

        Check(QuantizeForce(12.345f) == 1235 || QuantizeForce(12.345f) == 1234, "force quantisation x100");
        Check(QuantizeForce(1000f) == 32000, "force quantisation clamps high");
        Check(QuantizeForce(-1000f) == -32000, "force quantisation clamps low");
        Check(QuantizeForce(Single.NaN) == 0, "NaN force quantises to 0");
        Check(QuantizeSpawn(1.5f) == 24, "spawn quantisation x16");
        Check(QuantizeSpawn(100000f) == 32000, "spawn quantisation clamps");

        if (failures != 0)
        {
            Console.WriteLine("ENEMY-SHARD-FX-WIRE-FIXTURE FAIL failures=" + failures);
            return 1;
        }
        Console.WriteLine("ENEMY-SHARD-FX-WIRE-FIXTURE PASS");
        return 0;
    }
}
