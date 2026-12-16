# Offline: compile the actual 0xEF hooks/rules with inert engine and transport doubles.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Plain($path) {
    $file = Get-Item -LiteralPath $path -Force
    if ($file.LinkType -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Linked path: $path" }
    $file.FullName
}
$dirs = $PSScriptRoot
while ($dirs) { [void](Plain $dirs); $dirs = Split-Path -Parent $dirs }
$src = Plain "$root\src"

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$hooks = [IO.File]::ReadAllText((Plain (Resolve-EtgmSrc 'EtgMultiplayerMasteryHiddenFloor.cs')))
$rules = [IO.File]::ReadAllText((Plain (Resolve-EtgmSrc 'EtgMultiplayerMasteryHiddenFloorRules.cs')))
$wire = [IO.File]::ReadAllText((Plain (Resolve-EtgmSrc 'EtgMultiplayerProtocol.cs')))
if ($wire -cnotmatch '\bconst byte Revision\s*=\s*255;' -or
    $wire -cnotmatch '\bconst int CompatibilityRevision\s*=\s*402;') { throw 'Wire revision changed' }
function Extract($source, $pattern) {
    $hits = [regex]::Matches($source, $pattern, 'Multiline,Singleline')
    if ($hits.Count -ne 1) { throw "Expected one match: $pattern" }
    $hits[0].Value
}
$action = Extract $hooks 'private const byte BracketKeyTrapAction = 0xEF;'
$pickup = Extract $rules 'public const int BracketKeyPickupId = 439;'
$production = foreach ($name in 'ClientItemAuthorityPrefix','BracketKeyDamagePrefix','ClientBracketKeyDoEffectPrefix','ClientBracketKeyDoEffectFinalizer','ApplyBracketKeyTrapPrefix') {
    Extract $hooks ("^        private static (?:bool|void) $name\(" + '.*?^        \}')
}
$logic = foreach ($name in 'IsBracketKeyTrapRequest','ShouldClearReinforcementsForBracketKey') {
    Extract $rules ("^        public static bool $name\(" + '.*?^        \}')
}
$code = @"
using System;
using System.Collections.Generic;
using System.Reflection;
class MasteryHiddenFloorRules {
    $pickup
    $($logic -join [Environment]::NewLine)
}
public class EtgMultiplayerPlugin {
    $action
    $($production -join [Environment]::NewLine)
"@ + @'

