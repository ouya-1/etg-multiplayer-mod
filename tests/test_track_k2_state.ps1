#Requires -Version 7.0
# K2: compare individual declarators and all non-migrated members, then compile actual
# cleanup and hook slices in memory. No Unity, files generated or deployed.
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
. (Join-Path $repo 'tools/test_input_index.ps1')
# Only the working tree follows file moves. Keep each git show path pinned.
$currentPaths = @(Get-EtgmSourceFile (Join-Path $repo 'src') | ForEach-Object FullName)
function Resolve-CurrentSource([string]$leaf) {
    $found = @($currentPaths.Where({ [StringComparer]::OrdinalIgnoreCase.Equals([IO.Path]::GetFileName($_), $leaf) }))
    if ($found.Count -ne 1) { throw "Expected one src file named $leaf; found $($found.Count): $found" }
    $found[0]
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Plugin($source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$options)
    if (@($tree.GetDiagnostics()).Count) { throw ($tree.GetDiagnostics() -join '; ') }
    $tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
}
function Fields($node) {
    foreach ($m in $node.Members) {
        if ($m.Kind() -ne 'FieldDeclaration' -or $m.Modifiers.ToString() -match 'static|const') { continue }
        foreach ($v in $m.Declaration.Variables) {
            [pscustomobject]@{ Name=$v.Identifier.ValueText; Node=$m; Sig="$($m.Modifiers) $($m.Declaration.Type) $v" }
        }
    }
}
function Same($a,$b,$label) {
    if ((($a -join '|') -replace '\s+',' ') -cne (($b -join '|') -replace '\s+',' ')) { throw "$label mismatch" }
}
$keep = [ordered]@{
    GuideDeathReplay='guideEndingReplay guideEndingMoveNextDepth guideEndingCompleted'
    ConvictDeathReplay='convictEndingReplay convictEndingMoveNextDepth convictEndingCompleted'
    GunonDeathReplay='gunonReplayLeases gunonReplayFinished gunonReplayHooksInstalled gunonReplayEndingFailures'
    GullOutro='gullOutroSources gullOutroReplicas gullOutroFinished gullOutroSequence gullOutroErrors gullOutroFrames'
    BelloReaction='belloBindings belloReactions'
    TalkingGun=''
    RocketSync='hostRockets rocketVisuals rocketEnds completedRocketIds rocketTemplates rocketLandingsApplied rocketMissingLandingVisuals rocketEndTimeouts rocketVisualRetries'
    StatusCrystals='statusCrystalHost statusCrystalClient'
}
$selected = ('ClearGuideReplays FinishGuideEndingReplay ClearConvictReplays FinishConvictEndingReplay ClearGunonReplays FinishGunonReplay ' +
    'VisualWireScratch FinishGullOutro ClearGullOutro ClearBelloReactions ClearTalkingGun ClearTalkingGunSlot ClearRocketState ClearTeammateShotVisualPool ClearStatusCrystals ' +
    'InstallGuideReplayHooks InstallConvictReplayHooks InstallGunonReplayHooks ' +
    'InstallBelloReactionHooks InstallTalkingGunHooks InstallRocketSyncHooks InstallStatusCrystalHooks NetworkRocketSpawnPostfix').Split()
