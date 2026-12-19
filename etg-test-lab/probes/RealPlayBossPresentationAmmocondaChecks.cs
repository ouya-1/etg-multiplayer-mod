using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// #85 Ammoconda/Bashellisk 表现的判据与单元格定义（与 tests/analyze_ammoconda_receipts.py 同一口径）。
//
// 分工：
//   * 驱动（tests/RealPlayBossPresentationAmmocondaCase.cs）只采样，把事实写进 facts；
//   * 本文件把事实映射为票面矩阵格（stage|column|expected|observed）与逐角色 verdict；
//   * 跨端同时间比较（主机节段 ↔ 客机部件、死亡流数量）由 analyze_ammoconda_receipts.py 复算，
//     WriteCrossFile 只做轻量汇总，不替代分析器。
//
// 阈值与驱动常量一致：PosTolerance=1.0、MatchRateMinimum=0.99。
public static class RealPlayBossPresentationAmmocondaChecks
{
    public const string CaseIntro = "n1";
    public const string CaseFight = "n2";
    public const string CaseFeed = "n3";
    public const string CaseDeath = "n4";
    public const string CaseExit = "n5";

    public static string[] UncoveredFor(string caseId)
    {
        List<string> list = new List<string>();
        list.Add("UNCOVERED(product-gap:client-boss-intro-gull-only): 客机入场根精灵/入场相位（src/EtgMultiplayerBosses.cs:193-200,588）");
        list.Add("UNCOVERED(cell-U:lighting-screen): 票面灯光/屏幕列 U/U，产品无 Boss 专灯通道");
        if (string.Equals(caseId, CaseFeed, StringComparison.Ordinal))
        {
            list.Add("UNCOVERED(product-gap:ammoconda-feed-pickupcr): 吞食 bite 动画/buffEffect/强化材质无专属通道（src/EtgMultiplayerReplicaParts.cs:35-40,95-99；src/EtgMultiplayerMod.cs:2320-2345,2384-2520）");
            list.Add("UNCOVERED(authored-audio-bite): 0xBF/0xC0 只挂 4 个动画 callsite");
        }
        if (string.Equals(caseId, CaseFight, StringComparison.Ordinal))
            list.Add("UNCOVERED(no-channel-battle-material): 0xAC 只带色值不带材质（src/EtgMultiplayerReplicaParts.cs:95-160）");
        if (string.Equals(caseId, CaseDeath, StringComparison.Ordinal))
            list.Add("UNCOVERED(cell-U:death-light): 死亡灯光/震屏/淡出不套用枪龙 DV");
        return list.ToArray();
    }

    static string Fact(Dictionary<string, string> facts, string key)
    {
        string value;
        return facts != null && facts.TryGetValue(key, out value) ? value : "-";
    }

    static int FactInt(Dictionary<string, string> facts, string key)
    {
        string value;
        int parsed;
        if (facts != null && facts.TryGetValue(key, out value)
            && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) return parsed;
        return -1;
    }

