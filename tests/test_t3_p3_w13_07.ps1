#requires -Version 7.0
# W13-07: run the frozen and extracted transport through the original callbacks.
# Actual wire, replay and sampler validation; engine resources/views are stand-ins.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$base = 'e6b48d758413e273dc7b0f572dbe9d10532122b2'
$transport = 'src/Networking/EtgMultiplayerMineFlayerTrailTransport.cs'
function Read-Source($path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
$old = git -C $root show ($base + ':' + $transport)
if ($LASTEXITCODE) { throw "Cannot read W13 baseline $base" }
$old = ($old -join [Environment]::NewLine).Replace('public partial class EtgMultiplayerPlugin','public partial class BeforePlugin')
$current = Read-Source $transport
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Type-Node($source, $name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.Text -ceq $name
    })
    if ($nodes.Count -ne 1) { throw "Expected exactly one $name" }
    $nodes[0]
}
$core = Type-Node $current 'MineFlayerTrailTransport'
if ($core.Modifiers.ToString() -cne 'internal static' -or $core.Parent.Name.ToString() -cne 'EtgMultiplayer' -or
    $current -cmatch '\bclass\s+EtgMultiplayerPlugin\b') { throw 'Transport is not a standalone internal static owner' }
$visual = Type-Node (Read-Source 'src/Presentation/EtgMultiplayerWeaponNativeVfx.cs') 'EtgMultiplayerPlugin'
$flow = Type-Node (Read-Source 'src/Presentation/EtgMultiplayerEnemyVisuals.cs') 'EnemyReplicaVisualFlow'
$trailFlow = foreach ($n in 'visualState','EnemyReplicaVisualFlow','ReceiveTrail','TickTrails','RetireTrail','ClearTrails') {
    $m = @($flow.Members | Where-Object { $_.Identifier.Text -ceq $n -or $_.Declaration.Variables.Identifier.Text -ccontains $n })
    if ($m.Count -ne 1) { throw "Missing or duplicate trail flow member $n" }
    $m[0].ToString()
}
$parts = foreach ($n in @('MineFlayerTrailPort','PublishMineFlayerTrailCapture','HandleMineFlayerTrail',
        'TickMineFlayerTrailStreams','RetireMineFlayerTrail','ClearMineFlayerTrailStreams')) {
    $m = @($visual.Members | Where-Object { $_.Identifier.Text -ceq $n })
    if ($m.Count -ne 1) { throw "Missing or duplicate boundary $n" }
    $m[0].ToString()
}
$holder = $visual.Members | Where-Object { $_.Identifier.Text -ceq 'EnemyVisualsState' }
$field = @($holder.Members | Where-Object { $_.Declaration.Variables.Identifier.Text -ccontains 'mineFlayerTrails' })
$ref = @($visual.Members | Where-Object { $_.Declaration.Variables.Identifier.Text -ccontains 'visualState' })
if ($field.Count -ne 1 -or $ref.Count -ne 1) { throw 'Transport state escaped its per-instance box' }
$flowLink = @($holder.Members | Where-Object { $_.Identifier.Text -ceq 'EnemyVisualsState' -or $_.Declaration.Variables.Identifier.Text -ccontains 'Flow' })
if ($flowLink.Count -ne 2) { throw 'Missing per-instance flow link' }
$parts += "internal sealed class EnemyVisualsState { $($field[0]) $($flowLink -join [Environment]::NewLine) }"
$parts += $ref[0].ToString()
$wire = Read-Source 'src/Networking/EtgMultiplayerMineFlayerTrailWire.cs'
$replay = Read-Source 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerMineFlayerTrailReplay.cs'
$sampler = Type-Node (Read-Source 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerMineFlayerTrailSampler.cs') 'MineFlayerTrailSampler'
$samples = $sampler.Members | Where-Object {
    $_.Declaration.Variables.Identifier.Text -ccontains 'MaxVertices' -or $_.Identifier.Text -cin 'Snapshot','Valid','Finite'
} | ForEach-Object ToString

$engine = @'
namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    public struct Vector2 { public float x,y; public Vector2(float a,float b){x=a;y=b;} }
    public struct Vector3 { public float x,y,z; public Vector3(float a,float b,float c){x=a;y=b;z=c;} }
    public struct Color { public float r,g,b,a; public Color(float x,float y,float z,float w){r=x;g=y;b=z;a=w;} }
}
class GameObject {
    internal bool activeInHierarchy = true;
    internal Projectile prefab;
    internal T GetComponent<T>() where T:class { return prefab as T; }
}
class Projectile { internal GameObject gameObject = new GameObject(); }
class AIBulletBank {
    internal class Entry { internal string Name; internal GameObject BulletObject; }
    internal List<Entry> Bullets = new List<Entry>();
}
class AIActor {
    internal Projectile prefab = new Projectile();
    internal AIBulletBank bulletBank = new AIBulletBank();
    internal AIActor() { bulletBank.Bullets.Add(new AIBulletBank.Entry {Name="bounce",BulletObject=new GameObject {prefab=prefab}}); }
}
namespace EtgMultiplayer {
    static class WireProtocol { public const byte Revision=255; public const uint Magic=0x4D475445; public const int MaxInnerPayload=1164; }
    class MineFlayerTrailResources {
        internal const string Guid="8b0dd96e2fe74ec7bebc1bc689c0008a";
        internal readonly Projectile Template;
        internal MineFlayerTrailResources(AIActor actor){Template=actor.prefab;}
    }
    class MineFlayerTrailVisual {
        internal static int made, drawn, released; internal static bool reject;
        bool disposed;
        internal MineFlayerTrailVisual(MineFlayerTrailResources r){if(r==null)throw new Exception("no resource");made++;}
        internal bool Apply(MineFlayerTrailSampler.Snapshot mesh) {
            if(disposed || mesh.Count!=4 || mesh.Positions[0].x!=3)throw new Exception("bad applied fixture");
            drawn++;return !reject;
        }
        internal void Dispose(){if(disposed)throw new Exception("double release");disposed=true;released++;}
    }
}
'@