$members = @()
$before = $after = $moved = $patches = 0
$identity = @()
foreach ($name in $keep.Keys) {
    $rel = "src/Gameplay/ItemsAndOther/EtgMultiplayer$name.cs"
    $prior = git -C $repo show "2a55d21a:$rel"
    if ($LASTEXITCODE) { throw "Missing 2a55d21a $rel" }
    $old = Plugin ($prior -join [Environment]::NewLine)
    $source = [IO.File]::ReadAllText((Resolve-CurrentSource "EtgMultiplayer$name.cs"))
    $new = Plugin $source
    $class = $name+'TailState'
    $owner = $class.Substring(0,1).ToLowerInvariant()+$class.Substring(1)
    $tail = $new.Members | Where-Object { $_.Identifier.ValueText -ceq $class }
    Same $tail.Modifiers.ToString() 'private sealed' "$name container"
    $a = @(Fields $old)
    $b = @(Fields $new)
    $physical = $b
    $extra = @()
    if ($name -cin 'GuideDeathReplay','ConvictDeathReplay') {
        $role = $name.Replace('DeathReplay','')
        $key = $role.ToLowerInvariant() + 'EndingReplay'
        $ref = $role.ToLowerInvariant() + 'EndingLease'
        $core = $role + 'EndingReplayLeaseCore'
        $type = $role + 'EndingReplayLease'
        $innerCore = @($new.Members.Where({$_.Identifier.ValueText -ceq $core}))
        $getter = @($new.Members.Where({$_.Kind().ToString() -eq 'PropertyDeclaration' -and $_.Identifier.ValueText -ceq $key}))
        $holder = @($b.Where({$_.Name -ceq $ref}))
        if ($innerCore.Count -ne 1 -or $innerCore[0].Modifiers.ToString() -cne 'private sealed' -or $getter.Count -ne 1 -or
            $getter[0].ToString() -cne "private $type $key { get { return $ref.Current; } }" -or
            $holder.Count -ne 1 -or $holder[0].Node.ToString() -cne "private readonly $core $ref = new $core();") { throw "$name P2 replay owner" }
        $real = @(Fields $innerCore[0])
        Same $real.Sig "private $type $key" "$name real replay storage"
        $extra = @($innerCore[0],$getter[0])
        $b = @(foreach ($v in $b) { if ($v.Name -ceq $ref) { $real } else { $v } })
        $members += $extra | ForEach-Object ToString
    }
    $nested = @(Fields $tail)
    $saved = $keep[$name].Split()
    $transfer = @($a | Where-Object Name -CNotIn $saved)
    $remaining = @($a | Where-Object Name -CIn $saved)
    Same ($remaining.Name -join ' ') $keep[$name] "$name retention"
    Same ($b | Where-Object Name -CNE $owner | ForEach-Object Sig) $remaining.Sig "$name direct"
    Same ($b | Where-Object Name -CEQ $owner | ForEach-Object Sig) "private readonly $class $owner = new $class()" "$name owner"
    Same ($nested.Sig -creplace '^internal ','private ') $transfer.Sig "$name type/init/readonly"
    Same ([array]::IndexOf(@($a.Name),$transfer[0].Name)) ([array]::IndexOf(@($b.Name),$owner)) "$name owner position"
    $original = $old.Members | Where-Object { $_ -notin $a.Node } | ForEach-Object { $_.ToString() }
    $restored = $new.Members | Where-Object { $_ -notin $physical.Node -and $_ -ne $tail -and $_ -notin $extra } | ForEach-Object {
        $body = $_.ToString().Replace("$owner.",'').Replace("`r",'')
        if ($name -cin 'GuideDeathReplay','ConvictDeathReplay') {
            $body = $body.Replace("$ref.AbortIfCurrent(lease);","if ($key == lease) $key = null;").Replace(
                "$ref.ReleaseCurrent();", "$key = null;").Replace('terminalReplaySettlement.AbortReplay();',
                'clientEndingReplayAborted = true;').Replace('terminalReplaySettlement.ClearReplayAbort();','clientEndingReplayAborted = false;')
            if ($name -ceq 'GuideDeathReplay') {
                $body = $body.Replace('guideEndingLease.StartPrepared(this, lease);',
                    "guideEndingReplay = lease;`n            guideEndingReplays++;`n            lease.Coroutine = StartCoroutine(RunGuideEndingReplay(lease));")
            } else { $body = $body.Replace('convictEndingLease.Register(lease);','convictEndingReplay = lease;') }
        }
        $body
    }
    if ((($original -replace '\r','') -join '|') -cne (($restored -replace '\r','') -join '|')) {
        throw "$name non-field member changed"
    }
    foreach ($r in $new.DescendantTokens()) {
        if ($r.ValueText -cin $transfer.Name -and $r.Parent.Kind() -eq 'IdentifierName' -and
            -not $r.Parent.Parent.ToString().EndsWith(".$owner.$($r.ValueText)") -and
            $r.Parent.Parent.ToString() -cne "$owner.$($r.ValueText)") { throw "unqualified $r" }
    }
    $before += $a.Count; $after += $b.Count; $moved += $nested.Count
    $patches += [regex]::Matches($source,'harmony\.Patch\(').Count
    $members += $tail.ToString()
    $members += $new.Members | Where-Object { $_ -in $physical.Node -or $_.Identifier.ValueText -cin $selected } | ForEach-Object { $_.ToString() }
    $identity += "Check(!ReferenceEquals(a.$owner,b.$owner));"
    foreach ($v in $nested | Where-Object Sig -match 'readonly') {
        $identity += "Check(!ReferenceEquals(a.$owner.$($v.Name),b.$owner.$($v.Name)));"
    }
    if ($name -eq 'GunonDeathReplay') {
        $anchors = @(
            '// Native MoveNext(false) is the only successful completion. Its own final step has',
            'if (endingLease == null) return true;',
            'if (!lease.Driver.Tick(allowAdvance: false)) gunonReplayFinished.Add(lease);',
            'if (lease.Finished) return;',
            'if (!lease.CameraLost && gm.MainCameraController != null && gm.MainCameraController.ManualControl',
            'if (!completed || lease.EndingFailed) { if (!lease.EndingHandedOff) RestoreGunonReplayGlobals(lease); }',
            'actor.aiAnimator.FacingDirection = GunonAuthoredFacingDirection;',
            'object pending = GunonUnscaledWait(ending.Current);',
            'bool running;
                try { running = ending.MoveNext(); }
                catch (Exception error)
                {
                    throw new InvalidOperationException(
                        "BulletPastRoomController.TriggerBulletmanEnding_CR failed on its first step", error);
                }'
        )
        foreach ($s in $anchors) { if (!($source -replace '\r','').Contains(($s -replace '\r',''))) { throw "Missing Gunon mutation $s" } }
    }
    if ($name -eq 'RocketSync') {
        foreach ($key in 'RocketFrame','RocketTemplateKey','ResolveRocketTemplate') {
            $projection = $new.Members | Where-Object { $_.Identifier.ValueText -ceq $key }
            if (!$projection -or $projection.ToString().Contains("$owner.")) { throw "Rocket projection $key" }
        }
    }
    "$name $($a.Count) -> $($b.Count), moved $($nested.Count)"
}
Same "$before/$after/$moved/$patches" '88/37/59/27' 'totals'

