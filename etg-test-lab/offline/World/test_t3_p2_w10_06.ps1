#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax

$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$trap = [IO.Path]::GetFullPath((Join-Path $src 'Gameplay/Combat/EtgMultiplayerRatTrapdoor.cs'))
$state = Join-Path $src 'World/EtgMultiplayerEnvironmentReplayViews.cs'
$wire = Join-Path $src 'Networking/EtgMultiplayerRatTrapdoorWire.cs'
$field = 'ratTrapdoorBlank'
$core = 'RatTrapdoorBlankContextCore'
$parse = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$audit = @{ fields = 0; coreWrites = 0 }

# No facade is needed: no caller outside this owner is allowed to access the door field.
function Audit-Target([string]$source, [string]$file) {
    $tree = [CSharpSyntaxTree]::ParseText($source, $parse)
    if (!$source.Contains($field) -and $source -cnotmatch '\\[uU]') { return }
    $root = $tree.GetRoot()
    foreach ($token in $root.DescendantTokens()) {
        if ($token.RawKind -ne [int][SyntaxKind]::IdentifierToken -or $token.ValueText -cne $field) { continue }
        $node = $token.Parent
        $type = $node.Ancestors() | Where-Object { $_ -is [BaseTypeDeclarationSyntax] } | Select-Object -First 1
        $owned = $file -eq $trap -and $type.Identifier.ValueText -ceq $core
        if ($node -is [VariableDeclaratorSyntax] -and $node.Parent.Parent -is [FieldDeclarationSyntax]) {
            if (!$owned -or $node.Parent.Type.ToString() -cne 'ResourcefulRatMinesHiddenTrapdoor' -or
                $node.Parent.Parent.Modifiers.ToString() -cne 'private') { throw "Invalid storage: $file $node" }
            $audit.fields++
            continue
        }
        foreach ($a in $node.Ancestors()) {
            if (($a -is [ArgumentSyntax] -and $a.RefKindKeyword.ValueText -cin 'ref','out','in') -or
                $a -is [RefExpressionSyntax] -or ($a -is [PrefixUnaryExpressionSyntax] -and $a.OperatorToken.Text -ceq '&')) {
                throw "Target reference escape: $file $a"
            }
            if (($a -is [AssignmentExpressionSyntax] -and $a.Left.Span.Contains($token.Span)) -or
                (($a -is [PrefixUnaryExpressionSyntax] -or $a -is [PostfixUnaryExpressionSyntax]) -and $a.OperatorToken.Text -cin '++','--')) {
                if (!$owned) { throw "External direct write: $file $a" }
                $audit.coreWrites++
                break
            }
        }
        if (!$owned) { throw "External target reference: $file $node" }
    }
    foreach ($trivia in $root.DescendantTrivia()) {
        if ($trivia.RawKind -ne [int][SyntaxKind]::DisabledTextTrivia) { continue }
        foreach ($t in [SyntaxFactory]::ParseTokens($trivia.ToString())) {
            if ($t.RawKind -eq [int][SyntaxKind]::IdentifierToken -and $t.ValueText -ceq $field) {
                throw "Inactive target reference: $file"
            }
        }
    }
}
$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs')
foreach ($file in $files) { Audit-Target ([IO.File]::ReadAllText($file.FullName)) $file.FullName }
if ($audit.fields -ne 1 -or $audit.coreWrites -eq 0) { throw "Missing owner storage/writes: $($audit | Out-String)" }
$negatives = 0
$newline = [Environment]::NewLine
# A disabled string literal is not field access, even when it contains escaped letters.
Audit-Target ('#if false' + $newline + 'class Note { string s = "ratTrapdoorBl\u0061nk"; }' + $newline + '#endif') 'control.cs'
foreach ($case in @(
    @('this.ratTrapdoorBlank = null;', 'External direct write:'),
    @('Write(ref other.@ratTrapdoorBlank);', 'Target reference escape:'),
    @('Write(out other.ratTrapdoorBl\u0061nk);', 'Target reference escape:'),
    @(($newline + '#if false' + $newline + 'this.ratTrapdoorBl\u0061nk = null;' + $newline + '#endif' + $newline), 'Inactive target reference:')
)) {
    try { Audit-Target ('class AnotherOwner { void M() { ' + $case[0] + ' } }') 'control.cs' }
    catch { if (!$_.Exception.Message.StartsWith($case[1])) { throw }; $negatives++; continue }
    throw "Missed negative control: $($case[0])"
}

