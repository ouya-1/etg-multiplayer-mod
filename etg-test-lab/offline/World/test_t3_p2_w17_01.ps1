$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src = Join-Path $root 'src'
$economy = Join-Path $src 'Gameplay/ItemsAndOther/Economy'
$coin = Join-Path $economy 'EtgMultiplayerCoinAttract.cs'
$currency = Join-Path $economy 'EtgMultiplayerCurrency.cs'
$session = Join-Path $src 'Session/EtgMultiplayerSession.cs'
$roslyn = foreach ($dll in 'Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') {
    $path = Join-Path $PSHOME $dll
    [void][Reflection.Assembly]::LoadFrom($path)
    $path
}
$refs = @(Get-ChildItem (Join-Path $PSHOME 'ref') -File -Filter '*.dll' | ForEach-Object FullName) + $roslyn
Add-Type -CompilerOptions @('/langversion:5','/nowarn:1701,1702') -ReferencedAssemblies $refs -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class W1701Audit
{
    const string Target = "coinAttractSnapshotFrame", Core = "CoinAttractSnapshotFrameCore";
    public static int Fields, Assignments;
    public static SyntaxNode Parse(string text) {
        return CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
    }
    public static void Scan(SyntaxNode r, bool productFile) {
        foreach (var t in r.DescendantTokens()) {
            if (!t.IsKind(SyntaxKind.IdentifierToken) || t.ValueText != Target) continue;
            var c = t.Parent.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            var p = c == null ? null : c.Parent as ClassDeclarationSyntax;
            if (!productFile || c == null || c.Identifier.ValueText != Core || p == null || p.Identifier.ValueText != "EtgMultiplayerPlugin")
                throw new Exception("external field use at " + t.GetLocation().GetLineSpan().StartLinePosition);
            var v = t.Parent as VariableDeclaratorSyntax;
            if (v != null) {
                var f = (FieldDeclarationSyntax)v.Parent.Parent;
                if (!f.Modifiers.Any(SyntaxKind.PrivateKeyword) || f.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                    f.Declaration.Type.ToString() != "int" || v.Initializer == null || v.Initializer.Value.ToString() != "-1")
                    throw new Exception("expected private instance int initialized to -1");
                Fields++;
            } else {
                var arg = t.Parent.Ancestors().OfType<ArgumentSyntax>().FirstOrDefault();
                if (arg != null && arg.RefOrOutKeyword.RawKind != 0) throw new Exception("ref/out escape");
                var a = t.Parent.Parent as AssignmentExpressionSyntax;
                if (a != null && a.Left.Span.Contains(t.Span)) Assignments++;
            }
        }
        // Default preprocessing hides disabled branches; scan those tokens too.
        foreach (var tr in r.DescendantTrivia().Where(q => q.IsKind(SyntaxKind.DisabledTextTrivia))) {
            if (SyntaxFactory.ParseTokens(tr.ToString()).Any(t => t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == Target))
                throw new Exception("unverified conditional field use");
        }
    }
    static ClassDeclarationSyntax Plugin(SyntaxNode r) {
        return r.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "EtgMultiplayerPlugin");
    }
    static MethodDeclarationSyntax Method(SyntaxNode r, string n) {
        return Plugin(r).Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == n);
    }
    public static string Members(SyntaxNode r) {
        var c = Plugin(r);
        var types = new[] { Core, "CoinAttractCandidate", "CoinAttractLocalState" };
        var fields = new[] { "coinAttractSnapshot", "coinAttractLocalState", "coinAttractScratch",
                              "CoinAttractMaxCandidates", "CoinAttractPoseFreshSeconds" };
        return string.Join("\n", types.Select(n => {
            var t=c.Members.OfType<TypeDeclarationSyntax>().Single(x => x.Identifier.ValueText == n);
            if(n!="CoinAttractLocalState")return t.ToString();
            var state=(ClassDeclarationSyntax)t;
            // The capture and invalidation paths read these two fields, not the currency claim coordinator.
            var projected=state.Members.OfType<FieldDeclarationSyntax>().Where(f=>f.Declaration.Variables.Any(v=>v.Identifier.ValueText=="coinAttractSnapshotFloor"||v.Identifier.ValueText=="coinAttractSnapshotCount")).ToArray();
            if(projected.Length!=2)throw new Exception("snapshot state projection");
            return state.WithMembers(SyntaxFactory.List<MemberDeclarationSyntax>(projected)).ToString();
        })
            .Concat(fields.Select(n => c.Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == n)).ToString())));
    }
    static string Slice(BlockSyntax b, int offset, int count) {
        if (offset < 0 || offset + count > b.Statements.Count) throw new Exception("missing projection boundary");
        return string.Join("\n", b.Statements.Skip(offset).Take(count).Select(s => s.ToString()));
    }
    public static string Capture(SyntaxNode r) {
        var vars = Method(r, "CoinAttractPostfix").DescendantNodes().OfType<VariableDeclaratorSyntax>();
        var first = vars.Single(v => v.Identifier.ValueText == "frame").Ancestors().OfType<LocalDeclarationStatementSyntax>().First();
        var last = vars.Single(v => v.Identifier.ValueText == "candidateCount").Ancestors().OfType<LocalDeclarationStatementSyntax>().First();
        var block = (BlockSyntax)first.Parent;
        if (block.Span != last.Parent.Span) throw new Exception("capture scope");
        int at = block.Statements.IndexOf(first);
        return Slice(block, at, block.Statements.IndexOf(last) - at + 1);
    }
    static string Tokens(SyntaxNode s) { return string.Concat(s.DescendantTokens().Select(t => t.Text)); }
    public static string Cleanup(SyntaxNode r, string method, string previous, string next) {
        var call = Method(r, method).DescendantNodes().OfType<ExpressionStatementSyntax>()
            .Single(s => Tokens(s) == "coinAttractSnapshot.Invalidate();");
        var b = (BlockSyntax)call.Parent;
        int where = b.Statements.IndexOf(call);
        if (where == 0 || Tokens(b.Statements[where-1]) != previous ||
            (!string.IsNullOrEmpty(next) && (where+1 >= b.Statements.Count || Tokens(b.Statements[where+1]) != next)))
            throw new Exception("invalidation order: " + method);
        return Slice(b, where-1, string.IsNullOrEmpty(next) ? 2 : 3);
    }
}
'@

