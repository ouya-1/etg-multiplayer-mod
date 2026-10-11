<#
    test_env_vis_cross_end.ps1 - `env_vis_cross_end.ps1` 的离线反例套件（不起游戏、不跑 runner、不碰 src）

    在 build/next-round/env-vis-test-<ts>/ 下造合成 run（每个 = A/B/C/D 四份 player.log，行格式与真实
    BepInEx 日志一致：`[Info   :EtG Multiplayer] [env-vis cart] ...`），逐个调门禁，既断输出行也断退出码。
    每个用例都额外塞无关噪声行（`[Info   :BepInEx] ...`、`room-pres ...`、`JAMMED: ...`）证明解析器
    只认 `[env-vis <kind>]` 汇总行。

    用例分层（写在每行的 kind= 上）：
      kind=red        —— 必须判红（退出码 1）
      kind=accounting —— 跨端只差黄色读数：必须判绿（退出码 0）+ 落记账行
      kind=agree      —— 必须判绿（含抗抖动：两辆车的行序不同 / 同一行重复三次）
    另外 9 例专打 trap 的关系式判据与 kind 缺行口径（两条可红关系式各一个红例：misses 与 suppress
    同现、跨端缺口 replica-shortfall；一个"末拍时序差"绿例；surplus 抑制量、skip 无 misses、
    skip 有 misses 三个记账例；`-RequireKinds` 下缺行判红例；四端都没有该 kind 时声明缺口例）。

    只断这两件东西：门禁的 stdout 行与退出码。
#>
param([string]$OutputDirectory = '')

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\env-vis-test-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$script:Out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $script:Out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) {
    throw ('Output must be under build/next-round: ' + $script:Out)
}
if (Test-Path -LiteralPath $script:Out) { throw ('Attempt exists, preserved: ' + $script:Out) }
$null = New-Item -ItemType Directory -Path $script:Out

$script:Gate = Join-Path $PSScriptRoot 'env_vis_cross_end.ps1'
if (-not (Test-Path -LiteralPath $script:Gate)) { throw ('gate script not found: ' + $script:Gate) }
$script:Utf8Bom = New-Object System.Text.UTF8Encoding($true)
$script:Roles = @('A', 'B', 'C', 'D')
$script:PaneLocal = @{ A = '0'; B = '1'; C = '2'; D = '3' }
$script:PaneRole = @{ A = 'driver'; B = 'pax'; C = 'pax'; D = 'pax' }
$script:Prefix = '[Info   :EtG Multiplayer] '
$script:CartTemplate1 = '[env-vis cart] tag=@TAG key=@KEY riders=0 driver=0 local=@LOCAL role=@ROLE occ=occupied vis=occupied spriteH=-0.6 childH=-2.5 childPerp=1 clip=minecart_roll_H_A fps=30.0 step=0.12 restate=1 mirror=0.001 lkey=@KEY rkey=12 rcalls=480 dcalls=240 settled=1 en=1 bhist=restating:480 bail=restating cargo=-'
$script:CartTemplate2 = '[env-vis cart] tag=@TAG key=@KEY riders=1,0 driver=1 local=@LOCAL role=none occ=occupied vis=occupied spriteH=-1.25 childH=-2.5 childPerp=1 clip=minecart_roll_V_A fps=30.0 step=0.05 restate=0 mirror=0.002 lkey=@KEY rkey=9 rcalls=300 dcalls=150 settled=1 en=1 bhist=restating:300 bail=restating cargo=0.031'
$script:TurretTemplate = '[env-vis turret] tag=@TAG name=CartTurret(Clone) at=12.5,-3.0 active=1 aim=45.0 wrote=1 aimSlot=0 writes=4 fires=2 suppress=0 replicaTotal=2 skip=0'

function Get-CartLine {
    param([string]$Tag, [string]$Key = '1', [hashtable]$Override = @{})
    $template = $script:CartTemplate1
    if ($Key -eq '2') { $template = $script:CartTemplate2 }
    $line = $script:Prefix + $template
    $line = $line.Replace('@TAG', $Tag).Replace('@KEY', $Key).Replace('@LOCAL', $script:PaneLocal[$Tag]).Replace('@ROLE', $script:PaneRole[$Tag])
    foreach ($field in @($Override.Keys)) {
        $line = $line -replace ([regex]::Escape($field + '=') + '[^\s]*'), ($field + '=' + [string]$Override[$field])
    }
    return $line
}

function Get-TurretLine {
    param([string]$Tag, [hashtable]$Override = @{})
    $line = ($script:Prefix + $script:TurretTemplate).Replace('@TAG', $Tag)
    foreach ($field in @($Override.Keys)) {
        $line = $line -replace ([regex]::Escape($field + '=') + '[^\s]*'), ($field + '=' + [string]$Override[$field])
    }
    return $line
}

function Get-TrapLine {
    param([string]$Tag, [switch]$IsHost, [int]$HostShots = 3, [int]$Suppress = 5, [int]$ReplicaTotal = 5,
        [int]$Skip = 0, [int]$Replicas = 1, [int]$Index = 2, [int]$Scans = 1, [int]$Misses = 0, [int]$Authority = 1)
    $role = 'client'
    if ($IsHost) { $role = 'host' }
    # 主机端不累加 suppress/replicaTotal/replicas（那三列只在客户端长）=> 主机缺省是 0
    if ($IsHost -and -not $PSBoundParameters.ContainsKey('Suppress')) { $Suppress = 0 }
    if ($IsHost -and -not $PSBoundParameters.ContainsKey('ReplicaTotal')) { $ReplicaTotal = 0 }
    if ($IsHost -and -not $PSBoundParameters.ContainsKey('Replicas')) { $Replicas = 0 }
    return $script:Prefix + '[env-vis trap] tag=' + $Tag + ' role=' + $role + ' hostShots=' + $HostShots +
        ' suppress=' + $Suppress + ' replicaTotal=' + $ReplicaTotal + ' skip=' + $Skip +
        ' replicas=' + $Replicas + ' index=' + $Index + ' scans=' + $Scans +
        ' misses=' + $Misses + ' authority=' + $Authority
}

# 无关行：真实日志里同屏出现的东西，一条都不许被当成判据
function Get-Noise {
    param([string]$Tag)
    return @(
        ('[Info   :BepInEx] Chainloader startup complete'),
        ($script:Prefix + 'room-pres tag=' + $Tag + ' floor=1 caustics=1 reflect=1'),
        ($script:Prefix + 'JAMMED: key=57 slot=0 curseMean=0 roll=0.2469 jammed=0')
    )
}

