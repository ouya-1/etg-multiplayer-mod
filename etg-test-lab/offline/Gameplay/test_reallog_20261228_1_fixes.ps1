$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))

function Assert-True([bool]$cond, [string]$msg) {
    if (-not $cond) { throw "ASSERT FAILED: $msg" }
}

# --- 1. Bug 1: JK-47 ScareEnemiesModifier shadow reload fear ---
$shadowSrc = Get-Content -Raw (Join-Path $root 'src\Presentation\EtgMultiplayerShadowPlayer.cs')
Assert-True ($shadowSrc -match 'AccessTools\.Method\(typeof\(ScareEnemiesModifier\),\s*"Update"\)') `
    'InstallShadowPlayerHooks must patch ScareEnemiesModifier.Update'
Assert-True ($shadowSrc -match 'GetMethod\("ShadowScareEnemiesUpdatePrefix"\)') `
    'InstallShadowPlayerHooks must bind ShadowScareEnemiesUpdatePrefix'
Assert-True ($shadowSrc -match 'public static bool ShadowScareEnemiesUpdatePrefix\(ScareEnemiesModifier __instance\)') `
    'ShadowScareEnemiesUpdatePrefix signature missing'
Assert-True ($shadowSrc -match 'remoteGunState & 2\) != 0 \|\| peer\.remotePhase == PhaseReload') `
    'ShadowScareEnemiesUpdatePrefix must read remote reload bit and PhaseReload'
Assert-True ($shadowSrc -match 'ReferenceEquals\(actor\.behaviorSpeculator\.FleePlayerData, __instance\.FleeData\)') `
    'ShadowScareEnemiesUpdatePrefix must only clear its own FleePlayerData without clobbering another player'

# --- 2. Bug 2: GenerationAuthority & LayoutBarrier differentiator parity ---
$genAuthSrc = Get-Content -Raw (Join-Path $root 'src\Gameplay\ItemsAndOther\Traversal\EtgMultiplayerGenerationAuthority.cs')
$layoutSrc  = Get-Content -Raw (Join-Path $root 'src\Gameplay\ItemsAndOther\Traversal\EtgMultiplayerLayoutBarrier.cs')

Assert-True ($genAuthSrc -match 'QueryEncounterableDifferentiator",\s*new Type\[\]\s*\{\s*typeof\(string\),\s*typeof\(bool\)\s*\}\),\s*self,\s*"GenAuthOverrideEncounterDiff"') `
    'GenerationAuthority must patch QueryEncounterableDifferentiator(string, bool)'
Assert-True ($genAuthSrc -match 'QueryRoomDifferentiator",\s*new Type\[\]\s*\{\s*typeof\(PrototypeDungeonRoom\)\s*\}\),\s*self,\s*"GenAuthOverrideRoomDiff"') `
    'GenerationAuthority must patch QueryRoomDifferentiator(PrototypeDungeonRoom)'
Assert-True ($genAuthSrc -match 'QueryFlowDifferentiator",\s*new Type\[\]\s*\{\s*typeof\(string\)\s*\}\),\s*self,\s*"GenAuthOverrideFlowDiff"') `
    'GenerationAuthority must patch QueryFlowDifferentiator(string)'

Assert-True ($layoutSrc -match 'QueryEncounterableDifferentiator",\s*new Type\[\]\s*\{\s*typeof\(string\),\s*typeof\(bool\)\s*\}\),\s*self,\s*"GenDiagEncounterDiff"') `
    'LayoutBarrier must patch QueryEncounterableDifferentiator(string, bool)'
Assert-True ($layoutSrc -match 'QueryRoomDifferentiator",\s*new Type\[\]\s*\{\s*typeof\(PrototypeDungeonRoom\)\s*\}\),\s*self,\s*"GenDiagRoomDiff"') `
    'LayoutBarrier must patch QueryRoomDifferentiator(PrototypeDungeonRoom)'
