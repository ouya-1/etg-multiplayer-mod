#requires -Version 7
# #2752: run the actual frame producers/clear paths against in-memory game and transport boundaries.
$ErrorActionPreference = 'Stop'
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W1104Audit {
    const string Raw="blackHoleSequence", Core="BlackHolePresentationSequenceCore", Handle="blackHoleFrames";
    const string Presentation="Presentation/EtgMultiplayerBlackHolePresentation.cs", Authority="Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBlackHoleAuthority.cs";
    static readonly CSharpParseOptions Options=new CSharpParseOptions(LanguageVersion.CSharp5);
    public static readonly List<string> Parts=new List<string>();
    public static readonly HashSet<string> Sites=new HashSet<string>();
    public static int Fields,Writes,Handles;
    static void Need(bool pass,string why){if(!pass)throw new Exception(why);}
    public static void Scan(string file,string text){
        var tree=CSharpSyntaxTree.ParseText(text,Options);
        var root=tree.GetRoot();
        bool presentation=file==Presentation, authority=file==Authority;
        foreach(var t in root.DescendantTokens()){
            if(!t.IsKind(SyntaxKind.IdentifierToken))continue;
            string name=t.ValueText;
            if(name!=Raw && name!=Handle)continue;
            var type=t.Parent.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            var v=t.Parent as VariableDeclaratorSyntax;
            if(name==Raw){
                Need(presentation && type!=null && type.Identifier.ValueText==Core &&
                    type.Parent is ClassDeclarationSyntax && ((ClassDeclarationSyntax)type.Parent).Identifier.ValueText=="EtgMultiplayerPlugin","external raw access: "+file);
                if(v!=null){
                    var f=v.Parent.Parent as FieldDeclarationSyntax;
                    Need(f!=null && f.Modifiers.Any(SyntaxKind.PrivateKeyword) && !f.Modifiers.Any(SyntaxKind.StaticKeyword)
                        && f.Declaration.Type.ToString()=="uint","raw counter storage: "+file);
                    Fields++;
                }else{
                    Need(t.Parent is IdentifierNameSyntax && t.Parent.Parent.IsKind(SyntaxKind.PreIncrementExpression)
                        && t.Parent.Parent.Parent is ReturnStatementSyntax,"raw write/ref/out outside preincrement return: "+file);
                    Writes++;
                }
            }else if(v!=null){
                var f=v.Parent.Parent as FieldDeclarationSyntax;
                Need(presentation && type.Identifier.ValueText=="EtgMultiplayerPlugin" && f!=null &&
                    f.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) && f.Modifiers.Any(SyntaxKind.PrivateKeyword) &&
                    !f.Modifiers.Any(SyntaxKind.StaticKeyword) && f.Declaration.Type.ToString()==Core,"sequence owner must be private, per instance and readonly");
                Handles++;
            }else{
                var call=t.Parent.Ancestors().OfType<InvocationExpressionSyntax>().FirstOrDefault();
                var member=call==null ? null : call.Expression as MemberAccessExpressionSyntax;
                var assignment=call==null ? null : call.Parent as AssignmentExpressionSyntax;
                var method=t.Parent.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                Need(member!=null && member.Name.Identifier.ValueText=="NextFrame" && assignment!=null && assignment.Right==call &&
                    assignment.Left.ToString()=="Sequence" && assignment.Parent.IsKind(SyntaxKind.ObjectInitializerExpression) && method!=null,"sequence owner escaped or call moved out of frame: "+file);
                string m=method.Identifier.ValueText;
                Need(((presentation && (m=="BlackHoleLateUpdatePostfix" || m=="EndBlackHoleSource")) ||
                    (authority && m=="ReportBlackHolePlanets")) && Sites.Add(m),"unexpected/duplicate frame producer: "+file+" "+m);
            }
        }
        foreach(var tr in root.DescendantTrivia().Where(x=>x.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!SyntaxFactory.ParseTokens(tr.ToString()).Any(t=>t.IsKind(SyntaxKind.IdentifierToken) && (t.ValueText==Raw || t.ValueText==Handle)),"uninspected conditional sequence access: "+file);
        if(!presentation && !authority)return;
        Need(!tree.GetDiagnostics().Any(d=>d.Severity==DiagnosticSeverity.Error),"C#5 parse: "+file);
        var plugin=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(t=>t.Identifier.ValueText=="EtgMultiplayerPlugin");
        foreach(var m in plugin.Members){
            var c=m as ClassDeclarationSyntax;var f=m as FieldDeclarationSyntax;var method=m as MethodDeclarationSyntax;
            if((c!=null && new[]{Core,"BlackHoleSource"}.Contains(c.Identifier.ValueText)) ||
               (f!=null && f.Declaration.Variables.Any(v=>new[]{Handle,"blackHoleInstance","blackHoleSources"}.Contains(v.Identifier.ValueText))) ||
               (method!=null && new[]{"BlackHoleLateUpdatePostfix","EndBlackHoleSource","ReportBlackHolePlanets","ClearBlackHolePresentation","ClearBlackHolePresentationSlot"}.Contains(method.Identifier.ValueText)))
                Parts.Add(m.ToString());
        }
    }
}
'@
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs')
foreach ($file in $files) {
    [W1104Audit]::Scan([IO.Path]::GetRelativePath($src,$file.FullName).Replace('\','/'), [IO.File]::ReadAllText($file.FullName))
}
if ([W1104Audit]::Fields -ne 1 -or [W1104Audit]::Writes -ne 1 -or [W1104Audit]::Handles -ne 1 -or [W1104Audit]::Sites.Count -ne 3 -or [W1104Audit]::Parts.Count -ne 10) { throw 'incomplete production ownership/projection' }
$neg = 0
foreach ($bad in 'p.blackHoleSequence=9;', '++p.blackHoleSequence;', 'p.blackHoleSequence+=2;', 'F(ref p.blackHoleSequence);','F(out p.\u0062lackHoleSequence);') {
    try { [W1104Audit]::Scan('Fault.cs',"class Bad { void Mutate() { $bad } }") }
    catch { if ($_.Exception.ToString() -notlike '*external raw access:*') {throw}; $neg++ }
}
if ($neg -ne 5) { throw "missed negative controls: $neg/5" }
$model = 'using System; using System.Reflection; using System.Collections.Generic; namespace T3W1104 { public class EtgMultiplayerPlugin {' + [Environment]::NewLine + ([W1104Audit]::Parts -join [Environment]::NewLine) + [Environment]::NewLine + @'
// Boundaries only. The sequence core, instance counter, source registry, both clears
// and all three frame-construction methods above are unmodified product source.
public class Material { public float GetFloat(string key){return 0;} }
public class PlayerController {}
public class NativeObject { public bool activeInHierarchy=true; public int UnitCenter,WorldCenter; public object Owner; }
public class BlackHoleDoer {
    public NativeObject gameObject=new NativeObject(),sprite=new NativeObject(),specRigidbody=new NativeObject(),projectile;
    public PlayerController SpawningPlayer=GameManager.Instance.PrimaryPlayer;
    public float radius,gravitationalForce,gravitationalForceActors,damageRadius,damageToEnemiesPerSecond; public bool destroysBullets;
}
class GameManager {public static GameManager Instance=new GameManager(); public bool IsLoadingLevel; public PlayerController PrimaryPlayer=new PlayerController();}
class Time {public static float unscaledTime;}
class BlackHolePresentationWire {
    public struct Frame {
        public byte Slot,OwnerSlot; public uint Instance,Sequence,OwnerBinding,Planets; public int Center,PhysicsCenter;
        public float Strength,TimePulse,RadiusFactor,Radius,RadiusSquared,Gravity,ActorGravity,DamageRadius,EnemyDps;
        public bool CoreActive,DestroysBullets,OuterLimits,PlanetReport,Ended;
    }
    public static Frame Last; public static int Count; public static bool Fail;
    public static byte[] Encode(Frame frame,byte revision){Last=frame;Count++;if(Fail)throw new FormatException();return new byte[0];}
}
class BlackHoleView {public BlackHolePresentationWire.Frame Frame;public uint Binding;public int Planets;public float NextPlanetReport;}
struct BlackHoleTerminals {public void Close(uint binding,uint instance){}}
BlackHoleTerminals[] blackHoleTerminals=new BlackHoleTerminals[4]; List<BlackHoleView> blackHoleActive=new List<BlackHoleView>();
List<int> pendingBlackHoleEnds=new List<int>(),blackHoleViews=new List<int>(),blackHoleRetiredSources=new List<int>(),blackHoleNativeFields=new List<int>();
void RetireBlackHole(BlackHoleView view,bool terminal){blackHoleActive.Remove(view);} void ClearBlackHoleView(BlackHoleView view){}
class Peer {public object handle;}
Peer PlayerShotPeer(byte slot){return null;} // host report with no destination
const byte ProtocolRevision=255; const float ProjectileSnapshotInterval=0.25f,GameplayHeartbeatInterval=0.5f;
static EtgMultiplayerPlugin Instance; bool sessionStarted=true,ClientRecoveryBlocked,IsClient; byte mySlot=1;object manualPeer;int attempts;
bool SendWorldPacket(byte[] bytes,object peer){attempts++;return false;} bool BroadcastWorldPacket(byte[] bytes){attempts++;return false;}
void Sample(BlackHoleDoer source,float time,bool active){Instance=this;Time.unscaledTime=time;BlackHoleLateUpdatePostfix(source,new Material(),1,false,active);}
static int checks;static void Check(bool yes,string why){if(!yes)throw new Exception(why);checks++;}
static readonly FieldInfo Raw=typeof(BlackHolePresentationSequenceCore).GetField("blackHoleSequence",BindingFlags.NonPublic|BindingFlags.Instance);
uint Current(){return (uint)Raw.GetValue(blackHoleFrames);}
static void Frame(uint seq,uint id,bool end,bool report){
    var f=BlackHolePresentationWire.Last;
    Check(f.Sequence==seq && f.Instance==id && f.Ended==end && f.PlanetReport==report,"frame "+seq+"/"+id+"/"+end+"/"+report);
}
public static int Run(){
    var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();var s=new BlackHoleDoer();var other=new BlackHoleDoer();
    var flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly;
    var methods=typeof(BlackHolePresentationSequenceCore).GetMethods(flags);
    Check(typeof(BlackHolePresentationSequenceCore).GetFields(flags).Length==1 && methods.Length==1 && methods[0].ReturnType==typeof(uint)
        && methods[0].GetParameters().Length==0,"only value-returning command; no mutable views/ref/out");
    Check(!ReferenceEquals(a.blackHoleFrames,b.blackHoleFrames) && a.Current()==0 && b.Current()==0 && a.blackHoleInstance==0 && b.blackHoleInstance==0,"isolated zero defaults");
    a.IsClient=true; a.sessionStarted=false;a.Sample(s,1,false);a.sessionStarted=true;
    Check(a.Current()==0 && a.blackHoleInstance==0 && BlackHolePresentationWire.Count==0,"blocked session created a frame");
    a.Sample(s,1,false);Frame(1,1,false,false);Check(a.Current()==1 && a.attempts==1,"failed client send does not roll back");
    float edge=a.blackHoleSources[s].NextSample;
    a.Sample(s,edge-0.001f,false); Check(a.Current()==1 && a.attempts==1 && BlackHolePresentationWire.Count==1,"same core before sample threshold");
    a.Sample(s,edge,false);Frame(2,1,false,false);
    a.Sample(s,edge,true);Frame(3,1,false,false);Check(BlackHolePresentationWire.Last.CoreActive && a.blackHoleInstance==1,"core change bypasses sampling interval");
    a.EndBlackHoleSource(other);Check(a.Current()==3 && BlackHolePresentationWire.Count==3,"end for an untracked source");
    var view=new BlackHoleView{Frame=new BlackHolePresentationWire.Frame{Instance=77,Slot=2},Binding=33,Planets=4};
    a.IsClient=false;int before=a.attempts;a.ReportBlackHolePlanets(view);Frame(4,77,false,true);
    Check(a.attempts==before && a.Current()==4 && view.NextPlanetReport==edge+GameplayHeartbeatInterval,"host report still consumes without recipient");
    a.EndBlackHoleSource(s);Frame(5,1,true,false);
    a.EndBlackHoleSource(s);Check(!a.blackHoleSources.ContainsKey(s) && a.Current()==5 && BlackHolePresentationWire.Count==5,"end removes source; duplicate end does not advance");
    b.Sample(other,2,false);Frame(1,1,false,false);Check(a.Current()==5 && b.Current()==1,"interleaved instance isolation");
    a.Sample(s,3,false);Frame(6,2,false,false);
    a.ClearBlackHolePresentationSlot(1);Check(a.Current()==6 && a.blackHoleSources.ContainsKey(s),"slot clear must not reset sequence/source");
    a.ClearBlackHolePresentation(false);a.EndBlackHoleSource(s);Check(a.Current()==6 && a.blackHoleInstance==2 && !a.blackHoleSources.ContainsKey(s),"soft clear removes source, not counters");
    a.Sample(s,4,false);Frame(7,3,false,false);a.ClearBlackHolePresentation();
    Check(a.Current()==7 && a.blackHoleInstance==3 && a.blackHoleSources.Count==0 && b.Current()==1,"full reset preserves both counters and other plugin");
    before=a.attempts;BlackHolePresentationWire.Fail=true;
    try{a.ReportBlackHolePlanets(view);throw new Exception("expected encode exception");}catch(FormatException){}finally{BlackHolePresentationWire.Fail=false;}
    Check(a.Current()==8 && a.attempts==before,"sequence is consumed when constructing frame, even before encode completes");
    Raw.SetValue(a.blackHoleFrames,uint.MaxValue-1); // reach rollover without a product reset/seed API
    a.Sample(s,5,false);Frame(uint.MaxValue,4,false,false);a.EndBlackHoleSource(s);Frame(0,4,true,false);
    a.ReportBlackHolePlanets(view);Frame(1,77,false,true);
    Check(a.Current()==1 && a.blackHoleInstance==4 && b.Current()==1 && b.blackHoleInstance==1,"no zero skip or instance-counter coupling");
    return checks;
}
}}
'@
Add-Type -TypeDefinition $model -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
$n = [T3W1104.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W11-04: Roslyn src=$($files.Count); rawFields=1 internalWriters=1 externalWrites/ref/out=0 mutableEscapes=0; frameSites=3; negativeControls=$neg/5; C#5 in-memory assertions=$n."
