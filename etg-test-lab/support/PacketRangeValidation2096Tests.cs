using System;
using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;

public static class PacketRangeValidation2096Tests
{
    private const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const int Start = 17;
    private const int EnvelopeSize = 36;
    private const int Iterations = 100000;
    private static int checks;

    private static void Check(bool value, string label)
    {
        if (!value) throw new InvalidOperationException(label);
        checks++;
    }

    private static byte[] Packet(byte opcode, int length, byte revision)
    {
        byte[] packet = new byte[length];
        Buffer.BlockCopy(new byte[] { 0x45, 0x54, 0x47, 0x4D, opcode }, 0, packet, 0, 5);
        packet[7] = revision;
        return packet;
    }

    private static byte[] Embed(byte[] packet)
    {
        byte[] padded = new byte[Start + packet.Length * 2];
        Buffer.BlockCopy(packet, 0, padded, 0, Math.Min(Start, packet.Length));
        Buffer.BlockCopy(packet, 0, padded, Start, packet.Length);
        Buffer.BlockCopy(packet, 0, padded, Start + packet.Length, packet.Length);
        return padded;
    }

    private static byte[] Batch(byte[] first, byte[] second)
    {
        byte[] batch = Packet(0x2C, 12 + first.Length + second.Length, 0);
        batch[5] = 1;
        batch[6] = 2;
        int offset = 8;
        foreach (byte[] child in new[] { first, second })
        {
            batch[offset] = (byte)child.Length;
            batch[offset + 1] = (byte)(child.Length >> 8);
            Buffer.BlockCopy(child, 0, batch, offset + 2, child.Length);
            offset += 2 + child.Length;
        }
        return batch;
    }

    private static object[] Prepare(MethodInfo prepare, byte[] buffer, int length, Array slices, bool expected)
    {
        object[] arguments = { buffer, Start, length, slices, null, null, 0 };
        Check((bool)prepare.Invoke(null, arguments) == expected, "prepared result");
        if (!expected) Check((int)arguments[6] == 0, "no published slices on rejection");
        return arguments;
    }

    private static Func<byte[], int, int, bool> CopyControl(Type codec, Func<byte[], bool> whole)
    {
        var packet = Expression.Parameter(typeof(byte[]));
        var offset = Expression.Parameter(typeof(int));
        var length = Expression.Parameter(typeof(int));
        var header = Expression.Variable(codec.Assembly.GetType("EtgMultiplayer.WireEnvelope", true));
        var error = Expression.Variable(typeof(string));
        MethodInfo read = codec.GetMethod("TryRead", StaticMembers, null,
            new[] { typeof(byte[]), typeof(int), typeof(int), header.Type.MakeByRefType(), typeof(string).MakeByRefType() }, null);
        MethodInfo check = typeof(PacketRangeValidation2096Tests).GetMethod("CheckCopiedInner", StaticMembers);
        return Expression.Lambda<Func<byte[], int, int, bool>>(Expression.Block(new[] { header, error },
            Expression.AndAlso(Expression.Call(read, packet, offset, length, header, error),
                Expression.Call(check, Expression.Constant(whole), packet, offset, length))), packet, offset, length).Compile();
    }

    private static bool CheckCopiedInner(Func<byte[], bool> whole, byte[] packet, int offset, int length)
    {
        byte[] copied = new byte[length - EnvelopeSize];
        Buffer.BlockCopy(packet, offset + EnvelopeSize, copied, 0, copied.Length);
        return whole(copied);
    }

    private static void Measure(Func<byte[], int, int, bool> ranged, Func<byte[], int, int, bool> copyControl,
        byte[] datagram, Func<long> allocated)
    {
        byte[] padded = Embed(datagram);
        for (int index = 0; index < 20000; index++)
            if (!ranged(padded, Start, datagram.Length) || !copyControl(padded, Start, datagram.Length))
                throw new InvalidOperationException("warm-up");
        Stopwatch clock = new Stopwatch();
        long start = allocated();
        clock.Start();
        for (int index = 0; index < Iterations; index++)
            if (!ranged(padded, Start, datagram.Length)) throw new InvalidOperationException("range result changed");
        clock.Stop();
        long rangedBytes = allocated() - start;
        double rangedMs = clock.Elapsed.TotalMilliseconds;
        start = allocated();
        clock.Restart();
        for (int index = 0; index < Iterations; index++)
            if (!copyControl(padded, Start, datagram.Length)) throw new InvalidOperationException("copy control result changed");
        clock.Stop();
        long copiedBytes = allocated() - start;
        Check(rangedBytes == 0 && copiedBytes > 0, "range validation must not allocate even with padded backing array");
        Console.WriteLine("RANGE-PERF calls={0} range={1}B/{2:F2}ms copy-control={3}B/{4:F2}ms",
            Iterations, rangedBytes, rangedMs, copiedBytes, clock.Elapsed.TotalMilliseconds);
    }

