# Track M2: freeze all non-mirror behavior, then exercise the actual hooks with fake game objects.
#requires -Version 7.3
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $root 'src'))
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($sourceFile in $sourceFiles) { $byLeaf.Add($sourceFile.Name, $sourceFile.FullName) }
$baseline = 'f505da0861d0af20e9aeeed68338c4055c9d6a3a'
$items = 'src/Gameplay/ItemsAndOther/EtgMultiplayerMirrorShatter'
$corePath = $byLeaf.get_Item('EtgMultiplayerMirrorShatterCore.cs')
$paths = @("$items.cs", 'src/World/EtgMultiplayerEnvMechanisms.cs', 'src/World/EtgMultiplayerEnvironment.cs')
$storage = 'mirrorShatters','remoteClientMirrorShatters','localClientMirrorCursePending'
$owner = 'private readonly EtgMultiplayerMirrorShatterCore mirrorShatterCore = new EtgMultiplayerMirrorShatterCore();'
$declarations = foreach ($name in $storage) { "private readonly HashSet<MirrorController> $name = new HashSet<MirrorController>();" }

Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
. (Join-Path $PSScriptRoot '../Gameplay/helpers/TrackFixtureHarness.ps1') -HarnessOnly
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Class($text, $name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $parse)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join '; ') }
    $types = @($tree.GetRoot().Members.Members | Where-Object { $_.Identifier.Text -ceq $name })
    if ($types.Count -ne 1) { throw "Expected one $name" }
    $types[0]
}
function Count-Fields($type) {
    $count = 0
    foreach ($m in $type.Members) {
        if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $m.Modifiers.ToString() -notmatch '\b(static|const)\b') {
            $count += $m.Declaration.Variables.Count
        }
    }
    $count
}
$core = [IO.File]::ReadAllText($corePath)
$type = Read-Class $core 'EtgMultiplayerMirrorShatterCore'
if ($type.Modifiers.ToString() -cne 'internal sealed' -or (Count-Fields $type) -ne 3) { throw 'Wrong core layout' }
$sets = foreach ($m in $type.Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $m.ToString() }
    elseif ($m -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or $m.ReturnType.ToString() -cnotin 'bool','void') {
        throw "Unexpected mutable API: $m"
    }
}
if (($sets -join '|') -cne ($declarations -join '|')) { throw 'Changed storage or comparer' }
foreach ($f in $sourceFiles) {
    if ($f.FullName -eq $corePath) { continue }
    $s = [IO.File]::ReadAllText($f.FullName)
    if ($s -cnotmatch 'mirrorShatters|remoteClientMirrorShatters|localClientMirrorCursePending|\\[uU]') { continue }
    $t = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s, $parse)
    foreach ($token in $t.GetRoot().DescendantTokens()) {
        if ($token.ValueText -cin $storage) { throw "External storage reference in $f : $token" }
    }
}

