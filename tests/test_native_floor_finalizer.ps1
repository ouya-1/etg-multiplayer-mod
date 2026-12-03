#requires -Version 7.0
param(
    [string]$SourceDirectory,
    [string]$OutputDirectory,
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$run = New-OfflineFixture $OutputDirectory 'etgm-native-floor-finalizer-'
$result = [ordered]@{ status = 'FAIL'; sourceDirectory = $SourceDirectory; nativeUnityExecution = $false;
    realHarmony = $true; runs = $run.Runs; cases = [ordered]@{} }
try {
    $product = Join-Path $run.Scratch 'ProductMembers.cs'
    & (Join-Path $project 'tools/extract_product_members.ps1') -Source $SourceDirectory -Out $product `
        -Usings @('System.Reflection', 'HarmonyLib', 'Dungeonator') -Members @{
        'EtgMultiplayerMod.cs' = @('NativeBreachReturnSignal','LoadNextLevelHook','LoadNextLevelPostfix')
        'EtgMultiplayerFloors.cs' = @('FloorDescriptor','nativeFloorLoadDepth','LoadCustomLevelHook',
            'LoadCustomLevelPostfix','NativeFloorLoadFinalizer')
        'EtgMultiplayerBossRushFloors.cs' = @('BossRushFlowPrefix')
        'EtgMultiplayerSession.cs' = @('DropConnection')
        'EtgMultiplayerBossAssembly.cs' = @('ClearBossAssemblies','BossAssembly','bossAssemblies',
            'bossAssemblySequence','nextBossBoardingToken','bossAssemblyTimer','localBossBoardingKey')
    }
    $targets = [ordered]@{
        'EtgMultiplayerMod.cs' = 'LoadNextLevel'
        'EtgMultiplayerFloors.cs' = 'LoadCustomLevel'
        'EtgMultiplayerBossRushFloors.cs' = 'LoadCustomFlowForDebug'
    }
    $statements = foreach ($file in $targets.Keys) {
        $target = $targets[$file]
        $text = [IO.File]::ReadAllText((Join-Path $SourceDirectory $file))
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
        $patch = @($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
            $_.Expression.ToString().EndsWith('.Patch') -and $_.ArgumentList.Arguments.Count -gt 0 -and
            $_.ArgumentList.Arguments[0].ToString().Contains('"' + $target + '"')
        })
        if ($patch.Count -ne 1) { throw "Expected exactly one product patch for $target in $file." }
        $patch[0].ToString() + ';'
    }
    $registration = Join-Path $run.Scratch 'ProductRegistration.cs'
    [IO.File]::WriteAllText($registration, @"
using System.Reflection;
using HarmonyLib;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
    private static void InstallFixturePatches(Harmony harmony) {
        Harmony h = harmony;
        $($statements -join "`n")
    }
} }
"@)
    $core = Join-Path $GameDirectory 'BepInEx/core'
    $references = @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll') |
        ForEach-Object { '/r:' + (Join-Path $core $_) }
    $exe = Join-Path $run.Scratch 'NativeFloorFinalizerTests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler (@('/nologo','/noconfig','/langversion:5',
        '/target:exe','/r:System.dll','/r:System.Core.dll',"/out:$exe", $product, $registration,
        (Join-Path $SourceDirectory 'BossRushRoutes.cs'), (Join-Path $PSScriptRoot 'NativeFloorFinalizerTests.cs')) + $references) 'compile'
    if ($compile.ExitCode -ne 0) { throw $compile.Text }
    foreach ($variant in @('candidate','without-finalizers')) {
        $test = Invoke-OfflineFixtureProcess $run $exe @($core, $variant) $variant
        $summary = [regex]::Match($test.Text, '(?m)^NATIVE_FLOOR_FINALIZERS checks=(\d+) failures=(\d+)')
        $failed = @([regex]::Matches($test.Text, '(?m)^FAIL (.+)\r?$') | ForEach-Object { $_.Groups[1].Value.Trim() })
        $expected = if ($variant -ne 'candidate') {
            @($targets.Values | ForEach-Object { "$_ releases after native exception" })
        } else { @() }
        if (!$summary.Success -or $test.ExitCode -ne [int]($variant -ne 'candidate') -or
            ($failed -join ',') -cne ($expected -join ',')) { throw "Unexpected $variant result: $($test.Text)" }
        $result.cases[$variant] = @{ checks = [int]$summary.Groups[1].Value; failures = $failed }
        Write-Output $summary.Value
    }
    $result.status = 'PASS'
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'completed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupError = $_.Exception.Message }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
}
