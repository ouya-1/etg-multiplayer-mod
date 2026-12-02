param(
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceRevision,
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) ('build/npc-conversation-locks-' + [guid]::NewGuid().ToString('N')))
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
$ancestor = [IO.DirectoryInfo]::new($out)
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "OUTPUT_REPARSE_ANCESTOR: $($ancestor.FullName)"
    }
    $ancestor = $ancestor.Parent
}
$relativeSource = 'src/EtgMultiplayerNpcConversationLocks.cs'
$productPath = Join-Path $project $relativeSource
$fixture = Join-Path $PSScriptRoot 'NpcConversationLockTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
$nativeFiles = @('OverridableBool.cs', 'TalkDoerLite.cs',
    'HutongGames.PlayMaker.Actions/BeginConversation.cs', 'HutongGames.PlayMaker.Actions/EndConversation.cs')
$inputs = @($fixture, $compiler) + @($dependencies | ForEach-Object { Join-Path $core $_ }) +
    @($nativeFiles | ForEach-Object { Join-Path $decompiled $_ })
if (-not $SourceRevision) { $inputs += $productPath }
foreach ($path in $inputs) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "INPUT_MISSING: $path" }
}
if ($SourceRevision) {
    $source = (& git -C $project show "${SourceRevision}:${relativeSource}") -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_READ_FAILED: $SourceRevision" }
} else {
    $source = [IO.File]::ReadAllText($productPath)
}
function Extract([string]$file, [string]$signature) {
    $text = [IO.File]::ReadAllText((Join-Path $decompiled $file))
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $text.IndexOf($signature, $start + 1, [StringComparison]::Ordinal) -ge 0) { throw "NATIVE_NOT_UNIQUE: $signature" }
    $brace = $text.IndexOf('{', $start)
    $depth = 1
    for ($end = $brace + 1; $end -lt $text.Length -and $depth -gt 0; $end++) {
        if ($text[$end] -eq '{') { $depth++ }
        if ($text[$end] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "NATIVE_UNBALANCED: $signature" }
    $text.Substring($start, $end - $start)
}
$attribute = '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]'
$property = Extract 'TalkDoerLite.cs' 'public PlayerController TalkingPlayer'
$property = $property -replace '\b(get|set)(\s*\{)', "$attribute `$1`$2"
$lockProperty = Extract 'TalkDoerLite.cs' 'public bool HasPlayerLocked'
$lockProperty = $lockProperty -replace '\b(get|set)(\s*\{)', "$attribute `$1`$2"
$property += $lockProperty
$native = 'using System; using UnityEngine; using HutongGames.PlayMaker; public partial class TalkDoerLite {' + $property + '}'
$native += 'namespace HutongGames.PlayMaker.Actions { public partial class BeginConversation {' + $attribute +
    (Extract 'HutongGames.PlayMaker.Actions/BeginConversation.cs' 'public override void OnEnter()') + '} public partial class EndConversation {' + $attribute +
    (Extract 'HutongGames.PlayMaker.Actions/EndConversation.cs' 'public override void OnEnter()') + $attribute +
    (Extract 'HutongGames.PlayMaker.Actions/EndConversation.cs' 'public static void ForceEndConversation(TalkDoerLite talkDoer)') +
    (Extract 'HutongGames.PlayMaker.Actions/EndConversation.cs' 'private void ClearAlternativeTalkerFromPrevious()') + '}}'
$native = $native -replace '\b(targetVisible|permanent|overrideZombieBoxes|manualControl):\s*', ''
$nativePath = Join-Path $out 'native.cs'
$overrides = [IO.File]::ReadAllText((Join-Path $decompiled 'OverridableBool.cs'))
$overrides = $overrides.Replace('public bool Value => (m_overrides.Count <= 0) ? BaseValue : (!BaseValue);',
    'public bool Value { get { return (m_overrides.Count <= 0) ? BaseValue : (!BaseValue); } }')
$overridesPath = Join-Path $out 'overrides.cs'
$revisionPath = Join-Path $out 'revision.cs'
$mutationPath = Join-Path $out 'mutation.cs'
$exe = Join-Path $out 'NpcConversationLockTests.exe'
$scratch = @($nativePath, $overridesPath, $revisionPath, $mutationPath, $exe) +
    @($dependencies | ForEach-Object { Join-Path $out $_ })
