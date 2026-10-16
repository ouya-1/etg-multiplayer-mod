#requires -Version 7.0
# g190（关联 Gitea #25 / 主线 #23）纯净内存回归：把重压力弹幕用例接到已有确定性原生场地的选项与准入。
#
# 覆盖范围（全部离线，不启动游戏、不部署、不改产品、不写任何文件、不起子进程）：
#   ① wrapper（tests/test_projectile_case.ps1）的真实参数块与两个准入门：FixtureArena 默认为关、
#      仅 Native、仅 enemy-ring；真实 $arguments 数组 + 真实追加语句被执行，证明选项真的沿参数
#      传到 runner（旧默认逐 token 不变）；
#   ② runner（tests/run_real_play_probe.ps1）的真实开关、真实准入门和真实 argv 语句被执行：
#      仅 enemy-ring 接纳，且该语句确实位于 ProjectileCase 块内、位于创建输出目录之前；
#   ③ 真实被改方法（tests/RealPlayProjectileInstanceArena.cs 计划半区，-define:ETGM_ARENA_PLAN_ONLY
#      编译进内存后**真运行**）：enemy-ring 只作为 case 被接纳、不能冒充具名实例，请求场地未成立时
#      用例房间判定必须拒绝（不静默回落到自然房），自然房旧规则不变；
#   ④ wrapper 真实场地判据（从真实脚本按 AST 抽出的 if 门）被执行：请求与证据不一致、双端未自证或
#      身份不一致都必须判红；
#   ⑤ 负控（fail-first）：把接线去掉后重编译/重抽取，上面同一批断言必须真的红。
#
# 边界（必须保留）：本脚本的 PASS 只代表离线参数、门与计划判定一致，不代表 Unity 生成了场地、
# 不代表原生弹幕运动/性能通过，也不代表 #25 关闭；这些仍需两端真实原生运行（由主协调执行）。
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
            $node.Clauses.Count -eq 1 -and $node.Extent.Text -match '\bthrow\b' -and
            $node.Clauses[0].Item1.Extent.Text -match $ConditionPattern -and
            $node.Extent.Text -match $BodyPattern
    }, $true) | Sort-Object { $_.Extent.StartOffset })
}
function CountOf([string]$Text, [string]$Needle) {
    if ([string]::IsNullOrEmpty($Text) -or [string]::IsNullOrEmpty($Needle)) { return 0 }
    $count = 0
    $at = 0
    while (($at = $Text.IndexOf($Needle, $at, [StringComparison]::Ordinal)) -ge 0) { $count++; $at += $Needle.Length }
    return $count
}

$testsRoot = $PSScriptRoot
$wrapperPath = Join-Path $testsRoot 'test_projectile_case.ps1'
$runnerPath = Join-Path $testsRoot 'run_real_play_probe.ps1'
$probePath = Join-Path $testsRoot 'RealPlayProbe.cs'
$casesPath = Join-Path $testsRoot 'RealPlayProjectileCases.cs'
$arenaPath = Join-Path $testsRoot 'RealPlayProjectileInstanceArena.cs'
$catalogPath = Join-Path $testsRoot 'projectile-cases.json'
foreach ($required in @($wrapperPath, $runnerPath, $probePath, $casesPath, $arenaPath, $catalogPath)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Missing entry file: $required" }
}
$wrapperAst = Get-Parsed $wrapperPath
$runnerAst = Get-Parsed $runnerPath
$wrapperText = [IO.File]::ReadAllText($wrapperPath)
$runnerText = [IO.File]::ReadAllText($runnerPath)
$probeText = [IO.File]::ReadAllText($probePath)
$casesText = [IO.File]::ReadAllText($casesPath)
$arenaText = [IO.File]::ReadAllText($arenaPath)
Assert-True ($null -ne $wrapperAst -and $null -ne $runnerAst) 'the two real scripts parse'

# --- 1. Wrapper parameter surface: one explicit, default-off, non-value arena switch. -------------
$parameters = $wrapperAst.ParamBlock.Parameters
$fixtureParam = @($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'FixtureArena' })
Assert-True ($fixtureParam.Count -eq 1) 'wrapper declares exactly one FixtureArena parameter'
Assert-True ($fixtureParam[0].StaticType.Name -ceq 'SwitchParameter') 'FixtureArena is a switch, so no value can be smuggled into it'
Assert-True ($null -eq $fixtureParam[0].DefaultValue) 'FixtureArena carries no default; the arena is never requested implicitly'
$modeParam = @($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'Mode' })[0]
$modeSet = @($modeParam.Attributes | Where-Object { $_.TypeName.Name -ceq 'ValidateSet' } |
    ForEach-Object { $_.PositionalArguments | ForEach-Object { $_.Value } })
Assert-True (($modeSet -join ',') -ceq 'Offline,Native') 'Mode still admits exactly Offline,Native'
$realParams = [scriptblock]::Create(
    $wrapperAst.ParamBlock.Extent.Text + "`nprocess { @{ Case = `$Case; Mode = `$Mode; FixtureArena = [bool]`$FixtureArena } }")
