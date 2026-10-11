$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\bashellisk-death-sampler-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$paths = @('src\EtgMultiplayerBashelliskDeathSampler.cs','src\EtgMultiplayerBashelliskDeathWire.cs',
    'src\EtgMultiplayerBossChildrenWire.cs','src\EtgMultiplayerProtocol.cs',
    'src\EtgMultiplayerReliableStream.cs','tests\BashelliskDeathSamplerTests.cs')
$inputs = foreach ($path in $paths) {
    $source = Join-Path $project $path
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{ source=$source; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash }
}
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'test.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -langversion:5 "-out:$exe" @($inputs.snapshot)
if ($LASTEXITCODE -ne 0) { throw 'Bashellisk sampler compilation failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'output.txt')
if ($LASTEXITCODE -ne 0) { throw 'Bashellisk sampler checks failed' }
$text = Get-Content -LiteralPath $inputs[0].snapshot -Raw
$mutants = @(
    @('visibility-end', 'alive |= root.activeInHierarchy;',
        'alive |= root.activeInHierarchy && Array.Exists(root.GetComponentsInChildren<Renderer>(true), delegate(Renderer r) { return r.enabled; });',
        'hidden live root must not end'),
    @('identity', 'object.ReferenceEquals(prior, sprite)', 'false', 'identity survives reordered traversal'),
    @('particle-identity', 'object.ReferenceEquals(prior, effect)', 'false', 'particle identity stable across repeated native samples'),
    @('particle-resource', 'particleInstances[effect].name', 'effect.name', 'particle resource uses authored identity'),
    @('particle-detached', 'observedRoots.Add(instance);', '{}', 'detached native particle continues'),
    @('particle-clone-path', '!string.Equals(actual.gameObject.name, path[i].gameObject.name, StringComparison.Ordinal)',
        'false', 'clone path mismatch'),
    @('particle-clone-binding', 'particleInstances[binding.Key] = binding.Value;', '// omitted',
        'native particle renderer is not represented'),
    @('particle-visible', 'Kind = BashelliskDeathWire.KindParticle, Flags = 1, Sprite = 0',
        'Kind = BashelliskDeathWire.KindParticle, Flags = 0, Sprite = 0', 'visible native particle carries visible flag')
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