# 无 kind 的卷总行（`[env-vis] tag=… carts=N`）：门禁必须完全无视它
function Get-RollupLine {
    param([string]$Tag, [string]$Carts = '2')
    return $script:Prefix + '[env-vis] tag=' + $Tag + ' carts=' + $Carts + ' restates=3 depthWrites=1 wheelPlays=2 wheelStops=0'
}

# 两条 trap 事件行（产品 `EtgMultiplayerProjectiles.cs:155,168` 打印，不是判据行）
function Get-TrapEventLines {
    param([string]$Tag)
    return @(
        ($script:Prefix + '[env-vis trap] Trap turret shot suppressed on this end (TrapBank): the host owns this bullet, suppress=5 replicaTotal=5 skip=0 hash=1234'),
        ($script:Prefix + '[env-vis trap] Trap turret shot authored by the host (TrapBank): hash=1234 shots=11')
    )
}

function New-Run {
    param([string]$Name, [hashtable]$Logs)
    $dir = Join-Path $script:Out $Name
    $null = New-Item -ItemType Directory -Path $dir -Force
    foreach ($role in $script:Roles) {
        $roleDir = Join-Path $dir $role
        $null = New-Item -ItemType Directory -Path $roleDir -Force
        if (-not $Logs.ContainsKey($role)) { continue }
        $lines = @($Logs[$role])
        if ($lines.Count -eq 0) { continue }
        $text = [string]::Join("`r`n", $lines) + "`r`n"
        [IO.File]::WriteAllText((Join-Path $roleDir 'player.log'), $text, $script:Utf8Bom)
    }
    return $dir
}

function Invoke-Gate {
    param([string]$Run, [string]$AccountingPath = '', [string[]]$RequireKinds = @(), [switch]$Quiet)
    $arguments = @{ Run = $Run }
    if ($AccountingPath) { $arguments['AccountingPath'] = $AccountingPath }
    if ($RequireKinds.Count -gt 0) { $arguments['RequireKinds'] = $RequireKinds }
    if ($Quiet) { $arguments['Quiet'] = $true }
    $output = & $script:Gate @arguments 2>&1
    $exitCode = $LASTEXITCODE
    $lines = New-Object System.Collections.Generic.List[string]
    foreach ($item in @($output)) { $lines.Add([string]$item) }
    return [pscustomobject]@{ Exit = $exitCode; Lines = $lines; Text = [string]::Join("`n", $lines) }
}

function Test-AccountingFile {
    param([string]$Path, [string]$Needle)
    $problems = New-Object System.Collections.Generic.List[string]
    $summary = 'missing'
    if (-not (Test-Path -LiteralPath $Path)) {
        $problems.Add('accounting file missing: ' + $Path)
    }
    else {
        $rows = [IO.File]::ReadAllLines($Path, [Text.Encoding]::UTF8)
        if ($rows.Length -lt 1) { $problems.Add('accounting file carries no header') }
        else {
            $expectedHeader = 'run' + "`t" + 'kind' + "`t" + 'source' + "`t" + 'reading'
            if ($rows[0] -ne $expectedHeader) {
                $problems.Add('accounting header is [' + $rows[0] + '] expected [' + $expectedHeader + ']')
            }
            $dataRows = @($rows | Select-Object -Skip 1 | Where-Object { $_ -ne '' })
            $summary = 'header=1 dataRows=' + $dataRows.Count
            if ($dataRows.Count -lt 1) { $problems.Add('accounting file carries no data row') }
            else {
                $matching = @($dataRows | Where-Object { $_ -like ('*' + $Needle + '*') })
                $summary = $summary + ' rowsMentioning[' + $Needle + ']=' + $matching.Count
                if ($matching.Count -lt 1) { $problems.Add('no accounting row mentions ' + $Needle) }
            }
        }
    }
    return [pscustomobject]@{ Problems = $problems; Summary = $summary }
}

function Get-RunChecks {
    param([object]$Run, [int]$ExpectedExit, [string[]]$MustMatch, [string[]]$MustNotMatch)
    $problems = New-Object System.Collections.Generic.List[string]
    $summary = 'exit=' + $Run.Exit
    if ($Run.Exit -ne $ExpectedExit) { $problems.Add('exit=' + $Run.Exit + ' expected=' + $ExpectedExit) }
    foreach ($needle in $MustMatch) {
        if ($Run.Text.Contains($needle)) { $summary += ' has[' + $needle + ']' }
        else { $summary += ' MISSING[' + $needle + ']'; $problems.Add('missing line fragment: ' + $needle) }
    }
    foreach ($needle in $MustNotMatch) {
        if ($Run.Text.Contains($needle)) {
            $summary += ' UNEXPECTED[' + $needle + ']'
            $problems.Add('unexpected line fragment: ' + $needle)
        }
    }
    return [pscustomobject]@{ Problems = $problems; Summary = $summary }
}

$script:Results = New-Object System.Collections.Generic.List[object]

function Add-CaseResult {
    param([string]$Name, [string]$CaseKind, [string]$Expected, [object]$Run, [int]$ExpectedExit,
        [string[]]$MustMatch = @(), [string[]]$MustNotMatch = @(),
        [string]$AccountingPath = '', [string]$AccountingNeedle = '',
        [object]$SecondRun = $null, [int]$SecondExpectedExit = 0,
        [string[]]$SecondMustMatch = @(), [string[]]$SecondMustNotMatch = @())
    $problems = New-Object System.Collections.Generic.List[string]
    $first = Get-RunChecks -Run $Run -ExpectedExit $ExpectedExit -MustMatch $MustMatch -MustNotMatch $MustNotMatch
    foreach ($problem in $first.Problems) { $problems.Add($problem) }
    $actual = $first.Summary
    if ($null -ne $SecondRun) {
        $second = Get-RunChecks -Run $SecondRun -ExpectedExit $SecondExpectedExit -MustMatch $SecondMustMatch -MustNotMatch $SecondMustNotMatch
        foreach ($problem in $second.Problems) { $problems.Add('quiet-run: ' + $problem) }
        $actual += ' || quiet-run ' + $second.Summary
    }
    if ($AccountingNeedle) {
        $accounting = Test-AccountingFile -Path $AccountingPath -Needle $AccountingNeedle
        $actual += ' || accounting ' + $accounting.Summary
        foreach ($problem in $accounting.Problems) { $problems.Add($problem) }
    }
    $ok = ($problems.Count -eq 0)
    if (-not $ok) { $actual += ' | ' + [string]::Join('; ', $problems) }
    $verdict = 'MISMATCH'
    if ($ok) { $verdict = 'OK' }
    $script:Results.Add([pscustomobject]@{ Name = $Name; Kind = $CaseKind; Ok = $ok })
    Write-Output ('ENV-VIS-TEST-CASE ' + $Name + ' kind=' + $CaseKind + ' expected="' + $Expected +
        '" actual="' + $actual + '" ' + $verdict)
}

