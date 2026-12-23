#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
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
            "InitializeRecovery try:local:h VersionBadge.BeginVersionBadgeIdentity");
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
        Require(attempts.Length == labels.Length && body.DescendantNodes().OfType<TryStatementSyntax>().Count() == labels.Length,
            "Update exception boundary count");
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
            "TickClientHotJoinAutoWarp TickMidRunJoiners TickNetworkRooms TickEnvironment TickSettlement TickFlipMonitor " +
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
        // Both guards end in return. Count direct pumps on each reachable prefix;
        // also reject any extra pump hidden in a condition, lambda or nested block.
        int pumps = 0;
        foreach (var statement in body.Statements)
        {
            string step = Step(statement);
            if (step == "if:" + NoGame) Require(pumps == 0, "No GameManager recovery count");
            if (step == "if:" + Reset) Require(pumps == 2, "Gun Soul recovery count");
            if (step == "ProcessTransportRecovery") pumps++;
        }
        Require(pumps == 3 && body.DescendantNodes().OfType<InvocationExpressionSyntax>().Count(c =>
            InvocationName(c) == "ProcessTransportRecovery") == pumps, "Gameplay recovery count or nested pump");
        Console.WriteLine("Recovery pumps: normal=3, Gun Soul reset=2, no GameManager=0");
    }

    static string Late(BlockSyntax body)
    {
        Trace("Steam guard", Branch(body, Steam), "steamSocketsTransport.FlushFrame", true);
        var trace = Trace("LateUpdate", body, "local:lateProfileStart if:useGUILayout!=panelOpen TickBlackHoleAuthority TickNpcGunslingTasks(true) " +
            "TickNpcWinchesterGames TickDoctorPresentation PrepareRemoteBabyDragun TickPastScene TickClientPilotPastPlay " +
            "AllocLateProbe DrawSmoothing.Tick FlushPlainProjectileRemoves FlushBirthGroupBatch(false) FlushStateCoalescer if:" + Steam + " ProfileLateUpdate", true);
        return trace.Replace("if:" + Steam, "if:" + Steam + " -> steamSocketsTransport.FlushFrame");
    }

    static void Shutdown(BlockSyntax quit, BlockSyntax destroy, BlockSyntax close)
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
            "DisposeFoyerLobbyUi ClearMinimapDockTooltipCache ClearSettlementIconCache ClearNativeNetworkMenu domainRoutes.Cleanup " +
            "DrawSmoothing.ClearAll sessionUdp.Close " +
            "DumpFrameSeries CloseFileLog Log.LogInfo", true);
        Require(destroy.Statements.Any(step => Tokens(step) == "domainRoutes.Cleanup(EtgCleanupReason.Destroy);"), "wrong destroy route");
        Trace("destroy writer", Branch(destroy, Writer), "ShutdownRecoveryWriter", true);
        var attempts = destroy.Statements.OfType<TryStatementSyntax>().ToArray();
        Trace("destroy recorder", attempts[0].Block, "AllocRecorderFlush:\"destroy\"", true);
        Catch(attempts[0], "LogBoth");
        Trace("Steam shutdown", attempts[1].Block, "SteamSessionTeardown(\"plugin-destroy\") UninstallSteamBridge", true);
        Trace("UDP owner", close, "try:if:" + Udp + " udpTransport=null", true);
        var udpGuard = close.Statements.OfType<TryStatementSyntax>().Single();
        Trace("UDP guard", udpGuard.Block, "if:" + Udp, true);
        Trace("UDP shutdown", Branch(udpGuard.Block, Udp), "udpTransport.Dispose", true);
        foreach (var attempt in attempts.Skip(1).Concat(new[] { udpGuard }))
            Require(attempt.Catches.Count == 1 && attempt.Catches[0].Declaration == null &&
                attempt.Catches[0].Block.Statements.Count == 0 && attempt.Finally == null, "Teardown isolation");
        Console.WriteLine("OnApplicationQuit: flush -> quitting -> writer -> recorder -> flush; OnDestroy: guarded writer -> Steam -> replicas -> UDP -> series -> log");
    }

    static void Swap(BlockSyntax body, string first, string second, string label, Func<BlockSyntax,string> check)
    {
        var left = body.Statements.Single(s => Step(s) == first);
        var right = body.Statements.Single(s => Step(s) == second);
        var changed = body.ReplaceNodes(new[] { left, right }, (s, rewritten) => s == left ? right : left);
        Reject(changed, label, first + " <-> " + second, check);
    }

    static void Reject(BlockSyntax changed, string label, string mutation, Func<BlockSyntax,string> check)
    {
        try { check(changed); }
        catch (InvalidOperationException error)
        {
            if (!error.Message.StartsWith(label + ": expected ", StringComparison.Ordinal)) throw;
            Console.WriteLine("NEGATIVE {0}: rejected {1}", label, mutation);
            return;
        }
        throw new InvalidOperationException("Accepted mutation " + label + ": " + mutation);
    }

    // Entries only reach the listed helpers, at direct statement call sites. Do not flatten
    // nested try/catch/if or startup lambdas: those scopes remain visible to the trace.
    static string InvocationName(InvocationExpressionSyntax call)
    {
        var member = call.Expression as MemberAccessExpressionSyntax;
        if (member != null) return member.Name.Identifier.ValueText;
        var name = call.Expression as IdentifierNameSyntax;
        return name == null ? "" : name.Identifier.ValueText;
    }

    static BlockSyntax Expand(BlockSyntax block, MethodDeclarationSyntax[] methods, string spec)
    {
        var names = spec.Split(' ').Select(s => s.Split(':')).ToArray();
        var known = new HashSet<string>(names.Select(s => s[0]), StringComparer.Ordinal);
        var all = block.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(c => known.Contains(InvocationName(c))).ToArray();
        Require(all.Length == names.Length, "Frame helper calls missing or duplicated: " + spec);
        var output = new List<StatementSyntax>();
        int next = 0;
        foreach (var statement in block.Statements)
        {
            var expr = statement as ExpressionStatementSyntax;
            var call = expr == null ? null : expr.Expression as InvocationExpressionSyntax;
            string name = call == null ? "" : InvocationName(call);
            if (!known.Contains(name))
            {
                output.Add(statement);
                continue;
            }
            Require(next < names.Length && name == names[next][0] && Tokens(call.Expression) == name, "Frame helper order: " + spec);
            string arg = names[next].Length == 1 ? "" : names[next][1];
            Require(Tokens(call.ArgumentList) == "(" + arg + ")", "Frame helper argument: " + name);
            string parameters = arg == "h" ? "(Harmonyh)" : arg == "dt" ? "(floatdt)" : "()";
            var choices = methods.Where(m => m.Identifier.ValueText == name).ToArray();
            Require(choices.Length == 1, "Frame helper declaration count: " + name);
            var helper = choices[0];
            Require(helper.Body != null && helper.Body.Statements.Count != 0 &&
                helper.ReturnType.ToString() == "void" && Tokens(helper.ParameterList) == parameters &&
                helper.TypeParameterList == null && helper.ExplicitInterfaceSpecifier == null &&
                helper.Modifiers.Count == 1 && helper.Modifiers[0].IsKind(SyntaxKind.PrivateKeyword),
                "Frame helper must be a unique same-file private instance method: " + name);
            Require(!helper.Body.DescendantNodes().OfType<ReturnStatementSyntax>().Any() &&
                !helper.Body.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(c => known.Contains(InvocationName(c))),
                "Unexpected helper return or nested expansion: " + name);
            if (name.StartsWith("TickFrame", StringComparison.Ordinal) || name == "TickLateGameplay")
                Require(!helper.Body.DescendantNodes().Any(n => n is AnonymousFunctionExpressionSyntax ||
                    n is ObjectCreationExpressionSyntax || n is ArrayCreationExpressionSyntax || n is ImplicitArrayCreationExpressionSyntax),
                    "Unexpected new/deferred per-frame work: " + name);
            output.AddRange(helper.Body.Statements);
            next++;
        }
        Require(next == names.Length, "Frame helper not directly called: " + spec);
        return block.WithStatements(SyntaxFactory.List(output));
    }

    static BlockSyntax ExpandAwake(BlockSyntax body, MethodDeclarationSyntax[] methods)
    {
        const string install = "InstallStartupCoreHooks:h InstallStartupCombatHooks:h InstallStartupRoomInteractionHooks:h " +
            "InstallStartupPresentationHooks:h InstallStartupRulesAndPickupHooks:h InstallStartupProgressAndLifecycleHooks:h";
        var attempts = body.Statements.OfType<TryStatementSyntax>().ToArray();
        Require(attempts.Length == 3, "Awake installation boundary");
        var group = attempts[2];
        var names = new HashSet<string>(install.Split(' ').Select(s => s.Split(':')[0]));
        Require(group.Block.Statements.Count == 8 &&
            body.DescendantNodes().OfType<InvocationExpressionSyntax>().Count(c => names.Contains(InvocationName(c))) == 6 &&
            Tokens(group.Block.Statements[0]) == "Harmonyh=newHarmony(PluginGuid);" &&
            Step(group.Block.Statements.Last()) == "Log.LogInfo", "Awake Harmony owner, calls and success log");
        var expanded = Expand(group.Block, methods, install);
        Require(expanded.DescendantNodes().OfType<InvocationExpressionSyntax>().Count(c =>
            Tokens(c.Expression) == "TryInstallStartupHook") == 74, "Awake grouped hook count");
        Require(expanded.DescendantNodes().OfType<InvocationExpressionSyntax>().Count(c =>
            Tokens(c) == "TryInstallStartupHook(\"InstallBeamImpactHooks\",()=>InstallBeamImpactHooks(h))") == 1, "Impact owner hook");
        var flat = Expand(body.ReplaceNode(group, group.WithBlock(expanded)), methods, "BindStartupConfig");
        Require(flat.DescendantNodes().OfType<InvocationExpressionSyntax>().Count(c =>
            Tokens(c.Expression) == "TryInstallStartupHook") == 76, "Awake total hook count");
        var direct = flat.Statements.Select(Step).ToList();
        int first = direct.IndexOf("steamSocketsRoomPolicy=newSteamSocketsRoomPolicy(Config)");
        Require(first > 0 && direct[first-1] == "Application.runInBackground=true" &&
            direct.IndexOf("chestCarryAuthorityEnabled=runtimeConfig.ChestCarryAuthority.Value") + 1 ==
                direct.IndexOf("InitRoomVisibilityDiagnostics"), "Startup config placement");
        Require(flat.DescendantNodes().OfType<InvocationExpressionSyntax>().Count(c =>
            Tokens(c.Expression) == "Config.Bind") == 30, "Startup Config.Bind count");
        return flat;
    }

    static void FrameBudgets(BlockSyntax body)
    {
        var calls = body.DescendantNodes().OfType<InvocationExpressionSyntax>().ToArray();
        var budget = calls.Where(c => Tokens(c.Expression) == "workGovernor.Enter" ||
            Tokens(c.Expression) == "workGovernor.Exit").ToArray();
        string[] order = "Other Receive Control State Business Mesh Business State Index Business Other".Split(' ');
        Require(budget.Length == 2 * order.Length, "Frame governor entry/exit count");
        for (int i = 0; i < order.Length; i++)
        {
            Require(Tokens(budget[2*i].Expression) == "workGovernor.Enter" &&
                Tokens(budget[2*i].ArgumentList.Arguments[0]) == "FrameWorkGovernor.Phase" + order[i] &&
                Tokens(budget[2*i+1].Expression) == "workGovernor.Exit", "Frame governor order: " + order[i]);
        }
        Require(calls.Count(c => Tokens(c.Expression) == "TickSectionEnd") == 43 &&
            calls.Count(c => Tokens(c.Expression) == "WorldTickSectionEnd") == 20, "Frame allocation slot counts");
        Console.WriteLine("Frame budgets: 11 Enter/Exit pairs; 43 TickSectionEnd; 20 WorldTickSectionEnd");
    }

    static readonly string[] Gameplay = {
        "TickFrameControl", "TickFrameActors", "TickFrameShotsAndMeshes", "TickFramePresentation",
        "TickFrameStateAndRooms", "TickFrameWorld", "TickFrameTail"
    };

    static string PlanTrace(BlockSyntax body)
    {
        return Trace("FramePlan", body, string.Join(" ", Gameplay.Select(name => "plugin." + name)), true);
    }

    static BlockSyntax ExpandUpdate(BlockSyntax body, MethodDeclarationSyntax[] methods, ClassDeclarationSyntax plan)
    {
        var run = plan.Members.Single() as MethodDeclarationSyntax;
        Require(plan.Modifiers.Select(t => t.Text).SequenceEqual(new[] { "private", "static" }) &&
            run != null && run.Body != null && run.Identifier.ValueText == "RunGameplay" &&
            run.Modifiers.Select(t => t.Text).SequenceEqual(new[] { "internal", "static" }) &&
            Tokens(run.ReturnType) == "void" && Tokens(run.ParameterList) == "(EtgMultiplayerPluginplugin,floatdt)",
            "Expected a private static FramePlan with only RunGameplay(plugin, dt)");
        var dispatch = body.Statements.Single(s => Step(s) == "FramePlan.RunGameplay");
        Require(Tokens(dispatch) == "FramePlan.RunGameplay(this,dt);" &&
            body.DescendantNodes().OfType<InvocationExpressionSyntax>().Count(c => InvocationName(c) == "RunGameplay") == 1,
            "Expected one direct FramePlan.RunGameplay(this, dt)");
        Console.WriteLine(PlanTrace(run.Body));
        Swap(run.Body, "plugin.TickFrameControl", "plugin.TickFrameActors", "FramePlan", PlanTrace);

        // Strip only the checked plugin receiver. Expand still validates the actual
        // dt argument, method declarations and absence of duplicate/nested stages.
        var calls = run.Body.Statements.Cast<ExpressionStatementSyntax>().Select(s => {
            var call = (InvocationExpressionSyntax)s.Expression;
            return s.WithExpression(call.WithExpression(((MemberAccessExpressionSyntax)call.Expression).Name));
        });
        return Expand(body.ReplaceNode(dispatch, calls), methods, "TickFramePrelude TickFrameInput:dt TickFrameReceive " +
            string.Join(" ", Gameplay.Select(name => name + ":dt")));
    }

    // Expand one precise adapter slot, never a same-name call somewhere else.
    // Keep the direct historical form as a positive sample even after integration.
    static BlockSyntax ProjectEnemySlot(BlockSyntax body, ClassDeclarationSyntax owner)
    {
        var calls = body.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(c =>
            InvocationName(c) == "TickEnemy" || InvocationName(c) == "TickEnemySync").ToArray();
        Require(calls.Length == 1, "Enemy bridge: expected one tick");
        var statement = calls[0].Parent as ExpressionStatementSyntax;
        int i = statement == null ? -1 : body.Statements.IndexOf(statement);
        Require(i > 0 && i + 1 < body.Statements.Count &&
            Tokens(body.Statements[i-1]) == "ghostMark=ProfileGhostBegin();" &&
            Tokens(body.Statements[i+1]) == "ProfileGhostPart(GhostProfileEnemies,ghostMark);",
            "Enemy bridge: expected one tick inside its profiler pair");
        if (Tokens(statement) == "TickEnemySync(dt);") return body;
        Require(Tokens(statement) == "domainRoutes.TickEnemy(dt);",
            "Enemy bridge: expected exact receiver and dt");
        var fields = owner.Members.OfType<FieldDeclarationSyntax>().Where(f =>
            f.Declaration.Variables.Any(v => v.Identifier.ValueText == "domainRoutes")).ToArray();
        Require(fields.Length == 1 && Tokens(fields[0]) == "privateEtgDomainRouteBindingdomainRoutes;" &&
            !body.DescendantNodes().OfType<VariableDeclaratorSyntax>().Any(v => v.Identifier.ValueText == "domainRoutes"),
            "Enemy bridge: expected private per-instance route binding");
        return body.ReplaceNode(statement,SyntaxFactory.ParseStatement("TickEnemySync(dt);"));
    }

    static void EnemyBridgeSamples()
    {
        var owner = (ClassDeclarationSyntax)SyntaxFactory.ParseCompilationUnit(
            "class Sample { private EtgDomainRouteBinding domainRoutes; }").Members.Single();
        var direct = (BlockSyntax)SyntaxFactory.ParseStatement(
            "{ ghostMark = ProfileGhostBegin(); TickEnemySync(dt); ProfileGhostPart(GhostProfileEnemies, ghostMark); }");
        var tick = direct.Statements[1];
        var typed = direct.ReplaceNode(tick,SyntaxFactory.ParseStatement("domainRoutes.TickEnemy(dt);"));
        Require(Tokens(ProjectEnemySlot(direct,owner)) == Tokens(ProjectEnemySlot(typed,owner)),
            "Direct and typed samples have different traces");
        Func<BlockSyntax,string> project = b => Tokens(ProjectEnemySlot(b,owner));
        Swap(typed,"domainRoutes.TickEnemy","ProfileGhostPart","Enemy bridge",project);
        Reject(typed.WithStatements(typed.Statements.Insert(2,typed.Statements[1])),
            "Enemy bridge","double typed tick",project);
        Reject(typed.ReplaceNode(typed.Statements[1],SyntaxFactory.ParseStatement("other.TickEnemy(dt);")),
            "Enemy bridge","wrong receiver",project);
        Reject(typed.ReplaceNode(typed.Statements[1],SyntaxFactory.ParseStatement("domainRoutes.TickEnemy(0f);")),
            "Enemy bridge","wrong argument",project);
    }

    public static string Run(string path, string udpPath)
    {
        var options = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.CSharp5);
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path), options, Path.GetFileName(path));
        var error = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        if (error != null) throw new InvalidDataException(error.ToString());
        var methods = tree.GetCompilationUnitRoot().Members.OfType<NamespaceDeclarationSyntax>()
            .Where(ns => ns.Name.ToString() == "EtgMultiplayer").SelectMany(ns => ns.Members.OfType<ClassDeclarationSyntax>())
            .Where(c => c.Identifier.ValueText == "EtgMultiplayerPlugin").SelectMany(c => c.Members.OfType<MethodDeclarationSyntax>()).ToArray();
        var entries = new Dictionary<string,BlockSyntax>();
        foreach (string name in new[] { "Awake", "Update", "LateUpdate", "OnApplicationQuit", "OnDestroy" })
        {
            var m = methods.Single(x => x.Identifier.ValueText == name);
            Require(m.Body != null && m.ParameterList.Parameters.Count == 0 && m.ReturnType.ToString() == "void" &&
                !m.Modifiers.Any(t => t.IsKind(SyntaxKind.StaticKeyword)), "Invalid Unity entry: " + name);
            entries.Add(name, m.Body);
        }
        Awake(ExpandAwake(entries["Awake"], methods), methods.Single(x => x.Identifier.ValueText == "TryInstallStartupHook").Body);
        var owner = (ClassDeclarationSyntax)entries["Update"].Parent.Parent;
        var plan = owner.Members.OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "FramePlan");
        EnemyBridgeSamples();
        var update = ProjectEnemySlot(ExpandUpdate(entries["Update"], methods, plan),owner);
        var late = Expand(entries["LateUpdate"], methods, "TickLateGameplay");
        FrameBudgets(update);
        Console.WriteLine(Update(update));
        EarlyReturns(update);
        Phases(update, methods.Single(x => x.Identifier.ValueText == "LogUpdatePhaseException").Body);
        Console.WriteLine(Late(late));
        var udp = CSharpSyntaxTree.ParseText(File.ReadAllText(udpPath), options, udpPath);
        Require(!udp.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error), "Invalid UDP owner");
        var close = udp.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "SessionUdpTransportOwnerCore").Members.OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == "Close" && m.ParameterList.Parameters.Count == 0);
        Shutdown(entries["OnApplicationQuit"], entries["OnDestroy"], close.Body);
        Swap(update, "TickPlayerVitals", "TickCoopLifecycle", "Update", Update);
        Swap(late, "FlushBirthGroupBatch(false)", "FlushStateCoalescer", "LateUpdate", Late);
        var removes = late.Statements.Single(s => Step(s) == "FlushPlainProjectileRemoves");
        Reject(late.WithStatements(late.Statements.Remove(removes)), "LateUpdate", "missing projectile flush", Late);
        var steam = late.Statements.OfType<IfStatementSyntax>().Single(s => Tokens(s.Condition) == Steam);
        Reject(late.ReplaceNode(steam, steam.WithStatement(SyntaxFactory.Block())), "Steam guard", "missing final flush", Late);

        // Compile the actual checked plan with counter-only stand-ins, not Unity.
        return plan.ToString() + string.Concat(Gameplay.Select(name =>
            "\nprivate void " + name + "(float dt) { total += dt; }"));
    }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies $references -CompilerOptions '/langversion:5','/nowarn:1701'
