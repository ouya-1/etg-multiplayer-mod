using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using Dungeonator;
using HarmonyLib;
using Mono.Cecil;
using UnityEngine;
using EmitOpCodes = System.Reflection.Emit.OpCodes;

namespace UnityEngine
{
    public class Object
    {
        private static int nextId;
        private readonly int identity = ++nextId;
        public bool destroyed;
        public int GetInstanceID() { return identity; }
        public static void Destroy(Object value) { value.destroyed = true; }
        public static void DontDestroyOnLoad(Object target) { }
    }
    public class Component : Object
    {
        public string name;
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
    }
    public class Transform : Component { public Vector3 position; }
    public class GameObject : Object
    {
        public readonly Transform transform;
        private readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public int layer;
        public GameObject() { transform = new Transform { gameObject = this }; }
        public void Add(Component component) { components[component.GetType()] = component; component.gameObject = this; }
        public T GetComponent<T>() where T : Component
        {
            Component component;
            return components.TryGetValue(typeof(T), out component) ? (T)component : null;
        }
        public void SetLayerRecursively(int value) { layer = value; }
    }
    public sealed class Coroutine : Object { }
    public class MonoBehaviour : Component
    {
        public readonly List<IEnumerator> running = new List<IEnumerator>();
        public readonly List<IEnumerator> stopped = new List<IEnumerator>();
        public Coroutine StartCoroutine(IEnumerator routine)
        {
            if (routine.MoveNext()) running.Add(routine);
            return new Coroutine();
        }
        public void StopCoroutine(IEnumerator routine) { stopped.Add(routine); running.Remove(routine); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public RoomHandler GetAbsoluteRoom() { return RoomHandler.Shared; }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(0f, 0f, 0f); } }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
        public static Vector3 operator +(Vector3 left, Vector3 right)
        { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public static Color white { get { return new Color(1f, 1f, 1f, 1f); } }
    }
    public struct Vector4 { public float x, y, z, w; }
    public sealed class Material
    {
        public Color GetColor(string name) { return Color.white; }
        public Vector4 GetVector(string name) { return new Vector4(); }
    }
    public sealed class Renderer { public bool enabled = true; public Material material = new Material(); }
    public static class Time { public static float unscaledTime = 10f; public static int frameCount; }
    public static class Mathf { public static float Max(float left, float right) { return Math.Max(left, right); } }
    public static class LayerMask { public static int NameToLayer(string name) { return name == "FG_Reflection" ? 7 : 8; } }
}

