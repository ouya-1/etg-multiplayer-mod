#requires -Version 7.3
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $root 'src'))
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($sourceFile in $sourceFiles) { $byLeaf.Add($sourceFile.Name, $sourceFile.FullName) }
$corePath = $byLeaf.get_Item('EtgMultiplayerMirrorShatterCore.cs')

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
$core = [IO.File]::ReadAllText($corePath)
$type = Read-Class $core 'EtgMultiplayerMirrorShatterCore'
foreach ($field in $type.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] }) {
    if ($field.Modifiers.ValueText -cnotcontains 'private' -or $field.Modifiers.ValueText -ccontains 'static') {
        throw "Mirror state must be private and instance-owned: $field"
    }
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
$trigger = Get-TestMember -Index $audit -Id 'F:EtgMultiplayer.EnvironmentWire.Triggered'
if ($trigger.Node.Declaration.Variables[0].Initializer.Value.ToString() -cne '5') { throw 'Changed triggered wire value' }
$mirror = New-TestInputIndex -SourceFiles @('EtgMultiplayerMirrorShatter.cs','EtgMultiplayerMirrorShatterCore.cs',
    'EtgMultiplayerEnvMechanisms.cs','EtgMultiplayerEnvironment.cs' | ForEach-Object { $byLeaf.get_Item($_) })
$owner = (Get-TestMember -Index $mirror -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.mirrorShatterCore').Source
$action = (Get-TestMember -Index $mirror -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.MirrorInteractTrapAction').Source
$clear = Get-TestMember -Index $mirror -Id 'M:EtgMultiplayer.EtgMultiplayerPlugin.ClearEnvironmentState'
$reset = @($clear.Node.Body.Statements | Where-Object { [string]$_.Expression.Expression -ceq 'mirrorShatterCore.Reset' })
if ($reset.Count -ne 1) { throw 'Missing or repeated mirror floor reset' }
$hooks = foreach ($file in 'EtgMultiplayerMirrorShatter.cs','EtgMultiplayerEnvMechanisms.cs') {
    $plugin = Read-Class ([IO.File]::ReadAllText($byLeaf.get_Item($file))) 'EtgMultiplayerPlugin'
    foreach ($method in $plugin.Members) {
        if ($method.Identifier.Text -cin 'MirrorShatterFactoryPrefix','MirrorShatterBreakPostfix','ClientMirrorInteractPrefix','ApplyMirrorInteractTrapPrefix') { $method.ToString() }
    }
}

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
    const byte EnvironmentChest=1, EnvironmentAckUnknown=2, EnvironmentAckApplied=3;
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
    void SendCustomEnvironmentTrapRequest(int id, Vector2 v, byte action) { Check(action==0xBA,"mirror action"); sends++; }
'@ + [char]10 + $owner + [char]10 + $action + "`n    void ResetFloor() { $($reset[0]) }`n" + ($hooks -join [char]10) + [char]10 + @'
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
        Check(ApplyMirrorInteractTrapPrefix(p,42,1,0xBB,new Vector2(),10,null) && p.acks==0,"other action passes through");
        p.IsClient=true;
        Check(ApplyMirrorInteractTrapPrefix(p,42,1,0xBA,new Vector2(),10,null) && p.acks==0,"client cannot apply");
        p.IsClient=false;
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
        EtgMultiplayerPlugin other=new EtgMultiplayerPlugin();
        other.mirrorShatterCore.RegisterClientRequest(a);
        p.ResetFloor(); p.ResetFloor();
        Check(other.mirrorShatterCore.TryConsumeClientCurse(a),"other session unaffected");
        Check(!core.TryConsumeClientCurse(a) && !core.TryConsumeRemoteInteraction(b)
            && core.TryRegisterBreak(a) && core.TryRegisterBreak(b), "floor reset");
        return checks;
    }
}
}
'@
$types = Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5' -PassThru
$checks = ($types | Where-Object Name -eq EtgMultiplayerPlugin).GetMethod('Run').Invoke($null,$null)
"PASS M2 C#5: checks=$checks mirror reentry, rollback, ACK, curse and floor reset"
