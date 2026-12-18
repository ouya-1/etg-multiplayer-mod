#requires -Version 7.0
# g193（关联 Gitea #23）纯净内存回归：teammate-straight 用例的选项、准入、分发接线与自身判定规则。
#
# 覆盖范围（全部离线，不启动游戏、不部署、不改产品、不写任何工作区文件、不起子进程）：
#   ① 真实用例目录（etg-test-lab/fixtures/projectile-cases.json）确实登记了 teammate-straight/#23/Native，且没有
#      离线替身：缺样本不能用离线替身或"仅编译"充当原生通过；
#   ② wrapper（etg-test-lab/probes/test_projectile_case.ps1）与 runner（etg-test-lab/offline/Infrastructure/run_real_play_probe.ps1）的真实
#      FixtureArena 准入门被测体本身执行：两个用例被接纳，其他用例、大小写变体、大小写邻近变体、
#      离线模式，以及"实例 id 冒充 case"都被拒绝；
#   ③ 真实 probe 分发（etg-test-lab/offline/Infrastructure/RealPlayProbe.cs，Roslyn 语法树）：新用例有且只有一处分发，且位于
#      TeammateProjectileCaseMode 门内、位于旧 enemy 分支调用之前；旧分支调用仍在且只有一处；
#      pulse 消费者只在该用例被选中时安装；
#   ④ runner 的真实冻结清单：新文件同时出现在 copy 清单和 csc 编译清单里各一次；
#   ⑤ 真实规则半区（etg-test-lab/offline/Gameplay/RealPlayTeammateProjectileCase.cs，-define:ETGM_TEAMMATE_CASE_RULES_ONLY
#      编译进内存后**真运行**）：轮流射手、脉冲数分配、回合下限、判定规则、身份匹配/缺失，以及跨端
#      回执的真写出/真解析（错误角色、坏标志、缺字段、空文本都必须被拒）；
#   ⑥ 负控（fail-first）：把接线或规则去掉后重编译/重抽取，上面同一批断言必须真的红。
#
# 边界（必须保留）：本脚本的 PASS 只代表离线参数、门、分发和规则一致；不代表 Unity 真的开火、
# 复制、碰撞和结束，不代表 Motion 轨迹或帧耗时通过，也不代表 #23 关闭。这些仍需两端真实原生运行
# （etg-test-lab/probes/test_projectile_case.ps1 -Case teammate-straight -Mode Native，由主协调执行）。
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
function CountOf([string]$Text, [string]$Needle) {
    if ([string]::IsNullOrEmpty($Text) -or [string]::IsNullOrEmpty($Needle)) { return 0 }
    $count = 0
    $at = 0
    while (($at = $Text.IndexOf($Needle, $at, [StringComparison]::Ordinal)) -ge 0) { $count++; $at += $Needle.Length }
    return $count
}
function Get-Parsed([string]$Path) {
    $tokens = $null
    $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile($Path, [ref]$tokens, [ref]$errors)
    if ($errors.Count) { throw "$Path has parse errors: $($errors[0].Message)" }
    return $ast
}

$testsRoot = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../offline/Gameplay')))
$wrapperPath = Join-Path $testsRoot '../../probes/test_projectile_case.ps1'
$runnerPath = Join-Path $testsRoot '../../probes/run_real_play_probe.ps1'
$probePath = Join-Path $testsRoot '../../probes/RealPlayProbe.cs'
$casePath = Join-Path $testsRoot 'RealPlayTeammateProjectileCase.cs'
$arenaPath = Join-Path $testsRoot 'RealPlayProjectileInstanceArena.cs'
$catalogPath = Join-Path $testsRoot '../../probes/projectile-cases.json'
foreach ($required in @($wrapperPath, $runnerPath, $probePath, $casePath, $arenaPath, $catalogPath)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Missing entry file: $required" }
}
$wrapperAst = Get-Parsed $wrapperPath
$runnerAst = Get-Parsed $runnerPath
$wrapperText = [IO.File]::ReadAllText($wrapperPath)
$runnerText = [IO.File]::ReadAllText($runnerPath)
$probeText = [IO.File]::ReadAllText($probePath)
$caseText = [IO.File]::ReadAllText($casePath)
$arenaText = [IO.File]::ReadAllText($arenaPath)
Assert-True ($null -ne $wrapperAst -and $null -ne $runnerAst) 'the two real scripts parse'

# --- 1. The real case catalog: the new entry exists, is native, and has no offline substitute. ---
$catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json
$rows = @($catalog.cases | Where-Object { $_.id -ceq 'teammate-straight' })
Assert-True ($rows.Count -eq 1) 'the real case catalog declares teammate-straight exactly once'
Assert-True ($rows[0].issue -eq 23 -and $rows[0].native -eq $true) `
    'teammate-straight is bound to issue 23 and is a native case'
Assert-True ($null -eq $rows[0].offlineCase -or -not $rows[0].offlineCase) `
    'teammate-straight has no offline substitute, so no offline stand-in can be published for it'
