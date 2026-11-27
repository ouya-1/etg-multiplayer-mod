using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;
public static class BraveTime { public static float ScaledTimeSinceStartup { get { return Time.unscaledTime; } } }

namespace UnityEngine
{
    public struct Quaternion { }
    public static class Time { public static float unscaledTime; }
}
namespace HarmonyLib
{
    public class HarmonyMethod
    {
        public string name;
        public HarmonyMethod(Type type, string method) { name = method; }
    }
    public class Harmony
    {
        public readonly List<string> calls = new List<string>();
        public void Patch(object method, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod finalizer = null)
        {
            calls.Add(method + ":" + (prefix == null ? "" : prefix.name)
                + ":" + (postfix == null ? "" : postfix.name));
        }
    }
    public static class AccessTools
    {
        public static object Method(Type type, string method, Type[] args = null)
        {
            return type.Name + "." + method + "("
                + string.Join(",", (args ?? new Type[0]).Select(x => x.Name).ToArray()) + ")";
        }
    }
}
namespace PathologicalGames { public class PrefabPool { } }
public class VFXComplex { public delegate GameObject SpawnMethod(GameObject p, Vector3 v, Quaternion q, bool b); }
public class VFXPool { }
public class SpawnManager { }
public class AIActor { public object ParentRoom = new object(); public string EnemyGuid = "snake"; }
public class BashelliskSegment { public GameObject gameObject = new GameObject(); }
public class MajorBreakable { public VFXPool breakVfx; }
public class BashelliskBodyController : BashelliskSegment { public MajorBreakable majorBreakable; }
public class BashelliskHeadController : BashelliskSegment
{
    public List<BashelliskSegment> Body = new List<BashelliskSegment>();
}
public class BashelliskDeathController
{
    public AIActor actor = new AIActor();
    public BashelliskHeadController head = new BashelliskHeadController();
    public VFXPool HeadVfx = new VFXPool();
    public T GetComponent<T>() where T : class
    { return typeof(T) == typeof(AIActor) ? actor as T : head as T; }
}
namespace EtgMultiplayer
{
    public static class BossPartsWire { public const int MaxParts = 32; }
    // Resource/material fidelity is covered by the separate real-material integration suite.
    public class BashelliskDeathResources
    {
        public static GameObject particle;
        public bool disposed;
        public BashelliskDeathResources(AIActor actor) { }
        public IEnumerable<GameObject> DeclaredParticles { get { return new[] { particle }; } }
        public BashelliskDeathWire.MaterialState CaptureMaterial(tk2dBaseSprite sprite) { return null; }
        public BashelliskDeathWire.MaterialState CaptureMaterial(tk2dBaseSprite sprite,
            BashelliskDeathWire.Part part) { return null; }
        public void Dispose() { disposed = true; }
    }
    public partial class EtgMultiplayerPlugin
    {
        static EtgMultiplayerPlugin Instance;
        bool IsClient, hosting = true, sessionStarted = true;
        int hostFloorCounter = 1;
        bool throwLog;
        AIActor resourcePrefab = new AIActor();
        sealed class EnemyState { public AIActor actor; }
        readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        AIActor ResolveEnemyResourcePrefab(string guid) { return resourcePrefab; }
        bool CanCreateEnemyDummies() { return true; }
        void LogBoth(string text) { if (throwLog) throw new InvalidOperationException("log failed"); }
        void PublishBashelliskCapture(BashelliskDeathCapture capture, byte[][] packets) { }
        void ClearBashelliskDeathStreams() { }
        static int checks, failures;

