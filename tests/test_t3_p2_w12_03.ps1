#requires -Version 7.0
# #2763. Compile the actual latch, its read-only probe, and all three callers in memory.
# Unity input, private-pickup selection and the unrelated cleanup/drop services are test doubles.
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path $PSScriptRoot) 'src'
$libs = @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" })
foreach ($lib in $libs) { Add-Type -Path $lib }

Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Collections','System.Collections.Immutable','System.Linq')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class Latch2763Audit
{
    const string Share = "Gameplay/ItemsAndOther/Economy/EtgMultiplayerCurrencyClaims.cs";
    const string Adapter = "Gameplay/ItemsAndOther/Economy/EtgMultiplayerCoinAttract.cs";
    const string Pickups = "Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickups.cs";
    const string Raw = "shareKeyConsumed", Core = "PickupShareInputLatchCore", Plugin = "EtgMultiplayerPlugin";
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);
    public static readonly Dictionary<string,string> Parts = new Dictionary<string,string>();
    public static int Storage, Facades, CoreWrites, ExternalReads;
    static void Need(bool ok, string why) { if (!ok) throw new Exception(why); }
    static bool InCore(SyntaxNode node, string file)
    {
        var t = node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        var parent = t == null ? null : t.Parent as ClassDeclarationSyntax;
        return file == Share && t != null && t.Identifier.ValueText == Core && parent != null && parent.Identifier.ValueText == "CurrencyClaimCoordinator";
    }
    static SyntaxNode Target(IdentifierNameSyntax id)
    {
        SyntaxNode n = id;
        var ma = n.Parent as MemberAccessExpressionSyntax;
        if (ma != null && ma.Name == n) n = ma;
        while (true) {
            if (n.Parent is ParenthesizedExpressionSyntax) { n = n.Parent; continue; }
            if (n.Parent is ArgumentSyntax && n.Parent.Parent is TupleExpressionSyntax) { n = n.Parent.Parent; continue; }
            return n;
        }
    }
    public static void Scan(string file, string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source, Options, file);
        var root = tree.GetRoot();
        foreach (var tr in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
            Need(!tr.ToString().Contains(Raw), "inactive target reference: " + file);
        foreach (var token in root.DescendantTokens().Where(t => t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == Raw)) {
            var node = token.Parent;
            bool owned = InCore(node, file);
            var v = node as VariableDeclaratorSyntax;
            if (v != null) {
                var f = v.Parent.Parent as FieldDeclarationSyntax;
                Need(owned && f != null && f.Modifiers.ToString() == "private" && f.Declaration.Type.ToString() == "bool",
                    "not private per-instance core storage: " + file);
                Storage++; continue;
            }
            var property = node as PropertyDeclarationSyntax;
            if (property != null) {
                var parent = property.Parent as ClassDeclarationSyntax;
                Need(file == Adapter && parent != null && parent.Identifier.ValueText == Plugin && property.Type.ToString() == "bool"
                    && property.AccessorList != null && property.AccessorList.Accessors.Count == 1
                    && property.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)
                    && String.Concat(property.AccessorList.Accessors[0].Body.DescendantTokens().Select(t=>t.Text)) == "{returnCurrencyClaims.InputLatch.IsConsumed;}", "facade is not getter-only: " + file);
                Parts.Add("PROBE", property.ToFullString()); Facades++; continue;
            }
            var id = node as IdentifierNameSyntax;
            Need(id != null, "unexpected target declaration: " + file);
            var n = Target(id);
            var arg = n.Parent as ArgumentSyntax;
            Need(!(arg != null && arg.RefKindKeyword.RawKind != 0 || n.Parent is RefExpressionSyntax || n.Parent.IsKind(SyntaxKind.AddressOfExpression)),
                "ref/out escape: " + file);
            var assignment = n.Parent as AssignmentExpressionSyntax;
            if (assignment != null && assignment.Left == n || n.Parent.IsKind(SyntaxKind.PreIncrementExpression)
                || n.Parent.IsKind(SyntaxKind.PostIncrementExpression) || n.Parent.IsKind(SyntaxKind.PreDecrementExpression)
                || n.Parent.IsKind(SyntaxKind.PostDecrementExpression)) {
                Need(owned, "external direct write: " + file); CoreWrites++;
            } else if (!owned) ExternalReads++;
        }
        if (file != Share && file != Pickups) return;
        Need(!tree.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), "C#5 syntax: " + file);
        var plugin = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(t => t.Identifier.ValueText == (file == Share ? "CurrencyClaimCoordinator" : Plugin));
        if (file == Share) {
            var core = plugin.Members.OfType<ClassDeclarationSyntax>().Single(t => t.Identifier.ValueText == Core);
            var owner = plugin.Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Type.ToString() == Core);
            Parts.Add("CORE", core.ToFullString()); Parts.Add("OWNER", owner.ToFullString());
        }
        foreach (var name in file == Share ? new[] {"TickPickupSharingInput"} : new[] {"EquipmentDropAllowedPrefix","ClearPickupState"})
            Parts.Add(name, plugin.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name).ToFullString());
    }
    // Produce a negative control from adjacent real statements, without changing any product files.
    public static string DelayConsume(string method)
    {
        var root = CSharpSyntaxTree.ParseText("class X {" + method + "}", Options).GetRoot();
        var m = root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
        var stmts = m.Body.Statements.ToArray();
        int i = Array.FindIndex(stmts, s => s.DescendantNodes().OfType<IdentifierNameSyntax>().Any(n => n.Identifier.ValueText == "ConsumePress"));
        Need(i >= 0 && i + 1 < stmts.Length && stmts[i + 1].DescendantNodes().OfType<GenericNameSyntax>().Any(n => n.Identifier.ValueText == "Request" && n.TypeArgumentList.Arguments.Count == 2),
            "cannot build late-consume control");
        var tmp = stmts[i]; stmts[i] = stmts[i + 1]; stmts[i + 1] = tmp;
        return m.WithBody(m.Body.WithStatements(SyntaxFactory.List(stmts))).ToFullString();
    }
}
'@

