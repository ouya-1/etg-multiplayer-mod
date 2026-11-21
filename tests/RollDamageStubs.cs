using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace UnityEngine
{
    public class GameObject : Object { }
    public struct Quaternion { public static Quaternion identity; }
    public struct Color { public float r,g,b,a;public Color(float red,float green,float blue,float alpha) { r=red;g=green;b=blue;a=alpha; } }
    public partial struct Vector2
    {
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x,value.y); }
    }
    public static partial class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static int Clamp(int value,int min,int max) { return Math.Min(max,Math.Max(min,value)); }
    }
}
public enum CollisionLayer { PlayerHitBox,PlayerCollider }
public static class CollisionMask { public static int LayerToMask(params CollisionLayer[] layers) { return 3; } }
public enum ColliderType { HitBox }
public static class PhysicsEngine { public static bool SkipCollision; }
public class DungeonDoorController : UnityEngine.Object { }
public class FreezeOnDeath : UnityEngine.Object { public bool IsDeathFrozen; }
public class GameActorEffect { }
public class GameActorFreezeEffect : GameActorEffect { public float UnfreezeDamagePercent=.5f; }
public partial class AIActor
{
    public bool IsFrozen,ManualKnockbackHandling,freezeTint;
    public bool CanTargetPlayers=true,tableClear=true;
    public FreezeOnDeath frozenDeath;
    public GameActorFreezeEffect freezeEffect;
    public AIAnimator aiAnimator;
    public tk2dSpriteAnimator spriteAnimator=new tk2dSpriteAnimator();
    public T GetComponent<T>() where T:class { return frozenDeath as T; }
    public GameActorEffect GetEffect(string name) { return freezeEffect; }
    public bool HasSourcedOverrideColor(string name) { return name=="freeze" && freezeTint; }
    protected bool CheckTableRaycast(SpeculativeRigidbody source,SpeculativeRigidbody target) { return tableClear; }
}
public class AIAnimator
{
    public bool LockFacingDirection;
    public float FacingDirection;
    public bool HasDirectionalAnimation(string name) { return false; }
    public bool PlayUntilCancelled(string name) { return false; }
}
public class tk2dSpriteAnimationClip { public string name; }
public class tk2dSpriteAnimator
{
    public tk2dSpriteAnimationClip CurrentClip;
    public Dictionary<string,tk2dSpriteAnimationClip> clips=new Dictionary<string,tk2dSpriteAnimationClip>();
    public tk2dSpriteAnimationClip GetClipByName(string name)
    { tk2dSpriteAnimationClip value;return name!=null&&clips.TryGetValue(name,out value)?value:null; }
    public void Play(tk2dSpriteAnimationClip clip) { CurrentClip=clip; }
}
public partial class HealthHaver
{
    public string overrideDeathAnimBulletScript="";
    public bool CanCurrentlyBeKilled { get { return vulnerable; } }
    public float GetMaxHealth() { return 100; }
    public tk2dSpriteAnimationClip GetDeathClip(float angle) { return null; }
    private float NativeBossMultiplier(float damage,string source) { return damage; }
}
public partial class PixelCollider { public Vector2 UnitBottomLeft,UnitDimensions; }
public partial class SpeculativeRigidbody
{
    public AIActor aiActor;
    public UnityEngine.Object projectile;
    public PixelCollider HitboxPixelCollider=new PixelCollider();
    public int ignoreMask=3,maskWrites;
    public void AddCollisionLayerIgnoreOverride(int mask) { ignoreMask|=mask;maskWrites++; }
    public void RemoveCollisionLayerIgnoreOverride(int mask) { ignoreMask&=~mask;maskWrites++; }
    public Vector2 GetUnitCenter(ColliderType kind) { return new Vector2(); }
    public T GetComponent<T>() where T:class { return aiActor==null?null:aiActor.GetComponent<T>(); }
}
public partial class PlayerController
{
    public bool IsDodgeRolling=true,DodgeRollIsBlink,IsGhost,IsFalling;
    public event Action<PlayerController,AIActor> OnRolledIntoEnemy;
    public event Action<UnityEngine.Object> OnDodgedProjectile;
    private void InitializeNativeActorName() { ActorName="Player ID 0"; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() { }
    public void Contact(AIActor actor) { OnPreRigidbodyCollision(specRigidbody,null,actor.specRigidbody,null); }
    public void NewRoll() { m_rollDamagedEnemies.Clear(); }
}
public class SpikedArmorItem { }
public class HelmetItem { }
public static class PassiveItem
{
    public static Dictionary<PlayerController,Dictionary<Type,int>> ActiveFlagItems=new Dictionary<PlayerController,Dictionary<Type,int>>();
}
public static class BraveMathCollege
{
    public static float ClampAngle360(float value) { return value%360; }
    public static Vector2 ClosestPointOnRectangle(Vector2 point,Vector2 min,Vector2 size) { return point; }
}
public static class BraveResources { public static object Load(string name) { return new GameObject(); } }
public static class SpawnManager { public static void SpawnVFX(GameObject prefab,Vector2 pos,Quaternion rot,bool ignoresPools) { } }
public enum Achievement { KILL_FROZEN_ENEMY_WITH_ROLL }
public class PlatformInterface { public int achievements;public void AchievementUnlock(Achievement value) { achievements++; } }
public partial class GameManager { public PlatformInterface platformInterface=new PlatformInterface(); }
public partial class Gun { private GameActor m_owner; }
namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic=0x4D475445;public const byte Revision=255; }
    public partial class EtgMultiplayerPlugin
    {
        private const byte EnemyHitNativePlayerSword=0x80;
        private const int ReplicaPlayerBodyIgnoreMask=3;
        private bool localDowned;
        private void InstallPunchoutStarHooks(HarmonyLib.Harmony harmony) { }
        private static void LogBoth(string text) { }
        public static void NetworkDamagePostfix(HealthHaver __instance,object __state)
        {
            DamageObservation observation=__state as DamageObservation;
            if(observation!=null) lastObservedSlot=observation.slot;
            if(__instance.IsDead && __instance.aiActor!=null)
                __instance.aiActor.spriteAnimator.Play(__instance.aiActor.spriteAnimator.GetClipByName(__instance.lastDeathOverride));
        }
        private static int lastObservedSlot=-99;
        private const byte ProtocolRevision=255,MsgEnemyDeath=0x1A;
        private const int MaxPendingDeathDescriptors=128;
        private int deathDescriptorsTombstoned,deathDescriptorsReceived,deathCausePoisonedReceived,deathCauseTintReceived,deathDescriptorsCorpseNone,deathDescriptorsCorpseVisual;
        private readonly Dictionary<int,EnemyDeathDescriptor> pendingDeathDescriptors=new Dictionary<int,EnemyDeathDescriptor>();
        private bool IsEnemyTombstoned(int id) { return false; }
        private bool HasCorpseGrace(int id) { return false; }
        private EnemyState TakeCorpseGrace(int id) { return null; }
        private void DropOldestDeathDescriptor() { throw new NotSupportedException(); }
        private void ReplayEnemyDeathVisuals(EnemyState state,EnemyDeathDescriptor? descriptor) { }
    }
}
