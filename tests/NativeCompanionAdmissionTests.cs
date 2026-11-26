using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
using HarmonyLib;

namespace UnityEngine
{
    public class Object
    {
        public static Func<GameObject, GameObject> Factory;
        public static T Instantiate<T>(T prefab, Vector3 position, Quaternion rotation) where T : Object
        { return (T)(Object)Factory((GameObject)(Object)prefab); }
        public static void Destroy(Object value) { ((GameObject)value).destroyed = true; }
    }
    public class GameObject : Object { public bool destroyed; }
    public struct Vector3 { public float x, y, z; }
    public struct Quaternion { }
    public static class Time { public static float unscaledTime, realtimeSinceStartup; }
}
namespace HarmonyLib
{
    public class CodeInstruction
    {
        public OpCode opcode; public object operand;
        public readonly List<Label> labels = new List<Label>();
        public CodeInstruction(OpCode op, object arg) { opcode = op; operand = arg; }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type t, string name, Type[] args = null)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            return args == null ? t.GetMethod(name, flags) : t.GetMethod(name, flags, null, args, null);
        }
    }
    public class HarmonyMethod { public MethodInfo method; public HarmonyMethod(MethodInfo value) { method = value; } }
    public class Harmony
    {
        public readonly List<MethodBase> targets = new List<MethodBase>();
        public void Patch(MethodBase target, HarmonyMethod transpiler = null)
        { if (target == null || transpiler == null || transpiler.method == null) throw new Exception("null hook"); targets.Add(target); }
    }
}
public class CompanionController { }
public class HealthHaver { public bool IsDead; }
public static class BraveTime { public static float ScaledTimeSinceStartup; }
public class AIActor
{
    public GameObject gameObject = new GameObject();
    public PlayerController CompanionOwner;
    public CompanionController controller;
    public HealthHaver healthHaver = new HealthHaver();
    // #412/#94（283c65e0）让 HandleEnemyRemove 在交出身体前把最后一个权威位置
    // 写回 `st.actor.transform.position`；切片编译需要这两个成员。
    public Transform transform = new Transform();
    public T GetComponent<T>() where T : class { return controller as T; }
}
public class Transform { public Vector3 position; }
public class PlayerController { public List<AIActor> companions = new List<AIActor>(); }
public class GameManager
{
    public static bool HasInstance;
    public static GameManager Instance;
    public PlayerController PrimaryPlayer, SecondaryPlayer;
}
public class CompanionItem { private void CreateCompanion(PlayerController owner) { } }
public class ActiveSummonItem { private void CreateCompanion(PlayerController owner) { } }
public class CompanionSynergyProcessor { private void CreateCompanion(PlayerController owner) { } }
public class MulticompanionItem { private void CreateNewCompanion(PlayerController owner) { } }
public static class SpawnManager
{
    public static bool throws;
    public static bool Despawn(GameObject go) { if (throws) throw new Exception("despawn"); return false; }
}
namespace EtgMultiplayer
{
    public struct PeerHandle { }
    public class FrameWorkGovernor
    {
        public const int WorkClassControl = 1;
        public double WorkEstimateMs(int c) { return 0; }
        public bool TryReserveWork(int c, double e, double t) { return true; }
        public void NoteWorkDeferred(int c) { }
        public void SettleWork(int c, double e, double t) { }
    }
    public static class ProjectileDescriptorWire
    {
        public static byte[] BuildTerminalDefinition(uint m, byte r, ushort id, uint c, uint f) { return new byte[0]; }
    }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient, sessionStarted = true;
        private int hostFloorCounter = 2, myFloor = 2;
        private long companionAdmissionSuppressed, companionReplicaRetired, companionReplicaRetiredClient;
        private const uint Magic = 1;
        private const byte MsgEnemyRemove = 0x11, ProtocolRevision = 108, DeathFlagsBoss = 1, DeathFlagsStreamedBoss = 2;
        private class EnemyState { public AIActor actor; public int floor = 2; public string guid = "test"; public ushort wireId; public float lastPacket = -99f; public Vector3 net; public bool displacerImage; }
        private struct EnemyDeathDescriptor { }
        private class Lifetime { public bool IsReplica; public bool Finished(float t, float gameTime = 0f) { return false; } }
        private class BossChildrenRetirement { public Lifetime lifetime = new Lifetime(); }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<int> scratchDisplacerImageIds = new List<int>();
        private readonly Dictionary<int, BossChildrenRetirement> bossChildrenRetirements = new Dictionary<int, BossChildrenRetirement>();
        private readonly HashSet<int> pendingToadieEvents = new HashSet<int>();
        private readonly Dictionary<int, byte[]> pendingEnemySpawns = new Dictionary<int, byte[]>();
        private readonly Dictionary<int, float> pendingEnemySpawnAt = new Dictionary<int, float>(), pendingEnemyPoses = new Dictionary<int, float>();
        private readonly Dictionary<int, EnemyDeathDescriptor> pendingDeathDescriptors = new Dictionary<int, EnemyDeathDescriptor>();
        private readonly Dictionary<int, float> replicaDiscardDeadlines = new Dictionary<int, float>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private readonly TombstoneLedger exactDeadEnemyIds = new TombstoneLedger();
        private readonly List<AIActor> admitted = new List<AIActor>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly HashSet<int> children = new HashSet<int>(), spectres = new HashSet<int>();
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private readonly System.Diagnostics.Stopwatch profileClock = new System.Diagnostics.Stopwatch();
        private int missingOwnerDescriptorDrops, deathDescriptorMisses, deathEffects, terminalReserveRefusals, terminalDescriptorReplies, logs;
        private float terminalToCollisionOffMs, terminalToCollisionOffMaxMs;
        private uint descriptorCatalogFingerprint;
        private bool observerThrows, loggerThrows;
        private bool lastDeathImageRole;
        private void LogBoth(string value) { if (loggerThrows) throw new Exception("logger"); logs++; }
        private void OnEnemyEnabled(AIActor actor)
        {
            if (observerThrows && companionInstantiation == null) throw new Exception("observer");
            AdmissionGuard(actor);
        }
        private void RememberDeadEnemyGuid(int id, string guid) { }
        private string DeadEnemyGuid(int id) { return null; }
        private void BuryEnemyId(int id) { exactDeadEnemyIds.Add(id); }
        private void ProfileEntityRecords(int n) { }
        private void DropReplicaBodyParts(int id) { }
        private void DropReplicaBodyPartsFor(AIActor actor) { }
        private void DropEnemyFlash(int id, AIActor actor) { }
        private void DropEnemyStatusVfx(int id) { }
        private void RestoreLichCosmic(int id) { }
        private void DropEnemyLaser(int id) { }
        private void DropDaggerReticles(int id) { }
        private void DropBeholsterCharge(int id) { }
        private void DropMimicBeam(int id) { }
        private void DropBossActorVisual(int id) { }
        private void DropMeduziRoot(int id) { }
        private void DropTreadnaughtPresentation(int id) { }
        private void NoteEnemyVfxDying(int id, AIActor actor) { }
        private bool TryRetainDemonWallDeath(int id, EnemyState state) { deathEffects++; return false; }
        private bool TryRetainPastSceneTerminal(int id, AIActor actor) { return false; }
        private void DropBossChildren(int id, bool destroy) { children.Remove(id); }
        private void RemoveSpectreView(int id) { spectres.Remove(id); }
        private bool TryRetainStreamedBossTerminal(int id, AIActor actor, byte flags) { deathEffects++; return false; }
        private bool TryBeginBashelliskDeathView(int id, AIActor actor) { deathEffects++; return false; }
        private void ReplayBossDeathShow(EnemyState state) { deathEffects++; }
        private void BeginCorpseGrace(int id, EnemyState state) { deathEffects++; lastDeathImageRole = state.displacerImage; }
        private bool HasCorpseGrace(int id) { return false; }
        private void ReplayEnemyDeathVisuals(EnemyState state, EnemyDeathDescriptor? desc) { deathEffects++; }
        private byte[] BuildEnemyDefinition(int id, EnemyState state) { return new byte[] { (byte)id }; }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private uint CatalogIdFor(string guid, int a, int b, int c, int d) { return 0; }
        private double ProfileSeconds(long value) { return 0; }

