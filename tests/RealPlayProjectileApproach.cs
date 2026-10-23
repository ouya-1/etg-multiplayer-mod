// tests/RealPlayProjectileApproach.cs
// #302 定向构造「弹幕逼近」场景（tests-only，默认关闭 ETGM_PROJECTILE_APPROACH=1）。
// 每 2s 生成 24 发敌方子弹：玩家中心半径 200px 均匀分布（±20px 侧偏），1s 内到达玩家；
// 同窗对照 30s off / 30s on ×4 轮 = 240s。只读玩家/敌人状态，不改玩法；不新建集合。
// 血量保护复用现有 RequestFixtureHealth()（ETGM_FIXTURE_HEALTH 默认 1000，teardown 恢复）。
using System;
using System.Globalization;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private static readonly bool ApproachMode = Environment.GetEnvironmentVariable("ETGM_PROJECTILE_APPROACH") == "1";
    private float approachStartedAt = -1f;
    private float approachNextSpawn = -1f;
    private int approachWave;
    private int approachSpawnedTotal;
    private int approachDeferredTotal;
    private string approachLastDeferReason = "";
    private float approachLastDeferLogAt = -1f;

    // 场景时间表：0-30s off，30-60s on，循环 4 次（240s）。
    private const float ApproachCycleSeconds = 60f;
    private const float ApproachOnSeconds = 30f;
    private const int ApproachCycles = 4;
    private const int ApproachBulletsPerWave = 24;
    private const float ApproachSpawnSeconds = 2f;
    private const float ApproachRadiusPx = 200f;
    private const float ApproachLateralPx = 20f;
    private const float ApproachTravelSeconds = 1f;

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
        float elapsed = now - approachStartedAt;
        bool active = false;
        if (elapsed < ApproachCycleSeconds * ApproachCycles)
        {
            float phase = elapsed % ApproachCycleSeconds;
            active = phase >= ApproachOnSeconds;
        }
        if (active && approachNextSpawn >= 0f && now >= approachNextSpawn)
        {
            bool spawned = PhaseTraceApproachSpawnWave();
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

    private bool PhaseTraceApproachSpawnWave()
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
        string bulletName = bank.Bullets[0].Name;
        Vector2 center = player.specRigidbody.UnitCenter;
        float radiusUnits = PhysicsEngine.PixelToUnit((int)ApproachRadiusPx);
        float lateralUnits = PhysicsEngine.PixelToUnit((int)ApproachLateralPx);
        float speed = radiusUnits / ApproachTravelSeconds;
        int spawned = 0;
        for (int i = 0; i < ApproachBulletsPerWave; i++)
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
        if (spawned <= 0)
        {
            approachLastDeferReason = "spawn-failed";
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
            if (candidate.bulletBank == null) continue;
            return candidate;
        }
        return null;
    }

    private void PhaseTraceApproachClose()
    {
        if (!ApproachMode) return;
        Log("APPROACH-SUMMARY waves=" + approachWave.ToString(CultureInfo.InvariantCulture)
            + " spawnedTotal=" + approachSpawnedTotal.ToString(CultureInfo.InvariantCulture)
            + " deferredWaves=" + approachDeferredTotal.ToString(CultureInfo.InvariantCulture));
    }
}
