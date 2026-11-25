#requires -Version 7.0
param([Parameter(Mandatory)][string]$GameRoot, [Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r10-enemy-vfx-il-'
Add-Type -LiteralPath (Join-Path $GameRoot 'BepInEx/core/Mono.Cecil.dll')
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameRoot 'EtG_Data/Managed/Assembly-CSharp.dll'))
$checks = [Collections.Generic.List[object]]::new()
function Check([bool]$Condition, [string]$Name) {
    $checks.Add([ordered]@{ name = $Name; passed = $Condition })
}
function Get-Calls($Method, [string]$DeclaringType, [string]$Name) {
    @($Method.Body.Instructions | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.DeclaringType.Name -eq $DeclaringType -and $_.Operand.Name -eq $Name
    })
}
try {
    $pool = $assembly.MainModule.Types | Where-Object FullName -eq 'PathologicalGames.PrefabPool'
    $despawn = $pool.Methods | Where-Object { $_.Name -eq 'DespawnInstance' -and $_.Parameters.Count -eq 2 }
    $broadcast = Get-Calls $despawn 'GameObject' 'BroadcastMessage'
    $deactivate = Get-Calls $despawn 'PoolManagerUtils' 'SetActive'
    Check ($broadcast.Count -eq 1 -and $deactivate.Count -eq 1 -and $broadcast[0].Offset -lt $deactivate[0].Offset) 'native return sends callbacks before deactivation'
    Check (@($despawn.Body.Instructions | Where-Object { $_.Operand -ceq 'OnDespawned' }).Count -eq 1) 'native callback name OnDespawned'
    $spawn = $pool.Methods | Where-Object { $_.Name -eq 'SpawnInstance' -and $_.Parameters.Count -eq 2 }
    Check ((Get-Calls $spawn 'PrefabPool' 'SpawnNew').Count -eq 2) 'native allocation reserved for no parked instance'
    Check ((Get-Calls $spawn 'PoolManagerUtils' 'SetActive').Count -eq 1) 'native reuse reactivates parked object'
    Check (@($spawn.Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.FieldReference] -and $_.Operand.Name -eq '_despawned' }).Count -ge 3) 'native spawn consumes despawned collection'
    $complex = $assembly.MainModule.Types | Where-Object Name -eq 'VFXComplex'
    Check (@($complex.Fields | Where-Object { $_.Name -eq 'm_spawnedObjects' -and $_.FieldType.FullName -eq 'System.Collections.Generic.List`1<UnityEngine.GameObject>' }).Count -eq 1) 'actual VFXComplex reference field matches candidate API'
    $prune = $complex.Methods | Where-Object Name -eq 'RemoveDespawnedVfx'
    Check ((Get-Calls $prune 'GameObject' 'get_activeSelf').Count -eq 1) 'native pruning observes current activeSelf'
    $destroy = $complex.Methods | Where-Object Name -eq 'DestroyAll'
    Check ((Get-Calls $destroy 'SpawnManager' 'Despawn').Count -eq 1) 'native DestroyAll returns recorded objects'
    $killer = $assembly.MainModule.Types | Where-Object Name -eq 'SpriteAnimatorKiller'
    $finish = $killer.Methods | Where-Object Name -eq 'FinishDeath'
    Check ((Get-Calls $finish 'SpawnManager' 'Despawn').Count -eq 1) 'native animation killer returns effect to pool'
    $arc = $assembly.MainModule.Types | Where-Object Name -eq 'BulletArcLightningController'
    Check (@($arc.Methods | Where-Object { $_.Name -eq 'OnDespawned' -and $_.Parameters.Count -eq 0 }).Count -eq 1) 'existing native pooled component uses parameterless OnDespawned'
    $clip = $assembly.MainModule.Types | Where-Object Name -eq 'tk2dSpriteAnimationClip'
    $wrapMode = $clip.NestedTypes | Where-Object Name -eq 'WrapMode'
    Check (@($wrapMode.Fields | Where-Object { $_.Name -eq 'Once' -and $_.Constant -eq 2 }).Count -eq 1) 'resource wrapMode 2 is native Once'
    $animator = $assembly.MainModule.Types | Where-Object Name -eq 'AIAnimator'
    $awake = $animator.Methods | Where-Object Name -eq 'Awake'
    Check ((Get-Calls $awake 'HealthHaver' 'add_OnPreDeath').Count -eq 1) 'native AIAnimator Awake registers pre-death cleanup'
    $preDeath = $animator.Methods | Where-Object Name -eq 'OnPreDeath'
    Check ((Get-Calls $preDeath 'VFXPool' 'DestroyAll').Count -eq 1) 'native pre-death cleanup clears named VFX pools'
} finally {
    $assembly.Dispose()
    Remove-OfflineFixtureScratch $run
}
$failed = @($checks | Where-Object { -not $_.passed })
[ordered]@{ checks = @($checks); failed = $failed.Count; readOnly = $true; gameExecution = $false } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8NoBOM
Write-Output "ENEMY_VFX_NATIVE_IL checks=$($checks.Count) failures=$($failed.Count)"
if ($failed.Count) { $failed | ConvertTo-Json; throw 'Native VFX pool IL mismatch' }
