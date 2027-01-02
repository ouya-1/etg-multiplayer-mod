#requires -Version 7
# Offline test for P0-1: per-room OverrideTilemap physics query in split-room Drill co-op.
# Project the game's wave and transition coroutines in memory. No Unity runtime is loaded.
param([string]$NativeSource = $env:ETGM_DECOMPILED_ROOT)
$ErrorActionPreference = 'Stop'

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repoRoot 'tools/test_input_index.ps1')
if (!$NativeSource) { $NativeSource = Join-Path $repoRoot 'decompiled' }
$nativeFiles = 'PaydayDrillItem.cs', 'Dungeonator/RoomHandler.cs'
foreach ($file in $nativeFiles) {
    if (![IO.File]::Exists((Join-Path $NativeSource $file))) {
        Write-Output "BLOCKED: missing $file under $NativeSource. Set -NativeSource or ETGM_DECOMPILED_ROOT."
        exit 2
    }
}
$srcPath = Join-Path $repoRoot 'src\World\EtgMultiplayerRoomTilemapPhysics.cs'
if (-not (Test-Path -LiteralPath $srcPath -PathType Leaf)) {
    throw "Missing production source: $srcPath"
}
$prodSource = [IO.File]::ReadAllText($srcPath)

$inputs = @(
    foreach ($file in $nativeFiles) { Join-Path $NativeSource $file }
    Join-Path $repoRoot 'src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerDrillRooms.cs'
    Join-Path $repoRoot 'src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerDrillParticipants.cs'
    Join-Path $repoRoot 'src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerDrillRequestCore.cs'
    Join-Path $repoRoot 'src/Networking/EtgMultiplayerDrillRoomWire.cs'
)
$sources = @(
    foreach ($file in $inputs) { @{ Path = $file; Text = [IO.File]::ReadAllText($file) } }
    @{ Path = 'Boundary.cs'; Text = @'
public class Chest {} public class AIActor {} public class PlayerController {}
namespace Dungeonator { public class Dungeon {} }
namespace UnityEngine { public struct Vector2 {} public class Transform {} public class MonoBehaviour {} }
'@ }
)
$index = New-TestInputIndex -VirtualSource $sources
$roomMethods = @(
    (Get-TestMember -Index $index -Id 'T:Dungeonator.RoomHandler.ActiveEnemyType').Source
    (Get-TestMember -Index $index -Id 'M:Dungeonator.RoomHandler.GetActiveEnemies(Dungeonator.RoomHandler.ActiveEnemyType)').Source
    foreach ($name in 'RegisterEnemy','DeregisterEnemy','HasActiveEnemies','GetActiveEnemiesCount') {
        (Get-TestMember -Index $index -TypeName Dungeonator.RoomHandler -Kind Method -Name $name).Source
    }
)
$drillMethods = foreach ($name in 'HandleSeamlessTransitionToCombatRoom','HandleCombatRoomExpansion',
        'HandleTransitionToFallbackCombatRoom','HandleCombatWaves','HandleCombatRoomShrinking','MoveObjectBetweenRooms') {
    $method = Get-TestMember -Index $index -TypeName PaydayDrillItem -Kind Method -Name $name
    # Drop an optional argument label emitted before a positional argument (C# 7.2).
    # Match the distance call redirected by DrillParticipantTranspiler.
    $method.Source.Replace('reverse: true, 0.125f', 'true, 0.125f').Replace(
        'Vector2.Distance(', 'EtgMultiplayerPlugin.DrillParticipantsDistance(')
}
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$pluginMembers = @(
    foreach ($name in 'DrillTransitionContext','DrillTransitionIterator','DrillParticipant') {
        (Get-TestMember -Index $index -Id "T:$plugin.$name").Source
    }
    foreach ($name in 'activeDrillTransition','drillReplayCreation','drillHostRooms','drillRoomStates',
            'drillRoomSequence','drillRoomHistory','drillTransitions','drillCombatRooms') {
        (Get-TestMember -Index $index -Id "F:$plugin.$name").Source
    }
    foreach ($name in 'DrillTransitionPostfix','DrillRuntimeRoomCreatedPostfix','DrillStartCoroutine','DrillWarpParticipants',
            'PublishDrillParticipants','PublishDrillRoomEvent','RecoverInterruptedDrillTransition','DrillParticipantsDistance') {
        (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $name).Source
    }
)
$drillTypes = foreach ($name in 'DrillRoomOperation','DrillParticipantState','DrillChestFlags',
        'DrillRoomEvent','DrillRoomSentSequenceCore','DrillRequestCore') {
    (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$name").Source
}

$harness = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;
using DisappearDrillPoof = SpawnManager;

// Unused members of the projected production context are set by other game systems.
#pragma warning disable 0649, 0414

public class tk2dTileMapData
{
    public class LayerInfo
    {
        public string name;
    }
    public List<LayerInfo> tileMapLayers = new List<LayerInfo>();
}

public class tk2dTileMapLayer
{
    private readonly int width;
    private readonly int height;
    private readonly int[,] tiles;
    public tk2dTileMapLayer(int width, int height)
    {
        this.width = width;
        this.height = height;
        this.tiles = new int[width, height];
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                this.tiles[x, y] = -1;
    }
    public void SetTile(int x, int y, int tileId) { tiles[x, y] = tileId; }
    public int GetTile(int x, int y) { return tiles[x, y]; }
}

public class tk2dTileMap
{
    public string name;
    public int width;
    public int height;
    public tk2dTileMapData data = new tk2dTileMapData();
    public tk2dTileMapLayer[] Layers;
    public tk2dTileMap(string name, int width, int height, int collisionLayerIndex)
    {
        this.name = name;
        this.width = width;
        this.height = height;
        this.Layers = new tk2dTileMapLayer[collisionLayerIndex + 1];
        for (int i = 0; i <= collisionLayerIndex; i++)
        {
            this.data.tileMapLayers.Add(new tk2dTileMapData.LayerInfo
            {
                name = i == collisionLayerIndex ? "Collision Layer" : ("Visual_" + i)
            });
            this.Layers[i] = new tk2dTileMapLayer(width, height);
        }
    }
}

public static class BraveUtility
{
    public enum LogVerbosity { IMPORTANT }
    public static void Log(string message, Color color, LogVerbosity level) { throw new Exception(message); }
    public static int GetTileMapLayerByName(string name, tk2dTileMap tileMap)
    {
        for (int i = 0; i < tileMap.data.tileMapLayers.Count; i++)
            if (tileMap.data.tileMapLayers[i].name == name) return i;
        return -1;
    }
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public Vector2 ToVector2() { return new Vector2(x, y); }
    public Vector3 ToVector3() { return ToVector2(); }
    public static IntVector2 operator +(IntVector2 a, IntVector2 b) { return new IntVector2(a.x+b.x, a.y+b.y); }
}

namespace Dungeonator
{
    public enum CellType { FLOOR, WALL }

    public class CellArea
    {
        public IntVector2 basePosition;
        public IntVector2 dimensions;
        public CellArea(IntVector2 basePosition, IntVector2 dimensions)
        {
            this.basePosition = basePosition;
            this.dimensions = dimensions;
        }
    }

    public class RoomHandler
    {
        public string name;
        public CellArea area;
        public tk2dTileMap OverrideTilemap;
        public bool CompletelyPreventLeaving, EverHadEnemies;
        public Transform hierarchyParent = new Transform();
        public IntVector2 Epicenter { get { return area.basePosition; } }
        private Chest registered;
        public void RegisterInteractable(Chest chest) { registered = chest; }
        public void DeregisterInteractable(Chest chest) { registered = null; }
        public bool IsRegistered(Chest chest) { return registered == chest; }

        // Native room owns enemy registration, filtering and clear notifications.
        private List<AIActor> activeEnemies;
        private float m_totalSpawnedEnemyHP, m_lastTotalSpawnedEnemyHP;
        private int numberOfTimedWavesOnDeck;
        private List<object> remainingReinforcementLayers;
        public Action<AIActor> OnEnemyRegistered;
        public Func<bool> PreEnemiesCleared;
        public Action OnEnemiesCleared;
        private enum RoomEventTriggerCondition { ON_ENEMIES_CLEARED }
        private void RegisterAutoAimTarget(AIActor enemy) {}
        private void DeregisterAutoAimTarget(AIActor enemy) {}
        private void CheckEnemyHPPercentageEvents() {}
        private bool SpawnSequentialReinforcementWaves() { return false; }
        private bool TriggerReinforcementLayersOnEvent(RoomEventTriggerCondition condition) { return false; }
        private void ProcessRoomEvents(RoomEventTriggerCondition condition) {}
        public void AddSpecificEnemyToRoomProcedurally(string guid, bool reinforcementSpawn)
        {
            RegisterEnemy(new AIActor(this));
        }
        /*ROOM_METHODS*/
    }

    public class CellData
    {
        public IntVector2 position;
        public IntVector2 positionInTilemap;
        public CellType type;
        public RoomHandler parentRoom;
        public RoomHandler nearestRoom;
        public bool HasCachedPhysicsTile;
        public PhysicsEngine.Tile CachedPhysicsTile;
        public bool diagonalUpRedirect;
    }

    public class DungeonData
    {
        public CellData[][] cellData;
        public int Width { get { return cellData.Length; } }
        public int Height { get { return cellData.Length > 0 && cellData[0] != null ? cellData[0].Length : 0; } }
    }

    public class Dungeon : MonoBehaviour
    {
        public DungeonData data;
        public tk2dTileMap MainTilemap;
        public RoomHandler Target;
        public string enemyGuid = "rubber";
        public Dungeon GetWeightedProceduralEnemy() { return this; }
        public RoomHandler AddRuntimeRoom(object prototype)
        {
            EtgMultiplayerPlugin.DrillRuntimeRoomCreatedPostfix(Target);
            return Target;
        }
        public RoomHandler RuntimeDuplicateChunk(IntVector2 origin, IntVector2 size, int padding,
            RoomHandler source, bool ignoreOtherRoomCells)
        {
            EtgMultiplayerPlugin.DrillRuntimeRoomCreatedPostfix(Target);
            return Target;
        }
        public new Coroutine StartCoroutine(IEnumerator routine)
        {
            return EtgMultiplayerPlugin.DrillStartCoroutine(this, routine);
        }
    }
}

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x+b.x, a.y+b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x-b.x, a.y-b.y); }
        public static float Distance(Vector2 a, Vector2 b)
        {
            Vector2 delta = a - b;
            return (float)Math.Sqrt(delta.x * delta.x + delta.y * delta.y);
        }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x=x; this.y=y; this.z=z; }
        public Vector2 XY() { return new Vector2(x, y); }
        public static implicit operator Vector2(Vector3 p) { return p.XY(); }
        public static implicit operator Vector3(Vector2 p) { return new Vector3 { x = p.x, y = p.y }; }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return a.XY() + b.XY(); }
        public RoomHandler GetAbsoluteRoom()
        {
            return GameManager.Instance.Dungeon.data.cellData[(int)x][(int)y].parentRoom;
        }
    }
    public class Object
    {
        public static implicit operator bool(Object obj) { return obj != null; }
        public static void Destroy(Object obj) {}
        public T GetComponent<T>() where T : new() { return new T(); }
    }
    public class Transform : Object
    {
        public Transform transform { get { return this; } }
        public Transform parent;
        public Vector3 position;
        public Transform Find(string name) { return null; }
    }
    public class GameObject : Object { public GameObject gameObject { get { return this; } } }
    public class MonoBehaviour
    {
        public GameObject gameObject = new GameObject();
        public Coroutine StartCoroutine(IEnumerator routine) { return new Coroutine { Routine = routine }; }
    }
    public class Coroutine { public IEnumerator Routine; }
    public class WaitForSeconds
    {
        public float Seconds;
        public WaitForSeconds(float seconds) { Seconds = seconds; }
    }
    public static class Random { public static int Range(int min, int max) { return min; } }
    public static class Mathf { public static float Max(float a, float b) { return Math.Max(a,b); } }
    public struct Quaternion { public static Quaternion identity; }
    public struct Color { public static Color white, red; }
}

