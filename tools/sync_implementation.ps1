param(
    [ValidateSet('init', 'build', 'recovery', 'recovery-plugin', 'recovery-income', 'recovery-coins', 'recovery-coin-identity', 'recovery-coin-terminal', 'recovery-coin-admission', 'recovery-coin-order', 'recovery-coin-snapshot', 'recovery-coin-adopt', 'recovery-coin-grant', 'clock', 'authority', 'goop-definitions', 'goop-effects', 'goop-ops', 'review', 'audit-tests', 'protect', 'checkpoint', 'cleanup')]
    [string]$Action = 'init',
    [string]$Run = '',
    [string]$Label = 'current',
    [string]$Source = '',
    [switch]$CoinCapacity,
    [switch]$CoinHostCut,
    [switch]$CoinPickup,
    [switch]$CoinExpiry,
    [switch]$CoinCausality,
    [switch]$CoinNamespace,
    [ValidateSet('', 'plugin', 'income', 'live', 'identity', 'terminal', 'admission', 'order',
        'snapshot', 'capacity', 'host-cut', 'pickup', 'expiry', 'causality', 'adopt', 'grant')]
    [string]$NamespaceControl = ''
)
$ErrorActionPreference = 'Stop'
if ($NamespaceControl) { $CoinNamespace = $true; $Action = 'recovery-coin-snapshot' }
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
. (Join-Path $PSScriptRoot 'test_input_index.ps1')
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$local = [IO.Path]::GetFullPath((Join-Path $project 'local'))
if (-not $Run) { $Run = Join-Path $local ('sync-implementation-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
$Run = [IO.Path]::GetFullPath($Run)
if ((Split-Path -Parent $Run) -ne $local -or (Split-Path -Leaf $Run) -notlike 'sync-implementation-*') {
    throw 'Run must be a direct local/sync-implementation-* directory.'
}
if ($Label -notmatch '^[a-zA-Z0-9-]+$') { throw 'Invalid evidence label.' }
function WriteJson($path, $value) {
    if (Test-Path -LiteralPath $path) { throw "Evidence already exists: $path" }
    $value | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath $path -Encoding utf8
}
function Identity($path) {
    $file = Get-Item -LiteralPath $path -Force
    [ordered]@{ path = $file.FullName; size = $file.Length; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
}
if ($Action -eq 'init') {
    if (Test-Path -LiteralPath $Run) { throw 'Initialization requires a fresh run.' }
    New-Item -ItemType Directory -Path $Run | Out-Null
    $old = Join-Path $local 'sync-audit-20261009-000500'
    $inputs = Get-Content -LiteralPath (Join-Path $old 'inputs.json') -Raw | ConvertFrom-Json
    $paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($row in $inputs.files) { [void]$paths.Add($row.path) }
    foreach ($root in @('src', 'etg-test-lab', 'tools', 'decompiled', 'dist')) {
        Get-ChildItem -LiteralPath (Join-Path $project $root) -File -Recurse |
            Where-Object { $_.FullName -notmatch '\\(__pycache__|node_modules|bin|obj)\\' } |
            ForEach-Object { [void]$paths.Add($_.FullName) }
    }
    $records = @()
    $drift = @()
    $prior = @{}
    foreach ($row in $inputs.files) { $prior[$row.path] = $row }
    foreach ($path in ($paths | Sort-Object)) {
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            $drift += @{ path = $path; before = $prior[$path].sha256; after = $null }
            continue
        }
        $record = Identity $path
        $record['editable'] = $path.StartsWith((Join-Path $project 'src') + '\') -or
            $path.StartsWith((Join-Path $project 'etg-test-lab') + '\') -or $path.StartsWith((Join-Path $project 'tools') + '\')
        $records += $record
        if ($prior.ContainsKey($path) -and $prior[$path].sha256 -ne $record.sha256) {
            $drift += @{ path = $path; before = $prior[$path].sha256; after = $record.sha256 }
        }
    }
    WriteJson (Join-Path $Run 'before.json') ([ordered]@{
        created = (Get-Date -Format o); project = $project; files = $records; priorDrift = $drift
        gameLaunch = $false; deploy = $false
        scope = 'Hash protection of enumerated inputs, not proof of isolated native saves. No native execution authorized.'
    })
    $snapshot = Join-Path $Run 'before-src'
    New-Item -ItemType Directory -Path $snapshot | Out-Null
    $sourceRoot = Join-Path $project 'src'
    foreach ($file in Get-EtgmSourceFile $sourceRoot) {
        $target = Join-Path $snapshot ([IO.Path]::GetRelativePath($sourceRoot, $file.FullName))
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        Copy-Item -LiteralPath $file.FullName -Destination $target
    }
    $mechanisms = Get-Content -LiteralPath (Join-Path $old 'mechanisms.json') -Raw | ConvertFrom-Json
    $matrix = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'sync_implementation_matrix.json') -Raw | ConvertFrom-Json
    foreach ($group in $matrix.groups) {
        $reference = $mechanisms.groups | Where-Object id -eq $group.id
        $group | Add-Member -NotePropertyName auditBoundary -NotePropertyValue $reference.minimumImplementationBoundary
        $group | Add-Member -NotePropertyName authority -NotePropertyValue $matrix.authority
        $group | Add-Member -NotePropertyName exceptions -NotePropertyValue $reference.exceptions
        $group | Add-Member -NotePropertyName files -NotePropertyValue $reference.expectedFiles
        $group | Add-Member -NotePropertyName budget -NotePropertyValue $reference.bandwidthCpuMemoryRisk
        $group | Add-Member -NotePropertyName protocol -NotePropertyValue $reference.protocolCompatibility
        $group | Add-Member -NotePropertyName status -NotePropertyValue 'pending-product-regression'
    }
    WriteJson (Join-Path $Run 'matrix-v1.json') $matrix
    Write-Output "RUN=$Run files=$($records.Count) priorDrift=$($drift.Count)"
    exit 0
}
if (-not (Test-Path -LiteralPath (Join-Path $Run 'before.json'))) { throw 'Missing initialized run.' }
function FinishAuditStorage {
    $cleanup = Join-Path $Run 'finish-audit-storage.ps1'
    if (-not (Test-Path -LiteralPath $cleanup)) { throw 'Missing audit storage cleanup coordinator.' }
    & 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe' -NoProfile -File $cleanup
    if ($LASTEXITCODE -ne 0) { throw 'Checkpoint storage cleanup failed; retain the checkpoint and inspect cleanup evidence.' }
}
if ($Action -eq 'cleanup') {
    FinishAuditStorage
    exit 0
}
if ($Action -eq 'checkpoint') {
    $matrixPath = (Get-ChildItem -LiteralPath $Run -File -Filter 'matrix-v*.json' |
        Where-Object { $_.BaseName -match '^matrix-v[0-9]+$' } |
        Sort-Object { [int]($_.BaseName -replace '^matrix-v', '') } | Select-Object -Last 1).FullName
    $progressPath = Join-Path $PSScriptRoot 'sync_implementation_progress.json'
    $matrix = Get-Content -LiteralPath $matrixPath -Raw | ConvertFrom-Json
    $progress = Get-Content -LiteralPath $progressPath -Raw | ConvertFrom-Json
    if ($progress.groups.Count -ne 8) { throw 'Checkpoint must preserve all eight mechanisms.' }
    foreach ($group in $matrix.groups) {
        $state = @($progress.groups | Where-Object id -eq $group.id)
        if ($state.Count -ne 1) { throw "Missing or duplicate group: $($group.id)" }
        $group.status = $state[0].status
        $group | Add-Member -NotePropertyName progress -NotePropertyValue $state[0] -Force
        $identities = @($state[0].evidence | ForEach-Object { Identity (Join-Path $project $_) })
        $group | Add-Member -NotePropertyName evidenceIdentities -NotePropertyValue $identities -Force
    }
    $matrix.schema = [Math]::Max(2, $matrix.schema)
    if ($progress.PSObject.Properties['phaseZero']) {
        $phaseZero = $progress.phaseZero
        $phaseZero | Add-Member -NotePropertyName evidenceIdentities -NotePropertyValue @(
            $phaseZero.evidence | ForEach-Object { Identity (Join-Path $project $_) }
        ) -Force
        $matrix | Add-Member -NotePropertyName phaseZero -NotePropertyValue $phaseZero -Force
    }
    if ($matrix.PSObject.Properties['eightGroupCloseout']) {
        $closeout = Get-Content -LiteralPath $matrix.eightGroupCloseout.path -Raw | ConvertFrom-Json
        foreach ($entry in $closeout) {
            $settlement = $progress.closeoutEvidence.PSObject.Properties[$entry.id]
            if ($null -eq $settlement) { continue }
            $entry.state = $settlement.Value.state
            $entry.verifiedEvidence = @($settlement.Value.evidence | ForEach-Object { Identity (Join-Path $project $_) })
            $entry | Add-Member -NotePropertyName verifiedScope -NotePropertyValue $settlement.Value.scope -Force
        }
        $closeoutPath = Join-Path $Run "eight-group-closeout-$Label.json"
        WriteJson $closeoutPath $closeout
        $matrix.eightGroupCloseout = Identity $closeoutPath
    }
    $matrix | Add-Member -NotePropertyName previousMatrix -NotePropertyValue (Identity $matrixPath) -Force
    $matrix | Add-Member -NotePropertyName checkpoint -NotePropertyValue @{
        created = (Get-Date -Format o); status = $progress.status; protocol = $progress.protocol
        source = Identity $matrixPath; progress = Identity $progressPath
        remainingCommon = $progress.remainingCommon; commands = $progress.commands
        currentSources = @(Get-EtgmSourceFile (Join-Path $project 'src') | ForEach-Object { Identity $_.FullName })
    } -Force
    WriteJson (Join-Path $Run "matrix-$Label.json") $matrix
    Write-Output "CHECKPOINT matrix-$Label.json groups=8 status=$($progress.status)"
    FinishAuditStorage
    exit 0
}
if ($Action -eq 'protect') {
    if (Test-Path -LiteralPath (Join-Path $Run 'outputs-retired.json')) {
        throw 'Historical test outputs were intentionally retired. Keep before.json immutable; use a fresh run and reviewed current inputs for new protection checks.'
    }
    $baseline = Get-Content -LiteralPath (Join-Path $Run 'before.json') -Raw | ConvertFrom-Json
    $changed = @()
    $violations = @()
    foreach ($row in $baseline.files) {
        $hash = if (Test-Path -LiteralPath $row.path) { (Get-FileHash -LiteralPath $row.path -Algorithm SHA256).Hash } else { $null }
        if ($hash -ne $row.sha256) {
            $change = @{ path = $row.path; before = $row.sha256; after = $hash }
            if ($row.editable) { $changed += $change } else { $violations += $change }
        }
    }
    WriteJson (Join-Path $Run "protection-$Label.json") @{ checked = $baseline.files.Count; editableChanges = $changed; violations = $violations }
    Write-Output "PROTECTION checked=$($baseline.files.Count) editableChanges=$($changed.Count) violations=$($violations.Count)"
    if ($violations.Count) { exit 1 }
    exit 0
}
$out = Join-Path $Run "$Action-$Label"
if (Test-Path -LiteralPath $out) { throw "Evidence already exists: $out" }
New-Item -ItemType Directory -Path $out | Out-Null
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = [IO.Path]::GetFullPath($Source)
if (-not $CoinNamespace -and (Test-Path -LiteralPath (Join-Path $Source 'EtgMultiplayerCoinNamespace.cs'))) {
    $namespaceActions = @{
        'recovery-plugin'='plugin'; 'recovery-income'='income'; 'recovery-coins'='live'
        'recovery-coin-identity'='identity'; 'recovery-coin-terminal'='terminal'
        'recovery-coin-admission'='admission'; 'recovery-coin-order'='order'
        'recovery-coin-adopt'='adopt'; 'recovery-coin-grant'='grant'
    }
    if ($Action -eq 'recovery-coin-snapshot') {
        $NamespaceControl = if ($CoinExpiry) { 'expiry' } elseif ($CoinPickup) { 'pickup' }
            elseif ($CoinHostCut) { 'host-cut' } elseif ($CoinCausality) { 'causality' }
            elseif ($CoinCapacity) { 'capacity' } else { 'snapshot' }
    } elseif ($namespaceActions.ContainsKey($Action)) { $NamespaceControl = $namespaceActions[$Action] }
    if ($NamespaceControl) { $CoinNamespace = $true; $Action = 'recovery-coin-snapshot' }
}
if ($CoinNamespace) { $CoinExpiry = $true }
if ($CoinCausality -and -not $CoinNamespace) { $CoinCapacity = $true }
if ($CoinExpiry) { $CoinPickup = $true }
if ($CoinPickup) { $CoinHostCut = $true }
if ($CoinNamespace) { $CoinCausality = $false; $CoinCapacity = $false }
if ($Action -eq 'audit-tests') {
    $suiteDir = Join-Path $project 'etg-test-lab/support/sync_audit'
    if (-not (Test-Path -LiteralPath $suiteDir -PathType Container) -or -not @(Get-ChildItem -LiteralPath $suiteDir -Filter 'test_*.py' -File -Recurse).Count) { throw 'Missing sync_audit test inputs.' }
    $command = @('-3.13', '-B', '-W', 'error::ResourceWarning', '-m', 'unittest', 'discover',
        '-s', (Join-Path $project 'etg-test-lab\support\sync_audit'), '-p', 'test_*.py', '-v')
    $output = & py @command 2>&1
    $code = $LASTEXITCODE
    $log = Join-Path $out 'tests.log'
    [IO.File]::WriteAllLines($log, @($output | ForEach-Object { [string]$_ }), [Text.UTF8Encoding]::new($false))
    $paths = @(Get-ChildItem -LiteralPath (Join-Path $project 'tools\sync_audit') -Filter '*.py' -File |
        ForEach-Object FullName)
    $paths += @(Get-ChildItem -LiteralPath (Join-Path $project 'tools') -Filter 'sync_*.py' -File |
        ForEach-Object FullName)
    $paths += @(Get-ChildItem -LiteralPath (Join-Path $project 'etg-test-lab\support\sync_audit') -Filter '*.py' -File |
        ForEach-Object FullName)
    WriteJson (Join-Path $out 'result.json') @{
        command = @('py') + $command; exit = $code; log = Identity $log
        sources = @($paths | Sort-Object -Unique | ForEach-Object { Identity $_ })
        runner = Identity $PSCommandPath; nativeRuntime = $false
    }
    $output | Write-Output
    exit $code
}
if ($Action -eq 'review') {
    $fixture = Join-Path $project 'etg-test-lab\support\test_sync_review_states.py'
    $before = Join-Path $Run 'before-src\EtgMultiplayerMod.cs'
    $current = Join-Path $Source 'EtgMultiplayerMod.cs'
    $command = @('-3.13', '-B', $fixture, '--before', $before, '--current', $current)
    $output = & py @command 2>&1
    $code = $LASTEXITCODE
    $log = Join-Path $out 'tests.log'
    [IO.File]::WriteAllLines($log, @($output | ForEach-Object { [string]$_ }), [Text.UTF8Encoding]::new($false))
    WriteJson (Join-Path $out 'result.json') @{
        command = @('py') + $command; testExit = $code; log = Identity $log
        sources = @($before, $current, $fixture, (Join-Path $PSScriptRoot 'sync_audit\review.py'),
            (Join-Path $PSScriptRoot 'sync_audit\plans.py')) | ForEach-Object { Identity $_ }
        productExecution = $false; runner = Identity $PSCommandPath
    }
    $output | Write-Output
    exit $code
}
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$managed = Join-Path $game 'EtG_Data\Managed'
$switches = @('-nologo', '-utf8output', '-codepage:65001', '-langversion:5', '-optimize+')
if ($Action -eq 'build') {
    $artifact = Join-Path $out 'EtgMultiplayerMod.dll'
    $sources = @(Get-EtgmSourceFile $Source | ForEach-Object FullName)
    $names = @('mscorlib', 'System', 'System.Core', 'Assembly-CSharp', 'Assembly-CSharp-firstpass', 'PlayMaker',
        'UnityEngine', 'UnityEngine.CoreModule', 'UnityEngine.ImageConversionModule', 'UnityEngine.PhysicsModule',
        'UnityEngine.Physics2DModule', 'UnityEngine.IMGUIModule', 'UnityEngine.ParticleSystemModule',
        'UnityEngine.TextRenderingModule', 'UnityEngine.JSONSerializeModule')
    $refs = @($names | ForEach-Object { Join-Path $managed "$_.dll" })
    $refs += @(Join-Path $game 'BepInEx\core\BepInEx.dll'; Join-Path $game 'BepInEx\core\0Harmony.dll')
    $switches += @('-nostdlib+', '-target:library')
} else {
    $artifact = Join-Path $out 'RecoveryMechanismTests.exe'
    $sources = @((Join-Path $Source 'EtgMultiplayerProtocol.cs'), (Join-Path $Source 'EtgMultiplayerRecoveryReadiness.cs'),
        (Join-Path $Source 'EtgMultiplayerReliableStream.cs'),
        (Join-Path $project 'etg-test-lab\support\RecoveryMechanismTests.cs'))
    if ($Action -in @('recovery-plugin', 'recovery-income', 'recovery-coins', 'recovery-coin-identity', 'recovery-coin-terminal', 'recovery-coin-admission', 'recovery-coin-order', 'recovery-coin-snapshot', 'recovery-coin-adopt', 'recovery-coin-grant')) {
        $extracted = Join-Path $out 'RecoveryProductMembers.cs'
        $members = @{
            'EtgMultiplayerMod.cs' = @('BeginRecoveryBarrier', 'RecoveryBaselineReady', 'TickRecoveryBarrier', '?RecoveryNamespaceMatches')
            'EtgMultiplayerCurrency.cs' = @('IncomeDomainProvider', 'IncomeDomainReady', 'OnIncomeRecoveryCancelled',
                'IncomeApplicationReady', 'InstallIncomeBaseline', 'InstallBaselineCoinState', 'baselineIdFrom',
                'SyntheticCommit', 'CommitContentHash', 'RequestIncomePersist', 'TickIncomePersist',
                'WriteIncomeJournal', 'IncomePersistRetrySeconds', 'IncomePersistMaxAttempts', 'RecoveryKindIncome',
                '?TryPrepareBaselineCoinState', 'CoinBaselineCoinSize', 'AckNeedBaseline',
                '?pendingCoinExpirations')
        }
        if ($Action -in @('recovery-coins', 'recovery-coin-identity', 'recovery-coin-terminal', 'recovery-coin-admission', 'recovery-coin-order', 'recovery-coin-snapshot', 'recovery-coin-adopt', 'recovery-coin-grant')) {
            $members['EtgMultiplayerCurrency.cs'] += @('WorldCoin', 'ApplyLiveCoinBaseline',
                'CreateCoinReplica', 'DestroyCoinReplica', 'worldCoins', 'coinIdByObject',
                'CoinPhaseGrounded', 'coinSourceMisses', 'liveBaselineInstalls',
                'liveBaselineCoins', 'metaReplicasMade', 'RequestIncomeBaseline',
                'coinBaselineRequestAt', 'CoinBaselineRequestSeconds',
                'coinTerminalCapacityHolds',
                # #382: ApplyLiveCoinBaseline 现在用与重播同一套跟位守卫。
                'CoinWirePose', 'FollowCoinWirePose', 'CoinWirePoseDeadZone',
                'CoinWirePoseDeadZoneSq', 'coinFlights', 'CoinFlight')
            $members['EtgMultiplayerCombat.cs'] = @('IsFinite')
            $members['EtgMultiplayerWorldLoot.cs'] = @('groundLootTraceLines')
        }
        if ($Action -in @('recovery-coin-identity', 'recovery-coin-terminal', 'recovery-coin-admission', 'recovery-coin-order', 'recovery-coin-snapshot', 'recovery-coin-adopt', 'recovery-coin-grant')) {
            $members['EtgMultiplayerCurrency.cs'] += @('HandleCoinBaseline', '?ValidateLiveCoinBaselineRows',
                'incomeProtocolErrors', 'incomeStaleBranchRejects')
        }
        if ($Action -eq 'recovery-coin-order') {
            $members['EtgMultiplayerCurrency.cs'] += @('HandleCoinSpawn', 'HandleCoinRemove',
                'CoinSpawnPacketSize', 'CoinRemovePacketSize', 'coinTerminalStaleRejects')
        }
        if ($Action -eq 'recovery-coin-snapshot') {
            $members['EtgMultiplayerMod.cs'] += 'Magic'
            $members['EtgMultiplayerIdentity.cs'] = @('ProtocolRevision')
            $members['EtgMultiplayerCurrency.cs'] += @('BuildCoinBaseline', 'MsgCoinBaseline',
                '?LiveBaselineMaxTerminals', '?LiveBaselineMaxCoins', 'HandleCoinSpawn',
                'CoinSpawnPacketSize', 'coinTerminalStaleRejects')
        }
        if ($Action -eq 'recovery-coin-adopt' -or $CoinHostCut) {
            $members['EtgMultiplayerMod.cs'] += 'Magic'
            $members['EtgMultiplayerIdentity.cs'] = @('ProtocolRevision')
            $members['EtgMultiplayerCurrency.cs'] += @('HandleCoinAnnounce', 'HandleCoinAdopt', 'PruneAnnounceKeys',
                'BuildCoinAdopt', 'BuildCoinSpawn', 'BuildCoinBaseline', 'MsgCoinBaseline', 'HandleCoinSpawn', 'FinishCoin', 'AnnouncedCoin', 'AnnounceKey',
                '?AnnounceReceipt', 'announcedCoins', 'announcedByKey', 'announcedKeyOrder',
                'CoinAnnouncePacketSize', 'CoinAdoptPacketSize', 'CoinSpawnPacketSize', 'CoinPhaseCollected',
                'CoinAnnounceKeyHistory', 'MsgCoinAdopt', 'MsgCoinSpawn', 'nextCoinId', 'coinTerminalStaleRejects',
                'coinAnnounceDuplicates', 'coinAnnounceConflicts', 'coinAnnounceAssetMisses',
                'coinAnnounceValueMismatches', 'coinAnnounceRejects', 'coinAnnounceCapacityRejects')
        }
        if ($CoinCausality) {
            $members['EtgMultiplayerCurrency.cs'] += 'MsgCoinSpawn'
        }
        if ($CoinHostCut) {
            $members['EtgMultiplayerCurrency.cs'] += @('RegisterHostWorldCoin',
                'metaCoinsRegistered', 'coinSpawnsObserved', 'HostAnnounceCoinRemoval',
                'CoinRemoveResend', 'coinRemoveResends', 'CoinRemoveResendSeconds',
                'CoinSpawnResendSeconds', 'coinRemoveResendsSent', 'BuildCoinRemove',
                'CoinRemovePacketSize', 'MsgCoinRemove', 'HandleCoinRemove')
        }
        if ($Action -eq 'recovery-coin-grant' -or $CoinPickup) {
            $members['EtgMultiplayerMod.cs'] += 'Magic'
            $members['EtgMultiplayerIdentity.cs'] = @('ProtocolRevision')
            $members['EtgMultiplayerCurrency.cs'] += @('HandleCoinGrant', 'HandleCoinLedger', 'ApplyIncomeCommit',
                'GrantTeamIncome', 'FinishCoin', 'BuildCoinGrant', 'BuildCoinLedger', '?HoldCoinGrant',
                'CoinGrantPacketSize', 'CoinLedgerPacketSize', 'MsgCoinGrant', 'MsgCoinLedger',
                'CoinPhaseCollected', 'incomeCoveredDuplicates', 'incomeAppliedCommits',
                'coinClaimTerminalRejects', 'coinCollectRejects')
        }
        if ($CoinPickup) {
            $members['EtgMultiplayerCurrency.cs'] += @('CurrencyPickupPrefix', 'ObserveWorldCoin',
                'ContainsAnnouncedCoin', 'BuildCoinAnnounce', 'nextCoinAnnounceToken',
                'localCoinSourceEventId', 'CoinAnnounceRetrySeconds', 'MsgCoinAnnounce',
                'coinObserveEntryLog', 'ResetCoinPickupLatch', 'CoinPickupLatch',
                'BeginLocalCoinClaim', 'BuildCoinClaim', 'NextCoinClaimId', 'nextCoinClaimId',
                'CoinClaimRetrySeconds', 'CoinClaimPacketSize', 'MsgCoinClaim', 'clientClaims',
                'CoinClaimAttemptBudget', 'CoinClaimSlowRetrySeconds', 'coinClaimStarved')
        }
        if ($CoinExpiry) {
            $members['EtgMultiplayerCurrency.cs'] += @('ClearWorldCoins', 'WorldCoinReset',
                'ResetIncomeState', 'CoinFlight', 'coinFlights', 'CoinPhaseExpired',
                'coinExpiryScanAt', 'CoinExpiryScanSeconds', 'incomeWallets', 'coinClaims',
                'pendingIncomeCommits', 'PendingIncomeCommit', 'coinSnapshotAt',
                '?TryExpireWorldCoin', '?RetireCoinView')
        }
        if ($CoinNamespace) {
            $members['EtgMultiplayerCurrency.cs'] += 'WalletAckState'
            if ($NamespaceControl -eq 'plugin' -or $NamespaceControl -eq 'income') {
                $members['EtgMultiplayerCurrency.cs'] = @($members['EtgMultiplayerCurrency.cs'] |
                    Where-Object { $_ -ne 'ApplyLiveCoinBaseline' })
                $switches += '-define:COIN_NAMESPACE_CONTROL_PLUGIN'
            }
            if ($NamespaceControl -eq 'grant') { $switches += '-define:COIN_GRANT_CONTROL' }
            if (Test-Path -LiteralPath (Join-Path $Source 'EtgMultiplayerCoinNamespace.cs')) {
                $switches += '-define:COIN_NAMESPACE_WIRE'
            }
        }
        $coinTransferSource = Join-Path $Source 'EtgMultiplayerCoinBaselineTransfer.cs'
        if (Test-Path -LiteralPath $coinTransferSource) {
            if ($Action -in @('recovery-coin-snapshot', 'recovery-coin-adopt')) {
                $members['EtgMultiplayerWorld.cs'] = @('WrapRunPacket', 'WrapWithScope')
                $switches += '-define:COIN_SNAPSHOT_TRANSFER'
            } else {
                $members['EtgMultiplayerCoinBaselineTransfer.cs'] = @('coinSnapshotApplying', 'coinSnapshotRevisionBoundary')
            }
        }
        foreach ($key in @($members.Keys)) { $members[$key] = @($members[$key] | Select-Object -Unique) }
        & (Join-Path $PSScriptRoot 'extract_product_members.ps1') -Source $Source -Out $extracted -Members $members
        $sources = $sources[0..2] + @((Join-Path $Source 'EtgMultiplayerIncome.cs'), $extracted,
            (Join-Path $project 'etg-test-lab\support\RecoveryPluginTests.cs'),
            (Join-Path $project 'etg-test-lab\support\RecoveryIncomePersistenceTests.cs'))
        $controlMain = @{
            plugin='EtgMultiplayerPlugin'; income='RecoveryIncomePersistenceTests'; live='RecoveryLiveCoinTests'
            identity='RecoveryCoinIdentityTests'; terminal='RecoveryCoinTerminalTests'; admission='RecoveryCoinAdmissionTests'
            order='RecoveryCoinOrderTests'; snapshot='RecoveryCoinSnapshotTests'; capacity='RecoveryCoinCapacityTests'
            'host-cut'='RecoveryCoinHostCutTests'; pickup='RecoveryCoinPickupTests'; expiry='RecoveryCoinExpiryTests'
            causality='RecoveryCoinCausalityTests'; adopt='RecoveryCoinAdoptTests'; grant='RecoveryCoinGrantTests'
        }
        $switches += if ($NamespaceControl) { "-main:EtgMultiplayer.$($controlMain[$NamespaceControl])" }
            elseif ($Action -eq 'recovery-income') { '-main:EtgMultiplayer.RecoveryIncomePersistenceTests' }
            elseif ($Action -eq 'recovery-coin-adopt') { '-main:EtgMultiplayer.RecoveryCoinAdoptTests' }
            elseif ($Action -eq 'recovery-coin-grant') { '-main:EtgMultiplayer.RecoveryCoinGrantTests' }
            elseif ($CoinNamespace) { '-main:EtgMultiplayer.RecoveryCoinNamespaceTests' }
            elseif ($CoinExpiry) { '-main:EtgMultiplayer.RecoveryCoinExpiryTests' }
            elseif ($CoinPickup) { '-main:EtgMultiplayer.RecoveryCoinPickupTests' }
            elseif ($CoinHostCut) { '-main:EtgMultiplayer.RecoveryCoinHostCutTests' }
            elseif ($Action -eq 'recovery-coin-snapshot' -and $CoinCausality) { '-main:EtgMultiplayer.RecoveryCoinCausalityTests' }
            elseif ($Action -eq 'recovery-coin-snapshot' -and $CoinCapacity) { '-main:EtgMultiplayer.RecoveryCoinCapacityTests' }
            elseif ($Action -eq 'recovery-coin-snapshot') { '-main:EtgMultiplayer.RecoveryCoinSnapshotTests' }
            elseif ($Action -eq 'recovery-coin-order') { '-main:EtgMultiplayer.RecoveryCoinOrderTests' }
            elseif ($Action -eq 'recovery-coin-admission') { '-main:EtgMultiplayer.RecoveryCoinAdmissionTests' }
            elseif ($Action -eq 'recovery-coin-terminal') { '-main:EtgMultiplayer.RecoveryCoinTerminalTests' }
            elseif ($Action -eq 'recovery-coin-identity') { '-main:EtgMultiplayer.RecoveryCoinIdentityTests' }
            elseif ($Action -eq 'recovery-coins') { '-main:EtgMultiplayer.RecoveryLiveCoinTests' }
            else { '-main:EtgMultiplayer.EtgMultiplayerPlugin' }
        if ($Action -in @('recovery-coins', 'recovery-coin-identity', 'recovery-coin-terminal', 'recovery-coin-admission', 'recovery-coin-order', 'recovery-coin-snapshot', 'recovery-coin-adopt', 'recovery-coin-grant')) {
            $sources += Join-Path $project 'etg-test-lab\support\RecoveryLiveCoinTests.cs'
            $switches += '-define:RECOVERY_LIVE_COINS'
        }
        if ($Action -in @('recovery-coin-identity', 'recovery-coin-terminal', 'recovery-coin-admission', 'recovery-coin-order')) {
            $sources += Join-Path $project 'etg-test-lab\support\RecoveryCoinIdentityTests.cs'
        }
        if ($Action -in @('recovery-coin-terminal', 'recovery-coin-order')) {
            $sources += Join-Path $project 'etg-test-lab\support\RecoveryCoinTerminalTests.cs'
        }
        if ($Action -eq 'recovery-coin-order') {
            $sources += Join-Path $project 'etg-test-lab\support\RecoveryCoinOrderTests.cs'
        }
        if ($Action -eq 'recovery-coin-admission') {
            $sources += Join-Path $project 'etg-test-lab\support\RecoveryCoinAdmissionTests.cs'
        }
        if ($Action -eq 'recovery-coin-adopt' -or $CoinHostCut) {
            $sources += Join-Path $project 'etg-test-lab\support\RecoveryCoinAdoptTests.cs'
            $switches += '-define:COIN_ADOPT_TEST'
        }
        if ($Action -eq 'recovery-coin-grant') {
            $sources += @((Join-Path $project 'etg-test-lab\support\RecoveryCoinGrantTests.cs'),
                (Join-Path $Source 'EtgMultiplayerTransport.cs'))
        }
        if ($Action -in @('recovery-coin-snapshot', 'recovery-coin-adopt')) {
            $sources += @((Join-Path $project 'etg-test-lab\support\RecoveryCoinSnapshotTests.cs'),
                (Join-Path $(if ($CoinNamespace) { $Source } else { Join-Path $project 'src' }) 'EtgMultiplayerCoinBaselineWire.cs'))
            if ($CoinNamespace) {
                $sources += Join-Path $project 'etg-test-lab\support\RecoveryCoinNamespaceTests.cs'
                $namespaceSource = Join-Path $Source 'EtgMultiplayerCoinNamespace.cs'
                if (Test-Path -LiteralPath $namespaceSource) { $sources += $namespaceSource }
                if ($NamespaceControl -in @('identity', 'terminal', 'admission', 'order')) {
                    $sources += Join-Path $project 'etg-test-lab\support\RecoveryCoinIdentityTests.cs'
                }
                if ($NamespaceControl -in @('terminal', 'order')) {
                    $sources += Join-Path $project 'etg-test-lab\support\RecoveryCoinTerminalTests.cs'
                }
                if ($NamespaceControl -in @('admission', 'order', 'grant', 'causality', 'capacity')) {
                    $sources += Join-Path $project "etg-test-lab\support\RecoveryCoin$($NamespaceControl.Substring(0,1).ToUpperInvariant() + $NamespaceControl.Substring(1))Tests.cs"
                }
                if ($NamespaceControl -eq 'causality') {
                    $sources += Join-Path $project 'etg-test-lab\support\RecoveryCoinCapacityTests.cs'
                }
            }
            if ($CoinCapacity) { $sources += Join-Path $project 'etg-test-lab\support\RecoveryCoinCapacityTests.cs' }
            if ($CoinCausality) { $sources += Join-Path $project 'etg-test-lab\support\RecoveryCoinCausalityTests.cs' }
            if ($CoinHostCut) {
                $sources += Join-Path $project 'etg-test-lab\support\RecoveryCoinHostCutTests.cs'
                $resend = Join-Path $out 'CoinRemoveResendProduct.cs'
                & (Join-Path $project 'etg-test-lab\support\extract_coin_remove_resend.ps1') -Source $Source -Out $resend
                $sources += $resend
            }
            if ($CoinPickup) {
                $sources += Join-Path $project 'etg-test-lab\support\RecoveryCoinPickupTests.cs'
                $switches += '-define:COIN_PICKUP_TEST'
            }
            if ($CoinExpiry) {
                $sources += Join-Path $project 'etg-test-lab\support\RecoveryCoinExpiryTests.cs'
                $expiry = Join-Path $out 'CoinExpiryProduct.cs'
                & (Join-Path $project 'etg-test-lab\support\extract_coin_remove_resend.ps1') -Source $Source -Out $expiry -Block Expiry
                $sources += $expiry
                $flight = Join-Path $out 'CoinFlightNullProduct.cs'
                & (Join-Path $project 'etg-test-lab\support\extract_coin_remove_resend.ps1') -Source $Source -Out $flight -Block FlightNull
                $sources += $flight
            }
            if (Test-Path -LiteralPath $coinTransferSource) {
                $sources += @($coinTransferSource, (Join-Path $Source 'EtgMultiplayerTransport.cs'))
            }
        }
    }
    if ($Action -eq 'clock' -or $Action -eq 'authority') {
        $extracted = Join-Path $out 'ClockProductMembers.cs'
        $members = @{
            'EtgMultiplayerMod.cs' = @('EnemyState', 'EnemySample', 'GetEnemySample', 'IsEnemySampleNewer',
                'HandleEnemySnap', 'SampleArrivalTime', 'InterpEntity', 'InterpEntityHistory', '?InterpEnemyHistory',
                'EnemySnapshotRecordSize', 'MsgEnemySnap',
                'EnemySnapFlagFlip', 'EnemySnapFlagHittable', 'EnemySnapFlagVisible', 'EnemySnapFlagGunHidden',
                'EnemySnapFlagHandHidden', 'EnemySnapFlagGone', 'EnemySnapFlagInactive', 'EnemySnapFlagEngaged', 'EnemySnapDefinedFlags')
            'EtgMultiplayerWorld.cs' = @('PendingEnemyPose', 'MaxPendingEnemyPoses', 'MaxMissingEnemyIds')
        }
        if ($Action -eq 'authority') { $members['EtgMultiplayerMod.cs'] += 'ApplyEnemyBodyFrame' }
        if ($Action -eq 'clock') {
            $members['EtgMultiplayerMod.cs'] += @('TickEnemyGhosts', 'EnemySnapInterval',
                'EnemySnapshotTimeout', 'ReplicaBodyResyncEpsilon')
            $switches += '-define:CLOCK_TICK'
        }
        & (Join-Path $PSScriptRoot 'extract_product_members.ps1') -Source $Source -Out $extracted -Members $members
        $sources = @((Join-Path $Source 'EtgMultiplayerSampleHistory.cs'), $extracted,
            (Join-Path $project 'etg-test-lab\support\ClockMechanismTests.cs'))
        $gunWire = Join-Path $Source 'EtgMultiplayerEnemyGunPoseWire.cs'
        if (Test-Path -LiteralPath $gunWire) { $sources += $gunWire }
        if ($extracted -and (Select-String -LiteralPath $extracted -SimpleMatch 'ProjectileWire.ReadSingle' -Quiet)) { $sources += Join-Path $Source 'EtgMultiplayerProjectileWire.cs' }
        if ($Action -eq 'clock') { $sources += Join-Path $project 'etg-test-lab\support\ClockTickBoundary.cs' }
        if ($Action -eq 'authority') {
            $sources += Join-Path $project 'etg-test-lab\support\AuthorityEventTests.cs'
            $switches += '-define:AUTHORITY_EVENTS'
            $longitudinal = Join-Path $local 'sync-audit-20261009-000500\longitudinal.json'
            $data = Get-Content -LiteralPath $longitudinal -Raw | ConvertFrom-Json
            $events = @(foreach ($chain in $data.chains) {
                foreach ($entry in $chain.events) {
                    [ordered]@{ id = $entry.id; script = $chain.behavior.value.BulletScript.scriptTypeName
                        info = $entry.event.eventInfo; audio = $entry.event.eventAudio
                        vfx = $entry.event.eventVfx; stop = $entry.event.eventStopVfx }
                }
                if (-not $chain.events.Count) {
                    [ordered]@{ id = $chain.behavior.id; script = $chain.behavior.value.BulletScript.scriptTypeName
                        info = ''; audio = ''; vfx = ''; stop = '' }
                }
            })
            $authored = Join-Path $out 'authored-events.json'
            WriteJson $authored $events
            WriteJson (Join-Path $out 'authored-input.json') @{ source = Identity $longitudinal; fixture = Identity $authored }
        }
    }
    if ($Action -eq 'goop-definitions') {
        $extracted = Join-Path $out 'GoopDefinitionProductMembers.cs'
        & (Join-Path $PSScriptRoot 'extract_product_members.ps1') -Source $Source -Out $extracted -Members @{
            'EtgMultiplayerGoop.cs' = @('GoopDefinitionCache', 'ResolveGoopDefinition',
                'goopDefinitions', 'goopDefinitionIndex', 'goopDefinitionByName', 'goopDefinitionsDirty',
                'goopDefinitionTablesSent', 'GoopDefinitionFingerprint', 'MixBits', 'GoopDefinitionIndexFor',
                'GoopDefinitionByIndex', 'BuildGoopDefinitionTable', 'HandleGoopDefinitions',
                '?GoopDefinitionKey', '?goopReceivedDefinitionKeys', '?goopRegisteredDefinitionKeys',
                '?MixGoopString', '?MixGoopDefinition', '?MixGoopEffect', '?GoopFingerprintMixer', '?GoopFloatBits')
            'EtgMultiplayerGoopBaseline.cs' = @('GoopDefinitionTableFingerprint')
        }
        $sources = $sources[0..2] + @((Join-Path $Source 'EtgMultiplayerGoopWire.cs'), $extracted,
            (Join-Path $project 'etg-test-lab\support\GoopDefinitionTests.cs'))
    }
    if ($Action -eq 'goop-effects') {
        $extracted = Join-Path $out 'GoopEffectProductMembers.cs'
        & (Join-Path $PSScriptRoot 'extract_product_members.ps1') -Source $Source -Out $extracted -Usings @('HarmonyLib', 'System.Reflection') -Members @{
            'EtgMultiplayerGoop.cs' = @('InstallGoopHooks', 'GoopEffectPostfix', 'GoopIgniteCellPostfix',
                '?GoopEffectAllowed', '?GoopEffectPrefix', '?GoopProcessActorPrefix')
        }
        $sources = @($extracted, (Join-Path $project 'etg-test-lab\support\GoopEffectAuthorityTests.cs'))
    }
    if ($Action -eq 'goop-ops') {
        $extracted = Join-Path $out 'GoopOperationProductMembers.cs'
        & (Join-Path $PSScriptRoot 'extract_product_members.ps1') -Source $Source -Out $extracted -Members @{
            'EtgMultiplayerGoop.cs' = @('GoopOp', 'GoopRecord', 'GoopAppend', 'TickGoop', 'BuildGoopOps', 'RemainingTicks',
                'HandleGoopOps', 'DrainReceivedGoopOps', 'PendingGoopOp', 'pendingGoopOps', 'receivedGoopOps', 'GoopReceiveOpsPerFrame',
                'ApplyGoopOp', 'GoopAgeReplayedOp', 'IsGoopOpApplied', 'MarkGoopOpApplied',
                'SettleGoopOp', 'GoopRepairSettled', 'NoteGoopUnresolved', 'MinGoopUnresolved',
                'RequestGoopReplay', 'RequestGoopBaseline', 'GoopCut', '?hasAppliedGoopSequence', '?goopSnapshotRequired',
                'GoopJournalCapacity', 'GoopLiveDatagramsPerFrame', 'GoopJournalPruneSlack',
                'GoopUnresolvedCapacity', 'GoopReplayAgeFloorSeconds', 'GoopBaselineProactiveSeconds')
            'EtgMultiplayerGoopBaseline.cs' = @('clientGoopBaselinePhase', 'GoopBaselinePhaseIdle')
        }
        $sources = $sources[0..2] + @((Join-Path $Source 'EtgMultiplayerGoopWire.cs'), $extracted,
            (Join-Path $project 'etg-test-lab\support\GoopOperationTests.cs'))
    }
    $refs = @('C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.dll',
        'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Core.dll')
    if ($Action -eq 'authority') { $refs += 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Web.Extensions.dll' }
    $switches += '-target:exe'
}
$args = $switches + @("-out:$artifact") + @($refs | ForEach-Object { "-r:$_" }) + $sources
$rsp = Join-Path $out 'compile.rsp'
[IO.File]::WriteAllLines($rsp, @($args | ForEach-Object { '"' + $_ + '"' }), [Text.UTF8Encoding]::new($true))
$compileOutput = & $compiler '-noconfig' ("@" + $rsp) 2>&1
$compileExit = $LASTEXITCODE
[IO.File]::WriteAllLines((Join-Path $out 'compile.log'), @($compileOutput | ForEach-Object { [string]$_ }), [Text.UTF8Encoding]::new($false))
$record = [ordered]@{ command = @($compiler, '-noconfig', "@$rsp"); compileExit = $compileExit
    sources = @($sources | ForEach-Object { Identity $_ }); references = @($refs | ForEach-Object { Identity $_ })
    compiler = Identity $compiler; runner = Identity $PSCommandPath
    response = Identity $rsp; log = Identity (Join-Path $out 'compile.log'); nativeRuntime = $false }
if ($compileExit -eq 0) {
    $record['artifact'] = Identity $artifact
    if ($Action -ne 'build') {
        $testArgs = @()
        if ($Action -eq 'authority') { $testArgs += $authored }
        $record['testCommand'] = @($artifact) + $testArgs
        $testOutput = & $artifact @testArgs 2>&1
        $record['testExit'] = $LASTEXITCODE
        $testOutput | Set-Content -LiteralPath (Join-Path $out 'tests.log') -Encoding utf8
        $record['testLog'] = Identity (Join-Path $out 'tests.log')
        $testOutput | Write-Output
    }
} else { $compileOutput | Write-Output }
WriteJson (Join-Path $out 'result.json') $record
Write-Output "$Action compileExit=$compileExit out=$out"
if ($compileExit -ne 0) { exit $compileExit }
if ($Action -ne 'build') { exit $record.testExit }
exit 0
