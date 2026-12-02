#requires -Version 7.0
param([string]$BaselineSource = '', [string]$BaselineRevision = '1c40238f')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$fixtures = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'BWorldRange2096Tests.cs'))
$names = @('Protocol', 'ReliableStream', 'ProjectileWire', 'BossChildrenWire', 'CannonbalrogSmokeCodec') + @(
    'EnemyLaser', 'DaggerReticle', 'BeholsterCharge', 'EnemyExplosion', 'StatueEye', 'StatueTrail', 'GullOutro',
    'RoomLighting', 'BashelliskDeath', 'MimicBeam', 'DragunIntro', 'MineFlayerTrail', 'CannonbalrogSmoke', 'DemonWallDeath' |
    ForEach-Object { "${_}Wire" })
$sources = @($fixtures)
foreach ($name in $names) {
    $file = "EtgMultiplayer$name.cs"
    $old = if ($BaselineSource) { [IO.File]::ReadAllText((Join-Path $BaselineSource $file)) } else {
        $lines = git -C $root show "${BaselineRevision}:src/$file"
        if ($LASTEXITCODE -ne 0) { throw "Missing baseline source $file" }
        $lines -join "`n"
    }
    $current = [IO.File]::ReadAllText((Join-Path $root "src/$file"))
    $sources += "namespace LegacyBRange {`nusing RangeFixture;`n$old`n}"
    $sources += "namespace CandidateBRange {`nusing RangeFixture;`n$current`n}"
}
foreach ($name in 'PacketSlice', 'BWorldRange') {
    $text = [IO.File]::ReadAllText((Join-Path $root "src/EtgMultiplayer$name.cs"))
    $sources += "namespace CandidateBRange {`n$text`n}"
}
foreach ($assembly in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$assembly.dll")
}
$sampler = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerMineFlayerTrailSampler.cs'))
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sampler)
$samplingGate = @($tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
    $_.Parent.Identifier.ValueText -ceq 'MineFlayerTrailSampler' -and $_.Identifier.ValueText -cin 'Valid', 'Finite'
} | ForEach-Object { $_.ToString() })
if ($samplingGate.Count -ne 5) { throw 'Expected five pure validation members in the native sampler' }
$sources += "namespace RangeFixture { public sealed partial class MineFlayerTrailSampler {`n$($samplingGate -join "`n")`n} }"
Add-Type -TypeDefinition ($sources -join "`n") -CompilerOptions @('/optimize+', '/langversion:5')
[BWorldRange2096Tests]::Run()
