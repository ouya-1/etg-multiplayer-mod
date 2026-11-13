param(
    [string]$GameDirectory = '',
    [string]$HarmonyDirectory = '',
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$main = $project
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\'
if (-not $Out.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a new TEMP directory.' }
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$tracked = @(git -C $main status --porcelain --untracked-files=no).Count
$etg = @(Get-Process -Name EtG -ErrorAction SilentlyContinue).Count
$compilers = @(Get-Process -Name csc -ErrorAction SilentlyContinue).Count
if ($tracked -ne 0 -or $etg -ne 0 -or $compilers -ne 0) { throw 'Read-only busy boundary.' }
$null = New-Item -ItemType Directory -Path $Out
$game = if ($GameDirectory) { (Resolve-Path -LiteralPath $GameDirectory).Path } else { Split-Path -Parent $project }
$core = if ($HarmonyDirectory) { (Resolve-Path -LiteralPath $HarmonyDirectory).Path } else { Join-Path $game 'BepInEx/core' }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$files = @('EtgMultiplayerBossFlagProgress.cs', 'EtgMultiplayerProtocol.cs',
    'EtgMultiplayerTransportPolicy.cs', 'EtgMultiplayerReliableStream.cs')
$mutations = [ordered]@{
    None = $null
    MissingPersonalSource = @('MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SetPersonalCharacterProgressFlag");',
        'MethodInfo replacement = setFlag;')
    WrongPersonalKind = @('flag == CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL ? (byte)2 : (byte)10',
        'flag == CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL ? (byte)2 : (byte)9')
    MissingBulletWorld = @('GungeonFlags.BOSSKILLED_ROBOT_PAST, GungeonFlags.BOSSKILLED_BULLET_PAST', 'GungeonFlags.BOSSKILLED_ROBOT_PAST')
    WrongFixedBulletConsumer = @('else if (packet[5] == 10) GameStatsManager.Instance.SetCharacterSpecificFlag(CharacterSpecificGungeonFlags.KILLED_PAST, true);',
        'else if (packet[5] == 10) GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Bullet, CharacterSpecificGungeonFlags.KILLED_PAST, true);')
    InventedPastCount = @('manager.SetCharacterSpecificFlag(flag, value);',
        'manager.SetCharacterSpecificFlag(flag, value); manager.RegisterStatChange(TrackedStats.TIMES_KILLED_PAST, 1f);')
    DuplicateSideEffect = @('if (!appliedBossFlagProgress.Contains(eventId))', 'if (true)')
    MissingBinding = @('if (BitConverter.ToUInt32(packet, 12) != localOriginBinding) return;', '')
    ClientSceneGateDisabled = @('return plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.pastSceneApplyingControl;', 'return true;')
    GunonGateDisabled = @('if (plugin == null || !plugin.IsClient || __instance == null', 'if (true || plugin == null || !plugin.IsClient || __instance == null')
}
$pastSource = [IO.File]::ReadAllText((Join-Path $Source 'EtgMultiplayerPastScene.cs'))
$pastStart = $pastSource.IndexOf('        public static bool PastSceneClientDirectorPrefix(')
$pastEnd = $pastSource.IndexOf('        public static bool PastSceneFogUpdatePrefix(', $pastStart)
$gunonSource = [IO.File]::ReadAllText((Join-Path $Source 'EtgMultiplayerGunonDeathReplay.cs'))
$gunonStart = $gunonSource.IndexOf('        public static bool GunonClientEndingPrefix(')
$gunonEnd = $gunonSource.IndexOf('        // Drives a native coroutine', $gunonStart)
if ($pastStart -lt 0 -or $pastEnd -le $pastStart -or $gunonStart -lt 0 -or $gunonEnd -le $gunonStart) {
    throw 'Existing client prefix spans were not found.'
}
$prefixSource = 'using System; using System.Collections; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    $pastSource.Substring($pastStart, $pastEnd - $pastStart) +
    $gunonSource.Substring($gunonStart, $gunonEnd - $gunonStart) + '} }'
$result = [ordered]@{ status = 'INCOMPLETE'; source = $Source; nativeExecution = $false;
    boundary = 'Complete E9/protocol/policy/reliable-stream and exact existing Gunon/PastScene client prefix bodies. Installed HarmonyX 2.9 runs both prefixes before combining their skip decisions in either order. Gunon lease/visual scheduler, GSM/account/side effects, director, transport and clocks are stand-ins. Neither order may execute the original client ledger writer. No game module or parent Main executes.';
    cases = @() }
try {
    foreach ($mutation in $mutations.Keys) {
        $tracked = @(git -C $main status --porcelain --untracked-files=no).Count
        $etg = @(Get-Process -Name EtG -ErrorAction SilentlyContinue).Count
        $compilers = @(Get-Process -Name csc -ErrorAction SilentlyContinue).Count
        if ($tracked -ne 0 -or $etg -ne 0 -or $compilers -ne 0) { throw 'Read-only busy boundary.' }
        $caseOut = Join-Path $Out $mutation
        $null = New-Item -ItemType Directory -Path $caseOut
        foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
            Copy-Item -LiteralPath (Join-Path $core $name) -Destination (Join-Path $caseOut $name)
        }
        $caseSource = Join-Path $caseOut 'source'
        $null = New-Item -ItemType Directory -Path $caseSource
        foreach ($name in $files) { Copy-Item -LiteralPath (Join-Path $Source $name) -Destination (Join-Path $caseSource $name) }
        $prefixPath = Join-Path $caseSource 'BulletClientPrefixes.cs'
        [IO.File]::WriteAllText($prefixPath, $prefixSource, [Text.UTF8Encoding]::new($false))
        if ($mutation -ne 'None') {
            $productPath = $(if ($mutation -in @('ClientSceneGateDisabled', 'GunonGateDisabled')) { $prefixPath } else { Join-Path $caseSource 'EtgMultiplayerBossFlagProgress.cs' })
            $text = [IO.File]::ReadAllText($productPath).Replace("`r`n", "`n")
            $replacement = $mutations[$mutation]
            if ($text.Split([string[]]@($replacement[0]), [StringSplitOptions]::None).Count -ne 2) { throw "Mutation anchor is not unique: $mutation" }
            [IO.File]::WriteAllText($productPath, $text.Replace($replacement[0], $replacement[1]), [Text.UTF8Encoding]::new($false))
        }
        $executable = Join-Path $caseOut 'BulletPastProgressTests.exe'
        $arguments = @('/nologo', '/noconfig',
            "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
            "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')", '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
            '/main:BulletPastProgressTests', "/reference:$(Join-Path $caseOut '0Harmony.dll')", "/out:$executable")
        $arguments += @($files | ForEach-Object { Join-Path $caseSource $_ })
        $arguments += @($prefixPath, (Join-Path $PSScriptRoot 'BossFlagProgressTests.cs'),
            (Join-Path $PSScriptRoot 'HellClearProgressTests.cs'), (Join-Path $PSScriptRoot 'BulletPastProgressTests.cs'))
        $compile = @(& $compiler @arguments 2>&1)
        $compileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines((Join-Path $caseOut 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
        if ($compileExit -ne 0) { throw "Fixture compilation failed: $mutation" }
        foreach ($order in @('gunon-first', 'scene-first')) {
            $case = [ordered]@{ mutation = $mutation; order = $order; compileExit = $compileExit }
            $output = @(& $executable $order 2>&1)
            $case.testExit = $LASTEXITCODE
            [IO.File]::WriteAllLines((Join-Path $caseOut "$order.log"), [string[]]$output, [Text.UTF8Encoding]::new($false))
            $case.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
            $case.failures = @($output | Where-Object { $_ -match '^FAIL ' })
            $result.cases += $case
            if ($mutation -eq 'None') {
                if ($case.testExit -ne 0 -or $case.failures.Count -ne 0 -or $case.checks -eq 0) { throw "Positive fixture failed: $order" }
            }
            elseif ($case.testExit -ne 1 -or $case.failures.Count -eq 0) { throw "Negative control did not fail normally: $mutation/$order" }
            Write-Output ("BULLET_PAST_PROGRESS mutation={0} order={1} checks={2} failures={3} compile={4} test={5}" -f
                $mutation, $order, $case.checks, $case.failures.Count, $compileExit, $case.testExit)
        }
    }
    $result.status = 'PASS_OFFLINE_NOT_NATIVE'
}
catch {
    $result.failure = $_.Exception.Message
    throw
}
finally {
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
exit 0
