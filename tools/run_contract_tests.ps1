param(
    [ValidateSet('R1')][string]$Batch = 'R1',
    [string]$BaselineManifest = '',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Use Windows PowerShell 5.1; these contracts target .NET Framework.' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (-not $BaselineManifest) { $BaselineManifest = Join-Path $project 'build\manifests\round-manifest-20260913-002403.csv' }
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $project ('build\next-round\r1-contracts-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
$output = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + '\'
if (-not $output.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'OutputDirectory must be inside build/next-round.' }
if (Test-Path -LiteralPath $output) { throw "Existing attempt preserved: $output" }
$null = New-Item -ItemType Directory -Path $output
$infra = 'INVALID'
$reason = ''
$exitCode = 2
try {
    Copy-Item -LiteralPath $BaselineManifest -Destination (Join-Path $output 'baseline-manifest.csv')
    $baseline = @(Import-Csv -LiteralPath $BaselineManifest)
    $sources = @($baseline | Where-Object Kind -eq 'product-source')
    if ($sources.Count -ne 52 -or @($sources | Group-Object RelativePath | Where-Object Count -ne 1).Count) {
        throw 'BaselineManifest must identify all 52 unique frozen product sources.'
    }
    $rows = @(
        foreach ($entry in $baseline) {
            $path = [IO.Path]::GetFullPath((Join-Path $game $entry.RelativePath))
            if (-not $path.StartsWith($game + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Baseline path escapes workspace.' }
            $actual = if (Test-Path -LiteralPath $path -PathType Leaf) { (Get-FileHash -LiteralPath $path).Hash } else { 'MISSING' }
            [pscustomobject]@{kind=$entry.Kind; path=$path; expected=$entry.SHA256; actual=$actual; match=($actual -eq $entry.SHA256)}
        }
    )
    $rows | Export-Csv -LiteralPath (Join-Path $output 'baseline-comparison.csv') -NoTypeInformation -Encoding UTF8
    $changed = @($rows | Where-Object { $_.kind -eq 'product-source' -and -not $_.match })
    if ($changed.Count) { throw "Protected product source differs: $($changed[0].path)" }
    foreach ($path in @((Join-Path $project 'build\EtgMultiplayerMod.dll'), (Join-Path $game 'BepInEx\plugins\EtgMultiplayerMod.dll'))) {
        if ((Get-FileHash -LiteralPath $path).Hash -ne '0DBECB82A9BA5B4F036EFC317D560A21FD559D2A2D35E216655CD8C17CA43E73') {
            throw "Frozen product hash differs: $path"
        }
    }
    $contractOutput = Join-Path $output 'contracts'
    $commandOutput = & "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive `
        -ExecutionPolicy Bypass -File (Join-Path $project 'etg-test-lab\support\test_r1_contracts.ps1') -OutputDirectory $contractOutput 2>&1
    $exitCode = $LASTEXITCODE
    $commandOutput | Out-File -LiteralPath (Join-Path $output 'runner.log') -Encoding UTF8
    $commandOutput | Write-Output
    $infra = if ($exitCode -eq 0) { 'PASS' } else { 'FAIL' }
}
catch { $reason = $_.Exception.Message; Write-Output "R1_CONTRACT_INVALID $reason" }
finally {
    [pscustomobject]@{schema=1; batch=$Batch; infraResult=$infra; productResult='NOT_RUN'; gameLaunched=$false
        reason=$reason; baselineManifest=$BaselineManifest; evidence='contracts/contracts.tsv'} |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding UTF8
}
Write-Output "R1_CONTRACT_RESULT $infra $output"
exit $exitCode
