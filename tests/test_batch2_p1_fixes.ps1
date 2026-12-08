#requires -Version 7.0
param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }

$repoRoot = Split-Path -Parent $PSScriptRoot
$srcDir = Join-Path $repoRoot 'src'
$gameRoot = Split-Path -Parent $repoRoot
$bepCore = Join-Path $gameRoot 'BepInEx\core'
$gameAssembly = Join-Path $gameRoot 'EtG_Data\Managed\Assembly-CSharp.dll'
foreach ($req in @(
    (Join-Path $bepCore '0Harmony.dll'),
    (Join-Path $bepCore 'MonoMod.Utils.dll'),
    (Join-Path $bepCore 'MonoMod.RuntimeDetour.dll'),
    (Join-Path $bepCore 'Mono.Cecil.dll'),
    $gameAssembly)) {
    if (-not (Test-Path -LiteralPath $req -PathType Leaf)) { throw "Missing dependency: $req" }
}

Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Get-Members([string]$file, [string[]]$names, [string]$className = 'EtgMultiplayerPlugin') {
    $text = [IO.File]::ReadAllText((Join-Path $srcDir $file))
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $type = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $className
    })
    if ($type.Count -ne 1) { throw "Class not unique: $className in $file" }
    $seenSpans = New-Object 'System.Collections.Generic.HashSet[int]'
    foreach ($name in $names) {
        $nodes = @($type[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($nodes.Count -ne 1) { throw "Member not unique: $className.$name in $file (count=$($nodes.Count))" }
        if ($seenSpans.Add($nodes[0].SpanStart)) {
            $nodes[0].ToFullString()
        }
    }
}

function Get-MethodBodyText([string]$file, [string]$methodName) {
    $members = @(Get-Members $file @($methodName))
    return $members[0]
}

# BUG-002 Static AST checks on Session / Bridge / CompatWorldPointVfx / Floors
$removeRemote = Get-MethodBodyText 'EtgMultiplayerSession.cs' 'RemoveRemotePlayer'
$discardConn = Get-MethodBodyText 'EtgMultiplayerSession.cs' 'DiscardConnectionWork'
$clearRemotes = Get-MethodBodyText 'EtgMultiplayerSession.cs' 'ClearRemotePlayers'
$dropConn = Get-MethodBodyText 'EtgMultiplayerSession.cs' 'DropConnection'
$acceptFloor = Get-MethodBodyText 'EtgMultiplayerFloors.cs' 'ApplyRecoveryFloor'
$beginHostFloor = Get-MethodBodyText 'EtgMultiplayerFloors.cs' 'BeginHostFloor'
$audioGunPost = Get-MethodBodyText 'EtgMultiplayerAuthoredAudioCapture.cs' 'AuthoredAudioGunPostPrefix'

if (-not $removeRemote.Contains('ClearCompatAttachedVfxSlot(slot);') -or
    -not $removeRemote.Contains('ClearCompatWorldPointVfxSlot(slot);')) {
    throw 'BUG-002 FAIL: RemoveRemotePlayer missing slot clear'
}
if (-not $discardConn.Contains('ClearCompatAttachedVfxSlot(connection.assignedSlot);') -or
    -not $discardConn.Contains('ClearCompatWorldPointVfxSlot(connection.assignedSlot);')) {
    throw 'BUG-002 FAIL: DiscardConnectionWork missing slot clear'
}
if (-not $clearRemotes.Contains('ClearCompatAttachedVfx();') -or
    -not $clearRemotes.Contains('ResetCompatWorldPointVfxState(true);')) {
    throw 'BUG-002 FAIL: ClearRemotePlayers missing full reset'
}
if (-not $dropConn.Contains('ClearRemotePlayers();') -or
    -not $dropConn.Contains('ResetMapTeleportPending();')) {
    throw 'BUG-002/011 FAIL: DropConnection missing expected clears'
}
if (-not $acceptFloor.Contains('ResetMapTeleportPending();') -or
    -not $beginHostFloor.Contains('ResetMapTeleportPending();')) {
    throw 'BUG-011 FAIL: floor load missing ResetMapTeleportPending'
}
if (-not $audioGunPost.Contains('bool __runOriginal') -or
    -not $audioGunPost.Contains('!__runOriginal')) {
    throw 'BUG-012 FAIL: AuthoredAudioGunPostPrefix missing __runOriginal guard'
}
Write-Output 'PASS static:bug002-bug011-bug012-wiring'

$productMembers = @(
    # BUG-003
    (Get-Members 'EtgMultiplayerProjectiles.cs' @('watchedProjectiles', 'WatchProjectile', 'OnNetworkProjectileDestroyed', 'NetworkProjectileReused', 'DestroyRemoteProjectile', 'AbandonPreparedProjectile'))
    # BUG-008
    (Get-Members 'EtgMultiplayerWorldLoot.cs' @('ChallengeShrineRewardChestTranspiler', 'ChallengeShrineRewardChestSpawn'))
    # BUG-009
    (Get-Members 'EtgMultiplayerExits.cs' @('ExitControllerCollisionPrefix'))
    # BUG-011
    (Get-Members 'EtgMultiplayerMapTeleport.cs' @('MapTeleportRetryInterval', 'MapTeleportMaxAttempts', 'mapTeleportTxnCounter', 'mapTeleportPendingTxn', 'mapTeleportPendingRoom', 'mapTeleportPendingFloor', 'mapTeleportPendingNextAt', 'mapTeleportPendingAttempts', 'mapTeleportRequestsSent', 'mapTeleportRequestRetries', 'mapTeleportGranted', 'mapTeleportRejected', 'mapTeleportTimeouts', 'mapTeleportExecuted', 'mapTeleportStaleVerdicts', 'RequestMapTeleport', 'SendMapTeleportRequest', 'TickMapTeleport', 'ResetMapTeleportPending', 'HandleMapTeleportVerdict'))
    # BUG-012
    (Get-Members 'EtgMultiplayerShadowPlayer.cs' @('shadowPlayerSet', 'shadowProjectiles', 'shadowBeams', 'shadowRootTransforms', 'shadowEntityTransforms', 'shadowActionDepth', 'shadowEffectDepth', 'IsShadowAudioEmitter', 'ShadowAudioSuppressPrefix', 'IsDeadShadowProjectile', 'IsDeadShadowBeam', 'IsDeadShadowTransform', 'PruneDeadShadowObjects'))
    # BUG-013
    (Get-Members 'EtgMultiplayerScoreboard.cs' @('ResetSettlement'))
    (Get-Members 'EtgMultiplayerResultExit.cs' @('settlementCursorClipReleased', 'IsCustomTeamSettlementCursorActive', 'TeamSettlementCursorPrefix'))
) -join "`n"

$harness = @'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public struct IntVector2
    {
        public int x, y;
        public static IntVector2 Zero;
        public IntVector2(int x, int y) { this.x = x; this.y = y; }
        public Vector3 ToVector3() { return new Vector3(x, y, 0f); }
    }
    public enum CursorLockMode { None, Locked }
    public static class Cursor
    {
        public static bool visible;
        public static CursorLockMode lockState;
    }
    public static class Time { public static float unscaledTime = 10f; }
    public class Object
    {
        public static int Destroys;
        public static void Destroy(Object obj) { Destroys++; }
    }
    public class Transform : Object
    {
        public GameObject gameObject;
        public Transform parent;
        public Vector3 position;
        public Transform root
        {
            get
            {
                Transform r = this;
                while (r.parent != null) r = r.parent;
                return r;
            }
        }
    }
    public class GameObject : Object
    {
        public readonly Transform transform = new Transform();
        public GameObject() { transform.gameObject = this; }
    }
    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform { get { return gameObject.transform; } }
    }
}

