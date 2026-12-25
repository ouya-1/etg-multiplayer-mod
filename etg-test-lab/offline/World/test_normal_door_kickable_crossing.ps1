#requires -Version 7.0
param([string]$NativeSource = $env:ETGM_DECOMPILED_ROOT)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))

function Read-NativeMethod([string]$source, [string]$signature) {
    $start = $source.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing native method: $signature" }
    $open = $source.IndexOf('{', $start)
    if ($open -lt 0) { throw "Missing native method body: $signature" }
    $depth = 0
    for ($i = $open; $i -lt $source.Length; $i++) {
        if ($source[$i] -eq '{') { $depth++ }
        elseif ($source[$i] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $source.Substring($start, $i - $start + 1) }
        }
    }
    throw "Unclosed native method: $signature"
}

$doorKickSource = Get-Content -LiteralPath (Join-Path $root 'src/World/EtgMultiplayerNormalDoorKickable.cs') -Raw
$kickSource = Get-Content -LiteralPath (Join-Path $root 'src/World/EtgMultiplayerKickable.cs') -Raw
$wireSource = Get-Content -LiteralPath (Join-Path $root 'src/Networking/EtgMultiplayerKickableWire.cs') -Raw
$roomsSource = Get-Content -LiteralPath (Join-Path $root 'src/World/EtgMultiplayerRooms.cs') -Raw
$NativeSource = if ($NativeSource) { [IO.Path]::GetFullPath($NativeSource) } else { Join-Path $root 'decompiled' }
$nativeKickablePath = Join-Path $NativeSource 'KickableObject.cs'
if (![IO.File]::Exists($nativeKickablePath)) {
    Write-Output "BLOCKED: missing KickableObject.cs in $NativeSource; set -NativeSource or ETGM_DECOMPILED_ROOT"
    exit 2
}
$nativeKickable = [IO.File]::ReadAllText($nativeKickablePath)
$nativeNoPits = Read-NativeMethod $nativeKickable 'private void NoPits('
$nativeOnCollision = Read-NativeMethod $nativeKickable 'private void OnCollision('
$nativeNoPits = $nativeNoPits.Replace('private void NoPits', 'public void NoPits')
$nativeOnCollision = $nativeOnCollision.Replace('private void OnCollision', 'public void OnCollision')
$nativeOnCollision = $nativeOnCollision.Replace('base.specRigidbody', 'specRigidbody')

# Static wiring checks: TickRemoteNormalDoors / ClearRemoteNormalDoorState wired; no wall/pit bypass.
if ($roomsSource -notmatch 'TickRemoteNormalDoors\(\);') {
    throw 'Expected TickRemoteNormalDoors() call in EtgMultiplayerRooms.cs'
}
if ($roomsSource -notmatch 'ClearRemoteNormalDoorState\(\);') {
    throw 'Expected ClearRemoteNormalDoorState() call in EtgMultiplayerRooms.cs'
}
if (($kickSource -match 'NoPits|PhysicsEngine\.SkipCollision\s*=\s*true;[^\r\n]*TileMap') -or ($doorKickSource -match 'NoPits|PhysicsEngine\.SkipCollision\s*=\s*true;[^\r\n]*TileMap')) {
    throw 'Kickable code must never bypass native NoPits or TileMap wall collisions'
}

$doorKickBody = $doorKickSource -replace '(?m)^using [^\r\n]+;\r?\n?', ''
$wireBody = $wireSource -replace '(?m)^using [^\r\n]+;\r?\n?', ''

$members = foreach ($name in @('KickableBits', 'KickableBinding', 'KickableSnapshot',
    'KickableStartPostfix', 'KickableInWorld', 'FindKickable\(int id\)', 'HandleKickableState',
    'PositionKickable', 'DeregisterRollingKickable', 'ReplayKickable', 'TickKickables',
    'ClearKickables', 'ApplyKickableRequest')) {
    $match = [regex]::Match($kickSource, '(?ms)(?:^        \[[^\r\n]+\]\r?\n)?^        (?:public|private) [^\r\n]*\b' + $name + '(?=\(|\r?$)[^\r\n]*\r?\n        \{\r?\n.*?^        \}')
    if (!$match.Success) { throw "Production member not found in EtgMultiplayerKickable.cs: $name" }
    $match.Value
}
$fields = [regex]::Match($kickSource, '(?ms)^        private const int KickableCapacity.*?^        private int requestedKickSlot;')
if (!$fields.Success) { throw 'Production fields not found in EtgMultiplayerKickable.cs' }

$harnessPrefix = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        }
    }
}

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static explicit operator Vector3(Vector2 v) { return new Vector3(v.x, v.y, 0f); }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static explicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
        public RoomHandler GetAbsoluteRoom()
        {
            if (x < 0f) return null;
            return x < 15f ? RoomHandler.Bosco : RoomHandler.Fireplace;
        }
    }

    public sealed class GameObject
    {
        public string name;
        public bool activeSelf = true;
        public Transform transform;
        public GameObject(string name)
        {
            this.name = name;
            this.transform = new Transform(this);
        }
        public void SetActive(bool value) { activeSelf = value; }
        public bool activeInHierarchy
        {
            get
            {
                Transform cur = transform;
                while (cur != null)
                {
                    if (cur.gameObject != null && !cur.gameObject.activeSelf) return false;
                    cur = cur.parent;
                }
                return true;
            }
        }
    }

    public sealed class Transform
    {
        public GameObject gameObject;
        public Transform parent;
        public Vector3 position;
        public Transform(GameObject go) { gameObject = go; }
    }

    public static class Time { public static float unscaledTime = 10f; }
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public static IntVector2 Zero { get { return new IntVector2(0, 0); } }
    public static IntVector2 Down { get { return new IntVector2(0, -1); } }
    public static IntVector2 Right { get { return new IntVector2(1, 0); } }
    public static IntVector2 Up { get { return new IntVector2(0, 1); } }
    public static IntVector2 Left { get { return new IntVector2(-1, 0); } }
    public static IntVector2 operator +(IntVector2 left, IntVector2 right) { return new IntVector2(left.x + right.x, left.y + right.y); }
    public static IntVector2 operator -(IntVector2 left, IntVector2 right) { return new IntVector2(left.x - right.x, left.y - right.y); }
    public static bool operator ==(IntVector2 left, IntVector2 right) { return left.x == right.x && left.y == right.y; }
    public static bool operator !=(IntVector2 left, IntVector2 right) { return !(left == right); }
    public override bool Equals(object value) { return value is IntVector2 && this == (IntVector2)value; }
    public override int GetHashCode() { return x * 397 ^ y; }
}

