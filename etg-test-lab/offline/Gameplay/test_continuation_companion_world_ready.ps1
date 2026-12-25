#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))

$worldReadySource = Get-Content -LiteralPath (Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerCompanionWorldReady.cs') -Raw
$admissionSource = Get-Content -LiteralPath (Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerCompanionAdmission.cs') -Raw

# Mandatory negative control (static): NO exception swallowing in companion world-ready guard!
if ($worldReadySource -match '\bcatch\b') {
    throw 'NEGATIVE CONTROL FAILED: EtgMultiplayerCompanionWorldReady.cs must not swallow exceptions with catch'
}
if ($admissionSource -notmatch 'InstallCompanionWorldReadyHooks\(h\);') {
    throw 'Expected InstallCompanionWorldReadyHooks(h) call in EtgMultiplayerCompanionAdmission.cs'
}

$worldReadyBody = $worldReadySource -replace '(?m)^using [^\r\n]+;\r?\n?', ''

$harness = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;

namespace HarmonyLib
{
    public sealed class Harmony
    {
        public readonly List<string> Patched = new List<string>();
        public void Patch(MethodInfo original, HarmonyMethod prefix = null)
        {
            if (original == null) throw new ArgumentNullException("original");
            Patched.Add(original.DeclaringType.Name + "." + original.Name + "->" + prefix.MethodName);
        }
    }
    public sealed class HarmonyMethod
    {
        public readonly string MethodName;
        public HarmonyMethod(Type type, string name) { MethodName = name; }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name)
        {
            return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
}

namespace Dungeonator
{
    public sealed class RoomHandler { }
    public sealed class DungeonData
    {
        public RoomHandler GetAbsoluteRoomFromPosition() { return new RoomHandler(); }
    }
    public sealed class Dungeon
    {
        public static bool IsGenerating;
        public DungeonData data;
    }
}

public sealed class PhysicsEngine
{
    public static bool HasInstance;
    public static PhysicsEngine Instance;
    public int Registrations;
    public void RegisterOverlappingGhostCollisionExceptions(object body)
    {
        if (body == null) throw new NullReferenceException("specRigidbody missing");
        Registrations++;
    }
}

public sealed class GameManager
{
    public static bool HasInstance;
    public static GameManager Instance;
    public bool IsLoadingLevel;
    public Dungeon Dungeon;
}

public sealed class PlayerController
{
    public bool HasSynergy = true;
    public Action<PlayerController> OnNewFloorLoaded;
    public bool HasActiveBonusSynergy() { return HasSynergy; }
    public void FireBraveOnLevelWasLoaded()
    {
        if (OnNewFloorLoaded != null) OnNewFloorLoaded(this);
    }
}

public sealed class FakeCompanionObject
{
    public bool Active = true;
    public bool InitializedWithRoom;
    public bool RegisteredPhysics;
    public void InitializeWorldSystems()
    {
        // Models native SpeculativeRigidbody.ForceRegenerate + ObjectVisibilityManager.Start + PhysicsEngine
        PhysicsEngine.Instance.RegisterOverlappingGhostCollisionExceptions(this);
        RegisteredPhysics = true;
        RoomHandler room = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition();
        if (room == null) throw new NullReferenceException("room missing");
        InitializedWithRoom = true;
    }
}

public sealed class CompanionSynergyProcessor
{
    public PlayerController Owner;
    public bool m_active;
    public FakeCompanionObject ExtantCompanion;
    public int CreateCalls;
    public int DestroyCalls;
    public int NewFloorSubscriptions;
    public bool InjectUnexpectedFault;

    private void CreateCompanion(PlayerController owner)
    {
        CreateCalls++;
        if (InjectUnexpectedFault)
            throw new InvalidOperationException("real unexpected companion fault after world ready");
        FakeCompanionObject obj = new FakeCompanionObject();
        ExtantCompanion = obj;
        obj.InitializeWorldSystems();
    }

    private void DestroyCompanion()
    {
        if (ExtantCompanion != null)
        {
            ExtantCompanion.Active = false;
            ExtantCompanion = null;
            DestroyCalls++;
        }
    }

    private void HandleNewFloor(PlayerController owner)
    {
        if (!EtgMultiplayer.EtgMultiplayerPlugin.CompanionSynergyHandleNewFloorPrefix(this, owner)) return;
        DestroyCompanion();
        CreateCompanion(owner);
    }

    private void ActivateSynergy(PlayerController owner)
    {
        owner.OnNewFloorLoaded += HandleNewFloor;
        NewFloorSubscriptions++;
        CreateCompanion(owner);
    }

    private void DeactivateSynergy()
    {
        if (Owner != null) Owner.OnNewFloorLoaded -= HandleNewFloor;
        DestroyCompanion();
    }

    public void Update()
    {
        if (!EtgMultiplayer.EtgMultiplayerPlugin.CompanionSynergyProcessorUpdatePrefix(this)) return;
        RunNativeUpdate();
    }

    public void RunNativeUpdate()
    {
        if (Owner != null && Owner.HasActiveBonusSynergy() && !m_active)
        {
            m_active = true;
            ActivateSynergy(Owner);
        }
        else if (Owner == null || (!Owner.HasActiveBonusSynergy() && m_active))
        {
            DeactivateSynergy();
            m_active = false;
        }
    }
}

public class CompanionItem
{
    public PlayerController Owner;
    public int LastTransform = -1;
    public int TransformCreateCalls;
    public FakeCompanionObject ExtantCompanion;

    private void CreateCompanion(PlayerController owner)
    {
        if (!EtgMultiplayer.EtgMultiplayerPlugin.CompanionItemCreateCompanionPrefix(this)) return;
        TransformCreateCalls++;
        LastTransform = 0;
        ExtantCompanion = new FakeCompanionObject();
        ExtantCompanion.InitializeWorldSystems();
    }

    private void HandleNewFloor(PlayerController owner)
    {
        if (!EtgMultiplayer.EtgMultiplayerPlugin.CompanionItemHandleNewFloorPrefix(this, owner)) return;
        ExtantCompanion = null;
        CreateCompanion(owner);
    }

    public void Pickup(PlayerController owner)
    {
        Owner = owner;
        owner.OnNewFloorLoaded += HandleNewFloor;
        CreateCompanion(owner);
    }

    protected void Update()
    {
        if (!EtgMultiplayer.EtgMultiplayerPlugin.CompanionItemUpdatePrefix(this)) return;
        if (Dungeon.IsGenerating || Owner == null) return;
        if (Owner.HasActiveBonusSynergy() && LastTransform != 0)
        {
            CreateCompanion(Owner);
        }
    }

    public void Tick() { Update(); }
}

public sealed class OrbitalSynergyProcessor
{
    public PlayerController Owner;
    public bool m_active;
    public int OrbitalCreateCalls;
    public FakeCompanionObject ExtantOrbital;

    public void Update()
    {
        if (!EtgMultiplayer.EtgMultiplayerPlugin.OrbitalSynergyProcessorUpdatePrefix()) return;
        if (Owner != null && Owner.HasActiveBonusSynergy() && !m_active)
        {
            m_active = true;
            OrbitalCreateCalls++;
            ExtantOrbital = new FakeCompanionObject();
            ExtantOrbital.InitializeWorldSystems();
        }
        else if (Owner == null || (!Owner.HasActiveBonusSynergy() && m_active))
        {
            ExtantOrbital = null;
            m_active = false;
        }
    }
}

$worldReadyBody

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool sessionStarted = true;
        public bool IsClient = true;
        public object currentFloorDescriptor = new object();
        public object clientLoadingFloor;
        public object activeCheckpointNativeRestore;
        public bool clientHostResumeRequired;
        public bool clientHostResumeApplied;
        public bool hostContinuationPending;
        public bool hostContinuationPrepared;
        public bool nativeFloorReadyState;
        public static int NativeFloorReadyCalls;
        public static int InputLockProbeCount;
        public static bool InputLockHeld;

        static bool NativeFloorReady(object desc)
        {
            NativeFloorReadyCalls++;
            if (InputLockHeld) InputLockProbeCount++;
            return desc != null && Instance != null && Instance.nativeFloorReadyState;
        }

        static int checks;
        static void Check(bool cond, string label)
        {
            if (!cond) throw new Exception("FAIL: " + label);
            checks++;
        }

        public static string RunAll()
        {
            checks = 0;

            // Verify hook installation binds all 3 Update methods cleanly
            var h = new Harmony();
            var p = new EtgMultiplayerPlugin();
            p.InstallCompanionWorldReadyHooks(h);
            Check(h.Patched.Count == 6
                && h.Patched[0] == "CompanionSynergyProcessor.Update->CompanionSynergyProcessorUpdatePrefix"
                && h.Patched[1] == "CompanionItem.Update->CompanionItemUpdatePrefix"
                && h.Patched[2] == "OrbitalSynergyProcessor.Update->OrbitalSynergyProcessorUpdatePrefix"
                && h.Patched[3] == "CompanionItem.CreateCompanion->CompanionItemCreateCompanionPrefix"
                && h.Patched[4] == "CompanionItem.HandleNewFloor->CompanionItemHandleNewFloorPrefix"
                && h.Patched[5] == "CompanionSynergyProcessor.HandleNewFloor->CompanionSynergyHandleNewFloorPrefix",
                "all companion Update, create, and floor callback hooks installed");

            // ===== 0. Baseline bug witness: unpatched native Update during dungeon=False throws NRE & corrupts m_active =====
            GameManager.HasInstance = true;
            GameManager.Instance = new GameManager { IsLoadingLevel = true, Dungeon = null };
            Dungeon.IsGenerating = false;
            PhysicsEngine.HasInstance = false;
            PhysicsEngine.Instance = null;
            var rawProc = new CompanionSynergyProcessor { Owner = new PlayerController { HasSynergy = true } };
            bool rawThrewNre = false;
            try { rawProc.RunNativeUpdate(); }
            catch (NullReferenceException) { rawThrewNre = true; }
            Check(rawThrewNre && rawProc.m_active && rawProc.CreateCalls == 1
                && (rawProc.ExtantCompanion == null || !rawProc.ExtantCompanion.InitializedWithRoom),
                "baseline witness proves unguarded native Update throws NRE and leaves m_active=true with broken companion");

            // ===== 1. Positive: Full Client continuation quit & resume with companion synergy active =====
            Instance = p;
            p.sessionStarted = true;
            p.IsClient = true;
            p.clientHostResumeRequired = true;
            p.clientHostResumeApplied = false;
            p.activeCheckpointNativeRestore = new object(); // inside PrepareHostContinuationForFloorLoad
            p.clientLoadingFloor = null;
            p.nativeFloorReadyState = false; // still in Foyer, target floor 3 not loaded yet
            NativeFloorReadyCalls = 0;
            InputLockProbeCount = 0;
            InputLockHeld = true;

            // Foyer still has a Dungeon/PhysicsEngine during PrepareHostContinuationForFloorLoad
            GameManager.Instance = new GameManager { IsLoadingLevel = false, Dungeon = new Dungeon { data = new DungeonData() } };
            PhysicsEngine.HasInstance = true;
            PhysicsEngine.Instance = new PhysicsEngine();

            var player = new PlayerController { HasSynergy = true };
            var compProc = new CompanionSynergyProcessor { Owner = player };
            var compItem = new CompanionItem { Owner = player };
            var orbProc = new OrbitalSynergyProcessor { Owner = player };

            // Phase 1a: During PrepareHostContinuationForFloorLoad(nativeLoadFollows=true)
            compProc.Update(); compItem.Tick(); orbProc.Update();
            Check(!compProc.m_active && compProc.CreateCalls == 0 && compItem.TransformCreateCalls == 0 && orbProc.OrbitalCreateCalls == 0,
                "deferred during active checkpoint native restore");
            Check(NativeFloorReadyCalls == 0 && InputLockHeld,
                "active checkpoint restore does not probe or alter the input lock");

            // Phase 1b: Right after PrepareHostContinuationForFloorLoad returns, before LoadNextLevelAsync starts
            p.activeCheckpointNativeRestore = null;
            compProc.Update(); compItem.Tick(); orbProc.Update();
            Check(!compProc.m_active && compProc.CreateCalls == 0 && compItem.TransformCreateCalls == 0 && orbProc.OrbitalCreateCalls == 0,
                "deferred while cross-floor continuation waits for native floor load");
            Check(NativeFloorReadyCalls > 0 && InputLockHeld,
                "continuation readiness probe preserves the input lock");

            // Phase 2: Scene unloaded (dungeon=False, PhysicsEngine=null, IsLoadingLevel=true, clientLoadingFloor!=null)
            p.clientLoadingFloor = new object();
            GameManager.Instance.IsLoadingLevel = true;
            GameManager.Instance.Dungeon = null;
            PhysicsEngine.HasInstance = false;
            PhysicsEngine.Instance = null;
            for (int f = 0; f < 10; f++) { compProc.Update(); compItem.Tick(); orbProc.Update(); }
            Check(!compProc.m_active && compProc.CreateCalls == 0 && compItem.TransformCreateCalls == 0 && orbProc.OrbitalCreateCalls == 0,
                "deferred across 10 frames while dungeon=False and PhysicsEngine=null (zero NREs!)");

            // Phase 3: Floor building (Dungeon != null, Dungeon.data == null, then Dungeon.IsGenerating = true)
            GameManager.Instance.Dungeon = new Dungeon { data = null };
            PhysicsEngine.HasInstance = true;
            PhysicsEngine.Instance = new PhysicsEngine();
            compProc.Update(); compItem.Tick(); orbProc.Update();
            GameManager.Instance.Dungeon.data = new DungeonData();
            Dungeon.IsGenerating = true;
            for (int f = 0; f < 5; f++) { compProc.Update(); compItem.Tick(); orbProc.Update(); }
            Check(!compProc.m_active && compProc.CreateCalls == 0 && compItem.TransformCreateCalls == 0 && orbProc.OrbitalCreateCalls == 0,
                "deferred during Dungeon.data null and Dungeon.IsGenerating=true");

            // Phase 4: Dungeon finishes generating, BraveOnLevelWasLoaded fires while IsLoadingLevel=true
            Dungeon.IsGenerating = false;
            player.FireBraveOnLevelWasLoaded();
            compProc.Update(); compItem.Tick(); orbProc.Update();
            Check(!compProc.m_active && compProc.CreateCalls == 0 && compProc.NewFloorSubscriptions == 0,
                "still deferred while IsLoadingLevel=true; BraveOnLevelWasLoaded causes zero premature/duplicate spawn");

            // Phase 5: Floor load completes and world is 100% ready!
            GameManager.Instance.IsLoadingLevel = false;
            p.clientLoadingFloor = null;
            p.nativeFloorReadyState = true;
            compProc.Update(); compItem.Tick(); orbProc.Update();
            Check(compProc.m_active && compProc.CreateCalls == 1 && compProc.NewFloorSubscriptions == 1
                && compProc.ExtantCompanion != null && compProc.ExtantCompanion.InitializedWithRoom
                && compProc.ExtantCompanion.RegisteredPhysics,
                "CompanionSynergyProcessor activates cleanly ONCE when world is ready (synergy preserved!)");
            Check(compItem.TransformCreateCalls == 1 && compItem.ExtantCompanion != null
                && compItem.ExtantCompanion.InitializedWithRoom,
                "CompanionItem synergy transforms cleanly ONCE when world is ready");
            Check(orbProc.m_active && orbProc.OrbitalCreateCalls == 1 && orbProc.ExtantOrbital != null
                && orbProc.ExtantOrbital.InitializedWithRoom,
                "OrbitalSynergyProcessor activates cleanly ONCE when world is ready");

            var recoveredItem = new CompanionItem();
            var recoveryPlayer = new PlayerController { HasSynergy = true };
            p.nativeFloorReadyState = false;
            GameManager.Instance.IsLoadingLevel = true;
            recoveredItem.Pickup(recoveryPlayer);
            Check(recoveredItem.TransformCreateCalls == 0 && recoveredItem.ExtantCompanion == null,
                "direct recovery Pickup defers companion creation before world ready");
            recoveryPlayer.FireBraveOnLevelWasLoaded();
            GameManager.Instance.IsLoadingLevel = false;
            p.nativeFloorReadyState = true;
            recoveredItem.Tick();
            Check(recoveredItem.TransformCreateCalls == 1 && recoveredItem.ExtantCompanion != null
                && recoveredItem.ExtantCompanion.InitializedWithRoom,
                "direct recovery Pickup creates one companion after world ready");

            // Phase 6 (Negative Control): 50 subsequent ready frames MUST NOT duplicate companions!
            p.clientHostResumeApplied = true;
            NativeFloorReadyCalls = 0;
            for (int f = 0; f < 50; f++) { compProc.Update(); compItem.Tick(); orbProc.Update(); }
            Check(compProc.CreateCalls == 1 && compItem.TransformCreateCalls == 1 && orbProc.OrbitalCreateCalls == 1,
                "NEGATIVE CONTROL: zero duplicate companion/orbital spawns across 50 ready frames");
            Check(NativeFloorReadyCalls == 0 && InputLockHeld,
                "ordinary ready frames do not re-probe NativeFloorReady or alter input lock");

            // Phase 7 (Negative Control): Synergy loss still deactivates cleanly after world-ready
            player.HasSynergy = false;
            compProc.Update(); orbProc.Update();
            Check(!compProc.m_active && compProc.DestroyCalls == 1 && compProc.ExtantCompanion == null
                && !orbProc.m_active && orbProc.ExtantOrbital == null,
                "NEGATIVE CONTROL: dropping synergy item deactivates cleanly");

            // Phase 8: Re-acquiring synergy re-activates once
            player.HasSynergy = true;
            compProc.Update();
            Check(compProc.m_active && compProc.CreateCalls == 2 && compProc.ExtantCompanion != null,
                "re-acquiring synergy after world-ready creates companion once");

            // ===== 2. Positive: Already-active synergy across normal next-floor transition (no lost synergy, no duplicate) =====
            GameManager.Instance.IsLoadingLevel = true;
            GameManager.Instance.Dungeon = null;
            PhysicsEngine.HasInstance = false; PhysicsEngine.Instance = null;
            compProc.Update();
            Check(compProc.m_active && compProc.CreateCalls == 2,
                "already-active synergy does not deactivate or double-spawn during next-floor load");
            GameManager.Instance.Dungeon = new Dungeon { data = new DungeonData() };
            PhysicsEngine.HasInstance = true; PhysicsEngine.Instance = new PhysicsEngine();
            player.FireBraveOnLevelWasLoaded(); // native HandleNewFloor recreates once on ready Dungeon
            GameManager.Instance.IsLoadingLevel = false;
            compProc.Update();
            Check(compProc.m_active && compProc.CreateCalls == 3 && compProc.ExtantCompanion != null
                && compProc.ExtantCompanion.InitializedWithRoom,
                "normal floor transition recreates companion exactly once via HandleNewFloor with no duplicate on Update");

            // ===== 3. Positive: Same-floor Client continuation (nativeLoadFollows=false) activates immediately =====
            p.clientHostResumeRequired = true;
            p.clientHostResumeApplied = false;
            p.clientLoadingFloor = null;
            p.nativeFloorReadyState = true;
            var sameFloorPlayer = new PlayerController { HasSynergy = true };
            var sameFloorProc = new CompanionSynergyProcessor { Owner = sameFloorPlayer };
            sameFloorProc.Update();
            Check(sameFloorProc.m_active && sameFloorProc.CreateCalls == 1,
                "same-floor continuation with ready world activates immediately without deadlock");

            // ===== 4. Positive: Host continuation defers until prepared & floor ready =====
            p.IsClient = false;
            p.clientHostResumeRequired = false;
            p.hostContinuationPending = true;
            p.hostContinuationPrepared = false;
            p.nativeFloorReadyState = false;
            var hostPlayer = new PlayerController { HasSynergy = true };
            var hostProc = new CompanionSynergyProcessor { Owner = hostPlayer };
            hostProc.Update();
            Check(!hostProc.m_active && hostProc.CreateCalls == 0, "host continuation defers before prepared");
            p.hostContinuationPrepared = true;
            hostProc.Update();
            Check(!hostProc.m_active && hostProc.CreateCalls == 0, "host continuation defers while target floor not ready");
            p.nativeFloorReadyState = true;
            hostProc.Update();
            Check(hostProc.m_active && hostProc.CreateCalls == 1, "host continuation initializes cleanly once floor is ready");

            // ===== 5. Negative Control: Real unexpected exception after world-ready is NEVER swallowed! =====
            var faultPlayer = new PlayerController { HasSynergy = true };
            var faultProc = new CompanionSynergyProcessor { Owner = faultPlayer, InjectUnexpectedFault = true };
            bool realExceptionPropagated = false;
            try { faultProc.Update(); }
            catch (InvalidOperationException) { realExceptionPropagated = true; }
            Check(realExceptionPropagated,
                "NEGATIVE CONTROL: real exception after world-ready propagates openly and is NOT swallowed");

            // ===== 6. Negative Control: Offline single-player (sessionStarted=false) untouched =====
            p.sessionStarted = false;
            GameManager.Instance.IsLoadingLevel = true;
            Check(CompanionSynergyProcessorUpdatePrefix(hostProc) && CompanionItemUpdatePrefix(compItem)
                && OrbitalSynergyProcessorUpdatePrefix(),
                "offline single-player prefixes always return true");

            return "CONTINUATION_COMPANION_WORLD_READY_PASS checks=" + checks;
        }
    }
}
"@

Add-Type -TypeDefinition $harness -CompilerOptions '/langversion:5','/optimize+','/nowarn:0414,0649'
Write-Output ([EtgMultiplayer.EtgMultiplayerPlugin]::RunAll())
