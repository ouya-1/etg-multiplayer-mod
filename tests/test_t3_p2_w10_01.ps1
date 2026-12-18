#requires -Version 7.0
# #2737. Real receipt owner and source slices; native movement and transport are test doubles.
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path $PSScriptRoot) 'src'
$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Collections','System.Collections.Immutable','System.Linq')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class Receipt2737Audit {
    const string type = "GunSoulOnlineWorldReceiptCore", plugin = "EtgMultiplayerPlugin";
    const string path = "Gameplay/Combat/EtgMultiplayerGunSoulWorld.cs", flowPath = "Gameplay/Combat/EtgMultiplayerGunSoulWorldRecovery.cs";
    static readonly string[] names = {"gunSoulWorldOnlineResultApplied","gunSoulWorldOnlineStartSequence"};
    static readonly string[] needed = {"GunSoulResetOwnershipCore.BeginGunSoulWorldRecovery",
        "GunSoulWorldReplayProgressCore.CompleteRecovery","GunSoulWorldReplayProgressCore.BeginClientRecovery",
        "GunSoulWorldRecoveryState.CompleteRecovery","GunSoulWorldRecoveryState.BeginClientRecovery",
        "DeferredTeleporterJournalPositionCore.Cancel",
        "EtgMultiplayerPlugin.PublishClientJournalInstallation","EtgMultiplayerPlugin.TickGunSoulOnlineRecovery",
        "EtgMultiplayerPlugin.TickClientRecovery","GunSoulResetOwnershipCore.HandleGunSoulAck","GunSoulWorldRecoveryFlow.TickOnline"};
    static readonly Dictionary<string,MethodDeclarationSyntax> methods = new Dictionary<string,MethodDeclarationSyntax>();
    public static string Core, Owner, Flow, Port;
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t=>t.Text)); }
    static void Need(bool ok,string why) { if(!ok) throw new Exception(why); }
    static string Name(MemberDeclarationSyntax m) {
        if(m is TypeDeclarationSyntax)return ((TypeDeclarationSyntax)m).Identifier.ValueText;
        if(m is ConstructorDeclarationSyntax)return ((ConstructorDeclarationSyntax)m).Identifier.ValueText;
        if(m is MethodDeclarationSyntax)return ((MethodDeclarationSyntax)m).Identifier.ValueText;
        if(m is PropertyDeclarationSyntax)return ((PropertyDeclarationSyntax)m).Identifier.ValueText;
        if(m is FieldDeclarationSyntax)return ((FieldDeclarationSyntax)m).Declaration.Variables.First().Identifier.ValueText;
        return null;
    }
    static string Project(TypeDeclarationSyntax c,params string[] names) {
        var picked=c.Members.Where(m=>names.Contains(Name(m))).ToArray();
        Need(names.All(n=>picked.Any(m=>Name(m)==n)),"missing production member in "+Name(c));
        return c.WithMembers(SyntaxFactory.List(picked)).ToString();
    }
    public static void Scan(string file,string source) {
        var root=CSharpSyntaxTree.ParseText(source,new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
        foreach(var tr in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!names.Any(n=>tr.ToString().Contains(n)),"uninspected conditional "+file);
        foreach(var c in root.DescendantNodes().OfType<TypeDeclarationSyntax>()) {
            if(c.Identifier.ValueText=="GunSoulWorldRecoveryFlow") {
                var ns=c.Parent as NamespaceDeclarationSyntax;
                Need(file==flowPath && Flow==null && ns!=null && ns.Parent is CompilationUnitSyntax && ns.Name.ToString()=="EtgMultiplayer" &&
                    c is ClassDeclarationSyntax && c.Modifiers.ToString()=="internal static","wrong standalone recovery flow");
                Flow=Project(c,"GunSoulWorldRecoveryBits","GunSoulWorldRecoveryWrite","Acknowledgement","TickOnline");
            }
            if(c.Identifier.ValueText=="GunSoulWorldRecoveryPort") {
                Need(file==path && Port==null && c is StructDeclarationSyntax && c.Modifiers.ToString()=="internal" &&
                    c.Parent is ClassDeclarationSyntax && Name((ClassDeclarationSyntax)c.Parent)==plugin,"wrong recovery port");
                Port=Project(c,"owner","GunSoulWorldRecoveryPort","State","PacketMagic","Revision","RequestAt","Results","HistoryApplied",
                    "NeedsClientRecovery","WorldReady","Send","CanTickOnline","Protect","TickOnlineWorld","AcceptsResult","IsOwnResult",
                    "CommitResult","MarkResultApplied","RevivePlayer","MovePlayer");
            }
            bool own=c.Identifier.ValueText==type && file==path;
            if(c.Identifier.ValueText==type) {
                Need(own && Core==null && c.Parent is ClassDeclarationSyntax && ((ClassDeclarationSyntax)c.Parent).Identifier.ValueText==plugin && c.Modifiers.ToString()=="private sealed","wrong core");
                Core=c.ToString();
                var fields=c.Members.OfType<FieldDeclarationSyntax>().Select(Flat).OrderBy(x=>x).ToArray();
                Need(fields.SequenceEqual(new[]{"privatebool"+names[0]+";","privateuint"+names[1]+";"}),"unexpected/shared/public storage");
                foreach(var member in c.Members) {
                    var m=member as MethodDeclarationSyntax; var p=member as PropertyDeclarationSyntax;
                    Need(member is FieldDeclarationSyntax || m!=null && new[]{"bool","void"}.Contains(m.ReturnType.ToString()) && !m.ParameterList.Parameters.Any(a=>a.Modifiers.Any())
                        || p!=null && Flat(p)=="internalboolResultApplied{get{return"+names[0]+";}}","mutable or unexpected API");
                }
            }
            foreach(var f in c.Members.OfType<FieldDeclarationSyntax>()) foreach(var v in f.Declaration.Variables) {
                Need(!names.Contains(v.Identifier.ValueText)||own,"external field declaration "+file);
                if(v.Identifier.ValueText=="gunSoulOnlineReceipt"){
                    Need(file==path && c.Identifier.ValueText==plugin && Owner==null && Flat(f)=="privatereadonly"+type+"gunSoulOnlineReceipt=new"+type+"();","shared owner");
                    Owner=f.ToString();
                }
            }
            foreach(var m in c.Members.OfType<MethodDeclarationSyntax>()){
                string key=c.Identifier.ValueText+"."+m.Identifier.ValueText;
                if(needed.Contains(key))methods.Add(key,m);
            }
        }
        foreach(var id in root.DescendantNodes().OfType<IdentifierNameSyntax>().Where(i=>names.Contains(i.Identifier.ValueText))) {
            SyntaxNode node=id;
            var ma=id.Parent as MemberAccessExpressionSyntax;
            if(ma!=null && ma.Name==id)node=ma;
            while(node.Parent is ParenthesizedExpressionSyntax)node=node.Parent;
            var a=node.Parent as ArgumentSyntax;
            Need(!(a!=null && a.RefKindKeyword.RawKind!=0) && !(node.Parent is RefExpressionSyntax) && !node.Parent.IsKind(SyntaxKind.AddressOfExpression),"byref escape "+file);
            var nearest=id.Ancestors().OfType<TypeDeclarationSyntax>().First();
            // With no compatibility readers required, even external reads of storage are forbidden.
            Need(file==path && nearest.Identifier.ValueText==type,"external storage reference "+file);
        }
    }
    public static string Method(string key) { return methods[key].ToString(); }
    public static string Span(string key,string first,string last) {
        foreach(var b in methods[key].Body.DescendantNodesAndSelf().OfType<BlockSyntax>()){
            var s=b.Statements.ToArray(); int i=Array.FindIndex(s,x=>Flat(x).StartsWith(first,StringComparison.Ordinal));
            if(i<0)continue;
            int j=Array.FindIndex(s,i,x=>Flat(x).StartsWith(last,StringComparison.Ordinal));
            if(j>=i)return string.Join("\n",s.Skip(i).Take(j-i+1).Select(x=>x.ToString()));
        }
        throw new Exception("production statements not in order: "+key+" "+first+".."+last);
    }
    public static void Finish() {
        Need(Core!=null && Owner!=null && Flow!=null && Port!=null && methods.Count==needed.Length,"missing production input");
        string complete=Flat(methods["GunSoulWorldReplayProgressCore.CompleteRecovery"]);
        Need(complete.Contains("gunSoulWorldRecovering=false;gunSoulWorldRecoveryReady=false;"),"progress completion order");
        string finish=Flat(methods["GunSoulWorldRecoveryState.CompleteRecovery"]);
        Need(finish.Contains("progress.CompleteRecovery();plugin.gunSoulOnlineReceipt.CompleteRecovery();gunSoulOnlineRevivalFailed=false;"),"completion order");
        string ack=Flat(methods["GunSoulResetOwnershipCore.HandleGunSoulAck"]);
        Need(ack.Contains("packet[5]==3&&plugin.gunSoulOnlineReceipt.ResultApplied&&plugin.gunSoulWorldRecoveryReady"),"applied ack gate");
        Need(Flat(methods["EtgMultiplayerPlugin.TickGunSoulOnlineRecovery"].Body)=="{GunSoulWorldRecoveryFlow.TickOnline(newGunSoulWorldRecoveryPort(this));}","online forwarder");
        string online=Flat(methods["GunSoulWorldRecoveryFlow.TickOnline"]);
        Need(online.Contains("port.CommitResult(latest);}port.MarkResultApplied();if(sendDue)port.Send(Acknowledgement(3,0,port.HistoryApplied));"),"online commit/apply/send order");
    }
}
'@
foreach($f in $files) {
    [Receipt2737Audit]::Scan([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/'),[IO.File]::ReadAllText($f.FullName))
}
[Receipt2737Audit]::Finish()
$neg = 0
foreach($case in @(
    @('x.gunSoulWorldOnlineResultApplied=true;', 'external storage reference'),
    @('++(x.gunSoulWorldOnlineStartSequence);', 'external storage reference'),
    @('F(ref (x.gunSoulWorldOnlineStartSequence));', 'byref escape'),
    @('F(out x.gunSoulWorldOnlineResultApplied);', 'byref escape'))) {
    try { [Receipt2737Audit]::Scan('synthetic.cs',('class Rogue { void M(){'+$case[0]+'} }')) }
    catch { if(!$_.Exception.ToString().Contains($case[1])) { throw }; $neg++ }
}
if($neg -ne 4){throw 'negative control accepted'}
$parts=@{
    FLOW=[Receipt2737Audit]::Flow
    PORT=[Receipt2737Audit]::Port
    ENTRY=[Receipt2737Audit]::Method('EtgMultiplayerPlugin.TickGunSoulOnlineRecovery')
    CORE=[Receipt2737Audit]::Core
    OWNER=[Receipt2737Audit]::Owner
    BEGIN=[Receipt2737Audit]::Span('GunSoulResetOwnershipCore.BeginGunSoulWorldRecovery','if(!plugin.gunSoulWorldProgress.BeginClientRecovery','plugin.gunSoulWorldState.gunSoulOnlineRevival=null;')
    JOURNAL=[Receipt2737Audit]::Span('EtgMultiplayerPlugin.PublishClientJournalInstallation','RestoreGunSoulPersonalSequence(','QueueGunSoulRecoveryWorld(')
    RECONNECT=[Receipt2737Audit]::Span('EtgMultiplayerPlugin.TickClientRecovery','GunSoulRecoverysavedGunSoul=','if(latestWorldResult!=null)')
    PROGRESSBEGIN=[Receipt2737Audit]::Method('GunSoulWorldReplayProgressCore.BeginClientRecovery')
    TELEPORTCANCEL=[Receipt2737Audit]::Method('DeferredTeleporterJournalPositionCore.Cancel')
    PROGRESSCOMPLETE=[Receipt2737Audit]::Method('GunSoulWorldReplayProgressCore.CompleteRecovery')
    OWNERBEGIN=[Receipt2737Audit]::Method('GunSoulWorldRecoveryState.BeginClientRecovery')
    COMPLETE=[Receipt2737Audit]::Method('GunSoulWorldRecoveryState.CompleteRecovery')
}
$model=@'
using System;
using System.Collections.Generic;
using System.Reflection;

namespace EtgMultiplayer {
using GunSoulWorldRecoveryPort = EtgMultiplayer.EtgMultiplayerPlugin.GunSoulWorldRecoveryPort;
internal static class GunSoulResetWire {
    public const byte AckMessage=0xE9;
    internal class Frame {public uint sequence; public byte members; public Guid participant; public int deaths,cellX,cellY;}
}
struct Vector3 {
    public static Vector3 zero; public Vector3(float a,float b,float c){}
    public object GetAbsoluteRoom(){return null;}
}
class Transform {public Vector3 position;}
class Health {public int CursedMaximum;public float Armor;public float GetCurrentHealth(){return 3f;}public float GetMaxHealth(){return 6f;}}
class PlayerController {
    public Transform transform=new Transform(); public Health healthHaver=new Health();public bool IsDarkSoulsHollow,IsFalling;
    public int GetInstanceID(){return 1;}public void Reinitialize(){}public void ForceChangeRoom(object room){}
}
class Camera {public void ForceToPlayerPosition(PlayerController p){}}
class GameManager {
    public static GameManager Instance=new GameManager(); public static bool HasInstance {get{return Instance!=null;}}
    public PlayerController PrimaryPlayer=new PlayerController();public Camera MainCameraController=new Camera();public bool IsLoadingLevel;
}
class Pixelator {public static Pixelator Instance=new Pixelator();public void FadeToBlack(float t,bool b){}}
static class Time {public static float unscaledTime;}
__FLOW__
public class EtgMultiplayerPlugin {
__CORE__
__OWNER__
__PORT__
__ENTRY__
    class Progress {
        bool recovering,ready;
        public Action<string> trace;
        public bool gunSoulWorldRecovering { get{return recovering;} set{recovering=value;if(trace!=null)trace("recovering");} }
        public bool gunSoulWorldRecoveryReady { get{return ready;} set{ready=value;if(trace!=null)trace("ready");} }
        public uint PersonalSequence,HistoryApplied=24;
        __PROGRESSBEGIN__
        __PROGRESSCOMPLETE__
    }
    class GunSoulWorldRecoveryState {
        public readonly Progress progress=new Progress();
        public uint HistoryApplied {get{return progress.HistoryApplied;}}
        public uint PersonalSequence {get{return progress.PersonalSequence;}}
        __OWNERBEGIN__
        __COMPLETE__
        public object gunSoulWorldPendingLive,gunSoulWorldEnd;
        public GunSoulRecovery gunSoulOnlineRevival;
        public float gunSoulWorldRequestAt;
        public Action afterReceiptClear;
        bool revivalFailed;
        public bool gunSoulOnlineRevivalFailed {get{return revivalFailed;}set {revivalFailed=value;if(afterReceiptClear!=null)afterReceiptClear();} }
    }
    class GunSoulRecovery {public uint personalSequence;public bool waiting,hollow;public int pendingCursedMaximum,cursedMaximum;}
    class Vitals {public int deaths;public float health,maximum,armor;public byte flags;public uint sequence;}
    class Journal {public int floor; public uint? gunSoulWorldSequence;public GunSoulRecovery gunSoul;public Vitals vitals=new Vitals();}
    class Restore {public Journal snapshot; public object player;}
    const uint Magic=0x12233445; const byte ProtocolRevision=255;
    bool IsClient=true,localDowned,canPrepare=true;
    byte mySlot=2; int myFloor=1,manualPeer=5,sends,queues,personalRevivals;
    bool sessionStarted=true,clientRecoveryRequired,clientHostResumeRequired,replayReady=true,coopSavedPreventDamage;
    int localGunSoulCursedMaximum,coopProtectedPlayerId; uint drillRoomAppliedSequence=1;
    PlayerController coopProtectedPlayer; object currentFloorDescriptor;
    bool gunSoulWorldRecovering {get{return gunSoulWorldState.progress.gunSoulWorldRecovering;}}
    bool gunSoulWorldRecoveryReady {get{return gunSoulWorldState.progress.gunSoulWorldRecoveryReady;}}
    uint? GunSoulWorldRecoveryTopologyCut {get{return 1u;}}
    static bool NativeFloorReady(object ignored){return true;}
    void TickGunSoulWorldRecovery(bool floor,bool topology){gunSoulWorldState.progress.gunSoulWorldRecoveryReady=floor&&topology&&replayReady;}
    class RevivalBoundaries {
        public bool failed; public void ClearGunSoulWait(){} public void RequestImmediateReport(){}
        public void InheritCoopProtection(bool saved){} public void ClearIdentity(){} public void ClearLocalWait(){} public void RevokeEligibility(){}
    }
    RevivalBoundaries gunSoulRecoveryRevival;
    readonly RevivalBoundaries localRecoveryVitals=new RevivalBoundaries(),clientRecoveryProgress=new RevivalBoundaries(),
        coopProtection=new RevivalBoundaries(),teamCloneWaitSlot=new RevivalBoundaries(),heroSacrificeFlow=new RevivalBoundaries();
    void ProtectForRecovery(){} void SetLocalDowned(bool value){localDowned=value;}
    void ReleaseGhostCorpse(byte slot){} void BeginLocalRecovery(){personalRevivals++;}
    uint clientGunSoulRecoverySequence,expectedWatermarkDuringPersonalRestore;
    readonly Guid participantId=Guid.NewGuid();
    readonly Vitals localVitals=new Vitals();
    GunSoulWorldRecoveryState gunSoulWorldProgress {get{return gunSoulWorldState;}}
    readonly GunSoulWorldRecoveryState gunSoulWorldState=new GunSoulWorldRecoveryState();
    readonly Journal pendingClientJournal=new Journal();
    readonly List<GunSoulResetWire.Frame> gunSoulRecoveryResults=new List<GunSoulResetWire.Frame>();
    uint Watermark {get{return (uint)typeof(GunSoulOnlineWorldReceiptCore).GetField("gunSoulWorldOnlineStartSequence",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(gunSoulOnlineReceipt);}}
    bool Applied {get{return gunSoulOnlineReceipt.ResultApplied;}}
    void ApplyCoopDowningNative(PlayerController p,object unused){}
    void SendWorldPacket(byte[] bytes,int peer){
        Check(peer==manualPeer && Applied && bytes.Length==12 && BitConverter.ToUInt32(bytes,0)==Magic && bytes[4]==GunSoulResetWire.AckMessage && bytes[5]==3 && bytes[6]==128 && bytes[7]==ProtocolRevision && BitConverter.ToUInt32(bytes,8)==24,"receipt after application");sends++;
    }
    void Begin(uint gunSoulCompletedSequence){var plugin=this;__BEGIN__}
    void RestoreGunSoulPersonalSequence(uint s){Check(Watermark==expectedWatermarkDuringPersonalRestore,"personal restored before world");gunSoulWorldState.progress.PersonalSequence=s;}
    void QueueGunSoulRecoveryWorld(GunSoulRecovery g,int floor,object player){
        Check(gunSoulWorldProgress.PersonalSequence==(g==null?0u:g.personalSequence) && Watermark==(pendingClientJournal.gunSoulWorldSequence??0u),"queue sees both restored sequences");queues++;
    }
    void JournalLoad(uint? world,uint? personal){
        expectedWatermarkDuringPersonalRestore=Watermark;
        pendingClientJournal.gunSoulWorldSequence=world;
        pendingClientJournal.gunSoul=personal.HasValue?new GunSoulRecovery{personalSequence=personal.Value}:null;
        var restore=new Restore{snapshot=pendingClientJournal};__JOURNAL__
    }
    void Online(){TickGunSoulOnlineRecovery();}
    bool PrepareGunSoulRecoveryRevival(GunSoulRecovery saved,int deaths,int floor,uint requested,Vector3 position,out uint chosen){chosen=requested;return canPrepare;}
    class DeferredTeleporterJournalPositionCore {
        object pendingTeleporterJournalPosition=new object();
        public bool Pending {get{return pendingTeleporterJournalPosition!=null;}}
        __TELEPORTCANCEL__
    }
    readonly DeferredTeleporterJournalPositionCore deferredTeleporterPosition=new DeferredTeleporterJournalPositionCore();
    void Reconnect(){__RECONNECT__}
    void Add(uint seq,byte members){gunSoulRecoveryResults.Add(new GunSoulResetWire.Frame{sequence=seq,members=members});}
    static int checks;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    public static int Run(){
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        Check(!a.Applied && a.Watermark==0 && !b.Applied && b.Watermark==0,"initial owners");
        a.Begin(12);Check(a.Watermark==12 && !a.Applied && a.gunSoulWorldState.progress.gunSoulWorldRecovering,"start at completed");
        a.Begin(99);Check(a.Watermark==12,"repeat begin ignored");
        a.gunSoulWorldState.gunSoulWorldRequestAt=2f;Time.unscaledTime=1.99f;
        a.Add(11,4);a.Add(12,4);a.Add(99,2);a.Online();
        Check(a.Watermark==12 && a.Applied && a.sends==0,"stale/equal/wrong seat: no advance, applied, not yet due");
        a.Add(16,4);a.Add(14,4);a.Add(18,6);a.Add(17,4);a.Online();
        Check(a.Watermark==18 && a.Applied && a.sends==0,"newest eligible including multiseat only");
        Time.unscaledTime=2f;a.Online();Check(a.sends==1 && a.Watermark==18,"due exactly/no new result");
        a.gunSoulWorldState.progress.gunSoulWorldRecoveryReady=true;
        var order=new List<string>();
        a.gunSoulWorldState.progress.trace=delegate(string field){
            order.Add(field);Check(a.Applied && a.Watermark==18,"still applied during progress clears");
        };
        a.gunSoulWorldState.afterReceiptClear=delegate{
            Check(string.Join(",",order)=="recovering,ready" && !a.gunSoulWorldState.progress.gunSoulWorldRecovering && !a.gunSoulWorldState.progress.gunSoulWorldRecoveryReady && !a.Applied && a.Watermark==18,"first cleanup after receipt clear");
        };
        a.gunSoulWorldProgress.CompleteRecovery(a);
        Check(!a.Applied && !a.gunSoulWorldState.progress.gunSoulWorldRecovering && !a.gunSoulWorldState.progress.gunSoulWorldRecoveryReady && a.Watermark==18,"finish preserves watermark");
        a.JournalLoad(5,3);Check(a.Watermark==5 && !a.Applied && a.queues==1,"snapshot can restore earlier watermark");
        a.pendingClientJournal.floor=2;a.Reconnect();Check(a.Watermark==5,"foreign floor");
        a.pendingClientJournal.floor=1;a.JournalLoad(null,null);a.Reconnect();Check(a.Watermark==0 && a.queues==2,"no snapshot means zero; do not select world result");
        a.JournalLoad(18,6);a.Reconnect();Check(a.Watermark==18 && !a.Applied,"reconnect stale/equal and wrong slot");
        a.Add(22,4);a.Add(23,2);a.Add(21,4);a.canPrepare=false;a.Reconnect();Check(a.Watermark==18,"prepare rejected before commit");
        Check(a.deferredTeleporterPosition.Pending,"rejected restore keeps deferred position");
        a.canPrepare=true;a.Reconnect();Check(a.Watermark==22 && !a.Applied && a.sends==1,"reconnect commits latest only, never sets online flag or sends online receipt");
        Check(!a.deferredTeleporterPosition.Pending,"relocating to world result cancels deferred position");
        Check(!b.Applied && b.Watermark==0,"other instance untouched");
        b.Begin(uint.MaxValue);b.Add(0,4);b.Add(uint.MaxValue,4);b.Online();
        Check(b.Watermark==uint.MaxValue && b.Applied && !a.Applied && a.Watermark==22,"unsigned strict comparison and independent flags");
        b.JournalLoad(4,2);Check(b.Applied && b.Watermark==4,"journal does not clear applied");
        var c=new EtgMultiplayerPlugin();c.Begin(10);c.Add(31,4);c.replayReady=false;c.Online();
        Check(!c.Applied && c.Watermark==10 && c.sends==0,"unready replay cannot claim or ACK");
        c.replayReady=true;c.canPrepare=false;
        c.gunSoulRecoveryResults.Add(new GunSoulResetWire.Frame{sequence=32,members=4,participant=c.participantId});
        c.Online();Check(!c.Applied && c.Watermark==10 && c.sends==0 && c.personalRevivals==0,"rejected own revival cannot commit or ACK");
        c.canPrepare=true;c.Online();
        Check(c.Applied && c.Watermark==32 && c.sends==1 && c.personalRevivals==1,"successful own revival commits before ACK");
        return checks;
    }
}
}
'@
foreach($entry in $parts.GetEnumerator()){$model=$model.Replace(('__'+$entry.Key+'__'),$entry.Value)}
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649,0414'
$count=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Host "PASS T3-P2-W10-01 #2737 srcFiles=$($files.Count) privateFields=2 pluginOwners=1 externalWrites=0 refOut=0 mutableEscapes=0 negatives=$neg/4 runtimeChecks=$count CSharp=5 inMemory=true"
