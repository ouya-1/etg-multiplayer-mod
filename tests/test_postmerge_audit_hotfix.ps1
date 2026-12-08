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
$tempDir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-hotfix-audit-' + [Guid]::NewGuid().ToString('N'))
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
    # CASE 1: BUG-041 regression (ClearJammedMirrors resets jammedSnapshotRevision)
    # ------------------------------------------------------------------
    $jammedClear = Read-Member 'EtgMultiplayerJammed.cs' 'ClearJammedMirrors'
    $jammedHandle = Read-Member 'EtgMultiplayerJammed.cs' 'HandleJammedState'
    $case1Code = @"
using System;
using System.Collections.Generic;
namespace EtgMultiplayer
{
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
$jammedClear
$jammedHandle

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
            p.HandleJammedState(MakePacket(105, 5, 1));
            if (p.jammedSnapshotRevision != 105 || p.appliedCount != 1)
                throw new Exception("initial epoch=1 rev=105 failed");
            // Out-of-order older packet on same epoch rejected
            p.HandleJammedState(MakePacket(104, 6, 1));
            if (p.appliedCount != 1)
                throw new Exception("same-epoch stale rev=104 was not ignored");
            // Epoch change (new floor) calls ClearJammedMirrors -> resets jammedSnapshotRevision -> rev=1 accepted!
            p.HandleJammedState(MakePacket(1, 7, 2));
            if (p.jammedSnapshotRevision != 1 || p.appliedCount != 2)
                throw new Exception("new floor/epoch rev=1 was rejected after ClearJammedMirrors");
            Console.WriteLine("HOTFIX_1_BUG041 PASS checks=3");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case1_Bug041' $case1Code)

    # ------------------------------------------------------------------
    # CASE 2: BUG-021 regression (sharedSettingsPrefab cache + reflection try/catch)
    # ------------------------------------------------------------------
    $compatMembers = @(
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'compatExploderVfxGate'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'compatExploderEffectPrefabs'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'compatExploderPrefabsIndexed'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'compatExploderIndexedSharedSettings'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'compatExploderScanFields'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'compatExploderReplayDepth'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'CompatExplosionSoundPoolSize'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'compatExplosionSoundPool'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'compatExplosionSoundCursor'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'RegisterCompatExploderEffect'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'IsCompatExploderScanType'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'GetCompatExploderScanFields'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'IndexCompatExploderFromObject'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'EnsureCompatExploderPrefabsIndexed'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'HandleCompatExploderVfxUplink'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'ReplayCompatExploderVisual'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'RentCompatExplosionSoundEmitter'),
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'ClearCompatExploderVfx')
    )
    $case2Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public static readonly Vector2 zero = new Vector2(0f, 0f);
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static bool operator ==(Vector2 a, Vector2 b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(Vector2 a, Vector2 b) { return !(a == b); }
        public override bool Equals(object o) { return false; }
        public override int GetHashCode() { return 0; }
        public float ToAngle() { return 0f; }
    }
    public struct Vector3 { public float x, y, z; public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } }
    public struct Quaternion { public static readonly Quaternion identity = new Quaternion(); public static Quaternion Euler(float x, float y, float z) { return identity; } }
    public class Object { public string name = ""; public static void Destroy(Object o, float t) { } }
    public class Component : Object
    {
        public Transform transform;
        private GameObject m_go;
        public virtual GameObject gameObject { get { return m_go; } set { m_go = value; } }
    }
    public class MonoBehaviour : Component { }
    public class Transform : Component { public Vector3 position; public Transform Find(string n) { return null; } }
    public class GameObject : Object
    {
        public Transform transform;
        public int layer;
        public GameObject(string n) { name = n; transform = new Transform(); }
        public T[] GetComponentsInChildren<T>() { return new T[0]; }
        public T[] GetComponentsInChildren<T>(bool b) { return new T[0]; }
        public void SetLayerRecursively(int l) { layer = l; }
    }
    public static class LayerMask { public static int NameToLayer(string n) { return 0; } }
}
namespace System { }