public sealed class PixelCollider
{
    public IntVector2 LowerLeft, LowerRight, UpperLeft, UpperRight;
    public int MinX, MaxX, MinY, MaxY;
    public bool ContainsPixel(IntVector2 pixel)
    {
        return pixel.x >= MinX && pixel.x <= MaxX && pixel.y >= MinY && pixel.y <= MaxY;
    }
}

public sealed class CollisionData
{
    public enum CollisionType { TileMap = 0, Other = 1 }
    public CollisionType collisionType;
    public SpeculativeRigidbody OtherRigidbody;
    public Vector2 Normal, Contact;
}

public static class PhysicsEngine
{
    public static Vector2 PixelToUnitMidpoint(IntVector2 pixel) { return new Vector2(pixel.x, pixel.y); }
}

public static class Mathf
{
    public static float Sign(float value) { return value < 0f ? -1f : (value > 0f ? 1f : 0f); }
}

public static class BraveMathCollege
{
    public static float ActualSign(float value) { return value < 0f ? -1f : (value > 0f ? 1f : 0f); }
}

namespace Dungeonator
{
    public sealed class DungeonData { }
    public sealed class Dungeon
    {
        public readonly DungeonData data = new DungeonData();
        public bool supportsFalling = true;
        public Func<Vector2, bool> fallingPredicate;
        public readonly List<SpeculativeRigidbody> platforms = new List<SpeculativeRigidbody>();
        public bool CellSupportsFalling(Vector2 point) { return fallingPredicate == null ? supportsFalling : fallingPredicate(point); }
        public List<SpeculativeRigidbody> GetPlatformsAt(Vector2 point) { return platforms; }
    }

    public sealed class RoomHandler
    {
        public static RoomHandler Bosco = new RoomHandler("Castle_Bosco");
        public static RoomHandler Fireplace = new RoomHandler("Castle_Fireplace");
        public static readonly List<global::KickableObject> unassignedInteractableObjects = new List<global::KickableObject>();

        public readonly string name;
        public readonly GameObject rootObject;
        public Transform hierarchyParent { get { return rootObject.transform; } }
        public readonly List<global::DungeonDoorController> connectedDoors = new List<global::DungeonDoorController>();
        public readonly List<global::KickableObject> members = new List<global::KickableObject>();
        public bool IsSealed;
        public bool IsSecretRoom;
        public int removals;

        public RoomHandler(string name)
        {
            this.name = name;
            rootObject = new GameObject("Room_" + name);
        }

        public bool SetRoomActive(bool active)
        {
            rootObject.SetActive(active);
            return true;
        }

        public bool IsRegistered(global::KickableObject item) { return members.Contains(item); }
        public void DeregisterInteractable(global::KickableObject item)
        {
            if (!members.Remove(item)) throw new Exception("Deregistering unregistered interactable from " + name);
            removals++;
        }
    }
}

public sealed class SpeculativeRigidbody
{
    public bool enabled = true;
    public Vector2 Velocity;
    public object projectile;
    public PixelCollider PrimaryPixelCollider;
    public Vector2 UnitBottomLeft;
    public Vector2 UnitTopRight;
    public Vector2 UnitCenter
    {
        get { return new Vector2(0.5f * (UnitBottomLeft.x + UnitTopRight.x), 0.5f * (UnitBottomLeft.y + UnitTopRight.y)); }
        set { UnitBottomLeft = new Vector2(value.x - 0.25f, value.y - 0.25f); UnitTopRight = new Vector2(value.x + 0.25f, value.y + 0.25f); }
    }
    public void Reinitialize() { }
}

public sealed class tk2dSprite { }
public sealed class tk2dSpriteAnimator { }

public sealed class DungeonDoorSubsidiaryBlocker
{
    public bool isSealed;
}

public sealed class RuntimeExitDefinition
{
    public RoomHandler upstreamRoom;
    public RoomHandler downstreamRoom;
}

public class DungeonDoorController
{
    public enum DungeonDoorMode
    {
        COMPLEX,
        BOSS_DOOR_ONLY_UNSEALS,
        SINGLE_DOOR,
        ONE_WAY_DOOR_ONLY_UNSEALS,
        FINAL_BOSS_DOOR
    }

    public sealed class DoorModule
    {
        public tk2dSpriteAnimator animator = new tk2dSpriteAnimator();
        public tk2dSprite sprite = new tk2dSprite();
        public SpeculativeRigidbody rigidbody = new SpeculativeRigidbody();
    }

    public DungeonDoorMode doorMode = DungeonDoorMode.COMPLEX;
    protected bool doorClosesAfterEveryOpen;
    private bool m_isDestroyed;
    private bool m_open;
    public bool m_wasOpenWhenSealed;

    public DoorModule[] doorModules;
    public bool northSouth = true;
    public RuntimeExitDefinition exitDefinition;
    public RoomHandler upstreamRoom;
    public RoomHandler downstreamRoom;
    public bool OneWayDoor;
    public DungeonDoorSubsidiaryBlocker subsidiaryBlocker;
    public DungeonDoorController subsidiaryDoor;
    public DungeonDoorController parentDoor;
    public bool isLocked;
    public bool lockIsBusted;
    private bool isSealed;

    public int OpenCalls;
    public bool LastFlipped;

    public DungeonDoorMode Mode { get { return doorMode; } }
    public bool IsOpen
    {
        get
        {
            if (doorMode == DungeonDoorMode.BOSS_DOOR_ONLY_UNSEALS || doorMode == DungeonDoorMode.FINAL_BOSS_DOOR
                || doorMode == DungeonDoorMode.ONE_WAY_DOOR_ONLY_UNSEALS) return true;
            return m_open;
        }
    }
    public bool IsSealed { get { return isSealed; } set { isSealed = value; } }