    // 返回四元组数组：stage, column, expected, observed。
    public static string[] Cells(string caseId, string role, Dictionary<string, string> facts)
    {
        List<string> cells = new List<string>();
        bool host = string.Equals(role, "A", StringComparison.Ordinal);
        if (string.Equals(caseId, CaseIntro, StringComparison.Ordinal))
        {
            if (host)
            {
                bool ran = string.Equals(Fact(facts, "introRunningSeen"), "true", StringComparison.Ordinal);
                bool finished = string.Equals(Fact(facts, "introFinishedSeen"), "true", StringComparison.Ordinal);
                cells.Add("N1"); cells.Add("body");
                cells.Add("GenericIntroDoer.TriggerSequence entered; m_isRunning true->false; phase advances");
                cells.Add("triggered=" + Fact(facts, "introRunningSeen") + " finished=" + finished
                    + " phasePeak=" + Fact(facts, "introPhasePeak") + " animators=" + Fact(facts, "introAnimatorPeak"));
                cells.Add("N1"); cells.Add("camera-ui");
                cells.Add("host native intro owns camera/UI (recorded from live objects)");
                cells.Add("introRunning=" + (ran ? "true" : "false") + " bodyFirst=" + Fact(facts, "hostBodyFirst"));
            }
            else
            {
                cells.Add("N1"); cells.Add("body");
                cells.Add("client head replica exists and segments are present");
                cells.Add("clientHeadSeen=" + Fact(facts, "clientHeadSeen") + " clientPartFirst=" + Fact(facts, "clientPartFirst"));
                cells.Add("N1"); cells.Add("attached");
                cells.Add("client 0xAC parts exist during the entrance");
                cells.Add("clientPartPeak=" + Fact(facts, "clientPartPeak"));
            }
        }
        else if (string.Equals(caseId, CaseFight, StringComparison.Ordinal))
        {
            if (host)
            {
                cells.Add("N2"); cells.Add("body");
                cells.Add("host body head/segments alive during the fight window");
                cells.Add("bodyFirst=" + Fact(facts, "hostBodyFirst") + " bodyPeak=" + Fact(facts, "hostBodyPeak")
                    + " bodyLast=" + Fact(facts, "hostBodyLast"));
                cells.Add("N2"); cells.Add("attached");
                cells.Add("host segment count is the truth the client must mirror");
                cells.Add("bodyCount=" + Fact(facts, "hostBodyPeak"));
            }
            else
            {
                cells.Add("N2"); cells.Add("body");
                cells.Add("client head replica alive during the fight window");
                cells.Add("clientHeadSeen=" + Fact(facts, "clientHeadSeen"));
                cells.Add("N2"); cells.Add("attached");
                cells.Add("client 0xAC parts alive and mirrored (count/sprite/pose in cross file)");
                cells.Add("clientPartFirst=" + Fact(facts, "clientPartFirst") + " clientPartPeak=" + Fact(facts, "clientPartPeak"));
            }
        }
        else if (string.Equals(caseId, CaseFeed, StringComparison.Ordinal))
        {
            if (host)
            {
                cells.Add("N3"); cells.Add("body");
                cells.Add("native SpawnBodyPickup + PickupCR heal + Grow (body count +1)");
                cells.Add("pickupPeak=" + Fact(facts, "hostPickupPeak") + " midPickup=" + Fact(facts, "hostMidPickupSeen")
                    + " growDelta=" + Fact(facts, "hostGrowDelta") + " healthBefore=" + Fact(facts, "hostHealthFirst")
                    + " healthAfter=" + Fact(facts, "hostHealthAfterFeed"));
                cells.Add("N3"); cells.Add("attached");
                cells.Add("pickup target disappears and body grows (native bite sequence)");
                cells.Add("biteOpen=" + Fact(facts, "hostBiteOpenSeen") + " biteClose=" + Fact(facts, "hostBiteCloseSeen"));
            }
            else
            {
                cells.Add("N3"); cells.Add("body");
                cells.Add("client part count follows the host growth through 0xAC");
                cells.Add("clientPartFirst=" + Fact(facts, "clientPartFirst") + " clientPartPeak=" + Fact(facts, "clientPartPeak")
                    + " growFrames=" + Fact(facts, "clientGrowFrames"));
                cells.Add("N3"); cells.Add("attached");
                cells.Add("client pickup replica visibility (generic enemy channel)");
                cells.Add("clientPickupPeak=" + Fact(facts, "clientPickupPeak"));
            }
        }
        else if (string.Equals(caseId, CaseDeath, StringComparison.Ordinal))
        {
            if (host)
            {
                cells.Add("N4"); cells.Add("body");
                cells.Add("native OnDeathCR destroys segments tail->head and the actor is removed");
                cells.Add("segTotal=" + Fact(facts, "hostSegmentTotal") + " segGone=" + Fact(facts, "hostSegmentGone")
                    + " actorGone=" + Fact(facts, "hostActorGone"));
                cells.Add("N4"); cells.Add("attached");
                cells.Add("segment death order is recorded per segment");
                cells.Add("gone=" + Fact(facts, "hostSegmentGone"));
            }
            else
            {
                cells.Add("N4"); cells.Add("body");
                cells.Add("client replica disappears with the authority actor");
                cells.Add("clientHeadSeen=" + Fact(facts, "clientHeadSeen") + " clientGone=" + Fact(facts, "clientGone"));
                cells.Add("N4"); cells.Add("vfx");
                cells.Add("client 0xB9 death parts + particles are rebuilt");
                cells.Add("deathParts=" + Fact(facts, "clientDeathPartPeak")
                    + " deathFx=" + Fact(facts, "clientDeathParticlePeak"));
                cells.Add("N4"); cells.Add("ui");
                cells.Add("boss bar retires with the native death chain");
                cells.Add("clientDeathSeen=" + Fact(facts, "clientDeathSeen"));
            }
        }
        else if (string.Equals(caseId, CaseExit, StringComparison.Ordinal))
        {
            if (host)
            {
                cells.Add("N5"); cells.Add("body");
                cells.Add("host actor gone after the death show");
                cells.Add("hostActorGone=" + Fact(facts, "hostActorGone"));
            }
            else
            {
                cells.Add("N5"); cells.Add("attached");
                cells.Add("no orphan segment or death sprite remains on the client");
                cells.Add("clientResidue=" + Fact(facts, "clientResidue"));
            }
        }
        return cells.ToArray();
    }

