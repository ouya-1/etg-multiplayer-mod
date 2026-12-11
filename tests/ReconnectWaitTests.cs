using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

namespace UnityEngine
{
    public struct Rect { public float x, yMax; public Rect(float x,float y,float w,float h) { this.x=x; yMax=y+h; } }
    public struct Vector2 { public float x,y; public Vector2(float x,float y){this.x=x; this.y=y;} public static Vector2 zero { get { return new Vector2(); } } public float sqrMagnitude {get{return x*x+y*y;}} public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);} public static bool operator ==(Vector2 a,Vector2 b){return a.Equals(b);} public static bool operator !=(Vector2 a,Vector2 b){return !a.Equals(b);} public override bool Equals(object value){return value is Vector2 && x==((Vector2)value).x && y==((Vector2)value).y;} public override int GetHashCode(){return x.GetHashCode()^y.GetHashCode();} public RoomHandler GetAbsoluteRoom(){return new RoomHandler();} }
    public sealed class RoomHandler {}
    public struct Vector3 { public float x,y,z; public static Vector3 zero { get { return new Vector3(); } } public static implicit operator Vector3(Vector2 p){return new Vector3{x=p.x,y=p.y};} public static Vector3 operator +(Vector3 a,Vector3 b){return new Vector3{x=a.x+b.x,y=a.y+b.y,z=a.z+b.z};} }
    public class Transform { public Vector3 position; public void SetParent(Transform p,bool world) {} }
    public class GameObject { public Transform transform = new Transform(); public GameObject(string name) {} }
    public static class Screen { public const int width=1280, height=720; }
    public static class Time { public static float unscaledTime; public static float realtimeSinceStartup { get { return unscaledTime; } } }
    public static class Mathf { public static int Max(int a,int b){return Math.Max(a,b);} public static float Max(float a,float b){return Math.Max(a,b);} public static float Min(float a,float b){return Math.Min(a,b);} public static int RoundToInt(float x){return (int)Math.Round(x);} }
}
namespace EtgMultiplayer
{
    /* SHARED */
    public partial class EtgMultiplayerPlugin
    {
        /* PRODUCT */
        private enum PlayerInputState { AllInput, FoyerInputOnly, OnlyMovement, NoInput }
        private enum ColliderType { HitBox }
        private enum CoopRevivalKind : byte { Ordinary, FriendshipCookie, HeroSacrifice, Chest, ChestImmediate, Boss }
        private class Body { public int resets; public Vector2 GetUnitCenter(ColliderType type){return new Vector2(0,0);} public void Reinitialize(){resets++;} }
        private class Health { public float hp; public bool PreventAllDamage; }
        private sealed class AccessTools { public static System.Reflection.FieldInfo Field(Type t,string name){return t.GetField(name);} }
        private sealed class PlayerController {
            public Transform transform=new Transform(); public Body specRigidbody=new Body(); public Health healthHaver=new Health();
            public RoomHandler m_currentRoom,m_roomBeforeExit,m_previousExitLinkedRoom; public bool m_inExitLastFrame,InExitCell; public object CurrentExitCell;
            public readonly HashSet<string> keys=new HashSet<string>();
            public Vector2 CenterPosition { get { return new Vector2(transform.position.x,transform.position.y); } }
            public void WarpToPoint(Vector2 target,bool preserveVelocity,bool snap){throw UnexpectedMidRunJoin();}
            public void SetInputOverride(string k){keys.Add(k);} public void ClearInputOverride(string k){keys.Remove(k);}
            public PlayerInputState CurrentInputState { get { return keys.Count==0 ? PlayerInputState.AllInput : PlayerInputState.NoInput; } }
        }
        private class GameManager { public static GameManager Instance; public bool IsFoyer,IsLoadingLevel,IsPaused; public static bool IsReturningToFoyerWithPlayer,IsReturningToBreach; public static bool HasInstance {get{return Instance!=null;}} public PlayerController PrimaryPlayer=new PlayerController(); public void ForceUnpause(){throw UnexpectedLeave();} public void LoadMainMenu(){throw UnexpectedLeave();} }
        private static class Foyer { public static bool DoMainMenu; }
        private static class BraveTime {
            public static Dictionary<GameObject,float> sources;
            public static void SetTimeScaleMultiplier(float n,GameObject source){sources[source]=n;}
            public static void ClearMultiplier(GameObject source){sources.Remove(source);}
        }
        private class GameUIRoot { public static GameUIRoot Instance; public bool MetalGearActive; }
        private static class UiSkin {
            public static readonly List<string> buttons=new List<string>(); public static string click,banner;
            public static Rect BannerRect(float x,float y,float w,float h){return new Rect(x-w/2,y,w,h);}
            public static void DrawBanner(Rect box,string text,int size){banner=text;}
            public static bool DrawButton(Rect box,string text,int size){buttons.Add(text);return text==click;}
        }
        private sealed class Peer { public Guid participantId; public int assignedSlot,loadedFloor,handle; public byte claimedSlot,charIdentity; public bool contentVerified,hasIdentity,recoveryRequired,hostResumeRequired,transportRecoveryPending; public float lastRx,nextPingAt; public byte[] heartbeatPacket; public uint datagramsSentTo,lastSentStamp; }
        private class IdentityAnnouncementCursor {}
        private struct PeerHandle : IEquatable<PeerHandle> {
            public int id; public bool Equals(PeerHandle other){return id==other.id;} public override int GetHashCode(){return id;}
            public override bool Equals(object other){return other is PeerHandle && Equals((PeerHandle)other);}
            public static implicit operator PeerHandle(int id){return new PeerHandle{id=id};}
            public static implicit operator int(PeerHandle h){return h.id;}
        }
        private static EtgMultiplayerPlugin Instance;
        private readonly GameManager gm=new GameManager(); private readonly Transform transform=new Transform();
        private readonly Dictionary<GameObject,float> sources=new Dictionary<GameObject,float>();
        private readonly GameObject slow=new GameObject("independent modifier");
        private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        private readonly Dictionary<Guid,Peer> participants=new Dictionary<Guid,Peer>(); private readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        private readonly IdentityAnnouncementCursor[] identityAnnouncements=new IdentityAnnouncementCursor[4]; private readonly uint[] retiredIdentityBindings=new uint[4];
        private uint identityAnnouncementSequence,sessionEpoch=11,localOriginBinding=1;
        private Guid identityAnnouncementWire,wireSessionId,participantId=Guid.NewGuid(); private object identityRosterLease;
        private byte mySlot,identityRosterMask,lastSentIdentity=255,lobbyLoadMembers;
        private bool IsClient,hosting=true,sessionStarted=true,clientRecoveryRequired,clientHostResumeRequired,localSessionLeftNatively,pendingFoyerRestart,gameOverRequested,settlementPending,settlementFinalized,settlementVisible,lobbyGameplayBegun;
        private bool personalPauseActive,localDowned,hostFloorLoading,established=true;
        private int hostFloorCounter=2,myFloor=2,manualPeer=90,localBossBoardingKey; private uint peerLeaveRequests;
        private float noticeClickBlockUntil,peerAnnounceTimer; private int assignmentSends;
        private object currentFloorDescriptor=new object(); private PlayerController recoveryProtectedPlayer,lobbyLoadLockedPlayer,personalPausePlayer,panelInputLockedPlayer;
        private const byte ProtocolRevision=255; private const string RecoveryInput="recovery", LobbyLoadInput="lobby",PersonalPauseSource="menu",NetworkPanelInputSource="panel",PastSceneInput="past";
        private int restores,lifeSends,rescueTicks,wipeTicks; private bool coopChestMode,panelOpen,ClientEndingReplayRequired,victorySettlementRequested,nativeDeathPageOwnsSettlement,localHeroFinished;
        private byte terminalSettlementPhase; private byte[] finalSettlementPacket; private object gunSoulReset,heroSacrificeRoutine,cookieRevival,chestRevival,bossRevival;
        private PlayerController heroSacrificePlayer,cookieRevivingPlayer,chestRevivingPlayer,bossRevivingPlayer,coopProtectedPlayer;
        private class Vitals { public int deaths; } private readonly Vitals localVitals=new Vitals();
        private static bool IsFinite(float f){return !float.IsNaN(f)&&!float.IsInfinity(f);} private void SetCoopChestMode(bool enabled){coopChestMode=enabled;}
        private void ApplyHeroSacrificePause(){} private bool RosterAllDead(){return false;} private bool LocalVitalsReady(){return true;}
        private object RunHeroSacrifice(PlayerController p){throw new Exception("not hero");} private object RunCookieRevival(PlayerController p){throw new Exception("not cookie");}
        private object RunChestRevival(PlayerController p,Vector2 at,bool chest){throw new Exception("not chest");} private object RunBossRevival(PlayerController p){throw new Exception("not boss");} private void StartCoroutine(object routine){throw new Exception("not scheduled");}
        private void RestoreCoopPlayer(bool restore){restores++;localDowned=false;gm.PrimaryPlayer.healthHaver.hp=1;gm.PrimaryPlayer.ClearInputOverride("down");}
        private void BeginRevivalTraversalTrace(){} private void TraceSettlementVisible(){} private void UpdateLocalRecovery(){} private void TickCoopStrandedGunHide(){} private void TickCoopDodgeEndGunHide(){} private void TickRevivalTraversalTrace(){}
        private void TickLocalRescueInput(float dt){} private void TickTeamWipeRelease(float dt){wipeTicks++;} private void TickHostRescues(float dt){rescueTicks++;} private void UpdateCoopChestMode(){} private void BroadcastCoopLife(){lifeSends++;}
        private byte[] last, heartbeat;
        private enum SendResult { Sent, BufferConsumed }
        private readonly List<PeerHandle> sendTargets=new List<PeerHandle>();
        private bool pingTableBroadcastDue; private float gameplayHeartbeatTimer,nextPingReportAt; private long heartbeatAttempts;
        private void BuildPingTable(){} private void PublishPingSnapshot(ushort[] table,float now){}
        private static int checks;
        private static string MenuText(string en,string zh){return en;} private string DisplayName(int slot){return "name"+slot;}
        private float HudScale(){return 1;} private void LeaveMultiplayerToMainMenu(){localSessionLeftNatively=true;}
        private bool IsBlockingOverlayUiOpen(){return personalPauseActive||gm.IsPaused;}
        private bool ClientFloorEstablished(){return established;}
        private bool IsHostOrClientLoading(){return gm.IsLoadingLevel||hostFloorLoading;}
        private static bool NativeFloorReady(object descriptor){return descriptor!=null && NativePlayerInputReady(GameManager.Instance.PrimaryPlayer);}
        private bool IsPastSceneCutsceneScene(){return false;} private static bool PlayerHasOnlyInputOverride(PlayerController p,string s){return p.keys.SetEquals(new[]{s});}
        private static Guid ReadParticipantId(byte[] p,int offset){return new Guid(new ReadOnlySpan<byte>(p,offset,16));}
        private void RemoveRemotePlayer(int i){remotePlayers.Remove(i);} private void TickLobbyRemovals(){}
        private bool TryHoldLobbySeat(PeerHandle h,Peer p){return false;}
        private void DropConnection(PeerHandle h,Peer p,string reason){remotePlayers.Remove(p.assignedSlot);p.loadedFloor=0;rosterRevision++;}
        private void ReleaseDepartedSeat(Peer p,string reason){participants.Remove(p.participantId);}
        private int NextFreeSlot(){throw new Exception("unexpected new join");} private byte[] BuildSlotAssignment(Peer p){return new byte[1];}
        private SendResult SendTo(byte[] p,PeerHandle h){if(p.Length>4 && p[4]==MsgHeartbeat)heartbeat=p;else assignmentSends++;return SendResult.Sent;} private byte[] BuildIdentityPacket(int i,byte c,Guid g){return null;}
        private void BroadcastPacket(byte[] p){last=p;} private void BroadcastSessionState(){} private void LogBoth(string text){}
        private object networkMenu;
        private string linkError;
        private bool reopenNetworkMenuAfterLeave;
        private static Exception UnexpectedLeave(){return new InvalidOperationException("host-leave dispatch is outside the wait fixture");}
        private bool FlushRecoveryWrites(bool durable,bool allowDisconnected){throw UnexpectedLeave();}
        private void CloseTeamRoom(string reason,bool notify){throw UnexpectedLeave();}
        private void DumpFrameSeries(){throw UnexpectedLeave();}
        private void ReleaseRecoveryProtection(){throw UnexpectedLeave();}
        private void SteamSessionTeardown(string reason){throw UnexpectedLeave();}
        private void ResetLocalSessionState(){throw UnexpectedLeave();}
        private static Exception UnexpectedMidRunJoin(){return new InvalidOperationException("mid-run join is outside the reconnect-wait fixture");}
        private object clientLoadingFloor;
        private int lastFollowedFloor=2;
        private bool localMidRunGhostWaiting,clientHotJoinWarpPending;
        private Vector2 localDownAnchor;
        private void RecoverCoopPitFall(PlayerController player){throw UnexpectedMidRunJoin();}
        private void ProtectCoopPlayer(PlayerController player){throw UnexpectedMidRunJoin();}
        private void ApplyCoopDowningNative(PlayerController player,object source){throw UnexpectedMidRunJoin();}
        private static Vector2 SafeHotJoinWarpPosition(Vector2 anchor){throw UnexpectedMidRunJoin();}
        private void Enter(){Instance=this; GameManager.Instance=gm; BraveTime.sources=sources;}
        private bool Draw(string click=null){Enter();UiSkin.click=click;UiSkin.buttons.Clear();UiSkin.banner=null;return reconnectWait.Draw(this);}
        private void Tick(){Enter();reconnectWait.Tick(this);} private void Rx(byte[] packet){Enter();ApplyRoster(packet);}
        private Peer Add(int slot,float age=0){Peer p=new Peer{participantId=Guid.NewGuid(),assignedSlot=slot,handle=slot+10,lastRx=age,loadedFloor=hostFloorCounter,contentVerified=true};participants.Add(p.participantId,p);peers.Add(p.handle,p);return p;}
        private float Rate(){float result=1;foreach(float scale in sources.Values)result*=scale;return result;}
        private static void Check(bool ok,string what){checks++; if(!ok)throw new Exception(what); Console.WriteLine("PASS "+what);}
        public static void Run()
        {
            var h=new EtgMultiplayerPlugin{wireSessionId=Guid.NewGuid()};
            var c=new EtgMultiplayerPlugin{wireSessionId=h.wireSessionId,IsClient=true,hosting=false,mySlot=2};c.peers[c.manualPeer]=new Peer();
            Peer a=h.Add(1),survivor=h.Add(2),b=h.Add(3);h.sources[h.slow]=.5f;c.sources[c.slow]=.25f;
            h.Enter();a.lastRx=3;Check(!h.Draw(),"grace warning is not a confirmed disconnection");
            a.lastRx=b.lastRx=7.75f;h.TickPeerMaintenance(.25f);
            Check(h.ParticipantSlotReserved(1)&&h.ParticipantSlotReserved(3)&&!h.peers.ContainsKey(a.handle)&&h.Rate()==.5f,"expired seats retained; default continue");
            Check(h.Draw()&&UiSkin.buttons.Contains("Pause for P2 · name1")&&UiSkin.buttons.Contains("Pause for P4 · name3"),"host chooses which missing person to wait for");
            h.personalPauseActive=true;Check(!h.Draw()&&h.Rate()==.5f,"personal menu cannot opt in");h.personalPauseActive=false;
            h.Draw("Pause for P2 · name1");byte[] wait=h.last;
            Check(h.Rate()==0&&h.gm.PrimaryPlayer.keys.Contains(ReconnectWait.InputKey)&&wait[16]==1,"host click freezes owned clock and input, publishes selection immediately");
            Check(NativePlayerInputReady(h.gm.PrimaryPlayer)&&h.gm.PrimaryPlayer.keys.Contains(ReconnectWait.InputKey),"native readiness temporarily discounts only wait input lock");
            h.gm.PrimaryPlayer.SetInputOverride("other");Check(!NativePlayerInputReady(h.gm.PrimaryPlayer)&&h.gm.PrimaryPlayer.keys.Contains("other"),"unrelated input lock is not removed");
            c.Rx(wait);Check(c.Rate()==0&&c.Draw()&&UiSkin.banner.Contains("name1")&&!UiSkin.buttons.Contains("Continue now"),"online client with roster row already removed follows host without a local vote");
            h.Enter();int sent=h.assignmentSends;byte[] before=h.last;Time.unscaledTime+=.5f;h.TickPeerMaintenance(.5f);
            Check(h.Rate()==0&&h.assignmentSends>sent&&before!=h.last&&h.last[16]==1&&survivor.lastRx==.75f,"real peer clock, assignments and roster retry advance at zero world speed");
            h.sendTargets.Add(survivor.handle); h.SendHeartbeatBatch(Vector3.zero,0,0,0,128);
            c.Enter();c.sendTargets.Add(c.manualPeer); c.SendHeartbeatBatch(Vector3.zero,0,0,0,128);
            Check(h.Rate()==0&&c.Rate()==0&&h.heartbeat.Length==45&&c.heartbeat.Length==45&&h.heartbeat[5]==0&&c.heartbeat[5]==2&&survivor.lastSentStamp!=0,"host and online client still produce native-format heartbeat datagrams during wait");
            c.Rx(h.last);Check(c.Rate()==0&&c.sources.Count==2,"duplicate paused snapshot does not stack a second multiplier");
            h.Draw("Continue now");byte[] go=h.last;c.Rx(go);c.Rx(wait);
            Check(h.Rate()==.5f&&c.Rate()==.25f&&h.gm.PrimaryPlayer.keys.SetEquals(new[]{"other"})&&c.gm.PrimaryPlayer.keys.Count==0,"manual continue now; stale pause cannot relock and unrelated sources survive");
            h.gm.PrimaryPlayer.ClearInputOverride("other");h.Tick();Check(h.Rate()==.5f&&h.ParticipantSlotReserved(1),"still absent seats do not auto-repause");
            h.Draw("Pause for P2 · name1");wait=h.last;c.Rx(wait);
            byte[] foreign=(byte[])wait.Clone();foreign[16]=0;foreign[24]^=1;c.Rx(foreign);Check(c.Rate()==0,"foreign wire rejected");
            foreign=(byte[])wait.Clone();foreign[16]=0;foreign[12]++;c.Rx(foreign);Check(c.Rate()==0,"foreign epoch rejected");
            foreign=(byte[])wait.Clone();foreign[16]=0;foreign[22]=1;c.Rx(foreign);Check(c.Rate()==0,"other-floor continue does not remove current wait");
            foreign=(byte[])wait.Clone();foreign[16]=4;c.Rx(foreign);Check(c.reconnectWait.Slot==1,"invalid waiting slot rejected");
            c.gm.IsLoadingLevel=true;c.Tick();Check(c.Rate()==.25f,"loading releases only our clock");c.gm.IsLoadingLevel=false;
            c.established=false;c.Rx(wait);Check(c.Rate()==.25f,"native floor not yet established: load can progress");
            c.established=true;c.clientRecoveryRequired=true;c.Rx(wait);Check(c.Rate()==.25f,"recovering client can finish restore before taking clock");
            c.clientRecoveryRequired=false;c.Rx(wait);Check(c.Rate()==0,"established client takes current retry");
            a.handle=41;a.lastRx=0;h.peers[a.handle]=a;h.Tick();Check(h.Rate()==0,"reattached original Hello alone is not recovery readiness");
            a.loadedFloor=h.hostFloorCounter;a.recoveryRequired=true;h.Tick();Check(h.Rate()==0,"floor without completed recovery is insufficient");
            a.recoveryRequired=false;h.Tick();c.Rx(h.last);
            Check(h.Rate()==.5f&&c.Rate()==.25f&&h.ParticipantSlotReserved(3),"original target ready releases both, not held by another offline person");
            // P3 is still online but down. Its committed rescue predates the pause for missing P4.
            c.participantId=survivor.participantId;c.localDowned=true;c.localVitals.deaths=1;c.gm.PrimaryPlayer.SetInputOverride("down");
            CoopLife life=h.GetCoopLife(c.mySlot);life.deaths=life.revivedDeaths=1;life.reviveFloor=2;life.anchor=new Vector2(9,8);
            SetLifePhase(life,LifePhaseReviveCommitted,LifeReasonCommitted);byte[] receipt=h.BuildCoopLifePacket();
            h.Draw("Pause for P4 · name3");c.Rx(h.last);c.HandleCoopLife(receipt);
            Check(c.coopLives[2].lifeRevision==life.lifeRevision&&c.coopLives[2].phase==LifePhaseReviveCommitted,"late 0x60 still installs the committed receipt while paused");
            Check(c.localDowned&&c.restores==0&&c.gm.PrimaryPlayer.transform.position.x==0&&c.gm.PrimaryPlayer.healthHaver.hp==0&&c.gm.PrimaryPlayer.keys.Contains("down"),"late 0x60 must not revive, move or unlock the downed online client during wait");
            c.TickCoopLifecycle(.5f);h.Enter();h.TickCoopLifecycle(.5f);
            Check(c.restores==0&&h.lifeSends==1&&h.wipeTicks==0&&h.rescueTicks==0,"wait tick defers local revival and host gameplay callbacks but still sends life state");
            h.Draw("Continue now");c.Rx(h.last);c.TickCoopLifecycle(.1f);c.HandleCoopLife(receipt);c.TickCoopLifecycle(.1f);
            Check(!c.localDowned&&c.restores==1&&c.gm.PrimaryPlayer.transform.position.x==9&&c.gm.PrimaryPlayer.healthHaver.hp==1&&c.gm.PrimaryPlayer.keys.Count==0&&c.gm.PrimaryPlayer.specRigidbody.resets==1,"release tick consumes the recorded ordinary rescue exactly once even with duplicate receipt");
            h.Draw("Pause for P4 · name3");b.handle=53;h.peers[b.handle]=b;h.HandlePeerLeaveRequest(b.handle);h.Tick();
            Check(h.Rate()==.5f&&!h.ParticipantSlotReserved(3)&&!h.Draw(),"explicit leave releases its seat and does not offer another wait");
            h.peers.Remove(a.handle);h.Draw("Pause for P2 · name1");c.Rx(h.last);c.mySlot=0;c.Tick();Check(c.Rate()==.25f,"loss of the host connection clears the client clock");
            GameManager.IsReturningToFoyerWithPlayer=true;h.Tick();Check(h.Rate()==.5f&&!h.Draw(),"native return-to-foyer clears the wait without releasing the reservation");GameManager.IsReturningToFoyerWithPlayer=false;
            h.hostFloorLoading=true;Check(!h.Draw(),"no wait choice while host changes floor");h.hostFloorLoading=false;
            h.Draw("Pause for P2 · name1");h.hostFloorCounter++;h.Tick();Check(h.Rate()==.5f,"floor generation change unlocks before the next floor");
            h.Draw("Pause for P2 · name1");h.localSessionLeftNatively=true;h.Tick();Check(h.Rate()==.5f&&!h.Draw(),"native leave clears wait and no longer offers it");
            Console.WriteLine("RECONNECT_WAIT checks="+checks+" failures=0; native=false transport=in-memory");
        }
    }
}
