$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\dragun-intro-resources-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$paths = @('src\EtgMultiplayerDragunIntroResources.cs','src\EtgMultiplayerDragunIntroWire.cs',
    'src\EtgMultiplayerBossChildrenWire.cs','src\EtgMultiplayerProtocol.cs','src\EtgMultiplayerReliableStream.cs',
    'tests\DragunIntroResourcesTests.cs')
$inputs = foreach ($path in $paths) {
    $source = Join-Path $project $path
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{ source=$source; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash }
}
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'test.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -langversion:5 "-out:$exe" @($inputs.snapshot)
if ($LASTEXITCODE -ne 0) { throw 'Dragun intro resources compilation failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'output.txt')
if ($LASTEXITCODE -ne 0) { throw 'Dragun intro resources checks failed' }
$source = Get-Content -LiteralPath $inputs[0].snapshot -Raw
$mutations = @(
    @('controller', 'if (prefab.GetComponent<DraGunIntroDoer>() == null && prefab.GetComponent<DraGunController>() == null)',
        'if (false)', 'Dragun native controllers missing'),
    @('othervfx', 'if (animator != null && animator.OtherVFX != null)', 'if (false)', 'Dragun resource not declared'),
    @('purevisual', 'if (!ParticlePrefabSafe(renderer.gameObject))', 'if (false)', 'not a pure visual'),
    @('declared', 'if (!resources.TryGetValue(part.Collection, out entries))', 'if (false) entries = entries;', 'resource not declared'),
    @('ambiguous', 'if (!object.ReferenceEquals(prior.Collection, collection))', 'if (false)', 'collection identity ambiguous'),
    @('layer-filter', 'if (part.Layer != DragunIntroWire.NoLayer && source.gameObject.layer != part.Layer)',
        'if (false)', 'Dragun material or layer ambiguous'),
    @('prefab-not-live', 'foreach (GameObject particle in liveParticles)', 'foreach (GameObject particle in particles)',
        'declared particle prefab is not a live particle')
)
foreach ($mutation in $mutations) {
    if (!$source.Contains($mutation[1])) { throw "Mutation target absent: $($mutation[0])" }
    $mutant = Join-Path $out ($mutation[0] + '.cs')
    $source.Replace($mutation[1], $mutation[2]) | Set-Content -LiteralPath $mutant -Encoding utf8
    $mutantExe = Join-Path $out ($mutation[0] + '.exe')
    & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -langversion:5 "-out:$mutantExe" $mutant @($inputs.snapshot | Select-Object -Skip 1)
    if ($LASTEXITCODE -ne 0) { throw "Mutant compilation failed: $($mutation[0])" }
    $output = & $mutantExe 2>&1 | Out-String
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out ($mutation[0] + '.txt')) -Encoding utf8
    if ($exit -eq 0 -or !$output.Contains($mutation[3])) { throw "Mutant not detected as expected: $($mutation[0]): $output" }
}
"MUTANTS $($mutations.Count) detected"
"EVIDENCE $out"