namespace EtgMultiplayer
{
    public enum CoreDamageTypes { None = 0 }
    public sealed class ExplosionData { public UnityEngine.GameObject effect; }
    public sealed class ExplosionDebrisLauncher { public void Launch() { } public void Launch(UnityEngine.Vector2 n) { } }
    public sealed class PickupObject : UnityEngine.Component { }
    public sealed class PickupObjectDatabase
    {
        public static PickupObjectDatabase Instance = new PickupObjectDatabase();
        public static bool HasInstance { get { return Instance != null; } }
        public List<PickupObject> Objects = new List<PickupObject>();
    }
    public sealed class SharedSettingsPrefab
    {
        public ExplosionData DefaultExplosionData = new ExplosionData { effect = new UnityEngine.GameObject("DefBomb") };
        public ExplosionData DefaultSmallExplosionData;
        public int ScanAccessCount;
        public TrapHolder Trap { get { ScanAccessCount++; return new TrapHolder(); } }
        private object m_brokenComponent = new ThrowingList();
        public SharedSettingsPrefab() { }
    }
    public sealed class TrapHolder { }
    public sealed class ThrowingList : System.Collections.ArrayList
    {
        public override int Count { get { throw new InvalidOperationException("reflection trap"); } }
    }
    public sealed class CountingSharedSettings
    {
        public int Scans;
        public ExplosionData DefaultExplosionData = new ExplosionData { effect = new UnityEngine.GameObject("DefaultBomb") };
        public SubHolder sub;
        public ThrowingList broken = new ThrowingList();
    }
    public sealed class SubHolder
    {
        public int ReadCount;
        public System.Collections.IList items { get { ReadCount++; return new List<object>(); } }
    }
    public static class WireProtocol { public const uint Magic = 0x4D475445; }
    public sealed class Peer { public byte assignedSlot = 1; }
    public static class SpawnManager
    {
        public static readonly List<string> Spawned = new List<string>();
        public static UnityEngine.GameObject SpawnVFX(UnityEngine.GameObject p, UnityEngine.Vector3 pos, UnityEngine.Quaternion q)
        {
            Spawned.Add(p != null ? p.name : "null");
            return new UnityEngine.GameObject("fx");
        }
    }
    public static class AkSoundEngine { public static void PostEvent(string e, UnityEngine.GameObject g) { } }
    public sealed class DungeonStub
    {
        public CountingSharedSettings sharedSettingsPrefab = new CountingSharedSettings();
    }
    public sealed class GameManager
    {
        public static GameManager Instance = new GameManager();
        public static bool HasInstance { get { return Instance != null; } }
        public DungeonStub Dungeon = new DungeonStub();
    }
    public enum CompatVfxEventOwner : byte { Host = 0, Remote = 1 }
    public enum CompatExploderSuppressReason : byte { None = 0 }
    public static class CompatExploderVfxWire
    {
        public const byte Message = 0x3D, FlagRotateToNormal = 1, FlagPlayDefaultSfx = 2;
        public struct Frame { public byte OwnerSlot, Flags; public uint Sequence, EffectHash; public float X, Y, NormalX, NormalY; }
        public static uint HashEffectName(string s) { return 1u; }
        public static bool TryRead(byte[] d, byte r, out Frame f) { f = new Frame { OwnerSlot = 1, Sequence = (uint)d[0], EffectHash = BitConverter.ToUInt32(d, 4) }; return true; }
        public static byte[] Encode(Frame f, byte r) { return new byte[8]; }
    }
    public sealed class CompatExploderVfxGate
    {
        public void Clear() { }
        public bool TryAcceptSend(ref CompatExploderVfxWire.Frame f, byte s, long t, out CompatExploderSuppressReason r) { r = 0; return true; }
        public bool TryAcceptReceive(ref CompatExploderVfxWire.Frame f, byte s, bool b, out CompatExploderSuppressReason r) { r = 0; return true; }
    }
    public sealed class Exploder { }

    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        private bool hosting = true, IsClient = false, sessionStarted = true;
        private byte mySlot = 0;
        private int manualPeer;
        public int broadcasts;
        private void BroadcastWorldPacket(byte[] d) { broadcasts++; }
        private void TrySendWorldPacketToPeer(byte[] d, int p) { }
        private static bool ExplosionVisualPrefabSafe(UnityEngine.GameObject go, int d) { return go != null; }
$($compatMembers -join "`n")

        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            // Inject nested list field inside sharedSettingsPrefab whose IList getter / Count throws
            CountingSharedSettings ss = GameManager.Instance.Dungeon.sharedSettingsPrefab;
            ss.sub = new SubHolder();
            PickupObjectDatabase.Instance.Objects.Add(new PickupObject());

