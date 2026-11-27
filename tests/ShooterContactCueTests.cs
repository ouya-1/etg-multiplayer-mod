using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class GameObject
    {
        public object component;
        public GameObject parent;
    }
    public class Component
    {
        public GameObject gameObject { get; } = new GameObject();
        public T GetComponent<T>() where T : class { return gameObject.component as T; }
        public T GetComponentInParent<T>() where T : class
        {
            for (var o = gameObject; o != null; o = o.parent)
                if (o.component is T t) return t;
            return null;
        }
    }
    public class Material { }
    public enum EventType { Repaint, Layout }
    public class Event { public static Event current = new Event(); public EventType type; }
    public class Camera
    {
        public Rect pixelRect = new Rect(20, 10, 200, 100);
        public Vector3 WorldToViewportPoint(Vector3 world) { return new Vector3(world.x / 10, world.y / 10, 1); }
    }
    public struct Color32
    {
        private Color color;
        public Color32(byte r, byte g, byte b, byte a) { color = new Color(r/255f, g/255f, b/255f, a/255f); }
        public static implicit operator Color(Color32 c) { return c.color; }
    }
    public static class RectExtensions
    {
        public static bool Contains(this Rect r, Vector2 p) { return p.x >= r.x && p.y >= r.y && p.x < r.xMax && p.y < r.yMax; }
    }
    public static class Mathf
    {
        public static float Max(float a, float b) { return Math.Max(a,b); }
        public static float Round(float x) { return (float)Math.Round(x); }
    }
}
public class BraveBehaviour : Component { public SpeculativeRigidbody specRigidbody { get; } = new SpeculativeRigidbody(); }
public class GameActor : BraveBehaviour { }
public class PlayerController : GameActor { }
public class AIActor : GameActor { }
public class SpeculativeRigidbody : Component
{
    public AIActor aiActor;
    public SpeculativeRigidbody except;
    public List<PixelCollider> PixelColliders = new List<PixelCollider>();
    public bool IsGhostCollisionException(SpeculativeRigidbody other) { return other == except; }
    public bool enabled, CollideWithOthers, CollideWithTileMap;
    public Vector2 Velocity;
    public void Reinitialize() { }
}
public class CastResult { public PixelCollider OtherPixelCollider; public Vector2 Contact; }
public class CollisionData : CastResult { public SpeculativeRigidbody OtherRigidbody; }
public class PixelCollider { }
public class tk2dBaseSprite { }
public class PunchoutGunController { }
public class CameraController { public Camera Camera = new Camera(); }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
    public PlayerController PrimaryPlayer = new PlayerController();
    public CameraController MainCameraController = new CameraController();
}
public class Projectile : BraveBehaviour
{
    public GameActor Owner;
    protected enum HandleDamageResult { NO_HEALTH }
    protected virtual HandleDamageResult HandleDamage(SpeculativeRigidbody target, PixelCollider collider,
        out bool fatal, PlayerController player, bool delayed) { throw new Exception("lost virtual dispatch"); }
    protected virtual void OnRigidbodyCollision(CollisionData collision) { throw new NotImplementedException(); }
}
internal class ProbeShot : Projectile
{
    public int calls;
    public CollisionData expected;
    public Action uponDamage;
    protected override HandleDamageResult HandleDamage(SpeculativeRigidbody target, PixelCollider collider,
        out bool fatal, PlayerController player, bool delayed)
    {
        if (target != expected.OtherRigidbody || collider != expected.OtherPixelCollider || delayed
            || player != expected.OtherRigidbody.GetComponent<PlayerController>()) throw new Exception("changed damage arguments");
        calls++;
        uponDamage?.Invoke();
        fatal = false;
        return HandleDamageResult.NO_HEALTH; // Contact is not an authority damage result.
    }
}
namespace EtgMultiplayer
{
    // The installed Harmony instruction types/matchers are real. Only reflection lookup and
    // installer recording substitute for detouring a live Unity process in a PS7 runtime.
    internal static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name,
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static); }
    }
    internal class HarmonyMethod
    {
        public MethodInfo method;
        public HarmonyMethod(Type t, string n) { method = AccessTools.Method(t, n); }
    }
    internal class Harmony
    {
        public MethodInfo hook;
        public void Patch(MethodInfo target, HarmonyMethod transpiler)
        {
            if (target != AccessTools.Method(typeof(Projectile), "OnRigidbodyCollision")) throw new Exception("wrong contact hook");
            hook = transpiler.method;
        }
    }
    internal class NetworkEnemyReplica { /* REPLICA_WIRE_ID */ }
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient = true, hosting, sessionStarted = true, blockedOverlay;
        private int mySlot = 1, myFloor = 2, pingVisibleMask;
        private float teamVitalsBottom;
        private long enemyStatusReceived, enemyStatusMissing, enemyStatusFlashStarted;
        private int appliedStatuses;
        private class EnemyState { public ushort wireId; public NetworkEnemyReplica replica; public AIActor actor; public bool hittable = true; public int floor; }
        private Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
        private Dictionary<Projectile,uint> hostProjectileIds = new Dictionary<Projectile,uint>(), remoteProjectileIds = new Dictionary<Projectile,uint>();
        private void NeutralizeReplicaTouchDamage(EnemyState state) { }
        private void ApplyEnemyStatusToActor(int id, AIActor actor, byte flags, Color tint) { appliedStatuses++; }
        private void DeferEnemyStatus(int id, byte flags, Color tint, byte seq, int collider) { throw new Exception("missing actor"); }
        private bool IsBlockingOverlayUiOpen() { return blockedOverlay; }
        private bool SessionOverlayAllowed() { return true; }
        private float HudScale() { return 1f; }
        private void DrawTeamVitals() { } private void DrawDropInfoPanel() { } private void DrawExitGateHint() { }
        private void DrawFoyerGateHint() { } private void DrawBossAssemblyHint() { } private void DrawCoopLife() { } private void DrawRescueHints() { }

        private static void Require(bool ok, string name) { if (!ok) throw new Exception(name); }
        private static string Stamp(float time) { return time.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture); }
        private void DrawAt(float time, int x = -1, int y = -1)
        {
            Time.unscaledTime = time;
            GUI.draws.Clear(); DrawHudBranch();
            var edges = GUI.draws.Select(d => d.rect).ToList();
            if (x == -1) Require(edges.Count == 0, "unexpected contact draw at " + Stamp(time));
            else Require(edges.Count == 4 && edges.All(r => r.width > 0 && r.height > 0 && !r.Contains(new Vector2(x, y)))
                && edges.Min(r => r.x) == x-4 && edges.Max(r => r.xMax) == x+4
                && edges.Min(r => r.y) == y-4 && edges.Max(r => r.yMax) == y+4, "missing/misplaced hollow HUD frame at " + Stamp(time));
        }
        private const ushort EnemyId = 317;
        private static byte[] Status(uint sequence, byte flash)
        {
            var packet = new byte[24]; BitConverter.GetBytes(0x4D475445).CopyTo(packet, 0);
            packet[4] = 0x8B; packet[6] = 1; packet[7] = 255;
            BitConverter.GetBytes(EnemyId).CopyTo(packet, 8); packet[15] = flash;
            BitConverter.GetBytes(sequence).CopyTo(packet, 16); BitConverter.GetBytes(3).CopyTo(packet, 20);
            return packet;
        }
        private static byte[] Ack(uint seq)
        {
            var packet = new byte[22]; BitConverter.GetBytes(0x4D475445).CopyTo(packet, 0); packet[4] = 0x21;
            BitConverter.GetBytes(seq).CopyTo(packet, 8); BitConverter.GetBytes(EnemyId).CopyTo(packet, 20); return packet;
        }
        public static string Run(string gameAssembly)
        {
            var p = Instance = new EtgMultiplayerPlugin();
            var registration = new Harmony(); p.InstallContactFromAwake(registration);
            var transpile = registration.hook.CreateDelegate<Func<IEnumerable<CodeInstruction>,IEnumerable<CodeInstruction>>>();
            var original = ShooterContactNativeSlice.Compile(gameAssembly, input => input);
            var collision = ShooterContactNativeSlice.Compile(gameAssembly, transpile);
            Screen.height = 180; Time.unscaledTime = 1; Event.current.type = EventType.Repaint;
            var target = new EnemyState { actor = new AIActor(), replica = new NetworkEnemyReplica(), wireId = EnemyId, floor = p.myFloor };
            var data = new CollisionData { Contact = new Vector2(2,3), OtherRigidbody = target.actor.specRigidbody, OtherPixelCollider = new PixelCollider() };
            var parent = new GameObject { component = target.replica }; data.OtherRigidbody.gameObject.parent = parent;
            p.enemyStates[EnemyId] = target; p.ConfigureEnemyHitCollider(target);
            var local = GameManager.Instance.PrimaryPlayer;
            var shot = new ProbeShot { Owner = local, expected = data };
            original(shot, data); Require(shot.calls == 1, "original virtual damage call"); p.DrawAt(1);
            shot.uponDamage = () => p.DrawAt(1, 60, 140); // Observe already ran, though damage has not returned.
            collision(shot, data); shot.uponDamage = null;
            Require(shot.calls == 2 && p.appliedStatuses == 0 && p.enemyStatusFlashStarted == 1 && p.enemyFlashByEntity.ContainsKey(EnemyId) && p.pendingEnemyHits.Count == 0,
                "contact changed authority state, missed local flash, or changed virtual call count before any incoming packet");
            p.DrawAt(1, 60, 140);
            p.Dispatch(Status(100, 8));
            Require(p.enemyFlashSeqSeen.TryGetValue(EnemyId, out var seen) && seen == 8 && p.enemyStatusFlashStarted == 1, "0x8B baseline missing or replayed");
            p.DrawAt(1.05f, 60, 140); p.Dispatch(Status(101, 9));
            Require(p.appliedStatuses == 2 && p.enemyStatusFlashStarted == 1 && p.enemyFlashByEntity.TryGetValue(EnemyId, out var flash)
                && flash.firstFrame,
                "predicted flash did not deduplicate authority flash inside window");
            p.pendingEnemyHits[77] = new PendingEnemyHit(); p.pendingEnemyHits[78] = new PendingEnemyHit();
            p.DrawAt(1.08f, 60, 140); byte beforeAck = p.enemyFlashSeqSeen[EnemyId]; p.Dispatch(Ack(77));
            Require(!p.pendingEnemyHits.ContainsKey(77) && p.pendingEnemyHits.ContainsKey(78)
                && p.enemyStatusFlashStarted == 1 && p.enemyFlashSeqSeen[EnemyId] == beforeAck, "ACK did not retire just its request");
            p.DrawAt(1.119f, 60, 140); p.DrawAt(1.121f);
            p.Dispatch(Ack(78)); p.DrawAt(1.125f); p.Dispatch(Ack(77)); p.DrawAt(1.35f);
            p.Dispatch(Status(102, 10)); p.DrawAt(1.35f);
            Require(p.pendingEnemyHits.Count == 0 && p.enemyStatusFlashStarted == 2 && p.enemyFlashSeqSeen[EnemyId] == 10,
                "lost real authority flash after contact");

            // Negative contacts enter the same installed prefix: ghost returns early; other
            // cases still reach the virtual damage boundary without arming this local mark.
            var excluded = new List<string>();
            Action<string,Action,Action,bool> reject = (name, arrange, restore, ghost) => {
                int before = shot.calls; long beforeFlash = p.enemyStatusFlashStarted; arrange(); collision(shot, data);
                Require(!p.shooterContactCue.TryGetPoint(Time.unscaledTime, out _) && p.enemyStatusFlashStarted == beforeFlash && shot.calls == before + (ghost ? 0 : 1), name);
                p.DrawAt(Time.unscaledTime); restore(); excluded.Add(name);
            };
            reject("ghost", () => shot.specRigidbody.except = data.OtherRigidbody, () => shot.specRigidbody.except = null, true);
            reject("ownerless", () => shot.Owner = null, () => shot.Owner = local, false);
            reject("remote owner", () => shot.Owner = new PlayerController(), () => shot.Owner = local, false);
            reject("world-tracked", () => p.remoteProjectileIds.Add(shot, 5), () => p.remoteProjectileIds.Remove(shot), false);
            reject("non-enemy body", () => { parent.component = null; data.OtherRigidbody.gameObject.component = local; },
                () => { parent.component = target.replica; data.OtherRigidbody.gameObject.component = null; }, false);
            reject("retired replica", () => p.enemyStates.Remove(EnemyId), () => p.enemyStates.Add(EnemyId,target), false);
            reject("same-ID replacement", () => target.replica = new NetworkEnemyReplica(), () => target.replica = (NetworkEnemyReplica)parent.component, false);
            reject("other floor", () => target.floor++, () => target.floor--, false);
            reject("host", () => { p.IsClient = false; p.hosting = true; }, () => { p.IsClient = true; p.hosting = false; }, false);
            collision(shot,data); p.DrawAt(1.14f, 60, 140);
            // Detached segment: no parent link to the root. The registered actor is its only owner.
            target.actor.gameObject.parent = parent;
            data.OtherRigidbody = new SpeculativeRigidbody { aiActor = target.actor };
            data.Contact = new Vector2(6,7); collision(shot,data); p.DrawAt(1.15f, 140, 100);
            p.blockedOverlay = true; p.DrawAt(1.16f); p.blockedOverlay = false;
            Event.current.type = EventType.Layout; p.DrawAt(1.17f); Event.current.type = EventType.Repaint;
            p.DrawAt(1.18f, 140, 100); p.ClearContactForFloor(); p.DrawAt(1.19f);
            return "PASS installed collision control + patched virtual call, contact before receive, 0x8B advance, 0x21 retirement/no replay, latest hollow HUD submission/expiry/clear; rejected: " + string.Join(", ", excluded);
        }
    }
}
