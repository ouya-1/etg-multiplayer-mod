#requires -Version 7
# No game, sockets or output files: compare the baseline and the real extracted adapter/helper
# against the same observable particle sink, wire table and deterministic player inputs.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$base = 'af12e68697c6'
$meters = 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerMeters.cs'
$health = 'src/Gameplay/ItemsAndOther/Items/EtgMultiplayerHealthEffects.cs'
$wire = [IO.File]::ReadAllText((Join-Path $root 'src/Networking/EtgMultiplayerMeterWire.cs'))
$old = & git --no-lazy-fetch --no-optional-locks -C $root show ($base + ':' + $meters)
if ($LASTEXITCODE) { throw "Missing meter baseline $base" }
$old = $old -join [Environment]::NewLine

Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($dll in Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' -File) {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($dll.FullName)
})
function Tree([string]$source) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse)
}
function Compile([string[]]$sources) {
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($s in $sources) { Tree $s })
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('DynamicallyLinkedLibrary')
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(('Meter_' + [guid]::NewGuid().ToString('N')), $trees, $refs, $options)
    $ms = [IO.MemoryStream]::new()
    try {
        $result = $comp.Emit($ms)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        [Reflection.Assembly]::Load($ms.ToArray())
    } finally { $ms.Dispose() }
}
$domain = [IO.File]::ReadAllText((Join-Path $root $meters))
$unit = (Tree $domain).GetRoot()
$ns = $unit.Members[0]
if ($ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1 -or
    $ns.Members[0].Modifiers.ToString() -cne 'internal static' -or $ns.Members[0].Identifier.Text -cne 'PlayerMeterPresentation' -or
    $ns.DescendantTokens().ValueText -ccontains 'PlayerVitals') { throw 'Meter domain leaked the plugin partial or private vitals' }

