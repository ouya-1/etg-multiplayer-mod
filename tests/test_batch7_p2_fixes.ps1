#requires -Version 7.0
param()
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$srcDir = Join-Path $root 'src'
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $name)
}

function Read-Member([string]$FileName, [string]$MemberName, [string]$ClassName = 'EtgMultiplayerPlugin') {
    $path = Join-Path $srcDir $FileName
    $text = [IO.File]::ReadAllText($path)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $typeDecl = $tree.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
         $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax]) -and
        $_.Identifier.ValueText -ceq $ClassName
    } | Select-Object -First 1
    if ($null -eq $typeDecl) { throw "$ClassName not found in $FileName" }
    $matches = @($typeDecl.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $MemberName }).Count -gt 0
        } else {
            $_.Identifier.ValueText -ceq $MemberName
        }
    })
    if ($matches.Count -ne 1) { throw "Expected 1 member '$MemberName' in $FileName::$ClassName, found $($matches.Count)" }
    return $matches[0].ToFullString()
}

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework = Split-Path -Parent $compiler
$tempDir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-batch7-tests-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempDir

function Invoke-CSharpCase([string]$CaseName, [string]$SourceCode, [string[]]$ExtraFiles = @()) {
    $csPath = Join-Path $tempDir ($CaseName + '.cs')
    $exePath = Join-Path $tempDir ($CaseName + '.exe')
    [IO.File]::WriteAllText($csPath, $SourceCode, [System.Text.UTF8Encoding]::new($false))
    $args = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
        "-out:$exePath", "-r:$framework\System.dll", "-r:$framework\System.Core.dll", $csPath) + $ExtraFiles
    $compileOut = @(& $compiler @args 2>&1)
    if ($LASTEXITCODE -ne 0) {
        throw "Compile failed for ${CaseName}:`n$($compileOut -join "`n")"
    }
    $runOut = @(& $exePath 2>&1)
    if ($LASTEXITCODE -ne 0) {
        throw "Run failed for ${CaseName}:`n$($runOut -join "`n")"
    }
    return ($runOut -join "`n")
}

try {
    # ------------------------------------------------------------------
    # CASE 1: BUG-035 (EtgMultiplayerCompanions.cs + EtgMultiplayerCompanionsWire.cs)
    # ------------------------------------------------------------------
    $case35Register = Read-Member 'EtgMultiplayerCompanions.cs' 'RegisterCompanionHover'
    $case35Prepare = Read-Member 'EtgMultiplayerCompanions.cs' 'PrepareCompanionDefinition'
    $case35Apply = Read-Member 'EtgMultiplayerCompanions.cs' 'ApplyCompanionRecord'
    $case35Proxy = Read-Member 'EtgMultiplayerCompanions.cs' 'CompanionProxy'
    $case35Local = Read-Member 'EtgMultiplayerCompanions.cs' 'LocalCompanion'
    $case35Owned = Read-Member 'EtgMultiplayerCompanions.cs' 'OwnedHover'
    $case35Code = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } public static Vector2 zero { get { return new Vector2(); } } }
    public class GameObject { }
    public static class Time { public static float unscaledTime = 10f; }
}
public class Gun { public int PickupObjectId; }
public class HoveringGunController { public Gun TargetGun; }
public class BraveDictionary<K, V> : Dictionary<K, V> { }

namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic = 0x4D475445; public const int MaxInnerPayload = 1164; }
    public static class NetworkClock { public struct Sample { public float time; public UnityEngine.Vector2 value; } public sealed class Clock { public void Reset() { } public void Record(float a, float b, float c, UnityEngine.Vector2 v) { } } }
    public class PickupWireMap
    {
        public int ToWirePickupId(int localId, bool isGun = false) { return localId; }
        public int FromWirePickupId(int wireId, bool isGun = false) { return wireId; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private const byte CompanionKindActor = 1, CompanionKindHover = CompanionsWire.KindHover;
        private const int CompanionIdentityCapacity = 64, CompanionPositionHistory = 8;
        private static readonly FieldInfo companionHoverTargetGunField = typeof(HoveringGunController).GetField("TargetGun");
        private PickupWireMap pickupWireMap = new PickupWireMap();
        private readonly Dictionary<HoveringGunController, OwnedHover> companionHovers = new Dictionary<HoveringGunController, OwnedHover>();
        private readonly Dictionary<int, Dictionary<uint, CompanionProxy>> companionProxies = new Dictionary<int, Dictionary<uint, CompanionProxy>>();
        private readonly Dictionary<int, object> babyDragunViews = new Dictionary<int, object>();
        private sealed class BabyDragunState { public int ownerSlot; public uint companionKey; }
        private BabyDragunState babyDragunHost, babyDragunView;
        private int companionHoverRegistered, companionStateRejected;
        private static bool IsCompanionOrbital(byte kind) { return kind == 2 || kind == 3; }
        private static string ReadAscii(byte[] d, int o, int l) { return ""; }
        private void DestroyCompanionProxy(Dictionary<uint, CompanionProxy> map, uint key, CompanionProxy p, string reason) { }
        private sealed class HoverRecord { public int gunId; }
        private HoverRecord appliedHover;
        private void ApplyCompanionHoverRecord(CompanionProxy proxy, byte flags, int gunId, int spriteId, float aim, float relX, float relY, byte creatorIndex, byte creatorKind)
        {
            appliedHover = new HoverRecord { gunId = gunId };
            proxy.hoverGunId = gunId;
        }
$case35Owned
$case35Local
$case35Proxy
$case35Register
$case35Prepare
$case35Apply

        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            HoveringGunController magicLampHover = new HoveringGunController { TargetGun = new Gun { PickupObjectId = 0 } };
            p.RegisterCompanionHover(magicLampHover, 0, 1);
            if (p.companionHoverRegistered != 1 || p.companionHovers[magicLampHover].targetGunId != 0)
                throw new Exception("Magic Lamp gunId=0 was rejected by RegisterCompanionHover");

            HoveringGunController missingHover = new HoveringGunController { TargetGun = null };
            p.RegisterCompanionHover(missingHover, 0, 2);
            if (p.companionHoverRegistered != 1)
                throw new Exception("null TargetGun should remain rejected with sentinel -1");

            LocalCompanion entry = new LocalCompanion { kind = CompanionKindHover, hoverTargetGunId = 0 };
            p.PrepareCompanionDefinition(entry);
            if (entry.definitionUnresolved)
                throw new Exception("Magic Lamp gunId=0 marked definitionUnresolved");

            byte[] def = new byte[CompanionsWire.HoverPoseLength];
            CompanionsWire.WriteHoverPose(def, 0, 5, 45f, 1f, -1f, 2, 0);
            p.ApplyCompanionRecord(1, 77u, CompanionKindHover, CompanionsWire.FlagDefinition | CompanionsWire.FlagVisible, 0f, 0f, 0, 0, 0, def, 0, def.Length);
            if (p.appliedHover == null || p.appliedHover.gunId != 0)
                throw new Exception("ApplyCompanionRecord did not accept wire gunId=0");

            CompanionsWire.WriteHoverPose(def, ushort.MaxValue, 5, 45f, 1f, -1f, 2, 0);
            p.appliedHover = null;
            p.ApplyCompanionRecord(1, 78u, CompanionKindHover, CompanionsWire.FlagDefinition | CompanionsWire.FlagVisible, 0f, 0f, 0, 0, 0, def, 0, def.Length);
            if (p.appliedHover != null)
                throw new Exception("0xFFFF invalid sentinel was accepted");

            Console.WriteLine("BUG-035 PASS checks=5");
            return 0;
        }
    }
}
"@
    # Test wire + product logic directly in clean file
    $streamFile = Join-Path $srcDir 'EtgMultiplayerReliableStream.cs'
    $protoFile = Join-Path $srcDir 'EtgMultiplayerProtocol.cs'
    $sliceFile = Join-Path $srcDir 'EtgMultiplayerPacketSlice.cs'
    $wireCompat = Join-Path $srcDir 'EtgMultiplayerCompanionsWire.cs'
    $case35Test = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public class Object { }
    public class Component : Object { }
    public class Transform : Component { }
    public class MonoBehaviour : Component { }
    public class GameObject : Object { }
    public class Renderer : Object { }
    public static class Time { public static float unscaledTime = 10f; }
}
public class tk2dBaseSprite { }
public class tk2dSpriteAnimationClip { }
public class tk2dSpriteAnimator { }
public class Gun { public int PickupObjectId; }
public class HoveringGunController { public Gun TargetGun; }
public static class BraveTime { public static float ScaledTimeSinceStartup = 1f; }

