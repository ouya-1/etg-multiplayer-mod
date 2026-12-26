#requires -Version 7.0
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../../../support/t3/Session/HighLockSources.ps1') (Join-Path $PSScriptRoot '../../../../src')
$flow = Get-T3Members RoomPresentation 'RoomPresentationInterval RoomPresentationBossLogInterval RoomPresentationQuietLogInterval
    RoomPresentationRescanInterval RoomWater OccDiagRoomStat SpecialCameraZoomContextMask IsSpecialCameraZoomContextActive
    TickCameraZoomBaseline ApplyZoomLeaseRelative ReleaseZoomLease ResetCameraZoomLeases TickRoomPresentation
    ResolveRoomWater ScanForWaterHelper ReassertRoomWaterPresentation AdoptRoomForHelper QuadAlive ReadWaterField
    ResolveNativeWaterHelperType ResolveNativeWaterToggle ResolveNativeWaterField NativeWaterHelperType NativeWaterToggle
    NativeWaterRoomField NativeWaterQuadField NativeWaterCachedField NativeWaterMaterialField
    LogRoomPresentation CachedLabel QuadLabel Reason Caustic FormatColor' RoomPresentationFlow
$body = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using Flow = EtgMultiplayer.RoomPresentationFlow;
namespace UnityEngine {
    static class Time { internal static float unscaledTime; }
    static class Mathf {
        public static float Min(float left,float right) { return Math.Min(left,right); }
        public static float Max(float left,float right) { return Math.Max(left,right); }
        public static float Abs(float value) { return Math.Abs(value); }
        public static float Clamp(float value,float low,float high) { return Math.Min(high,Math.Max(low,value)); }
    }
}
class CameraController {
    public float OverrideZoomScale=2, CurrentZoomScale=3;
    public bool ManualControl;
    public void SetZoomScaleImmediate(float value) { OverrideZoomScale=CurrentZoomScale=value; }
}
class Pixelator {
    public static Pixelator Instance;
    public static bool HasInstance { get { return Instance!=null; } }
    public float pointLightMultiplier;
}
class GameManager {
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance!=null; } }
    public static bool IsBossIntro;
    public static Settings Options=new Settings();
    public bool IsLoadingLevel, IsPaused;
    public CameraController MainCameraController=new CameraController();
    public PlayerController PrimaryPlayer=new PlayerController();
    public Dungeon Dungeon=new Dungeon();
}
class Settings { public bool RealtimeReflections; }
class Dungeon { public static bool IsGenerating; public bool PlayerIsLight; public float PlayerLightRadius,PlayerLightIntensity; }
class PlayerController { public RoomHandler CurrentRoom; }
class PrototypeDungeonRoom { public enum RoomCategory { NORMAL,BOSS } }
class RoomEventDefinition { public string condition,action; }
struct IntVector2 { public int x,y; }
class Area {
    public IntVector2 basePosition=new IntVector2 { x=4,y=7 };
    public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory=PrototypeDungeonRoom.RoomCategory.BOSS;
    public Area runtimePrototypeData;
    public List<RoomEventDefinition> roomEvents;
}
class RoomHandler {
    public Area area=new Area();
    public Transform hierarchyParent=new Transform();
    public bool IsDarkAndTerrifying;
    public string visibility;
    public string GetRoomName() { return "probe"; }
    public enum ActiveEnemyType { All }
    public List<AIActor> GetActiveEnemies(ActiveEnemyType type) { return null; }
}
class Transform {
    public Transform parent;
    public Transform position { get { return this; } }
    public RoomHandler GetAbsoluteRoom() { return null; }
    public T GetComponent<T>() where T:class { return null; }
    public MeduziWaterHelper helper;
    public int scans;
    public Component[] GetComponentsInChildren(Type type,bool includeInactive) {
        scans++;
        return includeInactive && type==typeof(MeduziWaterHelper) && helper!=null ? new Component[]{helper} : null;
    }
}
class AIActor : Transform { public RoomHandler ParentRoom; }
class Component { public Transform transform=new Transform(); public GameObject gameObject=new GameObject(); }
class GameObject { public int layer; }
static class LayerMask { public static string LayerToName(int layer) { return null; } }
static class RenderSettings { public static float ambientIntensity; }
struct Color { public float r,g,b; public static Color black; }
class Material { public Color GetColor(string name) { return Color.black; } }
class MeduziWaterHelper : Component {
    public RoomHandler m_room;
    public Component m_quadInstance;
    public int calls;
    public bool applied;
    void ToggleToState(bool enabled) { calls++; applied=enabled; m_quadInstance=new Component(); }
}
namespace EtgMultiplayer {
    $(Get-T3Members CameraZoom CameraZoom '')
    class RoomPresentationPort {
        $(Get-T3Members RoomMusic RoomPresentationState)
        readonly internal RoomPresentationState State=new RoomPresentationState();
        internal bool SessionStarted=true, ClientBossIntro, HasBossDeath, PastSceneActive, MinigameActive, PunchoutActive,
            ClientMechCameraApplied, BossCombatViewLeaseApplied, HasBossChildrenRetirements;
        internal string PresentationTag="probe", Side="client", trace="";
        internal int logs;
        internal void Log(string message) { logs++; }
        $(Get-T3Members Rooms NetworkRoomKey)
        internal static int RoomKey(IntVector2 origin) { return NetworkRoomKey(origin); }
        internal void ReleaseMechCamera() { trace+="M"; }
        internal void ReleaseCombatView() { trace+="B"; }
        internal void ResetCombatView() {
            if (State.zoom.ActiveLeases!=0 || GameManager.Instance.MainCameraController.OverrideZoomScale!=2)
                throw new Exception("reset before lease restoration");
            trace+="b";
        }
        internal void ResetMechLease() { trace+="m"; }
    }
    static class RoomPresentationFlow {
        internal static bool roomDiagEnabled;
        static void TickOcclusionDiagnostic(RoomPresentationPort port,RoomHandler room) {}
        $flow
    }
    public static class RoomChecks {
        static void Check(bool ok,string label) { if(!ok) throw new Exception(label); }
        static void Zoom() {
            var port=new RoomPresentationPort();
            var game=GameManager.Instance=new GameManager();
            var camera=game.MainCameraController;
            Time.unscaledTime=0;
            Check(!Flow.IsSpecialCameraZoomContextActive(port,game),"ordinary context");
            Flow.TickCameraZoomBaseline(port);
            Flow.ApplyZoomLeaseRelative(port,1,camera,0.5f,0.5f,true,false);
            Flow.ApplyZoomLeaseRelative(port,2,camera,1.5f,0.25f,true,false);
            Check(port.State.zoom.ActiveLeases==3 && Flow.IsSpecialCameraZoomContextActive(port,game),"two leases");
            Flow.ReleaseZoomLease(port,1,camera,false,false);
            Flow.ReleaseZoomLease(port,1,camera,false,false);
            Check(port.State.zoom.ActiveLeases==2 && camera.OverrideZoomScale==3 && camera.CurrentZoomScale==0.75f,"B survives A release");
            Flow.ReleaseZoomLease(port,2,camera,false,false);
            Check(port.State.zoom.ActiveLeases==0 && camera.OverrideZoomScale==2 && camera.CurrentZoomScale==3,"last release restores both scales");
            Flow.ApplyZoomLeaseRelative(port,1,camera,0.5f,0.5f,true,false);
            port.ClientMechCameraApplied=port.BossCombatViewLeaseApplied=true;
            Flow.ResetCameraZoomLeases(port);
            Check(port.trace=="MBbm" && camera.CurrentZoomScale==3,"external reset order");
        }
        static void Tick(RoomPresentationPort port,float now,float elapsed) {
            Time.unscaledTime=now;
            Flow.TickRoomPresentation(port,elapsed);
        }
        public static void Missing() {
            var port=new RoomPresentationPort();
            var room=new RoomHandler();
            Check(Flow.ResolveRoomWater(port,room)==null && Flow.ResolveRoomWater(port,room)==null
                && port.logs==1 && room.hierarchyParent.scans==0,"missing helper must log once without scanning");
        }
        public static void Run() {
            Zoom();
            var game=GameManager.Instance=new GameManager();
            var port=new RoomPresentationPort { SessionStarted=false };
            var first=game.PrimaryPlayer.CurrentRoom=new RoomHandler();
            Tick(port,0,0);
            port.SessionStarted=true; game.IsLoadingLevel=true;
            Tick(port,0,0);
            game.IsLoadingLevel=false; Dungeon.IsGenerating=true;
            Tick(port,0.5f,0.5f);
            Dungeon.IsGenerating=false;
            Tick(port,0.75f,0.25f);
            Check(first.hierarchyParent.scans==0,"session, loading, generation and half-second gates");
            Tick(port,1,0.25f);
            Check(first.hierarchyParent.scans==1,"initial boss scan");
            var next=game.PrimaryPlayer.CurrentRoom=new RoomHandler();
            Tick(port,1.5f,0.5f);
            Check(next.hierarchyParent.scans==1 && port.State.roomWaterHelpers.Count==1,"new room at same key must rescan immediately");
            var water=next.hierarchyParent.helper=new MeduziWaterHelper { m_room=next };
            Tick(port,11,9.5f);
            Check(next.hierarchyParent.scans==1 && water.calls==0,"same room scanned before deadline");
            Tick(port,11.5f,0.5f);
            Check(next.hierarchyParent.scans==2 && water.calls==1 && !water.applied,"deadline must find and apply helper");
            Tick(port,12,0.5f);
            Check(water.calls==1,"unchanged settings reapplied");
            GameManager.Options.RealtimeReflections=true;
            Tick(port,12.5f,0.5f);
            Check(water.calls==2 && water.applied && next.hierarchyParent.scans==2,"setting change without rescan");
            var replacement=game.PrimaryPlayer.CurrentRoom=new RoomHandler();
            Tick(port,13,0.5f);
            Check(replacement.hierarchyParent.scans==1 && water.calls==2,"positive cache leaked across rooms");
            Flow.roomDiagEnabled=true;
            Tick(port,13.5f,0.5f); Tick(port,15,1.5f);
            Check(port.logs==1,"boss log too early");
            Tick(port,15.5f,0.5f);
            Check(port.logs==2,"boss log not due");
            var ordinary=game.PrimaryPlayer.CurrentRoom=new RoomHandler();
            ordinary.area.PrototypeRoomCategory=PrototypeDungeonRoom.RoomCategory.NORMAL;
            Tick(port,25,9.5f);
            Check(port.logs==2 && ordinary.hierarchyParent.scans==0,"ordinary room scan or early log");
            Tick(port,25.5f,0.5f);
            Check(port.logs==3 && ordinary.hierarchyParent.scans==0,"quiet log deadline");
        }
    }
}
"@
$options='/langversion:5','/nowarn:0649'
Add-Type -TypeDefinition "namespace NoNativeType { $body }" -CompilerOptions $options
[NoNativeType.EtgMultiplayer.RoomChecks]::Missing()
Add-Type -TypeDefinition $body -CompilerOptions $options
[EtgMultiplayer.RoomChecks]::Run()
'PASS room presentation: camera leases, reset, room identity, missing helper, scan, reflection and log deadlines.'
