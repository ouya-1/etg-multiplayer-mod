param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$BaselineRevision = '',
    [ValidateSet('', 'omit-host-receive-branch', 'native-idle-restart', 'omit-break-drop', 'shared-report-ledger')][string]$Mutation = '',
    [switch]$ExpectRegression
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$OutputEncoding = [Console]::OutputEncoding
if ($BaselineRevision -and $Mutation) { throw 'Mutation requires current worktree source' }
$project = Split-Path -Parent $PSScriptRoot
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd([char[]]'\/')
if (-not [IO.Path]::IsPathRooted($OutputDirectory)) { throw 'Absolute output directory required' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd([char[]]'\/')
$outputGuid = [guid]::Empty
if (-not [IO.Path]::GetDirectoryName($output).Equals($temp, [StringComparison]::OrdinalIgnoreCase) -or
    -not [guid]::TryParse([IO.Path]::GetFileName($output), [ref]$outputGuid)) {
    throw 'Output must be a fresh GUID directory directly under TEMP'
}
if (Test-Path -LiteralPath $output) { throw 'Fresh output required; existing paths are never reused' }
$ancestor = $output
while ($ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and
        ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Reparse ancestor: $ancestor"
    }
    $ancestor = [IO.Path]::GetDirectoryName($ancestor)
}
$ownerSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$null = New-Item -ItemType Directory -Path $output
$ownedInputs = [Collections.Generic.List[string]]::new()
$executable = Join-Path $output 'CursePotPresentationTests.exe'
$compileExit = -1
$testExit = -1
$testOutput = @()
$compilerOutput = @()
$sourceStatus = [ordered]@{}
$sourceHead = ''
$runError = ''
$cleanupError = ''
$removedInputs = [Collections.Generic.List[string]]::new()

function Get-SourceMember([string]$Source, [string]$Name, [switch]$Declaration) {
    $escaped = [regex]::Escape($Name)
    $pattern = if ($Declaration) {
        '(?m)^        (?:private|public|internal|protected) [^=\r\n;]*\b' + $escaped +
            '\b(?=\s*(?:=|;))[^\r\n;]*(?:\r?\n[ ]{12,}[^\r\n;]*)*;'
    } else {
        '(?ms)^        (?:private|public|internal|protected) [^\r\n;{]*\b' + $escaped +
            '(?:\([^;{]*\)|(?=\s*\{))\s*\{.*?^        \}'
    }
    $matches = [regex]::Matches($Source, $pattern)
    if ($matches.Count -ne 1) { throw "Source member extraction mismatch: $Name ($($matches.Count))" }
    return $matches[0].Value
}

function Get-SourcePrefix([string]$Member, [string]$Before) {
    $matches = [regex]::Matches($Member, '(?m)^' + [regex]::Escape($Before))
    if ($matches.Count -ne 1) { throw "Source prefix boundary mismatch: $Before" }
    return $Member.Substring(0, $matches[0].Index)
}

function Write-OwnedInput([string]$Name, [string]$Text) {
    $path = Join-Path $output $Name
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    $ownedInputs.Add($path)
    return $path
}