    private static byte[] DefinitionPacket(byte revision, MethodInfo stableHash, params byte[][] names)
    {
        int length = 8;
        foreach (byte[] name in names) length += 15 + name.Length;
        byte[] packet = Packet(0x4C, length, 0);
        packet[5] = revision;
        packet[6] = (byte)names.Length;
        int offset = 8;
        for (int index = 0; index < names.Length; index++)
        {
            byte[] name = names[index];
            packet[offset] = (byte)index;
            uint hash = (uint)stableHash.Invoke(null, new object[] { Encoding.UTF8.GetString(name) });
            Buffer.BlockCopy(BitConverter.GetBytes(hash), 0, packet, offset + 2, 4);
            packet[offset + 14] = (byte)name.Length;
            Buffer.BlockCopy(name, 0, packet, offset + 15, name.Length);
            offset += 15 + name.Length;
        }
        return packet;
    }

    private static void MeasureMixed(string label, Func<byte[], int, int, bool> ranged, Func<byte[], bool> pure,
        Func<byte[], byte[]> wrap, byte[][] accepted, byte[][] rejected, Func<long> allocated)
    {
        byte[][] good = Array.ConvertAll(accepted, inner => wrap(inner));
        byte[][] bad = Array.ConvertAll(rejected, inner => wrap(inner));
        byte[][] paddedGood = Array.ConvertAll(good, Embed);
        byte[][] paddedBad = Array.ConvertAll(bad, Embed);
        for (int index = 0; index < good.Length; index++)
            Check(pure(good[index]) && ranged(paddedGood[index], Start, good[index].Length), label + " exact and ranged valid");
        for (int index = 0; index < bad.Length; index++)
            Check(!pure(bad[index]) && !ranged(paddedBad[index], Start, bad[index].Length), label + " exact and ranged malformed");
        for (int index = 0; index < 40000; index++)
        {
            int acceptedIndex = index % good.Length, rejectedIndex = index % bad.Length;
            pure(good[acceptedIndex]);
            pure(bad[rejectedIndex]);
            ranged(paddedGood[acceptedIndex], Start, good[acceptedIndex].Length);
            ranged(paddedBad[rejectedIndex], Start, bad[rejectedIndex].Length);
        }
        long start = allocated();
        int incorrect = 0;
        for (int index = 0; index < Iterations; index++)
        {
            int acceptedIndex = index % good.Length, rejectedIndex = index % bad.Length;
            if (!pure(good[acceptedIndex]) || pure(bad[rejectedIndex])) incorrect++;
            if (!ranged(paddedGood[acceptedIndex], Start, good[acceptedIndex].Length)
                || ranged(paddedBad[rejectedIndex], Start, bad[rejectedIndex].Length)) incorrect++;
        }
        long bytes = allocated() - start;
        Console.WriteLine("PURE-ENVELOPE {0} validShapes={1} invalidShapes={2} calls={3} allocated={4}B",
            label, good.Length, bad.Length, 4 * Iterations, bytes);
        Check(bytes == 0 && incorrect == 0, label + " mixed allocation and verdicts");
    }

    private static byte[] Changed(byte[] packet, int offset, byte value)
    {
        byte[] changed = (byte[])packet.Clone();
        changed[offset] = value;
        return changed;
    }

    private static void MeasureDagger(Func<byte[], bool> pure, byte[] envelope, Func<long> allocated)
    {
        Check(pure(envelope), "dagger accepts valid wire shape");
        for (int index = 0; index < 20000; index++) pure(envelope);
        long start = allocated();
        int passed = 0;
        for (int index = 0; index < Iterations; index++) if (pure(envelope)) passed++;
        long bytes = allocated() - start;
        Check(passed == Iterations && bytes == 0, "dagger valid with zero steady allocations");
        Console.WriteLine("PURE-ENVELOPE opcode=0x{0:X2} calls={1} allocated={2}B", envelope[EnvelopeSize + 4], Iterations, bytes);
    }

