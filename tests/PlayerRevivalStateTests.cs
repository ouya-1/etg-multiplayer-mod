using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using Mono.Cecil;
using UnityEngine;
using EmitCodes = System.Reflection.Emit.OpCodes;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public RoomHandler GetAbsoluteRoom() { return GameManager.Instance.PrimaryPlayer.CurrentRoom; }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public static Color white { get { return new Color(1f, 1f, 1f, 1f); } }
    }
    public sealed class Transform { public Vector3 position; }
    public sealed class Material
    {
        public Color GetColor(string name) { return Color.white; }
        public Vector2 GetVector(string name) { return Vector2.zero; }
    }
    public sealed class Renderer { public bool enabled = true; public Material material = new Material(); }
    public sealed class GameObject { public int Layer; public void SetLayerRecursively(int layer) { Layer = layer; } }
    public static class LayerMask { public static int NameToLayer(string name) { return 1; } }
    public static class Time { public static float unscaledTime = 100f; }
    public static class Mathf
    {
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
    }
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 One { get { return new IntVector2(1, 1); } }
    public Vector2 ToVector2() { return new Vector2(x, y); }
}
namespace Dungeonator
{
    public enum CellTypes { FLOOR }
    public sealed class RoomHandler
    {
        public IntVector2? GetNearestAvailableCell(Vector3 at, IntVector2 size, CellTypes type) { return new IntVector2(8, 9); }
        public IntVector2 GetBestRewardLocation(IntVector2 size) { return new IntVector2(8, 9); }
    }
}
public enum PlayerInputState { NoInput, AllInput }
public enum PlayableCharacters { Pilot, Eevee }
public enum ColliderType { HitBox }
public enum CollisionLayer { EnemyHitBox, EnemyCollider }
public static class CollisionMask { public static int LayerToMask(params CollisionLayer[] layers) { return 12; } }
public sealed class PhysicsEngine
{
    public static readonly PhysicsEngine Instance = new PhysicsEngine();
    public int Registrations;
    public void RegisterOverlappingGhostCollisionExceptions(SpeculativeRigidbody body) { Registrations++; }
}
public sealed class Sprite
{
    public Color color = Color.white;
    public Renderer renderer = new Renderer();
    public GameObject gameObject = new GameObject();
    public bool Outline;
}
public sealed class SpriteAnimator { public int Stops; public void Stop() { Stops++; } }
public static class SpriteOutlineManager
{
    public enum OutlineType { NORMAL, EEVEE }
    public static bool HasOutline(Sprite sprite) { return sprite.Outline; }
    public static void AddOutlineToSprite(Sprite sprite, Color color, float width, float cutoff, OutlineType type) { sprite.Outline = true; }
    public static void ToggleOutlineRenderers(Sprite sprite, bool visible) { sprite.Outline = visible; }
}
public sealed class HealthHaver
{
    public bool PreventAllDamage, IsVulnerable = true;
    public float Health = 6f, Maximum = 6f, Armor, Invulnerability;
    public bool IsDead { get { return Health <= 0f && Armor <= 0f; } }
    public bool IsAlive { get { return !IsDead; } }
    public float GetMaxHealth() { return Maximum; }
    public void ForceSetCurrentHealth(float value) { Health = value; }
    public void TriggerInvulnerabilityPeriod(float duration) { Invulnerability = duration; }
    public void ApplyDamage() { throw new NotSupportedException("IL marker only; native damage does not run."); }
}
public sealed class SpeculativeRigidbody
{
    public delegate void Restrictor(SpeculativeRigidbody body, IntVector2 previous, IntVector2 next, ref bool valid);
    public Restrictor MovementRestrictor;
    public bool CollideWithOthers = true, CollideWithTileMap = true, enabled = true;
    public Vector2 Velocity;
    public int Reinitializations, IgnoreMask;
    public Vector2 GetUnitCenter(ColliderType kind) { return new Vector2(2f, 3f); }
    public void Reinitialize() { Reinitializations++; }
    public void AddCollisionLayerIgnoreOverride(int mask) { IgnoreMask |= mask; }
    public void RemoveCollisionLayerIgnoreOverride(int mask) { IgnoreMask &= ~mask; }
}
public sealed class OverridableBool
{
    private readonly HashSet<string> keys = new HashSet<string>();
    public bool Value { get { return keys.Count != 0; } }
    public bool HasOverride(string key) { return keys.Contains(key); }
    public void SetOverride(string key, bool value) { if (value) keys.Add(key); else keys.Remove(key); }
    public void RemoveOverride(string key) { keys.Remove(key); }
    public void ClearOverrides() { keys.Clear(); }
}
public sealed class Gun
{
    public bool IsPreppedForThrow;
    public PlayerController CurrentOwner;
    public int CeaseCalls;
    public void CeaseAttack(bool value) { CeaseCalls++; }
}
public sealed class KnockbackDoer { public bool Immobile; public void SetImmobile(bool value, string key) { Immobile = value; } }
public sealed class PlayerController
{
    private enum DodgeRollState { None, Rolling }
    private static int nextId;
    private readonly int identity = ++nextId;
    private readonly OverridableBool m_hideGunRenderers = new OverridableBool(), m_hideHandRenderers = new OverridableBool();
    private Color m_ghostChargedColor, m_ghostUnchargedColor;
    private bool m_handlingQueuedAnimation, m_inExitLastFrame, m_interruptingPitRespawn;
    private DodgeRollState m_dodgeRollState;
    private int m_currentDodgeRollDepth;
    private ArrayList m_leapInteractables = new ArrayList();
    private RoomHandler m_currentRoom = new RoomHandler(), m_roomBeforeExit, m_previousExitLinkedRoom;
    public readonly OverridableBool Stealth = new OverridableBool(), Stealing = new OverridableBool();
    public readonly HashSet<string> InputOverrides = new HashSet<string>();
    public readonly List<string> RenderCalls = new List<string>();
    public readonly List<object> ownerlessStatModifiers = new List<object>(), passiveItems = new List<object>();
    public readonly Transform transform = new Transform();
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly Sprite sprite = new Sprite();
    public readonly SpriteAnimator spriteAnimator = new SpriteAnimator();
    public readonly KnockbackDoer knockbackDoer = new KnockbackDoer();
    public Gun CurrentGun, CurrentSecondaryGun;
    public object previousMineCart, CurrentExitCell;
    public PlayerInputState CurrentInputState;
    public PlayableCharacters characterIdentity;
    public bool ForceZeroHealthState, IsGhost, FlatColorOverridden, IsFalling, IsVisible, InExitCell, ShadowVisible = true;
    public bool IsOnFire, IsFrozen, IsEthereal;
    public float CurrentFireMeterValue, CurrentPoisonMeterValue, CurrentCurseMeterValue, CurrentDrainMeterValue;
    public float CurrentStoneGunTimer, FreezeAmount, Curse = 7f, Damage = 2f;
    public Color baseFlatColorOverride = Color.white, outlineColor, FlatColor;
    public Vector2 knockbackComponent, immutableKnockbackComponent, ImpartedVelocity;
    public float[] ShaderFlags = new float[2];
    public int DeathsThisRun, ColorChanges, FallRecoveries, UnstealthyCalls;
    public Action<PlayerController> OnDidUnstealthyAction, OnItemStolen, OnDamaged, PostProcessProjectile;
    public PlayerController() { CurrentGun = new Gun { CurrentOwner = this }; }
    public int GetInstanceID() { return identity; }
    public RoomHandler CurrentRoom { get { return m_currentRoom; } }
    public bool GunHidden { get { return m_hideGunRenderers.Value; } }
    public bool HandHidden { get { return m_hideHandRenderers.Value; } }
    public bool HasGunKey(string key) { return m_hideGunRenderers.HasOverride(key); }
    public bool HasHandKey(string key) { return m_hideHandRenderers.HasOverride(key); }
    public void SetInputOverride(string key) { InputOverrides.Add(key); }
    public void ClearInputOverride(string key) { InputOverrides.Remove(key); }
    public void ToggleGunRenderers(bool value, string reason) { Toggle(m_hideGunRenderers, value, reason); RenderCalls.Add("gun:" + value + ":" + reason); }
    public void ToggleHandRenderers(bool value, string reason) { Toggle(m_hideHandRenderers, value, reason); RenderCalls.Add("hand:" + value + ":" + reason); }
    private static void Toggle(OverridableBool hidden, bool visible, string reason)
    {
        if (string.IsNullOrEmpty(reason)) { hidden.ClearOverrides(); if (!visible) hidden.SetOverride("generic", true); }
        else { hidden.RemoveOverride("generic"); hidden.SetOverride(reason, !visible); }
    }
    public void SetIsStealthed(bool value, string key) { Stealth.SetOverride(key, value); }
    public void DidUnstealthyAction() { UnstealthyCalls++; if (OnDidUnstealthyAction != null) OnDidUnstealthyAction(this); }
    public void ChangeSpecialShaderFlag(int index, float value) { ShaderFlags[index] = value; }
    public void ChangeFlatColorOverride(Color value) { FlatColor = value; }
    public void OnOverrideColorsChanged() { ColorChanges++; }
    public void ToggleShadowVisiblity(bool value) { ShadowVisible = value; }
    public void ForceStopDodgeRoll() { m_dodgeRollState = DodgeRollState.None; }
    public void RecoverFromFall() { IsFalling = false; FallRecoveries++; }
}
public sealed class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer, OtherPlayer;
    public GameType CurrentGameType;
    public bool IsPaused;
    public PlayerController GetOtherPlayer(PlayerController player) { return OtherPlayer; }
}
public sealed class StealthOwnerEndpoint
{
    private readonly bool box;
    public int Exits;
    public bool Presentation = true;
    public StealthOwnerEndpoint(PlayerController player, bool isBox)
    {
        box = isBox;
        player.SetIsStealthed(true, box ? "box" : "smoke");
        player.Stealing.SetOverride(box ? "CardboardBoxItem" : "ConsumableStealthItem", true);
        player.OnDidUnstealthyAction += Exit;
        if (box) { player.OnDamaged += Exit; player.PostProcessProjectile += Projectile; }
        else { player.OnItemStolen += Exit; player.ShaderFlags[1] = 1f; player.specRigidbody.IgnoreMask = 12; }
    }
    private void Projectile(PlayerController player) { }
    public void Exit(PlayerController player)
    {
        Exits++;
        player.OnDidUnstealthyAction -= Exit;
        if (box) { player.OnDamaged -= Exit; player.PostProcessProjectile -= Projectile; }
        else { player.OnItemStolen -= Exit; player.specRigidbody.RemoveCollisionLayerIgnoreOverride(12); player.ChangeSpecialShaderFlag(1, 0f); }
        player.SetIsStealthed(false, box ? "box" : "smoke");
        player.Stealing.SetOverride(box ? "CardboardBoxItem" : "ConsumableStealthItem", false);
        Presentation = false;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        static partial void OnTeleportedPlayerReinitialized(SpeculativeRigidbody playerBody);
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private const int MaxPeers = 3;
        private PlayerController coopProtectedPlayer, recoveryProtectedPlayer, ghostFormPlayer;
        private PlayerController cookieRevivingPlayer, heroSacrificePlayer, chestRevivingPlayer, bossRevivingPlayer;
        private int coopProtectedPlayerId, mySlot = 1, myFloor = 3, hostFloorCounter = 3;
        private bool coopSavedPreventDamage, recoverySavedPreventDamage, coopSavedCollisions, localDowned;
        private bool localHeroEligible, localGunSoulWaiting, localCloneWaiting, settlementFinalized, settlementPending;
        private bool settlementVisible, panelOpen, nativeDeathPageOwnsSettlement, hasCoopLifeRevision;
        private bool IsClient = true, DebugModeEnabled, DebugGodModeSelected, vitalsReady = true;
        private uint receivedCoopLifeRevision;
        private long coopLifeStaleSlots, coopReviveRetries, coopReviveCameraFeedback, recoveryCeaseSkipped, recoveryCeaseFailures;
        private int coopPitRecoveries;
        private float localGhostSpeed, vitalsSendTimer, localRecoveryStart;
        private byte localLifePhase;
        private Vector2 localDownAnchor;
        private Color coopSavedColor, ghostSavedChargedColor, ghostSavedUnchargedColor, ghostSavedFlatColor;
        private float ghostSavedShaderFlag;
        private static bool coopHideFieldMissingLogged;
        private static FieldInfo coopHideGunField, coopHideHandField, coopDodgeRollStateField, coopDodgeRollDepthField;
        private static FieldInfo coopLeapInteractablesField, coopInterruptingPitRespawnField;
        private static readonly FieldInfo GhostChargedColorField = AccessTools.Field(typeof(PlayerController), "m_ghostChargedColor");
        private static readonly FieldInfo GhostUnchargedColorField = AccessTools.Field(typeof(PlayerController), "m_ghostUnchargedColor");
        private static readonly FieldInfo GhostQueuedAnimationField = AccessTools.Field(typeof(PlayerController), "m_handlingQueuedAnimation");
        private static readonly Color GhostFormColor = new Color(.65f, .65f, .65f, 1f);
        private SpeculativeRigidbody ghostMovementBody;
        private RoomHandler ghostDepartureRoom;
        private IEnumerator heroSacrificeRoutine, cookieRevival, chestRevival, bossRevival;
        private struct WaitBoundary { public byte Slot; }
        private WaitBoundary reconnectWait; // This revival fixture models a running world.
        private object gunSoulReset;
        private readonly HashSet<PlayerController> godModePlayers = new HashSet<PlayerController>();
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly Guid participantId = new Guid("00000000-0000-0000-0000-000000000002");
        private sealed class Vitals { public int deaths; public uint sequence; public byte flags; }
        private readonly Vitals localVitals = new Vitals();
        private readonly List<string> endpoints = new List<string>();
        private bool LocalVitalsReady() { return vitalsReady; }
        private void ClearBossRevival() { endpoints.Add("clear-boss"); }
        private void ClearChestRevival() { endpoints.Add("clear-chest"); }
        private void ClearCookieRevival() { endpoints.Add("clear-cookie"); }
        private void ClearGhostShots(int slot) { endpoints.Add("clear-shots:" + slot); }
        private void ClearGhostExploration(PlayerController player) { endpoints.Add("clear-exploration"); }
        private void ReleaseGhostCorpse(int slot) { endpoints.Add("release-corpse:" + slot); }
        private void BeginRevivalTraversalTrace() { endpoints.Add("trace"); }
        private void SetCoopChestMode(bool value) { endpoints.Add("chest-mode:" + value); }
        private void ApplyHeroSacrificePause() { endpoints.Add("hero-pause"); }
        private void LogBoth(string message) { endpoints.Add(message); }
        private static bool IsPermanentSecretRoom(RoomHandler room) { return false; }
        private void RestrictGhostMovement(SpeculativeRigidbody body, IntVector2 previous, IntVector2 next, ref bool valid)
        { throw new NotSupportedException("Movement scheduler is outside the fixture."); }
        private void ObserveCoopVitals(int slot, int deaths, bool down, Vector2? anchor, float speed)
        { throw new NotSupportedException("Host lifecycle is outside the client receipt fixture."); }
        private void StartCoroutine(IEnumerator routine) { throw new NotSupportedException("Other revival kind."); }
        private void StopCoroutine(IEnumerator routine) { throw new NotSupportedException("Other revival kind."); }
        private IEnumerator RunHeroSacrifice(PlayerController player) { throw new NotSupportedException("Other revival kind."); }
        private IEnumerator RunCookieRevival(PlayerController player) { throw new NotSupportedException("Other revival kind."); }
        private IEnumerator RunBossRevival(PlayerController player) { throw new NotSupportedException("Other revival kind."); }
        private IEnumerator RunChestRevival(PlayerController player, Vector2 anchor, bool delay) { throw new NotSupportedException("Other revival kind."); }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }

