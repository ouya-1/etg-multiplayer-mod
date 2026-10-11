using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;
namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public static class RenderSettings { public static float ambientIntensity = 1; }
    public struct Color
    {
        public float r,g,b,a;
        public Color(float r,float g,float b,float a) { this.r=r;this.g=g;this.b=b;this.a=a; }
    }
}
namespace HarmonyLib
{
    public class Harmony { public void Patch(object method, HarmonyMethod postfix) { } }
    public class HarmonyMethod { public HarmonyMethod(object method) { } }
    public static class AccessTools { public static object Method(Type type,string name) { return null; } }
}
public struct IntVector2
{
    public int x,y;
    public IntVector2(int x,int y) { this.x=x;this.y=y; }
    public static bool operator ==(IntVector2 a,IntVector2 b) { return a.x==b.x && a.y==b.y; }
    public static bool operator !=(IntVector2 a,IntVector2 b) { return !(a==b); }
    public override bool Equals(object value) { return value is IntVector2 && this==(IntVector2)value; }
    public override int GetHashCode() { return x ^ y; }
}
namespace Dungeonator
{
    public class Area { public IntVector2 basePosition=new IntVector2(4,5); }
    public class RoomHandler { public Area area=new Area(); public bool IsDarkAndTerrifying; }
    public class Data { public List<RoomHandler> rooms=new List<RoomHandler>(); }
    public class Dungeon
    {
        public Data data=new Data();
        public bool PlayerIsLight=true;
        public float PlayerLightRadius=4.5f,PlayerLightIntensity=3.8f;
        public Color PlayerLightColor=new Color(1,1,1,1);
    }
}
public class PlayerController { public RoomHandler CurrentRoom; }
public class Pixelator
{
    public static Pixelator Instance=new Pixelator();
    public static bool HasInstance { get { return Instance!=null; } }
    public float pointLightMultiplier=1;
}
public class GameManager
{
    public static GameManager Instance=new GameManager();
    public bool IsLoadingLevel;
    public Dungeon Dungeon=new Dungeon();
    public PlayerController PrimaryPlayer=new PlayerController();
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting=true, sessionStarted=true;
        private const byte ProtocolRevision=WireProtocol.Revision;
        private static int NetworkRoomKey(IntVector2 p) { return p.x*10001+p.y; }
        private readonly List<byte[]> sent=new List<byte[]>();
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        private void LogBoth(string message) { }
        private static int checks, nativeSteps;
        private static void Check(bool value,string label)
        { checks++; if (!value) throw new Exception("FAIL "+label); }
        private static RoomHandler Setup()
        {
            GameManager.Instance=new GameManager(); Pixelator.Instance=new Pixelator();
            RenderSettings.ambientIntensity=1; Time.unscaledTime=0;
            var room=new RoomHandler();
            GameManager.Instance.PrimaryPlayer.CurrentRoom=room;
            GameManager.Instance.Dungeon.data.rooms.Add(room);
            return room;
        }
        private static IEnumerator Native(RoomHandler room,bool reverse)
        {
            nativeSteps++;
            room.IsDarkAndTerrifying=!reverse;
            RenderSettings.ambientIntensity=reverse ? .6f : .4f;
            yield return "native-yield";
            nativeSteps++;
            RenderSettings.ambientIntensity=reverse ? 1 : .1f;
            GameManager.Instance.Dungeon.PlayerIsLight=!reverse;
        }
        private static IEnumerator Wrap(RoomHandler room,bool reverse)
        {
            IEnumerator iterator=Native(room,reverse);
            ObserveRoomLightingCoroutine(room,reverse,ref iterator);
            return iterator;
        }
        public static int Main()
        {
            var room=Setup();
            var host=Instance=new EtgMultiplayerPlugin();
            IEnumerator start=Wrap(room,false);
            Check(nativeSteps==0 && host.observedRoomLighting==null,"factory does not run native");
            Check(start.MoveNext() && (string)start.Current=="native-yield" && nativeSteps==1,
                "native yield passes once");
            Check(BitConverter.ToSingle(host.observedRoomLighting,20)==.4f,"sample follows native step");
            Check(!start.MoveNext() && nativeSteps==2 && (host.observedRoomLighting[5]&3)==3,
                "completed forward retains active dark plateau");
            host.TickRoomLighting();
            byte[] dark=host.sent[0];
            room=Setup();
            var client=Instance=new EtgMultiplayerPlugin { IsClient=true,hosting=false };
            client.HandleRoomLighting(dark); client.TickRoomLighting();
            Check(RenderSettings.ambientIntensity==.1f && room.IsDarkAndTerrifying,
                "host iterator sample reaches client rendering");
            client.ClearRoomLightingObservation();
            Check(RenderSettings.ambientIntensity==1 && client.roomLightingStreams.Count==0
                && client.lightingRoom==null,"network reset releases renderer and receipts");
            room=Setup(); Instance=host;
            IEnumerator reverse=Wrap(room,true);
            reverse.MoveNext();
            Check((host.observedRoomLighting[5]&RoomLightingWire.Active)!=0,"reverse fade remains active");
            reverse.MoveNext();
            Check(host.observedRoomLighting[5]==0 && BitConverter.ToSingle(host.observedRoomLighting,20)==1,
                "reverse completion publishes recovered terminal");
            Time.unscaledTime=1; host.TickRoomLighting();
            byte[] terminal=host.sent[1];
            room=Setup(); Instance=client;
            client.HandleRoomLighting(dark); client.TickRoomLighting();
            client.HandleRoomLighting(terminal); client.TickRoomLighting();
            Check(RenderSettings.ambientIntensity==1 && !room.IsDarkAndTerrifying && client.lightingRoom==null,
                "terminal traverses stream and releases lease");
            room=Setup(); Instance=host;
            IEnumerator older=Wrap(room,false); older.MoveNext();
            IEnumerator newer=Wrap(room,true); newer.MoveNext();
            byte[] current=host.observedRoomLighting;
            older.MoveNext(); ((IDisposable)older).Dispose();
            Check(object.ReferenceEquals(current,host.observedRoomLighting),"superseded observer cannot publish or clear");
            ((IDisposable)newer).Dispose();
            Check(host.observedRoomLighting==null,"interrupted current observer stops repair");
            IEnumerator reset=Wrap(room,false); reset.MoveNext(); host.ClearRoomLightingObservation(); reset.MoveNext();
            Check(host.observedRoomLighting==null,"reset invalidates pending native observer");
            room=Setup(); Instance=client;
            IEnumerator local=Wrap(room,false); local.MoveNext(); local.MoveNext();
            client.HandleRoomLighting(dark); client.TickRoomLighting();
            Check(client.lightingLocalGeneration!=null && client.lightingRoom==null,
                "local native plateau blocks network ownership");
            IEnumerator localEnd=Wrap(room,true); localEnd.MoveNext(); localEnd.MoveNext();
            Check(client.lightingLocalGeneration==null,"native reverse completion yields ownership");
            IEnumerator canceled=Wrap(room,false); canceled.MoveNext(); ((IDisposable)canceled).Dispose();
            Check(client.lightingLocalGeneration==null,"native cancellation yields ownership");
            Console.WriteLine("PASS lighting integration checks="+checks+" nativeUnityExecution=False harmonyPatched=False");
            return 0;
        }
    }
}