public class AIActor
{
    private readonly RoomHandler room;
    public bool IgnoreForRoomClear;
    public bool IsNormalEnemy = true;
    public AIActor healthHaver { get { return this; } }
    private int health = 2;
    public AIActor(RoomHandler room) { this.room = room; }
    public float GetMaxHealth() { return 2; }
    public void ApplyDamage(int amount)
    {
        health -= amount;
        if (health <= 0) room.DeregisterEnemy(this);
    }
    public void EraseFromExistence() { throw new Exception("drill erased a test actor"); }
}

public class SpeculativeRigidbody : UnityEngine.Object
{
    public Vector2 UnitCenter;
    public void Reinitialize() {}
}
public class Chest
{
    public T GetComponent<T>() where T : new() { return new T(); }
    public string name = "Chest";
    public Transform transform = new Transform();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Chest majorBreakable { get { return this; } }
    public bool IsLocked = true, PreventFuse, TemporarilyInvulnerable;
    public void ForceUnlock() { IsLocked = false; }
}
public class PlayerController
{
    public RoomHandler CurrentRoom;
    public Transform transform = new Transform();
    public Vector2 CenterPosition { get { return transform.position.XY(); } }
    // Route the native warp calls to the production participant dispatch used by Harmony.
    public void WarpToPoint(Vector2 position) { EtgMultiplayerPlugin.DrillWarpParticipants(this, position, false, false); }
    public void WarpToPoint(Vector2 position, bool poof, bool followers) { throw new Exception("missing drill context"); }
    public void WarpFollowersToPlayer() {}
    public void WarpCompanionsToPlayer() {}
    public void ReuniteWithOtherPlayer(PlayerController player) {}
    public void SetInputOverride(string reason) {}
    public void ClearInputOverride(string reason) {}
}

