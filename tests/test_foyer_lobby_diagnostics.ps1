param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [Parameter(Mandatory = $true)][string]$BaselineSourceRoot,
    [Parameter(Mandatory = $true)][string]$Out,
    [string]$BaselineCommit = '625160ae209a3aa12af1b59f2e104ca290059bd5'
)
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$root = (Resolve-Path -LiteralPath $SourceRoot).Path
$baselineRoot = (Resolve-Path -LiteralPath $BaselineSourceRoot).Path
$build = Join-Path $root 'build'
$output = [IO.Path]::GetFullPath($Out).TrimEnd('\', '/')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'OUT_MUST_BE_ABSOLUTE' }
if ([IO.Path]::GetDirectoryName($output) -ine $build) { throw 'OUT_MUST_BE_A_UNIQUE_BUILD_SUBDIRECTORY' }
if (Test-Path -LiteralPath $output) { throw 'OUT_ALREADY_EXISTS' }
# Own only this new SourceRoot/build child; never touch local/ or product files.
$owner = $null
function Assert-OutputOwnership {
    for ($ancestor = $output; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if ($null -ne $owner -or (Test-Path -LiteralPath $ancestor)) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Output ancestor is a reparse point: $ancestor"
            }
        }
    }
    if ($null -ne $owner -and (Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
}
Assert-OutputOwnership
$null = New-Item -ItemType Directory -Path $build -Force
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$generated = [Collections.Generic.List[string]]::new()
$runs = [Collections.Generic.List[object]]::new()
$retired = [Collections.Generic.List[string]]::new()
$methodNames = @('TickFoyerGate', 'RequestLobbyStart', 'AcceptLobbyReady', 'AcceptFoyerReady', 'AcceptLobbyState', 'ResetFoyerLobby')
$geometryNames = @('IsMainFoyerDoor', 'FoyerAssemblyPoint', 'ObserveFoyerSlot', 'EvaluateFoyerGate')
$timerNames = @('foyerGateDiagnosticAt', 'lobbyStartDiagnosticAt', 'lobbyReadyEpochDiagnosticAt', 'foyerReadyEpochDiagnosticAt', 'lobbyStateEpochDiagnosticAt')
$result = [ordered]@{
    issue = 709; sourceRoot = $root; baselineSourceRoot = $baselineRoot; baselineCommit = $baselineCommit; output = $output
    fixture = (Join-Path $root 'tests/FoyerLobbyDiagnosticsTests.cs')
    status = 'blocked'; error = $null; runs = $runs; retiredGeneratedFiles = $retired
    suiteStatus = $null; cleanup = [ordered]@{ status = 'pending'; error = $null }
    extractedMembers = $methodNames + $geometryNames + @('ExitGateSatisfied', 'CountLobbyMembers', 'IsFinite', 'FoyerLobbyRules') + $timerNames
    expectedAssertions = 207; expectedBaselineFailures = 48; expectedNoLogFailures = 45
    nativeExecuted = $false; windowUsed = $false
    limits = @('Six entry/reset methods, five timer fields, geometry/observation helpers and LobbyRules come from real source.',
        'Unity/time/scanning and local/admission/character/work/roster/assembly inputs are boundary stubs.',
        'Transport, Steam joinability, Rush side effects, events and UI are stubs; this is not a game or reconnect test.',
        'Baseline reads the specified Git commit from BaselineSourceRoot, not its dirty working files, using the same candidate fixture.',
        'Missing baseline timer declarations are zero-initialized fixture fields only; no baseline method is replaced.',
        'No-log removes only six LogBoth expression statements from parsed candidate slices; product files and timers are unchanged.')
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'FRAMEWORK_CSC_MISSING' }
    $fixture = [IO.File]::ReadAllText($result.fixture)
    $expectedChecks = [Collections.Generic.List[string]]::new()
    $noLogFailures = [Collections.Generic.List[string]]::new()
    $baselineFailures = [Collections.Generic.List[string]]::new()
    $entries = @('gate', 'start.can', 'start.members', 'epoch.ready', 'epoch.foyer', 'epoch.state')
    $times = @('t0', 't02', 't099', 't1')
    foreach ($entry in $entries) {
        foreach ($time in $times) {
            $name = 'log.' + $entry + '.' + $time
            $expectedChecks.Add($name); $noLogFailures.Add($name)
            if ($name -cne 'log.start.can.t0') { $baselineFailures.Add($name) }
            $expectedChecks.Add('state.' + $entry + '.' + $time)
            if ($entry -ceq 'gate') {
                $name = 'log.gate.' + $time + '.reads'
                $expectedChecks.Add($name); $baselineFailures.Add($name); $noLogFailures.Add($name)
            }
        }
        $name = 'log.' + $entry + '.detail'
        $expectedChecks.Add($name); $noLogFailures.Add($name); $baselineFailures.Add($name)
    }
    foreach ($time in @('t02', 't1')) {
        $name = 'log.start.shared.' + $time
        $expectedChecks.Add($name); $noLogFailures.Add($name)
        if ($time -ceq 't1') { $baselineFailures.Add($name) }
    }
    foreach ($entry in @('ready', 'foyer', 'state')) {
        $name = 'log.epoch.independent.' + $entry
        $expectedChecks.Add($name); $baselineFailures.Add($name); $noLogFailures.Add($name)
    }
    $expectedChecks.Add('epoch.independent.state')
    foreach ($criterion in @('position', 'required', 'admissions', 'characters', 'foyer', 'work')) {
        $expectedChecks.Add('gate.' + $criterion + '.state'); $expectedChecks.Add('gate.' + $criterion + '.shortcircuit')
    }
    foreach ($i in 0..8) { $expectedChecks.Add("gate.early.$i.state"); $expectedChecks.Add("gate.early.$i.silent") }
    foreach ($name in @('gate.scan.main', 'gate.scan.02', 'gate.scan.05', 'gate.rush.wait', 'gate.rush.start', 'gate.rush.minimum')) { $expectedChecks.Add($name) }
    foreach ($suffix in @('prepare', 'revision', 'members', 'effects')) { $expectedChecks.Add('gate.success.' + $suffix) }
    foreach ($name in @('geometry.all', 'geometry.radius', 'geometry.outside')) { $expectedChecks.Add($name) }
    foreach ($i in 0..3) { $expectedChecks.Add("geometry.remote.$i") }
    foreach ($i in 0..2) { $expectedChecks.Add("geometry.local.$i") }
    foreach ($i in 0..4) { $expectedChecks.Add("geometry.door.$i") }
    $expectedChecks.Add('geometry.transform')
    foreach ($criterion in @('host', 'client', 'session', 'local', 'admissions', 'characters', 'foyer', 'work', 'assembly', 'stage', 'hostbit', 'highbits', 'minimum', 'ready')) {
        $expectedChecks.Add('start.' + $criterion + '.state')
    }
    $expectedChecks.Add('start.steam.refused')
    foreach ($suffix in @('prepare', 'revision', 'members', 'effects')) { $expectedChecks.Add('start.success.' + $suffix) }
    $expectedChecks.Add('start.wrap')
    foreach ($i in 0..12) { $expectedChecks.Add("ready.guard.$i") }
    foreach ($name in @('ready.success.mask', 'ready.success.effects', 'ready.duplicate', 'ready.cancel')) { $expectedChecks.Add($name) }
    foreach ($i in 0..9) { $expectedChecks.Add("foyer.guard.$i") }
    $expectedChecks.Add('foyer.success')
    foreach ($i in 0..3) { $expectedChecks.Add("state.guard.$i") }
    foreach ($name in @('state.retired', 'log.state.retired.detail', 'state.new.epoch', 'state.new.members', 'state.current.fields', 'state.current.holds', 'state.current.names', 'state.current.pending', 'state.current.ack', 'state.noack')) { $expectedChecks.Add($name) }
    $baselineFailures.Add('log.state.retired.detail'); $noLogFailures.Add('log.state.retired.detail')
    foreach ($entry in @('gate', 'start', 'ready', 'foyer', 'state')) {
        $name = 'log.reset.' + $entry + '.timers'
        $expectedChecks.Add($name); $baselineFailures.Add($name)
        foreach ($suffix in @('fields', 'collections', 'effects')) { $expectedChecks.Add('reset.' + $entry + '.' + $suffix) }
        $name = 'log.reset.' + $entry + '.first'
        $expectedChecks.Add($name); $noLogFailures.Add($name); $baselineFailures.Add($name)
    }
    function Member([string]$source, [string]$kind, [string]$name) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
        $found = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq $kind -and $_.Identifier.ValueText -ceq $name
        })
        if ($found.Count -ne 1) { throw ('PRODUCT_MEMBER_NOT_UNIQUE_' + $name) }
        return $found[0]
    }
    function Source([string]$variant, [string]$fileName) {
        $relative = 'src/' + $fileName
        if ($variant -ceq 'baseline') {
            $lines = @(git -C $baselineRoot show ($baselineCommit + ':' + $relative) 2>&1)
            if ($LASTEXITCODE -ne 0) { throw ('BASELINE_SOURCE_UNAVAILABLE_' + $relative) }
            return (($lines | ForEach-Object { $_.ToString() }) -join "`n")
        }
        return [IO.File]::ReadAllText((Resolve-EtgmSrc (Join-Path $root 'src') $fileName))
    }
    foreach ($variant in @('candidate', 'baseline', 'no-log')) {
        $gate = Source $variant 'EtgMultiplayerFoyerGate.cs'
        $lobby = Source $variant 'EtgMultiplayerFoyerLobby.cs'
        $exits = Source $variant 'EtgMultiplayerExits.cs'
        $rules = (Member (Source $variant 'EtgMultiplayerLobbyRules.cs') 'ClassDeclarationSyntax' 'FoyerLobbyRules').ToString()
        $members = [Collections.Generic.List[string]]::new()
        $removedLogs = 0
        foreach ($name in $methodNames + $geometryNames + @('ExitGateSatisfied', 'CountLobbyMembers', 'IsFinite')) {
            $source = if ($name -ceq 'TickFoyerGate' -or $name -cin $geometryNames) { $gate } elseif ($name -cin @('ExitGateSatisfied', 'IsFinite')) { $exits } else { $lobby }
            $node = Member $source 'MethodDeclarationSyntax' $name
            $text = $node.ToString()
            if ($variant -ceq 'no-log') {
                # Roslyn descendants include the nested diagnostic if blocks.
                # Replace only exact LogBoth expression-statement spans, back to front.
                $statements = @($node.DescendantNodes() | Where-Object {
                    $_.GetType().Name -ceq 'ExpressionStatementSyntax' -and
                    $_.Expression.GetType().Name -ceq 'InvocationExpressionSyntax' -and
                    $_.Expression.Expression.ToString() -ceq 'LogBoth'
                } | Sort-Object { $_.SpanStart } -Descending)
                foreach ($statement in $statements) {
                    $start = $statement.SpanStart - $node.SpanStart
                    $text = $text.Remove($start, $statement.Span.Length).Insert($start, ';')
                    $removedLogs++
                }
            }
            $members.Add($text)
        }
        if ($variant -ceq 'no-log' -and $removedLogs -ne 6) { throw 'NO_LOG_TARGET_COUNT_NOT_SIX' }
        $fieldNodes = @(
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($gate).GetRoot().DescendantNodes()
            [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($lobby).GetRoot().DescendantNodes()
        )
        $missingTimers = [Collections.Generic.List[string]]::new()
        foreach ($name in $timerNames) {
            $declarations = @($fieldNodes | Where-Object {
                $_.GetType().Name -ceq 'FieldDeclarationSyntax' -and
                @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -eq 1
            })
            if ($declarations.Count -eq 1) {
                # Keep actual field declarations (including the grouped four timers) once.
                if (-not $members.Contains($declarations[0].ToString())) { $members.Add($declarations[0].ToString()) }
            } elseif ($declarations.Count -eq 0 -and $variant -ceq 'baseline') {
                $members.Add('private float ' + $name + ';'); $missingTimers.Add($name)
            } else { throw ('PRODUCT_TIMER_NOT_UNIQUE_' + $name) }
        }
        # Use the real radius constant alongside real geometry, not copied gate logic.
        $radius = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($exits).GetRoot().DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq 'FieldDeclarationSyntax' -and
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq 'ExitGateRadius' }).Count -eq 1
        })
        if ($radius.Count -ne 1) { throw 'PRODUCT_RADIUS_NOT_UNIQUE' }
        $members.Add($radius[0].ToString())
        $prepared = $fixture + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
            ($members -join "`n") + "`n} `n" + $rules + "`n}`n"
        $sourcePath = Join-Path $output ($variant + '.generated.cs')
        $exePath = Join-Path $output ($variant + '.exe')
        $compileLog = Join-Path $output ($variant + '.compile.log')
        $testLog = Join-Path $output ($variant + '.test.log')
        $generated.Add($sourcePath); $generated.Add($exePath)
        [IO.File]::WriteAllText($sourcePath, $prepared, [Text.UTF8Encoding]::new($false))
        $compileArgs = @('/nologo', '/noconfig', '/target:exe',
            ('/reference:' + (Join-Path ([IO.Path]::GetDirectoryName($compiler)) 'System.dll')),
            ('/out:' + $exePath), $sourcePath)
        [string[]]$expectedFailures = if ($variant -ceq 'baseline') { $baselineFailures.ToArray() } elseif ($variant -ceq 'no-log') { $noLogFailures.ToArray() } else { @() }
        $run = [ordered]@{
            variant = $variant; sourceRoot = $(if ($variant -ceq 'baseline') { $baselineRoot } else { $root })
            sourceRevision = $(if ($variant -ceq 'baseline') { $baselineCommit } else { 'candidate working source' })
            productFiles = @(foreach ($fileName in 'EtgMultiplayerFoyerGate.cs', 'EtgMultiplayerFoyerLobby.cs', 'EtgMultiplayerExits.cs', 'EtgMultiplayerLobbyRules.cs') {
                if ($variant -ceq 'baseline') { 'src/' + $fileName }
                else { [IO.Path]::GetRelativePath($root, (Resolve-EtgmSrc (Join-Path $root 'src') $fileName)).Replace('\', '/') }
            })
            baselineMissingTimerFields = $missingTimers.ToArray(); removedLogStatements = $removedLogs
            compileCommand = @($compiler) + $compileArgs; compileExitCode = $null; testCommand = @($exePath); testExitCode = $null
            compileLog = $compileLog; testLog = $testLog; status = 'blocked'; accepted = $false
            checks = @(); failures = @(); expectedFailures = $expectedFailures; error = $null
        }
        $runs.Add($run)
        $compileLines = @(& $compiler @compileArgs 2>&1)
        $run.compileExitCode = $LASTEXITCODE
        [IO.File]::WriteAllText($compileLog, (($compileLines | ForEach-Object { $_.ToString() }) -join "`n"))
        if ($run.compileExitCode -ne 0) { $run.status = 'failed'; $run.error = 'COMPILE_FAILED'; continue }
        $testLines = @(& $exePath 2>&1)
        $run.testExitCode = $LASTEXITCODE
        [IO.File]::WriteAllText($testLog, (($testLines | ForEach-Object { $_.ToString() }) -join "`n"))
        $rows = @($testLines | ForEach-Object {
            if ($_.ToString() -cmatch '^CHECK\|([^|]+)\|(PASS|FAIL)$') { [pscustomobject]@{ name = $Matches[1]; status = $Matches[2] } }
        })
        $run.checks = $rows
        $run.failures = @($rows | Where-Object { $_.status -ceq 'FAIL' } | ForEach-Object { $_.name })
        $summary = @($testLines | Where-Object { $_.ToString() -cmatch '^SUMMARY\|207\|\d+$' })
        $namesMatch = ($rows.name -join "`n") -ceq ($expectedChecks -join "`n")
        $complete = $expectedChecks.Count -eq 207 -and $rows.Count -eq 207 -and $namesMatch -and $summary.Count -eq 1
        if ($complete) { $complete = $summary[0].ToString() -ceq ('SUMMARY|207|' + $run.failures.Count) }
        if (-not $complete) { $run.status = 'blocked'; $run.error = 'INCOMPLETE_OR_UNEXPECTED_ASSERTIONS'; continue }
        $failuresMatch = ($run.failures -join "`n") -ceq ($expectedFailures -join "`n")
        # Exact named diagnostic failures, compile=0 and test=1 are mandatory for controls.
        $expectedExit = if ($variant -ceq 'candidate') { 0 } else { 1 }
        $run.accepted = $run.testExitCode -eq $expectedExit -and $failuresMatch
        $run.status = if ($run.accepted) { 'passed' } else { 'failed' }
        Write-Output ('FOYER_DIAGNOSTICS ' + $variant + ' checks=' + $rows.Count +
            ' failed=' + $run.failures.Count + ' exit=' + $run.testExitCode + ' status=' + $run.status)
    }
    $result.status = if (@($runs | Where-Object { $_.status -ceq 'failed' }).Count) { 'failed' }
        elseif ($runs.Count -ne 3 -or @($runs | Where-Object { -not $_.accepted }).Count) { 'blocked' } else { 'passed' }
} catch {
    $result.error = $_.Exception.Message
    $result.status = if (@($runs | Where-Object { $_.status -ceq 'failed' }).Count) { 'failed' } else { 'blocked' }
} finally {
    $result.suiteStatus = $result.status
    $outputOwned = $false
    # Preflight all generated files, ancestors, ownership and live consumers before deleting any.
    try {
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
        $result.cleanup.status = 'blocked'; $result.cleanup.error = $_.Exception.Message
        if ($result.status -eq 'passed') { $result.status = 'blocked' }
        Write-Output ('FOYER_DIAGNOSTICS cleanup blocked: ' + $result.cleanup.error)
    }
    $resultJson = $result | ConvertTo-Json -Depth 8
    if ($outputOwned) {
        [IO.File]::WriteAllText((Join-Path $output 'result.json'), $resultJson, [Text.UTF8Encoding]::new($false))
    } else { Write-Output $resultJson }
}
Write-Output ('FOYER_DIAGNOSTICS ' + $result.status + ' output=' + $output)
if ($result.status -ne 'passed') { exit 1 }