namespace Dungeonator
{
    public class RoomArea { public IntVector2 basePosition; }
    public class RoomHandler
    {
        public RoomArea area = new RoomArea();
        public bool TeleportersActive = true;
    }
}

public static class PickupObject
{
    public enum ItemQuality { EXCLUDED, D, C, B, A, S }
}

public sealed class Chest : Component
{
    public bool IsLocked = true;
    public int ForceUnlockCalls;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ForceUnlock()
    {
        ForceUnlockCalls++;
        if (IsLocked) IsLocked = false;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void RegisterChestOnMinimap(RoomHandler room) { }
}

public sealed class RewardManager
{
    public Chest D_Chest = new Chest();
    public Chest NextChest = new Chest();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public Chest SpawnRewardChestAt(IntVector2 pos, float overrideChance = -1f, PickupObject.ItemQuality excluded = PickupObject.ItemQuality.EXCLUDED)
    {
        return NextChest;
    }
}

public sealed class ChallengeShrineController
{
    public RewardManager Rewards;
    public RoomHandler Room = new RoomHandler();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void HandleFinalEnemiesCleared()
    {
        Chest chest = Rewards.SpawnRewardChestAt(new IntVector2(4, 5));
        if (chest != null)
        {
            chest.ForceUnlock();
            chest.RegisterChestOnMinimap(Room);
        }
    }
}

public static class Pixelator
{
    public static int FadeCalls;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void FadeToBlack() { FadeCalls++; }
}

public sealed class ExitController
{
    public int NativeCollisionCalls;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void OnRigidbodyCollision()
    {
        NativeCollisionCalls++;
        Pixelator.FadeToBlack();
    }
}

public static class AkSoundEngine
{
    public static int NativeCalls;
    public static string LastEvent;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static uint PostEvent(string eventName, GameObject emitter)
    {
        NativeCalls++;
        LastEvent = eventName;
        return 77u;
    }
}

public sealed class PlayerController : Component { }
public sealed class BeamController : Component { }

public class Projectile : Component
{
    public Action<Projectile> OnDestruction;
    public void OnDespawned() { }
    public void FireDestruction()
    {
        if (OnDestruction != null) OnDestruction(this);
    }
}
public sealed class ArcProjectile : Projectile { }

public static class GameOptions
{
    public enum FullscreenStyle { FULLSCREEN, BORDERLESS, WINDOWED }
    public static FullscreenStyle CurrentFullscreenStyle = FullscreenStyle.BORDERLESS;
}

public sealed class GameCursorController
{
    public bool Clipped = true;
    public int ToggleCalls;
    public void ToggleClip(bool clipToWindow)
    {
        ToggleCalls++;
        Clipped = clipToWindow;
    }
}

public sealed class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public sealed class GameOptionsHolder
    {
        public GameOptions.FullscreenStyle CurrentFullscreenStyle
        {
            get { return GameOptions.CurrentFullscreenStyle; }
        }
    }
    public static GameOptionsHolder Options = new GameOptionsHolder();
    public RewardManager RewardManager = new RewardManager();
    public object Dungeon;
    public bool IsPaused;
}

