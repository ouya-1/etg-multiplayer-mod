#requires -Version 7.0
# Standalone M6 offline tests. No Unity process, network, build directory or temporary binaries.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5).WithPreprocessorSymbols([string[]]@('M6'))
$trees = @{}
$world = 'src/World/EtgMultiplayer'
$items = 'src/Gameplay/ItemsAndOther/EtgMultiplayer'
$net = 'src/Networking/EtgMultiplayer'
$files = @{
    env = "${world}Environment.cs"; views = "${world}EnvironmentReplayViews.cs"
    identity = "${world}EnvironmentIdentityIndex.cs"; scene = "${world}EnvironmentSceneObjects.cs"
    estate = "${world}EnvironmentState.cs"; fuse = "${world}TrapAndFuseRules.cs"
    carry = "${world}ChestCarrySource.cs"; reconnect = "${items}CompatChestReconnect.cs"
    custom = "${items}CompatCustomChest.cs"; guns = "${items}CompatShadowGuns.cs"
    weapons = "${items}Weapons.cs"; wstate = "${items}WeaponsState.cs"
    shadow = 'src/Presentation/EtgMultiplayerShadowPlayer.cs'
    shots = 'src/Gameplay/Combat/EtgMultiplayerPlayerShots.cs'
    pulse = "${net}WeaponDescriptorWire.cs"; lease = "${items}PlayerShotLease.cs"
    wire = "${net}ProjectileWire.cs"; reconnectTest = 'tests/CompatChestReconnectTests.cs'
    envTest = 'tests/EnvironmentTerminalReplayTests.cs'; volleyTest = 'tests/PlayerShotRelayTests.cs'
}
function Parse-M6([string] $source, [string] $name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $opts, $name)
    $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity -eq 'Error' })
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    return $tree
}
foreach ($key in $files.Keys) {
    $path = $files[$key]
    $trees[$key] = Parse-M6 ([IO.File]::ReadAllText((Join-Path $root $path))) $path
}
# Slice named declarations, not line ranges. Keep the bodies exactly as in the worktree.
function Members-M6([string] $key, [string] $names) {
    $types = $trees[$key].GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
    }
    foreach ($name in $names.Split(' ', [StringSplitOptions]::RemoveEmptyEntries)) {
        $selected = @($types.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            } else { $_.Identifier.ValueText -ceq $name }
        })
        if ($selected.Count -ne 1) { throw "$key.$name matched $($selected.Count) members" }
        $selected[0].ToString()
    }
}
$references = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($path in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator)) {
        if ([IO.Path]::GetFileName($path) -match '^(System(\..+)?|netstandard|mscorlib)\.dll$') {
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)
        }
    }
)
function Run-M6([string] $name, [string[]] $sources, [string[]] $members, [string] $imports) {
    $code = "using System; using System.Collections.Generic; using UnityEngine; $imports
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
$($members -join [Environment]::NewLine)
} }"
    $units = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
        Parse-M6 $code "$name.cs"
        foreach ($source in $sources) { $trees[$source] }
    )
    $settings = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
        ($name + [guid]::NewGuid().ToString('N')), $units, $references, $settings)
    $image = [IO.MemoryStream]::new()
    try {
        $emitted = $compilation.Emit($image)
        if (!$emitted.Success) {
            throw (($emitted.Diagnostics | Where-Object { $_.Severity -eq 'Error' }) -join [Environment]::NewLine)
        }
        $entry = [Reflection.Assembly]::Load($image.ToArray()).EntryPoint
        if ($entry.Invoke($null, $null) -ne 0) { throw "$name failed" }
    } finally { $image.Dispose() }
}
$chest = @(
    Members-M6 env 'ChestEnd ChestEndFor ChestTerminalView MsgEnvironmentState EnvironmentPacketSize ChestFuseDuration EnvironmentMinor EnvironmentMajor EnvironmentObject EnvironmentTableSpawn EnvironmentTrap EnvironmentAlive EnvironmentBroken EnvironmentSpawned EnvironmentOpened EnvironmentTriggered EnvironmentFlipDirectionOffset EnvironmentColumn EnvironmentColumnCracked EnvironmentPedestal'
    Members-M6 carry 'EnvironmentChestCarried'
    Members-M6 fuse 'EnvironmentChestFuseLit EnvironmentChestFuseKilled EnvironmentChestFuseExploded EnvironmentChestMimicTransformed IsChestFuseStatus'
    Members-M6 identity 'CurrentChestEnd ChestLedgerEnd'
    Members-M6 views 'BuildEnvironmentStatePacket HandleEnvironmentState TryReplayMajorHitPoints TryReplayBrokenMajor ClampMajorBreakDirection'
    Members-M6 scene 'ChestTerminalSpawnPostfix GuardChestSpawn ChestBreakAnimation ChestClip ChestView StopChestIdle TrackChestEnd RepairChestView RepairTerminalChests ReplayRetiredChestCarry TryReplayBrokenChest TryReplayChestOpen TryReplayChestFuse'
)
Run-M6 'Chest' @('wire','reconnect','custom','reconnectTest','envTest') $chest 'using Dungeonator;'
$volley = @(
    Members-M6 guns 'firedShotSources EncodeForcedRelaySource DecodeShotSourceId IsShadowEligibleSource CanShadowDirectShot RememberFiredShot ConfirmDirectShadowShot ForgetFiredShot PlayerShotSourceId ShadowDrawsPlayerShot'
    Members-M6 weapons 'ShadowShotHand PhaseIdle PhaseFire PhaseSlash ShadowShotBit'
    Members-M6 pulse 'ShadowShotPulse'
    Members-M6 shadow 'ShadowPlayerGunsEnabled TakeShadowShot'
    Members-M6 shots 'BuildPlayerShotPacket MsgPlayerShots MsgPlayerShotEnds PlayerShotRecordSize PlayerShotDerivedVisual CloneShotSource820'
    Members-M6 lease 'PlayerShotHeaderSize'
)
Run-M6 'Volley' @('wire','volleyTest') $volley ''
$drive = Members-M6 shadow 'DriveShadowGun'
$created = Members-M6 shots 'PlayerShotCreated'
$receive = Members-M6 views 'TryReplayEnvironmentState'
if ($drive -notmatch 'TakeShadowShot\(state, operationId, ref lastShot\)' -or $drive -notmatch 'held = isBeamGun' -or
    $trees.shadow.ToString() -match 'DynamicRelayLatchSeconds|DynamicRelayUntil' -or
    $created -notmatch '(?s)ConfirmDirectShadowShot\(p\).*CaptureLocalPlayerShot\(p\)' -or
    $receive -notmatch 'TryReplayBrokenMajor' -or $receive -notmatch 'TryReplayBrokenChest' -or
    $trees.env.ToString() -notmatch 'RepairTerminalChests\(\)' -or
    $trees.env.ToString() -notmatch 'chestTerminalViews.Clear\(\)') { throw 'M6 runtime wiring mismatch' }
Write-Output "M6 PASS CSharp5 Roslyn in-memory; parsed=$($trees.Count); nativeUnity=false; transport=false"
