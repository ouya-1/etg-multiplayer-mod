#requires -Version 7
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = (Join-Path $PSScriptRoot '../src'),
    [string]$Revision,
    [switch]$SkipMutations
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($run) -ne $tempRoot) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $run) { throw 'OUTPUT_NOT_FRESH' }
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$capture = if ($Revision) { 'EtgMultiplayerProjectiles.cs' } else { 'EtgMultiplayerProjectileNativeCapture.cs' }
foreach ($name in @('EtgMultiplayerNativeCorpseCapture.cs', 'EtgMultiplayerCorpses.cs', 'EtgMultiplayerEntityIds.cs',
    $capture, 'EtgMultiplayerMod.cs')) {
    if ($Revision) {
        $content = @(& git -C $project show "${Revision}:src/$name")
        if ($LASTEXITCODE -ne 0) { throw "Cannot read product revision: $name" }
        [IO.File]::WriteAllText((Join-Path $inputs $name), ($content -join "`n"))
    } else {
        Copy-Item -LiteralPath (Join-Path $SourceDirectory $name) -Destination (Join-Path $inputs $name)
    }
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'NativeCorpseCaptureTests.cs') -Destination $inputs
function Read-Method([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $text.IndexOf($signature, $start + 1, [StringComparison]::Ordinal) -ge 0) {
        throw "Missing or ambiguous source method: $signature"
    }
    $brace = $text.IndexOf('{', $start)
    $depth = 1
    $end = $brace + 1
    while ($depth -gt 0 -and $end -lt $text.Length) {
        if ($text[$end] -eq '{') { $depth++ }
        if ($text[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw "Unbalanced source method: $signature" }
    $text.Substring($start, $end - $start)
}
$corpses = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerCorpses.cs'))
$projectiles = [IO.File]::ReadAllText((Join-Path $inputs $capture))
$main = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerMod.cs'))
$methods = @(
    (Read-Method $corpses 'private void NoteCorpseClaim(ushort entityId, Vector2 at)'),
    (Read-Method $projectiles 'private bool TryFindEnemyActor(AIActor actor, out int id)')
) -join "`n"
$generated = "using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $methods } }"
[IO.File]::WriteAllText((Join-Path $inputs 'Wiring.generated.cs'), $generated)
$source = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerNativeCorpseCapture.cs'))
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
function Invoke-Suite([string]$name, [string]$product, [string]$wiring) {
    $exe = Join-Path $run "$name.exe"
    & $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" $product $wiring (Join-Path $inputs 'EtgMultiplayerEntityIds.cs') (Join-Path $inputs 'NativeCorpseCaptureTests.cs') 2>&1 |
        Set-Content -LiteralPath (Join-Path $run "$name-compile.log") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed, not a caught mutation: $name ($run)" }
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run "$name.log") -Encoding utf8
    if (@($output | Where-Object { $_ -match '^Native corpse capture: \d+ checks, \d+ failures\.$' }).Count -ne 1) {
        throw "Suite did not complete: $name ($run)"
    }
    [pscustomobject]@{exit=$exit; output=$output}
}
$baseline = Invoke-Suite baseline (Join-Path $inputs 'EtgMultiplayerNativeCorpseCapture.cs') (Join-Path $inputs 'Wiring.generated.cs')
$baseline.output | Write-Output
[pscustomobject]@{result= $(if ($baseline.exit -eq 0) { 'PASS' } else { 'FAIL' }); nativeUnityExecution=$false;
    sourceDirectory=$SourceDirectory; revision=$Revision; exitCode=$baseline.exit;
    checks=[int]([regex]::Match(($baseline.output -join "`n"), 'capture: (\d+) checks').Groups[1].Value);
    failures=[int]([regex]::Match(($baseline.output -join "`n"), 'checks, (\d+) failures').Groups[1].Value)} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
if ($baseline.exit -ne 0) { throw "Native corpse baseline failed: $run" }
$mutations = @(
    @{Name='reject-zero-owner'; Before='|| !CanCreateEnemyDummies() || actor == null'; After='|| !CanCreateEnemyDummies() || entity == 0 || actor == null'; Expected='allocated boundary corpse binds immediately'},
    @{Name='reject-zero-lookup'; Before='id >= 0 && id <= ushort.MaxValue'; After='id > 0 && id <= ushort.MaxValue'; Expected='allocated boundary corpse binds immediately'},
    @{Name='no-retention'; Wiring=$true; Before='RememberNativeCorpseOwner(entityId);'; After=''; Expected='delayed native death survives enemy removal and eight seconds'},
    @{Name='late-proximity-claim'; Wiring=$true; Before='if (corpseObjectByEntity.ContainsKey(entityId)) return;'; After=''; Expected='early binding prevents later proximity claim'},
    @{Name='ignore-prefab'; Before='!ReferenceEquals(prefab, scope.owner.prefab)'; After='false'; Expected='foreign prefab cannot claim'},
    @{Name='ignore-registry'; Before='&& StaticReferenceManager.AllCorpses.Contains(__state.spawned)'; After=''; Expected='unregistered spawn cannot bind'},
    @{Name='bind-native-exception'; Before='&& __exception == null'; After=''; Expected='native exception cannot bind'},
    @{Name='swallow-native-exception'; Before='return __exception;'; After='return null;'; Expected='native exception identity preserved'},
    @{Name='inherit-nested'; Before='nativeCorpseScope = null;'; After=''; Expected='unrelated nested death cannot inherit outer ownership'},
    @{Name='lose-outer-scope'; Before='nativeCorpseScope = __state != null ? __state.previous : null;'; After='nativeCorpseScope = null;'; Expected='nested tracked scope restored'},
    @{Name='ignore-floor'; Before='owner.floor == hostFloorCounter'; After='true'; Expected='in-flight guard 4'},
    @{Name='ignore-generation'; Before='owner.generation == nativeCorpseGeneration'; After='true'; Expected='in-flight guard 5'},
    @{Name='ignore-expiry'; Before='BraveTime.ScaledTimeSinceStartup <= owner.expires'; After='true'; Expected='expired retained owner cannot bind'},
    @{Name='ignore-client'; Before='!IsClient && hosting && sessionStarted'; After='hosting && sessionStarted'; Expected='in-flight guard 0'},
    @{Name='ignore-host'; Before='!IsClient && hosting && sessionStarted'; After='!IsClient && sessionStarted'; Expected='in-flight guard 1'},
    @{Name='ignore-session'; Before='!IsClient && hosting && sessionStarted'; After='!IsClient && hosting'; Expected='in-flight guard 2'},
    @{Name='ignore-world-ready'; Before='&& BraveTime.ScaledTimeSinceStartup <= owner.expires && CanCreateEnemyDummies();'; After='&& BraveTime.ScaledTimeSinceStartup <= owner.expires;'; Expected='in-flight guard 3'},
    @{Name='unbounded-owners'; Before='nativeCorpseOwners.Count >= 256'; After='nativeCorpseOwners.Count >= 257'; Expected='retained owners bounded'},
    @{Name='skip-bound-map'; Before='corpseBoundObjects[instance] = corpse;'; After=''; Expected='all authoritative maps bound'},
    @{Name='keep-consumed-owner'; Before='nativeCorpseOwners.Remove(owner.entity);'; After=''; Expected='exact binding consumes claim and retained owner'},
    @{Name='keep-consumed-claim'; Before='if (corpseClaims[i].entityId == owner.entity) corpseClaims.RemoveAt(i);'; After='if (false) corpseClaims.RemoveAt(i);'; Expected='exact binding consumes claim and retained owner'},
    @{Name='overwrite-entity'; Before=' || corpseObjectByEntity.ContainsKey(owner.entity)'; After=''; Expected='duplicate entity cannot rebind'},
    @{Name='overwrite-spawn'; Before=' || scope.spawned != null'; After=''; Expected='one exact spawn per native call'},
    @{Name='unbounded-errors'; Before='++nativeCorpseCaptureErrors <= 8'; After='++nativeCorpseCaptureErrors <= 9'; Expected='observation errors bounded'}
)
if ($SkipMutations) { $mutations = @() }
$negative = foreach ($mutation in $mutations) {
    $text = if ($mutation.Wiring) { $generated } else { $source }
    if ([regex]::Matches($text, [regex]::Escape($mutation.Before)).Count -ne 1) { throw "Mutation anchor: $($mutation.Name)" }
    $path = Join-Path $run "$($mutation.Name).cs"
    [IO.File]::WriteAllText($path, $text.Replace($mutation.Before, $mutation.After))
    $product = if ($mutation.Wiring) { Join-Path $inputs 'EtgMultiplayerNativeCorpseCapture.cs' } else { $path }
    $wiring = if ($mutation.Wiring) { $path } else { Join-Path $inputs 'Wiring.generated.cs' }
    $result = Invoke-Suite $mutation.Name $product $wiring
    if ($result.exit -eq 0 -or -not ($result.output -contains "FAIL $($mutation.Expected)")) { throw "Mutation not caught: $($mutation.Name)" }
    Write-Host "MUTATION-REJECTED $($mutation.Name)"
    [pscustomobject]@{name=$mutation.Name; compiled=$true; completed=$true; expected=$mutation.Expected; caught=$true}
}
$wiringChecks = @(
    ($main.Contains('InstallNativeCorpseHooks(h);') -or
        $main.Contains('TryInstallStartupHook("InstallNativeCorpseHooks", () => InstallNativeCorpseHooks(h));')),
    (Read-Method $corpses 'private void ResetCorpseState(string reason)').Contains('ResetNativeCorpseCapture();'),
    (Read-Method $corpses 'private void TickCorpseSync(float dt)').Contains('PruneNativeCorpseOwners();'),
    $corpses.Contains('if (nativeCorpseOwners.ContainsKey(claim.entityId)) continue;')
)
if ($wiringChecks -contains $false) { throw "Native corpse wiring failure: $run" }
[pscustomobject]@{result='PASS'; nativeUnityExecution=$false; checks=[int]([regex]::Match(($baseline.output -join "`n"), 'capture: (\d+) checks').Groups[1].Value);
    failures=0; sourceDirectory=$SourceDirectory; revision=$Revision; mutations=@($negative); wiringChecks=$wiringChecks.Count} |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Output "NATIVE-CORPSE-CAPTURE-PASS $run"
