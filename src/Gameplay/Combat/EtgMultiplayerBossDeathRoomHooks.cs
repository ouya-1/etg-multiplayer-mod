using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private BossKillCam scopedDeathCam;
        private RoomHandler scopedDeathRoom;
        private PlayerController scopedDeathSpectator;
        private CameraController scopedDeathCamera;
        private static readonly PlayerController[] NoDeathSpectators = new PlayerController[0];

        private static RoomHandler DeathCamRoomAt(Vector2 point)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return null;
            IntVector2 cell = point.ToIntVector2(VectorConversions.Floor);
            return gm.Dungeon.data.CheckInBoundsAndValid(cell) ? gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell) : null;
        }

        private static RoomHandler DeathCamBossRoom(SpeculativeRigidbody body)
        {
            if (body == null) return null;
            AIActor actor = body.aiActor;
            return actor != null && actor.ParentRoom != null ? actor.ParentRoom : DeathCamRoomAt(body.UnitCenter);
        }

        private static void InstallBossDeathRoomHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(GameUIRoot), "TriggerBossKillCam"),
                transpiler: new HarmonyMethod(hooks, "BossDeathRoomClearTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(BossKillCam), "TriggerSequence"),
                prefix: new HarmonyMethod(hooks, "CaptureBossDeathRoom"),
                transpiler: new HarmonyMethod(hooks, "DeathCamAudienceTranspiler"));
            foreach (string name in new[] { "InvariantUpdate", "EndSequence", "ForceCancelSequence" })
                harmony.Patch(AccessTools.Method(typeof(BossKillCam), name),
                    prefix: new HarmonyMethod(hooks, "RefreshBossDeathAudience"),
                    transpiler: new HarmonyMethod(hooks, "DeathCamAudienceTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(BossKillCam), "OnDestroy"),
                prefix: new HarmonyMethod(hooks, "ReleaseBossDeathRoom"));
            harmony.Patch(AccessTools.Method(typeof(BossKillCam), "InvariantUpdate"),
                transpiler: new HarmonyMethod(hooks, "BossDeathRoomClearTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(BossKillCam), "KillAllEnemies"),
                prefix: new HarmonyMethod(hooks, "BossDeathRoomEnemiesPrefix"));
        }

        private static void CaptureBossDeathRoom(BossKillCam __instance, SpeculativeRigidbody bossSRB)
        {
            if (Instance == null || !Instance.sessionStarted) return;
            Instance.scopedDeathCam = __instance;
            Instance.scopedDeathRoom = DeathCamBossRoom(bossSRB);
            GameManager gm = GameManager.Instance;
            PlayerController player = gm.PrimaryPlayer;
            Instance.scopedDeathSpectator = player && player.CurrentRoom == Instance.scopedDeathRoom ? player : null;
            Instance.scopedDeathCamera = Instance.scopedDeathSpectator ? gm.MainCameraController : null;
        }

        private static void ReleaseBossDeathRoom(BossKillCam __instance)
        {
            if (Instance == null || !ReferenceEquals(Instance.scopedDeathCam, __instance)) return;
            Instance.scopedDeathCam = null;
            Instance.scopedDeathRoom = null;
            Instance.scopedDeathSpectator = null;
            Instance.scopedDeathCamera = null;
        }

        // Joining the room midway does not acquire a camera that never locked this player.
        // Keep the native death sequence and its room-scoped world cleanup running on both sides.
        private static bool HasBossDeathAudience(BossKillCam cam)
        {
            EtgMultiplayerPlugin p = Instance;
            return p == null || !ReferenceEquals(p.scopedDeathCam, cam) || p.scopedDeathRoom == null
                || p.scopedDeathSpectator != null;
        }

        private static void RefreshBossDeathAudience(BossKillCam __instance)
        {
            EtgMultiplayerPlugin p = Instance;
            if (p == null || !ReferenceEquals(p.scopedDeathCam, __instance) || p.scopedDeathRoom == null
                || ReferenceEquals(p.scopedDeathSpectator, null)) return;
            PlayerController player = p.scopedDeathSpectator;
            if (player && player.CurrentRoom == p.scopedDeathRoom && GameManager.Instance.PrimaryPlayer == player) return;
            // A spectator has left. Undo only this sequence's acquisition, once (no exit cleanse).
            p.scopedDeathSpectator = null;
            if (player)
            {
                player.ClearInputOverride("bossKillCam");
                if (player.healthHaver) player.healthHaver.IsVulnerable = true;
                player.SuppressEffectUpdates = false;
            }
            BraveTime.ClearMultiplier(__instance.gameObject);
            StickyFrictionManager.Instance.FrictionEnabled = true;
            CameraController camera = p.scopedDeathCamera;
            p.scopedDeathCamera = null;
            if (camera && camera.ManualControl)
            {
                camera.StartTrackingPlayer();
                camera.SetManualControl(false);
            }
        }

        private static PlayerController[] BossDeathAudience(GameManager gm, BossKillCam cam)
        {
            return HasBossDeathAudience(cam) ? gm.AllPlayers : NoDeathSpectators;
        }

        private static float BossMotionProgress(float progress, BossKillCam cam)
        {
            // A hidden return motion may have zero distance/speed because the camera never moved.
            return HasBossDeathAudience(cam) ? progress : 1f;
        }

        private static IEnumerable<CodeInstruction> DeathCamAudienceTranspiler(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            foreach (CodeInstruction ins in instructions)
            {
                if (ins.Calls(AccessTools.PropertyGetter(typeof(GameManager), "AllPlayers")))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(ins).MoveBlocksFrom(ins);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(hooks, "BossDeathAudience"));
                    continue;
                }
                var field = ins.operand as FieldInfo;
                var method = ins.operand as MethodInfo;
                if (ins.opcode == OpCodes.Stfld && field != null && field.DeclaringType == typeof(CutsceneMotion)
                    && field.Name == "lerpProgress")
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(ins).MoveBlocksFrom(ins);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(hooks, "BossMotionProgress"));
                }
                int consumed = 0;
                if (ins.opcode == OpCodes.Stfld && field != null
                    && ((field.DeclaringType == typeof(CameraController) && field.Name == "OverridePosition")
                        || (field.DeclaringType == typeof(StickyFrictionManager) && field.Name == "FrictionEnabled")))
                    consumed = 2;
                if (method != null && method.ReturnType == typeof(void) &&
                    ((method.DeclaringType == typeof(CameraController) && (method.Name == "SetManualControl"
                        || method.Name == "StopTrackingPlayer" || method.Name == "StartTrackingPlayer"
                        || method.Name == "RemoveFocusPoint" || method.Name == "ForceUpdateControllerCameraState"))
                    || (method.DeclaringType == typeof(BraveTime) && (method.Name == "ClearMultiplier" || method.Name == "SetTimeScaleMultiplier"))
                    || (method.DeclaringType == typeof(BraveInput) && method.Name == "DoSustainedScreenShakeVibration")
                    || (method.DeclaringType == typeof(Transform) && method.Name == "set_position")))
                    consumed = method.GetParameters().Length + (method.IsStatic ? 0 : 1);
                if (consumed != 0)
                {
                    Label native = generator.DefineLabel(), after = generator.DefineLabel();
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(ins).MoveBlocksFrom(ins);
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(hooks, "HasBossDeathAudience"));
                    yield return new CodeInstruction(OpCodes.Brtrue, native);
                    for (int i = 0; i < consumed; i++) yield return new CodeInstruction(OpCodes.Pop);
                    yield return new CodeInstruction(OpCodes.Br, after);
                    ins.labels.Add(native);
                    yield return ins;
                    var next = new CodeInstruction(OpCodes.Nop);
                    next.labels.Add(after);
                    yield return next;
                    continue;
                }
                yield return ins;
            }
        }

        private static IEnumerable<CodeInstruction> BossDeathRoomClearTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            bool first = __originalMethod.DeclaringType == typeof(GameUIRoot);
            MethodInfo original = AccessTools.Method(typeof(StaticReferenceManager), "DestroyAllEnemyProjectiles");
            MethodInfo scoped = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                first ? "ClearEnteringBossRoomShots" : "ClearRunningBossRoomShots");
            foreach (CodeInstruction ins in instructions)
            {
                if (ins.Calls(original))
                {
                    yield return new CodeInstruction(first ? OpCodes.Ldarg_2 : OpCodes.Ldarg_0)
                        .MoveLabelsFrom(ins).MoveBlocksFrom(ins);
                    ins.opcode = OpCodes.Call;
                    ins.operand = scoped;
                }
                yield return ins;
            }
        }

        private static void ClearEnteringBossRoomShots(SpeculativeRigidbody bossSRB)
        {
            if (Instance == null || !Instance.sessionStarted) StaticReferenceManager.DestroyAllEnemyProjectiles();
            else ClearBossRoomShots(DeathCamBossRoom(bossSRB));
        }

        private static void ClearRunningBossRoomShots(BossKillCam cam)
        {
            if (Instance == null || !Instance.sessionStarted) StaticReferenceManager.DestroyAllEnemyProjectiles();
            else if (ReferenceEquals(Instance.scopedDeathCam, cam)) ClearBossRoomShots(Instance.scopedDeathRoom);
        }

        private static void ClearBossRoomShots(RoomHandler room)
        {
            if (room == null) return;
            List<Projectile> targets = null;
            var shots = StaticReferenceManager.AllProjectiles;
            for (int i = 0; i < shots.Count; ++i)
            {
                Projectile shot = shots[i];
                if (!shot || shot.Owner is PlayerController || !(shot.collidesWithPlayer || shot.Owner is AIActor)
                    || DeathCamRoomAt(shot.transform.position) != room) continue;
                if (targets == null) targets = new List<Projectile>();
                targets.Add(shot);
            }
            if (targets != null)
                foreach (Projectile shot in targets) shot.DieInAir(false, false);
        }

        private static bool BossDeathRoomEnemiesPrefix(BossKillCam __instance)
        {
            if (Instance == null || !Instance.sessionStarted) return true;
            RoomHandler room = ReferenceEquals(Instance.scopedDeathCam, __instance) ? Instance.scopedDeathRoom : null;
            if (room == null) return false;
            room.ClearReinforcementLayers();
            var enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies != null)
                foreach (AIActor enemy in new List<AIActor>(enemies))
                {
                    if (!enemy || !enemy.healthHaver) continue;
                    if (enemy.PreventAutoKillOnBossDeath) continue;
                    SpawnEnemyOnDeath spawn = enemy.GetComponent<SpawnEnemyOnDeath>();
                    if (spawn) UnityEngine.Object.Destroy(spawn);
                    enemy.healthHaver.minimumHealth = 0f;
                    enemy.healthHaver.ApplyDamage(10000f, Vector2.zero, "Boss Kill",
                        CoreDamageTypes.None, DamageCategory.Unstoppable, ignoreInvulnerabilityFrames: true);
                }
            return false;
        }
    }
}
