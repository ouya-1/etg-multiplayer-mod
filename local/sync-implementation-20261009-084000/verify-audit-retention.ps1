param([Parameter(Mandatory=$true)][string]$Run)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$ledger = (Resolve-Path -LiteralPath $PSScriptRoot).Path
$Run = (Resolve-Path -LiteralPath $Run).Path
if ((Split-Path -Parent $Run) -ne $ledger -or
    (Split-Path -Leaf $Run) -notlike 'audit-history-retention-*') { throw 'Wrong run boundary' }
function Hash($path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
$planPath = Join-Path $Run 'plan.json'
$plan = Get-Content -LiteralPath $planPath -Raw | ConvertFrom-Json
$result = Get-Content -LiteralPath (Join-Path $Run 'result.json') -Raw | ConvertFrom-Json
if ($result.status -ne 'PASS' -or (Hash $planPath) -ne $result.planSha256 -or
    $result.files -ne $plan.removals.Count) { throw 'Incomplete cleanup' }
foreach ($row in @($plan.protected) + @($plan.scripts)) {
    if ((Hash $row.path) -ne $row.sha256) { throw "Protected identity changed: $($row.path)" }
}
$count = 0
$bytes = 0L
foreach ($row in $plan.removals) {
    if (Test-Path -LiteralPath $row.path) { throw "Original still present: $($row.path)" }
    if ((Hash $row.recipe) -ne $row.recipeSha256 -or
        (Hash $row.manifest) -ne $row.manifestSha256) { throw 'Recipe or historical manifest changed' }
    $recipe = Get-Content -LiteralPath $row.recipe -Raw | ConvertFrom-Json
    if ($recipe.format -ne 'audit-content-v2' -or $recipe.path -ne $row.path -or
        $recipe.sha256 -ne $row.sha256 -or $recipe.size -ne $row.size) { throw 'Recipe identity mismatch' }
    $whole = [Security.Cryptography.IncrementalHash]::CreateHash([Security.Cryptography.HashAlgorithmName]::SHA256)
    $total = 0L
    try {
        foreach ($part in $recipe.chunks) {
            $key = [string]$part[0]
            if ($key -notmatch '^[0-9a-f]{64}$') { throw 'Invalid chunk key' }
            $path = Join-Path $plan.store ('chunks\' + $key.Substring(0,2) + '\' + $key)
            $file = [IO.File]::OpenRead($path)
            $stream = [IO.Compression.ZLibStream]::new($file,[IO.Compression.CompressionMode]::Decompress)
            $partHash = [Security.Cryptography.IncrementalHash]::CreateHash([Security.Cryptography.HashAlgorithmName]::SHA256)
            $length = 0L
            $buffer = [byte[]]::new(65536)
            try {
                while (($n = $stream.Read($buffer,0,$buffer.Length)) -gt 0) {
                    $length += $n
                    if ($length -gt 2MB) { throw 'Oversized chunk' }
                    $whole.AppendData($buffer,0,$n)
                    $partHash.AppendData($buffer,0,$n)
                }
                if ($length -ne $part[1] -or [Convert]::ToHexString($partHash.GetHashAndReset()) -ne $key) {
                    throw 'Independent decompression mismatch'
                }
            } finally { $partHash.Dispose(); $stream.Dispose(); $file.Dispose() }
            $total += $length
        }
        if ($total -ne $row.size -or [Convert]::ToHexString($whole.GetHashAndReset()) -ne $row.sha256) {
            throw "Original bytes not recovered: $($row.path)"
        }
    } finally { $whole.Dispose() }
    $count++
    $bytes += $total
    Write-Host "INDEPENDENT_RESTORE_PASS $count/$($plan.removals.Count) $($row.path)"
}
$out = Join-Path $Run ('independent-validation-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '.json')
$report = @{status='PASS'; files=$count; restoredBytes=$bytes; protected=$plan.protected.Count
    planSha256=(Hash $planPath); verifierSha256=(Hash $PSCommandPath)
    method='Independent .NET ZLibStream and incremental SHA256; no Python retention helper imported'}
[IO.File]::WriteAllText($out,($report | ConvertTo-Json -Depth 6))
@{status='PASS';out=$out;files=$count} | ConvertTo-Json
