#requires -Version 7.0
param(
    [string]$Out = '',
    [string]$ParserDirectory = $PSHOME
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $Out) {
    $Out = Join-Path $env:TEMP ('groupA-adversarial-fixes-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
}
if (Test-Path -LiteralPath $Out) { throw "Output directory already exists: $Out" }
$null = New-Item -ItemType Directory -Path $Out

foreach ($dll in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $ParserDirectory $dll)
}

function Extract-Members([string]$FilePath, [string[]]$Names) {
    $text = [IO.File]::ReadAllText($FilePath)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $out = [Collections.Generic.List[string]]::new()
    foreach ($name in $Names) {
        $nodes = @($root.DescendantNodes() | Where-Object {
            if ($_.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { return $false }
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Expected exactly 1 member '$name' in $FilePath, found $($nodes.Count)" }
        $out.Add($text.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
    }
    return $out -join "`n"
}

$projPath = Join-Path $project 'src/EtgMultiplayerProjectiles.cs'
$poolPath = Join-Path $project 'src/EtgMultiplayerProjectilePooling.cs'
$reflPath = Join-Path $project 'src/EtgMultiplayerProjectileReflectionNative.cs'

$projMembers = Extract-Members $projPath @(
    'PreparedHideState', 'preparedHidePool', 'preparedHideStates',
    'preparedProjectiles', 'preparedProjectileIds',
    'remoteProjectiles', 'remoteProjectileIds', 'removedProjectileIds',
    'hostProjectileIds', 'watchedProjectiles',
    'scratchProjectileRenderers', 'scratchProjectileColliders', 'scratchProjectileRigidbodies',
    'ApplyPreparedHide', 'RestorePreparedHideColliders', 'RestorePreparedHideRenderers',
    'ReturnPreparedHideState', 'AbandonPreparedHideState', 'RestorePreparedDestroyedState',
    'OnNetworkProjectileDestroyed'
)

$poolMembers = Extract-Members $poolPath @(
    'pooledDisabledComponents', 'PooledCollisionIgnoreEntry', 'pooledCollisionIgnoreDeltas',
    'AddTrackedCollisionLayerIgnoreOverride', 'RestorePooledCollisionIgnoreDeltas',
    'PooledVisualBaseline', 'pooledVisualBaselines', 'CapturePooledVisualBaseline', 'RestorePooledVisualBaseline',
    'BeginDisabledComponentTracking', 'RestoreReusedComponentState',
    'ForgetPooledProjectileState', 'ClearPooledProjectileState'
)

$reflMembers = Extract-Members $reflPath @(
    'clientReflectionSeenProjects', 'spawningRemoteProjectileReplica',
    'RememberClientReflectionProjection', 'ForgetClientReflectionBirth'
)

$productCs = @"
using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
$projMembers
$poolMembers
$reflMembers
    }
}
"@

$harnessCs = @'
using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public static readonly Vector2 zero = new Vector2();
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public static class Time { public static float unscaledTime = 1f; }
    public class Object { }
    public class Component : Object { }
    public class Behaviour : Component { public bool enabled = true; }
    public class MonoBehaviour : Behaviour
    {
        public GameObject gameObject = new GameObject();
        public void GetComponentsInChildren<T>(bool inactive, List<T> result) where T : class
        {
            gameObject.GetComponentsInChildren(inactive, result);
        }
    }
    public class Renderer : Behaviour { }
    public class Collider : Behaviour { }
    public sealed class Rigidbody2D : Component { public bool simulated = true; }
    public sealed class GameObject : Object
    {
        public readonly List<object> components = new List<object>();
        public void GetComponentsInChildren<T>(bool inactive, List<T> result) where T : class
        {
            result.Clear();
            for (int i = 0; i < components.Count; i++)
            {
                T item = components[i] as T;
                if (item != null) result.Add(item);
            }
        }
    }
}

public sealed class PixelCollider
{
    public int CollisionLayerIgnoreOverride;
}

public sealed class SpeculativeRigidbody : UnityEngine.MonoBehaviour
{
    public UnityEngine.Vector2 Velocity;
    public List<PixelCollider> PixelColliders = new List<PixelCollider>();
    public int fallbackMask;
    public void AddCollisionLayerIgnoreOverride(int mask)
    {
        fallbackMask |= mask;
        for (int i = 0; i < PixelColliders.Count; i++)
            if (PixelColliders[i] != null) PixelColliders[i].CollisionLayerIgnoreOverride |= mask;
    }
}

public enum CoreDamageTypes { None = 0 }
public sealed class tk2dBaseSprite
{
    public UnityEngine.Vector3 scale = new UnityEngine.Vector3(1f, 1f, 1f);
    public bool FlipX;
    public bool FlipY;
}
public sealed class Projectile : UnityEngine.MonoBehaviour
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public bool collidesWithPlayer = true;
    public bool IsReflectedBySword;
    public CoreDamageTypes damageTypes;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public event Action<Projectile> OnDestruction;
    public void UpdateCollisionMask() { }
    public void TriggerNativeDestruction()
    {
        if (OnDestruction != null) OnDestruction(this);
    }
}