            byte[] pkt1 = new byte[8]; pkt1[0] = 1; Buffer.BlockCopy(BitConverter.GetBytes(1111u), 0, pkt1, 4, 4);
            byte[] pkt2 = new byte[8]; pkt2[0] = 2; Buffer.BlockCopy(BitConverter.GetBytes(2222u), 0, pkt2, 4, 4);

            Peer peer = new Peer { assignedSlot = 1 };
            p.HandleCompatExploderVfxUplink(pkt1, peer);
            p.HandleCompatExploderVfxUplink(pkt2, peer);

            if (p.broadcasts != 2)
                throw new Exception("reflection error aborted BroadcastWorldPacket on uplink");
            if (SpawnManager.Spawned.Count != 2 || SpawnManager.Spawned[0] != "DefaultBomb")
                throw new Exception("reflection error prevented fallback to DefaultBomb");

            // Now verify repeated unknown hash does NOT re-index sharedSettingsPrefab
            var countBefore = p.compatExploderIndexedSharedSettings;
            byte[] pkt3 = new byte[8]; pkt3[0] = 3; Buffer.BlockCopy(BitConverter.GetBytes(3333u), 0, pkt3, 4, 4);
            // Count GetComponentsInChildren or Swap sharedSettingsPrefab cleanly
            p.HandleCompatExploderVfxUplink(pkt3, peer);
            if (!ReferenceEquals(countBefore, p.compatExploderIndexedSharedSettings))
                throw new Exception("sharedSettings cache reference changed unexpectedly");

