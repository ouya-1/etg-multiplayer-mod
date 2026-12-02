using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic = 0x4D475445; public const int MaxInnerPayload = 1164; public const byte Revision = 255; }

    internal partial class EtgMultiplayerPlugin
    {
        struct IntVector2
        {
            public int x, y;
            public static bool operator ==(IntVector2 left, IntVector2 right) { return left.x == right.x && left.y == right.y; }
            public static bool operator !=(IntVector2 left, IntVector2 right) { return !(left == right); }
            public override bool Equals(object value) { return value is IntVector2 && this == (IntVector2)value; }
            public override int GetHashCode() { return x ^ y; }
        }
        struct Vector2 { public float x, y; }
        struct Vector3 { public float x, y, z; }
        struct Color { public float r, g, b, a; }
        static class EnemyDeathProfiles { public const int WireRecordSize = DeathStreamWire.DeathRecordSize; }
        struct EnemyDeathDescriptor
        {
            public int id;
            public byte angle, cause, category, flags, corpsePolicy, causeFlags, variant, tintFlags;
            public Color deathTint;
        }
        static class Mathf
        {
            public static int RoundToInt(float x) { return (int)Math.Round(x); }
            public static int Clamp(int x, int min, int max) { return Math.Min(max, Math.Max(min, x)); }
        }
        private const byte MsgEnemyDeath = DeathStreamWire.MsgEnemyDeath;
        sealed class GameManager
        {
            public static bool HasInstance = true;
            public static GameManager Instance = new GameManager();
            public bool IsPaused;
            public CameraController MainCameraController = new CameraController();
        }
        sealed class CameraController
        {
            public bool LockToRoom, ManualControl = true;
        }
        static class SilencerInstance { public static float? s_MaxRadiusLimiter; }
        private bool hostBossPitTilesBlocked;
        private IntVector2 hostBossPitTilesRoom;
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = 255;
        private uint bossSequence;
        private long enemyFormSent, deathDropSent, deathDropDropped;
        private readonly List<EnemyFormWire.Record> enemyFormBatch = new List<EnemyFormWire.Record>();
        private readonly List<EnemyDeathDropWire.Record> deathDropBatch = new List<EnemyDeathDropWire.Record>();
        private Func<byte[], bool> sending;
        private byte[] last;
        private bool BroadcastWorldPacket(byte[] packet) { last = packet; return sending == null || sending(packet); }

        private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
        private void CheckQueues()
        {
            var drop = new EnemyDeathDropWire.Record { id = 1 };
            for (int index = 0; index < 9; index++) deathDropBatch.Add(drop);
            int calls = 0;
            sending = delegate(byte[] packet) {
                if (++calls == 1)
                {
                    drop.id = 2;
                    deathDropBatch[8] = drop;
                    deathDropBatch.Add(drop);
                    return true;
                }
                Check(packet[5] == 1 && BitConverter.ToUInt16(packet, 8) == 1, "outer batch lost its frozen tail");
                return false;
            };
            FlushDeathDropBatch();
            Check(calls == 2 && deathDropSent == 8 && deathDropDropped == 1 && deathDropBatch.Count == 2, "partial send must retain failed suffix and append");
            sending = null;
            FlushDeathDropBatch();
            Check(last[5] == 2 && BitConverter.ToUInt16(last, 8) == 2 && deathDropBatch.Count == 0, "retry must use current queue");

            var form = new EnemyFormWire.Record { id = 1, adapter = EnemyFormWire.AdapterShelleton, seq = 1 };
            enemyFormBatch.Add(form);
            sending = delegate(byte[] outer) {
                sending = null;
                form.id = 2;
                enemyFormBatch.Add(form);
                FlushEnemyForm();
                Check(outer[5] == 1 && last[5] == 2 && BitConverter.ToUInt16(last, 16) == 2, "nested form flush mixed packet ownership");
                return true;
            };
            FlushEnemyForm();
            Check(enemyFormSent == 3 && enemyFormBatch.Count == 0, "nested form flush accounting");
            enemyFormBatch.Add(form);
            sending = delegate { return false; };
            FlushEnemyForm();
            Check(enemyFormSent == 3 && enemyFormBatch.Count == 0, "form failure clears current sampling batch");
            sending = null;
        }

        private static void Measure(string label, Action send)
        {
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            for (int index = 0; index < 64; index++) send();
            long start = allocated();
            for (int index = 0; index < 1024; index++) send();
            long bytes = allocated() - start;
            Console.WriteLine("ALLOC " + label + " " + bytes / 1024);
        }

        private void Run()
        {
            CheckQueues();
            var forms = new EnemyFormWire.Record[64];
            for (int index = 0; index < forms.Length; index++) forms[index] = new EnemyFormWire.Record { adapter = EnemyFormWire.AdapterShelleton, seq = 1 };
            var drops = new EnemyDeathDropWire.Record[8];
            var shards = new List<EnemyShardBurstRecord>();
            for (int index = 0; index < 16; index++) shards.Add(new EnemyShardBurstRecord());
            var frames = new List<BossFrame>();
            Measure("form64", delegate { enemyFormBatch.AddRange(forms); FlushEnemyForm(); });
            Measure("death8", delegate { deathDropBatch.AddRange(drops); FlushDeathDropBatch(); });
            var deaths = new List<EnemyDeathDescriptor>();
            for (int index = 0; index < 9; index++) deaths.Add(new EnemyDeathDescriptor { id = 1000 + index, deathTint = new Color { a = 1 } });
            Measure("terminal8", delegate { last = BuildEnemyDeathPacket(deaths, 1, 8, 0x89ABCDEFu); });
            Check(last.Length == 124 && last[4] == 0x1A && last[6] == 8 && BitConverter.ToUInt16(last, 8) == 1001
                && BitConverter.ToUInt16(last, 106) == 1008 && last[119] == 255 && BitConverter.ToUInt32(last, 120) == 0x89ABCDEFu, "death record slice and stream sequence");
            Measure("shard16", delegate { last = BuildEnemyShardBurstPacket(255, shards, 0, shards.Count); });
            Measure("boss0", delegate { SendBoss(frames); });
            Check(last.Length == 12 && last[6] == 0, "empty boss state");
            var frame = new BossFrame { id = 65534, flags = 7, phase = 4, room = new IntVector2 { x = -2, y = 3 },
                health = 8, maximum = 12, camera = new Vector2 { x = 16, y = 20 }, height = 24, scale = 28,
                spriteOffset = new Vector2 { x = 32, y = 36 }, introSprite = -40, introPosition = new Vector3 { x = 44, y = 48, z = 52 },
                gunSprite = -56, introHeight = 60, shadowPosition = new Vector2 { x = 64, y = 68 }, shadowSprite = -72,
                shadowHeight = 76, zoomTarget = 80, zoomCurrent = 84, color = new Color { r = 88, g = 92, b = 96, a = 100 } };
            frames.Add(frame);
            Measure("boss1", delegate { SendBoss(frames); });
            frames.Add(new BossFrame { id = 17 });
            uint previous = bossSequence;
            SendBoss(frames);
            Check(last.Length == 220 && BitConverter.ToUInt32(last, 0) == Magic && last[4] == 0x70 && last[5] == BossPacketFlagHostManualCamera && last[6] == 2 && last[7] == 255 && BitConverter.ToUInt32(last, 8) == previous + 1, "boss header and sequence");
            Check(BitConverter.ToUInt16(last, 12) == 65534 && last[14] == 7 && last[15] == 4 && BitConverter.ToInt16(last, 16) == -2 && BitConverter.ToInt16(last, 18) == 3 && BitConverter.ToUInt16(last, 116) == 17, "boss id flags phase room and stride");
            for (int offset = 8; offset < BossRecordSize; offset += 4)
                if (offset == 40 || offset == 56 || offset == 72) Check(BitConverter.ToInt32(last, 12 + offset) == -offset, "boss signed sprite " + offset);
                else Check(BitConverter.ToSingle(last, 12 + offset) == offset, "boss float " + offset);
        }
        public static void Main() { new EtgMultiplayerPlugin().Run(); }
    }
}
