$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$run = Join-Path $project ('build\table-sync-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $project 'src\EtgMultiplayerEnvironment.cs'
$body = [IO.File]::ReadAllText($source)
$pieces = New-Object 'System.Collections.Generic.List[string]'
$pieces.Add('using System; using System.Collections.Generic; namespace TableTests { public partial class Product {')
# Use the same bounded, indentation-checked extraction as test_steam_directory.ps1.
foreach ($name in @('TableId','IsEnvironmentDirection','PublishTableFlip','HandleTableFlip','TryApplyTableFlip',
    'TableWorldPosition','TablePushInReach','MoveTableToWorldPosition',
    'TickHostTablePush','TickClientTablePush','SendTablePushReport','HandleClientTablePush')) {
    $matches = [regex]::Matches($body, '(?ms)^        private [^\r\n]*\b' + $name + '\([^\r\n]*\).*?^        \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($matches[0].Value.Replace('EtgMultiplayerPlugin', 'Product'))
}
$pieces.Add('} }')
$extracted = Join-Path $run 'TableProductMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
$fixture = Join-Path $PSScriptRoot 'TableSyncTests.cs'
$exe = Join-Path $run 'TableSyncTests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture
if ($LASTEXITCODE -ne 0) { throw 'Table test compilation failed.' }
@($source,$fixture,$PSCommandPath,$extracted) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding UTF8
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Table regression failed: $run" }
$text = [IO.File]::ReadAllText($extracted)
$pattern = '(?ms)(private static bool IsEnvironmentDirection\(byte direction\)\s*\{).*?(\r?\n        \})'
$variants = [ordered]@{ 'legacy-contiguous' = 'return direction <= 3;'; 'all-eight' = 'return direction <= 7;'; 'north-only' = 'return direction == 0;' }
foreach ($entry in $variants.GetEnumerator()) {
    $mutant = Join-Path $run ($entry.Key + '.cs')
    [IO.File]::WriteAllText($mutant, [regex]::Replace($text, $pattern, ('$1' + "`r`n            " + $entry.Value + '$2')))
    $mutantExe = Join-Path $run ($entry.Key + '.exe')
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture *> (Join-Path $run ($entry.Key + '-compile.log'))
    if ($LASTEXITCODE -ne 0) { throw "Table mutant must compile: $($entry.Key)" }
    & $mutantExe *> (Join-Path $run ($entry.Key + '-result.log'))
    if ($LASTEXITCODE -eq 0) { throw "Surviving table mutant: $($entry.Key)" }
}
Write-Output 'TABLE_SYNC_MUTANTS_REJECTED 3'
Write-Output "TABLE_SYNC_EVIDENCE $run"
