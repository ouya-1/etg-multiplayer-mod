#requires -Version 7
# W18-05: compile both complete product files, not copies of the methods under test.
# The game, peer transport and the adjacent environment ledger are in-memory doubles.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function SourceTree([string]$relative) {
    $text = [IO.File]::ReadAllText((Join-Path $root $relative))
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $parse, $relative)
}
# Import the existing wire constants and terminal-view types from their actual declarations.
function ProductionMembers([string]$path, [string]$type, [string[]]$names) {
    $tree = SourceTree $path
    $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type
    })
    if ($classes.Count -ne 1) { throw "Expected one $type in $path" }
    foreach ($name in $names) {
        $m = @($classes[0].Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($m.Count -ne 1) { throw "Expected one $type.$name in $path" }
        $m[0].ToString()
    }
}
$dir = 'src/Gameplay/ItemsAndOther/Loot'
$compat = SourceTree "$dir/EtgMultiplayerCompatCustomChest.cs"
$truth = SourceTree "$dir/EtgMultiplayerTruthChest.cs"
$ns = $compat.GetRoot().Members[0]
$flow = @($ns.Members | Where-Object { $_.Identifier.ValueText -ceq 'CustomChestVisualFlow' })
if ($ns.Name.ToString() -cne 'EtgMultiplayer' -or $flow.Count -ne 1 -or $flow[0].Modifiers.ToString() -cne 'internal static' -or
    ($ns.Members.Identifier.ValueText -ccontains 'EtgMultiplayerPlugin')) { throw 'Custom chest flow is not an independent static type.' }
$wire = (ProductionMembers 'src/Networking/EtgMultiplayerProtocol.cs' 'WireProtocol' @('Magic','Revision','CompatibilityRevision')) -join "`n"
$maxKey = ProductionMembers "$dir/EtgMultiplayerCompatPickups.cs" 'CompatPickupCatalog' @('MaxKeyBytes')
$terminal = (ProductionMembers 'src/World/EtgMultiplayerEnvironment.cs' 'EtgMultiplayerPlugin' @('ChestEnd','ChestTerminalView','EnvironmentChest','EnvironmentBroken','EnvironmentOpened','EnvironmentAckApplied','EnvironmentAckBusy','EnvironmentAckTerminal')) -join "`n"
$dependencies = @"
namespace EtgMultiplayer {
    public static class WireProtocol { $wire }
    internal sealed class CompatPickupCatalog { $maxKey }
    public partial class EtgMultiplayerPlugin { $terminal }
}
"@
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine {
    public struct Vector2 { public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;} }
    public struct Vector3 {
        public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public static implicit operator Vector2(Vector3 p){return new Vector2(p.x,p.y);}
        public int IntXY(VectorConversions c){throw new NotSupportedException();}
    }
    public class Transform {
        public Vector3 position;
        public Transform Find(string name){throw new NotSupportedException();}
        public T GetComponentInChildren<T>(){throw new NotSupportedException();}
    }
    public class GameObject { public readonly Transform transform=new Transform(); }
    public static class Time { public static float unscaledTime; }
}
public enum VectorConversions { Floor }
namespace Dungeonator { public class RoomHandler { public T[] GetComponentsInRoom<T>(){throw new NotSupportedException();} } }
namespace HutongGames.PlayMaker.Actions { public class OpenTruthChest { public GameObject Owner; public void OpenChest(){} } }
namespace HarmonyLib {
    public sealed class HarmonyMethod {
        public readonly MethodInfo Handler;
        public HarmonyMethod(Type t,string name){Handler=t.GetMethod(name);}
    }
    public static class AccessTools {
        public static MethodInfo Method(Type t,string name){return t.GetMethod(name);}
        public static FieldInfo Field(Type t,string name){return t.GetField(name);}
    }
    public class Harmony {
        public readonly List<string> Installed=new List<string>();
        public void Patch(MethodInfo target,HarmonyMethod prefix=null,HarmonyMethod postfix=null){
            Installed.Add(target.DeclaringType.Name+"."+target.Name+(prefix!=null ? "/pre/"+prefix.Handler.Name : "/post/"+postfix.Handler.Name));
        }
    }
}
public class GameManager {
    public static GameManager Instance;
    public DungeonStub Dungeon;
    public class DungeonStub { public Dungeonator.RoomHandler GetRoomFromPosition(int pos){throw new NotSupportedException();} }
}
public class PlayerController {}
public class tk2dSpriteAnimationClip {}
public class SpriteStub {
    public object Collection=new object(); public int spriteId;
    public void SetSprite(object collection,int id){Collection=collection;spriteId=id;}
}
public class tk2dSpriteAnimator {
    public object Library=new object();
    public readonly List<string> Plays=new List<string>();
    public void Play(string name){Plays.Add(name);}
    public void StopAndResetFrame(){throw new NotSupportedException();}
    public void PlayAndDestroyObject(string n){throw new NotSupportedException();}
}
public class Chest {
    public int Id,OwnerSlot=3,NativeOpens,LootRolls,Drops; public string Contents="owned-loot";
    public bool IsTruthChest,IsBroken,IsOpen,IsLocked=true,IsSealed=true;
    public string spawnAnimName="native-closed",openAnimName="native-open",overrideOpenAnimName;
    public readonly Transform transform=new Transform();
    public readonly SpriteStub sprite=new SpriteStub(),ShadowSprite=new SpriteStub();
    public readonly tk2dSpriteAnimator spriteAnimator=new tk2dSpriteAnimator();
    public Chest(int id){Id=id;transform.position=new Vector3(3.5f,-2.25f,0);}
    public void Open(){NativeOpens++;IsOpen=true;}
    public void DetermineContents(){LootRolls++;}
    public void SpewContentsOntoGround(){Drops++;}
    public void OnBroken(){throw new NotSupportedException();}
}
public static class StaticReferenceManager { public static readonly List<Chest> AllChests=new List<Chest>(); }

namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    public static EtgMultiplayerPlugin Instance;
    private const byte EnvironmentChestCarried=7; // Unused truth-chest action dependency, not the visual wire.
    private bool IsClient,sessionStarted,TransportReady,HasManualPeer;
    private readonly List<byte[]> sent=new List<byte[]>();
    private readonly Dictionary<int,Chest> carry=new Dictionary<int,Chest>();
    private readonly Dictionary<Chest,ChestTerminalView> views=new Dictionary<Chest,ChestTerminalView>();
    private int freezes,findCarry,trackOpened;
    private Vector2 lastCarryPosition; private string trackedAnimation; private bool allowTrack=true;
    private sealed class EnvironmentState {
        public bool destroyed,truthChest,coopChest; public int id; public byte kind,lastStatus; public uint revision; public Vector2 position;
    }
    private sealed class Env { public readonly Dictionary<int,EnvironmentState> environmentStates=new Dictionary<int,EnvironmentState>(); }
    private readonly Env environmentState=new Env();
    private static bool IsFinite(float v){return !float.IsNaN(v) && !float.IsInfinity(v);}
    private void FreezeEnvironmentId(byte kind,Chest c){if(kind!=EnvironmentChest)throw new Exception("freeze kind");freezes++;}
    private static int EnvironmentId(byte kind,Chest c){if(kind!=EnvironmentChest)throw new Exception("id kind");return c.Id;}
    private bool BroadcastWorldPacket(byte[] bytes){sent.Add(bytes);return true;}
    private Chest FindChestCarrySource(int id,Vector2 pos){findCarry++;lastCarryPosition=pos;Chest c;return carry.TryGetValue(id,out c)?c:null;}
    private ChestTerminalView ChestView(Chest c){
        ChestTerminalView view;
        if(!views.TryGetValue(c,out view))views[c]=view=new ChestTerminalView();
        return view;
    }
    private ChestEnd CurrentChestEnd(Chest c,int id){
        if(c.IsBroken)return ChestEnd.Broken;
        ChestTerminalView view; return views.TryGetValue(c,out view)?view.end:(c.IsOpen?ChestEnd.Opened:ChestEnd.Live);
    }
    private bool TrackChestEnd(Chest c,ChestEnd end,string anim,bool animate){
        if(end!=ChestEnd.Opened || animate)throw new Exception("unexpected terminal operation");
        trackOpened++;trackedAnimation=anim;return allowTrack;
    }
    // Unrelated truth-chest actions must never be used by visual replay.
    private uint ResolveEnvironmentTransaction(uint txn=0){throw new NotSupportedException();}
    private byte[] BuildEnvironmentRequestPacket(int id,byte kind,float damage,Vector2 position,uint txn){throw new NotSupportedException();}
    private void DispatchEnvironmentRequest(byte[] p,int id,uint txn){throw new NotSupportedException();}
    private void PublishEnvironmentState(EnvironmentState s,byte status){throw new NotSupportedException();}
    private bool IsChestCarrySourceTerminal(int id){throw new NotSupportedException();}

    private sealed class Gate : CompatApi.ICustomChestAdapter {
        public string Name; public Chest Target; public bool Allow; public PlayerController Player;
        public bool Matches(Chest c){trace+=Name+"?";return c==Target;}
        public bool CanClientOpen(Chest c,PlayerController p){if(p!=Player || c!=Target)throw new Exception("wrong opener");trace+=Name+"!";return Allow;}
    }
    private static int checks,denials; private static string trace;
    private static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    private static void Denied(bool result,string label){Check(!result,label);denials++;}
    private static void NoAuthority(Chest c){
        Check(!c.IsOpen && c.IsLocked && c.IsSealed && c.OwnerSlot==3 && c.Contents=="owned-loot"
            && c.NativeOpens==0 && c.LootRolls==0 && c.Drops==0,"visual replay changed gameplay");
    }
    private static void Header(byte[] packet,int id,uint rev,bool open,string key){
        Check(packet.Length==40+key.Length && packet[4]==0x7D && packet[5]==0 && packet[6]==0 && packet[7]==255
            && packet[24]==1 && packet[25]==22 && packet[26]==key.Length && packet[27]==(open?1:0),"wire header");
        Check(BitConverter.ToUInt32(packet,0)==0x4D475445u && BitConverter.ToInt32(packet,8)==id && BitConverter.ToUInt32(packet,12)==rev
            && BitConverter.ToSingle(packet,16)==3.5f && BitConverter.ToSingle(packet,20)==-2.25f
            && System.Text.Encoding.ASCII.GetString(packet,40,key.Length)==key,"wire fields");
        for(int i=28;i<40;i++) if(packet[i]!=0) throw new Exception("reserved bytes");
    }
    private static void Gates(Chest target,Chest foreign){
        var p=new PlayerController();
        var a=new Gate{Name="A",Target=foreign,Player=p,Allow=false};
        var b=new Gate{Name="B",Target=target,Player=p,Allow=true};
        var c=new Gate{Name="C",Target=target,Player=p,Allow=false};
        var d=new Gate{Name="D",Target=target,Player=p,Allow=true};
        CompatApi.RegisterCustomChestAdapter(null); CompatApi.RegisterCustomChestAdapter(a);
        CompatApi.RegisterCustomChestAdapter(b); CompatApi.RegisterCustomChestAdapter(b);
        CompatApi.RegisterCustomChestAdapter(c); CompatApi.RegisterCustomChestAdapter(d);
        trace=""; Denied(CompatCustomChestAdapters.AllowsClientOpen(target,p),"matching adapter veto");
        Check(trace=="A?B?B!C?C!" && CompatApi.CustomChestAdapters.Count==4,"order/dedup/short circuit");
        c.Allow=true;trace="";Check(CompatCustomChestAdapters.AllowsClientOpen(target,p) && trace=="A?B?B!C?C!D?D!","all matching accept");
        trace="";Check(CompatCustomChestAdapters.AllowsClientOpen(new Chest(901),p) && trace=="A?B?C?D?","unmatched foreign chest");
    }
    public static string Run(){
        const string key="test:amber"; const int id=41;
        var host=new EtgMultiplayerPlugin{sessionStarted=true,TransportReady=true};
        var client=new EtgMultiplayerPlugin{IsClient=true,sessionStarted=true,TransportReady=true};
        var other=new EtgMultiplayerPlugin();
        var shell=new Chest(70){spawnAnimName="gold-closed",openAnimName="gold-open"};
        shell.sprite.spriteId=19;shell.ShadowSprite.spriteId=8;
        var target=new Chest(id);var foreign=new Chest(99);
        string got;
        var catalog=CompatApi.CustomChestVisuals; var adapters=CompatApi.CustomChestAdapters;
        Denied(CompatApi.BindCustomChestVisual(target,key),"no active plugin");
        Denied(CompatApi.SetCustomChestOpenState(target,true),"no active host");
        Denied(CompatApi.TryGetCustomChestVisualKey(null,out got),"null key query");
        Check(got==null,"reset key on failure");
        Denied(CompatApi.RegisterCustomChestVisual("journal:reserved",shell),"reserved key");
        Denied(CompatApi.RegisterCustomChestVisual("bad::key",shell),"invalid key");
        Denied(CompatApi.RegisterCustomChestVisual(key,null),"null prefab");
        Check(CompatApi.RegisterCustomChestVisual(key,shell) && CompatApi.RegisterCustomChestVisual(key,shell),"idempotent registration");
        Denied(CompatApi.RegisterCustomChestVisual(key,shell,"different"),"conflicting clip");
        Denied(CompatApi.RegisterCustomChestVisual("test:alias",shell),"two names for a prefab");
        Check(CompatApi.TryGetCustomChestVisualKey(shell,out got) && got==key,"prefab fallback without plugin");
        Gates(target,foreign);
        var harmony=new HarmonyLib.Harmony();host.InstallTruthChestHooks(harmony);
        Check(string.Join(",",harmony.Installed)=="OpenTruthChest.OpenChest/pre/TruthChestOpenPrefix,Chest.OnBroken/post/TruthChestBrokenPostfix","neighbor hooks/order");
        const BindingFlags nested=BindingFlags.DeclaredOnly|BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var owner=typeof(EtgMultiplayerPlugin).GetField("customChestState",nested);
        Check(owner!=null && owner.IsInitOnly && owner.FieldType.FullName=="EtgMultiplayer.EtgMultiplayerPlugin+CustomChestState"
            && owner.FieldType.GetFields(nested).Length==3,"per-instance census holder");
        foreach(string field in new string[]{"hostCustomChestBindings","hostCustomChestIdByInstance","clientCustomChestStates"})
            Check(owner.FieldType.GetField(field,nested)!=null,"census leaf "+field);
        Instance=host;
        Denied(CompatApi.BindCustomChestVisual(target,"missing:key"),"unknown host key");
        Denied(CompatApi.BindCustomChestVisual(target,"bad"),"invalid host key");
        Denied(CompatApi.BindCustomChestVisual(null,key),"missing chest");
        Check(host.freezes==0 && host.sent.Count==0,"bad inputs have no environment/publish effects");
        Denied(CompatApi.BindCustomChestVisual(new Chest(0),key),"unresolved identity");
        var invalidPosition=new Chest(23);invalidPosition.transform.position=new Vector3(0,float.PositiveInfinity,0);
        Denied(CompatApi.BindCustomChestVisual(invalidPosition,key),"nonfinite position");
        Check(host.freezes==2 && host.sent.Count==0,"bind validation order");
        Denied(client.BindHostCustomChestVisual(target,key),"client bind");
        Check(client.freezes==0,"client did not freeze");
        Time.unscaledTime=1;
        Check(CompatApi.BindCustomChestVisual(target,key) && host.sent.Count==1,"host bind immediate publish");
        var first=host.sent[0]; Header(first,id,1,false,key);
        Check(CompatApi.TryGetCustomChestVisualKey(target,out got) && got==key,"instance key");
        Denied(CompatApi.TryGetCustomChestVisualKey(foreign,out got),"foreign instance");
        Denied(CompatApi.SetCustomChestOpenState(foreign,true),"foreign distinct id");
        Denied(other.TryGetBoundCustomChestVisualKey(target,out got),"host bindings not shared");
        Check(CompatApi.BindCustomChestVisual(target,key) && host.sent.Count==2,"repeat bind republishes");
        var closed=host.sent[1]; Header(closed,id,2,false,key);
        Check(host.customChestState.hostCustomChestBindings.Count==1 && host.customChestState.hostCustomChestIdByInstance.Count==1,"repeat bind reused record");
        Check(CompatApi.SetCustomChestOpenState(target,false) && host.sent.Count==2,"same state does not publish");
        Time.unscaledTime=1.75f;host.RepublishCustomChestVisuals();Check(host.sent.Count==2,"exact timer boundary");
        Time.unscaledTime=1.76f;host.RepublishCustomChestVisuals();
        Check(host.sent.Count==3 && ReferenceEquals(closed,host.sent[2]),"resend reuses cached bytes");
        Check(CompatApi.SetCustomChestOpenState(new Chest(id),true) && host.sent.Count==4,"fallback id for open");
        var open=host.sent[3]; Header(open,id,3,true,key);
        host.TransportReady=false; Check(host.NotifyCustomChestOpenChanged(id,false) && host.sent.Count==4,"update while transport unavailable");
        Time.unscaledTime=5;host.RepublishCustomChestVisuals();Check(host.sent.Count==4,"not ready: no resend");
        host.TransportReady=true;host.sessionStarted=false;host.RepublishCustomChestVisuals();Check(host.sent.Count==4,"stopped: no resend");
        host.sessionStarted=true;host.RepublishCustomChestVisuals();
        Check(host.sent.Count==5,"deferred publication"); var reclosed=host.sent[4];Header(reclosed,id,4,false,key);
        Denied(host.HandleCustomChestVisualState(open),"host receipt");
        Denied(client.NotifyCustomChestOpenChanged(id,true),"client notification");
        NoAuthority(target);
        Instance=client;
        var replay=new Chest(id){IsTruthChest=true};
        var unopenedArt=replay.sprite.Collection;
        var invalid=(byte[])closed.Clone();invalid[40]=(byte)'/';
        Denied(client.HandleCustomChestVisualState(invalid),"invalid wire key");
        invalid=(byte[])closed.Clone();invalid[7]=254;
        Denied(client.HandleCustomChestVisualState(invalid),"wrong wire revision");
        invalid=(byte[])closed.Clone();invalid[29]=1;
        Denied(client.HandleCustomChestVisualState(invalid),"nonzero reserved byte");
        Check(client.customChestState.clientCustomChestStates.Count==0,"malformed input not admitted");
        var unknown=CompatCustomChestWire.Build(56,1,3.5f,-2.25f,false,"missing:key",WireProtocol.Revision);
        Check(client.HandleCustomChestVisualState(unknown),"unknown but well formed is consumed");
        Denied(client.TryApplyCustomChestOpenVisual(56,replay,out got),"unknown has no open art");
        Check(got==null && client.findCarry==0 && replay.sprite.Collection==unopenedArt,"unknown key cannot apply a shell");
        Check(client.HandleCustomChestVisualState(closed) && client.findCarry==1 && client.lastCarryPosition.x==3.5f
            && client.lastCarryPosition.y==-2.25f,"absent target is pending; fallback coordinates");
        StaticReferenceManager.AllChests.Add(foreign);StaticReferenceManager.AllChests.Add(replay);
        var decoy=new Chest(id);client.carry[id]=decoy;
        client.environmentState.environmentStates[id]=new EnvironmentState{coopChest=true};
        Check(client.HandleCustomChestVisualState(closed) && replay.spriteAnimator.Plays.Count==0 && client.views.Count==0,"coop veto before view lookup");
        client.environmentState.environmentStates[id].coopChest=false;
        Check(client.HandleCustomChestVisualState(closed) && replay.sprite.Collection==shell.sprite.Collection && replay.sprite.spriteId==19
            && replay.ShadowSprite.Collection==shell.ShadowSprite.Collection && replay.ShadowSprite.spriteId==8,"duplicate retries pending closed shell");
        Check(replay.spriteAnimator.Library==shell.spriteAnimator.Library && replay.spriteAnimator.Plays.Count==1
            && replay.spriteAnimator.Plays[0]=="gold-closed" && replay.openAnimName=="gold-open" && replay.spawnAnimName=="gold-closed","closed art and clip");
        Check(client.findCarry==1 && decoy.spriteAnimator.Plays.Count==0 && foreign.spriteAnimator.Plays.Count==0,"truth target before carry; foreign untouched");
        Check(client.HandleCustomChestVisualState(first) && replay.spriteAnimator.Plays.Count==1,"old receipt does not replay");
        var beforeOpen=new object();replay.sprite.Collection=beforeOpen;
        Check(client.HandleCustomChestVisualState(open) && replay.sprite.Collection==beforeOpen && replay.spriteAnimator.Plays.Count==2
            && replay.spriteAnimator.Plays[1]=="gold-open" && client.views[replay].visualOpen,"open visual without rewriting closed sprite");
        Check(client.HandleCustomChestVisualState(reclosed) && replay.spriteAnimator.Plays.Count==3
            && replay.spriteAnimator.Plays[2]=="gold-open" && replay.sprite.Collection==beforeOpen,"client open is monotonic");
        Check(client.HandleCustomChestVisualState(reclosed) && replay.spriteAnimator.Plays.Count==3,"same revision does not play twice");
        Check(client.TryApplyCustomChestOpenVisual(id,replay,out got) && got=="gold-open" && replay.spriteAnimator.Plays.Count==3,"terminal path returns name without playing");
        NoAuthority(replay); NoAuthority(decoy); NoAuthority(foreign);
        // Simulate a known native terminal view; a failed terminal repair must allow stale-packet retry.
        var terminal=new Chest(61);client.carry[61]=terminal;client.ChestView(terminal).end=ChestEnd.Opened;
        var terminalClosed=CompatCustomChestWire.Build(61,1,0,0,false,key,WireProtocol.Revision);
        Check(client.HandleCustomChestVisualState(terminalClosed) && terminal.spriteAnimator.Plays.Count==0
            && terminal.openAnimName=="native-open","closed replay cannot roll back native opened view");
        var terminalOpen=CompatCustomChestWire.Build(61,2,0,0,true,key,WireProtocol.Revision);
        client.allowTrack=false;
        Check(client.HandleCustomChestVisualState(terminalOpen) && client.trackOpened==1 && client.trackedAnimation=="gold-open"
            && terminal.openAnimName=="gold-open" && terminal.spriteAnimator.Plays.Count==0,"opened repair uses resolved name and does not animate");
        client.allowTrack=true;
        Check(client.HandleCustomChestVisualState(terminalOpen) && client.trackOpened==2,"retry failed repair");
        Check(client.HandleCustomChestVisualState(terminalOpen) && client.trackOpened==2,"repaired terminal deduplicated");
        NoAuthority(terminal);
        var broken=new Chest(62){IsBroken=true}; client.carry[62]=broken;
        var brokenOpen=CompatCustomChestWire.Build(62,1,0,0,true,key,WireProtocol.Revision);
        Check(client.HandleCustomChestVisualState(brokenOpen) && broken.openAnimName=="native-open" && broken.spriteAnimator.Plays.Count==0,"broken art wins");
        Denied(client.TryApplyCustomChestOpenVisual(62,broken,out got),"broken open override");
        Check(client.sent.Count==0,"client never broadcasts");
        client.ClearCustomChestVisuals();
        Check(client.customChestState.clientCustomChestStates.Count==0 && host.TryGetBoundCustomChestVisualKey(target,out got) && got==key,"client clear is isolated");
        Denied(client.TryApplyCustomChestOpenVisual(id,replay,out got),"cleared client no visual");
        host.ClearCustomChestVisuals();Denied(host.TryGetBoundCustomChestVisualKey(target,out got),"host clear releases binding");
        Check(host.customChestState.hostCustomChestBindings.Count==0 && host.customChestState.hostCustomChestIdByInstance.Count==0,"cleared both host maps");
        Check(ReferenceEquals(catalog,CompatApi.CustomChestVisuals) && ReferenceEquals(adapters,CompatApi.CustomChestAdapters) && adapters.Count==4
            && CompatApi.TryGetCustomChestVisualKey(shell,out got) && got==key,"clear does not reset registration");
        return string.Format("checks={0}/{0}; rejections={1}; opcode=0x7D, bytes={2} (40+key), wire={3}, compat={4}",checks,denials,closed.Length,WireProtocol.Revision,WireProtocol.CompatibilityRevision);
    }
}
}
'@
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
    $compat; $truth
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($dependencies,$parse,'production-declarations.cs')
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture,$parse,'memory-chest-fixture.cs')
)
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($file in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator)) {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file)
    }
)
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$build = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W1805', $trees, $refs, $opts)
$bytes = [IO.MemoryStream]::new()
try {
    $result = $build.Emit($bytes)
    if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
    $assembly = [Reflection.Assembly]::Load($bytes.ToArray())
    $entry = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true).GetMethod('Run')
    "PASS W18-05: C# 5 in memory; $($entry.Invoke($null,$null))"
} finally { $bytes.Dispose() }
