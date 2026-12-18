# PowerShell 7, offline. Compile both snapshots in memory, no Unity references.
$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
Push-Location (Join-Path $PSScriptRoot '../../..')
try {
    function Source($name, $version) {
        $path = "src/EtgMultiplayer$name.cs"
        if ($version -eq 'Before') {
            $s = git show "9511495d:$path"
            if ($LASTEXITCODE) { throw "git show failed: $path" }
            return $s -join [Environment]::NewLine
        }
        $s = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $path)
        if ($s.Contains('BitConverter.GetBytes(')) { throw $path }
        return $s
    }
    function Extract($s, $pattern) {
        $matchesFound = [regex]::Matches($s, $pattern)
        if (!$matchesFound.Count) { throw "Missing: $pattern" }
        return $matchesFound.Value -join [Environment]::NewLine
    }
    $cs = 'using System; using System.Collections.Generic; using System.Runtime.InteropServices;'
    foreach ($v in 'Before','After') {
        $s = Source Blanks $v
        $cs += "namespace $v {"
        foreach ($name in 'HeartStorageWire','DaggerReticleWire') {
            $wire = Source $name $v
            $cs += $wire.Substring($wire.IndexOf("namespace EtgMultiplayer"))
        }
        $cs += @'
namespace EtgMultiplayer {
static class WireProtocol { public const uint Magic = 0x4D475445u; }
static class BlankEffectProfiles { public const int BlankCapabilitySlots = 4; }
// Stub only external context; extract the actual ACK serialization, not scheduling or I/O.
class Blank {
    struct Vector2 { public float x,y; }
    const uint Magic = WireProtocol.Magic;
    const byte ProtocolRevision = 255, mySlot = 3;
    const int BlankCapabilitySlots = BlankEffectProfiles.BlankCapabilitySlots; // pre-extraction snapshot
    bool IsClient = true;
    static class pickupWireMap { public static int ToWirePickupId(int id) { return id; } }
    static class Mathf { public static int Min(int a,int b) { return Math.Min(a,b); } }
'@
        if ($v -eq 'After') {
            $cs += Extract $s '(?ms)^        \[StructLayout.*?^        }'
            $cs += Extract $s '(?ms)^        private static void WriteBlankBits\(.*?^        }'
        }
        $cs += Extract $s '(?m)^        private const [^\r\n;]+;'
        foreach ($method in 'BuildBlankDatagram','WriteBlankCapability','BlankPayloadHash') {
            $cs += Extract $s "(?ms)^        private [^\n]* $method\(.*?^        }"
        }
        if ($v -eq 'After') { $cs += Extract $s '(?m)^        private readonly byte\[\] blankAckPacket = new byte\[BlankAckDatagramSize\];' }
        $cs += 'public byte[] Ack(byte slot,uint txn,byte status,byte reason) {'
        $ackStart = if ($v -eq 'After') { 'blankAckPacket' } else { 'new byte\[BlankAckDatagramSize\]' }
        $cs += Extract $s ('(?s)byte\[\] packet = '+$ackStart+';.*?packet\[12\] = reason;')
        $cs += @'
        return packet;
    }
    public byte[] Encode(float x, uint txn, bool relay, int[] ids, out uint hash) {
        var p = BuildBlankDatagram(new Vector2 { x=x,y=-x }, x,-x,true,false,true,txn,relay,
            ids == null ? 0 : ids.Length,true);
        WriteBlankCapability(p,txn,ids);
        hash = BlankPayloadHash(p);
        return p;
    }
    public Type Short(byte[] p, int[] ids) {
        try { WriteBlankCapability(p,1,ids); return null; }
        catch(Exception e) { return e.GetType(); }
    }
}
}
}
'@
    }
    $cs += @'
namespace Fixture {
using B = Before.EtgMultiplayer.Blank;
using C = After.EtgMultiplayer.Blank;
using H = Before.EtgMultiplayer.EtgMultiplayerHeartStorageWire;
using I = After.EtgMultiplayer.EtgMultiplayerHeartStorageWire;
using D = Before.EtgMultiplayer.DaggerReticleWire;
using E = After.EtgMultiplayer.DaggerReticleWire;
public class W3 {
    static B b = new B();
    static C c = new C();
    static int[] ids = { int.MinValue,-1,0,int.MaxValue,9 };
    static int[] slots = { 0,1,2,3 };
    static D.Frame d = new D.Frame { Sequence=uint.MaxValue, Enemy=65535 };
    static E.Frame e = new E.Frame { Sequence=uint.MaxValue, Enemy=65535 };

