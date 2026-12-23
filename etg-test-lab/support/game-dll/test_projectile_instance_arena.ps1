#requires -Version 7.0
# g138 离线合同入口（关联 Gitea #33 / 主线 #23）。
#
# 这一轮只做**离线**验证：不启动游戏、不部署、不改产品、不写存档、不读 original 资源正文。
# 目的：把"#33 独立原生测试的确定性空场地"这份改动的可审合同跑成真断言，而不是只写在报告里：
#   ① 计划合同（真实源码 + -define:ETGM_ARENA_PLAN_ONLY 编译后**真运行**）：默认关闭、错误实例拒绝、
#      冻结身份（GUID/RoomId/尺寸）、全开地板/出口形状、中心净空超过 g117/g121 实测的 11.9166565；
#   ② 接线合同（从**真实文件正文抽取**）：原型/钩子建立时点、原生 `AssignFlow` 只作用于城堡层生成、
#      关闭装饰、原生随机状态还原、生命周期所有权与释放、夹具判红不回落、runner/wrapper 的门与回执；
#   ③ 负控：把同一份真实源码按最小文本变异后重编译/重跑，对应断言必须**真的红**（证明确实能失败）。
#
# 边界（必须保留）：本脚本的 PASS 只代表离线合同通过，**不代表** Unity 生成、原版弹幕运动、性能或
# #33 关闭；那些仍需两端真实原生运行（由主协调编译真实 probe 后执行）。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build'))
$out = [IO.Path]::GetFullPath($Out)
if (-not $out.StartsWith($buildRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Offline output escaped the build directory.'
}
if (Test-Path -LiteralPath $out) { throw 'Offline output must be a fresh directory; the previous round was not cleared.' }
$ancestor = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($out))
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Offline output has a reparse ancestor.'
    }
    $ancestor = $ancestor.Parent
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) {
    throw 'An EtG process is running; this offline entry never touches a game process.'
}
$null = New-Item -ItemType Directory -Path $out

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc -PathType Leaf)) {
    throw 'The verified .NET Framework compiler is unavailable.'
}
$script:checks = [Collections.Generic.List[object]]::new()
$script:generated = [Collections.Generic.List[string]]::new()
$script:runs = [Collections.Generic.List[object]]::new()
$script:mutants = [Collections.Generic.List[object]]::new()
$executionError = $null
function Check([bool]$Passed, [string]$Name, [string]$Detail = '') {
    $script:checks.Add([pscustomobject]@{ name = $Name; passed = $Passed; detail = $Detail })
    if ($Passed) { Write-Output "PASS $Name" } else { Write-Output "FAIL $Name = $Detail" }
}

# ---------------------------------------------------------------- frozen inputs
$inputNames = @(
    'etg-test-lab/offline/Gameplay/RealPlayProjectileInstanceArena.cs',
    'etg-test-lab/offline/Gameplay/ProjectileInstanceArenaTests.cs',
    'etg-test-lab/offline/Gameplay/RealPlayProjectileInstance.cs',
    'etg-test-lab/offline/Infrastructure/RealPlayProbe.cs',
    'etg-test-lab/offline/Infrastructure/run_real_play_probe.ps1',
    'etg-test-lab/probes/test_bashellisk_side_wave_native.ps1',
    'etg-test-lab/offline/Gameplay/test_bashellisk_side_wave_native_options.ps1',
    'etg-test-lab/fixtures/projectile-instances/bashellisk-side-wave.json')