$report = [ordered]@{
    status = 'FAIL'
    sourceRevision = $(if ($SourceRevision) { $SourceRevision } else { 'WORKTREE' })
    decompiledRoot = $decompiled
    gameDirectory = $game
    checks = $null
    failures = $null
    cases = [Collections.Generic.List[object]]::new()
    mutations = [Collections.Generic.List[object]]::new()
    nativeBeginEndAndAssociationExtracted = $true
    nativeOverridableBool = $true
    realHarmony = $true
    unityRuntime = $false
    nativeFsm = $false
    sharedAdmissionDependencyStub = $true
    nativeUiRendering = $false
    failure = $null
    cleanup = 'NOT_RUN'
}
function Run-Case([string]$name, [string]$codePath) {
    $case = [ordered]@{name=$name; compileExit=$null; exitCode=$null; checks=$null; failures=$null}
    $report.cases.Add($case)
    $compile = & $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -optimize- `
        -r:System.dll -r:System.Core.dll "-r:$out/0Harmony.dll" "-out:$exe" $codePath $fixture `
        $overridesPath $nativePath 2>&1 | Out-String
    $case.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.log") -Encoding utf8
    if ($case.compileExit -ne 0) { throw "NPC_LOCKS_COMPILE_FAILED: $name $out`n$compile" }
    $log = & $exe 2>&1 | Out-String
    $case.exitCode = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $out "$name.log") -Encoding utf8
    $summary = [regex]::Match($log, '(?m)^NPC-LOCKS checks=(\d+) failures=(\d+)\r?$')
    if (-not $summary.Success) { throw "NPC_LOCKS_SUMMARY_MISSING: $name $out" }
    $case.checks = [int]$summary.Groups[1].Value
    $case.failures = [int]$summary.Groups[2].Value
    [pscustomobject]@{name=$name; exitCode=$case.exitCode; checks=$case.checks; failures=$case.failures; log=$log}
}
$mutations = @(
    @{name='shared-reason'; before='npcConversationCall.lease.key;'; after='"conversation";'},
    @{name='no-epoch'; before='lease.epoch == lease.plugin.sessionEpoch'; after='true'},
    @{name='no-floor'; before='lease.floor == (lease.plugin.IsClient ? lease.plugin.myFloor : lease.plugin.hostFloorCounter)'; after='true'},
    @{name='no-dungeon'; before='ReferenceEquals(lease.dungeon, GameManager.Instance.Dungeon)'; after='true'},
    @{name='no-association-handoff'; before='lease.reassociated = true;'; after='return true;'},
    @{name='no-callback-guard'; before='|| (NpcConversationLockCurrent(npcConversationCall.lease, npcConversationCall.ending)'; after='|| (true'},
    @{name='no-input-cleanup'; before='((OverridableBool)NpcConversationInputOverride.GetValue(lease.player)).RemoveOverride(lease.key);'; after='GC.KeepAlive(lease);'},
    @{name='no-lower-fallback'; before='((OverridableBool)NpcConversationLowerOverride.GetValue(lease.ui)).RemoveOverride(lease.key);'; after='GC.KeepAlive(lease);'},
    @{name='no-end-fsm'; before='!ReferenceEquals(action.Fsm, lease.fsm)'; after='false'},
    @{name='no-lock-write-revocation'; before='write != null && ReferenceEquals(write.lease, lease) && write.value'; after='true'},
    @{name='no-handoff-flag-ownership'; before='lease.ownsNativeLock && ReferenceEquals(previous, lease.player)'; after='ReferenceEquals(previous, lease.player)'},
    @{name='no-current-flag-ownership'; before='(!lease.npc.HasPlayerLocked || lease.ownsNativeLock)'; after='true'},
    @{name='no-end-state-callback'; before='ReferenceEquals(npcConversationCall.endAction.Fsm.ActiveState, npcConversationCall.endAction.State)'; after='true'},
    @{name='no-end-text-callback'; before='(type == typeof(TextBoxManager) && method.Name == "ClearTextBox")'; after='false'},
    @{name='no-single-write-token'; before='npcConversationLockWrite = null;'; after='GC.KeepAlive(write);'},
    @{name='no-handoff-revalidation'; before='return ReferenceEquals(__instance.TalkingPlayer, previous);'; after='return true;'},
    @{name='no-rejection-finish'; before='action.Finish();'; after='GC.KeepAlive(action);'},
    @{name='accept-contradictory-auto-association'; before='player.TalkPartner != null || player.IsTalking || npc.HasPlayerLocked'; after='false'}
)
Write-Output "NPC_LOCKS_OUTPUT=$out"
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
try {
    $native | Set-Content -LiteralPath $nativePath -Encoding utf8
    $overrides | Set-Content -LiteralPath $overridesPath -Encoding utf8
    foreach ($dependency in $dependencies) { Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $out }
    if ($SourceRevision) {
        $source | Set-Content -LiteralPath $revisionPath -Encoding utf8
        $productPath = $revisionPath
    }
    $baseline = Run-Case 'baseline' $productPath
    $report.checks = $baseline.checks
    $report.failures = $baseline.failures
    Write-Host $baseline.log
    if ($baseline.exitCode -ne 0 -or $baseline.failures -ne 0) { throw "NPC_LOCKS_BASELINE_FAILED: $out" }
    foreach ($mutation in $mutations) {
        $index = $source.IndexOf($mutation.before, [StringComparison]::Ordinal)
        if ($index -lt 0 -or $source.IndexOf($mutation.before, $index + 1, [StringComparison]::Ordinal) -ge 0) { throw "NPC_LOCKS_MUTATION_NOT_UNIQUE: $($mutation.name)" }
        $source.Remove($index, $mutation.before.Length).Insert($index, $mutation.after) |
            Set-Content -LiteralPath $mutationPath -Encoding utf8
        $result = Run-Case $mutation.name $mutationPath
        $rejected = $result.exitCode -eq 1 -and $result.failures -gt 0
        $report.mutations.Add([pscustomobject]@{name=$mutation.name; exitCode=$result.exitCode; rejected=$rejected})
        if (-not $rejected) { throw "NPC_LOCKS_MUTANT_NOT_BEHAVIORALLY_REJECTED: $($mutation.name) $out" }
    }
    $report.status = 'PASS'
} catch {
    $report.failure = $_.Exception.Message
    throw
} finally {
    try {
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $cursor = $out
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw 'OUTPUT_REPARSE_ANCESTOR'
            }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $out) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SCRATCH_REPARSE' }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'SCRATCH_OWNER_CHANGED' }
            }
        }
        foreach ($path in $scratch) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $report.cleanup = 'BLOCKED: ' + $_.Exception.Message
        throw
    } finally {
        $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
    }
}
Write-Host "NPC-LOCKS PASS checks=$($report.checks) mutants=$($report.mutations.Count) output=$out"
