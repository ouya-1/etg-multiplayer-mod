param([string]$GameDirectory)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\dragun-intro-sampler-visual-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$paths = @('src\EtgMultiplayerDragunIntroSampler.cs','src\EtgMultiplayerDragunIntroVisual.cs',
    'src\EtgMultiplayerDragunIntroResources.cs','src\EtgMultiplayerDragunIntroWire.cs',
    'src\EtgMultiplayerBossChildrenWire.cs','src\EtgMultiplayerProtocol.cs','src\EtgMultiplayerReliableStream.cs',
    'src\EtgMultiplayerReplaySpriteMesh.cs','tests\DragunIntroSamplerVisualTests.cs')
$inputs = foreach ($path in $paths) {
    $source = Join-Path $project $path
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{ source=$source; snapshot=$copy }
}
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'test.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -langversion:5 "-out:$exe" @($inputs.snapshot)
if ($LASTEXITCODE -ne 0) { throw 'Dragun intro sampler/visual compilation failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'output.txt')
if ($LASTEXITCODE -ne 0) { throw 'Dragun intro sampler/visual checks failed' }
# Worktrees live under <game root>\multiplayer_mod\.claude\worktrees\<lane>, so the game
# root is not the project's parent there; walk up until the managed folder is found.
$managed = Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed'
if ($GameDirectory) { $managed = Join-Path $GameDirectory 'EtG_Data\Managed' }
if (!(Test-Path (Join-Path $managed 'mscorlib.dll'))) {
    $candidate = $project
    while ($candidate -and !(Test-Path (Join-Path $candidate 'EtG_Data\Managed\mscorlib.dll'))) {
        $next = Split-Path -Parent $candidate
        if ($next -eq $candidate) { $candidate = $null; break }
        $candidate = $next
    }
    if (!$candidate) { throw 'EtG_Data\Managed not found above the project' }
    $managed = Join-Path $candidate 'EtG_Data\Managed'
}
$engineReferences = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll',
    'UnityEngine.PhysicsModule.dll', 'UnityEngine.Physics2DModule.dll', 'UnityEngine.ParticleSystemModule.dll') |
    ForEach-Object { '-r:' + (Join-Path $managed $_) }
$realApi = Join-Path $out 'real-engine-api.dll'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -noconfig -nologo -nostdlib+ -langversion:5 -target:library `
    "-out:$realApi" @engineReferences @($inputs.snapshot | Select-Object -First 8) 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'real-engine-api-compile.txt')
if ($LASTEXITCODE -ne 0) { throw 'Dragun real engine API compilation failed' }
'REAL-ENGINE-API-COMPILE PASS nativeUnityExecution=False'
$sampler = Get-Content -LiteralPath $inputs[0].snapshot -Raw
$visualText = Get-Content -LiteralPath $inputs[1].snapshot -Raw
$mutations = @(
    @('sampler-particles', 'throw new InvalidOperationException("Dragun native particle renderer is not represented: " + renderer.name);',
        'parts.Add(null);', 'FAIL'),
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
    @('sampler-layer', "part.Layer = layer >= 0 && layer < DragunIntroWire.NoLayer`n                            ? (byte)layer : DragunIntroWire.NoLayer;",
        'part.Layer = DragunIntroWire.NoLayer;',
        'the frame carries the sampled layer'),
    @('particle-visibility', 'part.Flags = (byte)((renderer.enabled && effect.activeInHierarchy) ? 1 : 0);',
        'part.Flags = 0;', 'captured particle visible'),
    @('override-borrowed-write', 'view.OwnedMaterial = sourceMaterial == null ? null : new Material(sourceMaterial);',
        'view.OwnedMaterial = sourceMaterial;', 'override source texture remains borrowed and unchanged'),
    @('override-complex-atlas', 'else if (drawn.OverrideMaterialMode == tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE)',
        'else if (drawn.usesOverrideMaterial)', 'COMPLEX keeps authored texture instead of atlas'),
    @('override-dispose', 'if (view.OwnedMaterial != null) UnityEngine.Object.Destroy(view.OwnedMaterial);',
        '', 'source replacement retires only owned materials')
)
foreach ($mutation in $mutations) {
    $target = if ($sampler.Contains($mutation[1])) { 0 }
        elseif ($visualText.Contains($mutation[1])) { 1 }
        else { throw "Mutation target absent: $($mutation[0])" }
    $text = if ($target -eq 0) { $sampler } else { $visualText }
    $mutant = Join-Path $out ($mutation[0] + '.cs')
    $text.Replace($mutation[1], $mutation[2]) | Set-Content -LiteralPath $mutant -Encoding utf8
    $mutantExe = Join-Path $out ($mutation[0] + '.exe')
    $others = @($inputs.snapshot | Where-Object { $_ -ne $inputs[$target].snapshot })
    & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -langversion:5 "-out:$mutantExe" $mutant @($others)
    if ($LASTEXITCODE -ne 0) { throw "Mutant compilation failed: $($mutation[0])" }
    $output = & $mutantExe 2>&1 | Out-String
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out ($mutation[0] + '.txt')) -Encoding utf8
    if ($exit -eq 0 -or !$output.Contains($mutation[3])) { throw "Mutant not detected as expected: $($mutation[0]): $output" }
}
"MUTANTS $($mutations.Count) detected"
"EVIDENCE $out"