try {
    $sourceHead = if ($BaselineRevision) {
        $revision = & git -C $project rev-parse --verify ($BaselineRevision + '^{commit}')
        if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve baseline commit' }
        [string]$revision
    } else {
        $revision = & git -C $project rev-parse HEAD
        if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve worktree HEAD' }
        [string]$revision
    }
    $sources = @{}
    foreach ($file in @('EtgMultiplayerCursePots.cs', 'EtgMultiplayerEnvironment.cs',
            'EtgMultiplayerMod.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
            'EtgMultiplayerTorchWire.cs', 'EtgMultiplayerDemonFaceWaterWire.cs', 'EtgMultiplayerChestCarrySource.cs',
            'EtgMultiplayerTransactionLedger.cs', 'EtgMultiplayerIdentity.cs',
            'EtgMultiplayerLifecycle.cs', 'EtgMultiplayerWorld.cs', 'EtgMultiplayerSession.cs')) {
        $relative = 'src/' + $file
        if ($BaselineRevision) {
            $entry = @(& git -C $project ls-tree --name-only $sourceHead -- $relative)
            if ($LASTEXITCODE -ne 0) { throw "Cannot inspect baseline tree: $file" }
            $exists = $entry.Count -eq 1 -and $entry[0] -eq $relative
            if ($exists) {
                $text = @(& git -C $project show ($sourceHead + ':' + $relative))
                if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline source: $file" }
                $sources[$file] = $text -join "`n"
            }
        } else {
            $path = Join-Path $project $relative
            $exists = Test-Path -LiteralPath $path -PathType Leaf
            if ($exists) { $sources[$file] = [IO.File]::ReadAllText($path) }
        }
        $sourceStatus[$relative] = if ($exists) { 'PRESENT' } else { 'ABSENT' }
        if (-not $exists -and $file -ne 'EtgMultiplayerCursePots.cs') {
            throw "Required product source absent: $file"
        }
    }
    if ($Mutation) {
        if (-not $sources.ContainsKey('EtgMultiplayerCursePots.cs')) { throw 'Mutation product is absent' }
        $target = 'EtgMultiplayerEnvironment.cs'
        $pattern = switch ($Mutation) {
            'omit-host-receive-branch' {
                '(?m)^            if \(packet\[25\] == EnvironmentCursePot\)\r?\n            \{\r?\n' +
                    '                HandleCursePotRequest\(packet, connection\);\r?\n' +
                    '                return;\r?\n            \}\r?\n'
            }
            'omit-break-drop' {
                '(?m)^            if \(plugin != null && plugin.sessionStarted && __instance != null && __instance.IsBroken\)\r?\n' +
                    '                plugin.DropCursePotState\(__instance\);\r?\n'
            }
            'native-idle-restart' {
                $target = 'EtgMultiplayerCursePots.cs'
                '(?m)^            return false;'
            }
            'shared-report-ledger' {
                $target = 'EtgMultiplayerCursePots.cs'
                '(?m)^            TransactionLedger ledger;\r?\n' +
                    '            if \(!cursePotReportLedgers.TryGetValue\(connection, out ledger\)\)\r?\n' +
                    '            \{\r?\n                ledger = new TransactionLedger\(\);\r?\n' +
                    '                cursePotReportLedgers\[connection\] = ledger;\r?\n            \}'
            }
        }
        $replacement = switch ($Mutation) {
            'native-idle-restart' { '            return true;' }
            'shared-report-ledger' { '            TransactionLedger ledger = connection.environmentLedger;' }
            default { '' }
        }
        if ([regex]::Matches($sources[$target], $pattern).Count -ne 1) {
            throw "Mutation must change exactly one real source target: $Mutation"
        }
        $sources[$target] = [regex]::Replace($sources[$target], $pattern, $replacement)
    }
    $environment = $sources['EtgMultiplayerEnvironment.cs']
    $mod = $sources['EtgMultiplayerMod.cs']
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using Dungeonator; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in @('EnvironmentState', 'ClientEnvironmentRequest', 'FrozenEnvironmentId',
            'PendingEnvironmentRequest', 'HostEnvironmentQueue')) {
        $pieces.Add((Get-SourceMember $environment $name))
    }
    foreach ($name in @('MsgEnvironmentState', 'EnvironmentPacketSize', 'EnvironmentMinor',
            'EnvironmentMajor', 'EnvironmentObject', 'EnvironmentTableSpawn', 'EnvironmentChest',
            'EnvironmentAlive', 'EnvironmentBroken', 'EnvironmentOpened', 'EnvironmentDamaged',
            'EnvironmentTrapRequest', 'EnvironmentFlipDirectionOffset', 'EnvironmentRequestRetryInterval',
            'EnvironmentSendRatePerSecond', 'EnvironmentSendBurst', 'PendingEnvironmentSendsCapacity',
            'MsgEnvironmentAck', 'EnvironmentAckApplied', 'EnvironmentAckTerminal', 'EnvironmentAckUnknown',
            'EnvironmentAckBusy', 'environmentStates', 'pendingEnvironmentRequests',
            'pendingEnvironmentSends', 'environmentRequestCounter', 'environmentSendTokens',
            'environmentSendTokenAt', 'environmentSendsPaced', 'environmentRequestAcks',
            'environmentRequestUnknown', 'environmentAcksSent', 'environmentIndex',
            'environmentIndexMissingUntil', 'environmentNoWorkMissingCache', 'environmentUnknownReplies',
            'environmentTerminalReplies', 'environmentResolveBusyReplies',
            'environmentFrozenIdByInstance', 'environmentFrozenIdHits', 'pendingHostEnvironmentRequests',
            'pendingHostEnvironmentCount', 'pendingHostEnvironmentCursor')) {
        $pieces.Add((Get-SourceMember $environment $name -Declaration))
    }
    foreach ($name in @('EnvironmentId', 'FrozenEnvironmentIdOf', 'ComputeEnvironmentId',
            'EnvironmentSceneReady', 'SendEnvironmentRequest', 'BuildEnvironmentRequestPacket',
            'DispatchEnvironmentRequest', 'IsTerminalEnvironmentRequest', 'RefillEnvironmentSendTokens',
            'RegisterEnvironmentRequest', 'TickEnvironmentSends', 'SendEnvironmentAck',
            'HandleEnvironmentAck', 'ClearPendingEnvironmentRequestsForObject',
            'EnvironmentRequestAnswersWithoutWork', 'ReplyEnvironmentTerminalState',
            'EnvironmentIndexedTerminal', 'PublishBreakable', 'PublishEnvironmentState',
            'MinorBreakPrefix', 'MinorBreakPostfix', 'DiscardHostEnvironmentQueue')) {
        $pieces.Add((Get-SourceMember $environment $name))
    }
    $pieces.Add((Get-SourceMember $sources['EtgMultiplayerChestCarrySource.cs'] 'EnvironmentChestCarried' -Declaration))
    $pieces.Add((Get-SourceMember $mod 'IsClient'))
    foreach ($name in @('PluginVersion', 'Magic', 'MaxPeers')) {
        $pieces.Add((Get-SourceMember $mod $name -Declaration))
    }
    $pieces.Add((Get-SourceMember $sources['EtgMultiplayerSession.cs'] 'PeerTimeout' -Declaration))
    $pieces.Add((Get-SourceMember $sources['EtgMultiplayerIdentity.cs'] 'ProtocolRevision' -Declaration))
    $pieces.Add((Get-SourceMember $sources['EtgMultiplayerLifecycle.cs'] 'CoopSlotConnected'))
    $install = Get-SourceMember $environment 'InstallEnvironmentHooks'
    $installPrefix = Get-SourcePrefix $install '            MethodInfo flipDirection'
    $minorStart = [regex]::Matches($install, '(?m)^            MethodInfo minorBreak =')
    $majorStart = [regex]::Matches($install, '(?m)^            MethodInfo majorBreak =')
    if ($minorStart.Count -ne 1 -or $majorStart.Count -ne 1 -or
        $majorStart[0].Index -le $minorStart[0].Index) { throw 'Minor break registration slice mismatch' }
    $pieces.Add($installPrefix + $install.Substring($minorStart[0].Index,
        $majorStart[0].Index - $minorStart[0].Index) + '        }')
    $hostRequest = Get-SourceMember $environment 'HandleEnvironmentRequest'
    $pieces.Add((Get-SourcePrefix $hostRequest '            bool fireplace =') + '        }')
    $clientState = Get-SourceMember $environment 'HandleEnvironmentState'
    $pieces.Add((Get-SourcePrefix $clientState '            if (packet[25] == CrestDoorWire.EnvironmentKind)') + '        }')
    $tick = Get-SourceMember $environment 'TickEnvironment'
    $pieces.Add((Get-SourcePrefix $tick '            TickPressureDoorTerminals(dt);') + '        }')
    $clear = Get-SourceMember $environment 'ClearEnvironmentState'
    $clearMatches = [regex]::Matches($clear,
        '(?m)^            (?:cursePotStates|cursePotReportLedgers|pendingEnvironmentRequests|pendingEnvironmentSends|' +
        'pendingHostEnvironmentRequests|environmentStates|environmentIndex|environmentIndexMissingUntil|' +
        'environmentFrozenIdByInstance)\.Clear\(\);|' +
        '^            (?:environmentRequestCounter|pendingHostEnvironmentCount|pendingHostEnvironmentCursor) = 0;|' +
        '^            foreach \(KeyValuePair<PeerHandle, Peer> kv in peers\)\r?\n' +
        '                if \(kv.Value != null && kv.Value.environmentLedger != null\) kv.Value.environmentLedger.Clear\(\);')
    $pieces.Add('        private void ClearEnvironmentState() {' + "`n" +
        (($clearMatches | ForEach-Object { $_.Value }) -join "`n") + "`n        }")
    $admit = Get-SourceMember $mod 'IsCompletePacket'
    $admitPrefix = Get-SourcePrefix $admit '            switch (data[4])'
    $admitCases = [Collections.Generic.List[string]]::new()
    foreach ($message in @('MsgEnvironmentState', 'MsgEnvironmentAck')) {
        $matches = [regex]::Matches($admit, '(?ms)^                case ' + $message + ':\s*return [^;]+;')
        if ($matches.Count -ne 1) { throw "Packet admission slice mismatch: $message" }
        $admitCases.Add($matches[0].Value)
    }
    $pieces.Add($admitPrefix.Replace('IsCompletePacket', 'ModelAdmitEnvironmentPacket') +
        '            switch (data[4]) {' + "`n" + ($admitCases -join "`n") +
        "`n                default: return false; }`n        }")
    $hostRoute = [regex]::Matches($sources['EtgMultiplayerWorld.cs'],
        '(?m)^            else if \(packet\[4\] == MsgEnvironmentState\) HandleEnvironmentRequest\(packet, connection\);')
    $clientRoute = [regex]::Matches($mod,
        '(?m)^            else if \(type == MsgEnvironmentState\) \{ if \(IsClient\) HandleEnvironmentState\(data\); \}')
    $ackRoute = [regex]::Matches($mod,
        '(?m)^            else if \(type == MsgEnvironmentAck\) \{ if \(IsClient\) HandleEnvironmentAck\(data\); \}')
    if ($hostRoute.Count -ne 1 -or $clientRoute.Count -ne 1 -or $ackRoute.Count -ne 1) {
        throw 'Bidirectional environment dispatch source slice mismatch'
    }
    $pieces.Add('        private void ModelHostDispatchSourceSlice(byte[] packet, Peer connection) {' + "`n" +
        $hostRoute[0].Value.Replace('else if', 'if') + "`n        }")
    $pieces.Add('        private void ModelClientDispatchSourceSlice(byte[] data) { byte type = data[4];' + "`n" +
        $clientRoute[0].Value.Replace('else if', 'if') + "`n" + $ackRoute[0].Value + "`n        }")
    $pieces.Add('} }')
    $integration = Write-OwnedInput 'EnvironmentIntegrationProduct.cs' ($pieces -join "`n")
    $compileInputs = [Collections.Generic.List[string]]::new()
    $compileInputs.Add($integration)
    if ($sources['EtgMultiplayerTorchWire.cs'].Contains('PacketSlice')) {
        $compileInputs.Add((Write-OwnedInput 'EtgMultiplayerPacketSlice.cs' ([IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerPacketSlice.cs')))))
    }
    foreach ($file in @('EtgMultiplayerCursePots.cs', 'EtgMultiplayerProtocol.cs',
            'EtgMultiplayerTorchWire.cs', 'EtgMultiplayerDemonFaceWaterWire.cs',
            'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerTransactionLedger.cs')) {
        if ($sources.ContainsKey($file)) { $compileInputs.Add((Write-OwnedInput $file $sources[$file])) }
    }
    $fixtureText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CursePotPresentationTests.cs'))
    $compileInputs.Add((Write-OwnedInput 'CursePotPresentationTests.cs' $fixtureText))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $compilerOutput = @(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 -main:EtgMultiplayer.EtgMultiplayerPlugin "-out:$executable" @compileInputs 2>&1)
    $compileExit = $LASTEXITCODE
    if ($compileExit -ne 0) { $compilerOutput | Write-Output; throw "Static CLR compilation failed: $compileExit" }
    $testOutput = @(& $executable 2>&1 | ForEach-Object { [string]$_ })
    $testExit = $LASTEXITCODE
    $testOutput | Write-Output
} catch {
    $runError = $_.Exception.Message
} finally {
    try {
        $ancestor = $output
        while ($ancestor) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Cleanup reparse ancestor: $ancestor"
            }
            $ancestor = [IO.Path]::GetDirectoryName($ancestor)
        }
        if ((Get-Acl -LiteralPath $output).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $ownerSid) {
            throw 'Cleanup output owner differs from this runner user'
        }
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and
                (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                 ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($live.Count -ne 0) { throw 'Cleanup blocked by a live consumer of the owned output' }
        $validatedInputs = [Collections.Generic.List[string]]::new()
        foreach ($path in @($ownedInputs.ToArray()) + @($executable)) {
            $resolved = [IO.Path]::GetFullPath($path)
            if (-not [IO.Path]::GetDirectoryName($resolved).Equals($output, [StringComparison]::OrdinalIgnoreCase)) {
                throw 'Cleanup escapes this runner output'
            }
            if (-not (Test-Path -LiteralPath $resolved)) { continue }
            $item = Get-Item -LiteralPath $resolved -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $resolved).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $ownerSid) {
                throw "Cleanup refuses a non-owned or reparse input: $resolved"
            }
            $validatedInputs.Add($resolved)
        }
        foreach ($resolved in $validatedInputs) {
            Remove-Item -LiteralPath $resolved -Force
            $removedInputs.Add([IO.Path]::GetFileName($resolved))
        }
    } catch {
        $cleanupError = $_.Exception.Message
    }
    $summary = [regex]::Match(($testOutput -join "`n"),
        'CURSE_POT_PRESENTATION_STATIC_CLR checks=(\d+) failures=(\d+) native=false')
    $failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
    $checks = if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 }
    $failures = if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null }
    $consistentResult = $summary.Success -and $checks -gt 0 -and $failures -eq $failedCases.Count -and
        $compileExit -eq 0 -and (($testExit -eq 0 -and $failures -eq 0) -or
            ($testExit -eq 1 -and $failures -gt 0))
    $outcome = if (-not $consistentResult) { 'UNVERIFIABLE' } elseif ($testExit -eq 0) { 'PASS' } else { 'REGRESSION' }
    [ordered]@{
        issue = 465
        sourceHead = $sourceHead
        sourceMode = $(if ($BaselineRevision) { 'COMMITTED_BASELINE_GIT_SHOW_ONLY' } else { 'CURRENT_WORKTREE_FILES' })
        sourceFiles = $sourceStatus
        sourceMethodAvailability = @($testOutput | Where-Object { $_ -like 'SOURCE_METHOD *' })
        scope = 'STATIC_CLR_FULL_CURSE_POT_PROTOCOL_RELIABLE_STREAM_LEDGER_WITH_REAL_ENVIRONMENT_MEMBERS_AND_DISPATCH_SLICES'
        sourceSlices = @('ENVIRONMENT_UPDATE_REGISTRATION_PREFIX_AND_BOTH_MINOR_BREAK_REGISTRATIONS',
            'HOST_REQUEST_PREFIX_BEFORE_FIREPLACE', 'CLIENT_STATE_PREFIX_BEFORE_CREST_DOOR',
            'ENVIRONMENT_TICK_PREFIX_BEFORE_PRESSURE_DOORS',
            'CONNECTION_DISCARD_HOST_QUEUE_AND_CURSE_REPORT_LEDGER',
            'FLOOR_CLEAR_CURSE_REPORT_LEDGER_COUNTER_AND_ENVIRONMENT_ID_STATE_STATEMENTS',
            'MOD_MAGIC_HEADER_ENVIRONMENT_AND_ACK_ADMISSION_CASES', 'WORLD_HOST_AND_MOD_CLIENT_ENVIRONMENT_DISPATCH')
        modeledBoundaries = @('UNITY_COMPONENTS_ROOM_AND_FLOOR_READINESS',
            'ANIMATOR_PLAYBACK_IDLE_CURSE_POT_IDLE_EXCITED_CURSE_POT_CURSE',
            'NATIVE_CURSE_POT_UPDATE_AND_DO_CURSE_TIMER_1_5_SECONDS_MODEL_ONLY',
            'HARMONY_PATCH_REGISTRATION_AND_INVOCATION', 'TRANSPORT_QUEUE_WITH_REAL_WIRE_ENVELOPES',
            'NATIVE_MINOR_BREAK_AND_UNRELATED_KICKABLE_TABLE_ID_HOOKS')
        native = $false
        window = 'NOT_USED'
        compileExit = $compileExit
        testExit = $testExit
        checks = $checks
        failures = $failures
        failedCases = $failedCases
        outcome = $outcome
        expectedRegression = [bool]$ExpectRegression
        mutation = $Mutation
        error = $runError
        compileDiagnostics = $(if ($compileExit -ne 0) { @($compilerOutput | ForEach-Object { [string]$_ }) } else { @() })
        cleanup = [ordered]@{ removedInputs = @($removedInputs.ToArray()); retained = @('result.json'); blocker = $cleanupError }
    } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
}
Write-Output ('CURSE_POT_PRESENTATION_RESULT ' + (Join-Path $output 'result.json'))
if ($runError) { throw $runError }
if ($cleanupError) { throw $cleanupError }
if (-not $consistentResult) { throw 'Missing or inconsistent static CLR result; not an accepted regression' }
if ($ExpectRegression) {
    if ($testExit -ne 1 -or $failures -le 0) { throw 'Expected source regression was not observed' }
} elseif ($testExit -ne 0) {
    throw 'Curse pot presentation static CLR regression failed'
}
