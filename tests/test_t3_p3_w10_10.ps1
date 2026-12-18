#requires -Version 7.0
# W10-10: compile the complete receiver, real replay and actual plugin forwarding
# entries against deterministic Unity/packet doubles. No game or disk outputs.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$transport = Get-Content -Raw (Join-Path $root 'src/Networking/EtgMultiplayerDemonWallDeathTransport.cs')
$binding = Get-Content -Raw (Join-Path $root 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerDemonWallDeathHostBinding.cs')
$replay = Get-Content -Raw (Join-Path $root 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerDemonWallDeathReplay.cs')
if ($transport.Contains('partial class EtgMultiplayerPlugin')) { throw 'Plugin partial remains in transport' }
$bind = $binding.Substring($binding.IndexOf('namespace EtgMultiplayer'))
$bind = $bind.Substring(0,$bind.IndexOf('        // Cache census'))
$stubs = @'
using System;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine {
    public class Object { public bool destroyed; public static void Destroy(Object item) { item.destroyed=true; } }
    public struct Vector2 { public static Vector2 zero; }
    public struct Vector3 { public float x,y,z; }
    public static class Time { public static float unscaledTime; }
    public static class Mathf { public static int FloorToInt(float v){return (int)Math.Floor(v);} }
    public class Renderer { public bool enabled; }
}
public class AIActor {
    public string EnemyGuid; public UnityEngine.Object gameObject = new UnityEngine.Object();
    public T[] GetComponentsInChildren<T>(bool active){ return new T[0]; }
}
public class SpeculativeRigidbody { public Vector2 Velocity; public bool CollideWithOthers,CollideWithTileMap,enabled; }
public struct IntVector2 { public IntVector2(int x,int y){} }
namespace Dungeonator {
    public class RoomHandler {}
    public class Data { public RoomHandler room=new RoomHandler(); public bool CheckInBoundsAndValid(IntVector2 cell){return true;}
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell){return room;} }
    public class Dungeon {public Data data=new Data();}
}
public class Player {public Dungeonator.RoomHandler CurrentRoom;}
public class GameManager {public static GameManager Instance; public bool IsLoadingLevel; public Dungeonator.Dungeon Dungeon; public Player PrimaryPlayer;}
namespace EtgMultiplayer {
    public static class DemonWallDeathSampler { public const string Guid="wall"; }
    public static class DemonWallDeathWire {
        public class Frame { public bool Ended; public uint Sequence; }
        public static bool Finite(float x){return !float.IsNaN(x) && !float.IsInfinity(x);}
        public static bool Validate(byte[] p,byte rev){return p!=null && p.Length==4 && p[0]==rev;}
        public static ushort EnemyOf(byte[] p){return p[1];} public static uint SequenceOf(byte[] p){return p[2];}
        public static Frame ReadValidated(byte[] p){return new Frame {Sequence=p[2],Ended=p[3]!=0};}
    }
    public class DemonWallDeathResources { public DemonWallDeathResources(AIActor actor){} }
    public class DemonWallDeathVisual {
        public static int draws,disposes;
        public DemonWallDeathVisual(ushort id,DemonWallDeathResources r){}
        public bool Apply(DemonWallDeathWire.Frame f){draws++; return true;}
        public void Dispose(){disposes++;}
    }
}
'@
$fixture = @'
        private bool IsClient=true,sessionStarted=true;
        private uint sessionEpoch=1; private System.Guid wireSessionId=System.Guid.NewGuid();
        private int myFloor=1; private const byte ProtocolRevision=7;
        private bool CanCreateEnemyDummies(){return true;}
        private bool IsEnemyTombstoned(int id){return false;}
        private static AIActor ResolveEnemyResourcePrefab(string guid){return new AIActor();}
        private void LogBoth(string s){throw new Exception(s);}
        private sealed class EnemyState {public AIActor actor;public int floor=1;public Vector3 net=new Vector3();}
        private Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
        private static int checks;
        private static void Check(bool b,string name){if (!b) throw new Exception(name);checks++;}
        public static int TestW1010(){
            GameManager gm=new GameManager{Dungeon=new Dungeonator.Dungeon(),PrimaryPlayer=new Player()};
            GameManager.Instance=gm;gm.PrimaryPlayer.CurrentRoom=gm.Dungeon.data.room;Time.unscaledTime=1;
            var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
            var state=new EnemyState{actor=new AIActor{EnemyGuid="wall"}};a.enemyStates[1]=state;
            var packet=new byte[]{7,1,1,0};
            Check(!a.TryRetainDemonWallDeath(1,null),"null state");
            a.IsClient=false;Check(!a.TryRetainDemonWallDeath(1,state) && !state.actor.gameObject.destroyed,"host leaves actor alone");a.IsClient=true;
            a.HandleDemonWallDeath(packet);a.TickDemonWallDeathStreams();Check(DemonWallDeathVisual.draws==0,"no native terminal");
            Check(a.TryRetainDemonWallDeath(1,state) && state.actor.gameObject.destroyed,"terminal consumes exact actor");
            a.TickDemonWallDeathStreams();Check(DemonWallDeathVisual.draws==1,"accepted snapshot");
            a.TickDemonWallDeathStreams();Check(DemonWallDeathVisual.draws==1,"duplicate draw");
            b.ClearDemonWallDeathStreams();Check(DemonWallDeathVisual.disposes==0,"isolated clear");
            a.enemyStates[1]=new EnemyState{actor=new AIActor{EnemyGuid="wall"}};
            a.TickDemonWallDeathStreams();Check(DemonWallDeathVisual.disposes==1,"replacement closes old stream");
            a.HandleDemonWallDeath(new byte[]{7,1,2,0});a.TickDemonWallDeathStreams();
            Check(DemonWallDeathVisual.draws==1,"cannot revive retired stream");
            a.ClearDemonWallDeathStreams();a.ClearDemonWallDeathStreams();Check(DemonWallDeathVisual.disposes==1,"idempotent clear");
            state=a.enemyStates[1]; a.HandleDemonWallDeath(packet);Check(a.TryRetainDemonWallDeath(1,state),"new scope accepts reused id");
            a.TickDemonWallDeathStreams();Check(DemonWallDeathVisual.draws==2,"redraw in new scope");
            a.HandleDemonWallDeath(new byte[]{7,1,2,1});Check(DemonWallDeathVisual.disposes==2,"wire end");
            return checks;
        }
    }
}
'@
$code = $stubs + [Environment]::NewLine + $transport.Substring($transport.IndexOf('namespace EtgMultiplayer')) + [Environment]::NewLine + $replay.Substring($replay.IndexOf('namespace EtgMultiplayer')) + [Environment]::NewLine + $bind + $fixture
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::TestW1010()
"W10-10 PASS: $count runtime checks; production receiver, replay and plugin entries compiled under C# 5."
