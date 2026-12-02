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
        public static Vector2 one { get { return new Vector2(1f, 1f); } }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float a, float b, float c) { x = a; y = b; z = c; }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static Vector3 zero { get { return new Vector3(); } }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte red, byte green, byte blue, byte alpha)
        { r = red; g = green; b = blue; a = alpha; }
    }
    public class GameObject
    {
        public bool destroyed, activeSelf = true;
        public void SetActive(bool active) { activeSelf = active; }
    }
    public static class Object { public static void Destroy(GameObject value) { value.destroyed = true; } }
    public struct Quaternion { public float x, y, z, w; }
    public class Transform { public Quaternion rotation; public Vector3 lossyScale; }
    public class Renderer { public bool enabled = true; }
    public class tk2dBaseSprite
    {
        public bool IsPerpendicular;
        public Transform transform = new Transform();
        public Renderer renderer = new Renderer();
    }
    public class tk2dSprite : tk2dBaseSprite { public GameObject gameObject = new GameObject(); }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
    }
}

namespace EtgMultiplayer
{
    // #247 边界：收包路径模型续算引用 Projectile 类型（产品在 game 程序集）。
    public class Projectile { }
    public enum CoreDamageTypes { None }
    internal sealed class CompatPickupWireMap
    {
        internal int FromWirePickupId(int wireId, bool gun) { return gun && (wireId == 38 || wireId == 39) ? wireId : -1; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private readonly Dictionary<ulong, PlayerShot> teammateShots = new Dictionary<ulong, PlayerShot>();
        private readonly HashSet<ulong> endedTeammateShots = new HashSet<ulong>();
        private readonly HashSet<uint> loggedEndedLatchIds = new HashSet<uint>();
        private long shotHeaderRejected, shotFrameRejected, playerShotSnapshotsReceived;
        private long shotEndedLatchDrops, shotStaleSequenceDrops, shotDescriptionDrops, shotCapacityDrops;
        private int casings, authoritativeShots, shotEndArrivalLogs;
        private ulong friendlyFireEndedKey;
        private float replicaPresentationTime = -1f;
        private readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        private static readonly Projectile linearPrefab = new Projectile();
        // 产品 SampleArrivalTime 含队列延迟；离线夹具无队列，直接取 unscaledTime 以保持原断言期望。
        private float SampleArrivalTime() { return Time.unscaledTime; }
        // Lease.cs 全文参与编译：SourceClockDiagLog 需要的边界声明（产品定义在 Projectiles/Mod.cs）。
        private long projectileSnapshotShapeRejected;
        private bool verboseLogs;
        private void LogBoth(string message) { }
        private sealed class NetworkProjectile
        {
            public static int constructions;
            public uint id, sequence;
            // #246：0x77 记录带源采样时刻（ReadPlayerShotFrame 写入）。
            public uint sourceMillis;
            public ushort template, spriteId;
            public byte module, variant, kind, flags;
            public Projectile projectile;
            public Vector3 position;
            public Vector2 velocity, scale;
            public float angle, lastPacket, silence, damage, receivedAt, createdAt;
            public int owner, silenceFrame, clockCalibration;
            public CoreDamageTypes damageTypes;
            public NetworkProjectile() { constructions++; }
        }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private long playerShotModelFramesRendered, playerShotModelCorrectionsApplied, playerShotModelDemotionsObserved;
        private static bool PlayerShotModelEligible(NetworkProjectile identity, Projectile prefab, Projectile live) { return prefab == linearPrefab; }
        private Projectile ResolvePlayerShotPrefab(NetworkProjectile frame) { return frame.template == 38 && frame.kind == 1 ? linearPrefab : null; }
        private void ShotDropLog(string channel, string text) { }
        private void ShotMakeLog(bool sending, NetworkProjectile frame) { }
        private void NoteTeammateAuthoritativeShot(int slot, PlayerShot shot) { authoritativeShots++; }
        private void ChallengeFriendlyFireVisualEnded(ulong key) { friendlyFireEndedKey = key; }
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
            Put(packet, PlayerShotSourceOffset, SourceClock.ToMillis(Time.unscaledTime));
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
        private static byte[] EndPacket(uint id)
        {
            byte[] packet = new byte[PlayerShotHeaderSize + 4];
            Array.Copy(Packet(1, 1), packet, PlayerShotHeaderSize);
            packet[4] = MsgPlayerShotEnds;
            Put(packet, PlayerShotHeaderSize, id);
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
                    case "kind-high": packet[o + 8] = 4; break;
                    case "flags": packet[o + 9] = 0x40; break;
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
        private static void ShellChecks()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            const int record = PlayerShotHeaderSize;
            byte[] packet = Packet(1, 1);
            packet[record + 9] = 0x20;
            Check(!plugin.HandlePlayerShots(packet) && plugin.teammateShots.Count == 0,
                "charged art is not a valid flag for authoritative shots");
            packet[record + 9] = 0x1f;
            Check(plugin.HandlePlayerShots(packet) && plugin.teammateShots[PlayerShotKey(1, 1)].frame.flags == 0x1f,
                "terminal replay flag is accepted and preserved");
            Put(packet, record, 2);
            packet[record + 8] = 3;
            packet[record + 9] = 0x30;
            bool hinted = plugin.HandlePlayerShots(packet);
            PlayerShot shell;
            Check(hinted && plugin.teammateShots.TryGetValue(PlayerShotKey(1, 2), out shell)
                && shell.shell && shell.frame.kind == 2 && shell.frame.flags == 0x10
                && plugin.casings == 1 && plugin.authoritativeShots == 1,
                "hinted shell decodes charged art without authoritative effects");
            Put(packet, record, 3);
            packet[record + 4] = 0xff; packet[record + 5] = 0xff;
            packet[record + 9] = 0;
            Check(!plugin.HandlePlayerShots(packet) && plugin.teammateShots.Count == 2,
                "neutral shell rejects nonzero module or variant");
            packet[record + 6] = 0; packet[record + 7] = 0;
            bool neutral = plugin.HandlePlayerShots(packet);
            Check(neutral && plugin.teammateShots.TryGetValue(PlayerShotKey(1, 3), out shell)
                && shell.shell && shell.frame.kind == 3 && shell.frame.template == ushort.MaxValue
                && plugin.casings == 1 && plugin.authoritativeShots == 1,
                "neutral shell accepts sentinel template without authoritative effects");
        }
        private static void LifecycleChecks()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Time.unscaledTime = 3;
            byte[] oldest = Packet(20, uint.MaxValue);
            Check(p.HandlePlayerShots(oldest), "maximum packet accepted");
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
            Time.unscaledTime = 4;
            byte[] newer = Packet(20, 1);
            Float(newer, PlayerShotHeaderSize + 12, 12);
            Float(newer, PlayerShotHeaderSize + 32, 90);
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
            p.HandlePlayerShots(oldest);
            Check(current.frame.lastPacket == 4 && p.shotStaleSequenceDrops == 40, "duplicate and stale cannot refresh lifetime");
            foreach (int offset in new[] { 4, 6, 7, 8 })
            {
                byte[] changed = Packet(1, 2);
                changed[PlayerShotHeaderSize + offset]++;
                p.HandlePlayerShots(changed);
            }
            Check(current.frame.sequence == 1 && p.shotDescriptionDrops == 4, "descriptor changes cannot mutate live shot");
            ulong key = PlayerShotKey(1, 1);
            ReplaySpriteMesh mesh = first.mesh;
            first.trailZonePrefab = visual.gameObject;
            first.modelBounceReanchors = 3;
            first.visualPrimed = true;
            Check(p.HandlePlayerShotEnds(EndPacket(1)) && p.friendlyFireEndedKey == key && p.teammateShotsEnded == 1
                && !visual.gameObject.activeSelf && !visual.renderer.enabled && !visual.gameObject.destroyed,
                "retirement notifies gameplay and parks the normal visual");
            p.HandlePlayerShots(Packet(1, 3));
            Check(!p.teammateShots.ContainsKey(key) && p.shotEndedLatchDrops == 1, "ended shot cannot resurrect");
            byte[] reusedPacket = Packet(1, 3);
            Put(reusedPacket, PlayerShotHeaderSize, 21);
            bool reused = p.HandlePlayerShots(reusedPacket);
            PlayerShot borrowed;
            Check(reused && p.teammateShots.TryGetValue(PlayerShotKey(1, 21), out borrowed)
                && System.Object.ReferenceEquals(borrowed, first) && System.Object.ReferenceEquals(borrowed.frame, frame)
                && System.Object.ReferenceEquals(borrowed.mesh, mesh) && borrowed.visual == null && !borrowed.countedMissing
                && !borrowed.visualPrimed && borrowed.trailZonePrefab == null && borrowed.firstSeen == 5
                && borrowed.motion.Count == 1 && borrowed.modelSamples == 1 && borrowed.modelBounceReanchors == 0
                && p.teammateShotPoolHits == 1 && p.teammateShotPoolMisses == 20,
                "retired state and frame reused with no prior lifetime");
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
            MethodInfo counter = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            if (counter == null) throw new PlatformNotSupportedException("The allocation gate requires a thread allocation counter.");
            Func<long> bytes = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), counter);
            for (uint i = 1; i <= 200; i++) ReceiveAllocationSample(p, packet, i);
            int shots = PlayerShot.constructions, frames = NetworkProjectile.constructions;
            long before = bytes();
            for (uint i = 201; i <= 2200; i++) ReceiveAllocationSample(p, packet, i);
            long allocated = bytes() - before;
            Console.WriteLine("ALLOCATION iterations=2000 records=40000 bytes=" + allocated
                + " shots=" + (PlayerShot.constructions - shots) + " frames=" + (NetworkProjectile.constructions - frames));
            Check(PlayerShot.constructions == shots && NetworkProjectile.constructions == frames,
                "warm receive creates no shot objects");
            Check(allocated == 0, "warm receive allocates zero measured bytes");
            PlayerShot last = p.teammateShots[PlayerShotKey(1, 20)];
            Check(p.playerShotSnapshotsReceived == 2200 && p.teammateShots.Count == 20
                && last.frame.sequence == 2200 && last.modelLinear && last.modelSamples == 2200
                && p.playerShotSourceOffset[1].Confident,
                "allocation sample accepts all packets with current source clock and linear model");
        }
        private static void ReceiveAllocationSample(EtgMultiplayerPlugin plugin, byte[] packet, uint sequence)
        {
            uint sourceMillis = sequence * 50;
            Time.unscaledTime = sourceMillis / 1000f;
            Put(packet, 8, sequence);
            Put(packet, PlayerShotSourceOffset, sourceMillis);
            plugin.HandlePlayerShots(packet);
        }
        public static int Main()
        {
            AtomicChecks(); ShellChecks(); LifecycleChecks(); AllocationChecks();
            Console.WriteLine("PLAYER-SHOT-ALLOCATION checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
