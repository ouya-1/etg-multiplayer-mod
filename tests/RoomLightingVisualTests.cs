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
        private bool IsClient = true, sessionStarted = true, hosting;
        private sealed class RoomLightingObservation { public byte[] Packet; }
        private readonly Dictionary<RoomHandler,RoomLightingObservation> observedRoomLighting =
            new Dictionary<RoomHandler,RoomLightingObservation>();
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
            p=Fresh(); p.IsClient=false; p.Receive(7); Check(RenderSettings.ambientIntensity == 1,"host cannot apply");
            p=Fresh(); p.sessionStarted=false; p.Receive(7); Check(RenderSettings.ambientIntensity == 1,"inactive session cannot apply");
            p=Fresh(); p.Receive(0); Check(GameManager.Instance.Dungeon.PlayerLightRadius == 4.5f,"unowned terminal ignored");
            p=Fresh(); p.Receive(7); Pixelator.Instance=new Pixelator(); p.roomLightingStreams.Clear(); p.TickRoomLightingVisual();
            Check(Pixelator.Instance.pointLightMultiplier == 1,"replacement pixelator preserved");
            p=Fresh(); p.Receive(7); p.ClearRoomLightingVisual(); p.ClearRoomLightingVisual();
            Check(RenderSettings.ambientIntensity == 1,"cleanup idempotent");
            Console.WriteLine("PASS room lighting visual checks="+checks+" nativeUnityExecution=False");
            Console.WriteLine("ORIGINAL_CONTROLS_PASS checks="+checks);
            return ReuseTargets();
        }
        private static readonly string[] bufferNames = { "lightingCurrent", "lightingSaved", "lightingApplied" };
        private static float[][] Buffers(EtgMultiplayerPlugin p)
        {
            var buffers = new float[3][];
            for (int i=0;i<bufferNames.Length;i++)
            {
                var field = typeof(EtgMultiplayerPlugin).GetField(bufferNames[i],
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                buffers[i] = field == null ? null : (float[])field.GetValue(p);
            }
            return buffers;
        }
        private static float[] Observed()
        {
            Dungeon dungeon=GameManager.Instance.Dungeon;
            Color c=dungeon.PlayerLightColor;
            return new float[] { RenderSettings.ambientIntensity,dungeon.PlayerLightRadius,
                dungeon.PlayerLightIntensity,Pixelator.Instance.pointLightMultiplier,c.r,c.g,c.b,c.a };
        }
        private static void SetNative(float[] values)
        {
            Dungeon dungeon=GameManager.Instance.Dungeon;
            RenderSettings.ambientIntensity=values[0]; dungeon.PlayerLightRadius=values[1];
            dungeon.PlayerLightIntensity=values[2]; Pixelator.Instance.pointLightMultiplier=values[3];
            dungeon.PlayerLightColor=new Color(values[4],values[5],values[6],values[7]);
        }
        private static void CheckValues(float[] actual,float[] expected,string label)
        {
            Check(actual!=null && actual.Length==8,label+" float8");
            for (int i=0;i<8;i++) Check(actual[i]==expected[i],label+" field="+i);
        }
        private void ReceiveValues(byte flags,float[] values)
        {
            var position=GameManager.Instance.PrimaryPlayer.CurrentRoom.area.basePosition;
            int key=NetworkRoomKey(position);
            if (!roomLightingStreams.ContainsKey(key))
                roomLightingStreams.Add(key,new RoomLightingStream(position.x,position.y));
            Check(roomLightingStreams[key].Accept(RoomLightingWire.Encode(WireProtocol.Revision,
                ++sequence,position.x,position.y,flags,values),WireProtocol.Revision,Time.unscaledTime),
                "reuse receipt accepted");
            TickRoomLightingVisual();
        }
        private static void CheckReleased(EtgMultiplayerPlugin p,string label)
        {
            var buffers=Buffers(p);
            for (int i=0;i<buffers.Length;i++) Check(buffers[i]==null,label+" releases "+bufferNames[i]);
            Check(p.lightingRoom==null && p.lightingDungeon==null && p.lightingPixelator==null
                && p.lightingPlayer==null,label+" releases owner");
        }
        private static void CheckNewBuffers(EtgMultiplayerPlugin p,float[][] previous,float[] saved,string label)
        {
            var buffers=Buffers(p);
            for (int i=0;i<buffers.Length;i++)
                Check(buffers[i]!=null && buffers[i].Length==8 && !object.ReferenceEquals(buffers[i],previous[i]),
                    label+" new "+bufferNames[i]);
            Check(!object.ReferenceEquals(buffers[0],buffers[1]) && !object.ReferenceEquals(buffers[0],buffers[2])
                && !object.ReferenceEquals(buffers[1],buffers[2]),label+" independent buffers");
            CheckValues(buffers[1],saved,label+" saves this owner");
        }
        private static int ReuseTargets()
        {
            float[] native={1.2f,6,2.2f,2,.8f,.6f,.4f,.9f};
            float[] active={.15f,8,5,.5f,.1f,.2f,.3f,.7f};
            float[] updated={.3f,9,6,1.5f,.4f,.5f,.6f,.8f};
            var p=Fresh(); SetNative(native); p.ReceiveValues(7,active);
            var buffers=Buffers(p);
            CheckValues(Observed(),active,"reuse first active actual values");
            CheckValues(buffers[1],native,"reuse original saved values");
            p.ReceiveValues(1,updated);
            var after=Buffers(p);
            // The same fixture compiles with actual Git-original Visual: missing reuse is a named target,
            // reached only after every original control, successful receipts, and real active application.
            if (buffers[0]==null || !object.ReferenceEquals(buffers[0],after[0])
                || !object.ReferenceEquals(buffers[2],after[2]))
            {
                Console.WriteLine("MISSING_REUSE same-owner current/applied buffers replaced or absent");
                return 42;
            }
            CheckNewBuffers(p,new float[3][],native,"first ownership");
            CheckValues(after[0],active,"current reads previous application before overwrite");
            CheckValues(after[2],updated,"applied carries new frame");
            CheckValues(Observed(),updated,"all active fields change");
            Check(!GameManager.Instance.Dungeon.PlayerIsLight
                && !GameManager.Instance.PrimaryPlayer.CurrentRoom.IsDarkAndTerrifying,"new active flags apply");
            RoomLightingStream currentStream = p.roomLightingStreams[NetworkRoomKey(
                GameManager.Instance.PrimaryPlayer.CurrentRoom.area.basePosition)];
            byte[] snapA, snapB;
            Check(currentStream.TryGet(Time.unscaledTime, out snapA), "stream snapshot readable on frame 1");
            Time.unscaledTime = 0.016f;
            p.TickRoomLightingVisual();
            Check(currentStream.TryGet(Time.unscaledTime, out snapB)
                && object.ReferenceEquals(snapA, snapB),
                "consecutive visual ticks reuse stream snapshot without allocating");
            Time.unscaledTime = 0.032f;
            p.TickRoomLightingVisual();
            CheckValues(Observed(), updated, "repeated ticks on borrowed snapshot keep all lighting values");
            Check(!GameManager.Instance.Dungeon.PlayerIsLight
                && !GameManager.Instance.PrimaryPlayer.CurrentRoom.IsDarkAndTerrifying,
                "repeated ticks on borrowed snapshot keep flags");
            float[] previous=updated;
            for (int step=1;step<=3;step++)
            {
                float[] next={.3f+.1f*step,9+step,6+step,1.5f+step,
                    .4f+.1f*step,.5f+.1f*step,.6f+.1f*step,.8f+.1f*step};
                Time.unscaledTime=.1f*step; p.ReceiveValues(7,next); after=Buffers(p);
                for (int i=0;i<buffers.Length;i++)
                    Check(object.ReferenceEquals(buffers[i],after[i]),"same-owner retains "+bufferNames[i]+" step="+step);
                CheckValues(after[0],previous,"current is latest native reading step="+step);
                CheckValues(after[1],native,"saved remains independent step="+step);
                CheckValues(after[2],next,"applied refreshed step="+step);
                CheckValues(Observed(),next,"actual visual refreshed step="+step);
                previous=next;
            }
            p.ClearRoomLightingVisual(); CheckReleased(p,"explicit Clear");
            CheckValues(Observed(),native,"Clear restores original not latest scratch");
            p.ClearRoomLightingVisual(); CheckReleased(p,"repeated Clear");
            p.ReceiveValues(7,active); CheckNewBuffers(p,buffers,native,"owner after Clear");
            buffers=Buffers(p); Time.unscaledTime+=RoomLightingWire.LeaseSeconds; p.TickRoomLightingVisual();
            CheckReleased(p,"lease expiry"); CheckValues(Observed(),native,"lease restores original");
            Time.unscaledTime+=.1f; p.ReceiveValues(7,updated);
            CheckNewBuffers(p,buffers,native,"owner after expiry"); buffers=Buffers(p);
            float[] recovered={.7f,0,0,1.2f,.9f,.8f,.7f,.6f};
            p.ReceiveValues(4,recovered); CheckReleased(p,"terminal");
            CheckValues(Observed(),recovered,"terminal retains native recovered values");
            p.TickRoomLightingVisual(); p.ClearRoomLightingVisual();
            CheckReleased(p,"terminal stays unowned"); CheckValues(Observed(),recovered,"no stale saved restore after terminal");
            p.ReceiveValues(7,active); CheckNewBuffers(p,buffers,recovered,"owner after terminal");
            buffers=Buffers(p); p.ClearRoomLightingVisual();
            CheckReleased(p,"release"); CheckValues(Observed(),recovered,"release restores owned fields");
            p.ReceiveValues(7,updated);
            CheckNewBuffers(p,buffers,recovered,"owner after release");
            p.ClearRoomLightingVisual();

            for (int field=0;field<8;field++)
            {
                p=Fresh(); SetNative(native); p.ReceiveValues(7,active); buffers=Buffers(p);
                float[] external=(float[])active.Clone(); external[field]=updated[field]; SetNative(external);
                p.ReceiveValues(1,updated);
                CheckReleased(p,"external write field="+field);
                Check(p.lightingSuppressedRoom==GameManager.Instance.PrimaryPlayer.CurrentRoom,
                    "external write suppressed before applied overwrite field="+field);
                float[] expected=(float[])native.Clone();
                if (field<4) expected[field]=external[field];
                else for (int color=4;color<8;color++) expected[color]=external[color];
                CheckValues(Observed(),expected,"external value kept and other owned fields restored field="+field);
                p.ReceiveValues(7,active); CheckReleased(p,"steady suppression field="+field);
                CheckValues(Observed(),expected,"suppression does not repair field="+field);
                p.ReceiveValues(0,recovered); CheckReleased(p,"unowned terminal clears suppression field="+field);
                CheckValues(Observed(),expected,"unowned terminal cannot apply field="+field);
                p.ReceiveValues(7,updated); CheckNewBuffers(p,buffers,expected,"new attack after external field="+field);
                p.ClearRoomLightingVisual();
            }
            for (int flag=0;flag<2;flag++)
            {
                p=Fresh(); SetNative(native); p.ReceiveValues(7,active);
                if (flag==0) GameManager.Instance.PrimaryPlayer.CurrentRoom.IsDarkAndTerrifying=false;
                else GameManager.Instance.Dungeon.PlayerIsLight=false;
                p.ReceiveValues(1,updated); CheckReleased(p,"external flag="+flag);
                CheckValues(Observed(),native,"external flag restores numeric fields="+flag);
                Check(!GameManager.Instance.PrimaryPlayer.CurrentRoom.IsDarkAndTerrifying
                    && GameManager.Instance.Dungeon.PlayerIsLight==(flag==0),"external flag preserved="+flag);
            }
            for (int owner=0;owner<4;owner++)
            {
                p=Fresh(); SetNative(native); p.ReceiveValues(7,active); buffers=Buffers(p);
                var oldDungeon=GameManager.Instance.Dungeon;
                float[] expected=(float[])native.Clone();
                if (owner==0)
                {
                    GameManager.Instance.Dungeon=new Dungeon();
                    expected=new float[] {active[0],4.5f,3.8f,active[3],1,1,1,1};
                }
                else if (owner==1)
                {
                    Pixelator.Instance=new Pixelator {pointLightMultiplier=2.5f}; expected[3]=2.5f;
                }
                else if (owner==2) GameManager.Instance.PrimaryPlayer.CurrentRoom=new RoomHandler();
                else GameManager.Instance.PrimaryPlayer=new PlayerController {
                    CurrentRoom=GameManager.Instance.PrimaryPlayer.CurrentRoom };
                p.TickRoomLightingVisual(); CheckNewBuffers(p,buffers,expected,"replacement owner="+owner);
                CheckValues(Observed(),active,"replacement owner applies valid stream="+owner);
                p.ClearRoomLightingVisual(); CheckReleased(p,"replacement owner Clear="+owner);
                CheckValues(Observed(),expected,"restore only replacement owner saved values="+owner);
                if (owner==0) Check(oldDungeon.PlayerLightRadius==native[1],"old dungeon own radius restored independently");
            }
            Console.WriteLine("REUSE_TARGETS_PASS checks="+checks+" nativeUnityExecution=False ordinaryMainThread=True");
            return 0;
        }
    }
}
