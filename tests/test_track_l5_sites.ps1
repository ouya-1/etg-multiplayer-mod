#requires -Version 7.3
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $root 'tools/test_input_index.ps1')
$src = Join-Path $root 'src'
$pluginName = 'EtgMultiplayer.EtgMultiplayerPlugin'
$coreName = 'EtgMultiplayer.EtgMultiplayerStatsEquipmentPageCore'
$storage = 'statsEquipmentPages','settlementEquipmentPages','equipmentSettlement'

# Whitelist every use of each field by symbol and method, not just simple assignments.
# Reject even a read/alias of old storage outside the actual core declaration.
function Get-PageSites($index) {
    $core = Get-TestMember -Index $index -Id "T:$coreName"
    foreach ($tree in $index.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'statsEquipmentPage|settlementEquipmentPages|equipmentSettlement|\\[uU]') { continue }
        $model = $index.Compilation.GetSemanticModel($tree)
        foreach ($token in $tree.GetRoot().DescendantTokens()) {
            if ($token.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            $name = $token.ValueText
            if ($name -cin $storage) {
                if ($tree.FilePath -cne $core.Path -or !$core.Node.Span.Contains($token.Span)) {
                    "external:$name"
                    continue
                }
                $type = $coreName
            } elseif ($name -ceq 'statsEquipmentPage') { $type = $pluginName }
            else { continue }

            $node = $token.Parent
            if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax]) {
                $symbol = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetDeclaredSymbol($model, $node)
                $scope = 'init'
                $use = $node
            } else {
                $symbol = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model, $node).Symbol
                $method = $node.Ancestors() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] } | Select-Object -First 1
                $scope = $method.Identifier.ValueText
                $use = $node.Parent
                if ($use.Kind().ToString() -in 'SimpleMemberAccessExpression','ElementAccessExpression') { $use = $use.Parent }
            }
            if (!$symbol -or $symbol.GetDocumentationCommentId() -cne "F:$type.$name") { throw "Unbound or shadowed field: $name" }
            "$scope $($use.DescendantTokens().ValueText -join '')"
        }
    }
}

$index = New-TestInputIndex -SourceDirectory $src
$currentPaths = @($index.Sources.Keys)
function Resolve-CurrentSource([string]$leaf) {
    $found = @($currentPaths.Where({ [StringComparer]::OrdinalIgnoreCase.Equals([IO.Path]::GetFileName($_), $leaf) }))
    if ($found.Count -ne 1) { throw "Expected one src file named $leaf; found $($found.Count): $found" }
    $found[0]
}
$core = Get-TestMember -Index $index -Id "T:$coreName"
$owner = Get-TestMember -Index $index -Id "F:$pluginName.statsEquipmentPage"
if ($core.Path -cne (Resolve-CurrentSource 'EtgMultiplayerStatsEquipmentPageCore.cs') -or
    ($core.Node.Modifiers.Text -join ' ') -cne 'internal sealed' -or $core.Node.Members.Count -ne 6) { throw 'Expected standalone page core' }
foreach ($name in $storage) {
    $field = Get-TestMember -Index $index -Id "F:$coreName.$name"
    $mods = if ($name -ceq 'equipmentSettlement') { 'private' } else { 'private readonly' }
    if (($field.Node.Modifiers.Text -join ' ') -cne $mods) { throw "Exposed or static storage: $name" }
}
$plugin = $index.Compilation.GetTypeByMetadataName($pluginName)
$members = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($plugin,@())
$fields = @($members | Where-Object { $_.Kind.ToString() -eq 'Field' -and !$_.IsImplicitlyDeclared })
$owners = @($fields | Where-Object { $_.Type.ToString() -ceq $coreName })
if ($owners.Count -ne 1 -or $owners[0].Name -cne 'statsEquipmentPage' -or ($owner.Node.Modifiers.Text -join ' ') -cne 'private readonly' -or
    $owner.Path -cne (Resolve-CurrentSource 'EtgMultiplayerStatsEquipment.cs')) { throw 'Expected one private readonly page owner' }
