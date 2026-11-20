$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\mimic-beam-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputDirectory = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputDirectory -Force
$names = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerBossChildrenWire.cs', 'EtgMultiplayerProjectileWire.cs',
    'EtgMultiplayerEnemyLaserWire.cs', 'EtgMultiplayerMimicBeamWire.cs', 'EtgMultiplayerMimicBeam.cs', 'EtgMultiplayerMod.cs',
    'EtgMultiplayerWorld.cs', 'EtgMultiplayerTransportPolicy.cs')
$paths = @($names | ForEach-Object { Join-Path $project ('src\' + $_) }) + @(
    (Join-Path $PSScriptRoot 'MimicBeamWireTests.cs'),
    (Join-Path $PSScriptRoot 'MimicBeamRealApi.cs'),
    (Join-Path $PSScriptRoot 'MimicBeamRuntimeTests.cs'),
    (Join-Path $PSScriptRoot 'MimicBeamNativeCapacityTests.cs'), $PSCommandPath) + @(
    'decompiled\BraveUtility.cs', 'decompiled\tk2dTiledSprite.cs', 'decompiled\tk2dSpriteGeomGen.cs'
    | ForEach-Object { Join-Path $project $_ })
$manifest = foreach ($path in $paths) {
    $snapshot = Join-Path $inputDirectory (Split-Path -Leaf $path)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [pscustomobject]@{ source = $path; snapshot = $snapshot; sha256 = (Get-FileHash -LiteralPath $snapshot).Hash }
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$common = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerEnemyLaserWire.cs', 'EtgMultiplayerMimicBeamWire.cs')
function Native-Section([string]$file, [string]$start, [string]$end) {
    $text = [IO.File]::ReadAllText((Join-Path $inputDirectory $file))
    if ([regex]::Matches($text, [regex]::Escape($start)).Count -ne 1) { throw "Native start is not unique: $file" }
    $first = $text.IndexOf($start, [StringComparison]::Ordinal)
    $last = $text.IndexOf($end, $first + $start.Length, [StringComparison]::Ordinal)
    if ($last -lt 0) { throw "Native end is absent: $file" }
    $text.Substring($first, $last - $first)
}
$resize = Native-Section 'BraveUtility.cs' 'public static int SmartListResizer(' 'public static void EnableEmission('
$allocate = Native-Section 'tk2dTiledSprite.cs' 'int num = numVertices;' 'int num3 = 0;'
$indices = Native-Section 'tk2dSpriteGeomGen.cs' 'public static void SetTiledSpriteIndices(' 'public static void SetBoxMeshData('
$nativeSource = @"
using UnityEngine;
public static class BraveUtility { $resize }
public partial class NativeBeamCapacity {
    public void Resize(int numVertices, int numIndices) { $allocate }
}
public static partial class tk2dSpriteGeomGen { $indices }
"@
$nativePath = Join-Path $inputDirectory 'MimicBeamExtractedNativeCapacity.cs'
[IO.File]::WriteAllText($nativePath, $nativeSource)
$nativeHash = (Get-FileHash -LiteralPath $nativePath).Hash
function Invoke-MimicBeamSuite([string]$suite, [string]$label, [string]$replacementName = '', [string]$replacementPath = '') {
    $files = $common + @(if ($suite -eq 'wire') { 'MimicBeamWireTests.cs' } else {
        'EtgMultiplayerBossChildrenWire.cs'; 'EtgMultiplayerMimicBeam.cs'; 'MimicBeamRuntimeTests.cs'
        'MimicBeamNativeCapacityTests.cs'; 'MimicBeamExtractedNativeCapacity.cs'
    })
    $sources = @($files | ForEach-Object {
        if ($_ -eq $replacementName) { $replacementPath } else { Join-Path $inputDirectory $_ }
    })
    $exe = Join-Path $run ($label + '.exe')
    & $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" @sources 2>&1 |
        Tee-Object -FilePath (Join-Path $run ($label + '-compile.log')) | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Mimic beam $label compilation failed (not a caught mutation): $run" }
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $code = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run ($label + '.log')) -Encoding utf8
    [pscustomobject]@{ exit = $code; output = $output }
}
$baseline = @{}
foreach ($suite in @('wire', 'runtime')) {
    $result = Invoke-MimicBeamSuite $suite $suite
    $result.output | Write-Output
    if ($result.exit -ne 0) { throw "Mimic beam $suite regression failed: $run" }
    $summary = @($result.output | Where-Object { $_ -match "^Mimic beam $suite`: (\d+) checks, 0 failures\.$" })
    if ($summary.Count -ne 1) { throw "Missing $suite result summary" }
    $null = $summary[0] -match '(\d+) checks'
    $baseline[$suite] = [int]$Matches[1]
}
$managed = Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed'
$references = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll',
    'UnityEngine.PhysicsModule.dll', 'UnityEngine.Physics2DModule.dll') |
    ForEach-Object { '-r:' + (Join-Path $managed $_) }
$references += '-r:' + (Join-Path (Split-Path -Parent $project) 'BepInEx\core\0Harmony.dll')
$apiManifest = @($references | ForEach-Object {
    $path = $_.Substring(3)
    [pscustomobject]@{ source=$path; sha256=(Get-FileHash -LiteralPath $path).Hash }
})
$apiManifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'api-manifest.json') -Encoding utf8
$realSources = $common + @('EtgMultiplayerBossChildrenWire.cs', 'EtgMultiplayerMimicBeam.cs', 'MimicBeamRealApi.cs')
& $compiler -noconfig -nologo -utf8output -nostdlib+ -langversion:5 -target:library "-out:$run\real-engine-api.dll" `
    @references @($realSources | ForEach-Object { Join-Path $inputDirectory $_ }) 2>&1 |
    Tee-Object -FilePath (Join-Path $run 'real-engine-api-compile.log') | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Mimic beam real engine API compilation failed: $run" }
Write-Output 'REAL-ENGINE-API-COMPILE PASS nativeUnityExecution=False'
# The shared integration points (Mod.cs hook install / frame tick / cleanup / world
# dispatch / validator, World.cs upstream whitelist, TransportPolicy audited row) are
# coordinator-owned: this lane never edits them. The hunks below are the exact strings
# handed to the coordinator. When they are present they must be well-formed; until the
# coordinator injects them this gate requires every integration point.
# the standalone lane. Feature-detached regressions are still caught because the wire
# and runtime suites compile the real codec and complete runtime source.
$main = [IO.File]::ReadAllText((Join-Path $inputDirectory 'EtgMultiplayerMod.cs'))
$world = [IO.File]::ReadAllText((Join-Path $inputDirectory 'EtgMultiplayerWorld.cs'))
$policy = [IO.File]::ReadAllText((Join-Path $inputDirectory 'EtgMultiplayerTransportPolicy.cs'))
$wiring = @(
    @('hook installation', 'InstallMimicBeamHooks(h);', $main),
    @('frame tick', 'TickMimicBeams(dt);', $main),
    @('floor cleanup', 'ClearMimicBeams();', $main),
    @('terminal cleanup', 'DropMimicBeam(id);', $main),
    @('world dispatch', 'else if (type == MimicBeamWire.Message) { if (IsClient) HandleMimicBeam(data); }', $main),
    @('strict validator', 'case MimicBeamWire.Message:', $main),
    @('world whitelist', '|| type == MimicBeamWire.Message', $world),
    @('audited state delivery', 'Row(0xBA, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited)', $policy)
)
$wiringResults = foreach ($check in $wiring) {
    [pscustomobject]@{ name = $check[0]; present = $check[2].Contains($check[1]) }
}
$missing = @($wiringResults | Where-Object { -not $_.present })
if ($missing.Count -eq 0) { Write-Output "Mimic beam integration: $($wiring.Count) wiring checks present." }
else { throw "Mimic beam integration incomplete: $($missing.name -join ', ')" }
$lf = [string][char]10
$mutations = @(
    # --- wire codec: single-fragment envelope + validation ---
    @{ Name='msg-id-collision'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='public const byte Message = 0xBA;'; After='public const byte Message = 0xB0;';
       Expected='FAIL beam owns a distinct message id' },
    @{ Name='zero-sequence-accepted'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (frame == null || frame.Sequence == 0) return false;'; After='if (frame == null) return false;';
       RemoveIngress=$true;
       Expected='FAIL zero sequence rejected' },
    @{ Name='visible-without-collection'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if ((frame.Flags & Visible) != 0 && frame.Collection == 0) return false;'; After='';
       Expected='FAIL visible frame needs a collection' },
    @{ Name='wrong-chunk-count-accepted'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (chunks != expectedChunks) return false;'; After=';';
       Expected='FAIL wrong chunk count rejected' },
    @{ Name='revision-accepted'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       RemoveIngress=$true;
       Before=(@('|| data[4] != Message || data[6] != revision) return false;',
                 '            byte chunks = data[7];') -join $lf);
       After=(@('|| data[4] != Message) return false;',
                '            byte chunks = data[7];') -join $lf);
       Expected='FAIL wrong revision rejected' },
    @{ Name='trailing-bytes-accepted'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       RemoveIngress=$true;
       Before=(@('if (data.Length != HeaderSize + vertexCount * VertexSize + indexCount * IndexSize) return false;',
                 '            value.Vertices = new MimicBeamVertex[totalVertices]; value.Indices = new ushort[totalIndices];') -join $lf);
       After=(@('if (data.Length < HeaderSize + vertexCount * VertexSize + indexCount * IndexSize) return false;',
                '            value.Vertices = new MimicBeamVertex[totalVertices]; value.Indices = new ushort[totalIndices];') -join $lf);
       Expected='FAIL trailing byte rejected' },
    @{ Name='magic-unchecked'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       RemoveIngress=$true;
       Before=(@('|| BitConverter.ToUInt32(data, 0) != WireProtocol.Magic',
                 '                || data[4] != Message || data[6] != revision) return false;',
                 '            byte chunks = data[7];') -join $lf);
       After=(@('                || data[4] != Message || data[6] != revision) return false;',
                '            byte chunks = data[7];') -join $lf);
       Expected='FAIL bad magic 0' },
    @{ Name='unknown-flags-accepted'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (frame == null || (frame.Flags & ~15) != 0) return false;'; After='if (frame == null) return false;';
       Expected='FAIL unknown flags rejected' },
    @{ Name='origin-unbounded'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (!Finite(frame.X, 4096f) || !Finite(frame.Y, 4096f) || !Finite(frame.Z, 4096f)) return false;'; After='if (false) return false;';
       Expected='FAIL excessive world origin rejected' },
    @{ Name='negative-radius-accepted'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (!Finite(frame.Radius, 16384f) || frame.Radius < 0f) return false;'; After='if (!Finite(frame.Radius, 16384f)) return false;';
       Expected='FAIL negative radius rejected' },
    @{ Name='layer-out-of-range-accepted'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (frame.Layer > 31 || !Finite(frame.SortingOrder, 32768f) || frame.SortingOrder > 32767f) return false;'; After='if (!Finite(frame.SortingOrder, 32768f) || frame.SortingOrder > 32767f) return false;';
       Expected='FAIL layer out of range rejected' },
    # --- wire replay ledger ---
    @{ Name='duplicate-refresh'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (unchecked((int)(sequence - previous.Sequence)) <= 0) return false;'; After='if (unchecked((int)(sequence - previous.Sequence)) < 0) return false;';
       Expected='FAIL duplicate sample rejected' },
    @{ Name='tombstone-admitted'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (!ValidFrame(frame) || tombstoned || float.IsNaN(now)'; After='if (!ValidFrame(frame) || float.IsNaN(now)';
       Expected='FAIL tombstone packet not stored' },
    @{ Name='replay-unbounded'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='else if (frames.Count >= MaxTracked) return false;'; After='';
       Expected='FAIL ledger overflow rejected' },
    @{ Name='lost-stop-sticky'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='&& now - receivedAt <= StaleAfter;'; After=';';
       Expected='FAIL lost cease expires beam' },
    @{ Name='stop-visible'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='&& (frame.Flags & Visible) != 0'; After='&& true';
       Expected='FAIL cease frame never draws' },
    # --- runtime host capture ---
    @{ Name='client-captures'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='!sessionStarted || !CanCreateEnemyDummies() || IsClient || !hosting'; After='!sessionStarted || !CanCreateEnemyDummies() || !hosting';
       Expected='FAIL client cannot capture host beams' },
    @{ Name='old-floor-sampled'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (floor != hostFloorCounter) return;'; After='if (false) return;';
       Expected='FAIL cached shooter cannot sample an old floor' },
    @{ Name='guid-unchecked'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='bool alive = HasCapturedEnemyBeam(actor) && actor.CompanionOwner == null';
       After='bool alive = actor.CompanionOwner == null';
       Expected='FAIL non-mimic beam not observed' },
    @{ Name='companion-beamed'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='bool alive = HasCapturedEnemyBeam(actor) && actor.CompanionOwner == null';
       After='bool alive = HasCapturedEnemyBeam(actor)';
       Expected='FAIL companion beam not observed as enemy' },
    @{ Name='renderer-disabled'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='bool visible = alive && renderer != null && renderer.enabled && mesh != null'; After='bool visible = alive && renderer != null && mesh != null';
       Expected='FAIL native beam off edge immediate' },
    @{ Name='sequence-not-stamped'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before=(@('frame.Sequence = NextMimicBeamSequence();',
                 '            host.sequence = frame.Sequence;',
                 '            host.hasSignature = true;') -join $lf);
       After=(@('frame.Sequence = 0;',
                '            host.sequence = frame.Sequence;',
                '            host.hasSignature = true;') -join $lf);
       Expected='FAIL first host beam sampled for mimic zero' },
    @{ Name='observation-native-fires'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='plugin.ObserveMimicBeam(__instance);'; After='plugin.ObserveMimicBeam(__instance); __instance.StartFiringLaser(0f);';
       Expected='FAIL observation never starts native beam firing' },
    # --- runtime client view ---
    @{ Name='tombstone-view-draws'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='IsEnemyTombstoned(pair.Key), present && state.visible && !state.gunHidden'; After='false, present && state.visible && !state.gunHidden';
       Expected='FAIL tombstone suppresses an already stored frame' },
    @{ Name='gunhidden-draws'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='present && state.visible && !state.gunHidden'; After='present && state.visible';
       Expected='FAIL hidden actor cannot draw beam' },
    @{ Name='replica-moves-beam'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='pivot.position = new Vector3(frame.X, frame.Y, frame.Z);'; After='pivot.position = new Vector3(0f, 0f, 0f); if (false) pivot.position = new Vector3(frame.X, frame.Y, frame.Z);';
       Expected='FAIL view sits at the captured world pivot not the actor' },
    @{ Name='view-guid-unchecked'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before=(@('&& HasCapturedEnemyBeam(state.actor)',
                 '                        && state.floor == myFloor && state.actor.gameObject.activeInHierarchy') -join $lf);
       After=(@('&& state.floor == myFloor && state.actor.gameObject.activeInHierarchy') -join $lf);
       Expected='FAIL non-mimic actor cannot draw beam' },
    @{ Name='view-dead-replica-draws'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='&& state.actor.healthHaver != null && !state.actor.healthHaver.IsDead && !state.actor.IsGone;'; After=';';
       Expected='FAIL dead replica cannot draw beam' },
    @{ Name='loading-still-draws'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before=(@('if (!sessionStarted || !CanCreateEnemyDummies())',
                 '            {',
                 '                foreach (int id in mimicBeamViews.Keys) HideMimicBeam(id);') -join $lf);
       After=(@('if (!sessionStarted)',
                '            {',
                '                foreach (int id in mimicBeamViews.Keys) HideMimicBeam(id);') -join $lf);
       Expected='FAIL loading immediately hides all views' },
    @{ Name='local-world-confusion'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='pivot.TransformPoint(vertices[i]) - origin'; After='vertices[i] - origin';
       Expected='FAIL captured rotated scaled local mesh reaches host world position' },
    @{ Name='scale-applied-twice'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='frame.ScaleX = frame.ScaleY = frame.ScaleZ = 1f;'; After='frame.ScaleX = pivot.lossyScale.x; frame.ScaleY = pivot.lossyScale.y; frame.ScaleZ = pivot.lossyScale.z;';
       Expected='FAIL captured rotated scaled local mesh reaches host world position' },
    @{ Name='mesh-normal-lost'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='mesh.normals = normals;'; After='';
       Expected='FAIL captured mesh normals reach view' },
    @{ Name='per-frame-view-leak'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before="if (view == null)`n            {"; After="if (view == null || view.sequence != frame.Sequence)`n            {";
       Expected='FAIL continuous frames reuse owned mesh view' },
    @{ Name='material-cleanup-lost'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (material != null) UnityEngine.Object.Destroy(material);'; After='';
       Expected='FAIL failed construction reclaims owned material' },
    @{ Name='multipart-pose-mixed'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (!SameHeader(HeaderOnly(data), target)) return false;'; After='';
       Expected='FAIL mixed multipart pose rejected' },
    @{ Name='slice-index-unchecked'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (BitConverter.ToUInt16(data, indexBase + i * IndexSize) >= totalVertices) return false;';
       After='if (false) return false;';
       Expected='FAIL bad final index rejected before pending allocation' },
    @{ Name='slice-temporary-full-frame'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (target == null || !ValidFragment(data, revision)) return false;';
       After='Frame temporary; if (target == null || !TryRead(data, revision, out temporary)) return false;';
       Expected='FAIL multipart decode avoids full-frame temporary arrays' },
    @{ Name='slice-destination-size-unchecked'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='|| target.Vertices.Length != totalVertices || target.Indices.Length != totalIndices';
       After='|| false';
       Expected='FAIL direct decoder rejects mismatched destination size' },
    @{ Name='chunk-slice-unbound'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before="if (startVertex != Math.Min(chunk * ChunkVertices, totalVertices)`n                || startIndex != Math.Min(chunk * ChunkIndices, totalIndices)) return false;";
       After=''; Occurrences=2;
       Expected='FAIL chunk index must match slice offset' },
    @{ Name='capacity-ratio-restored'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='int count = frame.Vertices.Length;';
       After='int count = frame.Vertices.Length; if (frame.Indices.Length != count / 2 * 3) return false;';
       Expected='FAIL independent capacities valid 100/102' },
    @{ Name='capacity-runtime-ratio-restored'; Suite='runtime'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='int count = frame.Vertices.Length;';
       After='int count = frame.Vertices.Length; if (frame.Indices.Length != count / 2 * 3) return false;';
       Expected='FAIL native capacity lease stays fresh beholster' },
    @{ Name='capacity-encode-vertex-tail'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='int startVertex = Math.Min(chunk * ChunkVertices, frame.Vertices.Length);';
       After='int startVertex = Math.Min(chunk * ChunkVertices, Math.Max(0, frame.Vertices.Length - ChunkVertices));';
       Expected='FAIL independent capacities reverse slices 4/1536' },
    @{ Name='capacity-encode-index-tail'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='int startIndex = Math.Min(chunk * ChunkIndices, frame.Indices.Length);';
       After='int startIndex = Math.Min(chunk * ChunkIndices, Math.Max(0, frame.Indices.Length - ChunkIndices));';
       Expected='FAIL independent capacities reverse slices 100/102' },
    @{ Name='capacity-empty-vertices-denied'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (vertexCount > ChunkVertices || vertexCount % 4 != 0';
       After='if (vertexCount == 0 || vertexCount > ChunkVertices || vertexCount % 4 != 0'; Occurrences=2;
       Expected='FAIL independent capacities reverse slices 4/1536' },
    @{ Name='capacity-empty-indices-denied'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (indexCount > ChunkIndices || indexCount % 3 != 0';
       After='if (indexCount == 0 || indexCount > ChunkIndices || indexCount % 3 != 0'; Occurrences=2;
       Expected='FAIL independent capacities reverse slices 100/102' },
    @{ Name='capacity-index-bound-removed'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (BitConverter.ToUInt16(data, indexBase + i * IndexSize) >= totalVertices) return false;';
       After='if (false) return false;';
       Expected='FAIL independent index bounds retained 0' },
    @{ Name='conflict-watermark-missing'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='mimicBeamReplay.RejectThrough(enemyId, sequence);'; After=''; Occurrences=3;
       Expected='FAIL conflict cannot reopen or extend lease 0' },
    @{ Name='conflict-duplicate-unchecked'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='duplicate ? MimicBeamWire.MatchesSlice(data, ProtocolRevision, pending.frame)';
       After='duplicate ? true';
       Expected='FAIL conflict retires sequence without renewing complete lease 1' },
    @{ Name='conflict-comparison-writes'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (compareOnly)'; After='if (false)'; Occurrences=2;
       Expected='FAIL slice comparison is complete and read only 0' },
    @{ Name='conflict-coordinate-unchecked'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='previous.X != value.X ||'; After='';
       Expected='FAIL slice comparison is complete and read only 0' },
    @{ Name='conflict-index-unchecked'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (target.Indices[startIndex + i] != value) return false;'; After='';
       Expected='FAIL slice comparison is complete and read only 20' },
    @{ Name='quantized-coordinate-wrap'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='return Finite(value, 512f) && value <= 32767f / 64f;'; After='return Finite(value, 16384f);';
       Expected='FAIL quantized position overflow rejected' },
    @{ Name='normal-wire-lost'; Suite='wire'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='WriteShort(data, offset + 14, RoundToInt(v.NX * 32767f));'; After='';
       Expected='FAIL signed normals and position endpoint roundtrip' },
    @{ Name='same-sequence-fragment-index'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='sequence != pending.sequence || chunks != pending.received.Length'; After='false';
       Expected='FAIL same sequence larger fragment cannot index smaller assembly' },
    @{ Name='overlap-sequence-key-missing'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='return ((ulong)id << 32) | sequence;'; After='return ((ulong)id << 32);';
       Expected='FAIL overlap continuous zero loss completes previous generation 13' },
    @{ Name='overlap-cease-conflict-unchecked'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (mimicBeamPending.ContainsKey(MimicBeamPendingKey(enemyId, sequence)))'; After='if (false)';
       Expected='FAIL overlap same sequence cease conflict preserves complete lease and newer assembly' },
    @{ Name='overlap-new-generation-evicts'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before="if (!mimicBeamPending.TryGetValue(key, out pending))`n            {";
       After="if (!mimicBeamPending.TryGetValue(key, out pending))`n            {`n                DropMimicBeamPending(enemyId);";
       Expected='FAIL overlap continuous zero loss completes previous generation 12' },
    @{ Name='overlap-owner-key-missing'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='return ((ulong)id << 32) | sequence;'; After='return sequence;';
       Expected='FAIL overlap conflict preserves newer and other owner progress' },
    @{ Name='overlap-owner-cap-missing'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='ownerFrames >= MimicBeamWire.MaxPendingFramesPerEnemy'; After='false';
       Expected='FAIL overlap owner cap rejects ninth generation without replacement' },
    @{ Name='overlap-global-cap-missing'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='|| mimicBeamPending.Count >= MimicBeamWire.MaxPendingFrames'; After='';
       Expected='FAIL overlap global frame cap rejects excess geometry' },
    @{ Name='overlap-cease-needs-capacity'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if ((data[5] & MimicBeamWire.Visible) == 0)'; After='if (false)';
       Expected='FAIL overlap cease bypasses saturated owner and global geometry caps' },
    @{ Name='overlap-prune-newer'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='(all || !mimicBeamReplay.CanAcceptSequence(id, pair.Value.sequence))'; After='true';
       Expected='FAIL overlap continuous zero loss completes previous generation 13' },
    @{ Name='overlap-completion-keeps-old'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='PruneMimicBeamPending(complete.EnemyId, false);'; After='';
       Expected='FAIL overlap newer completion prunes stale tails' },
    @{ Name='overlap-conflict-keeps-old'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='PruneMimicBeamPending(enemyId, false);';
       After='DropMimicBeamFragment(MimicBeamPendingKey(enemyId, sequence));'; Occurrences=3;
       Expected='FAIL overlap conflict prunes only retired owner generations' },
    @{ Name='overlap-half-range-accepted'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (unchecked((int)(sequence - expired.sequence)) == int.MinValue)'; After='if (false)';
       Expected='FAIL overlap half range pending sequence rejects geometry and cease' },
    @{ Name='completed-sequence-allocated'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (!mimicBeamReplay.CanAcceptSequence(enemyId, sequence))';
       After='if (false)';
       Expected='FAIL completed duplicate fragments allocate no pending geometry' },
    @{ Name='retained-geometry-undercharged'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='int bytes = totalVertices * 36 + totalIndices * 2 + chunks + 128;'; After='int bytes = data.Length;';
       Expected='FAIL partial flood is bounded by decoded geometry allocation' },
    @{ Name='beholster-not-enrolled'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before=' || actor.EnemyGuid == BeholsterBeamGuid'; After='';
       Expected='FAIL beholster controller beam captured without AIBeamShooter' },
    @{ Name='beholster-wrong-live-source'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='plugin.CaptureMimicBeam(id, actor, null, __instance.LaserBeam);';
       After='plugin.CaptureMimicBeam(id, actor, null, null);';
       Expected='FAIL beholster controller beam captured without AIBeamShooter' },
    @{ Name='beholster-wrong-material-source'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='? GetBeholsterBeamTemplate() : GetMimicBeamTemplate();';
       After='? GetMimicBeamTemplate() : GetMimicBeamTemplate();';
       Expected='FAIL beholster uses exact authored beam material' },
    @{ Name='beholster-poll-missing'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (beholster != null)'; After='if (false)';
       Expected='FAIL beholster polling repairs dropped sample' },
    @{ Name='beholster-owner-unchecked'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (actor == null || actor.EnemyGuid != BeholsterBeamGuid) return;';
       After='if (actor == null) return;';
       Expected='FAIL beholster hook rejects wrong native owner' },
    @{ Name='beholster-cache-stale'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='beholsterBeamTemplate = null;'; After='';
       Expected='FAIL beholster reset releases cache not authored assets' },
    @{ Name='throttle-after-mesh-read'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (host.visible && host.hasSignature && host.sigVertexCount == mesh.vertexCount';
       After='if (false && host.visible && host.hasSignature && host.sigVertexCount == mesh.vertexCount';
       Expected='FAIL throttled callbacks read no native geometry arrays' },
    @{ Name='upload-buffers-reallocated'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (view.vertices == null || view.vertices.Length != count)';
       After='if (true)';
       Expected='FAIL same topology reuses all five upload buffers' },
    @{ Name='upload-indices-reallocated'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (view.triangles == null || view.triangles.Length != frame.Indices.Length)';
       After='if (true)';
       Expected='FAIL same topology reuses all five upload buffers' },
    @{ Name='ingress-expiry-missing'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (now - expired.startedAt > MimicBeamWire.PendingReassemblySeconds)'; After='if (false)';
       Expected='FAIL receive expires assembly before final chunk without a tick' },
    @{ Name='tick-expiry-forgets-sequence'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='foreach (ulong key in mimicBeamPendingExpired) ExpireMimicBeamPending(key);';
       After='foreach (ulong key in mimicBeamPendingExpired) DropMimicBeamFragment(key);';
       Expected='FAIL expired fragment set cannot restart after tick cleanup' },
    @{ Name='expiry-watermark-missing'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='mimicBeamReplay.RejectThrough(id, pending.sequence);'; After='';
       Expected='FAIL expired fragment set cannot restart after ingress cleanup' },
    @{ Name='expiry-order-unchecked'; Suite='runtime'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='if (!CanAcceptSequence(enemyId, sequence)) return;'; After='';
       Expected='FAIL expired watermark rejects older and half range updates' },
    @{ Name='expiry-erases-complete-frame'; Suite='runtime'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='entry.Sequence = sequence;'; After='entry.Sequence = sequence; entry.Frame = null;';
       Expected='FAIL expired pending keeps still fresh complete frame visible' },
    @{ Name='expiry-changes-receive-time'; Suite='runtime'; File='EtgMultiplayerMimicBeamWire.cs';
       Before='entry.Sequence = sequence;'; After='entry.Sequence = sequence; entry.ReceivedAt = 0;';
       Expected='FAIL expired sequence preserves complete frame and original lease' },
    @{ Name='ingress-nonfinite-clock'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (float.IsNaN(now) || float.IsInfinity(now) || now < 0f)'; After='if (now < 0f)';
       Expected='FAIL invalid ingress clock cannot allocate new frame NaN' },
    @{ Name='ingress-negative-clock'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (float.IsNaN(now) || float.IsInfinity(now) || now < 0f)';
       After='if (float.IsNaN(now) || float.IsInfinity(now))';
       Expected='FAIL invalid ingress clock cannot allocate new frame -1' },
    @{ Name='ingress-clock-rollback'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (now < expired.startedAt)'; After='if (false)';
       Expected='FAIL invalid ingress clock cannot finish or age pending frame 399' },
    @{ Name='ingress-deadline-boundary'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (now - expired.startedAt > MimicBeamWire.PendingReassemblySeconds)';
       After='if (now - expired.startedAt >= MimicBeamWire.PendingReassemblySeconds)';
       Expected='FAIL exact pending deadline retains existing boundary' },
    @{ Name='diagnostic-expiry-count'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='mimicBeamDropped++;'; After='';
       Expected='FAIL receive expires assembly before final chunk without a tick' },
    @{ Name='diagnostic-receive-visible-count'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if ((complete.Flags & MimicBeamWire.Visible) != 0) mimicBeamRxVisible++;';
       After='if ((complete.Flags & MimicBeamWire.Visible) != 0) mimicBeamRxCease++;';
       Expected='FAIL diagnostics distinguish completed visible and cease receives' },
    @{ Name='diagnostic-geometry-count'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='mimicBeamGeometryRejected++;'; After='';
       Expected='FAIL diagnostics expose geometry rejection rather than silent disappearance' },
    @{ Name='diagnostic-details-unbounded'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='int remaining = 8;'; After='int remaining = int.MaxValue;';
       Expected='FAIL diagnostics bound client details to eight owners' },
    @{ Name='diagnostic-per-frame-logs'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='if (now - mimicBeamDiagAt > 10f'; After='if (now - mimicBeamDiagAt > 0f';
       Expected='FAIL diagnostics emit no per frame detail logs' },
    @{ Name='diagnostic-counters-survive-world'; Suite='runtime'; File='EtgMultiplayerMimicBeam.cs';
       Before='mimicBeamGeometryRejected = 0;'; After='';
       Expected='FAIL diagnostics host counters reset with world' }
)
$negativeResults = foreach ($mutation in $mutations) {
    $original = [IO.File]::ReadAllText((Join-Path $inputDirectory $mutation.File))
    $expectedOccurrences = if ($mutation.ContainsKey('Occurrences')) { $mutation.Occurrences } else { 1 }
    if ([regex]::Matches($original, [regex]::Escape($mutation.Before)).Count -ne $expectedOccurrences) {
        throw "Mutation target count differs from $expectedOccurrences`: $($mutation.Name)"
    }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    $changed = $original.Replace($mutation.Before, $mutation.After)
    if ($mutation.RemoveIngress) {
        # These cases remove both redundant ingress and decoded-frame guards.
        $guard = 'if (!ValidFragment(data, revision)) return false;'
        if ([regex]::Matches($changed, [regex]::Escape($guard)).Count -ne 1) { throw 'Ingress mutation target missing' }
        $changed = $changed.Replace($guard, '')
    }
    [IO.File]::WriteAllText($mutant, $changed)
    $result = Invoke-MimicBeamSuite $mutation.Suite $mutation.Name $mutation.File $mutant
    $summary = @($result.output | Where-Object {
        $_ -match "^Mimic beam $($mutation.Suite): (\d+) checks, (\d+) failures\.$"
    })
    if ($summary.Count -ne 1) { throw "Mutation did not complete: $($mutation.Name)" }
    $null = $summary[0] -match '(\d+) checks, (\d+) failures'
    $checks = [int]$Matches[1]; $failures = [int]$Matches[2]
    if ($result.exit -ne 1 -or $checks -ne $baseline[$mutation.Suite] -or $failures -lt 1 `
        -or $result.output -notcontains $mutation.Expected) {
        throw "Mutation not rejected by complete expected behavioral check: $($mutation.Name)"
    }
    Write-Host "MUTATION-REJECTED $($mutation.Name)"
    [pscustomobject]@{ name=$mutation.Name; compiled=$true; exit=$result.exit; checks=$checks;
        failures=$failures; expected=$mutation.Expected; caught=$true }
}
foreach ($entry in $manifest) {
    if ((Get-FileHash -LiteralPath $entry.source).Hash -ne $entry.sha256 `
        -or (Get-FileHash -LiteralPath $entry.snapshot).Hash -ne $entry.sha256) {
        throw "Mimic beam source drift: $($entry.source)"
    }
}
foreach ($entry in $apiManifest) {
    if ((Get-FileHash -LiteralPath $entry.source).Hash -ne $entry.sha256) {
        throw "Mimic beam API drift: $($entry.source)"
    }
}
if ((Get-FileHash -LiteralPath $nativePath).Hash -ne $nativeHash) { throw 'Native capacity extraction drift' }
[pscustomobject]@{ pass=$true; wireChecks=$baseline.wire; runtimeChecks=$baseline.runtime;
    wiringChecks=$wiring.Count; integrationInjected=($missing.Count -eq 0); integrationMissing=@($missing.name);
    mutations=@($negativeResults); nativeUnityExecution=$false; realApiCompile=$true;
    nativeCapacitySource=$nativePath; nativeCapacityHash=$nativeHash;
    note='Real codec and complete runtime source; engine stand-ins. Not multiplayer screenshot/timing acceptance.' } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Output "MIMIC-BEAM-EVIDENCE $run"
exit 0
