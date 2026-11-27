using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // One local mark: a volley or piercing shot moves it to the latest contact instead of stacking effects.
    internal sealed class ShooterContactCue
    {
        private Vector2 point;
        private float expiresAt;

        internal void Show(Vector2 contact, float now)
        {
            point = contact;
            expiresAt = now + 0.12f;
        }

        internal bool TryGetPoint(float now, out Vector2 contact)
        {
            contact = point;
            return now < expiresAt;
        }

        internal void Clear() { expiresAt = 0f; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private readonly ShooterContactCue shooterContactCue = new ShooterContactCue();

        private void InstallShooterContactHook(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(Projectile), "OnRigidbodyCollision"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ShooterContactTranspiler"));
        }

        public static IEnumerable<CodeInstruction> ShooterContactTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo damage = AccessTools.Method(typeof(Projectile), "HandleDamage");
            MethodInfo observe = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ObserveShooterContact");
            foreach (CodeInstruction instruction in instructions)
            {
                // This call site is after the native ghost-exception return. Leave the damage arguments and result alone.
                if (instruction.Calls(damage))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Call, observe);
                }
                yield return instruction;
            }
        }

        public static void ObserveShooterContact(Projectile projectile, CollisionData collision)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || plugin.hosting || !plugin.sessionStarted || plugin.mySlot <= 0) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.PrimaryPlayer == null || projectile.Owner != gm.PrimaryPlayer
                || plugin.PlayerShotTrackedByWorld(projectile)) return;

            // Detached body hitboxes (e.g. Bashellisk's segments) point to the owning actor rather than parenting to it.
            SpeculativeRigidbody body = collision.OtherRigidbody;
            AIActor actor = body.aiActor;
            Component target = actor != null ? (Component)actor : body;
            NetworkEnemyReplica replica = target.GetComponentInParent<NetworkEnemyReplica>();
            // A retired replica can still be playing its death show; transmogrification can also replace the body for this ID.
            EnemyState current;
            if (replica != null && plugin.enemyStates.TryGetValue(replica.wireId, out current)
                && current.replica == replica && current.floor == plugin.myFloor)
            {
                plugin.shooterContactCue.Show(collision.Contact, Time.unscaledTime);
                int hitCollider = -1;
                if (collision.OtherPixelCollider != null && body != null && body.PixelColliders != null)
                    hitCollider = body.PixelColliders.IndexOf(collision.OtherPixelCollider);
                plugin.TriggerLocalPredictedEnemyFlash(replica.wireId, hitCollider);
            }
        }

        private void DrawShooterContactCue()
        {
            Vector2 world, hud;
            if (Event.current.type != EventType.Repaint || !shooterContactCue.TryGetPoint(Time.unscaledTime, out world)
                || mySlot <= 0 || !SessionOverlayAllowed()) return;
            CameraController controller = GameManager.Instance.MainCameraController;
            Camera camera = controller != null ? controller.Camera : null;
            if (!WorldToHud(camera, world, out hud)
                || !camera.pixelRect.Contains(new Vector2(hud.x, Screen.height - hud.y))) return;
            float unit = Mathf.Round(HudScale());
            UiTheme.Frame(new Rect(Mathf.Round(hud.x) - 4f * unit, Mathf.Round(hud.y) - 4f * unit,
                8f * unit, 8f * unit), UiTheme.BrassBright, unit);
        }
    }
}
