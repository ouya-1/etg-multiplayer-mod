#requires -Version 7.0
# Pure in-memory, single-variable diagnostic for the restricted graphics-threading switch on the
# projectile-case wrapper (tests/test_projectile_case.ps1). It extracts the admitted code from the
# real script with the PowerShell AST and executes it with only the file/process boundary replaced,
# so it never launches a game, starts a child process, creates a backup, or writes a temp/result file.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$script:checks = 0
function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "FAIL: $Message" }
    $script:checks++
    Write-Output "PASS $Message"
}
$scriptPath = Join-Path $PSScriptRoot 'test_projectile_case.ps1'
$tokens = $null
$errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($scriptPath, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw 'test_projectile_case.ps1 has parse errors.' }

# --- 1. Parameter surface: GraphicsThreading must exist, be default='default', restricted set. ---
$param = @($ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'GraphicsThreading' })
Assert-True ($param.Count -eq 1) 'GraphicsThreading parameter is declared exactly once'
$graphicsParam = $param[0]
Assert-True ($graphicsParam.DefaultValue.SafeGetValue() -ceq 'default') 'GraphicsThreading default is default'
$validate = $graphicsParam.Attributes | Where-Object {
    $_.TypeName.GetReflectionType() -eq [Management.Automation.ValidateSetAttribute] -or
    $_.TypeName.Name -ceq 'ValidateSet'
}
$allowed = $null
if ($null -ne $validate) {
    $allowed = @($validate.PositionalArguments | ForEach-Object { $_.Value })
}
Assert-True ($null -ne $allowed -and ($allowed -join ',') -ceq 'default,single') `
    'GraphicsThreading admits exactly default,single'

# Mode/Measurement must still restrict their own sets (the diagnostic never widens them).
$measurement = @($ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'Measurement' })[0]
$measurementSet = @($measurement.Attributes | Where-Object { $_.TypeName.Name -ceq 'ValidateSet' } |
    ForEach-Object { $_.PositionalArguments | ForEach-Object { $_.Value } })
Assert-True (($measurementSet -join ',') -ceq 'Motion,Performance,Allocation') `
    'Measurement set is unchanged (Motion,Performance,Allocation)'

# Actually bind the real parameter block (not just read the ValidateSet collection): a legal value
# that differs only in case must bind, and any off-set value must be rejected by binding itself.
$realParams = [scriptblock]::Create(
    $ast.ParamBlock.Extent.Text + "`nprocess { @{ Mode = `$Mode; Measurement = `$Measurement; GraphicsThreading = `$GraphicsThreading } }")
$boundOk = & $realParams -Mode 'native' -Measurement 'allocation' -GraphicsThreading 'SINGLE'
Assert-True ($boundOk.GraphicsThreading -ceq 'SINGLE' -and $boundOk.Mode -ceq 'native') `
    'Legal differently-cased enum values bind and preserve caller casing'
foreach ($bad in @(
    @{name='graphics-off-set'; args=@{ GraphicsThreading = 'quad' }},
    @{name='measurement-off-set'; args=@{ Measurement = 'Perf' }},
    @{name='mode-off-set'; args=@{ Mode = 'Native2' }}
)) {
    $rejected = $false
    $boundParams = $bad.args
    try { $null = & $realParams @boundParams } catch { $rejected = $true }
    Assert-True $rejected "Invalid enum binding is rejected: $($bad.name)"
}

# --- 2. Admission gate: extract the real rejecting block and run it over the case matrix. ---
# Identified by shape (a non-default GraphicsThreading guard), not by a hardcoded operator string,
# so the test tracks the real source instead of restating its comparison.
$admission = @($ast.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and $node.ElseClause -eq $null -and
        $node.Clauses.Count -eq 1 -and
        $node.Clauses[0].Item1.Extent.Text -match '\$GraphicsThreading' -and
        $node.Clauses[0].Item1.Extent.Text -match "'default'"
}, $true))
Assert-True ($admission.Count -eq 1) 'Exactly one non-default GraphicsThreading admission gate exists'
$gate = $admission[0]
$gateBody = $gate.Extent.Text
# Case-insensitive PowerShell comparison required: ValidateSet binding preserves the caller's
# casing, so a case-sensitive gate would wrongly reject bound-but-differently-cased values.
Assert-True ($gateBody -notmatch '-c(ne|eq)\b') 'Admission gate compares case-insensitively (no -cne/-ceq)'
# The gate must run before any side-effecting statement: assert its AST offset precedes every
# New-Item / Copy-Item / Set-Content / Start-Process / Copy-ProbeFullSaveBackup statement.
$sideEffects = @($ast.FindAll({
    param($node)
    $node -is [Management.Automation.Language.CommandAst] -and
        $node.GetCommandName() -in @('New-Item','Copy-Item','Set-Content','Start-Process','Copy-ProbeFullSaveBackup')
}, $true) | ForEach-Object { $_.Extent.StartOffset })
Assert-True ($sideEffects.Count -gt 0) 'Runner still contains side-effecting statements to order against'
Assert-True (@($sideEffects | Where-Object { $_ -lt $gate.Extent.EndOffset }).Count -eq 0) `
    'Admission gate precedes every filesystem/process side effect'
