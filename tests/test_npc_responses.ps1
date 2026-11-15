param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [string]$SourceRevision = '',
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$core = Join-Path $game 'BepInEx/core'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else {
    Join-Path $tempRoot ('etgm-npc-responses-' + [guid]::NewGuid().ToString('N'))
}
if ([IO.Path]::GetDirectoryName($out) -ine $tempRoot -or
    [IO.Path]::GetFileName($out) -notlike 'etgm-npc-responses-*') { throw 'OUTPUT_MUST_BE_DEDICATED_TEMP_CHILD' }
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_EXISTS' }
function Assert-NoReparse([string]$Path) {
    for ($ancestor = [IO.Path]::GetFullPath($Path); $ancestor; $ancestor = [IO.Path]::GetDirectoryName($ancestor)) {
        if ((Test-Path -LiteralPath $ancestor) -and
            ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "REPARSE_ANCESTOR: $ancestor"
        }
    }
}
Assert-NoReparse $out
$revision = ''
if ($SourceRevision) {
    $revisionText = @(& git -C $project rev-parse --verify --end-of-options "$SourceRevision^{commit}" 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_NOT_FOUND: $SourceRevision" }
    $revision = ($revisionText -join '').Trim()
}
function Read-Product([string]$RelativePath) {
    if ($revision) {
        $text = @(& git -C $project show "${revision}:${RelativePath}")
        if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_FILE_MISSING: $RelativePath" }
        return $text -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $project $RelativePath)).Replace("`r`n", "`n")
}
function Extract([string]$Text, [string]$Signature) {
    $start = $Text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $Text.IndexOf($Signature, $start + 1, [StringComparison]::Ordinal) -ge 0) {
        throw "NATIVE_NOT_UNIQUE: $Signature"
    }
    $brace = $Text.IndexOf('{', $start)
    $depth = 1
    for ($end = $brace + 1; $end -lt $Text.Length -and $depth -gt 0; $end++) {
        if ($Text[$end] -eq '{') { $depth++ }
        if ($Text[$end] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "NATIVE_UNBALANCED: $Signature" }
    return $Text.Substring($start, $end - $start)
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
$productFiles = @('src/EtgMultiplayerNpcResponses.cs', 'src/EtgMultiplayerCrestConversation.cs',
    'src/EtgMultiplayerNpcInteraction.cs')
$fixtureFiles = @('tests/NpcResponseTests.cs', 'tests/NpcInteractionBatchTests.cs')
$nativeFiles = @('GameUIRoot.cs', 'CrestDoorController.cs', 'HutongGames.PlayMaker.Actions/DialogueBox.cs')
$inputs = @($compiler) + @($dependencies | ForEach-Object { Join-Path $core $_ }) +
    @($fixtureFiles | ForEach-Object { Join-Path $project $_ }) +
    @($nativeFiles | ForEach-Object { Join-Path $decompiled $_ })
foreach ($path in $inputs) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "INPUT_MISSING: $path" }
}
$scratch = [Collections.Generic.List[string]]::new()
$processes = [Collections.Generic.List[System.Diagnostics.Process]]::new()
$report = [ordered]@{
    status = 'NOT_RUN'
    sourceRevision = $(if ($revision) { $revision } else { 'WORKTREE' })
    sourceDirectory = $project
    fixtureDirectory = $PSScriptRoot
    gameDirectory = $game
    decompiledRoot = $decompiled
    compiler = $compiler
    outputDirectory = $out
    productFiles = $productFiles
    fixtureFiles = $fixtureFiles
    nativeFiles = $nativeFiles
    dependencies = $dependencies
    cases = [Collections.Generic.List[object]]::new()
    mutations = [Collections.Generic.List[object]]::new()
    checks = $null
    failures = $null
    cleanup = 'NOT_RUN'
    realHarmony = $true
    nativeDialogueUpdateExitShowExtracted = $true
    nativeDisplayReadExtracted = $true
    unityRuntime = $false
    nativeFsm = $false
    nativeDialogueEnter = $false
    nativeInventory = $false
    boundaries = @(
        'Actual NpcResponses, CrestConversation and NpcInteraction sources compile with the current fixtures. SourceRevision selects all three product files only.'
        'Extracted native DialogueBox.OnUpdate/OnExit/ShowResponses and GameUIRoot.DisplayPlayerConversationOptions/GetPlayerConversationResponse execute with real Harmony.'
        'Fsm.Event null handling and sequential continuation are modeled from inspected PlayMaker IL and named Tinker assets; PlayMaker.dll and asset FSMs do not execute.'
        'DialogueBox.OnEnter, Unity objects, UI rendering, coroutine scheduling, player association, payment and save flags are fixtures or outside scope.'
        'No native game, save, network, actual Tinker payment, four-layer completion or WINDOW pairing is validated.'
    )
}
function Run-Case([string]$Name, [string]$Code) {
    $sourcePath = Join-Path $out "$Name.cs"
    $exe = Join-Path $out "$Name.exe"
    $scratch.Add($sourcePath)
    $scratch.Add($exe)
    [IO.File]::WriteAllText($sourcePath, $Code, [Text.UTF8Encoding]::new($false))
    $case = [ordered]@{ name = $Name; compileExit = $null; exitCode = $null; checks = $null; failures = $null }
    $report.cases.Add($case)
    $other = @('EtgMultiplayerCrestConversation.cs', 'EtgMultiplayerNpcInteraction.cs',
        'NpcResponseTests.cs', 'NpcInteractionBatchTests.cs', 'native.cs') | ForEach-Object { Join-Path $out $_ }
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/define:NPC_RESPONSES', '/main:NpcResponseTests', '/r:System.dll', '/r:System.Core.dll',
        ('/r:"{0}"' -f (Join-Path $out '0Harmony.dll')), ('/out:"{0}"' -f $exe)) +
        @(@($sourcePath) + $other | ForEach-Object { '"{0}"' -f $_ })
    $compile = Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $out -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $out "$Name-compile.log") -RedirectStandardError (Join-Path $out "$Name-compile.err.log")
    $processes.Add($compile)
    $compile.WaitForExit()
    $case.compileExit = $compile.ExitCode
    if ($compile.ExitCode -ne 0) { throw "NPC_RESPONSE_COMPILE_FAILED: $Name $out" }
    $test = Start-Process -FilePath $exe -WorkingDirectory $out -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $out "$Name.log") -RedirectStandardError (Join-Path $out "$Name.err.log")
    $processes.Add($test)
    $test.WaitForExit()
    $case.exitCode = $test.ExitCode
    $log = [IO.File]::ReadAllText((Join-Path $out "$Name.log"))
    Write-Host $log
    $summary = [regex]::Match($log, '(?m)^NPC-RESPONSES checks=(\d+) failures=(\d+)\r?$')
    if (-not $summary.Success) { throw "NPC_RESPONSE_SUMMARY_MISSING: $Name $out" }
    $case.checks = [int]$summary.Groups[1].Value
    $case.failures = [int]$summary.Groups[2].Value
    return [pscustomobject]$case
}
$failure = $null
Write-Output "NPC_RESPONSE_OUTPUT=$out"
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
try {
    $source = Read-Product $productFiles[0]
    foreach ($relativePath in $productFiles[1..2]) {
        $copy = Join-Path $out (Split-Path -Leaf $relativePath)
        $scratch.Add($copy)
        [IO.File]::WriteAllText($copy, (Read-Product $relativePath), [Text.UTF8Encoding]::new($false))
    }
    foreach ($relativePath in $fixtureFiles) {
        $copy = Join-Path $out (Split-Path -Leaf $relativePath)
        $scratch.Add($copy)
        Copy-Item -LiteralPath (Join-Path $project $relativePath) -Destination $copy
    }
    foreach ($dependency in $dependencies) {
        $copy = Join-Path $out $dependency
        $scratch.Add($copy)
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $copy
    }
    $attribute = '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]'
    $ui = [IO.File]::ReadAllText((Join-Path $decompiled 'GameUIRoot.cs'))
    $display = (Extract $ui 'public bool DisplayPlayerConversationOptions(PlayerController interactingPlayer, string[] responses)').
        Replace('DisplayPlayerConversationOptions(', 'NativeDisplay(').Replace('targetVisible: false, permanent: false,', 'false, false,')
    $read = Extract $ui 'public bool GetPlayerConversationResponse(out int responseIndex)'
    $crest = [IO.File]::ReadAllText((Join-Path $decompiled 'CrestDoorController.cs'))
    $transition = (Extract $crest 'private void HandleGoToCathedral(SpeculativeRigidbody specRigidbody, SpeculativeRigidbody sourceSpecRigidbody, CollisionData collisionData)').
        Replace('targetVisible: false, permanent: false,', 'false, false,')
    $dialogue = [IO.File]::ReadAllText((Join-Path $decompiled 'HutongGames.PlayMaker.Actions/DialogueBox.cs'))
    $update = (Extract $dialogue 'public override void OnUpdate()').
        Replace('out var suppressThisClick', 'out suppressThisClick').Replace('out var responseIndex', 'out responseIndex')
    $update = $update.Insert($update.IndexOf('{') + 1, ' bool suppressThisClick; int responseIndex; ')
    $exit = Extract $dialogue 'public override void OnExit()'
    $show = Extract $dialogue 'private void ShowResponses()'
    $native = "using UnityEngine; public partial class GameUIRoot { $attribute $display $attribute $read }" +
        "public partial class CrestDoorController { $transition }" +
        "namespace HutongGames.PlayMaker.Actions { public partial class DialogueBox { $attribute $update $attribute $exit $attribute $show } }"
    $nativePath = Join-Path $out 'native.cs'
    $scratch.Add($nativePath)
    [IO.File]::WriteAllText($nativePath, $native, [Text.UTF8Encoding]::new($false))
    $baseline = Run-Case 'baseline' $source
    $report.checks = $baseline.checks
    $report.failures = $baseline.failures
    $report.status = 'FAIL'
    if ($baseline.exitCode -eq 0 -and $baseline.failures -eq 0) {
        $mutations = @(
            @{name='reject-null-event'; before='scope.events = (FsmEvent[])action.events.Clone();';
                after='scope.events = (FsmEvent[])action.events.Clone(); foreach (FsmEvent option in scope.events) if (option == null) { plugin.CloseNpcResponse(scope); return false; }'},
            @{name='skip-null-finish'; before="action.Finish();`n                fsm.Event(value);";
                after="if (value != null) action.Finish();`n                fsm.Event(value);"},
            @{name='no-local'; before='CanUseLocalNpc(scope.player)'; after='true'},
            @{name='no-epoch'; before='scope.epoch == sessionEpoch'; after='true'},
            @{name='no-dungeon'; before='ReferenceEquals(scope.dungeon, GameManager.Instance.Dungeon)'; after='true'},
            @{name='no-player-pair'; before='ReferenceEquals(scope.player.TalkPartner, scope.npc)'; after='true'},
            @{name='no-state'; before='ReferenceEquals(scope.fsm.ActiveState, scope.state)'; after='true'},
            @{name='no-fsm-active'; before='scope.fsm.Active &&'; after='true &&'},
            @{name='no-action-active'; before='scope.action.Active &&'; after='true &&'},
            @{name='no-action-finished'; before='!scope.action.Finished'; after='true'},
            @{name='no-selected-identity'; before='!ReferenceEquals(action.events[response], scope.events[response])'; after='false'},
            @{name='finish-before-callback'; before='scope.finishPending = true;'; after='scope.finishPending = true; action.Finish();'},
            @{name='no-cleanup'; before='scope.player.ClearInputOverride(scope.key); });'; after='GC.KeepAlive(scope); });'},
            @{name='no-bar-generation'; before='scope.generation != plugin.conversationBarGeneration'; after='false'; all=$true;
                before2='scope.generation == plugin.conversationBarGeneration'; after2='true'}
        )
        foreach ($mutation in $mutations) {
            $index = $source.IndexOf($mutation.before, [StringComparison]::Ordinal)
            if ($index -lt 0 -or (-not $mutation.all -and
                $source.IndexOf($mutation.before, $index + 1, [StringComparison]::Ordinal) -ge 0)) {
                throw "NPC_RESPONSE_MUTATION_NOT_UNIQUE: $($mutation.name)"
            }
            $changed = $source.Replace($mutation.before, $mutation.after)
            if ($mutation.before2) {
                if (-not $changed.Contains($mutation.before2)) { throw "NPC_RESPONSE_MUTATION_NOT_FOUND: $($mutation.name)" }
                $changed = $changed.Replace($mutation.before2, $mutation.after2)
            }
            $result = Run-Case $mutation.name $changed
            $rejected = $result.exitCode -eq 1 -and $result.failures -gt 0
            $report.mutations.Add([pscustomobject]@{name=$mutation.name; exitCode=$result.exitCode; rejected=$rejected})
            if (-not $rejected) { throw "NPC_RESPONSE_MUTANT_NOT_BEHAVIORALLY_REJECTED: $($mutation.name) $out" }
        }
        $report.status = 'PASS'
    }
} catch {
    $failure = $_
    $report.status = 'ERROR'
    $report.error = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) {
            if (-not $process.HasExited) { throw "OWNED_PROCESS_RUNNING: $($process.Id)" }
        }
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($out)) -ine $tempRoot) { throw 'OUTPUT_OUTSIDE_TEMP' }
        Assert-NoReparse $out
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $out) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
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
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_RESPONSE_RESULT=$out/result.json status=$($report.status) cleanup=$($report.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($report.status -ne 'PASS') { exit 1 }