$fixture = @'
public partial class PLUGIN {
    // Both records are intentionally private, including in the candidate fixture.
    private sealed class MineFlayerTrailCapture { public uint id; public int floor; public bool ended; }
    private sealed class NetworkProjectile {
        public uint id; public int owner=7; public ushort template; public byte kind,module,variant;
        public Projectile projectile=new Projectile();
    }
    private sealed class Projectiles {
        internal readonly Dictionary<uint,NetworkProjectile> remoteProjectiles=new Dictionary<uint,NetworkProjectile>();
        internal readonly HashSet<uint> removedProjectileIds=new HashSet<uint>();
    }
    private readonly Projectiles projectilesState=new Projectiles();
    private readonly Dictionary<uint,MineFlayerTrailCapture> mineFlayerTrailPending=new Dictionary<uint,MineFlayerTrailCapture>();
    private const byte ProtocolRevision=WireProtocol.Revision;
    private bool IsClient=true,hosting,sessionStarted=true,ready=true,scope=true;
    private int hostFloorCounter=4, checks, logged, scopeCalls, readyCalls;
    private string guid=MineFlayerTrailResources.Guid, last="";
    private AIActor actor=new AIActor();
    private bool CanCreateEnemyDummies(){readyCalls++;return ready;}
    private bool MineFlayerTrailHostScope(){scopeCalls++;return scope;}
    private string ResourceGuidFor(int id){if(id!=7)throw new Exception("wrong resource owner");return guid;}
    private AIActor ResolveEnemyTemplate(int id){if(id!=7)throw new Exception("wrong prefab owner");return actor;}
    private void LogBoth(string msg){logged++;last=msg;}
    private void MineFlayerTrailCaptureFailed(object e){logged++;last=(string)e;}
    private void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
    private int Streams {get{return STREAMS.Count;}}
    private int Errors {get{return ERRORS;}}
    private MineFlayerTrailReplay Replay {get{return REPLAY;}}
    private bool Cached {get{return CACHE!=null;}}
    static byte[] Packet(uint id,uint seq,bool ended) {
        var frame = new MineFlayerTrailWire.Frame {ProjectileId=id,Sequence=seq,Owner=7,Template=0,Ended=ended};
        if(!ended){
            frame.Mesh=new MineFlayerTrailSampler.Snapshot{Visible=true,Count=4,Positions=new Vector3[4],UV=new Vector2[4],Colors=new Color[4]};
            frame.Mesh.Positions[0]=new Vector3(3,4,5);
        }
        byte[][] packets;
        if(!MineFlayerTrailWire.TryEncode(frame,ProtocolRevision,out packets)||packets.Length!=1)throw new Exception("test packet");
        return packets[0];
    }
    NetworkProjectile Bind(uint id){
        var state=new NetworkProjectile{id=id};
        projectilesState.remoteProjectiles[id]=state;return state;
    }
    void Receive(uint id,uint seq){HandleMineFlayerTrail(Packet(id,seq,false));}
    bool Has(uint id){MineFlayerTrailWire.Frame f;float time;return Replay.TryGet(id,out f,out time);}
    void Fresh(){
        ClearMineFlayerTrailStreams();projectilesState.remoteProjectiles.Clear();projectilesState.removedProjectileIds.Clear();
        ready=true;IsClient=true;sessionStarted=true;logged=0;guid=MineFlayerTrailResources.Guid;actor=new AIActor();Time.unscaledTime=0;
        MineFlayerTrailVisual.reject=false;
    }
    void HostCases(){
        Fresh();var c=new MineFlayerTrailCapture{id=1,floor=4};hosting=true;scopeCalls=0;
        PublishMineFlayerTrailCapture(null);Check(scopeCalls==0,"client does not dereference capture");
        IsClient=false;hosting=false;PublishMineFlayerTrailCapture(c);
        hosting=true;sessionStarted=false;PublishMineFlayerTrailCapture(c);sessionStarted=true;
        c.floor=3;PublishMineFlayerTrailCapture(c);Check(scopeCalls==0,"wrong host/session/floor reached scope");
        c.floor=4;scope=false;PublishMineFlayerTrailCapture(c);
        Check(mineFlayerTrailPending.Count==0 && scopeCalls==1,"host scope rejected");
        scope=true;
        for(uint id=1;id<=256;id++){var next=new MineFlayerTrailCapture{id=id,floor=4};PublishMineFlayerTrailCapture(next);}
        Check(mineFlayerTrailPending.Count==256 && logged==0,"capture capacity off by one");
        var end=new MineFlayerTrailCapture{id=12,floor=4,ended=true};PublishMineFlayerTrailCapture(end);
        PublishMineFlayerTrailCapture(new MineFlayerTrailCapture{id=257,floor=4});
        Check(mineFlayerTrailPending.Count==256 && !mineFlayerTrailPending.ContainsKey(257) && logged==1 &&
              last=="Mine Flayer trail pending capacity" && Object.ReferenceEquals(mineFlayerTrailPending[12],end)
              && mineFlayerTrailPending[12].ended,"capture identity/replacement at capacity");
    }
    void GatesAndOrder(){
        Fresh();byte[] one=Packet(1,1,false);readyCalls=0;IsClient=false;HandleMineFlayerTrail(one);
        IsClient=true;sessionStarted=false;HandleMineFlayerTrail(one);
        Check(readyCalls==0 && Replay.Count==0,"client/session guards");
        sessionStarted=true;ready=false;HandleMineFlayerTrail(one);ready=true;
        byte[] malformed=(byte[])one.Clone();malformed[5]--;HandleMineFlayerTrail(malformed);
        HandleMineFlayerTrail(null);Check(Replay.Count==0 && Streams==0,"readiness/revision/malformed");
        projectilesState.removedProjectileIds.Add(1);RetireMineFlayerTrail(1);HandleMineFlayerTrail(one);
        Check(!Replay.Contains(1) && Streams==0 && Replay.RetainedBytes==0,"tombstone before first replay");
        projectilesState.removedProjectileIds.Remove(1);
        int made=MineFlayerTrailVisual.made, draws=MineFlayerTrailVisual.drawn, rel=MineFlayerTrailVisual.released;
        HandleMineFlayerTrail(one);TickMineFlayerTrailStreams();
        Check(Streams==1 && Has(1) && MineFlayerTrailVisual.made==made,"frame waits for descriptor");
        Bind(1);guid=null;TickMineFlayerTrailStreams();Check(!Cached && Streams==1,"wait for GUID");
        guid=MineFlayerTrailResources.Guid;AIActor held=actor;actor=null;TickMineFlayerTrailStreams();
        Check(!Cached && Streams==1,"wait for template");actor=held;
        TickMineFlayerTrailStreams();Check(MineFlayerTrailVisual.drawn==draws+1 && Cached,"late descriptor applies");
        HandleMineFlayerTrail(one);TickMineFlayerTrailStreams();TickMineFlayerTrailStreams();
        Check(MineFlayerTrailVisual.drawn==draws+1 && MineFlayerTrailVisual.made==made+1,"duplicate frame");
        Receive(1,2);TickMineFlayerTrailStreams();Check(MineFlayerTrailVisual.drawn==draws+2,"new sequence applies");
        ready=false;TickMineFlayerTrailStreams();TickMineFlayerTrailStreams();
        Check(Streams==1 && MineFlayerTrailVisual.released==rel+1,"not ready hides once");ready=true;TickMineFlayerTrailStreams();
        Check(MineFlayerTrailVisual.drawn==draws+3,"same retained frame redraws after hide");
        Time.unscaledTime=.36f;TickMineFlayerTrailStreams();Check(!Has(1) && Streams==1 && MineFlayerTrailVisual.released==rel+2,"bound stale view releases");
        Receive(1,3);TickMineFlayerTrailStreams();HandleMineFlayerTrail(Packet(1,4,true));
        Receive(1,5);TickMineFlayerTrailStreams();
        Check(Streams==0 && !Has(1) && MineFlayerTrailVisual.drawn==draws+4 && MineFlayerTrailVisual.released==rel+3,"end closes and does not revive");
        Receive(2,1);Time.unscaledTime=1;TickMineFlayerTrailStreams();Check(Streams==0 && !Has(2),"unbound stale stream removed");
    }
    void IdentityCases(){
        for(int k=0;k<4;k++){
            Fresh();var p=Bind(9);Receive(9,1);TickMineFlayerTrailStreams();int n=MineFlayerTrailVisual.drawn, rel=MineFlayerTrailVisual.released;
            if(k==0)projectilesState.remoteProjectiles.Remove(9);
            if(k==1)Bind(9).projectile=p.projectile;
            if(k==2)p.projectile=new Projectile();
            if(k==3)projectilesState.removedProjectileIds.Add(9);
            TickMineFlayerTrailStreams();Check(Streams==0 && !Has(9) && MineFlayerTrailVisual.released==rel+1,"bound lost/replaced "+k);
            projectilesState.removedProjectileIds.Remove(9);Bind(9);Receive(9,2);TickMineFlayerTrailStreams();
            Check(MineFlayerTrailVisual.drawn==n && Streams==0,"retired exact pair cannot rebind "+k);
        }
        for(int k=0;k<9;k++){
            Fresh();var p=Bind(10);
            switch(k){case 0:projectilesState.remoteProjectiles[10]=null;break;case 1:p.id=11;break;case 2:p.kind=1;break;
            case 3:p.module=1;break;case 4:p.variant=1;break;case 5:p.owner=8;break;case 6:p.template=1;break;
            case 7:p.projectile=null;break;case 8:p.projectile.gameObject.activeInHierarchy=false;break;}
            int made=MineFlayerTrailVisual.made;Receive(10,1);TickMineFlayerTrailStreams();
            Check(Streams==0 && !Has(10) && MineFlayerTrailVisual.made==made,"invalid present descriptor "+k);
        }
        for(int k=0;k<4;k++){
            Fresh();Bind(11);if(k==0)guid="not-mine-flayer";if(k==1)actor.bulletBank.Bullets[0].Name="other";
            if(k==2)actor.bulletBank.Bullets[0].BulletObject.prefab=new Projectile();if(k==3)MineFlayerTrailVisual.reject=true;
            int rel=MineFlayerTrailVisual.released;Receive(11,1);TickMineFlayerTrailStreams();
            Check(Streams==0 && !Has(11) && Errors==1 && logged==1 && last.StartsWith("Mine Flayer trail replay failed: ")
                  && MineFlayerTrailVisual.released==rel+(k==3?1:0),"identity/apply rejection "+k);
        }
    }
    void CapacityAndRelease(){
        Fresh();int drawn=MineFlayerTrailVisual.drawn, rel=MineFlayerTrailVisual.released;
        for(uint i=1;i<=256;i++){Bind(i);Receive(i,1);}
        TickMineFlayerTrailStreams();int bytes=Replay.RetainedBytes;
        Check(Streams==256 && Replay.Count==256 && bytes>0 && MineFlayerTrailVisual.drawn==drawn+256,"admitted 256 views");
        for(uint i=257;i<=266;i++)Receive(i,1);
        Check(Streams==256 && Replay.Count==266 && !Has(257) && !Has(266) && Replay.RetainedBytes==bytes
              && Errors==10 && logged==8 && last=="Mine Flayer trail replay failed: Mine Flayer trail view capacity","cap/release/log ceiling");
        RetireMineFlayerTrail(1);RetireMineFlayerTrail(1);Bind(257);Receive(257,2);TickMineFlayerTrailStreams();
        Check(Streams==255 && !Has(257) && MineFlayerTrailVisual.released==rel+1,"overflow id remains retired");
        Bind(267);Receive(267,1);TickMineFlayerTrailStreams();
        Check(Streams==256 && Has(267) && MineFlayerTrailVisual.drawn==drawn+257,"freed slot reused by new id");
        var other=new PLUGIN();other.Bind(2);other.Receive(2,1);other.TickMineFlayerTrailStreams();
        Check(other.Streams==1 && other.Cached && !Object.ReferenceEquals(Replay,other.Replay),"independent plugin");
        sessionStarted=false;TickMineFlayerTrailStreams();ClearMineFlayerTrailStreams();TickMineFlayerTrailStreams();
        Check(Streams==0 && Replay.Count==0 && Replay.PendingCount==0 && Replay.RetainedBytes==0 && !Cached && Errors==0
              && MineFlayerTrailVisual.released==rel+257 && other.Has(2) && other.Streams==1,"session/reset/double release isolation");
        other.IsClient=false;other.TickMineFlayerTrailStreams();
        Check(other.Streams==0 && !other.Cached && MineFlayerTrailVisual.released==rel+258,"role change clears other view");
    }
    public string Run(){
        MineFlayerTrailVisual.made=MineFlayerTrailVisual.drawn=MineFlayerTrailVisual.released=0;
        HostCases();GatesAndOrder();IdentityCases();CapacityAndRelease();
        Check(MineFlayerTrailVisual.made==MineFlayerTrailVisual.released,"all created views released");
        return checks+" checks; created="+MineFlayerTrailVisual.made+" applied="+MineFlayerTrailVisual.drawn+" disposed="+MineFlayerTrailVisual.released;
    }
}
'@
$before = $fixture.Replace('PLUGIN','BeforePlugin').Replace('STREAMS','mineFlayerTrailStreams').Replace(
    'REPLAY','mineFlayerTrailTransportTailState.mineFlayerTrailReplay').Replace(
    'ERRORS','mineFlayerTrailTransportTailState.mineFlayerTrailStreamErrors').Replace('CACHE','mineFlayerTrailTransportTailState.mineFlayerTrailClientResource')
