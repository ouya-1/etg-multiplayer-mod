#requires -Version 7.0
# Read-only test: compare exact members to a pinned checkout and exercise production rule adapters.
$ErrorActionPreference = 'Stop'
$env:GIT_OPTIONAL_LOCKS = '0'
$repo = Split-Path $PSScriptRoot -Parent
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
Check ($source.Count -eq $before.Count) 'count of complete plugin members unchanged'

$skipBefore = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$skipAfter = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($pair in @(@('ClassifyEnvironmentRequest',3),@('TerminalStamp',3),@('IsReceiptTerminal',2))) {
    $old = Method $before $pair[0] $pair[1]
    $new = Method $source $pair[0] $pair[1]
    $oldHeader = $old.ToString().Substring(0,$old.Body.Span.Start-$old.Span.Start) -replace '\s+',' '
    $newHeader = $new.ToString().Substring(0,$new.Body.Span.Start-$new.Span.Start) -replace '\s+',' '
    Check ($oldHeader -ceq $newHeader) "access, signature and attributes $($pair[0])"
    [void]$skipBefore.Add((TextOf $old))
    [void]$skipAfter.Add((TextOf $new))
}
$contents = [Collections.Generic.Dictionary[string,int]]::new([StringComparer]::Ordinal)
foreach ($member in $before) {
    $text = TextOf $member
    if ($skipBefore.Contains($text)) { continue }
    $n = 0
    [void]$contents.TryGetValue($text,[ref]$n)
    $contents[$text] = $n + 1
}
foreach ($member in $source) {
    $text = TextOf $member
    if ($skipAfter.Contains($text)) { continue }
    $n = 0
    Check ($contents.TryGetValue($text,[ref]$n) -and $n -gt 0) "unexpected member: $($member.Kind()) $($member.Identifier)"
    if ($n -eq 1) { [void]$contents.Remove($text) } else { $contents[$text] = $n - 1 }
}
Check ($contents.Count -eq 0) 'all pinned non-rule members remain byte-equivalent after EOL normalization'
$beforeFields = @($before | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]} | ForEach-Object {TextOf $_})
$afterFields = @($rootMembers | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]} | ForEach-Object {TextOf $_})
Check ($beforeFields.Count -eq $afterFields.Count) 'all original plugin fields remain in root'
for ($i=0; $i -lt $beforeFields.Count; $i++) {
    Check ($beforeFields[$i] -ceq $afterFields[$i]) "field initializer order #$i"
}
$hooks = Method $rootMembers 'InstallEnvironmentHooks' 1
Check ([regex]::Matches($hooks.ToString(), '\bharmony\.Patch\(').Count -eq 70) '70 Harmony registration sites still in original order'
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
foreach ($name in 'EnvironmentChestMimicTransformed','EnvironmentChestFuseExploded') {
    $constants += (Field $fuseFields $name).ToString()
}
$oldReceipt = (Method $before 'IsReceiptTerminal' 2).ToString().Replace('IsReceiptTerminal(', 'PinnedReceiptTerminal(')
$oldRetry = (Method $before 'ClassifyEnvironmentRequest' 3).ToString().Replace('ClassifyEnvironmentRequest(', 'PinnedRetry(')
$surface = @($settle.ToString(),$oldReceipt,$oldRetry)
foreach ($pair in @(@('ClassifyEnvironmentRequest',3),@('TerminalStamp',3),@('IsReceiptTerminal',2),@('IsReceiptTerminal',1))) {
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
            if (IsReceiptTerminal(kind,status)) sum += TerminalStamp(kind,status,(uint)i);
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
                Expect(IsReceiptTerminal((byte)kind,(byte)status) == PinnedReceiptTerminal((byte)kind,(byte)status),
                    "all wire-byte combinations match pinned policy");
        EnvironmentState trap = new EnvironmentState { kind = EnvironmentTrap, lastStatus = EnvironmentTriggered };
        Expect(!IsReceiptTerminal(trap),"repeatable trap is not terminal on the host");
        trap.terminalTrigger = true;
        Expect(IsReceiptTerminal(trap),"proven terminal trap is terminal on the host");
        Expect(TerminalStamp(255,255,uint.MaxValue) == 0xFFFFFFFFFFFFL,"full terminal stamp");
        Expect(TerminalStamp(2,1,1) != TerminalStamp(1,2,1),"kind/status ordering");
        Expect(TerminalStamp(1,1,1) != TerminalStamp(1,1,2),"revision in stamp");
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
$code = @($prefix) + $constants + $surface + @($suffix,$rules,([IO.File]::ReadAllText($fuse).Replace('using System;','')))
Add-Type -TypeDefinition ($code -join [Environment]::NewLine) -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.C1EnvironmentFixture]::Run()
"C1_INTEGRITY PASS checks=$checks members=$($source.Count) rootFields=$($afterFields.Count) files=7 harmonySites=70"

