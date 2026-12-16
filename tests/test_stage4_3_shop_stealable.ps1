#requires -Version 7.0
# Offline C# 5 fixture for the real shop synchronization partial.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../src'
$shop = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerShopStealable.cs')
$environment = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerEnvironment.cs')
$constants = [regex]::Matches($environment, '(?m)^        private const (?:byte|int) (?:EnvironmentTrap|EnvironmentTriggered|EnvironmentPacketSize|EnvironmentFlipDirectionOffset) = [^;]+;')
if ($constants.Count -ne 4) { throw 'Missing production environment constants' }
$fields = ($constants | ForEach-Object Value) -join [Environment]::NewLine
$code = @"
$shop
namespace UnityEngine {
    public struct Vector2 {
        public float x,y;
        public Vector2(float a,float b){x=a;y=b;}
        public float sqrMagnitude {get{return x*x+y*y;}}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
    }
}
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
$fields
        public class Scene {
            public bool valid=true;
            public bool IsValid(){return valid;}
        }
        public class Obj {public Scene scene=new Scene();}
        public class Transform {public Vector2 position;}
        public class BaseShopController {
            public Obj gameObject=new Obj();
            public Transform transform=new Transform();
            public int id,calls;
            public string source;
            public bool IsCapableOfBeingStolenFrom;
            public void SetCapableOfBeingStolenFrom(bool value,string reason){
                IsCapableOfBeingStolenFrom=value;source=reason;calls++;
            }
        }
        static class StaticReferenceManager {
            public static List<BaseShopController> AllShops;
        }
        sealed class EnvironmentState {
            public int id;
            public byte kind,switchDirection;
            public Vector2 position;
            public uint revision;
        }
        static EtgMultiplayerPlugin Instance;
        bool IsClient, hosting=true, sessionStarted=true;
        int hostFloorCounter=1, publishes;
        byte lastStatus,lastAction;
        readonly Dictionary<int,EnvironmentState> environmentStates=new Dictionary<int,EnvironmentState>();
        static int EnvironmentId(byte type,BaseShopController shop){return shop.id;}
        static bool IsFinite(float v){return !float.IsInfinity(v)&&!float.IsNaN(v);}
        void PublishEnvironmentState(EnvironmentState state,byte status,byte action){publishes++;lastStatus=status;lastAction=action;}
        static BaseShopController Add(int id,float x,float y){
            BaseShopController shop=new BaseShopController{id=id};
            shop.transform.position=new Vector2(x,y);
            StaticReferenceManager.AllShops.Add(shop);
            return shop;
        }
        static byte[] Packet(int id,float x,float y,byte action){
            byte[] p=new byte[EnvironmentPacketSize];
            BitConverter.GetBytes(id).CopyTo(p,8);
            BitConverter.GetBytes(x).CopyTo(p,16);
            BitConverter.GetBytes(y).CopyTo(p,20);
            p[25]=EnvironmentTrap;
            p[EnvironmentFlipDirectionOffset]=action;
            return p;
        }
        static int checks;
        static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
        public static void RunShopStealableTests(){
            var host=Instance=new EtgMultiplayerPlugin();
            StaticReferenceManager.AllShops=new List<BaseShopController>();
            var shop=Add(7,3,4);
            HostShopStealableSyncPostfix(shop);
            Check(host.publishes==0,"initial false is silent");
            shop.IsCapableOfBeingStolenFrom=true;
            HostShopStealableSyncPostfix(shop);
            var state=host.environmentStates[7];
            Check(host.publishes==1&&state.id==7&&state.kind==EnvironmentTrap&&state.position.x==3&&state.position.y==4
                &&state.switchDirection==0xB5&&state.revision==1&&host.lastStatus==EnvironmentTriggered&&host.lastAction==0xB5,
                "on published with exact payload");
            HostShopStealableSyncPostfix(shop);
            Check(host.publishes==1&&state.revision==1,"repeat suppressed");
            shop.IsCapableOfBeingStolenFrom=false;HostShopStealableSyncPostfix(shop);
            Check(host.publishes==2&&state.switchDirection==0xB4&&state.revision==2&&host.lastAction==0xB4,"off transition");
            shop.IsCapableOfBeingStolenFrom=true;HostShopStealableSyncPostfix(shop);
            host.hostFloorCounter++;HostShopStealableSyncPostfix(shop);
            Check(host.publishes==4&&host.hostShopStealableFloor==2&&state.revision==4,"first on in a new floor republishes");
            state.revision=uint.MaxValue;shop.IsCapableOfBeingStolenFrom=false;HostShopStealableSyncPostfix(shop);
            Check(host.publishes==5&&state.revision==1,"revision skips zero");
            HostShopStealableSyncPostfix(Add(0,5,5));
            Check(host.publishes==5,"nonpositive environment ID is ignored");

            var client=new EtgMultiplayerPlugin{IsClient=true,hosting=false};
            StaticReferenceManager.AllShops.Clear();
            var far=Add(10,50,50);var near=Add(11,0,0);
            bool ok=false;
            Check(!TryReplayShopStealableTrapPrefix(client,Packet(10,0,0,0xB5),ref ok)&&ok&&far.calls==1&&near.calls==0
                &&far.IsCapableOfBeingStolenFrom&&far.source=="HostShopStealSync","exact ID beats position");
            Check(FindShopByTrapIdOrPosition(10,new Vector2(float.NaN,0))==far,"nonfinite coordinate does not block exact ID");
            StaticReferenceManager.AllShops.Clear();
            var first=Add(20,2,0);var last=Add(21,-2,0);
            var invalid=Add(22,0,0);invalid.gameObject.scene.valid=false;
            Check(!TryReplayShopStealableTrapPrefix(client,Packet(99,0,0,0xB4),ref ok)&&ok
                &&first.calls==0&&last.calls==1&&invalid.calls==0&&!last.IsCapableOfBeingStolenFrom,"inclusive distance, last tie and invalid scene");
            byte[] missing=Packet(30,100,100,0xB5);
            Check(!TryReplayShopStealableTrapPrefix(client,missing,ref ok)&&!ok,"unavailable target defers");
            var spawned=Add(30,100,100);
            Check(!TryReplayShopStealableTrapPrefix(client,missing,ref ok)&&ok&&spawned.calls==1,"the same packet replays after target appears");
            ok=false;
            Check(TryReplayShopStealableTrapPrefix(client,Packet(30,100,100,0xBA),ref ok)&&!ok&&spawned.calls==1,"unrelated action falls through");
            Check(TryReplayShopStealableTrapPrefix(host,missing,ref ok)&&!ok&&spawned.calls==1,"wrong role falls through");
            Console.WriteLine("PASS Stage 4.3: {0} checks",checks);
        }
    }
}
"@
$type = Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+' -PassThru |
    Where-Object FullName -eq 'EtgMultiplayer.EtgMultiplayerPlugin'
$type::RunShopStealableTests()
