param([string]$EvidenceRoot = '')
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3
$project = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $EvidenceRoot) {
    $EvidenceRoot = Join-Path $project 'local\sync-implementation-20261009-084000'
}
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$target = Join-Path $EvidenceRoot ('variant-tests-' + $stamp)
$launcher = (Get-Command py -ErrorAction Stop).Source
& $launcher -3.13 -B (Join-Path $PSScriptRoot 'test_cli.py') --evidence-out $target
$code = $LASTEXITCODE
Write-Output ('Evidence: ' + $target)
exit $code
