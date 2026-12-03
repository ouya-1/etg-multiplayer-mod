#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$BaselineProduct,
    [string]$Product = (Join-Path $PSScriptRoot '../build/EtgMultiplayerMod.dll'),
    [string]$GameDirectory = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $GameDirectory 'BepInEx/core/Mono.Cecil.dll')
$sets = [ordered]@{
    definitions = @('ResolveGoopDefinition', 'GoopDefinitionByIndex', 'HandleGoopDefinitions',
        'GoopDefinitionFingerprint', 'MixGoopDefinition', 'MixGoopEffect', 'RefreshGoopDefinitionCatalog',
        'IndexGoopCatalogEntry', 'TickGoopDefinitionCatalog', 'VerifyGoopDefinitionForFrame')
    receive = @('HandleGoopOps', 'DrainReceivedGoopOps', 'ApplyGoopOp', 'TickGoop')
    decode = @('TryReadOps', 'TryReadOpsInto')
    capture = @('GoopAddPositionPrefix', 'GoopAddPositionPostfix', 'GoopObserveAddCreation',
        'GoopObserveAddRefresh', 'Prefix', 'Postfix', 'Finalizer')
}
function Read-Costs($path, $candidate) {
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $path).Path)
    try {
        $plugin = $assembly.MainModule.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
        $wire = $assembly.MainModule.GetType('EtgMultiplayer.GoopWire')
        $scope = $plugin.NestedTypes | Where-Object Name -ceq GoopAddPositionScope
        $counts = @{}
        foreach ($key in $sets.Keys) {
            foreach ($name in $sets[$key]) {
                if (!$candidate -and $name -in 'DrainReceivedGoopOps','TryReadOpsInto','RefreshGoopDefinitionCatalog',
                    'IndexGoopCatalogEntry','TickGoopDefinitionCatalog','VerifyGoopDefinitionForFrame') { continue }
                $type = if ($key -eq 'decode') { $wire } elseif ($name -in 'Prefix','Postfix','Finalizer') { $scope } else { $plugin }
                $methods = @($type.Methods | Where-Object { $_.Name -ceq $name -and $_.HasBody })
                if ($methods.Count -ne 1) { throw "Expected one body: $key/$name ($path)" }
                foreach ($ins in $methods[0].Body.Instructions) {
                    $operand = $ins.Operand
                    if ($ins.OpCode.Name -eq 'box') { $cost = 'box:' + $operand.FullName }
                    elseif ($operand -is [Mono.Cecil.MethodReference] -and
                        ($operand.DeclaringType.FullName -like 'System.Reflection.*' -or
                        $operand.DeclaringType.FullName -eq 'HarmonyLib.AccessTools' -or
                        ($operand.DeclaringType.FullName -eq 'System.Type' -and $operand.Name -match '^Get(Field|Property|Method|Member|NestedType)'))) {
                        $cost = 'reflect:' + $operand.FullName
                    } else { continue }
                    $counts["$key/$cost"]++
                }
            }
        }
        return $counts
    } finally { $assembly.Dispose() }
}
$before = Read-Costs $BaselineProduct $false
$after = Read-Costs $Product $true
foreach ($cost in @($after.Keys | Sort-Object)) {
    if ($after[$cost] -gt [int]$before[$cost]) { throw "$cost increased: $($before[$cost]) -> $($after[$cost])" }
}
foreach ($key in $sets.Keys) {
    $boxes = ($after.Keys | Where-Object { $_ -like "$key/box:*" } | ForEach-Object { $after[$_] } | Measure-Object -Sum).Sum
    $reflect = ($after.Keys | Where-Object { $_ -like "$key/reflect:*" } | ForEach-Object { $after[$_] } | Measure-Object -Sum).Sum
    Write-Output ("{0} methods={1} box={2} reflect={3} added=0" -f $key,$sets[$key].Count,[int]$boxes,[int]$reflect)
}
