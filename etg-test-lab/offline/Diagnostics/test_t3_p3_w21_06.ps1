$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$playback = Get-Content -Raw (Join-Path $root 'src/Presentation/EtgMultiplayerAuthoredAudioPlayback.cs')
$capture = Get-Content -Raw (Join-Path $root 'src/Presentation/EtgMultiplayerAuthoredAudioCapture.cs')
$wire = Get-Content -Raw (Join-Path $root 'src/Presentation/EtgMultiplayerAuthoredAudioDelivery.cs')
if ($playback -match 'partial class EtgMultiplayerPlugin' -or $capture -notmatch 'KickableKickAudio\.IHost' -or $capture -notmatch 'readonly EtgMultiplayer.AuthoredAudioPlaybackRuntime authoredPlayback') { throw 'Playback ownership or host bindings changed.' }
$fixture = @'
namespace UnityEngine {
 public class Object { public static void Destroy(GameObject g,float delay){Destroy(g);} public static void Destroy(GameObject g){AkSoundEngine.Trace.Add("destroy");} }
 public class Transform { public Vector3 position; }
 public struct Vector3 { public Vector3(float x,float y,float z){} }
 public class GameObject : Object { public string name; public Transform transform=new Transform(); public void AddComponent<T>(){} public GameObject(string n){name=n;} }
 public static class Time { public static float unscaledTime; public static int frameCount; }
}
public class AIActor { public string EnemySwitchState; }
public static class EnemyDatabase { public static AIActor GetOrLoadByGuid(string g){return null;} }
public class GameManager { public static bool HasInstance; public static GameManager Instance; public Player PrimaryPlayer; public class Player {public GameObject gameObject;} }
public class AkGameObj {}
public enum AKRESULT { AK_Success, Fail }
public static class AkSoundEngine {
 public static readonly List<string> Trace=new List<string>(); public static bool RejectPosition;
 public static AKRESULT RegisterGameObj(GameObject o){Trace.Add("reg");return AKRESULT.AK_Success;}
 public static AKRESULT UnregisterGameObj(GameObject o){Trace.Add("unreg");return AKRESULT.AK_Success;}
 public static uint PostEvent(string n,GameObject o){Trace.Add("post:"+n);return (uint)Trace.Count;}
 public static void StopPlayingID(uint id){Trace.Add("stop:"+id);}
 public static void StopAll(GameObject o){Trace.Add("stop");}
 public static AKRESULT SetSwitch(string g,string n,GameObject o){Trace.Add("switch:"+n);return AKRESULT.AK_Success;}
 public static AKRESULT SetObjectPosition(GameObject o,params float[] a){Trace.Add("pos");return RejectPosition?AKRESULT.Fail:AKRESULT.AK_Success;}
}
namespace EtgMultiplayer {
internal static class WireProtocol {internal const uint Magic=0x11223344; internal const int MaxInnerPayload=65535; }
internal static class KickableKickAudio {internal sealed class KickAudioState {}}
internal class AudioFixtureHost : AuthoredAudioPlaybackRuntime.IHost {
 readonly AuthoredAudioDeliveryInbox inbox = new AuthoredAudioDeliveryInbox();
 internal int disposition,debts; internal bool current=true;
 public bool EnsureScope(){return true;} public bool Client{get{return true;}} public bool Current{get{return current;}}
 public byte Revision{get{return 17;}} public AuthoredAudioDeliveryInbox Inbox{get{return inbox;}}
 public void Baseline(){debts++;} public int Disposition(AuthoredAudioDeliveryWire.Frame f){return disposition;}
 public uint ProjectileBinding(int slot){return 0;} public int LocalSlot(){return 0;} public void Mark(GameObject target,bool registered){}
 public void BeginNative(){} public void EndNative(){}
 public bool SetSwitch(string state,GameObject target){return AkSoundEngine.SetSwitch("WPN_Guns",state,target)==AKRESULT.AK_Success;}
 public GameObject Manager(){return null;} public string LiveSwitch(AuthoredAudioDeliveryWire.Frame f){return "enemy";}
 public void Log(string s){} public int UplinkTotal(){return 0;}
}
public static class AuthoredPlayback21Fixture {
 static void Check(bool pass,string name){if(!pass)throw new Exception(name+": "+string.Join(",",AkSoundEngine.Trace));}
 static void Open(AudioFixtureHost h,ulong stream){ulong seq;Check(h.Inbox.ReceiveSequence(AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame {Stream=stream,Kind=0},h.Revision),h.Revision,out seq),"open");}
 static byte[] Packet(ulong stream,ulong seq,ulong e,ulong owner,byte kind,string name,bool gun){
   return AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame {Stream=stream,Sequence=seq,CaptureSequence=seq,EmitterLease=e,OwnerLease=owner,OwnerId=7,Guid=gun?"s1:g7:t2":"guid",Site=(byte)(gun?5:1),OwnerSlot=(byte)(gun?1:0),Name=name,Kind=kind},17);}
 static bool Admit(AudioFixtureHost h,byte[] bytes){ulong seq;return h.Inbox.ReceiveSequence(bytes,h.Revision,out seq);}
 static void Put(AudioFixtureHost h,byte[] bytes){Check(Admit(h,bytes),"admit stream="+h.Inbox.Stream+" bytes="+(bytes==null?"null":BitConverter.ToUInt64(bytes,24)+"/"+bytes[8]));}
 static void Step(AuthoredAudioPlaybackRuntime r,AudioFixtureHost h,float seconds){UnityEngine.Time.frameCount++;UnityEngine.Time.unscaledTime+=seconds;r.TickAuthoredAudioPlayback(h);}
 public static void Run(){
   AudioFixtureHost a=new AudioFixtureHost(),b=new AudioFixtureHost();
   AuthoredAudioPlaybackRuntime x=new AuthoredAudioPlaybackRuntime(),y=new AuthoredAudioPlaybackRuntime();
   Check(!object.ReferenceEquals(x.Kick,y.Kick),"kick state isolation");Open(a,1);Open(b,2);
   byte[] playback=Packet(1,2,20,10,AuthoredAudioDeliveryWire.Event,"bell",true);
   Check(!Admit(a,playback),"unnegotiated out-of-order frame refused"); Put(a,Packet(1,1,20,10,AuthoredAudioDeliveryWire.Switch,"iron",true)); Put(a,playback);
   Put(a,Packet(1,3,20,10,AuthoredAudioDeliveryWire.End,"end",true));Put(b,Packet(2,1,20,10,1,"other",false));
   Step(x,a,0);Check(string.Join(",",AkSoundEngine.Trace)=="reg,switch:iron,pos,post:bell,stop,unreg,destroy","switch, post, stop and cleanup order");
   int old=AkSoundEngine.Trace.Count;Put(a,playback);Step(x,a,0);x.ClearAuthoredAudioPlayback(a);x.ClearAuthoredAudioPlayback(a);
   Check(AkSoundEngine.Trace.Count==old && b.Inbox.Count==1,"duplicate and clear do not repost or affect second host");
   Step(y,b,0);Check(AkSoundEngine.Trace.Contains("post:other"),"second host active");
   Put(b,Packet(2,2,20,99,1,"stale",false));Step(y,b,0);Check(b.debts==1&&b.Inbox.Count==1&&!AkSoundEngine.Trace.Contains("post:stale"),"stale owner rejected");
   y.ClearAuthoredAudioPlayback(b);Open(b,3);Check(!Admit(b,Packet(2,4,20,10,1,"late",false)),"old stream refused");
   Put(b,Packet(3,1,30,22,1,"later",false));AkSoundEngine.RejectPosition=true;
   for(int i=0;i<16;i++)Step(y,b,0);Check(b.Inbox.Count==1,"sixteen in-place retries");
   Step(y,b,0);Check(b.Inbox.Count==0&&!AkSoundEngine.Trace.Contains("post:later"),"transfer to hold");
   AkSoundEngine.RejectPosition=false;Step(y,b,0);Check(!AkSoundEngine.Trace.Contains("post:later"),"backoff");
   Step(y,b,0.13f);Check(AkSoundEngine.Trace.FindAll(delegate(string s){return s=="post:later";}).Count==1,"recovered once");
   x.ClearAuthoredAudioPlayback(a);Open(a,4);a.disposition=-1;
   for(ulong i=1;i<=65;i++)Put(a,Packet(4,i,100+i,9,1,"Play_ENM_hurt",false));
   for(int i=0;i<4;i++)Step(x,a,0);Check(a.Inbox.Count==1,"64-frame hold capacity");
   a.disposition=0;Step(x,a,5.1f);Check(a.Inbox.Count==0&&AkSoundEngine.Trace.FindAll(delegate(string s){return s=="post:Play_ENM_hurt";}).Count==1,"expired holds are never replayed");
 }
}
}
'@
$usings = "using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text; using UnityEngine;"
$source = $usings + [Environment]::NewLine + ($playback -replace '(?m)^using [^;]+;\r?$', '') + [Environment]::NewLine + ($wire -replace '(?m)^using [^;]+;\r?$', '') + [Environment]::NewLine + $fixture
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[EtgMultiplayer.AuthoredPlayback21Fixture]::Run()
'W21-06: PASS (C# 5, isolation, ordering, cleanup, stale/duplicate, bounds, retry and expiry)'