# ===========================================================================
# 用例 1（agree）：四端逐字相同，只有 D 端两辆矿车的行序不同 => 绿
#                   同一次跑里再验 -Quiet 只压 AGREE 行、不压 ACCOUNTED 行
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $first = Get-CartLine -Tag $role -Key '1'
    $second = Get-CartLine -Tag $role -Key '2'
    if ($role -eq 'D') { $lines += $second; $lines += $first }
    else { $lines += $first; $lines += $second }
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) }
    else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case1 = New-Run -Name 'c1-cart-order-and-quiet' -Logs $logs
$run1 = Invoke-Gate -Run $case1
$run1Quiet = Invoke-Gate -Run $case1 -Quiet
Add-CaseResult -Name 'c1-cart-order-agree' -CaseKind 'agree' `
    -Expected 'exit=0 + AGREE kind=cart + AGREE kind=turret + CROSS-END-OK; -Quiet keeps exit 0, drops AGREE, keeps ACCOUNTED' `
    -Run $run1 -ExpectedExit 0 `
    -MustMatch @('ENV-VIS-AGREE kind=cart', 'ENV-VIS-AGREE kind=turret', 'ENV-VIS-CROSS-END-OK kinds=3 gated=2') `
    -MustNotMatch @('ENV-VIS-DIVERGE', 'ENV-VIS-CROSS-END-FAIL') `
    -SecondRun $run1Quiet -SecondExpectedExit 0 `
    -SecondMustMatch @('ENV-VIS-ACCOUNTED', 'ENV-VIS-CROSS-END-OK') `
    -SecondMustNotMatch @('ENV-VIS-AGREE')

# ===========================================================================
# 用例 2（red）：一端（D）的 turret `aim=` 不同 => 红，且点名 aim
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $aim = '45.0'
    if ($role -eq 'D') { $aim = '46.0' }
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-CartLine -Tag $role -Key '2')
    $lines += (Get-TurretLine -Tag $role -Override @{ aim = $aim })
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case2 = New-Run -Name 'c2-turret-aim-diverge' -Logs $logs
$run2 = Invoke-Gate -Run $case2
Add-CaseResult -Name 'c2-turret-aim-diverge' -CaseKind 'red' `
    -Expected 'exit=1 + DIVERGE kind=turret field=aim + CROSS-END-FAIL' `
    -Run $run2 -ExpectedExit 1 `
    -MustMatch @('ENV-VIS-DIVERGE kind=turret', 'field=aim', 'expected=45.0', 'actual=46.0', 'ENV-VIS-CROSS-END-FAIL kinds=turret') `
    -MustNotMatch @('ENV-VIS-CROSS-END-OK')

# ===========================================================================
# 用例 3（accounting）：四端只差黄色读数（cart `cargo=` / turret `writes=`）=> 绿 + 落记账行
#                      （默认记账路径 <Run>/gate-accounting.tsv，不传 -AccountingPath）
# ===========================================================================
$logs = @{}
$cargo = @{ A = '-'; B = '0.031'; C = '0.044'; D = '0.052' }
$writes = @{ A = '4'; B = '5'; C = '6'; D = '7' }
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1' -Override @{ cargo = $cargo[$role] })
    $lines += (Get-CartLine -Tag $role -Key '2')
    $lines += (Get-TurretLine -Tag $role -Override @{ writes = $writes[$role] })
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case3 = New-Run -Name 'c3-accounted-only' -Logs $logs
$run3 = Invoke-Gate -Run $case3
Add-CaseResult -Name 'c3-accounted-only-is-green' -CaseKind 'accounting' `
    -Expected 'exit=0 + ACCOUNTED cart cargo=… + gate-accounting.tsv header + >=1 row mentioning cargo' `
    -Run $run3 -ExpectedExit 0 `
    -MustMatch @('ENV-VIS-ACCOUNTED kind=cart field=cargo', 'ENV-VIS-CROSS-END-OK', 'ENV-VIS-ACCOUNTED kind=turret field=writes') `
    -MustNotMatch @('ENV-VIS-DIVERGE', 'ENV-VIS-CROSS-END-FAIL') `
    -AccountingPath (Join-Path $case3 'gate-accounting.tsv') -AccountingNeedle 'cart cargo='

# ===========================================================================
# 用例 4（red）：D 端一行 `[env-vis trap]` 都没有 => 红（缺证据），点名 NOT-RUN
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-CartLine -Tag $role -Key '2')
    $lines += (Get-TurretLine -Tag $role)
    if ($role -ne 'D') {
        if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    }
    $logs[$role] = $lines
}
$case4 = New-Run -Name 'c4-trap-not-run-on-D' -Logs $logs
$run4 = Invoke-Gate -Run $case4
Add-CaseResult -Name 'c4-trap-never-emitted' -CaseKind 'red' `
    -Expected 'exit=1 + NOT-RUN kind=trap role=D + CROSS-END-FAIL kinds=trap' `
    -Run $run4 -ExpectedExit 1 `
    -MustMatch @('ENV-VIS-NOT-RUN kind=trap role=D', 'ENV-VIS-CROSS-END-FAIL kinds=trap') `
    -MustNotMatch @('ENV-VIS-NOT-RUN kind=cart', 'ENV-VIS-NOT-RUN kind=turret', 'ENV-VIS-CROSS-END-OK')

