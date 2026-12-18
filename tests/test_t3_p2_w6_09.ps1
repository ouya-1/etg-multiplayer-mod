# T3-P2-W6-09. All source parsing and both compilations are in memory.
$ErrorActionPreference = 'Stop'
try {
    Add-Type -AssemblyName Microsoft.CodeAnalysis
    Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
    $parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    $paths = @([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) + @([Microsoft.CodeAnalysis.SyntaxNode].Assembly.Location,[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@($paths | Sort-Object -Unique | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) })
    function Compile([string]$source) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$parse)
        $c = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(('Sentinels'+[Guid]::NewGuid().ToString('N')),[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree),$refs,$options)
        $ms = [IO.MemoryStream]::new()
        try {
            $emit = $c.Emit($ms)
            if (!$emit.Success) { throw ($emit.Diagnostics -join [Environment]::NewLine) }
            return [Reflection.Assembly]::Load($ms.ToArray())
        } finally { $ms.Dispose() }
    }
    $audit = Compile @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class SentinelsAudit {
    const string Core = "RoomItemFloorSentinelsCore";
    const string Yellow = "remoteYellowChamberFloor";
    const string Aura = "clientAuraFloor";
    static string Tokens(SyntaxNode n) { return String.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static void Need(bool ok,string message) { if(!ok) throw new Exception(message); }
    // Reject every use of either private name outside the single actual Core, including
    // qualifiers, reads, assignments, increment/decrement and ref/out. Comments/strings
    // are not identifiers; ValueText also handles escaped and verbatim identifiers.
    static int Outside(SyntaxNode root, ClassDeclarationSyntax owner) {
        int n = 0;
        foreach (var t in root.DescendantTokens()) {
            if(!t.IsKind(SyntaxKind.IdentifierToken) || (t.ValueText != Yellow && t.ValueText != Aura)) continue;
            var c=t.Parent.AncestorsAndSelf().OfType<ClassDeclarationSyntax>().FirstOrDefault();
            if(owner == null || c != owner) n++;
        }
        return n;
    }
    public static string Project(string src, string template) {
        var po = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.CSharp5);
        ClassDeclarationSyntax core=null, main=null, reset=null;
        var world=Path.Combine(src,"World");
        string mainPath=Path.Combine(world,"EtgMultiplayerRoomDamageControlSummons.cs"),
               resetPath=Path.Combine(src,"Runtime","EtgMultiplayerMasteryHiddenFloor.cs"),
               worldResetPath=Path.Combine(world,"EtgMultiplayerMasteryWorldReset.cs"),
               corePath=Path.Combine(world,"EtgMultiplayerRoomItemFloorSentinelsCore.cs");
        int seen=0, ownerUses=0;
        foreach(string path in Directory.EnumerateFiles(src,"*.cs",SearchOption.AllDirectories)) {
            var tree=CSharpSyntaxTree.ParseText(File.ReadAllText(path),po,path);
            var root=tree.GetRoot();
            seen++;
            ClassDeclarationSyntax storage=null;
            if(path==corePath) {
                core=storage=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(x=>x.Identifier.ValueText==Core);
            }
            if(path==mainPath || path==resetPath) {
                var plugin=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(x=>x.Identifier.ValueText=="EtgMultiplayerPlugin");
                if(path==mainPath) main=plugin; else reset=plugin;
            }
            Need(Outside(root,storage)==0,"external sentinel use in "+path);
            foreach(var t in root.DescendantTokens().Where(x=>x.IsKind(SyntaxKind.IdentifierToken) && x.ValueText=="roomItemFloors")) {
                Need(path==mainPath || path==resetPath,"unexpected owner use in "+path);
                ownerUses++;
            }
        }
        Need(ownerUses==6,"owner must have just its declaration and five domain command calls");
        const string illegal="class Leaks { void Bad() { remoteYellowChamberFloor++; a.clientAuraFloor = 7; F(ref remoteYellowChamberFloor, out a.clientAuraFloor); } }";
        Need(Outside(CSharpSyntaxTree.ParseText(illegal,po).GetRoot(),null)==4,"negative control failed");
        Need(core!=null && main!=null && reset!=null,"target partial missing");
        var fields=core.Members.OfType<FieldDeclarationSyntax>().Select(Tokens).ToArray();
        Need(fields.Length==2 && fields.Contains("privateint"+Yellow+"=int.MinValue;") && fields.Contains("privateint"+Aura+"=int.MinValue;"),"private instance defaults");
        Need(core.Members.Count==6 && core.Members.OfType<MethodDeclarationSyntax>().All(m=> m.ReturnType.ToString()=="bool" || m.ReturnType.ToString()=="void"),"Core exposes extra API or mutable data");
        var own=main.Members.OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText=="roomItemFloors"));
        Need(Tokens(own)=="privatereadonly"+Core+"roomItemFloors=new"+Core+"();","owner ownership");
        var app=Method(main,"ApplyYellowChamberTrapPrefix"); var tick=Method(main,"TickRemoteYellowChamberCharmed"); var aura=Method(main,"ClientAuraItemDoAuraPrefix");
        var requestIf=FloorIf(app); var tickIf=FloorIf(tick); var auraIf=FloorIf(aura);
        Need(Tokens(requestIf.Condition)=="__instance.roomItemFloors.EnterYellowChamberFloor(__instance.hostFloorCounter)" &&
             Tokens(tickIf.Condition)=="roomItemFloors.EnterYellowChamberFloor(hostFloorCounter)" &&
             Tokens(auraIf.Condition)=="plugin.roomItemFloors.EnterClientAuraFloor(plugin.myFloor)","caller/source floor changed");
        Need(tick.Body.Statements[1]==tickIf && Tokens(tick.Body.Statements[0])=="if(remoteYellowChamberCharmed.Count==0)return;","empty tick guard must precede floor entry");
        Need(Tokens(app.Body.Statements[app.Body.Statements.IndexOf(requestIf)-1]).Contains("__instance.SendEnvironmentAck(source,EnvironmentAckUnknown,txn,id,0f);returnfalse;"),"request admission order");
        Need(Tokens(aura.Body.Statements[aura.Body.Statements.IndexOf(auraIf)-1]).Contains("owner.CurrentRoom==null)returnfalse;"),"aura admission order");
        Console.WriteLine("Roslyn src={0}; outside reads/writes/ref/out=0; owner declaration+calls=6; negative illegal references detected=4",seen);
        var adapters=reset.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Where(m=>m.ExplicitInterfaceSpecifier!=null && m.ExplicitInterfaceSpecifier.Name.ToString()=="IMasteryWorldResetPort")
            .Select(m=>new[]{"ResetYellowChamberReplicas","ResetClientAura","ClearItemReplicaTargets"}.Contains(m.Identifier.ValueText) ? m.ToString() : "void IMasteryWorldResetPort."+m.Identifier.Text+"() { throw new System.NotSupportedException(); }");
        Need(Method(reset,"ClearMasteryAndHiddenFloorState").Body.Statements.Count(s=>Tokens(s)=="MasteryWorldReset.ClearMasteryWorldReplicas(this);")==1,"missing/duplicate replica reset");
        return File.ReadAllText(worldResetPath)+"namespace EtgMultiplayer {"+core.ToString()+"}"+template.Replace("@owner@",own.ToString()).Replace("@request@",requestIf.ToString()).Replace("@tick@",tick.Body.Statements[0].ToString()+tickIf.ToString()).Replace("@aura@",auraIf.ToString()).Replace("@reset@",String.Join("\n",adapters));
    }
    static MethodDeclarationSyntax Method(ClassDeclarationSyntax c,string name){return c.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText==name);}
    static IfStatementSyntax FloorIf(MethodDeclarationSyntax m){return m.Body.Statements.OfType<IfStatementSyntax>().Single(s=>Tokens(s.Condition).Contains("roomItemFloors."));}
}
'@
    $template = @'