$local = @($fields | Where-Object { !$_.IsStatic -and $_.Locations[0].SourceTree.FilePath -ceq $owner.Path })
if (($local.Name -join ',') -cne 'statsEquipmentPage,statsSendEquipment,nextStatsSendEquipment,statsEquipment,settlementEquipment') {
    throw "Unexpected equipment fields or order: $($local.Name)"
}

$expected = @(
    'init statsEquipmentPage=newEtgMultiplayerStatsEquipmentPageCore()'
    'init statsEquipmentPages=newDictionary<Guid,int>()'
    'init settlementEquipmentPages=newDictionary<int,int>()'
    'init equipmentSettlement'
    'BeginPage statsEquipmentPages.TryGetValue(participantId,outpage)'
    'BeginPage equipmentSettlement!=settlement'
    'BeginPage equipmentSettlement=settlement'
    'BeginPage settlementEquipmentPages.Clear()'
    'BeginPage settlementEquipmentPages.TryGetValue(slot,outpage)'
    'CommitPage statsEquipmentPages[participantId]=page'
    'CommitPage settlementEquipmentPages[slot]=page'
    'ResetPages statsEquipmentPages.Clear()'
    'ResetPages settlementEquipmentPages.Clear()'
    'SendStatsEquipment statsEquipmentPage.BeginPage(stats.participantId,stats.slot,settlement)'
    'SendStatsEquipment statsEquipmentPage.CommitPage(stats.participantId,stats.slot,settlement,page)'
    'ResetCombatSession statsEquipmentPage.ResetPages()'
)
$sites = @(Get-PageSites $index)
$diff = Compare-Object $expected $sites -CaseSensitive
if ($diff) { throw "Unexpected cursor sites: $($diff.InputObject)" }
if (($sites -clike 'BeginPage *') -join ',' -cne (($expected -clike 'BeginPage *') -join ',')) {
    throw 'Settlement key switch must precede clearing and looking up the slot'
}

