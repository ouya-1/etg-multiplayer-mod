#requires -Version 7.0
# g164 offline check of the entry-point wiring: the wave mode must survive binding,
# be refused where it is not admitted, and reach the argv the game actually receives.
# This launches nothing: it binds the real parameter blocks and reads the real argv literal.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$checks = 0
function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "FAIL: $Message" }
    $script:checks++
    Write-Output "PASS $Message"
}
$wrapper = Join-Path $PSScriptRoot 'test_projectile_case.ps1'
$runner = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
function Get-Ast([string]$Path) {
    $tokens = $null; $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile($Path, [ref]$tokens, [ref]$errors)
    if ($errors.Count) { throw "$Path has parse errors." }
    return $ast
}
$wrapperAst = Get-Ast $wrapper
$runnerAst = Get-Ast $runner

# --- wrapper parameter surface ---
$waveParam = @($wrapperAst.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'WaveMode' })
Assert-True ($waveParam.Count -eq 1) 'test_projectile_case.ps1 declares WaveMode exactly once'
Assert-True ($waveParam[0].DefaultValue.SafeGetValue() -ceq 'legacy') 'WaveMode defaults to legacy (compatible entry)'
$waveSet = @($waveParam[0].Attributes | Where-Object { $_.TypeName.Name -ceq 'ValidateSet' } |
    ForEach-Object { $_.PositionalArguments | ForEach-Object { $_.Value } })
Assert-True (($waveSet -join ',') -ceq 'legacy,script-overlap') 'WaveMode admits exactly legacy,script-overlap'

# --- runner parameter surface ---
$runnerParam = @($runnerAst.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'ProjectileWaveMode' })
Assert-True ($runnerParam.Count -eq 1) 'run_real_play_probe.ps1 declares ProjectileWaveMode exactly once'
Assert-True ($runnerParam[0].DefaultValue.SafeGetValue() -ceq 'legacy') 'ProjectileWaveMode defaults to legacy'
$runnerSet = @($runnerParam[0].Attributes | Where-Object { $_.TypeName.Name -ceq 'ValidateSet' } |
    ForEach-Object { $_.PositionalArguments | ForEach-Object { $_.Value } })
Assert-True (($runnerSet -join ',') -ceq 'legacy,script-overlap') 'ProjectileWaveMode admits exactly legacy,script-overlap'

# --- the wrapper's own admission gate, executed verbatim ---
$gate = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and $node.ElseClause -eq $null -and
        $node.Clauses.Count -eq 1 -and
        $node.Clauses[0].Item1.Extent.Text -match '\$WaveMode' -and
        $node.Clauses[0].Item1.Extent.Text -match 'legacy'
}, $true))
Assert-True ($gate.Count -ge 1) 'The wrapper keeps its wave-mode admission gate'
$gateText = ($gate | ForEach-Object { $_.Extent.Text }) -join "`n"
$runGate = [scriptblock]::Create($gateText)
# g166: overlap is admitted on every native measurement path, including the default-thread
# Performance run; only Offline is refused, because a native script-tick load has no offline
# substitute. The per-case defaultPerformanceEligible=false receipt boundary is checked
# separately below and is unchanged.
foreach ($case in @(
    @{name='native-motion-legacy'; wm='legacy'; mode='Native'; meas='Motion'; admit=$true},
    @{name='native-motion-overlap'; wm='script-overlap'; mode='Native'; meas='Motion'; admit=$true},
    @{name='native-allocation-overlap'; wm='script-overlap'; mode='Native'; meas='Allocation'; admit=$true},
    @{name='offline-overlap'; wm='script-overlap'; mode='Offline'; meas='Motion'; admit=$false},
    @{name='native-performance-overlap'; wm='script-overlap'; mode='Native'; meas='Performance'; admit=$true},
    @{name='native-performance-legacy'; wm='legacy'; mode='Native'; meas='Performance'; admit=$true}
)) {
    $WaveMode = $case.wm; $Mode = $case.mode; $Measurement = $case.meas
    $threw = $false
    try { & $runGate } catch { $threw = $true }
    Assert-True ($threw -eq (-not $case.admit)) "wrapper admission $($case.name): admitted=$($case.admit)"
}
Remove-Variable WaveMode, Mode, Measurement -ErrorAction SilentlyContinue
# The single-threaded graphics diagnostic still refuses Performance, for overlap and legacy
# alike: that gate was not part of the g164 rejection and must not have been loosened.
$singleGate = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and $node.ElseClause -eq $null -and
        $node.Clauses.Count -eq 1 -and
        $node.Clauses[0].Item1.Extent.Text -match '\$GraphicsThreading'
}, $true))
Assert-True ($singleGate.Count -ge 1) 'The wrapper keeps its graphics-threading admission gate'
$singleText = ($singleGate | ForEach-Object { $_.Extent.Text }) -join "`n"
$runSingleGate = [scriptblock]::Create($singleText)
foreach ($case in @(
    @{name='single-motion-overlap'; wm='script-overlap'; mode='Native'; meas='Motion'; gt='single'; admit=$true},
    @{name='single-performance-overlap'; wm='script-overlap'; mode='Native'; meas='Performance'; gt='single'; admit=$false},
    @{name='single-offline'; wm='legacy'; mode='Offline'; meas='Motion'; gt='single'; admit=$false}
)) {
    $WaveMode = $case.wm; $Mode = $case.mode; $Measurement = $case.meas; $GraphicsThreading = $case.gt
    $threw = $false
    try { & $runSingleGate } catch { $threw = $true }
    Assert-True ($threw -eq (-not $case.admit)) "single-threading admission $($case.name): admitted=$($case.admit)"
}
Remove-Variable WaveMode, Mode, Measurement, GraphicsThreading -ErrorAction SilentlyContinue
# The overlap Performance request must no longer be refused by a wave-mode/Performance gate:
# a grep-style check on the wrapper AST, so a re-added gate fails here rather than only in a
# native run.
$perfGate = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and
        $node.Clauses[0].Item1.Extent.Text -match '\$WaveMode' -and
        $node.Clauses[0].Item1.Extent.Text -match 'Performance'
}, $true))
Assert-True ($perfGate.Count -eq 0) 'The wrapper no longer refuses overlap on the measurement path'

