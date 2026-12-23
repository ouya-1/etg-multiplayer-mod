#requires -Version 7
param([switch]$BehaviorOnly)
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$transport = [IO.File]::ReadAllText((Join-Path $root 'src/Networking/EtgMultiplayerBashelliskDeathTransport.cs'))
$wire = [IO.File]::ReadAllText((Join-Path $root 'src/Networking/EtgMultiplayerBashelliskDeathWire.cs'))
$deps = @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
namespace UnityEngine {
    public struct Vector2 { public float x,y; public static Vector2 zero; }
    public static class Mathf { public static int FloorToInt(float x) { return (int)Math.Floor(x); } }
    public class GameObject { public bool Destroyed; }
    public class Object { public static void Destroy(GameObject g) { g.Destroyed = true; } }
    public class Renderer { public bool enabled = true; }
}
namespace Dungeonator {
    class RoomHandler {}
    class Grid { internal RoomHandler Room = new RoomHandler(); internal bool Valid = true;
        public bool CheckInBoundsAndValid(EtgMultiplayer.IntVector2 cell) {return Valid;}
        public RoomHandler GetAbsoluteRoomFromPosition(EtgMultiplayer.IntVector2 cell) {return Room;} }
    class Dungeon {public Grid data = new Grid();}
}
namespace EtgMultiplayer {
    static class WireProtocol {public const uint Magic = 0xFEDCBA98; public const int MaxInnerPayload = 1200;}
    static class BossChildrenWire {public static bool IsNewer(uint x,uint y){return unchecked((int)(x-y))>0;}}
    static class BraveTime {public static float ScaledTimeSinceStartup;}
    struct IntVector2 {public IntVector2(int x,int y) {}}
    class Player {public Dungeonator.RoomHandler CurrentRoom;}
    class GameManager {public static GameManager Instance; public bool IsLoadingLevel; public Dungeonator.Dungeon Dungeon=new Dungeonator.Dungeon(); public Player PrimaryPlayer=new Player();}
    class BashelliskHeadController {}
    class SpeculativeRigidbody {public Vector2 Velocity; public bool CollideWithOthers=true,CollideWithTileMap=true,enabled=true;}
    class AIActor {public string name="a", EnemyGuid="g"; public GameObject gameObject=new GameObject(); public bool Head=true;
        public T GetComponent<T>() where T:class,new() {return Head ? new T() : null;}
        public T[] GetComponentsInChildren<T>(bool all) where T:new() {return new T[]{new T()};}}
    class BashelliskDeathResources {public static int Created,Disposed; public BashelliskDeathResources(AIActor actor){Created++;}
        public void Dispose(){Disposed++;EtgMultiplayerPlugin.Events+="R";}}
    class BashelliskDeathVisual {public static int Created,Applied,Disposed; public BashelliskDeathVisual(ushort id,BashelliskDeathResources r){Created++;}
        public bool Apply(BashelliskDeathWire.Frame frame,bool assembled){if(!assembled)throw new Exception("assembled flag"); Applied++; return true;}
        public void Dispose(){Disposed++;EtgMultiplayerPlugin.Events+="V";}}
    public partial class EtgMultiplayerPlugin {
        internal static string Events="";
        private bool IsClient=true,hosting,sessionStarted=true; private const byte ProtocolRevision=255;
        private class BashelliskDeathCapture {public BashelliskDeathWire.Frame frame;}
        private bool BashelliskCaptureCurrent(BashelliskDeathCapture c){return true;}
        private void BroadcastWorldPacket(byte[] packet) {} private void LogBoth(string s) {}
        private static AIActor ResolveEnemyResourcePrefab(string identity){return new AIActor();}
        private class EnemyState {public AIActor actor; public Vector2 net;}
        private readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
        private static int count;
        private static void Check(bool value,string label) {if(!value)throw new Exception(label); count++;}
        private AIActor Bind(int id) {AIActor a=new AIActor();enemyStates[id]=new EnemyState {actor=a}; return a;}
        private static byte[] Packet(ushort id,uint seq,bool ended) {return BashelliskDeathWire.Encode(new BashelliskDeathWire.Frame {
            Enemy=id,Sequence=seq,Ended=ended,Parts=new BashelliskDeathWire.Part[0]},255)[0];}
        public static int Run() {
            GameManager gm = GameManager.Instance=new GameManager();gm.PrimaryPlayer.CurrentRoom=gm.Dungeon.data.Room;
            var p=new EtgMultiplayerPlugin();AIActor a=p.Bind(1);
            p.HandleBashelliskDeath(Packet(1,1,false));p.TickBashelliskDeathStreams();
            Check(!a.gameObject.Destroyed && BashelliskDeathVisual.Created==0 && BashelliskDeathResources.Created==0,"B9 cannot open");
            Check(!p.TryBeginBashelliskDeathView(1,new AIActor()),"actor mismatch");
            gm.Dungeon.data.Valid=false; Check(!p.TryBeginBashelliskDeathView(1,a),"invalid cell");gm.Dungeon.data.Valid=true;
            var room=gm.Dungeon.data.Room;gm.Dungeon.data.Room=null;Check(!p.TryBeginBashelliskDeathView(1,a),"absent room");gm.Dungeon.data.Room=room;
            Check(p.TryBeginBashelliskDeathView(1,a)&&a.gameObject.Destroyed,"B9 then terminal");
            Check(p.TryBeginBashelliskDeathView(1,a)&&BashelliskDeathVisual.Created==1,"duplicate terminal");
            p.TickBashelliskDeathStreams();Check(BashelliskDeathVisual.Applied==1,"assembled frame replay");
            p.HandleBashelliskDeath(Packet(1,2,true));p.TickBashelliskDeathStreams();
            Check(BashelliskDeathVisual.Disposed==1 && BashelliskDeathResources.Disposed==1 && Events=="VR","view then resource");
            p.HandleBashelliskDeath(Packet(1,3,false));p.TickBashelliskDeathStreams();p.TryBeginBashelliskDeathView(1,a);
            Check(BashelliskDeathVisual.Created==1 && Events=="VR","closed slot cannot reopen");
            a=p.Bind(2);Check(p.TryBeginBashelliskDeathView(2,a),"terminal before B9");
            p.HandleBashelliskDeath(Packet(2,1,false));p.TickBashelliskDeathStreams();Check(BashelliskDeathVisual.Applied==3,"late B9 applies");
            BraveTime.ScaledTimeSinceStartup=7.99f;p.TickBashelliskDeathStreams();Check(Events=="VR","not early");
            BraveTime.ScaledTimeSinceStartup=8f;p.TickBashelliskDeathStreams();Check(Events=="VRVR","scaled expiry");
            p.TickBashelliskDeathStreams();p.ClearBashelliskDeathStreams();p.ClearBashelliskDeathStreams();Check(Events=="VRVR","idempotent clear");
            for(ushort i=1;i<=32;i++)p.HandleBashelliskDeath(Packet(i,1,false));
            a=p.Bind(33);Check(!p.TryBeginBashelliskDeathView(33,a) && !a.gameObject.Destroyed,"32 stream cap");
            p.ClearBashelliskDeathStreams();Check(p.TryBeginBashelliskDeathView(33,a),"world reset admits id");
            gm.PrimaryPlayer.CurrentRoom=new Dungeonator.RoomHandler();p.TickBashelliskDeathStreams();
            Check(Events=="VRVRVR","room leave releases");
            return count;
        }
    }
}
'@
$capture=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerBashelliskDeathCapture.cs'))
$a=$capture.IndexOf('        // W13-08: per-plugin transport state and capture publication.'); $b=$capture.IndexOf('        // End W13-08 transport bindings.')
if($a -lt 0 -or $b -le $a) {throw 'Missing capture transport binding'}
$hostUnit='namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'+$capture.Substring($a,$b-$a)+"`n} }"
$unit=$deps+$hostUnit+$wire.Substring($wire.IndexOf('namespace EtgMultiplayer'))+$transport.Substring($transport.IndexOf('namespace EtgMultiplayer'))
Add-Type -TypeDefinition $unit -CompilerOptions '/langversion:5','/warn:0'
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"C#5 Bashellisk transport: $n behavior checks passed"
if (!$BehaviorOnly -and $transport -match 'partial\s+class\s+EtgMultiplayerPlugin') { throw 'W13-08 exit criterion: Bashellisk transport still contains the plugin partial' }
