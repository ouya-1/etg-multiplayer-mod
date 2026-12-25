#requires -Version 7.0
# Pure in-memory option and admission test for the dedicated single-instance native entry
# (etg-test-lab/probes/test_bashellisk_side_wave_native.ps1 plus its runner gate in run_real_play_probe.ps1).
# Every PowerShell gate body below is extracted verbatim from the real scripts with the
# PowerShell AST and executed with only the file/process boundary replaced, so this file never
# launches a game, starts a child process, creates a backup or writes a temp/result file.
# Static wiring checks are labelled as such: they are not native projectile evidence, and the
# native acceptance still requires a real two-peer run.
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
function Get-Parsed([string]$Path) {
    $tokens = $null
    $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile($Path, [ref]$tokens, [ref]$errors)
    if ($errors.Count) { throw "$Path has parse errors: $($errors[0].Message)" }
    return $ast
}
function Get-Gate([Management.Automation.Language.Ast]$Ast, [string]$ConditionPattern, [string]$BodyPattern) {
    return @($Ast.FindAll({
        param($node)
        $node -is [Management.Automation.Language.IfStatementAst] -and $node.ElseClause -eq $null -and
            $node.Clauses.Count -eq 1 -and
            $node.Clauses[0].Item1.Extent.Text -match $ConditionPattern -and
            $node.Extent.Text -match $BodyPattern
    }, $true) | Sort-Object { $_.Extent.StartOffset })
}

$testsRoot = $PSScriptRoot
$wrapperPath = Join-Path $testsRoot '../../probes/test_bashellisk_side_wave_native.ps1'
$runnerPath = Join-Path $testsRoot '../../probes/run_real_play_probe.ps1'
$cleanupPath = Join-Path $testsRoot 'cleanup_projectile_case.ps1'
$probePath = Join-Path $testsRoot '../../probes/RealPlayProbe.cs'
$fixturePath = Join-Path $testsRoot '../../probes/RealPlayProjectileInstance.cs'
$instanceRecordPath = Join-Path $testsRoot '../../fixtures/projectile-instances/bashellisk-side-wave.json'
foreach ($required in @($wrapperPath, $runnerPath, $cleanupPath, $probePath, $fixturePath, $instanceRecordPath)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Missing entry file: $required" }
}
$wrapperAst = Get-Parsed $wrapperPath
$runnerAst = Get-Parsed $runnerPath
$cleanupAst = Get-Parsed $cleanupPath
Assert-True ($null -ne $wrapperAst -and $null -ne $runnerAst -and $null -ne $cleanupAst) 'the three real scripts parse'

# --- 1. Wrapper parameter surface: one admitted instance, motion only, default graphics. ---
$parameters = $wrapperAst.ParamBlock.Parameters
$instanceParam = @($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'Instance' })
Assert-True ($instanceParam.Count -eq 1) 'wrapper declares exactly one Instance parameter'
$instanceSet = @($instanceParam[0].Attributes | Where-Object { $_.TypeName.Name -ceq 'ValidateSet' } |
    ForEach-Object { $_.PositionalArguments | ForEach-Object { $_.Value } })
Assert-True (($instanceSet -join ',') -ceq 'bashellisk-side-wave') 'Instance admits exactly bashellisk-side-wave'
Assert-True ($instanceParam[0].DefaultValue.SafeGetValue() -ceq 'bashellisk-side-wave') 'Instance default is the admitted instance'
$measurementParam = @($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'Measurement' })[0]
$measurementSet = @($measurementParam.Attributes | Where-Object { $_.TypeName.Name -ceq 'ValidateSet' } |
    ForEach-Object { $_.PositionalArguments | ForEach-Object { $_.Value } })
Assert-True (($measurementSet -join ',') -ceq 'Motion,Performance') 'Measurement admits Motion and Performance for explicit rejection'
Assert-True ($measurementParam.DefaultValue.SafeGetValue() -ceq 'Motion') 'Measurement defaults to Motion'
$graphicsParam = @($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'GraphicsThreading' })[0]
$graphicsSet = @($graphicsParam.Attributes | Where-Object { $_.TypeName.Name -ceq 'ValidateSet' } |
    ForEach-Object { $_.PositionalArguments | ForEach-Object { $_.Value } })
Assert-True (($graphicsSet -join ',') -ceq 'default,single') 'GraphicsThreading admits exactly default,single'
Assert-True ($graphicsParam.DefaultValue.SafeGetValue() -ceq 'default') 'GraphicsThreading defaults to default'

# Bind the real parameter block: an unknown instance must be rejected by binding itself.
$realParams = [scriptblock]::Create(
    $wrapperAst.ParamBlock.Extent.Text + "`nprocess { @{ Instance = `$Instance; Measurement = `$Measurement; GraphicsThreading = `$GraphicsThreading } }")
$bound = & $realParams -Instance 'bashellisk-side-wave'
Assert-True ($bound.Instance -ceq 'bashellisk-side-wave') 'the admitted instance binds'
foreach ($bad in @(
    @{ name = 'unknown-instance'; mode = @{ Instance = 'chancebulon-mouth' } },
    @{ name = 'instance-off-set'; mode = @{ Instance = 'bashellisk-side-wave2' } },
    @{ name = 'measurement-off-set'; mode = @{ Measurement = 'Perf' } },
    @{ name = 'graphics-off-set'; mode = @{ GraphicsThreading = 'quad' } }
)) {
    $splat = $bad.mode
    $rejected = $false
    try { $null = & $realParams @splat } catch { $rejected = $true }
    Assert-True $rejected "invalid binding is rejected: $($bad.name)"
}