# --- the wave mode reaches the wrapper's child argv, from the parameter and not a literal ---
$argAssign = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$arguments' -and $node.Right.Extent.Text.TrimStart().StartsWith('@(')
}, $true))
Assert-True ($argAssign.Count -eq 1) 'The wrapper still has one Native $arguments literal'
$argText = $argAssign[0].Right.Extent.Text
Assert-True ($argText -match "'-ProjectileWaveMode',\s*[$]WaveMode") 'Wrapper passes -ProjectileWaveMode from the parameter'

# --- the runner maps the parameter to the real game argv ---
# Every statement that appends to the launch argument list, concatenated, so the mapping is
# checked on the real argv construction rather than on a single literal.
$argvAdds = @($runnerAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$argsList'
}, $true) | ForEach-Object { $_.Extent.Text })
$argvText = $argvAdds -join "`n"
Assert-True ($argvAdds.Count -gt 0) 'The runner still appends to the launch argument list'
Assert-True ($argvText -match "'-etgm-projectile-wave-mode',\s*[$]ProjectileWaveMode") `
    'Runner passes -etgm-projectile-wave-mode from the parameter into the game argv'
Assert-True ($argvText -notmatch "'-etgm-projectile-wave-mode',\s*'legacy'") `
    'Runner does not hardcode the argv wave mode'

# --- the runner refuses overlap outside a native projectile case ---
$runnerGate = @($runnerAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and $node.ElseClause -eq $null -and
        $node.Clauses.Count -eq 1 -and
        $node.Clauses[0].Item1.Extent.Text -match '\$ProjectileWaveMode' -and
        $node.Clauses[0].Item1.Extent.Text -match 'ProjectileCase'
}, $true))
Assert-True ($runnerGate.Count -eq 1) 'Runner has exactly one ProjectileWaveMode admission gate'
$runRunnerGate = [scriptblock]::Create($runnerGate[0].Extent.Text)
foreach ($case in @(
    @{name='overlap-with-case'; wm='script-overlap'; case='enemy-ring'; inst=$null; admit=$true},
    @{name='overlap-without-case'; wm='script-overlap'; case=$null; inst=$null; admit=$false},
    @{name='overlap-with-instance'; wm='script-overlap'; case=$null; inst='bashellisk-side-wave'; admit=$false},
    @{name='legacy-without-case'; wm='legacy'; case=$null; inst=$null; admit=$true}
)) {
    $ProjectileWaveMode = $case.wm; $ProjectileCase = $case.case; $ProjectileInstance = $case.inst
    $threw = $false
    try { & $runRunnerGate } catch { $threw = $true }
    Assert-True ($threw -eq (-not $case.admit)) "runner admission $($case.name): admitted=$($case.admit)"
}
Remove-Variable ProjectileWaveMode, ProjectileCase, ProjectileInstance -ErrorAction SilentlyContinue

