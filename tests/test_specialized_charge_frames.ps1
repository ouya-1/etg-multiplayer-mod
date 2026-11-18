$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/specialized-charge-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
$engine = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'EnemyLaserRuntimeTests.cs')
$engineFile = Join-Path $out 'Engine.cs'
[IO.File]::WriteAllText($engineFile, $engine.Substring(0, $engine.IndexOf('namespace EtgMultiplayer')))
$statue = Get-Content -Raw -LiteralPath (Join-Path $root 'src/EtgMultiplayerStatueEye.cs')
$members = foreach ($name in 'class StatueEyeView','void DrawStatueEye','void DestroyStatueEyeView') {
    $member = [regex]::Match($statue, '(?ms)^        private (?:sealed )?' + $name + '\b[^{}]*\{.*?^        \}')
    if (!$member.Success) { throw "Missing product member $name" }
    $member.Value
}
$statueFile = Join-Path $out 'StatueView.cs'
[IO.File]::WriteAllText($statueFile, "using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + "`n}}")
$sources = 'Protocol','ReliableStream','BossChildrenWire','BeholsterChargeWire','BeholsterCharge','ReplaySpriteMesh','CannonbalrogEyes','MimicIntro','MeduziMuzzle' | ForEach-Object { Join-Path $root "src/EtgMultiplayer$_.cs" }
$fixtures = 'BeholsterChargeTests','CannonbalrogEyeTests','SpecializedChargeFrameTests' | ForEach-Object { Join-Path $PSScriptRoot "$_.cs" }
$exe = Join-Path $out 'frames.exe'
& "$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 -main:SpecializedChargeEntry "-out:$exe" $engineFile $statueFile @sources @fixtures
if ($LASTEXITCODE) { throw 'Specialized frame compile failed' }
& $exe
if ($LASTEXITCODE) { throw 'Specialized frame regression' }
