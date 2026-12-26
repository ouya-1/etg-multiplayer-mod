param([string]$OutputDirectory = (Join-Path ([IO.Path]::GetTempPath()) ('etgm-grip-' + [guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../..'
$run = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$source = Join-Path $root 'src'
$members = @{
    'EtgMultiplayerRooms.cs' = 'NetworkRoomKey'
    'EtgMultiplayerCrestConversation.cs' = 'EscapeWorldProjectiles','EscapeWorldSessionStarted','EscapeWorldIsClient'
    'EtgMultiplayerGripMasterBanish.cs' = @(
        'RemoteGripMasterBanish','OwnedGripMasterBanish','GripMasterBanishTailState','gripMasterBanishTailState',
        'GripMasterState','GripMasterSentBack','GripMasterForceAnimation','GripMasterPreviousRoom',
        'GripMasterHitPrefix','HandleGripMasterBanish','TickGripMasterBanish','ReleaseGripMasterBanish',
        'ReleaseOwnedGripMasterBanish','GripMasterRespawnPostfix','ObserveGripMasterRespawn','GripMasterRespawnTranspiler',
        'GripMasterRespawnGameType','GripMasterRespawnInput','ClearGripMasterBanish',
        'IsRoomOccupiedForReset','DeferGripMasterRoomReset'
    )
}
$product = Join-Path $run 'Grip.cs'
& "$root/tools/extract_product_members.ps1" -Source $source -Out $product -Members $members `
    -Usings System.Collections,System.Reflection,System.Reflection.Emit,HarmonyLib,Dungeonator
$exe = Join-Path $run 'Grip.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /langversion:5 /warn:0 "/out:$exe" `
    $product (Join-Path $source 'Networking/EtgMultiplayerGripMasterBanishWire.cs') `
    (Join-Path $source 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerEscapeWorld.cs') (Join-Path $PSScriptRoot 'GripMasterInputTests.cs')
if ($LASTEXITCODE) { throw 'Grip input compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $run 'input.log')
if ($LASTEXITCODE) { throw 'Grip input regression' }
