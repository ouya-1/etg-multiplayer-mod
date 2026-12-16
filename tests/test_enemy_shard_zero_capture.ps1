#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory)
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'OUTPUT_MUST_BE_ABSOLUTE' }
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_NOT_FRESH' }
$null = New-Item -ItemType Directory -Path $out
$source = Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerEnemyShardFx.cs'
$wireSource = Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerEnemyDeathDropWire.cs'
$text = [IO.File]::ReadAllText($source)
$members = @()
foreach ($name in @('NoteDeathShardOwner', 'ShardWireIdFor', 'ShardSpawnPrefix', 'ShardSpawnPostfix')) {
    $match = [regex]::Matches($text, '(?ms)^        (?:private|internal|public) [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
    if ($match.Count -ne 1) { throw "PRODUCT_METHOD_NOT_UNIQUE: $name" }
    $members += $match[0].Value
}
foreach ($name in @('EnemyShardBurstDeathOwnerMax', 'EnemyShardBurstPerDeathMax')) {
    $match = [regex]::Matches($text, '(?m)^        private const [^\r\n]*\b' + $name + ' = [^;]+;')
    if ($match.Count -ne 1) { throw "PRODUCT_CONSTANT_NOT_UNIQUE: $name" }
    $members += $match[0].Value
}
$input = Join-Path $out 'CaptureMethods.cs'
[IO.File]::WriteAllText($input, 'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '} }', [Text.UTF8Encoding]::new($false))
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'EnemyShardZeroCaptureTests.exe'
& $csc -nologo -noconfig -codepage:65001 -langversion:5 "-out:$exe" ("-r:" + (Join-Path (Split-Path -Parent $csc) 'System.Core.dll')) ("-r:" + (Join-Path (Split-Path -Parent $csc) 'System.dll')) $input (Join-Path $PSScriptRoot 'EnemyShardZeroCaptureTests.cs') $wireSource (Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerProjectileWire.cs')
if ($LASTEXITCODE -ne 0) { throw 'SHARD_ZERO_COMPILE_FAILED' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'SHARD_ZERO_CAPTURE_FAILED' }
exit 0
