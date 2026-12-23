#requires -Version 7.0
# W10-05: syntax audit plus real camera lease entry points compiled in memory, no Unity dependencies.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$files = @(Get-ChildItem -LiteralPath $root -Recurse -File -Force -Filter '*.cs')
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W1005Audit {
    const string Flag="clientMechCameraApplied", Core="RatMechCameraLeaseCore", Slot="ratMechCameraLease";
    const string Reset="ResetMechLease";
    public static int Writes, Reads, Copies, Slots, Getters, Resets;
    static string Flat(SyntaxNode n) { return String.Concat(n.DescendantTokens().Select(t=>t.Text)); }
    public static SyntaxNode Parse(string s,string path) {
        var tree=CSharpSyntaxTree.ParseText(s,new CSharpParseOptions(LanguageVersion.CSharp5),path);
        var e=tree.GetDiagnostics().FirstOrDefault(x=>x.Severity==DiagnosticSeverity.Error);
        if(e!=null) throw new Exception(e.ToString()); return tree.GetRoot();
    }
    static void Fail(SyntaxToken t,string m) { throw new Exception(m+" "+t.GetLocation().GetLineSpan()); }
    public static void Scan(SyntaxNode root,bool rat,bool resetHost,bool resetFlow) {
        foreach(var tr in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            if(SyntaxFactory.ParseTokens(tr.ToString()).Any(t=>t.ValueText==Flag||t.ValueText==Core||t.ValueText==Slot||t.ValueText==Reset))
                throw new Exception("inactive lease use "+tr.GetLocation().GetLineSpan());
        foreach(var t in root.DescendantTokens().Where(x=>x.ValueText==Flag||x.ValueText==Slot||x.ValueText==Core||x.ValueText==Reset)) {
            var n=t.Parent;
            var owner=n.AncestorsAndSelf().OfType<ClassDeclarationSyntax>().FirstOrDefault();
            var m=n.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().FirstOrDefault();
            var method=m as MethodDeclarationSyntax; string caller=method==null?"":method.Identifier.ValueText;
            var port=n.AncestorsAndSelf().OfType<StructDeclarationSyntax>().FirstOrDefault();
            bool resetAdapter=resetHost && port!=null && port.Identifier.ValueText=="RoomPresentationPort" &&
                port.Parent==owner && owner.Identifier.ValueText=="EtgMultiplayerPlugin" && caller==Reset &&
                Flat(method)=="internalvoid"+Reset+"(){owner."+Slot+".Reset();}";
            if(t.ValueText==Reset) {
                if(n==method && resetAdapter) continue;
                var access=n.Parent as MemberAccessExpressionSyntax;
                var call=access==null?null:access.Parent as InvocationExpressionSyntax;
                if(resetFlow && owner!=null && owner.Identifier.ValueText=="RoomPresentationFlow" && caller=="ResetCameraZoomLeases" &&
                    call!=null && Flat(call)=="p."+Reset+"()") { Resets++; continue; }
                Fail(t,"unexpected reset route");
            }
            if(t.ValueText==Core) {
                if(!rat) Fail(t,"extra core type or reference");
                if(n==owner) {
                    Copies++;
                    if(Flat(owner).IndexOf("privatesealedclass"+Core+"{")!=0 || owner.Members.Count!=5 ||
                        !owner.Members.All(x=>x is FieldDeclarationSyntax || x is PropertyDeclarationSyntax || x is MethodDeclarationSyntax) ||
                        !owner.Members.OfType<MethodDeclarationSyntax>().All(x=> x.ParameterList.Parameters.Count==0 &&
                            !x.Modifiers.Any(SyntaxKind.StaticKeyword) && (x.ReturnType.ToString()=="bool"||x.ReturnType.ToString()=="void")) ||
                        !owner.Members.OfType<PropertyDeclarationSyntax>().All(x=>Flat(x)=="internalboolApplied{get{return"+Flag+";}}"))
                        Fail(t,"mutable surface or unexpected core shape");
                } else if(!(m is FieldDeclarationSyntax) || Flat(m)!="privatereadonly"+Core+Slot+"=new"+Core+"();")
                    Fail(t,"core escapes the plugin instance");
                continue;
            }
            if(t.ValueText==Slot) {
                if(n is VariableDeclaratorSyntax && rat && Flat(m)=="privatereadonly"+Core+Slot+"=new"+Core+"();") { Slots++; continue; }
                if(resetAdapter) continue; // Only owner.ratMechCameraLease.Reset() in the audited port.
                var ma=n.Parent as MemberAccessExpressionSyntax;
                if(ma==null||ma.Expression!=n) Fail(t,"escaping owner");
                string member=ma.Name.Identifier.ValueText;
                if(rat && member=="Applied" && m is PropertyDeclarationSyntax && Flat(m)=="privatebool"+Flag+"{get{return"+Slot+".Applied;}}") continue;
                if(rat && ma.Parent is InvocationExpressionSyntax && ((member=="TryAcquire"&&caller=="UpdateClientMechCamera")||
                    (member=="TryRelease"&&caller=="ReleaseClientMechCamera"))) continue;
                Fail(t,"unauthorized lease operation");
            }
            if(rat && owner!=null && owner.Identifier.ValueText==Core) {
                if(n is VariableDeclaratorSyntax && Flat(m)=="privatebool"+Flag+";") continue;
                var a=n.Parent as AssignmentExpressionSyntax;
                if(a!=null && a.Left==n && ((caller=="TryAcquire"&&Flat(a)==Flag+"=true") ||
                    ((caller=="TryRelease"||caller=="Reset")&&Flat(a)==Flag+"=false"))) { Writes++; continue; }
                if(n.Parent is ReturnStatementSyntax && m is PropertyDeclarationSyntax) continue;
                if((caller=="TryAcquire"||caller=="TryRelease") && (n.Parent is IfStatementSyntax || n.Parent.IsKind(SyntaxKind.LogicalNotExpression))) continue;
                Fail(t,"unexpected raw core use");
            }
            if(n is PropertyDeclarationSyntax && rat && Flat(n)=="privatebool"+Flag+"{get{return"+Slot+".Applied;}}") { Getters++; continue; }
            if(!(n is IdentifierNameSyntax) || owner==null || owner.Identifier.ValueText!="EtgMultiplayerPlugin") Fail(t,"unowned declaration");
            foreach(var anc in n.Ancestors()) {
                var a=anc as AssignmentExpressionSyntax; var arg=anc as ArgumentSyntax;
                if((a!=null&&a.Left.Span.Contains(n.Span)) || (arg!=null&&arg.RefKindKeyword.RawKind!=0) || anc is RefExpressionSyntax ||
                    anc.IsKind(SyntaxKind.PreIncrementExpression)||anc.IsKind(SyntaxKind.PreDecrementExpression)||
                    anc.IsKind(SyntaxKind.PostIncrementExpression)||anc.IsKind(SyntaxKind.PostDecrementExpression)||
                    anc.IsKind(SyntaxKind.MakeRefExpression)||anc.IsKind(SyntaxKind.AddressOfExpression)) Fail(t,"outside write/escape");
                if(anc is StatementSyntax || anc is MemberDeclarationSyntax) break;
            }
            Reads++;
        }
    }
    public static string Members(SyntaxNode root,string type,string[] names) {
        var p=root.DescendantNodes().OfType<TypeDeclarationSyntax>().Single(c=>c.Identifier.ValueText==type);
        if(type=="RoomPresentationFlow" && (!(p.Parent is NamespaceDeclarationSyntax) ||
            ((NamespaceDeclarationSyntax)p.Parent).Name.ToString()!="EtgMultiplayer" || p.Modifiers.ToString()!="internal static"))
            throw new Exception("expected standalone room flow");
        if((type=="RoomPresentationPort" || type=="RoomPresentationState") && (!(p.Parent is ClassDeclarationSyntax) ||
            ((ClassDeclarationSyntax)p.Parent).Identifier.ValueText!="EtgMultiplayerPlugin")) throw new Exception("wrong room owner");
        var selected=names.Select(key=>p.Members.Single(m=>(m is ClassDeclarationSyntax && ((ClassDeclarationSyntax)m).Identifier.ValueText==key) ||
            (m is ConstructorDeclarationSyntax && ((ConstructorDeclarationSyntax)m).Identifier.ValueText==key) ||
            (m is FieldDeclarationSyntax && ((FieldDeclarationSyntax)m).Declaration.Variables.Any(v=>v.Identifier.ValueText==key)) ||
            (m is PropertyDeclarationSyntax && ((PropertyDeclarationSyntax)m).Identifier.ValueText==key) ||
            (m is MethodDeclarationSyntax && ((MethodDeclarationSyntax)m).Identifier.ValueText==key))).ToArray();
        return type=="EtgMultiplayerPlugin" ? String.Join("\n",selected.Select(m=>m.ToString())) : p.WithMembers(SyntaxFactory.List(selected)).ToString();
    }
}
'@
$ratPath = [IO.Path]::GetFullPath((Join-Path $root 'Gameplay/Combat/EtgMultiplayerRatBossRooms.cs'))
$zoomPath = [IO.Path]::GetFullPath((Join-Path $root 'Presentation/EtgMultiplayerCameraZoom.cs'))
$roomPath = [IO.Path]::GetFullPath((Join-Path $root 'World/EtgMultiplayerRoomPresentation.cs'))
$hostPath = [IO.Path]::GetFullPath((Join-Path $root 'World/EtgMultiplayerRoomMusic.cs'))
foreach ($f in $files) {
    $tree=[W1005Audit]::Parse([IO.File]::ReadAllText($f.FullName),$f.FullName)
    [W1005Audit]::Scan($tree,($f.FullName -eq $ratPath),($f.FullName -eq $hostPath),($f.FullName -eq $roomPath))
    if($f.FullName -eq $ratPath){$rat=[W1005Audit]::Members($tree,'EtgMultiplayerPlugin',@('RatMechCameraLeaseCore','ratMechCameraLease','clientMechCameraApplied','UpdateClientMechCamera','ReleaseClientMechCamera'))}
    if($f.FullName -eq $zoomPath){$zoomDomain=$tree.ToFullString()}
    if($f.FullName -eq $roomPath){$roomFlow=[W1005Audit]::Members($tree,'RoomPresentationFlow',@('LocalZoomBaselineTarget','ResetCameraZoomLeases'))}
    if($f.FullName -eq $hostPath){
        $roomOwner=[W1005Audit]::Members($tree,'RoomPresentationState',@('zoom'))
        $roomPort=[W1005Audit]::Members($tree,'RoomPresentationPort',@('owner','RoomPresentationPort','State','ClientMechCameraApplied','BossCombatViewLeaseApplied','ReleaseMechCamera','ReleaseCombatView','ResetCombatView','ResetMechLease'))
        $zoomHost=[W1005Audit]::Members($tree,'EtgMultiplayerPlugin',@('roomPresentationState','activeZoomLeases','ZoomLeaseRatMech','LocalZoomBaselineTarget','ResetCameraZoomLeases'))
    }
}
if(!$rat -or !$zoomDomain -or !$roomOwner -or !$zoomHost -or !$roomPort -or !$roomFlow -or [W1005Audit]::Resets -ne 1 -or [W1005Audit]::Writes -ne 3 -or [W1005Audit]::Copies -ne 1 -or [W1005Audit]::Slots -ne 1 -or [W1005Audit]::Getters -ne 1) {throw 'lease ownership audit failed'}
$neg=0
foreach ($bad in 'clientMechCameraApplied=true;', 'other.clientMechCameraApplied &= false;', 'Pass(ref clientMechCameraApplied);','Pass(out other.clientMechCameraApplied);','var stolen=ratMechCameraLease;', 'owner.ratMechCameraLease.Reset();', 'p.ResetMechLease();') {
    $blocked=$false
    try { [W1005Audit]::Scan([W1005Audit]::Parse("partial class EtgMultiplayerPlugin {void Bad(){ $bad }}",'negative.cs'),$false,$false,$false) }
    catch { if($_.Exception.ToString() -notmatch 'outside write/escape|escaping owner|unexpected reset route'){throw}; $blocked=$true }
    if(!$blocked){throw "missed negative $bad"}; $neg++
}
# Mechanics/ordering use the exact three production methods. Only game/camera boundaries are spies.
$fixture=@"
using System;
using System.Collections.Generic;
using W1005;
$zoomDomain
namespace UnityEngine {
    static class Mathf {internal static float Abs(float f){return Math.Abs(f);} internal static float Min(float a,float b){return Math.Min(a,b);}
        internal static float Max(float a,float b){return Math.Max(a,b);} internal static float Clamp(float f,float lo,float hi){return Math.Min(hi,Math.Max(f,lo));}}
    static class Time {internal const float unscaledTime=20f;}
}
namespace EtgMultiplayer {
using RoomPresentationPort = W1005.EtgMultiplayerPlugin.RoomPresentationPort;
$roomFlow
}
namespace W1005 {
using EtgMultiplayer;
class CameraController {
    internal float OverrideZoomScale=1f,CurrentZoomScale=1f; internal bool ManualControl; bool locked;
    internal bool LockToRoom { get{return locked;} set{locked=value;EtgMultiplayerPlugin.Event(value?"lock":"unlock");} }
    internal void SetZoomScaleImmediate(float value){OverrideZoomScale=CurrentZoomScale=value;}
}
class GameManager {internal static GameManager Instance=new GameManager(); internal static bool HasInstance {get{return Instance!=null;}}
    internal CameraController MainCameraController=new CameraController();internal bool IsLoadingLevel;}
class Pixelator {internal static Pixelator Instance; internal static bool HasInstance {get{return Instance!=null;}}}
public class EtgMultiplayerPlugin {
$rat
$roomOwner
$roomPort
$zoomHost
    static readonly List<string> log=new List<string>(); static EtgMultiplayerPlugin watching;
    internal static void Event(string name){log.Add(name+":"+(watching.clientMechCameraApplied?"1":"0"));}
    static void Expect(string s){var actual=String.Join(",",log.ToArray()); log.Clear(); if(actual!=s)throw new Exception("expected "+s+" got "+actual);}
    static void Check(bool b,string s){if(!b) throw new Exception(s);}
    static class Projectile {internal static void SetGlobalProjectileDepth(float f){Check(f==4f,"depth");Event("depth");}
        internal static void ResetGlobalProjectileDepth(){Event("undepth");}}
    static class BasicBeamController {internal static void SetGlobalBeamHeight(float f){Check(f==4f,"beam");Event("beam");}
        internal static void ResetGlobalBeamHeight(){Event("unbeam");}}
    class Focus {internal void Clear(){Event("focus");}}
    class Mini {internal bool IsActive;}
    class Boss {internal void ResetCombatView(){Check(watching.activeZoomLeases==0,"clear zoom mask before boss reset");Event("bossreset");
        // Reacquire in this boundary only during the designated fault-injection trial:
        // final cleanup must still clear a lease reintroduced by another lease's reset.
        if(watching.reenter){watching.reenter=false;watching.UpdateClientMechCamera();} } }
    readonly Focus clientBossFocus=new Focus();readonly Mini minigameAuthority=new Mini();readonly Boss bossRoomViewLease=new Boss();
    bool applicationQuitting,clientBossIntro,bossCombatViewLeaseApplied,want,reenter,fault;
    bool ShouldHoldClientMechCamera(){return want;} bool IsParallelPunchoutActive(){return false;}
    void ApplyZoomLeaseRelative(int lease,CameraController c,float target,float current,bool a,bool b){
        Check(lease==16&&target==0.66f&&current==0.66f&&a&&b,"relative zoom"); Event("zoom");if(fault)throw new ApplicationException();c.OverrideZoomScale=target;}
    void ReleaseZoomLease(int lease,CameraController cam,bool immediate,bool skip){Check(lease==16&&immediate,"release");Event(skip?"skip":"restore");}
    void ReleaseBossCombatViewLease(GameManager gm,bool arg){Check(!arg,"boss release");Event("bossrelease");}
    public static void Run(){
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();watching=a;
        Check(!a.clientMechCameraApplied&&!b.clientMechCameraApplied,"defaults");
        a.ReleaseClientMechCamera();Expect("");a.want=true;a.UpdateClientMechCamera();Expect("zoom:1,lock:1,depth:1,beam:1");
        Check(!b.clientMechCameraApplied,"instance isolation");a.UpdateClientMechCamera();Expect("");
        var gm=GameManager.Instance;gm.MainCameraController.OverrideZoomScale=2f;gm.MainCameraController.LockToRoom=false;Expect("unlock:1");
        a.UpdateClientMechCamera();Expect("zoom:1,lock:1");
        a.want=false;a.UpdateClientMechCamera();Expect("focus:0,restore:0,unlock:0,undepth:0,unbeam:0");
        a.ReleaseClientMechCamera();Expect("");
        for(int i=0;i<4;i++){
            a.want=true;a.UpdateClientMechCamera();Expect("zoom:1,lock:1,depth:1,beam:1");
            gm.IsLoadingLevel=i==0;a.clientBossIntro=i==1;a.minigameAuthority.IsActive=i==2;a.applicationQuitting=i==3;
            a.ReleaseClientMechCamera();Expect(i==3?"focus:0":"focus:0,skip:0,undepth:0,unbeam:0");
            gm.IsLoadingLevel=a.clientBossIntro=a.minigameAuthority.IsActive=a.applicationQuitting=false;
        }
        a.fault=true;try{a.UpdateClientMechCamera();throw new Exception("no injected failure");}catch(ApplicationException){}
        Expect("zoom:1");Check(a.clientMechCameraApplied,"exception ordering");a.fault=false;
        a.roomPresentationState.zoom.Acquire(ZoomLeaseRatMech,gm.MainCameraController);
        Check(a.activeZoomLeases==ZoomLeaseRatMech && b.activeZoomLeases==0,"independent zoom masks before reset");
        a.bossCombatViewLeaseApplied=true;a.reenter=true;a.ResetCameraZoomLeases();
        Expect("focus:0,restore:0,unlock:0,undepth:0,unbeam:0,bossrelease:0,bossreset:0,zoom:1,lock:1,depth:1,beam:1");
        // Read the same deadline without changing the production service's private field.
        var cooldown=typeof(CameraZoom.Service).GetField("hostExternalZoomCooldownUntil",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
        Check(!a.clientMechCameraApplied&&!b.clientMechCameraApplied && cooldown!=null &&
            (float)cooldown.GetValue(a.roomPresentationState.zoom)==20.6f && (float)cooldown.GetValue(b.roomPresentationState.zoom)==0f,"final unconditional reset");
    }
}
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
[W1005.EtgMultiplayerPlugin]::Run()
"PASS W10-05: Roslyn C#5 src=$($files.Count) core=$([W1005Audit]::Copies) slot=$([W1005Audit]::Slots) getter=$([W1005Audit]::Getters) coreWrites=$([W1005Audit]::Writes) outsideWrites=0 outsideRefOut=0 reads=$([W1005Audit]::Reads) negative=$neg; in-memory C#5 real update/release/room flow+port reset + two instances, ordering, reentry, faults"