# ===========================================================================
# 用例 5（agree）：四端都带无 kind 的卷总行（carts= 各端不同）与无关噪声 => 仍然绿
# ===========================================================================
$logs = @{}
$rollups = @{ A = '2'; B = '3'; C = '4'; D = '5' }
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-RollupLine -Tag $role -Carts $rollups[$role])
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-CartLine -Tag $role -Key '2')
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case5 = New-Run -Name 'c5-rollup-and-noise-ignored' -Logs $logs
$run5 = Invoke-Gate -Run $case5
Add-CaseResult -Name 'c5-rollup-line-not-compared' -CaseKind 'agree' `
    -Expected 'exit=0 + CROSS-END-OK + no DIVERGE (the kind-less [env-vis] carts= values differ per end)' `
    -Run $run5 -ExpectedExit 0 `
    -MustMatch @('ENV-VIS-CROSS-END-OK', 'ENV-VIS-AGREE kind=cart', 'ENV-VIS-KEYS kind=cart roles=4 keys=2 lines=8') `
    -MustNotMatch @('ENV-VIS-DIVERGE', 'ENV-VIS-CROSS-END-FAIL')

# ===========================================================================
# 用例 6（agree）：`tag=`（以及 cart 的本端 `local=`/`role=`）逐端不同，其它逐字相同 => 绿
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-CartLine -Tag $role -Key '2')
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case6 = New-Run -Name 'c6-per-end-identity-columns' -Logs $logs
$run6 = Invoke-Gate -Run $case6
Add-CaseResult -Name 'c6-tag-not-compared' -CaseKind 'agree' `
    -Expected 'exit=0 + AGREE kind=cart/turret (tag=, local=, role= differ per end by design)' `
    -Run $run6 -ExpectedExit 0 `
    -MustMatch @('ENV-VIS-AGREE kind=cart', 'ENV-VIS-AGREE kind=turret', 'ENV-VIS-CROSS-END-OK') `
    -MustNotMatch @('ENV-VIS-DIVERGE', 'ENV-VIS-VALUE-FAIL')

# ===========================================================================
# 用例 7（red）：cart key=2 只有三端有（D 端看不到第二辆车）=> 红，且点名那个 key
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    if ($role -ne 'D') { $lines += (Get-CartLine -Tag $role -Key '2') }
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case7 = New-Run -Name 'c7-cart-key-missing-on-D' -Logs $logs
$run7 = Invoke-Gate -Run $case7
Add-CaseResult -Name 'c7-cart-key-set-differs' -CaseKind 'red' `
    -Expected 'exit=1 + DIVERGE kind=cart key=2 (key set differs) + CROSS-END-FAIL kinds=cart' `
    -Run $run7 -ExpectedExit 1 `
    -MustMatch @('ENV-VIS-DIVERGE kind=cart key=2', 'key set differs', 'ENV-VIS-CROSS-END-FAIL kinds=cart') `
    -MustNotMatch @('ENV-VIS-CROSS-END-OK', 'ENV-VIS-NOT-RUN')

# ===========================================================================
# 用例 8（red）：四端都是 `vis=occupied childPerp=0` => 取值越界（不是分歧）
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1' -Override @{ childPerp = '0' })
    $lines += (Get-CartLine -Tag $role -Key '2')
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case8 = New-Run -Name 'c8-occupied-without-childperp' -Logs $logs
$run8 = Invoke-Gate -Run $case8
Add-CaseResult -Name 'c8-occupied-childperp-zero' -CaseKind 'red' `
    -Expected 'exit=1 + VALUE-FAIL kind=cart field=childPerp expected=1 (vis=occupied); no cross-end DIVERGE' `
    -Run $run8 -ExpectedExit 1 `
    -MustMatch @('ENV-VIS-VALUE-FAIL kind=cart key=1', 'field=childPerp', 'expected=1 (vis=occupied)', 'ENV-VIS-CROSS-END-FAIL kinds=cart') `
    -MustNotMatch @('ENV-VIS-DIVERGE', 'ENV-VIS-CROSS-END-OK')

# ===========================================================================
# 用例 9（red）：一端（C）的 turret `aimSlot=2` => 取值越界（红）
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $aimSlot = '0'
    if ($role -eq 'C') { $aimSlot = '2' }
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-CartLine -Tag $role -Key '2')
    $lines += (Get-TurretLine -Tag $role -Override @{ aimSlot = $aimSlot })
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case9 = New-Run -Name 'c9-turret-aimslot-not-zero' -Logs $logs
$run9 = Invoke-Gate -Run $case9
Add-CaseResult -Name 'c9-turret-aimslot-two' -CaseKind 'red' `
    -Expected 'exit=1 + VALUE-FAIL kind=turret field=aimSlot expected=0' `
    -Run $run9 -ExpectedExit 1 `
    -MustMatch @('ENV-VIS-VALUE-FAIL kind=turret key=CartTurret(Clone) role=C', 'field=aimSlot', 'expected=0', 'ENV-VIS-CROSS-END-FAIL') `
    -MustNotMatch @('ENV-VIS-CROSS-END-OK')

