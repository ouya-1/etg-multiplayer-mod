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
    # CASE 1: BUG-041 (double ResetJammedState + wraparound stale check + TickJammedClient + role switch)
    # ------------------------------------------------------------------
    $jammedMembers = @(
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedRunEpoch'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedAdoptedEpoch'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedStaleEpoch'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedStaleEpochValid'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedAssignRevision'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedSnapshotRevision'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedRulesApplied'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedRunActive'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedSeenSessionEpoch'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedLastRoleValid'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedLastRoleClient'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedSeenWireSessionId'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedMirrorFloor'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedBroadcastTimer'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedResetReason'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'jammedLogged'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'JammedMirror'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'ClearJammedMirrors'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'HandleJammedAssign'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'HandleJammedState'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'TickJammed'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'TickJammedClient'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'ClearJammedSessionEpochs'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'ResetJammedState'),
        (Read-Member 'EtgMultiplayerJammed.cs' 'NextJammedRunId')
    ) -join "`n"
    $case1Code = @"
using System;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine { public static class Time { public static float unscaledTime = 1f; } }
public class Shader { }
public class Material { }
public class tk2dBaseSprite { }
namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic = 0x4D475445; }
    public partial class EtgMultiplayerPlugin
    {
        private const byte JammedAssignSize = 32, JammedStateHeader = 16, JammedStatePerChunk = 16, JammedStateMaxChunks = 8, JammedStateRecordSize = 4;
        private const byte JammedFlagJammed = 1, JammedFlagBoss = 2, JammedFlagForced = 4;
        private const byte ProtocolRevision = 255;
        private const float JammedMirrorTtl = 10f, JammedBroadcastInterval = 1f;
        private bool IsClient = true, sessionStarted = true;
        private uint sessionEpoch = 1;
        private Guid wireSessionId = Guid.NewGuid();
        private int myFloor = 1;
        private int jammedEpochDrops, jammedAssignReceived, jammedStateReceived, jammedSnapshotChunks, jammedSnapshotSeen, jammedRunsReset;
        private readonly Dictionary<int, JammedMirror> jammedMirrors = new Dictionary<int, JammedMirror>();
        private readonly Dictionary<int, object> jammedDecisions = new Dictionary<int, object>();
        private readonly Dictionary<int, object> enemyStates = new Dictionary<int, object>();
        private readonly List<object> jammedResends = new List<object>();
        private readonly HashSet<int> jammedBossRollsByRoom = new HashSet<int>();
        private readonly List<int> jammedSnapshotIds = new List<int>();
        private readonly HashSet<int> jammedSnapshotSet = new HashSet<int>();
        private readonly List<int> jammedClientScratchIds = new List<int>();
        private void LogBoth(string m) { }
        public int appliedCount, assignApplied;
        private void ApplyJammedSnapshotSet() { appliedCount++; }
        private void ApplyJammedGlobalRules() { jammedRulesApplied = true; }
        private void DrainJammedResends() { }
        private void PruneJammedDecisions() { }
        private void TickJammedHost(float dt) { }
        private void TickJammedProbe(float dt) { }
        private JammedMirror EnsureJammedMirror(int id)
        {
            JammedMirror m;
            if (!jammedMirrors.TryGetValue(id, out m)) { m = new JammedMirror(); jammedMirrors[id] = m; }
            return m;
        }
        private void ApplyJammedMirror(int id, JammedMirror m) { assignApplied++; }
$jammedMembers

        private static byte[] MakeStatePacket(uint revision, int id, byte epoch)
        {
            byte[] p = new byte[JammedStateHeader + JammedStateRecordSize];
            p[4] = 0x55; p[5] = epoch; p[6] = 1; p[7] = ProtocolRevision;
            Buffer.BlockCopy(BitConverter.GetBytes(revision), 0, p, 8, 4);
            p[12] = 0; p[13] = 1;
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)id), 0, p, JammedStateHeader, 2);
            return p;
        }

        private static byte[] MakeAssignPacket(uint revision, int id, byte epoch)
        {
            byte[] p = new byte[JammedAssignSize];
            p[4] = 0x54; p[5] = epoch; p[6] = JammedFlagJammed; p[7] = ProtocolRevision;
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)id), 0, p, 8, 2);
            Buffer.BlockCopy(BitConverter.GetBytes(revision), 0, p, 10, 4);
            return p;
        }

        public static int Main()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.TickJammed(0.016f);
            // Floor 1 host epoch = 5, rev = 100
            p.HandleJammedState(MakeStatePacket(100, 1, 5));
            p.HandleJammedAssign(MakeAssignPacket(100, 1, 5));
            if (p.jammedAdoptedEpoch != 5 || p.appliedCount != 1 || p.assignApplied != 1)
                throw new Exception("initial floor1 epoch=5 failed");

            // 1) Double reset: ClearEnemies() calls ResetJammedState, then TickJammed sees new sessionEpoch=2 -> second ResetJammedState.
            // Second ResetJammedState must NOT clear jammedStaleEpochValid!
            p.ResetJammedState("floor or session reset");
            p.sessionEpoch = 2;
            p.TickJammed(0.016f);
            if (!p.jammedStaleEpochValid || p.jammedStaleEpoch != 5 || p.jammedAdoptedEpoch != 0)
                throw new Exception("double ResetJammedState clobbered stale epoch");

            // Reject epoch==5 AND two-generations-old epoch==4 / 3, both State and Assign!
            p.HandleJammedState(MakeStatePacket(1, 2, 5));
            p.HandleJammedState(MakeStatePacket(1, 2, 4));
            p.HandleJammedAssign(MakeAssignPacket(1, 2, 4));
            if (p.appliedCount != 1 || p.assignApplied != 1 || p.jammedEpochDrops < 3)
                throw new Exception("stale or older epoch packet was not dropped after double reset");

            // Accept new floor epoch=6 rev=1 (despite old rev=100)
            p.HandleJammedState(MakeStatePacket(1, 3, 6));
            if (p.jammedAdoptedEpoch != 6 || p.jammedSnapshotRevision != 1 || p.appliedCount != 2)
                throw new Exception("new epoch=6 rev=1 was not accepted");

            // 2) TickJammedClient floor change invalidates jammedAdoptedEpoch too
            p.myFloor = 2;
            p.TickJammed(0.016f);
            if (p.jammedAdoptedEpoch != 0 || !p.jammedStaleEpochValid || p.jammedStaleEpoch != 6 || p.jammedSnapshotRevision != 0)
                throw new Exception("TickJammedClient floor change did not invalidate adopted epoch");
            p.HandleJammedState(MakeStatePacket(1, 4, 6));
            p.HandleJammedState(MakeStatePacket(1, 4, 5));
            if (p.appliedCount != 2)
                throw new Exception("floor-changed stale epochs were accepted");

            // 3) Wraparound check: stale=255 must reject 254 and accept 1
            p.jammedStaleEpoch = 255; p.jammedStaleEpochValid = true; p.jammedAdoptedEpoch = 0;
            p.HandleJammedState(MakeStatePacket(1, 5, 254));
            if (p.appliedCount != 2) throw new Exception("wraparound epoch=254 < 255 was accepted");
            p.HandleJammedState(MakeStatePacket(1, 5, 1));
            if (p.appliedCount != 3 || p.jammedAdoptedEpoch != 1) throw new Exception("wraparound epoch=1 > 255 was rejected");

            // 4) Switch from Client (stale=6) -> leave session / clear role -> become Client of new host (epoch=1)
            p.jammedStaleEpoch = 6; p.jammedStaleEpochValid = true; p.jammedAdoptedEpoch = 0;
            p.sessionStarted = false;
            p.ResetJammedState("floor or session reset"); // even if ClearEnemies ran before ClearManualPeer
            p.IsClient = false;
            p.TickJammed(0.016f);
            // Switch back to Client on brand new session epoch=1
            p.IsClient = true; p.sessionStarted = true; p.sessionEpoch = 1; p.myFloor = 1; p.wireSessionId = Guid.NewGuid();
            p.TickJammed(0.016f);
            if (p.jammedStaleEpochValid || p.jammedAdoptedEpoch != 0)
                throw new Exception("role/session switch leaked jammedStaleEpochValid");
            p.HandleJammedState(MakeStatePacket(1, 9, 1));
            if (p.appliedCount != 4 || p.jammedAdoptedEpoch != 1)
                throw new Exception("new host floor1 epoch=1 was blocked after role/session reset");

            Console.WriteLine("HOTFIX_1_BUG041 PASS checks=6");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case1_Bug041' $case1Code)

    # ------------------------------------------------------------------
    # CASE 2: BUG-021 (ReferenceComparer, per-item try/catch in objects & IList, real throwing IList<T>, ClearCompatExploderVfx rescan, Unity pseudo-null)
    # ------------------------------------------------------------------
    $compatMembers = @(
        (Read-Member 'EtgMultiplayerCompatExploderVfx.cs' 'CompatExploderReferenceComparer'),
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
using System.Collections;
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
    public class Object
    {
        public string name = "";
        public bool IsNativeDestroyed;
        public static void Destroy(Object o, float t) { }
        public static bool operator ==(Object a, Object b)
        {
            bool aNull = object.ReferenceEquals(a, null) || a.IsNativeDestroyed;
            bool bNull = object.ReferenceEquals(b, null) || b.IsNativeDestroyed;
            return aNull && bNull ? true : object.ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object o) { return object.ReferenceEquals(this, o); }
        public override int GetHashCode() { return 0; }
    }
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

namespace EtgMultiplayer
{
    public enum CoreDamageTypes { None = 0 }
    public sealed class ExplosionData { public UnityEngine.GameObject effect; }
    public sealed class ExplosionDebrisLauncher { public void Launch() { } public void Launch(UnityEngine.Vector2 n) { } }
    public class PickupObject : UnityEngine.Component { }
    public sealed class ThrowingPickup : PickupObject
    {
        public static int GetterThrows;
        public override UnityEngine.GameObject gameObject { get { GetterThrows++; throw new InvalidOperationException("broken pickup"); } }
    }
    public sealed class TrapEqualityHolder
    {
        public static int EqualsCalls, HashCalls;
        public ExplosionData data = new ExplosionData { effect = new UnityEngine.GameObject("FxTrap") };
        public override bool Equals(object o) { EqualsCalls++; throw new InvalidOperationException("Equals trap"); }
        public override int GetHashCode() { HashCalls++; throw new InvalidOperationException("Hash trap"); }
    }
    public sealed class PickupWithExploder : PickupObject
    {
        public ExplosionData data;
        public TrapEqualityHolder trap;
    }
    public sealed class ExploderHolder { public ExplosionData data; }
    public sealed class ThrowingList<T> : IList<T>, System.Collections.IList
    {
        public static int ElementThrowCount;
        private readonly T[] items;
        public ThrowingList(params T[] items) { this.items = items; }
        public int Count { get { return items.Length; } }
        public bool IsReadOnly { get { return true; } }
        public bool IsFixedSize { get { return true; } }
        public bool IsSynchronized { get { return false; } }
        public object SyncRoot { get { return this; } }
        public T this[int index]
        {
            get { if (index == 0) { ElementThrowCount++; throw new InvalidOperationException("elem0 throws"); } return items[index]; }
            set { }
        }
        object System.Collections.IList.this[int index]
        {
            get { if (index == 0) { ElementThrowCount++; throw new InvalidOperationException("elem0 throws"); } return items[index]; }
            set { }
        }
        public int IndexOf(T item) { return -1; }
        public void Insert(int index, T item) { }
        public void RemoveAt(int index) { }
        public void Add(T item) { }
        public void Clear() { }
        public bool Contains(T item) { return false; }
        public void CopyTo(T[] array, int arrayIndex) { }
        public bool Remove(T item) { return false; }
        public IEnumerator<T> GetEnumerator() { yield break; }
        IEnumerator IEnumerable.GetEnumerator() { yield break; }
        public int Add(object value) { return 0; }
        public bool Contains(object value) { return false; }
        public int IndexOf(object value) { return -1; }
        public void Insert(int index, object value) { }
        public void Remove(object value) { }
        public void CopyTo(Array array, int index) { }
    }
    public sealed class SharedSettingsPrefab : UnityEngine.Object
    {
        public ExplosionData DefaultExplosionData = new ExplosionData { effect = new UnityEngine.GameObject("DefaultBomb") };
        public ExplosionData DefaultSmallExplosionData;
        public ThrowingList<ExploderHolder> holderList;
        public List<ExplosionData> dynamicList = new List<ExplosionData>();
    }
    public sealed class PickupObjectDatabase
    {
        public static PickupObjectDatabase Instance = new PickupObjectDatabase();
        public static bool HasInstance { get { return Instance != null; } }
        public List<PickupObject> Objects = new List<PickupObject>();
    }
    public sealed class DungeonStub { public SharedSettingsPrefab sharedSettingsPrefab = new SharedSettingsPrefab(); }
    public sealed class GameManager
    {
        public static GameManager Instance = new GameManager();
        public static bool HasInstance { get { return Instance != null; } }
        public DungeonStub Dungeon = new DungeonStub();
    }
    public static class WireProtocol { public const uint Magic = 0x4D475445; }
    public sealed class Peer { public byte assignedSlot = 1; }
    public static class SpawnManager
    {
        public static readonly List<string> Spawned = new List<string>();
        public static UnityEngine.GameObject SpawnVFX(UnityEngine.GameObject p, UnityEngine.Vector3 pos, UnityEngine.Quaternion q)
        { Spawned.Add(p != null ? p.name : "null"); return new UnityEngine.GameObject("fx"); }
    }
    public static class AkSoundEngine { public static void PostEvent(string e, UnityEngine.GameObject g) { } }
    public enum CompatVfxEventOwner : byte { Host = 0, Remote = 1 }
    public enum CompatExploderSuppressReason : byte { None = 0 }
    public static class CompatExploderVfxWire
    {
        public const byte Message = 0x3D, FlagRotateToNormal = 1, FlagPlayDefaultSfx = 2;
        public struct Frame { public byte OwnerSlot, Flags; public uint Sequence, EffectHash; public float X, Y, NormalX, NormalY; }
        public static uint HashEffectName(string s) { unchecked { uint h = 2166136261u; for (int i = 0; i < s.Length; i++) { h ^= s[i]; h *= 16777619u; } return h == 0u ? 1u : h; } }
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
            try
            {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            SharedSettingsPrefab ss = GameManager.Instance.Dungeon.sharedSettingsPrefab;
            // Element 0 throws, Element 1 succeeds -> verifies IList per-item try/catch actually fired AND did not abort!
            ss.holderList = new ThrowingList<ExploderHolder>(
                new ExploderHolder { data = new ExplosionData { effect = new UnityEngine.GameObject("Skipped0") } },
                new ExploderHolder { data = new ExplosionData { effect = new UnityEngine.GameObject("FxList1") } });
            ss.dynamicList.Add(new ExplosionData { effect = new UnityEngine.GameObject("FxSharedA") });

            // Pickup index 0 throws on .gameObject AND another has TrapEqualityHolder (must NOT invoke GetHashCode/Equals!)
            // Pickup index 2 still gets indexed after index 0 throws!
            PickupObjectDatabase.Instance.Objects.Add(new ThrowingPickup());
            PickupObjectDatabase.Instance.Objects.Add(new PickupWithExploder
            {
                trap = new TrapEqualityHolder(),
                data = new ExplosionData { effect = new UnityEngine.GameObject("FxAfterBadPickup") }
            });

            Peer peer = new Peer { assignedSlot = 1 };
            byte[] pktUnknown = new byte[8]; pktUnknown[0] = 1; Buffer.BlockCopy(BitConverter.GetBytes(999u), 0, pktUnknown, 4, 4);
            p.HandleCompatExploderVfxUplink(pktUnknown, peer);

            if (ThrowingList<ExploderHolder>.ElementThrowCount != 1)
                throw new Exception("expected ThrowingList element[0] throw to actually trigger once, got " + ThrowingList<ExploderHolder>.ElementThrowCount);
            if (TrapEqualityHolder.EqualsCalls != 0 || TrapEqualityHolder.HashCalls != 0)
                throw new Exception("ReferenceComparer failed: invoked custom Equals/GetHashCode");
            if (!p.compatExploderEffectPrefabs.ContainsKey(CompatExploderVfxWire.HashEffectName("FxList1"))
                || !p.compatExploderEffectPrefabs.ContainsKey(CompatExploderVfxWire.HashEffectName("FxAfterBadPickup"))
                || !p.compatExploderEffectPrefabs.ContainsKey(CompatExploderVfxWire.HashEffectName("FxTrap")))
                throw new Exception("per-item exception aborted indexing of subsequent valid items/elements");
            if (p.broadcasts != 1 || SpawnManager.Spawned[0] != "DefaultBomb")
                throw new Exception("uplink broadcast or default bomb fallback broken");

            // 2nd unknown hash must NOT re-scan sharedSettingsPrefab (neither FxList1 re-inserted nor ElementThrowCount increased)
            p.compatExploderEffectPrefabs.Clear();
            byte[] pktUnknown2 = new byte[8]; pktUnknown2[0] = 2; Buffer.BlockCopy(BitConverter.GetBytes(888u), 0, pktUnknown2, 4, 4);
            p.HandleCompatExploderVfxUplink(pktUnknown2, peer);
            if (ThrowingList<ExploderHolder>.ElementThrowCount != 1 || p.compatExploderEffectPrefabs.Count != 0)
                throw new Exception("cached sharedSettingsPrefab was re-scanned on 2nd unknown hash");

            // ClearCompatExploderVfx resets cached sharedSettingsPrefab so next unknown hash re-scans it
            p.ClearCompatExploderVfx();
            byte[] pktUnknown3 = new byte[8]; pktUnknown3[0] = 3; Buffer.BlockCopy(BitConverter.GetBytes(777u), 0, pktUnknown3, 4, 4);
            p.HandleCompatExploderVfxUplink(pktUnknown3, peer);
            if (ThrowingList<ExploderHolder>.ElementThrowCount != 2 || !p.compatExploderEffectPrefabs.ContainsKey(CompatExploderVfxWire.HashEffectName("FxSharedA")))
                throw new Exception("ClearCompatExploderVfx did not allow re-scanning sharedSettingsPrefab");

            // Pseudo-null Unity sharedSettingsPrefab is NOT cached/pinned
            SharedSettingsPrefab dead = new SharedSettingsPrefab { IsNativeDestroyed = true };
            GameManager.Instance.Dungeon.sharedSettingsPrefab = dead;
            p.ClearCompatExploderVfx();
            p.EnsureCompatExploderPrefabsIndexed();
            if (p.compatExploderIndexedSharedSettings != null)
                throw new Exception("Unity pseudo-null sharedSettingsPrefab was cached");

            Console.WriteLine("HOTFIX_2_BUG021 PASS checks=6");
            return 0;
            }
            catch (Exception ex) { Console.WriteLine("ERR: " + ex.Message); return 1; }
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case2_Bug021' $case2Code)

    # ------------------------------------------------------------------
    # CASE 3: BUG-027 (full TeardownPunchout parity fallback + per-step isolation + LogBoth)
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
public class HealthHaver { public bool IsVulnerable; }
public class PunchoutPlayerController { public UnityEngine.GameObject gameObject = new UnityEngine.GameObject(); }
public class PlayerController
{
    public readonly List<string> cleared = new List<string>();
    public HealthHaver healthHaver = new HealthHaver();
    public bool SuppressEffectUpdates = true, IsOnFire = true;
    public float CurrentFireMeterValue = 5f, CurrentPoisonMeterValue = 3f;
    public void ClearInputOverride(string n) { cleared.Add(n); }
}
public class Minimap { public static Minimap Instance = new Minimap(); public static bool HasInstance { get { return Instance != null; } } public bool TemporarilyPreventMinimap = true; }
public class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public static bool HasInstance { get { return Instance != null; } }
    public void ShowCoreUI(string r) { throw new InvalidOperationException("ui already destroyed"); }
    public void ToggleLowerPanels(bool v, bool p, string r) { }
}
public class CameraController
{
    public bool ManualControl = true, LockToRoom = true;
    public float ZoomScale = 1.6f;
    public void SetManualControl(bool m, bool l) { ManualControl = m; }
    public void SetZoomScaleImmediate(float z) { ZoomScale = z; }
}
public class DungeonMusicController { public int Ended; public void EndBossMusic() { Ended++; } }
public static class BraveTime { public static readonly List<UnityEngine.GameObject> Cleared = new List<UnityEngine.GameObject>(); public static void ClearMultiplier(UnityEngine.GameObject g) { Cleared.Add(g); } }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer = new PlayerController();
    public PlayerController[] AllPlayers;
    public CameraController MainCameraController = new CameraController();
    public DungeonMusicController DungeonMusicController = new DungeonMusicController();
}
public class PunchoutAIActor { public int NumKeysDropped = 3; public List<int> DroppedRewardIds = new List<int> { 1 }; }
public class PunchoutController
{
    public PunchoutAIActor Opponent = new PunchoutAIActor();
    public PunchoutPlayerController Player = new PunchoutPlayerController();
    public UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
    private void TeardownPunchout() { throw new InvalidOperationException("inner scene destroyed"); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly MethodInfo PunchoutTeardownMethod = typeof(PunchoutController).GetMethod("TeardownPunchout", BindingFlags.Instance | BindingFlags.NonPublic);
        private PunchoutController parallelPunchoutLocal;
        public readonly List<string> Logs = new List<string>();
        private void LogBoth(string m) { Logs.Add(m); }
        private void SetPunchoutClientUiHidden(bool h) { }
        private void ReleasePunchoutCamera() { }
$punchoutClear

        public static int Main()
        {
            PlayerController p1 = GameManager.Instance.PrimaryPlayer;
            PlayerController p2 = new PlayerController();
            GameManager.Instance.AllPlayers = new[] { p1, p2 };
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            PunchoutController ctrl = new PunchoutController();
            p.parallelPunchoutLocal = ctrl;

            // Teardown throws TargetInvocationException AND GameUIRoot throws inside fallback; remaining steps must all succeed!
            p.ClearParallelPunchoutLocalInstance();
            if (p.Logs.Count == 0 || !p.Logs[0].Contains("inner scene destroyed"))
                throw new Exception("did not log inner teardown exception");
            if (Minimap.Instance.TemporarilyPreventMinimap)
                throw new Exception("did not clear TemporarilyPreventMinimap");
            CameraController cam = GameManager.Instance.MainCameraController;
            if (cam.ManualControl || cam.LockToRoom || Math.Abs(cam.ZoomScale - 1f) > 0.001f)
                throw new Exception("did not restore MainCameraController lock/zoom");
            if (!p1.cleared.Contains("punchout") || !p2.cleared.Contains("punchout")
                || !p1.healthHaver.IsVulnerable || !p2.healthHaver.IsVulnerable
                || p2.SuppressEffectUpdates || p2.IsOnFire || p2.CurrentFireMeterValue != 0f || p2.CurrentPoisonMeterValue != 0f)
                throw new Exception("did not restore all players states/input overrides");
            if (GameManager.Instance.DungeonMusicController.Ended != 1)
                throw new Exception("did not call EndBossMusic");
            if (!BraveTime.Cleared.Contains(ctrl.Player.gameObject))
                throw new Exception("did not call BraveTime.ClearMultiplier");
            if (!UnityEngine.Object.Destroyed.Contains(ctrl.gameObject) || p.parallelPunchoutLocal != null)
                throw new Exception("did not destroy punchout gameObject or clear handle");

            Console.WriteLine("HOTFIX_3_BUG027 PASS checks=7");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case3_Bug027' $case3Code)

    # ------------------------------------------------------------------
    # CASE 4: BUG-038 (TableRageScopeState + active guard + single DoEffect patch)
    # ------------------------------------------------------------------
    $trScope = Read-Member 'EtgMultiplayerTableRage.cs' 'TableRageScopeState'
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
$trScope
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
            TableRageScopeState s1, s2;
            if (!TableDoEffectPrefix(item, outer, out s1) || !s1.active) throw new Exception("outer own flip rejected");
            if (TableDoEffectPrefix(item, remote, out s2) || s2.active) throw new Exception("nested remote flip should be rejected with active=false");
            TableRageSourceFinalizer(s2);
            if (!ReferenceEquals(p.tableRageSource, outer))
                throw new Exception("rejected nested flip clobbered outer tableRageSource");
            // Simulate another mod's prefix throwing BEFORE TableDoEffectPrefix -> default(TableRageScopeState) with active=false!
            TableRageSourceFinalizer(default(TableRageScopeState));
            if (!ReferenceEquals(p.tableRageSource, outer))
                throw new Exception("default(TableRageScopeState) finalizer cleared outer tableRageSource");
            TableRageSourceFinalizer(s1);
            if (p.tableRageSource != null)
                throw new Exception("outer finalizer did not restore tableRageSource");

            Console.WriteLine("HOTFIX_4_BUG038 PASS checks=4");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case4_Bug038' $case4Code)

    # ------------------------------------------------------------------
    # CASE 5: BUG-044 (no DestroyAllGuns on empty/unresolvable guns; post-add RecalculateStats before ammo clamp; CurrentGun switch)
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
public class PickupObject { public int PickupObjectId; public UnityEngine.GameObject gameObject = new UnityEngine.GameObject(); }
public class Gun : PickupObject
{
    public bool InfiniteAmmo;
    public int ammo, BaseMaxAmmo = 100;
    public float SynergyMultiplier = 1f;
    public int AdjustedMaxAmmo { get { return (int)(BaseMaxAmmo * SynergyMultiplier); } }
}
public static class PickupObjectDatabase
{
    public static readonly Dictionary<int, PickupObject> Map = new Dictionary<int, PickupObject>();
    public static PickupObject GetById(int id) { PickupObject p; return Map.TryGetValue(id, out p) ? p : null; }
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
        bool hasA = false, hasB = false;
        foreach (Gun g in p.inventory.AllGuns) { if (g.PickupObjectId == 9) hasA = true; if (g.PickupObjectId == 10) hasB = true; }
        float mult = (hasA && hasB) ? 2f : 1f;
        foreach (Gun g in p.inventory.AllGuns) g.SynergyMultiplier = mult;
    }
}
public class GunInventory
{
    public readonly List<Gun> AllGuns = new List<Gun>();
    public int DestroyAllCount;
    public Gun CurrentGun = new Gun { PickupObjectId = 1 };
    public void DestroyAllGuns() { DestroyAllCount++; AllGuns.Clear(); CurrentGun = null; }
    public Gun AddGunToInventory(Gun prefab, bool makeActive)
    {
        Gun copy = new Gun { PickupObjectId = prefab.PickupObjectId, BaseMaxAmmo = prefab.BaseMaxAmmo };
        AllGuns.Add(copy);
        if (AllGuns.Count == 1 || makeActive) CurrentGun = copy;
        return copy;
    }
    public void ChangeGun(int amt, bool newGun = false, bool overrideGunLock = false)
    {
        int cur = AllGuns.IndexOf(CurrentGun);
        int next = ((cur < 0 ? 0 : cur) + amt) % AllGuns.Count;
        if (next < 0) next += AllGuns.Count;
        CurrentGun = AllGuns[next];
    }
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
            PickupObjectDatabase.Map[1] = new PickupObject { PickupObjectId = 1 };
            PickupObjectDatabase.Map[9] = new Gun { PickupObjectId = 9, BaseMaxAmmo = 100 };
            PickupObjectDatabase.Map[10] = new Gun { PickupObjectId = 10, BaseMaxAmmo = 100 };

            // 1) Snapshot with only unresolvable gun IDs must NOT call DestroyAllGuns (no soft-lock!)
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            PreArkLoadoutSnapshot badSnap = new PreArkLoadoutSnapshot();
            badSnap.guns.Add(new SavedGunEntry { pickupId = 9999, ammo = 10 });
            p.preArkLoadoutSnapshot = badSnap;
            PlayerController pc0 = new PlayerController();
            pc0.inventory.AllGuns.Add(pc0.inventory.CurrentGun);
            p.RestorePreArkLoadoutSnapshot(pc0);
            if (pc0.inventory.DestroyAllCount != 0 || pc0.inventory.CurrentGun == null)
                throw new Exception("unresolvable snapshot destroyed existing guns");

            // 2) Cross-gun synergy (Gun 9 + Gun 10 raises AdjustedMaxAmmo from 100 to 200 AFTER both added)
            PreArkLoadoutSnapshot snap = new PreArkLoadoutSnapshot { currentGunPickupId = 9 };
            snap.passiveIds.Add(1);
            snap.guns.Add(new SavedGunEntry { pickupId = 9, ammo = 150 });
            snap.guns.Add(new SavedGunEntry { pickupId = 10, ammo = 80 });
            p.preArkLoadoutSnapshot = snap;
            p.preArkLoadoutClearedByPriorPast = true;
            PlayerController pc = new PlayerController();
            p.RestorePreArkLoadoutSnapshot(pc);
            if (LootEngine.GunNullDuringGiveCount != 0 || pc.stats.GunNullDuringRecalcCount != 0)
                throw new Exception("CurrentGun became null during passive restore or RecalculateStats");
            if (pc.inventory.AllGuns[0].ammo != 150)
                throw new Exception("cross-gun synergy ammo prematurely clamped to 100, got " + pc.inventory.AllGuns[0].ammo);
            if (pc.inventory.CurrentGun == null || pc.inventory.CurrentGun.PickupObjectId != 9)
                throw new Exception("CurrentGun not preserved at snap.currentGunPickupId");

            Console.WriteLine("HOTFIX_5_BUG044 PASS checks=4");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case5_Bug044' $case5Code)

    # ------------------------------------------------------------------
    # CASE 6: BUG-011 (real C# 5 compiled tests for BeginGunSoulWorldRecovery / PrepareGunSoulPlayer / RebindSteamClientForReconnect / MapTeleport gates)
    # ------------------------------------------------------------------
    $case6Members = @(
        (Read-Member 'EtgMultiplayerMapTeleport.cs' 'MapTeleportAttemptPrefix'),
        (Read-Member 'EtgMultiplayerMapTeleport.cs' 'ExecuteMapTeleport'),
        (Read-Member 'EtgMultiplayerMapTeleport.cs' 'ResetMapTeleportPending'),
        (Read-Member 'EtgMultiplayerReconnect.cs' 'ResetCurrentClientForReconnect'),
        (Read-Member 'EtgMultiplayerReconnect.cs' 'RebindSteamClientForReconnect'),
        (Read-Member 'EtgMultiplayerGunSoulReset.cs' 'PrepareGunSoulPlayer'),
        (Read-Member 'EtgMultiplayerGunSoulReset.cs' 'RunGunSoulWorld'),
        (Read-Member 'EtgMultiplayerGunSoulWorldRecovery.cs' 'BeginGunSoulWorldRecovery')
    ) -join "`n"
    $case6Code = @"
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

public class RoomHandler { public bool RevealedOnMap = true, TeleportersActive = true, CompletelyPreventLeaving; public string GetRoomName() { return "r"; } }
public class Minimap { public static Minimap Instance = new Minimap(); public bool PreventAllTeleports; }
public class GameUIRoot { public static GameUIRoot Instance = new GameUIRoot(); public bool DisplayingConversationBar; }
public class MinimapUIController { }
public class Pixelator { public static Pixelator Instance = new Pixelator(); public void FadeToBlack(float d, bool a) { } }
public enum PlayerInputState { AllInput, NoInput }
public class DungeonData { }
public class Dungeon { public DungeonData data = new DungeonData(); public IEnumerator HandleDarkSoulsReset_CR(PlayerController p, bool a, int b) { yield break; } }
public class PlayerController
{
    public RoomHandler CurrentRoom = new RoomHandler();
    public PlayerInputState CurrentInputState = PlayerInputState.AllInput;
    public int TeleportCalls;
    public void AttemptTeleportToRoom(RoomHandler target) { TeleportCalls++; }
    public void ContinueDarkSoulResetCoop() { }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public bool IsLoadingLevel, InTutorial, PreventPausing;
    public PlayerController PrimaryPlayer = new PlayerController();
    public PlayerController[] AllPlayers;
    public Dungeon Dungeon = new Dungeon();
    public void ForceUnpause() { }
}

namespace EtgMultiplayer
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type t, string name) { return t.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static); }
    }
    public enum TransportKind { Udp, Steam }
    public enum SteamBackendKind { LegacyP2P, Sockets }
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public PeerHandle(int id) { this.id = id; }
        public bool IsValid { get { return id != 0; } }
        public bool Equals(PeerHandle o) { return id == o.id; }
        public override bool Equals(object o) { return o is PeerHandle && Equals((PeerHandle)o); }
        public override int GetHashCode() { return id; }
    }
    public static class GunSoulResetWire
    {
        public struct Frame { public uint sequence; public byte phase, selected, members, deaths; public ulong participant; }
    }
    public sealed class GunSoulResetPlan
    {
        public GunSoulResetWire.Frame frame;
        public bool worldStarted, running, localDone, localReady;
        public readonly Dictionary<int, byte> receipts = new Dictionary<int, byte>();
    }
    public sealed class GunSoulRecoveryRevival
    {
        public PlayerController player; public DungeonData data; public byte deaths; public int floor; public uint epoch; public uint sequence;
    }
    public sealed class SteamTransportStub
    {
        public bool IsPeerConnected(PeerHandle p) { return p.IsValid; }
        public bool TryGetSteamId(PeerHandle p, out ulong h) { h = 777UL; return true; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private enum LinkState { Idle, Listening, Connecting, Connected }
        private const float PeerTimeout = 8f;
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient = true, sessionStarted = true, HasManualPeer = true, recoveryRuntimeEnabled = true;
        private bool clientBossIntro, localDowned, personalPauseActive, hasRosterRevision, ClientRecoveryBlocked;
        private bool gunSoulWorldRecovering, gunSoulWorldRecoveryReady;
        private object gunSoulWorldEnd, gunSoulOnlineRevival, pendingGunSoulBonfire;
        private PlayerController cookieRevivingPlayer;
        private float gunSoulWorldRequestAt, gunSoulSendAt, sinceLastRx, helloTimer;
        private uint gunSoulWorldOnlineStartSequence, gunSoulCompletedSequence;
        private int myFloor = 3, localGunSoulCursedMaximum;
        private byte mySlot = 1;
        private LinkState link = LinkState.Connected;
        private string linkError = "";
        private TransportKind activeTransportKind = TransportKind.Steam;
        private ulong steamSocketsBoundHost = 777UL, participantId = 1UL;
        private uint sessionEpoch = 1;
        private Guid admissionAttemptId;
        private PeerHandle manualPeer = new PeerHandle(1), steamSocketsBoundPeer = new PeerHandle(1);
        private SteamTransportStub steamSocketsTransport = new SteamTransportStub();
        private GunSoulResetPlan gunSoulReset;
        private GunSoulRecoveryRevival gunSoulRecoveryRevival, startingGunSoulRecoveryRevival;
        private IEnumerator gunSoulRoutine;
        private readonly List<uint> gunSoulWorldAppliedPlans = new List<uint>();
        private readonly HashSet<int> coopSignals = new HashSet<int>();
        private readonly List<int> pendingDrillRoomEvents = new List<int>();
        private readonly Dictionary<int, object> peers = new Dictionary<int, object>();
        private readonly Dictionary<int, object> remotePlayers = new Dictionary<int, object>();
        private object clientRecoveryHandshake;

        private uint mapTeleportPendingTxn;
        private RoomHandler mapTeleportPendingRoom;
        private int mapTeleportPendingFloor, mapTeleportPendingAttempts;
        private float mapTeleportPendingNextAt;
        private int mapTeleportVisitedRefused, mapTeleportExecuted;
        public int requestCount;

        private SteamBackendKind SelectedSteamBackendKind() { return SteamBackendKind.Sockets; }
        private void LogBoth(string m) { }
        private static bool ConsumeMinimapDockTeleportSuppression() { return false; }
        private static RoomHandler CurrentMapTeleportTarget(MinimapUIController ui) { return new RoomHandler(); }
        private void RequestMapTeleport(RoomHandler t) { requestCount++; mapTeleportPendingTxn = 42u; mapTeleportPendingRoom = t; mapTeleportPendingFloor = myFloor; }
        private void FlushRecoveryWrites() { }
        private void SetManualPeer(PeerHandle p) { manualPeer = p; HasManualPeer = p.IsValid; }
        private void DropDeferredPacketsFrom(PeerHandle p) { }
        private void StopCoroutine(IEnumerator r) { }
        private void ProtectForRecovery() { }
        private void ResetRatMazeRecoveryBaseline() { }
        private void ClearBossRevival() { }
        private void ClearChestRevival() { }
        private void ClearCookieRevival() { }
        private void SetCoopChestMode(bool b) { }
        private void ClearHeroSacrifice() { }
        private void CancelLocalClone() { }
        private void ClearBossAssemblies() { }
        private void ClearPastScene() { }
        private void ClearPingSnapshot() { }
        private void ClearPlayerShotState() { }
        private void ClearCoopPastDuel() { }
        private void ClearSuperhotClock() { }
        private void ClearNetworkChallengeRooms() { }
        private void ClearRoomChallengePlaceables() { }
        private void ClearGhostCorpses() { }
        private void EndPersonalBook() { }
        private void HandoffPersonalPause() { }
        private void RemoveRemotePlayer(int s) { remotePlayers.Remove(s); }
        private void ClearGhosts() { }
        private void ResetMidRunJoinState() { }
        private void RecoverCoopPitFall(PlayerController p) { }
        private void RestoreCoopStatusLayer(PlayerController p) { }
        private void ClearGunSoulRecoveryRevival() { gunSoulRecoveryRevival = null; }
        private SteamBackendKind ActiveSteam() { return SelectedSteamBackendKind(); }
        private readonly List<int> pendingEnemyHits = new List<int>();
$case6Members

        private void SeedPending() { mapTeleportPendingTxn = 99u; mapTeleportPendingRoom = new RoomHandler(); mapTeleportPendingFloor = myFloor; }

        public static int Main()
        {
            GameManager.Instance.AllPlayers = new[] { GameManager.Instance.PrimaryPlayer };
            EtgMultiplayerPlugin p = Instance = new EtgMultiplayerPlugin();
            RoomHandler room = new RoomHandler();
            MinimapUIController ui = new MinimapUIController();

            // 1) All 4 reset/recovery paths clear pending teleport
            p.SeedPending();
            p.BeginGunSoulWorldRecovery();
            if (p.mapTeleportPendingTxn != 0u || p.mapTeleportPendingRoom != null)
                throw new Exception("BeginGunSoulWorldRecovery failed to clear pending teleport");
            p.gunSoulWorldRecovering = false;

            p.SeedPending();
            p.gunSoulReset = new GunSoulResetPlan { frame = new GunSoulResetWire.Frame { sequence = 1, selected = 0 } };
            p.PrepareGunSoulPlayer();
            if (p.mapTeleportPendingTxn != 0u || p.mapTeleportPendingRoom != null)
                throw new Exception("PrepareGunSoulPlayer failed to clear pending teleport");
            IEnumerator r = p.RunGunSoulWorld();
            p.SeedPending();
            while (r.MoveNext()) { }
            if (p.mapTeleportPendingTxn != 0u || p.mapTeleportPendingRoom != null)
                throw new Exception("RunGunSoulWorld failed to clear pending teleport");
            p.gunSoulReset = null;

            p.SeedPending();
            p.ResetCurrentClientForReconnect();
            if (p.mapTeleportPendingTxn != 0u || p.mapTeleportPendingRoom != null)
                throw new Exception("ResetCurrentClientForReconnect failed to clear pending teleport");

            p.SeedPending();
            p.recoveryRuntimeEnabled = false;
            p.link = LinkState.Connected;
            if (!p.RebindSteamClientForReconnect(new PeerHandle(2), 777UL) || p.mapTeleportPendingTxn != 0u)
                throw new Exception("RebindSteamClientForReconnect (!recovery) failed to clear pending teleport");

            // 2) Blocked gates reject both MapTeleportAttemptPrefix and ExecuteMapTeleport
            p.link = LinkState.Connected; p.mySlot = 1; p.ClientRecoveryBlocked = false; p.gunSoulReset = null; p.gunSoulWorldRecovering = false;
            p.link = LinkState.Connecting;
            MapTeleportAttemptPrefix(ui); p.ExecuteMapTeleport(room);
            p.link = LinkState.Connected; p.mySlot = 0;
            MapTeleportAttemptPrefix(ui); p.ExecuteMapTeleport(room);
            p.mySlot = 1; p.ClientRecoveryBlocked = true;
            MapTeleportAttemptPrefix(ui); p.ExecuteMapTeleport(room);
            p.ClientRecoveryBlocked = false; p.gunSoulReset = new GunSoulResetPlan();
            MapTeleportAttemptPrefix(ui); p.ExecuteMapTeleport(room);
            p.gunSoulReset = null; p.gunSoulWorldRecovering = true;
            MapTeleportAttemptPrefix(ui); p.ExecuteMapTeleport(room);
            if (p.requestCount != 0 || GameManager.Instance.PrimaryPlayer.TeleportCalls != 0)
                throw new Exception("blocked reconnect/gunsoul states leaked teleport request or execution");

            // 3) Connected client with valid slot & no blocks succeeds
            p.gunSoulWorldRecovering = false;
            MapTeleportAttemptPrefix(ui);
            p.ExecuteMapTeleport(room);
            if (p.requestCount != 1 || GameManager.Instance.PrimaryPlayer.TeleportCalls != 1)
                throw new Exception("healthy connected client was blocked from teleporting");

            Console.WriteLine("HOTFIX_6_BUG011 PASS checks=6");
            return 0;
        }
    }
}
"@
    Write-Output (Invoke-CSharpCase 'Case6_Bug011' $case6Code)

    # ------------------------------------------------------------------
    # CASE 7: BUG-012 & BUG-033 (parent walk under shared container + __runOriginal + reloadScenePending* clear)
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
    public class Transform
    {
        public Transform parent;
        public Transform root { get { Transform r = this; while (r.parent != null) r = r.parent; return r; } }
    }
    public class GameObject { public Transform transform; public object GetComponent(Type t) { return null; } }
}
public class Gun { }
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
        private Gun reloadScenePendingGun;
        private byte reloadScenePendingBits;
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

            // 1. IsShadowAudioEmitter walks parent under shared SpawnManager.Projectiles container!
            Transform sharedContainer = new Transform(); // NOT a shadow root!
            Transform shadowProj = new Transform { parent = sharedContainer };
            Transform projChild = new Transform { parent = shadowProj };
            Transform projGrandchild = new Transform { parent = projChild };
            shadowEntityTransforms.Add(shadowProj);
            if (!IsShadowAudioEmitter(new GameObject { transform = projGrandchild }))
                throw new Exception("IsShadowAudioEmitter missed grandchild of shadow projectile under shared container");

            // Non-shadow sibling under same sharedContainer must NOT be suppressed
            Transform realProjChild = new Transform { parent = new Transform { parent = sharedContainer } };
            if (IsShadowAudioEmitter(new GameObject { transform = realProjChild }))
                throw new Exception("IsShadowAudioEmitter falsely matched real sibling under sharedContainer");

            // 2. EnemyScriptAudioPrefix respects __runOriginal
            object[] args = new object[] { "Play_ENM_test", new GameObject { transform = new Transform() } };
            EnemyScriptAudioPrefix(args, false);
            if (p.audioCaptures != 0) throw new Exception("EnemyScriptAudioPrefix captured when __runOriginal == false");
            EnemyScriptAudioPrefix(args, true);
            if (p.audioCaptures != 1) throw new Exception("EnemyScriptAudioPrefix missed when __runOriginal == true");

            // 3. DisposeAllRemoteGunVisuals clears gunVfxEvents, secondaryGunVfxEvents, gunVfxOverrideAddress, reloadScenePendingGun, reloadScenePendingBits
            p.gunVfxEvents.Enqueue(1);
            p.secondaryGunVfxEvents.Enqueue(2);
            p.gunVfxOverrideAddress = 123u;
            p.reloadScenePendingGun = new Gun();
            p.reloadScenePendingBits = 3;
            p.DisposeAllRemoteGunVisuals("floor-clear");
            if (p.gunVfxEvents.Count != 0 || p.secondaryGunVfxEvents.Count != 0 || p.gunVfxOverrideAddress != 0u
                || p.reloadScenePendingGun != null || p.reloadScenePendingBits != 0)
                throw new Exception("DisposeAllRemoteGunVisuals left stale local gun/reload VFX state");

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
