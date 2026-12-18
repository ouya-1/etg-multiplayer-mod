#requires -Version 7.0
# Compile the shipping catalog, registry, wire, host bindings and actual state members.
# The pinned pre-extraction body runs the same cases in a separate in-memory C#5 assembly.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test_track_h2_session_audio_goop.ps1')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$root = Split-Path $PSScriptRoot
$rel = 'src/Gameplay/ItemsAndOther/Goop/'
$g = Join-Path $root $rel
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
function Type1210($source, $name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse)
    if ($tree.GetRoot().ContainsDiagnostics) { throw ($tree.GetDiagnostics() -join [Environment]::NewLine) }
    $found = @($tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($found.Count -ne 1) { throw "Expected one $name" }
    $found[0]
}
function Members1210($owner, [string]$names) {
    $seen = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in ($names.Trim() -split '\s+')) {
        $found = @($owner.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($found.Count -ne 1) { throw "Missing/ambiguous member: $name" }
        if ($seen.Add($found[0].SpanStart)) { $found[0].ToString() }
    }
}
function GoopType1210($leaf, $name) {
    Type1210 ([IO.File]::ReadAllText((Join-Path $g "EtgMultiplayerGoop$leaf.cs"))) $name
}
$defs = 'EtgMultiplayerGoopDefinitionsSync.cs'
$current = GoopType1210 DefinitionsSync GoopDefinitionCatalog
if ($current.Modifiers.ToString() -cne 'internal static' -or $current.Parent.Members.Count -ne 1) {
    throw 'DefinitionsSync must contain only the standalone GoopDefinitionCatalog'
}
$catalogHost = GoopType1210 Causality EtgMultiplayerPlugin
$bridge = Members1210 $catalogHost @'
GoopDefinitionKey GoopDefinitionFingerprint MixBits ResolveGoopDefinition VerifyGoopDefinitionForFrame
GoopDefinitionIndexFor GoopDefinitionByIndex BuildGoopDefinitionTable NoteCatalogDefinitionNeed LogGoopCatalog
HandleGoopDefinitions TickGoopDefinitions
'@
$old = git --no-optional-locks -C $root show ('53747c4af228bde4b0094274b124a6658ddeb8fd:' + $rel + $defs)
if ($LASTEXITCODE -ne 0) { throw 'Missing pre-W12 Goop catalog' }
$previous = Type1210 ($old -join [char]10) EtgMultiplayerPlugin
$common = Members1210 (GoopType1210 '' EtgMultiplayerPlugin) @'
goopState GoopDefinitionCache GoopNamedDefinitionCache goopDefinitionCatalogLoaded goopDefinitionCatalogScene
goopDefinitionCatalogRetryAt GoopVerifiedDefinitions goopDefinitionVerifiedFrame goopDefinitionPath
'@
$comparer = Type1210 ([IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerRatMaze.cs'))) EtgMultiplayerPlugin
$common += Members1210 $comparer ReferenceComparer
$state = Members1210 (GoopType1210 State EtgMultiplayerGoopState) @'
Capture goopDefinitions goopRegisteredDefinitionKeys goopReceivedDefinitionKeys goopDefinitionIndex
goopDefinitionByName goopCustomRegistry goopDefinitionTablesSent goopDefinitionTablesBuilt
goopDefinitionResends goopDefinitionMismatches goopDefinitionResolveMisses
'@
$core = GoopType1210 CaptureReplayCore GoopCaptureReplayCore
if ($core.Modifiers.ToString() -cne 'internal sealed' -or $core.Parent.Members.Count -ne 1) {
    throw 'CaptureReplayCore must contain only the standalone GoopCaptureReplayCore'
}
$common += Members1210 (GoopType1210 ReplayApply EtgMultiplayerPlugin) 'BuildGoopCaptureDefinitions NoteGoopCaptureDefinitionsBuilt BroadcastGoopCaptureDefinitions'
$capture = Members1210 $core @'
goopInvalidDrops goopDefinitionsDirty goopDefinitionTableBytes goopDefinitionResendPending goopDefinitionTableNeed
InvalidDrops DefinitionsDirty DefinitionResendPending DefinitionTableNeed RejectInvalid AcceptDefinitions
ClearDefinitionNeed RequireDefinitions InvalidateDefinitions PrepareDefinitions BroadcastDefinitions
ClearDefinitionResend RequestDefinitionResend
'@
$units = @((Join-Path $root 'src/Networking/EtgMultiplayerGoopWire.cs'), (Join-Path $g 'EtgMultiplayerCompatCustomGoop.cs'))
$fixture = @'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;

namespace UnityEngine {
    static class Time { public static float unscaledTime; public static int frameCount; }
    static class Resources {
        public static GoopDefinition[] assets; public static int scans;
        public static T[] FindObjectsOfTypeAll<T>() { scans++; return (T[])(object)assets; }
    }
}
namespace UnityEngine.SceneManagement {
    static class SceneManager { public static int scene=1; public static int GetActiveScene() { return scene; } }
}
// Native asset and scene boundaries only. The wire and compatibility registry are not stubs.
public class GameActorEffect {
    public string effectIdentifier; public bool AffectsPlayers,AffectsEnemies;
    public int resistanceType,stackMode; public float duration,maxStackedDuration;
}
public class GameActorSpeedEffect : GameActorEffect { public float SpeedMultiplier,CooldownMultiplier; public bool OnlyAffectPlayerWhenGrounded; }
public class GameActorHealthEffect : GameActorEffect { public float DamagePerSecondToEnemies; public bool ignitesGoops; }
public class GameActorFireEffect : GameActorHealthEffect { public bool IsGreenFire; }
public class GameActorCharmEffect : GameActorEffect {}
public class GameActorCheeseEffect : GameActorEffect { public float CheeseAmount,CheeseGoopRadius; public GoopDefinition CheeseGoop; }
public class GoopDefinition {
    public string name;
    public float lifespan,fadePeriod,lifespanRadialReduction,damageToPlayers,delayBeforeDamageToPlayers,damagePerSecondtoEnemies,
        igniteSpreadTime,selfIgniteDelay,ignitedLifetime,playerStepsLifetime,fireDamageToPlayer,fireDamagePerSecondToEnemies,
        electrifiedDamageToPlayer,electrifiedDamagePerSecondToEnemies,electrifiedTime,freezeLifespan,freezeSpreadTime,PercentAmmoDrainPerSecond;
    public bool usesLifespan,damagesPlayers,damagesEnemies,isOily,eternal,CanBeIgnited,SelfIgnites,ignitionChangesLifetime,
        playerStepsChangeLifetime,fireBurnsEnemies,CanBeElectrified,CanBeFrozen,UsesGreenFire,AppliesSpeedModifier,
        AppliesSpeedModifierContinuously,AppliesDamageOverTime,DrainsAmmo,AppliesCharm,AppliesCheese;
    public int damageTypes;
    public GameActorFireEffect fireEffect; public GameActorSpeedEffect SpeedModifierEffect;
    public GameActorHealthEffect HealthModifierEffect; public GameActorCharmEffect CharmModifierEffect;
    public GameActorCheeseEffect CheeseModifierEffect;
    public class GoopDamageTypeInteraction { public int damageType,ignitionMode; public bool electrifiesGoop,freezesGoop; }
    public List<GoopDamageTypeInteraction> goopDamageTypeInteractions;
}
public class DeadlyDeadlyGoopManager { public GoopDefinition goopDefinition; }
static class StaticReferenceManager { public static List<DeadlyDeadlyGoopManager> AllGoops; }

namespace EtgMultiplayer {
internal sealed class EtgMultiplayerGoopState {
    /*STATE*/
    internal int arms; internal void ArmKeepingThrottle() { arms++; }
}
internal sealed class GoopCaptureReplayCore { /*CAPTURE*/ }
public partial class EtgMultiplayerPlugin {
    /*COMMON*/
    /*PRODUCT*/
    const byte ProtocolRevision=255;
    bool sessionStarted,hosting; uint clientGoopBaselineId;
    readonly Dictionary<long,object> clientGoopBaselineParts=new Dictionary<long,object>();
    readonly List<byte[]> sent=new List<byte[]>(); readonly List<string> logs=new List<string>();
    int needs,replays;
    void BroadcastWorldPacket(byte[] b) { sent.Add(b); }
    void LogBoth(string message) { logs.Add(message); }
    void NoteGoopDefinitionNeed() { needs++; goopState.Capture.RequireDefinitions(); }
    void RequestGoopReplay(string reason) {
        Check(reason=="baseline-begin-missing" && goopState.arms==replays+1
            && !goopState.Capture.DefinitionTableNeed && goopState.goopDefinitionTablesReceived>0,"post-accept replay ordering");
        replays++;
    }
    static int checks;
    static readonly List<string> values=new List<string>();
    static void Check(bool ok,string name) { if(!ok)throw new InvalidOperationException(name); checks++; }
    static GoopDefinition Def(string n,float v=0) { return new GoopDefinition { name=n,damageToPlayers=v }; }
    static EtgMultiplayerPlugin Peer(bool host) {
        var p=new EtgMultiplayerPlugin { hosting=host }; p.goopState.goopCustomRegistry=new CompatCustomGoopRegistry(); return p;
    }
    static void Trace(ulong x) { values.Add(x.ToString("X16")); }
    static void Fingerprints() {
        Check(GoopDefinitionFingerprint(null)==0,"null");
        var a=Def("oil"); ulong plain=GoopDefinitionFingerprint(a); Trace(plain);
        int n=1;
        foreach(var f in typeof(GoopDefinition).GetFields().OrderBy(x=>x.Name,StringComparer.Ordinal)) {
            var d=Def("oil");
            if(f.FieldType==typeof(bool)) f.SetValue(d,true);
            else if(f.FieldType==typeof(float)) f.SetValue(d,0.375f*n);
            else if(f.FieldType==typeof(int)) f.SetValue(d,19*n);
            else if(typeof(GameActorEffect).IsAssignableFrom(f.FieldType)) {
                var effect=(GameActorEffect)Activator.CreateInstance(f.FieldType);
                effect.effectIdentifier="效果"+n; effect.AffectsPlayers=true; effect.duration=12.75f;
                f.SetValue(d,effect);
            } else continue;
            ulong h=GoopDefinitionFingerprint(d); Check(h!=0 && h!=plain,"fingerprint "+f.Name); Trace(h); n++;
        }
        a.damageToPlayers=BitConverter.ToSingle(BitConverter.GetBytes(0x80000000u),0);
        Check(GoopDefinitionFingerprint(a)!=plain,"raw signed zero"); Trace(GoopDefinitionFingerprint(a));
        var x1=Def("one"); var x2=Def("two"); x1.CheeseModifierEffect=new GameActorCheeseEffect { CheeseGoop=x1 };
        ulong self=GoopDefinitionFingerprint(x1); Check(self!=0,"self cycle"); Trace(self);
        x1.CheeseModifierEffect.CheeseGoop=x2; x2.CheeseModifierEffect=new GameActorCheeseEffect { CheeseGoop=x1 };
        ulong pair=GoopDefinitionFingerprint(x1); Check(pair!=0 && pair!=self,"two-node cycle"); Trace(pair);
        ulong custom=GoopDefinitionFingerprint(x1,false); x2.name="renamed";
        Check(GoopDefinitionFingerprint(x1)!=pair && GoopDefinitionFingerprint(x1,false)==custom,"linked names are optional"); Trace(custom);
        var first=Def("0"); var last=first;
        for(int i=1;i<64;i++) { last.CheeseModifierEffect=new GameActorCheeseEffect { CheeseGoop=Def(i.ToString()) }; last=last.CheeseModifierEffect.CheeseGoop; }
        Check(GoopDefinitionFingerprint(first)!=0,"64-node chain"); last.CheeseModifierEffect=new GameActorCheeseEffect { CheeseGoop=Def("65") };
        Check(GoopDefinitionFingerprint(first)==0 && GoopDefinitionFingerprint(Def("oil"))==plain,"65 nodes clear scratch");
        var interactions=new List<GoopDefinition.GoopDamageTypeInteraction>();
        interactions.Add(null); interactions.Add(new GoopDefinition.GoopDamageTypeInteraction { damageType=3,freezesGoop=true,ignitionMode=2 });
        a.goopDamageTypeInteractions=interactions; ulong ordered=GoopDefinitionFingerprint(a); Trace(ordered); interactions.Reverse();
        Check(GoopDefinitionFingerprint(a)!=ordered,"interaction order");
        while(interactions.Count<64) interactions.Add(null);
        Check(GoopDefinitionFingerprint(a)!=0,"64 interactions"); interactions.Add(null); Check(GoopDefinitionFingerprint(a)==0,"65 interactions");
    }
    static void CatalogAndReplay() {
        var h=Peer(true); var c=Peer(false); var a=Def("oil",1); var b=Def("oil",2);
        var other=Def("water",5); var late=Def("late",3);
        var ha=Def("local-A",7); var cb=Def("本地-B",7);
        Check(h.goopState.goopCustomRegistry.Register("demo:custom",ha) && c.goopState.goopCustomRegistry.Register("demo:custom",cb),"custom registrations");
        Resources.assets=new[]{a,b};
        StaticReferenceManager.AllGoops=new List<DeadlyDeadlyGoopManager>{null,new DeadlyDeadlyGoopManager{goopDefinition=a},
            new DeadlyDeadlyGoopManager{goopDefinition=other}};
        h.TickGoopDefinitions(); Check(Resources.scans==0,"pre-session gate");
        h.sessionStarted=c.sessionStarted=true; Time.frameCount=1;
        h.TickGoopDefinitions(); Check(Resources.scans==1 && GoopNamedDefinitionCache["oil"].Count==2,"resource/manager deduplication");
        Check(ResolveGoopDefinition("water")==other,"manager-only");
        Check(ResolveGoopDefinition("oil")==null && goopDefinitionCatalogRefreshPending,"ambiguous bare name");
        Check(ResolveGoopDefinition("oil",GoopDefinitionFingerprint(a))==a
            && ResolveGoopDefinition("oil",GoopDefinitionFingerprint(b))==b,"exact identity");
        Check(ResolveGoopDefinition("compat:demo:custom")==null,"no vanilla resolution for reserved keys");
        Check(h.GoopDefinitionIndexFor(a)==0 && h.GoopDefinitionIndexFor(b)==1 && h.GoopDefinitionIndexFor(ha)==2
            && h.GoopDefinitionIndexFor(late)==3 && h.GoopDefinitionIndexFor(a)==0,"registration indices");
        Check(c.goopState.goopDefinitions.Count==0,"per-session registration");
        h.TickGoopDefinitions(); Check(h.sent.Count==1 && h.goopState.goopDefinitionTablesBuilt==1 && h.goopState.goopDefinitionTablesSent==1,"host publication");
        byte[] bytes=h.sent[0]; values.Add(Convert.ToBase64String(bytes)); List<GoopDefinitionWire> entries; GoopWireError err;
        Check(GoopWire.ValidateDefinitions(bytes,ProtocolRevision,out entries,out err) && entries.Count==4
            && entries[0].name=="oil" && entries[1].name=="oil" && entries[0].contentHash!=entries[1].contentHash
            && entries[2].name=="compat:demo:custom" && entries[3].index==3,"wire identities");
        h.TickGoopDefinitions(); h.goopState.Capture.RequestDefinitionResend(); h.TickGoopDefinitions();
        Check(h.sent.Count==2 && Object.ReferenceEquals(h.sent[0],h.sent[1]) && h.goopState.goopDefinitionResends==1
            && h.goopState.goopDefinitionTablesBuilt==1 && !h.goopState.Capture.DefinitionResendPending,"cached retransmission");
        c.clientGoopBaselineParts.Add(1,new object()); c.HandleGoopDefinitions(bytes);
        Check(c.replays==1 && c.GoopDefinitionByIndex(0)==a && c.GoopDefinitionByIndex(1)==b
            && c.GoopDefinitionByIndex(2)==cb && c.GoopDefinitionByIndex(3)==null && c.GoopDefinitionByIndex(4)==null,"received slots and replay");
        Check(c.goopState.goopDefinitionResolveMisses==1 && c.logs.Count==1 && c.logs[0].Contains("UNRESOLVED"),"unresolved counted once");
        Check(c.goopState.goopDefinitionByName["oil"]==b,"same-name by-name insertion order");
        Resources.assets=new[]{a,b,late}; Time.unscaledTime=1.999f; c.TickGoopDefinitions();
        Check(Resources.scans==1 && c.GoopDefinitionByIndex(3)==null,"retry before two seconds");
        Time.unscaledTime=2f; c.TickGoopDefinitions();
        Check(Resources.scans==2 && c.GoopDefinitionByIndex(3)==late && c.GoopDefinitionByIndex(2)==cb,"retry exactly at two seconds; custom remains bound");
        Time.unscaledTime=20f; c.TickGoopDefinitions(); Check(Resources.scans==2,"no pending demand");
        a.damageToPlayers=91; Check(c.GoopDefinitionByIndex(0)==a,"within frame uses verified identity"); Time.frameCount++;
        Check(c.GoopDefinitionByIndex(0)==null && goopDefinitionCatalogRefreshPending,"next-frame mutation refused");
        a.damageToPlayers=1; Time.frameCount++; UnityEngine.SceneManagement.SceneManager.scene++;
        c.TickGoopDefinitions(); Check(Resources.scans==3 && c.GoopDefinitionByIndex(0)==a,"scene refresh");
        c.clientGoopBaselineId=17; c.HandleGoopDefinitions(bytes); Check(c.replays==1 && c.goopState.goopDefinitionTablesReceived==2,"known Begin not requested");
        ulong accepted=c.goopState.goopReceivedDefinitionKeys[2].Content; cb.damageToPlayers=8;
        c.HandleGoopDefinitions(bytes); Check(c.goopState.goopDefinitionTablesReceived==2 && c.goopState.goopDefinitionMismatches==1
            && c.needs==1 && c.goopState.goopReceivedDefinitionKeys[2].Content==accepted && c.GoopDefinitionByIndex(2)==null,"custom mismatch does not replace table");
        Check(c.GoopDefinitionIndexFor(cb)==0xFFFF,"changed custom cannot fall back to asset name");
        c.clientGoopBaselineId=0; var corrupt=(byte[])bytes.Clone(); corrupt[0]^=255; c.HandleGoopDefinitions(corrupt);
        Check(c.replays==1 && c.goopState.Capture.InvalidDrops==1 && c.needs==2,"invalid packet cannot schedule replay");
        var unregistered=Peer(false); unregistered.HandleGoopDefinitions(bytes);
        Check(unregistered.GoopDefinitionByIndex(2)==null && unregistered.GoopDefinitionByIndex(3)==late
            && unregistered.goopState.goopDefinitionResolveMisses==1 && unregistered.logs[0].Contains("UNREGISTERED"),"missing custom retains slot");
        var small=Peer(true); small.GoopDefinitionIndexFor(a); var shortTable=small.BuildGoopDefinitionTable(); c.HandleGoopDefinitions(shortTable);
        Check(c.goopState.goopDefinitions.Count==4 && c.goopState.Capture.InvalidDrops==2 && c.replays==1,"shrinking table refused");
        var full=Peer(true); var first=Def("slot0");
        for(ushort i=0;i<GoopWire.MaxDefinitions;i++) Check(full.GoopDefinitionIndexFor(i==0?first:Def("slot"+i))==i,"host index "+i);
        Check(full.GoopDefinitionIndexFor(Def("one too many"))==0xFFFF && full.GoopDefinitionIndexFor(first)==0
            && full.goopState.goopDefinitions.Count==GoopWire.MaxDefinitions,"overflow sentinel; existing index survives");
        Check(full.GoopDefinitionIndexFor(null)==0xFFFF && h.GoopDefinitionIndexFor(Def(new string('界',22)))==0xFFFF,"null/UTF8 cap");
    }
    public static string Run() { Fingerprints(); CatalogAndReplay(); return checks+"|"+string.Join(";",values.ToArray()); }
} }
'@
$fixture = $fixture.Replace('/*STATE*/',($state -join [char]10)).Replace('/*CAPTURE*/',($capture -join [char]10)).Replace('/*COMMON*/',($common -join [char]10))
$before = Invoke-H2Fixture W1210Before ($fixture.Replace('/*PRODUCT*/',(($previous.Members | ForEach-Object ToString) -join [char]10))) $units -Library
$after = Invoke-H2Fixture W1210After ($fixture.Replace('/*PRODUCT*/',($bridge -join [char]10))) ($units + (Join-Path $g $defs)) -Library
if ($before -cne $after) { throw 'Changed fingerprint bits, wire bytes or case count versus 53747c4af228' }
$checks,$trace = $after.Split('|')
"W12-10 PASS: baseline/current checks=$checks/$checks; matching fingerprint/wire vectors=$($trace.Split(';').Count); C#5, memory only, nativeUnityExecution=false"
