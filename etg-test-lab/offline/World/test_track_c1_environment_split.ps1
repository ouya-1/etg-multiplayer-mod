#requires -Version 7.0
# Read-only test: compare exact members to a pinned checkout and exercise production rule adapters.
$ErrorActionPreference = 'Stop'
$env:GIT_OPTIONAL_LOCKS = '0'
$repo = (Join-Path $PSScriptRoot '../../..')
function Resolve-EtgmSrc([string]$fileName, [string]$revision) {
    if ($revision) {
        $tree = git --no-optional-locks -c core.fsmonitor=false --no-pager -C $repo ls-tree -r --name-only $revision -- src
        if ($LASTEXITCODE) { throw "Cannot list src at $revision" }
        $hits = @($tree | Where-Object { [IO.Path]::GetFileName($_) -eq $fileName })
    } else {
        $hits = @(Get-ChildItem -LiteralPath (Join-Path $repo 'src') -Recurse -File -Force -Filter $fileName | ForEach-Object FullName)
    }
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0]
}
$units = @('', 'Requests', 'NativeHooks', 'IdentityIndex', 'SceneObjects', 'ReplayViews')
$checks = 0
function Check([bool]$ok, [string]$why) {
    if (!$ok) { throw "C1 FAIL: $why" }
    $script:checks++
}
function Parse([string]$code, [string]$label) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        $code, $options, $label, [Text.Encoding]::UTF8, [Threading.CancellationToken]::None)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    Check ($errors.Count -eq 0) "$label C#5 syntax: $($errors -join '; ')"
    ,$tree
}
function Members($tree) {
    $decls = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    Check ($decls.Count -eq 1) "$($tree.FilePath) plugin partial count"
    $decls[0].Members
}
function Method($members, [string]$name, [int]$arity) {
    $selected = @($members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq $name -and $_.ParameterList.Parameters.Count -eq $arity })
    Check ($selected.Count -eq 1) "$name/$arity signature count"
    $selected[0]
}
function Field($members, [string]$name) {
    $selected = @($members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    Check ($selected.Count -eq 1) "$name field count"
    $selected[0]
}
function TextOf($node) { $node.ToString() -replace '\r\n', ([string][char]10) }

# The Add-Type bootstrap loads Roslyn; both it and the actual projection are in memory.
Add-Type -TypeDefinition 'internal sealed class C1RoslynBootstrap {}' -CompilerOptions '/langversion:5'
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$pin = '68f9f7f9:' + (Resolve-EtgmSrc 'EtgMultiplayerEnvironment.cs' '68f9f7f9')
$beforeLines = @(& git --no-optional-locks --no-pager -C $repo show --no-textconv $pin)
Check ($LASTEXITCODE -eq 0 -and $beforeLines.Count -gt 7000) "pinned source $pin"
$before = @(Members (Parse ($beforeLines -join [char]10) $pin))
$source = @()
$rootMembers = @()
foreach ($unit in $units) {
    $path = Resolve-EtgmSrc "EtgMultiplayerEnvironment$unit.cs"
    $text = [IO.File]::ReadAllText($path)
    Check ([IO.File]::ReadAllLines($path).Length -le 2000) "$path <= 2000 lines"
    $members = @(Members (Parse $text $path))
    if (!$unit) { $rootMembers = $members }
    if ($unit -ceq 'Requests') {
        $trapAdapters = @($members | Where-Object { $_.ToString().Contains('TrapAndFuseRules.') })
        Check ($trapAdapters.Count -eq 26) 'W7-08 has exactly 14 constant aliases and 12 method forwarders'
        $members = @($members | Where-Object { $trapAdapters -notcontains $_ })
    }
    $source += $members
}
$rulePath = Resolve-EtgmSrc 'EtgMultiplayerEnvironmentRefactorRules.cs'
$rules = [IO.File]::ReadAllText($rulePath)
$ruleTree = Parse $rules $rulePath
Check ([IO.File]::ReadAllLines($rulePath).Length -le 2000) 'rules <= 2000 lines'
$ruleTypes = @($ruleTree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] })
Check ($ruleTypes.Count -eq 1 -and $ruleTypes[0].Identifier.ValueText -ceq 'EnvironmentRefactorRules' -and
    $ruleTypes[0].Modifiers.ValueText -cnotcontains 'partial' -and $rules -notmatch 'UnityEngine|HarmonyLib|EtgMultiplayerPlugin') 'rules do not depend on Unity, Harmony, or plugin partial'
