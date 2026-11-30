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
        public bool PreventPlayerLightInDarkTerrifyingRooms;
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
        private static IEnumerator Native(RoomHandler room,bool reverse,float darkAmbient)
        {
            nativeSteps++;
            room.IsDarkAndTerrifying=!reverse;
            RenderSettings.ambientIntensity=reverse ? .6f : .4f;
            yield return "native-yield";
            nativeSteps++;
            RenderSettings.ambientIntensity=reverse ? 1 : darkAmbient;
            GameManager.Instance.Dungeon.PlayerIsLight=true;
            yield return "native-final";
            if (reverse && !GameManager.Instance.Dungeon.PreventPlayerLightInDarkTerrifyingRooms)
                GameManager.Instance.Dungeon.PlayerIsLight=false;
        }
        private static IEnumerator Wrap(RoomHandler room,bool reverse,float darkAmbient=.1f)
        {
            IEnumerator iterator=Native(room,reverse,darkAmbient);
            ObserveRoomLightingCoroutine(room,reverse,ref iterator);
            return iterator;
        }
        private static IEnumerator Immediate(RoomHandler room,bool reverse,bool fail)
        {
            room.IsDarkAndTerrifying=!reverse;
            RenderSettings.ambientIntensity=reverse ? 1 : .2f;
            GameManager.Instance.Dungeon.PlayerIsLight=!reverse;
            if (fail) throw new InvalidOperationException("native-lighting-failure");
            yield break;
        }
        public static int Main()
        {
            var room=Setup();
            var host=Instance=new EtgMultiplayerPlugin();
            IEnumerator start=Wrap(room,false);
            Check(nativeSteps==0 && host.observedRoomLighting[room].Packet==null,"factory does not run native");
            Check(start.MoveNext() && (string)start.Current=="native-yield" && nativeSteps==1,
                "native yield passes once");
            Check(BitConverter.ToSingle(host.observedRoomLighting[room].Packet,20)==.4f,"sample follows native step");
            Check(start.MoveNext() && !start.MoveNext() && nativeSteps==2 && (host.observedRoomLighting[room].Packet[5]&3)==3,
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
            room=Setup(); Instance=host=new EtgMultiplayerPlugin();
            IEnumerator reverse=Wrap(room,true);
            reverse.MoveNext();
            Check((host.observedRoomLighting[room].Packet[5]&RoomLightingWire.Active)!=0,"reverse fade remains active");
            reverse.MoveNext(); reverse.MoveNext();
            Check(host.observedRoomLighting[room].Packet[5]==0 && BitConverter.ToSingle(host.observedRoomLighting[room].Packet,20)==1,
                "reverse completion publishes recovered terminal");
            Time.unscaledTime=1; host.TickRoomLighting();
            byte[] terminal=host.sent[0];
            Array.Copy(BitConverter.GetBytes(100u),0,terminal,8,4);
            room=Setup(); Instance=client;
            client.HandleRoomLighting(dark); client.TickRoomLighting();
            client.HandleRoomLighting(terminal); client.TickRoomLighting();
            Check(RenderSettings.ambientIntensity==1 && !room.IsDarkAndTerrifying && client.lightingRoom==null,
                "terminal traverses stream and releases lease");
            room=Setup(); Instance=host=new EtgMultiplayerPlugin();
            IEnumerator older=Wrap(room,false); older.MoveNext();
            IEnumerator newer=Wrap(room,true); newer.MoveNext();
            byte[] current=host.observedRoomLighting[room].Packet;
            older.MoveNext(); ((IDisposable)older).Dispose();
            Check(object.ReferenceEquals(current,host.observedRoomLighting[room].Packet),"superseded observer cannot publish or clear");
            ((IDisposable)newer).Dispose();
            Check(host.observedRoomLighting.Count==0,"interrupted current observer stops repair");
            IEnumerator reset=Wrap(room,false); reset.MoveNext(); host.ClearRoomLightingObservation(); reset.MoveNext();
            Check(host.observedRoomLighting.Count==0,"reset invalidates pending native observer");
            room=Setup(); Instance=host=new EtgMultiplayerPlugin();
            RoomHandler secondRoom=new RoomHandler { area=new Area { basePosition=new IntVector2(7,8) } };
            GameManager.Instance.Dungeon.data.rooms.Add(secondRoom);
            IEnumerator firstDark=Wrap(room,false,.1f); firstDark.MoveNext(); firstDark.MoveNext();
            Check(RenderSettings.ambientIntensity==1,"native sampling does not write visible host lighting");
            host.TickRoomLightingVisual();
            Check(RenderSettings.ambientIntensity==.1f,"host selects its current room observed lighting");
            IEnumerator secondDark=Wrap(secondRoom,false,.3f); secondDark.MoveNext(); secondDark.MoveNext(); secondDark.MoveNext();
            Check(RenderSettings.ambientIntensity==.1f && secondRoom.IsDarkAndTerrifying,
                "remote room native state changes without changing host current room light");
            firstDark.MoveNext();
            Check(BitConverter.ToSingle(host.observedRoomLighting[room].Packet,20)==.1f
                && BitConverter.ToSingle(host.observedRoomLighting[secondRoom].Packet,20)==.3f,
                "completion keeps each room final sample instead of another room global values");
            host.TickRoomLighting();
            Check(host.sent.Count==2,"both simultaneous dark rooms are renewed");
            IEnumerator firstEnd=Wrap(room,true); firstEnd.MoveNext();
            host.TickRoomLightingVisual();
            Check(!room.IsDarkAndTerrifying && RenderSettings.ambientIntensity==.6f
                && host.lightingSuppressedRoom==null,"native reverse flag change does not suppress host recovery fade");
            firstEnd.MoveNext(); firstEnd.MoveNext(); host.TickRoomLightingVisual();
            Check(RenderSettings.ambientIntensity==1 && GameManager.Instance.Dungeon.PlayerIsLight
                && GameManager.Instance.Dungeon.PlayerLightRadius==4.5f,
                "host terminal restores saved floor baseline");
            Check(host.observedRoomLighting[room].Packet[5]==0
                && (host.observedRoomLighting[secondRoom].Packet[5]&3)==3,
                "ending one room retains the other room dark plateau");
            Time.unscaledTime=3; host.TickRoomLighting();
            Check(host.sent.Count==4,"dark plateau and recovered room both continue repair beyond lease duration");
            GameManager.Instance.PrimaryPlayer.CurrentRoom=secondRoom; host.TickRoomLightingVisual();
            Check(RenderSettings.ambientIntensity==.3f,"host entering another dark room selects its retained sample");
            GameManager.Instance.PrimaryPlayer.CurrentRoom=room; host.TickRoomLightingVisual();
            Check(RenderSettings.ambientIntensity==1 && secondRoom.IsDarkAndTerrifying,
                "host leaves global lighting behind without clearing remote room gameplay darkness");
            room=Setup(); Instance=host=new EtgMultiplayerPlugin();
            IEnumerator instant=Immediate(room,false,false);
            ObserveRoomLightingCoroutine(room,false,ref instant); instant.MoveNext();
            Check(RenderSettings.ambientIntensity==1
                && BitConverter.ToSingle(host.observedRoomLighting[room].Packet,20)==.2f,
                "zero-duration native step is sampled and visible globals are restored");
            host.TickRoomLightingVisual();
            instant=Immediate(room,true,false);
            ObserveRoomLightingCoroutine(room,true,ref instant); instant.MoveNext(); host.TickRoomLightingVisual();
            Check(RenderSettings.ambientIntensity==1 && !room.IsDarkAndTerrifying,
                "zero-duration reverse restores host light without suppression");
            instant=Immediate(room,false,true);
            ObserveRoomLightingCoroutine(room,false,ref instant);
            bool failed=false;
            try { instant.MoveNext(); } catch (InvalidOperationException) { failed=true; }
            Check(failed && RenderSettings.ambientIntensity==1 && !host.observedRoomLighting.ContainsKey(room),
                "failed native step restores visible globals and retires failed observation");
            room=Setup(); Instance=client=new EtgMultiplayerPlugin { IsClient=true,hosting=false };
            int beforeLocal=nativeSteps;
            IEnumerator local=Wrap(room,false);
            Check(!local.MoveNext() && nativeSteps==beforeLocal && RenderSettings.ambientIntensity==1,
                "client room event cannot mutate global lighting before host state");
            client.HandleRoomLighting(dark); client.TickRoomLighting();
            Check(RenderSettings.ambientIntensity==.1f && client.lightingRoom==room,
                "host dark frame acquires lighting after client room event");
            IEnumerator localEnd=Wrap(room,true);
            Check(!localEnd.MoveNext() && RenderSettings.ambientIntensity==.1f,
                "client clear event cannot overwrite active host lighting");
            client.HandleRoomLighting(terminal); client.TickRoomLighting();
            Check(RenderSettings.ambientIntensity==1 && !room.IsDarkAndTerrifying,
                "host terminal restores client darkness without local enemy death");
            room=Setup(); Instance=client=new EtgMultiplayerPlugin { IsClient=true,hosting=false };
            local=Wrap(room,false); local.MoveNext();
            client.HandleRoomLighting(dark); client.TickRoomLighting();
            GameManager.Instance.PrimaryPlayer.CurrentRoom=new RoomHandler { area=new Area { basePosition=new IntVector2(7,8) } };
            client.TickRoomLighting();
            Check(RenderSettings.ambientIntensity==1 && !room.IsDarkAndTerrifying && client.lightingRoom==null,
                "leaving dark room restores global light even without terminal");
            room=Setup(); Instance=new EtgMultiplayerPlugin { IsClient=true,hosting=false,sessionStarted=false };
            local=Wrap(room,false); local.MoveNext(); local.MoveNext();
            Check(RenderSettings.ambientIntensity==.1f && room.IsDarkAndTerrifying,
                "outside multiplayer native room lighting remains active");
            Console.WriteLine("PASS lighting integration checks="+checks+" nativeUnityExecution=False harmonyPatched=False");
            return 0;
        }
    }
}
