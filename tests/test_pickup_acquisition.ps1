param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build/pickup-acquisition-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$paths = @('src/EtgMultiplayerPickupAcquisition.cs', 'tests/PickupAcquisitionTests.cs',
    'tests/test_pickup_acquisition.ps1', 'decompiled/GunInventory.cs', 'decompiled/Gun.cs', 'decompiled/PlayerController.cs')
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
function Method([string]$file, [string]$signature) {
    $text = Get-Content -LiteralPath (Join-Path $out "inputs/$file") -Raw
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $text.IndexOf($signature, $start + 1, [StringComparison]::Ordinal) -ge 0) { throw "METHOD_NOT_UNIQUE: $signature" }
    $brace = $text.IndexOf('{', $start)
    $depth = 1
    for ($end = $brace + 1; $end -lt $text.Length -and $depth -gt 0; $end++) {
        if ($text[$end] -eq '{') { $depth++ }
        if ($text[$end] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "UNBALANCED_METHOD: $signature" }
    '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' +
        $text.Substring($start, $end - $start)
}
$native = 'using System; using UnityEngine;'
$native += 'public partial class GunInventory {' + (Method 'GunInventory.cs' 'public Gun AddGunToInventory(') + '}'
$native += 'public partial class PlayerController {' + (Method 'PlayerController.cs' 'public void GetEquippedWith(') +
    (Method 'PlayerController.cs' 'public void ChangeToRandomGun()') + '}'
$native += 'public partial class Gun {' + (Method 'Gun.cs' 'public override void Pickup(PlayerController player)') + '}'
$nativePath = Join-Path $out 'native.cs'
$native | Set-Content -LiteralPath $nativePath -Encoding utf8
$source = Get-Content -LiteralPath (Join-Path $out 'inputs/EtgMultiplayerPickupAcquisition.cs') -Raw
function Run-Case([string]$name, [string]$text) {
    $cs = Join-Path $out "$name.cs"
    $text | Set-Content -LiteralPath $cs -Encoding utf8
    $exe = Join-Path $out "$name.exe"
    $compile = & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -langversion:5 -optimize- `
        "-r:$out/0Harmony.dll" "-out:$exe" $cs (Join-Path $out 'inputs/PickupAcquisitionTests.cs') $nativePath 2>&1 | Out-String
    $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.log") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "ACQUISITION_COMPILE_FAILED: $name $out`n$compile" }
    $log = & $exe 2>&1 | Out-String
    $code = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $out "$name.log") -Encoding utf8
    [pscustomobject]@{name=$name; exitCode=$code; log=$log}
}
$baseline = Run-Case 'baseline' $source
Write-Host $baseline.log
if ($baseline.exitCode -ne 0 -or $baseline.log -notmatch 'PICKUP-ACQUISITION checks=(\d+) failures=0') { throw "ACQUISITION_BASELINE_FAILED: $out" }
$count = [int]$Matches[1]
$mutations = @(
    @{name='no-gun-receipt'; before='RecordPickupGun(inventory, input, result, false);'; after='GC.KeepAlive(result);'},
    @{name='no-insert-receipt'; before='if (ReferenceEquals(list, inventory.AllGuns)) RecordPickupGun(inventory, input, gun, true);'; after='GC.KeepAlive(list);'},
    @{name='no-active-consumption'; before='if (exact) RecordPickupActive(player, input, false);'; after='GC.KeepAlive(exact);'},
    @{name='no-random-scope'; before='!attempt.allowRandom || '; after=''},
    @{name='no-generation'; before='attempt.generation == pickupAcquisitionGeneration'; after='true'},
    @{name='no-epoch'; before='attempt.epoch == sessionEpoch'; after='true'},
    @{name='no-final-ownership'; before='!PickupAcquisitionOwned(attempt)'; after='false'; occurrences=2},
    @{name='replay-native'; before='if (!attempt.attempted)'; after='if (!attempt.completed)'},
    @{name='overwrite-duplicate'; before='if (attempt.inserted && !attempt.random)'; after='if (!attempt.random && attempt.acquired != null)'}
)
$results = @()
foreach ($mutation in $mutations) {
    $occurrences = if ($mutation.ContainsKey('occurrences')) { $mutation.occurrences } else { 1 }
    if (($source.Split([string[]]@($mutation.before), [StringSplitOptions]::None).Length - 1) -ne $occurrences) {
        throw "ACQUISITION_MUTATION_NOT_UNIQUE: $($mutation.name)"
    }
    $result = Run-Case $mutation.name $source.Replace($mutation.before, $mutation.after)
    if ($result.exitCode -ne 1 -or $result.log -notmatch "PICKUP-ACQUISITION checks=$count failures=[1-9]\d*" -or $result.log -match 'UNHANDLED') {
        throw "ACQUISITION_MUTATION_NOT_BEHAVIORAL: $($mutation.name) $out"
    }
    $results += [pscustomobject]@{name=$mutation.name; rejected=$true; exitCode=$result.exitCode}
}
[pscustomobject]@{status='PASS'; checks=$count; mutations=$results; inputs=$manifest; output=$out;
    realHarmony=$true; extractedNativeMethods=4; nativeUnityExecution=$false; durableReceipt=$false; npcAuthorization=$false} |
    ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "PICKUP-ACQUISITION PASS $count checks $($results.Count) mutants $out"
