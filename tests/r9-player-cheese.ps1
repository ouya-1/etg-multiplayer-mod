#requires -Version 7.0
param([ValidateSet('None', 'NoCapture', 'IgnoreDespawn', 'RestartPhase', 'LoseOrigin')][string]$Mutation = 'None')

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$runtime = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerPlayerCheese.cs'))
switch ($Mutation) {
    'NoCapture' { $runtime = $runtime.Replace('plugin.cheeseSource = source;', 'plugin.cheeseSource = null;') }
    'IgnoreDespawn' { $runtime = $runtime.Replace('plugin.EndPlayerCheeseSource();', '{}') }
    'RestartPhase' { $runtime = $runtime.Replace('frame.Sprite = (ushort)sprite.spriteId;', 'frame.Sprite = 291; frame.Clip = 39; frame.AnimationFrame = 0;') }
    'LoseOrigin' { $runtime = $runtime.Replace('connection.originBinding);', '999u);') }
}
$parts = @(
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'r9-player-cheese.cs')),
    $runtime,
    [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerPlayerCheeseWire.cs')),
    [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerProjectileWire.cs')),
    [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerProtocol.cs')),
    [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerReliableStream.cs'))
)
$usings = @($parts | ForEach-Object { [regex]::Matches($_, '(?m)^using [^;\r\n]+;') | ForEach-Object Value } | Select-Object -Unique)
$definitions = $parts | ForEach-Object { [regex]::Replace($_, '(?m)^using [^;\r\n]+;\r?\n', '') }
$definition = ($usings -join "`n") + "`n" + ($definitions -join "`n")
Add-Type -TypeDefinition $definition -CompilerOptions @('/nowarn:0649,0414,0169')
Write-Host 'Scope: complete cheese product/wire, real envelope codec; Unity, Harmony installation, peers and transport are explicit boundaries. No game or disk output.'
if ([EtgMultiplayer.EtgMultiplayerPlugin]::Run() -ne 0) { throw "Cheese runtime regression failed: $Mutation" }
