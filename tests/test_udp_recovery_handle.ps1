param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [Parameter(Mandatory = $true)][string]$Out
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReflectionWorldProjection.ps1')
$PSNativeCommandUseErrorActionPreference = $false
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$root = (Resolve-Path -LiteralPath $SourceRoot).Path
$build = Join-Path $root 'build'
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'OUT_MUST_BE_ABSOLUTE' }
$output = [IO.Path]::GetFullPath($Out).TrimEnd('\', '/')
if ([IO.Path]::GetDirectoryName($output) -ine $build) { throw 'OUT_MUST_BE_A_NEW_BUILD_SUBDIRECTORY' }
if (Test-Path -LiteralPath $output) { throw 'OUT_ALREADY_EXISTS' }
$owner = $null
function Assert-OutputOwnership {
    for ($ancestor = $output; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if (Test-Path -LiteralPath $ancestor) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Output ancestor is a reparse point: $ancestor"
            }
        }
    }
    if ($null -ne $owner) {
        if (-not (Test-Path -LiteralPath $output -PathType Container)) { throw 'Output directory disappeared.' }
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
    }
}
Assert-OutputOwnership
$null = New-Item -ItemType Directory -Path $build -Force
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$generated = [Collections.Generic.List[string]]::new()
$retired = [Collections.Generic.List[string]]::new()
$runs = [Collections.Generic.List[object]]::new()
$baselineCommit = '2b576c36586156771869582424848db04b5ba0a7'
# Fixed before either variant executes. Every name is a meaningful outcome,
# and a compiler failure is never an accepted negative control.
$cycles = @('before32', 'at32', 'target.valid', 'target.changed', 'attempt.changed', 'cleanup', 'state',
    'nextReceive.new', 'source.accept', 'source.oldRejected', 'source.otherEndpointRejected')
