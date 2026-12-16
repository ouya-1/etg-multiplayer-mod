param(
    [string]$LogRoot = '',
    [string]$SourceRoot = '',
    [string]$OutputDirectory = ''
)
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceRoot) { $SourceRoot = $project }
if (-not $LogRoot) { throw 'Pass the real Steam log directory with -LogRoot.' }
$logRootPath = (Resolve-Path -LiteralPath $LogRoot).Path
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build/next-round/live-audit2-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build/next-round')) + '\'
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output outside evidence root.' }
if (Test-Path -LiteralPath $out) { throw 'Preserving existing evidence.' }
$null = New-Item -ItemType Directory -Path $out

function Extract-One([string]$Text, [string]$Pattern, [string]$Name) {
    $found = [regex]::Matches($Text, $Pattern)
    if ($found.Count -ne 1) { throw "Extraction mismatch: $Name count=$($found.Count)" }
    return $found[0].Value
}
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using System.Globalization; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
$specs = @(
    @{ File='EtgMultiplayerEnvironment.cs'
       Methods=@('ReplyEnvironmentTerminalState','EnvironmentIndexedTerminal','PublishEnvironmentState',
           'HandleEnvironmentState','SendEnvironmentAck','HandleEnvironmentAck','ClearPendingEnvironmentRequestsForObject',
           'ClearPendingEnvironmentReplay','EnvironmentReplayEpisodeClear',
           'BuildEnvironmentRequestPacket','TickEnvironmentSends','RefillEnvironmentSendTokens','RegisterEnvironmentRequest',
           'IsTerminalEnvironmentRequest','DispatchEnvironmentRequest','HandleEnvironmentRequest',
           'BuildEnvironmentTrapRequestPacket','BuildEnvironmentFlipRequestPacket','HostEnvironmentQueueFor',
           'EnvironmentRequestAnswersWithoutWork','IsEnvironmentDirection')
       Classes=@('EnvironmentState','ClientEnvironmentRequest','PendingEnvironmentRequest','HostEnvironmentQueue')
       Constants=@('MsgEnvironmentState','MsgEnvironmentAck','EnvironmentPacketSize','EnvironmentFlipDirectionOffset',
           'EnvironmentMinor','EnvironmentMajor','EnvironmentObject','PendingEnvironmentSendsCapacity','EnvironmentTableSpawn','EnvironmentChest','EnvironmentTrap',
           'EnvironmentAlive','EnvironmentBroken','EnvironmentSpawned','EnvironmentOpened','EnvironmentTriggered','EnvironmentDamaged',
           'EnvironmentRequestRetryInterval','EnvironmentSendRatePerSecond','EnvironmentSendBurst',
           'EnvironmentFlipRequest','EnvironmentTrapRequest','PendingHostRequestCapacity','PendingHostRequestPerConnection',
           'EnvironmentAckTerminal','EnvironmentAckUnknown','EnvironmentAckBusy','EnvironmentAckApplied') },
    @{ File='EtgMultiplayerCompanions.cs'
       Methods=@('SendCompanionState','ApplyCompanionRecord','TickCompanionProxies','DestroyCompanionProxy',
           'SendCompanionEnds','HandleCompanionState','HandleCompanionEnds','ClearCompanionProxies',
           'TickCompanions','ReleaseLocalCompanions','SendCompanionChannel')
       Classes=@('CompanionProxy','LocalCompanion')
       Constants=@('MsgCompanionState','MsgCompanionEnds','CompanionStateInterval','CompanionKindActor','CompanionKindOrbital',
           'CompanionDefinitionResendSeconds','CompanionProxyGraceSeconds','CompanionIdentityGraceSeconds','CompanionIdentityCapacity') },
    @{ File='EtgMultiplayerScoreboard.cs'; Methods=@('RefreshCardData'); Classes=@(); Constants=@() },
    @{ File='EtgMultiplayerBossAssembly.cs'; Methods=@('ClearBossAssemblies'); Classes=@('BossAssembly'); Constants=@() },
    @{ File='EtgMultiplayerMod.cs'; Methods=@('OnApplicationQuit'); Classes=@(); Constants=@() }
)
$sourceHashes = @()
foreach ($spec in $specs) {
    $path = Resolve-EtgmSrc $SourceRoot $spec.File
    $text = [IO.File]::ReadAllText($path)
    $sourceHashes += Get-FileHash -LiteralPath $path | Select-Object Path,Hash
    Copy-Item -LiteralPath $path -Destination (Join-Path $out $spec.File)
    if ($spec.File -eq 'EtgMultiplayerEnvironment.cs') {
        foreach ($partial in 'EtgMultiplayerEnvironmentRequests.cs', 'EtgMultiplayerEnvironmentReplayViews.cs') {
            $partPath = Resolve-EtgmSrc $SourceRoot $partial
            $text += [Environment]::NewLine + [IO.File]::ReadAllText($partPath)
            $sourceHashes += Get-FileHash -LiteralPath $partPath | Select-Object Path,Hash
            Copy-Item -LiteralPath $partPath -Destination (Join-Path $out $partial)
        }
    }
    foreach ($name in $spec.Methods) {
        $pieces.Add((Extract-One $text ('(?ms)^        private (?:static )?[\w\[\]]+ ' +
            [regex]::Escape($name) + '\(.*?^        \{.*?^        \}') $name))
    }
    foreach ($name in $spec.Classes) {
        $pieces.Add((Extract-One $text ('(?ms)^        private sealed class ' +
            [regex]::Escape($name) + '\s*\{.*?^        \}') $name))
    }
    foreach ($name in $spec.Constants) {
        $pieces.Add((Extract-One $text ('(?m)^        private const \w+ ' +
            [regex]::Escape($name) + ' = [^;\r\n]+;') $name))
    }
}
$pieces.Add('} }')
$wirePath = Resolve-EtgmSrc $SourceRoot 'EtgMultiplayerCompanionsWire.cs'
$wire = [IO.File]::ReadAllText($wirePath)
$pieces.Add('namespace EtgMultiplayer {')
$pieces.Add((Extract-One $wire '(?ms)^    public static class CompanionsWire\s*\{.*?^    \}' 'CompanionsWire'))
$pieces.Add('}')
Copy-Item -LiteralPath $wirePath -Destination (Join-Path $out 'EtgMultiplayerCompanionsWire.cs')
$sourceHashes += Get-FileHash -LiteralPath $wirePath | Select-Object Path,Hash
$ledgerPath = Resolve-EtgmSrc $SourceRoot 'EtgMultiplayerTransactionLedger.cs'
$ledgerCopy = Join-Path $out 'EtgMultiplayerTransactionLedger.cs'
Copy-Item -LiteralPath $ledgerPath -Destination $ledgerCopy
$sourceHashes += Get-FileHash -LiteralPath $ledgerPath | Select-Object Path,Hash
$fixture = Join-Path $PSScriptRoot 'Live20260929Round2Audit.cs'
Copy-Item -LiteralPath $fixture -Destination (Join-Path $out 'Live20260929Round2Audit.cs')
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $out 'audit_live_20260929_round2.ps1')
$extracted = Join-Path $out 'ProductMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
$exe = Join-Path $out 'Live20260929Round2Audit.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture $ledgerCopy (Resolve-EtgmSrc $SourceRoot 'EtgMultiplayerPacketSlice.cs') (Resolve-EtgmSrc $SourceRoot 'EtgMultiplayerProjectileWire.cs') 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw 'Audit compilation failed.' }
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $out 'witnesses.log')
$witnessExit = $LASTEXITCODE