namespace EtgMultiplayer
{
    public struct PlayoutFrame { public float x, y; }
    public sealed class PlayoutClock { public float Observe(uint t, float n) { return n; } public void Reset() { } }
    public sealed class PlayoutHistory { public void Add(float t, uint s, PlayoutFrame f) { } public void Clear() { } }
    public static class ProjectileWire
    {
        public static void WriteInt32(byte[] b, int o, int v) { Buffer.BlockCopy(BitConverter.GetBytes(v), 0, b, o, 4); }
        public static void WriteUInt32(byte[] b, int o, uint v) { Buffer.BlockCopy(BitConverter.GetBytes(v), 0, b, o, 4); }
        public static void WriteUInt16(byte[] b, int o, ushort v) { Buffer.BlockCopy(BitConverter.GetBytes(v), 0, b, o, 2); }
        public static void WriteSingle(byte[] b, int o, float v) { Buffer.BlockCopy(BitConverter.GetBytes(v), 0, b, o, 4); }
    }
    public sealed class PickupWireMap
    {
        public int ToWirePickupId(int localId, bool isGun = false) { return localId; }
        public int FromWirePickupId(int wireId, bool isGun = false) { return wireId; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private const byte CompanionKindActor = 1, CompanionKindHover = CompanionsWire.KindHover;
        private const int CompanionIdentityCapacity = 64, CompanionPositionHistory = 8;
        private static readonly FieldInfo companionHoverTargetGunField = typeof(HoveringGunController).GetField("TargetGun");
        private PickupWireMap pickupWireMap = new PickupWireMap();
        private readonly Dictionary<HoveringGunController, OwnedHover> companionHovers = new Dictionary<HoveringGunController, OwnedHover>();
        private readonly Dictionary<int, Dictionary<uint, CompanionProxy>> companionProxies = new Dictionary<int, Dictionary<uint, CompanionProxy>>();
        private sealed class BabyDragunState { public int ownerSlot; public uint companionKey; }
        private BabyDragunState babyDragunHost, babyDragunView;
        private int companionHoverRegistered, companionStateRejected, companionDefinitionPending;
        private static bool IsCompanionOrbital(byte kind) { return kind == 2 || kind == 3; }
        private static string ReadAscii(byte[] d, int o, int l) { return ""; }
        private static bool TryCompanionOrbitalVariantBytes(string v, out int b) { b = 0; return true; }
        private bool TryCompanionAnchor(int s, out UnityEngine.Vector2 a) { a = new UnityEngine.Vector2(); return true; }
        private bool TryResolveCompanionPrefab(byte k, string g, int id, string v, out UnityEngine.GameObject go) { go = null; return false; }
        private void BuildCompanionProxy(CompanionProxy p, UnityEngine.GameObject go) { }
        private void SetCompanionProxyVisible(CompanionProxy p, bool v) { p.visible = v; }
        private static int CompanionFrameDrift(tk2dSpriteAnimationClip c, int f1, int f2) { return 0; }
        private void DestroyCompanionProxy(Dictionary<uint, CompanionProxy> map, uint key, CompanionProxy p, string reason) { }
        private sealed class HoverRecord { public int gunId; }
        private HoverRecord appliedHover;
        private void ApplyCompanionHoverRecord(CompanionProxy proxy, byte flags, int gunId, int spriteId, float aim, float relX, float relY, byte creatorIndex, byte creatorKind)
        {
            appliedHover = new HoverRecord { gunId = gunId };
            proxy.hoverGunId = gunId;
        }
$case35Owned
$case35Local
$case35Proxy
$case35Register
$case35Prepare
$case35Apply

        public static int Main()
        {
            try
            {
                EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
                HoveringGunController magicLampHover = new HoveringGunController { TargetGun = new Gun { PickupObjectId = 0 } };
                p.RegisterCompanionHover(magicLampHover, 0, 1);
                if (p.companionHoverRegistered != 1 || p.companionHovers[magicLampHover].targetGunId != 0)
                    throw new Exception("Magic Lamp gunId=0 was rejected by RegisterCompanionHover");

                HoveringGunController missingHover = new HoveringGunController { TargetGun = null };
                p.RegisterCompanionHover(missingHover, 0, 2);
                if (p.companionHoverRegistered != 1)
                    throw new Exception("null TargetGun should remain rejected");

                LocalCompanion entry = new LocalCompanion { kind = CompanionKindHover, hoverTargetGunId = 0 };
                p.PrepareCompanionDefinition(entry);
                if (entry.definitionUnresolved)
                    throw new Exception("Magic Lamp gunId=0 marked definitionUnresolved");

                byte[] def = new byte[CompanionsWire.HoverPoseLength];
                byte[] pkt = new byte[CompanionsWire.RecordHeaderSize + CompanionsWire.HoverPoseLength];
                CompanionsWire.WriteHoverPose(def, 0, 5, 45f, 1f, -1f, 2, 0);
                Array.Copy(def, 0, pkt, CompanionsWire.RecordHeaderSize, def.Length);
                p.ApplyCompanionRecord(1, 77u, CompanionsWire.FlagDefinition | CompanionsWire.FlagVisible, CompanionKindHover, 0, 0, 0, pkt, CompanionsWire.RecordHeaderSize, CompanionsWire.HoverPoseLength);
                if (p.appliedHover == null || p.appliedHover.gunId != 0)
                    throw new Exception("ApplyCompanionRecord did not accept wire gunId=0");

                CompanionsWire.WriteHoverPose(def, ushort.MaxValue, 5, 45f, 1f, -1f, 2, 0);
                Array.Copy(def, 0, pkt, CompanionsWire.RecordHeaderSize, def.Length);
                p.appliedHover = null;
                p.ApplyCompanionRecord(1, 78u, CompanionsWire.FlagDefinition | CompanionsWire.FlagVisible, CompanionKindHover, 0, 0, 0, pkt, CompanionsWire.RecordHeaderSize, CompanionsWire.HoverPoseLength);
                if (p.appliedHover != null)
                    throw new Exception("0xFFFF invalid sentinel was accepted");

                Console.WriteLine("BUG-035 PASS checks=5");
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL " + ex.Message);
                return 1;
            }
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case35' $case35Test @($wireCompat, $streamFile, $protoFile, $sliceFile))

    # ------------------------------------------------------------------
    # CASE 2: BUG-039 (EtgMultiplayerGripMasterBanish.cs)
    # ------------------------------------------------------------------
    $case39Handle = Read-Member 'EtgMultiplayerGripMasterBanish.cs' 'HandleGripMasterBanish'
    $case39Remote = Read-Member 'EtgMultiplayerGripMasterBanish.cs' 'RemoteGripMasterBanish'
    $case39Owned = Read-Member 'EtgMultiplayerGripMasterBanish.cs' 'OwnedGripMasterBanish'
    $case39Code = @"
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } public static Vector2 zero { get { return new Vector2(); } } public static float Distance(Vector2 a, Vector2 b) { float dx = a.x - b.x, dy = a.y - b.y; return (float)Math.Sqrt(dx * dx + dy * dy); } }
    public struct Vector3 { public float x, y, z; }
    public static class Time { public static float unscaledTime = 5f; }
}
public class tk2dSpriteAnimator { }
public class AIActor { public T GetComponent<T>() where T : class { return null; } }
public class BraveUtility { public static T RandomElement<T>(List<T> list) { return list[0]; } }
public class GripMasterController { public int Grip_OverrideRoomsToSendBackward; }
public class GripMasterBehavior
{
    public int RoomsToSendBackward = 1;
    public IEnumerator ForceAnimateCR(object o) { yield break; }
}
public struct IntVector2 { public int x, y; }
public class CellArea { public IntVector2 basePosition; public bool IsProceduralRoom; public object proceduralCells; }
public class RoomHandler
{
    public CellArea area = new CellArea();
    public List<RoomHandler> connectedRooms = new List<RoomHandler>();
    public bool hasEverBeenVisited;
    public int distanceFromEntrance;
}
public class DungeonData { public RoomHandler Entrance = new RoomHandler(); public List<RoomHandler> rooms = new List<RoomHandler>(); }
public class Dungeon { public DungeonData data = new DungeonData(); }
public enum ColliderType { Ground }
public class SpeculativeRigidbody
{
    public UnityEngine.Vector2 Velocity;
    public UnityEngine.Vector2 GetUnitCenter(ColliderType t) { return new UnityEngine.Vector2(); }
}
public class KnockbackDoer { public void TriggerTemporaryKnockbackInvulnerability(float s) { } }
public enum PlayerInputState { AllInput, NoInput }
public class PlayerController
{
    public enum EscapeSealedRoomStyle { GRIP_MASTER }
    public RoomHandler CurrentRoom;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public KnockbackDoer knockbackDoer = new KnockbackDoer();
    public PlayerInputState CurrentInputState = PlayerInputState.AllInput;
    public bool CanBeGrabbed = true;
    public RoomHandler GetPreviousRoom(RoomHandler r) { return null; }
    public void RespawnInPreviousRoom(bool a, EscapeSealedRoomStyle s, bool b, RoomHandler d) { }
}
public class CameraController { public bool ManualControl; public UnityEngine.Vector3 OverridePosition; }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
    public Dungeon Dungeon = new Dungeon();
    public CameraController MainCameraController = new CameraController();
}
public class GameStatsManager { public static GameStatsManager Instance = new GameStatsManager(); public void RegisterStatChange(TrackedStats s, float v) { } }
public enum TrackedStats { TIMES_HIT_WITH_THE_GRIPPY }

namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; }
    public sealed class Peer { public PeerHandle handle; public int assignedSlot = 1; }
    public enum GripMasterBanishKind : byte { Offer, Rejected, Accepted, Commit, Applied, Closed, Cancel }
    public sealed class GripMasterBanishEvent
    {
        public GripMasterBanishKind Kind;
        public byte Slot;
        public uint Attempt;
        public int Enemy;
        public int Origin, Destination;
        public float HitX, HitY;
        public GripMasterBanishEvent(GripMasterBanishKind k, byte s, uint a, int e, int o, int d, float x, float y)
        { Kind = k; Slot = s; Attempt = a; Enemy = e; Origin = o; Destination = d; HitX = x; HitY = y; }
        public GripMasterBanishEvent WithKind(GripMasterBanishKind k) { return new GripMasterBanishEvent(k, Slot, Attempt, Enemy, Origin, Destination, HitX, HitY); }
    }
    public static class GripMasterBanishWire
    {
        public static bool TryRead(byte[] d, byte rev, out GripMasterBanishEvent ev) { ev = null; return true; }
        public static byte[] Build(byte rev, GripMasterBanishEvent ev) { return new byte[] { (byte)ev.Kind }; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        private static readonly FieldInfo GripMasterSentBack = null;
        private static readonly MethodInfo GripMasterForceAnimation = typeof(GripMasterBehavior).GetMethod("ForceAnimateCR");
        private static readonly MethodInfo GripMasterPreviousRoom = typeof(PlayerController).GetMethod("GetPreviousRoom");
        private bool sessionStarted = true, IsClient, hosting;
        private byte mySlot = 1;
        private PeerHandle manualPeer;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<uint, RemoteGripMasterBanish> remoteGripMasterBanishes = new Dictionary<uint, RemoteGripMasterBanish>();
        private readonly Dictionary<byte, GripMasterBanishEvent> closedGripMasterBanishes = new Dictionary<byte, GripMasterBanishEvent>();
        private readonly Dictionary<RoomHandler, bool> gripMasterRoomResets = new Dictionary<RoomHandler, bool>();
        private OwnedGripMasterBanish ownedGripMasterBanish;
        public readonly List<byte[]> sent = new List<byte[]>();
        private int NetworkRoomKey(IntVector2 p) { return p.x * 1000 + p.y + 1; }
        private RoomHandler NetworkRoomByKey(int k) { return null; }
        private void SendWorldPacket(byte[] d, PeerHandle peer) { sent.Add(d); }
        private void ReleaseOwnedGripMasterBanish(OwnedGripMasterBanish o) { if (o != null && o.Player != null) o.Player.CurrentInputState = o.Input; }
        private void ReleaseGripMasterBanish(RemoteGripMasterBanish r) { }
$case39Remote
$case39Owned
        // Patch HandleGripMasterBanishPacket without GripMasterBanishWire.TryRead overriding test input
        public void InjectPacket(GripMasterBanishEvent msg, int senderSlot)
        {
            HandleGripMasterBanishParsed(msg, senderSlot);
        }
        private void HandleGripMasterBanishParsed(GripMasterBanishEvent message, int senderSlot)
        {
            // Wrap original body excluding TryRead header
            throw new NotImplementedException();
        }
"@
    # Inject actual HandleGripMasterBanishPacket directly and test via GripMasterBanishWire stub!
    $case39Actual = @"
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } public static Vector2 zero { get { return new Vector2(); } } public static float Distance(Vector2 a, Vector2 b) { float dx = a.x - b.x, dy = a.y - b.y; return (float)Math.Sqrt(dx * dx + dy * dy); } }
    public struct Vector3 { public float x, y, z; }
    public static class Time { public static float unscaledTime = 5f; }
}
public class tk2dSpriteAnimator { }
public class AIActor { public T GetComponent<T>() where T : class { return null; } }
public class BraveUtility { public static T RandomElement<T>(List<T> list) { return list[0]; } }
public class GripMasterController { public int Grip_OverrideRoomsToSendBackward; }
public class GripMasterBehavior
{
    public int RoomsToSendBackward = 1;
    public IEnumerator ForceAnimateCR(object o) { yield break; }
}
public struct IntVector2 { public int x, y; }
public class CellArea { public IntVector2 basePosition; public bool IsProceduralRoom; public object proceduralCells; }
public class RoomHandler
{
    public CellArea area = new CellArea();
    public List<RoomHandler> connectedRooms = new List<RoomHandler>();
    public bool hasEverBeenVisited;
    public int distanceFromEntrance;
}
public class DungeonData { public RoomHandler Entrance = new RoomHandler(); public List<RoomHandler> rooms = new List<RoomHandler>(); }
public class Dungeon { public DungeonData data = new DungeonData(); }
public enum ColliderType { Ground }
public class SpeculativeRigidbody
{
    public UnityEngine.Vector2 Velocity;
    public UnityEngine.Vector2 GetUnitCenter(ColliderType t) { return new UnityEngine.Vector2(); }
}
public class KnockbackDoer { public void TriggerTemporaryKnockbackInvulnerability(float s) { } }
public enum PlayerInputState { AllInput, NoInput }
public class PlayerController
{
    public enum EscapeSealedRoomStyle { GRIP_MASTER }
    public RoomHandler CurrentRoom;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public KnockbackDoer knockbackDoer = new KnockbackDoer();
    public PlayerInputState CurrentInputState = PlayerInputState.AllInput;
    public bool CanBeGrabbed = true;
    public RoomHandler GetPreviousRoom(RoomHandler r) { return null; }
    public void RespawnInPreviousRoom(bool a, EscapeSealedRoomStyle s, bool b, RoomHandler d) { }
}
public class CameraController { public bool ManualControl; public UnityEngine.Vector3 OverridePosition; }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
    public Dungeon Dungeon = new Dungeon();
    public CameraController MainCameraController = new CameraController();
}
public class GameStatsManager { public static GameStatsManager Instance = new GameStatsManager(); public void RegisterStatChange(TrackedStats s, float v) { } }
public enum TrackedStats { TIMES_HIT_WITH_THE_GRIPPY }

namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; }
    public sealed class Peer { public PeerHandle handle; public int assignedSlot = 1; }
    public enum GripMasterBanishKind : byte { Offer, Rejected, Accepted, Commit, Applied, Closed, Cancel }
    public sealed class GripMasterBanishEvent
    {
        public GripMasterBanishKind Kind;
        public byte Slot;
        public uint Attempt;
        public int Enemy;
        public int Origin, Destination;
        public float HitX, HitY;
        public GripMasterBanishEvent(GripMasterBanishKind k, byte s, uint a, int e, int o, int d, float x, float y)
        { Kind = k; Slot = s; Attempt = a; Enemy = e; Origin = o; Destination = d; HitX = x; HitY = y; }
        public GripMasterBanishEvent WithKind(GripMasterBanishKind k) { return new GripMasterBanishEvent(k, Slot, Attempt, Enemy, Origin, Destination, HitX, HitY); }
    }
    public static class GripMasterBanishWire
    {
        public static GripMasterBanishEvent NextRead;
        public static bool TryRead(byte[] d, byte rev, out GripMasterBanishEvent ev) { ev = NextRead; return ev != null; }
        public static byte[] Build(byte rev, GripMasterBanishEvent ev) { return new byte[] { (byte)ev.Kind }; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        private static readonly FieldInfo GripMasterSentBack = typeof(GripMasterController).GetField("Grip_OverrideRoomsToSendBackward");
        private static readonly MethodInfo GripMasterForceAnimation = typeof(GripMasterBehavior).GetMethod("ForceAnimateCR");
        private static readonly MethodInfo GripMasterPreviousRoom = typeof(PlayerController).GetMethod("GetPreviousRoom");
        private bool sessionStarted = true, IsClient, hosting;
        private byte mySlot = 1;
        private PeerHandle manualPeer;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<uint, RemoteGripMasterBanish> remoteGripMasterBanishes = new Dictionary<uint, RemoteGripMasterBanish>();
        private readonly Dictionary<byte, GripMasterBanishEvent> closedGripMasterBanishes = new Dictionary<byte, GripMasterBanishEvent>();
        private readonly Dictionary<RoomHandler, bool> gripMasterRoomResets = new Dictionary<RoomHandler, bool>();
        private OwnedGripMasterBanish ownedGripMasterBanish;
        public readonly List<byte[]> sent = new List<byte[]>();
        private int NetworkRoomKey(IntVector2 p) { return p.x * 1000 + p.y + 1; }
        private RoomHandler NetworkRoomByKey(int k) { return null; }
        private void SendWorldPacket(byte[] d, PeerHandle peer) { sent.Add(d); }
        private void ReleaseOwnedGripMasterBanish(OwnedGripMasterBanish o) { if (o != null && o.Player != null) o.Player.CurrentInputState = o.Input; }
        private void ReleaseGripMasterBanish(RemoteGripMasterBanish r) { }
$case39Remote
$case39Owned
$case39Handle

        public static int Main()
        {
            // 1. Client Offer when player is in corridor (CurrentRoom == null) -> Rejected without NRE
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentRoom = null };
            client.HandleGripMasterBanish(new GripMasterBanishEvent(GripMasterBanishKind.Offer, 1, 9u, 10, 1, 0, 0f, 0f), 0);
            if (client.sent.Count != 1 || client.sent[0][0] != (byte)GripMasterBanishKind.Rejected)
                throw new Exception("expected Rejected when CurrentRoom == null");

            // 2. Host Accepted when destination == null -> releases pending & sends Cancel
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true, IsClient = false };
            GameManager.Instance.PrimaryPlayer = new PlayerController();
            RoomHandler deadOrigin = new RoomHandler { distanceFromEntrance = 0 };
            host.remoteGripMasterBanishes[12u] = new RemoteGripMasterBanish
            {
                Message = new GripMasterBanishEvent(GripMasterBanishKind.Offer, 1, 12u, 20, 1, 0, 0f, 0f),
                Behavior = new GripMasterBehavior(),
                Origin = deadOrigin,
                Peer = new PeerHandle { id = 2 }
            };
            host.HandleGripMasterBanish(new GripMasterBanishEvent(GripMasterBanishKind.Accepted, 1, 12u, 20, 1, 0, 0f, 0f), 1);
            if (host.remoteGripMasterBanishes.ContainsKey(12u) || host.sent.Count != 1 || host.sent[0][0] != (byte)GripMasterBanishKind.Cancel)
                throw new Exception("expected Cancel when destination == null");

            Console.WriteLine("BUG-039 PASS checks=2");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case39' $case39Actual)

    # ------------------------------------------------------------------
    # CASE 3: BUG-041 (EtgMultiplayerJammed.cs)
    # ------------------------------------------------------------------
    $case41Method = Read-Member 'EtgMultiplayerJammed.cs' 'HandleJammedState'
    $case41Clear = Read-Member 'EtgMultiplayerJammed.cs' 'ClearJammedMirrors'
    $case41Code = @"
using System;
using System.Collections.Generic;
namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic = 0x4D475445; }
    public partial class EtgMultiplayerPlugin
    {
        private const byte JammedStateHeader = 16, JammedStatePerChunk = 16, JammedStateMaxChunks = 8, JammedStateRecordSize = 4;
        private const byte ProtocolRevision = 255;
        private bool IsClient = true, sessionStarted = true, jammedStaleEpochValid;
        private byte jammedAdoptedEpoch = 1, jammedStaleEpoch;
        private int jammedEpochDrops, jammedStateReceived, jammedSnapshotChunks, jammedSnapshotSeen, jammedLogged;
        private uint jammedSnapshotRevision = 100;
        private readonly Dictionary<int, object> jammedMirrors = new Dictionary<int, object>();
        private readonly List<int> jammedSnapshotIds = new List<int>();
        private readonly HashSet<int> jammedSnapshotSet = new HashSet<int>();
        private void LogBoth(string m) { }
        public int appliedCount;
        private void ApplyJammedSnapshotSet() { appliedCount++; }
$case41Clear
$case41Method

        private static byte[] MakePacket(uint revision, int id, byte epoch)
        {
            byte[] p = new byte[JammedStateHeader + JammedStateRecordSize];
            p[4] = 0x55; p[5] = epoch; p[6] = 1; p[7] = ProtocolRevision;
            Buffer.BlockCopy(BitConverter.GetBytes(revision), 0, p, 8, 4);
            p[12] = 0; p[13] = 1;
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)id), 0, p, JammedStateHeader, 2);
            return p;
        }

        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.jammedSnapshotIds.Add(99);
            p.jammedSnapshotSet.Add(99);
            p.jammedSnapshotChunks = 2;
            p.jammedSnapshotSeen = 1;
            // Old out-of-order revision 99 on same epoch 1 must be ignored without clearing in-progress chunk assembly
            p.HandleJammedState(MakePacket(99, 5, 1));
            if (p.jammedSnapshotRevision != 100 || !p.jammedSnapshotSet.Contains(99) || p.appliedCount != 0)
                throw new Exception("older revision cleared in-progress snapshot assembly");

            // Newer revision 101 on epoch 1 must replace and apply
            p.HandleJammedState(MakePacket(101, 7, 1));
            if (p.jammedSnapshotRevision != 101 || p.appliedCount != 1)
                throw new Exception("newer revision was not accepted");

            // Cross-epoch (epoch=2, rev=1) clears mirrors + jammedSnapshotRevision=0 so rev=1 is accepted & applied
            p.HandleJammedState(MakePacket(1, 8, 2));
            if (p.jammedSnapshotRevision != 1 || p.appliedCount != 2)
                throw new Exception("cross-epoch rev=1 was dropped due to stale jammedSnapshotRevision");

            Console.WriteLine("BUG-041 PASS checks=3");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case41' $case41Code)

    # ------------------------------------------------------------------
    # CASE 4: BUG-043 (EtgMultiplayerRatBossRooms.cs)
    # ------------------------------------------------------------------
    $case43Host = Read-Member 'EtgMultiplayerRatBossRooms.cs' 'HostRatMouseTrapAwakePostfix'
    $case43Handle = Read-Member 'EtgMultiplayerRatBossRooms.cs' 'HandleRatBossRoomPacket'
    $case43Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3 { public float x, y, z; }
    public class GameObject { public string name = "RatTrapA"; public bool activeInHierarchy = true; }
    public class Transform { public Vector3 position; }
}
public struct IntVector2 { public int x, y; }
public class CellArea { public IntVector2 basePosition; }
public class RoomHandler { public CellArea area = new CellArea(); }
public static class RoomExt { public static RoomHandler GetAbsoluteRoom(this UnityEngine.Vector3 v) { return null; } }
public class Dungeon { public static bool IsGenerating; }
public class BasicTrapController
{
    public enum State { Ready, Triggered }
    public State m_state = State.Ready;
    public UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
    public UnityEngine.Transform transform = new UnityEngine.Transform();
}
public class ResourcefulRatController { public UnityEngine.GameObject[] MouseTraps = new[] { new UnityEngine.GameObject { name = "RatTrap" } }; }