$gateCommands = @($gate.FindAll({
    param($node) $node -is [Management.Automation.Language.CommandAst]
}, $true) | ForEach-Object { $_.GetCommandName() })
Assert-True (@($gateCommands | Where-Object { $_ -cnotin @('cne') }).Count -eq 0) `
    'Admission gate invokes no side-effecting command'
foreach ($forbidden in @('New-Item','Copy-Item','Set-Content','Start-Process','Copy-ProbeFullSaveBackup')) {
    Assert-True ($gateBody -notmatch [regex]::Escape($forbidden)) "Admission gate has no $forbidden side effect"
}

# The gate body is extracted verbatim from the real script and executed in-memory. ValidateSet
# binding is case-insensitive, so admitted values keep the caller's casing (e.g. 'native'/'single').
$runGate = [scriptblock]::Create($gateBody)
$matrix = @(
    @{name='default-native-motion'; gfx='default'; mode='Native'; meas='Motion'; admit=$true},
    @{name='default-offline-motion'; gfx='default'; mode='Offline'; meas='Motion'; admit=$true},
    @{name='default-native-performance'; gfx='default'; mode='Native'; meas='Performance'; admit=$true},
    @{name='single-native-motion'; gfx='single'; mode='Native'; meas='Motion'; admit=$true},
    @{name='single-native-allocation'; gfx='single'; mode='Native'; meas='Allocation'; admit=$true},
    @{name='single-native-performance'; gfx='single'; mode='Native'; meas='Performance'; admit=$false},
    @{name='single-offline-motion'; gfx='single'; mode='Offline'; meas='Motion'; admit=$false},
    @{name='single-offline-allocation'; gfx='single'; mode='Offline'; meas='Allocation'; admit=$false},
    @{name='lowercase-native-single-allocation'; gfx='single'; mode='native'; meas='allocation'; admit=$true},
    @{name='uppercase-native-single-motion'; gfx='SINGLE'; mode='NATIVE'; meas='MOTION'; admit=$true},
    @{name='mixed-offline-single'; gfx='Single'; mode='offline'; meas='motion'; admit=$false}
)
foreach ($case in $matrix) {
    $GraphicsThreading = $case.gfx
    $Mode = $case.mode
    $Measurement = $case.meas
    $threw = $false
    try { & $runGate } catch { $threw = $true }
    Assert-True ($threw -eq (-not $case.admit)) "admission $($case.name): admitted=$($case.admit)"
}
Remove-Variable GraphicsThreading, Mode, Measurement -ErrorAction SilentlyContinue

# --- 3. Native argument construction: the real array literal must pass the parameter variable. ---
$argumentsAssignment = @($ast.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$arguments' -and
        $node.Right.Extent.Text.TrimStart().StartsWith('@(')
}, $true))
Assert-True ($argumentsAssignment.Count -eq 1) 'One Native $arguments array literal exists'
$argText = $argumentsAssignment[0].Right.Extent.Text
# The graphics flag must be wired to the variable, never a hardcoded literal.
Assert-True ($argText -match "'\-GraphicsThreading',\s*.GraphicsThreading") `
    'Native arguments pass -GraphicsThreading from the parameter'