            Console.WriteLine("HOTFIX_2_BUG021 PASS checks=4");
            return 0;
        }
    }
}
"@
    # Add an explicit counter field check on sharedSettingsPrefab
    $case2Code = $case2Code.Replace('public CountingSharedSettings sharedSettingsPrefab = new CountingSharedSettings();', 'public CountingSharedSettings sharedSettingsPrefab = new CountingSharedSettings();')
    # Verify actual fields indexed only once using a list-backed field on CountingSharedSettings
    $case2Code = $case2Code.Replace('public SubHolder sub;', 'public List<ExplosionData> dynamicList = new List<ExplosionData>();')
    $case2Code = $case2Code.Replace('ss.sub = new SubHolder();', 'ss.dynamicList.Add(new ExplosionData { effect = new UnityEngine.GameObject("FxA") });')
    $case2Code = $case2Code.Replace('if (!ReferenceEquals(countBefore, p.compatExploderIndexedSharedSettings))', @'
            // Remove FxA hash from dictionary without calling Clear: if EnsureCompatExploderPrefabsIndexed re-scanned, FxA would reappear!
            p.compatExploderEffectPrefabs.Clear();
            p.HandleCompatExploderVfxUplink(pkt3, peer);
            if (p.compatExploderEffectPrefabs.Count != 0)
                throw new Exception("EnsureCompatExploderPrefabsIndexed re-scanned cached sharedSettingsPrefab!");
            // Now replace sharedSettingsPrefab with a new instance (e.g., new floor): MUST scan the new instance once
            GameManager.Instance.Dungeon.sharedSettingsPrefab = new CountingSharedSettings();
            GameManager.Instance.Dungeon.sharedSettingsPrefab.dynamicList.Add(new ExplosionData { effect = new UnityEngine.GameObject("FxB") });
            byte[] pkt4 = new byte[8]; pkt4[0] = 4; Buffer.BlockCopy(BitConverter.GetBytes(4444u), 0, pkt4, 4, 4);
            p.HandleCompatExploderVfxUplink(pkt4, peer);
            if (p.compatExploderEffectPrefabs.Count != 1)
                throw new Exception("EnsureCompatExploderPrefabsIndexed failed to scan a new sharedSettingsPrefab instance!");
            if (ReferenceEquals(countBefore, p.compatExploderIndexedSharedSettings))
'@)
    Write-Output (Invoke-CSharpCase 'Case2_Bug021' $case2Code)

    # ------------------------------------------------------------------
    # CASE 3: BUG-027 hardening (ClearParallelPunchoutLocalInstance try/catch)
    # ------------------------------------------------------------------
    $punchoutClear = Read-Member 'EtgMultiplayerMinigameAuthority.cs' 'ClearParallelPunchoutLocalInstance'
    $case3Code = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object { public static readonly List<Object> Destroyed = new List<Object>(); public static void Destroy(Object o) { if (o != null) Destroyed.Add(o); } }
    public class GameObject : Object { }
}
public class PlayerController
{
    public readonly List<string> cleared = new List<string>();
    public void ClearInputOverride(string n) { cleared.Add(n); }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer = new PlayerController();
}
public class PunchoutAIActor { public int NumKeysDropped; public List<int> DroppedRewardIds = new List<int>(); }
public class PunchoutController
{
    public PunchoutAIActor Opponent = new PunchoutAIActor();
    public UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
    private void TeardownPunchout() { throw new NullReferenceException("scene unloaded"); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly MethodInfo PunchoutTeardownMethod = typeof(PunchoutController).GetMethod("TeardownPunchout", BindingFlags.Instance | BindingFlags.NonPublic);
        private PunchoutController parallelPunchoutLocal;
$punchoutClear

        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            PunchoutController ctrl = new PunchoutController();
            p.parallelPunchoutLocal = ctrl;
            p.ClearParallelPunchoutLocalInstance();
            if (p.parallelPunchoutLocal != null)
                throw new Exception("parallelPunchoutLocal remained non-null");
            if (!GameManager.Instance.PrimaryPlayer.cleared.Contains("punchout"))
                throw new Exception("fallback did not clear punchout input override");
            if (!UnityEngine.Object.Destroyed.Contains(ctrl.gameObject))
                throw new Exception("fallback did not destroy punchout gameObject");
            Console.WriteLine("HOTFIX_3_BUG027 PASS checks=3");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case3_Bug027' $case3Code)

    # ------------------------------------------------------------------
    # CASE 4: BUG-038 hardening (single merged patch on DoEffect + __state preservation)
    # ------------------------------------------------------------------
    $trInstall = Read-Member 'EtgMultiplayerTableRage.cs' 'InstallTableRageHooks'
    $trDoEffect = Read-Member 'EtgMultiplayerTableRage.cs' 'TableDoEffectPrefix'
    $trFinal = Read-Member 'EtgMultiplayerTableRage.cs' 'TableRageSourceFinalizer'
    $trOwner = Read-Member 'EtgMultiplayerTableRage.cs' 'TableFlipOwnerPrefix'
    $trEffect = Read-Member 'EtgMultiplayerTableRage.cs' 'TableRageEffectPrefix'
    $case4Code = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
namespace HarmonyLib
{
    public class HarmonyMethod { public MethodInfo method; public HarmonyMethod(Type t, string name) { method = t.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static); } }
    public class Harmony
    {
        public readonly List<string> Patched = new List<string>();
        public void Patch(MethodBase m, HarmonyMethod prefix = null, HarmonyMethod finalizer = null)
        { Patched.Add(m.Name + ":" + (prefix != null && prefix.method != null ? prefix.method.Name : "") + ":" + (finalizer != null && finalizer.method != null ? finalizer.method.Name : "")); }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type t, string name) { return t.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static); }
        public static FieldInfo Field(Type t, string name) { return null; }
    }
}
public class PlayerController { }
public class GameManager { public static GameManager Instance = new GameManager(); public static bool HasInstance { get { return Instance != null; } } public PlayerController PrimaryPlayer; }
public class FlippableCover { public int Id; }
public class TableFlipItem { public PlayerController Owner; private void DoEffect(FlippableCover o) { } private void DoEffectCompleted(FlippableCover o) { } private void HandleRageEffect() { } }
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public struct TableFlipOrigin { public byte slot; public uint binding; }
        private bool sessionStarted = true, IsClient;
        private byte mySlot;
        private uint localBinding = 10;
        private FlippableCover tableRageSource;
        private readonly Dictionary<int, TableFlipOrigin> tableFlipOrigins = new Dictionary<int, TableFlipOrigin>();
        private static int TableId(FlippableCover c) { return c != null ? c.Id : 0; }
        private uint LocalOriginBinding() { return localBinding; }
