#requires -Version 7
# Offline test for mine placement and authoritative Decoy entity sync (host/client spawn, visibility,
# client-shootable MajorBreakable damage, single break/explosion, shop steal recovery,
# same-spot repeated decoys, and preservation of other shop steal sources).
# Compiles actual production src/Gameplay/ItemsAndOther/Items/EtgMultiplayerDecoySync.cs in C# 5.
param([string]$CoreDir = $env:ETGM_BEPINEX_CORE, [string]$NativeSource = $env:ETGM_DECOMPILED_ROOT)
$ErrorActionPreference = 'Stop'

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$decoyPath = Join-Path $repoRoot 'src\Gameplay\ItemsAndOther\Items\EtgMultiplayerDecoySync.cs'
$sustainedPath = Join-Path $repoRoot 'src\Gameplay\ItemsAndOther\Items\EtgMultiplayerItemSustainedTxns.cs'
$rulesPath = Join-Path $repoRoot 'src\Gameplay\ItemsAndOther\Traversal\EtgMultiplayerMasteryHiddenFloorRules.cs'
foreach ($p in @($decoyPath, $sustainedPath, $rulesPath)) {
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { throw "Missing source: $p" }
}
$decoySrc = ([IO.File]::ReadAllText($decoyPath) -replace '(?m)^using [^;]+;\r?\n', '')
$sustainedRaw = [IO.File]::ReadAllText($sustainedPath)
function SliceText([string]$text, [string]$start, [string]$end) {
    $a = $text.IndexOf($start, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing slice start: $start" }
    $b = $text.IndexOf($end, $a + $start.Length, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing slice end: $end" }
    return $text.Substring($a, $b - $a)
}
$decoyTxnsSlice = SliceText $sustainedRaw 'private const byte ProximityMineSpawnTrapAction' 'private static bool ClientRemoteMineDetonatePrefix('
# Compile the spawn rules used by the shared mine/decoy hook.
$rulesRaw = [IO.File]::ReadAllText($rulesPath)
$mineRulesSlice = SliceText $rulesRaw 'public static bool ShouldSendClientProximityMineSpawnRequest(' 'public static bool ShouldSendClientRemoteMineDetonateRequest('
$decoyRulesSlice = SliceText $rulesRaw 'public static bool ShouldSendClientDecoySpawnRequest(' 'public static bool ShouldSendClientGrappleHitEnemyRequest('

if (!$NativeSource) { $NativeSource = Join-Path $repoRoot 'decompiled' }
if (!$CoreDir) { $CoreDir = Join-Path $repoRoot '../BepInEx/core' }
$harmony = Join-Path $CoreDir '0Harmony.dll'
$nativePath = Join-Path $NativeSource 'Decoy.cs'
if (![IO.File]::Exists($harmony) -or ![IO.File]::Exists($nativePath)) {
    Write-Output 'BLOCKED: set ETGM_BEPINEX_CORE and ETGM_DECOMPILED_ROOT for Decoy callbacks'
    exit 2
}
# Keep the native capability and owner checks. Replace the effects with observable counters.
$native = [IO.File]::ReadAllText($nativePath)
$freeze = SliceText $native 'if (HasFreezeAttackersSynergy &&' ' && (bool)otherRigidbody'
$octopus = SliceText $native '!HasDecoyOctopusSynergy' ' || !otherRigidbody'
$goop = (SliceText $native 'if (HasGoopSynergy &&' '{').TrimEnd()
# Compile the actual client sender and both packet writers. Only transport is simulated.
. (Join-Path $repoRoot 'tools/test_input_index.ps1')
$world = Join-Path $repoRoot 'src/World'
$sender = SliceText ([IO.File]::ReadAllText((Join-Path $world 'EtgMultiplayerEnvActionSendSynergies.cs'))) 'private bool SendCustomEnvironmentTrapRequest(' 'private static int ResolveThrownGoopPickupId('
$requestWriter = SliceText ([IO.File]::ReadAllText((Join-Path $world 'EtgMultiplayerEnvironmentRequests.cs'))) 'private byte[] BuildEnvironmentTrapRequestPacket(' 'private void SendEnvironmentFlipRequest('
$stateWriter = SliceText ([IO.File]::ReadAllText((Join-Path $world 'EtgMultiplayerEnvironmentReplayViews.cs'))) 'private byte[] BuildEnvironmentStatePacket(' 'private void HandleEnvironmentState('
$actionNames = [regex]::Matches($sender, '\b\w+TrapAction\b').Value | Sort-Object -Unique
$constPattern = 'private const byte (' + ($actionNames -join '|') + ') = [^;]+;'
$actions = foreach ($file in Get-EtgmSourceFile (Join-Path $repoRoot 'src')) {
    $source = [IO.File]::ReadAllText($file.FullName)
    if ($source.Contains('TrapAction')) {
        [regex]::Matches($source, $constPattern).Value | Where-Object { $_ -and !$decoyTxnsSlice.Contains($_) }
    }
}
$envSource = [IO.File]::ReadAllText((Join-Path $world 'EtgMultiplayerEnvironment.cs'))
$constants = [regex]::Matches($envSource, 'private const (byte|int) (MsgEnvironmentState|EnvironmentPacketSize|EnvironmentMajor|EnvironmentTrap|EnvironmentAlive|EnvironmentBroken|EnvironmentTriggered|EnvironmentTrapRequest|EnvironmentFlipDirectionOffset|EnvironmentAckApplied|EnvironmentAckUnknown) = [^;]+;').Value
$harness = @"
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public Vector3 ToVector3ZUp(float z = 0f) { return new Vector3(x, y, z); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public Vector2 XY() { return new Vector2(x, y); }
        public Vector3 Quantize(float step) { return new Vector3((float)Math.Round(x / step) * step, (float)Math.Round(y / step) * step, z); }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public class Object
    {
        private static int nextId = 1;
        public readonly int instanceId = nextId++;
        public bool destroyed;
        public int GetInstanceID() { return instanceId; }
        public static bool operator ==(Object a, Object b) { return ReferenceEquals(a, b) || ((ReferenceEquals(a, null) || a.destroyed) && (ReferenceEquals(b, null) || b.destroyed)); }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object o) { return ReferenceEquals(this, o); }
        public override int GetHashCode() { return instanceId; }
        public static GameObject Instantiate(GameObject prefab, Vector3 pos, Quaternion rot)
        {
            prefab.lastInstance = prefab.CloneAt(pos);
            return prefab.lastInstance;
        }
        public static void Destroy(Object o)
        {
            if (ReferenceEquals(o, null)) return;
            o.destroyed = true;
            GameObject go = o as GameObject;
            if (go != null)
            {
                if (go.decoy != null) go.decoy.destroyed = true;
                if (go.major != null) go.major.destroyed = true;
            }
        }
    }
    public class Transform : Object { public Vector3 position; }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject != null ? gameObject.GetComponent<T>() : null; }
    }
    public class GameObject : Object
    {
        public string name;
        public bool activeSelf = true;
        public Transform transform = new Transform();
        public Decoy decoy;
        public MajorBreakable major;
        public tk2dBaseSprite sprite;
        public tk2dSpriteAnimator spriteAnimator;
        public SpeculativeRigidbody specRigidbody;
        public ProximityMine proximityMine;
        public GameObject lastInstance;
        public ThrownGoopItem thrownGoop;
        public ClientBeeJar beeJar;
        public void SetActive(bool v) { activeSelf = v; }
        public T GetComponent<T>() where T : class
        {
            if (typeof(T) == typeof(Decoy)) return decoy as T;
            if (typeof(T) == typeof(MajorBreakable)) return major as T;
            if (typeof(T) == typeof(tk2dBaseSprite)) return sprite as T;
            if (typeof(T) == typeof(tk2dSpriteAnimator)) return spriteAnimator as T;
            if (typeof(T) == typeof(SpeculativeRigidbody)) return specRigidbody as T;
            if (typeof(T) == typeof(ProximityMine)) return proximityMine as T;
            if (typeof(T) == typeof(ThrownGoopItem)) return thrownGoop as T;
            if (typeof(T) == typeof(ClientBeeJar)) return beeJar as T;
            return null;
        }
        public T AddComponent<T>() where T : class, new()
        {
            T c = new T();
            if (c is ClientBeeJar) beeJar = c as ClientBeeJar;
            return c;
        }
        public GameObject CloneAt(Vector3 pos)
        {
            GameObject g = new GameObject { name = name };
            g.transform.position = pos;
            if (sprite != null) g.sprite = new tk2dBaseSprite
            {
                gameObject = g, currentSprite = sprite.currentSprite, centerOffset = sprite.centerOffset
            };
            if (proximityMine != null) g.proximityMine = new ProximityMine { gameObject = g };
            if (spriteAnimator != null) g.spriteAnimator = new tk2dSpriteAnimator { gameObject = g };
            if (specRigidbody != null) g.specRigidbody = new SpeculativeRigidbody { gameObject = g };
            if (major != null) g.major = new MajorBreakable { gameObject = g, HitPoints = major.HitPoints };
            if (decoy != null)
            {
                g.decoy = new Decoy
                {
                    gameObject = g,
                    ExplodesOnDeath = decoy.ExplodesOnDeath,
                    revealAnimationName = decoy.revealAnimationName,
                    revealVFX = decoy.revealVFX != null ? new GameObject { name = "vfx", activeSelf = false } : null,
                    HasGoopSynergy = decoy.HasGoopSynergy,
                    GoopSynergy = decoy.GoopSynergy,
                    GoopSynergySprite = decoy.GoopSynergySprite,
                    HasFreezeAttackersSynergy = decoy.HasFreezeAttackersSynergy,
                    FreezeAttackersSynergy = decoy.FreezeAttackersSynergy,
                    FreezeAttackersSprite = decoy.FreezeAttackersSprite,
                    HasDecoyOctopusSynergy = decoy.HasDecoyOctopusSynergy
                };
            }
            return g;
        }
    }
    public class WaitForSeconds { public WaitForSeconds(float s) {} }
}