$probe = New-TestInputIndex -VirtualSource @(@{ Path='Core.cs'; Text=[IO.File]::ReadAllText($core.Path) }, @{ Path='Bad.cs'; Text=@'
using C = EtgMultiplayer.EtgMultiplayerStatsEquipmentPageCore;
class Bad {
    int equipmentSettlement;
    void Touch(ref int x, out int y) { y = x; }
    void Check(C c) {
        var alias = c.statsEquipmentPages;
        alias.Clear();
        c.\u0065quipmentSettlement = default(System.Guid);
        (c.settlementEquipmentPages[1]) += 2;
        ++c.statsEquipmentPages[System.Guid.Empty]; c.settlementEquipmentPages[0]--;
        Touch(ref c.settlementEquipmentPages[0], out c.statsEquipmentPages[System.Guid.Empty]);
        string ignored = "statsEquipmentPages"; // settlementEquipmentPages
    }
}
'@ })
$controls = @(Get-PageSites $probe | Where-Object { $_.StartsWith('external:') })
$expectedControls = 'equipmentSettlement','statsEquipmentPages','equipmentSettlement','settlementEquipmentPages',
    'statsEquipmentPages','settlementEquipmentPages','settlementEquipmentPages','statsEquipmentPages'
if (($controls -join ',') -cne (($expectedControls | ForEach-Object { "external:$_" }) -join ',')) {
    throw "Cursor scanner controls failed: $controls"
}

# Project the actual sender, codec and contiguous reset statements, without loading Unity.
function PluginMethod($name) { Get-TestMember -Index $index -TypeName $pluginName -Kind Method -Name $name }
$sender = PluginMethod SendStatsEquipment
$statements = $sender.Node.Body.Statements
if ($statements[0].ToString() -cnotmatch 'statsEquipmentPage\.BeginPage' -or
    $statements[1].ToString() -cnotmatch 'StatsWireEquipment' -or $statements[-2].Kind().ToString() -ne 'ForStatement' -or
    $statements[-1].ToString() -cnotmatch 'statsEquipmentPage\.CommitPage') { throw 'Cursor must bracket encoding and normal loop completion' }
$reset = (PluginMethod ResetCombatSession).Node.Body.Statements
$steps = @($reset | ForEach-Object { $_.DescendantTokens().ValueText -join '' })
$at = [Array]::IndexOf($steps,'statsEquipment.Clear();')
if ($at -lt 1 -or ($steps[($at-1)..($at+3)] -join '') -cne
    'participantHistory.Clear();statsEquipment.Clear();settlementEquipment.Clear();statsEquipmentPage.ResetPages();statsSlotOwners.Clear();') {
    throw 'Wrong session reset order'
}
$fieldsToProject = 'Magic','ProtocolRevision','MsgRunStats','MaxPeers','StatsMaxHistoryRecords','StatsRecordSize',
    'StatsShareSize','StatsMaxShares','StatsSharesSize','StatsMaxCardItems','StatsCardItemsSize','StatsCardItemsTextBytes',
    'StatsCardResourceBytes','StatsCardSize','StatsEquipmentFlag','StatsEquipmentOffset','StatsEquipmentCapacity',
    'StatsEquipmentPagesPerSend','statsEquipmentPage','statsSendEquipment','nextStatsSendEquipment','statsEquipment',
    'settlementEquipment','settlementStats','settlementId','settlementRevision','settlementDisplay'
$declarations = foreach ($name in $fieldsToProject) { (Get-TestMember -Index $index -Id "F:$pluginName.$name").Source }
$code = @"
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace EtgMultiplayer {
    $($core.Source)
    $((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.VitalsEquipmentWire').Source)
    static class WireProtocol { $((Get-TestMember -Index $index -Id 'F:EtgMultiplayer.WireProtocol.Revision').Source) }
    // The pickup catalog is the only encoding boundary substituted here.
    sealed class CompatPickupWireMap {}
    static class CompatEquipmentRefs {
        internal static string MapText(CompatPickupWireMap map, string text, bool toWire) { return text == "unmapped" ? null : text; }
    }
    public sealed class EtgMultiplayerPlugin {
        sealed class PlayerRunStats { public Guid participantId; public int slot; public string cardItemsText; }
        readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        $($declarations -join [Environment]::NewLine)
        $((Get-TestMember -Index $index -Id "T:$pluginName.SettlementDisplayStateCore").Source)
        $((Get-TestMember -Index $index -Id "P:$pluginName.finalSettlementPacket").Source)
        $((Get-TestMember -Index $index -Id "T:$pluginName.StatsEquipmentNative").Source)
        $((PluginMethod StatsEquipmentWrite32).Source)
        $((PluginMethod StatsWireEquipment).Source)
        $($sender.Source)
        $((PluginMethod SendSettlementWithEquipment).Source)
        void Reset() { $($reset[$at..($at+2)] -join [Environment]::NewLine) }
#pragma warning disable 0649
        $((Get-TestMember -Index $index -Id "T:$pluginName.StatsEquipmentTransfer").Source)
#pragma warning restore 0649

        static int checks;
        static void Check(bool ok, string why) { if (!ok) throw new Exception(why); ++checks; }
        static Guid Id(byte[] packet, int offset) {
            byte[] bytes = new byte[16];
            Array.Copy(packet, offset, bytes, 0, 16);
            return new Guid(bytes);
        }
        static void Packet(byte[] packet, PlayerRunStats row, Guid settlement, uint revision, int page) {
            Check(packet.Length == 280 && BitConverter.ToUInt32(packet, 0) == 0x4D475445 && packet[4] == 0x22 &&
                packet[5] == 128 && packet[6] == 1 && packet[7] == 255, "equipment header");
            Check(Id(packet, 12) == row.participantId && Id(packet, 28) == settlement &&
                BitConverter.ToInt32(packet, 44) == row.slot, "identity/slot/settlement");
            VitalsEquipmentWire.Page decoded = VitalsEquipmentWire.Read(packet, 48, 232);
            Check(decoded != null && decoded.revision == revision && decoded.index == page &&
                decoded.length == row.cardItemsText.Length && decoded.text == row.cardItemsText.Substring(page * 220,
                    Math.Min(220, row.cardItemsText.Length - page * 220)), "wrong page " + page);
        }
        void Expect(PlayerRunStats row, Guid settlement, params int[] pages) {
            List<byte[]> sent = new List<byte[]>();
            SendStatsEquipment(row, settlement, 73, sent.Add);
            Check(sent.Count == pages.Length, "page count " + sent.Count + " expected " + pages.Length);
            for (int i = 0; i < pages.Length; ++i) Packet(sent[i], row, settlement, 73, pages[i]);
        }
        public static int Run() {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin(), other = new EtgMultiplayerPlugin();
            Guid live = Guid.Empty, first = Guid.NewGuid(), next = Guid.NewGuid();
            string five = new string('1', 440).Replace("1", "1,") + "2";
            PlayerRunStats a = new PlayerRunStats { participantId = Guid.NewGuid(), slot = 1, cardItemsText = five };
            PlayerRunStats b = new PlayerRunStats { participantId = Guid.NewGuid(), slot = 1, cardItemsText = five };
            p.Expect(a, live, 0, 1);
            p.Expect(b, live, 0, 1);
            a.slot = 2;
            p.Expect(a, live, 2, 3);
            p.Expect(a, first, 0, 1);
            b.slot = 2;
            p.Expect(b, first, 2, 3);
            b.slot = 1;
            p.Expect(b, first, 0, 1);
            other.Expect(a, live, 0, 1);
            other.Expect(a, first, 0, 1);

            a.cardItemsText = null;
            p.Expect(a, live);
            p.Expect(a, first);
            a.cardItemsText = five;
            p.Expect(a, first, 4, 0);
            a.cardItemsText = five.Substring(0, 441);
            p.Expect(a, live, 1, 2); // saved 4 wraps to 1 after shrinking to three pages
            a.cardItemsText = "unmapped";
            p.Expect(a, next);
            a.cardItemsText = five;
            // Returning immediately to first must not revive slot 1's cursor, even though next sent nothing.
            p.Expect(b, first, 0, 1);
            p.Expect(b, next, 0, 1);
            p.Expect(a, next, 0, 1);
            p.Expect(b, live, 2, 3);
            p.Expect(a, first, 0, 1);

            int count = 0;
            bool interrupted = false;
            try {
                p.SendStatsEquipment(b, live, 73, delegate(byte[] packet) {
                    Packet(packet, b, live, 73, count == 0 ? 4 : 0);
                    if (++count == 2) throw new InvalidOperationException();
                });
            } catch (InvalidOperationException) { interrupted = true; }
            Check(interrupted && count == 2, "send interruption");
            p.Expect(b, live, 4, 0); // neither attempted page committed
            a.cardItemsText = "";
            p.Expect(a, live, 0); // authoritative empty is not unavailable
            a.cardItemsText = five;

            p.settlementId = next;
            p.settlementRevision = 93;
            p.settlementStats.Add(a.slot, a);
            p.settlementStats.Add(b.slot, b);
            byte[] terminal = { 0x71, 0xA9 };
            p.settlementDisplay.CacheFinalPacket(terminal);
            terminal[1] = 0;
            List<byte[]> batch = new List<byte[]>();
            p.SendSettlementWithEquipment(batch.Add);
            Check(batch.Count == 5 && batch[4].Length == 2 && batch[4][0] == 0x71 && batch[4][1] == 0xA9, "settlement terminal order");
            batch[4][0] = 0;
            Check(p.finalSettlementPacket[0] == 0x71, "outbound terminal cannot mutate the frozen retry");
            int index = 0;
            foreach (PlayerRunStats row in p.settlementStats.Values) {
                Packet(batch[index++], row, next, 93, 0);
                Packet(batch[index++], row, next, 93, 1);
            }

            p.statsEquipment.Add(a.participantId, new StatsEquipmentTransfer());
            p.settlementEquipment.Add(b.slot, new StatsEquipmentTransfer());
            p.Reset(); p.Reset();
            Check(p.statsEquipment.Count == 0 && p.settlementEquipment.Count == 0, "receive tables");
            // Commit does not select a partition: losing the key on reset would erase this cursor.
            p.statsEquipmentPage.CommitPage(a.participantId, a.slot, next, 3);
            p.Expect(a, next, 3, 4);
            p.Expect(b, next, 0, 1);
            p.Expect(b, live, 0, 1);
            other.Expect(a, first, 2, 3);
            return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS L5 sources=$($index.Sources.Count) fields=7->5 initializers=2 writes=6 externalWrites=0 controls=$($controls.Count) runtimeChecks=$checks C#5 0x22=280B offset=48"
