#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameRoot,
    [Parameter(Mandatory)][string]$Baseline,
    [string]$Product = (Join-Path (Split-Path -Parent $PSScriptRoot) 'build/EtgMultiplayerMod.dll')
)
$ErrorActionPreference = 'Stop'
Add-Type -LiteralPath (Join-Path $GameRoot 'BepInEx/core/Mono.Cecil.dll')
$candidate = [Mono.Cecil.ModuleDefinition]::ReadModule((Resolve-Path -LiteralPath $Product).Path)
$previous = [Mono.Cecil.ModuleDefinition]::ReadModule((Resolve-Path -LiteralPath $Baseline).Path)
function Get-HotCalls($Method) {
    foreach ($instruction in $Method.Body.Instructions) {
        $operand = $instruction.Operand
        if ($instruction.OpCode.Code -eq 'Box' -or
            ($operand -is [Mono.Cecil.MethodReference] -and
                ($operand.DeclaringType.Namespace -in 'System.Reflection', 'System.Linq' -or
                    $operand.Name -in 'ToArray', 'GetType', 'GetMethod', 'GetField'))) {
            "$($instruction.OpCode.Code) $operand"
        }
    }
}
try {
    foreach ($spec in @(
        @{ Type='EtgMultiplayer.EtgMultiplayerPlugin'; Names=@('CreateRemoteProjectileCore', 'ApplyPreparedHide',
            'RestorePreparedHideColliders', 'RestorePreparedHideRenderers', 'ReturnPreparedHideState',
            'ReleaseNativeQuarantineObstacles', 'TickEnemyStatus', 'SendEnemyStatusPacket', 'WriteWeaponFooter',
            'BuildWeaponDescriptor', 'SendWeaponDescriptor') },
        @{ Type='EtgMultiplayer.NativeEnemyQuarantine'; Names=@('Suppress', 'LateUpdate', 'HideRenderers', 'OnTransformChildrenChanged') }
    )) {
        $type = $candidate.GetType($spec.Type)
        $oldType = $previous.GetType($spec.Type)
        foreach ($name in $spec.Names) {
            $method = @($type.Methods | Where-Object Name -eq $name)
            $oldMethod = @($oldType.Methods | Where-Object Name -eq $name)
            if ($method.Count -ne 1) { throw "Expected one method: $name" }
            $oldCalls = if ($oldMethod.Count -eq 1) { @(Get-HotCalls $oldMethod[0]) } else { @() }
            $calls = @(Get-HotCalls $method[0])
            foreach ($group in @($calls | Group-Object)) {
                if ($group.Count -gt @($oldCalls | Where-Object { $_ -ceq $group.Name }).Count) {
                    throw "New reflection/LINQ/boxing in $name : $($group.Name)"
                }
            }
            $allocations = @($method[0].Body.Instructions | Where-Object { $_.OpCode.Code -in 'Newarr', 'Newobj' })
            if ($name -in 'CreateRemoteProjectileCore', 'ApplyPreparedHide', 'TickEnemyStatus', 'SendEnemyStatusPacket',
                'WriteWeaponFooter', 'BuildWeaponDescriptor', 'SendWeaponDescriptor') {
                foreach ($instruction in $method[0].Body.Instructions) {
                    if ($instruction.Operand -is [Mono.Cecil.MethodReference] -and
                        $instruction.Operand.Name -eq 'GetComponentsInChildren' -and $instruction.Operand.Parameters.Count -ne 2) {
                        throw "Allocating subtree scan in $name"
                    }
                }
                if ($name -eq 'ApplyPreparedHide' -and @($allocations | Where-Object { $_.OpCode.Code -eq 'Newarr' }).Count) {
                    throw 'Prepared hide allocates component arrays'
                }
                $oldAllocations = @($oldMethod[0].Body.Instructions | Where-Object { $_.OpCode.Code -in 'Newarr', 'Newobj' })
                if ($allocations.Count -gt $oldAllocations.Count) { throw "Additional allocation instructions in $name" }
            } elseif ($allocations.Count) { throw "Allocation instruction in $name" }
            Write-Output "PASS Cecil $name allocation instructions=$($allocations.Count), no new reflection/LINQ/boxing"
        }
    }
    Write-Output 'BOUNDARY: Cold pool/list growth and preexisting status records/packets remain; steady zero bytes are executed by the offline fixtures. Existing obstacle reflection is unchanged.'
} finally {
    $candidate.Dispose()
    $previous.Dispose()
}
