#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory, [string]$GameDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [switch]$ExpectIdleFailure, [switch]$ExpectPeriodicIdle)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
if (Test-Path -LiteralPath (Join-Path $sourceRoot 'src')) { $sourceRoot = Join-Path $sourceRoot 'src' }
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot) { throw 'Output must be a direct TEMP child.' }
for ($ancestor = $tempRoot; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
    if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor.' }
}
if (Test-Path -LiteralPath $output) { throw 'Output directory must be fresh' }
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
Write-Output "CHALLENGE_DRIVER_OUTPUT $output"
$extracted = Join-Path $output 'ActualChallengeRoomDriver.cs'
$executable = Join-Path $output 'ChallengeRoomDriverTests.exe'
try {
$source = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerChallengeRooms.cs'))
$start = $source.IndexOf('        private void TickNetworkChallengeRooms(float dt)', [StringComparison]::Ordinal)
$end = $source.IndexOf('        private void ClearNetworkChallengeRooms()', [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -le $start) { throw 'Actual driver method boundaries not found' }
$method = $source.Substring($start, $end - $start)
$scratchStart = $source.IndexOf('        private readonly Dictionary<RoomHandler, List<ChallengeParticipant>> challengeOccupied', [StringComparison]::Ordinal)
if ($scratchStart -ge 0) {
    $scratchEnd = $source.IndexOf('        private sealed class ChallengeBinding', $scratchStart, [StringComparison]::Ordinal)
    $method += $source.Substring($scratchStart, $scratchEnd - $scratchStart)
}
$session = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerSession.cs'))
$start = $session.IndexOf('        private void RemoveRemotePlayer(int slot)', [StringComparison]::Ordinal)
$end = $session.IndexOf('        private void ClearPeerState()', [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -le $start) { throw 'Actual remote removal method boundaries not found' }
$method += $session.Substring($start, $end - $start)
$recovery = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerRecoveryState.cs'))
foreach ($name in @('recoveryChallengeNoneKnown', 'recoveryChallengeChangeDepth', 'CaptureRecoveryChallengeMode',
    'InvalidateRecoveryChallengeMode', 'RecoveryChallengeChangeBegin', 'RecoveryChallengeChangeFinished', 'RecoveryChallengeSceneLoaded')) {
    $pattern = if ($name.StartsWith('recoveryChallenge')) { '(?m)^        private static (bool|int) ' + $name + ';' }
        else { '(?s)        private static [^\r\n]+ ' + $name + '\([^\r\n]*\)\s*\{.*?\r?\n        \}' }
    $member = [regex]::Match($recovery, $pattern)
    if (-not $member.Success) { throw "Recovery member missing: $name" }
    $method += "`n" + $member.Value
}
$extracted = Join-Path $output 'ActualChallengeRoomDriver.cs'
[IO.File]::WriteAllText($extracted, "using System; using System.Collections.Generic; using Dungeonator; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + $method + "`n}}")
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $output 'ChallengeRoomDriverTests.exe'
$wire = Join-Path $sourceRoot 'EtgMultiplayerChallengeRoomWire.cs'
$wireInputs = @($wire)
if ([IO.File]::ReadAllText($wire).Contains('PacketSlice')) {
    $wireInputs += Join-Path $sourceRoot 'EtgMultiplayerPacketSlice.cs'
}
& $compiler -nologo -codepage:65001 -utf8output -langversion:5 "-out:$executable" $extracted `
    (Join-Path $PSScriptRoot 'ChallengeRoomDriverTests.cs') @wireInputs
if ($LASTEXITCODE -ne 0) { throw 'Challenge room driver fixture compile failed' }
$driverArgs = @()
if (!$ExpectIdleFailure) { $driverArgs += '--allocation' }
if ($ExpectIdleFailure -or $ExpectPeriodicIdle) { $driverArgs += '--periodic-idle' }
$result = @(& $executable @driverArgs)
$testExit = $LASTEXITCODE
$result | Write-Output
$result | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
$expectedExit = if ($ExpectIdleFailure) { 1 } else { 0 }
$expectedFailures = if ($ExpectIdleFailure) { 3 } else { 0 }
if ($testExit -ne $expectedExit -or @($result | Where-Object { $_ -match "^CHALLENGE_ROOM_DRIVER_WIRE checks=\d+ failures=$expectedFailures native=false$" }).Count -ne 1) {
    throw 'Actual driver or wire result did not match expected idle regression.'
}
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
} finally {
    for ($ancestor = $output; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Cleanup reparse ancestor.' }
    }
    if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
    $active = @(Get-CimInstance Win32_Process | Where-Object {
        $_.ProcessId -ne $PID -and ($_.ExecutablePath -like "$output\*" -or ($_.CommandLine -and $_.CommandLine.Contains($output)))
    })
    if ($active.Count) { throw 'Output has an active consumer.' }
    foreach ($path in @($extracted, $executable)) {
        if (Test-Path -LiteralPath $path) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output -or
                ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Generated output ownership changed.' }
            Remove-Item -LiteralPath $path -Force
        }
    }
    Write-Output 'CHALLENGE_DRIVER_CLEANUP removed owned generated source/executable; retained results'
}
exit 0
