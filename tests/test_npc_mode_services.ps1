param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [string]$SourceRevision,
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) ('build/npc-mode-services-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$core = Join-Path $game 'BepInEx/core'
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($out) -ne (Join-Path $project 'build')) { throw 'OUTPUT_MUST_BE_DIRECT_BUILD_CHILD' }
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_EXISTS' }
function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "OUTPUT_REPARSE_ANCESTOR: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
Assert-NoReparse $out
function Source-Text([string]$RelativePath, [switch]$Optional) {
    if ($SourceRevision) {
        $listed = & git -C $project ls-tree --name-only $SourceRevision -- $RelativePath
        if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_READ_FAILED: $SourceRevision" }
        if (-not $listed -and $Optional) { return '' }
        $text = & git -C $project show "${SourceRevision}:${RelativePath}"
        if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_FILE_MISSING: $RelativePath" }
        return $text -join "`n"
    }
    $path = Join-Path $project $RelativePath
    if ($Optional -and -not (Test-Path -LiteralPath $path)) { return '' }
    return [IO.File]::ReadAllText($path)
}
function Extract([string]$Text, [string]$Signature) {
    $start = $Text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $Text.IndexOf($Signature, $start + 1, [StringComparison]::Ordinal) -ge 0) {
        throw "MEMBER_NOT_UNIQUE: $Signature"
    }
    $brace = $Text.IndexOf('{', $start)
    $depth = 1
    for ($finish = $brace + 1; $finish -lt $Text.Length -and $depth -gt 0; $finish++) {
        if ($Text[$finish] -eq '{') { $depth++ }
        if ($Text[$finish] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "MEMBER_UNBALANCED: $Signature" }
    return $Text.Substring($start, $finish - $start)
}
$interaction = Source-Text 'src/EtgMultiplayerNpcInteraction.cs'
$modeSource = Source-Text 'src/EtgMultiplayerNpcModeServices.cs' -Optional
$declarations = [regex]::Matches($interaction, '(?m)^\s*partial void InstallNpc\w+Hooks\(Harmony harmony\);').Value -join "`n"
$product = 'using System; using System.Reflection; using HarmonyLib; using HutongGames.PlayMaker.Actions; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    (Extract $interaction 'private void InstallNpcInteractionHooks(') + $declarations +
    (Extract (Source-Text 'src/EtgMultiplayerMod.cs') 'private bool IsClient') +
    (Extract (Source-Text 'src/EtgMultiplayerMenu.cs') 'private static string MenuText(') + '}}'
$attribute = '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]'
$native = 'using System; using UnityEngine; using HutongGames.PlayMaker; namespace HutongGames.PlayMaker.Actions {'
foreach ($className in @('TakeConsumable', 'EndConversation', 'SetExoticPlayerFlag')) {
    $text = [IO.File]::ReadAllText((Join-Path $decompiled "HutongGames.PlayMaker.Actions/$className.cs"))
    $native += "public partial class $className {" + $attribute + (Extract $text 'public override void OnEnter()')
    if ($className -eq 'EndConversation') { $native += Extract $text 'private void ClearAlternativeTalkerFromPrevious()' }
    $native += '}'
}
$utility = [IO.File]::ReadAllText((Join-Path $decompiled 'HutongGames.PlayMaker.Actions/BravePlayMakerUtility.cs'))
$native += 'public static partial class BravePlayMakerUtility {' + (Extract $utility 'public enum ConsumableType') +
    (Extract $utility 'public static float GetConsumableValue(') + (Extract $utility 'public static void SetConsumableValue(') + '}}'
$native += 'public partial class TalkDoerLite {' +
    (Extract ([IO.File]::ReadAllText((Join-Path $decompiled 'TalkDoerLite.cs'))) 'public PlayerController TalkingPlayer') + '}'
$native += [IO.File]::ReadAllText((Join-Path $decompiled 'ChallengeModeType.cs'))
$native = $native -replace '\b(targetVisible|permanent|manualControl):\s*', ''
$fixture = Join-Path $PSScriptRoot 'NpcModeServiceTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
foreach ($path in (@($fixture, $compiler) + @($dependencies | ForEach-Object { Join-Path $core $_ }))) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "INPUT_MISSING: $path" }
}
$nativePath = Join-Path $out 'NativeMethods.cs'
$productPath = Join-Path $out 'ProductMethods.cs'
$modePath = Join-Path $out 'ModeServices.cs'
$fixturePath = Join-Path $out 'NpcModeServiceTests.cs'
$exe = Join-Path $out 'NpcModeServiceTests.exe'
$scratch = @($nativePath, $productPath, $modePath, $fixturePath, $exe) + @($dependencies | ForEach-Object { Join-Path $out $_ })
$processes = [Collections.Generic.List[System.Diagnostics.Process]]::new()
$report = [ordered]@{
    issue = 1001
    status = 'NOT_RUN'
    sourceRevision = $(if ($SourceRevision) { $SourceRevision } else { 'WORKTREE' })
    sourceDirectory = $project
    gameDirectory = $game
    decompiledRoot = $decompiled
    outputDirectory = $out
    compileExit = $null
    testExit = $null
    checks = $null
    failures = $null
    cleanup = 'NOT_RUN'
    realHarmony = $true
    nativeUnity = $false
    nativeFsm = $false
    assetBasis = 'shared_auto_001 PlayMakerFSM 8789146499215399806, NPC_Daisuke / Foyer FSM; Take Metas and Take Metas 2: FINISHED -> Be Blessed[/ 2], no -> Not Enough minerals; global RESTART -> Idle containing EndConversation. Read-only asset review 2026-11-15; this runner does not load the asset.'
    boundaries = @(
        'Actual product installer, IsClient, MenuText and optional mode service source execute. Other NPC installer dependencies are fixtures.'
        'Extracted native TakeConsumable.OnEnter, Get/SetConsumableValue, EndConversation.OnEnter and TalkingPlayer property execute.'
        'Extracted native SetExoticPlayerFlag.OnEnter executes the challenge branch. Other exotic modes are outside this fixture.'
        'FSM transitions follow the named asset excerpt; dialogue and cast completion are simulated, ending the success trace at Set Gun Mode.'
        'Unity objects, GameStatsManager storage, UI, camera, effects and transport connection state are fixtures; no game process, save, network or rendered UI is tested.'
        'SourceRevision uses the current fixture with the selected old product sources. An absent mode service in the old revision installs no new hook and must fail behaviorally.'
        'No WINDOW pairing is used.'
    )
}
$failure = $null
Write-Output "NPC_MODE_OUTPUT=$out"
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
try {
    [IO.File]::WriteAllText($nativePath, $native, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($productPath, $product, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($modePath, $modeSource, [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath $fixture -Destination $fixturePath
    foreach ($dependency in $dependencies) { Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $out }
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/r:System.dll', '/r:System.Core.dll', ('/r:"{0}"' -f (Join-Path $out '0Harmony.dll')), ('/out:"{0}"' -f $exe)) +
        @(@($nativePath, $productPath, $modePath, $fixturePath) | ForEach-Object { '"{0}"' -f $_ })
    $compile = Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $out -WindowStyle Hidden -Wait -PassThru `
        -RedirectStandardOutput (Join-Path $out 'compile.log') -RedirectStandardError (Join-Path $out 'compile.err.log')
    $processes.Add($compile)
    $report.compileExit = $compile.ExitCode
    if ($compile.ExitCode -ne 0) { throw "NPC_MODE_COMPILE_FAILED: $out" }
    $test = Start-Process -FilePath $exe -WorkingDirectory $out -WindowStyle Hidden -Wait -PassThru `
        -RedirectStandardOutput (Join-Path $out 'run.log') -RedirectStandardError (Join-Path $out 'run.err.log')
    $processes.Add($test)
    $report.testExit = $test.ExitCode
    $log = [IO.File]::ReadAllText((Join-Path $out 'run.log'))
    Write-Output $log
    $summary = [regex]::Match($log, '(?m)^NPC-MODE checks=(\d+) failures=(\d+)\r?$')
    if (-not $summary.Success) { throw "NPC_MODE_SUMMARY_MISSING: $out" }
    $report.checks = [int]$summary.Groups[1].Value
    $report.failures = [int]$summary.Groups[2].Value
    $report.status = if ($test.ExitCode -eq 0 -and $report.failures -eq 0) { 'PASS' } else { 'FAIL' }
} catch {
    $failure = $_
    $report.status = 'ERROR'
    $report.error = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) {
            if (-not $process.HasExited) { throw "OWNED_PROCESS_RUNNING: $($process.Id)" }
        }
        Assert-NoReparse $out
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $out) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Item -LiteralPath $path -Force).PSIsContainer) { throw 'SCRATCH_IS_DIRECTORY' }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'SCRATCH_OWNER_CHANGED' }
            }
        }
        foreach ($path in $scratch) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $report.cleanup = 'BLOCKED'
        $report.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_MODE_RESULT=$out/result.json status=$($report.status) cleanup=$($report.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($report.status -ne 'PASS') { exit 1 }