# --- 2. Wrapper admission gates: performance label rejected, single only as a motion diagnostic. ---
$labelGates = @(Get-Gate $wrapperAst '\$Measurement' '\$Measurement')
Assert-True ($labelGates.Count -eq 2) 'wrapper has the performance-label and graphics-threading gates'
$labelGate = @($labelGates | Where-Object { $_.Clauses[0].Item1.Extent.Text -notmatch '\$GraphicsThreading' })
$graphicsGate = @($labelGates | Where-Object { $_.Clauses[0].Item1.Extent.Text -match '\$GraphicsThreading' })
Assert-True ($labelGate.Count -eq 1 -and $graphicsGate.Count -eq 1) 'each wrapper admission gate is unique'
$runLabel = [scriptblock]::Create($labelGate[0].Extent.Text)
$runGraphics = [scriptblock]::Create($graphicsGate[0].Extent.Text)
foreach ($admission in @(
    @{ name = 'motion-default'; measurement = 'Motion'; gfx = 'default'; admit = $true },
    @{ name = 'motion-single'; measurement = 'Motion'; gfx = 'single'; admit = $true },
    @{ name = 'lowercase-motion-single'; measurement = 'motion'; gfx = 'SINGLE'; admit = $true },
    @{ name = 'performance-default'; measurement = 'Performance'; gfx = 'default'; admit = $false },
    @{ name = 'performance-single'; measurement = 'Performance'; gfx = 'single'; admit = $false }
)) {
    $Measurement = $admission.measurement
    $GraphicsThreading = $admission.gfx
    $threw = $false
    try { & $runLabel; & $runGraphics } catch { $threw = $true }
    Assert-True ($threw -eq (-not $admission.admit)) "wrapper admission $($admission.name): admitted=$($admission.admit)"
}

# --- 3. Wrapper instance record gate: unadmitted or unparsable records are rejected. ---
$recordGates = @(Get-Gate $wrapperAst '\$instanceCase' 'does not admit a native entry')
Assert-True ($recordGates.Count -eq 1) 'wrapper instance record gate exists once'
$recordAssignments = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$instanceCase' -and $node.Right.Extent.Text -match 'ConvertFrom-Json'
}, $true))
Assert-True ($recordAssignments.Count -eq 1) 'wrapper parses the instance record once'
$runRecord = [scriptblock]::Create($recordAssignments[0].Extent.Text + "`n" + $recordGates[0].Extent.Text)
$script:recordJson = ''
function Get-Content {
    [CmdletBinding()]
    param([Parameter(Position=0)][string]$LiteralPath, [switch]$Raw, [switch]$AsByteStream)
    return $script:recordJson
}
foreach ($record in @(
    @{ name = 'admitted'; json = '{"schema":1,"issue_id":33,"native_entry":{"admitted":true}}'; reject = $false },
    @{ name = 'no-native-entry'; json = '{"schema":1,"issue_id":33,"native_acceptance":["x"]}'; reject = $true },
    @{ name = 'not-admitted'; json = '{"schema":1,"issue_id":33,"native_entry":{"admitted":false}}'; reject = $true },
    @{ name = 'bad-schema'; json = '{"schema":0,"issue_id":33,"native_entry":{"admitted":true}}'; reject = $true },
    @{ name = 'invalid-issue'; json = '{"schema":1,"issue_id":0,"native_entry":{"admitted":true}}'; reject = $true },
    @{ name = 'malformed'; json = '{'; reject = $true }
)) {
    $script:recordJson = $record.json
    $threw = $false
    try { & $runRecord } catch { $threw = $true }
    Assert-True ($threw -eq $record.reject) "wrapper instance record gate: $($record.name)"
}

# --- 4. Receipt binding: no performance or closure claim, instance identity matches the record. ---
$receiptLiterals = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$receipt' -and $node.Right.Extent.Text -match '^\[ordered\]@\{'
}, $true))
Assert-True ($receiptLiterals.Count -eq 1) 'wrapper has one real [ordered] receipt literal'
$receiptText = $receiptLiterals[0].Right.Extent.Text
Assert-True ($receiptText -notmatch 'issueClosureEligible\s*=\s*\$true') 'receipt never claims issue closure'
Assert-True ($receiptText -notmatch 'defaultPerformanceEligible\s*=\s*\$true') 'receipt never claims default performance eligibility'
Assert-True ($receiptText -notmatch 'nativeIsolationVerified\s*=\s*\$true') 'receipt never claims verified native isolation'
function Get-FileHash {
    param([string]$LiteralPath, [string]$Algorithm)
    return [pscustomobject]@{ Hash = ('0' * 64) }
}
function git { param([string[]]$ArgumentList) return '0' * 40 }
$Instance = 'bashellisk-side-wave'
$Seconds = 15
$Measurement = 'Motion'
$instanceCase = [pscustomobject]@{ issue_id = 33 }
$instancePath = 'instance-record.json'
$instanceCaseSha256 = '0' * 64
$project = 'project'
$runReceipt = [scriptblock]::Create(
    '$PSScriptRoot = (Split-Path -Parent $wrapperPath); $PSCommandPath = $wrapperPath; $r = ' + $receiptText + '; $r')
