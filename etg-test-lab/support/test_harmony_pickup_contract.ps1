#requires -Version 7.2
using namespace Mono.Cecil
using namespace Mono.Cecil.Cil
param(
    [Parameter(Mandatory)][string]$GameRoot,
    [string]$Product = (Join-Path $PSScriptRoot '../../build/EtgMultiplayerMod.dll')
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$checker = Join-Path $repo 'tools/check_harmony_contracts.ps1'
$managed = Join-Path $GameRoot 'EtG_Data/Managed'
$core = Join-Path $GameRoot 'BepInEx/core'
Add-Type -Path (Join-Path $core 'Mono.Cecil.dll')
$resolver = [DefaultAssemblyResolver]::new()
$resolver.AddSearchDirectory($managed)
$resolver.AddSearchDirectory($core)
$reader = [ReaderParameters]::new()
$reader.AssemblyResolver = $resolver
$candidate = (Resolve-Path -LiteralPath $Product).Path
$scratch = New-Item -ItemType Directory -Path (Join-Path $repo ('build/pickup-contract-' + [guid]::NewGuid().ToString('N')))
$copy = Join-Path $scratch.FullName 'EtgMultiplayerMod.dll'

function Test-PickupCase([string]$Name, [scriptblock]$Change, [bool]$Accept = $false) {
    $assembly = [AssemblyDefinition]::ReadAssembly($candidate, $reader)
    try {
        $plugin = $assembly.MainModule.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
        $installer = $plugin.Methods | Where-Object Name -eq 'InstallPickupHooks'
        $processor = $installer.Body.GetILProcessor()
        $instructions = $installer.Body.Instructions
        $lookup = $instructions | Where-Object { $_.OpCode -eq [OpCodes]::Ldstr -and $_.Operand -ceq 'Pickup' }
        $prefix = $instructions | Where-Object { $_.OpCode -eq [OpCodes]::Ldstr -and $_.Operand -ceq 'EquipmentPickupPrefix' }
        if (@($lookup).Count -ne 1 -or @($prefix).Count -ne 1) { throw 'Missing or ambiguous pickup fixture anchor' }
        $start = $prefix
        while ($start -and $start.OpCode -ne [OpCodes]::Ldarg_1) { $start = $start.Previous }
        $end = $prefix
        while ($end -and $end.OpCode -ne [OpCodes]::Pop) { $end = $end.Next }
        if (!$start -or !$end) { throw 'Missing pickup registration boundary' }
        $registration = @($instructions | Where-Object { $_.Offset -ge $start.Offset -and $_.Offset -le $end.Offset })
        & $Change
        $assembly.Write($copy)
    } finally { $assembly.Dispose() }
    $output = @(& (Join-Path $PSHOME 'pwsh.exe') -NoProfile -NonInteractive -File $checker `
        -ModDll $copy -ManagedDir $managed -BepInExCoreDir $core 2>&1)
    $exit = $LASTEXITCODE
    $errors = @($output -match '^\[ERROR\]')
    $audited = @($output -match '^\[AUDITED\]\[ContractUnresolved\].*::InstallPickupHooks\(.*::EquipmentPickupPrefix\(')
    if ($Accept) {
        if ($exit -ne 0 -or $audited.Count -ne 1) { throw "${Name}: expected one audited pickup, exit=$exit $errors" }
    } elseif ($exit -ne 1 -or $audited.Count -ne 0 -or !($errors -match '^\[ERROR\]\[AuditedBaselineMismatch\].*::InstallPickupHooks\(')) {
        throw "${Name}: expected pickup contract failure, exit=$exit $errors"
    }
    "PASS $Name"
}

try {
    Test-PickupCase 'unrelated installer edit and shifted offsets' {
        $processor.InsertBefore($instructions[0], [Instruction]::Create([OpCodes]::Nop))
    } $true
    Test-PickupCase 'changed equipment family' {
        $family = $instructions | Where-Object { $_.OpCode -eq [OpCodes]::Ldtoken -and $_.Operand.FullName -eq 'SimplePuzzleItem' }
        $family.Operand = $assembly.MainModule.GetTypeReferences() | Where-Object FullName -eq 'Gun'
    }
    Test-PickupCase 'inverted abstract exclusion' {
        $guard = $instructions | Where-Object { $_.Operand -is [MethodReference] -and $_.Operand.Name -eq 'get_IsAbstract' }
        $guard.Next.OpCode = [OpCodes]::Brfalse_S
    }
    Test-PickupCase 'wrong target name' { $lookup.Operand = 'Drop' }
    Test-PickupCase 'removed DeclaredOnly' { $lookup.Next.Next.OpCode = [OpCodes]::Ldc_I4_0 }
    Test-PickupCase 'wrong target parameter' {
        $parameter = $instructions | Where-Object { $_.Offset -gt $lookup.Offset -and $_.Offset -lt $prefix.Offset -and $_.OpCode -eq [OpCodes]::Ldtoken }
        $parameter.Operand = $assembly.MainModule.GetTypeReferences() | Where-Object FullName -eq 'Gun'
    }
    Test-PickupCase 'wrong prefix argument binding' {
        $handler = $plugin.Methods | Where-Object Name -eq 'EquipmentPickupPrefix'
        $handler.Parameters[1].Name = '__1'
    }
    Test-PickupCase 'wrong prefix return type' {
        $handler = $plugin.Methods | Where-Object Name -eq 'EquipmentPickupPrefix'
        $handler.ReturnType = $assembly.MainModule.TypeSystem.Int32
    }
    Test-PickupCase 'postfix instead of prefix' {
        $processor.InsertBefore($prefix.Previous, [Instruction]::Create([OpCodes]::Ldnull))
        $processor.Remove($prefix.Next.Next.Next)
    }
    Test-PickupCase 'missing registration' {
        foreach ($source in $registration) { $processor.Remove($source) }
    }
    Test-PickupCase 'duplicate registration' {
        foreach ($source in $registration) {
            $clone = [Instruction]::Create([OpCodes]::Nop)
            $clone.OpCode = $source.OpCode
            $clone.Operand = $source.Operand
            $processor.InsertBefore($start, $clone)
        }
    }
} finally {
    $resolver.Dispose()
    if (Test-Path -LiteralPath $copy) { Remove-Item -LiteralPath $copy }
    [IO.Directory]::Delete($scratch.FullName, $false)
}