$entries = @(Get-ChildItem -LiteralPath $src -Recurse -Force)
if ($entries | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) { throw 'src contains a reparse point' }
$files = @($entries | Where-Object { !$_.PSIsContainer -and $_.Extension -eq '.cs' })
foreach ($f in $files) {
    $r = [W1701Audit]::Parse([IO.File]::ReadAllText($f.FullName))
    try { [W1701Audit]::Scan($r, $f.FullName -eq $coin) } catch { throw "$($f.FullName): $_" }
    if ($f.FullName -eq $coin) { $members = [W1701Audit]::Members($r); $capture = [W1701Audit]::Capture($r) }
    if ($f.FullName -eq $currency) {
        $reset = [W1701Audit]::Cleanup($r,'WorldCoinReset','currencyState.coinAnnounceCursor.ResetTeamMints();','currencyState.metaCoinClaimsSent=0L;')
    }
    if ($f.FullName -eq $session) {
        $discard = [W1701Audit]::Cleanup($r,'DiscardConnectionWork','ClearRetiredSlotVisuals(phase,connection.assignedSlot);',$null)
        $remove = [W1701Audit]::Cleanup($r,'RemoveRemotePlayer','ClearRetiredSlotVisuals(phase,slot);',$null)
    }
}
if ([W1701Audit]::Fields -ne 1 -or [W1701Audit]::Assignments -ne 2 -or !$members -or !$capture -or !$reset -or !$discard -or !$remove) { throw 'missing owner, writes or projections' }
$negative = 0
foreach ($bad in 'p.coinAttractSnapshotFrame=1;', '++p.@coinAttractSnapshotFrame;', 'M(ref p.coinAttractSnapshotFrame);','M(out p.coinAttractSnapshotFrame);') {
    try { [W1701Audit]::Scan([W1701Audit]::Parse("class Other { void Mutate(P p) { $bad } }"), $false) }
    catch { if ("$_" -notmatch 'external field use') { throw }; $negative++; continue }
    throw "negative control passed: $bad"
}

