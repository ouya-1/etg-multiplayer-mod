#requires -Version 7.0
# #312 前置：对已经结束的 A/B 原生窗口做只读回执复核，并给出三态判定。
# 不启动游戏、不加载插件、不改产品；只读 A/B 的 projectile-instance.json、realplay.log 与
# BepInEx 的 player.log。
#
# 两种模式：
#   窗口模式（默认）：-Window <native 目录> -Arm baseline|enabled-false [-Out]
#   -> 写 window-verdict.json，status 为 DAMAGE_OBSERVED / NO_DAMAGE_OBSERVED / UNVERIFIABLE_SWITCH。
#   跨臂模式：-BaselineVerdict <json> -CandidateVerdict <json> [-Out]
#   -> 写三态 verdict：PASS / FAIL(hit-regression, enabled=false) / UNVERIFIABLE(engine-semantics)。
# 判据只认夹具原始回执：近距离桶命中数、damageObserved、真实 HealthHaver 前后值、
# worldId 属于 remoteProjectileIds、以及客机 player.log 里的 REPLICA-AUDIT 开关生效行。
# 远距离三发只作 coverage 行，不进入任何判据。
[CmdletBinding()]
param(
    [string]$Window,
    [ValidateSet('baseline','enabled-false')][string]$Arm,
    [string]$BaselineVerdict,
    [string]$CandidateVerdict,
    [string]$Out
)
$ErrorActionPreference='Stop'

function Need([bool]$ok,[string]$why){if(-not $ok){throw $why}}
function RatioText($value){ if($null -eq $value){ return '-' } return [string]$value }

if($BaselineVerdict -or $CandidateVerdict){
    Need ([bool]$BaselineVerdict -and [bool]$CandidateVerdict) 'Both baseline and candidate verdicts are required.'
    $basePath=[IO.Path]::GetFullPath($BaselineVerdict)
    $candPath=[IO.Path]::GetFullPath($CandidateVerdict)
    foreach($p in @($basePath,$candPath)){Need (Test-Path -LiteralPath $p -PathType Leaf) ("Missing verdict: " + $p)}
    $base=Get-Content -LiteralPath $basePath -Raw|ConvertFrom-Json
    $cand=Get-Content -LiteralPath $candPath -Raw|ConvertFrom-Json
    Need ($base.arm -ceq 'baseline') 'The baseline verdict is not the baseline arm.'
    Need ($cand.arm -ceq 'enabled-false') 'The candidate verdict is not the enabled-false arm.'
    $baselineEstablished=($base.status -ceq 'DAMAGE_OBSERVED')
    $candidateSwitch=($cand.status -cne 'UNVERIFIABLE_SWITCH')
    $nearBase=[int]$base.nearHitEvents
    $nearCand=[int]$cand.nearHitEvents
    $diff=$null
    if(-not $baselineEstablished){
        $verdict='UNVERIFIABLE';$reason='baseline-not-established'
    } elseif(-not $candidateSwitch){
        $verdict='UNVERIFIABLE';$reason='engine-semantics'
    } elseif($nearCand -eq 0){
        $verdict='FAIL';$reason='hit-regression, enabled=false'
    } elseif((-not [bool]$cand.damageObserved) -or ([double]$cand.healthAfter -ge [double]$cand.healthBefore)){
        $verdict='FAIL';$reason='hit-regression, enabled=false';$diff='damage-path'
    } elseif($nearCand -lt $nearBase){
        $verdict='FAIL';$reason='hit-regression, enabled=false'
    } else {
        $verdict='PASS';$reason='near-bucket hits, damage and health drop reproduced'
    }
    $result=[ordered]@{
        schema=1;issue=312;parentIssue=23;case='replica-hit-regression'
        verdict=$verdict;reason=$reason;diff=$diff
        baseline=@{path=$basePath;status=$base.status;nearHitEvents=$nearBase;farHitEvents=[int]$base.farHitEvents;
            damageObserved=[bool]$base.damageObserved;healthBefore=[double]$base.healthBefore;healthAfter=[double]$base.healthAfter;
            switchObserved=[bool]$base.switchObserved}
        candidate=@{path=$candPath;status=$cand.status;nearHitEvents=$nearCand;farHitEvents=[int]$cand.farHitEvents;
            damageObserved=[bool]$cand.damageObserved;healthBefore=[double]$cand.healthBefore;healthAfter=[double]$cand.healthAfter;
            switchObserved=[bool]$cand.switchObserved;switchEvidence=$cand.switchEvidence;
            hitProjectileDisabledEvents=[int]$cand.hitProjectileDisabledEvents}
        rule='PASS: baseline near>=1 and damage/health drop; candidate near>=baseline near, damageObserved, health drop, hit worldIds in remoteProjectileIds. FAIL(hit-regression, enabled=false): candidate near==0, or damageObserved=false, or health did not drop, or candidate near<baseline near. UNVERIFIABLE(engine-semantics): switch not effective or fixture did not observe what it claims.'
        boundary='Offline read-only cross-arm verdict over two already finished native A/B windows. No game process, plugin load, product change, or retry.'
    }
    if(-not $Out){$Out=Join-Path (Split-Path $candPath -Parent) 'replica-hit-verdict.json'}
    $Out=[IO.Path]::GetFullPath($Out)
    $result|ConvertTo-Json -Depth 8|Set-Content -LiteralPath $Out -Encoding utf8NoBOM
    Write-Output ('REPLICA-HIT-CROSS-ARM ' + $verdict + ' reason=' + $reason + ' baselineNear=' + $nearBase +
        ' candidateNear=' + $nearCand + ' diff=' + (RatioText $diff))
    Write-Output ('verdict=' + $Out)
    exit 0
}