namespace EtgMultiplayer
{
    public struct RatBossRoomFrame
    {
        public int RoomKey;
        public uint Sequence;
        public byte Operation, FlagsOrVariant;
        public float X, Y;
    }
    public static class RatBossRoomWire
    {
        public const byte OperationState = 1, OperationMouseTrap = 2;
        public const int MaxMouseTrapVariant = 3;
        public static RatBossRoomFrame NextFrame;
        public static bool TryRead(byte[] p, uint m, byte rev, out RatBossRoomFrame f) { f = NextFrame; return true; }
        public static byte[] WriteMouseTrap(int rk, uint s, byte v, float x, float y, uint m, byte rev) { return new byte[] { (byte)s }; }
    }
    public sealed class FloorDesc { public string scene; }
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private const string ResourcefulRatScene = "ss_resourcefulrat";
        private const int MaxSyncedMouseTraps = 64;
        private const uint Magic = 1;
        private const byte ProtocolRevision = 255;
        private bool sessionStarted = true, IsClient, hosting = true, applicationQuitting;
        private FloorDesc currentFloorDescriptor = new FloorDesc { scene = ResourcefulRatScene };
        private ResourcefulRatController hostRatControllerCache = new ResourcefulRatController();
        private float hostRatControllerLookupAt;
        private uint ratBossRoomKey = 1, ratBossRoomSequence;
        private uint clientRatBossRoomReceivedSequence;
        private byte clientRatBossRoomFlags;
        private readonly List<RatBossRoomFrame> hostRatMouseTraps = new List<RatBossRoomFrame>();
        private readonly List<BasicTrapController> hostRatMouseTrapInstances = new List<BasicTrapController>();
        private readonly HashSet<uint> clientRatMouseTrapSequences = new HashSet<uint>();
        private readonly Queue<uint> clientRatMouseTrapOrder = new Queue<uint>();
        private struct PendingRatMouseTrap { public RatBossRoomFrame Frame; }
        private readonly List<PendingRatMouseTrap> clientPendingRatMouseTraps = new List<PendingRatMouseTrap>();
        private static ResourcefulRatController FindRatSceneController(ref ResourcefulRatController c, ref float t) { return c; }
        private static uint NetworkRoomKey(IntVector2 p) { return 1; }
        private bool EnvironmentSceneReady() { return false; }
        private bool TrySpawnClientRatMouseTrap(RatBossRoomFrame f) { return false; }
        public int broadcasts;
        private void BroadcastWorldPacket(byte[] p) { broadcasts++; }
$case43Host
$case43Handle

        public static int Main()
        {
            // 1. Host fills 64 traps, triggers 10, then spawns trap #65 -> pruned & broadcasted
            EtgMultiplayerPlugin host = Instance = new EtgMultiplayerPlugin();
            var traps = new List<BasicTrapController>();
            for (int i = 0; i < 64; i++)
            {
                var tr = new BasicTrapController();
                traps.Add(tr);
                HostRatMouseTrapAwakePostfix(tr);
            }
            if (host.hostRatMouseTraps.Count != 64 || host.broadcasts != 64)
                throw new Exception("expected 64 host mouse traps");
            for (int i = 0; i < 10; i++) traps[i].m_state = BasicTrapController.State.Triggered;
            HostRatMouseTrapAwakePostfix(new BasicTrapController());
            if (host.broadcasts != 65 || host.hostRatMouseTraps.Count != 55)
                throw new Exception("dead host traps were not pruned before 64 cap check");

            // 2. Client sliding window accepts sequences 1..70 while bounding set to 64
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true };
            for (uint s = 1; s <= 70; s++)
            {
                RatBossRoomWire.NextFrame = new RatBossRoomFrame { Operation = RatBossRoomWire.OperationMouseTrap, Sequence = s };
                client.HandleRatBossRoomPacket(new byte[1]);
            }
            if (client.clientPendingRatMouseTraps.Count != 70 || client.clientRatMouseTrapSequences.Count != 64)
                throw new Exception("client sliding window did not accept past 64 or bound set");
            // Duplicate recent seq=70 ignored; oldest seq=1 was evicted so bounded count stays 64
            RatBossRoomWire.NextFrame = new RatBossRoomFrame { Operation = RatBossRoomWire.OperationMouseTrap, Sequence = 70 };
            client.HandleRatBossRoomPacket(new byte[1]);
            if (client.clientPendingRatMouseTraps.Count != 70)
                throw new Exception("duplicate recent sequence 70 was not rejected");

            Console.WriteLine("BUG-043 PASS checks=3");
            return 0;
        }
    }
}
"@
    $case43Code = $case43Code.Replace('private uint ratBossRoomKey = 1, ratBossRoomSequence;', 'private int ratBossRoomKey = 1; private uint ratBossRoomSequence;').Replace('private static uint NetworkRoomKey', 'private static int NetworkRoomKey')
    Write-Output (Invoke-CSharpCase 'Case43' $case43Code)

    # ------------------------------------------------------------------
    # CASE 5: BUG-047 (EtgMultiplayerMidRunJoin.cs)
    # ------------------------------------------------------------------
    $case47Tick = Read-Member 'EtgMultiplayerMidRunJoin.cs' 'TickClientHotJoinAutoWarp'
    $case47Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine { public struct Vector2 { public float x, y; } }