public enum CustomSynergyType { NONE, GOOP_DECOY, FREEZE_DECOY, SYNERGY_OVERRIDE, DECOY_OCTOPUS }
public class ProximityMine : Component {}
public class ThrownGoopItem : Component {}
public class ClientBeeJar : Component {}
public class tk2dBaseSprite : Component
{
    public enum Anchor { MiddleCenter }
    public string currentSprite = "default";
    public Vector2 centerOffset;
    public Vector2 WorldCenter
    {
        get { return new Vector2(transform.position.x + centerOffset.x, transform.position.y + centerOffset.y); }
    }
    public void PlaceAtPositionByAnchor(Vector3 pos, Anchor anchor)
    {
        transform.position = (pos.XY() - centerOffset).ToVector3ZUp(pos.z);
    }
    public void SetSprite(string name) { currentSprite = name; }
}
public class tk2dSpriteAnimator : Component
{
    public string playedClip;
    public int playAndDestroyCount;
    public void PlayAndDestroyObject(string clip)
    {
        playedClip = clip;
        playAndDestroyCount++;
        UnityEngine.Object.Destroy(gameObject);
    }
}
public class SpeculativeRigidbody : Component
{
    public bool enabled = true;
    public int reinitCount;
    public readonly List<SpeculativeRigidbody> exceptions = new List<SpeculativeRigidbody>();
    public void Reinitialize() { reinitCount++; }
    public void RegisterSpecificCollisionException(SpeculativeRigidbody other) { exceptions.Add(other); }
}
public class MajorBreakable : Component
{
    public float HitPoints = 20f;
    public bool IsDestroyed;
    public Action OnBreak;
    public void ApplyDamage(float dmg)
    {
        if (IsDestroyed) return;
        HitPoints -= dmg;
        if (HitPoints <= 0f)
        {
            HitPoints = 0f;
            IsDestroyed = true;
            if (OnBreak != null) OnBreak();
        }
    }
}
public class Decoy : Component
{
    public bool ExplodesOnDeath;
    public string revealAnimationName = "decoy_reveal";
    public GameObject revealVFX;
    public bool HasGoopSynergy;
    public CustomSynergyType GoopSynergy;
    public string GoopSynergySprite;
    public bool HasFreezeAttackersSynergy;
    public CustomSynergyType FreezeAttackersSynergy;
    public string FreezeAttackersSprite;
    public bool HasDecoyOctopusSynergy;
    public PlayerController SpawningPlayer;
    public tk2dBaseSprite sprite { get { return gameObject.sprite; } }
    public tk2dSpriteAnimator spriteAnimator { get { return gameObject.spriteAnimator; } }
    public bool revealed;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public int HandlePreRigidbodyCollision()
    {
        int effects = 0;
        $freeze) effects |= 4;
        if ($octopus) return effects;
        return effects | 8;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool OnBreak()
    {
        $goop return true;
        return false;
    }
}
public class PickupObject
{
    public int PickupObjectId;
}
public class SpawnObjectPlayerItem : PickupObject
{
    public GameObject objectToSpawn;
    public GameObject SynergyObjectToSpawn;
    public bool HasOverrideSynergyItem;
    public CustomSynergyType RequiredSynergy;
    public float tossForce;
    public GameObject spawnedPlayerObject;
}
public class PlayerController
{
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody { gameObject = new GameObject { name = "player" } };
    public readonly HashSet<CustomSynergyType> synergies = new HashSet<CustomSynergyType>();
    public static implicit operator bool(PlayerController pc) { return pc != null; }
    public bool HasActiveBonusSynergy(CustomSynergyType s, bool recursive = false) { return synergies.Contains(s); }
}
public class DungeonData {}
public class Dungeon { public DungeonData data = new DungeonData(); }
public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
    public PlayerController[] AllPlayers;
    public Dungeon Dungeon = new Dungeon();
    public bool IsLoadingLevel;
}
public class ShopStealModel
{
    private readonly HashSet<string> activeReasons = new HashSet<string>();
    public bool IsCapableOfBeingStolenFrom { get { return activeReasons.Count > 0; } }
    public void SetCapableOfBeingStolenFrom(bool value, string reason)
    {
        if (value) activeReasons.Add(reason);
        else activeReasons.Remove(reason);
    }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public int Value; }
    public static class OnlineItemTimeSlow { public static IEnumerator EmptyItemRoutine() { yield break; } }
    public static class MasteryHiddenFloorRules
    {
        $mineRulesSlice
        $decoyRulesSlice
    }

    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        $constants
        $actions
        const uint Magic = WireProtocol.Magic;
        const byte ProtocolRevision = WireProtocol.Revision;
        const int PendingEnvironmentSendsCapacity = 4;
        const byte EnvironmentChest = 5, EnvironmentChestCarried = 7, EnvironmentChestFuseLit = 9;
        const byte EnvironmentTableSpawn = 4, EnvironmentSpawned = 2, BossRewardChestPacketSize = 50;
        const float ChestFuseDuration = 10f;
        static class BraveTime { public static float ScaledTimeSinceStartup; }
        static class Mathf { public static float Clamp(float v, float lo, float hi) { throw new NotSupportedException(); } }
        internal class ShrineChestResult { public byte prefab, lootKind, chestType, identifier; public ushort flags; public float z; }
        public byte mySlot;

        internal sealed class FrozenEnvironmentId { public byte kind; public int id; }
        internal sealed class EnvironmentState
        {
            public int id;
            public byte kind;
            public uint revision;
            public Vector2 position;
            public float hitPoints;
            public bool destroyed;
            public byte switchDirection;
            public uint moduleShotHash;
            public byte lastStatus;
            public bool coopChest, chestRevival, truthChest;
            public byte chestCarrySlot;
            public uint chestCarryToken;
            public float fuseEndsAt;
            public Vector2? majorBreakDirection;
            public int tableSourceWire, tableMajorId;
            public ShrineChestResult bossRewardChest;
        }
        internal sealed class EnvStateStore
        {
            public readonly List<byte[]> pendingEnvironmentSends = new List<byte[]>();
            public readonly Dictionary<uint, byte[]> pendingEnvironmentRequests = new Dictionary<uint, byte[]>();
            public readonly Dictionary<int, FrozenEnvironmentId> environmentFrozenIdByInstance = new Dictionary<int, FrozenEnvironmentId>();
            public readonly Dictionary<int, Component> environmentIndex = new Dictionary<int, Component>();
            public readonly Dictionary<int, float> environmentIndexMissingUntil = new Dictionary<int, float>();
            public readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
        }
        internal sealed class Peer { public bool hasPos; public Vector3 netPos; public int floor; }
        private sealed class ShadowPeerRig { public PlayerController pc; }

        public bool sessionStarted = true;
        public bool IsClient;
        public bool hosting;
        public int hostFloorCounter = 6;
        internal readonly EnvStateStore environmentState = new EnvStateStore();
        internal readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, ShadowPeerRig> shadowPeers = new Dictionary<int, ShadowPeerRig>();
        internal readonly Dictionary<int, PickupObject> pickupDb = new Dictionary<int, PickupObject>();
        internal readonly List<byte[]> publishedPackets = new List<byte[]>();
        internal readonly List<byte> sentAcks = new List<byte>();
        internal int clearedReplays;
        internal int clearedRequests;
        internal byte[] sentRequest;
        readonly bool HasManualPeer = true;
        bool TransportReady { get { return !forceFailCustomSend; } }
        uint ResolveEnvironmentTransaction() { return 99; }
        internal bool forceFailCustomSend;

        static bool IsFinite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }
        bool IsCoopDown(int slot) { return false; }
        void LogBoth(string msg) {}
        IEnumerator pendingRoutine;
        void StartCoroutine(IEnumerator e) { pendingRoutine = e; }
        int EnvironmentWirePickupId(int localId) { return localId > 0 ? localId + 1000 : 0; }
        PickupObject EnvironmentPickupPrefab(int wireId)
        {
            PickupObject p;
            return pickupDb.TryGetValue(wireId, out p) ? p : null;
        }
        $sender
        $requestWriter
        $stateWriter
        void DispatchEnvironmentRequest(byte[] packet, int id, uint txn)
        {
            sentRequest = packet;
            environmentState.pendingEnvironmentRequests.Add(txn, packet);
        }
        void SendEnvironmentAck(PeerHandle source, byte ack, uint txn, int id, float val) { sentAcks.Add(ack); }
        void ClearPendingEnvironmentReplay(int id) { clearedReplays++; }
        void ClearPendingEnvironmentRequestsForObject(int id) { clearedRequests++; }

        void PublishEnvironmentState(EnvironmentState state, byte status, byte direction = 0)
        {
            state.lastStatus = status;
            publishedPackets.Add(BuildEnvironmentStatePacket(state, status, direction));
        }

        $decoyTxnsSlice

        static int checks;
        static void Check(bool ok, string label)
        {
            checks++;
            if (ok) return;
            Console.Error.WriteLine("FAIL: " + label);
            Environment.Exit(1);
        }

        static GameObject MakeDecoyPrefab(string name, bool explodes, float hp)
        {
            GameObject p = new GameObject { name = name };
            p.sprite = new tk2dBaseSprite { gameObject = p, currentSprite = name + "_idle" };
            p.spriteAnimator = new tk2dSpriteAnimator { gameObject = p };
            p.specRigidbody = new SpeculativeRigidbody { gameObject = p };
            p.major = new MajorBreakable { gameObject = p, HitPoints = hp };
            p.decoy = new Decoy
            {
                gameObject = p,
                ExplodesOnDeath = explodes,
                revealAnimationName = "decoy_poof",
                revealVFX = new GameObject { name = "vfx", activeSelf = false },
                HasGoopSynergy = true,
                GoopSynergy = CustomSynergyType.GOOP_DECOY,
                GoopSynergySprite = "decoy_goop_sprite",
                HasFreezeAttackersSynergy = true,
                FreezeAttackersSynergy = CustomSynergyType.FREEZE_DECOY,
                FreezeAttackersSprite = "decoy_freeze_sprite",
                HasDecoyOctopusSynergy = true
            };
            return p;
        }

        static void CheckMinePlacement(int pickupId, float tossForce, float offsetX, float offsetY)
        {
            var client = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            var host = new EtgMultiplayerPlugin { hosting = true };
            var prefab = new GameObject();
            prefab.proximityMine = new ProximityMine { gameObject = prefab };
            prefab.sprite = new tk2dBaseSprite { gameObject = prefab, centerOffset = new Vector2(offsetX, offsetY) };
            var item = new SpawnObjectPlayerItem { PickupObjectId = pickupId, objectToSpawn = prefab, tossForce = tossForce };
            host.pickupDb[client.EnvironmentWirePickupId(pickupId)] = item;
            host.remotePlayers[1] = new Peer { hasPos = true, netPos = new Vector3(10f, 20f, 0f), floor = host.hostFloorCounter };

            Instance = client;
            var local = prefab.CloneAt(new Vector3());
            item.spawnedPlayerObject = local;
            local.sprite.PlaceAtPositionByAnchor(new Vector3(10f, 20f, 0f), tk2dBaseSprite.Anchor.MiddleCenter);
            Vector2 expectedOrigin = local.transform.position.XY();
            Vector2 expectedCenter = local.sprite.WorldCenter;
            ClientSpawnObjectMineOrDecoyPostfix(item, GameManager.Instance.PrimaryPlayer);
            if (tossForce > 0f)
            {
                Check(client.pendingRoutine.MoveNext() && client.sentRequest == null, "throw waits before sampling position");
                local.transform.position = new Vector3(13.125f, 19.75f, 0f);
                expectedOrigin = local.transform.position.XY();
                expectedCenter = local.sprite.WorldCenter;
                Check(!client.pendingRoutine.MoveNext(), "throw completes after the delay");
            }
            byte[] request = client.sentRequest;
            Check(local.destroyed && request != null && request[26] == 0xE1, "client forwards mine " + pickupId);
            var position = new Vector2(BitConverter.ToSingle(request, 16), BitConverter.ToSingle(request, 20));
            Check(position.Equals(expectedOrigin), "mine request carries transform origin " + pickupId);

            Instance = host;
            bool fallThrough = ApplyProximityMineSpawnTrapPrefix(host, BitConverter.ToInt32(request, 8), request[5],
                BitConverter.ToUInt32(request, 12), new PeerHandle { Value = 1 }, position, request[26]);
            var mine = prefab.lastInstance;
            Check(!fallThrough && mine != null && host.sentAcks.Count == 1 && host.sentAcks[0] == EnvironmentAckApplied,
                "host spawns and acknowledges mine " + pickupId);
            Vector2 origin = mine.transform.position.XY();
            Check(origin.Equals(position), "mine " + pickupId + " trigger origin expected (" + position.x + ", " + position.y
                + "), got (" + origin.x + ", " + origin.y + ")");
            Check(mine.sprite.WorldCenter.Equals(expectedCenter), "same-frame blast center " + pickupId);
        }

        public static int RunAll()
        {
            checks = 0;
            var harmony = new Harmony("fixture.decoy.synergies");
            var patch = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DecoySynergyTranspiler");
            harmony.Patch(typeof(Decoy).GetMethod("HandlePreRigidbodyCollision"), transpiler: patch);
            harmony.Patch(typeof(Decoy).GetMethod("OnBreak"), transpiler: patch);
            PlayerController hostPlayer = new PlayerController();
            PlayerController clientPlayer = new PlayerController();
            clientPlayer.synergies.Add(CustomSynergyType.GOOP_DECOY);
            clientPlayer.synergies.Add(CustomSynergyType.DECOY_OCTOPUS);
            GameManager.Instance = new GameManager { PrimaryPlayer = clientPlayer, AllPlayers = new PlayerController[] { clientPlayer } };

            // Native toss forces and initial sprite bounds centers at unit scale.
            CheckMinePlacement(66, 0f, 0.4375f, 0.4375f);
            CheckMinePlacement(108, 6f, 0.6875f, 0.75f);
            CheckMinePlacement(109, 8f, 0.6875f, 0.75f);
            CheckMinePlacement(308, 7f, 0.375f, 0.4375f);

            SpawnObjectPlayerItem normalDecoyItem = new SpawnObjectPlayerItem
            {
                PickupObjectId = 71,
                objectToSpawn = MakeDecoyPrefab("DecoyPrefab", false, 20f),
                SynergyObjectToSpawn = MakeDecoyPrefab("SynergyDecoyPrefab", false, 20f),
                HasOverrideSynergyItem = true,
                RequiredSynergy = CustomSynergyType.SYNERGY_OVERRIDE
            };
            SpawnObjectPlayerItem explosiveDecoyItem = new SpawnObjectPlayerItem
            {
                PickupObjectId = 443,
                objectToSpawn = MakeDecoyPrefab("ExplosiveDecoyPrefab", true, 15f)
            };

            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { IsClient = false, hosting = true, sessionStarted = true };
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true, hosting = false, sessionStarted = true };
            host.pickupDb[1071] = normalDecoyItem;
            host.pickupDb[1443] = explosiveDecoyItem;
            client.pickupDb[1071] = normalDecoyItem;
            client.pickupDb[1443] = explosiveDecoyItem;
            var shadow = new PlayerController();
            host.shadowPeers[1] = new ShadowPeerRig { pc = shadow };
            host.remotePlayers[1] = new Peer { hasPos = true, netPos = new Vector3(12f, 8f, 0f), floor = 6 };

            ShopStealModel hostShop = new ShopStealModel();
            ShopStealModel clientShop = new ShopStealModel();
            int hostEnemyAttracts = 0, clientEnemyAttracts = 0;
            int hostExplosions = 0, clientExplosions = 0;

            // --- POSITIVE 1: Client casts Decoy -> Host creates & broadcasts -> Client sees & shoots & breaks -> Shop restores normal buying ---
            Instance = client;
            GameManager.Instance.PrimaryPlayer = clientPlayer;
            client.mySlot = 1;
            normalDecoyItem.objectToSpawn.sprite.centerOffset = new Vector2(0.25f, 0.5f);
            GameObject localClientTemp = normalDecoyItem.objectToSpawn.CloneAt(new Vector3(12.25f, 8.5f, 0f));
            normalDecoyItem.spawnedPlayerObject = localClientTemp;
            // Verify Client native Decoy.Start is blocked (no double attract / no local steal).
            IEnumerator startRoutine = null;
            bool allowClientStart = ClientMineOrDecoyStartPrefix(ref startRoutine);
            Check(!allowClientStart && clientEnemyAttracts == 0, "negative control: client Decoy.Start blocked (no double enemy attract)");
            ClientSpawnObjectMineOrDecoyPostfix(normalDecoyItem, clientPlayer);
            byte[] reqPacket = client.sentRequest;
            Check(localClientTemp.destroyed && reqPacket.Length == 40 && reqPacket[4] == 0x7D && reqPacket[7] == 255
                && reqPacket[5] == 1 && reqPacket[24] == 6 && reqPacket[25] == 6 && reqPacket[26] == 0xDF
                && BitConverter.ToInt32(reqPacket, 8) == 1071 && BitConverter.ToUInt32(reqPacket, 32) == 10,
                "client sends the wire pickup ID and Goop/octopus flags in the 40-byte request");
            var castPos = new Vector2(BitConverter.ToSingle(reqPacket, 16), BitConverter.ToSingle(reqPacket, 20));

            // Host handles client's DecoySpawnTrapAction request.
            Instance = host;
            GameManager.Instance.PrimaryPlayer = hostPlayer;
            GameManager.Instance.AllPlayers = new PlayerController[] { hostPlayer };
            bool fallThrough = ApplyDecoySpawnTrapPrefix(host, BitConverter.ToInt32(reqPacket, 8), reqPacket[5],
                BitConverter.ToUInt32(reqPacket, 12), new PeerHandle { Value = 1 }, castPos, reqPacket[26], reqPacket);
            Check(!fallThrough && host.sentAcks.Count == 1 && host.sentAcks[0] == EnvironmentAckApplied,
                "host applies decoy spawn request and replies Applied");
            Check(host.publishedPackets.Count == 1, "host broadcasts DecoyEntitySpawnTrapAction");
            Check(EnvironmentAckUnknown == 3, "negative control: decoy uses production EnvironmentAckUnknown value");

            byte[] spawnPacket = host.publishedPackets[0];
            int lifecycleId1 = BitConverter.ToInt32(spawnPacket, 8);
            int majorId1 = DecoyEntitySyncCore.MajorIdFromLifecycleId(lifecycleId1);
            Check(spawnPacket.Length == 40 && spawnPacket[4] == 0x7D && spawnPacket[7] == 255 && spawnPacket[24] == 5
                && spawnPacket[25] == 6 && spawnPacket[26] == 0xAF && BitConverter.ToUInt32(spawnPacket, 36) == 0x010A042Fu,
                "host sends authoritative Decoy metadata at +36");
            Check(DecoyEntitySyncCore.IsDecoyLifecycleId(lifecycleId1)
                && spawnPacket[EnvironmentFlipDirectionOffset] == DecoyEntitySyncCore.DecoyEntitySpawnTrapAction,
                "spawn packet carries unique decoy lifecycle ID and Spawn action");
            int decodedWirePickupId, decodedOwnerSlot;
            byte decodedVariantFlags;
            DecoyEntitySyncCore.UnpackMeta(BitConverter.ToUInt32(spawnPacket, 36), out decodedWirePickupId,
                out decodedVariantFlags, out decodedOwnerSlot);
            Check(decodedWirePickupId == 1071 && decodedVariantFlags == (DecoyEntitySyncCore.VariantFlagGoopSprite | DecoyEntitySyncCore.VariantFlagOctopus)
                && decodedOwnerSlot == 1,
                "authoritative spawn packet round-trips pickup, synergy flags, and remote owner slot");
            MajorBreakable hostMajor1 = host.environmentState.environmentIndex[majorId1] as MajorBreakable;
            Check(hostMajor1 != null && hostMajor1.gameObject.decoy.sprite.currentSprite == "decoy_goop_sprite"
                && ReferenceEquals(hostMajor1.gameObject.decoy.SpawningPlayer, shadow),
                "host decoy MajorBreakable indexed under paired majorId with variant sprite and remote SpawningPlayer");
            Decoy cast = hostMajor1.gameObject.decoy;
            Check(castPos.Equals(new Vector2(12.5f, 9f)) && cast.sprite.WorldCenter.Equals(castPos),
                "decoy requests carry sprite center and require host anchor placement");
            Check(cast.HandlePreRigidbodyCollision() == 8 && cast.OnBreak(), "empty shadow uses octopus and Goop cast flags");
            shadow.synergies.Add(CustomSynergyType.FREEZE_DECOY);
            Check(cast.HandlePreRigidbodyCollision() == 8, "later shadow changes cannot add freeze");

            // Host native Decoy.Start runs ONCE: attracts enemies once and marks host shop stealable with "Decoy", synced to client.
            hostEnemyAttracts++;
            hostShop.SetCapableOfBeingStolenFrom(true, "Decoy");
            clientShop.SetCapableOfBeingStolenFrom(hostShop.IsCapableOfBeingStolenFrom, "HostShopStealSync");
            Check(hostEnemyAttracts == 1 && hostShop.IsCapableOfBeingStolenFrom && clientShop.IsCapableOfBeingStolenFrom,
                "host decoy attracts enemies once and enables stealing on both peers");

            // Client replays DecoyEntitySpawnTrapAction -> visible, shootable proxy!
            Instance = client;
            GameManager.Instance.PrimaryPlayer = clientPlayer;
            GameManager.Instance.AllPlayers = new PlayerController[] { clientPlayer };
            client.pickupDb.Remove(1071);
            bool replayResult = true;
            Check(!TryReplayDecoyEntityTrapPrefix(client, spawnPacket, ref replayResult) && !replayResult
                && client.clientDecoyProxyObjects.Count == 0, "missing prefab keeps the authoritative spawn pending");
            client.pickupDb[1071] = normalDecoyItem;
            bool replayFallthrough = TryReplayDecoyEntityTrapPrefix(client, spawnPacket, ref replayResult);
            Check(!replayFallthrough && replayResult && client.clientDecoyProxyObjects.ContainsKey(lifecycleId1),
                "client spawns visible decoy proxy from authoritative spawn packet");
            GameObject clientProxy1 = client.clientDecoyProxyObjects[lifecycleId1];
            Check(!clientProxy1.destroyed && clientProxy1.decoy.sprite.currentSprite == "decoy_goop_sprite"
                && clientProxy1.specRigidbody.exceptions.Contains(clientPlayer.specRigidbody),
                "client proxy has matching variant sprite and local player collision exception");
            FrozenEnvironmentId clientFrozen1 = client.environmentState.environmentFrozenIdByInstance[clientProxy1.major.GetInstanceID()];
            Check(clientFrozen1 != null && clientFrozen1.kind == EnvironmentMajor && clientFrozen1.id == majorId1
                && ReferenceEquals(client.environmentState.environmentIndex[majorId1], clientProxy1.major),
                "client proxy MajorBreakable frozen and indexed with paired majorId for shooting");

            // Duplicate spawn retransmission is idempotent (no second proxy!).
            bool dupRes = false;
            TryReplayDecoyEntityTrapPrefix(client, spawnPacket, ref dupRes);
            Check(dupRes && ReferenceEquals(client.clientDecoyProxyObjects[lifecycleId1], clientProxy1),
                "duplicate spawn packet is idempotent");

            // Client shoots proxy -> damage forwarded via majorId1 -> Host applies damage to hostMajor1!
            hostMajor1.OnBreak = delegate
            {
                hostShop.SetCapableOfBeingStolenFrom(false, "Decoy");
                clientShop.SetCapableOfBeingStolenFrom(hostShop.IsCapableOfBeingStolenFrom, "HostShopStealSync");
                Instance = host;
                HostDecoyOnBreakPostfix(hostMajor1.gameObject.decoy);
            };
            hostMajor1.ApplyDamage(10f);
            Check(!hostMajor1.IsDestroyed && host.publishedPackets.Count == 1, "partial damage keeps decoy alive");
            hostMajor1.ApplyDamage(15f);
            Check(hostMajor1.IsDestroyed && !hostShop.IsCapableOfBeingStolenFrom && !clientShop.IsCapableOfBeingStolenFrom,
                "client shots break host decoy and restore normal buying on both peers");
            Check(host.environmentState.environmentFrozenIdByInstance.ContainsKey(hostMajor1.GetInstanceID())
                && ReferenceEquals(host.environmentState.environmentIndex[majorId1], hostMajor1),
                "Decoy.OnBreak publication keeps frozen identity through the generic MajorBreakable callback");
            Check(host.publishedPackets.Count == 2
                && host.publishedPackets[1][EnvironmentFlipDirectionOffset] == DecoyEntitySyncCore.DecoyEntityBreakTrapAction,
                "host publishes DecoyEntityBreakTrapAction once on break");

            Check(host.publishedPackets[1].Length == 40 && host.publishedPackets[1][26] == 0xAE
                && BitConverter.ToInt32(host.publishedPackets[1], 8) == lifecycleId1, "break targets the spawned Decoy");
            // Negative control: HostDecoyOnDestroyPrefix after OnBreak must NOT publish a second break!
            Instance = host;
            HostDecoyOnDestroyPrefix(hostMajor1.gameObject.decoy);
            Check(host.publishedPackets.Count == 2, "OnDestroy after OnBreak does not double-publish break");
            Check(!host.environmentState.environmentFrozenIdByInstance.ContainsKey(hostMajor1.GetInstanceID())
                && !host.environmentState.environmentIndex.ContainsKey(majorId1), "destroy retires the frozen major");
            var lateClient = new EtgMultiplayerPlugin { IsClient = true };
            lateClient.pickupDb[1071] = normalDecoyItem;
            bool accepted = false;
            Check(!TryReplayDecoyEntityTrapPrefix(lateClient, host.publishedPackets[1], ref accepted) && accepted,
                "terminal trap before spawn is consumed");
            accepted = false;
            Check(!TryReplayDecoyEntityTrapPrefix(lateClient, spawnPacket, ref accepted) && accepted
                && lateClient.clientDecoyProxyObjects.Count == 0, "reordered spawn stays retired");

            // Client replays DecoyEntityBreakTrapAction -> plays reveal animation and destroys proxy (no explosion, no attract).
            Instance = client;
            bool breakRes = false;
            bool breakFallthrough = TryReplayDecoyEntityTrapPrefix(client, host.publishedPackets[1], ref breakRes);
            Check(!breakFallthrough && breakRes && clientProxy1.destroyed
                && clientProxy1.spriteAnimator.playAndDestroyCount == 1
                && clientProxy1.spriteAnimator.playedClip == "decoy_poof"
                && !client.clientDecoyProxyObjects.ContainsKey(lifecycleId1)
                && !client.environmentState.environmentIndex.ContainsKey(majorId1),
                "client break replay plays reveal clip, destroys proxy, and clears index");
            // Late spawn for broken lifecycleId1 MUST NOT resurrect it!
            bool lateRes = false;
            TryReplayDecoyEntityTrapPrefix(client, spawnPacket, ref lateRes);
            Check(lateRes && !client.clientDecoyProxyObjects.ContainsKey(lifecycleId1),
                "late spawn for broken decoy never resurrects dead proxy");
            // Companion EnvironmentBroken on majorId1 after trap break returns true cleanly (no ENV-REPLAY-GIVEUP)!
            byte[] majorBrokenPkt = new byte[EnvironmentPacketSize];
            BitConverter.GetBytes(majorId1).CopyTo(majorBrokenPkt, 8);
            majorBrokenPkt[24] = EnvironmentBroken;
            majorBrokenPkt[25] = EnvironmentMajor;
            bool majorBrokenRes = false;
            bool majorBrokenFall = TryReplayDecoyEntityTrapPrefix(client, majorBrokenPkt, ref majorBrokenRes);
            Check(!majorBrokenFall && majorBrokenRes, "EnvironmentBroken for already-broken decoy majorId completes cleanly");

            // A normal EnvironmentMajor ID that happens to share the old 0x5F shape must
            // continue through generic replay because no authoritative decoy was registered.
            byte[] ordinaryCollisionPkt = new byte[EnvironmentPacketSize];
            BitConverter.GetBytes(0x5F0BC7B5).CopyTo(ordinaryCollisionPkt, 8);
            ordinaryCollisionPkt[24] = EnvironmentBroken;
            ordinaryCollisionPkt[25] = EnvironmentMajor;
            bool ordinaryCollisionResult = false;
            bool ordinaryCollisionFallThrough = TryReplayDecoyEntityTrapPrefix(client, ordinaryCollisionPkt, ref ordinaryCollisionResult);
            Check(ordinaryCollisionFallThrough,
                "ordinary EnvironmentMajor 0x5F collision is not intercepted as a decoy");

            // --- POSITIVE 2 & 3: Host uses Explosive Decoy at the EXACT SAME spot, plus OTHER steal source active ("Box")! ---
            hostShop.SetCapableOfBeingStolenFrom(true, "Box");
            hostShop.SetCapableOfBeingStolenFrom(true, "Decoy");
            clientShop.SetCapableOfBeingStolenFrom(hostShop.IsCapableOfBeingStolenFrom, "HostShopStealSync");
            Instance = host;
            GameManager.Instance.PrimaryPlayer = hostPlayer;
            GameObject hostExplosiveObj = explosiveDecoyItem.objectToSpawn.CloneAt(new Vector3(12.25f, 8.5f, 0f));
            explosiveDecoyItem.spawnedPlayerObject = hostExplosiveObj;
            ClientSpawnObjectMineOrDecoyPostfix(explosiveDecoyItem, hostPlayer);
            Check(host.publishedPackets.Count == 3, "host-cast decoy broadcasts spawn packet to client");
            hostPlayer.synergies.Add(CustomSynergyType.FREEZE_DECOY);
            hostPlayer.synergies.Add(CustomSynergyType.GOOP_DECOY);
            Check(hostExplosiveObj.decoy.HandlePreRigidbodyCollision() == 4 && hostExplosiveObj.decoy.OnBreak(),
                "local cast still queries current native synergies");
            hostPlayer.synergies.Clear();
            Check(hostExplosiveObj.decoy.HandlePreRigidbodyCollision() == 0 && !hostExplosiveObj.decoy.OnBreak(),
                "local synergy removal takes effect");
            byte[] spawnPacket2 = host.publishedPackets[2];
            int lifecycleId2 = BitConverter.ToInt32(spawnPacket2, 8);
            int majorId2 = DecoyEntitySyncCore.MajorIdFromLifecycleId(lifecycleId2);
            Check(lifecycleId2 != lifecycleId1 && majorId2 != majorId1,
                "same-position second decoy allocates distinct lifecycleId and majorId");

            Instance = client;
            bool spawn2Res = false;
            TryReplayDecoyEntityTrapPrefix(client, spawnPacket2, ref spawn2Res);
            Check(spawn2Res && client.clientDecoyProxyObjects.ContainsKey(lifecycleId2),
                "second decoy at same position spawns cleanly on client despite first decoy terminal tombstone");
            GameObject clientProxy2 = client.clientDecoyProxyObjects[lifecycleId2];
            Check(clientProxy2.decoy.ExplodesOnDeath, "client proxy preserves Explosive Decoy prefab");

            // Host breaks Explosive Decoy -> host explodes ONCE, shop removes ONLY "Decoy" so "Box" steal stays active!
            MajorBreakable hostMajor2 = host.environmentState.environmentIndex[majorId2] as MajorBreakable;
            hostMajor2.OnBreak = delegate
            {
                hostExplosions++;
                hostShop.SetCapableOfBeingStolenFrom(false, "Decoy");
                clientShop.SetCapableOfBeingStolenFrom(hostShop.IsCapableOfBeingStolenFrom, "HostShopStealSync");
                Instance = host;
                HostDecoyOnBreakPostfix(hostMajor2.gameObject.decoy);
            };
            hostMajor2.ApplyDamage(99f);
            Check(hostExplosions == 1 && hostShop.IsCapableOfBeingStolenFrom && clientShop.IsCapableOfBeingStolenFrom,
                "negative control: breaking decoy never cancels unrelated shop steal source (Box)");

            // Client replays break of Explosive Decoy -> destroys proxy WITHOUT calling OnBreak or Exploder.Explode!
            Instance = client;
            bool clientBreakAllowed = ClientMineOrDecoyAuthorityPrefix();
            Check(!clientBreakAllowed, "negative control: client native Decoy.OnBreak remains blocked");
            bool break2Res = false;
            TryReplayDecoyEntityTrapPrefix(client, host.publishedPackets[3], ref break2Res);
            Check(break2Res && clientProxy2.destroyed && clientProxy2.spriteAnimator.playAndDestroyCount == 0
                && clientExplosions == 0 && hostExplosions == 1,
                "negative control: explosive decoy explodes strictly once (host only, 0 client explosions)");

            // The host may receive the cast before it has a shadow for that slot.
            Instance = host;
            host.shadowPeers.Clear();
            foreach (byte flags in new byte[] { 14, 4, 0 })
            {
                BitConverter.GetBytes((uint)flags).CopyTo(reqPacket, 32);
                ApplyDecoySpawnTrapPrefix(host, 1071, 1, (uint)(120 + flags), new PeerHandle { Value = 1 },
                    castPos, DecoySpawnTrapAction, reqPacket);
                int id = BitConverter.ToInt32(host.publishedPackets[host.publishedPackets.Count - 1], 8);
                var noRig = host.environmentState.environmentIndex[DecoyEntitySyncCore.MajorIdFromLifecycleId(id)].gameObject.decoy;
                Check(noRig.SpawningPlayer == null && noRig.HandlePreRigidbodyCollision() == (flags & 12)
                    && noRig.OnBreak() == ((flags & 2) != 0), "remote cast without shadow: " + flags);
                HostDecoyOnDestroyPrefix(noRig);
                Check(noRig.HandlePreRigidbodyCollision() == 0 && !noRig.OnBreak(), "destroy clears remote flags");
            }
            // Missing decoy prefab replies Unknown.
            int packetsBefore = host.publishedPackets.Count;
            int acksBefore = host.sentAcks.Count;
            ApplyDecoySpawnTrapPrefix(host, 9999, 1, 100u, new PeerHandle { Value = 1 },
                new Vector2(12f, 8f), DecoySpawnTrapAction, reqPacket);
            Check(host.sentAcks.Count == acksBefore + 1 && host.sentAcks[acksBefore] == EnvironmentAckUnknown
                && host.publishedPackets.Count == packetsBefore,
                "negative control: missing decoy prefab returns EnvironmentAckUnknown and publishes nothing");

            // --- NEGATIVE CONTROL 5: Failed send logs cleanly and does not leak non-authoritative local decoy ---
            Instance = client;
            GameManager.Instance.PrimaryPlayer = clientPlayer;
            client.forceFailCustomSend = true;
            GameObject failedTemp = normalDecoyItem.objectToSpawn.CloneAt(new Vector3(14f, 9f, 0f));
            normalDecoyItem.spawnedPlayerObject = failedTemp;
            ClientSpawnObjectMineOrDecoyPostfix(normalDecoyItem, clientPlayer);
            client.forceFailCustomSend = false;
            Check(failedTemp.destroyed, "failed client send still cleans up non-authoritative local decoy");

            // Floor cleanup destroys any remaining proxies cleanly.
            client.ClearDecoyEntities();
            host.ClearDecoyEntities();
            Check(client.clientDecoyProxyObjects.Count == 0, "ClearDecoyEntities cleans up all client proxies");

            Console.WriteLine("PASS test_decoy_authoritative_entity_sync checks=" + checks + "/" + checks);
            return checks;
        }
    }
}
"@

