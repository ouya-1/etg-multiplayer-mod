#Requires -Version 7.0
# #89 观察器字段派生的离线自证（正例 + 负控）。
# compile-gate 会把观察器编成 DLL；本脚本用反射驱动其中的纯 C# `HighPriestFields`
# （签名里没有 Unity 类型），因此可以在不开游戏的前提下证明：
#   1) 完整输入 ⇒ N1..N5 全部是 observed(...) 且带真实数值；
#   2) 缺任一相位 ⇒ 对应字段落到 unobserved(phase-absent:...)，不写 0 冒充、不写 not-implemented；
#   3) 头部没被隐藏过 ⇒ recloak 不得报 restored=1（负控：不许把「一直可见」说成「恢复」）。
param(
    [Parameter(Mandatory)][string]$Dll,
    [switch]$Quiet
)
$ErrorActionPreference = 'Stop'
$checks = [Collections.Generic.List[object]]::new()
$failed = [Collections.Generic.List[string]]::new()
function Check([string]$Name, [bool]$Pass, [string]$Detail = '') {
    $checks.Add([ordered]@{ name = $Name; pass = $Pass; detail = $Detail })
    if (-not $Pass) { $failed.Add($Name) }
}
$asm = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Dll).Path)
$fsType = $asm.GetType('HighPriestFieldSet', $true)
$fields = $asm.GetType('HighPriestFields', $true)
function NewSet { return [Activator]::CreateInstance($fsType) }
function Call([string]$Name, $Set) { return [string]$fields.GetMethod($Name).Invoke($null, [object[]]@($Set)) }

function NewFullSet {
    $s = NewSet
    $s.headSprites = [int[]]@(10, 11, 12)
    $s.amuletSprites = [int[]]@(20, 21)
    $s.headEnabledFrames = 400
    $s.headDisabledFrames = 30
    $s.headRendererOffFrames = 2
    $s.amuletEnabledFrames = 250
    $s.amuletMissingFrames = 0
    $s.mergoStates = [string[]]@('Idle', 'OutAnim', 'Fading', 'Firing', 'Unfading', 'InAnim', 'Idle')
    $s.mergoTransitions = 6
    $s.darkEdges = 4
    $s.darkOnFrame = 340
    $s.darkOffFrame = 640
    $s.deathFrame = 648
    $s.role = 'A'
    $s.replicaDeathSeen = $true
    $s.replicaDeathFrame = 700
    $s.ambientBaseline = 0.4
    $s.ambientMin = 0.05
    $s.ambientRestoreFrame = 420
    $s.replicaSeen = $true
    $s.replicaSamples = 120
    $s.replicaDarkFrame = 350
    $s.replicaDarkOffFrame = 660
    return $s
}

$full = NewFullSet
$n1 = Call 'N1' $full; $n2 = Call 'N2' $full; $n3 = Call 'N3' $full; $n4 = Call 'N4' $full; $n5 = Call 'N5' $full
# ---- 正例：五个字段都必须是实测行，且带真实数值
foreach ($pair in @(@('N1', $n1), @('N2', $n2), @('N3', $n3), @('N4', $n4), @('N5', $n5))) {
    Check ('positive-' + $pair[0] + '-observed') ($pair[1].StartsWith('observed(sample-only)')) $pair[1]
    Check ('positive-' + $pair[0] + '-no-absent') (-not $pair[1].Contains('unobserved(')) $pair[1]
}
Check 'positive-N1-head' ($n1.Contains('head=present=1 sprites=10,11,12')) $n1
Check 'positive-N1-amulet' ($n1.Contains('amulet=present=1 sprites=20,21')) $n1
Check 'positive-N1-enabled' ($n1.Contains('enabled=400/30')) $n1
Check 'positive-N2-recloak' ($n2.Contains('hiddenFrames=30') -and $n2.Contains('recloak=restored=1')) $n2
Check 'positive-N3-mergo' ($n3.Contains('mergoStates=Idle>OutAnim>Fading>Firing>Unfading>InAnim>Idle') -and $n3.Contains('transitions=6')) $n3
Check 'positive-N3-dark' ($n3.Contains('darkEdges=4') -and $n3.Contains('darkOn=340') -and $n3.Contains('darkOff=640')) $n3
Check 'positive-N4-death' ($n4.Contains('isDeadSeen=1 deathFrame=648')) $n4
Check 'positive-N5-ambient' ($n5.Contains('ambientRestored=420') -and $n5.Contains('ambientMin=0.050')) $n5
Check 'positive-N5-replica' ($n5.Contains('replica=seen=1 samples=120') -and $n5.Contains('darkOn=350') -and $n5.Contains('darkOff=660')) $n5

