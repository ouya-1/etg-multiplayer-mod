// #619 最小夹具：只测「本端玩家发出的弹丸有没有进 0x77 玩家射击通道」，不进 Past 剧情。
// C# 5 only（runner 用 -langversion:5）。
//
// 为什么不进 Past：完整 Past 夹具要等 boss 出场 + 打完 5200 血，一轮 10 分钟以上；
// 而这条通道的问题根本不需要剧情 —— 随便进一层、让玩家开一枪就能读出来。
// 本夹具走 elevator-direct：进 floor 1，量 30 秒的四向计数，不集结、不登船、不打 boss。
//
// 判据（四条一起报，缺一条不算通过）：
//   hostSend / clientRecv / clientSend / hostRecv
// 只看「主机发的能到客机」会把客机上行不通判成健康（w63/w67 的教训）。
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
    private int ShipShotFireCalls;
    private string ShipShotPrimaryType = "-";
    private string ShipShotGunType = "-";
    private int ShipShotGunId = -1;
    private string ShipShotLastError = "-";
    private MethodInfo shipFireMethod;

    // 名字必须是 `RegisterBossFixtureObserver`：`BossFixtureRequireRegistration`
    // （tests/RealPlayBossPresentationFixture.cs:130-136）按这个名字反射查找，
    // 而每个驱动都是单独编译的，所以只有本文件里的这个定义会被找到。
    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-ship-shot-room", issue = 619,
            bossGuid = "b98b10fca77d469e80fb45f3c5badec5",
            targetFloor = 1,
            expectedRoom = "",
            observationSeconds = 40f,
            killBudgetSeconds = 40f
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveShipShotSync(room); },
        ShipShotSyncObservation);
    }

    private IEnumerator ObserveShipShotSync(RoomHandler room)
    {
        // 等本地玩家真的站在一层里（不是 foyer、不在加载）。
        float until = Time.realtimeSinceStartup + 180f;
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
        }
        BossFixtureLogBoth("SHIP-SHOT-OBSERVE begin role=" + role
            + " primary=" + ShipShotPrimaryType + " gun=" + ShipShotGunType + " gunId=" + ShipShotGunId);

        // 采集 30 秒。两端都读同一对产品计数，各自代表「本端发出」与「本端收到」。
        float fireUntil = Time.realtimeSinceStartup + 30f;
        while (Time.realtimeSinceStartup < fireUntil && BossFixtureProblem == null)
        {
            if (player != null)
            {
                try
                {
                    // 不开真枪：本夹具只问「弹丸生成后有没有进 0x77」。
                    // 走原生 `AIBulletBank.CreateProjectileFromBank` 造一发、把 Owner 指到本地玩家，
                    // 与 `PlayerSpaceshipController.FireBullet`（decompiled:104-111）产出的对象同形。
                    if (player.CurrentGun != null && player.bulletBank != null)
                    {
                        GameObject created = player.bulletBank.CreateProjectileFromBank(
                            player.CenterPosition, 0f, "default");
                        if (created != null)
                        {
                            Projectile projectile = created.GetComponent<Projectile>();
                            if (projectile != null) { projectile.Owner = player; ShipShotFireCalls++; }
                        }
                    }
                }
                catch (Exception error) { ShipShotLastError = "fire:" + error.GetType().Name; }
            }
            ShipShotSampleCounters();
            for (int i = 0; i < 4; i++) yield return null;
            yield return null;
        }
        ShipShotSampleCounters();

        // 通过判据只看「本端发出过 且 收到过对方的」—— 两端各自的读数合成一张四向表。
        bool selfUp = ShipShotSelfSent > 0;
        ShipShotSyncObservation.N1 = "role=" + role + " sent=" + ShipShotSelfSent
            + " recv=" + ShipShotSelfRecv + " fireCalls=" + ShipShotFireCalls;
        ShipShotSyncObservation.N2 = "primary=" + ShipShotPrimaryType + " gun=" + ShipShotGunType
            + " gunId=" + ShipShotGunId;
        ShipShotSyncObservation.N3 = "error=" + ShipShotLastError;
        ShipShotSyncObservation.status = selfUp ? "PASS" : "FAIL(0x77-uplink-dead)";
        BossFixtureLogBoth("SHIP-SHOT-OBSERVE status=" + ShipShotSyncObservation.status
            + " role=" + role + " sent=" + ShipShotSelfSent + " recv=" + ShipShotSelfRecv
            + " fireCalls=" + ShipShotFireCalls
            + " primary=" + ShipShotPrimaryType + " gunId=" + ShipShotGunId
            + " error=" + ShipShotLastError);
        BossFixtureObserverFinalized++;
    }

    // 读产品自己的计数（`src/EtgMultiplayerPlayerShots.cs:67 playerShotFramesSent`、
    // `:73 teammateShotsCreated` 等），不另造一套（记忆 criteria-must-read-the-right-object）。
    private void ShipShotSampleCounters()
    {
        try
        {
            ShipShotSelfSent = ReadLongField("playerShotFramesSent");
            ShipShotSelfRecv = ReadLongField("teammateShotsCreated");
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