foreach ($gfx in @('default', 'single', 'Default', 'SINGLE')) {
    $GraphicsThreading = $gfx
    $receipt = & $runReceipt
    Assert-True ($receipt.issueClosureEligible -eq $false) "issueClosureEligible stays false ($gfx)"
    Assert-True ($receipt.defaultPerformanceEligible -eq $false) "defaultPerformanceEligible stays false ($gfx)"
    Assert-True ($receipt.nativeIsolationVerified -eq $false) "nativeIsolationVerified stays false ($gfx)"
    Assert-True ($receipt.issue -eq 33) "receipt binds the instance issue ($gfx)"
    Assert-True ($receipt.instance -ceq 'bashellisk-side-wave' -and $receipt.case -ceq 'bashellisk-side-wave') `
        "receipt binds the admitted instance identity ($gfx)"
    Assert-True ($receipt.mode -ceq 'Native' -and $receipt.status -ceq 'INCOMPLETE') `
        "receipt binds native mode and the incomplete start ($gfx)"
    Assert-True ($receipt.requestedGraphicsThreading -ceq $gfx) "receipt records requested graphicsThreading=$gfx"
    Assert-True (($receipt.diagnosticScope -match 'not a default-performance acceptance label') -eq ($gfx -ne 'default')) `
        "diagnostic scope labels only the single-threading diagnostic ($gfx)"
}

# --- 5. Native argument construction: instance entry wired from the parameter, case entry absent. ---
$argumentLiterals = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$arguments' -and $node.Right.Extent.Text.TrimStart().StartsWith('@(')
}, $true))
Assert-True ($argumentLiterals.Count -eq 1) 'wrapper has one Native $arguments array literal'
$argumentText = $argumentLiterals[0].Right.Extent.Text
Assert-True ($argumentText -match '''-ProjectileInstance'',\s*\$Instance\b') 'native arguments pass -ProjectileInstance from the parameter'
Assert-True ($argumentText -notmatch '-ProjectileCase') 'native arguments never request the case table'
Assert-True ($argumentText -notmatch '-ProjectileMotionTrace' -and $argumentText -notmatch '-ProjectileAllocationTrace') `
    'native arguments never request the case-only traces'
Assert-True ($argumentText -match "'-RoleCount',2") 'native arguments stay two-role'
Assert-True ($argumentText -match '''-GraphicsThreading'',\s*\$GraphicsThreading\b') 'native arguments pass the requested graphics threading'
function Join-Path {
    [CmdletBinding()]
    param([Parameter(Position=0)][string]$Path, [Parameter(Position=1)][string]$ChildPath)
    return [IO.Path]::Combine($Path, $ChildPath)
}
$Instance = 'bashellisk-side-wave'
$Seconds = 15
$ProductPath = [IO.Path]::Combine($env:SystemDrive, 'boundary\product\EtgMultiplayerMod.dll')
$Out = [IO.Path]::Combine($env:SystemDrive, 'boundary\out')
$native = [IO.Path]::Combine($Out, 'native')
$GraphicsThreading = 'default'
$arguments = & ([scriptblock]::Create('$PSScriptRoot = (Split-Path -Parent $wrapperPath); ' + $argumentText))
$index = [Array]::IndexOf([object[]]$arguments, '-ProjectileInstance')
Assert-True ($index -ge 0 -and $arguments[$index + 1] -ceq 'bashellisk-side-wave') 'native arguments carry the admitted instance'
Assert-True (@($arguments | Where-Object { $_ -ceq '-ProjectileCase' }).Count -eq 0) 'no case switch reaches the runner'
Assert-True (@($arguments | Where-Object { $_ -ceq '-force-gfx-st' }).Count -eq 0) 'wrapper never injects -force-gfx-st itself'
foreach ($switchName in '-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived','-ProjectileInstanceArena') {
    Assert-True (@($arguments | Where-Object { $_ -ceq $switchName }).Count -eq 1) "native arguments carry $switchName exactly once"
}
$authorization = @($runnerAst.EndBlock.Statements | Where-Object {
    $_ -is [Management.Automation.Language.IfStatementAst] -and
        $_.Clauses[0].Item1.Extent.Text -match '^\$(UserAuthorizedLive|SaveProtectionWaived)\b'
})
$runAuthorization = [scriptblock]::Create(($authorization.Extent.Text -join "`n"))
foreach ($launch in @(
    @{ game=$true; authorized=$true; isolation=$false; reject=$false },
    @{ game=$false; authorized=$true; isolation=$false; reject=$true },
    @{ game=$true; authorized=$false; isolation=$false; reject=$true },
    @{ game=$true; authorized=$true; isolation=$true; reject=$true }
)) {
    $LaunchGame = $launch.game
    $UserAuthorizedLive = $launch.authorized
    $SaveProtectionWaived = $true
    $IsolationOnly = $launch.isolation
    $threw = $false
    try { & $runAuthorization } catch { $threw = $true }
    Assert-True ($threw -eq $launch.reject) "runner authorization: launch=$LaunchGame authorized=$UserAuthorizedLive isolation=$IsolationOnly"
}

# --- 6. ProductPath manifest gate: an illegal product path must be rejected. ---
$manifestGates = @(Get-Gate $wrapperAst '\$manifest' 'source-bound private build manifest')
Assert-True ($manifestGates.Count -eq 2) 'wrapper has the manifest existence guard and the manifest comparison'
$runGuard = [scriptblock]::Create($manifestGates[0].Extent.Text)
$runManifest = [scriptblock]::Create($manifestGates[1].Extent.Text)
$manifestPath = [IO.Path]::Combine($env:SystemDrive, 'boundary\result.json')
$ProductPath = [IO.Path]::Combine($env:SystemDrive, 'boundary\EtgMultiplayerMod.dll')
$script:manifestPresent = $true
function Test-Path {
    [CmdletBinding()]
    param([Parameter(Position=0)][string]$LiteralPath, [string]$PathType)
    return $script:manifestPresent
}
$outputGates = @(Get-Gate $wrapperAst '\$Out\.StartsWith' 'Output must be a fresh build child')
Assert-True ($outputGates.Count -eq 1) 'wrapper has a fresh build child gate'
$runOutput = [scriptblock]::Create($outputGates[0].Extent.Text)
$build = 'C:\boundary\build\'
foreach ($pathCase in @(
    @{ path='C:\boundary\build\new'; exists=$false; reject=$false },
    @{ path='C:\boundary\build\existing'; exists=$true; reject=$true },
    @{ path='C:\boundary\build-other\outside'; exists=$false; reject=$true }
)) {
    $Out = $pathCase.path
    $script:manifestPresent = $pathCase.exists
    $threw = $false
    try { & $runOutput } catch { $threw = $true }
    Assert-True ($threw -eq $pathCase.reject) "wrapper output admission: $Out"
}
$script:manifestPresent = $false
$threw = $false
try { & $runGuard } catch { $threw = $true }
Assert-True $threw 'a product path without a private build manifest is rejected'
$script:manifestPresent = $true
$threw = $false
try { & $runGuard } catch { $threw = $true }
Assert-True (-not $threw) 'a present manifest passes the existence guard'
$receipt = @{ productSha256 = 'ABCD' }
$manifest = [pscustomobject]@{ ok = $true; stage = 'compiled'
    retained = [pscustomobject]@{ state = 'RETAINED'; path = $ProductPath; sha256 = 'ABCD' } }
$threw = $false
try { & $runManifest } catch { $threw = $true }
Assert-True (-not $threw) 'a source-bound retained manifest passes'
foreach ($illegal in @(
    @{ name = 'not-ok'; manifest = [pscustomobject]@{ ok = $false; stage = 'compiled'
        retained = [pscustomobject]@{ state = 'RETAINED'; path = $ProductPath; sha256 = 'ABCD' } } },
    @{ name = 'not-compiled'; manifest = [pscustomobject]@{ ok = $true; stage = 'restore'
        retained = [pscustomobject]@{ state = 'RETAINED'; path = $ProductPath; sha256 = 'ABCD' } } },
    @{ name = 'not-retained'; manifest = [pscustomobject]@{ ok = $true; stage = 'compiled'
        retained = [pscustomobject]@{ state = 'DISCARDED'; path = $ProductPath; sha256 = 'ABCD' } } },
    @{ name = 'different-path'; manifest = [pscustomobject]@{ ok = $true; stage = 'compiled'
        retained = [pscustomobject]@{ state = 'RETAINED'; path = [IO.Path]::Combine($env:SystemDrive, 'other\EtgMultiplayerMod.dll'); sha256 = 'ABCD' } } }
)) {
    $manifest = $illegal.manifest
    $threw = $false
    try { & $runManifest } catch { $threw = $true }
    Assert-True $threw "illegal ProductPath is rejected: $($illegal.name)"
}

# --- 7. Runner admission gate: unknown, unadmitted, mixed and single-peer launches are rejected. ---
$runnerGates = @(Get-Gate $runnerAst '^\s*\$ProjectileInstance\s*$' 'not admitted by its instance record')
Assert-True ($runnerGates.Count -eq 1) 'runner has exactly one instance admission gate'
$runRunnerGate = [scriptblock]::Create('$PSScriptRoot = (Split-Path -Parent $wrapperPath); ' + $runnerGates[0].Extent.Text)
function Reset-RunnerMode {
    $script:ProjectileInstance = 'bashellisk-side-wave'
    $script:ProjectileCase = $null
    $script:ProjectileMotionTrace = $false
    $script:ProjectileAllocationTrace = $false
    $script:Combat = $false
    $script:FullRun = $false
    $script:Round2 = $false
    $script:Response = $false
    $script:CombatResponse = $false
    $script:Tables = $false
    $script:PreplacedTables = $false
    $script:IsolationOnly = $false
    $script:PickupHotfix = $false
    $script:RecoveryCompletion = $false
    $script:RecoveryRestart = $false
    $script:RecoveryFault = 'None'
    $script:HostContinuationFault = $false
    $script:HostRestart = $false
    $script:HostRestartWorldMutation = $false
    $script:RelayRoot = $null
    $script:RoleCount = 2
    foreach ($parameter in $runnerAst.ParamBlock.Parameters) {
        $name = $parameter.Name.VariablePath.UserPath
        if ($name -in 'ProjectileActors','ProjectilePerActorAttacks','ProjectileStaggerSeconds','ProjectileClientMove') {
            $value = if ($parameter.DefaultValue) { $parameter.DefaultValue.SafeGetValue() } else { $false }
            Set-Variable -Scope Script -Name $name -Value $value
        }
    }
    $script:instanceFileExists = $true
    $script:runnerRecordJson = '{"schema":1,"issue_id":33,"native_entry":{"admitted":true}}'
}
function Test-Path {
    [CmdletBinding()]
    param([Parameter(Position=0)][string]$LiteralPath, [string]$PathType)
    return $script:instanceFileExists
}
function Get-Content {
    [CmdletBinding()]
    param([Parameter(Position=0)][string]$LiteralPath, [switch]$Raw)
    return $script:runnerRecordJson
}
Reset-RunnerMode
$threw = $false
try { & $runRunnerGate } catch { $threw = $true }
Assert-True (-not $threw) 'admitted instance with two roles passes the runner gate'
foreach ($rejection in @(
    @{ name = 'unknown-instance-file'; mode = { $script:instanceFileExists = $false } },
    @{ name = 'unadmitted-record'; mode = { $script:runnerRecordJson = '{"schema":1,"issue_id":33,"native_acceptance":["x"]}' } },
    @{ name = 'record-without-admission-flag'; mode = { $script:runnerRecordJson = '{"schema":1,"issue_id":33,"native_entry":{"admitted":false}}' } },
    @{ name = 'bad-schema'; mode = { $script:runnerRecordJson = '{"schema":2,"issue_id":33,"native_entry":{"admitted":true}}' } },
    @{ name = 'single-peer'; mode = { $script:RoleCount = 1 } },
    @{ name = 'three-peer'; mode = { $script:RoleCount = 3 } },
    @{ name = 'live-actors'; mode = { $script:ProjectileActors = 2 } },
    @{ name = 'live-attacks'; mode = { $script:ProjectilePerActorAttacks = 10 } },
    @{ name = 'live-stagger'; mode = { $script:ProjectileStaggerSeconds = 2.2 } },
    @{ name = 'live-movement'; mode = { $script:ProjectileClientMove = $true } },
    @{ name = 'mixed-with-case'; mode = { $script:ProjectileCase = 'enemy-ring' } },
    @{ name = 'mixed-with-motion-trace'; mode = { $script:ProjectileMotionTrace = $true } },
    @{ name = 'mixed-with-allocation-trace'; mode = { $script:ProjectileAllocationTrace = $true } },
    @{ name = 'mixed-with-combat'; mode = { $script:Combat = $true } },
    @{ name = 'mixed-with-fullrun'; mode = { $script:FullRun = $true } },
    @{ name = 'mixed-with-relay'; mode = { $script:RelayRoot = 'x' } },
    @{ name = 'mixed-with-recovery'; mode = { $script:RecoveryCompletion = $true } },
    @{ name = 'mixed-with-recovery-fault'; mode = { $script:RecoveryFault = 'HealthCallback' } },
    @{ name = 'mixed-with-host-restart'; mode = { $script:HostRestart = $true } },
    @{ name = 'traversal-id'; mode = { $script:ProjectileInstance = '..\..\evil' } },
    @{ name = 'uppercase-id'; mode = { $script:ProjectileInstance = 'Bashellisk-Side-Wave' } }
)) {
    Reset-RunnerMode
    & $rejection.mode
    $threw = $false
    try { & $runRunnerGate } catch { $threw = $true }
    Assert-True $threw "runner admission rejects: $($rejection.name)"
}

# --- 8. Static wiring (not native evidence): launch, inputs, compile list and cleanup binding. ---
$runnerLaunch = @($runnerAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$argsList' -and
        $node.Right.Extent.Text -match "'-etgm-projectile-instance'"
}, $true))
Assert-True ($runnerLaunch.Count -eq 1) 'static wiring: runner launch passes -etgm-projectile-instance'
Assert-True ($runnerLaunch[0].Right.Extent.Text -match '''-etgm-projectile-instance'',\s*\$ProjectileInstance\b') `
    'static wiring: the launch value comes from the parameter'
$copyList = @($runnerAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.ArrayLiteralAst] -and
        $node.Extent.Text -match "'RealPlayProjectileCaseDiagnostics\.cs'"
}, $true))
Assert-True ($copyList.Count -eq 1) 'static wiring: exactly one frozen probe source list exists'
Assert-True ($copyList[0].Extent.Text -match "'RealPlayProjectileInstance\.cs'") `
    'static wiring: the instance partial is frozen into the run inputs'
$compileCommand = @($runnerAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.CommandAst] -and
        $node.Extent.Text -match 'csc\.exe' -and $node.Extent.Text -match 'RealPlayProbe\.cs' -and
        $node.Extent.Text -match '-target:library'
}, $true))
Assert-True ($compileCommand.Count -eq 1) 'static wiring: exactly one probe compile command exists'
Assert-True ($compileCommand[0].Extent.Text -match 'RealPlayProjectileInstance\.cs') `
    'static wiring: the instance partial is compiled into the fixture'
