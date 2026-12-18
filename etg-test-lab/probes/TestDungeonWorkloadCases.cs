using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Dungeonator;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private IEnumerator RunWorkloadCase()
    {
        string path = Argument(Environment.GetCommandLineArgs(), "-etgm-workload-manifest");
        if (string.IsNullOrEmpty(path)) path = Path.Combine(TestDungeonAssets.DirectoryPath, "workload.json");
        R1WorkloadPlan w = TestDungeonAssets.ReadJson<R1WorkloadPlan>(File.ReadAllText(path));
        if (w == null) throw new InvalidDataException("Missing R1 workload");
        w.Validate();
        double required;
        if (!double.TryParse(Argument(Environment.GetCommandLineArgs(), "-etgm-effective-combat-seconds"),
            NumberStyles.Float, CultureInfo.InvariantCulture, out required) || required <= 0) required = w.effectiveCombatSeconds;
        if (required > w.durationSeconds) throw new InvalidDataException("Effective combat requirement exceeds window");
        RoomHandler room = ScenarioOracle.Room("T09");
        List<AIActor> resident = new List<AIActor>(), churn = new List<AIActor>();
        Gun gun = AddOwnedGun(w.playerGunId);
        if (role == "A")
        {
            for (int i = 0; i < w.residentEnemies; i++) resident.Add(SpawnOwnedEnemy("T09", "ring" + i, 0));
            for (int i = 0; i < w.churnEnemies; i++) churn.Add(SpawnOwnedEnemy("T09", i == 0 ? "churnA" : "churnB", 0));
        }
        yield return CoordinatedStage(currentCaseId, "T09", "workload-ready", delegate { return true; }, 12f, false);
        yield return YieldUnscaled(1f);
        nativeActionKey = currentCaseKey + "/workload";
        float start = Time.realtimeSinceStartup, previous = start, nextChurn = start + w.churnIntervalSeconds;
        float nextShot = start, nextBank = start, nextSample = start;
        double effective = 0, empty = 0, maxFrameMs = 0;
        int frames = 0, deaths = 0, replacements = 0;
        List<string> samples = new List<string> { "elapsed\troomEnemies\troomProjectiles\teffectiveSeconds\temptySeconds\tframeMs\tfixtureCpuMs" };
        while (Time.realtimeSinceStartup - start < w.durationSeconds)
        {
            float now = Time.realtimeSinceStartup;
            double elapsed = now - previous; previous = now;
            if (!GameManager.Instance.IsLoadingLevel)
            {
                maxFrameMs = Math.Max(maxFrameMs, elapsed * 1000);
                int enemies = ScenarioOracle.Enemies(room).Count;
                int bullets = 0;
                foreach (Projectile p in StaticReferenceManager.AllProjectiles)
                    if (p != null && room.area.Contains(((Vector2)p.transform.position).ToIntVector2(VectorConversions.Floor)))
                        bullets++;
                if (enemies >= w.residentEnemies && bullets > 0) effective += elapsed; else empty += elapsed;
                if (now >= nextSample)
                {
                    samples.Add((now - start).ToString("F3", CultureInfo.InvariantCulture) + "\t" + enemies + "\t" + bullets
                        + "\t" + effective.ToString("F3", CultureInfo.InvariantCulture) + "\t" + empty.ToString("F3", CultureInfo.InvariantCulture)
                        + "\t" + (elapsed * 1000).ToString("F3", CultureInfo.InvariantCulture) + "\t"
                        + fixtureCpuMilliseconds.ToString("F3", CultureInfo.InvariantCulture));
                    nextSample = now + 0.5f;
                }
                frames++;
            }
            if (now >= nextShot)
            {
                AimNativeGun(ScenarioOracle.Player(), gun, ExactAnchor("T09", role == "A" || role == "B" ? "churnA" : "churnB"));
                gun.Attack();
                nextShot = now + 0.25f;
            }
            if (role == "A" && now >= nextBank)
            {
                for (int i = 0; i < resident.Count; i++)
                {
                    AIActor actor = resident[i];
                    if (actor == null || actor.healthHaver.IsDead)
                    { resident[i] = SpawnOwnedEnemy("T09", "ring" + i, 0); replacements++; continue; }
                    for (int j = 0; j < w.bankBurst; j++)
                    {
                        GameObject obj = actor.bulletBank.CreateProjectileFromBank(actor.CenterPosition, 45f + 20f * j, "default", null, true);
                        OwnCaseObject(obj);
                    }
                }
                nextBank = now + 1f;
            }
            if (role == "A" && now >= nextChurn)
            {
                for (int i = 0; i < churn.Count; i++)
                {
                    AIActor actor = churn[i];
                    if (actor != null && !actor.healthHaver.IsDead)
                        actor.healthHaver.ApplyDamage(9999f, Vector2.zero, "r1-churn",
                            CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
                    deaths++;
                    churn[i] = SpawnOwnedEnemy("T09", i == 0 ? "churnA" : "churnB", 0);
                    replacements++;
                }
                nextChurn = now + w.churnIntervalSeconds;
            }
            SampleNativeShots();
            yield return null;
        }
        gun.CeaseAttack(false, null);
        WriteOnce(Path.Combine(directory, currentCaseId + "-" + caseOrdinal + "-workload.tsv"), string.Join("\n", samples.ToArray()));
        CheckProduct(effective >= required, "actual nonempty native combat seconds " + effective.ToString("F2") + " >= " + required);
        CheckProduct(maxFrameMs <= 500, "all non-loading frames <=500ms, actual=" + maxFrameMs.ToString("F2"));
        if (role == "A") Check(deaths > 0 && replacements >= deaths, "workload used native death/replacement, not an immortal population");
        observations.Observe(currentCaseKey, "workload", role, "frames=" + frames + " effective=" + effective
            + " empty=" + empty + " maxMs=" + maxFrameMs + " nativeDeaths=" + deaths + " replacements=" + replacements,
            Time.realtimeSinceStartup);
        nativeActionKey = null;
    }
}