# A historical field/file inventory is not a runtime contract. Preserve the
# callable adapter signatures and the actual ordered Harmony patch expressions.
foreach ($pair in @(@('ClassifyEnvironmentRequest',3),@('IsReceiptTerminal',2))) {
    $old = Method $before $pair[0] $pair[1]
    $new = Method $source $pair[0] $pair[1]
    $oh = $old.ToString().Substring(0,$old.Body.Span.Start-$old.Span.Start) -replace '\s+',' '
    $nh = $new.ToString().Substring(0,$new.Body.Span.Start-$new.Span.Start) -replace '\s+',' '
    Check ($oh -ceq $nh) "adapter signature $($pair[0])"
}
function PatchSites($method) {
    @($method.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'harmony.Patch'
    } | ForEach-Object { ($_.ToString() -replace '\s+',' ') })
}
$hooks = Method $rootMembers 'InstallEnvironmentHooks' 1
$pinnedSites = @(PatchSites (Method $before 'InstallEnvironmentHooks' 1))
$currentSites = @(PatchSites $hooks)
$synergy = 'harmony.Patch(AccessTools.EnumeratorMoveNext(synergyChest), transpiler: new HarmonyMethod(hooks, "CoopChestModeTranspiler"))'
Check (@($currentSites -ceq $synergy).Count -eq 1 -and $hooks.ToString().Contains('AccessTools.Method(typeof(Chest), "HandleSynergyGambleChest")')) 'delayed chest action hook'
$synergyStart = 'harmony.Patch(synergyChest, postfix: new HarmonyMethod(hooks, "ChestSynergyStarted"))'
Check (@($currentSites -ceq $synergyStart).Count -eq 1) 'delayed chest creation hook'
$currentSites = @($currentSites | Where-Object { $_ -cne $synergy -and $_ -cne $synergyStart })
$extra = @($currentSites | Where-Object { $_ -match 'AccessTools\.Method\(typeof\(Chest\), "SpawnBehavior_CR"\),\s*postfix: new HarmonyMethod\(hooks, "ChestTerminalSpawnPostfix"\)' })
Check ($extra.Count -eq 1) 'verified new chest terminal callback'
$minor = @($currentSites | Where-Object { $_ -match 'AccessTools\.Method\(typeof\(MinorBreakable\), "HandleSynergies"\),\s*transpiler: new HarmonyMethod\(hooks.GetMethod\("MinorBlankTranspiler"\)\)' })
Check ($minor.Count -eq 1) 'minor synergy query only at native HandleSynergies'
$moduleSites = @(
    'harmony.Patch(origin, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ModuleBlankOriginIL"))'
    'harmony.Patch(AccessTools.Method(typeof(SilencerInstance), "OnDestroy"), postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ForgetModuleBlank"))'
    'harmony.Patch(AccessTools.Method(typeof(SilencerInstance), "DestroyBulletsInRange"), transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ModuleBlankRangeIL"))'
)
Check ((@($currentSites | Where-Object { $moduleSites -ccontains $_ }) -join [char]10) -ceq ($moduleSites -join [char]10)) 'exact module blank callbacks and order'
$originLoop = @($hooks.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForEachStatementSyntax] -and $_.Identifier.ValueText -ceq 'origin' })
Check ($originLoop.Count -eq 1 -and ($originLoop[0].Expression.ToString() -replace '\s+',' ') -ceq 'new[] { AccessTools.Method(typeof(PlayerController), "ForceBlank"), AccessTools.Method(typeof(TableFlipItem), "InternalForceBlank"), AccessTools.Method(typeof(SilencerItem), "DoEffect"), AccessTools.Method(typeof(EtgMultiplayerPlugin), "ExecuteBlankEffect") }' -and ($originLoop[0].Statement.ToString() -replace '\s+',' ') -ceq ($moduleSites[0]+';')) 'exact four module blank relay origins'
$historicSites = @($currentSites | Where-Object { $_ -cne $extra[0] -and $_ -cne $minor[0] -and $moduleSites -cnotcontains $_ })
# The specified merged baseline already contains two BabyDragun feed registrations.
# Pin the entire baseline sequence first, not a wildcard exception for its extra hooks.
$basePath = Resolve-EtgmSrc 'EtgMultiplayerEnvironment.cs' 'dff5688b0'
$baseText = @(git --no-optional-locks --no-lazy-fetch -C $repo show ('dff5688b0:'+$basePath))
Check ($LASTEXITCODE -eq 0) 'merged baseline installer'
$baseMembers = @(Members (Parse ($baseText -join [char]10) $basePath))
$baseSites = @(PatchSites (Method $baseMembers 'InstallEnvironmentHooks' 1))
$withoutModule = @($currentSites | Where-Object { $moduleSites -cnotcontains $_ })
Check (($withoutModule -join [char]10) -ceq ($baseSites -join [char]10)) 'entire merged baseline hook ABI and order'
$feedSites = @('harmony.Patch(feed, prefix: new HarmonyMethod(hooks, "BabyDragunFeedPrefix"))',
    'harmony.Patch(AccessTools.EnumeratorMoveNext(feed), transpiler: new HarmonyMethod(hooks, "BabyDragunRewardTranspiler"))')
