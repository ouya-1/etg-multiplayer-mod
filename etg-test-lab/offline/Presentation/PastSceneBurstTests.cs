using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

public static class SpawnManager
{
    public static GameObject Spawned;
    public static int threeCalls, fourCalls;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation)
    { threeCalls++; return Spawned; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation, bool ignoresPools)
    { fourCalls++; return Spawned; }
}
public class AIActor : Component { }
public class BasicBeamController : Component
{
    public enum BeamState { Idle, Firing }
    public BeamState State;
    public bool HitsPlayers;
}
public class BossFinalRogueDeathController : Component
{
    public List<GameObject> explosionVfx = new List<GameObject>();
    public List<GameObject> bigExplosionVfx = new List<GameObject>();
    public GameObject DeathStarExplosionVFX;
}
public class BossFinalMarineDeathController : Component
{
    public List<GameObject> explosionVfx = new List<GameObject>();
    public List<GameObject> bigExplosionVfx = new List<GameObject>();
}
public class LichDeathController : Component { public GameObject HellDragVFX; }
public class HellDraggerArbitrary : Component { public GameObject HellDragVFX; }
public class dfPanel { }
public class PlayerController
{
    public void WarpToPoint(Vector2 position, bool first, bool second) { }
    public void DoSpinfallSpawn(float value) { }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
    public PlayerController PrimaryPlayer;
    public Dungeon Dungeon = new Dungeon();
}
public class Dungeon { public DungeonData data = new DungeonData(); }
public class DungeonData
{
    public CellData this[IntVector2 point] { get { return new CellData(); } }
    public bool CheckInBoundsAndValid(int horizontal, int vertical) { return false; }
}
public struct IntVector2 { public IntVector2(int horizontal, int vertical) { } }
public enum CellType { PIT }
public class CellData { public CellType type; public bool IsPlayerInaccessible, fallingPrevented; }
public class EndTimesNebulaController : Component
{
    public void BecomeActive() { }
    public void BecomePartiallyActive() { }
    public void BecomeInactive(bool value) { }
}
public class DungeonDoorController : Component
{
    public bool IsOpen;
    public void SetSealedSilently(bool value) { }
    public void Open() { }
    public void Close() { }
}
public class SpeculativeRigidbody : Component
{
    public delegate void OnTriggerDelegate();
    public OnTriggerDelegate OnTriggerCollision;
    public bool enabled, CollideWithOthers, CollideWithTileMap;
    public void Reinitialize() { }
}
public class WarpPointHandler : Component { public bool DISABLED_TEMPORARILY; }
public class DimensionFogController : Component
{
    public enum State { Idle, Active }
    public State m_state;
    public bool enabled;
    public float radius, targetRadius;
    public bool IsActive { get { return m_state == State.Active; } }
}
public class BulletPastRoomController : Component
{
    public SpeculativeRigidbody ThroneRoomDoorTrigger;
    public WarpPointHandler ExitWarp;
    public SpeculativeRigidbody AgunimFlightCollider;
    public void TriggerAgumimFloorBreak() { }
    public void HandleFlightCollider() { }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        bool IsSequentialPastTransitionLocked() { return false; }
        static partial void OnPastSceneObstacleReinitialized(object obstacle);
        private sealed class PastSceneBody { public AIActor Actor; public GameObject Root; }
        private sealed class PastSceneSend { public byte[][] Packets; public int Next; }
        private static EtgMultiplayerPlugin Instance;
        private bool hosting = true, IsClient, sessionStarted = true, pastSceneActive, settlementPending, settlementFinalized, pastSceneApplyingControl;
        private int hostFloorCounter = 3, myFloor = 3;
        private const byte ProtocolRevision = 255;
        private uint pastSceneSequence, pastSceneNextId = 32;
        private float pastSceneDiscoverAt;
        private int pastSceneDiscoverStage;
        private long pastSceneSent, pastSceneReceived, pastBodyPackets, pastBodyFramesClient, pastBodyBlocked,
            pastBodyEndsClient, pastBodyEndsSynthetic, pastBodyEndsRenderer, pastBodyNullFrames, pastBodyFrames;
        private string pastBodyEndFirst, pastBodyLast;
        private PastSceneWire.Frame pastSceneViewFrame, pastScenePlayerFrame, pastSceneWorldFrame;
        private PastSceneWire.ViewFlags pastSceneViewFlags;
        private readonly Dictionary<Renderer, PastSceneSource> hostPastSceneSources = new Dictionary<Renderer, PastSceneSource>();
        private readonly Dictionary<string, Renderer> localPastSceneSources = new Dictionary<string, Renderer>();
        private readonly Dictionary<Renderer, bool> localArkSceneRenderers = new Dictionary<Renderer, bool>();
        private readonly Dictionary<string, uint> pastSceneIds = new Dictionary<string, uint>();
        private readonly HashSet<GameObject> pastSceneVfxPrefabs = new HashSet<GameObject>();
        private readonly Dictionary<int, PastSceneBody> pastSceneBodies = new Dictionary<int, PastSceneBody>();
        private readonly Dictionary<uint, byte[][]> pastSceneControls = new Dictionary<uint, byte[][]>();
        private readonly Dictionary<uint, byte[][]> pastSceneLatestStates = new Dictionary<uint, byte[][]>();
        private readonly Dictionary<uint, PastSceneSend> pastSceneSends = new Dictionary<uint, PastSceneSend>();
        private readonly Dictionary<uint, PastSceneVisual> pastSceneViews = new Dictionary<uint, PastSceneVisual>();
        private readonly HashSet<uint> pastSceneEndedViews = new HashSet<uint>();
        private readonly HashSet<int> pastSceneEndedBodies = new HashSet<int>();
        private readonly Dictionary<string, Component> localPastSceneTargets = new Dictionary<string, Component>();
        private readonly Dictionary<uint, PastSceneWire.Frame> pastSceneDeferredTargets = new Dictionary<uint, PastSceneWire.Frame>();
        private readonly PastSceneWire.Assembler pastSceneAssembler = new PastSceneWire.Assembler();
        private readonly List<byte[]> sentPackets = new List<byte[]>();
        private enum RetiringVisualReason { ClipDone }
        private void ReleasePastSceneBody(int id, RetiringVisualReason reason) { }
        private void ApplyPastSceneDialogue(PastSceneWire.Frame frame) { }
        private void ApplyPastClockhair(PastSceneWire.Frame frame) { }
        private void ApplyPastSceneLabel(PastSceneWire.Frame frame) { }
        private void ApplyPastSceneCredits(PastSceneWire.Frame frame) { }
        private void ApplyPastSceneCamera(PastSceneWire.Frame frame) { }
        private void ApplyPastSceneTunnel(PastSceneWire.Frame frame) { }
        private void OpenClientPastVictoryPage() { }
        private void ReceiveHostVictoryOutcome() { throw new InvalidOperationException("Victory is outside burst coverage."); }
        private Texture ResolvePastSceneTexture(string name) { return new Texture { name = name }; }
        private bool TryFindEnemyActor(AIActor actor, out int id) { id = 7; return true; }
        private void LogBoth(string message) { }
        private static string BossChildPath(Transform child, Transform root) { return child == root ? "" : "child"; }
        private bool BroadcastWorldPacket(byte[] packet) { sentPackets.Add(packet); return true; }
        private static int checks, failures;
        private static void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
        private static GameObject Effect(string name)
        {
            var effect = new GameObject(name);
            var mesh = new Mesh { vertices = new[] { new Vector3(0, 0, 0), new Vector3(2, 0, 0), new Vector3(0, 3, 0) }, subMeshCount = 1 };
            mesh.SetTriangles(new[] { 0, 1, 2 }, 0);
            effect.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = effect.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = new Material(ShaderCache.Acquire("Brave/LitTk2dCustomFalloff"));
            renderer.sharedMaterial.mainTexture = new Texture { name = name };
            effect.transform.position = new Vector3(7, 11, -2);
            return effect;
        }
        private static void Burst(bool pilot, bool fourParameters)
        {
            Time.unscaledTime = 0f;
            var host = Instance = new EtgMultiplayerPlugin();
            var small = new GameObject("small");
            var big = new GameObject("big");
            var final = new GameObject("final");
            Component controller;
            if (pilot) controller = new BossFinalRogueDeathController { gameObject = new GameObject("pilot"),
                explosionVfx = new List<GameObject> { small }, bigExplosionVfx = new List<GameObject> { big }, DeathStarExplosionVFX = final };
            else controller = new BossFinalMarineDeathController { gameObject = new GameObject("marine"),
                explosionVfx = new List<GameObject> { small }, bigExplosionVfx = new List<GameObject> { big } };
            Check(PastSceneDeathPrefix(controller), "host death remains native");
            var client = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            int expected = 0;
            foreach (GameObject prefab in pilot ? new[] { small, big, final } : new[] { small, big })
            {
                var effect = SpawnManager.Spawned = Effect(prefab.name);
                if (fourParameters) SpawnManager.SpawnVFX(prefab, effect.transform.position, new Quaternion(), false);
                else SpawnManager.SpawnVFX(prefab, effect.transform.position, new Quaternion());
                expected++;
                Check(host.hostPastSceneSources.Count == expected, "registered explosion was not captured from " + (fourParameters ? "four" : "three") + " parameter SpawnVFX");
                PastSceneActorEffectPostfix(prefab, effect);
                Check(host.hostPastSceneSources.Count == expected, "same renderer is registered once");
                Time.unscaledTime += 0.125f;
                foreach (PastSceneSource source in host.hostPastSceneSources.Values)
                {
                    Vector3 position = source.Renderer.transform.position;
                    source.Renderer.transform.position = new Vector3(position.x + 1, position.y, position.z);
                }
                host.SampleRendererSources(); host.SendPastSceneStates();
                foreach (byte[] packet in host.sentPackets)
                {
                    client.HandlePastScene(packet);
                    client.HandlePastScene(packet);
                }
                host.sentPackets.Clear();
                Check(client.pastSceneViews.Count == expected, "registered effect reaches client visual once despite duplicate packets");
                var replay = GameObject.Created.Last();
                Check(replay.transform.position.y == 11 && replay.GetComponent<MeshFilter>().sharedMesh.vertices[2].y == 3,
                    "captured pose and mesh replay");
            }
            foreach (Renderer renderer in host.hostPastSceneSources.Keys) UnityEngine.Object.Destroy(renderer);
            host.SampleRendererSources();
            foreach (byte[] packet in host.sentPackets) client.HandlePastScene(packet);
            Check(host.hostPastSceneSources.Count == 0 && client.pastSceneViews.Count == 0
                && client.pastSceneEndedViews.Count == expected, "source death publishes End and disposes each replay");
            Check(client.pastSceneReceived == expected * (expected + 1) / 2 + expected,
                "each sampling pass and terminal arrive once despite duplicate packets");
            SpawnManager.Spawned = Effect("unregistered");
            SpawnManager.SpawnVFX(new GameObject("unregistered"), new Vector3(), new Quaternion());
            Check(host.hostPastSceneSources.Count == 0, "unregistered effects remain outside channel");
            Instance = client; SpawnManager.SpawnVFX(small, new Vector3(), new Quaternion());
            Check(client.hostPastSceneSources.Count == 0, "client cannot capture");
        }
        private static void Run(string name, Action action)
        { try { action(); Console.WriteLine("PASS " + name); } catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + ": " + error.Message); } }

        private void DeliverSamples(EtgMultiplayerPlugin client, float now)
        {
            Time.unscaledTime = now;
            SampleRendererSources();
            SendPastSceneStates();
            foreach (byte[] packet in sentPackets) client.HandlePastScene(packet);
            sentPackets.Clear();
        }

        private static void InPlaceRendererEdits()
        {
            var host = new EtgMultiplayerPlugin();
            var client = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            GameObject effect = Effect("in-place");
            effect.AddComponent<tk2dBaseSprite>().spriteId = 14;
            Renderer renderer = effect.GetComponent<MeshRenderer>();
            Mesh mesh = effect.GetComponent<MeshFilter>().sharedMesh;
            Material material = renderer.sharedMaterial;
            material.SetFloat("_EmissivePower", 1f);
            Time.unscaledTime = 0f;
            host.RegisterPastSceneObject(effect, "in-place");
            uint id = host.hostPastSceneSources[renderer].Id;
            host.DeliverSamples(client, 0f);
            PastSceneVisual view = client.pastSceneViews[id];
            Renderer remoteRenderer = view.RootTransform.GetComponent<MeshRenderer>();
            Check(view.CurrentMesh.vertices[2].y == 3f && remoteRenderer.sharedMaterial.GetFloat("_EmissivePower") == 1f,
                "initial visible mesh and material reached the client");

            Time.unscaledTime = 0.025f;
            mesh.vertices[2] = new Vector3(0f, 7f, 0f);
            material.SetFloat("_EmissivePower", 5f);
            host.DeliverSamples(client, 0.125f);
            Check(view.CurrentMesh.vertices[2].y == 7f && remoteRenderer.sharedMaterial.GetFloat("_EmissivePower") == 5f,
                "the next eligible sample captured in-place geometry and material with unchanged identity");

            Time.unscaledTime = 0.175f;
            mesh.vertices[2] = new Vector3(0f, 3f, 0f);
            material.SetFloat("_EmissivePower", 1f);
            host.DeliverSamples(client, 0.24f);
            Check(view.CurrentMesh.vertices[2].y == 3f && remoteRenderer.sharedMaterial.GetFloat("_EmissivePower") == 1f,
                "the 150ms edit and restoration reached the client before the former 250ms capture");

            renderer.enabled = false;
            host.DeliverSamples(client, 0.25f);
            Check(!view.RendererEnabled, "visibility drop bypasses the 100ms publication gate");
            mesh.vertices[2] = new Vector3(0f, 9f, 0f);
            renderer.enabled = true;
            host.DeliverSamples(client, 0.27f);
            Check(view.RendererEnabled && view.CurrentMesh.vertices[2].y == 9f,
                "visibility restoration bypasses the gate with fresh geometry");
        }

        private static void DeliverFog(EtgMultiplayerPlugin client, uint sequence, float now, float radius)
        {
            Time.unscaledTime = now;
            var frame = new PastSceneWire.Frame { Kind = PastSceneWire.Fog, Id = 41, Sequence = sequence,
                Floor = (ushort)client.myFloor, Source = "marine-fog/", Values = new[] { radius, radius + 1f, 1f } };
            foreach (byte[] packet in PastSceneWire.Encode(frame, ProtocolRevision)) client.HandlePastScene(packet);
        }

        private static void DestroyedCachedFog(bool cached)
        {
            var client = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            var dead = new GameObject("expired-fog").AddComponent<DimensionFogController>();
            var survivor = new GameObject("surviving-fog").AddComponent<DimensionFogController>();
            var replacement = new GameObject("replacement-fog").AddComponent<DimensionFogController>();
            UnityEngine.Object.SceneQuery<DimensionFogController>.Calls = 0;
            UnityEngine.Object.SceneQuery<DimensionFogController>.Results = new[] { dead, survivor };
            DeliverFog(client, 1, 0f, 4f);
            Check(dead.enabled && dead.IsActive && dead.radius == 4f, "the live entry was included in the first scan");
            UnityEngine.Object.Destroy(dead);
            Check(dead == null && !ReferenceEquals(dead, null), "the cached entry is a destroyed Unity fake-null");
            UnityEngine.Object.SceneQuery<DimensionFogController>.Results = new[] { survivor, replacement };
            DeliverFog(client, 2, 0.1f, 9f);
            Check(survivor.radius == 9f && survivor.targetRadius == 10f, "destroyed entry did not abort delivery to the next live fog");
            if (cached)
                Check(!replacement.enabled && UnityEngine.Object.SceneQuery<DimensionFogController>.Calls == 1,
                    "no global replacement scan in the same half-second window");
            DeliverFog(client, 3, 0.51f, 15f);
            Check(replacement.enabled && replacement.IsActive && replacement.radius == 15f, "replacement discovered on the next scan");
            if (cached)
                Check(UnityEngine.Object.SceneQuery<DimensionFogController>.Calls == 2, "one recovery scan at the original cadence");
            UnityEngine.Object.SceneQuery<DimensionFogController>.Results = new DimensionFogController[0];
        }

        public static int Main(string[] args)
        {
            var plugin = new EtgMultiplayerPlugin();
            plugin.InstallSpawnHooks(new Harmony("etgm.past.bursts.tests"));
            Run("pilot native three-param", delegate { Burst(true, false); });
            Run("marine native three-param", delegate { Burst(false, false); });
            Run("pilot retained four-param", delegate { Burst(true, true); });
            Run("marine retained four-param", delegate { Burst(false, true); });
            Run("150ms geometry and material edits with unchanged native identity", InPlaceRendererEdits);
            Run("destroyed cached fog and replacement", delegate { DestroyedCachedFog(args.Length == 0); });
            Console.WriteLine("PAST_BURSTS checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