# --- the receipt records the requested mode and keeps its default-false boundaries ---
$receiptLiteral = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$receipt' -and $node.Right.Extent.Text -match '^\[ordered\]@\{'
}, $true))
Assert-True ($receiptLiteral.Count -eq 1) 'The wrapper receipt literal still exists once'
Assert-True ($receiptLiteral[0].Right.Extent.Text -match 'requestedWaveMode=[$]WaveMode') `
    'The receipt records the requested wave mode from the parameter'
Assert-True ($receiptLiteral[0].Right.Extent.Text -match 'defaultPerformanceEligible=[$]false') `
    'The receipt keeps defaultPerformanceEligible=false'
Assert-True ($receiptLiteral[0].Right.Extent.Text -match 'issueClosureEligible=[$]false') `
    'The receipt keeps issueClosureEligible=false'
# The actual mode is read back from the product's own evidence, never restated from the request.
Assert-True ($wrapperAst.Extent.Text -match 'actualWaveMode') 'The receipt carries the actual wave mode read from evidence'
Assert-True ($wrapperAst.Extent.Text -match 'projectile-case\.json') 'The actual mode is read from the product evidence, not the request'

# --- g167 packet-observation capacity: the fixed integration interface ---
# The observer's bound is a shared contract: default 8192, legal 16..65536, argv
# -etgm-packet-observation-capacity <value>. This wrapper forwards the request and the runner
# maps it to the game argv; both ends are checked here because a silently dropped parameter
# would leave the product and the observer disagreeing about the same capacity.
$capWrapperParam = @($wrapperAst.ParamBlock.Parameters | Where-Object {
    $_.Name.VariablePath.UserPath -ceq 'PacketObservationCapacity' })
Assert-True ($capWrapperParam.Count -eq 1) 'test_projectile_case.ps1 declares PacketObservationCapacity exactly once'
Assert-True ($capWrapperParam[0].DefaultValue.SafeGetValue() -eq 8192) `
    'PacketObservationCapacity defaults to the agreed 8192'
$capWrapperRange = @($capWrapperParam[0].Attributes | Where-Object {
    $_.TypeName.Name -ceq 'ValidateRange' } | ForEach-Object { $_.PositionalArguments | ForEach-Object { $_.Value } })
Assert-True (($capWrapperRange -join ',') -ceq '16,65536') `
    'PacketObservationCapacity admits exactly the agreed 16..65536 range'
$capRunnerParam = @($runnerAst.ParamBlock.Parameters | Where-Object {
    $_.Name.VariablePath.UserPath -ceq 'PacketObservationCapacity' })
Assert-True ($capRunnerParam.Count -eq 1) 'run_real_play_probe.ps1 declares PacketObservationCapacity exactly once'
Assert-True ($capRunnerParam[0].DefaultValue.SafeGetValue() -eq 8192) `
    'The runner defaults PacketObservationCapacity to the same 8192'
$capRunnerRange = @($capRunnerParam[0].Attributes | Where-Object {
    $_.TypeName.Name -ceq 'ValidateRange' } | ForEach-Object { $_.PositionalArguments | ForEach-Object { $_.Value } })
Assert-True (($capRunnerRange -join ',') -ceq '16,65536') `
    'The runner admits exactly the agreed 16..65536 range'
Assert-True ($argText -match "'-PacketObservationCapacity',\s*[$]PacketObservationCapacity") `
    'Wrapper forwards -PacketObservationCapacity from the parameter to the runner'
Assert-True ($argvText -match "'-etgm-packet-observation-capacity',\s*[$]PacketObservationCapacity") `
    'Runner passes -etgm-packet-observation-capacity from the parameter into the game argv'
# The capacity is an Allocation-mode capability: it must be gated on the allocation switch, so a
# Performance run cannot enable detailed packet observation through this parameter.
$capacityGate = @($runnerAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and
        $node.Clauses[0].Item1.Extent.Text -match 'ProjectileAllocationTrace' -and
        $node.Extent.Text -match 'etgm-packet-observation-capacity'
}, $true))
Assert-True ($capacityGate.Count -eq 1) `
    'The capacity argv is emitted only under the existing allocation switch'
Assert-True ($wrapperAst.Extent.Text -match 'requestedPacketObservationCapacity') `
    'The receipt records the requested packet-observation capacity'

Write-Output "PROJECTILE_CASE_WAVE_OPTIONS checks=$($checks) failures=0 childProcesses=0 launches=0"
