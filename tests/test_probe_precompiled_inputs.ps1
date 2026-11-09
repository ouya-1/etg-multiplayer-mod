param([Parameter(Mandatory=$true)][string]$BundleDirectory, [Parameter(Mandatory=$true)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Test output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Test output already exists' }
$null = New-Item -ItemType Directory -Path $output
$runner = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$tokens = $null; $parseErrors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($runner, [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count) { throw ($parseErrors | Out-String) }
$branches = @($ast.FindAll({ param($node)
    $node -is [System.Management.Automation.Language.IfStatementAst] -and
    $node.Clauses[0].Item1.Extent.Text -eq '$PrecompiledProbeDirectory' -and
    $node.Extent.Text.Contains('Probe\RealPlayProbe.dll')
}, $true))
if ($branches.Count -ne 2) { throw 'Expected preflight and copy branches' }
$preflight = $branches | Where-Object { $null -eq $_.ElseClause }
$copyBranch = $branches | Where-Object { $null -ne $_.ElseClause }
$compileCommands = @($copyBranch.ElseClause.FindAll({ param($node)
    $node -is [System.Management.Automation.Language.CommandAst] -and $node.CommandElements[0].Extent.Text -like '*csc.exe*'
}, $true))
if ($compileCommands.Count -ne 4) { throw 'Legacy native compilation no longer has four csc calls' }
$copyCommands = @($copyBranch.Clauses[0].Item2.FindAll({ param($node)
    $node -is [System.Management.Automation.Language.CommandAst]
}, $true))
foreach ($command in $copyCommands) {
    if ($command.GetCommandName() -notin @('Join-Path', 'Copy-Item', 'Write-Output')) { throw ('Unexpected precompiled branch command: ' + $command.Extent.Text) }
}
if (@($copyCommands | Where-Object { $_.GetCommandName() -eq 'Copy-Item' }).Count -ne 4) { throw 'Expected four precompiled copies' }
$preflightCode = [scriptblock]::Create($preflight.Extent.Text)
$compileOnly = $false
$BossPresentationFixtureSource = ''
$ScreenshotCapture = 'unity'
$PassiveClient = $false
$PrecompiledProbeDirectory = [IO.Path]::GetFullPath($BundleDirectory)
. $preflightCode
$bundle = $PrecompiledProbeDirectory
$expectedFiles = @('RealPlayProbe.dll', 'ProbeFailureDump.exe', 'ProbeDesktopCapture.exe', 'ProbeEarlyIsolation.dll')
$run = Join-Path $output 'copied-inputs'
$null = New-Item -ItemType Directory -Path $run
$copyBody = $copyBranch.Clauses[0].Item2.Extent.Text
. ([scriptblock]::Create($copyBody.Substring(1, $copyBody.Length - 2)))
foreach ($name in $expectedFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $run $name) -PathType Leaf)) { throw ('Precompiled artifact was not copied: ' + $name) }
}
if ($fixture -ne (Join-Path $run 'RealPlayProbe.dll') -or $dumpTool -ne (Join-Path $run 'ProbeFailureDump.exe') -or
    $captureTool -ne (Join-Path $run 'ProbeDesktopCapture.exe') -or $isolationPatcher -ne (Join-Path $run 'ProbeEarlyIsolation.dll')) { throw 'Native consumer path does not use copied artifact' }

$negativeCases = @(
    @{ name = 'compile-only'; compileOnly = $true; fixture = ''; capture = 'unity'; directory = $bundle; expected = 'PRECOMPILED_PROBE_BASE_ONLY' },
    @{ name = 'named-fixture'; compileOnly = $false; fixture = 'named.cs'; capture = 'unity'; directory = $bundle; expected = 'PRECOMPILED_PROBE_BASE_ONLY' },
    @{ name = 'native-window-helper'; compileOnly = $false; fixture = ''; capture = 'window'; directory = $bundle; expected = 'PRECOMPILED_PROBE_BASE_ONLY' },
    @{ name = 'missing-artifacts'; compileOnly = $false; fixture = ''; capture = 'unity'; directory = $run; expected = 'PRECOMPILED_PROBE_INPUT_MISSING' }
)
foreach ($case in $negativeCases) {
    $CompileOnly = $case.compileOnly
    $BossPresentationFixtureSource = $case.fixture
    $ScreenshotCapture = $case.capture
    $PrecompiledProbeDirectory = $case.directory
    $failure = ''
    try { . $preflightCode } catch { $failure = $_.Exception.Message }
    if (-not $failure.Contains($case.expected)) { throw ('Expected input failure not observed: ' + $case.name + ': ' + $failure) }
}
$PrecompiledProbeDirectory = ''
. $preflightCode
$caseCount = 7
if (Test-Path -LiteralPath (Join-Path $bundle 'WindowLayout\ProbeWindowNative.dll') -PathType Leaf) {
    $PassiveClient = $true
    $CompileOnly = $false
    $BossPresentationFixtureSource = ''
    $ScreenshotCapture = 'desktop'
    $PrecompiledProbeDirectory = $bundle
    . $preflightCode
    $windowInputBranch = $preflight.Find({ param($node)
        $node -is [System.Management.Automation.Language.IfStatementAst] -and
        $node.Clauses[0].Item1.Extent.Text.Contains("'WindowLayout\ProbeWindowNative.dll'")
    }, $true)
    $PrecompiledProbeDirectory = $run
    $failure = ''
    try { . ([scriptblock]::Create($windowInputBranch.Extent.Text)) } catch { $failure = $_.Exception.Message }
    if (-not $failure.Contains('PRECOMPILED_PROBE_INPUT_MISSING: WindowLayout\ProbeWindowNative.dll')) { throw 'Passive window input refusal missing' }
    $caseCount += 2
}
$summary = [ordered]@{
    ok = $true; cases = $caseCount; copiedArtifacts = $expectedFiles
    compilerInvoked = $false; helperExecuted = $false; runnerExecuted = $false; gameLaunched = $false
    scope = 'Real runner AST preflight and precompiled-copy branch only; no runtime/save preparation or launch'
}
$summary | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
Write-Output ('PASS precompiled-input cases=' + $caseCount + '; no compiler, helper or game execution; result=' + (Join-Path $output 'result.json'))
