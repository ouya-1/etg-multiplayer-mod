param([Parameter(Mandatory = $true)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build'))
$allowedPrefix = $buildRoot.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if (-not $output.StartsWith($allowedPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'OutputDirectory must be a child of this worktree build directory'
}
if (Test-Path -LiteralPath $output) { throw "OutputDirectory must be fresh: $output" }
$null = New-Item -ItemType Directory -Path $output

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw "csc.exe not found: $compiler" }
$wire = Join-Path $project 'src\EtgMultiplayerFuselierTrapsWire.cs'
$packetSlice = Join-Path $project 'src\EtgMultiplayerPacketSlice.cs'
$wireTests = Join-Path $PSScriptRoot 'FuselierTrapWireTests.cs'

$protocolFixture = Join-Path $output 'FuselierWireProtocolFixture.cs'
$protocolSource = @'
using System;

namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const int MaxInnerPayload = 1164;
        public const byte Revision = 201;
        public const byte ScopeFloor = 2;

        public static byte ScopeOf(byte type)
        {
            return ScopeFloor;
        }
    }
}
'@
[IO.File]::WriteAllText($protocolFixture, $protocolSource, [Text.UTF8Encoding]::new($false))

$wireExe = Join-Path $output 'FuselierTrapWireTests.exe'
$wireCompileLog = Join-Path $output 'wire-compile.log'
& $compiler -nologo -langversion:5 -codepage:65001 "-out:$wireExe" $wireTests $wire $packetSlice $protocolFixture 2>&1 |
    Tee-Object -FilePath $wireCompileLog
if ($LASTEXITCODE -ne 0) { throw "wire test compile failed: $wireCompileLog" }
& $wireExe | Tee-Object -FilePath (Join-Path $output 'wire-run.log')
if ($LASTEXITCODE -ne 0) { throw 'wire test failed' }

$fixture = Join-Path $output 'FuselierTrapFixture.cs'
$fixtureSource = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
using HarmonyLib;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public class Object
    {
        private static int nextId = 100;
        private readonly int id = ++nextId;
        public Transform transform = new Transform();
        public static readonly List<GameObject> Destroyed = new List<GameObject>();
        public static Func<Object, Vector3, Object> InstantiateBody;

        public int GetInstanceID()
        {
            return id;
        }

        public static T Instantiate<T>(T prefab, Vector3 position, Quaternion rotation)
            where T : Object
        {
            T instance = InstantiateBody == null ? Activator.CreateInstance<T>()
                : InstantiateBody(prefab, position) as T;
            instance.transform.position = position;
            return instance;
        }

        public static void Destroy(Object value)
        {
            GameObject gameObject = value as GameObject;
            if (gameObject != null) Destroyed.Add(gameObject);
        }
    }

    public class Component : Object
    {
        public GameObject gameObject;

        public T GetComponent<T>() where T : Component
        {
            return gameObject == null ? null : gameObject.GetComponent<T>();
        }
    }

    public class Behaviour : Component { }
    public class MonoBehaviour : Behaviour { }

    public class GameObject : Object
    {
        private readonly List<Component> components = new List<Component>();
        public static readonly List<GameObject> Created = new List<GameObject>();

        public GameObject()
        {
            Created.Add(this);
        }

        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T();
            component.gameObject = this;
            components.Add(component);
            return component;
        }

        public T GetComponent<T>() where T : Component
        {
            if (this is T) return this as T;
            for (int index = 0; index < components.Count; index++)
                if (components[index] is T) return components[index] as T;
            return null;
        }
    }

    public class Transform
    {
        public Vector3 position;
    }

    public struct Vector3
    {
        public float x;
        public float y;
        public float z;

        public Vector3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public static Vector3 zero
        {
            get { return new Vector3(0f, 0f, 0f); }
        }

        public static Vector3 operator +(Vector3 left, Vector3 right)
        {
            return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z);
        }
    }

    public struct Vector2
    {
        public float x;
        public float y;

        public Vector2(float x, float y)
        {
            this.x = x;
            this.y = y;
        }

        public static implicit operator Vector3(Vector2 value)
        {
            return new Vector3(value.x, value.y, 0f);
        }
    }

    public struct Quaternion
    {
        public static Quaternion identity
        {
            get { return new Quaternion(); }
        }
    }

    public static class Mathf
    {
        public static float Max(float left, float right)
        {
            return left > right ? left : right;
        }

        public static int FloorToInt(float value)
        {
            return (int)Math.Floor(value);
        }
    }
}

public class TrapSpawnerController : UnityEngine.MonoBehaviour
{
    public UnityEngine.GameObject Trap;
    public UnityEngine.GameObject PoofVfx;
    public float AdditionalTriggerDelayTime = 0.1f;
    private readonly System.Collections.Generic.List<UnityEngine.GameObject> m_traps =
        new System.Collections.Generic.List<UnityEngine.GameObject>();

