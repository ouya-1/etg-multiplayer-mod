using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x*x+y*y; } }
        public static Vector2 operator -(Vector2 a,Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
        public static implicit operator Vector3(Vector2 p) { return new Vector3(p.x,p.y,1); }
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
    }
    public struct Rect
    {
        public float x,y,width,height;
        public Rect(float x,float y,float width,float height) { this.x=x; this.y=y; this.width=width; this.height=height; }
        public float xMax { get { return x+width; } }
        public float yMax { get { return y+height; } }
        public float yMin { get { return y; } }
        public bool Overlaps(Rect b) { return x < b.xMax && xMax > b.x && y < b.yMax && yMax > b.y; }
    }
    public struct Color
    {
        public float r,g,b,a;
        public Color(float r,float g,float b,float a=1) { this.r=r; this.g=g; this.b=b; this.a=a; }
    }
    public static class Screen { public static int width,height; }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Min(float a,float b) { return Math.Min(a,b); }
        public static float Max(float a,float b) { return Math.Max(a,b); }
        public static int Max(int a,int b) { return Math.Max(a,b); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Clamp(float v,float min,float max) { return Math.Max(min,Math.Min(max,v)); }
        public static float Clamp01(float v) { return Clamp(v,0,1); }
    }
    public sealed class Camera
    {
        public Rect pixelRect;
        public Vector3 viewport;
        public Vector3 WorldToViewportPoint(Vector3 point) { return viewport; }
        public Vector3 WorldToScreenPoint(Vector3 point)
        { return new Vector3(pixelRect.x+viewport.x*pixelRect.width,pixelRect.y+viewport.y*pixelRect.height,viewport.z); }
    }
    public sealed class Texture2D { public static Texture2D whiteTexture=new Texture2D(); }
    public sealed class Draw
    {
        public Rect rect; public Color color; public string text;
    }
    public static class GUI
    {
        public static Color color;
        public static List<Draw> draws=new List<Draw>();
        public static void DrawTexture(Rect rect,Texture2D texture) { draws.Add(new Draw { rect=rect,color=color }); }
    }
}
public enum PlayerInputState { AllInput }
public enum ColliderType { HitBox }
public sealed class Body { public Vector2 GetUnitCenter(ColliderType type) { return Vector2.zero; } }
public sealed class PlayerController
{
    public bool IsInputOverridden;
    public PlayerInputState CurrentInputState;
    public Body specRigidbody=new Body();
}
public sealed class CameraController { public Camera Camera=new Camera(); }
public sealed class GameManager
{
    public static GameManager Instance=new GameManager();
    public bool IsFoyer,IsLoadingLevel,IsPaused;
    public PlayerController PrimaryPlayer=new PlayerController();
    public CameraController MainCameraController=new CameraController();
}
namespace EtgMultiplayer
{
    public static class UiSkin
    {
        public static void DrawTip(Rect rect,string text,int size,Color? color=null)
        { GUI.draws.Add(new Draw { rect=rect,text=text }); }
    }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class CoopLife { public bool downed=true; public float progress; }
        private Dictionary<int,CoopLife> coopLives=new Dictionary<int,CoopLife>();
        private const float RescueDuration=3f,RescueRadius=2.5f,RecoverySeconds=.75f;
        private const byte LifePhaseRecovering=5;
        private byte localLifePhase;
        private float localRecoveryStart,scale;
        private bool sessionStarted=true,IsClient,localDowned,settlementPending,settlementFinalized,panelOpen;
        private int mySlot=1;
        private float HudScale() { return scale; }
        private string name="Teammate";
        private string DisplayName(int slot) { return name; }
        private bool TryCoopPosition(int slot,out Vector2 position) { position=Vector2.zero; return true; }
        private bool SessionOverlayAllowed() { return true; }
        private string MenuText(string english,string chinese) { return english; }
        private int centered;
        private string centeredText;
        private void DrawCenteredHint(string text,Color color) { centered++; centeredText=text; }
        private static int checks;
        private static void Assert(bool value,string message) { checks++; if (!value) throw new Exception("FAIL: "+message); }
        public static int Main()
        {
            try
            {
                foreach (int height in new[] { 360,720,1080,1440,2160 })
                foreach (bool letterbox in new[] { false,true })
                foreach (float vx in new[] { .001f,.5f,.999f })
                foreach (float vy in new[] { .001f,.5f,.999f })
                foreach (bool client in new[] { false,true })
                foreach (float progress in new[] { 1.5f,0f,3f })
                {
                    Screen.height=height; Screen.width=height*16/9;
                    Camera camera=GameManager.Instance.MainCameraController.Camera;
                    camera.pixelRect=letterbox ? new Rect(40,30,Screen.width-80,height-60) : new Rect(0,0,Screen.width,height);
                    camera.viewport=new Vector3(vx,vy,1);
                    EtgMultiplayerPlugin p=new EtgMultiplayerPlugin { IsClient=client,scale=Math.Max(1f,Math.Min(2.25f,height/1080f)) };
                    p.name=new string('W',80);
                    int target=client ? 0 : 1;
                    p.coopLives[target]=new CoopLife { progress=progress };
                    GUI.draws.Clear();
                    p.DrawCoopLife(); p.DrawRescueHints();
                    Assert(GUI.draws.Exists(d => d.text == "Hold interact to revive"),
                        "rescue prompt does not hardcode the default key");
                    Draw fill=null,track=null;
                    foreach (Draw draw in GUI.draws)
                    {
                        if (draw.text == null && draw.color.g == .8f) fill=draw;
                        if (draw.text == null && draw.color.g == .12f) track=draw;
                    }
                    Assert(fill != null,"native draw path emits progress fill");
                    foreach (Draw draw in GUI.draws)
                        if (draw.text != null) Assert(!draw.rect.Overlaps(fill.rect),"rescuer prompt/name does not cover progress");
                    Assert(track != null,"zero/cancelled progress retains visible track");
                    Assert(Math.Abs(fill.rect.width-track.rect.width*progress/3f)<.01f,"fill follows actual progress");
                    foreach (Draw draw in GUI.draws)
                    {
                        Assert(draw.rect.x >= camera.pixelRect.x && draw.rect.xMax <= camera.pixelRect.xMax+.01f
                            && draw.rect.y >= Screen.height-camera.pixelRect.yMax
                            && draw.rect.yMax <= Screen.height-camera.pixelRect.yMin+.01f,"stack remains inside rendered viewport");
                        if (draw.text != null) Assert(draw.text.Length < 40,"long names are bounded before wrapping");
                    }
                    p.localDowned=true; p.centered=0; GUI.draws.Clear();
                    p.DrawCoopLife(); p.DrawRescueHints();
                    Assert(p.centered == 1,"downed viewer preserves local hint");
                    Assert(p.centeredText == "You are down - waiting for a teammate to revive you",
                        "downed viewer does not assume teammate key bindings");
                    Assert(GUI.draws.FindAll(d => d.text != null).Count == 1,"downed viewer has no rescuer overlay");
                    p.coopLives[target].downed=false; p.localDowned=false; GUI.draws.Clear();
                    p.DrawCoopLife(); p.DrawRescueHints();
                    Assert(GUI.draws.Count == 0,"completed revival removes downed UI");
                }
                Console.WriteLine("PASS checks="+checks); return 0;
            }
            catch (Exception error) { Console.WriteLine(error.Message); return 1; }
        }
    }
}
