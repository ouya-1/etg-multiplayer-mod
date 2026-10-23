#requires -Version 7.0
# #312 前置夹具的离线登记/边界校验。只读仓库文本，不启动游戏，不写正式插件。
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot -Parent
$checks=0
$failures=@()
function Check([bool]$ok,[string]$name){
    $script:checks++
    if($ok){Write-Output "PASS $name"}else{$script:failures+=$name;Write-Output "FAIL $name"}
}
$recordPath=Join-Path $PSScriptRoot 'projectile-instances\replica-hit-regression.json'
Check (Test-Path -LiteralPath $recordPath) 'instance JSON exists'
$record=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
Check ($record.schema -eq 1) 'schema 1'
Check ($record.issue_id -eq 312 -and $record.parent_issue_id -eq 23) 'issue binding 312/23'
Check ($record.native_entry.admitted -eq $true) 'native entry admitted'
Check ($record.native_entry.instance -ceq 'replica-hit-regression') 'instance id'
Check ($record.native_entry.entry_id -ceq 'PRJ-ENEMY-REPLICA-HIT') 'entry id'
Check ($record.native_entry.collisionAndDamageUnmodified -eq $true -and $record.native_entry.productBehaviorChanged -eq $false) 'no product mutation claim'
Check (@($record.native_acceptance).Count -ge 6) 'native acceptance present'
Check ($record.performance_status -ceq 'not_run') 'performance not claimed'
Check (($record.input_shape.rule -match 'six') -or ($record.input_shape.rule -match '6')) 'input shape records the six-shot near volley'
Check (($record.input_shape.rule -match 'three') -and ($record.input_shape.rule -match 'coverage')) 'far bucket is coverage only'
Check ($record.candidate_arm.switch_name -ceq 'ETGM_REPLICA_NO_PROJECTILE') 'candidate arm names the product switch'
Check ($record.candidate_arm.injected_role -ceq 'B') 'candidate arm injects into the client only'
Check (($record.native_acceptance -join ' ') -match 'near') 'acceptance names the near bucket'

$runner=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Raw
Check (([regex]::Matches($runner,'replica-hit-regression')).Count -ge 3) 'runner instance whitelists'
Check ($runner.Contains("'RealPlayReplicaHitInstance.cs',")) 'runner source manifest'
Check ($runner -match [regex]::Escape('(Join-Path $inputs ''RealPlayReplicaHitInstance.cs'')')) 'runner compile manifest'
Check ($runner.Contains('[switch]$ReplicaNoProjectileClient')) 'runner candidate switch param'
Check ($runner.Contains('if ($ReplicaNoProjectileClient) {') -and $runner.Contains('if ($role -ceq ''B'') { $env:ETGM_REPLICA_NO_PROJECTILE = ''1'' }')) 'runner injects the switch into role B only'
Check ($runner.Contains('Replica-no-projectile client injection is admitted only for replica-hit-regression.')) 'runner admits the switch only for this instance'
Check ($runner.Contains('replicaNoProjectile=$(if ($null -eq $childReplicaNoProjectile)')) 'runner records the per-role injection'
Check ($runner.Contains('$childReplicaNoProjectile = $env:ETGM_REPLICA_NO_PROJECTILE')) 'runner records the actual inherited switch value'

$arena=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayProjectileInstanceArena.cs') -Raw
Check ($arena -match 'ReplicaHitInstanceId = "replica-hit-regression"') 'arena instance constant'
Check ($arena -match 'new Admission\(ReplicaHitInstanceId, Default\)') 'arena admission row'

