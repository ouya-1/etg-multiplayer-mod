$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$s = (Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerBosses.cs')).Replace("`r","")
function Slice([string]$start,[string]$end) {
    $a = $s.IndexOf($start)
    $b = $s.IndexOf($end,$a)
    $s.Substring($a,$b-$a)
}
$helpers = Slice 'private static long BossBarKey' 'private readonly Dictionary<HealthHaver'
$sender = Slice 'private bool SendHostBossState' 'private void HandleBossState'
# Exercise the retained wire implementation against a frozen, independent writer.
$legacySource = git --no-optional-locks -C (Join-Path $PSScriptRoot '../../..') show '3f0df93de4737bf91bb4bf391247ea0c081ee3e3:src/EtgMultiplayerBosses.cs'
if ($LASTEXITCODE) { throw 'Missing historical boss wire writer' }
$legacy = [regex]::Match(($legacySource -join [char]10), '(?ms)^        private bool SendHostBossState\(.*?^        \}')
if (!$legacy.Success) { throw 'Missing historical SendHostBossState' }
foreach ($line in @('signature.Add(BossBarKey(frame.id, health.GetInstanceID()));',
    'removalsOnly && SameBossBars(signature, bossBarSignature)', 'bossScratchSignature = bossBarSignature;',
    'bossBarSignature = signature;', 'BossRecordSize = ActorPacketWire.BossRecordSize;', 'MsgBossState = ActorPacketWire.MsgBossState;')) {
    if (!$s.Contains($line)) { throw "Missing: $line" }
}
$packetField = [regex]::Match($s,'(?m)^\s*public readonly byte\[\]\[\] bossStatePackets = [^;]+;').Value
$view = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerBossRoomViewLeaseCore.cs'))
$viewStart=$view.IndexOf('private bool hostBossPitTilesBlocked;')
$viewEnd=$view.IndexOf('internal bool CombatViewApplied', $viewStart)
if (!$packetField -or $viewStart -lt 0 -or $viewEnd -lt 0) {throw 'Missing production packet state or camera lease'}
$viewFields = ($view.Substring($viewStart,$viewEnd-$viewStart) -split '[\r\n]+' | Where-Object { $_ -match 'hostBossPitTiles(Blocked|Room)' }) -join [char]10
$viewWrite=[regex]::Matches($view,'(?ms)^        internal void (?:BlockPitTiles|UnblockPitTiles)\(.*?^        \}')
if($viewWrite.Count -ne 2){throw 'Missing room-lease operations'}
$fresh = $legacy.Value.Replace('SendHostBossState','Fresh').Replace('GetBossStatePacket(frames.Count)','new byte[12 + frames.Count * BossRecordSize]')
$fresh = $fresh.Replace('BossRecordSize','104').Replace('MsgBossState','0x70')
if ($fresh.Contains('GetBossStatePacket')) { throw 'Invalid baseline' }
$wire = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerActorPacketWire.cs'))
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Text;
$wire
public class BossProbe {
    const int BossRecordSize=EtgMultiplayer.ActorPacketWire.BossRecordSize;
    const byte MsgBossState=EtgMultiplayer.ActorPacketWire.MsgBossState, ProtocolRevision=255, BossPacketFlagHostManualCamera=1,
        BossPacketFlagHostLockToRoom=2, BossPacketFlagHostPitTilesBlocked=4,
        BossPacketFlagHostSpotlight=8, BossPacketFlagHostBlankLimited=16;
    const uint Magic=0x12345678;
    uint bossSequence;
    class CameraController { public bool ManualControl=true, LockToRoom=true; }
    static class GameManager {
        public static bool HasInstance=true;
        public static BossProbe Instance=new BossProbe();
    }
    bool IsPaused=false, hostBossPitTilesBlocked=true;
    CameraController MainCameraController=new CameraController();
    static class SilencerInstance { public static float? s_MaxRadiusLimiter=1f; }
    bool IsHostInAnyFrameRoom(List<BossFrame> frames) { return true; }
    class Point { public int x=-12,y=13,z=14,r=1,g=2,b=3,a=4; }
    Point hostBossPitTilesRoom=new Point();
    class BossFrame {
        public int id=1,phase=2,gullExecutedPhase=4,health=10,maximum=20,height=1,scale=2,
            introSprite=-1,gunSprite=3,introHeight=4,shadowSprite=6,shadowHeight=7,zoomTarget=8,zoomCurrent=9;
        public byte flags=3;
        public Point room=new Point(),camera=new Point(),spriteOffset=new Point(),introPosition=new Point(),
            shadowPosition=new Point(),color=new Point();
    }
    static class ProjectileWire {
        public static void WriteUInt16(byte[] p,int i,ushort v){BitConverter.TryWriteBytes(p.AsSpan(i),v);}
        public static void WriteUInt32(byte[] p,int i,uint v){BitConverter.TryWriteBytes(p.AsSpan(i),v);}
        public static void WriteSingle(byte[] p,int i,float v){BitConverter.TryWriteBytes(p.AsSpan(i),v);}
    }
    byte[] sent;
    bool BroadcastWorldPacket(byte[] packet){sent=packet;return true;}
    class BossesState { $packetField }
    BossesState bossesState=new BossesState();
    class RoomLease { $($viewFields.Replace('IntVector2','Point')) $((($viewWrite | ForEach-Object Value) -join [char]10).Replace('IntVector2','Point')) }
    RoomLease bossRoomViewLease=new RoomLease();
    $helpers
    $sender
    $fresh
    List<long> scratch=new List<long>(12);
    StringBuilder sb=new StringBuilder(128);
    string old="";
    void Pair(int id,int instance) {
        sb.Append(id).Append(':').Append(instance).Append(';');
        scratch.Add(BossBarKey(id,instance));
    }
    void Check(params int[] pairs) {
        scratch.Clear(); sb.Length=0;
        for(int i=0;i<pairs.Length;i+=2) Pair(pairs[i],pairs[i+1]);
        string next=sb.ToString();
        if((next==old)!=SameBossBars(scratch,bossBarSignature)) throw new Exception("signature");
        old=next;
        List<long> temp=bossBarSignature; bossBarSignature=scratch; scratch=temp;
    }
    long Measure(int mode,int n) {
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<n;i++) {
            if(mode==0) {
                sb.Length=0;
                for(int j=0;j<3;j++) sb.Append(j).Append(':').Append(-1000-j).Append(';');
                old=sb.ToString();
            } else if(mode==1) {
                scratch.Clear();
                for(int j=0;j<3;j++) scratch.Add(BossBarKey(j,-1000-j));
                if(!SameBossBars(scratch,bossBarSignature)){
                    List<long> temp=bossBarSignature; bossBarSignature=scratch; scratch=temp;
                }
            } else sent=mode==2 ? new byte[12+3*BossRecordSize] : GetBossStatePacket(3);
        }
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public void Run(){
        Check(); Check(1,-9); Check(1,-9); Check(1,-9,2,8); Check(2,8,1,-9);
        Check(1,-9); Check(1,-10); Check(2,-10); Check(); Check();
        List<BossFrame> frames=new List<BossFrame>();
        for(int count=0;count<=12;count++){
            if(count>0) frames.Add(new BossFrame{room=hostBossPitTilesRoom,id=count});
            for(int k=0;k<2;k++){
                GameManager.Instance.IsPaused=k==1; hostBossPitTilesBlocked=k==0;
                if(hostBossPitTilesBlocked) bossRoomViewLease.BlockPitTiles(hostBossPitTilesRoom); else bossRoomViewLease.UnblockPitTiles();
                SilencerInstance.s_MaxRadiusLimiter=k==0?1:0;
                byte[] dirty=GetBossStatePacket(count);
                for(int i=0;i<dirty.Length;i++) dirty[i]=255;
                bossSequence=100; Fresh(frames,k==0); byte[] expected=sent;
                bossSequence=100; SendHostBossState(frames,k==0);
                if(sent!=dirty || sent.Length!=expected.Length) throw new Exception("size/reuse");
                for(int i=0;i<sent.Length;i++) if(sent[i]!=expected[i]) throw new Exception("byte "+i);
            }
        }
        for(int m=0;m<4;m++) Measure(m,1000);
        long a=Measure(0,10000),b=Measure(1,10000),c=Measure(2,10000),d=Measure(3,10000);
        Console.WriteLine("10 signature transitions, 26 packets PASS; 10000 warmed iterations each: signatures {0}->{1} B, buffers {2}->{3} B",a,b,c,d);
        if(a<=0||c<=0||b!=0||d!=0) throw new Exception("allocation");
    }
}
"@
[BossProbe]::new().Run()