namespace EtgMultiplayer
{
    public sealed class PeerHandle { }
    public static class MapTeleportWire
    {
        public const byte VerdictGrant = 1;
        public const byte VerdictReject = 2;
        public static byte NextVerdict = VerdictGrant;
        public static uint NextTxn;
        public static byte[] BuildRequest(int slot, uint txn, int x, int y) { return new byte[] { (byte)slot }; }
        public static bool ReadVerdict(byte[] data, byte rev, out uint txn, out byte verdict, out byte reason)
        {
            txn = NextTxn;
            verdict = NextVerdict;
            reason = 0;
            return true;
        }
    }
    public static class SettlementFlowRules
    {
        public static bool ShouldForceCustomSettlementSystemCursor(bool vis, bool pend, bool fin, bool deathSummaryOpen)
        {
            return vis || pend || fin || deathSummaryOpen;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient, hosting, sessionStarted = true, HasManualPeer = true;
        public int mySlot = 1, myFloor = 1;
        public byte ProtocolRevision = 255;
        public PeerHandle manualPeer = new PeerHandle();
        public List<byte[]> SentPackets = new List<byte[]>();
        public List<RoomHandler> TeleportedTargets = new List<RoomHandler>();

        // BUG-003 stubs
        public sealed class NetworkProjectile { public uint id; public Projectile projectile; public uint birthGroupKey; public byte terminalEffects; public float createdAt; }
        public readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        public readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        public readonly Dictionary<uint, NetworkProjectile> pendingProjectiles = new Dictionary<uint, NetworkProjectile>();
        public readonly Dictionary<uint, NetworkProjectile> preparedProjectiles = new Dictionary<uint, NetworkProjectile>();
        public readonly Dictionary<Projectile, uint> preparedProjectileIds = new Dictionary<Projectile, uint>();
        public readonly HashSet<uint> removedProjectileIds = new HashSet<uint>();
        public readonly HashSet<uint> localProjectileContacts = new HashSet<uint>();
        public readonly HashSet<Projectile> firedShotSources = new HashSet<Projectile>();
        public readonly Dictionary<Projectile, uint> hostProjectileIds = new Dictionary<Projectile, uint>();
        public int projectileUnknownRemovals, birthGroupPrepareFailures;
        public int DestructionNotifications;
        private sealed class BirthLedger { public void NoteReleased(uint a, uint b, float c) {} public void NoteCommitTombstoned(uint a, uint b, float c) {} public void NotePrepareFailed(uint a, uint b, float c) {} }
        private readonly BirthLedger birthGroupLedger = new BirthLedger();
        private static class DrawSmoothing { public static void Clear(Projectile p) {} }
        private static void ForgetShadowProjectile(Projectile p) {}
        private void RetireProjectileReflectionLease(Projectile p) {}
        private void RetireHostProjectileReflection(Projectile p, bool d) {}
        private void ForgetLocalPlayerShot(Projectile p, bool d = false) {}
        private void ForgetReusedPlayerMeshes(Projectile p) {}
        private void RemoveHostProjectile(uint id) {}
        private void AbandonPreparedHideState(uint id, Projectile p) {}
        private void RetireMeduziArc(uint id, Projectile p) {}
        private void RestorePreparedDestroyedState(uint id, Projectile p) {}
        private void QueueProjectileContact(uint id, bool flag) {}
        private void StopRemoteProjectilePresentation(Projectile p, bool a, byte b, bool c = false) {}
        private void RestoreReusedComponentState(Projectile p) {}
        private bool TryReturnProjectileToPool(Projectile p) { return true; }
        private void ReturnClientNetworkProjectile(NetworkProjectile s) {}
        private void RememberClientReflectionProjection(Projectile p, uint id) {}
        private void ReplayPreparedRemoteProjectileTerminal(uint id, NetworkProjectile s, byte t) {}
        private void RetireMineFlayerTrail(uint id) {}
        private void ForgetMeduziProjectileVisual(uint id) {}
        private void PerfDangerTerminal(double ms) {}
        public int TestRemoveHostCalls;
        private void NotifyHostDeathCount() { DestructionNotifications++; }

        // Hook OnNetworkProjectileDestroyed wrapper to detect unexpected callbacks on Destruction
        // Wait: OnNetworkProjectileDestroyed returns immediately if !watchedProjectiles.Remove(p), so let's test BOTH OnDestruction delegate invocation list and watchedProjectiles!

        // BUG-008 stubs
        private bool authoringShrineChest;
        private byte authoredShrineChestPrefab;
        public int RecordedChestCalls;
        public bool RecordedChestLocked;
        public Chest RecordedChest;
        private static Chest ShrineChestPrefab(RewardManager rewards, byte kind) { return kind == 1 ? rewards.D_Chest : null; }
        private void RecordBossRewardChest(Chest prefab, Chest chest, Vector3 position)
        {
            RecordedChestCalls++;
            RecordedChest = chest;
            RecordedChestLocked = chest != null && chest.IsLocked;
        }
        public static void MarkDChestSpawn() { if (Instance != null && Instance.authoringShrineChest) Instance.authoredShrineChestPrefab = 1; }

        // BUG-011 stubs
        private void SendWorldPacket(byte[] p, PeerHandle h) { SentPackets.Add(p); }
        private void ExecuteMapTeleport(RoomHandler room) { TeleportedTargets.Add(room); }

        // BUG-013 stubs
        public bool settlementVisible, settlementPending, settlementFinalized, panelOpen, personalPauseActive;
        public object deathSummaryPage;
        private bool settlementDeathRecorded, nativeDeathPageOwnsSettlement;
        private byte settlementReason, settlementConnectedMask, settlementIntegrity, settlementMissingSlots, settlementUnconfirmedSlots;
        private uint settlementRevision, closingStatsRevision;
        private Guid settlementId, settlementBranch;
        private int settlementFreezeTick, settlementMembershipRevision, settlementCommitCut, settlementIncompleteBacklog, settlementBossesKilled, settlementTab, settlementSort, settlementSelectedSlot = -1;
        private float settlementDurationSeconds = -1f, settlementDrainStarted = -1f, closingStableSince = -1f, settlementSendTimer, finalReadySendTimer, runStartUnscaled = -1f;
        private byte[] finalSettlementPacket;
        private object settlementView;
        private bool settlementSortDescending;
        private readonly Dictionary<int, object> settlementPortraits = new Dictionary<int, object>();
        private readonly Dictionary<int, object> settlementStats = new Dictionary<int, object>();
        private readonly Dictionary<int, object> settlementIdentities = new Dictionary<int, object>();
        private readonly Dictionary<int, object> finalReadyVitals = new Dictionary<int, object>();
        private readonly List<int> settlementAcknowledged = new List<int>();
        private void ResetTerminalCoordination() {}
        private void ClearSettlementIconCache() {}

        public static int RunAll(string gameAsm)
        {
            int checks = 0, failures = 0;
            Action<bool, string> Check = delegate(bool cond, string name)
            {
                checks++;
                if (cond) Console.WriteLine("PASS " + name);
                else { failures++; Console.WriteLine("FAIL " + name); }
            };

            // 1. Native IL verification for BUG-008 & BUG-009
            using (AssemblyDefinition asm = AssemblyDefinition.ReadAssembly(gameAsm))
            {
                TypeDefinition shrine = asm.MainModule.Types.Single(t => t.Name == "ChallengeShrineController");
                MethodDefinition finalCleared = shrine.Methods.Single(m => m.Name == "HandleFinalEnemiesCleared");
                MethodReference[] calls = finalCleared.Body.Instructions
                    .Select(i => i.Operand as MethodReference).Where(m => m != null).ToArray();
                Check(calls.Any(c => c.DeclaringType.Name == "RewardManager" && c.Name == "SpawnRewardChestAt"
                    && c.Parameters.Count == 3), "bug008-native-HandleFinalEnemiesCleared-calls-SpawnRewardChestAt-3args");

                TypeDefinition exit = asm.MainModule.Types.Single(t => t.Name == "ExitController");
                MethodDefinition exitColl = exit.Methods.Single(m => m.Name == "OnRigidbodyCollision");
                Check(!exitColl.IsStatic && exitColl.Parameters.Count == 1
                    && exitColl.Parameters[0].ParameterType.Name == "CollisionData",
                    "bug009-native-ExitController-OnRigidbodyCollision-signature");
            }

            // 2. BUG-003 runtime verification
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = true, sessionStarted = true };
                Instance = plugin;

                Projectile p1 = new Projectile();
                plugin.WatchProjectile(p1);
                plugin.remoteProjectiles[10u] = new NetworkProjectile { id = 10u, projectile = p1 };
                plugin.remoteProjectileIds[p1] = 10u;
                Check(plugin.watchedProjectiles.Count == 1 && p1.OnDestruction != null, "bug003-p1-watched");
                plugin.DestroyRemoteProjectile(10u, true, 0);
                Check(plugin.watchedProjectiles.Count == 0 && p1.OnDestruction == null, "bug003-DestroyRemoteProjectile-detaches");

                Projectile p2 = new Projectile();
                plugin.WatchProjectile(p2);
                NetworkProjectile prep = new NetworkProjectile { id = 20u, projectile = p2 };
                plugin.preparedProjectiles[20u] = prep;
                plugin.preparedProjectileIds[p2] = 20u;
                plugin.AbandonPreparedProjectile(prep, false);
                Check(plugin.watchedProjectiles.Count == 0 && p2.OnDestruction == null, "bug003-AbandonPreparedProjectile-detaches");

                Projectile p3 = new Projectile();
                plugin.WatchProjectile(p3);
                NetworkProjectileReused(p3);
                Check(plugin.watchedProjectiles.Count == 0 && p3.OnDestruction == null, "bug003-NetworkProjectileReused-detaches");
            }