// Unity audiovisual, navigation and frame boundaries of the native transition.
public static class BraveTime { public const float DeltaTime = 1f / 30f; }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject owner) {} }
public static class PathBlocker { public static void BlockRigidbody(SpeculativeRigidbody body, bool blockGoopsToo) {} }
public class Pathfinder
{
    public static Pathfinder Instance = new Pathfinder();
    public void InitializeRegion(DungeonData data, IntVector2 origin, IntVector2 size) {}
}
public class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public void FadeToColor(float duration, Color color, bool reverse, float hold) {}
}
public class tk2dBaseSprite : UnityEngine.Object
{
    public Vector2 WorldBottomLeft;
    public float HeightOffGround;
    public void UpdateZDepth() {}
}
public static class SpawnManager
{
    public static GameObject SpawnVFX(GameObject prefab, Vector3 p, Quaternion q) { return new GameObject(); }
    public static void SpawnAtPosition(Vector2 p, float angle, object a, object b, object c, float t) {}
}
public enum ItemQuality { D, C, B, A, S }
public struct DrillWaveDefinition { public int MinEnemies, MaxEnemies; }
public class PaydayDrillItem : MonoBehaviour
{
    public object GenericFallbackCombatRoom;
    public new Coroutine StartCoroutine(IEnumerator routine) { return EtgMultiplayerPlugin.DrillStartCoroutine(this, routine); }
    private DrillWaveDefinition[] D_Quality_Waves = { new DrillWaveDefinition { MinEnemies = 1, MaxEnemies = 1 } };
    private DrillWaveDefinition[] C_Quality_Waves, B_Quality_Waves, A_Quality_Waves, S_Quality_Waves;
    private bool m_inEffect;
    private string[] c_rewardRoomObjects = new string[0];
    private float DelayPreExpansion, DelayPostExpansionPreEnemies;
    private Vector3 m_baseChestOffset, m_largeChestOffset;
    private GameObject DrillVFXPrefab;
    public int Changes;
    private void ExpandRoom(RoomHandler room) { Changes++; }
    private void ShrinkRoom(RoomHandler room) { Changes--; }
    public IEnumerator Begin(RoomHandler source, Chest chest, bool fallback)
    {
        string name = fallback ? "HandleTransitionToFallbackCombatRoom" : "HandleSeamlessTransitionToCombatRoom";
        MethodInfo method = GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
        IEnumerator routine = (IEnumerator)method.Invoke(this, new object[] { source, chest });
        EtgMultiplayerPlugin.DrillTransitionPostfix(this, source, chest, method, ref routine);
        return routine;
    }
    public IEnumerator Wave(Dungeon dungeon, RoomHandler room, Chest chest) { return HandleCombatWaves(dungeon, room, chest); }
    /*DRILL_METHODS*/
}

public class GameManager : MonoBehaviour
{
    public static bool HasInstance = true;
    public static GameManager Instance;
    public Dungeonator.Dungeon Dungeon;
    public GameManager RewardManager { get { return this; } }
    public GameManager DungeonMusicController { get { return this; } }
    public GameManager MainCameraController { get { return this; } }
    public ItemQuality GetQualityFromChest(Chest chest) { return ItemQuality.D; }
    public void NotifyCurrentRoomEnemiesCleared() {}
    public static void BroadcastRoomTalkDoerFsmEvent(string name) {}
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public GameType CurrentGameType;
    public PlayerController BestActivePlayer = new PlayerController();
    public PlayerController PrimaryPlayer { get { return BestActivePlayer; } }
    public PlayerController[] AllPlayers { get { return new[] { BestActivePlayer }; } }
    public PlayerController GetOtherPlayer(PlayerController player) { throw new Exception("unexpected second local"); }
    public Vector2 OverridePosition;
    public void SetManualControl(bool manualControl, bool shouldLerp = true) {}
}

public class PhysicsEngine
{
    public static bool HasInstance = true;
    public static PhysicsEngine Instance;
    public tk2dTileMap TileMap;
    public int m_cachedDungeonWidth;
    public int m_cachedDungeonHeight;

    public class Tile
    {
        public int X, Y;
        public tk2dTileMap SourceMap;
        public int SourceTileId;
        public int SourceLayer;
    }

    private int GetTile(int layer, int x, int y)
    {
        if (x >= 0 && x < TileMap.width && y >= 0 && y < TileMap.height)
            return TileMap.Layers[layer].GetTile(x, y);
        return -1;
    }

