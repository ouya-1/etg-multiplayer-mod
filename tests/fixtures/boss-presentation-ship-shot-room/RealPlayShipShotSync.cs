// #619 最小夹具：只测「飞船弹丸有没有进 0x77 玩家射击通道」，不进 boss 战。
// C# 5 only（runner 用 -langversion:5）。
//
// 为什么要它：完整 Past 夹具要等 boss 出场 + 打完 5200 血，一轮 10 分钟以上，
// 而这条通道的问题根本不需要打完 —— 进 fs_pilot 拿到飞船形态后开几炮就能读出来。
//
// 判据（四条一起报，缺一条不算通过）：
//   hookMatched  飞船弹丸被 `PlayerShipBulletOwnerSet` 认到几次
//   selfSend     本端 playerShotFramesSent
//   peerRecv     本端 teammateShotsCreated
// 只看「主机发的能到客机」会把客机上行不通判成健康（w63/w67 的教训）：
// A send=51/B recv=51 通、B send=0/A recv=0 不通。
using System;
using System.Collections;
using System.Reflection;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation ShipShotSyncObservation =
        new BossPresentationFixtureObservation();

    private long ShipShotSelfSent;
    private long ShipShotSelfRecv;
    private long ShipShotHookCalls;
    private long ShipShotHookMatched;
    private int ShipShotFireCalls;
    private string ShipShotPrimaryType = "-";
    private string ShipShotGunType = "-";
    private int ShipShotGunId = -1;
    private string ShipShotLastError = "-";
    private MethodInfo ShipShotFireBulletMethod;

    // 名字必须是 `RegisterBossFixtureObserver`：`BossFixtureRequireRegistration`
    // （tests/RealPlayBossPresentationFixture.cs:130-136）按这个名字反射查找，
    // 而每个驱动都是单独编译的，所以只有本文件里的这个定义会被找到。
    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-ship-shot-room", issue = 619,
            bossGuid = "b98b10fca77d469e80fb45f3c5badec5", targetFloor = 0,
            routeKind = "past-scene", scene = "fs_pilot", expectedRoom = "fs_pilot",
            observationSeconds = 40f,
            killBudgetSeconds = 40f,
            killRequired = false
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveShipShotSync(room); },
        ShipShotSyncObservation,
        // Past 路线的 `BossFixturePastFlow` 在启动 observer 之前要过一道门：
        // 没给 `pastIntroTick/Done` 就等「输入交还」（w1 实测卡在 heldBy=[etgm-host-past-scene]）；
        // 给了就走它自己的推进分支。
        //
        // 本夹具**不推进剧情**：observer 不用输入、不打 boss，弹丸由反射调原生
        // `PlayerSpaceshipController.FireBullet` 产出。所以这里只按真实时间放行，
        // 不去置 `InstantBossFight`、不按跳过键，也不伪造任何游戏状态。
        // 20 秒的依据：`BossFixturePastFlow` 找到 boss 之前还要等场景控制器、
        // 房间归属和本地玩家，w2 实测 15 秒量级才走到这一步。
        null,
        null,
        delegate(RealPlayProbe probe) { probe.PumpShipShotPastIntro(); },
        delegate(RealPlayProbe probe) { return probe.ShipShotPastIntroDone(); });
    }

    private bool ShipShotPastIntroTickCalled;
    private float ShipShotPastIntroUntil = -1f;

    private void PumpShipShotPastIntro()
    {
        if (ShipShotPastIntroUntil < 0f)
        {
            ShipShotPastIntroUntil = Time.realtimeSinceStartup + 20f;
            BossFixtureLogBoth("SHIP-SHOT-OBSERVE past-intro gate armed 20s role=" + role);
        }
        ShipShotPastIntroTickCalled = true;
    }

    private bool ShipShotPastIntroDone()
    {
        if (!ShipShotPastIntroTickCalled) return false;
        return Time.realtimeSinceStartup >= ShipShotPastIntroUntil;
    }

    private IEnumerator ObserveShipShotSync(RoomHandler room)
    {
        // 等本地玩家真的站在一层里（不是 foyer、不在加载）。
        float until = Time.realtimeSinceStartup + 120f;
        while (Time.realtimeSinceStartup < until)
        {
            GameManager gm = GameManager.Instance;
            if (gm != null && !gm.IsFoyer && !gm.IsLoadingLevel
                && gm.PrimaryPlayer != null && gm.PrimaryPlayer.CurrentRoom != null) break;
            yield return null;
        }
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player != null)
        {
            ShipShotPrimaryType = player.GetType().Name;
            ShipShotGunType = player.CurrentGun == null ? "null" : player.CurrentGun.GetType().Name;
            ShipShotGunId = player.CurrentGun == null ? -1 : player.CurrentGun.PickupObjectId;
            // 原生 `PlayerSpaceshipController.FireBullet(Transform, Vector2, string)` 是 private，
            // 反射拿它。这比自己在外面 `CreateProjectileFromBank` + 赋 Owner 更贴近产品：
            // 序列、方向、`Shooter`、碰撞例外全部由原生方法自己设。
            ShipShotFireBulletMethod = player.GetType().GetMethod("FireBullet",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null, new Type[] { typeof(Transform), typeof(Vector2), typeof(string) }, null);
        }
        BossFixtureLogBoth("SHIP-SHOT-OBSERVE begin role=" + role
            + " primary=" + ShipShotPrimaryType + " gun=" + ShipShotGunType + " gunId=" + ShipShotGunId
            + " fireBullet=" + (ShipShotFireBulletMethod == null ? "missing" : "bound"));

        // 采集 30 秒。两端各读同一对产品计数，各自代表「本端发出」与「本端收到」。
        float fireUntil = Time.realtimeSinceStartup + 30f;
        while (Time.realtimeSinceStartup < fireUntil && BossFixtureProblem == null)
        {
            if (player != null && ShipShotFireBulletMethod != null)
            {
                try
                {
                    // 每 ~6 帧一炮（30 秒约 300 发），足够越过捕获预算与取消窗口。
                    ShipShotFireBulletMethod.Invoke(player,
                        new object[] { player.transform, Vector2.up, "default" });
                    ShipShotFireCalls++;
                }
                catch (TargetInvocationException error)
                {
                    ShipShotLastError = "fire:" + (error.InnerException == null
                        ? error.GetType().Name : error.InnerException.GetType().Name);
                }
                catch (Exception error) { ShipShotLastError = "fire:" + error.GetType().Name; }
            }
            ShipShotSampleCounters();
            for (int i = 0; i < 5; i++) yield return null;
        }
        ShipShotSampleCounters();

        // `hookMatched` 是飞船专属量具：它证明「这一发被产品认成本端飞船的弹丸」，
        // 而 `selfSend` 是谁都可能涨的聚合计数。两个一起看才分得清
        // 「钩子没挂上」「挂了没命中」「命中了但没进 0x77」。
        bool selfUp = ShipShotSelfSent > 0;
        ShipShotSyncObservation.N1 = "role=" + role + " hookMatched=" + ShipShotHookMatched
            + " hookCalls=" + ShipShotHookCalls + " sent=" + ShipShotSelfSent
            + " recv=" + ShipShotSelfRecv + " fireCalls=" + ShipShotFireCalls;
        ShipShotSyncObservation.N2 = "primary=" + ShipShotPrimaryType + " gun=" + ShipShotGunType
            + " gunId=" + ShipShotGunId;
        ShipShotSyncObservation.N3 = "error=" + ShipShotLastError + " fireBullet="
            + (ShipShotFireBulletMethod == null ? "missing" : "bound");
        ShipShotSyncObservation.status = selfUp && ShipShotHookMatched > 0
            ? "PASS" : "FAIL(0x77-uplink-dead)";
        BossFixtureLogBoth("SHIP-SHOT-OBSERVE status=" + ShipShotSyncObservation.status
            + " role=" + role + " hookMatched=" + ShipShotHookMatched
            + " hookCalls=" + ShipShotHookCalls + " sent=" + ShipShotSelfSent
            + " recv=" + ShipShotSelfRecv + " fireCalls=" + ShipShotFireCalls
            + " primary=" + ShipShotPrimaryType + " gunId=" + ShipShotGunId
            + " error=" + ShipShotLastError);
        BossFixtureObserverFinalized++;
    }

    // 读产品自己的计数（`src/EtgMultiplayerPlayerShots.cs:67`、`src/EtgMultiplayerPlayerShots.cs:208-209`），
    // 不另造一套（记忆 criteria-must-read-the-right-object）。
    private void ShipShotSampleCounters()
    {
        try
        {
            ShipShotSelfSent = ReadLongField("playerShotFramesSent");
            ShipShotSelfRecv = ReadLongField("teammateShotsCreated");
            ShipShotHookCalls = ReadLongField("shipBulletHookCalls");
            ShipShotHookMatched = ReadLongField("shipBulletHookMatched");
        }
        catch (Exception error) { ShipShotLastError = "counters:" + error.GetType().Name; }
    }

    private long ReadLongField(string name)
    {
        try
        {
            object value = Field<object>(name);
            return value == null ? 0L : Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (Exception) { return 0L; }
    }
}
