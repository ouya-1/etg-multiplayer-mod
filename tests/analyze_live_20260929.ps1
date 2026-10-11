param([Parameter(Mandatory=$true)][string]$LogRoot, [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$root = (Resolve-Path -LiteralPath $LogRoot).Path
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build/next-round/live-log-analysis-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build/next-round')) + '\'
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output outside evidence root.' }
if (Test-Path -LiteralPath $out) { throw 'Existing evidence is preserved.' }
$null = New-Item -ItemType Directory -Path $out
$files = @(Get-ChildItem -LiteralPath $root -Recurse -File)
$files | ForEach-Object {
    [pscustomobject]@{ Path = [IO.Path]::GetRelativePath($root, $_.FullName); Bytes = $_.Length
        Sha256 = (Get-FileHash -LiteralPath $_.FullName).Hash }
} | Export-Csv -LiteralPath (Join-Path $out 'log-inventory.csv') -NoTypeInformation -Encoding utf8

$summaries = @()
foreach ($role in @('host','client')) {
    $name = if ($role -eq 'host') { 'etgm_pid262760.log' } else { 'etgm_pid93648.log' }
    $file = @($files | Where-Object Name -eq $name)
    if ($file.Count -ne 1) { throw "Expected one $name" }
    $lines = [IO.File]::ReadAllLines($file[0].FullName)
    $profiles = [Collections.Generic.List[object]]::new()
    $events = [Collections.Generic.List[object]]::new()
    $misses = [Collections.Generic.List[string]]::new()
    $coinEvents = [Collections.Generic.List[object]]::new()
    $walletSamples = [Collections.Generic.List[object]]::new()
    $assemblyEvents = [Collections.Generic.List[object]]::new()
    $resets = 0
    $previousHardStops = 0
    $lastRx = ''; $lastTx = ''
    for ($i = 0; $i -lt $lines.Length; $i++) {
        $line = $lines[$i]
        if ($line -match 'GENAUTH-MISS.*key=(\S+)') { $misses.Add($Matches[1]) }
        if ($line -match 'GENAUTH-(RECEIVE|APPLY|MISS|ASSEMBLY)|DUNGEON-LAYOUT (REPLAY|CAPTURE)|GEN-RANDOM isolating GameManager.LoadNextLevelAsync_CR') {
            $assemblyEvents.Add([pscustomobject]@{ line = $i + 1; text = $line })
        }
        if ($line -match 'Income commit 1:|Coin claim 16777218 (duplicate answered|answered:)') {
            $coinEvents.Add([pscustomobject]@{ line = $i + 1; time = $line.Substring(0,12); text = $line })
        }
        if ($line -match 'r3=commit=\d+/\d+ wallet=(\d+)/(\d+) durable=(\d+)/(\d+) persist=(\d+).*?claims=(\d+)') {
            $walletSamples.Add([pscustomobject]@{ line = $i + 1; time = $line.Substring(0,12)
                appliedCommit = [long]$Matches[1]; appliedEarned = [long]$Matches[2]
                durableCommit = [long]$Matches[3]; durableEarned = [long]$Matches[4]
                persist = [int]$Matches[5]; pendingClaims = [int]$Matches[6] })
        }
        if ($line -match 'magnificence run reset \(session ended\)') { $resets++ }
        if ($line -match 'rx=(\d+)(?:\([^)]*\))?, tx=(\d+)') { $lastRx = $Matches[1]; $lastTx = $Matches[2] }
        if ($line -match '^(\d\d:\d\d:\d\d\.\d+) PROFILE window=') {
            $row = [ordered]@{ line = $i + 1; time = $Matches[1] }
            foreach ($kv in [regex]::Matches($line, '(\w+)=([0-9.]+)')) {
                $row[$kv.Groups[1].Value] = [double]::Parse($kv.Groups[2].Value, [Globalization.CultureInfo]::InvariantCulture)
            }
            # Hard-stop is cumulative, unlike recv/frames. Compare adjacent windows.
            $row['hardStopDelta'] = $row['pumpHardStop'] - $previousHardStops
            $previousHardStops = $row['pumpHardStop']
            $profiles.Add([pscustomobject]$row)
        }
        if ($line -notmatch '\[diag\]|magnificence run reset \(session ended\)' -and
            $line -match 'Steam P2P transport installed|protocol|revision|DUNGEON-LAYOUT|FLOOR-FINGERPRINT|LAYOUT-MATCH|GENAUTH-MISS|PROFILE|Pickup committed|Ground pickup|Personal world|local drop observed|Chest opened|Remote slot \d+ entered|Client sealed own room|granted|Environment.*(timeout|gave up)|Environment state id=699133794') {
            $events.Add([pscustomobject]@{ line = $i + 1; text = $line })
        }
    }
    $profiles | Export-Csv -LiteralPath (Join-Path $out "$role-profiles.csv") -NoTypeInformation -Encoding utf8
    $events | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out "$role-evidence.json") -Encoding utf8
    $claimObservation = $null
    if ($role -eq 'client') {
        $answer = @($coinEvents | Where-Object text -match 'Coin claim 16777218 answered:')
        if ($answer.Count -eq 1) {
            $covered = @($walletSamples | Where-Object {
                $_.line -lt $answer[0].line -and $_.appliedCommit -ge 1 -and $_.durableCommit -ge 1 -and $_.pendingClaims -gt 0
            } | Select-Object -First 1)
            if ($covered.Count -eq 1) {
                $elapsed = [TimeSpan]::Parse($answer[0].time, [Globalization.CultureInfo]::InvariantCulture) -
                    [TimeSpan]::Parse($covered[0].time, [Globalization.CultureInfo]::InvariantCulture)
                $claimObservation = [pscustomobject]@{ firstCoveredSample = $covered[0]; answer = $answer[0]
                    clientLocalSecondsAlreadyCoveredBeforeAnswer = $elapsed.TotalSeconds
                    interpretation = 'Wallet commit 1 was already applied and durable while a claim remained pending; receipt latency is not income latency. Exact grant arrival and delay cause are not logged.' }
            }
        }
    }
    [pscustomobject]@{ role = $role; source = $name; sourceSha256 = (Get-FileHash -LiteralPath $file[0].FullName).Hash
        coinEvents = @($coinEvents); walletSamples = @($walletSamples); claimObservation = $claimObservation
        assemblyEvents = @($assemblyEvents)
        missingKeyCounts = @($misses | Group-Object | ForEach-Object { [pscustomobject]@{ key = $_.Name; count = $_.Count } })
        scope = 'Original p80 log evidence only; no cross-machine subtraction, no new gameplay acceptance.'
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out "$role-followups.json") -Encoding utf8
    if ($claimObservation) { $claimObservation | ConvertTo-Json -Depth 5 }
    $summaries += [pscustomobject]@{ role = $role; file = $name; lines = $lines.Length
        genAuthorityMissRecords = $misses.Count; genAuthorityMissingKeys = @($misses | Sort-Object -Unique)
        idleResetLogRecords = $resets; finalRx = $lastRx; finalTx = $lastTx
        profileWindows = $profiles.Count }
}
$summaries | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'summary.json') -Encoding utf8
$summaries | ConvertTo-Json -Depth 5
Write-Output "LOG_ANALYSIS $out files=$($files.Count)"
