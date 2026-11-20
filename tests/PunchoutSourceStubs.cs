using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

public class CheckAnimation : Attribute { public CheckAnimation(object value) { } }
public class dfSprite { }
public class tk2dSpriteAnimator : MonoBehaviour
{
    public string played;
    public void Play(string name) { played = name; }
    public bool QueryInvulnerabilityFrame() { return false; }
}
public class GameUIAmmoController
{
    public readonly List<dfSprite> sprites = new List<dfSprite>();
    public dfSprite RegisterNewAdditionalSprite(string name)
    { dfSprite sprite = new dfSprite(); sprites.Add(sprite); return sprite; }
    public void DeregisterAdditionalSprite(dfSprite sprite) { sprites.Remove(sprite); }
}
public class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public static bool HasInstance { get { return Instance != null; } }
    public readonly GameUIAmmoController ammo = new GameUIAmmoController();
    public GameUIAmmoController GetAmmoControllerForPlayerID(int playerId) { return ammo; }
}
public class GameActor : MonoBehaviour
{
    public HealthHaver healthHaver;
    public SpeculativeRigidbody specRigidbody;
    public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
    public void ApplyEffect(object effect, float duration = -1f, object source = null) { }
}
public class AIActor : GameActor
{
    public bool IsNormalEnemy = true, HitByEnemyBullets, HasDamagedPlayer, IsBlackPhantom;
}
public class PlayerController : GameActor
{
    public int PlayerIDX;
    public GunInventory inventory = new GunInventory();
    public PlayerStats stats = new PlayerStats();
    public Gun CurrentGun;
    public Action<Projectile, PlayerController> OnHitByProjectile;
    public event Action<PlayerController> OnReceivedDamage;
    public void ReceiveDamage() { if (OnReceivedDamage != null) OnReceivedDamage(this); }
}
public class PlayerStats
{
    public enum StatType { DamageToBosses }
    public float GetStatValue(StatType type) { return 1f; }
}
public class GunInventory { }
public class ProjectileModule { }
public class Gun : MonoBehaviour
{
    public int PickupObjectId;
    public GameActor CurrentOwner;
    public string shootAnimation = "fire", chargeAnimation = "charge";
    public bool OverrideAnimations;
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public Func<Gun, Projectile, ProjectileModule, Projectile> OnPreFireProjectileModifier;
    public Action<Projectile> PostProcessProjectile;
    public Action OnDropped;
    public void Emit(Projectile projectile)
    { if (PostProcessProjectile != null) PostProcessProjectile(projectile); }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public float[] PierceDamageScaling = { 1f, 0.5f };
}
public class BraveBehaviour : MonoBehaviour { public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody(); }
public class SpeculativeRigidbody : MonoBehaviour
{
    public bool ReflectProjectiles;
    public HealthHaver healthHaver;
    public AIActor aiActor;
    public GameActor gameActor;
    public tk2dSpriteAnimator spriteAnimator;
    public Vector2 Velocity;
    public List<PixelCollider> PixelColliders = new List<PixelCollider>();
}
public class BehaviorSpeculator : MonoBehaviour { public void Stun(float duration) { } }
public class ExplodeOnDeath : MonoBehaviour { }
public class ProjectileData { public const float FixedFallbackDamageToEnemies = 10f; }
public class PixelCollider { }
public enum CoreDamageTypes { None }
public enum DamageCategory { Normal, BlackBullet }
public class HealthHaver : MonoBehaviour
{
    public float health = 100f;
    public bool IsBoss;
    public bool IsDead { get { return health <= 0; } }
    public float GetCurrentHealth() { return health; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ApplyDamage(float damage, Vector2 direction, string sourceName,
        CoreDamageTypes damageTypes = CoreDamageTypes.None, DamageCategory damageCategory = DamageCategory.Normal,
        bool ignoreInvulnerabilityFrames = false, PixelCollider hitPixelCollider = null, bool ignoreDamageCaps = false)
    { health -= damage; }
}
public partial class Projectile : BraveBehaviour
{
    public GameActor Owner;
    public string OwnerName = "primaryplayer";
    public float ModifiedDamage = 7f, BossDamageMultiplier = 1f, BlackPhantomDamageMultiplier = 1f;
    public bool DelayedDamageToExploders, IsBlackBullet, ignoreDamageCaps;
    private bool m_hasPierced;
    private int m_healthHaverHitCount;
    private static bool s_delayPlayerDamage;
    public CoreDamageTypes damageTypes;
    public Action<Projectile, SpeculativeRigidbody> OnWillKillEnemy;
    public Action<Projectile, SpeculativeRigidbody, bool> OnHitEnemy;
    public bool AppliesPoison, AppliesSpeedModifier, AppliesCharm, AppliesFreeze, AppliesCheese, AppliesBleed, AppliesFire, AppliesStun;
    public float PoisonApplyChance, SpeedApplyChance, CharmApplyChance, FreezeApplyChance, CheeseApplyChance, BleedApplyChance, FireApplyChance, StunApplyChance, AppliedStunDuration;
    public object healthEffect, speedEffect, charmEffect, freezeEffect, cheeseEffect, bleedEffect, fireEffect;
    public List<object> statusEffectsToApply = new List<object>();
    public void Hit(SpeculativeRigidbody target)
    {
        bool fatal;
        HandleDamage(target, null, out fatal, null);
        if (OnHitEnemy != null) OnHitEnemy(this, target, fatal);
    }
}
namespace UnityEngine
{
    public static class Random { public static float value { get { return 1f; } } }
}
namespace EtgMultiplayer
{
    public struct PeerHandle { }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient = true, sessionStarted = true, hosting, CheckpointLocalBlocked, settlementPending, settlementFinalized;
        private byte mySlot = 1;
        private int myFloor = 2, hostFloorCounter = 2, applyingHitSlot = -1, applyingEffectAttributionSlot = -1, applyingEffectSlot = -1, effectCauseSlot = -1;
        private float effectCauseUntil;
        private const int MaxPeers = 3;
        private const uint Magic = 3451;
        private const byte MsgEnemyHit = 0x20, MsgEnemyHitAck = 0x21;
        private const string MineCartCrushSource = "Minecart Damage";
        private uint sessionEpoch = 1, nextHitSequence;
        private int enemyHitsReported, pendingEnemyHitsDroppedNoSession;
        private PeerHandle manualPeer;
        private readonly Dictionary<uint, PendingEnemyHit> pendingEnemyHits = new Dictionary<uint, PendingEnemyHit>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private sealed class EnemyState { public AIActor actor; public int floor = 2; }
        private bool IsGhostDamage(HealthHaver health, string source) { return false; }
        private bool BeforePlayerDamage(HealthHaver health, ref object observation) { return false; }
        private int SessionPlayerCount() { return 2; }
        private bool LocalCartCrushDamage(HealthHaver health) { return false; }
        private int EnvironmentAttributionSlot() { return -1; }
        private Guid ParticipantForSlot(int slot) { return Guid.Empty; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private byte[] WrapWorldPacket(byte[] data) { return data; }
        private void SendTo(byte[] data, PeerHandle peer) { }
        private void LogBoth(string message) { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void HandleWorldPacket(byte[] data, PeerHandle from)
        { if (data[4] == MsgEnemyHitAck) HandleEnemyHitAck(data); }
    }
}
