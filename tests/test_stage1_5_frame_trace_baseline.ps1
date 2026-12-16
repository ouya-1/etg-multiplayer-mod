#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path -Parent $PSScriptRoot) 'src'
# PS 7 Add-Type compiles the checker in memory. Only the bundled Roslyn and
# framework reference assemblies are needed (CS1701: Roslyn targets an older
# System.Runtime on PS 7.6). No output assembly or generated source file.
$references = @(
    [Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location
    Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' -File | ForEach-Object FullName
)
$code = @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// Syntax only. Follow statement ownership: an invocation in an argument, a
// deferred lambda or the other side of an early return is not a frame step.
public static class Stage15FrameTrace
{
    const string NoGame = "!GameManager.HasInstance";
    const string Reset = "gunSoulReset!=null&&gunSoulReset.frame.phase<3";
    const string Topology = "IsClient?drillRoomAppliedSequence<gunSoulReset.frame.topologyCut:gunSoulReset.waitingForTopology";
    const string Udp = "udpTransport!=null";
    const string Steam = "steamSocketsTransport!=null";
    const string Writer = "!applicationQuitting";

    static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    static string Tokens(SyntaxNode node)
    {
        return string.Concat(node.DescendantTokens().Select(t => t.Text));
    }

    static string Step(StatementSyntax statement)
    {
        var branch = statement as IfStatementSyntax;
        if (branch != null) return "if:" + Tokens(branch.Condition);
        var attempt = statement as TryStatementSyntax;
        if (attempt != null) return "try:" + Step(attempt.Block.Statements.First());
        var local = statement as LocalDeclarationStatementSyntax;
        if (local != null) return "local:" + local.Declaration.Variables[0].Identifier.ValueText;
        var expr = statement as ExpressionStatementSyntax;
        if (expr == null) return statement.Kind().ToString();
        var call = expr.Expression as InvocationExpressionSyntax;
        if (call == null) return Tokens(expr.Expression);
        string name = Tokens(call.Expression);
        switch (name)
        {
            case "TryInstallStartupHook":
            case "ProfileMark":
            case "TickSectionEnd":
            case "AllocRecorderFlush":
                return name + ":" + Tokens(call.ArgumentList.Arguments.First());
            case "SteamSessionTeardown":
            case "TickSend":
            case "TickPeerMaintenance":
            case "TickNpcGunslingTasks":
            case "FlushBirthGroupBatch":
                return name + Tokens(call.ArgumentList);
            default: return name;
        }
    }

    // Compare the entire projection, including duplicates (three recovery
    // pumps), not just the first occurrence. Small branches use exact traces.
    static string Trace(string label, BlockSyntax body, string pattern, bool exact = false)
    {
        var expected = pattern.Split(' ');
        var actual = body.Statements.Select(Step).Where(s => exact || expected.Contains(s)).ToArray();
        Require(expected.SequenceEqual(actual), label + ": expected " + pattern + "; got " + string.Join(" ", actual));
        return label + ": " + string.Join(" > ", actual);
    }

    static BlockSyntax Branch(BlockSyntax body, string condition)
    {
        var matches = body.Statements.OfType<IfStatementSyntax>().Where(x => Tokens(x.Condition) == condition).ToArray();
        Require(matches.Length == 1 && matches[0].Else == null, "Missing, duplicated or changed guard: " + condition);
        var statement = matches[0].Statement;
        return statement as BlockSyntax ?? SyntaxFactory.Block(statement);
    }

    static void Catch(TryStatementSyntax attempt, string log)
    {
        Require(attempt.Catches.Count == 1 && attempt.Finally == null, "Expected one catch: " + log);
        var handler = attempt.Catches[0];
        Require(handler.Declaration != null && Tokens(handler.Declaration.Type) == "Exception" && handler.Filter == null,
            "Expected catch (Exception): " + log);
        Trace("catch", handler.Block, log, true);
    }

    static void Awake(BlockSyntax body, BlockSyntax installer)
    {
        Require(!body.DescendantNodes().OfType<ReturnStatementSyntax>().Any(), "Unexpected early return in Awake");
        var trace = Trace("Awake", body, "Log=Logger Instance=this OpenFileLog TryInstallStartupHook:\"PickupObjectDatabase.Instance\" " +
            "CheckStockPickupColdLoadPreemption TryInstallStartupHook:\"GameManager.LoadMainMenu\" try:InstallBeholsterChildHooks " +
            "try:InstallBlobulordPresentationHooks ParseArgs InitializeParticipantIdentity StartListen InitializePlayerName " +
            "InitializeRecovery try:local:h BeginVersionBadgeIdentity");
        var attempts = body.Statements.OfType<TryStatementSyntax>().ToArray();
        Require(attempts.Length == 3, "Awake startup isolation");
        foreach (var attempt in attempts) Catch(attempt, "LogCritical");
        Require(Tokens(attempts[2].Block.Statements[0]) == "Harmonyh=newHarmony(PluginGuid);", "Awake Harmony owner");
        var wrap = installer.Statements.OfType<TryStatementSyntax>().Single();
        Catch(wrap, "LogCritical ReturnStatement");
        Require(Tokens(wrap.Block) == "{install();returntrue;}" &&
            Tokens(wrap.Catches[0].Block.Statements.Last()) == "returnfalse;", "TryInstallStartupHook continuation");
        Console.WriteLine(trace);
    }

    static void Phases(BlockSyntax body, BlockSyntax logger)
    {
        string[] labels = { "CombatProjectiles", "CombatPlayerShots", "CombatPlayerMeshes", "CombatRocketsCompat", "BossSync" };
        string[] groups = {
            "TickProjectileSync UpdateProjectileReflectionLeasePrefetch TickProjectileReflectionTransport",
            "TickPlayerShots TickBigShotgunPresentation TickInstantSlow TickPlayerImpactAudio TickPlayerBurnBurst " +
                "TickPlayerItemPoof TickCompatAttachedVfx TickCompatWorldPointVfx TickKickableKickAudio TickCatalogRequests",
            "TickPlayerMeshes TickScarfMesh",
            "TickRocketSync ProfileCombatMark TickCameraZoomBaseline TickPersonalPauseCompat TickCoopUiRestore",
            "TickBossSync"
        };
        var attempts = body.Statements.OfType<TryStatementSyntax>().ToArray();
        Require(attempts.Length == labels.Length, "Update exception boundary count");
        for (int i = 0; i < attempts.Length; i++)
        {
            Trace(labels[i], attempts[i].Block, groups[i], true);
            Catch(attempts[i], "LogUpdatePhaseException");
            var handler = attempts[i].Catches[0];
            var log = (InvocationExpressionSyntax)((ExpressionStatementSyntax)handler.Block.Statements.Single()).Expression;
            Require(Tokens(log.ArgumentList) == "(\"" + labels[i] + "\"," + handler.Declaration.Identifier.Text + ")",
                "Wrong exception phase or exception argument: " + labels[i]);
        }
        const string throttle = "updatePhaseExcLastLog.TryGetValue(key,outlastAt)&&now-lastAt<5f";
        Trace("exception accounting", logger, "updatePhaseExcCounts.TryGetValue count++ updatePhaseExcCounts[key]=count " +
            "if:" + throttle + " updatePhaseExcLastLog[key]=now LogBoth");
        Trace("throttle", Branch(logger, throttle), "ReturnStatement", true);
        var message = logger.Statements.OfType<ExpressionStatementSyntax>().Single(s => Step(s) == "LogBoth");
        Require(message.DescendantNodes().OfType<LiteralExpressionSyntax>().Any(x => x.Token.ValueText == "UPDATE-EXC phase="),
            "Missing UPDATE-EXC trace marker");
        Console.WriteLine("Update catches: {0} -> LogUpdatePhaseException; count before 5s throttle -> LogBoth",
            string.Join(", ", labels));
    }

    static string Update(BlockSyntax body)
    {
        return Trace("Update", body, "ProfileBeginFrame TickFileLog PerfArms.Tick if:" + NoGame +
            " AllocFrameBegin workGovernor.BeginFrame sessionTick++ TickSteamSocketsFlow ProcessTransportRecovery " +
            "TickSectionEnd:TickAllocSlotRecoveryBeforeReceive PumpReceive TickSectionEnd:TickAllocSlotPumpReceive " +
            "ProcessTransportRecovery TickSectionEnd:TickAllocSlotRecoveryAfterReceive TickGunSoulReset reconnectWait.Tick if:" + Reset +
            " TickNativeSessionExit TickNativeSessionExitTeardown TickPeerMaintenance(dt) TickRecoveryBarrier " +
            "TickClientRecovery TickHostCheckpoints if:" + Udp + " TickSend(dt) TickSession TickGhosts TickEnemySync TickCombat " +
            "try:TickProjectileSync try:TickPlayerShots try:TickPlayerMeshes try:TickRocketSync try:TickBossSync " +
            "TickReplicaRenderReassert TickPlayerVitals TickPlayerViewport TickCoopLifecycle TickClientGameplayReadiness " +
            "TickClientHotJoinAutoWarp TickMidRunJoiners TickNetworkRooms TickEnvironment TickSettlement " +
            "ProcessTransportRecovery TickSectionEnd:TickSlotProcessTransportRecovery workGovernor.EndFrame TickLog AllocFrameEnd ProfileFrame");
    }

    static void EarlyReturns(BlockSyntax body)
    {
        Require(body.DescendantNodes().OfType<ReturnStatementSyntax>().Count() == 2, "Update early return count");
        Trace("no GameManager", Branch(body, NoGame), "ProfileMark:\"prelude\" ProfileFrame ReturnStatement", true);
        var reset = Branch(body, Reset);
        Trace("gun soul reset", reset, "if:" + Topology + " TickNativeSessionExit TickNativeSessionExitTeardown " +
            "TickPeerMaintenance(dt) TickSend(dt) if:" + Udp + " workGovernor.EndFrame AllocFrameEnd ProfileMark:\"reset\" ProfileFrame ReturnStatement", true);
        Trace("topology dependency", Branch(reset, Topology), "TickDrillRooms", true);
        Trace("reset emulation", Branch(reset, Udp), "udpTransport.TickNetworkEmulation", true);
        Console.WriteLine("Early exits: no GameManager -> ProfileFrame; Gun Soul -> conditional TickDrillRooms -> exit/teardown -> peer -> send -> UDP? -> frame end -> return");
    }

    static string Late(BlockSyntax body)
    {
        Trace("Steam guard", Branch(body, Steam), "steamSocketsTransport.FlushFrame", true);
        var trace = Trace("LateUpdate", body, "local:lateProfileStart TickBlackHoleAuthority TickNpcGunslingTasks(true) " +
            "TickNpcWinchesterGames TickDoctorPresentation PrepareRemoteBabyDragun TickPastScene TickClientPilotPastPlay " +
            "AllocLateProbe DrawSmoothing.Tick FlushBirthGroupBatch(false) FlushStateCoalescer if:" + Steam + " ProfileLateUpdate", true);
        return trace.Replace("if:" + Steam, "if:" + Steam + " -> steamSocketsTransport.FlushFrame");
    }

    static void Shutdown(BlockSyntax quit, BlockSyntax destroy)
    {
        Trace("OnApplicationQuit", quit, "FlushFileLog applicationQuitting=true ShutdownRecoveryWriter " +
            "try:AllocRecorderFlush:\"quit\" FlushFileLog", true);
        var quitFlush = quit.Statements.OfType<TryStatementSyntax>().Single();
        Trace("quit recorder", quitFlush.Block, "AllocRecorderFlush:\"quit\"", true);
        Catch(quitFlush, "LogBoth");
        Trace("OnDestroy", destroy, "Application.onBeforeRender-=AllocBeforeRenderProbe ClearDeferredDatagrams FlushFileLog " +
            "if:" + Writer + " OwnedAudioEmitter.DestroyPools UnityEngine.SceneManagement.SceneManager.sceneLoaded-=RecoveryChallengeSceneLoaded " +
            "try:AllocRecorderFlush:\"destroy\" Application.logMessageReceived-=CaptureNativeFloorError ReleaseNetworkPanelInputLock " +
            "CloseCrestConversation TickNpcResponses TickNpcConversationLocks ClearGoopBaselineSender try:SteamSessionTeardown(\"plugin-destroy\") " +
            "DisposeFoyerLobbyUi ClearMinimapDockTooltipCache ClearSettlementIconCache ClearNativeNetworkMenu ClearGhosts ClearEnemies " +
            "ClearShadowPlayers stateCoalescer.Clear DrawSmoothing.ClearAll try:if:" + Udp + " udpTransport=null " +
            "DumpFrameSeries CloseFileLog Log.LogInfo", true);
        Trace("destroy writer", Branch(destroy, Writer), "ShutdownRecoveryWriter", true);
        var attempts = destroy.Statements.OfType<TryStatementSyntax>().ToArray();
        Trace("destroy recorder", attempts[0].Block, "AllocRecorderFlush:\"destroy\"", true);
        Catch(attempts[0], "LogBoth");
        Trace("Steam shutdown", attempts[1].Block, "SteamSessionTeardown(\"plugin-destroy\") UninstallSteamBridge", true);
        Trace("UDP guard", attempts[2].Block, "if:" + Udp, true);
        Trace("UDP shutdown", Branch(attempts[2].Block, Udp), "udpTransport.Dispose", true);
        foreach (var attempt in attempts.Skip(1))
            Require(attempt.Catches.Count == 1 && attempt.Catches[0].Declaration == null &&
                attempt.Catches[0].Block.Statements.Count == 0 && attempt.Finally == null, "Teardown isolation");
        Console.WriteLine("OnApplicationQuit: flush -> quitting -> writer -> recorder -> flush; OnDestroy: guarded writer -> Steam -> replicas -> UDP -> series -> log");
    }

    static void Swap(BlockSyntax body, string first, string second, string label, Func<BlockSyntax,string> check)
    {
        var left = body.Statements.Single(s => Step(s) == first);
        var right = body.Statements.Single(s => Step(s) == second);
        var changed = body.ReplaceNodes(new[] { left, right }, (s, rewritten) => s == left ? right : left);
        try { check(changed); }
        catch (InvalidOperationException error)
        {
            if (!error.Message.StartsWith(label + ": expected ", StringComparison.Ordinal)) throw;
            Console.WriteLine("NEGATIVE {0}: rejected {1} <-> {2}", label, first, second);
            return;
        }
        throw new InvalidOperationException("Accepted reordered " + label + ": " + first + " / " + second);
    }

    public static void Run(string path)
    {
        var options = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.CSharp5);
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), options, Path.GetFileName(path));
        var error = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        if (error != null) throw new InvalidDataException(error.ToString());
        var methods = tree.GetCompilationUnitRoot().Members.OfType<NamespaceDeclarationSyntax>()
            .Where(ns => ns.Name.ToString() == "EtgMultiplayer").SelectMany(ns => ns.Members.OfType<ClassDeclarationSyntax>())
            .Where(c => c.Identifier.ValueText == "EtgMultiplayerPlugin").SelectMany(c => c.Members.OfType<MethodDeclarationSyntax>());
        var entries = new Dictionary<string,BlockSyntax>();
        foreach (string name in new[] { "Awake", "Update", "LateUpdate", "OnApplicationQuit", "OnDestroy" })
        {
            var m = methods.Single(x => x.Identifier.ValueText == name);
            Require(m.Body != null && m.ParameterList.Parameters.Count == 0 && m.ReturnType.ToString() == "void" &&
                !m.Modifiers.Any(t => t.IsKind(SyntaxKind.StaticKeyword)), "Invalid Unity entry: " + name);
            entries.Add(name, m.Body);
        }
        Awake(entries["Awake"], methods.Single(x => x.Identifier.ValueText == "TryInstallStartupHook").Body);
        var update = entries["Update"];
        var late = entries["LateUpdate"];
        Console.WriteLine(Update(update));
        EarlyReturns(update);
        Phases(update, methods.Single(x => x.Identifier.ValueText == "LogUpdatePhaseException").Body);
        Console.WriteLine(Late(late));
        Shutdown(entries["OnApplicationQuit"], entries["OnDestroy"]);
        Swap(update, "TickPlayerVitals", "TickCoopLifecycle", "Update", Update);
        Swap(late, "FlushBirthGroupBatch(false)", "FlushStateCoalescer", "LateUpdate", Late);
        Console.WriteLine("STAGE1.5 PASS Roslyn C#5 static entries=5 recovery=3 phase-catches=5 early-returns=2 negative=2/2");
    }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies $references -CompilerOptions '/langversion:5','/nowarn:1701'
[Stage15FrameTrace]::Run((Join-Path $src 'EtgMultiplayerMod.cs'))
