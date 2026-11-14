param(
    [Parameter(Mandatory)][string]$GameAssembly,
    [Parameter(Mandatory)][string]$CecilAssembly
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
Add-Type -Path (Resolve-Path -LiteralPath $CecilAssembly).Path
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $GameAssembly).Path)
$checks = 0
function Check([bool]$condition, [string]$name) {
    if (-not $condition) { throw "FAIL $name" }
    $script:checks++
    Write-Output "PASS $name"
}
try {
    $chest = $assembly.MainModule.Types | Where-Object Name -CEQ 'Chest'
    $initialize = $chest.Methods | Where-Object Name -CEQ 'Initialize'
    $instructions = @($initialize.Body.Instructions)
    $randomCalls = @($instructions | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.FullName -ceq 'System.Single UnityEngine.Random::get_value()'
    })
    Check ($randomCalls.Count -gt 0) 'native chest initialization has random special selection'
    $randomOffset = $randomCalls[0].Offset
    $physics = @($instructions | Where-Object {
        $_.Offset -lt $randomOffset -and $_.Operand -is [Mono.Cecil.MethodReference] -and
        $_.Operand.DeclaringType.Name -ceq 'SpeculativeRigidbody' -and $_.Operand.Name -ceq 'Initialize'
    })
    Check ($physics.Count -eq 1) 'native physical initialization precedes intercepted random tail'
    $occupancy = @($instructions | Where-Object {
        $_.Offset -lt $randomOffset -and $_.Operand -is [Mono.Cecil.FieldReference] -and $_.Operand.Name -ceq 'isOccupied'
    })
    Check ($occupancy.Count -gt 0) 'native occupancy writes precede intercepted random tail'
    foreach ($name in @('BecomeRainbowChest', 'BecomeGlitchChest', 'MaybeBecomeMimic')) {
        $calls = @($instructions | Where-Object {
            $_.Offset -gt $randomOffset -and $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -ceq $name
        })
        Check ($calls.Count -eq 1) "native $name lies in intercepted tail"
    }
    $returns = @($instructions | Where-Object { $_.OpCode.Code -eq [Mono.Cecil.Cil.Code]::Ret })
    Check ($returns.Count -eq 1 -and $returns[0] -eq $instructions[-1]) 'native Initialize has one final return target'
    $iterator = $chest.NestedTypes | Where-Object { $_.Name.StartsWith('<SpawnBehavior_CR>') }
    $move = $iterator.Methods | Where-Object Name -CEQ 'MoveNext'
    $initializeCall = @($move.Body.Instructions | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.DeclaringType.Name -ceq 'Chest' -and $_.Operand.Name -ceq 'Initialize'
    })
    $firstYield = $move.Body.Instructions | Where-Object {
        $_.OpCode.Code -eq [Mono.Cecil.Cil.Code]::Stfld -and $_.Operand.Name -match 'current|Current'
    } | Select-Object -First 1
    Check ($initializeCall.Count -eq 1 -and $initializeCall[0].Offset -lt $firstYield.Offset) 'native special result is determined before first spawn yield'
    $spawn = @($chest.Methods | Where-Object {
        $_.Name -ceq 'Spawn' -and $_.Parameters.Count -eq 4 -and $_.Parameters[1].ParameterType.FullName -ceq 'UnityEngine.Vector3'
    })
    Check ($spawn.Count -eq 1 -and $spawn[0].Parameters[0].Name -ceq 'chestPrefab') 'native prefab capture overload and Harmony parameter match'
    foreach ($name in @('m_isMimic', 'm_isGlitchChest')) {
        Check (@($chest.Fields | Where-Object { $_.Name -ceq $name -and $_.FieldType.FullName -ceq 'System.Boolean' }).Count -eq 1) "native $name exists"
    }
    Check (@($chest.Methods | Where-Object { $_.Name -ceq 'MimicIdleAnimCR' -and $_.ReturnType.FullName -ceq 'System.Collections.IEnumerator' }).Count -eq 1) 'native mimic presentation coroutine exists'
    $rewards = $assembly.MainModule.Types | Where-Object Name -CEQ 'RewardManager'
    foreach ($name in @('D_Chest', 'C_Chest', 'B_Chest', 'A_Chest', 'S_Chest', 'Rainbow_Chest', 'Synergy_Chest')) {
        Check (@($rewards.Fields | Where-Object { $_.Name -ceq $name -and $_.FieldType.Name -ceq 'Chest' }).Count -eq 1) "native prefab $name exists"
    }
    foreach ($name in @('SpawnTotallyRandomChest', 'SpawnRewardChestAt', 'SpawnRoomClearChestAt')) {
        $method = $rewards.Methods | Where-Object Name -CEQ $name
        Check (@($method.Body.Instructions | Where-Object {
            $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -ceq 'SpawnInternal'
        }).Count -eq 1) "native $name uses captured SpawnInternal path"
    }
    Write-Output "SHRINE_CHEST_NATIVE checks=$checks failures=0 nativeExecution=False"
}
finally { $assembly.Dispose() }
