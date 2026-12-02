#requires -Version 7.0
param([string]$GameDirectory = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)), [string]$OutputDirectory)
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-boss-assembly-behavior-'
try {
    $product = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../src/EtgMultiplayerBossAssembly.cs'))
    $members = foreach ($name in 'BossAssemblyBehaviorPrefix', 'BossAssemblyHolding') {
        $match = [regex]::Matches($product, "(?ms)^        (?:public static|private) bool $name\([^)]*\)\s*\{.*?^        \}")
        if ($match.Count -ne 1) { throw "Expected one product method: $name" }
        $match[0].Value
    }
    $fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

public class HealthHaver {
    public bool IsBoss;
    public float GetCurrentHealth() { return GetMaxHealth(); }
    public float GetMaxHealth() { return 100f; }
}
public class RoomHandler { }
public class AIActor {
    public RoomHandler ParentRoom;
    public HealthHaver healthHaver;
    public T GetComponent<T>() where T : class { return null; }
    public int GetInstanceID() { return 1; }
}
public class SpecificIntro { public bool IsIntroFinished; }
public class MetalGearRatIntroDoer : SpecificIntro { }
public class AdvancedDraGunIntroDoer : SpecificIntro { }
public class MegalichIntroDoer : SpecificIntro { }
public class InfinilichIntroDoer : SpecificIntro { }
public class HelicopterIntroDoer : SpecificIntro { }
public class GenericIntroDoer { public bool isRunning, m_isRunning, walkIn; }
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
    static readonly FieldInfo GenericIntroIsRunningField = typeof(GenericIntroDoer).GetField("isRunning");
    static readonly FieldInfo GenericIntroWalkInField = typeof(GenericIntroDoer).GetField("walkIn");
    readonly HashSet<int> hostTriggeredBossIntros = new HashSet<int>();
    bool sessionStarted = true, IsClient;
    class BossAssembly { public int phase; public RoomHandler room = new RoomHandler(); }
    readonly BossAssembly gate = new BossAssembly();
    BossAssembly GetBossAssembly(RoomHandler room) { return room == gate.room ? gate : null; }
    // PRODUCT_METHODS
    static void Frame(string name, AIActor actor, bool allow) {
        var spec = new BehaviorSpeculator(actor);
        spec.Update();
        if (spec.updates != (allow ? 1 : 0)) throw new Exception(name + ": wrong Update decision");
        Console.WriteLine("PASS " + name);
    }
    public static int Main() {
        new Harmony("etgm.tests.boss-assembly-behavior").Patch(AccessTools.Method(typeof(BehaviorSpeculator), "Update"),
            prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "BossAssemblyBehaviorPrefix"));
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
        Console.WriteLine("BehaviorSpeculator.GetComponent calls during Update: " + BehaviorSpeculator.lookups);
        return BehaviorSpeculator.lookups == 0 ? 0 : 1;
    }
}
'@
    $source = Join-Path $run.Scratch 'BossAssemblyBehavior.cs'
    [IO.File]::WriteAllText($source, $fixture.Replace('// PRODUCT_METHODS', ($members -join "`n")))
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
} finally { Remove-OfflineFixtureScratch $run }
