// #619 最小夹具：只测「客机飞船弹丸有没有进 0x77」，不跑 boss 战。
// C# 5 only（runner 用 -langversion:5）。
//
// 为什么要单独一扇窗：完整 Past 夹具要等 boss 出场 + 打完 5200 血才能读出
// 「客机有没有发出射击包」，一轮 10 分钟以上，且中途任何窗口扰动都白跑。
// 这里进 fs_pilot 后直接把客机放到安全位置、按住开火，30 秒读四向计数就够判定。
//
// 判据（四条一起报，缺一条不算通过）：
//   A send / B recv / B send / A recv
// 只看「主机发的能到客机」会把「客机上行不通」判成健康（w63/w67 的教训）。
using System;
using System.Collections;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation ShipShotSyncObservation =
        new BossPresentationFixtureObservation();

    // 读数：三样都要，缺一样就不能判。
    private int ShipShotClientSend;       // B 端自己发出的射击包条数
    private int ShipShotHostRecv;         // A 端收到的队友射击
    private int ShipShotHostSend;         // A 端自己发出的
    private int ShipShotClientRecv;       // B 端收到的
    private int ShipShotFireFrames;       // 客机按住开火的帧数
    private string ShipShotPrimaryType = "-";
    private string ShipShotGunType = "-";
    private int ShipShotGunId = -1;
    private string ShipShotLastError = "-";

    // 名字必须是 `RegisterBossFixtureObserver`：`BossFixtureRequireRegistration`
    // （tests/RealPlayBossPresentationFixture.cs:130-136）按这个名字反射查找，
    // 而每个驱动都是单独编译的，所以只有本文件里的这个定义会被找到。
    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "ship-shot-sync", issue = 619,
            bossGuid = "b98b10fca77d469e80fb45f3c5badec5",
            targetFloor = 0, routeKind = "past-scene", scene = "fs_pilot",
            expectedRoom = "fs_pilot",
            observationSeconds = 40f,
            killBudgetSeconds = 40f
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveShipShotSync(room); },
        ShipShotSyncObservation);
    }

    private IEnumerator ObserveShipShotSync(RoomHandler room)
    {
        // 等场景真的加载完：用 `PastScene` 夹具自己的就绪探针，不依赖 Pilot 驱动里的句柄。
        float until = Time.realtimeSinceStartup + 120f;
        while (Time.realtimeSinceStartup < until && !BossFixturePastSceneReadyProbed())
            yield return null;
        BossFixtureLogBoth("SHIP-SHOT-OBSERVE scene-ready role=" + role
            + " ready=" + (BossFixturePastSceneReadyProbed() ? 1 : 0));

        // 客机：按住开火，逐帧记录。主机：只读，不主动开火（它那条路已证明是通的）。
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player != null)
        {
            ShipShotPrimaryType = player.GetType().Name;
            ShipShotGunType = player.CurrentGun == null ? "null" : player.CurrentGun.GetType().Name;
            ShipShotGunId = player.CurrentGun == null ? -1 : player.CurrentGun.PickupObjectId;
        }
        BossFixtureLogBoth("SHIP-SHOT-OBSERVE primary=" + ShipShotPrimaryType
            + " gun=" + ShipShotGunType + " gunId=" + ShipShotGunId + " role=" + role);

        float fireUntil = Time.realtimeSinceStartup + 30f;
        while (Time.realtimeSinceStartup < fireUntil && BossFixtureProblem == null)
        {
            if (role == "B" && player != null)
            {
                try
                {
                    // 直接置原生开火位：这条夹具只关心「弹丸生成后有没有进 0x77」，
                    // 不关心输入合法性；输入模拟在完整夹具里另有覆盖。
                    player.forceFire = true;
                    player.forceFireDown = true;
                    ShipShotFireFrames++;
                }
                catch (Exception error) { ShipShotLastError = "fire:" + error.GetType().Name; }
            }
            ShipShotSampleCounters();
            yield return null;
        }
        if (role == "B" && player != null)
        {
            try { player.forceFire = false; player.forceFireDown = false; }
            catch (Exception) { }
        }
        ShipShotSampleCounters();

        // 通过判据：客户机必须在窗口内真的发出过射击包，且主机收到了。
        bool clientUplink = ShipShotClientSend > 0 && ShipShotHostRecv > 0;
        ShipShotSyncObservation.N1 = "clientSend=" + ShipShotClientSend + " hostRecv=" + ShipShotHostRecv
            + " fireFrames=" + ShipShotFireFrames;
        ShipShotSyncObservation.N2 = "hostSend=" + ShipShotHostSend + " clientRecv=" + ShipShotClientRecv;
        ShipShotSyncObservation.N3 = "primary=" + ShipShotPrimaryType + " gun=" + ShipShotGunType
            + " gunId=" + ShipShotGunId;
        ShipShotSyncObservation.N4 = "error=" + ShipShotLastError;
        ShipShotSyncObservation.status = clientUplink ? "PASS" : "FAIL(client-0x77-uplink-dead)";
        BossFixtureLogBoth("SHIP-SHOT-OBSERVE status=" + ShipShotSyncObservation.status
            + " clientSend=" + ShipShotClientSend + " hostRecv=" + ShipShotHostRecv
            + " hostSend=" + ShipShotHostSend + " clientRecv=" + ShipShotClientRecv
            + " fireFrames=" + ShipShotFireFrames
            + " primary=" + ShipShotPrimaryType + " gunId=" + ShipShotGunId);
        BossFixtureObserverFinalized++;
    }

    // 从产品自己的计数字段读四向，避免夹具自己造一套（记忆 criteria-must-read-the-right-object）。
    // 字段名逐一核对过 `src/EtgMultiplayerPlayerShots.cs`：
    //   `playerShotFramesSent`（:73）本端发出去的玩家射击帧数
    //   `teammateShotsCreated`（:67）本端建出来的队友射击数（= 收到的）
    private void ShipShotSampleCounters()
    {
        try
        {
            if (role == "B")
            {
                ShipShotClientSend = (int)ReadLongField("playerShotFramesSent");
                ShipShotClientRecv = (int)ReadLongField("teammateShotsCreated");
            }
            else
            {
                ShipShotHostSend = (int)ReadLongField("playerShotFramesSent");
                ShipShotHostRecv = (int)ReadLongField("teammateShotsCreated");
            }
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
