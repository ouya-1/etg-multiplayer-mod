$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\bashellisk-death-visual-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$paths = @('src\EtgMultiplayerBashelliskDeathVisual.cs','src\EtgMultiplayerBashelliskDeathResources.cs',
    'src\EtgMultiplayerBashelliskDeathWire.cs','src\EtgMultiplayerBossChildrenWire.cs',
    'src\EtgMultiplayerProtocol.cs','src\EtgMultiplayerReliableStream.cs',
    'src\EtgMultiplayerBashelliskDeathSampler.cs',
    'tests\BashelliskDeathResourcesTests.cs','tests\BashelliskDeathVisualTests.cs',
    'tests\BashelliskDeathResourceDiagnosticsTests.cs',
    'src\EtgMultiplayerBashelliskDeathMaterials.cs','tests\BashelliskDeathMaterialStubs.cs',
    'tests\BashelliskDeathMaterialIntegrationTests.cs')
$runnerHash = (Get-FileHash -LiteralPath $PSCommandPath).Hash
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $out 'runner.ps1')
$inputs = foreach ($path in $paths) {
    $source = Join-Path $project $path
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{ source=$source; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash }
}
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'test.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -langversion:5 -main:BashelliskDeathVisualTests "-out:$exe" @($inputs.snapshot)
if ($LASTEXITCODE -ne 0) { throw 'Bashellisk visual compilation failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'output.txt')
if ($LASTEXITCODE -ne 0) { throw 'Bashellisk visual checks failed' }
$managed = Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed'
$engineAssemblies = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll',
    'UnityEngine.PhysicsModule.dll', 'UnityEngine.Physics2DModule.dll', 'UnityEngine.ParticleSystemModule.dll') |
    ForEach-Object { $path = Join-Path $managed $_
        [pscustomobject]@{path=$path; sha256=(Get-FileHash -LiteralPath $path).Hash} }
$engineAssemblies | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'api-manifest.json') -Encoding utf8
$engineReferences = @($engineAssemblies | ForEach-Object { '-r:' + $_.path })
$realApi = Join-Path $out 'real-engine-api.dll'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -noconfig -nologo -nostdlib+ -langversion:5 -target:library `
    "-out:$realApi" @engineReferences @($inputs.snapshot | Select-Object -First 7) $inputs[10].snapshot 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'real-engine-api-compile.txt')
if ($LASTEXITCODE -ne 0) { throw 'Bashellisk real engine API compilation failed' }
'REAL-ENGINE-API-COMPILE PASS nativeUnityExecution=False'
$integrationExe = Join-Path $out 'integration.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -langversion:5 `
    -main:BashelliskDeathMaterialIntegrationTests "-out:$integrationExe" @($inputs.snapshot)
