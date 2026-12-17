# PowerShell 7. Compile isolated encoder bodies, not Unity or the entire plugin.
$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
Set-Location (Join-Path $PSScriptRoot '..')
function Slice([string]$s, [string]$start, [string]$end) {
    $i = $s.IndexOf($start)
    if ($i -lt 0) { throw "Missing $start" }
    $j = $s.IndexOf($end, $i)
    if ($j -lt 0) { throw "Missing $end" }
    $s.Substring($i, $j-$i)
}
function Source($version) {
    $a = foreach ($name in 'BossDeathView','BossMusicWire','RoomLightingWire','EnemyKillProgress') {
        $p = "src/EtgMultiplayer$name.cs"
        if ($version -eq 'Old') {
            $lines = git show "232b292c:$p"
            if ($LASTEXITCODE) { throw $p }
            $lines -join [Environment]::NewLine
        } else {
            $s = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $p)
            if ($s.Contains('BitConverter.GetBytes(')) { throw $p }
            $s
        }
    }
    $music = Slice $a[1] 'public static class BossMusicWire' 'public static string ReadName'
    $lighting = Slice $a[2] 'public static class RoomLightingWire' 'public sealed class RoomLightingStream'
    $death = Slice $a[0] 'byte[] packet = new byte[BossDeathViewWire.Size]' 'if (BossDeathViewWire.Valid'
    $kill = Slice $a[3] 'byte[] packet = new byte[20]' 'recipients.Add('
    $helpers = ''
    if ($version -eq 'New') {
        foreach ($i in 0,3) {
            $helpers += [regex]::Match($a[$i], '(?ms)^\s*\[System.Runtime.InteropServices.StructLayout.*?^        \}').Value
        }
    }
    @"
namespace $version {
$music }
$lighting
public static class Plugin {
    $helpers
    const uint Magic = WireProtocol.Magic;
    const byte ProtocolRevision = 255, MsgEnemyKillProgress = 17;
    static class BossDeathViewWire { public const int Size=48, MsgBossDeathView=12, Active=1, Locked=2; }
    struct Color32 { public byte r,g,b,a; }
    struct Vector3 { public float x,y; }
    static float NormalizeHostZoom(float x) { return x; }
    public static byte[] Death(uint bossDeathViewSequence,int id,int x,int y,float v) {
        var retirement = new { room=new { x,y }, viewEnded=id==0 };
        bool locked=x<0;
        var camera=new { transform=new { position=new Vector3{x=v,y=-v} }, OverrideZoomScale=v, CurrentZoomScale=1f };
        var pixelator=new { fade=v, FadeColor=new Color32{r=1,g=2,b=3,a=255} };
        $death
        return packet;
    }
    public static byte[] Kill(uint eventId,uint binding,int stat) {
        var peer=new { originBinding=binding };
        $kill
        return packet;
    }
}
}
"@
}
$code = @"
using System;
using System.Text;
static class WireProtocol { public const uint Magic=0x8abc1234u; }
$(Source Old)
$(Source New)
"@
$code += @'
public static class W2 {
    static void Equal(byte[] a,byte[] b) {
        if(a==null || b==null) { if(a!=b) throw new Exception("null"); return; }
        if(a.Length!=b.Length) throw new Exception("length");
        for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) throw new Exception("offset "+i);
    }
    static void Check(Func<byte[]> old,Func<byte[]> current) {
        byte[] a=old(), b=current();
        Equal(a,b);
        if(b!=null) {
            byte[] c=current();
            b[0]^=255;
            Equal(a,c);
        }
    }
    static long Measure(Func<byte[]> f) {
        for(int i=0;i<1000;i++) GC.KeepAlive(f());
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<10000;i++) GC.KeepAlive(f());
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    static void Bench(string label,Func<byte[]> old,Func<byte[]> current) {
        Check(old,current);
        long a=Measure(old), b=Measure(current);
        Console.WriteLine("{0} x10000: {1} -> {2} B",label,a,b);
        if(b>=a) throw new Exception(label);
    }
    public static void Run() {
        foreach(int x in new int[]{int.MinValue,-10001,-1,0,1,10000,10001,65535,int.MaxValue}) {
            uint u=unchecked((uint)x);
            ushort id=unchecked((ushort)x);
            Check(()=>Old.Plugin.Kill(u,~u,x),()=>New.Plugin.Kill(u,~u,x));
            foreach(float v in new float[]{0f,-0f,-1f,float.MaxValue,float.MinValue,float.NaN,
                BitConverter.Int32BitsToSingle(0x7fc12345),float.PositiveInfinity,float.NegativeInfinity}) {
                Check(()=>Old.Plugin.Death(u,id,x,~x,v),()=>New.Plugin.Death(u,id,x,~x,v));
                float[] z={v,128,64,8,16,16,16,16};
                Check(()=>Old.RoomLightingWire.Encode(255,u,x,0,7,z),()=>New.RoomLightingWire.Encode(255,u,x,0,7,z));
            }
            foreach(string n in new string[]{null,"","音乐",new string('a',64),new string('b',65)}) {
                byte state=(byte)(n==null?0:1);
                Check(()=>Old.BossMusicWire.Build(state,u,id,x,~x,n,255,true,true),
                      ()=>New.BossMusicWire.Build(state,u,id,x,~x,n,255,true,true));
            }
        }
        foreach(float[] z in new float[][]{null,new float[7],new float[9]})
            Check(()=>Old.RoomLightingWire.Encode(255,1,0,0,1,z),()=>New.RoomLightingWire.Encode(255,1,0,0,1,z));
        float[] values=new float[8];
        Bench("Death",()=>Old.Plugin.Death(1,2,3,4,5),()=>New.Plugin.Death(1,2,3,4,5));
        Bench("Music",()=>Old.BossMusicWire.Build(1,1,2,3,4,"abc",255),()=>New.BossMusicWire.Build(1,1,2,3,4,"abc",255));
        Bench("Lighting",()=>Old.RoomLightingWire.Encode(255,1,2,3,1,values),()=>New.RoomLightingWire.Encode(255,1,2,3,1,values));
        Bench("Kill",()=>Old.Plugin.Kill(1,2,3),()=>New.Plugin.Kill(1,2,3));
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[W2]::Run()
