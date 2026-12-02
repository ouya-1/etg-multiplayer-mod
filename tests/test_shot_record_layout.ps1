#Requires -Version 7.0
param([string]$Baseline = '7f92d8eb', [string]$GameRoot = '')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$project = Split-Path $PSScriptRoot -Parent
$run = New-OfflineFixture '' 'etgm-shot-layout-'
try {
    $game = [IO.DirectoryInfo]$(if ($GameRoot) { $GameRoot } else { $project })
    while ($game -and !(Test-Path -LiteralPath (Join-Path $game.FullName 'BepInEx/core/0Harmony.dll'))) { $game = $game.Parent }
    if (!$game) { throw 'Missing game installation (Harmony reference only).' }
    foreach ($dll in '0Harmony.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll','Mono.Cecil.dll') {
        Copy-Item (Join-Path $game.FullName "BepInEx/core/$dll") $run.Scratch
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $names = 'PlayerShots','PlayerShotLease','PlayerShotProduction','ProjectileWire','AllocA1Pilot','Protocol','ReliableStream','TransportPolicy','ProjectileMotion','NpcOxSourceWire','NpcTutorialWire','BigShotgunWire'
    $fixtures = 'PlayerShotProductionTests','PlayerShotOwnerTransitionTests','PlayerShotWorldChannelTests','PlayerShotMotionTests','PlayerShotProductionAuditTests','ShotRecordLayoutTests'
    foreach ($mode in 'baseline','candidate') {
        function Product([string]$name) {
            $path = "src/EtgMultiplayer$name.cs"
            if ($mode -eq 'candidate') { return [IO.File]::ReadAllText((Join-Path $project $path)) }
            $lines = git -C $project show "${Baseline}:$path"
            if ($LASTEXITCODE -ne 0) { throw "Cannot read $path at $Baseline" }
            $lines -join "`n"
        }
        $files = foreach ($name in $names) {
            $path = Join-Path $run.Scratch "$mode-$name.cs"
            [IO.File]::WriteAllText($path,(Product $name)); $path
        }
        $world = Product 'World'
        $projectileSource = Product 'Projectiles'
        function SliceMethod([string]$source,[string]$name) {
            $m = [regex]::Match($source,"(?ms)^(?<indent> +)(?:public|private) (?:static )?[\w\[\]]+ $name\(.*?^\k<indent>\}")
            if (!$m.Success) { throw "Missing $name" }; $m.Value
        }
        $observerMethods = foreach ($pair in @('RealPlayProjectileMotion:ProjectileMotionWorldPacket','RealPlayProjectileMotion:ProjectileObservationIds','RealPlayProjectileCaseDiagnostics:RecordCasePacket')) {
            $f,$n = $pair.Split(':'); SliceMethod ([IO.File]::ReadAllText((Join-Path $PSScriptRoot "$f.cs"))) $n
        }
        $reuse = $projectileSource.Contains('private byte[] ProjectileChunkScratch(')
        $writerNames = if ($reuse) { 'ProjectileChunkScratch','BroadcastProjectilePacket' } else { 'PerfArmsProjectileChunkScratch' }
        $writerMethods = foreach ($n in @('BroadcastProjectileChunk','WriteProjectileRecord') + $writerNames) { SliceMethod $projectileSource $n }
        $writer = Join-Path $run.Scratch "$mode-writer.cs"
        [IO.File]::WriteAllText($writer,"using System; using System.Collections; using System.Collections.Generic; namespace EtgMultiplayer { partial class WriterFixture {`n"+($writerMethods -join "`n")+"`n} partial class RealPlayProbe {`n"+($observerMethods -join "`n")+"`n} }")
        $fixturePaths = @($fixtures | ForEach-Object { Join-Path $PSScriptRoot "$_.cs" })
        $layoutDefine = @()
        if ([IO.File]::ReadAllText((Join-Path $run.Scratch "$mode-Protocol.cs")) -match '\bclass\s+ShotRecordLayout\b') { $layoutDefine += '-define:SHOT_LAYOUT_380' }
        $methods = foreach ($name in 'IsCompleteWorldEnvelope','HandleWorldEnvelope') {
            $m = [regex]::Match($world,"(?ms)^        private (?:static )?\w+ $name\(.*?^        \}")
            if (!$m.Success) { throw "No method $name" }; $m.Value
        }
        $part = Join-Path $run.Scratch "$mode-world.cs"
        [IO.File]::WriteAllText($part, "using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($methods -join "`n") + "`n} }")
        $exe = Join-Path $run.Scratch "$mode.exe"
        $args = @('-nologo','-utf8output','-codepage:65001','-optimize+','-langversion:5','-main:EtgMultiplayer.ShotLayoutRunner',"-out:$exe","-r:$($run.Scratch)/0Harmony.dll",$part,$writer) + $files + $fixturePaths + $layoutDefine
        if ($mode -eq 'candidate') { $args += '-define:SHORT_RECORDS' }
        if ($reuse) { $args += '-define:PROJECTILE_REUSE' }
        $compiled = Invoke-OfflineFixtureProcess $run $compiler $args "compile-$mode"
        if ($compiled.ExitCode) { throw $compiled.Text }
        $r = Invoke-OfflineFixtureProcess $run $exe @() $mode
        Write-Output $r.Text
        if ($r.ExitCode) { throw "$mode failed" }
        # Replay previous player suites unchanged apart from their reader of newly packed frames.
        # These three rendering/clock fixture symbols are missing from the legacy build already on 379.
        $shim = Join-Path $run.Scratch 'old-player-render-sinks.cs'
        [IO.File]::WriteAllText($shim,'namespace EtgMultiplayer { class ReplaySpriteMesh { public void Apply(UnityEngine.tk2dBaseSprite s,bool flip) {} } public partial class EtgMultiplayerPlugin { private float replicaPresentationTime=-1f; private System.Collections.Generic.Dictionary<int,RemoteGunVisual> remoteSecondaryGunVisuals = new System.Collections.Generic.Dictionary<int,RemoteGunVisual>(); } }')
        foreach ($suite in 'Production','Model') {
            $oldExe = Join-Path $run.Scratch "$mode-$suite.exe"
            $oldFixtures = @($shim) + @($fixturePaths | Where-Object { $_ -notlike '*ShotRecordLayoutTests.cs' })
            if ($suite -eq 'Model') {
                $oldFixtures = @(Join-Path $PSScriptRoot 'PlayerShotModelTests.cs')
            }
            $compiled = Invoke-OfflineFixtureProcess $run $compiler (@('-nologo','-utf8output','-codepage:65001','-optimize+','-langversion:5',"-out:$oldExe","-r:$($run.Scratch)/0Harmony.dll")+$files+$oldFixtures+$layoutDefine) "legacy-compile-$mode-$suite"
            if ($compiled.ExitCode) { throw $compiled.Text }
            $old = Invoke-OfflineFixtureProcess $run $oldExe @() "legacy-$mode-$suite"
            ($old.Text -split "`n" | Where-Object {$_ -match '^(FAIL|ERROR|PLAYER-SHOT[- ])'}) | Write-Output
            if ($old.ExitCode) { throw "Legacy player suite failed: $mode $suite" }
        }
        # Existing birth harness, plus a 24-member (22 + tail + seal) unchanged-wire check.
        $p = Product 'Projectiles'
        $birthMethods = foreach ($signature in 'private sealed class BirthBatchMember','private static double BirthGroupNowMs\(','private bool FlushBirthGroupBatch\(') {
            $m = [regex]::Match($p,"(?ms)^        $signature.*?^        \}")
            if (!$m.Success) { throw "Missing $signature" }; $m.Value
        }
        if ($reuse) { $birthMethods += SliceMethod $p 'ProjectileChunkScratch'; $birthMethods += SliceMethod $p 'BroadcastProjectilePacket' }
        $birth = Join-Path $run.Scratch "$mode-birth.cs"
        [IO.File]::WriteAllText($birth, 'using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($birthMethods -join "`n") + '} }')
        $policy = Join-Path $run.Scratch "$mode-birth-policy.cs"
        [IO.File]::WriteAllText($policy,(Product 'BirthGroupPolicy'))
        $birthExe = Join-Path $run.Scratch "$mode-birth.exe"
        $birthDefines = if ($reuse) { '-define:BIRTH_ONLY,PROJECTILE_REUSE' } else { '-define:BIRTH_ONLY' }
        $b = Invoke-OfflineFixtureProcess $run $compiler @('-nologo','-codepage:65001','-langversion:5',$birthDefines,'-main:EtgMultiplayer.BirthLayoutRunner',"-out:$birthExe",$birth,$policy,(Join-Path $run.Scratch "$mode-ProjectileWire.cs"),(Join-Path $PSScriptRoot 'BirthGroupFlushSealTests.cs'),(Join-Path $PSScriptRoot 'ShotRecordLayoutTests.cs')) "birth-compile-$mode"
        if ($b.ExitCode) { throw $b.Text }
        $b = Invoke-OfflineFixtureProcess $run $birthExe @() "birth-$mode"; Write-Output $b.Text
        if ($b.ExitCode) { throw 'birth regression failed' }
    }
} finally { Remove-OfflineFixtureScratch $run }
