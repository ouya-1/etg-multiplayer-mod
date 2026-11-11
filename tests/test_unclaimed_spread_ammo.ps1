param([string]$SourceDirectory, [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $env:TEMP ('etgm-spread-ammo-' + [guid]::NewGuid().ToString('N'))
}
$null = New-Item -ItemType Directory -Path $out
$text = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerWorldLoot.cs'))
$matches = [regex]::Matches($text, '(?ms)^        private void ApplySpreadAmmoToTeammate\([^\r\n]*\)\r?\n        \{.*?^        \}')
if ($matches.Count -ne 1) { throw 'Spread ammo method extraction mismatch' }
$source = 'using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $matches[0].Value + '}}'
$generated = Join-Path $out 'SpreadAmmoProduct.cs'
[IO.File]::WriteAllText($generated, $source)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'UnclaimedSpreadAmmoTests.exe'
& $compiler -nologo -noconfig -utf8output -langversion:5 -r:System.dll -r:System.Core.dll "-out:$exe" $generated (Join-Path $PSScriptRoot 'UnclaimedSpreadAmmoTests.cs') 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log')
$compileExit = $LASTEXITCODE
$runExit = $null
if ($compileExit -eq 0) {
    & $exe 2>&1 | Tee-Object -FilePath (Join-Path $out 'run.log')
    $runExit = $LASTEXITCODE
}
[ordered]@{ passed = $compileExit -eq 0 -and $runExit -eq 0; compileExit = $compileExit; runExit = $runExit;
    sourceDirectory = $SourceDirectory; nativeUnityExecution = $false;
    scope = 'Actual shared teammate ammo award method; native guns and player inventory are stubs; no packet execution.' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
if ($compileExit -ne 0 -or $runExit -ne 0) { throw "Spread ammo regression failed: $out" }