    public Tile GetTile(int x, int y, tk2dTileMap tileMap, int layer, string layerName, Dungeonator.DungeonData dungeonData)
    {
        EtgMultiplayerPlugin.RoomTilemapQueryState state;
        EtgMultiplayer.EtgMultiplayerPlugin.RoomTilemapPhysicsGetTilePrefix(
            this, x, y, ref tileMap, ref layer, layerName, dungeonData, out state);
        Tile result = null;
        Exception caught = null;
        try
        {
            result = GetTileNativeBody(x, y, tileMap, layer, layerName, dungeonData);
        }
        catch (Exception ex)
        {
            caught = ex;
        }
        Exception failure = EtgMultiplayerPlugin.RoomTilemapPhysicsGetTileFinalizer(this, caught, state);
        if (failure != null) throw failure;
        return result;
    }

    public Exception ThrowInsideGetTile;

    private Tile GetTileNativeBody(int x, int y, tk2dTileMap tileMap, int layer, string layerName, Dungeonator.DungeonData dungeonData)
    {
        if (x < 0 || x >= m_cachedDungeonWidth || y < 0 || y >= m_cachedDungeonHeight) return null;
        Dungeonator.CellData cell = dungeonData.cellData[x][y];
        if (cell == null) return null;
        if (cell.HasCachedPhysicsTile) return cell.CachedPhysicsTile;
        if (ThrowInsideGetTile != null) throw ThrowInsideGetTile;
        if (cell.diagonalUpRedirect)
        {
            Tile upper = GetTile(x, y + 1, tileMap, layer, layerName, dungeonData);
            cell.HasCachedPhysicsTile = true;
            cell.CachedPhysicsTile = upper;
            return upper;
        }
        // Native ETG reads tile id from this.TileMap (not parameter tileMap!) and builds collider with tileMap.
        int tileId = GetTile(layer, cell.positionInTilemap.x, cell.positionInTilemap.y);
        if (tileId < 0)
        {
            cell.HasCachedPhysicsTile = true;
            cell.CachedPhysicsTile = null;
            return null;
        }
        Tile built = new Tile { X = x, Y = y, SourceMap = tileMap, SourceTileId = tileId, SourceLayer = layer };
        cell.HasCachedPhysicsTile = true;
        cell.CachedPhysicsTile = built;
        return built;
    }

    public void ClearAllCachedTiles(Dungeonator.DungeonData data)
    {
        for (int x = 0; x < data.Width; x++)
            for (int y = 0; y < data.Height; y++)
                if (data.cellData[x][y] != null)
                {
                    data.cellData[x][y].HasCachedPhysicsTile = false;
                    data.cellData[x][y].CachedPhysicsTile = null;
                }
    }
}

namespace HarmonyLib
{
    public class Harmony
    {
        public readonly List<MethodBase> Patched = new List<MethodBase>();
        public void Patch(MethodBase original, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod transpiler = null, HarmonyMethod finalizer = null)
        {
            if (original == null) throw new Exception("Null Harmony target");
            Patched.Add(original);
        }
    }
    public class HarmonyMethod
    {
        public Type declaringType;
        public string methodName;
        public HarmonyMethod(Type t, string n) { declaringType = t; methodName = n; }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type t, string name, Type[] parameters)
        {
            return t.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static, null, parameters, null);
        }
    }
}

namespace EtgMultiplayer
{
    /*DRILL_TYPES*/
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool sessionStarted, IsClient;
        private bool hosting = true, applicationQuitting;
        private void LogBoth(string message) {}
        /*PLUGIN_MEMBERS*/
        private readonly Guid participantId = Guid.NewGuid();
        private readonly DrillRequestCore drillRequest = new DrillRequestCore();
        private const byte EnvironmentChest = 5;
        private static int EnvironmentId(byte kind, Chest chest) { return 42; }
        private class Peer {
            public int assignedSlot;
            public Guid participantId = Guid.NewGuid();
            public RoomHandler room;
            public Vector2 netPos;
        }
        private readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
        private bool IsLivingLocalRoomOccupant(PlayerController player) { return true; }
        private RoomHandler ResolveRemoteRoom(Peer peer) { return peer.room; }
        private bool CoopSlotConnected(int slot) { return slot == 0 || remotePlayers.ContainsKey(slot); }
        private Guid ParticipantForSlot(int slot) { return slot == 0 ? participantId : remotePlayers[slot].participantId; }
        private bool TryCoopPosition(int slot, out Vector2 position) {
            position = slot == 0 ? GameManager.Instance.PrimaryPlayer.CenterPosition : remotePlayers[slot].netPos;
            return true;
        }
        private bool IsCoopDown(int slot) { return false; }
        private void ApplyDrillParticipant(DrillRoomEvent value, DrillTransitionContext context) {}

        static partial void OnDrillRuntimeRoomCreated(Dungeonator.RoomHandler room);

        private static int checks;
        private static void Check(bool cond, string label)
        {
            checks++;
            if (!cond) throw new Exception("FAIL: " + label);
        }

        private static Dungeonator.CellData[][] AllocGrid(int w, int h)
        {
            Dungeonator.CellData[][] grid = new Dungeonator.CellData[w][];
            for (int x = 0; x < w; x++) grid[x] = new Dungeonator.CellData[h];
            return grid;
        }

        private static void StampRoom(Dungeonator.CellData[][] grid, Dungeonator.RoomHandler room,
            int baseX, int baseY, int w, int h, bool overrideLocalCoords, int wallTileId, int collisionLayer)
        {
            room.area = new Dungeonator.CellArea(new IntVector2(baseX, baseY), new IntVector2(w, h));
            tk2dTileMap map = room.OverrideTilemap != null ? room.OverrideTilemap : GameManager.Instance.Dungeon.MainTilemap;
            for (int dx = 0; dx < w; dx++)
            {
                for (int dy = 0; dy < h; dy++)
                {
                    int wx = baseX + dx;
                    int wy = baseY + dy;
                    bool isWall = dx == 0 || dy == 0 || dx == w - 1 || dy == h - 1;
                    int lx = overrideLocalCoords ? dx + 2 : wx;
                    int ly = overrideLocalCoords ? dy + 2 : wy;
                    grid[wx][wy] = new Dungeonator.CellData
                    {
                        position = new IntVector2(wx, wy),
                        positionInTilemap = new IntVector2(lx, ly),
                        type = isWall ? Dungeonator.CellType.WALL : Dungeonator.CellType.FLOOR,
                        parentRoom = room,
                        nearestRoom = room
                    };
                    if (isWall) map.Layers[collisionLayer].SetTile(lx, ly, wallTileId);
                    else map.Layers[collisionLayer].SetTile(lx, ly, -1);
                }
            }
        }

