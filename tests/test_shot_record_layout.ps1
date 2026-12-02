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
    function ReadBaseline([string]$path) {
        $lines = git -C $project show "${Baseline}:$path"
        if ($LASTEXITCODE -ne 0) { throw "Cannot read $path at $Baseline" }
        $lines -join "`n"
    }
    $currentModel = Join-Path $PSScriptRoot 'PlayerShotModelTests.cs'
    foreach ($mode in 'baseline','candidate') {
        function Product([string]$name) {
            $path = "src/EtgMultiplayer$name.cs"
            if ($mode -eq 'candidate') { return [IO.File]::ReadAllText((Join-Path $project $path)) }
            ReadBaseline $path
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
        $methods = @(SliceMethod $world 'IsCompleteWorldEnvelope'; SliceMethod $world 'HandleWorldEnvelope')
        $layoutFixtures = $fixturePaths
        $worldFiles = @()
        if ($mode -eq 'candidate') {
            $layoutFixtures = @($currentModel, (Join-Path $PSScriptRoot 'ShotRecordLayoutTests.cs'))
            foreach ($name in 'IsCompleteWorldEnvelopeRange','TryReadWorldPayload','TryPrepareWorldEnvelope','DispatchWorldEnvelope','BorrowEnvelopeInnerBuffer') {
                $methods += SliceMethod $world $name
            }
            $validation = Product 'PacketValidation'
            $methods += SliceMethod $validation 'CopyPacket'
            $methods += SliceMethod $validation 'TryValidatePacketRange'
            $shape = SliceMethod $validation 'TryValidatePacketShape'
            $shotCases = [regex]::Match($shape, '(?s)case MsgProjectileSnapshot:.*?case MsgPlayerShotEnds:.*?return true;')
            if (!$shotCases.Success) { throw 'Missing shot cases in TryValidatePacketShape' }
            $methods += $shape.Substring(0, $shape.IndexOf('switch (opcode)')) +
                "switch (opcode) { $($shotCases.Value) default: return false; } }"
            $borrow = SliceMethod $world 'CanBorrowEnvelopeInner'
            $terms = [regex]::Matches($borrow, 'innerType == (?:0x30|0x77|MsgPlayerShotEnds)\b').Value
            $methods += 'private static bool CanBorrowEnvelopeInner(byte innerType) { return ' + ($terms -join ' || ') + '; }'
            $coalesce = Join-Path $run.Scratch 'candidate-StateCoalesce.cs'
            $wire = [regex]::Match((Product 'StateCoalesce'), '(?ms)^    internal static class StateFrameCoalesceWire\r?\n    \{.*?^    \}')
            if (!$wire.Success) { throw 'Missing StateFrameCoalesceWire' }
            [IO.File]::WriteAllText($coalesce, "using System; namespace EtgMultiplayer { $($wire.Value) }")
            $worldFiles += $coalesce
        }
        $part = Join-Path $run.Scratch "$mode-world.cs"
        [IO.File]::WriteAllText($part, "using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($methods -join "`n") + "`n} }")
        $exe = Join-Path $run.Scratch "$mode.exe"
        $args = @('-nologo','-utf8output','-codepage:65001','-optimize+','-langversion:5','-main:EtgMultiplayer.ShotLayoutRunner',"-out:$exe","-r:$($run.Scratch)/0Harmony.dll",$part,$writer) + $files + $layoutFixtures + $worldFiles + $layoutDefine
        if ($mode -eq 'candidate') { $args += '-define:SHORT_RECORDS,CURRENT_SHOT_FIXTURE' }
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
            $entryPoint = @()
            if ($suite -eq 'Model') {
                if ($mode -eq 'baseline') {
                    $modelFixture = Join-Path $run.Scratch 'baseline-PlayerShotModelTests.cs'
                    [IO.File]::WriteAllText($modelFixture, (ReadBaseline 'tests/PlayerShotModelTests.cs'))
                    $oldFixtures = @($modelFixture, $shim)
                } else {
                    $oldFixtures = @($currentModel)
                }
            } elseif ($mode -eq 'candidate') {
                $productionFixture = Join-Path $PSScriptRoot 'PlayerShotProductionTests.cs'
                $production = [IO.File]::ReadAllText($productionFixture)
                $entry = (SliceMethod $production 'Main').Replace('int Main()', 'int RunProductionSuite()')
                $projected = Join-Path $run.Scratch 'candidate-ProductionTests.cs'
                [IO.File]::WriteAllText($projected, @"
using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using UnityEngine;
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private Func<PeerHandle, SendResult> sendResultForTarget {
            set { sendPacket = value == null ? (Func<byte[], PeerHandle, SendResult>)null : (data, target) => value(target); }
        }
        static partial void RunPlayerShotAdmissionTests();
$entry
    }
    internal static class ShotProductionRunner { public static int Main() { return EtgMultiplayerPlugin.RunProductionSuite(); } }
}
"@)
                $oldFixtures = @($currentModel, $projected) + @($fixturePaths | Where-Object { $_ -notin @($productionFixture, (Join-Path $PSScriptRoot 'ShotRecordLayoutTests.cs')) })
                $entryPoint = @('-main:EtgMultiplayer.ShotProductionRunner', '-define:SHOT_STATE_DELIVERY')
            }
            $compiled = Invoke-OfflineFixtureProcess $run $compiler (@('-nologo','-utf8output','-codepage:65001','-optimize+','-langversion:5',"-out:$oldExe","-r:$($run.Scratch)/0Harmony.dll")+$files+$oldFixtures+$layoutDefine+$entryPoint) "legacy-compile-$mode-$suite"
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