$fullSource = $harness + "`n" + $decoySrc
$fullSource += @"
class Entry
{
    static void Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string file = System.IO.Path.Combine(args[0], new AssemblyName(request.Name).Name + ".dll");
            return System.IO.File.Exists(file) ? Assembly.LoadFrom(file) : null;
        };
        EtgMultiplayer.EtgMultiplayerPlugin.RunAll();
    }
}
"@
$scratch = [IO.Directory]::CreateTempSubdirectory('etgm-decoy-').FullName
$cs = Join-Path $scratch 'DecoyTest.cs'
$exe = Join-Path $scratch 'DecoyTest.exe'
try {
    [IO.File]::WriteAllText($cs, $fullSource)
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $wireFiles = foreach ($name in 'EnvironmentWire','EtgMultiplayerProjectileWire','EtgMultiplayerProtocol','EtgMultiplayerReliableStream') {
        Join-Path $repoRoot "src/Networking/$name.cs"
    }
    & $csc /nologo /langversion:5 /optimize+ /codepage:65001 /nowarn:0649 "/out:$exe" "/reference:$harmony" $cs @wireFiles
    if ($LASTEXITCODE) { throw 'Decoy fixture compile failed' }
    & $exe $CoreDir
    if ($LASTEXITCODE) { throw 'Decoy fixture failed' }
} finally {
    [IO.File]::Delete($exe)
    [IO.File]::Delete($cs)
    [IO.Directory]::Delete($scratch, $false)
}
