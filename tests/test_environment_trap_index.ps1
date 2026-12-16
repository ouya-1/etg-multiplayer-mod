#requires -Version 7.0
param([switch]$CompareBaseline)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$source = Join-Path $project 'src'
$run = Join-Path $project ('build/environment-trap-index-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$names = @('ClearTrapLookupCaches', 'FindTrap', 'FindHanging', 'FindCrushDoor', 'FindMineCartSwitch',
    'FindFlamePipe', 'FindBrazier', 'FindAlarmMushroom', 'cachedHangingTraps', 'cachedBasicTraps',
    'cachedCrushDoors', 'cachedFlamePipes', 'cachedBraziers')
$candidateNames = @('FloorTrapTargets', 'TrapIndexRefreshSeconds', 'trapIndexDungeon', 'trapIndexScenes', 'trapIndexRefreshAt',
    'trapIndexRoots', 'trapIndexScratch', 'cachedMineCartSwitches', 'cachedAlarmMushrooms',
    'RebuildTrapLookupCaches', 'FindFloorTrap', 'TryApplyQueuedEnvironmentTrapRequest', 'ApplyEnvironmentTrapRequest', 'FloorTrapStartedPostfix',
    'IndexFloorTrap', 'IsFloorTrapIdIndexed', 'SendEnvironmentAck', 'resolvingEnvironmentTrap')
$modes = if ($CompareBaseline) { 'baseline', 'candidate' } else { 'candidate' }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
foreach ($mode in $modes) {
    $modeDir = Join-Path $run $mode
    $null = New-Item -ItemType Directory -Path $modeDir
    $envPath = Join-Path $modeDir 'EtgMultiplayerEnvironment.cs'
    if ($mode -eq 'baseline') {
        git -C $project show 'db9d91da:src/EtgMultiplayerEnvironment.cs' | Set-Content -LiteralPath $envPath
        if ($LASTEXITCODE) { throw 'Missing baseline Environment source' }
        $modeNames = $names
        $defines = @('-define:ENV_TRAP_BASELINE')
    } else {
        $paths = & (Join-Path $PSScriptRoot '../tools/extract_product_members.ps1') -Source $source -Domain Environment -PathsOnly
        Copy-Item -LiteralPath $paths -Destination $modeDir
        $modeNames = $names + $candidateNames
        $defines = @()
    }
    $slice = Join-Path $modeDir 'TrapIndexSlice.cs'
    & (Join-Path $project 'tools/extract_product_members.ps1') -Source $modeDir -Out $slice -Usings Dungeonator -Members @{
        'EtgMultiplayerEnvironment.cs' = $modeNames
    }
    $pastSlice = Join-Path $modeDir 'PastFixtureSlice.cs'
    & (Join-Path $project 'tools/extract_product_members.ps1') -Source $source -Out $pastSlice -Usings Dungeonator -Members @{
        'EtgMultiplayerEnvironment.cs' = @('IsRoomOrAdjacent')
        'EtgMultiplayerPastScene.cs' = @('PastSceneSource')
    }
    $dll = Join-Path $modeDir "TrapIndex-$mode.dll"
    $sources = @($slice, $pastSlice, (Join-Path $source 'EtgMultiplayerTrapLookupCache.cs'),
        (Join-Path $source 'EtgMultiplayerPastSceneWire.cs'), (Join-Path $source 'EtgMultiplayerProtocol.cs'),
        (Join-Path $source 'EtgMultiplayerReliableStream.cs'), (Join-Path $source 'EtgMultiplayerTransactionLedger.cs'),
        (Join-Path $PSScriptRoot 'Floor5PastPerfCacheTests.cs'),
        (Join-Path $PSScriptRoot 'EnvironmentTrapIndexTests.cs'))
    if ($mode -eq 'candidate') {
        $sources += Join-Path $source 'EtgMultiplayerFloorScenes.cs'
        $sources += Join-Path $source 'EtgMultiplayerProjectileWire.cs'
    }
    & $compiler -nologo -utf8output -codepage:65001 -optimize+ -target:library "-out:$dll" @defines @sources
    if ($LASTEXITCODE) { throw "Trap index fixture compilation failed ($mode)" }
    $fixture = [Reflection.Assembly]::LoadFile($dll).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    Write-Output "TRAP-INDEX $mode"
    if ($mode -eq 'candidate') {
        if ($fixture.GetMethod('RunTrapIndexTests').Invoke($null, $null)) { throw 'Environment index test failed' }
        $method = $fixture.GetMethod('ApplyEnvironmentTrapRequest', [Reflection.BindingFlags]'Instance, NonPublic')
        $targetParameters = @{}
        foreach ($parameter in $method.GetParameters()) { $targetParameters[$parameter.Name] = $parameter.ParameterType.Name }
        $masterySource = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerMasteryHiddenFloor.cs'))
        $prefixNames = @([regex]::Matches($masterySource, 'harmony\.Patch\(applyTrap, prefix: new HarmonyMethod\(hooks, "(\w+)"\)\)') |
            ForEach-Object { $_.Groups[1].Value })
        if ($prefixNames.Count -ne 65 -or @($prefixNames | Sort-Object -CaseSensitive -Unique).Count -ne 65) {
            throw 'Expected 65 distinct trap Harmony registrations'
        }
        # The registration and the prefix need not be in the same partial file.
        . (Join-Path $project 'tools/test_input_index.ps1')
        $index = New-TestInputIndex -SourceDirectory $source
        $owner = $index.Compilation.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin')
        # Only syntax is needed: Unity types such as Vector2 are not referenced by this offline index.
        $byName = @{}
        foreach ($part in $owner.DeclaringSyntaxReferences) {
            foreach ($node in $part.GetSyntax([Threading.CancellationToken]::None).Members) {
                if ($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) { continue }
                $name = $node.Identifier.ValueText
                if ($name -cin $prefixNames) { $byName.Add($name, $node) }
            }
        }
        if ($byName.Count -ne $prefixNames.Count) { throw 'Incomplete trap Harmony prefix inventory' }
        $prefixes = $byName.Values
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
Write-Output "TRAP-INDEX-EVIDENCE $run"
