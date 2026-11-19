param([switch]$Mutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build/crest-offering-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$sources = @{}
foreach ($name in @('EtgMultiplayerCrestState.cs','EtgMultiplayerCrestWire.cs','EtgMultiplayerCrestOfferingWire.cs',
    'EtgMultiplayerCrestOffering.cs','EtgMultiplayerCrestRecovery.cs','EtgMultiplayerTransactionLedger.cs')) {
    $sources[$name] = [IO.File]::ReadAllText((Join-Path $project "src/$name"))
}
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CrestOfferingTests.cs'))
$environmentSource = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerEnvironment.cs'))
$conversationSource = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerCrestConversation.cs'))
function Read-Member([string]$source, [string]$signature) {
    $start = $source.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing production member: $signature" }
    $opening = $source.IndexOf('{', $start)
    $depth = 0
    for ($position = $opening; $position -lt $source.Length; $position++) {
        if ($source[$position] -eq '{') { $depth++ }
        if ($source[$position] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $source.Substring($start, $position - $start + 1) }
        }
    }
    throw "Unterminated production member: $signature"
}
$members = @{
    '/*PENDING_REQUEST*/' = 'private sealed class PendingEnvironmentRequest'
    '/*HOST_QUEUE*/' = 'private sealed class HostEnvironmentQueue'
    '/*QUEUE_FOR*/' = 'private HostEnvironmentQueue HostEnvironmentQueueFor('
    '/*HOST_TICK*/' = 'private void TickHostEnvironmentRequests('
}
foreach ($marker in $members.Keys) { $fixture = $fixture.Replace($marker, (Read-Member $environmentSource $members[$marker])) }
$fixture = $fixture.Replace('/*CONVERSATION_OFFERING*/', (Read-Member $conversationSource 'private static bool CrestConversationOfferingCurrent('))
$sources['CrestOfferingTests.cs'] = $fixture
$cases = @(@{name='baseline'; file=''; from=''; to=''; expected=''})
if ($Mutations) {
    $cases += @(
        @{name='NoQueueDeadline'; file='EtgMultiplayerCrestOffering.cs'; from='transaction.cancelled || Time.unscaledTime >= transaction.expiresAt || frame.floor'; to='transaction.cancelled || frame.floor'; expected='expired queued request never begins collection'},
        @{name='NoCollectionDeadline'; file='EtgMultiplayerCrestOffering.cs'; from='if (Time.unscaledTime >= transaction.expiresAt || transaction.frame.floor'; to='if (transaction.frame.floor'; expected='collection deadline does not renew'},
        @{name='NoDialogDrain'; file='EtgMultiplayerCrestOffering.cs'; from='TickHostEnvironmentRequests(true);'; to=''; expected='host dialog does not block crest queue'},
        @{name='NoQualification'; file='EtgMultiplayerCrestOffering.cs'; from='if (transaction.frame.offerings[transaction.frame.requester] != transaction.frame.token)'; to='if (false)'; expected='replacement cannot qualify original confirmation'},
        @{name='NoCommitJournal'; file='EtgMultiplayerCrestOffering.cs'; from='if (!PersistNpcContributionState()) { transaction.committed = false; return; }'; to=''; expected='failed host journal cannot authorize open'},
        @{name='NoExactReference'; file='EtgMultiplayerCrestOffering.cs'; from='&& crestOfferingItems.TryGetValue(token, out item) && item != null && player.passiveItems.Contains(item)'; to='&& (item = player.passiveItems.Find(value => value is CathedralCrestItem)) != null'; expected='concurrent rejection never recaptures replacement'},
        @{name='NoNonrequester'; file='EtgMultiplayerCrestOffering.cs'; from='if (owner != participantId) SendCrestOffering(transaction, owner, CrestOfferingCommand.Commit);'; to='if (owner == transaction.frame.requester) SendCrestOffering(transaction, owner, CrestOfferingCommand.Commit);'; expected='requester and nonrequester consume at commit'},
        @{name='NoRecoveryBinding'; file='EtgMultiplayerCrestRecovery.cs'; from='crestOfferingItems.Add(item.Key, player.passiveItems[item.Value]);'; to=''; expected='recovery binds old token to restored exact inventory'}
    )
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$results = foreach ($case in $cases) {
    $directory = Join-Path $out $case.name
    $null = New-Item -ItemType Directory -Path $directory
    $paths = foreach ($name in $sources.Keys) {
        $text = $sources[$name]
        if ($case.file -eq $name) {
            if (!$text.Contains($case.from)) { throw "Missing mutation anchor: $($case.name)" }
            $text = $text.Replace($case.from, $case.to)
        }
        $path = Join-Path $directory $name
        [IO.File]::WriteAllText($path, $text)
        $path
    }
    $executable = Join-Path $directory 'test.exe'
    $compile = & $compiler /nologo /utf8output /langversion:5 "/out:$executable" $paths 2>&1
    $compile | Set-Content -LiteralPath (Join-Path $directory 'compile.log') -Encoding utf8
    if ($LASTEXITCODE -ne 0) { $compile | Write-Output; throw "Compile failed: $($case.name)" }
    $lines = & $executable 2>&1
    $exit = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $directory 'result.log') -Encoding utf8
    $passed = if ($case.expected) { $exit -ne 0 -and ($lines -join "`n").Contains('FAIL: ' + $case.expected) } else { $exit -eq 0 }
    if (!$passed) { $lines | Write-Output; throw "Crest offering check failed: $($case.name)" }
    [ordered]@{name=$case.name; passed=$passed; exitCode=$exit; expected=$case.expected}
}
[ordered]@{nativeUnityExecution=$false; results=@($results)} | ConvertTo-Json -Depth 5 |
    Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "PASS crest-offering evidence=$out"