if ($LASTEXITCODE -ne 0) { throw 'Bashellisk integration compilation failed' }
$integrationOutput = & $integrationExe 2>&1 | Out-String
$integrationExit = $LASTEXITCODE
$integrationOutput | Set-Content -LiteralPath (Join-Path $out 'integration.txt') -Encoding utf8
$integrationSummary = [regex]::Matches($integrationOutput, 'BASHELLISK-INTEGRATION checks=(\d+) failures=(\d+)')
if ($integrationExit -ne 0 -or $integrationSummary.Count -ne 1 `
    -or [int]$integrationSummary[0].Groups[2].Value -ne 0 -or $integrationOutput -cmatch '(?m)^UNEXPECTED') {
    throw "Bashellisk integration failed: $integrationOutput"
}
$integrationChecks = [int]$integrationSummary[0].Groups[1].Value
$integrationMutants = @(
    @('material-callback',6,'captureMaterial == null ? null : captureMaterial(sprite)','null','peer 0/0'),
    @('material-post-setter',0,'ApplyMaterial(part, materials[part.Id]);','','peer 0/3'),
    @('material-legacy-borrow',0,'new Material(legacy)','legacy','legacy override clone protects borrowed material'),
    @('material-complex',0,'tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX',
        'tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE','peer 0/5'),
    @('material-binding-id',0,'material.MaterialId == part.Material.MaterialId','true','peer 0/13'),
    @('material-dispose-binding',0,'if (Binding != null) Binding.Dispose();','','peer 0/11'),
    @('material-dispose-legacy',0,'if (LegacyOwned != null) UnityEngine.Object.Destroy(LegacyOwned);','',
        'legacy override clone protects borrowed material'),
    @('material-preflight',1,'!materials.Valid(part.Collection, part.Sprite, part.Material.MaterialId)','false',
        'late descriptor preflight allocates nothing'),
    @('material-legacy-only',1,'if (part.Material != null)','if (false)','peer 0/13'),
    @('material-override-gate',1,'(part.Material == null && source.usesOverrideMaterial != ((part.Flags & 16) != 0))',
        '(source.usesOverrideMaterial != ((part.Flags & 16) != 0))','peer 0/0'),
    @('material-layer',0,'resource.Source.gameObject.layer : part.Material.Layer','resource.Source.gameObject.layer : 0','peer 0/4'),
    @('material-sorting-layer',0,'sprite.renderer.sortingLayerID = part.Material.SortingLayer;',
        'sprite.renderer.sortingLayerID = 0;','peer 0/4'),
    @('material-sort',0,'sprite.SortingOrder = part.Material.SortingOrder;','sprite.SortingOrder = 0;','peer 0/4'),
    @('material-ignore-tilt',0,'resource.Source.ignoresTiltworldDepth : part.Material.IgnoreTilt',
        'resource.Source.ignoresTiltworldDepth : false','peer 0/4'),
    @('material-view-cleanup',0,'foreach (SpriteMaterial material in materials.Values) material.Dispose();','','peer 0/12'),
    # #347: the runtime presentation channel is what carries a re-sorted part. The negative
    # controls below target the descriptor-free path, where nothing else can restore the value.
    @('runtime-presentation-apply',0,'sprite.ignoresTiltworldDepth = part.HasPresentation ? part.IgnoreTilt : part.Material == null',
        'sprite.ignoresTiltworldDepth = false ? part.IgnoreTilt : part.Material == null','legacy capture 2'),
    @('runtime-presentation-encode',2,'Array.Copy(BitConverter.GetBytes(p.SortingLayer), 0, packet, at + 56, 4);',
        'Array.Copy(BitConverter.GetBytes(0), 0, packet, at + 56, 4);','legacy runtime sorting reaches the peer'),
    @('vfx-schema-kind',10,'int kind = vfxSchema
                ? (source.shader == shaders[VfxCutout] ? VfxCutout',
        'int kind = vfxSchema
                ? (source.shader == shaders[VfxCutout] ? Lit','legacy capture 0'),
    @('runtime-presentation-flag',6,'part.Flags |= BashelliskDeathWire.FlagRuntimePresentation;',
        '','legacy runtime sorting reaches the peer'),
    @('shadow-candidate-presentation-gate',1,'if (found != null && !object.ReferenceEquals(found.Source, source)',
        'if (false','shadow candidates still ambiguous without presentation'),
    @('runtime-presentation-layer',0,'sprite.gameObject.layer = part.Layer;',
        'sprite.gameObject.layer = 0;','shadow candidates resolve with runtime presentation')
)
$integrationResults = foreach ($m in $integrationMutants) {
    $sourceIndex = [int]$m[1]
    $text = Get-Content -LiteralPath $inputs[$sourceIndex].snapshot -Raw
    if (!$text.Contains($m[2])) { throw "Integration mutation target absent: $($m[0])" }
    $path = Join-Path $out ($m[0] + '.cs')
    $text.Replace($m[2], $m[3]) | Set-Content -LiteralPath $path -Encoding utf8
    $sources = @($inputs.snapshot)
    $sources[$sourceIndex] = $path
    $target = Join-Path $out ($m[0] + '.exe')
    & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -langversion:5 `
        -main:BashelliskDeathMaterialIntegrationTests "-out:$target" @sources |
        Set-Content -LiteralPath (Join-Path $out ($m[0] + '-compile.txt')) -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "Integration mutant compile failed: $($m[0])" }
    $output = & $target 2>&1 | Out-String
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out ($m[0] + '.txt')) -Encoding utf8
    $summary = [regex]::Matches($output, 'BASHELLISK-INTEGRATION checks=(\d+) failures=(\d+)')
    if ($exit -ne 1 -or $summary.Count -ne 1 -or [int]$summary[0].Groups[1].Value -ne $integrationChecks `
        -or [int]$summary[0].Groups[2].Value -lt 1 -or !$output.Contains('FAIL ' + $m[4]) `
        -or $output -cmatch '(?m)^UNEXPECTED') { throw "Integration mutant incomplete: $($m[0]): $output" }
    [pscustomobject]@{name=$m[0]; exit=$exit; checks=[int]$summary[0].Groups[1].Value
        failures=[int]$summary[0].Groups[2].Value; expected=$m[4]}
}
$mutants = @(
    @('owner', 'frame.Enemy != enemy', 'false', 'foreign owner'),
    @('terminal', 'if (disposed || frame == null', 'if (false || frame == null', 'terminal cannot reopen'),
    @('destroy', 'UnityEngine.Object.Destroy(sprite.gameObject);', '', 'removed part only'),
    @('particle-restart', ' || part.Age < effect.Age', '', 'newer frame age rollback restarts pooled effect with same seed'),
    @('particle-zero-seed', 'if (!effect.Seeded || effect.Seed != seed)', 'if (seed != 0 && (!effect.Seeded || effect.Seed != seed))', 'zero seed replaces previous nonzero seed'),
    @('particle-awake', 'UnityEngine.Object.DestroyImmediate(behaviour);', 'behaviour.enabled = false;', 'native killer removed only from inactive clone'),
    @('particle-create-cleanup', 'catch { UnityEngine.Object.Destroy(staging); throw; }', 'catch { throw; }', 'particle initialization failure destroys staging'),
    @('scale', 'sprite.scale = new Vector3(part.SpriteScaleX, part.SpriteScaleY, 1);', '', 'pose fields'),
    @('captured-particle-hidden', 'Kind = BashelliskDeathWire.KindParticle, Flags = 1', 'Kind = BashelliskDeathWire.KindParticle, Flags = 0', 'captured visible particle remains visible after roundtrip', 6),
    @('captured-particle-orientation', 'Quaternion.Euler(part.AngleX, part.AngleY, part.Angle)', 'Quaternion.Euler(0, 0, part.Angle)', 'captured particle full world orientation and scale survive roundtrip'),
    @('captured-particle-scale', 'new Vector3(part.ScaleX, part.ScaleY, part.ScaleZ)', 'new Vector3(part.ScaleX, part.ScaleY, 1)', 'captured particle full world orientation and scale survive roundtrip'),
    @('sample-particle-orientation', 'AngleX = t.eulerAngles.x', 'AngleX = 0', 'captured particle full world orientation and scale survive roundtrip', 6),
    @('clipped-bounds', 'clipped.clipBottomLeft = new Vector2(part.ClipLeft, part.ClipBottom);', '', 'clipped host bounds and depth survive roundtrip'),
    @('clipped-upper-bounds', 'clipped.clipTopRight = new Vector2(part.ClipRight, part.ClipTop);', '', 'clipped host bounds and depth survive roundtrip'),
    @('clipped-type-rebind', '&& (sprite is tk2dClippedSprite) != (part.Kind == BashelliskDeathWire.KindClippedSprite)', '&& false', 'clipped to plain replaces component'),
    @('clipped-detach', 'effectSprites.Add(sprite);', '', 'detached clipped child retains stable identity and host clipping', 6),
    @('clipped-sample-bounds', 'ClipLeft = clipped == null ? 0f : clipped.clipBottomLeft.x', 'ClipLeft = 0f', 'clipped host bounds and depth survive roundtrip', 6)
)
foreach ($m in $mutants) {
    $sourceIndex = if ($m.Count -gt 4) { [int]$m[4] } else { 0 }
    $text = Get-Content -LiteralPath $inputs[$sourceIndex].snapshot -Raw
    if (!$text.Contains($m[1])) { throw "Mutation target absent: $($m[0])" }
    $path = Join-Path $out ($m[0] + '.cs')
    $text.Replace($m[1], $m[2]) | Set-Content -LiteralPath $path -Encoding utf8
    $target = Join-Path $out ($m[0] + '.exe')
    $sources = @($inputs.snapshot)
    $sources[$sourceIndex] = $path
    & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -langversion:5 -main:BashelliskDeathVisualTests "-out:$target" @sources
    if ($LASTEXITCODE -ne 0) { throw "Mutant compile failed: $($m[0])" }
    $output = & $target 2>&1 | Out-String
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out ($m[0] + '.txt')) -Encoding utf8
    if ($exit -eq 0 -or !$output.Contains($m[3])) { throw "Mutant not detected: $($m[0]): $output" }
}
"MUTANTS $($mutants.Count) detected"
$diagnosticExe = Join-Path $out 'diagnostics.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -langversion:5 `
    -main:BashelliskDeathResourceDiagnosticsTests "-out:$diagnosticExe" @($inputs.snapshot)
