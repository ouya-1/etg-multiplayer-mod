param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Output already exists' }
$project = Split-Path -Parent $PSScriptRoot
$product = Join-Path $project 'src/EtgMultiplayerBosses.cs'
$text = [IO.File]::ReadAllText($product)
$pattern = '(?ms)^        private (?:struct|static \w+) (?:BossIntroMaterialSelection|BossIntroDrawState|BossIntroFieldsValid|SelectBossIntroMaterial|SelectBossIntroDrawState)\b.*?^        \}'
$blocks = @([regex]::Matches($text, $pattern) | ForEach-Object Value)
if ($blocks.Count -ne 5) { throw 'Missing actual intro policy source' }
[void](New-Item -ItemType Directory -Path $OutputDirectory)
$generated = Join-Path $OutputDirectory 'BossIntroActual.cs'
$exe = Join-Path $OutputDirectory 'BossIntroActual.exe'
[IO.File]::WriteAllText($generated, "using System;`npublic partial class EtgMultiplayerPlugin {`n" + ($blocks -join "`n") + "`n}", [Text.UTF8Encoding]::new($false))
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /langversion:5 "/out:$exe" $generated (Join-Path $PSScriptRoot 'BossIntroReplaySelectionTests.cs') 2>&1 | Tee-Object -FilePath (Join-Path $OutputDirectory 'compile.txt')
if ($LASTEXITCODE -ne 0) { throw 'Intro policy fixture compile failed' }
& $exe $product 2>&1 | Tee-Object -FilePath (Join-Path $OutputDirectory 'stdout.txt')
if ($LASTEXITCODE -ne 0) { throw 'Intro ownership policy checks failed' }
[ordered]@{passed=$true;scope='Actual intro material/draw/field pure functions and source flag checks; not native multi-channel rendering';nativeExecuted=$false} | ConvertTo-Json | Set-Content (Join-Path $OutputDirectory 'result.json')