public class RoomHandler
{
    public enum ActiveEnemyType { RoomClear }
    public bool IsSealed;
    public bool HasActiveEnemies(ActiveEnemyType t) { return false; }
}
public static class RoomExt { public static RoomHandler TargetHostRoom; public static RoomHandler GetAbsoluteRoom(this UnityEngine.Vector2 v) { return TargetHostRoom; } }
public class MainCamera { public PlayerController forcedTo; public void ForceToPlayerPosition(PlayerController p) { forcedTo = p; } }
public class PlayerController
{
    public RoomHandler CurrentRoom;
    public int warpCalls, forceChangeCalls;
    public void WarpToPoint(UnityEngine.Vector2 p, bool a, bool b) { warpCalls++; }
    public void ForceChangeRoom(RoomHandler r) { CurrentRoom = r; forceChangeCalls++; }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public MainCamera MainCameraController = new MainCamera();
    public bool IsLoadingLevel, IsFoyer;
}

namespace EtgMultiplayer
{
    public sealed class FloorDesc { public int generation = 2, lobbyMembers; }
    public sealed class Peer { public bool hasPos = true; public byte floor = 3; public UnityEngine.Vector2 netPos; }
    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient = true, sessionStarted = true, clientHotJoinWarpPending = true, localDowned, localMidRunGhostWaiting;
        private object clientLoadingFloor;
        private FloorDesc currentFloorDescriptor = new FloorDesc();
        private byte mySlot = 1, myFloor = 3, lastFollowedFloor = 3, clientHotJoinWarpFloor = 3;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private bool LocalVitalsReady() { return true; }
        private UnityEngine.Vector2 SafeHotJoinWarpPosition(UnityEngine.Vector2 p) { return p; }
        private void LogBoth(string m) { }
$case47Tick

