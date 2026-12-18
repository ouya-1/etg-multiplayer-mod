#requires -Version 7.0
param([string]$ChallengeSource)

function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$baseline = '1c40238f'
$names = @(
    'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerProjectileWire.cs',
    'EtgMultiplayerProjectileReflectionHandoff.cs', 'EtgMultiplayerProjectileReflectionObservation.cs',
    'EtgMultiplayerProjectileReflectionState.cs', 'EtgMultiplayerProjectileReflectionReplicaState.cs',
    'EtgMultiplayerProjectileReflectionDelivery.cs', 'EtgMultiplayerProjectileReflectionMessages.cs',
    'EtgMultiplayerProjectileReflectionTransportWire.cs', 'EtgMultiplayerAuthoredAudioDelivery.cs',
    'EtgMultiplayerAuthoredAudioPlayerImpactWire.cs', 'EtgMultiplayerDrillRoomWire.cs',
    'EtgMultiplayerRoomLightingWire.cs', 'EtgMultiplayerRoomFootprintWire.cs',
    'EtgMultiplayerRatBossRoomsWire.cs', 'EtgMultiplayerChallengeRoomWire.cs')
$sources = @([IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../contracts/fixtures/ColdWire2096Tests.cs')))
$slice = [IO.File]::ReadAllText((Resolve-EtgmSrc (Join-Path $root 'src') 'EtgMultiplayerPacketSlice.cs'))
$sources += "namespace Candidate2096 {`n$slice`n}"
foreach ($name in $names) {
    $old = git -C $root show "${baseline}:src/$name"
    if ($LASTEXITCODE -ne 0) { throw "Missing baseline source: $name" }
    $sources += "namespace Baseline2096 {`n$($old -join "`n")`n}"
    $path = if ($ChallengeSource -and $name -eq 'EtgMultiplayerChallengeRoomWire.cs') {
        (Resolve-Path -LiteralPath $ChallengeSource).Path
    } else { Resolve-EtgmSrc (Join-Path $root 'src') $name }
    $sources += "namespace Candidate2096 {`n$([IO.File]::ReadAllText($path))`n}"
}
Add-Type -TypeDefinition ($sources -join "`n") -CompilerOptions '/optimize+','/nowarn:0649'
"COLD_WIRE_RUNTIME=$([Environment]::Version) BASELINE=$baseline CHALLENGE_OVERRIDE=$([bool]$ChallengeSource)"
[ColdWire2096Tests]::Run([bool]$ChallengeSource)