# ===========================================================================
# 用例 10（accounting）：trap 四端数值天差地别（主机 hostShots=0 + 客户端 suppress=0 的
#                        fail-open 签名）+ 两条 trap 事件行 => 绿 + 记账 + GAP 声明 + IGNORED
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-CartLine -Tag $role -Key '2')
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') {
        $lines += (Get-TrapLine -Tag $role -IsHost -HostShots 0 -Suppress 0 -ReplicaTotal 0 -Replicas 0 -Index 4 -Scans 1 -Misses 0 -Authority 0)
        $lines += (Get-TrapEventLines $role)[1]
    }
    elseif ($role -eq 'B') {
        $lines += (Get-TrapLine -Tag $role -HostShots 0 -Suppress 0 -ReplicaTotal 5 -Replicas 1 -Index 4 -Scans 2 -Misses 1 -Authority 1)
        $lines += (Get-TrapEventLines $role)[0]
    }
    elseif ($role -eq 'C') {
        $lines += (Get-TrapLine -Tag $role -HostShots 0 -Suppress 7 -ReplicaTotal 7 -Replicas 7 -Index 9 -Scans 3 -Misses 0 -Authority 1)
    }
    else {
        $lines += (Get-TrapLine -Tag $role -HostShots 0 -Suppress 3 -ReplicaTotal 0 -Replicas 0 -Index 2 -Scans 0 -Misses 0 -Authority 0)
    }
    $logs[$role] = $lines
}
$case10 = New-Run -Name 'c10-trap-values-wild' -Logs $logs
$case10Accounting = Join-Path $case10 'accounting-explicit.tsv'
$run10 = Invoke-Gate -Run $case10 -AccountingPath $case10Accounting
Add-CaseResult -Name 'c10-trap-verbatim-not-compared' -CaseKind 'accounting' `
    -Expected 'exit=0: trap values differ wildly and NO trap relationship fires (1 window per end, misses=0 where suppress>0) => ACCOUNTED + NOT-GATED + GAP + IGNORED + no TRAP-FAIL' `
    -Run $run10 -ExpectedExit 0 `
    -MustMatch @('ENV-VIS-ACCOUNTED kind=trap', 'ENV-VIS-NOT-GATED kind=trap', 'ENV-VIS-GAP kind=trap reading=hostShots=0-and-suppress=0', 'ENV-VIS-IGNORED kind=trap', 'ENV-VIS-READ kind=trap', 'ENV-VIS-CROSS-END-OK') `
    -MustNotMatch @('ENV-VIS-DIVERGE', 'ENV-VIS-CROSS-END-FAIL', 'ENV-VIS-VALUE-FAIL', 'ENV-VIS-TRAP-FAIL') `
    -AccountingPath $case10Accounting -AccountingNeedle 'trap'

# ===========================================================================
# 用例 11（agree）：四端都把同一条 cart/turret 判据行重复三遍（内容逐字相同）
#                    => 每个二级键只比一次（keys=1, lines=12），仍然绿
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    for ($repeat = 0; $repeat -lt 3; $repeat++) { $lines += (Get-CartLine -Tag $role -Key '1') }
    for ($repeat = 0; $repeat -lt 3; $repeat++) { $lines += (Get-TurretLine -Tag $role) }
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case11 = New-Run -Name 'c11-repeated-identical-lines' -Logs $logs
$run11 = Invoke-Gate -Run $case11
Add-CaseResult -Name 'c11-last-line-wins' -CaseKind 'agree' `
    -Expected 'exit=0 + KEYS kind=cart keys=1 lines=12 + KEYS kind=turret keys=1 lines=12 + AGREE (3 identical repeats per end compare once)' `
    -Run $run11 -ExpectedExit 0 `
    -MustMatch @('ENV-VIS-KEYS kind=cart roles=4 keys=1 lines=12 secondary=key',
        'ENV-VIS-KEYS kind=turret roles=4 keys=1 lines=12 secondary=name',
        'ENV-VIS-AGREE kind=cart', 'ENV-VIS-AGREE kind=turret', 'ENV-VIS-CROSS-END-OK') `
    -MustNotMatch @('ENV-VIS-DIVERGE', 'ENV-VIS-VALUE-FAIL', 'ENV-VIS-CROSS-END-FAIL')

# ===========================================================================
# 用例 12（red）：某端一行里 misses>0 且 suppress>0（只销毁不重放）=> 红
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-CartLine -Tag $role -Key '2')
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) }
    elseif ($role -eq 'C') { $lines += (Get-TrapLine -Tag $role -Suppress 2 -ReplicaTotal 2 -Misses 1 -Scans 2) }
    else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case12 = New-Run -Name 'c12-trap-suppress-without-replay' -Logs $logs
$run12 = Invoke-Gate -Run $case12
Add-CaseResult -Name 'c12-suppress-without-replay' -CaseKind 'red' `
    -Expected 'exit=1 + TRAP-FAIL reason=suppress-without-replay role=C (misses=1 with suppress=2) + FAIL kinds=trap' `
    -Run $run12 -ExpectedExit 1 `
    -MustMatch @('ENV-VIS-TRAP-FAIL reason=suppress-without-replay role=C window=1 suppress=2 misses=1', 'ENV-VIS-CROSS-END-FAIL kinds=trap') `
    -MustNotMatch @('ENV-VIS-CROSS-END-OK', 'ENV-VIS-TRAP-ACCOUNTED reason=skip-with-misses')

# ===========================================================================
# 用例 13（accounting）：同端 suppress 比 replicaTotal 多（本端那门炮多开了几发）=> 只记账，
#                       不判红 —— 旧的关系式②（Δsuppress > ΔreplicaTotal ⇒ 红）已废：
#                       suppress 是**本端**开火数，与主机开火数本来就不必相等（炮塔相位未同步）。
#                       判"洞"的是用例 17 的跨端判据（主机开火数必须在本端全部落地）。
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-CartLine -Tag $role -Key '2')
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) }
    elseif ($role -eq 'D') {
        # replicas= 是**瞬时**存活数：故意让它涨得比 Δ(suppress) 快，这样"读错列"（拿 replicas
        # 冒充 replicaTotal）的实现会被这一例判死 —— 只有读 replicaTotal 才不会误报
        $lines += (Get-TrapLine -Tag $role -Suppress 5 -ReplicaTotal 5 -Replicas 1 -Scans 2)
        $lines += (Get-TrapLine -Tag $role -Suppress 8 -ReplicaTotal 6 -Replicas 5 -Scans 3)
    }
    else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case13 = New-Run -Name 'c13-trap-suppress-surplus' -Logs $logs
$run13 = Invoke-Gate -Run $case13
Add-CaseResult -Name 'c13-suppress-surplus-accounted' -CaseKind 'accounting' `
    -Expected 'exit=0 + TRAP-ACCOUNTED reason=surplus-suppression role=D suppress=8 replicaTotal=6 surplus=2 + CROSS-END-OK, no TRAP-FAIL' `
    -Run $run13 -ExpectedExit 0 `
    -MustMatch @('ENV-VIS-TRAP-ACCOUNTED reason=surplus-suppression role=D suppress=8 replicaTotal=6 surplus=2', 'ENV-VIS-CROSS-END-OK') `
    -MustNotMatch @('ENV-VIS-CROSS-END-FAIL', 'ENV-VIS-TRAP-FAIL', 'reason=suppress-outran-replay') `
    -AccountingPath (Join-Path $case13 'gate-accounting.tsv') -AccountingNeedle 'surplus-suppression'

# ===========================================================================
# 用例 14（red）：同端 authority=1 连续三窗口而 replicaTotal 零增长（炮塔空转）=> 红
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-CartLine -Tag $role -Key '2')
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) }
    elseif ($role -eq 'B') {
        for ($window = 1; $window -le 3; $window++) {
            $lines += (Get-TrapLine -Tag $role -Suppress 5 -ReplicaTotal 5 -Scans $window)
        }
    }
    else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case14 = New-Run -Name 'c14-trap-turret-idle' -Logs $logs