public sealed class AuxBehaviour : UnityEngine.MonoBehaviour { }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NetworkProjectile
        {
            public uint id;
            public uint birthGroupKey;
            public byte terminalEffects;
            public Projectile projectile;
        }
        private sealed class ClientReflectionPending
        {
            public Endpoint endpoint;
            public sealed class Endpoint { public void Close() { } }
        }
        private sealed class BirthLedgerStub
        {
            public int failedCalls;
            public uint lastFailedId;
            public void NotePrepareFailed(uint key, uint id, float now) { failedCalls++; lastFailedId = id; }
        }

        private readonly List<ClientReflectionPending> clientReflectionPending = new List<ClientReflectionPending>();
        private readonly HashSet<uint> localProjectileContacts = new HashSet<uint>();
        private readonly BirthLedgerStub birthGroupLedger = new BirthLedgerStub();
        private bool IsClient = true;
        private bool visualOnlyReplicas;
        private long birthGroupPrepareFailures;
        private int retireMeduziArcCalls;
        private int stopPresentationCalls;
        private bool lastStopSkipArcCleanup;

        private static void ForgetShadowProjectile(Projectile p) { }
        private void RetireHostProjectileReflection(Projectile p, bool releaseLease = true) { }
        private void ForgetLocalPlayerShot(Projectile p, bool capture = true) { }
        private void QueueProjectileContact(uint id, bool killedEarly) { }
        private void RetireMineFlayerTrail(uint id) { }
        private void RemoveHostProjectile(uint id) { }
        private void RetireClientReflectionExecution(Projectile p) { }
        private void RetireMeduziArc(uint id, Projectile p) { retireMeduziArcCalls++; }
        private void StopRemoteProjectilePresentation(Projectile p, bool terminal, byte effects, bool skipArcCleanup = false)
        {
            stopPresentationCalls++;
            lastStopSkipArcCleanup = skipArcCleanup;
        }

        private static int checks, failures;
        private static void Check(bool cond, string name)
        {
            checks++;
            if (cond) Console.WriteLine("PASS " + name);
            else { failures++; Console.WriteLine("FAIL " + name); }
        }

        public static int Main()
        {
            TestP0_1_SingleColliderDeltaPreservesPrefabBits();
            TestP0_1_MultiColliderDeltaAndForgetClear();
            TestP0_2_PreparedEarlyNativeDestructionRestoresWithoutEnablingRigidbody();
            TestP0_2_DefaultAbandonStillRestoresRigidbody();
            TestP1_6_ForgetClientReflectionBirthScopeGuard();
            Console.WriteLine("GROUPA_ADVERSARIAL checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }

        private static void TestP0_1_SingleColliderDeltaPreservesPrefabBits()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Projectile proj = new Projectile();
            PixelCollider c0 = new PixelCollider { CollisionLayerIgnoreOverride = (1 << 1) | (1 << 7) };
            proj.specRigidbody.PixelColliders.Add(c0);

            int replicaMask = (1 << 1) | (1 << 2) | (1 << 3) | (1 << 4);
            p.AddTrackedCollisionLayerIgnoreOverride(proj, replicaMask);
            Check(c0.CollisionLayerIgnoreOverride == ((1 << 1) | (1 << 2) | (1 << 3) | (1 << 4) | (1 << 7)),
                "p0_1-single-collider-applies-all-replica-bits");

            // Second call adds one more bit (1 << 5) while bit 2 is already set.
            p.AddTrackedCollisionLayerIgnoreOverride(proj, (1 << 2) | (1 << 5));
            Check(c0.CollisionLayerIgnoreOverride == ((1 << 1) | (1 << 2) | (1 << 3) | (1 << 4) | (1 << 5) | (1 << 7)),
                "p0_1-single-collider-accumulates-additional-bits");

            p.RestoreReusedComponentState(proj);
            Check(c0.CollisionLayerIgnoreOverride == ((1 << 1) | (1 << 7)),
                "p0_1-single-collider-restore-preserves-prefab-bits-and-clears-only-delta");
            Check(!p.pooledCollisionIgnoreDeltas.ContainsKey(proj),
                "p0_1-single-collider-restore-clears-tracking-entry");
        }

        private static void TestP0_1_MultiColliderDeltaAndForgetClear()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Projectile proj = new Projectile();
            PixelCollider c0 = new PixelCollider { CollisionLayerIgnoreOverride = (1 << 1) };
            PixelCollider c1 = new PixelCollider { CollisionLayerIgnoreOverride = (1 << 3) };
            proj.specRigidbody.PixelColliders.Add(c0);
            proj.specRigidbody.PixelColliders.Add(c1);

            int mask = (1 << 1) | (1 << 2) | (1 << 3) | (1 << 4);
            p.AddTrackedCollisionLayerIgnoreOverride(proj, mask);
            p.RestoreReusedComponentState(proj);
            Check(c0.CollisionLayerIgnoreOverride == (1 << 1) && c1.CollisionLayerIgnoreOverride == (1 << 3),
                "p0_1-multi-collider-restores-each-collider-independently");

            // ForgetPooledProjectileState drops tracking without touching colliders.
            p.AddTrackedCollisionLayerIgnoreOverride(proj, mask);
            p.ForgetPooledProjectileState(proj);
            Check(!p.pooledCollisionIgnoreDeltas.ContainsKey(proj), "p0_1-forget-removes-delta-entry");
            p.RestoreReusedComponentState(proj);
            Check(c0.CollisionLayerIgnoreOverride == mask, "p0_1-forget-prevents-subsequent-restore");

            // ClearPooledProjectileState clears all entries.
            p.AddTrackedCollisionLayerIgnoreOverride(proj, (1 << 6));
            p.ClearPooledProjectileState();
            Check(p.pooledCollisionIgnoreDeltas.Count == 0, "p0_1-clear-empties-delta-table");
        }

        private static void TestP0_2_PreparedEarlyNativeDestructionRestoresWithoutEnablingRigidbody()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Projectile proj = new Projectile();
            PixelCollider c0 = new PixelCollider { CollisionLayerIgnoreOverride = (1 << 1) };
            proj.specRigidbody.PixelColliders.Add(c0);
            UnityEngine.Renderer r = new UnityEngine.Renderer { enabled = true };
            UnityEngine.Collider col = new UnityEngine.Collider { enabled = true };
            UnityEngine.Rigidbody2D rb2d = new UnityEngine.Rigidbody2D { simulated = true };
            AuxBehaviour aux = new AuxBehaviour { enabled = true };
            proj.gameObject.components.Add(r);
            proj.gameObject.components.Add(col);
            proj.gameObject.components.Add(rb2d);
            proj.gameObject.components.Add(aux);

            NetworkProjectile state = new NetworkProjectile { id = 501, birthGroupKey = 9, projectile = proj };
            p.preparedProjectiles[501] = state;
            p.preparedProjectileIds[proj] = 501;
            p.watchedProjectiles.Add(proj);
            proj.OnDestruction += p.OnNetworkProjectileDestroyed;

            List<UnityEngine.MonoBehaviour> tracked = p.BeginDisabledComponentTracking(proj);
            aux.enabled = false;
            tracked.Add(aux);
            p.AddTrackedCollisionLayerIgnoreOverride(proj, (1 << 1) | (1 << 2));
            p.ApplyPreparedHide(state, proj, proj.gameObject);

            Check(!r.enabled && !col.enabled && !rb2d.simulated && !proj.specRigidbody.enabled && !proj.enabled,
                "p0_2-prepared-hide-disables-components");

            // Native destruction during prepared stage
            proj.TriggerNativeDestruction();

            Check(!p.preparedProjectileIds.ContainsKey(proj) && !p.preparedProjectiles.ContainsKey(501)
                && !p.preparedHideStates.ContainsKey(501),
                "p0_2-prepared-maps-cleared-on-native-destroy");
            Check(p.preparedHidePool.Count == 1, "p0_2-prepared-hide-state-returned-to-pool");
            Check(!p.removedProjectileIds.Contains(501) && p.birthGroupPrepareFailures == 1
                && p.birthGroupLedger.failedCalls == 1 && p.birthGroupLedger.lastFailedId == 501,
                "p0_2-no-tombstone-and-ledger-notified");
            Check(r.enabled && col.enabled && rb2d.simulated && proj.enabled && aux.enabled,
                "p0_2-renderers-colliders-bodies-projectile-and-tracked-behaviours-restored");
            Check(!proj.specRigidbody.enabled,
                "p0_2-specRigidbody-remains-disabled-on-native-destroy");
            Check(c0.CollisionLayerIgnoreOverride == (1 << 1) && !p.pooledCollisionIgnoreDeltas.ContainsKey(proj),
                "p0_2-collision-ignore-delta-restored-and-cleared");
            Check(p.retireMeduziArcCalls == 1 && p.stopPresentationCalls == 1 && p.lastStopSkipArcCleanup,
                "p0_2-retire-meduzi-and-stop-presentation-called-with-skipArcCleanup");
        }

        private static void TestP0_2_DefaultAbandonStillRestoresRigidbody()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Projectile proj = new Projectile();
            NetworkProjectile state = new NetworkProjectile { id = 502, projectile = proj };
            p.ApplyPreparedHide(state, proj, proj.gameObject);
            Check(!proj.specRigidbody.enabled, "p0_2-default-abandon-precondition-rb-disabled");
            p.AbandonPreparedHideState(502, proj);
            Check(proj.specRigidbody.enabled, "p0_2-default-abandon-restores-rb-enabled");
        }

        private static void TestP1_6_ForgetClientReflectionBirthScopeGuard()
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Projectile proj = new Projectile();
            p.RememberClientReflectionProjection(proj, 77);
            p.removedProjectileIds.Add(77);

            // 1. Inside replica spawn scope: must NOT forget.
            p.spawningRemoteProjectileReplica = 1;
            p.ForgetClientReflectionBirth(proj);
            Check(p.clientReflectionSeenProjects.ContainsKey(proj),
                "p1_6-does-not-forget-during-replica-spawn-scope");
            p.spawningRemoteProjectileReplica = 0;

            // 2. Parked in preparedProjectileIds: must NOT forget.
            p.preparedProjectileIds[proj] = 88;
            p.ForgetClientReflectionBirth(proj);
            Check(p.clientReflectionSeenProjects.ContainsKey(proj),
                "p1_6-does-not-forget-while-in-preparedProjectileIds");
            p.preparedProjectileIds.Remove(proj);

            // 3. Bound in remoteProjectileIds: must NOT forget.
            p.remoteProjectileIds[proj] = 77;
            p.ForgetClientReflectionBirth(proj);
            Check(p.clientReflectionSeenProjects.ContainsKey(proj),
                "p1_6-does-not-forget-while-live-in-remoteProjectileIds");
            p.remoteProjectileIds.Remove(proj);

            // 4. Outside replica spawn and no live/prepared binding, even though removedProjectileIds contains 77:
            //    MUST forget so local reuse regains native reflection!
            p.ForgetClientReflectionBirth(proj);
            Check(!p.clientReflectionSeenProjects.ContainsKey(proj),
                "p1_6-forgets-retired-projection-on-local-reuse-despite-removedProjectileIds");
        }
    }
}
'@

$prodFile = Join-Path $Out 'ProductSlice.cs'
$harnessFile = Join-Path $Out 'Harness.cs'
$exeFile = Join-Path $Out 'groupA_tests.exe'
[IO.File]::WriteAllText($prodFile, $productCs, [Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText($harnessFile, $harnessCs, [Text.UTF8Encoding]::new($false))

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$compileOut = & $csc /nologo /utf8output /warn:0 /langversion:5 /optimize+ "/out:$exeFile" $prodFile $harnessFile 2>&1
if ($LASTEXITCODE -ne 0) {
    $compileOut | Write-Output
    throw "Compilation failed with exit $LASTEXITCODE"
}
& $exeFile
$testExit = $LASTEXITCODE
Remove-Item -LiteralPath $Out -Recurse -Force -ErrorAction SilentlyContinue
if ($testExit -ne 0) { throw "Group A adversarial tests failed with exit $testExit" }
exit 0
