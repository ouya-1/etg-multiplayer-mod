$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\bashellisk-death-wire-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$paths = @('src\EtgMultiplayerBashelliskDeathWire.cs','src\EtgMultiplayerBossChildrenWire.cs',
    'src\EtgMultiplayerProtocol.cs','src\EtgMultiplayerReliableStream.cs','tests\BashelliskDeathWireTests.cs')
$inputs = foreach ($path in $paths) {
    $source = Join-Path $project $path
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{ source=$source; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash }
}
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'test.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -langversion:5 "-out:$exe" @($inputs.snapshot)
if ($LASTEXITCODE -ne 0) { throw 'Bashellisk death wire compilation failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'output.txt')
if ($LASTEXITCODE -ne 0) { throw 'Bashellisk death wire checks failed' }
$wirePath = $inputs[0].snapshot
$wire = Get-Content -LiteralPath $wirePath -Raw
$mutations = @(
    @('owner', 'BitConverter.ToUInt16(packet, 12) != enemy', 'false', 'foreign owner cannot finish frame'),
    @('terminal', 'if (ended || !Valid', 'if (false || !Valid', 'terminal cannot resurrect'),
    @('clone', '(byte[])packet.Clone()', 'packet', 'ingress clone'),
    @('sequence', 'if (!BossChildrenWire.IsNewer(incoming, sequence))', 'if (false)', 'old frame cannot replace'),
    @('reserved', 'packet[19] > MaterialFormat', 'false', 'header or reserved corruption'),
    @('finite', '!float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= 10000f', 'true', 'nonfinite or out of bound pose'),
    @('particle-pose', 'kind == KindParticle && n == 40', 'kind == KindParticle', 'particle nonfinite or out of bound pose'),
    @('uint-seed', 'kind == KindParticle && n == 40', 'false', 'uint seed encodes:'),
    @('particle-transform-bounds', 'if (!Finite(value) || (kind != KindParticle && value != 0f))', 'if (kind != KindParticle && value != 0f)', 'particle full transform finite bounds'),
    @('sprite-extension', '(kind != KindParticle && value != 0f)', 'false', 'sprite cannot carry particle transform extension'),
    @('particle-orientation', 'AngleX = BitConverter.ToSingle(chunk, at + 52)', 'AngleX = 0f', 'particle full transform roundtrip'),
    @('clip-roundtrip', 'ClipLeft = BitConverter.ToSingle(chunk, at + 64)', 'ClipLeft = 0f', 'clipped bounds roundtrip'),
    @('clip-finite', 'if (!Finite(value) || (kind != KindClippedSprite && value != 0f))', 'if (kind != KindClippedSprite && value != 0f)', 'clipped bounds finite'),
    @('clip-extension', '(kind != KindClippedSprite && value != 0f)', 'false', 'plain sprite cannot carry clip extension'),
    @('clip-order', 'BitConverter.ToSingle(packet, at + 64) > BitConverter.ToSingle(packet, at + 72)', 'false', 'inverted horizontal clip rejected'),
    @('duplicate', 'if (!ids.Add(id)) return null;', 'ids.Add(id);', 'cross-chunk duplicate identity')
)
foreach ($mutation in $mutations) {
    if (!$wire.Contains($mutation[1])) { throw "Mutation target absent: $($mutation[0])" }
    $mutant = Join-Path $out ($mutation[0] + '.cs')
    $wire.Replace($mutation[1], $mutation[2]) | Set-Content -LiteralPath $mutant -Encoding utf8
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