            // 3. BUG-008 runtime Harmony transpiler verification
            {
                Harmony h = new Harmony("batch2.bug008");
                MethodInfo target = typeof(ChallengeShrineController).GetMethod("HandleFinalEnemiesCleared");
                h.Patch(target, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ChallengeShrineRewardChestTranspiler"));

                MethodInfo markMethod = typeof(EtgMultiplayerPlugin).GetMethod("MarkDChestSpawn");
                h.Patch(typeof(RewardManager).GetMethod("SpawnRewardChestAt"), prefix: new HarmonyMethod(markMethod));

                ChallengeShrineController ctrl = new ChallengeShrineController { Rewards = GameManager.Instance.RewardManager };
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { IsClient = false, sessionStarted = true };
                Instance = host;
                GameManager.Instance.RewardManager.NextChest = new Chest { IsLocked = true };
                ctrl.HandleFinalEnemiesCleared();
                Check(host.RecordedChestCalls == 1 && !host.RecordedChestLocked, "bug008-host-records-unlocked-chest");

                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true, sessionStarted = true };
                Instance = client;
                ctrl.HandleFinalEnemiesCleared();
                Check(client.RecordedChestCalls == 0, "bug008-client-does-not-record-host-chest");
            }

            // 4. BUG-009 runtime Harmony prefix verification
            {
                Harmony h = new Harmony("batch2.bug009");
                h.Patch(typeof(ExitController).GetMethod("OnRigidbodyCollision"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ExitControllerCollisionPrefix"));
                ExitController exit = new ExitController();
                Pixelator.FadeCalls = 0;

                Instance = new EtgMultiplayerPlugin { IsClient = true, sessionStarted = true };
                exit.OnRigidbodyCollision();
                Check(Pixelator.FadeCalls == 0 && exit.NativeCollisionCalls == 0, "bug009-client-blocked-before-fade");

                Instance = new EtgMultiplayerPlugin { IsClient = false, sessionStarted = true };
                exit.OnRigidbodyCollision();
                Check(Pixelator.FadeCalls == 1 && exit.NativeCollisionCalls == 1, "bug009-host-passes-through");
            }

            // 5. BUG-011 runtime teleport cross-floor race verification
            {
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true, sessionStarted = true, myFloor = 1 };
                Instance = client;
                RoomHandler oldRoom = new RoomHandler();
                client.RequestMapTeleport(oldRoom);
                Check(client.mapTeleportPendingFloor == 1 && client.SentPackets.Count == 1, "bug011-request-binds-floor");

                client.myFloor = 2;
                client.TickMapTeleport(0.016f);
                Check(client.mapTeleportPendingRoom == null && client.mapTeleportPendingTxn == 0u && client.SentPackets.Count == 1,
                    "bug011-tick-drops-stale-floor-pending");

                client.myFloor = 1;
                client.RequestMapTeleport(oldRoom);
                MapTeleportWire.NextTxn = client.mapTeleportPendingTxn;
                MapTeleportWire.NextVerdict = MapTeleportWire.VerdictGrant;
                client.myFloor = 2;
                client.HandleMapTeleportVerdict(new byte[16]);
                Check(client.TeleportedTargets.Count == 0 && client.mapTeleportStaleVerdicts == 1 && client.mapTeleportPendingRoom == null,
                    "bug011-late-verdict-cross-floor-rejected");

                client.RequestMapTeleport(oldRoom);
                MapTeleportWire.NextTxn = client.mapTeleportPendingTxn;
                client.HandleMapTeleportVerdict(new byte[16]);
                Check(client.TeleportedTargets.Count == 1 && ReferenceEquals(client.TeleportedTargets[0], oldRoom),
                    "bug011-same-floor-grant-executes");
            }

            // 6. BUG-012 runtime Harmony priority + hierarchy suppression verification
            {
                Harmony h = new Harmony("batch2.bug012");
                MethodInfo post = typeof(AkSoundEngine).GetMethod("PostEvent");
                HarmonyMethod suppress = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ShadowAudioSuppressPrefix");
                suppress.priority = Priority.First;
                h.Patch(post, prefix: suppress);
                h.Patch(post, prefix: new HarmonyMethod(typeof(Batch2Tests), "ObserverPrefix"));

                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Instance = plugin;
                GameObject gmObj = new GameObject();
                GameObject shadowRoot = new GameObject();
                GameObject shadowGun = new GameObject();
                shadowGun.transform.parent = shadowRoot.transform;
                GameObject shadowProj = new GameObject();
                GameObject realPlayer = new GameObject();

                shadowRootTransforms.Add(shadowRoot.transform);
                shadowEntityTransforms.Add(shadowProj.transform);

                AkSoundEngine.NativeCalls = 0;
                Batch2Tests.ObservedAudioCalls = 0;

                shadowActionDepth = 1;
                uint r1 = AkSoundEngine.PostEvent("play_state_volume_lower_01", gmObj);
                shadowActionDepth = 0;
                Check(r1 == 0u && AkSoundEngine.NativeCalls == 0 && Batch2Tests.ObservedAudioCalls == 0,
                    "bug012-shadowActionDepth-blocks-gm-ducking-and-observer");

                shadowEffectDepth = 1;
                uint r2 = AkSoundEngine.PostEvent("Play_WPN_gun_impact_01", realPlayer);
                shadowEffectDepth = 0;
                Check(r2 == 0u && AkSoundEngine.NativeCalls == 0 && Batch2Tests.ObservedAudioCalls == 0,
                    "bug012-shadowEffectDepth-blocks-audio-and-observer");

                uint r3 = AkSoundEngine.PostEvent("Play_WPN_shot_01", shadowGun);
                uint r4 = AkSoundEngine.PostEvent("Play_WPN_proj_01", shadowProj);
                Check(r3 == 0u && r4 == 0u && AkSoundEngine.NativeCalls == 0 && Batch2Tests.ObservedAudioCalls == 0,
                    "bug012-shadow-hierarchy-and-proj-block-outside-depth");

                uint r5 = AkSoundEngine.PostEvent("Play_WPN_shot_01", realPlayer);
                Check(r5 == 77u && AkSoundEngine.NativeCalls == 1 && Batch2Tests.ObservedAudioCalls == 1,
                    "bug012-real-player-passes-both-observer-and-native");

                shadowRootTransforms.Clear();
                shadowEntityTransforms.Clear();
            }

            // 7. BUG-013 runtime cursor clip restore after ResetSettlement
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { settlementPending = true };
                Instance = plugin;
                GameCursorController cursor = new GameCursorController();
                GameManager.Instance.Dungeon = new object();

                TeamSettlementCursorPrefix(cursor);
                Check(plugin.settlementCursorClipReleased && !cursor.Clipped && Cursor.visible,
                    "bug013-settlement-opens-and-releases-clip");

                plugin.ResetSettlement();
                Check(plugin.settlementCursorClipReleased,
                    "bug013-ResetSettlement-preserves-cursor-restore-flag");

                Cursor.visible = true;
                TeamSettlementCursorPrefix(cursor);
                Check(!plugin.settlementCursorClipReleased && cursor.Clipped,
                    "bug013-borderless-gameplay-restores-clip");

                plugin.settlementPending = true;
                TeamSettlementCursorPrefix(cursor);
                plugin.ResetSettlement();
                GameManager.Instance.Dungeon = null;
                Cursor.visible = true;
                TeamSettlementCursorPrefix(cursor);
                Check(!plugin.settlementCursorClipReleased && !Cursor.visible,
                    "bug013-main-menu-hides-system-cursor");
            }

