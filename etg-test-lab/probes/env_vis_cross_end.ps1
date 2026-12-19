<#
    env_vis_cross_end.ps1 - 环境外观（矿车 / 矿车炮塔 / 陷阱弹丸）的四端一致性门禁（离线）

    只读 `<Run>/<role>/player.log`，按产品自己打印的 `[env-vis <kind>]` 判据行取数。
    分层（三种 kind **不是**同一档）：
      红（跨端必须逐字相等，按二级键对齐后比较）：kind=cart、kind=turret
      红/黄（trap 不做逐字比对，只做**关系式判据**：两条能红 + 一条跨端缺口判据）：
        ① 任一 ~2s 窗口 misses>0 且 suppress>0 ⇒ 红（只销毁不重放）；
        ② **跨端缺口**：本端最终的 `replicaTotal`（主机那一份物化成功的累计数）不得小于主机
           `hostShots`；参考值取主机**倒数第二行**（约 2s 之前那一拍），用来吃掉"四端各自按 ~2s
           节拍打印"造成的时序差 ⇒ 红 `reason=replica-shortfall`。这是"只销毁不重放"唯一站得住
           的判据：`suppress` 是**本端自己那门炮**开火的次数，与主机开火数本来就不必相等
           （炮塔相位未同步，见 `docs/execution-todo-2026-09-19.md` 的 `P5-23` ③）——
           旧的关系式②（Δsuppress > ΔreplicaTotal ⇒ 红）把"本端多开了几发"误判成洞，
           现改为**记账** `reason=surplus-suppression`（本端自开火的富余量，不是缺弹）。
        ③ 同端 authority=1 连续 >=3 个窗口而 replicaTotal 零增长 ⇒ 红（炮塔空转）。
        行里没有 tSeconds ⇒ 时间序 = 文件内出现顺序（每 ~2s 一行）。
        skip>0 本身不判红（设计内的逐发 fail-open），但 skip>0 且 misses>0 要单独记账。
    某一 kind 一行都没有时分两种（别把"这一跑没走到这种物件"读成通过或红）：
      只有部分端缺行（别的端有）⇒ 红 `ENV-VIS-NOT-RUN`（那是跨端分歧）；
      **四端都没有这一 kind** ⇒ 声明缺口 `ENV-VIS-GAP` + 记账（不是通过）；要强制它必须出现，
      传 `-RequireKinds <kind,...>`，那时四端缺行照旧判红。
    与跨端无关的第二层是"取值期望"（红）：occupied 的车必须 childPerp=1 / childH=-2.500、
    spriteH 只在 -0.600/-1.250、clip 只在那三个名字里、炮塔 aimSlot 必须是 0、active 只能是 0/1。

    只解析这三种带 kind 的汇总行（逐字取自产品源码）：
      src/World/EtgMultiplayerMineCart.cs:1049     LogCartAppearance   -> [env-vis cart]
      EtgMultiplayerProjectiles.cs:283   LogTrapAuthority    -> [env-vis trap]（汇总行，带 tag=）
      EtgMultiplayerProjectiles.cs:346   LogCartTurretAim    -> [env-vis turret]
    忽略：`[env-vis] `（无 kind 的卷总行）与两条 `[env-vis trap] ` 事件行
    （`Trap turret shot suppressed ...` / `Trap turret shot authored by the host ...`，
      `EtgMultiplayerProjectiles.cs:155,168`）。

    抗抖动：每端每种 kind 的每个二级键（cart=`key`、turret=`name`）取**一条代表行**再比 ——
    gated kind 取**众数行**（"硬判列取值组合"出现次数最多的那一条，并列取更晚的；行里没有 tSeconds，
    四端节拍不对齐，取最后一行会把过渡拍当成分歧），非 gated kind（trap）取**最后一行**（那几列是累计量）。
    所以行序不同、同一行重复多次、以及中途的过渡拍都不会被误判成分歧；而**持续**分歧照旧判红。

    退出码：0 = 全绿；1 = 有红（证据缺失 / 跨端分歧 / 取值越界）。只有"输入不可用"才 throw
    （run 目录不存在、记账路径越界）。
