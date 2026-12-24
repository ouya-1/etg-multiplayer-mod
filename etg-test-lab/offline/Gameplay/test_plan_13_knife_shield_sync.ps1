#requires -Version 7.0
# Exercise the production hooks, slot reconciliation, sender and wire against
# lightweight engine doubles. No game, transport, build or disk assembly needed.
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
$c = Get-Content -Raw (Resolve-EtgmSrc ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'EtgMultiplayerCompanions.cs')
$k = Get-Content -Raw (Resolve-EtgmSrc ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'EtgMultiplayerKnifeDamage.cs')
function Part($code, $start, $end) {
    $i = $code.IndexOf($start)
    $j = $code.IndexOf($end, $i)
    if ($i -lt 0 -or $j -le $i) { throw "Missing $start or $end" }
    $code.Substring($i, $j - $i)
}
$wire = foreach ($name in 'CompanionsWire','PacketSlice','ProjectileWire','MeterWire') {
    $raw = Get-Content -Raw (Resolve-EtgmSrc ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) "EtgMultiplayer$name.cs")
    $raw.Substring($raw.IndexOf('namespace EtgMultiplayer'))
}
foreach ($hook in 'Initialize','DestroyKnife','OnDestroy','HandleCollision') {
    if (!$k.Contains('typeof(KnifeShieldEffect), "' + $hook + '"')) { throw "Missing $hook" }
}
foreach ($check in 'BuildKnifeProxy(proxy,','blade.UpdateZDepth();','sprite.HeightOffGround = 1.5f;',
    'material.SetFloat("_EmissivePower", 130f);','proxy.knifeMaterial != null','ClearCompanionProxies("session closed")') {
    if (!$c.Contains($check)) { throw "Missing $check" }
}
$code = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
namespace UnityEngine { public class Object {} }
$($wire -join [Environment]::NewLine)
namespace EtgMultiplayer {
public class EtgMultiplayerPlugin {
    class PlayerController {}
    class GameManager {
        public static bool HasInstance = true;
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    class KnifeShieldEffect : UnityEngine.Object {}
    class SpeculativeRigidbody { public tk2dBaseSprite sprite = new tk2dBaseSprite(); }
    class tk2dSpriteCollectionData {}
    class tk2dSpriteAnimator { public tk2dSpriteAnimationClip DefaultClip; }
    class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
    class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; }
    class GameObject {
        public bool activeInHierarchy = true;
        public tk2dBaseSprite source;
        public T GetComponent<T>() where T : class {return source as T;}
    }
    struct Vector2 { public float x,y,z; }
    class Transform {public Vector2 position,eulerAngles;}
    class Renderer { public bool enabled=true; }
    class tk2dBaseSprite {
        public tk2dSpriteCollectionData Collection;
        public int spriteId;
        public bool FlipX=true,FlipY=true;
        public Transform transform=new Transform();
        public Renderer renderer=new Renderer();
        public GameObject gameObject=new GameObject();
    }
    class HoveringGunController {} class KageBunshinController {} class Time { public static float unscaledTime; }
    class Map {public int ToWirePickupId(int id,bool gun=false){return id+100;}}
    Map pickupWireMap = new Map();
    static EtgMultiplayerPlugin Instance;
    const byte CompanionKindActor=CompanionsWire.KindActor, CompanionKindOrbital=2, CompanionKindHover=4, ProtocolRevision=255;
    const byte MsgCompanionState=0x9e, MsgCompanionEnds=0x9f;
    const float CompanionDefinitionResendSeconds=2f, CompanionStateInterval=0.12f;
    const uint Magic=123;
    bool sessionStarted=true, IsClient;
    byte mySlot=1;
    int myFloor=2, hostFloorCounter=2, manualPeer, companionEntriesSent, companionStatesSent,
        companionEndsSent, companionEntryOverflow, companionSkippedUnidentified;
    uint LocalOriginBinding(){return 77;}
    List<LocalCompanion> companionPublishable=new List<LocalCompanion>();
    List<byte[]> packets=new List<byte[]>();
    void SendWorldPacket(byte[] p,int peer){packets.Add((byte[])p.Clone());}
    void BroadcastWorldPacket(byte[] p){packets.Add((byte[])p.Clone());}
    string companionLastEvent;
    int CompanionOwnerSlot(){return IsClient?1:0;}
    string CompanionKindName(byte id){return "";}
    string CompanionIdentity(LocalCompanion e){return "";}
    void LogCompanionEntry(LocalCompanion e,bool spawn){}
    bool IsCompanionOrbital(byte kind){return kind==2 || kind==3;}
    void ReadLocalCompanionState(LocalCompanion e,byte kind){if(e.knifeSlot>=0)throw new Exception("wrong capture path");}
    List<int> companionHovers=new List<int>();
    float companionHoverScanAt;
    $(Part $k 'private sealed class OwnedKnifeShield' 'public static IEnumerable<CodeInstruction>')
    $(Part $c 'private sealed class LocalCompanion' 'private sealed class CompanionProxy')
    $(Part $c 'private void ClearCompanionHoverRegistrations' 'private void RefreshCompanionHoverRegistrations')
    $(Part $c 'private void ReleaseLocalCompanions' 'private void RecoverLocalClones820')
    $(Part $c 'private void SendCompanionChannel' 'private void RelayCompanionPacket')
    UnityEngine.Object[] orbitals=new UnityEngine.Object[6];
    void Collect() {
        int previous=companionLocalLive.Count;
        PlayerController player=GameManager.Instance.PrimaryPlayer;
        long stamp=++companionTick;
        companionRemovedKeys.Clear();
        for(int i=0;i<orbitals.Length;i++){
            if(orbitals[i]==null)orbitals[i]=new UnityEngine.Object();
            MarkLocalCompanion(orbitals[i],2,"i",10+i,stamp);
        }
        $(Part $c 'RefreshKnifeShields(player, stamp);' 'for (int n = companionsState.clones820.Count - 1; n >= 0; --n)')
        $(Part $c 'for (int i = companionLocalLive.Count - 1; i >= 0; i--)' 'private void ReadLocalCompanionState')
    static void Check(bool yes,string what){if(!yes)throw new Exception(what);}
    int Send(int expected, int ended){
        packets.Clear();
        Time.unscaledTime+=0.25f;
        SendCompanionChannel(0.25f,true);
        int n=0,removed=0;
        foreach(byte[] p in packets){
            Check(p[5]==CompanionOwnerSlot(),"owner");
            if(p[4]==MsgCompanionEnds){
                Check(CompanionsWire.IsEndsShape(p,ProtocolRevision),"ends");
                removed+=p[6];continue;
            }
            Check(CompanionsWire.IsStateShape(p,ProtocolRevision),"state");
            int at=CompanionsWire.StateHeader;
            for(int r=0;r<p[6];++r){
                int key,clip,frame,angle,off,len,next;
                byte flags,kind;
                Check(CompanionsWire.TryReadRecord(p,at,out key,out flags,out kind,out clip,out frame,
                    out angle,out off,out len,out next),"decode");
                if(n>=6){
                    int id;string variant;
                    Check(CompanionsWire.OrbitalDefinition(p,off,len,out id,out variant)
                        && id==165 && variant=="k3 " && kind==2,"mapped atlas/flip/light");
                    Check((clip|(frame<<8))>=300 && angle==64 && (flags&10)==10,"sprite/rotation");
                    Check(BitConverter.ToSingle(p,at+10)==companionLocalLive[n].position.x,"world position");
                }
                at=next;n++;
            }
        }
        Check(n==expected && removed==ended,"counts "+n+"/"+removed);
        return n;
    }
    void Scenario(int count,bool client){
        Instance=this;IsClient=client;
        PlayerController player=GameManager.Instance.PrimaryPlayer;
        tk2dSpriteCollectionData atlas=new tk2dSpriteCollectionData();
        GameObject prefab=new GameObject{source=new tk2dBaseSprite{Collection=atlas}};
        KnifeShieldEffect itemReference=null;
        for(int i=0;i<count/8;++i){
            itemReference=new KnifeShieldEffect();
            SpeculativeRigidbody[] blades=new SpeculativeRigidbody[8];
            for(int j=0;j<8;++j){
                blades[j]=new SpeculativeRigidbody();
                tk2dBaseSprite s=blades[j].sprite;
                s.Collection=atlas;s.spriteId=300+j;s.transform.position.x=j+1;s.transform.eulerAngles.z=90;
            }
            KnifeShieldInitialized(itemReference,new PlayerController(),prefab,blades,true);
            KnifeShieldInitialized(itemReference,player,prefab,blades,true);
        }
        Check(knifeShields.Count==count/8,"registrations");
        Collect();Send(6+count,0);
        uint[] keys=companionLocalLive.ConvertAll<uint>(delegate(LocalCompanion e){return e.key;}).ToArray();
        itemReference=null; // the item lets go while the native array continues moving
        knifeShields[0].blades[0].sprite.transform.position.x=99;
        Collect();Send(6+count,0);
        Check(companionLocalLive[6].position.x==99,"thrown");
        knifeShields[0].blades[3]=null;
        KnifeBladeDestroyed();Collect();
        Check(companionRemovedKeys.Count==1 && companionRemovedKeys[0]==keys[9],"only slot 3 retired");
        for(int i=0;i<companionLocalLive.Count;i++)
            Check(companionLocalLive[i].key==keys[i<9?i:i+1],"stable key");
        Send(5+count,1);
        while(knifeShields.Count>0)KnifeShieldDestroyed(knifeShields[0].effect);
        Collect();Send(6,count-1);
        KnifeShieldInitialized(new KnifeShieldEffect(),player,prefab,new SpeculativeRigidbody[]{
            new SpeculativeRigidbody{sprite=prefab.source}},true);
        ClearCompanionHoverRegistrations();ReleaseLocalCompanions("reset");
        Check(knifeShields.Count==0 && companionLocalLive.Count==0,"reset");
    }
    public static string Run(){
        foreach(int n in new int[]{8,16})foreach(bool client in new bool[]{false,true})
            new EtgMultiplayerPlugin().Scenario(n,client);
        return "PASS Knife Shield: host/client 8+6 and 16+6, wire pose, thrown, stable slots, ends, destroy/reset";
    }
}
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