$run14 = Invoke-Gate -Run $case14
Add-CaseResult -Name 'c14-turret-idle' -CaseKind 'red' `
    -Expected 'exit=1 + TRAP-FAIL reason=turret-idle role=B authority-run=3 replicaTotal=5 (three authority=1 windows, no replay growth)' `
    -Run $run14 -ExpectedExit 1 `
    -MustMatch @('ENV-VIS-TRAP-FAIL reason=turret-idle role=B authority-run=3 replicaTotal=5', 'ENV-VIS-CROSS-END-FAIL kinds=trap') `
    -MustNotMatch @('ENV-VIS-CROSS-END-OK', 'ENV-VIS-TRAP-FAIL reason=suppress-outran-replay')

# ===========================================================================
# 用例 15（accounting）：skip>0 而 misses=0（设计内的逐发 fail-open）=> 绿 + 记账
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-CartLine -Tag $role -Key '2')
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost -Skip 2) }
    else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case15 = New-Run -Name 'c15-trap-skip-without-misses' -Logs $logs
$run15 = Invoke-Gate -Run $case15
Add-CaseResult -Name 'c15-skip-without-misses-is-green' -CaseKind 'accounting' `
    -Expected 'exit=0 + ACCOUNTED kind=trap field=skip (A skip=2 vs others skip=0) + CROSS-END-OK, no TRAP-FAIL' `
    -Run $run15 -ExpectedExit 0 `
    -MustMatch @('ENV-VIS-ACCOUNTED kind=trap field=skip', 'ENV-VIS-CROSS-END-OK') `
    -MustNotMatch @('ENV-VIS-TRAP-FAIL', 'ENV-VIS-CROSS-END-FAIL')

# ===========================================================================
# 用例 16（accounting）：skip>0 且 misses>0（同一行 suppress=0，所以关系式 ① 不成立）
#                        => 只记账 reason=skip-with-misses，不判红
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-CartLine -Tag $role -Key '2')
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) }
    elseif ($role -eq 'C') { $lines += (Get-TrapLine -Tag $role -Suppress 0 -ReplicaTotal 5 -Skip 2 -Misses 1 -Scans 2) }
    else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case16 = New-Run -Name 'c16-trap-skip-with-misses' -Logs $logs
$run16 = Invoke-Gate -Run $case16
Add-CaseResult -Name 'c16-skip-with-misses-accounted' -CaseKind 'accounting' `
    -Expected 'exit=0 + TRAP-ACCOUNTED reason=skip-with-misses role=C + CROSS-END-OK + accounting row mentioning skip-with-misses' `
    -Run $run16 -ExpectedExit 0 `
    -MustMatch @('ENV-VIS-TRAP-ACCOUNTED reason=skip-with-misses role=C window=1 skip=2 misses=1', 'ENV-VIS-CROSS-END-OK') `
    -MustNotMatch @('ENV-VIS-TRAP-FAIL', 'ENV-VIS-CROSS-END-FAIL') `
    -AccountingPath (Join-Path $case16 'gate-accounting.tsv') -AccountingNeedle 'skip-with-misses'

# ===========================================================================
# 用例 17（red）：跨端缺口 —— 主机开火 5 发、D 端只物化 3 发 => 红（只销毁不重放的真形态）
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-CartLine -Tag $role -Key '2')
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost -HostShots 5) }
    elseif ($role -eq 'D') { $lines += (Get-TrapLine -Tag $role -Suppress 3 -ReplicaTotal 3) }
    else { $lines += (Get-TrapLine -Tag $role -Suppress 5 -ReplicaTotal 5) }
    $logs[$role] = $lines
}
$case17 = New-Run -Name 'c17-trap-replica-shortfall' -Logs $logs
$run17 = Invoke-Gate -Run $case17
Add-CaseResult -Name 'c17-replica-shortfall' -CaseKind 'red' `
    -Expected 'exit=1 + TRAP-FAIL reason=replica-shortfall role=D clientReplicaTotal=3 hostShots=5 (hostRefLine=1/1) + CROSS-END-FAIL kinds=trap' `
    -Run $run17 -ExpectedExit 1 `
    -MustMatch @('ENV-VIS-TRAP-FAIL reason=replica-shortfall role=D clientReplicaTotal=3 hostShots=5 hostRefLine=1/1',
        'ENV-VIS-CROSS-END-FAIL kinds=trap') `
    -MustNotMatch @('ENV-VIS-CROSS-END-OK', 'reason=suppress-outran-replay', 'reason=turret-idle')

# ===========================================================================
# 用例 18（agree）：主机末拍才涨到 7 发（倒数第二拍是 3）而各端物化 3 发 =>
#                   参考值取上一拍，判据**不**误报（吃掉四端 ~2s 打印节拍的时序差）
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-CartLine -Tag $role -Key '2')
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') {
        $lines += (Get-TrapLine -Tag $role -IsHost -HostShots 3)
        $lines += (Get-TrapLine -Tag $role -IsHost -HostShots 7)
    }
    else { $lines += (Get-TrapLine -Tag $role -Suppress 3 -ReplicaTotal 3) }
    $logs[$role] = $lines
}
$case18 = New-Run -Name 'c18-trap-last-window-skew' -Logs $logs
$run18 = Invoke-Gate -Run $case18
Add-CaseResult -Name 'c18-last-window-skew-tolerated' -CaseKind 'agree' `
    -Expected 'exit=0 + CROSS-END-OK, no TRAP-FAIL (the host reference is read one ~2s window back, so a shot authored in the final window is not judged)' `
    -Run $run18 -ExpectedExit 0 `
    -MustMatch @('ENV-VIS-CROSS-END-OK') `
    -MustNotMatch @('ENV-VIS-TRAP-FAIL', 'ENV-VIS-CROSS-END-FAIL', 'ENV-VIS-GAP kind=trap')

# ===========================================================================
# 用例 19（red）：四端都没有 cart 行，但调用方用 -RequireKinds cart 把它设成硬要求 =>
#                   仍然按缺行判红（"没人打印"在要求出现时不许被读成通过）
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) }
    else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case19 = New-Run -Name 'c19-cart-absent-but-required' -Logs $logs
$run19 = Invoke-Gate -Run $case19 -RequireKinds @('cart')
Add-CaseResult -Name 'c19-required-kind-absent-is-red' -CaseKind 'red' `
    -Expected 'exit=1 + NOT-RUN kind=cart on all four ends + CROSS-END-FAIL kinds=cart' `
    -Run $run19 -ExpectedExit 1 `
    -MustMatch @('ENV-VIS-NOT-RUN kind=cart role=A', 'ENV-VIS-NOT-RUN kind=cart role=B',
        'ENV-VIS-NOT-RUN kind=cart role=C', 'ENV-VIS-NOT-RUN kind=cart role=D',
        'ENV-VIS-CROSS-END-FAIL kinds=cart') `
    -MustNotMatch @('ENV-VIS-CROSS-END-OK', 'ENV-VIS-GAP kind=cart')

# ===========================================================================
# 用例 20（accounting）：四端都没有 cart 行（这一跑没走到矿车）=> 声明缺口 + 记账，不判红
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) }
    else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case20 = New-Run -Name 'c20-cart-absent-declared-gap' -Logs $logs
$run20 = Invoke-Gate -Run $case20
Add-CaseResult -Name 'c20-absent-kind-declared-gap' -CaseKind 'accounting' `
    -Expected 'exit=0 + GAP kind=cart reading=no-line-on-any-end + CROSS-END-OK gaps=1 + accounting row mentioning the cart gap' `
    -Run $run20 -ExpectedExit 0 `
    -MustMatch @('ENV-VIS-GAP kind=cart reading=no-line-on-any-end', 'ENV-VIS-CROSS-END-OK kinds=3 gated=2 gaps=1') `
    -MustNotMatch @('ENV-VIS-NOT-RUN kind=cart', 'ENV-VIS-CROSS-END-FAIL') `
    -AccountingPath (Join-Path $case20 'gate-accounting.tsv') -AccountingNeedle 'gap kind=cart'

