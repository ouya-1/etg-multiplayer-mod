#requires -Version 7.0
# Service, real host forwarding members and death codec compiled in memory. Unity drawing is simulated.
[CmdletBinding()]
param([ValidatePattern('^[0-9a-fA-F]{7,40}$')][string]$ReferenceCommit,
      [ValidateSet('EveryFrameGC','SkipCosmicRelease')][string]$Mutation)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$paths = @(
    'src/Presentation/EtgMultiplayerPlayerPresentation.cs',
    'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostExploration.cs',
    'src/Presentation/EtgMultiplayerHollowPresentation.cs',
    'src/Presentation/EtgMultiplayerModPresentationUi.cs',
    'src/Networking/EtgMultiplayerRoomFootprintWire.cs',
    'src/Networking/EtgMultiplayerPastSceneWire.cs',
    'src/Session/EtgMultiplayerModNetworkHeartbeat.cs',
    'src/Presentation/EtgMultiplayerPlayout.cs',
    'src/Runtime/EtgMultiplayerMod.cs',
    'src/Networking/EtgMultiplayerProtocol.cs'
) | ForEach-Object { Join-Path $root $_ }
$trees = @((New-TestInputIndex -SourceFiles $paths).Compilation.SyntaxTrees)
function Member($node,[string]$name) {
    $m = @($node.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    })
    if ($m.Count -ne 1) { throw "Missing/ambiguous $name in $($node.Identifier)" }
    return $m[0]
}
$exitUnit = $trees[0].GetRoot()
$exitNs = $exitUnit.Members[0]
if ($exitNs.Members.Identifier.ValueText -ccontains 'EtgMultiplayerPlugin' -or
    (Member $exitNs 'PlayerPresentationRuntime').Modifiers.ToString() -cne 'internal sealed') { throw 'Service ownership' }
if (@($exitNs.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    $_.Modifiers.ValueText -ccontains 'static' -and $_.Modifiers.ValueText -cnotcontains 'const'
}).Count) { throw 'Static presentation field' }
$hostUnit = $trees[1].GetRoot()
$imports = @($hostUnit.Usings | ForEach-Object ToString)
if (($imports -join '|') -cne 'using System.Collections.Generic;|using System.Reflection;|using System.Reflection.Emit;|using Dungeonator;|using HarmonyLib;|using UnityEngine;') { throw 'Host imports changed' }
$hostType = Member $hostUnit.Members[0] 'EtgMultiplayerPlugin'
$transpiler = Member $hostType 'GhostRoomProcessingTranspiler'
$ports = @($hostType.Members | Where-Object { $_.SpanStart -gt $transpiler.SpanStart })
$fields = @($ports | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.ValueText -cnotcontains 'const'
})
if ($fields.Count -ne 1 -or $fields[0].Declaration.Variables.Identifier.ValueText -cne 'playerPresentationRuntime' -or
    $fields[0].Modifiers.ToString() -cne 'private readonly') { throw 'Expected one readonly service per plugin' }
$bridges = ($ports | ForEach-Object ToString) -join [Environment]::NewLine
$ui = Member $trees[3].GetRoot().Members[0] 'NetworkPresentationUi'
# The fixture supplies the same peer history and material flag port for both
# the extracted candidate and the optional monolithic reference.
$uiDeps = ((@('PeerFloorMismatchSeconds','GhostFloorMismatchGraceSeconds','RestoreRemoteGhostFormMaterial') | ForEach-Object {
    (Member $ui $_).ToString()
}) -join [Environment]::NewLine).Replace('EtgMultiplayerPlugin.NetworkUiHost host, ', '').Replace(
    'host.peerFloorMismatchSince', 'peerFloorMismatchSince').Replace(
    'EtgMultiplayerPlugin.NetworkUiHost.RemoteSpecialFlagsId', 'RemoteSpecialFlagsId').Replace(
    'internal static void RestoreRemoteGhostFormMaterial(', 'private static void RestoreRemoteGhostFormMaterial(')
