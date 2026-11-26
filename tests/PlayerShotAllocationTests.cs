using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float a, float b) { x = a; y = b; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 zero { get { return new Vector2(); } }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float a, float b, float c) { x = a; y = b; z = c; }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte red, byte green, byte blue, byte alpha)
        { r = red; g = green; b = blue; a = alpha; }
    }
    public class GameObject { public bool destroyed; }
    public static class Object { public static void Destroy(GameObject value) { value.destroyed = true; } }
    public class tk2dBaseSprite { }
    public class tk2dSprite : tk2dBaseSprite { public GameObject gameObject = new GameObject(); }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static float Abs(float value) { return Math.Abs(value); } }
}

namespace EtgMultiplayer
{
    // #247 边界：收包路径模型续算引用 Projectile 类型（产品在 game 程序集）。
    public class Projectile { }
    public partial class EtgMultiplayerPlugin
    {
        private readonly Dictionary<ulong, PlayerShot> teammateShots = new Dictionary<ulong, PlayerShot>();
        private readonly HashSet<ulong> endedTeammateShots = new HashSet<ulong>();
        private readonly HashSet<uint> loggedEndedLatchIds = new HashSet<uint>();
        private long shotHeaderRejected, shotFrameRejected, playerShotSnapshotsReceived;
        private long shotEndedLatchDrops, shotStaleSequenceDrops, shotDescriptionDrops, shotCapacityDrops;
        private int casings;
        // #246：每 slot 源 offset 估计器（产品定义在 PlayerShots.cs，本离线夹具只需数组本身）。
        private readonly SourceOffsetEstimator[] playerShotSourceOffset = new SourceOffsetEstimator[MaxPeers + 1];
        // 产品 SampleArrivalTime 含队列延迟；离线夹具无队列，直接取 unscaledTime 以保持原断言期望。
        private float SampleArrivalTime() { return Time.unscaledTime; }
        // Lease.cs 全文参与编译：SourceClockDiagLog 需要的边界声明（产品定义在 Projectiles/Mod.cs）。
        private long projectileSnapshotShapeRejected;
        private void LogBoth(string message) { }
        private sealed class NetworkProjectile
        {
            public static int constructions;
            public uint id, sequence;
            // #246：0x77 记录带源采样时刻（ReadPlayerShotFrame 写入）。
            public uint sourceMillis;
            public ushort template, spriteId;
            public byte module, variant, kind, flags;
            public Vector3 position;
            public Vector2 velocity, scale;
            public float angle, lastPacket;
            public int owner;
            public NetworkProjectile() { constructions++; }
        }
        private sealed class PlayerShot
        {
            public static int constructions;
            public NetworkProjectile frame;
            public PlayerShotOwnerLease ownerLease;
            public tk2dSprite visual;
            public PlayerShotAfterImage afterImage;
            public float height, firstSeen, replayUntil;
            // #246：源采样时钟与位置历史（HandlePlayerShots 使用）；类型由 ProjectileMotion.cs 提供。
            public SourceSampleClock clock;
            public ProjectileMotionHistory motion;
            public Color32 color;
            public bool countedMissing;
            // #247：收端模型弹状态（UpdateTeammateShotModel 读取）。
            public bool modelEligible, modelLinear;
            public int modelSamples;
            public LinearShotModel model;
            public PlayerShot() { constructions++; }
        }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        // #247 边界：抽取的收包路径引用模型弹续算类型；本分配基线不编 PlayerShots.cs 末段，
        // 这里给最小声明（Legacy=true 即收包侧不进入模型续算，分配语义仍走真实 TTL/丢弃分支）。
        private static class PlayerShotModel
        {
            internal static readonly bool Legacy = true;
            internal static readonly bool Diag = false;
        }
        private struct LinearShotModel
        {
            internal float time, x, y, z, vx, vy;
            internal void Seed(float anchorTime, float px, float py, float pz, float pvx, float pvy)
            { time = anchorTime; x = px; y = py; z = pz; vx = pvx; vy = pvy; }
        }
        private const float PlayerShotModelKeepaliveSeconds = 0.25f;
        private long playerShotModelFramesRendered, playerShotModelCorrectionsApplied, playerShotModelDemotionsObserved;
        private static bool PlayerShotVelocityChanged(float vx, float vy, float ax, float ay) { return false; }
        private static bool PlayerShotModelEligible(NetworkProjectile identity, Projectile prefab, Projectile live) { return false; }
        private Projectile ResolvePlayerShotPrefab(NetworkProjectile frame) { return null; }
        private static ulong PlayerShotKey(int slot, uint id) { return ((ulong)slot << 32) | id; }
        private void ShotDropLog(string channel, string text) { }
        private void ShotMakeLog(bool sending, NetworkProjectile frame) { }
        private void SpawnRemoteFireCasing(PlayerShot shot) { casings++; }
        private static int checks, failures;
        private static void Check(bool passed, string name)
        {
            checks++;
            Console.WriteLine((passed ? "PASS " : "FAIL ") + name);
            if (!passed) failures++;
        }
        private static void Put(byte[] packet, int offset, uint value)
        {
            for (int i = 0; i < 4; i++) packet[offset + i] = (byte)(value >> (i * 8));
        }
        private static void Float(byte[] packet, int offset, float value)
        { Array.Copy(BitConverter.GetBytes(value), 0, packet, offset, 4); }
        private static byte[] Packet(int count, uint sequence)
        {
            byte[] packet = new byte[PlayerShotHeaderSize + count * PlayerShotRecordSize];
            Put(packet, 0, Magic);
            packet[4] = MsgPlayerShots; packet[5] = 1; packet[6] = (byte)count; packet[7] = ProtocolRevision;
            Put(packet, 8, sequence);
            Put(packet, 12, 4);
            Put(packet, 16, 11);
            for (int i = 0; i < count; i++)
            {
                int o = PlayerShotHeaderSize + i * PlayerShotRecordSize;
                Put(packet, o, (uint)(i + 1));
                packet[o + 4] = 38; packet[o + 6] = 2; packet[o + 7] = 3;
                packet[o + 8] = 1; packet[o + 9] = 15; packet[o + 10] = 19;
                for (int n = 0; n < 9; n++) Float(packet, o + 12 + n * 4, n + 1f);
                packet[o + 48] = 12; packet[o + 49] = 34; packet[o + 50] = 56; packet[o + 51] = 78;
            }
            return packet;
        }
        private static void AtomicChecks()
        {
            for (int n = 0; n < 9; n++)
                foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                    Time.unscaledTime = 10;
                    p.HandlePlayerShots(Packet(2, 1));
                    PlayerShot prior = p.teammateShots[PlayerShotKey(1, 1)];
                    byte[] packet = Packet(2, 2);
                    Float(packet, PlayerShotHeaderSize + 12, 123);
                    Float(packet, PlayerShotHeaderSize + PlayerShotRecordSize + 12 + n * 4, invalid);
                    Time.unscaledTime = 20;
                    Check(!p.HandlePlayerShots(packet) && p.teammateShots.Count == 2
                        && System.Object.ReferenceEquals(p.teammateShots[PlayerShotKey(1, 1)], prior)
                        && prior.frame.sequence == 1 && prior.frame.position.x == 1
                        && prior.frame.lastPacket == 10 && p.casings == 2 && p.playerShotSnapshotsReceived == 1,
                        "nonfinite late record is atomic " + n + " " + invalid);
                }
            foreach (string kind in new[] { "zero-id", "duplicate", "kind-low", "kind-high", "flags",
                "position", "velocity", "scale-x", "scale-y", "height" })
            {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                byte[] packet = Packet(20, 1);
                int o = PlayerShotHeaderSize + 19 * PlayerShotRecordSize;
                switch (kind)
                {
                    case "zero-id": Put(packet, o, 0); break;
                    case "duplicate": Put(packet, o, 1); break;
                    case "kind-low": packet[o + 8] = 0; break;
                    case "kind-high": packet[o + 8] = 3; break;
                    case "flags": packet[o + 9] = 16; break;
                    case "position": Float(packet, o + 12, 100001); break;
                    case "velocity": Float(packet, o + 24, 100001); break;
                    case "scale-x": Float(packet, o + 36, -101); break;
                    case "scale-y": Float(packet, o + 40, 101); break;
                    case "height": Float(packet, o + 44, -1001); break;
                }
                Check(!p.HandlePlayerShots(packet) && p.teammateShots.Count == 0 && p.casings == 0
                    && p.shotFrameRejected == 1 && p.playerShotSnapshotsReceived == 0,
                    "invalid final record rejects all " + kind);
            }
        }
        private static void LifecycleChecks()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Time.unscaledTime = 3;
            Check(p.HandlePlayerShots(Packet(20, uint.MaxValue)), "maximum packet accepted");
            PlayerShot first = p.teammateShots[PlayerShotKey(1, 1)];
            NetworkProjectile frame = first.frame;
            tk2dSprite visual = first.visual = new tk2dSprite();
            first.countedMissing = true;
            Check(frame.template == 38 && frame.module == 2 && frame.variant == 3 && frame.kind == 1
                && frame.flags == 15 && frame.spriteId == 19 && frame.position.x == 1 && frame.position.y == 2
                && frame.position.z == 3 && frame.velocity.x == 4 && frame.velocity.y == 5 && frame.angle == 6
                && frame.scale.x == 7 && frame.scale.y == 8 && first.height == 9
                && first.color.r == 12 && first.color.g == 34 && first.color.b == 56 && first.color.a == 78
                && frame.owner == 1 && p.casings == 20, "all wire fields decoded");
            byte[] newer = Packet(20, 1);
            Float(newer, PlayerShotHeaderSize + 12, 12);
            Float(newer, PlayerShotHeaderSize + 32, 90);
            Time.unscaledTime = 4;
            p.HandlePlayerShots(newer);
            PlayerShot current = p.teammateShots[PlayerShotKey(1, 1)];
            Check(current.frame.sequence == 1 && current.frame.position.x == 12 && current.frame.angle == 90
                && current.frame.lastPacket == 4, "sequence wrap updates values");
            Check(current.visual == visual && current.countedMissing && current.firstSeen == 3 && p.casings == 20,
                "updates preserve visual lifetime and do not eject again");
            Check(System.Object.ReferenceEquals(first, current) && System.Object.ReferenceEquals(frame, current.frame),
                "warm updates reuse shot and frame");
            Time.unscaledTime = 5;
            p.HandlePlayerShots(newer);
            p.HandlePlayerShots(Packet(20, uint.MaxValue));
            Check(current.frame.lastPacket == 4 && p.shotStaleSequenceDrops == 40, "duplicate and stale cannot refresh lifetime");
            foreach (int offset in new[] { 4, 6, 7, 8 })
            {
                byte[] changed = Packet(1, 2);
                changed[PlayerShotHeaderSize + offset]++;
                p.HandlePlayerShots(changed);
            }
            Check(current.frame.sequence == 1 && p.shotDescriptionDrops == 4, "descriptor changes cannot mutate live shot");
            ulong key = PlayerShotKey(1, 1);
            p.teammateShots.Remove(key); p.endedTeammateShots.Add(key);
            p.HandlePlayerShots(Packet(1, 3));
            Check(!p.teammateShots.ContainsKey(key) && p.shotEndedLatchDrops == 1, "ended shot cannot resurrect");
            p.teammateShots.Clear(); p.endedTeammateShots.Clear();
            p.HandlePlayerShots(Packet(1, 1));
            Check(p.teammateShots.Count == 1 && p.teammateShots[key].firstSeen == 5,
                "cleared namespace does not retain receive workspace");
            EtgMultiplayerPlugin capped = new EtgMultiplayerPlugin();
            byte[] one = Packet(1, 1);
            for (uint i = 1; i <= 1024; i++)
            { Put(one, PlayerShotHeaderSize, i); capped.HandlePlayerShots(one); }
            Put(one, PlayerShotHeaderSize, 1025); capped.HandlePlayerShots(one);
            Put(one, PlayerShotHeaderSize, 1); Put(one, 8, 2); Float(one, PlayerShotHeaderSize + 12, 17); capped.HandlePlayerShots(one);
            Check(capped.teammateShots.Count == 1024 && capped.shotCapacityDrops == 1 && capped.casings == 1024
                && capped.teammateShots[key].frame.position.x == 17, "capacity rejects only new ids");
            foreach (byte slot in new byte[] { 0, 4 })
            {
                one = Packet(1, 1); one[5] = slot;
                Check(!p.HandlePlayerShots(one), "host rejects self or invalid slot " + slot);
            }
            p.IsClient = true; p.mySlot = 1;
            one = Packet(1, 1);
            Check(!p.HandlePlayerShots(one), "client rejects own slot");
            one[5] = 0;
            Put(one, 16, 10); p.currentEnvelopeBinding = 10;
            Check(p.HandlePlayerShots(one) && p.teammateShots.ContainsKey(PlayerShotKey(0, 1)),
                "client accepts host and separates slot ids");
            Put(one, 8, 0);
            Check(!p.HandlePlayerShots(one), "zero sequence rejected");
        }
        private static void AllocationChecks()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            byte[] packet = Packet(20, 1);
            for (uint i = 1; i <= 200; i++) { Put(packet, 8, i); p.HandlePlayerShots(packet); }
            MethodInfo counter = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            Func<long> bytes = counter == null ? null : (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), counter);
            int shots = PlayerShot.constructions, frames = NetworkProjectile.constructions;
            long before = bytes == null ? 0 : bytes();
            for (uint i = 201; i <= 2200; i++) { Put(packet, 8, i); p.HandlePlayerShots(packet); }
            long allocated = bytes == null ? -1 : bytes() - before;
            Console.WriteLine("ALLOCATION iterations=2000 records=40000 bytes=" + allocated
                + " shots=" + (PlayerShot.constructions - shots) + " frames=" + (NetworkProjectile.constructions - frames));
            Check(PlayerShot.constructions == shots && NetworkProjectile.constructions == frames,
                "warm receive creates no shot objects");
            Check(bytes == null || allocated == 0, "warm receive allocates zero measured bytes");
        }
        public static int Main()
        {
            AtomicChecks(); LifecycleChecks(); AllocationChecks();
            Console.WriteLine("PLAYER-SHOT-ALLOCATION checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