$legacyCycle = @('target.changed', 'attempt.changed', 'nextReceive.new', 'source.accept', 'source.oldRejected')
$cases = @(
    @{ name = 'client-udp'; checks = @('initial.source') + @($cycles | ForEach-Object { 'cycle1.' + $_ }) +
        @($cycles | ForEach-Object { 'cycle2.' + $_ }) + @('physical.receives');
        legacy = @($legacyCycle | ForEach-Object { 'cycle1.' + $_ }) +
            @($legacyCycle | Where-Object { $_ -cne 'source.oldRejected' } | ForEach-Object { 'cycle2.' + $_ }) },
    @{ name = 'host-udp-hold'; checks = @('clientTarget.unchanged', 'old.removed', 'cleanup', 'seat.path',
        'close.newId', 'listener.retained', 'clientState.unchanged'); legacy = @() },
    @{ name = 'host-udp-drop'; checks = @('clientTarget.unchanged', 'old.removed', 'cleanup', 'seat.path',
        'close.newId', 'listener.retained', 'clientState.unchanged'); legacy = @() },
    @{ name = 'client-steam'; checks = @('close.original', 'target.unchanged', 'attempt.unchanged',
        'udp.notRebound', 'cleanup', 'lobby.failure', 'state', 'source.afterGate'); legacy = @() },
    @{ name = 'stale-queued-peer'; checks = @('replacement.retained', 'pending.drained', 'target.unchanged',
        'attempt.unchanged', 'cleanup.notCalled', 'replacement.notClosed', 'source.accept', 'state.unchanged'); legacy = @() }
)
$result = [ordered]@{
    issue = 806; sourceRoot = $root; output = $output; baselineCommit = $baselineCommit
    fixture = (Join-Path $root 'tests/UdpRecoveryHandleTests.cs')
    fullProductSources = @('src/EtgMultiplayerTransport.cs', 'src/EtgMultiplayerUdpTransport.cs')
    extractedMethods = @('ProcessTransportRecovery', 'SetManualPeer', 'NoteUntoleratedDrop', 'InnerTypeOf')
    extractedGate = 'Session.HandlePacket client if (!manualPeer.Equals(from)) complete AST Span'
    extractedDeclarations = @('UdpTransport udpTransport', 'ITransport activeTransport', 'activeTransportKind',
        'TransportKind', 'manualPeer', 'HasManualPeer', 'IsClient', 'admissionAttemptId', 'UntoleratedDropLimit', 'PeerTimeout')
    realClrLoopback = $true; completeDispatcher = $false; completeHandshake = $false
    assertionsPerVariant = ($cases | ForEach-Object { $_.checks.Count } | Measure-Object -Sum).Sum
    expectedLegacyFailures = @($cases | ForEach-Object { $case = $_; $case.legacy | ForEach-Object { $case.name + '.' + $_ } })
    baselineReads = [Collections.Generic.List[object]]::new()
    runs = $runs; status = 'blocked'; checkStatus = $null; error = $null
    cleanup = [ordered]@{ status = 'pending'; error = $null }; retiredGeneratedFiles = $retired
    nativeExecuted = $false; windowUsed = $false
    limits = @('Only full UDP/Transport plus the actual recovery, target setter, drop threshold and source gate execute.',
        'SourceGateSample runs the real rejection if and increments accepted only after it; it is not HandlePacket.',
        'Session cleanup, deferred cleanup, seat retention, logs and Steam/native transport are observable boundary stubs.',
        'No Unity session, complete PumpReceive, handshake, real Steam, product two-client network or native deployment is tested.',
        'Fixed-old takes actual methods, declarations and client gate from 2b576c36; transport full source is the current shared adapter.',
        'Full product compilation and legacy consumer regressions are separate checker work, not performed by this runner.')
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'FRAMEWORK_CSC_MISSING' }
    $fixture = [IO.File]::ReadAllText($result.fixture)
    $git = (Get-Command git -CommandType Application -TotalCount 1).Source
    $candidate = @{}
    $baseline = @{}
    foreach ($relative in @('src/EtgMultiplayerMod.cs', 'src/EtgMultiplayerSession.cs',
        'src/EtgMultiplayerLobbyRemoval.cs', 'src/EtgMultiplayerGoopWire.cs', 'src/EtgMultiplayerProtocol.cs',
        'src/EtgMultiplayerGoop.cs', 'src/EtgMultiplayerWorld.cs')) {
        $candidate[$relative] = [IO.File]::ReadAllText((Join-Path $root $relative))
        $gitArgs = @('-C', $root, 'show', ($baselineCommit + ':' + $relative))
        $lines = @(& $git @gitArgs 2>&1)
        $exitCode = $LASTEXITCODE
        $readLog = $null
        if ($exitCode -ne 0) {
            $readLog = Join-Path $output (([IO.Path]::GetFileNameWithoutExtension($relative)) + '.baseline-read.log')
            [IO.File]::WriteAllText($readLog, (($lines | ForEach-Object { $_.ToString() }) -join "`n"))
        }
        $result.baselineReads.Add([ordered]@{ source = $relative; command = @($git) + $gitArgs
            exitCode = $exitCode; log = $readLog })
        if ($exitCode -ne 0) { throw ('BASELINE_SOURCE_READ_FAILED_' + $relative) }
        $baseline[$relative] = $lines -join "`n"
    }
    function Parse([string]$source) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
        if (@($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -ceq 'Error' }).Count) {
            throw 'PRODUCT_AST_PARSE_FAILED'
        }
        return $tree.GetRoot()
    }
    function UniqueNode($nodes, [string]$label) {
        $found = @($nodes)
        if ($found.Count -ne 1) { throw ('PRODUCT_NODE_NOT_UNIQUE_' + $label) }
        return $found[0]
    }
    function SpanText([string]$source, $node) { return $source.Substring($node.SpanStart, $node.Span.Length) }
    function Method($ast, [string]$name) {
        return UniqueNode @($ast.DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq 'MethodDeclarationSyntax' -and $_.Identifier.ValueText -ceq $name
        }) $name
    }
    function Field($ast, [string]$name) {
        return UniqueNode @($ast.DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq 'FieldDeclarationSyntax' -and
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -eq 1
        }) $name
    }
    function Property($ast, [string]$name) {
        return UniqueNode @($ast.DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq 'PropertyDeclarationSyntax' -and $_.Identifier.ValueText -ceq $name
        }) $name
    }
    $variants = @(@{ name = 'candidate'; sources = $candidate }, @{ name = 'fixed-old'; sources = $baseline })
    foreach ($variant in $variants) {
        $modText = $variant.sources['src/EtgMultiplayerMod.cs']
        $sessionText = $variant.sources['src/EtgMultiplayerSession.cs']
        $removalText = $variant.sources['src/EtgMultiplayerLobbyRemoval.cs']
        $modAst = Parse $modText
        $sessionAst = Parse $sessionText
        $removalAst = Parse $removalText
        $pieces = [Collections.Generic.List[string]]::new()
        foreach ($name in @('ProcessTransportRecovery', 'SetManualPeer', 'NoteUntoleratedDrop')) {
            $pieces.Add((SpanText $modText (Method $modAst $name)))
        }
        foreach ($node in (Get-FixtureInnerTypeOverloads $modAst)) { $pieces.Add((SpanText $modText $node)) }
        foreach ($name in @('udpTransport', 'activeTransport', 'activeTransportKind', 'manualPeer',
            'HasManualPeer', 'UntoleratedDropLimit')) {
            $pieces.Add((SpanText $modText (Field $modAst $name)))
        }
        $kind = UniqueNode @($modAst.DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq 'EnumDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'TransportKind'
        }) 'TransportKind'
        $pieces.Add((SpanText $modText $kind))
        $pieces.Add((SpanText $modText (Property $modAst 'IsClient')))
        $pieces.Add((SpanText $sessionText (Field $sessionAst 'PeerTimeout')))
        $pieces.Add((SpanText $removalText (Field $removalAst 'admissionAttemptId')))
        $handler = Method $sessionAst 'HandlePacket'
        $client = UniqueNode @($handler.DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq 'IfStatementSyntax' -and $_.Condition.ToString() -ceq 'IsClient'
        }) 'HandlePacket.client'
        $gate = UniqueNode @($client.Statement.Statements | Where-Object {
            $_.GetType().Name -ceq 'IfStatementSyntax' -and $_.Condition.ToString() -ceq '!manualPeer.Equals(from)'
        }) 'HandlePacket.client.sourceGate'
        # Exact original AST Span; no rewriting the condition, body or return.
        $pieces.Add(('private void SourceGateSample(byte[] data, PeerHandle from) {' + "`n" +
            (SpanText $sessionText $gate) + "`nsourceAccepted++;`n}"))
        $goopText = $variant.sources['src/EtgMultiplayerGoopWire.cs']
        $protocolText = $variant.sources['src/EtgMultiplayerProtocol.cs']
        $goopAst = Parse $goopText
        $protocolAst = Parse $protocolText
        # Real wire constants only; no copied literal values in the fixture.
        $wire = 'namespace EtgMultiplayer { public static class GoopWire {' +
            (SpanText $goopText (Field $goopAst 'MsgGoopChunk')) + '} public static class WireProtocol {' +
            (SpanText $protocolText (Field $protocolAst 'MsgWorldEnvelope')) +
            (SpanText $protocolText (Field $protocolAst 'EnvelopeSize')) + '} }'
        $goopAliases = $variant.sources['src/EtgMultiplayerGoop.cs']
        $worldAliases = $variant.sources['src/EtgMultiplayerWorld.cs']
        $pieces.Add((SpanText $goopAliases (Field (Parse $goopAliases) 'MsgGoopChunk')))
        $worldAst = Parse $worldAliases
        $pieces.Add((SpanText $worldAliases (Field $worldAst 'MsgWorldEnvelope')))
        $pieces.Add((SpanText $worldAliases (Field $worldAst 'WorldEnvelopeSize')))
        $sourcePath = Join-Path $output ($variant.name + '.generated.cs')
        $exePath = Join-Path $output ($variant.name + '.exe')
        $generated.Add($sourcePath)
        $generated.Add($exePath)
        $prepared = $fixture + "`n" + $wire + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
            ($pieces -join "`n") + "`n} }`n"
        [IO.File]::WriteAllText($sourcePath, $prepared, [Text.UTF8Encoding]::new($false))
        $compileLog = Join-Path $output ($variant.name + '.compile.log')
        $compileArgs = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/target:exe',
            ('/reference:' + (Join-Path ([IO.Path]::GetDirectoryName($compiler)) 'System.dll')),
            ('/out:' + $exePath), $sourcePath) + @($result.fullProductSources | ForEach-Object { Join-Path $root $_ })
        $tests = [Collections.Generic.List[object]]::new()
        $receipt = [ordered]@{ variant = $variant.name; compileCommand = @($compiler) + $compileArgs
            compileExitCode = $null; compileLog = $compileLog; tests = $tests
            checks = 0; failures = 0; accepted = $false }
        $runs.Add($receipt)
        $compileLines = @(& $compiler @compileArgs 2>&1)
        $receipt.compileExitCode = $LASTEXITCODE
        [IO.File]::WriteAllText($compileLog, (($compileLines | ForEach-Object { $_.ToString() }) -join "`n"))
        if ($receipt.compileExitCode -ne 0) { throw ('COMPILE_FAILED_' + $variant.name) }
        foreach ($case in $cases) {
            $testLog = Join-Path $output ($variant.name + '.' + $case.name + '.test.log')
            $testLines = @(& $exePath $case.name 2>&1)
            $testExit = $LASTEXITCODE
            [IO.File]::WriteAllText($testLog, (($testLines | ForEach-Object { $_.ToString() }) -join "`n"))
            $rows = @($testLines | ForEach-Object {
                if ($_.ToString() -cmatch '^CHECK\|([^|]+)\|(PASS|FAIL)$') {
                    [pscustomobject]@{ name = $Matches[1]; status = $Matches[2] }
                }
            })
            $failed = @($rows | Where-Object { $_.status -ceq 'FAIL' } | ForEach-Object { $_.name })
            $wantedNames = @($case.checks | ForEach-Object { $case.name + '.' + $_ })
            [string[]]$expectedFailures = @()
            if ($variant.name -ceq 'fixed-old') { $expectedFailures = @($case.legacy | ForEach-Object { $case.name + '.' + $_ }) }
            $expectedExit = if ($expectedFailures.Count) { 1 } else { 0 }
            $summary = 'SUMMARY|' + $case.name + '|' + $case.checks.Count + '|' + $failed.Count + '|True'
            $executed = @($testLines | Where-Object { $_.ToString() -ceq $summary }).Count -eq 1
            $complete = $executed -and $rows.Count -eq $case.checks.Count -and
                ($rows.name -join "`n") -ceq ($wantedNames -join "`n")
            $accepted = $complete -and $testExit -eq $expectedExit -and
                ($failed -join "`n") -ceq ($expectedFailures -join "`n")
            $tests.Add([ordered]@{ scenario = $case.name; command = @($exePath, $case.name)
                executed = $executed; exitCode = $testExit; stdoutLog = $testLog
                checks = $rows.Count; failures = $failed; expectedFailures = $expectedFailures; accepted = $accepted })
            $receipt.checks += $rows.Count
            $receipt.failures += $failed.Count
            Write-Output ('UDP_RECOVERY_HANDLE ' + $variant.name + '.' + $case.name +
                ' checks=' + $rows.Count + ' failed=' + $failed.Count + ' exit=' + $testExit)
        }
        $receipt.accepted = $receipt.checks -eq $result.assertionsPerVariant -and
            @($tests | Where-Object { -not $_.accepted }).Count -eq 0
    }
    $result.status = if ($runs.Count -eq 2 -and @($runs | Where-Object { -not $_.accepted }).Count -eq 0) { 'passed' } else { 'failed' }
} catch {
    $result.error = $_.Exception.Message
    $result.status = if (@($runs | Where-Object { $null -ne $_.compileExitCode -and $_.compileExitCode -ne 0 }).Count) { 'failed' } else { 'blocked' }
} finally {
    $result.checkStatus = $result.status
    $outputOwned = $false
    try {
        # Existing LAN-runner ownership/reparse/all-paths/CIM cleanup pattern.
        # Only this run's derived source/exes retire; raw compilation/test logs stay.
        Assert-OutputOwnership
        $outputOwned = $true
        $temporary = [Collections.Generic.List[string]]::new()
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName($path) -ine $output) { throw "Generated file is outside output: $path" }
            if (Test-Path -LiteralPath $path) {
                $item = Get-Item -LiteralPath $path -Force
                if (($item.Attributes -band ([IO.FileAttributes]::Directory -bor [IO.FileAttributes]::ReparsePoint)) -or
                    (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Generated file owner/path changed: $path" }
                $temporary.Add($path)
            }
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'An output consumer is still active.' }
        foreach ($path in $temporary) {
            Remove-Item -LiteralPath $path -Force -Confirm:$false
            $retired.Add([IO.Path]::GetFileName($path))
        }
        $result.cleanup.status = 'completed'
    } catch {
        $result.cleanup.status = 'blocked'
        $result.cleanup.error = $_.Exception.Message
        $result.status = 'blocked'
    }
    $resultJson = $result | ConvertTo-Json -Depth 10
    if ($outputOwned) {
        [IO.File]::WriteAllText((Join-Path $output 'result.json'), $resultJson, [Text.UTF8Encoding]::new($false))
    } else { Write-Output $resultJson }
}
Write-Output ('UDP_RECOVERY_HANDLE ' + $result.status + ' output=' + $output)
if ($result.status -ne 'passed') { exit 1 }
