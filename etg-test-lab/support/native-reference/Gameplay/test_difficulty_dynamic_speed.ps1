#requires -Version 7.0
param([Parameter(Mandatory)][string]$GameRoot,
      [Parameter(Mandatory)][string]$NativeRoot,
      [string]$SourceRoot = (Join-Path $PSScriptRoot '../../../../src'))
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../t3/Session/HighLockSources.ps1') $SourceRoot
. (Join-Path $PSScriptRoot '../../steam-evidence/OfflineFixture.ps1')
$core = (Resolve-Path -LiteralPath (Join-Path $GameRoot 'BepInEx/core')).Path
$native = @{}
foreach ($unit in 'KeybulletFleeBehavior','ModifySpeedBehavior','TurboModeController') {
    $text = [IO.File]::ReadAllText((Join-Path $NativeRoot "$unit.cs"))
    $native[$unit] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot().Members |
        Where-Object { $_.Identifier.ValueText -ceq $unit }
}
$install = Get-T3Member DifficultyScaling RegisterDifficultyScalingPatches
$source = @(
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'DifficultyDynamicSpeedTests.cs'))
    'partial class KeybulletFleeBehavior {'
    (Get-T3Node $native.KeybulletFleeBehavior FleeMoveSpeed KeybulletFleeBehavior).ToString()
    '[MethodImpl(MethodImplOptions.NoInlining)]'
    (Get-T3Node $native.KeybulletFleeBehavior Flee KeybulletFleeBehavior).ToString()
    '} partial class ModifySpeedBehavior {'
    '[MethodImpl(MethodImplOptions.NoInlining)]'
    (Get-T3Node $native.ModifySpeedBehavior Update ModifySpeedBehavior).ToString()
    '} static class TurboModeController {'
    (Get-T3Node $native.TurboModeController sEnemyMovementSpeedMultiplier TurboModeController).ToString()
    (Get-T3Node $native.TurboModeController MaybeModifyEnemyMovementSpeed TurboModeController).ToString()
    '} namespace EtgMultiplayer { partial class EtgMultiplayerPlugin {'
    Get-T3Members DifficultyScaling 'DifficultyActorState difficultyActors'
    (Get-T3Owner DifficultyScaling EtgMultiplayerPlugin).Members |
        Where-Object { $_.Identifier.ValueText -like 'Difficulty*Speed*' } | ForEach-Object { $_.ToString() }
    'void InstallSpeedHooks(Harmony h) {'
    $install.Body.Statements | Where-Object { $_.ToString() -match 'KeybulletFleeBehavior|ModifySpeedBehavior' } |
        ForEach-Object { $_.ToString() }
    '} } }'
) -join [Environment]::NewLine
$run = New-OfflineFixture '' 'etgm-difficulty-speed-'
try {
    $fixture = Join-Path $run.Scratch 'Speed.cs'
    $exe = Join-Path $run.Scratch 'Speed.exe'
    [IO.File]::WriteAllText($fixture, $source)
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $options = @('/nologo','/langversion:5','/optimize+','/nowarn:0649,0414','/define:ETGM_DIFFICULTY_OFFLINE_TEST',
        "/out:$exe","/reference:$core/0Harmony.dll",$fixture,(Get-T3Path DifficultyScaling),(Get-T3Path DifficultyRules))
    $compile = Invoke-OfflineFixtureProcess $run $csc $options 'compile'
    if ($compile.ExitCode) { throw $compile.Text }
    $test = Invoke-OfflineFixtureProcess $run $exe @($core) 'speed'
    Write-Output $test.Text
    if ($test.ExitCode) { throw 'Dynamic enemy speed regression' }
} finally {
    Remove-OfflineFixtureScratch $run
}