$settlement = Plugin ([IO.File]::ReadAllText((Resolve-CurrentSource 'EtgMultiplayerTerminalCoordination.cs')))
$members += $settlement.Members.Where({$_.Identifier.ValueText -cin 'TerminalReplaySettlementCore','clientEndingReplayAborted' -or
    ($_.Kind().ToString() -eq 'FieldDeclaration' -and $_.Declaration.Variables.Identifier.ValueText -ccontains 'terminalReplaySettlement')}) | ForEach-Object ToString

# Only external collaborators are stubbed. All tested fields, initializers, cleanup,
# finishing methods, scratch buffer and all seven hook installers come from src.
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
namespace UnityEngine { public static class Object { public static int destroyed; public static void Destroy(object o) { destroyed++; } } }
public class EtgMultiplayerPlugin {
    const int MaxPeers = 3;
    class Harmony {
        public int calls;
        public void Patch(MethodInfo method, HarmonyMethod prefix=null, HarmonyMethod postfix=null,
            HarmonyMethod transpiler=null, HarmonyMethod finalizer=null) { calls++; }
    }
    class HarmonyMethod { public HarmonyMethod(MethodInfo method) {} public HarmonyMethod(Type type, string name) {} }
    class PlayerController {} class BehaviorSpeculator {} class AIBulletBank {}
    class TalkingGunModifier {} class TextBoxManager {} class SpawnManager {}
    class GameActorFreezeEffect {} class GameActorCheeseEffect {} class Quaternion {}
    MethodInfo belloPlayerFiredMethod, belloStateSetter;
    class AccessTools {
        public static MethodInfo PropertyGetter(Type t,string n) { return Method(t,n); }
        public static MethodInfo Method(Type t, string n, Type[] args = null) { return typeof(object).GetMethod("ToString"); }
    }
    class GuidePastController {} class ConvictPastController {} class BulletPastRoomController {}
    class GameStatsManager {} class GungeonFlags {} class CharacterSpecificGungeonFlags {}
    class PlayableCharacters {} class TrackedStats {}
    static MethodInfo GuideEndingRoutine=AccessTools.Method(null,null), ConvictEndingRoutine=GuideEndingRoutine,
        GunonDeathRoutine=GuideEndingRoutine, GunonEndingRoutine=GuideEndingRoutine;
    class BossNativePresentationDriver {
        public enum Exit { Completed, Aborted }
        public int Steps, aborts;
        public Exception Error;
        public void Abort() { aborts++; }
    }
    class Lease {
        public bool Finished, NativeVictoryReached, EndingFailed, EndingHandedOff;
        public int Token;
        public object Coroutine, Actor;
        public BossNativePresentationDriver Driver = new BossNativePresentationDriver();
    }
    class GuideEndingReplayLease : Lease {}
    class ConvictEndingReplayLease : Lease {}
    class GunonReplayLease : Lease {}
    bool victorySettlementRequested;
    object RunGuideEndingReplay(GuideEndingReplayLease lease) { return lease; }
    object StartCoroutine(object coroutine) {
        if (!ReferenceEquals(guideEndingReplay,coroutine)) throw new Exception("guide lease not registered before native start");
        return coroutine;
    }
    int restores, victories, retired;
    void StopCoroutine(object c) {}
    void TryCompleteClientVictory() { victories++; }
    void RestoreGuideEnding(Lease l) { restores++; }
    void RestoreConvictEnding(Lease l) { restores++; }
    void RestoreGunonReplayGlobals(Lease l) { restores++; }
    void DestroyConvictAnchor(Lease l) {}
    enum RetiringVisualReason { ClipDone, Reset, Timeout }
    void RetireBossBody(object actor,int token,RetiringVisualReason reason) { retired++; }
    void LogBoth(string msg) {}

