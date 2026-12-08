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
        } elseif ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -or
                  $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
                  $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax]) {
            $_.Identifier.ValueText -ceq $MemberName
        } else {
            $_.Identifier.ValueText -ceq $MemberName
        }
    })
    if ($matches.Count -ne 1) { throw "Expected 1 member '$MemberName' in $FileName::$ClassName, found $($matches.Count)" }
    return $matches[0].ToFullString()
}

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework = Split-Path -Parent $compiler
$tempDir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-batch5-tests-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempDir

function Invoke-CSharpCase([string]$CaseName, [string]$SourceCode) {
    $csPath = Join-Path $tempDir ($CaseName + '.cs')
    $exePath = Join-Path $tempDir ($CaseName + '.exe')
    [IO.File]::WriteAllText($csPath, $SourceCode, [System.Text.UTF8Encoding]::new($false))
    $compileOut = @(& $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 `
        "-out:$exePath" "-r:$framework\System.dll" "-r:$framework\System.Core.dll" $csPath 2>&1)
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
    # CASE 1: BUG-038 (EtgMultiplayerTableRage.cs)
    # ------------------------------------------------------------------
    $case38Product = @(
        (Read-Member 'EtgMultiplayerTableRage.cs' 'TableFlipOrigin'),
        (Read-Member 'EtgMultiplayerTableRage.cs' 'TableRageScopeState'),
        (Read-Member 'EtgMultiplayerTableRage.cs' 'tableFlipOrigins'),
        (Read-Member 'EtgMultiplayerTableRage.cs' 'tableChainOrigin'),
        (Read-Member 'EtgMultiplayerTableRage.cs' 'tableRageSource'),
        (Read-Member 'EtgMultiplayerTableRage.cs' 'InstallTableRageHooks'),
        (Read-Member 'EtgMultiplayerTableRage.cs' 'TableDoEffectPrefix'),
        (Read-Member 'EtgMultiplayerTableRage.cs' 'TableRageSourceFinalizer'),
        (Read-Member 'EtgMultiplayerTableRage.cs' 'TableFlipOwnerPrefix'),
        (Read-Member 'EtgMultiplayerTableRage.cs' 'TableRageEffectPrefix')
    ) -join "`n"

    $case38Code = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace HarmonyLib
{
    public class HarmonyMethod { public MethodInfo method; public HarmonyMethod(Type t, string name) { method = t.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static); } }
    public class Harmony
    {
        public readonly List<string> PatchLog = new List<string>();
        public void Patch(MethodBase original, HarmonyMethod prefix = null, HarmonyMethod finalizer = null)
        {
            PatchLog.Add(original.Name + ":pre=" + (prefix != null && prefix.method != null ? prefix.method.Name : "none")
                + ":fin=" + (finalizer != null && finalizer.method != null ? finalizer.method.Name : "none"));
        }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type t, string name) { return t.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static); }
        public static FieldInfo Field(Type t, string name) { return t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static); }
    }
}
public class PlayerController { }
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
}
public class FlippableCover { public int Id; }
public class TableFlipItem
{
    public PlayerController Owner;
    private void DoEffect(FlippableCover obj) { }
    private void DoEffectCompleted(FlippableCover obj) { }
    private void HandleRageEffect() { }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private bool IsClient;
        private byte mySlot;
        private uint localBinding = 777;
        private static int TableId(FlippableCover cover) { return cover != null ? cover.Id : 0; }
        private uint LocalOriginBinding() { return localBinding; }

$case38Product

