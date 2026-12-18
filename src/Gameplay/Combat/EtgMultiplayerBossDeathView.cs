using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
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
        private uint bossDeathViewSequence;
        private BossDeathViewStream bossDeathView;
        private CameraController bossDeathCamera;
        private sealed class BossDeathViewState
        {
            public Pixelator bossDeathPixelator;
            public PlayerController bossDeathPlayer;
            public GameUIRoot bossDeathUi;
            public GameManager bossDeathManager;
            public bool bossDeathSavedManual, bossDeathSavedPause, bossDeathViewLocked;
            public Vector3 bossDeathSavedPosition, bossDeathAppliedPosition;
            public float bossDeathSavedZoom, bossDeathSavedCurrentZoom, bossDeathSavedFade;
            public float bossDeathAppliedZoom, bossDeathAppliedCurrentZoom, bossDeathAppliedFade;
            public Color bossDeathSavedColor, bossDeathAppliedColor;
            public int ReplacedDragunBodiesSilenced { get; set; }
        }

        private readonly BossDeathViewState bossDeathViewState = new BossDeathViewState();

        private static bool IsAdvancedDragunActor(AIActor actor) { return EnemyResourceResolver.IsAdvancedDragunActor(actor); }
        internal static string OrbitalItemResourceIdentity(int itemId) { return EnemyResourceResolver.OrbitalItemResourceIdentity(itemId); }
        private static string EnemyResourceIdentity(AIActor actor) { return EnemyResourceResolver.EnemyResourceIdentity(actor); }
        private static void ClearEnemyResourcePrefabCache() { EnemyResourceResolver.Clear(); }
        private static AIActor ResolveEnemyResourcePrefab(string identity) { return EnemyResourceResolver.Resolve(identity); }
        private static AIActor FindLoadedEnemyRoomClearPrefab(string identity) { return EnemyResourceResolver.FindLoadedEnemyRoomClearPrefab(identity); }
        private static AIActor FindEnemyDummyRealBody(AIActorDummy dummy) { return EnemyResourceResolver.FindEnemyDummyRealBody(dummy); }

        internal static int MapEnemyOrbitalItemId(int id, bool toWire)
        {
            CompatPickupWireMap map = Instance == null ? null : Instance.pickupWireMap;
            if (map == null) return -1;
            return toWire ? map.ToWirePickupId(id) : map.FromWirePickupId(id);
        }

        // #93：原生 `ConvertToGold` 先 Spawn 高级体、再 `Object.Destroy` 旧体
        // （`decompiled/DraGunController.cs:506,510`）；旧体不是战死。被替换掉的普通枪龙 id 必须走
        // 既有的静默退役通道（`CompanionAdmission.DeathFlagsSilentRetire`，`EtgMultiplayerWorld.cs`
        // 的移除 flags 构建），否则客机会把这条"无 descriptor 的移除"当成尸体去演一次死亡。
        // 只在主机注册高级体的同一拍执行；判据只认 `DraGunController.isAdvanced == false`。
        private void MarkReplacedDragunBodiesSilentRetired(AIActor advanced)
        {
            if (advanced == null || IsClient) return;
            int marked = 0;
            foreach (var entry in enemyStates)
            {
                AIActor other = entry.Value.actor;
                if (other == null || other == advanced) continue;
                DraGunController controller = other.GetComponent<DraGunController>();
                if (controller == null || controller.isAdvanced) continue;
                if (silentRetiredEnemyIds.Contains(entry.Key)) continue;
                silentRetiredEnemyIds.Add(entry.Key);
                bossDeathViewState.ReplacedDragunBodiesSilenced++;
                marked++;
            }
            if (marked > 0)
                LogBoth("BP93-GOLD: replaced dragun body marked silent retire ids=" + marked
                    + " (total " + bossDeathViewState.ReplacedDragunBodiesSilenced + ")");
        }

        private void BeginBossDeathView(int id, AIActor actor)
        {
            if (victorySettlementRequested || bossDeathView != null || actor == null) return;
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
            bossDeathView = new BossDeathViewStream(id, origin.x, origin.y, Time.unscaledTime, BraveTime.ScaledTimeSinceStartup);
            LogBoth("boss death view authorized id=" + id + " room=" + origin.x + "," + origin.y
                + " roomSource=" + (actor.ParentRoom != null ? "native" : "replica-position"));
        }

        private void BroadcastBossDeathView(int id, BossChildrenRetirement retirement)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.MainCameraController == null || !Pixelator.HasInstance) return;
            CameraController camera = gm.MainCameraController;
            Pixelator pixelator = Pixelator.Instance;
            bool locked = gm.PrimaryPlayer != null
                && gm.PrimaryPlayer.CurrentInputState == PlayerInputState.NoInput;
            // The actor disappears before the native white fade and input lock finish.
            if (retirement.lifetime.Ended && pixelator.fade >= 1f && !locked) retirement.viewEnded = true;
            byte[] packet = new byte[BossDeathViewWire.Size];
            new BossDeathViewBytes { U = Magic }.Write(packet, 0);
            packet[4] = BossDeathViewWire.MsgBossDeathView;
            packet[5] = retirement.viewEnded ? (byte)0
                : (byte)(BossDeathViewWire.Active | (locked ? BossDeathViewWire.Locked : 0));
            packet[7] = ProtocolRevision;
            if (++bossDeathViewSequence == 0) bossDeathViewSequence++;
            new BossDeathViewBytes { U = bossDeathViewSequence }.Write(packet, 8);
            new BossDeathViewBytes { S = (ushort)id }.Write16(packet, 12);
            new BossDeathViewBytes { I = retirement.room.x }.Write(packet, 16);
            new BossDeathViewBytes { I = retirement.room.y }.Write(packet, 20);
            Vector3 position = camera.transform.position;
            float[] values = { position.x, position.y, NormalizeHostZoom(camera.OverrideZoomScale), NormalizeHostZoom(camera.CurrentZoomScale), pixelator.fade };
            for (int n = 0; n < values.Length; n++)
                new BossDeathViewBytes { F = values[n] }.Write(packet, 24 + n * 4);
            Color32 color = pixelator.FadeColor;
            packet[44] = color.r; packet[45] = color.g; packet[46] = color.b; packet[47] = color.a;
            if (BossDeathViewWire.Valid(packet, ProtocolRevision)) BroadcastWorldPacket(packet);
        }

        private void HandleBossDeathView(byte[] packet)
        {
            if (!IsClient || bossDeathView == null) return;
            bool first = bossDeathView.Frame == null;
            if (bossDeathView.Accept(packet, ProtocolRevision, Time.unscaledTime, BraveTime.ScaledTimeSinceStartup) && first)
                LogBoth("boss death view first frame id=" + bossDeathView.Id
                    + " sequence=" + BitConverter.ToUInt32(packet, 8));
        }

        private void SetBossDeathViewLocked(bool locked)
        {
            if (bossDeathViewState.bossDeathViewLocked == locked) return;
            bossDeathViewState.bossDeathViewLocked = locked;
            if (bossDeathViewState.bossDeathPlayer != null)
            {
                if (locked) bossDeathViewState.bossDeathPlayer.SetInputOverride(BossDeathViewReason);
                else bossDeathViewState.bossDeathPlayer.ClearInputOverride(BossDeathViewReason);
            }
            if (bossDeathViewState.bossDeathManager != null) bossDeathViewState.bossDeathManager.PreventPausing = locked || bossDeathViewState.bossDeathSavedPause;
            if (bossDeathViewState.bossDeathUi != null)
            {
                if (locked) bossDeathViewState.bossDeathUi.HideCoreUI(BossDeathViewReason);
                else bossDeathViewState.bossDeathUi.ShowCoreUI(BossDeathViewReason);
                bossDeathViewState.bossDeathUi.ToggleLowerPanels(!locked, false, BossDeathViewReason);
            }
        }

        private void TickBossDeathView()
        {
            if (bossDeathView == null) return;
            GameManager gm = GameManager.Instance;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (!IsClient || !sessionStarted || bossDeathView.Finished(Time.unscaledTime, BraveTime.ScaledTimeSinceStartup)
                || gm == null || gm.IsLoadingLevel || player == null || player.CurrentRoom == null
                || player.CurrentRoom.area.basePosition != new IntVector2(bossDeathView.RoomX, bossDeathView.RoomY)
                || GameManager.IsBossIntro)
            {
                ClearBossDeathView();
                return;
            }
            byte[] packet = bossDeathView.Frame;
            if (packet == null || gm.MainCameraController == null || !Pixelator.HasInstance) return;
            if (bossDeathCamera == null)
            {
                bossDeathViewState.bossDeathManager = gm; bossDeathViewState.bossDeathPlayer = player; bossDeathViewState.bossDeathUi = GameUIRoot.Instance;
                bossDeathViewState.bossDeathSavedPause = gm.PreventPausing;
                bossDeathCamera = gm.MainCameraController; bossDeathViewState.bossDeathPixelator = Pixelator.Instance;
                bossDeathViewState.bossDeathSavedManual = bossDeathCamera.ManualControl;
                bossDeathViewState.bossDeathSavedPosition = bossDeathCamera.OverridePosition;
                AcquireZoomLease(ZoomLeaseBossDeath, bossDeathCamera);
                bossDeathViewState.bossDeathSavedZoom = LocalZoomBaselineTarget();
                bossDeathViewState.bossDeathSavedCurrentZoom = bossDeathCamera.CurrentZoomScale;
                bossDeathViewState.bossDeathSavedFade = bossDeathViewState.bossDeathPixelator.fade; bossDeathViewState.bossDeathSavedColor = bossDeathViewState.bossDeathPixelator.FadeColor;
                // #91 独立核验：若 `#91` 的镜头租约正持有这把锁，这里的 `savedManual` 会是 true，
                // 而退出时 `SetManualControl(true)` 会把 manual 留在别人已经放手的镜头上。
                // 这一行的作用是把「租约是不是在死亡演出之前拿到了锁」变成可读事实，
                // 否则该路径的可达性只能靠猜。顺序由 `EtgMultiplayerMod.cs` 的 tick 链决定：
                // `TickBossSync` 在前、`TickBossDeathView` 在后（死亡演出后写）——
                // 引方法名不引行号，行号会随无关改动漂移。
                LogBoth("BOSS-DEATH-VIEW acquire savedManual=" + (bossDeathViewState.bossDeathSavedManual ? 1 : 0)
                    + " manual=" + (bossDeathCamera.ManualControl ? 1 : 0));
            }
            if (bossDeathCamera != gm.MainCameraController || bossDeathViewState.bossDeathPixelator != Pixelator.Instance
                || bossDeathViewState.bossDeathPlayer != player) { ClearBossDeathView(); return; }
            bossDeathViewState.bossDeathAppliedPosition = new Vector3(BitConverter.ToSingle(packet, 24),
                BitConverter.ToSingle(packet, 28), bossDeathCamera.transform.position.z);
            bossDeathViewState.bossDeathAppliedZoom = BitConverter.ToSingle(packet, 32);
            bossDeathViewState.bossDeathAppliedCurrentZoom = BitConverter.ToSingle(packet, 36);
            bossDeathViewState.bossDeathAppliedFade = BitConverter.ToSingle(packet, 40);
            bossDeathViewState.bossDeathAppliedColor = new Color32(packet[44], packet[45], packet[46], packet[47]);
            // Manual control already bypasses tracking; leave its private tracking state untouched.
            bossDeathCamera.SetManualControl(true, false);
            bossDeathCamera.OverridePosition = bossDeathViewState.bossDeathAppliedPosition;
            ApplyZoomLeaseRelative(ZoomLeaseBossDeath, bossDeathCamera,
                bossDeathViewState.bossDeathAppliedZoom, bossDeathViewState.bossDeathAppliedCurrentZoom, true, false);
            bossDeathViewState.bossDeathPixelator.fade = bossDeathViewState.bossDeathAppliedFade;
            bossDeathViewState.bossDeathPixelator.FadeColor = bossDeathViewState.bossDeathAppliedColor;
            SetBossDeathViewLocked((packet[5] & BossDeathViewWire.Locked) != 0);
        }

        private void ClearBossDeathView()
        {
            SetBossDeathViewLocked(false);
            // A loading fade or a newer local camera owner must not be overwritten on cleanup.
            bool noOtherBossOwner = !clientBossIntro && !bossCameraLeaseApplied && !bossHostManualCamera;
            bool owned = bossDeathCamera != null && bossDeathCamera.ManualControl
                && (bossDeathCamera.OverridePosition == bossDeathViewState.bossDeathAppliedPosition || noOtherBossOwner);
            if (owned)
            {
                bool restoreManual = bossDeathViewState.bossDeathSavedManual;
                if (restoreManual && noOtherBossOwner)
                    restoreManual = false;
                bossDeathCamera.SetManualControl(restoreManual, false);
                bossDeathCamera.OverridePosition = bossDeathViewState.bossDeathSavedPosition;
                if (!restoreManual) bossDeathCamera.StartTrackingPlayer();
                if (bossDeathViewState.bossDeathSavedZoom < 0f && bossDeathViewState.bossDeathSavedCurrentZoom < 0f) { }
            }
            bool yieldedZoom = clientBossIntro || GameManager.IsBossIntro || pastSceneActive
                || minigameAuthority.IsActive || IsParallelPunchoutActive()
                || clientMechCameraApplied || bossCombatViewLeaseApplied
                || (GameManager.HasInstance && GameManager.Instance != null && GameManager.Instance.IsLoadingLevel);
            ReleaseZoomLease(ZoomLeaseBossDeath, bossDeathCamera, false, yieldedZoom);
            if ((owned || bossDeathView != null) && noOtherBossOwner && GameManager.HasInstance && GameManager.Instance.PrimaryPlayer != null)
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
            LogBoth("BOSS-DEATH-VIEW release owned=" + (owned ? 1 : 0)
                + " restored=" + (bossDeathViewState.bossDeathSavedManual ? 1 : 0)
                + " manual=" + (bossDeathCamera != null && bossDeathCamera.ManualControl ? 1 : 0));
            if (bossDeathViewState.bossDeathPixelator != null && bossDeathViewState.bossDeathPixelator.fade == bossDeathViewState.bossDeathAppliedFade
                && bossDeathViewState.bossDeathPixelator.FadeColor == bossDeathViewState.bossDeathAppliedColor)
            {
                bossDeathViewState.bossDeathPixelator.fade = bossDeathViewState.bossDeathSavedFade;
                bossDeathViewState.bossDeathPixelator.FadeColor = bossDeathViewState.bossDeathSavedColor;
            }
            bossDeathView = null; bossDeathCamera = null; bossDeathViewState.bossDeathPixelator = null;
            bossDeathViewState.bossDeathPlayer = null; bossDeathViewState.bossDeathUi = null; bossDeathViewState.bossDeathManager = null;
        }
    }
}
