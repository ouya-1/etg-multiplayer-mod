using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class MonoBehaviour { public bool enabled = true; }
    public class tk2dBaseSprite : MonoBehaviour { }
    public class tk2dSpriteAnimator : MonoBehaviour { }
    public class Renderer { public bool enabled = true; }
    public class Collider { public bool enabled = true; }
    public class Rigidbody2D { public bool simulated = true; }
    public struct Vector2 { public static readonly Vector2 zero = new Vector2(); }
    public class GameObject
    {
        public readonly List<object> components = new List<object>();
        public int arrayScans;
        public bool failScan;
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> result) where T : class
        {
            if (!includeInactive) throw new Exception("inactive children missing");
            if (failScan && typeof(T) == typeof(Collider)) throw new InvalidOperationException("scan failed");
            result.Clear();
            foreach (object component in components) if (component is T) result.Add((T)component);
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            arrayScans++;
            List<T> result = new List<T>(); GetComponentsInChildren(includeInactive, result);
            return result.ToArray();
        }
    }
}
public class SpeculativeRigidbody : MonoBehaviour { public Vector2 Velocity; }
public class Projectile : MonoBehaviour
{
    public bool collidesWithPlayer = true;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public void UpdateCollisionMask() { }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NetworkProjectile { public uint id; }
        private bool auditNoReplicaAnimator;
        private readonly List<MonoBehaviour> tracked = new List<MonoBehaviour>();
        private List<MonoBehaviour> BeginDisabledComponentTracking(Projectile projectile) { tracked.Clear(); return tracked; }
        private static int checks, failures;
        private static readonly Func<long> Allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        public static int Main()
        {
            ComponentTracking();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            GameObject first = new GameObject();
            Renderer renderer = new Renderer(), disabledRenderer = new Renderer { enabled = false };
            Collider collider = new Collider(), disabledCollider = new Collider { enabled = false };
            Rigidbody2D body = new Rigidbody2D(), disabledBody = new Rigidbody2D { simulated = false };
            first.components.Add(renderer); first.components.Add(disabledRenderer);
            first.components.Add(collider); first.components.Add(disabledCollider);
            first.components.Add(body); first.components.Add(disabledBody);
            Projectile projectile = new Projectile(); NetworkProjectile state = new NetworkProjectile { id = 1 };
            plugin.ApplyPreparedHide(state, projectile, first);
            PreparedHideState hide = plugin.preparedHideStates[1];
            Check(!renderer.enabled && !collider.enabled && !body.simulated && !projectile.enabled
                && !projectile.specRigidbody.enabled && !projectile.collidesWithPlayer, "prepared projectile hidden and inert");
            GameObject second = new GameObject(); Renderer other = new Renderer(); second.components.Add(other);
            Projectile otherProjectile = new Projectile();
            plugin.ApplyPreparedHide(new NetworkProjectile { id = 2 }, otherProjectile, second);
            Check(!ReferenceEquals(hide, plugin.preparedHideStates[2]), "live prepared projectiles keep separate restoration lists");
            plugin.AbandonPreparedHideState(1, projectile);
            Check(renderer.enabled && collider.enabled && body.simulated && projectile.enabled && projectile.specRigidbody.enabled,
                "abandon restores enabled components");
            Check(!disabledRenderer.enabled && !disabledCollider.enabled && !disabledBody.simulated && !other.enabled,
                "restoration preserves disabled components and other prepared projectiles");
            Check(hide.projectile == null && hide.renderers.Count == 0 && hide.colliders.Count == 0 && hide.bodies.Count == 0,
                "returned hide state releases component references");
            plugin.ApplyPreparedHide(state, projectile, first);
            Check(ReferenceEquals(hide, plugin.preparedHideStates[1]), "hide state and lists reused after retirement");
            plugin.AbandonPreparedHideState(1, projectile);
            plugin.AbandonPreparedHideState(2, otherProjectile);
            Check(other.enabled && otherProjectile.enabled, "second projectile restores independently");
            for (int iteration = 0; iteration < 64; iteration++) {
                plugin.ApplyPreparedHide(state, projectile, first); plugin.AbandonPreparedHideState(1, projectile);
            }
            long before = Allocated();
            for (int iteration = 0; iteration < 4096; iteration++) {
                plugin.ApplyPreparedHide(state, projectile, first); plugin.AbandonPreparedHideState(1, projectile);
            }
            long bytes = Allocated() - before;
            Check(first.arrayScans == 0 && second.arrayScans == 0, "prepared scans avoid array-returning Unity API");
            Check(bytes == 0, "steady prepared hide and retirement allocate zero bytes");
            first.failScan = true;
            try { plugin.ApplyPreparedHide(state, projectile, first); } catch (InvalidOperationException) { }
            plugin.AbandonPreparedHideState(1, projectile);
            Check(renderer.enabled && !disabledRenderer.enabled && projectile.specRigidbody.enabled && plugin.preparedHideStates.Count == 0,
                "partial preparation failure remains tracked for restoration");
            Console.WriteLine("H4-PROJECTILE checks=" + checks + " failures=" + failures + " steadyBytes=" + bytes);
            return failures == 0 ? 0 : 1;
        }
        private static void ComponentTracking()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            GameObject owner = new GameObject();
            Projectile projectile = new Projectile();
            tk2dBaseSprite sprite = new tk2dBaseSprite();
            MonoBehaviour active = new MonoBehaviour(), disabled = new MonoBehaviour { enabled = false };
            tk2dSpriteAnimator animator = new tk2dSpriteAnimator();
            owner.components.Add(projectile); owner.components.Add(projectile.specRigidbody); owner.components.Add(sprite);
            owner.components.Add(active); owner.components.Add(disabled); owner.components.Add(animator);
            plugin.DisableReplicaComponents(projectile, owner);
            Check(projectile.enabled && projectile.specRigidbody.enabled && sprite.enabled && !active.enabled && !animator.enabled,
                "real creation block preserves native projectile body and sprite");
            Check(plugin.tracked.Count == 2 && plugin.tracked.Contains(active) && plugin.tracked.Contains(animator)
                && !plugin.tracked.Contains(disabled) && plugin.scratchProjectileBehaviours.Count == 0,
                "real creation block tracks only components it disables and clears scratch references");
            plugin.auditNoReplicaAnimator = true;
            for (int iteration = 0; iteration < 64; iteration++) {
                active.enabled = true; animator.enabled = true; plugin.DisableReplicaComponents(projectile, owner);
            }
            long before = Allocated();
            for (int iteration = 0; iteration < 4096; iteration++) {
                active.enabled = true; animator.enabled = true; plugin.DisableReplicaComponents(projectile, owner);
            }
            long bytes = Allocated() - before;
            Check(bytes == 0 && owner.arrayScans == 0, "steady real creation component scans allocate zero bytes");
            Console.WriteLine("ALLOC creation-component-scan iterations=4096 bytes=" + bytes);
        }
    }
}