        // Advance only the topmost routine until the game yields control back to Unity.
        private static IEnumerable<object> Frames(IEnumerator routine)
        {
            while (routine.MoveNext())
            {
                object current = routine.Current;
                Coroutine coroutine = current as Coroutine;
                IEnumerator child = coroutine == null ? current as IEnumerator : coroutine.Routine;
                if (child == null) yield return current;
                else foreach (object frame in Frames(child)) yield return frame;
            }
        }

        private void CheckDrillWave(RoomHandler source, RoomHandler target, RoomHandler outside)
        {
            Dungeon dungeon = GameManager.Instance.Dungeon;
            dungeon.Target = target;
            Chest chest = new Chest();
            chest.transform.parent = source.hierarchyParent;
            chest.transform.position = new Vector2(45, 45);
            source.RegisterInteractable(chest);
            PaydayDrillItem item = new PaydayDrillItem();
            PlayerController player = GameManager.Instance.BestActivePlayer;
            player.CurrentRoom = source;
            player.transform.position = new Vector2(46, 45);
            remotePlayers[1] = new Peer { assignedSlot = 1, room = source, netPos = new Vector2(44, 45) };
            remotePlayers[2] = new Peer { assignedSlot = 2, room = outside };
            int clears = 0;
            target.OnEnemiesCleared = delegate { clears++; };
            var transition = (DrillTransitionIterator)item.Begin(source, chest, false);
            DrillTransitionContext context = transition.context;
            Check(!context.RemoteRequested && context.Participants.Count == 2 && !context.Participants.ContainsKey(2),
                "host use snapshots only occupants of the source room");
            var frames = Frames(transition).GetEnumerator();
            Check(frames.MoveNext() && context.Target == target && context.ParticipantsInTarget,
                "native duplicate enters the runtime room through the host postfix");
            Check(drillCombatRooms.Contains(target) && !drillCombatRooms.Contains(source),
                "only the duplicate is excluded from teammate teleport");
            Check(!dungeon.data.cellData[135][10].HasCachedPhysicsTile,
                "host creation invalidates only the new room cache");
            for (int i = 0; i < 30 && !target.EverHadEnemies; i++) Check(frames.MoveNext(), "advance expansion");
            AIActor enemy = target.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear).Single();
            // An exempt actor must neither hold RoomClear open nor be forcibly erased.
            AIActor exempt = new AIActor(target) { IgnoreForRoomClear = true, IsNormalEnemy = false };
            target.RegisterEnemy(exempt);
            enemy.ApplyDamage(1);
            for (int i = 0; i < 3; i++)
            {
                Check(frames.MoveNext() && frames.Current is WaitForSeconds && ((WaitForSeconds)frames.Current).Seconds == 1f,
                    "live room-clear enemy keeps the native wave waiting");
                Check(clears == 0 && chest.IsLocked && context.ParticipantsInTarget && item.Changes > 0
                    && !drillRoomHistory.Any(e => e.Operation == DrillRoomOperation.ParticipantReturn),
                    "no premature clear, unlock, shrink or return");
            }
            enemy.ApplyDamage(1);
            Check(clears == 1 && target.GetActiveEnemies(RoomHandler.ActiveEnemyType.All).Single() == exempt,
                "lethal damage deregisters the enemy and raises the native room clear once");
            chest.specRigidbody.UnitCenter = new Vector2(140, 15);
            remotePlayers[1].room = target;
            remotePlayers[1].netPos = new Vector2(136, 15);
            remotePlayers[2].room = target;
            Check(frames.MoveNext() && !chest.IsLocked && context.ParticipantsInTarget,
                "wave completion unlocks chest before the native approach check");
            Check(frames.MoveNext() && context.ParticipantsInTarget && item.Changes > 0,
                "return is deferred until the player approaches");
            player.transform.position = chest.specRigidbody.UnitCenter;
            Check(frames.MoveNext() && context.ParticipantsInTarget && item.Changes > 0,
                "second participant still outside approach radius");
            remotePlayers[1].netPos = chest.specRigidbody.UnitCenter;
            int budget = 30;
            while (frames.MoveNext()) Check(--budget > 0, "native return completes");
            var returns = drillRoomHistory.Where(e => e.Operation == DrillRoomOperation.ParticipantReturn).ToList();
            Check(returns.Count == 2 && returns.Any(e => e.Slot == 0 && e.PlayerX == 46 && e.PlayerY == 45),
                "host returns to personal origin, late observer is not recruited");
            DrillRoomEvent returned = returns.Single(e => e.Slot == 1);
            Check(returned.Participant == ParticipantForSlot(1) && returned.PlayerX == 44 && returned.PlayerY == 45
                && !context.ParticipantsInTarget && (context.Participants[1].State & DrillParticipantState.InTarget) == 0,
                "native warp dispatches exactly one participant return to the original position");
            Check(item.Changes == 0, "native shrink reverses expansion");
            Check(source.IsRegistered(chest) && !chest.IsLocked && context.Completed,
                "native chest return and completion are published");
            Check(!drillHostRooms.ContainsKey(target) && drillCombatRooms.Contains(target),
                "late requests cannot use the old duplicate after disposal");