$after = $fixture.Replace('PLUGIN','EtgMultiplayerPlugin').Replace('STREAMS','visualState.mineFlayerTrails.Streams').Replace(
    'REPLAY','visualState.mineFlayerTrails.Replay').Replace('ERRORS','visualState.mineFlayerTrails.Errors').Replace('CACHE','visualState.mineFlayerTrails.Resource')
# Put the independent source files in one in-memory compilation unit.
$units = @($wire,$replay,$old,$current) | ForEach-Object { $_ -creplace '(?m)^using [\w.]+;\r?\n','' }
$source = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
$engine
$($units -join [Environment]::NewLine)
namespace EtgMultiplayer {
    public sealed class MineFlayerTrailSampler { $($samples -join [Environment]::NewLine) }
    internal sealed class EnemyReplicaVisualFlow { $($trailFlow -join [Environment]::NewLine) }
    public partial class EtgMultiplayerPlugin { $($parts -join [Environment]::NewLine) }
    $before
    $after
}
"@
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5'
$a = [EtgMultiplayer.BeforePlugin]::new().Run()
$b = [EtgMultiplayer.EtgMultiplayerPlugin]::new().Run()
if ($a -cne $b) { throw "W13-07 divergence: baseline=$a; candidate=$b" }
"W13-07 PASS: baseline and candidate each $b; actual wire/replay, simulated views (not pixels)"