    public static void Run(Assembly assembly)
    {
        Type plugin = assembly.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
        Type codec = assembly.GetType("EtgMultiplayer.EnvelopeCodec", true);
        Func<byte[], int, int, bool> ranged = (Func<byte[], int, int, bool>)plugin.GetMethod("IsCompletePacket",
            StaticMembers, null, new[] { typeof(byte[]), typeof(int), typeof(int) }, null)
            .CreateDelegate(typeof(Func<byte[], int, int, bool>));
        Func<byte[], bool> whole = (Func<byte[], bool>)plugin.GetMethod("IsCompletePacket",
            StaticMembers, null, new[] { typeof(byte[]) }, null).CreateDelegate(typeof(Func<byte[], bool>));
        MethodInfo prepare = plugin.GetMethod("TryPrepareWorldEnvelope", StaticMembers);
        Array slices = Array.CreateInstance(prepare.GetParameters()[3].ParameterType.GetElementType(), 64);
        MethodInfo write = codec.GetMethod("Write", StaticMembers);
        MethodInfo scopeOf = assembly.GetType("EtgMultiplayer.WireProtocol", true).GetMethod("ScopeOf", StaticMembers);
        Guid session = Guid.Parse("994ed39c-7f0b-4ea0-9cac-990410b72801");
        Func<byte[], byte[]> wrap = inner => (byte[])write.Invoke(null,
            new object[] { inner, scopeOf.Invoke(null, new object[] { inner[4] }), (ushort)9, 14u, session, 42u });
        byte revision = (byte)plugin.GetField("ProtocolRevision", StaticMembers).GetRawConstantValue();

        byte[] spectre = Packet(0x81, 24, revision);
        byte[] legacy = Packet(0x87, 8, revision);
        byte[] packed = Packet(0x30, 70, 0);
        packed[5] = revision;
        packed[6] = 0x82;
        byte[] packedPlayer = Packet(0x77, 78, revision);
        packedPlayer[6] = 0x82;
        packedPlayer[8] = packedPlayer[16] = 1;
        byte[] enemySnap = Packet(0x10, 22, revision);
        enemySnap[6] = 1;
        byte[] pose = Packet(0x01, (int)plugin.GetField("PlayerStatePacketSize", StaticMembers).GetRawConstantValue(), 0);
        pose[(int)plugin.GetField("WeaponFooterOffset", StaticMembers).GetRawConstantValue()] = revision;
        byte[] batch = Batch(spectre, legacy);
        byte[] spectreDatagram = wrap(spectre), legacyDatagram = wrap(legacy), packedDatagram = wrap(packed), batchDatagram = wrap(batch);
        foreach (byte[] packet in new[] { spectre, legacy, batch, enemySnap, pose, spectreDatagram, legacyDatagram,
            packedDatagram, batchDatagram, wrap(enemySnap), wrap(pose), wrap(packedPlayer) })
        {
            byte[] padded = Embed(packet);
            Check(whole(packet) && ranged(padded, Start, packet.Length), "valid whole and offset range");
            Check(!ranged(padded, Start, packet.Length - 1), "truncation must not read valid padding");
            Check(!ranged(padded, Start, packet.Length + 1), "strict trailing byte");
            Check(!ranged(padded, Start + 1, packet.Length), "wrong range start");
        }
        Check(!ranged(null, Start, 8) && !ranged(batch, -1, 8) && !ranged(batch, int.MaxValue, 8)
            && !ranged(batch, 0, int.MaxValue), "bounds without integer overflow");
        Check(!ranged(Embed(packed), Start, packed.Length) && !ranged(Embed(packedPlayer), Start, packedPlayer.Length),
            "packed formats still require a world envelope");
        byte[] invalidSnap = Embed(enemySnap);
        invalidSnap[Start + 21] = 0x80;
        Check(!ranged(invalidSnap, Start, enemySnap.Length), "undefined variable record flag rejected at offset");
        byte[] visual = Packet(0xB1, 16, revision);
        visual[8] = 1;
        byte[] visualEnvelope = wrap(visual);
        byte[] legacyBacking = Embed(visualEnvelope);
        object[] result = Prepare(prepare, legacyBacking, visualEnvelope.Length, slices, true);
        Check(result[5] == null, "validating a visual at a nonzero offset needs no owned payload");
        legacyBacking[Start + EnvelopeSize + 6] = 1;
        Check(visual[6] == 0, "nested receive range leaves caller's original payload independent");
        Prepare(prepare, legacyBacking, visualEnvelope.Length, slices, false);
        Check(!ranged(legacyBacking, Start, visualEnvelope.Length), "legacy codec rejects truncated declared record");
        Check(Prepare(prepare, Embed(spectreDatagram), spectreDatagram.Length, slices, true)[5] == null,
            "hot envelope validation has no payload copy");
        result = Prepare(prepare, Embed(batchDatagram), batchDatagram.Length, slices, true);
        Check(result[5] == null && (int)result[6] == 2, "batch preparation keeps only ranges");
        FieldInfo offsetField = slices.GetType().GetElementType().GetField("Offset");
        Check((int)offsetField.GetValue(slices.GetValue(0)) == Start + EnvelopeSize + 10, "absolute inner slice offset");
        byte[] brokenBatch = Embed(batchDatagram);
        brokenBatch[Start + EnvelopeSize + 10 + spectre.Length + 1] = 0xFF;
        Prepare(prepare, brokenBatch, batchDatagram.Length, slices, false);
        byte[] forged = Embed(batchDatagram);
        forged[Start + 5] = 1;
        Prepare(prepare, forged, batchDatagram.Length, slices, false);
        byte[] invalidPacked = Embed(packedDatagram);
        invalidPacked[Start + EnvelopeSize + 69] = 0x20;
        Check(!ranged(invalidPacked, Start, packedDatagram.Length), "packed reserved mask");
        Type shotLayout = assembly.GetType("EtgMultiplayer.ShotRecordLayout", true);
        byte[] expanded = new byte[120];
        shotLayout.GetMethod("ExpandIntoAt", StaticMembers).Invoke(null,
            new object[] { Embed(packedDatagram), Start + EnvelopeSize, packed.Length, (byte)0x30, expanded });
        Check(expanded[6] == 2 && whole(expanded), "packed expansion honors input offset and logical count");

        Func<long> allocated = (Func<long>)typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread").CreateDelegate(typeof(Func<long>));
        var copyControl = CopyControl(codec, whole);
        Measure(ranged, copyControl, spectreDatagram, allocated);
        Measure(ranged, copyControl, batchDatagram, allocated);

        Type receiver = assembly.GetType("EtgMultiplayer.WorldEnvelopeReceiver", true);
        var validateEnvelope = (Func<byte[], int, int, bool>)receiver.GetMethod("IsComplete", StaticMembers)
            .CreateDelegate(typeof(Func<byte[], int, int, bool>));
        Func<byte[], bool> pure = data => validateEnvelope(data, 0, data.Length);
        var isWorld = (Func<byte, bool>)plugin.GetMethod("IsWorldPayload", StaticMembers).CreateDelegate(typeof(Func<byte, bool>));
        var sendScope = (Func<byte[], byte>)scopeOf.DeclaringType.GetMethod("WorldEnvelopeScope", StaticMembers)
            .CreateDelegate(typeof(Func<byte[], byte>));
        byte[] outsideWorld = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x7E, 0x83,
            0xA5, 0xA6, 0xA7, 0xA8, 0xA9, 0xAA, 0xAB, 0xC5 };
        byte[] runScoped = { 0x1C, 0x20, 0x21, 0x22, 0x42, 0x44, 0x45, 0x4B, 0x50, 0x53, 0x54, 0x55,
            0x56, 0x5A, 0x5C, 0x60, 0x62, 0x63, 0x6C, 0x9E, 0x9F, 0xB3, 0xB4, 0xCF, 0xE5, 0xE6, 0xE7,
            0xE8, 0xE9, 0xEA, 0xEB, 0xF5, 0xFA };
        for (int length = 0; length <= 4; length++)
            Check(sendScope(new byte[length]) == 2, "short world send defaults to floor");
        for (int value = 0; value <= byte.MaxValue; value++)
        {
            byte opcode = (byte)value;
            Check(isWorld(opcode) == (Array.IndexOf(outsideWorld, opcode) < 0), "bare world payload " + value);
            int expectedScope = Array.IndexOf(runScoped, opcode) >= 0 ? 1 : 2;
            Check(sendScope(new byte[] { 0, 0, 0, 0, opcode }) == expectedScope
                && sendScope(Packet(opcode, 8, revision)) == expectedScope, "world send scope " + value);
        }
        foreach (byte[] rejected in new[] { wrap(Packet(0, 8, revision)), wrap(Packet(2, 24, revision)), wrap(Packet(4, 24, revision)),
            Changed(spectreDatagram, EnvelopeSize + 4, 0x0F), Changed(spectreDatagram, 5, 1) })
        {
            Check(!pure(rejected) && !whole(rejected), "control, reserved, nested or wrong scope");
            Check(Prepare(prepare, Embed(rejected), rejected.Length, slices, false)[5] == null, "reject before ownership");
        }
        byte[] hits = Packet(0x39, 8 + 2 * 33, revision);
        hits[5] = 1;
        hits[6] = 2;
        for (int index = 0; index < 2; index++)
        {
            byte[] hit = Packet(0x20, 32, 0);
            hit[5] = 1;
            hit[12] = (byte)(index + 1);
            BitConverter.GetBytes(1f).CopyTo(hit, 16);
            hits[8 + 33 * index] = 32;
            hit.CopyTo(hits, 9 + 33 * index);
        }
        const int secondRecord = 9 + 32 + 1;
        hits[secondRecord + 7] = 5;
        Check(whole(hits) && ranged(Embed(hits), Start, hits.Length), "Unstoppable is legal in a later hit");
        Check(!whole(Changed(hits, secondRecord + 7, 6)), "damage category above Unstoppable");
        byte[] hitEnvelope = wrap(hits);
        Check(!pure(hitEnvelope), "hit batch is deferred to preparation");
        byte[] backing = Embed(hitEnvelope);
        byte[] ownedHits = (byte[])Prepare(prepare, backing, hitEnvelope.Length, slices, true)[5];
        backing[Start + EnvelopeSize + secondRecord] = 0;
        Check(ownedHits != null && whole(ownedHits), "prepared hits survive changes to the borrowed frame");
        Prepare(prepare, backing, hitEnvelope.Length, slices, false);
        byte[] hitAck = Packet(0x3A, 22, revision);
        hitAck[6] = hitAck[8] = 1;
        byte[] ackEnvelope = wrap(hitAck);
        Check(pure(ackEnvelope) && Prepare(prepare, Embed(ackEnvelope), ackEnvelope.Length, slices, true)[5] == null,
            "batch ACK keeps the borrowed range");
        byte[] corpse1 = Packet(0x87, 14, revision), corpse2 = Packet(0x87, 20, revision);
        corpse1[6] = 1; corpse2[6] = 2;
        byte[] health1 = Packet(0xC2, 22, revision), health2 = Packet(0xC2, 36, revision);
        health1[6] = 1; health2[6] = 2;
        byte[] healthInfinite = (byte[])health2.Clone();
        Buffer.BlockCopy(BitConverter.GetBytes(float.PositiveInfinity), 0, healthInfinite, 24, 4);
        MeasureMixed("cached-legacy", ranged, pure, wrap, new[] { legacy, corpse1, corpse2, health1, health2 },
            new[] { Changed(corpse1, 6, 2), Changed(corpse2, 7, 0), Changed(health1, 5, 3), healthInfinite }, allocated);