$probe=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayProbe.cs') -Raw
Check ($probe -match 'else if \(ReplicaHitMode\) yield return ReplicaHitChecks\(\);') 'probe dispatch branch'
$instance=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayProjectileInstance.cs') -Raw
Check ($instance -match 'if \(ReplicaHitMode\) InstallReplicaHitDiagnostics\(observation\);') 'probe diagnostics install'
$driver=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayReplicaHitInstance.cs') -Raw
Check ($driver -match 'Projectile.HandleDamage') 'driver hooks HandleDamage'
Check ($driver -match 'remoteProjectileIds') 'driver identifies product replicas'
Check ($driver -match 'healthHaver.GetCurrentHealth\(\)') 'driver reads actual health'
Check ($driver -notmatch 'collidesWithPlayer\s*=' -and $driver -notmatch 'baseData\.damage\s*=') 'driver never writes collision or damage'
Check ($driver.Contains('private const int ReplicaHitNearShots = 6;')) 'near volley is six shots'
$gapMatch=[regex]::Match($driver,'private const int ReplicaHitNearFrameGap = (\d+);')
Check ($gapMatch.Success -and [int]$gapMatch.Groups[1].Value -ge 6 -and [int]$gapMatch.Groups[1].Value -le 10) 'near volley uses a fixed 6-10 frame gap'
Check ($driver.Contains('private const int ReplicaHitFarShots = 3;')) 'far coverage keeps three shots'
Check ($driver.Contains('ReplicaHitSpawnShot(spawn, "near", i)') -and $driver.Contains('ReplicaHitSpawnShot(spawn, "far", i)')) 'driver fires both buckets through the real bank'
Check ($driver.Contains('bucket = replica ? ReplicaHitBucketOf(worldId) : "-"') -and $driver.Contains('row.enabled = projectile.enabled') -and $driver.Contains('row.specRigidbodyEnabled = projectile.specRigidbody != null && projectile.specRigidbody.enabled')) 'hit rows carry bucket and component state'
Check ($driver.Contains('evidence["nearHitEvents"]') -and $driver.Contains('evidence["farHitEvents"]') -and $driver.Contains('evidence["hitProjectileDisabledEvents"]')) 'evidence exposes near/far hit counts and switch state'
Check ($driver.Contains('InstanceCheck(ReplicaHitBucketHitCount("near") >= 1') -and -not $driver.Contains('InstanceCheck(ReplicaHitBucketHitCount("far")')) 'near bucket is judged, far bucket is not'
Check ($driver.Contains('Log("REPLICA-HIT checks role="')) 'behaviour failures no longer abort the window'

$wrapper=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'test_replica_hit_native.ps1') -Raw
Check ($wrapper.Contains("ETGM_RECORDER_MODE='heavy'")) 'wrapper selects heavy recorder'
Check ($wrapper.Contains("ETGM_ALLOC_HOOKS='1'")) 'wrapper enables gap ring hooks'
Check ($wrapper.Contains("ETGM_FIXTURE_HEALTH_NO_REFILL='1'")) 'wrapper keeps fixture health from refilling'
Check ($wrapper.Contains("ETGM_FIXTURE_HEALTH='100'")) 'wrapper declares fixture health value'
Check ($wrapper.Contains("'-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived'")) 'wrapper live authorization'
Check ($wrapper.Contains("ValidateSet('baseline','enabled-false')") -and $wrapper.Contains('[string]$Candidate=''baseline''')) 'wrapper exposes the candidate arm'
Check ($wrapper.Contains('if($Candidate -eq ''enabled-false''){ $arguments += ''-ReplicaNoProjectileClient'' }')) 'wrapper passes the candidate switch only for enabled-false'
Check ($wrapper.Contains('Remove-Item Env:ETGM_REPLICA_NO_PROJECTILE')) 'wrapper clears caller-side switch leakage'
Check ($wrapper.Contains('nearCreated') -and $wrapper.Contains('-Arm $Candidate')) 'wrapper checks the near volley and defers the verdict to the receipt'

$receipt=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'test_replica_hit_receipt.ps1') -Raw
Check ($receipt.Contains('REPLICA-HIT-CROSS-ARM')) 'receipt has the cross-arm verdict'
Check ($receipt.Contains("ValidateSet('baseline','enabled-false')")) 'receipt judges the same two arms'
Check ($receipt.Contains('REPLICA-AUDIT noProjectile=1 noAnimator=0 noRender=0 noRigidbody=0 applied to a client replica')) 'receipt reads the switch-effectiveness line'
Check ($receipt.Contains('hit-regression, enabled=false') -and $receipt.Contains('UNVERIFIABLE')) 'receipt encodes the three-state rule'
Check ($receipt.Contains('nearHitEvents') -and $receipt.Contains('hitIdsInRemote')) 'receipt judges near hits and remote ids'
Check ($receipt.Contains('farHitEvents') -and $receipt.Contains('coverage only')) 'receipt keeps the far bucket as coverage'

if($failures.Count -gt 0){
    throw ("Replica-hit options failed: " + ($failures -join '; '))
}
Write-Output ("REPLICA-HIT-OPTIONS PASS checks=" + $checks)