foreach ($site in $feedSites) { Check (@($baseSites -ceq $site).Count -eq 1) 'baseline feed hook identity' }
$historicSites = @($historicSites | Where-Object { $feedSites -cnotcontains $_ })
Check (($pinnedSites -join [char]10) -ceq ($historicSites -join [char]10)) 'Harmony targets, hook ABI and order'
$null = Method $rootMembers 'TickEnvironment' 1
$null = Method $rootMembers 'TickEnvironmentConvergence' 0
$null = Method $rootMembers 'ClearEnvironmentState' 0
$settle = Method $rootMembers 'SettleChestKey' 2

$constants = @()
foreach ($name in 'EnvironmentRequestTotalTimeout','EnvironmentRequestWait','EnvironmentRequestResend',
    'EnvironmentRequestExpire','EnvironmentBroken','EnvironmentMinor','EnvironmentMajor','EnvironmentObject',
    'EnvironmentColumn','EnvironmentPedestal','EnvironmentChest','EnvironmentOpened','EnvironmentTrap',
    'EnvironmentTriggered','EnvironmentAckApplied','MsgTableFlip','MsgEnvironmentState','MsgEnvironmentAck',
    'TableFlipPacketSize','EnvironmentPacketSize') {
    $constants += (Field $source $name).ToString()
}
$fuse = Resolve-EtgmSrc 'EtgMultiplayerTrapAndFuseRules.cs'
$fuseFields = $trapAdapters
foreach ($name in 'EnvironmentChestMimicTransformed','EnvironmentChestFuseExploded','EnvironmentChestFuseKilled') {
    $constants += (Field $fuseFields $name).ToString()
}
$oldReceipt = (Method $before 'IsReceiptTerminal' 2).ToString().Replace('IsReceiptTerminal(', 'PinnedReceiptTerminal(')
$oldRetry = (Method $before 'ClassifyEnvironmentRequest' 3).ToString().Replace('ClassifyEnvironmentRequest(', 'PinnedRetry(')
$surface = @($settle.ToString(),$oldReceipt,$oldRetry)
# Stamp packing is owned by the compiled EnvironmentRefactorRules, not a Plugin adapter.
foreach ($pair in @(@('ClassifyEnvironmentRequest',3),@('IsReceiptTerminal',2),@('IsReceiptTerminal',1))) {
    $surface += (Method $source $pair[0] $pair[1]).ToString()
}

