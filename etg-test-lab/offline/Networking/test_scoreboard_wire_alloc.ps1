$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Resolve-EtgmSrc([string]$fileName, [string]$revision) {
    if ($revision) {
        $tree = git --no-optional-locks --no-lazy-fetch -c protocol.allow=never -c core.fsmonitor=false --no-pager -C $root ls-tree -r --name-only $revision -- src
        if ($LASTEXITCODE) { throw "Cannot list src at $revision" }
        $hits = @($tree | Where-Object { [IO.Path]::GetFileName($_) -eq $fileName })
    } else {
        $hits = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force -Filter $fileName | ForEach-Object FullName)
    }
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0]
}
$fileName = 'EtgMultiplayerScoreboard.cs'
$path = Resolve-EtgmSrc $fileName '56b4fe47'
$base = (git --no-optional-locks --no-lazy-fetch -c protocol.allow=never -c core.fsmonitor=false --no-pager -C $root show "56b4fe47:$path") -join "`n"
if ($LASTEXITCODE) { throw 'Missing local baseline 56b4fe47' }
$current = (Get-Content -LiteralPath (Join-Path $root 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerScoreboard.cs') -Raw).Replace("`r",'')
$registry = (Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerDeathSummaryRegistry.cs') -Raw).Replace("`r",'')
function Slice([string]$src, $start, $end) {
    $i = $src.IndexOf($start, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $start" }
    $j = $src.IndexOf($end, $i, [StringComparison]::Ordinal)
    if ($j -le $i) { throw "Missing $end" }
    $src.Substring($i, $j - $i)
}
function Fixture($src, $name, $count) {
    $send = $src
    if ($count) {
        if ([regex]::Matches($src,'BitConverter\.GetBytes\(').Count -ne $count) { throw $name }
        $members = (Slice $src 'private const byte MsgSettlement =' 'private const byte SettlementIntegrityDrained') +
            (Slice $src 'private byte[] BuildSettlementPacket()' 'private void HandleSettlement')
        $write = 'Array.Copy(BitConverter.GetBytes(value), 0, data, offset, 8);'
        $ready = 'void Ready() {' + (Slice $send 'byte[] ready = BuildPacket' 'SendRunPacket(ready, manualPeer);') +
            'SendRunPacket(ready, manualPeer); }'
    } else {
        $send = $registry
        $wire = Slice $src 'private const int MaxPeers = EtgMultiplayerPlugin.ScoreboardPeerLimit;' "`n    }`n#endif"
        $ackConstants = Slice $registry 'private const int SettlementAckSize' 'private const int SettlementAckBranchOffset'
        $ackConstants += ([regex]::Match($registry,'private const int SettlementAckBranchOffset = \d+;')).Value
        $wireHost = Slice $registry 'private static void WriteSettlementValue(' 'private void HandleSettlement('
        $wireHost = $wireHost.Replace('EtgMultiplayer.EtgMultiplayerPlugin', $name).
            Replace('EtgMultiplayer.SettlementScoreboard', 'SettlementScoreboard')
        $members = (Slice $registry 'private const byte MsgSettlementAck' '// R11（计划 14.3.3）') +
            $ackConstants + $wireHost +
            'private const int SettlementIdentityOffset = StatsIdentityOffset; private readonly SettlementScoreboard settlementDisplay = new SettlementScoreboard();' +
            "class SettlementScoreboard { $($wire.Replace('EtgMultiplayerPlugin.', '')) }"
        Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
        $plugin = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($registry).GetRoot().Members.Members
        $readyMethods = $plugin.Members | Where-Object { $_.Identifier.ValueText -cin 'BuildFinalStatsReady','LocalCollectedMoney' }
        $ready = ($readyMethods -join [Environment]::NewLine) + @'
    public enum TrackedStats { TOTAL_MONEY_COLLECTED }
    public class GameStatsManager {
        public static bool HasInstance = false;
        public static GameStatsManager Instance = new GameStatsManager();
        public float GetSessionStatValue(TrackedStats stat) { return 17; }
    }
    void Ready() { SendRunPacket(BuildFinalStatsReady(), manualPeer); }
'@
        if (($members + (Slice $send 'private void SendSettlementAck()' 'SendRunPacket(ack, manualPeer);') +
            $ready).Contains('BitConverter.GetBytes(')) {
            throw 'Current serialization allocation site returned'
        }
        $write = 'WriteSettlementValue(data, offset, value);'
    }
    # Keep the real wire bodies; supply identical stand-ins for other partials.
    @"
public class $name {
    $members
    $(Slice $send 'private void SendSettlementAck()' 'SendRunPacket(ack, manualPeer);')
        SendRunPacket(ack, manualPeer);
    }
    $ready
    const int StatsRecordSize=52, StatsIdentityOffset=36, MaxPeers=3, PacketSize=24;
    const uint Magic=0xdeadbeef;
    const byte ProtocolRevision=255, mySlot=1, manualPeer=0;
    static class Vector3 { public const int zero=0; }
    static class localVitals { public static uint sequence; }
    byte settlementReason=7, settlementConnectedMask=15, settlementIntegrity=11,
         settlementUnconfirmedSlots=3, settlementMissingSlots=4;
    uint settlementRevision, settlementChecksum, settlementFreezeTick, settlementMembershipRevision;
    long settlementCommitCut, settlementBossesKilled, settlementIncompleteBacklog;
    float settlementDurationSeconds;
    $(if (!$count) { 'byte FrozenDifficultyPresetId=3, FrozenDifficultyModesMask=27;' })
    Guid settlementId=new Guid("11223344-1234-5678-9012-012345678901");
    Guid settlementBranch=new Guid("99993344-1234-5678-9012-012345678901");
    class PlayerRunStats { public Guid participantId; }
    PlayerRunStats[] settlementStats=new PlayerRunStats[4];
    Guid[] settlementIdentities=new Guid[4];
    public $name() {
        for(int i=0;i<4;i++) {
            settlementStats[i]=new PlayerRunStats();
            settlementIdentities[i]=new Guid(i+1,0,0,new byte[8]);
        }
    }
    static void WriteRunStatsRecord(byte[] p,int o,int s,PlayerRunStats r,bool flag) {
        for(int i=0;i<StatsIdentityOffset;i++) p[o+i]=(byte)(s*37+i);
    }
    static byte[] BuildPacket(byte type,int slot,int zero) {
        byte[] p=new byte[PacketSize]; p[4]=type; p[5]=(byte)slot; return p;
    }
    byte[] sent;
    void SendRunPacket(byte[] p,int peer) { sent=p; }
    public void Set(long x,int bits) {
        settlementCommitCut=x; settlementBossesKilled=~x; settlementIncompleteBacklog=x;
        settlementRevision=unchecked((uint)x); settlementChecksum=~settlementRevision;
        settlementFreezeTick=settlementRevision^123u; settlementMembershipRevision=settlementChecksum^456u;
        localVitals.sequence=settlementRevision;
        settlementDurationSeconds=BitConverter.Int32BitsToSingle(bits);
    }
    public byte[] Packet(int k) {
        if(k==0) return BuildSettlementPacket();
        if(k==1) SendSettlementAck(); else Ready();
        return sent;
    }
    public static Type Bounds(byte[] data,int offset,long value) {
        try { $write return null; } catch(Exception e) { return e.GetType(); }
    }
}
"@
}
$code = "using System;`n" + (Fixture $base BeforeScore 13) + (Fixture $current AfterScore 0) + @'
public static class ScoreTest {
    static void Equal(byte[] a, byte[] b,int n) {
        if(a.Length!=n || b.Length!=n) throw new Exception("length");
        for(int i=0;i<n;i++) if(a[i]!=b[i]) throw new Exception("byte "+i);
    }
    // Expand only the historical reference, never the production packet under test.
    static byte[] ExpandSettlement(byte[] old) {
        if(old.Length!=296 || old[4]!=0x54) throw new Exception("baseline settlement");
        byte[] p=new byte[300];
        Array.Copy(old,p,88);
        p[88]=3; p[89]=27; // Custom, Rainbow + Turbo + Double Challenge + Blessed hint
        Array.Copy(old,88,p,92,4*52);
        uint hash=2166136261u;
        for(int i=0;i<p.Length;i++)
            if(i<16 || i>=20) hash=unchecked((hash^p[i])*16777619u);
        Array.Copy(BitConverter.GetBytes(hash),0,p,16,4);
        return p;
    }
    static long Measure(Func<int,byte[]> emit,int k) {
        for(int i=0;i<32768;i++) emit(k);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<8192;i++) emit(k);
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    static byte[] Allocate(int n) { return new byte[n]; }
    public static void Run() {
        BeforeScore a=new BeforeScore(); AfterScore b=new AfterScore();
        foreach(int n in new int[]{0,7,8,9,10})
        foreach(int offset in new int[]{-1,0,1,2,int.MaxValue}) {
            byte[] p=new byte[n],q=new byte[n];
            if(BeforeScore.Bounds(p,offset,-1)!=AfterScore.Bounds(q,offset,-1)) throw new Exception("bounds");
            Equal(p,q,n);
        }
        byte[] scratch=new byte[8];
        for(int i=0;i<32768;i++) AfterScore.Bounds(scratch,0,i);
        long words=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<8192;i++) AfterScore.Bounds(scratch,0,i);
        if(GC.GetAllocatedBytesForCurrentThread()!=words) throw new Exception("warm word writer allocated");
        for(int k=0;k<3;k++) {
            int n=new int[]{300,60,24}[k];
            foreach(long x in new long[]{long.MinValue,-1,0,1,uint.MaxValue,4294967296L,long.MaxValue})
            foreach(int bits in new int[]{0,int.MinValue,1,-1,0x7fc12345,0x7f800000,-8388608,0x7f7fffff,-8388609}) {
                a.Set(x,bits); b.Set(x,bits);
                byte[] p=a.Packet(k),q=b.Packet(k);
                if(k==0) p=ExpandSettlement(p);
                Equal(p,q,n);
                byte[] next=b.Packet(k);
                if(Object.ReferenceEquals(q,next)) throw new Exception("alias");
                next[8]^=255; Equal(p,q,n);
            }
            // Old senders omit the total. Measure the current sender with a real amount present.
            if (k == 2) AfterScore.GameStatsManager.HasInstance = true;
            long before=Measure(a.Packet,k),after=Measure(b.Packet,k);
            Console.WriteLine("{0}: {1} -> {2} B/packet",new string[]{"Settlement","Ack","Ready"}[k],
                              before/8192.0,after/8192.0);
            // The returned packet itself now occupies one more aligned word on x64.
            long growth=k==0 ? Measure(Allocate,300)-Measure(Allocate,296) : 0;
            if(before-after+growth != 8192L*32*new int[]{9,3,1}[k]) throw new Exception("allocation delta");
        }
        Console.WriteLine("SCOREBOARD_WIRE packets=3 byteCases=189 boundsCases=25 warmWordBytes=0");
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[ScoreTest]::Run()