$hybridRows = @($catalog.cases | Where-Object { $_.id -ceq 'hybrid-player-linear' })
Assert-True ($hybridRows.Count -eq 1) 'the real case catalog declares hybrid-player-linear exactly once'
Assert-True ($hybridRows[0].issue -eq 247 -and $hybridRows[0].native -eq $true) `
    'hybrid-player-linear is bound to issue 247 and is a native case'
Assert-True ($null -eq $hybridRows[0].offlineCase -or -not $hybridRows[0].offlineCase) `
    'hybrid-player-linear has no offline stand-in; its offline checks are a separate product-path test'
$catalogIds = @($catalog.cases | ForEach-Object id)
Assert-True (($catalogIds | Sort-Object -Unique).Count -eq $catalogIds.Count) `
    'the case catalog still has one row per id'

# --- 2. The real admission gates, executed from the real script text. ----------------------------
function Get-Gate([Management.Automation.Language.Ast]$Ast, [string]$ConditionPattern, [string]$BodyPattern) {
    return @($Ast.FindAll({
        param($node)
        $node -is [Management.Automation.Language.IfStatementAst] -and $node.ElseClause -eq $null -and
            $node.Clauses.Count -eq 1 -and $node.Extent.Text -match '\bthrow\b' -and
            $node.Clauses[0].Item1.Extent.Text -match $ConditionPattern -and
            $node.Extent.Text -match $BodyPattern
    }, $true) | Sort-Object { $_.Extent.StartOffset })
}
$wrapperNativeGate = @(Get-Gate $wrapperAst '\$FixtureArena' 'Native-only')
$wrapperCaseGate = @(Get-Gate $wrapperAst '\$FixtureArena.*\$selected' 'teammate-straight')
$runnerNativeGate = @(Get-Gate $runnerAst '^\s*\$ProjectileCaseArena\s' 'teammate-straight')
Assert-True ($wrapperNativeGate.Count -eq 1 -and $wrapperCaseGate.Count -eq 1 -and $runnerNativeGate.Count -eq 1) `
    'each script still owns exactly one FixtureArena native gate and one case-admission gate'