# ===========================================================================
# 用例 21（agree）：某端**最后一行**是过渡拍（刚上车/刚下车那一瞬的取值），但它的**众数行**
#                   与其它三端逐字相同 => 绿（证明 gated kind 取众数、不被采样错位假红）
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    for ($repeat = 0; $repeat -lt 3; $repeat++) { $lines += (Get-CartLine -Tag $role -Key '1') }
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    if ($role -eq 'D') {
        # 过渡拍：本端那一份还没被复述（原生空车取值），但只出现一次
        $lines += (Get-CartLine -Tag $role -Key '1' -Override @{
            spriteH = '-1'; childPerp = '0'; childH = '0.125'; clip = 'minecart_idle_horizontal_A' })
    }
    $logs[$role] = $lines
}
$case21 = New-Run -Name 'c21-cart-transient-last-line' -Logs $logs
$run21 = Invoke-Gate -Run $case21
Add-CaseResult -Name 'c21-transient-last-line-is-green' -CaseKind 'agree' `
    -Expected 'exit=0 + AGREE kind=cart + CROSS-END-OK (the majority line wins; a single transient reading on D is not a divergence)' `
    -Run $run21 -ExpectedExit 0 `
    -MustMatch @('ENV-VIS-AGREE kind=cart', 'ENV-VIS-CROSS-END-OK') `
    -MustNotMatch @('ENV-VIS-DIVERGE kind=cart', 'ENV-VIS-VALUE-FAIL kind=cart', 'ENV-VIS-CROSS-END-FAIL')

# ===========================================================================
# 用例 22（red）：某端的**众数行**就是另一个取值（持续分歧）=> 仍判红（众数取法不掩盖真分歧）
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    if ($role -eq 'B') {
        for ($repeat = 0; $repeat -lt 3; $repeat++) {
            $lines += (Get-CartLine -Tag $role -Key '1' -Override @{
                spriteH = '-1'; childPerp = '0'; childH = '0.125'; clip = 'minecart_idle_horizontal_A' })
        }
        $lines += (Get-CartLine -Tag $role -Key '1')
    }
    else {
        for ($repeat = 0; $repeat -lt 3; $repeat++) { $lines += (Get-CartLine -Tag $role -Key '1') }
    }
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case22 = New-Run -Name 'c22-cart-persistent-divergence' -Logs $logs
$run22 = Invoke-Gate -Run $case22
Add-CaseResult -Name 'c22-persistent-divergence-is-red' -CaseKind 'red' `
    -Expected 'exit=1 + DIVERGE kind=cart key=1 role=B field=spriteH expected=-0.6 actual=-1 + CROSS-END-FAIL kinds=cart' `
    -Run $run22 -ExpectedExit 1 `
    -MustMatch @('ENV-VIS-DIVERGE kind=cart key=1 role=B', 'field=spriteH', 'ENV-VIS-CROSS-END-FAIL kinds=cart') `
    -MustNotMatch @('ENV-VIS-CROSS-END-OK')

# ===========================================================================
# 用例 23（agree）：D 端的**多数行**是过渡拍（`settled=0`：乘员刚到、复述还没跑），而它的
#                   `settled=1` 行与其它三端逐字相同 => 绿（代表行**优先取稳定行**，不是取众数）
#   这是"取众数"不够用的形态：过渡拍出现两次、稳定行只出现一次 => 众数会选到过渡拍。
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    if ($role -eq 'D') {
        $transient = @{ spriteH = '-1'; childPerp = '0'; childH = '0.125'; clip = 'minecart_idle_horizontal_A'; settled = '0' }
        $lines += (Get-CartLine -Tag $role -Key '1' -Override $transient)
        $lines += (Get-CartLine -Tag $role -Key '1' -Override $transient)
    }
    $logs[$role] = $lines
}
$case23 = New-Run -Name 'c23-cart-settled-beats-majority' -Logs $logs
$run23 = Invoke-Gate -Run $case23
Add-CaseResult -Name 'c23-settled-rows-win-over-majority' -CaseKind 'agree' `
    -Expected 'exit=0 + AGREE kind=cart + CROSS-END-OK (the settled row is the representative one; the two transient rows on D are not a divergence)' `
    -Run $run23 -ExpectedExit 0 `
    -MustMatch @('ENV-VIS-AGREE kind=cart', 'ENV-VIS-CROSS-END-OK') `
    -MustNotMatch @('ENV-VIS-DIVERGE kind=cart', 'ENV-VIS-VALUE-FAIL kind=cart', 'ENV-VIS-CROSS-END-FAIL')

