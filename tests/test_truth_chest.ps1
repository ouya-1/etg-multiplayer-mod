param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [string]$SourceRevision = '',
    [string]$OutputDirectory = '',
    [switch]$PositiveOnly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$core = Join-Path $game 'BepInEx/core'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else {
    Join-Path $tempRoot ('etgm-truth-chest-' + [guid]::NewGuid().ToString('N'))
}
if ([IO.Path]::GetDirectoryName($out) -ine $tempRoot -or
    [IO.Path]::GetFileName($out) -notlike 'etgm-truth-chest-*') { throw 'OUTPUT_MUST_BE_DEDICATED_TEMP_CHILD' }
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_EXISTS' }
function Assert-NoReparse([string]$Path) {
    for ($ancestor = [IO.Path]::GetFullPath($Path); $ancestor; $ancestor = [IO.Path]::GetDirectoryName($ancestor)) {
        if ((Test-Path -LiteralPath $ancestor) -and
            ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "REPARSE_ANCESTOR: $ancestor"
        }
    }
}
Assert-NoReparse $out
$revision = ''
if ($SourceRevision) {
    $revisionText = @(& git -C $project rev-parse --verify --end-of-options "$SourceRevision^{commit}" 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_NOT_FOUND: $SourceRevision" }
    $revision = ($revisionText -join '').Trim()
}
function Read-Product([string]$RelativePath) {
    if ($revision) {
        $text = @(& git -C $project show "${revision}:${RelativePath}")
        if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_FILE_MISSING: $RelativePath" }
        return $text -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $project $RelativePath)).Replace("`r`n", "`n")
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
$fixtureFiles = @('tests/TruthChestFixture.cs', 'tests/TruthChestTests.cs')
$nativeFiles = @('HutongGames.PlayMaker.Actions/OpenTruthChest.cs', 'Chest.cs')
$parserFiles = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')
$inputs = @($compiler) + @($dependencies | ForEach-Object { Join-Path $core $_ }) +
    @($fixtureFiles | ForEach-Object { Join-Path $project $_ }) +
    @($nativeFiles | ForEach-Object { Join-Path $decompiled $_ }) +
    @($parserFiles | ForEach-Object { Join-Path $PSHOME $_ })
foreach ($path in $inputs) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "INPUT_MISSING: $path" }
}
foreach ($parser in $parserFiles) { Add-Type -Path (Join-Path $PSHOME $parser) }
$scratch = [Collections.Generic.List[string]]::new()
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$report = [ordered]@{
    status = 'NOT_RUN'
    positiveOnly = $PositiveOnly.IsPresent
    sourceRevision = $(if ($revision) { $revision } else { 'WORKTREE' })
    sourceDirectory = $project
    fixtureDirectory = $PSScriptRoot
    gameDirectory = $game
    decompiledRoot = $decompiled
    outputDirectory = $out
    compiler = $compiler
    members = [Collections.Generic.List[object]]::new()
    cases = [Collections.Generic.List[object]]::new()
    mutations = [Collections.Generic.List[object]]::new()
    fixtureFiles = $fixtureFiles
    productFiles = @('src/EtgMultiplayerTruthChest.cs', 'src/EtgMultiplayerEnvironment.cs',
        'src/EtgMultiplayerChestRevival.cs', 'src/EtgMultiplayerChestCarrySource.cs',
        'src/EtgMultiplayerEnvironmentColumns.cs', 'src/EtgMultiplayerTransactionLedger.cs',
        'src/EtgMultiplayerIdentity.cs', 'src/EtgMultiplayerProtocol.cs', 'src/EtgMultiplayerMod.cs')
    nativeFiles = $nativeFiles
    dependencies = $dependencies
    cleanup = 'NOT_RUN'
    realHarmony = $true
    nativeAction = $true
    nativeCoopTransform = $true
    nativeUnity = $false
    nativeFsm = $false
    boundaries = @(
        'Whole TruthChest partial and transaction ledger; unmodified selected Environment/ChestRevival/ChestCarrySource members.'
        'Native OpenTruthChest class and Chest.HandleCoopChestTransform are extracted from explicit DecompiledRoot. Only namespace wrapping and NoInlining attribute are added.'
        'Periodic publication uses the exact final foreach statement from TickEnvironment; the complete environment tick does not execute.'
        'Real Harmony patches the extracted action and fixture Chest.OnBroken; original Chest.Open/OnBroken, loot, Unity objects, animation renderer, scene index, FSM scheduler, world envelope and transport are substitutes.'
        'Both answer labels use the same Doubt action based on audited asset bindings. No asset FSM, UI input ownership, native save or live multiplayer execution.'
        'Floor replay/queued request isolation executes. Full ClearEnvironmentState, floor checkpoint restore, client process restart and chest carry destruction are not executed.'
    )
}
function Extract-Members([string]$RelativePath, [string[]]$Names, [string]$ClassName = 'EtgMultiplayerPlugin') {
    $text = Read-Product $RelativePath
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq $ClassName
    })
    if ($classes.Count -ne 1) { throw "CLASS_NOT_UNIQUE: $RelativePath $ClassName" }
    $selected = [Collections.Generic.List[string]]::new()
    foreach ($name in $Names) {
        $matches = @($classes[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($matches.Count -ne 1) { throw "MEMBER_NOT_UNIQUE: $RelativePath $name" }
        $selected.Add($matches[0].ToString())
        $report.members.Add([pscustomobject]@{
            file = $RelativePath; member = $name; line = $tree.GetLineSpan($matches[0].Span).StartLinePosition.Line + 1
        })
    }
    return $selected -join "`n"
}
function Native-Node([string]$RelativePath, [string]$Name, [switch]$Class) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText((Join-Path $decompiled $RelativePath)))
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $(if ($Class) { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] } else {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]
        }) -and $_.Identifier.ValueText -ceq $Name
    })
    if ($nodes.Count -ne 1) { throw "NATIVE_NOT_UNIQUE: $RelativePath $Name" }
    return $nodes[0].ToString().Replace("`r`n", "`n")
}
function Write-Scratch([string]$Name, [string]$Text) {
    $path = Join-Path $out $Name
    if (-not $scratch.Contains($path)) { $scratch.Add($path) }
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Run-Case([string]$Name, [string]$Product, [string]$Truth, [string]$Native) {
    $productPath = Write-Scratch 'ProductMembers.cs' $Product
    $truthPath = Write-Scratch 'EtgMultiplayerTruthChest.cs' $Truth
    $nativePath = Write-Scratch 'Native.cs' $Native
    $exe = Join-Path $out "$Name.exe"
    $scratch.Add($exe)
    $case = [ordered]@{ name = $Name; compileExit = $null; exitCode = $null; checks = $null; failures = $null }
    $report.cases.Add($case)
    $sources = @($productPath, $truthPath, $nativePath) + @('TruthChestFixture.cs', 'TruthChestTests.cs',
        'EtgMultiplayerTransactionLedger.cs' | ForEach-Object { Join-Path $out $_ })
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/main:EtgMultiplayer.EtgMultiplayerPlugin', '/r:System.dll', '/r:System.Core.dll',
        ('/r:"{0}"' -f (Join-Path $out '0Harmony.dll')), ('/out:"{0}"' -f $exe)) +
        @($sources | ForEach-Object { '"{0}"' -f $_ })
    $compile = Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $out -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $out "$Name-compile.log") -RedirectStandardError (Join-Path $out "$Name-compile.err.log")
    $processes.Add($compile)
    $compile.WaitForExit()
    $case.compileExit = $compile.ExitCode
    if ($case.compileExit -ne 0) { throw "TRUTH_CHEST_COMPILE_FAILED: $Name $out" }
    $test = Start-Process -FilePath $exe -WorkingDirectory $out -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $out "$Name.log") -RedirectStandardError (Join-Path $out "$Name.err.log")
    $processes.Add($test)
    $test.WaitForExit()
    $case.exitCode = $test.ExitCode
    $log = [IO.File]::ReadAllText((Join-Path $out "$Name.log"))
    Write-Host $log
    $summary = [regex]::Match($log, '(?m)^TRUTH-CHEST checks=(\d+) failures=(\d+)\r?$')
    if (-not $summary.Success) { throw "TRUTH_CHEST_SUMMARY_MISSING: $Name" }
    $case.checks = [int]$summary.Groups[1].Value
    $case.failures = [int]$summary.Groups[2].Value
    return [pscustomobject]@{ result = $case; log = $log }
}
$failure = $null
Write-Output "TRUTH_CHEST_OUTPUT=$out"
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
try {
    foreach ($dependency in $dependencies) {
        $path = Join-Path $out $dependency
        $scratch.Add($path)
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $path
    }
    foreach ($relative in $fixtureFiles) {
        $null = Write-Scratch (Split-Path -Leaf $relative) ([IO.File]::ReadAllText((Join-Path $project $relative)))
    }
    $null = Write-Scratch 'EtgMultiplayerTransactionLedger.cs' (Read-Product 'src/EtgMultiplayerTransactionLedger.cs')
    $environmentPath = 'src/EtgMultiplayerEnvironment.cs'
    $environment = Extract-Members $environmentPath @(
        'MsgEnvironmentState', 'EnvironmentPacketSize', 'EnvironmentMinor', 'EnvironmentMajor', 'EnvironmentObject',
        'EnvironmentTableSpawn', 'EnvironmentChest', 'EnvironmentTrap', 'EnvironmentAlive', 'EnvironmentBroken',
        'EnvironmentSpawned', 'EnvironmentOpened', 'EnvironmentDamaged', 'EnvironmentTriggered',
        'EnvironmentFlipRequest', 'EnvironmentTrapRequest', 'EnvironmentFlipDirectionOffset',
        'EnvironmentColumn', 'EnvironmentColumnCracked', 'environmentColumnRegressions',
        'EnvironmentState', 'environmentStates', 'pendingEnvironmentStates',
        'ClientEnvironmentRequest', 'pendingEnvironmentRequests', 'environmentRequestCounter',
        'EnvironmentRequestRetryInterval', 'EnvironmentSendRatePerSecond', 'EnvironmentSendBurst',
        'environmentSendTokens', 'environmentSendTokenAt', 'pendingEnvironmentSends', 'PendingEnvironmentSendsCapacity',
        'environmentSendsPaced', 'EnvironmentRequestTotalTimeout', 'environmentRequestRetries',
        'environmentRequestExpired', 'environmentRequestAcks', 'environmentRequestUnknown',
        'EnvironmentIndexCapacity', 'FrozenEnvironmentId', 'environmentFrozenIdByInstance',
        'EnvironmentFrozenIdCapacity', 'environmentFrozenIdHits', 'environmentFrozenIdOverflows',
        'EnvironmentId', 'FrozenEnvironmentIdOf', 'FreezeEnvironmentId', 'ComputeEnvironmentId',
        'EnvironmentSourceState', 'EnvironmentReplaysPerFrame', 'PendingEnvironmentRequest', 'HostEnvironmentQueue',
        'pendingHostEnvironmentRequests', 'pendingHostEnvironmentCount', 'pendingHostEnvironmentCursor',
        'PendingHostRequestCapacity', 'PendingHostRequestPerConnection', 'HostEnvironmentRequestsPerFrame',
        'environmentRequestsDeferred', 'environmentRequestDuplicates', 'environmentAcksSent', 'environmentQueueRejects',
        'environmentTerminalAtAdmission', 'environmentRequestsStale', 'MsgEnvironmentAck',
        'EnvironmentAckApplied', 'EnvironmentAckTerminal', 'EnvironmentAckUnknown', 'EnvironmentAckBusy', 'EnvironmentLedgerRetryable',
        'environmentReplaysThisFrame', 'environmentReplaysDeferred', 'pendingEnvironmentReplays',
        'pendingEnvironmentReplayAt', 'pendingEnvironmentReplayEpoch', 'pendingEnvironmentReplayFloor',
        'pendingEnvironmentReplayDeferredAt', 'environmentReplaysStale', 'EnvironmentReplayRetrySeconds',
        'environmentReplaysPendingMax', 'pendingEnvironmentReplayAttempts', 'pendingEnvironmentReplayFirstAt',
        'EnvironmentReplayMaxAttempts', 'EnvironmentTerminalReplayRetrySeconds', 'EnvironmentReplayAttemptWindowSeconds',
        'environmentReplaysGaveUp', 'environmentReplaysGiveUpLogged', 'EnvironmentReplayGiveUpLogCap',
        'TickHostEnvironmentRequests', 'HandleEnvironmentRequest', 'HostEnvironmentQueueFor', 'SendEnvironmentAck',
        'BuildEnvironmentRequestPacket', 'IsTerminalEnvironmentRequest', 'DispatchEnvironmentRequest',
        'RefillEnvironmentSendTokens', 'RegisterEnvironmentRequest', 'TickEnvironmentSends', 'HandleEnvironmentAck',
        'ClearPendingEnvironmentRequestsForObject', 'EnvironmentRequestWait', 'EnvironmentRequestResend',
        'EnvironmentRequestExpire', 'ClassifyEnvironmentRequest', 'TickEnvironmentRequests',
        'PublishEnvironmentState', 'HandleEnvironmentState', 'TryReplayEnvironmentState', 'TryReplayChestOpen',
        'ChestOpenPostfix', 'OpenChestForClient', 'ChestKeyInteractPrefix', 'ChestKeyEscrow', 'chestKeyEscrows',
        'ChestRequestConnectionReady', 'SettleChestKey', 'HasChestKeyEscrow', 'CancelUnsentChestKeys', 'RefundChestKeyEscrows',
        'TryReplayMajorHitPoints', 'EnvironmentReplayAllowed', 'DeferEnvironmentReplay', 'EnvironmentReplayEpisodeExhausted',
        'EnvironmentReplayEpisodeClear', 'ClearPendingEnvironmentReplay', 'DrainEnvironmentReplays'
    )
    $revival = Extract-Members 'src/EtgMultiplayerChestRevival.cs' @(
        'NativeChestTransform', 'CoopChestTransform', 'coopChestTransforms', 'ChangeCoopChest', 'RunCoopChestTransform')
    $carry = Extract-Members 'src/EtgMultiplayerChestCarrySource.cs' @(
        'EnvironmentChestCarried', 'IsChestCarrySourceTerminal', 'FindChestCarrySource')
    $column = Extract-Members 'src/EtgMultiplayerEnvironmentColumns.cs' @('IsColumnTerminalStatus')
    $identity = Extract-Members 'src/EtgMultiplayerIdentity.cs' @('ProtocolRevision')
    $wire = Extract-Members 'src/EtgMultiplayerProtocol.cs' @('Revision') 'WireProtocol'
    $constants = Extract-Members 'src/EtgMultiplayerMod.cs' @('Magic', 'MaxPeers')
    $environmentTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product $environmentPath))
    $tick = @($environmentTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TickEnvironmentConvergence'
    })
    if ($tick.Count -ne 1) { throw 'TICK_NOT_UNIQUE' }
    $repeat = @($tick[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString().Contains('state.lastStatus == EnvironmentTruthChestUnsealed')
    })
    if ($repeat.Count -ne 1) { throw 'REPEAT_STATEMENT_NOT_UNIQUE' }
    $report.members.Add([pscustomobject]@{file=$environmentPath; member='TickEnvironmentConvergence terminal predicate only';
        line=$environmentTree.GetLineSpan($repeat[0].Span).StartLinePosition.Line + 1})
    $imports = 'using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using Dungeonator; using HarmonyLib; using UnityEngine;'
    $environment += "`n" + (Extract-Members $environmentPath @('ClientRecoveryEnvironmentHeld'))
    $clear = Extract-Members $environmentPath @('ClearEnvironmentState')
    $clearStatements = [regex]::Matches($clear, '(?m)^\s*(?:RefundChestKeyEscrows\(\)|pendingEnvironment(?:Requests|Sends)\.Clear\(\));')
    if ($clearStatements.Count -ne 3) { throw 'Missing chest-key world cleanup statements' }
    $environment += "`nprivate void FxResetChestRequests() { $($clearStatements.Value -join "`n") }"
    $product = $imports + "`nnamespace EtgMultiplayer { public static class WireProtocol { $wire } public partial class EtgMultiplayerPlugin {`n" +
        ($environment, $revival, $carry, $column, $identity, $constants -join "`n") +
        "`nprivate void FxRepeatEnvironmentStates() { foreach (EnvironmentState state in environmentStates.Values) { float interval = 5f; bool activeFuseRepublish = false; $($repeat[0].ToString()) } } } }"
    $truth = Read-Product 'src/EtgMultiplayerTruthChest.cs'
    $attribute = '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]'
    $action = Native-Node $nativeFiles[0] 'OpenTruthChest' -Class
    $action = $action.Replace('private void OpenChest()', "$attribute private void OpenChest()")
    $transform = Native-Node 'Chest.cs' 'HandleCoopChestTransform'
    $native = 'using System; using System.Collections; using System.Collections.Generic; using Dungeonator; using UnityEngine;' +
        "`nnamespace HutongGames.PlayMaker.Actions { $action }`npublic partial class Chest { $transform }"
    $baseline = Run-Case 'baseline' $product $truth $native
    $report.status = 'FAIL'
    if ($baseline.result.exitCode -eq 0 -and $baseline.result.failures -eq 0) {
        $mutations = @(
            @{name='early-exit'; unit='native'; before='if (openOnEarlyFinish.Value && !m_opened)';
                after='if (false && openOnEarlyFinish.Value && !m_opened)'; expected='early exit uses same operation'},
            @{name='no-break-terminal'; unit='truth'; before='plugin.PublishTruthChestState(__instance, EnvironmentBroken);';
                after='GC.KeepAlive(__instance);'; expected='native break hook mirrors terminal into Chest identity'},
            @{name='no-coop-restore'; unit='product'; before='RestoreTruthChestUnseal(chest);';
                after='GC.KeepAlive(chest);'; expected='native cached lock restore retains authoritative unseal'},
            @{name='clear-open-request'; unit='product'; before='status == EnvironmentTruthChestUnsealed ? status : (byte)0';
                after='(byte)0'; expected='unseal state preserves in-flight Open'},
            @{name='drop-late-entity'; unit='product'; before='(kind == EnvironmentChest && (status == EnvironmentChestCarried || (packet[27] & 4) != 0))';
                after='(kind == EnvironmentChest && status == EnvironmentChestCarried)'; expected='missing truth entity retains status 8 beyond hot retry budget'},
            @{name='no-repeat'; unit='product'; before='|| state.lastStatus == EnvironmentTruthChestUnsealed';
                after=''; expected='periodic snapshot retains unseal after lost state'},
            @{name='opened-with-lock'; unit='product'; before='ApplyTruthChestUnseal(chest);';
                after='GC.KeepAlive(chest);'; expected='Opened arriving first clears truth lock without native loot'},
            @{name='chest-native-unlock'; unit='product'; before="else payer.KeyBullets--;`n            return false;";
                after="else payer.KeyBullets--;`n            return true;"; expected='paid interaction cannot call native Unlock'},
            @{name='chest-clear-on-open'; unit='product'; before='&& !HasChestKeyEscrow(request.Key)';
                after=''; expected='Opened before ACK keeps sent escrow'},
            @{name='chest-no-refund'; unit='product'; before='if (status != EnvironmentAckApplied) escrow.Refund();';
                after='if (status != EnvironmentAckApplied) GC.KeepAlive(status);'; expected='Terminal restores exactly one normal key'},
            @{name='chest-oversubscribe'; unit='product'; before='plugin.pendingEnvironmentSends.Count >= PendingEnvironmentSendsCapacity';
                after='false'; expected='full queue cannot debit a key'}
        )
        if ($PositiveOnly) { $mutations = @() }
        foreach ($mutation in $mutations) {
            $units = @{product=$product; truth=$truth; native=$native}
            $text = $units[$mutation.unit]
            $count = ([regex]::Matches($text, [regex]::Escape($mutation.before))).Count
            if ($count -ne 1) { throw "MUTATION_NOT_UNIQUE: $($mutation.name) count=$count" }
            $units[$mutation.unit] = $text.Replace($mutation.before, $mutation.after)
            $case = Run-Case $mutation.name $units.product $units.truth $units.native
            $rejected = $case.result.exitCode -eq 1 -and $case.result.failures -gt 0 -and
                $case.log.Contains('FAIL: ' + $mutation.expected)
            $report.mutations.Add([pscustomobject]@{name=$mutation.name; rejected=$rejected; expected=$mutation.expected})
            if (-not $rejected) { throw "MUTATION_NOT_BEHAVIORALLY_REJECTED: $($mutation.name)" }
        }
        $report.status = 'PASS'
    }
} catch {
    $failure = $_
    $report.status = 'ERROR'
    $report.error = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) {
            if (-not $process.HasExited) { throw "OWNED_PROCESS_RUNNING: $($process.Id)" }
        }
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($out)) -ine $tempRoot) { throw 'OUTPUT_OUTSIDE_TEMP' }
        Assert-NoReparse $out
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $out) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Item -LiteralPath $path -Force).PSIsContainer) { throw 'SCRATCH_IS_DIRECTORY' }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'SCRATCH_OWNER_CHANGED' }
            }
        }
        foreach ($path in $scratch) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $report.cleanup = 'BLOCKED'
        $report.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    Write-Output "TRUTH_CHEST_RESULT=$out/result.json status=$($report.status) cleanup=$($report.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($report.status -ne 'PASS') { exit 1 }
