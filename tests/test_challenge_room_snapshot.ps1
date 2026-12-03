#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory, [string]$GameDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'), [switch]$ExpectIdleFailure)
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
Write-Output "CHALLENGE_SNAPSHOT_OUTPUT $output"
$extracted = Join-Path $output 'ActualChallengeRoomSnapshotMethods.cs'
$executable = Join-Path $output 'ChallengeRoomSnapshotTests.exe'
try {

$roomsSource = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerChallengeRooms.cs'))
$transportSource = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerChallengeRoomTransport.cs'))
$consumerSource = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerChallengeConsumers.cs'))

function Get-MethodText([string]$source, [string]$startMarker, [string]$endMarker) {
    $start = $source.IndexOf($startMarker, [StringComparison]::Ordinal)
    $end = $source.IndexOf($endMarker, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $end -le $start) { throw "Method boundary missing: $startMarker" }
    return $source.Substring($start, $end - $start)
}

function Get-CecilType([Mono.Cecil.AssemblyDefinition]$assembly, [string]$name) {
    $type = $assembly.MainModule.Types | Where-Object FullName -eq $name | Select-Object -First 1
    if ($null -eq $type) { throw "Native type missing: $name" }
    return $type
}

function Get-CecilMethod([Mono.Cecil.TypeDefinition]$type, [string]$name) {
    $method = $type.Methods | Where-Object Name -eq $name | Select-Object -First 1
    if ($null -eq $method -or $null -eq $method.Body) { throw "Native method missing: $name" }
    return $method
}

$methods = @(
    (Get-MethodText $roomsSource '        private List<ChallengeModifier> RoomChallengeCatalog(' '        private void BindRoomChallenge('),
    (Get-MethodText $roomsSource '        private void BindRoomChallenge(' '        private static bool OwnerRoomChallenge('),
    (Get-MethodText $roomsSource '        private static bool OwnerRoomChallenge(' '        private void StartBoundRoomChallenge('),
    (Get-MethodText $roomsSource '        private ChallengeRoomGroup CreateRoomChallengeGroup(' '        private void StopRoomChallengeGroup('),
    (Get-MethodText $roomsSource '        private void StopRoomChallengeGroup(' '        private void SetLocalRoomChallenge('),
    (Get-MethodText $roomsSource '        private void SetLocalRoomChallenge(' '        private void TickNetworkChallengeRooms('),
    (Get-MethodText $roomsSource '        private void ClearNetworkChallengeRooms(' '        public static bool RoomChallengeManagerStartPrefix('),
    (Get-MethodText $transportSource '        private void BroadcastRoomChallengeSnapshot(' '        private void HandleRoomChallengePacket('),
    (Get-MethodText $transportSource '        private void HandleRoomChallengePacket(' '        private void HandleClientRoomChallengePacket('),
    (Get-MethodText $consumerSource '        private void ApplyRoomChallengeConsumerState(' '        public static bool RoomChallengeCursePotStartPrefix(')
) -join "`n"
$recovery = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerRecoveryState.cs'))
foreach ($name in @('recoveryChallengeNoneKnown', 'recoveryChallengeChangeDepth', 'CaptureRecoveryChallengeMode',
    'InvalidateRecoveryChallengeMode', 'RecoveryChallengeChangeBegin', 'RecoveryChallengeChangeFinished', 'RecoveryChallengeSceneLoaded')) {
    $pattern = if ($name.StartsWith('recoveryChallenge')) { '(?m)^        private static (bool|int) ' + $name + ';' }
        else { '(?s)        private static [^\r\n]+ ' + $name + '\([^\r\n]*\)\s*\{.*?\r?\n        \}' }
    $member = [regex]::Match($recovery, $pattern)
    if (-not $member.Success) { throw "Recovery member missing: $name" }
    $methods += "`n" + $member.Value
}

$extracted = Join-Path $output 'ActualChallengeRoomSnapshotMethods.cs'
$generated = "using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using Dungeonator; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + $methods + "`n}}"
[IO.File]::WriteAllText($extracted, $generated)

$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $output 'ChallengeRoomSnapshotTests.exe'
$wire = Join-Path $sourceRoot 'EtgMultiplayerChallengeRoomWire.cs'
$slice = Join-Path $sourceRoot 'EtgMultiplayerPacketSlice.cs'
$fixture = Join-Path $PSScriptRoot 'ChallengeRoomSnapshotTests.cs'
& $compiler -nologo -codepage:65001 -utf8output -langversion:5 "-out:$executable" `
    $extracted $wire $slice $fixture
if ($LASTEXITCODE -ne 0) { throw 'Challenge room snapshot fixture compile failed' }

$result = @(& $executable)
$testExit = $LASTEXITCODE
$result | Write-Output
$result | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
$expectedExit = if ($ExpectIdleFailure) { 1 } else { 0 }
$expectedFailures = if ($ExpectIdleFailure) { 2 } else { 0 }
if ($testExit -ne $expectedExit -or @($result | Where-Object { $_ -match "^CHALLENGE_ROOM_SNAPSHOT checks=\d+ scenarios=7 failures=$expectedFailures native=false$" }).Count -ne 1) {
    throw 'Snapshot result did not match expected idle regression.'
}
$summary = $result | Where-Object { $_ -like 'CHALLENGE_ROOM_SNAPSHOT *' } | Select-Object -Last 1
if (-not $summary) { throw 'Challenge room snapshot summary missing' }

$game = if ($GameDirectory) { [IO.Path]::GetFullPath($GameDirectory) } else { Split-Path -Parent $project }
$cecil = Join-Path $game 'BepInEx/core/Mono.Cecil.dll'
$nativeAssembly = Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'
if (-not (Test-Path -LiteralPath $cecil) -or -not (Test-Path -LiteralPath $nativeAssembly)) {
    throw 'Native metadata inputs are missing'
}
Add-Type -LiteralPath $cecil
$native = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($nativeAssembly)
try {
    $managerType = Get-CecilType $native 'ChallengeManager'
    $selectionMethod = Get-CecilMethod $managerType 'TriggerNewChallenges'
    $selection = @($selectionMethod.Body.Instructions)
    $instantiates = @($selection | Where-Object {
        $_.Operand -is [Mono.Cecil.GenericInstanceMethod] -and $_.Operand.Name -eq 'Instantiate' `
            -and $_.Operand.GenericArguments.Count -eq 1 `
            -and $_.Operand.GenericArguments[0].FullName -eq 'UnityEngine.GameObject'
    })
    $isValidCalls = @($selection | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq 'IsValid' `
            -and $_.Operand.DeclaringType.FullName -eq 'ChallengeModifier'
    })
    $mutexFields = @($selection | Where-Object {
        $_.Operand -is [Mono.Cecil.FieldReference] -and $_.Operand.Name -eq 'MutuallyExclusive' `
            -and $_.Operand.DeclaringType.FullName -eq 'ChallengeModifier'
    })
    $mutexContains = @($selection | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq 'Contains' `
            -and $_.Operand.DeclaringType.FullName -eq 'System.Collections.Generic.List`1<ChallengeModifier>'
    })
    $weightCalls = @($selection | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq 'GetWeightForFloor' `
            -and $_.Operand.DeclaringType.FullName -eq 'ChallengeDataEntry'
    })
    $bossGuidLoads = @($selection | Where-Object {
        $_.Operand -is [Mono.Cecil.FieldReference] -and $_.Operand.Name -eq 'BossGuids' `
            -and $_.Operand.DeclaringType.FullName -eq 'BossChallengeData'
    })
    $bossValidLoads = @($selection | Where-Object {
        $_.Operand -is [Mono.Cecil.FieldReference] -and $_.Operand.Name -eq 'ValidInBossChambers' `
            -and $_.Operand.DeclaringType.FullName -eq 'ChallengeModifier'
    })
    if ($instantiates.Count -ne 2 -or $isValidCalls.Count -ne 2 -or $mutexFields.Count -ne 2 `
        -or $mutexContains.Count -ne 2 -or $weightCalls.Count -ne 2 `
        -or $bossGuidLoads.Count -ne 2 -or $bossValidLoads.Count -ne 1) {
        throw 'Native challenge selection metadata does not match the expected normal/boss branches'
    }

    $npcType = Get-CecilType $native 'HutongGames.PlayMaker.Actions.CheckGunslingChallengeComplete'
    $npcEnter = Get-CecilMethod $npcType 'OnEnter'
    $npcInstructions = @($npcEnter.Body.Instructions)
    $npcRoomSetter = @($npcInstructions | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq 'set_IsGunslingKingChallengeRoom' `
            -and $_.Operand.DeclaringType.FullName -eq 'Dungeonator.RoomHandler'
    })
    $npcModeSetter = @($npcInstructions | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq 'set_ChallengeModeType' `
            -and $_.Operand.DeclaringType.FullName -eq 'ChallengeManager'
    })
    $npcTargetStore = @($npcInstructions | Where-Object {
        $_.OpCode -eq ([Mono.Cecil.Cil.OpCodes]::Stfld) `
            -and $_.Operand -is [Mono.Cecil.FieldReference] -and $_.Operand.Name -eq 'GunslingTargetRoom' `
            -and $_.Operand.DeclaringType.FullName -eq 'ChallengeManager'
    })
    $npcRoomField = $npcType.Fields | Where-Object Name -eq 'm_challengeRoom' | Select-Object -First 1
    if ($npcRoomSetter.Count -ne 1 -or $npcModeSetter.Count -ne 1 -or $npcTargetStore.Count -ne 1 `
        -or $null -eq $npcRoomField -or $npcRoomField.FieldType.FullName -ne 'Dungeonator.RoomHandler') {
        throw 'Native Gunsling temporary-room metadata is incomplete'
    }

    $attackType = Get-CecilType $native 'AttackBehaviorGroup'
    $probabilityField = $attackType.NestedTypes | Where-Object Name -eq 'AttackGroupItem' `
        | ForEach-Object { $_.Fields | Where-Object Name -eq 'Probability' } | Select-Object -First 1
    $attackUpdate = Get-CecilMethod $attackType 'Update'
    $attackInstructions = @($attackUpdate.Body.Instructions)
    $probabilityLoads = @($attackInstructions | Where-Object {
        $_.Operand -is [Mono.Cecil.FieldReference] -and $_.Operand.Name -eq 'Probability'
    })
    $attackRandom = @($attackInstructions | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq 'Range' `
            -and $_.Operand.DeclaringType.FullName -eq 'UnityEngine.Random'
    })
    $attackBehaviorStore = @($attackInstructions | Where-Object {
        $_.OpCode -eq ([Mono.Cecil.Cil.OpCodes]::Stfld) `
            -and $_.Operand -is [Mono.Cecil.FieldReference] -and $_.Operand.Name -eq 'm_currentBehavior'
    })
    if ($null -eq $probabilityField -or $probabilityField.FieldType.FullName -ne 'System.Single' `
        -or $probabilityLoads.Count -lt 3 -or $attackRandom.Count -lt 1 -or $attackBehaviorStore.Count -lt 1) {
        throw 'Native attack behavior probability metadata is incomplete'
    }
} finally {
    $native.Dispose()
}