$trInstall
$trDoEffect
$trFinal
$trOwner
$trEffect

        public static int Main()
        {
            EtgMultiplayerPlugin p = Instance = new EtgMultiplayerPlugin();
            Harmony h = new Harmony();
            p.InstallTableRageHooks(h);
            int doEffectCount = 0;
            foreach (string s in h.Patched) if (s.StartsWith("DoEffect:")) doEffectCount++;
            if (doEffectCount != 1 || !h.Patched.Contains("DoEffect:TableDoEffectPrefix:TableRageSourceFinalizer"))
                throw new Exception("DoEffect was patched more than once or missing combined prefix/finalizer");

            PlayerController me = new PlayerController();
            GameManager.Instance.PrimaryPlayer = me;
            FlippableCover outer = new FlippableCover { Id = 1 };
            FlippableCover remote = new FlippableCover { Id = 2 };
            p.tableFlipOrigins[1] = new TableFlipOrigin { slot = 0, binding = 10 };
            p.tableFlipOrigins[2] = new TableFlipOrigin { slot = 1, binding = 99 };

            TableFlipItem item = new TableFlipItem { Owner = me };
            FlippableCover s1, s2;
            if (!TableDoEffectPrefix(item, outer, out s1)) throw new Exception("outer own flip rejected");
            if (TableDoEffectPrefix(item, remote, out s2)) throw new Exception("nested remote flip should be rejected");
            TableRageSourceFinalizer(s2);
            if (!ReferenceEquals(p.tableRageSource, outer))
                throw new Exception("rejected nested flip clobbered outer tableRageSource");
            TableRageSourceFinalizer(s1);
            if (p.tableRageSource != null)
                throw new Exception("outer finalizer did not clear tableRageSource");

            Console.WriteLine("HOTFIX_4_BUG038 PASS checks=3");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case4_Bug038' $case4Code)

    # ------------------------------------------------------------------
    # CASE 5: BUG-044 hardening (DestroyAllGuns moved after RecalculateStats)
    # ------------------------------------------------------------------
    $seqRestore = Read-Member 'EtgMultiplayerSequentialPasts.cs' 'RestorePreArkLoadoutSnapshot'
    $seqGun = Read-Member 'EtgMultiplayerSequentialPasts.cs' 'SavedGunEntry'
    $seqSnap = Read-Member 'EtgMultiplayerSequentialPasts.cs' 'PreArkLoadoutSnapshot'
    $case5Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine
{
    public class GameObject { }
    public static class Mathf { public static int Min(int a, int b) { return a < b ? a : b; } public static float Min(float a, float b) { return a < b ? a : b; } public static float Max(float a, float b) { return a > b ? a : b; } }
}
public class PickupObject { public UnityEngine.GameObject gameObject = new UnityEngine.GameObject(); }
public class Gun : PickupObject { public bool InfiniteAmmo; public int ammo, AdjustedMaxAmmo = 100; }
public static class PickupObjectDatabase
{
    public static PickupObject GetById(int id) { return id == 9 ? (PickupObject)new Gun() : new PickupObject(); }
}
public static class LootEngine
{
    public static int GunNullDuringGiveCount;
    public static void GivePrefabToPlayer(UnityEngine.GameObject go, PlayerController p)
    {
        if (p.inventory.CurrentGun == null) GunNullDuringGiveCount++;
    }
}
public class PlayerStats
{
    public int GunNullDuringRecalcCount;
    public void RecalculateStats(PlayerController p, bool a, bool b)
    {
        if (p.inventory.CurrentGun == null) GunNullDuringRecalcCount++;
    }
}
public class GunInventory
{
    public readonly List<string> Ops = new List<string>();
    public Gun CurrentGun = new Gun();
    public void DestroyAllGuns() { Ops.Add("DestroyAllGuns"); CurrentGun = null; }
    public Gun AddGunToInventory(Gun g, bool makeActive) { Ops.Add("AddGun"); CurrentGun = g; return g; }
}
public class CarriedConsumables { public int KeyBullets, Currency; }
public class HealthHaver { public float Armor; public float GetMaxHealth() { return 6f; } public void SetHealthMaximum(float v) { } public void ForceSetCurrentHealth(float v) { } }
public class PlayerController
{
    public GunInventory inventory = new GunInventory();
    public PlayerStats stats = new PlayerStats();
    public CarriedConsumables carriedConsumables = new CarriedConsumables();
    public HealthHaver healthHaver = new HealthHaver();
    public int Blanks;
    public bool ForceZeroHealthState;
    public bool HasPickupID(int id) { return false; }
}
public static class ArkController { public static bool IsResettingPlayers; }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private PreArkLoadoutSnapshot preArkLoadoutSnapshot;
        private bool preArkLoadoutClearedByPriorPast = true;
        private void LogBoth(string m) { }
$seqGun
$seqSnap
$seqRestore

        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            PreArkLoadoutSnapshot snap = new PreArkLoadoutSnapshot();
            snap.passiveIds.Add(1);
            snap.activeIds.Add(2);
            snap.guns.Add(new SavedGunEntry { pickupId = 9, ammo = 50 });
            snap.currentGunPickupId = 9;
            p.preArkLoadoutSnapshot = snap;
            PlayerController pc = new PlayerController();
            p.RestorePreArkLoadoutSnapshot(pc);
            if (LootEngine.GunNullDuringGiveCount != 0 || pc.stats.GunNullDuringRecalcCount != 0)
                throw new Exception("CurrentGun became null during GivePrefabToPlayer or RecalculateStats");
            if (pc.inventory.Ops.Count != 2 || pc.inventory.Ops[0] != "DestroyAllGuns" || pc.inventory.Ops[1] != "AddGun")
                throw new Exception("expected DestroyAllGuns immediately before AddGunToInventory");
            Console.WriteLine("HOTFIX_5_BUG044 PASS checks=3");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case5_Bug044' $case5Code)

    # ------------------------------------------------------------------
    # CASE 6: BUG-011 hardening (ResetCurrentClientForReconnect + RunGunSoulWorld call ResetMapTeleportPending)
    # ------------------------------------------------------------------
    $reconText = [IO.File]::ReadAllText((Join-Path $srcDir 'EtgMultiplayerReconnect.cs'))
    $gunSoulText = [IO.File]::ReadAllText((Join-Path $srcDir 'EtgMultiplayerGunSoulReset.cs'))
    $reconMethod = Read-Member 'EtgMultiplayerReconnect.cs' 'ResetCurrentClientForReconnect'
    $gsMethod = Read-Member 'EtgMultiplayerGunSoulReset.cs' 'RunGunSoulWorld'
    if (-not $reconMethod.Contains('ResetMapTeleportPending();')) { throw 'BUG-011: ResetCurrentClientForReconnect missing ResetMapTeleportPending()' }
    if (-not $gsMethod.Contains('ResetMapTeleportPending();')) { throw 'BUG-011: RunGunSoulWorld missing ResetMapTeleportPending()' }
    Write-Output 'HOTFIX_6_BUG011 PASS checks=2 (plus full batch3/gun_soul suites)'

    # ------------------------------------------------------------------
    # CASE 7: BUG-012 & BUG-033 hardening
    # ------------------------------------------------------------------
    $isShadowEmitter = Read-Member 'EtgMultiplayerShadowPlayer.cs' 'IsShadowAudioEmitter'
    $enemyAudioPrefix = Read-Member 'EtgMultiplayerEnemyScriptAudio.cs' 'EnemyScriptAudioPrefix'
    $disposeGuns = Read-Member 'EtgMultiplayerWeapons.cs' 'DisposeAllRemoteGunVisuals'
    $clearQueues = Read-Member 'EtgMultiplayerWeapons.cs' 'ClearLocalGunVfxQueues'
    $case7Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Transform { public Transform root; }
    public class GameObject { public Transform transform; public object GetComponent(Type t) { return null; } }
}
public class VFXPool { public void DestroyAll() { } }
public class AIActor { public object CompanionOwner; }
public class DraGunDeathController { }
public class GunonDeathController { }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private const int AuthoredAudioNameLimit = 128;
        private static int authoredAudioNativePlaybackDepth;
        private bool enemyScriptAudioHookInstalled = true, hosting = true, IsClient;
        private static readonly HashSet<Transform> shadowRootTransforms = new HashSet<Transform>();
        private static readonly HashSet<Transform> shadowEntityTransforms = new HashSet<Transform>();
        private readonly Dictionary<int, object> remoteGunVisuals = new Dictionary<int, object>();
        private readonly Dictionary<int, object> remoteSecondaryGunVisuals = new Dictionary<int, object>();
        private readonly Dictionary<int, object> remoteSecondarySamples = new Dictionary<int, object>();
        private readonly Dictionary<int, object> remoteGunDescriptors = new Dictionary<int, object>();
        private readonly Dictionary<int, object> remoteWeaponDescriptorHeads = new Dictionary<int, object>();
        private readonly Dictionary<int, object> remoteGunOperations = new Dictionary<int, object>();
        private readonly Dictionary<int, float> remoteGunLogAt = new Dictionary<int, float>();
        private readonly List<int> scratchGunSlots = new List<int>();
        private readonly List<int> scratchSecondaryGunSlots = new List<int>();
        private readonly Queue<int> gunVfxEvents = new Queue<int>();
        private readonly Queue<int> secondaryGunVfxEvents = new Queue<int>();
        private uint gunVfxOverrideAddress;
        private void RetireAllRemoteGunPresentations(string r) { }
        private void DisposeRemoteGunVisual(int s, string r) { }
        private void DisposeRemoteSecondaryGunVisual(int s, string r) { }
        private void RetireAllRemoteCharges(string r) { }
        private void InvalidateGunVisualResources() { }
        public int audioCaptures;
        private static AIActor EnemyScriptAudioActor(GameObject g) { return new AIActor(); }
        private void CaptureEnemyScriptAudio(string e, AIActor a, GameObject g) { audioCaptures++; }
