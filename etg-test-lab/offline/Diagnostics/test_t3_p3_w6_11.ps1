#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp

$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$parse = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Tree([string]$path) {
    $tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $path)), $parse)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "C# 5 syntax: $path" }
    $tree.GetRoot().Members[0]
}
function Pick($members, [string]$name) {
    $hits = @($members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    })
    if ($hits.Count -ne 1) { throw "Expected one $name; found $($hits.Count)" }
    $hits[0].ToString()
}
$domain = Tree 'Gameplay/Combat/EtgMultiplayerRatTrapdoorState.cs'
if ($domain.Name.ToString() -cne 'EtgMultiplayer' -or $domain.Members.Count -ne 1 -or
    $domain.Members[0].Identifier.ValueText -cne 'RatTrapdoorState' -or
    $domain.Members[0].Modifiers.ToString() -cne 'internal static') { throw 'Expected standalone static domain, no plugin partial' }
$view = (Tree 'World/EtgMultiplayerEnvironmentReplayViews.cs').Members[0].Members
$trapTypes = (Tree 'Gameplay/Combat/EtgMultiplayerRatTrapdoor.cs').Members
$trap = ($trapTypes | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }).Members
$wire = (Tree 'Networking/EtgMultiplayerRatTrapdoorWire.cs').Members
$production = @(
    $domain.Members[0].ToString()
    $wire | ForEach-Object { $_.ToString() }
    (Pick $trapTypes 'RatTrapdoorBlankContextCore')
    'public partial class EtgMultiplayerPlugin {'
    foreach ($n in 'RatTrapdoorBinding','RatTrapdoorMirror','ratTrapdoors','ratTrapdoorMirrors','ratTrapdoorReplay',
        'ratTrapdoorBlankContext','RatBlendColors','RatBlendTexture','RatUpdateDust','RatCreatedRoom',
        'RatHasCreatedRoom','SendRatTrapdoorRequest','BindRatTrapdoor') { Pick $trap $n }
    foreach ($n in 'RatTrapdoorPackets','TickRatTrapdoors','ClearRatTrapdoors','HandleRatTrapdoorState') { Pick $view $n }
    '}'
) -join [Environment]::NewLine

