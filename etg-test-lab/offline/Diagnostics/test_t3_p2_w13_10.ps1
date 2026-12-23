#requires -Version 7.0
# #2782: syntax audit + in-memory C# 5 projection. No Unity or transport.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$hb = Join-Path $src 'Session/EtgMultiplayerModNetworkHeartbeat.cs'
$session = Join-Path $src 'Session/EtgMultiplayerSession.cs'
$libs = @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') | ForEach-Object { Join-Path $PSHOME $_ }
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class HeartbeatAudit2782 {
    const string Raw = "lastSentIdentity", Core = "HeartbeatIdentityAnnouncementCore", Plugin = "EtgMultiplayerPlugin";
    static SyntaxNode Parse(string s) { return CSharpSyntaxTree.ParseText(s, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot(); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    public static int Fields, Stores, Facades;
    public static void Scan(string s, bool ownerFile) {
        var root = Parse(s);
        foreach (var tr in root.DescendantTrivia())
            if (tr.IsKind(SyntaxKind.DisabledTextTrivia) && SyntaxFactory.ParseTokens(tr.ToString()).Any(t => t.ValueText == Raw))
                throw new InvalidOperationException("inactive raw access");
        foreach (var t in root.DescendantTokens().Where(t => t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == Raw)) {
            var n = t.Parent;
            var c = n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            var outer = c == null ? null : c.Parent as ClassDeclarationSyntax;
            var p = n as PropertyDeclarationSyntax;
            if (ownerFile && c != null && c.Identifier.ValueText == Plugin && p != null &&
                Flat(p) == "privatebytelastSentIdentity{get{returnheartbeatIdentity.LastAnnouncedIdentity;}}") { Facades++; continue; }
            if (!ownerFile || c == null || c.Identifier.ValueText != Core || outer == null || outer.Identifier.ValueText != Plugin)
                throw new InvalidOperationException("external raw access");
            if (n.Ancestors().OfType<ArgumentSyntax>().Any(a => a.RefOrOutKeyword.RawKind != 0) ||
                n.Ancestors().OfType<RefExpressionSyntax>().Any()) throw new InvalidOperationException("raw byref");
            if (n is VariableDeclaratorSyntax) {
                var f = n.Ancestors().OfType<FieldDeclarationSyntax>().Single();
                if (Flat(f) != "privatebytelastSentIdentity=byte.MaxValue;") throw new Exception("invalid field");
                Fields++;
            }
            var set = n.Parent as AssignmentExpressionSyntax;
            if (set != null && set.Left == n) Stores++;
        }
    }
    public static int Tree(string src,string hb) {
        var files = Directory.GetFiles(src,"*.cs",SearchOption.AllDirectories);
        foreach (var file in files) Scan(File.ReadAllText(file),string.Equals(file,hb,StringComparison.OrdinalIgnoreCase));
        return files.Length;
    }
    static System.Collections.Generic.IEnumerable<MemberDeclarationSyntax> Members(string s) {
        return Parse(s).DescendantNodes().OfType<ClassDeclarationSyntax>().Where(c => c.Identifier.ValueText == Plugin).SelectMany(c => c.Members);
    }
    public static string Member(string s,string name) {
        return Members(s).Single(m => { var c = m as ClassDeclarationSyntax; var f = m as FieldDeclarationSyntax; var p = m as PropertyDeclarationSyntax;
            return c != null && c.Identifier.ValueText == name || p != null && p.Identifier.ValueText == name || f != null && f.Declaration.Variables.Any(v => v.Identifier.ValueText == name); }).ToString();
    }
    static MethodDeclarationSyntax Method(string s,string name) { return Members(s).OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText==name); }
    public static string If(string s,string fn,string condition) {
        return Method(s,fn).DescendantNodes().OfType<IfStatementSyntax>().Single(i=>Flat(i.Condition)==condition).ToString();
    }
    public static string Release(string s) {
        var stmts=Method(s,"ClearPeerState").Body.Statements;
        int idx=stmts.IndexOf(stmts.Single(x=>Flat(x)=="sessionAuthority.ReleaseSlot();"));
        if (Flat(stmts[idx+1])!="heartbeatIdentity.ResetForSlotChange();" || Flat(stmts[idx+2])!="rosterAnnouncements.InvalidateReceivedRoster();") throw new Exception("release order");
        return string.Join("\n",stmts.Skip(idx).Take(3).Select(x=>x.ToString()));
    }
    public static void Wiring(string h,string s) {
        if (!Flat(Method(h,"TickSend")).Contains("sendAccumulator+=dt;heartbeatIdentity.AdvanceTime(dt);gameplayHeartbeatTimer+=dt;")) throw new Exception("elapsed clock");
        if (!Flat(Method(s,"TickPeerMaintenance")).Contains("BroadcastRoster();byteannouncedIdentity;if(heartbeatIdentity.TryGetForReplay(outannouncedIdentity))BroadcastPacket(BuildIdentityPacket(0,announcedIdentity,participantId));foreach(")) throw new Exception("roster order");
    }
}
'@
$n = [HeartbeatAudit2782]::Tree($src,$hb)
if ([HeartbeatAudit2782]::Fields -ne 1 -or [HeartbeatAudit2782]::Stores -ne 2 -or [HeartbeatAudit2782]::Facades -ne 1) { throw 'Expected one per-instance private field, two internal stores and one read-only compatibility property' }
$neg=0
foreach ($bad in @('p.lastSentIdentity = 9;', 'p.lastSentIdentity++;', 'F(ref p.@lastSentIdentity);', 'F(out p.lastSentIdentit\u0079);')) {
    try { [HeartbeatAudit2782]::Scan(('class Stranger { void M(){'+$bad+'} }'),$false) }
    catch { if ($_.Exception.GetBaseException().Message -ne 'external raw access') { throw }; $neg++; continue }
    throw "Undetected negative: $bad"
}
try { [HeartbeatAudit2782]::Scan('class EtgMultiplayerPlugin { class HeartbeatIdentityAnnouncementCore { void M(){ F(ref lastSentIdentity); } } }',$true) }
catch { if ($_.Exception.GetBaseException().Message -ne 'raw byref') { throw }; $neg++ }
if ($neg -ne 5) { throw 'Missed byref escape' }
$h=[IO.File]::ReadAllText($hb); $s=[IO.File]::ReadAllText($session)
[HeartbeatAudit2782]::Wiring($h,$s)
$mod=[IO.File]::ReadAllText((Join-Path $src 'Runtime/EtgMultiplayerMod.cs'))
$members=foreach ($name in @('MsgPlayerState','MsgHeartbeat')) { [HeartbeatAudit2782]::Member($mod,$name) }
$core=[HeartbeatAudit2782]::Member($h,'HeartbeatIdentityAnnouncementCore')
$owner=[HeartbeatAudit2782]::Member($h,'heartbeatIdentity')
$facade=[HeartbeatAudit2782]::Member($h,'lastSentIdentity')
$send=[HeartbeatAudit2782]::If($h,'TickSend','heartbeatIdentity.TryBeginAnnouncement(type,ident,outchanged)')
$replay=[HeartbeatAudit2782]::If($s,'TickPeerMaintenance','heartbeatIdentity.TryGetForReplay(outannouncedIdentity)')
$assign=[HeartbeatAudit2782]::If($s,'ApplyAdmittedSlot','mySlot!=data[5]')
$release=[HeartbeatAudit2782]::Release($s)
$code=@"
using System;
using System.Reflection;
using System.Collections.Generic;
public class HeartbeatProjection2782 {
$($members -join [Environment]::NewLine)
$core
$owner
$facade
    private int builds, sends, logs, replayCount, assignments, removals, releases, invalidations;
    private byte mySlot=1, builtSlot, builtIdentity;
    private Guid participantId = Guid.NewGuid();
    private List<int> sendTargets = new List<int> {10,11};
    private HeartbeatProjection2782 sessionAuthority { get { return this; } }
    private HeartbeatProjection2782 rosterAnnouncements { get { return this; } }
    private static int checks;
    static void Check(bool b,string name){if(!b)throw new Exception(name);checks++;}
    bool Has(byte want){byte id;return heartbeatIdentity.TryGetForReplay(out id) && id==want;}
    bool Empty(){byte id;return !heartbeatIdentity.TryGetForReplay(out id) && id==255;}
    float Elapsed(){return (float)typeof(HeartbeatIdentityAnnouncementCore).GetField("identityAnnounceTimer",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(heartbeatIdentity);}
    void Advance(float dt){heartbeatIdentity.AdvanceTime(dt);}
    // Only the outbound observers below are fakes. Branch bodies and lifecycle calls come from the product.
    byte[] BuildIdentityPacket(byte slot,byte id,Guid who){Check(Has(id)&&who==participantId,"state committed before build");builds++;builtSlot=slot;builtIdentity=id;return new byte[]{id};}
    void SendTo(byte[] pkt,int to){Check(Elapsed()==0f && pkt[0]==builtIdentity && to==sendTargets[sends%2],"dispatch after reset, correct target");sends++;}
    void LogBoth(string msg){if(msg.StartsWith("Announced identity "))logs++;}
    void BroadcastPacket(byte[] pkt){Check(pkt[0]==builtIdentity&&builtSlot==0,"host replay");replayCount++;}
    void Tick(byte type,byte ident){bool changed; $send}
    void Replay(){byte announcedIdentity; $replay}
    void Apply(byte next){byte[] data=new byte[6];data[5]=next; $assign}
    void Release(){ $release}
    void AssignSlot(byte next){Check(Has(254),"slot assignment before invalidate");assignments++;mySlot=next;}
    void RemoveRemotePlayer(byte slot){Check(slot==mySlot&&Empty(),"slot published and invalidated before remove");removals++;}
    void ReleaseSlot(){Check(Has(0),"slot release before invalidate");releases++;mySlot=0;}
    void InvalidateReceivedRoster(){Check(Empty(),"identity invalidated before roster");invalidations++;}
    public static int Run(){
        var a=new HeartbeatProjection2782();var b=new HeartbeatProjection2782();
        var probe=typeof(HeartbeatProjection2782).GetProperty("lastSentIdentity",BindingFlags.NonPublic|BindingFlags.Instance);
        Check(probe!=null&&!probe.CanWrite&&(byte)probe.GetValue(a,null)==255,"probe observes default via read-only property");
        Check(a.Empty() && b.Empty() && a.Elapsed()==0 && b.Elapsed()==0,"per-instance defaults");a.Replay();
        a.Advance(1.25f);a.Tick(MsgHeartbeat,9);a.Tick(MsgPlayerState,255);a.Replay();
        Check(a.Empty()&&a.Elapsed()==1.25f&&a.builds==0&&a.sends==0&&a.replayCount==0,"invalid or absent never announces or replays");
        a.Tick(MsgPlayerState,0);Check(a.Has(0)&&a.builtSlot==1&&a.builds==1&&a.logs==1&&a.sends==2&&a.Elapsed()==0,"first valid zero");
        Check(b.Empty()&&b.Elapsed()==0,"second instance independent");
        a.Advance(0.999f);a.Tick(MsgPlayerState,0);Check(a.builds==1&&a.Elapsed()==0.999f,"just below interval");
        a.Advance(1f-0.999f);a.Tick(MsgHeartbeat,0);a.Tick(MsgPlayerState,255);
        Check(a.builds==1&&a.Elapsed()==1f&&a.Has(0),"invalid samples preserve due timer and identity");
        a.Tick(MsgPlayerState,0);Check(a.builds==2&&a.sends==4&&a.logs==1&&a.Elapsed()==0,"at 1s identical repeats without change log");
        a.Tick(MsgPlayerState,254);Check(a.Has(254)&&a.logs==2&&a.sends==6&&(byte)probe.GetValue(a,null)==254,"changed before timeout, 254 valid and observable");
        b.Tick(MsgPlayerState,42);b.Advance(.5f);a.Advance(2f);a.Tick(MsgPlayerState,254);
        Check(a.builds==4&&a.logs==2&&a.sends==8&&a.Elapsed()==0&&b.Has(42)&&b.Elapsed()==.5f,"overdue periodic / isolated clocks");
        a.Advance(.375f);a.Replay();Check(a.replayCount==1&&a.builtIdentity==254&&a.Elapsed()==.375f,"valid replay does not restart timer");
        a.Apply(1);Check(a.assignments==0&&a.removals==0&&a.Has(254),"same slot preserves publication");
        a.Apply(2);Check(a.assignments==1&&a.removals==1&&a.Empty()&&a.Elapsed()==.375f,"slot reset keeps elapsed");
        a.Replay();Check(a.replayCount==1,"no replay after reassignment");
        a.Tick(MsgPlayerState,0);Check(a.Has(0)&&a.builtSlot==2&&a.logs==3,"new slot announces immediately");
        a.Advance(.25f);a.Release();a.Replay();Check(a.releases==1&&a.invalidations==1&&a.Empty()&&a.Elapsed()==.25f&&a.replayCount==1,"release resets identity only; 255 not replayed");
        b.Replay();Check(b.Has(42)&&b.replayCount==1&&b.Elapsed()==.5f,"second instance survives slot resets");
        return checks;
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$checks=[HeartbeatProjection2782]::Run()
Write-Output "PASS #2782 src=$n privateFields=1 coreStores=2 externalWrites=0 ref/out=0 mutableEscapes=0 readonlyFacade=1 negativeControls=$neg runtimeChecks=$checks CSharp5=in-memory"