    internal System.Collections.Generic.List<UnityEngine.GameObject> Traps
    {
        get { return m_traps; }
    }

    internal System.Func<UnityEngine.Vector2, System.Collections.IEnumerator> SpawnBody;
    internal System.Func<UnityEngine.GameObject, System.Collections.IEnumerator> DestroyBody;

    public System.Collections.IEnumerator SpawnTrap(UnityEngine.Vector2 position)
    {
        return SpawnBody == null ? Empty() : SpawnBody(position);
    }

    public System.Collections.IEnumerator DestroyTrap(UnityEngine.GameObject trap)
    {
        return DestroyBody == null ? Empty() : DestroyBody(trap);
    }

    private static System.Collections.IEnumerator Empty()
    {
        yield break;
    }
}

public class AIActor : UnityEngine.MonoBehaviour { }

public class BasicTrapController : UnityEngine.MonoBehaviour
{
    public float Disabled;

    public void TemporarilyDisableTrap(float seconds)
    {
        Disabled = UnityEngine.Mathf.Max(seconds, Disabled);
    }
}

namespace Dungeonator
{
    public class RoomHandler
    {
    }

    public class CellData
    {
    }

    public class DungeonData
    {
        public readonly Dictionary<int, RoomHandler> Rooms = new Dictionary<int, RoomHandler>();

        public CellData this[int x, int y]
        {
            get { return new CellData(); }
        }

        public bool CheckInBoundsAndValid(IntVector2 cell)
        {
            return true;
        }

        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell)
        {
            RoomHandler room;
            return cell.x >= 0 && Rooms.TryGetValue(cell.x, out room) ? room : null;
        }
    }

    public struct IntVector2
    {
        public int x;
        public int y;

        public IntVector2(int x, int y)
        {
            this.x = x;
            this.y = y;
        }
    }
}

public class PlayerController
{
    public Dungeonator.RoomHandler CurrentRoom;
}

public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
    public Dungeon Dungeon;
}

public class Dungeon
{
    public Dungeonator.DungeonData data;
}

public class SpawnManager : UnityEngine.MonoBehaviour
{
    internal static Func<UnityEngine.GameObject, UnityEngine.Vector3, UnityEngine.Quaternion,
        UnityEngine.GameObject> Body;
    public static readonly List<UnityEngine.GameObject> Despawned =
        new List<UnityEngine.GameObject>();

    public static UnityEngine.GameObject SpawnVFX(UnityEngine.GameObject prefab,
        UnityEngine.Vector3 position, UnityEngine.Quaternion rotation)
    {
        UnityEngine.GameObject result = Body == null ? null : Body(prefab, position, rotation);
        if (result != null) result.transform.position = position;
        EtgMultiplayerPlugin.FuselierSpawnVfxPostfix(prefab, position, result);
        return result;
    }

    public static bool Despawn(UnityEngine.GameObject instance)
    {
        Despawned.Add(instance);
        UnityEngine.Object.Destroy(instance);
        return true;
    }
}

public class Harmony
{
    public void Patch(MethodInfo method, HarmonyMethod postfix = null)
    {
    }
}

namespace HarmonyLib
{
    public class HarmonyMethod
    {
        public HarmonyMethod(Type type, string name)
        {
        }
    }

    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        }

        public static MethodInfo Method(Type type, string name, Type[] arguments)
        {
            return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public
                | BindingFlags.NonPublic, null, arguments, null);
        }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient;
        public bool hosting = true;
        public bool sessionStarted = true;
        public int hostFloorCounter = 3;
        public int myFloor = 3;
        public readonly List<byte[]> sent = new List<byte[]>();
        internal readonly Dictionary<int, EnemyState> enemyStates =
            new Dictionary<int, EnemyState>();

        internal sealed class EnemyState
        {
            public AIActor actor;
        }

        private int EnemyIdForActor(AIActor actor)
        {
            foreach (KeyValuePair<int, EnemyState> pair in enemyStates)
                if (ReferenceEquals(pair.Value.actor, actor)) return pair.Key;
            return -1;
        }

        private void BroadcastWorldPacket(byte[] packet)
        {
            sent.Add(packet);
        }

        private const byte ProtocolRevision = WireProtocol.Revision;

        public void AddEnemyForTest(int id, AIActor actor)
        {
            enemyStates[id] = new EnemyState { actor = actor };
        }

        public void RemoveEnemyForTest(int id)
        {
            enemyStates.Remove(id);
        }

        public void HandleTrapForTest(byte[] packet)
        {
            HandleFuselierTraps(packet);
        }

        public void ClearTrapsForTest()
        {
            ClearFuselierTraps();
        }

        public void TickTrapsForTest()
        {
            TickFuselierTraps();
        }

        public int ReplicaCountForTest
        {
            get { return fuselierTrapReplicas.Count; }
        }

        public int PendingCountForTest(int enemy)
        {
            int count = 0;
            foreach (KeyValuePair<int, List<FuselierTrapWire.Record>> pair in fuselierTrapPending)
            {
                if (((pair.Key >> 16) & 0xFFFF) != enemy) continue;
                count += pair.Value.Count;
            }
            return count;
        }

        public int PoofCountForTest(int enemy)
        {
            List<FuselierTrapPoof> poofs;
            return fuselierTrapPoofs.TryGetValue(enemy, out poofs) ? poofs.Count : 0;
        }

        public UnityEngine.GameObject ReplicaInstanceForTest(int enemy, ushort ordinal)
        {
            int key = (enemy << 16) | ordinal;
            FuselierTrapReplica replica;
            return fuselierTrapReplicas.TryGetValue(key, out replica) ? replica.instance : null;
        }
    }
}
'@
[IO.File]::WriteAllText($fixture, $fixtureSource, [Text.UTF8Encoding]::new($false))