$runtime = Member $trees[8].GetRoot().Members[0] 'EtgMultiplayerPlugin'
$constants = (@('MaxPeers','MetalSkinShaderName') | ForEach-Object { (Member $runtime $_).ToString() }) -join [Environment]::NewLine
$peer = Member (Member $trees[6].GetRoot().Members[0] 'EtgMultiplayerPlugin') 'Peer'
$peerFields = (@('assignedSlot','floor','charIdentity','hasPos','hasIdentity','hasPoseSeq','poseSeq','remoteBodyHidden','remoteStealthed','remotePetting','remoteMetalSkin','remoteHollow','remoteCorpseFlags','remoteCorpseDeaths','remoteCorpseFloor','remoteOverrideAnimKind') | ForEach-Object { (Member $peer $_).ToString() }) -join [Environment]::NewLine
$flags = (Member (Member $trees[5].GetRoot().Members[0] 'PastSceneWire') 'ViewFlags').ToString()
$unknown = (Member (Member $trees[7].GetRoot().Members[0] 'PlayoutFrame') 'UnknownOverrideAnimKind').ToString()
$hollow = $trees[2].GetRoot().Members[0].ToString()
$footprint = $trees[4].GetRoot().Members[0].ToString()
$subject = 'PlayerPresentationRuntime'
if ($ReferenceCommit) {
    # Use the same assertions and native doubles against the original monolithic partial.
    $old = @(git -C $root show ("${ReferenceCommit}:src/Presentation/EtgMultiplayerPlayerPresentation.cs"))
    if ($LASTEXITCODE -ne 0) { throw "Cannot read presentation at $ReferenceCommit" }
    $oldIndex = New-TestInputIndex -VirtualSource @(@{Path='reference.cs';Text=($old -join [Environment]::NewLine)})
    $exitNs = $oldIndex.Compilation.SyntaxTrees[0].GetRoot().Members[0]
    if ((Member $exitNs 'EtgMultiplayerPlugin').Modifiers.ValueText -cnotcontains 'partial') { throw 'Expected pre-extraction reference' }
    $bridges = ''
    $subject = "reference plugin at $ReferenceCommit"
}
# Optional negative controls mutate only the production text compiled in memory.
if ($Mutation) {
    if ($ReferenceCommit) { throw 'Choose reference or candidate mutation, not both' }
    $from,$to = if ($Mutation -eq 'EveryFrameGC') {
        '(playerPresentationState.presentationTicks & 15) == 0','true'
    } else { 'port.ReleasePlayerCosmicBody(slot);','/* release omitted */' }
    $source = $exitNs.ToString()
    if ($source.Split([string[]]@($from),[StringSplitOptions]::None).Count -ne 2) { throw "Ambiguous mutation target: $Mutation" }
    $exitNs = $source.Replace($from,$to)
}
$fixture = @"
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using UnityEngine;
using Plugin = EtgMultiplayer.EtgMultiplayerPlugin;
using GC = EtgMultiplayer.PresentationHeapProbe;
$exitNs
$hollow
$footprint
namespace EtgMultiplayer {
    internal static class PresentationHeapProbe {
        internal static int reads;
        internal static long GetTotalMemory(bool forceCollection) {
            if(forceCollection) throw new Exception("unexpected forced collection");
            return 8L * ++reads;
        }
    }
    internal static class WireProtocol { $((Member (Member $trees[9].GetRoot().Members[0] 'WireProtocol') 'MaxPeers').ToString()) }
    public static class PastSceneWire { $flags }
    public static class PlayoutFrame { $unknown }
    internal static class ProjectileWire {
        internal static void WriteUInt32(byte[] b,int i,uint v) { BitConverter.GetBytes(v).CopyTo(b,i); }
    }
    public partial class EtgMultiplayerPlugin {
        $bridges
        $constants
        $uiDeps
        internal sealed class Peer { $peerFields }
        private sealed class CoopLife { public bool downed; }
        private sealed class PlayerVitals { public double damageTaken; public int deaths; }
        private bool IsClient=false, sessionStarted=true, HighlightTeammates=true, localDowned=false;
        private byte localPoseOverrideKind=0;
        private int myFloor=7, hostFloorCounter=4;
        private uint receivedCoopLifeRevision=0;
        private const int RemoteSpecialFlagsId=1;
        private Peer stalePeer=null;
        private bool RemotePoseFresh(Peer p) { return p!=stalePeer; }
        private readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
        private readonly Dictionary<int,GameObject> ghosts = new Dictionary<int,GameObject>();
        private readonly Dictionary<int,CoopLife> coopLives = new Dictionary<int,CoopLife>();
        private readonly Dictionary<int,PlayerVitals> playerVitals = new Dictionary<int,PlayerVitals>();
        private readonly Dictionary<int,float> peerFloorMismatchSince = new Dictionary<int,float>();
        private readonly PlayerVitals localVitals = new PlayerVitals();
        private PastSceneWire.ViewFlags pastSceneViewFlags=PastSceneWire.ViewFlags.None;
        private long ghostFrameNudges=1,ghostFrameWouldRestart=2;
        private long remoteOverrideColorApplied=3,remoteOverrideColorMissing=4,remoteOverrideColorChanges=5;
        private long remoteFlatColorApplied=6,remoteFlatColorMissing=7,remoteFlatColorChanges=8;
        private readonly bool[] guns=new bool[4],outlines=new bool[4],scarves=new bool[4];
        private int outlineFrames,meterFrames,lastTimingOrder;
        private float lastDt;
        private bool lastWarm;
        private int readsAtOutline,readsAtMeter;
        private void TickLocalOutline() { readsAtOutline=GC.reads; lastTimingOrder=1; }
        private void EnsureRemoteOutline(int slot,tk2dBaseSprite body,byte character) {}
        private void SetRemoteOutlineVisible(int slot,bool value) { outlines[slot]=value; }
        private void ApplyScarfVisibility(int slot,bool value) { scarves[slot]=value; }
        private bool SetRemoteGunVisualsVisible(Peer peer,GameObject g,bool value) {
            bool changed=guns[peer.assignedSlot]!=value; guns[peer.assignedSlot]=value; return changed;
        }
        private void RecordOutlineCpu(float ms,bool warm) {
            if(lastTimingOrder!=1) throw new Exception("outline sampling order");
            lastWarm=warm; outlineFrames++; lastTimingOrder=2;
        }
        private void TickMeterPresentation(float dt) {
            if(lastTimingOrder!=2) throw new Exception("meter before CPU sample");
            readsAtMeter=GC.reads; lastDt=dt; meterFrames++;
        }
        private string DescribeOutlines() { return "draw-probe"; }
        private readonly List<int> cosmicReleases = new List<int>();
        private void ReleasePlayerCosmicBody(int slot) { cosmicReleases.Add(slot); }
        private void ReleaseScarfMesh(int slot) { scarves[slot]=false; }
        private void ReleaseRemoteOutline(int slot,string reason,bool count) {
            if(reason!="peer-gone"||!count) throw new Exception("outline release arguments");
            outlines[slot]=false;
        }
        private Peer AddPeer(int slot,string name) {
            var p=new Peer {assignedSlot=slot,hasPos=true,hasIdentity=true,hasPoseSeq=true,poseSeq=10,
                floor=(ushort)(IsClient?myFloor:hostFloorCounter),charIdentity=(byte)slot};
            remotePlayers[slot]=p;
            var g=new GameObject(); g.body=new tk2dBaseSprite(); g.body.renderer.material.shader=new Shader(name);
            ghosts[slot]=g; playerVitals[slot]=new PlayerVitals(); return p;
        }
        private static int checks;
        private static readonly List<string> failures=new List<string>();
        private static void Check(bool pass,string what){checks++;if(!pass) failures.Add(what);}
        private static void Wire() {
            var host=new EtgMultiplayerPlugin(); var client=new EtgMultiplayerPlugin();
            host.localDowned=true; host.localPoseOverrideKind=OverrideAnimPaydayMask;host.localVitals.deaths=0x78563412;
            byte[] packet=new byte[96]; for(int i=0;i<packet.Length;i++)packet[i]=0xa5;
            packet[22]=0x34;packet[23]=0x12;byte[] expected=(byte[])packet.Clone();
            expected[91]=0x7f;expected[92]=0x12;expected[93]=0x34;expected[94]=0x56;expected[95]=0x78;
            host.WriteDeathPresentation(packet,new PlayerSpaceshipController {IsDarkSoulsHollow=true,UseArmorlessAnim=true,IsUsingAlternateCostume=true});
            Check(DeathPresentationOffset==91&&DeathPresentationSize==5&&DeathPresentationOffset+DeathPresentationSize==packet.Length,"death footer layout");
            Check(BitConverter.ToString(packet)==BitConverter.ToString(expected),"full packet equality including untouched prefix");
            var p=new Peer();IngestDeathPresentation(p,packet);
            Check(p.remoteHollow&&p.remoteCorpseFlags==0x7f&&p.remoteOverrideAnimKind==3&&p.remoteCorpseDeaths==0x78563412&&p.remoteCorpseFloor==0x1234,"ingest all death bits, floor and count");
            foreach(int length in new int[]{0,95,97}){
                IngestDeathPresentation(p,new byte[length]);Check(p.remoteOverrideAnimKind==byte.MaxValue&&p.remoteCorpseDeaths==0x78563412&&p.remoteCorpseFlags==0x7f,"reject length "+length);
            }
            IngestDeathPresentation(p,null);Check(p.remoteOverrideAnimKind==byte.MaxValue&&p.remoteHollow,"reject absent death footer");
            client.localVitals.deaths=-2;client.WriteDeathPresentation(packet,new PlayerController());
            Check(packet[91]==0&&packet[92]==0xfe&&packet[93]==0xff&&packet[94]==0xff&&packet[95]==0xff,"independent sender and signed deaths");
            host.WriteDeathPresentation(packet,null);
            Check(packet[91]==0&&packet[92]==0x12&&packet[95]==0x78,"absent local player suppresses all flag bits, not deaths");
        }
        private static void HeapSampling() {
            var owner=new EtgMultiplayerPlugin();
            GC.reads=0;
            for(int tick=1;tick<=17;tick++) {
                bool sampled=tick==1 || tick==17;
                int before=GC.reads, boundary=before+(sampled?1:0);
                owner.TickPresentation(0);
                Check(owner.readsAtOutline==boundary && owner.readsAtMeter==boundary &&
                      GC.reads==before+(sampled?2:0),"GC sampling cadence at tick "+tick);
                if(tick==16 || tick==17) {
                    int samples=tick==16?1:2;
                    Check(owner.DescribePresentation().Contains(":ticks"+tick+":alloc"+(8*samples)+"/"+samples+" "),
                          "GC sample count and delta at tick "+tick);
                }
            }
        }
        private static void Visibility() {
            Time.unscaledTime=20;GameManager.Instance=new GameManager();
            var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();b.IsClient=true;
            var p=a.AddPeer(1,"A1");var q=a.AddPeer(2,"A2");var peerB=b.AddPeer(1,"B1");
            Check(a.TickPresentation(.1f)==2&&b.TickPresentation(.25f)==1,"both registries and host/client floor");
            var s=a.PresentationFor(1);var t=a.PresentationFor(2);var u=b.PresentationFor(1);
            Check(s!=t&&s!=u&&s.reasonRevision!=u.reasonRevision&&s.reasonRevision!=t.reasonRevision,"per-peer and per-plugin state identity");
            Check(s.reasons==0&&t.reasons==0&&u.reasons==0&&a.guns[1]&&a.guns[2]&&b.guns[1],"warm healthy peer drawing");
            Check(a.lastWarm&&a.meterFrames==1&&a.outlineFrames==1&&a.lastDt==.1f,"timing and meter order");
            a.playerOutlineColdFrameMarker.Mark();b.TickPresentation(0);a.TickPresentation(0);
            Check(!a.lastWarm&&b.lastWarm&&!a.playerOutlineColdFrameMarker.IsMarked,"outline cold belongs to one instance and clears after sampling");
            a.TickPresentation(0);Check(a.lastWarm,"next frame warm");
            p.remoteBodyHidden=true;p.poseSeq=12;p.remoteStealthed=true;
            a.coopLives[1]=new CoopLife{downed=true};a.receivedCoopLifeRevision=31;a.TickPresentation(0);
            Check(s.visible&&!a.guns[1]&&a.outlines[1]&&a.scarves[1]&&a.guns[2],"downed is informational, gun hides immediately");
            Check((s.reasons&(4|8|16))==(4|8|16)&&s.reasonRevision[2]==12&&s.reasonRevision[3]==31,"separate pose, life and stealth stamps");
            Time.unscaledTime=20.34f;a.TickPresentation(0);Check(s.visible,"hide grace before threshold");
            Time.unscaledTime=20.36f;a.TickPresentation(0);Check(!s.visible&&!a.outlines[1]&&!a.scarves[1]&&t.visible,"continuous hidden after grace; neighbor unchanged");
            p.poseSeq=11;p.remoteBodyHidden=false;p.remoteStealthed=false;a.TickPresentation(0);
            Check((s.reasons&(4|8|16))==(4|8|16)&&s.reasonRevision[2]==12&&s.reasonRevision[3]==31&&!s.visible&&!a.guns[1],"late visible pose cannot clear hide/downed or revive gun");
            p.poseSeq=13;a.TickPresentation(0);Check(s.visible&&(s.reasons&8)!=0&&!a.guns[1]&&s.reasonRevision[2]==13,"new pose can reveal a downed body, not gun");
            a.coopLives[1].downed=false;a.receivedCoopLifeRevision=32;a.TickPresentation(0);
            Check(a.guns[1]&&(s.reasons&8)==0&&s.reasonRevision[3]==32,"new life revision recovers");
            GameManager.Instance.IsLoadingLevel=true;a.TickPresentation(0);
            Check((s.reasons&32)!=0&&(t.reasons&32)!=0&&s.visible&&t.visible,"unready is recorded, not disappearance");
            GameManager.Instance=null;a.TickPresentation(0);Check((s.reasons&32)!=0&&s.visible,"absent game manager");
            GameManager.Instance=new GameManager();a.sessionStarted=false;a.TickPresentation(0);Check((s.reasons&32)!=0,"pre-session readiness");
            a.sessionStarted=true;a.TickPresentation(0);Check((s.reasons&32)==0,"readiness restored");
            q.floor=99;q.poseSeq=30;Time.unscaledTime=30;a.TickPresentation(0);
            Time.unscaledTime=30.39f;a.TickPresentation(0);Check((t.reasons&1)==0,"floor mismatch grace");
            Time.unscaledTime=30.41f;a.TickPresentation(0);Check((t.reasons&1)!=0&&t.visible,"link loss begins independent hide grace");
            Time.unscaledTime=30.77f;a.TickPresentation(0);Check(!t.visible&&s.visible&&u.visible,"only wrong-floor peer hidden");
            q.floor=4;q.poseSeq++;a.TickPresentation(0);Check(t.visible&&(t.reasons&1)==0,"same floor reappears immediately");
            a.stalePeer=p;p.poseSeq++;a.TickPresentation(0);Check((s.reasons&1)!=0&&(t.reasons&1)==0,"freshness port routed to right peer");
            a.stalePeer=null;p.poseSeq++;a.TickPresentation(0);
            a.pastSceneViewFlags=PastSceneWire.ViewFlags.Ark|PastSceneWire.ViewFlags.GunsHidden;a.TickPresentation(0);
            Check(s.visible&&t.visible&&!a.guns[1]&&!a.guns[2],"Ark hides guns but not bodies");
            a.pastSceneViewFlags|=PastSceneWire.ViewFlags.AllPlayersHidden;a.TickPresentation(0);Check(!s.visible&&!t.visible,"Ark hides all bodies");
            a.pastSceneViewFlags=PastSceneWire.ViewFlags.None;p.remotePetting=true;a.HighlightTeammates=false;a.TickPresentation(0);
            Check(s.visible&&t.visible&&!a.guns[1]&&a.guns[2]&&!a.outlines[1]&&a.scarves[1],"petting and teammate highlight are distinct gates");
            b.TickPresentation(0);Check(b.guns[1]&&u.visible&&u.reasons==0&&peerB.floor==7,"other client untouched");
            Check(a.DescribePresentation().Contains("bodyOverride=3/4/5 bodyFlat=6/7/8 draw-probe"),"diagnostic projection");
            a.ghosts.Remove(2);Check(a.TickPresentation(0)==1&&t.applied>0,"missing ghost not applied");
        }
        private static void HurtAndRelease() {
            var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();var p=a.AddPeer(1,"pilot");
            a.AddPeer(2,"marine");b.AddPeer(1,"other");Time.unscaledTime=40;a.TickPresentation(0);b.TickPresentation(0);
            var s=a.PresentationFor(1);var t=a.PresentationFor(2);var u=b.PresentationFor(1);
            var body=a.BodySpriteFor(1,a.ghosts[1]);var otherBody=b.BodySpriteFor(1,b.ghosts[1]);
            var mat=body.renderer.material;var original=mat.shader;var otherShader=otherBody.renderer.material.shader;
            a.playerVitals[1].damageTaken=1;a.TickPresentation(0);
            Check(s.flashes==1&&s.hurtTriggeredAt==40&&s.hurtFlashUntil==40f+.14f&&s.hurtBlinkUntil==40f+.85f&&s.flashUntil==40.25f&&t.flashes==0&&u.flashes==0,"vitals start flash, blink and sound only on hit peer");
            Check(AkSoundEngine.calls==1&&AkSoundEngine.last==a.ghosts[1]&&body.color==new Color(1f,.55f,.55f,1f),"native hurt sound target and tint");
            a.TriggerRemoteHurtPresentation(1);a.TriggerRemoteHurtPresentation(-1);a.TriggerRemoteHurtPresentation(4);
            Check(s.flashes==1&&AkSoundEngine.calls==1&&a.remotePresentations.Count==2,"dedupe and out-of-range hurt");
            Time.unscaledTime=40.11f;a.TickPresentation(0);Check(!body.renderer.enabled&&!a.guns[1]&&a.guns[2],"hurt blink reaches body and gun");
            Time.unscaledTime=40.2f;a.playerVitals[1].damageTaken=1.0005;a.TickPresentation(0);Check(s.flashes==1,"sub-threshold damage does not retrigger");
            a.TriggerRemoteHurtPresentation(1);Check(s.flashes==2&&AkSoundEngine.calls==2,"after dedupe interval accepted");
            Time.unscaledTime=42;a.TickPresentation(0);Check(body.renderer.enabled&&body.color==Color.white&&a.guns[1],"flash and blink end independently of vitals packets");
            p.remoteMetalSkin=true;p.remoteHollow=true;mat.flags=new Vector4(0.2f,0.3f,0.4f,0.5f);a.TickPresentation(0);
            var trail=s.hollowTrail;
            Check(mat.shader==ShaderCache.metal&&a.metalSkinOriginalShader[1]==original&&a.metalSkinLast[1],"remember actual original shader per slot");
            Check(mat.flags.z==1f&&trail!=null&&trail.emitting&&otherBody.renderer.material.shader==otherShader&&!b.metalSkinLast.ContainsKey(1),"hollow trail and metal don't cross plugin");
            p.remoteMetalSkin=false;a.TickPresentation(0);Check(mat.shader==original&&!a.metalSkinOriginalShader.ContainsKey(1)&&!a.metalSkinLast[1],"disabling metal restores exact shader, not a default");
            p.remoteMetalSkin=true;a.TickPresentation(0);
            s.ghostMaterial=mat;s.ghostShaderFlag=mat.flags.x;mat.flags.x=1;
            var retained=mat;var removed=trail.gameObject;int destroyed=UnityEngine.Object.destroyCalls;
            a.ReleasePresentation(-1);a.ReleasePresentation(1);a.ReleasePresentation(1);
            Check(a.cosmicReleases.Count==2 && a.cosmicReleases[0]==1 && a.cosmicReleases[1]==1 &&
                  b.cosmicReleases.Count==0,"cosmic release forwarded to the owning instance and slot");
            Check(!a.remotePresentations.ContainsKey(1)&&!a.lastFlashDamage.ContainsKey(1)&&!a.metalSkinLast.ContainsKey(1)&&!a.metalSkinOriginalShader.ContainsKey(1),"release removes slot state twice safely");
            Check(s.ghostMaterial==null&&s.hollowMaterial==null&&s.hollowTrail==null&&mat.flags.x==.2f&&mat.flags.z==.4f&&mat.flags.y==.3f&&mat.flags.w==.5f,"release restores only owned ghost and hollow channels");
            Check(UnityEngine.Object.destroyCalls==destroyed+1&&UnityEngine.Object.lastDestroyed==removed,"double release destroys owned trail once");
            Check(a.PresentationFor(2)==t&&b.PresentationFor(1)==u&&otherBody.renderer.material.shader==otherShader,"release isolated from neighbor and other instance");
            var replacement=a.AddPeer(1,"new-body");Time.unscaledTime=50;a.TickPresentation(0);var next=a.PresentationFor(1);
            Check(next!=s&&next.visible&&next.flashes==0&&next.hurtTriggeredAt<0&&a.guns[1],"same seat starts fresh");
            var newMat=a.BodySpriteFor(1,a.ghosts[1]).renderer.material;var newShader=newMat.shader;
            replacement.remoteMetalSkin=true;a.TickPresentation(0);replacement.remoteMetalSkin=false;a.TickPresentation(0);
            Check(newMat.shader==newShader&&newShader!=original&&otherBody.renderer.material.shader==otherShader,"no shader contamination on next seat/body");
            Check(retained.shader==original,"release while metal is active must restore the retained old material");
        }
        public static string Probe() {
            Wire(); HeapSampling(); Visibility(); HurtAndRelease();
            return "checks="+checks+" passed="+(checks-failures.Count)+" failed="+failures.Count+(failures.Count==0?"":" :: "+String.Join(" | ",failures.ToArray()));
        }
    }
}
namespace UnityEngine {
    public class Object {
        public static int destroyCalls; public static GameObject lastDestroyed;
        public static void Destroy(GameObject o) { destroyCalls++;lastDestroyed=o; }
    }
    public sealed class GameObject:Object {
        public string name="PlayerSprite"; public tk2dBaseSprite body;
        public T GetComponentInChildren<T>(bool inactive) where T:class { return body as T; }
        public T[] GetComponentsInChildren<T>(bool inactive) where T:class { return new T[0]; }
    }
    public sealed class Shader { public string name;public Shader(string name){this.name=name;} }
    public sealed class Material {
        public Shader shader;public Vector4 flags;
        public bool HasProperty(string key){return key=="_SpecialFlags";}
        public Vector4 GetVector(string key){return flags;} public void SetVector(string key,Vector4 v){flags=v;}
        public Vector4 GetVector(int id){return flags;} public void SetVector(int id,Vector4 v){flags=v;}
    }
    public sealed class Renderer {public bool enabled=true;public Material material=new Material();}
    public struct Color {
        private float r,g,b,a;public Color(float r,float g,float b,float a){this.r=r;this.g=g;this.b=b;this.a=a;}
        public static Color white{get{return new Color(1,1,1,1);}}
        public static bool operator==(Color l,Color r){return l.r==r.r&&l.g==r.g&&l.b==r.b&&l.a==r.a;}
        public static bool operator!=(Color l,Color r){return !(l==r);}
        public override bool Equals(object other){return other is Color&&(Color)other==this;} public override int GetHashCode(){return r.GetHashCode();}
    }
    public struct Vector4 {public float x,y,z,w;public Vector4(float x,float y,float z,float w){this.x=x;this.y=y;this.z=z;this.w=w;}}
    public static class Mathf {public static int FloorToInt(float f){return (int)Math.Floor(f);}}
    public static class Time {public static float unscaledTime;}
}
public class PlayerController {
    public bool IsDarkSoulsHollow,UseArmorlessAnim,IsUsingAlternateCostume,PlayerIsRatTransformed;
    public tk2dSpriteAnimation OverrideAnimationLibrary;
}
public class PlayerSpaceshipController:PlayerController {}
public class tk2dSpriteAnimation {public string name;public tk2dSpriteAnimationClip[] clips;}
public class tk2dSpriteAnimationClip {
    public enum WrapMode { Once,LoopSection } public WrapMode wrapMode;public int loopStart;public object[] frames;public string name;
}
public class tk2dSpriteAnimator {
    public GameObject gameObject=new GameObject();public tk2dSpriteAnimation Library;
    public T GetComponent<T>() where T:class {return gameObject.body as T;}
}
public class tk2dBaseSprite {public Renderer renderer=new Renderer();public Color color=Color.white;public bool usesOverrideMaterial;}
public class GameManager {public static GameManager Instance=new GameManager();public bool IsLoadingLevel;}
public static class ShaderCache {
    public static Shader metal=new Shader("Brave/ItemSpecific/MetalSkinShader");
    public static Shader Acquire(string name){return name==metal.name?metal:null;}
}
public class PickupObject {}
public class RatBootsItem:PickupObject {public tk2dSpriteAnimation RatAnimationLibrary;}
public class BulletArmorItem:PickupObject {public tk2dSpriteAnimation knightLibrary;}
public class BankMaskItem:PickupObject {public tk2dSpriteAnimation OverrideAnimLib;}
public class PickupObjectDatabase {public static PickupObjectDatabase Instance;public List<PickupObject> Objects;}
public class PlayerShotAfterImage {
    public GameObject gameObject=new GameObject();public tk2dBaseSprite source;public bool emitting;
    public static PlayerShotAfterImage CreateHollow(tk2dBaseSprite b){return new PlayerShotAfterImage{source=b};}
}
public static class AkSoundEngine {
    public static int calls;public static GameObject last;
    public static void PostEvent(string key,GameObject g){if(key=="Play_CHR_general_hurt_01"){calls++;last=g;}}
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5'
$result=[EtgMultiplayer.EtgMultiplayerPlugin]::Probe()
"Offline C#5 $subject; candidate owner/host imports checked; $result"
if ($result -cnotmatch '\bfailed=0\b') { throw "Presentation contract failed: $result" }