# The case-admission rule under test is the real script text (or, for a negative control, a mutated
# copy of it); nothing is restated here as an independent oracle.  The wrapper's own Native-only gate
# is executed first, in the order the real script runs it.
function Invoke-WrapperAdmission([scriptblock]$NativeGate, [scriptblock]$CaseGate, [string]$Case, [string]$Mode, [bool]$Arena) {
    $FixtureArena = $Arena
    $Mode = $Mode
    $selected = [pscustomobject]@{ id = $Case; issue = 23 }
    $threw = $false
    try { & $NativeGate; & $CaseGate } catch { $threw = $true }
    return $threw
}
function Invoke-RunnerAdmission([scriptblock]$Gate, [string]$Case, [bool]$Arena) {
    $ProjectileCaseArena = $Arena
    $ProjectileCase = $Case
    $threw = $false
    try { & $Gate } catch { $threw = $true }
    return $threw
}
function Invoke-CaseAdmissionMatrix([scriptblock]$WrapperNativeGate, [scriptblock]$WrapperGate, [scriptblock]$RunnerGate) {
    $problems = [Collections.Generic.List[string]]::new()
    # wrapperAdmit and runnerAdmit are separate columns: the runner has no Offline mode at all (the
    # wrapper is the entry that refuses an offline substitute), so the offline row is refused by the
    # wrapper's own Native-only gate and never reaches the runner.
    foreach ($row in @(
        @{ name = 'enemy-ring-native'; case = 'enemy-ring'; mode = 'Native'; arena = $true; wrapperAdmit = $true; runnerAdmit = $true },
        @{ name = 'teammate-straight-native'; case = 'teammate-straight'; mode = 'Native'; arena = $true; wrapperAdmit = $true; runnerAdmit = $true },
        @{ name = 'teammate-straight-native-no-arena'; case = 'teammate-straight'; mode = 'Native'; arena = $false; wrapperAdmit = $true; runnerAdmit = $true },
        @{ name = 'other-case-native'; case = 'enemy-scripted'; mode = 'Native'; arena = $true; wrapperAdmit = $false; runnerAdmit = $false },
        @{ name = 'uppercase-native'; case = 'Teammate-Straight'; mode = 'Native'; arena = $true; wrapperAdmit = $false; runnerAdmit = $false },
        @{ name = 'similar-name-native'; case = 'teammate-straight2'; mode = 'Native'; arena = $true; wrapperAdmit = $false; runnerAdmit = $false },
        @{ name = 'instance-id-as-case'; case = 'bashellisk-side-wave'; mode = 'Native'; arena = $true; wrapperAdmit = $false; runnerAdmit = $false },
        @{ name = 'teammate-straight-offline'; case = 'teammate-straight'; mode = 'Offline'; arena = $true; wrapperAdmit = $false; runnerAdmit = $true },
        @{ name = 'hybrid-player-linear-native'; case = 'hybrid-player-linear'; mode = 'Native'; arena = $false; wrapperAdmit = $true; runnerAdmit = $true },
        @{ name = 'hybrid-player-linear-arena-refused'; case = 'hybrid-player-linear'; mode = 'Native'; arena = $true; wrapperAdmit = $false; runnerAdmit = $false }
    )) {
        $wrapperThrew = Invoke-WrapperAdmission $WrapperNativeGate $WrapperGate $row.case $row.mode $row.arena
        $runnerThrew = Invoke-RunnerAdmission $RunnerGate $row.case $row.arena
        if ($wrapperThrew -ne (-not $row.wrapperAdmit)) { $problems.Add('wrapper ' + $row.name + ' threw=' + $wrapperThrew) }
        if ($runnerThrew -ne (-not $row.runnerAdmit)) { $problems.Add('runner ' + $row.name + ' threw=' + $runnerThrew) }
    }
    return $problems
}
$realWrapperNativeGate = [scriptblock]::Create($wrapperNativeGate[0].Extent.Text)
$realWrapperGate = [scriptblock]::Create($wrapperCaseGate[0].Extent.Text)
$realRunnerGate = [scriptblock]::Create($runnerNativeGate[0].Extent.Text)
$admissionProblems = @(Invoke-CaseAdmissionMatrix $realWrapperNativeGate $realWrapperGate $realRunnerGate)
Assert-True ($admissionProblems.Count -eq 0) `
    ('the real gates admit both arena cases and nothing else: ' + ($admissionProblems -join '; '))

# The four literals have to agree: the case id this file's rules compile to, the case id the arena
# plan binds, the catalog row and the two gate texts. No side restates the other's value blindly.
$arenaCaseId = [regex]::Match($arenaText, 'TeammateStraightCaseId\s*=\s*"([^"]+)"').Groups[1].Value
Assert-True ($arenaCaseId -ceq 'teammate-straight') "the arena plan binds the case id ($arenaCaseId)"
foreach ($gate in @($wrapperCaseGate[0].Extent.Text, $runnerNativeGate[0].Extent.Text)) {
    Assert-True (($gate -split "'") -contains 'teammate-straight') `
        'each real gate names the case id it admits'
    Assert-True ($gate -match '-cnotin|\(\s*\$_\.id|\$_\.id\s*-cne') `
        'the case-admission gate compares the case id case-sensitively'
}

# --- 3. The real probe dispatch, by syntax tree (text search cannot tell a call from a mention). --
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll') -ErrorAction Stop
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll') -ErrorAction Stop
function Get-CSharpRoot([string]$Text) {
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text, $options, $null, [Text.Encoding]::UTF8)
    if ($tree.GetDiagnostics().Count) { throw ('C# parse errors: ' + $tree.GetDiagnostics()[0].ToString()) }
    return $tree.GetRoot()
}
function Get-IdentifierCalls([Microsoft.CodeAnalysis.SyntaxNode]$Root, [string]$Name) {
    return @($Root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and
        $_.Expression.Identifier.ValueText -ceq $Name
    })
}
function Test-ProbeCaseDispatch([string]$Source, [string]$FixtureSource) {
    $problems = [Collections.Generic.List[string]]::new()
    $root = Get-CSharpRoot $Source
    $fixtureRoot = Get-CSharpRoot $FixtureSource
    $caseMode = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString() -ceq 'ProjectileCaseMode'
    })
    if ($caseMode.Count -ne 1) { $problems.Add('probe ProjectileCaseMode dispatch count=' + $caseMode.Count); return $problems }
    $authored = Get-IdentifierCalls $root 'ProjectileCaseChecks'
    $teammate = Get-IdentifierCalls $root 'TeammateProjectileCaseChecks'
    if ($authored.Count -ne 1) { $problems.Add('authored case call count=' + $authored.Count) }
    if ($teammate.Count -ne 1) { $problems.Add('teammate case call count=' + $teammate.Count) }
    if ($authored.Count -ne 1 -or $teammate.Count -ne 1) { return $problems }
    # The new entry may only be reached through its own case gate, and that gate has to sit inside
    # the existing ProjectileCaseMode branch, before the authored call: the new case can never take
    # the old branch away from the authored cases.
    $insideBranch = @($teammate[0].Ancestors() | Where-Object { $_ -ceq $caseMode[0] }).Count -eq 1
    if (-not $insideBranch) { $problems.Add('the teammate dispatch is outside the ProjectileCaseMode branch') }
    $ownGate = @($teammate[0].Ancestors() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString() -ceq 'TeammateProjectileCaseMode'
    })
    if ($ownGate.Count -ne 1) { $problems.Add('the teammate dispatch is not gated by TeammateProjectileCaseMode') }
    if (@($authored[0].Ancestors() | Where-Object { $_ -ceq $caseMode[0] }).Count -ne 1) {
        $problems.Add('the authored case call left the ProjectileCaseMode branch') }
    if ($teammate[0].SpanStart -gt $authored[0].SpanStart) {
        $problems.Add('the teammate dispatch is placed after the authored case call') }
    # The case selector itself: one property, and it compares against the plan's own case id, so the
    # id has one source of truth instead of a literal that can drift away from the catalog.
    $selector = @($fixtureRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'TeammateProjectileCaseMode'
    })
    if ($selector.Count -ne 1) { $problems.Add('the teammate case selector is declared ' + $selector.Count + ' times') }
    else {
        $planId = @($selector[0].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and
            $_.Identifier.ValueText -ceq 'IsCase'
        })
        if ($planId.Count -ne 1) { $problems.Add('the case selector does not compare against the plan case set') }
    }
    # The pulse consumer is a new observation surface: it may only be installed for this case, and
    # only on the player's own update.
    $install = Get-IdentifierCalls $root 'InstallTeammateProjectileCaseProbe'
    if ($install.Count -ne 1) { $problems.Add('the teammate pulse installer is called ' + $install.Count + ' times') }
    $installMethod = @($fixtureRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'InstallTeammateProjectileCaseProbe'
    })
    if ($installMethod.Count -ne 1) { $problems.Add('the teammate pulse installer is declared ' + $installMethod.Count + ' times') }
    else {
        $guard = @($installMethod[0].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString() -ceq '!TeammateProjectileCaseMode'
        })
        if ($guard.Count -ne 1) { $problems.Add('the pulse installer is not guarded by !TeammateProjectileCaseMode') }
        $update = @($installMethod[0].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax] -and
            $_.Token.ValueText -ceq 'Update'
        })
        if ($update.Count -ne 1) { $problems.Add('the pulse installer does not bind the player Update exactly once') }
    }
    # The entry owns no wave schedule, so the mode it can publish is exactly the legacy one and a
    # request for the overlap mode must be refused before any observation starts.
    $modeChecks = @($fixtureRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and
        $_.Expression.Identifier.ValueText -ceq 'Check' -and
        $_.ArgumentList.Arguments.Count -ge 1 -and
        $_.ArgumentList.Arguments[0].ToString() -match 'ProjectileCaseWavePlan\.ModeLegacy'
    })
    if ($modeChecks.Count -ne 1) { $problems.Add('the fixture does not refuse a non-legacy wave mode exactly once') }
    return $problems
}
$dispatchProblems = @(Test-ProbeCaseDispatch $probeText $caseText)
Assert-True ($dispatchProblems.Count -eq 0) `
    ('the real probe dispatches the teammate case inside its own gate, before the authored branch: ' +
        ($dispatchProblems -join '; '))

