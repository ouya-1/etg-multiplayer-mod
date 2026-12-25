#requires -Version 7.0
# Offline C# 5 regression. The only instrumentation is on the fixture's transport;
# the request, answer, retry, admission and retirement members are product spans.
param([switch]$EmitFixture)
$ErrorActionPreference = 'Stop'
if (!$EmitFixture) {
    $src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
    $wire = Get-Content -Raw -LiteralPath (Join-Path $src 'Networking/EtgMultiplayerProtocol.cs')
    $mod = Get-Content -Raw -LiteralPath (Join-Path $src 'Runtime/EtgMultiplayerMod.cs')
    if ($wire -cnotmatch 'const byte Revision = 255;' -or $wire -cnotmatch 'const int CompatibilityRevision = (\d+);') {
        throw 'Wire or compatibility changed'
    }
    $compat = $Matches[1]
    if ($mod -cnotmatch "const string PluginVersion = `"0\.$compat\.\d+`";") { throw 'Inconsistent plugin compatibility' }
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($mod)
    $calls = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]
    })
    $previous = ''
    foreach ($phase in 'activeItemResendsLeft.BeginFrame','PumpReceive','TickActiveItemRequests') {
        $name = $phase
        $path = ''
        while ($name -cne 'Update') {
            $matchesCall = @($calls | Where-Object {
                $expression = $_.Expression.ToString()
                $expression -ceq $name -or $expression.EndsWith(".$name", [StringComparison]::Ordinal)
            })
            if ($matchesCall.Count -ne 1) { throw "Expected one call to $name on the Update path" }
            $path = $matchesCall[0].SpanStart.ToString('D8') + '/' + $path
            $method = $matchesCall[0].Ancestors() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]
            } | Select-Object -First 1
            $name = $method.Identifier.ValueText
        }
        if ($path -cle $previous) { throw 'Expected one frame start before receive and the scheduled sweep' }
        $previous = $path
    }
    $authority = Join-Path $PSScriptRoot '../Gameplay/test_active_item_authority.ps1'
    $completed = $false
    & $authority -SyncStress -NoMutation -Label 'quota-window' 6>&1 | ForEach-Object {
        Write-Host $_
        if ($_ -match '^SUMMARY quota-window checks=[1-9]\d* failures=0 ') { $completed = $true }
    }
    if ($LASTEXITCODE -ne 0 -or !$completed) {
        throw 'Missing successful quota-window run'
    }
    Write-Host "wire=255 compat=$compat"
    exit 0
}

@'
    private static readonly HealPlayerItem heal = new HealPlayerItem { PickupObjectId=447, healingAmount=2f };
    private static int checks;
    private static void Require(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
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
        h.triedPeers.Clear();
        h.TestClearTransports();
        Time.frameCount++;
        Time.unscaledTime = 10f;
        h.activeItemResendsLeft.BeginFrame();
        h.TestWouldBlockSlotOnce(1);
        Require(h.TestHostRequest(c.TestSentRequestPacket(0)) == 0 && h.triedPeers.Count == 1
            && h.triedPeers[0] == 7 && h.TestAnswerWouldBlock == 1, "owner refused");
        Require(h.TestHostRequest(c.TestSentRequestPacket(0)) == 0 && h.triedPeers.Count == 1, "receive coalesces even on refusal");
        Require(h.TestHostRequest(c.TestSentRequestPacket(1)) == 1 && h.triedPeers.Count == 2
            && h.triedPeers[1] == 7 && Ord(h.TestAnswerAt(0)) == 2, "next owner served");
        h.TestHostTick();
        Require(h.triedPeers.Count == 8 && h.TestBroadcastAnswers == 7 && h.TestAnswerWouldBlock == 1, "one shared budget");
        var delivered = new HashSet<string>();
        for (int index=0; index<h.TestBroadcastAnswers; index++)
        {
            byte[] packet = h.TestAnswerAt(index);
            Require(delivered.Add(packet[25]+":"+Ord(packet)+":"+h.triedPeers[index+1]), "no duplicate delivery");
        }
        Require(!delivered.Contains("1:1:7") && delivered.Contains("1:1:8") && delivered.Contains("1:2:8"), "other consumers still served");
        Time.unscaledTime += 2f;
        h.activeItemResendsLeft.BeginFrame();
        h.TestHostRequest(c.TestSentRequestPacket(9));
        h.TestHostTick();
        Require(h.triedPeers.Count == 8, "no second refill in same frame");
        Time.frameCount++;
        h.activeItemResendsLeft.BeginFrame();
        for (int n=0; n<10; n++) h.TestHostRequest(c.TestSentRequestPacket(n));
        Require(h.triedPeers.Count == 15 && h.triedPeers[8] == 7 && h.TestAnswerAt(7)[25] == 1
            && Ord(h.TestAnswerAt(7)) == 1, "new frame reserves one sweep turn");
        h.TestHostTick();
        Require(h.triedPeers.Count == 16 && h.triedPeers[15] == 8, "sweep serves another consumer under receive pressure");
        h.TestClearAnswerRecord();
        h.TestHostRequest(c.TestSentRequestPacket(0));
        int initial = h.triedPeers.Count;
        h.TestHostRequest(c.TestSentRequestPacket(0));
        Require(initial == 18 && h.triedPeers.Count == initial, "world reset cannot replenish the budget");
        Console.WriteLine("PASS frame: 2 receive + 6 sweep, 7 receive + 1 sweep, refusal and reset");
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

    public static int Main()
    {
        PickupObjectDatabase.Items[447] = heal;
        GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
        try
        {
            Resends();
            DeferredWindow();
            UnresolvedWindow();
            Console.WriteLine("SUMMARY quota-window checks="+checks+" failures=0 nativeUnityExecution=false");
            return 0;
        }
        catch (Exception failure)
        {
            Console.WriteLine("FAIL quota-window: " + failure.Message);
            return 1;
        }
    }
} }
'@
