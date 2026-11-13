#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory, [string]$GameDirectory)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Output directory must be fresh' }
$null = New-Item -ItemType Directory -Path $output
$source = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerChallengeRooms.cs'))
$start = $source.IndexOf('        private void TickNetworkChallengeRooms(float dt)', [StringComparison]::Ordinal)
$end = $source.IndexOf('        private void ClearNetworkChallengeRooms()', [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -le $start) { throw 'Actual driver method boundaries not found' }
$method = $source.Substring($start, $end - $start)
$session = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerSession.cs'))
$start = $session.IndexOf('        private void RemoveRemotePlayer(int slot)', [StringComparison]::Ordinal)
$end = $session.IndexOf('        private void ClearPeerState()', [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -le $start) { throw 'Actual remote removal method boundaries not found' }
$method += $session.Substring($start, $end - $start)
$extracted = Join-Path $output 'ActualChallengeRoomDriver.cs'
[IO.File]::WriteAllText($extracted, "using System; using System.Collections.Generic; using Dungeonator; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + $method + "`n}}")
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $output 'ChallengeRoomDriverTests.exe'
& $compiler -nologo -codepage:65001 -utf8output -langversion:5 "-out:$executable" $extracted `
    (Join-Path $PSScriptRoot 'ChallengeRoomDriverTests.cs') (Join-Path $project 'src/EtgMultiplayerChallengeRoomWire.cs')
if ($LASTEXITCODE -ne 0) { throw 'Challenge room driver fixture compile failed' }
$result = @(& $executable)
$result | Write-Output
if ($LASTEXITCODE -ne 0) { throw 'Actual driver or wire test failed' }
$game = if ($GameDirectory) { [IO.Path]::GetFullPath($GameDirectory) } else { Split-Path -Parent $project }
Add-Type -LiteralPath (Join-Path $game 'BepInEx/core/Mono.Cecil.dll')
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'))
$manager = $assembly.MainModule.Types | Where-Object Name -eq 'ChallengeManager'
$selection = $manager.Methods | Where-Object Name -eq 'TriggerNewChallenges'
$instantiates = @($selection.Body.Instructions | Where-Object {
    $_.Operand -is [Mono.Cecil.GenericInstanceMethod] -and $_.Operand.Name -eq 'Instantiate' `
        -and $_.Operand.GenericArguments[0].FullName -eq 'UnityEngine.GameObject'
})
if ($instantiates.Count -ne 2) { throw 'Expected actual normal and boss Instantiate<GameObject> selection sites' }
$iteratorChecks = 0
foreach ($name in @('CircleBurstChallengeModifier', 'FloorShockwaveChallengeModifier', 'DemonWallChallengeModifier')) {
    $type = $assembly.MainModule.Types | Where-Object Name -eq $name
    $startMethod = $type.Methods | Where-Object Name -eq 'Start'
    $constructor = $startMethod.Body.Instructions | Where-Object OpCode -eq ([Mono.Cecil.Cil.OpCodes]::Newobj) | Select-Object -First 1
    $iterator = $constructor.Operand.DeclaringType.Resolve()
    $owners = @($iterator.Fields | Where-Object { $_.FieldType.FullName -eq $type.FullName })
    if ($owners.Count -ne 1) { throw "Bound iterator owner missing: $name" }
    $iteratorChecks++
}
$assembly.Dispose()
Write-Output "CHALLENGE_NATIVE_METADATA selectionSites=$($instantiates.Count) iteratorOwners=$iteratorChecks gameMethodsExecuted=false"
[ordered]@{ driverAndWire = $result; actualSourceExtraction = @('TickNetworkChallengeRooms', 'RemoveRemotePlayer'); nativeMethodsExecuted = $false;
    nativeSelectionSites = $instantiates.Count; nativeIteratorOwners = $iteratorChecks;
    wholeModifierRuntime = 'unverified'; independentReview = 'unavailable' } |
    ConvertTo-Json -Depth 3 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
exit 0