$summaries = @()
$logFiles = @(Get-ChildItem -LiteralPath $logRootPath -Recurse -File)
foreach ($role in @('host','client')) {
    $name = if ($role -eq 'host') { 'etgm_pid262760.log' } else { 'etgm_pid93648.log' }
    $file = @($logFiles | Where-Object Name -eq $name)
    if ($file.Count -ne 1) { throw "Expected one $name" }
    $lines = [IO.File]::ReadAllLines($file[0].FullName)
    $cards = [Collections.Generic.List[object]]::new()
    $events = [Collections.Generic.List[object]]::new()
    $duplicates = [Collections.Generic.List[object]]::new()
    $earlyBuilds = 0
    $commitTime = $null
    for ($i = 0; $i -lt $lines.Length; $i++) {
        $line = $lines[$i]
        if ($line -match ', card=(.*?), wipe=') {
            $card = $Matches[1]
            $cards.Add([pscustomobject]@{ line=$i+1; time=$line.Substring(0,12); chars=$card.Length
                slotEntries=[regex]::Matches($card, '(?:^| )\d+:\d+/[^ ]+').Count })
        }
        if ($line -match 'Coin claim 16777218 duplicate answered:.*Accepted') {
            $duplicates.Add([pscustomobject]@{ line=$i+1; time=$line.Substring(0,12) })
        }
        if ($line -match 'Income commit 1:.*claim=16777218') { $commitTime = [TimeSpan]::Parse($line.Substring(0,12)) }
        if ($line -match '^18:57:0[7-9].*COMPANION: key=1 kind=actor id=actor owner=1 spawned=1') { $earlyBuilds++ }
        if ($line -notmatch '\[diag\]' -and
            $line -match 'COMPANION:|Coin claim|Income commit|ENV-MISS|Environment request .*expired|Environment (publish|state|target) id=(1424879462|1415259046)|LOTJ|Client sealed own room|Remote slot \d+ entered|GENAUTH-MISS|LINK-EXPIRED|Leaving|left') {
            $events.Add([pscustomobject]@{ line=$i+1; text=$line })
        }
    }
    $cards | Export-Csv -LiteralPath (Join-Path $out "$role-card-growth.csv") -NoTypeInformation -Encoding utf8
    $events | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out "$role-evidence.json") -Encoding utf8
    $summary = [ordered]@{ role=$role; file=$file[0].FullName; sha256=(Get-FileHash -LiteralPath $file[0].FullName).Hash
        lines=$lines.Length; earlyCompanionBuilds=$earlyBuilds
        coin16777218DuplicateAcceptedReplies=$duplicates.Count
        finalCard=if ($cards.Count) { $cards[$cards.Count-1] } else { $null } }
    if ($commitTime -and $duplicates.Count) {
        $last = [TimeSpan]::Parse($duplicates[$duplicates.Count-1].time)
        $summary.hostCommitToLastDuplicateSeconds = ($last - $commitTime).TotalSeconds
    }
    $summaries += [pscustomobject]$summary
}
$sourceHashes | Export-Csv -LiteralPath (Join-Path $out 'source-inputs.csv') -NoTypeInformation -Encoding utf8
foreach ($inputHash in $sourceHashes) {
    if ((Get-FileHash -LiteralPath $inputHash.Path).Hash -ne $inputHash.Hash) { throw "Source changed during audit: $($inputHash.Path)" }
}
Get-FileHash -LiteralPath (Join-Path $project 'build/EtgMultiplayerMod.dll'),
    (Join-Path (Split-Path -Parent $project) 'BepInEx/plugins/EtgMultiplayerMod.dll') |
    Select-Object Path,Hash | Export-Csv -LiteralPath (Join-Path $out 'dll-hashes.csv') -NoTypeInformation -Encoding utf8
$summaries | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'summary.json') -Encoding utf8
$summaries | ConvertTo-Json -Depth 6
Write-Output "AUDIT_EVIDENCE $out"
exit $witnessExit
