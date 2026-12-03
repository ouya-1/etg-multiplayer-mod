#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [switch]$PositiveOnly
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'OutputDirectory must be absolute.' }
$run = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($run) -ine $tempRoot -or (Test-Path -LiteralPath $run)) {
    throw 'OutputDirectory must be a fresh direct TEMP child.'
}
function Assert-PlainAncestors {
    $ancestor = [IO.DirectoryInfo]::new($run)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
}
Assert-PlainAncestors
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).GetOwner([Security.Principal.SecurityIdentifier]).Value
$owned = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    status = 'INCOMPLETE'; sourceDirectory = $sourceRoot; outputDirectory = $run
    positiveOnly = [bool]$PositiveOnly; nativeUnityExecution = $false; window = 'NOT_USED'
    boundary = 'Actual CompanionAdmission and TombstoneLedger plus extracted product removal, repair and admission wiring, using existing NativeCompanionAdmissionTests assertions. Unity objects, Instantiate/OnEnable scheduling, Harmony installation/IL inputs and presentation dependencies are CLR models. No installed game assembly, native creation method execution, companion targeting or pixels.'
    runs = @(); mutations = @(); wiringChecks = 0; cleanup = 'NOT_RUN'
}
Write-Output "COMPANION_ADMISSION_OUTPUT=$run"
function Generated([string]$name, [string]$text) {
    $path = Join-Path $run $name
    $owned.Add($path)
    [IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false))
    return $path
}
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
$failed = $false
try {
$main = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerMod.cs'))
$world = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerWorld.cs'))
$productPath = Join-Path $sourceRoot 'EtgMultiplayerCompanionAdmission.cs'
$source = [IO.File]::ReadAllText($productPath)
$methods = @(
    (Read-Method $main 'private void HandleEnemyRemove(byte[] data)'),
    (Read-Method $main 'private void SilentRetireCompanionReplica(int id, EnemyState st, bool hadState)'),
    (Read-Method $main 'private static string EnemyGuidFromSpawnPacket(byte[] packet)'),
    (Read-Method $world 'private byte[] BuildEnemyRemovalPacket(List<int> ids, int start, int count, ICollection<int> bossDeathIds,'),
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
private void QueuePendingClientRoomClearTerminal(int id, byte[] definition, string guid) { }
private void AdmissionGuard(AIActor actor) { $($guard.Value) admitted.Add(actor); }
private void ResetAdmission() { $($reset.Value) }
} }
"@
$wiringPath = Generated 'Wiring.generated.cs' $generated
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
function Invoke-Suite([string]$name, [string]$product, [string]$wiring) {
    $exe = Join-Path $run "$name.exe"
    $owned.Add($exe)
    $record = [ordered]@{ name=$name; compileExit=$null; testExit=$null; checks=0; failures=0; completed=$false }
    $result.runs += $record
    & $compiler -nologo -noconfig -r:System.dll -r:System.Core.dll -utf8output -codepage:65001 -langversion:5 "-out:$exe" $product $wiring `
        (Join-Path $sourceRoot 'EtgMultiplayerTombstoneLedger.cs') (Join-Path $PSScriptRoot 'NativeCompanionAdmissionTests.cs') 2>&1 |
        Set-Content -LiteralPath (Join-Path $run "$name-compile.log") -Encoding utf8
    $record.compileExit = $LASTEXITCODE
    if ($record.compileExit -ne 0) { throw "Compilation failed, not a caught mutation: $name ($run)" }
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $exit = $LASTEXITCODE
    $record.testExit = $exit
    $output | Set-Content -LiteralPath (Join-Path $run "$name.log") -Encoding utf8
    $summary = @($output | Where-Object { $_ -match '^Native companion admission: \d+ checks, \d+ failures\.$' })
    if ($summary.Count -ne 1 `
        -or @($output | Where-Object { $_ -match '^UNEXPECTED ' }).Count -gt 0) { throw "Suite did not complete normally: $name ($run)" }
    $null = $summary[0] -match 'admission: (\d+) checks, (\d+) failures'
    $record.checks = [int]$Matches[1]; $record.failures = [int]$Matches[2]; $record.completed = $true
    Write-Host "$name checks=$($record.checks) failures=$($record.failures)"
    [pscustomobject]@{exit=$exit; output=$output}
}
$baseline = Invoke-Suite baseline $productPath $wiringPath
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
    @{Name='unknown-flags'; Before='if (flags != DeathFlagsSilentRetire'; After='if (false'; Expected='known removal flags 5'},
    @{Name='no-callsite-guard'; Before='wrapper == null || count != expected'; After='wrapper == null'; Expected='native call count drift rejected CompanionItem'},
    @{Name='repair-republishes'; Wiring=$true; Before=' && !TryRetireCompanionEnemy(id, state)'; After=''; Expected='repair before sweep cannot publish companion definition'},
    @{Name='repair-loses-flag'; Wiring=$true; Before='if (silentRetiredEnemyIds.Contains(id))'; After='if (false)'; Expected='shared builder silent flag excludes death flags'},
    @{Name='receiver-death'; Wiring=$true; Before='if ((flags & CompanionAdmission.DeathFlagsSilentRetire) != 0)'; After='if (false)'; Expected='silent receiver avoids death corpse grace and accounting'},
    @{Name='receiver-no-burial'; Wiring=$true; Before='BuryEnemyId(id);'; After=''; Expected='receiver buries id and clears rebuild queues'},
    @{Name='reset-retains-ids'; Wiring=$true; Before='silentRetiredEnemyIds.Clear();'; After=''; Expected='floor reset clears silent ledger'}
)
if (!$PositiveOnly) {
$negative = foreach ($mutation in $mutations) {
    $text = if ($mutation.Wiring) { $generated } else { $source }
    if ([regex]::Matches($text, [regex]::Escape($mutation.Before)).Count -ne 1) { throw "Mutation anchor: $($mutation.Name)" }
    $path = Generated "$($mutation.Name).cs" ($text.Replace($mutation.Before, $mutation.After))
    $product = if ($mutation.Wiring) { $productPath } else { $path }
    $wiring = if ($mutation.Wiring) { $path } else { $wiringPath }
    $suiteResult = Invoke-Suite $mutation.Name $product $wiring
    if ($suiteResult.exit -eq 0 -or -not ($suiteResult.output -contains "FAIL $($mutation.Expected)")) { throw "Mutation not caught: $($mutation.Name)" }
    Write-Host "MUTATION-REJECTED $($mutation.Name)"
    [pscustomobject]@{name=$mutation.Name; compiled=$true; completed=$true; expected=$mutation.Expected; caught=$true}
}
    $result.mutations = @($negative)
}
$snap = Read-Method $main 'private void BroadcastEnemySnap()'
$enable = Read-Method $main 'internal void OnEnemyEnabled(AIActor actor)'
$wiringChecks = @(
    $main.Contains('InstallCompanionAdmissionHooks(h);'),
    ($enable.IndexOf('DeferCompanionAdmission(actor)') -lt $enable.IndexOf('if (IsClient)')),
    ($snap.IndexOf('TryRetireCompanionEnemy(kv.Key, kv.Value)') -lt $snap.IndexOf('if (a == null)')),
    ($snap.IndexOf('TryRetireCompanionEnemy(kv.Key, kv.Value)') -lt $snap.IndexOf('a.healthHaver.IsDead')),
    $main.Contains('return CompanionAdmission.IsRemovalPacket(data);'),
    $snap.Contains('BuildEnemyRemovalPacket(removeIds, start, count, removeBossDeathIds,')
)
if ($wiringChecks -contains $false) { throw "Companion wiring failure: $run [$wiringChecks]" }
$result.wiringChecks = $wiringChecks.Count
$result.status = if ($PositiveOnly) { 'PASS_POSITIVE_ONLY' } else { 'PASS_OFFLINE_ONLY' }
} catch {
    $failed = $true; $result.status = 'FAILED'; $result.error = $_.Exception.Message
} finally {
    $canWrite = $false
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($run)) -ine $tempRoot) { throw 'Cleanup escaped TEMP child.' }
        Assert-PlainAncestors
        if ((Get-Acl -LiteralPath $run).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) { throw 'Output owner changed.' }
        $canWrite = $true
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $process = $_
            $uses = $process.ExecutablePath -and $process.ExecutablePath.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase)
            if (!$uses -and $process.CommandLine) {
                foreach ($path in $owned) { if ($process.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $uses = $true; break } }
            }
            $process.ProcessId -ne $PID -and $uses
        })
        if ($live.Count) { throw 'Live process consumes generated inputs.' }
        foreach ($path in $owned) {
            $absolute = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($absolute) -ine $run) { throw 'Scratch outside output.' }
            if (!(Test-Path -LiteralPath $absolute)) { continue }
            $item = Get-Item -LiteralPath $absolute -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Scratch changed kind.' }
            if ((Get-Acl -LiteralPath $absolute).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) { throw 'Scratch owner changed.' }
        }
        foreach ($path in $owned) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
        }
        $result.cleanup = 'REMOVED_OWNED_SOURCES_AND_EXECUTABLES; RETAINED_LOGS_RESULT'
    } catch { $failed = $true; $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    if ($canWrite) { $result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8 }
    $result | ConvertTo-Json -Depth 7
}
if ($failed) { throw 'Companion admission execution or cleanup failed; inspect retained result/logs.' }
