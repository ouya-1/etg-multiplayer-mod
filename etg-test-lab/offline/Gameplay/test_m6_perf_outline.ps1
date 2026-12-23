#requires -Version 7.0
# C#5, memory only. Exercise the real batch, wire, visibility and colour routines.
# The game/transport, inputs and clock are fixtures. Not a Unity FPS, GC or pixel measurement.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$src = Join-Path $root 'src'
$sourceFiles = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs')
function Resolve-Source([string]$leaf) {
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $src, found $($found.Count)" }
    $found[0].FullName
}
function Unit($path) {
    $fullPath = if ($path -like 'etg-test-lab/*') { Join-Path $root $path } else { Resolve-Source $path }
    $s = [IO.File]::ReadAllText($fullPath)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opt,$fullPath)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$d" } }
    return $s
}
function One($s,$pattern) {
    $hits = [regex]::Matches($s,'(?ms)' + $pattern)
    if ($hits.Count -ne 1) { throw "Missing/ambiguous $pattern ($($hits.Count))" }
    return $hits[0].Value
}
function Methods($s,$names) {
    foreach ($name in $names.Split(' ')) {
        One $s ('^        (?:private|internal|public) (?:static )?[\w\[\]]+ ' + $name + '\(.*?^        \}')
    }
}
# Select complete source members by declaring type, including one-line forwards.
function Slice($source,$type,$names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$opt)
    $owner = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type })
    if ($owner.Count -ne 1) { throw "Ambiguous type: $type" }
    foreach ($name in $names.Split(' ')) {
        $member = @($owner[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($member.Count -ne 1) { throw "Missing/ambiguous member: $type.$name" }
        $member[0].ToString()
    }
}
$nameHost = Unit 'EtgMultiplayerShadowPlayer.cs'
$names = Unit 'EtgMultiplayerNames.cs'
$birthHost = Unit 'EtgMultiplayerEnemyProjectileSpeed.cs'
$routeHost = Unit 'EtgMultiplayerPlayerProjectileTargets.cs'
$mod = Unit 'EtgMultiplayerMod.cs'
$ui = Unit 'EtgMultiplayerModPresentationUi.cs'
$present = Unit 'EtgMultiplayerPlayerPresentation.cs'
$hud = Unit 'EtgMultiplayerHud.cs'
$visibility = Unit 'etg-test-lab/offline/World/TestDungeonGunVisibilityCases.cs'
$all = Unit 'EtgMultiplayerProjectiles.cs'
$state = Unit 'EtgMultiplayerProjectilesState.cs'
$capture = Unit 'EtgMultiplayerProjectileNativeCapture.cs'
$birth = Unit 'EtgMultiplayerProjectileBirthRuntime.cs'
$replica = Unit 'EtgMultiplayerProjectileReplicaLifecycle.cs'
$route = Unit 'EtgMultiplayerProjectileSnapshotRoute.cs'
$protocol = Unit 'EtgMultiplayerProtocol.cs'
foreach ($file in 'EtgMultiplayerTeamEntryWire.cs',
    'EtgMultiplayerIdentity.cs') { $null = Unit $file }
if (!(Methods $ui ClearGhosts).Contains('RestoreLocalOutline();') -or
    !(Methods $mod OnDestroy).Contains('domainRoutes.Cleanup(EtgCleanupReason.Destroy);') -or
    !(Slice (Unit 'EtgMultiplayerSession.cs') SessionCleanupRoute OnDestroy).Contains('owner.ClearGhosts();') -or
    !(Methods $capture OnNetworkProjectileDestroyed).Contains('RemoveHostProjectile(id);') -or
    !(Methods $all ClearProjectileState).Contains('ClearBirthGroupState();') -or
    !(Methods $capture RegisterHostProjectile).Contains('state.loopBlocked = null;') -or
    !(Methods $replica CreateRemoteProjectileCore).Contains('state.loopBlocked = null;') -or
    (Methods $present TickPresentation) -notmatch '(?s)long heapBefore.*TickLocalOutline\(\);.*ApplyPresentation\(.*RecordOutlineCpu\(') {
    throw 'M6 lifetime/sampling wiring missing'
}
$code = @(
    'using System; using System.Collections.Generic; using System.Diagnostics; using System.Globalization;
     using System.Runtime.InteropServices; using UnityEngine;'
    'using System.Text;'
    foreach ($path in 'EtgMultiplayerBirthGroupPolicy.cs',
        'EtgMultiplayerProjectileMotion.cs','EtgMultiplayerProjectileDescriptorWire.cs',
        'etg-test-lab/offline/Gameplay/BirthGroupPolicyTests.cs','EtgMultiplayerOutlines.cs',
        'EtgMultiplayerProjectileWire.cs','EtgMultiplayerProjectileCaptureLedgerCore.cs') {
        One (Unit $path) '^namespace EtgMultiplayer.*'
    }
@'
namespace UnityEngine {
    public class Object {
        public bool destroyed;
        public static void Destroy(Object o){o.destroyed=true;}
    }
    public struct Color {
        public float r,g,b,a;
        public Color(float r,float g,float b,float a=1){this.r=r;this.g=g;this.b=b;this.a=a;}
        public static Color white=new Color(1,1,1);
        public static bool operator ==(Color a,Color b){return a.r==b.r && a.g==b.g && a.b==b.b && a.a==b.a;}
        public static bool operator !=(Color a,Color b){return !(a==b);}
    }
    public struct Vector2 { public float x,y; public Vector2(float x,float y){this.x=x; this.y=y;} }
    public class Shader { public string name="Brave/Internal/SinglePassOutline"; }
    public class Material : Object {
        public Shader shader = new Shader();
        public Color color;
        public int writes;
        public bool HasProperty(int id){return true;}
        public Color GetColor(int id){return color;}
        public void SetColor(int id,Color value){color=value; writes++;}
    }
    public class Renderer { public bool enabled=true; public Material sharedMaterial=new Material(); }
    public class Transform {
        public Transform parent,child;
        public tk2dBaseSprite sprite;
        public int finds;
        public int childCount { get { return child==null?0:1; } }
        public Transform GetChild(int i){return child;}
        public Transform Find(string name){finds++; return name=="BraveOutlineSprite"?child:null;}
        public T GetComponent<T>() where T:class {return sprite as T;}
    }
    public class GameObject : Object {
        public tk2dBaseSprite body;
        public Projectile projectile;
        public int queries;
        public T GetComponent<T>() where T:class {queries++;return projectile as T;}
    }
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public static class Mathf {
        public static int FloorToInt(float n){return (int)Math.Floor(n);}
        public static float Repeat(float n,float length){return n-length*FloorToInt(n/length);}
    }
}
public class tk2dBaseSprite {
    public bool IsOutlineSprite, IsBraveOutlineSprite;
    public Transform transform=new Transform();
    public GameObject gameObject=new GameObject();
    public Renderer renderer=new Renderer();
    public Color color;
    public int spriteId;
    public tk2dSpriteCollectionData Collection = new tk2dSpriteCollectionData();
    public event Action<tk2dBaseSprite> SpriteChanged;
    public tk2dBaseSprite(){transform.sprite=this;gameObject.body=this;}
    public void DetachRenderer(tk2dBaseSprite s){if(transform.child==s.transform) transform.child=null;}
}
static class SpriteOutlineManager {
    public enum OutlineType { NORMAL }
    public static bool unavailable;
    public static int adds;
    public static void HandleSpriteChanged(tk2dBaseSprite s){}
    public static void AddOutlineToSprite(tk2dBaseSprite s,Color c,float z,float cutoff,OutlineType type) {
        adds++; if(unavailable)return;
        if(s.transform.child!=null || z!=.1f || cutoff!=0) throw new Exception("unsafe native add");
        tk2dBaseSprite child=new tk2dBaseSprite { IsOutlineSprite=true, IsBraveOutlineSprite=true };
        child.transform.parent=s.transform; s.transform.child=child.transform;
        child.renderer.sharedMaterial.color=c; s.SpriteChanged+=HandleSpriteChanged;
    }
}
enum PlayableCharacters { Pilot,Eevee }
class HealthHaver {
    public Color saved; public Material flashing;
    public bool m_isFlashing;
    public void UpdateCachedOutlineColor(Material m, Color c){if(m==flashing)saved=c;}
}
class PlayerController {
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public PlayableCharacters characterIdentity;
    public Color outlineColor = new Color(.1f,.2f,.3f);
    public HealthHaver healthHaver=new HealthHaver();
    public bool OverrideColorOverridden;
}
class GameManager {
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
}
public class tk2dSpriteCollectionData {}
public class tk2dSpriteAnimationClip {}
public class Animator {
    public Animator Library { get {return this;} }
    public int DefaultClipId;
    public bool enabled=true, Playing=true;
    public tk2dSpriteAnimationClip[] clips = {new tk2dSpriteAnimationClip()};
    public tk2dSpriteAnimationClip CurrentClip { get {return clips[0];} }
}
public class Projectile {
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public Animator spriteAnimator = new Animator();
    public int queries;
    public string blocked, name;
    public GameObject gameObject;
    public object Owner;
    public object GetComponent(string s){queries++;return s==blocked?this:null;}
}
namespace Brave.BulletScript {public class Bullet { public Projectile Projectile; public string BankName; }}
public class AIActor { public AIBulletBank bulletBank; public string name,EnemyGuid; }
public class AIBulletBank {
    public class Entry { public GameObject BulletObject; }
    public List<Entry> Bullets = new List<Entry>();
    public AIActor aiActor=new AIActor();
    public int queries, gets;
    public string name;
    public T GetComponent<T>() where T:class {queries++;return null;}
    public Entry GetBullet(string n){gets++; return Bullets[0];}
    public int GetInstanceID(){return 1;}
}
class ForgeHammerController {}
class BossStatuesController { public AIBulletBank bulletBank; }
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin : PlayerOutlines.IView {
    static int checks;
    static void Check(bool ok,string label){checks++; if(!ok) throw new Exception(label);}
    static EtgMultiplayerPlugin Instance;
    internal static bool birthGroupOff;
    const byte ProtocolRevision=WireProtocol.Revision;
    const int RemoteOverrideColorId=1;
    internal class PreparedHideState {}
    internal sealed partial class NetworkProjectile {
        public uint id,birthGroupKey;
        public bool birthBatchPending;
        public byte terminalEffects,kind,flags,module,variant;
        public int owner,damageTypes;
        public ushort spriteId,template;
        public struct Position { public float x,y,z; }
        public Position position;
        public Vector2 velocity,scale;
        public float damage,angle,stoppingTrailLifetime;
        public RemoteProjectileCollision terminalCollision;
        public RemoteProjectileExplosion terminalExplosion;
        public Projectile projectile=new Projectile();
    }
'@
    'static class WireProtocol {'
    One $protocol '^        internal const int MaxPeers = [^;]+;'
    One $protocol '^        public const byte Revision = \d+;'
    One $protocol '^        public const uint Magic = [^;]+;'
    '} internal static class ShotRecordLayout {'
    One $protocol '^        internal const byte BirthMemberPacket = [^;]+;'
    Methods $protocol 'ValidProjectileHeader IsCompleteProjectileAt'
    '}'
    Methods (Unit 'EtgMultiplayerPacketCombat.cs') 'IsCompleteProjectileRemoveRange IsFinite'
    foreach ($name in 'Magic','MaxPeers') { One $mod ("^        (?:private|internal) const \w+ $name = [^;]*;") }
    foreach ($name in 'ProjectileHeaderSize','ProjectileRecordSize','MaxProjectileSnapshotRecords',
        'ProjectileSourceOffset','BirthGroupTraceCapacity','MsgProjectileSnapshot','MsgProjectileRemove') {
        One $all ("^        (?:private|internal) const \w+ $name = [^;]*;")
    }
    foreach ($name in 'BirthBatchMember','RemoteProjectileCollision','RemoteProjectileExplosion','LoopFrames') {
        One $all ("^        (?:private|internal) sealed class $name\b.*?^        \}")
    }
    One (Unit 'EtgMultiplayerBeholsterCharge.cs') '^        internal sealed partial class NetworkProjectile.*?^        \}'
    'internal class State {'
    foreach ($field in [regex]::Matches($state,'(?m)^        internal [^;\r\n]+;(?=\r?$)')) {
        if ($field.Value -cmatch '\b(birth\w+|scratchBirth\w+|prepared\w+|pendingProjectiles|remoteProjectiles|hostProjectiles|hostProjectileIds|captureLedger|projectileChunks|projectile(Remove|Impact|Explosion)Packet|scratchPlainRemoveIds|plainProjectileRemovePackets|bankProjectileComponents|meduziBankCaptureLogs|enemyScriptOwners)\b') {
            $field.Value
        }
    }
    '} State projectilesState = new State();'
    Slice $birthHost EtgMultiplayerPlugin 'CaptureBirthGroupMember FlushBirthGroupBatch ClearBirthGroupState'
    Slice $routeHost EtgMultiplayerPlugin 'ProjectileChunkScratch WriteProjectileRecord'
    'internal struct ProjectileBirthHost {'
    Slice $birthHost ProjectileBirthHost 'owner ProjectileBirthHost Magic SnapshotType Revision SourceOffset Frame WriteRecord ChunkScratch Broadcast'
    'internal State State { get { return owner.projectilesState; } }
     internal static double NowMs(){return clock;}
     internal static bool TraceEnabled { get { return false; } }
     internal static float Now { get { return Time.unscaledTime; } }
     internal void Commit(NetworkProjectile s,float now){owner.CommitPreparedGroupMember(s,now);}
     internal void Abandon(NetworkProjectile s,bool destroy){owner.AbandonPreparedProjectile(s,destroy);}
    }
    void CommitBirthGroupBatch(uint key,float now,bool release,ref int budget){ ProjectileBirthGroupFlow.CommitBirthGroupBatch(new ProjectileBirthHost(this),key,now,release,ref budget); }'
    Methods $capture 'RemoveHostProjectile RemoveHostProjectilesBatched FlushPlainProjectileRemoves BankProjectileComponent CaptureBankProjectile MeduziBulletSpawned EnemyBankProjectileCreated MeduziBankProjectileIndex ProjectileMatches'
    (Methods $replica FindLoop) -creplace '\bPort\.TryResolveLoopFrame\(', 'TryResolveLoopFrame('
    Slice (Unit 'EtgMultiplayerBeholsterCharge.cs') ProjectileLifecyclePort 'TryResolveLoopFrame'
    (Methods $replica HandleProjectileRemove) -creplace '\bPort port, ','' -creplace '\bport\.State\.', 'projectilesState.' -creplace 'DestroyRemoteProjectile\(port, ', 'DestroyRemoteProjectile('
    'void EndFrame(){'
    One (Methods $mod LateUpdate) 'FlushPlainProjectileRemoves\(\);\s+FlushBirthGroupBatch\(false\);'
    '}'
    Methods $hud SlotColor
    One $visibility '^    private Color SlotOutlineColor\(int slot\).*?^    \}'
    One $present '^        private const float HurtBlinkInterval = [^;]+;'
    (Methods $present ApplyPresentation) -creplace '\bEtgMultiplayerPlugin\.PlayerPresentationPort port, ','' -creplace '\bport\.','' -creplace 'SetRemoteGunVisible\(port, ', 'SetRemoteGunVisible('
    Slice $nameHost EtgMultiplayerPlugin 'namePresentation playerOutlines'
    One $nameHost '^        private bool HighlightTeammates\b.*?^        private string DescribeOutlines\(\) [^\r\n]+'
    'internal struct PlayerNamePort {'
    Slice $nameHost PlayerNamePort 'owner PlayerNamePort Connected IsClient ClientSlot Hosting HighlightSelf BindLocalOutline'
    '}'
    'long OutlineCounter(string name){const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;object state=typeof(PlayerOutlines).GetField("outlinesDisplayState",flags).GetValue(playerOutlines);return (long)state.GetType().GetField(name,flags).GetValue(state);}'
    One $present '^        internal sealed class PlayerOutlineColdFrameMarkerCore\b.*?^        \}'
    One $present '^        internal readonly PlayerOutlineColdFrameMarkerCore playerOutlineColdFrameMarker = [^;]+;'
    'void BindHighlights(){'
    One $mod 'cfgHighlightSelf = Config.Bind\(.*?cfgHighlightTeammates = Config.Bind\(.*?;'
    '}'
    Methods $nameHost SetPlayerHighlights
    'internal struct NetworkUiHost {'
    Slice (Unit 'EtgMultiplayerCorpsePresentation.cs') NetworkUiHost 'owner NetworkUiHost HighlightSelf HighlightTeammates SetPlayerHighlights'
    '} void Panel(){ var host=new NetworkUiHost(this);'
    (One (Methods $ui DrawPanel) 'bool self = PanelToggle.*?host\.SetPlayerHighlights\(.*?;') -creplace 'EtgMultiplayerPlugin\.NetworkUiHost\.MenuText', 'MenuText'
    '}'
@'
    static readonly Dictionary<tk2dSpriteAnimationClip,LoopFrames> loopCache=new Dictionary<tk2dSpriteAnimationClip,LoopFrames>();
    static LoopFrames ClassifyLoop(tk2dSpriteAnimationClip clip){throw new Exception("unexpected clip");}
    void LogBoth(string s){throw new Exception(s);}
    bool TryCaptureForgeHammerProjectile(AIBulletBank b,string n,GameObject g){return false;}
    bool IsLotJBank(AIBulletBank b){return false;}
    void HandleTrapBankProjectile(AIBulletBank b,string n,GameObject g,bool lotj){throw new Exception("unexpected trap");}
    bool TryFindEnemyActor(AIActor a,out int owner){owner=1;return true;}
    int EnemyVfxDyingIdFor(AIActor actor){return -1;}
    void RegisterHostProjectile(Projectile p,int owner,byte kind,ushort index,byte module,byte variant){
        projectilesState.hostProjectileIds.Add(p,(uint)projectilesState.hostProjectileIds.Count+1);
    }
    void ComponentCache(){
        AIBulletBank bank=new AIBulletBank(); bank.Bullets.Add(new AIBulletBank.Entry());
        Instance=this;
        for(int i=0;i<120;i++){
            GameObject go=new GameObject();go.projectile=new Projectile{gameObject=go};
            EnemyBankProjectileCreated(bank,"ring",go);
            MeduziBulletSpawned(bank,new Brave.BulletScript.Bullet{Projectile=go.projectile,BankName="ring"});
            Check(go.queries==1,"duplicate projectile lookup");
        }
        Check(bank.queries==2 && bank.gets==120 && projectilesState.hostProjectileIds.Count==120,"bank burst");
        GameObject prefab=new GameObject{projectile=new Projectile()};
        for(int i=0;i<120;i++)BankProjectileComponent(prefab);
        Check(prefab.queries==1,"prefab miss");
        ClearBirthGroupState(); BankProjectileComponent(prefab);
        Check(prefab.queries==2 && typeof(ProjectileCaptureLedgerCore).GetField("inspectedBank",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .GetValue(projectilesState.captureLedger)==null,"prefab reset");
        NetworkProjectile s=new NetworkProjectile();
        Projectile p=s.projectile;
        tk2dSpriteAnimationClip clip=p.spriteAnimator.CurrentClip;
        LoopFrames frames=new LoopFrames {collection=p.sprite.Collection};
        frames.indices.Add(0,0);loopCache[clip]=frames;
        int index;
        for(int i=0;i<1000;i++)if(FindLoop(s,0,i%2==0,out index)!=clip)throw new Exception("loop");
        Check(p.queries==2,"loop hot path");
        p.spriteAnimator.Playing=false; Check(FindLoop(s,0,true,out index)==null,"live animator gate");
        p.spriteAnimator.Playing=true;
        foreach(string marker in new string[]{"ChallengeFriendlyFire","CoopPastDuel",null}){
            s.loopBlocked=null; p.blocked=marker; p.queries=0;
            for(int j=0;j<1000;j++) if((FindLoop(s,0,false,out index)==null)!=(marker!=null)) throw new Exception("borrow");
            Check(p.queries==(marker=="ChallengeFriendlyFire"?1:2),"per borrow probe");
        }
    }

    bool recording=true, nest, overwrite;
    int returned;
    List<byte[]> sent=new List<byte[]>();
    bool BroadcastProjectilePacket(byte[] p){
        if(recording) {
            Check(p[4]==0x30 ? ShotRecordLayout.IsCompleteProjectileAt(p,0,p.Length)
                : p[4]==0x31 && IsCompleteProjectileRemoveRange(p,0,p.Length),"product shape gate");
            sent.Add((byte[])p.Clone());
        }
        if(nest){
            nest=false;
            uint original=BitConverter.ToUInt32(p,8);
            RemoveHostProjectile(777u);FlushPlainProjectileRemoves();
            overwrite=original!=BitConverter.ToUInt32(p,8);
        }
        return true;
    }
    void UnlinkHostProjectile(uint id,Projectile projectile){projectilesState.hostProjectiles.Remove(id);}
    void ReturnHostNetworkProjectile(NetworkProjectile s){returned++;}
    List<uint> replayed=new List<uint>();
    void DestroyRemoteProjectile(uint id,bool tombstone,byte effects){
        if(!tombstone)throw new Exception("no tombstone");
        replayed.Add(id);
    }
    void BirthGroupTraceRecord(byte stage,uint id,uint key,int ordinal,int total,int chunk){}
    static double clock;
    double BirthGroupNowMs(){return clock;}
    void AbandonPreparedProjectile(NetworkProjectile s,bool destroy){throw new Exception("unexpected abandon");}
    void ReleaseBirthGroupMember(NetworkProjectile s,bool deferred){throw new Exception("unexpected release");}
    void CommitPreparedGroupMember(NetworkProjectile s,float now){
        clock+=0.25;
        projectilesState.birthGroupLedger.NoteCommitted(s.birthGroupKey,s.id,now);
        projectilesState.preparedProjectiles.Remove(s.id);
    }
    NetworkProjectile Host(uint id){
        NetworkProjectile s=new NetworkProjectile{id=id};
        projectilesState.hostProjectiles.Add(id,s);
        return s;
    }
    void BirthAndCommit(){
        State s=projectilesState;
        foreach(int size in new int[]{1,22,23,64,76,120,128,129,512}){
            ClearBirthGroupState(); sent.Clear(); s.hostProjectiles.Clear();
            for(int i=0;i<size;i++){
                NetworkProjectile member=Host((uint)(2000-i));
                CaptureBirthGroupMember(member,77);
                if(i!=size-1)CaptureBirthGroupMember(member,78);
            }
            if(size==512)CaptureBirthGroupMember(s.hostProjectiles[2000],78);
            Check(s.birthBatchMembers.Count==size && s.birthBatchPlan.DuplicateMembers==size-1,"ordered set");
            EndFrame();
            Check(sent.Count==(size+21)/22+1 && s.birthGroupMembersSent==size,"chunks");
            int seen=0;
            for(int part=0;part<sent.Count-1;part++){
                byte[] p=sent[part];
                Check(p[4]==0x30 && p[7]==1 && p[6]<=22 && p.Length==16+p[6]*52 && BitConverter.ToUInt32(p,12)==77,"fragment");
                for(int i=0;i<p[6];i++)Check(BitConverter.ToUInt32(p,16+i*52)==2000-seen++,"capture order");
            }
            uint key; int total;
            Check(BirthGroupPolicy.TryDecodeSeal(sent[sent.Count-1],255,out key,out total) && total==size && seen==size,"seal");
            BirthGroupLedger ledger=s.birthGroupLedger;
            ledger.NoteSeal(key,size,0f);
            foreach(NetworkProjectile member in s.hostProjectiles.Values){
                ledger.NoteMember(key,member.id,0f); ledger.NotePrepared(key,member.id,0f);
                member.birthGroupKey=key; s.preparedProjectiles.Add(member.id,member);
            }
            int budget=128;CommitBirthGroupBatch(key,.01f,false,ref budget);
            Check(s.preparedProjectiles.Count==size && ledger.CommittedMembers==0,"defer whole wave");
            budget=0; CommitBirthGroupBatch(key,.02f,false,ref budget);
            Check(ledger.CommittedMembers==size && ledger.CommittedGroups==1 && ledger.SplitMembers==0 &&
                budget==size && s.preparedProjectiles.Count==0,"same-frame visibility");
            Check(s.birthGroupCommitBatchKey==key && s.birthGroupCommitBatchMembers==size &&
                s.birthGroupCommitBatchLastMs==.25*size && s.birthGroupCommitBatchMaxMs==.25*size,"whole group clock");
        }
        sent.Clear();s.hostProjectiles.Clear();ClearBirthGroupState();
        for(uint i=1;i<=513;i++)CaptureBirthGroupMember(Host(i),99);
        EndFrame();
        Check(s.birthGroupOversizeSplits==1 && s.birthGroupBatchesSent==2 && s.birthGroupMembersSent==513,"512+1 no loss");
        s.hostProjectiles.Clear(); ClearBirthGroupState(); sent.Clear();
    }
    void Terminals(){
        State s=projectilesState;
        foreach(int size in new int[]{1,63,64,65,76,120,128,129,512}){
            sent.Clear();returned=0;
            for(uint i=1;i<=size;i++){
                Host(i); RemoveHostProjectile(i); RemoveHostProjectile(i);
            }
            Check(returned==size && s.hostProjectiles.Count==0 && sent.Count==size/64,"retired before tail");
            EndFrame();
            Check(sent.Count==(size+63)/64,"0x31 batch count");
            int n=0;
            foreach(byte[] p in sent){
                Check(p[4]==0x31 && p[6]>=1 && p[6]<=64 && p[7]==0 && p.Length==8+4*p[6],"plain shape");
                for(int j=0;j<p[6];j++) Check(BitConverter.ToUInt32(p,8+4*j)==++n,"ordered ids");
            }
            Check(n==size,"all IDs delivered");
        }
        sent.Clear();Host(1);Host(2);
        NetworkProjectile impact=Host(3);impact.terminalEffects=8;
        impact.SetTerminalImpact(new Vector2(3,4),new Vector2(0,-1));
        Host(4);
        NetworkProjectile boom=Host(5);boom.terminalEffects=1;
        boom.SetTerminalExplosion(new Vector2(5,6),new Vector2(-1,0));
        Host(6).terminalEffects=4;Host(7);
        RemoveHostProjectile(1);
        RemoveHostProjectilesBatched(new List<uint>{2,3,4,5,6,7});
        EndFrame();
        Check(sent.Count==6 && sent[0][6]==2 && BitConverter.ToUInt32(sent[0],12)==2,"coalesce callbacks and tick");
        Check(sent[1].Length==28 && sent[1][7]==8 && BitConverter.ToSingle(sent[1],12)==3,"impact");
        Check(sent[3].Length==44 && sent[3][7]==1 && BitConverter.ToSingle(sent[3],28)==5 &&
            BitConverter.ToSingle(sent[3],12)==0,"explosion");
        Check(sent[4].Length==12 && sent[4][7]==4,"death effect");
        for(int i=1;i<6;i++) Check(BitConverter.ToUInt32(sent[i],8)==i+2,"FX order");
        NetworkProjectile receivedImpact=new NetworkProjectile(), receivedBoom=new NetworkProjectile();
        s.remoteProjectiles.Add(3,receivedImpact);s.preparedProjectiles.Add(5,receivedBoom);
        foreach(byte[] packet in sent)HandleProjectileRemove(packet);
        Check(replayed.Count==7,"client terminal count");
        for(int j=0;j<replayed.Count;j++)Check(replayed[j]==j+1,"client terminal order");
        Check(receivedImpact.terminalCollision.y==4 && receivedImpact.terminalCollision.normalY==-1 &&
            receivedBoom.terminalExplosion.position.y==6 && receivedBoom.terminalExplosion.sourceNormal.x==-1,
            "client effects");
        s.preparedProjectiles.Clear();s.remoteProjectiles.Clear();
        RemoteProjectileCollision priorImpact=receivedImpact.terminalCollision;
        RemoteProjectileExplosion priorBoom=receivedBoom.terminalExplosion;
        receivedImpact.terminalCollision=null; receivedBoom.terminalExplosion=null;
        receivedImpact.SetTerminalImpact(new Vector2(-8,2),new Vector2(1,0));
        receivedBoom.SetTerminalExplosion(new Vector2(-4,0),new Vector2(0,1));
        Check(receivedImpact.terminalCollision==priorImpact && priorImpact.x==-8 && priorImpact.normalY==0 &&
            receivedBoom.terminalExplosion==priorBoom && priorBoom.position.x==-4 && priorBoom.sourceNormal.x==0,
            "borrowed FX storage overwritten");
        sent.Clear(); Host(8);Host(9);RemoveHostProjectile(8); Time.frameCount++; RemoveHostProjectile(9); EndFrame();
        Check(sent.Count==2,"no cross-frame merge");
        sent.Clear(); Host(10); RemoveHostProjectile(10);ClearBirthGroupState();EndFrame();
        Check(sent.Count==0,"no floor leak");
        sent.Clear(); Host(777);Host(11); RemoveHostProjectile(11);nest=true;EndFrame();
        Check(!overwrite && sent.Count==2 && BitConverter.ToUInt32(sent[1],8)==777,"nested tail");
        sent.Clear(); CaptureBirthGroupMember(Host(12),100); RemoveHostProjectile(12); EndFrame();
        Check(sent.Count==1 && sent[0][4]==0x31,"dead birth suppressed");
    }
    long WarmBatch(){
        // No network copy in this allocation probe: the fixture records packets only in the shape matrix above.
        recording=false;ClearBirthGroupState();
        NetworkProjectile[] members=new NetworkProjectile[120];
        for(int i=0;i<120;i++)members[i]=new NetworkProjectile{id=(uint)i+1};
        long start=0;
        for(int frame=0;frame<2200;frame++){
            if(frame==200)start=GC.GetAllocatedBytesForCurrentThread();
            Time.frameCount++;
            for(int i=0;i<120;i++){
                NetworkProjectile s=members[i];projectilesState.hostProjectiles.Add(s.id,s);
                CaptureBirthGroupMember(s,7);CaptureBirthGroupMember(s,8);
            }
            EndFrame();
            for(uint i=1;i<=120;i++) RemoveHostProjectile(i);
            EndFrame();
        }
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }

    class Setting {
        bool value;
        public int writes;
        public bool Value { get { return value; } set { writes++; this.value=value; } }
    }
    class Preferences {
        public int saves;
        readonly Dictionary<string,Setting> entries=new Dictionary<string,Setting>();
        public Setting Bind(string section,string name,bool fallback,string description){
            if(section!="UI") throw new Exception("non-UI config");
            if(!entries.ContainsKey(name))entries.Add(name,new Setting{Value=fallback});
            return entries[name];
        }
        public void Save(){saves++;}
    }
    Preferences Config = new Preferences();
    Setting cfgHighlightSelf,cfgHighlightTeammates;
    bool selfInput,teamInput;
    bool PanelToggle(bool value,string label){
        if(label=="Local Player Highlight")return selfInput;
        if(label=="Teammate Highlight")return teamInput;
        throw new Exception(label);
    }
    string MenuText(string en,string zh){return en;}
    enum LinkState { Connected, Connecting }
    LinkState link=LinkState.Connected;
    bool hosting=true, IsClient;
    byte mySlot;
    class Peer { public int assignedSlot; public byte charIdentity; public bool remoteMetalSkin,remoteHollow; }
    class RemotePresentation { public float hurtBlinkUntil,hurtTriggeredAt; }
    Dictionary<int,bool> metalSkinLast=new Dictionary<int,bool>();
    int presentationDownedGreyFrames,presentationDownedGunHidden;
    tk2dBaseSprite BodySpriteFor(int key,GameObject ghost){return ghost.body;}
    void ApplyRemoteMetalSkin(int key,tk2dBaseSprite body,bool value){}
    void ApplyRemoteHollowPresentation(RemotePresentation state,tk2dBaseSprite body,bool hollow,bool visible){}
    void ApplyScarfVisibility(int slot,bool visible){}
    bool SetRemoteGunVisible(Peer peer,GameObject ghost,bool visible){return false;}

    static tk2dBaseSprite AddNative(PlayerController player){
        SpriteOutlineManager.AddOutlineToSprite(player.sprite,player.outlineColor,.1f,0,SpriteOutlineManager.OutlineType.NORMAL);
        return player.sprite.transform.child.sprite;
    }
    static void Flash(PlayerController player,Material m){
        player.OverrideColorOverridden=true; player.healthHaver.m_isFlashing=true;
        player.healthHaver.flashing=m; player.healthHaver.saved=m.color; m.color=Color.white;
    }
    static void EndFlash(PlayerController player,Material m){
        m.color=player.healthHaver.saved;player.OverrideColorOverridden=false;
    }
    void LocalAndRemote(){
        PlayerController player=GameManager.Instance.PrimaryPlayer=new PlayerController();
        tk2dBaseSprite native=AddNative(player);
        native.renderer.enabled=false;
        Material m=native.renderer.sharedMaterial;
        BindHighlights();
        Check(!cfgHighlightSelf.Value && cfgHighlightTeammates.Value,"old config defaults");
        tk2dBaseSprite body=new tk2dBaseSprite();
        Peer peer=new Peer{assignedSlot=1};
        RemotePresentation view=new RemotePresentation();
        foreach(int bits in new int[]{0,1,2,3,1,3}){
            selfInput=(bits&1)!=0;teamInput=(bits&2)!=0;
            int selfWrites=cfgHighlightSelf.writes+(selfInput!=cfgHighlightSelf.Value?1:0);
            int teamWrites=cfgHighlightTeammates.writes+(teamInput!=cfgHighlightTeammates.Value?1:0);
            int before=Config.saves;Panel();Panel();BindHighlights();
            Check(cfgHighlightSelf.writes==selfWrites && cfgHighlightTeammates.writes==teamWrites,"only changed switches written");
            Check(Config.saves==before+1 && cfgHighlightSelf.Value==selfInput &&
                HighlightTeammates==teamInput,"save only changes");
            TickLocalOutline(); ApplyPresentation(1,body.gameObject,peer,view,true,false,false,false);
            Check(m.color==(selfInput?SlotOutlineColor(0):player.outlineColor) && !native.renderer.enabled,"self independent");
            Check(body.renderer.enabled && (body.transform.child!=null && body.transform.child.sprite.renderer.enabled)==teamInput,"team independent");
            if(before<2) Check(body.transform.child==null,"disabled cold add");
            else Check(body.transform.child!=null,"keep warm outline when disabled");
        }
        Check(outlineCreated==1 && outlineSpritesLive==1,"reused remote outline");
        ReleaseRemoteOutline(999,"orphan",true);
        Check(outlineSpritesLive==1 && body.transform.child!=null,"orphan key is not a slot");
        for(int slot=0;slot<4;slot++){
            IsClient=slot!=0;hosting=!IsClient;mySlot=(byte)slot;TickLocalOutline();
            Check(m.color==SlotOutlineColor(slot),"native slot colour");
            tk2dBaseSprite temp=new tk2dBaseSprite();
            EnsureRemoteOutline(slot,temp,0);
            Check(temp.transform.child.sprite.renderer.sharedMaterial.color==SlotOutlineColor(slot),"remote slot colour");
            ReleaseRemoteOutline(slot,"gone",true);
            Check(temp.transform.child==null,"release");
        }
        link=LinkState.Connecting;TickLocalOutline();Check(m.color==player.outlineColor,"disconnected restore");
        link=LinkState.Connected;
        player.OverrideColorOverridden=true;
        TickLocalOutline();
        Check(m.color==SlotOutlineColor(3),"persistent non-hit override must not block client tint");
        cfgHighlightSelf.Value=false;TickLocalOutline();
        Check(m.color==player.outlineColor && player.OverrideColorOverridden,"non-hit override must not block restore");
        cfgHighlightSelf.Value=true;
        body=new tk2dBaseSprite();
        Time.unscaledTime=.11f;view.hurtBlinkUntil=.85f;
        ApplyPresentation(1,body.gameObject,peer,view,true,true,false,true);
        Renderer rim=body.transform.child.sprite.renderer;
        Check(!body.renderer.enabled && !rim.enabled,"blink hides both");
        Time.unscaledTime=.22f;ApplyPresentation(1,body.gameObject,peer,view,true,true,false,true);
        Check(body.renderer.enabled && rim.enabled,"blink recovery");
        ApplyPresentation(1,body.gameObject,peer,view,false,false,false,true);
        Check(!body.renderer.enabled && !rim.enabled,"forced hidden");
        ApplyPresentation(1,body.gameObject,peer,view,true,false,true,true);
        Check(body.renderer.enabled && rim.enabled,"downed not auto-hidden");
        Flash(player,m);TickLocalOutline();Check(m.color==Color.white,"defer first bind during flash");
        EndFlash(player,m); TickLocalOutline();
        Check(player.healthHaver.m_isFlashing && m.color==SlotOutlineColor(3),"bind before flash cooldown ends");
        cfgHighlightSelf.Value=false;TickLocalOutline();
        Check(m.color==player.outlineColor,"disable during cooldown restores immediately");
        player.healthHaver.m_isFlashing=false;cfgHighlightSelf.Value=true;TickLocalOutline();
        Flash(player,m); TickLocalOutline();cfgHighlightSelf.Value=false;TickLocalOutline();
        Check(m.color==Color.white && player.healthHaver.saved==player.outlineColor,"disable during flash");
        EndFlash(player,m);TickLocalOutline();Check(m.color==player.outlineColor,"native after flash");
        cfgHighlightSelf.Value=true;TickLocalOutline();Flash(player,m);TickLocalOutline();
        player.healthHaver.saved=player.outlineColor;EndFlash(player,m);TickLocalOutline();
        Check(m.color==SlotOutlineColor(3),"active tint recovered after flash");
        player.sprite=new tk2dBaseSprite();tk2dBaseSprite newChild=AddNative(player);
        TickLocalOutline();Material next=newChild.renderer.sharedMaterial;
        Check(m.color==player.outlineColor && next.color==SlotOutlineColor(3),"swap restore");
        player.characterIdentity=PlayableCharacters.Eevee;TickLocalOutline();
        Check(next.color==player.outlineColor,"local Eevee");
        player.characterIdentity=PlayableCharacters.Pilot;TickLocalOutline();
        Color external=new Color(.8f,.2f,.1f);
        next.color=external;TickLocalOutline();RestoreLocalOutline();
        Check(next.color==external && !next.destroyed,"foreign colour");
        next.color=player.outlineColor;TickLocalOutline();
        Material other=new Material{color=external};newChild.renderer.sharedMaterial=other;
        TickLocalOutline(); RestoreLocalOutline();
        Check(other.color==external && !other.destroyed,"foreign local material");
        rim.sharedMaterial=other;rim.enabled=true;SetRemoteOutlineVisible(1,false);ReleaseRemoteOutline(1,"changed",true);
        Check(rim.enabled && !other.destroyed && body.transform.child!=null,"foreign remote material");
        int adds=SpriteOutlineManager.adds;
        EnsureRemoteOutline(1,body,0);SetRemoteOutlineVisible(1,false);
        Check(SpriteOutlineManager.adds==adds && rim.enabled,"no destructive add");
        ReleaseRemoteOutline(1,"foreign",true);
        tk2dBaseSprite missing=new tk2dBaseSprite(), eevee=new tk2dBaseSprite();
        SpriteOutlineManager.unavailable=true;
        for(int i=0;i<100;i++){
            EnsureRemoteOutline(1,missing,0); EnsureRemoteOutline(2,eevee,(byte)PlayableCharacters.Eevee);
        }
        SpriteOutlineManager.unavailable=false;
        Check(SpriteOutlineManager.adds==adds+1 && OutlineCounter("outlineEeveeSkipped")==1 && OutlineCounter("outlineUnavailable")==1,"negative caching");
        player.sprite=new tk2dBaseSprite();
        for(int i=0;i<100;i++)TickLocalOutline();
        Check(player.sprite.transform.finds==1,"local missing cached");
        Material replacement=AddNative(player).renderer.sharedMaterial;
        TickLocalOutline();Check(replacement.color==SlotOutlineColor(3),"late native child");
        RestoreLocalOutline();Check(replacement.color==player.outlineColor,"teardown");
    }
    long WarmOutline(){
        PlayerController player=GameManager.Instance.PrimaryPlayer=new PlayerController();
        Material native=AddNative(player).renderer.sharedMaterial;
        player.OverrideColorOverridden=true;
        BindHighlights(); cfgHighlightSelf.Value=true;cfgHighlightTeammates.Value=true;
        tk2dBaseSprite normal=new tk2dBaseSprite(),eevee=new tk2dBaseSprite(),missing=new tk2dBaseSprite();
        Peer peer=new Peer{assignedSlot=1};
        RemotePresentation view=new RemotePresentation();
        SpriteOutlineManager.unavailable=true;EnsureRemoteOutline(3,missing,0);SpriteOutlineManager.unavailable=false;
        long start=0;
        for(int i=0;i<22000;i++){
            if(i==2000)start=GC.GetAllocatedBytesForCurrentThread();
            TickLocalOutline();
            ApplyPresentation(1,normal.gameObject,peer,view,(i&1)==0,false,false,false);
            EnsureRemoteOutline(2,eevee,(byte)PlayableCharacters.Eevee);
            EnsureRemoteOutline(3,missing,0);
            cfgHighlightTeammates.Value=false; EnsureRemoteOutline(0,normal,0);cfgHighlightTeammates.Value=true;
        }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(native.writes==1 && outlineCreated==1 && OutlineCounter("outlineEeveeSkipped")==1 && OutlineCounter("outlineUnavailable")==1,"warm path not bypassed");
        return bytes;
    }
    static void VerifyOutlineProbe(){
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        const System.Reflection.BindingFlags hidden=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
        foreach(string name in new string[]{"outlineCreated","outlineSpritesLive","outlineCpuMs","outlineCpuCount","outlineCpuCursor","outlineFrames","outlineColdFrames"})
            Check(typeof(EtgMultiplayerPlugin).GetProperty(name,hidden).GetValue(a,null)!=null,"probe: "+name);
        for(int i=0;i<513;i++) a.RecordOutlineCpu(i==512?.3f:.1f,true);
        a.RecordOutlineCpu(5f,false);
        Check(a.outlineFrames==514 && a.outlineColdFrames==1 && a.outlineCpuCount==512 && a.outlineCpuCursor==1,"warm wrap / cold excluded");
        Check(a.outlineCpuMs.Length==512 && a.outlineCpuMs[0]==.3f && a.outlineCpuMs[1]==.1f && b.outlineFrames==0 && b.outlineCpuMs!=a.outlineCpuMs,"ring order and independent owner");
        string diag=(string)typeof(EtgMultiplayerPlugin).GetMethod("DescribeOutlines",hidden).Invoke(a,null);
        Check(diag.Contains("cpu=warm512:514:over1<=p95budget:overAll2<=5pct:cold1"),"diagnostic reflection");
    }
    public static string Run(){
        VerifyOutlineProbe();
        Check(BirthGroupPolicyTests.Main(new string[0])==0,"birth policy");
        new EtgMultiplayerPlugin().ComponentCache();
        new EtgMultiplayerPlugin().BirthAndCommit();
        new EtgMultiplayerPlugin().Terminals();
        new EtgMultiplayerPlugin().LocalAndRemote();
        long batch=new EtgMultiplayerPlugin().WarmBatch();
        long highlight=new EtgMultiplayerPlugin().WarmOutline();
        Check(batch==0,"batch allocated "+batch);
        Check(highlight==0,"outline allocated "+highlight);
        return "M6_PERF_OUTLINE PASS checks="+checks+" batchBytes/2000x120="+batch+" outlineBytes/20000="+highlight+
            " C#5 CoreCLR fixture, transport/native/UnityProfiler=false";
    }
} }
'@
) -join [Environment]::NewLine
$code += [Environment]::NewLine + (@(
    'namespace EtgMultiplayer {'
    'using NamePort = EtgMultiplayer.EtgMultiplayerPlugin.PlayerNamePort;'
    'using BirthHost = EtgMultiplayer.EtgMultiplayerPlugin.ProjectileBirthHost;'
    'using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile;'
    'using BirthBatchMember = EtgMultiplayer.EtgMultiplayerPlugin.BirthBatchMember;'
    'using EtgMultiplayerProjectilesState = EtgMultiplayer.EtgMultiplayerPlugin.State;'
    'using ShotRecordLayout = EtgMultiplayer.EtgMultiplayerPlugin.ShotRecordLayout;'
    'internal static class PlayerNamePresentation {'
    Slice $names PlayerNamePresentation 'State NoticeClickBlockClockCore TickLocalOutline'
    '} internal static class ProjectileSnapshotRouter {'
    Slice $route ProjectileSnapshotRouter 'ProjectileHeaderSize ProjectileRecordSize ChunkScratch WriteRecord'
    '} internal static class ProjectileBirthGroupFlow {'
    Slice $birth ProjectileBirthGroupFlow 'BirthGroupTraceRecord CaptureBirthGroupMember FlushBirthGroupBatch CommitBirthGroupBatch ReleaseBirthGroupMember ClearBirthGroupState'
    'private static void CommitPreparedGroupMember(BirthHost host,NetworkProjectile s,float now){host.Commit(s,now);}
     private static void AbandonPreparedProjectile(BirthHost host,NetworkProjectile s,bool destroy){host.Abandon(s,destroy);}
    } }'
) -join [Environment]::NewLine)
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+','/warn:0'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
