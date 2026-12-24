#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../../..").Path
$files = @(
    "$root/src/Networking/EtgMultiplayerBashelliskDeathWire.cs"
    "$root/src/Networking/EtgMultiplayerBossChildrenWire.cs"
    "$root/src/Networking/EtgMultiplayerProtocol.cs"
    "$root/src/Networking/EtgMultiplayerReliableStream.cs"
    "$root/src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerBashelliskDeathSampler.cs"
    "$PSScriptRoot/BashelliskDeathSamplerTests.cs"
)
Add-Type -Path $files -CompilerOptions '/langversion:5'
[BashelliskDeathSamplerTests]::Main()
