param(
    # 两次跑批的目录（各含 A/B/C/D 子目录与 player.log）
    [Parameter(Mandatory = $true)][string]$RunA,
    [Parameter(Mandatory = $true)][string]$RunB
)
$ErrorActionPreference = 'Stop'

# P5-20/V-2 的夹具：比较"同种子两遍生成"是否一致。
#
# 为什么不用 `inputs/room-validation.tsv`：那是**静态测试资产校验**（房名/尺寸/SHA），与运行时种子无关，
# 用它做比较会得到**空洞一致**（实测两跑逐字节相同，但异种子跑也照样相同）。见台账 F.23。
#
# 真正的运行时布局在夹具的 `MAP` 行里（`TestDungeonFactory.TraceSink`）：
#   `… A MAP 19:04:41.717 flow=F1_Castle_Flow_04_FourSmallWings nodes=17 fallback=… | n1:… | n2:…`
# 行首带**时间戳**，因此比较前必须先剥掉时间戳（否则"同种子两跑"会因时间不同判为不等 —— 实测踩到）。

function Get-LayoutFingerprint([string]$Run) {
    $log = Join-Path $Run 'A\player.log'
    if (-not (Test-Path -LiteralPath $log)) { throw "missing log: $log" }
    $line = Get-Content -LiteralPath $log | Where-Object { $_ -match ' MAP ' -and $_ -match 'flow=F' } | Select-Object -First 1
    if (-not $line) { throw "no MAP flow line in $log" }
    # 版面：`<时间> <可读时间> flow=…` —— 去掉前两个 token（时间与时间戳）。
    $idx = $line.IndexOf('flow=')
    if ($idx -lt 0) { throw "malformed MAP line: $line" }
    return $line.Substring($idx)
}

$fingerprintA = Get-LayoutFingerprint -Run $RunA
$fingerprintB = Get-LayoutFingerprint -Run $RunB
Write-Output ("LAYOUT-A " + $RunA)
Write-Output ("LAYOUT-B " + $RunB)
if ($fingerprintA -eq $fingerprintB) {
    Write-Output "LAYOUT-RESULT IDENTICAL"
} else {
    Write-Output "LAYOUT-RESULT DIFFERENT"
    # 指出首个不同位置，便于诊断（同种子两跑出现差异时就是缺陷证据）。
    $limit = [Math]::Min($fingerprintA.Length, $fingerprintB.Length)
    for ($i = 0; $i -lt $limit; $i++) {
        if ($fingerprintA[$i] -ne $fingerprintB[$i]) {
            $sliceA = $fingerprintA.Substring($i, [Math]::Min(60, $fingerprintA.Length - $i))
            $sliceB = $fingerprintB.Substring($i, [Math]::Min(60, $fingerprintB.Length - $i))
            Write-Output ("LAYOUT-FIRST-DIFF at=" + $i + " a='" + $sliceA + "' b='" + $sliceB + "'")
            break
        }
    }
}
