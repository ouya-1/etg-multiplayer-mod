function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$path = 'EtgMultiplayerLifecycle.cs'
$old = (git -C $root show "a8f2adfe:src/$path") -join [Environment]::NewLine
if ($LASTEXITCODE) { throw 'Missing lifecycle baseline' }
$new = Get-Content (Resolve-EtgmSrc $root $path) -Raw
if ([regex]::Matches($old,'BitConverter\.GetBytes\(').Count -ne 14 -or
    $new.Contains('BitConverter.GetBytes(')) { throw 'Unexpected GetBytes count' }

function Piece($source, $pattern) {
    $m = [regex]::Match($source,$pattern,'Singleline')
    if (!$m.Success) { throw "Missing fragment: $pattern" }
    $m.Value
}
function Encoder($source, $name) {
    $helper = if ($name -eq 'After') {
        Piece (Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $root 'EtgMultiplayerCoopLifeReplicationCore.cs')) '(?ms)^    internal sealed class CoopLifeReplicationCore\b.*?^    \}'
        'readonly CoopLifeReplicationCore coopLifeReplication = new CoopLifeReplicationCore();'
        'protected override void SeedOwner(uint value) { typeof(CoopLifeReplicationCore).GetField("coopLifeRevision", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(coopLifeReplication,value); coopLifeReplication.ResumeRescueSequence(value); }'
        Piece $source '\[StructLayout\(LayoutKind.Explicit\)\].*?(?=private byte\[\] BuildCoopLifePacket)'
    }
    $packet = Piece $source 'private byte\[\] BuildCoopLifePacket\(\).*?return packet;\s*}'
    $pulse = Piece $source '(?<=BuildPacket\(MsgRescuePulse, mySlot, Vector3.zero\);).*?(?=if \(IsClient\))'
    $constants = foreach ($key in 'CoopLifeRecordSize','MsgCoopLife','LifePhaseAlive','LifePhaseReviveCommitted','LifePhaseRecovering','LifeReasonCommitted') {
        Piece $source "private const \w+ $key = [^;]+;"
    }
    @"
public class $name : Fixture {
    $constants
    $helper
    $packet
    public byte[] Packet() { return BuildCoopLifePacket(); }
    public void Pulse(byte[] pulse, int target, int death) {
        $pulse
    }
}
"@
}

# Only the packet builder and pulse payload are under test. Stand in for Unity and other partials.
$fixture = @'
using System;
using System.Runtime.InteropServices;
public struct Vector2 { public static Vector2 zero; }
public class Fixture {
    protected virtual void SeedOwner(uint value) { }
    protected const uint Magic = 0xfedcba98;
    protected int MaxPeers = 3, hostFloorCounter;
    protected uint coopLifeRevision, localRescueSequence;
    protected bool settlementFinalized, settlementPending, coopChestMode;
    protected class CoopLife {
        public byte phase, reason, profile, revival;
        public bool committedPublished, downed;
        public float episodeTicks, episodeStart, progress, ghostSpeed;
        public int rescuer, deaths, revivedDeaths, reviveFloor;
        public Guid identity;
        public uint lifeRevision;
        public struct Anchor { public float x,y; }
        public Anchor anchor;
    }
    protected static class Time { public static float unscaledTime = 120; }
    protected static class Mathf { public static float Max(float a,float b) { return Math.Max(a,b); } }
    private CoopLife[] lives = new CoopLife[5];
    protected CoopLife GetCoopLife(int slot) { return lives[slot]; }
    protected void UpdateCoopChestMode() {}
    protected void SetLifePhase(CoopLife life,byte phase,byte reason) { life.phase=phase; life.reason=reason; }
    public void Seed(int n, float f, int max) {
        MaxPeers=max;
        hostFloorCounter=n;
        localRescueSequence=coopLifeRevision=unchecked((uint)n);
        SeedOwner(unchecked((uint)n));
        coopChestMode=n<0; settlementFinalized=n==0; settlementPending=n>0;
        for(int i=0;i<5;i++) {
            CoopLife l=lives[i]=new CoopLife();
            l.phase=(byte)i; l.reason=5; l.rescuer=i-1; l.profile=7; l.revival=2;
            l.identity=new Guid("01234567-89ab-cdef-fedc-ba9876543210");
            l.downed=i>0; l.episodeStart=1+i;
            l.deaths=n; l.revivedDeaths=~n; l.reviveFloor=n^i; l.lifeRevision=(uint)n;
            l.anchor.x=l.progress=f; l.anchor.y=l.ghostSpeed=-f;
        }
    }
}
'@
$checks = @'
public static class Checks {
    static void Same(byte[] a,byte[] b) {
        if(a.Length!=b.Length) throw new Exception("length");
        for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) throw new Exception("byte "+i);
    }
    static Type Error(Action act) {
        try { act(); return null; } catch(Exception e) { return e.GetType(); }
    }
    static long Measure(Func<byte[]> build) {
        for(int i=0;i<4096;i++) build();
        for(int attempt=0;attempt<5;attempt++) {
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<16384;i++) build();
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            if(bytes%16384==0) return bytes/16384;
        }
        throw new Exception("unstable allocation");
    }
    public static void Run() {
        Before a=new Before(); After b=new After();
        foreach(int n in new int[]{int.MinValue,-1,0,1,int.MaxValue})
        foreach(float f in new float[]{0f,BitConverter.Int32BitsToSingle(int.MinValue),float.MinValue,float.MaxValue,
            float.Epsilon,float.NaN,BitConverter.Int32BitsToSingle(0x7fc12345),float.NegativeInfinity,float.PositiveInfinity}) {
            a.Seed(n,f,3); b.Seed(n,f,3);
            byte[] x=a.Packet(), y=b.Packet();
            Same(x,y);
            if(y.Length!=256) throw new Exception("record limit");
            byte[] saved=(byte[])y.Clone();
            Same(a.Packet(),b.Packet()); Same(saved,y);
            foreach(int size in new int[]{0,11,12,13,19,20,21,256}) {
                byte[] p=new byte[size], q=new byte[size];
                for(int j=0;j<size;j++) p[j]=q[j]=0xa5;
                Type e=Error(delegate { a.Pulse(p,n,n); });
                if(e!=Error(delegate { b.Pulse(q,n,n); }) || (e==null)!=(size>=20)) throw new Exception("pulse bounds");
                Same(p,q); Same(saved,y);
            }
            a.Seed(n,f,4); b.Seed(n,f,4);
            Type fail=Error(delegate { a.Packet(); });
            if(fail==null || fail!=Error(delegate { b.Packet(); })) throw new Exception("slot overflow");
        }
        a.Seed(-1,1,3); b.Seed(-1,1,3);
        byte[] buf=new byte[20];
        long oldPacket=Measure(a.Packet), newPacket=Measure(b.Packet);
        long oldPulse=Measure(delegate { a.Pulse(buf,1,-1); return buf; });
        long newPulse=Measure(delegate { b.Pulse(buf,1,-1); return buf; });
        Console.WriteLine("Life B/packet {0}->{1}; pulse B/write {2}->{3}",oldPacket,newPacket,oldPulse,newPulse);
        if(newPacket>=oldPacket || newPulse!=0 || oldPulse<=0) throw new Exception("allocation regression");
    }
}
'@
$code = ($fixture, (Encoder $old Before), (Encoder $new After), $checks) -join [Environment]::NewLine
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[Checks]::Run()
