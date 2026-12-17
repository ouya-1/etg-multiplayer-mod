#requires -Version 7
# T3-P2-W3-10: offline Roslyn scan + actual recovery owner and tick gate, no Unity or files emitted.
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path $PSScriptRoot -Parent) 'src'
$refs = @('System.Linq', 'System.Collections.Immutable', 'System.Runtime',
    [Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location,
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class RecoveryAudit
{
    static readonly string[] Fields = {
        "enemyMissingClears", "enemyRecoveryTimer", "evictedEnemyTombstoneCount",
        "replicaTargetDungeon", "replicaTargetFrame", "worldPacketsDroppedNoSession"
    };
    static string Tokens(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static SyntaxNode Parse(string code)
    {
        return CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
    }
    static MethodDeclarationSyntax Method(SyntaxNode root, string name)
    {
        return root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
    }

    // Reject all raw field references outside the actual owner, not only simple assignments.
    // The sole existing facade read is a by-value Append argument, never ref or out.
    public static string Leak(string code, string path)
    {
        var root = Parse(code);
        foreach (var token in root.DescendantTokens())
        {
            if (!token.IsKind(SyntaxKind.IdentifierToken) || !Fields.Contains(token.ValueText)) continue;
            var type = token.Parent.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            if (path == "World/EtgMultiplayerEnemyReplicaRecoveryCore.cs" && type != null &&
                type.Identifier.ValueText == "EnemyReplicaRecoveryCore") continue;
            if (token.ValueText == "worldPacketsDroppedNoSession" && type != null &&
                type.Identifier.ValueText == "EtgMultiplayerPlugin")
            {
                if (path == "World/EtgMultiplayerWorld.cs" && token.Parent is PropertyDeclarationSyntax &&
                    Tokens(token.Parent) == "privatelongworldPacketsDroppedNoSession{get{returnenemyReplicaRecovery.NoSessionDrops;}}")
                    continue;
                var arg = token.Parent.Parent as ArgumentSyntax;
                if (path == "Runtime/EtgMultiplayerModLoggingShutdown.cs" && arg != null &&
                    Tokens(arg) == token.ValueText && arg.Parent.Parent is InvocationExpressionSyntax &&
                    Tokens(arg.Parent.Parent).EndsWith(".Append(worldPacketsDroppedNoSession)"))
                    continue;
            }
            return token.ValueText + " line " + (1 + token.GetLocation().GetLineSpan().StartLinePosition.Line);
        }
        return null;
    }

    // Keep the two capacity clears, six send drops and four frame-only invalidations
    // at their original callers, independent of other calls in those methods.
    static void Callers(SyntaxNode root, string command, params string[] sites)
    {
        var actual = root.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(i => Tokens(i).EndsWith("enemyReplicaRecovery." + command + "()"))
            .Select(i => i.Ancestors().OfType<MethodDeclarationSyntax>().First().Identifier.ValueText);
        if (!actual.OrderBy(n => n).SequenceEqual(sites.OrderBy(n => n))) throw new Exception(command + " sites");
    }

    public static string Project(string core, string world, string lifecycle, string targets, string movement, string mesh)
    {
        var owner = Parse(core);
        var fields = owner.DescendantNodes().OfType<FieldDeclarationSyntax>().ToArray();
        if (fields.Length != 6 || fields.Any(f => f.Modifiers.ToString() != "private") ||
            !fields.SelectMany(f => f.Declaration.Variables).Select(v => v.Identifier.ValueText)
                .OrderBy(n => n).SequenceEqual(Fields.OrderBy(n => n)))
            throw new Exception("private per-instance fields");
        if (Tokens(Method(owner, "ClearTargetCache").Body) != "{InvalidateTargetFrame();replicaTargetDungeon=null;}" ||
            Tokens(Method(owner, "PublishTargetCache").Body) != "{replicaTargetDungeon=dungeon;replicaTargetFrame=frame;}")
            throw new Exception("target clear/publish order");
        var plugin = Parse(world);
        var field = plugin.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(f =>
            f.Declaration.Variables.Any(v => v.Identifier.ValueText == "enemyReplicaRecovery"));
        if (Tokens(field) != "privatereadonlyEnemyReplicaRecoveryCoreenemyReplicaRecovery=newEnemyReplicaRecoveryCore();")
            throw new Exception("per-plugin owner");
        var getter = plugin.DescendantNodes().OfType<PropertyDeclarationSyntax>().Single(p =>
            p.Identifier.ValueText == "worldPacketsDroppedNoSession");
        if (!Tokens(Method(plugin, "ClearReplicaTargetRooms").Body).StartsWith("{enemyReplicaRecovery.ClearTargetCache();foreach") ||
            !Tokens(Method(Parse(targets), "CopyPlayerReplicaRoomBucket").Body)
                .Contains("replicaTargetFloor=myFloor;enemyReplicaRecovery.PublishTargetCache(dungeon,frame);"))
            throw new Exception("room cache integration");
        var life = Parse(lifecycle);
        Callers(plugin, "RecordTombstoneEviction", "BuryEnemyId");
        Callers(plugin, "RecordMissingClear", "MaintainEnemyCaches");
        Callers(life, "RecordMissingClear", "HandleEnemySnap");
        Callers(plugin, "RecordNoSessionDrop", "BroadcastWorldPacket", "BroadcastWorldPacket",
            "SendWorldPacket", "SendWorldPacket", "TrySendWorldPacketToPeer");
        Callers(Parse(mesh), "RecordNoSessionDrop", "ServiceLocalPlayerMesh");
        Callers(plugin, "InvalidateTargetFrame", "BindEnemyState", "RebindEnemyActor", "RemoveEnemyState");
        Callers(Parse(movement), "InvalidateTargetFrame", "EndReplicaMovement");
        var reset = Tokens(Method(life, "ClearEnemies").Body);
        if (!reset.Contains("ClearCorpseGraces();enemyReplicaRecovery.ResetFloorEvictions();exactDeadEnemyIds.Clear();") ||
            !reset.Contains("ResetLordOfTheJammedState(\"floor or session reset\");enemyReplicaRecovery.ResetRecovery();ClearPendingEnemyHits();") ||
            reset.IndexOf("ResetFloorEvictions") >= reset.IndexOf("ResetRecovery"))
            throw new Exception("floor reset sites");
        var tick = Method(plugin, "TickEnemyRecovery").Body.Statements;
        if (Tokens(tick[4]) != "List<int>ids=worldCache.enemyRecoveryIds;") throw new Exception("tick projection boundary");
        return field.ToString() + "\n" + getter.ToString() + "\nvoid Tick(float dt) {\n" +
            string.Join("\n", tick.Take(4).Select(s => s.ToString())) + "\nrequests++; }";
    }
}
'@

$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs' -Force)
foreach ($file in $files) {
    $path = [IO.Path]::GetRelativePath($src, $file.FullName).Replace('\','/')
    $leak = [RecoveryAudit]::Leak([IO.File]::ReadAllText($file.FullName), $path)
    if ($leak) { throw "$path : $leak" }
}
$bad = @('this.enemyMissingClears++;', 'other.enemyRecoveryTimer -= dt;', '++evictedEnemyTombstoneCount;',
    'F(ref replicaTargetDungeon);', 'F(out x.replicaTargetFrame);', 'worldPacketsDroppedNoSession = 1;',
    'x.Append(ref worldPacketsDroppedNoSession);')
foreach ($s in $bad) {
    if (![RecoveryAudit]::Leak("class EtgMultiplayerPlugin { void Bad() { $s } }", 'Runtime/EtgMultiplayerModLoggingShutdown.cs')) {
        throw "Missed: $s"
    }
}
function Source([string]$name) { [IO.File]::ReadAllText((Join-Path $src $name)) }
$core = Source 'World/EtgMultiplayerEnemyReplicaRecoveryCore.cs'
$world = Source 'World/EtgMultiplayerWorld.cs'
$life = Source 'Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs'
$targets = Source 'Gameplay/Combat/EtgMultiplayerPlayerProjectileTargets.cs'
$movement = Source 'Gameplay/Combat/EtgMultiplayerEnemyReplicaLifecycle.cs'
$mesh = Source 'Presentation/EtgMultiplayerPlayerMeshes.cs'
$projected = [RecoveryAudit]::Project($core, $world, $life, $targets, $movement, $mesh)
$harness = @'
namespace EtgMultiplayer
{
    public class RecoveryChecks
    {
        /*PROJECT*/
        int requests, readyReads, maintenance;
        bool ready;
        bool TransportReady { get { readyReads++; return ready; } }
        void MaintainEnemyCaches() { maintenance++; }

        static int checks;
        static void Check(bool ok, string label)
        {
            if (!ok) throw new System.Exception(label);
            checks++;
        }
        static float Timer(EnemyReplicaRecoveryCore c)
        {
            return (float)typeof(EnemyReplicaRecoveryCore).GetField("enemyRecoveryTimer",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(c);
        }
        static void Defaults(EnemyReplicaRecoveryCore c)
        {
            Check(c.IsTargetFrame(-1) && c.IsTargetDungeon(null), "target defaults");
            Check(!c.RecoveryPending && Timer(c) == 0f, "timer default");
            Check(c.MissingClears == 0 && c.NoSessionDrops == 0 && c.EvictedTombstones == 0, "counter defaults");
        }
        public static int Run()
        {
            foreach (var m in typeof(EnemyReplicaRecoveryCore).GetMethods(System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.DeclaredOnly))
            {
                var t = m.ReturnType;
                Check(t == typeof(void) || t == typeof(bool) || t == typeof(int) || t == typeof(long), "scalar results only");
            }
            var a = new RecoveryChecks();
            var b = new RecoveryChecks();
            var c = a.enemyReplicaRecovery;
            Defaults(c);
            a.Tick(0.125f);
            Check(Timer(c) == -0.125f && a.requests == 0 && a.readyReads == 1, "offline no reload");
            a.ready = true;
            a.Tick(0f);
            Check(a.requests == 1 && Timer(c) == 0.25f && a.readyReads == 2, "first ready tick");
            a.Tick(0.125f);
            Check(a.requests == 1 && Timer(c) == 0.125f && a.readyReads == 2, "pending short circuit");
            a.Tick(0.125f);
            Check(a.requests == 2 && Timer(c) == 0.25f && a.maintenance == 4, "exact deadline");
            object dungeon = new string('x', 2);
            c.PublishTargetCache(dungeon, 123);
            Check(c.IsTargetFrame(123) && c.IsTargetDungeon(dungeon) && !c.IsTargetDungeon(new string('x', 2)), "identity");
            c.RecordMissingClear(); c.RecordMissingClear();
            c.RecordNoSessionDrop(); c.RecordNoSessionDrop(); c.RecordNoSessionDrop();
            c.RecordTombstoneEviction(); c.RecordTombstoneEviction();
            Check(c.EvictedTombstones == 2 && a.worldPacketsDroppedNoSession == 3, "count and facade");
            Defaults(b.enemyReplicaRecovery);
            c.InvalidateTargetFrame();
            Check(c.IsTargetFrame(-1) && c.IsTargetDungeon(dungeon), "movement only");
            c.PublishTargetCache(dungeon, 77);
            c.ClearTargetCache();
            Check(c.IsTargetFrame(-1) && c.IsTargetDungeon(null), "cache clear");
            c.ResetFloorEvictions();
            Check(c.EvictedTombstones == 0 && Timer(c) == 0.25f, "independent reset");
            c.ResetRecovery();
            Check(Timer(c) == 0f && c.MissingClears == 2 && a.worldPacketsDroppedNoSession == 3, "cumulative");
            a.Tick(0f);
            Check(a.requests == 3 && Timer(c) == 0.25f, "immediate after reset");
            return checks;
        }
    }
}
'@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition ($core + [Environment]::NewLine + $harness.Replace('/*PROJECT*/', $projected))
$count = [EtgMultiplayer.RecoveryChecks]::Run()
"PASS T3-P2-W3-10 src=$($files.Count) fields=6 externalWrites=0 refOut=0 mutableReturns=0 negatives=$($bad.Count) C#5 checks=$count"