        private static int checks, failures;
        private static void Check(bool value, string label)
        { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + label); } }
        private static EtgMultiplayerPlugin New(bool client)
        {
            GameManager.HasInstance = false; GameManager.Instance = null;
            SpawnManager.throws = false; Time.unscaledTime = 0;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin(); p.IsClient = client; Instance = p; return p;
        }
        private static GameObject Create() { return InstantiateCompanion(new GameObject(), new Vector3(), new Quaternion()); }
        private void AddReplica(int id)
        {
            enemyStates[id] = new EnemyState { actor = new AIActor() };
            pendingEnemySpawns[id] = new byte[10]; pendingEnemySpawnAt[id] = 1; pendingEnemyPoses[id] = 1;
            pendingDeathDescriptors[id] = new EnemyDeathDescriptor(); missingEnemyIds.Add(id);
            children.Add(id); spectres.Add(id);
        }
        private void Request(params int[] ids)
        {
            byte[] packet = new byte[8 + ids.Length * 2]; packet[6] = (byte)ids.Length;
            for (int i = 0; i < ids.Length; i++) Array.Copy(BitConverter.GetBytes((ushort)ids[i]), 0, packet, 8 + 2 * i, 2);
            HandleEnemyRequest(packet, new PeerHandle());
        }
        private static void CreationTests()
        {
            foreach (bool client in new bool[] { false, true })
            {
                EtgMultiplayerPlugin p = New(client);
                AIActor companion = new AIActor(), ordinary = new AIActor();
                UnityEngine.Object.Factory = delegate(GameObject prefab)
                { p.OnEnemyEnabled(companion); p.OnEnemyEnabled(companion); p.OnEnemyEnabled(ordinary); return companion.gameObject; };
                Check(ReferenceEquals(Create(), companion.gameObject), "native return identity preserved");
                Check(!p.admitted.Contains(companion) && p.companionAdmissionSuppressed == 1, "exact late-initialized companion suppressed on both roles");
                Check(p.admitted.Count == 1 && p.admitted[0] == ordinary, "unrelated nested enemy admitted once");
                Check(companion.CompanionOwner == null && !companion.gameObject.destroyed, "native companion gameplay untouched");
                Check(companionInstantiation == null, "scope restored on success");
            }
            {
                EtgMultiplayerPlugin p = New(false);
                AIActor outer = new AIActor(), inner = new AIActor(), enemy = new AIActor(); int calls = 0;
                UnityEngine.Object.Factory = delegate(GameObject prefab)
                {
                    if (++calls == 1) { p.OnEnemyEnabled(outer); Create(); p.OnEnemyEnabled(outer); return outer.gameObject; }
                    p.OnEnemyEnabled(inner); p.OnEnemyEnabled(enemy); return inner.gameObject;
                };
                Create();
                Check(p.admitted.Count == 1 && p.admitted[0] == enemy && p.companionAdmissionSuppressed == 2,
                    "nested exact result scopes preserve outer ownership");
            }
            foreach (bool observerError in new bool[] { false, true })
            {
                EtgMultiplayerPlugin p = New(false); Exception native = new Exception("native"), caught = null;
                AIActor enemy = new AIActor(); p.observerThrows = observerError; p.loggerThrows = observerError;
                UnityEngine.Object.Factory = delegate(GameObject prefab) { p.OnEnemyEnabled(enemy); throw native; };
                try { Create(); } catch (Exception error) { caught = error; }
                Check(ReferenceEquals(native, caught), "native exception survives observer and logger failures");
                Check(companionInstantiation == null, "scope restored on native exception");
                if (!observerError) Check(p.admitted.Contains(enemy), "failed instantiate does not suppress unrelated enemy");
            }
            for (int guard = 0; guard < 4; guard++)
            {
                EtgMultiplayerPlugin p = New(guard == 3); AIActor enemy = new AIActor();
                UnityEngine.Object.Factory = delegate(GameObject prefab)
                {
                    p.OnEnemyEnabled(enemy);
                    if (guard == 0) p.sessionStarted = false;
                    if (guard == 1) p.hostFloorCounter++;
                    if (guard == 2) p.ResetAdmission();
                    if (guard == 3) p.myFloor++;
                    return new GameObject();
                };
                Create();
                Check(p.admitted.Count == 0, "in-flight world guard " + guard);
            }
            {
                EtgMultiplayerPlugin p = New(false); p.sessionStarted = false; AIActor actor = new AIActor();
                UnityEngine.Object.Factory = delegate(GameObject prefab) { p.OnEnemyEnabled(actor); return actor.gameObject; };
                Create(); Check(p.admitted.Contains(actor) && companionInstantiation == null, "inactive session preserves normal native call");
            }
        }
        private static void AffiliationTests()
        {
            EtgMultiplayerPlugin p = New(false); AIActor actor = new AIActor();
            Check(!CompanionAdmission.ActorIsCompanion(null) && !CompanionAdmission.ActorIsCompanion(actor), "ordinary enemy affiliation preserved");
            actor.CompanionOwner = new PlayerController(); Check(CompanionAdmission.ActorIsCompanion(actor), "owner affiliation");
            actor.CompanionOwner = null; actor.controller = new CompanionController(); Check(CompanionAdmission.ActorIsCompanion(actor), "controller affiliation");
            actor.controller = null; GameManager.HasInstance = true;
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController(), SecondaryPlayer = new PlayerController() };
            GameManager.Instance.PrimaryPlayer.companions.Add(actor); Check(CompanionAdmission.ActorIsCompanion(actor), "primary list affiliation");
            GameManager.Instance.PrimaryPlayer.companions.Clear(); GameManager.Instance.SecondaryPlayer.companions.Add(actor);
            Check(CompanionAdmission.ActorIsCompanion(actor), "secondary list affiliation");
            actor.healthHaver.IsDead = true; EnemyState state = new EnemyState { actor = actor };
            Check(p.TryRetireCompanionEnemy(9, state), "converted dead actor silently retires");
            Check(p.TryRetireCompanionEnemy(9, null) && p.companionReplicaRetired == 1, "retirement idempotent after actor lost");
            p.ResetAdmission(); Check(!p.silentRetiredEnemyIds.Contains(9), "floor reset clears silent ledger");
            p.IsClient = true; Check(!p.TryRetireCompanionEnemy(9, state), "client cannot originate retirement");
            p.IsClient = false; state.floor--; Check(!p.TryRetireCompanionEnemy(9, state), "stale floor cannot retire");
        }
        private static void WireTests()
        {
            EtgMultiplayerPlugin host = New(false); AIActor actor = new AIActor { CompanionOwner = new PlayerController() };
            host.enemyStates[9] = new EnemyState { actor = actor };
            host.Request(9);
            Check(host.sent.Count == 1 && host.sent[0].Length == 11 && host.sent[0][10] == 4,
                "repair before sweep cannot publish companion definition");
            byte[] removal = host.BuildEnemyRemovalPacket(new List<int> { 9, 10 }, 0, 2, new List<int> { 9, 10 }, null);
            Check(removal[10] == 4 && removal[13] == 1, "shared builder silent flag excludes death flags");
            host.enemyStates.Remove(9); host.sent.Clear(); Time.unscaledTime = 10000; host.Request(9);
            Check(host.sent.Count == 1 && host.sent[0][10] == 4, "repair after expiry retains silent semantics");
            host.enemyStates[10] = new EnemyState { actor = new AIActor() }; host.sent.Clear(); host.Request(10);
            Check(host.sent.Count == 1 && host.sent[0].Length == 1, "ordinary enemy repair unchanged");
            host.ResetAdmission(); Check(host.BuildEnemyRemovalPacket(new List<int> { 9 }, 0, 1, null, null)[10] == 0, "new floor may reuse id");
            for (int f = 0; f < 256; f++)
            {
                byte[] data = new byte[11]; data[6] = 1; data[10] = (byte)f;
                Check(CompanionAdmission.IsRemovalPacket(data) == (f <= 4 || (f >= 8 && f <= 11)), "known removal flags " + f);
            }
            Check(!CompanionAdmission.IsRemovalPacket(null) && !CompanionAdmission.IsRemovalPacket(new byte[7]), "short removal rejected");
            byte[] legacy = new byte[10]; legacy[6] = 1; Check(!CompanionAdmission.IsRemovalPacket(legacy), "legacy two-byte removal rejected");
            EtgMultiplayerPlugin client = New(true); client.AddReplica(9); GameObject replica = client.enemyStates[9].actor.gameObject;
            removal = host.BuildEnemyRemovalPacket(new List<int> { 9 }, 0, 1, null, null); removal[10] = 4;
            client.HandleEnemyRemove(removal); client.HandleEnemyRemove(removal);
            Check(replica.destroyed && !client.enemyStates.ContainsKey(9), "receiver destroys only enemy replica");
            Check(client.deathEffects == 0 && client.deathDescriptorMisses == 0 && client.replicaDiscardDeadlines.Count == 0,
                "silent receiver avoids death corpse grace and accounting");
            Check(client.exactDeadEnemyIds.Contains(9) && !client.pendingEnemySpawns.ContainsKey(9)
                && !client.pendingEnemyPoses.ContainsKey(9) && !client.pendingEnemySpawnAt.ContainsKey(9)
                && !client.missingEnemyIds.Contains(9), "receiver buries id and clears rebuild queues");
            Check(!client.pendingDeathDescriptors.ContainsKey(9) && !client.children.Contains(9) && !client.spectres.Contains(9),
                "receiver clears owned presentation and descriptors");
            Check(client.companionReplicaRetiredClient == 1, "duplicate remove is idempotent");
            EtgMultiplayerPlugin delayed = New(true); delayed.AddReplica(12);
            delayed.pendingDeathDescriptors.Remove(12);
            byte[] imageRemoval = host.BuildEnemyRemovalPacket(new List<int> { 12 }, 0, 1, null, new List<int> { 12 });
            Check(imageRemoval[10] == CompanionAdmission.DeathFlagsDisplacerImage, "terminal carries image role");
            delayed.HandleEnemyRemove(imageRemoval);
            Check(delayed.lastDeathImageRole, "descriptorless death grace retains terminal image role");
            client.AddReplica(10); replica = client.enemyStates[10].actor.gameObject; removal[8] = 10; SpawnManager.throws = true;
            client.HandleEnemyRemove(removal); Check(replica.destroyed, "despawn exception still destroys replica");
            removal[8] = 11; removal[10] = 0; client.AddReplica(11); client.HandleEnemyRemove(removal);
            Check(client.deathEffects > 0, "ordinary terminal still takes death path");
        }
        private static void HookTests()
        {
            EtgMultiplayerPlugin p = New(false); Harmony harmony = new Harmony(); p.InstallCompanionAdmissionHooks(harmony);
            Check(harmony.targets.Count == 4, "all native private creation targets installed");
            MethodInfo native = typeof(UnityEngine.Object).GetMethod("Instantiate").MakeGenericMethod(typeof(GameObject));
            foreach (MethodBase target in harmony.targets)
            {
                int n = target.DeclaringType == typeof(ActiveSummonItem) ? 2 : 1;
                List<CodeInstruction> code = new List<CodeInstruction>();
                for (int i = 0; i < n; i++) code.Add(new CodeInstruction(OpCodes.Call, native));
                code[0].labels.Add(default(Label));
                var patched = CompanionCreationTranspiler(code, target).ToList();
                Check(patched.Count == n && patched.All(i => ((MethodInfo)i.operand).Name == "InstantiateCompanion")
                    && patched[0].labels.Count == 1, "exact native callsite replaced " + target.DeclaringType.Name);
                bool rejected = false;
                try { CompanionCreationTranspiler(new CodeInstruction[0], target).ToList(); }
                catch (InvalidOperationException) { rejected = true; }
                Check(rejected, "native call count drift rejected " + target.DeclaringType.Name);
            }
        }
        public static int Main()
        {
            foreach (Action test in new Action[] { CreationTests, AffiliationTests, WireTests, HookTests })
                try { test(); } catch (Exception error) { failures++; Console.WriteLine("UNEXPECTED " + error); }
            Console.WriteLine("Native companion admission: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
    }
}