$inputs = [Collections.Generic.List[object]]::new()
foreach ($name in $inputNames) {
    $path = [IO.Path]::GetFullPath((Join-Path $project ($name -replace '/', '\')))
    if (-not $path.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Input escaped the project: $name" }
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing offline input: $name" }
    $item = Get-Item -LiteralPath $path -Force
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Input is a reparse point: $name" }
    $inputs.Add([ordered]@{ name = $name; path = $path; bytes = [long]$item.Length; sha256 = (Get-FileHash -LiteralPath $path).Hash })
}
$inputs.Add([ordered]@{ name = 'etg-test-lab/support/game-dll/test_projectile_instance_arena.ps1'; path = $PSCommandPath
    bytes = [long](Get-Item -LiteralPath $PSCommandPath).Length; sha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash })
function Get-InputPath([string]$Name) {
    foreach ($entry in $inputs) { if ($entry.name -ceq $Name) { return $entry.path } }
    throw "Unknown input: $Name"
}
$arenaSource = Get-InputPath 'etg-test-lab/offline/Gameplay/RealPlayProjectileInstanceArena.cs'
$probeSource = Get-InputPath 'etg-test-lab/offline/Infrastructure/RealPlayProbe.cs'
$instanceSource = Get-InputPath 'etg-test-lab/offline/Gameplay/RealPlayProjectileInstance.cs'
$runnerSource = Get-InputPath 'etg-test-lab/offline/Infrastructure/run_real_play_probe.ps1'
$wrapperSource = Get-InputPath 'etg-test-lab/probes/test_bashellisk_side_wave_native.ps1'
$harnessSource = Get-InputPath 'etg-test-lab/offline/Gameplay/ProjectileInstanceArenaTests.cs'

function Compile-Harness {
    param([string]$Name, [string]$PlanSource, [string]$Root)
    $exe = Join-Path $Root ($Name + '.exe')
    $arguments = @('-nologo', '-codepage:65001', '-langversion:5', '-define:ETGM_ARENA_PLAN_ONLY', '-target:exe',
        "-out:$exe", '-r:System.dll', $PlanSource, $harnessSource)
    $text = (& $csc @arguments 2>&1 | Out-String)
    [IO.File]::WriteAllText((Join-Path $Root ($Name + '-compile.log')), $text)
    if ($LASTEXITCODE -ne 0) { return [pscustomobject]@{ ok = $false; exe = $exe; output = $text } }
    $script:generated.Add($exe)
    return [pscustomobject]@{ ok = $true; exe = $exe; output = $text }
}
function Invoke-Harness {
    param([string]$Name, [string]$Exe, [string[]]$SourceArguments, [string]$Root)
    $text = (& $Exe @SourceArguments 2>&1 | Out-String)
    $exit = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $Root ($Name + '.out')), $text)
    $script:runs.Add([ordered]@{ name = $Name; exit = $exit; sources = ($SourceArguments -join ' ')
        log = (Join-Path $Root ($Name + '.out')) })
    return [pscustomobject]@{ exit = $exit; output = $text }
}
function Copy-MutantSource {
    param([string]$Name, [string]$Source, [string]$Root, [object]$Swaps)
    $copy = Join-Path $Root ($Name + '.cs')
    $text = [IO.File]::ReadAllText($Source)
    foreach ($swap in @($Swaps)) {
        $from = [string]$swap.from
        $to = [string]$swap.to
        $count = ([regex]::Matches($text, [regex]::Escape($from))).Count
        if ($count -ne 1) { throw "Mutant anchor '$from' matched $count times in $Source." }
        $text = $text.Replace($from, $to)
    }
    [IO.File]::WriteAllText($copy, $text)
    $script:generated.Add($copy)
    return $copy
}

$sourceArguments = @($probeSource, $arenaSource, $instanceSource, $runnerSource, $wrapperSource)
try {
    # ------------------------------------------------------------ ① plan contract (real source)
    $real = Compile-Harness -Name 'arena-real' -PlanSource $arenaSource -Root $out
    Check $real.ok 'compile-real-plan' ($real.output -replace '\s+', ' ')
    if ($real.ok) {
        $run = Invoke-Harness -Name 'arena-real' -Exe $real.exe -SourceArguments $sourceArguments -Root $out
        Check ($run.exit -eq 0) 'run-real-plan-exit' "exit=$($run.exit)"
        Check ($run.output -match 'ARENA-CONTRACT checks=\d+ failures=0') 'run-real-plan-clean' ($run.output -replace '\s+', ' ')
        foreach ($name in @('plan-frozen-instance-id', 'plan-arena-default-off', 'plan-instance-rejected-when-wrong',
            'plan-frozen-guid', 'plan-all-cells-open-floor', 'plan-exit-shape', 'plan-clearance-floor',
            'plan-clearance-matches-oracle', 'plan-frozen-clearance',
            'plan-clearance-outruns-measured-requirement', 'plan-peer-identity-equal',
            'arena-prototype-before-hook', 'arena-hook-assigns-own-flow', 'arena-decorations-off',
            # #46: the runtime entry must select exactly the admission table's layout, and the room
            # the beam entry enters must really provide the beam's own measured requirement.
            'plan-runtime-entry-selects-the-admission-layout', 'plan-raiden-enters-the-long-room',
            'plan-beam-lane-requirement-is-the-measured-reach-plus-margin',
            'plan-beam-lane-holds-both-directions', 'plan-long-lane-covers-the-raiden-beam',
            'arena-runtime-entry-selects-from-the-admission-table',
            'arena-native-random-restored', 'arena-ownership-release', 'arena-prototype-owned-at-creation',
            'arena-flow-owned-at-creation', 'arena-single-current-flow-reference',
            'probe-arena-installed-in-awake-before-observation',
            'probe-arena-released-once-in-finish', 'instance-arena-fail-loud', 'instance-arena-checked-before-yield-and-fire',
            'instance-arena-in-evidence', 'instance-damage-authority-preserved', 'runner-arena-switch-default-off',
            'runner-arena-argument-gated', 'runner-arena-source-frozen-and-compiled', 'wrapper-arena-identity-enforced',
            'wrapper-arena-check-invoked',
            # g146: the native-cleanup capture contract, executed as real code (not Contains wiring)
            'cleanup-uncaptured-room-refused', 'cleanup-capture-active', 'cleanup-normal-unload-passes',
            'cleanup-live-prototype-still-bound-passes', 'cleanup-impostor-prototype-refused',
            'cleanup-captured-impostor-refused', 'cleanup-swapped-area-prototype-refused',
            'cleanup-room-prototype-replaced-refused', 'cleanup-capture-must-see-area-prototype',
            'cleanup-swapped-room-refused', 'cleanup-swapped-area-refused', 'cleanup-swapped-data-refused',
            'cleanup-swapped-dungeon-refused', 'cleanup-other-floor-refused',
            'cleanup-room-list-changed-refused', 'cleanup-room-replaced-refused', 'cleanup-entrance-lost-refused',
            'cleanup-wrong-room-index-refused', 'cleanup-wrong-prototype-index-refused',
            'cleanup-missing-prototype-index-refused', 'cleanup-drifted-area-name-refused',
            'cleanup-drifted-area-size-refused', 'cleanup-drifted-area-category-refused',
            'cleanup-drifted-prototype-refused', 'cleanup-repeated-cleanup-invalidated',
            'cleanup-reentrant-measurement-refused', 'cleanup-capture-failure-invalidated',
            'cleanup-foreign-floor-ignored', 'cleanup-reset-clears-capture',
            'cleanup-unrelated-empty-keeps-capture', 'cleanup-empty-repeat-invalidated',
            'cleanup-empty-replaced-data-invalidated', 'cleanup-empty-reused-data-invalidated',
            'cleanup-empty-missing-data-invalidated',
            'cleanup-observation-without-room-refused', 'cleanup-missing-observation-refused',
            'cleanup-plan-entrance-category-pinned', 'arena-cleanup-hook-is-read-only-postfix',
            'arena-cleanup-hook-installed', 'arena-cleanup-capture-read-only-and-guarded',
            'arena-capture-cleared-per-generation',
            'cleanup-resolver-private-overload', 'cleanup-resolver-does-not-advance',
            'cleanup-resolver-iterator-executable', 'cleanup-resolver-public-compatible',
            'cleanup-resolver-rejects-missing', 'cleanup-resolver-rejects-wrong-return',
            'cleanup-resolver-rejects-wrong-parameters', 'cleanup-resolver-rejects-static',
            'cleanup-resolver-rejects-generic', 'cleanup-resolver-rejects-null')) {
            Check ($run.output -match ("(?m)^PASS " + [regex]::Escape($name) + '\r?$')) "run-real-plan-pass-$name" 'check did not pass'
        }
    }
    else {
        Check $false 'run-real-plan-clean' 'the real plan did not compile; no contract could run'
    }

    # ------------------------------------------------------------ ② negative controls (mutated inputs)
    $planMutants = @(
        @{ name = 'mutant-plan-instance-id'; expected = 'plan-frozen-instance-id'
           swaps = @(@{ from = 'public const string InstanceId = "bashellisk-side-wave";'; to = 'public const string InstanceId = "enemy-ring";' }) },
        @{ name = 'mutant-plan-shrunk-arena'; expected = 'plan-clearance-floor'
           swaps = @(@{ from = 'public static readonly int RoomWidth = 40;'; to = 'public static readonly int RoomWidth = 4;' },
                     @{ from = 'public static readonly int RoomHeight = 30;'; to = 'public static readonly int RoomHeight = 3;' },
                     @{ from = 'public static readonly int ExitCellX0 = 19;'; to = 'public static readonly int ExitCellX0 = 1;' },
                     @{ from = 'public static readonly int ExitCellX1 = 20;'; to = 'public static readonly int ExitCellX1 = 2;' }) },
        # g146 负控：让"必须严格 ReferenceEquals 原型"退化为"同名即可"，同名假原型断言必须变红。
        @{ name = 'mutant-plan-impostor-admitted'; expected = 'cleanup-impostor-prototype-refused'
           swaps = @(@{ from = 'if (!object.ReferenceEquals(captured.Prototype, fixturePrototype))'; to = 'if (false)' },
                     @{ from = '{ failure = "the cleanup capture belongs to a different prototype object"; return false; }'; to = '{ failure = null; }' }) },
        # g146 负控：让重复清理不再显式作废，重入断言必须变红。
        @{ name = 'mutant-plan-repeated-cleanup-nameless'; expected = 'cleanup-repeated-cleanup-invalidated'
           swaps = @(@{ from = 'Invalidate("repeated-cleanup:" + Captures.ToString(CultureInfo.InvariantCulture));'; to = 'Invalidate(null);' }) },
        @{ name = 'mutant-plan-empty-cleanup-retained'; expected = 'cleanup-empty-repeat-invalidated'
           swaps = @(@{ from = 'Invalidate("repeated-cleanup-without-prototype");'; to = 'Ignored++;' }) },
        @{ name = 'mutant-cleanup-public-only'; expected = 'cleanup-resolver-private-overload'
           swaps = @(@{ from = 'BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,';
                        to = 'BindingFlags.Instance | BindingFlags.Public,' }) },
        @{ name = 'mutant-cleanup-any-return'; expected = 'cleanup-resolver-rejects-wrong-return'
           swaps = @(@{ from = 'method.ReturnType != typeof(IEnumerator)'; to = 'method.ReturnType == null' }) },
        # #46 负控：让运行时选择不再读准入表（即"改了表、运行时还是旧场地"那一类偏差），
        # "运行时入口读的就是表里的布局" 断言必须变红。
        @{ name = 'mutant-plan-selector-not-the-table'; expected = 'plan-runtime-entry-selects-the-admission-layout'
           swaps = @(@{ from = 'current = LayoutFor(instanceId);'; to = 'current = Default;' }) }
    )
    foreach ($mutant in $planMutants) {
        $copy = Copy-MutantSource -Name $mutant.name -Source $arenaSource -Root $out -Swaps $mutant.swaps
        $build = Compile-Harness -Name $mutant.name -PlanSource $copy -Root $out
        $script:mutants.Add([ordered]@{ name = $mutant.name; kind = 'plan'; expected = $mutant.expected; compiled = $build.ok })
        if (-not $build.ok) {
            Check $false ("mutant-compiled-" + $mutant.name) ($build.output -replace '\s+', ' ')
            continue
        }
        $result = Invoke-Harness -Name $mutant.name -Exe $build.exe -SourceArguments @() -Root $out
        Check ($result.exit -ne 0) ("mutant-fails-" + $mutant.name) "exit=$($result.exit)"
        Check ($result.output -match ("(?m)^FAIL " + [regex]::Escape($mutant.expected) + ' =')) `
            ("mutant-names-" + $mutant.name) "expected FAIL $($mutant.expected); output=$($result.output -replace '\s+', ' ')"
    }
    $sourceMutants = @(
        @{ name = 'mutant-source-instance-no-loud-fail'; expected = 'instance-arena-fail-loud'
           swaps = @(@{ from = 'InstanceFatal(instanceArenaIdentityOk, "FAIL_ARENA"'; to = 'InstanceFatal(true, "FAIL_ARENA"' }) },
        @{ name = 'mutant-source-runner-no-arena-arg'; expected = 'runner-arena-argument-gated'
           swaps = @() },
        @{ name = 'mutant-source-wrapper-no-arena-call'; expected = 'wrapper-arena-check-invoked'
           swaps = @(@{ from = 'Assert-NativeArenaIdentity -Native $native -Instance $Instance -Receipt $receipt';
                        to = 'Assert-NativeArenaIdentityRenamed -Native $native -Instance $Instance -Receipt $receipt' }) },
        # g146 负控：把清理捕获钩子换掉，安装断言必须变红。
        @{ name = 'mutant-source-arena-no-cleanup-hook'; expected = 'arena-cleanup-hook-installed'; source = 'arena'
           swaps = @(@{ from = 'hooks.Patch(cleanup, null, new HarmonyMethod(typeof(ProjectileInstanceArena).GetMethod("CleanupPostfix")), null);';
                        to = 'hooks.Patch(cleanup, null, new HarmonyMethod(typeof(ProjectileInstanceArena).GetMethod("Postfix")), null);' }) }
    )
    foreach ($mutant in $sourceMutants) {
        $swaps = $mutant.swaps
        if ($mutant.name -eq 'mutant-source-runner-no-arena-arg') {
            # 删除这一行（换行用正则容忍 CRLF/LF），使"参数只对已接纳实例下发"的断言必须变红。
            $runnerText = [IO.File]::ReadAllText($runnerSource)
            $pattern = "if \(\`$ProjectileInstanceArena\) \{ \`$argsList \+= @\('-etgm-projectile-arena','true'\) \}\r?\n"
            if (([regex]::Matches($runnerText, $pattern)).Count -ne 1) { throw 'Runner mutant anchor did not match once.' }
            $runnerCopy = Join-Path $out ($mutant.name + '.ps1')
            [IO.File]::WriteAllText($runnerCopy, ([regex]::Replace($runnerText, $pattern, '')))
            $script:generated.Add($runnerCopy)
            $mutantSources = @($probeSource, $arenaSource, $instanceSource, $runnerCopy, $wrapperSource)
        }
        else {
            # 变异目标槽位：默认沿用旧的 instance/wrapper 二选一，g146 起允许显式声明 arena。
            $slot = [string]$mutant.source
            if (-not $slot) { $slot = if ($mutant.name -eq 'mutant-source-instance-no-loud-fail') { 'instance' } else { 'wrapper' } }
            $target = switch ($slot) {
                'arena' { $arenaSource }
                'instance' { $instanceSource }
                'wrapper' { $wrapperSource }
                default { throw "Unknown mutant source slot: $slot" }
            }
            $copy = Copy-MutantSource -Name $mutant.name -Source $target -Root $out -Swaps $mutant.swaps
            $mutantSources = switch ($slot) {
                'arena' { @($probeSource, $copy, $instanceSource, $runnerSource, $wrapperSource) }
                'instance' { @($probeSource, $arenaSource, $copy, $runnerSource, $wrapperSource) }
                'wrapper' { @($probeSource, $arenaSource, $instanceSource, $runnerSource, $copy) }
            }
        }
        $script:mutants.Add([ordered]@{ name = $mutant.name; kind = 'source'; expected = $mutant.expected; compiled = $true })
        if (-not $real.ok) { continue }
        $result = Invoke-Harness -Name $mutant.name -Exe $real.exe -SourceArguments $mutantSources -Root $out
        Check ($result.exit -ne 0) ("mutant-fails-" + $mutant.name) "exit=$($result.exit)"
        Check ($result.output -match ("(?m)^FAIL " + [regex]::Escape($mutant.expected) + ' =')) `
            ("mutant-names-" + $mutant.name) "expected FAIL $($mutant.expected); output=$($result.output -replace '\s+', ' ')"
    }

    # ------------------------------------------------------------ ③ PowerShell AST contract (real scripts)
    function Test-RunnerArenaAst([string]$Text) {
        $tokens = $null; $errors = $null
        $ast = [Management.Automation.Language.Parser]::ParseInput($Text, [ref]$tokens, [ref]$errors)
        if ($errors.Count -gt 0 -or $null -eq $ast.ParamBlock) { return $false }
        $switch = @($ast.ParamBlock.Parameters | Where-Object {
            $_.Name.VariablePath.UserPath -ceq 'ProjectileInstanceArena' -and
            $_.StaticType.Name -ceq 'SwitchParameter' -and $null -eq $_.DefaultValue })
        if ($switch.Count -ne 1) { return $false }
        $gate = @($ast.FindAll({
            param($node)
            $node -is [Management.Automation.Language.IfStatementAst] -and
                $node.Extent.Text -match '\$ProjectileInstanceArena' -and
                $node.Extent.Text -match '\bthrow\b' -and $node.Extent.Text -match 'bashellisk-side-wave'
        }, $true))
        if ($gate.Count -ne 1) { return $false }
        return ($ast.Extent.Text -match "if \(\`$ProjectileInstanceArena\) \{ \`$argsList \+= @\('-etgm-projectile-arena','true'\) \}")
    }
    function Test-WrapperArenaAst([string]$Text) {
        $tokens = $null; $errors = $null
        $ast = [Management.Automation.Language.Parser]::ParseInput($Text, [ref]$tokens, [ref]$errors)
        if ($errors.Count -gt 0) { return $false }
        $functions = @($ast.FindAll({
            param($node)
            $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq 'Assert-NativeArenaIdentity'
        }, $true))
        if ($functions.Count -ne 1) { return $false }
        $calls = @($ast.FindAll({
            param($node)
            $node -is [Management.Automation.Language.CommandAst] -and
                $node.GetCommandName() -ceq 'Assert-NativeArenaIdentity'
        }, $true))
        if ($calls.Count -ne 1) { return $false }
        $arguments = @($ast.FindAll({
            param($node)
            $node -is [Management.Automation.Language.ArrayLiteralAst] -and $node.Extent.Text -match 'run_real_play_probe\.ps1'
        }, $true))
        if ($arguments.Count -ne 1) { return $false }
        return ($arguments[0].Extent.Text -match "-ProjectileInstanceArena")
    }
    $runnerText = [IO.File]::ReadAllText($runnerSource)
    $wrapperText = [IO.File]::ReadAllText($wrapperSource)
    Check (Test-RunnerArenaAst $runnerText) 'ast-runner-arena-switch-and-gate' 'runner AST contract'
    Check (Test-WrapperArenaAst $wrapperText) 'ast-wrapper-arena-check' 'wrapper AST contract'
    $runnerMutant = $runnerText.Replace('[switch]$ProjectileInstanceArena,', '[switch]$ProjectileInstanceArena = $true,')
    Check (-not (Test-RunnerArenaAst $runnerMutant)) 'ast-runner-mutant-rejected' 'a defaulted arena switch must fail the AST contract'
    $wrapperMutant = $wrapperText.Replace("-ProjectileInstanceArena'", "-NoArenaIdentity'")
    Check (-not (Test-WrapperArenaAst $wrapperMutant)) 'ast-wrapper-mutant-rejected' 'a wrapper that stops requesting the arena must fail the AST contract'

    # ------------------------------------------------------------ ④ 真实执行 wrapper 的场地身份函数
    # 与既有 options 用例同一手法：把 wrapper 里的**真实函数**抽出来执行，只把文件/进程边界换成内存。
    # 这样"两端身份必须相等、任一端没自证就判红"在原生运行之前就已经被真跑过一遍。
    $wrapperTokens = $null; $wrapperErrors = $null
    $wrapperAst = [Management.Automation.Language.Parser]::ParseInput($wrapperText, [ref]$wrapperTokens, [ref]$wrapperErrors)
    $arenaFunctions = @($wrapperAst.FindAll({
        param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq 'Assert-NativeArenaIdentity'
    }, $true))
    $arenaSelfTest = {
        param([string]$FunctionText, [hashtable]$HostEvidence, [hashtable]$ClientEvidence)
        function Get-Content {
            param([Parameter(Position = 0)][string]$LiteralPath, [switch]$Raw)
            if ($LiteralPath -like '*A\projectile-instance.json') { return ($HostEvidence | ConvertTo-Json -Depth 6 -Compress) }
            if ($LiteralPath -like '*B\projectile-instance.json') { return ($ClientEvidence | ConvertTo-Json -Depth 6 -Compress) }
            throw "Unexpected evidence read: $LiteralPath"
        }
        . ([scriptblock]::Create($FunctionText))
        $receipt = [ordered]@{ status = 'NATIVE_OBSERVED_REVIEW_REQUIRED'; arenaRequested = $false; arenaIdentityMatch = $false }
        try {
            Assert-NativeArenaIdentity -Native 'native' -Instance 'bashellisk-side-wave' -Receipt $receipt
            return [pscustomobject]@{ threw = $false; status = $receipt.status
                requested = $receipt.arenaRequested; match = $receipt.arenaIdentityMatch; error = $null }
        }
        catch {
            return [pscustomobject]@{ threw = $true; status = $receipt.status
                requested = $receipt.arenaRequested; match = $receipt.arenaIdentityMatch; error = $_.Exception.Message }
        }
    }
    # 两端证据用同一套默认字段构造：变体只覆盖需要的键（哈希表相加在 PowerShell 里遇重复键会直接报错）。
    $arenaEvidenceDefaults = @{ schema = 1; instanceId = 'bashellisk-side-wave'; issue = 33; checks = @(@{ passed = $true })
        arenaRequested = $true; arenaIdentityOk = $true; arenaEntrance = $true
        arenaIdentity = 'name=T00ARENA33 guid=etgm-arena33-g138-77c98dcc6f820dcc roomId=1900348985 size=40x30 category=ENTRANCE'
        arenaLayoutHash = 'A1B2C3D4'; arenaRoomIndex = 3; arenaPrototypeIndex = 2
        arenaOpenCells = 1200; arenaTotalCells = 1200 }
    function New-ArenaPeerEvidence([string]$Role, [hashtable]$Overrides) {
        $peer = @{}
        foreach ($key in $arenaEvidenceDefaults.Keys) { $peer[$key] = $arenaEvidenceDefaults[$key] }
        $peer['role'] = $Role
        if ($null -ne $Overrides) { foreach ($key in $Overrides.Keys) { $peer[$key] = $Overrides[$key] } }
        return $peer
    }
    if ($arenaFunctions.Count -ne 1) {
        Check $false 'wrapper-selftest-extracted' "expected one Assert-NativeArenaIdentity, found $($arenaFunctions.Count)"
    }
    else {
        $functionText = $arenaFunctions[0].Extent.Text
        $selfTestCases = @(
            @{ name = 'identical'; reject = $false; overrides = $null },
            @{ name = 'different-guid'; reject = $true; overrides = @{ arenaIdentity = 'name=T00ARENA33 guid=other' } },
            @{ name = 'different-room-index'; reject = $true; overrides = @{ arenaRoomIndex = 4 } },
            @{ name = 'different-layout'; reject = $true; overrides = @{ arenaLayoutHash = 'FFFFFFFF' } },
            @{ name = 'peer-not-requested'; reject = $true; overrides = @{ arenaRequested = $false } },
            @{ name = 'peer-not-the-entrance'; reject = $true; overrides = @{ arenaEntrance = $false } },
            @{ name = 'peer-identity-unproven'; reject = $true; overrides = @{ arenaIdentityOk = $false } },
            @{ name = 'zero-layout-index'; reject = $true; overrides = @{ arenaLayoutHash = '00000000' } },
            @{ name = 'cell-count-differs'; reject = $true; overrides = @{ arenaOpenCells = 1199 } },
            @{ name = 'no-arena-fields'; reject = $true; overrides = $null; bare = $true },
            @{ name = 'missing-room-index'; reject = $true; removeBoth = 'arenaRoomIndex' },
            @{ name = 'missing-prototype-index'; reject = $true; removeBoth = 'arenaPrototypeIndex' },
            @{ name = 'null-room-index'; reject = $true; both = @{ arenaRoomIndex = $null } },
            @{ name = 'string-room-index'; reject = $true; both = @{ arenaRoomIndex = '0' } },
            @{ name = 'fractional-room-index'; reject = $true; both = @{ arenaRoomIndex = 0.5 } },
            @{ name = 'string-requested'; reject = $true; both = @{ arenaRequested = 'true' } },
            @{ name = 'whitespace-identity'; reject = $true; both = @{ arenaIdentity = ' ' } },
            @{ name = 'invalid-layout-hash'; reject = $true; both = @{ arenaLayoutHash = 'not-a-hash' } }
        )
        foreach ($case in $selfTestCases) {
            $hostEvidence = New-ArenaPeerEvidence 'A' $null
            $clientEvidence = if ($case.bare) { @{ schema = 1; instanceId = 'bashellisk-side-wave'; role = 'B'; issue = 33 } }
                else { New-ArenaPeerEvidence 'B' $case.overrides }
            if ($case.removeBoth) {
                $hostEvidence.Remove($case.removeBoth)
                $clientEvidence.Remove($case.removeBoth)
            }
            if ($case.both) {
                foreach ($key in $case.both.Keys) {
                    $hostEvidence[$key] = $case.both[$key]
                    $clientEvidence[$key] = $case.both[$key]
                }
            }
            $outcome = & $arenaSelfTest -FunctionText $functionText -HostEvidence $hostEvidence -ClientEvidence $clientEvidence
            Check ($outcome.threw -eq $case.reject) ("wrapper-selftest-" + $case.name + "-verdict") `
                ("threw=$($outcome.threw) status=$($outcome.status) error=$($outcome.error)")
            if ($case.reject) {
                Check ($outcome.status -ceq 'FAIL_ARENA_IDENTITY' -and -not $outcome.match) `
                    ("wrapper-selftest-" + $case.name + "-status") ("status=$($outcome.status) match=$($outcome.match)")
            }
            else {
                Check (-not $outcome.threw -and $outcome.match -and $outcome.requested `
                    -and $outcome.status -ceq 'NATIVE_OBSERVED_REVIEW_REQUIRED') `
                    ("wrapper-selftest-" + $case.name + "-status") ("status=$($outcome.status) match=$($outcome.match)")
            }
        }
    }
}
catch {
    $executionError = $_.Exception.ToString()
}
finally {
    # Only registered files in this fresh output are eligible; stop on the first refusal.
    $deleted = [Collections.Generic.List[object]]::new()
    $cleanupError = $null
    $beforeBytes = [long]((Get-ChildItem -LiteralPath $out -File -Force | Measure-Object Length -Sum).Sum)
    try {
        $live = @(Get-Process | Where-Object {
            $_.Path -and $_.Path.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)
        })
        if ($live.Count) { throw 'An output executable is still running.' }
        $ancestor = Get-Item -LiteralPath $out -Force
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor.' }
            $ancestor = $ancestor.Parent
        }
        foreach ($path in $script:generated) {
            $full = [IO.Path]::GetFullPath($path)
            if (-not $full.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase) -or
                [IO.Path]::GetDirectoryName($full) -ine $out) { throw 'Generated target escaped the output.' }
            if (-not (Test-Path -LiteralPath $full -PathType Leaf)) { continue }
            $item = Get-Item -LiteralPath $full -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse generated target.' }
            if (@('.cs', '.exe', '.ps1') -notcontains $item.Extension) { throw 'Unknown generated target.' }
            $row = [ordered]@{ path = $full; bytes = [long]$item.Length
                sha256 = (Get-FileHash -LiteralPath $full).Hash }
            Remove-Item -LiteralPath $full -Force -ErrorAction Stop
            $deleted.Add($row)
        }
    }
    catch {
        $cleanupError = $_.Exception.ToString()
    }
    $inputDrift = @()
    foreach ($entry in $inputs) {
        if (-not (Test-Path -LiteralPath $entry.path)) { $inputDrift += ($entry.name + ':missing') ; continue }
        $now = (Get-FileHash -LiteralPath $entry.path).Hash
        if ($now -cne $entry.sha256) { $inputDrift += ($entry.name + ':changed') }
    }
    $remaining = @(Get-ChildItem -LiteralPath $out -File -Force | ForEach-Object {
        [ordered]@{ path = $_.FullName; bytes = [long]$_.Length } })
    $remainingBytes = [long](($remaining | ForEach-Object { $_.bytes } | Measure-Object -Sum).Sum)
    $failed = @($script:checks | Where-Object { -not $_.passed })
    $receipt = [ordered]@{
        schema = 1; issue = 33; mode = 'Offline'
        status = if ($executionError) { 'FAIL_EXECUTION' }
            elseif ($inputDrift.Count) { 'FAIL_INPUT_DRIFT' }
            elseif ($script:checks.Count -eq 0) { 'FAIL_NO_CHECKS' }
            elseif ($failed.Count) { 'FAIL_CONTRACT' }
            else { 'PASS_CONTRACT_ONLY' }
        error = $executionError
        checks = $script:checks.Count; failed = $failed.Count
        failures = @($failed | ForEach-Object { [ordered]@{ name = $_.name; detail = $_.detail } })
        inputs = $inputs; inputDrift = $inputDrift
        checkList = @($script:checks | ForEach-Object { [ordered]@{ name = $_.name; passed = $_.passed } })
        runs = $script:runs; mutants = $script:mutants
        compiler = $csc; compilerSha256 = (Get-FileHash -LiteralPath $csc).Hash
        powerShell = $PSVersionTable.PSVersion.ToString(); powerShellPath = (Get-Process -Id $PID).Path
        cleanup = [ordered]@{ bytesBefore = $beforeBytes; deleted = $deleted
            status = $(if ($cleanupError) { 'BLOCKED' } else { 'CLEANED' }); error = $cleanupError
            deletedBytes = [long](($deleted | ForEach-Object { $_.bytes } | Measure-Object -Sum).Sum)
            remaining = $remaining; bytesAfter = $remainingBytes
            retainedPurpose = [ordered]@{
                'result.json' = 'this lightweight receipt'
                '*-compile.log' = 'real compiler output per built harness'
                '*.out' = 'real harness stdout per run, including every FAIL line'
            }
            boundary = 'Only this round''s registered generated CS/EXE/PS1 files are removed; input identities, mutation definitions in the runner, logs and this receipt retain the evidence.' }
        nativeExecuted = $false; nativeClaim = 'never'
        boundary = 'Offline contract only: it proves the fixture arena plan, its identity/index wiring and the loud-failure gates, and it never claims Unity generation, the original WaveBullet trajectory, performance or #33 closure.'
        completedAt = (Get-Date).ToString('o')
    }
    $receipt | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    $leftover = @(Get-Process -Name EtG -ErrorAction SilentlyContinue | ForEach-Object Id)
    if ($leftover.Count -gt 0) { Write-Output ("WARNING game process present: " + ($leftover -join ',')) }
    $global:ARENA_RECEIPT = $receipt
}
$receipt = $global:ARENA_RECEIPT
[pscustomobject]@{ status = $receipt.status; checks = $receipt.checks; failed = $receipt.failed
    runExit = @($receipt.runs | ForEach-Object { $_.exit }); cleanupDeleted = @($receipt.cleanup.deleted).Count
    cleanupDeletedBytes = $receipt.cleanup.deletedBytes; cleanupBytesAfter = $receipt.cleanup.bytesAfter
    inputDrift = @($receipt.inputDrift).Count } | ConvertTo-Json -Compress
if ($receipt.status -cne 'PASS_CONTRACT_ONLY') { exit 1 }
Write-Output ("ARENA-OFFLINE-OUT " + (Join-Path $out 'result.json'))