        byte[] enemySpawn = Packet(0x13, 12, revision);
        enemySpawn[8] = 3;
        byte[] storage = Packet(0x98, 20, revision), storageSingle = Packet(0x98, 18, revision);
        storage[5] = 1; storage[6] = 4; storage[14] = 1; storage[16] = 2; storage[18] = 3;
        storageSingle[6] = 1;
        byte[] deposit = Packet(0x99, 17, revision), withdrawal = Packet(0x9A, 12, revision);
        deposit[8] = deposit[9] = withdrawal[8] = 1;
        byte[] catalog = Packet(0x17, 23, 0);
        catalog[5] = revision; catalog[9] = catalog[10] = catalog[21] = 1; catalog[22] = 0x61;
        byte[] trade = Packet(0xB3, 84, 0);
        trade[5] = trade[6] = trade[8] = trade[30] = 1; trade[24] = 20;
        MeasureMixed("in-place", ranged, pure, wrap,
            new[] { enemySpawn, storage, storageSingle, deposit, withdrawal, catalog, trade },
            new[] { Changed(enemySpawn, 8, 4), Changed(enemySpawn, 8, 0), Changed(storage, 14, 0),
                Changed(storageSingle, 5, 1), Changed(deposit, 8, 3), Changed(withdrawal, 8, 0),
                Changed(catalog, 21, 2), Changed(catalog, 16, 4), Changed(trade, 8, 0) }, allocated);