Assert-True ($runnerAst.Extent.Text -match '''UnityEngine\.AnimationModule\.dll''') `
    'static wiring: the original IBulletManager Animation return type has its native assembly reference'
$runnerReceiptLiteral = @($runnerAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.HashtableAst] -and
        $node.Extent.Text -match 'projectileInstance\s*=' -and $node.Extent.Text -match 'projectileCase\s*='
}, $true))
Assert-True ($runnerReceiptLiteral.Count -eq 1) 'static wiring: the runner receipt binds the instance mode'
$cleanupBinding = @($cleanupAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$nativeEntry' -and $node.Right.Extent.Text -match 'projectileInstance'
}, $true))
Assert-True ($cleanupBinding.Count -eq 1) 'static wiring: the cleanup script accepts the instance entry'
$cleanupKeep = @($cleanupAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$keep' -and $node.Right.Extent.Text -match 'RealPlayProjectileInstance'
}, $true))
Assert-True ($cleanupKeep.Count -ge 1) 'static wiring: the cleanup keep rule retains the instance partial'
$probeText = [IO.File]::ReadAllText($probePath)
Assert-True ($probeText -match '(?m)^\s*projectileInstanceId = Arg\("-etgm-projectile-instance"\);') `
    'static wiring: the probe reads -etgm-projectile-instance'