            Console.WriteLine("BATCH2_TESTS checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class Batch2Tests
{
    public static int ObservedAudioCalls;
    public static void ObserverPrefix(bool __runOriginal) { if (__runOriginal) ObservedAudioCalls++; }

    public static int Main(string[] args)
    {
        return EtgMultiplayerPlugin.RunAll(args[0]);
    }
}
'@

$outDir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-batch2-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $outDir
try {
    foreach ($dll in @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll')) {
        Copy-Item -LiteralPath (Join-Path $bepCore $dll) -Destination (Join-Path $outDir $dll)
    }
    $productCs = Join-Path $outDir 'ProductMembers.cs'
    $harnessCs = Join-Path $outDir 'Harness.cs'
    $exe = Join-Path $outDir 'Batch2Tests.exe'
    $fullProduct = "using System;`nusing System.Collections.Generic;`nusing System.Reflection;`nusing System.Reflection.Emit;`nusing Dungeonator;`nusing HarmonyLib;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$productMembers`n} }"
    [IO.File]::WriteAllText($productCs, $fullProduct, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($harnessCs, $harness, [Text.UTF8Encoding]::new($false))

    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $fw = Split-Path -Parent $csc
    & $csc /nologo /noconfig /langversion:5 /codepage:65001 /target:exe `
        ("/reference:" + (Join-Path $fw 'System.dll')) `
        ("/reference:" + (Join-Path $fw 'System.Core.dll')) `
        ("/reference:" + (Join-Path $outDir '0Harmony.dll')) `
        ("/reference:" + (Join-Path $outDir 'Mono.Cecil.dll')) `
        ("/out:" + $exe) $productCs $harnessCs
    if ($LASTEXITCODE -ne 0) { throw "Batch2Tests csc compile failed (exit=$LASTEXITCODE)" }

    & $exe $gameAssembly
    if ($LASTEXITCODE -ne 0) { throw "Batch2Tests runtime failed (exit=$LASTEXITCODE)" }
}
finally {
    if (Test-Path -LiteralPath $outDir) { Remove-Item -LiteralPath $outDir -Recurse -Force }
}
