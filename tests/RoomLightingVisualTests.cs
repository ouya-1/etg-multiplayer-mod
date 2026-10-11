using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;
namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public static class RenderSettings { public static float ambientIntensity = 1f; }
    public struct Color
    {
        public float r,g,b,a;
        public Color(float r,float g,float b,float a) { this.r=r; this.g=g; this.b=b; this.a=a; }
    }
}
public struct IntVector2 { public int x,y; public IntVector2(int x,int y) { this.x=x;this.y=y; } }
namespace Dungeonator
{
    public class Area { public IntVector2 basePosition = new IntVector2(4,5); }
    public class RoomHandler { public Area area = new Area(); public bool IsDarkAndTerrifying; }
    public class Dungeon
    {
        public bool PlayerIsLight = true;
        public float PlayerLightRadius = 4.5f, PlayerLightIntensity = 3.8f;
        public Color PlayerLightColor = new Color(1,1,1,1);
    }
}
public class PlayerController { public RoomHandler CurrentRoom = new RoomHandler(); }
public class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public static bool HasInstance { get { return Instance != null; } }
    public float pointLightMultiplier = 1f;
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient = true, sessionStarted = true;
        private readonly Dictionary<int,RoomLightingStream> roomLightingStreams = new Dictionary<int,RoomLightingStream>();
        private static int NetworkRoomKey(IntVector2 p) { return p.x * 10001 + p.y; }
        private uint sequence;
        private static int checks;
        private static void Check(bool value,string label) { checks++; if (!value) throw new Exception("FAIL " + label); }
        private void Receive(byte flags)
        {
            var room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
            int key = NetworkRoomKey(room.area.basePosition);
            if (!roomLightingStreams.ContainsKey(key)) roomLightingStreams.Add(key,new RoomLightingStream(4,5));
            float[] values = flags == 0 ? new float[] {1,0,0,1,1,1,1,1} : new float[] {.1f,7,4,0,.2f,.3f,.4f,1};
            Check(roomLightingStreams[key].Accept(RoomLightingWire.Encode(WireProtocol.Revision,++sequence,4,5,flags,values),
                WireProtocol.Revision,Time.unscaledTime),"receipt accepted");
            TickRoomLightingVisual();
        }
        private static EtgMultiplayerPlugin Fresh()
        {
            GameManager.Instance = new GameManager(); Pixelator.Instance = new Pixelator();
            RenderSettings.ambientIntensity = 1; Time.unscaledTime = 0;
            return new EtgMultiplayerPlugin();
        }
        public static int Main()
        {
            var p=Fresh(); p.Receive(7);
            Check(RenderSettings.ambientIntensity == .1f && GameManager.Instance.Dungeon.PlayerLightRadius == 7
                && Pixelator.Instance.pointLightMultiplier == 0 && GameManager.Instance.PrimaryPlayer.CurrentRoom.IsDarkAndTerrifying,
                "active applies actual values");
            p.Receive(0);
            Check(RenderSettings.ambientIntensity == 1 && GameManager.Instance.Dungeon.PlayerLightRadius == 0
                && !GameManager.Instance.Dungeon.PlayerIsLight && p.lightingRoom == null,"terminal keeps native recovered values");
            p=Fresh(); p.Receive(7); Time.unscaledTime=2; p.TickRoomLightingVisual();
            Check(RenderSettings.ambientIntensity == 1 && GameManager.Instance.Dungeon.PlayerLightRadius == 4.5f,
                "expired lease restores owned values");
            p=Fresh(); p.Receive(7);
            GameManager.Instance.PrimaryPlayer.CurrentRoom = new RoomHandler { area = new Area {basePosition=new IntVector2(8,9)} };
            p.TickRoomLightingVisual(); Check(RenderSettings.ambientIntensity == 1,"leaving restores");
            p=Fresh(); p.Receive(7); GameManager.Instance.IsLoadingLevel=true; p.TickRoomLightingVisual();
            Check(RenderSettings.ambientIntensity == 1,"loading restores same world");
            p=Fresh(); p.Receive(7); GameManager.Instance.Dungeon=new Dungeon();
            RenderSettings.ambientIntensity=.1f; p.roomLightingStreams.Clear(); p.TickRoomLightingVisual();
            Check(RenderSettings.ambientIntensity == .1f,"old world cannot restore global ambient");
            Check(Pixelator.Instance.pointLightMultiplier == 0,"old world cannot restore shared pixelator");
            p=Fresh(); p.Receive(7); RenderSettings.ambientIntensity=.6f; p.TickRoomLightingVisual();
            Check(RenderSettings.ambientIntensity == .6f && GameManager.Instance.Dungeon.PlayerLightRadius == 4.5f,
                "new local owner preserved with other fields restored");
            p.Receive(7); Check(RenderSettings.ambientIntensity == .6f,"local takeover suppresses steady repair");
            p.Receive(0); p.Receive(7); Check(RenderSettings.ambientIntensity == .1f,"later attack can acquire");
            p=Fresh(); p.lightingLocalGeneration=new object(); p.Receive(7);
            Check(RenderSettings.ambientIntensity == 1,"native coroutine owns lighting");
            p=Fresh(); p.IsClient=false; p.Receive(7); Check(RenderSettings.ambientIntensity == 1,"host cannot apply");
            p=Fresh(); p.sessionStarted=false; p.Receive(7); Check(RenderSettings.ambientIntensity == 1,"inactive session cannot apply");
            p=Fresh(); p.Receive(0); Check(GameManager.Instance.Dungeon.PlayerLightRadius == 4.5f,"unowned terminal ignored");
            p=Fresh(); p.Receive(7); Pixelator.Instance=new Pixelator(); p.roomLightingStreams.Clear(); p.TickRoomLightingVisual();
            Check(Pixelator.Instance.pointLightMultiplier == 1,"replacement pixelator preserved");
            p=Fresh(); p.Receive(7); p.ClearRoomLightingVisual(); p.ClearRoomLightingVisual();
            Check(RenderSettings.ambientIntensity == 1,"cleanup idempotent");
            Console.WriteLine("PASS room lighting visual checks="+checks+" nativeUnityExecution=False");
            return 0;
        }
    }
}