$bound = & $realParams -Case 'enemy-ring' -Mode 'Native' -FixtureArena
Assert-True ($bound.FixtureArena -eq $true -and $bound.Case -ceq 'enemy-ring' -and $bound.Mode -ceq 'Native') `
    'the real parameter block binds -FixtureArena with the admitted case and mode'
$bound = & $realParams -Case 'enemy-ring' -Mode 'Native'
Assert-True ($bound.FixtureArena -eq $false) 'the real parameter block defaults the arena request off'
$bound = & $realParams -Case 'enemy-ring' -Mode 'Native' -FixtureArena:$false
Assert-True ($bound.FixtureArena -eq $false) 'an explicitly false switch stays off'
$rejected = $false
try { $null = & $realParams -Case 'enemy-ring' -Mode 'Nativ' } catch { $rejected = $true }
Assert-True $rejected 'an unknown mode is rejected by binding, so no request reaches a partial gate'

# --- 2. Wrapper admission gates, executed from the real script text. -----------------------------
$nativeGates = @(Get-Gate $wrapperAst '\$FixtureArena' 'Native-only')
$caseGates = @(Get-Gate $wrapperAst '\$FixtureArena.*\$selected' 'enemy-ring')
Assert-True ($nativeGates.Count -eq 1) 'wrapper has exactly one FixtureArena native-only gate'
Assert-True ($caseGates.Count -eq 1) 'wrapper has exactly one FixtureArena case-admission gate'
$runNativeGate = [scriptblock]::Create($nativeGates[0].Extent.Text)
$runCaseGate = [scriptblock]::Create($caseGates[0].Extent.Text)
$catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json
$caseIds = @($catalog.cases | ForEach-Object id)
Assert-True ($caseIds -contains 'enemy-ring' -and $caseIds -contains 'enemy-scripted' -and
    $caseIds -contains 'teammate-straight') `
    'the real case catalog still carries the two admitted case ids and the neighbouring case id'
foreach ($admission in @(
    @{ name = 'enemy-ring-native'; case = 'enemy-ring'; mode = 'Native'; arena = $true; admit = $true },
    @{ name = 'enemy-ring-native-no-arena'; case = 'enemy-ring'; mode = 'Native'; arena = $false; admit = $true },
    @{ name = 'teammate-straight-native'; case = 'teammate-straight'; mode = 'Native'; arena = $true; admit = $true },
    @{ name = 'teammate-straight-native-no-arena'; case = 'teammate-straight'; mode = 'Native'; arena = $false; admit = $true },
    @{ name = 'other-case-native'; case = 'enemy-scripted'; mode = 'Native'; arena = $true; admit = $false },
    @{ name = 'aria-case-native'; case = 'enemy-ring2'; mode = 'Native'; arena = $true; admit = $false },
    @{ name = 'teammate-aria-case-native'; case = 'teammate-straight2'; mode = 'Native'; arena = $true; admit = $false },
    @{ name = 'uppercase-case-native'; case = 'Enemy-Ring'; mode = 'Native'; arena = $true; admit = $false },
    @{ name = 'teammate-uppercase-case-native'; case = 'Teammate-Straight'; mode = 'Native'; arena = $true; admit = $false },
    @{ name = 'instance-id-in-the-case-slot'; case = 'bashellisk-side-wave'; mode = 'Native'; arena = $true; admit = $false },
    @{ name = 'enemy-ring-offline'; case = 'enemy-ring'; mode = 'Offline'; arena = $true; admit = $false },
    @{ name = 'teammate-straight-offline'; case = 'teammate-straight'; mode = 'Offline'; arena = $true; admit = $false },
    @{ name = 'other-case-offline'; case = 'enemy-scripted'; mode = 'Offline'; arena = $true; admit = $false }
)) {
    $FixtureArena = $admission.arena
    $Mode = $admission.mode
    $selected = [pscustomobject]@{ id = $admission.case; issue = 25 }
    $threw = $false
    try { & $runNativeGate; & $runCaseGate } catch { $threw = $true }
    Assert-True ($threw -eq (-not $admission.admit)) "wrapper arena admission $($admission.name): admitted=$($admission.admit)"
}
$gateIndex = $wrapperText.IndexOf($caseGates[0].Extent.Text, [StringComparison]::Ordinal)
$outCreateIndex = $wrapperText.IndexOf('$null = New-Item -ItemType Directory -Path $Out', [StringComparison]::Ordinal)
Assert-True ($gateIndex -ge 0 -and $outCreateIndex -gt $gateIndex) `
    'the case-admission gate runs before any output directory is created'

# --- 3. Wrapper Native argument forwarding: real literal + real statement, old default kept. ------
$argumentLiterals = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$arguments' -and $node.Right.Extent.Text.TrimStart().StartsWith('@(')
}, $true))
Assert-True ($argumentLiterals.Count -eq 1) 'wrapper has one Native $arguments array literal'
$arenaAppends = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and
        $node.Clauses[0].Item1.Extent.Text -match '\$FixtureArena' -and
        $node.Extent.Text -match '-ProjectileCaseArena'
}, $true))
Assert-True ($arenaAppends.Count -eq 1) 'wrapper forwards the arena request through exactly one statement'
$argumentText = $argumentLiterals[0].Right.Extent.Text
$appendText = $arenaAppends[0].Extent.Text
Assert-True ($appendText -match '\$arguments\s*\+=\s*''-ProjectileCaseArena''') `
    'the forwarded token is the runner switch -ProjectileCaseArena'
$ProductPath = [IO.Path]::Combine($env:SystemDrive, 'boundary\product\EtgMultiplayerMod.dll')
$Case = 'enemy-ring'
$Count = 512
$Seconds = 15
$native = [IO.Path]::Combine($env:SystemDrive, 'boundary\out\native')
$GraphicsThreading = 'default'
$WaveMode = 'script-overlap'
$PacketObservationCapacity = 8192
$runArguments = [scriptblock]::Create(
    '$PSScriptRoot = $testsRoot; $arguments = ' + $argumentText + "`n" + $appendText + "`n`$arguments")