# ---- 负控：缺相位 ⇒ phase-absent（不是 0，也不是 not-implemented）
$empty = NewSet
foreach ($pair in @(@('N1', 'intro-not-observed'), @('N2', 'fight-not-observed'),
    @('N3', 'no-independent-transition-confirmed'), @('N4', 'death-not-reached'),
    @('N5', 'retirement-not-observed'))) {
    $text = Call $pair[0] $empty
    Check ('negative-empty-' + $pair[0]) ($text -eq ('unobserved(phase-absent:' + $pair[1] + ')')) $text
}
$noHead = NewFullSet; $noHead.headSprites = [int[]]@(); $noHead.headEnabledFrames = 0; $noHead.headDisabledFrames = 0
Check 'negative-no-head-N1' ((Call 'N1' $noHead).Contains('head=present=0 sprites=-')) (Call 'N1' $noHead)
Check 'negative-no-head-N2' ((Call 'N2' $noHead).StartsWith('unobserved(phase-absent:fight-not-observed)')) (Call 'N2' $noHead)
$noMergo = NewFullSet; $noMergo.mergoStates = [string[]]@(); $noMergo.mergoTransitions = 0; $noMergo.darkEdges = 0
Check 'negative-no-transition-N3' ((Call 'N3' $noMergo).StartsWith('unobserved(phase-absent:no-independent-transition-confirmed)')) (Call 'N3' $noMergo)
$noDeath = NewFullSet; $noDeath.deathFrame = -1
Check 'negative-no-death-N4' ((Call 'N4' $noDeath).StartsWith('unobserved(phase-absent:death-not-reached)')) (Call 'N4' $noDeath)
# 客机没有专属 death controller：它的死亡读数是「副本移除」，必须写清通道，不能用 healthHaver 的 0 冒充。
$client = NewFullSet; $client.role = 'B'; $client.deathFrame = -1
$n4B = Call 'N4' $client
Check 'positive-N4-client-replica-removal' ($n4B.Contains('replicaDeath=seen=1 deathFrame=700') -and $n4B.Contains('channel=replica-removal')) $n4B
$clientNoDeath = NewFullSet; $clientNoDeath.role = 'B'; $clientNoDeath.deathFrame = -1; $clientNoDeath.replicaDeathSeen = $false
Check 'negative-N4-client-no-death' ((Call 'N4' $clientNoDeath).StartsWith('unobserved(phase-absent:death-not-reached)')) (Call 'N4' $clientNoDeath)

# ---- 负控：头部从未被隐藏 ⇒ recloak 不得报 restored=1
$neverHidden = NewFullSet; $neverHidden.headDisabledFrames = 0
$n2Never = Call 'N2' $neverHidden
Check 'negative-recloak-not-claimed' ($n2Never.Contains('recloak=restored=0')) $n2Never
Check 'negative-recloak-detail' ($n2Never.Contains('hiddenFrames=0')) $n2Never

# ---- 负控：不许出现 not-implemented 戳
$allTexts = @($n1, $n2, $n3, $n4, $n5)
Check 'no-not-implemented-token' (@($allTexts | Where-Object { $_.Contains('unobserved(not-implemented') }).Count -eq 0) 'five fields'

$status = if ($failed.Count) { 'FAIL' } else { 'PASS' }
if (-not $Quiet) {
    foreach ($c in $checks) { if (-not $c.pass) { Write-Output ('CHECK FAIL ' + $c.name + ' :: ' + $c.detail) } }
}
Write-Output ('OBSERVATION-GATE-CHECKS checked=' + $checks.Count + ' failed=[' + ($failed -join ',') + '] status=' + $status + ' gate=highpriest-field-self-proof')
if ($failed.Count) { exit 1 }
exit 0
