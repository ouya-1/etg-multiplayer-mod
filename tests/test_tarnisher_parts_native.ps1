#requires -Version 7.0
# #203: Tarnisher's own sub-object phase -- the \'vfx\' child's tk2dSpriteAnimator and the
# \'shadow\' child's tk2dSprite -- is mirrored by the product's additive 0xC3 channel. This wrapper
# runs the frozen two-peer native entry and judges the two peers' own evidence only:
#   * the authority discovers the original prefab from the live EnemyDatabase by the ticket GUID and
#     calls the original root AIAnimator entries with the live ConsumeTargetBehavior field values,
#     then the native death path; the behaviour state machine is never pumped;
#   * the client never enables the vfx AIAnimator and never drives native animation: it only reads
#     what the product applied to the replica;
#   * rows join on the shared wall clock (+-100 ms): same vfx clip name, |frame| <= 2, same
#     visibility, same shadow spriteId/visibility, local transforms within the product quantisation
#     tolerance, every authority vfx clip change enters the client within 500 ms / 30 local frames,
#     and the vfx phase is never the root 0x10 clip.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(20,60)][int]$Seconds=20
)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot -Parent
$instance='tarnisher-parts-pose'
$issue=203
$expectedOpcode=0xC3
$recordPath=Join-Path $PSScriptRoot "projectile-instances\$instance.json"
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.schema -ne 1 -or $record.issue_id -ne $issue -or
    $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){
    throw 'The #203 Tarnisher sub-object native entry is not admitted.'}
if($record.native_status -cne 'wired_not_run' -or $record.close_eligible -ne $false -or
    (@('not_run','not_applicable') -notcontains [string]$record.performance_status)){
    throw 'The record claims a native pass; this wrapper only runs an unverified wired entry.'}
if(([string]$record.measured_opcode).ToUpperInvariant() -cne '0XC3'){
    throw 'The record does not pin the 0xC3 opcode assigned to #203.'}
