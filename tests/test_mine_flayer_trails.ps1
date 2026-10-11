$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\mine-flayer-trails-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$paths = @('src\EtgMultiplayerMineFlayerTrailResources.cs', 'src\EtgMultiplayerMineFlayerTrailSampler.cs',
    'src\EtgMultiplayerMineFlayerTrailVisual.cs', 'src\EtgMultiplayerMineFlayerTrailCapture.cs',
    'tests\MineFlayerTrailTests.cs', 'tests\MineFlayerTrailCaptureTests.cs',
    'src\EtgMultiplayerMineFlayerTrailWire.cs', 'src\EtgMultiplayerMineFlayerTrailReplay.cs',
    'tests\MineFlayerTrailWireTests.cs', 'src\EtgMultiplayerProtocol.cs', 'src\EtgMultiplayerReliableStream.cs',
    'src\EtgMultiplayerMineFlayerTrailTransport.cs', 'tests\MineFlayerTrailTransportTests.cs',
    'src\EtgMultiplayerMineFlayerTrailSender.cs', 'src\EtgMultiplayerTransport.cs',
    'tests\MineFlayerTrailSenderTests.cs', 'src\EtgMultiplayerMineFlayerTrailHost.cs',
    'src\EtgMultiplayerWorkScheduler.cs', 'tests\MineFlayerTrailHostTests.cs',
    'decompiled\CustomTrailRenderer.cs', 'tests\MineFlayerNativeTrailFixture.cs')
$inputs = foreach ($path in $paths) {
    $source = Join-Path $project $path
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{ source=$source; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash }
}
$scriptSnapshot = Join-Path $out (Split-Path -Leaf $PSCommandPath)
Copy-Item -LiteralPath $PSCommandPath -Destination $scriptSnapshot
$manifest = @($inputs) + @([pscustomobject]@{
    source=$PSCommandPath; snapshot=$scriptSnapshot; sha256=(Get-FileHash -LiteralPath $scriptSnapshot).Hash
})
$extra = foreach ($path in @('tests\MineFlayerTrailCaptureRealApi.cs',
    'src\EtgMultiplayerMod.cs', 'src\EtgMultiplayerProjectiles.cs',
    'src\EtgMultiplayerWorld.cs', 'src\EtgMultiplayerTransportPolicy.cs')) {
    $source = Join-Path $project $path
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{ source=$source; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash }
}
$manifest += @($extra)
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
# Only C# syntax and array-to-list test-engine adapters change; native update arithmetic stays intact.
$native = Get-Content -LiteralPath $inputs[19].snapshot -Raw
$refs = [regex]'ref Vector[23] (?<local>\w+) = ref (?<target>array\d*\[[^\r\n;]+\]);\s*\k<local> = (?<value>[^\r\n;]+);'
if ($refs.Matches($native).Count -ne 4) { throw 'Native trail ref-local adapter shape changed' }
$native = $refs.Replace($native, '${target} = ${value};')
$property = 'public float timeAlive => BraveTime.ScaledTimeSinceStartup - timeCreated;'
if (-not $native.Contains($property)) { throw 'Native trail age property changed' }
$native = $native.Replace($property,
    'public float timeAlive { get { return BraveTime.ScaledTimeSinceStartup - timeCreated; } }')
foreach ($adapter in @(
    @('mesh.vertices = array;', 'mesh.vertices = new System.Collections.Generic.List<Vector3>(array);'),
    @('mesh.colors = array4;', 'mesh.colors = new System.Collections.Generic.List<Color>(array4);'),
    @('mesh.uv = array2;', 'mesh.uv = new System.Collections.Generic.List<Vector2>(array2);'),
    @('mesh.triangles = array3;', 'mesh.triangles = new System.Collections.Generic.List<int>(array3);'))) {
    if (-not $native.Contains($adapter[0])) { throw 'Native trail mesh adapter shape changed' }
    $native = $native.Replace($adapter[0], $adapter[1])
}
$nativeSnapshot = Join-Path $out 'NativeCustomTrailRenderer.cs'
$native | Set-Content -LiteralPath $nativeSnapshot -Encoding utf8
$caseSources = @($inputs.snapshot)
$caseSources[19] = $nativeSnapshot
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
function Invoke-Case([string]$Name, [string[]]$Sources) {
    $exe = Join-Path $out ($Name + '.exe')
    & $compiler -nologo -utf8output -langversion:5 "-out:$exe" @Sources 2>&1 |
        Tee-Object -FilePath (Join-Path $out ($Name + '-compile.log')) | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Case compile failed: $Name" }
    $text = (& $exe 2>&1 | Out-String)
    $code = $LASTEXITCODE
    $text | Set-Content -LiteralPath (Join-Path $out ($Name + '.log')) -Encoding utf8
    $matches = [regex]::Matches($text, '(?m)^Mine Flayer trails: (\d+) checks, (\d+) failures\.\s*$')
    if ($matches.Count -ne 1) { throw "Case did not complete: $Name`n$text" }
    [pscustomobject]@{ name=$Name; exit=$code; checks=[int]$matches[0].Groups[1].Value;
        failures=[int]$matches[0].Groups[2].Value; text=$text }
}
$baseline = Invoke-Case 'baseline' $caseSources
if ($baseline.exit -ne 0 -or $baseline.failures -ne 0 -or $baseline.checks -le 0) {
    throw "Baseline failed: $($baseline.text)"
}
$baseline.text | Write-Host
$managed = Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed'
$references = @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll','UnityEngine.dll','UnityEngine.CoreModule.dll',
    'UnityEngine.ParticleSystemModule.dll')
