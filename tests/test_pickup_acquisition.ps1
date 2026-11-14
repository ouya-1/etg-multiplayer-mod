param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) ('build/pickup-acquisition-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot)).TrimEnd('\')
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $out.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_OUTSIDE_WORKTREE' }
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_EXISTS' }
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$sourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$decompiled = Join-Path $game 'multiplayer_mod/decompiled'
$core = Join-Path $game 'BepInEx/core'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
function Method([string]$file, [string]$signature) {
    $text = Get-Content -LiteralPath (Join-Path $decompiled $file) -Raw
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
$source = Get-Content -LiteralPath (Join-Path $sourceDirectory 'EtgMultiplayerPickupAcquisition.cs') -Raw
$fixture = Join-Path $PSScriptRoot 'PickupAcquisitionTests.cs'
$generated = [Collections.Generic.List[string]]::new()
$generated.Add($nativePath)
function Run-Case([string]$name, [string]$text) {
    $cs = Join-Path $out "$name.cs"
    $generated.Add($cs)
    $text | Set-Content -LiteralPath $cs -Encoding utf8
    $exe = Join-Path $out "$name.exe"
    $generated.Add($exe)
    $compile = & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -langversion:5 -optimize- `
        "-r:$out/0Harmony.dll" "-out:$exe" $cs $fixture $nativePath 2>&1 | Out-String
    $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.log") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "ACQUISITION_COMPILE_FAILED: $name $out`n$compile" }
    $log = & $exe 2>&1 | Out-String
    $code = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $out "$name.log") -Encoding utf8
    [pscustomobject]@{name=$name; exitCode=$code; log=$log}
}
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
Write-Output "PICKUP_ACQUISITION_OUTPUT=$out"
[void](New-Item -ItemType Directory -Path $out)
$outputOwner = (Get-Acl -LiteralPath $out).Owner
$report = [ordered]@{status='INCOMPLETE'; checks=$null; mutations=@(); source=$sourceDirectory; game=$game; output=$out;
    realHarmony=$false; extractedNativeMethods=4; nativeUnityExecution=$false; durableReceipt=$false; npcAuthorization=$false;
    failure=$null; cleanup='NOT_RUN'}
try {
    $native | Set-Content -LiteralPath $nativePath -Encoding utf8
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $core $name) -Destination $out }
    $baseline = Run-Case 'baseline' $source
    Write-Host $baseline.log
    if ($baseline.exitCode -ne 0 -or $baseline.log -notmatch 'PICKUP-ACQUISITION checks=(\d+) failures=0') { throw "ACQUISITION_BASELINE_FAILED: $out" }
    $count = [int]$Matches[1]
    $report.checks = $count
    $report.realHarmony = $true
    foreach ($mutation in $mutations) {
        $occurrences = if ($mutation.ContainsKey('occurrences')) { $mutation.occurrences } else { 1 }
        if (($source.Split([string[]]@($mutation.before), [StringSplitOptions]::None).Length - 1) -ne $occurrences) {
            throw "ACQUISITION_MUTATION_NOT_UNIQUE: $($mutation.name)"
        }
        $result = Run-Case $mutation.name $source.Replace($mutation.before, $mutation.after)
        if ($result.exitCode -ne 1 -or $result.log -notmatch "PICKUP-ACQUISITION checks=$count failures=[1-9]\d*" -or $result.log -match 'UNHANDLED') {
            throw "ACQUISITION_MUTATION_NOT_BEHAVIORAL: $($mutation.name) $out"
        }
        $report.mutations += [pscustomobject]@{name=$mutation.name; rejected=$true; exitCode=$result.exitCode}
    }
    $report.status = 'PASS'
} catch { $report.status = 'FAILED'; $report.failure = $_.Exception.Message; throw }
finally {
    try {
        if ((Get-Acl -LiteralPath $out).Owner -ne $outputOwner) { throw 'OUTPUT_OWNER_CHANGED' }
        $cursor = $out
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and $_.CommandLine -and
            $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in (@($generated.ToArray()) + @($dependencies | ForEach-Object { Join-Path $out $_ }))) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $out) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SCRATCH_REPARSE' }
                Remove-Item -LiteralPath $path -Force
            }
        }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch { $report.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally {
        $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
    }
}
Write-Host "PICKUP-ACQUISITION PASS $count checks $($report.mutations.Count) mutants $out"
