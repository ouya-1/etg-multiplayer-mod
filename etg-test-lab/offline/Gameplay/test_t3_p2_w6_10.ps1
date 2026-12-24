#requires -Version 7.0
# #2699: all-source ownership gate and memory-only execution of the real client entry/door paths.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$files = [string[]]@(Get-EtgmSourceFile (Join-Path $root 'src') | ForEach-Object FullName)
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class RoomEntryAudit2699
{
    const string Owner = "ClientRoomEntryDoorStateCore", Holder = "clientRoomEntryDoors";
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Need(bool value, string why) { if (!value) throw new Exception(why); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static bool Target(SyntaxToken t) { return t.IsKind(SyntaxKind.IdentifierToken) && (t.ValueText == "pendingClientRoomEntry" || t.ValueText == "lastClientDoorState"); }
    static MethodDeclarationSyntax Method(TypeDeclarationSyntax c, string name)
    { return c.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name); }
    static ClassDeclarationSyntax Class(SyntaxNode root, string name)
    { return root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == name); }
    static bool Statements(MethodDeclarationSyntax m, params string[] expected)
    { return m.Body.Statements.Select(Flat).SequenceEqual(expected); }

    // There are no independent readers, so reject every target identifier outside the exact
    // owner. Inside it, a ref/out argument or address is a leak even when passed to a helper.
    static string Leak(SyntaxNode root, ClassDeclarationSyntax owner)
    {
        foreach (var t in root.DescendantTokens().Where(Target))
        {
            var parents = t.Parent.AncestorsAndSelf();
            var nearest = parents.OfType<TypeDeclarationSyntax>().FirstOrDefault();
            if (owner == null || nearest == null || nearest.SyntaxTree != owner.SyntaxTree || !nearest.Span.Equals(owner.Span))
                return "outside owner: " + t.GetLocation().GetLineSpan();
            if (parents.OfType<ArgumentSyntax>().Any(a => a.RefKindKeyword.RawKind != 0) ||
                parents.Any(n => n.IsKind(SyntaxKind.MakeRefExpression) || n.IsKind(SyntaxKind.AddressOfExpression) || n.IsKind(SyntaxKind.RefExpression)))
                return "by-reference field: " + t.GetLocation().GetLineSpan();
        }
        if (root.ContainsDirectives && root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia))
                .Any(t => SyntaxFactory.ParseTokens(t.ToString()).Any(Target))) return "conditional field access";
        return null;
    }

    public static string[] Project(string[] files, out int negatives)
    {
        ClassDeclarationSyntax core = null, room = null, ledger = null, rules = null;
        FieldDeclarationSyntax holder = null, sealHolder = null, timedWave = null;
        ClassDeclarationSyntax sealSnapshot = null;
        MethodDeclarationSyntax entered = null, seal = null, clear = null, key = null;
        foreach (string file in files)
        {
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), Options, file);
            var root = tree.GetRoot();
            var error = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
            Need(error == null, "source syntax " + error);
            var here = root.DescendantNodes().OfType<ClassDeclarationSyntax>().SingleOrDefault(c => c.Identifier.ValueText == Owner);
            var leak = Leak(root, here);
            Need(leak == null, file + ": " + leak);
            if (here != null)
            {
                Need(Path.GetFileName(file) == "EtgMultiplayerClientRoomEntryDoorStateCore.cs" &&
                    !root.DescendantNodes().OfType<ClassDeclarationSyntax>().Any(c => c.Identifier.ValueText == "EtgMultiplayerPlugin") &&
                    core == null && here.Parent is NamespaceDeclarationSyntax && ((NamespaceDeclarationSyntax)here.Parent).Name.ToString() == "EtgMultiplayer"
                    && here.Modifiers.Any(SyntaxKind.InternalKeyword) && here.Modifiers.Any(SyntaxKind.SealedKeyword), "duplicate or non-internal namespace-level core");
                core = here;
            }
            foreach (var f in root.DescendantNodes().OfType<FieldDeclarationSyntax>().Where(f => f.Declaration.Type.GetLastToken().ValueText == Owner))
            {
                Need(holder == null && f.Parent is ClassDeclarationSyntax && ((ClassDeclarationSyntax)f.Parent).Identifier.ValueText == "EtgMultiplayerPlugin"
                    && Flat(f) == "privatereadonly" + Owner + Holder + "=new" + Owner + "();", "expected one per-plugin readonly owner");
                holder = f;
            }
            string leaf = Path.GetFileName(file);
            if (leaf == "EtgMultiplayerRooms.cs")
            {
                var plugin = Class(root, "EtgMultiplayerPlugin");
                entered = Method(plugin, "ClientRoomEnteredPostfix"); clear = Method(plugin, "ClearNetworkRooms");
                key = Method(plugin, "NetworkRoomKey"); room = Class(plugin, "NetworkRoom");
                timedWave = plugin.Members.OfType<FieldDeclarationSyntax>().Single(field => field.Declaration.Variables.Any(variable => variable.Identifier.ValueText == "TimedWavePending"));
            }
            if (leaf == "EtgMultiplayerModSessionFloorBridge.cs")
            {
                sealSnapshot = Class(root, "CurrentRoomSealSnapshotCore");
                sealHolder = root.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Type.ToString() == "CurrentRoomSealSnapshotCore");
            }
            if (leaf == "EtgMultiplayerRoomAdmission.cs") seal = Method(Class(root, "EtgMultiplayerPlugin"), "SealClientEnteredRoom");
            if (leaf == "RoomEntrySealRules.cs") rules = Class(root, "RoomEntrySealRules");
            if (leaf == "EtgMultiplayerNetworkRoomApplyLedgerCore.cs") ledger = Class(root, "NetworkRoomApplyLedgerCore");
        }
        Need(core != null && holder != null && room != null && ledger != null && rules != null && entered != null && seal != null && clear != null && key != null && sealSnapshot != null && sealHolder != null, "missing production members");
        var storage = core.Members.OfType<FieldDeclarationSyntax>().Select(Flat).OrderBy(x => x).ToArray();
        Need(storage.SequenceEqual(new[] { "privateNetworkRoomlastClientDoorState;", "privateRoomHandlerpendingClientRoomEntry;" }), "two private instance references with null defaults");
        var view = core.Members.OfType<StructDeclarationSyntax>().Single();
        Need(view.Identifier.ValueText == "Baseline" && view.Members.OfType<FieldDeclarationSyntax>().Select(Flat).OrderBy(x => x).SequenceEqual(
            new[] { "internalreadonlyboolOnEntry,WasSealed;", "internalreadonlyintReleases,Enemies;" })
            && view.Members.All(m => m is FieldDeclarationSyntax || m is ConstructorDeclarationSyntax), "baseline must expose scalar copies only");
        foreach (var m in core.Members)
        {
            if (m is FieldDeclarationSyntax || m == view) continue;
            var method = m as MethodDeclarationSyntax;
            Need(method != null && !method.Modifiers.Any(SyntaxKind.StaticKeyword) && (Flat(method.ReturnType) == "bool" || Flat(method.ReturnType) == "void"), "mutable/writable core API: " + m);
            foreach (var p in method.ParameterList.Parameters)
                Need(p.Modifiers.Count == 0 || (method.Identifier.ValueText == "TryGetBaseline" && Flat(p) == "outBaselinebaseline"), "ref/out must not expose any backing reference");
        }
        Need(Statements(Method(core, "BeginEntry"), "pendingClientRoomEntry=room;", "lastClientDoorState=null;"), "entry write order");
        Need(Statements(Method(core, "RememberEntryBaseline"), "lastClientDoorState=state;"), "priming must not consume the pending room");
        Need(Statements(Method(core, "AcceptDoorState"), "pendingClientRoomEntry=null;", "lastClientDoorState=state;"), "accepted observation write order");
        var reset = Method(core, "Reset");
        Need(Statements(reset, "pendingClientRoomEntry=null;", "lastClientDoorState=null;"), "reset write order");

        // Exercise the exact real reset segment, not a reconstructed/reset-only substitute.
        var statements = clear.Body.Statements.ToArray();
        int pos = Array.FindIndex(statements, s => Flat(s) == Holder + ".Reset();");
        Need(pos > 0 && pos + 1 < statements.Length && Flat(statements[pos - 1]) == "ClearClientRoomMusic();" && Flat(statements[pos + 1]) == "networkRooms.Clear();", "reset must precede clearing the room table");
        string resetSegment = "void ClearDoorSegment() {" + string.Join("\n", statements.Skip(pos - 1).Take(3).Select(s => s.ToString())) + "}";

        negatives = 0;
        string[] external = { "p.pendingClientRoomEntry = null;", "((p)).@lastClientDoorState = next;", "Take(ref p.lastClientDoorState);", "Take(out p.pendingClientRoomEntry);", "var read = p.lastClientDoorState;" };
        foreach (string s in external)
        {
            var root = CSharpSyntaxTree.ParseText("class Other { void M() { " + s + " } }", Options).GetRoot();
            Need(!root.ContainsDiagnostics && Leak(root, null) != null, "missed external negative: " + s); negatives++;
        }
        var disabled = CSharpSyntaxTree.ParseText("class Other {\n#if OFF\nvoid M(){ p.pendingClientRoomEntry=null; }\n#endif\n}", Options).GetRoot();
        Need(!disabled.ContainsDiagnostics && Leak(disabled, null) == "conditional field access", "missed conditional write"); negatives++;
        var inside = CSharpSyntaxTree.ParseText("class " + Owner + " { object lastClientDoorState; void M(){ Take(ref lastClientDoorState); } }", Options).GetRoot();
        Need(!inside.ContainsDiagnostics && Leak(inside, Class(inside, Owner)).StartsWith("by-reference field:"), "missed internal ref escape"); negatives++;
        var reversed = reset.WithBody(reset.Body.WithStatements(SyntaxFactory.List(reset.Body.Statements.Reverse())));
        Need(!Statements(reversed, "pendingClientRoomEntry=null;", "lastClientDoorState=null;"), "missed reversed reset"); negatives++;

        return new[] { string.Join("\n", new SyntaxNode[] { room, timedWave, holder, sealSnapshot, sealHolder, key, entered, seal }.Select(n => n.ToString())) + "\n" + resetSegment,
            core.ToString() + "\n" + ledger.ToString() + "\n" + rules.ToString() };
    }
}
'@
$negative = 0
$parts = [RoomEntryAudit2699]::Project($files, [ref]$negative)

