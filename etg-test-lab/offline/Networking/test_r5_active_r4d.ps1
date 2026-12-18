#requires -Version 7.0
# Reuse R3's in-memory C# 5 extraction and native boundaries in a fresh namespace.
# Its wire/compatibility checks and baseline assertions must pass first.
$ErrorActionPreference='Stop'
$output = [Console]::Out
try {
    [Console]::SetOut([IO.TextWriter]::Null)
    . (Join-Path $PSScriptRoot '../Gameplay/test_r3_active_remaining_sync.ps1')
} finally { [Console]::SetOut($output) }
if ($protocol -notmatch 'const byte Revision = 255;' -or $protocol -notmatch 'const int CompatibilityRevision = 403;') {
    throw 'Unexpected protocol revision'
}
# Inject a failure at the native line boundary, not in the production handlers.
Boundary '{ lines++; Calls++; A=start; B=end; lastRadius=radius; }' '{ if (radius<0) throw new InvalidOperationException(); lines++; }'
$cases = @'
    private static int checks;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL "+label);
        checks++;
    }
    public static void RunR5()
    {
        var c = new EtgMultiplayerPlugin();
        var h = new EtgMultiplayerPlugin();
        c.TestConfigureClient(2);
        h.TestConfigureHost(2,"11223344-1111-1111-1111-111111111111");
        h.TestCoopPosition(2,0,0);
        Instance=c;
        var room=new RoomHandler();
        var owner=new PlayerController {CurrentRoom=new RoomHandler()};
        GameManager.Instance.PrimaryPlayer=owner;
        h.remotePlayers[2]=new Peer {Room=room,assignedSlot=2};
        ActiveItemAnswer.prepareRoomEffect=PrepareActiveRoomEffect;
        var bottle=new EmptyBottleItem {PickupObjectId=54,LastOwner=owner};
        owner.activeItems.Add(bottle);
        PickupObjectDatabase.Items[54]=bottle;
        var fairy=new AIActor {encounterTrackable=new Journal {PrimaryDisplayName="#GUNFAIRY_ENCNAME"}};
        room.live.Add(fairy);
        owner.CurrentRoom.replicas.Add(new AIActor {encounterTrackable=fairy.encounterTrackable});
        Check(!ClientEmptyBottleDoEffectPrefix(bottle,owner),"capture");
        ActiveItemUsePostfix(bottle,false);
        h.TestHostRequest(c.TestLastRequestBytes);
        byte[] answer=h.TestLastAnswer(0);
        owner.activeItems.Remove(bottle);
        var replacement=new EmptyBottleItem {PickupObjectId=54,LastOwner=owner,
            Contents=EmptyBottleItem.EmptyBottleContents.ENEMY_SOUL};
        owner.activeItems.Add(replacement);
        c.TestReceiveWithoutAdvancing(answer);
        c.TestReceiveWithoutAdvancing(answer);
        h.TestHostRequest(c.TestLastRequestBytes);
        Check(fairy.erased && c.activeItemFairyGrants==1 && c.TestPendingCount==0
            && h.TestConfirmed==1 && bottle.Contents==EmptyBottleItem.EmptyBottleContents.NONE
            && replacement.Contents==EmptyBottleItem.EmptyBottleContents.ENEMY_SOUL,"bank once, no overwrite");
        replacement.Contents=EmptyBottleItem.EmptyBottleContents.NONE;
        c.CompleteFairyCapture(null);
        Check(replacement.Contents==EmptyBottleItem.EmptyBottleContents.FAIRY
            && c.activeItemFairyGrants==0,"reacquired bottle");
        replacement.Contents=EmptyBottleItem.EmptyBottleContents.NONE;
        c.TestReceiveWithoutAdvancing(answer);
        c.CompleteFairyCapture(null);
        Check(replacement.Contents==EmptyBottleItem.EmptyBottleContents.NONE,"no second grant");
        Console.WriteLine("PASS capture: drop, occupied bottle, replacement, replay");

        var line=new DirectionalAttackActiveItem {PickupObjectId=51,LastOwner=owner};
        owner.activeItems.Add(line);
        PickupObjectDatabase.Items[51]=line;
        for(int i=0;i<3;i++)
        {
            Time.unscaledTime+=1f;
            if(i==2) line.barrageRadius=-1f;
            c.SubmitActiveProfile(line,3,i==1?new Vector2(100,0):Vector2.zero,true,0x43,77);
            ActiveItemUsePostfix(line,false);
            h.TestHostRequest(c.TestLastRequestBytes);
            answer=h.TestLastAnswer(0);
            Check(answer.Length==28 && answer[7]==255 && answer[26]==0x43 && answer[27]==77
                && answer[5]==(i==0?1:0) && answer[6]==(i==2?7:i==1?2:0),"line identity");
            c.TestReceiveWithoutAdvancing(answer);
            byte[] receipt=c.TestLastRequestBytes;
            byte[] wrong=(byte[])receipt.Clone();
            wrong[27]^=1;
            h.TestHostRequest(wrong);
            Check(h.TestAckRejected==i+1 && h.TestConfirmed==i+1,"mismatch cannot confirm");
            h.TestHostRequest(receipt);
            Check(h.TestConfirmed==i+2,"original receipt");
            long sent=c.TestSentReceipts;
            byte[] changed=(byte[])answer.Clone();
            changed[27]^=1;
            c.TestReceiveWithoutAdvancing(changed);
            Check(c.TestSentReceipts==sent,"do not repeat receipt for another aim");
        }
        line.barrageRadius=1;
        Console.WriteLine("PASS line: executed, rejected and indeterminate receipts bind both aim bytes");

        var target=new TargetedAttackPlayerItem {PickupObjectId=52,LastOwner=owner,numberOfUses=4};
        target.strikeExplosionData.damage=1;
        owner.activeItems.Add(target);
        PickupObjectDatabase.Items[52]=target;
        uint first=c.TestSubmit(target,1,Vector2.zero);
        byte[] lost=c.TestLastRequestBytes;
        ActiveItemUsePostfix(target,false);
        target.numberOfUses=3;
        for(int n=0;n<64;n++) c.TestSubmit(line,3,Vector2.zero,false);
        Check(!ActiveItemUsePrefix(target,owner) && BitConverter.ToUInt32(c.TestLastRequestBytes,12)==first+64,"burst");
        h.TestHostRequest(c.TestLastRequestBytes);
        answer=h.TestLastAnswer(0);
        Check(h.TestWatermark(2)==first+64 && h.TestHostRequest(lost)==0,"silent outside window");
        c.TestReceiveWithoutAdvancing(answer);
        Check(c.TestHasPending(first),"replay grace");
        long before=c.TestSentReceipts;
        c.TestTickRequests(7,Time.unscaledTime+7);
        Check(!c.TestHasPending(first) && c.TestHasPending(first+1) && ActiveItemUsePrefix(target,owner)
            && target.numberOfUses==3 && c.TestSentReceipts==before,"age 64 releases, age 63 retained, no refund or ACK");
        Console.WriteLine("PASS fast window: age 63/64, bounded release, no speculative settlement");

        // A callback-bearing request must not be allowed to age out in the first place.
        c=new EtgMultiplayerPlugin();
        c.TestConfigureClient(2);
        Instance=c;
        Check(!ClientEmptyBottleDoEffectPrefix(replacement,owner),"replacement capture");
        ActiveItemUsePostfix(replacement,false);
        for(int n=0;n<64;n++) c.TestSubmit(line,3,Vector2.zero,false);
        Check(c.TestSentRequests==64 && c.TestPendingAttempts(64)==0,"first send protects grant");
        c.activeItemFairyGrants=1;
        replacement.Contents=EmptyBottleItem.EmptyBottleContents.ENEMY_SOUL;
        for(int i=0;i<100;i++) { c.CompleteFairyCapture(null); c.TestTickRequests(0,Time.unscaledTime); }
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) { c.CompleteFairyCapture(null); c.TestTickRequests(0,Time.unscaledTime); }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(bytes==0,"grant and waiter polling allocated "+bytes);
        c.TestClearAnswerRecord();
        Check(c.activeItemFairyGrants==0,"no grant crosses a world reset");
        Console.WriteLine("SUMMARY checks="+checks+" failures=0 allocatedBytes="+bytes+" wire=255 compat=403 nativeUnityExecution=false");
    }
}}}
'@
$code = 'namespace R5 { using System.Reflection;using System.Runtime.InteropServices;' + [Environment]::NewLine +
    $stub + [Environment]::NewLine + $native + [Environment]::NewLine +
    ($spans -join [Environment]::NewLine) + [Environment]::NewLine + $cases
Add-Type -TypeDefinition $code -CompilerOptions @('/langversion:5','/define:ACTIVE_ITEM_AUTHORITY_BOUNDARY;ACTIVE_ITEM_RETIREMENT_WINDOW','/nowarn:0649,0169,0414')
[R5.EtgMultiplayer.EtgMultiplayerPlugin]::RunR5()
