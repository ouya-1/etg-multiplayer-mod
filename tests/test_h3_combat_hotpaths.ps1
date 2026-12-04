#requires -Version 7.0
param([string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon')
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $GameRoot 'BepInEx/core/Mono.Cecil.dll')
$project = Split-Path -Parent $PSScriptRoot
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameRoot 'EtG_Data/Managed/Assembly-CSharp.dll'))
$product = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $project 'build/EtgMultiplayerMod.dll'))
try {
    $knockback = @($game.MainModule.Types | Where-Object Name -eq 'KnockbackDoer')[0]
    $overloads = @($knockback.Methods | Where-Object Name -eq 'ApplySourcedKnockback')
    if ($overloads.Count -ne 3 -or @($overloads | Where-Object { $_.ReturnType.Name -ne 'ActiveKnockbackData' }).Count) { throw 'Unexpected sourced knockback native ABI.' }
    $shadow = Get-Content (Join-Path $project 'src/EtgMultiplayerShadowPlayer.cs') -Raw
    if ($shadow -notmatch 'kbMethods\[i\]\.Name == "ApplySourcedKnockback"\s*&& kbMethods\[i\]\.ReturnType == typeof\(ActiveKnockbackData\)') { throw 'Sourced overload installer missing.' }
    $nativeReflect = @(@($game.MainModule.Types | Where-Object Name -eq 'PassiveReflectItem')[0].Methods | Where-Object Name -eq 'ReflectBullet')[0]
    $ownerReads = 0
    for ($index = 1; $index -lt $nativeReflect.Body.Instructions.Count; $index++) {
        $instruction = $nativeReflect.Body.Instructions[$index]
        if ($instruction.Operand -is [Mono.Cecil.MethodReference] -and $instruction.Operand.Name -eq 'get_specRigidbody' -and
            $nativeReflect.Body.Instructions[$index - 1].OpCode.Name -eq 'ldarg.2') { $ownerReads++ }
    }
    if ($ownerReads -ne 1) { throw 'Native null-owner getter edge missing or ambiguous.' }
    $silencer = $game.MainModule.Types | Where-Object Name -eq 'SilencerInstance'
    $range = $silencer.Methods | Where-Object Name -eq 'DestroyBulletsInRange'
    foreach ($edge in 'get_ImmuneToBlanks','ReflectBullet','DieInAir') {
        if (@($range.Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq $edge }).Count -ne 1) {
            throw "Unexpected native blank selection or effect edge: $edge"
        }
    }
    $iterator = $silencer.NestedTypes | Where-Object Name -like '<HandleSilence>*'
    $move = $iterator.Methods | Where-Object Name -eq 'MoveNext'
    if (@($move.Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.FullName -eq $range.FullName }).Count -ne 2) {
        throw 'Expected expansion and sustained native blank sweeps.'
    }
    $projectile = $game.MainModule.Types | Where-Object Name -eq 'Projectile'
    foreach ($methodName in 'OnDestroy','Cleanup') {
        $exitPath = $projectile.Methods | Where-Object Name -eq $methodName
        if (@($exitPath.Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.DeclaringType.Name -eq 'StaticReferenceManager' -and $_.Operand.Name -eq 'RemoveProjectile' }).Count -ne 1) {
            throw "Missing native projectile deregistration: $methodName"
        }
    }
    $plugin = @($product.MainModule.Types | Where-Object Name -eq 'EtgMultiplayerPlugin')[0]
    foreach ($name in @('ShadowSourcedKnockbackPrefix','BlankAmmoFraction','BlankReflectionShooter','BlankReflectionPrefix','RetireHostProjectileReflection','BlankSkipsProjectile','ReflectBlankProjectile','ForgetBlankReflection')) {
        $methods = @($plugin.Methods | Where-Object Name -eq $name)
        if (-not $methods.Count) { throw "Missing method $name" }
        foreach ($method in $methods) {
            foreach ($instruction in $method.Body.Instructions) {
                if ($instruction.OpCode.Name -in @('box','newobj','newarr') -or
                    ($instruction.Operand -is [Mono.Cecil.MethodReference] -and
                    $instruction.Operand.DeclaringType.Namespace -match '^System\.(Linq|Reflection)')) {
                    throw "Allocation/reflection/LINQ in $name : $instruction"
                }
            }
        }
    }
    Write-Output 'H3_COMBAT_CECIL PASS native-overloads=3 owner-getter=1 blank-sweeps=2 deregistration-paths=2 no-newobj-box-LINQ-reflection-methods=9; first registration can grow the set; destruction helper unsubscription creates one delegate per unsettled retirement'
} finally { $product.Dispose(); $game.Dispose() }