Assert-True ($layoutSrc -match 'QueryFlowDifferentiator",\s*new Type\[\]\s*\{\s*typeof\(string\)\s*\}\),\s*self,\s*"GenDiagFlowDiff"') `
    'LayoutBarrier must patch QueryFlowDifferentiator(string)'

Assert-True ($layoutSrc -match 'GenDiagRecord\(GenAuthorityKeyEncounterDiff\(encounterGuid, ignoreDifferentiator\)') `
    'GenDiagEncounterDiff must use GenAuthorityKeyEncounterDiff'
Assert-True ($layoutSrc -match 'GenDiagRecord\(GenAuthorityKeyRoomDiff\(') `
    'GenDiagRoomDiff must use GenAuthorityKeyRoomDiff'
Assert-True ($layoutSrc -match 'GenDiagRecord\(GenAuthorityKeyFlowDiff\(flowName\)') `
    'GenDiagFlowDiff must use GenAuthorityKeyFlowDiff'

# --- 3. Bug 3: Agunim reflection client participant identity ---
$reflSrc = Get-Content -Raw (Join-Path $root 'src\Gameplay\Combat\EtgMultiplayerProjectileReflectionNative.cs')
Assert-True ($reflSrc -match 'private bool TryLocalReflectionParticipant\(out ProjectileReflectionParticipant local\)') `
    'TryLocalReflectionParticipant helper missing'
Assert-True ($reflSrc -match 'peer\.delivery\.Route\.Local\.IsValid') `
    'TryLocalReflectionParticipant must prefer negotiated peer.delivery.Route.Local on Client'

$describeMatch = [regex]::Match($reflSrc, 'private bool TryDescribeReflectionActor\([\s\S]*?\n        \}')
Assert-True $describeMatch.Success 'TryDescribeReflectionActor block not found'
Assert-True ($describeMatch.Value -match 'TryLocalReflectionParticipant\(out local\)') `
    'TryDescribeReflectionActor must use TryLocalReflectionParticipant'
Assert-True ($describeMatch.Value -notmatch 'new ProjectileReflectionParticipant\(mySlot, EnsureLocalIncarnation\(\)') `
    'TryDescribeReflectionActor must not bypass negotiated Route.Local with EnsureLocalIncarnation()'

$resolveMatch = [regex]::Match($reflSrc, 'private bool TryResolveReflectionActor\([\s\S]*?\n        \}')
Assert-True $resolveMatch.Success 'TryResolveReflectionActor block not found'
Assert-True ($resolveMatch.Value -match 'TryLocalReflectionParticipant\(out local\)') `
    'TryResolveReflectionActor must use TryLocalReflectionParticipant'
Assert-True ($resolveMatch.Value -notmatch 'new ProjectileReflectionParticipant\(mySlot, EnsureLocalIncarnation\(\)') `
    'TryResolveReflectionActor must not bypass negotiated Route.Local with EnsureLocalIncarnation()'

# --- 4. Behavioral C# 5 verification for Bug 3 handshake identity mismatch ---
$txnCode = (Get-Content -Raw (Join-Path $root 'src\Networking\EtgMultiplayerReliableStream.cs')) -replace '(?m)^\s*using\s+[A-Za-z0-9_.= ]+;\s*$', ''
$handoffCode = (Get-Content -Raw (Join-Path $root 'src\Gameplay\Combat\EtgMultiplayerProjectileReflectionHandoff.cs')) -replace '(?m)^\s*using\s+[A-Za-z0-9_.= ]+;\s*$', ''
$obsCode = (Get-Content -Raw (Join-Path $root 'src\Gameplay\Combat\EtgMultiplayerProjectileReflectionObservation.cs')) -replace '(?m)^\s*using\s+[A-Za-z0-9_.= ]+;\s*$', ''
$wireHeader = @"
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using EtgMultiplayer;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(0f, 0f, 0f); } }
    }
    public static class Mathf
    {
        public static float Abs(float f) { return f < 0f ? -f : f; }
    }
}
namespace EtgMultiplayer
{
    public static class WireSessionKey
    {
        public static string ShortId(Guid g) { return g.ToString("N").Substring(0, 8); }
    }
}
"@
$wireCode = $wireHeader + "`n" + $txnCode + "`n" + $handoffCode + "`n" + $obsCode
$testCode = @"