            RoomHandler failedRoom = new RoomHandler();
            Chest failedChest = new Chest();
            Exception fault = new InvalidOperationException("injected enemy registration fault");
            failedRoom.OnEnemyRegistered = delegate { throw fault; };
            var failedContext = new DrillTransitionContext { Target = failedRoom, Chest = failedChest };
            var wave = new DrillTransitionIterator(this, failedContext, item.Wave(dungeon, failedRoom, failedChest), false);
            int events = drillRoomHistory.Count;
            Exception caught = null;
            try { wave.MoveNext(); }
            catch (Exception error) { caught = error; }
            Check(caught == fault && activeDrillTransition == null && failedChest.IsLocked && drillRoomHistory.Count == events,
                "native registration failure propagates out of the wave without a return or leaked drill context");
        }

        private void CheckRemoteFallback(RoomHandler source, RoomHandler outside, bool interrupt)
        {
            var target = new RoomHandler();
            int x = interrupt ? 75 : 55;
            StampRoom(GameManager.Instance.Dungeon.data.cellData, target, x, 10, 10, 10, false, 101, 1);
            int clears = 0;
            target.OnEnemiesCleared = delegate { clears++; };
            remotePlayers[1].room = source;
            remotePlayers[1].netPos = new Vector2(44, 45);
            remotePlayers[2].room = outside;
            var player = GameManager.Instance.PrimaryPlayer;
            player.CurrentRoom = outside;
            player.transform.position = new Vector2(104, 83);
            GameManager.Instance.Dungeon.Target = target;
            var chest = new Chest();
            chest.transform.parent = source.hierarchyParent;
            chest.transform.position = new Vector2(45, 45);
            source.RegisterInteractable(chest);
            var item = new PaydayDrillItem();
            drillRequest.BeginRemoteInvoke(item);
            var transition = (DrillTransitionIterator)item.Begin(source, chest, true);
            drillRequest.EndRemoteInvoke();
            var context = transition.context;
            Check(context.RemoteRequested && context.Participants.Count == 1 && context.Participants.ContainsKey(1),
                "client request excludes the host and peer in another room");
            int start = drillRoomHistory.Count;
            var frames = Frames(transition).GetEnumerator();
            Check(frames.MoveNext() && drillCombatRooms.Contains(target) && !drillCombatRooms.Contains(source),
                "host registers remote fallback before combat");
            remotePlayers[1].room = target;
            remotePlayers[1].netPos = new Vector2(x + 4, 10);
            if (interrupt) {
                PublishDrillParticipants(DrillRoomOperation.ParticipantCameraHold, context);
                PublishDrillParticipants(DrillRoomOperation.ParticipantShrink, context);
                transition.Dispose();
                Check(!target.CompletelyPreventLeaving && context.Participants[1].State == DrillParticipantState.Entered,
                    "interrupted return clears input, camera and in-target flags");
            } else {
                int budget = 30;
                while (!target.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear))
                    Check(--budget > 0 && frames.MoveNext(), "fallback reaches wave");
                target.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear).Single().ApplyDamage(2);
                chest.specRigidbody.UnitCenter = target.Epicenter.ToVector2();
                Check(frames.MoveNext() && clears == 1 && !chest.IsLocked && context.ParticipantsInTarget,
                    "fallback clear precedes participant return");
                remotePlayers[1].netPos = chest.specRigidbody.UnitCenter;
                while (frames.MoveNext()) Check(--budget > 0, "fallback returns");
            }
            var returned = drillRoomHistory.Skip(start).Single(e => e.Operation == DrillRoomOperation.ParticipantReturn);
            Check(returned.Slot == 1 && returned.PlayerX == 44 && returned.PlayerY == 45 && context.Completed
                && source.IsRegistered(chest) && drillCombatRooms.Contains(target), "remote fallback restores owner and chest");
        }

        public static int RunAll()
        {
            checks = 0;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { sessionStarted = true };
            Instance = plugin;

            // Verify hook installer binds the exact 6-arg PhysicsEngine.GetTile overload.
            HarmonyLib.Harmony harmony = new HarmonyLib.Harmony();
            plugin.InstallRoomTilemapPhysicsHooks(harmony);
            Check(harmony.Patched.Count == 1 && harmony.Patched[0].Name == "GetTile"
                && harmony.Patched[0].GetParameters().Length == 6, "hook binds exact 6-arg PhysicsEngine.GetTile");

            // Setup world: MainTilemap (160x160, collision layer 1) + two Drill runtime rooms with different collision layer indices!
            tk2dTileMap mainMap = new tk2dTileMap("MainTilemap", 160, 160, 1);
            tk2dTileMap drillMap1 = new tk2dTileMap("Drill1_Override", 24, 24, 2);
            tk2dTileMap drillMap2 = new tk2dTileMap("Drill2_Override", 24, 24, 3);

            Dungeonator.DungeonData data = new Dungeonator.DungeonData { cellData = AllocGrid(160, 160) };
            Dungeonator.Dungeon dungeon = new Dungeonator.Dungeon { data = data, MainTilemap = mainMap };
            GameManager.Instance = new GameManager { Dungeon = dungeon };
            PhysicsEngine engine = new PhysicsEngine
            {
                TileMap = mainMap,
                m_cachedDungeonWidth = 100, // deliberately stale before runtime room creation!
                m_cachedDungeonHeight = 100
            };
            PhysicsEngine.Instance = engine;

            // Main floor room at (40..49, 40..49) AND another main room at (100..109, 80..89) outside small override map bounds.
            Dungeonator.RoomHandler mainRoomA = new Dungeonator.RoomHandler { name = "MainA" };
            Dungeonator.RoomHandler mainRoomB = new Dungeonator.RoomHandler { name = "MainB" };
            StampRoom(data.cellData, mainRoomA, 40, 40, 10, 10, false, 101, 1);
            StampRoom(data.cellData, mainRoomB, 100, 80, 10, 10, false, 102, 1);

            // Drill Room 1 at (115..124, 10..19) using drillMap1 (local coords 2..11, collision layer 2).
            // Critically: in mainMap, local coords (2..11, 2..11) are ALL FLOOR (-1)!
            Dungeonator.RoomHandler drillRoom1 = new Dungeonator.RoomHandler
            {
                name = "Drill1",
                OverrideTilemap = drillMap1
            };
            StampRoom(data.cellData, drillRoom1, 115, 10, 10, 10, true, 201, 2);
            // A non-drill creation must not repair either stale bounds or the cache.
            data.cellData[115][10].HasCachedPhysicsTile = true;
            data.cellData[115][10].CachedPhysicsTile = null;
            DrillRuntimeRoomCreatedPostfix(drillRoom1);
            plugin.IsClient = true;
            plugin.drillReplayCreation = new DrillRoomEvent { Operation = DrillRoomOperation.CreepyEye, TargetX = 115, TargetY = 10 };
            DrillRuntimeRoomCreatedPostfix(drillRoom1);
            plugin.drillReplayCreation = new DrillRoomEvent { Operation = DrillRoomOperation.Duplicate, TargetX = 135, TargetY = 10 };
            DrillRuntimeRoomCreatedPostfix(drillRoom1);
            plugin.drillReplayCreation = new DrillRoomEvent { Operation = DrillRoomOperation.Fallback, TargetX = 115, TargetY = 10 };
            plugin.sessionStarted = false;
            DrillRuntimeRoomCreatedPostfix(drillRoom1);
            plugin.sessionStarted = true;
            Check(!plugin.drillCombatRooms.Contains(drillRoom1), "ordinary, eye, mismatched and inactive rooms stay eligible");
            drillRoom1.OverrideTilemap = null;
            DrillRuntimeRoomCreatedPostfix(drillRoom1);
            drillRoom1.OverrideTilemap = drillMap1;
            Check(engine.m_cachedDungeonWidth == 100 && engine.m_cachedDungeonHeight == 100
                && data.cellData[115][10].HasCachedPhysicsTile,
                "ordinary, eye, mismatched, inactive and mapless room creations skip the repair");
            DrillRuntimeRoomCreatedPostfix(drillRoom1);
            plugin.drillReplayCreation = null;
            Check(plugin.drillCombatRooms.Contains(drillRoom1), "client recognizes the replayed fallback");
            var duplicate = new RoomHandler { area = new CellArea(new IntVector2(90, 16), new IntVector2(10, 10)) };
            plugin.drillReplayCreation = new DrillRoomEvent { Operation = DrillRoomOperation.Duplicate, TargetX = 90, TargetY = 16 };
            DrillRuntimeRoomCreatedPostfix(duplicate);
            plugin.drillReplayCreation = null;
            Check(plugin.drillCombatRooms.Contains(duplicate) && plugin.drillCombatRooms.Contains(drillRoom1),
                "a subsequent duplicate keeps both client runtime targets excluded");
            plugin.IsClient = false;
            Check(plugin.drillRoomHistory.Count == 0, "client replay does not publish host room events");
            Check(engine.m_cachedDungeonWidth == 160 && engine.m_cachedDungeonHeight == 160,
                "runtime room creation refreshes cached physics dungeon bounds");
            Check(!data.cellData[115][10].HasCachedPhysicsTile,
                "runtime room creation invalidates pre-existing stale cell cache");

            // Case 1 (Positive): Host stays in main floor (engine.TileMap == mainMap), client fights in Drill1.
            // Querying Drill1's wall at (115, 10) must hit drillMap1 (tile 201, layer 2), NOT mainMap's empty floor (-1)!
            PhysicsEngine.Tile drillWall = engine.GetTile(115, 10, mainMap, 1, "Collision Layer", data);
            Check(drillWall != null && drillWall.SourceMap == drillMap1 && drillWall.SourceTileId == 201 && drillWall.SourceLayer == 2,
                "split-room drill wall resolves from OverrideTilemap and its own collision layer");
            Check(engine.TileMap == mainMap, "engine.TileMap restored to mainMap after drill query");

            // Drill interior floor (117, 13) must remain passable even if mainMap has a wall at local (4, 5)!
            mainMap.Layers[1].SetTile(4, 5, 999);
            PhysicsEngine.Tile drillFloor = engine.GetTile(117, 13, mainMap, 1, "Collision Layer", data);
            Check(drillFloor == null, "drill floor ignores unrelated wall at same local coordinates in mainMap");
            Check(engine.TileMap == mainMap, "engine.TileMap stays mainMap after drill floor query");

            // Case 2 (Positive + Negative Control 2): Reverse split-room! Local enters Drill1 (engine.TileMap == drillMap1).
            // Main floor room walls (both inside and outside drillMap1's 24x24 size) MUST still collide!
            engine.ClearAllCachedTiles(data);
            engine.TileMap = drillMap1;
            PhysicsEngine.Tile mainWallFar = engine.GetTile(100, 80, drillMap1, 2, "Collision Layer", data);
            Check(mainWallFar != null && mainWallFar.SourceMap == mainMap && mainWallFar.SourceTileId == 102 && mainWallFar.SourceLayer == 1,
                "main floor wall outside OverrideTilemap dimensions does not disappear while local is in drill room");
            Check(engine.TileMap == drillMap1, "engine.TileMap restored to drillMap1 after main-floor query");

            // Even if m_nbt still passed stale mainMap while engine.TileMap == drillMap1!
            engine.ClearAllCachedTiles(data);
            PhysicsEngine.Tile mainWallStaleParam = engine.GetTile(40, 40, mainMap, 1, "Collision Layer", data);
            Check(mainWallStaleParam != null && mainWallStaleParam.SourceMap == mainMap && mainWallStaleParam.SourceTileId == 101,
                "main floor wall resolves properly even when tileMap param matches mainMap but engine.TileMap is drillMap1");
            Check(engine.TileMap == drillMap1, "engine.TileMap restored when only engine.TileMap differed");

            // Case 3 (Positive): Consecutive Drill #2 while Drill #1 still exists!
            engine.TileMap = mainMap;
            Dungeonator.RoomHandler drillRoom2 = new Dungeonator.RoomHandler
            {
                name = "Drill2",
                OverrideTilemap = drillMap2
            };
            StampRoom(data.cellData, drillRoom2, 135, 10, 10, 10, true, 301, 3);
            data.cellData[135][10].HasCachedPhysicsTile = true;
            plugin.CheckDrillWave(mainRoomA, drillRoom2, mainRoomB);
            plugin.CheckRemoteFallback(mainRoomA, mainRoomB, false);
            plugin.CheckRemoteFallback(mainRoomA, mainRoomB, true);
            // Make local (2, 2) a floor in drillMap1 (simulate expanded wall) while still wall in drillMap2.
            drillMap1.Layers[2].SetTile(2, 2, -1);
            data.cellData[115][10].HasCachedPhysicsTile = false;
            data.cellData[115][10].CachedPhysicsTile = null;
            PhysicsEngine.Tile d1Expanded = engine.GetTile(115, 10, mainMap, 1, "Collision Layer", data);
            PhysicsEngine.Tile d2Wall = engine.GetTile(135, 10, mainMap, 1, "Collision Layer", data);
            Check(d1Expanded == null, "ExpandRoom cache invalidation exposes floor in Drill1 OverrideTilemap");
            Check(d2Wall != null && d2Wall.SourceMap == drillMap2 && d2Wall.SourceTileId == 301 && d2Wall.SourceLayer == 3,
                "consecutive Drill2 uses its own OverrideTilemap independently of Drill1");

            // Geometric wall probe only. Native wave completion is exercised separately above.
            // Simulate 80 steps of diagonal bouncing with knockback; enemy must stay strictly inside [136..143, 11..18].
            int ex = 140, ey = 14, vx = 1, vy = 1;
            for (int step = 0; step < 80; step++)
            {
                int nx = ex + vx;
                if (engine.GetTile(nx, ey, mainMap, 1, "Collision Layer", data) != null) vx = -vx;
                else ex = nx;
                int ny = ey + vy;
                if (engine.GetTile(ex, ny, mainMap, 1, "Collision Layer", data) != null) vy = -vy;
                else ey = ny;
                Check(ex >= 136 && ex <= 143 && ey >= 11 && ey <= 18,
                    "bouncing enemy never escapes Drill2 walls at step " + step);
            }

            // Case 5 (Positive): Recursive diagonal wall lookup & exception safety restore engine.TileMap cleanly.
            data.cellData[135][11].HasCachedPhysicsTile = false;
            data.cellData[135][11].CachedPhysicsTile = null;
            data.cellData[135][11].diagonalUpRedirect = true;
            data.cellData[135][12].HasCachedPhysicsTile = false;
            data.cellData[135][12].CachedPhysicsTile = null;
            PhysicsEngine.Tile diagTile = engine.GetTile(135, 11, mainMap, 1, "Collision Layer", data);
            Check(diagTile != null && diagTile.SourceMap == drillMap2 && engine.TileMap == mainMap,
                "recursive diagonal GetTile resolves from OverrideTilemap and restores engine.TileMap");

            data.cellData[135][13].HasCachedPhysicsTile = false;
            data.cellData[135][13].CachedPhysicsTile = null;
            foreach (tk2dTileMap original in new tk2dTileMap[] { mainMap, null, drillMap2 })
            {
                engine.TileMap = original;
                Exception fault = new InvalidOperationException("injected-gettile-fault");
                engine.ThrowInsideGetTile = fault;
                Exception caught = null;
                try { engine.GetTile(135, 13, mainMap, 1, "Collision Layer", data); }
                catch (Exception error) { caught = error; }
                engine.ThrowInsideGetTile = null;
                Check(caught == fault && engine.TileMap == original,
                    "finalizer returns the original exception and restores the exact engine map");
            }
            engine.TileMap = null;
            PhysicsEngine.Tile fromNull = engine.GetTile(135, 13, mainMap, 1, "Collision Layer", data);
            Check(fromNull != null && fromNull.SourceMap == drillMap2 && engine.TileMap == null,
                "successful wall query restores an initially null map");
            engine.TileMap = mainMap;

            // Case 6 (Negative Control 3): Singleplayer (sessionStarted = false) leaves GetTile untouched.
            plugin.sessionStarted = false;
            data.cellData[135][14].HasCachedPhysicsTile = false;
            data.cellData[135][14].CachedPhysicsTile = null;
            tk2dTileMap singleMap = mainMap;
            int singleLayer = 1;
            RoomTilemapQueryState state;
            RoomTilemapPhysicsGetTilePrefix(engine, 135, 14, ref singleMap, ref singleLayer, "Collision Layer", data, out state);
            Check(!state.Swapped && singleMap == mainMap && singleLayer == 1 && engine.TileMap == mainMap,
                "singleplayer session leaves GetTile untouched");
            engine.TileMap = drillMap1;
            Check(RoomTilemapPhysicsGetTileFinalizer(engine, null, state) == null && engine.TileMap == drillMap1,
                "no swap leaves another writer's map alone");
            engine.TileMap = mainMap;

            // Case 7 (Zero-allocation warm cached path check).
            plugin.sessionStarted = true;
            PhysicsEngine.Tile cachedCheck = engine.GetTile(135, 10, mainMap, 1, "Collision Layer", data);
            Check(cachedCheck != null && cachedCheck.SourceMap == drillMap2, "cached drill tile ready");
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            for (int i = 0; i < 128; i++) engine.GetTile(135, 10, mainMap, 1, "Collision Layer", data);
            long before = allocated();
            for (int i = 0; i < 4096; i++) engine.GetTile(135, 10, mainMap, 1, "Collision Layer", data);
            long delta = allocated() - before;
            Check(delta == 0, "cached GetTile hot path allocates 0 bytes (got " + delta + ")");

            Console.WriteLine("PASS test_drill_room_tilemap_physics checks=" + checks + "/" + checks + " warmAllocBytes=" + delta);
            return checks;
        }
    }
}
'@

$prodBody = ($prodSource -replace '(?m)^using [^;]+;\r?\n', '')
$harness = $harness.Replace('/*ROOM_METHODS*/', ($roomMethods -join "`n"))
$harness = $harness.Replace('/*DRILL_METHODS*/', ($drillMethods -join "`n"))
$harness = $harness.Replace('/*PLUGIN_MEMBERS*/', ($pluginMembers -join "`n"))
$harness = $harness.Replace('/*DRILL_TYPES*/', ($drillTypes -join "`n"))
$fullSource = $harness + "`n" + $prodBody
Add-Type -TypeDefinition $fullSource -CompilerOptions '/langversion:5'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::RunAll()
if ($count -lt 15) { throw "Unexpected check count: $count" }
