#requires -Version 7.0
# #81: the original Blobulord entrance (GenericIntroDoer's own 6-phase machine driven by
# BlobulordIntroDoer's own DoIntro) and the original BlobulordDeathController death show with its
# crawler. The actor is discovered from the live EnemyDatabase by the components the originals' own
# lines dereference, never by a guessed GUID (BlobulordIntroDoer has no referencer in decompiled/ and
# GlobalEnemyGuids holds no Blobulord GUID). The authority drives the entrance through the pair's own
# public TriggerSequence entry point and reaches the death show only through the boss's real
# HealthHaver damage chain (ApplyDamage -> Die -> OnPreDeath -> BlobulordDeathController.OnBossDeath);
# the client must not run the original entrance and is judged from its own replica tables only.
[CmdletBinding()]
param(
    [string]$ProductPath,
    [string]$Out,
    [ValidateSet('Motion','Performance')][string]$Measurement='Motion',
    [ValidateRange(1,64)][int]$Groups=1,
    [ValidateRange(15,90)][int]$Seconds=90,
    # Offline gate only: validates the frozen instance record + the driver/wrapper contract and touches
    # no game, no product DLL, no output directory and no save. A native run ignores both switches.
    [switch]$ValidateOnly,
    [string]$RecordPath
)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot -Parent
$instance='bossintro-blobulord'
$recordPath=if([string]::IsNullOrEmpty($RecordPath)){Join-Path $PSScriptRoot "projectile-instances\$instance.json"}else{[IO.Path]::GetFullPath($RecordPath)}
$recordHash=(Get-FileHash -LiteralPath $recordPath).Hash
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
if($record.issue_id -ne 81 -or $record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance){throw 'Blobulord presentation native entry is not admitted.'}
if($record.native_entry.seconds -ne 90){throw 'The record and the wrapper disagree on the measured window.'}
if($ValidateOnly){
    if($record.schema -ne 1 -or @($record.native_entry.measurements).Count -lt 1){
        throw 'The instance record lost its schema or measurement declaration.'}
    if(@($record.closure_requires) -notcontains 'native' -or @($record.closure_requires) -notcontains 'performance'){
        throw 'The instance record must still require both the native and the performance axis.'}
    if($Groups -ne 1 -or [int]$Seconds -ne 90){
        throw "This ticket's sequence happens once per run, so the window is fixed at groups=1 seconds=90 (asked groups=$Groups seconds=$Seconds)."}
    if($record.native_entry.fixture_health -ne 1000){
        throw 'The record fixture_health metadata was edited; it is published as metadata-stale instead of being changed in this round.'}
    $acceptanceText=(@($record.native_acceptance) -join "`n")
    foreach($needle in @('客户端实际呈现','clientShrinkSamples','clientCrawlerRows','notApplicable','entry/vfx','UNCOVERED(repeatability: one-shot-sequence)')){
        if($acceptanceText -notmatch [regex]::Escape($needle)){throw "The instance record lost the client-presentation acceptance item '$needle'."}
    }
    $driverPath=Join-Path $PSScriptRoot 'BossIntroBlobulordInstance.cs'
    $driverText=Get-Content -LiteralPath $driverPath -Raw
    foreach($symbol in @('bossIntroBlobulordReplicaActor','ObserveBossIntroBlobulordClientScaler',
        'ObserveBossIntroBlobulordClientCrawlers','bossIntroBlobulordClientVfxBursts',
        'BossIntroBlobulordValidateClientPresentation','bossIntroBlobulordNotApplicable','bossIntroBlobulordProductGaps')){
        if($driverText -notmatch [regex]::Escape($symbol)){throw "The driver no longer carries the client-presentation symbol '$symbol' the wrapper asserts."}
    }
    foreach($key in @('clientReplicaBound','clientScalerCreated','clientCrawlerRows','clientDeathVfxRows',
        'notApplicable','repeatability','metadataStale','productGaps')){
        if($driverText -notmatch [regex]::Escape('"'+$key+'"')){throw "The driver no longer publishes the receipt key '$key'."}
    }
    # The authority-side assertions must still be there verbatim: this gate refuses a wrapper that lost them.
    $wrapperText=Get-Content -LiteralPath $PSCommandPath -Raw
    foreach($needle in @('never built its own','scalerQuantizeBad','crawlerOutlivedRoot','deathBigVfxIsShowPrefab')){
        if($wrapperText -notmatch [regex]::Escape($needle)){throw "The wrapper lost its authority-side assertion '$needle'."}
    }
    "VALIDATE-OK record=$recordPath sha256=$recordHash acceptance=$(@($record.native_acceptance).Count) wrapper=$((Get-FileHash -LiteralPath $PSCommandPath).Hash) driver=$((Get-FileHash -LiteralPath $driverPath).Hash)"
    return
}
if([string]::IsNullOrEmpty($Out) -or [string]::IsNullOrEmpty($ProductPath)){
    throw 'A native run needs both -ProductPath and -Out.'}
