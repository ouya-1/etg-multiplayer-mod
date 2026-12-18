# PowerShell 7. Compile isolated encoder bodies, not Unity or the entire plugin.
$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
Set-Location (Join-Path $PSScriptRoot '../../..')
function Slice([string]$s, [string]$start, [string]$end) {
    $i = $s.IndexOf($start)
    if ($i -lt 0) { throw "Missing $start" }
    $j = $s.IndexOf($end, $i)
    if ($j -lt 0) { throw "Missing $end" }
    $s.Substring($i, $j-$i)
}
function Member([string]$s, [string]$pattern) {
    $m = [regex]::Matches($s, "(?ms)^        $pattern")
    if ($m.Count -ne 1) { throw "Expected one death-view member: $pattern" }
    $m[0].Value
}
function Source($version) {
    $a = foreach ($name in 'BossDeathView','BossMusicWire','RoomLightingWire','EnemyKillProgress','BossDeathViewWire') {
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
    $schema = Slice $a[4] 'public static class BossDeathViewWire' 'public sealed class BossDeathViewStream'
    $kill = Slice $a[3] 'byte[] packet = new byte[20]' 'recipients.Add('
    $killHelper = $port = $playback = ''
    if ($version -eq 'Old') {
        $dispatch = Member $a[0] 'private void BroadcastBossDeathView\(.*?^        }'
    } else {
        if ($a[0] -notmatch 'internal static class BossDeathViewPlayback\b') { throw 'boss death view owner' }
        $killHelper = Member $a[3] '\[System\.Runtime\.InteropServices\.StructLayout[^\n]*\n        private struct EnemyKillProgressBytes\b.*?^        }'
        $bits = Member $a[0] '\[System\.Runtime\.InteropServices\.StructLayout[^\n]*\n        private struct BossDeathViewBytes\b.*?^        }'
        $next = Member $a[0] 'internal static uint NextSequence\(.*?^        }'
        $broadcast = Member $a[0] 'internal static void Broadcast\(.*?^        }'
        $playback = "internal static class BossDeathViewPlayback { $bits $next $broadcast }"
        $hostSource = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerBossAssembly.cs')
        $dispatch = Member $hostSource 'private void BroadcastBossDeathView\(.*?^        }'
        $portSource = Slice $hostSource 'internal struct BossDeathViewPort' 'private void BeginBossDeathView'
        $members = foreach ($pattern in 'private readonly EtgMultiplayerPlugin owner;', 'internal BossDeathViewPort\([^\r\n]+',
            'internal const uint Magic = [^;]+;', 'internal const byte Revision = [^;]+;', 'internal uint NextSequence\(\)[^\r\n]+',
            'internal void Broadcast\(byte\[\] packet\)[^\r\n]+', 'internal float NormalizeHostZoom\(float value\)[^\r\n]+') {
            Member $portSource "    $pattern"
        }
        $port = "internal struct BossDeathViewPort { $($members -join [Environment]::NewLine) }"
        if (($dispatch + $port).Contains('BitConverter.GetBytes(')) { throw 'boss death view forwarder allocation' }
    }
    @"
namespace $version {
$music }
$lighting
namespace Schema {
$schema
}
static class BossDeathViewWire {
    internal const byte MsgBossDeathView=Schema.BossDeathViewWire.MsgBossDeathView, Active=Schema.BossDeathViewWire.Active, Locked=Schema.BossDeathViewWire.Locked;
    internal const int Size=Schema.BossDeathViewWire.Size;
    internal static byte[] observed;
    internal static bool Valid(byte[] packet,byte revision) {
        // Observe bytes even for invalid inputs, without forcing admission or delivery.
        observed=packet;
        return Schema.BossDeathViewWire.Valid(packet,revision);
    }
}
$playback
sealed class EtgMultiplayerPlugin {
    const uint Magic=WireProtocol.Magic;
    const byte ProtocolRevision=255;
    uint bossDeathViewSequence;
    byte[] published;
    void BroadcastWorldPacket(byte[] packet) { published=packet; }
    float NormalizeHostZoom(float value) { return value; }
    $port
    $dispatch
    internal static readonly EtgMultiplayerPlugin host=new EtgMultiplayerPlugin();
    internal bool Published { get { return published!=null; } }
    internal byte[] EncodeDeath(uint sequence,int id,int x,int y,float v) {
        BossChildrenRetirement retirement=DeathScene.Set(id,x,y,v);
        bossDeathViewSequence=sequence; published=null; BossDeathViewWire.observed=null;
        BroadcastBossDeathView(id,retirement);
        byte[] packet=BossDeathViewWire.observed;
        if(packet==null || !Object.ReferenceEquals(published, Schema.BossDeathViewWire.Valid(packet,ProtocolRevision) ? packet : null))
            throw new Exception("death encoder or publish dispatch");
        return packet;
    }
}
public static class Plugin {
    $killHelper
    const uint Magic = WireProtocol.Magic;
    const byte ProtocolRevision = 255, MsgEnemyKillProgress = 17;
    public static byte[] Death(uint sequence,int id,int x,int y,float v) {
        return EtgMultiplayerPlugin.host.EncodeDeath(sequence,id,x,y,v);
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
// Reuse identical scene inputs on both sides so the benchmark measures encoders, not fixture objects.
struct Vector3 { public float x,y; }
struct IntVector2 { public int x,y; }
struct Color32 { public byte r,g,b,a; }
sealed class Transform { public Vector3 position; }
sealed class CameraController { public readonly Transform transform=new Transform(); public float OverrideZoomScale, CurrentZoomScale=1f; }
enum PlayerInputState { Normal, NoInput }
sealed class Player { public PlayerInputState CurrentInputState; }
sealed class GameManager {
    public static readonly GameManager Instance=new GameManager();
    public readonly CameraController MainCameraController=new CameraController();
    public readonly Player PrimaryPlayer=new Player();
}
sealed class Pixelator {
    public static readonly Pixelator Instance=new Pixelator();
    public static bool HasInstance { get { return Instance!=null; } }
    public float fade;
    public Color32 FadeColor=new Color32{r=1,g=2,b=3,a=255};
}
sealed class BossPresentationLifetime { public bool Ended { get; set; } }
sealed class BossChildrenRetirement {
    public readonly BossPresentationLifetime lifetime=new BossPresentationLifetime();
    public bool viewEnded; public IntVector2 room;
}
static class DeathScene {
    static readonly BossChildrenRetirement retirement=new BossChildrenRetirement();
    internal static BossChildrenRetirement Set(int id,int x,int y,float v) {
        GameManager gm=GameManager.Instance;
        gm.PrimaryPlayer.CurrentInputState=x<0 ? PlayerInputState.NoInput : PlayerInputState.Normal;
        gm.MainCameraController.transform.position=new Vector3{x=v,y=-v};
        gm.MainCameraController.OverrideZoomScale=v; Pixelator.Instance.fade=v;
        retirement.viewEnded=id==0; retirement.room=new IntVector2{x=x,y=y};
        return retirement;
    }
}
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
        Check(()=>Old.Plugin.Death(4,2,3,4,.5f),()=>New.Plugin.Death(4,2,3,4,.5f));
        if(!Old.EtgMultiplayerPlugin.host.Published || !New.EtgMultiplayerPlugin.host.Published) throw new Exception("valid death not published");
        Check(()=>Old.Plugin.Death(4,2,3,4,float.NaN),()=>New.Plugin.Death(4,2,3,4,float.NaN));
        if(Old.EtgMultiplayerPlugin.host.Published || New.EtgMultiplayerPlugin.host.Published) throw new Exception("invalid death published");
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
