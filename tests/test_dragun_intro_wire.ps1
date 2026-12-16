function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\dragun-intro-wire-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$paths = @(
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerDragunIntroWire.cs')
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerBossChildrenWire.cs')
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProtocol.cs')
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerReliableStream.cs')
    (Join-Path $project 'tests\DragunIntroWireTests.cs')
)
$inputs = foreach ($path in $paths) {
    $source = $path
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{ source=$source; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash }
}
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'test.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -langversion:5 "-out:$exe" @($inputs.snapshot)
if ($LASTEXITCODE -ne 0) { throw 'Dragun intro wire compilation failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'output.txt')
if ($LASTEXITCODE -ne 0) { throw 'Dragun intro wire checks failed' }
$wire = Get-Content -LiteralPath $inputs[0].snapshot -Raw
$mutations = @(
    @('owner', 'BitConverter.ToUInt16(packet, 12) != enemy', 'false', 'foreign owner cannot finish frame'),
    @('terminal', 'if (ended || !Valid', 'if (false || !Valid', 'terminal cannot resurrect'),
    @('clone', '(byte[])packet.Clone()', 'packet', 'ingress clone'),
    @('sequence', 'if (!BossChildrenWire.IsNewer(incoming, sequence))', 'if (false)', 'old frame cannot replace'),
    @('reserved', 'packet[19] != 0', 'false', 'header or reserved corruption'),
    @('finite', '!float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= 10000f', 'true', 'nonfinite or out of bound pose'),
    @('particle-pose', 'kind == KindParticle && n == 40', 'kind == KindParticle', 'particle nonfinite or out of bound pose'),
    @('uint-seed', 'kind == KindParticle && n == 40', 'false', 'uint seed encodes:'),
    @('duplicate', 'if (!ids.Add(id)) return null;', 'ids.Add(id);', 'cross-chunk duplicate identity'),
    @('opcode', 'public const byte Message = 0xBB;', 'public const byte Message = 0xAD;', 'opcode is 0xBB'),
    @('orientation', 'AngleX = BitConverter.ToSingle(chunk, at + 52)', 'AngleX = 0f', 'particle full orientation'),
    @('orientation-finite', 'kind == KindParticle ? !Finite(BitConverter.ToSingle(packet, at + n))',
        'kind == KindParticle ? false', 'particle orientation finite'),
    @('orientation-reserved', 'BitConverter.ToUInt32(packet, at + n) != 0', 'false', 'sprite orientation extension reserved')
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