Write-Output "CHALLENGE_ROOM_NATIVE_METADATA selectionSites=$($instantiates.Count) isValidCalls=$($isValidCalls.Count) mutexBranches=$($mutexFields.Count) weightedBranches=$($weightCalls.Count) npcTemporaryRoom=$($npcModeSetter.Count) attackProbabilityLoads=$($probabilityLoads.Count) gameMethodsExecuted=false"

[ordered]@{
    summary = $summary
    actualMethods = @(
        'RoomChallengeCatalog',
        'BindRoomChallenge',
        'OwnerRoomChallenge',
        'CreateRoomChallengeGroup',
        'StopRoomChallengeGroup',
        'SetLocalRoomChallenge',
        'BroadcastRoomChallengeSnapshot',
        'HandleRoomChallengePacket',
        'ApplyRoomChallengeConsumerState'
    )
    actualWire = 'src/EtgMultiplayerChallengeRoomWire.cs'
    nativeStubs = @('UnityEngine', 'ChallengeManager.TriggerNewChallenges', 'consumer zone natives')
    gameMethodsExecuted = $false
    nativeMetadataInputs = @('Assembly-CSharp.dll', 'Mono.Cecil.dll')
    nativeSelectionSites = $instantiates.Count
    nativeIsValidCalls = $isValidCalls.Count
    nativeMutexBranches = $mutexFields.Count
    nativeWeightedBranches = $weightCalls.Count
    nativeNpcTemporaryRoom = $npcModeSetter.Count
    nativeAttackProbabilityLoads = $probabilityLoads.Count
    nativeMetadataExecuted = $false
    nativeRuntime = 'unverified'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
Write-Output "RESULT_FILE=$(Join-Path $output 'result.json')"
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
    Write-Output 'CHALLENGE_SNAPSHOT_CLEANUP removed owned generated source/executable; retained results'
}
exit 0