Assert-True ($probeText -match 'Projectile case and projectile instance observation are separate entries') `
    'static wiring: the probe refuses a mixed case/instance launch'
Assert-True ($probeText -match '(?ms)^(?<indent>[ \t]*)if \(ProjectileInstanceMode\)\s*\{(?:(?!^\k<indent>\}).)*?\b(?:else\s+)?yield return ProjectileInstanceChecks\(\);') `
    'static wiring: the probe runs the instance branch'
Assert-True ($probeText -match 'ObserveProjectileInstanceFrame\(\);') 'static wiring: the probe samples instance frames per frame'
$fixtureText = [IO.File]::ReadAllText($fixturePath)
Assert-True ($fixtureText -match '"DestroyBullet"') 'static wiring: the fixture observes the real script Vanish path'
Assert-True ($fixtureText -match '"HandleBulletDestruction"') 'static wiring: the fixture observes the real native termination path'
Assert-True ($fixtureText -match 'bulletBank\.OnBulletSpawned \+= OnInstanceBulletSpawned') `
    'static wiring: the fixture holds the real bank bullets from OnBulletSpawned'
Assert-True ($fixtureText -match 'AddComponent<BulletScriptSource>\(\)' -and $fixtureText -match 'instanceSource\.Initialize\(\)') `
    'static wiring: the fixture initializes a real BulletScriptSource'
