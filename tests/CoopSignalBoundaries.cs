// Offline boundaries only: host/peer addresses, native input and orthographic camera,
// and a recorder at GUI / transport. Signal decisions, layout and codecs are product source.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x*x + y*y; } }
        public Vector2 normalized { get { return this / (float)Math.Sqrt(sqrMagnitude); } }
        public static Vector2 operator /(Vector2 v, float s) { return new Vector2(v.x/s,v.y/s); }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x+b.x, a.y+b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x-b.x, a.y-b.y); }
        public static Vector2 operator *(Vector2 v, float s) { return new Vector2(v.x*s, v.y*s); }
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float x, float y, float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 forward { get { return new Vector3(0,0,1); } }
        public Vector2 XY() { return new Vector2(x,y); }
        public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x,v.y,0); }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z); }
    }
    public struct Rect
    {
        public float x,y,width,height;
        public Rect(float x,float y,float w,float h) { this.x=x; this.y=y; width=w; height=h; }
        public float xMin { get { return x; } } public float xMax { get { return x+width; } }
        public float yMin { get { return y; } } public float yMax { get { return y+height; } }
        public static Rect MinMaxRect(float x,float y,float right,float top) { return new Rect(x,y,right-x,top-y); }
        public bool Overlaps(Rect r) { return x<r.xMax && xMax>r.x && y<r.yMax && yMax>r.y; }
        public Vector2 center { get { return new Vector2(x + width/2,y + height/2); } set { x=value.x-width/2; y=value.y-height/2; } }
        public bool Contains(Vector2 p) { return p.x>=x && p.x<xMax && p.y>=y && p.y<yMax; }
    }
    public struct Ray { public Vector3 origin; public Vector3 GetPoint(float distance) { return new Vector3(origin.x,origin.y,origin.z+distance); } }
    // All fixture cameras face +Z; screen rays intersect a plane normal to +Z.
    public struct Plane { internal Camera camera; float z; public Plane(Vector3 normal,Vector3 point) { camera=null; z=point.z; } public bool Raycast(Ray ray,out float distance) { distance=z-ray.origin.z; return distance>=0; } }
    public static class Application { public static bool isFocused=true; }
    public enum EventType { Layout,Repaint }
    public class Event { public static Event current=new Event {type=EventType.Repaint}; public EventType type; }
    public class Transform { public Vector3 position; }
    public class Camera
    {
        public Transform transform = new Transform();
        public Rect pixelRect;
        public float orthographicSize, aspect;
        public Vector3 WorldToViewportPoint(Vector3 p) { return new Vector3(.5f+(p.x-transform.position.x)/(2*orthographicSize*aspect),.5f+(p.y-transform.position.y)/(2*orthographicSize),p.z-transform.position.z); }
        public Ray ViewportPointToRay(Vector3 v) { return new Ray { origin=new Vector3(transform.position.x+(v.x-.5f)*2*orthographicSize*aspect,transform.position.y+(v.y-.5f)*2*orthographicSize,transform.position.z) }; }
        public Ray ScreenPointToRay(Vector3 p) { return ViewportPointToRay(new Vector3((p.x-pixelRect.x)/pixelRect.width,(p.y-pixelRect.y)/pixelRect.height,p.z)); }
        public Vector3 WorldToScreenPoint(Vector3 p) { var v=WorldToViewportPoint(p); return new Vector3(pixelRect.x+v.x*pixelRect.width,pixelRect.y+v.y*pixelRect.height,v.z); }
    }
    public struct Bounds { public Vector3 center,extents; }
    public class Renderer { public bool enabled=true; public Bounds bounds; }
    public class GameObject { public tk2dBaseSprite sprite=new tk2dBaseSprite(); }
    public static class GeometryUtility
    {
        public static void CalculateFrustumPlanes(Camera c,Plane[] planes) { planes[0].camera=c; }
        public static bool TestPlanesAABB(Plane[] planes,Bounds b)
        {
            Camera c=planes[0].camera; Vector3 p=c.transform.position;
            return Math.Abs(b.center.x-p.x)<=c.orthographicSize*c.aspect+b.extents.x && Math.Abs(b.center.y-p.y)<=c.orthographicSize+b.extents.y && b.center.z+b.extents.z>=p.z;
        }
    }
    public static class Time { public static float unscaledTime; }
    public static class Screen { public static int width,height; }
    public static class Mathf
    {
        public const float PI=(float)Math.PI, Rad2Deg=180f/PI, Deg2Rad=PI/180;
        public static float Min(float a,float b) { return Math.Min(a,b); } public static float Max(float a,float b) { return Math.Max(a,b); }
        public static float Clamp(float v,float lo,float hi) { return Math.Min(hi,Math.Max(v,lo)); }
        public static float Abs(float v) { return Math.Abs(v); } public static float Atan2(float y,float x) { return (float)Math.Atan2(y,x); }
        public static int RoundToInt(float v) { return (int)Math.Round(v); } public static int FloorToInt(float v) { return (int)Math.Floor(v); }
        public static float Sin(float v) { return (float)Math.Sin(v); } public static float Cos(float v) { return (float)Math.Cos(v); }
    }
    public struct Color
    {
        public float r,g,b,a; public Color(float r,float g,float b,float a=1) { this.r=r; this.g=g; this.b=b; this.a=a; }
        public static Color white = new Color(1,1,1);
    }
    public enum KeyCode { None,H,T,Escape }
    public static class Input
    {
        public static KeyCode down,held,up;
        public static Vector3 mousePosition;
        public static bool GetKeyDown(KeyCode key) { return key==down; }
        public static bool GetKey(KeyCode key) { return key==held; }
        public static bool GetKeyUp(KeyCode key) { return key==up; }
    }
    public enum TextAnchor { MiddleCenter }
}

