#requires -Version 7
# #2581: project the real guard, owner, snapshots and finally clauses; replace native work only.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
param([switch]$ProjectionOnly, [string]$Pickups, [string]$Core)
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../src'
. (Join-Path $PSScriptRoot '../tools/test_input_index.ps1')
$byLeaf = @{}
foreach ($f in Get-EtgmSourceFile $src) { $byLeaf.Add($f.Name, $f.FullName) }
function Product($part) { [IO.File]::ReadAllText($byLeaf["EtgMultiplayer$part.cs"]) }
function One($text,$pattern) {
    $matchesFound = [regex]::Matches($text,$pattern)
    if ($matchesFound.Count -ne 1) { throw "Expected one $pattern; got $($matchesFound.Count)" }
    $matchesFound[0].Value
}
if (!$Pickups) { $Pickups = Product Pickups }
if (!$Core) { $Core = Product SharedPickupSpawnScopeCore }
$opts = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$unit = [CSharpSyntaxTree]::ParseText($Core,$opts).GetRoot()
$ns = $unit.Members[0]
if ($unit.ContainsDiagnostics -or $unit.Members.Count -ne 1 -or $ns -isnot [NamespaceDeclarationSyntax] -or
    $ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1) { throw 'Invalid spawn scope compilation unit' }
$scopeType = $ns.Members[0]
$modifiers = 'internal sealed'
# Pinned historical sources can still request the old class-body projection.
if ($ProjectionOnly -and $PSBoundParameters.ContainsKey('Core') -and $scopeType.Identifier.ValueText -ceq 'EtgMultiplayerPlugin') {
    if ($scopeType.Modifiers.ToString() -cne 'public partial' -or $scopeType.Members.Count -ne 1) { throw 'Invalid historical scope owner' }
    $scopeType = $scopeType.Members[0]
    $modifiers = 'private sealed'
}
if ($scopeType -isnot [ClassDeclarationSyntax] -or $scopeType.Identifier.ValueText -cne 'SharedPickupSpawnScopeCore' -or
    $scopeType.Modifiers.ToString() -cne $modifiers) { throw 'Wrong spawn scope declaration' }
$guard = @(
    'private sealed class PickupsLocalState {'
    One $Pickups 'internal readonly SharedPickupSpawnScopeCore spawn = new SharedPickupSpawnScopeCore\(\);'
    '}'
    One $Pickups 'private readonly PickupsLocalState pickupsLocalState = new PickupsLocalState\(\);'
    One $Pickups 'private bool spawningSharedPickup \{ get \{ return pickupsLocalState.spawn.Active; \} \}'
) -join [char]10
# Older consumers insert this whole snippet inside their harness class. The main
# test below instead compiles the full production file in its real namespace.
if ($ProjectionOnly) { return ($scopeType.ToString(), $guard -join [char]10) }

$parts = 'Pickups','CurrencyWorldView','HeartStorageDrops','RecoveryCommit','RecoveryState',
    'NpcGunslingTaskRecovery','NpcTradeDelivery','NpcWinchesterChestRecovery'