        static void Check(bool value, string label)
        {
            checks++;
            if (!value) { failures++; Console.WriteLine("FAIL " + label); }
        }
        static GameObject Sprite(string name)
        {
            var go = new GameObject { name = name };
            var renderer = new Renderer { gameObject = go };
            var sprite = new tk2dSprite { gameObject = go, renderer = renderer,
                transform = go.transform, scale = new Vector3 { x = 1, y = 1 },
                color = new Color32 { r = 255, g = 255, b = 255, a = 255 } };
            go.transform.lossyScale = new Vector3 { x = 1, y = 1, z = 1 };
            go.components.Add(sprite); go.components.Add(renderer);
            return go;
        }
        static GameObject Particle(string name)
        {
            var go = new GameObject { name = name };
            go.transform.lossyScale = new Vector3 { x = 1, y = 1, z = 1 };
            go.components.Add(new ParticleSystem { time = 1, randomSeed = 0xffffffff });
            go.components.Add(new ParticleSystemRenderer { gameObject = go });
            return go;
        }
        sealed class Fixture
        {
            public EtgMultiplayerPlugin plugin;
            public BashelliskDeathController controller;
            public BashelliskDeathCapture capture;
            public GameObject prefab, effect, particle, child;
            public Fixture()
            {
                Time.unscaledTime = 0;
                bashelliskDeathScope = null; bashelliskDeathPoolScope = false;
                plugin = Instance = new EtgMultiplayerPlugin();
                prefab = Sprite("authored"); effect = Sprite("effect");
                var authoredParticle = Particle("particle");
                prefab.AddChild(authoredParticle);
                particle = Particle("particle"); effect.AddChild(particle);
                child = Sprite("child"); effect.AddChild(child);
                BashelliskDeathResources.particle = authoredParticle;
                controller = new BashelliskDeathController();
                controller.head.gameObject = Sprite("head");
                plugin.enemyStates.Add(1, new EnemyState { actor = controller.actor });
                capture = plugin.BeginBashelliskCapture(controller);
                Spawn(capture, prefab, effect);
            }
            public BashelliskDeathWire.Frame Sample(bool complete = false)
            {
                capture.completed = complete;
                plugin.SampleBashelliskCapture(capture);
                var assembler = new BashelliskDeathWire.Assembler((ushort)capture.id);
                BashelliskDeathWire.Frame frame = null;
                foreach (byte[] packet in BashelliskDeathWire.Encode(capture.frame, WireProtocol.Revision).Reverse())
                    frame = assembler.Accept(packet, WireProtocol.Revision) ?? frame;
                return frame;
            }
        }
        static void Spawn(BashelliskDeathCapture capture, GameObject prefab, GameObject effect)
        {
            bashelliskDeathScope = capture;
            bashelliskDeathPoolScope = true;
            try { BashelliskEffectSpawned(prefab, effect); }
            finally { bashelliskDeathScope = null; bashelliskDeathPoolScope = false; }
        }
        // These invoke actual observer callbacks, not Harmony or Unity execution.
        static void Retire(int route, GameObject instance, GameObject prefab)
        {
            if (route == 0) BashelliskLeaseEnded(instance);
            else if (route == 1) BashelliskPooledEffectRetired(instance.transform);
            else if (route == 2) BashelliskPooledEffectBorrowed(instance.transform);
            else BashelliskEffectSpawned(prefab, instance);
        }
        static ushort PartId(BashelliskDeathWire.Frame frame, float x)
        { return frame.Parts.First(p => p.X == x).Id; }