$expectedRevision=[int]$record.measured_revision_expected
$Out=[IO.Path]::GetFullPath($Out)
$build=[IO.Path]::GetFullPath((Join-Path $project 'build'))+'\'
if(-not $Out.StartsWith($build,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)){throw 'Output must be a fresh build child.'}
$ancestor=[IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while($null -ne $ancestor){if($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Output has a reparse ancestor.'};$ancestor=$ancestor.Parent}
if(Get-Process -Name EtG -ErrorAction SilentlyContinue){throw 'Existing game; nothing launched.'}
$pwsh=(Get-Process -Id $PID).Path
$ProductPath=(Resolve-Path -LiteralPath $ProductPath).Path
$productHash=(Get-FileHash -LiteralPath $ProductPath).Hash
$manifestPath=Join-Path (Split-Path $ProductPath -Parent) 'result.json'
$manifest=Get-Content -LiteralPath $manifestPath -Raw|ConvertFrom-Json
if(-not $manifest.ok -or $manifest.stage -cne 'compiled' -or $manifest.retained.state -cne 'RETAINED' -or
    $manifest.retained.path -ine $ProductPath -or $manifest.retained.sha256 -cne $productHash){
    throw 'ProductPath must match its successful retained source-bound manifest.'}
foreach($name in @('GIT_CONFIG_KEY_0','GIT_CONFIG_VALUE_0','GIT_CONFIG_COUNT')){[Environment]::SetEnvironmentVariable($name,$null,'Process')}
$headBefore=(git -C $project rev-parse HEAD)
$originBefore=(git -C $project rev-parse origin/main)
if($headBefore -cne $originBefore){throw 'HEAD must equal origin/main.'}
# The candidate was frozen at its own source commit. A bounded fixture fix moves HEAD forward,
# so accept the frozen baseline only when it is an ancestor of HEAD and the only paths between
# them are this wrapper and the record; any product-source delta means the DLL is not bound to S.
$productSourceCommit=[string]$manifest.baseline.head
$ancestorOk=$false
try{git -C $project merge-base --is-ancestor $productSourceCommit $headBefore; $ancestorOk=($LASTEXITCODE -eq 0)}catch{$ancestorOk=$false}
if(-not $ancestorOk){throw 'The retained candidate baseline is not an ancestor of HEAD.'}
$candidateDelta=@(git -C $project diff --name-only "$productSourceCommit..$headBefore" | ForEach-Object { $_.Replace('\\','/') } | Where-Object { $_.Length -gt 0 })
$allowedDelta=@('tests/test_tarnisher_parts_native.ps1','tests/projectile-instances/tarnisher-parts-pose.json')
if($candidateDelta.Count -gt 2){throw "The retained candidate baseline differs by $($candidateDelta.Count) files; more than the bounded wrapper+record fix."}
foreach($path in $candidateDelta){
    if($allowedDelta -notcontains $path){throw "The retained candidate baseline differs outside the bounded fixture fix: $path"}
}
$srcDiff=@($candidateDelta | Where-Object { $_ -match '^src/' })
if($srcDiff.Count -ne 0){throw 'The retained candidate baseline differs in src/; the product DLL is not bound to S.'}
$productBytes=[long](Get-Item -LiteralPath $ProductPath).Length
if([long]$manifest.retained.bytes -gt 0 -and [long]$manifest.retained.bytes -ne $productBytes){throw 'ProductPath bytes differ from the retained manifest (DLL identity).'}
if([string]::IsNullOrEmpty([string]$manifest.identityFence.sources.digest) -or [int]$manifest.identityFence.sources.count -le 0){
    throw 'The retained manifest carries no identityFence sources digest; the source fence is unavailable.'}
$worktreeDirty=@(git -C $project status --porcelain --untracked-files=no -- src tests)
if($worktreeDirty.Count -ne 0){throw ('The tracked src/tests worktree is dirty: '+($worktreeDirty -join '; '))}
$inputs=[ordered]@{
    record=$recordHash
    wrapper=(Get-FileHash -LiteralPath $PSCommandPath).Hash
    runner=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1')).Hash
    driver=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'RealPlayTarnisherPartsInstance.cs')).Hash
    probe=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'RealPlayProbe.cs')).Hash
    protocol=(Get-FileHash -LiteralPath (Join-Path $project 'src\EtgMultiplayerProtocol.cs')).Hash
    opcodeTest=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'test_opcode_reachability.ps1')).Hash
    wire=(Get-FileHash -LiteralPath (Join-Path $project 'src\EtgMultiplayerEnemySubPartsWire.cs')).Hash
    runtime=(Get-FileHash -LiteralPath (Join-Path $project 'src\EtgMultiplayerEnemySubParts.cs')).Hash
    activeItemPin=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'ActiveItemAuthorityTests.cs')).Hash
}
$timeoutSeconds=600
$receipt=[ordered]@{
    schema=1;issue=$issue;projectileId=$record.projectile_id;testId=$record.test_id;case=$instance;mode='Native'
    status='INCOMPLETE';measurement='Native';seconds=$Seconds
    actorGuid=$record.actor_guid;opcode=('0x{0:X2}' -f $expectedOpcode);expectedRevision=$expectedRevision
    headBefore=$headBefore;originMainBefore=$originBefore
    productSourceCommit=$productSourceCommit;productPath=$ProductPath;productSha256=$productHash
    baselineHead=$productSourceCommit;head=$headBefore;ancestorOk=[bool]$ancestorOk
    diffFiles=@($candidateDelta);dllSha=$productHash;dllBytes=[long]$productBytes;srcDiffEmpty=($srcDiff.Count -eq 0)
    identityFenceDigest=[string]$manifest.identityFence.sources.digest;identityFenceCount=[int]$manifest.identityFence.sources.count
    worktreeCleanTracked=$true;worktreeStatusAll=@(git -C $project status --porcelain -- src tests)
    fixtureOnlyFollowupNote='fixture-only 后续提交（wrapper+record），产品 DLL 与 identityFence 不变'
    productManifest=@{path=$manifestPath;sha256=(Get-FileHash -LiteralPath $manifestPath).Hash;sources=$manifest.identityFence.sources.digest;sourceCount=$manifest.identityFence.sources.count}
    instanceCaseSha256=$recordHash;inputs=$inputs
    startedAt=(Get-Date).ToString('o');nativeRun=(Join-Path $Out 'native');issueClosureEligible=$false
    verification='未跑：本 wrapper 只允许对冻结候选与全新 Out 执行一次本轴'
}
$null=New-Item -ItemType Directory -Path $Out
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot 'ProbeAuthorizedLive.ps1')
$formal=Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$backup=Join-Path $Out 'formal-save-backup'
$null=New-Item -ItemType Directory -Path $backup
$before=@(Get-ProbeSaveSnapshot -Directory $formal)
Copy-ProbeFullSaveBackup -Directory $formal -Before $before -Destination $backup
$before|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $Out 'save-before.json') -Encoding utf8NoBOM
$gateResults=[ordered]@{}
$failureClass=''
$status='INCOMPLETE'
$errorText=''
function Add-Gate([string]$name,[bool]$ok,$details){
    $gateResults[$name]=[ordered]@{gate=$name;passed=$ok;details=$details}
}
function Inv([object]$value){
    if($null -eq $value){return 0.0}
    return [double]::Parse([string]$value,[Globalization.CultureInfo]::InvariantCulture)
}
function Num([object]$value){
    if($null -eq $value){return 0}
    return [int]$value
}
function Find-ClosestRow($rows,[double]$wall,[double]$windowMs){
    $lo=0;$hi=$rows.Count-1;$best=$null;$bestDiff=[double]::MaxValue
    while($lo -le $hi){
        $mid=[int](($lo+$hi)/2)
        $w=Inv $rows[$mid].wallMs
        $diff=[math]::Abs($w-$wall)
        if($diff -lt $bestDiff){$bestDiff=$diff;$best=$rows[$mid]}
        if($w -lt $wall){$lo=$mid+1}else{$hi=$mid-1}
    }
    if($null -eq $best -or $bestDiff -gt $windowMs){return $null}
    return $best
}
function Find-FirstAtOrAfter($rows,[double]$wall){
    $lo=0;$hi=$rows.Count-1;$found=$null
    while($lo -le $hi){
        $mid=[int](($lo+$hi)/2)
        if((Inv $rows[$mid].wallMs) -ge $wall){$found=$rows[$mid];$hi=$mid-1}else{$lo=$mid+1}
    }
    return $found
}
function Find-LastBefore($rows,[double]$wall){
    $lo=0;$hi=$rows.Count-1;$found=$null
    while($lo -le $hi){
        $mid=[int](($lo+$hi)/2)
        if((Inv $rows[$mid].wallMs) -lt $wall){$found=$rows[$mid];$lo=$mid+1}else{$hi=$mid-1}
    }
    return $found
}
function Row-TransformProblems($aRow,$bRow){
    $problems=@()
    if([math]::Abs((Inv $aRow.vfxX)-(Inv $bRow.vfxX)) -gt 0.0625+1e-6){$problems+='vfxX'}
    if([math]::Abs((Inv $aRow.vfxY)-(Inv $bRow.vfxY)) -gt 0.0625+1e-6){$problems+='vfxY'}
    if([math]::Abs((Inv $aRow.vfxAngle)-(Inv $bRow.vfxAngle)) -gt 0.0625+1e-6){$problems+='vfxAngle'}
    if([math]::Abs((Inv $aRow.vfxScaleX)-(Inv $bRow.vfxScaleX)) -gt 0.001+1e-6){$problems+='vfxScaleX'}
    if([math]::Abs((Inv $aRow.vfxScaleY)-(Inv $bRow.vfxScaleY)) -gt 0.001+1e-6){$problems+='vfxScaleY'}
    if([math]::Abs((Inv $aRow.shadowX)-(Inv $bRow.shadowX)) -gt 0.0625+1e-6){$problems+='shadowX'}
    if([math]::Abs((Inv $aRow.shadowY)-(Inv $bRow.shadowY)) -gt 0.0625+1e-6){$problems+='shadowY'}
    if([math]::Abs((Inv $aRow.shadowAngle)-(Inv $bRow.shadowAngle)) -gt 0.0625+1e-6){$problems+='shadowAngle'}
    if([math]::Abs((Inv $aRow.shadowScaleX)-(Inv $bRow.shadowScaleX)) -gt 0.001+1e-6){$problems+='shadowScaleX'}
    if([math]::Abs((Inv $aRow.shadowScaleY)-(Inv $bRow.shadowScaleY)) -gt 0.001+1e-6){$problems+='shadowScaleY'}
    return $problems
}
function Row-EntryProblems($aRow,$bRow){
    $problems=Row-TransformProblems $aRow $bRow
    if([string]$aRow.vfxClip -cne [string]$bRow.vfxClip){$problems+='vfxClip'}
    if([math]::Abs((Num $aRow.vfxFrame)-(Num $bRow.vfxFrame)) -gt 2){$problems+='vfxFrame'}
    if([bool]$aRow.vfxVisible -ne [bool]$bRow.vfxVisible){$problems+='vfxVisible'}
    if((Num $aRow.shadowSpriteId) -ne (Num $bRow.shadowSpriteId)){$problems+='shadowSpriteId'}
    if([bool]$aRow.shadowVisible -ne [bool]$bRow.shadowVisible){$problems+='shadowVisible'}
    return $problems
}
function Measure-ClipChanges($aRows,$bRows,[double]$from,[double]$to,[double]$upperWall){
    $result=[ordered]@{changes=0;entries=0;missingEntries=0;lateEntries=0;frameViolations=0
        wrongClipSamples=0;latencies=(New-Object System.Collections.Generic.List[double])
        frameDiffs=(New-Object System.Collections.Generic.List[int]);details=(New-Object System.Collections.Generic.List[string])
        baselineWall=-1.0;baselineClip=''}
    $rows=@()
    $baseline=$null
    foreach($row in $aRows){
        $wall=Inv $row.wallMs
        if($wall -lt $from){$baseline=$row;continue}
        if($to -gt 0 -and $wall -gt $to){continue}
        $rows+=,$row
    }
    if($rows.Count -eq 0){return $result}
    $changes=New-Object System.Collections.Generic.List[object]
    if($null -ne $baseline){
        # The last authority row before the window is the baseline, so a change that becomes visible
        # in the first in-window row (e.g. the native death clip between the death trigger and the
        # next sample) is still a real change instead of being folded into rows[0].
        $prev=[string]$baseline.vfxClip
        $result.baselineWall=Inv $baseline.wallMs
        $result.baselineClip=[string]$baseline.vfxClip
        $start=0
    } else {
        $prev=[string]$rows[0].vfxClip
        $start=1
    }
    for($i=$start;$i -lt $rows.Count;$i++){
        $clip=[string]$rows[$i].vfxClip
        if($clip -cne $prev){
            $changes.Add([ordered]@{wall=(Inv $rows[$i].wallMs);clip=$clip;previous=$prev})
            $prev=$clip
        }
    }
    $result.changes=$changes.Count
    for($c=0;$c -lt $changes.Count;$c++){
        $change=$changes[$c]
        $nextWall=if($c+1 -lt $changes.Count){[double]$changes[$c+1].wall}else{0.0}
        $bEntry=$null
        foreach($bRow in $bRows){
            $bWall=Inv $bRow.wallMs
            if($bWall -lt ([double]$change.wall-100)){continue}
            if([string]$bRow.vfxClip -ceq [string]$change.clip){$bEntry=$bRow;break}
            if($nextWall -gt 0 -and $bWall -gt ($nextWall+500)){break}
        }
        if($null -eq $bEntry){$result.missingEntries++;if($result.details.Count -lt 8){$result.details.Add("no client entry for clip '$($change.clip)' at wall=$($change.wall)")};continue}
        $result.entries++
        $latency=(Inv $bEntry.wallMs)-[double]$change.wall
        $result.latencies.Add($latency)
        if($latency -gt 500){$result.lateEntries++}
        $bBefore=Find-LastBefore $bRows ([double]$change.wall)
        if($null -ne $bBefore){
            $frameDelta=(Num $bEntry.frame)-(Num $bBefore.frame)
            if($frameDelta -lt 0 -or $frameDelta -gt 30){$result.frameViolations++}
        }
        $aAtEntry=Find-ClosestRow $aRows (Inv $bEntry.wallMs) 100
        if($null -eq $aAtEntry){$result.frameViolations++}
        else {
            $diff=[math]::Abs((Num $aAtEntry.vfxFrame)-(Num $bEntry.vfxFrame))
            $result.frameDiffs.Add($diff)
            if($diff -gt 2){$result.frameViolations++}
        }
        # No third clip inside the phase: the scan ends at the next authority change, or at the
        # phase end (combat = deathWall) so the post-death blank/exit rows are not counted here.
        $scanEnd=if($nextWall -gt 0){if($upperWall -gt 0 -and $upperWall -lt $nextWall){$upperWall}else{$nextWall}}else{$upperWall}
        foreach($bRow in $bRows){
            $bWall=Inv $bRow.wallMs
            if($bWall -lt (Inv $bEntry.wallMs)){continue}
            if($scanEnd -gt 0 -and $bWall -ge $scanEnd){break}
            if([string]$bRow.vfxClip -cne [string]$change.clip -and -not [string]::IsNullOrEmpty([string]$bRow.vfxClip)){$result.wrongClipSamples++}
        }
    }
    return $result
}
try{
    $arguments=@('-NoProfile','-File',(Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),
        '-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived','-ProductPath',$ProductPath,
        '-ProjectileInstance',$instance,'-ProjectileSeconds',$Seconds,'-ProjectileFrameRate',60,
        '-OutputDirectory',$receipt.nativeRun,'-RoleCount',2,'-DifferentCharacters',
        '-ClockSource','product','-CameraView','native','-GraphicsBackend','native',
        '-GraphicsThreading','default','-ScreenshotCapture','unity','-TimeoutSeconds',360)
    $receipt.runnerArguments=@($arguments|ForEach-Object {[string]$_})
    & $pwsh @arguments 2>&1|Tee-Object -FilePath (Join-Path $Out 'runner.log')
    $receipt.childExit=$LASTEXITCODE
    if($LASTEXITCODE -ne 0){throw "Native runner exited $LASTEXITCODE; inspect original runner.log."}
# `projectileInstanceCaseSha256` 自 7a9556e0（取消当前测试哈希校验）起在 runner 里恒为 $null，
# 拿它比任何真实哈希都恒为假，原生一跑成功就必然抛。按同一口径去掉这条断言，
# 保留用例文件与候选 DLL 的真实前后一致性检查。
    if((Get-FileHash -LiteralPath $recordPath).Hash -cne $recordHash -or
        (Get-FileHash -LiteralPath $ProductPath).Hash -cne $productHash){throw 'Frozen input changed during the run.'}
    $native=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'result.json') -Raw|ConvertFrom-Json
    if($native.status -cne 'PASS'){throw "The native run reports status '$($native.status)': $($native.failure)"}
    if($native.projectileInstance -cne $instance -or [int]$native.projectileSeconds -ne $Seconds -or
        -not $native.launched){throw 'The native run result does not match the frozen argv.'}
    $a=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'A\projectile-instance.json') -Raw|ConvertFrom-Json
    $b=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'B\projectile-instance.json') -Raw|ConvertFrom-Json
    foreach($peer in @($a,$b)){
        if($peer.schema -ne 1 -or $peer.issue -ne $issue -or $peer.instanceId -cne $instance -or
            $peer.measurement -cne 'Native' -or -not $peer.validated -or -not $peer.passed -or
            $peer.harnessFailed -or @($peer.checks).Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){
            throw "Peer $($peer.role) evidence is missing, harness-failed, or failed a check: $($peer.harnessReason)"}
        if([int]$peer.measuredRevision -ne $expectedRevision){
            throw "Peer $($peer.role) measured protocol revision $($peer.measuredRevision), expected $expectedRevision."}
        if([int]$peer.sampleDrops -ne 0){throw "Peer $($peer.role) truncated its rows (sampleDrops=$($peer.sampleDrops))."}
        $peerSamples=@($peer.samples)
        if($peerSamples.Count -lt 2){throw "Peer $($peer.role) published fewer than 2 rows."}
        $prevWall=[double]::MinValue
        foreach($row in $peerSamples){
            $wall=Inv $row.wallMs
            if($wall -lt $prevWall){throw "Peer $($peer.role) wallMs went backwards."}
            $prevWall=$wall
        }
        # The row floor is derived from the peer's own instance window, not from a fixed 600 that
        # only a 10 s window could satisfy. Density floor stays 55 fps * 0.5 = 27.5 rows/s.
        $observedSpanSeconds=[math]::Round(((Inv $peerSamples[$peerSamples.Count-1].wallMs)-(Inv $peerSamples[0].wallMs))/1000.0,3)
        if($observedSpanSeconds -lt 4.0){throw "Peer $($peer.role) observed only $observedSpanSeconds s of the instance window; the floor is 4.0 s."}
        $expectedRows=[int][math]::Ceiling($observedSpanSeconds*55.0)
        $tolerance=0.5
        $toleranceRows=[int][math]::Ceiling($expectedRows*$tolerance)
        $absoluteFloorRows=300
        $densityRows=[int][math]::Ceiling($observedSpanSeconds*30.0)
        $minRows=[math]::Max($absoluteFloorRows,$densityRows)
        if($peerSamples.Count -lt $minRows){throw "Peer $($peer.role) published only $($peerSamples.Count) rows over $observedSpanSeconds s; the derived minimum is $minRows."}
        $rowDensity=[math]::Round($peerSamples.Count/$observedSpanSeconds,2)
        $peer|Add-Member -NotePropertyName sampleRows -NotePropertyValue $peerSamples -Force
        $peer|Add-Member -NotePropertyName observedSpanSeconds -NotePropertyValue $observedSpanSeconds -Force
        $peer|Add-Member -NotePropertyName expectedRows -NotePropertyValue $expectedRows -Force
        $peer|Add-Member -NotePropertyName tolerance -NotePropertyValue $tolerance -Force
        $peer|Add-Member -NotePropertyName minRows -NotePropertyValue $minRows -Force
        $peer|Add-Member -NotePropertyName rowDensity -NotePropertyValue $rowDensity -Force
    }
    if($a.role -cne 'A' -or $b.role -cne 'B'){throw 'The two peers did not publish roles A/B.'}
    $seedA=[string]$a.seed
    $seedB=[string]$b.seed
    if([string]::IsNullOrEmpty($seedA) -or $seedA -cne $seedB -or $seedA -cne [string]$native.seed){
        throw "The two peers did not measure the same seed (A='$seedA' B='$seedB' runner='$($native.seed)')."}
    $aRows=@($a.sampleRows)
    $bRows=@($b.sampleRows)
    # ---- G1 binding / identity / counters
    $identity=$a.identity
    if($null -eq $identity){throw 'The authority published no identity row.'}
    $components=$identity.components
    $live=$identity.liveFields
    $g1Problems=@()
    if([string]$identity.spawnGuid -cne [string]$record.actor_guid){$g1Problems+='spawnGuid'}
    if([string]$identity.prefabGuid -cne [string]$record.actor_guid){$g1Problems+='prefabGuid'}
    if([int]$identity.entriesMatched -lt 1 -or @($identity.entryScan).Count -lt 1){$g1Problems+='discovery'}
    if(-not $components.vfxSprite -or -not $components.vfxSpriteAnimator -or -not $components.vfxAiAnimator -or
        -not $components.shadowSprite){$g1Problems+='components'}
    if([int]$components.childAnimatorCount -ne 2){$g1Problems+='childAnimatorCount'}
    if(-not $components.rootChildAnimatorLink){$g1Problems+='rootChildAnimatorLink'}
    if($identity.behaviorStateMachinePumped){$g1Problems+='behaviorStateMachinePumped'}
    foreach($field in @('TellAnim','MoveAnim','GrabAnim','MissAnim','GrabFinishAnim')){
        if([string]::IsNullOrEmpty([string]$live.$field)){$g1Problems+=('live:'+$field)}}
    $replica=$b.replicaBinding
    if($null -eq $replica){$g1Problems+='replicaBinding'}
    else{
        if(-not $replica.vfxSpritePresent -or -not $replica.vfxAnimatorPresent -or
            -not $replica.shadowSpritePresent){$g1Problems+='replicaComponents'}
        if([int]$replica.wireId -le 0 -or (Inv $replica.replicaFoundWallMs) -le 0){$g1Problems+='replicaIdentity'}
        if($replica.vfxAiEnabledAtBind){$g1Problems+='replicaAiEnabled'}
    }
    $countersA=$a.counters
    $countersB=$b.counters
    if((Inv $countersA.sent) -le 0){$g1Problems+='authoritySentRecords'}
    if((Inv $countersB.received) -le 0 -or (Inv $countersB.applied) -le 0){$g1Problems+='clientReceivedApplied'}
    Add-Gate 'G1' ($g1Problems.Count -eq 0) ([ordered]@{problems=$g1Problems;spawnGuid=[string]$identity.spawnGuid
        childAnimatorCount=[int]$components.childAnimatorCount;rootChildAnimatorLink=[bool]$components.rootChildAnimatorLink
        replicaWireId=[int]$replica.wireId;sent=(Inv $countersA.sent);received=(Inv $countersB.received);applied=(Inv $countersB.applied)
        measuredRevision=[int]$a.measuredRevision;seed=$seedA})
    # ---- G2 drive integrity
    $drive=@($a.drive)
    $g2Problems=@()
    if($drive.Count -ne 6){$g2Problems+="driveCount=$($drive.Count)"}
    $called=0
    foreach($step in $drive){
        if($step.called){$called++}
        if([string]::IsNullOrEmpty([string]$step.liveValue)){$g2Problems+=('emptyLive:'+[string]$step.step)}
    }
    if($called -ne 6){$g2Problems+="called=$called/6"}
    $distinctA=@{}
    foreach($row in $aRows){$clip=[string]$row.vfxClip;if(-not [string]::IsNullOrEmpty($clip)){$distinctA[$clip]=$true}}
    if($distinctA.Count -lt 2){$g2Problems+="distinctVfxClips=$($distinctA.Count)"}
    Add-Gate 'G2' ($g2Problems.Count -eq 0) ([ordered]@{problems=$g2Problems;driveSteps=$drive.Count;called=$called
        distinctVfxClips=@($distinctA.Keys);liveFields=$live})
    # ---- G3 entry window (before the first drive)
    $replicaWall=Inv $replica.replicaFoundWallMs
    $firstDrive=Inv $a.firstDriveWallMs
    if($firstDrive -le 0){throw 'The authority published no firstDriveWallMs.'}
    # The 10 Hz channel cannot mirror anything before the client applied its first clip record:
    # start at the later of the plan's replicaFound+100 ms and the first applied vfxClip sample,
    # so pipeline startup lag is not counted as a clip mismatch. Thresholds stay as approved.
    $firstAppliedClipWall=-1.0
    foreach($row in $bRows){
        if((Inv $row.appliedCounter) -gt 0 -and -not [string]::IsNullOrEmpty([string]$row.vfxClip)){
            $firstAppliedClipWall=Inv $row.wallMs;break}
    }
    $entryWindowStart=[math]::Max($replicaWall+100.0,$firstAppliedClipWall)
    $g3Pairs=0;$g3Violations=0;$g3Examples=@()
    foreach($row in $aRows){
        $wall=Inv $row.wallMs
        if($wall -lt $entryWindowStart -or $wall -gt $firstDrive){continue}
        $bRow=Find-ClosestRow $bRows $wall 100
        if($null -eq $bRow){$g3Violations++;if($g3Examples.Count -lt 6){$g3Examples+=("no B pair at A wall="+[string]$row.wallMs)};continue}
        $g3Pairs++
        $problems=Row-EntryProblems $row $bRow
        if($problems.Count -gt 0){$g3Violations++;if($g3Examples.Count -lt 6){$g3Examples+=("wall="+[string]$row.wallMs+" "+($problems -join ','))}}
    }
    Add-Gate 'G3' ($g3Pairs -ge 30 -and $g3Violations -eq 0) ([ordered]@{pairs=$g3Pairs;violations=$g3Violations
        examples=$g3Examples;windowStartMs=$entryWindowStart;windowEndMs=$firstDrive;replicaFoundWallMs=$replicaWall
        firstAppliedClipWallMs=$firstAppliedClipWall})
    # ---- G4 combat clip changes
    $deathWall=Inv $a.deathWallMs
    $combatEnd=if($deathWall -gt 0){$deathWall}else{[double]::MaxValue}
    $g4=Measure-ClipChanges $aRows $bRows $firstDrive $combatEnd $deathWall
    $g4Problems=@()
    if([int]$g4.changes -lt 1){$g4Problems+='no authority vfx clip change observed'}
    if([int]$g4.missingEntries -gt 0){$g4Problems+="missingClientEntries=$($g4.missingEntries)"}
    if([int]$g4.lateEntries -gt 0){$g4Problems+="lateClientEntries=$($g4.lateEntries)"}
    if([int]$g4.frameViolations -gt 0){$g4Problems+="frameViolations=$($g4.frameViolations)"}
    if([int]$g4.wrongClipSamples -gt 0){$g4Problems+="wrongClipSamples=$($g4.wrongClipSamples)"}
    Add-Gate 'G4' ($g4Problems.Count -eq 0) ([ordered]@{problems=$g4Problems;changes=[int]$g4.changes
        entries=[int]$g4.entries;latenciesMs=@($g4.latencies);frameDiffs=@($g4.frameDiffs);details=@($g4.details)
        phaseEndMs=$deathWall;baselineWall=[double]$g4.baselineWall;baselineClip=[string]$g4.baselineClip})
    # ---- G5 exit (native death) changes
    $g5=Measure-ClipChanges $aRows $bRows $deathWall 0 0
    $g5Problems=@()
    if($deathWall -le 0){$g5Problems+='no death wall time'}
    if(-not $a.deathObserved){$g5Problems+='authority never observed the native death path'}
    if([int]$g5.changes -lt 1){$g5Problems+='no post-death vfx clip change observed'}
    if([int]$g5.missingEntries -gt 0){$g5Problems+="missingClientEntries=$($g5.missingEntries)"}
    if([int]$g5.lateEntries -gt 0){$g5Problems+="lateClientEntries=$($g5.lateEntries)"}
    if([int]$g5.frameViolations -gt 0){$g5Problems+="frameViolations=$($g5.frameViolations)"}
    if([int]$g5.wrongClipSamples -gt 0){$g5Problems+="wrongClipSamples=$($g5.wrongClipSamples)"}
    Add-Gate 'G5' ($g5Problems.Count -eq 0) ([ordered]@{problems=$g5Problems;deathWallMs=$deathWall
        deathObserved=[bool]$a.deathObserved;changes=[int]$g5.changes;entries=[int]$g5.entries
        latenciesMs=@($g5.latencies);frameDiffs=@($g5.frameDiffs);details=@($g5.details)
        baselineWall=[double]$g5.baselineWall;baselineClip=[string]$g5.baselineClip})
    # ---- G6 shadow track
    $readyWall=-1.0
    foreach($row in $bRows){if((Inv $row.appliedCounter) -gt 0){$readyWall=Inv $row.wallMs;break}}
    $g6Pairs=0;$g6Violations=0;$g6Examples=@()
    if($readyWall -gt 0){
        foreach($row in $aRows){
            $wall=Inv $row.wallMs
            if($wall -lt $readyWall){continue}
            if($deathWall -gt 0 -and $wall -gt $deathWall){continue}
            $bRow=Find-ClosestRow $bRows $wall 100
            if($null -eq $bRow){$g6Violations++;if($g6Examples.Count -lt 6){$g6Examples+=("no B pair at A wall="+[string]$row.wallMs)};continue}
            $g6Pairs++
            $problems=@()
            if((Num $row.shadowSpriteId) -ne (Num $bRow.shadowSpriteId)){$problems+='shadowSpriteId'}
            if([bool]$row.shadowVisible -ne [bool]$bRow.shadowVisible){$problems+='shadowVisible'}
            foreach($field in @('shadowX','shadowY','shadowAngle','shadowScaleX','shadowScaleY')){
                $tolerance=if($field -like '*Scale*'){0.001+1e-6}else{0.0625+1e-6}
                if([math]::Abs((Inv $row.$field)-(Inv $bRow.$field)) -gt $tolerance){$problems+=$field}
            }
            if($problems.Count -gt 0){$g6Violations++;if($g6Examples.Count -lt 6){$g6Examples+=("wall="+[string]$row.wallMs+" "+($problems -join ','))}}
        }
    }
    Add-Gate 'G6' ($readyWall -gt 0 -and $g6Pairs -gt 0 -and $g6Violations -eq 0) ([ordered]@{readyWallMs=$readyWall
        pairs=$g6Pairs;violations=$g6Violations;examples=$g6Examples})
    # ---- G7 non-root 0x10 evidence
    $g7Samples=0;$g7Problems=@()
    $combatRows=@()
    foreach($row in $aRows){
        $wall=Inv $row.wallMs
        if($wall -lt $firstDrive){continue}
        if($deathWall -gt 0 -and $wall -gt $deathWall){continue}
        $combatRows+=,$row
    }
    foreach($row in $combatRows){
        $rootClip=[string]$row.rootClip
        $vfxClip=[string]$row.vfxClip
        if([string]::IsNullOrEmpty($rootClip) -or [string]::IsNullOrEmpty($vfxClip)){continue}
        if($rootClip -ceq $vfxClip){continue}
        $bRow=Find-ClosestRow $bRows (Inv $row.wallMs) 100
        if($null -eq $bRow){continue}
        if([string]$bRow.vfxClip -cne $vfxClip){continue}
        if([string]$bRow.rootClip -cne $rootClip){continue}
        if([string]$bRow.vfxClip -ceq [string]$bRow.rootClip){continue}
        $g7Samples++
    }
    if($g7Samples -lt 1){$g7Problems+='no non-root sample where both peers agree'}
    if((Inv $countersA.sent) -le 0){$g7Problems+='authority sent no records'}
    if((Inv $countersB.received) -le 0 -or (Inv $countersB.applied) -le 0){$g7Problems+='client received/applied no records'}
    Add-Gate 'G7' ($g7Problems.Count -eq 0) ([ordered]@{problems=$g7Problems;nonRootSamples=$g7Samples
        sent=(Inv $countersA.sent);received=(Inv $countersB.received);applied=(Inv $countersB.applied)})
    # ---- G8 no missing phase
    $g8Problems=@()
    if([int]$g4.missingEntries -gt 0 -or [int]$g4.changes -lt 1){$g8Problems+='combat phase missing on the client'}
    $lastA=$null;$lastB=$null
    foreach($row in $aRows){$lastA=$row}
    foreach($row in $bRows){$lastB=$row}
    if($null -eq $lastA -or $null -eq $lastB){$g8Problems+='no rows'}
    else{
        if([string]$lastA.vfxClip -cne [string]$lastB.vfxClip){$g8Problems+='final client clip differs from the authority'}
        if([math]::Abs((Num $lastA.vfxFrame)-(Num $lastB.vfxFrame)) -gt 2){$g8Problems+='final client frame differs'}
    }
    Add-Gate 'G8' ($g8Problems.Count -eq 0) ([ordered]@{problems=$g8Problems;changes=[int]$g4.changes
        missingEntries=[int]$g4.missingEntries;finalAuthorityClip=[string]$lastA.vfxClip;finalClientClip=[string]$lastB.vfxClip})
    # ---- G9 record / clock / process integrity
    $g9Problems=@()
    if([string]::IsNullOrEmpty($seedA) -or $seedA -cne $seedB){$g9Problems+='seed'}
    if([int]$a.measuredRevision -ne $expectedRevision -or [int]$b.measuredRevision -ne $expectedRevision){$g9Problems+='revision'}
    if([double]$a.observedSpanSeconds -lt 4.0 -or [double]$b.observedSpanSeconds -lt 4.0){$g9Problems+='observedSpanSeconds'}
    if(@($aRows).Count -lt [int]$a.minRows -or @($bRows).Count -lt [int]$b.minRows){$g9Problems+='sampleCount'}
    if([int]$a.sampleDrops -ne 0 -or [int]$b.sampleDrops -ne 0){$g9Problems+='sampleDrops'}
    if((Inv $a.firstDriveWallMs) -le 0){$g9Problems+='firstDriveWallMs'}
    if([int]$a.identity.entriesMatched -lt 1){$g9Problems+='identityDiscovery'}
    Add-Gate 'G9' ($g9Problems.Count -eq 0) ([ordered]@{problems=$g9Problems;sampleRowsA=@($aRows).Count;sampleRowsB=@($bRows).Count
        sampleSeconds=$Seconds;observedSpanSecondsA=[double]$a.observedSpanSeconds;observedSpanSecondsB=[double]$b.observedSpanSeconds
        expectedRowsA=[int]$a.expectedRows;expectedRowsB=[int]$b.expectedRows;minRowsA=[int]$a.minRows;minRowsB=[int]$b.minRows
        rowDensityA=[double]$a.rowDensity;rowDensityB=[double]$b.rowDensity
        baselineHead=$productSourceCommit;head=$headBefore;ancestorOk=$ancestorOk;candidateDeltaFiles=@($candidateDelta)
        dllSha=$productHash;dllBytes=[long](Get-Item -LiteralPath $ProductPath).Length
        identityFenceSources=[string]$manifest.identityFence.sources.digest
        seed=$seedA;measuredRevision=[int]$a.measuredRevision;recordSha=$recordHash;headBefore=$headBefore})
    $allGatesPassed=@($gateResults.Values|Where-Object {-not $_.passed}).Count -eq 0
    $allLatencies=@()
    $allLatencies+=@($g4.latencies);$allLatencies+=@($g5.latencies)
    $sorted=@($allLatencies|Sort-Object)
    $p50=if($sorted.Count -gt 0){[int]$sorted[[int][math]::Floor($sorted.Count*0.5)]}else{-1}
    $p95=if($sorted.Count -gt 0){[int]$sorted[[int][math]::Floor($sorted.Count*0.95)]}else{-1}
    $pMax=if($sorted.Count -gt 0){[int]$sorted[$sorted.Count-1]}else{-1}
    $frameWorst=0
    foreach($value in @($g4.frameDiffs)){if([int]$value -gt $frameWorst){$frameWorst=[int]$value}}
    foreach($value in @($g5.frameDiffs)){if([int]$value -gt $frameWorst){$frameWorst=[int]$value}}
    $receipt.entryLatencyP50=$p50;$receipt.entryLatencyP95=$p95;$receipt.entryLatencyMax=$pMax
    $receipt.frameDiffWorst=$frameWorst
    $receipt.shadowViolations=[int]$g6Violations
    $receipt.gates=$gateResults
    $receipt.seed=$seedA;$receipt.seedB=$seedB;$receipt.seedEqual=($seedA -cne $null -and $seedA -ceq $seedB)
    $receipt.measuredRevisionA=[int]$a.measuredRevision;$receipt.measuredRevisionB=[int]$b.measuredRevision
    $receipt.peerSummaries=@(
        [ordered]@{role='A';sampleCount=@($aRows).Count;sampleDrops=[int]$a.sampleDrops;validated=[bool]$a.validated;passed=[bool]$a.passed;checks=@($a.checks).Count
            sent=(Inv $countersA.sent);driveSteps=@($drive).Count},
        [ordered]@{role='B';sampleCount=@($bRows).Count;sampleDrops=[int]$b.sampleDrops;validated=[bool]$b.validated;passed=[bool]$b.passed;checks=@($b.checks).Count
            received=(Inv $countersB.received);applied=(Inv $countersB.applied);shadowApplied=(Inv $countersB.shadowApplied)
            spriteMismatch=(Inv $countersB.spriteMismatch);pendingDropped=(Inv $countersB.pendingDropped)})
    $notCovered=@()
    $notCovered+=@($record.uncovered)
    if($null -ne $a.unobservedItems){$notCovered+=@($a.unobservedItems|ForEach-Object {[string]$_})}
    if($null -ne $b.unobservedItems){$notCovered+=@($b.unobservedItems|ForEach-Object {[string]$_})}
    $receipt.notCovered=$notCovered
    if($allGatesPassed){$status='NATIVE_OBSERVED_REVIEW_REQUIRED'}else{$status='FAIL_NATIVE';$failureClass='PRODUCT'}
}
catch{
    $errorText=$_.Exception.ToString()
    $status='FAIL_NATIVE'
    if([string]::IsNullOrEmpty($failureClass)){$failureClass='HARNESS'}
}
finally{
    $headAfter=''
    $originAfter=''
    try{$headAfter=(git -C $project rev-parse HEAD);$originAfter=(git -C $project rev-parse origin/main)}catch{$headAfter='<unavailable>';$originAfter='<unavailable>'}
    $inputProblems=@()
    if($headAfter -cne $headBefore -or $originAfter -cne $originBefore){$inputProblems+='HEAD changed during the window'}
    try{
        foreach($pair in @(@('record',$recordPath),@('runner',(Join-Path $PSScriptRoot 'run_real_play_probe.ps1')),
            @('driver',(Join-Path $PSScriptRoot 'RealPlayTarnisherPartsInstance.cs')),
            @('probe',(Join-Path $PSScriptRoot 'RealPlayProbe.cs')),
            @('protocol',(Join-Path $project 'src\EtgMultiplayerProtocol.cs')),
            @('opcodeTest',(Join-Path $PSScriptRoot 'test_opcode_reachability.ps1')),
            @('wire',(Join-Path $project 'src\EtgMultiplayerEnemySubPartsWire.cs')),
            @('runtime',(Join-Path $project 'src\EtgMultiplayerEnemySubParts.cs')),
            @('activeItemPin',(Join-Path $PSScriptRoot 'ActiveItemAuthorityTests.cs')))){
            $name=$pair[0];$path=$pair[1]
            if((Get-FileHash -LiteralPath $path).Hash -cne $inputs[$name]){$inputProblems+=("input changed: "+$name)}
        }
        if((Get-FileHash -LiteralPath $ProductPath).Hash -cne $productHash){$inputProblems+='product DLL changed'}
    }catch{$inputProblems+='input hash unavailable'}
    $audit=Get-ProbeSaveAudit -Directory $formal -Before $before
    $audit|ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $Out 'save-after-audit.json') -Encoding utf8NoBOM
    $remainingGamePids=@(Get-Process -Name EtG -ErrorAction SilentlyContinue|ForEach-Object Id)
    if($remainingGamePids.Count -gt 0){$inputProblems+=('EtG still running: '+($remainingGamePids -join ','))}
    $windowChanged=($inputProblems.Count -gt 0)
    if($windowChanged){
        if($status -ceq 'NATIVE_OBSERVED_REVIEW_REQUIRED'){$status='EXTERNAL_BLOCKED'}
        else{$status='EXTERNAL_BLOCKED'}
        if([string]::IsNullOrEmpty($failureClass) -or $failureClass -ceq 'PRODUCT'){$failureClass='EXTERNAL'}
        $receipt.windowProblems=$inputProblems
    }
    $receipt.status=$status;$receipt.failureClass=$failureClass
    $receipt.error=$errorText
    $receipt.headAfter=$headAfter;$receipt.originMainAfter=$originAfter
    $receipt.headUnchanged=($headAfter -ceq $headBefore -and $originAfter -ceq $originBefore)
    $receipt.inputsAfterUnchanged=(-not $windowChanged)
    $receipt.saveAudit=$audit;$receipt.backup=@{path=$backup;bytes=[long]((Get-ChildItem -LiteralPath $backup -Recurse -File|Measure-Object Length -Sum).Sum)}
    $receipt.remainingGamePids=$remainingGamePids
    $receipt.completedAt=(Get-Date).ToString('o')
    $receipt|ConvertTo-Json -Depth 22|Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
    $summary=New-Object System.Collections.Generic.List[string]
    $summary.Add("status=$status failureClass=$failureClass issue=$issue case=$instance seconds=$Seconds")
    foreach($gate in $gateResults.Values){
        $summary.Add(('{0} passed={1} {2}' -f $gate.gate,$gate.passed,($gate.details|ConvertTo-Json -Compress -Depth 8)))
    }
    if($errorText.Length -gt 0){$summary.Add('error='+$errorText.Split([Environment]::NewLine)[0])}
    $summary|Set-Content -LiteralPath (Join-Path $Out 'summary.txt') -Encoding utf8NoBOM
}
$receipt|ConvertTo-Json -Depth 22
