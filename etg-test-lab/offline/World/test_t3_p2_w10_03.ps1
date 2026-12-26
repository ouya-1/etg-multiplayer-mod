#requires -Version 7.0
# Gitea #2739: inspect every C# source, then run actual owner/caller projections in memory.
$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W1003Audit
{
    const string Core = "MidRunJoinWarpIntentCore", Owner = "midRunJoinWarpIntent", Plugin = "EtgMultiplayerPlugin";
    const string CorePath = "Session/EtgMultiplayerMidRunJoinWarpIntentCore.cs";
    const string Flow = "MidRunJoinFlow", Alias = "WarpIntent", Host = "Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostEquipment.cs";
    const string Mid = "Session/EtgMultiplayerMidRunJoin.cs", Session = "Session/EtgMultiplayerSession.cs", Floors = "World/EtgMultiplayerFloors.cs";
    const string Pending = "clientHotJoinWarpPending", Floor = "clientHotJoinWarpFloor";
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);
    static readonly Dictionary<string,MethodDeclarationSyntax> methods = new Dictionary<string,MethodDeclarationSyntax>();
    static ClassDeclarationSyntax core, ghostFlag, flow;
    static FieldDeclarationSyntax owner;
    static PropertyDeclarationSyntax flowAlias, hostAlias, hostFlow;
    const string AliasBody = "internalMidRunJoinWarpIntentCoreWarpIntent{get{returnmidRunJoinWarpIntent;}}";
    const string HostAliasBody = "privateEtgMultiplayer.MidRunJoinWarpIntentCoremidRunJoinWarpIntent{get{returnMidRunJoin.WarpIntent;}}";
    static readonly List<string> enums = new List<string>();
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static void Need(bool ok, string why) { if (!ok) throw new Exception(why); }
    static bool IsCore(TypeDeclarationSyntax t, string file) {
        var parent = t == null ? null : t.Parent as NamespaceDeclarationSyntax;
        return file == CorePath && parent != null && parent.Parent is CompilationUnitSyntax
            && parent.Name.ToString() == "EtgMultiplayer" && t.Identifier.ValueText == Core;
    }
    public static void Scan(string file, string text) {
        var tree = CSharpSyntaxTree.ParseText(text, Options, file);
        var root = tree.GetRoot();
        var diagnostic = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        Need(diagnostic == null, "parse: " + diagnostic);
        foreach (var trivia in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!new[]{Pending, Floor, Owner}.Any(n => trivia.ToString().Contains(n)), "unchecked conditional storage: " + file);
        foreach (var token in root.DescendantTokens().Where(t => t.ValueText == Pending || t.ValueText == Floor || t.ValueText == Owner || t.ValueText == Alias)) {
            var node = token.Parent;
            string where = file + ":" + (token.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
            var declaring = node.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            var property = node.AncestorsAndSelf().OfType<PropertyDeclarationSyntax>().FirstOrDefault();
            bool exactFlowAlias = file == Mid && declaring != null && declaring.Identifier.ValueText == Flow && property != null && Flat(property) == AliasBody;
            bool exactHostAlias = file == Host && declaring != null && declaring.Identifier.ValueText == Plugin && property != null && Flat(property) == HostAliasBody;
            if (token.ValueText == Alias) {
                Need(exactFlowAlias || exactHostAlias, "owner escapes: " + where);
                if (exactFlowAlias) { Need(flowAlias == null, "duplicate flow alias"); flowAlias = property; }
            } else if (token.ValueText != Owner) {
                Need(!node.AncestorsAndSelf().Any(a => a is RefExpressionSyntax || a.IsKind(SyntaxKind.AddressOfExpression)
                    || (a is ArgumentSyntax && ((ArgumentSyntax)a).RefKindKeyword.RawKind != 0)), "ref/out escape: " + where);
                // Reject even external reads: both original names are private storage, never facades.
                Need(IsCore(node.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault(), file), "external storage reference: " + where);
            } else if (node is VariableDeclaratorSyntax) {
                var f = node.Ancestors().OfType<FieldDeclarationSyntax>().FirstOrDefault();
                var c = node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
                Need(file == Mid && c != null && c.Identifier.ValueText == Flow && f != null && owner == null
                    && Flat(f) == "privatereadonly" + Core + Owner + "=new" + Core + "();", "invalid owner binding: " + where);
                owner = f;
            } else if (exactHostAlias) {
                Need(hostAlias == null, "duplicate host alias");
                hostAlias = property;
            } else if (!exactFlowAlias) {
                var id = node as IdentifierNameSyntax;
                var member = node.Parent as MemberAccessExpressionSyntax;
                Need(id != null && member != null && member.Expression == id, "owner escapes: " + where);
            }
        }
        foreach (var c in root.DescendantNodes().OfType<ClassDeclarationSyntax>()) {
            if (c.Identifier.ValueText == Core) {
                Need(core == null && IsCore(c, file) && c.Modifiers.ToString() == "internal sealed", "duplicate or misplaced core");
                core = c;
            }
            bool service = file == Mid && c.Identifier.ValueText == Flow && c.Parent is NamespaceDeclarationSyntax;
            bool plugin = c.Identifier.ValueText == Plugin;
            if (!service && !plugin) continue;
            Need(file != CorePath, "plugin wrapper in standalone core file");
            if (service) { Need(flow == null && c.Modifiers.ToString() == "internal sealed", "wrong flow owner"); flow = c; }
            foreach (var m in c.Members.OfType<MethodDeclarationSyntax>()) {
                var name = m.Identifier.ValueText;
                if ((service && new[]{"ResetMidRunJoinState","ApplyHostDirectedGhostWait","TickClientHotJoinAutoWarp","ComputeClientGameplayReadiness"}.Contains(name))
                    || (plugin && file == Session && name == "ApplyAdmittedSlot") || (plugin && file == Floors && name == "ApplyRecoveryFloor"))
                    methods.Add(name,m);
            }
            if (plugin && file == Host) {
                enums.AddRange(c.Members.OfType<EnumDeclarationSyntax>().Where(e => e.Identifier.ValueText == "ClientGameplayReadiness"
                    || e.Identifier.ValueText == "ReadinessBlockMask").Select(e => e.ToString()));
                ghostFlag = c.Members.OfType<ClassDeclarationSyntax>().Single(g => g.Identifier.ValueText == "MidRunGhostWaitFlagCore");
                hostFlow = c.Members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == "MidRunJoin");
                Need(Flat(hostFlow) == "privateEtgMultiplayer.MidRunJoinFlowMidRunJoin{get{returnmidRunGhostWait.Flow;}}", "incorrect host flow");
            }
        }
    }
    static void Order(MethodDeclarationSyntax method, string first, string second, string why) {
        var lhs = method.Body.Statements.Select(s => s as ExpressionStatementSyntax)
            .Select(s => s == null ? null : s.Expression as AssignmentExpressionSyntax)
            .Select(e => e == null || !e.IsKind(SyntaxKind.SimpleAssignmentExpression) ? "" : Flat(e.Left));
        Need(lhs.SequenceEqual(new[]{first, second}), why);
    }
    public static void CheckResetOrder(string method) {
        Order((MethodDeclarationSyntax)SyntaxFactory.ParseMemberDeclaration(method, options: Options), Pending, Floor, "reset order");
    }
    static ExpressionStatementSyntax Call(string method, string name) {
        return methods[method].DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(i => Flat(i.Expression) == Owner + "." + name).Select(i => (ExpressionStatementSyntax)i.Parent).Single();
    }
    public static string CoreSource() {
        var wait = flow.Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == "localMidRunGhostWaiting"));
        var view = flow.Members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == "Waiting");
        var operations = new[]{"BeginHostDirectedWait","EndWait","PublishDownedRecovery","ResetJoinState"};
        var projected = flow.Members.OfType<MethodDeclarationSyntax>().Where(m => operations.Contains(m.Identifier.ValueText)).Select(m =>
            m.ToString().Replace("Port.LifeReasonMidRunWait", "EtgMultiplayerPlugin.LifeReasonMidRunWait"));
        return core.ToString()+"\ninternal sealed class MidRunJoinFlow {\n"+owner+"\n"+flowAlias+"\n"+wait+"\n"+view+"\n"+
            string.Join("\n",projected)+"\n}\n";
    }
    static string FixturePorts(string code) {
        return code.Replace("(Port port, ", "(").Replace("(Port port)", "()")
            .Replace("port.Connected", "(TransportReady && HasManualPeer && link == LinkState.Connected)")
            .Replace("port.LoadingClientFloor", "(clientLoadingFloor != null)")
            .Replace("port.ExplicitFloorPending", "(!ExplicitFloorRecoveryReady() && !ClientFloorEstablished())")
            .Replace("port.RecoveryPending", "(clientRecoveryRequired || clientHostResumeRequired)")
            .Replace("port.IsClient", "IsClient").Replace("port.SessionStarted", "sessionStarted")
            .Replace("port.LocalSlot", "mySlot").Replace("port.LocalFloor", "myFloor")
            .Replace("port.CurrentFloor", "currentFloorDescriptor").Replace("port.FollowedFloor", "lastFollowedFloor")
            .Replace("port.LocalDowned", "localDowned").Replace("port.LocalVitalsReady", "LocalVitalsReady")
            .Replace("port.Peers", "remotePlayers").Replace("port.Rooms", "networkRooms")
            .Replace("Port.RoomKey", "NetworkRoomKey").Replace("Port.LifeReasonMidRunWait", "LifeReasonMidRunWait")
            .Replace("port.InvalidateDummyRoomFrame", "enemyReplicaAdmission.InvalidateDummyRoomFrame").Replace("port.LogBoth", "LogBoth");
    }
    public static string Project() {
        Need(owner != null && flowAlias != null && hostAlias != null && hostFlow != null && core != null && methods.Count == 6 && enums.Count == 2, "incomplete production projection");
        var fields = core.Members.OfType<FieldDeclarationSyntax>().Select(Flat);
        Need(fields.OrderBy(s=>s).SequenceEqual(new[]{"privatebool"+Pending+";", "privateint"+Floor+";"}.OrderBy(s=>s)), "storage is not two private instance scalars");
        foreach (var m in core.Members.OfType<MethodDeclarationSyntax>())
            Need(m.ReturnType.ToString() == "void" && !m.Modifiers.Any(SyntaxKind.StaticKeyword)
                && m.ParameterList.Parameters.All(p=>p.Modifiers.Count == 0), "mutable/byref command");
        var props = core.Members.OfType<PropertyDeclarationSyntax>().Select(Flat).OrderBy(s=>s);
        Need(props.SequenceEqual(new[]{"internalboolPending{get{return"+Pending+";}}","internalintFloor{get{return"+Floor+";}}"}.OrderBy(s=>s)), "mutable or incorrect view");
        var commands = core.Members.OfType<MethodDeclarationSyntax>().ToDictionary(m=>m.Identifier.ValueText);
        Need(commands.Count == 3 && core.Members.Count == 7, "unexpected storage surface");
        CheckResetOrder(commands["Reset"].ToString());
        Order(commands["ObserveDescriptor"], Pending, Floor, "descriptor publication order");
        Need(Flat(commands["RetirePending"].Body) == "{"+Pending+"=false;}", "retirement must preserve floor");
        var reset = Call("ResetMidRunJoinState","Reset");
        Need(reset.Parent == methods["ResetMidRunJoinState"].Body, "conditional session reset");
        var welcome = (IfStatementSyntax)Call("ApplyAdmittedSlot","Reset").Parent.Parent;
        var descriptor = Call("ApplyRecoveryFloor","ObserveDescriptor");
        var ds = ((BlockSyntax)descriptor.Parent).Statements; int di = ds.IndexOf(descriptor);
        Need(di > 0 && di+1 < ds.Count && Flat(ds[di-1])=="ResetBlankBossCapForNewFloor(myFloor);" && Flat(ds[di+1])=="BeginClientFloorWait(floor);", "descriptor publication point");
        var ghost = Call("ApplyHostDirectedGhostWait","RetirePending");
        var gb = (BlockSyntax)ghost.Parent; int gi = gb.Statements.IndexOf(ghost);
        Need(gi > 0 && gi+1 < gb.Statements.Count && Flat(gb.Statements[gi-1])=="BeginHostDirectedWait();"
            && Flat(gb.Statements[gi+1])=="port.ProtectCoopPlayer(player);", "ghost takeover order");
        var guard = (IfStatementSyntax)gb.Parent;
        var landing = flow.Members.OfType<MethodDeclarationSyntax>()
            .Where(m => m.Identifier.ValueText == "SafeHotJoinWarpPosition" || m.Identifier.ValueText == "IsWalkableHotJoinCell")
            .Select(m => m.ToString().Replace("internal static ", "static "));
        return string.Join("\n", new[]{ghostFlag.ToString(), hostFlow.ToString(), hostAlias.ToString(), string.Join("\n",enums),
            string.Join("\n", landing),
            "void OnReset(){"+reset+"}", "void OnDescriptor(FloorDescriptor floor, bool newSession){"+descriptor+"}",
            "void OnWelcome(){"+welcome+"}",
            "void OnGhost(CoopLife life){if("+FixturePorts(guard.Condition.ToString())+"){midRunGhostWait."+gb.Statements[gi-1]+ghost.ToString()+"}}",
            FixturePorts(methods["TickClientHotJoinAutoWarp"].ToString()), FixturePorts(methods["ComputeClientGameplayReadiness"].ToString())});
    }
}
'@
foreach ($f in $files) {
    [W1003Audit]::Scan([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/'), [IO.File]::ReadAllText($f.FullName))
}
$production = [W1003Audit]::Project()
$negative = 0
foreach ($case in @(
    @('x.clientHotJoinWarpPending=true;', 'external storage reference:'),
    @('++x.clientHotJoinWarpFloor;', 'external storage reference:'),
    @('F(ref x.clientHotJoinWarpPending);', 'ref/out escape:'),
    @('F(out x.clientHotJoinWarpFloor);', 'ref/out escape:'),
    @('var x=midRunJoinWarpIntent;', 'owner escapes:'))) {
    try { [W1003Audit]::Scan('negative.cs', ('class Other {void M(){' + $case[0] + '}}')) }
    catch { if (!$_.Exception.ToString().Contains($case[1])) { throw }; $negative++ }
}
try { [W1003Audit]::CheckResetOrder('void Reset(){clientHotJoinWarpFloor=0;clientHotJoinWarpPending=false;}') }
catch { if (!$_.Exception.ToString().Contains('reset order')) { throw }; $negative++ }
if ($negative -ne 6) { throw "negative controls rejected $negative/6" }

$fixture = @'
using System;
using System.Collections.Generic;
using W1003Spec = EtgMultiplayer.EtgMultiplayerPlugin;
namespace EtgMultiplayer {
'@ + [W1003Audit]::CoreSource() + @'
public sealed class EtgMultiplayerPlugin
{
'@ + $production + @'
    // Only gameplay dependencies are stand-ins. The core, its per-plugin field, tick and
    // readiness methods, descriptor/welcome branches and ghost/reset commands above are real.
    internal sealed class FloorDescriptor { public int generation; public byte lobbyMembers; public bool restart, resume; }
    internal const int LifeReasonMidRunWait = 3;
    sealed class CoopLife { public bool downed; public byte reason; public int anchorFloor; }
    sealed class Area { public int basePosition = 9; }
    sealed class RoomHandler {
        public enum ActiveEnemyType { RoomClear }
        public readonly Area area = new Area();
        public readonly List<IntVector2> CellsWithoutExits = new List<IntVector2>();
        // Native 1x1 search returns a value type, including (0,0) on an empty result.
        public IntVector2 GetRandomVisibleClearSpot(int width, int height) {
            foreach (var cell in CellsWithoutExits) {
                var data = GameManager.Instance.Dungeon.data[cell];
                if (data.type == CellType.FLOOR && !data.isOccupied) return cell;
            }
            return new IntVector2();
        }
        public bool IsSealed, enemies;
        public bool HasActiveEnemies(ActiveEnemyType kind) { return enemies; }
    }
    enum CellType { FLOOR, PIT }
    sealed class CellData {
        public CellType type;
        public bool isOccupied, containsTrap;
        public RoomHandler Room;
    }
    sealed class DungeonData : Dictionary<IntVector2, CellData> {
        public bool CheckInBoundsAndValid(IntVector2 cell) { return ContainsKey(cell); }
    }
    sealed class Dungeon { public readonly DungeonData data = new DungeonData(); }
    static class Mathf {
        public static int FloorToInt(float n) { return (int)Math.Floor(n); }
        public static int Abs(int n) { return Math.Abs(n); }
    }
    struct IntVector2 {
        public readonly int x, y;
        public IntVector2(int x, int y) { this.x = x; this.y = y; }
        public Vector2 ToCenterVector2() { return new Vector2(x + 0.5f, y + 0.5f); }
    }
    struct Vector2 {
        public static readonly Vector2 zero = new Vector2();
        public readonly float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static bool operator ==(Vector2 a, Vector2 b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(Vector2 a, Vector2 b) { return !(a == b); }
        public override bool Equals(object obj) { return obj is Vector2 && this == (Vector2)obj; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
        public RoomHandler GetAbsoluteRoom() {
            CellData cell;
            var key = new IntVector2(Mathf.FloorToInt(x), Mathf.FloorToInt(y));
            return GameManager.Instance.Dungeon.data.TryGetValue(key, out cell) ? cell.Room : null;
        }
    }
    sealed class PlayerController {
        public RoomHandler CurrentRoom; public Action<string> Note;
        public Vector2 position;
        public void WarpToPoint(Vector2 pos, bool first, bool second) {
            Check(pos.GetAbsoluteRoom() != null && !first && second, "invalid warp to (" + pos.x + ", " + pos.y + ")");
            position = pos;
            Note("warp");
        }
        public void ForceChangeRoom(RoomHandler room) { CurrentRoom=room; Note("room"); }
    }
    sealed class Camera {
        public Action<string> Note;
        public void ForceToPlayerPosition(PlayerController p) { Note("camera"); }
    }
    sealed class GameManager {
        public static GameManager Instance;
        public readonly Dungeon Dungeon = new Dungeon();
        public static bool HasInstance { get { return Instance!=null; } }
        public PlayerController PrimaryPlayer; public Camera MainCameraController; public bool IsFoyer, IsLoadingLevel;
    }
    sealed class Peer { public Vector2 netPos; public int floor; public bool hasPos; }
    sealed class NetworkRoom { public int flags, enemies; }
    sealed class Admission { public Action OnInvalidate; public void InvalidateDummyRoomFrame(){ OnInvalidate(); } }
    readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    readonly Dictionary<int,NetworkRoom> networkRooms=new Dictionary<int,NetworkRoom>();
    readonly Admission enemyReplicaAdmission=new Admission();
    readonly List<string> effects=new List<string>();
    readonly RoomHandler hostRoomFixture=new RoomHandler();
    enum LinkState { Connected }
    LinkState link=LinkState.Connected;
    bool IsClient=true, sessionStarted=true, TransportReady=true, HasManualPeer=true;
    bool vitalsReady=true, localDowned, clientRecoveryRequired, clientHostResumeRequired;
    readonly MidRunGhostWaitFlagCore midRunGhostWait = new MidRunGhostWaitFlagCore();
    bool localMidRunGhostWaiting { get { return midRunGhostWait.Waiting; } }
    byte mySlot; int myFloor,lastFollowedFloor;
    FloorDescriptor clientLoadingFloor,currentFloorDescriptor;
    bool LocalVitalsReady(){return vitalsReady;}
    bool ExplicitFloorRecoveryReady(){return true;}
    bool ClientFloorEstablished(){return false;}
    int NetworkRoomKey(int pos){return pos;}
    void LogBoth(string text){Check(text.StartsWith("MIDRUN-CLIENT-WARP:"),"warp log after completion"); effects.Add("log");}

    static int checks, descriptorRows, welcomeRows, ghostRows, blockedTicks;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    void State(bool pending,int floor,string label){
        Check(midRunJoinWarpIntent.Pending==pending && midRunJoinWarpIntent.Floor==floor,
            label+" (actual pending="+midRunJoinWarpIntent.Pending+" floor="+midRunJoinWarpIntent.Floor+")");
    }
    void Describe(int gen, int mask, byte slot, bool fresh, bool restart, bool resume, bool recovery, bool hostResume){
        mySlot=slot; clientRecoveryRequired=recovery; clientHostResumeRequired=hostResume;
        currentFloorDescriptor=new FloorDescriptor{generation=gen,lobbyMembers=(byte)mask,restart=restart,resume=resume};
        OnDescriptor(currentFloorDescriptor,fresh);
    }
    void Arm(int gen){Describe(gen,0,1,true,false,false,false,false);}
    static void IntentCases(){
        var p=new W1003Spec(); var q=new W1003Spec();
        p.State(false,0,"defaults"); q.State(false,0,"second instance defaults");
        p.Arm(3); q.State(false,0,"unshared arm"); q.Arm(7);
        p.OnReset(); p.State(false,0,"reset both"); q.State(true,7,"unshared reset");
        int[] masks={0,1,2,4,6,255};
        foreach(int flags in Range(32)) foreach(int gen in new[]{1,4}) foreach(byte slot in new byte[]{0,1,2,3}) foreach(int mask in masks){
            p.Arm(7);
            p.Describe(gen,mask,slot,(flags&1)!=0,(flags&2)!=0,(flags&4)!=0,(flags&8)!=0,(flags&16)!=0);
            bool starting=gen==1 && slot!=0 && (mask & (1<<slot))!=0;
            bool expected=flags==1 && !starting;
            p.State(expected,expected?gen:0,"descriptor flags="+flags+" gen="+gen+" slot="+slot+" mask="+mask);
            descriptorRows++;
        }
        foreach(int active in Range(2)) foreach(int gen in new[]{0,1,3}) foreach(byte slot in new byte[]{0,1,2}) foreach(int mask in new[]{0,2,4,6}){
            p.Arm(7); if(active==0)p.midRunJoinWarpIntent.RetirePending();
            p.currentFloorDescriptor=gen==0?null:new FloorDescriptor{generation=gen,lobbyMembers=(byte)mask}; p.mySlot=slot;
            p.OnWelcome();
            bool clear=active!=0 && gen==1 && slot!=0 && (mask&(1<<slot))!=0;
            p.State(active!=0 && !clear,clear?0:7,"welcome active="+active+" gen="+gen+" slot="+slot+" mask="+mask);
            welcomeRows++;
        }
        // Real first-floor ordering: descriptor before assignment, then welcome identifies the seat.
        p.Describe(1,2,0,true,false,false,false,false);p.State(true,1,"unassigned slot");p.mySlot=1;
        p.OnWelcome();p.State(false,0,"welcomed starting member resets both");
        foreach(int flags in Range(16)){
            p.Arm(4);p.myFloor=4;p.midRunGhostWait.EndWait();p.localDowned=(flags&1)!=0;
            p.OnGhost(new CoopLife{downed=(flags&2)!=0,reason=(byte)((flags&4)!=0?LifeReasonMidRunWait:0),anchorFloor=(flags&8)!=0?4:5});
            bool take=flags==14;
            p.State(!take,4,"ghost guard flags="+flags); Check(p.localMidRunGhostWaiting==take,"ghost takeover paired");
            ghostRows++;
        }
        q.State(true,7,"other instance untouched by descriptor/welcome/ghost"); q.OnReset();q.State(false,0,"second reset");
    }
    static IEnumerable<int> Range(int count){for(int i=0;i<count;i++)yield return i;}
    static W1003Spec Start(int floor){
        var p=new W1003Spec();p.myFloor=p.lastFollowedFloor=floor;p.Arm(floor);
        GameManager.Instance=new GameManager{PrimaryPlayer=new PlayerController{Note=p.effects.Add},MainCameraController=new Camera{Note=p.effects.Add}};
        p.remotePlayers.Add(0,new Peer{hasPos=true,floor=floor,netPos=new Vector2(10.25f,10.75f)});
        p.AddCell(10, p.hostRoomFixture);
        p.networkRooms.Add(p.hostRoomFixture.area.basePosition,new NetworkRoom());
        p.enemyReplicaAdmission.OnInvalidate=delegate {
            p.State(false,floor,"retire prior to dummy-room invalidation");
            p.effects.Add("invalidate");
        };
        return p;
    }
    CellData AddCell(int x, RoomHandler room) {
        var key = new IntVector2(x, 10);
        var cell = new CellData { Room = room };
        GameManager.Instance.Dungeon.data.Add(key, cell);
        hostRoomFixture.CellsWithoutExits.Add(key);
        return cell;
    }
    static void LandingCases() {
        var p = Start(3);
        var game = GameManager.Instance;
        game.Dungeon.data[new IntVector2(10, 10)].type = CellType.PIT;
        p.TickClientHotJoinAutoWarp();
        p.State(true, 3, "no floor keeps the same warp intent");
        Check(p.effects.Count == 0, "no warp, room, camera or completion on an empty result");

        p.AddCell(15, p.hostRoomFixture).containsTrap = true;
        p.AddCell(16, new RoomHandler());
        var landing = p.AddCell(17, p.hostRoomFixture);
        landing.isOccupied = true;
        p.TickClientHotJoinAutoWarp();
        p.State(true, 3, "trap, other room and occupied cell cannot satisfy the request");
        Check(p.effects.Count == 0, "unsafe fallback has no side effects");
        landing.isOccupied = false;
        p.TickClientHotJoinAutoWarp();
        p.State(false, 3, "a distant safe cell completes the pending warp");
        Check(game.PrimaryPlayer.position == new Vector2(17.5f, 10.5f), "same-room fallback center");
        p.TickClientHotJoinAutoWarp();
        Check(string.Join(",", p.effects) == "warp,room,camera,invalidate,log", "retry completes exactly once");

        // Native room lookup can resolve the nearest room even for a missing anchor.
        game.Dungeon.data[new IntVector2(0, 0)] = new CellData { Room = p.hostRoomFixture, type = CellType.PIT };
        Check(SafeHotJoinWarpPosition(Vector2.zero) == Vector2.zero, "empty ghost anchor must not resolve to a room");

        p = Start(3);
        p.AddCell(16, p.hostRoomFixture);
        p.AddCell(11, p.hostRoomFixture);
        Check(SafeHotJoinWarpPosition(p.remotePlayers[0].netPos) == p.remotePlayers[0].netPos, "keep exact valid host position");
        GameManager.Instance.Dungeon.data[new IntVector2(10, 10)].isOccupied = true;
        p.TickClientHotJoinAutoWarp();
        Check(GameManager.Instance.PrimaryPlayer.position == new Vector2(11.5f, 10.5f), "prefer near cell over distant fallback");
        GameManager.Instance = null;
        Check(SafeHotJoinWarpPosition(p.remotePlayers[0].netPos) == Vector2.zero, "no landing before dungeon data");
    }
    static void Block(string label, Action<W1003Spec> change){
        var p=Start(3);change(p);int remembered=p.midRunJoinWarpIntent.Floor;
        p.TickClientHotJoinAutoWarp();p.State(true,remembered,label);Check(p.effects.Count==0,label+": no warp side effects");
        blockedTicks++;
    }
    void UseNativeRoom(){ networkRooms.Clear();networkRooms.Add(99,new NetworkRoom()); }
    static void Readiness(){
        var p=Start(3); ReadinessBlockMask mask;
        Check(p.ComputeClientGameplayReadiness(out mask)==ClientGameplayReadiness.RestoringState && mask==ReadinessBlockMask.WarpPending,"pending blocks readiness");
        p.clientRecoveryRequired=true;
        Check(p.ComputeClientGameplayReadiness(out mask)==ClientGameplayReadiness.RestoringState && mask==(ReadinessBlockMask.WarpPending|ReadinessBlockMask.RecoveryPending),"pending coexists with recovery");
        p.clientRecoveryRequired=false;p.clientLoadingFloor=new FloorDescriptor();
        Check(p.ComputeClientGameplayReadiness(out mask)==ClientGameplayReadiness.LoadingFloor && mask==ReadinessBlockMask.FloorMismatch,"loading precedes warp");
        p.TransportReady=false;
        Check(p.ComputeClientGameplayReadiness(out mask)==ClientGameplayReadiness.Handshaking && mask==ReadinessBlockMask.None,"handshake precedes loading");
        p.clientLoadingFloor=null;p.TransportReady=true;p.OnGhost(new CoopLife{downed=true,anchorFloor=3,reason=LifeReasonMidRunWait});
        Check(p.ComputeClientGameplayReadiness(out mask)==ClientGameplayReadiness.GhostWait && mask==ReadinessBlockMask.None,"ghost takes over pending");
        p.midRunGhostWait.EndWait();
        Check(p.ComputeClientGameplayReadiness(out mask)==ClientGameplayReadiness.Ready && mask==ReadinessBlockMask.None,"retired generation alone never blocks");
    }
    static void TickCases(){
        Block("not a client",p=>p.IsClient=false);
        Block("session stopped",p=>p.sessionStarted=false);
        Block("downed",p=>p.localDowned=true);
        Block("in ghost wait",p=>p.midRunGhostWait.BeginHostDirectedWait());
        Block("floor loading",p=>p.clientLoadingFloor=new FloorDescriptor());
        Block("did not follow floor",p=>p.lastFollowedFloor=2);
        Block("intent from a different floor",p=>p.Arm(4));
        Block("game absent",p=>GameManager.Instance=null);
        Block("local player absent",p=>GameManager.Instance.PrimaryPlayer=null);
        Block("foyer",p=>GameManager.Instance.IsFoyer=true);
        Block("native load",p=>GameManager.Instance.IsLoadingLevel=true);
        Block("local vitals not ready",p=>p.vitalsReady=false);
        Block("host missing",p=>{p.remotePlayers[1]=p.remotePlayers[0]; p.remotePlayers.Remove(0);});
        Block("host null",p=>p.remotePlayers[0]=null);
        Block("host position missing",p=>p.remotePlayers[0].hasPos=false);
        Block("host on another floor",p=>p.remotePlayers[0].floor=2);
        Block("host room unknown",p=>p.remotePlayers[0].netPos=new Vector2());
        Block("empty room baseline",p=>p.networkRooms.Clear());
        Block("replicated room locked",p=>p.networkRooms[9].flags=1);
        Block("replicated room in combat",p=>p.networkRooms[9].enemies=1);
        Block("native room sealed",p=>{p.UseNativeRoom();p.hostRoomFixture.IsSealed=true;});
        Block("native room in combat",p=>{p.UseNativeRoom();p.hostRoomFixture.enemies=true;});
        var start=Start(1);
        start.Describe(1,2,0,true,false,false,false,false); start.mySlot=1;
        start.clientLoadingFloor=new FloorDescriptor();
        start.TickClientHotJoinAutoWarp();start.State(true,1,"floor gates precede first-floor exclusion");
        start.clientLoadingFloor=null;GameManager.Instance=null;
        start.TickClientHotJoinAutoWarp();start.State(false,1,"tick exclusion retains first floor");
        Check(start.effects.Count==0,"starting member excluded before warp/local player access");
        var known=Start(3);
        known.hostRoomFixture.IsSealed=true;known.hostRoomFixture.enemies=true;known.networkRooms[9].flags=2;
        known.TickClientHotJoinAutoWarp();known.State(false,3,"successful warp retains floor");
        Check(GameManager.Instance.PrimaryPlayer.CurrentRoom==known.hostRoomFixture && string.Join(",",known.effects)=="warp,room,camera,invalidate,log","known clear host room and side-effect order");
        known.TickClientHotJoinAutoWarp();Check(known.effects.Count==5,"retired intent cannot re-warp");
        var native=Start(3);native.UseNativeRoom();GameManager.Instance.PrimaryPlayer.CurrentRoom=native.hostRoomFixture;GameManager.Instance.MainCameraController=null;
        native.TickClientHotJoinAutoWarp();native.State(false,3,"unsealed native fallback");
        Check(string.Join(",",native.effects)=="warp,invalidate,log","same room and optional camera");
    }
    public static string Run(){
        IntentCases(); Readiness(); TickCases(); LandingCases();
        return "runtime="+checks+" descriptor="+descriptorRows+" welcome="+welcomeRows+" ghost="+ghostRows+" blockedTickGates="+blockedTicks;
    }
}
}
'@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649'
$summary = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output "PASS #2739 T3-P2-W10-03 | C#5 in-memory | src=$($files.Count) | external field writes=0 ref/out=0 mutable returns=0 | negatives=$negative/6 | $summary"
