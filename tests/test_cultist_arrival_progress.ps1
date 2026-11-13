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
    MissingStartSource = @('if (plugin.hosting) __instance.StartCoroutine(ShareCoopPastArrival());', '')
    AddedOpponentGate = @('if (plugin.hosting) __instance.StartCoroutine(ShareCoopPastArrival());',
        'if (plugin.hosting && plugin.peers.Count > 0) __instance.StartCoroutine(ShareCoopPastArrival());')
    EarlyFlagBeforeYield = @('yield return null;',
        'SetSharedBossFlag(GameStatsManager.Instance, GungeonFlags.COOP_PAST_REACHED, true); yield return null;')
    ClientProducesArrival = @('if (plugin.hosting) __instance.StartCoroutine(ShareCoopPastArrival());',
        'if (true) __instance.StartCoroutine(ShareCoopPastArrival());')
    MissingReachWorld = @('GungeonFlags.COOP_PAST_REACHED, GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK',
        'GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK')
    MissingSunlightWorld = @('GungeonFlags.COOP_PAST_REACHED, GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK',
        'GungeonFlags.COOP_PAST_REACHED')
    MissingNativeWorldSource = @('MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SetSharedBossFlag");',
        'MethodInfo replacement = setFlag;')
    ReversedArrivalOrder = @("SetSharedBossFlag(GameStatsManager.Instance, GungeonFlags.COOP_PAST_REACHED, true);`n            SetSharedBossFlag(GameStatsManager.Instance, GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK, true);",
        "SetSharedBossFlag(GameStatsManager.Instance, GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK, true);`n            SetSharedBossFlag(GameStatsManager.Instance, GungeonFlags.COOP_PAST_REACHED, true);")
    InventedCultistCompletion = @('SetSharedBossFlag(GameStatsManager.Instance, GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK, true);',
        'SetSharedBossFlag(GameStatsManager.Instance, GungeonFlags.ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK, true); GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.CoopCultist, CharacterSpecificGungeonFlags.KILLED_PAST, true);')
    DuplicateSideEffect = @('if (!appliedBossFlagProgress.Contains(eventId))', 'if (true)')
    MissingBinding = @('if (BitConverter.ToUInt32(packet, 12) != localOriginBinding) return;', '')
}
$duelSource = [IO.File]::ReadAllText((Join-Path $Source 'EtgMultiplayerCoopPastDuel.cs'))
$duelStart = $duelSource.IndexOf('        private void InstallCoopPastDuelHooks(')
$duelEnd = $duelSource.IndexOf('        private void TickCoopPastDuel(', $duelStart)
if ($duelStart -lt 0 -or $duelEnd -le $duelStart) { throw 'Existing lifecycle and new arrival span was not found.' }
$lifecycleSource = 'using System; using System.Collections; using System.Reflection; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    $duelSource.Substring($duelStart, $duelEnd - $duelStart) + '} }'
$lifecycleMutations = @('MissingStartSource', 'AddedOpponentGate', 'EarlyFlagBeforeYield', 'ClientProducesArrival',
    'ReversedArrivalOrder', 'InventedCultistCompletion')
$result = [ordered]@{ status = 'INCOMPLETE'; source = $Source; nativeExecution = $false;
    boundary = 'Complete E9/protocol/policy/reliable-stream plus exact duel lifecycle installer, four prefixes, suppression, scene predicate and arrival iterator. Real Harmony patches fake controller Start/Intro and MoveNext in both installation orders. Scheduler, GSM/side effects, account, scene and transport are stand-ins; gameplay next-match behavior is source/IL-only, not exercised here. No game module or parent Main executes.';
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
        $lifecyclePath = Join-Path $caseSource 'CultistArrivalLifecycle.cs'
        [IO.File]::WriteAllText($lifecyclePath, $lifecycleSource, [Text.UTF8Encoding]::new($false))
        if ($mutation -ne 'None') {
            $productPath = $(if ($mutation -in $lifecycleMutations) { $lifecyclePath } else { Join-Path $caseSource 'EtgMultiplayerBossFlagProgress.cs' })
            $text = [IO.File]::ReadAllText($productPath).Replace("`r`n", "`n")
            $replacement = $mutations[$mutation]
            if ($text.Split([string[]]@($replacement[0]), [StringSplitOptions]::None).Count -ne 2) { throw "Mutation anchor is not unique: $mutation" }
            [IO.File]::WriteAllText($productPath, $text.Replace($replacement[0], $replacement[1]), [Text.UTF8Encoding]::new($false))
        }
        $executable = Join-Path $caseOut 'CultistArrivalProgressTests.exe'
        $arguments = @('/nologo', '/noconfig',
            "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
            "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')", '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
            '/main:CultistArrivalProgressTests', "/reference:$(Join-Path $caseOut '0Harmony.dll')", "/out:$executable")
        $arguments += @($files | ForEach-Object { Join-Path $caseSource $_ })
        $arguments += @($lifecyclePath, (Join-Path $PSScriptRoot 'BossFlagProgressTests.cs'),
            (Join-Path $PSScriptRoot 'HellClearProgressTests.cs'), (Join-Path $PSScriptRoot 'CultistArrivalProgressTests.cs'))
        $compile = @(& $compiler @arguments 2>&1)
        $compileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines((Join-Path $caseOut 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
        if ($compileExit -ne 0) { throw "Fixture compilation failed: $mutation" }
        foreach ($order in @('duel-first', 'world-first')) {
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
            Write-Output ("CULTIST_ARRIVAL_PROGRESS mutation={0} order={1} checks={2} failures={3} compile={4} test={5}" -f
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
