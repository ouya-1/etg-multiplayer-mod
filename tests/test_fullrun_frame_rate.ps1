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
    $_ -is [Management.Automation.Language.IfStatementAst] -and $_.Extent.Text.Contains("throw 'FULLRUN_FRAME_RATE_REQUIRES_FULLRUN'")
}
$launch = $ast.Find({param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and $node.Extent.Text.Contains("'-etgm-fullrun-fps'")
}, $true)
if (-not $admission -or -not $launch) { throw 'Actual frame-rate admission/launch missing' }
$code = [scriptblock]::Create($ast.ParamBlock.Extent.Text + "`n" + $admission.Extent.Text + "`n" + '$argsList = @()' + "`n" + $launch.Extent.Text + "`n" + '$argsList -join '',''')
$cases = 0
foreach ($parameters in @(@{}, @{FullRun=$true}, @{FullRun=$true;FullRunFrameRate=60}, @{FullRun=$true;FullRunFrameRate=120})) {
    $actual = & $code @parameters
    $expected = if ($parameters.ContainsKey('FullRunFrameRate')) { '-etgm-fullrun-fps,' + $parameters.FullRunFrameRate } else { '' }
    if ($actual -cne $expected) { throw 'Default or explicit frame-rate argv mismatch' }
    $cases++
}
foreach ($parameters in @(@{FullRunFrameRate=60}, @{FullRun=$true;FullRunFrameRate=29}, @{FullRun=$true;FullRunFrameRate=241})) {
    $failure = ''
    try { $null = & $code @parameters } catch { $failure = $_.Exception.Message }
    if (-not $failure) { throw 'Invalid frame-rate request admitted' }
    $cases++
}
$source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayProbe.cs'))
$checks = [ordered]@{
    'optional argument parsed once' = ([regex]::Matches($source, 'Arg\("-etgm-fullrun-fps"\)').Count -eq 1)
    'cap enforced before frame sample' = ($source.IndexOf('fullRunFrameRateFrames++;') -lt $source.IndexOf('double frameMs = RecordFrameTiming(tick, gc0);'))
    'light recording unchanged' = ($source.IndexOf('LatePassiveClient();') -lt $source.IndexOf('if (fullRunFrameRate != 0)'))
    'target and vsync enforced together' = ($source.Contains('if (Application.targetFrameRate != fullRunFrameRate || QualitySettings.vSyncCount != 0)') -and $source.Contains('Application.targetFrameRate = fullRunFrameRate;'))
    'real correction count observable' = ($source.Contains('fullRunFrameRateCorrections++;') -and $source.Contains('frameRateEnforcedFrames') -and $source.Contains('frameRateCorrections'))
    'requested cap in runtime result' = ($ast.Extent.Text.Contains("fullRunFrameRate=`$(if (`$PSBoundParameters.ContainsKey('FullRunFrameRate'))"))
}
foreach ($name in $checks.Keys) { if (-not $checks[$name]) { throw ('Frame-rate static check failed: ' + $name) } }
[ordered]@{ok=$true;executedBranchCases=$cases;staticChecks=$checks.Count;gameLaunched=$false;scope='Runner AST admission/argv and C# source only; actual frame cadence must be measured'} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
Write-Output ('PASS FullRun frame-rate cases=' + $cases + ' static=' + $checks.Count)
