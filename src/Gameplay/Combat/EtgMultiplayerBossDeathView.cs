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
                prefix: new HarmonyMethod(hooks, "CaptureBossDeathRoom"));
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
        }

        private static void ReleaseBossDeathRoom(BossKillCam __instance)
        {
            if (Instance == null || !ReferenceEquals(Instance.scopedDeathCam, __instance)) return;
            Instance.scopedDeathCam = null;
            Instance.scopedDeathRoom = null;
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

    internal static class BossDeathViewPlayback
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct BossDeathViewBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint U;
            [System.Runtime.InteropServices.FieldOffset(0)] public int I;
            [System.Runtime.InteropServices.FieldOffset(0)] public ushort S;
            [System.Runtime.InteropServices.FieldOffset(0)] public float F;
            [System.Runtime.InteropServices.FieldOffset(0)] private byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] private byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] private byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] private byte b3;

            public void Write(byte[] target, int offset)
            {
                target[offset] = b0; target[offset + 1] = b1;
                target[offset + 2] = b2; target[offset + 3] = b3;
            }

            public void Write16(byte[] target, int offset)
            {
                target[offset] = b0; target[offset + 1] = b1;
            }
        }

        private const string BossDeathViewReason = "etgm-boss-death-view";
        internal static uint NextSequence(ref uint sequence)
        {
            if (++sequence == 0) sequence++;
            return sequence;
        }

        internal static bool TryRetireBody(EtgMultiplayerPlugin.BossDeathViewPort port, int id, AIActor other, AIActor advanced)
        {
            if (other == null || other == advanced) return false;
            DraGunController controller = other.GetComponent<DraGunController>();
            if (controller == null || controller.isAdvanced) return false;
            return port.MarkSilent(id);
        }

        internal static void Begin(EtgMultiplayerPlugin.BossDeathViewPort port, int id, AIActor actor)
        {
            if (port.VictorySettlementRequested || port.Stream != null || actor == null) return;
            var room = actor.ParentRoom;
            if (room == null)
            {
                // Replicas are instantiated without ConfigureOnPlacement: they must not be
                // registered as native enemies just to authorize a display-only death view.
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null || gm.Dungeon.data == null) return;
                Vector3 position = actor.transform.position;
                IntVector2 cell = new IntVector2(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y));
                // GetAbsoluteRoomFromPosition otherwise selects the nearest room even outside
                // the dungeon. A missing/out-of-bounds replica must not take over that camera.
                if (!gm.Dungeon.data.CheckInBoundsAndValid(cell)) return;
                room = gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell);
            }
            if (room == null) return;
            IntVector2 origin = room.area.basePosition;
            port.Stream = new BossDeathViewStream(id, origin.x, origin.y, Time.unscaledTime, BraveTime.ScaledTimeSinceStartup);
            port.LogBoth("boss death view authorized id=" + id + " room=" + origin.x + "," + origin.y
                + " roomSource=" + (actor.ParentRoom != null ? "native" : "replica-position"));
        }

        internal static void Broadcast(EtgMultiplayerPlugin.BossDeathViewPort port, int id, GameManager gm, BossPresentationLifetime lifetime, ref bool viewEnded, IntVector2 room)
        {
            CameraController camera = gm.MainCameraController;
            Pixelator pixelator = Pixelator.Instance;
            bool locked = gm.PrimaryPlayer != null
                && gm.PrimaryPlayer.CurrentInputState == PlayerInputState.NoInput;
            // The actor disappears before the native white fade and input lock finish.
            if (lifetime.Ended && pixelator.fade >= 1f && !locked) viewEnded = true;
            byte[] packet = new byte[BossDeathViewWire.Size];
            new BossDeathViewBytes { U = EtgMultiplayerPlugin.BossDeathViewPort.Magic }.Write(packet, 0);
            packet[4] = BossDeathViewWire.MsgBossDeathView;
            packet[5] = viewEnded ? (byte)0
                : (byte)(BossDeathViewWire.Active | (locked ? BossDeathViewWire.Locked : 0));
            packet[7] = EtgMultiplayerPlugin.BossDeathViewPort.Revision;
            uint sequence = port.NextSequence();
            new BossDeathViewBytes { U = sequence }.Write(packet, 8);
            new BossDeathViewBytes { S = (ushort)id }.Write16(packet, 12);
            new BossDeathViewBytes { I = room.x }.Write(packet, 16);
            new BossDeathViewBytes { I = room.y }.Write(packet, 20);
            Vector3 position = camera.transform.position;
            float[] values = { position.x, position.y, port.NormalizeHostZoom(camera.OverrideZoomScale), port.NormalizeHostZoom(camera.CurrentZoomScale), pixelator.fade };
            for (int n = 0; n < values.Length; n++)
                new BossDeathViewBytes { F = values[n] }.Write(packet, 24 + n * 4);
            Color32 color = pixelator.FadeColor;
            packet[44] = color.r; packet[45] = color.g; packet[46] = color.b; packet[47] = color.a;
            if (BossDeathViewWire.Valid(packet, EtgMultiplayerPlugin.BossDeathViewPort.Revision)) port.Broadcast(packet);
        }

        internal static void Handle(EtgMultiplayerPlugin.BossDeathViewPort port, byte[] packet)
        {
            if (!port.IsClient || port.Stream == null) return;
            bool first = port.Stream.Frame == null;
            if (port.Stream.Accept(packet, EtgMultiplayerPlugin.BossDeathViewPort.Revision, Time.unscaledTime, BraveTime.ScaledTimeSinceStartup) && first)
                port.LogBoth("boss death view first frame id=" + port.Stream.Id
                    + " sequence=" + BitConverter.ToUInt32(packet, 8));
        }

        internal static void SetLocked(EtgMultiplayerPlugin.BossDeathViewPort port, bool locked)
        {
            if (port.State.bossDeathViewLocked == locked) return;
            port.State.bossDeathViewLocked = locked;
            if (port.State.bossDeathPlayer != null)
            {
                if (locked) port.State.bossDeathPlayer.SetInputOverride(BossDeathViewReason);
                else port.State.bossDeathPlayer.ClearInputOverride(BossDeathViewReason);
            }
            if (port.State.bossDeathManager != null) port.State.bossDeathManager.PreventPausing = locked || port.State.bossDeathSavedPause;
            if (port.State.bossDeathUi != null)
            {
                if (locked) port.State.bossDeathUi.HideCoreUI(BossDeathViewReason);
                else port.State.bossDeathUi.ShowCoreUI(BossDeathViewReason);
                port.State.bossDeathUi.ToggleLowerPanels(!locked, false, BossDeathViewReason);
            }
        }

        internal static void Tick(EtgMultiplayerPlugin.BossDeathViewPort port)
        {
            if (port.Stream == null) return;
            GameManager gm = GameManager.Instance;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (!port.IsClient || !port.SessionStarted || port.Stream.Finished(Time.unscaledTime, BraveTime.ScaledTimeSinceStartup)
                || gm == null || gm.IsLoadingLevel || player == null || player.CurrentRoom == null
                || player.CurrentRoom.area.basePosition != new IntVector2(port.Stream.RoomX, port.Stream.RoomY)
                || GameManager.IsBossIntro)
            {
                Clear(port);
                return;
            }
            byte[] packet = port.Stream.Frame;
            if (packet == null || gm.MainCameraController == null || !Pixelator.HasInstance) return;
            if (port.Camera == null)
            {
                port.State.bossDeathManager = gm; port.State.bossDeathPlayer = player; port.State.bossDeathUi = GameUIRoot.Instance;
                port.State.bossDeathSavedPause = gm.PreventPausing;
                port.Camera = gm.MainCameraController; port.State.bossDeathPixelator = Pixelator.Instance;
                port.State.bossDeathSavedManual = port.Camera.ManualControl;
                port.State.bossDeathSavedPosition = port.Camera.OverridePosition;
                port.CaptureZoom(port.Camera);
                port.State.bossDeathSavedZoom = port.BaselineZoom();
                port.State.bossDeathSavedCurrentZoom = port.Camera.CurrentZoomScale;
                port.State.bossDeathSavedFade = port.State.bossDeathPixelator.fade; port.State.bossDeathSavedColor = port.State.bossDeathPixelator.FadeColor;
                // #91 独立核验：若 `#91` 的镜头租约正持有这把锁，这里的 `savedManual` 会是 true，
                // 而退出时 `SetManualControl(true)` 会把 manual 留在别人已经放手的镜头上。
                // 这一行的作用是把「租约是不是在死亡演出之前拿到了锁」变成可读事实，
                // 否则该路径的可达性只能靠猜。顺序由 `EtgMultiplayerMod.cs` 的 tick 链决定：
                // `TickBossSync` 在前、`TickBossDeathView` 在后（死亡演出后写）——
                // 引方法名不引行号，行号会随无关改动漂移。
                port.LogBoth("BOSS-DEATH-VIEW acquire savedManual=" + (port.State.bossDeathSavedManual ? 1 : 0)
                    + " manual=" + (port.Camera.ManualControl ? 1 : 0));
            }
            if (port.Camera != gm.MainCameraController || port.State.bossDeathPixelator != Pixelator.Instance
                || port.State.bossDeathPlayer != player) { Clear(port); return; }
            port.State.bossDeathAppliedPosition = new Vector3(BitConverter.ToSingle(packet, 24),
                BitConverter.ToSingle(packet, 28), port.Camera.transform.position.z);
            port.State.bossDeathAppliedZoom = BitConverter.ToSingle(packet, 32);
            port.State.bossDeathAppliedCurrentZoom = BitConverter.ToSingle(packet, 36);
            port.State.bossDeathAppliedFade = BitConverter.ToSingle(packet, 40);
            port.State.bossDeathAppliedColor = new Color32(packet[44], packet[45], packet[46], packet[47]);
            // Manual control already bypasses tracking; leave its private tracking state untouched.
            port.Camera.SetManualControl(true, false);
            port.Camera.OverridePosition = port.State.bossDeathAppliedPosition;
            port.ApplyZoom(port.Camera,
                port.State.bossDeathAppliedZoom, port.State.bossDeathAppliedCurrentZoom);
            port.State.bossDeathPixelator.fade = port.State.bossDeathAppliedFade;
            port.State.bossDeathPixelator.FadeColor = port.State.bossDeathAppliedColor;
            SetLocked(port, (packet[5] & BossDeathViewWire.Locked) != 0);
        }

        internal static void Clear(EtgMultiplayerPlugin.BossDeathViewPort port)
        {
            SetLocked(port, false);
            // A loading fade or a newer local camera owner must not be overwritten on cleanup.
            bool noOtherBossOwner = port.NoOtherBossOwner;
            bool owned = port.Camera != null && port.Camera.ManualControl
                && (port.Camera.OverridePosition == port.State.bossDeathAppliedPosition || noOtherBossOwner);
            if (owned)
            {
                bool restoreManual = port.State.bossDeathSavedManual;
                if (restoreManual && noOtherBossOwner)
                    restoreManual = false;
                port.Camera.SetManualControl(restoreManual, false);
                port.Camera.OverridePosition = port.State.bossDeathSavedPosition;
                if (!restoreManual) port.Camera.StartTrackingPlayer();
                if (port.State.bossDeathSavedZoom < 0f && port.State.bossDeathSavedCurrentZoom < 0f) { }
            }
            bool yieldedZoom = port.YieldedZoom;
            port.RestoreZoom(port.Camera, yieldedZoom);
            if ((owned || port.Stream != null) && noOtherBossOwner && GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null)
            {
                PlayerController lp = GameManager.Instance.PrimaryPlayer;
                if (!lp.IsGhost && lp.sprite != null && lp.sprite.renderer != null)
                {
                    lp.IsVisible = true;
                    lp.sprite.renderer.enabled = true;
                }
            }
            // #91 独立核验指出的两件事，都靠这一行区分：
            // ① 守卫不成立时（位置被别的持有者抢写）根本没进还原块，若把日志写在块内，
            //    「没打印」既可能是「没走这条路径」也可能是「被抢写」，两者无法分辨；
            // ② `acquire savedManual=1` 单独不算缺陷——最常见的情况就是 `#91` 租约自己拿着锁，
            //    而租约释放时会正常还回去。
            // 三分法（核验方给的读法）：
            //   owned=1 restored=1 manual=1 → 把 true 还了回去，锁可能真散着（配 acquire 行确认）
            //   owned=1 restored=0 manual=1 → 还原成 false 后又被别人锁上，正常
            //   owned=0                     → 守卫没进，`savedManual` 被丢弃；锁在不在别人手上，
            //                                 这一行本身证明不了，要看下游有没有租约/暂停接手的证据
            // 注意本方法有两条调用方，**两条**的 `restored=1 manual=1` 都是散锁：
            // ① `ClearBossState`（`EtgMultiplayerBosses.cs` 的会话/换层清理）—— 最易读的形态：
            //    Boss 战早已结束、场景正在拆，镜头却还是手动没人接手。
            //    这一处读数没有歧义的理由不是「租约本帧已经释放过」（清理由会话/换层触发，
            //    不保证那一帧跑过 `TickBossSync`），而是：若租约这一刻仍持有，它自己的清理块
            //    会先把锁还掉，轮不到这里留下 manual=true。
            // ② `TickBossDeathView` 自己的早退（换房 / `IsBossIntro` / 视图超时）—— 同样会散锁，
            //    只不过发生在演出中途，不如 ① 好读。**不要**把 ① 的结论反过来当成「别处无害」。
            port.LogBoth("BOSS-DEATH-VIEW release owned=" + (owned ? 1 : 0)
                + " restored=" + (port.State.bossDeathSavedManual ? 1 : 0)
                + " manual=" + (port.Camera != null && port.Camera.ManualControl ? 1 : 0));
            if (port.State.bossDeathPixelator != null && port.State.bossDeathPixelator.fade == port.State.bossDeathAppliedFade
                && port.State.bossDeathPixelator.FadeColor == port.State.bossDeathAppliedColor)
            {
                port.State.bossDeathPixelator.fade = port.State.bossDeathSavedFade;
                port.State.bossDeathPixelator.FadeColor = port.State.bossDeathSavedColor;
            }
            port.Stream = null; port.Camera = null; port.State.bossDeathPixelator = null;
            port.State.bossDeathPlayer = null; port.State.bossDeathUi = null; port.State.bossDeathManager = null;
        }
    }
}
