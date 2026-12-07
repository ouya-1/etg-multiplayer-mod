#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$GameRoot,
    [string]$Product = (Join-Path (Split-Path -Parent $PSScriptRoot) 'build/EtgMultiplayerMod.dll'),
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$CsvPath,
    [string]$Baseline,
    [switch]$ReportOnly,
    [switch]$RequireStrict
)
$ErrorActionPreference = 'Stop'
foreach ($file in 'BepInEx/core/BepInEx.dll','BepInEx/core/0Harmony.dll','BepInEx/core/Mono.Cecil.dll') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $GameRoot $file))
}
Get-ChildItem -LiteralPath (Join-Path $GameRoot 'EtG_Data/Managed') -File |
    Where-Object Name -match '^(UnityEngine(\..+)?|Assembly-CSharp(-firstpass)?|PlayMaker)\.dll$' |
    ForEach-Object { [void][Reflection.Assembly]::LoadFrom($_.FullName) }
function Import-OfflineValidator([string]$Path, [string]$ContextName) {
    $resolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
    $resolver.AddSearchDirectory((Join-Path $GameRoot 'EtG_Data/Managed'))
    $resolver.AddSearchDirectory((Join-Path $GameRoot 'BepInEx/core'))
    $reader = [Mono.Cecil.ReaderParameters]::new()
    $reader.AssemblyResolver = $resolver
    $image = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $Path).Path, $reader)
    $stream = [IO.MemoryStream]::new()
    try {
        $plugin = $image.MainModule.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
        $initializer = $plugin.Methods | Where-Object Name -eq '.cctor'
        $initializer.Body = [Mono.Cecil.Cil.MethodBody]::new($initializer)
        $initializer.Body.GetILProcessor().Emit([Mono.Cecil.Cil.OpCodes]::Ret)
        $image.Write($stream)
        $stream.Position = 0
        $context = [Runtime.Loader.AssemblyLoadContext]::new($ContextName, $true)
        $context.LoadFromStream($stream)
    } finally {
        $stream.Dispose()
        $image.Dispose()
        $resolver.Dispose()
    }
}
$assembly = Import-OfflineValidator $Product 'world-range-candidate'
$world = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerWorld.cs'))
$start = $world.IndexOf('private static bool IsWorldPayload(byte type)', [StringComparison]::Ordinal)
$end = $world.IndexOf('private static bool IsRunPayload(byte type)', [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -le $start) { throw 'Cannot locate world labels in the source tree' }
$labels = @('MsgPlayerState') + @([regex]::Matches($world.Substring($start, $end - $start), '\btype\s*==\s*([\w.]+)') |
    ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
$labels += @('MsgHeartbeat','MsgHello','MsgFloorDescriptor','MsgFloorReady','MsgRecoveryHandshake','MsgCheckpoint','MsgWorldEnvelope',
    'MsgSlotAssign','MsgIdentity','MsgRoster','MsgReject','MsgLeaveSession','MsgRestartFoyer','MsgLobbyReady','MsgLobbyState',
    'MsgLobbyAck','MsgLobbyName','MsgLobbyFoyerReady','MsgLobbyGameplayBegin','MsgLobbyKick','MsgFoyerShortcutSync')
$mod = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerMod.cs'))
$legacyMethod = [regex]::Match($mod, '(?ms)^ {8}private static bool IsCompletePacket\(byte\[\] data\).*?^ {8}\}\r?$')
$legacyLabels = @([regex]::Matches($legacyMethod.Value, '(?m)^ {16}case\s+([\w.]+)\s*:') |
    ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
Add-Type -Path (Join-Path $PSScriptRoot 'WorldRangeCoverage2096Tests.cs')
$rows = [WorldRangeCoverage2096Tests]::Census($assembly, $labels, $legacyLabels, $RequireStrict.IsPresent)
if ($CsvPath) { $rows | Export-Csv -LiteralPath $CsvPath -NoTypeInformation -Encoding utf8 }
else { $rows | ConvertTo-Csv -NoTypeInformation | Write-Output }
$worldRows = @($rows | Where-Object Listed)
$uncovered = @($worldRows | Where-Object Claim -ne range)
$errors = @($rows | Where-Object Error)
$batchOnly = @($rows | Where-Object { $_.BatchChild -and !$_.Listed })
foreach ($group in $worldRows | Group-Object Group) {
    $open = @($group.Group | Where-Object Claim -ne range)
    Write-Host ('{0}: listed={1} open={2} {3}' -f $group.Name, $group.Count, $open.Count, ($open.Opcode -join ' '))
}
Write-Host ('WORLD-RANGE listed={0} uncovered={1} probeErrors={2} batchOnly={3}' -f $worldRows.Count, $uncovered.Count, $errors.Count, $batchOnly.Count)
if ($errors.Count -ne 0) { throw "World scope or range probe errors: $($errors.Opcode -join ' ')" }
if ($Baseline) {
    $old = Import-OfflineValidator $Baseline 'world-range-baseline'
    [WorldRangeCoverage2096Tests]::Compare($assembly, $old, $rows, $RequireStrict.IsPresent)
}
if (!$ReportOnly -and $uncovered.Count -ne 0) { throw 'World range coverage incomplete' }
