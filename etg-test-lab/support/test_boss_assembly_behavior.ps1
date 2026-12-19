#requires -Version 7.0
param([string]$GameDirectory = (Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))), [string]$OutputDirectory)
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-boss-assembly-behavior-'
try {
    $product = [IO.File]::ReadAllText((Resolve-EtgmSrc (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'EtgMultiplayerBossAssembly.cs'))
    $members = foreach ($name in 'BossAssemblyBehaviorPrefix', 'BossAssemblyHolding', 'HostSpecificIntroEndPostfix', 'HostHelicopterIntroEndPostfix') {
        $match = [regex]::Matches($product, "(?ms)^        (?:public static|private) (?:bool|void) $name\([^)]*\)\s*\{.*?^        \}")
        if ($match.Count -ne 1) { throw "Expected one product method: $name" }
        $match[0].Value
    }
    $hooks = [regex]::Matches($product, '(?ms)^            harmony.Patch\(AccessTools.Method\(typeof\(BehaviorSpeculator\), "Update"\).*?(?=^            System.Reflection.MethodInfo heliSeekUpdate)')
    if ($hooks.Count -ne 1) { throw 'Expected one behavior/intro hook registration block.' }
    $fixture = @'
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;

public class HealthHaver {
    public bool IsBoss;
    public float health = 100f;
    public float GetCurrentHealth() { return health; }
    public float GetMaxHealth() { return 100f; }
}
public class RoomHandler { }
public class AIActor {
    public RoomHandler ParentRoom;
    public HealthHaver healthHaver;
    public SpecificIntroDoer specific;
    public GenericIntroDoer generic;
    public T GetComponent<T>() where T : class { return specific as T ?? generic as T; }
    public int GetInstanceID() { return 1; }
}
public class SpecificIntroDoer {
    public int endCalls;
    public bool animating;
    public virtual bool IsIntroFinished { get { return true; } }
    public virtual void CompleteAnimation() { animating = false; }
    [MethodImpl(MethodImplOptions.NoInlining)] public virtual void EndIntro() { endCalls++; }
}
public class MetalGearRatIntroDoer : SpecificIntroDoer {
    private bool m_isFinished;
    public override bool IsIntroFinished { get { return m_isFinished; } }
    public override void CompleteAnimation() { base.CompleteAnimation(); m_isFinished = true; }
    [MethodImpl(MethodImplOptions.NoInlining)] public override void EndIntro() { animating = false; endCalls++; }
}
public class MegalichIntroDoer : SpecificIntroDoer {
    private bool m_isFinished;
    public override bool IsIntroFinished { get { return m_isFinished; } }
    public override void CompleteAnimation() { base.CompleteAnimation(); m_isFinished = true; }
    [MethodImpl(MethodImplOptions.NoInlining)] public override void EndIntro() { animating = false; endCalls++; }
}
public class InfinilichIntroDoer : SpecificIntroDoer {
    private bool m_isFinished;
    public override bool IsIntroFinished { get { return m_isFinished; } }
    public override void CompleteAnimation() { base.CompleteAnimation(); m_isFinished = true; }
    [MethodImpl(MethodImplOptions.NoInlining)] public override void EndIntro() { animating = false; endCalls++; }
}
public class AdvancedDraGunIntroDoer : SpecificIntroDoer {
    private bool m_isFinished;
    public override bool IsIntroFinished { get { return m_isFinished; } }
    public override void CompleteAnimation() { base.CompleteAnimation(); m_isFinished = true; }
    [MethodImpl(MethodImplOptions.NoInlining)] public override void EndIntro() { m_isFinished = true; endCalls++; }
}
public class HelicopterIntroDoer : SpecificIntroDoer {
    public bool m_isFinished;
    public override bool IsIntroFinished { get { return m_isFinished && base.IsIntroFinished; } }
    public override void CompleteAnimation() { base.CompleteAnimation(); m_isFinished = true; }
}
public class GenericIntroDoer {
    public bool m_isRunning, m_hasTriggeredWalkIn;
    private readonly SpecificIntroDoer m_specificIntroDoer;
    public int ends;
    public GenericIntroDoer(SpecificIntroDoer specific) { m_specificIntroDoer = specific; }
    public void Begin() { m_hasTriggeredWalkIn = true; m_isRunning = true; m_specificIntroDoer.animating = true; }
    public void Skip() { m_specificIntroDoer.EndIntro(); }
    [MethodImpl(MethodImplOptions.NoInlining)] public void EndSequence(bool isChildSequence = false) {
        if (m_specificIntroDoer != null) m_specificIntroDoer.EndIntro();
        m_isRunning = false;
        ends++;
    }
}
public class BehaviorSpeculator {
    private readonly AIActor m_aiActor;
    public static int lookups;
    public int updates;
    public BehaviorSpeculator(AIActor actor) { m_aiActor = actor; }
    public T GetComponent<T>() where T : class { lookups++; return m_aiActor as T; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() { updates++; }
}
public class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance;
    readonly HashSet<int> hostTriggeredBossIntros = new HashSet<int>();
    int heliWalkInPendingId, heliWalkInPendingFrames;
    static int checks, failures;
    bool sessionStarted = true, IsClient;
    class BossAssembly { public int phase; public RoomHandler room = new RoomHandler(); }
    readonly BossAssembly gate = new BossAssembly();
    BossAssembly GetBossAssembly(RoomHandler room) { return room == gate.room ? gate : null; }
    AIActor boundBoss;
    void BindDifficultyBossOnFirstActive(AIActor actor) { boundBoss = actor; }
    // PRODUCT_METHODS
    static void Check(bool condition, string name) {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }
    static void Frame(string name, AIActor actor, bool allow) {
        var spec = new BehaviorSpeculator(actor);
        if (Instance != null) Instance.boundBoss = null;
        spec.Update();
        Check(spec.updates == (allow ? 1 : 0), name);
        if (!allow) Check(Instance.boundBoss == null, name + " does not bind a held boss");
    }
    void ExerciseIntro(Type type, bool skip, bool remoteTriggered) {
        string name = type.Name + (skip ? " skip" : " natural") + (remoteTriggered ? " remote" : " host");
        var specific = (SpecificIntroDoer)Activator.CreateInstance(type);
        var actor = new AIActor { ParentRoom = gate.room, healthHaver = new HealthHaver { IsBoss = true }, specific = specific };
        var generic = actor.generic = new GenericIntroDoer(specific);
        gate.phase = 2;
        hostTriggeredBossIntros.Clear();
        Frame(name + " before start waits", actor, false);
        if (remoteTriggered) hostTriggeredBossIntros.Add(actor.GetInstanceID());
        generic.m_hasTriggeredWalkIn = true;
        Frame(name + " walk-in before delayed start waits", actor, false);
        generic.Begin();
        Frame(name + " playing waits", actor, false);
        if (skip) {
            generic.Skip();
            if (specific is HelicopterIntroDoer) {
                Check(!specific.IsIntroFinished, name + " inherited EndIntro does not finish voice-over");
                Frame(name + " camera outro waits", actor, false);
            } else {
                Check(specific.IsIntroFinished, name + " EndIntro marks finished");
                Check(specific.animating == (specific is AdvancedDraGunIntroDoer), name + " native coroutine behavior retained");
            }
        } else {
            specific.CompleteAnimation();
            Frame(name + " animation finished allows AI", actor, true);
        }
        generic.EndSequence();
        Check(specific.IsIntroFinished && !generic.m_isRunning, name + " sequence finished");
        Check(specific.endCalls == (skip ? 2 : 1) && generic.ends == 1, name + " native cleanup retained");
        Check(actor.healthHaver.health == 100f, name + " full health retained");
        Frame(name + " complete allows AI", actor, true);
        Check(boundBoss == actor, name + " binds the active boss");
        generic.EndSequence();
        Frame(name + " repeated completion allows AI", actor, true);
        gate.phase = 1;
        Frame(name + " boarding still holds completed intro", actor, false);
        gate.phase = 2;
    }
    public static int Main() {
        var harmony = new Harmony("etgm.tests.boss-assembly-behavior");
        Type hooks = typeof(EtgMultiplayerPlugin);
        // PRODUCT_HOOKS
        var p = Instance = new EtgMultiplayerPlugin();
        var actor = new AIActor { ParentRoom = p.gate.room };
        Frame("no cached actor", null, true);
        Frame("no health", actor, true);
        actor.healthHaver = new HealthHaver();
        Frame("ordinary enemy in held room", actor, true);
        actor.healthHaver.IsBoss = true;
        p.IsClient = true; Frame("client boss in held room", actor, true); p.IsClient = false;
        p.sessionStarted = false; Frame("no session boss in held room", actor, true); p.sessionStarted = true;
        for (int phase = 0; phase <= 2; phase++) {
            p.gate.phase = phase;
            Frame("host boss phase " + phase, actor, phase == 2);
        }
        Type[] types = { typeof(MetalGearRatIntroDoer), typeof(MegalichIntroDoer), typeof(InfinilichIntroDoer),
            typeof(HelicopterIntroDoer), typeof(AdvancedDraGunIntroDoer) };
        foreach (Type type in types) {
            foreach (bool skip in new[] { false, true })
                foreach (bool remote in new[] { false, true }) p.ExerciseIntro(type, skip, remote);
            for (int mode = 0; mode < 3; mode++) {
                var specific = (SpecificIntroDoer)Activator.CreateInstance(type);
                var generic = new GenericIntroDoer(specific);
                var inactiveActor = new AIActor { ParentRoom = p.gate.room, healthHaver = new HealthHaver { IsBoss = true }, specific = specific };
                p.sessionStarted = mode != 0;
                p.IsClient = mode == 1;
                Instance = mode == 2 ? null : p;
                Frame(type.Name + " inactive mode " + mode + " allows native AI", inactiveActor, true);
                generic.Begin();
                generic.Skip();
                generic.EndSequence();
                Check(specific.IsIntroFinished == (specific is AdvancedDraGunIntroDoer),
                    type.Name + " inactive mode " + mode + " preserves native finish flag");
                Check(specific.endCalls == 2 && generic.ends == 1,
                    type.Name + " inactive mode " + mode + " retains cleanup");
            }
            Instance = p; p.sessionStarted = true; p.IsClient = false;
        }
        Check(Harmony.GetPatchInfo(AccessTools.DeclaredMethod(typeof(AdvancedDraGunIntroDoer), "EndIntro")) == null,
            "advanced dragun EndIntro has no completion patch");
        Check(Harmony.GetPatchInfo(AccessTools.DeclaredMethod(typeof(SpecificIntroDoer), "EndIntro")) == null,
            "base EndIntro has no completion patch");
        actor.specific = new SpecificIntroDoer();
        actor.generic = new GenericIntroDoer(actor.specific);
        actor.generic.Begin(); actor.generic.Skip(); actor.generic.EndSequence();
        Check(actor.specific.endCalls == 2, "unrelated intro retains native cleanup");
        Frame("unrelated boss unaffected", actor, true);
        actor.specific = new HelicopterIntroDoer(); actor.generic = null;
        actor.healthHaver.health = 99f;
        Frame("existing damaged helicopter path retained", actor, true);
        p.gate.phase = 1;
        Frame("damaged helicopter still obeys boarding", actor, false);
        p.gate.phase = 2;
        // B4: Remote-triggered full-health Agunim with m_hasTriggeredWalkIn = true and m_isRunning = false
        // holds during the 2-frame delayed startup window, then releases so it does not freeze forever.
        var stuckHeli = new HelicopterIntroDoer();
        var stuckActor = new AIActor { ParentRoom = p.gate.room, healthHaver = new HealthHaver { IsBoss = true }, specific = stuckHeli };
        stuckActor.generic = new GenericIntroDoer(stuckHeli) { m_hasTriggeredWalkIn = true, m_isRunning = false };
        p.hostTriggeredBossIntros.Clear();
        p.heliWalkInPendingId = 0; p.heliWalkInPendingFrames = 0;
        for (int f = 0; f < 5; f++) Frame("host-only walk-in without EndSequence stays held #" + f, stuckActor, false);
        p.hostTriggeredBossIntros.Add(stuckActor.GetInstanceID());
        for (int f = 1; f <= 3; f++) Frame("remote walk-in startup window holds frame " + f, stuckActor, false);
        Frame("remote walked-in full-health helicopter fallback releases after delayed window", stuckActor, true);
        for (int frame = 0; frame < 8; frame++)
            Frame("remote walked-in fallback remains released frame " + frame, stuckActor, true);
        Check(p.heliWalkInPendingFrames == 4, "remote walk-in counter saturates at release threshold");
        p.gate.phase = 1;
        Frame("remote walked-in fallback still obeys boarding", stuckActor, false);
        p.gate.phase = 2;
        stuckActor.generic.m_isRunning = true;
        Frame("remote walk-in resets once m_isRunning starts", stuckActor, false);
        Check(p.heliWalkInPendingId == 0 && p.heliWalkInPendingFrames == 0, "remote walk-in counter cleared when running");
        new GenericIntroDoer(null).EndSequence();
        Console.WriteLine("BehaviorSpeculator.GetComponent calls during Update: " + BehaviorSpeculator.lookups);
        Check(BehaviorSpeculator.lookups == 0, "Update uses cached actor");
        Console.WriteLine("CHECKS " + checks + " FAILURES " + failures);
        return failures == 0 ? 0 : 1;
    }
}
'@
    $source = Join-Path $run.Scratch 'BossAssemblyBehavior.cs'
    $candidate = $fixture.Replace('// PRODUCT_METHODS', ($members -join "`n")).Replace('// PRODUCT_HOOKS', $hooks[0].Value)
    [IO.File]::WriteAllText($source, $candidate)
    $core = Join-Path $GameDirectory 'BepInEx/core'
    foreach ($file in '0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll') {
        Copy-Item -LiteralPath (Join-Path $core $file) -Destination $run.Scratch
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $run.Scratch 'BossAssemblyBehavior.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler @('/nologo', '/langversion:5', '/r:0Harmony.dll', "/out:$exe", $source) 'compile'
    if ($compile.ExitCode -ne 0) { throw $compile.Text }
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    $test.Text
    if ($test.ExitCode -ne 0) { throw 'Boss assembly behavior regression failed.' }
    $mutations = @(
        foreach ($type in 'MetalGearRatIntroDoer', 'MegalichIntroDoer', 'InfinilichIntroDoer') {
            $remaining = @('MetalGearRatIntroDoer', 'MegalichIntroDoer', 'InfinilichIntroDoer') | Where-Object { $_ -ne $type }
            @{
                Name = "missing-$type-hook"
                Before = 'new Type[] { typeof(MetalGearRatIntroDoer), typeof(MegalichIntroDoer), typeof(InfinilichIntroDoer) }'
                After = 'new Type[] { ' + (($remaining | ForEach-Object { "typeof($_)" }) -join ', ') + ' }'
                Expected = "FAIL $type skip host EndIntro marks finished"
            }
        }
        @{
            Name = 'missing-helicopter-completion'
            Before = 'if (intro != null) intro.m_isFinished = true;'
            After = 'if (intro != null) intro.m_isFinished = false;'
            Expected = 'FAIL HelicopterIntroDoer skip host complete allows AI'
        }
        @{
            Name = 'walk-in-is-not-completion'
            Before = 'if (heliIntro != null && !heliIntro.IsIntroFinished)'
            After = 'if (heliIntro != null && !heliIntro.IsIntroFinished && !plugin.hostTriggeredBossIntros.Contains(___m_aiActor.GetInstanceID()))'
            Expected = 'FAIL HelicopterIntroDoer skip remote walk-in before delayed start waits'
        }
        @{
            Name = 'unfinished-multiphase-allowed'
            Before = 'if (ratIntro != null && !ratIntro.IsIntroFinished) return false;'
            After = ''
            Expected = 'FAIL MetalGearRatIntroDoer skip host playing waits'
        }
        @{
            Name = 'completion-leaks-offline'
            Before = 'if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;'
            After = 'if (plugin == null || plugin.IsClient) return;'
            Expected = 'FAIL MetalGearRatIntroDoer inactive mode 0 preserves native finish flag'
        }
        @{
            Name = 'completion-leaks-client'
            Before = 'if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return;'
            After = 'if (plugin == null || !plugin.sessionStarted) return;'
            Expected = 'FAIL HelicopterIntroDoer inactive mode 1 preserves native finish flag'
        }
        @{
            Name = 'missing-walkin-fallback'
            Before = 'return plugin.heliWalkInPendingFrames >= 4;'
            After = 'return false;'
            Expected = 'FAIL remote walked-in full-health helicopter fallback releases after delayed window'
        }
        @{
            Name = 'unsaturated-walkin-counter'
            Before = 'if (plugin.heliWalkInPendingFrames < 4) plugin.heliWalkInPendingFrames++;'
            After = 'plugin.heliWalkInPendingFrames++;'
            Expected = 'FAIL remote walk-in counter saturates at release threshold'
        }
        @{
            Name = 'walkin-release-too-early'
            Before = 'return plugin.heliWalkInPendingFrames >= 4;'
            After = 'return plugin.heliWalkInPendingFrames >= 3;'
            Expected = 'FAIL remote walk-in startup window holds frame 3'
        }
    )
    foreach ($mutation in $mutations) {
        if (-not $candidate.Contains($mutation.Before)) { throw "Missing mutation target: $($mutation.Name)" }
        [IO.File]::WriteAllText($source, $candidate.Replace($mutation.Before, $mutation.After))
        $compile = Invoke-OfflineFixtureProcess $run $compiler @('/nologo', '/langversion:5', '/r:0Harmony.dll', "/out:$exe", $source) ($mutation.Name + '-compile')
        if ($compile.ExitCode -ne 0) { throw $compile.Text }
        $negative = Invoke-OfflineFixtureProcess $run $exe @() $mutation.Name
        if ($negative.ExitCode -eq 0 -or -not $negative.Text.Contains($mutation.Expected)) {
            throw "Counterexample not detected: $($mutation.Name)"
        }
        Write-Output "PASS rejected $($mutation.Name)"
    }
} finally { Remove-OfflineFixtureScratch $run }
