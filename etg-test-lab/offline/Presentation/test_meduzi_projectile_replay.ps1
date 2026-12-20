#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceFiles @((Join-Path $root 'src/Presentation/EtgMultiplayerMeduziVisuals.cs'))
$sequence = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EtgMultiplayerPlugin.MeduziEventSequenceCore').Source
$owner = (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.meduziEventSequenceCore').Source
$product = foreach ($unit in 'Networking/EtgMultiplayerProjectileWire','Networking/EtgMultiplayerBossChildrenWire',
    'Networking/EtgMultiplayerMeduziPresentationWire','Presentation/EtgMultiplayerMeduziProjectileVisuals') {
    $source = [IO.File]::ReadAllText((Join-Path $root "src/$unit.cs"))
    $source.Substring($source.IndexOf('namespace EtgMultiplayer'))
}
$code = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;
$($product -join "`n")
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        $sequence
        $owner
    }
}
"@ + @'
namespace HarmonyLib {
    class Harmony { public void Patch(MethodInfo target, HarmonyMethod postfix) {} }
    class HarmonyMethod { public HarmonyMethod(Type type, string name) {} }
    static class AccessTools { public static MethodInfo Method(Type type,string name) { return null; } }
}
namespace UnityEngine {
    public struct Vector2 { public float x,y; public Vector2(float left,float top){x=left;y=top;} }
    static class Time { public static float realtimeSinceStartup=1; }
    static class BraveTime { public static float DeltaTime=.25f; }
    static class Mathf {
        public static float Abs(float value){return Math.Abs(value);}
        public static float Max(float left,float right){return Math.Max(left,right);}
    }
    public class Component {
        public GameObject gameObject;
        public string name="fixture";
        public int GetInstanceID(){return 1;}
        public T GetComponent<T>() where T:Component {return gameObject.Get<T>();}
        public T GetComponentInParent<T>() where T:Component {return GetComponent<T>();}
    }
    public class GameObject {
        readonly Dictionary<Type,Component> parts=new Dictionary<Type,Component>();
        public bool failInit;
        public T AddComponent<T>() where T:Component,new() {
            var part=new T{gameObject=this}; parts.Add(typeof(T),part); return part;
        }
        public T Get<T>() where T:Component {Component part;return parts.TryGetValue(typeof(T),out part)?(T)part:null;}
    }
    public class Projectile:Component { public Component Owner,sprite; }
    public class UVScrollTriggerableInitializer:Component {
        public int resets,NumberFrames=4; public float TimePerFrame=.25f;
        public void ResetAnimation(){resets++;}
    }
    class Renderer:Component {
        public Renderer material {get{return this;}}
        public float offset,forced;
        public float GetFloat(string key){return key=="_TimeOffset"?offset:forced;}
        public void SetFloat(string key,float value){if(key=="_TimeOffset")offset=value;else if(key=="_ForcedFrame")forced=value;else throw new Exception(key);}
    }
    class MeshRenderer:Renderer {}
    public class BulletArcLightningController:Component {
        public Vector2 m_center;
        public float m_currentRadius,m_velocity,m_startAngle,m_endAngle;
        public bool enabled=true,failRetire,failDraw;
        public int initialized,draws,retired;
        public void Initialize(Vector2 center,float speed,string source,float start,float end,float radius){
            initialized++;
            if(gameObject.failInit)throw new InvalidOperationException("initialize");
        }
        public void UpdateRendering(){if(enabled || failDraw)throw new Exception("draw");draws++;}
        public void OnDespawned(){retired++;if(failRetire)throw new InvalidOperationException("retire");}
    }
    class LineRenderer:Component {public int positionCount=2;}
}
namespace EtgMultiplayer {
    static class WireProtocol {public const uint Magic=0x4d475445; public const int MaxInnerPayload=1164;}
    public partial class EtgMultiplayerPlugin {
        const byte ProtocolRevision=255;
        static EtgMultiplayerPlugin Instance;
        bool hosting,IsClient;
        class NetworkProjectile { public Projectile projectile; }
        class Store {
            public readonly Dictionary<uint,NetworkProjectile> remoteProjectiles=new Dictionary<uint,NetworkProjectile>();
            public readonly Dictionary<Projectile,uint> hostProjectileIds=new Dictionary<Projectile,uint>();
        }
        readonly Store projectilesState=new Store();
        int sends,errors;
        byte[] sent;
        Action onBroadcast;
        void BroadcastWorldPacket(byte[] packet){sent=packet;sends++;if(onBroadcast!=null)onBroadcast();}
        void LogBoth(string text){if(text.Contains("failed"))errors++;}
        static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
        static byte[] Packet(uint id,uint sequence,byte kind,float radius=3f){
            var host=new EtgMultiplayerPlugin{hosting=true};
            host.SendMeduziProjectileVisual(id,kind,0,2f,4f,8f,radius,350f,10f,.5f);
            ProjectileWire.WriteUInt32(host.sent,8,sequence);
            return host.sent;
        }
        Projectile Attach(uint id){
            var projectile=new GameObject().AddComponent<Projectile>();
            projectilesState.remoteProjectiles[id]=new NetworkProjectile{projectile=projectile};return projectile;
        }
        static void HostCapture(){
            var host=Instance=new EtgMultiplayerPlugin{hosting=true};
            var projectile=new GameObject().AddComponent<Projectile>();
            host.projectilesState.hostProjectileIds.Add(projectile,7);
            var arc=projectile.gameObject.AddComponent<BulletArcLightningController>();
            arc.m_currentRadius=4;arc.m_velocity=8;
            host.onBroadcast=delegate{host.onBroadcast=null;MeduziArcInitializePostfix(arc);};
            MeduziArcInitializePostfix(arc);
            Check(host.sends==1 && host.sent.Length==56 && host.sent[4]==0xcc && host.sent[16]==2
                && BitConverter.ToSingle(host.sent,44)==.5f,"pre-broadcast dedup and wire age");
            arc.m_currentRadius=4.124f;MeduziArcInitializePostfix(arc);
            Check(host.sends==1,"below radius threshold");
            arc.m_currentRadius=4.125f;MeduziArcInitializePostfix(arc);
            Check(host.sends==2,"at radius threshold");
            var scroll=projectile.gameObject.AddComponent<UVScrollTriggerableInitializer>();
            host.SendMeduziUv(scroll,true);
            Check(host.sent[16]==1 && host.sent[17]==1,"UV reset sent");
            MeduziArcInitializePostfix(arc);Check(host.sends==4,"UV replaces last arc");
            host.ForgetMeduziProjectileVisual(7);MeduziArcInitializePostfix(arc);
            host.ClearMeduziProjectileVisuals();MeduziArcInitializePostfix(arc);
            Check(host.sends==6 && BitConverter.ToUInt32(host.sent,8)==6,"forget and clear keep sequence");
            host.onBroadcast=delegate{throw new InvalidOperationException("send");};
            arc.m_currentRadius=6;
            try{MeduziArcInitializePostfix(arc);throw new Exception("missing send error");}catch(InvalidOperationException){}
            host.onBroadcast=null;MeduziArcInitializePostfix(arc);
            Check(host.sends==7 && BitConverter.ToUInt32(host.sent,8)==7,"failed publish keeps capture and sequence");
        }
        static void Replay(){
            var client=new EtgMultiplayerPlugin{IsClient=true};
            var first=client.Attach(7);var second=client.Attach(8);
            client.HandleMeduziProjectileVisual(Packet(7,uint.MaxValue,2));
            var arc=first.GetComponent<BulletArcLightningController>();
            Check(arc.initialized==1 && !arc.enabled && arc.draws==1 && arc.m_currentRadius==3 && arc.m_endAngle==370
                && arc.m_center.x==2 && arc.m_center.y==4 && arc.m_startAngle==350,"first draw and wrapped interval");
            client.HandleMeduziProjectileVisual(Packet(7,1,2,5));
            client.HandleMeduziProjectileVisual(Packet(7,1,2,6));
            client.HandleMeduziProjectileVisual(Packet(7,uint.MaxValue,2,7));
            var bad=Packet(7,2,2);bad[7]=0;client.HandleMeduziProjectileVisual(bad);
            Check(arc.draws==2 && arc.initialized==1 && arc.m_currentRadius==5,"newer only, no recreate");
            client.TickMeduziProjectileVisuals();Check(arc.m_currentRadius==7 && !arc.enabled,"visual expansion only");
            client.HandleMeduziProjectileVisual(Packet(7,2,2,9));
            Check(arc.draws==4 && arc.m_currentRadius==9,"invalid revision did not consume sequence");
            client.HandleMeduziProjectileVisual(Packet(8,1,2));
            var other=second.GetComponent<BulletArcLightningController>();
            client.projectilesState.remoteProjectiles.Remove(7);client.TickMeduziProjectileVisuals();
            client.ForgetMeduziProjectileVisual(7);client.ForgetMeduziProjectileVisual(7);
            Check(arc.retired==1 && other.retired==0 && other.draws==2,"orphan retires only once");
            other.failRetire=true;
            client.ClearMeduziProjectileVisuals();client.ClearMeduziProjectileVisuals();
            Check(other.retired==1 && client.errors==1,"retire errors do not retain identity");
            var failed=client.Attach(7);failed.gameObject.failInit=true;
            client.HandleMeduziProjectileVisual(Packet(7,1,2));
            var broken=failed.GetComponent<BulletArcLightningController>();
            Check(broken.retired==1 && !broken.enabled && client.errors==2,"failed initialize retires");
            client.TickMeduziProjectileVisuals();Check(broken.draws==0,"failed arc no longer ticks");
        }
        static void TickAndCleanup(){
            var client=new EtgMultiplayerPlugin();
            var first=client.Attach(1);var next=client.Attach(2);
            var arc=first.gameObject.AddComponent<BulletArcLightningController>();arc.failDraw=true;
            client.HandleMeduziProjectileVisual(Packet(1,1,2));
            Check(arc.draws==0 && client.errors==1 && arc.initialized==0,"existing line draw failure");
            arc.failDraw=false;
            for(int step=0;step<8192;step++)client.TickMeduziProjectileVisuals();
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int step=0;step<8192;step++)client.TickMeduziProjectileVisuals();
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            Check(arc.draws==16384 && arc.m_currentRadius==32771 && allocated==0,"warm Tick allocation or draw drift: "+allocated);
            client.HandleMeduziProjectileVisual(Packet(2,1,2));
            arc.failRetire=true;
            client.ClearMeduziProjectileVisuals();client.ClearMeduziProjectileVisuals();
            Check(arc.retired==1 && next.GetComponent<BulletArcLightningController>().retired==1 && client.errors==2,"independent retirements");
            Console.WriteLine("PASS Meduzi warm ticks=8192 allocatedBytes="+allocated);
        }
        static void Capacity(){
            var client=new EtgMultiplayerPlugin();
            for(uint id=1;id<=512;id++)client.HandleMeduziProjectileVisual(Packet(id,1,2));
            client.HandleMeduziProjectileVisual(Packet(513,2,2));
            client.HandleMeduziProjectileVisual(Packet(1,2,2,9));
            var first=client.Attach(1);client.ApplyMeduziProjectileVisual(1,first);
            Check(first.GetComponent<BulletArcLightningController>().m_currentRadius==9,"replacement at capacity");
            var held=client.Attach(513);client.ApplyMeduziProjectileVisual(513,held);
            client.HandleMeduziProjectileVisual(Packet(513,2,2));
            Check(held.GetComponent<BulletArcLightningController>()==null,"full rejection still advances sequence");
            client.HandleMeduziProjectileVisual(Packet(513,3,2));
            Check(held.GetComponent<BulletArcLightningController>()!=null,"newer accepted after drain");
            client.ForgetMeduziProjectileVisual(2);var removed=client.Attach(2);client.ApplyMeduziProjectileVisual(2,removed);
            Check(removed.GetComponent<BulletArcLightningController>()==null,"forgot pending");
            client.HandleMeduziProjectileVisual(Packet(2,1,2));
            Check(removed.GetComponent<BulletArcLightningController>()!=null,"forgot sequence");
            client.ClearMeduziProjectileVisuals();var next=client.Attach(3);client.ApplyMeduziProjectileVisual(3,next);
            Check(next.GetComponent<BulletArcLightningController>()==null,"no pending across floors");
        }
        static void DelayedReplay(){
            var client=new EtgMultiplayerPlugin();
            var uv=Packet(10,1,1);client.HandleMeduziProjectileVisual(uv);
            var projectile=client.Attach(10);client.ApplyMeduziProjectileVisual(10,projectile);
            var scroll=new GameObject().AddComponent<UVScrollTriggerableInitializer>();projectile.sprite=scroll;
            client.ApplyMeduziProjectileVisual(10,projectile);
            ProjectileWire.WriteSingle(uv,20,123f);
            var renderer=scroll.gameObject.AddComponent<MeshRenderer>();
            client.ApplyMeduziProjectileVisual(10,projectile);
            Check(renderer.offset==2 && renderer.forced==-1,"UV pending must own its accepted offset");
            var reset=Packet(10,2,1);reset[17]=1;client.HandleMeduziProjectileVisual(reset);
            client.ApplyMeduziProjectileVisual(10,projectile);
            Check(scroll.resets==1,"UV reset consumed once");
            var packet=Packet(11,1,2);client.HandleMeduziProjectileVisual(packet);
            ProjectileWire.WriteSingle(packet,32,111f);
            var target=client.Attach(11);client.ApplyMeduziProjectileVisual(11,target);
            Check(target.GetComponent<BulletArcLightningController>().m_currentRadius==3,"arc pending must own its accepted radius");
        }
        public static void Run(){
            HostCapture();Replay();Capacity();TickAndCleanup();Console.WriteLine("PASS capture, replay, retirement, capacity and ordering");
            DelayedReplay();Console.WriteLine("PASS delayed Meduzi UV and arc value ownership");
        }
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
