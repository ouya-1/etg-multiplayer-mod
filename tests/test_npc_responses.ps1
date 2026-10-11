$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$core = Join-Path (Split-Path -Parent $project) 'BepInEx/core'
$out = Join-Path $project ('build/npc-responses-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$paths = @('src/EtgMultiplayerNpcResponses.cs', 'src/EtgMultiplayerCrestConversation.cs',
    'src/EtgMultiplayerNpcInteraction.cs', 'tests/NpcResponseTests.cs', 'tests/NpcInteractionBatchTests.cs',
    'tests/test_npc_responses.ps1', 'decompiled/GameUIRoot.cs', 'decompiled/CrestDoorController.cs',
    'decompiled/HutongGames.PlayMaker.Actions/DialogueBox.cs')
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
function Extract([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $text.IndexOf($signature, $start+1, [StringComparison]::Ordinal) -ge 0) { throw "NATIVE_NOT_UNIQUE: $signature" }
    $brace = $text.IndexOf('{', $start)
    $depth = 1
    for ($end=$brace+1; $end -lt $text.Length -and $depth -gt 0; $end++) {
        if ($text[$end] -eq '{') { $depth++ }
        if ($text[$end] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "NATIVE_UNBALANCED: $signature" }
    $text.Substring($start, $end-$start)
}
$attribute = '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]'
$ui = Get-Content -LiteralPath (Join-Path $out 'inputs/GameUIRoot.cs') -Raw
$display = (Extract $ui 'public bool DisplayPlayerConversationOptions(PlayerController interactingPlayer, string[] responses)').
    Replace('DisplayPlayerConversationOptions(', 'NativeDisplay(').Replace('targetVisible: false, permanent: false,', 'false, false,')
$read = Extract $ui 'public bool GetPlayerConversationResponse(out int responseIndex)'
$crest = Get-Content -LiteralPath (Join-Path $out 'inputs/CrestDoorController.cs') -Raw
$transition = (Extract $crest 'private void HandleGoToCathedral(SpeculativeRigidbody specRigidbody, SpeculativeRigidbody sourceSpecRigidbody, CollisionData collisionData)').
    Replace('targetVisible: false, permanent: false,', 'false, false,')
$dialogue = Get-Content -LiteralPath (Join-Path $out 'inputs/DialogueBox.cs') -Raw
$update = (Extract $dialogue 'public override void OnUpdate()').
    Replace('out var suppressThisClick', 'out suppressThisClick').Replace('out var responseIndex', 'out responseIndex')
$update = $update.Insert($update.IndexOf('{')+1, ' bool suppressThisClick; int responseIndex; ')
$exit = Extract $dialogue 'public override void OnExit()'
$show = Extract $dialogue 'private void ShowResponses()'
$native = "using UnityEngine; public partial class GameUIRoot { $attribute $display $attribute $read }" +
    "public partial class CrestDoorController { $transition }" +
    "namespace HutongGames.PlayMaker.Actions { public partial class DialogueBox { $attribute $update $attribute $exit $attribute $show } }"
$nativePath = Join-Path $out 'native.cs'
$native | Set-Content -LiteralPath $nativePath -Encoding utf8
$source = Get-Content -LiteralPath (Join-Path $out 'inputs/EtgMultiplayerNpcResponses.cs') -Raw
function Run-Case([string]$name, [string]$code) {
    $cs = Join-Path $out "$name.cs"
    $code | Set-Content -LiteralPath $cs -Encoding utf8
    $exe = Join-Path $out "$name.exe"
    $other = @('EtgMultiplayerCrestConversation.cs', 'EtgMultiplayerNpcInteraction.cs',
        'NpcResponseTests.cs', 'NpcInteractionBatchTests.cs') | ForEach-Object { Join-Path $out "inputs/$_" }
    $compile = & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -langversion:5 -optimize- `
        -define:NPC_RESPONSES -main:NpcResponseTests "-r:$out/0Harmony.dll" "-out:$exe" $cs @other $nativePath 2>&1 | Out-String
    $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.log") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "NPC_RESPONSE_COMPILE_FAILED: $name $out`n$compile" }
    $log = & $exe 2>&1 | Out-String
    $code = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $out "$name.log") -Encoding utf8
    [pscustomobject]@{name=$name; exitCode=$code; log=$log}
}
$baseline = Run-Case 'baseline' $source
Write-Host $baseline.log
if ($baseline.exitCode -ne 0 -or $baseline.log -notmatch 'NPC-RESPONSES checks=(\d+) failures=0') { throw "NPC_RESPONSE_BASELINE_FAILED: $out" }
$count = [int]$Matches[1]
$mutations = @(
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
$results = @()
foreach ($mutation in $mutations) {
    $index = $source.IndexOf($mutation.before, [StringComparison]::Ordinal)
    if ($index -lt 0 -or (!$mutation.all -and $source.IndexOf($mutation.before, $index+1, [StringComparison]::Ordinal) -ge 0)) {
        throw "NPC_RESPONSE_MUTATION_NOT_UNIQUE: $($mutation.name)"
    }
    $changed = $source.Replace($mutation.before, $mutation.after)
    if ($mutation.before2) {
        if (!$changed.Contains($mutation.before2)) { throw "NPC_RESPONSE_MUTATION_NOT_FOUND: $($mutation.name)" }
        $changed = $changed.Replace($mutation.before2, $mutation.after2)
    }
    $result = Run-Case $mutation.name $changed
    if ($result.exitCode -eq 0 -or $result.log -notmatch 'NPC-RESPONSES checks=\d+ failures=[1-9]') {
        throw "NPC_RESPONSE_MUTANT_NOT_BEHAVIORALLY_REJECTED: $($mutation.name) $out"
    }
    $results += [pscustomobject]@{name=$mutation.name; exitCode=$result.exitCode; rejected=$true}
}
[pscustomobject]@{status='PASS'; checks=$count; failures=0; mutations=$results; inputs=$manifest;
    nativeDialogueUpdateExitShowExtracted=$true; nativeDisplayReadExtracted=$true; realHarmony=$true;
    unityRuntime=$false; nativeFsm=$false; nativeDialogueEnter=$false; nativeInventory=$false} |
    ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "NPC-RESPONSES PASS checks=$count mutants=$($results.Count) output=$out"