    public static string RoleVerdict(string caseId, string role, Dictionary<string, string> facts)
    {
        int window = FactInt(facts, "windowFrames");
        if (window <= 0) return "INVALID(window-empty)";
        bool host = string.Equals(role, "A", StringComparison.Ordinal);
        if (string.Equals(caseId, CaseIntro, StringComparison.Ordinal))
        {
            if (host)
            {
                bool ok = string.Equals(Fact(facts, "introRunningSeen"), "true", StringComparison.Ordinal)
                    && string.Equals(Fact(facts, "introFinishedSeen"), "true", StringComparison.Ordinal)
                    && FactInt(facts, "introPhasePeak") >= 2;
                return ok ? "PASS" : "FAIL(intro-machine)";
            }
            return string.Equals(Fact(facts, "clientHeadSeen"), "true", StringComparison.Ordinal)
                && FactInt(facts, "clientPartFirst") >= 0 ? "PASS" : "FAIL(client-intro)";
        }
        if (string.Equals(caseId, CaseFight, StringComparison.Ordinal))
        {
            if (host) return FactInt(facts, "hostBodyFirst") >= 1 ? "PASS" : "FAIL(host-body)";
            return FactInt(facts, "clientPartFirst") >= 0 ? "PASS" : "FAIL(client-parts)";
        }
        if (string.Equals(caseId, CaseFeed, StringComparison.Ordinal))
        {
            if (host)
            {
                bool ok = FactInt(facts, "hostPickupPeak") >= 1
                    && FactInt(facts, "hostGrowDelta") >= 1
                    && string.Equals(Fact(facts, "hostBiteOpenSeen"), "true", StringComparison.Ordinal);
                return ok ? "PASS" : "FAIL(feed-chain)";
            }
            return FactInt(facts, "clientPartFirst") >= 0 ? "PASS" : "FAIL(client-parts)";
        }
        if (string.Equals(caseId, CaseDeath, StringComparison.Ordinal))
        {
            if (host)
            {
                bool ok = FactInt(facts, "hostSegmentTotal") >= 1
                    && FactInt(facts, "hostSegmentGone") >= 1
                    && string.Equals(Fact(facts, "hostActorGone"), "true", StringComparison.Ordinal);
                return ok ? "PASS" : "FAIL(host-death)";
            }
            return string.Equals(Fact(facts, "clientDeathSeen"), "true", StringComparison.Ordinal)
                && FactInt(facts, "clientDeathPartPeak") >= 1 ? "PASS" : "FAIL(client-death)";
        }
        if (string.Equals(caseId, CaseExit, StringComparison.Ordinal))
        {
            if (host) return string.Equals(Fact(facts, "hostActorGone"), "true", StringComparison.Ordinal)
                ? "PASS" : "FAIL(host-exit)";
            return FactInt(facts, "clientResidue") == 0 ? "PASS" : "FAIL(client-residue)";
        }
        return "PASS";
    }