Assert-True ($argText -notmatch "'\-GraphicsThreading',\s*'default'") `
    'Native arguments no longer hardcode -GraphicsThreading default'
# The graphics backend stays fixed and non-switchable in this change.
Assert-True ($argText -match "'-GraphicsBackend','native'") 'Graphics backend remains fixed native'

# Execute the real array literal with only Join-Path available, to read the effective value.
$boundaryReads = [Collections.Generic.List[string]]::new()
function Join-Path {
    [CmdletBinding()]
    param([Parameter(Position=0)][string]$Path, [Parameter(Position=1)][string]$ChildPath)
    $result = [IO.Path]::Combine($Path, $ChildPath)
    $boundaryReads.Add($result)
    return $result
}
$runArgs = [scriptblock]::Create($argText)
foreach ($gfx in @('default','single')) {
    $PSScriptRoot = Join-Path $env:SystemDrive 'boundary\tests'
    $ProductPath = Join-Path $env:SystemDrive 'boundary\product\EtgMultiplayerMod.dll'
    $Case = 'chancebulon-ring'
    $Count = 48
    $Seconds = 15
    $GraphicsThreading = $gfx
    $Measurement = 'Motion'
    $arguments = & $runArgs
    $index = [Array]::IndexOf([object[]]$arguments, '-GraphicsThreading')
    Assert-True ($index -ge 0 -and $arguments[$index + 1] -ceq $gfx) `
        "Native arguments carry graphicsThreading=$gfx"
    Assert-True (@($arguments | Where-Object { $_ -ceq '-force-gfx-st' }).Count -eq 0) `
        "Wrapper never injects -force-gfx-st itself ($gfx)"
}
Remove-Variable arguments, GraphicsThreading, PSScriptRoot, ProductPath, Case, Count, Seconds, Measurement -ErrorAction SilentlyContinue

# --- 4. Real diagnostic receipt marking + preserved fail/closure boundaries. ---
# Everything below is extracted from the real script with the AST and executed with only the
# file/process boundary (Get-FileHash / git) replaced; no receipt value, comparison or throw is
# re-written here as a stand-in oracle.

# 4a. Execute the real receipt hash literal to read its true defaults.
$receiptLiteral = @($ast.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$receipt' -and $node.Right.Extent.Text -match '^\[ordered\]@\{'
}, $true))
Assert-True ($receiptLiteral.Count -eq 1) 'One real [ordered] receipt hash literal exists'
$receiptText = $receiptLiteral[0].Right.Extent.Text
$selected = [pscustomobject]@{ issue = 23; offlineCase = 'x'; native = $true }
$Case = 'chancebulon-ring'
# Boundary-only replacements: hashing a fixed catalog/runner path and reading HEAD via git is
# replaced by constants; nothing else is stubbed.
function Get-FileHash { param([string]$LiteralPath, [string]$Algorithm) [pscustomobject]@{ Hash = ('0' * 64) } }
function git { param([string[]]$ArgumentList) '0' * 40 }
$catalogPath = $PSCommandPath
$project = $PSScriptRoot
$runReceipt = [scriptblock]::Create('$receipt = ' + $receiptText)
foreach ($gfx in @('default','single','Default','SINGLE')) {
    $GraphicsThreading = $gfx
    $Mode = 'Native'
    . $runReceipt
    Assert-True ($receipt.requestedGraphicsThreading -ceq $gfx) "Receipt records requested graphicsThreading=$gfx"
    Assert-True ($receipt.defaultPerformanceEligible -eq $false -and $receipt.issueClosureEligible -eq $false) `
        "Receipt literal keeps defaultPerformanceEligible=false/issueClosureEligible=false ($gfx)"
    Assert-True ($receipt.nativeIsolationVerified -eq $false) `
        "Receipt literal keeps nativeIsolationVerified=false ($gfx)"
}
Remove-Variable GraphicsThreading, Mode -ErrorAction SilentlyContinue

# 4b. Execute the real nativeDiagnostic/diagnosticScope assignments from the Native branch.
$ndAssign = @($ast.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$receipt.nativeDiagnostic'
}, $true))
$scopeAssign = @($ast.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$receipt.diagnosticScope'
}, $true))
Assert-True ($ndAssign.Count -eq 1 -and $scopeAssign.Count -eq 1) `
    'Real nativeDiagnostic and diagnosticScope assignments each appear once'
