#requires -Version 7.0
# Offline C# 5. Reuse R3's product spans, protocol pins and game boundaries,
# then add the real shield sweep, Teleporter hooks and binding reset.
$ErrorActionPreference = 'Stop'
$stdout = [Console]::Out
try {
    [Console]::SetOut([IO.TextWriter]::Null)
    . (Join-Path $PSScriptRoot 'test_r3_active_remaining_sync.ps1')
} finally { [Console]::SetOut($stdout) }

$extra = @{
    'EtgMultiplayerActiveEffects.cs' = @('TickActiveItemShieldBlock','ActiveItemShieldBlockRadius',
        'activeItemShieldRemainingForTest','ActiveItemEscapePrefix','ClearLocalActiveItemBinding','activeItemLocalBoundSlot')
    'EtgMultiplayerTeleporterPrototype.cs' = @('TeleporterCooldownPrefix')
}
foreach ($file in $extra.Keys) {
    $raw = Get-Content -Raw -LiteralPath (Join-Path $src $file)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($raw, $cs5)
    $plugin = $tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    }
    foreach ($name in $extra[$file]) {
        $member = @($plugin.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or ($_.Declaration -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($member.Count -ne 1) { throw "Expected one $name" }
        $spans += $member[0].ToString()
    }
}
# Only change native fixture boundaries. A negative radius simulates a native throw.
Boundary '{ lines++; Calls++; A=start; B=end; lastRadius=radius; }' '{ if (radius<0) throw new InvalidOperationException(); lines++; }'
Boundary 'public class PlayerController' 'public enum CustomSynergyType { DOUBLE_TELEPORTERS } public class PlayerController'
Boundary 'public enum EscapeSealedRoomStyle' 'public bool IsInCombat; public bool HasActiveBonusSynergy(CustomSynergyType t){return true;} public enum EscapeSealedRoomStyle'
Boundary 'public void DidDamage(PlayerController player, float damage) { }' @'
public int credits;
public void DidDamage(PlayerController player, float damage) { credits++; CurrentDamageCooldown-=damage; }
'@

$cases = @'
    private bool clientRecoveryRequired;
    private static int checks;
    private static readonly HealPlayerItem heal = new HealPlayerItem { PickupObjectId=447, HealsBothPlayers=true };
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAIL "+name);
        checks++;
    }
    private static EtgMultiplayerPlugin Client()
    {
        var c=new EtgMultiplayerPlugin();
        c.TestConfigureClient(1);
        Instance=c;
        Time.unscaledTime=0;
        GameManager.Instance=new GameManager { PrimaryPlayer=new PlayerController() };
        GameManager.Instance.Dungeon.data.rooms.Add(new RoomHandler());
        return c;
    }
    private static EtgMultiplayerPlugin Host()
    {
        var h=new EtgMultiplayerPlugin();
        h.TestConfigureHost(1,"70000001-1111-1111-1111-111111111111");
        h.TestCoopPosition(1,0,0);
        return h;
    }
    private static void Equip(PlayerItem item)
    {
        item.LastOwner=GameManager.Instance.PrimaryPlayer;
        item.LastOwner.activeItems.Add(item);
        PickupObjectDatabase.Items[item.PickupObjectId]=item;
    }
    private uint SubmitHeal() { return TestSubmit(heal,ActiveProfileHeal,Vector2.zero,false); }
    private uint Sent(int index) { return BitConverter.ToUInt32(TestSentRequestPacket(index),12); }
    private byte[] Refusal(int id, uint n, byte profile)
    {
        return TestBuildAnswer(1,id,n,profile,Vector2.zero,ActiveItemResultRejected,ActiveItemReasonBusy);
    }
    private static byte[] Flip(byte[] answer, int index)
    {
        byte[] altered=(byte[])answer.Clone();
        altered[index]^=1;
        return altered;
    }
    private static void Aim()
    {
        for (int mode=0;mode<3;mode++)
        {
            var c=Client();
            var h=Host();
            var line=new DirectionalAttackActiveItem { PickupObjectId=51, numberOfUses=3 };
            Equip(line);
            if (mode==2) line.barrageRadius=-1;
            for (int i=0;i<64;i++) c.SubmitHeal();
            Vector2 start=mode==1 ? new Vector2(100,0) : Vector2.zero;
            uint n=c.SubmitActiveProfile(line,3,start,true,0x43,77);
            line.numberOfUses=2;
            ActiveItemUsePostfix(line,false);
            Check(n==65 && h.TestHostRequest(c.TestLastRequestBytes)==1,"line host request");
            byte[] answer=h.TestLastAnswer(0);
            Check(answer[26]==0x43 && answer[27]==77 && answer[5]==(mode==0?1:0)
                && answer[6]==(mode==0?0:mode==1?2:7),"real terminal answer");
            c.TestReceiveWithoutAdvancing(Flip(answer,26));
            c.TestReceiveWithoutAdvancing(Flip(answer,27));
            Check(c.TestSentReceipts==0 && c.TestPendingCount==65 && line.numberOfUses==2
                && !c.activeItemPending[0].overtaken && c.activeItemPending[0].retireUnprovenAt==0,
                "wrong first aim cannot settle, ack or age #1");
            c.TestTickRequests(.16f,.16f);
            byte[] retry=c.TestSentRequestPacket(65);
            Check(c.Sent(65)==65 && retry[26]==0x43 && retry[27]==77,"correct aim still retries");
            c.TestReceiveWithoutAdvancing(answer);
            byte[] receipt=c.TestSentReceiptPacket(0);
            Check(!c.TestHasPending(n) && c.activeItemPending[0].retireUnprovenAt>0 && receipt!=null
                && receipt[26]==0xc3 && receipt[27]==77 && line.numberOfUses==(mode==1?3:2),
                "correct result settles only the original aim");
            h.TestHostRequest(receipt);
            c.TestReceiveWithoutAdvancing(Flip(answer,26));
            c.TestReceiveWithoutAdvancing(Flip(answer,27));
            Check(h.TestConfirmed==1 && c.TestSentReceipts==1,"host confirmation, no wrong re-ack");
        }
        Console.WriteLine("PASS aim: executed, rejected, indeterminate; no wrong receipt or retirement");
    }

    // Send a fast burst before delivering its terminal results in reverse. No
    // synthetic deadline or retry state: only the answer at distance 64 opens grace.
    private void Expire(uint first)
    {
        uint last=activeItemUseOrdinal;
        for (int i=0;i<64;i++) SubmitHeal();
        Check(Sent(TestSentRequests-1)==last+64,"burst reached distance 64");
        for (uint n=last+64;n>last;n--) TestReceiveWithoutAdvancing(Refusal(447,n,6));
        long before=TestSentReceipts;
        TestTickRequests(5.99f,Time.unscaledTime+5.99f);
        Check(TestHasPending(first),"replay grace");
        TestTickRequests(.02f,Time.unscaledTime+.02f);
        Check(TestPendingCount==0 && TestSentReceipts==before,"expiry neither blocks nor confirms");
    }
    private static void LateCharges()
    {
        for (int mode=0;mode<4;mode++)
        {
            var c=Client();
            var item=new TargetedAttackPlayerItem { PickupObjectId=52, numberOfUses=4 };
            item.strikeExplosionData.damage=2;
            Equip(item);
            uint first=c.TestSubmit(item,1,Vector2.zero);
            uint second=c.TestSubmit(item,2,Vector2.zero);
            ActiveItemUsePostfix(item,false);
            item.numberOfUses=3;
            item.CurrentRoomCooldown=2;
            item.CurrentDamageCooldown=100;
            c.Expire(first);
            Check(ActiveItemUsePrefix(item,item.LastOwner) && item.numberOfUses==3,"no speculative refund or lock");
            long before=c.TestSentReceipts;
            byte[] refusal=c.Refusal(52,first,1);
            byte[] other=(byte[])refusal.Clone();
            other[25]=2;
            c.TestReceiveWithoutAdvancing(other);
            other=(byte[])refusal.Clone();
            other[6]=ActiveItemReasonDeferred;
            c.TestReceiveWithoutAdvancing(other);
            Check(c.TestSentReceipts==before && c.TestPendingCount==0,"foreign/deferred cannot settle or requeue");
            c.TestReceiveWithoutAdvancing(refusal);
            Check(item.numberOfUses==3 && c.TestSentReceipts==before+1,"wait for all parts");
            if (mode==1)
            {
                item.CurrentDamageCooldown=0;
                uint newer=c.TestSubmit(item,1,Vector2.zero);
                ActiveItemUsePostfix(item,false);
                item.numberOfUses=2;
                item.CurrentDamageCooldown=200;
                c.TestReceiveWithoutAdvancing(c.TestBuildAnswer(1,52,newer,1,Vector2.zero,1,0));
            }
            byte[] final=c.Refusal(52,second,2);
            if (mode==2) final[6]=ActiveItemReasonIndeterminate;
            if (mode==3) { final[5]=ActiveItemResultExecuted; final[6]=ActiveItemReasonNone; }
            c.TestReceiveWithoutAdvancing(final);
            Check(item.numberOfUses==(mode==0?4:mode==1?2:3) && item.CurrentRoomCooldown==(mode==0?0:2)
                && item.CurrentDamageCooldown==(mode==0?0:mode==1?200:100),"refund iff all rejected, never over reuse");
            item.numberOfUses=1;
            before=c.TestSentReceipts;
            c.TestReceiveWithoutAdvancing(final);
            Check(item.numberOfUses==1 && c.TestSentReceipts==before+1,"duplicate only re-acks");
        }
        var d=Client();
        var line=new DirectionalAttackActiveItem { PickupObjectId=51, numberOfUses=2 };
        Equip(line);
        uint ordinal=d.SubmitActiveProfile(line,3,Vector2.zero,true,0x41,21);
        ActiveItemUsePostfix(line,false);
        line.numberOfUses=1;
        d.Expire(ordinal);
        byte[] rejected=d.Refusal(51,ordinal,3);
        rejected[26]=0x41; rejected[27]=21;
        long receipts=d.TestSentReceipts;
        d.TestReceiveWithoutAdvancing(Flip(rejected,27));
        d.TestReceiveWithoutAdvancing(Flip(rejected,26));
        Check(d.TestSentReceipts==receipts && line.numberOfUses==1,"late aim mismatch");
        d.TestReceiveWithoutAdvancing(rejected);
        Check(line.numberOfUses==2 && d.TestSentReceipts==receipts+1,"late rejection restores spent charge");
        Console.WriteLine("PASS late settlement: both aims, split uses, reuse, unknown, duplicate");
    }

    private uint Teleport(TeleporterPrototypeItem item)
    {
        Instance=this;
        Check(!ActiveItemEscapePrefix(item,item.LastOwner),"remote teleporter");
        item.CurrentDamageCooldown=180;
        Check(!TeleporterCooldownPrefix(item,item.LastOwner),"capture native cooldown");
        ActiveItemUsePostfix(item,false);
        return activeItemUseOrdinal;
    }
    private byte[] Success(uint n, bool room)
    {
        byte[] answer=TestBuildAnswer(1,450,n,7,Vector2.zero,1,0);
        answer[26]=TeleporterSynergy;
        answer[27]=(byte)(TeleporterHalfCooldown | (room?TeleporterRoom:TeleporterNone));
        return answer;
    }
    private static void Teleporters()
    {
        for (int mode=0;mode<4;mode++)
        {
            var c=Client();
            var item=new TeleporterPrototypeItem { PickupObjectId=450 };
            Equip(item);
            uint n=c.Teleport(item);
            c.Expire(n);
            Check(item.CurrentDamageCooldown==180 && c.teleporterUses.Count==0,"no early credit or movement");
            byte[] answer=c.Success(n,mode==1);
            long receipts=c.TestSentReceipts;
            if (mode==3)
            {
                GameManager.worldNotReadyOnce=true;
                c.TestReceiveWithoutAdvancing(answer);
                Check(c.TestSentReceipts==receipts && item.credits==0,"not ready stays unconfirmed");
            }
            if (mode>=2) c.Teleport(item);
            c.TestReceiveWithoutAdvancing(answer);
            if (mode==1)
            {
                Check(c.TestSentReceipts==receipts,"still waits for real movement");
                c.TestAdvanceCoroutines(1.51f);
            }
            c.TestReceive(answer);
            Check(item.credits==(mode<2?1:0) && item.CurrentDamageCooldown==(mode<2?90:180)
                && c.TestSentReceipts==receipts+2,"half cooldown once, never after reuse");
        }
        var many=Client();
        var tele=new TeleporterPrototypeItem { PickupObjectId=450 };
        Equip(tele);
        uint latest=0;
        for (int i=0;i<80;i++)
        {
            latest=many.Teleport(tele);
            many.Expire(latest);
            Check(many.activeItemLate.Count<=64 && many.teleporterUses.Count==0,"bounded history");
        }
        many.TestReceive(many.Success(1,false));
        Check(tele.credits==0,"oldest evicted safely");
        many.TestReceive(many.Success(latest,false));
        Check(tele.credits==1,"newest retained");
        many.ClearLocalActiveItemBinding(1,2,false);
        Check(many.activeItemLate.Count==0,"slot rebind clears history");
        many.Expire(many.Teleport(tele));
        many.RestoreActiveItemOrdinal(many.activeItemUseOrdinal);
        Check(many.activeItemLate.Count==0,"recovery clears history");
        many.Expire(many.Teleport(tele));
        many.TestClearAnswerRecord();
        Check(many.activeItemLate.Count==0,"world reset clears history");
        Console.WriteLine("PASS Double Teleporters: room/no-room, retry, reuse, 80 expiries, resets");
    }

    private static EtgMultiplayerPlugin Queue()
    {
        var c=Client();
        c.TestSetOrdinalReservation(true,0);
        for (int i=0;i<71;i++) c.SubmitHeal();
        c.TestSetOrdinalReservation(true,128);
        for (int i=1;i<=9;i++)
        {
            c.TestTickRequests(i==1?1:0,1);
            Check(c.TestSentRequests==Math.Min(i*8,64),"FIFO quota");
        }
        for (int i=0;i<64;i++) Check(c.Sent(i)==i+1,"ascending first sends");
        for (int i=1;i<=9;i++)
        {
            c.TestTickRequests(i==1 ? .16f : 0,1.16f);
            Check(c.TestSentRequests==64+Math.Min(i*8,64),"blocked head cannot waste retry quota");
        }
        for (int i=0;i<64;i++) Check(c.Sent(64+i)==64-i,"reverse retry order");
        Check(c.TestPendingAttempts(64)==0,"#65 held");
        c.TestReceiveWithoutAdvancing(c.Refusal(447,1,6));
        c.TestTickRequests(.16f,1.32f);
        Check(c.TestSentRequests==136 && c.Sent(135)==65 && c.TestPendingAttempts(64)==0,
            "one release still guaranteed with seven retries");
        c.TestTickRequests(0,1.32f);
        Check(c.TestSentRequests==144 && c.Sent(136)==57,"displaced retry resumes; #66 still blocked");
        Console.WriteLine("PASS 71 queued: firstSends=64 afterEightRetryTicks=128 afterNineRetryTicks=128");
        return c;
    }

    // The sweep is real. Only native projectile state and its death callback are stand-ins.
    private sealed class Shot
    {
        public bool collidesWithPlayer, collidesWithEnemies;
        public Transform transform=new Transform();
    }
    private sealed class NetworkProjectile { public Shot projectile; }
    private readonly Dictionary<uint,NetworkProjectile> hostProjectiles=new Dictionary<uint,NetworkProjectile>();
    private void AddShot(uint id, bool players, bool enemies, float x)
    {
        var shot=new Shot { collidesWithPlayer=players, collidesWithEnemies=enemies };
        shot.transform.position=new Vector3(x,0,0);
        hostProjectiles.Add(id,new NetworkProjectile { projectile=shot });
    }
    private void RetireHostProjectileAfterNativeDeath(uint id)
    {
        hostProjectiles.Remove(id);
        if (id==3 || id==4)
        {
            var reflected=hostProjectiles[7-id].projectile;
            reflected.collidesWithPlayer=false;
            reflected.collidesWithEnemies=true;
        }
    }
    private static EtgMultiplayerPlugin Shield()
    {
        var h=Host();
        BraveTime.ScaledTimeSinceStartup=1;
        h.ApplyActiveItemShieldWindow(1,1,10);
        h.AddShot(1,false,true,0);
        h.AddShot(2,true,false,2);
        h.AddShot(3,true,false,.2f);
        h.AddShot(4,true,false,.2f);
        h.AddShot(5,true,true,1.2f);
        h.TickActiveItemShieldBlock();
        Check(h.activeItemShieldBlocked==2 && h.hostProjectiles.Count==3 && h.hostProjectiles.ContainsKey(1)
            && h.hostProjectiles.ContainsKey(2) && !h.hostProjectiles.ContainsKey(5),"reflection vs hostile at radius");
        Console.WriteLine("PASS shield: friendly at origin, mid-sweep reflection, hostile boundary, far hostile");
        return h;
    }
    public static void RunR7()
    {
        PickupObjectDatabase.Items[447]=heal;
        Aim();
        LateCharges();
        Teleporters();
        var q=Queue();
        var h=Shield();
        var c=Client();
        var line=new DirectionalAttackActiveItem { PickupObjectId=51 };
        Equip(line);
        uint n=c.SubmitActiveProfile(line,3,Vector2.zero,true,0x44,11);
        ActiveItemUsePostfix(line,false);
        c.Expire(n);
        byte[] wrong=c.Refusal(51,n,3);
        wrong[26]=0x44; wrong[27]=10;
        // Freeze the retry clock after draining all retries due at this timestamp.
        for (int i=0;i<100;i++)
        {
            q.TestTickRequests(0,1.32f);
            h.TickActiveItemShieldBlock();
            c.TestReceiveWithoutAdvancing(wrong);
        }
        int sent=q.TestSentRequests;
        long receipts=c.TestSentReceipts;
        long start=GC.GetAllocatedBytesForCurrentThread();
        for (int i=0;i<10000;i++)
        {
            q.TestTickRequests(0,1.32f);
            h.TickActiveItemShieldBlock();
            c.TestReceiveWithoutAdvancing(wrong);
        }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(bytes==0 && sent==q.TestSentRequests && receipts==c.TestSentReceipts
            && h.activeItemShieldBlocked==2,"warm poll/late mismatch/shield bytes="+bytes);
        Console.WriteLine("SUMMARY checks="+checks+" failures=0 allocatedBytes="+bytes+" wire=255 compat=402 nativeUnityExecution=false");
    }
}}}
'@
$code = 'namespace R7 { using System.Reflection;using System.Runtime.InteropServices;' + [Environment]::NewLine +
    $stub + [Environment]::NewLine + $native + [Environment]::NewLine +
    ($spans -join [Environment]::NewLine) + [Environment]::NewLine + $cases
Add-Type -TypeDefinition $code -CompilerOptions @('/langversion:5','/define:ACTIVE_ITEM_AUTHORITY_BOUNDARY;ACTIVE_ITEM_RETIREMENT_WINDOW','/nowarn:0649,0169,0414')
[R7.EtgMultiplayer.EtgMultiplayerPlugin]::RunR7()