$unit = (Tree ([IO.File]::ReadAllText((Join-Path $root $health)))).GetRoot()
$owner = @($unit.Members[0].Members.Where({$_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'}))
if ($owner.Count -ne 1) { throw 'HealthEffects meter adapter owner' }
# Keep production member source, signatures and restricted using context. No rewrites of their bodies.
$names = 'meterTable MetersTailState metersTailState meterSparks meterLastBits meterReads meterBursts CollectLocalMeterBits NotePlayerMeters TickMeterPresentation TryGetMeterBody MeterSlotVisible MeterFireEffect ResetMeterSession DescribeMeterAuthority MeterDiagnosticState MeterAuthorityForTest MeterBitForTest'.Split(' ')
$members = foreach ($m in $owner[0].Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $ids = $m.Declaration.Variables.Identifier.ValueText }
    else { $ids = $m.Identifier.ValueText }
    if (@($ids | Where-Object { $names -ccontains $_ }).Count) { $m.ToString() }
}
$binding = ($unit.Usings.ToString() + [Environment]::NewLine + 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    [Environment]::NewLine + ($members -join [Environment]::NewLine) + [Environment]::NewLine + '}}')

$native = @'
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
namespace HarmonyLib { }
namespace UnityEngine
{
    public struct Vector2 {
        public float x, y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 operator +(Vector2 a,Vector2 b) { return new Vector2(a.x+b.x,a.y+b.y); }
        public static Vector2 operator -(Vector2 a,Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
        public static Vector2 operator *(Vector2 a,float b) { return new Vector2(a.x*b,a.y*b); }
        public static Vector2 Min(Vector2 a,Vector2 b) { return new Vector2(Math.Min(a.x,b.x),Math.Min(a.y,b.y)); }
    }
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x;this.y=y;this.z=z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 up { get { return new Vector3(0,1,0); } }
        public static explicit operator Vector2(Vector3 v) { return new Vector2(v.x,v.y); }
    }
    public class Transform {
        public int reads;
        public Vector3 location;
        public Vector3 position { get { ++reads; return location; } }
    }
    public class GameObject { public readonly Transform transform=new Transform(); }
    public static class Mathf {
        public static int FloorToInt(float n) { return (int)Math.Floor(n); }
        public static int RoundToInt(float n) { return (int)Math.Round(n,MidpointRounding.ToEven); }
        public static float Min(float a,float b) { return Math.Min(a,b); }
        public static int ParamCalls;
        public static float Min(params float[] v) { ParamCalls++; float a=v[0]; for(int i=1;i<v.Length;i++)a=Math.Min(a,v[i]); return a; }
    }
}
public class GameManager {
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
    public class OptionsData { public int ShaderQuality; }
    public static OptionsData opts;
    public static bool throwOptions;
    public static int optionReads;
    public static OptionsData Options { get { ++optionReads; if(throwOptions)throw new Exception(); return opts; } }
}
public class PlayerController {
    public bool IsOnFire, IsStealthed, failPoison, failItems;
    public float CurrentFireMeterValue, poison, CurrentCurseMeterValue, CurrentStoneGunTimer;
    public float CurrentPoisonMeterValue { get { if(failPoison)throw new Exception(); return poison; } }
    public List<object> items;
    public List<object> passiveItems { get { if(failItems)throw new Exception(); return items; } }
}
public class RagePassiveItem { private bool m_isRaged; public RagePassiveItem(bool v){m_isRaged=v;} }
public class GameActorEffect { }
public class GameActorFireEffect:GameActorEffect { public int flameNumPerSquareUnit; public bool IsGreenFire; }
public static class GlobalSparksDoer {
    public enum SparksType { EMBERS_SWIRLING, STRAIGHT_UP_FIRE, STRAIGHT_UP_GREEN_FIRE, BLACK_PHANTOM_SMOKE }
    public struct Burst {
        public int count; public Vector2 lo,hi; public Vector3 dir; public float speed,life; public SparksType type;
    }
    public static readonly List<Burst> Calls = new List<Burst>();
    public static readonly List<string> Trace = new List<string>();
    public static Action<SparksType> after;
    public static bool fail;
    public static void DoRandomParticleBurst(int count,Vector2 lo,Vector2 hi,Vector3 dir,float speed,float life,
        object a,object b,object c,SparksType type) {
        if(a!=null||b!=null||c!=null)throw new ArgumentException("particle optional args");
        Calls.Add(new Burst {count=count,lo=lo,hi=hi,dir=dir,speed=speed,life=life,type=type});
        Trace.Add(string.Format(CultureInfo.InvariantCulture,"{0}:{1}:{2:R},{3:R}:{4:R},{5:R}:{6:R},{7:R},{8:R}:{9:R},{10:R}:{11}",
            type,count,lo.x,lo.y,hi.x,hi.y,dir.x,dir.y,dir.z,speed,life,fail));
        if(fail)throw new Exception();
        if(after!=null)after(type);
    }
}
'@

$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Kind = GlobalSparksDoer.SparksType;
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers=3;
        private bool sessionStarted;
        private readonly Dictionary<int,GameObject> ghosts=new Dictionary<int,GameObject>();
        private sealed class PlayerVitals { public Vector2 hitboxOffset,hitboxSize; }
        private readonly Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
        internal sealed class Peer { public bool remoteStealthed; }
        private readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        private sealed class RemotePresentation { public bool visible; }
        private readonly Dictionary<int,RemotePresentation> views=new Dictionary<int,RemotePresentation>();
        private int viewReads,fireReads;
        private bool failLookup;
        private GameActorEffect fire;
        private RemotePresentation PresentationFor(int slot) {
            ++viewReads;
            RemotePresentation view;
            if(!views.TryGetValue(slot,out view))views.Add(slot,view=new RemotePresentation());
            return view;
        }
        private GameActorEffect StatusEffectFor(string id) {
            ++fireReads;
            if(id!="fire" || failLookup)throw new Exception();
            return fire;
        }

        private static int checks;
        private static void Check(bool ok,string why) { if(!ok)throw new Exception(why); ++checks; }
        private static bool Near(float a,float b) { return Math.Abs(a-b)<0.00002f; }
        private static EtgMultiplayerPlugin Scene(byte bits,int quality) {
            var p=new EtgMultiplayerPlugin(); p.sessionStarted=true;
            GameManager.opts=new GameManager.OptionsData {ShaderQuality=quality}; GameManager.throwOptions=false;
            GameManager.optionReads=0; GlobalSparksDoer.Calls.Clear(); GlobalSparksDoer.after=null; GlobalSparksDoer.fail=false;
            p.ghosts[1]=new GameObject(); p.ghosts[1].transform.location=new Vector3(10,20,3);
            p.playerVitals[1]=new PlayerVitals {hitboxOffset=new Vector2(0.5f,-1),hitboxSize=new Vector2(4,2)};
            p.views[1]=new RemotePresentation {visible=true}; p.fire=new GameActorFireEffect {flameNumPerSquareUnit=2};
            p.NotePlayerMeters(1,bits);
            return p;
        }
        private static byte[] Packet(byte raw) {
            var packet=new byte[12]; packet[10]=0x1e; packet[11]=raw; return packet;
        }
        private static void Burst(int i,Kind kind,int count,float x0,float y0,float x1,float y1,
            float dx,float dy,float speed,float life) {
            var b=GlobalSparksDoer.Calls[i];
            Check(b.type==kind&&b.count==count,"burst kind/count");
            Check(Near(b.lo.x,x0)&&Near(b.lo.y,y0)&&Near(b.hi.x,x1)&&Near(b.hi.y,y1),"burst hitbox bounds");
            Check(b.dir.x==dx&&b.dir.y==dy&&b.dir.z==0&&b.speed==speed&&b.life==life,"burst parameters");
        }
        private static void SampleCases() {
            var p=new EtgMultiplayerPlugin(); var other=new EtgMultiplayerPlugin();
            GameManager.Instance=null;
            Check(p.CollectLocalMeterBits()==0&&p.metersTailState.meterCollectFailed==1,"absent manager");
            var gm=new GameManager(); GameManager.Instance=gm;
            Check(p.CollectLocalMeterBits()==0&&p.metersTailState.meterCollectFailed==2,"absent player");
            var player=new PlayerController(); gm.PrimaryPlayer=player;
            for(int mask=0;mask<32;mask++) {
                player.IsOnFire=(mask&1)!=0; player.poison=(mask&2)!=0?0.01f:0;
                player.CurrentCurseMeterValue=(mask&4)!=0?0.01f:-1; player.CurrentStoneGunTimer=(mask&8)!=0?0.01f:0;
                player.items=new List<object>{null,new object(),new RagePassiveItem(false),new RagePassiveItem((mask&16)!=0)};
                player.IsStealthed=true;
                Check(p.CollectLocalMeterBits()==mask&&p.meterLastBits==mask&&p.meterReads==mask+1,"five independent bits; no stealth bit");
            }
            player.failPoison=true;
            Check(p.CollectLocalMeterBits()==31&&p.meterReads==32&&p.metersTailState.meterCollectFailed==3,"failed read retains last sample");
            Check(other.CollectLocalMeterBits()==0&&other.metersTailState.meterCollectFailed==1,"sample ownership is per plugin");
            player.failPoison=false; player.IsOnFire=false; player.CurrentFireMeterValue=0.01f; player.failItems=true;
            Check(p.CollectLocalMeterBits()==15&&p.metersTailState.meterCollectFailed==3,"rage lookup failure does not discard other bits");
            player.failItems=false; player.items=null; player.CurrentFireMeterValue=0;
            Check(p.CollectLocalMeterBits()==14,"fire meter returns to zero; null inventory");
            gm.PrimaryPlayer=null; Check(p.CollectLocalMeterBits()==14&&p.meterReads==34,"missing player retains sampled bits");
            Check(p.meterTable.Count==0&&other.meterLastBits==0,"sampling does not publish");
            GlobalSparksDoer.Trace.Add(p.DescribeMeterAuthority());
        }
        private static void TableCases() {
            var p=new EtgMultiplayerPlugin();
            Check(p.MeterAuthorityForTest(3,null)==""&&p.MeterAuthorityForTest(-1,new byte[11])==""&&
                p.meterTable.Count==0&&p.meterTable.Rejections==0,"short reports have no side effects");
            for(int pos=-2;pos<=8;pos++)Check(p.MeterBitForTest(pos)==(pos>=0&&pos<5),"bit API range");
            p.remotePlayers[0]=null; p.remotePlayers[1]=new Peer {remoteStealthed=true};
            p.remotePlayers[2]=new Peer {remoteStealthed=false}; p.remotePlayers[3]=new Peer {remoteStealthed=true};
            string text=p.MeterAuthorityForTest(0,Packet(0xe0));
            Check(p.meterTable.Has(0)&&p.meterTable.Revision==1&&p.meterTable.BitsFor(0)==0&&p.meterTable.Rejections==0,
                "reserved-only report still records slot");
            Check(text=="mt=[-----,-,-,-]:mtrev1:mtn1:mtrej0:upd1:read0:readFail0:burst0:vfxMissing0:slots0:frames0:stealthSlots2",
                "diagnostic wire spelling and stealth count");
            int expected=1, last=0;
            for(int i=0;i<256;i++) {
                byte known=(byte)(i&31); if(last!=known)++expected; last=known;
                p.MeterAuthorityForTest(0,Packet((byte)i));
                Check(p.meterTable.BitsFor(0)==known&&p.meterTable.Revision==expected&&p.metersTailState.meterUpdates==expected&&
                    p.meterTable.Rejections==0,"mask every raw byte; only transitions advance");
            }
            p.NotePlayerMeters(0,31); p.NotePlayerMeters(3,1); p.NotePlayerMeters(-1,0x1f);p.NotePlayerMeters(4,0x80);
            long faults; int stealth;
            Check(p.MeterDiagnosticState(out faults,out stealth)==expected+1&&faults==2&&stealth==2&&p.meterTable.Count==2,
                "only out-of-range slots rejected");
            Check(p.MeterAuthorityForTest()==p.DescribeMeterAuthority(),"parameterless public facade");
            GlobalSparksDoer.Trace.Add(p.DescribeMeterAuthority());
        }
        private static void GatingCases() {
            var p=Scene(17,2); p.metersTailState.meterSlotsScratch.Add(99);
            p.TickMeterPresentation(0f);p.TickMeterPresentation(-1f);p.sessionStarted=false;p.TickMeterPresentation(9f);
            Check(p.metersTailState.meterPresentFrames==0&&p.metersTailState.meterSlotsScratch[0]==99&&p.meterSparks.Count==0&&
                GameManager.optionReads==0,"no work for paused or inactive session");
            p.sessionStarted=true;p.views[1].visible=false;p.TickMeterPresentation(10f);
            Check(p.meterSparks.ContainsKey(1)&&p.meterSparks[1].embers==0&&p.meterSparks[1].flames==0&&p.meterSparks[1].rage==0&&
                p.viewReads==2&&p.fireReads==0&&p.ghosts[1].transform.reads==0&&GlobalSparksDoer.Calls.Count==0,"hidden slots do not accumulate");
            p.NotePlayerMeters(1,MeterWire.Poison);p.TickMeterPresentation(1f);
            Check(p.viewReads==2&&p.ghosts[1].transform.reads==0&&p.metersTailState.meterPresentSlots==2,"non-emitting bits still count present slot");
            var g=p.ghosts[1]; var v=p.playerVitals[1];
            p.ghosts[1]=null;p.TickMeterPresentation(1f);Check(p.meterSparks.Count==0,"null ghost retires spark state");
            p.ghosts.Remove(1);p.TickMeterPresentation(1f);p.ghosts[1]=g;
            p.playerVitals[1]=null;p.TickMeterPresentation(1f);p.playerVitals.Remove(1);p.TickMeterPresentation(1f);
            Check(p.meterSparks.Count==0&&p.metersTailState.meterPresentSlots==2,"missing or null vitals are not presented");
            p.playerVitals[1]=v;p.NotePlayerMeters(1,17);p.views[1].visible=true;
            GlobalSparksDoer.after=delegate(Kind t){if(t==Kind.EMBERS_SWIRLING)p.views[1].visible=false;};
            p.TickMeterPresentation(.1f);
            Check(GlobalSparksDoer.Calls.Count==1&&p.meterSparks[1].rage==0&&p.ghosts[1].transform.reads==1,
                "visibility rechecked after fire before rage");
            p.NotePlayerMeters(1,0);
            Check(p.meterSparks.Count==1,"note is not presentation");
            p.TickMeterPresentation(1f);
            Check(p.meterSparks.Count==0&&p.metersTailState.meterPresentSlots==3,"zero bits retire only when ticked");
            GlobalSparksDoer.Trace.Add(p.DescribeMeterAuthority());
        }
        private static void SlotOrderAndCarry() {
            var p=Scene(MeterWire.Rage,1);
            foreach(int slot in new int[]{3,0}) {
                p.NotePlayerMeters(slot,MeterWire.Rage);
                p.ghosts[slot]=new GameObject();p.ghosts[slot].transform.location=new Vector3(slot*10,0,0);
                p.playerVitals[slot]=new PlayerVitals {hitboxSize=new Vector2(2,2)};
                p.views[slot]=new RemotePresentation {visible=slot==0};
            }
            p.TickMeterPresentation(.025f);
            var slots=p.metersTailState.meterSlotsScratch;
            Check(slots.Count==3&&slots[0]==0&&slots[1]==1&&slots[2]==3&&GlobalSparksDoer.Calls.Count==0,
                "slots copied in ascending order");
            p.views[0].visible=false;p.views[3].visible=true;p.TickMeterPresentation(.025f);
            Check(GlobalSparksDoer.Calls.Count==1&&p.meterSparks[0].rage==1&&p.meterSparks[1].rage==0&&p.meterSparks[3].rage==1,
                "hidden time is not charged to any other slot");
            Burst(0,Kind.BLACK_PHANTOM_SMOKE,2,8.5f,18,12.5f,20,0,1,90,.5f);
            p.NotePlayerMeters(1,0);p.views[0].visible=true;p.TickMeterPresentation(.025f);
            Check(GlobalSparksDoer.Calls.Count==3&&!p.meterSparks.ContainsKey(1)&&p.meterSparks.Count==2&&
                p.metersTailState.meterPresentSlots==8&&p.metersTailState.meterPresentFrames==3,
                "retiring one slot leaves both neighbors' carry intact");
            Burst(1,Kind.BLACK_PHANTOM_SMOKE,2,-1,-1,1,1,0,1,90,.5f);
            Burst(2,Kind.BLACK_PHANTOM_SMOKE,2,29,-1,31,1,0,1,90,.5f);
            GlobalSparksDoer.Trace.Add(p.DescribeMeterAuthority());
        }
        private static void QualityAndThresholds() {
            var p=Scene(MeterWire.Fire,2); ((GameActorFireEffect)p.fire).flameNumPerSquareUnit=0;
            p.TickMeterPresentation(1f/30f);
            Check(GlobalSparksDoer.Calls.Count==0&&p.meterSparks[1].embers==1,"embers require strictly over one");
            p.TickMeterPresentation(1f/120f);
            Check(GlobalSparksDoer.Calls.Count==1&&Near(p.meterSparks[1].embers,.25f),"ember carry");
            Burst(0,Kind.EMBERS_SWIRLING,1,8.5f,18f,12.5f,20f,1,1,120,.75f);

            p=Scene(MeterWire.Fire,0); p.TickMeterPresentation(.125f);
            Check(GlobalSparksDoer.Calls.Count==0&&p.meterSparks[1].flames==1,"flames require strictly over one");
            p.TickMeterPresentation(.125f);
            Check(GlobalSparksDoer.Calls.Count==1&&p.meterSparks[1].embers==0&&p.meterSparks[1].flames==0,"flames independent of shader");
            Burst(0,Kind.STRAIGHT_UP_FIRE,2,8.75f,18.15f,12.25f,19.75f,0,0,0,0);
            ((GameActorFireEffect)p.fire).IsGreenFire=true;p.playerVitals[1].hitboxSize=new Vector2(10,10);
            p.TickMeterPresentation(.1f);
            Burst(1,Kind.STRAIGHT_UP_GREEN_FIRE,3,5.75f,14.25f,15.25f,23.65f,0,0,0,0);
            p.playerVitals[1].hitboxSize=new Vector2(1.5f,2);((GameActorFireEffect)p.fire).flameNumPerSquareUnit=1;
            p.TickMeterPresentation(1f);Check(GlobalSparksDoer.Calls[2].count==2,"flame density rounds at half");

            p=Scene(MeterWire.Rage,1);p.TickMeterPresentation(1f/40f);
            Check(GlobalSparksDoer.Calls.Count==0&&p.meterSparks[1].rage==1,"rage requires strictly over one");
            p.TickMeterPresentation(1f/40f);
            Check(GlobalSparksDoer.Calls.Count==1&&p.meterSparks[1].rage==0,"rage carry");
            Burst(0,Kind.BLACK_PHANTOM_SMOKE,2,8.5f,18f,12.5f,20f,0,1,90,.5f);

            for(int quality=0;quality<4;quality++) {
                p=Scene((byte)(MeterWire.Fire|MeterWire.Rage),quality);p.TickMeterPresentation(.5f);
                bool ember=quality==2,smoke=quality!=0&&quality!=3;
                Check(GlobalSparksDoer.Calls.Count==1+(ember?1:0)+(smoke?1:0),"per-shader burst gates");
                int i=0;
                if(ember)Burst(i++,Kind.EMBERS_SWIRLING,15,8.5f,18,12.5f,20,1,1,120,.75f);
                Burst(i++,Kind.STRAIGHT_UP_FIRE,4,8.75f,18.15f,12.25f,19.75f,0,0,0,0);
                if(smoke)Burst(i,Kind.BLACK_PHANTOM_SMOKE,20,8.5f,18,12.5f,20,0,1,90,.5f);
            }
            p=Scene(17,2);GameManager.opts=null;p.TickMeterPresentation(.5f);GameManager.throwOptions=true;p.TickMeterPresentation(.5f);
            Check(GlobalSparksDoer.Calls.Count==2&&GlobalSparksDoer.Calls[0].type==Kind.STRAIGHT_UP_FIRE&&
                GlobalSparksDoer.Calls[1].type==Kind.STRAIGHT_UP_FIRE&&p.meterSparks[1].rage==0,"missing options use low quality");
        }
        private static void FaultsAndReset() {
            var p=Scene(17,2);
            GameManager.Instance=null;p.CollectLocalMeterBits();p.NotePlayerMeters(-1,17);
            p.fire=null;p.TickMeterPresentation(.5f);
            p.fire=new GameActorEffect();p.TickMeterPresentation(.5f);
            p.failLookup=true;p.TickMeterPresentation(.5f);p.failLookup=false;
            Check(p.fireReads==3&&p.meterBursts==6&&p.metersTailState.meterVfxMissing==3,
                "missing/wrong/throwing fire definitions do not suppress embers or rage");
            p.fire=new GameActorFireEffect {flameNumPerSquareUnit=2};
            GlobalSparksDoer.fail=true;p.TickMeterPresentation(.5f);GlobalSparksDoer.fail=false;
            Check(p.meterBursts==6&&p.metersTailState.meterVfxMissing==6&&p.meterSparks[1].embers==0&&
                p.meterSparks[1].rage==0&&p.meterSparks[1].flames==0,"failed bursts consume counters and only mark missing");
            p.TickMeterPresentation(.001f);Check(p.meterBursts==6&&GlobalSparksDoer.Calls.Count==9,"failed bursts not retried");
            long faults;int stealth;
            Check(p.MeterDiagnosticState(out faults,out stealth)==1&&faults==8&&stealth==0,"faults sum rejects, missing, failed reads");

            var other=Scene(MeterWire.Rage,1);other.TickMeterPresentation(.1f);
            Check(!ReferenceEquals(p.meterSparks,other.meterSparks)&&!ReferenceEquals(p.meterSparks[1],other.meterSparks[1])&&
                !ReferenceEquals(p.meterTable,other.meterTable)&&!ReferenceEquals(p.metersTailState,other.metersTailState)&&
                !ReferenceEquals(p.metersTailState.meterSlotsScratch,other.metersTailState.meterSlotsScratch),"all mutable state is per plugin");
            var player=new PlayerController {IsOnFire=true};GameManager.Instance=new GameManager {PrimaryPlayer=player};
            Check(p.CollectLocalMeterBits()==1,"nonzero saved sample before reset");
            GlobalSparksDoer.Trace.Add(p.DescribeMeterAuthority());
            p.ResetMeterSession();p.ResetMeterSession();
            Check(p.meterTable.Count==0&&p.meterTable.Revision==0&&p.meterTable.Rejections==0&&p.meterSparks.Count==0&&
                p.meterReads==0&&p.meterLastBits==0&&p.meterBursts==0&&p.metersTailState.meterUpdates==0&&
                p.metersTailState.meterPresentFrames==0&&p.metersTailState.meterPresentSlots==0&&p.metersTailState.meterVfxMissing==0,
                "session reset clears session state");
            Check(p.metersTailState.meterCollectFailed==1&&p.MeterDiagnosticState(out faults,out stealth)==0&&faults==1,
                "reset preserves lifetime read failures");
            Check(other.meterTable.Count==1&&other.meterSparks.Count==1&&other.meterBursts==1,"neighbor plugin untouched by reset");
            GlobalSparksDoer.Trace.Add(p.DescribeMeterAuthority());
        }
        private static void Census() {
            const BindingFlags fields=BindingFlags.DeclaredOnly|BindingFlags.NonPublic|BindingFlags.Instance;
            var plugin=typeof(EtgMultiplayerPlugin); var holder=plugin.GetField("metersTailState",fields);
            Check(holder!=null&&holder.IsPrivate&&holder.IsInitOnly&&holder.FieldType.IsNestedPrivate&&holder.FieldType.IsSealed&&
                holder.FieldType.FullName=="EtgMultiplayer.EtgMultiplayerPlugin+MetersTailState","nested census holder identity");
            var leaf=holder.FieldType.GetField("meterSlotsScratch",BindingFlags.Instance|BindingFlags.DeclaredOnly|BindingFlags.Public);
            Check(leaf!=null&&leaf.IsInitOnly&&leaf.FieldType==typeof(List<int>),"declared scratch census leaf");
            var sparks=plugin.GetField("meterSparks",fields);
            Check(sparks!=null&&sparks.IsInitOnly&&sparks.FieldType.GetGenericTypeDefinition()==typeof(Dictionary<,>)&&
                sparks.FieldType.GetGenericArguments()[0]==typeof(int),"direct spark dictionary");
            Check(plugin.GetField("meterTable",fields).IsInitOnly&&plugin.GetField("meterLastBits",fields).FieldType==typeof(byte)&&
                plugin.GetField("meterBursts",fields).FieldType==typeof(long),"direct meter/probe fields");
        }
        public static string[] RunMeterCases() {
            Census();SampleCases();TableCases();GatingCases();QualityAndThresholds();SlotOrderAndCarry();FaultsAndReset();
            return new string[]{ checks.ToString(),GlobalSparksDoer.Trace.Count.ToString(),string.Join("\n",GlobalSparksDoer.Trace.ToArray()) };
        }
    }
}
'@

