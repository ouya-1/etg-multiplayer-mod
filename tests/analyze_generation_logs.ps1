param(
    [Parameter(Mandatory=$true)][string]$HostLog,
    [string]$ClientLog = '',
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (-not $ClientLog) { $ClientLog = Join-Path $game 'BepInEx\plugins\etgm_logs\etgm_pid99028.log' }
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\real-map-evidence-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Evidence destination already exists; will not overwrite it.' }
$null = New-Item -ItemType Directory -Path $OutputDirectory
$sources = @(
    @{ role='host'; path=$HostLog; name='host-etgm.log' },
    @{ role='client'; path=$ClientLog; name='client-etgm.log' },
    @{ role='auxiliary-current-not-assumed-session-matched'; path=(Join-Path $game 'BepInEx\LogOutput.log'); name='current-BepInEx.log' },
    @{ role='auxiliary-current-not-assumed-session-matched'; path=(Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon\output_log.txt'); name='current-player.log' }
)
$manifest = foreach ($source in $sources) {
    if (-not (Test-Path -LiteralPath $source.path -PathType Leaf)) {
        if ($source.role -eq 'host' -or $source.role -eq 'client') { throw "Missing log: $($source.path)" }
        continue
    }
    $item = Get-Item -LiteralPath $source.path
    $before = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash
    $destination = Join-Path $OutputDirectory $source.name
    Copy-Item -LiteralPath $item.FullName -Destination $destination
    $after = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash
    if ($before -ne $after) { throw "Log changed during archive: $($item.FullName)" }
    [pscustomobject]@{ role=$source.role; source=$item.FullName; archived=$source.name
        sha256=$after; bytes=$item.Length; modifiedUtc=$item.LastWriteTimeUtc.ToString('o') }
}
@($manifest) | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'manifest.json') -Encoding UTF8

function Read-GenerationSessions([string]$Path, [string]$Role) {
    $sessions = @{}
    $fingerprints = @{}
    $active = $null
    $lineNumber = 0
    foreach ($line in [IO.File]::ReadLines($Path)) {
        $lineNumber++
        if ($line -match 'FLOOR-FINGERPRINT end=(?<role>\w+) floor=(?<floor>\d+) scene=(?<scene>\S+) seed=(?<seed>-?\d+) index=\d+ foyer=0 loading=\d+ rooms=(?<rooms>\d+) layout=(?<layout>[0-9A-F]{8})') {
            if ($Matches.role -ne $Role) { throw "Role mismatch at ${Path}:$lineNumber" }
            $fingerprints[$Matches.seed] = [pscustomobject]@{ line=$lineNumber; floor=[int]$Matches.floor
                scene=$Matches.scene; rooms=[int]$Matches.rooms; layout=$Matches.layout }
        }
        if ($line -match 'GEN-DIAG end=') {
            if ($line -notmatch 'GEN-DIAG end=(?<role>\w+) floor=(?<floor>\d+) scene=(?<scene>\S+) seed=(?<seed>-?\d+) closed=(?<closed>\S+) flow=(?<flow>\S+) reads=(?<reads>\d+) distinct=(?<distinct>\d+)(?<capped>\(capped\))? seq=(?<seq>\S+) layout=(?<layout>\S+) inputs=\[(?<inputs>.*)\](?<omitted> detail=omitted)?$') {
                throw "Malformed generation summary at ${Path}:$lineNumber"
            }
            if ($Matches.role -ne $Role) { throw "Role mismatch at ${Path}:$lineNumber" }
            $seed = $Matches.seed
            if ($sessions.ContainsKey($seed)) { throw "Duplicate seed window: $Role $seed" }
            if ($Matches.closed -ne 'ready') { throw "Incomplete generation window: $Role $seed" }
            $active = [pscustomobject]@{ role=$Role; seed=[int]$seed; floor=[int]$Matches.floor
                line=$lineNumber; flow=$Matches.flow; reads=[int]$Matches.reads; distinct=[int]$Matches.distinct
                capped=[bool]$Matches.capped; detailsOmitted=[bool]$Matches.omitted; seq=$Matches.seq; layout=$Matches.layout
                directInputs=$Matches.inputs; fingerprint=$fingerprints[$seed]
                records=(New-Object 'System.Collections.Generic.List[object]'); byKey=@{} }
            if (-not $active.fingerprint -or $active.fingerprint.layout -ne $active.layout) {
                throw "Missing/mismatched non-foyer fingerprint: $Role $seed"
            }
            $sessions[$seed] = $active
        }
        if ($line -notmatch 'GEN-READS end=') { continue }
        if ($line -notmatch 'GEN-READS end=(?<role>\w+) floor=(?<floor>\d+) #(?<offset>\d+) (?<items>.*)$') {
            throw "Malformed GEN-READS at ${Path}:$lineNumber"
        }
        if (-not $active -or $Matches.role -ne $Role -or [int]$Matches.floor -ne $active.floor) {
            throw "Unpaired GEN-READS at ${Path}:$lineNumber"
        }
        if ($active.detailsOmitted) { throw "Unexpected GEN-READS for omitted details at ${Path}:$lineNumber" }
        if ([int]$Matches.offset -ne $active.records.Count) { throw "Non-contiguous diagnostics at ${Path}:$lineNumber" }
        foreach ($item in ($Matches.items -split '; ')) {
            $changed = $item.EndsWith('(changed)')
            $clean = if ($changed) { $item.Substring(0, $item.Length - 9) } else { $item }
            # Prerequisite keys themselves can contain '=', e.g. P:FLAG:NAME=1=0.
            $equals = $clean.LastIndexOf('=')
            if ($equals -lt 1) { throw "Invalid diagnostic item at ${Path}:$lineNumber" }
            $key = $clean.Substring(0, $equals)
            $record = [pscustomobject]@{ index=$active.records.Count; line=$lineNumber; key=$key
                value=$clean.Substring($equals + 1); changed=$changed; raw=$item }
            $active.records.Add($record)
            if (-not $active.byKey.ContainsKey($key)) {
                $active.byKey[$key] = New-Object 'System.Collections.Generic.List[object]'
            }
            $active.byKey[$key].Add($record)
        }
    }
    foreach ($session in $sessions.Values) {
        if (-not $session.detailsOmitted -and $session.distinct -ne $session.records.Count) {
            throw "Incomplete diagnostics: $Role $($session.seed)"
        }
    }
    return $sessions
}

$hostSessions = Read-GenerationSessions (Join-Path $OutputDirectory 'host-etgm.log') 'host'
$clientSessions = Read-GenerationSessions (Join-Path $OutputDirectory 'client-etgm.log') 'client'
$comparisons = foreach ($seed in @($hostSessions.Keys | Sort-Object)) {
    if (-not $clientSessions.ContainsKey($seed)) { throw "Missing client session for seed $seed" }
    $hostSession = $hostSessions[$seed]
    $clientSession = $clientSessions[$seed]
    $readDetailsCompared = -not ($hostSession.detailsOmitted -or $clientSession.detailsOmitted)
    $rows = @(if ($readDetailsCompared) {
        $keys = @(@($hostSession.byKey.Keys) + @($clientSession.byKey.Keys) | Sort-Object -Unique)
        foreach ($key in $keys) {
            $h = @($hostSession.byKey[$key] | Where-Object { $null -ne $_ })
            $c = @($clientSession.byKey[$key] | Where-Object { $null -ne $_ })
            $status = if ($h.Count -eq 0) { 'client-only' } elseif ($c.Count -eq 0) { 'host-only' }
                elseif (($h.value -join '|') -ceq ($c.value -join '|')) { 'same-observed-values' } else { 'different-observed-values' }
            [pscustomobject]@{ key=$key; category=($key -split ':')[0]; status=$status
                host=$h; client=$c }
        }
    })
    $readReport = if ($rows.Count) { $rows | ConvertTo-Json -Depth 8 } else { '[]' }
    $readReport | Set-Content -LiteralPath (Join-Path $OutputDirectory "$seed-read-comparison.json") -Encoding UTF8
    [pscustomobject]@{ seed=[int]$seed; sameFlow=($hostSession.flow -ceq $clientSession.flow)
        sameLayout=($hostSession.fingerprint.layout -eq $clientSession.fingerprint.layout); readDetailsCompared=$readDetailsCompared
        host=[pscustomobject]@{ flow=$hostSession.flow; fingerprint=$hostSession.fingerprint; diagLine=$hostSession.line
            directInputs=$hostSession.directInputs; calls=$hostSession.reads; recordedItems=$hostSession.records.Count
            distinct=$hostSession.distinct; capped=$hostSession.capped; detailsOmitted=$hostSession.detailsOmitted }
        client=[pscustomobject]@{ flow=$clientSession.flow; fingerprint=$clientSession.fingerprint; diagLine=$clientSession.line
            directInputs=$clientSession.directInputs; calls=$clientSession.reads; recordedItems=$clientSession.records.Count
            distinct=$clientSession.distinct; capped=$clientSession.capped; detailsOmitted=$clientSession.detailsOmitted }
        counts=@($rows | Group-Object status | ForEach-Object { [pscustomobject]@{ status=$_.Name; count=$_.Count } })
        differentPrerequisites=$(if ($readDetailsCompared) {
            @($rows | Where-Object { $_.category -eq 'P' -and $_.status -eq 'different-observed-values' }).Count
        } else { $null }) }
}
if ($clientSessions.Count -ne $hostSessions.Count) { throw 'Session count differs.' }
[ordered]@{ scope='Archived diagnostics, not candidate runtime acceptance'
    limitations=@('GEN-READS is deduplicated with changed-value records, not a complete raw call sequence.',
        'When either side reports detail=omitted, the per-key comparison is unavailable.',
        'Missing keys do not imply false or zero. Prerequisite labels may merge different objects.',
        'The seed-to-ready window includes non-layout reads. The first difference is not proof of a unique cause.',
        'Foyer fingerprints are excluded. Auxiliary logs may belong to a later run.')
    sessions=@($comparisons) } | ConvertTo-Json -Depth 8 |
    Set-Content -LiteralPath (Join-Path $OutputDirectory 'comparison-summary.json') -Encoding UTF8
Write-Output "ARCHIVED $OutputDirectory"
$comparisons | ForEach-Object {
    $prerequisiteDifferences = if ($_.readDetailsCompared) { $_.differentPrerequisites } else { 'unknown (GEN-READS omitted)' }
    Write-Output ("seed={0} host={1}/{2} client={3}/{4} sameFlow={5} prerequisiteDifferences={6}" -f
        $_.seed,$_.host.fingerprint.layout,$_.host.fingerprint.rooms,$_.client.fingerprint.layout,
        $_.client.fingerprint.rooms,$_.sameFlow,$prerequisiteDifferences)
}
