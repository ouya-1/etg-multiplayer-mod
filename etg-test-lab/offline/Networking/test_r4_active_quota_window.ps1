#requires -Version 7.0
# Offline C# 5 regression. The only instrumentation is on the fixture's transport;
# the request, answer, retry, admission and retirement members are product spans.
$ErrorActionPreference = 'Stop'
$src = Join-Path (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))) 'src'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$cs5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$wire = Get-Content -Raw -LiteralPath (Join-Path $src 'Networking/EtgMultiplayerProtocol.cs')
if ($wire -notmatch 'const byte Revision = 255;' -or $wire -notmatch 'const int CompatibilityRevision = 403;') {
    throw 'Wire or compatibility changed'
}

# Read only the existing authority manifest, not the script's build or janitor.
$tokens = $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot '../Gameplay/test_active_item_authority.ps1'), [ref]$tokens, [ref]$errors)
$manifest = @($ast.FindAll({param($n)
    $n -is [Management.Automation.Language.HashtableAst] -and
        $n.KeyValuePairs.Item1.Value -contains 'EtgMultiplayerActiveEffects.cs'
}, $true))
if ($errors -or $manifest.Count -ne 1) { throw 'Missing authority manifest' }
$spans = foreach ($pair in $manifest[0].KeyValuePairs) {
    $name = $pair.Item1.Value
    if ($name -notmatch '^EtgMultiplayer\w+\.cs$') { throw "Unexpected source $name" }
    $raw = Get-Content -Raw -LiteralPath (Join-Path $src $name)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($raw, $cs5)
    $plugin = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
    })
    if ($name -eq 'EtgMultiplayerMod.cs') {
        $update = ($plugin.Members | Where-Object { $_.Identifier.ValueText -eq 'Update' }).ToString()
        $begin = 'activeItemResendsLeft.BeginFrame();'
        if ($update.IndexOf($begin) -lt 0 -or $update.IndexOf($begin) -ne $update.LastIndexOf($begin) -or
            $update.IndexOf($begin) -gt $update.IndexOf('PumpReceive();') -or
            $update.IndexOf('PumpReceive();') -gt $update.IndexOf('TickActiveItemRequests(dt);')) {
            throw 'Expected one frame start before receive and the scheduled sweep'
        }
    }
    $seen = @{}
    foreach ($key in $pair.Item2.FindAll({param($n)
        $n -is [Management.Automation.Language.StringConstantExpressionAst]
    }, $true).Value) {
        if ($key -in '?ActiveItemWireId', '?ReadActiveItem') { continue }
        $id = $key.TrimStart('?')
        $nodes = @($plugin.Members | Where-Object {
            $_.Identifier.ValueText -ceq $id -or ($_.Declaration -and $_.Declaration.Variables.Identifier.ValueText -ccontains $id)
        })
        if (!$nodes.Count -and !$key.StartsWith('?')) { throw "Missing $name $key" }
        foreach ($node in $nodes) {
            if (!$seen[$node.SpanStart]) { $seen[$node.SpanStart] = $true; $node.ToString() }
        }
    }
}
$stub = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../Gameplay/ActiveItemAuthorityTests.cs')
$stub = $stub.Substring(0, $stub.IndexOf('public static class ActiveItemAuthorityTest'))
$stub = $stub.Replace('/*REVISION*/137', '255').Replace('public enum EscapeSealedRoomStyle',
    'public bool IsGhost; public enum EscapeSealedRoomStyle')
$stub = $stub.Replace('SendActiveItemUsed(slot, itemId, ordinal, profile,',
    'SendActiveItemUsed(new Peer { assignedSlot = slot }, itemId, ordinal, profile,')
$stub = $stub -replace '#if INSTALLED_PICKUP_FIXTURE\s+TeleporterPrototypeItem item,\s+#endif','TeleporterPrototypeItem item,'
$stub = $stub.Replace('if (peers.TryGetValue(target, out peer) && peer != null',
    'tried.Add(packet[25]+":"+BitConverter.ToUInt32(packet,12)+":"+target.id); if (peers.TryGetValue(target, out peer) && peer != null')