$main = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter 'EtgMultiplayerMod.cs')
if ($main.Count -ne 1) { throw "Expected one EtgMultiplayerMod.cs under src; found $($main.Count)" }
$udp = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter 'EtgMultiplayerSessionUdpTransportOwnerCore.cs')
if ($udp.Count -ne 1) { throw 'Expected one session UDP owner' }
$dispatch = [Stage15FrameTrace]::Run($main[0].FullName,$udp[0].FullName)
Add-Type -CompilerOptions '/langversion:5','/optimize+' -TypeDefinition @"
using System;
public class EtgMultiplayerPlugin
{
    private float total;
    $dispatch
    public static void MeasureDispatch()
    {
        var plugin = new EtgMultiplayerPlugin();
        for (int i = 0; i < 20000; i++) FramePlan.RunGameplay(plugin, 1f);
        plugin.total = 0f;
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100000; i++) FramePlan.RunGameplay(plugin, 1f);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        if (plugin.total != 700000f || bytes != 0)
            throw new InvalidOperationException("Dispatch: calls=" + plugin.total + ", allocated=" + bytes);
        Console.WriteLine("CoreCLR dispatch only: 100000 frames, 700000 stub calls, 0 B");
    }
}
"@
[EtgMultiplayerPlugin]::MeasureDispatch()
'STAGE1.5 PASS Roslyn C#5 static entries=5 recovery=3/2/0 phase-catches=5 early-returns=2 historical-negative=5/5 enemy-bridge-negative=4/4'
