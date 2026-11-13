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
    MissingRoleSource = @('MethodInfo flagReplacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SetStoryPastFlag");',
        'MethodInfo flagReplacement = setFlag;')
    MissingStatSource = @('MethodInfo statReplacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RegisterStoryPastStat");',
        'MethodInfo statReplacement = register;')
    WrongGuideKind = @('character == PlayableCharacters.Guide ? (byte)8',
        'character == PlayableCharacters.Guide ? (byte)7')
    MissingGuideWorld = @('GungeonFlags.BOSSKILLED_SOLDIER_PAST, GungeonFlags.BOSSKILLED_GUIDE_PAST',
        'GungeonFlags.BOSSKILLED_SOLDIER_PAST')
    WrongConsumerRole = @('else if (packet[5] == 8) GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Guide, CharacterSpecificGungeonFlags.KILLED_PAST, true);',
        'else if (packet[5] == 8) GameStatsManager.Instance.SetCharacterSpecificFlag(CharacterSpecificGungeonFlags.KILLED_PAST, true);')
    MissingStatConsumer = @('else manager.RegisterStatChange(TrackedStats.TIMES_KILLED_PAST, 1f);', 'else { }')
    HostNoSessionPublishes = @("if (!hasSession || plugin == null || !plugin.sessionStarted || plugin.IsClient) return;`n            plugin.PublishBossFlagProgress((int)TrackedStats.TIMES_KILLED_PAST, 5);",
        "if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;`n            plugin.PublishBossFlagProgress((int)TrackedStats.TIMES_KILLED_PAST, 5);")
    ClientNoSessionConsumed = @('if (!manager.IsInSession) return;', '')
    DuplicateSideEffect = @('if (!appliedBossFlagProgress.Contains(eventId))', 'if (true)')
    WrongPastAmount = @('else manager.RegisterStatChange(TrackedStats.TIMES_KILLED_PAST, 1f);',
        'else manager.RegisterStatChange(TrackedStats.TIMES_KILLED_PAST, 2f);')
    MissingBinding = @('if (BitConverter.ToUInt32(packet, 12) != localOriginBinding) return;', '')
    ReplayFenceDisabled = @('get { return IsClient && guideEndingMoveNextDepth != 0 && guideEndingReplay != null; }',
        'get { return false; }')
}
$replaySource = [IO.File]::ReadAllText((Join-Path $Source 'EtgMultiplayerGuideDeathReplay.cs'))
$entryStart = $replaySource.IndexOf('        public static bool GuideClientEndingPrefix(')
$entryEnd = $replaySource.IndexOf('        // GuidePastController.HandleDogGoingNuts', $entryStart)
$prefixStart = $replaySource.IndexOf('        private bool GuideAuthorityWriteActive')
$prefixEnd = $replaySource.IndexOf('        // GuidePastController.Start hides', $prefixStart)
if ($entryStart -lt 0 -or $entryEnd -le $entryStart -or $prefixStart -lt 0 -or $prefixEnd -le $prefixStart) {
    throw 'Existing Guide entry and writer prefix spans were not found.'
}
$prefixSource = 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    $replaySource.Substring($entryStart, $entryEnd - $entryStart) +
    $replaySource.Substring($prefixStart, $prefixEnd - $prefixStart) + '} }'
$result = [ordered]@{ status = 'INCOMPLETE'; source = $Source; nativeExecution = $false;
    boundary = 'Complete E9/protocol/policy/reliable-stream and exact current Guide entry/three writer prefix bodies. Real Harmony patches CLR stand-ins in two orders. Native director, GSM/account/side effects, replay advancement, transport and clocks are explicit stand-ins. No game module is referenced; parent Mains do not run.';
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
        foreach ($name in $files) {
            Copy-Item -LiteralPath (Join-Path $Source $name) -Destination (Join-Path $caseSource $name)
        }
        $prefixPath = Join-Path $caseSource 'GuideReplayPrefixes.cs'
        [IO.File]::WriteAllText($prefixPath, $prefixSource, [Text.UTF8Encoding]::new($false))
        if ($mutation -ne 'None') {
            $productPath = $(if ($mutation -eq 'ReplayFenceDisabled') { $prefixPath } else { Join-Path $caseSource 'EtgMultiplayerBossFlagProgress.cs' })
            $text = [IO.File]::ReadAllText($productPath).Replace("`r`n", "`n")
            $replacement = $mutations[$mutation]
            if ($text.Split([string[]]@($replacement[0]), [StringSplitOptions]::None).Count -ne 2) {
                throw "Mutation anchor is not unique: $mutation"
            }
            [IO.File]::WriteAllText($productPath, $text.Replace($replacement[0], $replacement[1]), [Text.UTF8Encoding]::new($false))
        }
        $executable = Join-Path $caseOut 'HunterPastProgressTests.exe'
        $arguments = @('/nologo', '/noconfig',
            "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
            "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')", '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
            '/main:HunterPastProgressTests', "/reference:$(Join-Path $caseOut '0Harmony.dll')", "/out:$executable")
        $arguments += @($files | ForEach-Object { Join-Path $caseSource $_ })
        $arguments += @($prefixPath, (Join-Path $PSScriptRoot 'BossFlagProgressTests.cs'),
            (Join-Path $PSScriptRoot 'HellClearProgressTests.cs'), (Join-Path $PSScriptRoot 'HunterPastProgressTests.cs'))
        $compile = @(& $compiler @arguments 2>&1)
        $compileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines((Join-Path $caseOut 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
        if ($compileExit -ne 0) { throw "Fixture compilation failed: $mutation" }
        foreach ($order in @('story-first', 'world-first')) {
            $case = [ordered]@{ mutation = $mutation; order = $order; compileExit = $compileExit }
            $output = @(& $executable $order 2>&1)
            $case.testExit = $LASTEXITCODE
            [IO.File]::WriteAllLines((Join-Path $caseOut "$order.log"), [string[]]$output, [Text.UTF8Encoding]::new($false))
            $case.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
            $case.failures = @($output | Where-Object { $_ -match '^FAIL ' })
            $result.cases += $case
            if ($mutation -eq 'None') {
                if ($case.testExit -ne 0 -or $case.failures.Count -ne 0 -or $case.checks -eq 0) {
                    throw "Positive fixture failed: $order"
                }
            }
            elseif ($case.testExit -ne 1 -or $case.failures.Count -eq 0) { throw "Negative control did not fail normally: $mutation/$order" }
            Write-Output ("HUNTER_PAST_PROGRESS mutation={0} order={1} checks={2} failures={3} compile={4} test={5}" -f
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
