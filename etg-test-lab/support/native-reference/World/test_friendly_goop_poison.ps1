#requires -Version 7.0
param([Parameter(Mandatory)][string]$GameRoot,
      [string]$SourceRoot = (Join-Path $PSScriptRoot '../../../../src'),
      [string]$NativeRoot = $env:ETGM_DECOMPILED_ROOT)
$ErrorActionPreference = 'Stop'
if (!$NativeRoot) { $NativeRoot = Join-Path $PSScriptRoot '../../../../../decompiled' }
. (Join-Path $PSScriptRoot '../../t3/Session/HighLockSources.ps1') $SourceRoot
$core = (Resolve-Path -LiteralPath (Join-Path $GameRoot 'BepInEx/core')).Path
$native = @{}
foreach ($unit in 'GameActor','DeadlyDeadlyGoopManager','PlayerController') {
    $text = [IO.File]::ReadAllText((Join-Path $NativeRoot "$unit.cs"))
    $native[$unit] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot().Members |
        Where-Object { $_.Identifier.ValueText -ceq $unit }
}
$late = Get-T3Node $native.PlayerController LateUpdate PlayerController
$poison = Get-T3Statement $late 'if:CurrentPoisonMeterValue > 0f && base.healthHaver.GetDamageModifierForType(CoreDamageTypes.Poison) > 0f'
$install = Get-T3Member GoopCaptureHooks InstallGoopHooks
$source = @(
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'FriendlyGoopPoisonTests.cs'))
    'partial class GameActor {'
    (Get-T3Node $native.GameActor HandleGoopChecks GameActor).ToString()
    '} partial class DeadlyDeadlyGoopManager {'
    (Get-T3Node $native.DeadlyDeadlyGoopManager ProcessGameActor DeadlyDeadlyGoopManager).ToString()
    # Declare the decompiler's inline out variable before the lookup for C# 5.
    (Get-T3Node $native.DeadlyDeadlyGoopManager IsPositionInGoop DeadlyDeadlyGoopManager).ToString().Replace(
        'IntVector2 key =', 'GoopPositionData value; IntVector2 key =').Replace('out var value', 'out value')
    (Get-T3Node $native.DeadlyDeadlyGoopManager InitialGoopEffect DeadlyDeadlyGoopManager).ToString()
    (Get-T3Node $native.DeadlyDeadlyGoopManager EndGoopEffect DeadlyDeadlyGoopManager).ToString()
    '} partial class PlayerController {'
    '[MethodImpl(MethodImplOptions.NoInlining)] void LateUpdate() {'
    $poison.ToString()
    '} } namespace EtgMultiplayer { partial class EtgMultiplayerPlugin {'
    Get-T3Members GoopFriendly 'ShouldSuppressFriendlyGoopDamage friendlyGoopCells'
    Get-T3Members GoopCaptureHooks 'GoopProcessActorPrefix GoopEffectAllowed GoopPlayerStepAllowed
        EnforceFiniteGoopDecayAtCell IsFiniteGoopCell SanitizeGoopFadePeriod GoopApplyPlayerStep'
    # Run the installed LateUpdate hook, or the native branch alone on the pre-fix baseline.
    (Get-T3Owner GoopCaptureHooks EtgMultiplayerPlugin).Members |
        Where-Object { $_.Identifier.ValueText -like 'GoopPoison*' } | ForEach-Object { $_.ToString() }
    'void InstallMeterHook(Harmony harmony) {'
    $install.Body.Statements | Where-Object { $_.ToString().Contains('"LateUpdate"') } | ForEach-Object { $_.ToString() }
    '} } }'
) -join [Environment]::NewLine
$scratch = [IO.Directory]::CreateTempSubdirectory('goop-poison-').FullName
$fixture = Join-Path $scratch 'Poison.cs'
$exe = Join-Path $scratch 'Poison.exe'
try {
    [IO.File]::WriteAllText($fixture, $source)
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    & $csc /nologo /langversion:5 /optimize+ /nowarn:0649,0169 "/out:$exe" "/reference:$core/0Harmony.dll" $fixture (Get-T3Path LobbyRules)
    if ($LASTEXITCODE) { throw 'Poison fixture compilation failed' }
    & $exe $core
    if ($LASTEXITCODE) { throw 'Friendly poison meter regression' }
} finally {
    [IO.File]::Delete($fixture)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($scratch, $false)
}
