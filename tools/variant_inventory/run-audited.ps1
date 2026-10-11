param(
    [string]$Audit = '',
    [string]$EvidenceDirectory = '',
    [int]$MaxTreeNodes = 1000000,
    [switch]$Background
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3
$project = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $Audit) { $Audit = Join-Path $project 'local\sync-audit-20261009-000500' }
if (-not $EvidenceDirectory) {
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    $EvidenceDirectory = Join-Path $project ('local\sync-implementation-20261009-084000\variant-full-' + $stamp)
    New-Item -ItemType Directory -Path $EvidenceDirectory -ErrorAction Stop | Out-Null
}
if ($Background) {
    $powershell = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
    $arguments = @('-NoProfile', '-File', ('"' + $PSCommandPath + '"'), '-Audit', ('"' + $Audit + '"'),
                   '-EvidenceDirectory', ('"' + $EvidenceDirectory + '"'), '-MaxTreeNodes', $MaxTreeNodes)
    $process = Start-Process -FilePath $powershell -ArgumentList $arguments -PassThru -NoNewWindow
    $record = @{processId=$process.Id; evidence=$EvidenceDirectory; startedUtc=[DateTime]::UtcNow.ToString('o');
                launcherSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash}
    $record | ConvertTo-Json | Out-File -LiteralPath (Join-Path $EvidenceDirectory 'launch.json') -Encoding utf8 -NoClobber
    $record | ConvertTo-Json -Compress | Write-Output
    exit 0
}
New-Item -ItemType File -Path (Join-Path $EvidenceDirectory 'runner.lock') -ErrorAction Stop | Out-Null
$launcher = (Get-Command py -ErrorAction Stop).Source
$cli = Join-Path $PSScriptRoot 'cli.py'
$out = Join-Path $EvidenceDirectory 'inventory'
$started = [DateTime]::UtcNow.ToString('o')
& $launcher -3.13 -B $cli --audit $Audit --out $out --project $project --max-tree-nodes $MaxTreeNodes `
    1> (Join-Path $EvidenceDirectory 'console.log') 2> (Join-Path $EvidenceDirectory 'stderr.log')
$code = $LASTEXITCODE
@{argv=@($launcher, '-3.13', '-B', $cli, '--audit', $Audit, '--out', $out, '--project', $project, '--max-tree-nodes', $MaxTreeNodes);
  exitCode=$code; startedUtc=$started; finishedUtc=[DateTime]::UtcNow.ToString('o');
  launcherSha256=(Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash} |
    ConvertTo-Json -Depth 4 | Out-File -LiteralPath (Join-Path $EvidenceDirectory 'runner-result.json') -Encoding utf8 -NoClobber
Write-Output ('Evidence: ' + $EvidenceDirectory + '; exit=' + $code)
exit $code