# Compile real cache-gate, candidate enumeration/publication and adjacent cleanup statements in memory.
# Only Unity time/poses, peer enumeration and neighboring cleanup effects are stand-ins.
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
public class W1701Probe {
    MEMBERS
    struct Vector2 { public float x; }
    class WorldCoin { public int floor; }
    class Peer { public int assignedSlot, floor; public bool hasPos = true; public float poseUpdatedAt; public Vector2 netPos; }
    static class Time { public static int frameCount; }
    readonly List<KeyValuePair<int,Peer>> rows = new List<KeyValuePair<int,Peer>>();
    int fills, frameDuringFill, floorDuringFill, countAtStart, countAtEnd;
    int Frame() { return (int)typeof(CoinAttractSnapshotFrameCore).GetField("coinAttractSnapshotFrame",
        BindingFlags.Instance | BindingFlags.NonPublic).GetValue(coinAttractSnapshot); }
    int Floor() { return coinAttractLocalState.coinAttractSnapshotFloor; }
    int Count() { return coinAttractLocalState.coinAttractSnapshotCount; }
    IEnumerable<KeyValuePair<int,Peer>> remotePlayers { get {
        fills++; frameDuringFill=Frame(); floorDuringFill=Floor(); countAtStart=Count();
        try { foreach (var row in rows) yield return row; } finally { countAtEnd=Count(); }
    } }
    bool IsCoopDown(int slot) { return slot == 99; }
    bool TryCoopPosition(int slot, out Vector2 position) {
        foreach (var row in rows) {
            if (row.Key != slot) continue;
            position=row.Value.netPos;
            return true;
        }
        position=default(Vector2);
        return false;
    }
    void Add(int floor, int slot, float x) {
        rows.Add(new KeyValuePair<int,Peer>(slot,new Peer { floor=floor,assignedSlot=slot,netPos=new Vector2 { x=x } }));
    }
    int Sample(int tick, int floor) {
        var plugin=this; var coin=new WorldCoin { floor=floor }; Time.frameCount=tick; float now=0f;
        CAPTURE
        return candidateCount;
    }
    readonly Currency currencyState;
    class Cursor {
        public W1701Probe owner;
        public void ResetTeamMints() { owner.mintFrame=owner.Frame(); }
    }
    class Currency {
        public Cursor coinAnnounceCursor;
        public long metaCoinClaimsSent { set { coinAnnounceCursor.owner.claimsFrame=coinAnnounceCursor.owner.Frame(); coinAnnounceCursor.owner.claims=value; } }
    }
    W1701Probe() { currencyState = new Currency { coinAnnounceCursor=new Cursor { owner=this } }; }
    int mintFrame=-100, claimsFrame=-100, visualFrame=-100, visualSlot=-100; long claims=7;
    void ClearRetiredSlotVisuals(string phase, int slot) { visualFrame=Frame(); visualSlot=slot; }
    void WorldReset() { RESET }
    void Discard(Peer connection) { const string phase="connection-retire"; DISCARD }
    void Remove(int slot) { const string phase="remote-player"; REMOVE }
    static int checks;
    static void Check(bool v,string why) { if(!v) throw new Exception(why); checks++; }
    public static int Run() {
        var a=new W1701Probe(); var b=new W1701Probe();
        Check(a.Frame()==-1 && a.Floor()==-1 && a.Count()==0,"default A");
        Check(b.Frame()==-1 && b.Floor()==-1 && b.Count()==0,"default B");
        Check(a.Sample(-1,-1)==0 && a.fills==0,"initial sentinel compares normally");
        a.Add(1,1,12); a.Add(1,2,30); a.Add(2,3,44); a.Add(2,99,90);
        Check(a.Sample(20,1)==2 && a.fills==1,"first candidates published");
        Check(a.frameDuringFill==20 && a.floorDuringFill==1,"frame/floor before first enumeration");
        Check(a.countAtStart==0 && a.countAtEnd==0,"count published only after enumeration");
        Check(coinAttractScratch[0].slot==1 && coinAttractScratch[1].position.x==30,"candidate content");
        a.rows.Clear(); a.Add(2,3,45); a.Add(2,99,90);
        Check(a.Sample(20,1)==2 && a.fills==1 && coinAttractScratch[0].slot==1,"same frame and floor reuse old candidates");
        Check(a.Sample(20,2)==1 && a.fills==2 && coinAttractScratch[0].position.x==45,"floor alone resamples");
        Check(a.frameDuringFill==20 && a.floorDuringFill==2 && a.countAtStart==2 && a.countAtEnd==2,"floor switch publishes in order");
        a.Add(2,4,60);
        Check(a.Sample(21,2)==2 && a.fills==3,"frame alone resamples");
        Check(a.frameDuringFill==21 && a.floorDuringFill==2 && a.countAtStart==1 && a.countAtEnd==1,"frame switch publishes in order");
        Check(b.Frame()==-1 && b.Sample(21,2)==0 && b.fills==1,"second owner samples independently");
        a.WorldReset();
        Check(a.mintFrame==21 && a.claimsFrame==-1 && a.claims==0,"world reset between mint reset and claim reset");
        Check(a.Frame()==-1 && a.Floor()==2 && a.Count()==2,"world invalidates frame only");
        Check(b.Frame()==21 && b.Sample(21,2)==0 && b.fills==1,"world reset does not affect B");
        Check(a.Sample(21,2)==2 && a.fills==4,"resample after world reset at same frame");
        a.Discard(new Peer { assignedSlot=2 });
        Check(a.visualSlot==2 && a.visualFrame==21 && a.Frame()==-1,"connection visuals before invalidation");
        Check(a.Floor()==2 && a.Count()==2 && a.Sample(21,2)==2 && a.fills==5,"connection invalidates frame only");
        a.Remove(3);
        Check(a.visualSlot==3 && a.visualFrame==21 && a.Frame()==-1,"remote visuals before invalidation");
        Check(a.Floor()==2 && a.Count()==2 && a.Sample(21,2)==2 && a.fills==6,"remote removal invalidates frame only");
        Check(b.Frame()==21 && b.Floor()==2 && b.Count()==0 && b.fills==1,"retirements isolated");
        return checks;
    }
}
'@
$fixture = $fixture.Replace('MEMBERS',$members).Replace('CAPTURE',$capture).Replace('RESET',$reset).Replace('DISCARD',$discard).Replace('REMOVE',$remove)
Add-Type -CompilerOptions @('/langversion:5','/nowarn:0649,0169,0414') -TypeDefinition $fixture
$n = [W1701Probe]::Run()
Write-Output "PASS T3-P2-W17-01: src=$($files.Count) fields=1 coreAssignments=2 externalUses=0 refOut=0 negatives=$negative runtime=$n C#5/in-memory"
