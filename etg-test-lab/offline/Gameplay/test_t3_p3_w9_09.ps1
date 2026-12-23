#requires -Version 7.0
# Offline only: real receive, cleanup, emitter callbacks and ingress adapters, simulated Unity/Wwise.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$paths=@('src/Presentation/EtgMultiplayerProjectileDestroyAudio.cs','src/Gameplay/Combat/EtgMultiplayerProjectiles.cs','src/Gameplay/Combat/EtgMultiplayerProjectileDestroyAudioCapture.cs','src/Networking/EtgMultiplayerProjectileDestroyAudioWire.cs') | ForEach-Object {Join-Path $root $_}
$trees=(New-TestInputIndex -SourceFiles $paths).Compilation.SyntaxTrees
$domain=$trees[0].GetRoot().Members[0]
$types=@($domain.Members | ForEach-Object {$_.Identifier.ValueText})
if (($types -join ',') -cne 'ProjectileDestroyAudio,ProjectileDestroyAudioEmitter' -or $domain.Members[0].Modifiers.ToString() -cne 'internal static') {throw 'Domain ownership drift'}
function Member($node,$name){
    $found=@($node.Members | Where-Object {$_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name})
    if ($found.Count -ne 1) {throw "Missing/ambiguous member: $name"}
    $found[0].ToString()
}
$hostType=$trees[1].GetRoot().Members[0].Members[0]
$members=(@('ProjectileDestroyAudioState','destroyAudio','HandleProjectileDestroyAudio','ClearProjectileDestroyAudio') | ForEach-Object {Member $hostType $_}) -join [char]10
$sender=Member $trees[2].GetRoot().Members[0].Members[0] 'projectileDestroyAudioSenderLimiter'
$wire=Member $trees[3].GetRoot().Members[0] 'ProjectileDestroyAudioWire'
$fixture=@"
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
$domain
namespace UnityEngine {
    public class Transform { public Vector3 position; }
    public struct Vector3 { public float x,y,z; public Vector3(float a,float b,float c) { x=a;y=b;z=c; } }
    public class MonoBehaviour { public GameObject gameObject; }
    public static class Object {
        public static List<GameObject> destroyed=new List<GameObject>();
        public static void Destroy(GameObject g) { destroyed.Add(g); }
    }
    public class GameObject {
        public string name;
        public Transform transform=new Transform();
        public List<MonoBehaviour> parts=new List<MonoBehaviour>();
        public static GameObject last;
        public GameObject(string n){name=n;last=this;}
        public T AddComponent<T>() where T:MonoBehaviour,new() {T v=new T(); v.gameObject=this;parts.Add(v);return v;}
    }
}
namespace EtgMultiplayer {
    internal sealed class OwnedAudioEmitter:MonoBehaviour {}
    enum AKRESULT { AK_Fail, AK_Success }
    enum AkCallbackType { AK_EndOfEvent=1 }
    class AkCallbackInfo {}
    static class WireProtocol {internal const uint Magic=0x12345678;}
    static class ProjectileWire {
        internal static void WriteUInt32(byte[] b,int i,uint n){BitConverter.GetBytes(n).CopyTo(b,i);}
        internal static void WriteSingle(byte[] b,int i,float v){BitConverter.GetBytes(v).CopyTo(b,i);}
    }
    $wire
    // Record limiter decisions deterministically; the unchanged limiter implementation is not under test.
    class ProjectileDestroyAudioBurstLimiter {
        internal int calls,clears,max; internal bool permit; internal float x,y;
        internal ProjectileDestroyAudioBurstLimiter(int n){max=n;}
        internal static double MonotonicSeconds(){return 7;}
        internal bool Allow(double now,float a,float b){if(now!=7)throw new Exception("clock");calls++;x=a;y=b;return permit;}
        internal void Clear(){clears++;}
    }
    static class AkSoundEngine {
        internal static int fail,regs,positions,posts;
        internal static bool init=true;
        internal static GameObject positioned;
        internal static Action<object,AkCallbackType,AkCallbackInfo> end;
        internal static object cookie;
        internal static List<GameObject> stops=new List<GameObject>();
        internal static AKRESULT RegisterGameObj(GameObject g){regs++;return fail==1?AKRESULT.AK_Fail:AKRESULT.AK_Success;}
        internal static AKRESULT SetObjectPosition(GameObject g,float x,float y,float z,float a,float b,float c,float d,float e,float f){
            Vector3 p=g.transform.position;
            if(x!=p.x||y!=p.y||z!=p.y||a!=0||b!=0||c!=1||d!=0||e!=1||f!=0)throw new Exception("Wwise position");
            positions++;positioned=g;return fail==2?AKRESULT.AK_Fail:AKRESULT.AK_Success;
        }
        internal static uint PostEvent(string name,GameObject g,uint mask,Action<object,AkCallbackType,AkCallbackInfo> cb,object voice){
            if(name!="Play_BOSS_lichC_zap_01"||mask!=1||g!=positioned||g.parts.Count!=2||!(g.parts[0] is OwnedAudioEmitter)||g.parts[1]!=voice)throw new Exception("post arguments");
            posts++;end=cb;cookie=voice;return fail==3?0u:1u;
        }
        internal static bool IsInitialized(){return init;}
        internal static void StopAll(GameObject g){stops.Add(g);}
    }
    public partial class EtgMultiplayerPlugin {
        $members
        $sender
        static int checks;
        static void C(bool value,string label){checks++;if(!value)throw new Exception(label);}
        static void Invoke(object v,string name){v.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(v,null);}
        void Receive(uint id){HandleProjectileDestroyAudio(ProjectileDestroyAudioWire.Build(id,11,22,33,255));}
        public static int Probe(){
            var p=new EtgMultiplayerPlugin();var other=new EtgMultiplayerPlugin();var s=p.destroyAudio;
            var list=s.projectileDestroyAudioEmitters;var r=s.projectileDestroyAudioReceiverLimiter;
            C(s.GetType().FullName=="EtgMultiplayer.EtgMultiplayerPlugin+ProjectileDestroyAudioState" && r.max==12 && p.projectileDestroyAudioSenderLimiter.max==10,"owner/limiter identity");
            C(ProjectileDestroyAudioWire.Message==0x67 && ProjectileDestroyAudioWire.Size==24,"wire identity");
            for(uint i=1;i<=4;i++) p.Receive(i);
            C(list.Count==4&&r.calls==0&&s.projectileDestroyAudioReplayed==4,"first four bypass limiter");
            C(list[3].name=="EtgmProjectileDestroyAudio_4"&&list[3].transform.position.z==33,"decoded position and name");
            var dup=new byte[12];BitConverter.GetBytes(4u).CopyTo(dup,8);p.HandleProjectileDestroyAudio(dup);
            C(r.calls==0&&s.projectileDestroyAudioDuplicates==1&&s.projectileDestroyAudioReceiveThrottled==0,"dedup before position and limiter");
            p.Receive(5);r.permit=true;p.Receive(5);
            C(r.calls==1&&r.x==11&&r.y==22&&s.projectileDestroyAudioReceiveThrottled==1&&s.projectileDestroyAudioDuplicates==2,"rejected ids remain seen");
            for(uint i=6;i<=17;i++)p.Receive(i);
            C(list.Count==16&&r.calls==13&&s.projectileDestroyAudioReplayed==16,"sixteen active");
            p.Receive(18);C(r.calls==13&&s.projectileDestroyAudioReceiveThrottled==2&&AkSoundEngine.regs==16,"hard cap bypasses limiter/Wwise");
            other.Receive(1);C(other.destroyAudio.projectileDestroyAudioReplayed==1,"per-plugin state");
            var voice=(ProjectileDestroyAudioEmitter)AkSoundEngine.cookie;
            Invoke(voice,"Update");C(UnityEngine.Object.destroyed.Count==0,"pending voice");
            AkSoundEngine.end(voice,AkCallbackType.AK_EndOfEvent,null);C(UnityEngine.Object.destroyed.Count==0,"callback does not destroy immediately");
            Invoke(voice,"Update");C(UnityEngine.Object.destroyed.Count==1&&UnityEngine.Object.destroyed[0]==voice.gameObject,"Update destroys ended voice");
            Invoke(voice,"OnDestroy");C(other.destroyAudio.projectileDestroyAudioEmitters.Count==0&&list.Count==16,"remove from owning list");
            var copy=list.ToArray();list.Insert(5,null);UnityEngine.Object.destroyed.Clear();p.ClearProjectileDestroyAudio();
            C(list.Count==0&&s.projectileDestroyAudioSeen.Count==0&&r.clears==1&&p.projectileDestroyAudioSenderLimiter.clears==1,"both limiters, ids, emitters cleared");
            C(s.projectileDestroyAudioReplayed==16&&s.projectileDestroyAudioDuplicates==2&&s.projectileDestroyAudioReceiveThrottled==2,"clear retains stats");
            C(AkSoundEngine.stops.Count==16&&UnityEngine.Object.destroyed.Count==16,"null skipped");
            for(int i=0;i<16;i++)C(AkSoundEngine.stops[i]==copy[15-i]&&UnityEngine.Object.destroyed[i]==copy[15-i],"reverse clear");
            for(int fail=1;fail<=3;fail++){
                int pos=AkSoundEngine.positions,post=AkSoundEngine.posts;
                AkSoundEngine.fail=fail;UnityEngine.Object.destroyed.Clear();p.Receive((uint)fail);var g=GameObject.last;
                C(UnityEngine.Object.destroyed.Count==1&&UnityEngine.Object.destroyed[0]==g&&s.projectileDestroyAudioReplayFailed==fail&&s.projectileDestroyAudioReplayed==16,"failed receive destroyed, not replayed");
                C(AkSoundEngine.positions==pos+(fail==1?0:1)&&AkSoundEngine.posts==post+(fail==3?1:0),"failure short circuit");
                C(list.Count==(fail==1?0:1)&&g.parts.Count==(fail==1?0:2),"register vs retained failure");
                if(fail!=1)Invoke(g.parts[1],"OnDestroy");
                C(list.Count==0,"failed emitter retired");
            }
            AkSoundEngine.fail=0;AkSoundEngine.init=false;p.Receive(40);int stops=AkSoundEngine.stops.Count;var last=list[0];UnityEngine.Object.destroyed.Clear();
            p.ClearProjectileDestroyAudio();
            C(list.Count==0&&AkSoundEngine.stops.Count==stops&&UnityEngine.Object.destroyed.Count==1&&UnityEngine.Object.destroyed[0]==last,"uninitialized Wwise still destroys");
            return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5'
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::Probe()
"PASS T3-P3-W9-09 C#5 runtimeChecks=$n parsed=4 wire=0x67/24B; simulated lifecycle only, not audible playback."
