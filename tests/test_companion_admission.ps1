$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\companion-admission-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs -Force
$paths = @('src\EtgMultiplayerCompanionAdmission.cs', 'src\EtgMultiplayerTombstoneLedger.cs',
    'src\EtgMultiplayerMod.cs', 'src\EtgMultiplayerWorld.cs', 'tests\NativeCompanionAdmissionTests.cs',
    'tests\test_companion_admission.ps1') | ForEach-Object { Join-Path $project $_ }
$manifest = foreach ($path in $paths) {
    $snapshot = Join-Path $inputs (Split-Path -Leaf $path)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [pscustomobject]@{ source=$path; snapshot=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash }
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
function Read-Method([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $text.IndexOf($signature, $start + 1, [StringComparison]::Ordinal) -ge 0) { throw "Missing or ambiguous method: $signature" }
    $end = $text.IndexOf('{', $start) + 1
    $depth = 1
    while ($depth -gt 0 -and $end -lt $text.Length) {
        if ($text[$end] -eq '{') { $depth++ }
        if ($text[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw "Unbalanced method: $signature" }
    $text.Substring($start, $end - $start)
}
$main = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerMod.cs'))
$world = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerWorld.cs'))
$source = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerCompanionAdmission.cs'))
$methods = @(
    (Read-Method $main 'private void HandleEnemyRemove(byte[] data)'),
    (Read-Method $main 'private void SilentRetireCompanionReplica(int id, EnemyState st, bool hadState)'),
    (Read-Method $main 'private static string EnemyGuidFromSpawnPacket(byte[] packet)'),
    (Read-Method $world 'private byte[] BuildEnemyRemovalPacket(List<int> ids, int start, int count, ICollection<int> bossDeathIds)'),
    (Read-Method $world 'private void HandleEnemyRequest(byte[] request, PeerHandle source)')
) -join "`n"
$guard = [regex]::Match($main, 'if \(DeferCompanionAdmission\(actor\)\) return;\s*if \(CompanionAdmission.ActorIsCompanion\(actor\)\)\s*\{\s*companionAdmissionSuppressed\+\+;\s*return;\s*\}')
if (!$guard.Success) { throw 'Admission guard missing or reordered' }
$reset = [regex]::Match($main, 'silentRetiredEnemyIds.Clear\(\);\s*companionAdmissionGeneration\+\+;')
if (!$reset.Success) { throw 'Reset wiring missing' }
$generated = @"
using System;
using System.Collections.Generic;
using UnityEngine;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
$methods
private void AdmissionGuard(AIActor actor) { $($guard.Value) admitted.Add(actor); }
private void ResetAdmission() { $($reset.Value) }
} }
"@
[IO.File]::WriteAllText((Join-Path $inputs 'Wiring.generated.cs'), $generated)
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
function Invoke-Suite([string]$name, [string]$product, [string]$wiring) {
    $exe = Join-Path $run "$name.exe"
    & $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" $product $wiring `
        (Join-Path $inputs 'EtgMultiplayerTombstoneLedger.cs') (Join-Path $inputs 'NativeCompanionAdmissionTests.cs') 2>&1 |
        Set-Content -LiteralPath (Join-Path $run "$name-compile.log") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed, not a caught mutation: $name ($run)" }
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run "$name.log") -Encoding utf8
    if (@($output | Where-Object { $_ -match '^Native companion admission: \d+ checks, \d+ failures\.$' }).Count -ne 1 `
        -or @($output | Where-Object { $_ -match '^UNEXPECTED ' }).Count -gt 0) { throw "Suite did not complete normally: $name ($run)" }
    [pscustomobject]@{exit=$exit; output=$output}
}
$baseline = Invoke-Suite baseline (Join-Path $inputs 'EtgMultiplayerCompanionAdmission.cs') (Join-Path $inputs 'Wiring.generated.cs')
$baseline.output | Write-Output
if ($baseline.exit -ne 0) { throw "Companion baseline failed: $run" }
$mutations = @(
    @{Name='blanket-admission'; Before='else p.OnEnemyEnabled(actor);'; After=''; Expected='unrelated nested enemy admitted once'},
    @{Name='lose-exact-result'; Before='result != null && ReferenceEquals(actor.gameObject, result)'; After='false'; Expected='exact late-initialized companion suppressed on both roles'},
    @{Name='lose-outer-scope'; Before='companionInstantiation = previous;'; After='companionInstantiation = null;'; Expected='nested exact result scopes preserve outer ownership'},
    @{Name='duplicate-callback'; Before='if (!scope.enabled.Contains(actor)) scope.enabled.Add(actor);'; After='scope.enabled.Add(actor);'; Expected='exact late-initialized companion suppressed on both roles'},
    @{Name='ignore-session'; Before='ReferenceEquals(Instance, p) && p.sessionStarted'; After='ReferenceEquals(Instance, p)'; Expected='in-flight world guard 0'},
    @{Name='ignore-floor'; Before='(p.IsClient ? p.myFloor : p.hostFloorCounter) == scope.floor'; After='true'; Expected='in-flight world guard 1'},
    @{Name='ignore-generation'; Before='p.companionAdmissionGeneration == scope.generation'; After='true'; Expected='in-flight world guard 2'},
    @{Name='ignore-primary'; Before='ContainsActor(gm.PrimaryPlayer, actor)'; After='false'; Expected='primary list affiliation'},
    @{Name='ignore-secondary'; Before='ContainsActor(gm.SecondaryPlayer, actor)'; After='false'; Expected='secondary list affiliation'},
    @{Name='ignore-owner'; Before='actor.CompanionOwner != null'; After='false'; Expected='owner affiliation'},
    @{Name='ignore-controller'; Before='actor.GetComponent<CompanionController>() != null'; After='false'; Expected='controller affiliation'},
    @{Name='dead-conversion'; Before='!CompanionAdmission.ActorIsCompanion(state.actor)'; After='state.actor.healthHaver.IsDead || !CompanionAdmission.ActorIsCompanion(state.actor)'; Expected='converted dead actor silently retires'},
    @{Name='lose-ledger'; Before='if (silentRetiredEnemyIds.Contains(id)) return true;'; After=''; Expected='retirement idempotent after actor lost'},
    @{Name='ignore-client'; Before='if (IsClient || state == null'; After='if (state == null'; Expected='client cannot originate retirement'},
    @{Name='ignore-state-floor'; Before='(sessionStarted && state.floor != hostFloorCounter)'; After='false'; Expected='stale floor cannot retire'},
    @{Name='unknown-flags'; Before='if (flags > 3 && flags != DeathFlagsSilentRetire) return false;'; After=''; Expected='known removal flags 5'},
    @{Name='no-callsite-guard'; Before='wrapper == null || count != expected'; After='wrapper == null'; Expected='native call count drift rejected CompanionItem'},
    @{Name='repair-republishes'; Wiring=$true; Before=' && !TryRetireCompanionEnemy(id, state)'; After=''; Expected='repair before sweep cannot publish companion definition'},
    @{Name='repair-loses-flag'; Wiring=$true; Before='if (silentRetiredEnemyIds.Contains(id))'; After='if (false)'; Expected='shared builder silent flag excludes death flags'},
    @{Name='receiver-death'; Wiring=$true; Before='if ((flags & CompanionAdmission.DeathFlagsSilentRetire) != 0)'; After='if (false)'; Expected='silent receiver avoids death corpse grace and accounting'},
    @{Name='receiver-no-burial'; Wiring=$true; Before='BuryEnemyId(id);'; After=''; Expected='receiver buries id and clears rebuild queues'},
    @{Name='reset-retains-ids'; Wiring=$true; Before='silentRetiredEnemyIds.Clear();'; After=''; Expected='floor reset clears silent ledger'}
)
$negative = foreach ($mutation in $mutations) {
    $text = if ($mutation.Wiring) { $generated } else { $source }
    if ([regex]::Matches($text, [regex]::Escape($mutation.Before)).Count -ne 1) { throw "Mutation anchor: $($mutation.Name)" }
    $path = Join-Path $run "$($mutation.Name).cs"
    [IO.File]::WriteAllText($path, $text.Replace($mutation.Before, $mutation.After))
    $product = if ($mutation.Wiring) { Join-Path $inputs 'EtgMultiplayerCompanionAdmission.cs' } else { $path }
    $wiring = if ($mutation.Wiring) { $path } else { Join-Path $inputs 'Wiring.generated.cs' }
    $result = Invoke-Suite $mutation.Name $product $wiring
    if ($result.exit -eq 0 -or -not ($result.output -contains "FAIL $($mutation.Expected)")) { throw "Mutation not caught: $($mutation.Name)" }
    Write-Host "MUTATION-REJECTED $($mutation.Name)"
    [pscustomobject]@{name=$mutation.Name; compiled=$true; completed=$true; expected=$mutation.Expected; caught=$true}
}
$snap = Read-Method $main 'private void BroadcastEnemySnap()'
$enable = Read-Method $main 'internal void OnEnemyEnabled(AIActor actor)'
$wiringChecks = @(
    $main.Contains('InstallCompanionAdmissionHooks(h);'),
    ($enable.IndexOf('DeferCompanionAdmission(actor)') -lt $enable.IndexOf('if (IsClient)')),
    ($snap.IndexOf('TryRetireCompanionEnemy(kv.Key, kv.Value)') -lt $snap.IndexOf('if (a == null)')),
    ($snap.IndexOf('TryRetireCompanionEnemy(kv.Key, kv.Value)') -lt $snap.IndexOf('a.healthHaver.IsDead')),
    $main.Contains('return CompanionAdmission.IsRemovalPacket(data);'),
    $snap.Contains('BuildEnemyRemovalPacket(removeIds, start, count, removeBossDeathIds)')
)
if ($wiringChecks -contains $false) { throw "Companion wiring failure: $run [$wiringChecks]" }
[pscustomobject]@{result='PASS'; nativeUnityExecution=$false;
    checks=[int]([regex]::Match(($baseline.output -join "`n"), 'admission: (\d+) checks').Groups[1].Value);
    mutations=@($negative); wiringChecks=$wiringChecks.Count; sourceManifest=(Join-Path $run 'source-manifest.json')} |
    ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Output "COMPANION-ADMISSION-PASS $run"
