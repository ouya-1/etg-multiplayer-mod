$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$core = Join-Path (Split-Path -Parent $project) 'BepInEx/core'
$out = Join-Path $project ('build/npc-conversation-locks-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$paths = @('src/EtgMultiplayerNpcConversationLocks.cs', 'tests/NpcConversationLockTests.cs',
    'tests/test_npc_conversation_locks.ps1', 'decompiled/OverridableBool.cs', 'decompiled/TalkDoerLite.cs',
    'decompiled/HutongGames.PlayMaker.Actions/BeginConversation.cs', 'decompiled/HutongGames.PlayMaker.Actions/EndConversation.cs')
$manifest = @($paths | ForEach-Object {
    $path = Join-Path $project $_
    $copy = Join-Path $out ('inputs/' + (Split-Path -Leaf $path))
    Copy-Item -LiteralPath $path -Destination $copy
    [pscustomobject]@{path=$path; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash}
})
Get-ChildItem -LiteralPath $core -Filter '*.dll' -File | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $out
    $manifest += [pscustomobject]@{path=$_.FullName; sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}
}
function Extract([string]$file, [string]$signature) {
    $text = Get-Content -LiteralPath (Join-Path $out "inputs/$file") -Raw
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
    (Extract 'BeginConversation.cs' 'public override void OnEnter()') + '} public partial class EndConversation {' + $attribute +
    (Extract 'EndConversation.cs' 'public override void OnEnter()') + $attribute +
    (Extract 'EndConversation.cs' 'public static void ForceEndConversation(TalkDoerLite talkDoer)') +
    (Extract 'EndConversation.cs' 'private void ClearAlternativeTalkerFromPrevious()') + '}}'
$native = $native -replace '\b(targetVisible|permanent|overrideZombieBoxes|manualControl):\s*', ''
$nativePath = Join-Path $out 'native.cs'
$native | Set-Content -LiteralPath $nativePath -Encoding utf8
$overrides = Get-Content -LiteralPath (Join-Path $out 'inputs/OverridableBool.cs') -Raw
$overrides = $overrides.Replace('public bool Value => (m_overrides.Count <= 0) ? BaseValue : (!BaseValue);',
    'public bool Value { get { return (m_overrides.Count <= 0) ? BaseValue : (!BaseValue); } }')
$overridesPath = Join-Path $out 'overrides.cs'
$overrides | Set-Content -LiteralPath $overridesPath -Encoding utf8
$source = Get-Content -LiteralPath (Join-Path $out 'inputs/EtgMultiplayerNpcConversationLocks.cs') -Raw
function Run-Case([string]$name, [string]$code) {
    $cs = Join-Path $out "$name.cs"
    $code | Set-Content -LiteralPath $cs -Encoding utf8
    $exe = Join-Path $out "$name.exe"
    $compile = & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -langversion:5 -optimize- `
        "-r:$out/0Harmony.dll" "-out:$exe" $cs (Join-Path $out 'inputs/NpcConversationLockTests.cs') `
        $overridesPath $nativePath 2>&1 | Out-String
    $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.log") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "NPC_LOCKS_COMPILE_FAILED: $name $out`n$compile" }
    $log = & $exe 2>&1 | Out-String
    $exit = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $out "$name.log") -Encoding utf8
    [pscustomobject]@{name=$name; exitCode=$exit; log=$log}
}
$baseline = Run-Case 'baseline' $source
Write-Host $baseline.log
if ($baseline.exitCode -ne 0 -or $baseline.log -notmatch 'NPC-LOCKS checks=(\d+) failures=0') { throw "NPC_LOCKS_BASELINE_FAILED: $out" }
$count = [int]$Matches[1]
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
    @{name='no-handoff-revalidation'; before='return ReferenceEquals(__instance.TalkingPlayer, previous);'; after='return true;'}
)
$results = @()
foreach ($mutation in $mutations) {
    $index = $source.IndexOf($mutation.before, [StringComparison]::Ordinal)
    if ($index -lt 0 -or $source.IndexOf($mutation.before, $index + 1, [StringComparison]::Ordinal) -ge 0) { throw "NPC_LOCKS_MUTATION_NOT_UNIQUE: $($mutation.name)" }
    $changed = $source.Remove($index, $mutation.before.Length).Insert($index, $mutation.after)
    $result = Run-Case $mutation.name $changed
    if ($result.exitCode -eq 0 -or $result.log -notmatch 'NPC-LOCKS checks=\d+ failures=[1-9]') { throw "NPC_LOCKS_MUTANT_NOT_BEHAVIORALLY_REJECTED: $($mutation.name) $out" }
    $results += [pscustomobject]@{name=$mutation.name; exitCode=$result.exitCode; rejected=$true}
}
[pscustomobject]@{status='PASS'; checks=$count; failures=0; mutations=$results; inputs=$manifest;
    nativeBeginEndAndAssociationExtracted=$true; nativeOverridableBool=$true; realHarmony=$true;
    unityRuntime=$false; nativeFsm=$false; sharedAdmissionDependencyStub=$true; nativeUiRendering=$false} |
    ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "NPC-LOCKS PASS checks=$count mutants=$($results.Count) output=$out"