    public void SetClosesAfterEveryOpen(bool value) { doorClosesAfterEveryOpen = value; }
    public void SetDestroyed(bool value) { m_isDestroyed = value; }

    public void Open(bool flipped = false)
    {
        if (doorMode == DungeonDoorMode.BOSS_DOOR_ONLY_UNSEALS || doorMode == DungeonDoorMode.FINAL_BOSS_DOOR
            || doorMode == DungeonDoorMode.ONE_WAY_DOOR_ONLY_UNSEALS || IsSealed || isLocked || m_isDestroyed || m_open)
            return;
        m_open = true;
        OpenCalls++;
        LastFlipped = flipped;
        if (doorModules != null)
            for (int i = 0; i < doorModules.Length; i++)
                if (doorModules[i] != null && doorModules[i].rigidbody != null)
                    doorModules[i].rigidbody.enabled = false;
    }

    public void SealForCombat()
    {
        m_wasOpenWhenSealed = m_open;
        m_open = false;
        isSealed = true;
        if (doorModules != null)
            for (int i = 0; i < doorModules.Length; i++)
                if (doorModules[i] != null && doorModules[i].rigidbody != null)
                    doorModules[i].rigidbody.enabled = true;
    }

    public void UnsealAfterCombat()
    {
        isSealed = false;
        if (m_wasOpenWhenSealed) Open(LastFlipped);
    }

    public bool BlocksSegment(float x0, float y0, float x1, float y1)
    {
        if (doorModules == null) return false;
        for (int i = 0; i < doorModules.Length; i++)
        {
            SpeculativeRigidbody rb = doorModules[i].rigidbody;
            if (rb == null || !rb.enabled) continue;
            float minX = Math.Min(x0, x1), maxX = Math.Max(x0, x1);
            float minY = Math.Min(y0, y1), maxY = Math.Max(y0, y1);
            if (maxX >= rb.UnitBottomLeft.x && minX <= rb.UnitTopRight.x
                && maxY >= rb.UnitBottomLeft.y && minY <= rb.UnitTopRight.y)
                return true;
        }
        return false;
    }

    public static DungeonDoorController Create(bool northSouth, float minX, float minY, float maxX, float maxY,
        RoomHandler up, RoomHandler down, DungeonDoorMode mode = DungeonDoorMode.COMPLEX)
    {
        var mod = new DoorModule();
        mod.rigidbody.UnitBottomLeft = new Vector2(minX, minY);
        mod.rigidbody.UnitTopRight = new Vector2(maxX, maxY);
        mod.rigidbody.enabled = true;
        return new DungeonDoorController
        {
            doorMode = mode,
            northSouth = northSouth,
            exitDefinition = new RuntimeExitDefinition { upstreamRoom = up, downstreamRoom = down },
            upstreamRoom = up,
            downstreamRoom = down,
            doorModules = new DoorModule[] { mod }
        };
    }
}

public sealed class MinorBreakable
{
    public int instance, id;
    public int GetInstanceID() { return instance; }
    public bool IsBroken, destroyOnBreak, makeParallelOnBreak, explodesOnBreak;
    public string breakAnimName = "break";
}

public sealed class SpriteCollection { public readonly int[] spriteDefinitions = new int[8]; }
public sealed class BarrelSprite { public readonly SpriteCollection Collection = new SpriteCollection(); public int Id; public void SetSprite(int id) { Id = id; } }
public sealed class BarrelAnimator { public void Stop() { } }
public sealed class BarrelVfx { public bool Active; public void SetActive(bool active) { Active = active; } }

public sealed class KickableObject
{
    readonly RoomHandler m_room;
    public readonly GameObject gameObject;
    public Transform transform { get { return gameObject.transform; } }
    public readonly MinorBreakable minor;
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly BarrelSprite sprite = new BarrelSprite();
    public readonly BarrelAnimator spriteAnimator = new BarrelAnimator();
    public readonly BarrelVfx timerVFX = new BarrelVfx();
    public bool enabled = true;

    public KickableObject(int instance, int id, float x, float y, RoomHandler room, bool underWrapper)
    {
        m_room = room;
        minor = new MinorBreakable { instance = instance, id = id };
        gameObject = new GameObject("WaterBarrel_" + id);
        if (room != null)
        {
            if (underWrapper)
            {
                GameObject wrapper = new GameObject("PlaceableWrapper_" + id);
                wrapper.transform.parent = room.hierarchyParent;
                transform.parent = wrapper.transform;
            }
            else
            {
                transform.parent = room.hierarchyParent;
            }
        }
        transform.position = new Vector3(x, y, 0f);
    }

    public T GetComponent<T>() where T : class { return minor as T; }
    public float GetDistanceToPoint(Vector2 point)
    {
        float dx = point.x - transform.position.x;
        float dy = point.y - transform.position.y;
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }
    public void Interact(KickableObject player)
    {
        specRigidbody.Velocity = new Vector2(8f, 0f);
    }
}

public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
    public KickableObject PrimaryPlayer = new KickableObject(999, 999, 0f, 0f, null, false);
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public sealed class Peer
        {
            public bool hasPos;
            public int floor;
            public float lastPacketTime;
            public Vector3 netPos;
            public RoomHandler resolvedRoom;
        }
        public struct PlayerVitals
        {
            public byte flags;
            public float health;
            public float armor;
        }

        const uint Magic = 123;
        const byte ProtocolRevision = 1, EnvironmentMinor = 2;
        const int EnvironmentPacketSize = 40;
        const byte EnvironmentAckApplied = 1, EnvironmentAckUnknown = 2;

        bool IsClient, hosting = true, sessionStarted = true;
        int hostFloorCounter = 1;
        readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies = new Dictionary<int, SpeculativeRigidbody>();
        readonly HashSet<int> downedSlots = new HashSet<int>();
        readonly HashSet<RoomHandler> bossHeldRooms = new HashSet<RoomHandler>();

        Vector2 kickerPos;
        int capturedCount;

        bool EnvironmentSceneReady() { return true; }
        bool IsCoopDown(int slot) { return downedSlots.Contains(slot); }
        bool BossAssemblyHolding(RoomHandler room) { return room != null && bossHeldRooms.Contains(room); }
        RoomHandler ResolveRemoteRoom(Peer peer) { return peer.resolvedRoom; }
        static bool IsFinite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }
        static int ComputeEnvironmentId(int kind, MinorBreakable item) { return item.id; }
        static void OnTeleportedObstacleReinitialized(SpeculativeRigidbody body) { }
        bool TryReplayEnvironmentState(byte[] data) { return true; }
        void ClearPendingEnvironmentReplay(int id) { }
        void EnvironmentLogThrottled(string key, string message) { throw new Exception(message); }
        bool TryCoopPosition(int slot, out Vector2 position) { position = kickerPos; return true; }
        void CaptureKickable(KickableBinding binding, bool force) { capturedCount++; }
        void ResendKickableStates() { }