$FixtureArena = $false
$offArguments = @(& $runArguments | Where-Object { $null -ne $_ })
$FixtureArena = $true
$onArguments = @(& $runArguments | Where-Object { $null -ne $_ })
Assert-True (@($offArguments | Where-Object { $_ -ceq '-ProjectileCaseArena' }).Count -eq 0) `
    'with the switch off the runner is invoked without the arena switch (old default)'
Assert-True (@($offArguments | Where-Object { $_ -ceq '-ProjectileInstanceArena' }).Count -eq 0 -and
    @($offArguments | Where-Object { $_ -ceq '-ProjectileInstance' }).Count -eq 0) `
    'the case launch never borrows the instance entry switch'
Assert-True (@($onArguments | Where-Object { $_ -ceq '-ProjectileCaseArena' }).Count -eq 1) `
    'with the switch on the runner receives exactly one arena switch'
$difference = @(Compare-Object -ReferenceObject $offArguments -DifferenceObject $onArguments)
Assert-True ($difference.Count -eq 1 -and $difference[0].InputObject -ceq '-ProjectileCaseArena') `
    'the switch changes exactly one argument and nothing else in the runner invocation'
Assert-True (@($offArguments | Where-Object { $_ -ceq '-ProjectileCase' }).Count -eq 1 -and
    @($offArguments | Where-Object { $_ -ceq 'enemy-ring' }).Count -ge 1) `
    'the admitted case still reaches the runner through -ProjectileCase'

# --- 4. Runner: switch, admission gate, argv statement and receipt, all executed for real. --------
$caseArenaSwitch = @($runnerAst.ParamBlock.Parameters | Where-Object {
    $_.Name.VariablePath.UserPath -ceq 'ProjectileCaseArena' -and $_.StaticType.Name -ceq 'SwitchParameter' })
Assert-True ($caseArenaSwitch.Count -eq 1 -and $null -eq $caseArenaSwitch[0].DefaultValue) `
    'runner declares one ProjectileCaseArena switch with no default'
$runnerGates = @(Get-Gate $runnerAst '^\s*\$ProjectileCaseArena\s' 'enemy-ring')
Assert-True ($runnerGates.Count -eq 1) 'runner has exactly one ProjectileCaseArena admission gate'
$runRunnerGate = [scriptblock]::Create('$PSScriptRoot = $testsRoot; ' + $runnerGates[0].Extent.Text)
foreach ($admission in @(
    @{ name = 'enemy-ring'; case = 'enemy-ring'; arena = $true; admit = $true },
    @{ name = 'enemy-ring-no-arena'; case = 'enemy-ring'; arena = $false; admit = $true },
    @{ name = 'teammate-straight'; case = 'teammate-straight'; arena = $true; admit = $true },
    @{ name = 'teammate-straight-no-arena'; case = 'teammate-straight'; arena = $false; admit = $true },
    @{ name = 'other-case'; case = 'enemy-scripted'; arena = $true; admit = $false },
    @{ name = 'teammate-aria-case'; case = 'teammate-straight2'; arena = $true; admit = $false },
    @{ name = 'uppercase-case'; case = 'Enemy-Ring'; arena = $true; admit = $false },
    @{ name = 'no-case'; case = $null; arena = $true; admit = $false }
)) {
    $script:ProjectileCase = $admission.case
    $script:ProjectileCaseArena = $admission.arena
    $threw = $false
    try { & $runRunnerGate } catch { $threw = $true }
    Assert-True ($threw -eq (-not $admission.admit)) "runner arena admission $($admission.name): admitted=$($admission.admit)"
}
$runGateIndex = $runnerText.IndexOf($runnerGates[0].Extent.Text, [StringComparison]::Ordinal)
$runCreateIndex = $runnerText.IndexOf('$null = New-Item -ItemType Directory -Path $run', [StringComparison]::Ordinal)
Assert-True ($runGateIndex -ge 0 -and $runCreateIndex -gt $runGateIndex) `
    'the runner arena gate runs before any output directory is created'
$runnerAppends = @($runnerAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and
        $node.Clauses[0].Item1.Extent.Text -match '^\s*\$ProjectileCaseArena\s*$' -and
        $node.Extent.Text -match "'-etgm-projectile-arena','true'"
}, $true))
Assert-True ($runnerAppends.Count -eq 1) 'runner forwards the product arena argument through exactly one statement'
$caseBlockFound = $false
$runnerNode = $runnerAppends[0].Parent
while ($null -ne $runnerNode) {
    if ($runnerNode -is [Management.Automation.Language.IfStatementAst] -and
        $runnerNode.Clauses[0].Item1.Extent.Text -match '^\s*\$ProjectileCase\s*$') { $caseBlockFound = $true; break }
    $runnerNode = $runnerNode.Parent
}
Assert-True $caseBlockFound 'the forwarded arena argument sits inside the case argument block, not the instance block'
$runRunnerAppend = [scriptblock]::Create($runnerAppends[0].Extent.Text)
$argsList = @('--doorstop-enable','true')
$ProjectileCaseArena = $false
. $runRunnerAppend
Assert-True (@($argsList | Where-Object { $_ -ceq '-etgm-projectile-arena' }).Count -eq 0) `
    'with the runner switch off the product launches without the arena argument (old default)'