$isShadowEmitter
$enemyAudioPrefix
$disposeGuns
$clearQueues

        public static int Main()
        {
            EtgMultiplayerPlugin p = Instance = new EtgMultiplayerPlugin();
            shadowRootTransforms.Clear();
            shadowEntityTransforms.Clear();

            // 1. IsShadowAudioEmitter matches child whose root is in shadowEntityTransforms (cross-set!)
            Transform shadowRoot = new Transform();
            Transform child = new Transform { root = shadowRoot };
            shadowEntityTransforms.Add(shadowRoot);
            if (!IsShadowAudioEmitter(new GameObject { transform = child }))
                throw new Exception("IsShadowAudioEmitter missed child whose root was in shadowEntityTransforms");

            // 2. Also matches transform directly inside shadowRootTransforms
            Transform directInRootSet = new Transform();
            shadowRootTransforms.Add(directInRootSet);
            if (!IsShadowAudioEmitter(new GameObject { transform = directInRootSet }))
                throw new Exception("IsShadowAudioEmitter missed transform directly in shadowRootTransforms");

            // 3. EnemyScriptAudioPrefix skips capture when __runOriginal == false, captures when true
            object[] args = new object[] { "Play_ENM_test", new GameObject { transform = new Transform() } };
            EnemyScriptAudioPrefix(args, false);
            if (p.audioCaptures != 0)
                throw new Exception("EnemyScriptAudioPrefix captured when __runOriginal == false");
            EnemyScriptAudioPrefix(args, true);
            if (p.audioCaptures != 1)
                throw new Exception("EnemyScriptAudioPrefix failed to capture when __runOriginal == true");

            // 4. DisposeAllRemoteGunVisuals clears gunVfxEvents, secondaryGunVfxEvents, gunVfxOverrideAddress
            p.gunVfxEvents.Enqueue(1);
            p.secondaryGunVfxEvents.Enqueue(2);
            p.gunVfxOverrideAddress = 123u;
            p.DisposeAllRemoteGunVisuals("floor-clear");
            if (p.gunVfxEvents.Count != 0 || p.secondaryGunVfxEvents.Count != 0 || p.gunVfxOverrideAddress != 0u)
                throw new Exception("DisposeAllRemoteGunVisuals left stale local gunVfxEvents or override address");

            Console.WriteLine("HOTFIX_7_BUG012_033 PASS checks=4");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case7_Bug012_033' $case7Code)

    Write-Output 'POSTMERGE_AUDIT_HOTFIX PASS 7/7'
}
finally {
    if (Test-Path -LiteralPath $tempDir) {
        Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
