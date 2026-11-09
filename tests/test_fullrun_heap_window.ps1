param([Parameter(Mandatory=$true)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $output.StartsWith([IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists' }
$null = New-Item -ItemType Directory -Path $output
$tokens = $null; $parseErrors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'run_real_play_probe.ps1'), [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count) { throw ($parseErrors | Out-String) }
$admission = $ast.EndBlock.Statements | Where-Object {
    $_ -is [Management.Automation.Language.IfStatementAst] -and $_.Extent.Text.Contains("throw 'FULLRUN_HEAP_FRAMES_REQUIRES_FULLRUN_SNAPSHOT'")
}
$launch = $ast.Find({param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and $node.Extent.Text.Contains("'-etgm-fullrun-heap-frames'")
}, $true)
if (-not $admission -or -not $launch) { throw 'Actual FullRun heap admission/launch missing' }
$code = [scriptblock]::Create($ast.ParamBlock.Extent.Text + "`n" + $admission.Extent.Text + "`n" + '$argsList = @()' + "`n" + $launch.Extent.Text + "`n" + '$argsList -join '',''')
$previousSnapshot = $env:ETGM_NATIVE_HEAP_SNAPSHOT
$cases = 0
try {
    $env:ETGM_NATIVE_HEAP_SNAPSHOT = '1'
    foreach ($parameters in @(@{}, @{FullRun=$true}, @{FullRun=$true;FullRunHeapFrames=3120}, @{FullRun=$true;FullRunHeapFrames=12120})) {
        $actual = & $code @parameters
        $expected = if ($parameters.ContainsKey('FullRunHeapFrames')) { '-etgm-fullrun-heap-frames,' + $parameters.FullRunHeapFrames } else { '' }
        if ($actual -cne $expected) { throw 'Default or explicit FullRun heap argv mismatch' }
        $cases++
    }
    foreach ($parameters in @(@{FullRunHeapFrames=12120}, @{FullRun=$true;FullRunHeapFrames=3119}, @{FullRun=$true;FullRunHeapFrames=30120})) {
        $failure = ''
        try { $null = & $code @parameters } catch { $failure = $_.Exception.Message }
        if (-not $failure) { throw 'Invalid FullRun heap request admitted' }
        $cases++
    }
    $env:ETGM_NATIVE_HEAP_SNAPSHOT = $null
    $failure = ''
    try { $null = & $code -FullRun -FullRunHeapFrames 12120 } catch { $failure = $_.Exception.Message }
    if ($failure -ne 'FULLRUN_HEAP_FRAMES_REQUIRES_FULLRUN_SNAPSHOT') { throw 'Inactive snapshot window admitted' }
    $cases++
} finally { $env:ETGM_NATIVE_HEAP_SNAPSHOT = $previousSnapshot }
[ordered]@{ok=$true;executedBranchCases=$cases;gameLaunched=$false;scope='Actual runner AST parameter/admission/argv; no performance or native acceptance'} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
Write-Output ('PASS FullRun heap window cases=' + $cases)
