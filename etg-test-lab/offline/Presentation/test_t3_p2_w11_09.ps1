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
        string visual = null, observation = null, wire = null, protocol = null, coroutine = null;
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
                var names = new[]{"RoomLightingVisualEnabled","RoomLightingVisualIsClient","TryGetVisualLightingFrame","TickRoomLightingVisual","TickRoomLighting","HandleRoomLighting","ObserveRoomLightingCoroutine","SkipClientRoomLighting","ClearRoomLightingObservation"};
                var methods = names.Select(n => p.Members.Single(m => (m is MethodDeclarationSyntax && ((MethodDeclarationSyntax)m).Identifier.ValueText == n) ||
                    (m is PropertyDeclarationSyntax && ((PropertyDeclarationSyntax)m).Identifier.ValueText == n)));
                var header = p.Members.OfType<StructDeclarationSyntax>().Single(m => m.Identifier.ValueText == "RoomLightingNative");
                observation = "using System; using System.Collections; using System.Runtime.InteropServices; using Dungeonator; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {\n" +
                    header + "\n" + Class(p,"RoomLightingObservation") + "\n" + String.Join("\n",fields.Select(s => Field(p,s).ToString())) + "\n" + String.Join("\n",methods) + "\n} }";
            }
            if (rel == "Networking/EtgMultiplayerRoomLightingWire.cs") wire = text;
            if (rel == "Gameplay/ItemsAndOther/Runtime/EtgMultiplayerLightingEnumerator.cs") coroutine = text;
            if (rel == "Networking/EtgMultiplayerProtocol.cs") {
                var p = Class(root, "WireProtocol");
                protocol = "namespace EtgMultiplayer { public static class WireProtocol {\n" + Field(p,"Magic") + "\n" + Field(p,"Revision") + "\n} }";
            }
        }
        Need(owners == 1 && cores == 1 && visual != null && observation != null && wire != null && protocol != null && coroutine != null, "incomplete production projection");
        return new[]{visual, observation, wire, protocol, coroutine};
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
using System.Collections;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace Dungeonator {
    public struct IntVector2 {
        public int x, y;
        public IntVector2(int x,int y) { this.x=x; this.y=y; }
        public static bool operator ==(IntVector2 a,IntVector2 b) { return a.x==b.x && a.y==b.y; }
        public static bool operator !=(IntVector2 a,IntVector2 b) { return !(a==b); }
        public override bool Equals(object other) { return other is IntVector2 && this==(IntVector2)other; }
        public override int GetHashCode() { return x ^ y; }
    }
    public sealed class Area { public IntVector2 basePosition; }
    public sealed class RoomHandler { public Area area = new Area(); public bool IsDarkAndTerrifying; }
    public sealed class DungeonData { public RoomHandler[] rooms; }
    public sealed class Dungeon {
        public DungeonData data = new DungeonData();
        public bool PreventPlayerLightInDarkTerrifyingRooms;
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
        static EtgMultiplayerPlugin Instance;
        const byte ProtocolRevision = WireProtocol.Revision;
        byte[] sentLighting;
        void BroadcastWorldPacket(byte[] packet) { sentLighting=packet; }
        void LogBoth(string message) { throw new InvalidOperationException(message); }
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

            p.Frame(a,true); p.TickRoomLighting();
            Check(p.VisualRoom()==a && d.PlayerLightRadius==10 && RenderSettings.ambientIntensity==2, "active frame applies");
            d.PlayerLightRadius=42; // another local effect owns this value now
            int restores=0;
            RenderSettings.BeforeWrite=delegate { Check(p.AnchorRoom()==null, "visual conflict must clear visuals before marking room"); restores++; };
            try { p.TickRoomLighting(); } finally { RenderSettings.BeforeWrite=null; }
            Check(restores==1 && RenderSettings.ambientIntensity==1 && p.VisualRoom()==null, "visuals cleared on conflict");
            Check(p.AnchorRoom()==a && d.PlayerLightRadius==42, "mark conflicting room without clobbering native change");
            int writes=RenderSettings.Writes;
            p.Frame(a,true); p.TickRoomLighting(); p.TickRoomLighting();
            Check(p.AnchorRoom()==a && p.VisualRoom()==null && d.PlayerLightRadius==42 && RenderSettings.Writes==writes, "active same-room suppression");
            if (client) p.roomLightingStreams.Remove(a.area.basePosition.x); else p.observedRoomLighting.Remove(a);
            p.TickRoomLighting();
            Check(p.AnchorRoom()==a && d.PlayerLightRadius==42, "no frame is not an inactive frame");

            a.IsDarkAndTerrifying=true;
            p.Frame(a,false); p.TickRoomLighting();
            Check(p.AnchorRoom()==null && p.VisualRoom()==null && d.PlayerLightRadius==42, "inactive clears suppression only");
            Check(a.IsDarkAndTerrifying==!client, "inactive client fallback; host keeps native darkness");
            p.Frame(a,true); p.TickRoomLighting();
            Check(p.VisualRoom()==a && d.PlayerLightRadius==10, "active after inactive reapplies");
            d.PlayerLightRadius=37; p.TickRoomLighting();
            Check(p.AnchorRoom()==a && d.PlayerLightRadius==37, "second conflict");
            player.CurrentRoom=b; p.TickRoomLighting();
            Check(p.AnchorRoom()==null && p.VisualRoom()==null, "new room clears anchor even without a frame");
            player.CurrentRoom=a; p.TickRoomLighting();
            Check(p.VisualRoom()==a && d.PlayerLightRadius==10, "re-entry not sticky");

            // An active visual and a seeded marker make the order observable at a real
            // restore setter; checking only the final null would miss reversed calls.
            p.SeedSuppression(a); p.Frame(a,false);
            restores=0;
            RenderSettings.BeforeWrite=delegate { Check(p.AnchorRoom()==null, "inactive clears anchor before visual restoration"); restores++; };
            try { p.TickRoomLighting(); } finally { RenderSettings.BeforeWrite=null; }
            Check(restores==1 && p.AnchorRoom()==null && d.PlayerLightRadius==37, "inactive cleanup restored saved radius");

            p.Frame(a,true); p.TickRoomLighting();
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
        static void ExerciseLease() {
            var p = new EtgMultiplayerPlugin { IsClient=true, sessionStarted=true };
            var room = new RoomHandler(); room.area.basePosition.x=3;
            var d = new Dungeon { PlayerLightRadius=4 };
            d.data.rooms=new[]{room};
            GameManager.Instance=new GameManager { Dungeon=d, PrimaryPlayer=new PlayerController { CurrentRoom=room } };
            Pixelator.Instance=new Pixelator();
            RenderSettings.ambientIntensity=1;
            Time.unscaledTime=5f;
            p.HandleRoomLighting(RoomLightingWire.Encode(ProtocolRevision,++sample,3,0,RoomLightingWire.Active,
                new float[]{2,10,6,3,0.25f,0.5f,0.75f,1}));
            p.TickRoomLighting();
            Check(p.VisualRoom()==room && d.PlayerLightRadius==10,"lease initial frame");
            Time.unscaledTime=6.999f; p.TickRoomLighting();
            Check(p.VisualRoom()==room && d.PlayerLightRadius==10,"lease remains live before two seconds");
            Time.unscaledTime=7f; p.TickRoomLighting();
            Check(p.VisualRoom()==null && d.PlayerLightRadius==4 && RenderSettings.ambientIntensity==1,"lease expires at two seconds");
            p.HandleRoomLighting(RoomLightingWire.Encode(ProtocolRevision,++sample,3,0,RoomLightingWire.Active,
                new float[]{3,12,6,3,0.25f,0.5f,0.75f,1}));
            p.TickRoomLighting();
            Check(p.VisualRoom()==room && d.PlayerLightRadius==12 && RenderSettings.ambientIntensity==3,"newer frame renews lease");
            Time.unscaledTime=8.999f; p.TickRoomLighting();
            Check(p.VisualRoom()==room && d.PlayerLightRadius==12,"renewed lease remains live");
            Time.unscaledTime=9f; p.TickRoomLighting();
            Check(p.VisualRoom()==null && d.PlayerLightRadius==4 && RenderSettings.ambientIntensity==1,"renewed lease expires");
        }
        static void SetLighting(Dungeon d,Pixelator px,float[] v) {
            RenderSettings.ambientIntensity=v[0]; d.PlayerLightRadius=v[1]; d.PlayerLightIntensity=v[2]; px.pointLightMultiplier=v[3];
            d.PlayerLightColor=new Color(v[4],v[5],v[6],v[7]);
        }
        static bool LightingMatches(Dungeon d,Pixelator px,float[] v) {
            Color c=d.PlayerLightColor;
            return RenderSettings.ambientIntensity==v[0] && d.PlayerLightRadius==v[1] && d.PlayerLightIntensity==v[2] &&
                px.pointLightMultiplier==v[3] && c.r==v[4] && c.g==v[5] && c.b==v[6] && c.a==v[7];
        }
        static bool SampleMatches(byte[] packet,float[] values) {
            if (!RoomLightingWire.Valid(packet,ProtocolRevision)) return false;
            for (int i=0;i<values.Length;i++) if (BitConverter.ToSingle(packet,20+i*4)!=values[i]) return false;
            return true;
        }
        static IEnumerator OneStep(Action step) { step(); yield return null; }
        static void ExerciseHostSample() {
            var p=Instance=new EtgMultiplayerPlugin { hosting=true, sessionStarted=true };
            var room=new RoomHandler(); room.area.basePosition.x=4;
            var d=new Dungeon { PreventPlayerLightInDarkTerrifyingRooms=true };
            var px=Pixelator.Instance=new Pixelator();
            GameManager.Instance=new GameManager { Dungeon=d, PrimaryPlayer=new PlayerController { CurrentRoom=room } };
            float[] before={1,11,21,2,0.125f,0.375f,0.625f,0.875f}, sampled={3,33,43,4,0.25f,0.5f,0.75f,1};
            SetLighting(d,px,before);
            int nativeSteps=0;
            IEnumerator native=OneStep(delegate { nativeSteps++; SetLighting(d,px,sampled); d.PlayerIsLight=true; });
            IEnumerator observed=native;
            ObserveRoomLightingCoroutine(room,true,ref observed);
            Check(!Object.ReferenceEquals(observed,native) && observed.MoveNext() && nativeSteps==1,"host advances one wrapped step");
            var row=p.observedRoomLighting[room];
            Check(SampleMatches(row.Packet,sampled) && (row.Packet[5]&RoomLightingWire.Active)!=0 &&
                BitConverter.ToUInt32(row.Packet,8)==1,"host coroutine captures active sample");
            Check(LightingMatches(d,px,before) && !d.PlayerIsLight,"host restores eight prior values after step");
            Check(!observed.MoveNext() && !observed.MoveNext() && nativeSteps==1,"host coroutine finishes without an extra step");
            Check(p.observedRoomLighting[room]==row && SampleMatches(row.Packet,sampled) &&
                (row.Packet[5]&RoomLightingWire.Active)==0 && row.TerminalRepeats==3 &&
                BitConverter.ToUInt32(row.Packet,8)==2,"host terminal advances and keeps last observed values");
            Check(LightingMatches(d,px,before) && !d.PlayerIsLight,"host terminal restores eight prior values");
            Time.unscaledTime=10f; p.TickRoomLighting();
            Check(SampleMatches(p.sentLighting,sampled) && BitConverter.ToUInt32(p.sentLighting,8)==3 &&
                BitConverter.ToUInt32(row.Packet,8)==2 && row.TerminalRepeats==2,"outer host tick sends a sequenced terminal clone");
            p.ClearRoomLightingObservation();
            Check(LightingMatches(d,px,before) && p.observedRoomLighting.Count==0 && p.roomLightingSequence==0,"host reset retains prior values");
            Instance=null;
        }
        public static int VerifyLighting09() { Exercise(false); Exercise(true); ExerciseLease(); ExerciseHostSample(); return checks; }
    }
}
'@
$model = Compile-CSharp5 (@($project) + @($fixture))
$count = $model.GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)::VerifyLighting09()
$mutations = @(
    @{Unit=1; Before='TickRoomLightingVisual();'; After=''; Reason='active frame applies'}
    @{Unit=4; Before='sample(!more);'; After=''; Reason='host coroutine captures active sample'}
    @{Unit=1; Before='stream.TryGet(Time.unscaledTime, out frame)'; After='stream.TryGet(5f, out frame)'; Reason='lease expires at two seconds'}
)
foreach ($m in $mutations) {
    $mutant = [string[]]$project.Clone()
    if ([regex]::Matches($mutant[$m.Unit],[regex]::Escape($m.Before)).Count -ne 1) { throw "Missing unique mutation anchor: $($m.Before)" }
    $mutant[$m.Unit] = $mutant[$m.Unit].Replace($m.Before,$m.After)
    $type = (Compile-CSharp5 (@($mutant) + @($fixture))).GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)
    $failure = $null
    try { $null = $type::VerifyLighting09() } catch { $failure = $_.Exception.GetBaseException().Message }
    if ($failure -cne $m.Reason) { throw "Expected $($m.Reason); received $failure" }
    "NEGATIVE W11-09: $failure"
}
"PASS T3-P2-W11-09: Roslyn src=$($audit::Files); private room fields=1; external raw writes/ref/out=0/0/0; mutable collection escapes=0; negative controls=$($audit::Negatives)/5; C#5 in-memory host/client projection checks=$count."
