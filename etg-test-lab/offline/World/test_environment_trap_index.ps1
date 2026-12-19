#requires -Version 7.0
param([switch]$CompareBaseline)

$ErrorActionPreference = 'Stop'
$project = (Join-Path $PSScriptRoot '../../..')
$source = Join-Path $project 'src'
. (Join-Path $project 'tools/test_input_index.ps1')
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($item in Get-EtgmSourceFile $source) { $byLeaf.Add($item.Name, $item.FullName) }
. (Join-Path $PSScriptRoot 'test_v8_c1_environment_attribution.ps1')
$names = @('ClearTrapLookupCaches', 'FindTrap', 'FindHanging', 'FindCrushDoor', 'FindMineCartSwitch',
    'FindFlamePipe', 'FindBrazier', 'FindAlarmMushroom', 'cachedHangingTraps', 'cachedBasicTraps',
    'cachedCrushDoors', 'cachedFlamePipes', 'cachedBraziers')
$candidateNames = @('FloorTrapTargets', 'TrapIndexRefreshSeconds', 'trapIndexDungeon', 'trapIndexScenes', 'trapIndexRefreshAt',
    'trapIndexRoots', 'trapIndexScratch', 'cachedMineCartSwitches', 'cachedAlarmMushrooms',
    'RebuildTrapLookupCaches', 'FindFloorTrap', 'TryApplyQueuedEnvironmentTrapRequest', 'ApplyEnvironmentTrapRequest', 'FloorTrapStartedPostfix',
    'IndexFloorTrap', 'IsFloorTrapIdIndexed', 'SendEnvironmentAck')