$argsList = @('--doorstop-enable','true')
$ProjectileCaseArena = $true
. $runRunnerAppend
Assert-True ($argsList.Count -eq 4 -and $argsList[2] -ceq '-etgm-projectile-arena' -and $argsList[3] -ceq 'true') `
    'with the runner switch on the product receives exactly -etgm-projectile-arena true'
Assert-True ((CountOf $runnerText "if (`$ProjectileInstanceArena) { `$argsList += @('-etgm-projectile-arena','true') }") -eq 1) `
    'the #33/#36 instance entry keeps its own arena argument statement unchanged'
Assert-True ($runnerText.IndexOf('projectileCaseArena=[bool]$ProjectileCaseArena;', [StringComparison]::Ordinal) -ge 0) `
    'the runner receipt records whether the case arena was requested'
Assert-True ($runnerText.IndexOf('projectileInstanceArena=[bool]$ProjectileInstanceArena;', [StringComparison]::Ordinal) -ge 0) `
    'the runner receipt still records the instance arena request'

# --- 5. Static wiring (not native evidence): probe boundary, arena gate and driver venue checks. ---
function Test-ProbeArenaCaseWiring([string]$Text) {
    return (CountOf $Text 'projectileCaseName = Arg(ProjectileInstanceArenaPlan.CaseArgument);') -eq 1 -and
        (CountOf $Text '&& !ProjectileInstanceArenaPlan.AdmitsRequest(projectileArenaArgument, projectileInstanceId, projectileCaseName)') -eq 1 -and
        (CountOf $Text '!ProjectileInstanceArena.Request(projectileArenaArgument, projectileInstanceId, new Action<string>(Log))') -eq 1 -and
        (CountOf $Text 'The deterministic fixture arena is admitted only for instance ''') -eq 1
}
function Test-ArenaCaseWiring([string]$Text) {
    return (CountOf $Text 'public const string CaseArgument = "-etgm-projectile-case";') -eq 1 -and
        (CountOf $Text 'public static bool AdmitsLaunchRequest(string value, string instanceId, string[] arguments)') -eq 1 -and
        (CountOf $Text 'return AdmitsRequest(value, instanceId, CaseArgumentValue(arguments));') -eq 1 -and
        (CountOf $Text 'public static bool Request(string value, string instanceId, Action<string> log)') -eq 1 -and
        (CountOf $Text 'if (!ProjectileInstanceArenaPlan.AdmitsLaunchRequest(value, instanceId, launchArguments))') -eq 1
}
function Test-CaseDriverArenaWiring([string]$Text) {
    return (CountOf $Text 'caseArenaRequested = ProjectileInstanceArena.Enabled;') -eq 1 -and
        (CountOf $Text 'caseArenaValidated = ProjectileInstanceArena.Validate(room, out arenaProblem,') -eq 1 -and
        (CountOf $Text 'ProjectileInstanceArenaPlan.CaseRoomAccepted(caseArenaRequested,') -eq 1 -and
        (CountOf $Text 'caseArenaRoomName = room.GetRoomName();') -eq 1 -and
        (CountOf $Text 'arenaRequested = arenaRequested, arenaValidated = arenaValidated') -ge 1 -and
        # g193: the venue facts and the entry's own boundary text reach the writer through the one
        # forwarding path (two declarations: the writer's own parameter and the case-level forwarder).
        (CountOf $Text 'caseArenaIdentity, caseArenaProblem, caseArenaRoomName, caseArenaRoomIndex, caseArenaPrototypeIndex,') -eq 1 -and
        (CountOf $Text 'string caseBoundary = null') -eq 2
}
Assert-True (Test-ProbeArenaCaseWiring $probeText) 'static wiring: the probe reads the one case key and admits the case entry at its boundary'
Assert-True (Test-ArenaCaseWiring $arenaText) 'static wiring: the arena install gate admits the launch case without widening the frozen request signature'
Assert-True (Test-CaseDriverArenaWiring $casesText) 'static wiring: the case driver validates the arena room and publishes the venue facts'
Assert-True ((CountOf $probeText 'Environment.Exit(86);') -ge 2 -and
    (CountOf $casesText '" problem=" + caseArenaProblem') -eq 1) `
    'static wiring: a refused arena still exits and a failed identity is logged with its reason'
Assert-True (((CountOf $casesText 'private void WriteProjectileCaseEvidence(string status, string name, int count, int issue,') -eq 1) -and
    ((CountOf $casesText 'WriteProjectileCaseEvidence(status, name, count, issue, caseArenaRequested, caseArenaValidated,') -eq 1)) `
    'static wiring: the venue facts reach the real evidence writer through one forwarding path'
Assert-True ((CountOf $wrapperText 'requestedFixtureArena=[bool]$FixtureArena') -eq 1 -and
    (CountOf $wrapperText 'actualArena=$null') -eq 1 -and
    (CountOf $wrapperText 'arenaEvidenceByRole=$null') -eq 1) `
    'static wiring: the wrapper receipt starts with the request and an unproven actual venue'
Assert-True ((CountOf $wrapperText 'FAIL_ARENA_VENUE') -eq 3) `
    'static wiring: exactly three venue failures exist (mismatch, unproven arena, missing evidence)'

# --- 6. Wrapper venue enforcement, executed from the real script text. ---------------------------
$mismatchGates = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and $node.ElseClause -eq $null -and
        $node.Clauses.Count -eq 1 -and $node.Extent.Text -match 'FAIL_ARENA_VENUE' -and
        $node.Clauses[0].Item1.Extent.Text -match '\$arenaRecords\s*\|' -and
        $node.Clauses[0].Item1.Extent.Text -match 'requested -ne'
}, $true))
Assert-True ($mismatchGates.Count -eq 1) 'the wrapper owns exactly one request-vs-evidence gate'
$proofGates = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and $node.ElseClause -eq $null -and
        $node.Clauses.Count -eq 1 -and $node.Extent.Text -match 'FAIL_ARENA_VENUE' -and
        $node.Clauses[0].Item1.Extent.Text -match '\-not \$_\.validated'
}, $true))
Assert-True ($proofGates.Count -eq 1) 'the wrapper owns exactly one arena-proof gate'
$runMismatchGate = [scriptblock]::Create($mismatchGates[0].Extent.Text)
$runProofGate = [scriptblock]::Create($proofGates[0].Extent.Text)
function New-ArenaRecord([string]$Peer, [bool]$Requested, [bool]$Validated, [string]$Identity, [string]$Room) {
    return [ordered]@{ peer = $Peer; requested = $Requested; validated = $Validated; identity = $Identity
        problem = $null; roomName = $Room; roomIndex = 1; prototypeIndex = 0 }
}
$fixtureIdentity = 'T00ARENA33 guid=etgm-arena33-g138-77c98dcc6f820dcc roomId=1900348985 40x30 category=ENTRANCE'
$naturalIdentity = $null
foreach ($venue in @(
    @{ name = 'arena-proven'; request = $true; evidenceRequested = $true; identities = @($fixtureIdentity, $fixtureIdentity)
       validated = @($true, $true); reject = $false },
    @{ name = 'natural-default'; request = $false; evidenceRequested = $false; identities = @($naturalIdentity, $naturalIdentity)
       validated = @($false, $false); reject = $false },
    @{ name = 'arena-request-evidence-natural'; request = $true; evidenceRequested = $false
       identities = @($naturalIdentity, $naturalIdentity); validated = @($false, $false); reject = $true },
    @{ name = 'natural-request-evidence-arena'; request = $false; evidenceRequested = $true
       identities = @($fixtureIdentity, $fixtureIdentity); validated = @($true, $true); reject = $true },
    @{ name = 'arena-half-proven'; request = $true; evidenceRequested = $true
       identities = @($fixtureIdentity, $fixtureIdentity); validated = @($true, $false); reject = $true },
    @{ name = 'arena-identities-differ'; request = $true; evidenceRequested = $true
       identities = @($fixtureIdentity, 'T00ARENA33 other'); validated = @($true, $true); reject = $true },
    @{ name = 'arena-nameless'; request = $true; evidenceRequested = $true
       identities = @($fixtureIdentity, ''); validated = @($true, $true); reject = $true }
)) {
    $arenaRecords = @(
        (New-ArenaRecord 'A' $venue.evidenceRequested $venue.validated[0] $venue.identities[0] 'Room A'),
        (New-ArenaRecord 'B' $venue.evidenceRequested $venue.validated[1] $venue.identities[1] 'Room B'))
    $identities = @($arenaRecords | ForEach-Object { $_.identity } | Sort-Object -Unique)
    $FixtureArena = $venue.request
    $receipt = @{ status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'; childExit = 0 }
    $threw = $false
    try { . $runMismatchGate; . $runProofGate } catch { $threw = $true }
    Assert-True ($threw -eq $venue.reject) "wrapper venue enforcement $($venue.name): rejected=$($venue.reject)"
    if ($venue.reject) {
        Assert-True ($receipt.status -ceq 'FAIL_ARENA_VENUE') "wrapper venue enforcement $($venue.name): receipt status"
    }
    else {
        Assert-True ($receipt.status -ceq 'NATIVE_OBSERVED_REVIEW_REQUIRED') "wrapper venue enforcement $($venue.name): status untouched"
    }
}
$missingEvidence = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and $node.Clauses.Count -eq 2 -and
        $node.Extent.Text -match 'FAIL_ARENA_VENUE' -and
        $node.Clauses[0].Item1.Extent.Text -match '\$evidence\.Count' -and
        $node.Clauses[1].Item1.Extent.Text -match 'childExit'
}, $true))
Assert-True ($missingEvidence.Count -eq 1) 'the missing-evidence venue failure is the evidence-branch elseif'
$elseIf = $missingEvidence[0].Clauses[1]
$missingGate = [scriptblock]::Create('if (' + $elseIf.Item1.Extent.Text + ') ' + $elseIf.Item2.Extent.Text)
foreach ($branch in @(
    @{ name = 'arena-request-no-evidence'; request = $true; exit = 0; reject = $true },
    @{ name = 'arena-request-failed-child'; request = $true; exit = 1; reject = $false },
    @{ name = 'natural-run-no-evidence'; request = $false; exit = 0; reject = $false }
)) {
    $FixtureArena = $branch.request
    $receipt = @{ status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'; childExit = $branch.exit }
    $threw = $false
    try { . $missingGate } catch { $threw = $true }
    Assert-True ($threw -eq $branch.reject) "wrapper venue evidence $($branch.name): rejected=$($branch.reject)"
}

# --- 7. The real plan methods, compiled in memory and executed (no file is written). -------------
$null = Add-Type -TypeDefinition $arenaText -CompilerOptions '/define:ETGM_ARENA_PLAN_ONLY' -PassThru -IgnoreWarnings
$realPlan = [ProjectileInstanceArenaPlan]
function Invoke-PlanAdmissionMatrix([Type]$Plan) {
    $problems = [Collections.Generic.List[string]]::new()
    $failure = $null
    if (-not $Plan::Validate([ref]$failure)) { $problems.Add('plan-validates: ' + $failure) }
    if ($Plan::HeavyPressureCaseId -cne 'enemy-ring') { $problems.Add('HeavyPressureCaseId=' + $Plan::HeavyPressureCaseId) }
    if ($Plan::TeammateStraightCaseId -cne 'teammate-straight') {
        $problems.Add('TeammateStraightCaseId=' + $Plan::TeammateStraightCaseId) }
    if ($Plan::MatchesInstance('enemy-ring') -or $Plan::MatchesInstance($Plan::TeammateStraightCaseId)) {
        $problems.Add('MatchesInstance admits a case id') }
    if (-not $Plan::MatchesInstance('bashellisk-side-wave') -or -not $Plan::MatchesInstance('red-shotgun-spread')) {
        $problems.Add('the admitted instance ids no longer match') }
    if (-not $Plan::MatchesCase('enemy-ring') -or -not $Plan::MatchesCase('teammate-straight')) {
        $problems.Add('MatchesCase refuses an admitted case id') }
    if ($Plan::MatchesCase('enemy-scripted') -or $Plan::MatchesCase('bashellisk-side-wave') -or
        $Plan::MatchesCase('Teammate-Straight') -or $Plan::MatchesCase('teammate-straight2') -or
        $Plan::MatchesCase('') -or $Plan::MatchesCase($null)) { $problems.Add('MatchesCase is wider than the admitted case ids') }
    if (-not $Plan::Admitted('true', 'bashellisk-side-wave') -or -not $Plan::AdmittedCase('true', 'enemy-ring') -or
        -not $Plan::AdmittedCase('true', 'teammate-straight')) {
        $problems.Add('the kind gates refuse their own admitted entry') }
    if ($Plan::Admitted('true', 'enemy-ring') -or $Plan::Admitted('true', 'teammate-straight')) {
        $problems.Add('the instance gate admits a case id') }
    if ($Plan::AdmittedCase('true', 'bashellisk-side-wave') -or $Plan::AdmittedCase('true', $null) -or
        $Plan::AdmittedCase('true', '')) { $problems.Add('the case gate admits an instance id or an empty id') }
    if ($Plan::AdmittedCase($null, 'enemy-ring') -or $Plan::AdmittedCase('false', 'enemy-ring') -or
        $Plan::AdmittedCase('TRUE', 'enemy-ring') -or $Plan::AdmittedCase('true ', 'enemy-ring')) {
        $problems.Add('the case gate is not the exact admitted value') }
    if (-not $Plan::AdmitsRequest('true', $null, 'enemy-ring') -or
        -not $Plan::AdmitsRequest('true', $null, 'teammate-straight')) { $problems.Add('AdmitsRequest refuses a case entry') }
    if (-not $Plan::AdmitsRequest('true', 'bashellisk-side-wave', $null) -or
        -not $Plan::AdmitsRequest('true', 'red-shotgun-spread', $null)) { $problems.Add('AdmitsRequest refuses an admitted instance') }
    if ($Plan::AdmitsRequest('true', $null, $null) -or $Plan::AdmitsRequest($null, $null, 'enemy-ring') -or
        $Plan::AdmitsRequest('true', 'enemy-ring', $null) -or $Plan::AdmitsRequest('true', 'teammate-straight', $null) -or
        $Plan::AdmitsRequest('true', $null, 'bashellisk-side-wave') -or
        $Plan::AdmitsRequest('true', $null, 'Teammate-Straight') -or
        $Plan::AdmitsRequest('true', $null, 'enemy-scripted')) { $problems.Add('AdmitsRequest admits an entry this arena was not frozen for') }
    if ($Plan::CaseArgument -cne '-etgm-projectile-case') { $problems.Add('CaseArgument=' + $Plan::CaseArgument) }
    if ($Plan::CaseArgumentValue([string[]]@('-x','-etgm-projectile-case','enemy-ring','-y')) -cne 'enemy-ring') {
        $problems.Add('CaseArgumentValue did not read the launch case') }
    if ($null -ne $Plan::CaseArgumentValue([string[]]@('-etgm-projectile-case')) -or
        $null -ne $Plan::CaseArgumentValue([string[]]@()) -or $null -ne $Plan::CaseArgumentValue($null)) {
        $problems.Add('CaseArgumentValue invented a value for a launch that names no case') }
    if ($Plan::CaseArgumentValue([string[]]@('-etgm-projectile-case','enemy-ring-2')) -cne 'enemy-ring-2') {
        $problems.Add('CaseArgumentValue did not read the following token verbatim') }
    if (-not $Plan::AdmitsLaunchRequest('true', $null, [string[]]@('-etgm-projectile-case','enemy-ring'))) {
        $problems.Add('AdmitsLaunchRequest refuses the admitted launch case') }
    if (-not $Plan::AdmitsLaunchRequest('true', $null, [string[]]@('-etgm-projectile-case','teammate-straight'))) {
        $problems.Add('AdmitsLaunchRequest refuses the second admitted launch case') }
    if (-not $Plan::AdmitsLaunchRequest('true', 'bashellisk-side-wave', [string[]]@())) {
        $problems.Add('AdmitsLaunchRequest refuses an admitted instance on a launch without a case') }
    if ($Plan::AdmitsLaunchRequest('true', $null, [string[]]@()) -or
        $Plan::AdmitsLaunchRequest('true', $null, [string[]]@('-etgm-projectile-case','enemy-scripted')) -or
        $Plan::AdmitsLaunchRequest('true', $null, [string[]]@('-etgm-projectile-case','Teammate-Straight')) -or
        $Plan::AdmitsLaunchRequest('false', $null, [string[]]@('-etgm-projectile-case','enemy-ring')) -or
        $Plan::AdmitsLaunchRequest('false', $null, [string[]]@('-etgm-projectile-case','teammate-straight')) -or
        $Plan::AdmitsLaunchRequest('true', 'enemy-ring', [string[]]@())) {
        $problems.Add('AdmitsLaunchRequest admits a launch this arena was not frozen for') }
    return $problems
}
function Invoke-CaseRoomMatrix([Type]$Plan) {
    $problems = [Collections.Generic.List[string]]::new()
    $failure = $null
    if (-not $Plan::CaseRoomAccepted($true, $true, 40, 30, [ref]$failure)) {
        $problems.Add('the validated fixture arena room was refused: ' + $failure) }
    $failure = $null
    if ($Plan::CaseRoomAccepted($true, $false, 40, 30, [ref]$failure)) {
        $problems.Add('an arena request without a validated arena was accepted') }
    if (-not $failure) { $problems.Add('the refused arena room carried no reason') }
    if ($Plan::CaseRoomAccepted($true, $false, 9, 9, [ref]$failure)) {
        $problems.Add('an unvalidated arena request silently fell back to a minimum-size natural room') }
    if (-not $Plan::CaseRoomAccepted($false, $false, 9, 9, [ref]$failure)) {
        $problems.Add('the natural-room minimum was raised') }
    if (-not $Plan::CaseRoomAccepted($false, $false, 40, 30, [ref]$failure)) {
        $problems.Add('a natural room larger than the minimum was refused') }
    if ($Plan::CaseRoomAccepted($false, $false, 8, 30, [ref]$failure) -or
        $Plan::CaseRoomAccepted($false, $false, 30, 8, [ref]$failure)) {
        $problems.Add('the natural-room minimum no longer bounds both dimensions') }
    if ($Plan::MinimumRoomDimension -ne 9) { $problems.Add('MinimumRoomDimension=' + $Plan::MinimumRoomDimension) }
    return $problems
}
$admissionProblems = @(Invoke-PlanAdmissionMatrix $realPlan)
Assert-True ($admissionProblems.Count -eq 0) ('the real plan admits instance and case entries by kind: ' + ($admissionProblems -join '; '))
$roomProblems = @(Invoke-CaseRoomMatrix $realPlan)
Assert-True ($roomProblems.Count -eq 0) ('the real plan refuses an unestablished arena room and keeps the natural rule: ' + ($roomProblems -join '; '))
$planCaseIds = @($realPlan::HeavyPressureCaseId, $realPlan::TeammateStraightCaseId) | Sort-Object
$wrapperArenaIds = @([regex]::Matches($caseGates[0].Extent.Text, "'([a-z][a-z0-9\-]+)'") |
    ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
$runnerArenaIds = @([regex]::Matches($runnerGates[0].Extent.Text, "'([a-z][a-z0-9\-]+)'") |
    ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
Assert-True (($wrapperArenaIds -join ',') -ceq ($planCaseIds -join ',') -and
    ($runnerArenaIds -join ',') -ceq ($planCaseIds -join ',')) `
    "the wrapper, runner and fixture agree on the same admitted case ids ($($wrapperArenaIds -join '/') | $($runnerArenaIds -join '/') | $($planCaseIds -join '/'))"
Assert-True ((CountOf $runnerText ("'" + $realPlan::CaseArgument + "',")) -eq 1) `
    'the runner passes the case under the one key the arena fixture reads'
Assert-True ((CountOf $runnerText ("'" + $realPlan::RequestArgument + "','true'")) -eq 2) `
    'both arena-aware entries pass the request under the one key the fixture admits'

# --- 7. Fail-first controls: with the wiring removed, the same checks must really fail. ----------
$wiringMutants = @(
    @{ name = 'probe-no-case-admission'; check = 'probe wiring'
       swap = @{ from = '&& !ProjectileInstanceArenaPlan.AdmitsRequest(projectileArenaArgument, projectileInstanceId, projectileCaseName)'
                 to = '&& !ProjectileInstanceArenaPlan.MatchesInstance(projectileInstanceId)' }
       file = 'probe'; test = ${function:Test-ProbeArenaCaseWiring} },
    @{ name = 'probe-no-case-read'; check = 'probe wiring'
       swap = @{ from = 'projectileCaseName = Arg(ProjectileInstanceArenaPlan.CaseArgument);'
                 to = 'projectileCaseName = null;' }
       file = 'probe'; test = ${function:Test-ProbeArenaCaseWiring} },
    @{ name = 'arena-no-launch-case'; check = 'arena wiring'
       swap = @{ from = 'if (!ProjectileInstanceArenaPlan.AdmitsLaunchRequest(value, instanceId, launchArguments))'
                 to = 'if (!ProjectileInstanceArenaPlan.Admitted(value, instanceId))' }
       file = 'arena'; test = ${function:Test-ArenaCaseWiring} },
    @{ name = 'arena-no-launch-gate'; check = 'arena wiring'
       swap = @{ from = 'return AdmitsRequest(value, instanceId, CaseArgumentValue(arguments));'
                 to = 'return Admitted(value, instanceId);' }
       file = 'arena'; test = ${function:Test-ArenaCaseWiring} },
    @{ name = 'driver-no-room-decision'; check = 'driver wiring'
       swap = @{ from = 'ProjectileInstanceArenaPlan.CaseRoomAccepted(caseArenaRequested,'; to = 'Check(caseArenaRequested,' }
       file = 'cases'; test = ${function:Test-CaseDriverArenaWiring} },
    @{ name = 'driver-no-venue-facts'; check = 'driver wiring'
       swap = @{ from = 'caseArenaIdentity, caseArenaProblem, caseArenaRoomName, caseArenaRoomIndex, caseArenaPrototypeIndex,'
                 to = 'null, null, null, -1, -1,' }
       file = 'cases'; test = ${function:Test-CaseDriverArenaWiring} }
)
foreach ($mutant in $wiringMutants) {
    $source = switch ($mutant.file) {
        'probe' { $probeText }
        'arena' { $arenaText }
        default { $casesText }
    }
    $swap = $mutant.swap
    $count = ([regex]::Matches($source, [regex]::Escape($swap.from))).Count
    Assert-True ($count -eq 1) "negative control anchor matches once: $($mutant.name)"
    $mutated = $source.Replace($swap.from, $swap.to)
    Assert-True (-not (& $mutant.test $mutated)) `
        "negative control fails first: $($mutant.name) removes the $($mutant.check) and the same check goes red"
}
$wrapperMutant = $wrapperText.Replace($appendText, '')
$mutantTokens = $null
$mutantErrors = $null
$wrapperMutantAst = [Management.Automation.Language.Parser]::ParseInput($wrapperMutant, [ref]$mutantTokens, [ref]$mutantErrors)
Assert-True (@($wrapperMutantAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and
        $node.Clauses[0].Item1.Extent.Text -match '\$FixtureArena' -and
        $node.Extent.Text -match '-ProjectileCaseArena'
}, $true)).Count -eq 0) 'negative control fails first: a wrapper without the forwarding statement loses the arena request'
$runnerMutant = [regex]::Replace($runnerText,
    "if \(\`$ProjectileCaseArena\) \{ \`$argsList \+= @\('-etgm-projectile-arena','true'\) \}\r?\n", '')
