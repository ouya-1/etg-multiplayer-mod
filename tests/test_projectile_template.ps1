$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\projectile-template-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $project 'src\EtgMultiplayerProjectiles.cs'
$fixture = Join-Path $PSScriptRoot 'ProjectileTemplateTests.cs'
$body = [IO.File]::ReadAllText($source)
$matches = [regex]::Matches($body, '(?ms)^        private static bool ProjectileMatches\([^\r\n]*\).*?^        \}')
if ($matches.Count -ne 1) { throw 'ProjectileMatches extraction mismatch' }
$original = 'using System; public partial class EtgMultiplayerPlugin {' + $matches[0].Value + '}'
$extracted = Join-Path $run 'ProjectileMethods.cs'
[IO.File]::WriteAllText($extracted, $original)
$exe = Join-Path $run 'ProjectileTemplateTests.exe'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture
if ($LASTEXITCODE -ne 0) { throw "Template compilation failed: $run" }
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Template regression failed: $run" }
$mutations = @(
    @{ Name = 'omit-pool-match'; Before = 'if (digits && positive) return true;'
       After = 'if (digits && positive) return false;'; Expected = 'FAIL pooled animated bullet 1' },
    @{ Name = 'prefix-only'; Before = 'if (digits && positive) return true;'
       After = 'return true;'; Expected = 'FAIL reject suffix 000' },
    @{ Name = 'accept-short-suffix'; Before = 'cloneName.Length + 3'
       After = 'cloneName.Length + 1'; Expected = 'FAIL reject suffix 1' },
    @{ Name = 'accept-nondigits'; Before = "if (digit < '0' || digit > '9') { digits = false; break; }"
       After = ';'; Expected = 'FAIL reject suffix -001' },
    @{ Name = 'ignore-name-only'; Before = 'return !nameOnly && prefab.sprite != null'
       After = 'return prefab.sprite != null'; Expected = 'FAIL name-only pass excludes sprite fallback' }
)
foreach ($mutation in $mutations) {
    if (-not $original.Contains($mutation.Before)) { throw "Mutation target missing: $($mutation.Name)" }
    $path = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($path, $original.Replace($mutation.Before, $mutation.After))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    & $csc -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $path $fixture
    if ($LASTEXITCODE -ne 0) { throw "Mutation must compile: $($mutation.Name)" }
    $text = & $mutantExe 2>&1 | Out-String
    $exit = $LASTEXITCODE
    $text | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '.log')) -Encoding utf8
    if ($exit -eq 0 -or -not $text.Contains($mutation.Expected)) {
        throw "Mutation not detected: $($mutation.Name)"
    }
    Write-Output "MUTATION DETECTED $($mutation.Name)"
}
@($source, $fixture, $PSCommandPath, $extracted) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
Write-Output "PROJECTILE_TEMPLATE SUITE PASS $run"
