#requires -Version 7.0
param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot), [string]$SourceRevision, [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-pr10-companions-'
try {
    Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.dll)
    Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.CSharp.dll)
    function Read-Product($file) {
        if (!$SourceRevision) { return [IO.File]::ReadAllText((Join-Path $SourceRoot "src/$file")) }
        $lines = & git -C $SourceRoot show "${SourceRevision}:src/$file"
        if ($LASTEXITCODE) { throw "Missing $SourceRevision $file" }
        return $lines -join "`n"
    }
    function Get-Members($text) {
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
        ($root.DescendantNodes() | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }).Members
    }
    $parts = @{
        'EtgMultiplayerCompanions.cs' = 'LocalCompanion CompanionProxy CompanionCursor MsgCompanionState CompanionKindActor CompanionKindOrbitalUpgrade CompanionKindHover CompanionVariantItem CompanionVariantProcessorPrefix CompanionIdentityCapacity CompanionDefinitionResendSeconds IsCompanionOrbital PrepareCompanionDefinition TryCompanionOrbitalVariantBytes companionPublishable companionNextDefinitionAt companionSequence companionCursors companionStatesSent companionHoverProxyCreated companionLastEvent companionPrefabs companionPrefabMissing companionVariantLogged companionVariantRejected SendCompanionState RelayCompanionPacket HandleCompanionState HandleCompanionEnds TryAcceptCompanionPacket ApplyCompanionRecord ApplyCompanionHoverRecord BuildCompanionHoverProxy TryResolveCompanionPrefab TryParseCompanionVariant LogCompanionVariantRejected CompanionProcessorPrefab CompanionItemPrefab ReadAscii' -split ' '
        'EtgMultiplayerEnemyResources.cs' = 'OrbitalItemResourcePrefix OrbitalItemResourceIdentity ResolveOrbitalItemPrefab ResolveEnemyResourcePrefab StatueResourcePrefix StatueDatabaseGuid AdvancedDragunResourcePrefix enemyPrefabsByGuid' -split ' '
        'EtgMultiplayerTeleporterPrototype.cs' = @('TeleporterInstantiateTelefrag')
    }
    $members = foreach ($file in $parts.Keys) {
        $names = $parts[$file]
        foreach ($node in Get-Members (Read-Product $file)) {
            if ($node.Identifier.ValueText -cin $names -or @($node.Declaration.Variables | Where-Object {$_.Identifier.ValueText -cin $names}).Count) { $node.ToString() }
        }
    }
    $members += foreach ($node in Get-Members (Read-Product 'EtgMultiplayerPlayerItemPoof.cs')) {
        if ($node.Identifier.ValueText -cne 'InstallPlayerItemPoofHooks') { $node.ToString() }
    }
    $path = Join-Path $run.Scratch Members.cs
    [IO.File]::WriteAllText($path, "using System; using System.Reflection; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + '} }')
    $files = @($path)
    # Replace only native-only fixture stand-ins for the companion members this test actually exercises.
    $stubs = [IO.File]::ReadAllText((Join-Path $PSScriptRoot BabyDragunCaptureStubs.cs))
    $omit = Get-Members $stubs | Where-Object {$_.Identifier.ValueText -cin 'LocalCompanion','CompanionProxy','TryResolveCompanionPrefab','TryCompanionAnchor'}
    foreach ($node in $omit | Sort-Object {$_.Span.Start} -Descending) { $stubs = $stubs.Remove($node.Span.Start, $node.Span.Length) }
    $path = Join-Path $run.Scratch Boundaries.cs
    [IO.File]::WriteAllText($path, $stubs); $files += $path
    foreach ($name in 'CompatCatalogHello','CompatPickups','CompatWireMap','Protocol','ReliableStream','Playout','SampleHistory','CompanionsWire','BabyDragunWire','BabyDragun','PlayerItemPoofWire','ProjectileWire') {
        $file = "EtgMultiplayer$name.cs"; $path = Join-Path $run.Scratch $file
        [IO.File]::WriteAllText($path, (Read-Product $file)); $files += $path
    }
    $types = Join-Path $PSScriptRoot 'CompatConsumableTypes.cs'
    if (Test-Path -LiteralPath $types) { $files += $types }
    $files += (Join-Path $PSScriptRoot BabyDragunCaptureTests.cs), (Join-Path $PSScriptRoot CompatCompanionEffectsTests.cs)
    $exe = Join-Path $run.Scratch 'CompanionEffects.exe'
    $compile = Invoke-OfflineFixtureProcess $run "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" (@('/nologo','/langversion:5','/codepage:65001','/utf8output','/nowarn:0649,0169,0414,0108,0219','/main:EtgMultiplayer.EtgMultiplayerPlugin',"/out:$exe") + $files) 'compile'
    if ($compile.ExitCode) { throw "Compilation failed; no behavioral result. $($compile.Text)" }
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    $test.Text; $code = $test.ExitCode
} finally { Remove-OfflineFixtureScratch $run }
exit $code