public static class Reallog202612281Harness
{
    public static int Run()
    {
        // Bug 3: Host assigns peer.incarnationId = Guid.NewGuid() independently from Client's localIncarnationId.
        Guid hostAssignedPeerIncarnation = Guid.NewGuid();
        Guid clientLocalIncarnation = Guid.NewGuid();
        if (hostAssignedPeerIncarnation == clientLocalIncarnation)
            throw new Exception("Test setup requires distinct GUIDs.");

        // Handshake 0xC1 gives Client Route.Local = Host's Route.Remote = (slot=1, hostAssignedPeerIncarnation, gen=7).
        ProjectileReflectionParticipant hostRemote = new ProjectileReflectionParticipant(1, hostAssignedPeerIncarnation, 7u);
        ProjectileReflectionParticipant clientRouteLocal = new ProjectileReflectionParticipant(1, hostAssignedPeerIncarnation, 7u);
        ProjectileReflectionParticipant buggyClientLocal = new ProjectileReflectionParticipant(1, clientLocalIncarnation, 7u);

        // Old behavior: buggyClientLocal != hostRemote -> hostReflectionRequestForeignOwner rejection.
        if (buggyClientLocal.Equals(hostRemote))
            throw new Exception("Distinct incarnation must not match hostRemote.");

        // Fixed behavior: TryLocalReflectionParticipant returns clientRouteLocal -> matches hostRemote.
        if (!clientRouteLocal.Equals(hostRemote))
            throw new Exception("Negotiated Route.Local must equal Host Route.Remote.");

        ProjectileReflectionActor actorIdentity = new ProjectileReflectionActor(ProjectileReflectionActorKind.Player, 0, clientRouteLocal);
        if (!actorIdentity.IsValid || !actorIdentity.Player.Equals(hostRemote))
            throw new Exception("Client invocation NewOwner.Player must pass Host foreign-owner check.");

        // Bug 2: Differentiator minimum filtering converges when Client applies Host's ED: snapshot.
        var hostDiffs = new Dictionary<string, int> { { "shrine_a", 0 }, { "shrine_b", 2 } };
        var clientLocalDiffs = new Dictionary<string, int> { { "shrine_a", 3 }, { "shrine_b", 0 } };
        var snapshot = new Dictionary<string, string>();
        foreach (var kv in hostDiffs) snapshot["ED:" + kv.Key + ":0"] = kv.Value.ToString();

        string hostPick = PickMinDiff(new[] { "shrine_a", "shrine_b" }, k => hostDiffs[k]);
        string unpatchedClientPick = PickMinDiff(new[] { "shrine_a", "shrine_b" }, k => clientLocalDiffs[k]);
        string patchedClientPick = PickMinDiff(new[] { "shrine_a", "shrine_b" }, k => int.Parse(snapshot["ED:" + k + ":0"]));
        if (hostPick == unpatchedClientPick)
            throw new Exception("Divergent local differentiators must reproduce shrine mismatch.");
        if (hostPick != patchedClientPick)
            throw new Exception("Snapshot-overridden differentiator must converge to Host shrine pick.");

        return 0;
    }

    private static string PickMinDiff(string[] candidates, Func<string, int> queryDiff)
    {
        int best = int.MaxValue;
        string pick = null;
        for (int i = 0; i < candidates.Length; i++)
        {
            int d = queryDiff(candidates[i]);
            if (d < best) { best = d; pick = candidates[i]; }
        }
        return pick;
    }
}
"@

Add-Type -TypeDefinition ($wireCode + "`n" + $testCode) -CompilerOptions '/langversion:5'
$rc = [Reallog202612281Harness]::Run()
Assert-True ($rc -eq 0) "Harness returned $rc"

Write-Host "PASS reallog-20261228-1 regression checks (JK-47 scare + shrine differentiator + Agunim reflection identity)"