        static void LongBodyCases()
        {
            foreach (int length in new[] { 32, 33, 85 })
            {
                var plugin = Instance = new EtgMultiplayerPlugin();
                var controller = new BashelliskDeathController();
                plugin.enemyStates.Add(1, new EnemyState { actor = controller.actor });
                for (int i = 0; i <= length; i++)
                {
                    BashelliskSegment segment = i == 0 ? (BashelliskSegment)controller.head : new BashelliskBodyController();
                    segment.gameObject = Sprite("body");
                    segment.gameObject.AddChild(Sprite("shadow"));
                    segment.gameObject.AddChild(Sprite("outline"));
                    controller.head.Body.Add(segment);
                }
                BashelliskDeathCapture capture;
                try { capture = plugin.BeginBashelliskCapture(controller); }
                catch (InvalidOperationException error)
                {
                    Check(false, "register head + " + length + ": " + error.Message);
                    continue;
                }
                Check(capture != null && capture.segments.Count == length + 1
                    && plugin.bashelliskDeathCaptures[1] == capture, "register head + " + length);
                int expected = (length + 1) * 3;
                if (expected > BashelliskDeathWire.MaxParts)
                {
                    try { plugin.SampleBashelliskCapture(capture, true); Check(false, "B9 must refuse 258 sprite identities"); }
                    catch (InvalidOperationException error)
                    { Check(error.Message.Contains("sprite identity capacity"), "B9 still bounds actual sprite identities"); }
                    continue;
                }
                byte[][] packets = plugin.SampleBashelliskCapture(capture, true);
                var assembler = new BashelliskDeathWire.Assembler(1);
                BashelliskDeathWire.Frame frame = null;
                for (int i = packets.Length - 1; i >= 0; --i)
                {
                    frame = assembler.Accept(packets[i], WireProtocol.Revision);
                    if (i != 0) Check(frame == null, "partial first frame remains pending");
                }
                Check(packets.Length > 1 && frame != null && !frame.Ended && frame.Sequence == 1
                    && frame.Parts.Length == expected && frame.Parts.Select(part => part.Id).Distinct().Count() == expected,
                    "complete first frame for head + " + length + " has " + expected + " unique parts");
            }
        }
        static void LeaseCases()
        {
            for (int route = 0; route < 4; ++route)
            {
                var f = new Fixture();
                f.effect.transform.position.x = 10; f.child.transform.position.x = 20;
                f.particle.transform.position.x = 30;
                var original = f.Sample();
                var ids = original.Parts.Where(p => p.X != 0).Select(p => p.Id).ToArray();
                Check(original.Parts.Length == 4, "initial lease " + route);
                f.effect.activeInHierarchy = false;
                var hidden = f.Sample();
                f.effect.activeInHierarchy = true;
                Check(f.Sample().Parts.Select(p => p.Id).SequenceEqual(original.Parts.Select(p => p.Id)),
                    "ordinary hide show preserves lease " + route);
                Retire(route, f.effect, f.prefab);
                Retire(route, f.effect, f.prefab);
                f.effect.transform.position.x = 999; f.child.transform.position.x = 999;
                f.particle.transform.position.x = 999;
                var retiredFrame = f.Sample();
                Check(retiredFrame.Parts.Length == 1 && retiredFrame.Parts.All(p => p.X != 999),
                    "foreign reborrow excluded " + route);
                Check(f.capture.effects.Count == 0, "retired capture root removed " + route);
                // An unrelated live root keeps the sequence open; the fresh native
                // scoped lease must not inherit a previously delivered client ID.
                Spawn(f.capture, f.prefab, f.effect);
                var fresh = f.Sample();
                Check(fresh.Parts.Length == 4 && fresh.Parts.Where(p => p.X == 999).All(p => !ids.Contains(p.Id)),
                    "fresh lease gets new ids " + route);
                Check(f.capture.effects.Count == 1 && f.capture.effectSpawns == 2,
                    "fresh root deduplicated with lifetime bound " + route);
                Retire(route, f.effect, f.prefab);
                f.controller.head.gameObject.activeInHierarchy = false;
                Check(f.Sample(true).Ended, "foreign lease cannot delay terminal " + route);
                Spawn(f.capture, f.prefab, f.effect);
                Check(f.Sample().Ended, "terminal sampler cannot reopen " + route);
            }
            for (int route = 0; route < 4; ++route)
            {
                var f = new Fixture();
                f.child.transform.position.x = 20; f.particle.transform.position.x = 30;
                var original = f.Sample();
                ushort childId = PartId(original, 20), particleId = PartId(original, 30);
                f.child.Detach(); f.particle.Detach();
                Retire(route, f.effect, f.prefab);
                f.controller.head.gameObject.activeInHierarchy = false;
                var detached = f.Sample(true);
                Check(!detached.Ended && detached.Parts.Any(p => p.Id == childId)
                    && detached.Parts.Any(p => p.Id == particleId),
                    "detached children retain independent lease " + route);
                Retire(route, f.particle, f.prefab);
                f.particle.transform.position.x = 999;
                var one = f.Sample(true);
                Check(!one.Ended && one.Parts.All(p => p.Id != particleId)
                    && one.Parts.Any(p => p.Id == childId),
                    "detached particle own retirement " + route);
                Retire(route, f.child, f.prefab);
                Check(f.Sample(true).Ended, "last detached sprite own retirement " + route);
            }
            var nested = new Fixture();
            nested.child.transform.position.x = 20;
            var before = nested.Sample();
            ushort prior = PartId(before, 20);
            BashelliskLeaseEnded(nested.child);
            nested.child.transform.position.x = 999;
            Check(nested.Sample().Parts.All(p => p.Id != prior && p.X != 999),
                "retired child cannot leak through active parent traversal");
            // Restore only through a new exact scoped registration.
            Spawn(nested.capture, Sprite("child prefab"), nested.child);
            Check(nested.Sample().Parts.Any(p => p.X == 999 && p.Id != prior),
                "scoped child can regain admission with fresh id");

            var gameplay = new Fixture();
            gameplay.Sample();
            BashelliskLeaseEnded(gameplay.effect);
            BashelliskLeaseEnded(gameplay.controller.head.gameObject);
            Check(gameplay.Sample(true).Ended, "retired gameplay root cannot delay terminal");

            var cross = new Fixture();
            cross.effect.transform.position.x = 12;
            cross.Sample();
            var otherController = new BashelliskDeathController();
            otherController.head.gameObject = Sprite("other head");
            cross.plugin.enemyStates.Add(2, new EnemyState { actor = otherController.actor });
            var other = cross.plugin.BeginBashelliskCapture(otherController);
            Spawn(other, cross.prefab, cross.effect);
            cross.plugin.SampleBashelliskCapture(other);
            Check(cross.Sample().Parts.Length == 1 && other.frame.Parts.Length == 4,
                "cross capture reborrow revokes old owner");
            BashelliskPooledEffectBorrowed(cross.effect.transform);
            cross.plugin.SampleBashelliskCapture(other);
            Check(other.frame.Parts.Length == 1, "unscoped pooled borrow revokes all owners");

            var invalid = new Fixture();
            invalid.Sample();
            BashelliskLeaseEnded(invalid.effect);
            invalid.particle.name = "wrong-path";
            invalid.plugin.throwLog = true;
            Spawn(invalid.capture, invalid.prefab, invalid.effect);
            Check(!invalid.plugin.BashelliskCaptureCurrent(invalid.capture),
                "failed fresh binding invalidates capture without escaping logger");
            Check(invalid.capture.sampler.Sample(1, new[] { invalid.controller.head.gameObject }, false).Parts.Length == 1,
                "failed binding cannot partially restore sprites");

            var bounded = new Fixture();
            for (int i = 1; i < 128; ++i) Spawn(bounded.capture, bounded.prefab, bounded.effect);
            Check(bounded.capture.effects.Count == 1 && bounded.capture.effectSpawns == 128,
                "repeated reuse stays within lifetime spawn budget");
            Spawn(bounded.capture, bounded.prefab, bounded.effect);
            Check(!bounded.plugin.BashelliskCaptureCurrent(bounded.capture),
                "129th native spawn fails closed despite root pruning");

            var teardown = new Fixture();
            teardown.Sample();
            BashelliskLeaseEnded(teardown.child);
            Time.unscaledTime = 8;
            teardown.plugin.TickBashelliskDeathCaptures();
            Check(teardown.capture.resources.disposed && teardown.capture.effects.Count == 0
                && teardown.capture.head == null && teardown.capture.actor == null && teardown.capture.frame == null,
                "expiry clears capture lease references");
            Check(SamplerEmpty(teardown.capture.sampler), "expiry clears sampler lease references");
            var reset = new Fixture();
            reset.Sample(); reset.plugin.ClearBashelliskDeathCaptures();
            Check(SamplerEmpty(reset.capture.sampler), "reset clears sampler lease references");
            var client = new Fixture();
            client.Sample(); client.plugin.IsClient = true;
            BashelliskLeaseEnded(client.effect);
            Check(client.capture.effects.Count == 1, "client lease observer is inert");
            client.plugin.IsClient = false; client.plugin.hosting = false;
            BashelliskLeaseEnded(client.effect);
            Check(client.capture.effects.Count == 1, "nonhost lease observer is inert");
            Instance = null;
            BashelliskLeaseEnded(client.effect);
            BashelliskPooledEffectRetired(null); BashelliskPooledEffectBorrowed(null);
            Check(client.capture.effects.Count == 1, "null owner and null native results are inert");
        }
        static bool SamplerEmpty(BashelliskDeathSampler sampler)
        {
            foreach (string name in new[] { "identities", "particles", "particleInstances", "effectSprites", "retired",
                "retiredParticles" })
            {
                object value = typeof(BashelliskDeathSampler).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)
                    .GetValue(sampler);
                if ((int)value.GetType().GetProperty("Count").GetValue(value, null) != 0) return false;
            }
            return typeof(BashelliskDeathSampler).GetField("captureMaterial", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(sampler) == null;
        }
        static void HookCases()
        {
            var harmony = new HarmonyLib.Harmony();
            new EtgMultiplayerPlugin().InstallBashelliskDeathCapture(harmony);
            foreach (string signature in new[] { "GameObject,Vector3,Quaternion,Boolean", "GameObject,Vector3,Quaternion",
                "GameObject,Boolean" })
                Check(harmony.calls.Count(x => x == "SpawnManager.SpawnVFX(" + signature
                    + ")::BashelliskEffectSpawned") == 1, "all native SpawnVFX overloads " + signature);
            foreach (string signature in new[] { "GameObject", "GameObject,PrefabPool" })
                Check(harmony.calls.Count(x => x == "SpawnManager.Despawn(" + signature
                    + "):BashelliskLeaseEnded:") == 1, "native Despawn overload " + signature);
            Check(harmony.calls.Contains("PrefabPool.DespawnInstance(Transform,Boolean):BashelliskPooledEffectRetired:"),
                "FIFO common retirement hook");
            Check(harmony.calls.Contains("PrefabPool.SpawnInstance(Vector3,Quaternion)::BashelliskPooledEffectBorrowed"),
                "direct pool common borrow hook");
        }
        public static void Main()
        {
            try { HookCases(); LeaseCases(); LongBodyCases(); }
            catch (Exception error) { failures++; Console.WriteLine("UNEXPECTED " + error); }
            Console.WriteLine("BASHELLISK-LEASE checks=" + checks + " failures=" + failures);
            Environment.ExitCode = failures == 0 ? 0 : 1;
        }
    }
}
