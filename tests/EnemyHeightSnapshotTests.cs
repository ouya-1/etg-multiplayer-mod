using System;

namespace EtgMultiplayer
{
    public static class EnemyHeightSnapshotTests
    {
        private const byte LegacyRevision = 151;
        private static int checks;

        private static void CheckWriter(int count)
        {
            var plugin = new EtgMultiplayerPlugin();
            for (int index = 0; index < count; index++) plugin.AddSnapshotActor(0x1234 + index, -1.5f, 0.001f);
            byte[] packet = plugin.BroadcastAndCapture();
            int last = 8 + (count - 1) * plugin.EnemySnapshotRecordSizeForTest;
            Check(packet[0] == 0x45 && packet[1] == 0x54 && packet[2] == 0x47 && packet[3] == 0x4d
                && packet[4] == 0x10 && packet[5] == 0 && packet[6] == count && packet[7] == 255, "root header");
            Check(packet[last] == 0x34 + count - 1 && packet[last + 1] == 0x12, "last id little endian");
            Check(packet[last + 2] == 0 && packet[last + 3] == 0x83 && packet[last + 4] == 0 && packet[last + 5] == 0x7d, "signed quantized xy clamped to -32000/+32000");
            Check(packet[last + 10] == 0x79 && packet[last + 11] == 0x56 && packet[last + 12] == 0x34 && packet[last + 13] == 0x12, "incremented sequence little endian");
            Check(packet[last + 14] == 0 && packet[last + 15] == 0 && packet[last + 16] == 0xc0 && packet[last + 17] == 0xbf, "signed height little endian");
            var counter = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
            for (int index = 0; index < 100; index++) plugin.BroadcastAndCapture();
            const int iterations = 1000;
            long before = counter();
            for (int index = 0; index < iterations; index++) packet = plugin.BroadcastAndCapture();
            long encoded = counter() - before;
            int length = packet.Length;
            before = counter();
            for (int index = 0; index < iterations; index++) packet = new byte[length];
            long payload = counter() - before;
            GC.KeepAlive(packet);
            Console.WriteLine("ROOT_WRITER records=" + count + " encoded=" + encoded + " payload=" + payload);
            Check(encoded == payload, "field writer allocations for " + count + " records");
        }

        private static void Check(bool value, string label)
        {
            checks++;
            if (!value) throw new Exception("FAIL " + label);
        }

        private static void CheckComplete(EtgMultiplayerPlugin plugin, byte[] packet, bool expected, string label)
        {
            Check(plugin.CompleteSnapshotForTest(packet) == expected, label);
        }

