$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\demon-wall-death-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$inputs = foreach ($path in @('src\EtgMultiplayerDemonWallDeathSampler.cs', 'tests\DemonWallDeathTests.cs', 'tests\test_demon_wall_death.ps1',
    'src\EtgMultiplayerDemonWallDeathCapture.cs', 'tests\DemonWallDeathCaptureApi.cs',
    'tests\DemonWallDeathCaptureTests.cs', 'src\EtgMultiplayerMod.cs',
    'src\EtgMultiplayerDemonWallDeathWire.cs', 'src\EtgMultiplayerDemonWallDeathReplay.cs',
    'tests\DemonWallDeathWireTests.cs', 'src\EtgMultiplayerProtocol.cs', 'src\EtgMultiplayerReliableStream.cs',
    'src\EtgMultiplayerDemonWallDeathResources.cs', 'src\EtgMultiplayerDemonWallDeathVisual.cs',
    'tests\DemonWallDeathVisualTests.cs', 'src\EtgMultiplayerDemonWallDeathTransport.cs',
    'tests\DemonWallDeathTransportTests.cs', 'src\EtgMultiplayerWorld.cs', 'src\EtgMultiplayerTransportPolicy.cs',
    'src\EtgMultiplayerDemonWallDeathHost.cs', 'tests\DemonWallDeathHostTests.cs',
    'src\EtgMultiplayerTransport.cs', 'src\EtgMultiplayerWorkScheduler.cs', 'decompiled\tk2dBaseSprite.cs')) {
    $source = Join-Path $project $path
    $snapshot = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $snapshot
    [pscustomobject]@{ source=$source; snapshot=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash }
}
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$native = Get-Content -LiteralPath $inputs[23].snapshot -Raw
function Native-Section([string]$Start, [string]$End) {
    $from = $native.IndexOf($Start, [StringComparison]::Ordinal)
    $to = $native.IndexOf($End, [StringComparison]::Ordinal)
    if ($from -lt 0 -or $to -le $from -or $native.LastIndexOf($Start, [StringComparison]::Ordinal) -ne $from) {
        throw "Native sprite section changed: $Start"
    }
    $native.Substring($from, $to - $from)
}
$tilt = Native-Section 'public bool ShouldDoTilt' 'public float HeightOffGround'
$positions = Native-Section 'protected void SetPositions(' 'protected void SetColors('
# C# 5 has no ref locals; replace only the five decompiler array aliases.
$refs = [regex]'ref Vector3 (?<alias>reference\d*) = ref (?<target>positions\[[^\]]+\]);\s*\k<alias> = (?<value>[^;]+);'
if ($refs.Matches($positions).Count -ne 5) { throw 'Native sprite ref-local adapter shape changed' }
$positions = $refs.Replace($positions, '${target} = ${value};')
$nativeSnapshot = Join-Path $out 'NativeSpriteTilt.cs'
("using UnityEngine; public partial class tk2dBaseSprite {`n" + $tilt + $positions + "`n}") |
    Set-Content -LiteralPath $nativeSnapshot -Encoding utf8