Assert-True ($fixtureText -notmatch 'new BulletScriptSelector') `
    'static wiring: the fixture never constructs a selector of its own'
Assert-True ($fixtureText -match 'AttackBehaviors') 'static wiring: the selector comes from the original AttackBehaviors'
Assert-True ($fixtureText -match 'InstanceSafetyMargin' -and $fixtureText -match 'DryRunInstanceScript') `
    'static wiring: the arena requirement is derived from a dry run of the original script'
Assert-True ($fixtureText -match 'ring <= 4' -and $fixtureText -match 'angle < 36' -and
    $fixtureText -match 'bool accepted = minimum >= instanceRequiredClearance && observerClearance >= 2f') `
    'static wiring: bounded lane selection requires both flight and observer clearance'
Assert-True ($fixtureText -match 'Field<IDictionary<int, SpeculativeRigidbody>>\("remoteTargetBodies"\)' -and
    $fixtureText -match 'if \(target == body\) return true') `
    'static wiring: only registered player target identities are excluded from the clearance query'
Assert-True ($fixtureText -match 'Barrier\("projectile-instance-lane-" \+ instanceLaneCandidate' -and
    $fixtureText -match 'projectile instance final arena clearance') `
    'static wiring: peers agree on the lane and recheck native clearance before firing'
Assert-True ($fixtureText -match 'new fsSerializer\(\)\.TrySerialize\(evidence, out serialized\)\.AssertSuccess\(\)' -and
    $fixtureText -match 'fsJsonPrinter\.PrettyJson\(serialized\)' -and
    $fixtureText -notmatch 'JsonUtility\.ToJson') `
    'static wiring: structured instance arrays use the game serializer with explicit failure'
$instanceRecord = [IO.File]::ReadAllText($instanceRecordPath) | ConvertFrom-Json
Assert-True ($instanceRecord.schema -eq 1 -and $instanceRecord.issue_id -eq 33 -and
    $instanceRecord.native_entry.issue_id -eq 33 -and $instanceRecord.native_entry.roles -eq 2 -and
    $instanceRecord.native_entry.bullets -eq 2 -and $instanceRecord.native_entry.mode_parameter -ceq '-ProjectileInstance') `
    'the single-instance record requests two peers and two bullets for the admitted issue'
Assert-True ($instanceRecord.native_entry.wrapper -ceq 'etg-test-lab/probes/test_bashellisk_side_wave_native.ps1' -and
    $instanceRecord.native_entry.runner -ceq 'etg-test-lab/probes/run_real_play_probe.ps1' -and
    $instanceRecord.native_entry.options_test -ceq 'etg-test-lab/offline/Gameplay/test_bashellisk_side_wave_native_options.ps1') `
    'the record names the actual wrapper, runner and options entry'
