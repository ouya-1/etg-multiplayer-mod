using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 operator -(Vector3 left, Vector3 right)
        { return new Vector3 { x = left.x - right.x, y = left.y - right.y, z = left.z - right.z }; }
    }
    public struct Color { public float r, g, b, a; }
    public struct Color32
    {
        public byte r, g, b, a;
        public static implicit operator Color32(Color value)
        { return new Color32 { r = (byte)(value.r * 255), g = (byte)(value.g * 255), b = (byte)(value.b * 255), a = (byte)(value.a * 255) }; }
    }
    public sealed class Transform { public Vector3 position, lossyScale, eulerAngles; }
    public sealed class GameObject { public bool activeInHierarchy = true; }
    public sealed class Texture { public string name; }
    public sealed class Material
    {
        public bool hasCrack, hasOverride;
        public float charAmount, crackAmount;
        public Texture crackTexture;
        public Color crackColor, overrideColor;
        public bool HasProperty(string name) { return name == "_OverrideColor" ? hasOverride : hasCrack; }
        public float GetFloat(string name) { return name == "_CharAmount" ? charAmount : crackAmount; }
        public Color GetColor(string name) { return name == "_OverrideColor" ? overrideColor : crackColor; }
        public Texture GetTexture(string name) { return crackTexture; }
    }
    public sealed class Renderer
    {
        public bool enabled = true;
        public Material sharedMaterial = new Material();
        public Material material { get { return sharedMaterial; } }
    }
    public static class Time { public static float unscaledTime; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class AIActor { public readonly Transform transform = new Transform(); }
        private sealed class EnemyState { public AIActor actor; }
        private sealed class tk2dSpriteCollectionData { public string name; }
        private sealed class tk2dSprite { }
        private sealed class ReplaySpriteMesh { }
        private struct IntVector2 { }
        private sealed class tk2dBaseSprite
        {
            public tk2dSpriteCollectionData Collection;
            public readonly Transform transform = new Transform();
            public readonly GameObject gameObject = new GameObject();
            public readonly Renderer renderer = new Renderer();
            public bool FlipX, FlipY, IsPerpendicular;
            public int spriteId;
            public float HeightOffGround;
            public Color color;
        }
        private static class BraveTime { public static float ScaledTimeSinceStartup { get { return Time.unscaledTime; } } }
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const int BossId = 7;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, EnemyState> hostBossCandidates = new Dictionary<int, EnemyState>();
        private bool HasLiveBosses { get { return hostBossCandidates.Count != 0; } }
        private bool IsClient, capture, tombstoned;
        private bool hosting = true, sessionStarted = true, sendReady = true;
        private int packets, bytes, encodes;
        private readonly List<byte[]> sent = new List<byte[]>();
        private static int checks;

        private bool IsEnemyTombstoned(int id) { return tombstoned; }
        private static bool HasMirroredBossChildren(AIActor actor) { return actor != null; }
        private BossChildren GetBossChildren(int id, AIActor actor) { return bossChildren[id]; }
        private void BroadcastBossDeathView(int id, BossChildrenRetirement retirement) { }
        private void PruneBossChildren() { }
        private bool BroadcastWorldPacket(byte[] packet)
        {
            if (!sendReady) return false;
            packets++;
            bytes += packet.Length;
            if (capture) sent.Add(packet);
            return true;
        }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("FAIL " + name);
        }

        private tk2dBaseSprite Populate(int count)
        {
            var actor = new AIActor();
            var state = new EnemyState { actor = actor };
            enemyStates[BossId] = hostBossCandidates[BossId] = state;
            var children = new BossChildren { actor = actor };
            bossChildren[BossId] = children;
            var collection = new tk2dSpriteCollectionData { name = "pose" };
            for (int index = 1; index <= count; index++)
            {
                var sprite = new tk2dBaseSprite { spriteId = index * 3, Collection = collection,
                    HeightOffGround = -1.25f, FlipX = true, FlipY = true, IsPerpendicular = true,
                    color = new Color { r = 1f, g = 0.5f, b = 0.25f, a = 1f } };
                sprite.transform.position = new Vector3 { x = index, y = 3f, z = -2f };
                sprite.transform.lossyScale = new Vector3 { x = 0.75f, y = 1.5f };
                sprite.transform.eulerAngles = new Vector3 { z = 90f };
                Material material = sprite.renderer.sharedMaterial;
                material.hasCrack = index == 1;
                material.charAmount = 0.5f; material.crackAmount = 50000f;
                material.crackTexture = new Texture { name = "cracks" };
                material.crackColor = new Color { r = 1f, g = 2f, b = 3f, a = 4f };
                material.hasOverride = index == count;
                material.overrideColor = new Color { r = 1f, a = 0.75f };
                children.parts.Add((uint)index, new BossChildView { source = sprite, key = (uint)index, roarDummy = index == count });
            }
            return children.parts[1u].source;
        }

        private void Tick(float now) { Time.unscaledTime = now; BroadcastBossChildren(); }
        private void Deliver(byte[] packet)
        {
            if (BossChildrenWire.ValidRange(packet, 0, packet.Length, WireProtocol.Revision)) HandleBossChildren(packet);
        }
        private static uint Sequence(byte[] packet) { return BitConverter.ToUInt32(packet, 8); }

        private static void ReplayCases(bool baseline, string corpus)
        {
            var host = new EtgMultiplayerPlugin { capture = true };
            var initial = host.Populate(16);
            host.Tick(0f);
            Check(host.sent.Count == 2, "first pose fragments");
            byte[] head = host.sent[0], tail = host.sent[1];
            using (var stream = File.Open(corpus, baseline ? FileMode.Create : FileMode.Open))
            {
                foreach (byte[] chunk in host.sent)
                    if (baseline) stream.Write(chunk, 0, chunk.Length);
                    else for (int index = 0; index < chunk.Length; index++)
                        Check(stream.ReadByte() == chunk[index], "first frame matches db9d91da wire bytes");
                if (!baseline) Check(stream.ReadByte() == -1, "reference packet length");
            }
            var client = new EtgMultiplayerPlugin { IsClient = true };
            client.Deliver(tail);
            Check(client.bossChildrenFrames[BossId].packet == null, "tail alone cannot publish");
            client.Deliver(head);
            byte[] retained = client.bossChildrenFrames[BossId].packet;
            Check(retained != null && retained[6] == 16 && BitConverter.ToSingle(retained, retained.Length - 4) == 0.75f,
                "reverse fragments publish override");
            if (baseline) return;

            host.Tick(0.0625f);
            Check(host.sent.Count == 2 && host.encodes == 1, "unchanged tick neither sends nor encodes");
            host.Tick(0.5f);
            Check(host.sent.Count == 4 && host.encodes == 1 && Sequence(host.sent[2]) == 2, "repeat only refreshes sequence");
            Check(Sequence(head) == 1 && Sequence(tail) == 1 && !ReferenceEquals(head, host.sent[2]), "retained reset datagrams immutable");

            var late = new EtgMultiplayerPlugin { IsClient = true };
            late.Deliver(host.sent[3]);
            host.Tick(1f);
            Check(host.sent.Count == 6 && Sequence(host.sent[4]) == 3, "second repeat scheduled after one missed round");
            late.Deliver(host.sent[5]); late.Deliver(host.sent[4]);
            client.Deliver(host.sent[4]); client.Deliver(host.sent[5]);
            Check(late.bossChildrenFrames[BossId].sequence == 3 && client.bossChildrenFrames[BossId].sequence == 3,
                "late join and already-present peer converge after missed round");
            Check(Sequence(retained) == 1 && retained[6] == 16, "reused pending storage never overwrites published frame");

            initial.renderer.sharedMaterial.hasCrack = false;
            host.sendReady = false;
            host.Tick(1.125f);
            Check(host.sent.Count == 6 && host.encodes == 2, "changed material encoded while send gate closed");
            host.sendReady = true;
            host.Tick(1.1875f);
            Check(host.sent.Count == 8 && host.encodes == 2 && host.sent[6][BossChildrenWire.HeaderSize + 11] == 0,
                "gate recovery sends cached changed pose immediately");
            for (int index = 44; index < BossChildrenWire.RecordSize; index++)
                Check(host.sent[6][BossChildrenWire.HeaderSize + index] == 0, "scratch resets removed material bytes");

            AIActor actor = host.hostBossCandidates[BossId].actor;
            host.hostBossCandidates.Clear();
            host.bossChildrenRetirements[BossId] = new BossChildrenRetirement { actor = actor,
                lifetime = new BossPresentationLifetime(false, 1.25f, 1.25f) };
            client.tombstoned = true;
            var lifetime = new BossPresentationLifetime(true, 1.25f, 1.25f);
            client.bossChildrenRetirements[BossId] = new BossChildrenRetirement { lifetime = lifetime };
            for (int round = 0; round < 6; round++)
            {
                int begin = host.sent.Count;
                host.Tick(1.75f + round * 0.5f);
                Check(host.sent.Count == begin + 2, "retiring pose repeats without live boss gate");
                if (round != 2) { client.Deliver(host.sent[begin]); client.Deliver(host.sent[begin + 1]); }
            }
            Check(!lifetime.Finished(4.375f, 4.375f) && host.encodes == 2, "fresh repeat sequence extends retirement across lost round");
            host.bossChildrenRetirements[BossId].actor = null;
            int terminal = host.sent.Count;
            host.Tick(4.375f);
            host.Tick(4.875f);
            Check(host.sent.Count == terminal + 2 && host.encodes == 3, "terminal immediate and repeated without re-encode");
            client.Deliver(host.sent[terminal + 1]);
            Check(lifetime.Ended && client.bossChildrenFrames[BossId].packet[6] == 0, "terminal resends after whole first attempt lost");
        }

        private static void Measure(bool baseline, int changeEvery, string label, Func<long> allocated)
        {
            const int samples = 20000;
            var host = new EtgMultiplayerPlugin();
            tk2dBaseSprite sprite = host.Populate(32);
            for (int tick = -120; tick < 0; tick++) host.Tick(tick / 20f);
            host.packets = host.bytes = host.encodes = 0;
            long start = allocated();
            for (int tick = 0; tick < samples; tick++)
            {
                if (changeEvery > 0 && tick % changeEvery == 0) sprite.FlipX = !sprite.FlipX;
                host.Tick(tick / 20f);
            }
            long delta = allocated() - start;
            Console.WriteLine("BOSS_CHILDREN_METRIC scenario={0} samples={1} packets={2} payloadBytes={3} encodes={4} allocBytes={5}",
                label, samples, host.packets, host.bytes, host.encodes, delta);
            Check(baseline ? host.packets == samples * 3 && host.encodes == samples
                : host.packets < samples && host.packets > 0 && host.encodes == (changeEvery == 0 ? 0 : samples / changeEvery),
                label + " cadence and encode count");
        }

        private static void MeasureAssembly(Func<long> allocated)
        {
            const int samples = 12000;
            var host = new EtgMultiplayerPlugin { capture = true };
            host.Populate(32);
            host.Tick(0f);
            byte[][] input = host.sent.ToArray();
            var client = new EtgMultiplayerPlugin { IsClient = true };
            for (int tick = 1; tick <= 480; tick++) client.DeliverReversed(input, (uint)tick);
            long start = allocated();
            for (int tick = 481; tick < 481 + samples; tick++) client.DeliverReversed(input, (uint)tick);
            long delta = allocated() - start;
            Check(client.bossChildrenFrames[BossId].sequence == 480 + samples, "reverse-fragment pressure converges");
            int bytesPerFrame = input[0].Length + input[1].Length + input[2].Length;
            Console.WriteLine("BOSS_CHILDREN_METRIC scenario=receive-assembly samples={0} packets={1} payloadBytes={2} encodes=0 allocBytes={3}",
                samples, samples * input.Length, samples * bytesPerFrame, delta);
        }

        private void DeliverReversed(byte[][] input, uint sequence)
        {
            for (int index = input.Length - 1; index >= 0; index--)
            {
                byte[] packet = input[index];
                ProjectileWire.WriteUInt32(packet, 8, sequence);
                Deliver(packet);
            }
        }

        public static void Main(string[] args)
        {
            bool baseline = args[0] == "baseline";
            var method = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            var allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), method);
            ReplayCases(baseline, args[1]);
            Measure(baseline, 0, "stable", allocated);
            Measure(baseline, 40, "change-every-2s", allocated);
            MeasureAssembly(allocated);
            Console.WriteLine("BOSS_CHILDREN_REPLAY_2097 PASS checks=" + checks);
        }
    }
}
