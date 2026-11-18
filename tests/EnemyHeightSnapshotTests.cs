using System;

namespace EtgMultiplayer
{
    public static class EnemyHeightSnapshotTests
    {
        private const byte LegacyRevision = 151;
        private static int checks;

        private static void Check(bool value, string label)
        {
            checks++;
            if (!value) throw new Exception("FAIL " + label);
        }

        private static void CheckComplete(EtgMultiplayerPlugin plugin, byte[] packet, bool expected, string label)
        {
            Check(plugin.CompleteSnapshotForTest(packet) == expected, label);
        }

        public static int Main()
        {
            try
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Check(WireProtocol.Revision > 0, "protocol revision is present");
                Check(plugin.EnemySnapshotRecordSizeForTest == 24, "record includes body height and ordinary gun pose");
                Check(plugin.EnemySnapshotChunkSizeForTest ==
                    (WireProtocol.MaxInnerPayload - 8) / plugin.EnemySnapshotRecordSizeForTest,
                    "chunk cap derives from the record size");
                Check(8 + plugin.EnemySnapshotChunkSizeForTest * plugin.EnemySnapshotRecordSizeForTest
                    <= WireProtocol.MaxInnerPayload, "a full chunk fits the payload budget");

                plugin.AddSnapshotActor(17, 7f);
                byte[] host = plugin.BroadcastAndCapture();
                Check(host.Length == 32, "one host record builds to 32 bytes");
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

                plugin.AddSnapshotActor(18, 0f);
                plugin.AddSnapshotActor(19, -1.5f);
                byte[] mixed = plugin.BroadcastAndCapture();
                Check(mixed.Length == 80, "three-record packet length");
                CheckComplete(plugin, mixed, true, "mixed packet validates");
                EnemySample[] samples = plugin.DecodeSnapshot(mixed, out decoded, out invalid, out undefinedFlags);
                Check(decoded == 3 && invalid == 0 && undefinedFlags == 0, "mixed packet decodes");
                Check(samples[0].height == 7f, "host height 7 in mixed packet");
                Check(samples[1].height == 0f, "ordinary enemy height 0");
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

                EtgMultiplayerPlugin.EnemyState pending = plugin.AdoptPendingForTest(hostSamples[0]);
                Check(pending.bodyHeight == 7f, "pending pose carries height before the definition");
                Check(pending.actor.sprite.HeightOffGround == 0f && pending.actor.sprite.depthUpdates == 0,
                    "pending height does not touch depth before the definition");
                plugin.ApplyVisibilityForTest(pending);
                Check(pending.actor.sprite.HeightOffGround == 7f && pending.actor.sprite.depthUpdates == 1,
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