Assert-True ($runnerMutant.Length -lt $runnerText.Length) 'negative control anchor removed the runner argv statement'
$runnerMutantTokens = $null
$runnerMutantErrors = $null
$runnerMutantAst = [Management.Automation.Language.Parser]::ParseInput($runnerMutant, [ref]$runnerMutantTokens, [ref]$runnerMutantErrors)
Assert-True (@($runnerMutantAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and
        $node.Clauses[0].Item1.Extent.Text -match '\$ProjectileCaseArena' -and
        $node.Extent.Text -match "'-etgm-projectile-arena','true'"
}, $true)).Count -eq 0) 'negative control fails first: a runner without the argv statement never passes the arena to the product'

function New-PlanMutant([string]$Suffix, [hashtable]$Swap) {
    $text = $arenaText
    foreach ($type in @('ProjectileInstanceArenaPlan', 'ProjectileInstanceArenaObservation',
        'ProjectileInstanceArenaCleanupContract')) {
        $text = $text.Replace($type, $type + $Suffix)
    }
    $count = ([regex]::Matches($text, [regex]::Escape($Swap.from))).Count
    if ($count -ne 1) { throw "Plan mutant anchor matched $count times: $($Swap.from)" }
    return $text.Replace($Swap.from, $Swap.to)
}
$planMutants = @(
    @{ name = 'plan-case-wiring-removed'; matrix = ${function:Invoke-PlanAdmissionMatrix}
       swap = @{ from = "return string.Equals(caseId, HeavyPressureCaseId, StringComparison.Ordinal)`n            || string.Equals(caseId, TeammateStraightCaseId, StringComparison.Ordinal);"
                 to = 'return false;' } },
    @{ name = 'plan-arena-fallback-allowed'; matrix = ${function:Invoke-CaseRoomMatrix}
       swap = @{ from = 'if (arenaRequested)' + "`r`n" ; to = 'if (false)' + "`r`n" } }
)
foreach ($mutant in $planMutants) {
    $swap = $mutant.swap
    if ($mutant.name -ceq 'plan-arena-fallback-allowed') {
        # the file's own line ending is used, so the anchor is built from the real text
        $line = [regex]::Match($arenaText, '(?m)^\s*if \(arenaRequested\)\r?$').Value
        if (-not $line) { throw 'Plan mutant anchor for the arena branch was not found.' }
        $swap = @{ from = $line; to = $line.Replace('arenaRequested', 'false') }
    }
    $mutatedSource = New-PlanMutant ('Mutant' + ($mutant.name -replace '[^a-zA-Z]', '')) $swap
    $null = Add-Type -TypeDefinition $mutatedSource -CompilerOptions '/define:ETGM_ARENA_PLAN_ONLY' -PassThru -IgnoreWarnings
    $mutantType = & ([scriptblock]::Create('[' + 'ProjectileInstanceArenaPlan' +
        ('Mutant' + ($mutant.name -replace '[^a-zA-Z]', '')) + ']'))
    $problems = @(& $mutant.matrix $mutantType)
    Assert-True ($problems.Count -gt 0) `
        "negative control fails first: $($mutant.name) makes the same real-code matrix go red ($($problems[0]))"
}

Write-Output "PROJECTILE-CASE-ARENA-OPTIONS checks=$($script:checks) failures=0 fileWrites=0 childProcesses=0"