        public static int Main(string[] args)
        {
            try
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                if (args.Length > 0) { CheckWriter(int.Parse(args[0])); return 0; }
                CheckWriter(1);
                CheckWriter(plugin.EnemySnapshotChunkSizeForTest);
                Check(WireProtocol.Revision > 0, "protocol revision is present");
                Check(plugin.EnemySnapshotRecordSizeForTest == 32, "record includes body height, ordinary gun pose, clip rate and root time scale");
                Check(plugin.EnemySnapshotChunkSizeForTest ==
                    (WireProtocol.MaxInnerPayload - 8) / plugin.EnemySnapshotRecordSizeForTest,
                    "chunk cap derives from the record size");
                Check(8 + plugin.EnemySnapshotChunkSizeForTest * plugin.EnemySnapshotRecordSizeForTest
                    <= WireProtocol.MaxInnerPayload, "a full chunk fits the payload budget");

                plugin.AddSnapshotActor(17, 7f, 0.001f);
                byte[] host = plugin.BroadcastAndCapture();
                Check(host.Length == 40, "one host record builds to 40 bytes");
                Check(host[4] == 0x10 && host[6] == 1 && host[7] == WireProtocol.Revision,
                    "header carries opcode, count and revision");
                Check(BitConverter.ToSingle(host, 22) == 7f, "height float at record +14");
                CheckComplete(plugin, host, true, "host packet validates");

                int decoded;
                int invalid;
                int undefinedFlags;
                EnemySample[] hostSamples = plugin.DecodeSnapshot(host, out decoded, out invalid, out undefinedFlags);
                Check(decoded == 1 && invalid == 0 && undefinedFlags == 0, "host packet decodes one record");
                Check(hostSamples[0].height == 7f, "host height round-trips as 7");
                Check(host[30] == 0 && host[31] == 0 && host[32] == 0x6f && host[33] == 0x12 && host[34] == 0x83 && host[35] == 0x3a, "gun reserved bytes and little-endian 0.001f at record +24");
                var pendingRate = new EtgMultiplayerPlugin();
                pendingRate.QueuePendingForTest(host);
                Check(pendingRate.AdoptPendingForTest(17).clipFps == 0.001f && plugin.ApplyLiveForTest(hostSamples[0]).clipFps == 0.001f, "frozen rate survives pending and live paths");
                byte[] priorGunPacket = new byte[8 + 24];
                Array.Copy(host, priorGunPacket, priorGunPacket.Length);
                CheckComplete(plugin, priorGunPacket, false, "compat318 24-byte record rejected");

                plugin.AddSnapshotActor(18, 0f, 7.123456f);
                plugin.AddSnapshotActor(19, -1.5f);
                byte[] mixed = plugin.BroadcastAndCapture();
                Check(mixed.Length == 104, "three-record packet length");
                CheckComplete(plugin, mixed, true, "mixed packet validates");
                EnemySample[] samples = plugin.DecodeSnapshot(mixed, out decoded, out invalid, out undefinedFlags);
                Check(decoded == 3 && invalid == 0 && undefinedFlags == 0, "mixed packet decodes");
                Check(samples[0].height == 7f, "host height 7 in mixed packet");
                Check(samples[1].height == 0f, "ordinary enemy height 0");
                Check(samples[1].clipFps == 7.123456f && samples[2].clipFps == 10f, "float precision and stride preserved");
                Check(samples[2].height == -1.5f, "negative body height round-trips");

                EtgMultiplayerPlugin.EnemyState ordinarySpawn = plugin.SpawnWithoutPoseForTest();
                Check(ordinarySpawn.bodyHeight == 2.5f, "ordinary spawn keeps its nonzero prefab height");
                Check(ordinarySpawn.actor.sprite.HeightOffGround == 2.5f &&
                    ordinarySpawn.actor.sprite.depthUpdates == 0,
                    "spawn seed keeps the prefab height until the pose before the first depth write");
                ordinarySpawn.bodyHeight = samples[0].height;
                plugin.ApplyVisibilityForTest(ordinarySpawn);
                Check(ordinarySpawn.actor.sprite.HeightOffGround == 7f && ordinarySpawn.actor.sprite.depthUpdates == 1,
                    "first pose overrides the spawn seed and refreshes depth");

                byte[] legacy = new byte[8 + 16];
                legacy[4] = 0x10;
                legacy[6] = 1;
                legacy[7] = LegacyRevision;
                Array.Copy(mixed, 8, legacy, 8, 16);
                CheckComplete(plugin, legacy, false, "old 16-byte record rejected");
                legacy[7] = WireProtocol.Revision;
                CheckComplete(plugin, legacy, false, "old length under new revision rejected");
                byte[] oldRevision = (byte[])host.Clone();
                oldRevision[7] = LegacyRevision;
                CheckComplete(plugin, oldRevision, false, "new packet under old revision rejected");
                byte[] trailing = new byte[host.Length + 1];
                Array.Copy(host, trailing, host.Length);
                CheckComplete(plugin, trailing, false, "trailing byte rejected");
                byte[] countMismatch = (byte[])host.Clone();
                countMismatch[6] = 2;
                CheckComplete(plugin, countMismatch, false, "count beyond length rejected");

                byte[] nan = (byte[])host.Clone();
                Array.Copy(BitConverter.GetBytes(Single.NaN), 0, nan, 22, 4);
                plugin.DecodeSnapshot(nan, out decoded, out invalid, out undefinedFlags);
                Check(decoded == 0 && invalid == 1, "NaN height rejected at decode");
                byte[] infinity = (byte[])host.Clone();
                Array.Copy(BitConverter.GetBytes(Single.PositiveInfinity), 0, infinity, 22, 4);
                plugin.DecodeSnapshot(infinity, out decoded, out invalid, out undefinedFlags);
                Check(decoded == 0 && invalid == 1, "infinite height rejected at decode");

                var pendingReceiver = new EtgMultiplayerPlugin();
                EtgMultiplayerPlugin.EnemyState pending = pendingReceiver.QueuePendingForTest(host);
                Check(pendingReceiver.PendingHeightForTest(17) == 7f, "pending pose carries height before the definition");
                Check(pending.actor.sprite.HeightOffGround == 0f && pending.actor.sprite.depthUpdates == 0,
                    "pending height does not touch depth before the definition");
                pendingReceiver.AdoptPendingForTest(17);
                Check(pending.bodyHeight == 7f && pending.actor.sprite.HeightOffGround == 7f && pending.actor.sprite.depthUpdates == 1,
                    "pending spawn applies height and refreshes tk2d depth");

                EtgMultiplayerPlugin.EnemyState live = plugin.ApplyLiveForTest(samples[2]);
                Check(live.bodyHeight == -1.5f && live.actor.sprite.HeightOffGround == -1.5f
                    && live.actor.sprite.depthUpdates == 1,
                    "client replay restores negative height and depth");

                Console.WriteLine("ENEMY_HEIGHT_SNAPSHOT PASS checks=" + checks);
                return 0;
            }
            catch (Exception error)
            {
                Console.WriteLine(error.Message + " after " + checks + " checks");
                return 1;
            }
        }
    }
}