# ===========================================================================
# 用例 24（red）：D 端的**稳定行**本身就是另一个取值（复述真的没生效）=> 红（优先取稳定行不放松判据）
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    if ($role -eq 'D') {
        $lines += (Get-CartLine -Tag $role -Key '1' -Override @{ settled = '0' })
        $divergent = @{ spriteH = '-1'; childPerp = '0'; childH = '0.125'; clip = 'minecart_idle_horizontal_A' }
        $lines += (Get-CartLine -Tag $role -Key '1' -Override $divergent)
        $lines += (Get-CartLine -Tag $role -Key '1' -Override $divergent)
    }
    $logs[$role] = $lines
}
$case24 = New-Run -Name 'c24-cart-settled-divergence' -Logs $logs
$run24 = Invoke-Gate -Run $case24
Add-CaseResult -Name 'c24-settled-divergence-is-red' -CaseKind 'red' `
    -Expected 'exit=1 + DIVERGE kind=cart key=1 role=D field=spriteH + CROSS-END-FAIL kinds=cart' `
    -Run $run24 -ExpectedExit 1 `
    -MustMatch @('ENV-VIS-DIVERGE kind=cart key=1 role=D', 'ENV-VIS-CROSS-END-FAIL kinds=cart') `
    -MustNotMatch @('ENV-VIS-CROSS-END-OK')

# ===========================================================================
# 用例 25（agree）：D 端的两行来自**已停用的车对象**（`en=0`：`LateUpdate` 根本不跑，读数是冻住的历史值），
#                   它们与其它三端不同；但 D 端 `en=1` 的那行与其它三端逐字相同 => 绿
#                   （停用的车不许拿来判分歧）
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1')
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    if ($role -eq 'D') {
        $frozen = @{ spriteH = '-1'; childPerp = '0'; childH = '0.125'; clip = 'minecart_idle_horizontal_A'; en = '0' }
        $lines += (Get-CartLine -Tag $role -Key '1' -Override $frozen)
        $lines += (Get-CartLine -Tag $role -Key '1' -Override $frozen)
    }
    $logs[$role] = $lines
}
$case25 = New-Run -Name 'c25-cart-disabled-object-not-judged' -Logs $logs
$run25 = Invoke-Gate -Run $case25
Add-CaseResult -Name 'c25-disabled-cart-rows-are-not-judged' -CaseKind 'agree' `
    -Expected 'exit=0 + AGREE kind=cart + CROSS-END-OK (a disabled cart object never ran LateUpdate, so its frozen reading is not a divergence)' `
    -Run $run25 -ExpectedExit 0 `
    -MustMatch @('ENV-VIS-AGREE kind=cart', 'ENV-VIS-CROSS-END-OK') `
    -MustNotMatch @('ENV-VIS-DIVERGE kind=cart', 'ENV-VIS-CROSS-END-FAIL')

# ===========================================================================
# 用例 26（agree）：四端的 `clip` 都是**停车动画** `minecart_idle_horizontal_A`（实跑里矿车停着时的真实取值）
#                   => 绿（允许集逐个有名有姓：8 个 `minecart_turn_*` 取自反编译、roll/idle 取自实跑读数）
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    $lines += (Get-CartLine -Tag $role -Key '1' -Override @{ clip = 'minecart_idle_horizontal_A' })
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case26 = New-Run -Name 'c26-cart-idle-clip-allowed' -Logs $logs
$run26 = Invoke-Gate -Run $case26
Add-CaseResult -Name 'c26-idle-clip-is-allowed' -CaseKind 'agree' `
    -Expected 'exit=0 + AGREE kind=cart + CROSS-END-OK (the parked-cart clip is a real native clip, not a wrong one)' `
    -Run $run26 -ExpectedExit 0 `
    -MustMatch @('ENV-VIS-AGREE kind=cart', 'ENV-VIS-CROSS-END-OK') `
    -MustNotMatch @('ENV-VIS-VALUE-FAIL kind=cart', 'ENV-VIS-CROSS-END-FAIL')

# ===========================================================================
# 用例 27（red）：某端的 `clip` 是允许集以外的名字 => 红并点名字段（允许集不是通配，编不出来的名字进不来）
# ===========================================================================
$logs = @{}
foreach ($role in $script:Roles) {
    $lines = @()
    $lines += (Get-Noise $role)
    if ($role -eq 'B') { $lines += (Get-CartLine -Tag $role -Key '1' -Override @{ clip = 'minecart_turnaround_whatever' }) }
    else { $lines += (Get-CartLine -Tag $role -Key '1') }
    $lines += (Get-TurretLine -Tag $role)
    if ($role -eq 'A') { $lines += (Get-TrapLine -Tag $role -IsHost) } else { $lines += (Get-TrapLine -Tag $role) }
    $logs[$role] = $lines
}
$case27 = New-Run -Name 'c27-cart-unknown-clip-is-red' -Logs $logs
$run27 = Invoke-Gate -Run $case27
Add-CaseResult -Name 'c27-unknown-clip-is-red' -CaseKind 'red' `
    -Expected 'exit=1 + VALUE-FAIL kind=cart key=1 role=B field=clip + CROSS-END-FAIL kinds=cart' `
    -Run $run27 -ExpectedExit 1 `
    -MustMatch @('ENV-VIS-VALUE-FAIL kind=cart key=1 role=B field=clip', 'ENV-VIS-CROSS-END-FAIL kinds=cart') `
    -MustNotMatch @('ENV-VIS-CROSS-END-OK')

# ===========================================================================
# 结论
# ===========================================================================
$badRows = @($script:Results | Where-Object { -not $_.Ok })
$redRows = @($script:Results | Where-Object { $_.Kind -eq 'red' })
$accountingRows = @($script:Results | Where-Object { $_.Kind -eq 'accounting' })
$agreeRows = @($script:Results | Where-Object { $_.Kind -eq 'agree' })
$caseCount = $script:Results.Count
$badCount = $badRows.Count
Write-Output ('ENV-VIS-TEST-CASES total=' + $caseCount + ' red=' + $redRows.Count +
    ' accounting=' + $accountingRows.Count + ' agree=' + $agreeRows.Count + ' casesDir=' + $script:Out)
foreach ($row in $badRows) { Write-Output ('ENV-VIS-TEST-MISMATCH ' + $row.Name + ' kind=' + $row.Kind) }
Write-Output ('ENV_VIS_TEST ' + ($caseCount - $badCount) + ' cases OK, ' + $badCount + ' mismatched')
if ($badCount -ne 0) { exit 1 }
exit 0
