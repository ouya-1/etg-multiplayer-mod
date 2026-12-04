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
    $plugin = $candidate.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    $oldPlugin = $previous.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    foreach ($name in 'IsCompleteEnvironmentStateSlice', 'IsCompleteCustomChestSlice', 'HandleHeartStoragePacket', 'TickSteamInboundHandshakeTimeout') {
        $method = @($plugin.Methods | Where-Object Name -eq $name)
        if ($method.Count -ne 1) { throw "Expected one method: $name" }
        $oldMethod = @($oldPlugin.Methods | Where-Object Name -eq $name)
        $oldCalls = if ($oldMethod.Count -eq 1) { @(Get-HotCalls $oldMethod[0]) } else { @() }
        $newCalls = @(Get-HotCalls $method[0])
        foreach ($group in @($newCalls | Group-Object)) {
            $priorCount = @($oldCalls | Where-Object { $_ -ceq $group.Name }).Count
            if ($group.Count -gt $priorCount) { throw "New reflection/LINQ/boxing in $name : $($group.Name)" }
        }
        if ($name -like 'IsComplete*' -or $name -eq 'TickSteamInboundHandshakeTimeout') {
            $allocations = @($method[0].Body.Instructions | Where-Object { $_.OpCode.Code -in 'Newarr', 'Newobj', 'Box' })
            if ($allocations.Count) { throw "Allocation instruction in $name" }
        }
        Write-Output "PASS Cecil $name no new reflection/LINQ/boxing"
    }
} finally {
    $candidate.Dispose()
    $previous.Dispose()
}
