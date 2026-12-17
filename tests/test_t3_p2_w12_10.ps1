#requires -Version 7.0
# #2770: source-only Roslyn audit and in-memory C# 5 projection; no game or network.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
$libs = @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') | ForEach-Object { Join-Path $PSHOME $_ }
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class LayoutAudit2770 {
    const string Raw = "hostDungeonLayout", Owner = "HostDungeonLayoutSnapshotCore";
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);
    static SyntaxNode Parse(string s) { return CSharpSyntaxTree.ParseText(s, Options).GetRoot(); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    public static int Fields, Stores;
    // The complete whitelist for the raw byte[] is its private declaration, two stores,
    // the null check and the BCL base64 conversion. Reject all other uses, including aliases.
    public static void Scan(string s, bool layoutFile) {
        var root = Parse(s);
        foreach (var tr in root.DescendantTrivia())
            if (tr.IsKind(SyntaxKind.DisabledTextTrivia) &&
                SyntaxFactory.ParseTokens(tr.ToString()).Any(t => t.ValueText == Raw))
                throw new InvalidOperationException("inactive raw access");
        foreach (var t in root.DescendantTokens().Where(t => t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == Raw)) {
            var n = t.Parent;
            var owner = n.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            if (!layoutFile || owner == null || owner.Identifier.ValueText != Owner ||
                !(owner.Parent is ClassDeclarationSyntax) || ((ClassDeclarationSyntax)owner.Parent).Identifier.ValueText != "EtgMultiplayerPlugin")
                throw new InvalidOperationException("external raw access");
            var f = n.AncestorsAndSelf().OfType<FieldDeclarationSyntax>().FirstOrDefault();
            if (f != null && n is VariableDeclaratorSyntax && Flat(f) == "privatebyte[]hostDungeonLayout;") { Fields++; continue; }
            var m = n.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().First();
            var p = m as PropertyDeclarationSyntax;
            if (p != null && p.Identifier.ValueText == "HasSnapshot" && Flat(p) == "internalboolHasSnapshot{get{returnhostDungeonLayout!=null;}}") continue;
            var fn = m as MethodDeclarationSyntax;
            var set = n.Parent as AssignmentExpressionSyntax;
            if (fn != null && set != null && set.Left == n &&
                ((fn.Identifier.ValueText == "VerifyAndCapture" && Flat(set) == "hostDungeonLayout=roundtrip") ||
                 (fn.Identifier.ValueText == "Clear" && Flat(set) == "hostDungeonLayout=null"))) { Stores++; continue; }
            if (fn != null && fn.Identifier.ValueText == "EncodeForPublication" &&
                Flat(fn.Body) == "{returnConvert.ToBase64String(hostDungeonLayout);}") continue;
            throw new InvalidOperationException("raw write/ref/out/alias or mutable exposure");
        }
    }
    public static int Tree(string src, string world) {
        var files = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories);
        foreach (var file in files) Scan(File.ReadAllText(file), string.Equals(file, world, StringComparison.OrdinalIgnoreCase));
        return files.Length;
    }
    public static string Member(string s, string type, string name) {
        var c = Parse(s).DescendantNodes().OfType<ClassDeclarationSyntax>().Single(x => x.Identifier.ValueText == type);
        return c.Members.Single(m => {
            var f = m as FieldDeclarationSyntax; var fn = m as MethodDeclarationSyntax; var k = m as ClassDeclarationSyntax;
            return f != null && f.Declaration.Variables.Any(v => v.Identifier.ValueText == name) ||
                fn != null && fn.Identifier.ValueText == name || k != null && k.Identifier.ValueText == name;
        }).ToString();
    }
}
'@
$world = [IO.Path]::GetFullPath((Join-Path $src 'World/EtgMultiplayerDungeonLayout.cs'))
$w = [IO.File]::ReadAllText($world)
$g = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerGenerationAuthority.cs'))
$n = [LayoutAudit2770]::Tree($src,$world)
if ([LayoutAudit2770]::Fields -ne 1 -or [LayoutAudit2770]::Stores -ne 2) { throw 'Expected one declared field, two internal stores' }
$neg = 0
foreach ($bad in @('p.hostDungeonLayout = x;', 'p.hostDungeonLayout[0] = 1;', 'F(ref p.hostDungeonLayout);',
    'F(out p.hostDungeonLay\u006fut);', 'var alias = p.@hostDungeonLayout;')) {
    try { [LayoutAudit2770]::Scan(('class Foreign { void M(){' + $bad + '} }'),$false) }
    catch { if ($_.Exception.GetBaseException().Message -ne 'external raw access') { throw }; $neg++; continue }
    throw "Missed negative: $bad"
}
function M($s,$name) { [LayoutAudit2770]::Member($s,'EtgMultiplayerPlugin',$name) }
# The second encoding is owned: the real codec's stream buffer is never lent to callers.
$encode = [LayoutAudit2770]::Member($w,'DungeonLayoutCodec','Encode')
if ($encode -notmatch 'return\s+stream\.ToArray\(\);') { throw 'Layout encoder must return its own fresh bytes' }
if ((M $g 'ClearGenAuthority') -notmatch '(?s)generationAssemblyWindow\.Reset\(\);\s*hostLayoutSnapshot\.Clear\(\);\s*hostLayoutStamp\.Reset\(\);') { throw 'Reset ordering' }
if ((M $w 'RecordDungeonLayout') -notmatch '(?s)hostLayoutSnapshot\.VerifyAndCapture\([^;]+;\s*hostLayoutStamp\.Capture\([^;]+;\s*dungeonLayoutsCaptured\+\+;') { throw 'Capture ordering' }
$prod = @(
    foreach ($x in @('DungeonLayoutKey','hostLayoutSnapshot','dungeonLayoutsCaptured','HostDungeonLayoutSnapshotCore','OwnsDungeonLayout',
        'CaptureDungeonLayout','UseHostDungeonLayout','RecordDungeonLayout','ReplayDungeonLayout')) { M $w $x }
    foreach ($x in @('clientGenAuthority','clientGenAuthorityFloor','clientGenAuthorityEpoch','genAuthorityMissLogged','clientGenAuthBytes','clientGenAuthDigest',
        'clientGenAuthChunks','clientGenAuthReceived','clientGenAuthFloor','clientGenAuthEpoch','clientGenAuthComplete','clientGenAuthFirstChunkAt',
        'generationAuthorityTailState','GenerationAuthorityTailState','hostGenAuthorityBytes','hostGenAuthorityDigest','hostGenAuthorityFloor','hostGenAuthorityEpoch',
        'generationWait','GenerationAssemblyWindowCore','CaptureHostGenAuthoritySnapshot','ClearGenAuthority','ComputeGenAuthSha256','EncodeGenAuthoritySnapshot',
        'DecodeGenAuthoritySnapshot','ClientGenAuthorityReadyForFloor')) { M $g $x }
)
$stamp = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerHostDungeonLayoutStampCore.cs'))
$wait = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerGenerationWaitCore.cs'))
$eq = [LayoutAudit2770]::Member($w,'DungeonLayoutCodec','EqualBytes')
$code = @"
using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Reflection;
using System.Globalization;
using EtgMultiplayer.Dungeonator;
$stamp
$wait
namespace EtgMultiplayer {
namespace Dungeonator { public class Dungeon { public GameManager.LevelOverrideState LevelOverrideType; } }
public class GameManager {
    public enum LevelOverrideState { Normal, FOYER }
    public static GameManager Instance = new GameManager();
    public Dungeon BestGenerationDungeonPrefab = new Dungeon();
}
public class DungeonData { public List<int> rooms = new List<int>(); public byte[] bytes = {1,2,255}; }
public class DungeonFlow { public string name = "flow"; }
public class LoopDungeonGenerator {
    public int m_lastAssignedSeed = 7; public DungeonFlow m_assignedFlow = new DungeonFlow();
    public DungeonData DeferredGeneratedData = new DungeonData();
}
class AccessTools { public static FieldInfo Field(Type t, string n){return t.GetField(n);} }
class DungeonLayoutCodec {
    public static bool corrupt; public static int encodes, decodes; public static byte[] original;
    public static byte[] Encode(DungeonData d,uint epoch,int floor,int seed,string scene,string flow) {
        byte[] bytes=(byte[])d.bytes.Clone();
        if ((encodes++ % 2)==0) original=bytes;
        return bytes;
    }
    public static DungeonData Decode(byte[] bytes,uint epoch,int floor,int seed,string scene,bool replay) {
        if (replay) throw new Exception("host used client replay");
        decodes++;
        var d=new DungeonData(); d.bytes=(byte[])bytes.Clone(); if(corrupt)d.bytes[1]^=1; return d;
    }
    $eq
}
public class EtgMultiplayerPlugin {
$($prod -join [Environment]::NewLine)
"@ + @'
    class FloorDescriptor { public int seed=7,generation=4; public uint epoch=8; public string scene="Keep"; }
    static EtgMultiplayerPlugin Instance;
    bool sessionStarted=true, IsClient; uint sessionEpoch=8; int generationSpiceStage=2;
    readonly LoopDungeonGenerator generator=new LoopDungeonGenerator();
    FloorDescriptor currentFloorDescriptor=new FloorDescriptor();
    const string GenerationSpiceKey="P:Spice"; string log;
    void LogBoth(string s){log=s;}
    // Observers wrap the real neighboring cores, not the layout core or product methods.
    class StampProbe {
        readonly EtgMultiplayerHostDungeonLayoutStampCore inner=new EtgMultiplayerHostDungeonLayoutStampCore();
        public Action beforeCapture, beforeReset;
        public int Floor {get{return inner.Floor;}} public uint Epoch {get{return inner.Epoch;}} public int Seed {get{return inner.Seed;}}
        public void Capture(int f,uint e,int s) { if(beforeCapture!=null)beforeCapture(); inner.Capture(f,e,s); }
        public void Reset() { if(beforeReset!=null)beforeReset(); inner.Reset(); }
    }
    class WindowProbe {
        public readonly GenerationAssemblyWindowCore inner=new GenerationAssemblyWindowCore();
        public Action afterReset;
        public void Reset(){inner.Reset();if(afterReset!=null)afterReset();}
        public bool HasHostReadsFor(int f){return inner.HasHostReadsFor(f);}
        public int HostReadCount{get{return inner.HostReadCount;}}
        public void CopyHostReadsTo(Dictionary<string,string> dst){inner.CopyHostReadsTo(dst);}
    }
    readonly WindowProbe generationAssemblyWindow=new WindowProbe(); readonly StampProbe hostLayoutStamp=new StampProbe();
    static int checks; static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    class Original : IEnumerable {
        public int disposals;
        public IEnumerator GetEnumerator(){try{yield return 42;}finally{disposals++;}}
    }
    IEnumerator Start(Original native){
        Instance=this; IEnumerable it=native;
        Check(UseHostDungeonLayout(generator,ref it) && it==native,"host prefix leaves native builder alone");
        CaptureDungeonLayout(generator,ref it);
        IEnumerator e=it.GetEnumerator(); Check(e.MoveNext() && (int)e.Current==42,"native yield"); return e;
    }
    void Reject(int floor,string prefix){
        byte[] prev=hostGenAuthorityBytes; log=null; CaptureHostGenAuthoritySnapshot(floor,null,null);
        Check(prev==hostGenAuthorityBytes && log!=null && log.StartsWith(prefix+" missing"),"publication guard "+prefix);
    }
    void Freeze(int f) {generationAssemblyWindow.inner.FreezeHostReads(new Dictionary<string,string>{{"saved","frozen"}},f);}
    void Publish(string base64) {
        CaptureHostGenAuthoritySnapshot(4,null,null);
        var decoded=new Dictionary<string,string>();
        Check(hostGenAuthorityBytes!=null && hostGenAuthorityFloor==4 && hostGenAuthorityEpoch==sessionEpoch &&
            DecodeGenAuthoritySnapshot(Encoding.UTF8.GetString(hostGenAuthorityBytes),decoded)==3 &&
            decoded["DL:1"]==base64 && decoded["saved"]=="frozen" && decoded["P:Spice"]=="2","published verified bytes");
    }
    public static int Run() {
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
        Check(!a.hostLayoutSnapshot.HasSnapshot && !b.hostLayoutSnapshot.HasSnapshot && a.hostLayoutStamp.Floor==-1 &&
            a.hostLayoutStamp.Epoch==0 && a.hostLayoutStamp.Seed==0 && !ReferenceEquals(a.hostLayoutSnapshot,b.hostLayoutSnapshot),"null defaults / isolated owner");
        var native=new Original();IEnumerable unchanged=native;
        Instance=a;a.IsClient=true;CaptureDungeonLayout(a.generator,ref unchanged);Check(unchanged==native,"client cannot capture");a.IsClient=false;
        var e=a.Start(native);a.currentFloorDescriptor=new FloorDescriptor();Check(!e.MoveNext() && native.disposals==1 && DungeonLayoutCodec.encodes==0,"changed descriptor discarded after native disposal");
        e=a.Start(native);a.sessionStarted=false;Check(!e.MoveNext() && DungeonLayoutCodec.encodes==0,"lost authority");a.sessionStarted=true;
        e=a.Start(native);a.generator.m_lastAssignedSeed++;Check(!e.MoveNext() && DungeonLayoutCodec.encodes==0,"seed mismatch");a.generator.m_lastAssignedSeed--;
        a.Reject(4,"DUNGEON-LAYOUT");
        DungeonLayoutCodec.corrupt=true;bool failed=false;
        try{a.Start(native).MoveNext();}catch(InvalidDataException ex){failed=ex.Message=="Dungeon layout roundtrip differs.";}
        Check(failed && !a.hostLayoutSnapshot.HasSnapshot && a.hostLayoutStamp.Floor==-1 && a.dungeonLayoutsCaptured==0,"one-byte mismatch rejected before stamp");
        DungeonLayoutCodec.corrupt=false;var nativeData=a.generator.DeferredGeneratedData;string first=Convert.ToBase64String(nativeData.bytes);
        bool observed=false;a.hostLayoutStamp.beforeCapture=delegate{
            Check(a.hostLayoutSnapshot.EncodeForPublication()==first && a.hostLayoutStamp.Floor==-1 && a.dungeonLayoutsCaptured==0,"bytes installed before stamp");observed=true;};
        Check(!a.Start(native).MoveNext() && observed && a.hostLayoutStamp.Floor==4 && a.hostLayoutStamp.Epoch==8 &&
            a.hostLayoutStamp.Seed==7 && a.dungeonLayoutsCaptured==1 && a.dungeonLayoutsReplayed==0 &&
            ReferenceEquals(nativeData,a.generator.DeferredGeneratedData),"native object and stamp");
        a.hostLayoutStamp.beforeCapture=null;DungeonLayoutCodec.original[0]=99;nativeData.bytes[0]=33;
        Check(a.hostLayoutSnapshot.EncodeForPublication()==first && !b.hostLayoutSnapshot.HasSnapshot,"no caller or instance alias");
        a.Reject(5,"DUNGEON-LAYOUT");a.sessionEpoch++;a.Reject(4,"DUNGEON-LAYOUT");a.sessionEpoch--;
        var floor=a.currentFloorDescriptor;a.currentFloorDescriptor=null;a.Reject(4,"DUNGEON-LAYOUT");a.currentFloorDescriptor=floor;
        floor.seed++;a.Reject(4,"DUNGEON-LAYOUT");floor.seed--;a.Reject(4,"GENAUTH");a.Freeze(5);a.Reject(4,"GENAUTH");a.Freeze(4);a.Publish(first);
        DungeonLayoutCodec.corrupt=true;failed=false;a.sessionEpoch=floor.epoch=9;
        try{a.Start(native).MoveNext();}catch(InvalidDataException){failed=true;}
        Check(failed && a.hostLayoutSnapshot.EncodeForPublication()==first && a.hostLayoutStamp.Epoch==8 && a.dungeonLayoutsCaptured==1,"failed replacement preserves good capture");
        DungeonLayoutCodec.corrupt=false;a.Reject(4,"DUNGEON-LAYOUT");
        Check(!a.Start(native).MoveNext() && a.dungeonLayoutsCaptured==2 && a.hostLayoutStamp.Epoch==9,"same-floor new epoch");a.Publish(Convert.ToBase64String(nativeData.bytes));
        Check(!b.Start(native).MoveNext() && b.hostLayoutSnapshot.EncodeForPublication()==first,"second instance capture");
        string order="";a.generationAssemblyWindow.afterReset=delegate{
            Check(!a.generationAssemblyWindow.HasHostReadsFor(4) && a.hostLayoutSnapshot.HasSnapshot && a.hostLayoutStamp.Epoch==9,"window before layout");order+="W";};
        a.hostLayoutStamp.beforeReset=delegate{
            Check(order=="W" && !a.hostLayoutSnapshot.HasSnapshot && a.hostLayoutStamp.Floor==4,"layout before stamp");order+="S";};
        a.ClearGenAuthority();Check(order=="WS" && a.hostLayoutStamp.Floor==-1 && a.hostLayoutStamp.Epoch==0 && a.hostLayoutStamp.Seed==0 &&
            a.hostGenAuthorityBytes==null && b.hostLayoutStamp.Epoch==8 && b.hostLayoutSnapshot.EncodeForPublication()==first,"ordered reset / instance isolation");
        a.Reject(4,"DUNGEON-LAYOUT");
        return checks;
    }
}
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0414,0649'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output "PASS #2770 src=$n privateFields=1 coreStores=2 externalWrites=0 ref/out=0 mutableEscapes=0 negativeControls=$neg runtimeChecks=$checks CSharp5=in-memory"
