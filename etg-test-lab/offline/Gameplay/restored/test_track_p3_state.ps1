#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$inputs = foreach ($unit in 'EnemyStatus','MimicBeam','Bosses','BossRoomViewLeaseCore','MeduziIntroCore','BossWall','BossSilentIntro','ModEnemyLifecycle') {
    Join-Path $root "src/Gameplay/Combat/EtgMultiplayer$unit.cs"
}
$inputs += Join-Path $root 'src/Presentation/EtgMultiplayerReplicaParts.cs'
$inputs += Join-Path $root 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerBeholsterChildren.cs'
$index = New-TestInputIndex -SourceFiles $inputs
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$members = @(
    foreach ($type in 'EnemyStatusState','MimicBeamState','BossesState') {
        (Get-TestMember -Index $index -Id "T:$plugin.$type").Source
    }
    foreach ($field in 'enemyStatusState','EnemyStatusSendLimit','EnemyStatusRecordSize','enemyStatusPending','enemyStatusSequenceSeen',
        'enemyFlashByEntity','enemyFlashSeqSeen','enemyStatusVfxByEntity','enemyStates','mimicBeamState','mimicBeamViews','mimicBeamReplay',
        'mimicBeamPending','mimicBeamIdle','hostMimicBeamCandidates','hostMimicBeams','hostMimicBeamShooters','mimicBeamSendSlots',
        'bossesState','bossRoomViewLease','meduziIntroCore','bossReplicaPartCadence','bossCameraLeaseApplied','bossCameraLeaseAppliedPosition',
        'bossCameraLeaseSavedPosition','bossHostManualCamera','bossHostSpotlight','bossHostBlankLimited','bossCombatViewSavedFuseBomb',
        'bossCombatViewAppliedFuseBomb','bossIntroSprites','bossIntroMaterialLogged','bossSendNoBarLogged','bossSendSeenIds',
        'bossIntroMaterialUnavailableLogged','bossIntroNoMaterialLogged','bossIntroFlagsSeen','clientBossIntroFrames','bossBarSignature',
        'bossBarHealth','bossBarRoom','bossFrames','incomingBossFrames','shownBossPortraits','bossSequence','bossReceivedAt',
        'bossPitTilesAppliedRoom','clientBossPlayCandidates','clientGunjurerSpins','hostBossCandidates','hostBossFrames',
        'hostBossStateClearRemaining','bossSendTimer') {
        (Get-TestMember -Index $index -Id "F:$plugin.$field").Source
    }
    foreach ($method in 'ResetEnemyStatusState','ClearMimicBeams','ClearMimicBeamScratch','ClearHostBossState','ClearBossState') {
        $reset = Get-TestMember -Index $index -Id "M:$plugin.$method"
        $reset.Source
    }
    $release = @($reset.Node.Parent.Members | Where-Object { $_.Identifier.ValueText -ceq 'ReleaseBossCombatViewLease' })
    if ($release.Count -ne 1) { throw 'Missing combat-view lease release' }
    $release[0].ToString()
)
$wire = foreach ($unit in 'PacketSlice','Protocol','ReliableStream','EnemyStatusWire') {
    $source = [IO.File]::ReadAllText((Join-Path $root "src/Networking/EtgMultiplayer$unit.cs"))
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    if ($tree.GetRoot().ContainsDiagnostics) { throw "P3 wire fixture syntax: $unit" }
    $tree.GetRoot().Members[0].ToString()
}
$code = @"
using System;
using System.Collections.Generic;
using System.Text;
$($wire -join [Environment]::NewLine)
namespace EtgMultiplayer {
class AIActor {}
class Minimap {
    public bool TemporarilyPreventMinimap, visible=true;
    public void ToggleMinimap(bool value){ visible=value; }
}
struct IntVector2 { public int x; public static readonly IntVector2 Zero=new IntVector2(); }
$((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.BossRoomViewLeaseCore').Source)
$((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.MeduziIntroCore').Source)
static class ReplicaPartsOrchestrator {
$((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.ReplicaPartsOrchestrator.BossReplicaPartSendCadenceCore').Source)
}
public class ResetProbe {
$($members -join [Environment]::NewLine)
"@
$code += @'
    static int checks, vectors;
    static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);checks++;}
    static void VerifyPacket(byte[] bytes,bool accepted){
        var padded=new byte[bytes.Length+8];
        Array.Copy(bytes,0,padded,3,bytes.Length);
        Check(EnemyStatusWire.Validate(new PacketSlice(bytes))==accepted,"0x8B whole vector "+vectors);
        Check(EnemyStatusWire.Validate(new PacketSlice(padded,3,bytes.Length))==accepted,"0x8B offset vector "+vectors);
        vectors++;
    }
    static void StatusWire(){
        for(int size=0;size<8;size++)VerifyPacket(new byte[size],false);
        foreach(int count in new[]{0,1,59,60,61,68}){
            byte[] packet=new byte[8+count*17];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic),packet,4);
            packet[4]=0x8b;packet[5]=239;packet[6]=(byte)count;packet[7]=WireProtocol.Revision;
            VerifyPacket(packet,count<=60);
            foreach(int offset in new[]{0,4,6,7}){
                packet[offset]^=1;VerifyPacket(packet,false);packet[offset]^=1;
            }
            if(count>0){
                packet[packet.Length-1]=2;VerifyPacket(packet,count<=60);
                packet[packet.Length-1]=3;VerifyPacket(packet,false);
                packet[packet.Length-1]=0;
                Array.Copy(BitConverter.GetBytes(-2),0,packet,packet.Length-5,4);VerifyPacket(packet,false);
                Array.Copy(BitConverter.GetBytes(-1),0,packet,packet.Length-5,4);VerifyPacket(packet,count<=60);
            }
            Array.Resize(ref packet,packet.Length-1);VerifyPacket(packet,false);
            Array.Resize(ref packet,packet.Length+2);VerifyPacket(packet,false);
        }
    }

    const int MaxPeers=WireProtocol.MaxPeers;
    class Sprite {} class SpriteRenderer {} class GameActorEffect {} class ClientDawnCharge {}
    class EnemyStatusSample {} class PendingEnemyStatus {} class EnemyStatusVfx {}
    class EnemyFlashState { public float elapsed; }
    class EnemyState { public AIActor actor; }
    int eliteResets;
    readonly List<AIActor> restored=new List<AIActor>();
    readonly HashSet<int> removed=new HashSet<int>();
    void ResetEnemyEliteMarkers(){eliteResets++;}
    void RestoreEnemyFlash(AIActor actor,EnemyFlashState flash){restored.Add(actor);}
    void DropEnemyStatusVfx(int key){Check(enemyStatusVfxByEntity.Remove(key) && removed.Add(key),"drop active VFX once");}
    void StatusReset(){
        var actor=new AIActor();
        enemyStates[1]=new EnemyState{actor=actor};
        enemyFlashByEntity[1]=new EnemyFlashState{elapsed=0};
        enemyFlashByEntity[2]=new EnemyFlashState{elapsed=1};
        enemyFlashByEntity[3]=new EnemyFlashState{elapsed=-1};
        enemyFlashSeqSeen[1]=3;enemyStatusSequenceSeen[2]=4;enemyStatusPending[2]=new PendingEnemyStatus();
        enemyStatusVfxByEntity[1]=new EnemyStatusVfx(); enemyStatusVfxByEntity[2]=new EnemyStatusVfx();
        var state=enemyStatusState;
        state.VfxScratch.Add(99);state.LastSent[1]=new EnemyStatusSample();state.DawnCharges.Add(new ClientDawnCharge());
        state.PendingTimer=state.RefreshTimer=state.ErrorLogAt=2;state.Sequence=9;
        state.BaselineBindings[0]=3;state.BaselineBindings[MaxPeers]=7;
        ResetEnemyStatusState();
        Check(state.ErrorLogAt==0 && state.PendingTimer==0 && state.RefreshTimer==0 && state.Sequence==0,"status timers and sequence");
        Check(state.LastSent.Count==0 && state.DawnCharges.Count==0 && state.BaselineBindings[0]==0 && state.BaselineBindings[MaxPeers]==0,"status cache");
        Check(enemyStatusPending.Count==0 && enemyStatusSequenceSeen.Count==0 && eliteResets==1,"pending and elite");
        Check(restored.Count==2 && restored.Contains(actor) && restored.Contains(null) && enemyFlashByEntity.Count==0 && enemyFlashSeqSeen.Count==0,"flash active/missing actor vs inactive");
        Check(removed.SetEquals(new[]{1,2}) && enemyStatusVfxByEntity.Count==0 && state.VfxScratch.Count==0,"VFX detach");
        ResetEnemyStatusState();
        Check(restored.Count==2 && removed.Count==2 && state.enemyStatusApplied==7,"no second restore or lifetime counter loss");
    }

    class MimicBeamTemplate {} class HostMimicBeam {} class AIBeamShooter {} class MimicBeamPending {}
    class MimicBeamSendScratch {} struct StatusLogSample {}
    static class MimicBeamWire { public class Replay {public bool dirty;public void Clear(){dirty=false;}} }
    class Renderer { public bool enabled=true; }
    class MimicBeamView { public Renderer renderer; public object gameObject, mesh, material; }
    static class UnityEngine {
        public static class Object {
            public static readonly List<object> destroyed=new List<object>();
            public static void Destroy(object value){destroyed.Add(value);}
        }
    }
    void BeamReset(){
        var view=new MimicBeamView{renderer=new Renderer(),gameObject=new object(),mesh=new object(),material=new object()};
        mimicBeamViews.Add(1,view);mimicBeamViews.Add(2,new MimicBeamView());
        mimicBeamSendSlots[0]=new MimicBeamSendScratch();mimicBeamReplay.dirty=true;
        mimicBeamPending[1]=new MimicBeamPending();mimicBeamIdle.Add(new MimicBeamPending());
        hostMimicBeams[1]=new HostMimicBeam();hostMimicBeamShooters[new AIBeamShooter()]=1;hostMimicBeamCandidates.Add(1);
        var state=mimicBeamState;
        state.mimicBeamScratchEpoch=17;state.mimicBeamPendingBytes=state.mimicBeamIdleBytes=42;
        state.mimicBeamSent=state.mimicBeamReceived=state.mimicBeamRejected=state.mimicBeamDropped=1;
        state.mimicBeamTemplate=state.beholsterBeamTemplate=state.metalGearRatBeamTemplate=new MimicBeamTemplate();
        state.genericBeamTemplates.Add("sample",state.mimicBeamTemplate);
        state.mimicBeamSampleTimer=1;state.mimicBeamRejHasUvExtrema=true;state.mimicBeamRejMaxU=4;
        state.mimicBeamPendingExpired.Add(1);state.mimicBeamPendingRemoved.Add(2);state.mimicBeamExpired.Add(3);state.mimicBeamOwnerRemoved.Add(4);
        ClearMimicBeams();
        var destroyed=UnityEngine.Object.destroyed;
        Check(!view.renderer.enabled && destroyed.Count==3 && destroyed.Contains(view.gameObject) && destroyed.Contains(view.mesh) && destroyed.Contains(view.material),"beam view disposal");
        Check(mimicBeamViews.Count==0 && mimicBeamIdle.Count==0 && mimicBeamPending.Count==0 && !mimicBeamReplay.dirty,"beam queues");
        Check(state.mimicBeamPendingBytes==0 && state.mimicBeamIdleBytes==0 && state.mimicBeamSequence==0 && state.mimicBeamSampleTimer==0,"beam epoch data");
        Check(state.mimicBeamPendingRemoved.Count+state.mimicBeamPendingExpired.Count+state.mimicBeamExpired.Count+state.mimicBeamOwnerRemoved.Count==0,"retired owners");
        Check(state.mimicBeamScratchEpoch==18 && mimicBeamSendSlots[0]==null,"invalidate active send leases");
        Check(hostMimicBeams.Count==0 && hostMimicBeamShooters.Count==0 && hostMimicBeamCandidates.Count==0,"host beams");
        Check(state.mimicBeamTemplate==null && state.beholsterBeamTemplate==null && state.metalGearRatBeamTemplate==null && state.genericBeamTemplates.Count==0,"templates");
        Check(state.mimicBeamSent==0 && state.mimicBeamReceived==0 && state.mimicBeamRejected==0 && state.mimicBeamDropped==0 && !state.mimicBeamRejHasUvExtrema && state.mimicBeamRejMaxU==0,"diagnostics");
        ClearMimicBeams();Check(destroyed.Count==3,"no double destroy");
    }

    class ParticleSystem {} class HealthHaver {} class BossFrame {} class RoomHandler {} class ClientBossPlayCandidate {}
    class GameUIBossHealthController {} class tk2dSprite {}
    struct Vector3 {
        public int position;
        public static bool operator ==(Vector3 left,Vector3 right){return left.position==right.position;}
        public static bool operator !=(Vector3 left,Vector3 right){return !(left==right);}
    }
    class GameManager {
        public static GameManager Instance;
        public static bool HasInstance {get{return Instance!=null;}}
        public CameraController MainCameraController;
    }
    class CameraController {
        public Vector3 OverridePosition;
        public bool ManualControl,LockToRoom,PreventFuseBombAimOffset;
        public int tracking, manualCalls;
        public void SetManualControl(bool enabled,bool unused){ManualControl=enabled;manualCalls++;}
        public void StartTrackingPlayer(){tracking++;}
    }
    bool IsClient;
    readonly List<int> clientBossFocus=new List<int>();
    readonly List<string> effects=new List<string>();
    const int ZoomLeaseBossCombat=1;
    void ClearDragunHeadFocus(){effects.Add("focus");}
    void ClearSilentBossIntros(){effects.Add("silent");}
    void ResetTerminalCoordination(){effects.Add("terminal");}
    void ClearPastScene(){effects.Add("past");}
    void ClearClientPilotPastPlay(){effects.Add("pilot");}
    void EndClientBossIntro(){effects.Add("intro");}
    void ClearBossDeathView(){effects.Add("death");}
    void ClearBossChildren(){effects.Add("children");}
    void ClearGunonReplays(){effects.Add("gunon");}
    void ClearGuideReplays(){effects.Add("guide");}
    void ClearConvictReplays(){effects.Add("convict");}
    void ClearHelicopterDeaths(){effects.Add("helicopter");}
    void ClearMeduziVisuals(){effects.Add("meduzi");}
    void ClearGullIntroPresentation(){effects.Add("gull");}
    void ClearBossMusicState(){effects.Add("music");}
    void ClearBossDialogues(){effects.Add("dialogues");}
    void ClearBossActorVisuals(){effects.Add("actors");}
    void ClearLichCosmic(){effects.Add("lich");}
    void ReleaseZoomLease(int id,CameraController camera,bool active,bool yielded){Check(id==ZoomLeaseBossCombat && !active && !yielded,"release zoom");effects.Add("release");}
    void ResetCameraZoomLeases(){effects.Add("zoom");}
    void DestroyBossIntroActors(int id){Check(bossIntroSprites.Remove(id),"intro sprite once");}
    void ClearBossBars(){effects.Add("bars");}
    void ApplyBossRoomPitTiles(RoomHandler room,bool blocked){Check(room!=null && room==bossPitTilesAppliedRoom && !blocked,"pit room release");effects.Add("pit");}
    void ClearClientDragunSpotlight(){effects.Add("spotlight");}
    void ClearClientDemonWallPlay(){effects.Add("wall");}
    void ClearClientBossArenaPlay(){effects.Add("arena");}
    void ClearClientBossBlankLimiter(){effects.Add("blank");}

    void IntroLeases(){
        var actor=new AIActor(); AIActor taken; int id;
        meduziIntroCore.Begin(actor,4);
        Check(meduziIntroCore.Matches(4) && !meduziIntroCore.Matches(5) && meduziIntroCore.Actor==actor,"intro identity");
        Check(meduziIntroCore.TryTake(out taken,out id) && taken==actor && id==4 && !meduziIntroCore.Started && meduziIntroCore.Actor==null,"intro detach");
        Check(!meduziIntroCore.TryTake(out taken,out id),"intro re-entry");
        foreach(bool prior in new[]{true,false}){
            var map=new Minimap{TemporarilyPreventMinimap=prior};
            bossRoomViewLease.BeginIntroMinimap(map);
            Check(!map.visible && map.TemporarilyPreventMinimap && bossRoomViewLease.HasIntroMinimap,"suppress map");
            bossRoomViewLease.EndIntroMinimap();
            Check(map.TemporarilyPreventMinimap==prior && !bossRoomViewLease.HasIntroMinimap,"restore map flag");
        }
        bossRoomViewLease.BeginIntroMinimap(null);bossRoomViewLease.EndIntroMinimap();
        Check(!bossRoomViewLease.HasIntroMinimap,"absent map");
        Check(bossReplicaPartCadence.AdvanceIfDue(0) && !bossReplicaPartCadence.AdvanceIfDue(.049f) && bossReplicaPartCadence.AdvanceIfDue(.002f),"replica cadence");
    }
    void BossReset(bool client,bool cameraPresent,bool samePosition,bool savedManual,bool hostManual,bool manual,bool hasBars,bool hasPit){
        IsClient=client;
        var camera=new CameraController{ManualControl=manual,LockToRoom=true,PreventFuseBombAimOffset=true};
        camera.OverridePosition.position=samePosition ? 4 : 9;
        GameManager.Instance=cameraPresent ? new GameManager{MainCameraController=camera} : null;
        bossCameraLeaseApplied=true;bossCameraLeaseAppliedPosition.position=4;bossCameraLeaseSavedPosition.position=2;
        bossesState.bossCameraLeaseSavedManual=savedManual;bossHostManualCamera=hostManual;
        bossesState.bossCombatViewAppliedLockToRoom=true;bossCombatViewAppliedFuseBomb=true;
        bossesState.bossHostLockToRoom=bossesState.bossHostPitTilesBlocked=bossHostSpotlight=bossHostBlankLimited=true;
        Check(bossRoomViewLease.TryAcquireCombatView() && !bossRoomViewLease.TryAcquireCombatView(),"exclusive view");
        bossRoomViewLease.BlockPitTiles(new IntVector2{x=7});
        if(hasPit)bossPitTilesAppliedRoom=new RoomHandler();
        if(hasBars)bossBarSignature.Add(1);
        bossBarRoom=new RoomHandler();bossBarHealth.Add(new HealthHaver(),new GameUIBossHealthController());
        bossSequence=99;bossReceivedAt=3;bossFrames[1]=new BossFrame();incomingBossFrames[1]=new BossFrame();shownBossPortraits.Add(2);
        hostBossCandidates[1]=new EnemyState();hostBossFrames.Add(new BossFrame());bossSendTimer=1;hostBossStateClearRemaining=3;
        bossIntroSprites[1]=new tk2dSprite();bossIntroSprites[2]=new tk2dSprite();clientBossIntroFrames=6;
        clientBossPlayCandidates[1]=new ClientBossPlayCandidate();clientGunjurerSpins[1]=new EnemyState();clientBossFocus.Add(1);
        effects.Clear();
        ClearBossState();
        bool restore=cameraPresent && (samePosition || !savedManual || !hostManual);
        Check(camera.OverridePosition.position==(restore?2:samePosition?4:9) && camera.tracking==(restore?1:0),"camera owner vs external override");
        Check(camera.manualCalls==(restore && manual?1:0) && camera.ManualControl==(manual && !restore),"manual release");
        Check(!bossCameraLeaseApplied && !bossHostManualCamera && !bossRoomViewLease.CombatViewApplied && !bossRoomViewLease.TryReleaseCombatView(),"view leases released");
        Check(!cameraPresent || (!camera.LockToRoom && !camera.PreventFuseBombAimOffset),"restore view settings");
        Check(!bossRoomViewLease.PitTilesBlocked && bossRoomViewLease.PitTilesRoom.x==0 && bossPitTilesAppliedRoom==null && effects.Contains("pit")==hasPit,"pit reset");
        Check(!bossesState.bossHostLockToRoom && !bossesState.bossHostPitTilesBlocked && !bossHostSpotlight && !bossHostBlankLimited,"host flags");
        Check(effects.Contains("bars")== (client && hasBars) && bossBarSignature.Count==0 && bossBarHealth.Count==0 && bossBarRoom==null,"client-only bars");
        Check(bossSequence==0 && bossReceivedAt==-100 && bossFrames.Count==0 && incomingBossFrames.Count==0 && shownBossPortraits.Count==0,"boss frames");
        Check(hostBossCandidates.Count==0 && hostBossFrames.Count==0 && bossSendTimer==0 && hostBossStateClearRemaining==0 && bossReplicaPartCadence.AdvanceIfDue(0),"host send reset");
        Check(bossIntroSprites.Count==0 && clientBossIntroFrames==0 && clientBossPlayCandidates.Count==0 && clientGunjurerSpins.Count==0 && clientBossFocus.Count==0,"client presentation reset");
        Check(string.Join(",",effects.ToArray())=="focus,silent,terminal,past,pilot,intro,death,children,gunon,guide,convict,helicopter,meduzi,gull,music,dialogues,actors,lich,focus,release,zoom"+
            (client && hasBars?",bars":"")+(hasPit?",pit":"")+",spotlight,wall,arena,blank","boss cleanup order");
        effects.Clear(); ClearBossState();
        Check(!effects.Contains("release") && !effects.Contains("bars") && !effects.Contains("pit") && camera.tracking==(restore?1:0),"idempotent teardown");
    }
    public static string Run(){
        StatusWire();
        var first=new ResetProbe();var other=new ResetProbe();
        first.enemyStatusState.enemyStatusApplied=7;first.mimicBeamState.mimicBeamSequence=5;first.bossesState.bossSavedZoomCurrent=8;
        Check(other.enemyStatusState.enemyStatusApplied==0 && other.mimicBeamState.mimicBeamSequence==0 && other.bossesState.bossSavedZoomCurrent==1,"instance isolation");
        first.StatusReset();first.BeamReset();first.IntroLeases();
        first.BossReset(true,true,true,true,true,true,true,true);
        first.BossReset(true,true,false,true,true,true,false,false);
        first.BossReset(false,true,false,false,true,false,true,false);
        first.BossReset(false,true,false,true,false,true,false,true);
        first.BossReset(true,false,false,true,true,false,true,true);
        return "PASS P3: 0x8B whole/offset vectors="+vectors+"; real status, beam and boss resets; lease, skip and repeat branches; checks="+checks;
    }
}}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.ResetProbe]::Run()
