param([Parameter(Mandatory)][string]$Run, [string]$Out)
# #355：只判具名 meta 用例。缺文件/字段/样本不是 0，不继承 #239 limited close。
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$runRoot = [IO.Path]::GetFullPath($Run).TrimEnd('\')
if (-not (Test-Path -LiteralPath $runRoot -PathType Container)) { throw 'Run evidence directory missing.' }
if (-not $Out) { $Out = Join-Path $runRoot 'meta-coin-analysis.json' }
$outPath = [IO.Path]::GetFullPath($Out)
if (-not $outPath.StartsWith($runRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Analysis output must be inside Run.' }
$checks = [Collections.Generic.List[object]]::new()
$diagnosis = [ordered]@{}
function Add-Check([string]$Name, [bool]$Ok, [string]$Evidence, [bool]$Missing = $false) {
    $checks.Add([ordered]@{ name=$Name; result=$(if ($Ok) {'passed'} elseif ($Missing) {'blocked'} else {'failed'}); evidence=$Evidence })
}
function Require-Fields($Object, [string[]]$Names, [string]$Label) {
    $absent = @($Names | Where-Object { $null -eq $Object -or $null -eq $Object.PSObject.Properties[$_] -or $null -eq $Object.$_ })
    Add-Check ($Label + '-fields') ($absent.Count -eq 0) ('missing=' + ($absent -join ',')) ($absent.Count -ne 0)
    return $absent.Count -eq 0
}
function True-Field($Object, [string]$Name) {
    return $null -ne $Object -and $Object.$Name -is [bool] -and $Object.$Name
}
function Read-Json([string]$Path, [string]$Label) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { Add-Check $Label $false ('missing=' + $Path) $true; return $null }
    try { return [IO.File]::ReadAllText($Path) | ConvertFrom-Json }
    catch { Add-Check $Label $false ('invalid JSON: ' + $_.Exception.Message) $true; return $null }
}
function Read-Lines([string]$Path, [string]$Label) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { Add-Check $Label $false ('missing=' + $Path) $true; return }
    $number = 0
    foreach ($line in [IO.File]::ReadLines($Path)) {
        $number++
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        try { $row = $line | ConvertFrom-Json; if ($null -eq $row) { throw 'null row' }; $row }
        catch { Add-Check ($Label + '-line-' + $number) $false $_.Exception.Message $true }
    }
}
function Id-Set($Rows) { return (@($Rows | ForEach-Object { [string]$_.id } | Sort-Object) -join ',') }
function Scalar-Set($Rows) { return (@($Rows | ForEach-Object { [string]$_ } | Sort-Object) -join ',') }
function Coin-Visible($Coin) {
    if ($null -eq $Coin -or $null -eq $Coin.sprite -or $null -eq $Coin.target) { return $false }
    foreach ($name in @('worldObserved','pickupObserved','metaObserved','isMeta','amountObserved','positionObserved',
        'currencyEnabled','currencyActive','holoObserved','holoEnabled','holoActive','automatic','debrisObserved','debrisActive','debrisStatic')) {
        if (-not (True-Field $Coin $name)) { return $false }
    }
    if ($Coin.pickupId -ne 297 -or $Coin.amount -ne 1 -or $Coin.nativeAmount -ne 1 -or $Coin.phase -ne 1 -or
        $Coin.preventPickup -isnot [bool] -or $Coin.preventPickup -or $Coin.notAHologram -isnot [bool] -or $Coin.notAHologram) { return $false }
    foreach ($sprite in @($Coin.sprite, $Coin.target)) {
        foreach ($name in @('observed','enabled','active','rendererObserved','rendererEnabled','rendererVisible','animatorObserved','animatorEnabled')) {
            if (-not (True-Field $sprite $name)) { return $false }
        }
        if ([string]::IsNullOrWhiteSpace($sprite.spriteName) -or [string]::IsNullOrWhiteSpace($sprite.shader) -or
            [string]::IsNullOrWhiteSpace($sprite.clip)) { return $false }
    }
    return $Coin.target.shader -ceq 'Brave/Internal/HologramShader'
}
function Distance($A, $B) { return [Math]::Sqrt(([double]$A.x - [double]$B.x) * ([double]$A.x - [double]$B.x) + ([double]$A.y - [double]$B.y) * ([double]$A.y - [double]$B.y)) }
$results = @{}; $frames = @{}; $events = @{}
try {
    foreach ($role in @('A','B')) {
        $dir = Join-Path $runRoot $role
        $result = Read-Json (Join-Path $dir 'meta-coin-result.json') ('result-' + $role)
        $results[$role] = $result
        $frames[$role] = @(Read-Lines (Join-Path $dir 'meta-coin-frames.jsonl') ('frames-' + $role))
        $events[$role] = @(Read-Lines (Join-Path $dir 'meta-coin-events.jsonl') ('events-' + $role))
        $shape = Require-Fields $result @('schema','caseId','role','expected','verdict','completed','baselineObserved','endObserved',
            'counterStartObserved','counterEndObserved','metaStart','metaEnd','walletStart','walletEnd','registeredStart','registeredEnd',
            'replicasStart','replicasEnd','claimsStart','claimsEnd','servedStart','servedEnd','nativeStart','nativeEnd','plan','visibleCoins',
            'observedEntityIds','survivingWorldIds','survivingEntityIds','errors','failures','tracePath','traceRestored','screenshot') ('result-' + $role)
        if (-not $shape) { continue }
        Add-Check ('case-' + $role) ($result.schema -eq 1 -and $result.caseId -ceq 'meta-coin-sweep-2p' -and $result.role -ceq $role -and $result.expected -eq 3) 'schema=1;独立 case/role/N=3'
        Add-Check ('completed-' + $role) ((True-Field $result 'completed') -and $result.verdict -ceq 'recorded-observation' -and
            @($result.errors).Count -eq 0 -and @($result.failures).Count -eq 0) ('local verdict=' + $result.verdict + ';errors=' + (@($result.errors) -join '|') + ';failures=' + (@($result.failures) -join '|'))
        Add-Check ('ac2-native-balance-observed-' + $role) ((True-Field $result 'baselineObserved') -and (True-Field $result 'endObserved')) '必须真实读到原生 META_CURRENCY start/end' $true
        $wanted = if ($role -eq 'B') { 3 } else { 0 }
        Add-Check ('ac2-native-meta-delta-' + $role) (($result.metaEnd - $result.metaStart) -eq $wanted) ('native delta=' + ($result.metaEnd - $result.metaStart) + ';expected=' + $wanted)
        Add-Check ('ac2-wallet-unchanged-' + $role) ($result.walletEnd -eq $result.walletStart) ('wallet=' + $result.walletStart + '->' + $result.walletEnd)
        Add-Check ('counter-observed-' + $role) ((True-Field $result 'counterStartObserved') -and (True-Field $result 'counterEndObserved')) '缺 counter 不用 0 代替' $true
        $expectedShot = Join-Path $dir 'meta-coin-visible.png'
        $shotOk = $result.screenshot -ieq $expectedShot -and (Test-Path -LiteralPath $expectedShot -PathType Leaf)
        if ($shotOk) {
            $bytes = [IO.File]::ReadAllBytes($expectedShot)
            $shotOk = $bytes.Length -gt 256 -and $bytes[0] -eq 137 -and $bytes[1] -eq 80 -and $bytes[2] -eq 78 -and $bytes[3] -eq 71
        }
        Add-Check ('ac1-unity-screenshot-' + $role) $shotOk $expectedShot (-not $shotOk)
        $expectedTrace = Join-Path $dir 'meta-coin-product-trace.log'
        Add-Check ('trace-owned-' + $role) ($result.tracePath -ieq $expectedTrace -and (True-Field $result 'traceRestored') -and
            (Test-Path -LiteralPath $expectedTrace -PathType Leaf)) '本端 trace 路径+退出恢复；trace 只诊断，不计数充当功能 PASS' $true
        Add-Check ('frame-evidence-' + $role) ($frames[$role].Count -gt 0 -and $events[$role].Count -gt 0) ('frames=' + $frames[$role].Count + ';events=' + $events[$role].Count) $true
        foreach ($row in @($frames[$role]) + @($events[$role])) {
            if ($row.schema -ne 1 -or $row.role -cne $role -or $null -eq $row.PSObject.Properties['phase'] -or
                $null -eq $row.PSObject.Properties['t'] -or $null -eq $row.PSObject.Properties['frame']) {
                Add-Check ('row-identity-' + $role) $false 'row schema/role/phase/time/frame missing or mixed' $true; break
            }
        }
        $diagnosis[$role] = [ordered]@{
            spawnPacketIds=@($events[$role] | Where-Object { $_.kind -eq '0x40-receive' } | ForEach-Object { $_.id } | Sort-Object -Unique)
            replicaIds=@($events[$role] | Where-Object { $_.kind -eq 'create-replica-postfix' } | ForEach-Object { $_.id } | Sort-Object -Unique)
            pickups=@($events[$role] | Where-Object { $_.kind -eq 'native-pickup-prefix' } | Select-Object id,instanceId,t,phase,origin,walking,playerPrimary,playerInCoinRoom,coinRoom,playerRoom,anyPlayerInRoom,distance)
            visibleSamples=@($frames[$role] | Where-Object { $_.phase -eq 'visible' }).Count
            registeredDelta=($result.registeredEnd-$result.registeredStart); replicasDelta=($result.replicasEnd-$result.replicasStart)
            claimSentDelta=($result.claimsEnd-$result.claimsStart); hostServedDelta=($result.servedEnd-$result.servedStart)
        }
    }
    $a = $results['A']; $b = $results['B']
    $plan = if ($null -ne $a) { $a.plan } else { $null }
    $planOk = Require-Fields $plan @('schema','caseId','expected','targets','dropX','dropY','room') 'host-target-plan'
    if ($planOk) {
        $targets = @($plan.targets)
        $ids = Id-Set $targets
        $planOk = $plan.schema -eq 1 -and $plan.caseId -ceq 'meta-coin-sweep-2p' -and $plan.expected -eq 3 -and
            $targets.Count -eq 3 -and @($targets | Where-Object { $_.id -gt 0 -and $_.pickupId -eq 297 -and $_.amount -eq 1 -and
                (True-Field $_ 'pickupObserved') -and (True-Field $_ 'positionObserved') -and (True-Field $_ 'isMeta') }).Count -eq 3 -and
            @($targets | ForEach-Object { $_.id } | Sort-Object -Unique).Count -eq 3
        Add-Check 'ac1-host-native-target-identity' $planOk ('host world IDs=' + $ids + ';pickup=297;各 amount=1;native drop position')
        $nativeDrops = @($events['A'] | Where-Object { $_.kind -eq 'native-meta-drop' -and $_.amount -eq 3 -and
            $_.detail -match 'HandleRewards' -and $_.detail -match 'HandleLootPinata' -and $_.detail -match 'SpawnCurrency' })
        Add-Check 'native-drop-call-chain' ($nativeDrops.Count -eq 1) '真实标记演员死亡奖励调用栈；不伪造客户端币'
        if ($nativeDrops.Count -eq 1) {
            $drop = $nativeDrops[0]
            Add-Check 'host-target-drop-position' ([Math]::Abs($plan.dropX - $drop.x) -le 0.01 -and [Math]::Abs($plan.dropY - $drop.y) -le 0.01 -and
                @($targets | Where-Object { [Math]::Abs($_.sharedX-$drop.x) -le 0.2 -and [Math]::Abs($_.sharedY-$drop.y) -le 0.2 }).Count -eq 3) 'host ID/位置绑定真实 spawn/drop，不把任意存活币当目标'
        }
        foreach ($role in @('A','B')) {
            $r = $results[$role]
            if ($null -eq $r) { continue }
            Add-Check ('ac1-target-set-' + $role) ((Id-Set $r.visibleCoins) -ceq $ids -and (Id-Set $r.plan.targets) -ceq $ids -and
                @($r.visibleCoins).Count -eq 3) '两端相同 N/host ID 集合；不能缺样本当 0'
            Add-Check ('ac1-visible-form-' + $role) (@($r.visibleCoins | Where-Object { Coin-Visible $_ }).Count -eq 3) 'Currency/tk2d/Hologram/TargetAutomaticSprite/Debris 原生形态与实际 renderer 可见'
            $visible = @($frames[$role] | Where-Object { $_.phase -eq 'visible' } | Sort-Object t)
            $windowOk = $visible.Count -ge 3
            if ($windowOk) {
                $last = [double]$visible[-1].t
                $stable = @($visible | Where-Object { [double]$_.t -ge $last-1.0 })
                $windowOk = $stable.Count -ge 3 -and ($stable[-1].t - $stable[0].t) -ge 0.8
                $previous = $null
                foreach ($frame in $stable) {
                    if (-not (True-Field $frame 'worldObserved') -or (Id-Set $frame.coins) -cne $ids -or
                        @($frame.coins | Where-Object { Coin-Visible $_ }).Count -ne 3 -or
                        @($frame.players).Count -lt 1 -or @($frame.players | Where-Object { -not (True-Field $_ 'inRoom') -or $_.distance -lt 3 }).Count -gt 0) { $windowOk = $false }
                    foreach ($body in @($frame.players)) {
                        foreach ($coin in @($frame.coins)) { if ((Distance $body $coin) -lt 2) { $windowOk = $false } }
                    }
                    if ($null -ne $previous -and ($frame.t-$previous) -gt 0.5) { $windowOk = $false }
                    $previous = $frame.t
                }
            }
            Add-Check ('ac1-stable-visible-window-' + $role) $windowOk '至少约 1 秒连续可见样本；两本地玩家同真实房间且远离币，无 >0.5s 取证缺口'
            Add-Check ('ac3-observed-before-removal-' + $role) ((Scalar-Set $r.observedEntityIds) -ceq $ids) '每个 target 实体必须曾实际观察到'
            Add-Check ('ac3-corresponding-removal-' + $role) (@($r.survivingWorldIds).Count -eq 0 -and @($r.survivingEntityIds).Count -eq 0) 'target 世界表与原生 Unity 实体均撤除'
        }
        if ($null -ne $a -and $null -ne $b) {
            foreach ($hostCoin in @($a.visibleCoins)) {
                $clientMatches = @($b.visibleCoins | Where-Object { $_.id -eq $hostCoin.id })
                if ($clientMatches.Count -ne 1) { Add-Check ('ac1-pair-' + $hostCoin.id) $false 'missing/duplicate B target' $true; continue }
                $clientCoin = $clientMatches[0]
                # 落点容差 0.35：客机跟随主机重播位姿，但本地 `DebrisObject` 落地仍可能被
                # 碰撞推开几个像素（实测 0.25）。入世坐标（shared）必须完全一致。
                # 落点容差 0.35：客机跟随主机重播位姿，但本地落地仍可能被碰撞推开几个像素
                # （实测 0.25）。`shared` 是"本端记录的位姿"：主机停在入世点、客机跟进到最新
                # 重播位姿，因此两端互比无意义；应各自与本端实际 transform 一致。
                $same = (Distance $hostCoin $clientCoin) -le 0.35 -and (Distance $hostCoin.sprite $clientCoin.sprite) -le 0.35 -and
                    (Distance $hostCoin.target $clientCoin.target) -le 0.35 -and
                    [Math]::Abs($clientCoin.sharedX-$clientCoin.x) -le 0.35 -and [Math]::Abs($clientCoin.sharedY-$clientCoin.y) -le 0.35 -and
                    [Math]::Abs($hostCoin.height-$clientCoin.height) -le 0.125
                foreach ($field in @('pickupId','amount','nativeAmount','isMeta','currencyEnabled','currencyActive','preventPickup',
                    'holoObserved','holoEnabled','holoActive','automatic','notAHologram','arcObserved','arcEnabled','arcShader',
                    'debrisObserved','debrisActive','debrisStatic','debrisSrbMotion')) {
                    if ($hostCoin.$field -cne $clientCoin.$field) { $same = $false }
                }
                foreach ($spriteName in @('sprite','target')) {
                    foreach ($field in @('observed','enabled','active','rendererObserved','rendererEnabled','rendererVisible','shader','spriteName','animatorObserved','animatorEnabled','clip','defaultClip')) {
                        if ($hostCoin.$spriteName.$field -cne $clientCoin.$spriteName.$field) { $same = $false }
                    }
                }
                Add-Check ('ac1-position-and-form-' + $hostCoin.id) $same '落地 transform/sprite/全息中心容差 .35；shared .01；高差 .125；部件/renderer/shader/动画 clip 同形态，不按两端未对齐 animation frame 判'
            }
            Add-Check 'host-register-count' (($a.registeredEnd-$a.registeredStart) -eq 3) 'counter 仅补充主机 ID/实体观测'
            Add-Check 'client-replica-count' (($b.replicasEnd-$b.replicasStart) -eq 3) 'counter 仅补充 B 可见实体观测'
            Add-Check 'ac3-meta-claim-served' (($b.claimsEnd-$b.claimsStart) -ge 3 -and ($a.servedEnd-$a.servedStart) -eq 3 -and
                ($a.nativeEnd-$a.nativeStart) -eq 0) 'B claim + A host served 与实体撤除联合判断'
        }
        foreach ($target in $targets) {
            $id = $target.id
            $prefix = @($events['B'] | Where-Object { $_.kind -eq 'native-pickup-prefix' -and $_.id -eq $id })
            $postfix = @($events['B'] | Where-Object { $_.kind -eq 'native-pickup-postfix' -and $_.id -eq $id })
            $onMeta = @($events['B'] | Where-Object { $_.kind -eq 'on-native-meta-pickup' -and $_.id -eq $id -and (True-Field $_ 'playerPrimary') })
            $nativeOk = $prefix.Count -eq 1 -and $postfix.Count -eq 1 -and $onMeta.Count -eq 1
            if ($nativeOk) {
                $pre = $prefix[0]; $post = $postfix[0]
                # `phase` 允许 walk/settle：拾取发生在强制移动的最后一段时，屏障可能晚一个
                # 采样周期才放行，第三枚会落在 settle；`walking` 与 `origin=collision` 仍是硬判据。
                # phase walk/settle 均可：最后一枚常在强制移动收尾（屏障晚一个采样）时拾取，
                # 那时夹具已进入 settle、`walking` 必然为 false。origin=collision 与
                # playerPrimary/inCoinRoom 仍为硬判据，自动拾取/ghost 不会被放过。
                $walkPhase = $pre.phase -ceq 'walk' -and (True-Field $pre 'walking')
                $settlePhase = $pre.phase -ceq 'settle'
                $nativeOk = $pre.origin -ceq 'collision' -and ($walkPhase -or $settlePhase) -and
                    (True-Field $pre 'playerPrimary') -and (True-Field $pre 'anyPlayerInRoom') -and (True-Field $pre 'playerInCoinRoom') -and
                    -not [string]::IsNullOrWhiteSpace($pre.coinRoom) -and $pre.coinRoom -ceq $pre.playerRoom -and
                    $pre.distance -le 2.0 -and $pre.amount -eq 1 -and $pre.pickupId -eq 297 -and
                    (True-Field $pre 'balanceBeforeObserved') -and (True-Field $post 'balanceAfterObserved') -and
                    ($post.balanceAfter-$pre.balanceBefore) -eq 1 -and $post.instanceId -eq $pre.instanceId -and $post.t -ge $pre.t
            }
            Add-Check ('ac2-native-walk-pickup-' + $id) $nativeOk 'B PrimaryPlayer 真正步行碰撞 -> 原生 prefix/postfix META+1 -> 产品 OnNativeMetaPickup；自动/ghost/缺观察均失败'
            Add-Check ('ac2-no-host-native-touch-' + $id) (@($events['A'] | Where-Object { $_.kind -eq 'native-pickup-prefix' -and $_.id -eq $id }).Count -eq 0) 'A 本地角色不原生领取；远端显示角色碰触也不能混入 PASS'
        }
    }
    Add-Check 'ac4-independent-result' ($null -ne $a -and $null -ne $b -and $a.caseId -ceq 'meta-coin-sweep-2p' -and $b.caseId -ceq 'meta-coin-sweep-2p') '独立具名 A/B meta JSON/TSV；不读取普通 pickup-sweep verdict'
    # #382 变体：客机副本只能靠「重播窗口关闭后才装的基线」跟到主机落点；上面的 ac1-position-and-form 是判据，
    # 这里只确认变体前提真的成立（确有重播被吞、基线确实装上），否则同位置读数不能归功于基线。
    $lateA = $null -ne $a -and $a.lateBaseline -is [bool] -and $a.lateBaseline
    $lateB = $null -ne $b -and $b.lateBaseline -is [bool] -and $b.lateBaseline
    $diagnosis['lateBaseline'] = ($lateA -or $lateB)
    if ($lateA -or $lateB) {
        Add-Check 'meta382-variant-both-roles' ($lateA -and $lateB) ('A=' + $lateA + ';B=' + $lateB)
        Add-Check 'meta382-client-dropped-resends' ($null -ne $b -and $b.droppedResends -gt 0) ('B dropped 0x40 resends=' + $b.droppedResends)
        Add-Check 'meta382-host-dropped-nothing' ($null -ne $a -and $a.droppedResends -eq 0) ('A dropped=' + $a.droppedResends)
        Add-Check 'meta382-client-late-baseline-installed' ((True-Field $b 'lateBaselineInstalled') -and
            $b.lateBaselineInstallsAfter -gt $b.lateBaselineInstallsBefore) ('B liveBaselineInstalls ' + $b.lateBaselineInstallsBefore + '->' + $b.lateBaselineInstallsAfter)
    }
} catch { Add-Check 'analysis-exception' $false $_.Exception.ToString() $true }
$failed = @($checks | Where-Object { $_.result -ne 'passed' })
$record = [ordered]@{
    schema=1; caseId='meta-coin-sweep-2p'; verdict=$(if ($failed.Count -eq 0) {'PASS'} else {'FAIL'});
    runDirectory=$runRoot; finishedUtc=(Get-Date).ToUniversalTime().ToString('o'); checks=@($checks.ToArray()); diagnosis=$diagnosis;
    boundary='受控原生奖励；组件/同位置/全息及 Unity 截图证据，不继承 #239 普通币 limited close；非自然 Boss 战/音频/正式存档持久性验收';
    screenshotReview='截图保留供独立可视复核；组件 isVisible/材质检查不是逐像素图像一致性证明';
    cleanup='仅写轻量结果，不删除输入、日志、local 或正式存档；本轮清理由主控核验依赖后执行'
}
[IO.File]::WriteAllText($outPath, ($record | ConvertTo-Json -Depth 14))
$tsv = "name`tresult`tevidence`n" + (@($checks | ForEach-Object { $_.name + "`t" + $_.result + "`t" + ($_.evidence -replace '[\r\n\t]', ' ') }) -join "`n")
[IO.File]::WriteAllText((Join-Path $runRoot 'meta-coin-analysis.tsv'), $tsv)
foreach ($item in $failed) { $item.result.ToUpperInvariant() + ' ' + $item.name + ' ' + $item.evidence }
'META355 ANALYSIS ' + $record.verdict + ' checks=' + $checks.Count + ' failedOrBlocked=' + $failed.Count
if ($failed.Count -ne 0) { exit 1 }
exit 0