        Type goop = assembly.GetType("EtgMultiplayer.GoopWire", true);
        MethodInfo stableHash = goop.GetMethod("StableStringHash", StaticMembers);
        byte[] replacement = Encoding.UTF8.GetBytes("\uFFFD");
        byte[] invalidUtf8 = { 0xFF };
        byte[] definitions = DefinitionPacket(revision, stableHash, Encoding.UTF8.GetBytes("\u6D4B\U0001F4A7"), replacement);
        byte[] normalizedReplacement = DefinitionPacket(revision, stableHash, invalidUtf8);
        byte[] duplicateNormalized = DefinitionPacket(revision, stableHash, invalidUtf8, replacement);
        byte[] cellRun = new byte[27];
        cellRun[0] = 2;
        MethodInfo buildChunk = goop.GetMethod("BuildChunk", StaticMembers);
        byte[] chunk = (byte[])buildChunk.Invoke(null, new object[] { 1u, (ushort)0, (ushort)1, 0, 0, 1u, 0, 2, cellRun, revision });
        cellRun[0] = 0;
        byte[] malformedRle = (byte[])buildChunk.Invoke(null, new object[] { 1u, (ushort)0, (ushort)1, 0, 0, 1u, 0, 2, cellRun, revision });
        MeasureMixed("goop-structures", ranged, pure, wrap, new[] { definitions, normalizedReplacement, chunk },
            new[] { duplicateNormalized, Changed(definitions, 10, (byte)(definitions[10] ^ 1)),
                Changed(chunk, 30, 1), Changed(chunk, 34, 3), malformedRle }, allocated);

