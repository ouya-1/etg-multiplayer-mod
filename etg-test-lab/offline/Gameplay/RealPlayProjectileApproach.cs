// etg-test-lab/offline/Gameplay/RealPlayProjectileApproach.cs
// #302 定向构造「弹幕逼近」场景（tests-only，默认关闭 ETGM_PROJECTILE_APPROACH=1）。
// 缺省（#302 旧行为，未设置任何下面列出的 env 时逐字节不变）：
//   每 2s 生成 24 发敌方子弹：玩家中心半径 200px 均匀分布（±20px 侧偏），1s 内到达玩家；
//   同窗对照 30s off / 30s on ×4 轮 = 240s。只读玩家/敌人状态，不改玩法；不新建集合。
// #308 参数化（只在显式 env 时改变缺省）：
//   ETGM_PROJECTILE_APPROACH_BULLETS          默认 24，范围 1..128（每波弹数）
//   ETGM_PROJECTILE_APPROACH_RADIUS_PX        默认 200，范围 4..400（生成环半径 px）
//   ETGM_PROJECTILE_APPROACH_SPAWN_SECONDS    默认 2，范围 0.25..10（波间隔 s）
//   ETGM_PROJECTILE_APPROACH_ALT_SECONDS      默认 0（0=旧 60s 周期 30s on/30s off ×4 轮）；
//                                             >0=每 N 秒 on/off 交替（周期 2N）
//   ETGM_PROJECTILE_APPROACH_SECONDS          默认 240（旧行为）；0=不设上限，直到探针关闭
//   ETGM_PROJECTILE_APPROACH_TRAVEL_SECONDS   默认 1（旧行为）；0.1..5（名义到达时间 s）
//   ETGM_PROJECTILE_APPROACH_NEAR_RADIUS_PX   默认 0（=关闭，旧行为不变）；>0 且 ALT_SECONDS>0 时
//                                             on 段半径按 on 段序号交替：第 1 个 on 段=RADIUS_PX，
//                                             第 2 个=NEAR_RADIUS_PX，第 3 个再回 RADIUS_PX……
//                                             （on 段序号 = floor(elapsed/(2*ALT))，段内半径恒定）
//   解析失败/越界回缺省并计数，见首次 tick 的 APPROACH-CONFIG 行 fallbacks=。
// 近距半径段仍按 SPAWN_SECONDS 每波生成 BULLETS 发；不改玩家位置、不改伤害。
// 血量保护复用现有 RequestFixtureHealth()（上限固定 100、掉血不补，teardown 恢复）。
using System;
using System.Globalization;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly bool ApproachMode = Environment.GetEnvironmentVariable("ETGM_PROJECTILE_APPROACH") == "1";
    // #308 env 参数：静态初始化时读一次；缺省值 = #302 原常量，旧启动行为不变。
    // fallbacks 必须先于下列字段声明（静态字段初始化按文本顺序执行）。
    private static int approachConfigFallbacks;
    private static readonly int ApproachBulletsPerWave = ApproachEnvInt("ETGM_PROJECTILE_APPROACH_BULLETS", 24, 1, 128);
    private static readonly float ApproachRadiusPx = ApproachEnvFloat("ETGM_PROJECTILE_APPROACH_RADIUS_PX", 200f, 4f, 400f);
    private static readonly float ApproachSpawnSeconds = ApproachEnvFloat("ETGM_PROJECTILE_APPROACH_SPAWN_SECONDS", 2f, 0.25f, 10f);
    private static readonly float ApproachAltSeconds = ApproachEnvFloat("ETGM_PROJECTILE_APPROACH_ALT_SECONDS", 0f, 0f, 3600f);
    private static readonly float ApproachTotalSeconds = ApproachEnvFloat("ETGM_PROJECTILE_APPROACH_SECONDS", ApproachCycleSeconds * ApproachCycles, 0f, 86400f);
    private static readonly float ApproachNearRadiusPx = ApproachEnvFloat("ETGM_PROJECTILE_APPROACH_NEAR_RADIUS_PX", 0f, 0f, 400f);
    private bool approachConfigLogged;
    private float approachStartedAt = -1f;
    private float approachNextSpawn = -1f;
    private int approachWave;
    private int approachSpawnedTotal;
    private int approachDeferredTotal;
    private int approachSpawnExceptions;
    // 静态：PhaseTraceApproachPickEnemy 是静态方法（只读选择器），计数按进程累计。
    private static int approachSkippedBanks;
    private string approachLastDeferReason = "";
    private float approachLastDeferLogAt = -1f;

    // 场景时间表（ALT=0 缺省）：0-30s off，30-60s on，循环 4 次（240s）。
    private const float ApproachCycleSeconds = 60f;
    private const float ApproachOnSeconds = 30f;
    private const int ApproachCycles = 4;
    private const float ApproachLateralPx = 20f;
    // #308：缺省 1s 不变；更短的 travel 让每波更快离场，0 弹桶才有帧可测。
    private const float ApproachTravelDefaultSeconds = 1f;
    private static readonly float ApproachTravelSeconds = ApproachEnvFloat("ETGM_PROJECTILE_APPROACH_TRAVEL_SECONDS", ApproachTravelDefaultSeconds, 0.1f, 5f);

    private static int ApproachEnvInt(string name, int fallback, int min, int max)
    {
        string raw = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrEmpty(raw)) return fallback;
        int value;
        if (!int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
            || value < min || value > max)
        {
            approachConfigFallbacks++;
            return fallback;
        }
        return value;
    }

    private static float ApproachEnvFloat(string name, float fallback, float min, float max)
    {
        string raw = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrEmpty(raw)) return fallback;
        float value;
        if (!float.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            || float.IsNaN(value) || float.IsInfinity(value) || value < min || value > max)
        {
            approachConfigFallbacks++;
            return fallback;
        }
        return value;
    }

    // 本波生成环半径：缺省恒为 RADIUS_PX；只有 NEAR>0 且 ALT>0 时按 on 段序号交替。
    // on 段序号 = floor(elapsed/(2*ALT))，在一个 on 段内恒定，故段内半径恒定。
    private static float ApproachRadiusForElapsed(float elapsed)
    {
        if (ApproachNearRadiusPx <= 0f || ApproachAltSeconds <= 0f) return ApproachRadiusPx;
        float period = ApproachAltSeconds * 2f;
        int onSegment = (int)Math.Floor(elapsed / period);
        return (onSegment % 2 == 0) ? ApproachRadiusPx : ApproachNearRadiusPx;
    }

    private void PhaseTraceApproachTick(float now)
    {
        if (!ApproachMode)
        {
            RealPlayFramePhase.MarkScenarioFrame(0, 0);
            return;
        }
        if (approachStartedAt < 0f)
        {
            approachStartedAt = now;
            approachNextSpawn = now;
        }
        if (!approachConfigLogged)
        {
            approachConfigLogged = true;
            Log("APPROACH-CONFIG bullets=" + ApproachBulletsPerWave.ToString(CultureInfo.InvariantCulture)
                + " radiusPx=" + ApproachRadiusPx.ToString("F0", CultureInfo.InvariantCulture)
                + " spawnSeconds=" + ApproachSpawnSeconds.ToString("F2", CultureInfo.InvariantCulture)
                + " altSeconds=" + ApproachAltSeconds.ToString("F1", CultureInfo.InvariantCulture)
                + " totalSeconds=" + ApproachTotalSeconds.ToString("F0", CultureInfo.InvariantCulture)
                + " travelSeconds=" + ApproachTravelSeconds.ToString("F2", CultureInfo.InvariantCulture)
                + " nearRadiusPx=" + ApproachNearRadiusPx.ToString("F0", CultureInfo.InvariantCulture)
                + " fallbacks=" + approachConfigFallbacks.ToString(CultureInfo.InvariantCulture));
        }
        float elapsed = now - approachStartedAt;
        bool active = false;
        if (ApproachTotalSeconds <= 0f || elapsed < ApproachTotalSeconds)
        {
            if (ApproachAltSeconds > 0f)
            {
                active = (elapsed % (ApproachAltSeconds * 2f)) >= ApproachAltSeconds;
            }
            else
            {
                float phase = elapsed % ApproachCycleSeconds;
                active = phase >= ApproachOnSeconds;
            }
        }
        if (active && approachNextSpawn >= 0f && now >= approachNextSpawn)
        {
            bool spawned = PhaseTraceApproachSpawnWave(ApproachRadiusForElapsed(elapsed));
            if (spawned)
            {
                approachWave++;
                approachNextSpawn += ApproachSpawnSeconds;
                if (approachNextSpawn <= now) approachNextSpawn = now + ApproachSpawnSeconds;
            }
            else
            {
                approachDeferredTotal++;
                approachNextSpawn = now + ApproachSpawnSeconds;
                if (approachLastDeferLogAt < 0f || now - approachLastDeferLogAt >= 2f)
                {
                    approachLastDeferLogAt = now;
                    Log("APPROACH-DEFERRED reason=" + approachLastDeferReason
                        + " elapsed=" + elapsed.ToString("F1", CultureInfo.InvariantCulture)
                        + " deferredTotal=" + approachDeferredTotal.ToString(CultureInfo.InvariantCulture));
                }
            }
        }
        RealPlayFramePhase.MarkScenarioFrame(active ? 1 : 0, approachWave);
    }

    private bool PhaseTraceApproachSpawnWave(float radiusPx)
    {
        approachLastDeferReason = "";
        if (!GameManager.HasInstance)
        {
            approachLastDeferReason = "no-game-manager";
            return false;
        }
        GameManager manager = GameManager.Instance;
        PlayerController player = manager.PrimaryPlayer;
        if (player == null || player.specRigidbody == null)
        {
            approachLastDeferReason = "no-local-player";
            return false;
        }
        AIActor enemy = PhaseTraceApproachPickEnemy();
        if (enemy == null)
        {
            approachLastDeferReason = "no-live-enemy";
            return false;
        }
        AIBulletBank bank = enemy.bulletBank;
        if (bank == null || bank.Bullets == null || bank.Bullets.Count == 0)
        {
            approachLastDeferReason = "no-enemy-bullet-bank";
            return false;
        }
        string bulletName;
        try { bulletName = bank.Bullets[0].Name; }
        catch (Exception) { approachLastDeferReason = "bank-stale"; return false; }
        Vector2 center = player.specRigidbody.UnitCenter;
        float radiusUnits = PhysicsEngine.PixelToUnit((int)radiusPx);
        float lateralUnits = PhysicsEngine.PixelToUnit((int)ApproachLateralPx);
        float speed = radiusUnits / ApproachTravelSeconds;
        int spawned = 0;
        for (int i = 0; i < ApproachBulletsPerWave; i++)
        {
            // #308：噪声测量窗里 72 发/波、数百波，Unity 偶发在 bank/prefab 已被销毁的过渡帧
            // 抛 NRE（decompiled/AIBulletBank.cs:319-328）。测试夹具必须容错：计入
            // approachSpawnExceptions 并跳过这一发，不让一次瞬态异常把整窗判死。
            try
            {
                float angleDeg = i * (360f / ApproachBulletsPerWave);
                float angleRad = angleDeg * Mathf.Deg2Rad;
                Vector2 outward = new Vector2(Mathf.Cos(angleRad), Mathf.Sin(angleRad));
                Vector2 perpendicular = new Vector2(-outward.y, outward.x);
                float lateral = (i % 2 == 0) ? lateralUnits : -lateralUnits;
                Vector2 spawn = center + outward * radiusUnits + perpendicular * lateral;
                Vector2 toward = center - spawn;
                float direction = BraveMathCollege.Atan2Degrees(toward);
                GameObject go = bank.CreateProjectileFromBank(spawn, direction, bulletName, null, true, true, false);
                if (go == null) continue;
                Projectile projectile = go.GetComponent<Projectile>();
                if (projectile == null) continue;
                projectile.SetOwnerSafe(enemy, enemy.GetActorName());
                projectile.Speed = speed;
                spawned++;
            }
            catch (Exception)
            {
                approachSpawnExceptions++;
                continue;
            }
        }
        if (spawned <= 0)
        {
            approachLastDeferReason = approachSpawnExceptions > 0 ? "spawn-exception" : "spawn-failed";
            return false;
        }
        approachSpawnedTotal += spawned;
        if (approachWave % 5 == 0)
        {
            Log("APPROACH-WAVE tick=" + (approachWave + 1).ToString(CultureInfo.InvariantCulture)
                + " spawned=" + spawned.ToString(CultureInfo.InvariantCulture)
                + " spawnedTotal=" + approachSpawnedTotal.ToString(CultureInfo.InvariantCulture));
        }
        return true;
    }

    private static AIActor PhaseTraceApproachPickEnemy()
    {
        System.Collections.Generic.List<AIActor> enemies = StaticReferenceManager.AllEnemies;
        if (enemies == null) return null;
        for (int i = 0; i < enemies.Count; i++)
        {
            AIActor candidate = enemies[i];
            if (candidate == null || candidate.gameObject == null || !candidate.gameObject.activeInHierarchy) continue;
            if (candidate.healthHaver == null || !candidate.healthHaver.IsAlive) continue;
            AIBulletBank bank = candidate.bulletBank;
            if (bank == null || bank.Bullets == null || bank.Bullets.Count == 0) continue;
            AIBulletBank.Entry entry = bank.Bullets[0];
            // 只挑“第一发有实体 prefab”的 bank：prefab 为 null 时原方法会回退到 aiShooter 的
            // 当前枪弹，而夹具没有开火上下文 ⇒ 会在 CreateProjectileFromBank 内 NRE。
            if (entry == null || entry.BulletObject == null)
            {
                approachSkippedBanks++;
                continue;
            }
            return candidate;
        }
        return null;
    }

    private void PhaseTraceApproachClose()
    {
        if (!ApproachMode) return;
        Log("APPROACH-SUMMARY waves=" + approachWave.ToString(CultureInfo.InvariantCulture)
            + " spawnedTotal=" + approachSpawnedTotal.ToString(CultureInfo.InvariantCulture)
            + " deferredWaves=" + approachDeferredTotal.ToString(CultureInfo.InvariantCulture)
            + " spawnExceptions=" + approachSpawnExceptions.ToString(CultureInfo.InvariantCulture)
            + " skippedBanks=" + approachSkippedBanks.ToString(CultureInfo.InvariantCulture));
    }
}