$runMarking = [scriptblock]::Create($ndAssign[0].Extent.Text + "`n" + $scopeAssign[0].Extent.Text)
foreach ($gfx in @('default','single','Default','SINGLE')) {
    $GraphicsThreading = $gfx
    $receipt = [ordered]@{}
    & $runMarking
    $isDiag = $GraphicsThreading -ne 'default'
    Assert-True ($receipt.nativeDiagnostic -eq $isDiag) "Real nativeDiagnostic=$isDiag for gfx=$gfx"
    Assert-True (($receipt.diagnosticScope -match 'not a default-performance acceptance label') -eq $isDiag) `
        "Real diagnosticScope labels diagnostics only, case-insensitively ($gfx)"
}
Remove-Variable GraphicsThreading, receipt -ErrorAction SilentlyContinue

# 4c. Execute the real childExit -> status assignment and the real FAIL throw boundary.
$statusAssign = @($ast.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$receipt.status' -and
        $node.Right -is [Management.Automation.Language.IfStatementAst] -and
        $node.Right.Extent.Text -match 'NATIVE_OBSERVED_REVIEW_REQUIRED'
}, $true))
Assert-True ($statusAssign.Count -eq 1) 'Real childExit -> status if-expression exists once'
$runStatus = [scriptblock]::Create($statusAssign[0].Extent.Text)
$failGuard = @($ast.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and $node.ElseClause -eq $null -and
        $node.Clauses.Count -eq 1 -and
        $node.Clauses[0].Item1.Extent.Text -match '\$receipt\.childExit' -and
        $node.Extent.Text -match 'throw'
}, $true))
Assert-True ($failGuard.Count -eq 1) 'Real childExit FAIL throw boundary exists once'
$runFailGuard = [scriptblock]::Create($failGuard[0].Extent.Text)
foreach ($exit in @(0, 1, 137)) {
    $LASTEXITCODE = $exit
    $receipt = [ordered]@{}
    & $runStatus
    if ($exit -eq 0) {
        Assert-True ($receipt.status -ceq 'NATIVE_OBSERVED_REVIEW_REQUIRED') `
            'childExit 0 keeps a review-required status, never a pass'
    } else {
        Assert-True ($receipt.status -ceq 'FAIL_NATIVE') 'Non-zero childExit maps to FAIL_NATIVE'
    }
    $receipt.childExit = $exit  # childExit is the real decision input for the FAIL boundary
    $threw = $false
    try { & $runFailGuard } catch { $threw = $true }
    Assert-True ($threw -eq ($exit -ne 0)) "Real FAIL boundary throws iff childExit!=0 (exit=$exit)"
}
Remove-Variable LASTEXITCODE, receipt, exit -ErrorAction SilentlyContinue

Write-Output "PROJECTILE_CASE_OPTIONS checks=$($script:checks) failures=0 fileWrites=0 childProcesses=0 backups=0"
