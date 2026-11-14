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
$null = New-Item -ItemType Directory -Path $Out
$game = if ($GameDirectory) { (Resolve-Path -LiteralPath $GameDirectory).Path } else { Split-Path -Parent $project }
$core = if ($HarmonyDirectory) { (Resolve-Path -LiteralPath $HarmonyDirectory).Path } else { Join-Path $game 'BepInEx/core' }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$files = @('EtgMultiplayerBossFlagProgress.cs', 'EtgMultiplayerProtocol.cs',
    'EtgMultiplayerTransportPolicy.cs', 'EtgMultiplayerReliableStream.cs')
$mutations = [ordered]@{
    None = $null
    NoIteratorHook = @('MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SetPersonalCharacterProgressFlag");',
        'MethodInfo replacement = setFlag;')
    NoPersonalConsumer = @('else if (packet[5] == 2) GameStatsManager.Instance.SetCharacterSpecificFlag(CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL, true);',
        'else if (packet[5] == 2) { }')
    HostRoleCopy = @('else if (packet[5] == 2) GameStatsManager.Instance.SetCharacterSpecificFlag(CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL, true);',
        'else if (packet[5] == 2) GameStatsManager.Instance.SetCharacterSpecificFlag(PlayableCharacters.Soldier, CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL, true);')
    ReplaySideEffect = @('if (!appliedBossFlagProgress.Contains(eventId))', 'if (true)')
    WrongKind = @('flag == CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL ? (byte)2 : (byte)10',
        'flag == CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL ? (byte)0 : (byte)10')
    MissingRecipientBinding = @('if (BitConverter.ToUInt32(packet, 12) != localOriginBinding) return;', '')
}
$result = [ordered]@{ status = 'INCOMPLETE'; source = $Source; nativeExecution = $false;
    boundary = 'Complete E9 product/protocol/policy, real Harmony on CLR fake iterator and actor, explicit session-character writer and peer/clock stand-ins. Parent 504 Main is not executed; no game assembly is referenced.';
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
        if ($mutation -ne 'None') {
            $productPath = Join-Path $caseSource 'EtgMultiplayerBossFlagProgress.cs'
            $text = [IO.File]::ReadAllText($productPath)
            $replacement = $mutations[$mutation]
            if ($text.Split([string[]]@($replacement[0]), [StringSplitOptions]::None).Count -ne 2) {
                throw "Mutation anchor is not unique: $mutation"
            }
            [IO.File]::WriteAllText($productPath, $text.Replace($replacement[0], $replacement[1]), [Text.UTF8Encoding]::new($false))
        }
        $executable = Join-Path $caseOut 'HellClearProgressTests.exe'
        $arguments = @('/nologo', '/noconfig',
            "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
            "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')", '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
            '/main:HellClearProgressTests', "/reference:$(Join-Path $caseOut '0Harmony.dll')", "/out:$executable")
        $arguments += @($files | ForEach-Object { Join-Path $caseSource $_ })
        $arguments += @((Join-Path $PSScriptRoot 'BossFlagProgressTests.cs'), (Join-Path $PSScriptRoot 'HellClearProgressTests.cs'))
        $case = [ordered]@{ mutation = $mutation; compileCommand = @($compiler) + $arguments }
        $compile = @(& $compiler @arguments 2>&1)
        $case.compileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines((Join-Path $caseOut 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
        if ($case.compileExit -ne 0) { throw "Fixture compilation failed: $mutation" }
        $output = @(& $executable 2>&1)
        $case.testExit = $LASTEXITCODE
        [IO.File]::WriteAllLines((Join-Path $caseOut 'test.log'), [string[]]$output, [Text.UTF8Encoding]::new($false))
        $case.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
        $case.failures = @($output | Where-Object { $_ -match '^FAIL ' })
        $result.cases += $case
        if ($mutation -eq 'None') {
            if ($case.testExit -ne 0 -or $case.failures.Count -ne 0 -or $case.checks -eq 0) {
                throw 'Positive fixture failed; see None/test.log.'
            }
        }
        elseif ($case.testExit -ne 1 -or $case.failures.Count -eq 0) { throw "Negative control did not fail normally: $mutation" }
        Write-Output ("HELL_CLEAR_PROGRESS mutation={0} checks={1} failures={2} compile={3} test={4}" -f
            $mutation, $case.checks, $case.failures.Count, $case.compileExit, $case.testExit)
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