$apiInputs = foreach ($name in $references) {
    $path = Join-Path $managed $name
    [pscustomobject]@{ source=$path; sha256=(Get-FileHash -LiteralPath $path).Hash }
}
$apiInputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'api-inputs.json') -Encoding utf8
& $compiler -noconfig -nologo -utf8output -nostdlib+ -langversion:5 -target:library `
    "-out:$(Join-Path $out 'real-engine-api.dll')" @($apiInputs | ForEach-Object { '-r:' + $_.source }) `
    @($inputs[0,1,2,3,6,7,9,10,11,13,14,16,17].snapshot) $extra[0].snapshot 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'real-engine-api.log') | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Mine Flayer trail real API compile failed' }
$mod = (Get-Content -LiteralPath $extra[1].snapshot -Raw).Replace("`r`n", "`n")
$projectiles = (Get-Content -LiteralPath $extra[2].snapshot -Raw).Replace("`r`n", "`n")
$world = (Get-Content -LiteralPath $extra[3].snapshot -Raw).Replace("`r`n", "`n")
$policy = (Get-Content -LiteralPath $extra[4].snapshot -Raw).Replace("`r`n", "`n")
if (-not $mod.Contains("TickCannonbalrogSmokeCaptures();`n            TickCannonbalrogSmokeStreams();`n            TickCannonbalrogSmokeSender();`n            TickMineFlayerTrailCaptures();") `
    -or -not $projectiles.Contains("if (!hostProjectiles.TryGetValue(id, out state)) return;`n            RemoveMineFlayerTrailCapture(id);") `
    -or -not $projectiles.Contains("private void ClearProjectileState()`n        {`n            ClearMineFlayerTrailCaptures();")) {
    throw 'Mine Flayer trail capture callsite integration missing'
}
$transportIntegration = @(
    $mod.Contains("TickMineFlayerTrailCaptures();`n            TickMineFlayerTrailStreams();`n            TickMineFlayerTrailSender();"),
    $mod.Contains('else if (type == MineFlayerTrailWire.Message) { if (IsClient) HandleMineFlayerTrail(data); }'),
    $mod.Contains("case MineFlayerTrailWire.Message:`n                    return MineFlayerTrailWire.Validate(data, ProtocolRevision);"),
    $world.Contains('|| type == MineFlayerTrailWire.Message'),
    $policy.Contains('Row(0xBC, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited)'),
    $projectiles.Contains("removedProjectileIds.Add(id);`n                RetireMineFlayerTrail(id);"),
    $projectiles.Contains("if (tombstone) removedProjectileIds.Add(id);`n            RetireMineFlayerTrail(id);"),
    $projectiles.Contains("ClearMineFlayerTrailCaptures();`n            ClearMineFlayerTrailStreams();`n            ClearMineFlayerTrailSender();")
)
if ($transportIntegration -contains $false) { throw 'Mine Flayer trail transport callsite integration missing' }
$mutants = @(
    @('collapsed-disabled',1,'bool collapsed = NativeCollapsedStrip(count);','bool collapsed = false;',
        'native collapsed bootstrap publishes empty'),
    @('collapsed-count',1,'count != 4 ||','count < 4 ||','collapsed near miss rejects atomically 8'),
    @('collapsed-x',1,'positions[i].x != first.x ||','false ||','collapsed near miss rejects atomically 0'),
    @('collapsed-y',1,'positions[i].y != first.y ||','false ||','collapsed near miss rejects atomically 1'),
    @('collapsed-z',1,'positions[i].z != first.z','false','collapsed near miss rejects atomically 2'),
    @('collapsed-nan',1,'!float.IsNaN(uv[i].x)','false','collapsed near miss rejects atomically 4'),
    @('collapsed-infinite-uv',1,'!float.IsNaN(uv[i].x)',
        '(!float.IsNaN(uv[i].x) && !float.IsInfinity(uv[i].x))','collapsed near miss rejects atomically 3'),
    @('collapsed-side',1,'uv[i].y != i % 2','false','collapsed near miss rejects atomically 5'),
    @('host-send-priority',16,'pass == 1 && mineFlayerTrailSender.HasPending','false',
        'host sustained captures cannot starve queued sends'),
    @('host-end-priority',16,'capture.ended != (pass == 0)','capture.ended != (pass == 1)',
        'host terminal preempts pending geometry'),
    @('host-double-pump',16,'if (!pumped) PumpMineFlayerTrailSender(now);','PumpMineFlayerTrailSender(now);',
        'host existing flight before replacement with one pump'),
    @('sender-pending-flight',13,'peers[peer].IsValid && (owner.Flights[peer] != null',
        'peers[peer].IsValid && (false','sender reports blocked work'),
    @('sender-pending-latest',13,'owner.Latest != null && owner.Used[peer] != owner.Sequence',
        'false','host existing flight before replacement with one pump'),
    @('sender-pending-used',13,'owner.Latest != null && owner.Used[peer] != owner.Sequence',
        'owner.Latest != null','sender delivered latest is not pending'),
    @('sender-pending-peer',13,'peers[peer].IsValid && (owner.Flights[peer] != null',
        'true && (owner.Flights[peer] != null','sender absent peers not pending'),
    @('guid',0,'actor.EnemyGuid != Guid','false','resource rejection 0'),
    @('bank-name',0,'entry.Name != "bounce"','(entry.Name != "bounce" && entry.Name != "other")','resource rejection 1'),
    @('ambiguous-bank',0,'prefab != null || entry.BulletObject == null','entry.BulletObject == null','resource rejection 2'),
    @('prefab-live',0,'object.ReferenceEquals(projectile, Template)','false','prefab not live source'),
    @('material-identity',0,'trail.material != Material','false','material identity not name'),
    @('child-ambiguity',0,'if (found != null) throw new InvalidOperationException("Mine Flayer trail child ambiguous");',
        'if (found != null) continue;','resource rejection 4'),
    @('unsafe-node',0,'throw new InvalidOperationException("Mine Flayer trail component not represented");','continue;','resource rejection 6'),
    @('subtree',0,'node.childCount != 0','false','resource rejection 8'),
    @('unrepresented-trail',0,'all.Length != 1','false','resource rejection 9'),
    @('controller',0,'controller.customTrailRenderer != trail','false','resource rejection 10'),
    @('rigidbody',0,'trail.specRigidbody != projectile.specRigidbody','false','resource rejection 11'),
    @('projectile-reference',0,'projectile.CustomTrailRenderer != trail','false','resource rejection 12'),
    @('world-transform',1,'source.transform.TransformPoint(positions[i])','positions[i]','native world transform'),
    @('color-precision',1,'pending.Colors[i] = colors[i];','pending.Colors[i] = new Color(1,0,0,1);','full precision uv and color'),
    @('uv',1,'pending.UV[i] = uv[i];','pending.UV[i] = new Vector2();','full precision uv and color'),
    @('render-enabled',1,'renderer.enabled && source.gameObject.activeInHierarchy','source.gameObject.activeInHierarchy','disabled renderer empty without read'),
    @('hierarchy-visible',1,'renderer.enabled && source.gameObject.activeInHierarchy','renderer.enabled','inactive hierarchy empty without read'),
    @('emit-hidden',1,'renderer != null && renderer.enabled','renderer != null && source.emit && renderer.enabled','native stopped emission retains mesh'),
    @('capture-indices',1,'if (indices[i] != StripIndex(i))','if (false)','atomic rejection 2'),
    @('oversize',1,'MaxVertices = 2048','MaxVertices = 4096','oversize rejected before getters'),
    @('finite',1,'return !float.IsNaN(v) && !float.IsInfinity(v);','return true;','atomic rejection 5'),
    @('atomic',1,'pending.Count = 0;','pending = current; pending.Count = 0;','atomic rejection 5'),
    @('buffer-swap',1,'pending = old;','pending = current;','double buffer reuse changing topology'),
    @('view-color',2,'colors.Add(frame.Colors[i]);','colors.Add(new Color(1,1,1,1));','exact view upload'),
    @('view-uv',2,'uv.Add(frame.UV[i]);','uv.Add(new Vector2());','exact view upload'),
    @('view-topology',2,'indices.Add(MineFlayerTrailSampler.StripIndex(i))','indices.Add(i % 4)','connected strip topology'),
    @('view-layer',2,'root.layer = frame.Layer;','root.layer = 0;','view render state'),
    @('view-sort',2,'renderer.sortingOrder = frame.SortingOrder;','renderer.sortingOrder = 0;','view render state'),
    @('view-visibility',2,'renderer.enabled = frame.Visible;','renderer.enabled = true;','empty view clear'),
    @('view-validation',1,'frame.Visible != (frame.Count != 0)','false','view validates before upload 3'),
    @('view-material',2,'material = new Material(resources.Material);','material = resources.Material;','owned authored material initially hidden'),
    @('view-hide',2,'mesh.Clear();\n        }',';\n        }','hide clear and recover'),
    @('dispose-mesh',2,'if (mesh != null) UnityEngine.Object.Destroy(mesh);',';','dispose owned only once'),
    @('construction-cleanup',2,'catch { Dispose(); throw; }','catch { throw; }','partial construction cleanup'),
    @('capture-client',3,'!IsClient && hosting','hosting','capture session admission 0'),
    @('capture-host',3,'&& hosting &&','&&','capture session admission 1'),
    @('capture-session',3,'&& sessionStarted &&','&&','capture session admission 2'),
    @('capture-ready',3,'&& CanCreateEnemyDummies()','&& true','capture session admission 3'),
    @('capture-single',3,'|| mineFlayerTrailRoutine != null','|| false','capture single routine'),
    @('capture-early',3,'yield return endOfFrame;','SampleMineFlayerTrailCaptures(); yield return endOfFrame;','capture waits after native movement'),
    @('capture-clock',3,'float.IsNaN(now) || float.IsInfinity(now) ||','false ||','capture cadence finite clock'),
    @('capture-cadence',3,'now + ProjectileSnapshotInterval','now','capture cadence finite clock'),
    @('capture-id',3,'id != 0 &&','true &&','capture zero projectile rejected'),
    @('capture-state-id',3,'&& state.id == id','&& true','capture projectile admission 1'),
    @('capture-kind',3,'&& state.kind == 0','&& true','capture projectile admission 2'),
    @('capture-module',3,'state.module == 0 &&','true &&','capture projectile admission 3'),
    @('capture-variant',3,'&& state.variant == 0','&& true','capture projectile admission 4'),
    @('capture-map',3,'hostProjectileIds.TryGetValue(state.projectile, out mapped) && mapped == id','true','capture projectile admission 5'),
    @('capture-map-id',3,'&& mapped == id','&& true','capture projectile admission 6'),
    @('capture-active',3,'&& state.projectile.gameObject.activeInHierarchy','&& true','capture projectile admission 7'),
    @('capture-rigidbody',3,'&& state.projectile.specRigidbody.enabled','&& true','capture projectile admission 8'),
    @('capture-template',3,'bank.Bullets[state.template].Name != "bounce"','false','capture projectile admission 10'),
    @('capture-template-change',3,'capture.template != state.template','false','capture projectile invalidation 10'),
    @('capture-state-reference',3,'!object.ReferenceEquals(capture.state, state)','false','capture registry reference replacement'),
    @('capture-projectile-reference',3,'!object.ReferenceEquals(capture.projectile, state.projectile)','false','capture projectile reference replacement'),
    @('capture-world',3,'capture.floor != hostFloorCounter','false','capture world invalidation'),
    @('capture-owner-reference',3,'!object.ReferenceEquals(owner.actor, capture.actor)','false','capture destroyed owner replacement'),
    @('capture-dead',3,'owner.actor.healthHaver.IsDead','false','capture owner admission 4'),
    @('capture-tombstone',3,'IsEnemyTombstoned(state.owner)','false','capture owner admission 0'),
    @('capture-owner-guid',3,'owner.actor.EnemyGuid != MineFlayerTrailResources.Guid','false','capture owner admission 1'),
    @('capture-companion',3,'owner.actor.CompanionOwner != null','false','capture owner admission 2'),
    @('capture-gone',3,'owner.actor.IsGone','false','capture owner admission 3'),
    @('capture-sequence',3,'if (capture.sequence == 0) capture.sequence = 1;',';','capture nonzero sequence'),
    @('capture-end-release',3,'capture.sampler = null;',';','capture removal immediate release'),
    @('capture-end-actor',3,'capture.actor = null;',';','capture removal immediate release'),
    @('capture-closed',3,'if (capture.ended) continue;',';','capture closed no resample 0'),
    @('capture-remove',3,'mineFlayerTrailCaptures.Remove(id);',';','capture removal immediate release'),
    @('capture-generation',3,'object.ReferenceEquals(generation, mineFlayerTrailGeneration)','true','capture stale coroutine cannot sample or clear replacement'),
    @('capture-stop',3,'if (routine != null) StopCoroutine(routine);',';','capture clear stops coroutine and owners'),
    @('capture-capacity',3,'mineFlayerTrailCaptures.Count >= 256','mineFlayerTrailCaptures.Count >= 257','capture bounded projectiles'),
    @('capture-owner-capacity',3,'mineFlayerTrailOwners.Count >= 32','mineFlayerTrailOwners.Count >= 33','capture owner bound and bounded error log'),
    @('capture-log-bound',3,'++mineFlayerTrailErrors <= 8','++mineFlayerTrailErrors <= 9','capture owner bound and bounded error log'),
    @('capture-resource-reuse',3,'if (capture.sampler == null)','if (true)','capture buffer and resource reuse'),
    @('capture-owner-reuse',3,'if (!mineFlayerTrailOwners.TryGetValue(capture.owner, out resource)','if (!mineFlayerTrailOwners.TryGetValue(capture.owner, out resource) || true','capture shares exact owner resource'),
    @('capture-clear-owner',3,'mineFlayerTrailOwners.Clear();',';','capture clear stops coroutine and owners'),
    @('wire-id',6,'Message = 0xBC','Message = 0xBD','wire distinct exact layout'),
    @('wire-zero-projectile',6,'frame.ProjectileId == 0','false','wire invalid frame 0'),
    @('wire-zero-sequence',6,'frame.Sequence == 0','false','wire invalid frame 1'),
    @('wire-end-geometry',6,'frame.Ended ? frame.Mesh != null','frame.Ended ? false','wire invalid frame 3'),
    @('wire-magic',6,'Get32(data, 0) != WireProtocol.Magic','false','wire invalid header 0'),
    @('wire-message',6,'data[4] != Message','false','wire invalid header 4'),
    @('wire-revision',6,'data[5] != revision','false','wire invalid header 5'),
    @('wire-flags',6,'data[6] > 2','false','wire hidden invalid flags'),
    @('wire-reserved-23',6,'data[23] != 0','false','wire invalid header 23'),
    @('wire-reserved-31',6,'data[31] != 0','false','wire invalid header 31'),
    @('wire-receive-sequence',6,'Get32(data, 8) == 0','false','wire zero identity 8'),
    @('wire-receive-id',6,'Get32(data, 12) == 0','false','wire zero identity 12'),
    @('wire-visibility',6,'(data[6] == 1) != (count != 0)','false','wire visible flag 0'),
    @('wire-chunks',6,'chunks != ChunkCount(count)','false','wire invalid header 22'),
    @('wire-length',6,'data.Length != HeaderSize + size * VertexSize','false','wire all truncations and surplus'),
    @('wire-finite',6,'!float.IsNaN(value) && !float.IsInfinity(value)','true','wire finite before allocation 0'),
    @('wire-end-render',6,'data[6] == 2 && (Get32(data, 24) != 0 || Get16(data, 28) != 0 || data[30] != 0)','false','wire end render zero 24'),
    @('wire-position',6,'PutFloat(data, at, p.x);','PutFloat(data, at, 0f);','wire lossless reverse roundtrip 4'),
    @('wire-color',6,'PutFloat(data, at + 20, c.r);','PutFloat(data, at + 20, 1f);','wire lossless reverse roundtrip 4'),
    @('wire-uv',6,'PutFloat(data, at + 12, uv.x);','PutFloat(data, at + 12, 0f);','wire lossless reverse roundtrip 4'),
    @('wire-sort-sign',6,'unchecked((short)Get16(data, 28))','Get16(data, 28)','wire lossless reverse roundtrip 4'),
    @('replay-clock',7,'now < clock','false','replay invalid clock -1'),
    @('replay-expiry',7,'now - entry.Pending.Started >= PendingSeconds','false','replay fixed pending expiry'),
    @('replay-stale',7,'now - entry.Received >= StaleSeconds','false','replay stale releases preserves order'),
    @('replay-tracked-cap',7,'entries.Count >= MaxTracked','entries.Count > MaxTracked','replay bounded identities'),
    @('replay-closed',7,'entry.Closed ||','false ||','replay end never resurrects'),
    @('replay-owner',7,'entry.Owner != header.Owner','false','replay identity cannot rebind'),
    @('replay-template',7,'entry.Template != header.Template','false','replay identity cannot rebind'),
    @('replay-order',7,'unchecked((int)(header.Sequence - entry.Latest)) <= 0','false','replay sequence wrap'),
    @('replay-half-range',7,'unchecked((int)(header.Sequence - entry.Latest)) <= 0',
        'unchecked((int)(header.Sequence - entry.Latest)) < 0 && unchecked((int)(header.Sequence - entry.Latest)) != int.MinValue','replay half range rejected'),
    @('replay-pending-cap',7,'pendingCount >= MaxPending','pendingCount > MaxPending','replay pending capacity'),
    @('replay-byte-cap',7,'charge > MaxBytes - bytes','false','replay published byte budget'),
    @('replay-byte-charge',7,'bytes += charge;','bytes += 1;','replay published byte budget'),
    @('replay-metadata',7,'!MineFlayerTrailWire.Same(pending.Header, header)','false','replay conflict releases metadata 24'),
    @('replay-duplicate',7,'if (pending.Seen[header.Chunk])','if (false)','replay complete exactly once'),
    @('replay-conflict-payload',7,'!MineFlayerTrailWire.MatchesSlice(data, header, pending.Mesh)','false',
        'replay conflict releases payload 0:0'),
    @('replay-conflict-reopen',7,'DropPending(entry);\n                return false;',
        'DropPending(entry); entry.Latest = 0;\n                return false;',
        'replay conflict cannot reopen metadata 24'),
    @('replay-conflict-drop-published',7,'if (pending == null) return false;',
        'if (pending == null) return false; DropFrame(entry);','replay conflict preserves complete metadata 24'),
    @('replay-duplicate-writes',7,'if (pending.Seen[header.Chunk])\n            {',
        'if (pending.Seen[header.Chunk])\n            {\n                MineFlayerTrailWire.DecodeSlice(data, header, pending.Mesh);',
        'replay conflict releases payload 0:0'),
    @('replay-compare-float-equality',6,'new FloatBits { Value = value }.Bits == Get32(data, at)',
        'value == GetFloat(data, at)','replay conflict releases signed zero'),
    @('replay-compare-start',6,'i = header.Chunk * ChunkVertices; at < data.Length; at += VertexSize, i++)\n            {\n                Vector3 p',
        'i = 0; at < data.Length; at += VertexSize, i++)\n            {\n                Vector3 p',
        'replay complete exactly once'),
    @('replay-early-publish',7,'pending.Received != header.Chunks','pending.Received < 1','replay incomplete unpublished'),
    @('replay-no-decode',7,'MineFlayerTrailWire.DecodeSlice(data, header, pending.Mesh);',';','replay complete exactly once'),
    @('replay-retire-closed',7,'entry.Closed = true;','entry.Closed = false;','replay early retirement'),
    @('replay-release-pending',7,'bytes -= entry.Pending.Bytes;',';','replay fixed pending expiry'),
    @('replay-release-published',7,'bytes -= entry.Bytes;',';','replay stale releases preserves order'),
    @('replay-clear-clock',7,'clock = 0f;',';','replay clear resets world and clock'),
    @('replay-header-count',6,'a.Count == b.Count','true','replay conflict releases count'),
    @('replay-schedule',7,'if (at < nextExpiry) nextExpiry = at;',';','replay schedules pending deadline'),
    @('transport-publish-client',11,'IsClient || !hosting || !sessionStarted || capture.floor != hostFloorCounter\n                || !MineFlayerTrailHostScope()',
        '!hosting || !sessionStarted || capture.floor != hostFloorCounter','transport publisher authority 0'),
    @('transport-publish-host',11,'IsClient || !hosting || !sessionStarted || capture.floor != hostFloorCounter\n                || !MineFlayerTrailHostScope()',
        'IsClient || !sessionStarted || capture.floor != hostFloorCounter','transport publisher authority 1'),
    @('transport-publish-session',11,'IsClient || !hosting || !sessionStarted || capture.floor != hostFloorCounter\n                || !MineFlayerTrailHostScope()',
        'IsClient || !hosting || capture.floor != hostFloorCounter','transport publisher authority 2'),
    @('transport-publish-floor',11,'IsClient || !hosting || !sessionStarted || capture.floor != hostFloorCounter\n                || !MineFlayerTrailHostScope()',
        'IsClient || !hosting || !sessionStarted','transport publisher authority 3'),
    @('transport-capture-send',3,'PublishMineFlayerTrailCapture(capture);',';','transport actual capture send receive view uint maximum'),
    @('transport-clear-send',3,'EndMineFlayerTrailCapture(capture, false);','EndMineFlayerTrailCapture(capture, true);','transport current scope clear silent'),
    @('transport-receive-role',11,'if (!IsClient || !sessionStarted || !CanCreateEnemyDummies())','if (!sessionStarted || !CanCreateEnemyDummies())','transport receiver admission 0'),
    @('transport-receive-session',11,'if (!IsClient || !sessionStarted || !CanCreateEnemyDummies())','if (!IsClient || !CanCreateEnemyDummies())','transport receiver admission 1'),
    @('transport-receive-ready',11,'if (!IsClient || !sessionStarted || !CanCreateEnemyDummies())','if (!IsClient || !sessionStarted)','transport receiver admission 2'),
    @('transport-tombstone',11,'removedProjectileIds.Contains(header.ProjectileId)','false','transport early tombstone rejects before replay'),
    @('transport-end-dispose',11,'DisposeMineFlayerTrailStream(complete.ProjectileId);',';','transport capture removal end once'),
    @('transport-duplicate-upload',11,'if (stream.Drawn == frame.Sequence) continue;',';','transport duplicate no mesh upload'),
    @('transport-bind-state',11,'stream.State = state;',';','transport stale hides retains bound identity'),
    @('transport-state-identity',11,'!object.ReferenceEquals(stream.State, state)','false','transport bound projectile identity 10'),
    @('transport-projectile-identity',11,'!object.ReferenceEquals(stream.Projectile, state.projectile)','false','transport bound projectile identity 11'),
    @('transport-state-id',11,'state.id != id','false','transport bound projectile identity 2'),
    @('transport-state-kind',11,'state.kind != 0','false','transport bound projectile identity 3'),
    @('transport-state-module',11,'state.module != 0','false','transport bound projectile identity 4'),
    @('transport-state-variant',11,'state.variant != 0','false','transport bound projectile identity 5'),
    @('transport-state-owner',11,'state.owner != frame.Owner','false','transport bound projectile identity 6'),
    @('transport-state-template',11,'state.template != frame.Template','false','transport bound projectile identity 7'),
    @('transport-active',11,'!state.projectile.gameObject.activeInHierarchy','false','transport bound projectile identity 9'),
    @('transport-missing-descriptor',11,'if (stream.State != null)','if (false)','transport bound projectile identity 0'),
    @('transport-stale-remove',11,'if (stream.State == null) mineFlayerTrailStreamRemovals.Add(id);','mineFlayerTrailStreamRemovals.Add(id);','transport stale hides retains bound identity'),
    @('transport-ready',11,'bool ready = CanCreateEnemyDummies();','bool ready = true;','transport unready hides preserves ordering'),
    @('transport-stale-hide',11,'stream.View.Dispose();','stream.View.Hide();','transport world clears view resource ordering'),
    @('transport-expire',11,'mineFlayerTrailReplay.Expire(now);',';','transport unknown expired visual drops slot'),
    @('transport-track-all-removals',11,'if (mineFlayerTrailReplay.Contains(id)) mineFlayerTrailReplay.Retire(id);',
        'mineFlayerTrailReplay.Retire(id);','transport unrelated projectile removals preserve capacity'),
    @('transport-view-bound',11,'mineFlayerTrailStreams.Count >= 256','mineFlayerTrailStreams.Count >= 257','transport view bound and error limit'),
    @('transport-log-bound',11,'++mineFlayerTrailStreamErrors <= 8','++mineFlayerTrailStreamErrors <= 9','transport view bound and error limit'),
    @('transport-clear-replay',11,'mineFlayerTrailReplay.Clear();',';','transport world clears view resource ordering'),
    @('transport-clear-resource',11,'mineFlayerTrailClientResource = null;',';','transport world clears view resource ordering'),
    @('transport-missing-guid',11,'if (string.IsNullOrEmpty(guid)) continue;',';','transport waits missing owner resource'),
    @('sender-wouldblock-progress',13,'if (result == SendResult.Sent)',
        'if (result == SendResult.Sent || result == SendResult.WouldBlock)','sender wouldblock no progress'),
    @('sender-disconnect-progress',13,'if (result == SendResult.Sent)',
        'if (result == SendResult.Sent || result == SendResult.NotConnected)','sender exact owned roundtrip'),
    @('sender-fatal-progress',13,'if (result == SendResult.Sent)',
        'if (result == SendResult.Sent || result == SendResult.Failed)','sender sent receipts do not prove lossless delivery'),
    @('sender-datagram-cap',13,'Math.Min(datagramBudget, MaxDatagramsPerPump)','datagramBudget','sender bounded fair pump'),
    @('sender-byte-budget',13,'byteBudget -= packet.Length;',';','sender byte budget'),
    @('sender-round-robin',13,'int index = cursor++ % slots;','int index = 0;','sender bounded fair pump'),
    @('sender-duplicate',13,'unchecked((int)(frame.Sequence - owner.Sequence)) <= 0',
        'unchecked((int)(frame.Sequence - owner.Sequence)) < 0','sender rejects duplicate sequence'),
    @('sender-owner',13,'owner.Resource != frame.Owner','false','sender owner immutable'),
    @('sender-template',13,'owner.Template != frame.Template','false','sender template immutable'),
    @('sender-end-close',13,'owner.Closed ||','false ||','sender end closes owner'),
    @('sender-end-cancel',13,'if (frame.Ended) for (int peer = 0; peer < MaxPeers; peer++) Drop(owner, peer);',
        ';','sender end cancels unfinished geometry'),
    @('sender-no-repeat',13,'candidate.Used[peer] != candidate.Sequence','true','sender completed not repeated'),
    @('sender-peer-progress',13,'if (keep || !peers[slot].IsValid) continue;',
        'if (!peers[slot].IsValid) continue;','sender peer reorder keeps progress'),
    @('sender-peer-duplicate',13,'if (current[i].Equals(current[j])) return false;',
        'if (false) return false;','sender rejects invalid peers'),
    @('sender-peer-valid',13,'if (!current[i].IsValid) return false;',
        'if (false) return false;','sender rejects invalid peers'),
    @('sender-flight-replace',13,'if (flight == null && candidate.Latest != null',
        'if (candidate.Latest != null','sender newer frame preserves in-flight completion'),
    @('sender-capture-deadline',13,'Captured = capturedAt','Captured = now','sender delayed encoding cannot extend deadline'),
    @('sender-capture-future',13,'capturedAt > now','false','sender capture deadline validates original time'),
    @('sender-capture-age',13,'now - capturedAt >= SendSeconds','false','sender capture deadline validates original time'),
    @('sender-clock-rollback',13,'now < clock','now < 0','sender clock never rolls back'),
    @('sender-flight-expire',13,'now - flight.Blob.Captured >= SendSeconds',
        'false','sender incomplete flight deadline'),
    @('sender-latest-expire',13,'now - owner.Latest.Captured >= SendSeconds',
        'false','sender expiry releases blobs keeps ordering'),
    @('sender-flight-revision',13,'if (flight.Blob.Revision != revision)',
        'if (false)','sender revision change aborts old flight'),
    @('sender-latest-revision',13,'if (candidate.Latest.Revision != revision) continue;',
        'candidate.Latest.Revision = revision;','sender revision change rejects unstarted encoding'),
    @('sender-wrong-revision-consumes',13,
        'if (candidate.Latest.Revision != revision) continue;\n                            candidate.Used[peer] = candidate.Sequence;',
        'candidate.Used[peer] = candidate.Sequence;\n                            if (candidate.Latest.Revision != revision) continue;',
        'sender wrong revision preserves unstarted frame for recovery'),
    @('sender-active-cap',13,'active.Count >= MaxActive','active.Count >= MaxActive + 1','sender active capacity'),
    @('sender-owner-cap',13,'owners.Count >= MaxOwners','owners.Count >= MaxOwners + 1','sender bounded ordering identities'),
    @('sender-memory-cap',13,'bytes > MaxBytes - charge - (owner == null ? OwnerBytes : 0)',
        'false','sender bounded encoded memory'),
    @('sender-reference-charge',13,'if (blob.References++ == 0) bytes += blob.Charge;',
        'blob.References++; bytes += blob.Charge;','sender charges latest and in-flight once'),
    @('sender-release-charge',13,'if (blob != null && --blob.References == 0) bytes -= blob.Charge;',
        'if (blob != null) { blob.References--; bytes -= blob.Charge; }','sender charges latest and in-flight once'),
    @('sender-clear-clock',13,'clock = 0;',';','sender clear resets clock'),
    @('sender-clear-peers',13,'Array.Clear(peers, 0, peers.Length);',';','sender clear releases all state and peers'),
    @('sender-clear-guard',13,'if (pumping) throw new InvalidOperationException("Trail sender cannot clear during send callback");',
        'if (pumping) return;','sender callback failure and reentrancy guarded'),
    @('host-capture-admission',16,'!CanCaptureMineFlayerTrails()','false','host scope discards old frames 0'),
    @('host-loading',16,'|| gm.IsLoadingLevel ||','||','host scope discards old frames 4'),
    @('host-dungeon-null',16,'|| gm.Dungeon == null','|| false','host scope discards old frames 5'),
    @('host-world',16,'object.ReferenceEquals(mineFlayerTrailWorld, gm.Dungeon)','true','host scope discards old frames 6'),
    @('host-floor',16,'mineFlayerTrailFloor == hostFloorCounter','true','host scope discards old frames 7'),
    @('host-epoch',16,'mineFlayerTrailEpoch == sessionEpoch','true','host scope discards old frames 8'),
    @('host-session',16,'mineFlayerTrailSession == wireSessionId','true','host scope discards old frames 9'),
    @('host-empty-epoch',16,'sessionEpoch == 0 ||','false ||','host empty session admission 0'),
    @('host-empty-session',16,'wireSessionId == Guid.Empty','false','host empty session admission 1'),
    @('host-pump-once',16,'if (mineFlayerTrailPumped && mineFlayerTrailPumpFrame == workGovernor.FrameId) return;',
        ';','host one pump per open frame'),
    @('host-peer-slot',16,'pair.Value.assignedSlot > 0 && pair.Value.assignedSlot <= MineFlayerTrailSender.MaxPeers',
        'true','host peer eligibility'),
    @('host-peer-age',16,'pair.Value.lastRx < PeerTimeout','true','host peer eligibility'),
    @('host-encode-reserve',16,'if (!ReserveMineFlayerTrailWork(out estimate, out start)) break;',
        'ReserveMineFlayerTrailWork(out estimate, out start);','host encoding budget defers'),
    @('host-send-reserve',16,'if (!ReserveMineFlayerTrailWork(out estimate, out start)) return SendResult.WouldBlock;',
        'ReserveMineFlayerTrailWork(out estimate, out start);','host datagram budget defers'),
    @('host-receipt',16,'return TrySendWorldPacketToPeer(packet, peer);',
        'TrySendWorldPacketToPeer(packet, peer); return SendResult.Sent;','host one pump per open frame'),
    @('host-reserve-units',16,'start = Time.realtimeSinceStartup * 1000.0;',
        'start = Time.realtimeSinceStartup;','host reservation includes open outer phase'),
    @('host-settle-units',16,'Time.realtimeSinceStartup * 1000.0 - start',
        'Time.realtimeSinceStartup - start','host exception settles milliseconds'),
    @('host-log-bound',16,'++mineFlayerTrailHostErrors <= 8','++mineFlayerTrailHostErrors <= 80','transport send exceptions bounded'),
    @('host-no-encode',16,'if (mineFlayerTrailSender.Queue(new MineFlayerTrailWire.Frame {',
        'if (false && mineFlayerTrailSender.Queue(new MineFlayerTrailWire.Frame {','host real governor capture send'),
    @('host-queued-remove',16,'mineFlayerTrailPending.Remove(id);',';','host real governor capture send'),
    @('host-clear-pending',16,'mineFlayerTrailPending.Clear();',';','host scope discards old frames 0'),
    @('host-clear-sender',16,'mineFlayerTrailSender.Clear();',';','host scope discards old frames 0'),
    @('host-clear-world',16,'mineFlayerTrailWorld = null;',';','host clear releases all storage'),
    @('host-clear-clock',16,'mineFlayerTrailHostClock = 0;',';','host clear resets clock'),
    @('host-clock-finite',16,'!MineFlayerTrailWire.Finite(now)','false','host invalid clock preserves pending NaN'),
    @('host-clock-monotonic',16,'now < mineFlayerTrailHostClock','false','host invalid clock preserves pending 0.5'),
    @('host-sample-time',3,'capture.sampledAt = Time.unscaledTime;','capture.sampledAt = 0;','host real governor capture send'),
    @('host-sample-finite',16,'!MineFlayerTrailWire.Finite(capture.sampledAt)','false','host invalid sample timestamp dropped NaN'),
    @('host-sample-future',16,'now < capture.sampledAt','false','host invalid sample timestamp dropped 2'),
    @('host-sample-floor',16,'capture.floor != hostFloorCounter','false','host sample floor dropped'),
    @('host-encode-time',16,'ProtocolRevision, now, capture.sampledAt','ProtocolRevision, now, now',
        'host delayed encode keeps original deadline'),
    @('host-pending-cap',11,'mineFlayerTrailPending.Count >= 256','mineFlayerTrailPending.Count >= 257',
        'host pending table rejects excess'),
    @('host-pending-replace',11,'!mineFlayerTrailPending.ContainsKey(capture.id) &&','true &&',
        'host pending table allows existing replacement')
)
foreach ($field in @(
    @('x', 'p.x, data, at', 0), @('y', 'p.y, data, at + 4', 1),
    @('z', 'p.z, data, at + 8', 2), @('u', 'uv.x, data, at + 12', 3),
    @('v', 'uv.y, data, at + 16', 4), @('r', 'c.r, data, at + 20', 5),
    @('g', 'c.g, data, at + 24', 6), @('b', 'c.b, data, at + 28', 7),
    @('a', 'c.a, data, at + 32', 8))) {
    $mutants += ,@("replay-compare-$($field[0])", 6, "!SameBits($($field[1]))", 'false',
        "replay conflict releases payload 0:$($field[2])")
}
$results = @()
foreach ($mutation in $mutants) {
    $name, $index, $before, $after, $expected = $mutation
    $source = Get-Content -LiteralPath $inputs[$index].snapshot -Raw
    $before = $before.Replace('\n', "`n")
    $after = $after.Replace('\n', "`n")
    if (-not $source.Contains($before)) { throw "Mutation pattern absent: $name" }
    $mutated = Join-Path $out ("mutant-$name.cs")
    $source.Replace($before, $after) | Set-Content -LiteralPath $mutated -Encoding utf8
    $sources = @($caseSources); $sources[$index] = $mutated
    $result = Invoke-Case $name $sources
    if ($result.exit -ne 1 -or $result.failures -lt 1 -or $result.checks -ne $baseline.checks `
        -or -not $result.text.Contains("FAIL $expected") -or $result.text.Contains('UNEXPECTED ')) {
        throw "Mutation not caught completely: $name`n$($result.text)"
    }
    $results += $result
}
foreach ($entry in $manifest) {
    if ((Get-FileHash -LiteralPath $entry.source).Hash -ne $entry.sha256 `
        -or (Get-FileHash -LiteralPath $entry.snapshot).Hash -ne $entry.sha256) {
        throw "Source drift: $($entry.source)"
    }
}
foreach ($entry in $apiInputs) {
    if ((Get-FileHash -LiteralPath $entry.source).Hash -ne $entry.sha256) {
        throw "API drift: $($entry.source)"
    }
}
[ordered]@{ status='PASS'; checks=$baseline.checks; mutants=$results.Count;
    nativeTrailSource=$inputs[19].sha256; nativeTrailAdapter=(Get-FileHash -LiteralPath $nativeSnapshot).Hash;
    integrationChecks=(3 + $transportIntegration.Count);
    realApiCompile=$true; nativeUnityExecution=$false; productBuilt=$false;
    formalPluginDeployed=$false; mutationResults=$results } |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "PASS $($baseline.checks) checks, $($results.Count) mutants, real API compile. $out"
