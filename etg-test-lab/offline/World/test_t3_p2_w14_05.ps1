# Offline ownership audit and C# 5 projections. No installation, game, or disk compilation.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
foreach ($dll in 'Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME $dll))
}
$paths = @([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator))
$paths += [Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpCompilation].Assembly.Location
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@($paths | Sort-Object -Unique | ForEach-Object {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_)
})
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Compile-InMemory([string]$name, [string[]]$sources) {
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($source in $sources) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$options)
    })
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($name,$trees,
        $refs,[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary))
    $stream = [IO.MemoryStream]::new()
    try {
        $result = $comp.Emit($stream)
        if (!$result.Success) { throw (($result.Diagnostics | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine) }
        return [Reflection.Assembly]::Load($stream.ToArray())
    } finally { $stream.Dispose() }
}
$audit = @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class SealAudit05 {
    const string Field = "currentRoomSealed";
    const string Core = "CurrentRoomSealSnapshotCore";
    public static int Files, Negatives;
    static readonly CSharpParseOptions Opt = new CSharpParseOptions(LanguageVersion.CSharp5);
    static SyntaxNode Parse(string s) { return CSharpSyntaxTree.ParseText(s, Opt).GetRoot(); }
    static IEnumerable<string> Sources(string directory) {
        foreach (var path in Directory.EnumerateFileSystemEntries(directory)) {
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0) throw new Exception("Unverified link: " + path);
            if ((attributes & FileAttributes.Directory) != 0) {
                foreach (var child in Sources(path)) yield return child;
            } else if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) yield return path;
        }
    }
    static void Require(bool ok, string why) { if (!ok) throw new Exception(why); }
    static int Violations(SyntaxNode root, bool ownerFile) {
        int bad = 0;
        // No compatibility readers exist. Reject *any* external identifier use, including qualified,
        // compound, ref/out, and escaped identifiers. Strings and comments are not identifier uses.
        foreach (var token in root.DescendantTokens()) {
            if (!token.IsKind(SyntaxKind.IdentifierToken) || token.ValueText != Field) continue;
            var ancestors = token.Parent.AncestorsAndSelf();
            var owner = ancestors.OfType<ClassDeclarationSyntax>().FirstOrDefault();
            var outer = owner == null ? null : owner.Parent as ClassDeclarationSyntax;
            if (!ownerFile || owner == null || owner.Identifier.ValueText != Core || outer == null
                || outer.Identifier.ValueText != "EtgMultiplayerPlugin"
                || ancestors.OfType<ArgumentSyntax>().Any(a => a.RefOrOutKeyword.RawKind != 0)) bad++;
        }
        foreach (var trivia in root.DescendantTrivia()) {
            if (trivia.IsKind(SyntaxKind.DisabledTextTrivia)
                && SyntaxFactory.ParseTokens(trivia.ToFullString()).Any(t => t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == Field)) bad++;
        }
        return bad;
    }
    static SyntaxNode Source(string root, string name) { return Parse(File.ReadAllText(Path.Combine(root, name))); }
    static MethodDeclarationSyntax Method(SyntaxNode tree, string name) {
        return tree.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
    }
    public static string Project(string root) {
        string src = Path.Combine(root,"src"), relative = "Session/EtgMultiplayerModSessionFloorBridge.cs";
        string bridge = Path.GetFullPath(Path.Combine(src,relative));
        foreach(var path in Sources(src)) {
            Files++;
            var code = File.ReadAllText(path);
            var tree = Parse(code);
            if ((code.Contains(Field) || code.Contains("\\u") || code.Contains("\\U")) &&
                Violations(tree,string.Equals(path,bridge,StringComparison.OrdinalIgnoreCase)) != 0)
                throw new Exception("External/escaped seal snapshot field: " + path);
        }
        var controls = new [] { "p.currentRoomSealed = true;", "Use(ref p.currentRoomSealed);",
            "Use(out p.currentRoomSealed);", "p.\\u0063urrentRoomSealed ^= true;" };
        foreach(var stmt in controls) {
            Require(Violations(Parse("class Outside { void F() { " + stmt + " } }"),false) == 1,"negative not rejected: " + stmt);
            Negatives++;
        }
        var b = Source(src,relative);
        var owner = b.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == Core);
        var field = owner.Members.OfType<FieldDeclarationSyntax>().Single();
        Require(field.Modifiers.Any(SyntaxKind.PrivateKeyword) && !field.Modifiers.Any(SyntaxKind.StaticKeyword)
            && field.Declaration.Type.ToString() == "bool" && field.Declaration.Variables.Single().Identifier.ValueText == Field,
            "snapshot must have exactly one private instance bool");
        Require(owner.Members.Count == 4 && owner.Members.OfType<MethodDeclarationSyntax>().All(m =>
            (m.ReturnType.ToString() == "bool" || m.ReturnType.ToString() == "void")
            && m.ParameterList.Parameters.All(p => !p.Modifiers.Any())), "mutable or byref surface");
        var member = b.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Type.ToString() == Core);
        Require(member.Modifiers.Any(SyntaxKind.PrivateKeyword) && member.Modifiers.Any(SyntaxKind.ReadOnlyKeyword)
            && !member.Modifiers.Any(SyntaxKind.StaticKeyword), "holder not private readonly instance");
        var entry = Method(Source(src,"World/EtgMultiplayerRoomAdmission.cs"),"SealClientEnteredRoom");
        var batch = Method(Source(src,"World/EtgMultiplayerRooms.cs"),"TickNetworkRooms").Body.Statements.OfType<TryStatementSyntax>().Single();
        var clean = Method(Source(src,"Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs"),"ClearEnemies").Body.Statements;
        int i = Enumerable.Range(0,clean.Count).Single(n => clean[n].ToString() == "nextEnemyId = 0;");
        Require(clean[i+1].ToString() == "currentRoomSealSnapshot.ClearOnEnemyReset();" && clean[i+2].ToString() == "ClearWorldCoins();",
            "enemy-ID reset / seal reset / coin clear order");
        // Extract the actual observer call after the room-clear branches and before continue.
        var own = batch.DescendantNodes().OfType<ExpressionStatementSyntax>().Single(s => s.ToString() == "currentRoomSealSnapshot.ReadBackNativeRoom(room);");
        var ownBlock = (BlockSyntax)own.Parent;
        Require(ownBlock.Statements.Last() is ContinueStatementSyntax && ownBlock.Statements[ownBlock.Statements.Count-2] == own &&
            ((IfStatementSyntax)ownBlock.Parent).Condition.ToString() == "room == gm.PrimaryPlayer.CurrentRoom","own-room readback control flow");
        var snapshot = Source(src,"World/EtgMultiplayerRooms.cs").DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "NetworkRoom");
        var timedWave = snapshot.Parent.ChildNodes().OfType<FieldDeclarationSyntax>().Single(declaration => declaration.Declaration.Variables.Any(variable => variable.Identifier.ValueText == "TimedWavePending"));
        return snapshot + "\n" + timedWave + "\n" + owner + "\n" + member + "\n" + Method(b,"HandleRoomSeal") + "\n" + entry +
            "\nvoid Batch() { GameManager gm = GameManager.Instance; networkRoomLedger.BeginApply(); " + batch + " }\n" +
            "void EnemyResetProjection() { " + clean[i] + " " + clean[i+1] + " " + clean[i+2] + " }";
    }
}
'@
[void](Compile-InMemory 'CurrentRoomSealAudit05' $audit)
$projection = [SealAudit05]::Project($root)
$fixture = @'
using System;
using System.Reflection;
using System.Collections.Generic;
using Dungeonator;
namespace Dungeonator {
    public sealed class RoomHandler {
        public bool IsSealed, Refuse, Throw;
        public int Calls, Wakes;
        public Action<bool> DuringDoor;
        public Action DuringWake;
        public enum NPCSealState { SealNone, SealAll }
        public enum ActiveEnemyType { All, RoomClear }
        public NPCSealState npcSealState;
        public RoomHandler area { get { return this; } } public int basePosition;
        public void SealRoom() { Door(true); } public void UnsealRoom() { Door(false); }
        void Door(bool close) { Calls++; if(DuringDoor != null) DuringDoor(close);
            if(Throw) throw new Exception("native refused"); if(!Refuse) IsSealed = close; }
        public string GetRoomName() { return ""; } public int GetActiveEnemiesCount(ActiveEnemyType type) { return 0; }
        public void SetRoomActive(bool v) { Wakes++; if(DuringWake != null) DuringWake(); }
    }
}
namespace EtgMultiplayer {
class PlayerController { public RoomHandler CurrentRoom; public float RealtimeEnteredCurrentRoom; public void OnRoomCleared() {} }
class GameManager {
    public static GameManager Instance = new GameManager(); public PlayerController PrimaryPlayer = new PlayerController();
    public GameManager Dungeon { get { return this; } } public GameManager data { get { return this; } }
    public List<RoomHandler> rooms = new List<RoomHandler>();
}
public struct IntVector2 { public int x, y; }
class Ledger { public bool Applying; public bool BeginApply() { bool old = Applying; Applying = true; return old; }
    public void RestoreApply(bool old) { Applying = old; } }
class Arrival { public int Count; public void QueueRoomSeal() { Count++; } }
class RoomEntrySealRules { public static bool WillSealOnEntry(RoomHandler r,bool l,bool e) { return false; } }
class Time { public static float unscaledTime; }
class RoomsState { public float clientSealDiagAt; }
public class EtgMultiplayerPlugin {
@@PRODUCT@@
    bool IsClient = true, pendingStartSeen, pendingRoomSealed; object currentFloorDescriptor, clientLoadingFloor;
    float followLoadTimer = -1f; Arrival floorArrival = new Arrival(); Ledger networkRoomLedger = new Ledger();
    ClientRoomEntryDoorStateCore clientRoomEntryDoors = new ClientRoomEntryDoorStateCore();
    RoomsState roomsState = new RoomsState(); HashSet<RoomHandler> awakeNetworkRooms = new HashSet<RoomHandler>();
    NetworkRoom notifyingRoomClear;
    Dictionary<int,NetworkRoom> networkRooms = new Dictionary<int,NetworkRoom>(); Action Music;
    bool BossAssemblyHolding(RoomHandler r) { return false; } bool IsLivingLocalRoomOccupant(PlayerController p) { return p != null; }
    RoomHandler SampleRoomFootprint(PlayerController p) { return p.CurrentRoom; }
    RoomHandler ResolveFootprintRoom(RoomHandler r, RoomHandler old) { return r; } int NetworkRoomKey(int i) { return i; }
    void TickClientRoomMusic(RoomHandler r,NetworkRoom n) { if(Music != null) Music(); }
    bool ConsumeClientRoomClear(int k,NetworkRoom n) { return false; } void ReconcileRoomMapTeleport(RoomHandler r,int f) {}
    void LogBoth(string s) {}
    bool Seen { get { return (bool)typeof(CurrentRoomSealSnapshotCore).GetField("currentRoomSealed",
        BindingFlags.NonPublic|BindingFlags.Instance).GetValue(currentRoomSealSnapshot); } }
    int id = 9, coinCalls; bool seenAtIdReset, seenAtCoinClear;
    int nextEnemyId { set { seenAtIdReset = Seen; id = value; } }
    void ClearWorldCoins() { coinCalls++; seenAtCoinClear = Seen; }
    void Packet(byte marker) { HandleRoomSeal(new byte[] {0,0,0,0,0,0,marker}); }
    static int checks;
    static void Check(bool test,string why) { if(!test) throw new Exception(why); checks++; }
    public static int Exercise() {
        var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
        var gm = GameManager.Instance; var room = new RoomHandler(); gm.PrimaryPlayer.CurrentRoom = room;
        Check(!a.Seen && !b.Seen,"defaults");
        a.Packet(0); Check(room.Calls == 0,"duplicate open");
        a.currentFloorDescriptor = new object();
        for(int i=0;i<3;i++) {
            a.clientLoadingFloor = i==0 ? new object() : null; a.followLoadTimer = i==1 ? 0f : -1f; a.pendingStartSeen = i==2;
            a.Packet(1); Check(a.pendingRoomSealed && !a.Seen && room.Calls == 0,"stage seal only");
            a.Packet(2); Check(!a.pendingRoomSealed && !a.Seen && room.Calls == 0,"stage last value only");
        }
        Check(a.floorArrival.Count == 6 && b.floorArrival.Count == 0,"loads are instance-local");
        a.pendingStartSeen = false; var beforeNative = new List<bool>(); var applyFlags = new List<bool>();
        room.DuringDoor = delegate(bool v) { beforeNative.Add(a.Seen); applyFlags.Add(a.networkRoomLedger.Applying); };
        a.Packet(1); a.Packet(1); Check(a.Seen && !b.Seen && room.IsSealed && room.Calls == 1 && !a.networkRoomLedger.Applying,"dedup & isolation");
        a.Packet(2); Check(!a.Seen && !room.IsSealed && room.Calls == 2,"only wire byte 1 means sealed");
        Check(beforeNative.Count == 2 && beforeNative[0] && !beforeNative[1] && applyFlags.TrueForAll(v => v),"commit before native operations");
        room.Throw = true; a.Packet(1); a.Packet(1); Check(a.Seen && room.Calls == 3 && !a.networkRoomLedger.Applying,"failure keeps accepted snapshot, restores ledger");
        room.Throw = false; room.DuringDoor = null; room.Refuse = true;
        a.networkRoomLedger.Applying = true; var sealedState = new NetworkRoom { flags=1 };
        a.SealClientEnteredRoom(room,sealedState);
        Check(!a.Seen && !room.IsSealed && room.Calls == 4 && a.networkRoomLedger.Applying,"entry reads actual refused seal and restores prior applying flag");
        room.IsSealed = true; a.SealClientEnteredRoom(room,new NetworkRoom());
        Check(a.Seen && room.IsSealed && room.Calls == 5,"entry reads actual refused unseal");
        room.Refuse = false; a.networkRoomLedger.Applying = false;
        var other = new RoomHandler(); a.networkRooms[0] = sealedState; gm.rooms.Add(room);
        a.awakeNetworkRooms.Add(other); a.Music = delegate { gm.PrimaryPlayer.CurrentRoom = other; };
        bool wakeSaw = true; other.DuringWake = delegate { wakeSaw = a.Seen; }; a.Batch();
        Check(!a.Seen && !wakeSaw && other.Wakes == 1 && !a.networkRoomLedger.Applying,"batch finally reads new current room, before activation");
        other.IsSealed = true; a.Batch(); Check(a.Seen,"batch reads sealed current even if not in ledger");
        gm.PrimaryPlayer.CurrentRoom = null; a.Batch(); Check(!a.Seen,"no current room -> false");
        a.Packet(1); b.Packet(1); a.EnemyResetProjection();
        Check(a.seenAtIdReset && a.id == 0 && !a.Seen && !a.seenAtCoinClear && a.coinCalls == 1 && b.Seen,"ID zero before seal clear, then coin clear; other instance untouched");
        return checks;
    }
}
}
'@
$doorCore = [IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerClientRoomEntryDoorStateCore.cs'))
[void](Compile-InMemory 'CurrentRoomSealRuntime05' @($fixture.Replace('@@PRODUCT@@',$projection), $doorCore))
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Exercise()
Write-Output "PASS W14-05 | src=$([SealAudit05]::Files) AST external field uses=0/ref-out escapes=0 | negative controls=$([SealAudit05]::Negatives) | C#5 in-memory runtime checks=$checks"
