#requires -Version 7.0
# #312 前置：对已经结束的 A/B 原生窗口做只读回执复核。
# 不启动游戏、不加载插件、不改产品；只读 A/B 的 projectile-instance.json、realplay.log 与
# BepInEx 的 player.log。用途：把“游戏内已经发生”的受击证据和 heavy 记录器回执分开核验，
# 避免 wrapper 因日志文件位置写错而把成功窗口误判为失败。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Window,
    [string]$Out
)
$ErrorActionPreference='Stop'
$windowPath=[IO.Path]::GetFullPath($Window)
if(-not(Test-Path -LiteralPath $windowPath -PathType Container)){throw 'Window directory is missing.'}
$ap=Join-Path $windowPath 'A\projectile-instance.json'
$bp=Join-Path $windowPath 'B\projectile-instance.json'
$arp=Join-Path $windowPath 'A\player.log'
$brp=Join-Path $windowPath 'B\player.log'
foreach($p in @($ap,$bp,$arp,$brp)){if(-not(Test-Path -LiteralPath $p -PathType Leaf)){throw "Missing evidence: $p"}}
$a=Get-Content -LiteralPath $ap -Raw|ConvertFrom-Json
$b=Get-Content -LiteralPath $bp -Raw|ConvertFrom-Json
function Need([bool]$ok,[string]$why){if(-not $ok){throw $why}}
Need ($a.issue -eq 312 -and $b.issue -eq 312) 'Issue binding is not 312.'
Need ($a.instanceId -ceq 'replica-hit-regression' -and $b.instanceId -ceq 'replica-hit-regression') 'Instance id mismatch.'
Need ($a.role -ceq 'A' -and $b.role -ceq 'B') 'Roles are not A/B.'
foreach($peer in @($a,$b)){
    Need ($peer.validated -eq $true -and $peer.passed -eq $true) 'A peer did not validate/pass.'
    Need (@($peer.checks).Count -gt 0 -and @($peer.checks|Where-Object passed -ne $true).Count -eq 0) 'A peer check failed.'
    Need ($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance) 'Arena identity not proven.'
    Need ($peer.diagnosticsInstalled -eq $true) 'HandleDamage instrumentation missing.'
    Need ($peer.fixtureHealthRestored -and [int]$peer.fixtureHealthPlayers -ge 1 -and
        [double]$peer.fixtureHealthMaximum -eq 1000 -and $peer.fixtureHealthOneshot) 'Fixture health not one-shot/restored.'
    Need ($peer.collisionAndDamageUnmodified -and $peer.nativeEffectsUnmodified) 'Collision/damage was modified.'
}
Need ([int]$a.created -ge 1 -and @($a.hostWorldIds).Count -ge 1) 'Host did not create/register a projectile.'
Need (@($b.remoteWorldIds).Count -ge 1) 'Client received no remote projectile id.'
Need ([int]$b.remoteHitEvents -ge 1 -and $b.damageObserved -eq $true) 'Client saw no replica hit/damage.'
Need ([double]$b.healthAfter -lt [double]$b.healthBefore) 'Client health did not decrease.'
$recorderA=Get-Content -LiteralPath $arp -Raw
$recorderB=Get-Content -LiteralPath $brp -Raw
Need ($recorderA -match '(?m)^.*ALLOC-RECORDER role=host mode=heavy .*heavy=enabled.*gapRing=1.*$') 'Host recorder receipt missing.'
Need ($recorderB -match '(?m)^.*ALLOC-RECORDER role=client mode=heavy .*heavy=enabled.*gapRing=1.*$') 'Client recorder receipt missing.'
$rows=@()
foreach($line in (($recorderA + [Environment]::NewLine + $recorderB) -split '\r?\n')){
    if($line -match 'projectileMs=([0-9.]+)'){
        $role=if($line -match 'role=host'){'host'}elseif($line -match 'role=client'){'client'}else{'unknown'}
        $rows += [pscustomobject]@{role=$role;projectileMs=[double]$Matches[1];
            projectileCalls=$(if($line -match 'projectileCalls=([0-9]+)'){[int]$Matches[1]}else{$null});
            kind=$(if($line -match '\[ALLOC-SPIKE-HEAPMAX\]'){'heapmax'}elseif($line -match '\[ALLOC-SPIKE-LOADING\]'){'loading'}elseif($line -match '\[ALLOC-SPIKE\]'){'spike'}else{'other'})}
    }
}
$hostRows=@($rows|Where-Object role -eq 'host')
$clientRows=@($rows|Where-Object role -eq 'client')
$hostMax=if($hostRows.Count){($hostRows|Measure-Object projectileMs -Maximum).Maximum}else{$null}
$clientMax=if($clientRows.Count){($clientRows|Measure-Object projectileMs -Maximum).Maximum}else{$null}
$calls=($rows|Measure-Object projectileCalls -Sum).Sum
$gap=([regex]::Matches($recorderA + [Environment]::NewLine + $recorderB,' GAP ms=')).Count
$verdict=[ordered]@{
    schema=1;issue=312;status='PASS';window=$windowPath
    hostCreated=[int]$a.created;hostWorldIds=@($a.hostWorldIds);clientRemoteWorldIds=@($b.remoteWorldIds)
    remoteHitEvents=[int]$b.remoteHitEvents;damageObserved=[bool]$b.damageObserved
    healthBefore=[double]$b.healthBefore;healthAfter=[double]$b.healthAfter
    event=if(@($b.events).Count){$b.events[0]}else{$null}
    recorder='mode=heavy heavy=enabled gapRing=1'
    projectileRowCount=$rows.Count;hostProjectileRows=$hostRows.Count;clientProjectileRows=$clientRows.Count
    hostProjectileMsMax=$hostMax;clientProjectileMsMax=$clientMax
    projectileCallsTotal=if($null -eq $calls){0}else{[int]$calls}
    gapCount=$gap;rows=$rows
    boundary='Offline read-only verification of an already finished native A/B window. No game process, plugin load, product change, or retry.'
}
if(-not $Out){$Out=Join-Path $windowPath 'window-verdict.json'}
$Out=[IO.Path]::GetFullPath($Out)
$verdict|ConvertTo-Json -Depth 8|Set-Content -LiteralPath $Out -Encoding utf8NoBOM
Write-Output ('REPLICA-HIT-RECEIPT PASS window=' + $windowPath)
Write-Output ('hostProjectileRows=' + $hostRows.Count + ' clientProjectileRows=' + $clientRows.Count +
    ' hostMax=' + $hostMax + ' clientMax=' + $clientMax + ' calls=' + $calls + ' gap=' + $gap)
Write-Output ('health=' + $b.healthBefore + '->' + $b.healthAfter + ' remoteHitEvents=' + $b.remoteHitEvents)
Write-Output ('verdict=' + $Out)
