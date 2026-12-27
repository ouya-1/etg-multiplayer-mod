$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$opt)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors) { throw ($errors -join [Environment]::NewLine) }
    return $tree
}
function Source([string]$name) {
    $files = @(Get-ChildItem (Join-Path $root src) -Recurse -File -Filter $name)
    if ($files.Count -ne 1) { throw "Expected exactly one $name" }
    return [IO.File]::ReadAllText($files[0].FullName)
}
function FindNode($tree,[string]$name) {
    $hits = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($hits.Count -ne 1) { throw "$name occurrences: $($hits.Count)" }
    $hits[0].ToString()
}
$flow = Parse (Source 'EtgMultiplayerStatueTrail.cs')
$hostTree = Parse (Source 'EtgMultiplayerOldKingPresentation.cs')
$flowClass = @($flow.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] })
if ($flowClass.Count -ne 1 -or $flowClass[0].Identifier.ValueText -cne 'StatueTrailFlow' -or $flowClass[0].Modifiers.ToString() -cne 'internal static') { throw 'Service not extracted' }
if (@($flowClass[0].Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] }).Count) { throw 'Service must not own shadow storage' }
$h = $hostTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
$types = @('StatueTrailOwner','StatueTrailView','StatueTrailAssembler','StatueTrailTailState')
$methods = @('BuildStatueTrailFrame','HandleStatueTrail','AcceptStatueTrail','HandleStatueEye','ClearStatueTrailGlow','RetireStatueTrailRenderers','DestroyStatueTrailView')
$projected = foreach ($n in $types + $methods) { ($h.Members | Where-Object { $_.Identifier.ValueText -ceq $n }).ToString() }
$fields = @($h.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -cmatch '^statueTrail' })
if ($fields.Count -ne 8) { throw "Unexpected trail owner count $($fields.Count)" }
foreach ($name in 'SampleStatueEye','DrawStatueEye','DestroyStatueEyeView') { if ((FindNode $hostTree $name) -notmatch 'StatueEyeVisualReplay\.') { throw "old eye binding missing: $name" } }
$draw = FindNode $hostTree 'DrawStatueTrail'
if ($draw -notmatch '(?s)StatueTrailFlow.GetView.*view.sequence == frame.Sequence.*node parameters rejected.*line.SetPositions.*view.sequence = frame.Sequence') { throw 'render admission/duplicate gate/order' }
$projected += $fields | ForEach-Object { $_.ToString() }
$resource = FindNode (Parse (Source 'EtgMultiplayerStatueTrailResources.cs')) 'Node'
$newer = FindNode (Parse (Source 'EtgMultiplayerBossChildrenWire.cs')) 'IsNewer'
$fixture = @"
using System;
using System.Collections.Generic;
using UnityEngine;
public class AIActor {}
public class BossStatueController {}
namespace UnityEngine {
    public class LineRenderer { public int positionCount=2; public bool enabled=true; }
    public class GameObject {
        public bool dead; public LineRenderer line=new LineRenderer();
        public T[] GetComponentsInChildren<T>(bool hidden) { return (T[])(object)new LineRenderer[] {line}; }
    }
    public static class Object { public static void Destroy(GameObject go) { go.dead=true; } }
    public static class Time { public static float unscaledTime=12f; }
}
namespace EtgMultiplayer {
    internal static class BossChildrenWire { $newer }
    internal class StatueTrailResources { $resource }
    public partial class EtgMultiplayerPlugin {
        $($projected -join [Environment]::NewLine)
        private class EyeTail { public int statueEyeReceived; }
        private readonly EyeTail statueEyeTailState=new EyeTail();
        private readonly BeholsterChargeWire.Replay statueEyeReplay=new BeholsterChargeWire.Replay();
        private const byte ProtocolRevision=WireProtocol.Revision;
        private bool IsClient=true, sessionStarted=true, tomb;
        private bool IsEnemyTombstoned(ushort id) { return tomb; }
        private void LogBoth(string message) {}
        private static int checks;
        private static void Check(bool x,string label) { if(!x) throw new Exception(label); checks++; }
        public static int RunChecks() {
            EtgMultiplayerPlugin a=new EtgMultiplayerPlugin(), b=new EtgMultiplayerPlugin();
            StatueTrailOwner owner=StatueTrailFlow.GetOwner(a.statueTrailOwners,7,new AIActor(),new BossStatueController());
            Check(owner==StatueTrailFlow.GetOwner(a.statueTrailOwners,7,owner.actor,owner.statue),"stable owner");
            StatueTrailOwner first = owner;
            owner = StatueTrailFlow.GetOwner(a.statueTrailOwners, 7, new AIActor(), new BossStatueController());
            Check(owner != null && owner != first, "reused owner id");
            for (int id = 1; id <= StatueTrailWire.MaxOwners; id++) {
                if (id != 7) StatueTrailFlow.GetOwner(a.statueTrailOwners, id, new AIActor(), new BossStatueController());
            }
            Check(a.statueTrailOwners.Count == StatueTrailWire.MaxOwners
                && StatueTrailFlow.GetOwner(a.statueTrailOwners, 7, owner.actor, owner.statue) == owner,
                "full table retains the same actor");
            Check(StatueTrailFlow.GetOwner(a.statueTrailOwners, StatueTrailWire.MaxOwners + 1,
                new AIActor(), new BossStatueController()) == null, "full table rejects a new enemy id");
            owner.level = 3;
            owner.visibleAt = 10f;
            AIActor newActor = new AIActor();
            BossStatueController newStatue = new BossStatueController();
            StatueTrailOwner rebound = StatueTrailFlow.GetOwner(a.statueTrailOwners, 7, newActor, newStatue);
            Check(rebound != null && rebound != owner && rebound.actor == newActor && rebound.statue == newStatue,
                "full table must rebind an existing enemy id to the new actor");
            Check(a.statueTrailOwners.Count == StatueTrailWire.MaxOwners && a.statueTrailOwners[7] == rebound
                && rebound.level == 0 && rebound.visibleAt == 0f, "replacement resets the old trail state in place");
            StatueTrailResources.Node[] nodes=new StatueTrailResources.Node[2];
            for(int i=0;i<2;i++) nodes[i]=new StatueTrailResources.Node {Id=(uint)(11+i),WorldPoints=new float[180],MaterialKey="authored",StartWidth=.2f,EndWidth=.1f,WidthMultiplier=1f,Enabled=true};
            a.statueTrailSequence=4; rebound.level=2;
            StatueTrailWire.Frame frame=a.BuildStatueTrailFrame(7,rebound,nodes,true);
            Check(frame.Sequence==4 && frame.Level==2 && frame.Materials.Length==1 && frame.Trails[1].MaterialIndex==1,"frame binding");
            byte[][] p=StatueTrailWire.Encode(frame,ProtocolRevision);
            Check(p!=null && p.Length==2,"real multipart codec");
            a.IsClient=false; a.HandleStatueEye(p[1]); a.IsClient=true; a.sessionStarted=false; a.HandleStatueEye(p[1]);
            a.sessionStarted=true; a.tomb=true; a.HandleStatueEye(p[1]); a.tomb=false;
            Check(a.statueTrailPending.Count==0,"role, session and tombstone reject before assembly");
            a.HandleStatueEye(p[1]); a.HandleStatueEye(p[1]);
            Check(a.statueTrailPending.Count==1 && a.statueTrailViews.Count==0 && a.statueTrailReplay.Count==0,"partial duplicate invisible");
            a.HandleStatueEye(p[0]);
            Check(a.statueTrailPending.Count==0 && a.statueTrailReplay[7].Frame.Trails.Length==2 && a.statueTrailReplay[7].Frame.Materials[0]=="authored","reorder and atomic completion");
            a.HandleStatueEye(p[0]); Check(a.statueTrailPending.Count==0 && a.statueTrailTailState.statueTrailReceived==1,"completed duplicate rejected");
            frame.Sequence=6; byte[][] next=StatueTrailWire.Encode(frame,ProtocolRevision); a.HandleStatueEye(next[1]);
            frame.Sequence=5; byte[][] stale=StatueTrailWire.Encode(frame,ProtocolRevision); a.HandleStatueEye(stale[0]);
            Check(a.statueTrailPending[7].sequence==6 && a.statueTrailReplay[7].Sequence==4,"stale pending ignored");
            byte[] bad=(byte[])next[0].Clone(); bad[14]=1; a.HandleStatueEye(bad);
            Check(a.statueTrailPending.Count==0 && a.statueTrailReplay[7].Sequence==4,"contradictory header discards partial");
            a.HandleStatueEye(next[1]); a.HandleStatueEye(next[0]); Check(a.statueTrailReplay[7].Sequence==6,"recover valid sequence");
            frame.Sequence=8; byte[][] corrupt=StatueTrailWire.Encode(frame,ProtocolRevision);
            Array.Copy(corrupt[0],20,corrupt[1],20,4); a.HandleStatueEye(corrupt[0]); a.HandleStatueEye(corrupt[1]);
            Check(a.statueTrailPending.Count==0 && a.statueTrailReplay[7].Sequence==6 && a.statueTrailViews.Count==0,"duplicate node IDs rejected before draw");
            BeholsterChargeWire.Frame intro=new BeholsterChargeWire.Frame { Enemy=7,Sequence=2, Sprites=new [] { new BeholsterChargeWire.Sprite { Id=1,Collection=123,Kind=1,Frame=48,X=11,Y=12 } } };
            a.HandleStatueEye(StatueEyeWire.Encode(intro,ProtocolRevision));
            Check(a.statueEyeTailState.statueEyeReceived==1 && a.statueTrailReplay[7].Sequence==6,"eye variant separate");
            StatueTrailView v=StatueTrailFlow.GetView(a.statueTrailViews,7,owner.actor,2);
            GameObject old=v.staging=new GameObject();
            Check(v==StatueTrailFlow.GetView(a.statueTrailViews,7,owner.actor,2) && !old.dead,"same owner retains view");
            v=StatueTrailFlow.GetView(a.statueTrailViews,7,new AIActor(),2);
            Check(old.dead && old.line.positionCount==0 && !old.line.enabled,"old renderer retired on ownership change");
            GameObject replacement=v.staging=new GameObject();
            a.HandleStatueEye(corrupt[0]); a.ClearStatueTrailGlow();
            Check(replacement.dead && !replacement.line.enabled && replacement.line.positionCount==0 && a.statueTrailViews.Count==0 && a.statueTrailReplay.Count==0 && a.statueTrailOwners.Count==0 && a.statueTrailPending.Count==0 && a.statueTrailTailState.statueTrailEpoch==1,"clear retires pending, replay, owners and live renderer");
            a.statueTrailTailState.statueTrailAt = 4f;
            a.ClearStatueTrailGlow();
            Check(a.statueTrailTailState.statueTrailEpoch == 2 && a.statueTrailTailState.statueTrailAt == 0f
                && a.statueTrailSequence == 4, "repeated clear resets timing and preserves sequence");
            Check(b.statueTrailTailState.statueTrailEpoch==0 && b.statueTrailReplay.Count==0,"two-instance isolation");

            foreach (float delay in new float[] { 0.34f, 0.35f, 0.36f }) {
                var client = new EtgMultiplayerPlugin();
                Time.unscaledTime = 0f;
                client.HandleStatueEye(p[1]);
                Time.unscaledTime = 0.25f;
                client.HandleStatueEye(p[1]); // A duplicate cannot extend the first chunk's lifetime.
                Time.unscaledTime = delay;
                client.HandleStatueEye(p[0]);
                if (delay > 0.35f) {
                    Check(client.statueTrailReplay.Count == 0 && client.statueTrailTailState.statueTrailReceived == 0,
                        "late chunk completed an expired trail before cleanup");
                    Time.unscaledTime = 0.6f;
                    client.HandleStatueEye(p[1]);
                }
                Check(client.statueTrailReplay[7].Sequence == 4 && client.statueTrailReplay[7].At == Time.unscaledTime
                    && client.statueTrailTailState.statueTrailReceived == 1 && client.statueTrailPending.Count == 0,
                    "fresh pair must publish once at completion, delay=" + delay);
            }
            return checks;
        }
    }
}
"@
$trees = [System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$trees.Add($flow); $trees.Add((Parse $fixture))
foreach ($n in 'ProjectileWire','StatueTrailWire','StatueEyeWire','BeholsterChargeWire','Protocol','ReliableStream') { $trees.Add((Parse (Source ("EtgMultiplayer"+$n+".cs")))) }
$refs=[System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator) | Select-Object -Unique)) { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$comp=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W18StatueTrail',$trees,$refs,$options)
$stream=[IO.MemoryStream]::new()
$result=$comp.Emit($stream)
if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
$assembly=[Reflection.Assembly]::Load($stream.ToArray())
$n=$assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('RunChecks').Invoke($null,$null)
"PASS W18-09: C#5 parser, in-memory real wire/flow, $n runtime checks; Unity resource release uses doubles."
