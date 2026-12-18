#requires -Version 7
# #2757: no disk compiler outputs, Unity runtime or network. The real visual tick,
# observation reset and lighting frame types run against local game-object stand-ins.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$c5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$paths = [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator) +
    @([Microsoft.CodeAnalysis.SyntaxNode].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@($paths | Sort-Object -Unique | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) })
function Compile-CSharp5([string[]]$sources) {
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($source in $sources) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $c5) })
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('Lighting09_' + [guid]::NewGuid().ToString('N'), $trees, $refs, $opt)
    $mem = [IO.MemoryStream]::new()
    try {
        $result = $comp.Emit($mem)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        [Reflection.Assembly]::Load($mem.ToArray())
    } finally { $mem.Dispose() }
}

$auditSource = @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class Lighting09Audit {
    const string Raw = "lightingSuppressedRoom", Core = "RoomLightingSuppressionAnchorCore", Anchor = "lightingSuppressionAnchor";
    const string Visual = "World/EtgMultiplayerRoomLightingVisual.cs", Observation = "World/EtgMultiplayerRoomLighting.cs";
    static readonly CSharpParseOptions C5 = new CSharpParseOptions(LanguageVersion.CSharp5);
    public static int Files, Negatives;
    static int owners, cores;
    static void Need(bool ok, string msg) { if (!ok) throw new InvalidOperationException(msg); }
    static bool Tracks(SyntaxToken t) { return t.IsKind(SyntaxKind.IdentifierToken) && (t.ValueText == Raw || t.ValueText == Anchor); }
    static bool Alias(SyntaxNode n) {
        var a = n as ArgumentSyntax;
        return (a != null && a.RefKindKeyword.RawKind != 0) || n is RefExpressionSyntax || n is MakeRefExpressionSyntax || n.IsKind(SyntaxKind.AddressOfExpression);
    }
    static void Boundary(SyntaxNode root, string path, ClassDeclarationSyntax core, FieldDeclarationSyntax owner) {
        foreach (var off in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!SyntaxFactory.ParseTokens(off.ToString()).Any(Tracks), "inactive-branch access: " + path);
        foreach (var t in root.DescendantTokens().Where(Tracks)) {
            string at = path + ":" + (t.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
            if (t.ValueText == Raw) {
                // Pre-audit found no external readers. Reject every outside use, including
                // compound/qualified assignments, escaped identifiers and ref/out arguments.
                Need(core != null && t.Parent.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault() == core, "external raw field: " + at);
                Need(!t.Parent.AncestorsAndSelf().Any(Alias), "byref field: " + at);
            } else {
                if (owner != null && owner.Span.Contains(t.Span)) continue;
                var id = t.Parent as IdentifierNameSyntax;
                var access = id == null ? null : id.Parent as MemberAccessExpressionSyntax;
                ExpressionSyntax receiver = access != null && access.Name == id ? (ExpressionSyntax)access : id;
                var call = receiver == null ? null : receiver.Parent as MemberAccessExpressionSyntax;
                Need(call != null && call.Expression == receiver && call.Parent is InvocationExpressionSyntax &&
                    ((InvocationExpressionSyntax)call.Parent).Expression == call, "anchor escape: " + at);
            }
        }
    }
    static ClassDeclarationSyntax Class(SyntaxNode root, string name) {
        return root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == name);
    }
    static FieldDeclarationSyntax Field(ClassDeclarationSyntax c, string name) {
        return c.Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == name));
    }
    public static string[] Project(string src) {
        string visual = null, observation = null, wire = null, protocol = null;
        foreach (string path in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)) {
            string rel = Path.GetRelativePath(src, path).Replace('\\','/');
            string text = File.ReadAllText(path);
            var tree = CSharpSyntaxTree.ParseText(text, C5, path);
            var err = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
            Need(err == null, "C# 5 syntax: " + err);
            var root = tree.GetRoot(); Files++;
            ClassDeclarationSyntax core = null; FieldDeclarationSyntax owner = null;
            foreach (var candidate in root.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(c => c.Identifier.ValueText == Core)) {
                Need(rel == Visual && ++cores == 1, "unexpected owner type in " + rel);
                var visualOwner = Class(root, "RoomLightingVisual");
                var ns = visualOwner.Parent as NamespaceDeclarationSyntax;
                Need(ns != null && ns.Name.ToString() == "EtgMultiplayer" &&
                    visualOwner.Modifiers.Any(SyntaxKind.InternalKeyword) && visualOwner.Modifiers.Any(SyntaxKind.SealedKeyword) &&
                    !root.DescendantNodes().OfType<ClassDeclarationSyntax>().Any(c => c.Identifier.ValueText == "EtgMultiplayerPlugin"), "namespace visual owner");
                core = candidate; owner = Field(visualOwner, Anchor); owners++;
                Need(core.Parent == visualOwner && core.Modifiers.Any(SyntaxKind.PrivateKeyword) && core.Modifiers.Any(SyntaxKind.SealedKeyword), "private nested core");
                var init = owner.Declaration.Variables.Single().Initializer;
                Need(owner.Modifiers.Any(SyntaxKind.PrivateKeyword) && owner.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) && !owner.Modifiers.Any(SyntaxKind.StaticKeyword)
                    && owner.Declaration.Type.ToString() == Core && init != null && init.Value is ObjectCreationExpressionSyntax
                    && ((ObjectCreationExpressionSyntax)init.Value).Type.ToString() == Core, "per-instance core");
                var f = Field(core, Raw);
                Need(f.Declaration.Type.ToString() == "RoomHandler" && f.Declaration.Variables.Count == 1 && f.Modifiers.Any(SyntaxKind.PrivateKeyword)
                    && !f.Modifiers.Any(SyntaxKind.StaticKeyword), "private instance room");
                // Only the room field and value/void methods; no room/collection/array views or byref formals.
                foreach (var m in core.Members.Where(m => m != f)) {
                    var method = m as MethodDeclarationSyntax;
                    Need(method != null && !method.Modifiers.Any(SyntaxKind.StaticKeyword) &&
                        (method.ReturnType.ToString() == "bool" || method.ReturnType.ToString() == "void") &&
                        method.ParameterList.Parameters.All(p => p.Modifiers.Count == 0), "unexpected mutable/byref surface");
                }
            }
            Boundary(root, rel, core, owner);
            if (rel == Visual) visual = text;
            if (rel == Observation) {
                var p = Class(root, "EtgMultiplayerPlugin");
                var fields = new[]{"roomLightingVisual","roomLightingSequence","observedRoomLighting","roomLightingFinished","roomLightingSendAt","roomLightingStreams"};
                var vo = Field(p,"roomLightingVisual");
                Need(vo.ToString() == "private readonly RoomLightingVisual roomLightingVisual = new RoomLightingVisual();", "per-plugin visual owner");
                var names = new[]{"RoomLightingVisualEnabled","RoomLightingVisualIsClient","TryGetVisualLightingFrame","TickRoomLightingVisual","ClearRoomLightingObservation"};
                var methods = names.Select(n => p.Members.Single(m => (m is MethodDeclarationSyntax && ((MethodDeclarationSyntax)m).Identifier.ValueText == n) ||
                    (m is PropertyDeclarationSyntax && ((PropertyDeclarationSyntax)m).Identifier.ValueText == n)));
                observation = "using Dungeonator; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {\n" +
                    Class(p,"RoomLightingObservation") + "\n" + String.Join("\n",fields.Select(s => Field(p,s).ToString())) + "\n" + String.Join("\n",methods) + "\n} }";
            }
            if (rel == "Networking/EtgMultiplayerRoomLightingWire.cs") wire = text;
            if (rel == "Networking/EtgMultiplayerProtocol.cs") {
                var p = Class(root, "WireProtocol");
                protocol = "namespace EtgMultiplayer { public static class WireProtocol {\n" + Field(p,"Magic") + "\n" + Field(p,"Revision") + "\n} }";
            }
        }
        Need(owners == 1 && cores == 1 && visual != null && observation != null && wire != null && protocol != null, "incomplete production projection");
        return new[]{visual, observation, wire, protocol};
    }
    public static void NegativeControls() {
        foreach (string expr in new[]{"p.lightingSuppressedRoom=null;", "F(ref p.lightingSuppressedRoom);", @"F(out p.\u006cightingSuppressedRoom);",
                "return p.lightingSuppressionAnchor;", "#if LATER\np.lightingSuppressedRoom=null;\n#endif"}) {
            string source = "class Foreign { object F() {\n" + expr + "\n} }";
            var tree = CSharpSyntaxTree.ParseText(source,C5);
            Need(!tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), "bad control syntax");
            string expected = expr.StartsWith("#") ? "inactive-branch access:" : expr.StartsWith("return") ? "anchor escape:" : "external raw field:";
            try { Boundary(tree.GetRoot(),"negative.cs",null,null); }
            catch (InvalidOperationException ex) { if (!ex.Message.StartsWith(expected, StringComparison.Ordinal)) throw; Negatives++; continue; }
            throw new InvalidOperationException("undetected control: " + expr);
        }
    }
}
'@
$audit = (Compile-CSharp5 @($auditSource)).GetType('Lighting09Audit', $true)
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$project = $audit::Project($src)
$audit::NegativeControls()