Need ([bool]$Window) 'Window mode needs -Window.'
Need ($Arm -in @('baseline','enabled-false')) 'Window mode needs -Arm baseline|enabled-false.'
$windowPath=[IO.Path]::GetFullPath($Window)
Need (Test-Path -LiteralPath $windowPath -PathType Container) 'Window directory is missing.'
$ap=Join-Path $windowPath 'A\projectile-instance.json'
$bp=Join-Path $windowPath 'B\projectile-instance.json'
$arp=Join-Path $windowPath 'A\player.log'
$brp=Join-Path $windowPath 'B\player.log'
foreach($p in @($ap,$bp,$arp,$brp)){Need (Test-Path -LiteralPath $p -PathType Leaf) ("Missing evidence: " + $p)}
$a=Get-Content -LiteralPath $ap -Raw|ConvertFrom-Json
$b=Get-Content -LiteralPath $bp -Raw|ConvertFrom-Json
Need ($a.issue -eq 312 -and $b.issue -eq 312) 'Issue binding is not 312.'
Need ($a.instanceId -ceq 'replica-hit-regression' -and $b.instanceId -ceq 'replica-hit-regression') 'Instance id mismatch.'
Need ($a.role -ceq 'A' -and $b.role -ceq 'B') 'Roles are not A/B.'
foreach($peer in @($a,$b)){
    Need ($peer.validated -eq $true) 'A peer did not validate.'
    Need (@($peer.checks).Count -gt 0) 'A peer has no observation checks.'
    Need ($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance) 'Arena identity not proven.'
    Need ($peer.diagnosticsInstalled -eq $true) 'HandleDamage instrumentation missing.'
    Need ($peer.fixtureHealthRestored -and [int]$peer.fixtureHealthPlayers -ge 1 -and
        [double]$peer.fixtureHealthMaximum -eq 1000 -and $peer.fixtureHealthOneshot) 'Fixture health not one-shot/restored.'
    Need ($peer.collisionAndDamageUnmodified -and $peer.nativeEffectsUnmodified) 'Collision/damage was modified.'
}
Need ([int]$a.created -ge 1 -and @($a.hostWorldIds).Count -ge 1) 'Host did not create/register a projectile.'
Need ([int]$a.nearCreated -ge 6 -and [int]$a.farCreated -eq 3) 'Host did not fire six near and three far coverage projectiles.'
Need (@($b.remoteWorldIds).Count -ge 1) 'Client received no remote projectile id.'
$recorderA=Get-Content -LiteralPath $arp -Raw
$recorderB=Get-Content -LiteralPath $brp -Raw
Need ($recorderA -match '(?m)^.*ALLOC-RECORDER role=host mode=heavy .*heavy=enabled.*gapRing=1.*$') 'Host recorder receipt missing.'
Need ($recorderB -match '(?m)^.*ALLOC-RECORDER role=client mode=heavy .*heavy=enabled.*gapRing=1.*$') 'Client recorder receipt missing.'
$clientSwitchLine=([regex]::Match($recorderB,'(?m)^.*REPLICA-AUDIT noProjectile=1 noAnimator=0 noRender=0 noRigidbody=0 applied to a client replica.*$')).Value
$clientAnyAudit=([regex]::Match($recorderB,'(?m)^.*REPLICA-AUDIT .*$')).Value
$hostAnyAudit=([regex]::Match($recorderA,'(?m)^.*REPLICA-AUDIT .*$')).Value
$clientSwitchOn=($clientSwitchLine -ne '')
$clientEnv=[bool]$b.replicaNoProjectileRequested
$hostEnv=[bool]$a.replicaNoProjectileRequested
$switchOk=if($Arm -eq 'enabled-false'){
    $clientSwitchOn -and $clientEnv -and (-not $hostEnv) -and ($hostAnyAudit -eq '')
} else {
    (-not $clientSwitchOn) -and (-not $clientEnv) -and (-not $hostEnv) -and ($hostAnyAudit -eq '') -and ($clientAnyAudit -eq '')
}
$nearHits=[int]$b.nearHitEvents
$farHits=[int]$b.farHitEvents
$remoteIds=@($b.remoteWorldIds)
$hitIds=@($b.hitWorldIds)
$hitIdsInRemote=$true
foreach($id in $hitIds){ if($remoteIds -notcontains $id){ $hitIdsInRemote=$false } }
$healthBefore=[double]$b.healthBefore
$healthAfter=[double]$b.healthAfter
$damageObserved=[bool]$b.damageObserved
$healthDropped=$healthAfter -lt $healthBefore
$disabledHits=[int]$b.hitProjectileDisabledEvents
$specEnabledHits=[int]$b.hitSpecRigidbodyEnabledEvents
$status='DAMAGE_OBSERVED'
$reason='near-bucket hits with damage and a health drop'
if(-not $switchOk){
    $status='UNVERIFIABLE_SWITCH';$reason='the candidate switch is not proven from the client player.log'
} elseif($Arm -eq 'enabled-false' -and $nearHits -gt 0 -and $disabledHits -eq 0){
    $status='UNVERIFIABLE_SWITCH';$reason='hits exist but no hit row shows projectile.enabled=false'
} elseif(-not $hitIdsInRemote){
    $status='UNVERIFIABLE_SWITCH';$reason='a hit worldId is not in remoteProjectileIds'
} elseif($nearHits -lt 1 -or -not $damageObserved -or -not $healthDropped){
    $status='NO_DAMAGE_OBSERVED';$reason='near-bucket hit/damage/health criterion is not met'
}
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
$switchEvidence=[ordered]@{
    arm=$Arm;clientAuditLine=$clientSwitchLine;clientAnyAudit=$clientAnyAudit;hostAnyAudit=$hostAnyAudit
    clientEnvRequested=$clientEnv;hostEnvRequested=$hostEnv
    hitProjectileDisabledEvents=$disabledHits;hitSpecRigidbodyEnabledEvents=$specEnabledHits
    hitInactiveEvents=[int]$b.hitInactiveEvents;hitIdsInRemote=$hitIdsInRemote
}
$verdict=[ordered]@{
    schema=1;issue=312;case='replica-hit-regression';arm=$Arm;status=$status;reason=$reason
    window=$windowPath
    hostCreated=[int]$a.created;hostNearCreated=[int]$a.nearCreated;hostFarCreated=[int]$a.farCreated
    hostWorldIds=@($a.hostWorldIds);clientRemoteWorldIds=$remoteIds
    nearHitEvents=$nearHits;farHitEvents=$farHits;unknownBucketHitEvents=[int]$b.unknownBucketHitEvents
    hitWorldIds=$hitIds;hitIdsInRemote=$hitIdsInRemote
    remoteHitEvents=[int]$b.remoteHitEvents;allHitEvents=[int]$b.allHitEvents
    damageObserved=$damageObserved;healthBefore=$healthBefore;healthAfter=$healthAfter;healthMinimum=[double]$b.healthMinimum
    switchObserved=$switchOk;switchEvidence=$switchEvidence
    hitProjectileDisabledEvents=$disabledHits;hitSpecRigidbodyEnabledEvents=$specEnabledHits
    events=@($b.events)
    recorder='mode=heavy heavy=enabled gapRing=1'
    projectileRowCount=$rows.Count;hostProjectileRows=$hostRows.Count;clientProjectileRows=$clientRows.Count
    hostProjectileMsMax=$hostMax;clientProjectileMsMax=$clientMax
    projectileCallsTotal=if($null -eq $calls){0}else{[int]$calls}
    gapCount=$gap;rows=$rows
    peerStatus=@{A=$a.status;B=$b.status}
    boundary='Offline read-only verification of an already finished native A/B window. No game process, plugin load, product change, or retry. The far bucket is coverage only.'
}
if(-not $Out){$Out=Join-Path $windowPath 'window-verdict.json'}
$Out=[IO.Path]::GetFullPath($Out)
$verdict|ConvertTo-Json -Depth 8|Set-Content -LiteralPath $Out -Encoding utf8NoBOM
Write-Output ('REPLICA-HIT-RECEIPT ' + $status + ' arm=' + $Arm + ' window=' + $windowPath)
Write-Output ('nearHits=' + $nearHits + ' farHits=' + $farHits + ' remoteEvents=' + $b.remoteHitEvents +
    ' damage=' + $damageObserved + ' health=' + $healthBefore + '->' + $healthAfter)
Write-Output ('switchObserved=' + $switchOk + ' clientAudit=' + $(if($clientSwitchOn){'noProjectile=1'}else{'-'}) +
    ' hitDisabled=' + $disabledHits + ' hitSpecEnabled=' + $specEnabledHits)
Write-Output ('hostCreated=' + $a.created + ' nearCreated=' + $a.nearCreated + ' farCreated=' + $a.farCreated +
    ' remoteIds=' + $remoteIds.Count)
Write-Output ('recorderRows=' + $rows.Count + ' calls=' + $calls + ' gap=' + $gap)
Write-Output ('verdict=' + $Out)
exit 0
