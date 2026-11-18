#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$Revision,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or (Test-Path -LiteralPath $out)) { throw 'FRESH_ABSOLUTE_OUTPUT_REQUIRED' }
$common = git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir
$native = Join-Path (Split-Path $common -Parent) 'decompiled'
$controller = Get-Content -LiteralPath (Join-Path $native 'DraGunController.cs') -Raw
$script = Get-Content -LiteralPath (Join-Path $native 'DraGunSpotlight1.cs') -Raw
$update = [regex]::Match($controller, '(?s)\t\tif \(SpotlightEnabled\).*?(?=\t\tif \(isAdvanced \|\|)').Value
$activation = [regex]::Match($script, '(?s)\t\tyield return Wait\(30\);.*?(?=\t\tStartTask\(UpdateSpotlightShrink)').Value
if (-not $update -or -not $activation) { throw 'NATIVE_SPOTLIGHT_SOURCE_MISSING' }
$activation = $activation.Replace('base.BulletBank.aiActor', 'BulletBank')
$shrink = [regex]::Match($script, '(?ms)^\tprivate IEnumerator UpdateSpotlightShrink\(\).*?^\t\}').Value
if (-not $shrink) { throw 'NATIVE_SPOTLIGHT_SHRINK_MISSING' }
$shrink = $shrink.Replace('private IEnumerator UpdateSpotlightShrink()', 'public IEnumerator Shrink()').Replace('base.Tick', 'Tick').Replace('base.BulletBank.GetComponent<DraGunController>()', 'controller')
$null = New-Item -ItemType Directory -Path $out
$source = "using UnityEngine; using System.Collections; public partial class DraGunController { public void UpdateSpotlight() { $update } } public partial class SpotlightAttackInput { public IEnumerator Activate() { var dragunController=controller; $activation } $shrink }"
$inputPath = Join-Path $out 'NativeSpotlightInput.cs'
[IO.File]::WriteAllText($inputPath, $source, [Text.UTF8Encoding]::new($false))
$paths = @('EtgMultiplayerDragunIntroSampler.cs','EtgMultiplayerDragunIntroVisual.cs','EtgMultiplayerDragunIntroResources.cs',
    'EtgMultiplayerDragunIntroWire.cs','EtgMultiplayerBossChildrenWire.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerReliableStream.cs')