        public static int Main()
        {
            RoomHandler spawnRoom = new RoomHandler();
            RoomHandler hostRoom = new RoomHandler();
            RoomExt.TargetHostRoom = hostRoom;
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.remotePlayers[0] = new Peer();
            PlayerController pc = new PlayerController { CurrentRoom = spawnRoom };
            GameManager.Instance.PrimaryPlayer = pc;
            p.TickClientHotJoinAutoWarp();
            if (pc.warpCalls != 1 || pc.forceChangeCalls != 1 || pc.CurrentRoom != hostRoom
                || GameManager.Instance.MainCameraController.forcedTo != pc)
                throw new Exception("hot join auto warp did not change room or snap camera");
            Console.WriteLine("BUG-047 PASS checks=4");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case47' $case47Code)

    # ------------------------------------------------------------------
    # CASE 6: BUG-048 (EtgMultiplayerSteamDirectory.cs)
    # ------------------------------------------------------------------
    $case48Val = Read-Member 'EtgMultiplayerSteamDirectory.cs' 'ValidateSteamRoomAuthority'
    $case48Code = @"
using System;
using System.Collections.Generic;
using System.Globalization;

public struct CSteamID
{
    public ulong m_SteamID;
    public CSteamID(ulong id) { m_SteamID = id; }
}
public enum EFriendRelationship { k_EFriendRelationshipNone, k_EFriendRelationshipFriend }
public static class SteamFriends
{
    public static EFriendRelationship GetFriendRelationship(CSteamID id) { return EFriendRelationship.k_EFriendRelationshipFriend; }
}
public static class SteamMatchmaking
{
    public static readonly Dictionary<string, string> Data = new Dictionary<string, string>();
    public static int NumMembers = 4; // 3 existing Steam members + joining client = 4 Steam (1 LAN slot not in Steam)
    public static int MemberCap = 4;
    public static CSteamID Owner = new CSteamID(100);
    public static string GetLobbyData(CSteamID l, string k) { string v; return Data.TryGetValue(k, out v) ? v : ""; }
    public static int GetNumLobbyMembers(CSteamID l) { return NumMembers; }
    public static int GetLobbyMemberLimit(CSteamID l) { return MemberCap; }
    public static CSteamID GetLobbyOwner(CSteamID l) { return Owner; }
}

namespace EtgMultiplayer
{
    public static class WireProtocol { public const int CompatibilityRevision = 392; }
    public static class SteamLobbySession { public const int MaxClients = 3, Capacity = 4; }
    public sealed class SteamLobbyMetadata
    {
        public const string Key = "etgm_meta";
        public string HostSteamId = "100", TransportCapability = "steam";
        public bool Joinable = true;
        public static bool TryParse(string s, out SteamLobbyMetadata m, out string err) { m = new SteamLobbyMetadata(); err = ""; return true; }
        public bool MatchesCapabilities(int rev, string fmt, string fp, string cap) { return true; }
    }
    public static class SteamTransportCapabilities { public static bool SupportsVisibility(string a, string b) { return true; } }
    public partial class EtgMultiplayerPlugin
    {
        private const string RecoveryFormat = "1", ActiveSteamTransportCapability = "steam", DiscoveryMod = "etgm";
        private string steamLastEnterDetail = "";
        private uint LocalContentFingerprint() { return 1; }
        private string OwnSteamId() { return "200"; }
        private bool IsActualSteamMember(CSteamID l, string id) { return id == "100" || id == "200"; }
$case48Val

        public static int Main()
        {
            SteamMatchmaking.Data[SteamLobbyMetadata.Key] = "ok";
            SteamMatchmaking.Data["etgm_visibility"] = "public";
            SteamMatchmaking.Data["etgm_phase"] = "in_run";
            SteamMatchmaking.Data[SteamRejoinRules.MetadataKey] = "100,101,102";
            SteamMatchmaking.Data[SteamRejoinRules.MidRunJoinMetadataKey] = "1";
            SteamMatchmaking.Data["etgm_mod"] = "etgm";
            SteamMatchmaking.Data["etgm_discovery"] = "1";
            // Host has 3 Steam + 1 LAN = 4 advertised members; 5th player self entered lobby (NumMembers=4 -> preJoinCount=3)
            SteamMatchmaking.NumMembers = 4;
            SteamMatchmaking.Data["etgm_members"] = "4";
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            bool dummyRec;
            if (p.ValidateSteamRoomAuthority(new CSteamID(999), "ok", out dummyRec))
                throw new Exception("5th player into 4/4 Steam+LAN room was incorrectly admitted");

            // Room actually has 3/4 (etgm_members=3) -> must admit
            SteamMatchmaking.Data["etgm_members"] = "3";
            if (!p.ValidateSteamRoomAuthority(new CSteamID(999), "ok", out dummyRec))
                throw new Exception("4th player into 3/4 Steam+LAN room was rejected");

            Console.WriteLine("BUG-048 PASS checks=2");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case48' $case48Code @((Join-Path $srcDir 'EtgMultiplayerSteamRejoinRules.cs')))

    # ------------------------------------------------------------------
    # CASE 7: BUG-049 (EtgMultiplayerNpcWinchesterRecovery.cs + EtgMultiplayerRooms.cs)
    # ------------------------------------------------------------------
    $case49Tick = Read-Member 'EtgMultiplayerNpcWinchesterRecovery.cs' 'TickNpcWinchesterGames'
    $case49RoomsText = [IO.File]::ReadAllText((Join-Path $srcDir 'EtgMultiplayerRooms.cs'))
    if (-not $case49RoomsText.Contains('ResetNpcWinchesterGames();')) {
        throw 'BUG-049: ClearNetworkRooms missing ResetNpcWinchesterGames() call'
    }
    $case49Code = @"
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine { public class MonoBehaviour { public int coroutines; public void StartCoroutine(IEnumerator r) { coroutines++; } } }
public class ArtfulDodgerRoomController : UnityEngine.MonoBehaviour
{
    public bool Completed;
    public List<int> targets = new List<int> { 1, 2, 3, 4 };
    public IEnumerator HandleReward() { yield break; }
}

namespace EtgMultiplayer
{
    public enum NpcWinchesterPhase { Idle, Playing }
    public sealed class NpcWinchesterGame
    {
        public NpcWinchesterPhase phase;
        public ArtfulDodgerRoomController controller;
        public bool recovered = true;
    }
    public partial class EtgMultiplayerPlugin
    {
        private bool sessionStarted = true, ClientRecoveryBlocked;
        private readonly List<NpcWinchesterGame> npcWinchesterGames = new List<NpcWinchesterGame>();
        public int pluginCoroutines;
        private void StartCoroutine(IEnumerator r) { pluginCoroutines++; }
        private void RefreshNpcWinchesterGames() { }
        private void ObserveNpcWinchesterGame(NpcWinchesterGame g) { }
        private static int NpcWinchesterTargetMask(object t) { return 15; }
        private static object NpcWinchesterTargets(ArtfulDodgerRoomController c) { return c.targets; }
$case49Tick

        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            var ctrl = new ArtfulDodgerRoomController();
            p.npcWinchesterGames.Add(new NpcWinchesterGame { phase = NpcWinchesterPhase.Playing, controller = ctrl });
            p.TickNpcWinchesterGames();
            if (ctrl.coroutines != 1 || p.pluginCoroutines != 0)
                throw new Exception("HandleReward coroutine was not started on game.controller");
            Console.WriteLine("BUG-049 PASS checks=2 (+ ClearNetworkRooms static check)");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case49' $case49Code)

    # ------------------------------------------------------------------
    # CASE 8: BUG-051 (EtgMultiplayerNpcShopRecovery.cs)
    # ------------------------------------------------------------------
    $case51State = Read-Member 'EtgMultiplayerNpcShopRecovery.cs' 'NpcShopState'
    $case51Rec = Read-Member 'EtgMultiplayerNpcShopRecovery.cs' 'NpcShopRecovery'
    $case51Cap = Read-Member 'EtgMultiplayerNpcShopRecovery.cs' 'CaptureNpcShopRecovery'
    $case51Rest = Read-Member 'EtgMultiplayerNpcShopRecovery.cs' 'RestoreNpcShopRecovery'
    $case51Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static bool operator ==(Vector2 a, Vector2 b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(Vector2 a, Vector2 b) { return !(a == b); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2 { x = a.x - b.x, y = a.y - b.y }; }
        public override bool Equals(object o) { return o is Vector2 && this == (Vector2)o; }
        public override int GetHashCode() { return 0; }
    }
    public struct Vector3 { public float x, y, z; public static implicit operator Vector2(Vector3 v) { return new Vector2 { x = v.x, y = v.y }; } }
    public class Transform { public Vector3 position; }
    public static class Resources { public static T[] FindObjectsOfTypeAll<T>() where T : class { return Instances as T[]; } public static BaseShopController[] Instances = new BaseShopController[0]; }
}
public class BaseShopController { public int baseShopType = 1; public UnityEngine.Transform transform = new UnityEngine.Transform(); }
public class PlayerController { }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcShopPersonal { }
        private sealed class NpcShopBelloState { }
        private sealed class NpcShopSlot { public NpcShopSlot Copy() { return this; } }
        private sealed class NpcShopRuntime { public BaseShopController shop; public NpcShopState pending, initial; public bool started; }
        private sealed class NpcShopJournal { public NpcShopRecovery shop; }
        private sealed class ClientJournalRestore { public NpcShopJournal snapshot = new NpcShopJournal(); public bool created; }
        private NpcShopRecovery npcShopRestored;
        private readonly Dictionary<BaseShopController, NpcShopRuntime> npcShopRuntimes = new Dictionary<BaseShopController, NpcShopRuntime>();
        private void RefreshNpcShopDungeon() { }
        private NpcShopPersonal CaptureNpcShopPersonal(PlayerController p) { return new NpcShopPersonal(); }
        private NpcShopState CaptureNpcShopState(NpcShopRuntime r) { return new NpcShopState { kind = 1 }; }
        private NpcShopRuntime BindNpcShop(BaseShopController s) { NpcShopRuntime r; return npcShopRuntimes.TryGetValue(s, out r) ? r : null; }
        private void RestoreNpcShopState(NpcShopRuntime r, NpcShopState s, bool created) { }
$case51State
$case51Rec
$case51Cap
$case51Rest

        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            BaseShopController shop = new BaseShopController();
            UnityEngine.Resources.Instances = new[] { shop };
            p.npcShopRuntimes[shop] = new NpcShopRuntime { shop = shop, pending = new NpcShopState { kind = 1 } };
            // npcShopRestored == null during re-capture must NOT inject null into saved.initial
            NpcShopRecovery saved = p.CaptureNpcShopRecovery(new PlayerController());
            if (saved.shops.Count != 1 || saved.initial.Contains(null))
                throw new Exception("CaptureNpcShopRecovery added null into saved.initial");

            // Even if saved.initial has a null entry or initial missing, RestoreNpcShopRecovery must not NRE
            saved.initial.Add(null);
            ClientJournalRestore rest = new ClientJournalRestore { snapshot = new NpcShopJournal { shop = saved } };
            p.RestoreNpcShopRecovery(rest);
            Console.WriteLine("BUG-051 PASS checks=2");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case51' $case51Code)

    # ------------------------------------------------------------------
    # CASE 9: BUG-052 (EtgMultiplayerPlayerMeshes.cs)
    # ------------------------------------------------------------------
    $case52Handle = Read-Member 'EtgMultiplayerPlayerMeshes.cs' 'GenericBeamVisualHandle'
    $case52Sink = Read-Member 'EtgMultiplayerPlayerMeshes.cs' 'UnityGenericBeamRenderSink'
    $case52Apply = Read-Member 'EtgMultiplayerPlayerMeshes.cs' 'ApplyPlayerMeshVisual'
    $case52Frame = Read-Member 'EtgMultiplayerPlayerMeshes.cs' 'PlayerMeshFrame'
    $case52Remote = Read-Member 'EtgMultiplayerPlayerMeshes.cs' 'RemotePlayerMesh'
    $case52Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Vector3 { public float x, y, z; public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } public static Vector3 back { get { return new Vector3(); } } }
    public struct Color32 { public byte r, g, b, a; public Color32(byte r, byte g, byte b, byte a) { this.r=r; this.g=g; this.b=b; this.a=a; } }
    public class Object
    {
        public static readonly List<Object> Destroyed = new List<Object>();
        public static void Destroy(Object o) { if (o != null) Destroyed.Add(o); }
    }
    public class Shader { public static Shader Default = new Shader(); public static Shader Find(string n) { return Default; } }
    public class Material : Object
    {
        public Shader shader = Shader.Default;
        public Material(Material src) { if (src != null) shader = src.shader; }
        public Material(Shader sh) { shader = sh; }
        public bool HasProperty(string n) { return false; }
        public void SetFloat(string n, float v) { }
        public void SetColor(string n, Color32 c) { }
    }
    public class Mesh : Object
    {
        public string name;
        public Vector3[] vertices; public Vector2[] uv; public Color32[] colors32; public Vector3[] normals; public int[] triangles;
        public void MarkDynamic() { }
        public void Clear() { }
        public void RecalculateBounds() { }
    }
    public class Transform { public Vector3 position; }
    public class GameObject : Object
    {
        public string name;
        public int layer;
        public Transform transform = new Transform();
        public GameObject(string n) { name = n; }
        public T AddComponent<T>() where T : new() { return new T(); }
    }
    public class MeshFilter { public Mesh sharedMesh; }
    public class Renderer { public string sortingLayerName; }
    public class MeshRenderer : Object
    {
        public Material sharedMaterial;
        public Transform transform = new Transform();
        public GameObject gameObject = new GameObject("r");
        public string sortingLayerName;
        public int sortingOrder;
        public bool enabled;
    }
}
public static class ShaderCache { public static UnityEngine.Shader Acquire(string n) { return UnityEngine.Shader.Default; } }
public class tk2dSpriteDefinition { public UnityEngine.Material material = new UnityEngine.Material(UnityEngine.Shader.Default); }
public class tk2dSpriteCollectionData { public tk2dSpriteDefinition[] spriteDefinitions = new[] { new tk2dSpriteDefinition() }; }
public class tk2dBaseSprite
{
    public tk2dSpriteCollectionData Collection = new tk2dSpriteCollectionData();
    public UnityEngine.GameObject gameObject = new UnityEngine.GameObject("s");
    public UnityEngine.Renderer renderer = new UnityEngine.Renderer();
}

namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic = 0x4D475445; public const int MaxInnerPayload = 1164; }
    public static class ProjectileWire
    {
        public static void WriteUInt32(byte[] b, int o, uint v) { }
        public static void WriteUInt16(byte[] b, int o, ushort v) { }
        public static void WriteSingle(byte[] b, int o, float v) { }
    }
    public sealed class CompatPickupWireMap { public int ToWirePickupId(int i, bool g) { return i; } public int FromWirePickupId(int i, bool g) { return i; } public object ShadowGun(int id) { return null; } }
    public sealed class NetworkProjectile { public byte owner; public uint id; public ushort spriteId; public UnityEngine.Vector3 position; }
    public partial class EtgMultiplayerPlugin
    {
        private bool CanCreateEnemyDummies() { return true; }
        public tk2dBaseSprite sharedSource = new tk2dBaseSprite();
        private tk2dBaseSprite ResolvePlayerMeshSprite(PlayerMeshFrame f) { return sharedSource; }
$case52Frame
$case52Remote
$case52Handle
$case52Sink
$case52Apply

        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            UnityEngine.Object.Destroyed.Clear();

            // 1. ApplyPlayerMeshVisual: simulate floor unload (renderer == null, old mesh & cached material remain)
            RemotePlayerMesh remote = new RemotePlayerMesh
            {
                frame = new PlayerMeshFrame
                {
                    shot = new NetworkProjectile(),
                    vertices = new UnityEngine.Vector3[4],
                    uv = new UnityEngine.Vector2[4],
                    colors = new UnityEngine.Color32[4]
                }
            };
            p.ApplyPlayerMeshVisual(remote);
            UnityEngine.Mesh firstMesh = remote.mesh;
            UnityEngine.Material firstMat = remote.material;
            remote.renderer = null; // scene object cleared
            p.ApplyPlayerMeshVisual(remote);
            if (!UnityEngine.Object.Destroyed.Contains(firstMesh))
                throw new Exception("rebuilt player mesh did not Destroy old mesh");
            if (remote.renderer == null || !ReferenceEquals(remote.renderer.sharedMaterial, firstMat))
                throw new Exception("rebuilt renderer left sharedMaterial null (pink shader)");

            // 2. UnityGenericBeamRenderSink: simulate renderer destroyed while mesh/material cached
            UnityGenericBeamRenderSink sink = new UnityGenericBeamRenderSink(p);
            CompatBeamMeshFrame bf = new CompatBeamMeshFrame();
            bf.VertexCount = 4;
            bf.Vertices = new CompatBeamVertex[4];
            object h1 = sink.Apply(null, bf);
            var hType = typeof(UnityGenericBeamRenderSink).DeclaringType.GetNestedType("GenericBeamVisualHandle", System.Reflection.BindingFlags.NonPublic);
            var meshField = hType.GetField("Mesh");
            var matField = hType.GetField("Material");
            var renField = hType.GetField("Renderer");
            var oldBeamMesh = (UnityEngine.Object)meshField.GetValue(h1);
            var oldBeamMat = (UnityEngine.Object)matField.GetValue(h1);
            renField.SetValue(h1, null);
            object h2 = sink.Apply(h1, bf);
            if (!UnityEngine.Object.Destroyed.Contains(oldBeamMesh) || !UnityEngine.Object.Destroyed.Contains(oldBeamMat))
                throw new Exception("beam sink rebuild leaked old Mesh or Material");
            var h2Ren = (UnityEngine.MeshRenderer)renField.GetValue(h2);
            var h2Mat = (UnityEngine.Material)matField.GetValue(h2);
            if (h2Ren == null || !ReferenceEquals(h2Ren.sharedMaterial, h2Mat))
                throw new Exception("beam sink rebuild did not bind sharedMaterial");

            Console.WriteLine("BUG-052 PASS checks=3");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case52' $case52Code @((Join-Path $srcDir 'EtgMultiplayerCompatBeamRelay.cs')))

    # ------------------------------------------------------------------
    # CASE 10: BUG-053 (EtgMultiplayerMeters.cs)
    # ------------------------------------------------------------------
    $metersText = [IO.File]::ReadAllText((Join-Path $srcDir 'EtgMultiplayerMeters.cs'))
    if (-not $metersText.Contains('if ((bits & MeterWire.Fire) != 0 && PresentationFor(slot).visible)')) {
        throw 'BUG-053 FAIL: Fire branch missing PresentationFor(slot).visible gate'
    }
    $case53Tick = Read-Member 'EtgMultiplayerMeters.cs' 'TickMeterPresentation'
    $case53Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine
{
    public struct Vector3 { public float x, y, z; }
    public class Transform { public Vector3 position; }
    public class GameObject { public Transform transform = new Transform(); }
}
namespace EtgMultiplayer
{
    public static class MeterWire { public const byte Fire = 1, Rage = 2; }
    public sealed class PlayerVitals { }
    public sealed class MeterSparkState { }
    public sealed class PresentationState { public bool visible; }
    public sealed class MeterTable
    {
        public byte bits;
        public void CopySlots(List<int> dst) { dst.Add(1); }
        public byte BitsFor(int s) { return bits; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private bool sessionStarted = true;
        private long meterPresentFrames, meterPresentSlots;
        private readonly MeterTable meterTable = new MeterTable();
        private readonly List<int> meterSlotsScratch = new List<int>();
        private readonly Dictionary<int, MeterSparkState> meterSparks = new Dictionary<int, MeterSparkState>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly PresentationState pres = new PresentationState();
        public int fireCalls, rageCalls;
        private static int ShaderQualityValue() { return 2; }
        private PresentationState PresentationFor(int slot) { return pres; }
        private void EmitBurningSparks(MeterSparkState s, Vector3 pos, PlayerVitals v, float dt, bool h) { fireCalls++; }
        private void EmitRageSparks(MeterSparkState s, Vector3 pos, PlayerVitals v, float dt, bool a) { rageCalls++; }
$case53Tick

        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.ghosts[1] = new GameObject();
            p.playerVitals[1] = new PlayerVitals();
            p.meterTable.bits = MeterWire.Fire | MeterWire.Rage;

            p.pres.visible = false;
            p.TickMeterPresentation(0.016f);
            if (p.fireCalls != 0 || p.rageCalls != 0)
                throw new Exception("fire or rage emitted while ghost hidden");

            p.pres.visible = true;
            p.TickMeterPresentation(0.016f);
            if (p.fireCalls != 1 || p.rageCalls != 1)
                throw new Exception("fire or rage failed to emit while ghost visible");

            Console.WriteLine("BUG-053 PASS checks=2");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case53' $case53Code)

    Write-Output 'BATCH7_P2_FIXES PASS 10/10'
}
finally {
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