        private static int checks, failures, errors;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }
        private static void Run(string name, Action action)
        {
            Console.WriteLine("CASE " + name);
            try { action(); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " :: " + error); }
        }
        private static PlayerController FreshPlayer(bool immune)
        {
            PlayerController player = new PlayerController();
            player.healthHaver.PreventAllDamage = immune;
            GameManager.Instance = new GameManager { PrimaryPlayer = player };
            return player;
        }
        private void Down(PlayerController player)
        {
            player.healthHaver.Health = 0f;
            ApplyLocalDowning(player, true);
        }
        private byte[] RescuePacket()
        {
            byte[] packet = new byte[16 + CoopLifeRecordSize];
            packet[6] = 1;
            Array.Copy(BitConverter.GetBytes(1u), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(myFloor), 0, packet, 12, 4);
            int offset = 16;
            packet[offset] = (byte)mySlot;
            packet[offset + 1] = LifePhaseReviveCommitted;
            packet[offset + 2] = 255;
            packet[offset + 3] = LifeReasonCommitted;
            Array.Copy(BitConverter.GetBytes(localVitals.deaths), 0, packet, offset + 4, 4);
            Array.Copy(BitConverter.GetBytes(localVitals.deaths), 0, packet, offset + 8, 4);
            Array.Copy(participantId.ToByteArray(), 0, packet, offset + 16, 16);
            Array.Copy(BitConverter.GetBytes(1u), 0, packet, offset + 32, 4);
            Array.Copy(BitConverter.GetBytes(myFloor), 0, packet, offset + 36, 4);
            Array.Copy(BitConverter.GetBytes(8f), 0, packet, offset + 40, 4);
            Array.Copy(BitConverter.GetBytes(9f), 0, packet, offset + 44, 4);
            packet[offset + 48] = LifeProfileRecovering;
            return packet;
        }
        private static void ProtectionChain(bool recoveryFirst, bool releaseFirst, bool originallyImmune)
        {
            string label = "1213/" + (recoveryFirst ? "recovery-down" : "down-recovery") + "/" +
                (releaseFirst ? "release-rescue" : "rescue-release") + "/original-" + originallyImmune;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            PlayerController player = FreshPlayer(originallyImmune);
            if (recoveryFirst) plugin.ProtectForRecovery();
            plugin.Down(player);
            if (!recoveryFirst) plugin.ProtectForRecovery();
            plugin.vitalsReady = false;
            plugin.ProtectCoopPlayer(player);
            plugin.ProtectForRecovery();
            Check(plugin.localDowned && player.IsGhost && player.healthHaver.PreventAllDamage, label + "/actual-down-protected");
            Check(plugin.coopSavedPreventDamage == originallyImmune && plugin.recoverySavedPreventDamage == originallyImmune,
                label + "/saved-original");
            byte[] receipt = plugin.RescuePacket();
            if (releaseFirst)
            {
                plugin.ReleaseRecoveryProtection();
                Check(player.healthHaver.PreventAllDamage && plugin.localDowned, label + "/remaining-down-protects");
            }
            plugin.vitalsReady = true;
            plugin.HandleCoopLife(receipt);
            Check(!plugin.localDowned && !player.IsGhost && player.healthHaver.Health == 1f &&
                plugin.localLifePhase == LifePhaseRecovering && plugin.coopReviveCameraFeedback == 1,
                label + "/packet-consumed-through-native-restore");
            if (!releaseFirst)
            {
                Check(player.healthHaver.PreventAllDamage, label + "/remaining-recovery-protects");
                plugin.ReleaseRecoveryProtection();
            }
            Check(player.healthHaver.PreventAllDamage == originallyImmune, label + "/final-immunity");
            Check(plugin.coopProtectedPlayer == null && plugin.recoveryProtectedPlayer == null &&
                !player.InputOverrides.Contains(RecoveryInput) && !player.GunHidden && !player.HandHidden,
                label + "/owners-input-and-renderers-released");
            Check(player.healthHaver.Invulnerability == 2f && player.CurrentInputState == PlayerInputState.AllInput,
                label + "/native-revival-grace-preserved");
            plugin.HandleCoopLife(receipt);
            plugin.ReleaseRecoveryProtection();
            Check(plugin.coopReviveCameraFeedback == 1 && player.healthHaver.PreventAllDamage == originallyImmune,
                label + "/repeat-release-and-packet-idempotent");
        }
        private static void DifferentPlayers(bool recoveryFirst, bool downImmune, bool recoveryImmune)
        {
            string label = "1213/different/" + recoveryFirst + "/" + downImmune + "/" + recoveryImmune;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            PlayerController down = FreshPlayer(downImmune);
            PlayerController recovering = new PlayerController();
            recovering.healthHaver.PreventAllDamage = recoveryImmune;
            if (recoveryFirst) { GameManager.Instance.PrimaryPlayer = recovering; plugin.ProtectForRecovery(); }
            GameManager.Instance.PrimaryPlayer = down;
            plugin.Down(down);
            GameManager.Instance.PrimaryPlayer = recovering;
            if (!recoveryFirst) plugin.ProtectForRecovery();
            Check(plugin.coopSavedPreventDamage == downImmune && plugin.recoverySavedPreventDamage == recoveryImmune,
                label + "/independent-snapshots");
            plugin.ReleaseRecoveryProtection();
            Check(recovering.healthHaver.PreventAllDamage == recoveryImmune && down.healthHaver.PreventAllDamage,
                label + "/release-only-recovery-owner");
            GameManager.Instance.PrimaryPlayer = down;
            plugin.HandleCoopLife(plugin.RescuePacket());
            Check(down.healthHaver.PreventAllDamage == downImmune && recovering.healthHaver.PreventAllDamage == recoveryImmune,
                label + "/final-independent-immunity");
        }
        private static void StatusLayer(bool throughPacket)
        {
            string label = "1218/" + (throughPacket ? "packet" : "direct");
            PlayerController player = FreshPlayer(false);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            StealthOwnerEndpoint smoke = new StealthOwnerEndpoint(player, false);
            StealthOwnerEndpoint box = new StealthOwnerEndpoint(player, true);
            player.OnDamaged(player);
            Check(box.Exits == 1 && !player.Stealth.HasOverride("box") && player.Stealth.HasOverride("smoke"), label + "/damage-already-cleared-box");
            object modifier = new object(), equipment = new object();
            player.ownerlessStatModifiers.Add(modifier);
            player.passiveItems.Add(equipment);
            Gun gun = player.CurrentGun;
            player.IsOnFire = player.IsFrozen = player.IsEthereal = true;
            player.CurrentFireMeterValue = .4f; player.CurrentPoisonMeterValue = .5f;
            player.CurrentCurseMeterValue = .6f; player.CurrentDrainMeterValue = .7f;
            player.CurrentStoneGunTimer = 4f; player.FreezeAmount = .8f;
            if (throughPacket) { plugin.Down(player); plugin.HandleCoopLife(plugin.RescuePacket()); }
            else plugin.RestoreCoopStatusLayer(player);
            Check(smoke.Exits == 1 && !player.Stealth.HasOverride("smoke") && !player.Stealth.Value, label + "/smoke-owner-exits");
            Check(!player.Stealing.Value && player.OnDidUnstealthyAction == null && player.OnItemStolen == null,
                label + "/stealing-and-subscriptions-removed");
            Check(!smoke.Presentation && player.ShaderFlags[1] == 0f && player.specRigidbody.IgnoreMask == 0,
                label + "/smoke-presentation-and-collision-cleaned");
            Check(box.Exits == 1 && !box.Presentation && player.OnDamaged == null && player.PostProcessProjectile == null,
                label + "/box-not-repeated");
            Check(player.FreezeAmount == 0f && !player.IsFrozen, label + "/freeze-accumulation-cleared");
            Check(!player.IsOnFire && !player.IsEthereal && player.CurrentFireMeterValue == 0f &&
                player.CurrentPoisonMeterValue == 0f && player.CurrentCurseMeterValue == 0f &&
                player.CurrentDrainMeterValue == 0f && player.CurrentStoneGunTimer == 0f, label + "/existing-meters-cleared");
            Check(player.Curse == 7f && player.Damage == 2f && player.ownerlessStatModifiers.Count == 1 &&
                ReferenceEquals(player.ownerlessStatModifiers[0], modifier) && player.passiveItems.Count == 1 &&
                ReferenceEquals(player.passiveItems[0], equipment) && ReferenceEquals(player.CurrentGun, gun),
                label + "/permanent-stats-equipment-and-modifiers-preserved");
            plugin.RestoreCoopStatusLayer(player);
            Check(smoke.Exits == 1 && box.Exits == 1, label + "/owners-unsubscribed-on-repeat");
        }
        private static void PitKeys(bool gunKey, bool handKey, bool unknown)
        {
            string label = "1212/pit-gun-" + gunKey + "/hand-" + handKey + "/unknown-" + unknown;
            PlayerController player = FreshPlayer(false);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            if (gunKey) player.ToggleGunRenderers(false, "pitfall");
            if (handKey) player.ToggleHandRenderers(false, "pitfall");
            if (unknown) { player.ToggleGunRenderers(false, "katana"); player.ToggleHandRenderers(false, "bullet veil"); }
            player.IsFalling = true;
            plugin.Down(player);
            Check(player.FallRecoveries == 1 && !player.IsFalling && player.transform.position.x == 8f &&
                player.transform.position.y == 10f, label + "/real-pit-recovery");
            Check(player.HasGunKey("pitfall") == gunKey && player.HasHandKey("pitfall") == handKey,
                label + "/downing-retains-pit-keys");
            plugin.HandleCoopLife(plugin.RescuePacket());
            Check(!player.HasGunKey("pitfall"), label + "/gun-key-released");
            Check(!player.HasHandKey("pitfall"), label + "/hand-key-released");
            Check(player.HasGunKey("katana") == unknown && player.HasHandKey("bullet veil") == unknown,
                label + "/unknown-keys-preserved");
            Check(player.GunHidden == unknown && player.HandHidden == unknown, label + "/visibility-follows-remaining-keys");
            plugin.RestoreCoopPlayerNative(player, false, false, false, true, Color.white, null);
            Check(!player.HasGunKey("pitfall") && !player.HasHandKey("pitfall") &&
                player.HasGunKey("katana") == unknown && player.HasHandKey("bullet veil") == unknown, label + "/repeat-safe");
        }
        private static bool Calls(Mono.Cecil.Cil.Instruction instruction, string owner, string name)
        {
            MethodReference method = instruction.Operand as MethodReference;
            return method != null && method.DeclaringType.FullName == owner && method.Name == name;
        }
        private static MethodDefinition Method(TypeDefinition type, string name)
        { return type.Methods.Single(method => method.Name == name); }
        private static void NativeContracts(string assemblyPath)
        {
            using (AssemblyDefinition native = AssemblyDefinition.ReadAssembly(assemblyPath))
            {
                TypeDefinition player = native.MainModule.GetType("PlayerController");
                MethodDefinition action = Method(player, "DidUnstealthyAction");
                Check(action.Body.Instructions.Any(instruction => instruction.Operand is FieldReference &&
                    ((FieldReference)instruction.Operand).Name == "OnDidUnstealthyAction") &&
                    action.Body.Instructions.Any(instruction => instruction.Operand is MethodReference &&
                    ((MethodReference)instruction.Operand).Name == "Invoke"), "native/DidUnstealthyAction-dispatches-owner-event");
                MethodDefinition smoke = Method(native.MainModule.GetType("ConsumableStealthItem"), "BreakStealth");
                foreach (string name in new[] { "remove_OnDidUnstealthyAction", "remove_OnItemStolen", "ChangeSpecialShaderFlag", "SetCapableOfStealing" })
                    Check(smoke.Body.Instructions.Any(instruction => Calls(instruction, "PlayerController", name)), "native/smoke/" + name);
                Check(smoke.Body.Instructions.Any(instruction => Calls(instruction, "SpeculativeRigidbody", "RemoveCollisionLayerIgnoreOverride")),
                    "native/smoke/removes-collision-ignore");
                MethodDefinition smokeStart = Method(native.MainModule.GetType("ConsumableStealthItem").NestedTypes.Single(
                    type => type.Name.StartsWith("<HandleStealth>")), "MoveNext");
                Check(smokeStart.Body.Instructions.Any(instruction => Calls(instruction, "PlayerController", "add_OnDidUnstealthyAction")) &&
                    smokeStart.Body.Instructions.Any(instruction => Calls(instruction, "PlayerController", "add_OnItemStolen")),
                    "native/smoke/registers-owner-endpoints");
                Mono.Cecil.Cil.Instruction[] smokeBody = smoke.Body.Instructions.ToArray();
                int stealth = Array.FindIndex(smokeBody, instruction => Calls(instruction, "GameActor", "SetIsStealthed"));
                Check(stealth >= 2 && (string)smokeBody[stealth - 1].Operand == "smoke" && smokeBody[stealth - 2].OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4_0,
                    "native/smoke/removes-real-smoke-key");
                MethodDefinition boxDamage = Method(native.MainModule.GetType("CardboardBoxItem"), "OnDamaged");
                Check(boxDamage.Body.Instructions.Any(instruction => Calls(instruction, "CardboardBoxItem", "BreakStealth")),
                    "native/box/damage-already-breaks-stealth");
                MethodDefinition boxExit = Method(native.MainModule.GetType("CardboardBoxItem"), "BreakStealth");
                Check(boxExit.Body.Instructions.Any(instruction => Calls(instruction, "PlayerController", "remove_OnDidUnstealthyAction")) &&
                    boxExit.Body.Instructions.Any(instruction => Calls(instruction, "HealthHaver", "remove_OnDamaged")) &&
                    boxExit.Body.Instructions.Any(instruction => Calls(instruction, "PlayerController", "remove_PostProcessProjectile")),
                    "native/box/unsubscribes-owner");
                Check(Method(native.MainModule.GetType("GameActor"), "SetIsStealthed").Body.Instructions.Any(instruction =>
                    Calls(instruction, "OverridableBool", "SetOverride")) &&
                    Method(native.MainModule.GetType("OverridableBool"), "SetOverride").Body.Instructions.Any(instruction =>
                    Calls(instruction, "OverridableBool", "RemoveOverride")), "native/stealth-removal-is-keyed");
                MethodDefinition fall = Method(player.NestedTypes.Single(type => type.Name.StartsWith("<FallDownCR>")), "MoveNext");
                MethodDefinition pit = Method(player.NestedTypes.Single(type => type.Name.StartsWith("<PitRespawn>")), "MoveNext");
                Mono.Cecil.Cil.Instruction[] fallBody = fall.Body.Instructions.ToArray(), pitBody = pit.Body.Instructions.ToArray();
                int damage = Array.FindIndex(pitBody, instruction => Calls(instruction, "HealthHaver", "ApplyDamage"));
                foreach (string name in new[] { "ToggleGunRenderers", "ToggleHandRenderers" })
                {
                    int hide = Array.FindIndex(fallBody, instruction => Calls(instruction, "PlayerController", name));
                    Check(hide >= 2 && fallBody[hide - 1].Operand as string == "pitfall" &&
                        fallBody[hide - 2].OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4_0, "native/pit/sets-" + name);
                    int restore = Array.FindIndex(pitBody, instruction => Calls(instruction, "PlayerController", name));
                    Check(damage >= 0 && restore > damage && pitBody[restore - 2].OpCode.Code == Mono.Cecil.Cil.Code.Ldc_I4_1 &&
                        pitBody[restore - 1].Operand is FieldReference && ((FieldReference)pitBody[restore - 1].Operand).Name == "Empty",
                        "native/pit/damage-before-clear-" + name);
                    MethodDefinition toggle = Method(player, name);
                    Check(toggle.Body.Instructions.Any(instruction => Calls(instruction, "OverridableBool", "RemoveOverride")) &&
                        toggle.Body.Instructions.Any(instruction => Calls(instruction, "OverridableBool", "SetOverride")), "native/render-key-endpoint/" + name);
                }
            }
            AssemblyBuilder dynamicAssembly = AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName("PitIteratorEndpoint"), AssemblyBuilderAccess.Run);
            TypeBuilder builder = dynamicAssembly.DefineDynamicModule("pit").DefineType("PitIterator");
            builder.DefineField("$this", typeof(PlayerController), System.Reflection.FieldAttributes.Public);
            builder.DefineField("$PC", typeof(int), System.Reflection.FieldAttributes.Public);
            MethodBuilder move = builder.DefineMethod("MoveNext", System.Reflection.MethodAttributes.Public, typeof(bool), Type.EmptyTypes);
            move.GetILGenerator().Emit(EmitCodes.Ldc_I4_0);
            move.GetILGenerator().Emit(EmitCodes.Ret);
            Type iterator = builder.CreateType();
            MethodInfo damageEndpoint = typeof(HealthHaver).GetMethod("ApplyDamage");
            MethodInfo tail = typeof(PlayerController).GetMethod("ToggleGunRenderers");
            DynamicMethod branch = new DynamicMethod("pitBranch", typeof(bool), new[] { iterator }, typeof(EtgMultiplayerPlugin), true);
            ILGenerator emitter = branch.GetILGenerator();
            List<CodeInstruction> transformed = GhostPitRespawnTranspiler(new[] {
                new CodeInstruction(EmitCodes.Callvirt, damageEndpoint), new CodeInstruction(EmitCodes.Call, tail)
            }, iterator.GetMethod("MoveNext"), emitter).ToList();
            int earlyReturn = transformed.FindIndex(instruction => instruction.opcode == EmitCodes.Ret);
            int nativeTail = transformed.FindIndex(instruction => Equals(instruction.operand, tail));
            Check(earlyReturn > 0 && nativeTail > earlyReturn && Equals(transformed[0].operand, damageEndpoint) &&
                transformed.Any(instruction => instruction.operand is MethodInfo && ((MethodInfo)instruction.operand).Name == "IsNetworkGhost"),
                "product/pit-transpiler/ghost-exits-after-damage-before-native-render-tail");
            Check(transformed[earlyReturn - 1].opcode == EmitCodes.Ldc_I4_0 &&
                transformed[earlyReturn - 2].opcode == EmitCodes.Stfld &&
                ((FieldInfo)transformed[earlyReturn - 2].operand).Name == "$PC" &&
                transformed[earlyReturn - 3].opcode == EmitCodes.Ldc_I4_M1,
                "product/pit-transpiler/terminates-iterator-with-false");
            foreach (CodeInstruction instruction in transformed.Skip(1).Take(nativeTail - 1))
            {
                foreach (Label label in instruction.labels) emitter.MarkLabel(label);
                if (instruction.operand == null) emitter.Emit(instruction.opcode);
                else if (instruction.operand is FieldInfo) emitter.Emit(instruction.opcode, (FieldInfo)instruction.operand);
                else if (instruction.operand is MethodInfo) emitter.Emit(instruction.opcode, (MethodInfo)instruction.operand);
                else if (instruction.operand is Label) emitter.Emit(instruction.opcode, (Label)instruction.operand);
                else throw new NotSupportedException("Unexpected injected operand: " + instruction.operand);
            }
            emitter.Emit(EmitCodes.Ldc_I4_1);
            emitter.Emit(EmitCodes.Ret);
            foreach (bool session in new[] { false, true })
                foreach (bool ghost in new[] { false, true })
                {
                    Instance = new EtgMultiplayerPlugin { sessionStarted = session };
                    PlayerController endpoint = FreshPlayer(false);
                    endpoint.IsGhost = ghost;
                    object state = Activator.CreateInstance(iterator);
                    iterator.GetField("$this").SetValue(state, endpoint);
                    iterator.GetField("$PC").SetValue(state, 4);
                    bool reachesTail = (bool)branch.Invoke(null, new[] { state });
                    Check(reachesTail == !(session && ghost) && (int)iterator.GetField("$PC").GetValue(state) ==
                        (session && ghost ? -1 : 4), "product/pit-transpiler/executed-branch/session-" + session + "/ghost-" + ghost);
                }
            Instance = null;
        }
        public static int Main(string[] args)
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            Run("native-contracts", delegate { NativeContracts(args[0]); });
            foreach (bool recoveryFirst in new[] { false, true })
                foreach (bool releaseFirst in new[] { false, true })
                    foreach (bool immune in new[] { false, true })
                        Run("protection", delegate { ProtectionChain(recoveryFirst, releaseFirst, immune); });
            foreach (bool recoveryFirst in new[] { false, true })
                foreach (bool downImmune in new[] { false, true })
                    foreach (bool recoveryImmune in new[] { false, true })
                        Run("different-players", delegate { DifferentPlayers(recoveryFirst, downImmune, recoveryImmune); });
            Run("status-direct", delegate { StatusLayer(false); });
            Run("status-packet", delegate { StatusLayer(true); });
            foreach (bool gunKey in new[] { false, true })
                foreach (bool handKey in new[] { false, true })
                    foreach (bool unknown in new[] { false, true })
                        Run("pit-keys", delegate { PitKeys(gunKey, handKey, unknown); });
            Console.WriteLine("PLAYER-REVIVAL checks=" + checks + " failures=" + failures + " errors=" + errors);
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