$prefix = @'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer
{
public sealed class C1EnvironmentFixture
{
    private sealed class EnvironmentState { public byte kind, lastStatus; public bool terminalTrigger; }
    private struct ChestKeyEscrow { public bool ratKey; public void Refund() { refunds++; } }
    private enum TrackedStats { CHESTS_UNLOCKED_WITH_KEY_BULLETS }
    private sealed class GameStatsManager {
        public static readonly GameStatsManager Instance = new GameStatsManager();
        public void RegisterStatChange(TrackedStats stat, float delta) { unlocked += (int)delta; }
    }
    private static int refunds, unlocked;
    private readonly Dictionary<uint, ChestKeyEscrow> chestKeyEscrows = new Dictionary<uint, ChestKeyEscrow>();
    private readonly HashSet<uint> settledChestKeyTxnTombstones = new HashSet<uint>();
    private C1EnvironmentFixture environmentState {get { return this; }} // fixture owns the two production escrow collections
    private static int behavioralChecks;
    private static void Expect(bool ok, string why) {
        if (!ok) throw new Exception(why);
        behavioralChecks++;
    }
'@
$suffix = @'
    private static long Warm(int n) {
        long sum = 0;
        for (int i = 0; i < n; i++) {
            byte kind = (byte)i, status = (byte)(i >> 8);
            if (IsReceiptTerminal(kind,status)) sum += EnvironmentRefactorRules.TerminalStamp(kind,status,(uint)i);
            sum += ClassifyEnvironmentRequest(i % 9,0,2);
        }
        return sum;
    }
    public static string Run() {
        Expect(ClassifyEnvironmentRequest(4.75f,0,5) == 0,"wait just before deadline");
        Expect(ClassifyEnvironmentRequest(4.75f,0,4.75f) == 1,"retry equality");
        Expect(ClassifyEnvironmentRequest(5,0,5) == 2,"expiry wins when both due");
        Expect(ClassifyEnvironmentRequest(5,0,9) == 2,"expiry wins even with pending retry");
        Expect(ClassifyEnvironmentRequest(105,100,104) == 2,"original clock controls expiry");
        for (int i = -20; i <= 80; i++) {
            float t = i * .125f;
            Expect(ClassifyEnvironmentRequest(t,1,2) == PinnedRetry(t,1,2),"pinned timer equivalence");
        }
        for (int kind = 0; kind < 256; kind++)
            for (int status = 0; status < 256; status++)
                Expect(IsReceiptTerminal((byte)kind,(byte)status) == (PinnedReceiptTerminal((byte)kind,(byte)status)
                    || (kind == EnvironmentChest && status == EnvironmentChestFuseKilled)),
                    "only chest extinguish adds a receipt to the pinned policy");
        EnvironmentState trap = new EnvironmentState { kind = EnvironmentTrap, lastStatus = EnvironmentTriggered };
        Expect(!IsReceiptTerminal(trap),"repeatable trap is not terminal on the host");
        trap.terminalTrigger = true;
        Expect(IsReceiptTerminal(trap),"proven terminal trap is terminal on the host");
        Expect(EnvironmentRefactorRules.TerminalStamp(255,255,uint.MaxValue) == 0xFFFFFFFFFFFFL,"full terminal stamp");
        Expect(EnvironmentRefactorRules.TerminalStamp(2,1,1) != EnvironmentRefactorRules.TerminalStamp(1,2,1),"kind/status ordering");
        Expect(EnvironmentRefactorRules.TerminalStamp(1,1,1) != EnvironmentRefactorRules.TerminalStamp(1,2,1),"revision in stamp");
        Expect(EnvironmentRefactorRules.TerminalStamp(0x12,0x34,0x56789ABCu) == 0x56789ABC1234L,"exact revision/kind/status byte order");
        Expect(MsgTableFlip == 0x7C && TableFlipPacketSize == 32,"table packet contract");
        Expect(MsgEnvironmentState == 0x7D && EnvironmentPacketSize == 40,"environment packet contract");
        Expect(MsgEnvironmentAck == 0x85,"ACK opcode");

        C1EnvironmentFixture f = new C1EnvironmentFixture();
        f.chestKeyEscrows.Add(1,new ChestKeyEscrow());
        f.SettleChestKey(1,EnvironmentAckApplied);
        f.SettleChestKey(1,EnvironmentAckApplied);
        Expect(unlocked == 1 && refunds == 0 && f.chestKeyEscrows.Count == 0,"applied settlement exactly once");
        f.chestKeyEscrows.Add(2,new ChestKeyEscrow());
        f.SettleChestKey(2,3);
        f.SettleChestKey(2,3);
        Expect(unlocked == 1 && refunds == 1 && f.chestKeyEscrows.Count == 0,"rejected settlement exactly once");
        f.chestKeyEscrows.Add(3,new ChestKeyEscrow { ratKey = true });
        f.SettleChestKey(3,EnvironmentAckApplied);
        Expect(unlocked == 1 && refunds == 1,"rat key does not credit ordinary chest stats");

        long run = Warm(10000);
        long before = GC.GetAllocatedBytesForCurrentThread();
        run += Warm(100000);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Expect(run != 0 && bytes == 0,"100000 warm rule iterations allocate zero bytes");
        return "C1_RULES PASS checks=" + behavioralChecks + " terminalPairs=65536 warmIterations=100000 allocated=" + bytes + "B";
    }
}
}
'@
$code = @($prefix) + $constants + $surface + @($suffix,$rules,([IO.File]::ReadAllText((Resolve-EtgmSrc 'EnvironmentWire.cs'))),([IO.File]::ReadAllText($fuse).Replace('using System;','')))
Add-Type -TypeDefinition ($code -join [Environment]::NewLine) -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.C1EnvironmentFixture]::Run()
"C1_INTEGRITY PASS checks=$checks members=$($source.Count) files=7 harmonySites=$($currentSites.Count)"