if ($LASTEXITCODE -ne 0) { throw 'Bashellisk diagnostics compilation failed' }
$diagnosticOutput = & $diagnosticExe 2>&1 | Out-String
$diagnosticExit = $LASTEXITCODE
$diagnosticOutput | Set-Content -LiteralPath (Join-Path $out 'diagnostics.txt') -Encoding utf8
$baseline = [regex]::Match($diagnosticOutput, 'BASHELLISK-DIAGNOSTICS checks=(\d+) failures=(\d+)')
if ($diagnosticExit -ne 0 -or !$baseline.Success -or [int]$baseline.Groups[2].Value -ne 0 `
    -or $diagnosticOutput -cmatch '(?m)^UNEXPECTED') { throw "Bashellisk diagnostics failed: $diagnosticOutput" }
$diagnosticChecks = [int]$baseline.Groups[1].Value
$diagnosticMutants = @(
    @('resource-context', 1, 'DescribeFailure(part)', '"omitted"', 'failure has exact wire identity'),
    @('resource-id', 1, 'text.Append("part=").Append(part.Id)', 'text.Append("part=").Append(0)', 'failure has exact wire identity'),
    @('resource-key', 1, 'part.Collection.ToString("X8")', '"00000000"', 'failure has exact wire identity'),
    @('resource-flags', 1, '.Append(" flags=").Append(part.Flags)', '.Append(" flags=").Append(0)', 'failure has exact wire identity'),
    @('resource-renderer-count', 1, 'if (source == null || source.renderer == null) continue;', 'if (source == null) continue;', 'missing renderer is distinguished'),
    @('resource-kind-count', 1, 'if ((source is tk2dClippedSprite) != (part.Kind == BashelliskDeathWire.KindClippedSprite))', 'if (false)', 'kind mismatch is distinguished'),
    @('resource-override-count', 1, 'if (source.usesOverrideMaterial != ((part.Flags & 16) != 0)) continue;', 'if (false) continue;', 'override mismatch is distinguished'),
    @('resource-detail-cap', 1, 'i < entries.Count && i < 4', 'i < entries.Count', 'candidate details are bounded'),
    @('resource-name-cap', 1, 'Math.Min(value.Length, 48)', 'value.Length', 'candidate names are bounded and single line'),
    @('resource-name-sanitize', 1, "char.IsControl(c) || c == '{' || c == '}' || c == '[' || c == ']'", 'false', 'candidate names are bounded and single line'),
    @('resource-inner', 1, 'DescribeFailure(part) + "]", error)', 'DescribeFailure(part) + "]")', 'resolver preserves original exception'),
    @('resource-particle-count', 1, '.Append(" particleCandidates=").Append(particleCount)', '.Append(" particleCandidates=").Append(-1)', 'particle failure uses particle candidates'),
    @('frame-sequence', 0, 'frame.Sequence + " index="', '0 + " index="', 'frame failure identifies owner sequence and index'),
    @('frame-index', 0, '+ frame.Sequence + " index=" + i', '+ frame.Sequence + " index=" + 0', 'frame failure identifies owner sequence and index'),
    @('frame-inner', 0, '+ " parts=" + frame.Parts.Length + "; " + error.Message, error)', '+ " parts=" + frame.Parts.Length + "; " + error.Message)', 'frame failure preserves exception chain')
)
$diagnosticResults = foreach ($m in $diagnosticMutants) {
    $sourceIndex = [int]$m[1]
    $text = Get-Content -LiteralPath $inputs[$sourceIndex].snapshot -Raw
    if (!$text.Contains($m[2])) { throw "Diagnostic mutation target absent: $($m[0])" }
    $path = Join-Path $out ($m[0] + '.cs')
    $text.Replace($m[2], $m[3]) | Set-Content -LiteralPath $path -Encoding utf8
    $sources = @($inputs.snapshot)
    $sources[$sourceIndex] = $path
    $target = Join-Path $out ($m[0] + '.exe')
    & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -langversion:5 `
        -main:BashelliskDeathResourceDiagnosticsTests "-out:$target" @sources | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Diagnostic mutant compile failed: $($m[0])" }
    $output = & $target 2>&1 | Out-String
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out ($m[0] + '.txt')) -Encoding utf8
    $summary = [regex]::Matches($output, 'BASHELLISK-DIAGNOSTICS checks=(\d+) failures=(\d+)')
    if ($exit -ne 1 -or $summary.Count -ne 1 -or [int]$summary[0].Groups[1].Value -ne $diagnosticChecks `
        -or [int]$summary[0].Groups[2].Value -lt 1 -or !$output.Contains('FAIL ' + $m[4]) `
        -or $output -cmatch '(?m)^UNEXPECTED') { throw "Diagnostic mutant incomplete: $($m[0]): $output" }
    [pscustomobject]@{name=$m[0]; exit=$exit; checks=[int]$summary[0].Groups[1].Value
        failures=[int]$summary[0].Groups[2].Value; expected=$m[4]}
}
foreach ($input in $inputs) {
    if ((Get-FileHash -LiteralPath $input.source).Hash -ne $input.sha256 `
        -or (Get-FileHash -LiteralPath $input.snapshot).Hash -ne $input.sha256) {
        throw "Bashellisk visual input drift: $($input.source)"
    }
}
if ((Get-FileHash -LiteralPath $PSCommandPath).Hash -ne $runnerHash `
    -or (Get-FileHash -LiteralPath (Join-Path $out 'runner.ps1')).Hash -ne $runnerHash) {
    throw 'Bashellisk visual runner drift'
}
foreach ($assembly in $engineAssemblies) {
    if ((Get-FileHash -LiteralPath $assembly.path).Hash -ne $assembly.sha256) {
        throw "Bashellisk visual assembly drift: $($assembly.path)"
    }
}
[pscustomobject]@{ status='PASS'; diagnosticChecks=$diagnosticChecks; diagnosticMutants=@($diagnosticResults)
    legacyVisualMutants=$mutants.Count; realApiCompile=$true; nativeUnityExecution=$false
    integrationChecks=$integrationChecks; integrationMutants=@($integrationResults)
    runnerSha256=$runnerHash; sourceDrift=0; assemblyDrift=0; productBuilt=$false; formalPluginDeployed=$false } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
"DIAGNOSTICS PASS checks=$diagnosticChecks mutants=$($diagnosticResults.Count)"
"INTEGRATION PASS checks=$integrationChecks mutants=$($integrationResults.Count)"
"EVIDENCE $out"
