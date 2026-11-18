param([string]$Baseline = '53e86787')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/frame-parity-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
$file = 'src/EtgMultiplayerBashelliskDeathWire.cs'
$legacy = git -C $root show "${Baseline}:$file"
if ($LASTEXITCODE) { throw 'Baseline unavailable' }
$old = Join-Path $out 'BaselineWire.cs'
[IO.File]::WriteAllText($old, ($legacy -join "`n").Replace('BashelliskDeathWire','BaselineWire'))
$files = @($old) + @('BashelliskDeathWire','BossChildrenWire','Protocol','ReliableStream' | ForEach-Object { Join-Path $root "src/EtgMultiplayer$_.cs" })
Add-Type -Path $files -IgnoreWarnings
$before = [EtgMultiplayer.BaselineWire+Frame]::new()
$after = [EtgMultiplayer.BashelliskDeathWire+Frame]::new()
$before.Sequence = $after.Sequence = [uint32]::MaxValue
$checks = 0
function Compare-Frame([string]$label) {
    $expected = [EtgMultiplayer.BaselineWire]::Encode($before, 255)
    $actual = [EtgMultiplayer.BashelliskDeathWire]::Encode($after, 255)
    if (($null -eq $expected) -ne ($null -eq $actual) -or $expected.Length -ne $actual.Length) { throw "Admission differs at $label" }
    if ($null -ne $actual) {
        $legacyAssembler = [EtgMultiplayer.BaselineWire+Assembler]::new($before.Enemy)
        $candidateAssembler = [EtgMultiplayer.BashelliskDeathWire+Assembler]::new($after.Enemy)
        $legacyDecoded = $candidateDecoded = $null
        for ($index = 0; $index -lt $actual.Length; $index++) {
            if ($expected[$index].Length -ne $actual[$index].Length -or
                ![EtgMultiplayer.BaselineWire]::Valid($actual[$index], 255) -or
                ![EtgMultiplayer.BashelliskDeathWire]::Valid($expected[$index], 255)) { throw "Layout/admission differs at $label/$index" }
            $legacyDecoded = $legacyAssembler.Accept($actual[$index], 255)
            $candidateDecoded = $candidateAssembler.Accept($expected[$index], 255)
        }
        if ($null -eq $legacyDecoded -or $null -eq $candidateDecoded) { throw "Assembly incomplete at $label" }
        foreach ($field in 'Enemy','Sequence','Ended') {
            if ($legacyDecoded.$field -ne $before.$field -or $candidateDecoded.$field -ne $after.$field) { throw "Envelope differs at $label/$field" }
        }
        if ($legacyDecoded.Parts.Length -ne $before.Parts.Length -or $candidateDecoded.Parts.Length -ne $after.Parts.Length) { throw "Record count differs at $label" }
        for ($partIndex = 0; $partIndex -lt $after.Parts.Length; $partIndex++) {
            foreach ($field in $after.Parts[$partIndex].GetType().GetFields()) {
                $name = $field.Name
                if ($name -eq 'Material') { continue }
                if (!$legacyDecoded.Parts[$partIndex].$name.Equals($candidateDecoded.Parts[$partIndex].$name)) { throw "Decoded field differs at $label/$partIndex/$name" }
                if ($name -in 'Id','Kind','Sprite','Collection','X','Y','Z','Angle','ScaleX','ScaleY','Height','R','G','B','A' -and
                    $candidateDecoded.Parts[$partIndex].$name -ne $after.Parts[$partIndex].$name) { throw "Source field differs at $label/$partIndex/$name" }
            }
            $legacyMaterial = $legacyDecoded.Parts[$partIndex].Material
            $candidateMaterial = $candidateDecoded.Parts[$partIndex].Material
            if (($null -eq $legacyMaterial) -ne ($null -eq $candidateMaterial)) { throw "Material presence differs at $label" }
            if ($null -ne $candidateMaterial) {
                foreach ($field in $candidateMaterial.GetType().GetFields()) {
                    $name = $field.Name
                    if ($name -eq 'Values') {
                        for ($valueIndex = 0; $valueIndex -lt $candidateMaterial.Values.Length; $valueIndex++) {
                            if ($legacyMaterial.Values[$valueIndex] -ne $before.Parts[$partIndex].Material.Values[$valueIndex] -or
                                $candidateMaterial.Values[$valueIndex] -ne $after.Parts[$partIndex].Material.Values[$valueIndex]) { throw "Material value differs at $label/$valueIndex" }
                        }
                    } elseif ($legacyMaterial.$name -ne $before.Parts[$partIndex].Material.$name -or
                        $candidateMaterial.$name -ne $after.Parts[$partIndex].Material.$name) { throw "Material field differs at $label/$name" }
                }
            }
        }
    }
    $script:checks++
}
foreach ($count in 0,1,4,5,14,15,255,256) {
    $before.Parts = [EtgMultiplayer.BaselineWire+Part[]]::new($count)
    $after.Parts = [EtgMultiplayer.BashelliskDeathWire+Part[]]::new($count)
    for ($index = 0; $index -lt $count; $index++) {
        $before.Parts[$index] = [EtgMultiplayer.BaselineWire+Part]::new()
        $after.Parts[$index] = [EtgMultiplayer.BashelliskDeathWire+Part]::new()
        foreach ($part in $before.Parts[$index],$after.Parts[$index]) {
            $part.Id = $index; $part.Collection = 7; $part.Kind = $index % 3
            $part.X = [float]1.234567; $part.Angle = -77.45; $part.Seed = [uint32]::MaxValue
            $part.Id = $index + 257; $part.Collection = 0x12345678
        }
    }
    $before.Ended = $after.Ended = $false; Compare-Frame "count $count"
    $before.Ended = $after.Ended = $true; Compare-Frame "end $count"
    $before.Ended = $after.Ended = $false
    if ($count -gt 0) {
        $before.Parts[0].Material = [EtgMultiplayer.BaselineWire+MaterialState]::new()
        $after.Parts[0].Material = [EtgMultiplayer.BashelliskDeathWire+MaterialState]::new()
        Compare-Frame "material $count"
        if ($count -gt 1) {
            $before.Parts[-1].Id = $after.Parts[-1].Id = $after.Parts[0].Id; Compare-Frame "duplicate $count"
        }
    }
}
$before.Parts = @([EtgMultiplayer.BaselineWire+Part]::new()); $after.Parts = @([EtgMultiplayer.BashelliskDeathWire+Part]::new())
$first = $before.Parts[0]; $second = $after.Parts[0]; $first.Collection = $second.Collection = 1
foreach ($kind in 0,1,2,3,255) {
    $first.Kind = $second.Kind = $kind
    foreach ($field in $second.GetType().GetFields() | Where-Object FieldType -eq ([float])) {
        $name = $field.Name; $saved = $second.$name
        foreach ($value in [float]::NaN,[float]::PositiveInfinity,-10001,10000,-.25,0,[float]::Epsilon,3.125) {
            $first.$name = $second.$name = $value; Compare-Frame "$kind $name $value"
        }
        $first.$name = $second.$name = $saved
    }
    foreach ($flags in 0,31,32,63,64) { foreach ($present in $false,$true) { foreach ($layer in 0,31,32) {
        $first.Flags = $second.Flags = $flags; $first.HasPresentation = $second.HasPresentation = $present
        $first.Layer = $second.Layer = $layer; Compare-Frame "$kind $flags $present $layer"
    } } }
    $first.Flags = $second.Flags = 0; $first.HasPresentation = $second.HasPresentation = $false
}
"Bashellisk admission/decoded-field semantics against $Baseline passed $checks cases"