namespace EtgMultiplayer {
    using System;
    using System.Collections.Generic;
    using System.Reflection;
    public sealed class FloorProbe : IMasteryWorldResetPort {
        @owner@
        int hostFloorCounter, myFloor, completedTicks;
        readonly List<string> trace = new List<string>();
        string stop;
        sealed class Buffer {
            internal int Count;
            readonly Action observe;
            internal Buffer(Action observe) { this.observe=observe; }
            internal void Clear() { observe(); Count=0; }
        }
        Buffer remoteYellowChamberCharmed,remoteYellowChamberSlotsScratch,clientAuraPendingDamage,clientAuraLastFlushAt,clientItemReplicaTargets;
        FloorProbe() {
            remoteYellowChamberCharmed=Make("charm"); remoteYellowChamberSlotsScratch=Make("slots");
            clientAuraPendingDamage=Make("damage"); clientAuraLastFlushAt=Make("refresh"); clientItemReplicaTargets=Make("targets");
        }
        Buffer Make(string name) {return new Buffer(delegate {trace.Add(name+":"+Y+":"+A); if(stop==name) throw new InvalidOperationException(name);});}
        int Read(string name){return (int)typeof(RoomItemFloorSentinelsCore).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(roomItemFloors);}
        int Y {get{return Read("remoteYellowChamberFloor");}}
        int A {get{return Read("clientAuraFloor");}}
        static void Request(FloorProbe __instance){@request@}
        void Tick(){@tick@ completedTicks++;}
        static void Aura(FloorProbe plugin){@aura@}
        @reset@
        static void Eq(bool ok,string note){if(!ok)throw new Exception(note);}
        void Trace(string expected) {string actual=String.Join(",",trace.ToArray()); Eq(actual==expected,"expected ["+expected+"] actual ["+actual+"]"); trace.Clear();}
        public static void Run(){
            var p=new FloorProbe(); var q=new FloorProbe(); const int none=int.MinValue;
            Eq(p.Y==none && p.A==none && q.Y==none && q.A==none,"four independent defaults");
            p.hostFloorCounter=none; p.myFloor=none; Request(p); Aura(p); p.Trace("");
            p.hostFloorCounter=9; p.myFloor=3; p.Tick(); Eq(p.Y==none && p.completedTicks==0,"empty tick changes nothing");
            Request(p); p.Trace("charm:9:"+none); Request(p); p.Trace("");
            Aura(p); p.Trace("damage:9:3,refresh:9:3"); Aura(p); p.Trace("");
            p.remoteYellowChamberCharmed.Count=1; p.Tick(); Eq(p.completedTicks==1,"same-floor tick continues"); p.Trace("");
            p.hostFloorCounter=-2; p.Tick(); p.Trace("charm:-2:3"); Eq(p.completedTicks==1,"changed-floor tick returns immediately");
            p.myFloor=0; Aura(p); p.Trace("damage:-2:0,refresh:-2:0");
            q.hostFloorCounter=9; q.myFloor=3; Request(q); Aura(q);
            q.Trace("charm:9:"+none+",damage:9:3,refresh:9:3"); Eq(p.Y==-2 && p.A==0,"inter-instance writes");
            // Observe actual sentinel values at each Clear in the extracted reset method.
            p.stop="slots"; bool threw=false;
            try {MasteryWorldReset.ClearMasteryWorldReplicas(p);} catch(InvalidOperationException e){threw=e.Message=="slots";}
            Eq(threw && p.Y==none && p.A==0,"partial reset must not reset later state");
            p.Trace("charm:"+none+":0,slots:"+none+":0"); p.stop=null;
            Request(p); p.Trace("charm:-2:0"); MasteryWorldReset.ClearMasteryWorldReplicas(p);
            p.Trace("charm:"+none+":0,slots:"+none+":0,damage:"+none+":"+none+",refresh:"+none+":"+none+",targets:"+none+":"+none);
            Eq(p.Y==none && p.A==none && q.Y==9 && q.A==3,"one-instance reset");
            // Re-enter the same pair as before reset; both cleanup paths must re-arm.
            Request(p); Aura(p); p.Trace("charm:-2:"+none+",damage:-2:0,refresh:-2:0");
            Console.WriteLine("C#5 in-memory real Core + 3 production guards + real reset: defaults, floor sources, re-entry, two instances, clear/return and interrupted reset order PASS");
        }
    }
}
'@
    $src = (Get-Item -LiteralPath (Join-Path (Split-Path $PSScriptRoot -Parent) 'src')).FullName
    $inspect = $audit.GetType('SentinelsAudit')
    $projection = $inspect::Project($src,$template)
    $probe = (Compile $projection).GetType('EtgMultiplayer.FloorProbe')
    $probe::Run()
    Write-Output 'PASS T3-P2-W6-09'
    exit 0
} catch { [Console]::Error.WriteLine($_.Exception.ToString()); exit 1 }
