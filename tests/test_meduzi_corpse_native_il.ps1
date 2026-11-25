#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameAssembly,
    [Parameter(Mandatory)][string]$CecilPath,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or
    -not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $output)) { throw 'OUTPUT_MUST_BE_FRESH_ABSOLUTE_TEMP' }
$ancestorPath = [IO.Path]::GetDirectoryName($output)
while ($ancestorPath) {
    if ((Get-Item -LiteralPath $ancestorPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "REPARSE_ANCESTOR: $ancestorPath"
    }
    $ancestorPath = [IO.Path]::GetDirectoryName($ancestorPath)
}
$null = New-Item -ItemType Directory -Path $output
Add-Type -Path $CecilPath
$module = [Mono.Cecil.ModuleDefinition]::ReadModule($GameAssembly)
$results = [Collections.Generic.List[object]]::new()
function Check([bool]$Condition, [string]$Name) {
    $results.Add([ordered]@{ name = $Name; passed = $Condition })
    if (-not $Condition) { throw "NATIVE_IL_MISMATCH: $Name" }
    "PASS $Name"
}
function Method([object]$Type, [string]$Name) {
    $methods = @($Type.Methods | Where-Object { $_.Name -ceq $Name })
    if ($methods.Count -ne 1) { throw "NATIVE_METHOD_COUNT: $($Type.FullName).$Name $($methods.Count)" }
    return $methods[0]
}
try {
    $controller = $module.GetType('MeduziDeathController')
    $collision = Method $controller 'OnRigidbodyCollision'
    $collisionCode = @($collision.Body.Instructions)
    $projectile = @($collisionCode | Where-Object { $_.Operand -and $_.Operand.ToString() -like '*::get_projectile()*' })
    $shatter = @($collisionCode | Where-Object { $_.Operand -and $_.Operand.ToString() -like '*MeduziDeathController::Shatter()*' })
    $skip = @($collisionCode | Where-Object { $_.OpCode.Name -like 'brfalse*' })
    Check ($projectile.Count -eq 1 -and $shatter.Count -eq 1 -and $skip.Count -eq 1 -and
        $projectile[0].Offset -lt $skip[0].Offset -and $skip[0].Offset -lt $shatter[0].Offset -and
        $skip[0].Operand.Offset -gt $shatter[0].Offset) 'real projectile gates corpse collision Shatter'

    $deathIterator = @($controller.NestedTypes | Where-Object { $_.Name -like '<HandlePostDeathExplosionCR>*' })[0]
    $death = Method $deathIterator 'MoveNext'
    $deathCode = @($death.Body.Instructions)
    $deathText = ($deathCode | ForEach-Object { $_.ToString() }) -join "`n"
    Check ($deathText.Contains('AIAnimator::IsPlaying(System.String)') -and
        $deathText.Contains('HealthHaver::persistsOnDeath') -and
        $deathText.Contains('HealthHaver::DeathAnimationComplete') -and
        -not $deathText.Contains('MeduziDeathController::Shatter')) 'native death leaves corpse without a Shatter timer'
    $destroyActor = @($deathCode | Where-Object { $_.Operand -and $_.Operand.ToString() -like '*::Destroy(UnityEngine.Object)*' })
    $collide = @($deathCode | Where-Object { $_.Operand -and $_.Operand.ToString() -like '*SpeculativeRigidbody::CollideWithOthers*' })
    Check ($destroyActor.Count -eq 3 -and $collide.Count -eq 1 -and
        $deathCode[[Array]::IndexOf($deathCode, $destroyActor[0]) - 1].Operand.Name -eq 'get_aiActor' -and
        $destroyActor[2].Offset -lt $collide[0].Offset) 'AIActor health and behavior removed before corpse collision phase'

    $nativeShatter = Method $controller 'Shatter'
    $shatterText = ($nativeShatter.Body.Instructions | ForEach-Object { $_.ToString() }) -join "`n"
    Check ($shatterText.Contains('ldstr "burst"') -and $shatterText.Contains('tk2dSpriteAnimator::PlayAndDestroyObject') -and
        $shatterText.Contains('System.Delegate::Remove') -and -not $shatterText.Contains('HealthHaver::')) 'native Shatter only changes presentation and disables corpse collisions'

    $callers = [Collections.Generic.List[string]]::new()
    foreach ($type in $module.GetTypes()) {
        foreach ($method in $type.Methods) {
            if (-not $method.HasBody) { continue }
            foreach ($instruction in $method.Body.Instructions) {
                if ($instruction.Operand -and $instruction.Operand.ToString() -like '*MeduziDeathController::Shatter()*') {
                    $callers.Add($type.FullName + '::' + $method.Name)
                }
            }
        }
    }
    Check ($callers.Count -eq 2 -and $callers.Contains('MeduziDeathController::OnRigidbodyCollision') -and
        @($callers | Where-Object { $_ -like 'RewardPedestal/<SpawnBehavior_CR>*::MoveNext' }).Count -eq 1) 'all compiled native Shatter callers are projectile collision and reward overlap'
    $rewardIterator = @($module.GetType('RewardPedestal').NestedTypes | Where-Object { $_.Name -like '<SpawnBehavior_CR>*' })[0]
    $reward = Method $rewardIterator 'MoveNext'
    $rewardText = ($reward.Body.Instructions | ForEach-Object { $_.ToString() }) -join "`n"
    Check ($rewardText.IndexOf('PhysicsEngine::OverlapCast') -ge 0 -and
        $rewardText.IndexOf('PhysicsEngine::OverlapCast') -lt $rewardText.IndexOf('MeduziDeathController::Shatter')) 'reward pedestal calls Shatter after its actual overlap query'
    'MEDUZI-CORPSE-NATIVE-IL checks=' + $results.Count + ' failures=0'
} finally {
    $module.Dispose()
    [ordered]@{ checks = @($results.ToArray()); passiveReadOnly = $true; nativeExecution = $false; window = 'NOT_USED' } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