    static void Equal(byte[] a, byte[] z) {
        if (a == null && z == null) return;
        if (a == null || z == null || a.Length != z.Length) throw new Exception("length");
        for (int i=0;i<a.Length;i++) if(a[i]!=z[i]) throw new Exception("offset "+i);
    }
    static void Check(string message, Func<byte[]> old, Func<byte[]> current, Func<byte[]> separateOwner=null) {
        byte[] a=old(), z=current();
        try { Equal(a,z); } catch (Exception e) { throw new Exception(message + ": " + e.Message); }
        if (a==null) return;
        byte[] other=separateOwner==null?current():separateOwner();
        other[0]^=255;
        try { Equal(a,z); } catch (Exception e) { throw new Exception(message + " buffer isolation: " + e.Message); }
    }
    static void Frames(int n,float x) {
        d.Lines=new D.Line[n]; e.Lines=new E.Line[n];
        for(int i=0;i<n;i++) {
            d.Lines[i]=new D.Line { Id=(uint)i+1,Collection=uint.MaxValue,Sprite=65535,Kind=1,X=x,Y=-10000,Angle=-360,Length=2048 };
            e.Lines[i]=new E.Line { Id=(uint)i+1,Collection=uint.MaxValue,Sprite=65535,Kind=1,X=x,Y=-10000,Angle=-360,Length=2048 };
        }
    }
    static long Measure(Action run) {
        for(int i=0;i<100;i++) run();
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) run();
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    static void Report(string name,Action old,Action current) {
        long a=Measure(old), z=Measure(current);
        Console.WriteLine("{0} 10000 iterations: {1} -> {2} bytes",name,a,z);
        if(z>=a) throw new Exception(name);
    }
    public static void Run() {
        uint h=0,k=0;
        foreach(uint u in new uint[]{0,1,0x80000000,uint.MaxValue}) {
            Check("b.Ack",()=>b.Ack(3,u,1,0),()=>c.Ack(3,u,1,0),()=>new C().Ack(3,u,1,0));
            byte[] prior=c.Ack(3,u,1,0), next=c.Ack(2,~u,0,3);
            if(!Object.ReferenceEquals(prior,next)) throw new Exception("ACK reuse within owner");
            Equal(b.Ack(2,~u,0,3),next);
            foreach(int n in new int[]{-1,1,4,5})
                Check("H.BuildStorage",()=>H.BuildStorage(255,u,n,slots,ids,true),()=>I.BuildStorage(255,u,n,slots,ids,true));
            Check("H.BuildStorageSlot",()=>H.BuildStorageSlot(255,u,3,-1,~u),()=>I.BuildStorageSlot(255,u,3,-1,~u));
            Check("H.BuildDeposit",()=>H.BuildDeposit(255,3,2,u,~u),()=>I.BuildDeposit(255,3,2,u,~u));
            Check("H.BuildWithdraw",()=>H.BuildWithdraw(255,3,u),()=>I.BuildWithdraw(255,3,u));
            foreach(float x in new float[]{0f,BitConverter.Int32BitsToSingle(int.MinValue),-1,10000,float.MaxValue,
                float.NaN,BitConverter.Int32BitsToSingle(0x7fc12345),float.NegativeInfinity,float.PositiveInfinity}) {
                foreach(int[] list in new int[][]{null,ids})
                foreach(bool relay in new bool[]{false,true}) {
                    Check("b.Encode",()=>b.Encode(x,u,relay,list,out h),()=>c.Encode(x,u,relay,list,out k));
                    if(h!=k) throw new Exception("hash");
                }
                foreach(int n in new int[]{0,1,20,21}) {
                    Frames(n,x);
                    Check("D.Encode",()=>D.Encode(d,255),()=>E.Encode(e,255));
                }
            }
        }
        for(int n=0;n<=52;n++) {
            byte[] p=new byte[n], q=new byte[n];
            if(b.Short(p,ids)!=c.Short(q,ids)) throw new Exception("bounds "+n);
            Equal(p,q);
        }
        Frames(1,-1);
        Report("Blanks",()=>{ b.Ack(3,1,1,0); b.Encode(-1,1,true,ids,out h); },
                        ()=>{ c.Ack(3,1,1,0); c.Encode(-1,1,true,ids,out k); });
        Report("Heart",()=>{ H.BuildStorage(255,1,4,slots,ids,true); H.BuildStorageSlot(255,1,3,1,1);
                             H.BuildDeposit(255,3,2,1,2); H.BuildWithdraw(255,3,1); },
                       ()=>{ I.BuildStorage(255,1,4,slots,ids,true); I.BuildStorageSlot(255,1,3,1,1);
                             I.BuildDeposit(255,3,2,1,2); I.BuildWithdraw(255,3,1); });
        Report("Dagger",()=>D.Encode(d,255),()=>E.Encode(e,255));
    }
}
}
'@
    Add-Type -TypeDefinition $cs -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649'
    [Fixture.W3]::Run()
    'PASS W3'
} finally { Pop-Location }