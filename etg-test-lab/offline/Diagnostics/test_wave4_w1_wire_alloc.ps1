$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
Set-Location (Join-Path $PSScriptRoot '../../..')

function Snip($src, $pattern) {
    $m = [regex]::Match($src, $pattern, 'Singleline')
    if (!$m.Success) { throw "Missing source: $pattern" }
    $m.Value
}

function Encoder($label) {
    $k,$a,$t,$c,$h = foreach ($name in 'Kickable','KickableKickAudioWire','TableRage','ChallengeCircleWire','HollowPresentation') {
        $file = "src/EtgMultiplayer$name.cs"
        if ($label -eq 'Before') {
            $lines = git show "3dee28cc:$file"
            if ($LASTEXITCODE) { throw $file }
            $lines -join "`n"
        } else {
            $src = (Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $file)).Replace("`r",'')
            if ($src.Contains('BitConverter.GetBytes(')) { throw $file }
            $src
        }
    }
    $helpers = if ($label -eq 'After') {
        foreach ($src in $k,$a,$t,$c,$h) {
            Snip $src '\[StructLayout\(LayoutKind.Explicit\)\].*?\n        }'
        }
    }
    $deathOffset = if ($label -eq 'Before') { 'DeathPresentationOffset' } else { 'Plugin\.DeathPresentationOffset' }
    # Stand-ins for the outer game state; extract actual encoding statements.
    @"
public static class $label {
    $($helpers -join "`n")
    const int EnvironmentPacketSize = 32, DeathPresentationOffset = 9;
    const byte EnvironmentMinor = 17;
    static class WireProtocol { public const uint Magic = 0xf1234567; public const int MaxInnerPayload = 1000; }
    $(Snip $a 'public const byte Message.*?public static byte\[\] Build.*?\n        }')
    $(Snip $c 'private static void WriteUInt32.*?private static void WriteSingle.*?\n        }')
    struct State { public int Id, deaths; public float X,Y; public uint binding; public byte slot; }
    static Record[] records = new Record[MaxRecords + 1];
    public static byte[] Audio(int count) {
        for(int i=0;i<records.Length;i++) records[i]=new Record { kickId=uint.MaxValue-(uint)i, eventSeq=(uint)i+1, requesterSlot=3 };
        return Build(3,records,1,count,255);
    }
    public static void Table(byte[] packet, uint word) {
        State origin = new State { slot=3, binding=word };
        $(Snip $t 'packet\[27\] = origin.slot;.*?28.;')
    }
    public static void Hollow(byte[] packet, int n) {
        State localVitals = new State { deaths=n };
        $(if ($label -eq 'After') { 'int deaths = localVitals.deaths;' })
        byte flags=15;
        $(Snip $h "packet\[$deathOffset\] = flags;[^\n]*\n[^\n]+;")
    }
    public static byte[] Run(int path,int n,float x,float y) {
        if(path==0) {
            State value = new State { Id=n,X=x,Y=y };
            $(Snip $k 'byte\[\] broken = new byte\[EnvironmentPacketSize\];.*?broken\[25\] = EnvironmentMinor;')
            return broken;
        }
        if(path==1) return Audio(2);
        byte[] data=new byte[32];
        if(path==2) Table(data,unchecked((uint)n));
        if(path==3) WriteSingle(data,7,x);
        if(path==4) Hollow(data,n);
        return data;
    }
}
"@
}

$code = @"
using System;
using System.Runtime.InteropServices;
using Plugin = After;
$(Encoder Before)
$(Encoder After)
"@ + @'
public static class CheckWave4 {
    delegate byte[] Encode(int p,int n,float x,float y);
    static byte[] sink;
    static long Measure(Encode run,int p) {
        for(int i=0;i<500;i++) sink=run(p,i,i,-i);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) sink=run(p,i,i,-i);
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    static void Equal(byte[] a,byte[] b) {
        if(a==null && b==null) return;
        if(a==null || b==null || a.Length!=b.Length) throw new Exception("length");
        for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) throw new Exception("byte "+i);
    }
    static void Short(Action<byte[]> oldWrite,Action<byte[]> newWrite,int size) {
        byte[] a=new byte[size],b=new byte[size];
        try {oldWrite(a); throw new Exception("baseline accepted");} catch(ArgumentException){}
        try {newWrite(b); throw new Exception("accepted");} catch(ArgumentException){}
        Equal(a,b);
    }
    public static void Test() {
        for(int size=28;size<32;size++) Short(a=>Before.Table(a,123),a=>After.Table(a,123),size);
        for(int size=10;size<14;size++) Short(a=>Before.Hollow(a,-1),a=>After.Hollow(a,-1),size);
        foreach(int count in new int[]{-1,0,1,Before.MaxRecords,Before.MaxRecords+1})
            Equal(Before.Audio(count),After.Audio(count));
        string[] names={"Kickable","Audio","Table","Circle","Hollow"};
        for(int p=0;p<5;p++) {
            foreach(uint bits in new uint[]{0,1,0x80000000,0xffffffff,0x7fffffff,0x7f800000,0xff800000,0x7fc01234,0x7f812345,0xff7fffff,0x7f7fffff,0xbf800000}) {
                int n=unchecked((int)bits);
                float x=BitConverter.Int32BitsToSingle(n);
                byte[] a=Before.Run(p,n,x,-x),b=After.Run(p,n,x,-x);
                Equal(a,b);
                byte[] other=After.Run(p,n,x,-x);
                other[0]^=255;
                Equal(a,b);
            }
            long oldBytes=Measure(Before.Run,p),newBytes=Measure(After.Run,p);
            Console.WriteLine("{0}: {1} -> {2}",names[p],oldBytes,newBytes);
            if(oldBytes<=newBytes) throw new Exception("no savings");
        }
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[CheckWave4]::Test()