function Types([string]$file) { [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file), $parse).GetRoot().Members[0].Members }
function Member($members, [string]$name) {
    $matches = @($members | Where-Object {
        ($_.Identifier.ValueText -ceq $name) -or ($_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
    })
    if ($matches.Count -ne 1) { throw "Expected exactly one source member: $name (got $($matches.Count))" }
    $matches[0]
}
$types = @(Types $trap)
$plugin = (Member $types 'EtgMultiplayerPlugin').Members
$stateMembers = (Member (Types $state) 'EtgMultiplayerPlugin').Members
$wireTypes = @(Types $wire)
$parts = @(
    (Member $types $core).ToString()
    (Member $wireTypes 'RatTrapdoorDig').ToString()
    (Member $wireTypes 'RatTrapdoorMessage').ToString()
    'internal static class RatTrapdoorWire {'
    (Member (Member $wireTypes 'RatTrapdoorWire').Members 'Blank').ToString()
    '}'
    'public partial class EtgMultiplayerPlugin {'
    foreach ($name in 'ratTrapdoorBlankContext','RatTrapdoorBlankRoom','ApplyRatTrapdoorRequest') { (Member $plugin $name).ToString() }
    (Member $stateMembers 'ClearRatTrapdoors').ToString()
    '}'
)
# Compile the intact production owner, owner slot, request dispatcher, room hook and cleanup.
# Stubs below stand in for the native game. Only the two tables and the non-target replay
# assignment are instrumented to observe, rather than duplicate, the production cleanup.
$source = @'
using System;
using System.Collections.Generic;
using System.Reflection;
namespace RatBlank2742 {
public class RoomHandler {}
public class PlayerController {
    public RoomHandler Home; public int Reads;
    public RoomHandler CurrentRoom { get { Reads++; return Home; } }
}
public class Position { public RoomHandler Room; public RoomHandler GetAbsoluteRoom() { return Room; } }
public class Transform { public readonly Position position = new Position(); }
public struct IntVector2 { public IntVector2(int x,int y) {} }
public struct Vector3 { public Vector3(float x,float y,float z) {} }
public struct Color { public static Color white { get { return new Color(); } } }
public class ResourcefulRatMinesHiddenTrapdoor {
    public readonly Transform transform = new Transform();
    public Action Blanking, Digging, Exploding; public int Blanks;
    public Color[] Colors = new Color[4096]; public bool Dirty;
    public void OnBlank() { Blanks++; if (Blanking != null) Blanking(); }
    public void OnNearbyExplosion(Vector3 p) { if (Exploding != null) Exploding(); }
    public void Dig(IntVector2 p, int r, float a) { if (Digging != null) Digging(); }
}
internal class ObservedTable<T> : Dictionary<int,T> {
    internal Action Cleared;
    public new void Clear() { base.Clear(); if (Cleared != null) Cleared(); }
}
'@
$source += [Environment]::NewLine + ($parts -join [Environment]::NewLine) + [Environment]::NewLine
$source += @'
public partial class EtgMultiplayerPlugin {
    const byte EnvironmentAckBusy = 1, EnvironmentAckApplied = 2;
    static readonly MethodInfo RatSoftRadius = typeof(ResourcefulRatMinesHiddenTrapdoor).GetMethod("Dig");
    static readonly FieldInfo RatBlendColors = typeof(ResourcefulRatMinesHiddenTrapdoor).GetField("Colors"),
                              RatBlendDirty = typeof(ResourcefulRatMinesHiddenTrapdoor).GetField("Dirty");
    class RatTrapdoorBinding { public ResourcefulRatMinesHiddenTrapdoor Door; }
    readonly ObservedTable<RatTrapdoorBinding> ratTrapdoors = new ObservedTable<RatTrapdoorBinding>();
    readonly ObservedTable<object> ratTrapdoorMirrors = new ObservedTable<object>();
    RatTrapdoorMessage replayValue; Action replayAssigned;
    RatTrapdoorMessage ratTrapdoorReplay { set { replayValue=value; if (replayAssigned != null) replayAssigned(); } }
    static EtgMultiplayerPlugin Instance;
    static int checks;
    static void Check(bool ok,string label) { if (!ok) throw new Exception(label); checks++; }
    static RoomHandler Room(EtgMultiplayerPlugin plugin,PlayerController player) { Instance=plugin; return RatTrapdoorBlankRoom(player); }
    ResourcefulRatMinesHiddenTrapdoor Bind(int id,RoomHandler room) {
        var door=new ResourcefulRatMinesHiddenTrapdoor(); door.transform.position.Room=room;
        ratTrapdoors[id]=new RatTrapdoorBinding { Door=door }; return door;
    }
    byte Blank(int id) { return ApplyRatTrapdoorRequest(new RatTrapdoorMessage { Id=id, Operation=RatTrapdoorWire.Blank }); }

    public static int Run() {
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        var home=new RoomHandler(); var outerRoom=new RoomHandler(); var innerRoom=new RoomHandler(); var otherRoom=new RoomHandler();
        var player=new PlayerController { Home=home };
        var outer=a.Bind(1,outerRoom); var inner=a.Bind(2,innerRoom); var other=b.Bind(1,otherRoom);
        const BindingFlags surface=BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly|BindingFlags.NonPublic|BindingFlags.Public;
        var fields=typeof(RatTrapdoorBlankContextCore).GetFields(surface);
        Check(fields.Length==1 && fields[0].IsPrivate && !fields[0].IsStatic && fields[0].FieldType==typeof(ResourcefulRatMinesHiddenTrapdoor),"private instance door only");
        Check(fields[0].GetValue(a.ratTrapdoorBlankContext)==null && fields[0].GetValue(b.ratTrapdoorBlankContext)==null,"both targets start null");
        Check(!Object.ReferenceEquals(a.ratTrapdoorBlankContext,b.ratTrapdoorBlankContext),"distinct owners");
        foreach (var method in typeof(RatTrapdoorBlankContextCore).GetMethods(surface)) {
            Check(!method.IsStatic && (method.ReturnType==typeof(void)||method.ReturnType==typeof(RoomHandler)),"no door, collection or by-ref return");
            foreach (var p in method.GetParameters()) Check(!p.ParameterType.IsByRef,"no ref/out parameter");
        }
        Check(Room(null,player)==home && Room(a,player)==home && Room(b,player)==home && player.Reads==3,"ordinary room fallback");
        a.ratTrapdoors[3]=new RatTrapdoorBinding();
        Check(a.Blank(777)==EnvironmentAckBusy && a.Blank(3)==EnvironmentAckBusy && outer.Blanks==0 && Room(a,player)==home,"unbound or missing door is busy");

        outer.Blanking=delegate {
            int reads=player.Reads;
            Check(Room(a,player)==outerRoom && Room(a,null)==outerRoom && reads==player.Reads,"native Blank prefers door without reading player");
            Check(Room(b,player)==home,"idle peer unaffected");
            other.Blanking=delegate { Check(Room(b,player)==otherRoom && Room(a,player)==outerRoom,"overlapping owners independent"); };
            Check(b.Blank(1)==EnvironmentAckApplied && Room(b,player)==home && Room(a,player)==outerRoom,"other replay clears only its target");
        };
        Check(a.Blank(1)==EnvironmentAckApplied && outer.Blanks==1 && other.Blanks==1 && Room(a,player)==home,"normal Blank calls native once, then clears");

        inner.Blanking=delegate { Check(Room(a,player)==innerRoom,"nested replay uses inner door"); };
        outer.Blanking=delegate { a.Blank(2); Check(Room(a,player)==home,"inner finally clears; does not restore outer door"); };
        a.Blank(1);
        var failure=new InvalidOperationException("native Blank failure");
        inner.Blanking=delegate { Check(Room(a,player)==innerRoom,"target visible before native failure"); throw failure; };
        bool caught=false;
        try { a.Blank(2); } catch (InvalidOperationException e) { caught=Object.ReferenceEquals(e,failure); }
        Check(caught && Room(a,player)==home,"same native error propagated after cleanup");
        outer.Blanking=delegate {
            bool nestedCaught=false;
            try { a.Blank(2); } catch (InvalidOperationException e) { nestedCaught=Object.ReferenceEquals(e,failure); }
            Check(nestedCaught && Room(a,player)==home,"throwing inner finally also does not restore outer door");
        };
        a.Blank(1);
        var noRoom=a.Bind(4,null);
        noRoom.Blanking=delegate { int reads=player.Reads; Check(Room(a,player)==null && reads==player.Reads,"active door with no room wins over fallback"); };
        a.Blank(4);

        int before=outer.Blanks, digCalls=0, explosions=0;
        outer.Digging=delegate { digCalls++; Check(Room(a,player)==home,"Dig has no Blank target"); };
        outer.Exploding=delegate { explosions++; Check(Room(a,player)==home,"Explosion has no Blank target"); };
        a.ApplyRatTrapdoorRequest(new RatTrapdoorMessage { Id=1,Operation=RatTrapdoorWire.Dig,Digs=new RatTrapdoorDig[] { new RatTrapdoorDig() } });
        a.ApplyRatTrapdoorRequest(new RatTrapdoorMessage { Id=1,Operation=RatTrapdoorWire.Explosion });
        a.ApplyRatTrapdoorRequest(new RatTrapdoorMessage { Id=1,Operation=RatTrapdoorWire.Goop,Pixels=new byte[32] });
        Check(digCalls==1 && explosions==1 && outer.Dirty && outer.Blanks==before && Room(a,player)==home,"non-Blank operations remain outside replay");

        string order=""; a.ratTrapdoorMirrors.Add(1,new object()); var prior=new RatTrapdoorMessage(); a.replayValue=prior;
        a.ratTrapdoors.Cleared=delegate { Check(order=="" && a.ratTrapdoorMirrors.Count==1 && a.replayValue==prior && Room(a,player)==outerRoom,"doors first"); order+="D"; };
        a.ratTrapdoorMirrors.Cleared=delegate { Check(order=="D" && a.ratTrapdoors.Count==0 && a.replayValue==prior && Room(a,player)==outerRoom,"mirrors second"); order+="M"; };
        a.replayAssigned=delegate { Check(order=="DM" && a.ratTrapdoorMirrors.Count==0 && a.replayValue==null && Room(a,player)==outerRoom,"replay third; target still active"); order+="R"; };
        outer.Blanking=delegate {
            a.ClearRatTrapdoors();
            Check(order=="DMR" && Room(a,player)==home && Room(b,player)==otherRoom,"target cleared last, before native Blank returns, only on this instance");
        };
        other.Blanking=delegate { Check(a.Blank(1)==EnvironmentAckApplied,"cleanup during nested independent replay"); };
        Check(b.Blank(1)==EnvironmentAckApplied && Room(a,player)==home && Room(b,player)==home,"blank contexts empty after teardown");
        return checks;
    }
}}
'@
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/warn:0'
$checks = [RatBlank2742.EtgMultiplayerPlugin]::Run()
"PASS T3-P2-W10-06 src=$($files.Count) coreFields=$($audit.fields) coreWrites=$($audit.coreWrites) pluginTargetFields=0 externalWrites=0 refOut=0 mutableCollectionEscapes=0 negatives=$negatives runtimeChecks=$checks C#5 in-memory"