namespace Dungeonator
{
    public sealed class RoomHandler { public static readonly RoomHandler Shared = new RoomHandler(); }
}
public struct IntVector2 { public int x, y; }
public enum PlayerInputState { NoInput, AllInput }
public enum ColliderType { HitBox }
public enum PlayableCharacters { Pilot, Eevee }
public enum CollisionLayer { EnemyHitBox, EnemyCollider }
public static class CollisionMask
{
    public static int LayerToMask(params CollisionLayer[] layers) { return 1; }
}
public sealed class PhysicsEngine
{
    public static readonly PhysicsEngine Instance = new PhysicsEngine();
    public void RegisterOverlappingGhostCollisionExceptions(SpeculativeRigidbody body) { }
}
public static class SpriteOutlineManager
{
    public enum OutlineType { NORMAL, EEVEE }
    public static bool HasOutline(MockSprite sprite) { return true; }
    public static void AddOutlineToSprite(MockSprite sprite, Color color, float offset, float cutoff, OutlineType type) { }
    public static void ToggleOutlineRenderers(MockSprite sprite, bool visible) { }
}
public class PassiveItem { public int PickupObjectId; public string DisplayName; }
public sealed class CompanionItem : PassiveItem { public GameObject ExtantCompanion; }
public sealed class CompanionController : Component { }
public sealed class SackKnightController : Component
{
    public enum SackKnightPhase { BASIC, HOLY_KNIGHT, ANGEL }
    public SackKnightPhase CurrentForm;
}
public sealed class PixelCollider { public Vector2 UnitCenter; public Vector2 UnitDimensions = new Vector2(1f, 2f); }
public sealed class SpeculativeRigidbody : Component
{
    public delegate void MovementRestrictorDelegate(SpeculativeRigidbody body, IntVector2 previous,
        IntVector2 current, ref bool valid);
    public MovementRestrictorDelegate MovementRestrictor;
    public bool CollideWithOthers = true, enabled = true, CollideWithTileMap = true;
    public void AddCollisionLayerIgnoreOverride(int mask) { }
    public Vector2 Velocity;
    public PixelCollider HitboxPixelCollider = new PixelCollider();
    public Vector2 GetUnitCenter(ColliderType type) { return transform.position; }
    public void Reinitialize() { }
}
public sealed class MockGun { public void CeaseAttack(bool value) { } }
public sealed class MockKnockback { public void SetImmobile(bool value, string reason) { } }
public sealed class MockSprite
{
    public Color color = new Color(1f, 1f, 1f, 1f);
    public Renderer renderer = new Renderer();
    public GameObject gameObject = new GameObject();
}
public sealed class MockAnimator
{
    public string clip;
    public string GetClipByName(string value) { return value; }
    public void Play(string value) { clip = value; }
    public void Stop() { clip = null; }
}
public sealed class HealthHaver : Component
{
    public float health = 6f, maximum = 6f, Armor;
    public bool IsVulnerable = true, PreventAllDamage;
    public bool IsDead { get { return health <= 0f && Armor <= 0f; } }
    public void FullHeal() { health = maximum; }
    public float GetCurrentHealth() { return health; }
    public float GetMaxHealth() { return maximum; }
}
public sealed class PlayerController : MonoBehaviour
{
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly MockSprite sprite = new MockSprite();
    public readonly MockAnimator spriteAnimator = new MockAnimator();
    public readonly MockGun CurrentGun = new MockGun();
    public MockGun CurrentSecondaryGun;
    public readonly MockKnockback knockbackDoer = new MockKnockback();
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public readonly HashSet<string> inputs = new HashSet<string>();
    public bool IsGhost, IsFalling, ForceZeroHealthState, pitDamageAllowed, pitAnimationDone;
    public bool IsVisible = true, m_handlingQueuedAnimation;
    public Color m_ghostChargedColor, m_ghostUnchargedColor, outlineColor;
    public PlayableCharacters characterIdentity;
    public Vector2 knockbackComponent, immutableKnockbackComponent, ImpartedVelocity;
    public void ChangeSpecialShaderFlag(int flag, float value) { }
    public void ChangeFlatColorOverride(Color value) { }
    public void ToggleShadowVisiblity(bool value) { }
    public int DeathsThisRun, nativeStarts, nativeConsumptions, nativeDisposals, pitDisposals, nativeInvulnerability;
    public bool gunVisible = true, handVisible = true, attachedVisible = true;
    public PlayerInputState CurrentInputState = PlayerInputState.AllInput;
    private RoomHandler m_currentRoom, m_roomBeforeExit, m_previousExitLinkedRoom;
    private bool m_inExitLastFrame;
    public bool InExitCell;
    public object CurrentExitCell;
    public Vector2 CenterPosition { get { return transform.position; } }
    public PlayerController()
    {
        gameObject = new GameObject();
        gameObject.Add(healthHaver); gameObject.Add(specRigidbody);
    }
    public void SetInputOverride(string reason) { inputs.Add(reason); }
    public void ClearInputOverride(string reason) { inputs.Remove(reason); }
    public void ForceStopDodgeRoll() { }
    public void ToggleGunRenderers(bool value, string reason) { gunVisible = value; }
    public void ToggleHandRenderers(bool value, string reason) { handVisible = value; }
    private void ToggleAttachedRenderers(bool value) { attachedVisible = value; }
    private IEnumerator HandleDeath_CR()
    {
        nativeStarts++;
        bool falling = IsFalling;
        try
        {
            CurrentInputState = PlayerInputState.NoInput;
            ToggleAttachedRenderers(false);
            yield return "photograph";
            yield return "hero-run";
            EtgMultiplayer.EtgMultiplayerPlugin.HeroSacrificeFullHeal(healthHaver);
            if (ForceZeroHealthState) healthHaver.Armor = 6f;
            nativeConsumptions++;
            passiveItems.RemoveAt(passiveItems.Count - 1);
            CurrentInputState = PlayerInputState.AllInput;
            ToggleGunRenderers(true, "death"); ToggleHandRenderers(true, "death"); ToggleAttachedRenderers(true);
            EtgMultiplayer.EtgMultiplayerPlugin.HeroSacrificeUnpause(GameManager.Instance);
            EtgMultiplayer.EtgMultiplayerPlugin.HeroSacrificePreventPausing(GameManager.Instance, false);
            EtgMultiplayer.EtgMultiplayerPlugin.HeroSacrificeClearMultiplier(GameManager.Instance.gameObject);
            EtgMultiplayer.EtgMultiplayerPlugin.HeroSacrificeKnockback(CenterPosition, 50f, 5f);
            if (falling) StartCoroutine(EtgMultiplayer.EtgMultiplayerPlugin.HeroSacrificePitRespawn(this, Vector2.zero));
            healthHaver.IsVulnerable = true;
            nativeInvulnerability = 9;
        }
        finally { nativeDisposals++; }
    }
    private IEnumerator PitRespawn(Vector2 splashPoint)
    {
        try
        {
            pitDamageAllowed = !healthHaver.PreventAllDamage;
            IsFalling = false;
            yield return "pit-animation";
            pitAnimationDone = true;
            CurrentInputState = PlayerInputState.AllInput;
            specRigidbody.CollideWithOthers = true;
        }
        finally { pitDisposals++; }
    }
}
public sealed class GameManager : Component
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public bool IsPaused, IsFoyer;
    public bool PreventPausing { get; set; }
    public int pauses, releases;
    public int gameOvers;
    public GameManager() { gameObject = new GameObject(); }
    public void PauseRaw(bool prevent) { IsPaused = true; PreventPausing = prevent; pauses++; }
    public void ForceUnpause() { IsPaused = false; releases++; BraveTime.ClearMultiplier(gameObject); }
    public void DoGameOver()
    {
        if (!EtgMultiplayer.EtgMultiplayerPlugin.CoopGameOverPrefix()) return;
        gameOvers++;
        PauseRaw(true);
    }
}
public static class BraveTime
{
    public static int registrations, clears;
    public static void RegisterTimeScaleMultiplier(float value, GameObject source) { registrations++; }
    public static void ClearMultiplier(GameObject source) { clears++; }
}
public static class BraveInput { public static bool AllowPausedRumble; }
public static class AkSoundEngine
{
    public static readonly List<string> events = new List<string>();
    public static void PostEvent(string name, GameObject source) { events.Add(name); }
}
public sealed class Pixelator
{
    public static readonly Pixelator Instance = new Pixelator();
    public bool DoFinalNonFadedLayer;
    public Color FadeColor;
    public void FadeToColor(float duration, Color color, bool reverse = false) { }
    public void LerpToLetterbox(float target, float duration) { }
}
public static class Exploder
{
    public static readonly List<Vector3> positions = new List<Vector3>();
    public static void DoRadialKnockback(Vector3 position, float force, float radius) { positions.Add(position); }
}
public static class PlayerStats { public static int GetTotalCurse() { return 0; } }

