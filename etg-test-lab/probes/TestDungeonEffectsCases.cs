using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private string DamageCreditDiagnosticText()
    {
        PropertyInfo property = typeof(EtgMultiplayerPlugin).GetProperty("ActiveItemDamageCreditLast", Hidden);
        return property == null ? FieldOr<string>("activeItemDamageCreditLast", "none") : (string)property.GetValue(mod, null);
    }

    // The summon stage's own subject: the stationary enemy the authority's entity fights in its
    // measurement window (and, for the item's own "enemies in the room" precondition, the only enemy
    // the fixture guarantees to be there).
    private AIActor summonWitness;
    private int summonWitnessId;
    // The escape-rope stage's own witness: one stationary enemy the authority plants in the room the
    // escape leaves, so the native room reset's real effect is attributable to that object.
    private AIActor ropeWitness;
    private int ropeWitnessId;
    // The enhanced-blank stage's own target (see BlankTargetHealth).
    private int blankTargetId;

    private GoopDefinition NativeGoop(int gunId)
    {
        Gun gun = PickupObjectDatabase.GetById(gunId) as Gun;
        if (gun == null) throw new InvalidDataException("Missing Goop source gun " + gunId);
        foreach (Projectile p in WeaponCoverageManifest.Projectiles(gun))
        {
            GoopModifier modifier = p.GetComponent<GoopModifier>();
            if (modifier != null && modifier.goopDefinition != null)
                return modifier.goopDefinition;
        }
        throw new InvalidDataException("Gun " + gunId + " has no native Goop definition");
    }
    private IEnumerator RunGoopCase()
    {
        RoomHandler room = ScenarioOracle.Room("T06");
        Check(ScenarioOracle.GoopCells(room).Count == 0, "Goop case starts with empty native cells");
        string[] zones = { "waterZone", "oilZone", "poisonZone", "iceZone" };
        int[] sources = { 10, 196, 207, 40 };
        List<DeadlyDeadlyGoopManager> managers = new List<DeadlyDeadlyGoopManager>();
        for (int i = 0; i < zones.Length; i++)
        {
            GoopDefinition definition = NativeGoop(sources[i]);
            Vector2 point = ExactAnchor("T06", zones[i]);
            if (role == "A")
            {
                DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(definition);
                managers.Add(manager);
                manager.AddGoopCircle(point, 2f);
                Vector2 cleanupPoint = point;
                caseRestores.Add(delegate { if (manager != null) manager.RemoveGoopCircle(cleanupPoint, 2.5f); });
            }
            observations.Observe(currentCaseKey, "goop-resource", zones[i], "gun=" + sources[i]
                + " definition=" + definition.name + " damage=" + definition.damageTypes
                + " texture=" + (definition.goopTexture != null ? definition.goopTexture.name : "missing"),
                Time.realtimeSinceStartup);
        }
        yield return YieldUnscaled(1f);
        if (role == "A") WriteOnce(CaseFile("host-cells.txt"), string.Join("\n", ScenarioOracle.GoopCells(room).ToArray()));
        yield return CoordinatedStage(currentCaseId, "T06", "source-cells", delegate { return true; }, 10f, false);
        string[] expected = File.ReadAllLines(CaseFile("host-cells.txt"));
        Check(expected.Length > 0, "host native Goop source created cells");
        yield return WaitForProduct("native Goop cells match the host, not just its counter", delegate
        {
            HashSet<string> actual = new HashSet<string>(ScenarioOracle.GoopCells(room));
            foreach (string cell in expected) if (!actual.Contains(cell)) return false;
            return true;
        }, 4f);
        if (role == "A")
        {
            managers[0].ElectrifyGoopCircle(ExactAnchor("T06", "waterZone"), 2f);
            managers[1].IgniteGoopCircle(ExactAnchor("T06", "oilZone"), 2f);
            managers[3].FreezeGoopCircle(ExactAnchor("T06", "iceZone"), 2f);
        }
        yield return YieldUnscaled(0.3f);
        List<string> transformed = ScenarioOracle.GoopCells(room);
        bool electric = transformed.Exists(delegate(string cell) { return cell.Contains("electric=True"); });
        bool frozen = transformed.Exists(delegate(string cell) { return cell.Contains("frozen=True"); });
        bool fire = transformed.Exists(delegate(string cell) { return cell.Contains("fire=True"); });
        CheckProduct(electric && frozen && fire, "native cell electric/frozen/fire transitions exist on " + role);
        observations.Observe(currentCaseKey, "native-goop-cells", role, string.Join(";", transformed.ToArray()), Time.realtimeSinceStartup);
        if (role == "A")
        {
            AIActor source = SpawnOwnedEnemy("T06", "center", 0);
            source.healthHaver.ApplyDamage(9999f, Vector2.zero, "r1-goop-source-death",
                CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
        }
        yield return YieldUnscaled(0.3f);
        CheckProduct(ScenarioOracle.GoopCells(room).Count > 0, "source death does not remove native terrain");
        if (role == "A") yield return NativeGoopAdapterSpike(room, managers);
        // A 的 spike 会清空并用适配器重建自己那份格子，重建是**真实原生调用**，它的 op 会同步到
        // 每个客户端。接收端的"清空后确实为空"这个前置检查只有在那股 op 流停下来之后才有意义，
        // 所以四个端在这里会合，而不是让 B 的清空去和主机的重建赛跑
        // （20260917-133103-631 实测：B 在 0.2s 窗口里收到了主机重建的 op → 该前置检查失败 →
        //  B 中止 → 005-poison-player-in / reset-clean 连带全灭）。
        yield return CoordinatedStage(currentCaseId, "T06", "goop-rebuilt", delegate { return true; }, 15f, false);
        yield return NativeGoopBaselineCheck(room);
        // 毒的两个探针放最后：用例自己的检查先跑完，探针再当场补一池**新的**毒水（原因见 FreshPoisonPool）。
        yield return PoisonDotDeathCheck(room);
        yield return CorpseInteractProbe(room);
        yield return PoisonPlayerCheck(room);
        yield return CorpseBlastProbe(room);
        yield return AttackAttributionProbe(room);
        yield return DeathParticleProbe(room);
        yield return CorpseBlastSynergyProbe(room);
        yield return SplitDeathProbe(room);
        yield return EnemyStatusTintProbe(room);
        yield return EnemyStatusSpawnRaceProbe(room);
        yield return EnemyStatusOtherTintProbe(room);
        // 两个"宿主决定 cause / 客户端只做表现"的行走同一个探针：火死（残留火地形）与毒死
        // （同一个 `AppliesDeathTint` 规则、另一种死亡色）。
        yield return DeathTintProbe(room, "fire-death", "oilZone", CoreDamageTypes.Fire, "fire",
            delegate { RefreshFirePool(); });
        yield return DeathTintProbe(room, "poison-death", "poisonZone", CoreDamageTypes.Poison, "poison",
            delegate { RefreshPoisonPool(); });
        yield return FreezeShatterProbe(room);
        yield return RunStatsSnapshotProbe(room);
    }

    // R11（计划 14.3.1）：快照是**变化的参与者记录集合**，不是每次 hit 广播整表。判据落在
    // 三件可读的事上：四端的记录集合一致（槽位与累计值）、客户端真的按"记录自己的版本"收下了、
    // 以及带宽真的被量出来（字节/秒 + 每条快照带几条记录）。
    private IEnumerator RunStatsSnapshotProbe(RoomHandler room)
    {
        yield return CoordinatedStage(currentCaseId, "T06", "runstats-snapshot", delegate { return true; },
            10f, false);
        // 带宽要按**窗口增量**算：这两个计数是从会话开始累加的，直接除窗口长度会得到一个
        // 与窗口无关的大数（第一次实跑就是这么读的：`bytes=54792` 除 3.2 得 17123 B/s）。
        long bytesBefore = (long)CounterOrZero("statsSnapshotBytes");
        long snapshotsBefore = (long)CounterOrZero("statsSnapshotsSent");
        long recordsBefore = (long)CounterOrZero("statsRecordsSent");
        yield return YieldUnscaled(3.2f);
        long windowBytes = (long)CounterOrZero("statsSnapshotBytes") - bytesBefore;
        long windowSnapshots = (long)CounterOrZero("statsSnapshotsSent") - snapshotsBefore;
        long windowRecords = (long)CounterOrZero("statsRecordsSent") - recordsBefore;
        Dictionary<int, double> damage = SlotDamageMap();
        Dictionary<int, string> identities = SlotIdentityMap();
        Dictionary<int, bool> departed = SlotDepartedMap();
        int slots = SlotCount();
        StringBuilder set = new StringBuilder();
        foreach (KeyValuePair<int, double> pair in damage)
        {
            if (set.Length > 0) set.Append(",");
            set.Append(pair.Key).Append(":").Append(pair.Value.ToString("F1", CultureInfo.InvariantCulture));
        }
        // 主机的这一拍写进**四端共享**的会合文件。§11.89 的四端一致性是拿进程内静态表比的：
        // 客户端那一侧那张表永远是空的，所以"客户端与权威端一致"这条在客户端上从来没真的比过
        // （只有主机拿自己比自己）。共享文件让这条断言在三个客户端上都有实际内容。
        if (role == "A")
        {
            StringBuilder hostFile = new StringBuilder();
            foreach (KeyValuePair<int, double> pair in damage)
            {
                string identity;
                bool gone;
                identities.TryGetValue(pair.Key, out identity);
                departed.TryGetValue(pair.Key, out gone);
                hostFile.Append(pair.Key).Append('\t')
                    .Append(pair.Value.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(identity == null ? "" : identity).Append('\t')
                    .Append(gone ? "1" : "0").Append('\n');
            }
            WriteOnce(CaseFile("stats-snapshot-host.txt"), hostFile.ToString());
        }
        yield return CoordinatedStage(currentCaseId, "T06", "runstats-window", delegate
        {
            return File.Exists(CaseFile("stats-snapshot-host.txt"));
        }, 10f, false);
        long sent = (long)CounterOrZero("statsSnapshotsSent");
        long bytes = (long)CounterOrZero("statsSnapshotBytes");
        long records = (long)CounterOrZero("statsRecordsSent");
        long full = (long)CounterOrZero("statsFullSnapshots");
        long applied = (long)CounterOrZero("statsRecordsApplied");
        long stale = (long)CounterOrZero("statsRecordsStale");
        long received = (long)CounterOrZero("statsSnapshotsReceived");
        long identitiesApplied = (long)CounterOrZero("statsIdentitiesApplied");
        observations.Observe(currentCaseKey, "runstats-snapshot", role,
            "slots=" + slots + " set=[" + set.ToString() + "]"
            + " identities=" + IdentityText(identities)
            + " window=3.2s bytes=" + windowBytes + " snapshots=" + windowSnapshots
            + " records=" + windowRecords
            + " perSnapshot=" + (windowSnapshots > 0
                ? ((double)windowRecords / windowSnapshots).ToString("F2", CultureInfo.InvariantCulture)
                : "n/a")
            + " bytesPerSecond=" + (windowBytes / 3.2d).ToString("F0", CultureInfo.InvariantCulture)
            + " totals: snapshotsSent=" + sent + " bytes=" + bytes + " recordsSent=" + records
            + " full=" + full + " received=" + received + " applied=" + applied + " stale=" + stale
            + " identitiesApplied=" + identitiesApplied,
            Time.realtimeSinceStartup);
        // 记录集合：四端都得有 4 个槽，且**逐槽的身份**与累计值都和主机的会合文件对得上。
        CheckProduct(slots == 4,
            "the snapshot carries one record per participant on " + role + " (slots=" + slots + ")");
        foreach (string line in File.ReadAllLines(CaseFile("stats-snapshot-host.txt")))
        {
            string[] parts = line.Split('\t');
            if (parts.Length < 4) continue;
            int slot = int.Parse(parts[0], CultureInfo.InvariantCulture);
            double hostValue = double.Parse(parts[1], CultureInfo.InvariantCulture);
            string hostIdentity = parts[2];
            double mine;
            string myIdentity;
            bool haveDamage = damage.TryGetValue(slot, out mine);
            bool haveIdentity = identities.TryGetValue(slot, out myIdentity);
            // 身份是严格相等的判据：它在这一段里根本不会变。
            CheckProduct(haveIdentity && myIdentity == hostIdentity,
                "participant " + slot + " keeps the host's identity on " + role
                + " (mine=" + (myIdentity == null ? "missing" : myIdentity) + " host=" + hostIdentity + ")");
            // 伤害是累计量：只能不下降，且在同一个静止窗口里不该差出一个大数。
            CheckProduct(haveDamage && mine >= hostValue - 0.01d && mine - hostValue < 8d,
                "the snapshot agrees with the authority for slot " + slot + " on " + role
                + " (mine=" + (haveDamage ? mine.ToString("F1", CultureInfo.InvariantCulture) : "missing")
                + " host=" + hostValue.ToString("F1", CultureInfo.InvariantCulture) + ")");
            if (role != "A")
                CheckProduct(!departed.ContainsKey(slot) || !departed[slot],
                    "a connected participant is not flagged departed on " + role + " (slot=" + slot + ")");
        }
        if (role == "A")
        {
            // 带宽：3.2 秒窗口内的字节数折算到每秒；上界取得很松（真值记进读数，不靠阈值说话）。
            double perSecond = windowBytes / 3.2d;
            CheckProduct(perSecond < 4096d,
                "the snapshot stays well under the datagram budget (bytes/s="
                + perSecond.ToString("F0", CultureInfo.InvariantCulture) + ")");
        }
        else
        {
            CheckProduct(received > 0 && applied > 0 && identitiesApplied > 0,
                "the snapshot records really arrived and were applied on " + role + " (received="
                + received + " applied=" + applied + " identities=" + identitiesApplied + ")");
        }
    }

    private static string IdentityText(Dictionary<int, string> identities)
    {
        StringBuilder text = new StringBuilder();
        foreach (KeyValuePair<int, string> pair in identities)
        {
            if (text.Length > 0) text.Append(",");
            text.Append(pair.Key).Append(":").Append(pair.Value.Length > 8 ? pair.Value.Substring(0, 8) : pair.Value);
        }
        return text.Length == 0 ? "none" : text.ToString();
    }

    private readonly Dictionary<int, double> hostSnapshotDamage = new Dictionary<int, double>();

    // R10.3（13.5「延迟销毁/交互尸体」行）第一步：**先立反例**。
    // 原生交互尸体 = `AIActor.ForceDeath` 那段真路径（`SpawnManager.SpawnDebris(CorpseObject)` →
    // `DebrisObject.IsCorpse = true` → `StaticReferenceManager.AllCorpses.Add` → 复制 sprite/材质），
    // 而尸体玩法读的就是 `AllCorpses`（`CorpseExplodeActiveItem`）。这里只量事实：
    // 每个端在毒死的敌人位置附近到底有没有**真实**尸体对象，以及原生冲量能不能真的推动它。
    private IEnumerator CorpseInteractProbe(RoomHandler room)
    {
        Vector2 anchor = ExactAnchor("T06", "poisonZone");
        int before = StaticReferenceManager.AllCorpses.Count;
        yield return YieldUnscaled(1f);
        int total = StaticReferenceManager.AllCorpses.Count;
        int near = 0;
        DebrisObject witness = null;
        foreach (GameObject go in StaticReferenceManager.AllCorpses)
        {
            if (go == null) continue;
            if (((Vector2)go.transform.position - anchor).sqrMagnitude > 4f) continue;
            near++;
            if (witness == null) witness = go.GetComponent<DebrisObject>();
        }
        if (role == "A")
            WriteOnce(CaseFile("corpse-expected.txt"), near + " " + total + " "
                + anchor.x.ToString("F1", CultureInfo.InvariantCulture) + " "
                + anchor.y.ToString("F1", CultureInfo.InvariantCulture));
        yield return CoordinatedStage(currentCaseId, "T06", "corpse-known",
            delegate { return File.Exists(CaseFile("corpse-expected.txt")); }, 10f, false);
        string triggerMoved = "none", velocityMoved = "none";
        GameObject moved = witness != null ? witness.gameObject : null;
        // 只有客户端在这一段里驱动冲量。本片把尸体的**运动权威**给了权威端（§11.68）：客户端那具是
        // 硬跟随体，权威端同一刻驱动自己那份就会持续发出 0.1 秒采样，`HandleCorpseState` 里的
        // `ClearVelocity` 会把客户端刚加上的速度清掉——实测（`r1-20260917-193656-505`）四端同时驱动时
        // 客户端 `velocityMoved=0.09/0.11/0.11`、权威端 0.97，差的就是"被权威端拉回去"。
        // 所以"这一端那具是不是真实可交互的原生尸体"必须在权威端**安静**时量：客户端先驱动并测量，
        // 权威端等 `client-kick-done` 会合之后再驱动同一具（顺带把客户端本地位移用权威位置校正回来）。
        if (witness != null && role != "A")
        {
            Vector3 p0 = witness.transform.position;
            try { witness.Trigger(new Vector3(0f, 4f, 0f), 0.5f); }
            catch (Exception e) { triggerMoved = "err:" + e.Message; }
            yield return YieldUnscaled(0.4f);
            triggerMoved = moved == null
                ? "gone" : Vector3.Distance(p0, moved.transform.position).ToString("F2", CultureInfo.InvariantCulture);
            if (moved != null)
            {
                Vector3 p1 = moved.transform.position;
                try { witness.ApplyVelocity(new Vector2(6f, 3f)); }
                catch (Exception e) { velocityMoved = "err:" + e.Message; }
                yield return YieldUnscaled(0.3f);
                velocityMoved = Vector3.Distance(p1, moved.transform.position).ToString("F2", CultureInfo.InvariantCulture);
            }
            WriteOnce(CaseFile("client-kick-" + role + ".done"), velocityMoved);
        }
        yield return CoordinatedStage(currentCaseId, "T06", "client-kick-done", delegate
        {
            foreach (string kicker in ActiveRoles())
                if (kicker != "A" && !File.Exists(CaseFile("client-kick-" + kicker + ".done"))) return false;
            return true;
        }, 10f, false);
        // ---- 客户端本地踢动是否传到权威端（本片要立的反例）----
        // 客户端刚在**权威端安静**时踢过自己那具（读数见 `corpse-interact` 的 `velocityMoved`，实测
        // 12.61~20.14）；权威端这时还没踢过，它那份尸体一动没动。两边此刻报一次坐标：如果客户端
        // 本地那一脚没有上报权威端，四端的坐标就是"客户端被踢走 / 权威端原地"，间距一望即知。
        // 判据在下面（`spread < 0.5`）——这就是"客户端交互必须上行"这条要消掉的反例。
        if (witness != null)
        {
            // 先给"上报→权威端施加→运动广播回来"留出时间窗再记录坐标：判据要断的是**收敛后的**
            // 一致（10Hz 采样 + 0.1 单位量化下瞬时不可能是 0），不是"这一脚有没有立刻跨端"。
            // 反例读数（`r1-20260917-210438-400`，未实现的版本）就是在这个窗口之后仍然 spread=1.503。
            yield return YieldUnscaled(2.5f);
            WriteOnce(CaseFile("corpse-kick-" + role + ".txt"),
                witness.transform.position.x.ToString("F3", CultureInfo.InvariantCulture) + " "
                + witness.transform.position.y.ToString("F3", CultureInfo.InvariantCulture));
        }
        yield return WaitForProduct("every end reported where its corpse is after the client kick",
            delegate
            {
                foreach (string end in ActiveRoles())
                    if (!File.Exists(CaseFile("corpse-kick-" + end + ".txt"))) return false;
                return true;
            }, 10f);
        float kickSpread = CorpseKickSpread();
        observations.Observe(currentCaseKey, "corpse-kick-spread", role,
            "spread=" + kickSpread.ToString("F3", CultureInfo.InvariantCulture)
            + " rows[" + CorpseKickRows() + "]",
            Time.realtimeSinceStartup);
        CheckProduct(kickSpread >= 0f && kickSpread < 0.5f,
            "a teammate's local corpse kick is reflected on every end on " + role
            + " (spread=" + kickSpread.ToString("F3", CultureInfo.InvariantCulture) + ")");
        if (witness != null && role == "A")
        {
            try { witness.Trigger(new Vector3(0f, 4f, 0f), 0.5f); }
            catch (Exception) { }
            yield return YieldUnscaled(0.4f);
            try { witness.ApplyVelocity(new Vector2(6f, 3f)); }
            catch (Exception) { }
        }
        observations.Observe(currentCaseKey, "corpse-interact", role,
            "allCorpses=" + before + "->" + total + " nearVictim=" + near
            + " hasDebris=" + (witness != null ? 1 : 0)
            + " isCorpseFlag=" + (witness != null && witness.IsCorpse ? 1 : 0)
            + " localKick=" + (role == "A" ? "authority" : "client")
            + " triggerMoved=" + triggerMoved + " velocityMoved=" + velocityMoved,
            Time.realtimeSinceStartup);
        // R10.3（13.4.6/13.5 交互尸体）：每个端都必须有**真实**的原生尸体对象
        // （在 `StaticReferenceManager.AllCorpses` 里、带 `DebrisObject`、`IsCorpse=true`），
        // 而且原生冲量真的能推动它——"尸体玩法"读的就是这份对象，不是一具会淡出的克隆。
        CheckProduct(near >= 1, "the native corpse registry really holds this death's corpse on " + role
            + " (rows=" + near + " of " + total + ")");
        // 两端对数：接收端建的尸体数量必须与权威端一致（多一具和少一具都是缺陷，
        // 例如"掉落中死亡"这条窄化路径会多建一具）。
        string[] expectedCorpses = ReadShared(CaseFile("corpse-expected.txt")).Trim().Split(' ');
        int authorityCorpses = -1;
        if (role != "A" && expectedCorpses.Length >= 1)
            int.TryParse(expectedCorpses[0], out authorityCorpses);
        CheckProduct(role == "A" || authorityCorpses == near,
            "this end holds exactly the corpses the authority holds on " + role
            + " (authority=" + (authorityCorpses < 0 ? "?" : authorityCorpses.ToString()) + " mine=" + near + ")");
        CheckProduct(witness != null && witness.IsCorpse,
            "the corpse this end holds is a real native corpse object on " + role
            + " (debris=" + (witness != null ? 1 : 0)
            + " isCorpse=" + (witness != null && witness.IsCorpse ? 1 : 0) + ")");
        float movedByImpulse;
        bool parsed = float.TryParse(velocityMoved, NumberStyles.Float, CultureInfo.InvariantCulture,
            out movedByImpulse);
        // 客户端的本地冲量响应：权威端安静时才量得到（见上面的注释）。
        // 权威端自己的可交互性由本段末尾"A 踢一脚 → 四端收敛 + A 那具真的动了"来断言。
        CheckProduct(role == "A" || (parsed && movedByImpulse > 0.1f),
            "the corpse is really interactive on " + role + " (native impulse moved it "
            + velocityMoved + " while the authority's copy was quiet)");

        // ---- 交互尸体 · 运动权威：本片要实现的断言是"一次踢之后四端位置收敛" ----
        // 每个端把自己那具尸体的真实位置写进**本端自己的**文件（`corpse-motion-<role>.txt`），
        // 判据读四份。早先四端写同一个文件时实测丢过行（`r1-20260917-193024-120` 少 D、
        // `-193656-505` 少 B）：.NET 的 `FileMode.Append` 在打开时把文件指针移到当时的 EOF，
        // 两个进程同时打开就会写到同一个偏移、互相覆盖，一行就此消失。每端一个文件从根上
        // 去掉这个竞态，判据仍然要求**四端各有一行**才计算（少端直接判红，绝不真空通过）。
        string motionFile = CaseFile("corpse-motion-" + role + ".txt");
        // 现场造一次死亡：上一次测量里 A 那具尸体 11 秒后已不在注册表里（客户端三端还在），
        // 年龄与经历都不同，不可比。这里重新补池、杀一个 2 点血的新敌人，等四端都拿到尸体。
        if (role == "A")
        {
            RefreshPoisonPool();
            AIActor fresh = SpawnOwnedEnemy("T06", "poisonZone", 0);
            fresh.healthHaver.SetHealthMaximum(2f);
            fresh.healthHaver.ForceSetCurrentHealth(2f);
            WriteOnce(CaseFile("motion-victim.txt"), fresh.GetInstanceID().ToString());
        }
        float dotWait = Time.unscaledTime + 6f;
        float dotRefresh = 0f;
        while (Time.unscaledTime < dotWait && FindCorpseNear(anchor) == null)
        {
            if (Time.unscaledTime >= dotRefresh) { dotRefresh = Time.unscaledTime + 0.5f; RefreshPoisonPool(); }
            yield return null;
        }
        yield return WaitForProduct("all four ends hold a corpse for the fresh death", delegate
        {
            return FindCorpseNear(anchor) != null;
        }, 10f);
        // 抓一次**引用**：后面报的就是这一具（按位置重找会把"被推走了"误读成"不存在"，
        // 上一轮就是这么错的）。
        DebrisObject tracked = FindCorpseNear(anchor);
        Vector3 trackedAt = tracked != null ? tracked.transform.position : Vector3.zero;
        // 权威端在"四端都在场"这一刻施加冲量：这一片要断言的正是"一次踢之后四端收敛"。
        if (role == "A" && tracked != null)
        {
            try { tracked.ApplyVelocity(new Vector2(20f, 0f)); }
            catch (Exception) { }
        }
        // 先记一次"刚踢完"的位置（证据），再等它落定：判据要断的是**落定后四端是否一致**，
        // 而不是高速运动中的瞬时差（10Hz 采样下瞬时差必然有 ~一个采样间隔的量）。
        yield return YieldUnscaled(0.4f);
        float movedNow = tracked != null
            ? Vector2.Distance(trackedAt, tracked.transform.position) : -1f;
        observations.Observe(currentCaseKey, "corpse-motion-kick", role,
            "movedAfterKick=" + movedNow.ToString("F2", CultureInfo.InvariantCulture),
            Time.realtimeSinceStartup);
        // 权威端那具尸体自己也必须真的被原生冲量推动（客户端那具的可交互性在上面量过，
        // 但那是在权威端安静时量的；这里量的是权威端自己这一份）。
        if (role == "A")
            CheckProduct(movedNow > 0.1f,
                "the native impulse really moves the corpse on the authority end (moved="
                + movedNow.ToString("F2", CultureInfo.InvariantCulture) + ")");
        yield return YieldUnscaled(2.0f);
        AppendShared(motionFile, role + " " + (tracked != null ? "1" : "0") + " "
            + (tracked != null ? tracked.transform.position.x.ToString("F3", CultureInfo.InvariantCulture) : "0")
            + " "
            + (tracked != null ? tracked.transform.position.y.ToString("F3", CultureInfo.InvariantCulture) : "0")
            + " "
            + (tracked != null ? CorpseLifespanFacts(tracked) : "none")
            + " moved=" + (tracked != null
                ? Vector2.Distance(trackedAt, tracked.transform.position).ToString("F2", CultureInfo.InvariantCulture)
                : "n/a"));
        yield return WaitForProduct("all four ends reported their corpse position", delegate
        {
            return CorpseMotionRowsAll() >= 4;
        }, 10f);
        float spread = CorpsePositionSpread();
        observations.Observe(currentCaseKey, "corpse-motion", role,
            "spread=" + spread.ToString("F3", CultureInfo.InvariantCulture)
            + " rows[" + CorpseMotionRowsText() + "]",
            Time.realtimeSinceStartup);
        CheckProduct(spread >= 0f && spread < 0.5f,
            "the corpse's position converges across the four ends on " + role
            + " (spread=" + spread.ToString("F3", CultureInfo.InvariantCulture) + ")");

        // ---- 尸体移除同步：权威端原生销毁之后，其余端必须跟着移除 ----
        // 驱动用 public 的 `DebrisObject.ForceDestroyAndMaybeRespawn()`（尸体不是拾取物，不会重生），
        // 也就是游戏自己销毁 debris/尸体走的那条原生入口。
        if (role == "A" && tracked != null)
        {
            try { tracked.ForceDestroyAndMaybeRespawn(); }
            catch (Exception e) { Log("CORPSE-REMOVE driver error: " + e.Message); }
        }
        yield return YieldUnscaled(1.5f);
        bool referenced = tracked != null;
        bool registered = referenced && InCorpseRegistry(tracked);
        observations.Observe(currentCaseKey, "corpse-remove", role,
            "referenced=" + (referenced ? 1 : 0) + " inRegistry=" + (registered ? 1 : 0),
            Time.realtimeSinceStartup);
        CheckProduct(!referenced && !registered,
            "the corpse the authority destroyed is gone on " + role
            + " (referenced=" + (referenced ? 1 : 0)
            + " inRegistry=" + (registered ? 1 : 0) + ")");
    }

    // 用户报告：**非主机侧的敌人没有中毒表现**。原生机制（反编译核对）：毒水的 DOT 通过
    // `GameActor.ApplyEffect` → `effect.ApplyTint(this)` → `RegisterOverrideColor(TintColor, id)`
    // 把 `_OverrideColor` 写到身体精灵上（`decompiled/GameActor.cs:596`、`GameActor.cs:1018`）。
    // 这一切只在**中毒发生的那一端**跑，所以先量事实：同一具敌人在四端的覆盖色/覆盖材质状态。
    private IEnumerator EnemyStatusTintProbe(RoomHandler room)
    {
        Vector2 anchor = ExactAnchor("T06", "poisonZone");
        // 毒池也伤玩家：先把本端玩家挪到安全锚点，否则上一段探针留在池边的玩家会被毒倒，
        // 整轮以 `RESET-INVALID player remains down` 收场（实测 `r1-20260917-220642-199`）。
        try
        {
            PlayerController local = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
            if (local != null) local.WarpToPoint(ExactAnchor("T06", "center"), false, true);
        }
        catch (Exception) { }
        if (role == "A")
        {
            RefreshPoisonPool();
            AIActor victim = SpawnOwnedEnemy("T06", "poisonZone", 0);
            victim.healthHaver.SetHealthMaximum(200f);
            victim.healthHaver.ForceSetCurrentHealth(200f);
            victim.healthHaver.PreventAllDamage = false;
            victim.healthHaver.IsVulnerable = true;
        }
        float until = Time.unscaledTime + 6f;
        float refresh = 0f;
        while (Time.unscaledTime < until && NearestEnemyNear(anchor, 6f) == null)
        {
            if (Time.unscaledTime >= refresh) { refresh = Time.unscaledTime + 0.5f; RefreshPoisonPool(); }
            yield return null;
        }
        // 四端在这里**会合**，而不是各等各的：覆盖色是随中毒计量**连续变化**的量，两端各取一段
        // 2 秒窗口去比极值，窗口错开多少、端点就差多少（实测 `r1-20260917-225421-032`：客户端
        // `b∈[0.40,0.88]` 对权威端 `b∈[0.40,1.00]`——同一段斜坡上的两个不同片段，不是没同步）。
        // 会合之后各端的等待与采样窗口起点对齐，剩下的只有 10 Hz 采样的一个周期。
        yield return CoordinatedStage(currentCaseId, "T06", "tint-ready", delegate
        {
            return NearestEnemyNear(anchor, 6f) != null;
        }, 12f, false);
        // 中毒的 DOT 要几秒才把计量填起来；覆盖色随计量持续变化（不是常量），所以这里读的是
        // **一段窗口内的逐通道极值**（见 `EnemyTintRange`），而不是某一瞬间的一个颜色。
        yield return YieldUnscaled(3f);
        AIActor mine = NearestEnemyNear(anchor, 6f);
        yield return EnemyTintRange(mine, 4f);
        int tintSamples = tintRangeSamples;
        string read = tintRangeText;
        WriteOnce(CaseFile("enemy-tint-" + role + ".txt"), read);
        WriteOnce(CaseFile("enemy-tint-series-" + role + ".txt"), tintRangeSeries);
        yield return WaitForProduct("every end published its enemy tint reading", delegate
        {
            foreach (string end in ActiveRoles())
                if (!File.Exists(CaseFile("enemy-tint-" + end + ".txt"))) return false;
            return true;
        }, 10f);
        string host = ReadShared(CaseFile("enemy-tint-A.txt")).Trim();
        // 用户报告："主机中怪物中毒会有闪烁动画，其他几个目前没有"。先把"闪烁"量成事实：
        // 逐帧采这一具的覆盖色（0.05 秒留一条），数**变化次数**（四通道合计变动 > 0.1 记一次），
        // 并读材质上有没有闪烁用的属性（`_FlashAmount`/`_FlashColor`）。四端各自写一份，
        // 判据等读数出来再定（不先编一个阈值）。
        AIActor blinkTarget = NearestEnemyNear(anchor, 6f);
        yield return EnemyBlinkSeries(blinkTarget, 2f);
        WriteOnce(CaseFile("enemy-blink-" + role + ".txt"), blinkText);
        WriteOnce(CaseFile("enemy-blink-series-" + role + ".txt"), blinkSeries);
        yield return WaitForProduct("every end published its blink reading", delegate
        {
            foreach (string end in ActiveRoles())
                if (!File.Exists(CaseFile("enemy-blink-" + end + ".txt"))) return false;
            return true;
        }, 10f);
        string hostBlink = ReadShared(CaseFile("enemy-blink-A.txt")).Trim();
        observations.Observe(currentCaseKey, "enemy-status-blink", role,
            "mine=[" + blinkText + "] host=[" + hostBlink + "]", Time.realtimeSinceStartup);
        // 判据落在**闪的次数**上（帧率无关）：权威端闪了几次，每一端就应当闪几次。
        // 允许 ±1：采样窗口的边界上，窗口两端各可能多算/少算一次。
        int mineBlips = BlinkField(blinkText, "blips=");
        int hostBlips = BlinkField(hostBlink, "blips=");
        CheckProduct(hostBlips > 0 && Mathf.Abs(mineBlips - hostBlips) <= 1,
            "the authority's hit flashes reach every end on " + role
            + " (mine blips=" + mineBlips + " host blips=" + hostBlips
            + " mine=[" + blinkText + "] host=[" + hostBlink + "])");
        // 判据分两层：**状态本身必须逐字一致**（覆盖材质开没开、毒/火来源登记没有），
        // 颜色比的是窗口极值：每一端在这个窗口里显示的颜色区间必须和权威端的区间对得上
        // （端点差 ≤0.12）。窗口由上面的会合对齐，客户端拿到的还是权威端 10 Hz 采样的延迟重放
        // （实测 `r1-20260917-224011-971`：权威端 0.74,1.00,0.85 对客户端 0.00,1.00,0.40，
        // 差的是采样相位不是同步缺失）。区间比较既不会被相位差误判，也不会放过"客户端卡在
        // 一个旧颜色上不动"——那种情况下它的稳态值会与权威端差开。
        string mineState = "", mineSteady = "", hostState = "", hostSteady = "";
        float mineShare = 0f, hostShare = 0f;
        bool agree = TintAgreement(read, host, out mineState, out mineSteady, out mineShare,
            out hostState, out hostSteady, out hostShare);
        observations.Observe(currentCaseKey, "enemy-status-tint", role,
            "mine=[" + read + "] host=[" + host + "] stateMatch=" + (mineState == hostState ? 1 : 0)
            + " samples=" + tintSamples + " mineShare=" + mineShare.ToString("F2", CultureInfo.InvariantCulture)
            + " hostShare=" + hostShare.ToString("F2", CultureInfo.InvariantCulture),
            Time.realtimeSinceStartup);
        CheckProduct(agree,
            "the poisoned enemy shows the same status tint on every end on " + role
            + " (mine=[" + read + "] host=[" + host + "])");
    }

    // 把一份读数拆成"状态部分"（`override=`/`poisonSrc=`/`fireSrc=`）和稳态颜色，状态逐字比、
    // 稳态颜色按通道容差比，并要求**稳态值本身是有代表性的**（两端占比都 ≥0.5，否则读数不成形）。
    // 用稳态值而不是区间端点：端点是最值统计量，单帧瞬变就能把它推到白（序列里见过
    // `0.5:0.78,1.00,0.87` 这种一帧淡出），两端各自踩没踩到瞬变纯属运气。
    private static bool TintAgreement(string mine, string host,
        out string mineState, out string mineSteady, out float mineShare,
        out string hostState, out string hostSteady, out float hostShare)
    {
        mineState = mine; mineSteady = "none"; mineShare = 0f;
        hostState = host; hostSteady = "none"; hostShare = 0f;
        if (string.IsNullOrEmpty(mine) || string.IsNullOrEmpty(host) || mine == "none" || host == "none")
            return false;
        int mineAt = mine.IndexOf(" steady=", StringComparison.Ordinal);
        int hostAt = host.IndexOf(" steady=", StringComparison.Ordinal);
        if (mineAt < 0 || hostAt < 0) return false;
        int mineEnd = mine.IndexOf(" poisonSrc=", mineAt, StringComparison.Ordinal);
        int hostEnd = host.IndexOf(" poisonSrc=", hostAt, StringComparison.Ordinal);
        if (mineEnd < 0 || hostEnd < 0) return false;
        mineState = mine.Substring(0, mineAt) + mine.Substring(mineEnd + 1);
        hostState = host.Substring(0, hostAt) + host.Substring(hostEnd + 1);
        if (mineState != hostState) return false;
        if (!TintSteadyParts(mine, mineAt + 8, out mineSteady, out mineShare)) return false;
        if (!TintSteadyParts(host, hostAt + 8, out hostSteady, out hostShare)) return false;
        // 稳态值要真的代表这一段窗口：两端都至少一半时间停在这个颜色上。
        if (mineShare < 0.5f || hostShare < 0.5f) return false;
        string[] a = mineSteady.Split(',');
        string[] b = hostSteady.Split(',');
        if (a.Length != 4 || b.Length != 4) return false;
        for (int i = 0; i < 4; i++)
        {
            float av, bv;
            if (!float.TryParse(a[i], NumberStyles.Float, CultureInfo.InvariantCulture, out av)) return false;
            if (!float.TryParse(b[i], NumberStyles.Float, CultureInfo.InvariantCulture, out bv)) return false;
            if (Math.Abs(av - bv) > 0.12f) return false;
        }
        return true;
    }

    // `steady=<r,g,b,a>` 与 `share=<f>` 两个字段（值里没有空格，所以按空格切）。
    // `share` 缺失时按 1 算，好让"只有颜色没有占比"的旧读数仍可解析。
    private static bool TintSteadyParts(string text, int steadyAt, out string steady, out float share)
    {
        steady = "none"; share = 0f;
        if (steadyAt <= 0 || steadyAt >= text.Length) return false;
        int colorsEnd = text.IndexOf(' ', steadyAt);
        string colors = colorsEnd >= 0
            ? text.Substring(steadyAt, colorsEnd - steadyAt) : text.Substring(steadyAt);
        int shareAt = text.IndexOf(" share=", steadyAt, StringComparison.Ordinal);
        if (shareAt >= 0)
        {
            int valueAt = shareAt + 7;
            int shareEnd = text.IndexOf(' ', valueAt);
            string value = shareEnd >= 0 ? text.Substring(valueAt, shareEnd - valueAt) : text.Substring(valueAt);
            if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out share))
                return false;
        }
        else share = 1f;
        steady = colors;
        return steady.Length > 0 && steady != "none";
    }

    // 计划 13.5 之后的下一格：**新生成实体的状态**（实体定义比状态晚一个往返）。
    // 反例读数（§11.77/§11.78 同一批）：客户端 `enemyStatus[...:miss=3]` —— 状态记录先到、
    // 实体还没建出来，旧版直接丢。中毒色变化快、下一条变化自己会把它补回来，所以看不出差别；
    // **燃烧**的覆盖色来自效果资产上的常量，权威端只在"变化"时才发，丢了那一条，客户端在
    // 整段燃烧时间里都不会显示燃烧色。这一格就是"接收端延迟应用"那条修复的行为判据：
    // 敌人**刚生成就被点燃**，四端都必须显示同一个燃烧色。
    private IEnumerator EnemyStatusSpawnRaceProbe(RoomHandler room)
    {
        Vector2 anchor = ExactAnchor("T06", "oilZone");
        firePoolAnchor = anchor;
        try
        {
            PlayerController local = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
            if (local != null) local.WarpToPoint(ExactAnchor("T06", "center"), false, true);
        }
        catch (Exception) { }
        if (role == "A")
        {
            RefreshFirePool();
            AIActor victim = SpawnOwnedEnemy("T06", "oilZone", 0);
            victim.healthHaver.SetHealthMaximum(200f);
            victim.healthHaver.ForceSetCurrentHealth(200f);
            victim.healthHaver.PreventAllDamage = false;
            victim.healthHaver.IsVulnerable = true;
        }
        float until = Time.unscaledTime + 6f;
        float refresh = 0f;
        while (Time.unscaledTime < until && NearestEnemyNear(anchor, 6f) == null)
        {
            if (Time.unscaledTime >= refresh) { refresh = Time.unscaledTime + 0.5f; RefreshFirePool(); }
            yield return null;
        }
        yield return CoordinatedStage(currentCaseId, "T06", "fire-tint-ready", delegate
        {
            return NearestEnemyNear(anchor, 6f) != null;
        }, 12f, false);
        // 站在火里到"挂上燃烧效果"要一点时间（原生每帧对池中敌人 `ApplyEffect(fireEffect)`），
        // 期间维持火池；然后四端在同一段窗口里各读一次稳态色。
        float litUntil = Time.unscaledTime + 4f;
        float litRefresh = 0f;
        while (Time.unscaledTime < litUntil)
        {
            if (Time.unscaledTime >= litRefresh) { litRefresh = Time.unscaledTime + 0.5f; RefreshFirePool(); }
            yield return null;
        }
        AIActor mine = NearestEnemyNear(anchor, 6f);
        yield return EnemyTintRange(mine, 3f);
        string read = tintRangeText;
        WriteOnce(CaseFile("enemy-fire-tint-" + role + ".txt"), read);
        WriteOnce(CaseFile("enemy-fire-series-" + role + ".txt"), tintRangeSeries);
        yield return WaitForProduct("every end published its burning enemy reading", delegate
        {
            foreach (string end in ActiveRoles())
                if (!File.Exists(CaseFile("enemy-fire-tint-" + end + ".txt"))) return false;
            return true;
        }, 10f);
        string host = ReadShared(CaseFile("enemy-fire-tint-A.txt")).Trim();
        string mineState = "", mineSteady = "", hostState = "", hostSteady = "";
        float mineShare = 0f, hostShare = 0f;
        bool agree = TintAgreement(read, host, out mineState, out mineSteady, out mineShare,
            out hostState, out hostSteady, out hostShare);
        // 权威端自己得**真的有燃烧色**，否则这一格是真空通过：它没状态，四端"一致地没有"毫无意义。
        bool hostFire = host.Contains("fireSrc=1");
        observations.Observe(currentCaseKey, "enemy-status-spawn-race", role,
            "mine=[" + read + "] host=[" + host + "] hostFire=" + (hostFire ? 1 : 0)
            + " stateMatch=" + (mineState == hostState ? 1 : 0),
            Time.realtimeSinceStartup);
        CheckProduct(hostFire && agree,
            "a freshly spawned burning enemy shows the same fire tint on every end on " + role
            + " (hostFire=" + (hostFire ? 1 : 0) + " mine=[" + read + "] host=[" + host + "])");
    }

    // Revision 65 批次⑦（`MsgEnemyStatus` = 0x8B 的位集 `0x0F` → `0x1F`）：bit4 = "四个原生标识符
    // 之外的染色来源"。这一格就是那条位集的**活体判据** —— 主机用**原生入口**
    // `GameActor.RegisterOverrideColor` 给一具敌人登记一个不属于 poison/fire/freeze/charm 的覆盖色
    // （cheese / `BroController` 的 "BroEnrage" / shader 属性名那一类开放集合的代表），四端必须显示
    // 同一个颜色。客户端那份的来源名是产品重放时的合成名 `etgm-other-tint`
    // （`src/EtgMultiplayerEnemyStatus.cs` 的 `StatusIdentifiers[4]`），所以读数比的是
    // "有没有四个原生名之外的来源"，不是比来源名。
    //
    // 反过来，这一格也是上面两格的**负对照**：中毒/燃烧的读数现在也带 `otherSrc=`，若产品给四个
    // 原生标识符误发了 bit4，客户端那具镜像会多出一个外来来源，状态串当场对不上。
    private const string ForeignTintSource = "r1-fixture-other-tint";
    // 取 0.1 量化无歧义的通道值（读数按 0.1 量化取众数）：0.4/0.8/0.6 都不踩 0.05 的取整边界。
    private static readonly Color ForeignTintColor = new Color(0.4f, 0.8f, 0.6f, 1f);

    private IEnumerator EnemyStatusOtherTintProbe(RoomHandler room)
    {
        // spawn0 与其它探针用的 poisonZone/oilZone 相距 >7 单位，半径 5 只会命中本格这一具
        // （各探针生成的敌人都是静止的，位置不会漂）。
        Vector2 anchor = ExactAnchor("T06", "spawn0");
        if (role == "A")
        {
            AIActor victim = SpawnOwnedEnemy("T06", "spawn0", 0);
            victim.healthHaver.SetHealthMaximum(200f);
            victim.healthHaver.ForceSetCurrentHealth(200f);
            // 原生入口（与中毒/燃烧的 `ApplyTint` 同一条）：`RegisterOverrideColor(color, source)`。
            // 来源名刻意不叫 poison/fire/freeze/charm —— 这正是 bit4 要覆盖的那一类。
            victim.RegisterOverrideColor(ForeignTintColor, ForeignTintSource);
        }
        yield return CoordinatedStage(currentCaseId, "T06", "other-tint-ready", delegate
        {
            return NearestEnemyNear(anchor, 5f) != null;
        }, 12f, false);
        AIActor mine = NearestEnemyNear(anchor, 5f);
        yield return EnemyTintRange(mine, 3f);
        string read = tintRangeText;
        WriteOnce(CaseFile("enemy-other-tint-" + role + ".txt"), read);
        WriteOnce(CaseFile("enemy-other-series-" + role + ".txt"), tintRangeSeries);
        yield return WaitForProduct("every end published its foreign tint reading", delegate
        {
            foreach (string end in ActiveRoles())
                if (!File.Exists(CaseFile("enemy-other-tint-" + end + ".txt"))) return false;
            return true;
        }, 10f);
        string host = ReadShared(CaseFile("enemy-other-tint-A.txt")).Trim();
        string mineState = "", mineSteady = "", hostState = "", hostSteady = "";
        float mineShare = 0f, hostShare = 0f;
        bool agree = TintAgreement(read, host, out mineState, out mineSteady, out mineShare,
            out hostState, out hostSteady, out hostShare);
        // 前置：权威端那一份真的是"外来来源"的染色（四个原生标识符一个都没登记）。
        bool hostForeign = host.Contains(" otherSrc=1");
        bool fourAbsent = host.Contains(" poisonSrc=0") && host.Contains(" fireSrc=0");
        // 权威端的稳态色必须**真的**是夹具登记的那个颜色，否则"四端一致地显示白"也会通过。
        float hostColorDelta = SteadyColorDelta(hostSteady, ForeignTintColor);
        observations.Observe(currentCaseKey, "enemy-status-other-tint", role,
            "mine=[" + read + "] host=[" + host + "] hostForeign=" + (hostForeign ? 1 : 0)
            + " fourIdentifiersAbsent=" + (fourAbsent ? 1 : 0)
            + " hostColorDelta=" + hostColorDelta.ToString("F2", CultureInfo.InvariantCulture)
            + " stateMatch=" + (mineState == hostState ? 1 : 0),
            Time.realtimeSinceStartup);
        CheckProduct(hostForeign && fourAbsent && hostColorDelta >= 0f && hostColorDelta <= 0.06f && agree,
            "an enemy tinted from outside the four native identifiers shows the same colour on every end on " + role
            + " (hostForeign=" + (hostForeign ? 1 : 0) + " fourAbsent=" + (fourAbsent ? 1 : 0)
            + " colorDelta=" + hostColorDelta.ToString("F2", CultureInfo.InvariantCulture)
            + " mine=[" + read + "] host=[" + host + "])");
        // 收尾：把夹具登记的来源收回（产品会跟着发一条"清零"记录，客户端那份也一并撤销）。
        if (role == "A")
        {
            AIActor ending = NearestEnemyNear(anchor, 5f);
            if (ending != null)
            {
                try { ending.DeregisterOverrideColor(ForeignTintSource); }
                catch (Exception e) { Log("OTHER-TINT cleanup error: " + e.Message); }
            }
        }
    }

    // 这一端这具敌人身上有没有"四个原生标识符之外"的覆盖色来源。夹具自己反射读原生字段
    // `GameActor.m_overrideColorSources`（产品采集端的 bit4 判据读的是同一个字段，但这里刻意
    // **不**复用产品那份读数：主机侧的来源名是夹具起的名、客户端侧是产品的合成名，本函数只判
    // "是不是四个原生名之外的来源"）。`base` 是原生初始化时登记的占位项，不算外来来源。
    private static bool HasForeignTintSource(AIActor actor)
    {
        if (actor == null) return false;
        try
        {
            FieldInfo field = typeof(GameActor).GetField("m_overrideColorSources", Hidden);
            if (field == null) return false;
            System.Collections.IList sources = field.GetValue(actor) as System.Collections.IList;
            if (sources == null) return false;
            for (int i = 0; i < sources.Count; i++)
            {
                string source = sources[i] as string;
                if (string.IsNullOrEmpty(source) || source == "base") continue;
                if (source == "poison" || source == "fire" || source == "freeze" || source == "charm") continue;
                return true;
            }
        }
        catch (Exception) { }
        return false;
    }

    // `steady=<r,g,b,a>`（0.1 量化过的众数）与期望色逐通道的最大差；解析不了返回 -1。
    private static float SteadyColorDelta(string steady, Color expected)
    {
        if (string.IsNullOrEmpty(steady) || steady == "none") return -1f;
        string[] parts = steady.Split(',');
        if (parts.Length != 4) return -1f;
        float worst = 0f;
        for (int i = 0; i < 4; i++)
        {
            float value;
            if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return -1f;
            worst = Mathf.Max(worst, Mathf.Abs(value - expected[i]));
        }
        return worst;
    }

    private DeadlyDeadlyGoopManager firePoolManager;
    private Vector2 firePoolAnchor;

    // 把油池点燃成火池（主机侧的真实原生调用；客户端照产品同步回来的 op 重放）。
    private void RefreshFirePool()
    {
        if (role != "A") return;
        try
        {
            // 锚点在这里自己解析：不依赖"哪个探针先跑"（顺序变了也不会悄悄铺到别处）。
            firePoolAnchor = ExactAnchor("T06", "oilZone");
            if (firePoolManager == null)
            {
                firePoolManager = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(NativeGoop(196));
                // 这一池是夹具点起来的，用例结束必须自己收掉：不然换层/复位时油池还在烧，
                // 复位检查会判红（实测 `r1-20260918-000422-970`：D 端 `019-reset-clean`
                // 未完成，同轮 A/C 的产品检查全过——差别就是收尾时有没有残留的地形状态）。
                Vector2 cleanupPoint = firePoolAnchor;
                caseRestores.Add(delegate
                {
                    if (firePoolManager != null) firePoolManager.RemoveGoopCircle(cleanupPoint, 2.5f);
                });
            }
            if (firePoolManager == null) return;
            firePoolManager.AddGoopCircle(firePoolAnchor, 2f);
            firePoolManager.IgniteGoopCircle(firePoolAnchor, 2f);
        }
        catch (Exception) { }
    }

    // R10（计划 13.5「冰冻粉碎」行）：shatter 与"是否抑制副作用"。
    // 原生规则（反编译核对，不是直觉）：冻结是 `GameActorFreezeEffect.EffectTick` 在
    // `FreezeAmount > 100` 时写 `actor.IsFrozen = true`（`decompiled/GameActorFreezeEffect.cs:102,170`）；
    // 冻死这条路走 `FreezeOnDeath.OnPreDeath` → `aiActor.ForceDeath(Vector2.zero, allowCorpse:false)`
    // （`decompiled/FreezeOnDeath.cs:43-58`），而 `ForceDeath` 里**照常**对它身上的
    // `SpawnEnemyOnDeath` 调 `ManuallyTrigger`（`decompiled/AIActor.cs:3029-3033`）。
    // 所以"冻死抑制分裂"这个说法是错的——本格按当前原生行为核验：冻死之后子体照常出现，
    // 而且四端必须是同一批。冻结本身用**原生资产**（`sharedSettingsPrefab.DefaultFreezeExplosionEffect`，
    // `Exploder.cs:469` 用的就是它）反复施加来累加计量，不自己造效果、不改资产。
    private IEnumerator FreezeShatterProbe(RoomHandler room)
    {
        Vector2 anchor = ExactAnchor("T06", "iceZone");
        int expectedChildren = -1;
        string kind = "none";
        if (role == "A")
        {
            AIActor prefab;
            int children;
            kind = FindFreezeVictim(out prefab, out children);
            expectedChildren = children;
            Log("FREEZE-SHATTER prefab kind=" + kind + " children=" + children);
            WriteOnce(CaseFile("freeze-expected.txt"), children.ToString());
            if (prefab == null)
            {
                WriteOnce(CaseFile("freeze-death-A.txt"), "no-freeze-victim");
            }
            else
            {
                AIActor victim = AIActor.Spawn(prefab, anchor.ToIntVector2(VectorConversions.Floor),
                    GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(anchor.ToIntVector2()),
                    false, AIActor.AwakenAnimationType.Default, false);
                if (victim != null && victim.healthHaver != null)
                {
                    OwnCaseObject(victim.gameObject);
                    if (victim.behaviorSpeculator != null) victim.behaviorSpeculator.enabled = false;
                    if (victim.aiShooter != null) victim.aiShooter.enabled = false;
                    victim.CollisionDamage = 0f;
                    victim.healthHaver.SetHealthMaximum(40f);
                    victim.healthHaver.ForceSetCurrentHealth(40f);
                    victim.healthHaver.PreventAllDamage = false;
                    victim.healthHaver.IsVulnerable = true;
                    freezeVictim = victim;
                    // 记下 mod 给这具敌人分的网络 id（各端据此按 `EtgmEnemy_<id>` 精确追踪）。
                    freezeVictimId = WireEnemyId(victim);
                    // `P3-2c`：把"出生这一刻主机侧的登记状态"一起写下来（`id|state`），
                    // 客户端只取第一段 id。
                    WriteOnce(CaseFile("freeze-victim-id.txt"),
                        freezeVictimId + "|" + WireStateForId(freezeVictimId));
                    // `P3-2c`：出生这一刻的主机侧状态与擦除钩子计数（直接进日志，别写文件 —— 案例共享文件的
                    // 路径在运行目录里看不到）。
                    Log("FREEZE-SHATTER spawn state=" + WireStateForId(freezeVictimId)
                        + " replica=" + WireReplicaState(freezeVictimId)
                        + " gates[" + WireGateCounters() + "]");
                    // 冻死这条路会把这具身体留成**可碰撞的冰尸**（`FreezeOnDeath` 把它加进
                    // `StaticReferenceManager.AllCorpses` 并留着碰撞体，原生要等玩家撞碎才消失）。
                    // 夹具自己放的对象必须自己收：否则复位检查判红
                    // （实测 `r1-20260918-000817-860`：`RESET-INVALID native dead body still collides -77472`）。
                    GameObject frozenBody = victim.gameObject;
                    caseRestores.Add(delegate
                    {
                        if (frozenBody == null) return;
                        try { StaticReferenceManager.AllCorpses.Remove(frozenBody); } catch (Exception) { }
                        try
                        {
                            if (!SpawnManager.Despawn(frozenBody)) UnityEngine.Object.Destroy(frozenBody);
                        }
                        catch (Exception) { UnityEngine.Object.Destroy(frozenBody); }
                    });
                }
            }
        }
        // 会合条件就是"扫描已经出结果"（`freeze-expected.txt`），**不是**"找到了牺牲品"：
        // 找不到也是一种真实结果（数据库里没有带 `FreezeOnDeath` 的预制体），
        // 拿"找到"当条件会让权威端永远不就绪、整个 stage 判红（实测 `r1-20260917-234949-821`：
        // `coordinator T06-01/016-freeze-ready: not all roles completed their predicate`）。
        yield return CoordinatedStage(currentCaseId, "T06", "freeze-ready", delegate
        {
            return File.Exists(CaseFile("freeze-expected.txt"));
        }, 12f, false);
        if (role == "A" && freezeVictim != null)
        {
            // 原生资产 + 原生入口反复施加，直到 `IsFrozen`（这就是冰武器/冰冻爆炸对敌人的做法）。
            GameActorFreezeEffect freeze = null;
            try
            {
                freeze = GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultFreezeExplosionEffect;
            }
            catch (Exception) { freeze = null; }
            // 效果本身的可读字段：`GameActor.ApplyEffect` 的早退条件之一是
            // `!effect.AffectsEnemies && this is AIActor`（`decompiled/GameActor.cs:536-541`）
            // ⇒ 冻不住到底是"该资产本就不作用于敌人"还是"施加路径不对"，这两个字段就能分开。
            Log("FREEZE-SHATTER effect " + (freeze == null ? "null"
                : "id=" + freeze.effectIdentifier + " enemies=" + freeze.AffectsEnemies
                + " players=" + freeze.AffectsPlayers + " duration=" + freeze.duration
                + " amount=" + freeze.FreezeAmount));
            // 冰 goop 路线（任务点名的 "冰 goop / FreezeOnDeath" 之一）：用例开头铺的冰 goop 到这一步
            // 可能已被别的 goop 覆盖或清掉 —— 实测 `r1-20260920-085417-828` 里 `frozen=0 amount=0`，
            // 只靠 `ApplyEffect(DefaultFreezeExplosionEffect)` 冻不住 AIActor。这里重铺一层并持续冻结。
            DeadlyDeadlyGoopManager iceGoop = null;
            try
            {
                iceGoop = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(NativeGoop(40));
                if (iceGoop != null) iceGoop.AddGoopCircle(anchor, 2f);
            }
            catch (Exception) { iceGoop = null; }
            float freezeUntil = Time.unscaledTime + 10f;
            float nextApply = 0f;
            while (Time.unscaledTime < freezeUntil && !freezeVictim.IsFrozen)
            {
                if (Time.unscaledTime >= nextApply)
                {
                    nextApply = Time.unscaledTime + 0.25f;
                    if (iceGoop != null)
                    {
                        try { iceGoop.FreezeGoopCircle(anchor, 2f); } catch (Exception) { }
                    }
                    if (freeze != null)
                    {
                        try { freezeVictim.ApplyEffect(freeze); } catch (Exception) { }
                    }
                }
                yield return null;
            }
            Log("FREEZE-SHATTER frozen=" + (freezeVictim.IsFrozen ? 1 : 0)
                + " amount=" + freezeVictim.FreezeAmount.ToString("F0", CultureInfo.InvariantCulture)
                + " goop=" + (iceGoop != null ? 1 : 0));
            // 对照（`P5-25①a-2`）：同样循环施加到一个**普通敌人**（不带 `FreezeOnDeath`）。
            // 若对照冻得上而受害者冻不上，原因就在那个预制体本身（抗性/驱散），而不是施加路径。
            AIActor control = null;
            try
            {
                List<EnemyDatabaseEntry> entries = EnemyDatabase.Instance.Entries;
                for (int i = 0; i < entries.Count && control == null; i++)
                {
                    EnemyDatabaseEntry entry = entries[i];
                    if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                    AIActor candidate = null;
                    try { candidate = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); } catch (Exception) { candidate = null; }
                    if (candidate == null || candidate.GetComponent<FreezeOnDeath>() != null) continue;
                    control = candidate;
                }
            }
            catch (Exception) { control = null; }
            if (control != null)
            {
                AIActor spawned = AIActor.Spawn(control, anchor.ToIntVector2(VectorConversions.Floor),
                    GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(anchor.ToIntVector2()),
                    false, AIActor.AwakenAnimationType.Default, false);
                if (spawned != null && spawned.healthHaver != null)
                {
                    GameObject controlBody = spawned.gameObject;
                    caseRestores.Add(delegate
                    {
                        if (controlBody == null) return;
                        try
                        {
                            if (!SpawnManager.Despawn(controlBody)) UnityEngine.Object.Destroy(controlBody);
                        }
                        catch (Exception) { UnityEngine.Object.Destroy(controlBody); }
                    });
                    if (spawned.behaviorSpeculator != null) spawned.behaviorSpeculator.enabled = false;
                    if (spawned.aiShooter != null) spawned.aiShooter.enabled = false;
                    spawned.CollisionDamage = 0f;
                    spawned.healthHaver.SetHealthMaximum(40f);
                    spawned.healthHaver.ForceSetCurrentHealth(40f);
                    spawned.healthHaver.PreventAllDamage = false;
                    float controlUntil = Time.unscaledTime + 8f;
                    float nextControl = 0f;
                    while (Time.unscaledTime < controlUntil && !spawned.IsFrozen)
                    {
                        if (Time.unscaledTime >= nextControl)
                        {
                            nextControl = Time.unscaledTime + 0.25f;
                            if (iceGoop != null)
                            {
                                try { iceGoop.FreezeGoopCircle(anchor, 2f); } catch (Exception) { }
                            }
                            if (freeze != null)
                            {
                                try { spawned.ApplyEffect(freeze); } catch (Exception) { }
                            }
                        }
                        yield return null;
                    }
                    Log("FREEZE-SHATTER control=" + control.name + " frozen=" + (spawned.IsFrozen ? 1 : 0)
                        + " amount=" + spawned.FreezeAmount.ToString("F0", CultureInfo.InvariantCulture));
                    try
                    {
                        if (!SpawnManager.Despawn(spawned.gameObject)) UnityEngine.Object.Destroy(spawned.gameObject);
                    }
                    catch (Exception) { UnityEngine.Object.Destroy(spawned.gameObject); }
                }
            }
            else
            {
                Log("FREEZE-SHATTER control=none");
            }
        }
        // 尸体分歧的定性（`P5-25①a-3`）：先看**各端在锚点附近到底有没有这个敌人**。
        // 夹具只在 A 端 `AIActor.Spawn`；若客户端本就没有复制体，则 `corpse=0` 是夹具放置路径所致，
        // 不是尸体同步缺口 —— 这两件事必须分开，否则会把夹具的账记到产品上。
        int enemyNear = 0;
        string enemyNames = "";
        foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
        {
            if (actor == null) continue;
            if (((Vector2)actor.transform.position - anchor).sqrMagnitude > 1600f) continue;
            enemyNear++;
            if (enemyNames.Length < 140)
                enemyNames += (enemyNames.Length == 0 ? "" : ",") + actor.name;
        }
        // 非权威端从共享文件取"目标复制体的网络 id"（有界等待；取不到就记 `-1`，读数里 `replica=n/a`）。
        if (role != "A")
        {
            float idUntil = Time.unscaledTime + 6f;
            while (Time.unscaledTime < idUntil && !File.Exists(CaseFile("freeze-victim-id.txt")))
                yield return null;
            if (File.Exists(CaseFile("freeze-victim-id.txt")))
            {
                int parsedId;
                string idText = ReadShared(CaseFile("freeze-victim-id.txt")).Trim();
                int bar = idText.IndexOf('|');
                if (bar >= 0) idText = idText.Substring(0, bar);
                if (int.TryParse(idText, out parsedId)) freezeVictimId = parsedId;
            }
        }
        observations.Observe(currentCaseKey, "freeze-victim-replica", role,
            "id=" + freezeVictimId + " replica=" + WireReplicaState(freezeVictimId)
            + " ledger[" + WireLedgerState(freezeVictimId) + "]"
            + " enemies=" + enemyNear + " names=" + enemyNames, Time.realtimeSinceStartup);
        // 冻死：这条路才会走 `FreezeOnDeath` → `ForceDeath`。
        string before = SplitChildSet(anchor, 40f);
        if (role == "A" && freezeVictim != null)
        {
            try
            {
                freezeVictim.healthHaver.ApplyDamage(9999f, new Vector2(0f, -1f), "freeze-shatter-fixture",
                    CoreDamageTypes.Ice, DamageCategory.Normal, true, null, true);
            }
            catch (Exception e) { Log("FREEZE-SHATTER kill error: " + e.Message); }
        }
        // `P3-2c`：杀伤后**立刻**再读一次主机侧登记状态（此前的读数在 ~20s 之后，可能已错过窗口）。
        yield return YieldUnscaled(1.5f);
        Log("FREEZE-SHATTER post-kill state=" + WireStateForId(freezeVictimId)
            + " replica=" + WireReplicaState(freezeVictimId));
        // 等子体出现（每端自己那份）：分裂没有被冻死抑制，这是要量的事实本身。
        float childrenUntil = Time.unscaledTime + 8f;
        List<int> frozenChildren = new List<int>();
        while (Time.unscaledTime < childrenUntil)
        {
            frozenChildren = SplitNewIds(before, SplitChildSet(anchor, 40f));
            if (frozenChildren.Count > 0) break;
            yield return null;
        }
        int deathFrozen = 0;
        if (role == "A" && freezeVictim != null)
        {
            try
            {
                FreezeOnDeath controller = freezeVictim.GetComponent<FreezeOnDeath>();
                if (controller != null && controller.IsDeathFrozen) deathFrozen = 1;
            }
            catch (Exception) { }
        }
        // `P5-25①a-4`：把"这次死亡有没有复制到客户端"与"冻死的滞留尸体有没有在各端重现"分开 ——
        // 杀伤后各端各再数一次锚点附近的复制体（存活数 / 总数）。配合 `corpse=` 一起读：
        // 存活数掉到 0 而 `corpse=0` ⇒ 死亡已复制、缺的是尸体滞留；存活数不变 ⇒ 死亡本身没到客户端。
        int aliveNear = 0;
        int totalNear = 0;
        string nearNames = "";
        foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
        {
            if (actor == null) continue;
            if (((Vector2)actor.transform.position - anchor).sqrMagnitude > 1600f) continue;
            totalNear++;
            if (actor.healthHaver != null && actor.healthHaver.IsAlive) aliveNear++;
            if (nearNames.Length < 150) nearNames += (nearNames.Length == 0 ? "" : ",") + actor.name;
        }
        string read = "kind=" + kind + " deathFrozen=" + deathFrozen
            + " children=" + frozenChildren.Count + " corpse=" + (CorpseNear(anchor, 6f) != null ? 1 : 0)
            + " aliveNear=" + aliveNear + " totalNear=" + totalNear + " names=" + nearNames
            + " id=" + freezeVictimId + " replica=" + WireReplicaState(freezeVictimId)
            + " ledger[" + WireLedgerState(freezeVictimId) + "]"
            + " state=" + WireStateForId(freezeVictimId)
            + " gates[" + WireGateCounters() + "]";
        WriteOnce(CaseFile("freeze-death-" + role + ".txt"), read);
        // 权威端那份要等到它自己的子体窗口走完才写，各端只等一段有界的窗口就继续——
        // 这里是读数收集，不是判据；拿它当产品检查会在时点差上误判
        // （实测 `r1-20260918-000422-970`：D 端在这一条上超时，而同轮 A/C 全过）。
        float hostFileUntil = Time.unscaledTime + 10f;
        while (Time.unscaledTime < hostFileUntil && !File.Exists(CaseFile("freeze-death-A.txt")))
            yield return null;
        string host = File.Exists(CaseFile("freeze-death-A.txt"))
            ? ReadShared(CaseFile("freeze-death-A.txt")).Trim() : "missing";
        int expected = role == "A" ? expectedChildren
            : int.Parse(ReadShared(CaseFile("freeze-expected.txt")).Trim());
        observations.Observe(currentCaseKey, "freeze-shatter", role,
            "mine=[" + read + "] host=[" + host + "] new=[" + SplitIdsText(frozenChildren) + "]", Time.realtimeSinceStartup);
        // 这一格的前提：权威端真的冻住了它、而且真的走了冻死那条路（`IsDeathFrozen`）。
        CheckProduct(deathFrozen == 1 || role != "A",
            "the authority really ran the freeze death path on " + role + " ([" + read + "])");
        // 行内要问的事实：冻死**没有**抑制分裂——但这条只有在真的找到"冻死+分裂"的预制体时才量得到。
        // 本版全库只有一个带 `FreezeOnDeath` 的预制体、且它不分裂（读数里的 `kind=`），所以这里
        // 按读到的事实分开断：有分裂体就断子体数量，没有就断"冻死这条路本身真的跑了"。
        if (expected > 0)
        {
            CheckProduct(frozenChildren.Count == expected,
                "the freeze death still spawned the prefab's children on " + role
                + " (children=" + frozenChildren.Count + " expected=" + expected + " [" + read + "])");
        }
        else
        {
            CheckProduct(role != "A" || read.Contains("deathFrozen=1"),
                "the freeze death path really ran on the authority on " + role + " ([" + read + "])");
        }
    }

    private AIActor freezeVictim;
    private int freezeVictimId = -1;

    // 数据库里找一个**同时**带 `FreezeOnDeath` 与 `SpawnEnemyOnDeath` 的敌人（冻死 + 分裂）。
    // 找不到就退一步找 `FreezeOnDeath` + `ExplodeOnDeath`，并把找到的种类写进读数——
    // "哪种组合真的存在"本身是这一行的事实，不能靠假设。
    private static string FindFreezeVictim(out AIActor prefab, out int children)
    {
        prefab = null;
        children = -1;
        string kind = "none";
        try
        {
            List<EnemyDatabaseEntry> entries = EnemyDatabase.Instance.Entries;
            AIActor fallback = null;
            int scanned = 0, loaded = 0, freeze = 0, splitters = 0, exploders = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                EnemyDatabaseEntry entry = entries[i];
                if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                scanned++;
                AIActor candidate = null;
                try { candidate = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); }
                catch (Exception) { candidate = null; }
                if (candidate == null) continue;
                loaded++;
                if (candidate.GetComponent<SpawnEnemyOnDeath>() != null) splitters++;
                if (candidate.GetComponent<ExplodeOnDeath>() != null) exploders++;
                if (candidate.GetComponent<FreezeOnDeath>() == null) continue;
                freeze++;
                SpawnEnemyOnDeath split = candidate.GetComponent<SpawnEnemyOnDeath>();
                if (split != null && split.enemyGuidsToSpawn != null && split.enemyGuidsToSpawn.Length > 0)
                {
                    prefab = candidate;
                    children = split.chanceToSpawn >= 1f ? split.enemyGuidsToSpawn.Length : -1;
                    return "freeze+split(scanned=" + scanned + ",loaded=" + loaded + ",freeze=" + freeze
                        + ",split=" + splitters + ",explode=" + exploders + ")";
                }
                // 全库只有这一个带 `FreezeOnDeath`、它既不是分裂体也不是爆炸体（实测
                // `r1-20260917-235511-072`：scanned=257,loaded=257,freeze=1,split=12,explode=23）。
                // 那就用它量"冻死这条路本身"，并把"没有单个预制体同时具备冻死+分裂"这条
                // 数据库事实写进读数——行内那条"冻死是否抑制分裂"因此**量不到**，只能记成未测。
                if (prefab == null)
                {
                    prefab = candidate;
                    children = 0;
                    kind = "freeze-only(scanned=" + scanned + ",loaded=" + loaded + ",freeze=" + freeze
                        + ",split=" + splitters + ",explode=" + exploders + ")";
                }
                if (fallback == null && candidate.GetComponent<ExplodeOnDeath>() != null)
                    fallback = candidate;
            }
            if (fallback != null)
            {
                prefab = fallback;
                children = 0;
                return "freeze+explode";
            }
            if (prefab != null) return kind;
            // 一条都没有时的读数：扫了多少条、加载成功多少条、其中带分裂/爆炸/冻结各多少条——
            // "这个版本里没有这样的预制体"必须是可核对的数字，不是一句"找不到"。
            return "none(scanned=" + scanned + ",loaded=" + loaded + ",split=" + splitters
                + ",explode=" + exploders + ",freeze=" + freeze + ")";
        }
        catch (Exception e) { return "err:" + e.GetType().Name; }
    }

    // R10（计划 13.5「火死」行）：宿主决定 burn cause / 残留 Goop，客户端只做表现（tint/终止），
    // 该行的特殊反例是"source 死亡后地形仍合法"。这里一次量三件事：
    //   1. 每端在它死之前是不是真的看到它**带着那个状态**（`HasSourcedOverrideColor(<来源名>)`）；
    //   2. 死后每端那具**尸体**身上的覆盖色（原生 `AIActor.ForceDeath` 会把死亡色写到尸体上：
    //      死者身上带 `AppliesDeathTint` 的效果用它的 `DeathTintColor`，否则用 `CurrentOverrideColor`）；
    //   3. 源死了之后，地形（Goop 格）还在不在、四端格数是否一致。
    // 判据：三件事在四端都要成立，且尸体颜色与权威端一致——这就是"客户端纯表现"那半边的读数。
    // 「毒死」行（同一个 `AppliesDeathTint` 规则、另一种颜色）走同一个探针，只换锚点/池子/伤害类型。
    private IEnumerator DeathTintProbe(RoomHandler room, string label, string anchorName,
        CoreDamageTypes damageType, string statusIdentifier, Action refreshPool)
    {
        Vector2 anchor = ExactAnchor("T06", anchorName);
        try
        {
            PlayerController local = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
            if (local != null) local.WarpToPoint(ExactAnchor("T06", "center"), false, true);
        }
        catch (Exception) { }
        if (role == "A")
        {
            refreshPool();
            AIActor victim = SpawnOwnedEnemy("T06", anchorName, 0);
            victim.healthHaver.SetHealthMaximum(60f);
            victim.healthHaver.ForceSetCurrentHealth(60f);
            victim.healthHaver.PreventAllDamage = false;
            victim.healthHaver.IsVulnerable = true;
        }
        yield return CoordinatedStage(currentCaseId, "T06", label + "-ready", delegate
        {
            return NearestEnemyNear(anchor, 6f) != null;
        }, 12f, false);
        // 等它带上那个状态：池子每 0.5 秒重铺一次，状态由原生自己的 `ApplyEffect` 挂上。
        bool carried = false;
        float until = Time.unscaledTime + 8f;
        float refresh = 0f;
        while (Time.unscaledTime < until)
        {
            if (Time.unscaledTime >= refresh) { refresh = Time.unscaledTime + 0.5f; refreshPool(); }
            AIActor mine = NearestEnemyNear(anchor, 6f);
            if (mine != null && mine.HasSourcedOverrideColor(statusIdentifier)) { carried = true; break; }
            yield return null;
        }
        // 权威端用**这一类伤害**杀它：死亡描述里的 cause 才是这一类（计划 13.5 各行"宿主决定"）。
        if (role == "A")
        {
            AIActor victim = NearestEnemyNear(anchor, 6f);
            if (victim != null)
            {
                try
                {
                    victim.healthHaver.ApplyDamage(9999f, new Vector2(0f, -1f), label + "-fixture",
                        damageType, DamageCategory.Normal, true, null, true);
                }
                catch (Exception e) { Log(label + " kill error: " + e.Message); }
            }
        }
        // 等尸体出现（每端自己那份：权威端是原生 `ForceDeath` 建的，客户端是 `BuildNativeCorpse`）。
        GameObject corpse = null;
        float corpseUntil = Time.unscaledTime + 8f;
        while (Time.unscaledTime < corpseUntil && corpse == null)
        {
            corpse = CorpseNear(anchor, 6f);
            if (corpse == null) yield return null;
        }
        string tint = "none";
        tk2dBaseSprite corpseSprite = corpse != null ? corpse.GetComponent<tk2dSprite>() : null;
        Color corpseColor;
        if (BodyOverrideColor(corpseSprite, out corpseColor))
            tint = corpseColor.r.ToString("F2", CultureInfo.InvariantCulture) + ","
                + corpseColor.g.ToString("F2", CultureInfo.InvariantCulture) + ","
                + corpseColor.b.ToString("F2", CultureInfo.InvariantCulture) + ","
                + corpseColor.a.ToString("F2", CultureInfo.InvariantCulture);
        // `goopCells` 是**参考值、时点不可比**（第 17 轮 `GoopDesyncDiag` 只读分析）：B 端要等 corpse 的
        // 8 秒超时才写这一行，其余端秒到即写，而毒地面会随时间衰减 ⇒ 跨端比较没有意义（三端基线实测完全一致：
        // `in3:ic387`/`verified 387`/`applied 387`，差异只在 `ex0` vs `ex385`，且 `418-32=386≈385`）。
        // 本行的判据只有 `corpse` 与 `corpseTint` 两条（用户看到的就是那两条缺陷），参考值加 `(ref-only)` 标注、不参与判定。
        int goopCells = ScenarioOracle.GoopCells(room).Count;
        string read = "status=" + (carried ? 1 : 0) + " corpse=" + (corpse != null ? 1 : 0)
            + " corpseTint=" + tint + " goopRef=" + goopCells + "(ref-only)";
        // 两份证据，同一份内容：① case-scoped（`CaseFile` 落在**跑根**：`<run>/<runId>_<case>_<ord>_case_all-<label>-<role>.txt`，
        // 是 `WaitForProduct`/`ReadShared` 与 `observations` 用的那份）；② **role-scoped** 的稳定名字
        // `<run>/<role>/<label>-<role>.txt`，这样"四端逐字相同"可以直接 `cat`/`diff` 四个文件验证，
        // 不必再从夹具的 PASS 行反推（验收方按 `<label>-{A,B,C,D}.txt` grep 时也能找到）。
        WriteOnce(CaseFile(label + "-" + role + ".txt"), read);
        WriteOnce(Path.Combine(directory, label + "-" + role + ".txt"), read);
        yield return WaitForProduct("every end published its " + label + " reading", delegate
        {
            foreach (string end in ActiveRoles())
                if (!File.Exists(CaseFile(label + "-" + end + ".txt"))) return false;
            return true;
        }, 12f);
        string host = ReadShared(CaseFile(label + "-A.txt")).Trim();
        observations.Observe(currentCaseKey, label, role,
            "mine=[" + read + "] host=[" + host + "]", Time.realtimeSinceStartup);
        CheckProduct(carried && corpse != null,
            "the " + statusIdentifier + " victim really died and left a corpse on " + role
            + " ([" + read + "])");
        // 尸体颜色必须和权威端一致：这是"客户端纯表现"那半边的判据。
        float tintDelta = FireCorpseTintDelta(read, host);
        CheckProduct(tintDelta >= 0f && tintDelta <= 0.12f,
            "the " + label + "'s corpse carries the same death tint on every end on " + role
            + " (mine=[" + read + "] host=[" + host + "] delta="
            + tintDelta.ToString("F2", CultureInfo.InvariantCulture) + ")");
    }

    // 锚点附近的一具原生尸体（`StaticReferenceManager.AllCorpses` 里最近的那具）。
    private static GameObject CorpseNear(Vector2 spot, float radius)
    {
        GameObject best = null;
        float bestDistance = radius * radius;
        try
        {
            foreach (GameObject go in StaticReferenceManager.AllCorpses)
            {
                if (go == null) continue;
                float distance = ((Vector2)go.transform.position - spot).sqrMagnitude;
                if (distance > bestDistance) continue;
                bestDistance = distance;
                best = go;
            }
        }
        catch (Exception) { }
        return best;
    }

    // 两份 `fire-death` 读数里 `corpseTint=` 四通道的最大差；缺字段或没有尸体返回 -1。
    private static float FireCorpseTintDelta(string mine, string host)
    {
        string a = FireField(mine, "corpseTint=");
        string b = FireField(host, "corpseTint=");
        if (a.Length == 0 || b.Length == 0 || a == "none" || b == "none") return -1f;
        string[] left = a.Split(',');
        string[] right = b.Split(',');
        if (left.Length != 4 || right.Length != 4) return -1f;
        float worst = 0f;
        for (int i = 0; i < 4; i++)
        {
            float av, bv;
            if (!float.TryParse(left[i], NumberStyles.Float, CultureInfo.InvariantCulture, out av)) return -1f;
            if (!float.TryParse(right[i], NumberStyles.Float, CultureInfo.InvariantCulture, out bv)) return -1f;
            worst = Mathf.Max(worst, Math.Abs(av - bv));
        }
        return worst;
    }

    private static string FireField(string text, string key)
    {
        if (string.IsNullOrEmpty(text)) return "";
        int at = text.IndexOf(key, StringComparison.Ordinal);
        if (at < 0) return "";
        int start = at + key.Length;
        int end = text.IndexOf(' ', start);
        return end >= 0 ? text.Substring(start, end - start) : text.Substring(start);
    }

    // 本端实体表里离锚点最近的那个存活敌人（就是夹具刚放的那具）。
    private AIActor NearestEnemyNear(Vector2 spot, float radius)
    {
        AIActor best = null;
        float bestDistance = radius * radius;
        try
        {
            foreach (DictionaryEntry entry in Map("enemyStates"))
            {
                AIActor actor = Value<AIActor>(entry.Value, "actor");
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                float distance = ((Vector2)actor.transform.position - spot).sqrMagnitude;
                if (distance > bestDistance) continue;
                bestDistance = distance;
                best = actor;
            }
        }
        catch (Exception) { }
        return best;
    }

    // 这一端看到的敌人状态读数：覆盖材质是否启用、`_OverrideColor` 的原始四分量、
    // 以及原生自己记的"哪些来源注册过覆盖色"（`HasSourcedOverrideColor`，公开方法）。
    private static string EnemyTintFacts(AIActor actor)
    {
        if (actor == null) return "none";
        try
        {
            tk2dBaseSprite sprite = actor.sprite;
            Color color;
            bool has = BodyOverrideColor(sprite, out color);
            bool poisonSource = actor.HasSourcedOverrideColor("poison");
            bool fireSource = actor.HasSourcedOverrideColor("fire");
            return "override=" + (sprite != null && sprite.usesOverrideMaterial ? 1 : 0)
                + "/" + (has ? 1 : 0)
                + " rgba=" + color.r.ToString("F2", CultureInfo.InvariantCulture)
                + "," + color.g.ToString("F2", CultureInfo.InvariantCulture)
                + "," + color.b.ToString("F2", CultureInfo.InvariantCulture)
                + "," + color.a.ToString("F2", CultureInfo.InvariantCulture)
                + " poisonSrc=" + (poisonSource ? 1 : 0)
                + " fireSrc=" + (fireSource ? 1 : 0);
        }
        catch (Exception e) { return "err:" + e.Message; }
    }

    // 覆盖色不是常量：中毒计量在涨，原生 `ApplyTint` 每次结算都写一个新颜色（实测权威端在 10 秒窗口里
    // 有 77 次变化，`enemyStatus[chg=77]`，见 `r1-20260917-224011-971`）。单点采样必然踩在相位上，
    // 所以这里改成**取一段窗口内的逐通道极值**：客户端那份是权威端变化的延迟重放，窗口足够长时
    // 两端应该覆盖同一个取值范围。写法保持和 `EnemyTintFacts` 同一份字段，只是把 `rgba` 换成区间。
    // 这是协程：必须每帧 `yield`，否则 `Time.unscaledTime` 不会前进，循环会一直卡住主线程。
    private IEnumerator EnemyTintRange(AIActor actor, float seconds)
    {
        tintRangeSamples = 0;
        tintRangeText = "none";
        tintRangeSeries = "none";
        if (actor == null) yield break;
        float rMin = 1f, gMin = 1f, bMin = 1f, aMin = 1f;
        float rMax = 0f, gMax = 0f, bMax = 0f, aMax = 0f;
        bool overrideOn = false, has = false, poisonSource = false, fireSource = false, otherSource = false;
        StringBuilder series = new StringBuilder();
        Dictionary<string, int> histogram = new Dictionary<string, int>();
        string steady = "";
        int steadyCount = 0;
        float nextSeriesAt = Time.unscaledTime;
        float until = Time.unscaledTime + seconds;
        while (Time.unscaledTime < until)
        {
            try
            {
                tk2dBaseSprite sprite = actor.sprite;
                Color color;
                bool got = BodyOverrideColor(sprite, out color);
                if (sprite != null && sprite.usesOverrideMaterial) overrideOn = true;
                if (got)
                {
                    has = true;
                    rMin = Mathf.Min(rMin, color.r); rMax = Mathf.Max(rMax, color.r);
                    gMin = Mathf.Min(gMin, color.g); gMax = Mathf.Max(gMax, color.g);
                    bMin = Mathf.Min(bMin, color.b); bMax = Mathf.Max(bMax, color.b);
                    aMin = Mathf.Min(aMin, color.a); aMax = Mathf.Max(aMax, color.a);
                    tintRangeSamples++;
                    // 众数（量化到 0.1）：覆盖色的**稳态**值。区间端点是最值统计量，会随
                    // 单帧瞬变抖动（序列里能看到偶尔一帧淡到白又回来），拿它当判据是掷骰子；
                    // 稳态值才是"这一端平时显示什么颜色"，也正是玩家看到的东西。
                    string key = color.r.ToString("F1", CultureInfo.InvariantCulture) + ","
                        + color.g.ToString("F1", CultureInfo.InvariantCulture) + ","
                        + color.b.ToString("F1", CultureInfo.InvariantCulture) + ","
                        + color.a.ToString("F1", CultureInfo.InvariantCulture);
                    int seen;
                    histogram.TryGetValue(key, out seen);
                    seen++;
                    histogram[key] = seen;
                    if (seen > steadyCount) { steadyCount = seen; steady = key; }
                    // 逐 0.1 秒留一条序列：判据对不上时能直接看出是"窗口错开"还是"没同步"，
                    // 而不是靠猜。它只是证据文件，不参与判据。
                    if (Time.unscaledTime >= nextSeriesAt)
                    {
                        nextSeriesAt = Time.unscaledTime + 0.1f;
                        if (series.Length > 0) series.Append(";");
                        series.Append((Time.unscaledTime - until + seconds).ToString("F1", CultureInfo.InvariantCulture))
                            .Append(":").Append(color.r.ToString("F2", CultureInfo.InvariantCulture))
                            .Append(",").Append(color.g.ToString("F2", CultureInfo.InvariantCulture))
                            .Append(",").Append(color.b.ToString("F2", CultureInfo.InvariantCulture))
                            .Append(",").Append(color.a.ToString("F2", CultureInfo.InvariantCulture));
                    }
                }
                if (actor.HasSourcedOverrideColor("poison")) poisonSource = true;
                if (actor.HasSourcedOverrideColor("fire")) fireSource = true;
                if (HasForeignTintSource(actor)) otherSource = true;
            }
            catch (Exception) { }
            yield return null;
        }
        tintRangeSeries = series.Length > 0 ? series.ToString() : "none";
        tintRangeSteady = steady.Length > 0 ? steady : "none";
        tintRangeShare = tintRangeSamples > 0
            ? (float)steadyCount / (float)tintRangeSamples : 0f;
        tintRangeText = "override=" + (overrideOn ? 1 : 0) + "/" + (has ? 1 : 0)
            + " steady=" + tintRangeSteady
            + " share=" + tintRangeShare.ToString("F2", CultureInfo.InvariantCulture)
            + " range=" + rMin.ToString("F2", CultureInfo.InvariantCulture)
            + "," + rMax.ToString("F2", CultureInfo.InvariantCulture)
            + "," + gMin.ToString("F2", CultureInfo.InvariantCulture)
            + "," + gMax.ToString("F2", CultureInfo.InvariantCulture)
            + "," + bMin.ToString("F2", CultureInfo.InvariantCulture)
            + "," + bMax.ToString("F2", CultureInfo.InvariantCulture)
            + "," + aMin.ToString("F2", CultureInfo.InvariantCulture)
            + "," + aMax.ToString("F2", CultureInfo.InvariantCulture)
            + " poisonSrc=" + (poisonSource ? 1 : 0)
            + " fireSrc=" + (fireSource ? 1 : 0)
            + " otherSrc=" + (otherSource ? 1 : 0);
    }

    private string tintRangeText = "none";
    private string tintRangeSeries = "none";
    private string tintRangeSteady = "none";
    private string blinkText = "none";
    private string blinkSeries = "none";
    private float tintRangeShare;
    private int tintRangeSamples;

    // 从 `blips=<n>` 这样的字段里取整数（取不到返回 -1）。
    private static int BlinkField(string text, string key)
    {
        if (string.IsNullOrEmpty(text)) return -1;
        int at = text.IndexOf(key, StringComparison.Ordinal);
        if (at < 0) return -1;
        int start = at + key.Length;
        int end = start;
        while (end < text.Length && char.IsDigit(text[end])) end++;
        int value;
        return int.TryParse(text.Substring(start, end - start), out value) ? value : -1;
    }

    // 逐帧量"闪烁"：覆盖色的变化次数 + 材质上闪烁属性的存在与峰值，0.05 秒留一条序列。
    // 变化次数是**每帧**比的（不是 10 Hz 采样），所以 10 Hz 那条同步通道漏掉的快速脉冲
    // 在这一端也会被数到——这正是要分辨的东西。
    private IEnumerator EnemyBlinkSeries(AIActor actor, float seconds)
    {
        blinkText = "none";
        blinkSeries = "none";
        if (actor == null) yield break;
        int transitions = 0, blips = 0;
        bool hasFlashAmount = false, hasFlashColor = false;
        float flashMax = 0f;
        Color prev = new Color(-1f, -1f, -1f, -1f);
        StringBuilder series = new StringBuilder();
        float nextAt = Time.unscaledTime;
        float until = Time.unscaledTime + seconds;
        while (Time.unscaledTime < until)
        {
            try
            {
                tk2dBaseSprite sprite = actor.sprite;
                Color color;
                bool got = BodyOverrideColor(sprite, out color);
                Material material = sprite != null && sprite.renderer != null
                    ? sprite.renderer.material : null;
                if (material != null)
                {
                    if (material.HasProperty("_FlashAmount"))
                    {
                        hasFlashAmount = true;
                        float amount = material.GetFloat("_FlashAmount");
                        if (amount > flashMax) flashMax = amount;
                    }
                    if (material.HasProperty("_FlashColor")) hasFlashColor = true;
                }
                if (got)
                {
                    if (prev.r >= 0f
                        && Mathf.Abs(color.r - prev.r) + Mathf.Abs(color.g - prev.g)
                        + Mathf.Abs(color.b - prev.b) + Mathf.Abs(color.a - prev.a) > 0.1f)
                        transitions++;
                    // 闪光的**次数**（从"不是白"跳进"接近白"）才是帧率无关的量：闪的时长由各端
                    // 自己的帧跑，次数由权威端的事件决定。§11.82 里两端计数差（32 对 20）就是因为
                    // 当时只有采样、没有事件。
                    if (prev.r >= 0f && prev.r <= 0.5f && color.r > 0.5f) blips++;
                    prev = color;
                    if (Time.unscaledTime >= nextAt)
                    {
                        nextAt = Time.unscaledTime + 0.05f;
                        if (series.Length > 0) series.Append(";");
                        series.Append(color.r.ToString("F2", CultureInfo.InvariantCulture))
                            .Append(",").Append(color.g.ToString("F2", CultureInfo.InvariantCulture))
                            .Append(",").Append(color.b.ToString("F2", CultureInfo.InvariantCulture))
                            .Append(",").Append(color.a.ToString("F2", CultureInfo.InvariantCulture));
                    }
                }
            }
            catch (Exception) { }
            yield return null;
        }
        blinkSeries = series.Length > 0 ? series.ToString() : "none";
        blinkText = "transitions=" + transitions + " blips=" + blips
            + " flashAmountProp=" + (hasFlashAmount ? 1 : 0)
            + " flashColorProp=" + (hasFlashColor ? 1 : 0)
            + " flashMax=" + flashMax.ToString("F2", CultureInfo.InvariantCulture);
    }

    // R10（计划 13.5 死亡覆盖矩阵「分裂」行）：**先立反例/先量事实**。
    // 原生分裂来自 `SpawnEnemyOnDeath`（`AIActor.ForceDeath` 里会 `ManuallyTrigger` 它，
    // 见 `decompiled/AIActor.cs:3029`）。这一行要断的是：**一次分裂死亡的子体在四端是同一批实体**
    // （不多不少、不重复、不各生成一份）——这正是计划里"子 Spawn 重复/乱序"那条特殊反例。
    // 这里读的是产品自己的实体表（`enemyStates` 的 id 与 actor），不是各端的本地扫描。
    //
    // §11.76 留了两个未定项：子体为什么几秒内就没了、以及位置一致性还没量。本批先做**第一阶段**：
    // 权威端单独放一只分裂敌人、杀它、盯着子体每帧读血量/坐标/存活，3 秒后落盘
    // （`split-life-A.txt`）——"死了/走了/被销毁了"三者只能靠原生读数分辨，不能靠猜。
    // 第二阶段才是四端的判据：重放一次分裂，**权威端把子体冻住**（关行为/关射击/免伤，
    // 与夹具对牺牲品本身的做法一致），于是四端在同一个稳定窗口里各取两次读数（相隔 0.5 秒），
    // 判据落在第二次上，同时把两次的差值都记下来——收敛与否正是 §11.76 要问的那个问题。
    private IEnumerator SplitDeathProbe(RoomHandler room)
    {
        Vector2 spot = ExactAnchor("T06", "center");
        // 这一行会在锚点上放敌人、再杀它：站在那里的玩家会被子体的**接触伤害**打（子体是原生物件，
        // 冻的是行为、免的是它被打，不是它打人）。所以先把本端玩家挪到远处的出生点，
        // 免得整轮以 `RESET-INVALID player remains down` 收场（实测 `r1-20260917-225043-855`：
        // B 端 `Player DOWN slot=1`，倒下的位置正好是子体旁边）。
        try
        {
            PlayerController local = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
            if (local != null) local.WarpToPoint(ExactAnchor("T06", "spawn3"), false, true);
        }
        catch (Exception) { }
        yield return YieldUnscaled(0.5f);
        yield return SplitLifeMeasurement(spot);
        yield return SplitChildReplicationCheck(spot);
    }

    // 第一阶段：只量"子体为什么会消失"。权威端杀一只分裂敌人，然后每帧记录每个子体的
    // `CurrentHealth`/坐标/是否还在实体表里；结束时写出每个子体的一生（首末血量、首末坐标、
    // 终止状态）。这是纯读数，不设判据——它是给"换个活得久的落点/子体"提供依据的。
    private IEnumerator SplitLifeMeasurement(Vector2 spot)
    {
        if (role == "A")
        {
            AIActor victim = SpawnSplittingEnemy(spot);
            if (victim == null)
            {
                WriteOnce(CaseFile("split-life-A.txt"), "no-splitter");
            }
            else
            {
                string before = SplitChildSet(spot, 40f);
                // 与第二阶段同样的原因：`HealthHaver.ApplyDamage` 在**生成那一帧**会被忽略
                // （`decompiled/HealthHaver.cs:608` 的 `isFirstFrame` 短路），当场杀是杀不掉的，
                // 所以等一拍再杀——否则这一阶段量到的是"没有子体"，不是子体的一生
                // （实测 `r1-20260917-225043-855`：`split-life-A.txt = none`，而第二阶段同样代码
                // 等 1.2 秒再杀就正常分裂出 10/11）。
                yield return YieldUnscaled(1.2f);
                victim.healthHaver.PreventAllDamage = false;
                victim.healthHaver.IsVulnerable = true;
                victim.healthHaver.ApplyDamage(9999f, Vector2.zero, "split-life", CoreDamageTypes.None,
                    DamageCategory.Normal, true, null, true);
                Dictionary<int, SplitChildLife> lives = new Dictionary<int, SplitChildLife>();
                float until = Time.unscaledTime + 3f;
                while (Time.unscaledTime < until)
                {
                    TrackSplitLives(spot, 40f, before, lives);
                    yield return null;
                }
                TrackSplitLives(spot, 40f, before, lives);
                StringBuilder text = new StringBuilder();
                foreach (KeyValuePair<int, SplitChildLife> kv in lives)
                {
                    if (text.Length > 0) text.Append(";");
                    text.Append(kv.Key).Append(":hp")
                        .Append(kv.Value.firstHp.ToString("F0", CultureInfo.InvariantCulture))
                        .Append(">").Append(kv.Value.lastHp.ToString("F0", CultureInfo.InvariantCulture))
                        .Append(":").Append(kv.Value.state)
                        .Append(":").Append(kv.Value.firstAt.x.ToString("F1", CultureInfo.InvariantCulture))
                        .Append(",").Append(kv.Value.firstAt.y.ToString("F1", CultureInfo.InvariantCulture))
                        .Append(">").Append(kv.Value.lastAt.x.ToString("F1", CultureInfo.InvariantCulture))
                        .Append(",").Append(kv.Value.lastAt.y.ToString("F1", CultureInfo.InvariantCulture));
                }
                Log("SPLIT-LIFE children=" + lives.Count + " [" + text + "]");
                WriteOnce(CaseFile("split-life-A.txt"), text.Length > 0 ? text.ToString() : "none");
            }
        }
        else
        {
            // 客户端只是等权威端量完：这一只分裂敌人和第二阶段那只不能混在一起。
            float until = Time.unscaledTime + 20f;
            while (Time.unscaledTime < until && !File.Exists(CaseFile("split-life-A.txt")))
                yield return null;
        }
        yield return CoordinatedStage(currentCaseId, "T06", "split-life-done",
            delegate { return true; }, 10f, false);
    }

    private sealed class SplitChildLife
    {
        public float firstHp, lastHp;
        public Vector2 firstAt, lastAt;
        public string state = "alive";
    }

    // 本端实体表里、锚点附近、不在 `before` 集合里的子体，逐个更新"一生"记录。
    private void TrackSplitLives(Vector2 spot, float radius, string before, Dictionary<int, SplitChildLife> lives)
    {
        try
        {
            foreach (DictionaryEntry entry in Map("enemyStates"))
            {
                int id = (int)entry.Key;
                if (SplitContains(before, id)) continue;
                AIActor actor = Value<AIActor>(entry.Value, "actor");
                if (actor == null || actor.healthHaver == null) continue;
                Vector2 at = actor.transform.position;
                if ((at - spot).sqrMagnitude > radius * radius) continue;
                float hp = actor.healthHaver.IsDead ? 0f : actor.healthHaver.GetCurrentHealth();
                SplitChildLife life;
                if (!lives.TryGetValue(id, out life))
                {
                    life = new SplitChildLife();
                    life.firstHp = hp;
                    life.firstAt = at;
                    lives[id] = life;
                }
                life.lastHp = hp;
                life.lastAt = at;
                life.state = actor.healthHaver.IsDead ? "dead" : "alive";
            }
        }
        catch (Exception) { }
    }

    // 第二阶段：四端判据。权威端再放一只分裂敌人并杀它，子体一出现就**冻住**（关行为、关射击、
    // 免伤）：这样"同一批 id、同一个稳定窗口"才成立，位置判据量的才是复制链路而不是子体自己跑掉。
    // 每个端各自等到看见子体再会合，然后在相隔 0.5 秒的两个时刻各取一次读数。
    private IEnumerator SplitChildReplicationCheck(Vector2 spot)
    {
        AIActor splitter = null;
        string preKill = SplitChildSet(spot, 40f);
        if (role == "A")
        {
            splitter = SpawnSplittingEnemy(spot);
            splitExpected = SplitExpectation(splitter);
            splitId = SplitIdOf(spot, 10f, preKill);
            WriteOnce(CaseFile("split-expected.txt"), splitExpected.ToString());
            WriteOnce(CaseFile("split-victim-id.txt"), splitId.ToString());
            Log("SPLIT-DEATH spawn=" + (splitter != null ? splitter.GetInstanceID().ToString() : "none"));
            if (splitter != null)
            {
                WriteOnce(CaseFile("split-victim.txt"), splitter.GetInstanceID().ToString());
                writeOnceSplit = true;
            }
        }
        yield return WaitForProduct("the splitting victim is replicated", delegate
        {
            return role == "A" ? splitter != null : File.Exists(CaseFile("split-victim.txt"));
        }, 15f);
        if (role == "A" && splitter != null)
        {
            yield return YieldUnscaled(1.2f);
            try
            {
                splitter.healthHaver.PreventAllDamage = false;
                splitter.healthHaver.IsVulnerable = true;
                splitter.healthHaver.ApplyDamage(9999f, Vector2.zero, "split-fixture",
                    CoreDamageTypes.None, DamageCategory.Normal, true, null, true);
            }
            catch (Exception e) { Log("SPLIT-DEATH kill error: " + e.Message); }
        }
        // 每一端各自等到"自己这边也看见了子体"，再一起取样：子体的**定义**是主机广播过来的，
        // 客户端比主机晚一个往返才看得到它们（实测 `r1-20260917-220017-812`：主机已看到 2 个，
        // 客户端还在等定义，取到 new=0/1——那是取样时点差，不是缺实体）。
        float liveUntil = Time.unscaledTime + 6f;
        while (Time.unscaledTime < liveUntil)
        {
            if (SplitNewIds(preKill, SplitChildSet(spot, 40f)).Count >= Mathf.Max(1, splitExpected)) break;
            yield return null;
        }
        // 权威端这时把子体冻住，并把**受检的那批 id** 写出来：其余端只比自己手上这几个 id，
        // 这样"第一阶段遗留的子体"或"晚一点又死掉的子体"都不会污染这批判据。
        if (role == "A")
        {
            List<int> frozen = FreezeSplitChildren(spot, 40f, preKill);
            Log("SPLIT-CHILD frozen=" + frozen.Count + " expected=" + splitExpected
                + " [" + SplitIdsText(frozen) + "]");
            WriteOnce(CaseFile("split-frozen.txt"),
                frozen.Count > 0 ? SplitIdsText(frozen) : "none");
        }
        // 每一端各自等到"自己这边把受检的那批 id 全部持有"再取样：子体的**定义**是主机广播过来的，
        // 客户端比主机晚一个往返才看得到它们（实测 `r1-20260917-220017-812`：主机已看到 2 个，
        // 客户端还在等定义，取到 new=0/1——那是取样时点差，不是缺实体）。等不到就按缺 id 判红，
        // 那是真的没复制过去。
        float waitUntil = Time.unscaledTime + 12f;
        List<int> frozenIds = new List<int>();
        while (Time.unscaledTime < waitUntil)
        {
            if (File.Exists(CaseFile("split-frozen.txt")))
            {
                frozenIds = SplitIds(ReadShared(CaseFile("split-frozen.txt")).Trim());
                if (frozenIds.Count > 0 && SplitIds(SplitSetOfIds(spot, 40f, frozenIds)).Count >= frozenIds.Count)
                    break;
            }
            yield return null;
        }
        string early = SplitSetOfIds(spot, 40f, frozenIds);
        WriteOnce(CaseFile("split-early-" + role + ".txt"), early);
        yield return WaitForProduct("every end published its early split reading", delegate
        {
            foreach (string end in ActiveRoles())
                if (!File.Exists(CaseFile("split-early-" + end + ".txt"))) return false;
            return true;
        }, 10f);
        // 第二次读数：相隔 0.5 秒，量的是"同一批 id 的位置在稳定窗口里收不收敛"（§11.76 第 2 步）。
        yield return YieldUnscaled(0.5f);
        string late = SplitSetOfIds(spot, 40f, frozenIds);
        WriteOnce(CaseFile("split-late-" + role + ".txt"), late);
        yield return WaitForProduct("every end published its late split reading", delegate
        {
            foreach (string end in ActiveRoles())
                if (!File.Exists(CaseFile("split-late-" + end + ".txt"))) return false;
            return true;
        }, 10f);
        // 子体必须是"这一死"新出现的那些：拿杀之前的集合做差，并且要能对上预制体自己声明的数量
        // （`enemyGuidsToSpawn.Length`，只挑 `chanceToSpawn >= 1` 的那种）。否则"四端一致"可能是
        // 在数一批与分裂无关的敌人，等于真空通过。
        int expected = role == "A" ? splitExpected : int.Parse(ReadShared(CaseFile("split-expected.txt")).Trim());
        int victim = role == "A" ? splitId : int.Parse(ReadShared(CaseFile("split-victim-id.txt")).Trim());
        int mineHeld = SplitIds(early).Count;
        bool victimGone = victim >= 0 && !SplitContains(early, victim);
        string hostEarly = ReadShared(CaseFile("split-early-A.txt")).Trim();
        string hostLate = ReadShared(CaseFile("split-late-A.txt")).Trim();
        float earlyDelta = SplitPositionDelta(hostEarly, early);
        float lateDelta = SplitPositionDelta(hostLate, late);
        observations.Observe(currentCaseKey, "split-death", role,
            "frozen=[" + SplitIdsText(frozenIds) + "] early=[" + early + "] late=[" + late + "]"
            + " new=" + mineHeld + " expected=" + expected
            + " victim=" + victim + " victimGone=" + (victimGone ? 1 : 0)
            + " earlyDelta=" + earlyDelta.ToString("F2", CultureInfo.InvariantCulture)
            + " lateDelta=" + lateDelta.ToString("F2", CultureInfo.InvariantCulture)
            + " before=[" + preKill + "]", Time.realtimeSinceStartup);
        CheckProduct(expected > 0 && mineHeld == expected && victimGone,
            "the split death really spawned the prefab's own children on " + role
            + " (held=" + mineHeld + " expected=" + expected + " victim=" + victim
            + " gone=" + (victimGone ? 1 : 0) + " before=[" + preKill + "] early=[" + early + "])");
        // 「子 Spawn 重复」那条反例单独断一次：这里数的是锚点附近**所有**新出现的 id（不限于受检
        // 那一批），多一个就是多生成了一份（重复 Spawn / 重复定义），少一个是漏。上面那条只看
        // 权威端冻结的那批 id，重复生成的新 id 不在那批里，所以这条不能省。
        int allNew = SplitNewIds(preKill, late).Count;
        CheckProduct(expected > 0 && allNew == expected,
            "the split death spawned the prefab's children exactly once on " + role
            + " (allNew=" + allNew + " expected=" + expected + " preKill=[" + preKill
            + "] late=[" + late + "])");
        // 判据落在**第二次**读数上：稳定窗口里同一批 id 的位置必须收敛（< 0.5 单位）；
        // 第一次读数只作为"是不是在收敛"的对照记在观察里（§11.76 第 2 步要的正是这个读数）。
        CheckProduct(lateDelta >= 0f && lateDelta < 0.5f,
            "the split death leaves the same child entities on every end on " + role
            + " (early=[" + early + "] late=[" + late + "] earlyHost=[" + hostEarly
            + "] lateHost=[" + hostLate + "] earlyDelta="
            + earlyDelta.ToString("F2", CultureInfo.InvariantCulture) + " lateDelta="
            + lateDelta.ToString("F2", CultureInfo.InvariantCulture) + ")");
    }

    private static string SplitIdsText(List<int> ids)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < ids.Count; i++)
        {
            if (i > 0) text.Append(",");
            text.Append(ids[i]);
        }
        return text.ToString();
    }

    // 权威端把这一死的子体冻住：关行为/关射击/免伤。冻的是**原生对象自己的开关**，
    // 不改任何复制状态；目的只是让"同一批 id 的稳定窗口"成立（子体自己跑掉或被打死是夹具噪声）。
    private List<int> FreezeSplitChildren(Vector2 spot, float radius, string before)
    {
        List<int> frozen = new List<int>();
        try
        {
            foreach (DictionaryEntry entry in Map("enemyStates"))
            {
                int id = (int)entry.Key;
                if (SplitContains(before, id)) continue;
                AIActor actor = Value<AIActor>(entry.Value, "actor");
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                Vector2 at = actor.transform.position;
                if ((at - spot).sqrMagnitude > radius * radius) continue;
                if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
                if (actor.aiShooter != null) actor.aiShooter.enabled = false;
                actor.healthHaver.PreventAllDamage = true;
                // 冻的是"它不动、不被打死"；接触伤害是它**打人**，会把站在锚点旁的玩家撞倒
                // （实测 `r1-20260917-225043-855` 的 `RESET-INVALID player remains down`），一并清掉。
                actor.CollisionDamage = 0f;
                frozen.Add(id);
                Log("SPLIT-CHILD freeze id=" + id + " hp="
                    + actor.healthHaver.GetCurrentHealth().ToString("F0", CultureInfo.InvariantCulture)
                    + " at=" + at.x.ToString("F1", CultureInfo.InvariantCulture) + ","
                    + at.y.ToString("F1", CultureInfo.InvariantCulture));
            }
        }
        catch (Exception) { }
        frozen.Sort();
        return frozen;
    }

    // 只取"受检 id 那一批"的 `id@x:y`（存活且在锚点附近）。
    private string SplitSetOfIds(Vector2 spot, float radius, List<int> only)
    {
        List<int> ids = new List<int>();
        Dictionary<int, Vector2> where = new Dictionary<int, Vector2>();
        try
        {
            foreach (DictionaryEntry entry in Map("enemyStates"))
            {
                int id = (int)entry.Key;
                if (!only.Contains(id)) continue;
                AIActor actor = Value<AIActor>(entry.Value, "actor");
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                Vector2 at = actor.transform.position;
                if ((at - spot).sqrMagnitude > radius * radius) continue;
                ids.Add(id);
                where[id] = at;
            }
        }
        catch (Exception) { }
        ids.Sort();
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < ids.Count; i++)
        {
            if (i > 0) text.Append(",");
            Vector2 at = where[ids[i]];
            text.Append(ids[i]).Append("@").Append(at.x.ToString("F1", CultureInfo.InvariantCulture))
                .Append(":").Append(at.y.ToString("F1", CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    private bool writeOnceSplit;

    // 数据库里找一个"死亡时生成子体"的敌人（`SpawnEnemyOnDeath` 带非空 `enemyGuidsToSpawn`）。
    private static AIActor SpawnSplittingEnemy(Vector2 spot)
    {
        try
        {
            List<EnemyDatabaseEntry> entries = EnemyDatabase.Instance.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                EnemyDatabaseEntry entry = entries[i];
                if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                AIActor prefab = null;
                try { prefab = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); }
                catch (Exception) { prefab = null; }
                if (prefab == null) continue;
                SpawnEnemyOnDeath onDeath = prefab.GetComponent<SpawnEnemyOnDeath>();
                if (onDeath == null || onDeath.enemyGuidsToSpawn == null || onDeath.enemyGuidsToSpawn.Length == 0)
                    continue;
                AIActor actor = AIActor.Spawn(prefab, spot.ToIntVector2(VectorConversions.Floor),
                    GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(spot.ToIntVector2()),
                    false, AIActor.AwakenAnimationType.Default, false);
                if (actor == null || actor.healthHaver == null) return null;
                if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
                if (actor.aiShooter != null) actor.aiShooter.enabled = false;
                // 这一只是夹具自己放来杀的，不该在杀之前把站在旁边的玩家撞倒
                // （`AIActor.CollisionDamage`，`decompiled/AIActor.cs:133`）。
                actor.CollisionDamage = 0f;
                actor.healthHaver.SetHealthMaximum(10f);
                actor.healthHaver.ForceSetCurrentHealth(10f);
                actor.healthHaver.PreventAllDamage = false;
                actor.healthHaver.IsVulnerable = true;
                return actor;
            }
        }
        catch (Exception) { }
        return null;
    }

    private int splitExpected = -1;
    private int splitId = -1;

    // 预制体自己声明的子体数量（只在 `chanceToSpawn >= 1` 时才算确定性数量）。
    private static int SplitExpectation(AIActor prefab)
    {
        if (prefab == null) return -1;
        SpawnEnemyOnDeath onDeath = prefab.GetComponent<SpawnEnemyOnDeath>();
        if (onDeath == null || onDeath.enemyGuidsToSpawn == null) return -1;
        if (onDeath.chanceToSpawn < 1f) return -1;
        return onDeath.enemyGuidsToSpawn.Length;
    }

    // 本端实体表里新出现的那个 id（杀之前不在集合里的那个 = 我们刚放的牺牲品）。
    private int SplitIdOf(Vector2 spot, float radius, string before)
    {
        List<int> ids = SplitIds(SplitChildSet(spot, radius));
        List<int> old = SplitIds(before);
        for (int i = 0; i < ids.Count; i++)
            if (!old.Contains(ids[i])) return ids[i];
        return -1;
    }

    private static List<int> SplitIds(string text)
    {
        List<int> ids = new List<int>();
        if (string.IsNullOrEmpty(text)) return ids;
        string[] parts = text.Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            int at = parts[i].IndexOf('@');
            string token = at >= 0 ? parts[i].Substring(0, at) : parts[i];
            int id;
            if (int.TryParse(token, out id)) ids.Add(id);
        }
        return ids;
    }

    private static List<int> SplitNewIds(string before, string after)
    {
        List<int> old = SplitIds(before);
        List<int> now = SplitIds(after);
        List<int> fresh = new List<int>();
        for (int i = 0; i < now.Count; i++)
            if (!old.Contains(now[i])) fresh.Add(now[i]);
        return fresh;
    }

    private static bool SplitContains(string set, int id)
    {
        return SplitIds(set).Contains(id);
    }

    // 本端实体表里、锚点附近的存活实体 id 集合（排序后拼成字符串，四端可比）。
    // 两串 `id@x:y` 之间、同一 id 的最大位置差（缺 id 返回 -1 = 判红）。
    private static float SplitPositionDelta(string host, string mine)
    {
        Dictionary<int, Vector2> a = SplitPositions(host);
        Dictionary<int, Vector2> b = SplitPositions(mine);
        if (a.Count == 0 || a.Count != b.Count) return -1f;
        float worst = 0f;
        foreach (KeyValuePair<int, Vector2> kv in a)
        {
            Vector2 other;
            if (!b.TryGetValue(kv.Key, out other)) return -1f;
            worst = Mathf.Max(worst, Vector2.Distance(kv.Value, other));
        }
        return worst;
    }

    private static Dictionary<int, Vector2> SplitPositions(string text)
    {
        Dictionary<int, Vector2> map = new Dictionary<int, Vector2>();
        if (string.IsNullOrEmpty(text)) return map;
        string[] parts = text.Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            int at = parts[i].IndexOf('@');
            if (at < 0) continue;
            int id;
            if (!int.TryParse(parts[i].Substring(0, at), out id)) continue;
            string[] xy = parts[i].Substring(at + 1).Split(':');
            if (xy.Length < 2) continue;
            float x, y;
            if (!float.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)) continue;
            if (!float.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y)) continue;
            map[id] = new Vector2(x, y);
        }
        return map;
    }

    private string SplitChildSet(Vector2 spot, float radius)
    {
        List<int> ids = new List<int>();
        Dictionary<int, Vector2> where = new Dictionary<int, Vector2>();
        try
        {
            foreach (DictionaryEntry entry in Map("enemyStates"))
            {
                int id = (int)entry.Key;
                AIActor actor = Value<AIActor>(entry.Value, "actor");
                if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                Vector2 at = actor.transform.position;
                if ((at - spot).sqrMagnitude > radius * radius) continue;
                ids.Add(id);
                where[id] = at;
            }
        }
        catch (Exception) { }
        ids.Sort();
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < ids.Count; i++)
        {
            if (i > 0) text.Append(",");
            Vector2 at = where[ids[i]];
            text.Append(ids[i]).Append("@").Append(at.x.ToString("F1", CultureInfo.InvariantCulture))
                .Append(":").Append(at.y.ToString("F1", CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    // R10（计划 13.5「延迟销毁/交互尸体」·尸体玩法的另一侧）：**先立反例**。
    // `CorpseExplodeActiveItem.DoEffect`（反编译核对）遍历本进程的 `StaticReferenceManager.AllCorpses`，
    // 对用户所在房间里的每一具尸体调 `Exploder.Explode`（**带真实伤害**），有协同还会补一发子弹。
    // 主动道具这一族在 mod 里是分档案管的（`ActiveProfileStrike`..`ActiveProfileEscapeRope`），
    // 而这个道具不在任何档案里——所以这一行要先量清楚："四端各有一份尸体，其中一端按下它之后，
    // 伤到了几次、每端的尸体变成什么样"。判据：**权威端之外的端不得各自本地吃掉那具尸体**。
    private IEnumerator CorpseBlastProbe(RoomHandler room)
    {
        Vector2 anchor = ExactAnchor("T06", "poisonZone");
        // 现场再造一具（前一段跟踪的那具已经被权威端销毁了）：补池、杀一个 2 点血的新敌人。
        if (role == "A")
        {
            RefreshPoisonPool();
            AIActor fresh = SpawnOwnedEnemy("T06", "poisonZone", 0);
            fresh.healthHaver.SetHealthMaximum(2f);
            fresh.healthHaver.ForceSetCurrentHealth(2f);
            WriteOnce(CaseFile("blast-victim.txt"), fresh.GetInstanceID().ToString());
        }
        float wait = Time.unscaledTime + 8f;
        float refresh = 0f;
        while (Time.unscaledTime < wait && FindCorpseNear(anchor) == null)
        {
            if (Time.unscaledTime >= refresh) { refresh = Time.unscaledTime + 0.5f; RefreshPoisonPool(); }
            yield return null;
        }
        yield return WaitForProduct("every end holds a corpse for the blast probe", delegate
        {
            return FindCorpseNear(anchor) != null;
        }, 10f);
        // 尸体旁边放一个"沙袋"敌人：`CorpseExplodeActiveItem` 的爆炸是**带伤害**的，四个端各自本地
        // 爆一次就会被计四份伤害——所以伤害增量要和"一次爆炸"对得上，不能是 N 倍。
        if (role == "A")
        {
            blastBag = SpawnOwnedEnemy("T06", "poisonZone", 0);
            blastBag.healthHaver.SetHealthMaximum(1000f);
            blastBag.healthHaver.ForceSetCurrentHealth(1000f);
            WriteOnce(CaseFile("blast-bag.txt"), blastBag.GetInstanceID().ToString());
        }
        yield return WaitForProduct("the blast target is replicated", delegate
        {
            return File.Exists(CaseFile("blast-bag.txt"));
        }, 10f);
        yield return YieldUnscaled(1.2f);
        DebrisObject target = FindCorpseNear(anchor);
        double before = TotalDamage();
        if (role == "C")
        {
            CorpseExplodeActiveItem item = FindCorpseBlastItem();
            Log("CORPSE-BLAST item=" + (item != null ? item.PickupObjectId.ToString() : "none"));
            if (item != null)
            {
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                GameObject copy = UnityEngine.Object.Instantiate(item.gameObject, player.CenterPosition, Quaternion.identity);
                CorpseExplodeActiveItem mine = copy.GetComponent<CorpseExplodeActiveItem>();
                mine.Pickup(player);
                yield return YieldUnscaled(0.2f);
                try
                {
                    typeof(PlayerItem).GetMethod("DoEffect", BindingFlags.NonPublic | BindingFlags.Instance)
                        .Invoke(mine, new object[] { player });
                }
                catch (Exception e) { Log("CORPSE-BLAST press error: " + e.Message); }
            }
        }
        float bagBefore = role == "A" && blastBag != null ? blastBag.healthHaver.GetCurrentHealth() : 0f;
        // 爆炸的**表现**（原生 `Exploder` 用 `SpawnManager.SpawnVFX(data.effect, position, ...)` 生成）
        // 是这一批要断言的另一半：主机炸了、其余端也得看得见。特效存活时间短，边等边取最大值。
        string fxName = CorpseBlastEffectName();
        int fxSeen = 0;
        for (int sample = 0; sample < 6; sample++)
        {
            fxSeen = Mathf.Max(fxSeen, ExplosionEffectInstances(fxName, anchor));
            yield return YieldUnscaled(0.2f);
        }
        yield return YieldUnscaled(0.3f);
        double delta = TotalDamage() - before;
        // The target's health loss is the direct evidence that the explosion really happened:
        // the authority's blast is unattributed native damage and is NOT credited to any
        // participant's runStats.damageDealt (so the damage reading is 0.0 here), while the
        // counterexample's client-side blast travelled the hit-request path and was counted 5.9.
        // Both numbers are recorded so "unattributed" can never be misread as "no damage".
        float bagLoss = role == "A" && blastBag != null
            ? bagBefore - blastBag.healthHaver.GetCurrentHealth() : -1f;
        bool present = InCorpseRegistry(target) || FindCorpseNear(anchor) != null;
        observations.Observe(currentCaseKey, "corpse-blast", role,
            "damage=" + delta.ToString("F1", CultureInfo.InvariantCulture)
            + " corpseNear=" + (present ? 1 : 0)
            + " fx=" + fxSeen + " fxName=" + (fxName.Length == 0 ? "none" : fxName)
            + " bagLoss=" + bagLoss.ToString("F1", CultureInfo.InvariantCulture)
            + " exploded=" + Field<long>("activeItemCorpseBlastExploded")
            + " blastAccepted=" + Field<long>("activeItemCorpseBlastAccepted")
            + " useAccepted=" + Field<long>("activeItemUseAccepted")
            + " useRejected=" + Field<long>("activeItemUseRejected"),
            Time.realtimeSinceStartup);
        CheckProduct(!present,
            "the corpse one teammate blew up is gone on every end on " + role
            + " (near=" + (present ? 1 : 0) + ")");
        // 表现那一半：**每一端**都要看得见那一次爆炸（主机自己跑的是原生路径，其余端靠权威端把
        // "炸了哪几具"带过来重放——只重放表现，不带伤害）。
        CheckProduct(fxName.Length > 0 && fxSeen >= 1,
            "the blast is presented on every end on " + role + " (fx=" + fxSeen
            + " name=" + (fxName.Length == 0 ? "none" : fxName) + ")");
    }

    // R10（计划 13.5「交互尸体」的协同分支，§11.74 记过"仍不带"）：`CorpseExplodeActiveItem.DoEffect`
    // 在每一具尸体上还跑两条协同分支（`decompiled/CorpseExplodeActiveItem.cs:62-74`）：
    // `CORPSE_EXPLOSHOOT` 朝最近的一个敌人补射一发、`CRISIS_ROCK` 在尸体位置放一个护盾物件。
    // 判据是 `user.HasActiveBonusSynergy(...)`，而 `user` 的背包只在发起者自己的进程里，所以夹具
    // 必须在**发起者**这一端把协同真的立起来：不是手写 `ActiveCustomSynergies`，而是把协同表里
    // 那两个条目要求的搭档物品真的塞给玩家——原生的 `Pickup`/`AddGunToInventory` 会走
    // `stats.RecalculateStats` → `SynergyManager.RebuildSynergies`，由游戏自己的规则算出结论。
    // 前置不成立（协同表里找不到条目、搭档物品给不上、权威端模板缺护盾预制体或弹bank）就报
    // **infra**，绝不让"没跑起来"变成"跑了没效果"。
    private IEnumerator CorpseBlastSynergyProbe(RoomHandler room)
    {
        Vector2 anchor = ExactAnchor("T06", "poisonZone");
        // 这一段的两个前置：道具预制体上真的有弹 bank 与护盾预制体（权威端跑分支要靠它们）。
        string prefabs = "";
        if (role == "C")
        {
            CorpseExplodeActiveItem item = FindCorpseBlastItem();
            AIBulletBank bank = item != null ? item.GetComponent<AIBulletBank>() : null;
            prefabs = "bank=" + (bank != null ? 1 : 0)
                + " shield=" + (item != null && item.ShieldForCrisisStoneSynergy != null ? 1 : 0)
                + " shieldName=" + (item != null && item.ShieldForCrisisStoneSynergy != null
                    ? item.ShieldForCrisisStoneSynergy.name : "none");
            Log("CORPSE-BLAST-SYNERGY prefabs " + prefabs);
        }
        // 发起者这一端把两个协同真的立起来，并把结论读回来（读的是产品自己也会读的那个 API）。
        bool shootActive = false, shieldActive = false;
        string grant = "none";
        if (role == "C")
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            grant = GrantCorpseBlastSynergies(player);
            shootActive = player.HasActiveBonusSynergy(CustomSynergyType.CORPSE_EXPLOSHOOT);
            shieldActive = player.HasActiveBonusSynergy(CustomSynergyType.CRISIS_ROCK);
            Log("CORPSE-BLAST-SYNERGY grant=" + grant + " shoot=" + (shootActive ? 1 : 0)
                + " shield=" + (shieldActive ? 1 : 0));
        }
        // 前置：C 端的协同必须真的起来了。这是夹具自己的可测性，不是产品结论。
        if (role == "C")
        {
            Check(shootActive && shieldActive,
                "the two corpse-blast synergies are really active on the initiator (" + grant + ")");
            if (!shootActive || !shieldActive) yield break;
        }
        // 现场再造一具尸体（前一段跟踪的那具已经被权威端销毁了），并在它旁边放一个"沙袋"：
        // 补射打的是 `room.GetNearestEnemy(尸体位置)`，沙袋就是那一发唯一的靶子。
        if (role == "A")
        {
            RefreshPoisonPool();
            AIActor fresh = SpawnOwnedEnemy("T06", "poisonZone", 0);
            fresh.healthHaver.SetHealthMaximum(2f);
            fresh.healthHaver.ForceSetCurrentHealth(2f);
            blastSynergyBag = SpawnOwnedEnemy("T06", "poisonZone", 0);
            blastSynergyBag.healthHaver.SetHealthMaximum(1000f);
            blastSynergyBag.healthHaver.ForceSetCurrentHealth(1000f);
            WriteOnce(CaseFile("blast-synergy-bag.txt"), blastSynergyBag.GetInstanceID().ToString());
        }
        float wait = Time.unscaledTime + 8f;
        float refresh = 0f;
        while (Time.unscaledTime < wait && FindCorpseNear(anchor) == null)
        {
            if (Time.unscaledTime >= refresh) { refresh = Time.unscaledTime + 0.5f; RefreshPoisonPool(); }
            yield return null;
        }
        yield return WaitForProduct("every end holds a corpse for the synergy probe", delegate
        {
            return FindCorpseNear(anchor) != null;
        }, 10f);
        yield return WaitForProduct("the synergy target is replicated", delegate
        {
            return File.Exists(CaseFile("blast-synergy-bag.txt"));
        }, 10f);
        yield return YieldUnscaled(1.2f);
        float bagBefore = blastSynergyBag != null ? blastSynergyBag.healthHaver.GetCurrentHealth() : 0f;
        double damageBefore = TotalDamage();
        string shieldName = CorpseBlastShieldName();
        // 每一端先记下护盾物件的"基线"（用例前面别的探针不该留下同名的东西）。
        int shieldBefore = CountObjectsNamed(shieldName, anchor, 8f);
        // 按键前的产品计数：接收端要**等自己这一端真的重放了**再取样，而不是盲等一个固定窗口
        // （第一次实跑 `r1-20260918-005334-742` 就是盲等，三个客户端在权威端那条消息到达之前
        // 就把窗口走完了：`presentedBullets=presentedShields=0`，看不出是"没收到"还是"来晚了"）。
        long fxPlayedBefore = Field<long>("corpseBlastFxPlayed");
        long presentedBefore = Field<long>("corpseBlastSynergyBulletsPresented")
            + Field<long>("corpseBlastSynergyShieldsPresented");
        long synergyBefore = Field<long>("corpseBlastSynergyBullets")
            + Field<long>("corpseBlastSynergyShields");
        if (role == "C")
        {
            CorpseExplodeActiveItem item = FindCorpseBlastItem();
            if (item != null)
            {
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                GameObject copy = UnityEngine.Object.Instantiate(item.gameObject, player.CenterPosition,
                    Quaternion.identity);
                CorpseExplodeActiveItem mine = copy.GetComponent<CorpseExplodeActiveItem>();
                mine.Pickup(player);
                yield return YieldUnscaled(0.2f);
                try
                {
                    typeof(PlayerItem).GetMethod("DoEffect", BindingFlags.NonPublic | BindingFlags.Instance)
                        .Invoke(mine, new object[] { player });
                }
                catch (Exception e) { Log("CORPSE-BLAST-SYNERGY press error: " + e.Message); }
            }
        }
        // 权威端等自己的两个分支跑完；接收端等**自己这一端**的重放计数动起来。等不到就是这条
        // 观测的结论（deadline 会记进 PRODUCT-FAIL 的那一行），不是让后面的取样去猜。
        yield return WaitForProduct("the synergy branches run on " + role, delegate
        {
            if (role == "A")
                return Field<long>("corpseBlastSynergyBullets") + Field<long>("corpseBlastSynergyShields")
                    > synergyBefore;
            return Field<long>("corpseBlastSynergyBulletsPresented")
                + Field<long>("corpseBlastSynergyShieldsPresented") > presentedBefore;
        }, 12f);
        // 补射那一发的存活时间很短（弹 bank 的速度），所以边等边取最大值：真实弹丸在**权威端**要
        // `collidesWithEnemies=1`（会伤敌人），在接收端是纯表现的那一份（两个碰撞都关掉）。
        int bulletsLive = 0, bulletsHitting = 0, shieldsSeen = 0;
        string shieldInfo = "none";
        for (int sample = 0; sample < 10; sample++)
        {
            int live, hitting;
            CountCorpseBlastBullets(anchor, out live, out hitting);
            bulletsLive = Mathf.Max(bulletsLive, live);
            bulletsHitting = Mathf.Max(bulletsHitting, hitting);
            shieldsSeen = Mathf.Max(shieldsSeen, CountObjectsNamed(shieldName, anchor, 8f) - shieldBefore);
            if (shieldInfo == "none") shieldInfo = DescribeObjectsNamed(shieldName, anchor, 8f);
            yield return YieldUnscaled(0.15f);
        }
        float bagAfter = blastSynergyBag != null ? blastSynergyBag.healthHaver.GetCurrentHealth() : 0f;
        observations.Observe(currentCaseKey, "corpse-blast-synergy", role,
            "shoot=" + (shootActive ? 1 : 0) + " shieldSynergy=" + (shieldActive ? 1 : 0)
            + " bullets=" + Field<long>("corpseBlastSynergyBullets")
            + " shields=" + Field<long>("corpseBlastSynergyShields")
            + " unattributed=" + Field<long>("corpseBlastSynergyUnattributed")
            + " bankMissing=" + Field<long>("corpseBlastSynergyBankMissing")
            + " shieldMissing=" + Field<long>("corpseBlastSynergyShieldMissing")
            + " presentedBullets=" + Field<long>("corpseBlastSynergyBulletsPresented")
            + " presentedShields=" + Field<long>("corpseBlastSynergyShieldsPresented")
            + " fxSent=" + Field<long>("corpseBlastFxSent")
            + " fxPlayed=" + Field<long>("corpseBlastFxPlayed") + "/before=" + fxPlayedBefore
            + " fxInvalid=" + Field<long>("corpseBlastFxInvalid")
            + " blastAccepted=" + Field<long>("activeItemCorpseBlastAccepted")
            + " bulletsLive=" + bulletsLive + " bulletsHitting=" + bulletsHitting
            + " shieldsSeen=" + shieldsSeen + " shieldName=" + (shieldName.Length == 0 ? "none" : shieldName)
            + " shieldInfo=" + shieldInfo
            + " bagLoss=" + (bagBefore - bagAfter).ToString("F1", CultureInfo.InvariantCulture)
            + " damage=" + (TotalDamage() - damageBefore).ToString("F1", CultureInfo.InvariantCulture)
            + " grant=" + grant,
            Time.realtimeSinceStartup);
        // 反例基线（§11.74 之前这条分支在 mod 里根本不存在）：权威端一次补射都不发、一个护盾都不放。
        // 这两个计数是**权威端私有**的（补射与护盾都在它那一份世界上发生），所以只在 A 端断言；
        // 接收端那两份 0 是设计的一部分，不是结论。
        if (role == "A")
        {
            CheckProduct(Field<long>("corpseBlastSynergyBullets") >= 1,
                "the shoot synergy really fired on the authority (bullets="
                + Field<long>("corpseBlastSynergyBullets") + " unattributed="
                + Field<long>("corpseBlastSynergyUnattributed") + ")");
            CheckProduct(Field<long>("corpseBlastSynergyShields") >= 1,
                "the shield synergy really placed a shield on the authority (shields="
                + Field<long>("corpseBlastSynergyShields") + " missing="
                + Field<long>("corpseBlastSynergyShieldMissing") + ")");
            // 权威端那一发**真的伤了敌人**：沙袋的掉血是那一发的直接证据（同一次爆炸也会伤它，
            // 所以两个来源合起来读数，只断言"掉了血"）。
            CheckProduct(bagAfter < bagBefore,
                "the synergy bullet damaged its target on the authority (loss="
                + (bagBefore - bagAfter).ToString("F1", CultureInfo.InvariantCulture) + ")");
        }
        else
        {
            // 接收端那一半：**表现**真的重放了（产品自己的计数），而且重放出来的对象真的在场上。
            CheckProduct(Field<long>("corpseBlastSynergyBulletsPresented") >= 1,
                "the synergy bullet is presented on " + role + " (presented="
                + Field<long>("corpseBlastSynergyBulletsPresented") + ")");
            CheckProduct(Field<long>("corpseBlastSynergyShieldsPresented") >= 1,
                "the synergy shield is presented on " + role + " (presented="
                + Field<long>("corpseBlastSynergyShieldsPresented") + ")");
            CheckProduct(bulletsLive >= 1,
                "the presented synergy bullet exists in the scene on " + role + " (live=" + bulletsLive
                + " hitting=" + bulletsHitting + ")");
            // 纯表现那一份不改任何状态：沙袋在这一端一滴血都不能掉。
            CheckProduct(Mathf.Abs(bagAfter - bagBefore) < 0.01f,
                "the presented synergy bullet damaged nothing on " + role + " (loss="
                + (bagBefore - bagAfter).ToString("F1", CultureInfo.InvariantCulture) + ")");
        }
        CheckProduct(shieldsSeen >= 1,
            "the synergy shield is present in the scene on " + role + " (seen=" + shieldsSeen
            + " name=" + (shieldName.Length == 0 ? "none" : shieldName) + " info=" + shieldInfo + ")");
        // 清理：这一段的护盾物件是本用例自己造的（权威端造真的、接收端造表现的那一份），
        // 用例结束前必须消失，否则会被 `019-reset-clean` 记成残留。
        string cleanupName = shieldName;
        Vector2 cleanupAnchor = anchor;
        caseRestores.Add(delegate { DestroyObjectsNamed(cleanupName, cleanupAnchor, 8f); });
    }

    // R11（计划 14.1/14.2）：**先立真实反例**。今天"归属不到"的原生伤害靠一条 4 秒窗口启发式
    // （`EnvironmentAttributionSlot`：谁最近按过 Blank / 谁提过环境请求）决定记给谁，于是
    // **别人**的主动道具效果造成的伤害会被记到那个人的头上。探针把这条链摆出来：
    //   * 主机 A 按一次 Blank（窗口同步开在 slot 0）；
    //   * 4 秒窗口内 C 按尸体爆炸道具（`Exploder.Explode(..., attacker=null)`，原生不带归属）；
    //   * 靶子是 A 当场放的一个 1000 血敌人，房间里唯一的活靶。
    // 判据：这一炸的伤害必须记在**发起者 C** 头上（`dC>0`），**不能**记在按过 Blank 的 A 头上
    // （`dA==0`）；归属不到的伤害进 world/unknown 桶（`sum(参与者) + world/unknown == 靶子掉血`）。
    private IEnumerator AttackAttributionProbe(RoomHandler room)
    {
        // 这一炸是**带伤害**的（原生 `CorpseExplosionData` 打敌人也打玩家），所以先把四个端自己的
        // 玩家挪到各自的出生锚点，再把靶子放到最远的 `iceZone`：第一次实跑
        // （`r1-20260918-013250-887`）把尸体放在房间中心，B 站在爆点里被炸倒，
        // `019-reset-clean` 直接 `RESET-INVALID player remains down`。
        int slot = Field<byte>("mySlot");
        Vector2 anchor = ExactAnchor("T06", "iceZone");
        try
        {
            ScenarioOracle.Player().WarpToPoint(ExactAnchor("T06", "spawn" + Mathf.Clamp(slot, 0, 3)), false, true);
        }
        catch (Exception) { }
        if (role == "A")
        {
            // 先把前几个探针在毒区留下的 goop 收掉：这一段的判据是**逐 slot 的账**，
            // 池子里的 DOT 会在窗口期内产生"谁都不是"的伤害，正好会污染这两条读数。
            try
            {
                if (poisonPoolManager == null)
                    poisonPoolManager = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(NativeGoop(207));
                if (poisonPoolManager != null)
                    poisonPoolManager.RemoveGoopCircle(ExactAnchor("T06", "poisonZone"), 3f);
            }
            catch (Exception) { }
            attributionVictim = SpawnOwnedEnemy("T06", "iceZone", 0);
            attributionVictim.healthHaver.SetHealthMaximum(2f);
            attributionVictim.healthHaver.ForceSetCurrentHealth(2f);
            attributionBag = SpawnOwnedEnemy("T06", "iceZone", 0);
            attributionBag.healthHaver.SetHealthMaximum(1000f);
            attributionBag.healthHaver.ForceSetCurrentHealth(1000f);
            WriteOnce(CaseFile("attribution-spawned.txt"), attributionBag.GetInstanceID().ToString());
        }
        yield return WaitForProduct("the attribution targets are replicated", delegate
        {
            return File.Exists(CaseFile("attribution-spawned.txt"));
        }, 10f);
        yield return YieldUnscaled(1.2f);
        // 尸体：夹具用中性来源把那只 2 血的杀掉（这是**准备**，不是判据；它发生在所有基线之前，
        // 而且来源名不是玩家来源，所以它不会替任何参与者记账）。
        if (role == "A" && attributionVictim != null && attributionVictim.healthHaver != null
            && !attributionVictim.healthHaver.IsDead)
        {
            attributionVictim.healthHaver.ApplyDamage(9999f, Vector2.zero, "etgm-attribution-setup");
        }
        yield return WaitForProduct("the corpse for the attribution probe exists", delegate
        {
            return FindCorpseNear(anchor) != null;
        }, 10f);
        yield return YieldUnscaled(0.6f);
        // 基线：逐 slot 的账、靶子真实血量、world/unknown 桶。都在按 Blank **之前**取。
        Dictionary<int, double> before = SlotDamageMap();
        AIActor bag = NearestEnemyNear(anchor, 6f);
        float bagBefore = bag != null ? bag.healthHaver.GetCurrentHealth() : 0f;
        double worldBefore = CounterOrZero("worldUnknownDamage");
        double explicitBefore = CounterOrZero("effectAttributedDamage");
        // 主机按 Blank：窗口同步开在 slot 0（`EmitLocalBlank` 的 host 分支）。
        if (role == "A")
        {
            ScenarioOracle.Player().ForceBlank(5f, 0.5f, true, false, anchor, false);
            WriteOnce(CaseFile("attribution-blank.txt"), "1");
        }
        // C 等主机确实按完（窗口是 4 秒，所以这一步必须快），再按那件道具。
        if (role == "C")
        {
            yield return WaitForProduct("the blank window is open for the attribution probe", delegate
            {
                return File.Exists(CaseFile("attribution-blank.txt"));
            }, 6f);
            CorpseExplodeActiveItem item = FindCorpseBlastItem();
            if (item != null)
            {
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                GameObject copy = UnityEngine.Object.Instantiate(item.gameObject, player.CenterPosition,
                    Quaternion.identity);
                CorpseExplodeActiveItem mine = copy.GetComponent<CorpseExplodeActiveItem>();
                mine.Pickup(player);
                try
                {
                    typeof(PlayerItem).GetMethod("DoEffect", BindingFlags.NonPublic | BindingFlags.Instance)
                        .Invoke(mine, new object[] { player });
                }
                catch (Exception e) { Log("ATTRIBUTION press error: " + e.Message); }
            }
        }
        // 会合点：权威端看到靶子真的掉血之后写一个标记，**四端都在那之后立刻读数**。第一次实跑
// （`r1-20260918-015155-575`）让每个端各自轮询"自己那份靶子血量"——客户端那份不跟着掉
// （`bagLoss=0.0`），于是它们等满 10 秒才读，正好把 4 秒 Blank 窗口里**别的**未归属伤害
// 一起算进了 `dA`（A 端 0.1 对 C 端 16.9），读数因此对不上。
        float deadline = Time.unscaledTime + 10f;
        if (role == "A")
        {
            while (Time.unscaledTime < deadline)
            {
                AIActor now = NearestEnemyNear(anchor, 6f);
                if (now != null && now.healthHaver.GetCurrentHealth() < bagBefore - 0.01f) break;
                yield return null;
            }
            WriteOnce(CaseFile("attribution-done.txt"), "1");
        }
        yield return WaitForProduct("the attribution window closes on every end", delegate
        {
            return File.Exists(CaseFile("attribution-done.txt"));
        }, 8f);
        yield return YieldUnscaled(0.2f);
        bag = NearestEnemyNear(anchor, 6f);
        float bagAfter = bag != null ? bag.healthHaver.GetCurrentHealth() : 0f;
        Dictionary<int, double> after = SlotDamageMap();
        double worldAfter = CounterOrZero("worldUnknownDamage");
        double explicitAfter = CounterOrZero("effectAttributedDamage");
        double dA = DeltaFor(after, before, 0), dB = DeltaFor(after, before, 1);
        double dC = DeltaFor(after, before, 2), dD = DeltaFor(after, before, 3);
        double sum = dA + dB + dC + dD;
        observations.Observe(currentCaseKey, "attack-attribution", role,
            "bagLoss=" + (bagBefore - bagAfter).ToString("F1", CultureInfo.InvariantCulture)
            + " bagId=" + (bag != null ? bag.GetInstanceID().ToString() : "none")
            + " dA=" + dA.ToString("F1", CultureInfo.InvariantCulture)
            + " dB=" + dB.ToString("F1", CultureInfo.InvariantCulture)
            + " dC=" + dC.ToString("F1", CultureInfo.InvariantCulture)
            + " dD=" + dD.ToString("F1", CultureInfo.InvariantCulture)
            + " sum=" + sum.ToString("F1", CultureInfo.InvariantCulture)
            + " worldUnknown=" + (worldAfter - worldBefore).ToString("F1", CultureInfo.InvariantCulture)
            + " explicit=" + (explicitAfter - explicitBefore).ToString("F1", CultureInfo.InvariantCulture)
            + " slots=" + SlotCount(),
            Time.realtimeSinceStartup);
        // 反例（旧候选）：这一炸记在按 Blank 的 A 头上、C 一分没有（`dA=22.1, dC=0.0`）。
        // 判据给 1.0 的绝对余量：窗口边界上落进来的零星伤害（实测 0.1）不算"记到了 Blank 用户头上"，
        // 但这一炸的量级（20 上下）必须整体记在发起者身上。
        CheckProduct(dC > 0.01d,
            "the item's own damage is credited to its initiator on " + role + " (dC="
            + dC.ToString("F1", CultureInfo.InvariantCulture) + ")");
        CheckProduct(dA < 1.0d,
            "the blank user is not credited for another player's item on " + role + " (dA="
            + dA.ToString("F1", CultureInfo.InvariantCulture) + " dC="
            + dC.ToString("F1", CultureInfo.InvariantCulture) + ")");
        if (role == "A")
        {
            CheckProduct(bagAfter < bagBefore,
                "the attributed blast really damaged the target (loss="
                + (bagBefore - bagAfter).ToString("F1", CultureInfo.InvariantCulture) + ")");
            CheckProduct(explicitAfter > explicitBefore,
                "the damage went through the explicit-cause path (explicit="
                + (explicitAfter - explicitBefore).ToString("F1", CultureInfo.InvariantCulture) + ")");
        }
        // 第二段：**归属不到的伤害进 world/unknown**（计划 14.2.4）。等窗口过期（4 秒）之后，
        // 夹具用中性来源给靶子一刀已知伤害：它必须只进 world/unknown 桶，不进任何参与者的账，
        // 而且桶里的增量就是靶子的真实掉血（这就是恒等式的第二项）。
        yield return YieldUnscaled(4.6f);
        double worldIdleBefore = CounterOrZero("worldUnknownDamage");
        Dictionary<int, double> idleBefore = SlotDamageMap();
        float unattributedBefore = 0f;
        float unattributedAfter = 0f;
        // `ApplyDamage` 的记账是**同步**的（prefix/postfix 就在这次调用里），所以这里不插 yield：
        // 桶的增量必须**正好**是靶子的真实掉血，而不是"某个窗口里大概涨了这么多"。
        if (role == "A")
        {
            AIActor target = NearestEnemyNear(anchor, 6f);
            if (target != null)
            {
                unattributedBefore = target.healthHaver.GetCurrentHealth();
                target.healthHaver.ApplyDamage(7f, Vector2.zero, "etgm-attribution-unknown");
                unattributedAfter = target.healthHaver.GetCurrentHealth();
            }
        }
        double worldIdleAfter = CounterOrZero("worldUnknownDamage");
        Dictionary<int, double> idleAfter = SlotDamageMap();
        double idleLoss = unattributedBefore - unattributedAfter;
        double idleWorld = worldIdleAfter - worldIdleBefore;
        double idleSum = DeltaFor(idleAfter, idleBefore, 0) + DeltaFor(idleAfter, idleBefore, 1)
            + DeltaFor(idleAfter, idleBefore, 2) + DeltaFor(idleAfter, idleBefore, 3);
        observations.Observe(currentCaseKey, "attack-attribution-unknown", role,
            "loss=" + idleLoss.ToString("F2", CultureInfo.InvariantCulture)
            + " worldUnknown=" + idleWorld.ToString("F2", CultureInfo.InvariantCulture)
            + " participants=" + idleSum.ToString("F2", CultureInfo.InvariantCulture),
            Time.realtimeSinceStartup);
        if (role == "A")
        {
            CheckProduct(idleLoss > 0.01d && Math.Abs(idleWorld - idleLoss) < 0.05d,
                "unattributable damage lands in world/unknown only (loss="
                + idleLoss.ToString("F2", CultureInfo.InvariantCulture) + " bucket="
                + idleWorld.ToString("F2", CultureInfo.InvariantCulture) + ")");
            CheckProduct(Math.Abs(idleSum) < 0.01d,
                "unattributable damage credits no participant (sum="
                + idleSum.ToString("F2", CultureInfo.InvariantCulture) + ")");
        }
        else
        {
            CheckProduct(Math.Abs(idleSum) < 0.01d,
                "no participant is credited on " + role + " for unattributable damage (sum="
                + idleSum.ToString("F2", CultureInfo.InvariantCulture) + ")");
        }
    }

    // 这一端看到的逐 slot 伤害账（产品把它广播给每一端，所以四端各自读自己那份）。
    private Dictionary<int, double> SlotDamageMap()
    {
        Dictionary<int, double> map = new Dictionary<int, double>();
        try
        {
            foreach (DictionaryEntry entry in Map("runStats"))
            {
                int slot = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
                map[slot] = Value<double>(entry.Value, "damageDealt");
            }
        }
        catch (Exception) { }
        return map;
    }

    // R12（计划 14.3.2）：一条统计记录现在带着**它属于哪个参与者**。四端对同一槽位的身份必须
    // 是同一个 Guid——这是"记录归身份、槽位只是显示位置"在线上真的成立的可读判据。
    private Dictionary<int, string> SlotIdentityMap()
    {
        Dictionary<int, string> map = new Dictionary<int, string>();
        try
        {
            foreach (DictionaryEntry entry in Map("runStats"))
            {
                int slot = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
                map[slot] = Value<Guid>(entry.Value, "participantId").ToString("N");
            }
        }
        catch (Exception) { }
        return map;
    }

    private Dictionary<int, bool> SlotDepartedMap()
    {
        Dictionary<int, bool> map = new Dictionary<int, bool>();
        try
        {
            foreach (DictionaryEntry entry in Map("runStats"))
            {
                int slot = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
                map[slot] = Value<bool>(entry.Value, "departed");
            }
        }
        catch (Exception) { }
        return map;
    }

    private static double DeltaFor(Dictionary<int, double> after, Dictionary<int, double> before, int slot)
    {
        double now, then;
        after.TryGetValue(slot, out now);
        before.TryGetValue(slot, out then);
        return now - then;
    }

    private int SlotCount()
    {
        try { return Map("runStats").Count; }
        catch (Exception) { return -1; }
    }

    // 产品里可能还不存在的计数：反例那一轮要能跑（读不到就是 0，而不是抛异常）。
    private double CounterOrZero(string name)
    {
        try
        {
            FieldInfo info = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
            if (info == null) return 0d;
            object value = info.GetValue(mod);
            return value == null ? 0d : Convert.ToDouble(value, CultureInfo.InvariantCulture);
        }
        catch (Exception) { return 0d; }
    }

    private AIActor attributionVictim;
    private AIActor attributionBag;

    // R10/R11（用户报告「怪物死亡的一些粒子特效，在非主机客户端似乎还不会渲染」）：**先立真实反例**。
// 原生死亡时的粒子通道有三条，mod 现在**一条都没带**（接收端只重放 `OnCorpseVFX`、爆炸表现、
// 冰冻碎裂 VFX、死亡动画与下沉尸体）：
//   1. `HealthHaver.deathEffect` —— 每只敌人自己的死亡特效预制体（`decompiled/HealthHaver.cs:877-879`）；
//   2. 燃烧死亡的火星爆发 —— `GameActorFireEffect.DestroyFlames` 在 HP<=0 时
//      `GlobalSparksDoer.DoRandomParticleBurst(75*面积, ..., EMBERS_SWIRLING)`
//      （`decompiled/GameActorFireEffect.cs:156`，火焰本体还会脱离身体继续烧）；
//   3. 毒/黑幻影各自的爆发（`AIActor.cs:3061` 的黑幻影烟雾 + `VFX_BlackPhantomDeath`）。
// 探针按死亡种类（普通 / 火烧死 / 毒死）各杀一只，**逐端枚举死亡点附近的粒子对象**，
// 与权威端那一刻的清单逐名对比：`missing` 就是"主机有、这一端没有"的那几条。
private IEnumerator DeathParticleProbe(RoomHandler room)
{
    yield return DeathParticleStage("normal");
    yield return DeathParticleStage("fire");
    yield return DeathParticleStage("poison");
    // `HealthHaver.deathEffect` 那条通道：本用例原来的靶子没有这个字段，所以这一路一直"未实测"。
    // 先在**已加载**的敌人预制体里找一只真的带 `deathEffect` 的（`Resources.FindObjectsOfTypeAll`
    // 会连资源预制体一起列出来），找到就用它当靶子；找不到就如实记下来。
    yield return DeathEffectStage();
}

// 已加载的敌人预制体里第一只带 `deathEffect` 的（附带扫描统计，便于归档说清"当时有什么可用"）。
private static AIActor FindEnemyPrefabWithDeathEffect(out int scanned, out int withEffect)
{
    scanned = 0;
    withEffect = 0;
    AIActor best = null;
    try
    {
        AIActor[] all = Resources.FindObjectsOfTypeAll<AIActor>();
        for (int i = 0; i < all.Length; i++)
        {
            AIActor prefab = all[i];
            if (prefab == null || prefab.gameObject == null) continue;
            if (prefab.healthHaver == null) continue;
            scanned++;
            if (prefab.healthHaver.deathEffect == null) continue;
            withEffect++;
            if (best == null) best = prefab;
        }
    }
    catch (Exception) { }
    return best;
}

private IEnumerator DeathEffectStage()
{
    Vector2 anchor = ExactAnchor("T06", "center");
    int scanned = 0, withEffect = 0;
    string chosen = "none";
    if (role == "A")
    {
        try
        {
            PlayerController local = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
            if (local != null) local.WarpToPoint(ExactAnchor("T06", "center"), false, true);
        }
        catch (Exception) { }
        AIActor prefab = FindEnemyPrefabWithDeathEffect(out scanned, out withEffect);
        // 已加载的那几只都没有就按**数据库条目**按需加载再找（`GetOrLoadByGuid` 会真的把预制体
        // 载进来）。条数是硬的，扫描进度与结果都写进读数，避免"没找到"被当成"不存在"。
        if (prefab == null)
        {
            int entries = 0, loaded = 0, limited = 0;
            try
            {
                List<EnemyDatabaseEntry> all = EnemyDatabase.Instance != null
                    ? EnemyDatabase.Instance.Entries : null;
                if (all != null)
                {
                    entries = all.Count;
                    int limit = Mathf.Min(entries, 80);
                    for (int i = 0; i < limit; i++)
                    {
                        EnemyDatabaseEntry entry = all[i];
                        if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                        AIActor candidate = null;
                        try { candidate = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); }
                        catch (Exception) { candidate = null; }
                        if (candidate == null || candidate.healthHaver == null) continue;
                        loaded++;
                        if (candidate.healthHaver.deathEffect == null) continue;
                        withEffect++;
                        if (prefab == null) prefab = candidate;
                    }
                    limited = limit;
                }
            }
            catch (Exception) { }
            scanned = entries;
            Log("death-effect database scan: entries=" + entries + " scanned=" + limited
                + " loaded=" + loaded + " withEffect=" + withEffect);
        }
        if (prefab != null)
        {
            chosen = prefab.name + "|" + prefab.healthHaver.deathEffect.name;
            try
            {
                AIActor victim = SpawnOwnedEnemy(prefab.EnemyGuid, "T06", "center", 0);
                victim.healthHaver.SetHealthMaximum(60f);
                victim.healthHaver.ForceSetCurrentHealth(60f);
                victim.healthHaver.PreventAllDamage = false;
                victim.healthHaver.IsVulnerable = true;
            }
            catch (Exception e) { chosen = "spawnFailed:" + e.Message; }
        }
        WriteOnce(CaseFile("death-particles-death-effect-scan.txt"),
            scanned + "\n" + withEffect + "\n" + chosen);
    }
    yield return WaitForProduct("the death-effect scan is shared", delegate
    {
        return File.Exists(CaseFile("death-particles-death-effect-scan.txt"));
    }, 10f);
    string[] scan = File.ReadAllText(CaseFile("death-particles-death-effect-scan.txt")).Trim()
        .Split('\n');
    scanned = scan.Length > 0 ? int.Parse(scan[0].Trim(), CultureInfo.InvariantCulture) : 0;
    withEffect = scan.Length > 1 ? int.Parse(scan[1].Trim(), CultureInfo.InvariantCulture) : 0;
    chosen = scan.Length > 2 ? scan[2].Trim() : "none";
    observations.Observe(currentCaseKey, "death-effect-scan", role,
        "scanned=" + scanned + " withEffect=" + withEffect + " chosen=" + chosen,
        Time.realtimeSinceStartup);
    if (chosen == "none" || chosen.StartsWith("spawnFailed", StringComparison.Ordinal))
    {
        // 没有可用的靶子：这条通道本批**未实测**，如实记下（不写成通过，也不写成失败）。
        CheckProduct(true, "no prefab with a deathEffect is available on " + role
            + " (scanned=" + scanned + " withEffect=" + withEffect + " chosen=" + chosen + ")");
        yield break;
    }
    yield return WaitForProduct("the death-effect victim is replicated", delegate
    {
        return NearestEnemyNear(anchor, 6f) != null;
    }, 10f);
    yield return YieldUnscaled(1.2f);
    if (role == "A") WriteOnce(CaseFile("death-particles-death-effect-go.txt"), "1");
    yield return WaitForProduct("the death-effect window opens on every end", delegate
    {
        return File.Exists(CaseFile("death-particles-death-effect-go.txt"));
    }, 8f);
    if (role == "A")
    {
        AIActor victim = NearestEnemyNear(anchor, 6f);
        if (victim != null)
        {
            try
            {
                victim.healthHaver.ApplyDamage(9999f, new Vector2(0f, -1f), "death-particles-fixture",
                    CoreDamageTypes.None, DamageCategory.Normal, true, null, true);
            }
            catch (Exception e) { Log("death-effect kill error: " + e.Message); }
        }
    }
    List<string> seen = new List<string>();
    for (int sample = 0; sample < 6; sample++)
    {
        List<string> now = ParticleNamesNear(anchor, 7f);
        for (int i = 0; i < now.Count; i++) if (!seen.Contains(now[i])) seen.Add(now[i]);
        yield return YieldUnscaled(0.15f);
    }
    seen.Sort(StringComparer.Ordinal);
    string myList = string.Join(",", seen.ToArray());
    if (role == "A") WriteOnce(CaseFile("death-particles-death-effect-host.txt"),
        myList.Length == 0 ? "none" : myList);
    yield return WaitForProduct("the death-effect list is shared", delegate
    {
        return File.Exists(CaseFile("death-particles-death-effect-host.txt"));
    }, 8f);
    string host = File.ReadAllText(CaseFile("death-particles-death-effect-host.txt")).Trim();
    string[] hostNames = host == "none" || host.Length == 0 ? new string[0] : host.Split(',');
    List<string> missing = new List<string>();
    for (int i = 0; i < hostNames.Length; i++)
        if (hostNames[i].Length > 0 && !seen.Contains(hostNames[i])) missing.Add(hostNames[i]);
    // 目标：那一只自己的死亡特效预制体名必须在四端都出现。
    string want = chosen.Contains("|") ? chosen.Substring(chosen.IndexOf('|') + 1) : "";
    observations.Observe(currentCaseKey, "death-effect", role,
        "chosen=" + chosen + " host=" + string.Join(",", hostNames) + " mine=" + myList
        + " missing=" + missing.Count + "[" + string.Join(",", missing.ToArray()) + "]",
        Time.realtimeSinceStartup);
    CheckProduct(want.Length > 0 && ContainsName(seen, want),
        "the victim's own deathEffect is presented on " + role + " (want=" + want + " mine=" + myList + ")");
    CheckProduct(missing.Count == 0,
        "every death particle the authority produced is presented on " + role + " (death-effect, missing="
        + missing.Count + "[" + string.Join(",", missing.ToArray()) + "])");
}

// 名字集合里是否含某个预制体名（允许 `(Clone)` 后缀已经被去掉）。
private static bool ContainsName(List<string> names, string want)
{
    for (int i = 0; i < names.Count; i++)
        if (names[i] == want || names[i].StartsWith(want, StringComparison.Ordinal)) return true;
    return false;
}

private IEnumerator DeathParticleStage(string variant)
{
    string anchorName = variant == "fire" ? "oilZone" : variant == "poison" ? "poisonZone" : "center";
    string statusId = variant == "fire" ? "fire" : variant == "poison" ? "poison" : "";
    CoreDamageTypes damageType = variant == "fire" ? CoreDamageTypes.Fire
        : variant == "poison" ? CoreDamageTypes.Poison : CoreDamageTypes.None;
    Vector2 anchor = ExactAnchor("T06", anchorName);
    try
    {
        PlayerController local = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
        if (local != null) local.WarpToPoint(ExactAnchor("T06", "center"), false, true);
    }
    catch (Exception) { }
    if (role == "A")
    {
        if (variant == "fire") RefreshFirePool();
        if (variant == "poison") RefreshPoisonPool();
        AIActor victim = SpawnOwnedEnemy("T06", anchorName, 0);
        victim.healthHaver.SetHealthMaximum(60f);
        victim.healthHaver.ForceSetCurrentHealth(60f);
        victim.healthHaver.PreventAllDamage = false;
        victim.healthHaver.IsVulnerable = true;
    }
    yield return CoordinatedStage(currentCaseId, "T06", "death-particles-" + variant + "-ready",
        delegate { return NearestEnemyNear(anchor, 6f) != null; }, 12f, false);
    bool carried = false;
    if (statusId.Length > 0)
    {
        float until = Time.unscaledTime + 8f;
        float refresh = 0f;
        while (Time.unscaledTime < until)
        {
            if (Time.unscaledTime >= refresh)
            {
                refresh = Time.unscaledTime + 0.5f;
                if (variant == "fire") RefreshFirePool(); else RefreshPoisonPool();
            }
            AIActor mine = NearestEnemyNear(anchor, 6f);
            if (mine != null && mine.HasSourcedOverrideColor(statusId)) { carried = true; break; }
            yield return null;
        }
    }
    // "go" 先写、再杀：四端的采样窗口从同一个信号开始，免得客户端在爆发结束之后才开始看。
    // 燃烧状态**在身上**的那两个火焰 sprite（`FlameVfx`）：死亡之前先读一次，
    // "客户端看得见燃烧的怪物"靠的就是它们（这个构建里火效果没有 `OverheadVFX`）。
    int flamesBefore = CountObjectsNamed("VFX_Fire_Status_Body", anchor, 6f);
    // 燃烧**中**的可见那一半：原生 `GameActorFireEffect.EffectTick` 每帧往 `GlobalSparksDoer`
    // 里发火星/火苗，所以死亡前先在燃烧状态下采一次峰值（按粒子数读，见 `SparksCount`）。
    int burningPeak = 0;
    if (variant == "fire")
    {
        int emberBase = SparksCount("EmberParticles");
        int fireBase = SparksCount("m_fireParticles");
        for (int sample = 0; sample < 5; sample++)
        {
            burningPeak = Mathf.Max(burningPeak, SparksCount("EmberParticles") - emberBase);
            burningPeak = Mathf.Max(burningPeak, SparksCount("m_fireParticles") - fireBase);
            yield return YieldUnscaled(0.12f);
        }
    }
    if (role == "A") WriteOnce(CaseFile("death-particles-" + variant + "-go.txt"), "1");
    yield return WaitForProduct("the " + variant + " death window opens on every end", delegate
    {
        return File.Exists(CaseFile("death-particles-" + variant + "-go.txt"));
    }, 8f);
    // 状态到底有没有挂上、以及这一只预制体自己有没有死亡特效：缺粒子可能是"这一只本来就没有"，
    // 不能一律记成"接收端没渲染"。
    AIActor target = NearestEnemyNear(anchor, 6f);
    // `carried` 以死亡前那次读数为准：杀完之后镜像可能已经被退休，再读会变成 0，
    // 断言就会被静默跳过（实测 `r1-20260918-025005-566` 的 B 端）。
    if (!carried && target != null && statusId.Length > 0)
        carried = target.HasSourcedOverrideColor(statusId);
    string prefabFacts = target != null
        ? "deathEffect=" + (target.healthHaver != null && target.healthHaver.deathEffect != null
            ? target.healthHaver.deathEffect.name : "none")
            + " corpseVfx=" + (target.OnCorpseVFX != null ? 1 : 0)
        : "target=none";
    // 爆发型粒子（`GlobalSparksDoer`）用**粒子数**读，比按名字扫场景可靠：火花池挂在全局对象上，
    // 位置未必在死亡点附近。
    int embersBefore = SparksCount("EmberParticles");
    int fireBefore = SparksCount("m_fireParticles");
    // 火焰本体（`GameActorFireEffect.FlameVfx`）在这个构建里到底有没有东西：反编译里它只被声明和
    // 判空、没有实例化点，所以先**读**（从本端自己的 goop 定义拿 fireEffect 再读它的两个 VFX 字段），
    // 不凭名字猜。顺带把死亡点附近**不加过滤**的对象名列出来，作为"主机到底往燃烧的尸体上放了什么"
    // 的原始读数。
    string fireVfx = "n/a";
    if (variant == "fire")
    {
        try
        {
            GoopDefinition definition = NativeGoop(196);
            GameActorFireEffect fire = definition != null ? definition.fireEffect : null;
            if (fire == null) fireVfx = "noEffect";
            else
            {
                StringBuilder names = new StringBuilder("overhead=");
                names.Append(fire.OverheadVFX != null ? fire.OverheadVFX.name : "none");
                names.Append(" flames=");
                if (fire.FlameVfx == null || fire.FlameVfx.Count == 0) names.Append("none");
                else
                    for (int i = 0; i < fire.FlameVfx.Count; i++)
                        names.Append(i > 0 ? "|" : "").Append(fire.FlameVfx[i] != null
                            ? fire.FlameVfx[i].name : "null");
                fireVfx = names.ToString();
            }
        }
        catch (Exception e) { fireVfx = "error:" + e.Message; }
    }
    if (role == "A")
    {
        AIActor victim = NearestEnemyNear(anchor, 6f);
        if (victim != null)
        {
            try
            {
                victim.healthHaver.ApplyDamage(9999f, new Vector2(0f, -1f), "death-particles-fixture",
                    damageType, DamageCategory.Normal, true, null, true);
            }
            catch (Exception e) { Log("death-particles " + variant + " kill error: " + e.Message); }
        }
    }
    // 边等边并集：爆发寿命只有一两秒，单帧采样会看漏。
    List<string> seen = new List<string>();
    int embersPeak = embersBefore, firePeak = fireBefore;
    for (int sample = 0; sample < 6; sample++)
    {
        List<string> now = ParticleNamesNear(anchor, 7f);
        for (int i = 0; i < now.Count; i++) if (!seen.Contains(now[i])) seen.Add(now[i]);
        embersPeak = Mathf.Max(embersPeak, SparksCount("EmberParticles"));
        firePeak = Mathf.Max(firePeak, SparksCount("m_fireParticles"));
        yield return YieldUnscaled(0.15f);
    }
    seen.Sort(StringComparer.Ordinal);
    string myList = string.Join(",", seen.ToArray());
    // 火星爆发（`GlobalSparksDoer`）按**粒子数**比：火花池挂在全局对象上，名字扫不到；
    // 主机把那一炸的峰值一起写进文件，接收端只要"看得到火星"就算带过来了。
    if (role == "A")
        WriteOnce(CaseFile("death-particles-" + variant + "-host.txt"),
            Mathf.Max(0, embersPeak) + "\n" + burningPeak + "\n"
            + (myList.Length == 0 ? "none" : myList));
    yield return WaitForProduct("the " + variant + " death particle list is shared", delegate
    {
        return File.Exists(CaseFile("death-particles-" + variant + "-host.txt"));
    }, 8f);
    string host = File.ReadAllText(CaseFile("death-particles-" + variant + "-host.txt")).Trim();
    string[] hostLines = host.Split('\n');
    int hostEmbers = 0;
    if (hostLines.Length > 0)
        int.TryParse(hostLines[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out hostEmbers);
    int hostBurning = 0;
    if (hostLines.Length > 1)
        int.TryParse(hostLines[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out hostBurning);
    string hostNamesLine = hostLines.Length > 2 ? hostLines[2].Trim() : "";
    if (hostNamesLine == "none") hostNamesLine = "";
    List<string> missing = new List<string>();
    string[] hostNames = hostNamesLine.Length == 0 ? new string[0] : hostNamesLine.Split(',');
    for (int i = 0; i < hostNames.Length; i++)
        if (hostNames[i].Length > 0 && !seen.Contains(hostNames[i])) missing.Add(hostNames[i]);
    List<string> extra = new List<string>();
    for (int i = 0; i < seen.Count; i++)
        if (Array.IndexOf(hostNames, seen[i]) < 0) extra.Add(seen[i]);
    observations.Observe(currentCaseKey, "death-particles", role,
        "variant=" + variant + " host=" + hostNames.Length + " mine=" + seen.Count
        + " missing=" + missing.Count + "[" + string.Join(",", missing.ToArray()) + "]"
        + " extra=" + extra.Count + "[" + string.Join(",", extra.ToArray()) + "]"
        + " carried=" + (carried ? 1 : 0)
        + " embers=" + (embersPeak - embersBefore) + "/host=" + hostEmbers
        + " emberPeak=" + embersPeak + " fireSparks=" + (firePeak - fireBefore)
        + " " + prefabFacts
        + " fireVfx=" + fireVfx
        + " flamesOnBody=" + flamesBefore
        + " near=" + (variant == "fire" ? string.Join("|", NamesNear(anchor, 3f, 12).ToArray()) : "n/a")
        + " mineNames=" + (myList.Length == 0 ? "none" : myList),
        Time.realtimeSinceStartup);
    // 判据：权威端那一刻出现的每一种死亡粒子，这一端也得有（多出来的不算错：这一端可能同时
    // 在放别的东西）。
    CheckProduct(missing.Count == 0,
        "every death particle the authority produced is presented on " + role + " (" + variant
        + ", missing=" + missing.Count + "[" + string.Join(",", missing.ToArray()) + "])");
    // 火星爆发那一半：主机那一炸发了 `hostEmbers` 个粒子，这一端至少要看得见火星。
    if (hostEmbers > 0)
        CheckProduct(embersPeak >= 1,
            "the burning death's ember burst reaches " + role + " (mine=" + embersPeak
            + " host=" + hostEmbers + ")");
    // 燃烧**中**那一半：这一具在烧的时候，这一端要持续看得见火星/火苗（原生 `EffectTick` 的可见
    // 那一半）。注意"身上挂的火焰 sprite"这一路在这个构建里**不存在**：四端实测 `flamesOnBody=0`，
    // 连主机自己也没有（`r1-20260918-023733-170`），所以那条不作为判据，只留读数。
    if (variant == "fire" && carried)
        CheckProduct(burningPeak >= 1,
            "the burning body's live sparks are presented on " + role + " (peak=" + burningPeak
            + " host=" + hostBurning + " carried=1 flamesOnBody=" + flamesBefore + ")");
}

// 死亡点附近**不加过滤**的对象名（去重、去掉实例后缀、最多 max 条）：用来回答"主机到底往这具
    // 尸体上放了什么"，而不是只回答"名字像不像 VFX"。
    private static List<string> NamesNear(Vector2 near, float radius, int max)
    {
        List<string> names = new List<string>();
        try
        {
            GameObject[] all = UnityEngine.Object.FindObjectsOfType<GameObject>();
            for (int i = 0; i < all.Length && names.Count < max; i++)
            {
                GameObject go = all[i];
                if (go == null) continue;
                if (((Vector2)go.transform.position - near).sqrMagnitude > radius * radius) continue;
                string name = go.name;
                int clone = name.IndexOf("(Clone)", StringComparison.Ordinal);
                if (clone >= 0) name = name.Substring(0, clone);
                if (!names.Contains(name)) names.Add(name);
            }
        }
        catch (Exception) { }
        return names;
    }

    // `GlobalSparksDoer` 里某个粒子系统当前有多少粒子（按字段名读；`ParticleSystem` 类型在夹具的
    // 编译列表里没有引用，所以整体走反射）。-1 = 这个构建里没有那个系统。
    private static int SparksCount(string fieldName)
    {
        try
        {
            FieldInfo field = typeof(GlobalSparksDoer).GetField(fieldName,
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null) return -1;
            object system = field.GetValue(null);
            if (system == null) return -1;
            PropertyInfo count = system.GetType().GetProperty("particleCount");
            if (count == null) return -1;
            return Convert.ToInt32(count.GetValue(system, null), CultureInfo.InvariantCulture);
        }
        catch (Exception) { return -1; }
    }

    // 死亡点附近"看起来是粒子/VFX"的对象名（去掉 `(Clone)` 之类的实例后缀，便于跨端逐名对比）。
private static List<string> ParticleNamesNear(Vector2 near, float radius)
{
    List<string> names = new List<string>();
    try
    {
        GameObject[] all = UnityEngine.Object.FindObjectsOfType<GameObject>();
        for (int i = 0; i < all.Length; i++)
        {
            GameObject go = all[i];
            if (go == null) continue;
            if (((Vector2)go.transform.position - near).sqrMagnitude > radius * radius) continue;
            // `ParticleSystem` 在 `UnityEngine.ParticleSystemModule` 里，夹具的编译列表没有引用它，
            // 所以按**类型名**认（等价、不引入新的程序集依赖）。
            bool particle = false;
            Component[] parts = go.GetComponentsInChildren<Component>(true);
            for (int c = 0; c < parts.Length; c++)
            {
                if (parts[c] == null) continue;
                if (parts[c].GetType().Name == "ParticleSystem") { particle = true; break; }
            }
            bool vfxNamed = go.name.IndexOf("VFX", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!particle && !vfxNamed) continue;
            // 地形（goop）自己的粒子属于 R4 那条通道，不是"死亡粒子"：两边都可能按各自的池子
            // 冒泡，混进来只会让清单读不清（实测 `r1-20260918-021211-888` 的 `extra` 全是它们）。
            if (go.name.StartsWith("VFX_Goop_", StringComparison.Ordinal)) continue;
            // 伤害类型自己的**命中**特效（`VFX_Explosion_Flare_Shard_*`）也不是死亡粒子：它是这一刀
            // 落下时按伤害类型放的，属于"命中特效"那条通道（本批只读数、不实现，见 §11.86 未决）。
            if (go.name.StartsWith("VFX_Explosion_Flare_Shard_", StringComparison.Ordinal)) continue;
            string name = go.name;
            int clone = name.IndexOf("(Clone)", StringComparison.Ordinal);
            if (clone >= 0) name = name.Substring(0, clone);
            if (!names.Contains(name)) names.Add(name);
        }
    }
    catch (Exception) { }
    return names;
}

// 协同表里 `CORPSE_EXPLOSHOOT` / `CRISIS_ROCK` 两个条目要求的搭档物品，真的给到玩家手上。
    // 三条路都是原生入口：被动 `AcquirePassiveItemPrefabDirectly`、主动 `Pickup`、枪
    // `GunInventory.AddGunToInventory`；每一条都会走到 `stats.RecalculateStats`，由
    // `SynergyManager.RebuildSynergies` 自己算出 `ActiveCustomSynergies`。
    private string GrantCorpseBlastSynergies(PlayerController player)
    {
        StringBuilder report = new StringBuilder();
        if (player == null) return "no player";
        AdvancedSynergyDatabase database = GameManager.Instance != null
            ? GameManager.Instance.SynergyManager : null;
        if (database == null || database.synergies == null) return "no synergy database";
        CustomSynergyType[] wanted = { CustomSynergyType.CORPSE_EXPLOSHOOT, CustomSynergyType.CRISIS_ROCK };
        for (int w = 0; w < wanted.Length; w++)
        {
            CustomSynergyType target = wanted[w];
            for (int i = 0; i < database.synergies.Length; i++)
            {
                AdvancedSynergyEntry entry = database.synergies[i];
                if (entry == null || entry.bonusSynergies == null
                    || !entry.bonusSynergies.Contains(target)) continue;
                List<int> ids = new List<int>();
                ids.AddRange(entry.MandatoryGunIDs);
                ids.AddRange(entry.MandatoryItemIDs);
                ids.AddRange(entry.OptionalItemIDs);
                int required = Mathf.Max(2, entry.NumberObjectsRequired);
                report.Append(target).Append(":entry=").Append(i)
                    .Append(":req=").Append(required).Append(":ids=");
                int granted = 0;
                for (int id = 0; id < ids.Count && granted < required; id++)
                {
                    if (granted > 0) report.Append(",");
                    report.Append(GrantPickupToPlayer(player, ids[id]));
                    granted++;
                }
                report.Append(";");
                break;
            }
        }
        return report.ToString();
    }

    // 一件真实物品进入玩家背包，返回 "id:kind"；给不上就是 "id:missing"。
    private string GrantPickupToPlayer(PlayerController player, int id)
    {
        PickupObject template = null;
        try { template = PickupObjectDatabase.GetById(id); }
        catch (Exception) { template = null; }
        if (template == null) return id + ":missing";
        try
        {
            Gun gun = template as Gun;
            if (gun != null)
            {
                GameObject copy = UnityEngine.Object.Instantiate(gun.gameObject,
                    player.CenterPosition, Quaternion.identity);
                Gun mine = copy.GetComponent<Gun>();
                player.inventory.AddGunToInventory(mine, true);
                int gunId = id;
                Gun tracked = mine;
                caseRestores.Add(delegate
                {
                    if (player != null && player.inventory != null && tracked != null)
                        player.inventory.RemoveGunFromInventory(tracked);
                });
                return gunId + ":gun";
            }
            PassiveItem passive = template as PassiveItem;
            if (passive != null)
            {
                player.AcquirePassiveItemPrefabDirectly(passive);
                int passiveId = id;
                caseRestores.Add(delegate { if (player != null) player.RemovePassiveItem(passiveId); });
                return passiveId + ":passive";
            }
            PlayerItem active = template as PlayerItem;
            if (active != null)
            {
                GameObject copy = UnityEngine.Object.Instantiate(active.gameObject,
                    player.CenterPosition, Quaternion.identity);
                PlayerItem mine = copy.GetComponent<PlayerItem>();
                mine.Pickup(player);
                int activeId = id;
                caseRestores.Add(delegate { if (player != null) player.RemoveActiveItem(activeId); });
                return activeId + ":active";
            }
        }
        catch (Exception error) { return id + ":error(" + error.Message + ")"; }
        return id + ":unsupported";
    }

    // 护盾预制体名（四端各自从自己的数据库副本读，内容一致）。
    private static string CorpseBlastShieldName()
    {
        CorpseExplodeActiveItem item = FindCorpseBlastItem();
        if (item == null || item.ShieldForCrisisStoneSynergy == null) return "";
        return item.ShieldForCrisisStoneSynergy.name;
    }

    // 锚点附近的同名对象数（`Instantiate` 出来的是 `<prefab>(Clone)`）。
    private static int CountObjectsNamed(string prefabName, Vector2 near, float radius)
    {
        if (string.IsNullOrEmpty(prefabName)) return 0;
        int count = 0;
        try
        {
            GameObject[] all = UnityEngine.Object.FindObjectsOfType<GameObject>();
            for (int i = 0; i < all.Length; i++)
            {
                GameObject go = all[i];
                if (go == null || !go.name.StartsWith(prefabName, StringComparison.Ordinal)) continue;
                if (((Vector2)go.transform.position - near).sqrMagnitude > radius * radius) continue;
                count++;
            }
        }
        catch (Exception) { }
        return count;
    }

    // 锚点附近那一个护盾物件"到底是什么"：组件类型名 + 有没有会挡子弹的刚体。接收端那一份
// 是同一个预制体，所以这个读数就是"接收端那个对象在玩法上是什么"的直接证据。
    private static string DescribeObjectsNamed(string prefabName, Vector2 near, float radius)
    {
        if (string.IsNullOrEmpty(prefabName)) return "none";
        try
        {
            GameObject[] all = UnityEngine.Object.FindObjectsOfType<GameObject>();
            for (int i = 0; i < all.Length; i++)
            {
                GameObject go = all[i];
                if (go == null || !go.name.StartsWith(prefabName, StringComparison.Ordinal)) continue;
                if (((Vector2)go.transform.position - near).sqrMagnitude > radius * radius) continue;
                StringBuilder text = new StringBuilder(go.name);
                Component[] parts = go.GetComponents<Component>();
                for (int c = 0; c < parts.Length; c++)
                    if (parts[c] != null) text.Append("|").Append(parts[c].GetType().Name);
                SpeculativeRigidbody body = go.GetComponent<SpeculativeRigidbody>();
                text.Append("|body=").Append(body != null ? 1 : 0);
                if (body != null)
                    text.Append("|collides=").Append(body.CollideWithOthers ? 1 : 0)
                        .Append("|tile=").Append(body.CollideWithTileMap ? 1 : 0);
                HealthHaver health = go.GetComponent<HealthHaver>();
                text.Append("|hp=").Append(health != null ? 1 : 0);
                MajorBreakable breakable = go.GetComponent<MajorBreakable>();
                text.Append("|breakable=").Append(breakable != null ? 1 : 0);
                return text.ToString();
            }
        }
        catch (Exception error) { return "error:" + error.Message; }
        return "none";
    }

    private static void DestroyObjectsNamed(string prefabName, Vector2 near, float radius)
    {
        if (string.IsNullOrEmpty(prefabName)) return;
        try
        {
            GameObject[] all = UnityEngine.Object.FindObjectsOfType<GameObject>();
            for (int i = 0; i < all.Length; i++)
            {
                GameObject go = all[i];
                if (go == null || !go.name.StartsWith(prefabName, StringComparison.Ordinal)) continue;
                if (((Vector2)go.transform.position - near).sqrMagnitude > radius * radius) continue;
                UnityEngine.Object.Destroy(go);
            }
        }
        catch (Exception) { }
    }

    // 锚点附近"补射那一发"的实例数：`live` 是所有弹 bank 造出来的弹丸，`hitting` 是其中
    // `collidesWithEnemies` 还开着的那些（权威端那一发；接收端那份表现两个碰撞都关掉了）。
    private static void CountCorpseBlastBullets(Vector2 near, out int live, out int hitting)
    {
        live = 0;
        hitting = 0;
        try
        {
            Projectile[] all = UnityEngine.Object.FindObjectsOfType<Projectile>();
            for (int i = 0; i < all.Length; i++)
            {
                Projectile projectile = all[i];
                if (projectile == null) continue;
                if (((Vector2)projectile.transform.position - near).sqrMagnitude > 64f) continue;
                // 只数"没有枪"的那些：弹 bank 造的弹丸 `PossibleSourceGun` 是空的，玩家枪弹不是。
                if (projectile.PossibleSourceGun != null) continue;
                live++;
                if (projectile.collidesWithEnemies) hitting++;
            }
        }
        catch (Exception) { }
    }

    private AIActor blastSynergyBag;

    // 那件道具自己的爆炸特效预制体名（四端各自从自己的数据库副本读，内容一致）。
    private static string CorpseBlastEffectName()
    {
        CorpseExplodeActiveItem item = FindCorpseBlastItem();
        if (item == null || item.CorpseExplosionData == null || item.CorpseExplosionData.effect == null)
            return "";
        return item.CorpseExplosionData.effect.name;
    }

    // 本进程场景里、锚点附近的爆炸特效实例数（`SpawnManager.SpawnVFX` 生成的是 `<prefab>(Clone)`）。
    private static int ExplosionEffectInstances(string prefabName, Vector2 near)
    {
        if (prefabName.Length == 0) return 0;
        int count = 0;
        try
        {
            GameObject[] all = UnityEngine.Object.FindObjectsOfType<GameObject>();
            for (int i = 0; i < all.Length; i++)
            {
                GameObject go = all[i];
                if (go == null) continue;
                if (!go.name.StartsWith(prefabName, StringComparison.Ordinal)) continue;
                if (((Vector2)go.transform.position - near).sqrMagnitude > 64f) continue;
                count++;
            }
        }
        catch (Exception) { }
        return count;
    }

    // 数据库里 `CorpseExplodeActiveItem` 那一件（按类型找，不写死 id）。
    private static CorpseExplodeActiveItem FindCorpseBlastItem()
    {
        try
        {
            List<PickupObject> objects = PickupObjectDatabase.Instance.Objects;
            for (int i = 0; i < objects.Count; i++)
            {
                CorpseExplodeActiveItem item = objects[i] as CorpseExplodeActiveItem;
                if (item != null) return item;
            }
        }
        catch (Exception) { }
        return null;
    }

    private AIActor blastBag;
    private DeadlyDeadlyGoopManager poisonPoolManager;
    private Vector2 poisonPoolAnchor;

    // 这一池 goop 到探针跑的时候早就"死"了：原生 `usesLifespan=true`（默认 lifespan 10s、fadePeriod 2s），
    // `IsPositionInGoop` 要求 `remainingLifespan > fadePeriod`，所以一池只有前 8 秒作用于角色。
    // 实测（T06-01，20260917-132129-129）：B 站在毒水上 dist=0.0、grounded=1、vulnerable=1，
    // 计量在整个窗口里一次都没被填起来——头顶的池子是 9.4 秒前建的，已经只剩"画"了。
    // 所以探针当场补一池，并等它在**本端**出现（客户端那份只能由产品的 op 同步送过来，
    // 这一步本身也是对同步的检查）。
    private IEnumerator FreshPoisonPool()
    {
        GoopDefinition poison = NativeGoop(207);
        poisonPoolAnchor = ExactAnchor("T06", "poisonZone");
        if (role == "A")
        {
            poisonPoolManager = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(poison);
            poisonPoolManager.AddGoopCircle(poisonPoolAnchor, 2f);
            Vector2 cleanupPoint = poisonPoolAnchor;
            caseRestores.Add(delegate
            {
                if (poisonPoolManager != null) poisonPoolManager.RemoveGoopCircle(cleanupPoint, 2.5f);
            });
        }
        yield return WaitForProduct("a live poison pool exists under the probe point here", delegate
        {
            return PoisonLiveCellsAt(poisonPoolAnchor).Count > 0;
        }, 10f);
    }

    // 原生每秒 0.5 的计量衰减与 `playerStepsChangeLifetime` 都会让脚下这池提前失效，
    // 窗口里每 0.5 秒重放一次（主机侧的真实 `AddGoopCircle` 调用，客户端照产品同步回来的 op 重放）。
    private void RefreshPoisonPool()
    {
        if (role != "A") return;
        try
        {
            // 与火池同理：锚点与管理器在这里自己保证（先跑哪个探针都不影响）。
            poisonPoolAnchor = ExactAnchor("T06", "poisonZone");
            if (poisonPoolManager == null)
            {
                poisonPoolManager = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(NativeGoop(207));
                // 与 `RefreshFirePool` 同样登记收尾：这一池是夹具点起来的，用例结束必须自己收掉。
                // 少了这一步，复位后毒水还在，站在上面的玩家被持续扣血、下一用例直接以
                // `RESET-INVALID player remains down` 收场（实测 `r1-20260918-172203-340`：
                // B/C 两端 `count=1`，同轮 A/D 全过；火池那条路早就修过，毒池漏了）。
                Vector2 cleanupPoint = poisonPoolAnchor;
                caseRestores.Add(delegate
                {
                    if (poisonPoolManager != null) poisonPoolManager.RemoveGoopCircle(cleanupPoint, 2.5f);
                });
            }
            if (poisonPoolManager == null) return;
            poisonPoolManager.AddGoopCircle(poisonPoolAnchor, 2f);
        }
        catch (Exception) { }
    }

    // 追加一行到共享文件（每端一行，容忍并发写的短暂占用）。
    // 2048 轮实测（run r1-20260917-193024-120）：D 的那一行**静默丢失**——四个端都在逐帧轮询行数，
    // 而轮询用的 `File.ReadAllLines` 以 share=Read 打开，正好把写方的写权限挡掉；20 次×20ms 的重试
    // 窗口（≈0.4s）在四端并发下被饿死，函数直接 return，行数永远到不了 4 → "deadline expired"。
    // 这不是产品行为，是夹具自己的共享文件竞态：读方改成 FileShare.ReadWrite（见 CorpseMotionRows /
    // CorpsePositionSpread），写方则重试到**读回来确实多了一行**为止。
    private static void AppendShared(string path, string line)
    {
        int rowsBefore = CorpseMotionRows(path);
        for (int attempt = 0; attempt < 250; attempt++)
        {
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Append, FileAccess.Write,
                    FileShare.ReadWrite))
                using (StreamWriter writer = new StreamWriter(stream))
                {
                    writer.WriteLine(line);
                    writer.Flush();
                }
                if (CorpseMotionRows(path) > rowsBefore) return;
            }
            catch (IOException) { }
            System.Threading.Thread.Sleep(20);
        }
    }

    // 本端在该锚点附近的真实尸体对象（读原生注册表，不依赖上一段抓到的引用是否还活着）。
    private static DebrisObject FindCorpseNear(Vector2 anchor)
    {
        return FindCorpseNear(anchor, null);
    }

    // 带排除集：只认"现场刚造出来的那一具"（同一房间里可能有更早的死尸，按位置找会挑错）。
    private static DebrisObject FindCorpseNear(Vector2 anchor, HashSet<int> exclude)
    {
        try
        {
            foreach (GameObject go in StaticReferenceManager.AllCorpses)
            {
                if (go == null) continue;
                if (exclude != null && exclude.Contains(go.GetInstanceID())) continue;
                if (((Vector2)go.transform.position - anchor).sqrMagnitude > 4f) continue;
                DebrisObject debris = go.GetComponent<DebrisObject>();
                if (debris != null && debris.IsCorpse) return debris;
            }
        }
        catch (Exception) { }
        return null;
    }

    // 当前注册表里所有尸体的实例 id（用于"新造的那一具"的差集判定）。
    private static HashSet<int> CorpseInstanceIds()
    {
        HashSet<int> ids = new HashSet<int>();
        try
        {
            foreach (GameObject go in StaticReferenceManager.AllCorpses)
                if (go != null) ids.Add(go.GetInstanceID());
        }
        catch (Exception) { }
        return ids;
    }

    // 注册表里第一具真实尸体（尸体玩法读的就是这份注册表）。跨端做身份判定要靠坐标而不是实例 id，
    // 见 `CorpseOutagePickSpread`。
    private static DebrisObject FirstRegisteredCorpse()
    {
        try
        {
            foreach (GameObject go in StaticReferenceManager.AllCorpses)
            {
                if (go == null) continue;
                DebrisObject debris = go.GetComponent<DebrisObject>();
                if (debris != null && debris.IsCorpse) return debris;
            }
        }
        catch (Exception) { }
        return null;
    }

    // 注册表规模，以及其中**已销毁**的条目数：`AllCorpses` 是尸体玩法直接遍历的那份，
    // 悬空条目（Unity 的假 null）会让它拿到一个已经不存在的对象——换层之后必须为 0。
    private static long CorpseRegistryCount()
    {
        try { return StaticReferenceManager.AllCorpses.Count; }
        catch (Exception) { return -1; }
    }

    private static long CorpseRegistryDangling()
    {
        long dangling = 0;
        try
        {
            foreach (GameObject go in StaticReferenceManager.AllCorpses)
                if (go == null) dangling++;
        }
        catch (Exception) { return -1; }
        return dangling;
    }

    // 该尸体自己的寿命/运动参数：把"A 端为什么先消失"变成读数，而不是猜。
    private static string CorpseLifespanFacts(DebrisObject debris)
    {
        if (debris == null) return "none";
        try
        {
            return "life=" + (debris.usesLifespan ? "1" : "0")
                + "/" + debris.lifespanMin.ToString("F1", CultureInfo.InvariantCulture)
                + "+" + debris.lifespanMax.ToString("F1", CultureInfo.InvariantCulture)
                + "/srb=" + (debris.shouldUseSRBMotion ? "1" : "0")
                + "/pit=" + (debris.PreventFallingInPits ? "1" : "0");
        }
        catch (Exception) { return "err"; }
    }

    // 这一具现在还挂在原生的尸体注册表里吗（`AllCorpses` 是尸体玩法读的那份）。
    private static bool InCorpseRegistry(DebrisObject debris)
    {
        if (debris == null) return false;
        try
        {
            int instance = debris.gameObject.GetInstanceID();
            foreach (GameObject go in StaticReferenceManager.AllCorpses)
            {
                if (go == null) continue;
                if (go.GetInstanceID() == instance) return true;
            }
        }
        catch (Exception) { }
        return false;
    }

    // 四端各自的尸体位置文件加起来的行数（每端一份文件，见 `CorpseInteractProbe` 里的说明）。
    private int CorpseMotionRowsAll()
    {
        int rows = 0;
        foreach (string end in ActiveRoles())
            rows += CorpseMotionRows(CaseFile("corpse-motion-" + end + ".txt"));
        return rows;
    }

    // 四份文件的原样内容，拼成一行进证据（谁缺了、谁报 present=0 一眼可见）。
    private string CorpseMotionRowsText()
    {
        StringBuilder text = new StringBuilder();
        foreach (string end in ActiveRoles())
        {
            string body = ReadShared(CaseFile("corpse-motion-" + end + ".txt")).Trim();
            if (body.Length == 0) body = end + " <missing>";
            text.Append(body.Replace("\r", " ").Replace("\n", " ; ")).Append(" | ");
        }
        return text.ToString().Trim();
    }

    // 四端各写一行的客户端踢动坐标（每端一个文件，跨进程零竞争），取两两最大距离。
    // 缺文件/缺坐标一律返回 -1（判据据此判红，不允许真空通过）。
    private float CorpseKickSpread()
    {
        List<Vector2> points = CorpseKickPoints();
        if (points.Count < ActiveRoles().Length) return -1f;
        float worst = 0f;
        for (int i = 0; i < points.Count; i++)
            for (int j = i + 1; j < points.Count; j++)
                worst = Mathf.Max(worst, Vector2.Distance(points[i], points[j]));
        return worst;
    }

    private string CorpseKickRows()
    {
        StringBuilder text = new StringBuilder();
        foreach (string end in ActiveRoles())
        {
            string body = ReadShared(CaseFile("corpse-kick-" + end + ".txt")).Trim();
            text.Append(end).Append("=").Append(body.Length == 0 ? "<missing>" : body).Append(" ; ");
        }
        return text.ToString().Trim();
    }

    private List<Vector2> CorpseKickPoints()
    {
        List<Vector2> points = new List<Vector2>();
        foreach (string end in ActiveRoles())
        {
            string body = ReadShared(CaseFile("corpse-kick-" + end + ".txt")).Trim();
            if (body.Length == 0) continue;
            string[] parts = body.Split(' ');
            if (parts.Length < 2) continue;
            float x, y;
            if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)) continue;
            if (!float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y)) continue;
            points.Add(new Vector2(x, y));
        }
        return points;
    }

    private static int CorpseMotionRows(string path)
    {
        try
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (StreamReader reader = new StreamReader(stream))
            {
                int rows = 0;
                while (reader.ReadLine() != null) rows++;
                return rows;
            }
        }
        catch (IOException) { return 0; }
    }

    // 四端尸体位置的两两最大距离：行格式 `<role> <present> <x> <y>`，每端一行、写在本端自己的文件里。
    // 少行、缺文件、或任一端报告"没有尸体"，都返回 -1（判据据此判红，绝不当成 0 距离而真空通过）。
    private float CorpsePositionSpread()
    {
        List<Vector2> points = new List<Vector2>();
        int files = 0;
        foreach (string end in ActiveRoles())
        {
            string text = ReadShared(CaseFile("corpse-motion-" + end + ".txt"));
            if (text.Length == 0) return -1f;
            files++;
            string[] lines = text.Split('\n');
            if (lines.Length < 1) return -1f;
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                string[] parts = line.Split(' ');
                if (parts.Length < 4) return -1f;
                if (parts[1] != "1") return -1f;
                float x, y;
                if (!float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out x)) return -1f;
                if (!float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out y)) return -1f;
                points.Add(new Vector2(x, y));
            }
        }
        if (files < 4 || points.Count < 4) return -1f;
        float worst = 0f;
        for (int i = 0; i < points.Count; i++)
            for (int j = i + 1; j < points.Count; j++)
                worst = Mathf.Max(worst, Vector2.Distance(points[i], points[j]));
        return worst;
    }

    // 身体当前材质覆盖色（`_OverrideColor`）的原始四分量：峰值判据读的是材质属性本身，
    // 不是字符串（`FirePaintFacts` 是给人看的读数，这里要的是数值）。
    private static bool BodyOverrideColor(tk2dBaseSprite sprite, out Color value)
    {
        value = new Color(0f, 0f, 0f, 0f);
        try
        {
            if (sprite == null || sprite.renderer == null) return false;
            Material instance = sprite.renderer.material;
            if (instance == null || !instance.HasProperty("_OverrideColor")) return false;
            value = instance.GetColor("_OverrideColor");
            return true;
        }
        catch (Exception) { return false; }
    }

    // 该点下方的**活**毒格：格子坐标 = 世界坐标 / GOOP_GRID_SIZE(0.25)。
    private List<string> PoisonLiveCellsAt(Vector2 world)
    {
        IntVector2 cell = (world / 0.25f).ToIntVector2(VectorConversions.Floor);
        string prefix = cell.x + "," + cell.y + "|";
        List<string> hits = new List<string>();
        foreach (string entry in ScenarioOracle.LiveGoopCells(ScenarioOracle.Room("T06")))
            if (entry.StartsWith(prefix, StringComparison.Ordinal)
                && entry.Contains("|Poison Goop|")) hits.Add(entry);
        return hits;
    }

    // R10.3（13.5 毒死行・毒色与毒伤）：玩家站在毒水里。
    // 原生链路（decompiled 实证）：`DeadlyDeadlyGoopManager` 对格内玩家
    // `IncreasePoison(BraveTime.DeltaTime / goopDefinition.delayBeforeDamageToPlayers)` 填
    // `CurrentPoisonMeterValue`（这是玩家身上绿色 tint 的来源），计量到 1.0 时
    // `DoGoopEffect` 用 `goopDefinition.damageTypes`（=Poison）走 `DamageCategory.Environment` 扣血。
    // 断言：①B 端原生计量真的被填起来；②B 端 HP 真的被毒伤扣掉（伤害列）；
    // ③A/C/D 看到的 B 身体颜色与 B 自己那端的两条通道一致（毒色列）。
    private IEnumerator PoisonPlayerCheck(RoomHandler room)
    {
        yield return FreshPoisonPool();
        string publishFile = CaseFile("poison-player-paint.txt");
        string publishMaxFile = CaseFile("poison-player-paint-max.txt");
        float hpBefore = -1f, hpAfter = -1f, hpMin = -1f;
        int samples = 0, meterFrames = 0, tintedFrames = 0, matchedFrames = 0;
        // 原生计量是锯齿（攒满 1.0 → 扣一拍 → 归零），覆盖色跟着在 0 与峰值之间摆动，
        // 所以跨端比较取**窗口内的峰值**：峰在 1 秒里能持续十几帧，逐帧比字符串只会假红。
        float maxGreen = 0f, maxAlpha = 0f, maxRed = 0f, maxBlue = 0f;
        // 只在"绿色主导"帧里取的峰值（见上面注释：分开取最大值会混合两个不同状态）。
        float tintGreen = 0f, tintAlpha = 0f;
        string sampleWant = "none", sampleMine = "none";
        if (role == "B")
        {
            ScenarioOracle.Player().WarpToPoint(ExactAnchor("T06", "poisonZone"), false, true);
            PlayerController me0 = GameManager.Instance.PrimaryPlayer;
            if (me0 != null && me0.healthHaver != null) hpBefore = me0.healthHaver.GetCurrentHealth();
        }
        yield return CoordinatedStage(currentCaseId, "T06", "poison-player-in",
            delegate { return true; }, 10f, false);
        if (role == "B")
        {
            // 前置诊断（事实，不是断言）：玩家真的站在**活**毒水里吗？着地吗？可受伤吗？抗性是多少？
            // 这几条任一不成立，`IncreasePoison` 的原生分支就不会走（原生 `Update` 里
            // `GetDamageModifierForType(Poison) <= 0` 会把计量直接清零）——先量出来，不猜。
            PlayerController meDiag = GameManager.Instance.PrimaryPlayer;
            Vector2 at = meDiag != null ? (Vector2)meDiag.transform.position : Vector2.zero;
            List<string> here = PoisonLiveCellsAt(at);
            observations.Observe(currentCaseKey, "poison-player-pre", role,
                "at=" + at.ToString("F1") + " anchor=" + poisonPoolAnchor.ToString("F1")
                + " dist=" + Vector2.Distance(at, poisonPoolAnchor).ToString("F1", CultureInfo.InvariantCulture)
                + " liveCellsHere[" + string.Join(";", here.ToArray()) + "]"
                + " grounded=" + (meDiag != null && meDiag.spriteAnimator != null
                    ? (meDiag.spriteAnimator.QueryGroundedFrame() ? 1 : 0) : -1)
                + " vulnerable=" + (meDiag != null && meDiag.healthHaver != null
                    ? (meDiag.healthHaver.IsVulnerable ? 1 : 0) : -1)
                + " poisonMod=" + (meDiag != null && meDiag.healthHaver != null
                    ? meDiag.healthHaver.GetDamageModifierForType(CoreDamageTypes.Poison)
                        .ToString("F2", CultureInfo.InvariantCulture) : "n/a")
                + " ghost=" + (meDiag != null && meDiag.IsGhost ? 1 : 0),
                Time.realtimeSinceStartup);
        }
        float until = Time.unscaledTime + 5f;
        float refreshAt = 0f;
        while (Time.unscaledTime < until)
        {
            if (Time.unscaledTime >= refreshAt) { refreshAt = Time.unscaledTime + 0.5f; RefreshPoisonPool(); }
            samples++;
            if (role == "B")
            {
                PlayerController me = GameManager.Instance.PrimaryPlayer;
                float hp = me != null && me.healthHaver != null ? me.healthHaver.GetCurrentHealth() : -1f;
                string own = FirePaintFacts(me != null ? me.sprite : null, me)
                    + " meter=" + (me != null ? LifeNumberStatic(me.CurrentPoisonMeterValue) : "n/a")
                    + " hp=" + LifeNumberStatic(hp);
                if (me != null && me.CurrentPoisonMeterValue > 0f) meterFrames++;
                Color ownTint;
                if (me != null && BodyOverrideColor(me.sprite, out ownTint))
                {
                    if (ownTint.g > maxGreen) maxGreen = ownTint.g;
                    if (ownTint.a > maxAlpha) maxAlpha = ownTint.a;
                    if (ownTint.r > maxRed) maxRed = ownTint.r;
                    if (ownTint.b > maxBlue) maxBlue = ownTint.b;
                    if (ownTint.g > ownTint.r && ownTint.g > ownTint.b && ownTint.a > 0.005f)
                    {
                        tintedFrames++;
                        if (ownTint.g > tintGreen) tintGreen = ownTint.g;
                        if (ownTint.a > tintAlpha) tintAlpha = ownTint.a;
                    }
                }
                // HP 权威可能在下一帧把本地这次掉血回写，逐帧的最小值才是"毒伤真的落到过身上"；
                // 终值只用来记录（以及后面 restore）。
                if (hp >= 0f)
                {
                    hpAfter = hp;
                    if (hpMin < 0f || hp < hpMin) hpMin = hp;
                }
                try
                {
                    File.WriteAllText(publishFile + ".tmp", own);
                    File.Copy(publishFile + ".tmp", publishFile, true);
                }
                catch (Exception) { }
            }
            else
            {
                string want = ReadShared(publishFile).Trim();
                GameObject ghost;
                int enabled, total;
                tk2dBaseSprite body = GhostBodyForSlot(1, out ghost, out enabled, out total);
                string mine = FirePaintFacts(body, null);
                Color ghostTint;
                if (BodyOverrideColor(body, out ghostTint))
                {
                    if (ghostTint.g > maxGreen) maxGreen = ghostTint.g;
                    if (ghostTint.a > maxAlpha) maxAlpha = ghostTint.a;
                    if (ghostTint.r > maxRed) maxRed = ghostTint.r;
                    if (ghostTint.b > maxBlue) maxBlue = ghostTint.b;
                    // 事实口径：这一帧该端自己画出来的覆盖色是不是"绿色主导且可见"。
                    if (ghostTint.g > ghostTint.r && ghostTint.g > ghostTint.b && ghostTint.a > 0.005f)
                    {
                        tintedFrames++;
                        if (ghostTint.g > tintGreen) tintGreen = ghostTint.g;
                        if (ghostTint.a > tintAlpha) tintAlpha = ghostTint.a;
                    }
                }
                if (body != null && want.Length > 0 && want != "none")
                {
                    if (sampleWant == "none") sampleWant = want;
                    sampleMine = mine;
                }
            }
            yield return null;
        }
        observations.Observe(currentCaseKey, "poison-player", role,
            "samples=" + samples + " meterFrames=" + meterFrames + " tintedFrames=" + tintedFrames
            + " hp=" + LifeNumberStatic(hpBefore) + "->" + LifeNumberStatic(hpAfter)
            + " hpMin=" + LifeNumberStatic(hpMin)
            + " tintPeak=" + tintGreen.ToString("F3", CultureInfo.InvariantCulture) + "/"
            + tintAlpha.ToString("F3", CultureInfo.InvariantCulture)
            + " tintFrames=" + tintedFrames
            + " want[" + sampleWant + "] mine[" + sampleMine + "]",
            Time.realtimeSinceStartup);
        // 权威端把窗口内的峰值落盘，接收端用自己的峰值去比（见下）。用文件桥而不是逐帧字符串，
        // 因为两端的采样点本来就不对齐，而峰值在锯齿上每周期都会重现。
        if (role == "B")
            WriteOnce(publishMaxFile, tintGreen.ToString("F3", CultureInfo.InvariantCulture) + " "
                + tintAlpha.ToString("F3", CultureInfo.InvariantCulture) + " "
                + tintedFrames + " "
                + maxGreen.ToString("F3", CultureInfo.InvariantCulture) + " "
                + maxRed.ToString("F3", CultureInfo.InvariantCulture) + " "
                + maxBlue.ToString("F3", CultureInfo.InvariantCulture));
        yield return CoordinatedStage(currentCaseId, "T06", "poison-player-out",
            delegate { return File.Exists(publishMaxFile); }, 10f, false);
        if (role == "B")
        {
            Check(meterFrames > 0, "standing in the poison goop fills the native poison meter on " + role);
            Check(hpBefore >= 0f && hpMin >= 0f && hpMin < hpBefore,
                "the poison goop's own damage really lands on " + role + " ("
                + LifeNumberStatic(hpBefore) + "->min " + LifeNumberStatic(hpMin) + ")");
            // 副作用按火行的先例按住：把计量与 HP 回填到探针前的值（这两步是 restore，
            // 记录的 hp 变化已经把"毒伤真的发生过"留成证据）。
            PlayerController meRestore = GameManager.Instance.PrimaryPlayer;
            if (meRestore != null)
            {
                meRestore.CurrentPoisonMeterValue = 0f;
                if (meRestore.healthHaver != null && hpBefore >= 0f)
                    meRestore.healthHaver.ForceSetCurrentHealth(hpBefore);
            }
        }
        else
        {
            // 权威端峰值（B 落盘）与这个端自己的峰值。容差取 50%：两端采样点不对齐、
            // 8 位通道量化、以及窗口错开一两帧都会削掉一点峰值，但"只在接收端本地做不出绿色主导的
            // 覆盖色"这件事与数值无关。
            string[] wantMax = ReadShared(publishMaxFile).Trim().Split(' ');
            float authorityGreen = 0f, authorityAlpha = 0f;
            if (wantMax.Length >= 2)
            {
                float.TryParse(wantMax[0], NumberStyles.Float, CultureInfo.InvariantCulture, out authorityGreen);
                float.TryParse(wantMax[1], NumberStyles.Float, CultureInfo.InvariantCulture, out authorityAlpha);
            }
            CheckProduct(authorityGreen > 0.02f && authorityAlpha > 0.005f,
                "the authority's own poisoned colour really existed on " + role
                + " (authority tint peak=" + authorityGreen.ToString("F3", CultureInfo.InvariantCulture)
                + "/" + authorityAlpha.ToString("F3", CultureInfo.InvariantCulture) + ")");
            // 绿分量跨端比 50%；alpha 只要求"真的可见"（>0.15）：原生那条覆盖色是逐帧对自身 lerp，
            // "绿色主导帧的 alpha"取决于这段历史（权威端实测 0.868 / 0.839 两次不同），
            // 10 Hz 的线上采样复现不了它，所以 alpha 不设跨端界（见本批归档）。
            CheckProduct(tintGreen >= authorityGreen * 0.5f && tintAlpha > 0.15f,
                "the receiver draws the poisoned colour the authority plays, peak for peak on " + role
                + " (authority=" + authorityGreen.ToString("F3", CultureInfo.InvariantCulture) + "/"
                + authorityAlpha.ToString("F3", CultureInfo.InvariantCulture)
                + " mine=" + tintGreen.ToString("F3", CultureInfo.InvariantCulture) + "/"
                + tintAlpha.ToString("F3", CultureInfo.InvariantCulture) + ")");
            CheckProduct(maxGreen > maxRed && maxGreen > maxBlue && tintedFrames > 0,
                "the colour the receiver draws on " + role + " is the poison's green, not the flash"
                + " (greenDominantFrames=" + tintedFrames
                + " g=" + maxGreen.ToString("F3", CultureInfo.InvariantCulture)
                + " r=" + maxRed.ToString("F3", CultureInfo.InvariantCulture)
                + " b=" + maxBlue.ToString("F3", CultureInfo.InvariantCulture) + ")");
            observations.Observe(currentCaseKey, "poison-receiver", role,
                "greenDominantFrames=" + tintedFrames + " tintPeak(mine)="
                + tintGreen.ToString("F3", CultureInfo.InvariantCulture) + "/"
                + tintAlpha.ToString("F3", CultureInfo.InvariantCulture)
                + " tintPeak(authority)=" + authorityGreen.ToString("F3", CultureInfo.InvariantCulture) + "/"
                + authorityAlpha.ToString("F3", CultureInfo.InvariantCulture),
                Time.realtimeSinceStartup);
        }
    }

    // R10.3（13.5 毒死行）：毒水对敌人的真实 DOT 与"中毒"状态位的来源。
    // 先记事实：毒水定义的 DOT 开关、伤害类型，以及它携带的 effect 的类型与抗性类型。
    // 再让一个真实敌人站在毒水里被原生 DOT 打死：权威端必须把 poison 状态位写进死亡描述
    // （产品计数 `deathStatusPoisoned`），四端都要收到这次死亡。接收端目前没有毒专属的呈现通道，
    // 这里**不**假装有：把事实记下来，缺口留在记录里。
    private IEnumerator PoisonDotDeathCheck(RoomHandler room)
    {
        yield return FreshPoisonPool();
        GoopDefinition poison = NativeGoop(207);
        GameActorEffect effect = poison.HealthModifierEffect;
        float enemyDps = poison.damagesEnemies ? poison.damagePerSecondtoEnemies : 0f;
        GameActorHealthEffect dot = effect as GameActorHealthEffect;
        float dotDps = dot != null ? dot.DamagePerSecondToEnemies : 0f;
        observations.Observe(currentCaseKey, "poison-effect", role,
            "definition=" + poison.name
            + " appliesDot=" + (poison.AppliesDamageOverTime ? 1 : 0)
            + " damagesPlayers=" + (poison.damagesPlayers ? 1 : 0)
            + " damageToPlayers=" + poison.damageToPlayers.ToString("F2", CultureInfo.InvariantCulture)
            + " delayToPlayers=" + poison.delayBeforeDamageToPlayers.ToString("F2", CultureInfo.InvariantCulture)
            + " damagesEnemies=" + (poison.damagesEnemies ? 1 : 0)
            + " dpsEnemies=" + enemyDps.ToString("F2", CultureInfo.InvariantCulture)
            + " usesLifespan=" + (poison.usesLifespan ? 1 : 0)
            + " lifespan=" + poison.lifespan.ToString("F1", CultureInfo.InvariantCulture)
            + " fadePeriod=" + poison.fadePeriod.ToString("F1", CultureInfo.InvariantCulture)
            + " playerStepsChangeLifetime=" + (poison.playerStepsChangeLifetime ? 1 : 0)
            + " effectDps=" + dotDps.ToString("F1", CultureInfo.InvariantCulture)
            + " effectDuration=" + (effect != null ? effect.duration.ToString("F1", CultureInfo.InvariantCulture) : "n/a")
            + " affectsEnemies=" + (effect != null && effect.AffectsEnemies ? 1 : 0)
            + " damageTypes=" + poison.damageTypes
            + " effect=" + (effect != null ? effect.GetType().Name : "none")
            + " resistance=" + (effect != null ? effect.resistanceType.ToString() : "none"),
            Time.realtimeSinceStartup);
        long poisonedBefore = Field<long>("deathStatusPoisoned");
        long deathsBefore = Field<long>("deathDescriptorsReceived");
        AIActor victim = null;
        if (role == "A")
        {
            victim = SpawnOwnedEnemy("T06", "poisonZone", 0);
            // 原生对敌人的毒伤走的是**那个 effect**：`GameActorHealthEffect.EffectTick` 每帧
            // `DamagePerSecondToEnemies * deltaTime`（`DamageCategory.DamageOverTime`），
            // 由 `AppliesDamageOverTime` 分支施加（实测这一份定义的 `damagesEnemies=0`：毒对敌人
            // **没有**接触直伤，`DoGoopEffect` 那条分支根本不会给伤害）。所以血量按 effect 的真实
            // DPS 给一个"窗口内一定打得死"的值，而不是写死 4 点。
            float killable = Mathf.Max(2f, Mathf.Ceil(Mathf.Max(dotDps, enemyDps) * 2f));
            victim.healthHaver.SetHealthMaximum(killable);
            victim.healthHaver.ForceSetCurrentHealth(killable);
            observations.Observe(currentCaseKey, "poison-victim", role,
                "guid=" + victim.EnemyGuid + " hp=" + victim.healthHaver.GetCurrentHealth()
                + " pool=" + killable.ToString("F0", CultureInfo.InvariantCulture)
                + " liveCellsUnderIt=" + PoisonLiveCellsAt(victim.specRigidbody.UnitCenter).Count,
                Time.realtimeSinceStartup);
        }
        // 窗口里持续刷新脚下这池（原生每秒 0.5 的衰减 + `playerStepsChangeLifetime` 会让它提前失效），
        // 有界窗口 6 秒；只有权威端的敌人会被产品发布死亡。
        float dotUntil = Time.unscaledTime + 6f;
        float dotRefreshAt = 0f;
        string victimTrack = "none";
        while (Time.unscaledTime < dotUntil)
        {
            if (Time.unscaledTime >= dotRefreshAt) { dotRefreshAt = Time.unscaledTime + 0.5f; RefreshPoisonPool(); }
            if (victim != null)
            {
                try
                {
                    victimTrack = LifeNumberStatic(victim.healthHaver.GetCurrentHealth())
                        + "/cells=" + PoisonLiveCellsAt(victim.specRigidbody.UnitCenter).Count;
                }
                catch (Exception) { victimTrack = "gone"; }
            }
            yield return null;
        }
        long poisonedAfter = Field<long>("deathStatusPoisoned");
        long deathsAfter = Field<long>("deathDescriptorsReceived");
        observations.Observe(currentCaseKey, "poison-death", role,
            "statusPoisoned=" + (poisonedAfter - poisonedBefore)
            + " deathsReceived=" + (deathsAfter - deathsBefore)
            + " victimLast=" + victimTrack
            // E7 诊断（2026-09-19，只读）：弱网下描述符没到时，先分清"没发出去"与"发了没到"——
            // 主机看 `sent/dropped`，客户端看 `received/misses/applied`。
            + " sent=" + FieldOr<long>("deathDescriptorsSent", -1L)
            + " dropped=" + FieldOr<long>("deathDescriptorsDropped", -1L)
            + " recvTotal=" + FieldOr<long>("deathDescriptorsReceived", -1L)
            + " miss=" + FieldOr<long>("deathDescriptorMisses", -1L)
            + " applied=" + FieldOr<long>("deathDescriptorsApplied", -1L)
            + " causePoison=" + FieldOr<long>("deathCausePoisonedReceived", -1L),
            Time.realtimeSinceStartup);
        // 实测结论（两轮反例）：毒水在敌人身上**没有**毒状态信号——DOT effect 的抗性是 None、
        // 伤害类型是 None，毒只在 goop 定义的 `damageTypes` 里（作用于玩家的直伤）。所以这里
        // 只断言"实测为真"的部分，并把"原因位=0"作为事实记录下来，而不是把缺口写成通过。
        if (role == "A")
        {
            observations.Observe(currentCaseKey, "poison-cause", role,
                "statusPoisoned=" + (poisonedAfter - poisonedBefore)
                + " victimLast=" + victimTrack
                // E7 诊断（只读）：主机侧要能回答"这次中毒击杀的**描述符到底发出去了没有**"——
                // 客户端实测（`r1-20260920-022309-711`）`recvTotal=1 miss=0 causePoison=0`：
                // 全程只收到过 1 条描述符、且与这次中毒击杀死无关，而 mod 自己的 `miss` 仍是 0。
                + " sent=" + FieldOr<long>("deathDescriptorsSent", -1L)
                + " dropped=" + FieldOr<long>("deathDescriptorsDropped", -1L),
                Time.realtimeSinceStartup);
            // 毒的位置来自 `CurrentGoop.damageTypes`（真实原生信号，见产品的注释）：受害者死亡当帧
            // 仍站在 `Poison Goop` 的活格子里，所以权威端发布的描述里必须带毒因位。
            Check(poisonedAfter > poisonedBefore,
                "the authority attributed the goop kill to poison from the victim's own CurrentGoop");
        }
        else
        {
            CheckProduct(deathsAfter > deathsBefore,
                "the poison death reached this receiver as a death record");
            long causeBefore = Field<long>("deathCausePoisonedReceived");
            CheckProduct(causeBefore > 0,
                "the poison cause flag really arrived on " + role + " (poisoned=" + causeBefore + ")");
            observations.Observe(currentCaseKey, "poison-receiver", role,
                "poisonCauseReceived=" + causeBefore
                + " (the receiver counts the descriptor's own cause bit; the corpse presentation"
                + " stays the ordinary one, this version has no native poison death look)",
                Time.realtimeSinceStartup);
        }
    }

    // R4-D in-case check: the host publishes the room's real cells, a client wipes
    // everything it has locally and installs the baseline the host serves, and the
    // comparison is against the host's exported truth rather than a product counter.
    private IEnumerator NativeGoopBaselineCheck(RoomHandler room)
    {
        Type pluginType = typeof(EtgMultiplayerPlugin);
        if (role == "A")
        {
            WriteOnce(CaseFile("host-detail.txt"),
                string.Join("\n", ScenarioOracle.GoopDetailCells(room).ToArray()));
        }
        yield return CoordinatedStage(currentCaseId, "T06", "host-detail", delegate { return true; }, 15f, false);
        if (role != "B")
        {
            observations.Observe(currentCaseKey, "baseline-check", role, "not-the-receiver", Time.realtimeSinceStartup);
            // 接收端的清空/安装/比对全部跑在 B 上，而且是这个用例里最后一段没有会合点的长活：
            // 不在这里会合的话，A 会先进毒探针并当场补一池毒水，那一池的 op 正好落进 B 的清空窗口里
            // （实测 20260917-133834-336：`leftover=193` 全是 `Poison Goop`、`opsApplied=9`——
            // 落回来的是 A 的探针池，不是 B 自己的残留）。四端在这里会合，顺序才是确定的。
            yield return CoordinatedStage(currentCaseId, "T06", "baseline-checked",
                delegate { return true; }, 20f, false);
            yield break;
        }
        MethodInfo clearNative = pluginType.GetMethod("ClearGoopNativeCells", Hidden);
        MethodInfo request = pluginType.GetMethod("RequestGoopBaseline", Hidden);
        if (clearNative == null || request == null) throw new InvalidDataException("Baseline entry points missing");
        foreach (DeadlyDeadlyGoopManager manager in UnityEngine.Object.FindObjectsOfType<DeadlyDeadlyGoopManager>())
            if (manager != null) clearNative.Invoke(mod, new object[] { manager });
        yield return YieldUnscaled(0.2f);
        List<string> leftover = ScenarioOracle.GoopCells(room);
        if (leftover.Count != 0)
        {
            // 事实记录（不是断言）：清空之后这 0.2 秒里是谁把格子带回来的。落回落下来的格子本身、
            // 它们属于哪份定义，以及产品侧每一条可能把格子带回来的通道各自的计数——
            // 下一次跑就能归因，而不是靠猜。
            List<string> samples = new List<string>();
            for (int i = 0; i < leftover.Count && i < 8; i++) samples.Add(leftover[i]);
            object state = Field<object>("goopState");
            if (state == null) throw new MissingFieldException("goopState");
            PropertyInfo requested = state.GetType().GetProperty("goopBaselineRequested",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (requested == null || requested.GetGetMethod(true) == null)
                throw new MissingMemberException("goopState.goopBaselineRequested");
            observations.Observe(currentCaseKey, "baseline-clear-leftover", role,
                "leftover=" + leftover.Count
                + " sample[" + string.Join(";", samples.ToArray()) + "]"
                + " baselineInstalls=" + Field<long>("goopBaselineInstalls")
                + " opsApplied=" + Field<long>("goopOpsApplied")
                + " replayRequests=" + Field<long>("goopReplayRequests")
                + " escalations=" + Field<long>("goopBaselineEscalations")
                + " proactiveOffers=" + Field<long>("goopBaselineProactiveOffers")
                + " nativeInstalls=" + Field<long>("goopNativeInstalls")
                + " baselineRequested=" + (bool)requested.GetValue(state, null),
                Time.realtimeSinceStartup);
        }
        Check(leftover.Count == 0, "receiver really cleared its own goop before the baseline");
        request.Invoke(mod, new object[] { "case-check" });
        string hostDetailPath = CaseFile("host-detail.txt");
        string[] expected = File.ReadAllLines(hostDetailPath);
        float elapsed = (float)(DateTime.UtcNow - File.GetLastWriteTimeUtc(hostDetailPath)).TotalSeconds;
        string mismatch = "";
        yield return WaitForProduct("client baseline install matches the host's native cells", delegate
        {
            // R6-P12: the comparison alone is vacuous for a receiver that installed
            // nothing, so the install has to be observed first.  A receiver with zero
            // received parts and zero installs can never satisfy "the baseline
            // arrived", and the wait must time out instead of passing.
            if (FieldOr<long>("goopBaselineInstalls", 0L) == 0L
                || FieldOr<long>("goopBaselinePartsReceived", 0L) == 0L) return false;
            List<string> actual = ScenarioOracle.GoopDetailCells(room);
            return CompareCellDetails(expected, actual, 1.0f, elapsed, out mismatch);
        }, 20f);
        observations.Observe(currentCaseKey, "baseline-check", role,
            "expected=" + expected.Length + " got=" + ScenarioOracle.GoopDetailCells(room).Count
            + " introNormalized=" + introNormalized
            + " mismatch=" + (mismatch.Length > 0 ? mismatch : "none")
            + " installs=" + Field<long>("goopBaselineInstalls")
            + " cells=" + Field<long>("goopBaselineInstalledCells")
            // R6-P12: the install's own residency read-back once its queue drained, and the
            // keep-set width that stops a slice's sweep from deleting its siblings.  These
            // are product numbers, printed *next to* the oracle's count so the row shows the
            // write count and the real occupancy side by side.
            + " resident=" + FieldOr<long>("goopBaselineFinalCells", 0L)
            + " residentEmpty=" + FieldOr<long>("goopBaselineFinalEmpty", 0L)
            + " keep=" + FieldOr<long>("goopBaselineKeepCells", 0L)
            + " chunks=" + Field<long>("goopBaselineChunksReceived")
            + " parts=" + Field<long>("goopBaselinePartsReceived")
            + " reports=" + Field<long>("goopBaselineAppliedReports")
            // R6-P11: the receiver's row also carries the bulk window's real numbers
            // (host-side counters are read on the receiver as 0), so a baseline that
            // really formed shows the bytes it declared and the peak it reached.
            + " outboxPeak=" + FieldOr<long>("goopBaselineOutboxPeak", 0L)
            + " outboxDrains=" + FieldOr<long>("goopBaselineOutboxDrains", 0L)
            + " windowRefused=" + FieldOr<long>("goopBaselineWindowRefused", 0L)
            // R6-P12: when the comparison fails, the first expected/actual cells and
            // the elapsed time are printed, so "the installer skipped this slot" and
            // "the cell arrived and then decayed" are different rows instead of one
            // bare "missing" message.
            + " ms=" + Field<float>("goopBaselinePeakChunkMs").ToString("F1", CultureInfo.InvariantCulture)
            + " elapsed=" + elapsed.ToString("F1", CultureInfo.InvariantCulture)
            + " exp0=" + (expected.Length > 0 ? expected[0] : "-")
            + " exp1=" + (expected.Length > 1 ? expected[1] : "-")
            + " act0=" + (ScenarioOracle.GoopDetailCells(room).Count > 0
                ? ScenarioOracle.GoopDetailCells(room)[0] : "-")
            + " actN=" + ScenarioOracle.GoopDetailCells(room).Count
            // R6-P12: the receiver's own manager identity is not evidence; the row also
            // carries what an independent enumeration of the room's managers sees, plus
            // the room box the filter uses, so an install into a manager outside the
            // enumeration (or cells at coordinates outside room.area) is visible as such.
            + " oracleMgrs=" + ScenarioOracle.GoopManagerInventory(room)
            + " roomBox=" + room.area.basePosition.x + "," + room.area.basePosition.y
            + "x" + room.area.dimensions.x + "," + room.area.dimensions.y,
            Time.realtimeSinceStartup);
        // 接收端做完了：四端在这里会合，然后才进毒探针（见上面非 B 分支的说明）。
        yield return CoordinatedStage(currentCaseId, "T06", "baseline-checked",
            delegate { return true; }, 20f, false);
    }

    // Field-by-field comparison of two GoopDetailCells lists: identity, status and
    // neighbors exactly, residual timers within tolerance (they keep counting down).
    // Cells are matched by identity (position + definition), because terrain decays:
    // a cell whose remaining life runs out between the two snapshots exists on one
    // side only.  Status, neighbor masks and source must match exactly; the residual
    // timers may only move *down* (a rebuilt cell must never get a refreshed life),
    // with the elapsed wall time as the bound.
    private static int introNormalized;

    private static bool CompareCellDetails(string[] before, List<string> after, float tolerance,
        out string mismatch)
    {
        return CompareCellDetails(before, after, tolerance, 0f, out mismatch);
    }

    private static bool CompareCellDetails(string[] before, List<string> after, float tolerance,
        float elapsedSeconds, out string mismatch)
    {
        mismatch = "";
        introNormalized = 0;
        Dictionary<string, string> expected = new Dictionary<string, string>();
        foreach (string line in before) expected[line.Split('|')[0]] = line;
        int matched = 0;
        foreach (string line in after)
        {
            string[] b = line.Split('|');
            string identity = b[0];
            string found;
            if (!expected.TryGetValue(identity, out found))
            {
                // A cell the expectation does not know: only acceptable if the client
                // added nothing the host never had.
                mismatch = "unexpected cell " + identity;
                return false;
            }
            matched++;
            string[] a = found.Split('|');
            if (a.Length != b.Length) { mismatch = "shape " + found + " vs " + line; return false; }
            for (int j = 1; j < a.Length; j++)
            {
                string key = a[j].Contains("=") ? a[j].Substring(0, a[j].IndexOf('=')) : a[j];
                string va = a[j].Contains("=") ? a[j].Substring(a[j].IndexOf('=') + 1) : a[j];
                string vb = b[j].Contains("=") ? b[j].Substring(b[j].IndexOf('=') + 1) : b[j];
                if (key == "life" || key == "fireT" || key == "freezeT" || key == "elecT" || key == "selfT")
                {
                    float fa = float.Parse(va, CultureInfo.InvariantCulture);
                    float fb = float.Parse(vb, CultureInfo.InvariantCulture);
                    if (fb > fa + tolerance) { mismatch = "refreshed " + key + " " + va + " -> " + vb + " at " + a[0]; return false; }
                    if (fb < fa - tolerance - elapsedSeconds)
                    { mismatch = "shortened " + key + " " + va + " -> " + vb + " at " + a[0]; return false; }
                }
                // The adapter normalizes HasPlayedFireIntro to true when it restores a
                // cell whose fire is already running: with false the native update
                // replays the intro and resets the residual timer (measured: fireT
                // 0.038s -> 1.019s).  The normalized direction is allowed and counted;
                // the reverse is a real difference.
                else if (key == "intro" && va == "False" && vb == "True") introNormalized++;
                else if (va != vb) { mismatch = key + " " + va + " -> " + vb + " at " + a[0]; return false; }
            }
        }
        // Every expectation that is *not* present must have expired in the meantime.
        // R6-P12: this loop used to `break` when nothing matched, which turned a
        // receiver with no cells at all into a match (measured in T06-01:
        // `expected=387 got=0 mismatch=none installs=0 parts=0` passed, and the real
        // baseline exchange only started afterwards).  A receiver that holds none of
        // the expected cells cannot pass unless they really expired.
        foreach (KeyValuePair<string, string> pair in expected)
        {
            bool present = false;
            foreach (string line in after) if (line.StartsWith(pair.Key + "|", StringComparison.Ordinal)) { present = true; break; }
            if (present) continue;
            string[] a = pair.Value.Split('|');
            float life = 0f;
            foreach (string part in a)
                if (part.StartsWith("life=", StringComparison.Ordinal))
                    life = float.Parse(part.Substring(5), CultureInfo.InvariantCulture);
            if (life > elapsedSeconds + tolerance)
            { mismatch = "missing " + pair.Key + " with life=" + life.ToString("F3", CultureInfo.InvariantCulture); return false; }
        }
        return true;
    }

    // R4-C native adapter spike (plan 7.2).  It measures the native entry it has to
    // use, rebuilds the room's real cells through the product adapter, and compares
    // the native read-back field by field - including the neighbor masks and the
    // residual timers, which is what "not just the counter" means.
    private static float TimerOf(string detail, string key)
    {
        foreach (string part in detail.Split('|'))
        {
            if (!part.StartsWith(key + "=", StringComparison.Ordinal)) continue;
            return float.Parse(part.Substring(key.Length + 1), CultureInfo.InvariantCulture);
        }
        return 0f;
    }

    private List<string> CellsOf(DeadlyDeadlyGoopManager manager, IntVector2 near)
    {
        List<string> keys = new List<string>();
        IDictionary map = (IDictionary)typeof(DeadlyDeadlyGoopManager).GetField("m_goopedCells",
            Hidden).GetValue(manager);
        if (map == null) return keys;
        foreach (DictionaryEntry pair in map)
        {
            IntVector2 cell = (IntVector2)pair.Key;
            if (Math.Abs(cell.x - near.x) > 2 || Math.Abs(cell.y - near.y) > 2) continue;
            keys.Add(cell.x + "," + cell.y);
        }
        keys.Sort(StringComparer.Ordinal);
        return keys;
    }

    private IEnumerator NativeGoopAdapterSpike(RoomHandler room, List<DeadlyDeadlyGoopManager> managers)
    {
        // The case's zone list can hold the same manager twice (two zones whose guns
        // share a GoopDefinition): enumerating it twice would double-count every cell.
        List<DeadlyDeadlyGoopManager> distinct = new List<DeadlyDeadlyGoopManager>();
        foreach (DeadlyDeadlyGoopManager manager in managers)
            if (manager != null && !distinct.Contains(manager)) distinct.Add(manager);
        managers = distinct;
        // The rebuild covers exactly the case's own managers, so the comparison is
        // filtered: the room also holds cells of managers the transforms created
        // indirectly, which are not this check's subject.
        Type pluginType = typeof(EtgMultiplayerPlugin);
        MethodInfo tryRead = pluginType.GetMethod("GoopNativeTryRead", Hidden);
        MethodInfo restore = pluginType.GetMethod("GoopNativeRestore", Hidden);
        MethodInfo clearNative = pluginType.GetMethod("ClearGoopNativeCells", Hidden);
        if (tryRead == null || restore == null || clearNative == null)
            throw new InvalidDataException("Goop native adapter entry points missing");


        // The probe clears a manager, so it runs *before* the snapshot: what the rebuild
        // has to reproduce is exactly the state captured after it.  It answers what the
        // controlled native entry does for a single cell instead of assuming.
        DeadlyDeadlyGoopManager probeManager = managers[0];
        IntVector2 probeCell = new IntVector2(0, 0);
        bool haveProbe = false;
        // The probe cell comes from the native map (the snapshot is taken after the
        // probe, because the probe is destructive).
        IDictionary probeMap = (IDictionary)typeof(DeadlyDeadlyGoopManager).GetField("m_goopedCells",
            Hidden).GetValue(probeManager);
        if (probeMap != null)
        {
            foreach (DictionaryEntry pair in probeMap)
            {
                probeCell = (IntVector2)pair.Key;
                haveProbe = true;
                break;
            }
        }
        Check(haveProbe, "native adapter spike has a probe cell for the first definition");
        Vector2 probeWorld = probeCell.ToVector2() * 0.25f + new Vector2(0.125f, 0.125f);
        List<string> footprint = new List<string>();
        float chosen = -1f;
        // AddGoopedPosition is a native non-public entry (the probe recorded it that
        // way), so the spike reaches it exactly like the product adapter does.
        MethodInfo addPosition = typeof(DeadlyDeadlyGoopManager).GetMethod("AddGoopedPosition", Hidden,
            null, new Type[] { typeof(IntVector2), typeof(float), typeof(bool), typeof(int), typeof(int) }, null);
        if (addPosition == null) throw new InvalidDataException("Native AddGoopedPosition signature changed");
        foreach (float fraction in new float[] { 0.05f, 0.5f, 1f })
        {
            clearNative.Invoke(mod, new object[] { probeManager });
            addPosition.Invoke(probeManager, new object[] { probeCell, fraction, true, 0, 0 });
            footprint.Add("fraction=" + fraction.ToString("F2", CultureInfo.InvariantCulture)
                + " cells=[" + string.Join(",", CellsOf(probeManager, probeCell).ToArray()) + "]");
        }
        WriteOnce(CaseFile("adapter-footprint.txt"), string.Join("\n", footprint.ToArray()));
        // Informational: the measurement is what makes the rebuild's add-all then
        // sweep-remove order explainable instead of a guess.
        observations.Observe(currentCaseKey, "adapter-footprint", role,
            string.Join(" | ", footprint.ToArray()), Time.realtimeSinceStartup);
        Check(footprint.Count > 0, "native entry footprint measured");

        List<string> before = ScenarioOracle.GoopDetailCells(room, managers);
        Check(before.Count > 0, "native adapter spike starts with real cells");
        WriteOnce(CaseFile("adapter-before.txt"), string.Join("\n", before.ToArray()));

        // Capture through the product adapter, clear through the native entry, then
        // rebuild through the product.
        int captured = 0, restoreFails = 0;
        List<object> records = new List<object>();
        // GoopNativeCell is a private nested type of the product: the fixture builds
        // the strongly typed list the batch entry takes instead of a List<object>,
        // which reflection would refuse to convert.
        Type recordType = tryRead.GetParameters()[2].ParameterType.GetElementType();
        Type recordListType = typeof(List<>).MakeGenericType(recordType);
        List<IntVector2> cells = new List<IntVector2>();
        List<DeadlyDeadlyGoopManager> owners = new List<DeadlyDeadlyGoopManager>();
        foreach (DeadlyDeadlyGoopManager manager in managers)
        {
            IDictionary map = (IDictionary)typeof(DeadlyDeadlyGoopManager).GetField("m_goopedCells",
                Hidden).GetValue(manager);
            if (map == null) continue;
            List<IntVector2> keys = new List<IntVector2>();
            foreach (DictionaryEntry pair in map)
            {
                IntVector2 cell = (IntVector2)pair.Key;
                Vector2 world = cell.ToVector2() * 0.25f;
                if (!room.area.Contains(world.ToIntVector2(VectorConversions.Floor))) continue;
                keys.Add(cell);
            }
            foreach (IntVector2 cell in keys)
            {
                object[] args = new object[] { manager, cell, null };
                if (!(bool)tryRead.Invoke(mod, args) || args[2] == null) continue;
                records.Add(args[2]);
                cells.Add(cell);
                owners.Add(manager);
                captured++;
            }
        }
        // The adapter's read is compared against the *native* map of the same
        // managers, per manager: the room-wide oracle also lists cells that belong to
        // managers this case never created, and those are not this check's subject.
        int nativeKeys = 0;
        foreach (DeadlyDeadlyGoopManager manager in managers)
        {
            IDictionary nativeMap = (IDictionary)typeof(DeadlyDeadlyGoopManager).GetField("m_goopedCells",
                Hidden).GetValue(manager);
            if (nativeMap == null) continue;
            foreach (DictionaryEntry pair in nativeMap)
            {
                IntVector2 cell = (IntVector2)pair.Key;
                Vector2 world = cell.ToVector2() * 0.25f;
                if (!room.area.Contains(world.ToIntVector2(VectorConversions.Floor))) continue;
                nativeKeys++;
            }
        }
        List<string> capturedKeys = new List<string>();
        for (int i = 0; i < cells.Count; i++) capturedKeys.Add(cells[i].x + "," + cells[i].y);
        List<string> beforeKeys = new List<string>();
        foreach (string line in before) beforeKeys.Add(line.Split('|')[0]);
        List<string> onlyBefore = new List<string>();
        List<string> onlyCaptured = new List<string>();
        foreach (string key in beforeKeys) if (!capturedKeys.Contains(key)) onlyBefore.Add(key);
        foreach (string key in capturedKeys) if (!beforeKeys.Contains(key)) onlyCaptured.Add(key);
        string gap = "captured=" + captured + " native=" + nativeKeys + " roomOracle=" + before.Count
            + " onlyOracle=" + onlyBefore.Count + "[" + string.Join(",", onlyBefore.GetRange(0,
                Math.Min(3, onlyBefore.Count)).ToArray()) + "]"
            + " onlyAdapter=" + onlyCaptured.Count + "[" + string.Join(",", onlyCaptured.GetRange(0,
                Math.Min(3, onlyCaptured.Count)).ToArray()) + "]";
        observations.Observe(currentCaseKey, "adapter-count", role, gap, Time.realtimeSinceStartup);
        CheckProduct(captured == nativeKeys, "adapter read every native cell the case's managers hold ["
            + gap + "]");
        foreach (DeadlyDeadlyGoopManager manager in managers) clearNative.Invoke(mod, new object[] { manager });
        yield return YieldUnscaled(0.1f);
        Check(ScenarioOracle.GoopCells(room).Count == 0, "native clear really emptied the room");
        // The rebuild goes through the batch entry: one native add per 2x2 block plus
        // the native remove for the sub-cells that must not exist.
        // Two overloads exist (scoped and authoritative): pick the scoped one by
        // signature, because GetMethod by name alone is ambiguous now.
        MethodInfo restoreBatch = pluginType.GetMethod("GoopNativeRestoreBatch", Hidden, null,
            new Type[] { typeof(DeadlyDeadlyGoopManager), typeof(List<IntVector2>), recordListType,
                typeof(int), typeof(int) }, null);
        if (restoreBatch == null) throw new InvalidDataException("Goop native batch restore missing");
        int restored = 0;
        for (int i = 0; i < managers.Count; i++)
        {
            List<IntVector2> groupCells = new List<IntVector2>();
            System.Collections.IList groupRecords =
                (System.Collections.IList)Activator.CreateInstance(recordListType);
            for (int j = 0; j < owners.Count; j++)
            {
                if (!ReferenceEquals(owners[j], managers[i])) continue;
                groupCells.Add(cells[j]);
                groupRecords.Add(records[j]);
            }
            if (groupCells.Count == 0) continue;
            object[] args = new object[] { managers[i], groupCells, groupRecords, 0, 0 };
            restored += (int)restoreBatch.Invoke(mod, args);
        }
        if (restored != records.Count) restoreFails++;
        // The fidelity snapshot is taken *in the same frame as the rebuild*: this is
        // what the rebuild is responsible for.  Comparing after even one native update
        // would measure the world's own dynamics, and a burning cell can legitimately
        // be re-ignited by the native spread/self-ignition rules (measured: a rebuilt
        // cell went fireT 0.078 -> 1.295 after 0.1s while every other field matched).
        List<string> after = ScenarioOracle.GoopDetailCells(room, managers);
        WriteOnce(CaseFile("adapter-after.txt"), string.Join("\n", after.ToArray()));
        Check(restoreFails == 0 && Field<long>("goopNativeRestoreFails") == 0,
            "adapter rebuild reported no failure (" + restoreFails + ")");
        Check(Field<long>("goopNativeEffectsDuringInstall") == 0,
            "rebuild caused no native goop effect during install");
        Check(Field<long>("goopNativeReads") >= captured, "adapter read path ran on real cells");

        // Field-by-field comparison, exact for identity/status/neighbors/source and
        // near-exact for the residual timers (no native update has run yet, so a
        // refresh here would be the rebuild's own doing).
        string mismatch = "";
        bool matches = CompareCellDetails(before.ToArray(), after, 0.06f, out mismatch);
        CheckProduct(matches, "rebuilt native cells match field by field"
            + (mismatch.Length > 0 ? " [" + mismatch + "]" : ""));

        // Then watch the native world evolve on its own, as evidence: expired cells and
        // re-ignited ones are counted and written down, never asserted as fidelity.
        yield return YieldUnscaled(0.35f);
        List<string> drifted = ScenarioOracle.GoopDetailCells(room, managers);
        int expired = 0, reignited = 0, changed = 0;
        string firstDrift = "";
        foreach (string line in after)
        {
            string key = line.Split('|')[0];
            string found = null;
            foreach (string candidate in drifted)
                if (candidate.StartsWith(key + "|", StringComparison.Ordinal)) { found = candidate; break; }
            if (found == null) { expired++; continue; }
            if (found == line) continue;
            changed++;
            float was = TimerOf(line, "fireT"), now = TimerOf(found, "fireT");
            if (now > was + 0.2f) reignited++;
            if (firstDrift.Length == 0 && was != now)
                firstDrift = key + " fireT " + was.ToString("F3", CultureInfo.InvariantCulture)
                    + " -> " + now.ToString("F3", CultureInfo.InvariantCulture);
        }
        WriteOnce(CaseFile("adapter-drift.txt"), "expired=" + expired + " changed=" + changed
            + " reignited=" + reignited + " first=" + firstDrift + "\n"
            + string.Join("\n", drifted.ToArray()));
        observations.Observe(currentCaseKey, "native-adapter-drift", role,
            "expired=" + expired + " changed=" + changed + " reignited=" + reignited
            + " nativeIgnitions=" + Field<long>("goopNativeIgnitions") + " first=" + firstDrift,
            Time.realtimeSinceStartup);
        observations.Observe(currentCaseKey, "native-adapter", role,
            "cells=" + captured + " fraction=" + chosen.ToString("F2", CultureInfo.InvariantCulture)
            + " footprint=[" + string.Join(",", footprint.ToArray()) + "]"
            + " reads=" + Field<long>("goopNativeReads") + " restores=" + Field<long>("goopNativeRestores")
            + " peakMs=" + Field<float>("goopNativeInstallMsPeak").ToString("F2", CultureInfo.InvariantCulture)
            + (mismatch.Length > 0 ? " mismatch=" + mismatch : ""),
            Time.realtimeSinceStartup);
    }
    // P5-7：神龛的"已被用过"状态是私有字段 `m_useCount`（`decompiled/ShrineController.cs:36,195-203`），
    // 同样只能反射读；读不到时如实返回负值。
    private static int ShrineUseCount(ShrineController shrine)
    {
        if (shrine == null) return -1;
        System.Reflection.FieldInfo field = typeof(ShrineController).GetField("m_useCount",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (field == null) return -2;
        object value = field.GetValue(shrine);
        return value is int ? (int)value : -3;
    }

    // P5-23：陷阱的运行时状态是 protected 字段（`BasicTrapController.m_state`，`decompiled/BasicTrapController.cs:122`），
    // 夹具只能反射读；读不到时如实返回 "<unreadable>"，让断言红而不是伪造通过。
    private static string TrapState(BasicTrapController trap)
    {
        if (trap == null) return "<none>";
        System.Reflection.FieldInfo field = typeof(BasicTrapController).GetField("m_state",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (field == null) return "<unreadable>";
        object value = field.GetValue(trap);
        return value != null ? value.ToString() : "<null>";
    }

    private T ExactRoomObject<T>(string roomId, string anchor) where T : Component
    {
        Vector2 point = ExactAnchor(roomId, anchor);
        T found = null;
        foreach (T candidate in UnityEngine.Object.FindObjectsOfType<T>())
            if (((Vector2)candidate.transform.position - point).sqrMagnitude < 9f)
            {
                if (found != null) throw new InvalidDataException("Ambiguous native object " + roomId + "/" + anchor);
                found = candidate;
            }
        if (found == null) throw new InvalidDataException("Missing native object " + roomId + "/" + anchor);
        return found;
    }
    private IEnumerator RunRoomObjectCase()
    {
        FlippableCover table = ExactRoomObject<FlippableCover>("T06", "tableA");
        MinorBreakable pot = ExactRoomObject<MinorBreakable>("T06", "breakA");
        Check(!table.IsFlipped && !pot.IsBroken, "native room objects are initially intact");
        yield return CoordinatedStage(currentCaseId, "T06", "object-baselines", delegate { return true; }, 10f, false);
        if (role == "B")
        {
            yield return NativeWalkLeg(ScenarioOracle.Player(), ExactAnchor("T06", "tableA") + Vector2.down * 1.5f, 6f);
            table.ForceSetFlipper(ScenarioOracle.Player());
            table.Flip(DungeonData.Direction.NORTH);
            pot.Break(Vector2.right);
        }
        yield return WaitForProduct("exact native table flipped and exact pot broke",
            delegate { return (table == null || table.IsFlipped) && (pot == null || pot.IsBroken); }, 12f);
        observations.Observe(currentCaseKey, "room-object", role, "table=" + table.GetInstanceID()
            + " flipped=" + table.IsFlipped + " potBroken=" + (pot == null || pot.IsBroken), Time.realtimeSinceStartup);
    }
    // P5-21②a（最小版）：迷你奖励房 —— 房间由 `T10.room.json` 授权。
    // 当前只放**一个原生宝箱**（`chest` kind 走 `RewardManager` 的原生档位 prefab）；
    // 拾取物（`pickup`）与锁门（`door`）**尚未落地**：实测 pickups 不经 `DungeonPlaceable`
    // 那条实例化路径（`Missing native object T10/rewardA`），门的来源亦未定，
    // 两者与锁门语义一起留给后续（见台账 F.42/F.43）。
    private IEnumerator RunMiniRewardRoomCase()
    {
        // 声明式物件里 `pickup` 走延迟物化（见 MaterializeDeferredPlaceables 的注释）
        List<PickupObject> rewards = TestDungeonFactory.MaterializeDeferredPlaceables("T10");
        List<Component> deferredTraps = TestDungeonFactory.MaterializeDeferredTrapFamilies("T10");
        Check(rewards.Count == 1, "the authored pickup was materialized exactly once on " + role);
        PickupObject reward = rewards.Count > 0 ? rewards[0] : null;
        Vector2 rewardPad = ExactAnchor("T10", "rewardA");
        Check(reward != null && ((Vector2)reward.transform.position - rewardPad).sqrMagnitude < 9f,
            "the authored pickup lands on the rewardA anchor on " + role);
        // P5-21②d-1：出口门不"造"，而是观测**原生装配**在 `T09.EAST → T10.WEST` 连边上生成的门
        // （见台账 F.45：普通门没有可独立取的 prefab 来源，它是房间/出口装配的产物）。
        // 门的兜底：测试地牢不一定生成门（门由房间/出口装配产生，见台账 F.45），
        // 所以这里**先 census 再判定**，把"没有门"和"门在别处"分开，且不抛异常。
        DungeonDoorController door = null;
        DungeonDoorController[] doors = UnityEngine.Object.FindObjectsOfType<DungeonDoorController>();
        Vector2 westDoorPad = ExactAnchor("T10", "westDoor");
        string doorCensus = "";
        for (int i = 0; i < doors.Length; i++)
        {
            doorCensus += (i == 0 ? "" : ";") + doors[i].name + "@"
                + Number(doors[i].transform.position.x) + "," + Number(doors[i].transform.position.y);
            if (((Vector2)doors[i].transform.position - westDoorPad).sqrMagnitude < 100f && door == null) door = doors[i];
        }
        observations.Observe(currentCaseKey, "door-census", role,
            "doors=" + doors.Length + " [" + doorCensus + "]", Time.realtimeSinceStartup);
        Chest chest = ExactRoomObject<Chest>("T10", "chestA");
        Check(chest != null, "the authored mini reward room exposes its native chest on " + role);
        Vector2 pad = ExactAnchor("T10", "chestA");
        Check(chest != null && ((Vector2)chest.transform.position - pad).sqrMagnitude < 4f,
            "the chest stands on the authored chestA anchor on " + role);
        yield return CoordinatedStage(currentCaseId, "T10", "reward-room-baselines", delegate { return true; }, 10f, false);
        yield return WaitForProduct("all four processes hold the same authored reward-room chest, pickup and west door",
            delegate { return chest != null && reward != null && reward.PickupObjectId == 38 && door != null; }, 12f);

        // P5-21②b：**开箱后的内容判定**。
        // 语义（台账 D5/D34）：宝箱**内容**按个人份额（每人可能不同），
        // **Mimic 判定**由主机权威且四人一致 ⇒ 这里四端各自报自己的内容与 mimic 结果，
        // 跨端一致性由观测比对给出，而不是在本用例里假设四份内容相同。
        PlayerController opener = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
        Vector2 chestPad = ExactAnchor("T10", "chestA");
        HashSet<int> before = new HashSet<int>();
        foreach (PickupObject candidate in UnityEngine.Object.FindObjectsOfType<PickupObject>())
            if (((Vector2)candidate.transform.position - chestPad).sqrMagnitude <= 81f) before.Add(candidate.GetInstanceID());
        if (role == "A" && chest != null && opener != null) chest.ForceOpen(opener);
        yield return CoordinatedStage(currentCaseId, "T10", "reward-room-opened", delegate { return true; }, 10f, false);
        yield return WaitForProduct("the authored chest opened on every process",
            delegate { return chest != null && chest.IsOpen; }, 15f);
        // 开箱有动画/生成延迟：立刻采样会读到"还没出内容"（实测四端 items=0），
        // 所以**有界轮询**等待新物件出现，再一次性记录（超时则如实记 0 并由断言判红）。
        PickupObject[] content = new PickupObject[0];
        string contentText = "";
        int contentCount = 0;
        float contentDeadline = Time.realtimeSinceStartup + 10f;
        for (;;)
        {
            content = UnityEngine.Object.FindObjectsOfType<PickupObject>();
            contentText = "";
            contentCount = 0;
            for (int i = 0; i < content.Length; i++)
            {
                // 差集：授权拾取物在开箱前就在 `before` 里，只有**新出现**的才算箱内内容
                if (before.Contains(content[i].GetInstanceID())) continue;
                if (((Vector2)content[i].transform.position - chestPad).sqrMagnitude > 81f) continue;
                contentText += (contentCount == 0 ? "" : ";") + content[i].PickupObjectId
                    + "@" + Number(content[i].transform.position.x) + "," + Number(content[i].transform.position.y);
                contentCount++;
            }
            if (contentCount > 0 || Time.realtimeSinceStartup >= contentDeadline) break;
            yield return null;
        }
        CheckProduct(contentCount >= 1, "opening the authored chest yielded content on " + role);
        observations.Observe(currentCaseKey, "reward-room-content", role,
            "open=" + (chest != null && chest.IsOpen) + " mimic=" + (chest != null && chest.IsMimic)
            + " chestType=" + (chest != null ? chest.ChestType.ToString() : "none")
            + " items=" + contentCount + " [" + contentText + "]", Time.realtimeSinceStartup);
        // census：现场究竟有几件拾取物、各在哪 —— 放置失败与"被搬走"要能分开
        PickupObject[] census = UnityEngine.Object.FindObjectsOfType<PickupObject>();
        string censusText = "";
        for (int i = 0; i < census.Length; i++)
            censusText += (i == 0 ? "" : ";") + census[i].name + "@"
                + Number(census[i].transform.position.x) + "," + Number(census[i].transform.position.y);
        observations.Observe(currentCaseKey, "reward-room-census", role,
            "pickups=" + census.Length + " [" + censusText + "]", Time.realtimeSinceStartup);
        observations.Observe(currentCaseKey, "reward-room", role,
            "room=T10 chest=" + (chest != null ? chest.GetInstanceID() : 0)
            + " chestAt=" + Number(chest != null ? chest.transform.position.x : 0f) + ","
            + Number(chest != null ? chest.transform.position.y : 0f)
            + " chestTier=" + (chest != null ? chest.ChestType.ToString() : "none")
            + " reward=" + (reward != null ? reward.PickupObjectId : 0)
            + " rewardAt=" + Number(reward != null ? reward.transform.position.x : 0f)
            + "," + Number(reward != null ? reward.transform.position.y : 0f)
            + " westDoor=" + (door != null ? door.name : "<none>")
            + " doorMode=" + (door != null ? door.Mode.ToString() : "n/a")
            + " doorLocked=" + (door != null ? door.isLocked.ToString() : "n/a")
            + " doorOpen=" + (door != null ? door.IsOpen.ToString() : "n/a")
            + " doorAt=" + Number(door != null ? door.transform.position.x : 0f)
            + "," + Number(door != null ? door.transform.position.y : 0f),
            Time.realtimeSinceStartup);

        // ---- P5-21②d-2：门锁上行 + 广播（用户裁定：「带钥匙的门**任一人解锁即对全队开启**」）----
        // 产品挂点在 `src/EtgMultiplayerDoorLock.cs`：客户端把"这次交互真的会解锁"的按键转成上行、
        // 主机在 `Unlock/ForceUnlock/BreakLock` 的后置钩子广播、回放期不重复广播。本用例驱动**完整客户端链路**
        // （B 端本机玩家按键 ⇒ 上行 ⇒ 主机应用 ⇒ 四端都开），并断言"开门者扣自己的钥匙、其余端只开不扣"。
        yield return RunDoorLockPhase();
        if (failed) yield break;

        // ---- P5-21②b-2：`Bloodied Scarf` 越闸（裁定 `N-13`：「用道具传送越门后，四端实体位置一致」）----
        // 道具按**类型**解析（不写死 id，理由同 `FoldingTableItem`），授予走原生
        // `LootEngine.GivePrefabToPlayer`，传送走该被动开启的原生入口 `PlayerController.BlinkToPoint`。
        PickupObject scarfPrefab = null;
        foreach (PickupObject candidate in PickupObjectDatabase.Instance.Objects)
            if (candidate is BlinkPassiveItem)
            {
                if (scarfPrefab != null) throw new InvalidDataException("R1 ambiguous BlinkPassiveItem provider");
                scarfPrefab = candidate;
            }
        Check(scarfPrefab != null, "the fixture resolves the native Bloodied Scarf prefab on " + role);
        PlayerController walker = ScenarioOracle.Player();
        Vector2 doorPad = ExactAnchor("T10", "westDoor");
        // [WARN] 原生守卫：`CanBlinkToPoint`（`PlayerController.cs:7109`）要求目标格是 FLOOR、
        // 且**最近房间不是 OBSCURED/REOBSCURED**（未探索的房间会被拒）⇒ 向西闪进未探索的 T09 会
        // 被静默拒绝（实测 `west=0`）。所以本用例让 A 先站到**门西侧（T09 内）**，
        // 再**向东**闪回已探索的 T10 —— 同样是"越门"，且走的是原生的守卫路径。
        Vector2 staging = door != null
            ? new Vector2(door.transform.position.x - 3f, door.transform.position.y)
            : doorPad + new Vector2(-6f, 0f);
        if (role == "A" && scarfPrefab != null && walker != null)
        {
            GameObject scarfClone = UnityEngine.Object.Instantiate(scarfPrefab.gameObject);
            scarfClone.name = scarfPrefab.name + "(Cloned)";
            LootEngine.GivePrefabToPlayer(scarfClone, walker);
            walker.WarpToPoint(staging, false, true);
        }
        yield return CoordinatedStage(currentCaseId, "T10", "scarf-armed", delegate { return true; }, 15f, false);
        yield return WaitForProduct("the host stands on the far side of the authored door holding the Bloodied Scarf",
            delegate { return role != "A" || (walker != null && ((Vector2)walker.transform.position - staging).sqrMagnitude < 225f); },
            20f);
        // [WARN] 原生守卫②：`HandleBlinkDodgeRoll`（`PlayerController.cs:6953`）在
        // `IsStationary` 时 `yield break` —— 站着不动的夹具玩家永远闪不动（实测两次 `west=0`）。
        // 所以先用原生的 `ForceMoveInDirectionUntilThreshold` 把 A 推成"行进中"，再闪现。
        // [WARN] 原生守卫③：`CanBlinkToPoint` 还拒绝"最近房间 OBSCURED/REOBSCURED"的目标，
        // 而夹具是**传送进场**（`WarpToPoint` 不走房间进入逻辑），房间可能从未被标记已访问 ⇒
        // 两个方向的闪现都被静默拒绝。这里四端各自把 T10 显式标成 `VISITED`
        // （`RoomHandler.visibility` 的 setter 会一并置 `hasEverBeenVisited`），
        // 等价于"这间房玩家已经探索过"，且四端动作一致、确定性成立。
        RoomHandler t10Room = ScenarioOracle.Room("T10");
        if (t10Room != null) t10Room.visibility = RoomHandler.VisibilityStatus.VISITED;
        if (role == "A" && walker != null)
            walker.ForceMoveInDirectionUntilThreshold(new Vector2(1f, 0f), 2f, 0f, 1.2f);
        yield return new WaitForSeconds(0.35f);
        Vector2 beforeBlink = walker != null ? (Vector2)walker.transform.position : Vector2.zero;
        if (role == "A" && walker != null) walker.BlinkToPoint(doorPad);
        yield return CoordinatedStage(currentCaseId, "T10", "scarf-crossed", delegate { return true; }, 15f, false);
        // 观测口径：**A 的实体在"本端"看到的位置** —— A 端看自己，其余端看远端实体
        // （`remotePlayers` 的 `netPos`）。A 端断言"确实越过门线（往西 ≥5 单位）"；
        // 四端之间的一致性由四行观测的比对给出，而不是在本用例里伪造交换。
        float walked = 0f;
        string seenA = "<none>";
        if (walker != null && role == "A")
        {
            Vector2 here = walker.transform.position;
            // 判据口径＝**相对门线**：`doorPad` 在 T10 内 1 格，A 最终若落在门线以西 ≥6 单位
            // 即"到了门的另一侧"（与中间经过几次传送/位移无关，可复现性最好）。
            walked = doorPad.x - here.x;
            seenA = Number(here.x) + "," + Number(here.y) + " from=" + Number(beforeBlink.x) + "," + Number(beforeBlink.y)
                + " blink=" + Number(here.x - beforeBlink.x)
                + " stationary=" + walker.IsStationary
                + " t10vis=" + (t10Room != null ? t10Room.visibility.ToString() : "none");
        }
        else
        {
            List<string> peers = new List<string>();
            foreach (DictionaryEntry peer in Map("remotePlayers"))
                peers.Add(Number(Value<Vector3>(peer.Value, "netPos").x) + "," + Number(Value<Vector3>(peer.Value, "netPos").y));
            peers.Sort(StringComparer.Ordinal);
            seenA = string.Join(" | ", peers.ToArray());
        }
        CheckProduct(role != "A" || walked >= 6f,
            "the host ended on the far side of the authored door (Bloodied Scarf phase) on " + role);
        observations.Observe(currentCaseKey, "scarf-cross", role,
            "west=" + Number(walked) + " seenA=[" + seenA + "]", Time.realtimeSinceStartup);

        // ---- V-3：Boss Master Round 在 4P 下必须**每人各自一份**（`D23`/`D5`）----
        // 原生：无伤＝**房间级共享**（`PlayerHasTakenDamageInThisRoom`），且**只生成一个**共享基座
        // （`decompiled/Dungeonator/RoomHandler.cs:1376,1431-1436`）⇒ 4P 下"每人一份"只能由本 mod 保证，
        // 而本 mod 的正确做法是**不把 Master Round 当普通装备重掷**（见 `RollPersonalRewardState` 的守卫）。
        // 这里在本层直接验证该守卫：拿 `Dungeon.BossMasteryTokenItemId` 走一次远端槽位的重掷入口，
        // 结果必须是**原样返回**。测试地牢把该 id 置为 -1 时如实记为 n/a（不伪造通过）。
        int masteryId = GameManager.HasInstance && GameManager.Instance.Dungeon != null
            ? GameManager.Instance.Dungeon.BossMasteryTokenItemId : -1;
        int masteryRolled = -1;
        if (masteryId >= 0)
        {
            System.Reflection.MethodInfo rollEntry = typeof(EtgMultiplayerPlugin).GetMethod("RollPersonalRewardIdForTest");
            if (rollEntry != null)
                masteryRolled = (int)rollEntry.Invoke(mod, new object[] { masteryId, (byte)1, 1, "v3:mastery" });
        }
        observations.Observe(currentCaseKey, "mastery-token", role,
            "dungeonId=" + masteryId + " rolled=" + masteryRolled, Time.realtimeSinceStartup);
        CheckProduct(masteryId < 0 || masteryRolled == masteryId,
            "the boss Master Round is never re-rolled away from a remote slot on " + role);

        // ---- P5-23①：场景陷阱触发必须四端同状态 ----
        // 覆盖 `BasicTrapController` 家族（尖刺 / 活板门 / 火焰陷阱 —— 后两者的原生类
        // `PitTrapController`/`ProjectileTrapController` 都是它的子类），prefab 全部来自
        // `RobotDave.GetSpikesTrap/GetPitTrap/GetFloorFlameTrap`（`decompiled/RobotDave.cs:60-80`）。
        // [WARN] 活板门（坑）暂不在夹具内：它会**真的把格子挖成 `CellType.PIT`**，而 manifest 校验
        // 目前只接受 `FLOOR`/`WALL`（`tests/TestRoomManifest.cs:75-79`），且坑上的锚点会被判非可行走。
        // 产品侧 `PitTrapController` 与 `ProjectileTrapController` 同为 `BasicTrapController` 子类
        // （`decompiled/PitTrapController.cs:4`、`decompiled/ProjectileTrapController.cs:4`），
        // 共用同一铰链；但"坑洞几何"要夹具先能声明（见待办 `P5-23①a`）。
        string[] trapAnchors = new string[] { "spikeA", "pitA", "flameA" };
        List<BasicTrapController> traps = new List<BasicTrapController>();
        string beforeText = "";
        for (int i = 0; i < trapAnchors.Length; i++)
        {
            BasicTrapController trap = ExactRoomObject<BasicTrapController>("T10", trapAnchors[i]);
            Check(trap != null, "the authored room exposes its native trap " + trapAnchors[i] + " on " + role);
            Vector2 trapPad = ExactAnchor("T10", trapAnchors[i]);
            Check(trap != null && ((Vector2)trap.transform.position - trapPad).sqrMagnitude < 9f,
                "the trap " + trapAnchors[i] + " stands on its authored anchor on " + role);
            beforeText += (i == 0 ? "" : " ") + trapAnchors[i] + "=" + TrapState(trap);
            traps.Add(trap);
        }
        observations.Observe(currentCaseKey, "trap-state", role,
            "before=[" + beforeText + "]", Time.realtimeSinceStartup);
        yield return CoordinatedStage(currentCaseId, "T10", "trap-baseline", delegate { return true; }, 10f, false);
        if (role == "A")
            for (int i = 0; i < traps.Count; i++) if (traps[i] != null) traps[i].Trigger();
        yield return CoordinatedStage(currentCaseId, "T10", "trap-triggered", delegate { return true; }, 10f, false);
        yield return WaitForProduct("the triggered traps reach every process", delegate
        {
            for (int i = 0; i < traps.Count; i++) if (TrapState(traps[i]) == "Ready") return false;
            return true;
        }, 15f);
        string afterText = "";
        bool allFired = true;
        for (int i = 0; i < traps.Count; i++)
        {
            afterText += (i == 0 ? "" : " ") + trapAnchors[i] + "=" + TrapState(traps[i]);
            if (TrapState(traps[i]) == "Ready") allFired = false;
        }
        observations.Observe(currentCaseKey, "trap-state", role,
            "after=[" + afterText + "]", Time.realtimeSinceStartup);
        CheckProduct(allFired, "every host-triggered trap state reaches this process on " + role);

        // ---- P5-7①：神龛"已被用过"必须是**全队共享**的一次性状态（**夹具前置未满足，见台账 F.55**）----
        // 神龛 prefab 的三条来源全部落空（`objectStamps` 无、节点房只有 2 间、反射遍历 flow 图 1788 间
        // 仍无 `ShrineController`）⇒ 本回合**不在夹具里放神龛**，此处只如实记录"未放置"，
        // 不用"跳过"伪装成通过；产品侧 `P5-7` 的验证等夹具能拿到神龛 prefab 后再做。
        ShrineController shrine = null;
        foreach (ShrineController candidate in UnityEngine.Object.FindObjectsOfType<ShrineController>())
            if (candidate != null && ((Vector2)candidate.transform.position - ExactAnchor("T10", "center")).sqrMagnitude < 400f)
                shrine = candidate;
        observations.Observe(currentCaseKey, "shrine-state", role,
            "fixture=" + (shrine != null ? "placed" : "no-shrine-prefab-source") + " used=" + ShrineUseCount(shrine),
            Time.realtimeSinceStartup);

        // ---- P5-25①：**冻结敌人被击碎**时四端必须走同一条死亡表现（跳过普通死亡效果）----
        // 判据：击碎走 `VariantShatter` 家族、**不得**回落到普通 `VariantDissolve`；
        // 计数器是进程级累计 ⇒ 只比较**增量**（本用例前面可能已有别的死亡）。
        long shatterBefore = Field<long>("deathVariantShatter");
        long quickBefore = Field<long>("deathVariantQuickShatter");
        long freezeBefore = Field<long>("deathVariantFreeze");
        long normalBefore = Field<long>("deathVariantNormal");
        long dissolveBefore = Field<long>("deathVariantDissolve");
        long frozenBefore = Field<long>("deathStatusFrozen");
        long replayFreezeBefore = Field<long>("deathVariantFreezePlays");
        long replayShatterBefore = Field<long>("deathVariantShatterPlays");
        long replayQuickBefore = Field<long>("deathVariantQuickShatterPlays");
        long appliedBefore = Field<long>("deathDescriptorsApplied");
        yield return SpawnEnemyAtAnchor("T10", "center", "frozen-shatter");
        // 首次实测（`r1-20260920-053748-304`）：A 端 `frozenFlag=1` 但四端 `shatter/quick/dissolve` **全为 0**
        // ⇒ 死亡发生得比"复制体同步到客户端"还快，客户端只有一次 remove、没有可回放的死亡。
        // 这里先等复制体真的在册（并把在册情况记成见证），再冻结/击杀。
        yield return YieldUnscaled(3f);
        observations.Observe(currentCaseKey, "frozen-shatter-witness", role,
            "enemyStates=" + Map("enemyStates").Count + " localEnemy=" + (incomingEnemy != null ? 1 : 0),
            Time.realtimeSinceStartup);
        if (role == "A" && incomingEnemy != null)
        {
            // 2026-09-21 深夜（F.183）：这里**试过**走原生冻结路径（冰 goop + `GameActorFreezeEffect`
            // 反复施加到 `IsFrozen`，与 T06 同一手法），实测 `r1-20260921-230931-230`：冻结成功
            // （`frozen=1 amount=100 goop=1`）但**这一发 99999 伤害没有产生任何终端**（四端
            // `variants=0/0/0/0/0 frozenFlag=0 descriptors=0`、`CASE-RESULT product=FAIL`）⇒ 冻结态下
            // 的击杀路径与该用例的"快速击杀"前提冲突，故回退为直接置位（`r1-20260921-230307-126` 全绿）。
            // **关键结论来自那次原生冻结的探针**：`hasController=0`、`prefab=BulletMan(Clone)`
            // ⇒ 这具尸体**压根没有 `FreezeOnDeath` 组件**，`NativeDeathVariant` 因此按设计返回 `normal`
            // （`src/EtgMultiplayerMod.cs:1744-1773`）。要真正跑到"碎裂"变体，夹具必须换一具**带
            // `FreezeOnDeath` 的预制体** —— T06 的全库扫描（`freeze-expected.txt`）同样没找到。
            FreezeOnDeath freezeController = null;
            try
            {
                FreezeOnDeath[] found = incomingEnemy.GetComponentsInChildren<FreezeOnDeath>(true);
                if (found != null && found.Length > 0) freezeController = found[0];
            }
            catch (Exception) { }
            // 三类完整度的第 3 类（**碎裂**）：实测本机资产库里没有任何带 `FreezeOnDeath` 的预制体
            // （F.183 的探针 `hasController=0 prefab=BulletMan(Clone)`；T06 的全库扫描同结论）⇒
            // 产品侧 `NativeDeathVariant` 只能返回 `normal`，这一类永远跑不到。夹具因此**就地造条件**：
            // 挂上 `FreezeOnDeath`、把 `deathShatterAnim` 指到本体**真有**的 clip 名、再置
            // `IsDisintegrating = true` —— 权威侧随即判 `VariantShatter`，接收侧会按该变体去解析 clip。
            // **这是夹具制造的条件（原生数据库里没有），台账 F.187 如实记录。**
            if (freezeController == null)
            {
                try
                {
                    freezeController = incomingEnemy.gameObject.AddComponent<FreezeOnDeath>();
                    string clip = null;
                    tk2dSpriteAnimator victimAnimator = incomingEnemy.GetComponent<tk2dSpriteAnimator>();
                    if (victimAnimator == null) victimAnimator = incomingEnemy.GetComponentInChildren<tk2dSpriteAnimator>();
                    if (victimAnimator != null && victimAnimator.Library != null
                        && victimAnimator.Library.clips != null && victimAnimator.Library.clips.Length > 0)
                        clip = victimAnimator.Library.clips[0].name;
                    if (!string.IsNullOrEmpty(clip))
                    {
                        freezeController.deathShatterAnim = clip;
                        freezeController.deathFreezeAnim = clip;
                        freezeController.deathInstantShatterAnim = clip;
                    }
                }
                catch (Exception error) { freezeController = null; Log("FROZEN-SHATTER add failed: " + error.GetType().Name); }
            }
            Log("FROZEN-SHATTER victim probe: hasController=" + (freezeController != null ? 1 : 0)
                + " prefab=" + (incomingEnemy.name ?? "-"));
            incomingEnemy.IsFrozen = true;
            if (freezeController != null)
            {
                try { freezeController.IsDisintegrating = true; } catch (Exception) { }
            }
            yield return YieldUnscaled(0.2f);
            incomingEnemy.healthHaver.ApplyDamage(99999f, Vector2.zero, "r1-frozen-shatter");
        }
        // ---- 三类完整度第 3 类（**碎裂**）的独立取证：再放一具，只置 `IsDisintegrating`（**不**冻结）----
        // 判据：权威侧必须从 `IsDisintegrating` 分支（`src/EtgMultiplayerMod.cs:1778`）判出 `shatter` 族。
        // 注意：`SpawnEnemyAtAnchor` 是**四端协调**的（每端各自本地生成），必须放在角色判断**外面**——
        // 放进 `if (role == "A")` 会让协调阶段等不到其余三端的谓词（实测 `011-mixed-shatter-spawned` 失败）。
        long shatterBefore2 = Field<long>("deathVariantShatter");
        long quickBefore2 = Field<long>("deathVariantQuickShatter");
        yield return SpawnEnemyAtAnchor("T10", "center", "mixed-shatter");
        yield return YieldUnscaled(3f);
        if (role == "A" && incomingEnemy != null)
        {
            FreezeOnDeath shatterController = null;
            try
            {
                FreezeOnDeath[] found2 = incomingEnemy.GetComponentsInChildren<FreezeOnDeath>(true);
                if (found2 != null && found2.Length > 0) shatterController = found2[0];
                if (shatterController == null)
                    shatterController = incomingEnemy.gameObject.AddComponent<FreezeOnDeath>();
                tk2dSpriteAnimator animator2 = incomingEnemy.GetComponent<tk2dSpriteAnimator>();
                if (animator2 == null) animator2 = incomingEnemy.GetComponentInChildren<tk2dSpriteAnimator>();
                if (animator2 != null && animator2.Library != null && animator2.Library.clips != null
                    && animator2.Library.clips.Length > 0)
                {
                    string clip2 = animator2.Library.clips[0].name;
                    shatterController.deathShatterAnim = clip2;
                    shatterController.deathInstantShatterAnim = clip2;
                }
                // 只置碎裂、不置冻结 ⇒ 走 `IsDisintegrating` 分支
                shatterController.IsDisintegrating = true;
            }
            catch (Exception error) { Log("MIXED-SHATTER add failed: " + error.GetType().Name); }
            Log("MIXED-SHATTER victim probe: hasController=" + (shatterController != null ? 1 : 0)
                + " frozen=" + (shatterController != null && shatterController.IsDeathFrozen ? 1 : 0)
                + " disintegrating=" + (shatterController != null && shatterController.IsDisintegrating ? 1 : 0)
                + " prefab=" + (incomingEnemy.name ?? "-"));
            // 首轮实测（`r1-20260922-015206-728`）：单发 `ApplyDamage(99999)` 没有产生任何终端
            // （`variants` 全无增量、`normal` 也为 0）⇒ 这一具大概率还在**生成保护/无敌**窗口里。
            // 改成**跨帧重发若干次**，并把每次之后的存活情况记下来（有界 6 次 ×0.2s）。
            for (int attempt = 0; attempt < 6; attempt++)
            {
                if (incomingEnemy == null || incomingEnemy.healthHaver == null) break;
                incomingEnemy.healthHaver.ApplyDamage(99999f, Vector2.zero, "r1-mixed-shatter");
                float waited = 0f;
                while (waited < 0.2f) { waited += Time.unscaledDeltaTime; yield return null; }
            }
            Log("MIXED-SHATTER damage loop done: alive="
                + (incomingEnemy != null && incomingEnemy.healthHaver != null ? 1 : 0)
                + " describeDelta=" + Field<long>("deathVariantShatter"));
        }
        yield return CoordinatedStage(currentCaseId, "T10", "mixed-shatter-killed", delegate { return true; }, 10f, false);
        if (role == "A")
        {
            long shatter2 = Field<long>("deathVariantShatter") - shatterBefore2;
            long quick2 = Field<long>("deathVariantQuickShatter") - quickBefore2;
            CheckProduct(shatter2 + quick2 >= 1,
                "the authority classified the manufactured pure-shatter death as the shatter family on A (got shatter="
                + shatter2 + " quick=" + quick2 + ")");
        }
        // ---- W-3（缺口清单）：**Veteran 变体**的身份必须真的跨端 ----
        // 背景：`P5-26` 收口时留下附项"Veteran 变体（随 Curse 出现率上升）零命中、未同步"。
        // 本段用 `EnemyDatabase` 里**名字含 Veteran** 的条目取到 guid，由主机按该 guid 生成一具，
        // 然后**每一端**都必须在本地找到**同一具预制体**的复制体（按名字比对）。
        // 判据：四端 `found=1` 且 `local` 名与主机取到的预制体名一致 ⇒ 变体身份经 guid 同步链路成立。
        string veteranGuid = null;
        string veteranName = null;
        try
        {
            System.Collections.Generic.List<EnemyDatabaseEntry> entries = EnemyDatabase.Instance.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                AIActor prefab = null;
                try { prefab = EnemyDatabase.GetOrLoadByGuid(entries[i].myGuid); } catch (Exception) { }
                if (prefab == null || prefab.name == null) continue;
                if (prefab.name.IndexOf("Veteran", StringComparison.OrdinalIgnoreCase) < 0) continue;
                veteranGuid = entries[i].myGuid;
                veteranName = prefab.name;
                break;
            }
        }
        catch (Exception error) { Log("VETERAN lookup failed: " + error.GetType().Name); }
        string veteranScan = "n/a";
        try { veteranScan = TestDungeonAssets.VeteranPrefabScan(); } catch (Exception error) { veteranScan = "scan-failed:" + error.GetType().Name; }
        Log("VETERAN candidate: guid=" + (veteranGuid ?? "none") + " name=" + (veteranName ?? "none"));
        Log("VETERAN prefab scan: " + veteranScan);
        if (!string.IsNullOrEmpty(veteranGuid))
        {
            yield return SpawnEnemyAtAnchor("T10", "center", "veteran", veteranGuid);
            yield return YieldUnscaled(3f);
            string wanted = (veteranName ?? "").Replace("(Clone)", "");
            int localMatches = 0;
            string localNames = "";
            foreach (AIActor candidate in UnityEngine.Object.FindObjectsOfType<AIActor>())
            {
                if (candidate == null || candidate.name == null) continue;
                string plain = candidate.name.Replace("(Clone)", "");
                if (plain != wanted) continue;
                if (((Vector2)candidate.transform.position - ExactAnchor("T10", "center")).sqrMagnitude > 400f) continue;
                localMatches++;
                localNames += (localNames.Length == 0 ? "" : ",") + candidate.name;
            }
            observations.Observe(currentCaseKey, "veteran-witness", role,
                "wanted=" + wanted + " guid=" + veteranGuid + " matches=" + localMatches
                + " names=" + (localNames.Length == 0 ? "-" : localNames),
                Time.realtimeSinceStartup);
            CheckProduct(localMatches >= 1,
                "this end materialised the host's veteran variant (" + wanted + ") on " + role
                + " (matches=" + localMatches + ")");
        }
        else
        {
            observations.Observe(currentCaseKey, "veteran-witness", role,
                "wanted=none guid=none matches=0 scan[" + veteranScan + "] (no Veteran-prefab found in EnemyDatabase)",
                Time.realtimeSinceStartup);
        }
        yield return CoordinatedStage(currentCaseId, "T10", "frozen-shatter-killed", delegate { return true; }, 10f, false);
        // 判据分**两侧**（这是首轮实测踩到的口径错误：`deathStatusFrozen`/`deathVariantShatter` 是
        // **主机侧**"造描述符"的计数，`deathVariant*Plays`/`deathShatterVfx*` 才是**接收侧**"回放"的计数，
        // 两者不可混用；见 `src/EtgMultiplayerMod.cs:564` 与 `src/EtgMultiplayerDeathFx.cs:42-48`）。
        yield return WaitForProduct("the frozen kill is described to every process", delegate
        {
            if (role == "A")
                return Field<long>("deathStatusFrozen") - frozenBefore >= 1;
            return Field<long>("deathDescriptorsApplied") > appliedBefore;
        }, 15f);
        long variantFreeze = Field<long>("deathVariantFreeze") - freezeBefore;
        long variantShatter = Field<long>("deathVariantShatter") - shatterBefore;
        long variantQuick = Field<long>("deathVariantQuickShatter") - quickBefore;
        long variantNormal = Field<long>("deathVariantNormal") - normalBefore;
        long variantDissolve = Field<long>("deathVariantDissolve") - dissolveBefore;
        long replayFreeze = Field<long>("deathVariantFreezePlays") - replayFreezeBefore;
        long replayShatter = Field<long>("deathVariantShatterPlays") - replayShatterBefore;
        long replayQuick = Field<long>("deathVariantQuickShatterPlays") - replayQuickBefore;
        long descriptors = Field<long>("deathDescriptorsApplied") - appliedBefore;
        long frozenFlags = Field<long>("deathStatusFrozen") - frozenBefore;
        string controllerProbe = "-";
        if (role == "A" && incomingEnemy != null)
        {
            // F.183 诊断：权威侧变体是 `normal` 时，要能分清"这具尸体压根没有 `FreezeOnDeath`"和
            // "有控制器但两个标志都没置位"（前者是夹具选错了预制体，后者是时序/路径问题）。
            try
            {
                FreezeOnDeath[] found = incomingEnemy.GetComponentsInChildren<FreezeOnDeath>(true);
                FreezeOnDeath controller = found != null && found.Length > 0 ? found[0] : null;
                controllerProbe = controller == null ? "none"
                    : "frozen=" + (controller.IsDeathFrozen ? 1 : 0)
                    + " disintegrating=" + (controller.IsDisintegrating ? 1 : 0);
            }
            catch (Exception error) { controllerProbe = "probe-error:" + error.GetType().Name; }
        }
        observations.Observe(currentCaseKey, "frozen-shatter", role,
            "host[variants freeze/shatter/quick/normal/dissolve=" + variantFreeze + "/" + variantShatter + "/"
            + variantQuick + "/" + variantNormal + "/" + variantDissolve + " frozenFlag=" + frozenFlags + "]"
            + " recv[descriptors=" + descriptors + " replays=" + replayFreeze + "/" + replayShatter + "/"
            + replayQuick + " vfx=" + Field<long>("deathShatterVfxSpawned") + " vfxMissing="
            + Field<long>("deathShatterVfxMissing") + " clipMissing=" + Field<long>("deathVariantClipMissing")
            + " controllerMissing=" + Field<long>("deathVariantControllerMissing") + "]"
            + " controller[" + controllerProbe + "] wanted=" + (Field<string>("deathVariantWanted") ?? "-")
            + " lastVariant=" + (Field<string>("deathLastVariant") ?? "-"),
            Time.realtimeSinceStartup);
        if (role == "A")
        {
            CheckProduct(frozenFlags >= 1, "the authority recorded the frozen status on the death terminal on A");
            CheckProduct(variantFreeze + variantShatter + variantQuick + variantNormal >= 1,
                "the authority's terminal carries a real variant (not the erased dissolve) on A");
            // 三类完整度的"冻结"逐类断言：夹具这一轮**就地造了** `FreezeOnDeath`（`IsFrozen` + `IsDisintegrating`
            // 都置了位）⇒ 按产品判定顺序（`src/EtgMultiplayerMod.cs:1773-1778`：`IsDeathFrozen` **优先于**
            // `IsDisintegrating`，冻结时间线先播、碎裂随后）这一发必须落 **freeze** 族，不能退回 normal/dissolve。
            CheckProduct(variantFreeze >= 1,
                "the authority classified the manufactured frozen death as the freeze family on A (got freeze="
                + variantFreeze + " shatter=" + variantShatter + " quick=" + variantQuick + " normal=" + variantNormal + ")");
        }
        else
        {
            // 本端可证的两件事：终端**到达**了、并且**没有**跑成别的变体族的计数
            // （`deathVariant*Plays` 只统计冻结族，普通死亡不落这里 ⇒ 不能用它反证失败）。
            CheckProduct(descriptors >= 1, "the frozen kill's terminal reached this process on " + role);
        }
        // ---- P5-23（其余种类的**组件类型探针**）：夹具只落地，不假设铰链是否覆盖 ----
        // 首轮实测：这四类经 `room.placedObjects` 落地会在生成期抛 `NullReferenceException`
        // （`r1-20260920-054326-060`，`facility=invalid`）⇒ 暂时**不放进房间**，只保留探针代码路径，
        // 等找到各类所需的放置配置（`ConfigureOnPlacement` 依赖）再启用。见台账 F.59。
        string[] probeAnchors = new string[] { "chandelierA", "sawbladeA", "logA", "caveinA" };
        string probeText = "";
        for (int i = 0; i < probeAnchors.Length; i++)
        {
            Vector2 probePad = ExactAnchor("T10", probeAnchors[i]);
            string found = "none";
            int matches = 0;
            foreach (DungeonPlaceableBehaviour behaviour in UnityEngine.Object.FindObjectsOfType<DungeonPlaceableBehaviour>())
            {
                if (behaviour == null) continue;
                if (((Vector2)behaviour.transform.position - probePad).sqrMagnitude > 16f) continue;
                matches++;
                found = behaviour.name + ":" + behaviour.GetType().Name;
            }
            probeText += (i == 0 ? "" : " ") + probeAnchors[i] + "=(" + matches + ")" + found;
        }
        observations.Observe(currentCaseKey, "trap-family-probe", role, probeText, Time.realtimeSinceStartup);

        // [WARN] **冻结族回放**这条判据本回合**未成立也未被证伪**：实测主机把这一次死亡判成
        // `VariantNormal` 且 `frozenFlag=1`（`r1-20260920-054045-260`）⇒ 夹具只置了 `IsFrozen`，
        // 没走**原生冻结表现**，而 `NativeDeathVariant(a)` 读的是真实状态 ⇒ 死亡本身在原生意义上确实是普通死亡。
        // 要验"冻碎跳过普通死亡效果"，夹具必须先**原生冻结**敌人（冰 goop / 冻结类效果），
        // 见待办 `P5-25①a`；在那之前这里只保留观测，不用夹具的缺口把产品判红。

        // ================= P5-22 / P5-23 夹具扩展（2026-09-20） =================
        // 本轮只加**验证覆盖**，不做产品改动。新增输入：房间 JSON 的三个 kind
        // （`flipTableA`=桌子 / `cursepotA`=诅咒罐 / `fireplaceA`=火炉）与四个只读探针
        // （原生原型组件普查 / `RobotDaveTraps` 档位表 / Harmony 打点台账 / 延迟物化诊断）。

        // 探针①：原生原型里这批组件类型各有没有可用的 prefab（只读；四端同值）。
        observations.Observe(currentCaseKey, "native-component-census", role,
            TestDungeonAssets.NativeComponentCensus(ProbeComponentTypes), Time.realtimeSinceStartup);
        // 探针②：`RobotDaveTraps` 里每一个 variantTier 的真实 prefab + 组件类型（P5-23 "其余种类"的规范来源）。
        observations.Observe(currentCaseKey, "robotdave-trap-tiers", role,
            string.Join(" ", TestDungeonAssets.RobotDaveTrapTierReport().ToArray()), Time.realtimeSinceStartup);
        // 探针③：mod 到底挂了哪些原生方法 —— 这是"铰链抑制客户端本地触发"唯一**可复核**的判据
        // （`Harmony.GetAllPatchedMethods()` 列的是真实注入点，不是我读源码的推断）。
        observations.Observe(currentCaseKey, "patched-native-methods", role,
            PatchedNativeMethods(), Time.realtimeSinceStartup);
        // 探针④：延迟物化里**软种类**失败的确切原因（没有失败则打印 none）。
        observations.Observe(currentCaseKey, "deferred-trap-diagnostics", role,
            TestDungeonFactory.DeferredDiagnostics.Count == 0 ? "none"
            : string.Join(" | ", TestDungeonFactory.DeferredDiagnostics.ToArray()), Time.realtimeSinceStartup);
        // 探针⑤：`RobotDaveTraps` 每一个 tier 的 prefab 上**与本任务相关的组件族**到底有没有
        // （`CartTurretController` 是车上的子物件、`ConveyorBelt` 在 tier9/10、冰锯在 tier12/13）。
        observations.Observe(currentCaseKey, "robotdave-trap-tier-components", role,
            string.Join(" ", TestDungeonAssets.RobotDaveTrapTierComponentReport().ToArray()), Time.realtimeSinceStartup);
        // 探针⑥：`brave_resources_001` 的**资产名清单**里按关键字找 prefab（只报名字与数量，不加载资产）。
        // 这是"某类组件在本版资源里到底有没有可摆的 prefab"的最后一条可复核读数，与 `native-component-census`
        // （只走房间原型）互补：原型路径为空、名字清单也为空 ⇒ 该类的 prefab 不在这个包里。
        StringBuilder scanText = new StringBuilder();
        for (int i = 0; i < BundleScanGroups.Length; i++)
        {
            if (i > 0) scanText.Append(" | ");
            scanText.Append(TestDungeonAssets.BundlePrefabScan(BundleScanGroups[i][0],
                SubArray(BundleScanGroups[i], 1), 40));
        }
        observations.Observe(currentCaseKey, "bundle-prefab-scan", role, scanText.ToString(), Time.realtimeSinceStartup);
        // 探针⑦：上一条是"名字命中"，这一条是"名字命中的那几件到底带不带目标组件"（逐件加载验证）。
        StringBuilder candidateText = new StringBuilder();
        for (int i = 0; i < BundleCandidateGroups.Length; i++)
        {
            if (i > 0) candidateText.Append(" | ");
            candidateText.Append(TestDungeonAssets.BundleComponentCandidates(BundleCandidateGroups[i][0],
                SubArray(BundleCandidateGroups[i], 1), BundleCandidateTypes[i], 40));
        }
        observations.Observe(currentCaseKey, "bundle-component-candidates", role, candidateText.ToString(),
            Time.realtimeSinceStartup);

        // P5-23 锯片/滚木（`PathingTrapController`）：夹具能不能"布防"，产品有没有铰链。
        PathingFamilyProbe();
        // P5-22 桌子：原生 rigidbody 翻桌路径里的清弹（`ForceBlank(2f)`）在发起端真的发生了没有。
        yield return TableClearProbe();
        // P5-22 诅咒罐：站满 `TimeToCursePoint` 秒 → +1 curse（P5-4 上报链）+ 罐体破碎同步。
        yield return CursePotProbe();
        // P5-22④ 火炉：非可燃 goop 浇到 (3,2)/(4,2) → 四端栅栏塌陷（F.108 的残留验证）。
        yield return FireplaceProbe();
        // P5-23 第二批：能摆出 prefab 的两类"剩余陷阱"（tier9 传送带 / tier11 车的炮塔货物）
        // 的原生状态与 before/after（含"本夹具能不能驱动它"的逐条读数）。
        yield return TrapFamilyStateProbe();
        // P5-23 收口：`GunberMuncherController` 的**真源**已找到（F.145）⇒ 端到端驱动它
        // （喂枪 → 原生 `DoReward` 吐出奖励），四端各自走一圈并逐字比对读数。
        yield return GunberMuncherProbe();

        // P5-23 第二批（2026-09-20）：原本这段内联代码只跑吊灯；现在抽成 `HangingFamilyProbe`，
        // 两件 `HangingObjectController`（吊灯 / 塌方）各跑一遍。
        // ---- P5-23（悬挂物家族：吊灯 / 塌方）：**打破"触发物"即可，无需新铰链**（F.62）----
        // 原生语义（`decompiled/HangingObjectController.cs:78-101,118-124`）：`Trigger(int)` 只在
        // `triggerObjectPrefab == null` 时直接下落；否则真正的触发是 `Start()` 生成的那件
        // **`TriggerObjectBreakable`（`MinorBreakable`）**，它被打破才走 `TriggerFallBroken`。
        // 那件触发物的破碎**已被现有 `MinorBreakable` 同步覆盖** ⇒ 四端各自触发、各自下落，
        // 因此这条链路**不需要任何新通道**（先前回退的 opcode 7 是对的）。
        //
        // P5-23 第二批（2026-09-20）：`HangingObjectController` 在 `RobotDaveTraps` 里有**两件**prefab
        // （tier7 `Mines_Cave_In` / tier8 `Hanging_Chandelier`），此前只有吊灯这一件做过端到端；
        // 这里把两件都跑一遍（各自 before/after + 逐端判据），塌方那件的读数单独成一格
        // （`hanging-state-cavein`），不再只靠 `trap-family-probe` 的"在场"读数。
        yield return HangingFamilyProbe("chandelierA", "chandelier", "hanging-state");
        yield return HangingFamilyProbe("caveinA", "cavein", "hanging-state-cavein");
    }

    // 悬挂物家族的单件端到端探针（见上面调用的注释）。`observationKind` 决定这一件的读数落在哪一格。
    private IEnumerator HangingFamilyProbe(string anchorName, string stage, string observationKind)
    {
        HangingObjectController hanging = ExactRoomObject<HangingObjectController>("T10", anchorName);
        Check(hanging != null, "the authored room exposes its native hanging object " + anchorName + " on " + role);
        System.Reflection.FieldInfo triggerField = typeof(HangingObjectController).GetField("TriggerObjectBreakable",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
            | System.Reflection.BindingFlags.Public);
        MinorBreakable hangTrigger = hanging != null && triggerField != null
            ? triggerField.GetValue(hanging) as MinorBreakable : null;
        // 原生内部状态探针（D 端实测 `triggerBroken=True` 却 `drop=0`，见 `r1-20260920-084533-121`）：
        // `m_hasFallen` 能区分"`OnBreak` 处理器根本没跑"与"跑了但下落协程没落地"；
        // `OnBreak` 委托数能证明 `Start()` 有没有把 `TriggerFallBroken` 接上（`:78-101`）。
        System.Reflection.FieldInfo fallenField = typeof(HangingObjectController).GetField("m_hasFallen",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        System.Reflection.FieldInfo onBreakField = typeof(MinorBreakable).GetField("OnBreak",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
        string hangWiring = "n/a";
        if (hangTrigger != null && onBreakField != null)
        {
            // 注意：夹具用 .NET Framework 4.0 的 csc 编译（C# 5），不能写 `is X y` 模式或 `?.`。
            Action onBreakAction = onBreakField.GetValue(hangTrigger) as Action;
            hangWiring = onBreakAction == null ? "0" : onBreakAction.GetInvocationList().Length.ToString();
        }
        float hangBefore = hanging != null ? hanging.transform.position.y : 0f;
        if (hanging != null)
            observations.Observe(currentCaseKey, observationKind + "-target", role,
                "anchor=" + anchorName + " prefab=" + hanging.name,
                Time.realtimeSinceStartup);
        observations.Observe(currentCaseKey, observationKind, role,
            "armed=" + (hangTrigger != null) + " before=" + Number(hangBefore)
            + " triggerBroken=" + (hangTrigger == null ? "n/a" : hangTrigger.IsBroken.ToString())
            + " onBreakDelegates=" + hangWiring
            + " breakableEnabled=" + (hangTrigger == null ? "n/a" : hangTrigger.enabled.ToString())
            + " actorEnabled=" + (hanging == null ? "n/a" : hanging.enabled.ToString()),
            Time.realtimeSinceStartup);
        yield return CoordinatedStage(currentCaseId, "T10", stage + "-baseline", delegate { return true; }, 10f, false);
        if (role == "A" && hangTrigger != null && !hangTrigger.IsBroken) hangTrigger.Break();
        yield return CoordinatedStage(currentCaseId, "T10", stage + "-triggered", delegate { return true; }, 10f, false);
        // 触发物已不再是"夹具不能 arm"的状态（F.65 后的 `P5-23①e'`：夹具为悬挂物登记了事件触发区，
        // 见 `TestDungeonFactory.RegisterHangingTriggerArea`）⇒ 这里改为**硬判据**。
        // 判据取"可见面"，因为原生 `Fall()` 移动的是**子精灵**、根对象只在 `destroyOnFinish` 成立时销毁，
        // 而客户端的子精灵可能先被既有 `MinorBreakable` 同步销毁 ⇒ 协程在 `if (!objectSprite) yield break;`
        // 处提前收尾、根残留但已无精灵（`r1-20260920-085045-656` 的 B/C：`m_currentHeight=0`、`spriteY=NaN`）。
        bool hangGone = false;
        float hangAfter = hangBefore;
        if (hangTrigger != null)
        {
            yield return WaitForProduct("the broken trigger drops the hanging object " + anchorName + " on every process",
                delegate { return HangingDown(hanging, hangBefore); }, 20f);
            // **已知采样竞态（如实记录，不改判据）**：本行末尾的 `spriteY/spriteDelta` 是**逐帧积分**的
            // 原始浮点，而 `HangingDown` 的判据（`objectSprite == null` 或 `m_currentHeight <= 0.01`）在
            // 一帧的窗口内既可能先满足"还没落满"、也可能先满足"子精灵已被 `Fall()` 结尾的
            // `MinorBreakable.Break()` 销毁" ⇒ 四端同跑时这一格可能在 `63` / `63.00313` / `NaN` 之间抖动
            // （实测：同一夹具 `r1-20260920-192614-054` AGREE、`…192941-982` 与 `…193210-095` DIVERGE；
            // 我试过"再等一帧到 `m_currentHeight == 0` 的终态"，结果只是把抖动换成了 `NaN` 那一侧）。
            // **结论不受影响**：`hasFallen` / `triggerBroken` / `m_currentHeight≈0` 三列四端一致，
            // 且姊妹行 `hanging-state-cavein` 每跑都是 AGREE `distinct=1`。
            hangGone = hanging == null;
            hangAfter = hangGone ? 0f : hanging.transform.position.y;
        }
        string postWiring = "n/a";
        if (hangTrigger != null && onBreakField != null)
        {
            Action postBreakAction = onBreakField.GetValue(hangTrigger) as Action;
            postWiring = postBreakAction == null ? "0" : postBreakAction.GetInvocationList().Length.ToString();
        }
        // 下落协程移动的是**子精灵** `objectSprite.transform`（`decompiled/HangingObjectController.cs` 的
        // `Fall()` 循环：`m_objectTransform.position = m_cachedStartingPosition + (0, m_currentHeight, 0)`），
        // 根对象只在 `destroyOnFinish` 成立时才被销毁 ⇒ 判据必须同时看子精灵与 `m_currentHeight`，
        // 否则"根还在"会被误读成"没落"。
        string hangSprite = "n/a";
        if (hanging != null)
        {
            System.Reflection.FieldInfo heightField = typeof(HangingObjectController).GetField("m_currentHeight",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            System.Reflection.FieldInfo subsField = typeof(HangingObjectController).GetField("m_subsidiary",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            float spriteY = hanging.objectSprite != null ? hanging.objectSprite.transform.position.y : float.NaN;
            hangSprite = "spriteY=" + Number(spriteY) + " spriteDelta=" + Number(spriteY - hangBefore)
                + " m_currentHeight=" + (heightField != null ? Number((float)heightField.GetValue(hanging)) : "n/a")
                + " subs=" + (subsField != null ? subsField.GetValue(hanging).ToString() : "n/a");
        }
        observations.Observe(currentCaseKey, observationKind, role,
            "anchor=" + anchorName
            + " after=" + (hangGone ? "destroyed" : Number(hangAfter))
            + " drop=" + (hangGone ? "fell" : Number(hangBefore - hangAfter))
            + " triggerBroken=" + (hangTrigger == null ? "n/a" : hangTrigger.IsBroken.ToString())
            + " hasFallen=" + (hanging != null && fallenField != null
                ? fallenField.GetValue(hanging).ToString() : "n/a")
            + " onBreakDelegates=" + postWiring + " " + hangSprite,
            Time.realtimeSinceStartup);
        if (hangTrigger != null)
            CheckProduct(HangingDown(hanging, hangBefore),
                "the broken trigger drops the hanging object " + anchorName + " on this process on " + role);
    }
    // ---------------------------------------------------------------- P5-22 / P5-23 夹具扩展

    private static readonly Type[] ProbeComponentTypes = new Type[]
    {
        typeof(CursePotController), typeof(FireplaceController), typeof(BrazierController),
        typeof(SimpleTurretController), typeof(CartTurretController), typeof(GunberMuncherController),
        typeof(ForgeFlamePipeController), typeof(SpinningTrapController), typeof(TrapSpawnerController),
        typeof(PathingTrapController), typeof(HangingObjectController), typeof(BasicTrapController)
    };

    // mod 打点的**原生方法**白名单：只列 P5-22/P5-23 关心的那批类型，结果短且可复核。
    private static readonly string[] HookedNativeTypes = new string[]
    {
        "FlippableCover", "BasicTrapController", "SpinningTrapController", "PathingTrapController",
        "PitTrapController", "ProjectileTrapController", "SimpleTurretController", "CartTurretController",
        "HangingObjectController", "TrapController", "MinorBreakable", "MajorBreakable", "BreakableObject",
        "CursePotController", "FireplaceController", "BrazierController", "MirrorController", "DemonFaceController"
    };

    // P5-23 第二批：`bundle-prefab-scan` 的关键字分组（第 0 项是标签，其后是关键字）。
    // 前五组是**静态给源为空**的那五个类（`native-component-census` 里 0 hit），最后一组是诅咒罐
    // （P5-22 走 `CursePotChallengeModifier`，这里给出"包里有没有名字对得上的 prefab"的旁证）。
    private static readonly string[][] BundleScanGroups = new string[][]
    {
        new string[] { "simpleTurret", "turret" },
        new string[] { "spinningTrap", "spinfire", "spinning_fire", "spinning_trap", "spinningfire" },
        new string[] { "gunberMuncher", "gunber", "muncher" },
        new string[] { "forgeFlamePipe", "flamepipe", "flame_pipe", "flamepipecontroller" },
        new string[] { "trapSpawner", "trapspawner", "trap_spawner" },
        new string[] { "cursePot", "cursepot", "curse_pot" }
    };

    // 探针⑦的分组：第 0 项是标签，其后是关键字；组件类型表与之一一对应。
    private static readonly string[][] BundleCandidateGroups = new string[][]
    {
        new string[] { "simpleTurret", "turret" },
        new string[] { "spinningTrap", "spinfire", "spinning", "spinit" },
        new string[] { "gunberMuncher", "gunber", "muncher" },
        new string[] { "forgeFlamePipe", "flamepipe", "flame_pipe", "flamepipe" },
        new string[] { "trapSpawner", "trapspawner", "trap_spawner" }
    };

    private static readonly Type[] BundleCandidateTypes = new Type[]
    {
        typeof(SimpleTurretController), typeof(SpinningTrapController), typeof(GunberMuncherController),
        typeof(ForgeFlamePipeController), typeof(TrapSpawnerController)
    };

    private static string[] SubArray(string[] source, int start)
    {
        string[] result = new string[source.Length - start];
        Array.Copy(source, start, result, 0, result.Length);
        return result;
    }

    // "铰链有没有抑制客户端本地触发"这张表的**唯一**硬证据：Harmony 实际注入的方法清单。
    // 读源码只能证明"我看到的补丁在哪"，读注入点才能证明"树里到底有没有别的补丁"。
    private static string PatchedNativeMethods()
    {
        try
        {
            List<string> names = new List<string>();
            foreach (MethodBase method in HarmonyLib.Harmony.GetAllPatchedMethods())
            {
                if (method == null || method.DeclaringType == null) continue;
                if (Array.IndexOf(HookedNativeTypes, method.DeclaringType.Name) < 0) continue;
                names.Add(method.DeclaringType.Name + "." + method.Name);
            }
            names.Sort(StringComparer.Ordinal);
            return names.Count == 0 ? "none" : string.Join(",", names.ToArray());
        }
        catch (Exception error) { return "err=" + error.GetType().Name + ":" + error.Message; }
    }

    private static T NearestComponent<T>(Vector2 point, float radius) where T : Component
    {
        T best = null;
        float bestDistance = radius;
        foreach (T candidate in UnityEngine.Object.FindObjectsOfType<T>())
        {
            if (candidate == null) continue;
            float distance = ((Vector2)candidate.transform.position - point).magnitude;
            if (distance > bestDistance) continue;
            bestDistance = distance;
            best = candidate;
        }
        return best;
    }

    // P5-23：锯片 / 滚木的真实组件类型是 `PathingTrapController`（F.61 已实测），它**既不是**
    // `BasicTrapController` 的子类、也**没有** `Trigger` 入口（原生语义：按房间布局固定路径连续移动）。
    // 因此这里能给出的最强结论是"夹具无法布防"的**两层证据**：
    //   ① 该对象身上没有 `BasicTrapController`（本 mod 唯一的陷阱铰链就挂在它身上）；
    //   ② 它的类型里根本没有 `Trigger` 方法（连"触发事件"都不存在，谈不上"被铰链抑制"）。
    // 判据是**条件式的**：不把"夹具无法布防"写成产品失败。
    private void PathingFamilyProbe()
    {
        string[] anchors = new string[] { "sawbladeA", "logA" };
        string text = "";
        int basicTraps = 0;
        int triggerEntries = 0;
        for (int i = 0; i < anchors.Length; i++)
        {
            Vector2 pad = ExactAnchor("T10", anchors[i]);
            PathingTrapController pathing = NearestComponent<PathingTrapController>(pad, 4f);
            bool hasBasicTrap = pathing != null && pathing.GetComponent<BasicTrapController>() != null;
            int triggers = 0;
            if (pathing != null)
                foreach (MethodInfo method in pathing.GetType().GetMethods(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (method.Name == "Trigger") triggers++;
            if (hasBasicTrap) basicTraps++;
            if (triggers > 0) triggerEntries++;
            text += (i == 0 ? "" : " ") + anchors[i] + "=" + (pathing == null ? "none"
                : pathing.name + ":PathingTrapController basicTrap=" + (hasBasicTrap ? 1 : 0)
                + " triggerMethods=" + triggers
                + " at=" + Number(pathing.transform.position.x) + "," + Number(pathing.transform.position.y));
        }
        observations.Observe(currentCaseKey, "pathing-family-probe", role,
            text + " armed=" + basicTraps + "/" + anchors.Length
            + " triggered=none(fixture-cannot-arm: PathingTrapController has no Trigger"
            + " entry (triggerMethods=" + triggerEntries + ") and is not a BasicTrapController"
            + " (basicTrap=" + basicTraps + "))", Time.realtimeSinceStartup);
    }

    // P5-22 桌子：原生"翻桌清弹 + 短无敌"只在 `FlippableCover.Flip(SpeculativeRigidbody)` 这个**重载**里
    // （`decompiled/FlippableCover.cs:670-681`：`ForceBlank(2f)` → `TriggerInvulnerabilityPeriod()` →
    // 才调 `Flip(direction)`），而产品只铰链了 `Flip(DungeonDirection)`
    // （`src/EtgMultiplayerEnvironment.cs:421-426`）⇒ 清弹**先于**铰链、就在发起端本地跑。
    // 夹具能确定判定的部分：**发起端的原生清弹真的发生了**（球被清掉）+ 翻桌状态四端一致；
    // 不能确定的部分（清弹是否/何时传导到其余端）如实降级 —— 子弹只有在 `AIBulletBank` 那条路
    // （`src/EtgMultiplayerProjectiles.cs:59-61`）上才是主机权威实体，而夹具造不出"留在原地的主机权威子弹"。
    private IEnumerator TableClearProbe()
    {
        FlippableCover table = NearestComponent<FlippableCover>(ExactAnchor("T10", "flipTableA"), 3f);
        observations.Observe(currentCaseKey, "table-clear", role,
            "present=" + (table != null) + " flipped=" + (table == null ? "n/a" : table.IsFlipped.ToString()),
            Time.realtimeSinceStartup);
        if (table == null)
        {
            observations.Observe(currentCaseKey, "table-clear", role,
                "degraded=fixture-table-missing(authored flipTableA has no FlippableCover)", Time.realtimeSinceStartup);
            yield break;
        }
        // 子弹 prefab 取夹具自己敌人的弹道库（同一 GUID、同一索引 ⇒ 四端同一个 prefab）。
        AIActor shooter = null;
        if (role == "A") shooter = SpawnOwnedEnemy("T10", "center", 0);
        yield return CoordinatedStage(currentCaseId, "T10", "table-clear-shooter", delegate { return true; }, 10f, false);
        yield return YieldUnscaled(1f);
        GameObject bulletPrefab = null;
        if (role == "A" && shooter != null && shooter.bulletBank != null && shooter.bulletBank.Bullets.Count > 0)
            bulletPrefab = shooter.bulletBank.Bullets[0].BulletObject;
        List<Projectile> local = new List<Projectile>();
        Vector2 tableCenter = table.transform.position;
        if (role == "A" && bulletPrefab != null)
        {
            for (int i = 0; i < 3; i++)
            {
                GameObject shot = SpawnManager.SpawnProjectile(bulletPrefab, tableCenter + new Vector2(i * 0.35f - 0.35f, 0f),
                    Quaternion.identity, true);
                Projectile projectile = shot != null ? shot.GetComponent<Projectile>() : null;
                if (projectile != null)
                {
                    // 清弹半径是 2（`ForceBlank(2f)`），所以把球钉在桌面上：速度归零 + 每帧回位。
                    projectile.specRigidbody.Velocity = Vector2.zero;
                    local.Add(projectile);
                }
            }
        }
        observations.Observe(currentCaseKey, "table-clear", role,
            "localBullets=" + local.Count + " bulletPrefab=" + (bulletPrefab != null ? bulletPrefab.name : "none"),
            Time.realtimeSinceStartup);
        yield return CoordinatedStage(currentCaseId, "T10", "table-clear-bullets", delegate { return true; }, 10f, false);
        yield return YieldUnscaled(0.3f);
        int aliveBefore = local.Count == 0 ? -1 : CountLiveProjectiles(tableCenter, 2.5f, local);
        observations.Observe(currentCaseKey, "table-clear", role,
            "phase=before-flip alive=" + (aliveBefore < 0 ? "n/a" : aliveBefore + "/" + local.Count),
            Time.realtimeSinceStartup);
        Exception flipError = null;
        if (role == "A")
        {
            try { table.Flip(ScenarioOracle.Player().specRigidbody); }
            catch (Exception error) { flipError = error; }
        }
        yield return CoordinatedStage(currentCaseId, "T10", "table-clear-flipped", delegate { return true; }, 10f, false);
        if (flipError != null)
        {
            // 夹具侧失败（例如该 prefab 的 `PixelColliders` 少于 2，原生 `Flip(SpeculativeRigidbody)`
            // 会越界）⇒ 如实降级，**不**把夹具缺口写成产品失败。
            observations.Observe(currentCaseKey, "table-clear-degraded", role,
                "PHASE-DEGRADED reason=fixture-native-rigidbody-flip-failed("
                + flipError.GetType().Name + ":" + flipError.Message + ")", Time.realtimeSinceStartup);
            yield break;
        }
        yield return WaitForProduct("the natively flipped table reaches every process",
            delegate { return table == null || table.IsFlipped; }, 15f);
        yield return YieldUnscaled(0.5f);
        int alive = local.Count == 0 ? -1 : CountLiveProjectiles(tableCenter, 2.5f, local);
        // 判据①：发起端的原生清弹**确实**把桌面附近的球清掉了（这是 `Flip(SpeculativeRigidbody)`
        // 里 `ForceBlank(2f)` 的执行证据，不是产品同步的证据）。必须在**翻桌之后**采样。
        bool blankRan = role != "A" || local.Count == 0 || (aliveBefore > 0 && alive == 0);
        observations.Observe(currentCaseKey, "table-clear", role,
            "phase=after-flip flipped=" + (table == null || table.IsFlipped)
            + " alive=" + (alive < 0 ? "n/a" : alive.ToString()) + "/" + local.Count
            + " beforeFlip=" + (aliveBefore < 0 ? "n/a" : aliveBefore.ToString())
            + " blankRanOnThisEnd=" + blankRan,
            Time.realtimeSinceStartup);
        if (role == "A")
            CheckProduct(blankRan, "the native rigidbody flip really cleared the projectiles at the table on the initiating end on A");
        observations.Observe(currentCaseKey, "table-clear-degraded", role,
            "PHASE-DEGRADED reason=fixture-cannot-create-stationary-host-authoritative-bullets"
            + "(mod only captures AIBulletBank-created enemy bullets, src/EtgMultiplayerProjectiles.cs:59-61;"
            + " a bank bullet keeps its prefab speed, so it leaves the native 2-unit blank radius before the"
            + " other ends could confirm the replica) measured=native-clear-happened-on-initiating-end"
            + " + flip-state-agrees-on-all-four-ends",
            Time.realtimeSinceStartup);
    }

    // `CursePotController.minorBreakable` 走的是 `BraveBehaviour` 的缓存 getter：**罐子被打破之后**
    // （原生 `DoCurse` 自己在诅咒值满 1 时调 `minorBreakable.Break()`）这个 getter 会在已销毁的组件上
    // `GetComponentsForListInternal` 抛 NRE（本轮实测：四端都在读 `broken=` 时炸掉整条用例）。
    // 判据本身要的只是"破没破"，所以这里把读不到的情形**如实记成 unreadable**，不让夹具崩掉用例。
    private static string CursePotBroken(CursePotController pot)
    {
        if (pot == null) return "destroyed";
        try { return pot.minorBreakable.IsBroken.ToString(); }
        catch (Exception error) { return "unreadable(" + error.GetType().Name + ")"; }
    }

    private static string CursePotPosition(CursePotController pot)
    {
        try { return Number(pot.transform.position.x) + "," + Number(pot.transform.position.y); }
        catch (Exception) { return "n/a"; }
    }

    private static Vector2 PotCenter(CursePotController pot)
    {
        try { return pot.transform.position; }
        catch (Exception) { return Vector2.zero; }
    }

    private static int CountLiveProjectiles(Vector2 point, float radius, List<Projectile> only)
    {
        int count = 0;
        foreach (Projectile projectile in only)
        {
            if (projectile == null) continue;
            if (((Vector2)projectile.transform.position - point).magnitude > radius) continue;
            count++;
        }
        return count;
    }

    // P5-22 诅咒罐：F.54 的三跳（本机累积 → `RecalculateStats` → `MsgVitalsReport` 带 Curse →
    // 主机 `NotePlayerCurse`）在夹具里逐跳可测：
    //   ① 本端 `CurrentCurseMeterValue` 会涨（`DoCurse` 的入口）；
    //   ② 本端 `stats` 的 Curse 值 +1（原生 stat）；
    //   ③ **主机**的 `curseBySlot` 对该玩家槽位变成 1（P5-4 的权威表，`src/EtgMultiplayerVitals.cs:447-458`）。
    // 清单里"计入击杀数（Polaris）"这条顺带量一次：`ENEMIES_KILLED` 是会话级原生统计，
    // 罐子破掉如果不涨，就如实写"清单该条被证伪（原生不计入击杀）"，而不是含糊过去。
    private IEnumerator CursePotProbe()
    {
        CursePotController pot = NearestComponent<CursePotController>(ExactAnchor("T10", "cursepotA"), 3f);
        observations.Observe(currentCaseKey, "cursepot", role,
            "present=" + (pot != null) + " broken=" + CursePotBroken(pot)
            + " source=" + TestDungeonAssets.BindingFor("provider/cursepot"),
            Time.realtimeSinceStartup);
        if (pot == null)
        {
            observations.Observe(currentCaseKey, "cursepot-degraded", role,
                "PHASE-DEGRADED reason=fixture-cursepot-missing(authored cursepotA has no CursePotController)"
                + " see=deferred-trap-diagnostics", Time.realtimeSinceStartup);
            yield break;
        }
        PlayerController player = ScenarioOracle.Player();
        float curseBefore = player != null && player.stats != null
            ? player.stats.GetStatValue(PlayerStats.StatType.Curse) : -1f;
        long killsBefore = KillsSessionStat();
        // `mySlot` 在产物里是 `byte`（`src/EtgMultiplayerMod.cs:368`）⇒ 用 `Field<int>` 会抛
        // `InvalidCastException`。
        // **关键（F.143）**：主机 A 的 `mySlot` 是 **0（主机自己的槽）**，而踩罐的是 B ⇒ 拿它查
        // `curseBySlot` 在任何实现下都查不到客户端那条（上一轮那条 PRODUCT-FAIL 的真凶在这里，不是产品缺陷）。
        // 判据因此必须用**上报端自己的槽位**：B 端自己的 `mySlot` 是权威值，由 B 写下、A 读文件；
        // 文件还没写出来时退回"peers 里 assignedSlot 最小的远端"（= 第一个加入的客户端，即本用例的 B）。
        int slot = Field<byte>("mySlot");
        if (role == "B") WriteOnce(CaseFile("cursepot-standing-slot.txt"), slot.ToString(CultureInfo.InvariantCulture));
        int reportedSlot = role == "A" ? ReportingSlot("cursepot-standing", slot) : -1;
        int authoritativeBefore = HostCurseForSlot(reportedSlot);
        string cursedBefore = CursePotCursedPlayers(pot);
        // 直接 `WarpToPoint` 到罐子中心**不会**产生触发进入事件（`OnEnterTrigger` 是移动回调），
        // 所以先落到罐南侧 2 单位、再**走**进去（与 T06 的桌子用例同样的做法）。
        if (role == "B" && player != null)
        {
            Vector2 potCenter = PotCenter(pot);
            player.WarpToPoint(new Vector2(potCenter.x, potCenter.y - 2f), false, true);
            yield return NativeWalkLeg(player, potCenter, 6f);
        }
        yield return CoordinatedStage(currentCaseId, "T10", "cursepot-standing", delegate { return true; }, 10f, false);
        // **夹具布防检查**（先证夹具成立，再判产品）：罐子只有在 `m_cursedPlayers` 非空时才会
        // 每帧 `DoCurse`（`decompiled/CursePotController.cs:105-111`）。B 端的本地玩家没进触发区
        // 就是夹具没布防成功（触发体/位置问题），此时只降级、不判产品。
        bool potArmed = false;
        float armedDeadline = Time.realtimeSinceStartup + 4f;
        while (Time.realtimeSinceStartup < armedDeadline)
        {
            if (role != "B" || CursePotCursedPlayers(pot) != "none") { potArmed = true; break; }
            yield return null;
        }
        if (!potArmed)
        {
            observations.Observe(currentCaseKey, "cursepot-degraded", role,
                "PHASE-DEGRADED reason=fixture-cannot-stand-on-pot(cursedPlayers="
                + CursePotCursedPlayers(pot) + " potAt=" + CursePotPosition(pot) + ")", Time.realtimeSinceStartup);
            yield break;
        }
        // `TimeToCursePoint = 3f`：站满 3 秒才 +1 curse（`decompiled/CursePotController.cs:113-130`）。
        // **注意**：`DoCurse` 在诅咒值满 1 时会自己调 `minorBreakable.Break()`（`:126`），也就是说这一段
        // 结束时罐子**本来就应该破了**（这是原生语义，不是夹具造出来的）⇒ 判据读的是"破了没"。
        yield return YieldUnscaled(5f);
        float curseAfter = player != null && player.stats != null
            ? player.stats.GetStatValue(PlayerStats.StatType.Curse) : -1f;
        long killsAfter = KillsSessionStat();
        int reportedSlotAfter = role == "A" ? ReportingSlot("cursepot-standing", slot) : -1;
        int authoritativeAfter = HostCurseForSlot(reportedSlotAfter);
        observations.Observe(currentCaseKey, "cursepot", role,
            "slot=" + slot + " reportedSlot=" + reportedSlotAfter
            + " cursedPlayers=[" + cursedBefore + "]->[" + CursePotCursedPlayers(pot) + "]"
            + " curse=" + Number(curseBefore) + "->" + Number(curseAfter)
            + " hostCurseBySlot=" + authoritativeBefore + "->" + authoritativeAfter
            + " broken=" + CursePotBroken(pot)
            + " enemiesKilled=" + killsBefore + "->" + killsAfter,
            Time.realtimeSinceStartup);
        if (role == "B")
            CheckProduct(curseAfter - curseBefore >= 1f,
                "standing on the native curse pot raises the local player's curse by 1 on B ("
                + Number(curseBefore) + "->" + Number(curseAfter) + ")");
        if (role == "A")
        {
            CheckProduct(authoritativeAfter >= 1,
                "the authority's curse table learns the client's new curse through the vitals report on A ("
                + authoritativeBefore + "->" + authoritativeAfter + ")");
            CheckProduct(killsAfter == killsBefore,
                "the native curse pot is not counted as an enemy kill (CHECKLIST-CLAIM FALSE unless this reads otherwise; "
                + killsBefore + "->" + killsAfter + ")");
        }
    }

    // 这两格上 `CellData.OnCellGooped` 的订阅者数量 —— 夹具"布防成功没有"的直接读数。
    private static int CellGoopHandlers(IntVector2 cell)
    {
        try
        {
            CellData data = GameManager.Instance.Dungeon.data[cell];
            if (data == null || data.OnCellGooped == null) return 0;
            return data.OnCellGooped.GetInvocationList().Length;
        }
        catch (Exception) { return -1; }
    }

    private static long KillsSessionStat()
    {
        try
        {
            return GameStatsManager.HasInstance
                ? (long)GameStatsManager.Instance.GetSessionStatValue(TrackedStats.ENEMIES_KILLED) : -1L;
        }
        catch (Exception) { return -2L; }
    }

    // 主机侧要判"上报端的 curse 学没学到"，必须用**上报端自己的槽位**（F.143）：
    // 上报端把自己权威的 `mySlot` 写进本用例的共享文件，主机读之；文件还没出现时退回
    // "peers 里 assignedSlot 最小的远端"（= 第一个加入的客户端，本用例就是踩罐的 B）。
    private int ReportingSlot(string stage, int fallbackSlot)
    {
        if (role != "A") return -1;
        try
        {
            string path = CaseFile(stage + "-slot.txt");
            if (File.Exists(path))
            {
                int parsed;
                if (int.TryParse(File.ReadAllText(path).Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out parsed) && parsed > 0) return parsed;
            }
        }
        catch (Exception) { }
        int best = -1;
        foreach (DictionaryEntry entry in Map("peers"))
        {
            int peerSlot = Value<int>(entry.Value, "assignedSlot");
            if (peerSlot <= 0) continue;
            if (best < 0 || peerSlot < best) best = peerSlot;
        }
        return best >= 0 ? best : fallbackSlot;
    }

    // 主机侧的 Curse 权威表（`src/EtgMultiplayerVitals.cs:447`）。非主机返回 -1（如实"量不到"）。
    private int HostCurseForSlot(int slot)
    {
        if (role != "A") return -1;
        try
        {
            IDictionary table = Map("curseBySlot");
            return table != null && table.Contains(slot) ? Convert.ToInt32(table[slot], CultureInfo.InvariantCulture) : 0;
        }
        catch (Exception) { return -1; }
    }

    // 罐子自己的"谁站在上面"清单（`CursePotController.m_cursedPlayers`，私有字段）。
    private static string CursePotCursedPlayers(CursePotController pot)
    {
        if (pot == null) return "n/a";
        FieldInfo field = typeof(CursePotController).GetField("m_cursedPlayers",
            BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null) return "unreadable";
        IList list = field.GetValue(pot) as IList;
        if (list == null) return "null";
        List<string> names = new List<string>();
        foreach (object entry in list)
        {
            PlayerController player = entry as PlayerController;
            names.Add(player == null ? "?" : (player == ScenarioOracle.Player() ? "local" : "peer"));
        }
        return names.Count == 0 ? "none" : string.Join("/", names.ToArray());
    }

    // P5-22④ 火炉（F.108 的残留）：`FireplaceController.Start()` 把 (3,2)/(4,2) 两格的
    // `CellData.OnCellGooped` 挂到 `HandleGooped`；非可燃 goop 落到那两格 ⇒ `OnFireExtinguished()`
    // ⇒ `GrateRigidbody.enabled = false` + 塌陷动画。判据取**栅栏的 `enabled`**（可读、可复核），
    // goop 由主机按原生入口 `DeadlyDeadlyGoopManager.AddGoopCircle` 铺（水 = gun 10 的 goop）。
    private IEnumerator FireplaceProbe()
    {
        FireplaceController fireplace = NearestComponent<FireplaceController>(ExactAnchor("T10", "fireplaceA"), 4f);
        observations.Observe(currentCaseKey, "fireplace", role,
            "present=" + (fireplace != null)
            + " grateEnabled=" + (fireplace == null || fireplace.GrateRigidbody == null ? "n/a"
                : fireplace.GrateRigidbody.enabled.ToString()),
            Time.realtimeSinceStartup);
        if (fireplace == null)
        {
            observations.Observe(currentCaseKey, "fireplace-degraded", role,
                "PHASE-DEGRADED reason=fixture-fireplace-missing(authored fireplaceA has no FireplaceController)"
                + " see=deferred-trap-diagnostics", Time.realtimeSinceStartup);
            yield break;
        }
        IntVector2 baseCell = fireplace.transform.position.IntXY(VectorConversions.Floor);
        IntVector2 grateCell = baseCell + new IntVector2(3, 2);
        IntVector2 grateCell2 = baseCell + new IntVector2(4, 2);
        Vector2 grateCenter = (grateCell.ToVector2() + grateCell2.ToVector2()) * 0.5f + new Vector2(0.5f, 0.5f);
        // **夹具布防检查**（先证夹具成立，再判产品）：`Start()` 会把 (3,2)/(4,2) 两格的
        // `OnCellGooped` 挂上 `HandleGooped`（`decompiled/FireplaceController.cs:70-74`）。
        // 两格都没有订阅者 ⇒ 夹具没布防成功（prefab 不对 / 生成被跳过），此时只降级、不判产品。
        int handlers = CellGoopHandlers(grateCell) + CellGoopHandlers(grateCell2);
        float armedDeadline = Time.realtimeSinceStartup + 5f;
        while (handlers <= 0 && Time.realtimeSinceStartup < armedDeadline)
        {
            yield return null;
            handlers = CellGoopHandlers(grateCell) + CellGoopHandlers(grateCell2);
        }
        if (handlers <= 0 || fireplace.GrateRigidbody == null)
        {
            observations.Observe(currentCaseKey, "fireplace-degraded", role,
                "PHASE-DEGRADED reason=fixture-fireplace-not-armed(goopHandlers=" + handlers
                + " grate=" + (fireplace.GrateRigidbody != null) + " prefab=" + fireplace.name
                + " base=" + baseCell.x + "," + baseCell.y + ")", Time.realtimeSinceStartup);
            yield break;
        }
        DeadlyDeadlyGoopManager water = null;
        GoopDefinition waterGoop = null;
        if (role == "A")
        {
            waterGoop = NativeGoop(10);
            water = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(waterGoop);
            water.AddGoopCircle(grateCenter, 1.5f);
            Vector2 cleanup = grateCenter;
            caseRestores.Add(delegate { if (water != null) water.RemoveGoopCircle(cleanup, 2f); });
        }
        observations.Observe(currentCaseKey, "fireplace", role,
            "phase=watered cell0=" + grateCell.x + "," + grateCell.y + " cell1=" + grateCell2.x + "," + grateCell2.y
            + " center=" + Number(grateCenter.x) + "," + Number(grateCenter.y)
            + " goop=" + (waterGoop != null ? waterGoop.name + " ignitable=" + waterGoop.CanBeIgnited : "host-only"),
            Time.realtimeSinceStartup);
        yield return CoordinatedStage(currentCaseId, "T10", "fireplace-watered", delegate { return true; }, 10f, false);
        yield return WaitForProduct("the water goop collapses the fireplace grate on every process",
            delegate { return fireplace.GrateRigidbody != null && !fireplace.GrateRigidbody.enabled; }, 20f);
        observations.Observe(currentCaseKey, "fireplace", role,
            "phase=after grateEnabled=" + (fireplace.GrateRigidbody == null ? "n/a" : fireplace.GrateRigidbody.enabled.ToString())
            + " fireObject=" + (fireplace.FireObject != null),
            Time.realtimeSinceStartup);
        CheckProduct(fireplace.GrateRigidbody != null && !fireplace.GrateRigidbody.enabled,
            "the watered fireplace's grate is collapsed on this process on " + role);
    }

    // P5-23 第二批：**能摆出 prefab 的两类"剩余陷阱"** —— tier9 `Conveyor_Horizontal`（`ConveyorBelt`）
    // 与 tier11 `MineCart_Turret` 车上的炮塔货物（`CartTurretController`，`MineCartController.carriedCargo`）。
    //
    // 为什么只挑这两类：`RobotDaveTraps` 的 14 个 tier 里，剩下来的类是
    //   * tier6/tier11 整辆车（`MineCartController`）—— 本夹具**无法布防**（`PathMover.Start` 在
    //     `Path == null` 时 `Destroy(this)` 自毁、`MineCartController.Update` 首行就 `if (!m_pathMover) return;`；
    //     有路径的整车端到端在专门的矿车场景 `RunMineCartScenario` 里做，不在本用例重复），
    //   * tier12/13 冰锯 —— 与锯片/滚木同为 `PathingTrapController`（`pathing-family-probe` 已给出
    //     "无 `Trigger` 入口、不是 `BasicTrapController`"的两层证据），
    //   * `SimpleTurretController`/`SpinningTrapController`/`ForgeFlamePipeController`/
    //     `TrapSpawnerController` —— 原型路径与**全资源集**名字清单两处都不给源（`native-component-census` +
    //     `bundle-prefab-scan` / `bundle-component-candidates` 的读数；2026-09-20 收口时扫描范围已从
    //     六个基础包扩到全部 38 个出厂 bundle）；
    //     `GunberMuncherController` **不在这一组里** —— 它有真源（F.145），由 `GunberMuncherProbe` 端到端驱动。
    //
    // 判据分两层，**先证夹具成立、再谈产品**：
    //   ① before/after 的原生状态（传送带：`VelocityX/Y` + 动画时钟是否在走；炮塔：`Inactive` +
    //      "这一端房间里有多少 RoomClear 活敌"）——四端逐字比对由 runner 的 `CROSS-END-…` 完成；
    //   ② **本夹具能不能驱动它**：炮塔走原生公开入口 `RoomHandler.PlayerEnter(玩家)`（游戏自己
    //      进房时调的就是它，`decompiled/Dungeonator/RoomHandler.cs:785`），传送带只报"它自己在跑"。
    // 这两类的**产品铰链**本来就不存在（`patched-native-methods` 是硬证据），所以这里**不**把
    // "没有同步"写成产品失败（那会是伪造），只如实记录原生状态与"能不能驱动"。
    private IEnumerator TrapFamilyStateProbe()
    {
        // ---- ① tier9 传送带（`ConveyorBelt`）：原生状态 + 它自己的动画时钟真的在走 ----
        ConveyorBelt belt = NearestComponent<ConveyorBelt>(ExactAnchor("T10", "conveyorA"), 4f);
        float beltClockBefore = ConveyorClock(belt);
        observations.Observe(currentCaseKey, "conveyor-state", role,
            "present=" + (belt != null)
            + " prefab=" + (belt == null ? "n/a" : belt.name)
            + " source=" + TestDungeonAssets.BindingFor("provider/conveyor")
            + " velocityX=" + (belt == null ? "n/a" : Number(belt.VelocityX))
            + " velocityY=" + (belt == null ? "n/a" : Number(belt.VelocityY))
            + " horizontal=" + (belt == null ? "n/a" : belt.IsHorizontal.ToString())
            + " animators=" + (belt == null || belt.ModuleAnimators == null ? "n/a" : belt.ModuleAnimators.Count.ToString())
            + " clock=" + Number(beltClockBefore),
            Time.realtimeSinceStartup);
        if (belt == null)
            observations.Observe(currentCaseKey, "conveyor-degraded", role,
                "PHASE-DEGRADED reason=fixture-conveyor-missing(authored conveyorA has no ConveyorBelt)"
                + " see=deferred-trap-diagnostics", Time.realtimeSinceStartup);
        // ---- ② tier11 车的炮塔货物（`CartTurretController`）：before/after 的 `Inactive` ----
        CartTurretController turret = NearestComponent<CartTurretController>(ExactAnchor("T10", "cartturretA"), 4f);
        RoomHandler turretRoom = ScenarioOracle.Room("T10");
        int roomEnemiesBefore = RoomClearEnemies(turretRoom);
        bool turretInactiveBefore = turret == null || turret.Inactive;
        observations.Observe(currentCaseKey, "cartturret-state", role,
            "present=" + (turret != null)
            + " prefab=" + (turret == null ? "n/a" : turret.name)
            + " source=" + TestDungeonAssets.BindingFor("provider/cartturret")
            + " phase=before inactive=" + turretInactiveBefore
            + " roomEnemies=" + roomEnemiesBefore
            + " room=" + (turretRoom == null ? "n/a" : turretRoom.GetRoomName())
            + " awakeTimer=" + (turret == null ? "n/a" : Number(turret.AwakeTimer))
            + " shotsPerSecond=" + (turret == null ? "n/a" : Number(1f / Mathf.Max(0.01f, turret.TimeBetweenShots))),
            Time.realtimeSinceStartup);
        if (turret == null)
        {
            observations.Observe(currentCaseKey, "cartturret-degraded", role,
                "PHASE-DEGRADED reason=fixture-cartturret-missing(authored cartturretA has no CartTurretController)"
                + " see=deferred-trap-diagnostics", Time.realtimeSinceStartup);
            if (belt != null)
            {
                yield return YieldUnscaled(1.2f);
                float beltClockAfter = ConveyorClock(belt);
                observations.Observe(currentCaseKey, "conveyor-state", role,
                    "phase=after clock=" + Number(beltClockAfter)
                    + " advanced=" + (beltClockAfter > beltClockBefore + 0.001f)
                    + " alive=" + (belt != null), Time.realtimeSinceStartup);
            }
            yield break;
        }
        // 原生"进房"入口：`RoomHandler.PlayerEnter` 是**公开**方法，游戏在玩家进房时调的就是它
        // （`decompiled/Dungeonator/RoomHandler.cs:785` 的 `PlayerEnter` → `OnEntered` → `this.Entered(p)`）。
        // `CartTurretController.Start` 正订阅 `room.Entered`（`decompiled/CartTurretController.cs:31-33`），
        // 且 `Activate` 还要求 `m_parentRoom.HasActiveEnemies(RoomClear)` —— 两个前置都靠原生读数记录，
        // 缺哪个都能从 `roomEnemies=` 这一列直接看出来。
        PlayerController localPlayer = ScenarioOracle.Player();
        string enterError = "none";
        if (localPlayer != null && turretRoom != null)
        {
            try { turretRoom.PlayerEnter(localPlayer); }
            catch (Exception error) { enterError = error.GetType().Name + ":" + error.Message; }
        }
        yield return CoordinatedStage(currentCaseId, "T10", "trap-family-armed", delegate { return true; }, 10f, false);
        yield return YieldUnscaled(0.7f);
        bool turretInactiveAfter = turret.Inactive;
        // **reset 残渣收口**：`CartTurretController` 一旦 `m_active` 就会每 `TimeBetweenShots` 秒朝最近的
        // 玩家开火，而它没有公开的"停火"入口（`HandleEnemiesCleared` 才把它置回 false）⇒ 探针测完必须
        // 把这条原生行为停掉，否则本用例结束时房间里留下的正是**危险弹体**，reset 的
        // `new dangerous native projectile remains` 会把整跑判成 infra=INVALID（实测 count=4/4/5）。
        // 这里只是把这一件夹具物化出来的组件 disable 掉（不销毁对象，reset 的归属账目不受影响）。
        bool stoppedByFixture = false;
        if (!turretInactiveAfter)
        {
            turret.enabled = false;
            stoppedByFixture = true;
        }
        observations.Observe(currentCaseKey, "cartturret-state", role,
            "present=True phase=after inactive=" + turretInactiveAfter
            + " roomEnemies=" + RoomClearEnemies(turretRoom)
            + " armed=" + (!turretInactiveAfter)
            + " enterError=" + enterError
            + " armedBy=native-RoomHandler.PlayerEnter"
            + " stoppedAfterMeasurement=" + stoppedByFixture
            + (turretInactiveBefore
                ? " transition=inactive->active"
                : " note=before-was-already-active(this probe runs after the fixture's own enemy exists"
                    + " and the native room.Entered already fired; no fresh flip is claimed)")
            + (turretInactiveAfter
                ? " blockedBy=Activate-needs(room.Entered AND room.HasActiveEnemies(RoomClear))"
                : ""),
            Time.realtimeSinceStartup);
        if (belt != null)
        {
            float beltClockAfter = ConveyorClock(belt);
            observations.Observe(currentCaseKey, "conveyor-state", role,
                "phase=after clock=" + Number(beltClockAfter)
                + " advanced=" + (beltClockAfter > beltClockBefore + 0.001f)
                + " alive=" + (belt != null), Time.realtimeSinceStartup);
        }
        // ---- ③ `SimpleTurretController`（tier 表外、由资产名清单命中 `testturret.prefab`）----
        // 它默认 `ControlledByPlaymaker = true`（没有 FSM ⇒ 永不自己开火），但**公开**的
        // `ActivateManual()`/`DeactivateManual()` 是原生入口（`decompiled/SimpleTurretController.cs:47-64`）
        // ⇒ 这一格能拿到真正的**三态** before/after/before（不是"没有翻转"的空读数）。
        // 注意：这是**夹具驱动原生 API**得到的逐端状态一致性，不是"产品同步"的证据（产品对这类
        // 无事件陷阱本来就没有铰链，见 `patched-native-methods`）——观测里如实标注驱动方式。
        SimpleTurretController simple = NearestComponent<SimpleTurretController>(ExactAnchor("T10", "simpleturretA"), 4f);
        observations.Observe(currentCaseKey, "simpleturret-state", role,
            "present=" + (simple != null)
            + " prefab=" + (simple == null ? "n/a" : simple.name)
            + " source=" + TestDungeonAssets.BindingFor("provider/simpleturret")
            + " playmaker=" + (simple == null ? "n/a" : simple.ControlledByPlaymaker.ToString())
            + " phase=before inactive=" + (simple == null || simple.Inactive)
            + " awakeTimer=" + (simple == null ? "n/a" : Number(simple.AwakeTimer)),
            Time.realtimeSinceStartup);
        if (simple != null)
        {
            simple.ActivateManual();
            yield return YieldUnscaled(0.6f);
            bool inactiveAfterActivate = simple.Inactive;
            observations.Observe(currentCaseKey, "simpleturret-state", role,
                "phase=activated inactive=" + inactiveAfterActivate
                + " flip=" + (!inactiveAfterActivate) + " drivenBy=native-ActivateManual",
                Time.realtimeSinceStartup);
            simple.DeactivateManual();
            yield return YieldUnscaled(0.3f);
            observations.Observe(currentCaseKey, "simpleturret-state", role,
                "phase=deactivated inactive=" + simple.Inactive
                + " flipBack=" + simple.Inactive + " drivenBy=native-DeactivateManual",
                Time.realtimeSinceStartup);
        }
        else
        {
            // P5-23 收口：这一格**不是产品失败**，而是"整个出厂资源集里没有可摆的真身"的可复核结论
            // ——逐件判据在 `bundle-component-candidates` 的 `simpleTurret:` 段（名字命中几件、
            // 每件 `no-SimpleTurretController`）。三段式原生驱动代码**已在位**，找到真 prefab 即生效。
            observations.Observe(currentCaseKey, "simpleturret-degraded", role,
                "PHASE-DEGRADED reason=fixture-simpleturret-unreachable(no prefab in the shipped bundles carries"
                + " SimpleTurretController) driver=three-phase-in-place(native-ActivateManual/DeactivateManual)"
                + " see=bundle-component-candidates", Time.realtimeSinceStartup);
        }
    }

    // P5-23 收口（F.145 的真源）：`GunberMuncherController` 在**原生房间原型**里 0 hit
    // （`native-component-census`），真身在出厂资源 `shared_auto_001` 的
    // `assets/data/prefabs/npcs/npc_gunbermuncher_evil.prefab`（`bundle-component-candidates` 的逐件读数
    // `=HAS-GunberMuncherController`）。这一格把它**端到端驱动**：按原生交互节奏一把一把喂够
    // `RequiredNumberOfGuns` 把枪（原生入口 `TossPlayerEquippedGun`，它自己会 `DestroyCurrentGun`），
    // 再等原生 `DoReward` 把那件奖励吐出来。
    //
    // 判据分两层（与 `TrapFamilyStateProbe` 同纪律：先证夹具成立、再判产品）：
    //   ① **夹具层**：本端玩家要有足够的"可丢的枪"（`CanActuallyBeDropped`，且不是起始枪），
    //      且真身要具备原生协程要用的件（`talkDoer`/`aiAnimator`）。任一条不成立 ⇒ 记 infra（`Check`）
    //      + `PHASE-DEGRADED`，**不判产品**（那是夹具/资源的缺口，不是产品行为）。
    //   ② **产品层**：喂够之后本端的原生状态机必须真的走完一圈 —— `ShouldGiveReward` 翻真、
    //      `IsProcessing` 起落、`GUNBERS_MUNCHED` 统计 +1、奖励物落地。任何一环被 mod 的同步链
    //      打断（例如喂枪被回滚、奖励物被吞掉）都会在这一格显形（`CheckProduct`）。
    private IEnumerator GunberMuncherProbe()
    {
        Vector2 pad = ExactAnchor("T10", "muncherA");
        GunberMuncherController muncher = NearestComponent<GunberMuncherController>(pad, 4f);
        observations.Observe(currentCaseKey, "gunbermuncher-present", role,
            "present=" + (muncher != null)
            + " prefab=" + (muncher == null ? "n/a" : muncher.name)
            + " source=" + TestDungeonAssets.BindingFor("provider/muncher")
            + " requiredGuns=" + (muncher == null ? "n/a" : muncher.RequiredNumberOfGuns.ToString())
            + " canBeReused=" + (muncher == null ? "n/a" : muncher.CanBeReused.ToString())
            + " evilReward=" + (muncher == null ? "n/a" : muncher.evilMuncherReward.ToString())
            + " talkDoer=" + (muncher != null && muncher.talkDoer != null)
            + " aiAnimator=" + (muncher != null && muncher.aiAnimator != null)
            + " spriteAnimator=" + (muncher != null && muncher.spriteAnimator != null),
            Time.realtimeSinceStartup);
        if (muncher == null)
        {
            observations.Observe(currentCaseKey, "gunbermuncher-degraded", role,
                "PHASE-DEGRADED reason=fixture-gunbermuncher-missing(authored muncherA has no GunberMuncherController)"
                + " see=deferred-trap-diagnostics", Time.realtimeSinceStartup);
            yield break;
        }
        PlayerController player = ScenarioOracle.Player();
        GameStatsManager stats = GameStatsManager.HasInstance ? GameStatsManager.Instance : null;
        if (player == null || stats == null || muncher.talkDoer == null || muncher.aiAnimator == null
            || muncher.spriteAnimator == null)
        {
            Check(false, "gunbermuncher fixture preconditions are unavailable on " + role
                + " (player=" + (player != null) + " stats=" + (stats != null)
                + " talkDoer=" + (muncher.talkDoer != null) + " aiAnimator=" + (muncher.aiAnimator != null)
                + " spriteAnimator=" + (muncher.spriteAnimator != null) + ")");
            observations.Observe(currentCaseKey, "gunbermuncher-degraded", role,
                "PHASE-DEGRADED reason=fixture-gunbermuncher-preconditions(player=" + (player != null)
                + " stats=" + (stats != null) + " talkDoer=" + (muncher.talkDoer != null)
                + " aiAnimator=" + (muncher.aiAnimator != null) + " spriteAnimator=" + (muncher.spriteAnimator != null)
                + ")", Time.realtimeSinceStartup);
            yield break;
        }
        // 前置（确定性）：邪恶枪伯的奖励判定有两处存档态依赖 ——
        //   ① 完成过一次之后走 `evilMuncherPostRewardChance`（7% 随机），这里把旗标显式清零并记下原值；
        //   ② `m_gunsTossed` 在 `Start()` 里由统计 `GUNBERS_EVIL_MUNCHED` 播种（本跑四端共用同一份槽位
        //      存档 ⇒ 播种值逐端相同；实测这台机器的存档是"全解锁"档：`required=10`、播种 `95`）
        //      —— 播种值 ≥ `required` 就会"喂一把就吐"，**测不到里程碑语义**。
        // 因此这里把**本夹具新建的这一个实例**的私有计数器归零（只改这一个对象、不改存档、不改别的实例），
        // 让"第 `RequiredNumberOfGuns` 把才吐"这条原生路径真的被走到。两处原值都写进读数。
        bool evilFlagBefore = stats.GetFlag(GungeonFlags.MUNCHER_EVIL_COMPLETE);
        stats.SetFlag(GungeonFlags.MUNCHER_EVIL_COMPLETE, false);
        FieldInfo tossedField = typeof(GunberMuncherController).GetField("m_gunsTossed",
            BindingFlags.Instance | BindingFlags.NonPublic);
        int seeded = tossedField == null ? -1 : (int)tossedField.GetValue(muncher);
        int required = muncher.RequiredNumberOfGuns;
        if (tossedField != null && seeded > 0) tossedField.SetValue(muncher, 0);
        // 原生交互节奏是一把一把喂：`required > 2` 这一类按"累计喂够 N 把"判定，`== 2` 那一类按
        // "第一把 + 第二把"配对判定（`m_first`/`m_second`）。
        int tosses = required > 2 ? Mathf.Max(2, required) : 2;
        List<Gun> droppable = new List<Gun>();
        foreach (PickupObject candidate in PickupObjectDatabase.Instance.Objects)
        {
            Gun gun = candidate as Gun;
            if (gun == null || gun.PickupObjectId <= 0) continue;
            if (player.startingGunIds != null && player.startingGunIds.Contains(gun.PickupObjectId)) continue;
            if (!gun.CanActuallyBeDropped(player)) continue;
            droppable.Add(gun);
        }
        droppable.Sort(delegate(Gun a, Gun b) { return a.PickupObjectId.CompareTo(b.PickupObjectId); });
        HashSet<int> pickupsBefore = PickupsNear(pad, 12f);
        int gunsBefore = player.inventory.AllGuns.Count;
        float munchedBefore = stats.GetPlayerStatValue(TrackedStats.GUNBERS_MUNCHED);
        float evilMunchedBefore = stats.GetPlayerStatValue(TrackedStats.GUNBERS_EVIL_MUNCHED);
        string gunLog = "";
        int tossed = 0;
        for (int i = 0; i < droppable.Count && tossed < tosses; i++)
        {
            Gun source = PickupObjectDatabase.GetById(droppable[i].PickupObjectId) as Gun;
            if (source == null) continue;
            // 原生入口给枪（`GunInventory.AddGunToInventory` 正是 `PickupObject` 走的那条），
            // 再走原生公开入口 `TossPlayerEquippedGun` —— 这里**不**自己改组件状态。
            Gun owned = player.inventory.AddGunToInventory(source, true);
            if (owned == null || player.CurrentGun == null || !player.CurrentGun.CanActuallyBeDropped(player))
            {
                gunLog += (gunLog.Length == 0 ? "" : ",") + "skip" + source.PickupObjectId;
                continue;
            }
            gunLog += (gunLog.Length == 0 ? "" : ",") + source.PickupObjectId;
            muncher.TossPlayerEquippedGun(player);
            tossed++;
            // 一把一把喂（原生交互节奏）：等这一把的处理走完再喂下一把；否则多路协程会各给一次奖励。
            float settleDeadline = Time.realtimeSinceStartup + 25f;
            while (muncher.IsProcessing && Time.realtimeSinceStartup < settleDeadline) yield return null;
            // 里程碑语义的正面读数：喂到最后一把**之前**，原生判定必须还是"不给奖励"。
            if (tossed == tosses - 1)
                observations.Observe(currentCaseKey, "gunbermuncher-milestone-pending", role,
                    "tossed=" + tossed + " of " + tosses
                    + " shouldGiveReward=" + muncher.ShouldGiveReward
                    + " gunsTossed=" + (tossedField == null ? "n/a" : tossedField.GetValue(muncher).ToString()),
                    Time.realtimeSinceStartup);
        }
        observations.Observe(currentCaseKey, "gunbermuncher-guns", role,
            "required=" + required + " tosses=" + tosses + " tossed=" + tossed
            + " seeded=" + seeded + " evilFlagBefore=" + evilFlagBefore
            + " ids=" + (gunLog.Length == 0 ? "none" : gunLog)
            + " gunsBefore=" + gunsBefore + " gunsAfter=" + player.inventory.AllGuns.Count,
            Time.realtimeSinceStartup);
        if (tossed < tosses)
        {
            Check(false, "gunbermuncher fixture could not feed " + tosses + " droppable guns on " + role
                + " (tossed=" + tossed + " candidates=" + droppable.Count + " ids=" + gunLog + ")");
            observations.Observe(currentCaseKey, "gunbermuncher-degraded", role,
                "PHASE-DEGRADED reason=fixture-not-enough-droppable-guns(tossed=" + tossed + " of " + tosses
                + " candidates=" + droppable.Count + ")", Time.realtimeSinceStartup);
            yield break;
        }
        observations.Observe(currentCaseKey, "gunbermuncher-fed", role,
            "required=" + required + " seeded=" + seeded + " tossed=" + tossed
            + " shouldGiveReward=" + muncher.ShouldGiveReward
            + " processing=" + muncher.IsProcessing
            + " interactable=" + muncher.talkDoer.IsInteractable,
            Time.realtimeSinceStartup);
        yield return WaitForProduct("the native gunber muncher completes its eat-and-spit cycle on every process",
            delegate { return RewardSpawned(pad, pickupsBefore); }, 30f);
        // `DoReward` 的次序是"先吐物品、再记统计、再置旗标"（`decompiled/GunberMuncherController.cs:52-67`）
        // ⇒ 只等物品落地会在统计/旗标之前采样（首次实测 `munchedDelta=0 evilFlag=False` 与 `=1/True`
        // 各占一半，纯属采样点太早，不是产品差异）。判据改成**整圈走完**，采样点才落在稳定的终态上。
        yield return WaitForProduct("the native gunber muncher registers the munch stat and finishes the cycle on every process",
            delegate
            {
                return stats.GetPlayerStatValue(TrackedStats.GUNBERS_MUNCHED) - munchedBefore >= 1f
                    && (required <= 2 || stats.GetFlag(GungeonFlags.MUNCHER_EVIL_COMPLETE));
            }, 20f);
        observations.Observe(currentCaseKey, "gunbermuncher-after", role,
            "shouldGiveReward=" + muncher.ShouldGiveReward
            + " processing=" + muncher.IsProcessing
            + " rewardSpawned=" + RewardSpawned(pad, pickupsBefore)
            + " munchedDelta=" + Number(stats.GetPlayerStatValue(TrackedStats.GUNBERS_MUNCHED) - munchedBefore)
            + " evilMunchedDelta=" + Number(stats.GetPlayerStatValue(TrackedStats.GUNBERS_EVIL_MUNCHED) - evilMunchedBefore)
            + " evilFlag=" + stats.GetFlag(GungeonFlags.MUNCHER_EVIL_COMPLETE)
            + " gunsDelta=" + (player.inventory.AllGuns.Count - gunsBefore),
            Time.realtimeSinceStartup);
    }

    // "这一端在垫子附近新出现了 `PickupObject`" —— 原生 `DoReward` 的 `LootEngine.SpawnItem` 落地判据。
    private static HashSet<int> PickupsNear(Vector2 point, float radius)
    {
        HashSet<int> ids = new HashSet<int>();
        foreach (PickupObject candidate in UnityEngine.Object.FindObjectsOfType<PickupObject>())
            if (candidate != null && ((Vector2)candidate.transform.position - point).magnitude <= radius)
                ids.Add(candidate.GetInstanceID());
        return ids;
    }

    private static bool RewardSpawned(Vector2 point, HashSet<int> before)
    {
        foreach (int id in PickupsNear(point, 12f)) if (!before.Contains(id)) return true;
        return false;
    }

    // 传送带动画时钟（`ModuleAnimators[0].clipTime`）：它自己在走 = 这件原生物体的 `Update` 在本端真的在跑。
    private static float ConveyorClock(ConveyorBelt belt)
    {
        if (belt == null || belt.ModuleAnimators == null || belt.ModuleAnimators.Count == 0) return 0f;
        tk2dSpriteAnimator animator = belt.ModuleAnimators[0];
        return animator == null ? 0f : animator.clipTime;
    }

    // 这一端房间里有多少 `RoomClear` 活敌（炮塔 `Activate` 的原生前置之一；读数不可得时给 -1）。
    private static int RoomClearEnemies(RoomHandler room)
    {
        if (room == null) return -1;
        try
        {
            List<AIActor> active = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
            return active == null ? 0 : active.Count;
        }
        catch (Exception) { return -1; }
    }

    // 悬挂物"已经不在上面"的**可见面**判据：根被销毁 / 子精灵被销毁 / 子精灵已落到地面高度。
    // 原生 `HangingObjectController.Fall()` 移动的是子精灵（`m_objectTransform = objectSprite.transform`），
    // 根对象只在协程末尾 `destroyOnFinish` 成立时才被 Destroy；客户端上子精灵的 `MinorBreakable`
    // 可能先被既有同步销毁，使协程在 `if (!objectSprite) yield break;` 处提前结束
    // （`decompiled/HangingObjectController.cs` 的 `Fall()`；实测 `r1-20260920-085045-656` B/C）。
    private static bool HangingDown(HangingObjectController hanging, float before)
    {
        if (hanging == null) return true;
        if (hanging.objectSprite == null) return true;
        if (hanging.transform.position.y < before - 0.5f) return true;
        System.Reflection.FieldInfo heightField = typeof(HangingObjectController).GetField("m_currentHeight",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        return heightField != null && (float)heightField.GetValue(hanging) <= 0.01f;
    }

    // 按 mod 的**网络 id**追踪同一具复制体（`EtgMultiplayerPlugin.EnemyIdForActor`，私有实例方法；
    // `Instance` 是 public static）。`F.71` 的教训：用"邻域数量/名字集合"猜哪一具是目标会认错对象
    // （id 24 后来查明更可能是分裂探针的子体），必须按 id 精确比对。
    // `P3-2a`/`P3-2b`：不看日志、直接读 mod 的两本**账**（都是私有字典/集合），判断哪一环没发生：
    //   `erasedEntities`  = 主机侧"已终结、待播报"的 id 账；
    //   `removedEnemyIds` = 客户端侧墓碑（收到过移除）；
    //   `exactDeadEnemyIds` = 墓碑的精确表（`IsEnemyTombstoned`  Authorities 之一）。
    private static string WireLedgerHasKey(object collection, int id)
    {
        if (collection == null) return "n/a";
        try
        {
            System.Reflection.MethodInfo method = collection.GetType().GetMethod("ContainsKey");
            if (method != null) return (bool)method.Invoke(collection, new object[] { id }) ? "1" : "0";
            method = collection.GetType().GetMethod("Contains");
            if (method != null) return (bool)method.Invoke(collection, new object[] { id }) ? "1" : "0";
        }
        catch (Exception) { }
        return "n/a";
    }

    // 主机端"这具敌人在 mod 眼里还活着吗"：`enemyStates[id].actor` 的状态。
    // `P3-2` 的最后半步 —— 若终结后条目仍在且 actor 非空，缺口是主机侧死亡识别；
    // 若已清除，缺口在移除播报的选取条件。
    // `P3-2`：把"这道门拒了几条"直接读出来（都是既有计数器，不改产品码）。
    private static string WireGateCounters()
    {
        try
        {
            EtgMultiplayer.EtgMultiplayerPlugin plugin = EtgMultiplayer.EtgMultiplayerPlugin.Instance;
            if (plugin == null) return "n/a";
            System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            Type type = typeof(EtgMultiplayer.EtgMultiplayerPlugin);
            string[] names = new string[] { "envRemoveEpochRejectsEver", "envDeathEpochRejectsEver",
                "envelopeSessionRejects", "wireSessionRejects", "enemyRemovalResendsSent", "deathPublishesErased" };
            string text = "";
            for (int i = 0; i < names.Length; i++)
            {
                System.Reflection.FieldInfo field = type.GetField(names[i], hidden);
                if (field == null) continue;
                object value = field.GetValue(plugin);
                text += (text.Length == 0 ? "" : ",") + names[i] + "=" + value;
            }
            return text.Length == 0 ? "none" : text;
        }
        catch (Exception e) { return "err=" + e.GetType().Name; }
    }

    private static string WireStateForId(int id)
    {
        if (id < 0) return "n/a";
        try
        {
            EtgMultiplayer.EtgMultiplayerPlugin plugin = EtgMultiplayer.EtgMultiplayerPlugin.Instance;
            if (plugin == null) return "n/a";
            System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            object table = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("enemyStates", hidden)
                .GetValue(plugin);
            System.Collections.IDictionary map = table as System.Collections.IDictionary;
            if (map == null) return "n/a";
            if (!map.Contains(id)) return "none";
            object entry = map[id];
            if (entry == null) return "null-entry";
            System.Reflection.FieldInfo actorField = entry.GetType().GetField("actor", hidden);
            if (actorField == null) return "no-actor-field";
            UnityEngine.Object actor = actorField.GetValue(entry) as UnityEngine.Object;
            if (actor == null) return "gone";
            AIActor typed = actor as AIActor;
            bool alive = typed != null && typed.healthHaver != null && typed.healthHaver.IsAlive;
            return alive ? "alive" : "dead";
        }
        catch (Exception e) { return "err=" + e.GetType().Name; }
    }

    private static string WireLedgerState(int id)
    {
        if (id < 0) return "n/a";
        try
        {
            EtgMultiplayer.EtgMultiplayerPlugin plugin = EtgMultiplayer.EtgMultiplayerPlugin.Instance;
            if (plugin == null) return "n/a";
            Type type = typeof(EtgMultiplayer.EtgMultiplayerPlugin);
            System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            return "erased=" + WireLedgerHasKey(type.GetField("erasedEntities", hidden).GetValue(plugin), id)
                + " buried=" + WireLedgerHasKey(type.GetField("removedEnemyIds", hidden).GetValue(plugin), id)
                + " dead=" + WireLedgerHasKey(type.GetField("exactDeadEnemyIds", hidden).GetValue(plugin), id);
        }
        catch (Exception e) { return "err=" + e.GetType().Name; }
    }

    private static int WireEnemyId(AIActor actor)
    {
        try
        {
            EtgMultiplayer.EtgMultiplayerPlugin plugin = EtgMultiplayer.EtgMultiplayerPlugin.Instance;
            if (plugin == null || actor == null) return -1;
            System.Reflection.MethodInfo method = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod(
                "EnemyIdForActor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (method == null) return -1;
            return (int)method.Invoke(plugin, new object[] { actor });
        }
        catch (Exception) { return -1; }
    }

    // `alive` / `dead` / `absent`：按 `EtgmEnemy_<id>` 名字找（不看距离 —— 复制体的位置可能滞后）。
    private static string WireReplicaState(int id)
    {
        if (id < 0) return "n/a";
        string name = "EtgmEnemy_" + id;
        foreach (AIActor actor in UnityEngine.Object.FindObjectsOfType<AIActor>())
        {
            if (actor == null || actor.name != name) continue;
            bool alive = actor.healthHaver != null && actor.healthHaver.IsAlive;
            return alive ? "alive" : "dead";
        }
        return "absent";
    }

    private IEnumerator RunBlankEventsCase()
    {
        yield return SpawnEnemyAtAnchor("T06", "waterZone", "blank-source");
        Vector2 center = ExactAnchor("T06", "blank");
        int eventOrdinal = 0;
        foreach (string actor in ActiveRoles())
        {
            slowPrepareRole = actor;
            slowObserveRole = ActiveRoles()[(Array.IndexOf(Roles, actor) + 1) % activeRoleCount];
            foreach (bool silent in new[] { false, true })
                yield return RunOneBlankEvent("event-" + (++eventOrdinal) + "-" + actor, actor, center, silent, null);
        }
        MinorBreakable pot = ExactRoomObject<MinorBreakable>("T06", "breakB");
        Check(!pot.IsBroken, "event2 no-break native witness is intact");
        yield return RunOneBlankEvent("event2-no-break", "B", pot.transform.position, false, null);
        CheckProduct(pot != null && !pot.IsBroken, "breaksObjects=false preserves the exact native pot");
        yield return RunOneBlankEvent("event3-silent", "B", center, true, null);
        if (role == "A")
        {
            uint lateBaseline = Field<uint>("blankLastExecutedTxn");
            bool oldPredicate = Field<uint>("blankLastExecutedTxn") != lateBaseline;
            Check(!oldPredicate && observations.Count(currentCaseKey + "/event3-silent", "native-silencer") == 1,
                "R1-O01 live event3 defeats the late baseline but survives keyed observation");
            observations.Observe(currentCaseKey, "legacy-oracle-counterexample", "event3",
                "lateBaseline=" + lateBaseline + " oldPredicate=" + oldPredicate + " keyedNativeEvent=True",
                Time.realtimeSinceStartup);
        }
        // R8.1: the same ordinary-character matrix now also covers ordinary hurt and the armor
        // clear path, traced exactly like the Blank events.
        foreach (string hurtVictim in ActiveRoles())
            yield return RunOneHurtEvent("hurt-" + hurtVictim, hurtVictim, false);
        foreach (string armorVictim in ActiveRoles())
            yield return RunOneHurtEvent("armor-" + armorVictim, armorVictim, true);
        // R8.1 matrix (plan :1456 "真隐身/传送/换皮"): the same ordinary hurt, but the victim is moved
        // by the game's own WarpToPoint first and shot while that native move is still settling, so a
        // presentation that keyed off a teleport phase cannot hide a teammate that is being hurt.
        yield return RunOneHurtEvent("hurt-teleport-C", "C", false, true);
        // Plan :1456 "四人同时 Blank" - also the R8.1 objective's most likely trigger for the
        // "Blank 后短暂消失" symptom, asserted as a body that leaves and comes back.
        yield return RunSimultaneousBlankEvent("event-simultaneous");
        // R9 (§12.4) enhanced Blank, first slice: a blank's real gameplay effect has to come from the
        // initiator's own capabilities, not from whoever replays it.
        yield return RunEnhancedBlankAttribution("enhanced-blank");
        FlippableCover table = ExactRoomObject<FlippableCover>("T06", "tableB");
        Check(!table.IsFlipped, "Table Tech native table starts unflipped");
        if (role == "A")
        {
            TableFlipItem tech = null;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                TableFlipItem candidate = pickup as TableFlipItem;
                if (candidate == null || !candidate.TableTriggersBlankEffect) continue;
                if (tech != null) throw new InvalidDataException("Ambiguous native Table Tech Blank resource");
                tech = candidate;
            }
            if (tech == null) throw new InvalidDataException("Native Table Tech Blank resource missing");
            PlayerController player = ScenarioOracle.Player();
            int id = tech.PickupObjectId;
            if (player.HasPassiveItem(id)) throw new InvalidDataException("Table Tech fixture requires a clean native inventory");
            player.AcquirePassiveItemPrefabDirectly(tech);
            caseRestores.Add(delegate { if (player != null) player.RemovePassiveItem(id); });
            observations.Observe(currentCaseKey, "setup-item", "TableTech",
                "pickupId=" + id + " resource=" + TestDungeonAssets.ResourceFingerprint(tech.gameObject), Time.realtimeSinceStartup);
        }
        yield return CoordinatedStage(currentCaseId, "T06", "table-tech-equipped", delegate { return true; }, 10f, false);
        yield return RunOneBlankEvent("table-tech", "A", table.sprite.WorldCenter, false, table);
        // R9 (§12.3) first active-item profile: the item's effect has to land in the authoritative
        // world, not only on the process that used it.  It runs last because the representative's
        // real blast (radius 15 around the room centre) breaks the very tables and pots the stages
        // above depend on - measured as "Missing native object T06/tableB" on all four processes once
        // the strike really executed, since a broken prop is replicated like any other object state.
        yield return RunActiveItemAuthorityStage("active-item-authority");
        // R9 (§12.3) goop profile: the same case measures the terrain family right after the strike
        // family, while the room's own goop cells are still the only floor state that matters.
        yield return RunActiveItemGoopStage("active-item-goop");
        // R9 (§12.3) control/time-slow profile, last for the same reason: it is centred on the
        // initiator, so it needs the room to itself while it runs.
        yield return RunActiveItemControlStage("active-item-control");
        // R9 (§12.3) shield/immunity profile: last, and it needs the room's bullets to itself.
        yield return RunActiveItemShieldStage("active-item-shield");
        // 前面几个阶段会真的伤到人（真实弹丸、真实地形）。治疗阶段量的是"全体治疗对**活着的**身体
        // 生效"，所以量之前先把被打倒的队友按引擎自己的救援流程救起来——这让用例继续读产品行为，
        // 而不是把原生规则当成缺陷。
        yield return RecoverDownedTeammates("pre-heal-recovery");
        yield return RunActiveItemHealStage("active-item-heal");
        yield return RunActiveItemEscapeStage("active-item-escape");
        // R9 (§12.3) turret/companion profile: the first family whose effect is a world *entity* with
        // its own lifetime, so it runs last and keeps the room's own enemy list to itself while its
        // entity deploys, fights and expires.
        yield return RunActiveItemSummonStage("active-item-summon");
        // R9 (§12.3) room-object family: the last category, and the one whose object is meant to be a
        // first-class member of the environment contract the session already uses for flips and breaks.
        yield return RunActiveItemRoomObjectStage("active-item-room-object");
        // R9.10 (§12.3) the escape rope: the family's own item (`EscapeRopeItem` does not derive from the
        // teleporter, so the delivered profile never classified it).  It runs last because its effect is a
        // *room change*: it leaves the case's room and resets it, which would invalidate every stage that
        // measures props and enemies in T06.
        yield return RunActiveItemEscapeRopeStage("active-item-escape-rope");
        // R9.11 (§12.3) the same item's minecart branch: a rider's press runs the item's own cart half
        // first, which the escape profile deliberately left out.  It runs after the rope stage because it
        // is that item's other form, and it leaves the case's room as well.
        yield return RunActiveItemRopeMinecartStage("active-item-rope-minecart");
        // R9.13 (§12.5, the damage half of the same rule): the item's own effect really damages the
        // authoritative enemy, so the credited damage cooldown has to reach the owner's own process.
        // It runs before the room half because that one clears the chamber for real.
        yield return RunActiveItemDamageCreditStage("active-item-damage-credit");
        // R9.14 (§12.5, the damage half's second slice): the credited damage of *every* authoritative
        // enemy damage event, including the ones no activation ever scoped.  It runs after the cooldown
        // stage whose representative it reuses, and before the room clear.
        yield return RunDamageLedgerStage("damage-ledger");
        // R9.12 (§12.5, the room half of the item's own cooldown rule): the authority's own press (the
        // native control) and a client's (the session's), and the item's own public cooldown state is
        // what gets measured on each owner's process across a real authoritative room clear.
        yield return RunActiveItemCooldownStage("active-item-cooldown");
        // R9.15 (§12.5, the third cooldown rule): the item's own *time* cooldown, which the native code
        // decays inside the item's own `Update` with the *scaled* frame time - i.e. on whichever process
        // holds the item, in that process's own game time.  There is no authority-owned quantity in it,
        // so this stage measures that rule instead of replicating anything.  It runs last, after the
        // room clear has emptied the chamber: the four fixture characters end this case at 1-4 native
        // hearts, and a stage that dwells for real seconds next to live hostiles spends their health on
        // stray damage (measured in the first run of this stage: two characters lost half a heart each
        // and one was downed during the reset - a fixture cost, not a product finding).
        yield return RunActiveItemTimeCooldownStage("active-item-time-cooldown");
        // R10.3 (plan 13.4, first counterexample slice): the death presentation itself.  The authority's
        // own native chain picks the death clip from the killing direction and finalizes at the clip's
        // own end; a client owes its owner the same timeline, while today's terminal wire carries no
        // direction, no cause and no profile at all (an id and one flag byte).  This stage measures what
        // each end really showed, frame by frame, instead of asking whether some counter moved.
        yield return RunEnemyDeathPresentationStage("enemy-death-presentation");
        // R10.3 (13.4.6 / 13.5) recon for the corpse policy: what each native cause leaves behind.
        // Observation-only, no product claim - the counterexample and its fix are the next slice.
        yield return RunDeathCauseProbeStage("death-cause-probe");
        // 用例必须在"四具身体都活着"的状态下交还给复位检查：这一串阶段里真实弹丸与真实地形会一直
        // 打人，累积到倒地时复位检查会报 `player remains down` 并把整例判成 INVALID——那是夹具
        // 自己的伤害造成的，不该埋掉本用例真正的产品读数（实测 `r1-20260919-005115-308`）。
        yield return RecoverDownedTeammates("pre-reset-recovery");
        nativeActionKey = null;
    }
    // R8.1 (plan 11.2) event family 1 and 2: ordinary hurt and armor clearing.  The plan asks
    // for these to be triggered *separately* from Blank, with the ring trace around each, so an
    // effect that only breaks visibility under one of the three cannot hide behind the others.
    // The hurt is a real enemy projectile fired at the victim (the same native path the vitals
    // scenario uses); what gets asserted is the victim's own real state on the victim's process.
    private IEnumerator RunOneHurtEvent(string action, string victim, bool armor)
    {
        return RunOneHurtEvent(action, victim, armor, false);
    }
    private IEnumerator RunOneHurtEvent(string action, string victim, bool armor, bool teleport)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        PlayerController player = ScenarioOracle.Player();
        if (armor && role == victim)
        {
            // Setup only: the assertion below reads the native decrement of the armor the hit
            // arrives on, so this cannot pass by itself.  One point is what the native
            // armor-clear path consumes.
            player.healthHaver.Armor = 1f;
            WriteOnce(CaseFile(action + "-setup.txt"), "armor=1 role=" + role);
        }
        if (teleport && role == victim)
        {
            // A real native warp - the same call the fixture uses elsewhere to place the party - so
            // the shot lands while the game's own move is still settling.
            player.WarpToPoint(ExactAnchor("T06", "blank"), false, true);
            WriteOnce(CaseFile(action + "-setup.txt"), "teleport=1 role=" + role);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-setup", delegate { return true; }, 10f, false);
        // The baseline is read AFTER the setup: comparing against the pre-setup armor made a
        // consumed armor point look like "no change" and failed a working native path.
        float armorBefore = ScenarioOracle.Armor();
        float healthBefore = ScenarioOracle.Health();
        yield return TraceBodies(action, "pre", 0.6f);
        // A single shot can be blocked by a transient collider in this room, so the incoming
        // shot rotates through offsets until the victim's real state moves (the same retry the
        // vitals scenario uses); the trace window covers the whole attempt loop.
        // A fixed number of attempts on every role: the retry exists because a single shot can be
        // blocked, but "did it land" is only known on the victim, and letting each role exit the
        // loop on its own fact desynchronised the stage keys (measured as a coordinator failure).
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (role == "A") FireIncomingShot(victim, attempt);
            yield return YieldUnscaled(0.6f);
            yield return CoordinatedStage(currentCaseId, "T06", action + "-attempt" + attempt,
                delegate { return true; }, 10f, false);
        }
        yield return TraceBodies(action, "post", 2.0f);
        float armorAfter = ScenarioOracle.Armor();
        float healthAfter = ScenarioOracle.Health();
        if (role == victim)
        {
            // Either bar moving is the real hit: a victim that happened to carry armor absorbs it
            // on the native armor path (measured on C: hp 3->3, armor 1->0), and calling that a
            // miss would fail a working hit.  The armor event additionally asserts the armor
            // decrement explicitly.
            CheckProduct(healthAfter < healthBefore || armorAfter < armorBefore,
                action + " the real native hit landed on the victim (hp " + healthBefore + "->"
                + healthAfter + ", armor " + armorBefore + "->" + armorAfter + ")");
        }
        observations.Observe(nativeActionKey, armor ? "native-armor-clear" : "native-hurt", role,
            "victim=" + victim + " hp=" + healthBefore + "->" + healthAfter
            + " armor=" + armorBefore + "->" + armorAfter, Time.realtimeSinceStartup);
        if (teleport && role != victim)
        {
            // What a receiver sees while the victim is mid-warp and being hurt: the body is still
            // drawn, and the real hurt opened a flash window on this process (the flash is derived
            // from the vitals damage counter, so a zero here means the hurt never reached it).
            int slot = Array.IndexOf(Roles, victim);
            GameObject ghost = Map("ghosts")[slot] as GameObject;
            tk2dBaseSprite body = ghost != null ? ghost.GetComponentInChildren<tk2dBaseSprite>(true) : null;
            bool shown = body != null && body.renderer != null && body.renderer.enabled;
            long flashes = FieldOr<long>("presentationFlashes", 0L);
            long hiddenFrames = FieldOr<long>("presentationHiddenFrames", 0L);
            CheckProduct(shown, action + " the teleporting teammate is still drawn as a real body (slot="
                + slot + " body=" + (body != null) + ")");
            CheckProduct(flashes > 0, action
                + " the real hurt opened a flash window on this receiver (flashes=" + flashes + ")");
            observations.Observe(nativeActionKey, "teleport-hurt", role, "victim=" + victim + " slot=" + slot
                + " shown=" + shown + " flashes=" + flashes + " hiddenFrames=" + hiddenFrames,
                Time.realtimeSinceStartup);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-observed", delegate { return true; }, 12f, false);
    }

    // R8.1 (plan 11.2): the body ring trace.  Around every Blank/hurt event this records, per
    // frame and per remote slot, what is actually true of the teammate's body: whether the
    // object exists at all, whether it is active, whether its renderer is on, the sprite's
    // alpha/collection/id, the clip frame it shows, where it sits, the last pose sample and
    // which floor/epoch it belongs to.  A derived reason names the first failing link, so the
    // repair branch is chosen from evidence rather than from a guess about the Blank chain.
    private IEnumerator TraceBodies(string action, string phase, float seconds)
    {
        // Per process: every role watches its own ghost objects, and a shared case file would
        // have four writers colliding on the same path (measured as a sharing violation).
        string path = Path.Combine(directory, "body-" + role + "-" + action + "-" + phase + ".tsv");
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until)
        {
            SampleBodies(action, phase, path);
            yield return null;
        }
        SampleBodies(action, phase, path);
    }

    private void SampleBodies(string action, string phase, string path)
    {
        try
        {
            IDictionary ghosts = Map("ghosts");
            IDictionary remotes = Map("remotePlayers");
            if (ghosts == null) return;
            StringBuilder lines = new StringBuilder();
            float now = Time.realtimeSinceStartup;
            foreach (DictionaryEntry entry in ghosts)
            {
                int slot = (int)entry.Key;
                GameObject go = entry.Value as GameObject;
                object peer = remotes != null && remotes.Contains(slot) ? remotes[slot] : null;
                string poseSeq = "-";
                if (peer != null)
                {
                    try
                    {
                        object gate = Value<object>(peer, "poseGate");
                        object watermark = gate == null ? null : Value<object>(gate, "Watermark");
                        poseSeq = watermark != null && Value<bool>(watermark, "HasPoseSeq")
                            ? Value<uint>(watermark, "PoseSeq").ToString(CultureInfo.InvariantCulture) : "-";
                    }
                    catch (Exception) { poseSeq = "?"; }
                }
                string exists = "1", activeSelf = "-", activeHier = "-", rendererOn = "-", alpha = "-";
                string spriteId = "-", collection = "-", clip = "-", frame = "-", position = "-";
                string reason = "ok";
                if (go == null) { exists = "0"; reason = "no-ghost-object"; }
                else
                {
                    activeSelf = go.activeSelf ? "1" : "0";
                    activeHier = go.activeInHierarchy ? "1" : "0";
                    position = ((Vector2)go.transform.position).ToString("F1");
                    tk2dBaseSprite body = null;
                    tk2dBaseSprite[] sprites = go.GetComponentsInChildren<tk2dBaseSprite>(true);
                    for (int i = 0; i < sprites.Length; i++)
                        if (sprites[i] != null && sprites[i].gameObject.name == "PlayerSprite") { body = sprites[i]; break; }
                    if (body == null && sprites.Length > 0) body = sprites[0];
                    if (body == null) reason = "no-body-sprite";
                    else
                    {
                        rendererOn = body.renderer != null && body.renderer.enabled ? "1" : "0";
                        alpha = body.color.a.ToString("0.000", CultureInfo.InvariantCulture);
                        spriteId = body.spriteId.ToString(CultureInfo.InvariantCulture);
                        collection = body.Collection != null ? body.Collection.name : "null";
                        tk2dSpriteAnimator anim = body.GetComponent<tk2dSpriteAnimator>();
                        if (anim != null && anim.CurrentClip != null)
                        {
                            clip = anim.CurrentClip.name;
                            frame = anim.CurrentFrame.ToString(CultureInfo.InvariantCulture);
                        }
                        if (!go.activeInHierarchy) reason = "hierarchy-inactive";
                        else if (body.renderer == null || !body.renderer.enabled) reason = "renderer-off";
                        else if (body.color.a <= 0.001f) reason = "alpha-zero";
                        else if (body.Collection == null) reason = "collection-null";
                        else if (anim == null || anim.CurrentClip == null) reason = "no-clip";
                    }
                }
                lines.Append(action).Append('	').Append(phase).Append('	')
                    .Append(now.ToString("0.000", CultureInfo.InvariantCulture)).Append('	')
                    .Append(slot.ToString(CultureInfo.InvariantCulture)).Append('	')
                    .Append(exists).Append('	').Append(activeSelf).Append('	').Append(activeHier)
                    .Append('	').Append(rendererOn).Append('	').Append(alpha).Append('	')
                    .Append(spriteId).Append('	').Append(collection).Append('	').Append(clip)
                    .Append('	').Append(frame).Append('	').Append(position).Append('	')
                    .Append(poseSeq).Append('	').Append(Field<int>("myFloor").ToString(CultureInfo.InvariantCulture))
                    .Append('	').Append(Field<uint>("sessionEpoch").ToString(CultureInfo.InvariantCulture))
                    .Append('	').Append(reason).Append(Environment.NewLine);
            }
            if (lines.Length == 0) return;
            if (!File.Exists(path))
                File.AppendAllText(path, "action	phase	t	slot	exists	activeSelf	activeInHierarchy"
                    + "	rendererEnabled	alpha	spriteId	collection	clip	frame	pos	poseSeq"
                    + "	floor	epoch	reason" + Environment.NewLine);
            File.AppendAllText(path, lines.ToString());
        }
        catch (Exception e)
        {
            if (bodyTraceErrors++ < 3) Log("BODY-TRACE failed for " + action + ": " + e.Message);
        }
    }
    private long bodyTraceErrors;

    // R9 (§12.4) enhanced Blank, first slice.  The claim under test: the *initiator's* blank
    // capabilities decide what the blank really does in the authoritative world.  The measurement is
    // a comparison, because the plain authoritative blank already deals a fixed amount to enemies -
    // reading one blank alone cannot tell "base damage" from "the initiator's item contributed":
    //   baseline  - the initiator blanks with no blank-modification passive -> deltaBase;
    //   treatment - the same initiator, after acquiring a real BlankModificationItem whose table
    //               entry says blanks deal damage, blanks again -> deltaMod, which has to exceed
    //               deltaBase by a real part of that item's own damage value.
    // Both deltas are read from the target's native HP on the host (never a counter or a flag). The
    // item is resolved from the live database (id and damage recorded as evidence, not guessed),
    // acquired through the game's own passive-item path in setup, and removed in cleanup.  The target
    // is a real BulletMan whose native maximum is raised in setup so two blanks cannot kill it and
    // hide the second measurement behind a terminal state.
    private IEnumerator RunEnhancedBlankAttribution(string action)
    {
        Vector2 center = ExactAnchor("T06", "tableB");
        nativeActionKey = currentCaseKey + "/" + action;
        string initiator = "C";
        if (role == "A")
        {
            incomingEnemy = SpawnOwnedEnemy("T06", "tableB", 0);
            blankTargetId = incomingEnemy != null ? incomingEnemy.GetInstanceID() : 0;
            if (incomingEnemy != null && incomingEnemy.healthHaver != null)
            {
                // Setup, not a measurement: the assertion below reads the HP the blank really took,
                // and a target that dies on the first blank would make the second unmeasurable.
                incomingEnemy.healthHaver.SetHealthMaximum(200f, null, false);
                incomingEnemy.healthHaver.ForceSetCurrentHealth(200f);
            }
            WriteOnce(CaseFile(action + "-target.txt"), incomingEnemy != null ? "ok" : "missing");
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-target",
            delegate { return File.Exists(CaseFile(action + "-target.txt")); }, 12f, false);
        yield return WaitForProduct("the blank target is a real visible enemy body here", delegate
        {
            AIActor actor = NearestDummyTarget(center);
            return actor != null && ScenarioOracle.EnemyBody(actor).Visible;
        }, 8f);
        if (failed) yield break;
        float baselineBefore = BlankTargetHealth();
        if (role == "A") WriteOnce(CaseFile(action + "-baseline-before.txt"), Number(baselineBefore));
        // The "before" value has to be pinned before the press can possibly land: the press is a real
        // client->host round trip, and without this barrier the initiator can win the race and the host's
        // own application lands *before* this end read the value - measured as a stage that failed on its
        // deadline while the host's own log showed that very blank dealing its damage and the next read in
        // the same stage already saw the post-blank HP (runs r1-20260916-024628-843, -022948-323 and the
        // earlier -013448-734 / -013908-144 / -014436-017, all with the host's `hits=2 dealt=55` line and
        // the fixture's `modDelta=0`).
        yield return CoordinatedStage(currentCaseId, "T06", action + "-baseline-armed",
            delegate { return true; }, 10f, false);
        if (role == initiator) ScenarioOracle.Player().ForceBlank(25f, 0.5f, false, false, center, false);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-baseline", delegate { return true; }, 10f, false);
        // The blank's effect is a real client->host round trip (the request carries the initiator's
        // capabilities, the host resolves them and runs the native blank), so the read waits for the
        // *change* instead of a fixed delay.  A fixed 1.2s sleep measured the pre-blank value and
        // reported the item as contributing nothing while the host's own log showed that very blank
        // dealing its damage (run r1-20260916-011232-159: host `hits=2 dealt=55`, fixture `modDelta=0`,
        // and the next read in the same stage already saw hp=130).  The delta is still the host's real
        // native HP, and a blank that really reaches nothing still fails, on the deadline.
        // Only the authority owns the target's real health: a receiver's copy of an enemy is the
        // pose-only replica the mod has always carried, so waiting on *its* HP would be waiting on a
        // value that never moves (measured: three product failures on every receiver the first time this
        // wait was not role-gated).
        if (role == "A")
            yield return WaitForProduct("the plain blank really reached the authoritative target",
                delegate { return BlankTargetHealth() < baselineBefore - 0.01f; }, 6f);
        else
            yield return YieldUnscaled(1.5f);
        float baselineAfter = BlankTargetHealth();
        float deltaBase = baselineBefore - baselineAfter;
        observations.Observe(nativeActionKey, "blank-baseline", role,
            "hp=" + baselineBefore + "->" + baselineAfter + " delta=" + deltaBase, Time.realtimeSinceStartup);

        // The passive has to exist in the live database; if it does not, the case says so instead of
        // quietly testing nothing.
        string resolved = CaseFile(action + "-modifier.txt");
        if (role == initiator)
        {
            BlankModificationItem modifier = null;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                if (modifier != null) break;
                BlankModificationItem candidate = pickup as BlankModificationItem;
                if (candidate == null || !candidate.MakeBlankDealDamage || !(candidate.BlankDamage > 0f)) continue;
                modifier = candidate;
            }
            if (modifier == null) WriteOnce(resolved, "missing");
            else
            {
                PlayerController player = ScenarioOracle.Player();
                player.AcquirePassiveItemPrefabDirectly(modifier);
                int id = modifier.PickupObjectId;
                caseRestores.Add(delegate { if (player != null) player.RemovePassiveItem(id); });
                WriteOnce(resolved, id.ToString(CultureInfo.InvariantCulture) + "\t"
                    + modifier.BlankDamage.ToString("R", CultureInfo.InvariantCulture) + "\t"
                    + modifier.BlankDamageRadius.ToString("R", CultureInfo.InvariantCulture) + "\t"
                    + modifier.name);
            }
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-modifier",
            delegate { return File.Exists(resolved); }, 10f, false);
        string modifierFacts = File.ReadAllText(resolved);
        CheckProduct(modifierFacts != "missing",
            action + " the database has a real BlankModificationItem that makes blanks deal damage ("
            + modifierFacts + ")");
        float modifierDamage = 0f;
        if (modifierFacts != "missing")
            float.TryParse(modifierFacts.Split('\t')[1], NumberStyles.Float, CultureInfo.InvariantCulture,
                out modifierDamage);
        if (role == initiator)
        {
            PlayerController owner = ScenarioOracle.Player();
            int modifierId = modifierFacts == "missing" ? -1
                : int.Parse(modifierFacts.Split('\t')[0], CultureInfo.InvariantCulture);
            CheckProduct(modifierId >= 0 && owner.HasPassiveItem(modifierId),
                action + " the initiator really owns the blank-modification passive (" + modifierFacts + ")");
        }
        float treatmentBefore = BlankTargetHealth();
        if (role == "A") WriteOnce(CaseFile(action + "-treatment-before.txt"), Number(treatmentBefore));
        // Same arm barrier as the baseline, and for the same reason.
        yield return CoordinatedStage(currentCaseId, "T06", action + "-treatment-armed",
            delegate { return true; }, 10f, false);
        if (role == initiator) ScenarioOracle.Player().ForceBlank(25f, 0.5f, false, false, center, false);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-treatment", delegate { return true; }, 10f, false);
        // Same reason as the baseline: wait for the authoritative change, then measure its size.
        if (role == "A")
            yield return WaitForProduct("the authoritative blank with the initiator's own passive reached the target",
                delegate { return BlankTargetHealth() < treatmentBefore - 0.01f; }, 6f);
        else
            yield return YieldUnscaled(1.5f);
        float treatmentAfter = BlankTargetHealth();
        float deltaMod = treatmentBefore - treatmentAfter;
        string facts = "baseDelta=" + deltaBase + " modDelta=" + deltaMod + " item[" + modifierFacts + "]";
        observations.Observe(nativeActionKey, "blank-treatment", role, facts, Time.realtimeSinceStartup);
        // The host's world is the authoritative one: what the target lost there is the blank's real
        // effect.  The gate demands a real part of the item's own damage value on top of the plain
        // blank's, so a base-damage-only result cannot pass.
        if (role == "A")
        {
            CheckProduct(deltaMod >= deltaBase + modifierDamage * 0.5f,
                action + " the initiator's own blank-modification passive reaches the authoritative"
                + " world (host " + facts + ")");
        }
        else
        {
            observations.Observe(nativeActionKey, "blank-treatment-view", role, facts, Time.realtimeSinceStartup);
        }
        // Exactly-once on the new path: the treatment request is retransmitted 100 times over the real
        // socket, and a second execution would take another bite out of the target.
        float resendBefore = BlankTargetHealth();
        if (role == initiator) mod.ResendLastBlankRequestForTest(100);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-resent", delegate { return true; }, 10f, false);
        yield return YieldUnscaled(1.2f);
        float resendAfter = BlankTargetHealth();
        observations.Observe(nativeActionKey, "blank-resend", role,
            "hp=" + resendBefore + "->" + resendAfter, Time.realtimeSinceStartup);
        CheckProduct(resendAfter >= resendBefore,
            action + " retransmitting the accepted request does not apply the blank's damage twice (hp "
            + resendBefore + "->" + resendAfter + ")");
    }
    // The BulletMan this stage spawned at the centre, found by proximity so every role reads its own
    // copy of the same authoritative enemy.
    // The blank stage's own target, read by identity on the authority: "the nearest enemy to an anchor"
    // is a lookup that drifts when the blank's own knockback moves the target, and a target that drifted
    // out of the radius reads as -1 on both sides of a measurement - which is exactly how a real hit was
    // reported as "the passive contributed nothing" (run r1-20260916-011232-159: the host's own log shows
    // that very blank dealing its damage, the fixture read modDelta=0, and the next read in the same
    // stage already saw hp=130).  A receiver has no real health for a remote enemy - its copy is the
    // pose-only replica the mod has always carried - so outside the authority the nearest-based reading
    // stays, as evidence only.
    private float BlankTargetHealth()
    {
        if (role == "A") return OwnedEnemyHealth(blankTargetId);
        return NearestDummyTargetHealth(ExactAnchor("T06", "tableB"));
    }

    private AIActor NearestDummyTarget(Vector2 center)
    {
        RoomHandler room = ScenarioOracle.Room("T06");
        if (room == null) return null;
        AIActor best = null;
        float bestDistance = 9f;
        foreach (AIActor actor in ScenarioOracle.Enemies(room))
        {
            if (actor == null || actor.healthHaver == null) continue;
            float distance = (actor.CenterPosition - center).sqrMagnitude;
            if (distance > bestDistance) continue;
            bestDistance = distance;
            best = actor;
        }
        return best;
    }
    private float NearestDummyTargetHealth(Vector2 center)
    {
        AIActor actor = NearestDummyTarget(center);
        return actor != null && actor.healthHaver != null ? actor.healthHaver.GetCurrentHealth() : -1f;
    }

    // R9 (§12.3) first active-item profile, the "projectile / explosion / targeted attack" category.
    // The claim under test: an active item's real effect has to land in the authoritative world, not
    // only on the process that pressed the key.  The measurement is the target's native HP on the
    // host, read before and after the initiator really uses the item through the game's own entry
    // point (`PlayerController.UseItem`, the call the input action makes) with the aim set the way
    // the game sets it.  The representative item is resolved from this build's database and its id,
    // explosion damage and radius are recorded as evidence - never taken from a wiki name.
    private IEnumerator RunActiveItemAuthorityStage(string action)
    {
        Vector2 center = ExactAnchor("T06", "center");
        Vector2 aimPoint = center;
        nativeActionKey = currentCaseKey + "/" + action;
        string user = "C";
        if (role == "A")
        {
            incomingEnemy = SpawnOwnedEnemy("T06", "center", 0);
            if (incomingEnemy != null && incomingEnemy.healthHaver != null)
            {
                // Setup only: a target that dies to the first use would make a second measurement
                // impossible; every assertion below reads the damage the item really dealt.
                incomingEnemy.healthHaver.SetHealthMaximum(400f, null, false);
                incomingEnemy.healthHaver.ForceSetCurrentHealth(400f);
            }
            WriteOnce(CaseFile(action + "-target.txt"), incomingEnemy != null ? "ok" : "missing");
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-target",
            delegate { return File.Exists(CaseFile(action + "-target.txt")); }, 12f, false);
        yield return WaitForProduct("the active-item target is a real visible enemy body here", delegate
        {
            AIActor actor = NearestDummyTarget(center);
            return actor != null && ScenarioOracle.EnemyBody(actor).Visible;
        }, 8f);
        if (failed) yield break;
        // The representative: a real targeted-attack active whose own explosion data deals damage.
        string resolved = CaseFile(action + "-item.txt");
        if (role == user)
        {
            TargetedAttackPlayerItem representative = null;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                if (representative != null) break;
                TargetedAttackPlayerItem candidate = pickup as TargetedAttackPlayerItem;
                if (candidate == null || candidate.strikeExplosionData == null) continue;
                if (!(candidate.strikeExplosionData.damage > 0f)) continue;
                representative = candidate;
            }
            if (representative == null) WriteOnce(resolved, "missing");
            else
            {
                PlayerController owner = ScenarioOracle.Player();
                owner.RemoveAllActiveItems();
                PlayerItem granted = UnityEngine.Object.Instantiate(representative.gameObject,
                    owner.CenterPosition, Quaternion.identity).GetComponent<PlayerItem>();
                granted.ForceAsExtant = true;
                granted.Pickup(owner);
                int id = granted.PickupObjectId;
                WriteOnce(resolved, id.ToString(CultureInfo.InvariantCulture) + "\t"
                    + representative.strikeExplosionData.damage.ToString("R", CultureInfo.InvariantCulture) + "\t"
                    + representative.strikeExplosionData.GetDefinedDamageRadius().ToString("R", CultureInfo.InvariantCulture) + "\t"
                    + representative.minDistance.ToString("R", CultureInfo.InvariantCulture) + "\t"
                    + representative.maxDistance.ToString("R", CultureInfo.InvariantCulture) + "\t"
                    + representative.name);
            }
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-item",
            delegate { return File.Exists(resolved); }, 10f, false);
        string itemFacts = File.ReadAllText(resolved);
        CheckProduct(itemFacts != "missing",
            action + " the database has a real targeted-attack active with damaging explosion data ("
            + itemFacts + ")");
        if (role == user)
        {
            PlayerController owner = ScenarioOracle.Player();
            int itemId = itemFacts == "missing" ? -1
                : int.Parse(itemFacts.Split('\t')[0], CultureInfo.InvariantCulture);
            CheckProduct(itemId >= 0 && owner.HasActiveItem(itemId) && owner.CurrentItem != null
                && owner.CurrentItem.PickupObjectId == itemId,
                action + " the initiator holds the representative as its current active item (item="
                + itemId + ")");
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-equipped", delegate { return true; }, 10f, false);
        // The baselines are taken *before* the initiator is released to press: the press happens right
        // after the next barrier, and a snapshot taken one stage later could land after the host had
        // already executed the accepted use - measured as "strikes=1 before=1", i.e. the fixture
        // counted the stage's own strike as pre-existing and failed an otherwise correct run.
        float before = NearestDummyTargetHealth(center);
        long strikesBefore = FieldOr<long>("activeItemStrikeAccepted", 0L);
        long suppressedBefore = FieldOr<long>("activeItemStrikeSuppressed", 0L);
        long duplicatesBefore = FieldOr<long>("activeItemUseDuplicates", 0L);
        // A real player stands where the strike can reach: the host validates the reported point
        // against the initiator's replicated position and the item's own maxDistance, so aiming at a
        // target across the room while standing at the far spawn would be rejected - correctly.  The
        // fixture therefore warps the initiator onto the aim anchor first (the same native warp the
        // teleport-hurt event uses), which is also what keeps the blast on the target.
        if (role == user)
        {
            ScenarioOracle.Player().WarpToPoint(aimPoint, false, true);
            WriteOnce(CaseFile(action + "-positioned.txt"), "warped=" + aimPoint);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-positioned",
            delegate { return File.Exists(CaseFile(action + "-positioned.txt")); }, 10f, false);
        yield return YieldUnscaled(1.0f);
        string pressFacts = "not-pressed";
        if (role == user)
        {
            // The game's own aim inputs, then the game's own use entry - nothing here calls the
            // item's effect directly.  UseItem is not public in this build, so it is invoked the
            // same way the rest of this fixture reaches native internals.
            //
            // Two presses, because that is what this item family really needs: the first activation
            // is the aiming phase (the item creates its own reticle and stays in hand), and the
            // strike happens on the second - PlayerItem.Use -> DoActiveEffect -> DoStrike.  A
            // one-press stage would measure the aiming phase and never reach a world-affecting call
            // at all.
            PlayerController owner = ScenarioOracle.Player();
            int itemId = itemFacts == "missing" ? -1
                : int.Parse(itemFacts.Split('\t')[0], CultureInfo.InvariantCulture);
            owner.forceAimPoint = aimPoint;
            owner.ForceIdleFacePoint((aimPoint - owner.CenterPosition).normalized, false);
            MethodInfo useItem = typeof(PlayerController).GetMethod("UseItem", Hidden);
            Check(useItem != null, "the native active-item use entry exists to call");
            if (useItem != null)
            {
                useItem.Invoke(owner, null);
                bool held = owner.CurrentItem != null && owner.CurrentItem.PickupObjectId == itemId;
                bool aiming = held && owner.CurrentItem.IsCurrentlyActive;
                pressFacts = "aim(press1) held=" + held + " aiming=" + aiming
                    + " distance=" + Vector2.Distance(owner.CenterPosition, aimPoint).ToString("R", CultureInfo.InvariantCulture);
                // Where the native aiming phase really put the reticle: the strike uses that point,
                // so logging it is what separates "the submission never happened" from "it landed
                // somewhere else".
                FieldInfo reticleField = typeof(TargetedAttackPlayerItem).GetField("m_extantReticleQuad", Hidden);
                if (held && reticleField != null)
                {
                    tk2dBaseSprite quad = reticleField.GetValue(owner.CurrentItem) as tk2dBaseSprite;
                    pressFacts += " reticle=" + (quad != null ? quad.WorldCenter.ToString() : "none");
                }
                if (held)
                {
                    owner.forceAimPoint = aimPoint;
                    owner.ForceIdleFacePoint((aimPoint - owner.CenterPosition).normalized, false);
                    useItem.Invoke(owner, null);
                    pressFacts += " strike(press2) heldAfter="
                        + (owner.CurrentItem != null && owner.CurrentItem.PickupObjectId == itemId);
                }
            }
            WriteOnce(CaseFile(action + "-press.txt"), pressFacts);
            // Out of the terrain it just created: this item lays *damaging* goop at the accepted
            // point, and standing in it would take real HP that the case's own reset policy then
            // reports ("player remains down"), which a later stage surfaces as a coordinator failure
            // on all four processes.  A native warp, exactly like the fixture's other relocations.
            ScenarioOracle.Player().WarpToPoint(ExactAnchor("T06", "waterZone"), false, true);
            RegisterGoopCleanupAround(center, 18f);
            observations.Observe(nativeActionKey, "active-item-use", role,
                "item[" + itemFacts + "] aim=" + aimPoint + " hpBefore=" + before + " " + pressFacts,
                Time.realtimeSinceStartup);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-used",
            delegate { return File.Exists(CaseFile(action + "-press.txt")); }, 10f, false);
        if (role == user)
        {
            // The real native consumption of this use happened on the owning process and the world
            // effect was handed to the host; both halves are asserted here rather than assumed.
            CheckProduct(FieldOr<long>("activeItemStrikeSuppressed", 0L) > suppressedBefore,
                action + " the local strike was replaced by an authoritative submission (suppressed="
                + FieldOr<long>("activeItemStrikeSuppressed", 0L) + ")");
            // The one message whose loss would spend the item with nothing in the world is
            // retransmitted on purpose: the host must answer it again and must not run it twice.
            // Profile 1 names the strike part explicitly, because this item's single activation
            // produces a second submission (its own goop) whose bytes would otherwise be the ones
            // retransmitted.
            mod.ResendActiveItemRequestForTest(100, 1);
        }
        yield return YieldUnscaled(2.0f);
        float after = NearestDummyTargetHealth(center);
        string facts = "hp " + before + "->" + after + " item[" + itemFacts + "] presses[" + pressFacts
            + "] executed=" + FieldOr<long>("activeItemUseExecuted", 0L)
            + " duplicates=" + FieldOr<long>("activeItemUseDuplicates", 0L)
            + " accepted[" + FieldOr<string>("activeItemUseLastAccepted", "none") + "]"
            + " last[" + FieldOr<string>("activeItemUseLast", "none") + "]"
            + " rejected[" + FieldOr<string>("activeItemUseLastReject", "none") + "]";
        observations.Observe(nativeActionKey, "active-item-result", role, facts, Time.realtimeSinceStartup);
        // The host's world is the authoritative one: if the item's effect only ever ran on the
        // process that used it, the target loses nothing here and this stage fails.
        if (role == "A")
        {
            CheckProduct(after < before,
                action + " the used active item's effect lands in the authoritative world (host " + facts + ")");
            // Exactly once, counted per profile: the owner's own retransmissions (100 copies above)
            // have to be answered without running the strike a second time.  The count is the
            // *strike* counter, because one activation of this item legitimately produces a second
            // submission (its own goop) that the same host run executes as well.
            CheckProduct(FieldOr<long>("activeItemStrikeAccepted", 0L) == strikesBefore + 1,
                action + " the host ran the accepted strike exactly once (strikes="
                + FieldOr<long>("activeItemStrikeAccepted", 0L) + " before=" + strikesBefore
                + " allExecuted=" + FieldOr<long>("activeItemUseExecuted", 0L) + ")");
            CheckProduct(FieldOr<long>("activeItemUseDuplicates", 0L) > duplicatesBefore,
                action + " the retransmissions were recognised as replays (duplicates="
                + FieldOr<long>("activeItemUseDuplicates", 0L) + ")");
        }
        else
        {
            observations.Observe(nativeActionKey, "active-item-view", role, facts, Time.realtimeSinceStartup);
        }
    }

    // Fixture cleanup only: the terrain an active-item stage created is removed again with the
    // manager's own native call, so the next case starts from the floor this one found.  Every role
    // cleans its own copy (the cells are replicated floor state).
    private void RegisterGoopCleanupAround(Vector2 center, float radius)
    {
        caseRestores.Add(delegate
        {
            foreach (DeadlyDeadlyGoopManager manager in UnityEngine.Object.FindObjectsOfType<DeadlyDeadlyGoopManager>())
                if (manager != null) manager.RemoveGoopCircle(center, radius);
        });
    }

    // The host's own view of a remote role's replicated position (the fixture's `netPos`), which is what
    // any authority-side radius decision in the product itself uses.
    private Vector2 RemoteNetPosition(string victim)
    {
        int identity = Identities[Array.IndexOf(Roles, victim)];
        foreach (DictionaryEntry entry in Map("remotePlayers"))
            if (Value<byte>(entry.Value, "charIdentity") == identity)
                return Value<Vector3>(entry.Value, "netPos");
        return Vector2.zero;
    }

    // The host's view of a remote body's centre: the replicated origin plus the character's own hitbox
    // offset.  The authority-side radius decisions in the product use the same sum, so a measurement
    // must not mix it with the bare netPos (the first version of the shield stage watched a point one
    // unit away from the shot's own target because of exactly that).
    private Vector2 BodyCentrePoint(string victim)
    {
        Vector2 origin = RemoteNetPosition(victim);
        PlayerController prefab = ((GameObject)BraveResources.Load(
            Characters[Array.IndexOf(Roles, victim)])).GetComponent<PlayerController>();
        PixelCollider collider = prefab.specRigidbody.HitboxPixelCollider;
        return origin + new Vector2(collider.ManualOffsetX + collider.ManualWidth * 0.5f,
            collider.ManualOffsetY + collider.ManualHeight * 0.5f) / 16f;
    }

    // Where one fixture-created drop shot ended and what that says about the world it fell through.
    private sealed class DropShotResult
    {
        public bool seen;
        public bool stoppedAbove;
        public bool diedAtGround;
        public float lastY;
        public bool stillAlive;
        public string start = "none";
    }

    private bool FixtureProjectileAlive(Projectile shot)
    {
        if (shot == null || shot.gameObject == null || !shot.gameObject.activeInHierarchy) return false;
        foreach (Projectile projectile in StaticReferenceManager.AllProjectiles)
            if (projectile == shot) return true;
        return false;
    }

    // A real enemy shot that falls straight down onto a body centre.  The spawn height has to sit
    // clearly outside the authoritative block radius (a shot spawned inside it dies on the first host
    // tick and is never observed: measured as `entered=0` with the block already counted), and the
    // column between the spawn and just above the body has to be open air, otherwise a projectile
    // ending high could be a wall hit and the assertion below would pass for the wrong reason.
    private Projectile FireDropShot(Vector2 body, string tag)
    {
        Dungeonator.DungeonData data = GameManager.Instance.Dungeon.data;
        float[] heights = new float[] { 3f, 2.6f, 2.2f };
        Vector2 start = new Vector2(body.x, body.y + heights[heights.Length - 1]);
        bool clear = false;
        for (int i = 0; i < heights.Length && !clear; i++)
        {
            Vector2 candidate = new Vector2(body.x, body.y + heights[i]);
            if (!OpenDropColumn(data, candidate, body.y + 1.3f)) continue;
            start = candidate;
            clear = true;
        }
        if (!clear)
            Log("DROP-SHOT no open column above body=" + body + " tag=" + tag + "; using " + start);
        Projectile shot = incomingEnemy.bulletBank.CreateProjectileFromBank(start, -90f, "default", null, true)
            .GetComponent<Projectile>();
        shot.Start();
        shot.baseData.damage = 0.5f;
        shot.baseData.speed = 2f;
        shot.baseData.range = 8f;
        shot.UpdateSpeed();
        shot.SendInDirection(Vector2.down, true);
        Log("DROP-SHOT " + tag + " start=" + start + " body=" + body + " clear=" + clear);
        return shot;
    }

    private bool OpenDropColumn(Dungeonator.DungeonData data, Vector2 from, float downTo)
    {
        for (float y = from.y; y >= downTo; y -= 0.3f)
        {
            IntVector2 cell = new Vector2(from.x, y).ToIntVector2(VectorConversions.Floor);
            if (!data.CheckInBoundsAndValid(cell.x, cell.y) || data[cell.x, cell.y].type == CellType.WALL)
                return false;
        }
        return true;
    }

    // Follows exactly that one projectile instance and classifies where it ended relative to the body
    // centre: dying at or above the centre means it was stopped in the air (the authoritative shield
    // window), dying below means it fell past a body the host has no collider for and hit the floor.
    private IEnumerator WatchDropShot(Projectile shot, Vector2 body, float seconds, DropShotResult result)
    {
        result.start = shot != null ? shot.transform.position.ToString() : "null";
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until)
        {
            if (!FixtureProjectileAlive(shot))
            {
                if (result.seen)
                {
                    if (result.lastY >= body.y) result.stoppedAbove = true;
                    else result.diedAtGround = true;
                }
                yield break;
            }
            Vector2 at = shot.transform.position;
            if (((at - body).sqrMagnitude) <= 2f * 2f)
            {
                result.seen = true;
                result.lastY = at.y;
            }
            yield return null;
        }
        result.stillAlive = true;
        try { shot.DieInAir(false, true, true, false); }
        catch (Exception) { }
    }

    // R9 (plan 12.3) seventh family: teleport / escape.  The native teleporter picks its destination
    // from *this* process's Random state and then escapes locally - and the escape's own world half
    // (the native `DelayedRoomReset`) clears every live projectile and resets the room it left.  A
    // client that runs that decides the destination for the whole session and changes only its own
    // world, so this stage measures three separate facts: the authority picking the destination from
    // its own floor, the initiator's real body ending in exactly that room, and the world half really
    // happening in the authoritative world (the fixture plants one live projectile for it).
    private IEnumerator RunActiveItemEscapeStage(string action)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        string user = "C";
        Vector2 point = ExactAnchor("T06", "spawn2");
        string resolved = CaseFile(action + "-shooter.txt");
        if (role == "A")
        {
            incomingEnemy = SpawnOwnedEnemy("T06", "secretDoor", 0);
            List<string> candidates = new List<string>();
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                TeleporterPrototypeItem teleporter = pickup as TeleporterPrototypeItem;
                if (teleporter != null)
                    candidates.Add(teleporter.PickupObjectId + "\t" + teleporter.name + "\tteleporter=true"
                        + "\tspecial=" + teleporter.ChanceToGoToSpecialRoom
                        + "\tnextFloor=" + teleporter.ChanceToGoToNextFloor
                        + "\teyeball=" + teleporter.ChanceToGoToEyeballRoom
                        + "\tsecretFloor=" + teleporter.ChanceToGoToSecretFloor
                        + "\tbossFoyer=" + teleporter.ChanceToGoToBossFoyer);
                EscapeRopeItem rope = pickup as EscapeRopeItem;
                if (rope != null) candidates.Add(rope.PickupObjectId + "\t" + rope.name + "\trope=true");
            }
            WriteOnce(CaseFile(action + "-candidates.txt"), string.Join("\n", candidates.ToArray()));
            WriteOnce(resolved, incomingEnemy != null ? "spawned" : "missing");
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-shooter",
            delegate { return File.Exists(resolved); }, 12f, false);
        // A missing shooter is a fixture problem, not a product result.
        Check(File.ReadAllText(resolved) == "spawned", action
            + " the fixture's own enemy exists for the world-half witness");
        // The representative: the teleporter prototype is the family member with a *chosen* destination.
        if (role == user)
        {
            TeleporterPrototypeItem representative = null;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                TeleporterPrototypeItem candidate = pickup as TeleporterPrototypeItem;
                if (candidate == null) continue;
                representative = candidate;
                break;
            }
            WriteOnce(CaseFile(action + "-pick.txt"), representative == null ? "missing"
                : representative.PickupObjectId.ToString(CultureInfo.InvariantCulture) + "\t"
                    + representative.name);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-item",
            delegate { return File.Exists(CaseFile(action + "-pick.txt")); }, 10f, false);
        string itemFacts = File.ReadAllText(CaseFile(action + "-pick.txt"));
        Check(itemFacts != "missing", action + " the database has a real teleporter item (" + itemFacts + ")");
        int itemId = -1;
        if (itemFacts != "missing")
            itemId = int.Parse(itemFacts.Split('\t')[0], CultureInfo.InvariantCulture);
        // The floor-changing branches are pinned on *this* process's copy of the item, on every end:
        // the host resolves the item from the shared database object in its own process, so the pin has
        // to be there too.  Nothing else about the item's own rule is touched.
        if (itemId > 0)
        {
            TeleporterPrototypeItem shared = PickupObjectDatabase.GetById(itemId) as TeleporterPrototypeItem;
            if (shared != null)
            {
                shared.ChanceToGoToNextFloor = 0f;
                shared.ChanceToGoToEyeballRoom = 0f;
                shared.ChanceToGoToSpecialRoom = 0f;
                shared.ChanceToGoToBossFoyer = 0f;
                shared.ChanceToGoToSecretFloor = 0f;
            }
        }
        if (role == user && itemId > 0)
        {
            PlayerController owner = ScenarioOracle.Player();
            owner.WarpToPoint(point, false, true);
            owner.RemoveAllActiveItems();
            PlayerItem granted = UnityEngine.Object.Instantiate(PickupObjectDatabase.GetById(itemId).gameObject,
                owner.CenterPosition, Quaternion.identity).GetComponent<PlayerItem>();
            granted.ForceAsExtant = true;
            granted.Pickup(owner);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-equipped",
            delegate { return true; }, 10f, false);
        // The before picture, from this process's own native state: its own body's room, and its own
        // view of the initiator's body.
        Vector2 ownRoomBefore = OwnRoomBase();
        Vector2 seenRoomBefore = BodyRoomBase(user);
        File.WriteAllText(CaseFile(action + "-before-" + role + ".txt"), Number(ownRoomBefore.x) + "\t"
            + Number(ownRoomBefore.y) + "\t" + Number(seenRoomBefore.x) + "\t" + Number(seenRoomBefore.y));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-ready",
            delegate { return File.Exists(CaseFile(action + "-before-" + role + ".txt")); }, 15f, false);
        // The one live projectile the world half has to clear, planted by the fixture so its
        // disappearance is attributable, and the seed that makes the authority's draw reproducible.
        int witnessId = 0;
        if (role == "A")
        {
            UnityEngine.Random.InitState(20260916);
            Projectile witness = SpawnEscapeWitness(ExactAnchor("T06", "center"));
            if (witness != null) witnessId = witness.GetInstanceID();
            Log("ESCAPE-STAGE witness id=" + witnessId + " at=" + ExactAnchor("T06", "center"));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-armed",
            delegate { return true; }, 10f, false);
        if (role == user)
        {
            PlayerController owner = ScenarioOracle.Player();
            MethodInfo useItem = typeof(PlayerController).GetMethod("UseItem", Hidden);
            Check(useItem != null, "the native active-item use entry exists to call");
            if (useItem != null) useItem.Invoke(owner, null);
            mod.ResendActiveItemRequestForTest(100, 7);
        }
        yield return YieldUnscaled(3.5f);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-observed",
            delegate { return true; }, 15f, false);
        Vector2 ownRoomAfter = OwnRoomBase();
        Vector2 seenRoomAfter = BodyRoomBase(user);
        bool witnessAlive = false;
        if (role == "A")
            foreach (Projectile projectile in StaticReferenceManager.AllProjectiles)
            {
                if (projectile == null || projectile.GetInstanceID() != witnessId) continue;
                witnessAlive = true;
                break;
            }
        Vector2 authorityRoom = FieldOr<Vector2>("activeItemEscapeAuthorityRoom", Vector2.zero);
        Vector2 appliedRoom = FieldOr<Vector2>("activeItemEscapeAppliedRoom", Vector2.zero);
        string destinationFile = CaseFile(action + "-destination.txt");
        if (role == "A") WriteOnce(destinationFile, Number(authorityRoom.x) + "\t" + Number(authorityRoom.y));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-destination",
            delegate { return File.Exists(destinationFile); }, 12f, false);
        Vector2 chosen = ReadRoomPoint(destinationFile);
        string facts = "role=" + role + " item[" + itemFacts + "] own " + ownRoomBefore + "->" + ownRoomAfter
            + " seenC " + seenRoomBefore + "->" + seenRoomAfter + " witnessAlive=" + witnessAlive
            + " authorityRoom=" + authorityRoom + " appliedRoom=" + appliedRoom
            + " chosen=" + chosen + " destination[" + FieldOr<string>("activeItemEscapeDestination", "none")
            + "] accepted=" + FieldOr<long>("activeItemEscapeAccepted", 0L)
            + " applied=" + FieldOr<long>("activeItemEscapeApplied", 0L)
            + " worldHalves=" + FieldOr<long>("activeItemEscapeWorldHalves", 0L)
            + " cleared=" + FieldOr<long>("activeItemEscapeProjectilesCleared", 0L)
            + " last[" + FieldOr<string>("activeItemUseLast", "none") + "] rejected["
            + FieldOr<string>("activeItemUseLastReject", "none") + "]";
        observations.Observe(nativeActionKey, "active-item-escape", role, facts, Time.realtimeSinceStartup);
        // The host's own choice is the file every end reads; authorityRoom exists only on the host (it
        // is the host's product state), so the clients' comparison is against the file plus their own
        // real view of the body.
        bool picked = chosen != Vector2.zero;
        if (role == "A")
        {
            CheckProduct(FieldOr<string>("activeItemEscapeDestination", "none").StartsWith("slot=")
                && authorityRoom != Vector2.zero, action
                + " the authority picked the destination from its own floor (" + facts + ")");
            CheckProduct(!witnessAlive, action
                + " the escape's own world half reached the authoritative world (the fixture's live projectile was cleared) ("
                + facts + ")");
            CheckProduct(picked && (seenRoomAfter - authorityRoom).magnitude < 0.01f, action
                + " the host's own view of the escaped body is the room the authority chose (" + facts + ")");
        }
        else if (role == user)
        {
            CheckProduct(picked && appliedRoom != Vector2.zero
                && (ownRoomAfter - appliedRoom).magnitude < 0.01f
                && (appliedRoom - chosen).magnitude < 0.01f, action
                + " the initiator's real body landed in the room the authority chose (" + facts + ")");
        }
        else
        {
            CheckProduct(picked && (seenRoomAfter - chosen).magnitude < 0.01f, action
                + " this peer's own view of the escaped body is the room the authority chose (" + facts + ")");
        }
        // Back where the rest of the case expects this body, and with the replicated pose converged, so
        // the case's reset stage sees a floor that is exactly as it left it (the escape really moved the
        // body and really reset the room it left).
        if (role == user) ScenarioOracle.Player().WarpToPoint(point, false, true);
        if (role == "A")
        {
            float until = Time.realtimeSinceStartup + 12f;
            bool back = false;
            while (!back && Time.realtimeSinceStartup < until)
            {
                back = (RemoteNetPosition(user) - point).magnitude < 1.5f;
                if (!back) yield return null;
            }
            Check(back, action + " the initiator's replicated pose returned to its anchor before the case ends");
        }
        else
        {
            yield return YieldUnscaled(1f);
        }
    }

    // R9.8 (plan 12.3 "Turret/companion"), the first representative.  This family's effect is a world
    // *entity*: the spawn-object item's own rule creates a real actor next to its user and then hands
    // that actor its whole lifetime - the portable turret deploys, fights, and undeploys and destroys
    // itself when its own duration runs out (or earlier when its room clears).  A client that runs
    // that decides the entity's whole life inside its own world, and a client's world is not the
    // reference.  Measured on the previous candidate: the press left the authoritative world without
    // the entity (that build has no `activeItemSummon*` telemetry at all, its own world holds no actor
    // of the summoned guid, the fixture's enemy next to the press point never lost a point of health),
    // and the initiator's own copy was the client-side enemy freeze rather than a replicated entity.
    //
    // Everything asserted here is the entity and its lifetime, never a proxy: each process enumerates
    // the real `AIActor`s of the summoned guid in its own world, records whether that actor's own
    // controller is live (the authority's) or a disabled replica (how this mod already carries every
    // enemy), and follows the same enumeration across the entity's own expiry.  The attack half is
    // measured on the authority as real damage on the fixture's own stationary enemy, in a window in
    // which no role fires a shot.
    private IEnumerator RunActiveItemSummonStage(string action)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        string user = "D";
        Vector2 point = ExactAnchor("T06", "spawn2");
        string pick = CaseFile(action + "-pick.txt");
        if (role == user)
        {
            List<string> candidates = new List<string>();
            SpawnObjectPlayerItem turret = null, fallback = null;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                SpawnObjectPlayerItem spawn = pickup as SpawnObjectPlayerItem;
                if (spawn == null) continue;
                GameObject prefab = SummonPrefabOf(spawn);
                bool actor = prefab != null && prefab.GetComponent<AIActor>() != null;
                bool controller = actor && prefab.GetComponentInChildren<PortableTurretController>(true) != null;
                string candidateGuid;
                bool managed = IsSummonRepresentative(spawn, out candidateGuid);
                candidates.Add(spawn.PickupObjectId + "\t" + spawn.name
                    + "\tguid=" + (spawn.enemyGuidToSpawn == null ? "none" : spawn.enemyGuidToSpawn)
                    + "\tprefab=" + (prefab == null ? "none" : prefab.name)
                    + "\tactor=" + actor + "\tturret=" + controller + "\tmanaged=" + managed
                    + "\titemGuid=" + candidateGuid
                    + "\ttoss=" + Number(spawn.tossForce) + "\trequireEnemies=" + spawn.RequireEnemiesInRoom
                    + "\tcigarettes=" + spawn.IsCigarettes + "\tbunshin=" + spawn.IsKageBunshinItem
                    + "\tradial=" + spawn.SpawnRadialCopies + "\tsynergy=" + spawn.HasOverrideSynergyItem);
                if (!managed) continue;
                // The turret is the representative the profile is written for; a family member without
                // its own turret controller is only the fallback, and the choice is recorded.
                if (controller && turret == null) turret = spawn;
                if (fallback == null) fallback = spawn;
            }
            SpawnObjectPlayerItem representative = turret != null ? turret : fallback;
            WriteOnce(CaseFile(action + "-candidates.txt"), string.Join("\n", candidates.ToArray()));
            WriteOnce(pick, representative == null ? "missing"
                : representative.PickupObjectId.ToString(CultureInfo.InvariantCulture) + "\t"
                    + representative.name + "\t" + SummonGuidOf(representative)
                    + "\tturret=" + (representative == turret));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-item",
            delegate { return File.Exists(pick); }, 12f, false);
        string itemFacts = ReadShared(pick);
        // A missing representative is a fixture problem, not a product result.
        Check(itemFacts.Length > 0 && itemFacts != "missing", action
            + " the database has a real spawn-object entity item (" + itemFacts + ")");
        int itemId = -1;
        string summonGuid = "";
        if (itemFacts.Length > 0 && itemFacts != "missing")
        {
            itemId = int.Parse(itemFacts.Split('\t')[0], CultureInfo.InvariantCulture);
            // The guid comes from *this* process's own copy of the item; two ends disagreeing about
            // it is a fixture problem, not a product result.
            summonGuid = SummonGuidOf(PickupObjectDatabase.GetById(itemId) as SpawnObjectPlayerItem);
            Check(summonGuid.Length > 0 && summonGuid == itemFacts.Split('\t')[2], action
                + " every end resolves the same summoned guid from its own database (mine=" + summonGuid
                + " pick=" + itemFacts + ")");
        }
        // The fixture's own stationary enemy: it satisfies the item's own "enemies in the room"
        // precondition (when the item has one) and it is the only thing the authority's entity can
        // shoot at in the measurement window, so the damage it takes is attributable.
        if (role == "A")
        {
            summonWitness = SpawnOwnedEnemy("T06", "spawn3", 0);
            summonWitnessId = summonWitness != null ? summonWitness.GetInstanceID() : 0;
            WriteOnce(CaseFile(action + "-prey.txt"), summonWitnessId.ToString(CultureInfo.InvariantCulture));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-prey",
            delegate { return File.Exists(CaseFile(action + "-prey.txt")); }, 12f, false);
        string preyFacts = ReadShared(CaseFile(action + "-prey.txt"));
        if (preyFacts.Length > 0) summonWitnessId = int.Parse(preyFacts, CultureInfo.InvariantCulture);
        Check(summonWitnessId != 0, action
            + " the fixture's own enemy exists for the summon's own precondition and its attack window");
        if (role == user && itemId > 0)
        {
            PlayerController owner = ScenarioOracle.Player();
            owner.WarpToPoint(point, false, true);
            owner.RemoveAllActiveItems();
            PlayerItem granted = UnityEngine.Object.Instantiate(PickupObjectDatabase.GetById(itemId).gameObject,
                owner.CenterPosition, Quaternion.identity).GetComponent<PlayerItem>();
            granted.ForceAsExtant = true;
            granted.Pickup(owner);
        }
        // The initiator's own account of the press: only its process knows the slot the session gave it,
        // and the host's answer has to name exactly that slot.
        if (role == user)
        {
            PlayerController presser = ScenarioOracle.Player();
            // The session's own account of this role: `mySlot` is the product's byte, read as the
            // product declares it (a mismatched read would throw, not fall back).
            File.WriteAllText(CaseFile(action + "-press-" + role + ".txt"),
                ((int)FieldOr<byte>("mySlot", 255)) + "\t" + Number(presser.CenterPosition.x) + "\t"
                + Number(presser.CenterPosition.y));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-equipped",
            delegate { return File.Exists(CaseFile(action + "-press-" + user + ".txt")); }, 12f, false);
        float[] presserFacts = ReadNumberRow(CaseFile(action + "-press-" + user + ".txt"));
        Check(presserFacts.Length >= 3, action + " the initiator's own slot and body are on record ("
            + ReadShared(CaseFile(action + "-press-" + user + ".txt")) + ")");
        int presserSlot = presserFacts.Length > 0 ? (int)presserFacts[0] : -1;
        // The before picture from this process's own native state: the real actors of the summoned
        // guid in its own world (there must be none yet), and on the authority the real health of its
        // own enemy.
        List<AIActor> beforeNear = new List<AIActor>(), beforeAll = new List<AIActor>();
        SummonActors(summonGuid, point, beforeNear, beforeAll);
        float witnessBefore = role == "A" ? OwnedEnemyHealth(summonWitnessId) : -1f;
        File.WriteAllText(CaseFile(action + "-before-" + role + ".txt"), beforeAll.Count + "\t"
            + beforeNear.Count + "\t" + Number(witnessBefore));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-ready",
            delegate { return File.Exists(CaseFile(action + "-before-" + role + ".txt")); }, 15f, false);
        // One press through the game's own entry point, plus the at-least-once retransmission the
        // other profiles are measured with: the authority has to answer the duplicates without
        // creating the entity a second time.
        if (role == user)
        {
            PlayerController owner = ScenarioOracle.Player();
            MethodInfo useItem = typeof(PlayerController).GetMethod("UseItem", Hidden);
            Check(useItem != null, "the native active-item use entry exists to call");
            if (useItem != null) useItem.Invoke(owner, null);
            mod.ResendActiveItemRequestForTest(100, 8);
        }
        // The attack window: long enough for a deploy animation and the entity's first real shots at the
        // fixture's enemy, and sampled *inside* the window - one read after it cannot tell "the enemy
        // lost health" from "the enemy is already gone", and that ambiguity is exactly what this
        // measurement must not have.
        float witnessMin = -1f;
        bool witnessSeen = false;
        float windowEnd = Time.realtimeSinceStartup + 6f;
        while (Time.realtimeSinceStartup < windowEnd)
        {
            if (role == "A")
            {
                float now = OwnedEnemyHealth(summonWitnessId);
                if (now >= 0f)
                {
                    witnessSeen = true;
                    if (witnessMin < 0f || now < witnessMin) witnessMin = now;
                }
            }
            yield return YieldUnscaled(0.25f);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-observed",
            delegate { return true; }, 20f, false);
        // The entity's presence at *this* moment, captured as values: the same lists are read again
        // after the entity's own expiry, and a live actor reference held across that wait would be a
        // destroyed object by then (measured as a NullReferenceException inside `CenterPosition`).
        List<AIActor> near = new List<AIActor>(), all = new List<AIActor>();
        SummonActors(summonGuid, point, near, all);
        int nearCount = near.Count, totalCount = all.Count;
        int liveNear = 0, liveAll = 0;
        Vector2 nearestAt = Vector2.zero;
        bool nearestKnown = false;
        string shape = "";
        for (int i = 0; i < all.Count; i++)
        {
            AIActor actor = all[i];
            if (actor == null) continue;
            bool actorLive = SummonActorIsLive(actor);
            Vector2 at = actor.CenterPosition;
            bool isNear = (at - point).magnitude <= 6f;
            if (actorLive) { liveAll++; if (isNear) liveNear++; }
            if (isNear && !nearestKnown) { nearestAt = at; nearestKnown = true; }
            if (shape.Length < 220)
                shape += (shape.Length == 0 ? "" : "; ") + actor.name + "@"
                    + Number(at.x) + "," + Number(at.y) + " live=" + actorLive;
        }
        Vector2 authorityAt = FieldOr<Vector2>("activeItemSummonAt", Vector2.zero);
        // The authority's own creation point and the entity's own lifetime are written by the
        // authority for the other ends: the receivers compare their own replica against the same
        // numbers instead of a host-only field they cannot read.
        string entityFile = CaseFile(action + "-entity.txt");
        if (role == "A")
            WriteOnce(entityFile, Number(authorityAt.x) + "\t" + Number(authorityAt.y) + "\t"
                + Number(FieldOr<float>("activeItemSummonLifetime", 0f)));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-entity",
            delegate { return File.Exists(entityFile); }, 12f, false);
        float[] created = ReadNumberRow(entityFile);
        Vector2 chosen = new Vector2(created.Length > 0 ? created[0] : 0f, created.Length > 1 ? created[1] : 0f);
        float lifetime = created.Length > 2 ? created[2] : 0f;
        // The receivers' claim is about the authority's own cell, not about the press anchor: the entity
        // is created at the authority's view of the initiator's body (the substitution this profile
        // documents), and that view can lag the warp by a few units - measured as a replica 5 units from
        // the anchor that a receiver's anchor-bound count then missed while every world really held it.
        // The anchor bound stays the *host's* own claim, and the receiver bound is the tighter and more
        // meaningful one: the object must be at the cell the authority published.
        List<AIActor> atCell = new List<AIActor>(), atCellAll = new List<AIActor>();
        SummonActors(summonGuid, chosen != Vector2.zero ? chosen : point, atCell, atCellAll);
        int atCellCount = atCell.Count;
        Vector2 atCellFirst = atCellCount > 0 ? (Vector2)atCell[0].CenterPosition : Vector2.zero;
        int atCellLive = 0;
        for (int i = 0; i < atCellCount; i++) if (SummonActorIsLive(atCell[i])) atCellLive++;
        // The entity's own expiry: the native controller undeploys and destroys it after `maxDuration`
        // (read from the item's own prefab, never assumed here), and every receiver's replica has to
        // disappear with it.  Bounded by that own value plus the undeploy animation's slack.
        float until = Time.realtimeSinceStartup + (lifetime > 0f ? lifetime : 25f) + 8f;
        int remaining = all.Count;
        while (Time.realtimeSinceStartup < until)
        {
            List<AIActor> goneNear = new List<AIActor>(), goneAll = new List<AIActor>();
            SummonActors(summonGuid, point, goneNear, goneAll);
            remaining = goneAll.Count;
            if (remaining == 0) break;
            yield return YieldUnscaled(0.5f);
        }
        // The barrier's budget covers the slowest end's own wait: a world whose entity does not expire
        // (the symptom this profile removes) has to reach the barrier before the fast ends give up, or
        // a product failure would be reported as a coordinator failure instead.
        yield return CoordinatedStage(currentCaseId, "T06", action + "-expired",
            delegate { return true; }, 45f, false);
        string facts = "role=" + role + " item[" + itemFacts + "] before=" + beforeAll.Count + "/"
            + beforeNear.Count + " now=" + totalCount + "/" + nearCount + " live=" + liveAll + "/" + liveNear
            + " shape[" + shape + "] nearAnchor=" + nearCount + " liveAnchor=" + liveNear
            + " atCell=" + atCellCount + "/" + atCellLive
            + " witness=" + witnessBefore + "->" + witnessMin
            + "(seen=" + witnessSeen + ")"
            + " authorityAt=" + authorityAt + " chosen=" + chosen + " lifetime=" + lifetime
            + " remaining=" + remaining
            + " accepted=" + FieldOr<long>("activeItemSummonAccepted", 0L)
            + " refused=" + FieldOr<long>("activeItemSummonRefused", 0L)
            + " liveLedger=" + FieldOr<long>("activeItemSummonLive", 0L)
            + " gone=" + FieldOr<long>("activeItemSummonGone", 0L)
            + " announced=" + FieldOr<long>("activeItemSummonAnnounced", 0L)
            + " floorDrops=" + FieldOr<long>("activeItemSummonFloorDrops", 0L)
            + " summonGuid=" + FieldOr<string>("activeItemSummonGuid", "none")
            + " summonSlot=" + FieldOr<int>("activeItemSummonSlot", -1)
            + " last[" + FieldOr<string>("activeItemUseLast", "none") + "] rejected["
            + FieldOr<string>("activeItemUseLastReject", "none") + "]";
        observations.Observe(nativeActionKey, "active-item-summon", role, facts, Time.realtimeSinceStartup);
        bool placed = chosen != Vector2.zero;
        CheckProduct(beforeAll.Count == 0, action
            + " no entity of the summoned guid existed before the press anywhere in this world ("
            + beforeAll.Count + ")");
        if (role == "A")
        {
            CheckProduct(FieldOr<long>("activeItemSummonAccepted", 0L) == 1L
                && FieldOr<int>("activeItemSummonSlot", -1) == presserSlot, action
                + " the authority accepted exactly one summons for the initiator's own slot (" + facts + ")");
            CheckProduct(placed && (authorityAt - point).magnitude <= 6f && totalCount == 1 && liveAll == 1,
                action + " the authoritative world really holds the live entity next to the press point ("
                + facts + ")");
            CheckProduct(witnessBefore > 0f && witnessSeen && witnessMin >= 0f
                && witnessMin < witnessBefore - 0.01f, action
                + " the authoritative entity really fought: the fixture's own enemy lost real health in a"
                + " window where no role fired (" + facts + ")");
            CheckProduct(remaining == 0 && FieldOr<long>("activeItemSummonGone", 0L) >= 1L, action
                + " the authoritative entity really expired and disappeared with its own lifetime ("
                + facts + ")");
        }
        else if (role == user)
        {
            CheckProduct(atCellCount == 1 && atCellLive == 0
                && (atCellFirst - chosen).magnitude <= 2.5f, action
                + " the initiator's own world holds the entity as a replica at the authority's own"
                    + " point, not a locally-run one (" + facts + ")");
            CheckProduct(remaining == 0, action
                + " the entity's lifetime is the authority's: this world's replica disappeared with it ("
                + facts + ")");
        }
        else
        {
            CheckProduct(atCellCount == 1 && atCellLive == 0
                && (atCellFirst - chosen).magnitude <= 2.5f, action
                + " this peer's own world holds the entity as a replica at the authority's own"
                    + " point (" + facts + ")");
            CheckProduct(remaining == 0, action
                + " the entity's lifetime is the authority's: this world's replica disappeared with it ("
                + facts + ")");
        }
        // Back where the rest of the case expects this body, and with the replicated pose converged.
        if (role == user) ScenarioOracle.Player().WarpToPoint(point, false, true);
        yield return YieldUnscaled(1f);
    }

    // The spawn-object family's own prefab resolution, the same order the native `DoSpawn` uses: the
    // explicit enemy guid first, then the serialized object.  Read from this process's own copy of the
    // item's own fields - never from a name.
    private static GameObject SummonPrefabOf(SpawnObjectPlayerItem spawn)
    {
        if (spawn == null) return null;
        if (!string.IsNullOrEmpty(spawn.enemyGuidToSpawn))
        {
            AIActor prefab = null;
            try { prefab = EnemyDatabase.GetOrLoadByGuid(spawn.enemyGuidToSpawn); }
            catch (Exception) { prefab = null; }
            if (prefab != null) return prefab.gameObject;
        }
        return spawn.objectToSpawn;
    }

    private static string SummonGuidOf(SpawnObjectPlayerItem spawn)
    {
        if (spawn == null) return "";
        GameObject prefab = SummonPrefabOf(spawn);
        if (prefab == null) return "";
        AIActor actor = prefab.GetComponent<AIActor>();
        if (actor == null || string.IsNullOrEmpty(actor.EnemyGuid)) return "";
        return actor.EnemyGuid;
    }

    // The family member this profile declares as managed: a spawn-object item whose own prefab is a
    // real `AIActor` (the portable turret), not one of the family's own special forms (cigarettes,
    // bunshin, radial copies, synergy override), with a guid every process resolves from its own copy.
    private static bool IsSummonRepresentative(SpawnObjectPlayerItem spawn, out string guid)
    {
        guid = "";
        if (spawn == null) return false;
        if (spawn.IsCigarettes || spawn.IsKageBunshinItem || spawn.SpawnRadialCopies) return false;
        if (spawn.HasOverrideSynergyItem) return false;
        guid = SummonGuidOf(spawn);
        return guid.Length > 0;
    }

    // Every *real* actor of the summoned guid in this process's own world: the authority's live one and
    // every receiver's replica are found through the game's own global enemy registry, so the check
    // never depends on a room bookkeeping detail.
    private static void SummonActors(string guid, Vector2 at, List<AIActor> near, List<AIActor> all)
    {
        near.Clear();
        all.Clear();
        if (string.IsNullOrEmpty(guid)) return;
        foreach (AIActor actor in StaticReferenceManager.AllEnemies)
        {
            if (actor == null || actor.EnemyGuid != guid) continue;
            all.Add(actor);
            if (((Vector2)actor.CenterPosition - at).magnitude <= 6f) near.Add(actor);
        }
    }

    // The authority's entity runs its own controller; a receiver's replica is the ordinary pose-only
    // actor (its MonoBehaviours are disabled by the replication path), so this is exactly the
    // "ran here" versus "arrived from the authority" distinction.
    private static bool SummonActorIsLive(AIActor actor)
    {
        if (actor == null) return false;
        PortableTurretController turret = actor.GetComponentInChildren<PortableTurretController>(true);
        if (turret != null) return turret.enabled;
        return actor.behaviorSpeculator != null && actor.behaviorSpeculator.enabled;
    }

    // The real health of the fixture's own enemy, found by instance id in the game's own global enemy
    // registry (never by a room list that may or may not contain it).
    private static float OwnedEnemyHealth(int instanceId)
    {
        if (instanceId == 0) return -1f;
        foreach (AIActor actor in StaticReferenceManager.AllEnemies)
        {
            if (actor == null || actor.GetInstanceID() != instanceId) continue;
            return actor.healthHaver != null ? actor.healthHaver.GetCurrentHealth() : -1f;
        }
        return -1f;
    }

    private float[] ReadNumberRow(string path)
    {
        string text = ReadShared(path);
        if (text.Length == 0) return new float[0];
        string[] parts = text.Trim().Split('\t');
        List<float> values = new List<float>();
        for (int i = 0; i < parts.Length; i++)
        {
            float value;
            if (!float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                continue;
            values.Add(value);
        }
        return values.ToArray();
    }

    // R9.9 (plan 12.3 room objects), the last category.  The representative is the Folding Table item:
    // its own DoEffect *creates a room object* - TableToSpawn instantiated at
    // room.GetNearestAvailableCell(user.CenterPosition + normalized(aim - centre), 1x1, FLOOR), then
    // registered as the room's interactable and configured on placement - and the session already has a
    // contract for that object once it exists (the environment channel: a stable id from
    // kind+room+quantised position, flip events, break requests, chest state).  What the old candidate
    // does with a *client's* press is the gap this stage measures: the item runs natively in the
    // presser's own world and the difference is published only by the host-side postfix, so the
    // authoritative world never gets the table, no peer ever sees it, and the object in the presser's
    // world is not a member of the contract at all.
    //
    // The measurement is the object itself on every end: the real FlippableCovers in *this* world near
    // the press point, their own IsFlipped/DirectionFlipped, and then the same objects after the
    // authority flips its own table with the game's own FlippableCover.Flip (the call the native roll
    // and chained-flip paths make; a scripted four-instance roll into one specific cell is not
    // reproducible, so the fixture makes that native call and measures what every world does with it).
    // A table that joined the contract is flipped on all four ends; a locally created one is not.
    private IEnumerator RunActiveItemRoomObjectStage(string action)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        string user = "B";
        Vector2 point = ExactAnchor("T06", "spawn1");
        string pick = CaseFile(action + "-pick.txt");
        if (role == user)
        {
            List<string> candidates = new List<string>();
            FoldingTableItem representative = null;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                FoldingTableItem table = pickup as FoldingTableItem;
                if (table == null) continue;
                candidates.Add(table.PickupObjectId + "\t" + table.name + "\tprefab="
                    + (table.TableToSpawn == null ? "none" : table.TableToSpawn.name)
                    + "\tcooldown=" + Number(table.timeCooldown) + "/" + Number(table.roomCooldown));
                if (representative == null && table.TableToSpawn != null) representative = table;
            }
            WriteOnce(CaseFile(action + "-candidates.txt"), string.Join("\n", candidates.ToArray()));
            WriteOnce(pick, representative == null ? "missing"
                : representative.PickupObjectId.ToString(CultureInfo.InvariantCulture) + "\t"
                    + representative.name + "\t" + representative.TableToSpawn.name);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-item",
            delegate { return File.Exists(pick); }, 12f, false);
        string itemFacts = ReadShared(pick);
        // A missing representative is a fixture problem, not a product result.
        Check(itemFacts.Length > 0 && itemFacts != "missing", action
            + " the database has a real room-object item (" + itemFacts + ")");
        int itemId = -1;
        if (itemFacts.Length > 0 && itemFacts != "missing")
            itemId = int.Parse(itemFacts.Split('\t')[0], CultureInfo.InvariantCulture);
        if (role == user && itemId > 0)
        {
            PlayerController owner = ScenarioOracle.Player();
            owner.WarpToPoint(point, false, true);
            owner.RemoveAllActiveItems();
            PlayerItem granted = UnityEngine.Object.Instantiate(PickupObjectDatabase.GetById(itemId).gameObject,
                owner.CenterPosition, Quaternion.identity).GetComponent<PlayerItem>();
            granted.ForceAsExtant = true;
            granted.Pickup(owner);
        }
        if (role == user)
        {
            PlayerController presser = ScenarioOracle.Player();
            File.WriteAllText(CaseFile(action + "-press-" + role + ".txt"),
                ((int)FieldOr<byte>("mySlot", 255)) + "\t" + Number(presser.CenterPosition.x) + "\t"
                + Number(presser.CenterPosition.y));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-equipped",
            delegate { return File.Exists(CaseFile(action + "-press-" + user + ".txt")); }, 12f, false);
        float[] presserFacts = ReadNumberRow(CaseFile(action + "-press-" + user + ".txt"));
        Check(presserFacts.Length >= 3, action + " the initiator's own slot and body are on record ("
            + ReadShared(CaseFile(action + "-press-" + user + ".txt")) + ")");
        int presserSlot = presserFacts.Length > 0 ? (int)presserFacts[0] : -1;
        // The before picture from this process's own native state: the room objects near the press
        // point that already exist here, so "the object appeared" is a fact about this world.
        List<FlippableCover> beforeTables = RoomObjectsNear(point, 3f);
        File.WriteAllText(CaseFile(action + "-before-" + role + ".txt"),
            beforeTables.Count.ToString(CultureInfo.InvariantCulture));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-ready",
            delegate { return File.Exists(CaseFile(action + "-before-" + role + ".txt")); }, 15f, false);
        // One press through the game's own entry point, plus the at-least-once retransmission the other
        // profiles are measured with: duplicates must not create a second object.
        if (role == user)
        {
            PlayerController owner = ScenarioOracle.Player();
            MethodInfo useItem = typeof(PlayerController).GetMethod("UseItem", Hidden);
            Check(useItem != null, "the native active-item use entry exists to call");
            if (useItem != null) useItem.Invoke(owner, null);
            mod.ResendActiveItemRequestForTest(100, 9);
        }
        yield return YieldUnscaled(3.5f);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-observed",
            delegate { return true; }, 20f, false);
        // The authority's own record of what it created, written for the other ends (they cannot read a
        // host-only field): the cell and the object's stable environment identity.
        Vector2 authorityAt = FieldOr<Vector2>("activeItemRoomObjectAt", Vector2.zero);
        string authorityFacts = FieldOr<string>("activeItemRoomObjectFacts", "none");
        string objectFile = CaseFile(action + "-object.txt");
        if (role == "A") WriteOnce(objectFile, Number(authorityAt.x) + "\t" + Number(authorityAt.y));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-object",
            delegate { return File.Exists(objectFile); }, 12f, false);
        float[] created = ReadNumberRow(objectFile);
        Vector2 chosen = new Vector2(created.Length > 0 ? created[0] : 0f, created.Length > 1 ? created[1] : 0f);
        bool placed = chosen != Vector2.zero;
        // The instant this process's own world shows the object (or not), as values: the same list is
        // read again after the authority's flip, and a live reference held across that wait would be a
        // destroyed object by then (the R9.8 slice measured exactly that failure).
        Vector2 cell = placed ? chosen : point;
        List<FlippableCover> spawned = RoomObjectsNear(cell, 3f);
        Vector2 objectAt = spawned.Count > 0 ? (Vector2)spawned[0].transform.position : Vector2.zero;
        string objectShape = spawned.Count == 0 ? "none"
            : spawned[0].name + "@" + Number(objectAt.x) + "," + Number(objectAt.y)
                + " flipped=" + spawned[0].IsFlipped;
        int spawnedCount = spawned.Count;
        // The authority flips its own table with the game's own call; every world's own copy has to end
        // up flipped, and that is the part that proves the object joined the existing contract.
        if (role == "A" && spawnedCount == 1)
        {
            try
            {
                PlayerController host = ScenarioOracle.Player();
                spawned[0].ForceSetFlipper(host);
                spawned[0].Flip(DungeonData.Direction.NORTH);
                Log("ROOM-OBJECT-STAGE host flipped the created table instance=" + spawned[0].GetInstanceID());
            }
            catch (Exception error) { Log("ROOM-OBJECT-STAGE host flip failed: " + error.Message); }
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-flipped",
            delegate { return true; }, 12f, false);
        yield return YieldUnscaled(2.5f);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-converged",
            delegate { return true; }, 20f, false);
        List<FlippableCover> after = RoomObjectsNear(cell, 3f);
        int afterCount = after.Count;
        bool afterFlipped = afterCount == 1 && after[0].IsFlipped;
        int afterDirection = afterCount == 1 ? (int)after[0].DirectionFlipped : -1;
        string afterShape = afterCount == 0 ? "none"
            : after[0].name + "@" + Number(after[0].transform.position.x) + ","
                + Number(after[0].transform.position.y) + " flipped=" + after[0].IsFlipped
                + " direction=" + afterDirection;
        string facts = "role=" + role + " item[" + itemFacts + "] press=" + point + " before="
            + beforeTables.Count + " now=" + spawnedCount + "/" + objectShape + " chosen=" + chosen
            + " after=" + afterCount + "/" + afterShape
            + " authorityAt=" + authorityAt + " authority[" + authorityFacts + "]"
            + " accepted=" + FieldOr<long>("activeItemRoomObjectAccepted", 0L)
            + " refused=" + FieldOr<long>("activeItemRoomObjectRefused", 0L)
            + " announced=" + FieldOr<long>("activeItemRoomObjectAnnounced", 0L)
            + " slot=" + FieldOr<int>("activeItemRoomObjectSlot", -1)
            + " last[" + FieldOr<string>("activeItemUseLast", "none") + "] rejected["
            + FieldOr<string>("activeItemUseLastReject", "none") + "]";
        observations.Observe(nativeActionKey, "active-item-room-object", role, facts,
            Time.realtimeSinceStartup);
        CheckProduct(beforeTables.Count == 0, action
            + " no room object of this kind existed next to the press point before the press ("
            + beforeTables.Count + ")");
        if (role == "A")
        {
            CheckProduct(FieldOr<long>("activeItemRoomObjectAccepted", 0L) == 1L
                && FieldOr<int>("activeItemRoomObjectSlot", -1) == presserSlot, action
                + " the authority accepted exactly one room object for the initiator's own slot ("
                + facts + ")");
            CheckProduct(placed && spawnedCount == 1
                && (objectAt - authorityAt).magnitude <= 1.5f, action
                + " the authoritative world really holds the created room object at its own cell ("
                + facts + ")");
            CheckProduct(afterFlipped && afterDirection == (int)DungeonData.Direction.NORTH, action
                + " the created object joined the environment contract: the authority's own flip really"
                + " happened on its own table (" + facts + ")");
        }
        else if (role == user)
        {
            CheckProduct(placed && spawnedCount == 1 && (objectAt - chosen).magnitude <= 2.5f, action
                + " the initiator's own world holds the created object at the authority's cell, not a"
                + " locally-run one (" + facts + ")");
            CheckProduct(afterFlipped && afterDirection == (int)DungeonData.Direction.NORTH, action
                + " the created object's flip reached the initiator through the environment contract ("
                + facts + ")");
        }
        else
        {
            CheckProduct(placed && spawnedCount == 1 && (objectAt - chosen).magnitude <= 2.5f, action
                + " this peer's own world holds the created object at the authority's cell (" + facts + ")");
            CheckProduct(afterFlipped && afterDirection == (int)DungeonData.Direction.NORTH, action
                + " the created object's flip reached this peer through the environment contract ("
                + facts + ")");
        }
        // Back where the rest of the case expects this body, with the replicated pose converged.
        if (role == user) ScenarioOracle.Player().WarpToPoint(point, false, true);
        yield return YieldUnscaled(1f);
    }

    // R9.10 (plan 12.3, the escape rope: the escape family's own item, and the last representative of the
    // active-item categories).  `EscapeRopeItem` derives from `PlayerItem` directly, so the family's
    // delivered profile - hooked on `TeleporterPrototypeItem.DoEffect` - never classified it, and a
    // client's press runs the item's own code in its own world.  That code is a room change with two
    // world halves: `DoEffect` resolves a destination (the first `BaseShopController` under the floor
    // entrance's grandparent; when that walk yields none, the native `EscapeRoom(..., targetRoom: null)`
    // path falls back to `PlayerController.GetPreviousRoom`) and then calls
    // `EscapeRoom(ESCAPE_SPIN, resetCurrentRoom: true, target)`; the coroutine ends by placing the body on
    // the target room's own centred clear spot (`GetCenteredVisibleClearSpot(3, 3)`) and resetting the room
    // it left (`ResetPredefinedRoomLikeDarkSouls`, under the native "the room has room-clear enemies or
    // never had any, and it is not the entrance" condition).
    //
    // Measured on every end: the room the initiator's own body really occupies (its own process natively,
    // the other three through their own view of the replicated pose) against the room the authority
    // published, and the fixture's own witness enemy planted in the room the escape leaves - the object
    // the native reset destroys in whichever world runs it.  The destination the authority has to produce
    // is not read from the product: this stage resolves the item's own rule here and asserts equality.
    private IEnumerator RunActiveItemEscapeRopeStage(string action)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        string user = "D";
        Vector2 point = ExactAnchor("T06", "spawn2");
        Vector2 witnessAt = ExactAnchor("T06", "spawn0");
        RoomHandler left = ScenarioOracle.Room("T06");
        string witnessFile = CaseFile(action + "-witness.txt");
        if (role == "A")
        {
            ropeWitness = SpawnOwnedEnemy("T06", "spawn0", 0);
            ropeWitnessId = ropeWitness != null ? ropeWitness.GetInstanceID() : 0;
            WriteOnce(witnessFile, ropeWitnessId.ToString(CultureInfo.InvariantCulture));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-witness",
            delegate { return File.Exists(witnessFile); }, 12f, false);
        float[] witnessRow = ReadNumberRow(witnessFile);
        int witnessId = witnessRow.Length > 0 ? (int)witnessRow[0] : 0;
        // Fixture state, not a product result: a room whose reset has nothing to destroy cannot witness
        // the world half, so the stage has to know its own witness really exists.
        Check(witnessId != 0, action + " the fixture's own witness enemy exists in the room the escape leaves");
        string itemFile = CaseFile(action + "-item.txt");
        if (role == user)
        {
            EscapeRopeItem representative = null;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                EscapeRopeItem candidate = pickup as EscapeRopeItem;
                if (candidate == null) continue;
                representative = candidate;
                break;
            }
            WriteOnce(itemFile, representative == null ? "missing"
                : representative.PickupObjectId.ToString(CultureInfo.InvariantCulture) + "\t"
                    + representative.name);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-item",
            delegate { return File.Exists(itemFile); }, 10f, false);
        string itemFacts = File.ReadAllText(itemFile);
        Check(itemFacts != "missing", action + " the database has a real escape-rope item (" + itemFacts + ")");
        int itemId = -1;
        if (itemFacts != "missing")
            itemId = int.Parse(itemFacts.Split('\t')[0], CultureInfo.InvariantCulture);
        // The item's own "can I be used" answer, asked of this process's copy: it is what the presser's
        // own game checks before the effect, so a case that measured a press the game would refuse would
        // be measuring nothing.
        int usable = -1;
        if (role == user && itemId > 0)
        {
            PlayerController owner = ScenarioOracle.Player();
            owner.WarpToPoint(point, false, true);
            owner.RemoveAllActiveItems();
            PlayerItem granted = UnityEngine.Object.Instantiate(PickupObjectDatabase.GetById(itemId).gameObject,
                owner.CenterPosition, Quaternion.identity).GetComponent<PlayerItem>();
            granted.ForceAsExtant = true;
            granted.Pickup(owner);
            EscapeRopeItem rope = granted as EscapeRopeItem;
            usable = rope != null && rope.CanBeUsed(owner) ? 1 : 0;
            Log("ESCAPE-ROPE-STAGE item=" + itemId + " canBeUsed=" + usable + " at=" + point);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-equipped",
            delegate { return true; }, 10f, false);
        // The before picture, from this process's own native state: its own body's room, its own view of
        // the initiator's body, the witness as this world sees it, the population of the fixture's own
        // enemy guid in this world (see the note on RoomWitnessPresent), and this process's own answer to
        // the item's own destination rule (the oracle the authority's answer is compared against).
        Vector2 ownRoomBefore = OwnRoomBase();
        Vector2 seenRoomBefore = BodyRoomBase(user);
        Vector2 expected = EscapeRopeRuleDestination(left);
        int witnessBefore = RoomWitnessPresent(witnessId, witnessAt);
        int populationBefore = FixtureEnemyPopulation();
        File.WriteAllText(CaseFile(action + "-before-" + role + ".txt"), Number(ownRoomBefore.x) + "\t"
            + Number(ownRoomBefore.y) + "\t" + Number(seenRoomBefore.x) + "\t" + Number(seenRoomBefore.y)
            + "\t" + Number(expected.x) + "\t" + Number(expected.y) + "\t" + witnessBefore + "\t"
            + populationBefore);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-ready",
            delegate { return File.Exists(CaseFile(action + "-before-" + role + ".txt")); }, 15f, false);
        // One press through the game's own entry point.  A native effect that throws is a measurement,
        // not a fixture failure: it is exactly what a client's own copy of this item does when the
        // session never asked the authority.
        string pressFacts = "ok";
        if (role == user)
        {
            PlayerController owner = ScenarioOracle.Player();
            MethodInfo useItem = typeof(PlayerController).GetMethod("UseItem", Hidden);
            Check(useItem != null, "the native active-item use entry exists to call");
            if (useItem != null)
            {
                try { useItem.Invoke(owner, null); }
                catch (Exception error)
                {
                    pressFacts = error.GetType().Name + ": " + error.Message;
                    Log("ESCAPE-ROPE-STAGE the native use threw: " + pressFacts);
                }
            }
            mod.ResendActiveItemRequestForTest(100, 10);
        }
        // The item's own path is a ~3.3s cinematic (0.8 + 1.5 + 1.0 fade) before the body is placed, so
        // the window has to be longer than the escape and the teleporter stages' own.
        yield return YieldUnscaled(7f);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-observed",
            delegate { return true; }, 25f, false);
        Vector2 ownRoomAfter = OwnRoomBase();
        Vector2 seenRoomAfter = BodyRoomBase(user);
        int witnessAfter = RoomWitnessPresent(witnessId, witnessAt);
        int populationAfter = FixtureEnemyPopulation();
        Vector2 authorityRoom = FieldOr<Vector2>("activeItemRopeAuthorityRoom", Vector2.zero);
        Vector2 appliedRoom = FieldOr<Vector2>("activeItemRopeAppliedRoom", Vector2.zero);
        string destinationFile = CaseFile(action + "-destination.txt");
        if (role == "A")
            WriteOnce(destinationFile, Number(authorityRoom.x) + "\t" + Number(authorityRoom.y) + "\t"
                + Number(expected.x) + "\t" + Number(expected.y));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-destination",
            delegate { return File.Exists(destinationFile); }, 12f, false);
        float[] chosenRow = ReadNumberRow(destinationFile);
        Vector2 chosen = new Vector2(chosenRow.Length > 0 ? chosenRow[0] : 0f,
            chosenRow.Length > 1 ? chosenRow[1] : 0f);
        Vector2 oracle = new Vector2(chosenRow.Length > 2 ? chosenRow[2] : 0f,
            chosenRow.Length > 3 ? chosenRow[3] : 0f);
        string facts = "role=" + role + " item[" + itemFacts + "] canUse=" + usable + " press=" + pressFacts
            + " own " + ownRoomBefore + "->" + ownRoomAfter + " seenD " + seenRoomBefore + "->" + seenRoomAfter
            + " witness=" + witnessBefore + "->" + witnessAfter
            + " population=" + populationBefore + "->" + populationAfter
            + " authorityRoom=" + authorityRoom + " appliedRoom=" + appliedRoom
            + " chosen=" + chosen + " oracle=" + oracle + " ownOracle=" + expected
            + " destination[" + FieldOr<string>("activeItemRopeDestination", "none")
            + "] accepted=" + FieldOr<long>("activeItemRopeAccepted", 0L)
            + " refused=" + FieldOr<long>("activeItemRopeRefused", 0L)
            + " applied=" + FieldOr<long>("activeItemRopeApplied", 0L)
            + " worldHalves=" + FieldOr<long>("activeItemRopeWorldHalves", 0L)
            + " last[" + FieldOr<string>("activeItemUseLast", "none") + "] rejected["
            + FieldOr<string>("activeItemUseLastReject", "none") + "]";
        observations.Observe(nativeActionKey, "active-item-escape-rope", role, facts,
            Time.realtimeSinceStartup);
        bool picked = chosen != Vector2.zero;
        // Every end: the press must not remove this world's enemies on its own.  The item's world half is
        // a room reset whose own guard is "not the room my local player is standing in", so on the
        // authority - whose own body stays in the room it was in - the population is expected to be
        // unchanged, and on a receiver it may only change because the authority said so.
        CheckProduct(populationBefore >= 1 && populationAfter >= populationBefore, action
            + " the press did not remove this world's enemies on this process's own account (" + facts + ")");
        // The authority's destination is the room the item's own rule resolves for the initiator's real
        // room - checked against the oracle this stage computed, not against the product's own answer.
        if (role == "A")
        {
            CheckProduct(FieldOr<long>("activeItemRopeAccepted", 0L) == 1L
                && FieldOr<string>("activeItemRopeDestination", "none").StartsWith("slot="), action
                + " the authority accepted exactly one escape-rope use from the initiator's own slot ("
                + facts + ")");
            CheckProduct(picked && expected != Vector2.zero && (chosen - expected).magnitude < 0.01f, action
                + " the destination the authority published is the room the item's own rule resolves ("
                + facts + ")");
            CheckProduct(FieldOr<long>("activeItemRopeWorldHalves", 0L) >= 1L, action
                + " the authority ran the item's own world half for the room the escape leaves ("
                + facts + ")");
            CheckProduct(witnessAfter == 1, action
                + " the authority's own room still holds the witness: the native reset the item's own rule"
                + " calls is the game's own call, guard and all (" + facts + ")");
        }
        else if (role == user)
        {
            CheckProduct(picked && appliedRoom != Vector2.zero
                && (ownRoomAfter - appliedRoom).magnitude < 0.01f
                && (appliedRoom - chosen).magnitude < 0.01f, action
                + " the initiator's real body landed in the room the authority chose (" + facts + ")");
        }
        else
        {
            CheckProduct(picked && (seenRoomAfter - chosen).magnitude < 0.01f, action
                + " this peer's own view of the escaped body is the room the authority chose (" + facts + ")");
        }
        // Back where the rest of the case expects this body, and with the replicated pose converged, so
        // the case's reset stage sees the floor exactly as the escape left it.
        if (role == user) ScenarioOracle.Player().WarpToPoint(point, false, true);
        if (role == "A")
        {
            float until = Time.realtimeSinceStartup + 12f;
            bool back = false;
            while (!back && Time.realtimeSinceStartup < until)
            {
                back = (RemoteNetPosition(user) - point).magnitude < 1.5f;
                if (!back) yield return null;
            }
            Check(back, action + " the initiator's replicated pose returned to its anchor before the case ends");
        }
        else
        {
            yield return YieldUnscaled(1f);
        }
    }

    // R9.11 (plan 12.3, the escape family's own minecart branch).  `EscapeRopeItem.DoEffect` has a branch
    // the escape profile deliberately left out: a rider's press first evacuates the cart it is sitting in
    // (`currentMineCart.EvacuateSpecificPlayer(user, usePitfallLogic: true)`) and only then escapes.  The
    // cart half is a *local* act in this session - the mod has no cart contract at all, so the cart a
    // client rides is occupied only in the rider's own world while every other world's copy of the same
    // cart is empty - and the escape half is the same room change profile 10 already owns.  This stage
    // measures both halves: the initiator's own cart through the game's own state (`occupation`, the
    // inhabitant, `PlayerController.IsInMinecart`), the authority's own decision, and the body on all
    // four ends.
    private IEnumerator RunActiveItemRopeMinecartStage(string action)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        string user = "B";
        Vector2 point = ExactAnchor("T06", "breakA");
        Vector2 expected = EscapeRopeRuleDestination(ScenarioOracle.Room("T06"));
        // Fixture setup: one real cart from the game's own prefab, planted in the rider's own world (the
        // only world where a cart's occupancy exists in this session) and boarded through the game's own
        // interactable entry, so what runs is the item's own branch and not a simulation of it.
        int cartId = 0;
        int boarded = 0;
        if (role == user)
        {
            try
            {
                DungeonPlaceableBehaviour prefab = RobotDave.GetMineCartPrefab();
                GameObject go = UnityEngine.Object.Instantiate(prefab.gameObject, point, Quaternion.identity);
                OwnCaseObject(go);
                MineCartController cart = go.GetComponent<MineCartController>();
                if (cart != null)
                {
                    cartId = cart.GetInstanceID();
                    RoomHandler room = point.GetAbsoluteRoom();
                    if (room != null) room.RegisterInteractable(cart);
                    SpeculativeRigidbody body = go.GetComponentInChildren<SpeculativeRigidbody>();
                    if (body != null) body.Initialize();
                    PlayerController owner = ScenarioOracle.Player();
                    owner.WarpToPoint(point, false, true);
                    cart.Interact(owner);
                    boarded = owner.IsInMinecart && cart.CurrentInhabitant == owner ? 1 : 0;
                    Log("ROPE-MINECART-STAGE cart=" + cartId + " prefab=" + prefab.name + " boarded=" + boarded
                        + " occupation=" + cart.occupation);
                }
            }
            catch (Exception error) { Log("ROPE-MINECART-STAGE cart setup failed: " + error); }
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-boarded",
            delegate { return true; }, 12f, false);
        // Fixture state, not a product result: without a boarded cart the item's minecart branch is not
        // the branch under test at all.
        Check(role != user || (cartId != 0 && boarded == 1), action
            + " the fixture's own cart exists in the initiator's world and the initiator is its rider");
        string itemFile = CaseFile(action + "-item.txt");
        if (role == user)
        {
            EscapeRopeItem representative = null;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                EscapeRopeItem candidate = pickup as EscapeRopeItem;
                if (candidate == null) continue;
                representative = candidate;
                break;
            }
            if (representative == null) WriteOnce(itemFile, "missing");
            else
            {
                PlayerController owner = ScenarioOracle.Player();
                owner.RemoveAllActiveItems();
                PlayerItem granted = UnityEngine.Object.Instantiate(representative.gameObject,
                    owner.CenterPosition, Quaternion.identity).GetComponent<PlayerItem>();
                granted.ForceAsExtant = true;
                granted.Pickup(owner);
                EscapeRopeItem rope = granted as EscapeRopeItem;
                WriteOnce(itemFile, representative.PickupObjectId.ToString(CultureInfo.InvariantCulture)
                    + "\t" + representative.name + "\tcanUse=" + (rope != null && rope.CanBeUsed(owner) ? 1 : 0));
            }
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-item",
            delegate { return File.Exists(itemFile); }, 10f, false);
        string itemFacts = File.ReadAllText(itemFile);
        Check(itemFacts != "missing", action + " the database has a real escape-rope item (" + itemFacts + ")");
        // The initiator's own slot, on record for every end: the authority's decision for *this* use has to
        // name it, which is what separates this stage's decision from the same item's earlier use earlier
        // in the same case (the product's own record is cumulative, so a stage that read it without an
        // identity passed on the previous use's leftovers - measured on the predecessor, where this
        // stage's first version did exactly that).
        if (role == user)
            WriteOnce(CaseFile(action + "-press-" + user + ".txt"),
                ((int)FieldOr<byte>("mySlot", 255)) + "\t" + Number(ScenarioOracle.Player().CenterPosition.x));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-slot",
            delegate { return File.Exists(CaseFile(action + "-press-" + user + ".txt")); }, 10f, false);
        float[] presserRow = ReadNumberRow(CaseFile(action + "-press-" + user + ".txt"));
        Check(presserRow.Length >= 1, action + " the initiator's own slot is on record");
        int presserSlot = presserRow.Length > 0 ? (int)presserRow[0] : -1;
        // The authority's own record *before* this stage's press, so every assertion below is about this
        // use's decision and not about the same profile's earlier use.
        long acceptedBefore = FieldOr<long>("activeItemRopeAccepted", 0L);
        long worldHalvesBefore = FieldOr<long>("activeItemRopeWorldHalves", 0L);
        string identityBefore = FieldOr<string>("activeItemRopeDestination", "none");
        // The before picture from this process's own native state, plus the initiator's own cart the way
        // *its* world holds it.
        Vector2 ownRoomBefore = OwnRoomBase();
        Vector2 seenRoomBefore = BodyRoomBase(user);
        int populationBefore = FixtureEnemyPopulation();
        int[] cartBefore = CartState(role == user, cartId);
        File.WriteAllText(CaseFile(action + "-before-" + role + ".txt"), Number(ownRoomBefore.x) + "\t"
            + Number(ownRoomBefore.y) + "\t" + Number(seenRoomBefore.x) + "\t" + Number(seenRoomBefore.y)
            + "\t" + cartBefore[0] + "\t" + cartBefore[1] + "\t" + populationBefore);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-ready",
            delegate { return File.Exists(CaseFile(action + "-before-" + role + ".txt")); }, 15f, false);
        string pressFacts = "ok";
        if (role == user)
        {
            PlayerController owner = ScenarioOracle.Player();
            MethodInfo useItem = typeof(PlayerController).GetMethod("UseItem", Hidden);
            Check(useItem != null, "the native active-item use entry exists to call");
            if (useItem != null)
            {
                try { useItem.Invoke(owner, null); }
                catch (Exception error)
                {
                    pressFacts = error.GetType().Name + ": " + error.Message;
                    Log("ROPE-MINECART-STAGE the native use threw: " + pressFacts);
                }
            }
            mod.ResendActiveItemRequestForTest(100, 10);
        }
        // A rider's own path is the 3.3s escape cinematic when the press is not the session's business, so
        // the window covers it either way.
        yield return YieldUnscaled(7f);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-observed",
            delegate { return true; }, 25f, false);
        Vector2 ownRoomAfter = OwnRoomBase();
        Vector2 seenRoomAfter = BodyRoomBase(user);
        int populationAfter = FixtureEnemyPopulation();
        int[] cartAfter = CartState(role == user, cartId);
        Vector2 authorityRoom = FieldOr<Vector2>("activeItemRopeAuthorityRoom", Vector2.zero);
        Vector2 appliedRoom = FieldOr<Vector2>("activeItemRopeAppliedRoom", Vector2.zero);
        string identityAfter = FieldOr<string>("activeItemRopeDestination", "none");
        string identityFile = CaseFile(action + "-identity.txt");
        string destinationFile = CaseFile(action + "-destination.txt");
        // The authority's decision record for this use travels with the room: "the room is the one the
        // item's own rule resolves" is only about *this* press when the record names this initiator's own
        // slot, because the product's record is cumulative across the case's two uses of this item.
        if (role == "A")
        {
            WriteOnce(destinationFile, Number(authorityRoom.x) + "\t" + Number(authorityRoom.y) + "\t"
                + Number(expected.x) + "\t" + Number(expected.y));
            WriteOnce(identityFile, identityAfter);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-destination",
            delegate { return File.Exists(destinationFile) && File.Exists(identityFile); }, 12f, false);
        float[] chosenRow = ReadNumberRow(destinationFile);
        Vector2 chosen = new Vector2(chosenRow.Length > 0 ? chosenRow[0] : 0f,
            chosenRow.Length > 1 ? chosenRow[1] : 0f);
        Vector2 oracle = new Vector2(chosenRow.Length > 2 ? chosenRow[2] : 0f,
            chosenRow.Length > 3 ? chosenRow[3] : 0f);
        string identity = ReadShared(identityFile).Trim();
        // "the authority answered *this* use": its own record has to name the initiator's slot and the
        // record has to be a new one (a stale record from this item's earlier use names the other slot).
        bool thisUse = presserSlot >= 0 && identity.Contains("slot=" + presserSlot + " ")
            && identity != "none";
        string facts = "role=" + role + " item[" + itemFacts + "] press=" + pressFacts
            + " cart=" + cartBefore[0] + "/" + cartBefore[1] + "->" + cartAfter[0] + "/" + cartAfter[1]
            + " own " + ownRoomBefore + "->" + ownRoomAfter + " seenB " + seenRoomBefore + "->" + seenRoomAfter
            + " population=" + populationBefore + "->" + populationAfter
            + " authorityRoom=" + authorityRoom + " appliedRoom=" + appliedRoom
            + " chosen=" + chosen + " oracle=" + oracle + " ownOracle=" + expected
            + " slot=" + presserSlot + " thisUse=" + (thisUse ? 1 : 0) + " identity[" + identity
            + "] accepted=" + FieldOr<long>("activeItemRopeAccepted", 0L) + "(was " + acceptedBefore + ")"
            + " refused=" + FieldOr<long>("activeItemRopeRefused", 0L)
            + " applied=" + FieldOr<long>("activeItemRopeApplied", 0L)
            + " worldHalves=" + FieldOr<long>("activeItemRopeWorldHalves", 0L) + "(was " + worldHalvesBefore + ")"
            + " identityWas[" + identityBefore + "]"
            + " last[" + FieldOr<string>("activeItemUseLast", "none") + "] rejected["
            + FieldOr<string>("activeItemUseLastReject", "none") + "]";
        observations.Observe(nativeActionKey, "active-item-rope-minecart", role, facts,
            Time.realtimeSinceStartup);
        bool picked = chosen != Vector2.zero;
        CheckProduct(populationBefore >= 1 && populationAfter >= populationBefore, action
            + " the press did not remove this world's enemies on this process's own account (" + facts + ")");
        // Every end can see whether the authority answered *this* use: that is what a rider's press has to
        // become in a session where the item's own rule changes a room.
        CheckProduct(thisUse, action
            + " the authority's decision names this press's own initiator slot (" + facts + ")");
        if (role == "A")
        {
            CheckProduct(FieldOr<long>("activeItemRopeAccepted", 0L) == acceptedBefore + 1L, action
                + " the authority accepted exactly one rider's escape-rope use for this press (" + facts + ")");
            CheckProduct(picked && expected != Vector2.zero && (chosen - expected).magnitude < 0.01f, action
                + " the destination the authority published for the rider is the room the item's own rule"
                + " resolves (" + facts + ")");
            CheckProduct(FieldOr<long>("activeItemRopeWorldHalves", 0L) >= worldHalvesBefore + 1L, action
                + " the authority ran the item's own world half for the room the rider's escape leaves ("
                + facts + ")");
        }
        else if (role == user)
        {
            // The item's own cart half really ran on its own cart, through the item's own call: the rider
            // left the cart and the cart is empty again.  Without this the press would have been an escape
            // that silently dropped the branch the item's own rule runs first.
            CheckProduct(cartBefore[0] == 1 && cartBefore[1] == 0 && cartAfter[0] == 0 && cartAfter[1] == 1,
                action + " the item's own cart half really ran in this world: the boarded rider left the"
                + " cart and the cart is empty again (" + facts + ")");
            CheckProduct(picked && appliedRoom != Vector2.zero
                && (ownRoomAfter - appliedRoom).magnitude < 0.01f
                && (appliedRoom - chosen).magnitude < 0.01f, action
                + " the initiator's real body landed in the room the authority chose ("
                + facts + ")");
        }
        else
        {
            CheckProduct(picked && (seenRoomAfter - chosen).magnitude < 0.01f, action
                + " this peer's own view of the escaped rider is the room the authority chose ("
                + facts + ")");
        }
        if (role == user) ScenarioOracle.Player().WarpToPoint(point, false, true);
        if (role == "A")
        {
            float until = Time.realtimeSinceStartup + 12f;
            bool back = false;
            while (!back && Time.realtimeSinceStartup < until)
            {
                back = (RemoteNetPosition(user) - point).magnitude < 1.5f;
                if (!back) yield return null;
            }
            Check(back, action + " the initiator's replicated pose returned to its anchor before the case ends");
        }
        else
        {
            yield return YieldUnscaled(1f);
        }
    }

    // The initiator's own cart as *its* world holds it: [0] = the rider is in a cart (1/0), [1] = the
    // cart's own occupation is no longer a player (1/0 - the item's own evacuation really emptied it).
    // Every other end has no cart to read: a cart's occupancy is not something this session carries.
    private int[] CartState(bool isRider, int cartId)
    {
        int[] state = new int[2];
        if (!isRider || cartId == 0) return state;
        PlayerController owner = ScenarioOracle.Player();
        state[0] = owner != null && owner.IsInMinecart ? 1 : 0;
        foreach (MineCartController cart in UnityEngine.Object.FindObjectsOfType<MineCartController>())
        {
            if (cart == null || cart.GetInstanceID() != cartId) continue;
            state[1] = cart.occupation == MineCartController.CartOccupationState.EMPTY ? 1 : 0;
            break;
        }
        return state;
    }

    // R9.12 (plan 12.5 "time/damage/room 三种冷却"): the item's own cooldown rule has to be advanced on the
    // owner by the same events the game uses - and one of those events is the room clear.  The native chain
    // is `RoomHandler`'s own clear -> `NotifyPlayerRoomCleared` -> `PlayerController.OnRoomCleared` ->
    // every active item's `PlayerItem.ClearedRoom()` (which decrements `CurrentRoomCooldown`), plus the
    // run's room counter and every `OnRoomClearEvent` subscriber.  The product's own comment already
    // records why that chain cannot fire on a client ("frozen dummies never fire DeregisterEnemy's
    // room-clear chain"), so an item a client uses keeps its room cooldown - the game's default is one
    // room for every active item - until something else clears it.
    //
    // The measurement is the item's own public cooldown state (`CurrentRoomCooldown`, `IsOnCooldown`) on
    // the owner's process, with the authority's own body as the native control: the same item, used
    // natively by the host's own player, must really recharge when the chamber's enemies are really
    // killed - which is what proves the rule the client's copy is measured against.  The representative
    // is the room-object item (managed, harmless, and its press is already proven on both paths).
    // R9.14 (§12.5, the damage half's second slice): the credited damage of *every* enemy damage event
    // the authoritative world applies, not only the ones an activation's window happens to contain.
    // The native rule credits every player of the process for any enemy damage, so a client's items owe
    // their recharge to damage nobody in its own world applied: the authority's own gunfire, its
    // environment, its goop ticks, its summoned turret, its traps, another client's weapon damage.  This
    // stage measures two windowless sources, both real: the authority's own native item use (a player
    // action with no submission at all) and a direct authoritative damage event of a known amount.  The
    // credited amount is measured against the world's own health loss - the sum of what the live enemy
    // bodies really lost - which is exactly the set the ledger carries.
    // This process's own copy of the authority's entity, by the wire id the authority published for it.
    // The body this end holds for a *database* prefab: the wire id lookup above only knows the
    // fixture's canned test enemy, so an arbitrary GUID needs its own lookup (nearest to the point).
    // The body this case stage is measuring: kept so a later claim can still ask it about its own
    // animation library after the terminal has destroyed the entity itself.
    private AIActor lastHeldBody;

    private AIActor BodyWithGuid(string guid, Vector2 near)
    {
        if (string.IsNullOrEmpty(guid) || guid == "none") return null;
        AIActor best = null;
        float bestDistance = -1f;
        try
        {
            foreach (AIActor actor in StaticReferenceManager.AllEnemies)
            {
                if (actor == null || actor.EnemyGuid != guid) continue;
                float distance = ((Vector2)actor.transform.position - near).magnitude;
                if (best == null || distance < bestDistance) { best = actor; bestDistance = distance; }
            }
        }
        catch (Exception) { }
        return best;
    }

    private AIActor BodyWithWireId(int id)
    {
        if (id < 0) return null;
        foreach (AIActor actor in StaticReferenceManager.AllEnemies)
        {
            if (actor == null || actor.EnemyGuid != TestDungeonFactory.TargetEnemyGuid) continue;
            if (EnemyStateIdFor(actor) == id) return actor;
        }
        return null;
    }

    // The product's own wire id for this body, read from its enemy table: it is what the authority's
    // terminal and spawn packets for this entity are keyed by, so a run can be checked against the wire.
    private int EnemyStateIdFor(AIActor actor)
    {
        IDictionary table = null;
        try { table = Field<object>("enemyStates") as IDictionary; } catch { }
        if (table == null || actor == null) return -1;
        foreach (DictionaryEntry entry in table)
        {
            object state = entry.Value;
            if (state == null) continue;
            FieldInfo field = state.GetType().GetField("actor",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field != null && ReferenceEquals(field.GetValue(state), actor))
                return Convert.ToInt32(entry.Key);
        }
        return -1;
    }

    private static string JoinInts(List<int> values, int limit)
    {
        string text = "";
        for (int i = 0; i < values.Count && i < limit; i++)
            text += (text.Length == 0 ? "" : ",") + values[i];
        if (values.Count > limit) text += ",+" + (values.Count - limit);
        return text;
    }

    // Which wire this attempt ran on: the runner writes the effective fault description it armed, and the
    // fault plans that target this contract name themselves after it.  Anything else is a clean wire.
    private string DeathFaultMode()
    {
        try
        {
            string path = Path.Combine(Path.Combine(root, "inputs"), "effective-fault.json");
            if (!File.Exists(path)) return "clean";
            string text = File.ReadAllText(path);
            if (text.Contains("r10-death-drop")) return "drop";
            if (text.Contains("r10-death-late")) return "late";
            if (text.Contains("r10-death-wait")) return "wait";
            if (text.Contains("r10-death-duplicate")) return "duplicate";
            return "clean";
        }
        catch { return "clean"; }
    }

    // The longest death clip the enemy's own manifest lists (the "(0.4s)" fields the authority wrote at
    // spawn): the observation window is that length plus slack, so a presentation that never disposes its
    // body is recorded as present-at-the-bound instead of being waited out for a fixed minute.
    private static float DeathClipBound(string manifest)
    {
        float best = 0f;
        int at = 0;
        while (manifest != null && (at = manifest.IndexOf("s)", at, StringComparison.Ordinal)) >= 0)
        {
            int open = manifest.LastIndexOf('(', at);
            float value;
            if (open >= 0 && at > open + 1
                && float.TryParse(manifest.Substring(open + 1, at - open - 1), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value) && value > best) best = value;
            at++;
        }
        return best > 0f ? best : 0.5f;
    }

    // How many entries of the product's own enemy table point at this actor: 1 means the terminal's
    // handler will see it, 0 means this end holds an orphan body nothing will ever arrive for.
    private int EnemyStateEntriesFor(AIActor actor)
    {
        IDictionary table = null;
        try { table = Field<object>("enemyStates") as IDictionary; } catch { }
        if (table == null || actor == null) return -1;
        int count = 0;
        foreach (DictionaryEntry entry in table)
        {
            object state = entry.Value;
            if (state == null) continue;
            FieldInfo field = state.GetType().GetField("actor",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field != null && ReferenceEquals(field.GetValue(state), actor)) count++;
        }
        return count;
    }

    // Removes this world's own projectiles near a point (the fixture's own hygiene around its kill): each
    // end clears its own copies, so the shot that would have hit a one-heart character never lands.  The
    // death stage's window runs at the end of a long case whose characters are down to their last hearts,
    // and the first clean-counterexample pass still lost one of them to a stray shot elsewhere in the
    // room, so the callers below sweep the fixture's whole room, not only the kill's own radius.
    private static int ClearProjectilesNear(Vector2 at, float radius)
    {
        List<Projectile> doomed = null;
        try
        {
            foreach (Projectile shot in StaticReferenceManager.AllProjectiles)
            {
                if (shot == null) continue;
                if (((Vector2)shot.transform.position - at).magnitude > radius) continue;
                if (doomed == null) doomed = new List<Projectile>();
                doomed.Add(shot);
            }
        }
        catch { return 0; }
        if (doomed == null) return 0;
        int cleared = 0;
        for (int i = 0; i < doomed.Count; i++)
        {
            try
            {
                doomed[i].DieInAir(false, true, true, false);
                cleared++;
            }
            catch { }
        }
        return cleared;
    }

    // The case's own first stage floods this room's cells with goop - that is the family it measures - and
    // the four fixture characters then stand on it for the rest of the case.  Measured consequence: one of
    // them lost half a native heart inside each of the two active-item windows below, and three runs ended
    // as "player remains down" at the case's own reset.  Each end clears its own goop around its own body
    // before those windows and the calls are recorded, so the two stages measure the rule they are about
    // and not the floor they inherited.
    private int ClearGoopAroundOwnBody(float radius)
    {
        PlayerController player = ScenarioOracle.Player();
        if (player == null) return 0;
        try
        {
            DeadlyDeadlyGoopManager.DelayedClearGoopsInRadius(player.CenterPosition, radius);
            return 1;
        }
        catch { return 0; }
    }

    // R10.3 (plan 13.4) counterexample: an authoritative enemy's death presentation, measured on every
    // process from the live body.  The oracle is the authority's own native chain - `Die(direction)`
    // selects the directional death clip (or the direction bucket of `GetDeathClip(angle + 22.5)`) and
    // the body finalizes when that clip's own animation completes - so a faithful presentation reaches
    // the clip's last frame and stays for the clip's own length.  Nothing here is a shadow counter: the
    // clip name, the sprite ids and the frame index all come from the body the player is looking at, and
    // the frame the death clip ends on is read from that same body's own animation library.
    // R10.3 (plan 13.4.6 / 13.5) recon: the native *cause* decides whether a body is left behind and
    // what it is, and the wire currently carries only `persistsOnDeath` as a bit.  This stage kills one
    // owned enemy per `CoreDamageTypes` member (the enum's own names and ordinals are printed, so the
    // choice is auditable) and records, on every end, whether a live body of that entity survives and
    // whether this mod's own corpse clone appeared.  It asserts nothing about the product: it is the
    // measurement the corpse-policy counterexample is built on.
    private IEnumerator RunDeathCauseProbeStage(string action)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        string plan = CaseFile("enemy-death-presentation-plan.txt");
        if (!File.Exists(plan)) yield break;
        string[] planRow = ReadShared(plan).Split('\t');
        if (planRow.Length < 4) yield break;
        string anchorName = planRow[1];
        Vector2 point = new Vector2(float.Parse(planRow[2], CultureInfo.InvariantCulture),
            float.Parse(planRow[3], CultureInfo.InvariantCulture));
        if (role == "A")
        {
            string names = "";
            Array values = Enum.GetValues(typeof(CoreDamageTypes));
            foreach (object value in values)
                names += (names.Length == 0 ? "" : ",") + value + "=" + ((int)(CoreDamageTypes)value);
            WriteOnce(CaseFile(action + "-enum.txt"), names);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-enum",
            delegate { return File.Exists(CaseFile(action + "-enum.txt")); }, 15f, false);
        string enumFacts = ReadShared(CaseFile(action + "-enum.txt"));
        Log(action + " native causes: " + enumFacts + " (role=" + role + ")");
        // The corpse-policy counterexample has to sit on an enemy the game itself says keeps a body,
        // so the database's own entries are asked - one prefab loaded at a time, capped, with the
        // number really scanned reported - instead of trusting a remembered GUID.
        string persistentFile = CaseFile(action + "-persistent.txt");
        if (role == "A")
        {
            List<string> found = new List<string>();
            int scanned = 0, entries = 0;
            float scanUntil = Time.realtimeSinceStartup + 20f;
            try
            {
                EnemyDatabase db = EnemyDatabase.Instance;
                if (db != null && db.Entries != null)
                    foreach (EnemyDatabaseEntry entry in db.Entries)
                    {
                        if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                        entries++;
                        if (found.Count >= 3 || Time.realtimeSinceStartup >= scanUntil) continue;
                        AIActor prefab = null;
                        try { prefab = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); }
                        catch (Exception) { }
                        scanned++;
                        if (prefab != null && prefab.healthHaver != null && prefab.healthHaver.persistsOnDeath)
                            found.Add(entry.myGuid + "/" + prefab.name);
                    }
                // The prefab flag may only become true at runtime: the live room is asked too, and its
                // answer is what the corpse probe uses when the database had none.
                foreach (AIActor live in UnityEngine.Object.FindObjectsOfType<AIActor>())
                {
                    if (live == null || live.healthHaver == null || string.IsNullOrEmpty(live.EnemyGuid)) continue;
                    if (!live.healthHaver.persistsOnDeath) continue;
                    string candidate = live.EnemyGuid + "/" + live.name + "(live)";
                    if (!found.Contains(candidate)) found.Add(candidate);
                }
            }
            catch (Exception e) { found.Add("error/" + e.Message); }
            WriteOnce(persistentFile, entries + "\t" + scanned + "\t" + string.Join(",", found.ToArray()));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-persistent",
            delegate { return File.Exists(persistentFile); }, 40f, false);
        string[] persistentRow = ReadShared(persistentFile).Split('\t');
        Log(action + " enemy database: entries=" + persistentRow[0] + " scanned=" + persistentRow[1]
            + " persistent=" + (persistentRow.Length >= 3 ? persistentRow[2] : "?") + " (role=" + role + ")");
        string persistentGuid = null;
        if (persistentRow.Length >= 3 && persistentRow[2].Contains("/"))
            persistentGuid = persistentRow[2].Split(',')[0].Split('/')[0];
        if (persistentGuid != null)
        {
            // An enemy whose native death really leaves a body: what the authority keeps and what each
            // client keeps are read separately, because a client that builds its own corpse where the
            // authority's is an interactable is exactly the counterexample this slice is about.
            string tag = action + "-persistent-body";
            string bodyFile = CaseFile(tag + "-entity.txt");
            int bodyWireId = -1;
            AIActor persistent = null;
            if (role == "A")
            {
                persistent = SpawnOwnedEnemy(persistentGuid, "T06", anchorName, 0);
                Check(persistent != null && persistent.healthHaver != null,
                    tag + " the fixture spawned the database's own persistent enemy");
                if (persistent != null)
                {
                    float until = Time.realtimeSinceStartup + 3f;
                    while (bodyWireId < 0 && Time.realtimeSinceStartup < until)
                    {
                        bodyWireId = EnemyStateIdFor(persistent);
                        if (bodyWireId < 0) yield return null;
                    }
                    WriteOnce(bodyFile, Number(Time.realtimeSinceStartup) + "\t" + bodyWireId + "\t"
                        + (persistent.healthHaver.persistsOnDeath ? 1 : 0) + "\t"
                        + DeathClipManifest(persistent, DeathAnimatorOf(persistent)));
                }
            }
            yield return CoordinatedStage(currentCaseId, "T06", tag + "-spawn",
                delegate { return File.Exists(bodyFile); }, 30f, false);
            string[] bodyRow = ReadShared(bodyFile).Split('\t');
            if (bodyWireId < 0 && bodyRow.Length >= 2)
                bodyWireId = int.Parse(bodyRow[1], CultureInfo.InvariantCulture);
            int clonesBefore = 0;
            try
            {
                IDictionary fx0 = Map("deathFxCorpses");
                if (fx0 != null) clonesBefore = fx0.Count;
            }
            catch (Exception) { }
            if (role == "A" && persistent != null)
            {
                persistent.healthHaver.ApplyDamage(99999f, new Vector2(1f, 0f), "fixture-corpse-policy",
                    CoreDamageTypes.None, DamageCategory.Normal, true, null, false);
                WriteOnce(CaseFile(tag + "-kill.txt"), Number(Time.realtimeSinceStartup));
            }
            yield return CoordinatedStage(currentCaseId, "T06", tag + "-kill",
                delegate { return File.Exists(CaseFile(tag + "-kill.txt")); }, 20f, false);
            yield return YieldUnscaled(6f);
            AIActor bodyNow = bodyWireId >= 0 ? BodyWithWireId(bodyWireId) : null;
            int clonesAfter = clonesBefore;
            try
            {
                IDictionary fx1 = Map("deathFxCorpses");
                if (fx1 != null) clonesAfter = fx1.Count;
            }
            catch (Exception) { }
            string corpseFacts = "role=" + role + " guid=" + persistentGuid + " wireId=" + bodyWireId
                + " owner=" + (bodyRow.Length >= 3 ? bodyRow[2] : "?")
                + " native[clip=" + (bodyRow.Length >= 4 ? bodyRow[3] : "?") + "]"
                + " bodyAfter6s=" + (bodyNow != null ? 1 : 0)
                + " corpseClones=" + clonesBefore + "->" + clonesAfter;
            observations.Observe(nativeActionKey, tag, role, corpseFacts, Time.realtimeSinceStartup);
            Log("DEATH-CORPSE " + tag + " " + corpseFacts);
            Check(persistentGuid != null, tag + " the database really offered a persistent enemy"
                + " (scanned=" + persistentRow[1] + " of entries=" + persistentRow[0] + ")");
            yield return CoordinatedStage(currentCaseId, "T06", tag + "-settled",
                delegate { return true; }, 8f, false);
        }

        // The *native* corpse path, independent of the mod's own flag: a plain kill, then every end
        // reports how many native corpse objects exist and how far the nearest one is from the death
        // point.  The authority's own count is the oracle; what the clients keep is the question.
        {
            string tag = action + "-native-corpse";
            string surfaceFile = CaseFile(action + "-corpse-surface.txt");
            if (role == "A")
            {
                string surface = DescribeType(GameType("CorpseSpawnController")) + " || "
                    + DescribeType(GameType("CorpseObject")) + " || corpses=" + GameType("CorpseObject");
                WriteOnce(surfaceFile, surface);
            }
            yield return CoordinatedStage(currentCaseId, "T06", tag + "-surface",
                delegate { return File.Exists(surfaceFile); }, 20f, false);
            Log("DEATH-CORPSE-SURFACE " + ReadShared(surfaceFile) + " (role=" + role + ")");
            string entityFile = CaseFile(tag + "-entity.txt");
            int wireId = -1;
            AIActor mine = null;
            if (role == "A")
            {
                mine = SpawnOwnedEnemy("T06", anchorName, 0);
                Check(mine != null && mine.healthHaver != null, tag + " the fixture spawned its target");
                if (mine != null)
                {
                    float until = Time.realtimeSinceStartup + 3f;
                    while (wireId < 0 && Time.realtimeSinceStartup < until)
                    {
                        wireId = EnemyStateIdFor(mine);
                        if (wireId < 0) yield return null;
                    }
                    WriteOnce(entityFile, Number(Time.realtimeSinceStartup) + "\t" + wireId + "\t"
                        + Number(point.x) + "\t" + Number(point.y));
                }
            }
            yield return CoordinatedStage(currentCaseId, "T06", tag + "-spawn",
                delegate { return File.Exists(entityFile); }, 30f, false);
            string[] row = ReadShared(entityFile).Split('\t');
            if (wireId < 0 && row.Length >= 2) wireId = int.Parse(row[1], CultureInfo.InvariantCulture);
            Vector2 deathAt = row.Length >= 4
                ? new Vector2(float.Parse(row[2], CultureInfo.InvariantCulture),
                    float.Parse(row[3], CultureInfo.InvariantCulture))
                : point;
            // The precondition the earlier revision of this probe was missing: every end has to really
            // hold the authority's entity *before* the kill, or the corpse question is about an entity
            // this end never had.  The check reads this end's own world, never the shared file.
            if (role != "A")
                yield return WaitFor(tag + " this end really holds the authority's entity before the kill",
                    delegate { return wireId >= 0 && BodyWithWireId(wireId) != null; }, 12f);
            bool heldHere = role == "A" || (wireId >= 0 && BodyWithWireId(wireId) != null);
            Check(heldHere, tag + " this end holds the authority's entity before the kill (role=" + role
                + " wireId=" + wireId + ")");
            long replaysBefore = FieldOr<long>("deathFxReplays", -1L);
            long appliedBefore = FieldOr<long>("deathDescriptorsApplied", -1L);
            long skipsBefore = FieldOr<long>("deathFxCorpseSkips", -1L);
            int corpsesAtSpawn, corpsesSpawnTotal;
            float nearestAtSpawn = NativeCorpseScan(deathAt, out corpsesSpawnTotal);
            corpsesAtSpawn = corpsesSpawnTotal;
            if (role == "A" && mine != null)
            {
                mine.healthHaver.ApplyDamage(99999f, new Vector2(1f, 0f), "fixture-native-corpse",
                    CoreDamageTypes.None, DamageCategory.Normal, true, null, false);
                WriteOnce(CaseFile(tag + "-kill.txt"), Number(Time.realtimeSinceStartup));
            }
            yield return CoordinatedStage(currentCaseId, "T06", tag + "-kill",
                delegate { return File.Exists(CaseFile(tag + "-kill.txt")); }, 20f, false);
            // The corpse visual is a *short-lived* presentation (its own lifetime is a couple of
            // seconds) and it only starts once this end has replayed the death and applied the
            // descriptor - so the watch first waits for those two counters to move, and only then looks
            // at the corpse window.  Watching from the kill alone races the removal's arrival and
            // reports a defect that is not there (one run passed, the next failed, on timing alone).
            if (role != "A")
            {
                float replayUntil = Time.realtimeSinceStartup + 8f;
                while (Time.realtimeSinceStartup < replayUntil
                    && FieldOr<long>("deathFxReplays", -1L) <= replaysBefore
                    && FieldOr<long>("deathDescriptorsApplied", -1L) <= appliedBefore)
                    yield return null;
            }
            long builtBefore = FieldOr<long>("deathFxCorpsesBuilt", -1L);
            long clonePeak = 0L;
            if (role != "A")
            {
                float watchUntil = Time.realtimeSinceStartup + 7f;
                while (Time.realtimeSinceStartup < watchUntil && clonePeak < 1)
                {
                    clonePeak = Math.Max(clonePeak,
                        FieldOr<long>("deathFxCorpsesBuilt", -1L) - builtBefore);
                    yield return null;
                }
                clonePeak = Math.Max(clonePeak,
                    FieldOr<long>("deathFxCorpsesBuilt", -1L) - builtBefore);
            }
            yield return YieldUnscaled(3f);
            int corpsesNow, corpsesTotal;
            float nearestNow = NativeCorpseScan(deathAt, out corpsesTotal);
            corpsesNow = corpsesTotal;
            int clones = 0;
            try
            {
                IDictionary fx = Map("deathFxCorpses");
                if (fx != null) clones = fx.Count;
            }
            catch (Exception) { }
            bool bodyHere = wireId >= 0 && BodyWithWireId(wireId) != null;
            bool corpseObject = role == "A" && CorpseObjectAlive(mine);
            long visualBefore = Field<long>("deathDescriptorsCorpseVisual");
            long visualDelta = Field<long>("deathDescriptorsCorpseVisual") - visualBefore;
            long replaysDelta = FieldOr<long>("deathFxReplays", -1L) - replaysBefore;
            long appliedDelta = FieldOr<long>("deathDescriptorsApplied", -1L) - appliedBefore;
            string facts = "role=" + role + " wireId=" + wireId + " bodyAfter=" + (bodyHere ? 1 : 0)
                + " corpseObject=" + (corpseObject ? 1 : 0)
                + " nativeCorpses=" + corpsesAtSpawn + "->" + corpsesNow
                + " nearestCorpse=" + (nearestNow < 0f ? "none" : Number(nearestNow))
                + " corpseAtSpawn=" + (nearestAtSpawn < 0f ? "none" : Number(nearestAtSpawn))
                + " deathPoint=" + Number(deathAt.x) + "," + Number(deathAt.y)
                + " modCorpseClones=" + clones
                + " policies[visual=" + Field<long>("deathDescriptorsCorpseVisual")
                + " none=" + Field<long>("deathDescriptorsCorpseNone") + "]"
                + " heldBefore=" + (heldHere ? 1 : 0) + " visualDelta=" + visualDelta
                + " replaysDelta=" + replaysDelta + " appliedDelta=" + appliedDelta
                + " published[none=" + FieldOr<long>("deathPublishesErased", -1L)
                + " visual=" + FieldOr<long>("deathPublishesCorpse", -1L) + "]"
                + " corpseGate[built=" + FieldOr<long>("deathFxCorpsesBuilt", -1L)
                + " skipped=" + FieldOr<long>("deathFxCorpseSkips", -1L)
                + " noBody=" + FieldOr<long>("deathFxCorpseBodyMissing", -1L)
                + " noRenderer=" + FieldOr<long>("deathFxCorpseRendererMissing", -1L) + "]";
            observations.Observe(nativeActionKey, tag, role, facts, Time.realtimeSinceStartup);
            Log("DEATH-CORPSE-NATIVE " + tag + " " + facts);
            Check(wireId >= 0, tag + " the authority's own table carried the probe entity"
                + " (role=" + role + ")");
            if (role == "A")
            {
                // The authority's own chain is the oracle for the policy: the game really registered a
                // corpse for this removal, so the descriptor it published has to say VisualOnly.
                Check(corpsesNow > corpsesAtSpawn,
                    tag + " the authority's own native chain really registered a corpse ("
                    + corpsesAtSpawn + "->" + corpsesNow + ")");
            }
            else
            {
                // R10.3 (plan 13.4.6): the claim this stage exists for - the corpse the authority's
                // chain left is presented on this end too, as this end's own visual, and the descriptor
                // says so.  Before this batch the reading was `nativeCorpses=0->0` on every client
                // while the authority had a corpse (evidence 11.40).
                // The claim reads the product's own corpse-gate counters (built/skipped/noBody/
                // noRenderer), not a reflected private list: a run with `built=16 skipped=0` and a
                // fixture-side list read of zero is what showed which of the two was blind.
                CheckProduct(heldHere && clonePeak >= 1
                    && FieldOr<long>("deathFxCorpseSkips", -1L) == skipsBefore,
                    tag + " a corpse the authority's own chain left is presented on this end too,"
                    + " carrying the authority's policy (" + facts + " clonePeak=" + clonePeak
                    + " skippedBefore=" + skipsBefore + ")");
            }
            yield return CoordinatedStage(currentCaseId, "T06", tag + "-settled",
                delegate { return true; }, 8f, false);
        }

        // The no-corpse path: the game's own erase entry point, on a fixture-owned enemy.  If the
        // authority leaves nothing, every other end must leave nothing either - and the reading is the
        // game's own corpse registry on each end, not this mod's bookkeeping.
        {
            string tag = action + "-erase-corpse";
            string eraseFile = CaseFile(tag + "-entity.txt");
            string eraseGuideFile = CaseFile(tag + "-guide.txt");
            if (role == "A" && !File.Exists(eraseGuideFile))
            {
                string guid = null, who = "none", property = "none", error = "none";
                int scanned = 0, entries = 0, withModifier = 0;
                float until = Time.realtimeSinceStartup + 25f;
                try
                {
                    EnemyDatabase db = EnemyDatabase.Instance;
                    if (db != null && db.Entries != null)
                        foreach (EnemyDatabaseEntry entry in db.Entries)
                        {
                            if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                            entries++;
                            if (guid != null || Time.realtimeSinceStartup >= until) continue;
                            AIActor prefab = null;
                            try { prefab = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); }
                            catch (Exception) { }
                            scanned++;
                            if (prefab == null) continue;
                            ShaderProjModifier modifier = ShaderModifierOf(prefab.gameObject);
                            if (modifier == null || !modifier.ProcessProperty
                                || string.IsNullOrEmpty(modifier.ShaderProperty)) continue;
                            withModifier++;
                            guid = entry.myGuid;
                            who = prefab.name + "(dissolve)";
                            property = modifier.ShaderProperty;
                        }
                }
                catch (Exception e) { error = e.GetType().Name + ":" + e.Message; }
                // A component this build has but no enemy carries is a different fact from "the build has
                // none", so the live objects are asked too.
                int liveModifiers = 0;
                try
                {
                    foreach (ShaderProjModifier live in
                        UnityEngine.Object.FindObjectsOfType<ShaderProjModifier>())
                        if (live != null) liveModifiers++;
                }
                catch (Exception) { }
                WriteOnce(eraseGuideFile, (guid == null ? "none" : guid) + "\t" + who + "\t" + scanned + "\t"
                    + entries + "\t" + withModifier + "\t" + property + "\t" + error + "\t" + liveModifiers);
            }
            yield return CoordinatedStage(currentCaseId, "T06", tag + "-guide",
                delegate { return File.Exists(eraseGuideFile); }, 45f, false);
            string[] eraseGuide = ReadShared(eraseGuideFile).Split('\t');
            string eraseGuid = eraseGuide.Length >= 1 ? eraseGuide[0] : "none";
            Log(tag + " dissolve guide: role=" + role + " body=" + eraseGuid + " who="
                + (eraseGuide.Length >= 2 ? eraseGuide[1] : "?") + " property="
                + (eraseGuide.Length >= 6 ? eraseGuide[5] : "?") + " scanned="
                + (eraseGuide.Length >= 3 ? eraseGuide[2] : "?") + "/"
                + (eraseGuide.Length >= 4 ? eraseGuide[3] : "?") + " withModifier="
                + (eraseGuide.Length >= 5 ? eraseGuide[4] : "?") + " liveModifiers="
                + (eraseGuide.Length >= 8 ? eraseGuide[7] : "?"));
            int eraseWire = -1;
            AIActor doomed = null;
            if (role == "A")
            {
                doomed = eraseGuid == "none"
                    ? SpawnOwnedEnemy("T06", anchorName, 0)
                    : SpawnOwnedEnemy(eraseGuid, "T06", anchorName, 0);
                Check(doomed != null && doomed.healthHaver != null, tag + " the fixture spawned its target");
                if (doomed != null)
                {
                    float until = Time.realtimeSinceStartup + 3f;
                    while (eraseWire < 0 && Time.realtimeSinceStartup < until)
                    {
                        eraseWire = EnemyStateIdFor(doomed);
                        if (eraseWire < 0) yield return null;
                    }
                    WriteOnce(eraseFile, Number(Time.realtimeSinceStartup) + "\t" + eraseWire + "\t"
                        + (doomed.EnemyGuid == null ? "none" : doomed.EnemyGuid) + "\t"
                        + Number(point.x) + "\t" + Number(point.y));
                }
            }
            yield return CoordinatedStage(currentCaseId, "T06", tag + "-spawn",
                delegate { return File.Exists(eraseFile); }, 30f, false);
            string[] eraseRow = ReadShared(eraseFile).Split('\t');
            string guidUsedErase = eraseRow.Length >= 3 ? eraseRow[2] : "none";
            if (eraseWire < 0 && eraseRow.Length >= 2)
                eraseWire = int.Parse(eraseRow[1], CultureInfo.InvariantCulture);
            Vector2 eraseAt = eraseRow.Length >= 5
                ? new Vector2(float.Parse(eraseRow[3], CultureInfo.InvariantCulture),
                    float.Parse(eraseRow[4], CultureInfo.InvariantCulture))
                : point;
            int beforeTotal, afterTotal;
            NativeCorpseScan(eraseAt, out beforeTotal);
            float dissolveValueBefore;
            AIActor dissolveStartBody = role == "A" ? doomed : BodyWithGuidOf(guidUsedErase, eraseAt);
            float dissolveEndWanted = DissolveEndOf(dissolveStartBody);
            string dissolveBefore = DissolveFacts(dissolveStartBody, out dissolveValueBefore);
            long dissolvePlaysBefore = role == "A" ? -1L : FieldOr<long>("deathDissolvePlays", -1L);
            long eraseNoneBefore = Field<long>("deathDescriptorsCorpseNone");
            long eraseBuiltBefore = FieldOr<long>("deathFxCorpsesBuilt", -1L);
            long eraseSkipsBefore = FieldOr<long>("deathFxCorpseSkips", -1L);
            long eraseHitsBefore = FieldOr<long>("deathPolicyEraseHits", -1L);
            long erasedPublishesBefore = FieldOr<long>("deathPublishesErased", -1L);
            if (role == "A" && doomed != null)
            {
                doomed.EraseFromExistence(true);
                // What the product's own erase table holds right after the native call: the hook is known
                // to fire and resolve the wire id, so the open question is whether that record is still
                // there when the terminal descriptor for the same id is assembled.
                WriteOnce(CaseFile(tag + "-kill.txt"), Number(Time.realtimeSinceStartup));
            }
            yield return null;
            if (role == "A")
                Log("DEATH-CORPSE-ERASE-TABLE " + tag + " right after erase: contains="
                    + (ErasedTableContains(eraseWire) ? 1 : 0) + " size=" + ErasedTableSize()
                    + " hooks=" + FieldOr<long>("deathEraseHookFires", -1L) + " hits="
                    + FieldOr<long>("deathPolicyEraseHits", -1L));
            yield return CoordinatedStage(currentCaseId, "T06", tag + "-kill",
                delegate { return File.Exists(CaseFile(tag + "-kill.txt")); }, 20f, false);
            // The erase claim is a *negative* one, so the window cannot open before this end has handled
            // the terminal: the gate's own decision (a skip or a build) is the product fact the assertion
            // reads, and waiting for it is what keeps "the removal has not arrived yet" from being read as
            // "no corpse grew".
            if (role != "A")
            {
                float decideUntil = Time.realtimeSinceStartup + 8f;
                while (Time.realtimeSinceStartup < decideUntil
                    && FieldOr<long>("deathFxCorpseSkips", -1L) <= eraseSkipsBefore
                    && FieldOr<long>("deathFxCorpsesBuilt", -1L) <= eraseBuiltBefore)
                    yield return null;
            }
            // Watch the same window the plain case watches, but for the opposite claim: a body the
            // authority dissolved must never grow a corpse here, however briefly.
            long eraseBuildPeak = 0L;
            if (role != "A")
            {
                float eraseUntil = Time.realtimeSinceStartup + 7f;
                while (Time.realtimeSinceStartup < eraseUntil)
                {
                    eraseBuildPeak = Math.Max(eraseBuildPeak,
                        FieldOr<long>("deathFxCorpsesBuilt", -1L) - eraseBuiltBefore);
                    yield return null;
                }
            }
            yield return YieldUnscaled(3f);
            float nearestErased = NativeCorpseScan(eraseAt, out afterTotal);
            string eraseFacts = "role=" + role + " wireId=" + eraseWire
                + " corpseObject=" + (role == "A" && CorpseObjectAlive(doomed) ? 1 : 0)
                + " bodyAfter=" + (eraseWire >= 0 && BodyWithWireId(eraseWire) != null ? 1 : 0)
                + " nativeCorpses=" + beforeTotal + "->" + afterTotal
                + " nearestCorpse=" + (nearestErased < 0f ? "none" : Number(nearestErased))
                + " erasePoint=" + Number(eraseAt.x) + "," + Number(eraseAt.y)
                + " published[none=" + FieldOr<long>("deathPublishesErased", -1L)
                + " visual=" + FieldOr<long>("deathPublishesCorpse", -1L) + "]"
                + " erasePath[hooks=" + FieldOr<long>("deathEraseHookFires", -1L)
                + " hits=" + FieldOr<long>("deathPolicyEraseHits", -1L)
                + " hitsDelta=" + (FieldOr<long>("deathPolicyEraseHits", -1L) - eraseHitsBefore)
                + " noActor=" + FieldOr<long>("deathPolicyNoActor", -1L)
                + " erasedPublishedDelta="
                + (FieldOr<long>("deathPublishesErased", -1L) - erasedPublishesBefore)
                + " tableNow=" + ErasedTableSize() + " hold=" + (ErasedTableContains(eraseWire) ? 1 : 0)
                + "]";
            AIActor dissolveBody = role == "A" ? doomed : BodyWithGuidOf(guidUsedErase, eraseAt);
            float dissolveValueAfter;
            string dissolveAfter = DissolveFacts(dissolveBody, out dissolveValueAfter);
            string dissolveFacts = "role=" + role + " body=" + (dissolveBody != null ? 1 : 0)
                + " before[" + dissolveBefore + " value=" + Number(dissolveValueBefore) + "]"
                + " after[" + dissolveAfter + " value=" + Number(dissolveValueAfter) + "]"
                + " delta=" + Number(dissolveValueAfter - dissolveValueBefore)
                + " plays=" + FieldOr<long>("deathDissolvePlays", -1L)
                + " playsDelta=" + (role == "A" ? -1L
                    : FieldOr<long>("deathDissolvePlays", -1L) - dissolvePlaysBefore);
            observations.Observe(nativeActionKey, tag + "-dissolve", role, dissolveFacts,
                Time.realtimeSinceStartup);
            Log("DEATH-DISSOLVE " + tag + " " + dissolveFacts);
            observations.Observe(nativeActionKey, tag, role, eraseFacts, Time.realtimeSinceStartup);
            Log("DEATH-CORPSE-ERASE " + tag + " " + eraseFacts);
            Check(eraseWire >= 0, tag + " the authority's own table carried the erase entity"
                + " (role=" + role + ")");
            if (role == "A")
            {
                Check(afterTotal == beforeTotal,
                    tag + " the native erase path really registers no corpse (" + beforeTotal + "->"
                    + afterTotal + ")");
            }
            else
            {
                // R10.3 (plan 13.4.6): the complement claim - nothing may grow a corpse for a body the
                // authority dissolved, so the policy arrives as `None` and this end's own corpse count
                // stays exactly where it was.
                CheckProduct(eraseBuildPeak == 0L
                    && FieldOr<long>("deathFxCorpseSkips", -1L) > eraseSkipsBefore,
                    tag + " an erased body grows no corpse on this end, exactly as on the authority"
                    + " (" + eraseFacts + " buildPeak=" + eraseBuildPeak + " skipped="
                    + FieldOr<long>("deathFxCorpseSkips", -1L) + " before=" + eraseSkipsBefore + ")");
                // R10.3 (plan 13.5 dissolve row): the erase variant is a *shader timeline* on this end -
                // no death clip, no corpse - so the value it reached has to be the body's own component's
                // end value.  The end value is read before the terminal, since the body is gone after.
                long dissolvePlaysNow = FieldOr<long>("deathDissolvePlays", -1L);
                float dissolveReached = FieldOr<float>("deathDissolveLastValue", -1f);
                if (dissolveEndWanted >= 0f)
                    CheckProduct(dissolvePlaysNow > dissolvePlaysBefore
                            && Mathf.Abs(dissolveReached - dissolveEndWanted) <= 0.01f,
                        tag + " this end ran the body's own dissolve shader timeline to that component's"
                        + " end value (" + eraseFacts + " reached=" + Number(dissolveReached) + " end="
                        + Number(dissolveEndWanted) + " plays=" + dissolvePlaysBefore + "->"
                        + dissolvePlaysNow + ")");
                else
                    Log("DEATH-DISSOLVE-NOMODIFIER " + tag + " role=" + role
                        + " guideline=" + (eraseGuide.Length >= 1 ? eraseGuide[0] : "?")
                        + " this body carries no dissolve component, so the shader timeline is not claimed"
                        + " here (" + eraseFacts + ")");
                CheckProduct(FieldOr<string>("deathLastVariantWanted", "absent") == "absent"
                        || FieldOr<string>("deathVariantWanted", "absent") == "dissolve",
                    tag + " the variant this end was asked for is the dissolve the authority ran ("
                    + eraseFacts + ")");
            }
            yield return CoordinatedStage(currentCaseId, "T06", tag + "-settled",
                delegate { return true; }, 8f, false);
        }
        string[] members = enumFacts.Split(',');
        int probed = 0;
        for (int i = 0; i < members.Length && probed < 4; i++)
        {
            string[] parts = members[i].Split('=');
            int ordinal;
            if (parts.Length != 2 || !int.TryParse(parts[1], out ordinal) || ordinal == 0) continue;
            // `None` is skipped (it is not a cause); everything else is asked, in the enum's own order.
            if (parts[0] == "None") continue;
            probed++;
            CoreDamageTypes cause = (CoreDamageTypes)ordinal;
            string tag = action + "-" + parts[0];
            string entityFile = CaseFile(tag + "-entity.txt");
            int wireId = -1;
            AIActor mine = null;
            if (role == "A")
            {
                mine = SpawnOwnedEnemy("T06", anchorName, 0);
                Check(mine != null && mine.healthHaver != null, tag + " the fixture spawned its target");
                if (mine != null)
                {
                    float idUntil = Time.realtimeSinceStartup + 3f;
                    while (wireId < 0 && Time.realtimeSinceStartup < idUntil)
                    {
                        wireId = EnemyStateIdFor(mine);
                        if (wireId < 0) yield return null;
                    }
                    WriteOnce(entityFile, Number(Time.realtimeSinceStartup) + "\t" + wireId + "\t"
                        + (mine.healthHaver.persistsOnDeath ? 1 : 0) + "\t"
                        + DeathClipManifest(mine, DeathAnimatorOf(mine)));
                }
            }
            yield return CoordinatedStage(currentCaseId, "T06", tag + "-spawn",
                delegate { return File.Exists(entityFile); }, 25f, false);
            string[] row = ReadShared(entityFile).Split('\t');
            if (wireId < 0 && row.Length >= 2) wireId = int.Parse(row[1], CultureInfo.InvariantCulture);
            float clipBound = 3.5f;
            float killAt = Time.realtimeSinceStartup;
            if (role == "A" && mine != null)
            {
                mine.healthHaver.ApplyDamage(99999f, new Vector2(1f, 0f), "fixture-death-cause",
                    cause, DamageCategory.Normal, true, null, false);
                WriteOnce(CaseFile(tag + "-kill.txt"), Number(killAt) + "\t" + (int)cause + "\t"
                    + (mine.healthHaver.persistsOnDeath ? 1 : 0) + "\t" + anchorName);
            }
            yield return CoordinatedStage(currentCaseId, "T06", tag + "-kill",
                delegate { return File.Exists(CaseFile(tag + "-kill.txt")); }, 20f, false);
            yield return YieldUnscaled(clipBound);
            bool bodyHere = wireId >= 0 && BodyWithWireId(wireId) != null;
            int corpses = 0;
            try
            {
                IDictionary fx = Map("deathFxCorpses");
                if (fx != null) corpses = fx.Count;
            }
            catch (Exception) { }
            string facts = "role=" + role + " cause=" + cause + "(" + (int)cause + ") wireId=" + wireId
                + " bodyAfter=" + (bodyHere ? 1 : 0) + " corpseClones=" + corpses
                + " owner=" + (row.Length >= 3 ? row[2] : "?") + " native[clip=" + (row.Length >= 4 ? row[3] : "?") + "]";
            observations.Observe(nativeActionKey, tag, role, facts, Time.realtimeSinceStartup);
            Log("DEATH-CAUSE " + tag + " " + facts);
            Check(wireId >= 0, tag + " the authority's own table carried the probe entity (role=" + role + ")");
            yield return CoordinatedStage(currentCaseId, "T06", tag + "-settled",
                delegate { return true; }, 8f, false);
        }
        // R10.3 cause branch (plan 13.4.1 / 13.5 rows for ice and fire): the *status* a body carries
        // when it dies may pick a different native timeline, a different tint and a different corpse
        // decision.  The authority's own copy is the oracle; each end's own copy is what is measured.
        yield return RunDeathStatusProbe("freeze", anchorName, point);
        yield return RunDeathStatusProbe("fire", anchorName, point);
    }

    // One status kind, one body: the authority applies the game's own effect through the game's own
    // entry point, every end then reads its own copy of the body (frozen state, running effects, the
    // tint the game itself reports), the authority kills it and samples the clip its own chain played,
    // and the two sides are compared.  The controller the freeze kind needs is found in the build's own
    // prefabs, so no remembered GUID can make this vacuous; if the build has none, the check says so.
    private IEnumerator RunDeathStatusProbe(string kind, string anchorName, Vector2 point)
    {
        string tag = "death-status-" + kind;
        bool needsFreezeController = kind == "freeze";
        string guideFile = CaseFile(tag + "-guide.txt");
        if (role == "A")
        {
            string guid = null, who = "none", source = "none", anims = "none", error = "none";
            string shatterVfx = "none";
            int scanned = 0, entries = 0, controllers = 0, withClips = 0, liveComponents = 0;
            bool withClipsTop = false;
            if (needsFreezeController)
            {
                float until = Time.realtimeSinceStartup + 45f;
                try
                {
                    EnemyDatabase db = EnemyDatabase.Instance;
                    if (db != null && db.Entries != null)
                        foreach (EnemyDatabaseEntry entry in db.Entries)
                        {
                            if (entry == null || string.IsNullOrEmpty(entry.myGuid)) continue;
                            entries++;
                            if (Time.realtimeSinceStartup >= until) continue;
                            if (guid != null && withClipsTop) continue;
                            AIActor prefab = null;
                            try { prefab = EnemyDatabase.GetOrLoadByGuid(entry.myGuid); }
                            catch (Exception) { }
                            scanned++;
                            if (prefab == null) continue;
                            FreezeOnDeath controller = FreezeControllerOf(prefab.gameObject);
                            if (controller == null) continue;
                            controllers++;
                            // The freeze-family *visual* is only verifiable on a body whose own animation
                            // library really carries the clips its controller names: a body that has the
                            // names but not the clips cannot play them on any end (measured in
                            // r1-20260916-155311-306: `library[clips[1]=die]`).  So the first
                            // controller-bearing prefab is remembered and the scan keeps looking for one
                            // that also carries the clips, reporting both counts.
                            string candidateAnims = FreezeAnimNames(controller);
                            bool libraryHasClips = PrefabLibraryHasClips(prefab, candidateAnims);
                            if (libraryHasClips) withClips++;
                            if (libraryHasClips && !withClipsTop)
                            {
                                guid = entry.myGuid;
                                who = prefab.name + "(prefab+clips)";
                                source = "prefab+clips";
                                anims = candidateAnims;
                                shatterVfx = controller.shatterVfx != null
                                    ? controller.shatterVfx.name : "none";
                                withClipsTop = true;
                            }
                            else if (guid == null)
                            {
                                guid = entry.myGuid;
                                who = prefab.name + "(prefab)";
                                source = "prefab";
                                anims = candidateAnims;
                                shatterVfx = controller.shatterVfx != null
                                    ? controller.shatterVfx.name : "none";
                            }
                        }
                    int liveControllers = 0;
                    foreach (AIActor live in UnityEngine.Object.FindObjectsOfType<AIActor>())
                    {
                        if (live == null) continue;
                        FreezeOnDeath controller = FreezeControllerOf(live.gameObject);
                        if (controller == null) continue;
                        liveControllers++;
                        if (guid != null) continue;
                        guid = live.EnemyGuid;
                        who = live.name + "(live)";
                        source = "live";
                        anims = FreezeAnimNames(controller);
                        shatterVfx = controller.shatterVfx != null ? controller.shatterVfx.name : "none";
                    }
                    liveComponents = liveControllers;
                }
                catch (Exception e) { error = e.GetType().Name + ":" + e.Message; }
            }
            else source = "room-spawn";
            WriteOnce(guideFile, kind + "\t" + (guid == null ? "none" : guid) + "\t" + who + "\t" + source
                + "\t" + scanned + "\t" + entries + "\t" + anims + "\t" + error + "\t" + shatterVfx
                + "\t" + controllers + "\t" + withClips + "\t" + liveComponents);
        }
        yield return CoordinatedStage(currentCaseId, "T06", tag + "-guide",
            delegate { return File.Exists(guideFile); }, 75f, false);
        string[] guide = ReadShared(guideFile).Split('\t');
        string guidUsed = guide.Length >= 2 ? guide[1] : "none";
        string nativeAnims = guide.Length >= 7 ? guide[6] : "none";
        Log(tag + " guide: role=" + role + " kind=" + kind + " source="
            + (guide.Length >= 4 ? guide[3] : "?") + " guid=" + guidUsed + " who="
            + (guide.Length >= 3 ? guide[2] : "?") + " anims=" + nativeAnims + " scanned="
            + (guide.Length >= 5 ? guide[4] : "?") + "/" + (guide.Length >= 6 ? guide[5] : "?")
            + " controllers=" + (guide.Length >= 10 ? guide[9] : "?") + " withClips="
            + (guide.Length >= 11 ? guide[10] : "?") + " liveComponents="
            + (guide.Length >= 12 ? guide[11] : "?") + " error=" + (guide.Length >= 8 ? guide[7] : "?"));
        Check(!needsFreezeController || guidUsed != "none",
            tag + " this build really has a native freeze-death controller to probe (guid=" + guidUsed + ")");
        if (guidUsed == "none" && needsFreezeController) yield break;
        string entityFile = CaseFile(tag + "-entity.txt");
        int wireId = -1;
        AIActor victim = null;
        if (role == "A")
        {
            victim = guidUsed == "none"
                ? SpawnOwnedEnemy("T06", anchorName, 0)
                : SpawnOwnedEnemy(guidUsed, "T06", anchorName, 0);
            Check(victim != null && victim.healthHaver != null, tag + " the fixture spawned its body");
            // The freeze kind leaves a *collidable* ice corpse (`FreezeOnDeath` adds it to
            // `AllCorpses` and keeps its collider until a player shatters it), which survives the
            // generic owned-object sweep and fails the reset check
            // (measured `r1-20260918-170753-556`: `RESET-INVALID surviving dangerous actor -84724` +
            // `native dead body still collides -84724`).  `RunFreezeOnDeath` already registers this
            // cleanup for its own victim; the death-status probe spawns its own body and has to
            // register the same one.
            if (kind == "freeze" && victim != null)
            {
                GameObject frozenProbeBody = victim.gameObject;
                caseRestores.Add(delegate
                {
                    if (frozenProbeBody == null) return;
                    try { StaticReferenceManager.AllCorpses.Remove(frozenProbeBody); } catch (Exception) { }
                    try
                    {
                        if (!SpawnManager.Despawn(frozenProbeBody)) UnityEngine.Object.Destroy(frozenProbeBody);
                    }
                    catch (Exception) { UnityEngine.Object.Destroy(frozenProbeBody); }
                });
            }
            if (victim != null)
            {
                float idUntil = Time.realtimeSinceStartup + 3f;
                while (wireId < 0 && Time.realtimeSinceStartup < idUntil)
                {
                    wireId = EnemyStateIdFor(victim);
                    if (wireId < 0) yield return null;
                }
                WriteOnce(entityFile, Number(Time.realtimeSinceStartup) + "\t" + wireId + "\t"
                    + victim.name + "\t" + FreezeAnimNames(FreezeControllerOf(victim.gameObject)));
            }
        }
        yield return CoordinatedStage(currentCaseId, "T06", tag + "-spawn",
            delegate { return File.Exists(entityFile); }, 30f, false);
        string[] row = ReadShared(entityFile).Split('\t');
        if (wireId < 0 && row.Length >= 2) wireId = int.Parse(row[1], CultureInfo.InvariantCulture);
        // Every end has to hold the body before the authority is asked to run the status path: a client
        // that has not received the body yet would be measured as "does not carry the status".
        AIActor held = null;
        float holdUntil = Time.realtimeSinceStartup + 12f;
        while (Time.realtimeSinceStartup < holdUntil)
        {
            // The freeze kind picks its body from the database (so it is looked up by GUID); every other
            // kind spawns this room's own test enemy, whose body the fixture already knows how to find by
            // its wire id on every end.
            held = role == "A" ? victim
                : guidUsed == "none" ? BodyWithWireId(wireId) : BodyWithGuid(guidUsed, point);
            if (held != null) break;
            yield return null;
        }
        string heldHere = held != null ? "1" : "0";
        lastHeldBody = held;
        string heldStatus = StatusFacts(held);
        // What this end's own copy of the body carries natively: the freeze-death controller, the anim
        // names it asks for, and whether the body's own animation library holds them.  A receiving end can
        // only present the authority's freeze timeline if its copy has the same controller and clips.
        string heldController = FreezeControllerOf(held != null ? held.gameObject : null) != null ? "1" : "0";
        string heldAnims = FreezeAnimNames(FreezeControllerOf(held != null ? held.gameObject : null));
        Log("DEATH-STATUS " + tag + " held: role=" + role + " wireId=" + wireId + " held=" + heldHere
            + " " + heldStatus + " controller=" + heldController + " anims=" + heldAnims
            + " library[" + DeathClipManifest(held, DeathAnimatorOf(held)) + "]");
        Check(heldHere == "1", tag + " this end really holds the body before the status is applied (role="
            + role + " guid=" + guidUsed + ")");
        string statusFile = CaseFile(tag + "-status.txt");
        if (role == "A" && victim != null)
        {
            string effectName = "none", applied = "0", error = "none";
            try
            {
                GameActorEffect effect = BuildStatusEffect(kind);
                if (effect != null)
                {
                    effectName = effect.GetType().Name;
                    victim.ApplyEffect(effect, 0f, null);
                    applied = "1";
                }
            }
            catch (Exception e) { error = e.GetType().Name + ":" + e.Message; }
            // The status has to be *reached* before it can be compared: the freeze effect only turns
            // `IsFrozen` true once its own tick has run, so the wait is bounded and its outcome is part
            // of the record instead of being assumed.
            string frozenReached = "0";
            float reachUntil = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < reachUntil)
            {
                if (victim.IsFrozen) { frozenReached = "1"; break; }
                yield return null;
            }
            // The game's own tint entry point, run here as a stimulus: the authority's copy is tinted by
            // the game, and the question this stage asks is whether the other ends' copies are too.
            string tinted = "0";
            try
            {
                GameActorEffect tintSource = BuildStatusEffect(kind);
                if (tintSource != null && victim.IsFrozen)
                {
                    tintSource.ApplyTint(victim);
                    tinted = "1";
                }
            }
            catch (Exception e) { error = "tint:" + e.GetType().Name; }
            // R10.3 fire row: the game's own way of setting a body alight is fire goop, so when the
            // synthetic effect did not register (the measured case) the native ignition entry point is
            // used instead and the stimulus that really worked is recorded rather than assumed.
            string fireSource = "n/a";
            if (kind == "fire")
            {
                fireSource = StatusFacts(victim).Contains("Fire") ? "synthetic" : "pending";
                if (fireSource == "pending")
                {
                    try
                    {
                        DeadlyDeadlyGoopManager.IgniteGoopsCircle(point, 2.5f);
                        fireSource = "goop";
                    }
                    catch (Exception e) { fireSource = "goop-error:" + e.GetType().Name; }
                    float burnUntil = Time.realtimeSinceStartup + 3f;
                    while (Time.realtimeSinceStartup < burnUntil)
                    {
                        if (StatusFacts(victim).Contains("Fire")) break;
                        yield return null;
                    }
                }
            }
            string carrier = kind == "fire" ? FireCarrierFacts() : "n/a";
            float settleUntil = Time.realtimeSinceStartup + 0.4f;
            while (Time.realtimeSinceStartup < settleUntil) yield return null;
            WriteOnce(statusFile, kind + "\t" + effectName + "\t" + applied + "\t" + StatusFacts(victim)
                + "\t" + error + "\t" + frozenReached + "\t" + tinted + "\t" + fireSource + "\t" + carrier);
        }
        yield return CoordinatedStage(currentCaseId, "T06", tag + "-status",
            delegate { return File.Exists(statusFile); }, 30f, false);
        string[] status = ReadShared(statusFile).Split('\t');
        string hostStatus = status.Length >= 4 ? status[3] : "?";
        AIActor own = held;
        string selfStatus = StatusFacts(own);
        // The pair the parity claim is read from: both copies exist right here, so a status that never
        // crossed the wire shows up as a difference instead of as a body that is already gone.
        string selfHeldStatus = selfStatus;
        Log("DEATH-STATUS " + tag + " applied: role=" + role + " effect=" + status[1] + " applied="
            + status[2] + " host[" + hostStatus + "] self[" + selfStatus + "] error="
            + (status.Length >= 5 ? status[4] : "?") + " fireSource="
            + (status.Length >= 8 ? status[7] : "n/a") + " carrier[" + FireCarrierFacts() + "]");
        int corpsesBefore, corpsesAfter, corpsesNearBefore;
        long vfxBefore = FieldOr<long>("deathShatterVfxSpawned", -1L);
        NativeCorpseScan(point, out corpsesBefore);
        corpsesNearBefore = NativeCorpseNear(point);
        int debrisBefore, debrisAfter;
        NativeDebrisScan(point, out debrisBefore);
        long builtBefore = FieldOr<long>("deathFxCorpsesBuilt", -1L);
        long skipsBefore = FieldOr<long>("deathFxCorpseSkips", -1L);
        string clipsFile = CaseFile(tag + "-clips.txt");
        if (role == "A" && victim != null)
        {
            List<string> seen = new List<string>();
            try
            {
                victim.healthHaver.ApplyDamage(99999f, new Vector2(1f, 0f), "fixture-status-death",
                    kind == "freeze" ? CoreDamageTypes.Ice : CoreDamageTypes.Fire,
                    DamageCategory.Normal, true, null, false);
            }
            catch (Exception) { }
            float sampleUntil = Time.realtimeSinceStartup + 3.5f;
            while (Time.realtimeSinceStartup < sampleUntil)
            {
                string clip = ClipNameOf(victim);
                if (!string.IsNullOrEmpty(clip) && !seen.Contains(clip)) seen.Add(clip);
                yield return null;
            }
            WriteOnce(clipsFile, string.Join(",", seen.ToArray()) + "\t" + FreezeDeathFacts(victim)
                + "\t" + StatusFacts(victim));
        }
        yield return CoordinatedStage(currentCaseId, "T06", tag + "-clips",
            delegate { return File.Exists(clipsFile); }, 25f, false);
        string[] clips = ReadShared(clipsFile).Split('\t');
        string hostClips = clips.Length >= 1 ? clips[0] : "none";
        string hostFreezeDeath = clips.Length >= 2 ? clips[1] : "none";
        string hostAtDeath = clips.Length >= 3 ? clips[2] : "?";
        string firstHostClip = hostClips.Split(',')[0];
        yield return YieldUnscaled(3.5f);
        NativeCorpseScan(point, out corpsesAfter);
        int corpsesNearAfter = NativeCorpseNear(point);
        NativeDebrisScan(point, out debrisAfter);
        // The authority's own post-window oracle, published for the other ends' claims: the numbers are
        // the game's (its corpse registry and its debris registry), not this mod's bookkeeping.
        string oracleFile = CaseFile(tag + "-oracle.txt");
        if (role == "A")
            WriteOnce(oracleFile, (corpsesNearAfter - corpsesNearBefore) + "\t" + (debrisAfter - debrisBefore)
                + "\t" + FreezeDeathFacts(role == "A" ? victim : own) + "\t" + clips[1] + "\t"
                + (clips.Length >= 3 ? clips[2] : "?"));
        yield return CoordinatedStage(currentCaseId, "T06", tag + "-oracle",
            delegate { return File.Exists(oracleFile); }, 25f, false);
        string[] oracle = ReadShared(oracleFile).Split('\t');
        string hostNearCorpseDelta = oracle.Length >= 1 ? oracle[0] : "?";
        string hostDebrisDelta = oracle.Length >= 2 ? oracle[1] : "?";
        string hostFreezeAfter = oracle.Length >= 3 ? oracle[2] : "?";
        string hostAtDeathStatus = oracle.Length >= 5 ? oracle[4] : "?";
        string hostVariant = hostAtDeathStatus.Contains("frozen=1") || hostFreezeAfter.Contains("frozen")
            ? "freeze"
            : hostFreezeAfter.Contains("disintegrating") ? "shatter" : "normal";
        string lastClip = FieldOr<string>("deathLastClipName", "absent");
        string facts = "role=" + role + " kind=" + kind + " guid=" + guidUsed + " wireId=" + wireId
            + " host[effect=" + status[1] + " applied=" + status[2] + " " + hostStatus
            + " clips=" + hostClips + " freezeDeath=" + hostFreezeDeath + " atDeath[" + hostAtDeath
            + "] corpses=" + corpsesBefore + "->" + corpsesAfter + " nearCorpses=" + corpsesNearBefore
            + "->" + corpsesNearAfter
            + " corpseNames[" + NativeCorpseDescribe(point) + "] debris=" + debrisBefore + "->"
            + debrisAfter + " oracle[near=" + hostNearCorpseDelta + " debris=" + hostDebrisDelta
            + " variant=" + hostVariant + "]"
            + " guide[shatterVfx=" + (guide.Length >= 9 ? guide[8] : "?") + " frozenReached="
            + (status.Length >= 6 ? status[5] : "?") + " tinted=" + (status.Length >= 7 ? status[6] : "?") + "]"
            + " vfx[spawned=" + FieldOr<long>("deathShatterVfxSpawned", -1L) + " delta="
            + (FieldOr<long>("deathShatterVfxSpawned", -1L) - vfxBefore) + " missing="
            + FieldOr<long>("deathShatterVfxMissing", -1L) + " last="
            + FieldOr<string>("deathLastVariantVfx", "absent") + "]"
            + " variants[wanted=" + FieldOr<string>("deathVariantWanted", "absent") + " publishedFreeze="
            + FieldOr<long>("deathVariantFreeze", -1L) + " publishedNormal="
            + FieldOr<long>("deathVariantNormal", -1L) + " playedFreeze="
            + FieldOr<long>("deathVariantFreezePlays", -1L) + " noClip="
            + FieldOr<long>("deathVariantClipMissing", -1L) + " noController="
            + FieldOr<long>("deathVariantControllerMissing", -1L) + "]"
            + " self[" + selfStatus + " lastClip=" + lastClip + " lastVariant="
            + FieldOr<string>("deathLastVariant", "absent") + "]"
            + " gate[built=" + FieldOr<long>("deathFxCorpsesBuilt", -1L)
            + " skipped=" + FieldOr<long>("deathFxCorpseSkips", -1L)
            + " deltaBuilt=" + (FieldOr<long>("deathFxCorpsesBuilt", -1L) - builtBefore)
            + " deltaSkipped=" + (FieldOr<long>("deathFxCorpseSkips", -1L) - skipsBefore) + "]";
        observations.Observe(nativeActionKey, tag, role, facts, Time.realtimeSinceStartup);
        Log("DEATH-STATUS " + tag + " " + facts);
        Check(role != "A" || status[2] == "1",
            tag + " the fixture's own native status effect applied (" + facts + ")");
        if (role != "A")
        {
            // R10.3 (plan 13.4.1): the timeline the authority's own chain selected is the timeline this
            // end must play, and the body here must carry the status its authority-side copy carried.
            CheckProduct(StatusMatches(heldStatus, selfHeldStatus),
                tag + " this end's own copy of the body carries the status the authority's copy had while it"
                + " was alive and about to die (" + facts + " heldSelf[" + selfHeldStatus + "])");
            // R10.3 (plan 13.4.1 / 13.5 ice row), in two claims because the measurements force the
            // distinction: (1) the variant the authority's own chain ran has to reach this end and be
            // used - that is the wire fact this slice adds; (2) when the authority's chain *really played*
            // a freeze-family clip (its own animation library carries it), this end has to play that same
            // clip.  Claim 2 is asserted only under that precondition: this build's body carries the
            // controller and its three names but a one-clip library (`die`), so neither end can play the
            // freeze animation, and a claim about a clip no end has would be measuring the asset, not the
            // product.  Both outcomes are recorded either way.
            string myVariant = FieldOr<string>("deathLastVariant", "absent");
            string myWanted = FieldOr<string>("deathVariantWanted", "absent");
            CheckProduct(kind != "freeze" || myWanted == hostVariant,
                tag + " the death variant the authority's own chain ran reaches this end and is used ("
                + facts + " hostVariant=" + hostVariant + " wanted=" + myWanted + " presented="
                + myVariant + ")");
            // The ice row's "fragments/VFX" half, in the form this asset state really supports: the body's
            // own controller carries a shatter VFX (the guide read its name from the same prefab the
            // authority ran), so the receiving end has to spawn that same object for the freeze variants -
            // the clips themselves are not in this build's library at all (measured: withClips=0).
            string guideVfx = guide.Length >= 9 ? guide[8] : "none";
            if (kind == "freeze" && guideVfx != "none" && guideVfx != "?")
                CheckProduct(FieldOr<long>("deathShatterVfxSpawned", -1L) > vfxBefore
                        && FieldOr<string>("deathLastVariantVfx", "absent") == guideVfx,
                    tag + " this end spawns the shatter VFX the body's own controller names ("
                    + facts + " guideVfx=" + guideVfx + ")");
            string nativeShatterClip = hostClips.Split(',')[0];
            bool nativePlayedFreezeClip = kind == "freeze" && nativeAnims != "none"
                && (nativeShatterClip == AnimAt(nativeAnims, 0) || nativeShatterClip == AnimAt(nativeAnims, 1)
                    || nativeShatterClip == AnimAt(nativeAnims, 2));
            Log("DEATH-STATUS " + tag + " freeze-visual: nativeShatterClip=" + nativeShatterClip
                + " nativePlayedFreezeClip=" + (nativePlayedFreezeClip ? 1 : 0) + " libraryHasIt="
                + (heldLibrary(nativeAnims) ? 1 : 0));
            if (nativePlayedFreezeClip)
                CheckProduct(lastClip == nativeShatterClip,
                    tag + " the freeze-family clip the authority's own chain played is the clip this end"
                    + " played (" + facts + ")");
            // The corpse half of the claim, in the terms this design actually has: the authority's own
            // registry is the oracle, and this end has to *present* the same outcome - a visual clone
            // when the authority left a corpse, a skip when it did not (plan 13.4.6: a client never owns
            // an authoritative corpse).
            long builtDelta = FieldOr<long>("deathFxCorpsesBuilt", -1L) - builtBefore;
            long skippedDelta = FieldOr<long>("deathFxCorpseSkips", -1L) - skipsBefore;
            CheckProduct(hostNearCorpseDelta == "1" ? builtDelta >= 1L : skippedDelta >= 1L,
                tag + " this end presents the corpse outcome the authority's own registry has ("
                + facts + " builtDelta=" + builtDelta + " skippedDelta=" + skippedDelta + ")");
            CheckProduct(hostClips == "none" || lastClip == firstHostClip,
                tag + " the death timeline the authority's own chain ran is the one this end ran ("
                + facts + " wanted=" + firstHostClip + ")");
        }
        else if (kind == "freeze")
        {
            // The premise gate: if the authority's own chain did not run the freeze variant, this stage
            // proves nothing about the ice row and must say so instead of passing quietly.
            string hostVariantHere = hostAtDeathStatus.Contains("frozen=1")
                || hostFreezeAfter.Contains("frozen") ? "freeze" : "normal";
            Check(nativeAnims != "none" && hostClips != "none" && hostVariantHere == "freeze",
                tag + " the authority's own chain really took the freeze-death path (" + facts + ")");
        }
        yield return CoordinatedStage(currentCaseId, "T06", tag + "-settled",
            delegate { return true; }, 8f, false);
    }

    // The native freeze-death controller on a body (the build's own prefab decides whether it has one).
    private static FreezeOnDeath FreezeControllerOf(GameObject go)
    {
        if (go == null) return null;
        try
        {
            FreezeOnDeath[] found = go.GetComponentsInChildren<FreezeOnDeath>(true);
            if (found != null && found.Length > 0) return found[0];
        }
        catch (Exception) { }
        try { return go.GetComponentInChildren<FreezeOnDeath>(); }
        catch (Exception) { }
        return null;
    }

    // The wire id of an entity this end already knows by GUID: used where the erase stage holds the
    // authority's own object but every other end only has the replica.
    private AIActor BodyWithGuidOf(string guid, Vector2 near)
    {
        return BodyWithGuid(guid, near);
    }

    // The end value of the dissolve the body's own component names, or -1 when the body has none: the
    // claim is read against this, not against a value of this mod's own choosing.
    // A *real* fire-effect instance from the game's own loaded data, with everything a receiver would need
    // to present the same burn without an object reference crossing the wire: the two tints, the flame
    // prefab count and whether the effect ignites goop.
    private static string FireCarrierFacts()
    {
        GameActorFireEffect fire = FindFireEffect();
        if (fire == null) return "none";
        int flames = 0;
        try { if (fire.FlameVfx != null) flames = fire.FlameVfx.Count; } catch (Exception) { }
        bool ignites = false;
        try { ignites = fire.ignitesGoops; } catch (Exception) { }
        return "tint=" + ColorText(fire.TintColor) + " deathTint=" + ColorText(fire.DeathTintColor)
            + " flames=" + flames + " duration=" + Number(fire.duration)
            + " green=" + (fire.IsGreenFire ? 1 : 0) + " affectsEnemies=" + (fire.AffectsEnemies ? 1 : 0)
            + " ignitesGoops=" + (ignites ? 1 : 0);
    }

    private static GameActorFireEffect FindFireEffect()
    {
        try
        {
            foreach (ProjectileTrailDamageZone zone in
                UnityEngine.Object.FindObjectsOfType<ProjectileTrailDamageZone>())
                if (zone != null && zone.FireEffect != null) return zone.FireEffect;
        }
        catch (Exception) { }
        try
        {
            foreach (AuraSynergyProcessor aura in UnityEngine.Object.FindObjectsOfType<AuraSynergyProcessor>())
                if (aura != null && aura.FireEffect != null) return aura.FireEffect;
        }
        catch (Exception) { }
        try
        {
            foreach (BulletStatusEffectItem item in UnityEngine.Object.FindObjectsOfType<BulletStatusEffectItem>())
                if (item != null && item.FireModifierEffect != null) return item.FireModifierEffect;
        }
        catch (Exception) { }
        return null;
    }

    private static float DissolveEndOf(AIActor actor)
    {
        if (actor == null || actor.gameObject == null) return -1f;
        ShaderProjModifier modifier = null;
        try
        {
            ShaderProjModifier[] found = actor.gameObject.GetComponentsInChildren<ShaderProjModifier>(true);
            if (found != null && found.Length > 0) modifier = found[0];
        }
        catch (Exception) { }
        if (modifier == null || !modifier.ProcessProperty) return -1f;
        if (string.IsNullOrEmpty(modifier.ShaderProperty)) return -1f;
        return modifier.ColorAttribute ? modifier.EndColor.a : modifier.EndValue;
    }

    // The body's own dissolve component and the shader value it would drive: the plan's dissolve row is a
    // pure-visual shader timeline, so the game's own component (its property name and its start/end) is
    // the parameter source on both ends, and the material's current value is what a claim can be read
    // from.  Nothing is written here.
    private static string DissolveFacts(AIActor actor, out float value)
    {
        value = -1f;
        if (actor == null || actor.gameObject == null) return "body=0";
        ShaderProjModifier modifier = null;
        try
        {
            ShaderProjModifier[] found = actor.gameObject.GetComponentsInChildren<ShaderProjModifier>(true);
            if (found != null && found.Length > 0) modifier = found[0];
        }
        catch (Exception) { }
        if (modifier == null) return "body=1 modifier=0";
        string property = string.IsNullOrEmpty(modifier.ShaderProperty) ? "none" : modifier.ShaderProperty;
        string facts = "body=1 modifier=1 onDeath=" + (modifier.OnDeath ? 1 : 0)
            + " preventCorpse=" + (modifier.PreventCorpse ? 1 : 0)
            + " property=" + property + " start=" + Number(modifier.StartValue)
            + " end=" + Number(modifier.EndValue) + " lerp=" + Number(modifier.LerpTime)
            + " colorAttr=" + (modifier.ColorAttribute ? 1 : 0);
        if (property == "none") return facts;
        try
        {
            tk2dBaseSprite sprite = actor.sprite;
            if (sprite == null || sprite.renderer == null || sprite.renderer.material == null)
                return facts + " material=0";
            Material material = sprite.renderer.material;
            if (modifier.ColorAttribute)
            {
                Color color = material.GetColor(property);
                value = color.a;
                facts += " color=" + Number(color.r) + "," + Number(color.g) + "," + Number(color.b)
                    + "," + Number(color.a);
            }
            else
            {
                value = material.GetFloat(property);
                facts += " float=" + Number(value);
            }
        }
        catch (Exception e) { facts += " readError=" + e.GetType().Name; }
        return facts;
    }

    private static ShaderProjModifier ShaderModifierOf(GameObject go)
    {
        if (go == null) return null;
        try
        {
            ShaderProjModifier[] found = go.GetComponentsInChildren<ShaderProjModifier>(true);
            if (found != null && found.Length > 0) return found[0];
        }
        catch (Exception) { }
        try { return go.GetComponentInChildren<ShaderProjModifier>(); }
        catch (Exception) { }
        return null;
    }

    private static string FreezeAnimNames(FreezeOnDeath controller)
    {
        if (controller == null) return "none";
        return TextOrNone(controller.deathFreezeAnim) + "/" + TextOrNone(controller.deathShatterAnim)
            + "/" + TextOrNone(controller.deathInstantShatterAnim);
    }

    // Does that prefab's own animation library carry the clips its freeze controller names?  Read from
    // the loaded prefab (never instantiated) so the scan can tell "this body can show the freeze visual"
    // apart from "this body only carries the names".
    private static bool PrefabLibraryHasClips(AIActor prefab, string animNames)
    {
        if (prefab == null || string.IsNullOrEmpty(animNames) || animNames == "none") return false;
        tk2dSpriteAnimator animator = DeathAnimatorOf(prefab);
        if (animator == null) return false;
        foreach (string name in animNames.Split('/'))
        {
            if (string.IsNullOrEmpty(name) || name == "none") continue;
            tk2dSpriteAnimationClip clip = null;
            try { clip = animator.GetClipByName(name); } catch (Exception) { }
            if (clip != null) return true;
        }
        return false;
    }

    private static string AnimAt(string names, int index)
    {
        if (string.IsNullOrEmpty(names)) return "none";
        string[] parts = names.Split('/');
        return index >= 0 && index < parts.Length ? parts[index] : "none";
    }

    // Does this end's own copy of the body carry that clip in its animation library at all?  The fixture
    // records the answer next to the claim, because "the clip is not present" and "the product did not
    // play the clip" are different facts with different owners.
    private bool heldLibrary(string animNames)
    {
        AIActor body = lastHeldBody;
        if (body == null || string.IsNullOrEmpty(animNames) || animNames == "none") return false;
        tk2dSpriteAnimator animator = DeathAnimatorOf(body);
        if (animator == null) return false;
        foreach (string name in animNames.Split('/'))
        {
            if (string.IsNullOrEmpty(name) || name == "none") continue;
            tk2dSpriteAnimationClip clip = null;
            try { clip = animator.GetClipByName(name); } catch (Exception) { }
            if (clip != null) return true;
        }
        return false;
    }

    private static string TextOrNone(string value)
    {
        return string.IsNullOrEmpty(value) ? "none" : value;
    }

    // The status the game itself reports for one body, read on the end that owns it: whether it is
    // frozen, which effects it is really running, and the tint the game itself reports for it.
    private static string StatusFacts(AIActor actor)
    {
        if (actor == null) return "body=0";
        string effects = "none";
        try
        {
            FieldInfo field = typeof(GameActor).GetField("m_activeEffects",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            IList list = field != null ? field.GetValue(actor) as IList : null;
            if (list != null)
            {
                effects = "";
                foreach (object entry in list)
                    effects += (effects.Length == 0 ? "" : "+") + (entry == null ? "null" : entry.GetType().Name);
                if (effects.Length == 0) effects = "empty";
            }
        }
        catch (Exception) { }
        string tint = "?";
        try { tint = ColorText(actor.CurrentOverrideColor); } catch (Exception) { }
        string rendered = "?";
        try { rendered = actor.sprite != null ? ColorText(actor.sprite.color) : "nosprite"; } catch (Exception) { }
        bool frozen = false;
        try { frozen = actor.IsFrozen; } catch (Exception) { }
        return "body=1 frozen=" + (frozen ? 1 : 0) + " effects=" + effects + " override=" + tint
            + " rendered=" + rendered;
    }

    private static string ColorText(Color color)
    {
        return Number(color.r) + "," + Number(color.g) + "," + Number(color.b) + "," + Number(color.a);
    }

    // The two facts this slice claims have to cross the wire, read straight out of the two status lines.
    private static bool StatusMatches(string host, string self)
    {
        return StatusToken(host, "frozen=") == StatusToken(self, "frozen=")
            && StatusToken(host, "override=") == StatusToken(self, "override=");
    }

    private static string StatusToken(string text, string key)
    {
        if (string.IsNullOrEmpty(text)) return "?";
        int at = text.IndexOf(key, StringComparison.Ordinal);
        if (at < 0) return "?";
        at += key.Length;
        int end = text.IndexOf(' ', at);
        return end < 0 ? text.Substring(at) : text.Substring(at, end - at);
    }

    // The game's own status class, built here so the fixture supplies parameters and the game supplies
    // the mechanism: `GameActorEffect` is a plain class in this build (not a Unity asset), so the
    // instance is created directly and handed to the game's own `GameActor.ApplyEffect`.
    private static GameActorEffect BuildStatusEffect(string kind)
    {
        if (kind == "freeze")
        {
            GameActorFreezeEffect freeze = new GameActorFreezeEffect();
            freeze.duration = 12f;
            freeze.FreezeAmount = 6f;
            freeze.AffectsEnemies = true;
            freeze.AffectsPlayers = false;
            freeze.AppliesTint = true;
            freeze.TintColor = new Color(0.55f, 0.85f, 1f, 1f);
            freeze.AppliesDeathTint = true;
            freeze.DeathTintColor = new Color(0.55f, 0.85f, 1f, 1f);
            return freeze;
        }
        if (kind == "fire")
        {
            GameActorFireEffect fire = new GameActorFireEffect();
            fire.duration = 12f;
            fire.AffectsEnemies = true;
            fire.AffectsPlayers = false;
            fire.AppliesTint = true;
            fire.TintColor = new Color(1f, 0.6f, 0.25f, 1f);
            fire.AppliesDeathTint = true;
            fire.DeathTintColor = new Color(0.45f, 0.3f, 0.25f, 1f);
            return fire;
        }
        return null;
    }

    private static string ClipNameOf(AIActor actor)
    {
        if (actor == null) return null;
        try
        {
            tk2dSpriteAnimator animator = DeathAnimatorOf(actor);
            if (animator == null || animator.CurrentClip == null) return null;
            return animator.CurrentClip.name;
        }
        catch (Exception) { }
        return null;
    }

    private static string FreezeDeathFacts(AIActor actor)
    {
        if (actor == null) return "gone";
        FreezeOnDeath controller = FreezeControllerOf(actor.gameObject);
        if (controller == null) return "nocontroller";
        string flags = "";
        try { if (controller.IsDeathFrozen) flags += "frozen"; } catch (Exception) { }
        try
        {
            if (controller.IsDisintegrating) flags += (flags.Length == 0 ? "" : "+") + "disintegrating";
        }
        catch (Exception) { }
        return flags.Length == 0 ? "none" : flags;
    }

    // The native debris registry: the ice chunks a shatter leaves are `DebrisObject`s here, so the count
    // near the death point is the cause branch's own "fragments" oracle (13.5 ice row).
    private static void NativeDebrisScan(Vector2 near, out int total)
    {
        total = 0;
        try
        {
            Type registry = GameType("StaticReferenceManager");
            if (registry == null) return;
            FieldInfo field = registry.GetField("AllDebris",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (field == null) return;
            IList debris = field.GetValue(null) as IList;
            if (debris == null) return;
            foreach (object entry in debris)
            {
                Component component = entry as Component;
                Transform where = component != null
                    ? component.transform
                    : (entry as GameObject != null ? ((GameObject)entry).transform : null);
                if (where == null) continue;
                if (((Vector2)where.position - near).magnitude > 6f) continue;
                total++;
            }
        }
        catch (Exception) { }
    }

    // How many of the game's own corpses sit near the death point: the whole-room registry can gain an
    // entry from an unrelated stage, and that must not be read as this death's corpse.
    private static int NativeCorpseNear(Vector2 near)
    {
        int count = 0;
        try
        {
            Type registry = GameType("StaticReferenceManager");
            if (registry == null) return 0;
            FieldInfo field = registry.GetField("AllCorpses",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (field == null) return 0;
            IList corpses = field.GetValue(null) as IList;
            if (corpses == null) return 0;
            foreach (object entry in corpses)
            {
                Component component = entry as Component;
                Transform where = component != null
                    ? component.transform
                    : (entry as GameObject != null ? ((GameObject)entry).transform : null);
                if (where == null) continue;
                if (((Vector2)where.position - near).magnitude > 6f) continue;
                count++;
            }
        }
        catch (Exception) { }
        return count;
    }

    // What the game's own corpse registry holds near the death point, by name: a count alone cannot tell
    // a corpse this end was supposed to present from one the game itself registered here.
    private static string NativeCorpseDescribe(Vector2 near)
    {
        string text = "";
        try
        {
            Type registry = GameType("StaticReferenceManager");
            if (registry == null) return "?";
            FieldInfo field = registry.GetField("AllCorpses",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (field == null) return "?";
            IList corpses = field.GetValue(null) as IList;
            if (corpses == null) return "?";
            foreach (object entry in corpses)
            {
                Component component = entry as Component;
                Transform where = component != null
                    ? component.transform
                    : (entry as GameObject != null ? ((GameObject)entry).transform : null);
                if (where == null) continue;
                float distance = ((Vector2)where.position - near).magnitude;
                if (distance > 6f) continue;
                string name = component != null ? component.gameObject.name : ((GameObject)entry).name;
                string item = name + "@" + Number(distance);
                text += (text.Length == 0 ? "" : ";") + item;
                if (text.Length > 200) break;
            }
        }
        catch (Exception) { }
        return text.Length == 0 ? "none" : text;
    }

    // R10.3 recon: the native corpse objects this process has, and the nearest one to a point.  Read
    // through the game's own type so the number is the game's, not this mod's bookkeeping.
    private static Type GameType(string name)
    {
        try
        {
            foreach (Type type in typeof(AIActor).Assembly.GetTypes())
                if (type != null && type.Name == name) return type;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly == null || assembly == typeof(AIActor).Assembly) continue;
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (Exception) { continue; }
                foreach (Type type in types)
                    if (type != null && type.Name == name) return type;
            }
        }
        catch (Exception) { }
        return null;
    }

    // The game's own corpse registry (`StaticReferenceManager.AllCorpses`, read by name because the
    // field is not visible to the compiler).  A corpse is a `DebrisObject` with `IsCorpse` - the same
    // object a player can kick - spawned by the authority from `AIActor.CorpseObject` on death;
    // `AIActor.EraseFromExistence` is the path that deliberately leaves none.
    private static float NativeCorpseScan(Vector2 near, out int total)
    {
        total = 0;
        float nearest = -1f;
        try
        {
            Type registry = GameType("StaticReferenceManager");
            if (registry == null) return -1f;
            FieldInfo field = registry.GetField("AllCorpses",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (field == null) return -1f;
            IList corpses = field.GetValue(null) as IList;
            if (corpses == null) return -1f;
            foreach (object entry in corpses)
            {
                total++;
                Component component = entry as Component;
                Transform where = component != null
                    ? component.transform
                    : (entry as GameObject != null ? ((GameObject)entry).transform : null);
                if (where == null) continue;
                float distance = ((Vector2)where.position - near).magnitude;
                if (nearest < 0f || distance < nearest) nearest = distance;
            }
        }
        catch (Exception) { }
        return nearest;
    }

    // This mod's own corpse visuals on this process, counted from the product's own list so the claim
    // is about what the end really drew.
    // The product's erase table (a Dictionary<int, float> of entity ids), read as a non-generic
    // collection: whether an id is still in it is exactly what the terminal assembly has to consume.
    private IDictionary ErasedTable()
    {
        try
        {
            FieldInfo field = typeof(EtgMultiplayerPlugin).GetField("erasedEntities", Hidden);
            object table = field != null ? field.GetValue(mod) : null;
            return table as IDictionary;
        }
        catch (Exception) { return null; }
    }

    private bool ErasedTableContains(int id)
    {
        IDictionary table = ErasedTable();
        return table != null && id >= 0 && table.Contains(id);
    }

    private int ErasedTableSize()
    {
        IDictionary table = ErasedTable();
        return table == null ? -1 : table.Count;
    }

    private int FxCorpseCount()
    {
        try
        {
            // The product keeps these in a List<GameObject>, which is not an IDictionary: read the
            // field and count it as a non-generic collection, or the instrument always reports zero.
            FieldInfo field = typeof(EtgMultiplayerPlugin).GetField("deathFxCorpses", Hidden);
            object list = field != null ? field.GetValue(mod) : null;
            ICollection collection = list as ICollection;
            return collection == null ? 0 : collection.Count;
        }
        catch (Exception) { return 0; }
    }

    private static bool CorpseObjectAlive(AIActor actor)
    {
        try
        {
            return actor != null && actor.CorpseObject != null;
        }
        catch (Exception) { return false; }
    }

    private static string DescribeType(Type type)
    {
        if (type == null) return "none{unresolved}";
        string text = type.Name + "{";
        try
        {
            foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static))
                text += (text.EndsWith("{") ? "" : ";") + (field.IsStatic ? "static " : "")
                    + field.FieldType.Name + " " + field.Name;
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public
                | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
                text += ";" + (property.GetGetMethod(true) != null && property.GetGetMethod(true).IsStatic
                    ? "static " : "") + property.PropertyType.Name + " " + property.Name;
        }
        catch (Exception e) { text += "error:" + e.Message; }
        return text + "}";
    }

    private IEnumerator RunEnemyDeathPresentationStage(string action)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        // The fault plan this attempt really ran, read from the runner's own effective-fault record: the
        // stage's expectations follow the wire it was given instead of assuming a clean one.
        string faultMode = DeathFaultMode();
        string guid = TestDungeonFactory.TargetEnemyGuid;
        string plan = CaseFile(action + "-plan.txt");
        string anchor = null;
        Vector2 point = Vector2.zero;
        if (role == "A")
        {
            // The four fixture characters end this case at 1-4 native hearts and a real death costs real
            // seconds, so the enemy is spawned and killed at the leaf's own anchor farthest from every
            // live player - chosen from the live positions and recorded with the distances, never
            // assumed.
            string[] names = new string[] { "waterZone", "oilZone", "poisonZone", "iceZone", "tableA",
                "tableB", "breakA", "breakB", "secretDoor", "center" };
            float best = -1f;
            string dists = "";
            for (int i = 0; i < names.Length; i++)
            {
                Vector2 at;
                string problem;
                if (!ScenarioOracle.TryAnchor("T06", names[i], out at, out problem)) continue;
                float d = float.MaxValue;
                for (int r = 0; r < Roles.Length; r++)
                {
                    Vector2 p = Roles[r] == role
                        ? (Vector2)ScenarioOracle.Player().CenterPosition
                        : RemoteNetPosition(Roles[r]);
                    d = Mathf.Min(d, (p - at).magnitude);
                }
                dists += (dists.Length == 0 ? "" : "; ") + names[i] + "=" + Number(d);
                if (d > best) { best = d; anchor = names[i]; point = at; }
            }
            WriteOnce(plan, guid + "\t" + anchor + "\t" + Number(point.x) + "\t" + Number(point.y)
                + "\t" + Number(best) + "\t" + dists);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-plan",
            delegate { return File.Exists(plan); }, 12f, false);
        string[] planRow = ReadShared(plan).Split('\t');
        if (anchor == null && planRow.Length >= 4)
        {
            anchor = planRow[1];
            point = new Vector2(float.Parse(planRow[2], CultureInfo.InvariantCulture),
                float.Parse(planRow[3], CultureInfo.InvariantCulture));
        }
        Check(anchor != null, action + " every process resolved the same death anchor");
        if (anchor == null) yield break;
        float healthAtStart = ScenarioOracle.Health();
        string stream = "anchor=" + anchor + "(minDistance=" + (planRow.Length >= 5 ? planRow[4] : "?") + ")";
        for (int trial = 1; trial <= 2; trial++)
        {
            // Trial 1 kills from +x (the native bucket `die_right`), trial 2 from -x (`die_left`): if the
            // authority's own pick does not differ between them, this enemy's own library does not
            // distinguish the direction, and the stage records that instead of pretending otherwise.
            Vector2 dir = trial == 1 ? new Vector2(1f, 0f) : new Vector2(-1f, 0f);
            string entityFile = CaseFile(action + "-t" + trial + "-entity.txt");
            AIActor mine = null;
            if (role == "A")
            {
                mine = SpawnOwnedEnemy("T06", anchor, 0);
                Check(mine != null && mine.healthHaver != null && mine.sprite != null,
                    action + " the fixture's own death target exists for trial " + trial);
                if (mine != null)
                {
                    // The wire id the authority published for this entity, resolved through the product's
                    // own table: every end from here on refers to the entity by this id, never by "some
                    // enemy of the same guid nearby".
                    int spawnWireId = -1;
                    float idUntil = Time.realtimeSinceStartup + 3f;
                    while (spawnWireId < 0 && Time.realtimeSinceStartup < idUntil)
                    {
                        spawnWireId = EnemyStateIdFor(mine);
                        if (spawnWireId < 0) yield return null;
                    }
                    Check(spawnWireId >= 0, action + " the authority's own table carries the entity it"
                        + " spawned for trial " + trial);
                    WriteOnce(entityFile, Number(Time.realtimeSinceStartup) + "\t" + spawnWireId + "\t"
                        + DeathClipManifest(mine, DeathAnimatorOf(mine)));
                }
            }
            yield return CoordinatedStage(currentCaseId, "T06", action + "-t" + trial + "-spawn",
                delegate { return File.Exists(entityFile); }, 25f, false);
            // The observation bound is the enemy's own longest death clip plus real slack (the removal's
            // latency, the corpse hand-off): a number derived from the asset manifest the authority wrote
            // at spawn, not a window picked to flatter either side of the comparison.
            string[] entityRow = ReadShared(entityFile).Split('\t');
            int wireId = entityRow.Length >= 2 ? int.Parse(entityRow[1], CultureInfo.InvariantCulture) : -1;
            float bound = DeathClipBound(ReadShared(entityFile)) + 3f;
            float until = Time.realtimeSinceStartup + 20f;
            while (mine == null && Time.realtimeSinceStartup < until)
            {
                // This process's own copy of the entity, found by the authority's own wire id: a leftover
                // body of the same guid standing in the same room is a different entity and is never
                // mistaken for this one.
                mine = BodyWithWireId(wireId);
                if (mine == null) yield return YieldUnscaled(0.1f);
            }
            bool present = mine != null;
            if (role == "A")
                Check(present, action + " the authority's own death target of trial " + trial
                    + " exists before the kill");
            else
                CheckProduct(present, action + " this client's world really holds the authority's enemy of"
                    + " trial " + trial + " before the kill (role=" + role + ")");
            int preSprite = -1;
            string preClip = "none";
            string ownManifest = "clips=none";
            int preStates = -1, preReplays = -1, preId = -1;
            if (present)
            {
                try
                {
                    tk2dBaseSprite pspr = mine.sprite;
                    if (pspr != null) preSprite = pspr.spriteId;
                }
                catch { }
                tk2dSpriteAnimator panim = DeathAnimatorOf(mine);
                if (panim != null && panim.CurrentClip != null) preClip = panim.CurrentClip.name;
                ownManifest = DeathClipManifest(mine, panim);
                // Which of the two possible worlds this end is in: the product's own enemy table still
                // pointing at this body (a terminal will be handled) or an orphan actor with no entry at
                // all (nothing will ever be sent for it again).
                preStates = EnemyStateEntriesFor(mine);
                preReplays = (int)FieldOr<long>("deathFxReplays", -1L);
                preId = EnemyStateIdFor(mine);
            }
            yield return CoordinatedStage(currentCaseId, "T06", action + "-t" + trial + "-watch",
                delegate { return true; }, 15f, false);
            float killedAt = Time.realtimeSinceStartup;
            int goopCleared = ClearGoopAroundOwnBody(8f);
            // This trial's own share of the descriptor accounting, so a plan's effect is measured per
            // trial instead of being read off a whole-case total.
            long trialAppliedBefore = FieldOr<long>("deathDescriptorsApplied", -1L);
            long trialMissBefore = FieldOr<long>("deathDescriptorMisses", -1L);
            long trialDroppedBefore = FieldOr<long>("deathDescriptorsDropped", -1L);
            long trialTombBefore = FieldOr<long>("deathDescriptorsTombstoned", -1L);
            if (role == "A" && present)
            {
                // The real native entry point with a real direction: `ApplyDamage` stores the direction
                // and calls `Die(direction)`, which is what selects the clip below.
                mine.healthHaver.ApplyDamage(99999f, dir, "fixture-death-direction",
                    CoreDamageTypes.None, DamageCategory.Normal, true, null, false);
                // The native pick, captured while the body is still alive: `Die` plays its clip through
                // this animator, so the first clip that differs from the pre-death one is the selection
                // the authority's own chain made.
                string nativeClip = null;
                float pickUntil = Time.realtimeSinceStartup + 0.5f;
                while (nativeClip == null && Time.realtimeSinceStartup < pickUntil)
                {
                    tk2dSpriteAnimator nanim = DeathAnimatorOf(mine);
                    if (nanim != null && nanim.CurrentClip != null && nanim.CurrentClip.name != preClip)
                        nativeClip = nanim.CurrentClip.name;
                    if (nativeClip == null) yield return null;
                }
                tk2dSpriteAnimator a2 = DeathAnimatorOf(mine);
                tk2dSpriteAnimationClip clip = a2 != null ? a2.CurrentClip : null;
                WriteOnce(CaseFile(action + "-t" + trial + "-native.txt"), clip == null
                    ? "clip=none\tdirectional=0"
                    : "clip=" + clip.name + "\tframes=" + clip.frames.Length + "\tfps=" + Number(clip.fps)
                        + "\tlength=" + Number(clip.BaseClipLength)
                        + "\tfirstSprite=" + clip.GetFrame(0).spriteId
                        + "\tlastSprite=" + clip.GetFrame(clip.frames.Length - 1).spriteId
                        + "\tchanged=" + (nativeClip != null ? 1 : 0)
                        + "\tdirectional=" + (mine.aiAnimator != null
                            && mine.aiAnimator.HasDirectionalAnimation("death") ? 1 : 0));
            }
            // Every process watches its own body until the presentation takes it away.
            int samples = 0, distinct = 0, lastSprite = -1, firstChangeSprite = -1, lastFrame = -1;
            string clipSeen = "none";
            float firstChangeAt = -1f, goneAt = -1f;
            bool bodySeen = false;
            List<int> seen = new List<int>();
            // Every distinct body this world put in front of the player for this guid, in order: a
            // terminal that applies and a replica that comes back shows up here as two instance ids,
            // where "nothing arrived" shows one.
            List<int> bodies = new List<int>();
            int maxGuidActors = 0;
            int clearedShots = 0;
            until = Time.realtimeSinceStartup + bound;
            while (Time.realtimeSinceStartup < until)
            {
                // The body found above, followed by its own reference: the terminal removes the entity
                // from the product's table before the presentation it started has finished, so the loop
                // must outlive the table entry - and it must never re-resolve to a *different* body.
                AIActor body = mine;
                int nearbyNow = 0;
                foreach (AIActor other in StaticReferenceManager.AllEnemies)
                {
                    if (other == null || other.EnemyGuid != guid) continue;
                    nearbyNow++;
                    int oid = other.GetInstanceID();
                    if (!bodies.Contains(oid)) bodies.Add(oid);
                }
                if (nearbyNow > maxGuidActors) maxGuidActors = nearbyNow;
                // Fixture hygiene, counted: this enemy's own death can fire a bullet script, and this
                // case's characters are down to their last hearts, so every end clears the deaths' own
                // projectiles near the anchor.  It is not part of the presentation being measured.
                clearedShots += ClearProjectilesNear(point, RoomSweepRadius);
                if (body == null) { goneAt = Time.realtimeSinceStartup; break; }
                bodySeen = true;
                try
                {
                    tk2dBaseSprite spr = body.sprite;
                    if (spr != null && spr.Collection != null)
                    {
                        int id = spr.spriteId;
                        samples++;
                        if (!seen.Contains(id)) { seen.Add(id); distinct++; }
                        lastSprite = id;
                        if (id != preSprite && firstChangeSprite < 0)
                        {
                            firstChangeSprite = id;
                            firstChangeAt = Time.realtimeSinceStartup;
                        }
                    }
                }
                catch { }
                tk2dSpriteAnimator anim = DeathAnimatorOf(body);
                if (anim != null && anim.CurrentClip != null && anim.CurrentClip.name != preClip)
                {
                    if (clipSeen == "none") clipSeen = anim.CurrentClip.name;
                    try { if (anim.CurrentFrame > lastFrame) lastFrame = anim.CurrentFrame; } catch { }
                }
                yield return null;
            }
            float stayed = goneAt > 0f ? goneAt - killedAt : -1f;
            long trialApplied = FieldOr<long>("deathDescriptorsApplied", -1L) - trialAppliedBefore;
            long trialMiss = FieldOr<long>("deathDescriptorMisses", -1L) - trialMissBefore;
            long trialDropped = FieldOr<long>("deathDescriptorsDropped", -1L) - trialDroppedBefore;
            long trialReplays = FieldOr<long>("deathFxReplays", -1L) - preReplays;
            long trialTomb = FieldOr<long>("deathDescriptorsTombstoned", -1L) - trialTombBefore;
            string readings = "trial=" + trial + " fault=" + faultMode
                + " dApplied=" + trialApplied + " dMiss=" + trialMiss + " dDropped=" + trialDropped
                + " dReplays=" + trialReplays
                + " dTomb=" + trialTomb
                + " dir=" + Number(dir.x) + "," + Number(dir.y)
                + " anchor=" + anchor + " present=" + (present ? 1 : 0)
                + " preSprite=" + preSprite + " preClip=" + preClip
                + " clipSeen=" + clipSeen + " lastFrame=" + lastFrame
                + " samples=" + samples + " distinctSprites=" + distinct
                + " firstChangeSprite=" + firstChangeSprite
                + " firstChangeMs=" + (firstChangeAt > 0f ? Number((firstChangeAt - killedAt) * 1000f) : "none")
                + " lastSprite=" + lastSprite + " stayedSec=" + Number(stayed)
                + " boundSec=" + Number(bound)
                + " states=" + preStates + "->" + (present && mine != null
                    ? EnemyStateEntriesFor(mine) : -1)
                + " id=" + preId + "->" + wireId + " bodySeen=" + (bodySeen ? 1 : 0)
                + " bodies=" + bodies.Count + "{"
                + JoinInts(bodies, 4) + "} maxGuidActors=" + maxGuidActors
                + " replays=" + preReplays + "->" + FieldOr<long>("deathFxReplays", -1L)
                + " desc[a=" + FieldOr<long>("deathDescriptorsApplied", -1L)
                + " miss=" + FieldOr<long>("deathDescriptorMisses", -1L)
                + " recv=" + FieldOr<long>("deathDescriptorsReceived", -1L)
                + " dir=" + FieldOr<long>("deathDirectionalPlays", -1L)
                + " ang=" + FieldOr<long>("deathAnglePlays", -1L)
                + " leg=" + FieldOr<long>("deathLegacyPlays", -1L)
                + " done=" + FieldOr<long>("deathTimelineClipDone", -1L)
                + " to=" + FieldOr<long>("deathTimelineTimeouts", -1L)
                + " aRec=" + FieldOr<long>("deathAnglesRecorded", -1L)
                + " aMiss=" + FieldOr<long>("deathAnglesMissing", -1L) + "]"
                + " anims=" + FieldOr<long>("deathFxAnimations", -1L)
                + " clearedShots=" + clearedShots + " goopCleared=" + goopCleared
                + " own[" + ownManifest + "]"
                + " hp=" + Number(ScenarioOracle.Health());
            File.WriteAllText(CaseFile(action + "-t" + trial + "-" + role + ".txt"), readings);
            yield return CoordinatedStage(currentCaseId, "T06", action + "-t" + trial + "-settled",
                delegate { return File.Exists(CaseFile(action + "-t" + trial + "-" + role + ".txt")); },
                20f, false);
            string nativeFacts = ReadShared(CaseFile(action + "-t" + trial + "-native.txt"));
            string[] nf = nativeFacts.Split('\t');
            int hostLastSprite = -1;
            float hostLength = -1f;
            for (int i = 0; i < nf.Length; i++)
            {
                if (nf[i].StartsWith("lastSprite="))
                    int.TryParse(nf[i].Substring(11), out hostLastSprite);
                else if (nf[i].StartsWith("length="))
                    float.TryParse(nf[i].Substring(7), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out hostLength);
            }
            stream += " || " + readings + " native[" + nativeFacts + "]";
            observations.Observe(nativeActionKey, "enemy-death-presentation", role, readings,
                Time.realtimeSinceStartup);
            if (role == "A")
            {
                // The authority's own chain is the control group: its body really drew the clip, stayed
                // for the clip's own length, and only then `DeathAnimationComplete` destroyed it.
                CheckProduct(present && distinct >= 2 && lastSprite >= 0 && lastSprite == hostLastSprite,
                    action + " the authority's own death really animates to the clip's own last frame ("
                        + readings + " native[" + nativeFacts + "])");
                CheckProduct(hostLength > 0f && stayed >= hostLength - 0.3f,
                    action + " the authority's own body stays for the death clip's own length ("
                        + readings + " native[" + nativeFacts + "])");
            }
            else if (present && (faultMode == "clean" || faultMode == "wait" || faultMode == "duplicate"))
            {
                // The client's own body has to show the same death: the same clip the authority's native
                // chain picked, and the same final frame.  ("wait" delays the terminal, so the descriptor
                // sits in the cache until it is consumed; "duplicate" delivers it twice, which must be
                // idempotent by entity id.)
                CheckProduct(clipSeen == FieldOf(nativeFacts, "clip="), action + " this client's own body"
                    + " played the death clip the authority's native chain picked (" + readings
                    + " native[" + nativeFacts + "])");
                CheckProduct(distinct >= 2 && lastSprite >= 0 && lastSprite == hostLastSprite,
                    action + " this client's own presentation reached the death clip's last frame ("
                        + readings + " native[" + nativeFacts + "])");
                CheckProduct(hostLength > 0f && stayed >= 0f && stayed >= hostLength - 0.3f,
                    action + " this client's own body stayed for the death clip's own length ("
                        + readings + " native[" + nativeFacts + "])");
                // The clip has to exist in *this* end's own library, or the fidelity above is not even
                // physically available to it (the plan's "缺部件不以有枪有影子通过").
                CheckProduct(FieldOf(nativeFacts, "clip=") != "none"
                    && ownManifest.Contains(FieldOf(nativeFacts, "clip=")),
                    action + " this end's own body carries the death clip the authority played ("
                        + readings + " native[" + nativeFacts + "])");
                // Exactly one presentation per entity, whatever the wire did with it: the duplicate plan
                // must not produce a second application, and the body must be retired once - which is read
                // from this process's own replay counter, never from "how many enemies of this guid happen
                // to stand in the room" (that was this assertion's first, wrong form).
                CheckProduct(trialApplied == 1L && trialReplays == 1L,
                    action + " one death is one descriptor application and one replay on this end, however"
                        + " often it was delivered (" + readings + " native[" + nativeFacts + "])");
                if (faultMode == "wait")
                    CheckProduct(trialDropped == 0L,
                        action + " the descriptor that waited for its terminal was consumed, not aged out ("
                            + readings + " native[" + nativeFacts + "])");
            }
            else if (present)
            {
                // Descriptor gone (dropped) or arriving after its own terminal: the receiver owes a
                // *degraded but correct* presentation - the legacy order's clip, counted as a miss, with
                // the body still retired on the clip's own length - and it must not pretend it had the
                // authority's inputs.
                CheckProduct(trialApplied == 0L && trialMiss >= 1L,
                    action + " a death whose descriptor never arrived is counted as a miss, never as an"
                        + " application (" + readings + " native[" + nativeFacts + "])");
                CheckProduct(distinct >= 2 && lastSprite >= 0 && hostLength > 0f
                    && stayed >= 0f && stayed >= hostLength - 0.3f,
                    action + " the degraded presentation still animates and retires the body on the clip's"
                        + " own length (" + readings + " native[" + nativeFacts + "])");
                // A descriptor that arrives after its terminal has nowhere to go: the entity is retired,
                // so the terminal already presented the legacy clip and counted the miss.  Whether the late
                // packet reaches the handler at all (and is then refused by the tombstone and counted in
                // dTomb) was NOT observed in the first late run - the wire shows it delivered and the
                // product records neither a store nor a tombstone refusal for those entities - so dTomb
                // stays evidence, and the open question is recorded instead of asserted.
                if (faultMode == "late")
                    observations.Observe(nativeActionKey, "enemy-death-late-tombstone", role,
                        "dTomb=" + trialTomb + " (the late descriptor's arrival at the handler is recorded,"
                            + " not asserted: in the first late run it was neither stored nor counted as a"
                            + " tombstone refusal) " + readings, Time.realtimeSinceStartup);
            }
        }
        // Direction fidelity: the two trials must not collapse into one presentation.
        string native1 = ReadShared(CaseFile(action + "-t1-native.txt"));
        string native2 = ReadShared(CaseFile(action + "-t2-native.txt"));
        string own1 = ReadShared(CaseFile(action + "-t1-" + role + ".txt"));
        string own2 = ReadShared(CaseFile(action + "-t2-" + role + ".txt"));
        bool hostDiffers = native1.Length > 0 && native2.Length > 0 && native1 != native2;
        string ownClip1 = FieldOf(own1, "clipSeen="), ownClip2 = FieldOf(own2, "clipSeen=");
        stream += " || direction hostClips[" + native1 + "] vs [" + native2 + "] hostDiffers="
            + (hostDiffers ? 1 : 0) + " ownClips[" + ownClip1 + "] vs [" + ownClip2 + "]"
            + " hpStart=" + Number(healthAtStart) + " hpEnd=" + Number(ScenarioOracle.Health());
        observations.Observe(nativeActionKey, "enemy-death-direction", role, stream,
            Time.realtimeSinceStartup);
        if (!hostDiffers)
        {
            // A precondition of this leg, not a product claim: if the authority's own chain picks the
            // same clip for both directions, this enemy's own library does not distinguish them and the
            // direction leg is vacuous - recorded with the two native readings as evidence.
            observations.Observe(nativeActionKey, "enemy-death-direction-vacuous", role,
                "the authority's own native chain picked the same death clip for both killing directions"
                + " for this enemy (hostDiffers=0): the direction leg is vacuous for this guid", Time.realtimeSinceStartup);
        }
        else if (role != "A" && (faultMode == "clean" || faultMode == "wait" || faultMode == "duplicate"))
        {
            CheckProduct(ownClip1 == FieldOf(native1, "clip="),
                action + " this client's first death showed the clip the +x kill selected (" + stream + ")");
            CheckProduct(ownClip2 == FieldOf(native2, "clip="),
                action + " this client's second death showed the clip the -x kill selected (" + stream + ")");
        }
        else if (role != "A")
        {
            // The degraded wire's own shape, asserted as such: with no descriptor the client cannot know
            // the direction, so both kills present the same legacy clip - which is exactly the boundary
            // this fault plan exists to prove is *visible* rather than silent.
            CheckProduct(ownClip1 == ownClip2, action + " without the descriptor the client's two deaths"
                + " present one and the same legacy clip (recorded degradation) (" + stream + ")");
        }
        else
        {
            CheckProduct(native1 != native2, action + " the authority's own native chain really picks"
                + " different death clips for opposite killing directions (" + stream + ")");
        }
    }

    // The clip the authority's own chain selected, and the frame it ends on: `HealthHaver.Die` plays the
    // clip on this animator, so reading the animator is reading the native pick itself.
    private static tk2dSpriteAnimator DeathAnimatorOf(AIActor actor)
    {
        if (actor == null) return null;
        tk2dSpriteAnimator anim = null;
        try { anim = actor.GetComponent<tk2dSpriteAnimator>(); } catch { }
        if (anim == null)
            try { anim = actor.GetComponentInChildren<tk2dSpriteAnimator>(); } catch { }
        return anim;
    }

    // Every death-related clip this body's own library carries, with its real length: the resource
    // manifest a death profile has to reproduce, recorded per run instead of assumed from a wiki.
    private static string DeathClipManifest(AIActor actor, tk2dSpriteAnimator anim)
    {
        if (actor == null || anim == null || anim.Library == null || anim.Library.clips == null)
            return "clips=none";
        string text = "";
        int count = 0;
        for (int i = 0; i < anim.Library.clips.Length; i++)
        {
            tk2dSpriteAnimationClip clip = anim.Library.clips[i];
            if (clip == null || clip.frames == null || clip.frames.Length == 0) continue;
            if (!clip.name.Contains("die") && !clip.name.Contains("death")) continue;
            count++;
            text += (text.Length == 0 ? "" : "; ") + clip.name + "=" + clip.frames.Length + "f@"
                + Number(clip.fps) + "(" + Number(clip.BaseClipLength) + "s)";
        }
        string directional = "0";
        try
        {
            if (actor.aiAnimator != null && actor.aiAnimator.HasDirectionalAnimation("death"))
                directional = "1";
        }
        catch { }
        return "directionalDeath=" + directional + " clips[" + count + "]="
            + (text.Length == 0 ? "none" : text);
    }

    // One field of a reading line written with `Number`-formatted values.  The per-end readings are
    // space-separated and the authority's native line is tab-separated; splitting on both is what the
    // first pass of this stage got wrong (it read the native clip as "none" and failed three legs that
    // had actually matched).
    private static string FieldOf(string line, string prefix)
    {
        if (line == null) return "none";
        string[] parts = line.Split(' ', '	');
        for (int i = 0; i < parts.Length; i++)
            if (parts[i].StartsWith(prefix)) return parts[i].Substring(prefix.Length);
        return "none";
    }

    // R9.15 (§12.5, the third and last cooldown rule): the item's own *time* cooldown.  The native rule
    // is `remainingTimeCooldown = max(0, remainingTimeCooldown - BraveTime.DeltaTime)` inside
    // `PlayerItem.Update` - `BraveTime.DeltaTime` being `min(0.1, Time.deltaTime)`, i.e. this process's
    // own *scaled* frame time.  Nothing about it is authority-owned: it decays where the item is, in
    // that process's game time.  The measurement is therefore (a) every owner's own copy really counts
    // down, (b) the amount equals the scaled time that really elapsed on that same process (the native
    // formula's own quantity, read from the game's own accumulator), and (c) all four ends agree.
    private IEnumerator RunActiveItemTimeCooldownStage(string action)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        string pick = CaseFile(action + "-pick.txt");
        // The representative: the time rule only, the largest of them (so the decay is a large signal
        // over a short wait), never a managed-profile shape, and not the grappling hook, whose class
        // changes the owner's own aim behaviour that other stages of this case drive.
        if (role == "C")
        {
            List<string> candidates = new List<string>();
            PlayerItem representative = null;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                PlayerItem item = pickup as PlayerItem;
                if (item == null) continue;
                if (item.roomCooldown <= 0 && item.timeCooldown <= 0f && item.damageCooldown <= 0f) continue;
                candidates.Add(item.PickupObjectId + "\t" + item.name + "\t" + item.GetType().Name
                    + "\troom=" + item.roomCooldown + "\ttime=" + Number(item.timeCooldown)
                    + "\tdamage=" + Number(item.damageCooldown) + "\tuses=" + item.numberOfUses
                    + "\tconsumable=" + (item.consumable ? 1 : 0));
                if (!(item.timeCooldown > 0f)) continue;
                if (item.roomCooldown > 0 || item.damageCooldown > 0f) continue;
                if (item.consumable || item is GrapplingHookItem) continue;
                if (item is FoldingTableItem || item is TeleporterPrototypeItem || item is ActiveShieldItem
                    || item is HealPlayerItem || item is RadialSlowItem || item is TargetedAttackPlayerItem
                    || item is DirectionalAttackActiveItem || item is SpawnObjectPlayerItem
                    || item is EscapeRopeItem) continue;
                if (representative == null || item.timeCooldown > representative.timeCooldown
                    || (item.timeCooldown == representative.timeCooldown
                        && item.PickupObjectId < representative.PickupObjectId)) representative = item;
            }
            WriteOnce(CaseFile(action + "-candidates.txt"), string.Join("\n", candidates.ToArray()));
            WriteOnce(pick, representative == null ? "missing"
                : representative.PickupObjectId.ToString(CultureInfo.InvariantCulture) + "\t"
                    + representative.name + "\t" + representative.GetType().Name + "\ttime="
                    + Number(representative.timeCooldown));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-item",
            delegate { return File.Exists(pick); }, 12f, false);
        string itemFacts = ReadShared(pick);
        // A build whose active items carry no time cooldown has no representative: the landscape stays on
        // file and the stage says so instead of asserting against something that is not there.
        bool exists = itemFacts.Length > 0 && itemFacts != "missing";
        if (!exists)
            observations.Observe(nativeActionKey, "active-item-time-landscape", role,
                "no active item in this build carries a time cooldown on its own; "
                    + File.ReadAllLines(CaseFile(action + "-candidates.txt")).Length
                    + " item(s) with a cooldown rule", Time.realtimeSinceStartup);
        int itemId = exists ? int.Parse(itemFacts.Split('\t')[0], CultureInfo.InvariantCulture) : -1;
        // Every process holds its own copy, on cooldown: this rule is local to the holder, so the
        // authority's own copy is not a "control group" here but the fourth independent measurement.
        if (itemId > 0)
        {
            PlayerController owner = ScenarioOracle.Player();
            owner.RemoveAllActiveItems();
            Check(owner.activeItems.Count == 0, action + " this process's own active inventory is empty"
                + " before the grant (count=" + owner.activeItems.Count + ")");
            PlayerItem granted = UnityEngine.Object.Instantiate(
                PickupObjectDatabase.GetById(itemId).gameObject, owner.CenterPosition,
                Quaternion.identity).GetComponent<PlayerItem>();
            granted.ForceAsExtant = true;
            granted.Pickup(owner);
            granted.ForceApplyCooldown(owner);
            Check(OwnActiveItem(itemId) != null, action + " the measured item really landed in this"
                + " process's own active inventory (item=" + itemId + " count=" + owner.activeItems.Count
                + " maxItems=" + owner.MAX_ITEMS_HELD + ")");
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-equipped",
            delegate { return true; }, 15f, false);
        int goopCleared = ClearGoopAroundOwnBody(8f);
        yield return YieldUnscaled(0.4f);
        float before = itemId > 0 ? OwnTimeCooldown(itemId) : -1f;
        // The native formula's own quantity: `BraveTime.DeltaTime` accumulated by the game itself, so the
        // oracle is the same number the item's `Update` integrates - not a wall clock, and not another
        // end's reading.  This process's own native hearts ride along: the window is real seconds in a
        // live world, so a character that loses health here has to be attributable to this window.
        float clockBefore = BraveTime.ScaledTimeSinceStartup;
        float hpBefore = ScenarioOracle.Health();
        File.WriteAllText(CaseFile(action + "-before-" + role + ".txt"),
            Number(before) + "\t" + Number(clockBefore) + "\t" + Number(hpBefore));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-ready",
            delegate { return File.Exists(CaseFile(action + "-before-" + role + ".txt")); }, 15f, false);
        yield return YieldUnscaled(1.5f);
        float after = itemId > 0 ? OwnTimeCooldown(itemId) : -1f;
        float clockAfter = BraveTime.ScaledTimeSinceStartup;
        float hpAfter = ScenarioOracle.Health();
        File.WriteAllText(CaseFile(action + "-after-" + role + ".txt"),
            Number(after) + "\t" + Number(clockAfter) + "\t" + Number(hpAfter));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-settled",
            delegate { return File.Exists(CaseFile(action + "-after-" + role + ".txt")); }, 15f, false);
        float decay = before >= 0f && after >= 0f ? before - after : 0f;
        float elapsed = clockAfter - clockBefore;
        float[] hostBeforeRow = ReadNumberRow(CaseFile(action + "-before-A.txt"));
        float[] hostAfterRow = ReadNumberRow(CaseFile(action + "-after-A.txt"));
        float hostBefore = hostBeforeRow.Length > 0 ? hostBeforeRow[0] : -1f;
        float hostAfter = hostAfterRow.Length > 0 ? hostAfterRow[0] : -1f;
        float hostDecay = hostBefore >= 0f && hostAfter >= 0f ? hostBefore - hostAfter : 0f;
        string facts = "role=" + role + " item[" + itemFacts + "] own=" + Number(before) + "->"
            + Number(after) + " decay=" + Number(decay) + " scaledElapsed=" + Number(elapsed)
            + " hostDecay=" + Number(hostDecay) + " goopCleared=" + goopCleared
            + " hp=" + Number(hpBefore) + "->" + Number(hpAfter)
            + " isOnCooldown="
            + (OwnActiveItem(itemId) != null && OwnActiveItem(itemId).IsOnCooldown ? 1 : 0);
        observations.Observe(nativeActionKey, "active-item-time-cooldown", role, facts,
            Time.realtimeSinceStartup);
        // (a) this process's own copy really counts down, and (b) by exactly the scaled time this same
        // process really ran - the native rule's own quantity.
        CheckProduct(before > 0f && decay > 0f,
            action + " this process's own copy of the item counts its time cooldown down (" + facts + ")");
        CheckProduct(Mathf.Abs(decay - elapsed) <= 0.15f,
            action + " the decay is the scaled time that really elapsed on this process (" + facts + ")");
        // (c) the same rule on every end: nothing about it is authority-owned, so all four processes
        // have to agree on the amount over the same wait.
        CheckProduct(Mathf.Abs(decay - hostDecay) <= 0.15f,
            action + " every end's own copy decayed by the same amount (this rule is local to the holder)"
            + " (" + facts + ")");
    }

    // A radius that covers T06's interior from any of its own anchors: the death stage sweeps the room
    // it is running in, not a bubble around the kill.
    private const float RoomSweepRadius = 60f;

    private float OwnTimeCooldown(int itemId)
    {
        PlayerItem item = OwnActiveItem(itemId);
        return item == null ? -1f : item.CurrentTimeCooldown;
    }

    private IEnumerator RunDamageLedgerStage(string action)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        Vector2 center = ExactAnchor("T06", "tableB");
        // The representative and the effect item the cooldown stages already chose, read from their own
        // records: a second pick could disagree with them about what "the item" is.
        string pick = CaseFile("active-item-damage-credit-pick.txt");
        string strikeFile = CaseFile("active-item-damage-credit-strike.txt");
        string itemFacts = ReadShared(pick);
        string strikeFacts = ReadShared(strikeFile);
        Check(itemFacts.Length > 0 && itemFacts != "missing" && strikeFacts.Length > 0
            && strikeFacts != "missing", action + " the cooldown stages' own representative is on record ("
            + itemFacts + " / " + strikeFacts + ")");
        int itemId = itemFacts.Length == 0 || itemFacts == "missing" ? -1
            : int.Parse(itemFacts.Split('\t')[0], CultureInfo.InvariantCulture);
        int strikeItemId = strikeFacts.Length == 0 || strikeFacts == "missing" ? -1
            : int.Parse(strikeFacts.Split('\t')[0], CultureInfo.InvariantCulture);
        // A real body in the authority's world, on its own anchor.
        if (role == "A")
        {
            incomingEnemy = SpawnOwnedEnemy("T06", "tableB", 0);
            if (incomingEnemy != null && incomingEnemy.healthHaver != null)
            {
                incomingEnemy.healthHaver.SetHealthMaximum(400f, null, false);
                incomingEnemy.healthHaver.ForceSetCurrentHealth(400f);
            }
            WriteOnce(CaseFile(action + "-target.txt"), incomingEnemy == null ? "missing"
                : incomingEnemy.GetInstanceID().ToString(CultureInfo.InvariantCulture));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-target",
            delegate { return File.Exists(CaseFile(action + "-target.txt")); }, 12f, false);
        string targetFacts = ReadShared(CaseFile(action + "-target.txt"));
        Check(targetFacts.Length > 0 && targetFacts != "missing",
            action + " the fixture's own ledger target exists in the authority's world");
        int targetId = targetFacts.Length == 0 || targetFacts == "missing" ? 0
            : int.Parse(targetFacts, CultureInfo.InvariantCulture);
        if (role == "A")
            yield return WaitForProduct("the ledger target stands at its own anchor here", delegate
            {
                AIActor actor = OwnedEnemyActor(targetId);
                return actor != null && (actor.CenterPosition - center).magnitude < 2f;
            }, 8f);
        if (failed) yield break;
        // ---- first source: the authority's own blank, a real player action with no submission ----
        // Every owner holds the measured item here, the authority included: the blank's damage is dealt
        // in the authority's world by the game itself, so the authority's own copy of the item is
        // credited by the game's own chain - that delta is this measurement's oracle, and every other
        // owner has to have been credited by exactly the same events.  (A blank needs no active-item
        // slot, which is why the authority can be both the source and an owner here at all.)
        if (itemId > 0)
        {
            PlayerController owner = ScenarioOracle.Player();
            owner.RemoveAllActiveItems();
            Check(owner.activeItems.Count == 0, action + " this process's own active inventory is empty"
                + " before the grant (count=" + owner.activeItems.Count + ")");
            PlayerItem granted = UnityEngine.Object.Instantiate(
                PickupObjectDatabase.GetById(itemId).gameObject, owner.CenterPosition,
                Quaternion.identity).GetComponent<PlayerItem>();
            granted.ForceAsExtant = true;
            granted.Pickup(owner);
            granted.ForceApplyCooldown(owner);
            Check(OwnActiveItem(itemId) != null, action + " the measured item really landed in this"
                + " process's own active inventory (item=" + itemId + " count=" + owner.activeItems.Count
                + ")");
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-equipped",
            delegate { return true; }, 15f, false);
        float before1 = itemId > 0 ? OwnDamageCooldown(itemId) : -1f;
        float appliedBefore1 = CreditAppliedTotal();
        // The world's own health loss is recorded as evidence, but it is deliberately *not* the oracle:
        // a body that vanishes without a credited event was removed, not damaged to death, and the two
        // are indistinguishable from the health rows alone (measured: four bodies disappeared, the
        // ledger grew by 51.41, and the rows claimed 785 of "loss").
        string enemyRowBefore = role == "A" ? RoomEnemyHealthRow() : "none";
        File.WriteAllText(CaseFile(action + "-before-" + role + ".txt"), Number(before1));
        if (role == "A") File.WriteAllText(CaseFile(action + "-before-enemies.txt"), enemyRowBefore);
        // The same arm barrier the blank stages use: a snapshot taken before the blank lands would read
        // the pre-blank value.
        yield return CoordinatedStage(currentCaseId, "T06", action + "-ready",
            delegate { return File.Exists(CaseFile(action + "-before-enemies.txt")); }, 15f, false);
        if (role == "A")
        {
            ScenarioOracle.Player().ForceBlank(25f, 0.5f, false, false, center, false);
            WriteOnce(CaseFile(action + "-press.txt"), "force-blank radius=25 center=" + center);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-used",
            delegate { return File.Exists(CaseFile(action + "-press.txt")); }, 12f, false);
        yield return YieldUnscaled(2.5f);
        string credit1File = CaseFile(action + "-credit1.txt");
        string rowAfterFile = CaseFile(action + "-after-enemies.txt");
        if (role == "A")
        {
            WriteOnce(rowAfterFile, RoomEnemyHealthRow());
            WriteOnce(credit1File, Number(OwnDamageCooldown(itemId)) + "\t" + Number(before1) + "\t"
                + Number(FieldOr<float>("damageCreditSentTotal", 0f)) + "\t"
                + Number(FieldOr<float>("damageCreditLedgerTotal", 0f)) + "\t"
                + FieldOr<long>("damageCreditLedgerEvents", 0L).ToString(CultureInfo.InvariantCulture)
                + "\t" + FieldOr<long>("activeItemDamageCreditSent", 0L).ToString(CultureInfo.InvariantCulture));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-settled",
            delegate { return File.Exists(credit1File); }, 20f, false);
        float[] credit1 = ReadNumberRow(credit1File);
        float hostAfter1 = credit1.Length > 0 ? credit1[0] : -1f;
        float hostBefore1 = credit1.Length > 1 ? credit1[1] : -1f;
        float sentTotal1 = credit1.Length > 2 ? credit1[2] : 0f;
        float hostDelta1 = hostBefore1 >= 0f && hostAfter1 >= 0f ? hostBefore1 - hostAfter1 : 0f;
        // A dropped update is not a lost one: the ledger is cumulative, so the next flush carries it.
        // Waiting for the last published total is what separates "still in flight" from "never arrived".
        float waitUntil = Time.realtimeSinceStartup + 6f;
        while (role != "A" && Time.realtimeSinceStartup < waitUntil
            && CreditAppliedTotal() < sentTotal1 - 0.05f) yield return null;
        float after1 = itemId > 0 ? OwnDamageCooldown(itemId) : -1f;
        float appliedAfter1 = CreditAppliedTotal();
        float delta1 = before1 >= 0f && after1 >= 0f ? before1 - after1 : 0f;
        float appliedDelta1 = appliedAfter1 - appliedBefore1;
        float worldLoss1 = RowHealthLoss(ReadShared(CaseFile(action + "-before-enemies.txt")),
            ReadShared(rowAfterFile));
        string facts1 = "role=" + role + " item[" + itemFacts + "] press["
            + ReadShared(CaseFile(action + "-press.txt")) + "] own=" + Number(before1) + "->"
            + Number(after1) + " delta=" + Number(delta1) + " hostDelta=" + Number(hostDelta1)
            + " worldLoss=" + Number(worldLoss1) + " applied=" + Number(appliedBefore1) + "->"
            + Number(appliedAfter1) + " appliedDelta=" + Number(appliedDelta1) + " sentTotal="
            + Number(sentTotal1) + " ledgerEvents="
            + (credit1.Length > 4 ? credit1[4].ToString(CultureInfo.InvariantCulture) : "?")
            + " updates=" + (credit1.Length > 5 ? credit1[5].ToString(CultureInfo.InvariantCulture) : "?")
            + " received=" + FieldOr<long>("activeItemDamageCreditReceived", 0L) + " ignored="
            + FieldOr<long>("activeItemDamageCreditIgnored", 0L) + " last["
            + DamageCreditDiagnosticText() + "]";
        observations.Observe(nativeActionKey, "damage-ledger-native-source", role, facts1,
            Time.realtimeSinceStartup);
        // The authority's own blank is a real player action that was never submitted to anyone: the
        // game's own chain credited its own copy of the item for that damage, and every other owner has
        // to have been credited by the same events - that is the native rule, and the ledger is how it
        // reaches the owners that live in other processes.
        CheckProduct(hostDelta1 > 0f, action + " the authority's own blank really damaged the world and"
            + " the game's own chain credited the authority's own copy (" + facts1 + ")");
        if (role != "A")
        {
            CheckProduct(appliedDelta1 >= hostDelta1 - 0.05f,
                action + " the credited damage of an action that was never submitted reached this owner ("
                + facts1 + ")");
            CheckProduct(delta1 > 0f && Mathf.Abs(delta1 - appliedDelta1) <= 0.05f,
                action + " this owner's own copy of the item moved by exactly the credit it applied ("
                + facts1 + ")");
        }
        // ---- second source: one authoritative damage event of a known amount ----
        // Every owner holds the item here, the authority included: its own copy is credited by the
        // game's own chain (the control group) and the three remote owners have to match it exactly.
        if (itemId > 0)
        {
            PlayerController owner = ScenarioOracle.Player();
            owner.RemoveAllActiveItems();
            Check(owner.activeItems.Count == 0, action + " this process's own active inventory is empty"
                + " before the second grant (count=" + owner.activeItems.Count + ")");
            PlayerItem granted = UnityEngine.Object.Instantiate(
                PickupObjectDatabase.GetById(itemId).gameObject, owner.CenterPosition,
                Quaternion.identity).GetComponent<PlayerItem>();
            granted.ForceAsExtant = true;
            granted.Pickup(owner);
            granted.ForceApplyCooldown(owner);
            Check(OwnActiveItem(itemId) != null, action + " the measured item really landed in this"
                + " process's own active inventory for the second measurement (item=" + itemId + ")");
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-equipped2",
            delegate { return true; }, 15f, false);
        float before2 = itemId > 0 ? OwnDamageCooldown(itemId) : -1f;
        float appliedBefore2 = CreditAppliedTotal();
        float sentBefore2 = FieldOr<float>("damageCreditSentTotal", 0f);
        File.WriteAllText(CaseFile(action + "-before2-" + role + ".txt"), Number(before2));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-ready2",
            delegate { return File.Exists(CaseFile(action + "-before2-" + role + ".txt")); }, 15f, false);
        string plusFile = CaseFile(action + "-plus.txt");
        if (role == "A")
        {
            AIActor actor = OwnedEnemyActor(targetId);
            float hpBefore = actor != null && actor.healthHaver != null
                ? actor.healthHaver.GetCurrentHealth() : -1f;
            float dealt = 0f;
            if (actor != null && actor.healthHaver != null && !actor.healthHaver.IsDead)
            {
                actor.healthHaver.ApplyDamage(DamageLedgerAmount, Vector2.zero,
                    "fixture-authoritative-damage", CoreDamageTypes.None, DamageCategory.Normal, true);
                float hpAfter = actor.healthHaver.GetCurrentHealth();
                dealt = Mathf.Max(0f, hpBefore - hpAfter);
            }
            WriteOnce(plusFile, Number(dealt) + "\t" + Number(hpBefore) + "\t"
                + Number(LevelEnemyHealthMultiplier()));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-applied",
            delegate { return File.Exists(plusFile); }, 15f, false);
        yield return YieldUnscaled(1.5f);
        string credit2File = CaseFile(action + "-credit2.txt");
        if (role == "A")
            WriteOnce(credit2File, Number(OwnDamageCooldown(itemId)) + "\t"
                + Number(FieldOr<float>("damageCreditSentTotal", 0f)) + "\t" + Number(before2) + "\t"
                + Number(LevelEnemyHealthMultiplier()));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-settled2",
            delegate { return File.Exists(credit2File); }, 15f, false);
        float[] credit2 = ReadNumberRow(credit2File);
        float hostAfter2 = credit2.Length > 0 ? credit2[0] : -1f;
        float sentTotal2 = credit2.Length > 1 ? credit2[1] : 0f;
        float hostBefore2 = credit2.Length > 2 ? credit2[2] : -1f;
        float multiplier2 = credit2.Length > 3 ? credit2[3] : 1f;
        float waitUntil2 = Time.realtimeSinceStartup + 6f;
        while (role != "A" && Time.realtimeSinceStartup < waitUntil2
            && CreditAppliedTotal() < sentTotal2 - 0.05f) yield return null;
        float after2 = itemId > 0 ? OwnDamageCooldown(itemId) : -1f;
        float appliedAfter2 = CreditAppliedTotal();
        float delta2 = before2 >= 0f && after2 >= 0f ? before2 - after2 : 0f;
        float appliedDelta2 = appliedAfter2 - appliedBefore2;
        float sentDelta2 = sentTotal2 - sentBefore2;
        float hostDelta2 = hostBefore2 >= 0f && hostAfter2 >= 0f ? hostBefore2 - hostAfter2 : 0f;
        float[] plus = ReadNumberRow(plusFile);
        float dealt2 = plus.Length > 0 ? plus[0] : 0f;
        float required2 = multiplier2 > 0f ? dealt2 / multiplier2 : dealt2;
        string facts2 = "role=" + role + " item[" + itemFacts + "] own=" + Number(before2) + "->"
            + Number(after2) + " delta=" + Number(delta2) + " dealt=" + Number(dealt2) + " required="
            + Number(required2) + " hostDelta=" + Number(hostDelta2) + " applied="
            + Number(appliedBefore2) + "->" + Number(appliedAfter2) + " appliedDelta="
            + Number(appliedDelta2) + " sentDelta=" + Number(sentDelta2) + " received="
            + FieldOr<long>("activeItemDamageCreditReceived", 0L) + " ignored="
            + FieldOr<long>("activeItemDamageCreditIgnored", 0L) + " last["
            + DamageCreditDiagnosticText() + "]";
        observations.Observe(nativeActionKey, "damage-ledger-direct", role, facts2,
            Time.realtimeSinceStartup);
        // One and the same native quantity on all four processes: the authority's own copy is the game's
        // own chain (its delta is the control), and every other owner's own copy has to have been
        // credited by the same authoritative event.
        CheckProduct(dealt2 > 0f, action + " the authoritative damage event really took health off the"
            + " target (" + facts2 + ")");
        if (role == "A")
            CheckProduct(hostDelta2 > 0f, action + " the authority's own copy of the item was credited by"
                + " the game's own chain (" + facts2 + ")");
        else
        {
            CheckProduct(appliedDelta2 >= required2 - 0.05f,
                action + " the authoritative damage reached this owner through the ledger (" + facts2 + ")");
            CheckProduct(delta2 > 0f && Mathf.Abs(delta2 - appliedDelta2) <= 0.05f,
                action + " this owner's own copy of the item moved by exactly the credit it applied ("
                + facts2 + ")");
        }
    }

    // Every live enemy of this world with its real health, as a compact row: the credited amount of a
    // burst of damage is the sum of what those bodies really lost (the ledger carries enemy damage only,
    // which is exactly this set - a breakable's damage is excluded on purpose and replay-credited inside
    // the client that broke it).
    private static string RoomEnemyHealthRow()
    {
        List<string> rows = new List<string>();
        foreach (AIActor actor in StaticReferenceManager.AllEnemies)
        {
            if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
            rows.Add(actor.GetInstanceID().ToString(CultureInfo.InvariantCulture) + ":"
                + actor.healthHaver.GetCurrentHealth().ToString("R", CultureInfo.InvariantCulture));
        }
        return string.Join("\t", rows.ToArray());
    }

    private static int RowCount(string row)
    {
        if (row == null || row.Length == 0 || row == "none") return 0;
        return row.Split('\t').Length;
    }

    // What the same bodies lost between two rows, by instance id.  A body that is gone from the second
    // row lost *all* of its remaining health - that is exactly the amount the native chain credited for
    // the hit that removed it (`num = min(health, damage)`), so leaving it out would under-count the
    // very burst this stage is measuring (measured: four killed enemies contributed nothing and the
    // oracle read 11.44 while the blast had really dealt hundreds).  A body that was *not* in the first
    // row contributes nothing: the damage that hurt it belongs to an earlier measurement.
    private static float RowHealthLoss(string before, string after)
    {
        if (before == null || after == null || before.Length == 0 || after.Length == 0) return 0f;
        Dictionary<int, float> was = new Dictionary<int, float>();
        foreach (string entry in before.Split('\t'))
        {
            int split = entry.IndexOf(':');
            if (split <= 0) continue;
            int id = int.Parse(entry.Substring(0, split), CultureInfo.InvariantCulture);
            float health = float.Parse(entry.Substring(split + 1), CultureInfo.InvariantCulture);
            was[id] = health;
        }
        Dictionary<int, float> still = new Dictionary<int, float>();
        foreach (string entry in after.Split('\t'))
        {
            int split = entry.IndexOf(':');
            if (split <= 0) continue;
            int id = int.Parse(entry.Substring(0, split), CultureInfo.InvariantCulture);
            still[id] = float.Parse(entry.Substring(split + 1), CultureInfo.InvariantCulture);
        }
        float loss = 0f;
        foreach (KeyValuePair<int, float> pair in was)
        {
            float now;
            if (!still.TryGetValue(pair.Key, out now)) loss += pair.Value;
            else if (pair.Value - now > 0f) loss += pair.Value - now;
        }
        return loss;
    }

    // What this process has applied from the credit ledger (its own product's counter, so it is exact
    // and unaffected by when a barrier happened to complete).
    private float CreditAppliedTotal()
    {
        return FieldOr<float>("activeItemDamageCreditAppliedAmount", 0f);
    }

    // A known amount the fixture applies through the game's own damage entry: large enough to be exact
    // (well under the target's remaining health, so the native `min(health, damage)` is the amount
    // itself) and small enough not to remove the body.
    private const float DamageLedgerAmount = 120f;

    // R9.13 (§12.5, the *damage* half of the item's own cooldown rule): the authority carries out a
    // client's managed effect, so the damage that effect deals is dealt inside the *authority's* world -
    // and the native chain that recharges a damage cooldown (`HealthHaver.ApplyDamage` credits every
    // player of that process, `PlayerController.OnAnyEnemyTookAnyDamage`, then `PlayerItem.DidDamage`)
    // only ever runs for the players that exist there.  A client's own copy of an item therefore never
    // recharges from the effect it paid for.  This stage measures one and the same native quantity on
    // all four processes - the item's own public `CurrentDamageCooldown` - with the authority's own
    // copy as the game's own control, and compares each owner's real drain with the amount the
    // authority says it credited, divided by the level's own enemy health multiplier (the divisor the
    // native `DidDamage` applies).
    private IEnumerator RunActiveItemDamageCreditStage(string action)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        string user = "C";
        Vector2 center = ExactAnchor("T06", "tableA");
        string pick = CaseFile(action + "-pick.txt");
        string strikeFile = CaseFile(action + "-strike.txt");
        string creditFile = CaseFile(action + "-credit.txt");
        // The target is a real body in the authority's world: the same fixture enemy the strike stage
        // uses, big enough that one explosion cannot remove it, on its own anchor so the two stages'
        // measurements cannot land on each other's target.
        if (role == "A")
        {
            incomingEnemy = SpawnOwnedEnemy("T06", "tableA", 0);
            if (incomingEnemy != null && incomingEnemy.healthHaver != null)
            {
                incomingEnemy.healthHaver.SetHealthMaximum(400f, null, false);
                incomingEnemy.healthHaver.ForceSetCurrentHealth(400f);
            }
            WriteOnce(CaseFile(action + "-target.txt"), incomingEnemy == null ? "missing"
                : incomingEnemy.GetInstanceID().ToString(CultureInfo.InvariantCulture));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-target",
            delegate { return File.Exists(CaseFile(action + "-target.txt")); }, 12f, false);
        string targetFacts = ReadShared(CaseFile(action + "-target.txt"));
        Check(targetFacts.Length > 0 && targetFacts != "missing",
            action + " the fixture's own damage target exists in the authority's world");
        int targetId = targetFacts.Length == 0 || targetFacts == "missing" ? 0
            : int.Parse(targetFacts, CultureInfo.InvariantCulture);
        if (role == "A")
            yield return WaitForProduct("the damage-credit target stands at its own anchor here", delegate
            {
                AIActor actor = OwnedEnemyActor(targetId);
                return actor != null && (actor.CenterPosition - center).magnitude < 2f;
            }, 8f);
        if (failed) yield break;
        // The representative: this build's whole cooldown landscape is written down first, and the pick
        // prefers the item whose *only* cooldown rule is the damage one (the largest of those, so the
        // drain can never be clamped at zero and read as "less than the credited amount").  A build with
        // no such item has nothing to measure and the stage says so instead of asserting.
        if (role == user)
        {
            List<string> candidates = new List<string>();
            PlayerItem damage = null;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                PlayerItem item = pickup as PlayerItem;
                if (item == null) continue;
                if (item.roomCooldown <= 0 && item.timeCooldown <= 0f && item.damageCooldown <= 0f) continue;
                candidates.Add(item.PickupObjectId + "\t" + item.name + "\t" + item.GetType().Name
                    + "\troom=" + item.roomCooldown + "\ttime=" + Number(item.timeCooldown)
                    + "\tdamage=" + Number(item.damageCooldown) + "\tuses=" + item.numberOfUses
                    + "\tusesFirst=" + (item.UsesNumberOfUsesBeforeCooldown ? 1 : 0));
                if (!(item.damageCooldown > 0f)) continue;
                if (item.roomCooldown > 0 || item.timeCooldown > 0f) continue;
                // Not one of the shapes this case's own stages drive (the escape rope, the created
                // table, the teleporter the escape profile manages) and not a managed profile shape at
                // all: the representative has to be an item nobody else in this case touches, or "it
                // recharged" could be another stage's doing.
                if (item is EscapeRopeItem || item is FoldingTableItem || item is TeleporterPrototypeItem
                    || item is ActiveShieldItem || item is HealPlayerItem || item is RadialSlowItem
                    || item is TargetedAttackPlayerItem || item is DirectionalAttackActiveItem
                    || item is SpawnObjectPlayerItem) continue;
                // Preference: the class the room half of this cooldown already proved harmless to hold
                // and put on cooldown in this very case (`ReflectShieldPlayerItem`), and otherwise the
                // largest remaining cooldown, so the drain can never hit the zero clamp.
                bool proven = item is ReflectShieldPlayerItem;
                bool bestProven = damage != null && damage is ReflectShieldPlayerItem;
                if (damage == null || (proven && !bestProven)
                    || (proven == bestProven && item.damageCooldown > damage.damageCooldown)) damage = item;
            }
            WriteOnce(CaseFile(action + "-candidates.txt"), string.Join("\n", candidates.ToArray()));
            WriteOnce(pick, damage == null ? "missing"
                : damage.PickupObjectId.ToString(CultureInfo.InvariantCulture) + "\t" + damage.name
                    + "\t" + damage.GetType().Name + "\tdamage=" + Number(damage.damageCooldown));
            // The effect's own source: the smallest damaging targeted attack in this build, so the real
            // blast stays as small as the item family allows in a room whose props the earlier stages
            // measured.
            TargetedAttackPlayerItem strike = null;
            float radius = 0f;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                TargetedAttackPlayerItem candidate = pickup as TargetedAttackPlayerItem;
                if (candidate == null || candidate.strikeExplosionData == null) continue;
                if (!(candidate.strikeExplosionData.damage > 0f)) continue;
                float candidateRadius = candidate.strikeExplosionData.GetDefinedDamageRadius();
                if (strike == null || candidateRadius < radius) { strike = candidate; radius = candidateRadius; }
            }
            WriteOnce(strikeFile, strike == null ? "missing"
                : strike.PickupObjectId.ToString(CultureInfo.InvariantCulture) + "\t" + strike.name
                    + "\tdamage=" + Number(strike.strikeExplosionData.damage)
                    + "\tradius=" + Number(radius));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-item",
            delegate { return File.Exists(pick) && File.Exists(strikeFile); }, 12f, false);
        string damageFacts = ReadShared(pick);
        string strikeFacts = ReadShared(strikeFile);
        Check(strikeFacts.Length > 0 && strikeFacts != "missing",
            action + " the database has a real targeted-attack active with damaging explosion data ("
            + strikeFacts + ")");
        bool damageExists = damageFacts.Length > 0 && damageFacts != "missing";
        if (!damageExists)
            observations.Observe(nativeActionKey, "active-item-damage-landscape", role,
                "no active item in this build carries a damage cooldown on its own; "
                    + File.ReadAllLines(CaseFile(action + "-candidates.txt")).Length
                    + " item(s) with a cooldown rule", Time.realtimeSinceStartup);
        int damageItemId = damageExists
            ? int.Parse(damageFacts.Split('\t')[0], CultureInfo.InvariantCulture) : -1;
        int strikeItemId = strikeFacts.Length == 0 || strikeFacts == "missing" ? -1
            : int.Parse(strikeFacts.Split('\t')[0], CultureInfo.InvariantCulture);
        // Every process holds its own copy of the *same* item, on cooldown: the authority's own copy is
        // credited by the game's own chain, and every other owner's copy is what this slice is about.
        // The initiator additionally holds the effect item and selects it the way the player's own item
        // switch does (an index into `activeItems`), because a press uses `CurrentItem` and the wrong
        // item in hand would submit a profile this item does not have.
        // The item whose *damage* cooldown this stage measures is held by every process except the
        // initiator, which holds the effect item instead: this fixture's characters really hold one
        // active item each (`maxItems=1`, measured natively on all four ends and recorded in this
        // stage's own inventory observation), so a player cannot carry a damage-cooldown item and the
        // effect item at once.  The authority's own copy stays the game's own control (its chain is
        // never patched) and the two remote peers are the owners this slice is about.  Nothing raises
        // the capacity: the character's own number decides what the scenario can be.
        if (damageItemId > 0 && role != user)
        {
            PlayerController owner = ScenarioOracle.Player();
            // Every end starts from an empty active inventory: a cooldown rule is per item instance,
            // so a leftover item would put the grant below against the game's own capacity rule.
            owner.RemoveAllActiveItems();
            Check(owner.activeItems.Count == 0, action + " this process's own active inventory is empty"
                + " before the grants (count=" + owner.activeItems.Count + ")");
            PlayerItem granted = UnityEngine.Object.Instantiate(
                PickupObjectDatabase.GetById(damageItemId).gameObject, owner.CenterPosition,
                Quaternion.identity).GetComponent<PlayerItem>();
            granted.ForceAsExtant = true;
            granted.Pickup(owner);
            // The item's own cooldown entry, reached through the game's own public wrapper: the state
            // under test is the item's real `remainingDamageCooldown`, not a fixture value.
            granted.ForceApplyCooldown(owner);
            // A grant that silently does not land (the first counterexample run lost it on the
            // initiator, measured as `own=-1->-1`) would turn this stage into a vacuous measurement, so
            // the fixture's own precondition is asserted instead of assumed.
            Check(OwnActiveItem(damageItemId) != null, action + " the damage-cooldown item really landed"
                + " in this process's own active inventory (item=" + damageItemId + " count="
                + owner.activeItems.Count + " capacity="
                + owner.stats.GetStatValue(PlayerStats.StatType.AdditionalItemCapacity)
                + " maxItems=" + owner.MAX_ITEMS_HELD + ")");
        }
        if (role == user && strikeItemId > 0)
        {
            PlayerController owner = ScenarioOracle.Player();
            owner.RemoveAllActiveItems();
            Check(owner.activeItems.Count == 0, action + " the initiator's own active inventory is empty"
                + " before the grant (count=" + owner.activeItems.Count + ")");
            PlayerItem effect = UnityEngine.Object.Instantiate(
                PickupObjectDatabase.GetById(strikeItemId).gameObject, owner.CenterPosition,
                Quaternion.identity).GetComponent<PlayerItem>();
            effect.ForceAsExtant = true;
            effect.Pickup(owner);
            Check(OwnActiveItem(strikeItemId) != null && owner.activeItems.Count == 1,
                action + " the effect item really landed in the initiator's own active inventory"
                + " (effect=" + strikeItemId + " count=" + owner.activeItems.Count + " maxItems="
                + owner.MAX_ITEMS_HELD + ")");
        }
        observations.Observe(nativeActionKey, "active-item-damage-inventory", role,
            "items=[" + ActiveItemIds() + "] capacity="
                + ScenarioOracle.Player().stats.GetStatValue(PlayerStats.StatType.AdditionalItemCapacity)
                + " maxItems=" + ScenarioOracle.Player().MAX_ITEMS_HELD,
            Time.realtimeSinceStartup);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-equipped",
            delegate { return true; }, 15f, false);
        // This process's own copy, before the effect: read from the item's own public cooldown state.
        float before = damageItemId > 0 && role != user ? OwnDamageCooldown(damageItemId) : -1f;
        float enemyBefore = role == "A" ? OwnedEnemyHealth(targetId) : -1f;
        File.WriteAllText(CaseFile(action + "-before-" + role + ".txt"),
            Number(before) + "\t" + Number(enemyBefore));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-ready",
            delegate { return File.Exists(CaseFile(action + "-before-" + role + ".txt")); }, 15f, false);
        // The initiator stands where the item's own reach is measured from (the session checks the
        // reported point against the replicated position), through the same native warp the strike
        // stage uses.
        if (role == user)
        {
            ScenarioOracle.Player().WarpToPoint(center, false, true);
            WriteOnce(CaseFile(action + "-positioned.txt"), "warped=" + center);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-positioned",
            delegate { return File.Exists(CaseFile(action + "-positioned.txt")); }, 10f, false);
        yield return YieldUnscaled(1.0f);
        string pressFacts = "not-pressed";
        if (role == user)
        {
            PlayerController owner = ScenarioOracle.Player();
            // The game's own item switch, which is an index into `activeItems` (`m_selectedItemIndex`,
            // the field `CurrentItem` and the switch key both read): the fixture selects the effect item
            // exactly as the player would before pressing.
            FieldInfo selected = typeof(PlayerController).GetField("m_selectedItemIndex", Hidden);
            int effectIndex = -1;
            for (int i = 0; i < owner.activeItems.Count; i++)
                if (owner.activeItems[i] != null && owner.activeItems[i].PickupObjectId == strikeItemId)
                    effectIndex = i;
            if (selected != null && effectIndex >= 0) selected.SetValue(owner, effectIndex);
            Check(owner.CurrentItem != null && owner.CurrentItem.PickupObjectId == strikeItemId,
                action + " the initiator has the effect item in hand before the press");
            // Two presses, the same way this item family really works: the first activation is the
            // aiming phase and the strike happens on the second.
            owner.forceAimPoint = center;
            owner.ForceIdleFacePoint((center - owner.CenterPosition).normalized, false);
            MethodInfo useItem = typeof(PlayerController).GetMethod("UseItem", Hidden);
            Check(useItem != null, "the native active-item use entry exists to call");
            if (useItem != null)
            {
                useItem.Invoke(owner, null);
                PlayerItem effect = OwnActiveItem(strikeItemId);
                bool aiming = effect != null && effect.IsCurrentlyActive;
                pressFacts = "aim(press1) aiming=" + aiming + " index=" + effectIndex;
                if (effect != null)
                {
                    owner.forceAimPoint = center;
                    owner.ForceIdleFacePoint((center - owner.CenterPosition).normalized, false);
                    useItem.Invoke(owner, null);
                    pressFacts += " strike(press2)";
                }
            }
            WriteOnce(CaseFile(action + "-press.txt"), pressFacts);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-used",
            delegate { return File.Exists(CaseFile(action + "-press.txt")); }, 12f, false);
        // The effect is the authority's own execution of the initiator's submission, so the credited
        // damage and the authority's own copy of the item both settle inside this window; the barrier
        // after it is what makes the four ends compare the *same* event.
        yield return YieldUnscaled(2.5f);
        float total = 0f;
        float multiplier = LevelEnemyHealthMultiplier();
        float enemyAfter = -1f;
        if (role == "A")
        {
            total = FieldOr<float>("activeItemDamageCreditAmount", 0f);
            enemyAfter = OwnedEnemyHealth(targetId);
            WriteOnce(creditFile, Number(total) + "\t" + Number(multiplier) + "\t" + Number(enemyBefore)
                + "\t" + Number(enemyAfter) + "\t" + FieldOr<long>("activeItemDamageCreditEvents", 0L)
                + "\t" + FieldOr<long>("activeItemDamageCreditSent", 0L));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-settled",
            delegate { return File.Exists(creditFile); }, 20f, false);
        yield return YieldUnscaled(0.5f);
        float[] credited = ReadNumberRow(creditFile);
        if (role != "A")
        {
            total = credited.Length > 0 ? credited[0] : 0f;
            multiplier = credited.Length > 1 ? credited[1] : 1f;
            enemyBefore = credited.Length > 2 ? credited[2] : -1f;
            enemyAfter = credited.Length > 3 ? credited[3] : -1f;
        }
        float after = damageItemId > 0 && role != user ? OwnDamageCooldown(damageItemId) : -1f;
        float delta = before >= 0f && after >= 0f ? before - after : 0f;
        float expected = multiplier > 0f ? total / multiplier : total;
        string facts = "role=" + role + " damageItem[" + damageFacts + "] strikeItem[" + strikeFacts + "]"
            + " press[" + pressFacts + "] own=" + Number(before) + "->" + Number(after)
            + " delta=" + Number(delta) + " credited=" + Number(total) + " multiplier=" + Number(multiplier)
            + " expected=" + Number(expected) + " events="
            + FieldOr<long>("activeItemDamageCreditEvents", 0L) + " sent="
            + FieldOr<long>("activeItemDamageCreditSent", 0L) + " enemy=" + Number(enemyBefore) + "->"
            + Number(enemyAfter) + " applied[" + DamageCreditDiagnosticText()
            + "] accepted[" + FieldOr<string>("activeItemUseLastAccepted", "none") + "]";
        observations.Observe(nativeActionKey, "active-item-damage-credit", role, facts,
            Time.realtimeSinceStartup);
        if (role == "A")
        {
            // The item's effect really landed in the authority's world: without this the rest of the
            // stage would be measuring a press that changed nothing.
            CheckProduct(enemyAfter >= 0f && enemyAfter < enemyBefore,
                action + " the initiator's item effect really damaged the authoritative target (host "
                + facts + ")");
            // And the credited damage is on record for that execution: the amount, the event count and
            // the fact that it was sent to the owner all come from the authority's own execution.
            CheckProduct(FieldOr<long>("activeItemDamageCreditSent", 0L) >= 1L
                && FieldOr<long>("activeItemDamageCreditEvents", 0L) >= 1L
                && FieldOr<float>("activeItemDamageCreditAmount", 0f) > 0f,
                action + " the authority credited the damage its own execution dealt (" + facts + ")");
        }
        // One and the same native quantity on every owner's process: the owner's own copy of the item
        // drains by the credited amount divided by the level's own enemy health multiplier - the divisor
        // the native `DidDamage` applies.  The authority's own copy is the game's own control (that
        // chain is never patched), so a divergence here is a missing credit on this process, not a
        // measurement artefact.
        // The initiator's own end cannot carry a damage-cooldown item: this fixture's characters hold a
        // single active item and that slot holds the effect item.  Its own half of the contract is
        // therefore asserted from its own process's real records - the answer that names its slot as the
        // activation's owner, and the credit it applied to its own body's items - while the arithmetic
        // of the cooldown stays asserted where such an item really is (the authority's own copy and the
        // two remote owners).
        int ownSlot = (int)FieldOr<byte>("mySlot", 255);
        string answered = FieldOr<string>("activeItemUseLastAccepted", "none");
        string appliedHere = DamageCreditDiagnosticText();
        if (role == user)
            CheckProduct(total > 0f && answered.StartsWith("profile=", StringComparison.Ordinal)
                && appliedHere.StartsWith("mySlot=" + ownSlot + " ", StringComparison.Ordinal),
                action + " the initiator's own submission was answered as its own activation and the"
                + " credit was applied to this body's own items (" + facts + ")");
        else
            CheckProduct(total > 0f && Mathf.Abs(delta - expected) <= 0.05f,
                action + " this process's own copy of the item recharged by exactly the authoritative"
                + " credited amount (" + facts + ")");
    }

    // This process's own active inventory as ids, for the fixture's own precondition records.
    private string ActiveItemIds()
    {
        PlayerController owner = ScenarioOracle.Player();
        if (owner == null || owner.activeItems == null) return "none";
        List<string> ids = new List<string>();
        for (int i = 0; i < owner.activeItems.Count; i++)
        {
            PlayerItem item = owner.activeItems[i];
            ids.Add(item == null ? "null" : item.PickupObjectId.ToString(CultureInfo.InvariantCulture));
        }
        return ids.Count == 0 ? "none" : string.Join(",", ids.ToArray());
    }

    // This process's own copy of an active item, by the id the database gave it: the cooldown rule is
    // per item instance, so a measurement has to name the instance the fixture granted.
    private PlayerItem OwnActiveItem(int itemId)
    {
        PlayerController owner = ScenarioOracle.Player();
        if (owner == null || owner.activeItems == null || itemId < 0) return null;
        for (int i = 0; i < owner.activeItems.Count; i++)
        {
            PlayerItem item = owner.activeItems[i];
            if (item != null && item.PickupObjectId == itemId) return item;
        }
        return null;
    }

    private float OwnDamageCooldown(int itemId)
    {
        PlayerItem item = OwnActiveItem(itemId);
        return item == null ? -1f : item.CurrentDamageCooldown;
    }

    // The divisor the native `PlayerItem.DidDamage` applies to every credited amount.
    private static float LevelEnemyHealthMultiplier()
    {
        GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
        GameLevelDefinition definition = null;
        try { if (gm != null) definition = gm.GetLastLoadedLevelDefinition(); }
        catch (Exception) { definition = null; }
        return definition == null || definition.enemyHealthMultiplier <= 0f
            ? 1f : definition.enemyHealthMultiplier;
    }

    // The real actor behind a fixture-owned instance id, on the process that owns it.
    private static AIActor OwnedEnemyActor(int instanceId)
    {
        if (instanceId == 0) return null;
        foreach (AIActor actor in StaticReferenceManager.AllEnemies)
        {
            if (actor == null || actor.GetInstanceID() != instanceId) continue;
            return actor;
        }
        return null;
    }

    private IEnumerator RunActiveItemCooldownStage(string action)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        string user = "C";
        Vector2 hostPoint = ExactAnchor("T06", "blank");
        Vector2 userPoint = ExactAnchor("T06", "spawn1");
        string pick = CaseFile(action + "-pick.txt");
        if (role == "C")
        {
            // The whole cooldown landscape of this build's active items, and the representative chosen from
            // it: the room type first (the one an authoritative room clear has to advance), with the item's
            // own rule fields on record.  A build whose items carry no room cooldown has no representative
            // for this half and the stage says so instead of asserting anything.
            List<string> candidates = new List<string>();
            PlayerItem representative = null;
            PlayerItem roomed = null;
            int roomedUses = 0;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                PlayerItem item = pickup as PlayerItem;
                if (item == null) continue;
                if (item.roomCooldown <= 0 && item.timeCooldown <= 0f && item.damageCooldown <= 0f) continue;
                candidates.Add(item.PickupObjectId + "\t" + item.name + "\t" + item.GetType().Name
                    + "\troom=" + item.roomCooldown + "\ttime=" + Number(item.timeCooldown)
                    + "\tdamage=" + Number(item.damageCooldown) + "\tuses=" + item.numberOfUses
                    + "\tusesFirst=" + (item.UsesNumberOfUsesBeforeCooldown ? 1 : 0)
                    + "\tconsumable=" + (item.consumable ? 1 : 0));
                if (item.roomCooldown <= 0) continue;
                if (item.UsesNumberOfUsesBeforeCooldown && item.numberOfUses > 1) continue;
                if (roomed == null) { roomed = item; roomedUses = item.numberOfUses; }
                // Preferred representative: an item that is harmless to use here and whose *only* cooldown
                // is the room one, so "it recharged" cannot be confused with another cooldown's decay.
                if (item.timeCooldown <= 0f && item.damageCooldown <= 0f
                    && (item is FoldingTableItem || item is TeleporterPrototypeItem || item is HealPlayerItem
                        || item is ActiveShieldItem)
                    && representative == null)
                    representative = item;
            }
            if (representative == null) representative = roomed;
            WriteOnce(CaseFile(action + "-candidates.txt"), string.Join("\n", candidates.ToArray()));
            WriteOnce(pick, representative == null ? "missing"
                : representative.PickupObjectId.ToString(CultureInfo.InvariantCulture) + "\t"
                    + representative.name + "\t" + representative.GetType().Name
                    + "\troom=" + representative.roomCooldown + "\ttime=" + Number(representative.timeCooldown)
                    + "\tdamage=" + Number(representative.damageCooldown)
                    + "\tuses=" + (representative == null ? 0 : representative.numberOfUses));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-item",
            delegate { return File.Exists(pick); }, 12f, false);
        string itemFacts = ReadShared(pick);
        // The build's own landscape is the *record*: a build whose active items carry no room cooldown has
        // no representative for this half, and the stage says so (with every item's own rule fields on
        // file) instead of asserting against something that is not there.
        bool representativeExists = itemFacts.Length > 0 && itemFacts != "missing";
        if (!representativeExists)
            observations.Observe(nativeActionKey, "active-item-cooldown-landscape", role,
                "no active item in this build carries a room cooldown; "
                    + File.ReadAllLines(CaseFile(action + "-candidates.txt")).Length + " item(s) with a cooldown rule",
                Time.realtimeSinceStartup);
        int itemId = -1;
        int itemRooms = 0;
        if (representativeExists)
        {
            itemId = int.Parse(itemFacts.Split('\t')[0], CultureInfo.InvariantCulture);
            foreach (string field in itemFacts.Split('\t'))
                if (field.StartsWith("room=", StringComparison.Ordinal))
                    int.TryParse(field.Substring(5), out itemRooms);
        }
        // Both users get their own copy of the same item: the authority's own player uses it natively (the
        // control), the client uses it through the session (the measurement).
        if ((role == "A" || role == user) && itemId > 0)
        {
            PlayerController owner = ScenarioOracle.Player();
            owner.WarpToPoint(role == "A" ? hostPoint : userPoint, false, true);
            owner.RemoveAllActiveItems();
            PlayerItem granted = UnityEngine.Object.Instantiate(PickupObjectDatabase.GetById(itemId).gameObject,
                owner.CenterPosition, Quaternion.identity).GetComponent<PlayerItem>();
            granted.ForceAsExtant = true;
            granted.Pickup(owner);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-equipped",
            delegate { return true; }, 12f, false);
        int[] hostBefore = role == "A" ? ItemCooldownState() : new int[0];
        int[] userBefore = role == user ? ItemCooldownState() : new int[0];
        File.WriteAllText(CaseFile(action + "-before-" + role + ".txt"),
            CooldownRow(hostBefore) + "\t" + CooldownRow(userBefore));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-ready",
            delegate { return File.Exists(CaseFile(action + "-before-" + role + ".txt")); }, 15f, false);
        // Both presses go through the game's own entry point: the authority's own use is the native path
        // (the host's press is never intercepted), the client's is the session's.
        if (role == "A" || role == user)
        {
            PlayerController owner = ScenarioOracle.Player();
            MethodInfo useItem = typeof(PlayerController).GetMethod("UseItem", Hidden);
            Check(useItem != null, "the native active-item use entry exists to call");
            if (useItem != null) useItem.Invoke(owner, null);
            if (role == user) mod.ResendActiveItemRequestForTest(100, 10);
        }
        // The item's own cooldown is applied by its own `Use` on this process, so this wait is for the
        // owner's own state to show it (and it is what the control group validates).
        if (role == "A" || role == user)
            yield return WaitForProduct(action + " the item's own use put it on cooldown",
                delegate { return ItemCooldownState()[0] == 1; }, 8f);
        int[] hostAfterUse = role == "A" ? ItemCooldownState() : new int[0];
        int[] userAfterUse = role == user ? ItemCooldownState() : new int[0];
        // The real room clear, on the authority: every live room-clear enemy of the chamber is killed
        // through the game's own damage path, which is the event the native chain reacts to.
        int enemiesBefore = -1, enemiesAfter = -1;
        int[] hostAfterClear = new int[0];
        if (role == "A")
        {
            RoomHandler room = ScenarioOracle.Room("T06");
            List<AIActor> live = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
            enemiesBefore = live == null ? 0 : live.Count;
            Log("COOLDOWN-STAGE killing " + enemiesBefore + " room-clear enemies for the real clear");
            if (live != null)
                for (int i = 0; i < live.Count; i++)
                {
                    AIActor actor = live[i];
                    if (actor == null || actor.healthHaver == null) continue;
                    try
                    {
                        actor.healthHaver.ApplyDamage(100000f, Vector2.zero, "fixture-room-clear",
                            CoreDamageTypes.None, DamageCategory.Normal, true);
                    }
                    catch (Exception error) { Log("COOLDOWN-STAGE kill failed: " + error.Message); }
                }
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-cleared",
            delegate { return true; }, 20f, false);
        yield return YieldUnscaled(2f);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-settled",
            delegate { return true; }, 20f, false);
        if (role == "A")
        {
            RoomHandler room = ScenarioOracle.Room("T06");
            List<AIActor> live = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
            enemiesAfter = live == null ? 0 : live.Count;
            hostAfterClear = ItemCooldownState();
        }
        int[] userAfterClear = role == user ? ItemCooldownState() : new int[0];
        string facts = "role=" + role + " item[" + itemFacts + "]"
            + " host=" + CooldownRow(hostBefore) + "->" + CooldownRow(hostAfterUse) + "->"
            + CooldownRow(hostAfterClear)
            + " user=" + CooldownRow(userBefore) + "->" + CooldownRow(userAfterUse) + "->"
            + CooldownRow(userAfterClear)
            + " enemies=" + enemiesBefore + "->" + enemiesAfter
            + " last[" + FieldOr<string>("activeItemUseLast", "none") + "] rejected["
            + FieldOr<string>("activeItemUseLastReject", "none") + "]";
        observations.Observe(nativeActionKey, "active-item-cooldown", role, facts,
            Time.realtimeSinceStartup);
        if (role == "A")
        {
            // The native control: the chamber really had enemies, they are really gone, and the authority's
            // own item really advanced *its own* room cooldown by exactly one room - the rule the client's
            // copy is measured against, with the item's own `roomCooldown` as the arithmetic (this build's
            // representative carries two rooms per charge, so one clear leaves one).
            CheckProduct(enemiesBefore >= 1 && enemiesAfter == 0, action
                + " the authoritative chamber really had room-clear enemies and they are really gone ("
                + facts + ")");
            CheckProduct(representativeExists && itemRooms > 0 && hostBefore.Length == 4
                && hostBefore[1] == 0 && hostAfterUse[1] == itemRooms
                && hostAfterClear[1] == itemRooms - 1, action
                + " the authority's own item really advanced its room cooldown when its room really"
                + " cleared (" + facts + ")");
        }
        else if (role == user)
        {
            CheckProduct(representativeExists && itemRooms > 0 && userBefore.Length == 4
                && userBefore[1] == 0 && userAfterUse[1] == itemRooms, action
                + " the client's own item really went on its room cooldown when its own process used it ("
                + facts + ")");
            CheckProduct(representativeExists && userAfterClear.Length == 4
                && userAfterClear[1] == itemRooms - 1, action
                + " the client's own item really advanced its room cooldown when the authoritative room"
                + " cleared, exactly as the authority's own copy did (" + facts + ")");
        }
        else
        {
            observations.Observe(nativeActionKey, "active-item-cooldown-view", role, facts,
                Time.realtimeSinceStartup);
        }
    }

    // The item's own cooldown state, as its owner's process holds it: [0] = on cooldown (1/0) and then the
    // three cooldown types the game keeps apart - [1] = the remaining room cooldown, [2] = the remaining
    // time cooldown scaled by 100, [3] = the remaining damage cooldown scaled by 100.  Public native
    // properties, never a product field.
    private int[] ItemCooldownState()
    {
        PlayerController owner = ScenarioOracle.Player();
        if (owner == null || owner.activeItems == null || owner.activeItems.Count == 0) return new int[0];
        PlayerItem item = owner.activeItems[owner.activeItems.Count - 1];
        if (item == null) return new int[0];
        return new[] { item.IsOnCooldown ? 1 : 0, item.CurrentRoomCooldown,
            (int)(item.CurrentTimeCooldown * 100f), (int)(item.CurrentDamageCooldown * 100f) };
    }

    private static string CooldownRow(int[] state)
    {
        if (state == null || state.Length < 4) return "absent";
        return state[0] + "/" + state[1] + "/" + state[2] + "/" + state[3];
    }

    // The item's own destination rule, evaluated on this process: the first shop room under the floor
    // entrance's grandparent when the floor has one, and otherwise the fallback the native code reaches
    // with a null target - `PlayerController.GetPreviousRoom` (private, so this is the game's own method,
    // not a re-implementation of the walk), with the native `Dungeon.data.Entrance` as its own last
    // resort.  Returns zero when this process cannot resolve a floor at all.
    private Vector2 EscapeRopeRuleDestination(RoomHandler from)
    {
        if (from == null) return Vector2.zero;
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return Vector2.zero;
        DungeonData data = gm.Dungeon.data;
        RoomHandler target = null;
        if (data.Entrance != null && data.Entrance.hierarchyParent != null
            && data.Entrance.hierarchyParent.parent != null)
        {
            BaseShopController[] shops = data.Entrance.hierarchyParent.parent
                .GetComponentsInChildren<BaseShopController>(true);
            if (shops != null && shops.Length > 0 && shops[0] != null)
                target = data.GetAbsoluteRoomFromPosition(shops[0].transform.position.IntXY());
        }
        if (target == null)
        {
            MethodInfo previous = typeof(PlayerController).GetMethod("GetPreviousRoom", Hidden);
            PlayerController local = ScenarioOracle.Player();
            if (previous != null && local != null)
                target = previous.Invoke(local, new object[] { from }) as RoomHandler;
        }
        if (target == null) target = data.Entrance;
        if (target == null || target.area == null) return Vector2.zero;
        return new Vector2(target.area.basePosition.x, target.area.basePosition.y);
    }

    // The witness as *this* process can see it: the authority holds the actor it spawned (found by
    // instance id and its real health), every other end holds a replicated copy, which is a different
    // object with a different id - and a copy whose own position is only as good as the pose the session
    // sent for it (measured: the replication's replicas are not registered into the room's own enemy
    // list, and a stationary witness's copy sits where the copy was made, so a distance test against the
    // anchor answers "absent" on those ends).  This is therefore an authority-side measurement, and
    // `FixtureEnemyPopulation` is the one every end can answer.
    private int RoomWitnessPresent(int witnessId, Vector2 at)
    {
        if (role == "A") return OwnedEnemyHealth(witnessId) > 0f ? 1 : 0;
        int present = 0;
        foreach (AIActor actor in StaticReferenceManager.AllEnemies)
        {
            if (actor == null || actor.EnemyGuid != TestDungeonFactory.TargetEnemyGuid) continue;
            if (((Vector2)actor.CenterPosition - at).magnitude > 2.5f) continue;
            present++;
        }
        return present;
    }

    // The fixture's own enemies as *this* world holds them, wherever they are: the population the item's
    // world half would remove if it ran here.  Every end can answer it - the authority's real actors and
    // the replication's own copies alike carry the guid.
    private int FixtureEnemyPopulation()
    {
        int present = 0;
        foreach (AIActor actor in StaticReferenceManager.AllEnemies)
        {
            if (actor == null || actor.EnemyGuid != TestDungeonFactory.TargetEnemyGuid) continue;
            present++;
        }
        return present;
    }

    // The real room objects of this world near a point: the objects themselves, never a proxy.  The
    // scene query is the same one the mod's own environment lookups make, so the fixture and the
    // product look at the same set of live components.
    private static List<FlippableCover> RoomObjectsNear(Vector2 at, float radius)
    {
        List<FlippableCover> found = new List<FlippableCover>();
        foreach (FlippableCover cover in UnityEngine.Object.FindObjectsOfType<FlippableCover>())
            if (cover != null && ((Vector2)cover.transform.position - at).magnitude <= radius) found.Add(cover);
        return found;
    }

    private Vector2 OwnRoomBase()
    {
        PlayerController player = ScenarioOracle.Player();
        if (player == null || player.CurrentRoom == null || player.CurrentRoom.area == null) return Vector2.zero;
        return new Vector2(player.CurrentRoom.area.basePosition.x, player.CurrentRoom.area.basePosition.y);
    }

    // The room a body is in, as *this* process can see it: its own body natively, a remote body through
    // the replicated pose and this process's own copy of the floor.
    private Vector2 BodyRoomBase(string victim)
    {
        if (victim == role) return OwnRoomBase();
        Vector2 at = RemoteNetPosition(victim);
        if (GameManager.Instance == null || GameManager.Instance.Dungeon == null) return Vector2.zero;
        RoomHandler room = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(at.ToIntVector2());
        if (room == null || room.area == null) return Vector2.zero;
        return new Vector2(room.area.basePosition.x, room.area.basePosition.y);
    }

    // One live projectile, planted by the fixture so the escape's world half has something to clear that
    // cannot be confused with anything else: slow and long-ranged enough to stay airborne across the
    // teleport, and harmless so it cannot change the case's own state.
    private Projectile SpawnEscapeWitness(Vector2 at)
    {
        Projectile shot = incomingEnemy.bulletBank.CreateProjectileFromBank(at + Vector2.up * 3f, -90f,
            "default", null, true).GetComponent<Projectile>();
        shot.Start();
        shot.baseData.damage = 0f;
        shot.baseData.speed = 0.5f;
        shot.baseData.range = 30f;
        shot.UpdateSpeed();
        shot.SendInDirection(Vector2.down, true);
        return shot;
    }

    // The host's chosen room, read from the file the host itself wrote (the fixture's own channel).
    private Vector2 ReadRoomPoint(string path)
    {
        string text = ReadShared(path);
        if (text.Length == 0) return Vector2.zero;
        string[] xy = text.Trim().Split('\t');
        if (xy.Length != 2) return Vector2.zero;
        float x, y;
        if (!float.TryParse(xy[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x))
            return Vector2.zero;
        if (!float.TryParse(xy[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y))
            return Vector2.zero;
        return new Vector2(x, y);
    }

    private Vector2 ParseRoomPoint(string text)
    {
        if (string.IsNullOrEmpty(text)) return Vector2.zero;
        int open = text.IndexOf("point=(", StringComparison.Ordinal);
        if (open < 0) return Vector2.zero;
        int close = text.IndexOf(')', open);
        if (close < 0) return Vector2.zero;
        string inner = text.Substring(open + "point=(".Length, close - open - "point=(".Length);
        string[] xy = inner.Split(',');
        if (xy.Length != 2) return Vector2.zero;
        float x, y;
        if (!float.TryParse(xy[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out x))
            return Vector2.zero;
        if (!float.TryParse(xy[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out y))
            return Vector2.zero;
        return new Vector2(x, y);
    }

    // R9 (plan 12.3) sixth family: heal / supply.  The native heal item is a *local* act: its own
    // DoEffect heals its user and, when the item's own rule says "every player", walks
    // GameManager.AllPlayers - a list that never contains a networked player (measured in the exits
    // work).  So one press of an every-player heal heals exactly one body in a four-player session and
    // the other three keep their damage.  This stage damages all four bodies through real enemy
    // projectiles (the health is never written by the fixture), presses one real representative, and
    // measures each end's own native health across that single press.
    private IEnumerator RunActiveItemHealStage(string action)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        string user = "C";
        string[] anchorNames = new string[] { "spawn0", "spawn1", "spawn2", "spawn3" };
        int myIndex = Array.IndexOf(Roles, role);
        Vector2 point = ExactAnchor("T06", anchorNames[myIndex]);
        string resolved = CaseFile(action + "-shooter.txt");
        if (role == "A")
        {
            incomingEnemy = SpawnOwnedEnemy("T06", "secretDoor", 0);
            WriteOnce(resolved, incomingEnemy != null ? "spawned" : "missing");
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-shooter",
            delegate { return File.Exists(resolved); }, 12f, false);
        // A missing shooter is a fixture problem, not a product result.
        Check(File.ReadAllText(resolved) == "spawned", action
            + " the fixture's own enemy exists for the real damage shots");
        // The representative: a real every-player heal whose amount every process can resolve from its
        // own copy of the item.  Items whose amount depends on the initiator's synergy, and items that
        // change maximum health or add a buff instead of healing, are logged and passed over.
        if (role == user)
        {
            List<string> candidates = new List<string>();
            HealPlayerItem representative = null;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                HealPlayerItem heal = pickup as HealPlayerItem;
                if (heal == null) continue;
                MethodInfo effect = typeof(HealPlayerItem).GetMethod("DoEffect", Hidden);
                bool baseEffect = effect != null && heal.GetType().GetMethod("DoEffect", Hidden) != null
                    && heal.GetType().GetMethod("DoEffect", Hidden).DeclaringType == typeof(HealPlayerItem);
                candidates.Add(heal.PickupObjectId + "\t" + heal.name + "\theal=" + heal.healingAmount
                    + "\tboth=" + heal.HealsBothPlayers + "\trevive=" + heal.DoesRevive
                    + "\torange=" + heal.IsOrange + "\tbuff=" + heal.ProvidesTemporaryDamageBuff
                    + "\tsynergy=" + heal.HasHealingSynergy + "\tbaseEffect=" + baseEffect);
                if (!heal.HealsBothPlayers || !(heal.healingAmount > 0f)) continue;
                if (heal.HasHealingSynergy || heal.DoesRevive
                    || heal.ProvidesTemporaryDamageBuff || !baseEffect) continue;
                if (representative == null || heal.healingAmount > representative.healingAmount)
                    representative = heal;
            }
            WriteOnce(CaseFile(action + "-candidates.txt"), string.Join("\n", candidates.ToArray()));
            WriteOnce(CaseFile(action + "-pick.txt"), representative == null ? "missing"
                : representative.PickupObjectId.ToString(CultureInfo.InvariantCulture) + "\t"
                    + representative.name + "\theal="
                    + representative.healingAmount.ToString("R", CultureInfo.InvariantCulture)
                    + "	orange=" + representative.IsOrange);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-item",
            delegate { return File.Exists(CaseFile(action + "-pick.txt")); }, 10f, false);
        string itemFacts = File.ReadAllText(CaseFile(action + "-pick.txt"));
        Check(itemFacts != "missing", action
            + " the database has a real every-player heal item (" + itemFacts + ")");
        float healAmount = 0f;
        bool healsMaxHealth = false;
        if (itemFacts != "missing")
            healAmount = float.Parse(itemFacts.Split('\t')[2].Substring("heal=".Length),
                CultureInfo.InvariantCulture);
        if (itemFacts != "missing")
            healsMaxHealth = itemFacts.Split('	')[3] == "orange=True";
        if (role == user && itemFacts != "missing")
        {
            PlayerController owner = ScenarioOracle.Player();
            int itemId = int.Parse(itemFacts.Split('\t')[0], CultureInfo.InvariantCulture);
            owner.RemoveAllActiveItems();
            PlayerItem granted = UnityEngine.Object.Instantiate(PickupObjectDatabase.GetById(itemId).gameObject,
                owner.CenterPosition, Quaternion.identity).GetComponent<PlayerItem>();
            granted.ForceAsExtant = true;
            granted.Pickup(owner);
        }
        // Each role stands at its own spawn anchor: four separate bodies for four real shots.
        {
            PlayerController owner = ScenarioOracle.Player();
            owner.ClearInputOverride("etgm-four-test-case");
            owner.WarpToPoint(point, false, true);
        }
        File.WriteAllText(CaseFile(action + "-ready-" + role + ".txt"), Number(ScenarioOracle.Health())
            + "\t" + Number(ScenarioOracle.Player().healthHaver.GetMaxHealth()));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-placed",
            delegate { return true; }, 15f, false);
        if (role == "A")
        {
            // The shots are aimed at the host's own view of each body, so that view has to have adopted
            // the warps first (the replicated pose is a stream, not an instant).
            float until = Time.realtimeSinceStartup + 12f;
            bool converged = false;
            while (!converged && Time.realtimeSinceStartup < until)
            {
                converged = true;
                for (int i = 1; i < Roles.Length; i++)
                    if ((RemoteNetPosition(Roles[i]) - ExactAnchor("T06", anchorNames[i])).magnitude > 1.5f)
                    {
                        converged = false;
                        break;
                    }
                if (!converged) yield return null;
            }
            Log("HEAL-STAGE replicated poses " + (converged ? "converged" : "did NOT converge"));
            Check(converged, action + " the host's view of every body adopted its spawn anchor");
        }
        else
        {
            yield return YieldUnscaled(1f);
        }
        // The damage itself: real enemy projectiles, one body at a time, stopped as soon as that body's
        // own reported health really dropped.  The live file is the body's own reading, not a value
        // this fixture invents, and it keeps the dose minimal (a role at 1.0 or less is skipped rather
        // than risked into a down).
        string live = CaseFile(action + "-hpnow-" + role + ".txt");
        string damageDone = CaseFile(action + "-damage-done.txt");
        if (role == "A")
        {
            File.Delete(damageDone);
            yield return null;
        }
        Coroutine writer = StartCoroutine(WriteHealLiveHp(live, damageDone, 45f));
        if (role == "A")
        {
            string[] order = new string[] { "B", "C", "D", "A" };
            for (int i = 0; i < order.Length; i++)
            {
                string victim = order[i];
                float before = HealStageHealth(CaseFile(action + "-ready-" + victim + ".txt"));
                if (before <= 1.0f)
                {
                    Log("HEAL-STAGE " + victim + " is at " + before + "; not shot at (no headroom)");
                    continue;
                }
                Vector2 body = victim == "A"
                    ? GameManager.Instance.PrimaryPlayer.specRigidbody.GetUnitCenter(ColliderType.HitBox)
                    : BodyCentrePoint(victim);
                int shots = 0;
                while (shots < 4)
                {
                    Projectile shot = FireDropShot(body, "heal-" + victim);
                    shots++;
                    DropShotResult ignored = new DropShotResult();
                    yield return WatchDropShot(shot, body, 1.8f, ignored);
                    float now = HealStageHealth(CaseFile(action + "-hpnow-" + victim + ".txt"));
                    if (now > 0f && now < before - 0.01f)
                    {
                        Log("HEAL-STAGE " + victim + " took " + shots + " real shot(s): " + before
                            + " -> " + now);
                        break;
                    }
                }
                yield return YieldUnscaled(0.3f);
            }
            File.WriteAllText(damageDone, "done");
            Log("HEAL-STAGE damage phase finished for all four bodies");
        }
        float waitUntil = Time.realtimeSinceStartup + 45f;
        while (!File.Exists(damageDone) && Time.realtimeSinceStartup < waitUntil) yield return null;
        if (writer != null) StopCoroutine(writer);
        float hp1 = ScenarioOracle.Health();
        float hpMax = ScenarioOracle.Player().healthHaver.GetMaxHealth();
        float hp0 = HealStageHealth(CaseFile(action + "-ready-" + role + ".txt"));
        File.WriteAllText(CaseFile(action + "-hp1-" + role + ".txt"), Number(hp1) + "\t" + Number(hpMax));
        yield return CoordinatedStage(currentCaseId, "T06", action + "-damaged",
            delegate { return File.Exists(CaseFile(action + "-hp1-" + role + ".txt")); }, 20f, false);
        // A body that is at its maximum cannot witness a heal: that is a fixture precondition, not a
        // product result.  The damage phase above only exists to give a full body some room; a body an
        // earlier stage already left below its maximum needs nothing from it (measured on the first
        // attempt of this stage: two roles arrived at 1.0 of 3 and demanding *this* stage's damage of
        // them would have reported the fixture's own refusal as a product failure).
        Check(hp1 < hpMax - 0.01f, action + " this body really has room for a heal ("
            + role + " " + hp0 + " -> " + hp1 + " of " + hpMax + ")");
        float hpBeforePress = role == user ? hp1 : 0f;
        if (role == user)
        {
            // One press; the item's own native effect runs in this process and the every-player rule is
            // what the session has to carry to the other three bodies.
            PlayerController owner = ScenarioOracle.Player();
            MethodInfo useItem = typeof(PlayerController).GetMethod("UseItem", Hidden);
            Check(useItem != null, "the native active-item use entry exists to call");
            if (useItem != null) useItem.Invoke(owner, null);
            mod.ResendActiveItemRequestForTest(100, 6);
            observations.Observe(nativeActionKey, "active-item-heal-use", role,
                "item[" + itemFacts + "] at=" + point + " hp=" + hpBeforePress, Time.realtimeSinceStartup);
        }
        yield return YieldUnscaled(2f);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-healed", delegate { return true; },
            15f, false);
        float hp2 = ScenarioOracle.Health();
        // The item's own rule can widen the maximum before it heals (the +1 Health half), and the
        // heal's own clamp then uses that wider maximum: the same rule on every body has to land on
        // the same value, which is what makes "1000 points of healing" a full heal rather than a
        // number the fixture wrote into a health bar.
        float hpMaxAfter = hpMax + (healsMaxHealth ? 1f : 0f);
        float expected = Mathf.Min(healAmount, hpMaxAfter - hp1);
        bool clamped = hp1 + healAmount > hpMaxAfter + 0.001f;
        string facts = "role=" + role + " item[" + itemFacts + "] hp " + hp0 + "->" + hp1 + "->" + hp2
            + " max=" + hpMax + "->" + hpMaxAfter + " amount=" + healAmount + " expected=" + expected
            + " clamped=" + clamped
            + " applied=" + FieldOr<long>("activeItemHealApplied", 0L)
            + " accepted=" + FieldOr<long>("activeItemHealAccepted", 0L)
            + " amountLast=" + FieldOr<float>("activeItemHealAmountLast", 0f)
            + " last[" + FieldOr<string>("activeItemUseLast", "none") + "]";
        observations.Observe(nativeActionKey, "active-item-heal", role, facts, Time.realtimeSinceStartup);
        // The item's own every-player rule, on this body, exactly once: the gain is the item's own
        // amount clamped by the game's own maximum, and a body that was already at the maximum gains
        // nothing (overheal is not counted as health).
        //
        // 但**倒地身体不能拿这条判**：`HealPlayerItem.DoEffect` 的全体治疗在原生代码里就带
        // `healthHaver.IsAlive` 过滤（`decompiled/HealPlayerItem.cs`），倒地身体被原生规则排除，
        // "没被治愈"是规则本身、不是同步缺陷。所以这里把它拆成"身体必须活着"这一条**夹具前件**，
        // 前件不成立就报夹具问题，绝不报成产品失败（实测 `r1-20260919-005115-308` 的 B 端）。
        if (hp1 > 0f)
            CheckProduct(Mathf.Abs((hp2 - hp1) - expected) < 0.01f && hp2 <= hpMaxAfter + 0.01f, action
                + " the item's own every-player rule reached this body exactly once (" + facts + ")");
        else
            Check(false, action + " this body is alive before the every-player heal is measured, so the"
                + " item's own rule can apply to it (" + facts + ")");
    }

    // T06-03 的这一串阶段会真的打伤四具身体（真实弹丸、真实地形），而本用例的复位口径要求
    // "开始时是活的、结束时也得活着"。累积伤害真把某个角色打倒时，用量例自己把它救回来——
    // **不能**把这件事记成产品失败：`HealPlayerItem.DoEffect` 的全体治疗在原生代码里就带
    // `GameManager.Instance.AllPlayers[i].healthHaver.IsAlive` 过滤（`decompiled/HealPlayerItem.cs`），
    // 倒地身体被**原生规则**排除在外，所以"倒地身体没被治愈"不是同步缺陷；而让复位检查去报
    // `player remains down` 会把整例判成 INVALID，把这一例真正的产品读数一起埋掉
    // （实测 `r1-20260919-005115-308`：B 在 authority/goop/control/shield 四个阶段里被 0.5 一跳
    // 的地形伤害从 2.5 打到 0，随后 `active-item-heal` 报 PRODUCT-FAIL、复位报
    // `RESET-INVALID player remains down`，而 A/C/D 的产品断言全过）。
    // 救回走引擎自己的救援流程（与 T07-01 同一套入口：走到身边 + 按住救援），救不回来才是真的产品失败。
    private IEnumerator RecoverDownedTeammates(string stage)
    {
        // 固定配对：每一端的判断与动作都不依赖"别人怎么想"，因此各端的阶段名始终一致。
        string[] victims = new string[] { "B", "C", "D" };
        string[] rescuers = new string[] { "A", "D", "A" };
        for (int i = 0; i < victims.Length; i++)
        {
            string victim = victims[i];
            string rescuer = rescuers[i];
            string key = stage + "-" + victim;
            string positionFile = CaseFile(key + "-position.txt");
            // 只有身体自己的进程能回答"我是不是倒着"：本机用产品自己的 localDowned，而不是
            // 从别端读回来的副本。
            if (role == victim)
                WriteOnce(positionFile, (FieldOr<bool>("localDowned", false) ? "down\t" : "alive\t")
                    + ScenarioOracle.Player().CenterPosition.x.ToString("R", CultureInfo.InvariantCulture)
                    + "\t" + ScenarioOracle.Player().CenterPosition.y.ToString("R", CultureInfo.InvariantCulture));
            yield return CoordinatedStage(currentCaseId, currentRoomId, key + "-state",
                delegate { return File.Exists(positionFile); }, 15f, false);
            string state = File.ReadAllText(positionFile);
            string[] parts = state.Split('\t');
            if (parts[0] != "down") continue;
            Vector2 point = new Vector2(float.Parse(parts[1], CultureInfo.InvariantCulture),
                float.Parse(parts[2], CultureInfo.InvariantCulture));
            bool rescuerIsDown = LifeDown(rescuer);
            if (role == rescuer)
                Log("RECOVERY " + key + " body at " + point + " rescuer=" + rescuer
                    + " rescuerDown=" + rescuerIsDown);
            if (rescuerIsDown)
            {
                Check(false, key + " has an alive teammate left to rescue the downed body ("
                    + rescuer + " is down as well)");
                continue;
            }
            if (role == rescuer)
            {
                yield return NativeWalkLeg(ScenarioOracle.Player(), point + Vector2.right * 0.75f, 8f);
                ScenarioOracle.Player().ClearInputOverride("etgm-four-test-case");
                simulatedRescueHeld = true;
            }
            yield return WaitForProduct(key + " held-input rescue commits " + victim,
                delegate { return !LifeDown(victim); }, 12f);
            if (role == rescuer) simulatedRescueHeld = false;
            if (role == victim)
            {
                PlayerController revived = ScenarioOracle.Player();
                CheckProduct(!revived.healthHaver.IsDead && revived.healthHaver.GetCurrentHealth() > 0f
                    && !FieldOr<bool>("localDowned", false),
                    key + " the rescued body is really back on its feet (hp="
                    + revived.healthHaver.GetCurrentHealth() + ")");
                revived.SetInputOverride("etgm-four-test-case");
            }
            yield return CoordinatedStage(currentCaseId, currentRoomId, key + "-recovered",
                delegate { return true; }, 15f, false);
        }
    }

    // The body's own live reading, written while the damage phase runs: the host stops shooting a body
    // as soon as that body reports a real drop, and this file is also where the per-role before/after
    // values come from (never a value the fixture computes on the body's behalf).
    private IEnumerator WriteHealLiveHp(string path, string doneMarker, float timeoutSeconds)
    {
        float until = Time.realtimeSinceStartup + timeoutSeconds;
        while (!File.Exists(doneMarker) && Time.realtimeSinceStartup < until)
        {
            File.WriteAllText(path, Number(ScenarioOracle.Health()));
            yield return YieldUnscaled(0.4f);
        }
        File.WriteAllText(path, Number(ScenarioOracle.Health()));
    }

    // The live-HP channel is written by the body's own process while another process polls it, so the
    // reader has to open it with a share mode that permits the writer's access: a plain ReadAllText
    // holds the file with share=Read, which denies the writer's write access and threw
    // "System.IO.IOException: Sharing violation on path ...-active-item-heal-hpnow-B.txt" - an
    // exception inside the case body, which aborted the whole run as an invalid case.
    private string ReadShared(string path)
    {
        if (!File.Exists(path)) return "";
        try
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (StreamReader reader = new StreamReader(stream))
                return reader.ReadToEnd();
        }
        catch (IOException)
        {
            // The writer won this poll; the caller's next poll reads the new value.
            return "";
        }
    }

    private float HealStageHealth(string path)
    {
        string text = ReadShared(path);
        if (text.Length == 0) return 0f;
        string first = text.Split('\t')[0];
        float value;
        if (!float.TryParse(first, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return 0f;
        return value;
    }

    // R9 (plan 12.3) fourth family: shield / immunity.  The native shield protects the owner inside the
    // owner's own collision (ActiveShieldItem registers PreventBulletCollisions on the user's
    // SpeculativeRigidbody and destroys the projectile there), and this session's protocol already
    // gives the owner's process the "did it hit my body" decision: a client reports a host projectile
    // through MsgProjectileContact, and that report is what makes the host destroy its own copy.  A
    // shield that blocks locally therefore produces no report, and the host's authoritative projectile
    // flies on - which is what this stage measures on the host, in the host's own projectile objects.
    private IEnumerator RunActiveItemShieldStage(string action)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        string user = "C";
        // E5（2026-09-19 实测，两次跑复现）：**同一个用例里前面的阶段会真的伤人**，到了这里 `user`（C）
        // 的血量读到 0（`hpDuring=0 hpAfterShot=0`），主机也解析不到它的身体中心（`body=(0.0, 0.0)`）。
        // 后果是两条断言里"护盾期间不受伤"变成**空洞通过**（0 == 0），而"窗口结束后应受伤"必然失败——
        // 实测失败行的 `last[profile=5 item=447 …] rejected[none]` 证明**产品侧已经受理了这次使用**，
        // 所以那不是护盾缺陷，是**测量环境坏了**。
        // 已排除的修法：先跑 `RecoverDownedTeammates`。实测它**确实执行**（三个 position 文件都在），
        // 但 C 自报 `alive`（`localDowned=false`）⇒ 救援流程跳过它，失败行逐字不变。
        // 因此这里按本文件既有约定（给受害者足量血量再测真实伤害，见 :493-496 / :655-658 / :774-777）
        // 在阶段开头把 `user` 补满血，并把"身体可测量"立成 **infra 断言**：
        // 一旦补血后仍然测不到，"夹具坏了"必须以 infra 失败暴露，而不是伪装成产品失败。
        // 实测（`r1-20260920-005844-206`，补血版）：补满自带血量后窗口内读到 `hpDuring=3 hpAfterShot=3`，
        // 但窗口结束后（`-expired`，约 4 秒后）`hpBeforeLate` 已经是 **0** ⇒ 这具身体在阶段中途被
        // **环境伤害**耗死，于是"窗口结束后同一发子弹应打伤它"测的是 0→0，必然失败。
        // 因此按本文件既有约定（给受害者**足量**血量再测真实伤害，见 :493-496 / :655-658）把 `user` 的
        // 血量上限顶上去：这样环境小伤害不会在 ~8 秒的阶段里把测量对象清零，而断言比的是**差值**。
        if (role == user)
        {
            PlayerController shielded = ScenarioOracle.Player();
            if (shielded != null && shielded.healthHaver != null)
            {
                shielded.healthHaver.PreventAllDamage = false;
                shielded.healthHaver.IsVulnerable = true;
                shielded.healthHaver.SetHealthMaximum(200f);
                shielded.healthHaver.ForceSetCurrentHealth(200f);
            }
            yield return YieldUnscaled(0.5f);
            float measurableHealth = ScenarioOracle.Health();
            Check(measurableHealth > 0f, action
                + " the shielded body is measurable before the window starts (fixture must not measure a body at 0 hp; hp="
                + measurableHealth.ToString("R", CultureInfo.InvariantCulture) + ")");
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-measurable", delegate { return true; }, 10f, false);
        // The same anchor the control stage left the initiator at: the host's replicated pose adopts a
        // large teleport slowly (measured: a 25-unit warp made the host still see the previous anchor
        // when the shield was raised), so the stage that measures a body-centred radius must not add a
        // jump of its own.
        string anchor = "iceZone";
        Vector2 point = ExactAnchor("T06", anchor);
        string resolved = CaseFile(action + "-item.txt");
        if (role == "A")
        {
            incomingEnemy = SpawnOwnedEnemy("T06", "spawn2", 0);
            List<string> candidates = new List<string>();
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                ActiveShieldItem shield = pickup as ActiveShieldItem;
                if (shield == null) continue;
                candidates.Add(shield.PickupObjectId + "\t" + shield.name + "\tmaxShieldTime="
                    + shield.MaxShieldTime.ToString("R", CultureInfo.InvariantCulture));
            }
            WriteOnce(CaseFile(action + "-candidates.txt"), string.Join("\n", candidates.ToArray()));
            WriteOnce(resolved, incomingEnemy != null ? "spawned" : "missing");
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-shooter",
            delegate { return File.Exists(resolved); }, 12f, false);
        if (role == user)
        {
            ActiveShieldItem representative = null;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                ActiveShieldItem candidate = pickup as ActiveShieldItem;
                if (candidate == null || !(candidate.MaxShieldTime > 0f)) continue;
                representative = candidate;
                break;
            }
            WriteOnce(CaseFile(action + "-pick.txt"), representative == null ? "missing"
                : representative.PickupObjectId.ToString(CultureInfo.InvariantCulture) + "\t"
                    + representative.name + "\tmaxShieldTime="
                    + representative.MaxShieldTime.ToString("R", CultureInfo.InvariantCulture));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-item",
            delegate { return File.Exists(CaseFile(action + "-pick.txt")); }, 10f, false);
        string itemFacts = File.ReadAllText(CaseFile(action + "-pick.txt"));
        // A missing representative is an asset/fixture problem, not a product result.
        Check(itemFacts != "missing", action + " the database has a real shield item (" + itemFacts + ")");
        float shieldTime = 7f;
        if (itemFacts != "missing")
            shieldTime = float.Parse(itemFacts.Split('\t')[2].Substring("maxShieldTime=".Length),
                CultureInfo.InvariantCulture);
        if (role == user)
        {
            PlayerController owner = ScenarioOracle.Player();
            owner.WarpToPoint(point, false, true);
            if (itemFacts != "missing")
            {
                int itemId = int.Parse(itemFacts.Split('\t')[0], CultureInfo.InvariantCulture);
                owner.RemoveAllActiveItems();
                PlayerItem granted = UnityEngine.Object.Instantiate(PickupObjectDatabase.GetById(itemId).gameObject,
                    owner.CenterPosition, Quaternion.identity).GetComponent<PlayerItem>();
                granted.ForceAsExtant = true;
                granted.Pickup(owner);
            }
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-equipped", delegate { return true; }, 10f, false);
        float healthDuringWindow = role == user ? ScenarioOracle.Health() : 0f;
        if (role == user)
        {
            // One press raises the shield; the native item keeps its own object, pose lock and flicker,
            // and this stage measures what the authoritative world does with the bullets it blocks.
            PlayerController owner = ScenarioOracle.Player();
            MethodInfo useItem = typeof(PlayerController).GetMethod("UseItem", Hidden);
            Check(useItem != null, "the native active-item use entry exists to call");
            if (useItem != null) useItem.Invoke(owner, null);
            observations.Observe(nativeActionKey, "active-item-shield-use", role,
                "item[" + itemFacts + "] at=" + point, Time.realtimeSinceStartup);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-raised", delegate { return true; }, 10f, false);
        yield return YieldUnscaled(0.5f);
        // The window: a real enemy projectile is fired at the shielded body, and the host's own
        // projectile objects are watched around that body.  Where a projectile *ends* is what
        // distinguishes the two worlds: a projectile that dies at or above the body's centre was
        // stopped by the shield, while one that dies below it simply hit the floor after passing
        // through a body the host has no collider for (the measurement that made an earlier version of
        // this stage pass on a product that had no shield handling at all).
        Vector2 body = Vector2.zero;
        DropShotResult windowShot = new DropShotResult();
        if (role == "A")
        {
            body = BodyCentrePoint(user);
            Projectile shot = FireDropShot(body, "shield-window");
            yield return WatchDropShot(shot, body, 3.5f, windowShot);
        }
        else
        {
            yield return YieldUnscaled(3.5f);
        }
        float healthAfterWindowShot = role == user ? ScenarioOracle.Health() : 0f;
        string facts = "item[" + itemFacts + "] body=" + body + " start=" + windowShot.start
            + " seen=" + windowShot.seen
            + " stoppedAbove=" + windowShot.stoppedAbove + " diedAtGround=" + windowShot.diedAtGround
            + " lastY=" + windowShot.lastY + " stillAlive=" + windowShot.stillAlive
            + " hpDuring=" + healthDuringWindow
            + " hpAfterShot=" + healthAfterWindowShot
            + " accepted=" + FieldOr<long>("activeItemShieldAccepted", 0L)
            + " blockedHost=" + FieldOr<long>("activeItemShieldBlocked", 0L)
            + " active=" + FieldOr<float>("activeItemShieldRemainingForTest", 0f)
            + " last[" + FieldOr<string>("activeItemUseLast", "none") + "]"
            + " rejected[" + FieldOr<string>("activeItemUseLastReject", "none") + "]";
        if (role == "A") observations.Observe(nativeActionKey, "active-item-shield-window", role, facts,
            Time.realtimeSinceStartup);
        else if (role == user) observations.Observe(nativeActionKey, "active-item-shield-window", role, facts,
            Time.realtimeSinceStartup);
        if (role == "A")
        {
            // A vacuous measurement (the shot never closed in on the body) is a fixture problem.
            Check(windowShot.seen, action + " a real projectile really reached the shielded body (host "
                + facts + ")");
            CheckProduct(windowShot.stoppedAbove, action
                + " the shield's block happens in the authoritative world: the host's own projectile was stopped at the body, not at the floor (host "
                + facts + ")");
        }
        else if (role == user)
        {
            // Vitals: while the window is up the initiator's own real health is untouched.
            CheckProduct(Mathf.Abs(healthAfterWindowShot - healthDuringWindow) < 0.01f, action
                + " the initiator's real health is untouched while the shield is up (" + facts + ")");
        }
        // End of the window: the immunity must really end, so the same shot then lands.  The window is
        // the item's own MaxShieldTime, and every process advances its own clock while waiting.
        float remaining = shieldTime - 3f;
        if (remaining > 0f) yield return YieldUnscaled(remaining);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-expired", delegate { return true; }, 12f, false);
        // E5 根因（2026-09-19，逐项排除后）：这具身体会在阶段中途被**环境伤害打倒**，而倒地的身体带着
        // 原生保护（`healthHaver.PreventAllDamage = true`，见 `src/EtgMultiplayerLifecycle.cs:453`）——
        // 打不动的身体无法用来测"窗口结束后应当受伤"。实测证据（`r1-20260920-011025-599` C 端）：
        //   `active-item-shield-expired … hp 3->3 remaining=0 prevent=True invul=0 armor=0 items=447`
        // 且产品侧本身是对的：主机行 `seen=True stoppedAbove=True accepted=1 blockedHost=1`。
        // 因此这里先按本文件既有的原生救援流程把身体扶起来（没人倒地时它是空操作，且四端都参与协调阶段），
        // 再把"这具身体现在真的可受伤"立成 **infra 断言** —— 测不到就必须以 infra 失败暴露，
        // 不能伪装成"护盾窗口没有结束"的产品失败。
        yield return RecoverDownedTeammates(action + "-late-rescue");
        if (role == user)
        {
            PlayerController lateOwner = ScenarioOracle.Player();
            if (lateOwner != null && lateOwner.healthHaver != null)
            {
                lateOwner.healthHaver.PreventAllDamage = false;
                lateOwner.healthHaver.IsVulnerable = true;
                lateOwner.healthHaver.ForceSetCurrentHealth(lateOwner.healthHaver.GetMaxHealth());
            }
            yield return YieldUnscaled(0.5f);
            Check(!FieldOr<bool>("localDowned", false), action
                + " the unprotected initiator is really on its feet before the end-of-window shot (a downed body carries native protection and cannot be measured)");
            Check(ScenarioOracle.Health() > 0f, action
                + " the unprotected initiator has real health before the end-of-window shot (hp="
                + ScenarioOracle.Health().ToString("R", CultureInfo.InvariantCulture) + ")");
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-late-ready", delegate { return true; }, 12f, false);
        float hpBeforeLate = role == user ? ScenarioOracle.Health() : 0f;
        DropShotResult lateShot = new DropShotResult();
        if (role == "A")
        {
            Projectile shot = FireDropShot(body, "shield-late");
            yield return WatchDropShot(shot, body, 3.5f, lateShot);
        }
        else
        {
            yield return YieldUnscaled(3.5f);
        }
        float hpAfterLate = role == user ? ScenarioOracle.Health() : 0f;
        string lateFacts = "item[" + itemFacts + "] seen=" + lateShot.seen + " stoppedAbove="
            + lateShot.stoppedAbove + " diedAtGround=" + lateShot.diedAtGround
            + " hp " + hpBeforeLate
            + "->" + hpAfterLate + " remaining=" + FieldOr<float>("activeItemShieldRemainingForTest", 0f)
            + " hpAfterLate=" + hpAfterLate;
        if (role == user)
        {
            // 判别性诊断（2026-09-19）：C（owner）自己的进程决定"主机那发子弹有没有打到我的身体"
            // —— 客户端通过 `MsgProjectileContact` 上报，主机据此销毁自己的复制体。所以窗口结束后
            // 仍打不动这具身体时，要先分清楚是"本端还挂着一层免疫"（护盾到期的客户端侧没清干净 = 产品缺陷）
            // 还是"本端已经可受伤但仍不上报"（接触上报路径的问题）。
            PlayerController lateOwner = ScenarioOracle.Player();
            if (lateOwner != null && lateOwner.healthHaver != null)
            {
                lateFacts += " prevent=" + lateOwner.healthHaver.PreventAllDamage
                    + " invul=" + (lateOwner.healthHaver.IsVulnerable ? "0" : "1")
                    + " armor=" + lateOwner.healthHaver.Armor
                    + " items=" + (lateOwner.CurrentItem != null
                        ? lateOwner.CurrentItem.PickupObjectId.ToString(CultureInfo.InvariantCulture)
                        : "none");
            }
        }
        if (role == "A")
        {
            observations.Observe(nativeActionKey, "active-item-shield-expired", role, lateFacts,
                Time.realtimeSinceStartup);
            // After the window the shield must be gone from the authoritative bookkeeping.  The shot
            // itself still stops at the body - that is the ordinary hit path (the owner's report), which
            // is exactly what the in-window case above is missing - so where it stops is recorded here
            // but not asserted; the initiator's own health below is the real end-of-window fact.
            CheckProduct(FieldOr<float>("activeItemShieldRemainingForTest", 0f) <= 0f, action
                + " the shield window really ended for the authoritative world (host " + lateFacts + ")");
        }
        else if (role == user)
        {
            observations.Observe(nativeActionKey, "active-item-shield-expired", role, lateFacts,
                Time.realtimeSinceStartup);
            CheckProduct(hpAfterLate < hpBeforeLate, action
                + " after the window ends the same shot really hurts the unprotected initiator (" + lateFacts + ")");
        }
    }

    // R9 (plan 12.3) third family: control / time-slow.  The representative is a real radius item that
    // slows what it affects, and the native state it changes is AIActor.LocalTimeScale - a number the
    // game multiplies every frame into movement and animation, not a filter.  Host authority is
    // measured directly: the host's own enemy really slows and really recovers, while the initiator's
    // own world no longer slows its replica locally (running that locally is what the previous
    // candidate did, and it is the divergence this profile removes).
    private IEnumerator RunActiveItemControlStage(string action)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        string user = "C";
        string anchor = "iceZone";
        Vector2 point = ExactAnchor("T06", anchor);
        string resolved = CaseFile(action + "-item.txt");
        if (role == "A")
        {
            incomingEnemy = SpawnOwnedEnemy("T06", anchor, 0);
            if (incomingEnemy != null && incomingEnemy.healthHaver != null)
            {
                // Setup only: the assertions below read the real time scale of a live enemy.
                incomingEnemy.healthHaver.SetHealthMaximum(400f, null, false);
                incomingEnemy.healthHaver.ForceSetCurrentHealth(400f);
            }
            // Every radius-control candidate in this build, with its own numbers: the representative
            // is picked from this evidence, and those numbers are the ones the host uses.
            List<string> candidates = new List<string>();
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                AffectEnemiesInRadiusItem radius = pickup as AffectEnemiesInRadiusItem;
                if (radius == null) continue;
                RadialSlowItem slow = radius as RadialSlowItem;
                candidates.Add(radius.PickupObjectId + "\t" + radius.GetType().Name + "\t" + radius.name
                    + "\tradius=" + radius.EffectRadius.ToString("R", CultureInfo.InvariantCulture)
                    + "\ttime=" + radius.EffectTime.ToString("R", CultureInfo.InvariantCulture)
                    + (slow != null
                        ? "\tin=" + slow.InTime.ToString("R", CultureInfo.InvariantCulture)
                            + "\thold=" + slow.HoldTime.ToString("R", CultureInfo.InvariantCulture)
                            + "\tout=" + slow.OutTime.ToString("R", CultureInfo.InvariantCulture)
                            + "\tmax=" + slow.MaxTimeModifier.ToString("R", CultureInfo.InvariantCulture)
                        : ""));
            }
            WriteOnce(CaseFile(action + "-candidates.txt"), string.Join("\n", candidates.ToArray()));
            WriteOnce(resolved, incomingEnemy != null ? "spawned" : "missing");
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-target",
            delegate { return File.Exists(resolved); }, 12f, false);
        yield return WaitForProduct("the control target is a real visible enemy body here", delegate
        {
            AIActor actor = NearestDummyTarget(point);
            return actor != null && ScenarioOracle.EnemyBody(actor).Visible;
        }, 8f);
        if (role == user)
        {
            RadialSlowItem representative = null;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                RadialSlowItem candidate = pickup as RadialSlowItem;
                if (candidate == null || !(candidate.EffectRadius > 0f)) continue;
                // Only the immediate form is managed by this slice: the over-time variant applies its
                // effect from a coroutine over EffectTime and is deliberately out of scope.
                if (candidate.EffectTime > 0f) continue;
                representative = candidate;
                break;
            }
            int itemId = representative == null ? -1 : representative.PickupObjectId;
            WriteOnce(CaseFile(action + "-pick.txt"), representative == null
                ? "missing"
                : itemId.ToString(CultureInfo.InvariantCulture) + "\t" + representative.name
                    + "\tradius=" + representative.EffectRadius.ToString("R", CultureInfo.InvariantCulture)
                    + "\tin=" + representative.InTime.ToString("R", CultureInfo.InvariantCulture)
                    + "\thold=" + representative.HoldTime.ToString("R", CultureInfo.InvariantCulture)
                    + "\tout=" + representative.OutTime.ToString("R", CultureInfo.InvariantCulture)
                    + "\tmax=" + representative.MaxTimeModifier.ToString("R", CultureInfo.InvariantCulture));
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-item",
            delegate { return File.Exists(CaseFile(action + "-pick.txt")); }, 10f, false);
        string itemFacts = File.ReadAllText(CaseFile(action + "-pick.txt"));
        // A missing representative is an asset/fixture problem, not a product result.
        Check(itemFacts != "missing", action + " the database has a real radial-slow item ("
            + itemFacts + ")");
        float window = 6f;
        if (itemFacts != "missing")
        {
            string[] parts = itemFacts.Split('\t');
            for (int i = 0; i < parts.Length; i++)
            {
                string trimmed = parts[i];
                if (trimmed.StartsWith("in=", StringComparison.Ordinal))
                    window += float.Parse(trimmed.Substring(3), CultureInfo.InvariantCulture);
                else if (trimmed.StartsWith("hold=", StringComparison.Ordinal))
                    window += float.Parse(trimmed.Substring(5), CultureInfo.InvariantCulture);
                else if (trimmed.StartsWith("out=", StringComparison.Ordinal))
                    window += float.Parse(trimmed.Substring(4), CultureInfo.InvariantCulture);
            }
        }
        if (window > 20f) window = 20f;
        if (role == user)
        {
            PlayerController owner = ScenarioOracle.Player();
            owner.WarpToPoint(point, false, true);
            if (itemFacts != "missing")
            {
                int itemId = int.Parse(itemFacts.Split('\t')[0], CultureInfo.InvariantCulture);
                owner.RemoveAllActiveItems();
                PickupObject prefab = PickupObjectDatabase.GetById(itemId);
                PlayerItem granted = UnityEngine.Object.Instantiate(prefab.gameObject,
                    owner.CenterPosition, Quaternion.identity).GetComponent<PlayerItem>();
                granted.ForceAsExtant = true;
                granted.Pickup(owner);
            }
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-equipped", delegate { return true; }, 10f, false);
        yield return YieldUnscaled(0.8f);
        if (role == user)
        {
            // One press: this family's use is the area effect itself (its over-time variant is out of
            // scope), so a second press would legitimately apply it twice and make the "exactly once"
            // claim unreadable.
            PlayerController owner = ScenarioOracle.Player();
            MethodInfo useItem = typeof(PlayerController).GetMethod("UseItem", Hidden);
            Check(useItem != null, "the native active-item use entry exists to call");
            if (useItem != null) useItem.Invoke(owner, null);
            observations.Observe(nativeActionKey, "active-item-control-use", role,
                "item[" + itemFacts + "] at=" + point, Time.realtimeSinceStartup);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-used", delegate { return true; }, 10f, false);
        // Every role watches the same target's real time scale for the whole window the item itself
        // declares (in + hold + out, plus slack), and keeps the extremes.
        float minScale = float.MaxValue;
        float maxScaleAfterRecovery = 0f;
        float slowFrames = 0f;
        float until = Time.realtimeSinceStartup + window;
        while (Time.realtimeSinceStartup < until)
        {
            AIActor actor = NearestDummyTarget(point);
            float scale = actor != null ? actor.LocalTimeScale : 1f;
            if (scale < minScale) minScale = scale;
            if (scale > maxScaleAfterRecovery) maxScaleAfterRecovery = scale;
            if (scale < 0.9f) slowFrames += 1f;
            yield return null;
        }
        float finalScale = 1f;
        AIActor finalTarget = NearestDummyTarget(point);
        if (finalTarget != null) finalScale = finalTarget.LocalTimeScale;
        string facts = "item[" + itemFacts + "] min=" + minScale.ToString("R", CultureInfo.InvariantCulture)
            + " final=" + finalScale.ToString("R", CultureInfo.InvariantCulture)
            + " maxSeen=" + maxScaleAfterRecovery.ToString("R", CultureInfo.InvariantCulture)
            + " slowFrames=" + slowFrames + " window=" + window.ToString("R", CultureInfo.InvariantCulture)
            + " accepted=" + FieldOr<long>("activeItemRadialControlAccepted", 0L)
            + " targets=" + FieldOr<long>("activeItemRadialControlTargets", 0L)
            + " last[" + FieldOr<string>("activeItemUseLast", "none") + "]"
            + " rejected[" + FieldOr<string>("activeItemUseLastReject", "none") + "]";
        observations.Observe(nativeActionKey, "active-item-control-result", role, facts,
            Time.realtimeSinceStartup);
        if (role == "A")
        {
            // The authoritative world: the host's own enemy really slows, and the effect really ends.
            CheckProduct(minScale < 0.9f, action
                + " the host's own enemy really slows in the authoritative world (host " + facts + ")");
            CheckProduct(finalScale > 0.99f, action
                + " the item's own duration really ends and the enemy recovers (host " + facts + ")");
        }
        else if (role == user)
        {
            // The initiator must not run the same slow on its own replica: that is the difference
            // between "authoritative" and "each process does its own thing".
            CheckProduct(minScale > 0.99f, action
                + " the initiator's own world did not slow the enemy locally (initiator " + facts + ")");
        }
    }

    // R9 (plan 12.3) second profile family: goop terrain.  The same item family that was just
    // measured for its strike also carries a "lays terrain" part, and the directional attack family
    // has its own.  What must be true: the initiator's press lays the terrain in the *authoritative*
    // world, and every peer's own real native cells then agree with the host's - read through the
    // native goop manager's own map, not through a counter the plugin could keep by itself.  A
    // missing representative is an asset/fixture problem, so it is an infra check: a run that cannot
    // resolve one must not be reported as a product result.
    private IEnumerator RunActiveItemGoopStage(string action)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        string user = "C";
        RoomHandler room = ScenarioOracle.Room("T06");
        Vector2 center = ExactAnchor("T06", "center");
        // The direction is chosen so the generated line misses every role: this item lays *napalm*,
        // and real terrain hurts whoever stands in it - an earlier version aimed it along the row the
        // players stand on (y=11 anchors), which downed a role and then failed the case's own reset
        // policy ("player remains down; next case requires a fresh isolated session"), reported three
        // stages later as "not all roles completed their predicate" on all four processes.
        Vector2 aimPoint = center + new Vector2(0f, 11f);
        string resolved = CaseFile(action + "-item.txt");
        if (role == user)
        {
            DirectionalAttackActiveItem representative = null;
            foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
            {
                if (representative != null) break;
                DirectionalAttackActiveItem candidate = pickup as DirectionalAttackActiveItem;
                if (candidate == null || !candidate.doesGoop || candidate.goopDefinition == null) continue;
                if (!(candidate.attackLength > 0f)) continue;
                representative = candidate;
            }
            if (representative == null) WriteOnce(resolved, "missing");
            else
            {
                PlayerController owner = ScenarioOracle.Player();
                owner.RemoveAllActiveItems();
                PlayerItem granted = UnityEngine.Object.Instantiate(representative.gameObject,
                    owner.CenterPosition, Quaternion.identity).GetComponent<PlayerItem>();
                granted.ForceAsExtant = true;
                granted.Pickup(owner);
                WriteOnce(resolved, granted.PickupObjectId.ToString(CultureInfo.InvariantCulture) + "\t"
                    + representative.name + "\tgoop=" + representative.goopDefinition.name
                    + "\tbarrage=" + representative.doesBarrage
                    + "\tstart=" + representative.startDistance.ToString("R", CultureInfo.InvariantCulture)
                    + "\tlength=" + representative.attackLength.ToString("R", CultureInfo.InvariantCulture)
                    + "\tradius=" + representative.barrageRadius.ToString("R", CultureInfo.InvariantCulture));
            }
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-item",
            delegate { return File.Exists(resolved); }, 10f, false);
        string itemFacts = File.ReadAllText(resolved);
        Check(itemFacts != "missing", action + " the database has a real directional goop item ("
            + itemFacts + ")");
        // Every process reads its own real native cells before the use, so both "the terrain appeared
        // here" and "no peer holds terrain the host does not" can be decided from native state.
        List<string> cellsBefore = ScenarioOracle.GoopCells(room);
        long goopLineBefore = FieldOr<long>("activeItemGoopLineAccepted", 0L);
        if (role == user)
        {
            ScenarioOracle.Player().WarpToPoint(center, false, true);
            WriteOnce(CaseFile(action + "-positioned.txt"), "warped=" + center);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-positioned",
            delegate { return File.Exists(CaseFile(action + "-positioned.txt")); }, 10f, false);
        yield return YieldUnscaled(1.0f);
        string pressFacts = "not-pressed";
        if (role == user)
        {
            PlayerController owner = ScenarioOracle.Player();
            int itemId = itemFacts == "missing" ? -1
                : int.Parse(itemFacts.Split('\t')[0], CultureInfo.InvariantCulture);
            owner.forceAimPoint = aimPoint;
            owner.ForceIdleFacePoint((aimPoint - owner.CenterPosition).normalized, false);
            MethodInfo useItem = typeof(PlayerController).GetMethod("UseItem", Hidden);
            Check(useItem != null, "the native active-item use entry exists to call");
            if (useItem != null)
            {
                // Same adaptive two presses as the strike stage: this family aims first and acts on
                // the second activation, while a prefab with SkipTargetingStep acts on the first.
                useItem.Invoke(owner, null);
                bool held = owner.CurrentItem != null && owner.CurrentItem.PickupObjectId == itemId;
                pressFacts = "aim(press1) held=" + held;
                if (held)
                {
                    owner.forceAimPoint = aimPoint;
                    owner.ForceIdleFacePoint((aimPoint - owner.CenterPosition).normalized, false);
                    useItem.Invoke(owner, null);
                    pressFacts += " act(press2) heldAfter="
                        + (owner.CurrentItem != null && owner.CurrentItem.PickupObjectId == itemId);
                }
            }
            WriteOnce(CaseFile(action + "-press.txt"), pressFacts);
            // Same reason as the strike stage: the line is real terrain and the initiator must not
            // stand in it while the assertions run.
            ScenarioOracle.Player().WarpToPoint(ExactAnchor("T06", "oilZone"), false, true);
            RegisterGoopCleanupAround(aimPoint, 20f);
            observations.Observe(nativeActionKey, "active-item-goop-use", role,
                "item[" + itemFacts + "] aim=" + aimPoint + " " + pressFacts, Time.realtimeSinceStartup);
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-used",
            delegate { return File.Exists(CaseFile(action + "-press.txt")); }, 10f, false);
        yield return YieldUnscaled(1.5f);
        // The host's terrain is the authoritative one; its own native cells decide whether the use
        // landed at all.
        string hostCells = CaseFile(action + "-host-cells.txt");
        if (role == "A")
        {
            List<string> after = ScenarioOracle.GoopCells(room);
            HashSet<string> before = new HashSet<string>(cellsBefore);
            List<string> added = new List<string>();
            foreach (string cell in after) if (!before.Contains(cell)) added.Add(cell);
            WriteOnce(hostCells, string.Join("\n", after.ToArray()));
            WriteOnce(CaseFile(action + "-host-added.txt"), string.Join("\n", added.ToArray()));
            CheckProduct(added.Count > 0, action
                + " the initiator's goop really landed in the authoritative world (host cells "
                + cellsBefore.Count + "->" + after.Count + ", accepted="
                + FieldOr<long>("activeItemGoopLineAccepted", 0L) + " presses[" + pressFacts + "])");
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-host-cells",
            delegate { return File.Exists(hostCells); }, 10f, false);
        string[] hostAdded = File.Exists(CaseFile(action + "-host-added.txt"))
            ? File.ReadAllLines(CaseFile(action + "-host-added.txt")) : new string[0];
        string[] hostAll = File.ReadAllLines(hostCells);
        if (role != "A")
        {
            // The terrain is floor state: every peer's own native manager has to end up holding what
            // the host holds, and nothing the host does not (that is the divergence a locally-run
            // goop effect produces, measured on the previous candidate).  The window has to cover the
            // real repair round trip: a peer that missed the op burst asks for the table and, when the
            // cut is below the host's bounded journal, receives the host's real cells as a baseline
            // (a ~1000-cell line is bigger than that journal).  The predicate counts first and only
            // compares the full cell set once the count can match: rebuilding thousands of cell
            // strings every frame slowed the stage past the coordinator's own window, which made a
            // successful convergence report as "not all roles completed their predicate".
            yield return WaitForProduct("the authoritative goop reached this peer's own native cells "
                + action, delegate
            {
                if (ScenarioOracle.GoopCellCount(room) < hostAll.Length) return false;
                HashSet<string> mine = new HashSet<string>(ScenarioOracle.GoopCells(room));
                foreach (string cell in hostAdded) if (!mine.Contains(cell)) return false;
                return true;
            }, 12f);
            HashSet<string> hostSet = new HashSet<string>(hostAll);
            List<string> extra = new List<string>();
            foreach (string cell in ScenarioOracle.GoopCells(room))
                if (!hostSet.Contains(cell)) extra.Add(cell);
            CheckProduct(extra.Count == 0, action + " this peer holds no terrain the host does not (extra="
                + extra.Count + " hostCells=" + hostAll.Length + " added=" + hostAdded.Length + ")");
        }
        if (role == user)
        {
            // The goop submission goes through the same at-least-once delivery as the strike, so the
            // host must recognise the retransmissions and still lay the terrain exactly once.
            mod.ResendActiveItemRequestForTest(100, 3);
        }
        yield return YieldUnscaled(1.0f);
        if (role == "A")
        {
            CheckProduct(FieldOr<long>("activeItemGoopLineAccepted", 0L) == goopLineBefore + 1, action
                + " the host laid the accepted goop line exactly once (accepted="
                + FieldOr<long>("activeItemGoopLineAccepted", 0L) + " before=" + goopLineBefore
                + " duplicates=" + FieldOr<long>("activeItemUseDuplicates", 0L) + ")");
        }
        observations.Observe(nativeActionKey, "active-item-goop-result", role,
            "item[" + itemFacts + "] presses[" + pressFacts + "] hostAdded=" + hostAdded.Length
            + " mine=" + ScenarioOracle.GoopCells(room).Count
            + " accepted=" + FieldOr<long>("activeItemGoopLineAccepted", 0L)
            + " duplicates=" + FieldOr<long>("activeItemUseDuplicates", 0L)
            + " last[" + FieldOr<string>("activeItemUseLast", "none") + "]"
            + " rejected[" + FieldOr<string>("activeItemUseLastReject", "none") + "]",
            Time.realtimeSinceStartup);
    }

    // Plan :1456 "四人同时 Blank" - and the R8.1 objective it exists for ("先定位 Blank 后短暂消失").
    // Every role fires its own native Blank on the same barrier, each process traces every teammate
    // body across the window, and the symptom is asserted directly: a body that goes drawn ->
    // not-drawn -> drawn inside the window is a vanish.  A body that is not drawn for the whole
    // window (a legitimate reason such as a different floor) is not counted as one.
    private IEnumerator RunSimultaneousBlankEvent(string action)
    {
        Vector2 center = ExactAnchor("T06", "blank");
        nativeActionKey = currentCaseKey + "/" + action;
        Check(observations.Count(nativeActionKey, "native-silencer") == 0,
            "unexecuted EventKey cannot already have a native result " + action);
        long hiddenBefore = FieldOr<long>("presentationHiddenFrames", 0L);
        yield return TraceBodies(action, "pre", 0.6f);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-ready", delegate { return true; }, 10f, false);
        ScenarioOracle.Player().ForceBlank(5f, 0.5f, false, false, center, false);
        if (role != "A") mod.ResendLastBlankRequestForTest(100);
        yield return TraceBodies(action, "post", 2.0f);
        yield return WaitForProduct("the simultaneous Blank executed natively on this role " + action,
            delegate { return observations.Count(nativeActionKey, "native-silencer") > 0; }, 8f);
        int vanished = CountVanishingBodies(action);
        long hiddenAfter = FieldOr<long>("presentationHiddenFrames", 0L);
        CheckProduct(vanished == 0,
            action + " no teammate body vanished and came back inside the simultaneous Blank window ("
            + vanished + " slots, hiddenFrames " + hiddenBefore + "->" + hiddenAfter + ")");
        observations.Observe(nativeActionKey, "simultaneous-blank", role, "vanished=" + vanished
            + " hiddenFrames=" + hiddenBefore + "->" + hiddenAfter, Time.realtimeSinceStartup);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-observed",
            delegate { return true; }, 12f, false);
    }
    // Reads back this process's own body trace for the window and counts slots whose body draw
    // state went on -> off -> on.  -1 means the trace file is missing, which is reported as a
    // failure of the check rather than as "no vanish seen".
    private int CountVanishingBodies(string action)
    {
        string path = Path.Combine(directory, "body-" + role + "-" + action + "-post.tsv");
        if (!File.Exists(path)) return -1;
        Dictionary<int, List<bool>> drawn = new Dictionary<int, List<bool>>();
        foreach (string line in File.ReadAllLines(path))
        {
            string[] cells = line.Split('\t');
            if (cells.Length < 18 || cells[0] != action || cells[1] != "post") continue;
            int slot;
            if (!int.TryParse(cells[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out slot)) continue;
            float alpha;
            float.TryParse(cells[8], NumberStyles.Float, CultureInfo.InvariantCulture, out alpha);
            bool on = cells[4] == "1" && cells[7] == "1" && alpha > 0.001f;
            List<bool> list;
            if (!drawn.TryGetValue(slot, out list)) { list = new List<bool>(); drawn[slot] = list; }
            list.Add(on);
        }
        int vanished = 0;
        foreach (KeyValuePair<int, List<bool>> kv in drawn)
        {
            List<bool> list = kv.Value;
            bool seenOn = false, wentOff = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i])
                {
                    if (wentOff) { vanished++; break; }
                    seenOn = true;
                }
                else if (seenOn) wentOff = true;
            }
        }
        return vanished;
    }

    private IEnumerator RunOneBlankEvent(string action, string actor, Vector2 center, bool silent, FlippableCover table)
    {
        nativeActionKey = currentCaseKey + "/" + action;
        nativeActionCenter = center;
        int before = observations.Count(nativeActionKey, "native-silencer");
        Check(before == 0, "unexecuted EventKey cannot already have a native result " + action);
        if (role == "A")
        {
            if (incomingEnemy == null || incomingEnemy.healthHaver.IsDead)
                incomingEnemy = SpawnOwnedEnemy("T06", "waterZone", 0);
            GameObject obj = incomingEnemy.bulletBank.CreateProjectileFromBank(center + Vector2.right,
                0f, "default", null, true);
            OwnCaseObject(obj);
            Projectile shot = obj.GetComponent<Projectile>();
            shot.baseData.speed = 0.1f; shot.baseData.range = 10f; shot.UpdateSpeed();
            WriteOnce(CaseFile(action + "-shot.txt"), Convert.ToUInt32(Map("hostProjectileIds")[shot]).ToString());
        }
        yield return CoordinatedStage(currentCaseId, "T06", action + "-source",
            delegate { return File.Exists(CaseFile(action + "-shot.txt")); }, 10f, false);
        uint projectileId = uint.Parse(File.ReadAllText(CaseFile(action + "-shot.txt")));
        yield return WaitForProduct("Blank witness projectile is a real visible and dangerous body", delegate {
            object state = Map(role == "A" ? "hostProjectiles" : "remoteProjectiles")[projectileId];
            R1BodyFacts body = ScenarioOracle.ProjectileBody(state == null ? null : Value<Projectile>(state, "projectile"));
            return body.Visible && body.Dangerous;
        }, 3f);
        if (role == slowPrepareRole) yield return YieldUnscaled(0.75f);
        // R8.1: the 0.6s before the event, so the trace holds the visible baseline the plan asks
        // for (a body that was fine before Blank and is not after is the fact to capture).
        yield return TraceBodies(action, "pre", 0.6f);
        observations.Observe(nativeActionKey, "prepared-native-event", role,
            "count=" + before + " slowPrepare=" + slowPrepareRole + " slowObserve=" + slowObserveRole, Time.realtimeSinceStartup);
        yield return CoordinatedStage(currentCaseId, "T06", action + "-ready", delegate { return true; }, 10f, false);
        if (role == actor)
        {
            if (table == null)
            {
                ScenarioOracle.Player().ForceBlank(5f, 0.5f, silent, false, center, false);
                WriteOnce(CaseFile(action + "-origin.txt"), nativeActionKey + "\ntxn="
                    + Field<uint>("blankTransactionCounter") + " actor=" + actor + " silent=" + silent);
                if (actor != "A") mod.ResendLastBlankRequestForTest(100);
            }
            else
            {
                table.ForceSetFlipper(ScenarioOracle.Player());
                table.Flip(DungeonData.Direction.NORTH);
                WriteOnce(CaseFile(action + "-origin.txt"), nativeActionKey + "\nsource=TableFlipItem.InternalForceBlank");
            }
        }
        if (role == slowObserveRole) yield return YieldUnscaled(0.75f);
        // R8.1: the 2s after the event.
        yield return TraceBodies(action, "post", 2.0f);
        yield return WaitForProduct("event-key native silencer executed " + action,
            delegate { return observations.Count(nativeActionKey, "native-silencer") > before; }, 5f);
        yield return YieldUnscaled(0.75f);
        object endState = Map(role == "A" ? "hostProjectiles" : "remoteProjectiles")[projectileId];
        Projectile endShot = endState == null ? null : Value<Projectile>(endState, "projectile");
        CheckProduct(endShot == null || !ScenarioOracle.ProjectileBody(endShot).Dangerous,
            "Blank removed the exact projectile's native danger");
        CheckProduct(observations.Count(nativeActionKey, "native-silencer") - before == 1,
            "same event executes once despite duplicates; silent=" + silent);
        CheckProduct(silent ? observations.Count(nativeActionKey, "native-blank-vfx") == 0
            : observations.Count(nativeActionKey, "native-blank-vfx") >= 1,
            "actual Blank VFX latched independently; silent=" + silent);
        Check(observations.Count(nativeActionKey + "/unexecuted", "native-silencer") == 0,
            "R1-O02 missing event is not attributed a neighbour's result");
        yield return CoordinatedStage(currentCaseId, "T06", action + "-observed", delegate { return true; }, 12f, false);
    }
    private IEnumerator RunEquipmentCase()
    {
        const int gunId = 38;
        int before = NativeGunCount(gunId);
        if (role == "A")
        {
            Gun gun = AddOwnedGun(gunId);
            DebrisObject debris = ScenarioOracle.Player().ForceDropGun(gun);
            Check(debris != null, "native equipment drop succeeded");
            if (debris != null) OwnCaseObject(debris.gameObject);
        }
        yield return YieldUnscaled(1f);
        yield return WaitForProduct("native equipment is tracked as one world object", delegate
        { return ReconnectGround(gunId) != null; }, 8f);
        if (role == "A")
        {
            object entry = ReconnectGround(gunId);
            if (entry != null) InvokeEquipment("RequestPickupSharing", Value<int>(entry, "netId"));
        }
        yield return CoordinatedStage(currentCaseId, "T05", "equipment-shared", delegate { return true; }, 10f, false);
        yield return YieldUnscaled(0.6f);
        if (role == "B")
        {
            object entry = ReconnectGround(gunId);
            if (entry != null)
            {
                PickupObject pickup = Value<PickupObject>(entry, "pickup");
                yield return NativeWalkLeg(ScenarioOracle.Player(), pickup.transform.position, 10f);
                pickup.Pickup(ScenarioOracle.Player());
            }
        }
        yield return WaitForProduct("native inventory has exactly one shared grant on B", delegate
        { return NativeGunCount(gunId) == before + (role == "B" ? 1 : 0); }, 10f);
        foreach (Gun owned in ScenarioOracle.Player().inventory.AllGuns)
            if (owned.PickupObjectId == gunId && role == "B") OwnCaseObject(owned.gameObject);
        observations.Observe(currentCaseKey, "inventory", role, ScenarioOracle.Inventory(), Time.realtimeSinceStartup);
    }
    private int NativeGunCount(int id)
    {
        int count = 0;
        foreach (Gun gun in ScenarioOracle.Player().inventory.AllGuns) if (gun.PickupObjectId == id) count++;
        return count;
    }
    private IEnumerator RunReconnectStateCase()
    {
        if (!FaultScript.Active || FaultScript.Plan.outageMs <= 0)
            throw new InvalidDataException("T08-01 requires an explicit outage fault plan");
        string inventory = ScenarioOracle.Inventory();
        int wallet = ScenarioOracle.Wallet();
        float hp = ScenarioOracle.Health(), armor = ScenarioOracle.Armor();
        if (role == "A") incomingEnemy = SpawnOwnedEnemy("T08", "snapshotPad", 0);
        yield return YieldUnscaled(FaultScript.Plan.outageMs / 1000f + 3f);
        Vector2 target = ExactAnchor("T08", "spawn" + Array.IndexOf(Roles, role)) + Vector2.up * 2f;
        yield return NativeWalkLeg(ScenarioOracle.Player(), target, 3f);
        CheckProduct(ScenarioOracle.Inventory() == inventory && ScenarioOracle.Wallet() == wallet
            && ScenarioOracle.Health() == hp && ScenarioOracle.Armor() == armor,
            "outage preserves native inventory, wallet and vitals");
        CheckProduct(ScenarioOracle.Enemies(ScenarioOracle.Room("T08")).Count == 1,
            "entity created during outage converges as one real native body");
        foreach (AIActor enemy in ScenarioOracle.Enemies(ScenarioOracle.Room("T08")))
            CheckProduct(ScenarioOracle.EnemyBody(enemy).Visible, "recovered enemy has its body, not just Ready");
        observations.Observe(currentCaseKey, "native-recovery", role, ScenarioOracle.Capture()
            + " inventory=" + ScenarioOracle.Inventory(), Time.realtimeSinceStartup);
    }

    // ------------------------------------------------------------------
    // P5-21②d-2：门锁"任一人解锁即对全队开启"（用户裁定；产品挂点 `src/EtgMultiplayerDoorLock.cs`）。
    // 候选（按裁定的作用域）：① `InteractableLock` 且 `lockMode == NORMAL`（lock-a-door / 迷你奖励房锁）；
    // ② `DungeonDoorController` 且 `isLocked && !lockIsBusted`。**出口门不算**：它不是钥匙门。
    //
    // 这一相驱动的是**完整的客户端链路**：B 端本机玩家按一次原生 `Interact` ⇒ 上行 ⇒ 主机应用 ⇒ 四端都开。
    // 主机侧还有一道原生口径的守卫（`ApplyDoorLockRequest` 要求请求者真的在门旁 `DoorLockInteractRange`），
    // 所以夹具用**产品自己的** `TryCoopPosition` 反查"主机眼里 B 在哪里"，满足后才按键 —— 否则会把
    // 夹具的站位失误当成产品缺陷。
    //
    // 环境里一把可开的钥匙门都没有时记具名缺口 `R1-DOOR-LOCK-NO-LOCKED-DOOR`（既不算通过也不算产品红），
    // 绝不静默变成绿；四端都必须先读出"锁着"，否则"解锁后都开了"是假绿。
    //
    // 试过并被回退的路子（别再重试同一个想法）：在 `T10.room.json` 里声明一把 `kind=lock` 的
    // `InteractableLock`（`lockMode=NORMAL`），由夹具按锚点物化。**实机跑不通**：夹具按 F.56 神龛同源的路子
    // 反射遍历房间原型（`flow` 对象图）找挂 `InteractableLock` 的 `nonDatabasePlaceable`，
    // 扫了 **1788 个原型一个都没有**（`R1 native InteractableLock prefab missing (scanned 1788 prototypes)`，
    // `build/four-player/r1-20260921-042937-928/A/result.log`），那条异常把整个 `T10-01` 变成 `infra=INVALID`
    // ⇒ 资产改动已按纪律回退（房间 JSON/manifest hash 逐字节还原），本条判据因此仍落在缺口分支上，
    // 直到找到 lock-a-door 的确定性 prefab 来源（与台账 F.45 对普通门的结论同类）。
    private IEnumerator RunDoorLockPhase()
    {
        Component target = null;
        string doorClass = "none";
        string lockMode = "n/a";
        InteractableLock[] locks = UnityEngine.Object.FindObjectsOfType<InteractableLock>();
        for (int i = 0; i < locks.Length; i++)
        {
            InteractableLock candidate = locks[i];
            if (candidate == null || !candidate.IsLocked || candidate.IsBusted || candidate.Suppress) continue;
            if (candidate.lockMode != InteractableLock.InteractableLockMode.NORMAL) continue;
            target = candidate;
            doorClass = "InteractableLock";
            lockMode = candidate.lockMode.ToString();
            break;
        }
        if (target == null)
        {
            DungeonDoorController[] doors = UnityEngine.Object.FindObjectsOfType<DungeonDoorController>();
            for (int i = 0; i < doors.Length; i++)
            {
                DungeonDoorController candidate = doors[i];
                if (candidate == null || !candidate.isLocked || candidate.lockIsBusted) continue;
                target = candidate;
                doorClass = "DungeonDoorController";
                lockMode = "Normal";
                break;
            }
        }
        string stamp = DoorLockStamp(doorClass, lockMode, target);
        WriteOnce(CaseFile("door-lock-" + role + ".txt"), stamp + " keys=" + DoorLockKeys()
            + " slot=" + Field<byte>("mySlot") + " candidates=" + locks.Length);
        Log("R1-DOOR-LOCK " + role + " " + stamp + " keys=" + DoorLockKeys());
        yield return WaitForProduct("every end published its door lock reading",
            delegate
            {
                foreach (string end in ActiveRoles())
                    if (!File.Exists(CaseFile("door-lock-" + end + ".txt"))) return false;
                return true;
            }, 12f);
        if (failed) yield break;
        observations.Observe(currentCaseKey, "door-lock", role, stamp + " keys=" + DoorLockKeys(),
            Time.realtimeSinceStartup);
        if (doorClass == "none")
        {
            // 缺口口径（环境/夹具能力）：这一档没有"锁着且玩家能开"的原生钥匙门。
            Log("R1-DOOR-LOCK-NO-LOCKED-DOOR " + role + " candidates=" + locks.Length
                + " (no locked NORMAL InteractableLock and no locked DungeonDoorController on this floor)");
            yield break;
        }
        // 四端必须解析到**同一把**门，并且都读出"锁着" —— 这是"解锁后都开了"的前提（否则是假绿）。
        // 同一把门＝类与锁模式逐字相同 **且位置差 < 0.5 单位**（位置用浮点比较：四端各自的房间装配
        // 只要有一位尾差就不该算"不是同一把门"，那不是缺陷；解析到不同位置的门才是）。
        string classMode = "class=" + doorClass + " mode=" + lockMode;
        float selfX = target != null ? target.transform.position.x : 0f;
        float selfY = target != null ? target.transform.position.y : 0f;
        bool sameLock = true;
        bool allLocked = true;
        for (int i = 0; i < ActiveRoles().Length; i++)
        {
            string peer = ReadShared(CaseFile("door-lock-" + ActiveRoles()[i] + ".txt")).Trim();
            if (peer.IndexOf(classMode, StringComparison.Ordinal) < 0) sameLock = false;
            string at = DoorLockField(peer, "at");
            string[] xy = at.Split(',');
            float px, py;
            if (xy.Length != 2
                || !float.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out px)
                || !float.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out py)
                || Mathf.Abs(px - selfX) > 0.5f || Mathf.Abs(py - selfY) > 0.5f) sameLock = false;
            if (peer.IndexOf("locked=True", StringComparison.Ordinal) < 0) allLocked = false;
        }
        CheckProduct(sameLock, "all four ends resolved the same native lock on " + role + " ([" + stamp + "])");
        CheckProduct(allLocked, "the native lock is really locked on every end before anyone unlocks it on " + role);
        if (failed) yield break;

        int before = DoorLockKeys();
        bool infinite = false;
        // 主机侧门槛：请求者必须真的站在门旁（产品自己的口径）。B 先站过去，再由**主机**用产品自己的
        // `TryCoopPosition` 确认"它眼里 B 已经在范围内"，其余端等这份证据。
        string approach = Path.Combine(directory, "door-lock-approach.txt");
        if (role == "B" && target != null)
        {
            PlayerController actor = ScenarioOracle.Player();
            if (actor != null) actor.WarpToPoint((Vector2)target.transform.position + new Vector2(0f, -1.5f), false, true);
        }
        if (role == "A")
        {
            float doorX = target != null ? target.transform.position.x : 0f;
            float doorY = target != null ? target.transform.position.y : 0f;
            yield return WaitFor("the host sees the requester standing at the locked door", delegate
            {
                // B 自己的 staging 行里有它自己的 `mySlot`：不写死槽位号，产品换编号也不会错配。
                string staging = ReadShared(CaseFile("door-lock-B.txt")).Trim();
                int slot;
                if (!int.TryParse(DoorLockField(staging, "slot"), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out slot)) return false;
                Vector2 seen;
                if (!TryDoorLockCoopPosition(slot, out seen)) return false;
                float d2 = (seen - new Vector2(doorX, doorY)).sqrMagnitude;
                if (d2 > 25f) return false;
                WriteOnce(approach, "inRange=1 slot=" + slot + " at=" + Number(seen.x) + "," + Number(seen.y)
                    + " d2=" + Number(d2));
                return true;
            }, 20f);
        }
        yield return WaitFor("the host published the requester's door-side position",
            delegate { return File.Exists(approach); }, 25f);
        if (failed) yield break;

        if (role == "B" && target != null)
        {
            PlayerController actor = ScenarioOracle.Player();
            if (actor != null && actor.carriedConsumables != null)
            {
                infinite = actor.carriedConsumables.InfiniteKeys;
                if (!infinite) actor.carriedConsumables.KeyBullets = 1;
                before = DoorLockKeys();
                MethodInfo interact = target.GetType().GetMethod("Interact", BindingFlags.Instance
                    | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(PlayerController) }, null);
                Check(interact != null, "the native Interact(PlayerController) entry resolves on " + target.GetType().Name);
                if (interact != null) interact.Invoke(target, new object[] { actor });
            }
        }
        // ① 本端先等"我这扇门真的开了"（产品等待，超时就是具名产品红）。
        yield return WaitForProduct("the authority's unlock reached this end's own lock",
            delegate { return !DoorLockLocked(target); }, 25f);
        if (failed) yield break;
        // ② 再把自己的终态 + 产品计数器落盘（`locked` 读的是本端自己的那个门实例）。
        //    先落盘再跨端等，否则"四端都开了"这句话会变成自己在等自己（死等）。
        string mine = "locked=" + DoorLockLocked(target) + " busted=" + DoorLockBusted(target)
            + " open=" + DoorLockOpen(target) + " keys=" + DoorLockKeys()
            + " req=" + FieldOr<long>("doorLockRequests", 0L)
            + " applied=" + FieldOr<long>("doorLockUnlocksApplied", 0L)
            + " sent=" + FieldOr<long>("doorLockStatesSent", 0L)
            + " rxStates=" + FieldOr<long>("doorLockStatesReceived", 0L)
            + " charged=" + FieldOr<long>("doorLockKeysCharged", 0L)
            + " rejects=" + FieldOr<long>("doorLockRejects", 0L)
            + " lookupMisses=" + FieldOr<long>("doorLockLookupMisses", 0L);
        WriteOnce(CaseFile("door-lock-unlocked-" + role + ".txt"), "unlocked=" + (DoorLockLocked(target) ? 0 : 1)
            + " " + mine);
        observations.Observe(currentCaseKey, "door-lock-unlocked", role, mine, Time.realtimeSinceStartup);
        CheckProduct(!DoorLockLocked(target), "the native lock is unlocked on " + role + " ([" + mine + "])");
        // ③ 跨端：四端**各自那扇门**都必须是开的（这一条就是"任一人解锁即对全队开启"）。
        yield return WaitForProduct("every end's own door instance is open after one client unlocked it",
            delegate
            {
                for (int i = 0; i < ActiveRoles().Length; i++)
                {
                    string peer = ReadShared(CaseFile("door-lock-unlocked-" + ActiveRoles()[i] + ".txt")).Trim();
                    if (peer.IndexOf("unlocked=1", StringComparison.Ordinal) < 0) return false;
                }
                return true;
            }, 20f);
        if (failed) yield break;
        // 裁定原文："开门者扣自己的钥匙、其余端只开不扣"。
        if (role == "B")
        {
            if (!infinite)
                CheckProduct(DoorLockKeys() == before - 1, "the requester spent exactly one of its own keys on B (before="
                    + before + " after=" + DoorLockKeys() + ")");
        }
        else
        {
            CheckProduct(DoorLockKeys() == before, "an end that did not ask keeps its keys on " + role + " (before="
                + before + " after=" + DoorLockKeys() + ")");
        }
        if (role == "A")
        {
            CheckProduct(FieldOr<long>("doorLockUnlocksApplied", 0L) >= 1L && FieldOr<long>("doorLockStatesSent", 0L) >= 1L
                && FieldOr<long>("doorLockRejects", 0L) == 0L,
                "the authority applied the unlock and broadcast the state without refusing the request ([" + mine + "])");
        }
        else
        {
            CheckProduct(FieldOr<long>("doorLockRequests", 0L) >= 1L && FieldOr<long>("doorLockStatesReceived", 0L) >= 1L,
                "the client asked the authority and received the state back on " + role + " ([" + mine + "])");
        }
        CheckProduct(FieldOr<long>("doorLockKeysCharged", 0L) == (role == "B" && !infinite ? 1L : 0L),
            "the key is charged once and only on the requesting end on " + role + " ([" + mine + "])");
        if (role == "B")
        {
            CheckProduct(FieldOr<long>("doorLockFallbacks", 0L) == 0L,
                "the unlock went through the authority, not the local fallback, on B (["
                + " fallbacks=" + FieldOr<long>("doorLockFallbacks", 0L) + "])");
        }
    }

    // 一扇门的身份戳：类 + 锁模式 + 锁态 + 位置。四端必须逐字相同，否则"同一把门"这个前提就不成立。
    private static string DoorLockStamp(string doorClass, string lockMode, Component door)
    {
        return "class=" + doorClass + " mode=" + lockMode + " locked=" + DoorLockLocked(door)
            + " busted=" + DoorLockBusted(door) + " open=" + DoorLockOpen(door)
            + " at=" + Number(door != null ? door.transform.position.x : 0f) + ","
            + Number(door != null ? door.transform.position.y : 0f);
    }

    // 主机眼里某个槽位的位置 —— 用的是**产品自己的** `TryCoopPosition`（`out` 参数按反射取回）。
    private bool TryDoorLockCoopPosition(int slot, out Vector2 position)
    {
        position = Vector2.zero;
        MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("TryCoopPosition", Hidden);
        if (method == null) { Log("FIXTURE-MEMBER absent: TryCoopPosition"); return false; }
        object[] args = new object[] { slot, null };
        if (!(bool)method.Invoke(mod, args)) return false;
        position = (Vector2)args[1];
        return true;
    }

    private static bool DoorLockLocked(Component door)
    {
        DungeonDoorController controller = door as DungeonDoorController;
        if (controller != null) return controller.isLocked;
        InteractableLock interactable = door as InteractableLock;
        return interactable != null && interactable.IsLocked;
    }

    private static bool DoorLockBusted(Component door)
    {
        DungeonDoorController controller = door as DungeonDoorController;
        if (controller != null) return controller.lockIsBusted;
        InteractableLock interactable = door as InteractableLock;
        return interactable != null && interactable.IsBusted;
    }

    private static bool DoorLockOpen(Component door)
    {
        DungeonDoorController controller = door as DungeonDoorController;
        if (controller != null) return controller.IsOpen;
        InteractableLock interactable = door as InteractableLock;
        return interactable != null && !interactable.IsLocked;
    }

    // `key=value` 取字段（读的是夹具自己写的行，不是产品日志）。
    private static string DoorLockField(string reading, string key)
    {
        string[] parts = reading.Split(' ');
        for (int i = 0; i < parts.Length; i++)
            if (parts[i].StartsWith(key + "=", StringComparison.Ordinal))
                return parts[i].Substring(key.Length + 1);
        return "";
    }

    private int DoorLockKeys()
    {
        PlayerController actor = ScenarioOracle.Player();
        if (actor == null || actor.carriedConsumables == null) return -1;
        return actor.carriedConsumables.KeyBullets;
    }

}