Assert-True ($instanceRecord.native_entry.admitted -eq $true -and
    $instanceRecord.native_entry.status -cin @('not_run','fail','review_required','pass') -and
    $instanceRecord.native_entry.status -ceq $instanceRecord.native_status) `
    'static wiring: the instance entry and recorded native status agree'

# --- 9. Fix-round wiring: original-assembly selector, tick0, real clearance, spawn identity, A/B ID set. ---
Assert-True ($fixtureText -match 'candidate\.CreateInstance\(\) as Script') `
    'static wiring: the selector type resolves through the original selector'
Assert-True ($fixtureText -notmatch 'Type\.GetType\(candidate\.scriptTypeName\)') `
    'static wiring: no probe-context Type.GetType decides whether the script exists'
Assert-True ($fixtureText -match 'PhysicsEngine\.Instance\.Raycast' -and $fixtureText -match 'CollisionLayer\.Projectile' `
    -and $fixtureText -match 'RaycastResult\.Pool\.Free\(ref hit\)' -and $fixtureText -notmatch 'Physics2D') `
    'static wiring: clearance uses the native projectile layer and releases pooled hits'
Assert-True ($fixtureText -match 'speeds\.Add\(live\[0\]\.Speed\)' -and
    $fixtureText -match 'instanceDrySpeeds\[tickValue\]' -and $fixtureText -match 'instanceInitialTick\[i\] == 0') `
    'static wiring: tick zero is retained and checked against the real dry initial state'
Assert-True ($fixtureText -match 'instanceInitialSpeed\.Add\(bullet\.Speed\)' -and
    $fixtureText -match 'instancePrefabNames\.Add\(projectile\.name\)') `
    'static wiring: bullet identity and initial speed are snapshotted at spawn'
Assert-True ($fixtureText -match 'InstanceRefreshWorldIds\(\)' -and $fixtureText -match 'hostProjectileIds') `
    'static wiring: world IDs are refetched from the real host registry'
Assert-True ($fixtureText -match 'Stopwatch\.GetTimestamp\(\)' -and $fixtureText -match 'Stopwatch\.Frequency' `
    -and $fixtureText -notmatch 'instanceWatch\.Restart|instanceWatch\.ElapsedTicks') `
    'static wiring: frames and callback events use the shared monotonic clock without per-peer resets'
Assert-True ($fixtureText -match 'execution per run, not per peer') `
    'static wiring: the boundary text does not claim one original execution per peer'
$wrapperText = $wrapperAst.Extent.Text
Assert-True ($wrapperText -match 'Assert-NativePeerIdentity' -and $wrapperText -match 'Compare-Object') `
    'static wiring: the wrapper compares the A and B world ID sets'
Assert-True ($wrapperText -match 'peerIdMatch') 'static wiring: the receipt records the peer ID match'
$cleanupBranch = @($cleanupAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$nativeKind' -and $node.Right.Extent.Text.Trim() -ceq "'Instance'"
}, $true))
Assert-True ($cleanupBranch.Count -eq 1) 'static wiring: cleanup attributes the instance branch explicitly'

