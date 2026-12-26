#requires -Version 7.0
# Capacity only: 16 synthetic kind-2 records carry item 65. This does not
# exercise native Knife Shield discovery, rendering, throw or retirement.
$ErrorActionPreference = 'Stop'
function Resolve-GameplaySourceLeaf([string]$directory,[string]$leaf) {
    if ($leaf -notmatch '^EtgMultiplayer[A-Za-z0-9_]+\.cs$') { throw "Unexpected source leaf: $leaf" }
    $hit = @(Get-ChildItem -LiteralPath $directory -File -Recurse -Filter $leaf |
        Where-Object { $_.Name -ceq $leaf -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
    if ($hit.Count -ne 1) { throw "Expected one current source $leaf; found $($hit.Count)" }
    $hit[0].FullName
}

$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$product = Get-Content -Raw -LiteralPath (Join-Path $src 'Gameplay/Combat/EtgMultiplayerCompanions.cs')
function Section([string]$from, [string]$to) {
    $a = $product.IndexOf($from, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $from" }
    $b = $product.IndexOf($to, $a, [StringComparison]::Ordinal)
    if ($b -le $a) { throw "Missing $to" }
    $product.Substring($a, $b - $a)
}
$local = Section 'private sealed class LocalCompanion' 'private readonly List<LocalCompanion> companionLocalLive'
$refresh = Section 'private void RefreshLocalCompanions(' 'private const int KnifeShieldPickup'
$mark = Section 'private LocalCompanion MarkLocalCompanion(' 'private void ReadLocalCompanionState('
$definition = Section 'private void SendCompanionChannel(' 'private const float CompanionStationaryIntervalSeconds'
$sender = Section 'private const float CompanionStationaryIntervalSeconds' 'private void RelayCompanionPacket('
$wire = foreach ($name in 'CompanionsWire','PacketSlice','ProjectileWire') {
    $raw = Get-Content -Raw -LiteralPath (Resolve-GameplaySourceLeaf $src "EtgMultiplayer$name.cs")
    $raw.Substring($raw.IndexOf('namespace EtgMultiplayer', [StringComparison]::Ordinal))
}
$protocol = Get-Content -Raw -LiteralPath (Join-Path $src 'Networking/EtgMultiplayerProtocol.cs')
$constants = foreach ($name in 'EnvelopeSize','DatagramBudget','Revision','Magic') {
    $m = [regex]::Match($protocol, "public const (int|uint|byte) $name = (0x[\da-fA-F]+|\d+);")
    if (!$m.Success) { throw "Missing protocol constant $name" }
    $m.Value
}

# Compile the actual page planner, sender, end sender and both validators in memory.
$code = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace UnityEngine { public class Object {} }
$($wire -join [Environment]::NewLine)
namespace EtgMultiplayer {
public class Capacity13 {
    $($constants -join [Environment]::NewLine)
    struct Vector2 { public float x, y; }
    class Time { public const float unscaledTime=10; }
    const float CompanionDefinitionResendSeconds=2;
    const byte CompanionKindHover=CompanionsWire.KindHover, MsgCompanionState=CompanionsWire.MsgState,
        MsgCompanionEnds=CompanionsWire.MsgEnds, ProtocolRevision=Revision;
    uint companionSequence;
    uint LocalOriginBinding() { return 77; }
    bool IsClient, companionEmptyFollowup;
    byte mySlot=2;
    int myFloor=3, hostFloorCounter=4, manualPeer, companionEntryOverflow,
        companionEntriesSent, companionStatesSent, companionEndsSent;
    float companionNextDefinitionAt;
    List<LocalCompanion> companionLocalLive=new List<LocalCompanion>(), companionPublishable=new List<LocalCompanion>();
    List<uint> companionRemovedKeys=new List<uint>();
    List<byte[]> pages=new List<byte[]>();
    void SendWorldPacket(byte[] packet,int peer) { pages.Add((byte[])packet.Clone()); }
    void BroadcastWorldPacket(byte[] packet) { pages.Add((byte[])packet.Clone()); }
    const byte CompanionKindActor=CompanionsWire.KindActor;
    const byte CompanionKindOrbital=CompanionsWire.KindOrbital, CompanionKindOrbitalUpgrade=CompanionsWire.KindOrbitalUpgrade;
    const string CompanionVariantItem="i";
    const float CompanionStateInterval=0.12f;
    long companionTick;
    float companionStateTimer;
    int companionSkippedKind, companionVariantUnpublishable, companionSourceLessOwned;
    class AIActor : UnityEngine.Object { public string EnemyGuid; }
    class PlayerController {
        public List<AIActor> companions=new List<AIActor>();
        public List<IPlayerOrbital> orbitals=new List<IPlayerOrbital>();
        public List<PlayerOrbitalFollower> trailOrbitals;
        public List<object> passiveItems;
        public bool IsGhost;
        public Sprite sprite=new Sprite();
    }
    class GameManager { public static GameManager Instance=new GameManager(); public PlayerController PrimaryPlayer; }
    class Sprite {
        public object Collection=new object(); public int spriteId; public bool FlipX;
        public Sprite transform, renderer, gameObject; public Vector2 position; public bool enabled, activeInHierarchy;
        public Sprite(){transform=renderer=gameObject=this;enabled=activeInHierarchy=true;}
    }
    class Clone : UnityEngine.Object { public PlayerController Owner; public Sprite sprite; }
    class CompanionsState { public List<Clone> clones820=new List<Clone>(); }
    CompanionsState companionsState=new CompanionsState();
    bool IsShadowPlayer(PlayerController player){return false;}
    interface IPlayerOrbital {}
    class PlayerOrbital : UnityEngine.Object, IPlayerOrbital { public PlayerOrbitalItem SourceItem; public object gameObject; }
    class PlayerOrbitalItem { public int PickupObjectId; public bool HasUpgradeSynergy; }
    class PlayerOrbitalFollower : UnityEngine.Object { public object gameObject; }
    System.Reflection.FieldInfo companionOrbitalInstanceField, companionOrbitalUpgradeField;
    byte CompanionOrbitalKind(PlayerOrbital orbital){return CompanionKindOrbital;}
    bool TryResolveSourceLessOrbitalOwner(PlayerController player,object go,bool follower,out int id,out string variant){throw new NotSupportedException();}
    object CompanionItemPrefab(PlayerOrbitalItem source,byte kind){throw new NotSupportedException();}
    object CompanionLegacyTemplatePrefab(int id,byte kind){throw new NotSupportedException();}
    bool CompanionDecideVariant(object prefab,object legacy,string item,out string variant){throw new NotSupportedException();}
    void RefreshCompanionHoverRegistrations(PlayerController player,long stamp){}
    void RefreshKnifeShields(PlayerController player,long stamp){}
    uint nextCompanionKey;
    int companionSkippedUnidentified;
    string companionLastEvent;
    List<LocalCompanion> companionLocalPool=new List<LocalCompanion>();
    int CompanionOwnerSlot(){return 0;}
    string CompanionKindName(byte kind){return kind.ToString();}
    string CompanionIdentity(LocalCompanion entry){return entry.guid;}
    void LogCompanionEntry(LocalCompanion entry,bool added){}
    void ReadLocalCompanionState(LocalCompanion entry,byte kind){}
    bool IsCompanionOrbital(byte kind){return kind==CompanionsWire.KindOrbital || kind==CompanionsWire.KindOrbitalUpgrade;}
    class PickupMap { public int ToWirePickupId(int id,bool gun=false){return id;} }
    PickupMap pickupWireMap=new PickupMap();
    $local
    $refresh
    $mark
    $definition
    $sender

    static void Check(bool ok, string message) { if(!ok) throw new Exception(message); }
    static bool Shape(byte[] b,bool ends) {
        byte[] envelope=new byte[EnvelopeSize+b.Length];
        Array.Copy(b,0,envelope,EnvelopeSize,b.Length);
        PacketSlice slice=new PacketSlice(envelope,EnvelopeSize,b.Length);
        bool full=ends ? CompanionsWire.IsEndsShape(b,Revision) : CompanionsWire.IsStateShape(b,Revision);
        bool range=ends ? CompanionsWire.IsEndsShapeSlice(slice,Revision) : CompanionsWire.IsStateShapeSlice(slice,Revision);
        Check(full==range,"validator disagreement");
        return full;
    }
    static void CheckRecord(byte[] b,int index,int ordinal,bool actor) {
        uint key; byte kind; int clip,frame,angle,id; string guid;
        Check(CompanionsForTest.StateEntry(b,index,out key,out kind,out clip,out frame,out angle,out guid,out id),
            "decode "+ordinal);
        Check(key==ordinal+1 && angle==(ordinal*16)%256,"order or angle "+ordinal);
        if(actor) Check(kind==CompanionsWire.KindActor && guid==new string('a',40),"actor identity");
        else Check(kind==CompanionsWire.KindOrbital && id==(ordinal<16?65:100+ordinal),"orbital identity");
    }
    static byte[] Single(int n,bool actors) {
        uint[] keys=new uint[n]; byte[] kinds=new byte[n], angles=new byte[n], zeros=new byte[n];
        bool[] defs=new bool[n]; int[] ids=new int[n]; string[] guids=new string[n];
        for(int i=0;i<n;i++) {
            keys[i]=(uint)i+1; kinds[i]=actors?CompanionsWire.KindActor:CompanionsWire.KindOrbital;
            angles[i]=(byte)((i*16)%256); defs[i]=true; ids[i]=i<16?65:100+i;
            if(actors) guids[i]=new string('a',40);
        }
        return CompanionsForTest.BuildStateForTest(2,Revision,n,keys,kinds,zeros,zeros,angles,defs,guids,ids);
    }
    void Sender(int n,bool actors) {
        IsClient=n%2==0;
        int accepted=Math.Min(n,CompanionsWire.MaxRecords);
        for(int i=0;i<n;i++) {
            byte[] d=actors?System.Text.Encoding.ASCII.GetBytes(new string('a',40)):BitConverter.GetBytes(i<16?65:100+i);
            companionLocalLive.Add(new LocalCompanion { key=(uint)i+1, kind=actors?CompanionsWire.KindActor:CompanionsWire.KindOrbital,
                angle=(byte)((i*16)%256), definition=d, definitionLength=d.Length });
            companionRemovedKeys.Add((uint)i+1);
        }
        SendCompanionState();
        SendCompanionEnds();
        Check(companionEntryOverflow==(n>accepted?1:0) && companionSnapshotCount==accepted,"sender cap");
        int states=0,ends=0; uint seq=0;
        foreach(byte[] p in pages) {
            bool ending=p[4]==MsgCompanionEnds;
            Check(Shape(p,ending) && p.Length+EnvelopeSize<=DatagramBudget && p[6]>0 && p[6]<=20,"compatibility page");
            Check(BitConverter.ToUInt32(p,8)==++seq && BitConverter.ToUInt32(p,0)==Magic,"sequence/header");
            for(int j=0;j<p[6];j++) {
                if(ending) Check(CompanionsForTest.EndsKey(p,j)==++ends,"end key");
                else CheckRecord(p,j,states++,actors);
            }
        }
        Check(states==accepted && ends==accepted && companionEntriesSent==accepted,"truncation or duplicate");
        Check(pages.Count==4 && pages[0][6]==(actors?19:20) && pages[2][6]==20,"page boundaries");
    }
    void ActorKeys() {
        string prefix=new string('t',40);
        var valid=new UnityEngine.Object();
        var first=MarkLocalCompanion(valid,CompanionKindActor,prefix,0,1);
        foreach(string invalid in new[]{prefix+"7",prefix+"8","\u0141","\u001f","\u007f","",null}) {
            var rejected=MarkLocalCompanion(new UnityEngine.Object(),CompanionKindActor,invalid,0,1);
            Check(rejected==null && companionLocalLive.Count==1,"invalid actor consumed a slot or aliased a valid prefix");
        }
        Check(companionSkippedUnidentified==7 && companionEntryOverflow==0,"unidentified accounting");
        Check(ReferenceEquals(first,MarkLocalCompanion(valid,CompanionKindActor,prefix,0,2)),"stable actor reuse");
        string[] keys={prefix," ","~",new string('x',39)};
        for(int index=1;index<keys.Length;index++)MarkLocalCompanion(new UnityEngine.Object(),CompanionKindActor,keys[index],0,2);
        SendCompanionState();
        Check(pages.Count==1 && Shape(pages[0],false) && pages[0][6]==keys.Length,"mixed actor page");
        for(int index=0;index<keys.Length;index++) {
            uint key;byte kind;int clip,frame,angle,id;string guid;
            Check(CompanionsForTest.StateEntry(pages[0],index,out key,out kind,out clip,out frame,out angle,out guid,out id)
                && kind==CompanionKindActor && guid==keys[index],"exact actor identity");
        }
        for(int index=keys.Length;index<CompanionsWire.MaxRecords;index++)
            MarkLocalCompanion(new UnityEngine.Object(),CompanionKindActor,"short",0,2);
        Check(companionLocalLive.Count==32 && companionEntryOverflow==0,"all slots available");
        var malformed=CompanionsForTest.BuildStateForTest(2,Revision,1,new uint[]{1},new byte[]{CompanionKindActor},
            new byte[1],new byte[1],new byte[1],new bool[]{true},new string[]{prefix+"7"},new int[1]);
        Check(!Shape(malformed,false),"overlong incoming actor definition");
        var other=new Capacity13();
        foreach(string variant in new[]{"","p0","12345678","123456789","\u0141"}) {
            var orbital=other.MarkLocalCompanion(new UnityEngine.Object(),CompanionsWire.KindOrbital,variant,65,1);
            Check(orbital.definitionUnresolved==(variant.Length>8 || variant=="\u0141"),"independent orbital limit");
        }
        var clone=other.MarkLocalCompanion(new UnityEngine.Object(),CompanionsWire.KindClone,"",0,1);
        Check(!clone.definitionUnresolved && clone.definitionLength==0,"clone needs no actor identity");
    }
    void ActorTurnover(bool withClone,bool insertFirst) {
        var player=GameManager.Instance.PrimaryPlayer=new PlayerController();
        for(int index=0;index<(withClone?30:31);index++)player.companions.Add(new AIActor{EnemyGuid="stable"+index});
        var original=new AIActor{EnemyGuid="A"};
        var replacement=new AIActor{EnemyGuid="B"};
        player.companions.Add(original);
        var clone=new Clone{Owner=player,sprite=new Sprite{Collection=player.sprite.Collection,spriteId=513}};
        if(withClone)companionsState.clones820.Add(clone);
        RefreshLocalCompanions();
        Check(companionLocalLive.Count==32 && companionEntryOverflow==0,"initial full roster");
        var stable=new Dictionary<uint,string>();
        uint oldKey=0,cloneKey=0;
        foreach(var entry in companionLocalLive){
            if(entry.target==original)oldKey=entry.key;
            else if(entry.target==clone)cloneKey=entry.key;
            else stable.Add(entry.key,entry.guid);
        }
        Check(oldKey!=0 && (cloneKey!=0)==withClone,"initial identities");
        SendCompanionChannel(0,true);pages.Clear();
        original.EnemyGuid=new string('x',41);
        player.companions.Insert(insertFirst?0:player.companions.Count,replacement);
        RefreshLocalCompanions();
        Check(companionLocalLive.Count==32 && companionEntryOverflow==0 && companionSkippedUnidentified==1,
            "same-tick turnover clone="+withClone+" insertFirst="+insertFirst+" live="+companionLocalLive.Count+" overflow="+companionEntryOverflow);
        Check(companionStateTimer==0 && companionRemovedKeys.Count==1 && companionRemovedKeys[0]==oldKey,"only A retires");
        SendCompanionChannel(0,true);
        Check(pages.Count==3 && Shape(pages[0],true) && pages[0][6]==1 && CompanionsForTest.EndsKey(pages[0],0)==oldKey,
            "real channel sends only A end before state");
        uint replacementKey=0;int clones=0;
        for(int page=1;page<pages.Count;page++){
            byte[] packet=pages[page];
            Check(Shape(packet,false) && packet.Length+EnvelopeSize<=DatagramBudget && packet[6]==(page==1?20:12),"turnover page");
            for(int index=0;index<packet[6];index++){
                uint key;byte kind;int clip,frame,angle,id;string guid;
                Check(CompanionsForTest.StateEntry(packet,index,out key,out kind,out clip,out frame,out angle,out guid,out id)
                    && key!=oldKey,"retired key must not reappear");
                if(kind==CompanionsWire.KindClone){
                    Check(key==cloneKey && clip==1 && frame==2,"clone keeps key and sprite");clones++;
                }else if(guid=="B"){
                    Check(kind==CompanionKindActor && replacementKey==0,"unique new actor");replacementKey=key;
                }else Check(kind==CompanionKindActor && stable[key]==guid && stable.Remove(key),"stable neighbor");
            }
        }
        Check(stable.Count==0 && clones==(withClone?1:0) && replacementKey!=0,"full replacement snapshot");
        player.companions.Remove(replacement);original.EnemyGuid="A";
        RefreshLocalCompanions();
        Check(companionLocalLive.Count==32 && companionEntryOverflow==0 && companionRemovedKeys.Count==1
            && companionRemovedKeys[0]==replacementKey && companionLocalLive.Exists(entry=>entry.target==original && entry.key!=oldKey)
            && (!withClone || companionLocalLive.Exists(entry=>entry.target==clone && entry.key==cloneKey)),"A returns after B leaves");
        player.companions.Clear();companionsState.clones820.Clear();
        RefreshLocalCompanions();
        Check(companionLocalLive.Count==0 && companionRemovedKeys.Count==32,"sweep missing actors and clone");
    }
    public static string Run() {
        new Capacity13().ActorKeys();
        foreach(bool withClone in new[]{true,false})
            foreach(bool insertFirst in new[]{false,true})new Capacity13().ActorTurnover(withClone,insertFirst);
        Check(CompanionsWire.MaxRecords==32 && CompanionsWire.MaxStateBytes+EnvelopeSize==DatagramBudget &&
            DatagramBudget<=1200 && CompanionsWire.StateHeader==26 && CompanionsWire.RecordHeaderSize==18,"contract");
        for(int n=21;n<=32;n++) {
            byte[] p=Single(n,false);
            Check(Shape(p,false) && p[6]==n && p.Length==26+22*n && p.Length+EnvelopeSize<=DatagramBudget,"single "+n);
            for(int i=0;i<n;i++) CheckRecord(p,i,i,false);
            new Capacity13().Sender(n,false);
        }
        Check(!Shape(Single(33,false),false),"oversized count");
        Check(!Shape(Single(20,true),false),"oversized bytes");
        uint[] keys=new uint[33]; for(int i=0;i<33;i++) keys[i]=(uint)i+1;
        Check(!Shape(CompanionsForTest.BuildEndsForTest(2,Revision,keys),true),"oversized ends");
        Array.Resize(ref keys,32);
        Check(Shape(CompanionsForTest.BuildEndsForTest(2,Revision,keys),true),"32 ends");
        new Capacity13().Sender(32,true);
        new Capacity13().Sender(33,false);
        new Capacity13().Sender(64,false);
        return "PASS #13: full roster turnover with/without clone, both orders, sweep, single wire 21..32 (32=730+36 B), compat pages 20+12, GUID 19+13, ends, cap 33/64 -> 32";
    }
}
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
[EtgMultiplayer.Capacity13]::Run()