        public static int Main()
        {
            int checks = 0;
            Action<bool, string> chk = delegate(bool cond, string msg)
            {
                checks++;
                if (!cond) throw new Exception("BUG-038 FAIL: " + msg);
            };

            EtgMultiplayerPlugin plugin = Instance = new EtgMultiplayerPlugin();
            Harmony harmony = new Harmony();
            plugin.InstallTableRageHooks(harmony);
            chk(harmony.PatchLog.Contains("DoEffect:pre=TableDoEffectPrefix:fin=TableRageSourceFinalizer"),
                "DoEffect patched with combined TableDoEffectPrefix + TableRageSourceFinalizer (single patch, preserves outer tableRageSource)");
            chk(harmony.PatchLog.Contains("DoEffectCompleted:pre=TableFlipOwnerPrefix:fin=none"),
                "DoEffectCompleted patched with TableFlipOwnerPrefix (blocks money/rocket/flocking)");
            chk(harmony.PatchLog.Contains("HandleRageEffect:pre=TableRageEffectPrefix:fin=none"),
                "HandleRageEffect retains TableRageEffectPrefix");

            PlayerController local = new PlayerController();
            PlayerController other = new PlayerController();
            GameManager.Instance = new GameManager { PrimaryPlayer = local };
            TableFlipItem item = new TableFlipItem { Owner = local };
            FlippableCover hostTable = new FlippableCover { Id = 10 };
            FlippableCover clientTable = new FlippableCover { Id = 20 };
            FlippableCover unattributedTable = new FlippableCover { Id = 30 };

            plugin.tableFlipOrigins[10] = new TableFlipOrigin { slot = 0, binding = 777 };
            plugin.tableFlipOrigins[20] = new TableFlipOrigin { slot = 1, binding = 888 };
            plugin.tableFlipOrigins[30] = new TableFlipOrigin { slot = 255, binding = 0 };

            chk(TableFlipOwnerPrefix(item, hostTable), "host own flip runs all Table Techs");
            chk(!TableFlipOwnerPrefix(item, clientTable), "host blocks all Table Techs on client flip (even with ForceSetFlipper)");
            chk(!TableFlipOwnerPrefix(item, unattributedTable), "blocks unattributed flip");
            chk(!TableFlipOwnerPrefix(new TableFlipItem { Owner = other }, hostTable), "blocks non-primary owner");

            plugin.IsClient = true; plugin.mySlot = 1; plugin.localBinding = 888;
            chk(TableFlipOwnerPrefix(item, clientTable), "client owner flip runs its own Table Techs");
            chk(!TableFlipOwnerPrefix(item, hostTable), "client blocks bystander Table Techs on host flip");

            plugin.localBinding = 999; // slot reused with new binding
            chk(!TableFlipOwnerPrefix(item, clientTable), "mismatched origin binding is rejected");

            plugin.tableRageSource = hostTable;
            TableRageScopeState nestedPrev;
            chk(!TableDoEffectPrefix(item, clientTable, out nestedPrev), "nested non-owner DoEffect rejected");
            TableRageSourceFinalizer(nestedPrev);
            chk(ReferenceEquals(plugin.tableRageSource, hostTable), "rejected nested DoEffect preserves outer tableRageSource");
            TableRageSourceFinalizer(default(TableRageScopeState));
            chk(ReferenceEquals(plugin.tableRageSource, hostTable), "inactive scope state preserves outer tableRageSource");
            plugin.tableRageSource = null;

            plugin.sessionStarted = false;
            chk(TableFlipOwnerPrefix(item, unattributedTable), "offline mode passes through");

            Console.WriteLine("BUG-038 PASS checks=" + checks);
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case38' $case38Code)

    # ------------------------------------------------------------------
    # CASE 2: BUG-040 & BUG-042 (EtgMultiplayerEnvironment.cs)
    # ------------------------------------------------------------------
    $case40_42Product = @(
        (Read-Member 'EtgMultiplayerEnvironment.cs' 'ApplyEnvironmentFlipRequest'),
        (Read-Member 'EtgMultiplayerEnvironment.cs' 'ApplyEnvironmentTrapRequest')
    ) -join "`n"

    $case40_42Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;
using Dungeonator;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
    }
    public class Transform { public Vector3 position; }
    public class Component { public Transform transform = new Transform(); }
    public static class Time { public static float unscaledTime = 10f; }
}
namespace Dungeonator
{
    public class RoomHandler { public List<T> GetComponentsInRoom<T>() { return new List<T>(); } }
    public class DungeonData { public enum Direction { NORTH, EAST, SOUTH, WEST } }
}
public class PlayerController { }
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer = new PlayerController();
}
public class SpeculativeRigidbody : Component
{
    public Vector2 UnitBottomLeft, UnitDimensions;
    public bool enabled = true;
}
public class PathMover { public bool IsUsingAlternateTargets; }
public class FlippableCover : Component
{
    public SpeculativeRigidbody specRigidbody;
    public bool IsFlipped;
    public int ForceSetFlippers, ForceBlanks, Flips;
    public void ForceSetFlipper(PlayerController p) { ForceSetFlippers++; }
    public void ForceBlank(float r) { ForceBlanks++; }
    public void Flip(DungeonData.Direction d) { Flips++; IsFlipped = true; }
}
public class BasicTrapController : Component { public int Triggered; public void Trigger() { Triggered++; } }
public class ForgeCrushDoorController : Component { }
public class MineCartSwitch : Component { public RoomHandler GetAbsoluteParentRoom() { return null; } }
public class ForgeFlamePipeController : Component { public bool m_hasBurst; }
public class BrazierController : Component { public SpeculativeRigidbody specRigidbody; public bool m_flipped; }
public class AlarmMushroom : Component { }
public class SecretRoomManager { public bool IsOpen; }
public class SimpleSecretRoomTrigger : Component { public SecretRoomManager referencedSecretRoom = new SecretRoomManager(); }
public class InteractableDoorController : Component { }
public class InvisibleBridgeMaker : Component { }
public static class MasteryHiddenFloorRules { public static bool ShouldWakeSleepingTargetOnHost(bool a, bool b, bool c) { return false; } }

namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; }
    public partial class EtgMultiplayerPlugin
    {
        private struct TableFlipOrigin { public byte slot; public uint binding; }
        private sealed class Peer { public bool hasPos = true; public Vector2 netPos; public uint originBinding = 101; }
        private sealed class EnvironmentState { public bool destroyed; }
        private const int EnvironmentFlipDirectionOffset = 26;
        private const byte EnvironmentAckApplied = 1, EnvironmentAckUnknown = 3, EnvironmentSourceHostRequest = 4, BrazierActionBreak = 0;
        private bool IsClient, hosting = true, sessionStarted = true;
        private float trapIndexRefreshAt = 1f;
        private object trapIndexDungeon = new object();
        private long environmentFlipRejects, environmentFlipsApplied;
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, TableFlipOrigin> tableFlipOrigins = new Dictionary<int, TableFlipOrigin>();
        private readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        private readonly Dictionary<int, BasicTrapController> cachedBasicTraps = new Dictionary<int, BasicTrapController>();
        private readonly Dictionary<int, ForgeCrushDoorController> cachedCrushDoors = new Dictionary<int, ForgeCrushDoorController>();
        private readonly Dictionary<int, MineCartSwitch> cachedMineCartSwitches = new Dictionary<int, MineCartSwitch>();
        private readonly Dictionary<int, ForgeFlamePipeController> cachedFlamePipes = new Dictionary<int, ForgeFlamePipeController>();
        private readonly Dictionary<int, BrazierController> cachedBraziers = new Dictionary<int, BrazierController>();
        private readonly Dictionary<int, AlarmMushroom> cachedAlarmMushrooms = new Dictionary<int, AlarmMushroom>();

        private FlippableCover ActiveTable;
        private BasicTrapController ActiveTrap;
        private SimpleSecretRoomTrigger ActiveSecret;
        private readonly List<byte> Acks = new List<byte>();
        private int SecretApplied;

        private FlippableCover FindTable(int id, Vector2 pos, byte src) { return ActiveTable; }
        private T FindFloorTrap<T>(Dictionary<int, T> cache, int id, Vector2 pos, bool wake, float refresh) where T : Component
        {
            if (typeof(T) == typeof(BasicTrapController)) return ActiveTrap as T;
            return null;
        }
        private SimpleSecretRoomTrigger FindSimpleSecretSwitch(int id, Vector2 pos) { return ActiveSecret; }
        private InteractableDoorController FindInteractableDoor(int id, Vector2 pos) { return null; }
        private InvisibleBridgeMaker FindInvisibleBridge(int id, Vector2 pos) { return null; }
        private byte ReplyEnvironmentTerminalState(int id, uint txn, PeerHandle src) { Acks.Add(EnvironmentAckUnknown); return EnvironmentAckUnknown; }
        private void SendEnvironmentAck(PeerHandle src, byte status, uint txn, int id, float val) { Acks.Add(status); }
        private bool TryStartCrushDoor(ForgeCrushDoorController c) { return false; }
        private void PublishTrapTriggered(ForgeCrushDoorController c) { }
        private void PublishMineCartSwitchState(MineCartSwitch s, bool alt) { }
        private bool TryBurstFlamePipe(ForgeFlamePipeController f) { return false; }
        private void PublishFlamePipeBurst(ForgeFlamePipeController f) { }
        private bool TryDecodeBrazierAction(byte d, out bool b, out float dx, out float dy) { b = false; dx = 0; dy = 0; return false; }
        private bool ApplyBrazierBreak(BrazierController b) { return false; }
        private bool ApplyBrazierFlip(BrazierController b, Vector2 d, bool flag) { return false; }
        private void PublishBrazierState(BrazierController b, byte act, bool brk) { }
        private byte EncodeBrazierFlipVector(float x, float y) { return 0; }
        private void TryStartHostAlarmMushroom(AlarmMushroom a) { }
        private bool ApplySimpleSecretSwitch(SimpleSecretRoomTrigger s) { SecretApplied++; return true; }
        private void PublishSimpleSecretSwitch(SimpleSecretRoomTrigger s) { }
        private bool InteractableDoorIsOpen(InteractableDoorController d) { return false; }
        private bool InteractableDoorCanOpen(InteractableDoorController d) { return false; }
        private bool ApplyInteractableDoor(InteractableDoorController d) { return false; }
        private void PublishInteractableDoor(InteractableDoorController d) { }
        private void AdvanceHostInvisibleBridge(InvisibleBridgeMaker b) { }
        private void LogBoth(string text) { }

$case40_42Product

        public static int Main()
        {
            int checks = 0;
            Action<bool, string> chk = delegate(bool cond, string msg)
            {
                checks++;
                if (!cond) throw new Exception("BUG-040/042 FAIL: " + msg);
            };

            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            GameManager.Instance = new GameManager();
            PeerHandle src = new PeerHandle { id = 1 };

            // --- BUG-042: Wide table reach ---
            FlippableCover wideTable = new FlippableCover
            {
                specRigidbody = new SpeculativeRigidbody { UnitBottomLeft = new Vector2(0f, 0f), UnitDimensions = new Vector2(5f, 2f) }
            };
            wideTable.transform.position = new Vector3 { x = 0f, y = 0f };
            plugin.ActiveTable = wideTable;
            // Remote player at (7.5, 1): origin dist = 7.5 (>4 rejected), collider edge dist = 2.5 (<=4 accepted!)
            plugin.remotePlayers[1] = new Peer { netPos = new Vector2(7.5f, 1f) };
            byte[] flipPkt = new byte[40];
            flipPkt[26] = (byte)DungeonData.Direction.NORTH;
            byte status = plugin.ApplyEnvironmentFlipRequest(flipPkt, 100, 1, 1, src);
            chk(status == EnvironmentAckApplied && wideTable.Flips == 1,
                "wide table accepts client 2.5u from right edge even though 7.5u from origin");

            // Remote player at (9.5, 1): edge dist = 4.5 (>4 rejected!)
            wideTable.IsFlipped = false;
            plugin.remotePlayers[1].netPos = new Vector2(9.5f, 1f);
            status = plugin.ApplyEnvironmentFlipRequest(flipPkt, 100, 1, 2, src);
            chk(status == EnvironmentAckUnknown && wideTable.Flips == 1,
                "wide table still rejects client 4.5u beyond right edge");

            // Fallback without specRigidbody uses transform.position
            FlippableCover noBodyTable = new FlippableCover { specRigidbody = null };
            noBodyTable.transform.position = new Vector3 { x = 10f, y = 10f };
            plugin.ActiveTable = noBodyTable;
            plugin.remotePlayers[1].netPos = new Vector2(13f, 10f);
            status = plugin.ApplyEnvironmentFlipRequest(flipPkt, 101, 1, 3, src);
            chk(status == EnvironmentAckApplied && noBodyTable.Flips == 1,
                "null specRigidbody falls back to transform.position within 4u");

            // --- BUG-040: Secret switch long-range shootable ---
            plugin.Acks.Clear();
            plugin.ActiveSecret = new SimpleSecretRoomTrigger();
            plugin.ActiveSecret.transform.position = new Vector3 { x = 20f, y = 0f };
            plugin.remotePlayers[1].netPos = new Vector2(0f, 0f); // distance = 20 (>8u, <=40u)
            byte[] trapPkt = new byte[40];
            plugin.ApplyEnvironmentTrapRequest(200, 1, 10, src, new Vector2(20f, 0f), 0, trapPkt, false);
            chk(plugin.SecretApplied == 1 && plugin.Acks[plugin.Acks.Count - 1] == EnvironmentAckApplied,
                "SimpleSecretRoomTrigger accepts shot from 20 units (<= 40u)");

            // Beyond 40 units still rejected
            plugin.ActiveSecret.transform.position = new Vector3 { x = 45f, y = 0f };
            plugin.ApplyEnvironmentTrapRequest(201, 1, 11, src, new Vector2(45f, 0f), 0, trapPkt, false);
            chk(plugin.SecretApplied == 1 && plugin.Acks[plugin.Acks.Count - 1] == EnvironmentAckUnknown,
                "SimpleSecretRoomTrigger rejects > 40 units");

            // Standard BasicTrapController still capped at 8 units (64f)
            plugin.ActiveSecret = null;
            BasicTrapController floorTrap = new BasicTrapController();
            floorTrap.transform.position = new Vector3 { x = 10f, y = 0f };
            plugin.ActiveTrap = floorTrap;
            plugin.ApplyEnvironmentTrapRequest(202, 1, 12, src, new Vector2(10f, 0f), 0, trapPkt, false);
            chk(floorTrap.Triggered == 0 && plugin.Acks[plugin.Acks.Count - 1] == EnvironmentAckUnknown,
                "normal trap remains capped at 8 units");

            Console.WriteLine("BUG-040/042 PASS checks=" + checks);
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case40_42' $case40_42Code)

    # ------------------------------------------------------------------
    # CASE 3: BUG-044 (EtgMultiplayerSequentialPasts.cs)
    # ------------------------------------------------------------------
    $case44Product = @(
        (Read-Member 'EtgMultiplayerSequentialPasts.cs' 'SavedGunEntry'),
        (Read-Member 'EtgMultiplayerSequentialPasts.cs' 'PreArkLoadoutSnapshot'),
        (Read-Member 'EtgMultiplayerSequentialPasts.cs' 'preArkLoadoutSnapshot'),
        (Read-Member 'EtgMultiplayerSequentialPasts.cs' 'preArkLoadoutClearedByPriorPast'),
        (Read-Member 'EtgMultiplayerSequentialPasts.cs' 'RestorePreArkLoadoutSnapshot')
    ) -join "`n"

    $case44Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object { public static void Destroy(object o) { } }
    public class GameObject : Object { public PickupObject Owner; }
    public static class Mathf
    {
        public static int Min(int a, int b) { return Math.Min(a, b); }
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
    }
}
public static class ArkController { public static bool IsResettingPlayers; }
public class PickupObject { public int PickupObjectId; public GameObject gameObject; public PickupObject() { gameObject = new GameObject { Owner = this }; } }
public class Gun : PickupObject
{
    public bool InfiniteAmmo;
    public int BaseMaxAmmo = 100;
    public int ammo;
    public float AmmoMultiplier = 1f;
    public int AdjustedMaxAmmo { get { return (int)(BaseMaxAmmo * AmmoMultiplier); } }
}
public class PassiveItem : PickupObject { public bool PersistsOnDeath; }
public class Consumables { public int KeyBullets, Currency; }
public class HealthHaver
{
    public float Armor;
    private float maxHp = 6f, hp = 6f;
    public float GetMaxHealth() { return maxHp; }
    public float GetCurrentHealth() { return hp; }
    public void SetHealthMaximum(float v) { maxHp = v; }
    public void ForceSetCurrentHealth(float v) { hp = v; }
}
public class PlayerStats
{
    public float AmmoCapacityMultiplier = 1f;
    public void RecalculateStats(PlayerController p, bool a, bool b)
    {
        AmmoCapacityMultiplier = p.HasAmmoBelt ? 2f : 1f;
        if (p.inventory != null)
            for (int i = 0; i < p.inventory.AllGuns.Count; i++)
                p.inventory.AllGuns[i].AmmoMultiplier = AmmoCapacityMultiplier;
    }
}
public class Inventory
{
    public readonly List<Gun> AllGuns = new List<Gun>();
    public Gun CurrentGun;
    public void DestroyAllGuns() { AllGuns.Clear(); CurrentGun = null; }
    public Gun AddGunToInventory(Gun prefab, bool makeActive = false)
    {
        Gun g = new Gun { PickupObjectId = prefab.PickupObjectId, BaseMaxAmmo = prefab.BaseMaxAmmo, AmmoMultiplier = OwnerStats.AmmoCapacityMultiplier };
        AllGuns.Add(g);
        if (AllGuns.Count == 1 || makeActive) CurrentGun = g;
        return g;
    }
    public void ChangeGun(int amt, bool newGun = false, bool overrideGunLock = false)
    {
        if (AllGuns.Count == 0) return;
        int cur = AllGuns.IndexOf(CurrentGun);
        if (cur < 0) cur = 0;
        int next = (cur + amt) % AllGuns.Count;
        if (next < 0) next += AllGuns.Count;
        CurrentGun = AllGuns[next];
    }
    public PlayerStats OwnerStats;
}
public class PlayerItem : PickupObject { public bool PersistsOnDeath; }
public class DebrisObject { public UnityEngine.GameObject gameObject; }
public class PlayerController
{
    public readonly Inventory inventory = new Inventory();
    public readonly Consumables carriedConsumables = new Consumables();
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly PlayerStats stats = new PlayerStats();
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    public bool HasAmmoBelt;
    public bool ForceZeroHealthState;
    public int Blanks;
    public PlayerController() { inventory.OwnerStats = stats; }
    public bool HasPickupID(int id) { return id == 134 && HasAmmoBelt; }
    public DebrisObject DropPassiveItem(PassiveItem item) { passiveItems.Remove(item); return null; }
    public DebrisObject DropActiveItem(PlayerItem item, float force, bool isDeathDrop) { activeItems.Remove(item); return null; }
}
public static class LootEngine
{
    public static void GivePrefabToPlayer(GameObject go, PlayerController p)
    {
        if (go != null && go.Owner != null && go.Owner.PickupObjectId == 134)
            p.HasAmmoBelt = true;
    }
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> Items = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id) { PickupObject p; return Items.TryGetValue(id, out p) ? p : null; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void LogBoth(string text) { }

$case44Product

        public static int Main()
        {
            int checks = 0;
            Action<bool, string> chk = delegate(bool cond, string msg)
            {
                checks++;
                if (!cond) throw new Exception("BUG-044 FAIL: " + msg);
            };

            PickupObjectDatabase.Items[134] = new PassiveItem { PickupObjectId = 134 }; // Ammo Belt
            PickupObjectDatabase.Items[50] = new Gun { PickupObjectId = 50, BaseMaxAmmo = 100 };

            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            PlayerController player = new PlayerController();
            PreArkLoadoutSnapshot snap = new PreArkLoadoutSnapshot { currentGunPickupId = 50, maxHealth = 6f, currentHealth = 6f };
            snap.passiveIds.Add(134);
            snap.guns.Add(new SavedGunEntry { pickupId = 50, ammo = 185 }); // needs Ammo Belt (2x => 200 max)
            plugin.preArkLoadoutSnapshot = snap;
            plugin.preArkLoadoutClearedByPriorPast = true;

            plugin.RestorePreArkLoadoutSnapshot(player);
            chk(player.HasAmmoBelt && Math.Abs(player.stats.AmmoCapacityMultiplier - 2f) < 0.001f,
                "Ammo Belt restored and RecalculateStats executed");
            chk(player.inventory.AllGuns.Count == 1 && player.inventory.AllGuns[0].ammo == 185,
                "saved buffed ammo 185 preserved instead of truncated to unbuffed 100 (actual="
                + (player.inventory.AllGuns.Count > 0 ? player.inventory.AllGuns[0].ammo : -1) + ")");
            chk(!plugin.preArkLoadoutClearedByPriorPast, "flag cleared after restore");

            Console.WriteLine("BUG-044 PASS checks=" + checks);
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case44' $case44Code)

    # ------------------------------------------------------------------
    # CASE 4: BUG-045 & BUG-046 (EtgMultiplayerRecoveryState.cs)
    # ------------------------------------------------------------------
    $case45_46Product = @(
        (Read-Member 'EtgMultiplayerRecoveryState.cs' 'RecoveryEquipment'),
        (Read-Member 'EtgMultiplayerRecoveryState.cs' 'RecoveryInventory'),
        (Read-Member 'EtgMultiplayerRecoveryState.cs' 'CaptureRecoveryEquipment'),
        (Read-Member 'EtgMultiplayerRecoveryState.cs' 'CaptureRecoveryInventory'),
        (Read-Member 'EtgMultiplayerRecoveryState.cs' 'RequireRecovery'),
        (Read-Member 'EtgMultiplayerRecoveryState.cs' 'ValidateRecoveryInventory')
    ) -join "`n"

    $case45_46Code = @"
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace UnityEngine
{
    public static class Mathf { public static float Abs(float v) { return Math.Abs(v); } }
}
public enum PlayableCharacters
{
    Pilot = 0, Convict = 1, Robot = 2, Ninja = 3, Cosmonaut = 4, Soldier = 5,
    Guide = 6, CoopCultist = 7, Bullet = 8, Eevee = 9, Gunslinger = 10
}
public enum ChallengeModeType { None = 0 }
public class Bloodthirst { }
public class StatModifier
{
    public enum ModifyMethod { Additive }
    public PlayerStats.StatType statToBoost;
    public ModifyMethod modifyType;
    public float amount;
    public bool ignoredForSaveData, isMeatBunBuff;
}
public class PlayerStats { public enum StatType { Health } }
public class PickupObject
{
    public int PickupObjectId;
    public bool PreventSaveSerialization;
}
public class Gun : PickupObject { public List<int> DuctTapeMergedGunIDs; }
public class PassiveItem : PickupObject { }
public class PlayerItem : PickupObject { }
public class Inventory { public List<Gun> AllGuns = new List<Gun>(); }
public class HealthHaver
{
    public float Armor;
    public float GetCurrentHealth() { return 6f; }
}
public class Consumables { public int KeyBullets, Currency; }
public class PlayerController
{
    public PlayableCharacters characterIdentity;
    public bool IsUsingAlternateCostume, CharacterUsesRandomGuns, HasTakenDamageThisRun,
        HasFiredNonStartingGun, IsTemporaryEeveeForUnlock;
    public int MasteryTokensCollectedThisRun, Blanks;
    public Inventory inventory = new Inventory();
    public HealthHaver healthHaver = new HealthHaver();
    public Consumables carriedConsumables = new Consumables();
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public List<PlayerItem> activeItems = new List<PlayerItem>();
    public List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public Gun CurrentGun;
    public PlayerItem CurrentItem;
    public T GetComponent<T>() where T : class { return null; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private sealed class PickupState { public int Id; }
        private void AssertNpcTradeInventoryCapture() { }
        private static byte CaptureNpcOxItems(PlayerController p) { return 0; }
        private static int CaptureRecoveryChallengeMode() { return 0; }
        private static PickupState CapturePickupStateCore(PickupObject o) { return new PickupState { Id = o.PickupObjectId }; }
        private static void EncodeRecoveryInventory(RecoveryInventory inv) { }
        private static bool IsFinite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }

$case45_46Product

        public static int Main()
        {
            int checks = 0;
            Action<bool, string> chk = delegate(bool cond, string msg)
            {
                checks++;
                if (!cond) throw new Exception("BUG-045/046 FAIL: " + msg);
            };

            // --- BUG-045: Custom character identities (11..254 allowed, 255 rejected) ---
            foreach (byte cid in new byte[] { 0, 10, 11, 43, 254 })
            {
                RecoveryInventory valid = new RecoveryInventory { character = cid, health = 6f };
                ValidateRecoveryInventory(valid);
            }
            bool threw255 = false;
            try { ValidateRecoveryInventory(new RecoveryInventory { character = 255, health = 6f }); }
            catch (InvalidDataException) { threw255 = true; }
            chk(threw255, "unknown sentinel character 255 still rejected");

            // --- BUG-046: Temporary Windgunner/PreventSaveSerialization items skipped & selected indices remapped ---
            PlayerController player = new PlayerController { characterIdentity = (PlayableCharacters)43 };
            Gun tempGun = new Gun { PickupObjectId = 900, PreventSaveSerialization = true };
            Gun normalGun = new Gun { PickupObjectId = 38, PreventSaveSerialization = false };
            player.inventory.AllGuns.Add(tempGun);
            player.inventory.AllGuns.Add(normalGun);
            player.CurrentGun = normalGun;

            PassiveItem tempPassive = new PassiveItem { PickupObjectId = 901, PreventSaveSerialization = true };
            PassiveItem normalPassive = new PassiveItem { PickupObjectId = 134, PreventSaveSerialization = false };
            player.passiveItems.Add(tempPassive);
            player.passiveItems.Add(normalPassive);

            PlayerItem tempActive = new PlayerItem { PickupObjectId = 902, PreventSaveSerialization = true };
            PlayerItem normalActive = new PlayerItem { PickupObjectId = 200, PreventSaveSerialization = false };
            player.activeItems.Add(tempActive);
            player.activeItems.Add(normalActive);
            player.CurrentItem = tempActive;

            RecoveryInventory captured = CaptureRecoveryInventory(player);
            ValidateRecoveryInventory(captured);
            chk(captured.guns.Count == 1 && captured.guns[0].state.Id == 38 && captured.selectedGun == 0,
                "temporary gun skipped and selectedGun remapped from 1 to 0");
            chk(captured.passives.Count == 1 && captured.passives[0].state.Id == 134,
                "temporary passive skipped cleanly");
            chk(captured.actives.Count == 1 && captured.actives[0].state.Id == 200 && captured.selectedItem == -1,
                "held temporary active skipped and selectedItem becomes -1");

            bool tradeDirectRejected = false;
            try { CaptureRecoveryEquipment(tempGun); }
            catch (InvalidDataException) { tradeDirectRejected = true; }
            chk(tradeDirectRejected, "direct CaptureRecoveryEquipment on temporary item still throws");

            Console.WriteLine("BUG-045/046 PASS checks=" + checks);
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case45_46' $case45_46Code)

    # ------------------------------------------------------------------
    # CASE 5: BUG-050 (EtgMultiplayerNpcDoctorPresentation.cs)
    # ------------------------------------------------------------------
    $case50Product = @(
        (Read-Member 'EtgMultiplayerNpcDoctorPresentation.cs' 'DoctorTent'),
        (Read-Member 'EtgMultiplayerNpcDoctorPresentation.cs' 'doctorTents'),
        (Read-Member 'EtgMultiplayerNpcDoctorPresentation.cs' 'NpcDoctorOutlinesPostfix')
    ) -join "`n"

    $case50Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x, y; }
    public class Renderer { public bool enabled = true; }
    public class tk2dBaseSprite { }
    public class tk2dSprite : tk2dBaseSprite { public Renderer renderer; }
}
public class TalkDoerLite { public tk2dBaseSprite sprite; }
public class SmashTentController { public TalkDoerLite DrGreet, DrSmash; }
public static class SpriteOutlineManager
{
    public static tk2dSprite[] NextOutlines;
    public static tk2dSprite[] GetOutlineSprites(tk2dBaseSprite s) { return NextOutlines; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private sealed class NpcDoctorFrame { }

$case50Product

        public static int Main()
        {
            int checks = 0;
            Action<bool, string> chk = delegate(bool cond, string msg)
            {
                checks++;
                if (!cond) throw new Exception("BUG-050 FAIL: " + msg);
            };

            EtgMultiplayerPlugin plugin = Instance = new EtgMultiplayerPlugin();
            TalkDoerLite greet = new TalkDoerLite { sprite = new tk2dBaseSprite() };
            SmashTentController src = new SmashTentController { DrGreet = greet };
            DoctorTent tent = new DoctorTent {
                Source = src,
                Masked = true,
                Renderers = new List<Renderer>(),
                Enabled = new List<bool>()
            };
            plugin.doctorTents.Add(tent);

            // 1. GetOutlineSprites returns null -> no throw
            SpriteOutlineManager.NextOutlines = null;
            NpcDoctorOutlinesPostfix(greet);
            chk(tent.Renderers.Count == 0, "null outline array tolerated");

            // 2. GetOutlineSprites returns 4-slot array with nulls, null renderer, and valid outline -> no throw, valid masked
            tk2dSprite validOutline = new tk2dSprite { renderer = new Renderer { enabled = true } };
            tk2dSprite noRendererOutline = new tk2dSprite { renderer = null };
            SpriteOutlineManager.NextOutlines = new tk2dSprite[] { validOutline, noRendererOutline, null, null };
            NpcDoctorOutlinesPostfix(greet);
            chk(tent.Renderers.Count == 1 && !validOutline.renderer.enabled && tent.Enabled[0],
                "4-slot array with nulls and null renderer masks valid outline without NRE");

            // 3. Null __instance or null __instance.sprite -> no throw
            NpcDoctorOutlinesPostfix(null);
            NpcDoctorOutlinesPostfix(new TalkDoerLite { sprite = null });
            chk(tent.Renderers.Count == 1, "null talker or sprite tolerated");

            Console.WriteLine("BUG-050 PASS checks=" + checks);
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case50' $case50Code)

    Write-Output 'BATCH5_P1_FIXES PASS 7/7'
}
finally {
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