    class GullOutroSource {} class GullOutroPending {} class GatlingGullOutroDoer {}
    class GullOutroWire { public const int MaxParts=8; public struct Part {} }
    class GullOutroReplica {
        public Dictionary<byte,tk2dSprite> birds = new Dictionary<byte,tk2dSprite>();
        public object lifetime;
        public tk2dSprite body,shadow;
    }
    void DestroyChargeSprite(tk2dSprite s) {}
    static EtgMultiplayerPlugin Instance;
    bool sessionStarted, IsClient, hosting;
    public class GameObject {
        public string name;
        public GameObject transform { get { return this; } }
        public Vector3 position;
        public T GetComponent<T>() where T:new() { return new T(); }
    }
    struct Vector2 { public static Vector2 one; }
    public struct Vector3 {
        public float sqrMagnitude;
        public static Vector3 operator -(Vector3 a, Vector3 b) { return a; }
    }
    class EnemyState {
        public EnemyState actor, healthHaver;
        public GameObject transform;
        public bool IsDead;
        public string guid;
    }
    Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
    class tk2dSprite {
        public GameObject gameObject = new GameObject();
        public tk2dSprite renderer,attachParent;
        public bool enabled;
        public void DetachRenderer(tk2dSprite s) {}
    }
    class BaseShopController {} class BelloRemoteFiring {} class BelloReactionFrame {} struct BelloFiringFact {}
    class BelloBinding {
        public bool PresentationOwned,AnimatorEnabled,SpriteAnimatorEnabled,enabled;
        public BelloBinding Keeper, aiAnimator, spriteAnimator, bulletBank;
        public object FixedPlayerRigidbody,Target;
    }
    class Gun {} class TalkingGunSource {}
    class TalkingGunWire { public struct Frame {} }
    class TalkingGunView {
        public TalkingGunView Visual { get { return this; } }
        public int clears;
        public void Clear() { clears++; }
    }
    struct SpawnFrame { public int id; public Vector2 scale; public string template, ownerGuid; }
    class HostRocket { public SpawnFrame frame; public SkyRocket rocket; } class RocketVisual {} class RocketEnd {} class RocketTemplateKey {} class SkyRocket { public int GetInstanceID() { return 7; } }
    class SceneAssetCache<TKey,T> { public void Clear() {} }
    void DestroyRocketVisual(int id) { rocketVisuals.Remove(id); }
    class StatusCrystalsWire { public struct Record {} }
    class StatusCrystalHost {}
    class StatusCrystalClient { public tk2dSprite sprite; public object instance; }