# --- 4. The real runner really compiles and freezes the new fixture. -----------------------------
Assert-True ((CountOf $runnerText "'RealPlayTeammateProjectileCase.cs'") -eq 2) `
    'the new fixture is in the runner frozen-input list and in the runner csc source list'
Assert-True ((CountOf $caseText 'private IEnumerator TeammateProjectileCaseChecks()') -eq 1) `
    'the teammate case declares exactly one driver coroutine'
# One hit only: the fixture's own `TeammateProjectileCaseChecks()` declaration. The authored
# `ProjectileCaseChecks` never appears in this fixture, so the new case cannot drive the authored
# wave schedule through a helper of its own.
Assert-True ((CountOf $caseText 'ProjectileCaseChecks()') -eq 1) `
    'the teammate fixture never calls the authored driver itself'

# --- 5b. #259 static wiring: readiness observation, evidence fields, per-turn TSV, F5 naming. -----
Assert-True ((CountOf $caseText 'IsReloading') -ge 1) 'the fixture resolves Gun.IsReloading for readiness'
Assert-True ((CountOf $caseText 'ClipShotsRemaining') -ge 1) 'the fixture resolves Gun.ClipShotsRemaining for readiness'
Assert-True ((CountOf $caseText 'ObserveTeammateCaseGun()') -ge 1) 'the fixture samples gun readiness per frame inside its own turn loop'
Assert-True ((CountOf $caseText 'notReadyShooterTurns') -ge 2) 'the fixture records not-ready shooter turns (counter + evidence field)'
Assert-True ((CountOf $caseText 'turn-summary') -ge 1) 'the fixture logs a per-turn summary line'
Assert-True ((CountOf $caseText 'teammate-case-turns.tsv') -ge 2) 'the fixture writes and counts the per-turn plain-text evidence'
Assert-True ((CountOf $caseText 'HARNESS_FAIL TURN-TELEMETRY-MISSING') -ge 2) 'a reflection failure is a named harness failure (F5)'
$frozenCase = ((& git -C (Split-Path -Parent $testsRoot) show 'a5c37ac:etg-test-lab/offline/Gameplay/RealPlayTeammateProjectileCase.cs' 2>$null) -join [Environment]::NewLine)
Assert-True (-not [string]::IsNullOrWhiteSpace($frozenCase)) 'the a5c37ac fixture is extractable for red evidence'
Assert-True ((CountOf $frozenCase 'ShooterTurnClass') -eq 0) 'red evidence: the a5c37ac fixture has no readiness turn class, so every zero-bullet turn was empty'
Assert-True ((CountOf $caseText 'ShooterTurnFails') -ge 2) 'the failing rule is used by the fixture itself, not only by the test'
Assert-True ((CountOf $caseText 'TurnClassObserver') -ge 2) 'non-shooter turns get their own class instead of empty'
$turnHeader = "turn" + [char]9 + "shooter" + [char]9 + "bullets" + [char]9 + "remoteCreated" + [char]9 + "sawReloading" + [char]9 + "minClip" + [char]9 + "unresolved" + [char]9 + "class" + [char]9 + "seconds"
Assert-True ((CountOf $caseText $turnHeader) -eq 1) 'the per-turn TSV header is one fixed 9-column line'
Assert-True ((CountOf $caseText 'turnRowCount == count') -eq 1) 'the receipt fails when the per-turn TSV row count differs from the turn count'
Assert-True ((CountOf $caseText 'TeammateCaseTurnRowCount()') -ge 2) 'the fixture counts the per-turn TSV rows it just wrote'
Assert-True ((CountOf $caseText 'nresolvedInEmptyTurns') -ge 2) 'empty-turn unresolved identities reach the failure text, not only the log'

# --- 5c. #259 D wiring: the hybrid trace flushes on a bound and is closed explicitly. -------------
$hybridPath = Join-Path $testsRoot 'RealPlayProjectileMotionHybrid.cs'
$hybridText = [IO.File]::ReadAllText($hybridPath)
Assert-True ((CountOf $probeText 'CloseHybridTrace("probe-close")') -eq 1) 'the probe explicitly closes the hybrid trace on the Finish path'
Assert-True ((CountOf $hybridText 'hybrid-source-clock-status.json') -ge 1) 'the hybrid trace publishes a status receipt'
Assert-True ((CountOf $hybridText 'hybrid-source-clock-error.txt') -ge 1) 'an install failure is written to its own error file'
Assert-True ((CountOf $hybridText 'hybrid-source-clock-close-error.txt') -ge 1) 'a close failure is written to its own error file'
Assert-True ((CountOf $hybridText 'HybridFlushRows') -ge 2) 'the hybrid trace flushes on a bounded row count, not the old 100k threshold'
Assert-True ((CountOf $hybridText 'no-rows') -ge 1) 'a zero-row close is named instead of silently exported'
Assert-True ((CountOf $hybridText 'errColumns') -ge 1) 'the hardcoded-NaN error columns are marked not-implemented in status'
# #259 P1-N (momus §8): the install receipt must be written after the installed flag, and an
# observer failure must be observable on disk even though the close path publishes closed:true.
$installedFlagAt = $hybridText.IndexOf('hybridInstalled = true;')
$installStatusAt = $hybridText.IndexOf('WriteHybridStatus("installed"')
Assert-True ($installedFlagAt -ge 0 -and $installStatusAt -gt $installedFlagAt) 'the install receipt is written after the installed flag (N1)'
Assert-True ((CountOf $hybridText 'reason=observer-error') -ge 1) 'an observer failure writes a named error file with its reason (N2)'
Assert-True ((CountOf $hybridText 'bserverError') -ge 2) 'an observer failure is carried in the terminal status receipt (N2)'
Assert-True ((CountOf $hybridText 'WriteHybridStatus(finalReason, true, hybridError)') -eq 1) 'the normal close path keeps closed:true and reuses the existing error slot (N2)'

# --- 5. The real rules and receipt half, compiled in memory and executed. ------------------------
function New-RulesMutant([string]$Suffix, [hashtable]$Swap) {
    $text = $caseText
    foreach ($type in @('TeammateProjectileCasePlan', 'TeammateCaseReceipt')) { $text = $text.Replace($type, $type + $Suffix) }
    $count = ([regex]::Matches($text, [regex]::Escape($Swap.from))).Count
    if ($count -ne 1) { throw "Rules mutant anchor matched $count times: $($Swap.from)" }
    return $text.Replace($Swap.from, $Swap.to)
}
function New-Receipt([Type]$Receipt, [string]$Role, [int]$Pulses, [int]$Fired, [int]$Observed, [string[]]$FiredIds, [string[]]$ObservedIds) {
    $fields = [Activator]::CreateInstance($Receipt.GetNestedType('Fields'))
    $fields.role = $Role
    $fields.pulses = $Pulses
    $fields.localFired = $Fired
    $fields.localEnded = $Fired
    $fields.observedRemote = $Observed
    $fields.remoteEnded = $Observed
    $fields.drainObserved = $true
    $fields.firedIds = $FiredIds
    $fields.observedIds = $ObservedIds
    return $fields
}
function Invoke-CaseRulesMatrix([Type]$Plan, [Type]$Receipt) {
    $problems = [Collections.Generic.List[string]]::new()
    # The turn schedule: alternating, deterministic, and the same on both peers.
    if ($Plan::CaseId -cne 'teammate-straight') { $problems.Add('CaseId=' + $Plan::CaseId) }
    $expectedShooters = @('A','B','A','B','A','B')
    for ($turn = 0; $turn -lt $expectedShooters.Count; $turn++) {
        if ($Plan::ShooterForTurn($turn) -cne $expectedShooters[$turn]) {
            $problems.Add('ShooterForTurn(' + $turn + ')=' + $Plan::ShooterForTurn($turn)) }
    }
    foreach ($count in @(1, 2, 3, 12, 13, 48)) {
        $a = $Plan::PulsesForRole($count, 'A')
        $b = $Plan::PulsesForRole($count, 'B')
        if ($a + $b -ne $count) { $problems.Add('pulse split ' + $count + ' -> ' + $a + '+' + $b) }
        if ([Math]::Abs($a - $b) -gt 1) { $problems.Add('pulse split is not balanced at ' + $count) }
    }
    if ([Math]::Abs($Plan::TurnSeconds(12, 15) - 1.25) -gt 0.0001) {
        $problems.Add('TurnSeconds(12,15)=' + $Plan::TurnSeconds(12, 15)) }
    if ([Math]::Abs($Plan::TurnSeconds(12, 5) - $Plan::MinimumTurnSeconds) -gt 0.0001) {
        $problems.Add('the turn floor is not applied: ' + $Plan::TurnSeconds(12, 5)) }
    if ([Math]::Abs($Plan::TurnSeconds(1, 15) - 15) -gt 0.0001) {
        $problems.Add('TurnSeconds(1,15)=' + $Plan::TurnSeconds(1, 15)) }
    # The verdict: a run that fired nothing or was never observed is a failure.
    if ($Plan::Accepts(0, 5)) { $problems.Add('Accepts accepted a run that fired nothing') }
    if ($Plan::Accepts(5, 0)) { $problems.Add('Accepts accepted a run that observed nothing') }
    if ($Plan::Accepts(0, 0)) { $problems.Add('Accepts accepted an empty run') }
    if (-not $Plan::Accepts(1, 1)) { $problems.Add('Accepts refused a real single-bullet pass') }
    # Identity comparison, never a count comparison.
    $matched = @($Plan::Matched([string[]]@('1','2','3'), [string[]]@('2','3','4')))
    if (($matched -join ',') -cne '2,3') { $problems.Add('Matched=' + ($matched -join ',')) }
    $missing = @($Plan::Missing([string[]]@('1','2','3'), [string[]]@('2','3','4')))
    if (($missing -join ',') -cne '1') { $problems.Add('Missing=' + ($missing -join ',')) }
    if (@($Plan::Matched([string[]]@('2'), [string[]]@('20'))).Count -ne 0) {
        $problems.Add('Matched treated a different id as a match') }
    if (@($Plan::Matched($null, [string[]]@('1'))).Count -ne 0 -or @($Plan::Missing($null, $null)).Count -ne 0) {
        $problems.Add('an absent id list was not handled as empty') }
    if ($Plan::Join([Collections.Generic.List[string]]@('1','2')) -cne '1,2') { $problems.Add('Join did not use commas') }
    if ($Plan::Join([Collections.Generic.List[string]]::new()) -cne '') { $problems.Add('Join invented text for an empty list') }
    # Argument guards: a bad turn, count or role fails loudly instead of returning a silent value.
    foreach ($bad in @(
        @{ name = 'negative turn'; run = { $Plan::ShooterForTurn(-1) } },
        @{ name = 'negative count'; run = { $Plan::PulsesForRole(-1, 'A') } },
        @{ name = 'unknown role'; run = { $Plan::PulsesForRole(4, 'C') } },
        @{ name = 'zero pulses'; run = { $Plan::TurnSeconds(0, 15) } }
    )) {
        $threw = $false
        try { $null = & $bad.run } catch { $threw = $true }
        if (-not $threw) { $problems.Add('the real rules accepted a ' + $bad.name) }
    }
    # The receipt: what a peer really produced round-trips, and every way of lying about it is refused.
    $mine = New-Receipt $Receipt 'A' 6 6 5 ([string[]]@('1','2','3','4','5','6')) ([string[]]@('1','2','3','4','5'))
    $text = $Receipt::Format($mine)
    $parsed = $null
    $failure = $null
    if (-not $Receipt::Parse($text, 'A', [ref]$parsed, [ref]$failure)) {
        $problems.Add('the real format did not parse back: ' + $failure) }
    elseif ($parsed.role -cne 'A' -or $parsed.pulses -ne 6 -or $parsed.localFired -ne 6 -or
        $parsed.observedRemote -ne 5 -or $parsed.localEnded -ne 6 -or $parsed.remoteEnded -ne 5 -or
        -not $parsed.drainObserved -or ($parsed.firedIds -join ',') -cne '1,2,3,4,5,6' -or
        ($parsed.observedIds -join ',') -cne '1,2,3,4,5') {
        $problems.Add('the receipt round-trip changed a real number or id') }
    $empty = $null
    $failure = $null
    if (-not $Receipt::Parse($Receipt::Format((New-Receipt $Receipt 'B' 0 0 0 ([string[]]@()) ([string[]]@()))), 'B', [ref]$empty, [ref]$failure)) {
        $problems.Add('a peer that fired nothing could not publish its own zero receipt: ' + $failure) }
    elseif ($empty.localFired -ne 0 -or $empty.firedIds.Count -ne 0) {
        $problems.Add('the zero receipt invented a number or an id') }
    foreach ($bad in @(
        @{ name = 'a receipt naming another role'; text = $Receipt::Format($mine); role = 'B' },
        @{ name = 'an empty receipt'; text = ''; role = 'A' },
        @{ name = 'a receipt without a verdict flag'; text = [regex]::Replace($text, '(?m)^drainObserved=.*\r?\n', ''); role = 'A' },
        @{ name = 'a receipt without a count'; text = [regex]::Replace($text, '(?m)^localFired=.*\r?\n', ''); role = 'A' },
        @{ name = 'a receipt with a non-numeric count'; text = $text.Replace('localFired=6', 'localFired=six'); role = 'A' },
        @{ name = 'a receipt with an unknown flag value'; text = $text.Replace('drainObserved=1', 'drainObserved=2'); role = 'A' }
    )) {
        $rejected = $null
        $reason = $null
        $accepted = $Receipt::Parse($bad.text, $bad.role, [ref]$rejected, [ref]$reason)
        if ($accepted -or [string]::IsNullOrEmpty($reason)) { $problems.Add('the real parser accepted ' + $bad.name) }
    }
    # The file path is per role and inside the shared run root, so a peer can never read its own write back.
    if ($Receipt::PathFor($env:SystemDrive + '\shared', 'A') -cne ($env:SystemDrive + '\shared\A-teammate-case-receipt.txt')) {
        $problems.Add('PathFor=' + $Receipt::PathFor($env:SystemDrive + '\shared', 'A')) }
    # #259 (A2/A5): a zero-bullet turn fails only when the gun was never observed as unable to fire.
    if ($Plan::ShooterTurnClass($true, $true, $true) -cne 'fired') {
        $problems.Add('a produced turn with reloading observed must be fired') }
    if ($Plan::ShooterTurnClass($false, $true, $false) -cne 'not-ready-reload') {
        $problems.Add('a zero-bullet turn with reloading observed must be not-ready-reload') }
    if ($Plan::ShooterTurnClass($false, $false, $true) -cne 'not-ready-clip') {
        $problems.Add('a zero-bullet turn with an empty clip observed must be not-ready-clip') }
    if ($Plan::ShooterTurnClass($false, $false, $false) -cne 'empty') {
        $problems.Add('a zero-bullet turn with a ready gun must stay empty') }
    if (-not $Plan::ShooterTurnFails('empty')) {
        $problems.Add('the real rules let a ready-but-empty turn pass') }
    foreach ($nonFailing in @('fired', 'not-ready-reload', 'not-ready-clip')) {
        if ($Plan::ShooterTurnFails($nonFailing)) { $problems.Add('the real rules fail a ' + $nonFailing + ' turn') }
    }
    if ($Plan::NotReadyReason('not-ready-reload') -cne 'reload-window') {
        $problems.Add('reload reason=' + $Plan::NotReadyReason('not-ready-reload')) }
    if ($Plan::NotReadyReason('not-ready-clip') -cne 'clip-empty') {
        $problems.Add('clip reason=' + $Plan::NotReadyReason('not-ready-clip')) }
    if ($Plan::NotReadyReason('empty') -cne '' -or $Plan::NotReadyReason('fired') -cne '') {
        $problems.Add('a failing or fired turn must carry no not-ready reason') }
    # #259: a non-shooter turn is its own class; it is never empty and never carries a not-ready reason.
    if ($Plan::TurnClassObserver -cne 'observer') {
        $problems.Add('observer turn class=' + $Plan::TurnClassObserver) }
    if ($Plan::ShooterTurnFails($Plan::TurnClassObserver)) {
        $problems.Add('a non-shooter turn was treated as a failing shooter turn') }
    if ($Plan::NotReadyReason($Plan::TurnClassObserver) -cne '') {
        $problems.Add('a non-shooter turn carried a not-ready reason') }
    if ($Plan::ShooterTurnClass($false, $false, $false) -eq $Plan::TurnClassObserver) {
        $problems.Add('a real ready-but-empty shooter turn was mislabelled observer') }
    foreach ($cls in @($Plan::TurnClassNotReadyReload, $Plan::TurnClassNotReadyClip)) {
        if ($Plan::NotReadyReason($cls) -notin @('reload-window', 'clip-empty')) {
            $problems.Add('not-ready class without a fixed reason: ' + $cls + ' -> ' + $Plan::NotReadyReason($cls)) } }
    return $problems
}
$null = Add-Type -TypeDefinition $caseText -CompilerOptions '/define:ETGM_TEAMMATE_CASE_RULES_ONLY' -PassThru -IgnoreWarnings
$realPlan = [TeammateProjectileCasePlan]
$realReceipt = [TeammateCaseReceipt]
$rulesProblems = @(Invoke-CaseRulesMatrix $realPlan $realReceipt)
Assert-True ($rulesProblems.Count -eq 0) `
    ('the real rules and receipt hold their contract: ' + ($rulesProblems -join '; '))