$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
namespace W610RoomEntry
{
    using NetworkRoom = EtgMultiplayerPlugin.NetworkRoom;
    public struct IntVector2 { internal int x, y; internal IntVector2(int x, int y) { this.x = x; this.y = y; } }
    enum RoomEventTriggerAction { SEAL_ROOM }
    enum RoomEventTriggerCondition { ON_ENTER, ON_ENTER_WITH_ENEMIES }
    class RoomEventDefinition { internal RoomEventTriggerAction action; internal RoomEventTriggerCondition condition; }
    class Prototype { internal RoomEventDefinition[] roomEvents; }
    class Area { internal IntVector2 basePosition; internal bool IsProceduralRoom = true; internal Prototype runtimePrototypeData = new Prototype(); }
    public class RoomHandler {
        internal enum NPCSealState { SealNone, Sealed }
        internal Area area = new Area(); internal bool IsSealed; internal NPCSealState npcSealState;
        internal int seals, opens; internal Action nativeSeal, nativeOpen;
        internal void SealRoom() { if (nativeSeal != null) nativeSeal(); seals++; IsSealed = true; }
        internal void UnsealRoom() { if (nativeOpen != null) nativeOpen(); opens++; IsSealed = false; }
        internal string GetRoomName() { return "fixture"; }
    }
    public class PlayerController { internal RoomHandler CurrentRoom, footprint; internal bool alive = true; }
    class DungeonData { internal List<RoomHandler> rooms = new List<RoomHandler>(); }
    class Dungeon { internal DungeonData data = new DungeonData(); }
    class GameManager { internal static GameManager Instance; internal Dungeon Dungeon = new Dungeon(); internal PlayerController PrimaryPlayer; }
    static class Time { internal static float unscaledTime; }
    /* real door owner, rules and apply ledger */
    public class EtgMultiplayerPlugin
    {
        /* real state type, holder, entry, application and reset segment */
        static EtgMultiplayerPlugin Instance;
        bool IsClient = true, sessionStarted = true, hosting, held;
        bool CurrentRoomSealed { get { return (bool)typeof(CurrentRoomSealSnapshotCore).GetField("currentRoomSealed",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(currentRoomSealSnapshot); } }
        readonly NetworkRoomApplyLedgerCore networkRoomLedger = new NetworkRoomApplyLedgerCore();
        readonly HashSet<RoomHandler> ghostExploredRooms = new HashSet<RoomHandler>();
        readonly RoomTable networkRooms = new RoomTable();
        sealed class RoomTable : Dictionary<int, NetworkRoom> {
            internal Action beforeLookup, beforeClear;
            public new bool TryGetValue(int key, out NetworkRoom state) { if (beforeLookup != null) beforeLookup(); return base.TryGetValue(key, out state); }
            public new void Clear() { if (beforeClear != null) beforeClear(); base.Clear(); }
        }
        Action beforeMusicClear;
        void ClearClientRoomMusic() { if (beforeMusicClear != null) beforeMusicClear(); }
        static RoomHandler SampleRoomFootprint(PlayerController p) { return p.footprint; }
        RoomHandler ResolveFootprintRoom(RoomHandler sample, RoomHandler previous) { return sample; }
        bool IsLivingLocalRoomOccupant(PlayerController p) { return p != null && p.alive; }
        bool BossAssemblyHolding(RoomHandler r) { return held; }
        static bool IsPermanentSecretRoom(RoomHandler r) { return false; }
        void AdoptSilentBossRoomOnHostJoin(RoomHandler r) {}
        void PublishNetworkRoom(RoomHandler r) {}
        void LogBoth(string message) {}

        static int checks;
        static void Check(bool ok, string why) { if (!ok) throw new Exception(why); checks++; }
        static readonly FieldInfo Pending = typeof(ClientRoomEntryDoorStateCore).GetField("pendingClientRoomEntry", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo Last = typeof(ClientRoomEntryDoorStateCore).GetField("lastClientDoorState", BindingFlags.Instance | BindingFlags.NonPublic);
        void Expect(RoomHandler pending, NetworkRoom last, string why) {
            Check(object.ReferenceEquals(Pending.GetValue(clientRoomEntryDoors), pending), why + ": pending room");
            Check(object.ReferenceEquals(Last.GetValue(clientRoomEntryDoors), last), why + ": last state");
        }
        static RoomHandler Room(int x, int y) { var r = new RoomHandler(); r.area.basePosition = new IntVector2(x, y); return r; }
        static NetworkRoom State(RoomHandler r, byte flags, byte revision, int enemies) {
            return new NetworkRoom { origin = r.area.basePosition, flags = flags, remoteDoorRevision = revision, enemies = enemies };
        }

        public static int Run()
        {
            var p = new EtgMultiplayerPlugin(); var q = new EtgMultiplayerPlugin();
            var a = Room(1, 1); var b = Room(2, 1); var c = Room(1, 2);
            var oldA = State(a, 1, 6, 4); var local = new PlayerController { CurrentRoom = b };
            Instance = p; var gm = GameManager.Instance = new GameManager { PrimaryPlayer = local };
            gm.Dungeon.data.rooms.Add(a); gm.Dungeon.data.rooms.Add(b);
            p.Expect(null, null, "first default"); q.Expect(null, null, "second default");
            Check(!object.ReferenceEquals(p.clientRoomEntryDoors, q.clientRoomEntryDoors), "shared owner");

            q.clientRoomEntryDoors.BeginEntry(a); q.clientRoomEntryDoors.RememberEntryBaseline(oldA);
            p.clientRoomEntryDoors.AcceptDoorState(oldA);
            ClientRoomEntryDoorStateCore.Baseline baseline;
            Check(!p.clientRoomEntryDoors.TryGetBaseline(a, oldA, out baseline), "same accepted snapshot reference");
            var equalButDistinct = State(a, oldA.flags, oldA.remoteDoorRevision, oldA.enemies);
            Check(p.clientRoomEntryDoors.TryGetBaseline(a, equalButDistinct, out baseline) && !baseline.OnEntry
                && baseline.WasSealed && baseline.Releases == 3 && baseline.Enemies == 4, "distinct snapshot with identical values");
            a.IsSealed = true; a.npcSealState = RoomHandler.NPCSealState.Sealed;
            a.nativeOpen = delegate { Check(p.networkRoomLedger.IsApplying, "vacated-room apply guard"); };
            int lookups = 0;
            p.networkRooms.beforeLookup = delegate { p.Expect(b, null, "armed before snapshot lookup"); lookups++; };
            ClientRoomEnteredPostfix(b, local);
            Check(lookups == 1 && a.opens == 1 && a.npcSealState == RoomHandler.NPCSealState.SealNone && !p.networkRoomLedger.IsApplying, "real OnEntered without snapshot");
            p.Expect(b, null, "missing state retained"); q.Expect(a, oldA, "other plugin after first entry");
            var first = State(b, 1, 0, 2);
            p.SealClientEnteredRoom(b, first); p.Expect(b, null, "doorway did not consume entry");
            local.footprint = b; p.held = true;
            p.SealClientEnteredRoom(b, first); p.Expect(b, null, "held assembly did not consume entry");
            p.held = false; local.alive = false;
            p.SealClientEnteredRoom(b, first); p.Expect(b, null, "nonliving occupant did not consume entry");
            local.alive = true;
            b.nativeSeal = delegate { p.Expect(null, first, "accepted before native seal"); Check(p.networkRoomLedger.IsApplying, "native apply guard"); };
            p.SealClientEnteredRoom(b, first);
            Check(b.IsSealed && b.seals == 1 && p.CurrentRoomSealed && !p.networkRoomLedger.IsApplying, "first accepted seal");
            b.nativeSeal = null; b.IsSealed = false;
            p.SealClientEnteredRoom(b, first);
            Check(!b.IsSealed && b.seals == 1, "same accepted object is not a fresh edge");

            // The host's release predates this entry: prime it, retain it while blocked, then seal once.
            var cached = State(b, 0, 8, 2); p.networkRooms[NetworkRoomKey(b.area.basePosition)] = cached;
            local.footprint = null; ClientRoomEnteredPostfix(b, local);
            p.Expect(b, cached, "cached baseline with pending entry"); Check(lookups == 2 && !b.IsSealed, "cached but blocked");
            local.footprint = b; p.SealClientEnteredRoom(b, cached);
            p.Expect(null, cached, "accepted cached state"); Check(b.IsSealed && b.seals == 2, "pre-entry release was not replayed");
            var released = State(b, 0, 10, 2); p.SealClientEnteredRoom(b, released);
            Check(!b.IsSealed && b.opens == 1, "new release opened this room");
            p.SealClientEnteredRoom(b, released); Check(b.opens == 1, "no duplicate release");

            // A revival changes rooms without OnEntered. Isolate the prior seal and enemy
            // count, with only x or only y changing; both new rooms have a real late wave.
            p.clientRoomEntryDoors.AcceptDoorState(State(a, 1, 0, 0));
            p.SealClientEnteredRoom(b, State(b, 0, 0, 1)); Check(b.IsSealed && b.seals == 3, "old x-room seal leaked into new room");
            local.CurrentRoom = local.footprint = c;
            p.clientRoomEntryDoors.AcceptDoorState(State(a, 0, 0, 4));
            p.SealClientEnteredRoom(c, State(c, 0, 0, 1)); Check(c.IsSealed && c.seals == 1, "old y-room enemies masked a late wave");
            c.IsSealed = false; p.SealClientEnteredRoom(c, State(c, 0, 0, 1));
            Check(c.seals == 1 && !c.IsSealed, "same-origin live snapshot replayed a late wave");
            p.clientRoomEntryDoors.AcceptDoorState(State(c, 1, 0, 1)); c.IsSealed = true;
            p.SealClientEnteredRoom(c, State(c, 0, 0, 1)); Check(!c.IsSealed && c.opens == 1, "same-origin seal drop ignored");

            // Application commits first, even if native presentation then throws; restore the outer guard.
            var failState = State(c, 1, 0, 2);
            c.nativeSeal = delegate { p.Expect(null, failState, "commit before native failure"); throw new InvalidOperationException("native"); };
            p.networkRoomLedger.BeginApply();
            try { p.SealClientEnteredRoom(c, failState); Check(false, "native exception missing"); }
            catch (InvalidOperationException ex) { Check(ex.Message == "native", "unexpected native exception"); }
            Check(p.networkRoomLedger.IsApplying, "outer apply was lost"); p.networkRoomLedger.RestoreApply(false);

            // Observe the real caller on both sides of reset, including the contents of the table.
            p.clientRoomEntryDoors.BeginEntry(b); p.clientRoomEntryDoors.RememberEntryBaseline(cached);
            int boundaries = 0;
            p.beforeMusicClear = delegate { p.Expect(b, cached, "reset too early"); boundaries++; };
            p.networkRooms.beforeClear = delegate { p.Expect(null, null, "room table cleared before owner reset"); Check(p.networkRooms.Count == 1, "table cleared early"); boundaries++; };
            p.ClearDoorSegment();
            Check(boundaries == 2 && p.networkRooms.Count == 0, "reset segment did not finish");
            p.Expect(null, null, "reset finished"); q.Expect(a, oldA, "first reset affected other plugin");
            return checks;
        }
    }
}
'@
$fixture = $fixture.Replace('/* real state type, holder, entry, application and reset segment */', $parts[0]).Replace('/* real door owner, rules and apply ledger */', $parts[1])
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/warn:0'
$cases = [W610RoomEntry.EtgMultiplayerPlugin]::Run()
Write-Output "PASS T3-P2-W6-10 src=$($files.Count) privateFields=2 pluginHolders=1 externalWrites=0 externalReads=0 fieldRefOut=0 mutableEscapes=0 negatives=$negative runtimeChecks=$cases CSharp5=in-memory"
