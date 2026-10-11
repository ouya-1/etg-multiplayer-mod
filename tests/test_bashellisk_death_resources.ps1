$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\bashellisk-death-resources-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$paths = @('src\EtgMultiplayerBashelliskDeathResources.cs','src\EtgMultiplayerBashelliskDeathWire.cs',
    'src\EtgMultiplayerBossChildrenWire.cs','src\EtgMultiplayerProtocol.cs',
    'src\EtgMultiplayerReliableStream.cs','tests\BashelliskDeathResourcesTests.cs',
    'src\EtgMultiplayerBashelliskDeathMaterials.cs','tests\BashelliskDeathMaterialStubs.cs')
$inputs = foreach ($path in $paths) {
    $source = Join-Path $project $path
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{ source=$source; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash }
}
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'test.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -langversion:5 "-out:$exe" @($inputs.snapshot)
if ($LASTEXITCODE -ne 0) { throw 'Bashellisk resources compilation failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'output.txt')
if ($LASTEXITCODE -ne 0) { throw 'Bashellisk resources checks failed' }
$text = Get-Content -LiteralPath $inputs[0].snapshot -Raw
$mutants = @(
    @('head-pool', 'AddPool(death.HeadVfx);', '', 'not declared'),
    @('collider', 'if (definition.physicsEngine ==', 'if (false && definition.physicsEngine ==', 'Expected creates collider'),
    @('ambiguity', 'if (found != null &&', 'if (false &&', 'Expected ambiguous'),
    @('clipped-collider', 'if (clipped != null && clipped.CreateBoxCollider)', 'if (false)', 'Expected clipped resource creates collider')
)
foreach ($m in $mutants) {
    if (!$text.Contains($m[1])) { throw "Mutation target absent: $($m[0])" }
    $path = Join-Path $out ($m[0] + '.cs')
    $text.Replace($m[1], $m[2]) | Set-Content -LiteralPath $path -Encoding utf8
    $target = Join-Path $out ($m[0] + '.exe')
    & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -langversion:5 "-out:$target" $path @($inputs.snapshot | Select-Object -Skip 1)
    if ($LASTEXITCODE -ne 0) { throw "Mutant compile failed: $($m[0])" }
    $output = & $target 2>&1 | Out-String
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out ($m[0] + '.txt')) -Encoding utf8
    if ($exit -eq 0 -or !$output.Contains($m[3])) { throw "Mutant not detected: $($m[0]): $output" }
}
"MUTANTS $($mutants.Count) detected"
"EVIDENCE $out"