// The game presents a map texture in its active window rectangle. This fake native
// boundary returns UVs, not world positions; all map/world transforms under test are product code.
public static class BraveCameraUtility { public static Rect rect; public static float ASPECT; public static Rect GetRect() { return rect; } }
public static class BraveUtility { public static Vector2 GetMinimapViewportPosition(Vector2 p) { Rect r=BraveCameraUtility.GetRect(); return new Vector2((p.x/Screen.width-r.x)/r.width,(p.y/Screen.height-r.y)/r.height); } }
public class tk2dBaseSprite { public Renderer renderer=new Renderer(); }
public class CameraController { public Camera Camera=new Camera(); }
public class Minimap
{
    public static Minimap Instance=new Minimap(); public static bool HasInstance { get { return Instance!=null; } }
    public enum MinimapDisplayMode { NORMAL,NEVER } public MinimapDisplayMode MinimapMode;
    public static bool DoMinimap=true; public bool IsFullscreen,TemporarilyPreventMinimap; public Camera cameraRef=new Camera(); public Transform transform=new Transform();
}
public class GameManager
{
    public static GameManager Instance=new GameManager(); public static bool HasInstance { get { return Instance!=null; } }
    public enum LevelOverrideState { NONE,RESOURCEFUL_RAT } public LevelOverrideState CurrentLevelOverrideState;
    public static bool IsBossIntro; public static OptionsState Options=new OptionsState(); public class OptionsState { public StringTableManager.GungeonSupportedLanguages CurrentLanguage; }
    public bool IsPaused,IsFoyer,IsLoadingLevel; public Dungeonator.Dungeon Dungeon=new Dungeonator.Dungeon(); public PlayerController PrimaryPlayer=new PlayerController(); public CameraController MainCameraController=new CameraController();
}
public class StringTableManager { public enum GungeonSupportedLanguages { ENGLISH,CHINESE } }
public class dfTextbox {} public class dfGUIManager { public static object ActiveControl; }
public class AmmonomiconController { public static AmmonomiconController Instance; public bool IsOpen,IsOpening; public static bool HasInstance {get {return Instance!=null;}} }
public class GameUIRoot { public static GameUIRoot Instance=new GameUIRoot(); public bool MetalGearActive,DisplayingConversationBar; }
public enum PlayerInputState { AllInput,OnlyMovement }
public class PlayerController { public Body specRigidbody=new Body(); public PlayerInputState CurrentInputState; public Dungeonator.RoomHandler CurrentRoom; public Transform gunAttachPoint=new Transform(); }
public enum VectorConversions { Floor }
public struct IntVector2 { public int x,y; }
public static class PointExtensions
{
    public static IntVector2 ToIntVector2(this Vector2 v, VectorConversions mode) { return new IntVector2{x=(int)Math.Floor(v.x),y=(int)Math.Floor(v.y)}; }
    public static Dungeonator.RoomHandler GetAbsoluteRoom(this Vector3 v) {return GameManager.Instance.Dungeon.data.room;}
}
namespace Dungeonator
{
    public class Dungeon { public DungeonData data=new DungeonData(); }
    public class RoomHandler { public bool PreventMinimapUpdates,RevealedOnMap=true; }
    public class DungeonData { public RoomHandler room=new RoomHandler(); public class Cell {public RoomHandler parentRoom;} public bool CheckInBoundsAndValid(IntVector2 v) {return v.x>=0 && v.y>=0 && v.x<256 && v.y<256;} public Cell this[IntVector2 v] {get {return new Cell {parentRoom=room};}} }
}