        Type stats = assembly.GetType("EtgMultiplayer.PlayerStatsWire", true);
        float[] values = new float[21];
        byte[] statsReport = (byte[])stats.GetMethod("Build", StaticMembers)
            .Invoke(null, new object[] { 0x4D475445u, 1, values, revision });
        byte[] statsSnapshot = (byte[])stats.GetMethod("BuildSnapshot", StaticMembers)
            .Invoke(null, new object[] { 0x4D475445u, 1u, revision, new[] { 0, 1 }, new[] { values, values }, 2 });
        byte[] children = Packet(0xAD, 16 + 2 * 72, revision);
        children[5] = children[6] = 2; children[8] = children[15] = children[88] = 1;
        byte[] gull = Packet(0xB7, 16 + 2 * 48, revision);
        gull[5] = gull[6] = 2; gull[8] = gull[15] = gull[20] = gull[64] = gull[68] = 1;
        byte[] dragun = Packet(0xBB, 20 + 2 * 64, 0);
        dragun[6] = dragun[16] = 2; dragun[8] = dragun[15] = dragun[28] = dragun[84] = dragun[92] = 1;
        dragun[18] = revision;
        byte[] baby = Packet(0x6F, 24 + 2 * 32, revision);
        baby[5] = baby[6] = 2; baby[8] = baby[12] = baby[16] = baby[56] = 1;
        byte[] challenge = Packet(0xEC, 12 + 2 * 18, 1);
        challenge[6] = 2; challenge[16] = challenge[20] = challenge[30] = challenge[34] = challenge[38] = 1;
        MeasureMixed("nonallocating-legacy-codecs", ranged, pure, wrap,
            new[] { statsReport, statsSnapshot, children, gull, dragun, baby, challenge },
            new[] { Changed(statsReport, 8, 255), Changed(statsSnapshot, 121, 0), Changed(children, 88, 0),
                Changed(gull, 64, 0), Changed(dragun, 84, 0), Changed(baby, 56, 0), Changed(challenge, 30, 0) }, allocated);

        byte[] dagger = Packet(0xB1, 16, revision);
        dagger[8] = 1;
        MeasureDagger(pure, wrap(dagger), allocated);
        Console.WriteLine("RANGE-VALIDATION checks={0} failures=0", checks);
    }
}