$cases = @'
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    // Identity catalog, as in the other in-memory fixtures.
    private int ActiveItemWireId(int id) { return id; }
    private PlayerItem ReadActiveItem(int id) { return PickupObjectDatabase.GetById(id) as PlayerItem; }
    private readonly List<string> tried = new List<string>();
    private static readonly HealPlayerItem heal = new HealPlayerItem { PickupObjectId=447, healingAmount=2f };
    private static int checks;
    private static void Require(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL " + label);
        checks++;
    }
    private static EtgMultiplayerPlugin Host()
    {
        EtgMultiplayerPlugin h = new EtgMultiplayerPlugin();
        h.TestConfigureHost(1, "41400001-1111-1111-1111-111111111111");
        h.TestCoopPosition(1, 0, 0);
        return h;
    }
    private static EtgMultiplayerPlugin Client()
    {
        EtgMultiplayerPlugin c = new EtgMultiplayerPlugin();
        c.TestConfigureClient(1);
        return c;
    }
    private static uint Ord(byte[] packet) { return BitConverter.ToUInt32(packet, 12); }
    private uint Submit() { return TestSubmit(heal, ActiveProfileHeal, Vector2.zero, false); }

    private static void Resends()
    {
        EtgMultiplayerPlugin h = Host(), c = Client();
        h.TestAddConsumerPeer(8, 2, "41400002-2222-2222-2222-222222222222");
        for (int n=0; n<10; n++)
        {
            Time.unscaledTime = n * .5f;
            c.Submit();
            Require(h.TestHostRequest(c.TestSentRequestPacket(n)) == 2, "initial fanout");
        }
        h.tried.Clear();
        Time.frameCount++;
        Time.unscaledTime = 10f;
        h.activeItemResendsLeft.BeginFrame();
        h.TestWouldBlockSlotOnce(1);
        h.TestHostRequest(c.TestSentRequestPacket(0));
        h.TestHostRequest(c.TestSentRequestPacket(0));
        h.TestHostRequest(c.TestSentRequestPacket(1));
        Require(h.tried.Count == 2 && h.TestAnswerWouldBlock == 1, "receive coalesces even on refusal");
        h.TestHostTick();
        Require(h.tried.Count == 8 && new HashSet<string>(h.tried).Count == 8, "one shared budget");
        Require(h.tried.Contains("1:1:8") && h.tried.Contains("1:2:8"), "other consumers still served");
        Time.unscaledTime += 2f;
        h.activeItemResendsLeft.BeginFrame();
        h.TestHostRequest(c.TestSentRequestPacket(9));
        h.TestHostTick();
        Require(h.tried.Count == 8, "no second refill in same frame");
        Time.frameCount++;
        h.activeItemResendsLeft.BeginFrame();
        for (int n=0; n<10; n++) h.TestHostRequest(c.TestSentRequestPacket(n));
        h.TestHostTick();
        Require(h.tried.Count == 16 && h.tried[8] == "1:1:7", "new frame, receive spends all eight");
        h.TestClearAnswerRecord();
        h.TestHostRequest(c.TestSentRequestPacket(0));
        int initial = h.tried.Count;
        h.TestHostRequest(c.TestSentRequestPacket(0));
        Require(initial == 18 && h.tried.Count == initial, "world reset cannot replenish the budget");
        Console.WriteLine("PASS frame: 2 receive + 6 sweep, 8 receive + 0 sweep, refusal and reset");
    }

    private static void DeferredWindow()
    {
        EtgMultiplayerPlugin h = Host(), c = Client();
        for (int n=1; n<=33; n++)
        {
            Time.unscaledTime = n * .5f;
            c.Submit();
            Require(h.TestHostRequest(c.TestSentRequestPacket(n-1)) == 1, "owner delivery");
            c.TestReceiveWithoutAdvancing(h.TestLastAnswer(0));
        }
        Require(h.TestDeferred == 1 && c.TestDeferredAnswers == 1 && c.TestHasPending(33)
            && c.TestSentReceipts == 32 && h.TestWatermark(1) == 32, "real capacity deferral");
        for (int n=0; n<32; n++) h.TestHostRequest(c.TestSentReceiptPacket(n));
        for (int n=34; n<=96; n++)
        {
            Time.unscaledTime = n * .5f;
            c.Submit();
            Require(h.TestHostRequest(c.TestSentRequestPacket(n-1)) == 1, "in-window first send");
            c.TestReceiveWithoutAdvancing(h.TestLastAnswer(0));
            h.TestHostRequest(c.TestSentReceiptPacket(n-2));
        }
        for (int n=97; n<=106; n++) c.Submit();
        Require(h.TestWatermark(1) == 96 && c.TestSentRequests == 96 && c.TestPendingCount == 11
            && c.TestPendingAttempts(1) == 0, "age 63 permitted, age 64 blocked without spending attempts");
        c.TestTickRequests(.5f, 48.5f);
        byte[] retry = c.TestSentRequestPacket(96);
        Require(c.TestSentRequests == 97 && Ord(retry) == 33
            && Convert.ToBase64String(retry) == Convert.ToBase64String(c.TestSentRequestPacket(32)), "original retry");
        Require(h.TestHostRequest(retry) == 1 && h.TestLastAnswer(0)[5] == ActiveItemResultExecuted
            && h.TestWatermark(1) == 96 && h.TestUnprovenReplay == 0, "host admits age 63 hole");
        c.TestReceiveWithoutAdvancing(h.TestLastAnswer(0));
        h.TestHostRequest(c.TestSentReceiptPacket(95));
        Require(!c.TestHasPending(33) && h.TestConfirmed == 96, "deferred request settles");
        c.TestTickRequests(0, 48.5f);
        Require(c.TestSentRequests == 105, "release at most eight");
        c.TestTickRequests(0, 48.5f);
        Require(c.TestSentRequests == 107, "release remaining two");
        for (int i=97; i<=106; i++) Require(Ord(c.TestSentRequestPacket(i)) == i, "ordered release");
        Console.WriteLine("PASS deferred: 33 survives through 96, retries at age 63, 97..106 release 8+2");
    }

    private static void UnresolvedWindow()
    {
        EtgMultiplayerPlugin c = Client();
        Time.unscaledTime = 0;
        c.Submit();
        c.TestTickRequests(6.1f, 6.1f);
        Require(c.TestUnresolved == 1, "unanswered request exhausted fast budget");
        c.TestSetOrdinalReservation(true, 1);
        for (int i=2; i<=65; i++) c.Submit();
        c.TestSetOrdinalReservation(true, 128);
        for (int i=0; i<10; i++)
        {
            int before = c.TestSentRequests;
            c.TestTickRequests(i == 0 ? 1.1f : 0, 7.2f);
            Require(c.TestSentRequests-before <= 8, "retry and release quota");
        }
        Require(c.TestSentRequests == 65 && Ord(c.TestSentRequestPacket(1)) == 1
            && Ord(c.TestSentRequestPacket(64)) == 64 && c.TestPendingAttempts(64) == 0, "durable release still bounded");
        c.TestReceiveWithoutAdvancing(c.TestBuildAnswer(1,447,1,ActiveProfileHeal,Vector2.zero,
            ActiveItemResultRejected, ActiveItemReasonBusy));
        c.Submit();
        Require(c.TestSentRequests == 65, "new first send cannot leapfrog an older waiter");
        c.TestTickRequests(0,7.2f);
        Require(c.TestSentRequests == 66 && Ord(c.TestSentRequestPacket(65)) == 65
            && c.TestPendingAttempts(64) == 0, "resume #65 after #1 settles while #66 waits behind #2");
        c.TestReceiveWithoutAdvancing(c.TestBuildAnswer(1,447,2,ActiveProfileHeal,Vector2.zero,
            ActiveItemResultRejected, ActiveItemReasonBusy));
        c.TestTickRequests(0,7.2f);
        Require(c.TestSentRequests == 67 && Ord(c.TestSentRequestPacket(66)) == 66, "resume #66 after #2 settles");

        c = Client();
        c.Submit();
        c.Submit();
        c.TestReceiveWithoutAdvancing(c.TestBuildAnswer(1,447,2,ActiveProfileHeal,Vector2.zero,
            ActiveItemResultRejected, ActiveItemReasonBusy));
        for (int i=3; i<=65; i++) c.Submit();
        Require(c.TestSentRequests == 64 && c.TestHasPending(1), "a later answer exposes a missing earlier response");
        Console.WriteLine("PASS unresolved: durable release, fast-budget exhaustion, missing response and FIFO");
    }

    public static void RunR4()
    {
        PickupObjectDatabase.Items[447] = heal;
        GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
        Resends();
        DeferredWindow();
        UnresolvedWindow();
        Console.WriteLine("SUMMARY checks="+checks+" failures=0 wire=255 compat=403 nativeUnityExecution=false");
    }
'@
$code = 'using System.Runtime.InteropServices;' + [Environment]::NewLine + $stub +
    [Environment]::NewLine + $cases + [Environment]::NewLine + ($spans -join [Environment]::NewLine) +
    [Environment]::NewLine + '}}'
Add-Type -TypeDefinition $code -CompilerOptions @('/langversion:5','/define:ACTIVE_ITEM_AUTHORITY_BOUNDARY;ACTIVE_ITEM_RETIREMENT_WINDOW','/nowarn:0649,0169,0414')
[EtgMultiplayer.EtgMultiplayerPlugin]::RunR4()