# --- 10. Execute the actual peer identity function with in-memory file boundaries. ---
$peerFunctions = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.FunctionDefinitionAst] -and
        $node.Name -ceq 'Assert-NativePeerIdentity'
}, $true))
Assert-True ($peerFunctions.Count -eq 1) 'the real peer identity function exists once'
. ([scriptblock]::Create($peerFunctions[0].Extent.Text))
function Get-Content {
    [CmdletBinding()]
    param([Parameter(Position=0)][string]$LiteralPath, [switch]$Raw)
    if ($LiteralPath.EndsWith('A\projectile-instance.json')) {
        if ($script:missingHost) { throw 'Missing host evidence' }
        return $script:hostRecord | ConvertTo-Json -Depth 5 -Compress
    }
    if ($LiteralPath.EndsWith('B\projectile-instance.json')) {
        if ($script:missingClient) { throw 'Missing client evidence' }
        return $script:clientRecord | ConvertTo-Json -Depth 5 -Compress
    }
    throw "Unexpected evidence read: $LiteralPath"
}
foreach ($peerCase in @(
    @{ name='same-ids'; reject=$false; mutate={} },
    @{ name='reordered-ids'; reject=$false; mutate={ $script:clientRecord.replicas = @(@{worldId=8},@{worldId=7}) } },
    @{ name='unsigned-ids'; reject=$false; mutate={
        $script:hostRecord.bullets = @(@{worldId=7},@{worldId=4294967295})
        $script:clientRecord.replicas = @(@{worldId=4294967295},@{worldId=7})
    } },
    @{ name='different-ids'; reject=$true; mutate={ $script:clientRecord.replicas[1].worldId=9 } },
    @{ name='zero-id'; reject=$true; mutate={
        $script:hostRecord.bullets[0].worldId=0
        $script:clientRecord.replicas[0].worldId=0
    } },
    @{ name='duplicate-id'; reject=$true; mutate={ $script:clientRecord.replicas[1].worldId=7 } },
    @{ name='extra-duplicate'; reject=$true; mutate={ $script:clientRecord.replicas += @{worldId=7} } },
    @{ name='wrong-role'; reject=$true; mutate={ $script:clientRecord.role='A' } },
    @{ name='wrong-instance'; reject=$true; mutate={ $script:clientRecord.instanceId='other' } },
    @{ name='wrong-issue'; reject=$true; mutate={ $script:hostRecord.issue=25 } },
    @{ name='wrong-schema'; reject=$true; mutate={ $script:hostRecord.schema=0 } },
    @{ name='missing-host'; reject=$true; mutate={ $script:missingHost=$true } },
    @{ name='missing-client'; reject=$true; mutate={ $script:missingClient=$true } },
    @{ name='missing-id-list'; reject=$true; mutate={ $script:clientRecord.Remove('replicas') } },
    @{ name='missing-host-id-list'; reject=$true; mutate={ $script:hostRecord.Remove('bullets') } },
    @{ name='null-id-list'; reject=$true; mutate={ $script:clientRecord.replicas=$null } },
    @{ name='empty-id-list'; reject=$true; mutate={ $script:hostRecord.bullets=@() } },
    @{ name='missing-checks'; reject=$true; mutate={ $script:hostRecord.Remove('checks') } },
    @{ name='empty-checks'; reject=$true; mutate={ $script:clientRecord.checks=@() } },
    @{ name='failed-check'; reject=$true; mutate={ $script:clientRecord.checks[0].passed=$false } },
    @{ name='missing-check-outcome'; reject=$true; mutate={ $script:hostRecord.checks[0].Remove('passed') } }
)) {
    $script:hostRecord = @{schema=1;instanceId='bashellisk-side-wave';role='A';issue=33
        bullets=@(@{worldId=7},@{worldId=8});checks=@(@{passed=$true})}
    $script:clientRecord = @{schema=1;instanceId='bashellisk-side-wave';role='B';issue=33
        replicas=@(@{worldId=7},@{worldId=8});checks=@(@{passed=$true})}
    $script:missingHost = $false
    $script:missingClient = $false
    & $peerCase.mutate
    $peerReceipt = [ordered]@{status='NATIVE_OBSERVED_REVIEW_REQUIRED';peerIdMatch=$false}
    $threw = $false
    try {
        Assert-NativePeerIdentity -Native 'native' -Instance 'bashellisk-side-wave' -Issue 33 -Receipt $peerReceipt
    } catch { $threw = $true }
    Assert-True ($threw -eq $peerCase.reject) "real peer function admission: $($peerCase.name)"
    Assert-True ($peerReceipt.peerIdMatch -eq (-not $peerCase.reject)) "real peer receipt match: $($peerCase.name)"
    $expectedStatus = if ($peerCase.reject) { 'FAIL_PEER_IDENTITY' } else { 'NATIVE_OBSERVED_REVIEW_REQUIRED' }
    Assert-True ($peerReceipt.status -ceq $expectedStatus) "real peer receipt status: $($peerCase.name)"
}

$freezeBlocks = @(Get-Gate $runnerAst '^\s*\$ProjectileInstance\s*$' 'Copy-Item -LiteralPath \$instancePath')
Assert-True ($freezeBlocks.Count -eq 1) 'runner has exactly one instance input freeze block'
$freeze = [scriptblock]::Create($freezeBlocks[0].Extent.Text)
function Copy-Item {
    param([string]$LiteralPath, [string]$Destination)
    $script:copiedInstance = @{ source=$LiteralPath; destination=$Destination }
}
function Get-Content {
    param([string]$LiteralPath, [switch]$Raw)
    if ($LiteralPath -cne $script:copiedInstance.destination) { throw 'Runner did not read the frozen record.' }
    return '{"schema":1,"issue_id":33,"native_entry":{"admitted":true}}'
}
$ProjectileInstance = 'bashellisk-side-wave'
$instancePath = 'source\bashellisk-side-wave.json'
$inputs = 'inputs'
$script:copiedInstance = $null
$instanceCase = $null
. $freeze
Assert-True ($script:copiedInstance.source -ceq $instancePath -and
    $script:copiedInstance.destination -ceq 'inputs\projectile-instance.json' -and
    $instanceCase.issue_id -eq 33 -and $instanceCase.native_entry.admitted) 'runner copies and reads the admitted record from its inputs'
$keepBlock = [scriptblock]::Create($cleanupKeep[0].Extent.Text + '; $keep')
foreach ($pathCase in @(
    @{path='inputs\projectile-instance.json';keep=$true},
    @{path='inputs\RealPlayProjectileInstance.cs';keep=$true},
    @{path='inputs\RealPlayProjectileInstanceArena.cs';keep=$true},
    @{path='inputs\EtgMultiplayerMod.dll';keep=$false}
)) {
    $relative = $pathCase.path
    $keep = $false
    Assert-True ((& $keepBlock) -eq $pathCase.keep) "real cleanup input rule: $relative"
}
Assert-True ($runnerReceiptLiteral[0].Extent.Text -match 'projectileInstanceFrozenCase=.*\$instanceFrozenPath') `
    'static wiring: receipt retains the frozen input path'

Write-Output "PROJECTILE-INSTANCE-OPTIONS checks=$($script:checks) failures=0 fileWrites=0 childProcesses=0"
