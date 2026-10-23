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
Check (@($record.native_acceptance).Count -ge 5) 'native acceptance present'
Check ($record.performance_status -ceq 'not_run') 'performance not claimed'

$runner=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'run_real_play_probe.ps1') -Raw
Check (([regex]::Matches($runner,'replica-hit-regression')).Count -ge 3) 'runner instance whitelists'
Check ($runner.Contains("'RealPlayReplicaHitInstance.cs',")) 'runner source manifest'
Check ($runner -match [regex]::Escape('(Join-Path $inputs ''RealPlayReplicaHitInstance.cs'')')) 'runner compile manifest'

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

$wrapper=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'test_replica_hit_native.ps1') -Raw
Check ($wrapper.Contains("ETGM_RECORDER_MODE='heavy'")) 'wrapper selects heavy recorder'
Check ($wrapper.Contains("ETGM_ALLOC_HOOKS='1'")) 'wrapper enables gap ring hooks'
Check ($wrapper.Contains("ETGM_FIXTURE_HEALTH_ONESHOT='1'")) 'wrapper one-shot fixture health'
Check ($wrapper.Contains("ETGM_FIXTURE_HEALTH='1000'")) 'wrapper declares fixture health value'
Check ($wrapper.Contains("'-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived'")) 'wrapper live authorization'
Check ($wrapper -match 'remoteHitEvents' -and $wrapper -match 'damageObserved' -and $wrapper -match 'healthAfter') 'wrapper judges damage events'

if($failures.Count -gt 0){
    throw ("Replica-hit options failed: " + ($failures -join '; '))
}
Write-Output ("REPLICA-HIT-OPTIONS PASS checks=" + $checks)