$fixture = @'
using System;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace Dungeonator {
    public struct IntVector2 { public int x, y; }
    public sealed class Area { public IntVector2 basePosition; }
    public sealed class RoomHandler { public Area area = new Area(); public bool IsDarkAndTerrifying; }
    public sealed class Dungeon {
        public float PlayerLightRadius, PlayerLightIntensity; public Color PlayerLightColor; public bool PlayerIsLight;
    }
}
namespace UnityEngine {
    public struct Color {
        public float r,g,b,a;
        public Color(float r,float g,float b,float a){this.r=r; this.g=g; this.b=b; this.a=a;}
    }
    public static class RenderSettings {
        static float ambient; public static Action BeforeWrite; public static int Writes;
        public static float ambientIntensity { get { return ambient; } set { if (BeforeWrite != null) BeforeWrite(); Writes++; ambient = value; } }
    }
    public static class Time { public static float unscaledTime; }
}
public sealed class PlayerController { public RoomHandler CurrentRoom; }
public sealed class GameManager { public static GameManager Instance; public PlayerController PrimaryPlayer; public Dungeon Dungeon; public bool IsLoadingLevel; }
public sealed class Pixelator {
    public static Pixelator Instance; public static bool HasInstance { get { return Instance != null; } } public float pointLightMultiplier;
}
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        bool IsClient, hosting, sessionStarted;
        // Fixture rooms have distinct x coordinates and y=0.
        static int NetworkRoomKey(IntVector2 pos) { return pos.x; }
        static int checks; static uint sample;
        static void Check(bool ok,string name) { if (!ok) throw new InvalidOperationException(name); checks++; }
        const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;
        static object PrivateField(object owner, string name) {
            return owner.GetType().GetField(name,PrivateInstance).GetValue(owner);
        }
        object Anchor() { return PrivateField(roomLightingVisual,"lightingSuppressionAnchor"); }
        RoomHandler AnchorRoom() { return (RoomHandler)PrivateField(Anchor(),"lightingSuppressedRoom"); }
        RoomHandler VisualRoom() { return (RoomHandler)PrivateField(PrivateField(roomLightingVisual,"lightingState"),"lightingRoom"); }
        void SeedSuppression(RoomHandler room) {
            object anchor = Anchor();
            anchor.GetType().GetMethod("SuppressAfterVisualConflict",PrivateInstance).Invoke(anchor,new object[]{room});
        }
        void Frame(RoomHandler room,bool active) {
            int x = room.area.basePosition.x;
            byte flags = active ? (byte)(RoomLightingWire.Active | RoomLightingWire.Dark | RoomLightingWire.PlayerLight) : (byte)0;
            byte[] frame = RoomLightingWire.Encode(WireProtocol.Revision,++sample,x,0,flags,new float[]{2,10,6,3,0.25f,0.5f,0.75f,1});
            if (frame == null) throw new Exception("invalid fixture frame");
            if (IsClient) {
                RoomLightingStream s;
                if (!roomLightingStreams.TryGetValue(x,out s)) roomLightingStreams.Add(x,s=new RoomLightingStream(x,0));
                if (!s.Accept(frame,WireProtocol.Revision,Time.unscaledTime)) throw new Exception("fixture stream rejected frame");
            } else observedRoomLighting[room] = new RoomLightingObservation { Packet = frame };
        }
        static void Exercise(bool client) {
            var p = new EtgMultiplayerPlugin { IsClient=client, hosting=!client, sessionStarted=true };
            var peer = new EtgMultiplayerPlugin();
            var a = new RoomHandler(); a.area.basePosition.x=1;
            var b = new RoomHandler(); b.area.basePosition.x=2;
            var d = new Dungeon { PlayerLightRadius=3, PlayerLightIntensity=4, PlayerLightColor=new Color(1,1,1,1) };
            var player = new PlayerController { CurrentRoom=a };
            GameManager.Instance = new GameManager { Dungeon=d, PrimaryPlayer=player };
            Pixelator.Instance = new Pixelator { pointLightMultiplier=1 };
            RenderSettings.ambientIntensity=1; Time.unscaledTime=5;
            Check(p.AnchorRoom()==null && peer.AnchorRoom()==null, "initial null");
            Check(!Object.ReferenceEquals(p.Anchor(),peer.Anchor()), "independent owners");
            peer.SeedSuppression(b);
            Check(p.AnchorRoom()==null && peer.AnchorRoom()==b, "independent writes");

            p.Frame(a,true); p.TickRoomLightingVisual();
            Check(p.VisualRoom()==a && d.PlayerLightRadius==10 && RenderSettings.ambientIntensity==2, "active frame applies");
            d.PlayerLightRadius=42; // another local effect owns this value now
            int restores=0;
            RenderSettings.BeforeWrite=delegate { Check(p.AnchorRoom()==null, "visual conflict must clear visuals before marking room"); restores++; };
            try { p.TickRoomLightingVisual(); } finally { RenderSettings.BeforeWrite=null; }
            Check(restores==1 && RenderSettings.ambientIntensity==1 && p.VisualRoom()==null, "visuals cleared on conflict");
            Check(p.AnchorRoom()==a && d.PlayerLightRadius==42, "mark conflicting room without clobbering native change");
            int writes=RenderSettings.Writes;
            p.Frame(a,true); p.TickRoomLightingVisual(); p.TickRoomLightingVisual();
            Check(p.AnchorRoom()==a && p.VisualRoom()==null && d.PlayerLightRadius==42 && RenderSettings.Writes==writes, "active same-room suppression");
            if (client) p.roomLightingStreams.Remove(a.area.basePosition.x); else p.observedRoomLighting.Remove(a);
            p.TickRoomLightingVisual();
            Check(p.AnchorRoom()==a && d.PlayerLightRadius==42, "no frame is not an inactive frame");

            a.IsDarkAndTerrifying=true;
            p.Frame(a,false); p.TickRoomLightingVisual();
            Check(p.AnchorRoom()==null && p.VisualRoom()==null && d.PlayerLightRadius==42, "inactive clears suppression only");
            Check(a.IsDarkAndTerrifying==!client, "inactive client fallback; host keeps native darkness");
            p.Frame(a,true); p.TickRoomLightingVisual();
            Check(p.VisualRoom()==a && d.PlayerLightRadius==10, "active after inactive reapplies");
            d.PlayerLightRadius=37; p.TickRoomLightingVisual();
            Check(p.AnchorRoom()==a && d.PlayerLightRadius==37, "second conflict");
            player.CurrentRoom=b; p.TickRoomLightingVisual();
            Check(p.AnchorRoom()==null && p.VisualRoom()==null, "new room clears anchor even without a frame");
            player.CurrentRoom=a; p.TickRoomLightingVisual();
            Check(p.VisualRoom()==a && d.PlayerLightRadius==10, "re-entry not sticky");

            // An active visual and a seeded marker make the order observable at a real
            // restore setter; checking only the final null would miss reversed calls.
            p.SeedSuppression(a); p.Frame(a,false);
            restores=0;
            RenderSettings.BeforeWrite=delegate { Check(p.AnchorRoom()==null, "inactive clears anchor before visual restoration"); restores++; };
            try { p.TickRoomLightingVisual(); } finally { RenderSettings.BeforeWrite=null; }
            Check(restores==1 && p.AnchorRoom()==null && d.PlayerLightRadius==37, "inactive cleanup restored saved radius");

            p.Frame(a,true); p.TickRoomLightingVisual();
            p.SeedSuppression(a);
            p.roomLightingSequence=19; p.roomLightingFinished.Add(a); p.roomLightingSendAt=9;
            restores=0;
            RenderSettings.BeforeWrite=delegate {
                Check(p.AnchorRoom()==a && p.roomLightingSequence==19 && p.roomLightingFinished.Count==1,
                    "observation reset must restore visuals before resetting anchor and observations");
                restores++;
            };
            try { p.ClearRoomLightingObservation(); } finally { RenderSettings.BeforeWrite=null; }
            Check(restores==1 && p.AnchorRoom()==null && p.VisualRoom()==null && d.PlayerLightRadius==37, "observation reset final state");
            Check(p.roomLightingSequence==0 && p.roomLightingSendAt==0 && p.observedRoomLighting.Count==0 &&
                p.roomLightingFinished.Count==0 && p.roomLightingStreams.Count==0, "remaining observation state reset");
            Check(peer.AnchorRoom()==b, "reset isolated to calling instance");
        }
        public static int VerifyLighting09() { Exercise(false); Exercise(true); return checks; }
    }
}
'@
$model = Compile-CSharp5 (@($project) + @($fixture))
$count = $model.GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)::VerifyLighting09()
"PASS T3-P2-W11-09: Roslyn src=$($audit::Files); private room fields=1; external raw writes/ref/out=0/0/0; mutable collection escapes=0; negative controls=$($audit::Negatives)/5; C#5 in-memory host/client projection checks=$count."