function Invoke-Case([string]$Name, [string]$Source, [string]$Capture = $inputs[3].snapshot,
    [string]$Wire = $inputs[7].snapshot, [string]$Replay = $inputs[8].snapshot,
    [string]$Resources = $inputs[12].snapshot, [string]$Visual = $inputs[13].snapshot,
    [string]$Transport = $inputs[15].snapshot, [string]$HostSource = $inputs[19].snapshot) {
    $exe = Join-Path $out ($Name + '.exe')
    & $compiler -nologo -utf8output -langversion:5 "-out:$exe" $Source $Capture $Wire $Replay $inputs[1].snapshot `
        @($inputs[4..5].snapshot) @($inputs[9..11].snapshot) $Resources $Visual $inputs[14].snapshot `
        $Transport $inputs[16].snapshot $HostSource @($inputs[20..22].snapshot) $nativeSnapshot 2>&1 |
        Tee-Object -FilePath (Join-Path $out ($Name + '-compile.log')) | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Case compile failed: $Name" }
    $text = (& $exe 2>&1 | Out-String)
    $code = $LASTEXITCODE
    $text | Set-Content -LiteralPath (Join-Path $out ($Name + '.log')) -Encoding utf8
    $summary = [regex]::Matches($text, '(?m)^DemonWall death: (\d+) checks, (\d+) failures\.\s*$')
    if ($summary.Count -ne 1) { throw "Case did not complete: $Name`n$text" }
    [pscustomobject]@{ name=$Name; exit=$code; checks=[int]$summary[0].Groups[1].Value;
        failures=[int]$summary[0].Groups[2].Value; text=$text }
}
$baseline = Invoke-Case 'baseline' $inputs[0].snapshot
if ($baseline.exit -ne 0 -or $baseline.failures -ne 0 -or $baseline.checks -le 0) { throw "Baseline failed: $($baseline.text)" }
$baseline.text | Write-Host
$managed = Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed'
$apiInputs = foreach ($name in @('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll','UnityEngine.dll','UnityEngine.CoreModule.dll')) {
    $path = Join-Path $managed $name
    [pscustomobject]@{ source=$path; sha256=(Get-FileHash -LiteralPath $path).Hash }
}
$harmonyPath = Join-Path (Split-Path -Parent $project) 'BepInEx\core\0Harmony.dll'
$apiInputs += [pscustomobject]@{ source=$harmonyPath; sha256=(Get-FileHash -LiteralPath $harmonyPath).Hash }
$apiInputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'api-inputs.json') -Encoding utf8
& $compiler -noconfig -nologo -utf8output -nostdlib+ -langversion:5 -target:library "-out:$(Join-Path $out 'real-engine-api.dll')" `
    @($apiInputs | ForEach-Object { '-r:' + $_.source }) @($inputs[@(0,3,4,7,8,10,11,12,13,15,19,21,22)].snapshot) 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'real-engine-api.log') | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'DemonWall real API compile failed' }
$mod = Get-Content -LiteralPath $inputs[6].snapshot -Raw
$integrationChecks = 0
foreach ($pattern in @(
    'try \{ InstallDemonWallDeathCapture\(h\); \}',
    'TickBashelliskDeathCaptures\(\);\s*TickDemonWallDeathCaptures\(\);\s*TickDemonWallDeathStreams\(\);\s*TickDemonWallDeathSender\(\);\s*TickBashelliskDeathStreams\(\);',
    'ClearBashelliskDeathCaptures\(\);\s*ClearDemonWallDeathCaptures\(\);\s*ClearDemonWallDeathStreams\(\);\s*ClearStatueEyeGlow\(\);',
    'bool wallDeath = hadState && TryRetainDemonWallDeath\(id, st\);\s*if \(wallDeath\) DropBossChildren\(id, true\);\s*bool streamedDeath = wallDeath \|\|',
    'if \(!streamedDeath && \(flags & DeathFlagsBoss\) != 0\) ReplayBossDeathShow\(st\);',
    'else if \(type == DemonWallDeathWire.Message\) \{ if \(IsClient\) HandleDemonWallDeath\(data\); \}',
    'case DemonWallDeathWire.Message:\s*return DemonWallDeathWire.Validate\(data, ProtocolRevision\);'
)) {
    if ([regex]::Matches($mod, $pattern).Count -ne 1) { throw "DemonWall callsite absent: $pattern" }
    $integrationChecks++
}
$world = Get-Content -LiteralPath $inputs[17].snapshot -Raw
$policy = Get-Content -LiteralPath $inputs[18].snapshot -Raw
if ([regex]::Matches($world, 'type == DemonWallDeathWire.Message').Count -ne 1 `
    -or [regex]::Matches($policy, 'Row\(0xBE, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited\)').Count -ne 1) {
    throw 'DemonWall world/policy registration absent'
}
$integrationChecks += 2
$mutants = @(
    @('shadow-enabled','!actor.HasShadow','false','shadow enrollment 0'),
    @('shadow-prefab-name','actor.ShadowPrefab.name != "DemonWallShadow"','false','shadow enrollment 2'),
    @('shadow-collection-name','sprite.Collection.name != ShadowCollectionName','false','shadow enrollment 3'),
    @('shadow-prefab-id','sprite.spriteId != 0','false','shadow enrollment 4'),
    @('shadow-definition-name','sprite.Collection.spriteDefinitions[0].name != "demonwall_shadow_001"','false','shadow enrollment 5'),
    @('shadow-live-parent','actor.ShadowObject.transform.parent != root.transform','false','shadow enrollment 7'),
    @('shadow-live-id','sprite.spriteId != prefab.spriteId','false','shadow enrollment 9'),
    @('shadow-subtree','node.transform.childCount != 0','false','shadow enrollment 11'),
    @('shadow-outline','sprites[0].IsOutlineSprite','false','shadow enrollment 13'),
    @('guid','actor.EnemyGuid != Guid','false','resource 0'),
    @('collection-name','collection.name != CollectionName','false','resource 5'),
    @('body-source','sources[0].gameObject != root','false','resource 6'),
    @('death-eyes','sources[1].gameObject != death.deathEyes','false','resource 7'),
    @('death-oil','sources[2].gameObject != death.deathOil','false','resource 8'),
    @('child-duplicate','result != null || sprites.Length != 1','sprites.Length != 1','resource 10'),
    @('child-subtree','child.childCount != 0','false','resource 12'),
    @('sprite-kind','source.GetType() != typeof(tk2dSprite)','false','resource 13'),
    @('resource-collection','source.Collection != CollectionFor(i)','false','resource 14'),
    @('outline-resource','|| source.IsOutlineSprite','|| false','resource 17'),
    @('extra-renderer','if (!found) throw new InvalidOperationException(','if (false) throw new InvalidOperationException(','resource 18'),
    @('outline-renderer-owner','sprite.IsOutlineSprite && sprite.renderer == renderer','sprite.IsOutlineSprite','outline extra renderer rejected'),
    @('renderer-diagnostic-id','renderer.GetInstanceID()','root.GetInstanceID()','renderer diagnostic identity'),
    @('renderer-diagnostic-path','node = node.parent;','node = null;','renderer diagnostic hierarchy'),
    @('renderer-diagnostic-depth','depth++ < 16','depth++ < 1','renderer diagnostic hierarchy'),
    @('renderer-diagnostic-components','i < 12','i < 0','renderer diagnostic hierarchy'),
    @('renderer-diagnostic-material','Material material = renderer.sharedMaterial;','Material material = null;','renderer diagnostic visibility and material'),
    @('renderer-diagnostic-sprite','text.Append(" sprite=").Append(sprite.spriteId);','text.Append(" sprite=").Append(-1);','renderer diagnostic sprite identity'),
    @('renderer-diagnostic-name-bound','name.Length > 96','false','renderer diagnostic bounded single line'),
    @('renderer-diagnostic-lines',"name.Replace('\r', '?').Replace('\n', '?').Replace('\t', '?')",'name','renderer diagnostic bounded single line'),
    @('visible-enabled','renderer.enabled && source.gameObject.activeInHierarchy','source.gameObject.activeInHierarchy','hidden not missing'),
    @('visible-active','renderer.enabled && source.gameObject.activeInHierarchy','renderer.enabled','parent inactive'),
    @('sprite-id','SpriteId = source.spriteId','SpriteId = 0','sprite identity 0'),
    @('rotation','Rotation = transform.rotation','Rotation = new Quaternion()','world pose 0'),
    @('transform-scale','TransformScale = transform.lossyScale','TransformScale = source.scale','independent scales 0'),
    @('sprite-scale','SpriteScale = source.scale','SpriteScale = transform.lossyScale','independent scales 0'),
    @('height','Height = source.HeightOffGround','Height = 0','sprite style 0'),
    @('flip','FlipX = source.FlipX','FlipX = false','sprite style 0'),
    @('sorting','SortingOrder = renderer.sortingOrder','SortingOrder = 0','sorting 1'),
    @('ended','scratch.Ended = ended;','scratch.Ended = false;','root ends all parts'),
    @('clock-monotonic','now < lastSample','false','invalid clock 1'),
    @('clock-negative','now < 0f','false','initial negative clock'),
    @('finite-nan','!float.IsNaN(value) &&','true &&','invalid state 7'),
    @('finite-infinity','!float.IsInfinity(value)','true','invalid state 8'),
    @('pose-validation','if (!Valid(state))','if (false)','invalid state 12'),
    @('null-definition','source.Collection.spriteDefinitions[source.spriteId] == null','false','invalid state 6'),
    @('sample-clock','lastSample = now;','lastSample = -1f;','invalid clock 1'),
    @('buffers','scratch = previous;','scratch = new Frame();','two frame buffers')
)
$results = foreach ($mutation in $mutants) {
    $name, $before, $after, $expected = $mutation
    $source = Get-Content -LiteralPath $inputs[0].snapshot -Raw
    if (-not $source.Contains($before)) { throw "Mutation pattern absent: $name" }
    $path = Join-Path $out ("mutant-$name.cs")
    $source = $source.Replace($before, $after)
    if ($name -eq 'child-duplicate') {
        $source = $source.Replace('if (!found) throw new InvalidOperationException(', 'if (false) throw new InvalidOperationException(')
    }
    $source | Set-Content -LiteralPath $path -Encoding utf8
    $result = Invoke-Case $name $path
    if ($result.exit -ne 1 -or $result.failures -lt 1 -or $result.checks -ne $baseline.checks `
        -or -not $result.text.Contains("FAIL $expected") -or $result.text.Contains('UNEXPECTED ')) {
        throw "Mutation not caught completely: $name`n$($result.text)"
    }
    $result
}
$captureMutants = @(
    @('capture-client','!IsClient && hosting','hosting','capture admission 0'),
    @('capture-host','&& hosting && sessionStarted','&& sessionStarted','capture admission 1'),
    @('capture-session','&& sessionStarted && sessionEpoch','&& sessionEpoch','capture admission 2'),
    @('capture-ready','&& CanCreateEnemyDummies()','&& true','capture admission 3'),
    @('capture-epoch','sessionEpoch != 0','true','capture admission 4'),
    @('capture-session-id','wireSessionId != Guid.Empty','true','capture admission 5'),
    @('capture-loading','&& !gm.IsLoadingLevel','&& true','capture admission 6'),
    @('capture-guid','actor.EnemyGuid != DemonWallDeathSampler.Guid','false','capture admission 9'),
    @('capture-companion','actor.CompanionOwner != null','false','capture admission 10'),
    @('capture-floor','pair.Value.floor != hostFloorCounter','false','capture admission 11'),
    @('capture-tombstone','IsEnemyTombstoned(pair.Key)','false','capture admission 12'),
    @('capture-owner-reference','!object.ReferenceEquals(pair.Value.actor, actor)','false','capture admission 13'),
    @('capture-id-low','pair.Key < 0','false','capture id bound -1'),
    @('capture-id-high','pair.Key > ushort.MaxValue','false','capture id bound 65536'),
    @('capture-cap','demonWallDeathCaptures.Count >= 32','false','capture bounded closed owners and errors'),
    @('capture-error-cap','++demonWallCaptureErrors <= 8','++demonWallCaptureErrors <= 9','capture bounded closed owners and errors'),
    @('capture-world-scope','object.ReferenceEquals(demonWallCaptureWorld, GameManager.Instance.Dungeon)','true','capture scope closes 7'),
    @('capture-floor-scope','demonWallCaptureFloor == hostFloorCounter','true','capture scope closes 6'),
    @('capture-epoch-scope','demonWallCaptureEpoch == sessionEpoch','true','capture scope closes 4'),
    @('capture-session-scope','demonWallCaptureSession == wireSessionId','true','capture scope closes 5'),
    @('capture-cadence','sampleAt = now + 0.05f;','sampleAt = now;','capture cadence'),
    @('capture-before-frame','yield return endOfFrame;','if (sampleAt != 0f) yield return endOfFrame;','capture waits for native frame'),
    @('capture-clock-nan','float.IsNaN(now)','false','capture invalid clock'),
    @('capture-clock-infinity','float.IsInfinity(now)','false','capture invalid clock'),
    @('capture-clock-monotonic','now < demonWallCaptureClock || now < sampleAt','false','capture invalid clock'),
    @('capture-wrap','if (capture.sequence == 0) capture.sequence = 1;',';','capture nonzero wrap'),
    @('capture-replacement','&& !object.ReferenceEquals(state.actor, capture.actorIdentity)','&& false','capture live replacement closes'),
    @('capture-same-root','!object.ReferenceEquals(state.actor, capture.actorIdentity)',
        '!object.ReferenceEquals(state.actor.gameObject, capture.root)','capture same root actor replacement closes'),
    @('capture-actor-release','capture.actorIdentity = null;',';','capture root terminal releases'),
    @('capture-root-release','capture.root = null;',';','capture root terminal releases'),
    @('capture-sampler-release','capture.sampler = null;',';','capture root terminal releases'),
    @('capture-end-once','if (capture.closed) return;',';','capture exception terminal once'),
    @('capture-exception-return','return __exception;','return null;','capture native exception preserved'),
    @('capture-stop','if (routine != null) StopCoroutine(routine);',';','capture generation cannot resume'),
    @('capture-after-yield','if (!object.ReferenceEquals(generation, demonWallCaptureGeneration)) yield break;',';',
        'capture generation cannot resume'),
    @('capture-old-finally','if (object.ReferenceEquals(generation, demonWallCaptureGeneration))',
        'if (true)','capture generation cannot resume'),
    @('capture-idle-world','!object.ReferenceEquals(demonWallCaptureWorld, null)','demonWallCaptureWorld != null',
        'capture destroyed idle world releases'),
    @('capture-native-removal','EnemyState state;',
        'EnemyState state; if (!enemyStates.ContainsKey(capture.id)) { EndDemonWallDeathCapture(capture); continue; }',
        'capture retains native corpse'),
    @('capture-deadline','capture.sampler.Sample(now);',
        'if (now > 120f) { EndDemonWallDeathCapture(capture); continue; } capture.sampler.Sample(now);',
        'capture no artificial corpse deadline')
)
$results += foreach ($mutation in $captureMutants) {
    $name, $before, $after, $expected = $mutation
    $source = Get-Content -LiteralPath $inputs[3].snapshot -Raw
    if (-not $source.Contains($before)) { throw "Mutation pattern absent: $name" }
    $path = Join-Path $out ("mutant-$name.cs")
    $source.Replace($before, $after) | Set-Content -LiteralPath $path -Encoding utf8
    $result = Invoke-Case $name $inputs[0].snapshot $path
    if ($result.exit -ne 1 -or $result.failures -lt 1 -or $result.checks -ne $baseline.checks `
        -or -not $result.text.Contains("FAIL $expected") -or $result.text.Contains('UNEXPECTED ')) {
        throw "Mutation not caught completely: $name`n$($result.text)"
    }
    $result
}
$wireMutants = @(
    @(7,'wire-magic','Get(data, 0) != WireProtocol.Magic','false','wire invalid field 0'),
    @(7,'wire-message','data[4] != Message','false','wire invalid field 1'),
    @(7,'wire-revision','data[5] != revision','false','wire invalid field 2'),
    @(7,'wire-header-flags','data[6] > 1','false','wire invalid field 3'),
    @(7,'wire-header-reserved','data[7] != 0','false','wire invalid field 4'),
    @(7,'wire-part-count','data[10] != PartCount','false','wire invalid field 5'),
    @(7,'wire-header-reserved-two','data[11] != 0','false','wire invalid field 6'),
    @(7,'wire-zero-sequence','Get(data, 12) == 0','false','wire invalid field 7'),
    @(7,'wire-record-flags','data[at] > 31','false','wire invalid field 8'),
    @(7,'wire-record-layer','data[at + 1] > 31','false','wire invalid field 9'),
    @(7,'wire-record-reserved','data[at + 2] != 0','false','wire invalid field 10'),
    @(7,'wire-record-reserved-two','data[at + 3] != 0','false','wire invalid field 11'),
    @(7,'wire-negative-sprite','unchecked((int)Get(data, at + 4)) < 0','false','wire invalid field 12'),
    @(7,'wire-material-zero','Get(data, at + 8) == 0','false','wire invalid field 13'),
    @(7,'wire-absent-canonical','if (data[at + n] != 0) return false;',';','wire invalid field 15'),
    @(7,'wire-finite-nan','!float.IsNaN(value)','true','wire all nonfinite fields'),
    @(7,'wire-finite-infinity','!float.IsInfinity(value)','true','wire all nonfinite fields'),
    @(7,'wire-terminal-count','&& data[10] == 0','&& true','wire terminal count'),
    @(7,'wire-terminal-length','data.Length == HeaderSize &&','true &&','wire terminal payload'),
    @(7,'wire-encode-sequence','frame.Sequence == 0','false','wire encode sequence'),
    @(7,'wire-encode-part-valid','if (!ValidPart(part)) return false;',';','wire encode invalid 0'),
    @(7,'wire-capture-material','MaterialKey = materialKey(i, source)','MaterialKey = 1','wire capture material mapping'),
    @(7,'wire-capture-collection','source.Collection.name != (i == (int)DemonWallDeathSampler.Part.Shadow
                        ? DemonWallDeathSampler.ShadowCollectionName : DemonWallDeathSampler.CollectionName)','false','wire capture collection'),
    @(7,'wire-capture-null-material','source.Material == null','false','wire capture material'),
    @(7,'wire-capture-clock','!Finite(sample.SampledAt)','false','wire capture clock'),
    @(7,'wire-capture-sequence','sequence == 0','false','wire capture zero sequence'),
    @(7,'wire-capture-pose','Position = source.Position','Position = source.TransformScale','wire capture full pose'),
    @(7,'wire-capture-sprite-scale','SpriteScale = source.SpriteScale','SpriteScale = source.TransformScale','wire capture full pose'),
    @(7,'wire-capture-terminal','sample.Ended && (source.Present || source.Visible)','false','wire capture terminal shape'),
    @(7,'wire-capture-absent','if (source.Visible) return false;',';','wire capture absent visible'),
    @(7,'wire-sprite-identity','SpriteId = unchecked((int)Get(data, at + 4))','SpriteId = 0','wire metadata 0'),
    @(7,'wire-material-identity','MaterialKey = Get(data, at + 8)','MaterialKey = 1','wire metadata 1'),
    @(7,'wire-sorting','SortingOrder = unchecked((int)Get(data, at + 16))','SortingOrder = 0','wire metadata 0'),
    @(7,'wire-height-bits','Height = Float(data, at + 88)','Height = 0','wire exact floats 0'),
    @(7,'wire-visible','Visible = (data[at] & 2) != 0','Visible = true','wire metadata 1'),
    @(8,'replay-duplicate','unchecked((int)(sequence - entry.Sequence)) <= 0','unchecked((int)(sequence - entry.Sequence)) < 0','replay duplicate no renewal'),
    @(8,'replay-sequence','unchecked((int)(sequence - entry.Sequence)) <= 0','false','replay older and half range'),
    @(8,'replay-closed','entry.Closed ||','false ||','replay end never resurrects'),
    @(8,'replay-end-release','entry.Frame = frame.Ended ? null : frame;','entry.Frame = frame;','replay end never resurrects'),
    @(8,'replay-terminal-close','entry.Closed = frame.Ended;','entry.Closed = false;','replay end never resurrects'),
    @(8,'replay-cap','entries.Count >= MaxOwners','entries.Count > MaxOwners','replay bounded owners'),
    @(8,'replay-expiry','now - entry.Received >= StaleSeconds','false','replay expiry preserves sequence'),
    @(8,'replay-ingress-expiry','Expire(now);',';','replay ingress expires before duplicate'),
    @(8,'replay-retire','entry.Closed = true;',';','replay early retirement'),
    @(8,'replay-retire-release','entry.Frame = null;', ';','replay retirement releases'),
    @(8,'replay-clock','now < clock','false','replay invalid initial clock'),
    @(8,'replay-clock-nan','!DemonWallDeathWire.Finite(now)','float.IsInfinity(now)','replay invalid initial clock'),
    @(8,'replay-clock-infinity','!DemonWallDeathWire.Finite(now)','float.IsNaN(now)','replay invalid initial clock'),
    @(8,'replay-clear-clock','clock = 0;',';','replay wrap and clear'),
    @(8,'replay-admission','!DemonWallDeathWire.Validate(data, revision)','false','replay malformed no admission or clock')
)
$results += foreach ($mutation in $wireMutants) {
    $index, $name, $before, $after, $expected = $mutation
    $source = Get-Content -LiteralPath $inputs[$index].snapshot -Raw
    if (-not $source.Contains($before)) { throw "Mutation pattern absent: $name" }
    $path = Join-Path $out ("mutant-$name.cs")
    $source.Replace($before, $after) | Set-Content -LiteralPath $path -Encoding utf8
    $wire = if ($index -eq 7) { $path } else { $inputs[7].snapshot }
    $replay = if ($index -eq 8) { $path } else { $inputs[8].snapshot }
    $result = Invoke-Case $name $inputs[0].snapshot $inputs[3].snapshot $wire $replay
    if ($result.exit -ne 1 -or $result.failures -lt 1 -or $result.checks -ne $baseline.checks `
        -or -not $result.text.Contains("FAIL $expected") -or $result.text.Contains('UNEXPECTED ')) {
        throw "Mutation not caught completely: $name`n$($result.text)"
    }
    $result
}
$poseBeforeTilt = [regex]::Match((Get-Content -LiteralPath $inputs[13].snapshot -Raw),
    'sprite\.transform\.rotation = part\.Rotation;\s*sprite\.transform\.localScale = part\.TransformScale;\s*sprite\.IsPerpendicular = part\.Perpendicular;').Value
