#requires -Version 7
# #2777: source ownership and the production capture, lookup, rejection guard and publication.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ReferencedAssemblies ($libs + @('System.Runtime','System.Collections','System.Linq','System.Collections.Immutable','netstandard')) -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W13SpiceAudit {
    public const string S = "Gameplay/ItemsAndOther/Items/EtgMultiplayerSpice.cs";
    public const string A = "Gameplay/ItemsAndOther/Traversal/EtgMultiplayerGenerationAuthority.cs";
    public const string L = "Gameplay/ItemsAndOther/Traversal/EtgMultiplayerLayoutBarrier.cs";
    public static int Fields, Owners, Readers, Commands, Classes;
    static void Need(bool ok, string where) { if (!ok) throw new InvalidOperationException(where); }
    public static string Flat(SyntaxNode n) { return String.Concat(n.DescendantTokens().Select(t=>t.Text)); }
    public static CompilationUnitSyntax Scan(string text, string path) {
        var tree = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.CSharp5), path);
        var error = tree.GetDiagnostics().FirstOrDefault(d=>d.Severity==DiagnosticSeverity.Error);
        if (error!=null) throw new InvalidOperationException(error.ToString());
        var root = (CompilationUnitSyntax)tree.GetRoot();
        foreach (var t in root.DescendantTokens()) {
            var id=t.ValueText;
            if(id!="generationSpiceStage" && id!="generationSpice" && id!="GenerationSpiceStageCore") continue;
            var n=t.Parent;
            var cls=n.AncestorsAndSelf().OfType<ClassDeclarationSyntax>().FirstOrDefault();
            var m=n.AncestorsAndSelf().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            var name=m==null ? "" : m.Identifier.ValueText;
            string where = path+":"+tree.GetLineSpan(t.Span).StartLinePosition+" "+id;
            if(id=="generationSpiceStage") {
                Need(path==S && cls!=null && cls.Identifier.ValueText=="GenerationSpiceStageCore", "raw outside core: "+where);
                if(n is VariableDeclaratorSyntax) {
                    Need(Flat(n.Parent.Parent)=="privatebytegenerationSpiceStage;",where);
                    ++Fields;
                }
                continue;
            }
            var field=n.AncestorsAndSelf().OfType<FieldDeclarationSyntax>().FirstOrDefault();
            if(id=="GenerationSpiceStageCore" && n is ClassDeclarationSyntax) {
                Need(path==S && cls.Parent is ClassDeclarationSyntax && ((ClassDeclarationSyntax)cls.Parent).Identifier.ValueText=="EtgMultiplayerPlugin" &&
                     cls.Modifiers.ToString()=="private sealed" && cls.Members.Count==4,where);
                ++Classes; continue;
            }
            if(field!=null && Flat(field)=="privatereadonlyGenerationSpiceStageCoregenerationSpice=newGenerationSpiceStageCore();") {
                Need(path==S && cls!=null && cls.Identifier.ValueText=="EtgMultiplayerPlugin",where);
                if(id=="generationSpice") ++Owners;
                continue;
            }
            Need(id=="generationSpice" && n is IdentifierNameSyntax,"core escape: "+where);
            SyntaxNode receiver=n;
            var prefix=n.Parent as MemberAccessExpressionSyntax;
            if(prefix!=null && prefix.Name==n) receiver=prefix;
            var access=receiver.Parent as MemberAccessExpressionSyntax;
            Need(access!=null && access.Expression==receiver, "owner escape: "+where);
            var call = access.Parent as InvocationExpressionSyntax;
            string op=access.Name.Identifier.ValueText;
            if(op=="Stage") {
                var next=access.Parent as MemberAccessExpressionSyntax;
                Need((path==S && name=="SpiceLootCount" && access.Parent is ReturnStatementSyntax) ||
                    (path==A && name=="CaptureHostGenAuthoritySnapshot" && next!=null && next.Expression==access &&
                    next.Name.Identifier.ValueText=="ToString" && next.Parent is InvocationExpressionSyntax), "read/write: "+where);
                ++Readers;
            } else {
                Need(call!=null && call.Expression==access &&
                    ((path==A && name=="ApplyHostGenAuthoritySnapshot" && op=="TryApplyClientSnapshot") ||
                    (path==L && name=="OpenGenerationDiag" && op=="CaptureHost")), "unexpected command/write: "+where);
                ++Commands;
            }
        }
        return root;
    }
}
'@
$roots=@{}
$files=@(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
foreach ($file in $files) {
    $rel=[IO.Path]::GetRelativePath($src,$file.FullName).Replace('\','/')
    $tree=[W13SpiceAudit]::Scan([IO.File]::ReadAllText($file.FullName),$rel)
    if($rel -cin @([W13SpiceAudit]::S,[W13SpiceAudit]::A,[W13SpiceAudit]::L)){$roots[$rel]=$tree}
}
function Need($ok,[string]$msg){if(!$ok){throw $msg}}
Need (([W13SpiceAudit]::Fields -eq 1) -and ([W13SpiceAudit]::Owners -eq 1) -and ([W13SpiceAudit]::Classes -eq 1) -and ([W13SpiceAudit]::Readers -eq 2) -and ([W13SpiceAudit]::Commands -eq 2)) 'Ownership/consumer count changed'
$negatives=0
foreach($mutation in @('generationSpiceStage=9;', 'F(out generationSpiceStage);','generationSpice.Stage=0;', 'F(ref generationSpice);', 'var leak=generationSpice;', 'generationSpice.CaptureHost(0);')) {
    $caught=$false
    try { $null=[W13SpiceAudit]::Scan("partial class EtgMultiplayerPlugin { void Wrong() { $mutation } }",'World/Negative.cs') }
    catch { $caught=$_.Exception.GetBaseException().Message.Contains('World/Negative.cs') }
    Need $caught "Negative survived: $mutation"
    ++$negatives
}
function Node($root,[string]$type,[string]$name) {
    $nodes=@($root.DescendantNodes()|Where-Object {$_.GetType().Name -ceq $type -and $_.Identifier.ValueText -ceq $name})
    Need ($nodes.Count -eq 1) "Expected one $type $name"; $nodes[0]
}
function Stmt($method,[string]$target) {
    $nodes=@($method.Body.Statements|Where-Object { ([W13SpiceAudit]::Flat($_)).Contains($target) })
    Need ($nodes.Count -eq 1) "Expected one statement containing $target"; $nodes[0]
}
$s=$roots[[W13SpiceAudit]::S];$a=$roots[[W13SpiceAudit]::A];$l=$roots[[W13SpiceAudit]::L]
$core=Node $s ClassDeclarationSyntax GenerationSpiceStageCore
$field=(Node $s VariableDeclaratorSyntax generationSpice).Parent.Parent
$prop=Node $core PropertyDeclarationSyntax Stage
Need (([W13SpiceAudit]::Flat($prop)) -ceq 'publicbyteStage{get{returngenerationSpiceStage;}}') 'Getter must return the frozen byte only'
$lookup=Node $s MethodDeclarationSyntax SpiceLootCount
$open=Node $l MethodDeclarationSyntax OpenGenerationDiag
$hostCapture=Stmt $open 'generationSpice.CaptureHost('
$guard=Stmt (Node $a MethodDeclarationSyntax ApplyHostGenAuthoritySnapshot) 'generationSpice.TryApplyClientSnapshot('
$pub=Stmt (Node $a MethodDeclarationSyntax CaptureHostGenAuthoritySnapshot) 'snapshot[GenerationSpiceKey]='
$openFlat=[W13SpiceAudit]::Flat($open.Body)
Need ($openFlat.StartsWith('{if(!sessionStarted||currentFloorDescriptor==null)return;genDiagOpen=false;if(!IsClient)generationSpice.CaptureHost((byte)SpiceLootCount(GameManager.Instance.PrimaryPlayer,false));if(!IsClient){')) 'Host preconditions/capture moved'
Need ($openFlat.IndexOf('generationAssemblyWindow.Open();') -gt $openFlat.IndexOf('generationSpice.CaptureHost(')) 'Capture must precede generation'
Need (([W13SpiceAudit]::Flat($guard.Condition)) -ceq 'currentFloorDescriptor==null||!DungeonLayoutCodec.ValidatePayload(bytes,epoch,floor,currentFloorDescriptor.seed,currentFloorDescriptor.scene,outfailure)||!clientGenAuthority.TryGetValue(GenerationSpiceKey,outspice)||!generationSpice.TryApplyClientSnapshot(spice)') 'Client short-circuit ordering changed'
Need (([W13SpiceAudit]::Flat($guard.Statement)).StartsWith('{clientGenAuthority.Clear();clientGenAuthComplete=false;')) 'Rejected snapshot cleanup moved'
Need (([W13SpiceAudit]::Flat($pub)) -ceq 'snapshot[GenerationSpiceKey]=generationSpice.Stage.ToString(CultureInfo.InvariantCulture);') 'Snapshot wire representation changed'
$key=(Node $s VariableDeclaratorSyntax GenerationSpiceKey).Parent.Parent
Need (([W13SpiceAudit]::Flat($key)) -ceq 'privateconststringGenerationSpiceKey="P:Spice";') 'Spice key changed'
$cs=@"
using System;
using System.Collections.Generic;
using System.Globalization;
public class EtgMultiplayerPlugin {
    $field
    $core
    $key
    $lookup
    static EtgMultiplayerPlugin Instance;
    public class PlayerController { public int spiceCount; }
    class GameManager { public static readonly GameManager Instance=new GameManager(); public PlayerController PrimaryPlayer=new PlayerController(); }
    class Peer { public int assignedSlot,spiceStage;public float lastRx;public bool recoveryRequired; }
    readonly Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
    const float PeerTimeout=5;
    bool sessionStarted=true,IsClient,generationAssemblyOpen;
    class LiveSync { public byte Stage; }
    readonly LiveSync spiceStageSync=new LiveSync();
    class Desc { public int seed=1; public string scene="fixture"; }
    Desc currentFloorDescriptor=new Desc();
    class DungeonLayoutCodec {
        public static bool ValidatePayload(byte[] bytes,uint epoch,int floor,int seed,string scene,out string failure){failure=null;return bytes!=null;}
    }
    readonly Dictionary<string,string> clientGenAuthority=new Dictionary<string,string>();
    void Open() { $hostCapture generationAssemblyOpen=true; }
    string Publish() { var snapshot=new Dictionary<string,string>(); $pub return snapshot["P:Spice"]; }
    bool Apply(bool layoutOK,bool hasKey,string encoded) {
        string failure=null, spice; int floor=1; uint epoch=8; byte[] bytes=layoutOK?new byte[0]:null;
        clientGenAuthority.Clear();if(hasKey)clientGenAuthority.Add("P:Spice",encoded);
        return !($($guard.Condition));
    }
    static int checks;
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);++checks;}
    public static int Run() {
        var h=new EtgMultiplayerPlugin(); var c=new EtgMultiplayerPlugin(); c.IsClient=true;
        var p=GameManager.Instance.PrimaryPlayer;
        Check(h.Publish()=="0" && c.Publish()=="0","two default zero instances");
        Instance=h;p.spiceCount=1;h.peers.Add(1,new Peer{assignedSlot=1,lastRx=0,spiceStage=2});
        h.peers.Add(2,new Peer{assignedSlot=2,lastRx=PeerTimeout,spiceStage=4});h.peers.Add(3,new Peer{assignedSlot=3,recoveryRequired=true,spiceStage=4});
        Check(SpiceLootCount(p,false)==3,"live team total");h.Open();p.spiceCount=4;
        Check(SpiceLootCount(p,false)==3 && h.Publish()=="3","capture before open; frozen despite live change");
        Check(SpiceLootCount(p,true)==0,"secondary");h.generationAssemblyOpen=false;
        Check(SpiceLootCount(p,false)==4 && h.Publish()=="3","closed window live/frozen split");h.Open();
        Check(h.Publish()=="4" && c.Publish()=="0","next host capture; peer isolation");
        Instance=c;c.spiceStageSync.Stage=1;
        Check(SpiceLootCount(p,false)==1 && c.Apply(true,true,"3"),"client live and valid snapshot");
        c.Open();Check(c.Publish()=="3" && SpiceLootCount(p,false)==3,"client open never overwrites host stage");
        Check(!c.Apply(false,true,"2") && c.Publish()=="3","bad layout short circuits");
        Check(!c.Apply(true,false,"2") && c.Publish()=="3","missing key short circuits");
        var d=c.currentFloorDescriptor;c.currentFloorDescriptor=null;
        Check(!c.Apply(true,true,"2") && c.Publish()=="3","missing descriptor short circuits");c.currentFloorDescriptor=d;
        Check(!c.Apply(true,true,"5") && c.Publish()=="5","store before range rejection");
        Check(!c.Apply(true,true,"255") && c.Publish()=="255","full parsed byte retained");
        Check(!c.Apply(true,true,"bad") && c.Publish()=="0","failed parse writes zero");
        Check(c.Apply(true,true,"04") && c.Publish()=="4","invariant format");
        Check(!c.Apply(true,true,"256") && c.Publish()=="0","overflow writes zero");
        Check(c.Apply(true,true,"2") && !c.Apply(true,true," 1") && c.Publish()=="0","no whitespace");
        Check(c.Apply(true,true,"2") && !c.Apply(true,true,"+1") && c.Publish()=="0","no sign");
        Check(c.Apply(true,true,"2") && !c.Apply(true,true,null) && c.Publish()=="0","null resets to zero");
        Check(c.Apply(true,true,"0") && h.Publish()=="4","valid zero; independent host unchanged");
        c.sessionStarted=false;p.spiceCount=6;Check(SpiceLootCount(p,true)==6,"offline uses native count");
        return checks;
    }
}
"@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $cs
$checks=[EtgMultiplayerPlugin]::Run()
"PASS W13-05 Roslyn C#5 src=$($files.Count) owners=1 allowedReads=2 hostCapture=1 clientParse=1 outsideRawWrites=0 outsideRefOut=0 escapes=0 negatives=$negatives projectedChecks=$checks (in memory, 2 instances)"