# Reverse only the eight commands and owner declaration. Everything else, including
# role short circuits, ACK, catch block, coroutines and cleanup order must be identical.
$restore = [ordered]@{
    'mirrorShatterCore.RegisterFactory' = 'mirrorShatters.Add'
    'mirrorShatterCore.TryConsumeRemoteInteraction' = 'remoteClientMirrorShatters.Remove'
    'mirrorShatterCore.TryRegisterBreak' = 'mirrorShatters.Add'
    'mirrorShatterCore.TryConsumeClientCurse' = 'localClientMirrorCursePending.Remove'
    'mirrorShatterCore.RegisterClientRequest' = 'localClientMirrorCursePending.Add'
    'mirrorShatterCore.MarkRemoteInteraction' = 'remoteClientMirrorShatters.Add'
    'mirrorShatterCore.RollbackRemoteInteraction' = 'remoteClientMirrorShatters.Remove'
    'mirrorShatterCore.Reset();' = (($storage | ForEach-Object { "$_.Clear();" }) -join ([char]10 + '            '))
}
$restore[$owner] = $declarations -join ([char]10 + '        ')
# Restore unrelated caller edits, including the table clock's moved constant.
# Match both sides exactly; check the delegated operations against live source.
$phase2=@{
    'EtgMultiplayerEnvMechanisms.cs'=@'
=
+        private sealed class EmergencyCrateClientSendGateCore
+        {
+            private float clientEmergencyCrateNextSentAt;
+
+            internal bool TryReserve(float x, float y, float now)
+            {
+                if (IsFinite(x) && IsFinite(y) && now >= clientEmergencyCrateNextSentAt)
+                {
+                    clientEmergencyCrateNextSentAt = now + 3f;
+                    return true;
+                }
+                return false;
+            }
+
+            internal void Reset()
+            {
+                clientEmergencyCrateNextSentAt = 0f;
+            }
+        }
+
@@
-        private float clientEmergencyCrateNextSentAt;
+        private readonly EmergencyCrateClientSendGateCore emergencyCrateSendGate = new EmergencyCrateClientSendGateCore();
@@
-                    TableFlipOrigin? prevChain = __instance.tableChainOrigin;
-                    __instance.tableChainOrigin = origin;
+                    TableFlipOrigin? prevChain = __instance.tableEffectSources.EnterChain(origin);
@@
-            if (IsFinite(pos.x) && IsFinite(pos.y) && now >= plugin.clientEmergencyCrateNextSentAt)
+            if (plugin.emergencyCrateSendGate.TryReserve(pos.x, pos.y, now))
             {
-                plugin.clientEmergencyCrateNextSentAt = now + 3f;
@@
-                    finally { __instance.tableChainOrigin = prevChain; }
+                    finally { __instance.tableEffectSources.LeaveChain(prevChain); }
@@
-                plugin.environmentState.replayingTableFlip = prev;
+                plugin.environmentState.replayQueue.EndTableReplay(prev);
@@
-            plugin.environmentState.replayingTableFlip = true;
+            plugin.environmentState.replayQueue.BeginTableReplay();
'@
    'EtgMultiplayerEnvironment.cs'=@'
         private readonly EtgMultiplayerEnvironmentState environmentState = new EtgMultiplayerEnvironmentState();
+        private readonly EnvironmentTableReplayCore tableReplay = new EnvironmentTableReplayCore();
@@
-        private const float TablePushReportInterval = 0.1f;
         private const float TablePushDistanceSq = 0.04f;
@@
-            environmentState.environmentIdsDumped = false;
-            environmentState.environmentKindsRebuiltMask = 0;
-            environmentState.environmentIdsDumpScratch.Clear();
-            // R5：新的一层重新热身（截止时间在第一次调用时按当前时刻起算）。
-            environmentState.environmentIdsWarmPending = true;
-            environmentState.environmentIdsWarmDeadline = 0f;
-            environmentState.environmentProbeDumped = false;
+            environmentState.warmup.ResetForFloor(environmentState.environmentIdsDumpScratch);
@@
-            if (coopChestMode)
+            if (chestRevivalContext.ChangeMode(false))
             {
-                coopChestMode = false;
@@
-            environmentState.terminalAudience = 0;
+            environmentState.replayQueue.ClearTerminalAudience();
@@
-            environmentState.environmentReplaysThisFrame = 1;
+            environmentState.replayQueue.BeginEnvironmentTick();
@@
-            environmentState.replayingTableFlip = false;
-            environmentState.playerTableFlipSource = null;
-            environmentState.replayingEnvironment = false;
-            environmentState.replayingChestFuse = false;
+            environmentState.replayQueue.ClearFloorReplay();
@@
-        private const int EnvironmentReplaysPerFrame = 0;
+        internal const int EnvironmentReplaysPerFrame = 0;
@@
-            environmentState.pendingHostEnvironmentCount = 0;
-            environmentState.pendingHostEnvironmentCursor = 0;
+            environmentState.replayQueue.ClearHostQueue();
@@
-                    environmentState.tablePushDirty = true;
+                    tableReplay.InvalidatePushSnapshot();
@@
-            tableChainOrigin = null;
-            tableRageSource = null;
+            tableEffectSources.ClearEnvironment();
@@
-            environmentState.pendingEnvironmentCursor = environmentState.pendingTableFlipCursor = 0;
+            tableReplay.ResetReplayCursors();
@@
-            environmentState.tablePushDirty = false;
+            tableReplay.FinishFloorClear();
@@
-            environmentState.tablePushReportTimer = environmentState.hostTablePushTimer = 0f;
+            tableReplay.ResetPushClocks();
'@
}
$audit=New-TestInputIndex -SourceFiles @('EnvironmentWire.cs','EtgMultiplayerEnvironmentState.cs','EtgMultiplayerEnvironmentTableReplayCore.cs','EtgMultiplayerTableRage.cs','EtgMultiplayerChestRevival.cs','EtgMultiplayerHangingInteraction.cs','EtgMultiplayerEnvironmentExtraTrapCache.cs' | ForEach-Object { $byLeaf.get_Item($_) })
Assert-TrackCoreBodies $audit 'EtgMultiplayer.EnvironmentReplayQueueCore' @{
    BeginTableReplay='replayingTableFlip=true;'; EndTableReplay='replayingTableFlip=previous;'; BeginEnvironmentTick='environmentReplaysThisFrame=1;'
    ClearHostQueue='pendingHostEnvironmentCount=0;pendingHostEnvironmentCursor=0;'; ClearTerminalAudience='terminalAudience=0;'
    ClearFloorReplay='replayingTableFlip=false;playerTableFlipSource=null;replayingEnvironment=false;replayingChestFuse=false;'
}
Assert-TrackCoreBodies $audit 'EtgMultiplayer.EtgMultiplayerEnvironmentState' @{
    ClearTerminalAudience='System.Array.Clear(terminalPeers,0,terminalPeers.Length);replayQueue.ClearTerminalAudience();'
}
$interval = Get-TestMember -Index $audit -TypeName 'EtgMultiplayer.EnvironmentTableReplayCore' -Kind Field -Name 'TablePushReportInterval'
if ($interval.Source -cne 'private const float TablePushReportInterval = 0.1f;') { throw 'Changed table push interval' }
Assert-TrackCoreBodies $audit 'EtgMultiplayer.EnvironmentTableReplayCore' @{
    InvalidatePushSnapshot='tablePushDirty=true;'; ResetPushClocks='tablePushReportTimer=hostTablePushTimer=0f;'
    ResetReplayCursors='pendingEnvironmentCursor=pendingTableFlipCursor=0;'; FinishFloorClear='tablePushDirty=false;'
}
Assert-TrackCoreBodies $audit 'EtgMultiplayer.EtgMultiplayerPlugin+TableEffectSourceScopeCore' @{
    EnterChain='TableFlipOrigin? previous=tableChainOrigin;tableChainOrigin=origin;return previous;'
    LeaveChain='tableChainOrigin=previous;'; ClearEnvironment='tableChainOrigin=null;tableRageSource=null;'
}
Assert-TrackCoreBodies $audit 'EtgMultiplayer.EnvironmentWarmupCore' @{ResetForFloor='environmentIdsDumped=false;environmentKindsRebuiltMask=0;idsDumpScratch.Clear();environmentIdsWarmPending=true;environmentIdsWarmDeadline=0f;environmentProbeDumped=false;'}
Assert-TrackCoreBodies $audit 'EtgMultiplayer.EtgMultiplayerPlugin+CoopChestRevivalContextCore' @{ChangeMode='if(coopChestMode==enabled)return false;coopChestMode=enabled;return true;'}
# The same native field and floor-cache reset now live on their dedicated owners.
$fallen = Get-TestMember -Index $audit -TypeName 'EtgMultiplayer.HangingInteractionPolicy' -Kind Field -Name 'NativeHangingHasFallen'
if (($fallen.Node.DescendantTokens().Text -join '') -cne 'privatestaticreadonlyFieldInfoNativeHangingHasFallen=AccessTools.Field(typeof(HangingObjectController),"m_hasFallen");') { throw 'Changed hanging field binding' }
Assert-TrackCoreBodies $audit 'EtgMultiplayer.ExtraTrapLookupCache' @{Clear='HiddenFloorSceneCache.Shared.Clear();'}
$before = $after = $sites = 0
$hooks = foreach ($path in $paths) {
    $old = (git --no-optional-locks -C $root show "$($baseline):$path") -join [char]10
    if ($LASTEXITCODE) { throw "Missing baseline: $path" }
    $currentPath = $byLeaf.get_Item([IO.Path]::GetFileName($path))
    $s = [IO.File]::ReadAllText($currentPath).Replace([string][char]13, '').TrimEnd()
    $plugin = Read-Class $s 'EtgMultiplayerPlugin'
    $before += Count-Fields (Read-Class $old 'EtgMultiplayerPlugin')
    $after += Count-Fields $plugin
    $leaf=[IO.Path]::GetFileName($path)
    if ($leaf -ceq 'EtgMultiplayerEnvironment.cs') {
        $trigger = Get-TestMember -Index $audit -Id 'F:EtgMultiplayer.EnvironmentWire.Triggered'
        if ($trigger.Node.Declaration.Variables[0].Initializer.Value.ToString() -cne '5') { throw 'Changed triggered wire value' }
        $s = ConvertFrom-TrackCallerMoves $s @'
-        private const byte EnvironmentTriggered = 5;
+        private const byte EnvironmentTriggered = EnvironmentWire.Triggered;
'@
        # Reverse only the three unrelated terminal-receipt caller edits; no integration history is required.
        $s = ConvertFrom-TrackCallerMoves $s @'
         {
-            RefreshTerminalPeers();
-            int peerCount = 0;
-            for (int i = 1; i < environmentState.terminalPeers.Length; i++)
-                if (environmentState.terminalPeers[i] != null) peerCount++;
+            int peerCount = RefreshTerminalPeers();
             if (environmentState.scannedAudience != environmentState.terminalAudience || environmentState.scannedPeerCount != peerCount)
@@
                 bool terminal = IsReceiptTerminal(state);
-                if (terminal && AllTerminalPeersApplied(state)) continue;
+                if (terminal && environmentState.AllTerminalPeersApplied(state)) continue;
                 environmentState.environmentStates.Retain(state);
@@
             }
-            Array.Clear(environmentState.terminalPeers, 0, environmentState.terminalPeers.Length);
-            environmentState.replayQueue.ClearTerminalAudience();
+            environmentState.ClearTerminalAudience();
             environmentState.environmentStates.Clear();
'@
        # Exactly three unrelated caller moves: the tutorial owner, hanging field, and extra trap reset.
        # Both sides are fixed historical blobs, never HEAD; require each entire live hunk exactly once.
        $pinned = git --no-optional-locks -C $root diff --no-ext-diff --no-textconv --no-color -U1 "236ddfded70d3a7d16c8f041347d8d9d39b925ad:$path" "53747c4af228bde4b0094274b124a6658ddeb8fd:$path"
        if ($LASTEXITCODE) { throw "Missing historical environment moves: $path" }
        $hunks = ($pinned -join [char]10) -csplit '(?m)^@@ -[0-9,]+ \+[0-9,]+ @@[^\n]*\n'
        if ($hunks.Count -ne 4) { throw 'Expected exactly three pinned environment moves' }
        foreach ($move in $hunks[1..3]) { $s = ConvertFrom-TrackCallerMoves $s $move }
    }
    if ($phase2.ContainsKey($leaf)) { $s=ConvertFrom-TrackCallerMoves $s $phase2[$leaf] }
    foreach ($key in $restore.Keys) {
        if ($s.Contains($key)) { $sites++; $s = $s.Replace($key, $restore[$key]) }
    }
    if ($path -eq $paths[0]) { $old = $old.Replace('using System.Collections.Generic;' + [char]10, '') }
    if ($s -cne $old.TrimEnd()) { throw "Unexpected change in $path" }
    foreach ($m in $plugin.Members) {
        if ($m.Identifier.Text -cin 'MirrorShatterFactoryPrefix','MirrorShatterBreakPostfix','ClientMirrorInteractPrefix','ApplyMirrorInteractTrapPrefix') { $m.ToString() }
    }
}
if ($before -ne 8 -or $after -ne 8 -or $sites -ne 9 -or $hooks.Count -ne 4) { throw "M2 inventory: $before -> $after sites=$sites hooks=$($hooks.Count)" }

# Fake native callbacks are synchronous so the interaction can re-enter the real factory.
$fixture = @'
using System;
using System.Collections;
using System.Reflection;
'@ + [char]10 + $core + [char]10 + @'
namespace EtgMultiplayer {
class Component {}
class Vector2 {
    public float x = 0, y = 0;
    public float sqrMagnitude = 0;
    public static Vector2 operator -(Vector2 a, Vector2 b) { return a; }
}
class Transform { public Vector2 position = new Vector2(); }
class RoomHandler {
    public int count;
    public void DeregisterInteractable(MirrorController m) { count++; }
    public bool IsRegistered(MirrorController m) { return true; }
}
class MirrorController : Component {
    public Component ChestSprite = new Component();
    public Transform transform = new Transform();
    public RoomHandler room = new RoomHandler();
    public float CURSE_EXPOSED = 2;
    public Action callback;
    public int plays;
    public void StartCoroutine(IEnumerator e) { plays++; }
    public RoomHandler GetAbsoluteParentRoom() { return room; }
    public void Interact(PlayerController p) { callback(); }
}
class MinorBreakable {
    public bool IsBroken = true;
    public MirrorController mirror;
    public T GetComponentInParent<T>() where T:class { return mirror as T; }
}
class PlayerStats {
    public enum StatType { Curse }
    public int count;
    public void RecalculateStats(PlayerController p) { count++; }
}
class StatModifier {
    public enum ModifyMethod { ADDITIVE }
    public PlayerStats.StatType statToBoost;
    public float amount;
    public ModifyMethod modifyType;
}
class PlayerController {
    public PlayerStats stats = new PlayerStats();
    public List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
}
class GameManager {
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
    public GameManager Dungeon = null;
    public object data = null;
}
class PeerHandle {}
class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
    bool IsClient, sessionStarted = true, hosting = true;
    bool replayingEnvironment = false;
    EtgMultiplayerPlugin environmentState { get { return this; } }
    const byte EnvironmentChest=1, MirrorInteractTrapAction=0xBA, EnvironmentAckUnknown=2, EnvironmentAckApplied=3;
    static MethodInfo MasteryMirrorStartMethod = null;
    static MirrorController target;
    static T[] HiddenFloorCandidates<T>() { return (T[])(object)new MirrorController[] { target }; }
    static bool IsFinite(float f) { return true; }
    static int EnvironmentId(byte kind, Component obj) { return 42; }
    static object ResolveHiddenFloorRoom(MirrorController m, GameManager d) { return null; }
    void WakeHiddenFloorRoom(object o, Transform t) {}
    static IEnumerator HandleRemoteClientMirrorShatter(MirrorController m, bool skip) { yield break; }
    static IEnumerator ReplayMirrorShatter(MirrorController m, MinorBreakable b) { yield break; }
    int acks, sends, errors;
    void LogBoth(string s) { errors++; }
    void SendEnvironmentAck(PeerHandle p, byte status, uint txn, int id, float value) {
        Check(status == EnvironmentAckApplied && txn == 10 && id == 42, "ACK");
        acks++;
    }
    void SendCustomEnvironmentTrapRequest(int id, Vector2 v, byte action) { sends++; }
'@ + [char]10 + $owner + [char]10 + ($hooks -join [char]10) + [char]10 + @'
    static int checks;
    static void Check(bool ok, string label) {
        checks++;
        if (!ok) throw new Exception(label);
    }
    static bool RemoteFactory(MirrorController m) {
        IEnumerator e = null;
        bool native = MirrorShatterFactoryPrefix(m, false, ref e);
        Check(native == (e == null), "factory replacement");
        return !native;
    }
    static void Break(MirrorController m) {
        MirrorShatterBreakPostfix(new MinorBreakable { mirror=m });
    }
    static void Apply(MirrorController m, Action callback) {
        target = m;
        m.callback = callback;
        int before = Instance.acks;
        Check(!ApplyMirrorInteractTrapPrefix(Instance,42,1,MirrorInteractTrapAction,new Vector2(),10,null)
            && Instance.acks == before+1, "applied once");
    }
    public static int Run() {
        EtgMultiplayerPlugin p = Instance;
        EtgMultiplayerMirrorShatterCore core = p.mirrorShatterCore;
        MirrorController a = new MirrorController(), b = new MirrorController();
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        bool claimed = false;
        Apply(a, delegate { claimed = RemoteFactory(a); });
        Check(claimed && !RemoteFactory(a) && p.errors == 0, "synchronous reentry");
        Break(a);
        Check(a.plays == 0 && a.room.count == 0, "factory before break");
        Apply(b, delegate { throw new InvalidOperationException(); });
        Check(p.errors == 1 && !core.TryConsumeRemoteInteraction(b), "rollback");
        Break(b); Break(b);
        Check(b.plays == 1 && b.room.count == 1, "first break only");
        Apply(b, delegate {});
        Check(RemoteFactory(b) && !RemoteFactory(b), "break before factory");

        core.Reset();
        p.IsClient = true;
        Check(!ClientMirrorInteractPrefix(a,player) && !ClientMirrorInteractPrefix(a,player)
            && p.sends == 2, "duplicate requests");
        Break(b);
        Check(player.stats.count == 0, "other mirror untouched");
        Break(a); Break(a);
        Check(player.stats.count == 1 && player.ownerlessStatModifiers.Count == 1
            && player.ownerlessStatModifiers[0].amount == a.CURSE_EXPOSED
            && !core.TryConsumeClientCurse(a), "single curse");
        ClientMirrorInteractPrefix(a,player);
        Break(a);
        Check(core.TryConsumeClientCurse(a), "duplicate break does not consume");
        core.Reset();
        core.MarkRemoteInteraction(a);
        ClientMirrorInteractPrefix(a,player);
        Check(!RemoteFactory(a), "client ignores remote mark");
        Break(a);
        Check(player.stats.count == 1 && core.TryConsumeClientCurse(a), "factory suppresses client break");
        p.IsClient = false;
        Check(RemoteFactory(a), "client did not consume host mark");
        core.RegisterClientRequest(b);
        Break(b);
        Check(core.TryConsumeClientCurse(b) && player.stats.count == 1, "host ignores local pending");
        core.RegisterClientRequest(a);
        core.MarkRemoteInteraction(b);
        core.Reset(); core.Reset();
        Check(!core.TryConsumeClientCurse(a) && !core.TryConsumeRemoteInteraction(b)
            && core.TryRegisterBreak(a) && core.TryRegisterBreak(b), "floor reset");
        return checks;
    }
}
}
'@
$types = Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5' -PassThru
$checks = ($types | Where-Object Name -eq EtgMultiplayerPlugin).GetMethod('Run').Invoke($null,$null)
"PASS M2 C#5: checks=$checks hooks=4 externalStorageRefs=0 directFields=$before->$after (M2 -2, table replay owner +1, tutorial owner +1)"