#>
param(
    [Parameter(Mandatory = $true)][string]$Run,
    [string[]]$Roles = @('A', 'B', 'C', 'D'),
    [string]$AccountingPath = '',
    # 必须出现在每一端的 kind（默认空 = 四端都没有的 kind 只声明缺口 + 记账，不判红）
    [string[]]$RequireKinds = @(),
    [switch]$Quiet
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$script:Utf8Bom = New-Object System.Text.UTF8Encoding($true)
$script:Utf8NoBom = New-Object System.Text.UTF8Encoding($false)

# 命令行写 -Roles A,B（-File 传进来的就是一个字符串）与 -Roles @('A','B') 两种写法都收：
# 逐项按逗号拆开、去空白、去重。否则 "A,B" 会变成一个叫 A,B 的角色，整批判据都变成 NOT-RUN。
$roleList = New-Object System.Collections.Generic.List[string]
foreach ($entry in $Roles) {
    foreach ($part in ([string]$entry).Split(',')) {
        $name = $part.Trim()
        if ($name -eq '') { continue }
        if (-not $roleList.Contains($name)) { $roleList.Add($name) }
    }
}
if ($roleList.Count -eq 0) { throw '-Roles resolved to an empty role list' }
$Roles = $roleList.ToArray()

# -RequireKinds 同理（逗号分隔 / 数组两种写法都收）。
# 注意：脚本顶层变量就是 script 作用域，**不能用 `$script:RequireKinds` 当归一化后的列表**
# （那会把入参本身覆盖掉，参数就被自己吃掉了 —— 离线用例 c19 抓到的就是这个）。
$script:MustEmitKinds = New-Object System.Collections.Generic.List[string]
foreach ($entry in $RequireKinds) {
    foreach ($part in ([string]$entry).Split(',')) {
        $name = $part.Trim()
        if ($name -eq '') { continue }
        if (-not $script:MustEmitKinds.Contains($name)) { $script:MustEmitKinds.Add($name) }
    }
}
# 四端都没有的 kind（声明缺口，记账不判红）—— 只用于最后那行汇总
$script:GapKinds = New-Object System.Collections.Generic.List[string]

if (-not (Test-Path -LiteralPath $Run -PathType Container)) { throw ("run directory not found: " + $Run) }
$script:RunFull = [IO.Path]::GetFullPath($Run).TrimEnd([IO.Path]::DirectorySeparatorChar)

# ---------------------------------------------------------------------------
# 字段政策表（逐字取自产品源码；改产品就改这里）
#   Secondary : 二级键（每端每种 kind 按它取"最后一条"行）
#   Gated     : 四端必须逐字相等的列
#   Accounted : 只报数、不判红的列
#   PerKey    : Accounted 里额外按二级键逐车/逐炮塔记账的列
#   Identity  : 本端身份列，**永不比较**
#   GatedKind : 该 kind 是否参与跨端门禁
# ---------------------------------------------------------------------------
$script:KindOrder = @('cart', 'turret', 'trap')
$script:Policy = @{
    cart = @{
        Secondary = 'key'
        Gated     = @('key', 'riders', 'driver', 'vis', 'spriteH', 'childH', 'childPerp', 'clip')
        Accounted = @('fps', 'step', 'restate', 'mirror', 'cargo', 'clip', 'lkey', 'rkey', 'rcalls', 'dcalls', 'settled', 'en', 'act', 'frame', 'lf', 'bhist', 'bail')
        # 代表行的**优先链**（按顺序：前一个字段有 `1` 行就只用那些行；都没有就退回全部行）：
        #   · `en=1`：这具车对象还在跑（`MineCartController` 组件未停用）。**停用的车 `LateUpdate` 根本不跑**，
        #     它的外观读数是"冻住的历史值"，既没有复述可言、玩家也看不见 ⇒ 不许拿它判分歧（2026-09-22 `W-6`）。
        #   · `settled=1`：该 key 的乘员集合稳定 >=0.5s。复述跑在 `LateUpdate`、本行打印在 `Update`，
        #     乘员**刚到**的那一拍打印的是复述**之前**的值 ⇒ 那是过渡拍，不是分歧。
        # 老日志没有这些列时逐级退回，行为不变。
        PreferFields = @('en', 'settled')
        PerKey    = @('clip')
        Identity  = @('tag', 'local', 'role', 'occ')
        GatedKind = $true
    }
    turret = @{
        Secondary = 'name'
        Gated     = @('name', 'active', 'aim', 'aimSlot')
        Accounted = @('at', 'wrote', 'writes', 'fires', 'suppress', 'replicaTotal', 'skip')
        PerKey    = @('at')
        Identity  = @('tag')
        GatedKind = $true
    }
    trap = @{
        Secondary = ''
        Gated     = @()
        Accounted = @('role', 'hostShots', 'suppress', 'replicaTotal', 'skip', 'replicas', 'index', 'scans', 'misses', 'authority')
        PerKey    = @()
        Identity  = @('tag')
        GatedKind = $false
    }
}

# player.log 的行来自 BepInEx（`[Info   :EtG Multiplayer] [env-vis cart] ...`），
# etgm 文件日志还多一个 `HH:mm:ss.fff ` 前缀 —— 两种前缀都吃掉，但绝不吃掉 `[env-vis` 自己。
$script:LinePattern = '^\s*(?:\[(?!env-vis)[^\[\]]*\]\s*|\d\d:\d\d:\d\d\.\d\d\d\s+)*\[env-vis (cart|turret|trap)\]\s*(.*)$'
$script:EventTailPattern = '^Trap turret shot (suppressed on this end|authored by the host) '
# 允许的矿车动画名（**逐个有名有姓**，不用通配）：
#   · 8 个转向名逐字取自 `decompiled/MineCartController.cs:686-723`；
#   · 停车/滚动名取自实跑读数（`-Scenario cart` 四端 128 行全是 `minecart_idle_horizontal_A`）
#     与产品注释里既有的 roll 名；
#   · `none` = 这一拍拿不到 `CurrentClip`。
# 用显式集合而不是 `*turn*` 通配：通配会把任意含 "turn" 的错名放过去。
$script:CartClips = @('none',
    'minecart_roll_H_A', 'minecart_roll_V_A',
    'minecart_idle_horizontal_A', 'minecart_idle_vertical_A',
    'minecart_turn_TL_VH_A', 'minecart_turn_TR_VH_A', 'minecart_turn_BR_HV_A', 'minecart_turn_TR_HV_A',
    'minecart_turn_BL_VH_A', 'minecart_turn_BR_VH_A', 'minecart_turn_BL_HV_A', 'minecart_turn_TL_HV_A')

# ---------------------------------------------------------------------------
# 记账文件（默认 <Run>/gate-accounting.tsv）：存在就追加，绝不重写
# ---------------------------------------------------------------------------
if ($AccountingPath) { $acctFull = [IO.Path]::GetFullPath($AccountingPath) }
else { $acctFull = [IO.Path]::GetFullPath((Join-Path $script:RunFull 'gate-accounting.tsv')) }
$allowedNext = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + [IO.Path]::DirectorySeparatorChar
$allowedRun = $script:RunFull + [IO.Path]::DirectorySeparatorChar
if (-not ($acctFull.StartsWith($allowedNext, [StringComparison]::OrdinalIgnoreCase) -or
        $acctFull.StartsWith($allowedRun, [StringComparison]::OrdinalIgnoreCase))) {
    throw ("accounting file must live under build/next-round or the run directory: " + $acctFull)
}
$script:AccountingTarget = $acctFull
$script:AccountingKind = 'env-vis'
$script:AccountingSource = 'player.log()'

function Get-EnvVisMatch([string]$line) {
    $match = [regex]::Match($line, $script:LinePattern)
    if (-not $match.Success) { return $null }
    return [pscustomobject]@{ Kind = $match.Groups[1].Value; Tail = $match.Groups[2].Value.Trim() }
}

function ConvertTo-EnvVisFields([string]$tail) {
    $fields = @{}
    foreach ($token in [regex]::Split($tail, '\s+')) {
        if ([string]::IsNullOrEmpty($token)) { continue }
        $at = $token.IndexOf('=')
        if ($at -le 0) { continue }
        $fields[$token.Substring(0, $at)] = $token.Substring($at + 1)
    }
    return $fields
}

function Get-FieldValue($fields, [string]$name) {
    if ($null -eq $fields) { return '(absent)' }
    if ($fields.ContainsKey($name)) { return [string]$fields[$name] }
    return '(absent)'
}

function Get-Number([string]$text) {
    $value = [double]0
    if ([double]::TryParse($text, [Globalization.NumberStyles]::Float,
            [Globalization.CultureInfo]::InvariantCulture, [ref]$value)) { return $value }
    return $null
}

function Test-NumberIn([double]$value, [double[]]$expected) {
    foreach ($candidate in $expected) {
        if ([Math]::Abs($value - $candidate) -le 0.001) { return $true }
    }
    return $false
}

function Get-SortedKeyLabel($keys) {
    $sorted = @($keys | Sort-Object)
    return [string]::Join(',', $sorted)
}

function Add-AccountingRow([string]$reading) {
    if (-not (Test-Path -LiteralPath $script:AccountingTarget)) {
        $parent = Split-Path -Parent $script:AccountingTarget
        if ($parent -and -not (Test-Path -LiteralPath $parent)) {
            $null = New-Item -ItemType Directory -Path $parent -Force
        }
        $header = 'run' + "`t" + 'kind' + "`t" + 'source' + "`t" + 'reading' + "`r`n"
        [IO.File]::WriteAllText($script:AccountingTarget, $header, $script:Utf8Bom)
    }
    $row = $script:RunFull + "`t" + $script:AccountingKind + "`t" + $script:AccountingSource + "`t" + $reading
    $bytes = [IO.File]::ReadAllBytes($script:AccountingTarget)
    if ($bytes.Length -gt 0 -and $bytes[$bytes.Length - 1] -ne 10) { $row = "`r`n" + $row }
    [IO.File]::AppendAllText($script:AccountingTarget, $row + "`r`n", $script:Utf8NoBom)
}

# ---------------------------------------------------------------------------
# 取数
# ---------------------------------------------------------------------------
$present = New-Object System.Collections.Generic.List[string]
$missing = New-Object System.Collections.Generic.List[string]
$rawLines = @{}
$lineCounts = @{}
$ignoredCounts = @{}
foreach ($role in $Roles) {
    $path = Join-Path $script:RunFull ($role + [IO.Path]::DirectorySeparatorChar + 'player.log')
    if (-not (Test-Path -LiteralPath $path)) {
        $missing.Add($role)
        Write-Output ('ENV-VIS-END-MISSING role=' + $role + ' path=' + $path +
            ' (no player.log to read: every criterion on that end counts as not-run)')
        continue
    }
    $present.Add($role)
    foreach ($line in [IO.File]::ReadLines($path)) {
        $match = Get-EnvVisMatch $line
        if ($null -eq $match) { continue }
        $bucket = $role + '/' + $match.Kind
        $ignored = $false
        if ($match.Tail -match $script:EventTailPattern) { $ignored = $true }
        elseif (-not $match.Tail.Contains('tag=')) { $ignored = $true }
        if ($ignored) {
            if (-not $ignoredCounts.ContainsKey($bucket)) { $ignoredCounts[$bucket] = 0 }
            $ignoredCounts[$bucket] = $ignoredCounts[$bucket] + 1
            continue
        }
        $fields = ConvertTo-EnvVisFields $match.Tail
        if (-not $fields.ContainsKey('tag')) { continue }
        if (-not $rawLines.ContainsKey($bucket)) {
            $rawLines[$bucket] = New-Object System.Collections.Generic.List[object]
            $lineCounts[$bucket] = 0
        }
        $rawLines[$bucket].Add($fields)
        $lineCounts[$bucket] = $lineCounts[$bucket] + 1
    }
}
$script:AccountingSource = 'player.log(' + [string]::Join('|', $present) + ')'

# ---------------------------------------------------------------------------
# 逐 kind 判定
# ---------------------------------------------------------------------------
$failedKinds = New-Object System.Collections.Generic.List[string]
$totalLines = 0
foreach ($kind in $script:KindOrder) {
    $kindPolicy = $script:Policy[$kind]
    $kindFailed = $false
    $ends = New-Object System.Collections.Generic.List[string]
    $absent = New-Object System.Collections.Generic.List[string]
    $kindLines = 0
    foreach ($role in $Roles) {
        $bucket = $role + '/' + $kind
        $count = 0
        if ($lineCounts.ContainsKey($bucket)) { $count = $lineCounts[$bucket] }
        $kindLines = $kindLines + $count
        if ($count -eq 0) { $absent.Add($role) }
        else { $ends.Add($role) }
        if ($ignoredCounts.ContainsKey($bucket)) {
            Write-Output ('ENV-VIS-IGNORED kind=' + $kind + ' role=' + $role + ' lines=' +
                $ignoredCounts[$bucket] + ' (event lines / lines with no tag= token; not parsed as criteria)')
        }
    }
    if ($absent.Count -gt 0 -and $kindLines -eq 0 -and -not ($script:MustEmitKinds -contains $kind)) {
        # 整跑一行都没有这种物件：这一跑没走到它 —— 声明缺口 + 记账（**不是**通过），不判红。
        # 要把它变回硬要求就传 -RequireKinds（那时按下面的 NOT-RUN 判红）。
        Write-Output ('ENV-VIS-GAP kind=' + $kind + ' reading=no-line-on-any-end (no end emitted this kind:' +
            ' the run never exercised this object class; declared gap, not a pass; pass -RequireKinds ' +
            $kind + ' to make a missing line red)')
        Add-AccountingRow ('gap kind=' + $kind + ' no-line-on-any-end (declared gap, not a pass)')
        $script:GapKinds.Add($kind)
    }
    else {
        foreach ($role in $absent) {
            Write-Output ('ENV-VIS-NOT-RUN kind=' + $kind + ' role=' + $role +
                ' (no log line; the criterion was never emitted on that end)')
            $kindFailed = $true
        }
    }
    $totalLines = $totalLines + $kindLines

    # 每端每种 kind 的每个二级键取一条代表行：
    #   · gated kind（cart/turret）：取**众数行** —— 即"硬判列取值组合"出现次数最多的那一条（并列取更晚的）。
    #     理由与 trap 的跨端判据同源：四端各自按 ~2s 节拍打印、且行里没有 tSeconds ⇒ 直接比"最后一行"会把
    #     过渡拍（刚上车/刚下车/席位顺延那一瞬）当成分歧（2026-09-22 在 `-Scenario cart` 上实测到这一形态）。
    #     众数比对对采样错位免疫，而对**持续**分歧照旧判红（持续分歧会让某一端的众数本身就是另一个值）。
    #   · 非 gated kind（trap）：仍取**最后一行** —— 那些列是累计量，读者要的是末值。
    $lastPerRole = @{}
    $keyUnion = New-Object System.Collections.Generic.List[string]
    foreach ($role in $ends) {
        $map = New-Object 'System.Collections.Specialized.OrderedDictionary'
        $tally = @{}
        $lineIndex = 0
        # 注意：这里**不能**写 `@($rawLines[...])` —— 本机 PowerShell 对**泛型 List** 套 `@()` 会抛
        # "参数类型不匹配"（实测：`$v=New-Object System.Collections.Generic.List[object]; @($v)` 直接抛）。
        # 所以逐项遍历、用 `List[object]` 收集。
        $roleRows = $rawLines[$role + '/' + $kind]
        if ($null -eq $roleRows) { $roleRows = New-Object System.Collections.Generic.List[object] }
        if ($null -ne $kindPolicy.PreferFields -and $kindPolicy.PreferFields.Count -gt 0 -and $roleRows.Count -gt 0) {
            foreach ($preferField in $kindPolicy.PreferFields) {
                $preferred = New-Object System.Collections.Generic.List[object]
                foreach ($row in $roleRows) {
                    if ((Get-FieldValue $row $preferField) -eq '1') { $preferred.Add($row) }
                }
                if ($preferred.Count -gt 0) { $roleRows = $preferred }
            }
        }
        foreach ($fields in $roleRows) {
            $secondaryKey = '(all)'
            if ($kindPolicy.Secondary -ne '') {
                $secondaryKey = Get-FieldValue $fields $kindPolicy.Secondary
                if ($secondaryKey -eq '(absent)') { $secondaryKey = '(missing-' + $kindPolicy.Secondary + ')' }
            }
            if ($kindPolicy.Gated.Count -eq 0) { $map[$secondaryKey] = $fields }
            else {
                if (-not $tally.ContainsKey($secondaryKey)) { $tally[$secondaryKey] = @{} }
                $signature = ''
                foreach ($field in $kindPolicy.Gated) { $signature = $signature + (Get-FieldValue $fields $field) + '|' }
                $bucket = $tally[$secondaryKey]
                if (-not $bucket.ContainsKey($signature)) {
                    $bucket[$signature] = [pscustomobject]@{ count = 0; last = 0; fields = $fields }
                }
                $bucket[$signature].count = $bucket[$signature].count + 1
                $bucket[$signature].last = $lineIndex
            }
            $lineIndex = $lineIndex + 1
        }
        foreach ($secondaryKey in @($tally.Keys)) {
            $best = $null
            foreach ($signature in @($tally[$secondaryKey].Keys)) {
                $candidate = $tally[$secondaryKey][$signature]
                if ($null -eq $best -or $candidate.count -gt $best.count -or
                    ($candidate.count -eq $best.count -and $candidate.last -gt $best.last)) { $best = $candidate }
            }
            if ($null -ne $best) { $map[$secondaryKey] = $best.fields }
        }
        $lastPerRole[$role] = $map
        foreach ($existing in @($map.Keys)) {
            if (-not $keyUnion.Contains($existing)) { $keyUnion.Add($existing) }
        }
    }
    $secondaryLabel = 'none'
    if ($kindPolicy.Secondary -ne '') { $secondaryLabel = $kindPolicy.Secondary }
    $keyCount = 0
    if ($kindPolicy.Secondary -ne '') { $keyCount = $keyUnion.Count }
    Write-Output ('ENV-VIS-KEYS kind=' + $kind + ' roles=' + $ends.Count + ' keys=' + $keyCount +
        ' lines=' + $kindLines + ' secondary=' + $secondaryLabel)

    if ($kindPolicy.GatedKind) {
        # 一端都没打印判据行时不做跨端比较：上面每端一条的 NOT-RUN 已经把红说清楚了
        if ($ends.Count -gt 0) {
            $referenceRole = $ends[0]
            $referenceKeys = @($lastPerRole[$referenceRole].Keys) | Sort-Object

            # (a) 二级键集合必须四端相同：某一端少一辆车 / 多一座炮塔就是真的分歧
            foreach ($role in $ends) {
                $roleKeys = @($lastPerRole[$role].Keys) | Sort-Object
                if ((Get-SortedKeyLabel $roleKeys) -eq (Get-SortedKeyLabel $referenceKeys)) { continue }
                $named = ''
                foreach ($candidate in $referenceKeys) {
                    if ($roleKeys -notcontains $candidate) { $named = [string]$candidate; break }
                }
                if ($named -eq '') {
                    foreach ($candidate in $roleKeys) {
                        if ($referenceKeys -notcontains $candidate) { $named = [string]$candidate; break }
                    }
                }
                $detail = @()
                foreach ($member in $ends) {
                    $detail += ($member + '=' + (Get-SortedKeyLabel (@($lastPerRole[$member].Keys) | Sort-Object)))
                }
                Write-Output ('ENV-VIS-DIVERGE kind=' + $kind + ' key=' + $named + ' role=' + $role +
                    ' (key set differs: ' + ([string]::Join(' ', $detail)) + ')')
                $kindFailed = $true
            }

            # (b) 每个二级键的 gated 列逐字相等（列表里第一个不同的列就是被判的那一列）
            foreach ($candidateKey in $referenceKeys) {
                $reported = $false
                foreach ($field in $kindPolicy.Gated) {
                    if ($reported) { break }
                    $expected = Get-FieldValue $lastPerRole[$referenceRole][$candidateKey] $field
                    foreach ($role in $ends) {
                        if ($role -eq $referenceRole) { continue }
                        if (-not (@($lastPerRole[$role].Keys) -contains $candidateKey)) { continue }
                        $actual = Get-FieldValue $lastPerRole[$role][$candidateKey] $field
                        if ($actual -eq $expected) { continue }
                        Write-Output ('ENV-VIS-DIVERGE kind=' + $kind + ' key=' + $candidateKey +
                            ' role=' + $role + ' field=' + $field + ' expected=' + $expected +
                            ' actual=' + $actual + ' (lines=' + $lineCounts[$referenceRole + '/' + $kind] +
                            ' vs ' + $lineCounts[$role + '/' + $kind] + ')')
                        $kindFailed = $true
                        $reported = $true
                        break
                    }
                }
            }
            if (-not $kindFailed -and -not $Quiet) {
                Write-Output ('ENV-VIS-AGREE kind=' + $kind + ' lines=' + $kindLines + ' keys=' +
                    $keyCount + ' ends=' + $ends.Count)
            }
        }
    }
    else {
        # 黄色：产品的 trap 列按端角色取值 —— 逐端原样打出来 + 记账，不参与红绿
        foreach ($role in $ends) {
            $line = $lastPerRole[$role]['(all)']
            $parts = @()
            foreach ($field in @($kindPolicy.Identity + $kindPolicy.Accounted)) {
                $parts += ($field + '=' + (Get-FieldValue $line $field))
            }
            Write-Output ('ENV-VIS-READ kind=' + $kind + ' role=' + $role + ' observations=' + ([string]::Join(' ', $parts)))
        }
        Write-Output ('ENV-VIS-NOT-GATED kind=' + $kind + ' ends=' + $ends.Count +
            ' (no verbatim cross-end comparison: the product prints role-dependent values there; the relationship judges are what can red this kind; file order is taken as time order because the line carries no tSeconds)')
    }

    # ------------------------------------------------------------------
    # 第二层：取值期望（只有 gated kind 有；与跨端无关）
    # ------------------------------------------------------------------
    if ($kindPolicy.GatedKind) {
        foreach ($role in $ends) {
            foreach ($candidateKey in @($lastPerRole[$role].Keys)) {
                $line = $lastPerRole[$role][$candidateKey]
                if ($kind -eq 'cart') {
                    $vis = Get-FieldValue $line 'vis'
                    if ($vis -ne 'occupied' -and $vis -ne 'empty') {
                        Write-Output ('ENV-VIS-VALUE-FAIL kind=cart key=' + $candidateKey + ' role=' + $role +
                            ' field=vis value=' + $vis + ' expected=occupied|empty')
                        $kindFailed = $true
                    }
                    $childPerp = Get-FieldValue $line 'childPerp'
                    if ($childPerp -ne '0' -and $childPerp -ne '1') {
                        Write-Output ('ENV-VIS-VALUE-FAIL kind=cart key=' + $candidateKey + ' role=' + $role +
                            ' field=childPerp value=' + $childPerp + ' expected=0|1')
                        $kindFailed = $true
                    }
                    if ($vis -eq 'occupied') {
                        if ($childPerp -ne '1') {
                            Write-Output ('ENV-VIS-VALUE-FAIL kind=cart key=' + $candidateKey + ' role=' + $role +
                                ' field=childPerp value=' + $childPerp + ' expected=1 (vis=occupied)')
                            $kindFailed = $true
                        }
                        $spriteH = Get-Number (Get-FieldValue $line 'spriteH')
                        if ($null -eq $spriteH -or -not (Test-NumberIn $spriteH @(-0.6, -1.25))) {
                            Write-Output ('ENV-VIS-VALUE-FAIL kind=cart key=' + $candidateKey + ' role=' + $role +
                                ' field=spriteH value=' + (Get-FieldValue $line 'spriteH') + ' expected=-0.600|-1.250 (vis=occupied)')
                            $kindFailed = $true
                        }
                        $childH = Get-Number (Get-FieldValue $line 'childH')
                        if ($null -eq $childH -or -not (Test-NumberIn $childH @(-2.5))) {
                            Write-Output ('ENV-VIS-VALUE-FAIL kind=cart key=' + $candidateKey + ' role=' + $role +
                                ' field=childH value=' + (Get-FieldValue $line 'childH') + ' expected=-2.500 (vis=occupied)')
                            $kindFailed = $true
                        }
                    }
                    elseif ($vis -eq 'empty') {
                        $spriteH = Get-Number (Get-FieldValue $line 'spriteH')
                        if ($null -eq $spriteH -or -not (Test-NumberIn $spriteH @(-1.0))) {
                            Write-Output ('ENV-VIS-VALUE-FAIL kind=cart key=' + $candidateKey + ' role=' + $role +
                                ' field=spriteH value=' + (Get-FieldValue $line 'spriteH') + ' expected=-1.000 (vis=empty)')
                            $kindFailed = $true
                        }
                        $childHText = Get-FieldValue $line 'childH'
                        $childH = Get-Number $childHText
                        if ($null -eq $childH) {
                            Write-Output ('ENV-VIS-VALUE-NOTE kind=cart key=' + $candidateKey + ' role=' + $role +
                                ' field=childH value=' + $childHText +
                                ' (the product prints "-" when the cargo child sprite is absent; unreadable, not judged)')
                        }
                        elseif (-not (Test-NumberIn $childH @(0.125))) {
                            Write-Output ('ENV-VIS-VALUE-FAIL kind=cart key=' + $candidateKey + ' role=' + $role +
                                ' field=childH value=' + $childHText + ' expected=0.125 (vis=empty)')
                            $kindFailed = $true
                        }
                    }
                    $clip = Get-FieldValue $line 'clip'
                    if ($script:CartClips -notcontains $clip) {
                        Write-Output ('ENV-VIS-VALUE-FAIL kind=cart key=' + $candidateKey + ' role=' + $role +
                            ' field=clip value=' + $clip + ' expected=' + ($script:CartClips -join '|'))
                        $kindFailed = $true
                    }
                }
                if ($kind -eq 'turret') {
                    $aimSlot = Get-FieldValue $line 'aimSlot'
                    if ($aimSlot -ne '0') {
                        Write-Output ('ENV-VIS-VALUE-FAIL kind=turret key=' + $candidateKey + ' role=' + $role +
                            ' field=aimSlot value=' + $aimSlot + ' expected=0')
                        $kindFailed = $true
                    }
                    $active = Get-FieldValue $line 'active'
                    if ($active -ne '0' -and $active -ne '1') {
                        Write-Output ('ENV-VIS-VALUE-FAIL kind=turret key=' + $candidateKey + ' role=' + $role +
                            ' field=active value=' + $active + ' expected=0|1')
                        $kindFailed = $true
                    }
                }
            }
        }
    }

    # ------------------------------------------------------------------
    # 黄色：只报数的列（跨端不同也只记账，永不改红绿）
    # ------------------------------------------------------------------
    $genericFields = @()
    foreach ($field in $kindPolicy.Accounted) {
        if ($kindPolicy.PerKey -notcontains $field) { $genericFields += $field }
    }
    foreach ($field in $genericFields) {
        $values = New-Object System.Collections.Generic.List[string]
        foreach ($role in $ends) {
            foreach ($candidateKey in @($lastPerRole[$role].Keys)) {
                $value = Get-FieldValue $lastPerRole[$role][$candidateKey] $field
                if ($value -eq '(absent)') { continue }
                if (-not $values.Contains($value)) { $values.Add($value) }
            }
        }
        if ($values.Count -gt 1) {
            $joined = [string]::Join('|', $values)
            Write-Output ('ENV-VIS-ACCOUNTED kind=' + $kind + ' field=' + $field + ' values=' + $joined)
            Add-AccountingRow ($kind + ' ' + $field + '=' + $joined)
        }
    }
    foreach ($field in $kindPolicy.PerKey) {
        foreach ($candidateKey in $keyUnion) {
            $values = New-Object System.Collections.Generic.List[string]
            foreach ($role in $ends) {
                if (-not (@($lastPerRole[$role].Keys) -contains $candidateKey)) { continue }
                $value = Get-FieldValue $lastPerRole[$role][$candidateKey] $field
                if ($value -eq '(absent)') { continue }
                if (-not $values.Contains($value)) { $values.Add($value) }
            }
            if ($values.Count -gt 1) {
                $joined = [string]::Join('|', $values)
                Write-Output ('ENV-VIS-ACCOUNTED kind=' + $kind + ' field=' + $field + ' key=' + $candidateKey +
                    ' values=' + $joined)
                Add-AccountingRow ($kind + ' ' + $field + ' key=' + $candidateKey + '=' + $joined)
            }
        }
    }

    # ------------------------------------------------------------------
    # trap 的关系式判据（两条能红；逐字比对不参与）+ 三条记账口径
    # 时间序 = 文件内出现顺序（行里没有 tSeconds，每 ~2s 一行）
    # ------------------------------------------------------------------
    if ($kind -eq 'trap') {
        foreach ($role in $ends) {
            $sequence = $rawLines[$role + '/trap']
            $streak = 0
            $streakStart = [double]0
            $idleReported = $false
            for ($index = 0; $index -lt $sequence.Count; $index++) {
                $line = $sequence[$index]
                $window = $index + 1
                $suppress = Get-Number (Get-FieldValue $line 'suppress')
                $replicaTotal = Get-Number (Get-FieldValue $line 'replicaTotal')
                $misses = Get-Number (Get-FieldValue $line 'misses')
                $skip = Get-Number (Get-FieldValue $line 'skip')

                # (1) 只销毁不重放：这一窗既抑制了本端那一份、又说明本端解析不出主机那一份
                if ($null -ne $suppress -and $null -ne $misses -and $misses -gt 0 -and $suppress -gt 0) {
                    Write-Output ('ENV-VIS-TRAP-FAIL reason=suppress-without-replay role=' + $role +
                        ' window=' + $window + ' suppress=' + (Get-FieldValue $line 'suppress') +
                        ' misses=' + (Get-FieldValue $line 'misses') +
                        ' (this window destroyed local shots although this end could not resolve the authority copy: the hole is back)')
                    $kindFailed = $true
                }
                elseif ($null -ne $skip -and $null -ne $misses -and $skip -gt 0 -and $misses -gt 0) {
                    # 允许的逐发 fail-open，但和 misses 一起说明"主机那份客户端看不见" —— 记账，不判红
                    Write-Output ('ENV-VIS-TRAP-ACCOUNTED reason=skip-with-misses role=' + $role +
                        ' window=' + $window + ' skip=' + (Get-FieldValue $line 'skip') +
                        ' misses=' + (Get-FieldValue $line 'misses') +
                        ' (per-shot fail-open plus an unresolvable authority shot: allowed by design, accounted here)')
                    Add-AccountingRow ('trap skip-with-misses role=' + $role + ' window=' + $window +
                        ' skip=' + (Get-FieldValue $line 'skip') + ' misses=' + (Get-FieldValue $line 'misses'))
                }

                # (2) 跨端缺口在下面的按端循环之后判：本端最终 replicaTotal 不得小于主机 hostShots
                #     （旧的关系式②——同端 Δsuppress > ΔreplicaTotal ⇒ 红——已删：suppress 是本端
                #      自己那门炮的开火数，与主机开火数不必相等；那一形态现在只记账）

                # (3) 炮塔空转：authority 连着开着好几个窗口，累计重放数一动不动
                if ((Get-FieldValue $line 'authority') -eq '1') {
                    if ($streak -eq 0) { $streakStart = $replicaTotal }
                    $streak = $streak + 1
                    if ($streak -ge 3 -and -not $idleReported -and $null -ne $replicaTotal -and
                        $replicaTotal -eq $streakStart) {
                        Write-Output ('ENV-VIS-TRAP-FAIL reason=turret-idle role=' + $role +
                            ' authority-run=' + $streak + ' replicaTotal=' + (Get-FieldValue $line 'replicaTotal') +
                            ' (authority stayed live for >=3 windows with no replay growth)')
                        $kindFailed = $true
                        $idleReported = $true
                    }
                }
                else { $streak = 0 }
            }
        }

        # (2) 跨端缺口 —— "只销毁不重放"唯一站得住的判据：
        #     本端最终 `replicaTotal`（主机那份物化成功的累计数）不得小于主机开火数 `hostShots`。
        #     参考值取主机**倒数第二行**（约 2s 之前那一拍）：四端各自按 ~2s 节拍打印，末拍覆盖的
        #     时间窗本来就对不齐，用上一拍把这点时序差吃掉，避免假红。真的丢了主机那一发时缺口是
        #     **累计**的，不会因为退一拍就消失。
        $hostRole = ''
        foreach ($role in $ends) {
            foreach ($line in $rawLines[$role + '/trap']) {
                if ((Get-FieldValue $line 'role') -eq 'host') { $hostRole = $role; break }
            }
            if ($hostRole -ne '') { break }
        }
        if ($hostRole -eq '') {
            Write-Output ('ENV-VIS-TRAP-ACCOUNTED reason=no-host-end (no trap summary line carries role=host' +
                ' in this run: the cross-end shortfall judge did not run)')
            Add-AccountingRow 'trap no-host-end (cross-end shortfall judge did not run)'
        }
        else {
            $hostSequence = $rawLines[$hostRole + '/trap']
            $referenceIndex = $hostSequence.Count - 1
            if ($hostSequence.Count -ge 2) { $referenceIndex = $hostSequence.Count - 2 }
            $referenceShots = Get-Number (Get-FieldValue $hostSequence[$referenceIndex] 'hostShots')
            if ($null -ne $referenceShots) {
                foreach ($role in $ends) {
                    $sequence = $rawLines[$role + '/trap']
                    $last = $sequence[$sequence.Count - 1]
                    if ((Get-FieldValue $last 'role') -ne 'client') { continue }
                    $finalReplica = Get-Number (Get-FieldValue $last 'replicaTotal')
                    $finalSuppress = Get-Number (Get-FieldValue $last 'suppress')
                    if ($null -eq $finalReplica) { continue }
                    if ($finalReplica -lt $referenceShots) {
                        Write-Output ('ENV-VIS-TRAP-FAIL reason=replica-shortfall role=' + $role +
                            ' clientReplicaTotal=' + (Get-FieldValue $last 'replicaTotal') +
                            ' hostShots=' + (Get-FieldValue $hostSequence[$referenceIndex] 'hostShots') +
                            ' hostRefLine=' + ($referenceIndex + 1) + '/' + $hostSequence.Count +
                            ' (the host authored more trap bullets than this end ever materialised: a destroyed' +
                            ' local shot without a delivered authority copy is exactly the hole)')
                        $kindFailed = $true
                    }
                    if ($null -ne $finalSuppress -and $finalSuppress -gt $finalReplica) {
                        $surplus = $finalSuppress - $finalReplica
                        Write-Output ('ENV-VIS-TRAP-ACCOUNTED reason=surplus-suppression role=' + $role +
                            ' suppress=' + (Get-FieldValue $last 'suppress') +
                            ' replicaTotal=' + (Get-FieldValue $last 'replicaTotal') + ' surplus=' + $surplus +
                            ' (this end''s own turret fired more times than the host inside an open authority' +
                            ' window: the surplus is this end''s extra local fires being hidden, not a missing replay)')
                        Add-AccountingRow ('trap surplus-suppression role=' + $role + ' suppress=' +
                            (Get-FieldValue $last 'suppress') + ' replicaTotal=' +
                            (Get-FieldValue $last 'replicaTotal') + ' surplus=' + $surplus)
                    }
                }
            }
        }

        # 已声明的缺口：fail-open 签名（主机 hostShots=0 且有客户端 suppress=0）—— 记账，不判红
        $hostZeroShots = $false
        $clientZeroSuppress = $false
        foreach ($role in $ends) {
            foreach ($line in $rawLines[$role + '/trap']) {
                $lineRole = Get-FieldValue $line 'role'
                if ($lineRole -eq 'host' -and (Get-FieldValue $line 'hostShots') -eq '0') { $hostZeroShots = $true }
                if ($lineRole -eq 'client' -and (Get-FieldValue $line 'suppress') -eq '0') { $clientZeroSuppress = $true }
            }
        }
        if ($hostZeroShots -and $clientZeroSuppress) {
            Write-Output ('ENV-VIS-GAP kind=trap reading=hostShots=0-and-suppress=0 (turret phase/activation is uncovered this round; fail-open must never read as a pass)')
            Add-AccountingRow 'trap gap hostShots=0-and-suppress=0 (declared gap, not a failure)'
        }
    }

    if ($kindFailed) { $failedKinds.Add($kind) }
}

# ---------------------------------------------------------------------------
# 结论
# ---------------------------------------------------------------------------
if ($failedKinds.Count -eq 0) {
    Write-Output ('ENV-VIS-CROSS-END-OK kinds=3 gated=2 gaps=' + $script:GapKinds.Count +
        ' lines=' + $totalLines + ' ends=' + $present.Count)
    exit 0
}
Write-Output ('ENV-VIS-CROSS-END-FAIL kinds=' + [string]::Join(',', $failedKinds) + ' run=' + $script:RunFull)
exit 1