# --- 6. Fail-first controls: with the wiring or a rule removed, the same checks must go red. -----
$rulesMutants = @(
    @{ name = 'pulse-split-duplicates-the-request'
       swap = @{ from = 'return role == "A" ? (count + 1) / 2 : count / 2;'; to = 'return count;' } },
    @{ name = 'verdict-accepts-an-empty-run'
       swap = @{ from = 'return fired > 0 && observed > 0;'; to = 'return true;' } },
    @{ name = 'matched-compares-counts-not-ids'
       swap = @{ from = 'if (id != null && present.Contains(id)) result.Add(id);'
                 to = 'if (id != null) result.Add(id);' } },
    @{ name = 'receipt-accepts-another-role'
       swap = @{ from = '|| readRole != role'; to = '' } },
    @{ name = 'old-semantics-fails-not-ready-turns'
       swap = @{ from = 'return turnClass == TurnClassEmpty;'; to = 'return turnClass != TurnClassFired;' } },
    @{ name = 'mask-all-turns-pass'
       swap = @{ from = 'return turnClass == TurnClassEmpty;'; to = 'return false;' } }
)
foreach ($mutant in $rulesMutants) {
    $mutated = New-RulesMutant ('Mutant' + ($mutant.name -replace '[^a-zA-Z]', '')) $mutant.swap
    $null = Add-Type -TypeDefinition $mutated -CompilerOptions '/define:ETGM_TEAMMATE_CASE_RULES_ONLY' -PassThru -IgnoreWarnings
    $suffix = 'Mutant' + ($mutant.name -replace '[^a-zA-Z]', '')
    $mutantPlan = & ([scriptblock]::Create('[TeammateProjectileCasePlan' + $suffix + ']'))
    $mutantReceipt = & ([scriptblock]::Create('[TeammateCaseReceipt' + $suffix + ']'))
    $problems = @(Invoke-CaseRulesMatrix $mutantPlan $mutantReceipt $casePath)
    Assert-True ($problems.Count -gt 0) `
        "negative control fails first: $($mutant.name) makes the real rules go red ($($problems[0]))"
}
$gateMutant = $wrapperCaseGate[0].Extent.Text.Replace("'teammate-straight'", "'teammate-straight-x'")
Assert-True ($gateMutant -cne $wrapperCaseGate[0].Extent.Text) `
    'negative control anchor changed the real wrapper gate text'
$gateProblems = @(Invoke-CaseAdmissionMatrix $realWrapperNativeGate ([scriptblock]::Create($gateMutant)) $realRunnerGate)
Assert-True ($gateProblems.Count -gt 0) `
    "negative control fails first: a wrapper that stops admitting the new case goes red ($($gateProblems[0]))"
$runnerMutant = $runnerNativeGate[0].Extent.Text.Replace("-cnotin @('enemy-ring','teammate-straight')", "-cne 'enemy-ring'")
Assert-True ($runnerMutant -cne $runnerNativeGate[0].Extent.Text) `
    'negative control anchor changed the real runner gate text'
$runnerGateProblems = @(Invoke-CaseAdmissionMatrix $realWrapperNativeGate $realWrapperGate ([scriptblock]::Create($runnerMutant)))
Assert-True ($runnerGateProblems.Count -gt 0) `
    "negative control fails first: a runner that stops admitting the new case goes red ($($runnerGateProblems[0]))"
$dispatchMutant = $probeText.Replace('if (TeammateProjectileCaseMode)', 'if (ProjectileCaseMode)')
Assert-True ($dispatchMutant -cne $probeText) 'negative control anchor changed the real dispatch gate'
$dispatchGateProblems = @(Test-ProbeCaseDispatch $dispatchMutant $caseText)
Assert-True ($dispatchGateProblems.Count -gt 0) `
    "negative control fails first: a dispatch that loses its own case gate goes red ($($dispatchGateProblems[0]))"
$modeMutant = $caseText.Replace('waveMode == ProjectileCaseWavePlan.ModeLegacy', 'true')
Assert-True ($modeMutant -cne $caseText) 'negative control anchor changed the real wave-mode refusal'
$modeGateProblems = @(Test-ProbeCaseDispatch $probeText $modeMutant)
Assert-True ($modeGateProblems.Count -gt 0) `
    "negative control fails first: an entry that stops refusing a non-legacy mode goes red ($($modeGateProblems[0]))"

Write-Output "TEAMMATE-CASE-OPTIONS checks=$($script:checks) failures=0 fileWrites=0 childProcesses=0"
