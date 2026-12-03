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
    $plugin = @($product.MainModule.Types | Where-Object Name -eq 'EtgMultiplayerPlugin')[0]
    foreach ($name in @('ShadowSourcedKnockbackPrefix','BlankAmmoFraction','BlankReflectionShooter','BlankReflectionPrefix','RetireHostProjectileReflection')) {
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
    Write-Output 'H3_COMBAT_CECIL PASS native-overloads=3 owner-getter=1 allocation-free-methods=6; destruction helper unsubscription creates one delegate per unsettled retirement'
} finally { $product.Dispose(); $game.Dispose() }
