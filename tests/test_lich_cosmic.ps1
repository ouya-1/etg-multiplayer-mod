#requires -Version 7.0
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path $PSScriptRoot -Parent
$run = Join-Path $project ('build\lich-cosmic-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $project 'src\EtgMultiplayerLichCosmic.cs'
$wire = Join-Path $project 'src\EtgMultiplayerLichCosmicWire.cs'
$fixture = Join-Path $PSScriptRoot 'LichCosmicTests.cs'
$body = [IO.File]::ReadAllText($source)
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using UnityEngine;')
$pieces.Add('namespace EtgMultiplayer {')
$pieces.Add('public partial class EtgMultiplayerPlugin {')
$declaration = [regex]::Match($body, '(?ms)^        private sealed class LichCosmicState\s*\{.*?^        \}')
if (-not $declaration.Success) { throw 'Missing LichCosmicState' }
$pieces.Add($declaration.Value)
$fields = [regex]::Match($body, '(?ms)^        private readonly Dictionary<int, LichCosmicState> lichCosmics\s*=\s*.*?^        private long lichCosmicSent[^;]*;')
if (-not $fields.Success) { throw 'Missing LichCosmic fields' }
$pieces.Add($fields.Value)
foreach ($name in @('TickLichCosmic','HandleLichCosmic','ApplyPendingLichCosmics','TryApplyPendingLichCosmic','ApplyLichCosmic',
    'RestoreActiveLichCosmic','RestoreLichCosmicState','RestoreLichCosmic','ClearLichCosmic')) {
    $method = [regex]::Match($body, '(?ms)^        private (?:void|bool) ' + $name + '\([^)]*\)\s*\{.*?^        \}')
    if (-not $method.Success) { throw ('Missing method ' + $name) }
    $pieces.Add($method.Value)
}
$pieces.Add('}')
$pieces.Add('}')
$generated = Join-Path $run 'LichCosmicMembers.cs'
[IO.File]::WriteAllText($generated, ($pieces -join "`r`n"), [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$stub = Join-Path $run 'WireProtocolStub.cs'
'namespace EtgMultiplayer { public static class WireProtocol { public const uint Magic = 0x4D475445; } }' |
    Set-Content -LiteralPath $stub -Encoding utf8NoBOM
$exe = Join-Path $run 'LichCosmicTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $wire $generated $fixture $stub `
    (Join-Path $project 'src/EtgMultiplayerPacketSlice.cs') `
    -r:System.dll -r:System.Core.dll
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(LichCosmic)' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'TEST_FAILED(LichCosmic)' }
[ordered]@{ passed = $true; nativeUnityExecution = $false; evidence = $run } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8NoBOM
Write-Output ('LICH_COSMIC_EVIDENCE ' + $run)
