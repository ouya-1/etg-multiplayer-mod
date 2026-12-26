#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../../..").Path
$files = @(
    "$root/src/Presentation/EtgMultiplayerAuthoredAudioDelivery.cs"
    "$root/src/Presentation/EtgMultiplayerAuthoredAudioPlayback.cs"
    "$PSScriptRoot/AuthoredAudioGunRegistrationTests.cs"
)
Add-Type -Path $files -CompilerOptions '/langversion:5'
[EtgMultiplayer.GunRegistrationTests]::Run()