    // PRODUCT
    static int checks;
    static void Check(bool ok) { if (!ok) throw new Exception("K2 check " + (checks+1)); checks++; }
    public static int Test() {
        var a = new EtgMultiplayerPlugin();
        var b = new EtgMultiplayerPlugin();
        // IDENTITY
        var h = new Harmony();
        a.InstallGuideReplayHooks(h); Check(h.calls == 5);
        a.InstallConvictReplayHooks(h); Check(h.calls == 9);
        a.InstallGunonReplayHooks(h); Check(h.calls == 10);
        a.InstallBelloReactionHooks(h); Check(h.calls == 19);
        a.InstallTalkingGunHooks(h); Check(h.calls == 24);
        a.InstallRocketSyncHooks(h); Check(h.calls == 27);
        a.InstallStatusCrystalHooks(h); Check(h.calls == 31);
        Check(a.guideDeathReplayTailState.guideReplayHooksInstalled && !b.guideDeathReplayTailState.guideReplayHooksInstalled);
        Check(a.convictDeathReplayTailState.convictReplayHooksInstalled && !b.convictDeathReplayTailState.convictReplayHooksInstalled);
        Check(a.gunonReplayHooksInstalled && !b.gunonReplayHooksInstalled);

        var guide = new GuideEndingReplayLease { NativeVictoryReached=true };
        a.guideEndingLease.StartPrepared(a,guide);
        Check(a.guideEndingReplay == guide && a.guideDeathReplayTailState.guideEndingReplays == 1 && guide.Coroutine == guide);
        a.FinishGuideEndingReplay(guide,BossNativePresentationDriver.Exit.Completed);
        a.FinishGuideEndingReplay(guide,BossNativePresentationDriver.Exit.Completed);
        a.ClearGuideReplays(); a.ClearGuideReplays();
        Check(a.victories==1 && a.restores==1 && guide.Finished && a.guideEndingReplay==null);
        Check(a.guideDeathReplayTailState.guideEndingAborted==0);
        var convict = new ConvictEndingReplayLease();
        a.convictEndingLease.Register(convict);
        a.ClearConvictReplays(); a.ClearConvictReplays();
        Check(convict.Driver.aborts==1 && a.convictEndingReplay==null && a.restores==2 && a.victories==2);
        Check(a.convictDeathReplayTailState.convictEndingAborted==1 && !a.clientEndingReplayAborted);
        var gunon = a.gunonReplayLeases[1] = new GunonReplayLease { Token=1 };
        a.FinishGunonReplay(gunon,BossNativePresentationDriver.Exit.Completed);
        a.FinishGunonReplay(gunon,BossNativePresentationDriver.Exit.Completed);
        a.gunonReplayLeases[2] = new GunonReplayLease { Token=2 };
        a.gunonDeathReplayTailState.gunonReplayMoveNextDepth = 2;
        a.ClearGunonReplays(); a.ClearGunonReplays();
        Check(a.gunonDeathReplayTailState.gunonReplayCompleted==1 && a.gunonDeathReplayTailState.gunonReplayAborted==1);
        Check(a.gunonDeathReplayTailState.gunonReplayMoveNextDepth==0 && a.retired==2 && a.restores==3);
        Check(a.gunonReplayHooksInstalled && h.calls==31);
        var gull = a.gullOutroTailState;
        gull.gullOutroPending[1]=new GullOutroPending(); gull.gullOutroAt=2;
        a.gullOutroReplicas[1]=new GullOutroReplica();
        a.ClearGullOutro(); a.ClearGullOutro();
        Check(gull.gullOutroPending.Count==0 && gull.gullOutroAt==0 && a.gullOutroReplicas.Count==0);
        Check(ReferenceEquals(gull.gullPartBuffer.Get(2),gull.gullPartBuffer.Get(2)));
        var bello = a.belloReactionTailState;
        bello.belloFiringSequence=5; bello.belloRemoteStealFailedSeq[2]=3;
        a.ClearBelloReactions(); a.ClearBelloReactions();
        Check(bello.belloFiringSequence==0 && bello.belloRemoteStealFailedSeq.Count==0);
        var talk = a.talkingGunTailState;
        Check(talk.talkingGunViews.GetLength(0)==MaxPeers+1 && talk.talkingGunViews.GetLength(1)==2);
        var view=talk.talkingGunViews[MaxPeers,1]=new TalkingGunView();
        talk.talkingGunSent[0]=true; talk.talkingGunSequence=4;
        a.ClearTalkingGun(); a.ClearTalkingGun();
        Check(view.clears==1 && talk.talkingGunViews[MaxPeers,1]==null && !talk.talkingGunSent[0] && talk.talkingGunSequence==4);
        var rocket = a.rocketSyncTailState;
        Instance = a;
        a.hosting = a.sessionStarted = true;
        NetworkRocketSpawnPostfix(new GameObject(), new GameObject());
        Check(a.hostRockets[7].frame.id==1 && rocket.nextRocketId==2 && b.rocketSyncTailState.nextRocketId==1);
        rocket.rocketSendTimer=3;
        var teammate=new tk2dSprite();
        rocket.teammateShotVisualPool.Push(teammate);
        Check(rocket.neutralShotVisualPool.Count==0);
        rocket.neutralShotVisualPool.Push(new tk2dSprite());
        Check(ReferenceEquals(rocket.teammateShotVisualPool.Peek(),teammate));
        a.ClearRocketState(); a.ClearRocketState();
        Check(rocket.nextRocketId==1 && rocket.rocketSendTimer==0 && rocket.neutralShotVisualPool.Count==1);
        a.ClearTeammateShotVisualPool(); a.ClearTeammateShotVisualPool();
        Check(rocket.teammateShotVisualPool.Count==0 && rocket.neutralShotVisualPool.Count==0 && UnityEngine.Object.destroyed==2);
        var crystals = a.statusCrystalsTailState;
        crystals.statusCrystalSequence=8; crystals.statusCrystalNextInstance=4; crystals.statusCrystalSampleTimer=1;
        crystals.statusCrystalGone.Add(new GameObject()); crystals.statusCrystalQueue.Add(new StatusCrystalsWire.Record());
        a.ClearStatusCrystals(); a.ClearStatusCrystals();
        Check(crystals.statusCrystalSequence==0 && crystals.statusCrystalNextInstance==0 && crystals.statusCrystalSampleTimer==0);
        Check(crystals.statusCrystalGone.Count==0 && crystals.statusCrystalQueue.Count==0);
        return checks;
    }
}
'@
$fixture = $fixture.Replace('// PRODUCT', ($members -join [Environment]::NewLine)).Replace('// IDENTITY', ($identity -join [Environment]::NewLine))
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414' -ErrorAction Stop
$count = [EtgMultiplayerPlugin]::Test()
"PASS K2 88 -> 37 (-51), 59 migrated / 8 owners, $patches patch sites / 31 simulated calls, $count offline C# 5 checks"