    enum VectorConversions { Floor }
    struct IntVector2 { public int x, y; }
    struct Vector2 {
        public float x,y;
        public Vector2(float a,float b) { x=a; y=b; }
        public static Vector2 zero = new Vector2();
        public float sqrMagnitude { get { return x*x+y*y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
        public static float Distance(Vector2 a, Vector2 b) { return (float)Math.Sqrt((a-b).sqrMagnitude); }
        public IntVector2 ToIntVector2(VectorConversions v) {
            return new IntVector2 { x=checked((int)Math.Floor(x)), y=checked((int)Math.Floor(y)) };
        }
    }
    class HealthHaver {
        public bool IsDead, Immune;
        public float Armor, HP=10;
        public float GetCurrentHealth() { return HP; }
        public void ApplyDamage(float d, Vector2 dir, string source) {
            Check(Instance.applyingEffectAttributionSlot==2,"damage attribution");
            if (!Immune) { if (Armor>0) Armor--; else HP-=d; }
        }
    }
    class AIActor {
        public bool IsNormalEnemy=true;
        public HealthHaver healthHaver=new HealthHaver();
        public Vector2 CenterPosition=new Vector2(12,10);
    }
    class PrototypeRoomObjectLayer {}
    class PrototypeDungeonRoom {
        public enum RoomCategory { NORMAL,BOSS }
        public RoomCategory PrototypeRoomCategory;
    }
    class RoomHandler {
        public PrototypeDungeonRoom area=new PrototypeDungeonRoom();
        public enum ActiveEnemyType { All }
        public List<AIActor> actors=new List<AIActor>();
        public List<PrototypeRoomObjectLayer> layers=new List<PrototypeRoomObjectLayer>();
        public bool block;
        public int clears;
        public void ClearReinforcementLayers() { clears++; if(!block) layers=new List<PrototypeRoomObjectLayer>(); }
        public void GetActiveEnemies(ActiveEnemyType t, ref List<AIActor> result) { result=actors; }
    }
    class DamageEnemiesInRadiusItem {
        public int PickupObjectId=439;
        public bool PreventsReinforcements=true;
        public float Damage=3, EffectRadius=2;
        public object OnTargetEffectVFX=new object();
    }
    class PickupObjectDatabase {
        public static bool HasInstance=true;
        public static object item;
        public static object GetById(int id) { return id==439 ? item : null; }
    }
    class Quaternion { public static int identity=1; }
    class SpawnManager { public static void SpawnVFX(object v,Vector2 p,int q,bool b) {} }
    class Data {
        public RoomHandler room=new RoomHandler();
        public bool valid=true;
        public bool CheckInBoundsAndValid(int x,int y) { return valid; }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 c) { return c.x==10 && c.y==10 ? room : null; }
    }
    class Dungeon { public Data data=new Data(); }
    class PlayerController {
        public RoomHandler CurrentRoom=new RoomHandler();
        public Vector2 CenterPosition=new Vector2(10,10);
        public object transform=new object();
    }
    class GameManager {
        public static GameManager Instance=new GameManager();
        public static bool HasInstance { get { return Instance!=null; } }
        public PlayerController PrimaryPlayer=new PlayerController();
        public Dungeon Dungeon=new Dungeon();
    }
    struct PeerHandle {}
    class Peer { public bool hasPos=true; public int floor=1; public Vector2 netPos=new Vector2(2,10); }
    static FieldInfo GunSoulReinforcements=typeof(RoomHandler).GetField("layers");
    static EtgMultiplayerPlugin Instance;
    static int clientProjectileRoomTargetsDepth;
    static bool IsFinite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
    const byte EnvironmentAckUnknown=1, EnvironmentAckApplied=2;
    const int EnvironmentTrap=1;
    int applyingEffectAttributionSlot=7, hostFloorCounter=1, mySlot=2, environmentRequestCounter=0;
    bool IsClient, hosting=true, sessionStarted=true, down, queued=true;
    Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    bool IsCoopDown(int slot) { return down; }
    static int EnvironmentId(int type, object t) { return 91; }
    int sends,acks;
    byte answer;
    string log="";
    bool SendCustomEnvironmentTrapRequest(int id, Vector2 v, byte act) {
        Check(id==91 && act==0xEF && v.x==10 && v.y==10,"client payload");
        sends++; return queued;
    }
    void SendEnvironmentAck(PeerHandle peer,byte code,uint txn,int id,float f) {
        Check(txn==42 && id==91,"ack correlation");
        acks++; answer=code;
    }
    void LogBoth(string s) { log+=s; }
    static int cases;
    static void Check(bool ok,string name) { if (!ok) throw new Exception(name); }
    static void Host(string name, byte expected) {
        var p=Instance=new EtgMultiplayerPlugin();
        var peer=p.remotePlayers[2]=new Peer();
        var gm=GameManager.Instance=new GameManager();
        var data=gm.Dungeon.data;
        var room=data.room;
        var item=new DamageEnemiesInRadiusItem();
        PickupObjectDatabase.item=item;
        var actor=new AIActor();
        var hp=actor.healthHaver;
        var pos=new Vector2(10,10);
        byte action=0xEF;
        room.actors.Add(actor);
        room.layers.Add(new PrototypeRoomObjectLayer());
        var layerField=GunSoulReinforcements;
        switch(name) {
            case "boss": case "boss empty":
                room.area.PrototypeRoomCategory=PrototypeDungeonRoom.RoomCategory.BOSS;
                if(name=="boss empty") room.actors.Clear();
                break;
            case "layers only": room.actors.Clear(); break;
            case "blocked clear": room.block=true; room.actors.Clear(); break;
            case "no field": GunSoulReinforcements=null; room.actors.Clear(); break;
            case "disabled": item.PreventsReinforcements=false; break;
            case "armor": hp.Armor=1; room.layers.Clear(); break;
            case "immune": hp.Immune=true; room.layers.Clear(); break;
            case "no list": room.actors=null; room.layers.Clear(); break;
            case "filtered":
                room.layers.Clear();
                actor.CenterPosition=peer.netPos;
                room.actors.Add(null);
                room.actors.Add(new AIActor { IsNormalEnemy=false });
                room.actors.Add(new AIActor { healthHaver=null });
                room.actors.Add(new AIActor { healthHaver=new HealthHaver { IsDead=true } });
                break;
            case "no db": PickupObjectDatabase.HasInstance=false; break;
            case "no prefab": PickupObjectDatabase.item=null; break;
            case "wrong type": PickupObjectDatabase.item=new object(); break;
            case "wrong id": item.PickupObjectId=1; break;
            case "missing room": data.room=null; break;
            case "missing area": room.area=null; break;
            case "invalid cell": data.valid=false; break;
            case "no dungeon": gm.Dungeon=null; break;
            case "too far": peer.netPos.x=1.99f; break;
            case "bad request": pos.x=float.NaN; break;
            case "bad sync": peer.netPos.y=float.NaN; break;
            case "down": p.down=true; break;
            case "no peer": p.remotePlayers.Clear(); break;
            case "no sync": peer.hasPos=false; break;
            case "wrong floor": peer.floor++; break;
            case "inactive": p.sessionStarted=false; break;
            case "client": p.IsClient=true; break;
            case "not hosting": p.hosting=false; break;
            case "other action": action=0; break;
        }
        bool pass=ApplyBracketKeyTrapPrefix(p,91,2,42,new PeerHandle(),pos,action);
        PickupObjectDatabase.HasInstance=true;
        GunSoulReinforcements=layerField;
        Check(pass==(expected==0) && p.acks==(pass?0:1) && p.answer==expected,name+" ack");
        Check(pass || (p.log.Contains("BRACKET-KEY") && p.log.Contains("txn=42")),name+" logging");
        Check(p.applyingEffectAttributionSlot==7,name+" restored");
        bool hit=name=="ordinary" || name=="boss" || name=="disabled";
        Check(hp.HP==(hit?7:10) && hp.Armor==0,name+" damage");
        bool clear=name=="ordinary" || name=="layers only" || name=="no field";
        Check(room.layers.Count==(clear || name=="armor" || name=="immune" || name=="filtered" || name=="no list" ? 0 : 1),name+" layers");
        if(name.StartsWith("boss") || name=="disabled") Check(room.clears==0,name+" no clear");
        if(name=="ordinary") Check(p.log.Contains("damaged=1 clearedLayers=1"),"effect log");
        cases++;
    }
    static void Client(string mode) {
        var p=Instance=new EtgMultiplayerPlugin { IsClient=mode!="host", sessionStarted=mode!="offline" };
        var player=GameManager.Instance.PrimaryPlayer=new PlayerController();
        var item=new DamageEnemiesInRadiusItem();
        if(mode=="other item") item.PickupObjectId=123;
        if(mode=="no room") player.CurrentRoom=null;
        if(mode=="secondary") player=new PlayerController();
        p.queued=mode!="queue full";
        bool vanilla=mode=="host" || mode=="offline" || mode=="other item";
        bool send=mode=="local" || mode=="queue full";
        bool? state=null;
        bool run=ClientBracketKeyDoEffectPrefix(item,player,ref state);
        Check(run==(vanilla||send) && p.sends==(send?1:0),mode+" dispatch");
        Check(BracketKeyDamagePrefix(item)==vanilla && item.PreventsReinforcements==!send,mode+" authority");
        Check(clientProjectileRoomTargetsDepth==(send?1:0),mode+" scope");
        if(!p.queued) Check(p.log.Contains("not queued"),mode+" logging");
        ClientBracketKeyDoEffectFinalizer(item,state);
        Check(clientProjectileRoomTargetsDepth==0 && item.PreventsReinforcements,mode+" cleanup");
        cases++;
    }
    public static string Run() {
        foreach(string s in new[]{"ordinary","boss","layers only","disabled","armor"}) Host(s,EnvironmentAckApplied);
        foreach(string s in new[]{"boss empty","blocked clear","no field","immune","no list","filtered",
            "no db","no prefab","wrong type","wrong id","missing room","missing area","invalid cell",
            "no dungeon","too far","bad request","bad sync","down","no peer","no sync","wrong floor"}) Host(s,EnvironmentAckUnknown);
        foreach(string s in new[]{"inactive","client","not hosting","other action"}) Host(s,0);
        foreach(string s in new[]{"host","offline","other item","no room","secondary","local","queue full"}) Client(s);
        return "PASS #2364: "+cases+" cases; action=0xEF, Revision=255, CompatibilityRevision=403";
    }
}
'@
$framework = "$env:windir\Microsoft.NET\Framework\v4.0.30319"
$work = Join-Path $PSScriptRoot ('bracket-' + [Guid]::NewGuid().ToString('N'))
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
$new = New-Item -ItemType Directory -Path $work -ErrorAction Stop
if ((Plain $work) -ne $work) { throw 'Invalid scratch path' }
try {
    $env:TEMP = $env:TMP = $work
    [IO.File]::WriteAllText("$work\test.cs",$code)
    & "$framework\csc.exe" /noconfig /nologo /langversion:5 /nostdlib+ "/r:$framework\mscorlib.dll" /target:library "/out:$work\test.dll" "$work\test.cs"
    if ($LASTEXITCODE -ne 0) { throw "C# 5 compilation failed ($LASTEXITCODE)" }
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Plain "$work\test.dll")))
    $assembly.GetType('EtgMultiplayerPlugin').GetMethod('Run').Invoke($null,$null)
}
finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    if ((Plain $work) -eq $work) {
        foreach ($file in 'test.cs','test.dll') {
            if (Test-Path -LiteralPath "$work\$file") { [IO.File]::Delete((Plain "$work\$file")) }
        }
        [IO.Directory]::Delete($work,$false)
    }
}