$runtime = Join-Path $output 'EtgMultiplayerFuselierTraps.partial.cs'
$runtimeSource = [IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerFuselierTraps.cs'))
[IO.File]::WriteAllText($runtime, $runtimeSource, [Text.UTF8Encoding]::new($false))

$cases = Join-Path $output 'FuselierTrapCaptureTests.cs'
$caseSource = @'
using System;
using System.Collections;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

public static class FuselierTrapCaptureTests
{
    private static int checks;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) throw new Exception(name);
    }

    private static EtgMultiplayerPlugin Host()
    {
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        plugin.IsClient = false;
        plugin.hosting = true;
        plugin.sessionStarted = true;
        EtgMultiplayerPlugin.Instance = plugin;
        return plugin;
    }

    private static EtgMultiplayerPlugin Client()
    {
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
        plugin.IsClient = true;
        plugin.hosting = false;
        plugin.sessionStarted = true;
        EtgMultiplayerPlugin.Instance = plugin;
        return plugin;
    }

    private static TrapSpawnerController Spawner(out AIActor actor)
    {
        GameObject root = new GameObject();
        actor = root.AddComponent<AIActor>();
        TrapSpawnerController spawner = root.AddComponent<TrapSpawnerController>();
        spawner.Trap = new GameObject();
        spawner.Trap.AddComponent<BasicTrapController>();
        spawner.PoofVfx = new GameObject();
        return spawner;
    }

    private static GameObject RealTrap(Vector3 position)
    {
        GameObject trap = new GameObject();
        trap.transform.position = position;
        trap.AddComponent<BasicTrapController>();
        return trap;
    }

    private static IEnumerator PoofThenTrap(TrapSpawnerController spawner, Vector3 position)
    {
        SpawnManager.SpawnVFX(spawner.PoofVfx, position + new Vector3(1f, 0f, 0f),
            Quaternion.identity);
        yield return null;
        spawner.Traps.Add(RealTrap(position));
    }

    private static IEnumerator TrapOnly(TrapSpawnerController spawner, Vector3 position)
    {
        yield return null;
        spawner.Traps.Add(RealTrap(position));
    }

    private static IEnumerator DestroyTrapSequence(TrapSpawnerController spawner, GameObject trap)
    {
        SpawnManager.SpawnVFX(spawner.PoofVfx, trap.transform.position + new Vector3(2f, 0f, 0f),
            Quaternion.identity);
        yield return null;
        UnityEngine.Object.Destroy(trap);
    }

    private static IEnumerator Empty()
    {
        yield break;
    }

    private static FuselierTrapWire.Record Sent(EtgMultiplayerPlugin plugin, int index)
    {
        FuselierTrapWire.Record record;
        Check(FuselierTrapWire.TryRead(plugin.sent[index], WireProtocol.Revision, out record),
            "sent packet validates");
        return record;
    }

    private static IEnumerator CaptureSpawn(TrapSpawnerController spawner, Vector2 position)
    {
        IEnumerator sequence = spawner.SpawnTrap(position);
        EtgMultiplayerPlugin.FuselierSpawnTrapPostfix(spawner, ref sequence);
        return sequence;
    }

    private static void RunCapture()
    {
        EtgMultiplayerPlugin host = Host();
        AIActor actor;
        TrapSpawnerController spawner = Spawner(out actor);
        host.AddEnemyForTest(4, actor);
        SpawnManager.Body = delegate(GameObject prefab, Vector3 point, Quaternion rotation)
        {
            return prefab == spawner.PoofVfx ? new GameObject() : null;
        };
        spawner.SpawnBody = delegate(Vector2 point)
        {
            return PoofThenTrap(spawner, point);
        };
        IEnumerator spawn = CaptureSpawn(spawner, new Vector2(13f, 0f));
        while (spawn.MoveNext()) { }
        Check(host.sent.Count == 2, "real poof and trap send two events");
        FuselierTrapWire.Record poof = Sent(host, 0);
        FuselierTrapWire.Record trapRecord = Sent(host, 1);
        Check(poof.kind == FuselierTrapWire.KindSpawnPoof
            && trapRecord.kind == FuselierTrapWire.KindSpawn, "real spawn stage order");
        Check(poof.ordinal == trapRecord.ordinal && poof.ordinal != 0,
            "poof and trap share one lifecycle ordinal");
        Check(poof.positionX == 14f && poof.positionY == 0f && trapRecord.positionX == 13f,
            "poof and trap keep their actual positions");

        host = Host();
        spawner = Spawner(out actor);
        host.AddEnemyForTest(5, actor);
        SpawnManager.Body = null;
        spawner.SpawnBody = delegate(Vector2 point)
        {
            return PoofThenTrap(spawner, point);
        };
        spawn = CaptureSpawn(spawner, new Vector2(15f, 0f));
        while (spawn.MoveNext()) { }
        Check(host.sent.Count == 1 && Sent(host, 0).kind == FuselierTrapWire.KindSpawn,
            "null SpawnVFX result emits no poof");

        host = Host();
        spawner = Spawner(out actor);
        host.AddEnemyForTest(6, actor);
        spawner.SpawnBody = delegate(Vector2 point) { return Empty(); };
        spawn = CaptureSpawn(spawner, new Vector2(13f, 2f));
        while (spawn.MoveNext()) { }
        Check(host.sent.Count == 0, "unchanged m_traps emits no spawn");

        host = Host();
        spawner = Spawner(out actor);
        host.AddEnemyForTest(7, actor);
        SpawnManager.Body = delegate(GameObject prefab, Vector3 point, Quaternion rotation)
        {
            return new GameObject();
        };
        spawner.SpawnBody = delegate(Vector2 point) { return TrapOnly(spawner, point); };
        spawn = CaptureSpawn(spawner, new Vector2(15f, 2f));
        while (spawn.MoveNext()) { }
        GameObject doomed = spawner.Traps[0];
        spawner.DestroyBody = delegate(GameObject trap)
        {
            return DestroyTrapSequence(spawner, trap);
        };
        IEnumerator destroy = spawner.DestroyTrap(doomed);
        EtgMultiplayerPlugin.FuselierDestroyTrapPostfix(spawner, doomed, ref destroy);
        while (destroy.MoveNext()) { }
        Check(host.sent.Count == 3, "spawn, destroy poof and destroy events sent");
        Check(Sent(host, 1).kind == FuselierTrapWire.KindDestroyPoof
            && Sent(host, 2).kind == FuselierTrapWire.KindDestroy,
            "destroy stages keep actual order after Object.Destroy");
        Check(Sent(host, 1).ordinal == Sent(host, 0).ordinal
            && Sent(host, 2).ordinal == Sent(host, 0).ordinal,
            "saved trap instance id survives destruction");

        host = Host();
        spawner = Spawner(out actor);
        host.AddEnemyForTest(8, actor);
        SpawnManager.Body = delegate(GameObject prefab, Vector3 point, Quaternion rotation)
        {
            return new GameObject();
        };
        spawner.SpawnBody = delegate(Vector2 point)
        {
            return PoofThenTrap(spawner, point);
        };
        for (int index = 0; index < 4; index++)
        {
            IEnumerator one = CaptureSpawn(spawner,
                new Vector2(13f + index, index % 2));
            while (one.MoveNext()) { }
        }
        HashSet<ushort> ordinals = new HashSet<ushort>();
        for (int index = 0; index < host.sent.Count; index++)
        {
            FuselierTrapWire.Record record = Sent(host, index);
            if (record.kind == FuselierTrapWire.KindSpawn) ordinals.Add(record.ordinal);
        }
        Check(ordinals.Count == 4, "four real traps receive four unique ordinals");

        host = Host();
        spawner = Spawner(out actor);
        host.AddEnemyForTest(11, actor);
        SpawnManager.Body = delegate(GameObject prefab, Vector3 point, Quaternion rotation)
        {
            return prefab == spawner.PoofVfx ? new GameObject() : null;
        };
        spawner.SpawnBody = delegate(Vector2 point)
        {
            return PoofThenTrap(spawner, point);
        };
        IEnumerator first = CaptureSpawn(spawner, new Vector2(13f, 0f));
        IEnumerator second = CaptureSpawn(spawner, new Vector2(15f, 2f));
        Check(first.MoveNext(), "first spawn poof stage");
        Check(second.MoveNext(), "second spawn poof stage");
        Check(!second.MoveNext(), "second trap completes after both poof stages");
        Check(!first.MoveNext(), "first trap completes after second");
        Check(host.sent.Count == 4, "interleaved spawns send four lifecycle events");
        int poofCount = 0;
        int spawnCount = 0;
        for (int index = 0; index < host.sent.Count; index++)
        {
            FuselierTrapWire.Record countRecord = Sent(host, index);
            if (countRecord.kind == FuselierTrapWire.KindSpawnPoof) poofCount++;
            else if (countRecord.kind == FuselierTrapWire.KindSpawn) spawnCount++;
        }
        Check(poofCount == 2, "two spawn poofs captured");
        Check(spawnCount == 2, "two traps captured");
        FuselierTrapWire.Record firstPoof = Sent(host, 0);
        FuselierTrapWire.Record secondPoof = Sent(host, 1);
        FuselierTrapWire.Record secondSpawn = Sent(host, 2);
        FuselierTrapWire.Record firstSpawn = Sent(host, 3);
        Check(firstPoof.kind == FuselierTrapWire.KindSpawnPoof
            && secondPoof.kind == FuselierTrapWire.KindSpawnPoof
            && secondSpawn.kind == FuselierTrapWire.KindSpawn
            && firstSpawn.kind == FuselierTrapWire.KindSpawn,
            "interleaved capture keeps real stage order");
        Check(firstPoof.ordinal == firstSpawn.ordinal
            && secondPoof.ordinal == secondSpawn.ordinal
            && firstSpawn.ordinal != secondSpawn.ordinal,
            "interleaved spawns bind their own poof ordinal");
        Check(firstPoof.positionX == 14f && firstSpawn.positionX == 13f
            && secondPoof.positionX == 16f && secondSpawn.positionX == 15f,
            "interleaved spawns bind their own poof position");

        host = Host();
        spawner = Spawner(out actor);
        host.AddEnemyForTest(14, actor);
        SpawnManager.Body = delegate(GameObject prefab, Vector3 point, Quaternion rotation)
        {
            return prefab == spawner.PoofVfx ? new GameObject() : null;
        };
        spawner.SpawnBody = delegate(Vector2 point)
        {
            return PoofThenTrap(spawner, point);
        };
        IEnumerator[] four = new IEnumerator[4];
        for (int index = 0; index < four.Length; index++)
            four[index] = CaptureSpawn(spawner, new Vector2(13f + index * 2f, index % 2));
        for (int index = 0; index < four.Length; index++)
            Check(four[index].MoveNext(), "four CR poof stage " + index);
        int[] completion = new int[] { 2, 0, 3, 1 };
        for (int index = 0; index < completion.Length; index++)
        {
            int trapIndex = completion[index];
            Check(!four[trapIndex].MoveNext(), "four CR completion " + trapIndex);
        }
        Check(host.sent.Count == 8, "four interleaved CRs send poof and trap for each");
        Dictionary<ushort, int> fourPoofs = new Dictionary<ushort, int>();
        Dictionary<ushort, int> fourSpawns = new Dictionary<ushort, int>();
        for (int index = 0; index < host.sent.Count; index++)
        {
            FuselierTrapWire.Record record = Sent(host, index);
            Dictionary<ushort, int> target = record.kind == FuselierTrapWire.KindSpawnPoof
                ? fourPoofs : fourSpawns;
            target[record.ordinal] = (int)record.positionX;
        }
        Check(fourPoofs.Count == 4 && fourSpawns.Count == 4,
            "four interleaved CRs keep four lifecycle ordinals");
        for (int index = 0; index < completion.Length; index++)
        {
            int trapIndex = completion[index];
            ushort spawnOrdinal = (ushort)(trapIndex + 1);
            Check(fourSpawns[spawnOrdinal] == 13 + trapIndex * 2
                && fourPoofs[spawnOrdinal] == 14 + trapIndex * 2,
                "four interleaved CR " + trapIndex + " keeps its own poof and trap");
        }
    }

    private static void RunPresentation()
    {
        int poofs = 0;
        int instances = 0;
        EtgMultiplayerPlugin client = Client();
        AIActor actor;
        TrapSpawnerController spawner = Spawner(out actor);
        client.AddEnemyForTest(9, actor);
        SpawnManager.Body = delegate(GameObject prefab, Vector3 point, Quaternion rotation)
        {
            if (prefab != spawner.PoofVfx) return null;
            poofs++;
            return new GameObject();
        };
        UnityEngine.Object.InstantiateBody = delegate(UnityEngine.Object prefab, Vector3 point)
        {
            instances++;
            GameObject trap = Activator.CreateInstance<GameObject>();
            trap.transform.position = point;
            trap.AddComponent<BasicTrapController>();
            return trap;
        };
        byte[] poofPacket = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 9, ordinal = 1, kind = FuselierTrapWire.KindSpawnPoof, sequence = 1,
                positionX = 13f, positionY = 0f, positionZ = 0f });
        byte[] spawnPacket = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 9, ordinal = 1, kind = FuselierTrapWire.KindSpawn, sequence = 2,
                positionX = 13f, positionY = 0f, positionZ = 0f });
        client.HandleTrapForTest(poofPacket);
        client.HandleTrapForTest(spawnPacket);
        Check(poofs == 1, "client replays one real poof");
        Check(instances == 1 && client.ReplicaCountForTest == 1,
            "client creates exactly one trap replica without extra traps");
        GameObject replica = client.ReplicaInstanceForTest(9, 1);
        BasicTrapController basic = replica == null ? null
            : replica.GetComponent<BasicTrapController>();
        Check(basic != null, "client replica is a real BasicTrapController");
        Check(basic != null && basic.Disabled == 0.1f,
            "client retains native trigger-disable delay");

        client.RemoveEnemyForTest(9);
        byte[] destroyPoof = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 9, ordinal = 1, kind = FuselierTrapWire.KindDestroyPoof, sequence = 3,
                positionX = 15f, positionY = 0f, positionZ = 0f });
        byte[] destroy = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 9, ordinal = 1, kind = FuselierTrapWire.KindDestroy, sequence = 4,
                positionX = 15f, positionY = 0f, positionZ = 0f });
        client.HandleTrapForTest(destroyPoof);
        client.HandleTrapForTest(destroy);
        Check(poofs == 2, "client replays destroy poof after boss state disappeared");
        Check(client.ReplicaCountForTest == 0 && UnityEngine.Object.Destroyed.Contains(replica),
            "client destroys its own trap after boss state disappeared");

        byte[] clear = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 9, ordinal = 0, kind = FuselierTrapWire.KindClear, sequence = 5,
                positionX = 0f, positionY = 0f, positionZ = 0f });
        client.HandleTrapForTest(clear);
        Check(client.PoofCountForTest(9) == 0 && client.PendingCountForTest(9) == 0,
            "enemy clear removes owned poofs and pending records");

        poofs = 0;
        instances = 0;
        client = Client();
        byte[] latePoof = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 12, ordinal = 1, kind = FuselierTrapWire.KindSpawnPoof, sequence = 6,
                positionX = 13f, positionY = 0f, positionZ = 0f });
        byte[] lateSpawn = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 12, ordinal = 1, kind = FuselierTrapWire.KindSpawn, sequence = 7,
                positionX = 13f, positionY = 0f, positionZ = 0f });
        client.HandleTrapForTest(latePoof);
        client.HandleTrapForTest(lateSpawn);
        Check(client.PendingCountForTest(12) == 2 && client.ReplicaCountForTest == 0,
            "events wait for the real definition without guessing resources");
        byte[] retired = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 12, ordinal = 0, kind = FuselierTrapWire.KindClear, sequence = 6,
                positionX = 0f, positionY = 0f, positionZ = 0f });
        client.HandleTrapForTest(retired);
        Check(client.PendingCountForTest(12) == 0,
            "enemy clear drops older queued definitions");
        client.HandleTrapForTest(latePoof);
        client.HandleTrapForTest(lateSpawn);
        client.AddEnemyForTest(12, actor);
        client.TickTrapsForTest();
        Check(poofs == 1 && instances == 1 && client.ReplicaCountForTest == 1,
            "late definition replays one poof and one trap");
        Check(client.PendingCountForTest(12) == 0, "late definition drains the ordered queue");
        byte[] lateDestroyPoof = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 12, ordinal = 1, kind = FuselierTrapWire.KindDestroyPoof, sequence = 8,
                positionX = 15f, positionY = 0f, positionZ = 0f });
        byte[] lateDestroy = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 12, ordinal = 1, kind = FuselierTrapWire.KindDestroy, sequence = 9,
                positionX = 15f, positionY = 0f, positionZ = 0f });
        client.RemoveEnemyForTest(12);
        client.HandleTrapForTest(lateDestroyPoof);
        client.HandleTrapForTest(lateDestroy);
        Check(poofs == 2 && client.ReplicaCountForTest == 0,
            "existing replica survives definition removal through destroy");
        client.AddEnemyForTest(11, actor);
        byte[] otherPoof = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 11, ordinal = 1, kind = FuselierTrapWire.KindSpawnPoof, sequence = 10,
                positionX = 17f, positionY = 0f, positionZ = 0f });
        client.HandleTrapForTest(otherPoof);
        Check(client.PoofCountForTest(11) == 1, "other enemy owns one poof before clear");
        SpawnManager.Despawned.Clear();
        byte[] clearEnemy = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 12, ordinal = 0, kind = FuselierTrapWire.KindClear, sequence = 10,
                positionX = 0f, positionY = 0f, positionZ = 0f });
        client.HandleTrapForTest(clearEnemy);
        Check(SpawnManager.Despawned.Count == 2 && client.PoofCountForTest(12) == 0,
            "enemy clear despawns every owned poof");
        Check(client.PoofCountForTest(11) == 1, "enemy clear keeps other owned poofs");

        poofs = 0;
        instances = 0;
        client = Client();
        GameObject actorRoot = new GameObject();
        AIActor roomActor = actorRoot.AddComponent<AIActor>();
        TrapSpawnerController roomSpawner = actorRoot.AddComponent<TrapSpawnerController>();
        roomSpawner.Trap = new GameObject();
        roomSpawner.Trap.AddComponent<BasicTrapController>();
        roomSpawner.PoofVfx = new GameObject();
        SpawnManager.Body = delegate(GameObject prefab, Vector3 point, Quaternion rotation)
        {
            if (prefab != roomSpawner.PoofVfx) return null;
            poofs++;
            return new GameObject();
        };
        client.AddEnemyForTest(13, roomActor);
        GameManager manager = new GameManager();
        manager.PrimaryPlayer = new PlayerController();
        Dungeonator.RoomHandler firstRoom = new Dungeonator.RoomHandler();
        manager.PrimaryPlayer.CurrentRoom = firstRoom;
        Dungeonator.DungeonData data = new Dungeonator.DungeonData();
        data.Rooms[13] = firstRoom;
        Dungeonator.RoomHandler secondRoom = new Dungeonator.RoomHandler();
        data.Rooms[15] = secondRoom;
        manager.Dungeon = new Dungeon { data = data };
        GameManager.Instance = manager;
        SpawnManager.Despawned.Clear();
        byte[] previewPoof = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 13, ordinal = 1, kind = FuselierTrapWire.KindSpawnPoof, sequence = 10,
                positionX = 13f, positionY = 0f, positionZ = 0f });
        byte[] previewSpawn = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 13, ordinal = 1, kind = FuselierTrapWire.KindSpawn, sequence = 11,
                positionX = 13f, positionY = 0f, positionZ = 0f });
        client.HandleTrapForTest(previewPoof);
        client.HandleTrapForTest(previewSpawn);
        client.TickTrapsForTest();
        Check(poofs == 1 && instances == 1 && client.PoofCountForTest(13) == 1,
            "client owns its pooled poof in the current room");
        byte[] secondPoof = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 13, ordinal = 2, kind = FuselierTrapWire.KindSpawnPoof, sequence = 12,
                positionX = 15f, positionY = 0f, positionZ = 0f });
        byte[] secondSpawn = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 13, ordinal = 2, kind = FuselierTrapWire.KindSpawn, sequence = 13,
                positionX = 15f, positionY = 0f, positionZ = 0f });
        client.HandleTrapForTest(secondPoof);
        client.HandleTrapForTest(secondSpawn);
        client.TickTrapsForTest();
        Check(client.ReplicaCountForTest == 2 && client.PoofCountForTest(13) == 2,
            "trap room source follows actual object position");
        manager.PrimaryPlayer.CurrentRoom = secondRoom;
        client.TickTrapsForTest();
        Check(client.ReplicaCountForTest == 1 && client.PoofCountForTest(13) == 1
            && SpawnManager.Despawned.Count == 1 && instances == 2,
            "client room change clears only replicas and poofs owned by the old room");

        int beforeUnknown = client.ReplicaCountForTest;
        manager.PrimaryPlayer.CurrentRoom = null;
        client.TickTrapsForTest();
        Check(client.ReplicaCountForTest == beforeUnknown,
            "unknown player room preserves owned replicas");
        manager.PrimaryPlayer.CurrentRoom = secondRoom;
        client.TickTrapsForTest();

        manager.Dungeon = null;
        byte[] unknownPoof = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 13, ordinal = 3, kind = FuselierTrapWire.KindSpawnPoof, sequence = 14,
                positionX = 17f, positionY = 0f, positionZ = 0f });
        byte[] unknownSpawn = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 13, ordinal = 3, kind = FuselierTrapWire.KindSpawn, sequence = 15,
                positionX = 17f, positionY = 0f, positionZ = 0f });
        client.HandleTrapForTest(unknownPoof);
        client.HandleTrapForTest(unknownSpawn);
        Check(client.PendingCountForTest(13) == 0 && client.ReplicaCountForTest == 2,
            "unknown room still creates owned replicas without all-clear");
        manager.Dungeon = new Dungeon { data = data };
        client.TickTrapsForTest();
        Check(client.PendingCountForTest(13) == 0 && client.ReplicaCountForTest == 2,
            "unmapped source room keeps existing replicas");
        data.Rooms[17] = firstRoom;
        client.TickTrapsForTest();
        Check(client.ReplicaCountForTest == 2,
            "same player room keeps source room replicas");
        manager.PrimaryPlayer.CurrentRoom = firstRoom;
        client.TickTrapsForTest();
        Check(client.ReplicaInstanceForTest(13, 2) == null
            && client.ReplicaInstanceForTest(13, 3) != null,
            "player room change clears only the old source replica");
        Check(client.ReplicaCountForTest == 1 && client.PoofCountForTest(13) == 1,
            "player room change keeps the new source poof");

        client = Client();
        manager.PrimaryPlayer.CurrentRoom = firstRoom;
        client.TickTrapsForTest();
        byte[] pendingFirst = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 14, ordinal = 1, kind = FuselierTrapWire.KindSpawn, sequence = 16,
                positionX = 13f, positionY = 0f, positionZ = 0f });
        byte[] pendingSecond = FuselierTrapWire.Build(WireProtocol.Revision,
            new FuselierTrapWire.Record {
                enemy = 14, ordinal = 2, kind = FuselierTrapWire.KindSpawn, sequence = 17,
                positionX = 15f, positionY = 0f, positionZ = 0f });
        client.HandleTrapForTest(pendingFirst);
        client.HandleTrapForTest(pendingSecond);
        Check(client.PendingCountForTest(14) == 2 && client.ReplicaCountForTest == 0,
            "missing enemy definition keeps both unknown actor records pending");
        manager.PrimaryPlayer.CurrentRoom = secondRoom;
        client.TickTrapsForTest();
        Check(client.PendingCountForTest(14) == 1 && client.ReplicaCountForTest == 0,
            "room change drops only pending records from the old room");
        manager.PrimaryPlayer.CurrentRoom = firstRoom;
        client.TickTrapsForTest();
        Check(client.PendingCountForTest(14) == 0,
            "next room change drops the other room pending record");
    }

    private static void RunHostClear()
    {
        EtgMultiplayerPlugin host = Host();
        AIActor actor;
        TrapSpawnerController spawner = Spawner(out actor);
        host.AddEnemyForTest(10, actor);
        SpawnManager.Body = null;
        spawner.SpawnBody = delegate(Vector2 point) { return TrapOnly(spawner, point); };
        IEnumerator spawn = CaptureSpawn(spawner, new Vector2(13f, 0f));
        while (spawn.MoveNext()) { }
        host.ClearTrapsForTest();
        Check(host.sent.Count == 2 && Sent(host, 1).kind == FuselierTrapWire.KindClear,
            "host floor/session clear publishes owner clear");
    }

    public static void Main()
    {
        try
        {
            RunCapture();
            RunPresentation();
            RunHostClear();
            var client = Client();
            UnityEngine.Time.unscaledTime = 0f;
            for (ushort ordinal = 1; ordinal <= 129; ordinal++)
                client.HandleTrapForTest(FuselierTrapWire.Build(WireProtocol.Revision,
                    new FuselierTrapWire.Record { enemy = 15, ordinal = ordinal, sequence = ordinal,
                        kind = FuselierTrapWire.KindSpawn, positionX = 1f }));
            Check(client.PendingCountForTest(15) == 128, "unresolved trap ordinals are bounded");
            UnityEngine.Time.unscaledTime = 16f;
            client.TickTrapsForTest();
            Check(client.PendingCountForTest(15) == 124, "expired trap queues respect the per-frame budget");
            for (int tick = 0; tick < 31; tick++) client.TickTrapsForTest();
            Check(client.PendingCountForTest(15) == 0, "expired trap queues release their capacity");
            Console.WriteLine("FUSELIER-TRAP-CAPTURE PASS checks=" + checks
                + " nativeNetworkExecution=False");
        }
        catch (Exception error)
        {
            Console.WriteLine("FAIL " + error.Message);
            Environment.Exit(1);
        }
    }
}
'@
[IO.File]::WriteAllText($cases, $caseSource, [Text.UTF8Encoding]::new($false))

$captureExe = Join-Path $output 'FuselierTrapCaptureTests.exe'
$captureCompileLog = Join-Path $output 'capture-compile.log'
& $compiler -nologo -langversion:5 -codepage:65001 "-out:$captureExe" $fixture $runtime `
    $wire $packetSlice $protocolFixture $cases 2>&1 | Tee-Object -FilePath $captureCompileLog
if ($LASTEXITCODE -ne 0) { throw "capture test compile failed: $captureCompileLog" }
& $captureExe | Tee-Object -FilePath (Join-Path $output 'capture-run.log')
if ($LASTEXITCODE -ne 0) { throw 'capture test failed' }
Write-Output "FUSELIER-TRAP-OFFLINE-EVIDENCE $output"