$Out=[IO.Path]::GetFullPath($Out)
$build=[IO.Path]::GetFullPath((Join-Path $project 'build'))+'\'
if(-not $Out.StartsWith($build,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)){throw 'Output must be a fresh build child.'}
$ancestor=[IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while($null -ne $ancestor){if($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Output has a reparse ancestor.'};$ancestor=$ancestor.Parent}
if(Get-Process -Name EtG -ErrorAction SilentlyContinue){throw 'Existing game; nothing launched.'}
$pwsh='C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$ProductPath=(Resolve-Path -LiteralPath $ProductPath).Path
$productHash=(Get-FileHash -LiteralPath $ProductPath).Hash
$manifestPath=Join-Path (Split-Path $ProductPath -Parent) 'result.json'
$manifest=Get-Content -LiteralPath $manifestPath -Raw|ConvertFrom-Json
if(-not $manifest.ok -or $manifest.stage -cne 'compiled' -or $manifest.retained.state -cne 'RETAINED' -or
    $manifest.retained.path -ine $ProductPath -or $manifest.retained.sha256 -cne $productHash){throw 'ProductPath must match its successful retained source-bound manifest.'}
foreach($name in @('GIT_CONFIG_KEY_0','GIT_CONFIG_VALUE_0','GIT_CONFIG_COUNT')){[Environment]::SetEnvironmentVariable($name,$null,'Process')}
$receipt=[ordered]@{
    schema=1;issue=81;projectileId='PRJ-BOSS-PRESENTATION-BLOBULORD-NORMAL';case=$instance;mode='Native';status='INCOMPLETE'
    measurement=$Measurement;groups=$Groups;seconds=$Seconds;branch='blobulord-normal'
    head=(git -C $project rev-parse HEAD);productSourceCommit=$manifest.baseline.head;productPath=$ProductPath;productSha256=$productHash
    productManifest=@{path=$manifestPath;sha256=(Get-FileHash -LiteralPath $manifestPath).Hash;sources=$manifest.identityFence.sources.digest;sourceCount=$manifest.identityFence.sources.count}
    instanceCaseSha256=$recordHash;wrapperSha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash
    runnerSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1')).Hash
    driverSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'BossIntroBlobulordInstance.cs')).Hash
    startedAt=(Get-Date).ToString('o');nativeRun=(Join-Path $Out 'native');issueClosureEligible=$false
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
try{
    $arguments=@('-NoProfile','-File',(Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),
        '-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived','-ProductPath',$ProductPath,
        '-ProjectileInstance',$instance,'-ProjectileInstanceArena','-ProjectileSeconds',$Seconds,
        '-ProjectileCount',$Groups,'-ProjectileObservation',$Measurement,'-ProjectileFrameRate',60,
        '-OutputDirectory',$receipt.nativeRun,'-RoleCount',2,'-DifferentCharacters',
        # The whole-room camera fixture is what puts the boss body, the shrunk shadow and the spider
        # crawler inside one view; at native zoom the entrance is composed far above the actor and the
        # crawler leaves the camera rectangle. The driver publishes whether the fixture really owned
        # the camera during the sequence, on each peer.
        '-ClockSource','product','-CameraView','room','-GraphicsBackend','native',
        '-GraphicsThreading','default','-ScreenshotCapture','unity','-TimeoutSeconds',600)
    & $pwsh @arguments 2>&1|Tee-Object -FilePath (Join-Path $Out 'runner.log')
    $receipt.childExit=$LASTEXITCODE
    if($LASTEXITCODE -ne 0){throw "Native runner exited $LASTEXITCODE; inspect original runner.log."}
    $native=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'result.json') -Raw|ConvertFrom-Json
# `projectileInstanceCaseSha256` 自 7a9556e0（取消当前测试哈希校验）起在 runner 里恒为 $null，
# 拿它比任何真实哈希都恒为假，原生一跑成功就必然抛。按同一口径去掉这条断言，
# 保留用例文件与候选 DLL 的真实前后一致性检查。
    if((Get-FileHash -LiteralPath $recordPath).Hash -cne $recordHash -or
        (Get-FileHash -LiteralPath $ProductPath).Hash -cne $productHash){throw 'Frozen input changed.'}
    $a=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'A\projectile-instance.json') -Raw|ConvertFrom-Json
    $b=Get-Content -LiteralPath (Join-Path $receipt.nativeRun 'B\projectile-instance.json') -Raw|ConvertFrom-Json
    foreach($peer in @($a,$b)){
        if($peer.issue -ne 81 -or $peer.instanceId -cne $instance -or $peer.measurement -cne $Measurement -or
            -not $peer.validated -or -not $peer.passed -or $peer.harnessFailed -or $peer.checks.Count -eq 0 -or
            @($peer.checks|Where-Object passed -ne $true).Count -ne 0){throw 'Original Blobulord presentation native checks failed or are incomplete.'}
        if(-not($peer.arenaRequested -and $peer.arenaIdentityOk -and $peer.arenaEntrance)){throw 'Native fixture arena not established.'}
        if(-not $peer.collisionAndDamageUnmodified -or -not $peer.nativeEffectsUnmodified -or
            -not $peer.bossBehaviorLeftEnabled -or -not $peer.bossDamageUnmodified){throw 'Collision/damage, behaviour or native effects were modified.'}
        # Every claim must be answered in its own named group, and a missing observation must be
        # published rather than absorbed into a pass.
        foreach($name in @('objectExists','screenVisible','peersSync','performance')){
            $group=$peer.conclusions.$name
            if($null -eq $group){throw "Peer $($peer.role) published no '$name' conclusion group."}
            if(-not $group.passed){throw "Peer $($peer.role) conclusion group '$name' did not pass."}
            if(@($group.checks).Count -eq 0){throw "Peer $($peer.role) conclusion group '$name' has no checks."}
        }
        if($peer.unobserved -or @($peer.unobservedItems).Count -ne 0){
            throw "Peer $($peer.role) left required observations unobserved: $((@($peer.unobservedItems)) -join '; ')"
        }
        if($peer.schema -ne 1){throw "Peer $($peer.role) published an unexpected evidence schema."}
    }
    if($a.role -cne 'A' -or $b.role -cne 'B' -or $a.arenaLayoutHash -cne $b.arenaLayoutHash -or
        $a.arenaIdentity -cne $b.arenaIdentity -or $a.arenaRoomIndex -ne $b.arenaRoomIndex){throw 'Native peer roles/arena identities differ.'}
    # The pair must have been discovered from the live database, not guessed: the generic host and the
    # specific doer really are the Blobulord pair, and the death controller is the Blobulord one.
    if($a.bankScanned -lt 1 -or $a.bankMatches -lt 1 -or [string]::IsNullOrEmpty($a.entry) -or
        [string]::IsNullOrEmpty($a.enemyGuid)){throw 'The original Blobulord actor was not discovered from the live database.'}
    if(@($a.bankScan).Count -lt 1){throw 'The discovery scan published no candidate list.'}
    if($a.selector -cne 'BlobulordIntroDoer' -or $a.genericType -cne 'GenericIntroDoer' -or
        $a.deathControllerType -cne 'BlobulordDeathController'){throw 'The discovered actor does not carry the original GenericIntroDoer / BlobulordIntroDoer / BlobulordDeathController triple.'}
    # The authority's entrance: the original's own 6-phase machine must have walked 0..5 contiguously.
    if(-not $a.triggerExplicit -or [int]$a.triggerFrame -lt 0){throw 'The authority did not record the original intro trigger.'}
    if(-not $a.introCompleted){throw "The original intro never reached its own completion (introCardStalled=$($a.introCardStalled), unknownPhases=$($a.introUnknownPhases))."}
    if([int]$a.introUnknownPhases -ne 0 -or [int]$a.introPhaseRowsDropped -ne 0){throw 'The intro phase counter left its own 0..5 range or a phase row was dropped.'}
    if(@($a.phases).Count -ne 6){throw "The generic machine published $((@($a.phases)).Count) phase row(s) instead of its own 6."}
    foreach($phase in @($a.phases)){
        if([int]$phase.phase -lt 0 -or [int]$phase.phase -gt 5){throw "An entrance phase row is out of range ($($phase.phase))."}
        if([int]$phase.frames -lt 1){throw "Entrance phase $($phase.phase) holds no frame."}
        if([int]$phase.firstFrame -lt 0 -or [int]$phase.lastFrame -lt [int]$phase.firstFrame){
            throw "Entrance phase $($phase.phase) has an incoherent frame span."}
    }
    # The specific doer's own sequence: m_finished, the two clips it plays itself and the shadow ramp.
    if(-not $a.specificFinished){throw 'BlobulordIntroDoer own m_finished never became true inside the window.'}
    if(-not $a.specificFinishedAtPreIntroAnim){
        throw 'm_finished was not first observed while the generic machine was on PreIntroAnim, the phase whose gate reads it (GenericIntroDoer.cs:466).'}
    if([double]$a.specificFinishedSeconds -lt ([double]$a.specificWaitSeconds - 0.35)){
        throw "The specific doer finished $($a.specificFinishedSeconds)s after the trigger, before its own $($a.specificWaitSeconds)s of waits."}
    if(-not $a.preIntroClipPlayed -or -not $a.introClipPlayed){
        throw "The two clips the specific doer plays itself were not both on the animator's own counter ('$($a.preIntroClip)'=$($a.preIntroClipPlayed) '$($a.introClip)'=$($a.introClipPlayed))."}
    if([int]$a.shadowAlphaFrames -lt 1 -or -not $a.shadowAlphaZeroed){
        throw 'The shadow sprite own alpha was never observed forced to 0 by BlobulordIntroDoer.Update.'}
    if([int]$a.shadowRampFrames -lt 1 -or -not $a.shadowRampMonotonic){
        throw "The shadow sprite own alpha was not advanced monotonically by DoIntro's own ramp (frames=$($a.shadowRampFrames) monotonic=$($a.shadowRampMonotonic))."}
    if([math]::Abs([double]$a.shadowAlphaMaximum - 1) -gt 0.05){throw "The shadow ramp did not reach the original's own 1 (max=$($a.shadowAlphaMaximum))."}
    if(-not $a.shadowAlphaRestored -or -not $a.facingRestored){
        throw 'The shadow alpha and the facing lock were not both restored by the original own EndIntro.'}
    if(-not $a.facingLocked){throw 'The original never locked the actor facing during the intro.'}
    # Cleanup: EndSequence restored the world it had taken over.
    if(-not $a.endSequenceRan){throw "The original's own EndSequence never ran."}
    if(-not $a.curtainHidden -or -not $a.curtainRestored){throw 'The intro did not hide the core UI, or EndSequence did not restore it.'}
    if(-not $a.minimapReleased -or -not $a.cameraReturned){throw "EndSequence did not release the minimap or return the camera to the player."}
    # The audio identity is what the ticket asks to bind: every event the original posts on this peer.
    if(@($a.audioMissing).Count -ne 0){throw "The authority never observed these original audio events: $((@($a.audioMissing)) -join ',')."}
    # The authority's death path and the show it starts.
    if(-not $a.deathViaHealthHaver -or [int]$a.deathControllerRuns -lt 1){
        throw "The real HealthHaver death chain did not run (HealthHaver=$($a.deathViaHealthHaver) controller=$($a.deathControllerRuns))."}
    if(-not $a.manualDeathHandling){throw 'The prefab own BlobulordDeathController.Start never set HealthHaver.ManualDeathHandling.'}
    if(-not $a.scalerCreated -or -not $a.scalerActorReparented){
        throw "The show never built its own '$($a.scalerName)' parent or never reparented the body into it."}
    if([int]$a.scalerFrames -lt 1 -or [math]::Abs([double]$a.scalerFirstScale - 1) -gt ([double]$a.scalerQuantize + 0.001)){
        throw "The show's own scaling parent did not start at the original's own 1 (first=$($a.scalerFirstScale))."}
    if([math]::Abs([double]$a.scalerMinimum - [double]$a.deathFinalScale) -gt ([double]$a.scalerQuantize + 0.01)){
        throw "The scaling parent never reached the original's own finalScale $($a.deathFinalScale) (min=$($a.scalerMinimum))."}
    if([int]$a.scalerQuantizeBad -ne 0){throw "A scale the show wrote left the original's own 0.04 quantization grid ($($a.scalerQuantizeBad) off grid, 1/0.04=$([math]::Round(1/[double]$a.scalerQuantize)))."}
    if([int]$a.deathVfxRows -lt 1 -or -not $a.deathVfxIsShowPrefab -or -not $a.deathBigVfxIsShowPrefab){
        throw 'The death show own explosion VFX and its closing bigExplosionVfx were not both spawned from the controller own prefabs.'}
    if([int]$a.deathExplosionCount -gt [int]$a.deathExplosionCap){
        throw "The burst series exceeded the controller's own loop bound ($($a.deathExplosionCount) of $($a.deathExplosionCap))."}
    if(-not $a.specRigidbodyDisabled -or -not $a.stealthDeath -or -not $a.persistsOnDeath){
        throw 'The show did not disable the rigidbody before scaling, or did not set StealthDeath / persistsOnDeath before DeathAnimationComplete.'}
    if(-not $a.bossRootDestroyed){throw "The show never destroyed the boss root at the end of its own coroutine."}
    if(-not $a.bossBarWasActive -or -not $a.bossBarRetired){throw 'The boss health bar was not active while alive, or the native death path did not retire it.'}
    # The associated object: exactly one crawler, alive, and outliving the boss root.
    if([string]::IsNullOrEmpty($a.crawlerGuid) -or [string]::IsNullOrEmpty($a.crawlerEntry)){
        throw 'The controller own crawlerGuid did not resolve to a real EnemyDatabase prefab.'}
    if(@($a.crawlerRows).Count -ne 1){throw "The show own single spawn call produced $(@($a.crawlerRows).Count) crawler row(s) instead of 1."}
    $crawler=@($a.crawlerRows)[0]
    if(-not $crawler.alive -or -not $crawler.preventAutoKillOnBossDeath){
        throw "The crawler was not alive with PreventAutoKillOnBossDeath set (alive=$($crawler.alive) preventAutoKill=$($crawler.preventAutoKillOnBossDeath))."}
    if([int]$crawler.poseFrames -lt 1){throw 'The crawler was never sampled as a live moving object.'}
    if([int]$crawler.onScreenSamples -lt 1){throw 'The crawler was never projected inside the camera viewport.'}
    if(-not $a.crawlerOutlivedRoot){throw 'The crawler did not outlive the boss root; the exit was only the root deletion.'}
    # The client must not be running the original entrance itself, and its numbers are its own.
    if($b.clientNativeIntroRunning){throw 'The client ran the original GenericIntroDoer/BlobulordIntroDoer sequence itself.'}
    if([int]$b.clientEnemies -lt 1){throw "The client's own enemyStates table held no replicated boss."}
    # The authority's own wire id for the spawned actor: the key its enemyStates table holds it under.
    if([int]$a.wireId -lt 0){throw 'The authority never registered the spawned boss in its own enemyStates wire table (wireId<0).'}
    # The client's replicated entrance phase channel, gated on all of its own parts. The channel is the
    # boss-frame stream the product receives (src/EtgMultiplayerBosses.cs:247-308), which carries the
    # authority's GenericIntroDoer.m_currentPhase and its m_isRunning flag. The driver publishes where it
    # read the channel, how many running frames it saw, the phase range and how many distinct phases it
    # advanced through. A driver that cannot read the channel publishes no source and 0 frames, and every
    # gate below then fails instead of being skipped: 'clientPhaseSeen -lt 0' alone could never be a
    # working gate, because bossIntroPhaseSeen is only maintained while a GatlingGull intro runs
    # (src/EtgMultiplayerBosses.cs:511-519), so for this boss it is structurally always empty.
    if([string]$b.clientPhaseSource -notmatch '^bossFrames:(\d+|all)$'){throw "The client's entrance phase was not read from its own replicated boss frames (source='$($b.clientPhaseSource)')."}
    if([int]$b.clientPhaseFrames -lt 1){throw "The client received no replicated boss frame while the entrance was running (frames=$($b.clientPhaseFrames) source=$($b.clientPhaseSource))."}
    if([int]$b.clientPhaseSeen -lt 0 -or [int]$b.clientPhaseSeen -gt 5){
        throw "The client's replicated entrance phase left the original machine's own 0..5 range (max=$($b.clientPhaseSeen) low=$($b.clientPhaseLow))."}
    if([int]$b.clientPhaseLow -lt 0 -or [int]$b.clientPhaseLow -gt 5){
        throw "The client's lowest replicated entrance phase left the original machine's own 0..5 range (low=$($b.clientPhaseLow) max=$($b.clientPhaseSeen))."}
    if([int]$b.clientPhaseDistinct -lt 2){
        throw "The client's replicated entrance phase never advanced (distinct=$($b.clientPhaseDistinct) max=$($b.clientPhaseSeen) low=$($b.clientPhaseLow))."}
    # The client half of the ticket's acceptance point 1: 客户端实际呈现. The product replays the prefab's
    # own BlobulordDeathController on the replica (src/EtgMultiplayerBossDeath.cs:60-139, whitelist :40,
    # triggered by the boss-death flag at src/EtgMultiplayerMod.cs:3805), so the client's own show, its own
    # scale parent, its own crawler and its own explosions have to be observable from the client's objects.
    if(-not $b.clientReplicaBound -or [string]::IsNullOrEmpty($b.clientReplicaEntry)){
        throw 'The client never bound its own replica of the boss from its own enemyStates table.'}
    if($b.clientReplicaController -ne $true){throw 'The client replica carries no BlobulordDeathController.'}
    if([int]$b.clientReplicaCrawlerPrefabResolved -ne 1 -or [string]::IsNullOrEmpty($b.clientReplicaCrawlerEntry)){
        throw "The client replica's own crawlerGuid did not resolve through the client's own EnemyDatabase."}
    # Identity, not a name guess: the two peers must have discovered the same prefab and the replica must
    # carry the same serialized show members the authority read from its own copy.
    if([string]$a.enemyGuid -cne [string]$b.enemyGuid){throw 'The two peers discovered different boss GUIDs.'}
    if([string]$a.crawlerGuid -cne [string]$b.clientReplicaCrawlerGuid){
        throw 'The client replica controller carries a different crawlerGuid than the authority one.'}
    if([math]::Abs([double]$a.deathFinalScale - [double]$b.clientReplicaFinalScale) -gt 0.0001){
        throw "The client replica prefab carries a different finalScale ($($b.clientReplicaFinalScale) vs $($a.deathFinalScale))."}
    if([int]$a.deathExplosionCount -ne [int]$b.clientReplicaExplosionCount){
        throw 'The client replica prefab carries a different explosionCount.'}
    # The client's own shrink: the show's own quantized Lerp read from the client's own scaling parent.
    if($b.clientScalerCreated -ne $true -or $b.clientScalerActorReparented -ne $true){
        throw "The client's own replay never built the '$($b.clientScalerName)' parent or never reparented the body into it."}
    if([int]$b.clientScalerFrames -lt 1){throw 'The client scaling parent was never sampled.'}
    if([math]::Abs([double]$b.clientScalerFirstScale - 1) -gt ([double]$b.clientScalerQuantize + 0.001)){
        throw "The client scaling parent did not start at the original's own 1 (first=$($b.clientScalerFirstScale))."}
    if([int]$b.clientScalerQuantizeBad -ne 0){
        throw "A scale the client's own replay wrote left the original's own 0.04 grid ($($b.clientScalerQuantizeBad))."}
    if($b.clientScalerMonotonic -ne $true){
        throw 'The client shrink series increased; the show own Lerp is non-increasing.'}
    if([math]::Abs([double]$b.clientScalerMinimum - [double]$b.clientReplicaFinalScale) -gt ([double]$b.clientScalerQuantize + 0.01)){
        throw "The client scaling parent never reached the prefab own finalScale $($b.clientReplicaFinalScale) (min=$($b.clientScalerMinimum))."}
    if(@($b.clientShrinkSamples).Count -lt 1){throw 'The client published no shrink sample.'}
    # The client's own crawler: exactly one, alive, and outliving the replica root.
    if(@($b.clientCrawlerRows).Count -ne 1){
        throw "The client's own replay produced $(@($b.clientCrawlerRows).Count) crawler row(s) instead of 1; see the productGaps/uncovered entries."}
    $clientCrawler=@($b.clientCrawlerRows)[0]
    # `PreventAutoKillOnBossDeath` 是主机侧标志，客机上不适用：它唯一的读取方
    # `decompiled/BossKillCam.cs:291` 遍历 `currentRoom.GetActiveEnemies()` 击杀没设该标志的敌人；
    # 客机副本不经过 `ConfigureOnPlacement`，从不进房间活跃表（本窗 `roomActive=0`），
    # 那条 kill 循环扫不到它。客机 crawler 未设该标志是**正确的**，不是缺陷。
    # 客机的等价事实是它确实没被杀，由下面的活体帧数与「活过副本 root 退休」承担。
    if(-not $clientCrawler.alive){
        throw "The client's own crawler was not alive (alive=$($clientCrawler.alive))."}
    if([int]$clientCrawler.poseFrames -lt 1){throw 'The client crawler was never sampled as a live object.'}
    if([int]$clientCrawler.onScreenSamples -lt 1){throw 'The client crawler was never projected inside the camera viewport.'}
    if([int]$b.clientRootRetiredFrame -lt 0 -or $b.clientCrawlerOutlivedRoot -ne $true){
        throw 'The client crawler did not outlive the replica root.'}
    # The client's own explosions: the prefab's own count, and its closing bigExplosionVfx exactly once.
    if([int]$b.clientVfxBursts -ne [int]$b.clientReplicaExplosionCount){
        throw "The client replay spawned $($b.clientVfxBursts) burst(s) for an explosionCount of $($b.clientReplicaExplosionCount)."}
    if([int]$b.clientVfxBig -ne 1){throw "The client replay spawned $($b.clientVfxBig) bigExplosionVfx instead of 1."}
    if(@($b.clientDeathVfxRows).Count -lt 1){throw 'The client published no death-VFX row.'}
    # The reasoned inapplicability the ticket allows, and the two boundaries this round has to publish.
    $entryVfx=@($b.notApplicable|Where-Object { $_.cell -eq 'entry/vfx' })
    if($entryVfx.Count -ne 1){throw 'The client published no entry/vfx inapplicability row.'}
    if([string]$entryVfx[0].reason -cne 'no-native-particle-source'){
        throw 'The entry/vfx inapplicability row carries the wrong reason.'}
    if($entryVfx[0].passClaim -ne $false){throw 'The entry/vfx inapplicability row claims a pass.'}
    if(@($entryVfx[0].sources).Count -lt 2){throw 'The entry/vfx inapplicability row carries fewer than two verifiable sources.'}
    if([string]$b.repeatability -cne 'UNCOVERED(repeatability: one-shot-sequence)'){
        throw "The receipt did not publish the one-shot repeatability boundary ('$($b.repeatability)')."}
    if(@($b.metadataStale|Where-Object { $_ -match 'fixture_health' }).Count -lt 1){
        throw 'The receipt did not publish the stale fixture_health metadata.'}
    $wireScale=@($b.productGaps|Where-Object { $_.slug -eq 'wire-scale-not-scaler' })
    if($wireScale.Count -ne 1){throw 'The receipt published no wire-scale-not-scaler product gap.'}
    if([string]$wireScale[0].uncoveredTag -cne 'UNCOVERED(product-gap:wire-scale-not-scaler)'){
        throw 'The wire-scale product gap carries the wrong uncovered tag.'}
    # The observation window must really have contained the live sequence: a window spent on an empty
    # arena is a harness shortfall and is never a pass.
    if([int]$a.windowFrames -lt 1 -or ([int]$a.windowIntroFrames -lt 1 -and [int]$a.windowDeathFrames -lt 1)){
        throw "The measured window had no frame with the live sequence (frames=$($a.windowFrames) intro=$($a.windowIntroFrames) death=$($a.windowDeathFrames))."}
    if([int]$b.windowFrames -lt 1){throw 'The client sampled no frame inside the measured window.'}
    # Both peers must have taken a real picture while the sequence was alive, not before it.
    foreach($peer in @($a,$b)){
        $landed=@($peer.inFireCaptures|Where-Object landed)
        if($landed.Count -lt 1){throw "Peer $($peer.role) kept no in-sequence screenshot that landed on disk."}
        foreach($capture in $landed){
            if([long]$capture.bytes -lt 1){throw "Peer $($peer.role) captured '$($capture.file)' with no bytes."}
            if($capture.file -notmatch '^[a-zA-Z0-9_-]+\.png$'){throw "Peer $($peer.role) capture name '$($capture.file)' is not a legal unique name."}
        }
    }
    # Every bounded collection's truncation must be published, never silent.
    foreach($peer in @($a,$b)){
        if([int]$peer.frameDrops -ne 0){throw "Peer $($peer.role) dropped $($peer.frameDrops) sampled frame interval(s)."}
        if([int]$peer.nonFiniteMeasurements -ne 0){throw "Peer $($peer.role) produced $($peer.nonFiniteMeasurements) non-finite measurement(s)."}
        foreach($key in @('introPhaseRowsDropped','audioRowsDropped','scalerRowsDropped','deathVfxRowsDropped',
            'crawlerRowsDropped','clientReplicaSnapshotsDropped','clientShrinkRowsDropped',
            'clientCrawlerRowsDropped','clientVfxRowsDropped')){
            if($null -eq $peer.$key){throw "Peer $($peer.role) published no '$key' bound counter."}
            if([int]$peer.$key -ne 0){throw "Peer $($peer.role) dropped rows at '$key' ($($peer.$key)), so its series is truncated."}
        }
        if($peer.inFireCapturesTruncated){throw "Peer $($peer.role) exhausted its capture budget before the sequence ended."}
    }
    $receipt.entry=$a.entry;$receipt.enemyGuid=$a.enemyGuid;$receipt.bankMatches=$a.bankMatches
    $receipt.phases=@($a.phases|ForEach-Object {[int]$_.phase}|Sort-Object)
    $receipt.crawlerGuid=$a.crawlerGuid;$receipt.crawlerEntry=$a.crawlerEntry
    $receipt.deathExplosionCount=$a.deathExplosionCount
    $receipt.clientReplicaEntry=$b.clientReplicaEntry
    $receipt.clientCrawlerGuid=$b.clientReplicaCrawlerGuid
    $receipt.clientScalerFrames=$b.clientScalerFrames
    $receipt.clientScalerMinimum=$b.clientScalerMinimum
    $receipt.repeatability=$b.repeatability
    $receipt.uncovered=@($b.uncoveredItems)
    $receipt.peakMs=[double]$a.maximumMs
    $receipt.peerSummaries=@($a,$b)
    $receipt.status='NATIVE_OBSERVED_REVIEW_REQUIRED'
}catch{
    $receipt.status='FAIL_NATIVE';$receipt.error=$_.Exception.ToString();throw
}finally{
    $audit=Get-ProbeSaveAudit -Directory $formal -Before $before
    $audit|ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $Out 'save-after-audit.json') -Encoding utf8NoBOM
    $receipt.saveAudit=$audit;$receipt.backup=$backup
    $receipt.backupBytes=[long]((Get-ChildItem -LiteralPath $backup -Recurse -File|Measure-Object Length -Sum).Sum)
    $receipt.remainingGamePids=@(Get-Process -Name EtG -ErrorAction SilentlyContinue|ForEach-Object Id)
    $receipt.completedAt=(Get-Date).ToString('o')
    $receipt|ConvertTo-Json -Depth 22|Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
}
$receipt|ConvertTo-Json -Depth 22
