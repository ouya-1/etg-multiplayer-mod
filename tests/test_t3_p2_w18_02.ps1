#requires -Version 7.0
# #2800: offline only. Parse src; compile the selected production C#5 members and caller slices in memory.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$src = Get-Item -LiteralPath (Join-Path $root 'src') -Force
if ($src.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked src' }
$entries = @(Get-ChildItem -LiteralPath $src.FullName -Recurse -Force)
if ($entries | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) { throw 'Linked source entry' }
$files = @($entries | Where-Object { !$_.PSIsContainer -and $_.Extension -eq '.cs' })
$roslyn = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($dll in $roslyn) { Add-Type -Path $dll }
Add-Type -ReferencedAssemblies ($roslyn + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W1802Audit
{
    const string P="EtgMultiplayerPlugin", C="LocalRecoveryVitalsCore", O="localRecoveryVitals";
    const string V="Gameplay/ItemsAndOther/Coop/EtgMultiplayerVitals.cs", G="Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostForm.cs",
        R="Gameplay/Combat/EtgMultiplayerGunSoulReset.cs", W="Gameplay/Combat/EtgMultiplayerGunSoulWorldRecovery.cs",
        Y="Gameplay/Combat/EtgMultiplayerGunSoulWorld.cs",
        X="Gameplay/Combat/EtgMultiplayerGunSoulResetOwnershipCore.cs", H="Gameplay/ItemsAndOther/Coop/EtgMultiplayerHeroSacrifice.cs",
        L="Session/EtgMultiplayerLifecycle.cs", M="Session/EtgMultiplayerMidRunJoin.cs", A="Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostEquipment.cs", Q="Session/EtgMultiplayerRecoveryCompletion.cs",
        F="Gameplay/Combat/EtgMultiplayerCombat.cs", Readers="Gameplay/Combat/EtgMultiplayerGunSoulRecovery.cs";
    static readonly string[] fields={"vitalsSendTimer","localGhostSpeed","localGunSoulWaiting"};
    static readonly string[] facades={V,G,R};
    static readonly string[] access={"ReportCountdown","GhostSpeed","GunSoulWaiting"};
    static readonly string[] types={"float","float","bool"};
    static readonly HashSet<string> need=new HashSet<string>(new[]{V,G,R,W,Y,X,H,L,M,A,Q,F});
    static readonly CSharpParseOptions opts=new CSharpParseOptions(LanguageVersion.CSharp5);
    static readonly Dictionary<string,SyntaxNode> roots=new Dictionary<string,SyntaxNode>();
    static readonly Dictionary<string,PropertyDeclarationSyntax> props=new Dictionary<string,PropertyDeclarationSyntax>();
    static readonly HashSet<string> storage=new HashSet<string>();
    static FieldDeclarationSyntax owner;
    static int outsideReads;
    public static int Rules;
    public static string OnlineFlow;
    static void Need(bool ok,string msg) { if(!ok)throw new InvalidOperationException(msg); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t=>t.Text)); }
    static bool Slot(ExpressionSyntax e,SyntaxToken name)
    {
        if(e is ParenthesizedExpressionSyntax) return Slot(((ParenthesizedExpressionSyntax)e).Expression,name);
        var tuple=e as TupleExpressionSyntax;
        if(tuple!=null) return tuple.Arguments.Any(a=>Slot(a.Expression,name));
        var simple=e as SimpleNameSyntax;
        var member=e as MemberAccessExpressionSyntax;
        return (simple!=null && simple.Identifier==name) || (member!=null && member.Name.Identifier==name);
    }
    public static void Scan(string file,string source)
    {
        var tree=CSharpSyntaxTree.ParseText(source,opts,file); var root=tree.GetRoot();
        if(need.Contains(file)) {
            Need(!tree.GetDiagnostics().Any(d=>d.Severity==DiagnosticSeverity.Error),"syntax: "+file);
            roots.Add(file,root);
        }
        foreach(var tr in root.DescendantTrivia().Where(t=>t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!fields.Concat(new[]{O}).Any(f=>tr.ToString().Contains(f)),"unexamined inactive reference: "+file);
        foreach(var tok in root.DescendantTokens()) {
            string name=tok.ValueText;
            int i=Array.IndexOf(fields,name);
            if(i<0 && name!=O) continue;
            var n=tok.Parent; var t=n.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            string loc=file+":"+(tok.GetLocation().GetLineSpan().StartLinePosition.Line+1);
            bool inside=file==V && t!=null && t.Identifier.ValueText==C && t.Parent is ClassDeclarationSyntax
                && ((ClassDeclarationSyntax)t.Parent).Identifier.ValueText==P;
            if(name==O) {
                var decl=n as VariableDeclaratorSyntax;
                if(decl!=null) {
                    var f=n.Ancestors().OfType<FieldDeclarationSyntax>().Single();
                    Need(file==V && t.Identifier.ValueText==P && owner==null && Flat(f)=="privatereadonly"+C+O+"=new"+C+"();","owner: "+loc);
                    owner=f;
                } else {
                    SyntaxNode receiver=n; var qual=n.Parent as MemberAccessExpressionSyntax;
                    if(qual!=null && qual.Name==n) receiver=qual;
                    var use=receiver.Parent as MemberAccessExpressionSyntax;
                    Need(use!=null && use.Expression==receiver,"owner escape: "+loc);
                }
                continue;
            }
            if(n is VariableDeclaratorSyntax) {
                var f=n.Ancestors().OfType<FieldDeclarationSyntax>().FirstOrDefault();
                Need(inside && f!=null && Flat(f)=="private"+types[i]+name+";" && storage.Add(name),"non-private/duplicate field: "+loc);
            } else if(n is PropertyDeclarationSyntax) {
                var p=(PropertyDeclarationSyntax)n;
                Need(t.Identifier.ValueText==P && file==facades[i] && Flat(p)=="private"+types[i]+name+"{get{return"+O+"."+access[i]+";}}","mutable/wrong facade: "+loc);
                props.Add(name,p);
            } else {
                if(file==Readers) {Need(i==2,"unexpected external read: "+loc);outsideReads++;}
                foreach(var a in n.Ancestors()) {
                    var arg=a as ArgumentSyntax; var rr=a as RefExpressionSyntax; var pre=a as PrefixUnaryExpressionSyntax;
                    var post=a as PostfixUnaryExpressionSyntax; var set=a as AssignmentExpressionSyntax;
                    Need(!(arg!=null && arg.RefKindKeyword.RawKind!=0 && Slot(arg.Expression,tok)) && !(rr!=null && Slot(rr.Expression,tok))
                        && !(pre!=null && pre.IsKind(SyntaxKind.AddressOfExpression) && Slot(pre.Operand,tok)),"ref/out escape: "+loc);
                    if(!inside) Need(!(set!=null && Slot(set.Left,tok)) && !(pre!=null && (pre.IsKind(SyntaxKind.PreIncrementExpression)||pre.IsKind(SyntaxKind.PreDecrementExpression)) && Slot(pre.Operand,tok))
                        && !(post!=null && (post.IsKind(SyntaxKind.PostIncrementExpression)||post.IsKind(SyntaxKind.PostDecrementExpression)) && Slot(post.Operand,tok)),"external write: "+loc);
                }
            }
        }
    }
    public static int NegativeControls()
    {
        string[] bad={"x.vitalsSendTimer=0f;","x.vitalsSendTimer-=dt;","++x.localGhostSpeed;","x.localGhostSpeed--;","F(ref x.localGunSoulWaiting);","F(out x.vitalsSendTimer);"};
        for(int i=0;i<bad.Length;i++) {
            bool rejected=false; try {Scan("negative.cs","class Outside{void Test(){"+bad[i]+"}}");}
            catch(InvalidOperationException ex){rejected=ex.Message.StartsWith(i<4?"external write:":"ref/out escape:",StringComparison.Ordinal);}
            Need(rejected,"negative escaped: "+bad[i]);
        }
        return bad.Length;
    }
    static MethodDeclarationSyntax Method(string file,string name) {
        return roots[file].DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText==name);
    }
    static IfStatementSyntax Branch(MethodDeclarationSyntax m,string cond) {
        return m.DescendantNodes().OfType<IfStatementSyntax>().Single(s=>Flat(s.Condition)==cond);
    }
    static void Has(MethodDeclarationSyntax m,params string[] ordered) {
        string text=Flat(m); int pos=0;
        foreach(string s in ordered) {
            int idx=text.IndexOf(s,pos,StringComparison.Ordinal);
            Need(idx>=0,m.Identifier.ValueText+": missing/out of order: "+s); pos=idx+s.Length;
        }
        Rules++;
    }
    // Select complete statements in production order. Project only the scalar state and controlled collaborators.
    static string Pick(BlockSyntax b,params string[] starts) {
        var stmts=b.Statements.Where(s=>starts.Any(p=>Flat(s).StartsWith(p,StringComparison.Ordinal))).ToArray();
        Need(stmts.Length==starts.Length && starts.All(p=>stmts.Count(s=>Flat(s).StartsWith(p,StringComparison.Ordinal))==1),"projection: "+string.Join(",",starts));
        return string.Join("\n",stmts.Select(s=>s.ToString()));
    }
    public static string Project()
    {
        Need(storage.SetEquals(fields) && props.Count==3 && owner!=null && outsideReads==3,"storage/reader inventory");
        var core=roots[V].DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText==C);
        var members=core.Members; var primitive=new[]{"bool","byte","float","void"};
        Need(core.Modifiers.ToString()=="private sealed" && members.OfType<FieldDeclarationSyntax>().Count()==3
            && members.OfType<PropertyDeclarationSyntax>().Count()==3
            && members.OfType<PropertyDeclarationSyntax>().All(p=>primitive.Contains(p.Type.ToString()) && p.AccessorList.Accessors.Count==1 && p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration))
            && members.OfType<MethodDeclarationSyntax>().All(m=>primitive.Contains(m.ReturnType.ToString()) && !m.Modifiers.Any(SyntaxKind.StaticKeyword) && m.ParameterList.Parameters.All(p=>p.Modifiers.Count==0))
            && members.All(m=>m is FieldDeclarationSyntax || m is PropertyDeclarationSyntax || m is MethodDeclarationSyntax),"mutable core surface");
        const string quick="localRecoveryVitals.RequestImmediateReport();", done="localRecoveryVitals.ClearGunSoulWait();";
        var tick=Method(V,"TickPlayerVitals"); var ready=(BlockSyntax)Branch(tick,"LocalVitalsReady()").Statement;
        var cadence=Branch(tick,"localRecoveryVitals.TakeReportTick(dt)");
        var first=((BlockSyntax)cadence.Statement).Statements.First();
        Need(Flat(first)=="byte[]packet=BuildVitalsReportPacket(mySlot);","packet must be built after the cadence gate");
        Has(tick,"if((flags&1)==0)"+done+"flags=teamCloneWaitSlot.ApplyLocalVitals(flags);flags=localRecoveryVitals.ApplyGunSoulWaitFlag(flags);",
            "if(localVitals.sequence==0||","localVitals.statusBits=statusBits;localVitals.sequence++;"+quick+"}if(localRecoveryVitals.TakeReportTick(dt))");
        Has(Method(V,"NoteLocalStatRecalculation"),"NoteLocalStatDirty();if(!sessionStarted)return;if(localVitals.sequence!=0){"+quick+"statRecalcPushes++;}");
        Has(Method(V,"AfterPlayerDamage"),"if(lostHealth==0f&&lostArmor==0f)return;","localVitals.armorLost+=lostArmor;localVitals.sequence++;"+quick);
        Has(Method(L,"ApplyLocalDowning"),"SetLocalDowned(true);if(recordDeath)localVitals.deaths++;localVitals.sequence++;"+quick+"if(recordDeath)player.DeathsThisRun++;ApplyCoopDowningNative(");
        Has(Method(L,"RestoreCoopPlayer"),"((IDisposable)revival).Dispose();}"+done+"ClearCookieRevival();","if(player==null)return;","SetLocalDowned(false);","ReleaseGhostCorpse(IsClient?mySlot:0);localVitals.sequence++;"+quick);
        Has(Method(H,"RunHeroSacrifice"),"heroSacrificeFlow.MarkFinished();localVitals.sequence++;"+quick+"if(!IsClient)","finally{");
        var forward=Method(Y,"TickGunSoulOnlineRecovery"); var online=Method(W,"TickOnline"); var revive=Method(Y,"RevivePlayer");
        Need(Flat(forward.Body)=="{GunSoulWorldRecoveryFlow.TickOnline(newGunSoulWorldRecoveryPort(this));}","wrong online recovery forwarder");
        Has(online,"if(!port.CanTickOnline)return;","if(!port.WorldReady)return;","if(ownResult!=null&&!port.RevivePlayer(player,ownResult))return;","port.MarkResultApplied();");
        Has(revive,"GunSoulRecoverysaved=owner.gunSoulWorldState.gunSoulOnlineRevival;",
            "if(!owner.PrepareGunSoulRecoveryRevival(saved,owner.localVitals.deaths,owner.myFloor,sequence,position,outapplied))returnfalse;owner.gunSoulWorldState.gunSoulOnlineRevival=null;owner."+done,
            "owner.localVitals.sequence++;owner."+quick+"owner.BeginLocalRecovery();owner.ProtectForRecovery();returntrue;}");
        var tryRestore=Method(R,"TryRestorePlayer"); var clearBonfire=Method(R,"ClearPlayerAndBonfire");
        var resetHost=(StructDeclarationSyntax)tryRestore.Parent;
        var localSlot=resetHost.Members.OfType<PropertyDeclarationSyntax>().Single(p=>p.Identifier.ValueText=="LocalSlot");
        Need(Flat(localSlot)=="internalintLocalSlot{get{returnowner.IsClient?owner.mySlot:0;}}","reset host local slot");
        Has(Method(X,"FinishGunSoulReset"),"if(gunSoulReset.frame.selected==host.LocalSlot){if(!host.TryRestorePlayer())returnfalse;host.CommitPersonalRevival(","}elsehost.DownLocalPlayer();");
        Has(tryRestore,"owner."+done+"owner.RestoreCoopPlayer(false);return!owner.localDowned;");
        Has(Method(X,"ClearGunSoulReset"),"gunSoulReset=null;host.ClearPlayerAndBonfire();");
        Has(clearBonfire,"owner."+done+"owner.bonfireRecovery.ForgetObservation();");
        Has(Method(R,"NetworkGunSoulDeathPrefix"),"GameManager.Instance.PrimaryPlayer!=__instance)returntrue;if(!plugin.localRecoveryVitals.TryBeginGunSoulWait())returnfalse;plugin.bonfireRecovery.RememberCursedMaximum(");
        var ghost=Method(G,"GhostDownSpeedPrefix");
        Has(ghost,"if(plugin==null||!plugin.OwnsCoopPlayerDeath(player)||plugin.localDowned||player.healthHaver!=__instance)return;plugin.localRecoveryVitals.SampleGhostSpeed(player);");
        Has(Method(G,"GhostMovementPrefix"),"if(player==null||!IsNetworkGhost(player))returntrue;floatspeed=Instance.localRecoveryVitals.MovementSpeed(player);","*speed;returnfalse;");
        var join=Method(M,"ApplyHostDirectedGhostWait");
        var entering=Branch(join,"!port.LocalDowned&&life.downed&&life.reason==Port.LifeReasonMidRunWait&&life.anchorFloor==port.LocalFloor");
        var sample=Method(A,"SampleGhostSpeed");
        Has(join,"gm.MainCameraController.ForceToPlayerPosition(player);port.SampleGhostSpeed(player);BeginHostDirectedWait();","port.SetLocalDowned(true);port.ApplyCoopDowningNative(");
        Has(sample,"owner.localRecoveryVitals.SampleGhostSpeed(player);");
        var apply=Method(Q,"ApplyClientRecoveryCompletion");var pub=Method(Q,"PublishClientRecoveryCompletion");
        Has(apply,"if(completion.nextDowned){coopLifeReplication.AnchorDownedPlayerAt(life.anchor);localRecoveryVitals.RestoreGhostSpeed(life.ghostSpeed,player);RecoverCoopPitFall(player);");
        Has(pub,"if(completion.journalReceipt!=null)localRecoveryVitals.RestoreJournalWait(completion.after.flags);if(completion.nextDowned){",
            "coopLifeReplication.AnchorDownedPlayerAt(completion.lifeBefore.anchor);localRecoveryVitals.RestoreGhostSpeed(completion.lifeBefore.ghostSpeed,completion.player);","CompleteGunSoulWorldRecovery();"+quick+"completion.completed=true;");
        var native=Method(L,"RestoreCoopPlayerNative"); var floor=Method(L,"PrepareCoopFloorLoad"); var reset=Method(V,"ResetVitalsSession");
        Has(native,"ghostFormPlayer=null;coopLifeReplication.ClearDownAnchor();localRecoveryVitals.ClearGhostSpeed();if(heal)");
        Has(floor,"coopLifeReplication.ClearDownAnchor();localRecoveryVitals.ClearGhostSpeed();wipeHoldSeconds=0f;");
        Has(reset,"vitalsBroadcastTimer=0f;"+quick+"pendingProjectileContacts.Clear();");
        Has(Method(Q,"CaptureClientRecoveryCompletion"),"sendTimer=vitalsSendTimer,");
        Has(Method(Q,"RequireClientRecoveryCompletion"),"&&vitalsSendTimer.Equals(completion.sendTimer)&&");
        Has(Method(V,"BuildVitalsReportPacket"),"ProjectileWire.WriteSingle(packet,16+VitalsRecordSize,localGhostSpeed);returnpacket;");
        var gain=Branch(apply,"completion.nextDowned"); var down=Branch(pub,"completion.nextDowned");
        var multiplier=roots[G].DescendantNodes().OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText=="GhostMovementMultiplier"));
        // Compile the complete real online dispatch and revival, not a reconstructed revivalPending branch.
        var flow=(ClassDeclarationSyntax)online.Parent; var port=(StructDeclarationSyntax)revive.Parent;
        Need(flow.Identifier.ValueText=="GunSoulWorldRecoveryFlow" && flow.Modifiers.ToString()=="internal static" &&
            flow.Parent is NamespaceDeclarationSyntax && ((NamespaceDeclarationSyntax)flow.Parent).Name.ToString()=="EtgMultiplayer" &&
            port.Identifier.ValueText=="GunSoulWorldRecoveryPort" && ((ClassDeclarationSyntax)port.Parent).Identifier.ValueText==P &&
            forward.Parent==port.Parent,"wrong flow/port ownership");
        var flowMembers=flow.Members.Where(m=>m is StructDeclarationSyntax && ((StructDeclarationSyntax)m).Identifier.ValueText=="GunSoulWorldRecoveryBits"
            || m is MethodDeclarationSyntax && new[]{"GunSoulWorldRecoveryWrite","Acknowledgement","TickOnline"}.Contains(((MethodDeclarationSyntax)m).Identifier.ValueText));
        OnlineFlow=flow.WithMembers(SyntaxFactory.List(flowMembers)).NormalizeWhitespace().ToFullString();
        var pm=new List<MemberDeclarationSyntax>();
        foreach(string name in new[]{"owner","PacketMagic","Revision"})
            pm.Add(port.Members.OfType<FieldDeclarationSyntax>().Single(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText==name)));
        pm.Add(port.Members.OfType<ConstructorDeclarationSyntax>().Single());
        foreach(string name in new[]{"State","CanTickOnline","NeedsClientRecovery","RequestAt","WorldReady","Results","HistoryApplied"})
            pm.Add(port.Members.OfType<PropertyDeclarationSyntax>().Single(p=>p.Identifier.ValueText==name));
        foreach(string name in new[]{"Protect","IsOwnResult","RevivePlayer"})
            pm.Add(port.Members.OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText==name));
        string portSource=port.AddModifiers(SyntaxFactory.Token(SyntaxKind.PartialKeyword)).WithMembers(SyntaxFactory.List(pm)).NormalizeWhitespace().ToFullString();
        var chosen=Branch(Method(X,"FinishGunSoulReset"),"gunSoulReset.frame.selected==host.LocalSlot");
        var hero=(BlockSyntax)Method(H,"RunHeroSacrifice").DescendantNodes().OfType<ExpressionStatementSyntax>().Single(s=>Flat(s)=="heroSacrificeFlow.MarkFinished();").Parent;
        var snapshot=Method(Q,"CaptureClientRecoveryCompletion").DescendantNodes().OfType<AssignmentExpressionSyntax>().Single(s=>Flat(s.Left)=="sendTimer" && Flat(s.Right)=="vitalsSendTimer");
        var same=Method(Q,"RequireClientRecoveryCompletion").DescendantNodes().OfType<InvocationExpressionSyntax>().Single(s=>Flat(s)=="vitalsSendTimer.Equals(completion.sendTimer)");
        return core+"\n"+owner+"\n"+string.Join("\n",fields.Select(f=>props[f].ToString()))+"\n"+multiplier+"\n"+Method(F,"IsFinite")+"\n"+Method(G,"ResolveValidGhostSpeed")+"\n"+ghost+
            "\nvoid Join(Life life,PlayerController player){if("+entering.Condition.ToString().Replace("port.LocalDowned","localDowned").Replace("port.LocalFloor","myFloor").Replace("Port.","")+"){"+Pick(sample.Body,"owner.localRecoveryVitals.SampleGhostSpeed(").Replace("owner.","")+"}}"+
            "\nvoid Apply(Completion completion,Life life,PlayerController player){if("+gain.Condition+"){"+Pick((BlockSyntax)gain.Statement,"localRecoveryVitals.RestoreGhostSpeed(")+"}}"+
            "\nvoid Publish(Completion completion){"+Pick(pub.Body,"if(completion.journalReceipt!=null)localRecoveryVitals.RestoreJournalWait(")+
            "if("+down.Condition+"){"+Pick((BlockSyntax)down.Statement,"localRecoveryVitals.RestoreGhostSpeed(")+"}"+Pick(pub.Body,"CompleteGunSoulWorldRecovery(",quick,"completion.completed=")+"}"+
            "\nvoid NativeReset(){"+Pick(native.Body,"coopLifeReplication.ClearDownAnchor(","localRecoveryVitals.ClearGhostSpeed(")+"}"+
            "\nvoid FloorReset(){"+Pick(floor.Body,"coopLifeReplication.ClearDownAnchor(","localRecoveryVitals.ClearGhostSpeed(")+"}"+
            "\nvoid ResetTimers(){"+Pick(reset.Body,"vitalsBroadcastTimer=0f;",quick)+"}"+
            "\nbyte Flags(byte flags){"+Pick(ready,"if((flags&1)==0)","flags=teamCloneWaitSlot.ApplyLocalVitals(","flags=localRecoveryVitals.ApplyGunSoulWaitFlag(")+"return flags;}"+
            "\nvoid Tick(float dt){if("+cadence.Condition+"){"+first+"}}"+
            "\n"+Method(V,"AfterPlayerDamage")+"\n"+Method(V,"NoteLocalStatRecalculation")+
            "\nvoid Down(PlayerController player,bool recordDeath){"+Pick(Method(L,"ApplyLocalDowning").Body,"if(localDowned||","SetLocalDowned(true);","if(recordDeath)localVitals.deaths++;","localVitals.sequence++;",quick,"if(recordDeath)player.DeathsThisRun++;","ApplyCoopDowningNative(")+"}"+
            "\nvoid RestoreAfterLookup(PlayerController player){"+Pick(Method(L,"RestoreCoopPlayer").Body,done,"if(player==null)return;","SetLocalDowned(false);","localVitals.sequence++;",quick)+"}"+
            "\nvoid Hero(){"+Pick(hero,"heroSacrificeFlow.MarkFinished();","localVitals.sequence++;",quick)+"}"+
            "\n"+forward+"\n"+portSource+
            "\nvoid FinishSelected(){if("+chosen.Condition.ToString().Replace("host.LocalSlot","(IsClient ? mySlot : 0)")+"){"+
            Pick(tryRestore.Body,"owner."+done,"owner.RestoreCoopPlayer(false);").Replace("owner.","")+"}}"+
            "\nvoid ResetGun(){"+Pick(Method(X,"ClearGunSoulReset").Body,"gunSoulReset=null;")+
            Pick(clearBonfire.Body,"owner."+done,"owner.bonfireRecovery.ForgetObservation();").Replace("owner.","")+"}"+
            "\nfloat SnapshotTimer(){return "+snapshot.Right+";} bool SnapshotCurrent(Completion completion){return "+same+";}";
    }
}
'@
foreach ($file in $files) {
    $rel = [IO.Path]::GetRelativePath($src.FullName,$file.FullName).Replace('\','/')
    [W1802Audit]::Scan($rel,[IO.File]::ReadAllText($file.FullName))
}
$neg = [W1802Audit]::NegativeControls()
$projection = [W1802Audit]::Project()
$fixture = @'
using System;
using System.Collections.Generic;
using EtgMultiplayer;
using EtgMultiplayerPlugin = W1802Spec;
using GunSoulWorldRecoveryPort = W1802Spec.GunSoulWorldRecoveryPort;
using PlayerController = W1802Spec.PlayerController;
using GameManager = W1802Spec.GameManager;
internal static class Time { internal static float unscaledTime; }
internal static class GunSoulResetWire {
    internal const byte AckMessage = 0xF1;
    internal sealed class Frame { public int cellX,cellY,deaths; public uint sequence; public Guid participant; }
}
public sealed class W1802Spec
{
    public sealed class HealthHaver {public float current,Armor,CursedMaximum;public bool IsDead;public float GetCurrentHealth(){return current;} public float GetMaxHealth(){return current;}}
    internal sealed class PlayerStats {}
    internal sealed class PlayerController {public HealthHaver healthHaver=new HealthHaver();public PlayerStats stats=new PlayerStats();public float sampled;public int calls,DeathsThisRun; public bool IsDarkSoulsHollow,IsFalling; public int GetInstanceID(){return 7;}}
    sealed class PlayerDamageObservation {public float health,armor;}
    sealed class Vitals {public int deaths;public uint sequence;public double damageTaken,armorLost;public float health,maximum,armor;public byte flags;}
    static class Mathf {public static float Max(float a,float b){return Math.Max(a,b);}}
    sealed class Frame {public int selected;}
    sealed class Plan {public Frame frame=new Frame();}
    readonly Vitals localVitals=new Vitals(); Plan gunSoulReset;
    bool IsClient,settlementFinalized,sessionStarted,waitAtPrepare,prepareRevive,waitAtRestore,resetAtForget;
    int statRecalcObserved,statRecalcPushes,dirty,restores,began;
    uint seqAtBegin,seqAtDown,seqAtHero;float countdownAtBegin,countdownAtDown,countdownAtHero;
    void NoteLocalStatDirty(){dirty++;}
    void SetLocalDowned(bool value){localDowned=value;}
    void ApplyCoopDowningNative(PlayerController p,object validate){seqAtDown=localVitals.sequence;countdownAtDown=vitalsSendTimer;}
    void BeginLocalRecovery(){began++;seqAtBegin=localVitals.sequence;countdownAtBegin=vitalsSendTimer;}
    // Native/world collaborators only; the owner, TickOnline and RevivePlayer are production source.
    const uint Magic=0x4D475445; const byte ProtocolRevision=255;
    sealed class GunSoulRecovery { public bool waiting,hollow; public int pendingCursedMaximum; public float cursedMaximum; public uint personalSequence; }
    sealed class GunSoulWorldRecoveryState { public GunSoulRecovery gunSoulOnlineRevival; public bool gunSoulOnlineRevivalFailed; public uint PersonalSequence,HistoryApplied; public float gunSoulWorldRequestAt=1f; }
    sealed class Revival { public bool failed; } Revival gunSoulRecoveryRevival;
    readonly GunSoulWorldRecoveryState gunSoulWorldState=new GunSoulWorldRecoveryState(),gunSoulWorldProgress=new GunSoulWorldRecoveryState();
    readonly List<GunSoulResetWire.Frame> gunSoulRecoveryResults=new List<GunSoulResetWire.Frame>();
    bool gunSoulWorldRecovering=true,gunSoulWorldRecoveryReady=true,clientRecoveryRequired,clientHostResumeRequired;
    readonly Guid participantId=Guid.NewGuid(); int localGunSoulCursedMaximum,coopProtectedPlayerId,prepareCalls,commits,marks;
    PlayerController coopProtectedPlayer; bool coopSavedPreventDamage;
    struct Vector3 { public Vector3(float x,float y,float z){} }
    void ProtectForRecovery(){} void ReleaseGhostCorpse(int slot){}
    internal partial struct GunSoulWorldRecoveryPort {
        internal void TickOnlineWorld(){} internal bool AcceptsResult(GunSoulResetWire.Frame f){return true;}
        internal void MovePlayer(PlayerController p,GunSoulResetWire.Frame f){throw new Exception("unexpected remote result");}
        internal void CommitResult(GunSoulResetWire.Frame f){owner.commits++;} internal void MarkResultApplied(){owner.marks++;}
        internal void Send(byte[] packet){throw new Exception("unexpected ACK before request deadline");}
    }
    void Online(bool ownResult){
        IsClient=true;sessionStarted=true;gunSoulRecoveryResults.Clear();
        if(ownResult)gunSoulRecoveryResults.Add(new GunSoulResetWire.Frame{sequence=1,participant=participantId,deaths=localVitals.deaths});
        TickGunSoulOnlineRecovery();
    }
    bool PrepareGunSoulRecoveryRevival(GunSoulRecovery saved,int deaths,int floor,uint seq,Vector3 position,out uint applied){
        ++prepareCalls;applied=seq;waitAtPrepare=localGunSoulWaiting;return prepareRevive;
    }
    void RestoreCoopPlayer(bool heal){restores++;waitAtRestore=localGunSoulWaiting;}
    internal sealed class GameManager {
        internal bool IsLoadingLevel;
        public static GameManager Instance=new GameManager();
        public static bool HasInstance {get{return Instance!=null;}}
        public PlayerController PrimaryPlayer;
    }
    static W1802Spec Instance;
    bool owns=true, localDowned;
    const int LifeReasonMidRunWait=7; int myFloor=3, mySlot=1;
    sealed class Life {public bool downed; public int reason,anchorFloor; public float ghostSpeed;}
    sealed class After {public byte flags;}
    sealed class Completion {public object journalReceipt; public After after=new After(); public bool nextDowned,completed; public Life lifeBefore; public PlayerController player; public float sendTimer;}
    sealed class Observer {
        readonly W1802Spec p; public Observer(W1802Spec owner){p=owner;}
        public void ClearDownAnchor(){p.speedAtAnchorClear=p.localGhostSpeed;}
        public void ForgetObservation(){p.resetAtForget=p.gunSoulReset==null && !p.localGunSoulWaiting;}
        public void ClearIdentity(){} public void RevokeEligibility(){} public void InheritCoopProtection(bool value){} public void ClearLocalWait(){}
        public void MarkFinished(){p.seqAtHero=p.localVitals.sequence;p.countdownAtHero=p.vitalsSendTimer;}
        public byte ApplyLocalVitals(byte flags){p.waitAtClone=p.localGunSoulWaiting;return p.clone && (flags&1)!=0?(byte)(flags|4):flags;}
    }
    readonly Observer coopLifeReplication,teamCloneWaitSlot,heroSacrificeFlow,bonfireRecovery,clientRecoveryProgress,coopProtection;
    public W1802Spec(){coopLifeReplication=teamCloneWaitSlot=heroSacrificeFlow=bonfireRecovery=clientRecoveryProgress=coopProtection=new Observer(this);}
    bool OwnsCoopPlayerDeath(PlayerController p){return owns && p!=null;}
    static float ComputeLocalGhostSpeed(PlayerController p){p.calls++;return p.sampled;} // native movement sampler boundary
    bool clone,waitAtClone,failWorld,failPacket;
    float speedAtAnchorClear,worldCountdown,packetCountdown,vitalsBroadcastTimer;
    int packets,worlds;
    void CompleteGunSoulWorldRecovery(){worldCountdown=vitalsSendTimer;worlds++;if(failWorld)throw new ApplicationException("world");}
    byte[] BuildVitalsReportPacket(int slot){packetCountdown=vitalsSendTimer;packets++;if(failPacket)throw new ApplicationException("packet");return null;}
    static int checks;
    static void Check(bool ok,string label){checks++;if(!ok)throw new InvalidOperationException("w18-02 "+label);}
'@ + $projection + @'
    public static int Run(){
        var a=new W1802Spec(); var b=new W1802Spec(); var c=a.localRecoveryVitals;
        var p=new PlayerController{sampled=4.25f}; Instance=a; GameManager.Instance.PrimaryPlayer=p;
        Check(!object.ReferenceEquals(c,b.localRecoveryVitals) && a.localGhostSpeed==0f && a.vitalsSendTimer==0f && !a.localGunSoulWaiting,"instance/defaults");
        a.owns=false; GhostDownSpeedPrefix(p.healthHaver);
        a.owns=true; a.localDowned=true; GhostDownSpeedPrefix(p.healthHaver);
        a.localDowned=false; GhostDownSpeedPrefix(new HealthHaver());
        Check(p.calls==0 && a.localGhostSpeed==0f,"pre-down sampling guards");
        GhostDownSpeedPrefix(p.healthHaver); Check(a.localGhostSpeed==4.25f && p.calls==1,"pre-down sampling");
        p.sampled=9f;Check(c.MovementSpeed(p)==4.25f && p.calls==1,"use cached valid speed");
        for(int mask=0;mask<16;mask++) {
            var j=new W1802Spec(); j.localDowned=(mask&1)!=0;
            var life=new Life{downed=(mask&2)==0,reason=(mask&4)==0?LifeReasonMidRunWait:0,anchorFloor=(mask&8)==0?3:2};
            int before=p.calls;j.Join(life,p);Check(p.calls==before+(mask==0?1:0) && j.localGhostSpeed==(mask==0?9f:0f),"midjoin guards");
        }
        a.Join(new Life{downed=true,reason=LifeReasonMidRunWait,anchorFloor=3},p);Check(a.localGhostSpeed==9f,"midjoin resamples");
        float[] invalid={float.NaN,float.PositiveInfinity,float.NegativeInfinity,-1f,0f,0.01f};
        float[] candidates={0.010000001f,27f,float.MaxValue};
        foreach(float f in candidates) {
            int before=p.calls;a.Apply(new Completion{nextDowned=true},new Life{ghostSpeed=f},p);
            Check(a.localGhostSpeed==f && before==p.calls && c.MovementSpeed(p)==f,"finite accepted lazily");
        }
        foreach(float f in invalid) {
            p.sampled=3.25f;int before=p.calls;c.RestoreGhostSpeed(f,p);
            Check(a.localGhostSpeed==3.25f && p.calls==before+1,"invalid reported fallback");
            p.sampled=f;c.RestoreGhostSpeed(0.01f,p);Check(a.localGhostSpeed==7f*1.5f,"invalid computed fallback");
            c.SampleGhostSpeed(p);p.sampled=8f;before=p.calls;
            Check(c.MovementSpeed(p)==8f && a.localGhostSpeed==8f && p.calls==before+1,"invalid sampled movement repaired");
        }
        a.Apply(new Completion{nextDowned=false},new Life{ghostSpeed=19f},p);Check(a.localGhostSpeed==8f,"skip alive recovery");
        Check(c.TryBeginGunSoulWait() && !c.TryBeginGunSoulWait() && a.localGunSoulWaiting,"no reentry");
        a.Tick(0f); Check(a.packets==1 && a.packetCountdown==0.2f && a.vitalsSendTimer==0.2f,"first tick arms before building");
        Check(b.vitalsSendTimer==0f && !b.localGunSoulWaiting && b.localGhostSpeed==0f,"isolated mutated instance");
        a.NativeReset();Check(a.speedAtAnchorClear==8f && a.localGhostSpeed==0f && a.localGunSoulWaiting && a.vitalsSendTimer==0.2f,"anchor first: native");
        p.sampled=12f;c.SampleGhostSpeed(p);a.FloorReset();
        Check(a.speedAtAnchorClear==12f && a.localGhostSpeed==0f && a.localGunSoulWaiting,"anchor first: floor");
        for(int mask=0;mask<4;mask++) for(byte flags=0;flags<32;flags++) {
            c.ClearGunSoulWait(); bool wait=(mask&1)!=0; if(wait)c.TryBeginGunSoulWait();
            a.clone=(mask&2)!=0; bool down=(flags&1)!=0;
            Check(a.Flags(flags)==(byte)(flags|(down&&wait?32:0)|(down&&a.clone?4:0))
              && a.localGunSoulWaiting==(down&&wait) && a.waitAtClone==(down&&wait),"flags and clone order");
        }
        for(int mask=0;mask<16;mask++) {
            c.ClearGunSoulWait();bool was=(mask&1)!=0;if(was)c.TryBeginGunSoulWait();
            bool receipt=(mask&2)!=0, bit=(mask&4)!=0, down=(mask&8)!=0;
            c.ClearGhostSpeed(); c.RequestImmediateReport(); a.Tick(0);
            var pub=new Completion{journalReceipt=receipt?new object():null,nextDowned=down,player=p,lifeBefore=new Life{ghostSpeed=6f}};
            pub.after.flags=(byte)(bit?34:2);int before=a.worlds;a.Publish(pub);
            Check(a.localGunSoulWaiting==(receipt?bit:was) && a.localGhostSpeed==(down?6f:0f),"journal only; downed speed");
            Check(a.worlds==before+1 && a.worldCountdown==0.2f && a.vitalsSendTimer==0f && pub.completed,"publish world first");
        }
        a.Tick(0);a.failWorld=true;var abort=new Completion();
        try{a.Publish(abort);throw new Exception("missing world failure");}catch(ApplicationException){}
        Check(!abort.completed && a.vitalsSendTimer==0.2f,"world failure preserves timer");
        a.failWorld=false;int packets=a.packets;a.Tick(.125f);
        Check(a.packets==packets && a.vitalsSendTimer==.2f-.125f,"decrement before due");
        a.Tick(a.vitalsSendTimer);Check(a.packets==packets+1 && a.vitalsSendTimer==.2f,"exact zero due");
        a.Tick(5f);Check(a.packets==packets+2 && a.vitalsSendTimer==.2f,"no extra catchup");
        c.RequestImmediateReport();a.failPacket=true;
        try{a.Tick(0);throw new Exception("missing packet failure");}catch(ApplicationException){}
        a.failPacket=false;packets=a.packets;a.Tick(0);
        Check(a.packetCountdown==.2f && a.vitalsSendTimer==.2f && a.packets==packets,"assembly failure already armed");
        a.Tick(float.NaN);Check(float.IsNaN(a.vitalsSendTimer) && a.packets==packets,"NaN not due");
        c.RequestImmediateReport();a.Tick(.03f);Check(a.vitalsSendTimer==.2f && a.packets==packets+1,"quick report after change");
        c.ClearGunSoulWait();c.TryBeginGunSoulWait();c.SampleGhostSpeed(p);a.vitalsBroadcastTimer=.75f;
        a.ResetTimers();Check(a.vitalsSendTimer==0f && a.vitalsBroadcastTimer==0f && a.localGhostSpeed==p.sampled && a.localGunSoulWaiting,"session timers only");
        Check(!b.localGunSoulWaiting && b.localGhostSpeed==0f && b.vitalsSendTimer==0f,"peer untouched by resets");
        var e=new W1802Spec();var ecore=e.localRecoveryVitals;e.Tick(0f);
        var snapshot=new Completion{sendTimer=e.SnapshotTimer()};Check(snapshot.sendTimer==.2f && e.SnapshotCurrent(snapshot) && e.vitalsSendTimer==.2f,"snapshot read-only");
        var obs=new PlayerDamageObservation{health=3f,armor=1f};p.healthHaver.current=3f;p.healthHaver.Armor=1f;
        e.AfterPlayerDamage(p.healthHaver,obs);Check(e.localVitals.sequence==0 && e.SnapshotCurrent(snapshot),"no damage no quick report");
        p.healthHaver.current=2.5f;p.healthHaver.Armor=0;e.AfterPlayerDamage(p.healthHaver,obs);
        Check(e.localVitals.damageTaken==1 && e.localVitals.armorLost==1 && e.localVitals.sequence==1 && e.vitalsSendTimer==0 && !e.SnapshotCurrent(snapshot),"damage then quick report");
        e.Tick(0f);e.NoteLocalStatRecalculation(new PlayerStats(),p);Check(e.dirty==0 && e.statRecalcObserved==0 && e.vitalsSendTimer==.2f,"foreign stats ignored");
        e.NoteLocalStatRecalculation(p.stats,p);Check(e.dirty==1 && e.statRecalcPushes==0 && e.vitalsSendTimer==.2f,"stopped session");
        e.sessionStarted=true;e.localVitals.sequence=0;e.NoteLocalStatRecalculation(p.stats,p);
        Check(e.statRecalcObserved==2 && e.statRecalcPushes==0 && e.vitalsSendTimer==.2f,"unpublished stats");
        e.localVitals.sequence=1;e.NoteLocalStatRecalculation(p.stats,p);Check(e.statRecalcPushes==1 && e.vitalsSendTimer==0f,"live stats quick report");
        e.Tick(0);p.healthHaver.IsDead=false;e.Down(p,true);Check(!e.localDowned && e.vitalsSendTimer==.2f,"alive not down");
        p.healthHaver.IsDead=true;e.Down(p,true);
        Check(e.localDowned && e.localVitals.deaths==1 && p.DeathsThisRun==1 && e.seqAtDown==2 && e.countdownAtDown==0f,"down publishes before native");
        e.Tick(0);ecore.TryBeginGunSoulWait();e.RestoreAfterLookup(null);
        Check(!e.localGunSoulWaiting && e.localDowned && e.vitalsSendTimer==.2f && e.localVitals.sequence==2,"missing player clears wait not timer");
        ecore.TryBeginGunSoulWait();e.RestoreAfterLookup(p);Check(!e.localGunSoulWaiting && !e.localDowned && e.vitalsSendTimer==0f && e.localVitals.sequence==3,"revival quick report");
        e.Tick(0);e.Hero();Check(e.seqAtHero==3 && e.countdownAtHero==.2f && e.localVitals.sequence==4 && e.vitalsSendTimer==0f,"hero finish before sequence and timer");
        e.Tick(0);ecore.TryBeginGunSoulWait();e.Online(false);
        Check(e.prepareCalls==0 && e.marks==1 && e.commits==0 && e.localGunSoulWaiting,"absent result skips revival");
        e.Online(true);
        Check(e.prepareCalls==1 && e.marks==1 && e.commits==0 && e.gunSoulWorldState.gunSoulOnlineRevival!=null,"failed prepare leaves receipt and pending revival");
        Check(e.waitAtPrepare && e.localGunSoulWaiting && e.began==0 && e.vitalsSendTimer==.2f,"no online result or prepare failure");
        e.prepareRevive=true;e.Online(true);Check(e.waitAtPrepare && !e.localGunSoulWaiting && e.began==1 && e.seqAtBegin==5 && e.countdownAtBegin==0f,"prepared revival clears wait then reports before begin");
        Check(e.prepareCalls==2 && e.marks==2 && e.commits==1 && e.gunSoulWorldState.gunSoulOnlineRevival==null,"successful retry publishes one result");
        e.gunSoulReset=new Plan();e.IsClient=true;ecore.TryBeginGunSoulWait();e.FinishSelected();
        Check(e.restores==0 && e.localGunSoulWaiting,"other slot remains waiting");
        e.gunSoulReset.frame.selected=e.mySlot;e.FinishSelected();Check(e.restores==1 && !e.waitAtRestore && !e.localGunSoulWaiting,"selected clears before restore");
        ecore.TryBeginGunSoulWait();e.ResetGun();Check(e.resetAtForget && !e.localGunSoulWaiting,"reset plan then wait then observation");
        return checks;
    }
}
'@
$fixture += [Environment]::NewLine + 'namespace EtgMultiplayer {' + [W1802Audit]::OnlineFlow + '}'
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0219,0649,0414'
$n = [W1802Spec]::Run()
Write-Output "PASS #2800 T3-P2-W18-02 | src=$($files.Count) privateFields=3 externalWrites=0 ref/out=0 mutableEscapes=0 externalGunSoulReads=3 | callerRules=$([W1802Audit]::Rules) negatives=$neg runtime=$n | C#5 in-memory"