if (!$Revision -or (git -C $PSScriptRoot ls-tree --name-only $Revision -- src/EtgMultiplayerReplaySpriteMesh.cs)) {
    $paths += 'EtgMultiplayerReplaySpriteMesh.cs'
}
$sources = @($paths | ForEach-Object {
    if (!$Revision) { Join-Path $SourceDirectory $_ }
    else {
        $lines = git -C $PSScriptRoot show "${Revision}:src/$_"
        if ($LASTEXITCODE) { throw "Missing source in $Revision" }
        $snapshot = Join-Path $out $_
        [IO.File]::WriteAllText($snapshot, ($lines -join "`n"), [Text.UTF8Encoding]::new($false))
        $snapshot
    }
})
$sources += Join-Path $PSScriptRoot 'DragunIntroSamplerVisualTests.cs'
$sources += $inputPath
$compiler = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$exe = Join-Path $out 'tests.exe'
& $compiler -nologo -noconfig -utf8output -langversion:5 -r:System.dll -r:System.Core.dll "-out:$exe" @sources 2>&1 | Tee-Object -FilePath (Join-Path $out 'compile.log')
if ($LASTEXITCODE) { throw 'DRAGUN_SAMPLER_VISUAL_COMPILE_FAILED' }
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $out 'test.log')
if ($LASTEXITCODE) { throw 'DRAGUN_SAMPLER_VISUAL_TEST_FAILED' }
if ($Revision) { return }
$mutations = @(
    @('sampler-particles', 'throw new InvalidOperationException("Dragun native particle renderer is not represented: " + renderer.name);', 'parts.Add(null);', 'FAIL'),
    @('sampler-ended', 'frame.Ended = completed && !alive;', 'frame.Ended = false;', 'terminates'),
    @('sampler-sequence', 'if (++sequence == 0) ++sequence;', ';', 'not representable'),
    @('visual-newer', 'if (!BossChildrenWire.IsNewer(frame.Sequence, sequence))', 'if (false)', 'frame is not newer'),
    @('visual-enemy', 'if (frame.Enemy != enemy)', 'if (false)', 'frame enemy mismatch'),
    @('visual-resolve-before-render', 'resolved[i] = resources.Resolve(part);', 'resolved[i] = null;', 'FAIL'),
    @('sprite-frame', 'drawn.SetSprite(resource.Collection, part.Sprite);', '', 'existing poof advances authoritative frame'),
    @('sprite-scale', 'new Vector3(part.SpriteScaleX, part.SpriteScaleY, 1f)', 'new Vector3(part.ScaleX, part.ScaleY, 1f)', 'sprite and transform scales independent'),
    @('sprite-renderer', 'if (represented.Contains(renderer)) continue;', '', 'non-sprite renderer is not represented'),
    @('particle-capture-rotation', 'part.AngleX = effect.transform.eulerAngles.x;', 'part.AngleX = 0f;', 'captured particle full orientation'),
    @('particle-draw-rotation', 'Quaternion.Euler(part.AngleX, part.AngleY, part.Angle)', 'Quaternion.Euler(0f, 0f, part.Angle)', 'captured particle full orientation'),
    @('particle-zero-seed', 'effect.System.randomSeed = seed;', 'if (seed != 0) effect.System.randomSeed = seed;', 'pooled restart and zero seed'),
    @('particle-clock', 'effect.System.Pause(true);', 'effect.System.Play();', 'paused at authoritative age'),
    @('sampler-layer', "part.Layer = layer >= 0 && layer < DragunIntroWire.NoLayer`n                            ? (byte)layer : DragunIntroWire.NoLayer;", 'part.Layer = DragunIntroWire.NoLayer;', 'the frame carries the sampled layer'),
    @('particle-visibility', 'part.Flags = (byte)((renderer.enabled && effect.activeInHierarchy) ? 1 : 0);', 'part.Flags = 0;', 'captured particle visible'),
    @('override-borrowed-write', 'view.OwnedMaterial = sourceMaterial == null ? null : new Material(sourceMaterial);', 'view.OwnedMaterial = sourceMaterial;', 'override source texture remains borrowed and unchanged'),
    @('override-complex-atlas', 'else if (drawn.OverrideMaterialMode == tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE)', 'else if (drawn.usesOverrideMaterial)', 'COMPLEX keeps authored texture instead of atlas'),
    @('override-dispose', 'if (view.OwnedMaterial != null) UnityEngine.Object.Destroy(view.OwnedMaterial);', '', 'source replacement retires only owned materials')
)
foreach ($mutation in $mutations) {
    $target = if ($mutation[0] -match '^(sampler|sprite-renderer|particle-capture|particle-visibility)') { $sources[0] } else { $sources[1] }
    $text = [IO.File]::ReadAllText($target).Replace("`r`n", "`n")
    if (!$text.Contains($mutation[1])) { throw "Mutation target missing: $($mutation[0])" }
    $mutant = Join-Path $out ($mutation[0] + '.cs')
    [IO.File]::WriteAllText($mutant, $text.Replace($mutation[1], $mutation[2]), [Text.UTF8Encoding]::new($false))
    $mutantExe = Join-Path $out ($mutation[0] + '.exe')
    $others = @($sources | Where-Object { $_ -ne $target })
    & $compiler -nologo -noconfig -utf8output -langversion:5 -r:System.dll -r:System.Core.dll "-out:$mutantExe" $mutant @others 2>&1 |
        Set-Content -LiteralPath (Join-Path $out ($mutation[0] + '-compile.log')) -Encoding utf8
    if ($LASTEXITCODE) { throw "Mutant compilation failed: $($mutation[0])" }
    $output = & $mutantExe 2>&1 | Out-String
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out ($mutation[0] + '.log')) -Encoding utf8
    if ($exit -eq 0 -or !$output.Contains($mutation[3])) { throw "Mutant not detected as expected: $($mutation[0]): $output" }
}
"MUTANTS $($mutations.Count) detected"
"EVIDENCE $out"
