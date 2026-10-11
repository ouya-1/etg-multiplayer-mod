$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$core = Join-Path (Split-Path -Parent $project) 'BepInEx/core'
$out = Join-Path $project ('build/npc-talk-admission-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$paths = @('src/EtgMultiplayerNpcTalkAdmission.cs', 'tests/NpcTalkAdmissionTests.cs',
    'tests/test_npc_talk_admission.ps1', 'decompiled/TalkDoerLite.cs')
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
$text = Get-Content -LiteralPath (Join-Path $out 'inputs/TalkDoerLite.cs') -Raw
function Extract([string]$signature) {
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
$property = Extract 'public PlayerController TalkingPlayer'
$property = $property -replace '\b(get|set)(\s*\{)', "$attribute `$1`$2"
$native = 'using System; public partial class TalkDoerLite {' + $attribute +
    (Extract 'public void Interact(PlayerController interactor)') + $property + '}'
$nativePath = Join-Path $out 'native.cs'
$native | Set-Content -LiteralPath $nativePath -Encoding utf8
$source = Get-Content -LiteralPath (Join-Path $out 'inputs/EtgMultiplayerNpcTalkAdmission.cs') -Raw
function Run-Case([string]$name, [string]$code) {
    $cs = Join-Path $out "$name.cs"
    $code | Set-Content -LiteralPath $cs -Encoding utf8
    $exe = Join-Path $out "$name.exe"
    $compile = & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -langversion:5 -optimize- `
        "-r:$out/0Harmony.dll" "-out:$exe" $cs (Join-Path $out 'inputs/NpcTalkAdmissionTests.cs') $nativePath 2>&1 | Out-String
    $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.log") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "NPC_TALK_COMPILE_FAILED: $name $out`n$compile" }
    $log = & $exe 2>&1 | Out-String
    $code = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $out "$name.log") -Encoding utf8
    [pscustomobject]@{name=$name; exitCode=$code; log=$log}
}
$baseline = Run-Case 'baseline' $source
Write-Host $baseline.log
if ($baseline.exitCode -ne 0 -or $baseline.log -notmatch 'NPC-TALK checks=(\d+) failures=0') { throw "NPC_TALK_BASELINE_FAILED: $out" }
$count = [int]$Matches[1]
$mutations = @(
    @{name='no-local-revalidation'; before='entry.plugin.CanUseLocalNpc(entry.player)'; after='true'},
    @{name='no-reentry'; before='if (npcTalkAdmission != null) return false;'; after='if (false) return false;'},
    @{name='no-epoch'; before='entry.epoch == entry.plugin.sessionEpoch'; after='true'},
    @{name='no-dungeon'; before='ReferenceEquals(entry.dungeon, GameManager.Instance.Dungeon)'; after='true'},
    @{name='no-cleanup'; before='entry.npc.TalkingPlayer = null;'; after='GC.KeepAlive(entry);'},
    @{name='clear-after-dispatch'; before='!entry.dispatched && entry.associated'; after='entry.associated'},
    @{name='clear-existing-association'; before='!entry.wasAssociated'; after='true'},
    @{name='ignore-reassociation'; before='if (entry == null || entry.setting) return;'; after='return;'},
    @{name='ignore-external-event'; before='entry.dispatched = true;'; after='GC.KeepAlive(entry);'; first=$true},
    @{name='ignore-ready'; before='!plugin.npcTalkAdmissionReady'; after='false'},
    @{name='ignore-talking-flag'; before='|| !entry.player.IsTalking'; after=''}
)
$results = @()
foreach ($mutation in $mutations) {
    $index = $source.IndexOf($mutation.before, [StringComparison]::Ordinal)
    if ($index -lt 0 -or (!$mutation.first -and $source.IndexOf($mutation.before, $index + 1, [StringComparison]::Ordinal) -ge 0)) { throw "NPC_TALK_MUTATION_NOT_UNIQUE: $($mutation.name)" }
    $changed = $source.Remove($index, $mutation.before.Length).Insert($index, $mutation.after)
    $result = Run-Case $mutation.name $changed
    if ($result.exitCode -eq 0 -or $result.log -notmatch 'NPC-TALK checks=\d+ failures=[1-9]') { throw "NPC_TALK_MUTANT_NOT_BEHAVIORALLY_REJECTED: $($mutation.name) $out" }
    $results += [pscustomobject]@{name=$mutation.name; exitCode=$result.exitCode; rejected=$true}
}
[pscustomobject]@{status='PASS'; checks=$count; failures=0; mutations=$results; inputs=$manifest;
    nativeInteractAndTalkingPlayerExtracted=$true; realHarmony=$true; unityRuntime=$false;
    nativeFsm=$false; sharedAdmissionDependencyStub=$true; nativeInventory=$false} |
    ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "NPC-TALK PASS checks=$count mutants=$($results.Count) output=$out"
