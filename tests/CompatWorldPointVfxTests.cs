using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;

// 轻量离线 CLR 桩类型，用于在不启动 Unity 实机的情况下直接编译并测试真实产品源码
// `src/EtgMultiplayerCompatWorldPointVfx.cs`（严格 /langversion:5）。
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }

    public struct Quaternion
    {
        public float x, y, z, w;
        public static Quaternion Euler(float x, float y, float z)
        {
            Quaternion q = new Quaternion();
            q.x = x;
            q.y = y;
            q.z = z;
            q.w = 1f;
            return q;
        }
    }

    public class Object
    {
    }

    public class GameObject : Object
    {
        public string name;
        public GameObject(string name) { this.name = name; }
    }
}

namespace HarmonyLib
{
    public class HarmonyMethod
    {
        public Type DeclaringType;
        public string MethodName;
        public HarmonyMethod(Type declaringType, string methodName)
        {
            DeclaringType = declaringType;
            MethodName = methodName;
        }
    }

    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] parameters)
        {
            return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance,
                null, parameters, null);
        }
    }

    public class Harmony
    {
        public readonly List<MethodInfo> PatchedTargets = new List<MethodInfo>();
        public readonly List<HarmonyMethod> Postfixes = new List<HarmonyMethod>();

        public void Patch(MethodInfo original, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
        {
            PatchedTargets.Add(original);
            if (postfix != null) Postfixes.Add(postfix);
        }
    }
}

public static class LootEngine
{
    public static void DoDefaultItemPoof(UnityEngine.Vector2 worldPosition, bool ignoreTimeScale, bool muteAudio)
    {
    }
}

public static class ResourceCache
{
    public static readonly Dictionary<string, object> Resources = new Dictionary<string, object>(StringComparer.Ordinal);
    public static int AcquireCalls;
    public static string LastAcquirePath;

    public static object Acquire(string path)
    {
        AcquireCalls++;
        LastAcquirePath = path;
        object obj;
        return Resources.TryGetValue(path, out obj) ? obj : null;
    }
}

public static class SpawnManager
{
    public struct SpawnCall
    {
        public UnityEngine.GameObject Prefab;
        public UnityEngine.Vector3 Position;
        public UnityEngine.Quaternion Rotation;
    }

    public static readonly List<SpawnCall> Calls = new List<SpawnCall>();
    public static Action<UnityEngine.GameObject, UnityEngine.Vector3, UnityEngine.Quaternion> OnSpawnVfx;

    public static UnityEngine.GameObject SpawnVFX(UnityEngine.GameObject prefab,
        UnityEngine.Vector3 position, UnityEngine.Quaternion rotation)
    {
        SpawnCall call = new SpawnCall();
        call.Prefab = prefab;
        call.Position = position;
        call.Rotation = rotation;
        Calls.Add(call);
        if (OnSpawnVfx != null) OnSpawnVfx(prefab, position, rotation);
        return prefab;
    }
}

namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4554474Du;
        public const int MaxInnerPayload = 1100;
    }

    public enum SendResult
    {
        Sent,
        BufferConsumed,
        Failed
    }

    public sealed class Peer
    {
        public int assignedSlot;
    }

    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public static int shadowActionDepth;
        public static int shadowEffectDepth;
        public static object nativeExplosionScope;

        public bool sessionStarted;
        public uint sessionEpoch;
        public Guid wireSessionId;
        public bool hosting;
        public bool IsClient;
        public int mySlot;
        public bool HasManualPeer;
        public Peer manualPeer;
        public byte ProtocolRevision = 255;

        public readonly List<byte[]> BroadcastedPackets = new List<byte[]>();
        public readonly List<byte[]> SentToHostPackets = new List<byte[]>();
        public readonly List<string> Logs = new List<string>();
        public bool BroadcastShouldSucceed = true;
        public SendResult PeerSendResult = SendResult.Sent;

        public void LogBoth(string message)
        {
            Logs.Add(message);
        }

        public bool BroadcastWorldPacket(byte[] packet)
        {
            if (!BroadcastShouldSucceed) return false;
            BroadcastedPackets.Add(packet);
            return true;
        }

        public SendResult TrySendWorldPacketToPeer(byte[] packet, Peer peer)
        {
            if (PeerSendResult == SendResult.Sent || PeerSendResult == SendResult.BufferConsumed)
                SentToHostPackets.Add(packet);
            return PeerSendResult;
        }

        // 测试辅助入口（不改变产品行为）
        internal void TestInstallHooks(HarmonyLib.Harmony h) { InstallCompatWorldPointVfxHooks(h); }
        internal void TestTick() { TickCompatWorldPointVfx(); }
        internal void TestHandleClient(byte[] data) { HandleCompatWorldPointVfx(data); }
        internal void TestHandleUplink(byte[] data, Peer peer) { HandleCompatWorldPointVfxUplink(data, peer); }
        internal void TestReset(bool clearDedup) { ResetCompatWorldPointVfxState(clearDedup); }
        internal long TestCaptured { get { return compatWorldPointVfxCaptured; } }
        internal long TestSuppressed { get { return compatWorldPointVfxSuppressed; } }
        internal long TestUnregistered { get { return compatWorldPointVfxUnregistered; } }
        internal long TestSent { get { return compatWorldPointVfxSent; } }
        internal long TestReplayed { get { return compatWorldPointVfxReplayed; } }
        internal long TestDuplicate { get { return compatWorldPointVfxDuplicate; } }
        internal long TestRejected { get { return compatWorldPointVfxRejected; } }
        internal long TestOwnSlot { get { return compatWorldPointVfxOwnSlot; } }
        internal long TestReplayFailures { get { return compatWorldPointVfxReplayFailures; } }
        internal int TestQueueCount { get { return compatWorldPointVfxQueueCount; } }
    }

    internal sealed class CustomPr12StubResolver : ICompatWorldPointVfxResolver
    {
        private readonly Dictionary<string, UnityEngine.GameObject> map
            = new Dictionary<string, UnityEngine.GameObject>(StringComparer.Ordinal);

        public void Add(string key, UnityEngine.GameObject prefab)
        {
            map[key] = prefab;
        }

        public bool TryResolvePrefab(string stableKey, out UnityEngine.GameObject prefab)
        {
            return map.TryGetValue(stableKey, out prefab) && prefab != null;
        }

        public bool TryGetStableKey(UnityEngine.GameObject prefab, out string stableKey)
        {
            foreach (KeyValuePair<string, UnityEngine.GameObject> kv in map)
            {
                if (ReferenceEquals(kv.Value, prefab))
                {
                    stableKey = kv.Key;
                    return true;
                }
            }
            stableKey = null;
            return false;
        }
    }

    public static class CompatWorldPointVfxTestProgram
    {
        private static int passed;
        private static int failed;

        [StructLayout(LayoutKind.Explicit)]
        private struct FloatBytes
        {
            [FieldOffset(0)] public float Value;
            [FieldOffset(0)] public uint Bits;
        }

        private static void Check(string name, bool condition, string detail)
        {
            if (condition)
            {
                passed++;
                Console.WriteLine("PASS " + name);
            }
            else
            {
                failed++;
                Console.WriteLine("FAIL " + name + (string.IsNullOrEmpty(detail) ? "" : ": " + detail));
            }
        }

        private static void ResetGlobals()
        {
            CompatApi.SetWorldPointVfxResolver(null);
            CompatApi.DefaultWorldPointVfxRegistry.Clear();
            CompatWorldPointVfxGuard.ResetAll();
            ResourceCache.Resources.Clear();
            ResourceCache.AcquireCalls = 0;
            ResourceCache.LastAcquirePath = null;
            SpawnManager.Calls.Clear();
            SpawnManager.OnSpawnVfx = null;
            EtgMultiplayerPlugin.Instance = null;
            EtgMultiplayerPlugin.shadowActionDepth = 0;
            EtgMultiplayerPlugin.shadowEffectDepth = 0;
            EtgMultiplayerPlugin.nativeExplosionScope = null;
        }

        private static EtgMultiplayerPlugin NewHostPlugin()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.sessionStarted = true;
            p.sessionEpoch = 1;
            p.wireSessionId = Guid.NewGuid();
            p.hosting = true;
            p.IsClient = false;
            p.mySlot = 0;
            EtgMultiplayerPlugin.Instance = p;
            return p;
        }

        private static EtgMultiplayerPlugin NewClientPlugin(int slot)
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.sessionStarted = true;
            p.sessionEpoch = 1;
            p.wireSessionId = Guid.NewGuid();
            p.hosting = false;
            p.IsClient = true;
            p.mySlot = slot;
            p.HasManualPeer = true;
            p.manualPeer = new Peer { assignedSlot = 0 };
            EtgMultiplayerPlugin.Instance = p;
            return p;
        }

        private static void WriteSingle(byte[] data, int offset, float value)
        {
            FloatBytes fb = new FloatBytes();
            fb.Value = value;
            data[offset] = (byte)fb.Bits;
            data[offset + 1] = (byte)(fb.Bits >> 8);
            data[offset + 2] = (byte)(fb.Bits >> 16);
            data[offset + 3] = (byte)(fb.Bits >> 24);
        }

        public static int Main(string[] args)
        {
            TestHookInstallationAndNoInstantiate();
            TestWireRoundTripAndTempOpcode();
            TestRealSpawnSiteCaptureAndRemoteSingleReplay();
            TestStrictDeduplicationAndWindowing();
            TestPluggableResolverAndUnregisteredKeyRejection();
            TestPr12CompatVisualAssetsDefaultFallback();
            TestExclusionChannelsSuppression();
            TestReplayDepthPreventsSecondaryForwardingAndRecoversOnThrow();
            TestHostUplinkAuthAndSingleRelay();
            TestMalformedAndBoundaryPacketsRejected();
            TestPerSlotResetIsolated();

            Console.WriteLine("SUMMARY passed=" + passed + " failed=" + failed);
            return failed == 0 ? 0 : 1;
        }

        private static void TestHookInstallationAndNoInstantiate()
        {
            ResetGlobals();
            EtgMultiplayerPlugin host = NewHostPlugin();
            HarmonyLib.Harmony h = new HarmonyLib.Harmony();
            host.TestInstallHooks(h);

            Check("hook-target-is-DoDefaultItemPoof",
                h.PatchedTargets.Count == 1
                && h.PatchedTargets[0] != null
                && h.PatchedTargets[0].DeclaringType == typeof(LootEngine)
                && h.PatchedTargets[0].Name == "DoDefaultItemPoof",
                "expected single patch on LootEngine.DoDefaultItemPoof");

            MethodInfo postfix = typeof(EtgMultiplayerPlugin).GetMethod(
                "CompatWorldPointVfxDoDefaultItemPoofPostfix",
                BindingFlags.Public | BindingFlags.Static);
            bool hasStateParam = false;
            if (postfix != null)
            {
                ParameterInfo[] ps = postfix.GetParameters();
                for (int i = 0; i < ps.Length; i++)
                    if (ps[i].Name == "__state") hasStateParam = true;
            }
            Check("hook-postfix-has-no-harmony-state", postfix != null && !hasStateParam,
                "postfix must not declare __state");
        }

        private static void TestWireRoundTripAndTempOpcode()
        {
            ResetGlobals();
            byte op = CompatWorldPointVfxWire.Message;
            Check("opcode-0x3F-avoids-reserved-0x38-0x3A-and-0xC5",
                op == 0x3F && op != 0x38 && op != 0x39 && op != 0x3A && op != 0xC5,
                "opcode=0x" + op.ToString("X2"));

            CompatWorldPointVfxWire.Record[] recs = new CompatWorldPointVfxWire.Record[2];
            recs[0] = new CompatWorldPointVfxWire.Record
            {
                eventSeq = 1, x = 12.5f, y = -3.25f, z = 0.5f, rotZ = 45f,
                stableKey = CompatWorldPointVfxWire.DefaultItemPoofKey
            };
            recs[1] = new CompatWorldPointVfxWire.Record
            {
                eventSeq = 2, x = -100.0f, y = 250.75f, z = 250.75f, rotZ = 180f,
                stableKey = "mod_alpha:vfx/crate_pop"
            };

            byte[] packet = CompatWorldPointVfxWire.Build(2, recs, 0, 2, 255);
            Check("wire-build-succeeds", packet != null && CompatWorldPointVfxWire.Validate(packet, 255),
                "Build/Validate failed");

            byte ownerSlot;
            CompatWorldPointVfxWire.Record[] decoded;
            bool ok = CompatWorldPointVfxWire.TryRead(packet, 255, out ownerSlot, out decoded);
            Check("wire-roundtrip-exact",
                ok && ownerSlot == 2 && decoded != null && decoded.Length == 2
                && decoded[0].eventSeq == 1 && decoded[0].x == 12.5f && decoded[0].y == -3.25f
                && decoded[0].z == 0.5f && decoded[0].rotZ == 45f
                && decoded[0].stableKey == CompatWorldPointVfxWire.DefaultItemPoofKey
                && decoded[1].eventSeq == 2 && decoded[1].x == -100.0f && decoded[1].y == 250.75f
                && decoded[1].rotZ == 180f && decoded[1].stableKey == "mod_alpha:vfx/crate_pop",
                "decoded mismatch");
        }

        private static void TestRealSpawnSiteCaptureAndRemoteSingleReplay()
        {
            ResetGlobals();
            UnityEngine.GameObject poofPrefab = new UnityEngine.GameObject("VFX_Item_Pickup");
            ResourceCache.Resources[CompatWorldPointVfxWire.DefaultItemPoofResourcePath] = poofPrefab;

            EtgMultiplayerPlugin host = NewHostPlugin();
            host.TestInstallHooks(new HarmonyLib.Harmony());

            // 触发真实选定点 LootEngine.DoDefaultItemPoof 的 postfix 捕获
            EtgMultiplayerPlugin.CompatWorldPointVfxDoDefaultItemPoofPostfix(
                new UnityEngine.Vector2(42.5f, 18.25f), false, false);
            host.TestTick();

            Check("real-site-captured-and-sent",
                host.TestCaptured == 1 && host.TestSent == 1 && host.BroadcastedPackets.Count == 1,
                "captured=" + host.TestCaptured + " sent=" + host.TestSent);

            byte[] wirePacket = host.BroadcastedPackets[0];

            // 远端客机接收并回放（纯视觉，只播一次）
            EtgMultiplayerPlugin client = NewClientPlugin(1);
            client.TestHandleClient(wirePacket);
            Check("remote-pure-visual-replayed-once",
                client.TestReplayed == 1 && SpawnManager.Calls.Count == 1
                && ReferenceEquals(SpawnManager.Calls[0].Prefab, poofPrefab)
                && SpawnManager.Calls[0].Position.x == 42.5f
                && SpawnManager.Calls[0].Position.y == 18.25f
                && SpawnManager.Calls[0].Position.z == 18.25f,
                "replayed=" + client.TestReplayed + " calls=" + SpawnManager.Calls.Count);

            // 同一包重发两次，远端绝不二次播放
            client.TestHandleClient(wirePacket);
            client.TestHandleClient(wirePacket);
            Check("remote-retransmit-strictly-deduped",
                client.TestReplayed == 1 && client.TestDuplicate == 2 && SpawnManager.Calls.Count == 1,
                "replayed=" + client.TestReplayed + " dup=" + client.TestDuplicate);

            // 自己槽位回声不播放
            EtgMultiplayerPlugin ownClient = NewClientPlugin(0);
            ownClient.TestHandleClient(wirePacket);
            Check("own-slot-echo-ignored",
                ownClient.TestOwnSlot == 1 && ownClient.TestReplayed == 0 && SpawnManager.Calls.Count == 1,
                "ownSlot=" + ownClient.TestOwnSlot);
        }

        private static void TestStrictDeduplicationAndWindowing()
        {
            CompatWorldPointVfxDeduplicator dedup = new CompatWorldPointVfxDeduplicator();
            Check("dedup-first-accept", dedup.TryAccept(0, 10), "");
            Check("dedup-same-reject", !dedup.TryAccept(0, 10), "");
            Check("dedup-other-slot-independent", dedup.TryAccept(1, 10), "");
            Check("dedup-out-of-order-within-window-accept", dedup.TryAccept(0, 8), "");
            Check("dedup-out-of-order-duplicate-reject", !dedup.TryAccept(0, 8), "");
            Check("dedup-advance-highwater", dedup.TryAccept(0, 200), "");
            Check("dedup-stale-outside-128-window-reject", !dedup.TryAccept(0, 50), "");
            Check("dedup-zero-seq-reject", !dedup.TryAccept(0, 0), "");
            Check("dedup-invalid-slot-reject", !dedup.TryAccept(4, 1), "");
            dedup.ResetSlot(0);
            Check("dedup-reset-allows-fresh-session", dedup.TryAccept(0, 1), "");
        }

        private static void TestPluggableResolverAndUnregisteredKeyRejection()
        {
            ResetGlobals();
            UnityEngine.GameObject customPrefab = new UnityEngine.GameObject("ModSpark");
            CustomPr12StubResolver pr12 = new CustomPr12StubResolver();
            pr12.Add("extmod:vfx/spark_burst", customPrefab);
            CompatApi.SetWorldPointVfxResolver(pr12);

            EtgMultiplayerPlugin host = NewHostPlugin();
            bool capturedRegistered = host.CaptureCompatWorldPointVfx("extmod:vfx/spark_burst", 5f, 6f, 6f, 90f);
            bool capturedUnregistered = host.CaptureCompatWorldPointVfx("extmod:vfx/not_registered", 5f, 6f, 6f, 0f);
            Check("pluggable-resolver-capture-gate",
                capturedRegistered && !capturedUnregistered && host.TestUnregistered == 1,
                "reg=" + capturedRegistered + " unreg=" + capturedUnregistered);

            host.TestTick();
            EtgMultiplayerPlugin client = NewClientPlugin(2);
            client.TestHandleClient(host.BroadcastedPackets[0]);
            Check("pluggable-resolver-remote-replay",
                client.TestReplayed == 1 && SpawnManager.Calls.Count == 1
                && ReferenceEquals(SpawnManager.Calls[0].Prefab, customPrefab)
                && SpawnManager.Calls[0].Rotation.z == 90f,
                "replayed=" + client.TestReplayed);

            // 远端收到未登记键的合法格式包 -> 必须拒播，绝不拿 wire 字符串去 ResourceCache.Acquire
            CompatWorldPointVfxWire.Record[] forgedUnreg = new CompatWorldPointVfxWire.Record[]
            {
                new CompatWorldPointVfxWire.Record
                {
                    eventSeq = 99, x = 1f, y = 2f, z = 2f, rotZ = 0f,
                    stableKey = "attacker:vfx/unregistered_key"
                }
            };
            byte[] unregPacket = CompatWorldPointVfxWire.Build(0, forgedUnreg, 0, 1, 255);
            int acquireBefore = ResourceCache.AcquireCalls;
            client.TestHandleClient(unregPacket);
            Check("unregistered-key-rejected-without-resource-load",
                client.TestReplayed == 1 && client.TestUnregistered == 1
                && SpawnManager.Calls.Count == 1
                && ResourceCache.LastAcquirePath != "attacker:vfx/unregistered_key",
                "unreg=" + client.TestUnregistered + " acquireDelta=" + (ResourceCache.AcquireCalls - acquireBefore));

            // 传 null 恢复默认本地注册表
            CompatApi.SetWorldPointVfxResolver(null);
            UnityEngine.GameObject resolvedAfterRestore;
            Check("resolver-restore-default",
                !CompatApi.WorldPointVfxResolver.TryResolvePrefab("extmod:vfx/spark_burst", out resolvedAfterRestore),
                "custom key should not resolve after restoring default registry");
        }

        private static void TestPr12CompatVisualAssetsDefaultFallback()
        {
            ResetGlobals();
            UnityEngine.GameObject pr12Prefab = new UnityEngine.GameObject("Pr12WorldBurst");
            UnityEngine.Object nonGameObjectAsset = new UnityEngine.Object();
            bool regPrefab = CompatApi.RegisterVisualAsset("extmod:pr12_world_burst", pr12Prefab);
            bool regNonGo = CompatApi.RegisterVisualAsset("extmod:pr12_non_go_asset", nonGameObjectAsset);

            UnityEngine.GameObject resolvedPrefab;
            string resolvedKey = null;
            UnityEngine.GameObject nonGoResolved;
            Check("pr12-default-fallback-resolves-gameobject-and-key",
                regPrefab && regNonGo
                && CompatApi.WorldPointVfxResolver.TryResolvePrefab("extmod:pr12_world_burst", out resolvedPrefab)
                && ReferenceEquals(resolvedPrefab, pr12Prefab)
                && CompatApi.WorldPointVfxResolver.TryGetStableKey(pr12Prefab, out resolvedKey)
                && resolvedKey == "extmod:pr12_world_burst"
                && !CompatApi.WorldPointVfxResolver.TryResolvePrefab("extmod:pr12_non_go_asset", out nonGoResolved),
                "reg=" + regPrefab + " key=" + resolvedKey);

            EtgMultiplayerPlugin host = NewHostPlugin();
            bool captured = host.CaptureCompatWorldPointVfx("extmod:pr12_world_burst", 9f, -4f, -4f, 135f);
            host.TestTick();
            EtgMultiplayerPlugin client = NewClientPlugin(2);
            if (host.BroadcastedPackets.Count > 0)
                client.TestHandleClient(host.BroadcastedPackets[0]);

            Check("pr12-default-fallback-end-to-end-replay",
                captured && host.BroadcastedPackets.Count == 1
                && host.BroadcastedPackets[0][4] == 0x3F
                && client.TestReplayed == 1
                && SpawnManager.Calls.Count == 1
                && ReferenceEquals(SpawnManager.Calls[0].Prefab, pr12Prefab)
                && SpawnManager.Calls[0].Rotation.z == 135f,
                "captured=" + captured + " pkts=" + host.BroadcastedPackets.Count + " replayed=" + client.TestReplayed);
        }

        private static void TestExclusionChannelsSuppression()
        {
            ResetGlobals();
            UnityEngine.GameObject poofPrefab = new UnityEngine.GameObject("VFX_Item_Pickup");
            ResourceCache.Resources[CompatWorldPointVfxWire.DefaultItemPoofResourcePath] = poofPrefab;
            EtgMultiplayerPlugin host = NewHostPlugin();
            host.TestInstallHooks(new HarmonyLib.Harmony());

            // 1. 角色附着特效（PR15/16）抑制
            CompatWorldPointVfxGuard.EnterExclusion(CompatWorldPointVfxExclusion.CharacterAttached);
            EtgMultiplayerPlugin.CompatWorldPointVfxDoDefaultItemPoofPostfix(new UnityEngine.Vector2(1f, 1f), false, false);
            CompatWorldPointVfxGuard.ExitExclusion(CompatWorldPointVfxExclusion.CharacterAttached);

            // 2. 弹丸命中/消亡（PR18）抑制
            CompatWorldPointVfxGuard.EnterExclusion(CompatWorldPointVfxExclusion.ProjectileImpactOrDeath);
            EtgMultiplayerPlugin.CompatWorldPointVfxDoDefaultItemPoofPostfix(new UnityEngine.Vector2(2f, 2f), false, false);
            CompatWorldPointVfxGuard.ExitExclusion(CompatWorldPointVfxExclusion.ProjectileImpactOrDeath);

            // 3. 爆炸（PR20 + nativeExplosionScope）抑制
            CompatWorldPointVfxGuard.EnterExclusion(CompatWorldPointVfxExclusion.Explosion);
            EtgMultiplayerPlugin.CompatWorldPointVfxDoDefaultItemPoofPostfix(new UnityEngine.Vector2(3f, 3f), false, false);
            CompatWorldPointVfxGuard.ExitExclusion(CompatWorldPointVfxExclusion.Explosion);

            EtgMultiplayerPlugin.nativeExplosionScope = new object();
            EtgMultiplayerPlugin.CompatWorldPointVfxDoDefaultItemPoofPostfix(new UnityEngine.Vector2(4f, 4f), false, false);
            EtgMultiplayerPlugin.nativeExplosionScope = null;

            // 4. 影子回放（shadowActionDepth / shadowEffectDepth）抑制
            EtgMultiplayerPlugin.shadowActionDepth = 1;
            EtgMultiplayerPlugin.CompatWorldPointVfxDoDefaultItemPoofPostfix(new UnityEngine.Vector2(5f, 5f), false, false);
            EtgMultiplayerPlugin.shadowActionDepth = 0;

            EtgMultiplayerPlugin.shadowEffectDepth = 1;
            EtgMultiplayerPlugin.CompatWorldPointVfxDoDefaultItemPoofPostfix(new UnityEngine.Vector2(6f, 6f), false, false);
            EtgMultiplayerPlugin.shadowEffectDepth = 0;

            Check("exclusion-channels-suppress-all-six",
                host.TestCaptured == 0 && host.TestSuppressed == 6 && host.TestQueueCount == 0,
                "captured=" + host.TestCaptured + " suppressed=" + host.TestSuppressed);

            // 退出所有抑制作用域后正常捕获
            EtgMultiplayerPlugin.CompatWorldPointVfxDoDefaultItemPoofPostfix(new UnityEngine.Vector2(7f, 8f), false, false);
            Check("capture-resumes-after-exclusions-exit",
                host.TestCaptured == 1 && host.TestQueueCount == 1,
                "captured=" + host.TestCaptured);
        }

        private static void TestReplayDepthPreventsSecondaryForwardingAndRecoversOnThrow()
        {
            ResetGlobals();
            UnityEngine.GameObject poofPrefab = new UnityEngine.GameObject("VFX_Item_Pickup");
            ResourceCache.Resources[CompatWorldPointVfxWire.DefaultItemPoofResourcePath] = poofPrefab;
            EtgMultiplayerPlugin client = NewClientPlugin(1);
            client.TestInstallHooks(new HarmonyLib.Harmony());

            bool reenteredDuringReplay = false;
            bool wasReplayingInsideSpawn = false;
            SpawnManager.OnSpawnVfx = delegate(UnityEngine.GameObject p, UnityEngine.Vector3 pos, UnityEngine.Quaternion rot)
            {
                wasReplayingInsideSpawn = CompatWorldPointVfxGuard.IsReplaying;
                // 模拟远端回放 SpawnVFX 期间意外递归触发捕获点：必须被深度守卫拦截
                EtgMultiplayerPlugin.CompatWorldPointVfxDoDefaultItemPoofPostfix(new UnityEngine.Vector2(pos.x, pos.y), false, false);
                reenteredDuringReplay = true;
            };

            CompatWorldPointVfxWire.Record[] recs = new CompatWorldPointVfxWire.Record[]
            {
                new CompatWorldPointVfxWire.Record
                {
                    eventSeq = 1, x = 9f, y = 10f, z = 10f, rotZ = 0f,
                    stableKey = CompatWorldPointVfxWire.DefaultItemPoofKey
                }
            };
            byte[] packet = CompatWorldPointVfxWire.Build(0, recs, 0, 1, 255);
            client.TestHandleClient(packet);

            Check("replay-depth-blocks-secondary-forward",
                reenteredDuringReplay && wasReplayingInsideSpawn
                && !CompatWorldPointVfxGuard.IsReplaying
                && client.TestReplayed == 1
                && client.TestCaptured == 0
                && client.TestSuppressed == 1
                && client.TestQueueCount == 0,
                "captured=" + client.TestCaptured + " suppressed=" + client.TestSuppressed);

            // 即使 SpawnVFX 抛异常，回放深度守卫也必须在 finally 中恢复为 0
            SpawnManager.OnSpawnVfx = delegate(UnityEngine.GameObject p, UnityEngine.Vector3 pos, UnityEngine.Quaternion rot)
            {
                throw new InvalidOperationException("simulated spawn error");
            };
            recs[0].eventSeq = 2;
            byte[] packet2 = CompatWorldPointVfxWire.Build(0, recs, 0, 1, 255);
            client.TestHandleClient(packet2);
            Check("replay-depth-restores-after-exception",
                !CompatWorldPointVfxGuard.IsReplaying && client.TestReplayFailures == 1,
                "isReplaying=" + CompatWorldPointVfxGuard.IsReplaying + " failures=" + client.TestReplayFailures);
        }

        private static void TestHostUplinkAuthAndSingleRelay()
        {
            ResetGlobals();
            UnityEngine.GameObject poofPrefab = new UnityEngine.GameObject("VFX_Item_Pickup");
            ResourceCache.Resources[CompatWorldPointVfxWire.DefaultItemPoofResourcePath] = poofPrefab;
            EtgMultiplayerPlugin host = NewHostPlugin();

            CompatWorldPointVfxWire.Record[] recs = new CompatWorldPointVfxWire.Record[]
            {
                new CompatWorldPointVfxWire.Record
                {
                    eventSeq = 5, x = 11f, y = 22f, z = 22f, rotZ = 15f,
                    stableKey = CompatWorldPointVfxWire.DefaultItemPoofKey
                }
            };
            byte[] validUplink = CompatWorldPointVfxWire.Build(2, recs, 0, 1, 255);
            Peer peer2 = new Peer { assignedSlot = 2 };
            Peer peer1 = new Peer { assignedSlot = 1 };

            // 伪造槽位（连接是 slot 1，包声称 slot 2）必须拒收
            host.TestHandleUplink(validUplink, peer1);
            Check("uplink-spoofed-slot-rejected",
                host.TestRejected == 1 && host.TestReplayed == 0 && host.BroadcastedPackets.Count == 0,
                "rejected=" + host.TestRejected);

            // 合法上行：主机播一次并广播一次
            host.TestHandleUplink(validUplink, peer2);
            Check("uplink-valid-replayed-and-relayed-once",
                host.TestReplayed == 1 && host.BroadcastedPackets.Count == 1 && SpawnManager.Calls.Count == 1,
                "replayed=" + host.TestReplayed + " broadcasts=" + host.BroadcastedPackets.Count);

            // 重复上行：主机去重且不二次广播
            host.TestHandleUplink(validUplink, peer2);
            Check("uplink-duplicate-not-replayed-or-relayed",
                host.TestReplayed == 1 && host.TestDuplicate == 1 && host.BroadcastedPackets.Count == 1,
                "dup=" + host.TestDuplicate + " broadcasts=" + host.BroadcastedPackets.Count);
        }

        private static void TestMalformedAndBoundaryPacketsRejected()
        {
            ResetGlobals();
            CompatWorldPointVfxWire.Record good = new CompatWorldPointVfxWire.Record
            {
                eventSeq = 1, x = 1f, y = 2f, z = 3f, rotZ = 0f,
                stableKey = CompatWorldPointVfxWire.DefaultItemPoofKey
            };
            byte[] valid = CompatWorldPointVfxWire.Build(0, new CompatWorldPointVfxWire.Record[] { good }, 0, 1, 255);

            // 1. 截断包
            byte[] truncated = new byte[valid.Length - 1];
            Array.Copy(valid, truncated, truncated.Length);
            Check("reject-truncated-packet", !CompatWorldPointVfxWire.Validate(truncated, 255), "");

            // 2. 尾部多余垃圾字节
            byte[] trailing = new byte[valid.Length + 1];
            Array.Copy(valid, trailing, valid.Length);
            Check("reject-trailing-garbage", !CompatWorldPointVfxWire.Validate(trailing, 255), "");

            // 3. 非法槽位
            byte[] badSlot = (byte[])valid.Clone();
            badSlot[6] = 4;
            Check("reject-illegal-slot", !CompatWorldPointVfxWire.Validate(badSlot, 255), "");

            // 4. NaN / +Infinity / -Infinity 坐标与旋转
            byte[] nanX = (byte[])valid.Clone();
            WriteSingle(nanX, CompatWorldPointVfxWire.HeaderSize + 4, float.NaN);
            Check("reject-nan-coord", !CompatWorldPointVfxWire.Validate(nanX, 255), "");

            byte[] infY = (byte[])valid.Clone();
            WriteSingle(infY, CompatWorldPointVfxWire.HeaderSize + 8, float.PositiveInfinity);
            Check("reject-inf-coord", !CompatWorldPointVfxWire.Validate(infY, 255), "");

            byte[] negInfRot = (byte[])valid.Clone();
            WriteSingle(negInfRot, CompatWorldPointVfxWire.HeaderSize + 16, float.NegativeInfinity);
            Check("reject-inf-rot", !CompatWorldPointVfxWire.Validate(negInfRot, 255), "");

            // 5. 超界坐标（|coord| > 16384）
            byte[] oobZ = (byte[])valid.Clone();
            WriteSingle(oobZ, CompatWorldPointVfxWire.HeaderSize + 12, 20000f);
            Check("reject-oob-coord", !CompatWorldPointVfxWire.Validate(oobZ, 255), "");

            // 6. 保留字节非 0
            byte[] badReserved = (byte[])valid.Clone();
            badReserved[CompatWorldPointVfxWire.HeaderSize + 21] = 1;
            Check("reject-nonzero-reserved", !CompatWorldPointVfxWire.Validate(badReserved, 255), "");

            // 7. eventSeq == 0
            byte[] zeroSeq = (byte[])valid.Clone();
            zeroSeq[CompatWorldPointVfxWire.HeaderSize] = 0;
            zeroSeq[CompatWorldPointVfxWire.HeaderSize + 1] = 0;
            zeroSeq[CompatWorldPointVfxWire.HeaderSize + 2] = 0;
            zeroSeq[CompatWorldPointVfxWire.HeaderSize + 3] = 0;
            Check("reject-zero-event-seq", !CompatWorldPointVfxWire.Validate(zeroSeq, 255), "");

            // 8. 非法稳定键（路径穿越、反斜杠、类型名、无冒号、超长）
            Check("reject-key-traversal", !CompatWorldPointVfxWire.IsValidStableKey("mod:../secret"), "");
            Check("reject-key-backslash", !CompatWorldPointVfxWire.IsValidStableKey("mod:a\\b"), "");
            Check("reject-key-typename", !CompatWorldPointVfxWire.IsValidStableKey("mod:System.Object, mscorlib"), "");
            Check("reject-key-no-colon", !CompatWorldPointVfxWire.IsValidStableKey("Global VFX/VFX_Item_Pickup"), "");
            Check("reject-key-too-long", !CompatWorldPointVfxWire.IsValidStableKey("m:" + new string('a', 127)), "");
        }

        private static void TestPerSlotResetIsolated()
        {
            ResetGlobals();
            UnityEngine.GameObject poofPrefab = new UnityEngine.GameObject("VFX_Item_Pickup");
            ResourceCache.Resources[CompatWorldPointVfxWire.DefaultItemPoofResourcePath] = poofPrefab;
            EtgMultiplayerPlugin client = NewClientPlugin(3);

            CompatWorldPointVfxWire.Record r200 = new CompatWorldPointVfxWire.Record
            {
                eventSeq = 200, x = 1f, y = 2f, z = 2f, rotZ = 0f,
                stableKey = CompatWorldPointVfxWire.DefaultItemPoofKey
            };
            CompatWorldPointVfxWire.Record r1 = new CompatWorldPointVfxWire.Record
            {
                eventSeq = 1, x = 1f, y = 2f, z = 2f, rotZ = 0f,
                stableKey = CompatWorldPointVfxWire.DefaultItemPoofKey
            };

            byte[] s1_200 = CompatWorldPointVfxWire.Build(1, new CompatWorldPointVfxWire.Record[] { r200 }, 0, 1, 255);
            byte[] s2_200 = CompatWorldPointVfxWire.Build(2, new CompatWorldPointVfxWire.Record[] { r200 }, 0, 1, 255);
            byte[] s1_1 = CompatWorldPointVfxWire.Build(1, new CompatWorldPointVfxWire.Record[] { r1 }, 0, 1, 255);
            byte[] s2_1 = CompatWorldPointVfxWire.Build(2, new CompatWorldPointVfxWire.Record[] { r1 }, 0, 1, 255);

            client.TestHandleClient(s1_200);
            client.TestHandleClient(s2_200);
            client.TestHandleClient(s1_1);
            Check("slot1-seq1-dropped-before-slot-reset", client.TestReplayed == 2,
                "replayed=" + client.TestReplayed);

            client.ClearCompatWorldPointVfxSlot(1);
            client.TestHandleClient(s1_1);
            client.TestHandleClient(s2_1);
            Check("slot1-reset-replays-without-resetting-slot2", client.TestReplayed == 3,
                "replayed=" + client.TestReplayed);
        }
    }
}