$modes = if ($CompareBaseline) { 'baseline', 'candidate' } else { 'candidate' }
$environment = & (Join-Path $project 'tools/extract_product_members.ps1') -Source $source -Domain Environment
$past = [IO.File]::ReadAllText($byLeaf.get_Item('EtgMultiplayerPastScene.cs'))
foreach ($mode in $modes) {
    $modeNames = $names
    $defines = @()
    $inputSource = $environment
    if ($mode -eq 'baseline') {
        $inputSource = (git -C $project show 'db9d91da:src/EtgMultiplayerEnvironment.cs') -join [Environment]::NewLine
        if ($LASTEXITCODE) { throw 'Missing baseline Environment source' }
        $defines = @('ENV_TRAP_BASELINE')
    } else { $modeNames += $candidateNames }
    $body = @(Get-C1Members $inputSource $modeNames)
    $body += Get-C1Members $environment 'IsRoomOrAdjacent'
    $body += Get-C1Members $past 'PastSceneSource'
    $slice = 'using System; using System.Collections.Generic; using UnityEngine; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
        ($body -join [Environment]::NewLine) + '} }'
    $sources = @($byLeaf.get_Item('EtgMultiplayerTrapLookupCache.cs'),
        $byLeaf.get_Item('EtgMultiplayerPastSceneWire.cs'), $byLeaf.get_Item('EtgMultiplayerProtocol.cs'),
        $byLeaf.get_Item('EtgMultiplayerReliableStream.cs'), $byLeaf.get_Item('EtgMultiplayerTransactionLedger.cs'),
        (Join-Path $PSScriptRoot 'Floor5PastPerfCacheTests.cs'),
        (Join-Path $PSScriptRoot 'EnvironmentTrapIndexTests.cs'))
    if ($mode -eq 'candidate') {
        $sources += $byLeaf.get_Item('EtgMultiplayerFloorScenes.cs')
        $sources += $byLeaf.get_Item('EtgMultiplayerProjectileWire.cs')
        # The fixture owns the ledger and ACK counter. Project the moved request slot
        # onto that same instance without changing the extracted trap methods.
        $state = [IO.File]::ReadAllText($byLeaf.get_Item('EtgMultiplayerEnvironmentState.cs'))
        $slot = [regex]::Matches($state, '(?m)^\s*internal EtgMultiplayerPlugin\.(PendingEnvironmentRequest resolvingEnvironmentTrap;)')
        if ($slot.Count -ne 1) { throw 'Expected one EnvironmentState trap request slot' }
        $sources += $byLeaf.get_Item('EtgMultiplayerEnvironmentAttributionCore.cs')
        $slice += @"
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
    private EtgMultiplayerPlugin environmentState { get { return this; } }
    private $($slot[0].Groups[1].Value)
} }
"@
    }
    $texts = @($slice) + @(foreach ($path in $sources) { [IO.File]::ReadAllText($path) })
    $fixture = (New-C1Assembly $texts $defines).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    Write-Output "TRAP-INDEX $mode"
    if ($mode -eq 'candidate') {
        if ($fixture.GetMethod('RunTrapIndexTests').Invoke($null, $null)) { throw 'Environment index test failed' }
        $method = $fixture.GetMethod('ApplyEnvironmentTrapRequest', [Reflection.BindingFlags]'Instance, NonPublic')
        $targetParameters = @{}
        foreach ($parameter in $method.GetParameters()) { $targetParameters[$parameter.Name] = $parameter.ParameterType.Name }
        # Resolve installers and prefix declarations across all plugin partials.
        $index = New-TestInputIndex -SourceDirectory $source
        $owner = $index.Compilation.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin')
        # Only syntax is needed: Unity types such as Vector2 are not referenced by this offline index.
        $installers = 'InstallMasteryTrapAndReplayHooks','InstallMasteryStatusAndCollisionHooks','InstallMasteryCaptureAndStunHooks'
        $methods = @{}
        foreach ($part in $owner.DeclaringSyntaxReferences) {
            foreach ($node in $part.GetSyntax([Threading.CancellationToken]::None).Members) {
                if ($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) { continue }
                $name = $node.Identifier.ValueText
                if ($name -cin $installers -or $name.EndsWith('Prefix')) { $methods[$name] += @($node) }
            }
        }
        $prefixNames = @(foreach ($installer in $installers) {
            if ($methods[$installer].Count -ne 1) { throw "Missing or ambiguous trap installer: $installer" }
            foreach ($call in $methods[$installer][0].DescendantNodes()) {
                if ($call -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
                    $call.ToString() -cmatch '^harmony\.Patch\(applyTrap,\s*prefix:\s*new HarmonyMethod\(hooks,\s*"(\w+)"\)\)$') {
                    $Matches[1]
                }
            }
        })
        if ($prefixNames.Count -ne 65 -or @($prefixNames | Sort-Object -CaseSensitive -Unique).Count -ne 65) {
            throw 'Expected 65 distinct trap Harmony registrations'
        }
        $prefixes = @(foreach ($name in $prefixNames) {
            if ($methods[$name].Count -ne 1) { throw "Missing or ambiguous trap prefix: $name" }
            $methods[$name][0]
        })
        $aliases = @{ int = 'Int32'; uint = 'UInt32'; byte = 'Byte'; 'byte[]' = 'Byte[]' }
        foreach ($prefix in $prefixes) {
            foreach ($parameter in $prefix.ParameterList.Parameters) {
                $name = $parameter.Identifier.ValueText
                if ($name -ceq '__instance') { continue }
                $type = $parameter.Type.ToString()
                if ($aliases.ContainsKey($type)) { $type = $aliases[$type] }
                if ($targetParameters[$name] -cne $type) { throw "Trap prefix $($prefix.Identifier) cannot bind $name ($type)" }
            }
        }
        Write-Output "TRAP_HARMONY_BINDINGS prefixes=$($prefixes.Count)"
    }
    $result = $fixture.GetMethod('RunTrapIndexBenchmark').Invoke($null, @(($mode -eq 'baseline')))
    if ($result) { throw "Trap index benchmark failed ($mode, check $result)" }
}
Write-Output 'TRAP-INDEX C#5 CoreCLR in memory'
