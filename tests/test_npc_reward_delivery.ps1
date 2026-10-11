param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build/npc-reward-delivery-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$paths = @('src/EtgMultiplayerNpcRewardDelivery.cs', 'src/EtgMultiplayerPickups.cs',
    'tests/NpcRewardDeliveryTests.cs', 'tests/test_npc_reward_delivery.ps1')
$manifest = @($paths | ForEach-Object {
    $path = Join-Path $project $_
    $copy = Join-Path $out ('inputs/' + (Split-Path -Leaf $path))
    Copy-Item -LiteralPath $path -Destination $copy
    [pscustomobject]@{path=$path; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash}
})
$core = Join-Path (Split-Path -Parent $project) 'BepInEx/core'
Get-ChildItem -LiteralPath $core -Filter '*.dll' -File | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $out
    $manifest += [pscustomobject]@{path=$_.FullName; sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}
}
$text = Get-Content -LiteralPath (Join-Path $out 'inputs/EtgMultiplayerPickups.cs') -Raw
$signature = 'private void GroundedLocalDrop(int instanceId, LocalDrop drop)'
$start = $text.IndexOf($signature, [StringComparison]::Ordinal)
if ($start -lt 0 -or $text.IndexOf($signature, $start + 1, [StringComparison]::Ordinal) -ge 0) { throw 'GROUND_METHOD_NOT_UNIQUE' }
$brace = $text.IndexOf('{', $start)
$depth = 1
for ($end = $brace + 1; $end -lt $text.Length -and $depth -gt 0; $end++) {
    if ($text[$end] -eq '{') { $depth++ }
    if ($text[$end] -eq '}') { $depth-- }
}
if ($depth -ne 0) { throw 'GROUND_METHOD_UNBALANCED' }
$ground = 'using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    $text.Substring($start, $end - $start) + '}}'
$groundPath = Join-Path $out 'ground.cs'
$ground | Set-Content -LiteralPath $groundPath -Encoding utf8
$source = Get-Content -LiteralPath (Join-Path $out 'inputs/EtgMultiplayerNpcRewardDelivery.cs') -Raw
function Run-Case([string]$name, [string]$body) {
    $cs = Join-Path $out "$name.cs"
    $body | Set-Content -LiteralPath $cs -Encoding utf8
    $exe = Join-Path $out "$name.exe"
    $compile = & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -langversion:5 -optimize- `
        "-r:$out/0Harmony.dll" "-out:$exe" $cs $groundPath (Join-Path $out 'inputs/NpcRewardDeliveryTests.cs') 2>&1 | Out-String
    $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.log") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "NPC_DELIVERY_COMPILE_FAILED: $name $out`n$compile" }
    $log = & $exe 2>&1 | Out-String
    $code = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $out "$name.log") -Encoding utf8
    [pscustomobject]@{name=$name; exitCode=$code; log=$log}
}
$baseline = Run-Case 'baseline' $source
Write-Host $baseline.log
if ($baseline.exitCode -ne 0 -or $baseline.log -notmatch 'NPC-DELIVERY checks=(\d+) failures=0') { throw "NPC_DELIVERY_BASELINE_FAILED: $out" }
$count = [int]$Matches[1]
$mutations = @(
    @{name='no-client-gate'; before='!IsClient && NpcRewardOriginCurrent(origin)'; after='NpcRewardOriginCurrent(origin)'},
    @{name='no-write-gate'; before='!PersistNpcContributionState() || '; after=''},
    @{name='no-count-gate'; before='if (count != 2) return null;'; after='if (count < 1) return null;'},
    @{name='id-not-instance'; before='!ReferenceEquals(record.reward, origin.pickup)'; after='record.reward.PickupObjectId != origin.pickup.PickupObjectId'},
    @{name='observed-is-returned'; before='record.rewardEvidence != NpcRewardEvidence.Returned'; after='record.rewardEvidence == NpcRewardEvidence.None'},
    @{name='no-native-quota'; before='(int)NpcMuncherGunsTossed.GetValue(muncher) < muncher.RequiredNumberOfGuns'; after='false'},
    @{name='no-postcapture-validation'; before='if (current == null || !SameNpcEquipment(equipment, current)) return;'; after='GC.KeepAlive(current);'},
    @{name='no-claim-release'; before='npcRewardOrigins.Remove(pickup);'; after='GC.KeepAlive(pickup);'}
)
$results = @()
foreach ($mutation in $mutations) {
    if (($source.Split([string[]]@($mutation.before), [StringSplitOptions]::None).Length - 1) -ne 1) {
        throw "NPC_DELIVERY_MUTATION_NOT_UNIQUE: $($mutation.name)"
    }
    $result = Run-Case $mutation.name $source.Replace($mutation.before, $mutation.after)
    if ($result.exitCode -ne 1 -or $result.log -notmatch "NPC-DELIVERY checks=$count failures=[1-9]\d*" -or $result.log -match 'UNHANDLED') {
        throw "NPC_DELIVERY_MUTATION_NOT_BEHAVIORAL: $($mutation.name) $out"
    }
    $results += [pscustomobject]@{name=$mutation.name; rejected=$true; exitCode=$result.exitCode}
}
[pscustomobject]@{status='PASS'; checks=$count; mutations=$results; inputs=$manifest; output=$out;
    extractedProductionGroundMethod=$true; nativeUnityExecution=$false; nativePersistence=$false;
    clientAuthorization=$false; durableSettlement=$false} |
    ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "NPC-DELIVERY PASS $count checks $($results.Count) mutants $out"
