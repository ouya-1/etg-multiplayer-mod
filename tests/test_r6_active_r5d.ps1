#requires -Version 7.0
# Offline only. Reuse R3's C# 5 product spans and native stubs in a fresh namespace.
$ErrorActionPreference = 'Stop'
$stdout = [Console]::Out
try {
    [Console]::SetOut([IO.TextWriter]::Null)
    . (Join-Path $PSScriptRoot 'test_r3_active_remaining_sync.ps1')
} finally { [Console]::SetOut($stdout) }
if ($protocol -notmatch 'const byte Revision = 255;' -or $protocol -notmatch 'const int CompatibilityRevision = 402;') {
    throw 'Unexpected protocol revision'
}
$raw = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerActiveEffects.cs')
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($raw, $cs5)
$plugin = $tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
}
foreach ($name in 'activeItemLocalCheeses','SendCheeseWheelLeaseEnd','HasActiveHostCheeseLease') {
    $member = @($plugin.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or ($_.Declaration -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
    })
    if ($member.Count -ne 1) { throw "Expected one $name" }
    $spans += $member[0].ToString()
}
# Trigger a terminal unknown at the native effect boundary, as in R5.
Boundary '{ lines++; Calls++; A=start; B=end; lastRadius=radius; }' '{ throw new InvalidOperationException(); }'
# Like the actual transport key, compare by value without boxing during lookup.
Boundary 'public struct PeerHandle' 'public struct PeerHandle : IEquatable<PeerHandle>'
Boundary 'public PeerHandle(int id)' 'public bool Equals(PeerHandle other){return id==other.id;} public override int GetHashCode(){return id;} public PeerHandle(int id)'
Boundary 'if (peers.TryGetValue(target, out peer) && peer != null' @'
attempts++;
if (target.id==8) otherPeers |= 1u << (int)(BitConverter.ToUInt32(packet,12)-1);
if (peers.TryGetValue(target, out peer) && peer != null
'@
$cases = @'
    private static int checks;
    private static long allocated;
    private int attempts;
    private uint otherPeers;
    private static readonly HealPlayerItem heal = new HealPlayerItem { PickupObjectId=447, HealsBothPlayers=true };
    private static readonly CheeseWheelItem cheese = new CheeseWheelItem { PickupObjectId=62 };
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL "+label);
        checks++;
    }
    private static EtgMultiplayerPlugin Client()
    {
        var c=new EtgMultiplayerPlugin();
        c.TestConfigureClient(1);
        Time.unscaledTime=0;
        return c;
    }
    private static EtgMultiplayerPlugin Host()
    {
        var h=new EtgMultiplayerPlugin();
        h.TestConfigureHost(1,"60000001-1111-1111-1111-111111111111");
        h.TestCoopPosition(1,0,0);
        return h;
    }
    private void SubmitHeal() { TestSubmit(heal,ActiveProfileHeal,Vector2.zero,false); }
    private uint Sent(int n) { return BitConverter.ToUInt32(TestSentRequestPacket(n),12); }

    private static void Queued()
    {
        var c=Client();
        var h=Host();
        c.TestSetOrdinalReservation(true,0);
        for (int n=0;n<70;n++) c.SubmitHeal();
        c.TestTickRequests(.5f,.5f);
        c.TestTickRequests(7,7.5f);
        c.TestSetOrdinalReservation(true,128);
        c.SubmitHeal();
        Check(c.TestSentRequests==0,"FIFO before release");
        for (int i=0;i<9;i++)
        {
            c.TestTickRequests(i==0?1f:0f,8.5f);
            Check(c.TestSentRequests==Math.Min((i+1)*8,64),"first sends up to age 63");
        }
        for (int i=0;i<64;i++) Check(c.Sent(i)==i+1,"FIFO");
        Check(c.TestPendingAttempts(64)==0 && c.TestHasPending(1),"age 64 blocked before retry");
        long start=GC.GetAllocatedBytesForCurrentThread();
        for (int i=0;i<10000;i++) c.TestTickRequests(0,8.5f);
        allocated+=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(h.TestHostRequest(c.TestSentRequestPacket(63))==1 && h.TestWatermark(1)==64,"64 admitted first");
        int firstSends=c.TestSentRequests, ticks=0;
        while (c.TestSentRequests<128 && ticks++<16)
        {
            int before=c.TestSentRequests;
            c.TestTickRequests(ticks==1 ? .16f : 0,8.66f);
            Check(c.TestSentRequests-before<=8,"retry quota");
            if (ticks==9) Console.WriteLine("INFO 71 queued: firstSends="+firstSends+" afterNineRetryTicks="+c.TestSentRequests);
        }
        Check(c.TestSentRequests==128 && c.Sent(127)==1,"oldest retried");
        for (int i=0;i<64;i++) Check(c.Sent(64+i)==64-i,"reverse retries");
        Time.unscaledTime=8.8f;
        Check(h.TestHostRequest(c.TestSentRequestPacket(127))==1 && h.TestLastAnswer(0)[5]==1
            && h.TestUnprovenReplay==0,"hole at age 63 admitted");
        c.TestReceiveWithoutAdvancing(h.TestLastAnswer(0));
        c.TestTickRequests(0,8.8f);
        Check(c.TestSentRequests==129 && c.Sent(128)==65 && c.TestHasPending(2)
            && c.TestPendingAttempts(64)==0,"only 65 opens; 66 still 64 beyond 2");
        h.TestHostRequest(c.TestSentRequestPacket(1));
        c.TestReceiveWithoutAdvancing(h.TestLastAnswer(0));
        c.TestTickRequests(0,8.8f);
        Check(c.TestSentRequests==130 && c.Sent(129)==66,"66 follows terminal answer for 2");
        // R4's exhausted #1 is answered. #2 was released from the queue but still has no answer.
        c=Client();
        c.SubmitHeal();
        c.TestTickRequests(6.1f,6.1f);
        c.TestSetOrdinalReservation(true,1);
        for (int i=2;i<=65;i++) c.SubmitHeal();
        c.TestSetOrdinalReservation(true,128);
        for (int i=0;i<10;i++) c.TestTickRequests(i==0 ? 1.1f : 0,7.2f);
        c.TestReceiveWithoutAdvancing(c.TestBuildAnswer(1,447,1,ActiveProfileHeal,Vector2.zero,
            ActiveItemResultRejected,ActiveItemReasonBusy));
        c.SubmitHeal();
        Check(c.TestSentRequests==65,"fresh submission cannot leapfrog 65");
        c.TestTickRequests(0,7.2f);
        Check(c.TestSentRequests==66 && c.Sent(65)==65 && c.TestHasPending(2) && c.TestPendingAttempts(64)==0,
            "66 cannot age 2 out of the host window");
        Console.WriteLine("PASS queued: after #1 settles, sends="+c.TestSentRequests+" lastOrdinal="+c.Sent(65)+" #2 pending, #66 held");
    }

    private static void Cheese()
    {
        var c=Client();
        var h=Host();
        c.TestSetOrdinalReservation(true,0);
        c.activeItemLocalCheeses[cheese]=c.TestSubmit(cheese,ActiveProfileCheeseWheel,Vector2.zero,false);
        c.TestSetOrdinalReservation(true,128);
        c.SendCheeseWheelLeaseEnd(cheese);
        byte[] end=c.TestSentRequestPacket(0);
        h.TestHostRequest(end);
        c.TestReceiveWithoutAdvancing(h.TestSentRequestPacket(0));
        Check(c.TestPendingCount==1 && !h.HasActiveHostCheeseLease(1) && h.TestWatermark(1)==0,"end overtakes queued start");
        c.TestTickRequests(12,12);
        byte[] first=c.TestSentRequestPacket(1);
        h.TestHostRequest(first);
        byte[] rejected=h.TestLastAnswer(0);
        Check(rejected[5]==0 && rejected[6]==ActiveItemReasonBusy && !h.HasActiveHostCheeseLease(1),"ended start refused");
        c.TestReceiveWithoutAdvancing(rejected);
        h.TestHostRequest(c.TestLastRequestBytes);
        Check(c.TestPendingCount==0 && h.TestConfirmed==1,"terminal rejection settles");
        c.TestSubmit(cheese,ActiveProfileCheeseWheel,Vector2.zero,false);
        h.TestHostRequest(c.TestLastRequestBytes);
        for (int i=0;i<100;i++) h.TestHostRequest(end);
        Check(h.HasActiveHostCheeseLease(1) && h.cheeseWheelLeases.Count==1
            && h.cheeseWheelLeases[1].ordinal==2,"duplicate older ends cannot close newer lease");
        h.TestClearAnswerRecord();
        Check(!h.HasActiveHostCheeseLease(1),"floor drops lease");
        for (int mode=0;mode<3;mode++)
        {
            h=Host();
            h.TestHostRequest(end);
            if (mode==0) h.TestClearAnswerRecord();
            else if (mode==1) h.TestRebindHostSlot("60000002-2222-2222-2222-222222222222");
            else h.sessionEpoch++;
            h.TestHostRequest(first);
            Check(h.HasActiveHostCheeseLease(1),"end watermark reset at floor/rebind/epoch");
        }

        c=Client(); h=Host();
        for (int n=0;n<32;n++)
        {
            Time.unscaledTime+=.5f;
            c.SubmitHeal();
            h.TestHostRequest(c.TestLastRequestBytes);
        }
        c.activeItemLocalCheeses[cheese]=c.TestSubmit(cheese,ActiveProfileCheeseWheel,Vector2.zero,false);
        byte[] delayed=c.TestLastRequestBytes;
        h.TestHostRequest(delayed);
        c.TestReceiveWithoutAdvancing(h.TestLastAnswer(0));
        Check(c.TestDeferredAnswers==1,"real capacity deferral");
        c.SendCheeseWheelLeaseEnd(cheese);
        h.TestHostRequest(c.TestLastRequestBytes);
        c.TestReceiveWithoutAdvancing(h.TestAnswerAt(0));
        h.TestHostRequest(c.TestLastRequestBytes);
        Time.unscaledTime+=12;
        h.TestHostRequest(delayed);
        Check(h.TestLastAnswer(0)[6]==ActiveItemReasonBusy && !h.HasActiveHostCheeseLease(1),"end survives deferral");
        Console.WriteLine("PASS Cheese: queued and deferred starts, older ends, bounded state, floor/rebind/epoch");
    }

    private static void Replays()
    {
        var c=Client();
        var h=Host();
        h.TestAddConsumerPeer(8,2,"60000003-3333-3333-3333-333333333333");
        for (int i=0;i<8;i++)
        {
            Time.unscaledTime+=.5f;
            c.SubmitHeal();
            Check(h.TestHostRequest(c.TestLastRequestBytes)==2,"initial shared result");
        }
        h.otherPeers=0;
        h.TestWouldBlockSlotOnce(1);
        for (int frame=0;frame<12;frame++)
        {
            Time.frameCount++;
            Time.unscaledTime+=2;
            h.activeItemResendsLeft.BeginFrame();
            int before=h.attempts;
            long successes=h.TestReplays+h.TestResends;
            for (int i=0;i<8;i++) h.TestHostRequest(c.TestSentRequestPacket(i));
            Check(h.attempts-before==7,"sweep reserved");
            if (frame==0)
            {
                Check(h.TestReplays==6 && h.TestAnswerWouldBlock==1,"refusal charged, not sent");
                int logs=h.fixtureLog.Count;
                byte[] duplicate=c.TestSentRequestPacket(0), full=c.TestSentRequestPacket(7);
                var peer=new PeerHandle(7);
                for (int i=0;i<100;i++) { h.HandleActiveItemUse(duplicate,peer); h.HandleActiveItemUse(full,peer); }
                long start=GC.GetAllocatedBytesForCurrentThread();
                for (int i=0;i<10000;i++) { h.HandleActiveItemUse(duplicate,peer); h.HandleActiveItemUse(full,peer); }
                allocated+=GC.GetAllocatedBytesForCurrentThread()-start;
                Check(h.attempts-before==7 && h.fixtureLog.Count==logs && h.TestReplays==6,"coalesced and full silent");
            }
            h.TestHostTick();
            Check(h.attempts-before==8 && h.TestReplays+h.TestResends-successes==(frame==0?7:8),
                "shared frame cap and actual sends only");
        }
        Check(h.otherPeers==255u,"every other consumer served under pressure");
        h=Host();
        byte[] request=c.TestSentRequestPacket(0);
        h.TestHostRequest(request);
        Time.unscaledTime+=2;
        h.TestHostRequest(request);
        int prior=h.fixtureLog.Count;
        h.TestHostTick();
        Check(h.TestResends==0 && h.fixtureLog.Count==prior,"fully coalesced sweep silent");
        Time.unscaledTime+=2;
        h.TestWouldBlockSlotOnce(1);
        h.TestHostTick();
        Check(h.TestAnswerWouldBlock==1 && h.TestResends==0,"refused sweep not counted");
        var record=h.activeItemAnswers[h.activeItemAnswerIncarnation[1]][1];
        ActiveItemAnswer.Delivery skipped=h.SendActiveItemAnswerToConsumers(record,1,true,true);
        Check(skipped.complete && skipped.attempts==0 && skipped.sent==0,"explicit coalesced outcome");
        var line=new DirectionalAttackActiveItem { PickupObjectId=51 };
        PickupObjectDatabase.Items[51]=line;
        c.TestSubmit(line,3,new Vector2(1,0),false);
        request=c.TestLastRequestBytes;
        h.TestHostRequest(request);
        Check(h.TestIndeterminate==1 && h.TestHostRequest(request)==1 && h.TestIndeterminate==2,"unknown re-sent");
        prior=h.fixtureLog.Count;
        Check(h.TestHostRequest(request)==0 && h.TestIndeterminate==2 && h.fixtureLog.Count==prior,
            "coalesced unknown not logged or counted");
        Console.WriteLine("PASS retries: 7 owner + 1 sweep, refused, coalesced and over-quota accounting");
    }

    public static void RunR6()
    {
        PickupObjectDatabase.Items[447]=heal;
        PickupObjectDatabase.Items[62]=cheese;
        GameManager.Instance=new GameManager { PrimaryPlayer=new PlayerController() };
        Queued();
        Cheese();
        Replays();
        Check(allocated==0,"waiter and skipped replay polling allocated "+allocated);
        Console.WriteLine("SUMMARY checks="+checks+" failures=0 allocatedBytes="+allocated+" wire=255 compat=402 nativeUnityExecution=false");
    }
}}}
'@
$code = 'namespace R6 { using System.Reflection;using System.Runtime.InteropServices;' + [Environment]::NewLine +
    $stub + [Environment]::NewLine + $native + [Environment]::NewLine +
    ($spans -join [Environment]::NewLine) + [Environment]::NewLine + $cases
Add-Type -TypeDefinition $code -CompilerOptions @('/langversion:5','/define:ACTIVE_ITEM_AUTHORITY_BOUNDARY;ACTIVE_ITEM_RETIREMENT_WINDOW','/nowarn:0649,0169,0414')
[R6.EtgMultiplayer.EtgMultiplayerPlugin]::RunR6()