# Compile intact wire, domain, private bindings, and host adapters. Only native game,
# clock, identity/transaction allocation and transport endpoints are test doubles.
$stub = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Dungeonator;
using UnityEngine;
namespace Dungeonator {
    public class RoomHandler { public Area area=new Area(); }
    public class Area { public Cell basePosition=new Cell(); }
    public class Cell { public int x,y; }
}
namespace UnityEngine {
    public struct Color { public float r,g,b,a; public Color(float r,float g,float b,float a) {this.r=r;this.g=g;this.b=b;this.a=a;} }
    public class Texture2D { public int Sets,Applies; public void SetPixels(Color[] c){Sets++;} public void Apply(){Applies++;} }
    public static class Mathf { public static float Clamp01(float f){return Math.Min(1,Math.Max(0,f));} public static int RoundToInt(float f){return (int)Math.Round(f);} }
    public static class Time { public static float unscaledTime; }
}
namespace EtgMultiplayer {
    static class AccessTools {
        public static FieldInfo Field(Type t,string n){return t.GetField(n);}
        public static MethodInfo Method(Type t,string n){return t.GetMethod(n);}
    }
    class WireProtocol {internal const uint Magic=12345;}
    struct PacketSlice {
        readonly byte[] b; internal PacketSlice(byte[] data){b=data;} internal int Length {get{return b.Length;}}
        internal byte this[int i] {get{return b[i];}} internal uint ReadUInt32(int i){return BitConverter.ToUInt32(b,i);}
        internal int ReadInt32(int i){return BitConverter.ToInt32(b,i);} internal ushort ReadUInt16(int i){return BitConverter.ToUInt16(b,i);}
        internal float ReadSingle(int i){return BitConverter.ToSingle(b,i);}
    }
    public class PlayerController {public RoomHandler CurrentRoom;}
    public class Position {public float x,y; public RoomHandler GetAbsoluteRoom(){return null;}}
    public class Transform {public Position position=new Position();}
    public class LockState {public bool Suppress=true;}
    public class Material {public float Last; public string Key; public void SetFloat(string s,float f){Key=s;Last=f;}}
    public class Minimap {public static Minimap Instance=new Minimap(); public int Calls; public void RegisterRoomIcon(RoomHandler r,object o){Calls++;}}
    public class ResourcefulRatMinesHiddenTrapdoor {
        public int Id,Opens,Dust; public Action OnOpen; public object MinimapIcon;
        public readonly Transform transform=new Transform(); public LockState Lock=new LockState();
        public Color[] m_blendTexColors=new Color[4096]; public Texture2D m_blendTex=new Texture2D();
        public RoomHandler m_createdRoom; public bool m_hasCreatedRoom; public float RevealPercentage;
        public Material BlendMaterial=new Material(),LockBlendMaterial=new Material();
        public void UpdatePlayerDustups(){Dust++;}
        public void Open(){Opens++;if(OnOpen!=null)OnOpen();m_hasCreatedRoom=true;}
        public void OnBlank(){}
    }
'@
$probe = @'
public partial class EtgMultiplayerPlugin {
    const byte ProtocolRevision=255; byte mySlot=2; uint txn; bool IsClient;
    readonly List<byte[]> log=new List<byte[]>();
    int EnvironmentId(byte kind,ResourcefulRatMinesHiddenTrapdoor d){return d.Id;}
    uint ResolveEnvironmentTransaction(){return ++txn;}
    bool BroadcastWorldPacket(byte[] p){log.Add(p);return true;}
    void DispatchEnvironmentRequest(byte[] p,int id,uint sequence){log.Add(p);}
    static int checks;
    static void Check(bool ok,string what){if(!ok) throw new Exception(what); checks++;}
    static ResourcefulRatMinesHiddenTrapdoor Door(int id){
        var d=new ResourcefulRatMinesHiddenTrapdoor(); d.Id=id; d.transform.position.x=5f;d.transform.position.y=6f;return d;
    }
    static RatTrapdoorMessage Chunk(uint seq,byte c,byte first) {
        var m=new RatTrapdoorMessage{Id=7,Sequence=seq,Chunk=c,Operation=RatTrapdoorWire.State,Pixels=new byte[512]};
        m.Pixels[0]=first;return m;
    }
    public static int Run(){
        var h=new EtgMultiplayerPlugin(); var d=Door(7); var b=h.BindRatTrapdoor(d);
        d.m_blendTexColors[300]=new Color(.5f,.25f,0,0); Time.unscaledTime=1; h.TickRatTrapdoors(0);
        Check(h.log.Count==3 && h.log[0][26]==1 && h.log[1][26]==0 && h.log[2][26]==2,"dirty first; snapshot skips dirty chunk without counting it");
        foreach(byte[] p in h.log) Check(p.Length==552 && p[4]==0x7D && RatTrapdoorWire.Valid(p,255) && BitConverter.ToUInt32(p,12)==1,"valid independent wire states");
        Check(h.log[0][40+88]==128 && h.log[0][41+88]==64 && !b.MaskChanged && b.SnapshotCursor==3,"quantize two channels at chunk-local offset");
        h.TickRatTrapdoors(100);Check(h.log.Count==3 && b.SnapshotCursor==3,"dt does not bypass deadline");
        for(int next=3; next<16; next+=2) {
            int before=h.log.Count;Time.unscaledTime+=.2f;h.TickRatTrapdoors(0);
            Check(h.log.Count-before==Math.Min(2,16-next) && h.log[before][26]==next && h.log[h.log.Count-1][26]==Math.Min(15,next+1),"two-chunk budget");
        }
        Check(b.SnapshotCursor==-1 && b.SnapshotAt==Time.unscaledTime+3f,"snapshot reset after chunk 15");
        h.log.Clear(); Time.unscaledTime=b.SnapshotAt-.2f;h.TickRatTrapdoors(0);Check(h.log.Count==0,"no early periodic send");
        Time.unscaledTime=b.SnapshotAt;d.RevealPercentage=1;d.Lock.Suppress=false; d.m_createdRoom=new RoomHandler();
        d.m_createdRoom.area.basePosition.x=9;d.m_createdRoom.area.basePosition.y=6;b.State.Sequence=uint.MaxValue;
        h.TickRatTrapdoors(0);var open=RatTrapdoorWire.Read(h.log[0]);
        Check(h.log.Count==1 && open.Sequence==1 && open.Flags==3 && open.Chunk==0 && open.TargetX==9 && open.TargetY==6 && open.Reveal==1f,"wrap skips zero; full reveal does not duplicate dirty chunk zero");
        Time.unscaledTime=b.SnapshotAt;h.TickRatTrapdoors(0);Check(h.log.Count==2 && h.log[1][26]==0 && b.SnapshotCursor==-1,"revealed periodic snapshot only sends chunk zero");

        var c=new EtgMultiplayerPlugin();c.IsClient=true;var cd=Door(7);var cb=c.BindRatTrapdoor(cd);
        var first=Chunk(uint.MaxValue,1,12);c.HandleRatTrapdoorState(first);var mirror=c.ratTrapdoorMirrors[7];
        c.HandleRatTrapdoorState(Chunk(uint.MaxValue,1,28));c.HandleRatTrapdoorState(Chunk(uint.MaxValue-1,1,29));
        Check(mirror.State==first && mirror.Pixels[512]==12 && mirror.MaskChanged,"duplicate and stale chunks rejected");
        c.HandleRatTrapdoorState(Chunk(uint.MaxValue-1,0,11));
        Check(mirror.State==first && mirror.Pixels[0]==11,"older metadata can still supply unseen chunk");
        c.HandleRatTrapdoorState(open);cd.OnOpen=delegate{Check(c.ratTrapdoorReplay==open && !cd.Lock.Suppress && cd.Dust==1,"replay scope covers native Open after visuals");};
        cb.SendAt=Time.unscaledTime+10;c.TickRatTrapdoors(0);
        Check(cd.Opens==1 && cb.AppliedSequence==1 && c.ratTrapdoorReplay==null && !mirror.MaskChanged && cd.m_blendTex.Applies==1 && cd.m_blendTex.Sets==1 && cd.m_blendTexColors[256].r==12/255f,"wrapped update applies before send gate");
        Check(cd.BlendMaterial.Last==1 && cd.LockBlendMaterial.Key=="_BlendMin" && Minimap.Instance.Calls==1,"reveal materials and minimap");
        c.TickRatTrapdoors(0);Check(cd.m_blendTex.Applies==1 && cd.Opens==1 && cd.Dust==1,"unchanged client quiet");
        var late=Chunk(1,1,99);c.HandleRatTrapdoorState(late);Check(mirror.State==open && mirror.MaskChanged,"same sequence independent chunks");
        c.TickRatTrapdoors(0);Check(cd.m_blendTex.Applies==2 && !mirror.MaskChanged && cd.Dust==1,"new dirty chunk, same reveal");
        var fails=Chunk(2,0,0);fails.Flags=3;fails.Reveal=1;c.HandleRatTrapdoorState(fails);
        cd.m_hasCreatedRoom=false;var marker=new Exception();cd.OnOpen=delegate{throw marker;};
        bool caught=false;try{c.TickRatTrapdoors(0);}catch(Exception error){caught=Object.ReferenceEquals(marker,error);}
        Check(caught && c.ratTrapdoorReplay==null && cb.AppliedSequence==1,"Open throw resets replay and does not acknowledge application");
        cd.OnOpen=null;c.TickRatTrapdoors(0);Check(cb.AppliedSequence==2 && cd.Opens==3,"retry after failed Open");

        for(int i=0;i<129;i++)cb.Digs.Add(i,i+1);cb.Digs.Add(150,0);cb.Digs.Add(151,-1);
        cb.GoopPending=true;cb.PendingGoop[3]=16;Time.unscaledTime=cb.SendAt;c.TickRatTrapdoors(0);
        Check(c.log.Count==3 && c.log[0].Length==1064 && c.log[1].Length==48 && c.log[2].Length==72,"128 + 1 digs, then goop");
        for(int i=0;i<3;i++)Check(RatTrapdoorWire.Valid(c.log[i],255) && c.log[i][5]==2 && BitConverter.ToUInt32(c.log[i],12)==i+1 && BitConverter.ToInt32(c.log[i],8)==7,"private request adapter stamps slot, id and transaction");
        Check(c.log[2][43]==16 && cb.PendingGoop[3]==0 && !cb.GoopPending && cb.Digs.Count==0,"goop bytes serialized before clearing");
        bool[] seen=new bool[129];int found=0;
        for(int i=0;i<2;i++) foreach(var dig in RatTrapdoorWire.Read(c.log[i]).Digs) {
            Check(dig.Pixel<129 && !seen[dig.Pixel] && dig.Radius==10 && dig.Amount==dig.Pixel+1,"distinct expected pixel, radius and amount");
            seen[dig.Pixel]=true;found++;
        }
        Check(found==129,"zero and negative amounts excluded, no positive dig lost");
        // Exercise the due (not gate-skipped) client path with a binding and idle queues.
        var idle=new EtgMultiplayerPlugin();idle.IsClient=true;idle.BindRatTrapdoor(Door(8));
        for(int i=0;i<8192;i++){Time.unscaledTime+=1;idle.TickRatTrapdoors(0);}
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<65536;i++){Time.unscaledTime+=1;idle.TickRatTrapdoors(0);}
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(bytes==0 && idle.log.Count==0,"idle due ticks allocate nothing and do not send");
        c.ClearRatTrapdoors();Check(c.ratTrapdoorMirrors.Count==0 && c.ratTrapdoors.Count==0 && h.ratTrapdoors.Count==1,"cleanup instance isolation");
        return checks;
    }
}}
'@
Add-Type -TypeDefinition ($stub + [Environment]::NewLine + $production + [Environment]::NewLine + $probe) -CompilerOptions '/langversion:5','/nowarn:0649'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P3-W6-11 checks=$count; production domain, private bindings, adapters and wire; 65536 due idle client ticks=0 B; C#5 in-memory / native stubs"