namespace EtgMultiplayer
{
    internal sealed class CompatPickupWireMap { }
    internal static class CompatEquipmentRefs
    {
        internal static string MapText(CompatPickupWireMap map, string text, bool toWire) { return text; }
    }
    public partial class EtgMultiplayerPlugin : MonoBehaviour
    {
        private const int MaxPeers = 3;
        private const float PeerTimeout = 15f;
        private const uint Magic = 0x4D475445;
        public static EtgMultiplayerPlugin Instance;
        private byte mySlot;
        private int myFloor = 2, hostFloorCounter = 2, statsRevision;
        private uint vitalsRevision;
        private int vitalsReportPage;
        private readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        private float vitalsSendTimer, vitalsBroadcastTimer, coopLifeSendTimer, statsTimer;
        private bool IsClient, hosting = true, sessionStarted = true, localDowned, settlementPending, settlementFinalized;
        private bool settlementVisible, panelOpen, suppressWipeDeathAnimation;
        private PlayerController recoveryProtectedPlayer;
        private bool recoverySavedPreventDamage;
        private bool nativeDeathPageOwnsSettlement;
        private byte terminalSettlementPhase;
        private byte[] finalSettlementPacket;
        private bool ClientEndingReplayRequired, victorySettlementRequested;
        private bool RosterAllDead() { return false; }
        private void ApplyHostDirectedGhostWait() { }
        private void RecordPersonalSlotEquipmentText(int slot, string text) { }
        private void PruneClientReflectionReports(float now, bool force) { }
        private void TickProjectileContactRetries() { }
        private void MarkStatsBroadcastDirty() { statsTimer = 0f; }
        partial void ObserveBossFlawlessVitals(int slot, PlayerVitals previous, PlayerVitals incoming);
        private void BeginSettlement(byte reason) { settlementPending = true; }
        private void CaptureSettlementPortraits() { }
        private void CaptureRuntimeWeaponIcons() { }
        private void FreezeLocalRunControls() { }
        private bool hostFloorLoading;
        private byte teamCloneSlot;
        private string deathSummaryOpenReport;
        private Guid participantId;
        private byte localLifePhase;
        private float localRecoveryStart;
        private long coopLifeStaleSlots, coopReviveRetries, coopReviveCameraFeedback, coopWipeReleases;
        private string coopDeathVerdict;
        private PlayerController coopProtectedPlayer;
        private int coopProtectedPlayerId;
        private bool coopSavedPreventDamage, coopSavedCollisions;
        private Color coopSavedColor;
        private PlayerController cookieRevivingPlayer;
        private IEnumerator cookieRevival;
        private bool localCloneWaiting, localGunSoulWaiting;
        private Vector2 localDownAnchor;
        private void RecoverCoopPitFall(PlayerController player) { }
        private SpeculativeRigidbody ghostMovementBody;
        private RoomHandler ghostDepartureRoom;
        private static bool IsPermanentSecretRoom(RoomHandler room) { return false; }
        private void RestrictGhostMovement(SpeculativeRigidbody body, IntVector2 previous,
            IntVector2 current, ref bool valid) { }
        private void ReleaseGhostCorpse(int slot) { }
        private sealed class GunSoulResetPlan { }
        private struct WaitBoundary { public byte Slot; }
        private WaitBoundary reconnectWait; // This revival fixture models a running world.
        private GunSoulResetPlan gunSoulReset;
        private bool coopChestMode;
        private PlayerController chestRevivingPlayer;
        private IEnumerator chestRevival;
        private void ClearChestRevival() { }
        private PlayerController bossRevivingPlayer;
        private IEnumerator bossRevival;
        private void ClearBossRevival() { }
        private void ClearCookieRevival() { }
        private IEnumerator RunBossRevival(PlayerController player) { yield break; }
        private void SetCoopChestMode(bool enabled) { coopChestMode = enabled; }
        private void UpdateCoopChestMode() { }
        private IEnumerator RunChestRevival(PlayerController player, Vector2 position, bool delay) { yield break; }
        private int ordinaryRestores, fullRestores, traceStarts, gameOvers;
        private readonly GameManager game = new GameManager();
        private readonly List<byte[]> broadcasts = new List<byte[]>();
        private readonly List<byte[]> reports = new List<byte[]>();
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private sealed class Peer
        {
            public int assignedSlot, floor = 2;
            public float lastRx, lastPacketTime = Time.unscaledTime;
            public bool recoveryRequired, hasPos = true;
            public Vector2 netPos;
        }
        private sealed class PlayerRunStats
        {
            public double damageTaken;
            public int deaths, revives, revision;
            public string cardItemsText;
        }
        private sealed class PendingProjectileContact { public float nextSend; public byte[] packet; }
        private readonly Dictionary<int, PendingProjectileContact> pendingProjectileContacts = new Dictionary<int, PendingProjectileContact>();
        private int manualPeer;
        private static int checks, failures;
        private void Select() { Instance = this; GameManager.Instance = game; }
        private bool LocalVitalsReady() { return sessionStarted && (IsClient ? mySlot > 0 : hosting); }
        private void LogBoth(string message) { }
        private void TickPlayerStats(float delta) { }
        private void TickCrestOfferings(float delta) { }
        private byte CollectLocalMeterBits() { return 0; }
        private string SelfEquipText() { return "7,8"; }
        private void NotePlayerCurse(int slot, byte curse) { }
        private void NotePlayerMeters(int slot, byte meter) { }
        private void ApplyCardItemsText(PlayerRunStats stats, string text) { stats.cardItemsText = text; }
        private void BroadcastPlayerVitals() { }
        private void SendTo(byte[] packet, int target) { reports.Add(packet); }
        private void SendWorldPacket(byte[] packet, int target) { reports.Add(packet); }
        private void BroadcastRunPacket(byte[] packet) { broadcasts.Add(packet); }
        private bool CoopPastDuelClaimsDeath(PlayerController player) { return false; }
        private bool TryBeginTeamClone() { return false; }
        private bool TryBeginGunSoulReset() { return false; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static Guid SlotIdentity(int slot) { return new Guid("00000000-0000-0000-0000-" + (slot + 1).ToString("D12")); }
        private Guid ParticipantForSlot(int slot) { return SlotIdentity(slot); }
        private static Guid ReadParticipantId(byte[] packet, int offset)
        {
            byte[] identity = new byte[16]; Array.Copy(packet, offset, identity, 0, 16); return new Guid(identity);
        }
        private PlayerRunStats GetRunStats(int slot)
        {
            PlayerRunStats stats;
            if (!runStats.TryGetValue(slot, out stats)) runStats[slot] = stats = new PlayerRunStats();
            return stats;
        }
        private IEnumerator RunCookieRevival(PlayerController player) { yield break; }
        private void BeginRevivalTraversalTrace() { traceStarts++; }
        private void RestoreCoopPlayerNative(PlayerController player, bool heal, bool owned,
            bool damage, bool collision, Color color, Action validate)
        {
            player.IsGhost = false;
            if (heal)
            {
                ordinaryRestores++;
                if (player.ForceZeroHealthState) player.healthHaver.Armor = 2f;
                else player.healthHaver.health = 1f;
                player.nativeInvulnerability = 2;
            }
            else fullRestores++;
            player.healthHaver.PreventAllDamage = damage;
            player.specRigidbody.CollideWithOthers = collision;
            player.ClearInputOverride(CoopDownInput);
            player.sprite.color = color;
        }
        private static EtgMultiplayerPlugin Endpoint(int slot = 0, bool robot = false)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { mySlot = (byte)slot, IsClient = slot != 0, hosting = slot == 0 };
            plugin.participantId = SlotIdentity(slot);
            plugin.game.PrimaryPlayer = new PlayerController { ForceZeroHealthState = robot };
            plugin.game.PrimaryPlayer.transform.position = new Vector3(slot * 10f, 3f, 0f);
            for (int peerSlot = 0; peerSlot < 4; peerSlot++)
            {
                Peer peer = new Peer { assignedSlot = peerSlot, netPos = new Vector2(peerSlot * 10f, 3f) };
                plugin.remotePlayers[peerSlot] = peer;
                if (peerSlot > 0) plugin.peers[peerSlot] = peer;
            }
            plugin.Select();
            return plugin;
        }
        private void RemoteDown(int slot, byte flags)
        {
            PlayerVitals report = new PlayerVitals { sequence = 1, flags = flags, deaths = 1, maximum = 6f,
                hitboxSize = new Vector2(1f, 2f), lastPacket = Time.unscaledTime };
            AcceptPlayerVitals(slot, report, remotePlayers[slot].netPos);
        }
        private static CompanionItem Pig()
        {
            GameObject companion = new GameObject(); companion.Add(new CompanionController { name = "Pig(Clone)" });
            return new CompanionItem { PickupObjectId = 324, DisplayName = "hero", ExtantCompanion = companion };
        }
        private static void Check(bool condition, string name)
        {
            checks++;
            if (condition) return;
            failures++; Console.WriteLine("FAIL " + name);
        }
        private bool Advance(IEnumerator routine)
        {
            Select(); bool pending = routine.MoveNext(); if (!pending) running.Remove(routine); return pending;
        }
        private void TickReport()
        {
            Select(); game.PrimaryPlayer.specRigidbody.HitboxPixelCollider.UnitCenter = game.PrimaryPlayer.transform.position;
            vitalsSendTimer = 0f; TickPlayerVitals(0.2f);
        }
        private static void NativeMetadata(string path)
        {
            using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(path))
            {
                TypeDefinition player = assembly.MainModule.Types.Single(type => type.Name == "PlayerController");
                MethodDefinition factory = player.Methods.Single(method => method.Name == "HandleDeath_CR");
                MethodReference constructor = (MethodReference)factory.Body.Instructions.Single(instruction => instruction.OpCode.Code == Mono.Cecil.Cil.Code.Newobj).Operand;
                TypeDefinition iterator = player.NestedTypes.Single(type => type.FullName == constructor.DeclaringType.FullName);
                MethodDefinition move = iterator.Methods.Single(method => method.Name == "MoveNext");
                MethodInfo[] fakeMethods = {
                    AccessTools.Method(typeof(GameManager), "ForceUnpause"), AccessTools.PropertySetter(typeof(GameManager), "PreventPausing"),
                    AccessTools.Method(typeof(BraveTime), "ClearMultiplier"), AccessTools.Method(typeof(HealthHaver), "FullHeal"),
                    AccessTools.Method(typeof(Exploder), "DoRadialKnockback"), AccessTools.Method(typeof(PlayerController), "PitRespawn") };
                string[] names = { "ForceUnpause", "set_PreventPausing", "ClearMultiplier", "FullHeal", "DoRadialKnockback", "PitRespawn" };
                string[] replacements = { "HeroSacrificeUnpause", "HeroSacrificePreventPausing", "HeroSacrificeClearMultiplier", "HeroSacrificeFullHeal", "HeroSacrificeKnockback", "HeroSacrificePitRespawn" };
                Dictionary<string, System.Reflection.Emit.OpCode> opcodes = typeof(EmitOpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
                    .Where(field => field.FieldType == typeof(System.Reflection.Emit.OpCode)).Select(field => (System.Reflection.Emit.OpCode)field.GetValue(null))
                    .ToDictionary(opcode => opcode.Name);
                ILGenerator generator = new DynamicMethod("MetadataLabels", typeof(void), Type.EmptyTypes).GetILGenerator();
                Dictionary<Mono.Cecil.Cil.Instruction, Label> labels = new Dictionary<Mono.Cecil.Cil.Instruction, Label>();
                foreach (Mono.Cecil.Cil.Instruction instruction in move.Body.Instructions)
                {
                    Mono.Cecil.Cil.Instruction target = instruction.Operand as Mono.Cecil.Cil.Instruction;
                    if (target != null && !labels.ContainsKey(target)) labels[target] = generator.DefineLabel();
                    Mono.Cecil.Cil.Instruction[] targets = instruction.Operand as Mono.Cecil.Cil.Instruction[];
                    if (targets != null) foreach (Mono.Cecil.Cil.Instruction item in targets)
                        if (!labels.ContainsKey(item)) labels[item] = generator.DefineLabel();
                }
                List<CodeInstruction> actual = new List<CodeInstruction>();
                int[] sites = new int[6];
                foreach (Mono.Cecil.Cil.Instruction instruction in move.Body.Instructions)
                {
                    object operand = instruction.Operand;
                    MethodReference method = operand as MethodReference;
                    if (method != null)
                        for (int site = 0; site < names.Length; site++)
                            if (method.Name == names[site] && method.DeclaringType.Name == fakeMethods[site].DeclaringType.Name)
                            {
                                sites[site]++;
                                MethodInfo adapter = AccessTools.Method(typeof(EtgMultiplayerPlugin), replacements[site]);
                                Check(method.Parameters.Count + (method.HasThis ? 1 : 0) == adapter.GetParameters().Length, "actual adapter parameter stack " + names[site]);
                                operand = fakeMethods[site];
                            }
                    Mono.Cecil.Cil.Instruction target = operand as Mono.Cecil.Cil.Instruction;
                    if (target != null) operand = labels[target];
                    Mono.Cecil.Cil.Instruction[] targets = operand as Mono.Cecil.Cil.Instruction[];
                    if (targets != null) operand = targets.Select(item => labels[item]).ToArray();
                    CodeInstruction itemInstruction = new CodeInstruction(opcodes[instruction.OpCode.Name], operand);
                    if (labels.ContainsKey(instruction)) itemInstruction.labels.Add(labels[instruction]);
                    actual.Add(itemInstruction);
                }
                List<CodeInstruction> rewritten = HeroSacrificeTranspiler(actual).ToList();
                Check(rewritten.Count == actual.Count, "complete native IL retains instruction count");
                for (int index = 0; index < actual.Count; index++)
                    Check(actual[index].labels.SequenceEqual(rewritten[index].labels), "native branch labels retained " + index);
                for (int site = 0; site < sites.Length; site++)
                {
                    Check(sites[site] == 1, "native call count " + names[site]);
                    Check(rewritten.Count(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), replacements[site]))) == 1, "actual transpiler replacement " + names[site]);
                }
                Check(factory.IsPrivate && factory.ReturnType.FullName == "System.Collections.IEnumerator", "native death factory private IEnumerator");
                Check(player.Methods.Single(method => method.Name == "PitRespawn").IsFamily, "native pit factory protected");
                Check(player.Methods.Single(method => method.Name == "ToggleAttachedRenderers").IsPrivate, "native attached renderer private reflection");
                Check(iterator.Fields.Any(field => field.Name.Contains("spotlightSprite")) && iterator.Fields.Any(field => field.Name.Contains("pigVFX"))
                    && iterator.Fields.Any(field => field.Name.Contains("clockhairTransform")), "native cancellation fields exist");
                Console.WriteLine("CECIL fullNativeInstructions=" + actual.Count + " sites=" + sites.Sum() + " nativeExecution=false harmonyInstall=false");
            }
        }
        private static void RunTests(string gameAssembly)
        {
            for (int last = 1; last <= 3; last++)
            {
                EtgMultiplayerPlugin host = Endpoint();
                host.game.PrimaryPlayer.healthHaver.health = 0f;
                host.localHeroEligible = true;
                host.DownLocalPlayer(host.game.PrimaryPlayer);
                for (int slot = 1; slot <= 3; slot++) if (slot != last) host.RemoteDown(slot, 9);
                host.RemoteDown(last, 9);
                Check(host.TryBeginHeroSacrifice() && host.heroSacrificeSlot == last, "last accepted remote selected " + last);
                Check(host.GetCoopLife(last).downed && host.GetCoopLife(last).revivedDeaths == 0, "native tail required before commit " + last);
                Check(host.game.pauses == 1 && host.TryBeginHeroSacrifice() && host.game.pauses == 1, "repeat begin does not pause twice " + last);
            }
            EtgMultiplayerPlugin empty = Endpoint();
            empty.game.PrimaryPlayer.healthHaver.health = 0f; empty.localHeroEligible = true; empty.DownLocalPlayer(empty.game.PrimaryPlayer);
            empty.RemoteDown(1, 9); empty.RemoteDown(2, 9); empty.RemoteDown(3, 1);
            Check(!empty.TryBeginHeroSacrifice() && empty.heroSacrificeSlot < 0, "earlier Pig cannot replace final non-Pig");
            EtgMultiplayerPlugin living = Endpoint(); living.RemoteDown(1, 9); living.RemoteDown(2, 9); living.RemoteDown(3, 9);
            Check(!living.TryBeginHeroSacrifice(), "alive teammate prevents sacrifice");
            EtgMultiplayerPlugin unavailable = Endpoint(); unavailable.RemoteDown(1, 9); unavailable.RemoteDown(2, 9); unavailable.RemoteDown(3, 9);
            unavailable.game.PrimaryPlayer.healthHaver.health = 0f; unavailable.DownLocalPlayer(unavailable.game.PrimaryPlayer);
            unavailable.RemoteDown(3, 9); unavailable.lastDownSlot = 3; unavailable.remotePlayers[3].hasPos = false;
            Check(!unavailable.TryBeginHeroSacrifice(), "last candidate requires actual same-floor pose");
            unavailable.remotePlayers[3].hasPos = true; unavailable.remotePlayers[3].floor = 3;
            Check(!unavailable.TryBeginHeroSacrifice(), "other-floor last candidate not started");
            unavailable.remotePlayers[3].floor = 2; unavailable.peers[3].lastRx = PeerTimeout;
            Check(!unavailable.TryBeginHeroSacrifice(), "offline last candidate not replaced");
            unavailable.peers[3].lastRx = 0f;
            Check(unavailable.TryBeginHeroSacrifice(), "current candidate starts after pose available");
            unavailable.peers[3].lastRx = PeerTimeout;
            Check(!unavailable.TryBeginHeroSacrifice() && !unavailable.game.IsPaused, "detected candidate disconnect releases shared pause");
            for (int type = 0; type < 5; type++)
            {
                EtgMultiplayerPlugin plugin = Endpoint(1);
                CompanionItem item = type == 0 ? Pig() : new CompanionItem { DisplayName = type == 1 ? "Pig" : "Junkan", ExtantCompanion = new GameObject() };
                if (type >= 2) item.ExtantCompanion.Add(new SackKnightController { CurrentForm = type == 2 ? SackKnightController.SackKnightPhase.HOLY_KNIGHT
                    : type == 3 ? SackKnightController.SackKnightPhase.BASIC : SackKnightController.SackKnightPhase.ANGEL });
                plugin.game.PrimaryPlayer.passiveItems.Add(item); plugin.game.PrimaryPlayer.healthHaver.health = 0f;
                Check(!CoopPlayerDeathPrefix(plugin.game.PrimaryPlayer) && plugin.localHeroEligible == (type < 3), "actual native eligibility entry " + type);
                Check(plugin.game.PrimaryPlayer.DeathsThisRun == 1 && plugin.localVitals.deaths == 1, "one down death count " + type);
                plugin.RestoreCoopPlayer(true);
                Check(!plugin.localHeroEligible, "ordinary rescue clears eligibility " + type);
            }
            EtgMultiplayerPlugin offline = Endpoint(1); offline.sessionStarted = false;
            Check(CoopPlayerDeathPrefix(offline.game.PrimaryPlayer), "offline death original passthrough");
            EtgMultiplayerPlugin renewed = Endpoint(); renewed.RemoteDown(1, 9);
            renewed.GetCoopLife(1).revival = CoopRevivalKind.HeroSacrifice;
            renewed.ObserveCoopVitals(1, 2, true, renewed.remotePlayers[1].netPos, 10f);
            Check(renewed.GetCoopLife(1).revival == CoopRevivalKind.Ordinary && renewed.lastDownSlot == 1, "new death clears old revival kind");
            Check(!renewed.CommitCoopRevival(1, 1, -1, 2, CoopRevivalKind.HeroSacrifice), "old death cannot commit new episode");
            byte[] flags = { 0, 1, 9, 17, 2, 3, 11, 19, 5, 7, 13, 15, 21, 23, 8, 16, 25, 255, 10, 18, 27 };
            for (int flagsIndex = 0; flagsIndex < flags.Length; flagsIndex++)
            {
                EtgMultiplayerPlugin host = Endpoint();
                PlayerVitals vitals = new PlayerVitals { sequence = 1, flags = flags[flagsIndex], maximum = 6f, hitboxSize = new Vector2(1f, 2f) };
                byte[] packet = new byte[VitalsCoreSize]; WriteVitalsCore(packet, 0, 0, vitals);
                Check((ReadVitalsCoreRecord(packet, 0) != null) == (flagsIndex < 14), "actual vitals flags boundary " + flags[flagsIndex]);
            }
            foreach (bool finished in new bool[] { false, true })
            {
                EtgMultiplayerPlugin owner = Endpoint(1);
                owner.game.PrimaryPlayer.IsFalling = true;
                owner.localHeroEligible = !finished;
                owner.localHeroFinished = finished;
                owner.TickReport();
                Check(ReadVitalsRecord(owner.reports.Last(), 8).flags == 2, "falling alone has no hero flags " + finished);
                owner.localDowned = true;
                owner.TickReport();
                Check(ReadVitalsRecord(owner.reports.Last(), 8).flags == (finished ? 19 : 11), "falling and down retain hero flags " + finished);
            }
            for (byte kind = 0; kind < 3; kind++)
            {
                EtgMultiplayerPlugin host = Endpoint(); CoopLife life = host.GetCoopLife(2);
                life.deaths = 1; life.reviveFloor = 2; life.revival = (CoopRevivalKind)kind;
                SetLifePhase(life, LifePhaseDowned, LifeReasonLethal);
                byte[] packet = host.BuildCoopLifePacket();
                EtgMultiplayerPlugin receiver = Endpoint(3); receiver.HandleCoopLife(packet);
                Check(receiver.GetCoopLife(2).revival == (CoopRevivalKind)kind, "typed actual life codec " + kind);
                Check(receiver.game.IsPaused == (kind == 2), "shared current life pause " + kind);
                int offset = 16 + 2 * CoopLifeRecordSize; packet[offset + 51] = 6;
                Array.Copy(BitConverter.GetBytes(100u), 0, packet, 8, 4);
                uint previous = receiver.receivedCoopLifeRevision; receiver.HandleCoopLife(packet);
                Check(receiver.receivedCoopLifeRevision == previous, "unknown life kind rejected once " + kind);
            }
            foreach (bool protectedByRecovery in new bool[] { false, true })
            {
                EtgMultiplayerPlugin owner = Endpoint();
                PlayerController player = owner.game.PrimaryPlayer;
                owner.heroSacrificePlayer = player;
                owner.coopSavedPreventDamage = false;
                owner.recoveryProtectedPlayer = protectedByRecovery ? player : null;
                HeroSacrificeFullHeal(player.healthHaver);
                Check(player.healthHaver.PreventAllDamage == protectedByRecovery,
                    "hero heal preserves active recovery protection " + protectedByRecovery);
            }
            foreach (bool robot in new bool[] { false, true })
            foreach (bool falling in new bool[] { false, true })
            {
                Exploder.positions.Clear(); AkSoundEngine.events.Clear();
                EtgMultiplayerPlugin host = Endpoint();
                host.game.PrimaryPlayer.healthHaver.health = 0f; host.DownLocalPlayer(host.game.PrimaryPlayer);
                host.RemoteDown(1, 1); host.RemoteDown(2, 1); host.RemoteDown(3, 9);
                Check(host.TryBeginHeroSacrifice(), "remote team begin");
                byte[] begin = host.BuildCoopLifePacket();
                EtgMultiplayerPlugin owner = Endpoint(3, robot);
                PlayerController player = owner.game.PrimaryPlayer; player.passiveItems.Add(Pig()); player.IsFalling = falling;
                player.healthHaver.health = 0f; CoopPlayerDeathPrefix(player);
                owner.HandleCoopLife(begin);
                IEnumerator routine = owner.heroSacrificeRoutine;
                Check(routine != null && player.nativeStarts == 1 && owner.localDowned, "owner starts actual wrapper once");
                if (routine == null) continue;
                owner.HandleCoopLife(begin); owner.ApplyLocalCoopRevival();
                Check(player.nativeStarts == 1 && owner.game.pauses == 1, "duplicate begin current state");
                Check(AkSoundEngine.events.SequenceEqual(new string[] { "Stop_SND_All", "Play_UI_gameover_start_01" }), "outer original audio order");
                Check(owner.Advance(routine) && !owner.localHeroFinished, "full native yields before completion");
                Check(owner.Advance(routine) && owner.localHeroFinished && owner.localDowned && owner.game.IsPaused, "native full tail waits host release");
                Check(player.healthHaver.health == 6f && player.healthHaver.Armor == (robot ? 6f : 0f)
                    && player.nativeConsumptions == 1 && player.nativeInvulnerability == 9, "native fake values and single consumption");
                Check(Exploder.positions.Count == 0, "owner does not knock back replicas");
                owner.TickReport();
                byte[] done = owner.reports.Last();
                host.Select(); host.AcceptVitalsReport(3, done);
                Check(!host.GetCoopLife(3).downed && host.GetCoopLife(3).revivedDeaths == 1 && !host.game.IsPaused, "true down commits successfully at tail");
                Check(host.GetCoopLife(0).downed && host.GetCoopLife(1).downed && host.GetCoopLife(2).downed, "others remain down");
                Check(Exploder.positions.Count == 1 && Exploder.positions[0].x == 30f, "host single current owner knockback");
                host.AcceptVitalsReport(3, done);
                Check(Exploder.positions.Count == 1, "repeated completed report not reexecuted");
                byte[] released = host.BuildCoopLifePacket(); owner.Select(); owner.HandleCoopLife(released);
                if (falling)
                {
                    Check(!player.IsFalling && !player.pitAnimationDone && owner.Advance(routine)
                        && owner.fullRestores == 0 && player.pitDamageAllowed, "wait full pit after falling false");
                    IEnumerator pit = owner.heroSacrificePitRoutine;
                    Check(!pit.MoveNext() && player.pitAnimationDone && player.pitDisposals == 1, "complete original fake pit tail");
                }
                Check(!owner.Advance(routine) && !owner.localDowned && owner.fullRestores == 1 && owner.ordinaryRestores == 0, "native tail not ordinary heal");
                Check(player.healthHaver.health == 6f && player.healthHaver.Armor == (robot ? 6f : 0f)
                    && player.inputs.Count == 0 && player.nativeDisposals == 1, "preserve restored health armor input");
                owner.TickReport(); host.Select(); host.AcceptVitalsReport(3, owner.reports.Last());
                Check(host.GetCoopLife(3).phase == LifePhaseAlive && host.GetCoopLife(3).revival == CoopRevivalKind.Ordinary, "owner recovery reaches Alive");
            }
            EtgMultiplayerPlugin solo = Endpoint();
            solo.game.PrimaryPlayer.passiveItems.Add(Pig()); solo.game.PrimaryPlayer.healthHaver.health = 0f;
            solo.RemoteDown(1, 1); solo.RemoteDown(2, 1); solo.RemoteDown(3, 1);
            CoopPlayerDeathPrefix(solo.game.PrimaryPlayer);
            IEnumerator soloRoutine = solo.heroSacrificeRoutine;
            Check(soloRoutine != null && solo.heroSacrificeSlot == 0, "last host owner starts");
            if (soloRoutine != null)
            {
                solo.Advance(soloRoutine); Check(!solo.Advance(soloRoutine) && !solo.game.IsPaused && !solo.localDowned, "host native tail self commit");
            }
            EtgMultiplayerPlugin cancel = Endpoint(1);
            cancel.game.PrimaryPlayer.passiveItems.Add(Pig()); cancel.game.PrimaryPlayer.healthHaver.health = 0f; CoopPlayerDeathPrefix(cancel.game.PrimaryPlayer);
            CoopLife cancelLife = cancel.GetCoopLife(1); cancelLife.identity = cancel.participantId; cancelLife.deaths = 1; cancelLife.reviveFloor = 2;
            cancelLife.revival = CoopRevivalKind.HeroSacrifice; SetLifePhase(cancelLife, LifePhaseDowned, LifeReasonLethal);
            cancel.ApplyHeroSacrificePause(); cancel.ApplyLocalCoopRevival();
            IEnumerator stopped = cancel.heroSacrificeRoutine; cancel.ClearHeroSacrifice();
            Check(cancel.stopped.Contains(stopped) && cancel.game.PrimaryPlayer.nativeDisposals == 1
                && cancel.heroSacrificeRoutine == null && !cancel.game.IsPaused, "normal cancel stops disposes own native");
            NativeMetadata(gameAssembly);
        }
        public static int Main(string[] arguments)
        {
            RunTests(arguments[0]);
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
