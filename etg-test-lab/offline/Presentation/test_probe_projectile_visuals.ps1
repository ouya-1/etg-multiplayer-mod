param([string]$EvidenceRoot)
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
if (-not $EvidenceRoot) { $EvidenceRoot = Join-Path $root 'build' }
$run = Join-Path $EvidenceRoot ('probe-projectile-visuals-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
foreach ($name in @('RealPlayProjectileVisuals.cs','ProbeProjectileVisualTests.cs','test_probe_projectile_visuals.ps1','RealPlayCapture.cs','run_real_play_probe.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $inputs
}
Get-ChildItem -LiteralPath $inputs -File | Get-FileHash | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'inputs.json') -Encoding utf8
$source = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayProjectileVisuals.cs'))
$managed = Join-Path (Split-Path $root -Parent) 'EtG_Data/Managed'
if (-not (Test-Path -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll') -PathType Leaf) -and
    (Test-Path -LiteralPath (Join-Path $root '.git') -PathType Leaf)) {
    # Linked worktrees live outside the installed mod. Reference its original FullSerializer, not a stub.
    $common = & git -C $root rev-parse --path-format=absolute --git-common-dir
    if ($LASTEXITCODE -ne 0 -or !$common) { throw 'Could not locate the main checkout for the offline managed references.' }
    $managed = Join-Path (Split-Path (Split-Path $common -Parent) -Parent) 'EtG_Data/Managed'
}
foreach ($name in @('Assembly-CSharp.dll','UnityEngine.dll','UnityEngine.CoreModule.dll')) {
    Copy-Item -LiteralPath (Join-Path $managed $name) -Destination $run
}
Get-ChildItem -LiteralPath $run -Filter '*.dll' | Get-FileHash | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'library-hashes.json') -Encoding utf8
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
function Invoke-Case([string]$Name, [string]$Text, [string]$Expected = '') {
    $cs = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($cs, $Text)
    & $csc /nologo /langversion:5 /utf8output /nowarn:0436 "/out:$exe" "-r:$run/Assembly-CSharp.dll" $cs (Join-Path $inputs 'ProbeProjectileVisualTests.cs')
    if ($LASTEXITCODE) { throw "Compilation failed $Name" }
    $log = @(& $exe (Join-Path $run "$Name-data") 2>&1)
    $exit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $run "$Name.log") -Encoding utf8
    if (-not ($log -match '^PROJECTILE-VISUAL checks=')) { throw "Incomplete case $Name" }
    if ($Expected) {
        if ($exit -eq 0 -or -not ($log -like "*$Expected*")) { throw "Mutation survived $Name" }
    } elseif ($exit -ne 0) { throw "Baseline failed: $log" }
}
Invoke-Case baseline $source
$data = Join-Path $run 'baseline-data/projectile-visuals'
$empty = Get-Content -LiteralPath (Join-Path $data 'sample.png.json') -Raw | ConvertFrom-Json
$populated = Get-Content -LiteralPath (Join-Path $data 'populated.png.json') -Raw | ConvertFrom-Json
$missing = Get-Content -LiteralPath (Join-Path $data 'missing-row.png.json') -Raw | ConvertFrom-Json
if (-not $empty.PSObject.Properties['rows'] -or $null -eq $empty.rows -or $empty.rows.Count -ne 0) {
    throw 'Serialized empty rows missing'
}
if ($populated.schema -ne 4 -or $populated.rows.Count -ne 1 -or $populated.rows[0].id -ne [uint32]::MaxValue -or
    $populated.rows[0].uvs.Count -ne 4 -or $populated.rows[0].material.properties.Count -ne 3 -or
    $populated.rows[0].material.properties[2].texture -ne 'nativePalette' -or
    $populated.rows[0].color.r -ne 0.25 -or $populated.rows[0].position.x -ne 3 -or
    $populated.rows[0].sprite -ne "quote`" slash\ newline`n $([char]0x86c7)") {
    throw 'Serialized projectile row data incomplete'
}
$hue = Get-Content -LiteralPath (Join-Path $data 'hue.png.json') -Raw | ConvertFrom-Json
if ($hue.unityTime -ne 60 -or $hue.unityUnscaledTime -ne 70 -or $hue.shaderGlobalTime.w -ne 180 -or
    $hue.rows[0].material.properties[3].name -ne '_TimeHueShiftFactor' -or
    $hue.rows[0].material.properties[3].scalar -ne 2.5) { throw 'Serialized shader timing evidence incomplete' }
if ($missing.rows.Count -ne 2 -or $missing.rows[0].error -ne 'missing-or-destroyed projectile' -or
    $null -ne $missing.rows[1].error) { throw 'Serialized missing-resource distinction lost' }
$players = Get-Content -LiteralPath (Join-Path $data 'players.png.json') -Raw | ConvertFrom-Json
if ($players.localPlayerRows.Count -ne 1 -or $players.teammateRows.Count -ne 1 -or
    $players.localPlayerRows[0].owner -ne 0 -or $players.teammateRows[0].owner -ne 5 -or
    $players.teammateRows[0].material.name -ne 'teammateMaterial') { throw 'Serialized player channels incomplete' }
$mutants = @(
    @('material-instantiated','ReadProjectileVisualMaterial(renderer.sharedMaterial)', 'ReadProjectileVisualMaterial(renderer.material)', 'FAIL shared renderer material read without instantiation'),
    @('wrong-role','role == "A" ? "hostProjectiles" : "remoteProjectiles"', '"hostProjectiles"', 'FAIL client uses remote wire identities'),
    @('unbounded','rows.Count >= 256', 'false', 'FAIL bounded snapshot rows'),
    @('hidden-truncation','capture.omittedStates = states.Count - rows.Count;', 'capture.omittedStates = 0;', 'FAIL truncation count explicit'),
    @('silenced-row','row.error = error.ToString();', 'row.error = null;', 'FAIL row failure does not discard later rows'),
    @('unknown-main-texture','material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null', 'material.GetTexture("_MainTex")', 'FAIL shader without main texture observed without unknown property access'),
    @('loading-sampled',' || GameManager.Instance.IsLoadingLevel', '', 'FAIL loading has no snapshot I/O'),
    @('legacy-serializer','fsJsonPrinter.PrettyJson(ProjectileVisualData(capture))', 'JsonUtility.ToJson(capture, true)', 'FAIL serialized empty rows present'),
    @('array-items-lost','foreach (object item in array) items.Add(ProjectileVisualData(item));', '', 'FAIL serialized populated row complete'),
    @('rows-field-lost','fields.Add(field.Name, ProjectileVisualData(field.GetValue(value)));', 'if (field.Name != "rows") fields.Add(field.Name, ProjectileVisualData(field.GetValue(value)));', 'FAIL serialized empty rows present'),
    @('nonfinite-accepted','throw new InvalidDataException("Non-finite projectile visual value");', 'return fsData.Null;', 'FAIL nonfinite evidence rejected instead of invalid JSON'),
    @('local-frame-owner','local ? (role == "A" ? 0 : Field<byte>("mySlot")) : Member<int>(frame, "owner")', 'Member<int>(frame, "owner")', 'FAIL host player identity uses sender slot not frame owner'),
    @('fixed-client-slot','Field<byte>("mySlot")', '1', 'FAIL client player identity uses actual slot'),
    @('teammate-template','Member<tk2dBaseSprite>(entry.Value, "visual")', 'Member<Projectile>(frame, "projectile").sprite', 'FAIL teammate actual visual not template sampled'),
    @('player-truncation-hidden','omitted = total - rows.Count;', 'omitted = 0;', 'FAIL player snapshot independently bounded'),
    @('hue-factor-omitted','"_TimeHueShiftFactor", ', '', 'FAIL actual hue shader properties retained'),
    @('time-normalized','unityTime = Time.time, unityUnscaledTime = Time.unscaledTime', 'unityTime = 0, unityUnscaledTime = 0', 'FAIL shader time observations retained without normalization'),
    @('global-time-inferred','Shader.GetGlobalVector("_Time")', 'new Vector4()', 'FAIL shader time observations retained without normalization')
)
foreach ($m in $mutants) {
    if (-not $source.Contains($m[1])) { throw "Missing mutation anchor $($m[0])" }
    Invoke-Case $m[0] $source.Replace($m[1], $m[2]) $m[3]
    Write-Host "MUTATION-REJECTED $($m[0])"
}
$capture = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayCapture.cs'))
$runner = [IO.File]::ReadAllText((Join-Path $inputs 'run_real_play_probe.ps1'))
if (-not $capture.Contains('CaptureProjectileVisuals(path);') -or
    -not $runner.Contains("'RealPlayProjectileVisuals.cs'") -or
    -not $runner.Contains("(Join-Path `$inputs 'RealPlayProjectileVisuals.cs')")) { throw 'Missing visual evidence wiring' }
@{ passed=$true; mutationCount=$mutants.Count; nativeUnityExecution=$false; experience='Offline only; FPS, network, stutter and stability not measured.' } | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Get-Content -LiteralPath (Join-Path $run 'baseline.log')
Write-Host "PROJECTILE-VISUAL-EVIDENCE $run"
