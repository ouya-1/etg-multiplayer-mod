#requires -Version 7
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '../../../src'
$door=Get-Content -Raw (Join-Path $src 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerCrestState.cs')
$owner=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($door).GetRoot().Members[0].Members[0]
$conversation=Get-Content -Raw (Join-Path $src 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerCrestConversation.cs')
$commit=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($conversation).GetRoot().Members[0].Members[0].Members |
    Where-Object { $_.Identifier.ValueText -eq 'StartCommittedCrestDoor' } | ForEach-Object ToString
$members=$owner.Members | Where-Object {
    $_.Identifier.ValueText -in 'CrestDoorBinding','CrestDoorOffering','CrestDoorTerminal','CrestStateTailState',
        'CrestDoorInWorld','FindCrestDoor','CrestDoorNativeFinished','CrestDoorOpenPostfix','CrestDoorOpenObserver',
        'HandleCrestDoorState','TickCrestDoorStates' -or $_.Declaration.Variables.Identifier.ValueText -in
        'crestDoorBindings','crestStateTailState','crestDoorOfferingScope','CrestDoorCapacity'
} | ForEach-Object ToString
$wire=foreach($name in 'PacketSlice','CrestWire'){
    $text=Get-Content -Raw (Join-Path $src "Networking/EtgMultiplayer$name.cs")
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot().Members[0].ToString()
}
$fixture=@'
using System;
using System.Collections;
using System.Collections.Generic;
namespace EtgMultiplayer {
public class EtgMultiplayerPlugin {
    class PlayerController {}
    class PassiveItem {}
    class RoomHandler {}
    class CrestOfferingTransaction {
        public CrestOfferingTransaction frame {get{return this;}}
        public int door=88,floor=1,x=2,y=3;
    }
    class Dungeon {
        public Dungeon data {get{return this;}}
        public List<RoomHandler> rooms=new List<RoomHandler>();
        public void StartCoroutine(IEnumerator routine){while(routine.MoveNext()){} }
    }
    class GameManager {
        public static GameManager Instance=new GameManager();
        public static bool HasInstance=true;
        public Dungeon Dungeon=new Dungeon();
        public GameManager MainCameraController {get{return this;}}
        public void StopContinuousScreenShake(object source){}
    }
    struct Vector2 {public const float zero=0;}
    internal struct Vector3 {
        public float x,y;
        public static Vector3 down=new Vector3{y=-1};
        public static Vector3 operator +(Vector3 start,Vector3 offset){return new Vector3{x=start.x+offset.x,y=start.y+offset.y};}
        public static Vector3 operator *(Vector3 value,float factor){return new Vector3{y=value.y*factor};}
    }
    internal class SpeculativeRigidbody {
        public float Velocity;
        public Vector3 position=new Vector3{y=7};
        public SpeculativeRigidbody transform {get{return this;}}
        public int updates;
        public void Reinitialize(){updates++;}
    }
    public class CrestDoorController {
        public bool isActiveAndEnabled=true,open,enabled;
        internal Vector3 position=new Vector3{x=2,y=3};
        internal SpeculativeRigidbody SarcoRigidbody=new SpeculativeRigidbody();
        public CrestDoorController transform {get{return this;}}
        public CrestDoorController CrestSprite {get{return this;}}
        public CrestDoorController renderer {get{return this;}}
        public IEnumerator Open(){IEnumerator native=Slide();CrestDoorOpenPostfix(this,ref native);return native;}
        IEnumerator Slide(){open=true;enabled=true;SarcoRigidbody.Velocity=-0.5f;yield return null;SarcoRigidbody.Velocity=0;}
    }
    static readonly System.Reflection.MethodInfo CrestOpen=typeof(CrestDoorController).GetMethod("Open");
    static readonly System.Reflection.FieldInfo CrestIsOpen=typeof(CrestDoorController).GetField("open");
    static EtgMultiplayerPlugin Instance;
    int hostFloorCounter=1,myFloor=1;
    bool hosting=true,sessionStarted=true,IsClient;
    uint sessionEpoch=3;
    const uint Magic=123;
    const byte ProtocolRevision=255;
    byte[] last;
    static int EnvironmentId(int kind,CrestDoorController door){return 88;}
    bool EnvironmentSceneReady(){return true;}
    void BroadcastWorldPacket(byte[] packet){last=packet;}
    void EnvironmentLogThrottled(string key,string message){throw new Exception(message);}
    static CrestDoorBinding Bind(bool queued){
        crestDoorBindings.Clear();
        var binding=new CrestDoorBinding{room=new RoomHandler(),door=new CrestDoorController(),dungeon=GameManager.Instance.Dungeon,queued=queued};
        binding.dungeon.rooms.Add(binding.room);
        crestDoorBindings.Add(binding);
        return binding;
    }
    static void Check(bool valid,string label){if(!valid)throw new Exception(label);}
    public static void Run(){
        var restored=Instance=new EtgMultiplayerPlugin();
        var closed=Bind(false);
        closed.door.isActiveAndEnabled=false;
        restored.StartCommittedCrestDoor(new CrestOfferingTransaction{floor=2});
        Check(!closed.started,"stale transaction");
        restored.StartCommittedCrestDoor(new CrestOfferingTransaction());
        Check(closed.completed && closed.door.enabled,"restored inactive offering");
        foreach(string mode in new[]{"normal","inactive","dispose","stale"}){
            var host=Instance=new EtgMultiplayerPlugin();
            var binding=Bind(true);
            var slide=binding.door.Open();
            var body=binding.door.SarcoRigidbody;
            Check(slide.MoveNext() && body.Velocity<0 && !binding.completed,"native slide");
            body.position=new Vector3{y=6.5f};
            if(mode=="inactive")binding.door.isActiveAndEnabled=false;
            if(mode=="stale")host.sessionEpoch++;
            if(mode=="dispose")((IDisposable)slide).Dispose();
            Check(!slide.MoveNext() && body.Velocity==0,"stop motion");
            ((IDisposable)slide).Dispose();
            host.TickCrestDoorStates(1);
            if(mode=="stale"){
                Check(host.last==null && !binding.completed && body.updates==0,"no stale publication");continue;
            }
            Check(body.position.y==5 && body.updates==1 && binding.completed && host.last!=null,"one exact terminal");
            var first=host.last;
            host.TickCrestDoorStates(1);
            Check(host.last!=first,"periodic host replay");
            var client=Instance=new EtgMultiplayerPlugin{IsClient=true,hosting=false};
            var remote=Bind(false);
            remote.door.isActiveAndEnabled=mode!="inactive";
            client.HandleCrestDoorState(first);
            client.TickCrestDoorStates(1);
            client.HandleCrestDoorState(host.last);
            client.TickCrestDoorStates(1);
            Check(remote.completed && remote.door.open && remote.door.enabled && remote.door.SarcoRigidbody.position.y==5
                && remote.door.SarcoRigidbody.updates==1,"client terminal exactly once");
        }
    }
'@
$code=(@($fixture,$commit)+$members+@('}}')+$wire) -join "`n"
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
'PASS crest: normal, deactivation, disposal, stale session, client terminal replay and duplicate'
