#requires -Version 7
# T3-P2-W6-01 / #2690. In-memory only; no game or Unity assemblies.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$libs = 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class FloorFollowAudit
{
    static readonly string[] N = "localSessionLeftNatively hostSeed sessionSeedCache lastFollowedFloor pendingStartSeen startLoadTimer followLoadTimer".Split(' ');
    static readonly string[] Q = "LeftNatively HostSeed ReceivedSeed FollowedFloor StartPending StartDelay FollowDelay".Split(' ');
    static readonly string[] T = "bool int int int bool float float".Split(' ');
    const string C = "SessionFloorFollowStateCore";
    static SyntaxTree checkpoint, codec;
    public static int Fields, Facades, Owners, Cores, ReaderFiles, DtoWrites, CodecWrites, CodecPorts, DtoBridges, FoyerCancels;
    public static SyntaxNode Parse(string s) { return CSharpSyntaxTree.ParseText(s,new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot(); }
    public static void SetCheckpoint(string s, string c) { checkpoint = Parse(s).SyntaxTree; codec = Parse(c).SyntaxTree; }
    public static int Check(SyntaxNode root, bool coreFile, bool modFile, bool writerFile, bool foyerFile = false)
    {
        int bad = 0; bool reads = false;
        SemanticModel model = null;
        foreach (var n in root.DescendantNodes()) {
            var c = n as ClassDeclarationSyntax;
            if (c != null && c.Identifier.ValueText == C) {
                Cores++;
                if (!coreFile || !c.Modifiers.Any(SyntaxKind.SealedKeyword)) bad++;
                foreach (var m in c.Members.OfType<MethodDeclarationSyntax>())
                    if (m.ReturnType.ToString() != "void" || m.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                        m.ParameterList.Parameters.Any(p => !T.Contains(p.Type.ToString()) || p.Modifiers.Any())) bad++;
                foreach (var p in c.Members.OfType<PropertyDeclarationSyntax>())
                    if (!Q.Contains(p.Identifier.ValueText) || p.Type.ToString()!=T[Array.IndexOf(Q,p.Identifier.ValueText)] ||
                        p.AccessorList == null || p.AccessorList.Accessors.Count != 1 || !p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)) bad++;
            }
            var f = n as FieldDeclarationSyntax;
            if (f != null) foreach (var v in f.Declaration.Variables) {
                string name = v.Identifier.ValueText; var owner = f.Parent as TypeDeclarationSyntax;
                if (owner == null) continue;
                if (coreFile && owner.Identifier.ValueText == C) {
                    var i = Array.IndexOf(N,name);
                    if (i < 0 || T[i] != f.Declaration.Type.ToString() || !f.Modifiers.Any(SyntaxKind.PrivateKeyword) || f.Modifiers.Any(SyntaxKind.StaticKeyword)) bad++;
                    else Fields++;
                } else if (N.Contains(name) && !(name == "hostSeed" && owner.Identifier.ValueText == "HostCheckpoint" && owner.Parent is ClassDeclarationSyntax &&
                    ((ClassDeclarationSyntax)owner.Parent).Identifier.ValueText == "EtgMultiplayerPlugin")) bad++;
                if (f.Declaration.Type.ToString() == C) {
                    if (!modFile || owner.Identifier.ValueText != "EtgMultiplayerPlugin" || name != "sessionFloorFollow" || v.Initializer == null ||
                        v.Initializer.Value.ToString() != "new SessionFloorFollowStateCore()" || f.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                        !f.Modifiers.Any(SyntaxKind.PrivateKeyword) || !f.Modifiers.Any(SyntaxKind.ReadOnlyKeyword)) bad++;
                    else Owners++;
                }
            }
            var prop = n as PropertyDeclarationSyntax;
            if (prop != null && N.Contains(prop.Identifier.ValueText)) {
                var i = Array.IndexOf(N,prop.Identifier.ValueText);
                var propertyOwner = prop.Parent as TypeDeclarationSyntax;
                var ownerParent = propertyOwner == null ? null : propertyOwner.Parent as TypeDeclarationSyntax;
                var ownerNamespace = ownerParent == null ? null : ownerParent.Parent as NamespaceDeclarationSyntax;
                if (prop.Identifier.ValueText == "hostSeed" && ownerNamespace != null && ownerNamespace.Name.ToString() == "EtgMultiplayer") {
                    if (propertyOwner is InterfaceDeclarationSyntax && propertyOwner.Identifier.ValueText == "IHost" &&
                        ownerParent.Identifier.ValueText == "HostCheckpointCodecAndState" && prop.ToString() == "int hostSeed { get; set; }") {
                        CodecPorts++; continue;
                    }
                    if (propertyOwner.Identifier.ValueText == "HostCheckpoint" && ownerParent.Identifier.ValueText == "EtgMultiplayerPlugin" &&
                        prop.ToString() == "int EtgMultiplayer.HostCheckpointCodecAndState.IHost.hostSeed { get { return hostSeed; } set { hostSeed = value; } }") {
                        DtoBridges++; continue;
                    }
                }
                if (!modFile || !(prop.Parent is ClassDeclarationSyntax) || ((ClassDeclarationSyntax)prop.Parent).Identifier.ValueText != "EtgMultiplayerPlugin" ||
                    prop.Type.ToString() != T[i] || prop.AccessorList == null || prop.AccessorList.Accessors.Count != 1 ||
                    !prop.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration) ||
                    prop.AccessorList.Accessors[0].Body.Statements.Single().ToString() != "return sessionFloorFollow." + Q[i] + ";") bad++;
                else Facades++;
            }
            var id = n as IdentifierNameSyntax;
            if (id == null) continue;
            if (id.Identifier.ValueText == "sessionFloorFollow" && !writerFile && !modFile) {
                var access = id.Parent as MemberAccessExpressionSyntax;
                var call = access == null ? null : access.Parent as InvocationExpressionSyntax;
                if (foyerFile && call != null && call.ToString() == "sessionFloorFollow.CancelPendingLoads()") FoyerCancels++;
                else bad++;
            }
            if (!N.Contains(id.Identifier.ValueText)) continue;
            SyntaxNode e = id;
            var a = id.Parent as MemberAccessExpressionSyntax;
            if (a != null && a.Name == id) e = a;
            while (e.Parent is ParenthesizedExpressionSyntax) e = e.Parent;
            var arg = e.Parent as ArgumentSyntax;
            var assign = e.Parent as AssignmentExpressionSyntax;
            bool escape = (arg != null && arg.RefKindKeyword.RawKind != 0) || e.Parent is RefExpressionSyntax;
            bool write = (assign != null && assign.Left == e) || e.Parent is PostfixUnaryExpressionSyntax ||
                e.Parent.IsKind(SyntaxKind.PreIncrementExpression) || e.Parent.IsKind(SyntaxKind.PreDecrementExpression);
            if (coreFile && id.Ancestors().OfType<TypeDeclarationSyntax>().First().Identifier.ValueText == C) {
                if (escape) bad++;
                continue;
            }
            if (!write && !escape) { if (!writerFile && !modFile) reads=true; continue; }
            // A save DTO named HostCheckpoint has an unrelated hostSeed; exempt only its bound field.
            if (id.Identifier.ValueText == "hostSeed" && !escape) {
                if (model == null) {
                    bool definesDto = root.DescendantNodes().OfType<TypeDeclarationSyntax>().Any(t => t.Identifier.ValueText=="HostCheckpoint");
                    bool definesCodec = root.DescendantNodes().OfType<TypeDeclarationSyntax>().Any(t => t.Identifier.ValueText=="HostCheckpointCodecAndState");
                    var trees = new[]{root.SyntaxTree}.Concat(definesDto ? new SyntaxTree[0] : new[]{checkpoint})
                        .Concat(definesCodec ? new SyntaxTree[0] : new[]{codec});
                    model = CSharpCompilation.Create("FollowDtoBinding",trees).GetSemanticModel(root.SyntaxTree);
                }
                var field = model.GetSymbolInfo(id).Symbol as IFieldSymbol;
                if (field != null && field.ContainingType.ToDisplayString() == "EtgMultiplayer.EtgMultiplayerPlugin.HostCheckpoint") { DtoWrites++; continue; }
                var port = model.GetSymbolInfo(id).Symbol as IPropertySymbol;
                var decoder = id.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                if (port != null && port.ContainingType.ToDisplayString() == "EtgMultiplayer.HostCheckpointCodecAndState.IHost" &&
                    decoder != null && decoder.Identifier.ValueText == "DecodeHostCheckpointBody" &&
                    model.GetDeclaredSymbol(decoder).ContainingType.ToDisplayString() == "EtgMultiplayer.HostCheckpointCodecAndState" &&
                    assign != null && assign.ToString() == "checkpoint.hostSeed = reader.ReadInt32()") { CodecWrites++; continue; }
            }
            bad++;
        }
        if (reads) ReaderFiles++;
        return bad;
    }
    public static string Type(string s, string name) { return Parse(s).DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == name).ToString(); }
    public static MethodDeclarationSyntax Method(string s, string name) { return Parse(s).DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name); }
    public static string Facade(string s) {
        return String.Join("\n",Parse(s).DescendantNodes().OfType<ClassDeclarationSyntax>().First(c => c.Identifier.ValueText == "EtgMultiplayerPlugin").Members
            .Where(m => (m is PropertyDeclarationSyntax && N.Contains(((PropertyDeclarationSyntax)m).Identifier.ValueText)) ||
                (m is FieldDeclarationSyntax && ((FieldDeclarationSyntax)m).Declaration.Type.ToString() == C)).Select(m => m.ToString()));
    }
    public static string Tick(string s) {
        var stmts = Method(s,"TickSession").Body.Statements.OfType<IfStatementSyntax>().Where(x =>
            x.Condition.ToString() == "startLoadTimer >= 0f" || x.Condition.ToString() == "followLoadTimer >= 0f" || x.Condition.ToString().StartsWith("pendingStartSeen &&")).ToArray();
        if (stmts.Length != 3) throw new Exception("legacy timer gates missing");
        return String.Join("\n",stmts.Select(x => x.ToString()));
    }
    public static string Calls(string s, string method, string[] wanted) {
        var stmts=Method(s,method).DescendantNodes().OfType<ExpressionStatementSyntax>().Select(x=>x.ToString()).Where(wanted.Contains).ToArray();
        if (!stmts.SequenceEqual(wanted)) throw new Exception("missing/out-of-order "+method+": "+String.Join(", ",stmts));
        return String.Join("\n",stmts);
    }
}
'@
function Source([string]$file) { [IO.File]::ReadAllText((Join-Path $src $file)) }
$core = 'Runtime/EtgMultiplayerSessionFloorFollowStateCore.cs'
$mod = 'Runtime/EtgMultiplayerMod.cs'
$bridge = 'Session/EtgMultiplayerModSessionFloorBridge.cs'
$cont = 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerHostContinuation.cs'
$floor = 'World/EtgMultiplayerFloors.cs'
$session = 'Session/EtgMultiplayerSession.cs'
$restart = 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerRestart.cs'
$menu = 'Gameplay/ItemsAndOther/UI/EtgMultiplayerMenu.cs'
$writers = @($bridge,$cont,$floor,$session,$restart,$menu)
[FloorFollowAudit]::SetCheckpoint((Source 'Session/EtgMultiplayerDifficultyScaling.cs'), (Source 'Session/EtgMultiplayerHostCheckpointState.cs'))
$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
foreach ($f in $files) {
    $p = [IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')
    $root = [FloorFollowAudit]::Parse([IO.File]::ReadAllText($f.FullName))
    if (($p -in ($writers + $mod + $core)) -and $root.ContainsDiagnostics) { throw "C#5 syntax: $p" }
    $bad = [FloorFollowAudit]::Check($root,$p -ceq $core,$p -ceq $mod,$p -cin $writers, $p -ceq 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerGate.cs')
    if ($bad) { throw "$bad write/ref/out/ownership errors: $p" }
}
if ([FloorFollowAudit]::Fields -ne 7 -or [FloorFollowAudit]::Facades -ne 7 -or [FloorFollowAudit]::Owners -ne 1 -or [FloorFollowAudit]::Cores -ne 1 -or [FloorFollowAudit]::DtoWrites -ne 2 -or [FloorFollowAudit]::CodecWrites -ne 1 -or [FloorFollowAudit]::CodecPorts -ne 1 -or [FloorFollowAudit]::DtoBridges -ne 1 -or [FloorFollowAudit]::FoyerCancels -ne 1) { throw 'missing fields/facades/owner/DTO witness' }
$negative = @('p.hostSeed = 7;','++this.lastFollowedFloor;','p.startLoadTimer -= 1;','p.followLoadTimer--;',
    'F(ref p.sessionSeedCache);','F(out p.pendingStartSeen);','p.localSessionLeftNatively = true;','checkpoint.hostSeed = 17;')
foreach ($n in $negative) {
    $root = [FloorFollowAudit]::Parse("class Bad { void M(){ $n } }")
    if ([FloorFollowAudit]::Check($root,$false,$false,$false) -ne 1) { throw "negative control missed: $n" }
}
$br = Source $bridge
$ct = Source $cont
$cs = Source $core
function RequireOrder([string]$body,[string[]]$parts) {
    $i = 0
    foreach ($part in $parts) {
        $i = $body.IndexOf($part,$i,[StringComparison]::Ordinal)
        if ($i -lt 0) { throw "Missing/out of order: $part" }
        $i += $part.Length
    }
}
RequireOrder ([FloorFollowAudit]::Method($br,'StartSession').ToString()) @('gm.CurrentRunSeed','Environment.TickCount & 0x7FFFFFFF','AdoptHostSeed(baseSeed)','DerivedSeed(hostSeed, 1)','gm.InitializeForRunWithSeed(seed)','ScheduleHostStart(nativeRestart || foyerRushFrozen)')
RequireOrder ([FloorFollowAudit]::Method($br,'ResetLocalSessionState').ToString()) @('ClearFloors();','CancelPendingLoads();','ReleaseSlot();','connectionState.SetSinceLastRx','connectionState.SetLink','ReleaseNativeLeave();','nativeSessionExitTeardownPending = false;')
RequireOrder ([FloorFollowAudit]::Method($cs,'CancelPendingLoads').ToString()) @('pendingStartSeen = false;', 'followLoadTimer = startLoadTimer = -1f;')
RequireOrder ([FloorFollowAudit]::Method($cs,'RestoreCheckpointClocks').ToString()) @('startLoadTimer = followLoadTimer = -1f;', 'pendingStartSeen = false;')
RequireOrder ([FloorFollowAudit]::Method($br,'TickNativeSessionExit').ToString()) @('SendTo(leave, manualPeer);','SilenceNativeLeave();','return;','SendTo(leave, kv.Key);','SilenceNativeLeave();')
RequireOrder ([FloorFollowAudit]::Method((Source 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerGate.cs'),'RetireRunForFoyer').ToString()) @('ClearFloors();','CancelPendingLoads();','DiscardRoomSeal();')
RequireOrder ([FloorFollowAudit]::Method((Source $session),'AcceptSessionControl').ToString()) @('BeginClientEpoch();','AcceptFloorSeed(seed);','RecordFollowedFloor(floor);','InitializeSeed(seed);','ScheduleFollowRetry();','ConsumeStart();')
RequireOrder ([FloorFollowAudit]::Method((Source $menu),'FinishLeaveMultiplayerAfterFlushCR').ToString()) @('FinishLeaveMultiplayerTeardown','finally','ReleaseNativeLeave();','leavingSession = false;')
$fx = @'
namespace UnityEngine { public static class Mathf { public static float Max(float a,float b) { return a > b ? a : b; } } }
namespace EtgMultiplayer {
    using System;
    public partial class EtgMultiplayerPlugin {
        __WINDOW__
        __FACADE__
        static int checks;
        static void Check(bool ok,string name) { if (!ok) throw new Exception(name); checks++; }
        class GameManager {
            internal static GameManager Instance;
            internal object PrimaryPlayer = new object();
            internal bool IsLoadingLevel;
            internal Action OnLoad;
            internal void LoadNextLevel() { OnLoad(); }
        }
        class Authority { internal Action ReleaseSlot; }
        class Checkpoint { internal int hostSeed; }
        Authority sessionAuthority = new Authority();
        readonly SessionAdmissionTransitionsCore sessionAdmission = new SessionAdmissionTransitionsCore();
        bool followingHostLoad { get { return sessionAdmission.FollowingHostLoad; } }
        bool HasManualPeer = true;
        int myFloor = 8, seeds, errors;
        void LogBoth(string s) {}
        void LogCritical(string s) { errors++; }
        void InitializeSeed(int seed) {
            Check(!pendingStartSeen && lastFollowedFloor == myFloor && seed==sessionSeedCache && followLoadTimer < 0f,"deferred foyer seed/order"); seeds++;
        }
        void Tick(float dt) { __TICK__ }
        void Reset() { __RESET__ }
        void Restore(Checkpoint checkpoint) { __RESTORE__ }
        void StartClock(bool nativeRestart,bool foyerRushFrozen) { __START__ }
        void DefaultState() {
            Check(!localSessionLeftNatively && !pendingStartSeen && hostSeed==0 && sessionSeedCache==0 &&
                lastFollowedFloor==0 && startLoadTimer==-1f && followLoadTimer==-1f,"seven defaults/other instance");
        }
        public static int Run() {
            var p=new EtgMultiplayerPlugin(); var other=new EtgMultiplayerPlugin();
            var c=p.sessionFloorFollow; p.DefaultState();
            p.StartClock(true,false); Check(p.startLoadTimer==-1f,"native restart");
            p.StartClock(false,true); Check(p.startLoadTimer==-1f,"frozen rush");
            p.StartClock(false,false); Check(p.startLoadTimer==2f,"ordinary start");
            GameManager.Instance=new GameManager(); int loads=0;
            GameManager.Instance.OnLoad=delegate { Check(p.startLoadTimer==-1f && !p.followingHostLoad,"consume start before native callback"); loads++; };
            p.Tick(1.75f); Check(p.startLoadTimer==0.25f && loads==0,"start not early");
            GameManager.Instance.IsLoadingLevel=true; p.Tick(0.25f); Check(p.startLoadTimer==0f && loads==0,"start due but busy");
            GameManager.Instance.IsLoadingLevel=false; p.Tick(0f); Check(loads==1 && p.startLoadTimer==-1f,"start exactly once");
            c.AcceptFloorSeed(872); c.AdoptHostSeed(65); c.WaitForStart();
            GameManager.Instance.PrimaryPlayer=null; p.Tick(0f); Check(p.pendingStartSeen && p.lastFollowedFloor==0,"pending without player");
            GameManager.Instance.PrimaryPlayer=new object(); p.Tick(0f);
            Check(p.seeds==1 && p.followLoadTimer==1.5f && !p.pendingStartSeen && p.lastFollowedFloor==8,"legacy foyer join");
            GameManager.Instance.OnLoad=delegate { Check(p.followLoadTimer==-1f && p.followingHostLoad,"consume follow before native callback"); loads++; throw new Exception(); };
            p.Tick(1.25f); Check(p.followLoadTimer==0.25f && loads==1,"follow not early");
            p.Tick(0.25f); p.Tick(0f); Check(p.errors==1 && loads==2 && p.followLoadTimer==-1f && !p.followingHostLoad,"follow consumed; finally restored");
            c.TickDescriptorDelay(0.3f); Check(p.followLoadTimer==-1f,"idle explicit timer");
            c.OpenDescriptorWindow(); c.TickDescriptorDelay(0.25f); Check(p.followLoadTimer==0f,"descriptor gates immediately");
            c.ScheduleFollowRetry(); c.TickDescriptorDelay(1.25f); Check(p.followLoadTimer==0.25f,"descriptor retry positive");
            c.TickDescriptorDelay(0.25f); Check(p.followLoadTimer==0f,"descriptor retry expired");
            c.CompleteNativeFollow(false); Check(p.followLoadTimer==-1f,"newer descriptor cannot latch old timer");
            c.OpenDescriptorWindow(); c.CompleteNativeFollow(true); Check(p.followLoadTimer==-1f,"matching descriptor complete");
            c.WaitForStart(); c.ScheduleFollowRetry(); p.StartClock(false,false); c.BeginClientEpoch();
            Check(p.lastFollowedFloor==0 && !p.pendingStartSeen && p.followLoadTimer==-1f && p.startLoadTimer==2f && p.sessionSeedCache==872,"new epoch only clears client");
            c.RecordFollowedFloor(9); c.WaitForStart(); c.SilenceNativeLeave(); c.ScheduleFollowRetry();
            p.Restore(new Checkpoint {hostSeed=917});
            Check(p.hostSeed==917 && p.sessionSeedCache==872 && p.lastFollowedFloor==9 && !p.pendingStartSeen &&
                p.startLoadTimer==-1f && p.followLoadTimer==-1f && p.localSessionLeftNatively,"continuation seed/source and clocks");
            p.StartClock(false,false); c.ScheduleFollowRetry(); c.WaitForStart(); other.DefaultState();
            int release=0;
            p.sessionAuthority.ReleaseSlot=delegate {
                Check(!p.pendingStartSeen && p.startLoadTimer==-1f && p.followLoadTimer==-1f && p.localSessionLeftNatively,"clock cancellation precedes native unsilence"); release++;
            };
            p.Reset();
            Check(release==1 && !p.localSessionLeftNatively && p.hostSeed==917 && p.sessionSeedCache==872 && p.lastFollowedFloor==9,"reset releases native exit last; retains seed/follow history");
            other.DefaultState(); return checks;
        }
    }
}
'@
$fx = $fx.Replace('__WINDOW__',[FloorFollowAudit]::Type((Source $floor),'FloorWindowState')).Replace('__FACADE__',[FloorFollowAudit]::Facade((Source $mod))).Replace('__TICK__',[FloorFollowAudit]::Tick($br))
$fx = $fx.Replace('__RESET__',[FloorFollowAudit]::Calls($br,'ResetLocalSessionState',@('sessionFloorFollow.CancelPendingLoads();','sessionAuthority.ReleaseSlot();','sessionFloorFollow.ReleaseNativeLeave();')))
$fx = $fx.Replace('__RESTORE__',[FloorFollowAudit]::Calls($ct,'BeginHostContinuation',@('sessionFloorFollow.AdoptHostSeed(checkpoint.hostSeed);','sessionFloorFollow.RestoreCheckpointClocks();')))
$fx = $fx.Replace('__START__',[FloorFollowAudit]::Calls($br,'StartSession',@('sessionFloorFollow.ScheduleHostStart(nativeRestart || foyerRushFrozen);')))
Add-Type -TypeDefinition ('using System;' + [Environment]::NewLine + $cs + [Environment]::NewLine + (Source 'Session/EtgMultiplayerSessionAdmissionTransitionsCore.cs').Replace('using System;', '') + [Environment]::NewLine + $fx) -CompilerOptions '/langversion:5'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W6-01: src=$($files.Count) fields=7 facades=7 owner=1 externalWrites=0 refOut=0 mutableEscapes=0 DTOwrites=2 negative=$($negative.Count) runtime=$count (C#5 in-memory)"