$all = ($byLeaf.Values | ForEach-Object { [IO.File]::ReadAllText($_) }) -join [char]10
foreach ($pair in @(@('Enter',8),@('Restore',7),@('Clear',1))) {
    if ([regex]::Matches($all, "\bpickupsLocalState\.spawn\.$($pair[0])\(").Count -ne $pair[1]) {
        throw "Unexpected number of $($pair[0]) calls"
    }
}
if ($all -cmatch '\bspawningSharedPickup\s*=(?!=)' -or [regex]::Matches($all,'\bspawningSharedPickup\b').Count -ne 19) {
    throw 'Expected read-only property and 18 reads'
}
$methods = foreach ($part in $parts) {
    $text = Product $part
    $tree = [CSharpSyntaxTree]::ParseText($text,$opts)
    if ($tree.GetRoot().ContainsDiagnostics) { throw "C#5 syntax: $part" }
    $prefix = if ($part -eq 'HeartStorageDrops') { 'plugin.' } else { '' }
    $scope = $prefix + 'pickupsLocalState.spawn.'
    $enter = One $text ([regex]::Escape($scope+'Enter();'))
    $pos = $text.IndexOf($enter,[StringComparison]::Ordinal)
    $capture = ''
    if ($part -eq 'Pickups') {
        $exit = $scope+'Clear();'
    } else {
        $snapshot = One $text ('\b\w+ = '+[regex]::Escape($prefix+'spawningSharedPickup;'))
        if ($text.IndexOf($snapshot) -ge $pos) { throw "Late snapshot: $part" }
        $capture = 'bool '+$snapshot
        $exit = $scope+'Restore('+$snapshot.Split(' ')[0]+');'
    }
    $tries = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [TryStatementSyntax] -and $_.Finally -and $_.Finally.ToString().Contains($exit)
    })
    $nested = $part -eq 'RecoveryState'
    if ($tries.Count -ne (1+[int]$nested) -or $tries[0].SpanStart -lt $pos -or
        $text.Substring($pos,$tries[0].SpanStart-$pos) -match '[{}]') { throw "Wrong try/finally: $part" }
    $cleanup = $tries[-1].Finally.Block.Statements | Where-Object { $_.ToString() -ceq $exit }
    if (!$cleanup) { throw "Missing unconditional cleanup: $part" }
    $tail = $tries[0].Finally.ToString()
    if ($nested -and ($text -cnotmatch 'spawn\.Enter\(\);\s*pickupStateReplay\.BeginReplay\(\);\s*pickupGrantAndIdentity\.BeginGrant\(\);\s*recoveryApplyScope\.BeginApply\(\);' -or
        $tail -cnotmatch 'recoveryApplyScope\.RestoreApply\(oldRecovery\);\s*pickupGrantAndIdentity\.RestoreGrant\(oldGrant\);\s*pickupStateReplay\.RestoreReplay\(oldState\);\s*pickupsLocalState\.spawn\.Restore\(oldSpawn\);\s*MidGameSaveData')) { throw 'Recovery flag order' }
    if ($nested) {
        foreach ($binding in @(@('PickupState','Replay','applyingPickupState'), @('PickupGrantAndIdentityCore','Grant','applyingPickupGrant'), @('RecoveryState','Apply','applyingRecovery'))) {
            $unit = Product $binding[0]
            $op = $binding[1]; $flag = $binding[2]
            $null = One $unit ("void Begin" + $op + "\(\)\s*\{\s*" + $flag + " = true;\s*\}")
            $null = One $unit ("void Restore" + $op + "\(bool previous\)\s*\{\s*" + $flag + " = previous;\s*\}")
        }
    }
    if ($part -eq 'NpcWinchesterChestRecovery' -and $tail -cnotmatch 'npcWinchesterChestInitializing = previousInitializing;\s*npcPersonalSpawnPlayer = previousPlayer; npcPersonalSpawnOwner = previousOwner;\s*pickupsLocalState.spawn.Restore') { throw 'Chest cleanup order' }
    if ($part -eq 'NpcGunslingTaskRecovery' -and $tail -cnotmatch 'npcPersonalSpawnPlayer = previousPlayer;\s*pickupsLocalState.spawn.Restore') { throw 'Gunsling cleanup order' }
    $body = if ($nested) { 'try { work(); } finally { try { cleanup(); } finally { '+$cleanup+' } }' }
            else { 'try { work(); } finally { '+$cleanup+' }' }
    "void $part(Action work) { var plugin = this; $capture $enter $body }"
}
$code = @"
using System;
using EtgMultiplayer;
$Core
public class R1 {
    $guard
    $($methods -join [char]10)
    Action cleanup = delegate {};
    static int checks;
    static void Check(bool value, string label) {
        if (!value) throw new Exception(label);
        ++checks;
    }
    public static int Run() {
        var p = new R1();
        var other = new R1();
        Action<Action>[] sites = { $(($parts | ForEach-Object { 'p.'+$_ }) -join ', ') };
        foreach (var site in sites)
            foreach (bool old in new[] {false,true})
                foreach (bool fail in new[] {false,true}) {
                    p.pickupsLocalState.spawn.Restore(old);
                    bool seen = false, caught = false;
                    try {
                        site(delegate {
                            seen = p.spawningSharedPickup && !other.spawningSharedPickup;
                            if (fail) throw new InvalidOperationException();
                        });
                    } catch (InvalidOperationException) { caught = true; }
                    Check(seen && caught == fail,site.Method.Name+" entry");
                    Check(p.spawningSharedPickup == (old && site != sites[0]),site.Method.Name+" exit");
                }
        p.pickupsLocalState.spawn.Clear();
        p.CurrencyWorldView(delegate {
            p.HeartStorageDrops(delegate { Check(p.spawningSharedPickup,"nested enter"); });
            Check(p.spawningSharedPickup,"nested restore");
            p.Pickups(delegate { Check(p.spawningSharedPickup,"nested Pickups"); });
            Check(!p.spawningSharedPickup,"nested clear");
        });
        Check(!p.spawningSharedPickup && !other.spawningSharedPickup,"isolated");
        p.cleanup = delegate { throw new InvalidOperationException(); };
        try { p.RecoveryState(delegate {}); throw new Exception("cleanup not run"); }
        catch (InvalidOperationException) { Check(!p.spawningSharedPickup,"inner finally"); }
        return checks;
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$checks = [R1]::Run()
"R1 PASS: $checks checks, 32 path cases, 8 Enter, 7 Restore, 1 Clear, 18 reads, 0 writes, 0 failures; native=false"