function RunCases($assembly) {
    $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('RunMeterCases').Invoke($null,$null)
}
$common = @($native,$wire,$fixture)
$before = @(RunCases (Compile ($common + $old)))
$assembly = Compile ($common + @($domain,$binding))
$after = @(RunCases $assembly)
if ($assembly.GetType('UnityEngine.Mathf').GetField('ParamCalls').GetValue($null) -ne 0) {
    throw 'Meter tick allocated a params array via Mathf.Min'
}
if ($before.Count -ne 3 -or $after.Count -ne 3 -or $before[0] -cne $after[0] -or $before[1] -cne $after[1] -or $before[2] -cne $after[2]) {
    throw 'Differential checks/diagnostics/particle trace mismatch'
}
$flags = [Reflection.BindingFlags]'DeclaredOnly,NonPublic,Static'
$cache = $assembly.GetType('EtgMultiplayer.PlayerMeterPresentation').GetField('rageFlagField',$flags)
if (!$cache -or $cache.GetValue($null).Name -cne 'm_isRaged' -or $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetField('rageFlagField',$flags)) {
    throw 'Expected one resolved rage reflection cache, on the presentation type'
}

# Each signed-off edge must reject a behavioral mutation, not just a compilation error.
$controls = @(
    @('domain',('collectFailed++;' + [Environment]::NewLine + '                return lastBits;'), 'collectFailed++; return 0;', 'failed read retains last sample'),
    @('domain','if (table.Set(slot, bits)) updates++;','if ((bits & 0xe0) == 0 && table.Set(slot, bits)) updates++;','reserved-only report still records slot'),
    @('binding','if (dt <= 0f || !sessionStarted) return;','if (dt < 0f || !sessionStarted) return;','no work for paused or inactive session'),
    @('domain','(bits & MeterWire.Rage) != 0 && plugin.MeterSlotVisible(slot)','(bits & MeterWire.Rage) != 0','hidden slots do not accumulate'),
    @('domain','if (state.embers > 1f)','if (state.embers >= 1f)','embers require strictly over one'),
    @('domain','if (state.flames <= 1f)','if (state.flames < 1f)','flames require strictly over one'),
    @('domain','if (state.rage <= 1f)','if (state.rage < 1f)','rage requires strictly over one'),
    @('binding','meterLastBits = 0;','meterLastBits = 0; metersTailState.meterCollectFailed = 0;','reset preserves lifetime read failures')
)
foreach ($c in $controls) {
    $d = $domain; $b = $binding
    $source = if ($c[0] -ceq 'domain') { $d } else { $b }
    $find = $c[1].Replace([Environment]::NewLine,[string][char]10)
    $source = $source.Replace([string][char]13,'')
    if ([regex]::Matches($source,[regex]::Escape($find)).Count -ne 1) { throw "Missing control anchor: $find" }
    if ($c[0] -ceq 'domain') { $d = $source.Replace($find,$c[2]) } else { $b = $source.Replace($find,$c[2]) }
    $mutated = Compile ($common + @($d,$b))
    try { $null=RunCases $mutated; throw "Control survived: $find" }
    catch { if ($_.Exception.GetBaseException().Message -cne $c[3]) { throw } }
}
"PASS W14-10: baseline=$base checks=$($after[0]) per version; identical events=$($after[1]); negative controls=$($controls.Count); C#5, offline in memory."
