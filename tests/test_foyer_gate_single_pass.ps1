param(
    [Parameter(Mandatory = $true)][string]$Root,
    [Parameter(Mandatory = $true)][string]$Out
)
$ErrorActionPreference = 'Stop'
$baseline = '7d2dfac6e81894ac3400d33a3e460fc272aaf3a9'
$owner = $null
$outputCreated = $false
$generated = [Collections.Generic.List[string]]::new()
$retired = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    issue = 796; baseline = $baseline; sourceRoot = $Root; output = $Out
    status = 'blocked'; error = $null; compileCommand = $null; compileExitCode = $null
    testCommand = $null; testExitCode = $null; compileLog = $null; testLog = $null
    checks = @(); cases = @(); summary = $null; failures = @(); expectedCases = 102; expectedChecks = 918
    extractedMembers = @('EvaluateFoyerGate', 'EvaluateFoyerGateBaseline', 'IsMainFoyerDoor',
        'FoyerAssemblyPoint', 'ExitGateSatisfied', 'IsFinite', 'ExitGateRadius', 'MaxPeers')
    baselineExitRead = $false; suiteStatus = $null; retiredGeneratedFiles = $retired
    cleanup = [ordered]@{ status = 'not-created'; error = $null }
    nativeExecuted = $false; windowUsed = $false
    limits = @('Current and fixed-baseline EvaluateFoyerGate bodies execute in one CLR assembly.',
        'Shared helpers and constants come from current sources; IsFinite is declared in Combat, not Exits.',
        'ObserveFoyerSlot supplies fixture points/connectivity and records calls; no real player observation occurs.',
        'Typed Vector2 arithmetic and door/rigidbody/transform stubs do not prove real Unity door arrival.',
        'No third control, mutation, game assemblies, allocation/FPS measurement or native deployment.')
}
function Assert-OutputOwnership {
    for ($ancestor = $output; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if (Test-Path -LiteralPath $ancestor) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "OUTPUT_ANCESTOR_REPARSE: $ancestor"
            }
        }
    }
    if ($null -ne $owner -and (Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
}
try {
    $pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
    if ($PSVersionTable.PSVersion.Major -lt 7 -or [Environment]::ProcessPath -ine $pwsh) { throw 'VERIFIED_POWERSHELL_7_REQUIRED' }
    if (-not [IO.Path]::IsPathFullyQualified($Root) -or -not [IO.Path]::IsPathFullyQualified($Out)) { throw 'ROOT_AND_OUT_MUST_BE_ABSOLUTE' }
    $rootPath = (Resolve-Path -LiteralPath $Root).Path.TrimEnd('\', '/')
    $build = Join-Path $rootPath 'build'
    $output = [IO.Path]::GetFullPath($Out).TrimEnd('\', '/')
    if ([IO.Path]::GetDirectoryName($output) -ine $build) { throw 'OUT_MUST_BE_NEW_BUILD_DIRECT_CHILD' }
    if (Test-Path -LiteralPath $output) { throw 'OUT_ALREADY_EXISTS' }
    Assert-OutputOwnership
    $null = New-Item -ItemType Directory -Path $build -Force
    $null = New-Item -ItemType Directory -Path $output
    $outputCreated = $true
    $owner = (Get-Acl -LiteralPath $output).Owner
    $result.sourceRoot = $rootPath; $result.output = $output
    $result.compileLog = Join-Path $output 'compile.log'
    $result.testLog = Join-Path $output 'test.log'
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    function Member([string]$source, [string]$kind, [string]$name) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
        if (@($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -ceq 'Error' }).Count) { throw "SOURCE_SYNTAX_ERROR: $name" }
        $found = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.GetType().Name -ceq $kind -and $_.Identifier.ValueText -ceq $name
        })
        if ($found.Count -ne 1) { throw "MEMBER_NOT_UNIQUE: $name" }
        return $found[0]
    }
    $gate = [IO.File]::ReadAllText((Join-Path $rootPath 'src/EtgMultiplayerFoyerGate.cs'))
    $exits = [IO.File]::ReadAllText((Join-Path $rootPath 'src/EtgMultiplayerExits.cs'))
    $combat = [IO.File]::ReadAllText((Join-Path $rootPath 'src/EtgMultiplayerCombat.cs'))
    $mod = [IO.File]::ReadAllText((Join-Path $rootPath 'src/EtgMultiplayerMod.cs'))
    $baselineLines = @(git -C $rootPath show ($baseline + ':src/EtgMultiplayerFoyerGate.cs') 2>&1)
    if ($LASTEXITCODE -ne 0) { throw 'FIXED_BASELINE_GATE_READ_FAILED' }
    $baselineGate = $baselineLines -join "`n"
    $baselineLines = @(git -C $rootPath show ($baseline + ':src/EtgMultiplayerExits.cs') 2>&1)
    if ($LASTEXITCODE -ne 0) { throw 'FIXED_BASELINE_EXITS_READ_FAILED' }
    $baselineExits = $baselineLines -join "`n"
    $null = Member $baselineExits 'MethodDeclarationSyntax' 'ExitGateSatisfied'
    $null = Member $baselineExits 'VariableDeclaratorSyntax' 'ExitGateRadius'
    $result.baselineExitRead = $true
    $candidateNode = Member $gate 'MethodDeclarationSyntax' 'EvaluateFoyerGate'
    $baselineNode = Member $baselineGate 'MethodDeclarationSyntax' 'EvaluateFoyerGate'
    $candidateMethod = $gate.Substring($candidateNode.Span.Start, $candidateNode.Span.Length)
    $baselineMethod = $baselineGate.Substring($baselineNode.Span.Start, $baselineNode.Span.Length)
    # Rename only the AST identifier; preserve every character of the baseline body.
    $identifierOffset = $baselineNode.Identifier.Span.Start - $baselineNode.Span.Start
    $baselineMethod = $baselineMethod.Remove($identifierOffset, $baselineNode.Identifier.Span.Length).Insert($identifierOffset, 'EvaluateFoyerGateBaseline')
    $members = @($candidateMethod, $baselineMethod)
    foreach ($name in @('IsMainFoyerDoor', 'FoyerAssemblyPoint')) {
        $node = Member $gate 'MethodDeclarationSyntax' $name
        $members += $gate.Substring($node.Span.Start, $node.Span.Length)
    }
    $node = Member $exits 'MethodDeclarationSyntax' 'ExitGateSatisfied'
    $members += $exits.Substring($node.Span.Start, $node.Span.Length)
    $node = Member $combat 'MethodDeclarationSyntax' 'IsFinite'
    $members += $combat.Substring($node.Span.Start, $node.Span.Length)
    $node = (Member $exits 'VariableDeclaratorSyntax' 'ExitGateRadius').Parent.Parent
    $members += $exits.Substring($node.Span.Start, $node.Span.Length)
    $node = (Member $mod 'VariableDeclaratorSyntax' 'MaxPeers').Parent.Parent
    $members += $mod.Substring($node.Span.Start, $node.Span.Length)
    $fixture = [IO.File]::ReadAllText((Join-Path $rootPath 'tests/FoyerGateSinglePassTests.cs'))
    $prepared = $fixture + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + "`n} }`n"
    $sourcePath = Join-Path $output 'run.cs'; $exePath = Join-Path $output 'run.exe'
    $generated.Add($sourcePath); $generated.Add($exePath)
    [IO.File]::WriteAllText($sourcePath, $prepared, [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) { throw 'FRAMEWORK_CSC_MISSING' }
    $compileArgs = @('-nologo', '-noconfig', '-langversion:5', '-codepage:65001', '-target:exe',
        ('-reference:' + (Join-Path ([IO.Path]::GetDirectoryName($compiler)) 'System.dll')), ('-out:' + $exePath), $sourcePath)
    $result.compileCommand = @($compiler) + $compileArgs
    $compileLines = @(& $compiler @compileArgs 2>&1); $result.compileExitCode = $LASTEXITCODE
    [IO.File]::WriteAllText($result.compileLog, (($compileLines | ForEach-Object { $_.ToString() }) -join "`n"))
    if ($result.compileExitCode -ne 0) { $result.status = 'failed'; throw 'COMPILE_FAILED' }
    $result.testCommand = @($exePath)
    $testLines = @(& $exePath 2>&1); $result.testExitCode = $LASTEXITCODE
    [IO.File]::WriteAllText($result.testLog, (($testLines | ForEach-Object { $_.ToString() }) -join "`n"))
    $testLines | ForEach-Object { Write-Output $_.ToString() }
    $expectedCases = [Collections.Generic.List[string]]::new()
    for ($mask = 0; $mask -lt 16; $mask++) {
        foreach ($pattern in @('inside', 'boundary', 'outside', 'first-outside')) { $expectedCases.Add("mask.$mask.$pattern") }
    }
    for ($axis = 0; $axis -lt 2; $axis++) {
        for ($value = 0; $value -lt 3; $value++) {
            foreach ($pattern in @('center', 'first-connected', 'disconnected')) { $expectedCases.Add("nonfinite.$axis.$value.$pattern") }
        }
        for ($sign = 0; $sign -lt 2; $sign++) {
            foreach ($pattern in @('subtract-overflow', 'square-overflow', 'coincident')) { $expectedCases.Add("finite-max.$axis.$sign.$pattern") }
        }
    }
    for ($flag = 0; $flag -lt 4; $flag++) { $expectedCases.Add("non-main.flag.$flag") }
    foreach ($name in @('non-main.null', 'fallback.boundary-offset', 'fallback.outside', 'rigidbody.priority-offset')) { $expectedCases.Add($name) }
    $expectedNames = @($expectedCases | ForEach-Object {
        $name = $_
        foreach ($suffix in @('candidate.boolean', 'candidate.present', 'candidate.required', 'candidate.slots',
            'baseline.boolean', 'baseline.present', 'baseline.required', 'baseline.slots', 'equivalent')) { "$name.$suffix" }
    })
    $rows = @($testLines | ForEach-Object {
        if ($_.ToString() -cmatch '^CHECK\|([^|]+)\|(PASS|FAIL)$') { [pscustomobject]@{ name = $Matches[1]; status = $Matches[2] } }
    })
    $caseRows = @($testLines | ForEach-Object {
        if ($_.ToString() -cmatch '^CASE\|([^|]+)\|(PASS|FAIL)$') { [pscustomobject]@{ name = $Matches[1]; status = $Matches[2] } }
    })
    $summaries = @($testLines | ForEach-Object {
        if ($_.ToString() -cmatch '^SUMMARY\|(\d+)\|(\d+)\|(\d+)$') {
            [pscustomobject]@{ cases = [int]$Matches[1]; checks = [int]$Matches[2]; failures = [int]$Matches[3] }
        }
    })
    $result.checks = $rows; $result.cases = $caseRows
    $result.failures = @($rows | Where-Object { $_.status -ceq 'FAIL' } | ForEach-Object { $_.name })
    $complete = $rows.Count -eq 918 -and $caseRows.Count -eq 102 -and $summaries.Count -eq 1 -and
        @($rows.name | Sort-Object -Unique).Count -eq 918 -and @($caseRows.name | Sort-Object -Unique).Count -eq 102 -and
        @($expectedNames | Where-Object { $_ -cnotin $rows.name }).Count -eq 0 -and
        @($expectedCases | Where-Object { $_ -cnotin $caseRows.name }).Count -eq 0
    if ($summaries.Count -eq 1) {
        $result.summary = $summaries[0]
        $complete = $complete -and $result.summary.cases -eq 102 -and $result.summary.checks -eq 918 -and
            $result.summary.failures -eq $result.failures.Count
    }
    $result.status = 'failed'
    if (-not $complete) { throw 'TEST_OUTPUT_INCOMPLETE_OR_NAMES_MISMATCH' }
    if ($result.testExitCode -ne 0 -or $result.failures.Count -ne 0 -or @($caseRows | Where-Object { $_.status -ceq 'FAIL' }).Count) { throw 'TEST_FAILED' }
    $result.status = 'passed'
} catch {
    $result.error = $_.Exception.Message
    Write-Output ('FOYER_GATE_SINGLE_PASS error=' + $result.error)
} finally {
    $result.suiteStatus = $result.status
    $outputOwned = $false
    if ($outputCreated) {
        try {
            Assert-OutputOwnership
            $outputOwned = $true
            $temporary = [Collections.Generic.List[string]]::new()
            # Precheck every registered leaf before checking consumers or deleting any file.
            foreach ($path in $generated) {
                if ([IO.Path]::GetDirectoryName($path) -ine $output) { throw "GENERATED_FILE_OUTSIDE_OUTPUT: $path" }
                if (Test-Path -LiteralPath $path) {
                    $item = Get-Item -LiteralPath $path -Force
                    if (($item.Attributes -band ([IO.FileAttributes]::Directory -bor [IO.FileAttributes]::ReparsePoint)) -or
                        (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "GENERATED_LEAF_OWNER_OR_PATH_CHANGED: $path" }
                    $temporary.Add($path)
                }
            }
            $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
                $_.ProcessId -ne $PID -and
                (($_.ExecutablePath -and $_.ExecutablePath.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0) -or
                 ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
            })
            if ($consumers.Count) { throw 'OUTPUT_CONSUMER_ACTIVE' }
            foreach ($path in $temporary) {
                Remove-Item -LiteralPath $path -Force -Confirm:$false
                $retired.Add([IO.Path]::GetFileName($path))
            }
            $result.cleanup.status = 'completed'
        } catch {
            $result.cleanup.status = 'blocked'; $result.cleanup.error = $_.Exception.Message
            if ($result.status -eq 'passed') { $result.status = 'blocked' }
        }
    }
    $json = $result | ConvertTo-Json -Depth 8
    if ($outputOwned) { [IO.File]::WriteAllText((Join-Path $output 'result.json'), $json, [Text.UTF8Encoding]::new($false)) }
    else { Write-Output $json }
}
Write-Output ('FOYER_GATE_SINGLE_PASS ' + $result.status + ' output=' + $result.output)
if ($result.status -ne 'passed') { exit 1 }
exit 0