$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
foreach ($file in $files) {
    [Latch2763Audit]::Scan([IO.Path]::GetRelativePath($src, $file.FullName).Replace('\','/'), [IO.File]::ReadAllText($file.FullName))
}
if ([Latch2763Audit]::Storage -ne 1 -or [Latch2763Audit]::Facades -ne 1 -or [Latch2763Audit]::CoreWrites -lt 1) { throw 'missing audited storage/writers/facade' }
$negatives = 0
foreach ($bad in @(
    @('(p.shareKeyConsumed) = true;', 'external direct write:'),
    @('p.shareKeyConsumed |= true;', 'external direct write:'),
    @('Sink(ref (p.shareKeyConsumed));', 'ref/out escape:'),
    @('Sink(out p.shareKeyConsumed);', 'ref/out escape:')
)) {
    try { [Latch2763Audit]::Scan('Synthetic/Other.cs', ('class Other { void Bad() {' + $bad[0] + '} }')) }
    catch { if (!$_.Exception.ToString().Contains($bad[1])) { throw }; $negatives++; continue }
    throw "ownership checker accepted: $($bad[0])"
}

$model = @'
using System;
using System.Collections.Generic;
using System.Reflection;

namespace __NS__ {
public sealed class EtgMultiplayerPlugin {
    private sealed class CurrencyClaimCoordinator {
        __CORE__
        __OWNER__
        __TickPickupSharingInput__
        internal interface PickupPort<T> where T : class {
            bool CanUse(); T Find(); int Id(T entry); void Request(int id);
        }
        private static T PrivatePickupToShare<T,P>(P p) where T : class where P : struct, PickupPort<T> { return p.Find(); }
    }
    private static class PickupSharingService {
        internal static void Request<T,P>(P p, int id) where T : class where P : struct, CurrencyClaimCoordinator.PickupPort<T> { p.Request(id); }
    }
    private struct SharingPort : CurrencyClaimCoordinator.PickupPort<NetPickup> {
        private readonly EtgMultiplayerPlugin owner;
        internal SharingPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
        public bool CanUse() { return owner.CanUsePickupSharing(); }
        public NetPickup Find() { return owner.PrivatePickupToShare(); }
        public int Id(NetPickup entry) { return entry.netId; }
        public void Request(int id) { owner.RequestPickupSharing(id); }
    }
    private readonly CurrencyClaimCoordinator CurrencyClaims = new CurrencyClaimCoordinator();
    private CurrencyClaimCoordinator.PickupShareInputLatchCore pickupShareInputLatch { get { return CurrencyClaims.InputLatch; } }
    private void TickPickupSharingInput() { CurrencyClaims.TickPickupSharingInput<NetPickup, SharingPort>(new SharingPort(this)); }
    __PROBE__
    __EquipmentDropAllowedPrefix__
    __ClearPickupState__

    public class PickupObject {}
    public sealed class Gun : PickupObject {}
    sealed class NetPickup { internal int netId; internal PickupObject pickup; }
    static class ArkController { internal static bool IsResettingPlayers; }
    static EtgMultiplayerPlugin Instance;
    bool sessionStarted = true, droppingGunSoulIntoPile, held, pressed, canShare = true;
    int requests, lastId, lookups, nativeChecks, saves, npcShopPurchasing;
    bool latchedAtRequest, acceptRequest;
    NetPickup candidate;
    static bool ReadShareKey(bool edge) { return edge ? Instance.pressed : Instance.held; }
    bool CanUsePickupSharing() { return canShare; }
    NetPickup PrivatePickupToShare() { lookups++; return candidate; }
    bool RequestPickupSharing(int id) { requests++; lastId = id; latchedAtRequest = shareKeyConsumed; return acceptRequest; }
    bool CanBeginLocalEquipmentDrop(PickupObject item, out string reason) { nativeChecks++; reason = null; return true; }
    void PersistClientRecovery() { saves++; }
    void LogDropBlockThrottled(string reason, PickupObject item) {}
    void LogBoth(string message) {}

    bool IsClient;
    int pickupSpawnCursor, pickupOutcomeCursor;
    readonly Dictionary<int,NetPickup> netPickupsById = new Dictionary<int,NetPickup>();
    sealed class Bag { internal Action onClear; public void Clear() { if (onClear != null) onClear(); } }
    readonly Bag netPickupsByObject = new Bag(), scratchPickupSnapshot = new Bag(), pendingLocalDrops = new Bag(),
        pendingPickupSpawns = new Bag(), pickupSpawnRetryAt = new Bag(), pickupDefinitionsLogged = new Bag(),
        pickupSpawnFailuresLogged = new Bag(), publishedPickupIds = new Bag();
    readonly List<string> resetTrace = new List<string>();
    float timer = 8f;
    float pickupSnapshotTimer { set { resetTrace.Add("timer:" + (shareKeyConsumed ? "latched" : "free")); timer = value; } }
    void ClearPedestalViews() {} void ClearFloorPickupAcquisitions() {} void ClearDeferredPickupOutcomes() {}
    void DestroyGroundPickup(PickupObject p, string reason) {} void MarkFloorLootSummaryDirty() {}
    void ClearWorldLootState() { resetTrace.Add(timer == 0f ? "zero" : "old"); }
    void ResetNpcRewardOrigins() {}

    static int checks;
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); checks++; }
    public static int Run()
    {
        var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
        var flags = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var type = typeof(CurrencyClaimCoordinator.PickupShareInputLatchCore);
        var fields = type.GetFields(flags); var methods = type.GetMethods(flags); var props = type.GetProperties(flags);
        Check(type.IsNestedAssembly && type.IsSealed && fields.Length == 1 && fields[0].IsPrivate && !fields[0].IsStatic
            && fields[0].FieldType == typeof(bool), "only instance scalar storage");
        Check(props.Length == 1 && props[0].PropertyType == typeof(bool) && !props[0].CanWrite, "read-only scalar core surface");
        foreach (var m in methods) Check(!m.IsStatic && m.GetParameters().Length == 0
            && (m.IsSpecialName ? m.ReturnType == typeof(bool) : m.ReturnType == typeof(void)), "no raw setters or mutable return: " + m.Name);
        var owner = typeof(CurrencyClaimCoordinator).GetField("InputLatch", flags);
        var probe = typeof(EtgMultiplayerPlugin).GetProperty("shareKeyConsumed", flags);
        Check(owner != null && owner.IsAssembly && owner.IsInitOnly && !owner.IsStatic && !Object.ReferenceEquals(owner.GetValue(a.CurrencyClaims), owner.GetValue(b.CurrencyClaims)), "distinct permanent owners");
        Check(typeof(EtgMultiplayerPlugin).GetField("shareKeyConsumed", flags) == null && probe != null && probe.CanRead && !probe.CanWrite, "legacy probe name is a getter, not a field");
        Check(!a.shareKeyConsumed && !b.shareKeyConsumed, "default false for both instances");

        var item = new NetPickup { netId = 37 }; var gun = new Gun();
        Instance = a; a.candidate = item; a.held = true; a.TickPickupSharingInput();
        Check(!a.shareKeyConsumed && a.lookups == 0 && a.requests == 0, "held but no new press");
        a.pressed = true; a.canShare = false; a.TickPickupSharingInput();
        Check(!a.shareKeyConsumed && a.lookups == 0 && a.requests == 0, "sharing disabled");
        a.canShare = true; a.candidate = null; a.TickPickupSharingInput();
        Check(!a.shareKeyConsumed && a.lookups == 1 && a.requests == 0, "empty candidate");
        a.candidate = item; a.TickPickupSharingInput();
        Check(a.latchedAtRequest && a.lastId == 37 && a.requests == 1, "mark before requesting selected pickup");
        Check(a.shareKeyConsumed && (bool)probe.GetValue(a, null) && !b.shareKeyConsumed, "rejected request still consumes this instance only");
        a.pressed = false; a.candidate = null; a.TickPickupSharingInput();
        Check(a.shareKeyConsumed && a.requests == 1, "held between frames retains mark");
        int before = a.lookups;
        Check(!EquipmentDropAllowedPrefix(gun) && a.shareKeyConsumed && a.lookups == before && a.nativeChecks == 0, "consumed held drop short-circuits before lookup and native");
        a.held = false;
        Check(EquipmentDropAllowedPrefix(gun) && a.shareKeyConsumed && a.lookups == before && a.saves == 1, "unheld native drop does not clear the input latch");
        a.canShare = false; a.TickPickupSharingInput();
        Check(!a.shareKeyConsumed, "released key clears even while sharing disabled");

        a.held = true; a.canShare = true;
        Check(EquipmentDropAllowedPrefix(gun) && !a.shareKeyConsumed && a.lookups == before + 1, "held without private object passes through");
        a.candidate = item; before = a.lookups;
        Check(EquipmentDropAllowedPrefix(new PickupObject()) && !a.shareKeyConsumed && a.lookups == before, "non-gun never consumes sharing press");
        a.held = false;
        Check(EquipmentDropAllowedPrefix(gun) && !a.shareKeyConsumed && a.lookups == before, "available object alone does not block a drop");
        a.held = true; ArkController.IsResettingPlayers = true;
        Check(EquipmentDropAllowedPrefix(gun) && !a.shareKeyConsumed && a.lookups == before, "player reset bypass remains first"); ArkController.IsResettingPlayers = false;
        a.droppingGunSoulIntoPile = true;
        Check(EquipmentDropAllowedPrefix(gun) && !a.shareKeyConsumed && a.lookups == before, "pile bypass remains first"); a.droppingGunSoulIntoPile = false;
        int native = a.nativeChecks, savesBefore = a.saves;
        Check(!EquipmentDropAllowedPrefix(gun) && a.shareKeyConsumed && a.lookups == before + 1
            && a.nativeChecks == native && a.saves == savesBefore, "shareable object latches and intercepts before native");
        a.pressed = false; a.TickPickupSharingInput();
        Check(a.shareKeyConsumed && a.requests == 1 && !b.shareKeyConsumed, "held intercepted press remains consumed without sending again");

        Instance = b; b.held = b.pressed = b.acceptRequest = true; b.candidate = item; b.TickPickupSharingInput();
        Check(b.shareKeyConsumed && b.latchedAtRequest && b.requests == 1 && a.shareKeyConsumed, "both independent latches can be consumed");
        Instance = a; a.IsClient = true;
        a.publishedPickupIds.onClear = delegate { a.resetTrace.Add(a.shareKeyConsumed && a.timer == 8f ? "published:latched" : "wrong"); };
        a.ClearPickupState();
        Check(String.Join(",", a.resetTrace) == "published:latched,timer:free,zero", "clear published IDs before release, release before timer zero");
        Check(!a.shareKeyConsumed && a.held && a.timer == 0f && b.shareKeyConsumed, "forced cleanup while held affects only its own instance");
        a.pressed = true; a.TickPickupSharingInput();
        Check(a.shareKeyConsumed && a.requests == 2 && a.latchedAtRequest, "subsequent press can share again");
        Instance = b; b.held = b.pressed = false; b.TickPickupSharingInput();
        Check(!b.shareKeyConsumed && a.shareKeyConsumed, "other instance release is independent");
        return checks;
    }
}}
'@
$parts = [Latch2763Audit]::Parts
if ($parts.Count -ne 6) { throw "missing production projection ($($parts.Count)/6)" }
$late = [Latch2763Audit]::DelayConsume($parts['TickPickupSharingInput'])
$mutant = $model.Replace('__NS__','Late2763').Replace('__TickPickupSharingInput__',$late)
$model = $model.Replace('__NS__','Actual2763')
foreach ($key in $parts.Keys) {
    $model = $model.Replace("__$($key)__",$parts[$key])
    $mutant = $mutant.Replace("__$($key)__",$parts[$key])
}
foreach ($source in @($model, $mutant)) { Add-Type -CompilerOptions '/langversion:5','/nowarn:0649,0414' -TypeDefinition $source }
$count = [Actual2763.EtgMultiplayerPlugin]::Run()
try { [void][Late2763.EtgMultiplayerPlugin]::Run() }
catch { if (!$_.Exception.ToString().Contains('mark before requesting selected pickup')) { throw }; $negatives++ }
if ($negatives -ne 5) { throw "negative controls rejected $negatives/5" }
"PASS T3-P2-W12-03 #2763 src=$($files.Count) pluginBool=0 privateCoreBool=1 coreWrites=$([Latch2763Audit]::CoreWrites) externalReads=$([Latch2763Audit]::ExternalReads) externalDirectWrites=0 refOut=0 mutableEscapes=0 getterOnly=1 runtime=$count/$count negatives=$negatives/5 C#5 in-memory"