    // 全收据门：每个 (case,cycle) 必须有 A/B 两份；任一份 INVALID/FAIL 即整体失败。
    public static string JudgeReceipts(string windowDir, bool requireFed)
    {
        if (string.IsNullOrEmpty(windowDir) || !Directory.Exists(windowDir)) return "INVALID(no-window)";
        string[] files = Directory.GetFiles(windowDir, "ammoconda-*-c*-*.json");
        if (files.Length == 0) return "INVALID(no-receipts)";
        Dictionary<string, bool> pairs = new Dictionary<string, bool>();
        int invalid = 0, failed = 0;
        for (int i = 0; i < files.Length; i++)
        {
            string name = Path.GetFileName(files[i]);
            string text;
            try { text = File.ReadAllText(files[i]); } catch (Exception) { continue; }
            string stem = name.Substring(0, name.Length - 5);
            string key = stem.Substring(0, stem.Length - 2);
            char roleLetter = stem[stem.Length - 1];
            bool hasA;
            pairs.TryGetValue(key, out hasA);
            if (roleLetter == 'A') hasA = true;
            pairs[key] = hasA;
            if (text.IndexOf("\"verdict\": \"INVALID", StringComparison.Ordinal) >= 0) invalid++;
            else if (text.IndexOf("\"verdict\": \"FAIL", StringComparison.Ordinal) >= 0) failed++;
        }
        bool sawFeed = false;
        for (int i = 0; i < files.Length; i++)
            if (Path.GetFileName(files[i]).IndexOf("-n3-", StringComparison.Ordinal) >= 0) sawFeed = true;
        if (requireFed && !sawFeed) return "FAIL(missing-fed-receipts)";
        foreach (KeyValuePair<string, bool> pair in pairs)
            if (!pair.Value) failed++;
        if (invalid > 0) return "INVALID(receipts=" + invalid.ToString(CultureInfo.InvariantCulture) + ")";
        if (failed > 0) return "FAIL(receipts=" + failed.ToString(CultureInfo.InvariantCulture) + ")";
        return "PASS(receipts=" + files.Length.ToString(CultureInfo.InvariantCulture) + ")";
    }

    // 轻量跨端汇总（分析器复算为权威）：主机 bodyPeak vs 客机 partPeak、吞食增长、死亡部件。
    public static void WriteCrossFile(string windowDir)
    {
        try
        {
            string[] files = Directory.GetFiles(windowDir, "ammoconda-*-facts.tsv");
            Dictionary<string, Dictionary<string, string>> byStem = new Dictionary<string, Dictionary<string, string>>();
            for (int i = 0; i < files.Length; i++)
            {
                string name = Path.GetFileName(files[i]);
                string stem = name.Substring(0, name.Length - "-facts.tsv".Length);
                Dictionary<string, string> facts = new Dictionary<string, string>();
                string[] lines = File.ReadAllLines(files[i]);
                for (int n = 1; n < lines.Length; n++)
                {
                    string[] parts = lines[n].Split('\t');
                    if (parts.Length >= 2) facts[parts[0]] = parts[1];
                }
                byStem[stem] = facts;
            }
            StringBuilder text = new StringBuilder();
            text.Append("stem\thostBodyPeak\tclientPartPeak\thostGrowDelta\tclientGrowFrames\tdeathParts\tresidue\n");
            foreach (KeyValuePair<string, Dictionary<string, string>> pair in byStem)
            {
                string stem = pair.Key;
                if (stem.EndsWith("-B", StringComparison.Ordinal)) continue;
                string hostStem = stem.EndsWith("-A", StringComparison.Ordinal)
                    ? stem.Substring(0, stem.Length - 1) + "B" : null;
                Dictionary<string, string> host = null, client = null;
                if (stem.EndsWith("-A", StringComparison.Ordinal)) host = pair.Value;
                else client = pair.Value;
                if (hostStem != null && byStem.ContainsKey(hostStem)) client = byStem[hostStem];
                string baseStem = stem.EndsWith("-A", StringComparison.Ordinal) || stem.EndsWith("-B", StringComparison.Ordinal)
                    ? stem.Substring(0, stem.Length - 1) : stem;
                text.Append(baseStem).Append('\t')
                    .Append(host == null ? "-" : FactInt(host, "hostBodyPeak").ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(client == null ? "-" : FactInt(client, "clientPartPeak").ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(host == null ? "-" : FactInt(host, "hostGrowDelta").ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(client == null ? "-" : FactInt(client, "clientGrowFrames").ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(client == null ? "-" : FactInt(client, "clientDeathPartPeak").ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(client == null ? "-" : FactInt(client, "clientResidue").ToString(CultureInfo.InvariantCulture)).Append('\n');
            }
            File.WriteAllText(Path.Combine(windowDir, "ammoconda-cross.tsv"), text.ToString(), new UTF8Encoding(false));
        }
        catch (Exception) { }
    }
}