'@

$driverSuffix = @'
        readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
        int nativeStopCalls;
        void StopRolling(bool bounceBack) { nativeStopCalls++; specRigidbody.Velocity = Vector2.zero; }
'@ + $nativeNoPits + $nativeOnCollision + @'
        static int checks;
        static void Check(bool cond, string label)
        {
            if (!cond) throw new Exception("FAIL: " + label);
            checks++;
        }

        void FeedClient(int id, uint seq, byte flags, float x, float y)
        {
            HandleKickableState(KickableWire.Build(Magic, ProtocolRevision, false,
                new KickableEvent { Id = id, Sequence = seq, Flags = flags, X = x, Y = y, Sprite = 3 }));
            TickKickables(0.051f);
        }

        public static string RunAll()
        {
            checks = 0;
            // ===== 1. Core geometry & eligibility unit tests (positive + negative controls) =====
            var baseInput = new NormalDoorRemoteCrossingCore.DoorEligibilityInput
            {
                IsHost = true,
                SessionStarted = true,
                RemotePlayerLiving = true,
                RemotePlayerDowned = false,
                DoorIsOpen = false,
                DoorIsSealed = false,
                DoorIsLocked = false,
                DoorOneWay = false,
                DoorClosesAfterEveryOpen = false,
                DoorIsDestroyed = false,
                IsOrdinaryDoorMode = true,
                HasBlockingModuleCollider = true
            };

            // Positive: proximity and continuous crossing (NS and EW)
            Check(NormalDoorRemoteCrossingCore.ShouldOpenForRemoteMovement(
                baseInput, false, 0f, 0f, 14.3f, 5.0f, 15.0f, 4.0f, 15.5f, 6.0f),
                "ordinary EW door opens on proximity within 0.85");
            Check(!NormalDoorRemoteCrossingCore.ShouldOpenForRemoteMovement(
                baseInput, false, 0f, 0f, 13.5f, 5.0f, 15.0f, 4.0f, 15.5f, 6.0f),
                "distant player does not open unrelated door");
            Check(NormalDoorRemoteCrossingCore.ShouldOpenForRemoteMovement(
                baseInput, true, 13.8f, 5.0f, 16.8f, 5.0f, 15.0f, 4.0f, 15.5f, 6.0f),
                "fast continuous crossing across doorway opens door even if endpoints are >0.85 away");
            // Negative: teleporter jump (> 6 units) crossing line to a closed door must NOT open it
            Check(!NormalDoorRemoteCrossingCore.ShouldOpenForRemoteMovement(
                baseInput, true, 5.0f, 5.0f, 25.0f, 5.0f, 15.0f, 4.0f, 15.5f, 6.0f),
                "teleporter jump does not open closed door along chord");

            // Flip direction parity with native CheckForPlayerCollision
            Check(!NormalDoorRemoteCrossingCore.ComputeDoorOpenFlipped(true, 10f, 10f, 10f, 9f), "NS from south -> not flipped");
            Check(NormalDoorRemoteCrossingCore.ComputeDoorOpenFlipped(true, 10f, 10f, 10f, 11f), "NS from north -> flipped");
            Check(!NormalDoorRemoteCrossingCore.ComputeDoorOpenFlipped(false, 15f, 5f, 14f, 5f), "EW from west -> not flipped");
            Check(NormalDoorRemoteCrossingCore.ComputeDoorOpenFlipped(false, 15f, 5f, 16f, 5f), "EW from east -> flipped");

            // Negative controls on every single restricted door / player flag
            var neg = baseInput; neg.DoorIsLocked = true;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "locked door rejected");
            neg = baseInput; neg.DoorIsSealed = true;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "sealed door rejected");
            neg = baseInput; neg.DoorOneWay = true;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "one-way door rejected");
            neg = baseInput; neg.DoorClosesAfterEveryOpen = true;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "auto-reclosing door rejected");
            neg = baseInput; neg.DoorIsDestroyed = true;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "destroyed door rejected");
            neg = baseInput; neg.IsOrdinaryDoorMode = false;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "boss/one-way-only door mode rejected");
            neg = baseInput; neg.SubsidiaryBlockerSealed = true;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "sealed subsidiary blocker (pressure/seal) rejected");
            neg = baseInput; neg.SubsidiaryDoorBlocked = true;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "blocked subsidiary door rejected");
            neg = baseInput; neg.ParentDoorBlocked = true;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "blocked parent door rejected");
            neg = baseInput; neg.UpstreamRoomSealed = true;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "sealed upstream room rejected");
            neg = baseInput; neg.DownstreamRoomSealed = true;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "sealed downstream room rejected");
            neg = baseInput; neg.UpstreamSecretRoom = true;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "hidden upstream room rejected");
            neg = baseInput; neg.DownstreamSecretRoom = true;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "hidden downstream room rejected");
            neg = baseInput; neg.UpstreamBossAssemblyHolding = true;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "upstream boss assembly holding rejected");
            neg = baseInput; neg.DownstreamBossAssemblyHolding = true;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "downstream boss assembly holding rejected");
            neg = baseInput; neg.HasBlockingModuleCollider = false;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "missing wall collider rejected");
            neg = baseInput; neg.RemotePlayerLiving = false;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "dead/ghost remote player rejected");
            neg = baseInput; neg.RemotePlayerDowned = true;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "downed remote player rejected");
            neg = baseInput; neg.IsHost = false;
            Check(!NormalDoorRemoteCrossingCore.IsOrdinaryDoorEligible(neg), "client side never mutates doors");

            // ===== 2. Host TickRemoteNormalDoors integration: round-trip, combat seal, restricted doors =====
            RoomHandler.Bosco = new RoomHandler("Castle_Bosco");
            RoomHandler.Fireplace = new RoomHandler("Castle_Fireplace");
            RoomHandler.unassignedInteractableObjects.Clear();

            var host = new EtgMultiplayerPlugin { IsClient = false, hosting = true, sessionStarted = true, hostFloorCounter = 1 };
            var mainDoor = DungeonDoorController.Create(false, 14.8f, 4.0f, 15.2f, 6.0f, RoomHandler.Bosco, RoomHandler.Fireplace);
            var corridorSubDoor = DungeonDoorController.Create(false, 17.8f, 4.0f, 18.2f, 6.0f, RoomHandler.Bosco, RoomHandler.Fireplace,
                DungeonDoorController.DungeonDoorMode.SINGLE_DOOR);
            mainDoor.subsidiaryDoor = corridorSubDoor;
            corridorSubDoor.parentDoor = mainDoor;
            corridorSubDoor.exitDefinition = mainDoor.exitDefinition;
            corridorSubDoor.upstreamRoom = null;
            corridorSubDoor.downstreamRoom = null;

            var lockedDoor = DungeonDoorController.Create(true, 5.0f, 9.8f, 7.0f, 10.2f, RoomHandler.Bosco, RoomHandler.Fireplace);
            lockedDoor.isLocked = true;
            var bustedLockedDoor = DungeonDoorController.Create(true, 8.0f, 9.8f, 10.0f, 10.2f, RoomHandler.Bosco, RoomHandler.Fireplace);
            bustedLockedDoor.isLocked = true; bustedLockedDoor.lockIsBusted = true;
            var pressureDoor = DungeonDoorController.Create(true, 1.0f, 9.8f, 3.0f, 10.2f, RoomHandler.Bosco, RoomHandler.Fireplace);
            pressureDoor.subsidiaryBlocker = new DungeonDoorSubsidiaryBlocker { isSealed = true };
            var oneWayDoor = DungeonDoorController.Create(true, 11.0f, 9.8f, 13.0f, 10.2f, RoomHandler.Bosco, RoomHandler.Fireplace);
            oneWayDoor.OneWayDoor = true;
            var bossDoor = DungeonDoorController.Create(true, 20.0f, 9.8f, 22.0f, 10.2f, RoomHandler.Bosco, RoomHandler.Fireplace,
                DungeonDoorController.DungeonDoorMode.BOSS_DOOR_ONLY_UNSEALS);
            var recloseDoor = DungeonDoorController.Create(true, 23.0f, 9.8f, 25.0f, 10.2f, RoomHandler.Bosco, RoomHandler.Fireplace);
            recloseDoor.SetClosesAfterEveryOpen(true);

            RoomHandler.Bosco.connectedDoors.Add(mainDoor);
            RoomHandler.Bosco.connectedDoors.Add(lockedDoor);
            RoomHandler.Bosco.connectedDoors.Add(bustedLockedDoor);
            RoomHandler.Bosco.connectedDoors.Add(pressureDoor);
            RoomHandler.Bosco.connectedDoors.Add(oneWayDoor);
            RoomHandler.Bosco.connectedDoors.Add(bossDoor);
            RoomHandler.Bosco.connectedDoors.Add(recloseDoor);
            RoomHandler.Fireplace.connectedDoors.Add(mainDoor);

            var upstreamSealedDoor = DungeonDoorController.Create(false, 27.8f, 4.0f, 28.2f, 6.0f,
                RoomHandler.Bosco, RoomHandler.Fireplace);
            upstreamSealedDoor.exitDefinition = mainDoor.exitDefinition;
            upstreamSealedDoor.upstreamRoom = null;
            upstreamSealedDoor.downstreamRoom = null;
            var upstreamBossDoor = DungeonDoorController.Create(false, 29.8f, 4.0f, 30.2f, 6.0f,
                RoomHandler.Bosco, RoomHandler.Fireplace);
            upstreamBossDoor.exitDefinition = mainDoor.exitDefinition;
            upstreamBossDoor.upstreamRoom = null;
            upstreamBossDoor.downstreamRoom = null;
            RoomHandler.Bosco.connectedDoors.Add(upstreamSealedDoor);
            RoomHandler.Bosco.connectedDoors.Add(upstreamBossDoor);

            var missingWallColliderDoor = DungeonDoorController.Create(false, 31.8f, 4.0f, 32.2f, 6.0f,
                RoomHandler.Bosco, RoomHandler.Fireplace);
            missingWallColliderDoor.doorModules[0].rigidbody.enabled = false;
            RoomHandler.Bosco.connectedDoors.Add(missingWallColliderDoor);

            // Negative: barrel alone without remote player approaching -> door stays closed and blocks barrel
            Check(!mainDoor.IsOpen && mainDoor.BlocksSegment(13f, 5f, 16f, 5f),
                "barrel alone cannot open closed ordinary door");

            // Setup remote slot 1 in Bosco
            var peer1 = new Peer { hasPos = true, floor = 1, lastPacketTime = 10f, netPos = new Vector3(6f, 9.5f, 0f), resolvedRoom = RoomHandler.Bosco };
            host.remotePlayers[1] = peer1;
            host.playerVitals[1] = new PlayerVitals { flags = 0, health = 6f, armor = 0f };
            var body1 = new SpeculativeRigidbody();
            body1.UnitCenter = new Vector2(6f, 9.5f);
            host.remoteTargetBodies[1] = body1;

            // Remote player walks right up against locked / busted / pressure / one-way / boss / reclose doors -> NONE open!
            host.TickRemoteNormalDoors();
            Check(!lockedDoor.IsOpen && lockedDoor.BlocksSegment(6f, 9f, 6f, 11f), "locked door stays closed on host");

            body1.UnitCenter = new Vector2(6f, 10.5f); host.TickRemoteNormalDoors();
            Check(!lockedDoor.IsOpen && lockedDoor.BlocksSegment(6f, 9f, 6f, 11f),
                "locked door stays closed on the return approach");

            body1.UnitCenter = new Vector2(9f, 9.5f); host.TickRemoteNormalDoors();
            Check(!bustedLockedDoor.IsOpen, "busted-lock door stays closed on host");

            body1.UnitCenter = new Vector2(2f, 9.5f); host.TickRemoteNormalDoors();
            Check(!pressureDoor.IsOpen, "pressure-sealed door stays closed on host");

            body1.UnitCenter = new Vector2(12f, 9.5f); host.TickRemoteNormalDoors();
            Check(!oneWayDoor.IsOpen, "one-way door stays closed on host");

            body1.UnitCenter = new Vector2(21f, 9.5f); host.TickRemoteNormalDoors();
            Check(bossDoor.OpenCalls == 0, "boss door never force-opened by ordinary door handler");

            body1.UnitCenter = new Vector2(24f, 9.5f); host.TickRemoteNormalDoors();
            Check(!recloseDoor.IsOpen, "doorClosesAfterEveryOpen stays untouched");

            // Negative: downed remote player standing next to ordinary mainDoor must NOT open it
            host.downedSlots.Add(1);
            body1.UnitCenter = new Vector2(14.5f, 5.0f);
            host.TickRemoteNormalDoors();
            Check(!mainDoor.IsOpen, "downed remote player cannot open ordinary door");
            host.downedSlots.Remove(1);

            // Negative: BossAssemblyHolding on Fireplace blocks opening door into Fireplace
            host.bossHeldRooms.Add(RoomHandler.Fireplace);
            host.TickRemoteNormalDoors();
            Check(!mainDoor.IsOpen, "BossAssemblyHolding blocks opening connected door");
            host.bossHeldRooms.Remove(RoomHandler.Fireplace);

            // Negative: native subsidiary-door shape gets room state from exitDefinition,
            // including an upstream sealed room and BossAssemblyHolding.
            RoomHandler.Bosco.IsSealed = true;
            body1.UnitCenter = new Vector2(28f, 5.0f);
            host.TickRemoteNormalDoors();
            Check(!upstreamSealedDoor.IsOpen, "upstream sealed room blocks subsidiary-shaped door");
            RoomHandler.Bosco.IsSealed = false;
            host.bossHeldRooms.Add(RoomHandler.Bosco);
            body1.UnitCenter = new Vector2(30f, 5.0f);
            host.TickRemoteNormalDoors();
            Check(!upstreamBossDoor.IsOpen, "upstream BossAssemblyHolding blocks subsidiary-shaped door");
            host.bossHeldRooms.Remove(RoomHandler.Bosco);

            // Negative: no blocking module means no synthetic door opening through a wall.
            body1.UnitCenter = new Vector2(32f, 5.0f);
            host.TickRemoteNormalDoors();
            Check(!missingWallColliderDoor.IsOpen, "missing wall collider does not open a door");

            // Negative: a secret-room exit is a hidden door and must remain closed.
            var hiddenUpstream = new RoomHandler("Hidden_Upstream");
            var hiddenRoom = new RoomHandler("Hidden_Room");
            hiddenRoom.IsSecretRoom = true;
            var hiddenDoor = DungeonDoorController.Create(false, 33.8f, 4.0f, 34.2f, 6.0f,
                hiddenUpstream, hiddenRoom);
            hiddenDoor.upstreamRoom = null;
            hiddenDoor.downstreamRoom = null;
            hiddenUpstream.connectedDoors.Add(hiddenDoor);
            peer1.resolvedRoom = hiddenUpstream;
            body1.UnitCenter = new Vector2(34f, 5.0f);
            host.TickRemoteNormalDoors();
            Check(!hiddenDoor.IsOpen, "hidden secret-room door stays closed");
            peer1.resolvedRoom = RoomHandler.Bosco;
            body1.UnitCenter = new Vector2(14.5f, 5.0f);
            host.ClearRemoteNormalDoorState();

            // Positive: Living remote player approaches ordinary mainDoor from West -> opens!
            host.TickRemoteNormalDoors();
            Check(mainDoor.IsOpen && mainDoor.OpenCalls == 1 && !mainDoor.LastFlipped
                && !mainDoor.BlocksSegment(13f, 5f, 16f, 5f),
                "living remote player opens ordinary EW door from west and clears collider");

            // Remote player continues through corridor subsidiary SINGLE_DOOR into Fireplace
            body1.UnitCenter = new Vector2(17.5f, 5.0f);
            peer1.resolvedRoom = RoomHandler.Fireplace;
            RoomHandler.Fireplace.IsSealed = true;
            host.TickRemoteNormalDoors();
            Check(!corridorSubDoor.IsOpen, "downstream sealed room blocks native subsidiary door");
            RoomHandler.Fireplace.IsSealed = false;
            host.bossHeldRooms.Add(RoomHandler.Fireplace);
            host.TickRemoteNormalDoors();
            Check(!corridorSubDoor.IsOpen, "downstream BossAssemblyHolding blocks native subsidiary door");
            host.bossHeldRooms.Remove(RoomHandler.Fireplace);
            host.TickRemoteNormalDoors();
            Check(corridorSubDoor.IsOpen && corridorSubDoor.OpenCalls == 1 && !corridorSubDoor.BlocksSegment(16f, 5f, 20f, 5f),
                "corridor subsidiary SINGLE_DOOR opens on host");

            // Combat seals Fireplace and doors -> host must NOT reopen while sealed!
            RoomHandler.Fireplace.IsSealed = true;
            mainDoor.SealForCombat();
            corridorSubDoor.SealForCombat();
            body1.UnitCenter = new Vector2(15.4f, 5.0f);
            host.TickRemoteNormalDoors();
            Check(!mainDoor.IsOpen && mainDoor.IsSealed && mainDoor.BlocksSegment(13f, 5f, 16f, 5f),
                "combat-sealed door cannot be reopened by remote player");

            // Combat clears and unseals -> m_wasOpenWhenSealed was true so door reopens cleanly!
            RoomHandler.Fireplace.IsSealed = false;
            mainDoor.UnsealAfterCombat();
            corridorSubDoor.UnsealAfterCombat();
            Check(mainDoor.IsOpen && !mainDoor.BlocksSegment(13f, 5f, 16f, 5f)
                && corridorSubDoor.IsOpen && !corridorSubDoor.BlocksSegment(16f, 5f, 20f, 5f),
                "clearing room reopens doors that were opened before seal");

            // Return trip through another ordinary door (NS, from north -> flipped)
            var returnDoor = DungeonDoorController.Create(true, 19.0f, 1.0f, 21.0f, 1.5f, RoomHandler.Bosco, RoomHandler.Fireplace);
            RoomHandler.Fireplace.connectedDoors.Add(returnDoor);
            body1.UnitCenter = new Vector2(20.0f, 3.0f);
            host.TickRemoteNormalDoors();
            Check(!returnDoor.IsOpen, "remote player >1.5 units away does not prematurely open return door");
            body1.UnitCenter = new Vector2(20.0f, 0.2f);
            host.TickRemoteNormalDoors();
            Check(returnDoor.IsOpen && returnDoor.LastFlipped, "fast return crossing from north opens NS door flipped");

            // ===== 3. Client kickable cross-room lifecycle: hierarchy detach, room deactivation, stop & re-kick =====
            GameManager.Instance.Dungeon = new Dungeon();
            RoomHandler.Bosco = new RoomHandler("Castle_Bosco");
            RoomHandler.Fireplace = new RoomHandler("Castle_Fireplace");
            RoomHandler.unassignedInteractableObjects.Clear();

            var client = new EtgMultiplayerPlugin { IsClient = true, hosting = false, sessionStarted = true };
            var spareBarrel = new KickableObject(101, 73391200, 12.0f, 5.0f, RoomHandler.Bosco, true);
            Transform wrapper = spareBarrel.transform.parent;
            RoomHandler.Bosco.members.Add(spareBarrel);
            KickableStartPostfix(spareBarrel);
            Check(wrapper.parent == RoomHandler.Bosco.hierarchyParent && spareBarrel.gameObject.activeInHierarchy,
                "spare water barrel starts under Bosco hierarchyParent");

            // Roll from Bosco across open doorway into Fireplace
            client.FeedClient(73391200, 1, KickableWire.Rolling, 15.0f, 5.0f);
            Check(wrapper.parent == null && spareBarrel.transform.parent == wrapper,
                "first authoritative rolling movement detaches wrapper from Bosco hierarchyParent (native parity)");
            Check(RoomHandler.Bosco.removals == 1 && !RoomHandler.Bosco.IsRegistered(spareBarrel),
                "Bosco interactable deregistered once");

            // Stop inside Fireplace
            client.FeedClient(73391200, 2, 0, 20.0f, 5.0f);
            Check(RoomHandler.unassignedInteractableObjects.Count == 1
                && RoomHandler.unassignedInteractableObjects[0] == spareBarrel,
                "stopped barrel registered once in unassignedInteractableObjects");

            // Origin room Bosco deactivates when player moves away -> barrel MUST stay active!
            RoomHandler.Bosco.SetRoomActive(false);
            Check(spareBarrel.gameObject.activeInHierarchy,
                "spare water barrel stays activeInHierarchy after origin room deactivates");
            Check(FindKickable(73391200).id == 73391200 && FindKickable(73391200).item == spareBarrel,
                "stable barrel id preserved with no cloning or reset");

            // Stop and re-kick inside Fireplace (host accepts request, client replays Rolling -> Stop #2)
            var kickHost = new EtgMultiplayerPlugin { IsClient = false, hosting = true, sessionStarted = true };
            kickHost.kickerPos = new Vector2(19.6f, 5.0f);
            byte[] rekickReq = KickableWire.Build(Magic, ProtocolRevision, true,
                new KickableEvent { Id = 73391200, Slot = 1, Sequence = 9, X = 20.0f, Y = 5.0f });
            Check(kickHost.ApplyKickableRequest(rekickReq, 1) == EnvironmentAckApplied && kickHost.capturedCount == 1,
                "host accepts re-kick of stopped spare water barrel in fireplace room");
            client.FeedClient(73391200, 3, KickableWire.Rolling, 22.0f, 5.0f);
            Check(RoomHandler.unassignedInteractableObjects.Count == 0 && RoomHandler.Bosco.removals == 1,
                "re-kick rolling removes from global list without re-removing from Bosco");
            client.FeedClient(73391200, 4, 0, 24.0f, 5.0f);
            client.FeedClient(73391200, 5, 0, 24.0f, 5.0f);
            Check(RoomHandler.unassignedInteractableObjects.Count == 1
                && spareBarrel.transform.position.x == 24.0f
                && spareBarrel.gameObject.activeInHierarchy,
                "second stop registers once and preserves position/activity");

            // A second endpoint re-kicks its own barrel without changing the first endpoint's state.
            RoomHandler.Bosco.SetRoomActive(true);
            var secondBarrel = new KickableObject(103, 73391202, 11.0f, 5.0f, RoomHandler.Bosco, false);
            RoomHandler.Bosco.members.Add(secondBarrel);
            KickableStartPostfix(secondBarrel);
            client.FeedClient(73391202, 1, KickableWire.Rolling, 15.0f, 5.0f);
            client.FeedClient(73391202, 2, 0, 20.0f, 5.0f);
            Check(RoomHandler.unassignedInteractableObjects.Count == 2
                && RoomHandler.unassignedInteractableObjects.Contains(spareBarrel)
                && RoomHandler.unassignedInteractableObjects.Contains(secondBarrel),
                "independent endpoint stop keeps both water barrels registered");
            kickHost.kickerPos = new Vector2(19.6f, 5.0f);
            byte[] secondRekick = KickableWire.Build(Magic, ProtocolRevision, true,
                new KickableEvent { Id = 73391202, Slot = 1, Sequence = 10, X = 20.0f, Y = 5.0f });
            Check(kickHost.ApplyKickableRequest(secondRekick, 1) == EnvironmentAckApplied && kickHost.capturedCount == 2,
                "host accepts an independent endpoint re-kick");
            client.FeedClient(73391202, 3, KickableWire.Rolling, 22.0f, 5.0f);
            Check(RoomHandler.unassignedInteractableObjects.Count == 1
                && RoomHandler.unassignedInteractableObjects.Contains(spareBarrel)
                && !RoomHandler.unassignedInteractableObjects.Contains(secondBarrel),
                "second endpoint rolling removes only its own stopped barrel");
            client.FeedClient(73391202, 4, 0, 24.0f, 5.0f);
            Check(RoomHandler.unassignedInteractableObjects.Count == 2
                && spareBarrel.transform.position.x == 24.0f
                && secondBarrel.transform.position.x == 24.0f,
                "second endpoint stop restores only its own barrel without duplication");

            // ===== 4. Missed Rolling snapshot -> Direct Stopped cross-room replay =====
            RoomHandler.Bosco.SetRoomActive(true);
            var directBarrel = new KickableObject(102, 73391201, 10.0f, 5.0f, RoomHandler.Bosco, false);
            RoomHandler.Bosco.members.Add(directBarrel);
            KickableStartPostfix(directBarrel);
            // Suppose Bosco ALREADY went inactive on client before direct stopped snapshot arrives!
            RoomHandler.Bosco.SetRoomActive(false);
            Check(!directBarrel.gameObject.activeInHierarchy, "unmoved barrel deactivates with origin room before replay");

            // Client receives ONLY a stopped snapshot (Flags = 0) at Fireplace coordinates (no Rolling seen)
            client.FeedClient(73391201, 1, 0, 23.0f, 5.0f);
            Check(directBarrel.transform.parent == null && directBarrel.gameObject.activeInHierarchy,
                "missed-Rolling direct stopped replay detaches from inactive origin room and restores activeInHierarchy");
            Check(!RoomHandler.Bosco.IsRegistered(directBarrel) && RoomHandler.Bosco.removals == 3,
                "missed-Rolling direct stopped replay still deregisters origin room once");
            Check(RoomHandler.unassignedInteractableObjects.Contains(directBarrel)
                && RoomHandler.unassignedInteractableObjects.Count == 3,
                "missed-Rolling direct stopped replay registers once in global unassigned list");

            // Repeat stopped snapshot -> idempotent, zero extra removals, zero duplicate entries
            client.FeedClient(73391201, 2, 0, 23.0f, 5.0f);
            Check(RoomHandler.Bosco.removals == 3 && RoomHandler.unassignedInteractableObjects.Count == 3,
                "repeated stopped snapshot is strictly idempotent");

            // ===== 5. Native NoPits and TileMap collision negative controls =====
            GameManager.Instance.Dungeon = new Dungeon();
            var collisionProbe = new EtgMultiplayerPlugin { IsClient = true, hosting = false, sessionStarted = true };
            collisionProbe.specRigidbody.PrimaryPixelCollider = new PixelCollider
            {
                LowerLeft = new IntVector2(0, 0), LowerRight = new IntVector2(1, 0),
                UpperLeft = new IntVector2(0, 1), UpperRight = new IntVector2(1, 1)
            };
            GameManager.Instance.Dungeon.fallingPredicate = delegate(Vector2 point) { return point.x >= 1f; };
            bool validLocation = true;
            collisionProbe.NoPits(collisionProbe.specRigidbody, IntVector2.Zero, IntVector2.Right, ref validLocation);
            Check(!validLocation && collisionProbe.nativeStopCalls == 1,
                "native NoPits stops a barrel entering an unsupported pit");

            var platform = new SpeculativeRigidbody
            {
                PrimaryPixelCollider = new PixelCollider { MinX = 1, MaxX = 2, MinY = 0, MaxY = 1 }
            };
            GameManager.Instance.Dungeon.platforms.Add(platform);
            validLocation = true;
            collisionProbe.NoPits(collisionProbe.specRigidbody, IntVector2.Zero, IntVector2.Right, ref validLocation);
            Check(validLocation && collisionProbe.nativeStopCalls == 1,
                "native NoPits permits a supported platform crossing");
            GameManager.Instance.Dungeon.platforms.Clear();

            collisionProbe.specRigidbody.Velocity = new Vector2(1f, 0f);
            collisionProbe.OnCollision(new CollisionData
            {
                collisionType = CollisionData.CollisionType.TileMap,
                OtherRigidbody = new SpeculativeRigidbody(),
                Normal = new Vector2(-1f, 0f),
                Contact = new Vector2(1f, 0f)
            });
            Check(collisionProbe.nativeStopCalls == 2 && collisionProbe.specRigidbody.Velocity.sqrMagnitude == 0f,
                "native TileMap wall collision stops a forward roll");
            collisionProbe.specRigidbody.Velocity = new Vector2(1f, 0f);
            collisionProbe.OnCollision(new CollisionData
            {
                collisionType = CollisionData.CollisionType.TileMap,
                OtherRigidbody = new SpeculativeRigidbody(),
                Normal = new Vector2(1f, 0f),
                Contact = new Vector2(1f, 0f)
            });
            Check(collisionProbe.nativeStopCalls == 2,
                "native TileMap collision behind the roll does not fabricate a stop");

            // ===== 6. ClearRemoteNormalDoorState & warm zero-alloc check =====
            host.ClearRemoteNormalDoorState();
            for (int i = 0; i < 10000; i++)
                NormalDoorRemoteCrossingCore.ShouldOpenForRemoteMovement(
                    baseInput, true, 13.8f, 5.0f, 16.8f, 5.0f, 15.0f, 4.0f, 15.5f, 6.0f);
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++)
                NormalDoorRemoteCrossingCore.ShouldOpenForRemoteMovement(
                    baseInput, true, 13.8f, 5.0f, 16.8f, 5.0f, 15.0f, 4.0f, 15.5f, 6.0f);
            long warmAlloc = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
            Check(warmAlloc == 0, "warm normal door check must be zero-allocation, got " + warmAlloc);

            return "NORMAL_DOOR_KICKABLE_PASS checks=" + checks + " warmAllocBytes=" + warmAlloc;
        }
    }
}
'@

$combined = (@($harnessPrefix, $fields.Value) + $members + @($driverSuffix, $doorKickBody, $wireBody)) -join [Environment]::NewLine
Add-Type -TypeDefinition $combined -CompilerOptions '/langversion:5','/optimize+','/nowarn:0414,0649'
Write-Output ([EtgMultiplayer.EtgMultiplayerPlugin]::RunAll())