if (-not $poseBeforeTilt) { throw 'Native tilt pose-before-build sequence absent' }
$visualMutants = @(
    @(12,'shadow-authored-material','state.Material == shadowAuthored ||','false ||','shadow authored material key'),
    @(12,'shadow-instanced-material','|| state.Material == shadowInstance','|| false','shadow instanced material key'),
    @(13,'shadow-part-resolution','resources.TryResolve(i, frame.Parts[i].SpriteId','resources.TryResolve(0, frame.Parts[i].SpriteId',
        'shadow host to client exact native resource and pose'),
    @(12,'shadow-material-key','state.Material == shadowAuthored || state.Material == shadowInstance','true','shadow foreign material rejected'),
    @(12,'shadow-source-key','state.Collection == shadowSource','true','shadow foreign collection rejected'),
    @(12,'shadow-client-key','key != 3 || !SafeShadow(spriteId)','!SafeShadow(spriteId)','shadow cross part key rejected'),
    @(12,'shadow-physics','definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics3D','true','shadow physics drift rejected'),
    @(12,'shadow-material-drift','shadowCollection.materialInsts[0] != shadowInstance','false','shadow material drift rejected'),
    @(12,'resource-authored-duplicate','authored[i] == authored[1 - i]','false','visual resource 4'),
    @(12,'resource-instance-duplicate','instances[i] == instances[1 - i]','false','visual resource 5'),
    @(12,'resource-physics','definition.physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics3D','true','visual resource 9'),
    @(12,'resource-definition-material','definition.material == authored[definition.materialId]','true','visual resource 12'),
    @(12,'resource-definition-instance','definition.materialInst == instances[definition.materialId]','true','visual resource 13'),
    @(12,'resource-foreign-collection','state.Collection != sourceCollection','false','visual foreign collection rejected'),
    @(12,'resource-part-bounds','part < 0 || part >= DemonWallDeathSampler.PartCount','false','visual part bounds'),
    @(12,'resource-absent','!state.Present','false','visual absent material rejected'),
    @(12,'resource-authored-key','state.Material == authored[i] ||','false ||','visual authored material key'),
    @(12,'resource-instance-key','|| state.Material == instances[i]','|| false','visual instance material key'),
    @(12,'resource-key-slot','return (uint)i + 1;','return 1;','visual authored material key'),
    @(12,'resource-instance-drift','collection.materialInsts[i] != instances[i]','false','visual resource drift 1'),
    @(12,'resource-authored-drift','collection.materials[i] != authored[i]','false','visual resource drift 2'),
    @(12,'resource-collection-drift','sourceCollection.inst != collection','false','visual resource drift 4'),
    @(13,'view-duplicate','unchecked((int)(frame.Sequence - sequence)) <= 0','unchecked((int)(frame.Sequence - sequence)) < 0','visual duplicate rejected'),
    @(13,'view-owner','frame.Enemy != enemy','false','visual wrong enemy rejected'),
    @(13,'view-validation','!DemonWallDeathWire.ValidFrame(frame)','false','visual malformed frame unchanged'),
    @(13,'view-shared-material','sprite.renderer.sharedMaterial = materials[i];','sprite.renderer.sharedMaterial = admittedMaterials[i];','visual owned material 0'),
    @(13,'view-material-reuse','materials[i] == null || materialKeys[i] != part.MaterialKey','true','visual wrap reuses material'),
    @(13,'view-material-change','materialKeys[i] != part.MaterialKey','false','visual material change and reappearance'),
    @(13,'view-override','SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX','SpriteMaterialOverrideMode.NONE','visual owned material 0'),
    @(13,'view-sprite','part.SpriteId);','0);','visual frame identity 0'),
    @(13,'view-rotation','sprite.transform.rotation = part.Rotation;',';','visual full world pose 0'),
    @(13,'view-transform-scale','sprite.transform.localScale = part.TransformScale;','sprite.transform.localScale = part.SpriteScale;','visual independent scales 0'),
    @(13,'view-sprite-scale','sprite.scale = part.SpriteScale;','sprite.scale = part.TransformScale;','visual independent scales 0'),
    @(13,'view-height','sprite.HeightOffGround = part.Height;','sprite.HeightOffGround = 0;','visual full style 0'),
    @(13,'view-color','sprite.color = part.Color;',';','visual full style 0'),
    @(13,'view-flip','sprite.FlipX = part.FlipX;','sprite.FlipX = false;','visual full style 0'),
    @(13,'view-perpendicular','sprite.IsPerpendicular = part.Perpendicular;','sprite.IsPerpendicular = false;','visual full style 0'),
    @(13,'view-tilt-old-order',$poseBeforeTilt,
        'sprite.IsPerpendicular = part.Perpendicular; sprite.transform.rotation = part.Rotation; sprite.transform.localScale = part.TransformScale;','visual native tilt step 0 part 0'),
    @(13,'view-tilt-rotation-late',$poseBeforeTilt,
        'sprite.transform.localScale = part.TransformScale; sprite.IsPerpendicular = part.Perpendicular; sprite.transform.rotation = part.Rotation;','visual native tilt step 1 part 0'),
    @(13,'view-tilt-scale-late',$poseBeforeTilt,
        'sprite.transform.rotation = part.Rotation; sprite.IsPerpendicular = part.Perpendicular; sprite.transform.localScale = part.TransformScale;','visual native tilt step 2 part 0'),
    @(13,'view-tilt-skip-same','sprite.IsPerpendicular = part.Perpendicular;','if (sprite.IsPerpendicular != part.Perpendicular) sprite.IsPerpendicular = part.Perpendicular;','visual native tilt step 1 part 0'),
    @(13,'view-depth-autonomy','sprite.ignoresTiltworldDepth = true;','sprite.ignoresTiltworldDepth = false;','visual sorting depth 0'),
    @(13,'view-sorting-layer','sprite.renderer.sortingLayerID = part.SortingLayer;',';','visual sorting depth 0'),
    @(13,'view-sorting-order','sprite.renderer.sortingOrder = part.SortingOrder;',';','visual sorting depth 0'),
    @(13,'view-layer','sprite.gameObject.layer = part.Layer;',';','visual sorting depth 0'),
    @(13,'view-hidden','sprites[i].renderer.enabled = frame.Parts[i].Visible;','sprites[i].renderer.enabled = true;','visual hidden and absent'),
    @(13,'view-absent','if (!part.Present) { DestroyPart(i); continue; }','if (!part.Present) { continue; }','visual hidden and absent'),
    @(13,'view-precision','sprite.transform.position = part.Position;',
        'sprite.transform.position = new Vector3(part.Position.x, part.Position.y, part.Position.z + part.Height - part.Height);','visual full world pose 0'),
    @(13,'view-owned-material-release','if (materials[i] != null) UnityEngine.Object.Destroy(materials[i]);',';','visual explicit disposal')
)
$results += foreach ($mutation in $visualMutants) {
    $index, $name, $before, $after, $expected = $mutation
    $source = Get-Content -LiteralPath $inputs[$index].snapshot -Raw
    if (-not $source.Contains($before)) { throw "Mutation pattern absent: $name" }
    $path = Join-Path $out ("mutant-$name.cs")
    $source.Replace($before, $after) | Set-Content -LiteralPath $path -Encoding utf8
    $resources = if ($index -eq 12) { $path } else { $inputs[12].snapshot }
    $visual = if ($index -eq 13) { $path } else { $inputs[13].snapshot }
    $result = Invoke-Case $name $inputs[0].snapshot $inputs[3].snapshot $inputs[7].snapshot $inputs[8].snapshot $resources $visual
    if ($result.exit -ne 1 -or $result.failures -lt 1 -or $result.checks -ne $baseline.checks `
        -or -not $result.text.Contains("FAIL $expected") -or $result.text.Contains('UNEXPECTED ')) {
        throw "Mutation not caught completely: $name`n$($result.text)"
    }
    $result
}
$transportMutants = @(
    @('client-role','!IsClient || !sessionStarted','!sessionStarted','transport ingress admission 0'),
    @('client-session','!sessionStarted || sessionEpoch','false || sessionEpoch','transport ingress admission 1'),
    @('client-epoch','sessionEpoch == 0','false','transport ingress admission 2'),
    @('client-session-id','wireSessionId == Guid.Empty','false','transport ingress admission 3'),
    @('client-loading','gm.IsLoadingLevel','false','transport ingress admission 5'),
    @('client-readiness','!CanCreateEnemyDummies() || !DemonWallDeathWire.Validate','!DemonWallDeathWire.Validate','transport ingress admission 7'),
    @('client-world','!object.ReferenceEquals(demonWallDeathWorld, gm.Dungeon)','object.ReferenceEquals(demonWallDeathWorld, null)','transport scope cleanup 0'),
    @('client-floor','demonWallDeathFloor != myFloor','false','transport scope cleanup 1'),
    @('client-epoch-change','demonWallDeathEpoch != sessionEpoch','false','transport scope cleanup 2'),
    @('client-session-change','demonWallDeathSession != wireSessionId','false','transport scope cleanup 3'),
    @('client-clock-finite','!DemonWallDeathWire.Finite(now) ||','false ||','transport invalid clock 0'),
    @('client-clock-order','now < demonWallDeathClock','false','transport invalid clock 4'),
    @('client-capacity','demonWallDeathStreams.Count >= DemonWallDeathReplay.MaxOwners','false','transport capacity still consumes terminal'),
    @('client-tombstone','!stream.Terminal && IsEnemyTombstoned(id)','false','transport unproven tombstone rejected'),
    @('client-descriptor','state.actor.EnemyGuid != DemonWallDeathSampler.Guid','false','transport wrong descriptor rejected'),
    @('client-descriptor-floor','state.floor != myFloor','false','transport wrong descriptor floor rejected'),
    @('client-terminal-guid','state.actor.EnemyGuid != DemonWallDeathSampler.Guid) return false;','false) return false;','transport other boss untouched'),
    @('client-terminal-role','if (!IsClient || state == null','if (state == null','transport host terminal untouched'),
    @('client-terminal-provenance','stream.Terminal = true;',';','transport packet before terminal'),
    @('client-terminal-position','Mathf.FloorToInt(state.net.x)','0','transport authoritative room position'),
    @('client-terminal-finite','!DemonWallDeathWire.Finite(state.net.x)','false','transport terminal admission 6'),
    @('client-terminal-bounds','data.CheckInBoundsAndValid(cell)','true','transport terminal admission 2'),
    @('client-terminal-room','!object.ReferenceEquals(gm.PrimaryPlayer.CurrentRoom, stream.Room)','false','transport terminal admission 5'),
    @('client-collision-others','body.CollideWithOthers = false;',';','transport synchronous collision and render disposal'),
    @('client-collision-map','body.CollideWithTileMap = false;',';','transport synchronous collision and render disposal'),
    @('client-collision-enabled','body.enabled = false;',';','transport synchronous collision and render disposal'),
    @('client-collision-velocity','body.Velocity = Vector2.zero;',';','transport synchronous collision and render disposal'),
    @('client-render-off','renderer.enabled = false;',';','transport synchronous collision and render disposal'),
    @('client-replica-disposal','UnityEngine.Object.Destroy(actor.gameObject);',';','transport synchronous collision and render disposal'),
    @('client-preterminal-view','stream.Closed || !stream.Terminal','stream.Closed','transport frame cannot kill alive replica'),
    @('client-actor-identity','!object.ReferenceEquals(state.actor, stream.Actor)','false','transport actor replacement retires'),
    @('client-readiness-hide','!CanCreateEnemyDummies() || !demonWallDeathReplay.TryGet','!demonWallDeathReplay.TryGet','transport readiness hides without retirement'),
    @('client-drawn-once','if (stream.View != null && stream.Drawn == frame.Sequence) continue;',';','transport duplicate does not reallocate'),
    @('client-view-disposal','if (stream.View != null) stream.View.Dispose();',';','transport duplicate cannot renew lease'),
    @('client-actor-release','stream.Actor = null;',';','transport explicit end releases'),
    @('client-resource-release','stream.Resources = null;',';','transport explicit end releases'),
    @('client-room-release','stream.Room = null;',';','transport explicit end releases'),
    @('client-errors-bound','++demonWallDeathErrors <= 8','++demonWallDeathErrors <= 9','transport errors bounded')
)
$results += foreach ($mutation in $transportMutants) {
    $name, $before, $after, $expected = $mutation
    $source = Get-Content -LiteralPath $inputs[15].snapshot -Raw
    if (-not $source.Contains($before)) { throw "Mutation pattern absent: $name" }
    $path = Join-Path $out ("mutant-$name.cs")
    $source.Replace($before, $after) | Set-Content -LiteralPath $path -Encoding utf8
    $result = Invoke-Case $name $inputs[0].snapshot $inputs[3].snapshot $inputs[7].snapshot $inputs[8].snapshot `
        $inputs[12].snapshot $inputs[13].snapshot $path
    if ($result.exit -ne 1 -or $result.failures -lt 1 -or $result.checks -ne $baseline.checks `
        -or -not $result.text.Contains("FAIL $expected") -or $result.text.Contains('UNEXPECTED ')) {
        throw "Mutation not caught completely: $name`n$($result.text)"
    }
    $result
}
$hostMutants = @(
    @(19,'host-scope','if (!EnsureDemonWallCaptureScope()) return;','if (false) return;','host scope cannot rewrap stale packet'),
    @(19,'host-clock-finite','!DemonWallDeathWire.Finite(now)','false','host invalid clock'),
    @(19,'host-clock-order','now < demonWallSendClock','false','host invalid clock'),
    @(19,'host-pump-once','if (demonWallSentFrame && demonWallSendFrame == workGovernor.FrameId) return;',';',
        'host receipt and once per frame'),
    @(19,'host-peer-slot','pair.Value.assignedSlot > 0',
        '(pair.Value.assignedSlot == 0 ? (pair.Value.assignedSlot = 1) : pair.Value.assignedSlot) > 0','host peer admission 0'),
    @(19,'host-peer-timeout','pair.Value.lastRx < PeerTimeout','true','host peer admission 2'),
    @(19,'host-peer-reset','capture.sentSequence[peer] = 0;',';','host replaced peer gets current sample'),
    @(19,'host-sent-sequence','capture.sentSequence[peer] == capture.','false && capture.sentSequence[peer] == capture.','host same sample sent once'),
    @(19,'host-deadline','now - capture.encodedAt >= DemonWallSendSeconds','false','host deadline uses sample not encode clock'),
    @(19,'host-freshness-origin','now - capture.updatedAt >= DemonWallSendSeconds',
        'now - demonWallSendClock >= DemonWallSendSeconds','host stale sample never encoded'),
    @(19,'host-stale-release','capture.packet = null;',';','host deadline uses sample not encode clock'),
    @(19,'host-encode-latest','capture.encodedSequence != capture.sequence','false','host latest single packet supersedes backpressure'),
    @(19,'host-material-resolver','capture.frame, capture.materialKey, out frame',
        'capture.frame, delegate(int i, DemonWallDeathSampler.SpriteState s) { return 1; }, out frame',
        'host unknown material closes instead of guessing'),
    @(19,'host-real-receipt','result == SendResult.Sent','true','host receipt and once per frame'),
    @(19,'host-hard-limit','attempts < DemonWallSendLimit','true','host hard packet limit'),
    @(19,'host-round-robin','demonWallSendCursor = (index + 1) % slots;','demonWallSendCursor = 0;',
        'host independent three peer receipts'),
    @(19,'host-reserve-units','start = Time.realtimeSinceStartup * 1000.0;',
        'start = Time.realtimeSinceStartup;','host reservation measures open phase milliseconds'),
    @(19,'host-settle-units','Time.realtimeSinceStartup * 1000.0 - start',
        'Time.realtimeSinceStartup - start','host exception settles measured milliseconds'),
    @(19,'host-error-bound','++demonWallSendErrors <= 8','++demonWallSendErrors <= 9','host errors bounded'),
    @(19,'host-clear-peers','Array.Clear(demonWallSendPeers, 0, demonWallSendPeers.Length);',';','host clear releases send state'),
    @(19,'host-clear-frame','demonWallSentFrame = false;',';','host clear releases send state'),
    @(19,'host-clear-clock','demonWallSendClock = -1f;','demonWallSendClock = 0f;','host clear releases send state'),
    @(3,'host-sample-clock','capture.updatedAt = now;','capture.updatedAt = 0;','host actual capture and material roundtrip'),
    @(3,'host-terminal-clock','capture.updatedAt = DemonWallDeathWire.Finite(now) && now >= 0 ? now : -1f;',
        'capture.updatedAt = capture.frame == null ? 0 : capture.frame.SampledAt;',
        'host end uses actual terminal clock and releases resources'),
    @(3,'host-resource-release','capture.resources = null;',';','host end uses actual terminal clock and releases resources'),
    @(3,'host-resolver-release','capture.materialKey = null;',';','host end uses actual terminal clock and releases resources'),
    @(3,'host-clear-capture','ClearDemonWallDeathSender();',';','host clear releases send state'),
    @(19,'host-encode-first','for (int pass = 0; pass < 2; pass++)',
        'for (int pass = 1; pass < 2; pass++)','host sustained captures cannot starve queued sends'),
    @(19,'host-cached-clock','capture.encodedAt = capture.updatedAt;','capture.encodedAt = now;',
        'host deadline uses sample not encode clock'),
    @(19,'host-cached-renewal','now - capture.encodedAt >= DemonWallSendSeconds',
        'now - capture.updatedAt >= DemonWallSendSeconds','host new sample cannot renew cached deadline'),
    @(19,'host-cached-receipt','capture.sentSequence[peer] = capture.encodedSequence;',
        'capture.sentSequence[peer] = capture.sequence;','host cached receipt cannot consume newer sample'),
    @(19,'host-attempt-once','capture.attemptedSequence[peer] == capture.encodedSequence','false',
        'host cached failure attempted once per frame'),
    @(19,'host-attempt-reset','Array.Clear(capture.attemptedSequence, 0, capture.attemptedSequence.Length);',
        ';','host cached failure attempted once per frame')
)
$results += foreach ($mutation in $hostMutants) {
    $index, $name, $before, $after, $expected = $mutation
    $source = Get-Content -LiteralPath $inputs[$index].snapshot -Raw
    if (-not $source.Contains($before)) { throw "Mutation pattern absent: $name" }
    $path = Join-Path $out ("mutant-$name.cs")
    $source.Replace($before, $after) | Set-Content -LiteralPath $path -Encoding utf8
    $capture = if ($index -eq 3) { $path } else { $inputs[3].snapshot }
    $hostSource = if ($index -eq 19) { $path } else { $inputs[19].snapshot }
    $result = Invoke-Case $name $inputs[0].snapshot $capture $inputs[7].snapshot $inputs[8].snapshot `
        $inputs[12].snapshot $inputs[13].snapshot $inputs[15].snapshot $hostSource
    if ($result.exit -ne 1 -or $result.failures -lt 1 -or $result.checks -ne $baseline.checks `
        -or -not $result.text.Contains("FAIL $expected") -or $result.text.Contains('UNEXPECTED ')) {
        throw "Mutation not caught completely: $name`n$($result.text)"
    }
    $result
}
foreach ($entry in $inputs) {
    if ((Get-FileHash -LiteralPath $entry.source).Hash -ne $entry.sha256 `
        -or (Get-FileHash -LiteralPath $entry.snapshot).Hash -ne $entry.sha256) { throw "Source drift: $($entry.source)" }
}
foreach ($entry in $apiInputs) {
    if ((Get-FileHash -LiteralPath $entry.source).Hash -ne $entry.sha256) { throw "API drift: $($entry.source)" }
}
[ordered]@{ status='PASS'; checks=$baseline.checks; mutants=@($results).Count; integrationChecks=$integrationChecks; realApiCompile=$true;
    nativeUnityExecution=$false; productBuilt=$false; formalPluginDeployed=$false; mutationResults=@($results) } |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "PASS $($baseline.checks) checks, $(@($results).Count) mutants, real API compile. $out"
