using System;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 one { get { return new Vector3(1, 1, 1); } }
        public static Vector3 zero { get { return new Vector3(); } }
    }
}
public class BraveBehaviour { }
public sealed partial class AIActor { public bool IsNormalEnemy = true; }
public sealed partial class Sprite
{
    public int deathEffects;
    public GameObject lastEffect;
    public void PlayEffectOnSprite(GameObject effect, Vector3 position, bool attached)
    { deathEffects++; lastEffect = effect; }
}
public sealed class SpeculativeRigidbody
{
    public bool enabled = true;
    public Vector2 Velocity = new Vector2(10, 0);
    public Projectile projectile;
    public GameActor actor;
    public readonly Sprite sprite = new Sprite();
    public readonly GameObject gameObject = new GameObject();
    public int reinitialized;
    public void Reinitialize() { reinitialized++; }
    public T GetComponent<T>() where T : class
    { return typeof(T) == typeof(Projectile) ? projectile as T : actor as T; }
}
public partial class KnifeShieldEffect
{
    public readonly SpeculativeRigidbody[] blades = { new SpeculativeRigidbody(), new SpeculativeRigidbody() };
    public int contacts, destructions;
    public KnifeShieldEffect(PlayerController owner, bool light = true)
    { m_player = owner; m_lightknife = light; m_knives = blades; deathVFX = new GameObject(); }
    public void Contact(Projectile projectile, int blade = 0)
    { OnPreCollision(blades[blade], new PixelCollider(), projectile.specRigidbody, new PixelCollider()); }
    public bool BladeExists(int index) { return m_knives[index] != null; }
    public GameObject DeathEffect { get { return deathVFX; } }
}