// Record the actual primitive requested by the product at the project's IMGUI helper boundary.
public static class UiTheme
{
    public static Color Band,Ink,BrassDeep,Surface,Border,BrassBright;
    public struct Call { public string kind,text; public Rect rect; public Color color; }
    public static readonly List<Call> calls=new List<Call>();
    static void Add(string kind,Rect rect,string text,Color color) { calls.Add(new Call {kind=kind,rect=rect,text=text,color=color}); }
    public static void Label(Rect r,string t,int f,Color c,TextAnchor a,bool b) {Add("label",r,t,c);}
    public static void Frame(Rect r,Color c,float s) {Add("frame",r,null,c);}
    public static void Fill(Rect r,Color c) {Add("fill",r,null,c);}
    public static void Chip(Rect r,string t,int f,Color bg,Color fg) {Add("chip",r,t,fg);}
    public static void Panel(Rect r,Color bg,Color border,float s) {Add("panel",r,null,bg);}
    public static void ShadowedLabel(Rect r,string t,int f,Color c,TextAnchor a,bool b,float s) {Add("hint",r,t,c);}
}
public enum ColliderType { HitBox }
public class Body { public Vector2 center; public Vector2 GetUnitCenter(ColliderType type) { return center; } }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        const int MaxPeers=3, WorldEnvelopeSize=WireProtocol.EnvelopeSize;
        const byte MsgWorldEnvelope=WireProtocol.MsgWorldEnvelope, ProtocolRevision=WireProtocol.Revision, MsgPlayerState=1, MsgGoopChunk=0x4e, MsgGoopBaselineBegin=0x4d,
            MsgGoopBaselineEnd=0x4f, MsgEnemyDeath=0x1a, MsgEnemyRemove=0x11, MsgGoopOps=0x48, MsgPlayerViewport=0x7b;
        const float PeerTimeout=8;
        enum LinkState { Connecting,Connected } LinkState link=LinkState.Connected;
        bool sessionStarted=true, hosting; bool IsClient { get { return !hosting; } }
        byte mySlot; int myFloor=3,hostFloorCounter=3; uint localOriginBinding;
        bool hostFloorLoading,localSessionLeftNatively,ClientRecoveryBlocked,gameOverRequested,settlementPending,settlementVisible,settlementFinalized,personalPauseActive,clientBossIntro,panelOpen;
        int nativeRebindTarget=-1; class Menu {public bool IsVisible;} Menu multiplayerOptionsMenu;
        readonly Dictionary<int,GameObject> ghosts=new Dictionary<int,GameObject>();
        tk2dBaseSprite BodySpriteFor(int slot,GameObject ghost) { return ghost.sprite; }
        class RemotePresentation {public bool visible=true;} readonly Dictionary<int,RemotePresentation> remotePresentations=new Dictionary<int,RemotePresentation>();
        bool IsHostOrClientLoading() {return GameManager.Instance.IsLoadingLevel || hostFloorLoading;}
        int currentFloorDescriptor=3; bool FloorAlreadyStandsHere(int floor) {return !hostFloorLoading && floor==hostFloorCounter;}
        bool ClientFloorEstablished() {return myFloor==currentFloorDescriptor;}
        bool partyExplored; bool IsRoomExploredByParty(RoomHandler room) {return partyExplored;}
        readonly IdentityAnnouncementCursor[] identityAnnouncements=new IdentityAnnouncementCursor[4];
        readonly uint[] retiredIdentityBindings=new uint[4]; bool hasRosterRevision=true; uint lastRosterEpoch=12; byte identityRosterMask=15;
        float HudScale() {return 1;}
        uint sessionEpoch=12,currentEnvelopeBinding; Guid wireSessionId;
        struct PeerHandle { public int slot; }
        class Peer { public PeerHandle handle; public int assignedSlot,floor=3; public bool recoveryRequired,transportRecoveryPending,hasPos=true,hasIdentity=true,contentVerified=true; public uint originBinding; public Guid participantId=Guid.NewGuid(); public float lastRx,lastPacketTime; public Vector2 netPos; public RoomHandler remoteOccupiedRoom; }
        class PlayerVitals { public Vector2 hitboxOffset; }
        readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        readonly Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
        PeerHandle manualPeer;
        uint LocalOriginBinding() { return (uint)(21+mySlot); }
        void EnsureWireSession() { }
        long worldPacketsDroppedNoSession,envelopeRejects,envelopeSessionRejects,envChunkEpochRejectsEver,envBeginEpochRejectsEver,
            envEndEpochRejectsEver,envDeathEpochRejectsEver,envRemoveEpochRejectsEver,envSessionGoopOpRejects,wireSessionRejects,
            envChunkWireRejectsEver,envBeginWireRejectsEver,envEndWireRejectsEver,envelopeFloorRejects,envFloorRejectsChunk,
            envChunkFloorRejectsEver,envBeginFloorRejectsEver,envEndFloorRejectsEver,envFloorGoopOpRejects,envSrcMismatch,envSrcMismatchChunk,envChunkToDispatch;
        enum FloorPacketTraceGate { Epoch,Wire,Floor,PoseRoute,Source,Dispatch }
        void TraceFloorTransitionPacket(byte type,FloorPacketTraceGate gate) {} void ProfileInvalidPacket(byte type) {}
        void ViewportGateRejected(string a,string b) {} void ApplyEnvelopedRemotePose(byte[] p,PeerHandle s,WireEnvelope e) { throw new Exception("not a pose"); }

        struct Delivery { public int from,to; public byte[] packet; }
        static readonly Queue<Delivery> pending=new Queue<Delivery>();
        static readonly List<Delivery> sent=new List<Delivery>();
        static EtgMultiplayerPlugin[] party;
        void SendTo(byte[] payload,PeerHandle destination)
        {
            var d = new Delivery { from=mySlot, to=destination.slot, packet=payload };
            sent.Add(d); pending.Enqueue(d);
        }
        static void Deliver()
        {
            for (int i=0;pending.Count!=0;i++)
            {
                if (i>=100) throw new Exception("unexpected relay loop");
                var d=pending.Dequeue(); party[d.to].HandleWorldEnvelope(d.packet,new PeerHandle { slot=d.from });
            }
        }
        static EtgMultiplayerPlugin[] Four()
        {
            sent.Clear(); pending.Clear(); Time.unscaledTime=100;
            var session=Guid.NewGuid(); party=new EtgMultiplayerPlugin[4];
            for (int slot=0;slot<4;slot++)
            {
                var end=party[slot]=new EtgMultiplayerPlugin { mySlot=(byte)slot,hosting=slot==0,wireSessionId=session,localOriginBinding=(uint)(21+slot) };
                for (int i=0;i<4;i++) if (slot!=i)
                {
                    var peer=new Peer { assignedSlot=i,handle=new PeerHandle { slot=i },originBinding=(uint)(21+i),lastPacketTime=Time.unscaledTime };
                    end.remotePlayers.Add(i,peer); end.remotePresentations.Add(i,new RemotePresentation());
                    if (slot==0 || i==0) end.peers.Add(peer.handle,peer);
                    end.identityAnnouncements[i]=new IdentityAnnouncementCursor { wire=session,epoch=end.sessionEpoch,client=end.IsClient,
                        localSlot=end.mySlot,localBinding=end.localOriginBinding,source=slot==0 ? peer : end.peers[end.manualPeer],
                        slot=i,player=peer,binding=peer.originBinding,participant=peer.participantId };
                }
            }
            return party;
        }
    }
}
