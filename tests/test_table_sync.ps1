param(
    [string]$SourceDirectory = '',
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$run = New-OfflineFixture $OutputDirectory 'etgm-table-sync-'
$failure = $null
$cleanup = 'NOT_ATTEMPTED'
try {
    $body = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerEnvironment.cs'))
    $rage = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerTableRage.cs'))
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; namespace TableTests { public partial class Product {')
    foreach ($name in @('TableId','IsEnvironmentDirection','PublishTableFlip','HandleTableFlip','TryApplyTableFlip',
        'TableWorldPosition','TablePushInReach','MoveTableToWorldPosition',
        'TickHostTablePush','TickClientTablePush','SendTablePushReport','HandleClientTablePush')) {
        $found = [regex]::Matches($body, '(?ms)^        private [^\r\n]*\b' + $name + '\([^\r\n]*\).*?^        \}')
        if ($found.Count -ne 1) { throw "Method extraction mismatch: $name" }
        $pieces.Add($found[0].Value.Replace('EtgMultiplayerPlugin', 'Product'))
    }
    foreach ($pattern in @(
        '(?ms)^        public struct TableFlipOrigin\b.*?^        \}',
        '(?m)^        private readonly Dictionary<int, TableFlipOrigin> tableFlipOrigins = [^;]+;',
        '(?ms)^        private void WriteTableFlipOrigin\([^\r\n]*\).*?^        \}'
    )) {
        $found = [regex]::Matches($rage, $pattern)
        if ($found.Count -ne 1) { throw "Origin extraction mismatch: $pattern" }
        $pieces.Add($found[0].Value)
    }
    $pieces.Add('} }')
    $product = $pieces -join "`r`n"
    $fixture = Join-Path $PSScriptRoot 'TableSyncTests.cs'
    $pattern = '(?ms)(private static bool IsEnvironmentDirection\(byte direction\)\s*\{).*?(\r?\n        \})'
    $variants = [ordered]@{ candidate = ''; 'legacy-contiguous' = 'return direction <= 3;'; 'all-eight' = 'return direction <= 7;'; 'north-only' = 'return direction == 0;' }
    foreach ($entry in $variants.GetEnumerator()) {
        $text = if ($entry.Key -eq 'candidate') { $product } else {
            [regex]::Replace($product, $pattern, ('$1' + "`r`n            " + $entry.Value + '$2'))
        }
        if ($entry.Key -ne 'candidate' -and $text -eq $product) { throw "Mutation target missing: $($entry.Key)" }
        $extracted = Join-Path $run.Scratch ($entry.Key + '.cs')
        $exe = Join-Path $run.Scratch ($entry.Key + '.exe')
        [IO.File]::WriteAllText($extracted, $text)
        $compiled = Invoke-OfflineFixtureProcess $run "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" @('-nologo', '-utf8output', '-codepage:65001', '-langversion:5', "-out:$exe", $extracted, $fixture) ($entry.Key + '-compile')
        if ($compiled.ExitCode -ne 0) { throw "Table compilation failed: $($entry.Key); $($compiled.Text)" }
        $tested = Invoke-OfflineFixtureProcess $run $exe @() ($entry.Key + '-result')
        if ($entry.Key -eq 'candidate') {
            if ($tested.ExitCode -ne 0 -or $tested.Text -notmatch 'TABLE_SYNC checks=\d+ failures=0') { throw 'Table regression failed.' }
        } elseif ($tested.ExitCode -eq 0 -or $tested.Text -notmatch 'FAIL ') { throw "Missing behavioral rejection: $($entry.Key)" }
    }
} catch { $failure = $_.Exception.Message }
finally {
    try { Remove-OfflineFixtureScratch $run; $cleanup = 'REMOVED_OWNED_SCRATCH' }
    catch { $cleanup = 'BLOCKED: ' + $_.Exception.Message }
    [ordered]@{
        ok = -not $failure; failure = $failure; sourceDirectory = $sourceRoot
        runs = $run.Runs; cleanup = $cleanup
        scope = 'Extracted table send, receive and push methods; modeled transform, physics and transport. No native game execution or WINDOW.'
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
    Write-Output "TABLE_SYNC_EVIDENCE $($run.Output)"
}
if ($failure) { throw $failure }
