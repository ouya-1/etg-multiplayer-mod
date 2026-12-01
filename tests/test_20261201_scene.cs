using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Component
    {
        private static int nextId;
        private readonly int id = ++nextId;
        public int GetInstanceID() { return id; }
    }
    public class Renderer : Component { }
    public class GameObject : Component { }
    public struct Vector3 { public float x, y, z; }
    public static class Time { public static float unscaledTime; }
    public static class Object
    {
        public static int scans;
        public static T[] FindObjectsOfType<T>() where T : new() { scans++; return new[] { new T() }; }
    }
}
public class MinorBreakable : Component { }
public class MajorBreakable : Component { }
public class BreakableObject : Component { }
public class FlippableCover : Component { }
public class PilotPastController : Component { }
public class PastLabMarineController : Component { }
public class RobotPastController : Component { }
public class BulletPastRoomController : Component { }
public class ArkController : Component { }
public class tk2dSprite : Component { public GameObject gameObject = new GameObject(); }
public struct Position { public float UnitX, UnitY; }
public class SpeculativeRigidbody
{
    public Position position;
    public Position Position { get { return position; } }
    public int updates;
    public void UpdateColliderPositions() { updates++; }
}
public class PlayerController { public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody(); }

namespace EtgMultiplayer
{
    public static class TreadnaughtPresentationWire { public const byte Flyer = 1; }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const byte EnvironmentMinor = 1, EnvironmentMajor = 2, EnvironmentObject = 3, EnvironmentTableSpawn = 4;
        private int hostFloorCounter = 1;
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private bool IsClient = true;
        private int controllers;
        private readonly int[] maintenanceCalls = new int[5];
        private void RegisterPastSceneController(Component controller) { controllers++; }
        private void TickTorches() { maintenanceCalls[0]++; }
        private void TickDemonFaceWater() { maintenanceCalls[1]++; }
        private void WarmEnvironmentKindsForIdsDump() { maintenanceCalls[2]++; }
        private void LogPathingTrapVis() { maintenanceCalls[3]++; }
        private void TickClientDragunBridge() { maintenanceCalls[4]++; }
        private readonly Dictionary<int, float> environmentIndexMissingUntil = new Dictionary<int, float>();
        private readonly HashSet<int> environmentFrozenIdLiveScratch = new HashSet<int>();
        private byte environmentKindsRebuiltMask;
        private bool environmentIdsDumped, environmentIdsWarmPending;
        private int sceneScans, seeds;
        private readonly List<Component> nativeObjects = new List<Component>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private bool sendAllowed = true;
        private bool BroadcastWorldPacket(byte[] packet) { if (!sendAllowed) return false; sent.Add(packet); return true; }
        private void CollectEnvironmentSceneObjects<T>(List<T> target) where T : Component
        {
            sceneScans++;
            target.Clear();
            foreach (Component item in nativeObjects) if (item is T) target.Add((T)item);
        }
        private void FreezeEnvironmentId(byte kind, Component item) { }
        private void PruneFrozenEnvironmentIds(byte kind) { }
        private void SeedEnvironmentKindIndex(byte kind) { seeds++; }
        private void DumpEnvironmentIds(bool skipped) { }
        private static readonly FieldInfo ShadowBodyPositionField = typeof(SpeculativeRigidbody).GetField("position");
        private sealed class TreadnaughtSource { }
        private sealed class Tank { public GameObject hatchPopObject = new GameObject(); }
        private sealed class TreadnaughtOwner
        {
            public readonly List<TreadnaughtSource> sources = new List<TreadnaughtSource>();
            public Tank controller = new Tank();
        }
        private static TreadnaughtOwner treadnaughtScope;
        private static bool treadnaughtPoolScope;
        private bool TreadnaughtCurrent(TreadnaughtOwner owner) { return owner != null; }
        private GameObject captured;
        private int captures;
        private void CaptureTreadnaughtSprite(TreadnaughtOwner owner, GameObject prefab, GameObject instance, byte kind)
        { captured = instance; captures++; owner.sources.Add(new TreadnaughtSource()); }
        private void TreadnaughtRejected(string reason) { throw new Exception(reason); }
        private sealed class NativeHatch : IEnumerator
        {
            private tk2dSprite flyingHatch;
            private int steps;
            public object Current { get { return null; } }
            public bool MoveNext() { if (steps++ == 0) flyingHatch = new tk2dSprite(); return steps < 3; }
            public void Reset() { steps = 0; }
            public GameObject Flyer { get { return flyingHatch.gameObject; } }
        }
        private static int checks;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new Exception("FAIL " + name);
        }
        private static PastSceneWire.Frame CameraFrame(uint id, float position)
        {
            return new PastSceneWire.Frame { Kind = PastSceneWire.Camera, Id = id, Visible = true,
                Source = "camera/" + id, Values = new[] { position, 0f, 0f, 0f, 0f, 0f, 1f, 1f, 1f } };
        }
        private void TestPastScene()
        {
            var source = new PastSceneSource();
            int staticSends = 0;
            for (int tick = 0; tick < 1000; tick++)
                if (source.ShouldPublishSample(CameraFrame(1, 0), tick * 0.01f)) staticSends++;
            Check(staticSends == 10, "unchanged camera 100Hz calls become 1Hz refresh");
            source = new PastSceneSource();
            int movingSends = 0;
            for (int tick = 0; tick < 1000; tick++)
                if (source.ShouldPublishSample(CameraFrame(1, tick), tick * 0.01f)) movingSends++;
            Check(movingSends >= 90 && movingSends <= 100, "changing camera bounded to 10Hz");
            var first = CameraFrame(2, 10);
            source = new PastSceneSource();
            Check(source.ShouldPublishSample(first, 0f), "first state immediate");
            first.Visible = false;
            Check(source.ShouldPublishSample(first, 0.01f), "visibility terminal bypasses throttle");
            var door = new PastSceneWire.Frame { Kind = PastSceneWire.Door, Id = 5, Values = new[] { 0f, 1f } };
            source = new PastSceneSource();
            Check(source.ShouldPublishSample(door, 0f), "initial door state");
            door.Values[0] = 1f;
            Check(source.ShouldPublishSample(door, 0.01f), "door opening is immediate");
            Check(!source.ShouldPublishSample(door, 0.02f), "identical door state deduplicated");
            var beam = new PastSceneSource { IsRogueBeam = true };
            var hazard = new PastSceneWire.Frame { Kind = PastSceneWire.Mesh, Visible = true };
            Check(beam.ShouldPublishFrame(hazard, 0f), "beam idle");
            hazard.Text = PastSceneSource.RogueBeamFiringText;
            Check(beam.ShouldPublishFrame(hazard, 0.01f), "beam damage immediate");
            Check(beam.ShouldPublishFrame(hazard, 0.06f) && beam.ShouldPublishFrame(hazard, 0.11f)
                && beam.ShouldPublishFrame(hazard, 0.16f), "beam three retransmits retained");
            Time.unscaledTime = 0f;
            PublishPastSceneSample(CameraFrame(20, 1), false);
            SendPastSceneStates();
            int initialCount = sent.Count;
            Time.unscaledTime = 0.05f;
            PublishPastSceneSample(CameraFrame(20, 2), false);
            SendPastSceneStates();
            Check(sent.Count == initialCount, "production publisher suppresses throttled state");
            Time.unscaledTime = 0.11f;
            PublishPastSceneSample(CameraFrame(20, 2), false);
            SendPastSceneStates();
            Check(sent.Count > initialCount, "latest changed state delivered next sample");
            sendAllowed = false;
            PublishPastScene(CameraFrame(30, 1), false);
            SendPastSceneStates();
            Check(pastSceneSends.ContainsKey(30), "backpressure retains state");
            PublishPastScene(CameraFrame(30, 2), false);
            PublishPastScene(new PastSceneWire.Frame { Kind = PastSceneWire.End, Id = 30, Source = "camera/30" }, true);
            Check(!pastSceneSends.ContainsKey(30) && !pastSceneLatestStates.ContainsKey(30), "end clears pending and latest stale state");
            Check(pastSceneControls.ContainsKey(30), "end retained for lifecycle retransmit");
        }
        private void TestEnvironment()
        {
            Instance = this;
            nativeObjects.Add(new MinorBreakable());
            Time.unscaledTime = 0f;
            bool blocked;
            Check(EnvironmentIndexRebuild(EnvironmentMinor, 1f, out blocked), "cold floor seeds initial objects");
            Check(sceneScans == 1 && minorList.Count == 1, "cold floor scans exactly requested kind");
            for (int tick = 1; tick <= 100; tick++)
            {
                environmentScansThisFrame = 0;
                Time.unscaledTime = tick;
                EnvironmentIndexRebuild(EnvironmentMinor, 1f, out blocked);
            }
            Check(sceneScans == 1, "100 warm rebuilds do not rescan scene");
            var spawned = new MinorBreakable();
            environmentIndexMissingUntil[spawned.GetInstanceID()] = 999;
            EnvironmentObjectStarted(spawned);
            EnvironmentObjectStarted(spawned);
            Check(minorList.Count == 2 && environmentIndexMissingUntil.Count == 0, "dynamic start registers once and invalidates misses");
            EnvironmentObjectStarted(new MajorBreakable());
            EnvironmentObjectStarted(new BreakableObject());
            EnvironmentObjectStarted(new FlippableCover());
            Check(majorList.Count == 1 && breakableList.Count == 1 && tableList.Count == 1, "all dynamic environment types registered");
            minorList[0] = null;
            environmentScansThisFrame = 0;
            Time.unscaledTime = 102;
            EnvironmentIndexRebuild(EnvironmentMinor, 1f, out blocked);
            Check(minorList.Count == 1 && minorList[0] == spawned, "destroyed entries pruned without scan");
            environmentScansThisFrame = 0;
            Check(!EnvironmentIndexRebuild(EnvironmentMinor, 1f, out blocked) && !blocked, "cooldown does not consume budget");
            Check(EnvironmentIndexRebuild(EnvironmentMajor, 1f, out blocked), "other kind gets remaining budget");
            Check(!EnvironmentIndexRebuild(EnvironmentObject, 1f, out blocked) && blocked, "one expensive rebuild per frame");
        }
        private static void TestControlToggle(byte kind, int field, float activeValue)
        {
            var plugin = new EtgMultiplayerPlugin();
            var frame = new PastSceneWire.Frame { Kind = kind, Id = 1, Visible = kind == PastSceneWire.View,
                Values = new float[kind == PastSceneWire.View ? 26 : 6] };
            string label = "control kind=" + kind + " field=" + field + " value=" + activeValue;
            Time.unscaledTime = 0f;
            plugin.PublishPastSceneSample(frame, false);
            plugin.SendPastSceneStates();
            Check(plugin.sent.Count == 1, label + " initial state published");
            Time.unscaledTime = 0.005f;
            frame.Values[0] = 9f;
            plugin.PublishPastSceneSample(frame, false);
            plugin.SendPastSceneStates();
            Check(plugin.sent.Count == 1, label + " continuous motion remains throttled");
            Time.unscaledTime = 0.01f;
            frame.Values[field] = activeValue;
            plugin.PublishPastSceneSample(frame, false);
            plugin.SendPastSceneStates();
            Check(plugin.sent.Count == 2, label + " ON published within 100ms");
            Time.unscaledTime = 0.02f;
            frame.Values[field] = 0f;
            plugin.PublishPastSceneSample(frame, false);
            plugin.SendPastSceneStates();
            Check(plugin.sent.Count == 3, label + " OFF published within 100ms");
            var assembler = new PastSceneWire.Assembler();
            var received = new List<PastSceneWire.Frame>();
            foreach (byte[] packet in plugin.sent)
            {
                PastSceneWire.Frame decoded = assembler.Accept(packet);
                if (decoded != null) received.Add(decoded);
            }
            Check(received.Count == 3 && received[0].Values[field] == 0f
                && received[1].Values[field] == activeValue && received[2].Values[field] == 0f,
                label + " short pulse survives production encoding and assembly");
            Check(received[0].Visible == received[1].Visible && received[1].Visible == received[2].Visible,
                label + " bypass does not depend on Frame.Visible");
            Time.unscaledTime = 0.03f;
            plugin.PublishPastSceneSample(frame, false);
            plugin.SendPastSceneStates();
            Check(plugin.sent.Count == 3, label + " unchanged control deduplicated");
            Time.unscaledTime = 0.05f;
            frame.Values[0] = 10f;
            plugin.PublishPastSceneSample(frame, false);
            plugin.SendPastSceneStates();
            Check(plugin.sent.Count == 3, label + " control transition retains motion throttle");
            Time.unscaledTime = 0.15f;
            plugin.PublishPastSceneSample(frame, false);
            plugin.SendPastSceneStates();
            Check(plugin.sent.Count == 4, label + " motion published when interval expires");
        }
        private static void TestPastSceneControls()
        {
            foreach (int field in new[] { 3, 4, 5 }) TestControlToggle(PastSceneWire.Rigidbody, field, 1f);
            foreach (int field in new[] { 10, 11, 12, 13, 14, 15, 16, 18, 22, 23, 24 })
                TestControlToggle(PastSceneWire.View, field, 1f);
            foreach (PastSceneWire.ViewFlags flag in Enum.GetValues(typeof(PastSceneWire.ViewFlags)))
                if (flag != PastSceneWire.ViewFlags.None) TestControlToggle(PastSceneWire.View, 25, (float)flag);
            TestControlToggle(PastSceneWire.View, 25, 63f);
        }
        private void TestShadowAndHatch()
        {
            var player = new PlayerController();
            SyncShadowBodyPosition(player, new Vector3 { x = 2, y = 3 });
            Check(player.specRigidbody.updates == 1, "shadow moving body updates colliders");
            for (int frame = 0; frame < 100; frame++) SyncShadowBodyPosition(player, new Vector3 { x = 2, y = 3 });
            Check(player.specRigidbody.updates == 1, "stationary shadow skips collider work");
            SyncShadowBodyPosition(player, new Vector3 { x = 3, y = 3 });
            Check(player.specRigidbody.updates == 2, "shadow motion resumes collider updates");
            var native = new NativeHatch();
            var owner = new TreadnaughtOwner();
            var iterator = new TreadnaughtIterator(this, owner, native);
            Check(iterator.MoveNext() && captured == native.Flyer, "flyer captured from native iterator field");
            iterator.MoveNext();
            Check(captures == 1 && owner.sources.Count == 1, "hatch captured once without scene scans");
            Check(treadnaughtScope == null && !treadnaughtPoolScope, "iterator scope restored");
        }
        private void TestScanScheduling()
        {
            Time.unscaledTime = 0;
            for (int frame = 0; frame < 5; frame++)
            {
                int before = UnityEngine.Object.scans;
                TestDiscoveryTick();
                Check(UnityEngine.Object.scans - before <= 1, "discovery at most one scene scan per frame");
                Time.unscaledTime += 0.02f;
            }
            Check(controllers == 4, "initial four directors discovered");
            for (int frame = 0; frame < 500; frame++) { Time.unscaledTime += 0.02f; TestDiscoveryTick(); }
            Check(UnityEngine.Object.scans == 4, "normal gameplay does not repeat global director discovery");
            pastSceneViewFlags = PastSceneWire.ViewFlags.Ark;
            pastSceneDiscoverAt = 0;
            for (int frame = 0; frame < 5; frame++) { Time.unscaledTime += 0.02f; TestDiscoveryTick(); }
            Check(controllers == 9, "late Ark activation reopens discovery");
            for (int frame = 0; frame < 5; frame++)
            {
                TestMaintenanceTick(0.02f);
                for (int task = 0; task < 5; task++)
                    Check(maintenanceCalls[task] == (task <= frame ? 1 : 0), "world maintenance runs on separate frames");
            }
            for (int frame = 0; frame < 25; frame++) TestMaintenanceTick(0.02f);
            Check(maintenanceCalls[0] == 1 && maintenanceCalls[4] == 1, "maintenance retains slow cadence");
        }
        public static int Main()
        {
            try
            {
                var plugin = new EtgMultiplayerPlugin();
                plugin.TestPastScene();
                TestPastSceneControls();
                plugin.TestEnvironment();
                plugin.TestShadowAndHatch();
                plugin.TestScanScheduling();
                Console.WriteLine("SCENE_20261201 checks=" + checks + " failures=0");
                return 0;
            }
            catch (Exception error) { Console.WriteLine(error); return 1; }
        }
    }
}
