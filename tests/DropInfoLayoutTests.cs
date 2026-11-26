using System;
using System.Collections.Generic;
using System.Text;
using EtgMultiplayer;

public static class DropInfoLayoutChecks
{
    private static int checks;

    private static void Check(bool condition, string what)
    {
        checks++;
        if (!condition)
        {
            Console.Error.WriteLine("FAIL: " + what);
            throw new Exception(what);
        }
    }

    public static void Main()
    {
        DropInfoVisualLabels labels = new DropInfoVisualLabels();

        // 1. Gun with class, estimated DPS, damage, clip/ammo/reload, secondary ballistics, ground price/sale, synergies, summary + multi-paragraph full entry
        DropInfoVisualModel gun = DropInfoVisualParser.Parse(
            "S级",
            "类型 枪械 | 全自动的",
            "类别 爆炸 | DPS 42.5 (基础估算) | 伤害 10/6 爆炸 12.5\n弹匣 15 | 弹药上限 无限 | 换弹 1.8s\n射速间隔 0.25s | 弹速 35\n射程 80 | 击退 12 | 散布 4\n射击模块 2\n买价 65 | 售价 7",
            "协同 胶带组合 (胶带)\n协同 虚空军团 (虚空突击步枪 / 虚空霰弹枪) 已激活\n更多协同 2",
            "摘要 高速连发等离子炮\n\n图鉴 第一段说明。\n第二段补充。",
            "我的掉落物",
            "双人均可拾取后触发额外火花",
            labels);

        Check(gun.badges.Count == 4, "gun has quality + type + style + gunClass badges");
        Check(gun.badges[0].text == "S级" && gun.badges[0].tone == DropInfoBadgeTone.Quality, "quality badge");
        Check(gun.badges[1].text == "枪械" && gun.badges[1].tone == DropInfoBadgeTone.Neutral, "type badge");
        Check(gun.badges[2].text == "全自动的" && gun.badges[2].tone == DropInfoBadgeTone.Accent, "style badge");
        Check(gun.badges[3].text == "爆炸" && gun.badges[3].tone == DropInfoBadgeTone.Muted, "gun class promoted to badge");

        Check(gun.hasEstimatedDps, "estimated DPS flag captured");
        Check(gun.primaryStats.Count == 7, "gun primary stats count");
        Check(gun.primaryStats[0].label == "DPS" && gun.primaryStats[0].value == "42.5" && gun.primaryStats[0].tone == DropInfoStatTone.Gold, "clean DPS value without redundant suffix");
        Check(gun.primaryStats[1].label == "伤害" && gun.primaryStats[1].value == "10/6 爆炸 12.5" && gun.primaryStats[1].tone == DropInfoStatTone.Emphasis, "damage stat");
        Check(gun.primaryStats[2].label == "弹匣" && gun.primaryStats[2].value == "15", "magazine stat");
        Check(gun.primaryStats[3].label == "弹药上限" && gun.primaryStats[3].value == "无限", "reserve ammo stat");
        Check(gun.primaryStats[4].label == "换弹" && gun.primaryStats[4].value == "1.8s", "reload stat");
        Check(gun.primaryStats[5].label == "买价" && gun.primaryStats[5].value == "65" && gun.primaryStats[5].tone == DropInfoStatTone.Gold, "ground buy price");
        Check(gun.primaryStats[6].label == "售价" && gun.primaryStats[6].value == "7" && gun.primaryStats[6].tone == DropInfoStatTone.Muted, "ground sale price");

        Check(gun.secondaryStats.Count == 6, "secondary ballistics stats count");
        Check(gun.secondaryStats[0].label == "射速间隔" && gun.secondaryStats[0].value == "0.25s", "fire interval");
        Check(gun.secondaryStats[5].label == "射击模块" && gun.secondaryStats[5].value == "2", "modules");

        Check(gun.synergies.Count == 2, "synergy count");
        Check(gun.synergies[0].active && gun.synergies[0].name == "虚空军团" && gun.synergies[0].needs == "虚空突击步枪 / 虚空霰弹枪", "active synergy sorted first");
        Check(!gun.synergies[1].active && gun.synergies[1].name == "胶带组合" && gun.synergies[1].needs == "胶带", "inactive synergy sorted second");
        Check(gun.synergyMoreText == "更多协同 2", "synergy more count kept");

        Check(gun.summaryTitle == "摘要" && gun.summaryText == "高速连发等离子炮", "summary split cleanly");
        Check(gun.fullEntryTitle == "图鉴" && gun.fullEntryText == "第一段说明。\n第二段补充。", "full entry preserves paragraph breaks");
        Check(gun.ownerNote == "我的掉落物" && gun.itemNote == "双人均可拾取后触发额外火花", "notes preserved");

        // 2. Shop item + active item cooldowns + unsellable
        DropInfoVisualModel shopActive = DropInfoVisualParser.Parse(
            "A级",
            "类型 主动",
            "买价 45 金币\n使用次数 1 | 房间冷却 2 | 时间冷却 5s | 所需伤害 300",
            "",
            "简介 瞬间冻结全屏子弹。",
            "已共享 · 任何人都能捡",
            "",
            labels);
        Check(shopActive.badges.Count == 3 && shopActive.badges[2].text == "买价 45 金币" && shopActive.badges[2].tone == DropInfoBadgeTone.Gold,
            "shop price with currency promoted to header gold badge");
        Check(shopActive.primaryStats.Count == 4, "active item uses + 3 cooldowns all in primary stats");
        Check(shopActive.primaryStats[0].label == "使用次数" && shopActive.primaryStats[3].label == "所需伤害" && shopActive.primaryStats[3].value == "300",
            "active item stats parsed cleanly");
        Check(shopActive.summaryTitle == "简介" && shopActive.summaryText == "瞬间冻结全屏子弹。", "non-gun summary label");
        Check(shopActive.fullEntryText == "", "summary-only description has no duplicate full entry");

        // 3. Special quality & unsellable + full-entry-only + custom labels + custom gun class without prefix
        DropInfoVisualLabels customLabels = new DropInfoVisualLabels();
        customLabels.qualityLabel = "质";
        customLabels.damageLabel = "DMG";
        DropInfoVisualModel special = DropInfoVisualParser.Parse(
            "特殊",
            "类型 枪械 | 蓄力",
            "聚能射线 | DMG 25\n不可出售",
            "协同 (弹匣插件 + 神秘芯片) 已激活\n协同 纯名协同",
            "图鉴 仅包含完整图鉴描述。",
            "",
            "",
            customLabels);
        Check(special.badges[0].text == "质 特殊", "custom qualityLabel prepended when overridden");
        Check(special.badges[3].text == "聚能射线" && special.badges[3].tone == DropInfoBadgeTone.Muted, "custom class text without prefix still promoted");
        Check(special.primaryStats[0].label == "DMG" && special.primaryStats[0].value == "25", "custom damage label honored");
        Check(special.primaryStats[1].label == "售价" && special.primaryStats[1].value == "不可出售" && special.primaryStats[1].tone == DropInfoStatTone.Muted,
            "unsellable rendered under sale label");
        Check(special.synergies[0].active && special.synergies[0].name == "" && special.synergies[0].needs == "弹匣插件 + 神秘芯片",
            "nameless active synergy preserves needs");
        Check(!special.synergies[1].active && special.synergies[1].name == "纯名协同" && special.synergies[1].needs == "",
            "needs-less synergy preserves name");
        Check(special.summaryText == "" && special.fullEntryText == "仅包含完整图鉴描述。", "full-entry-only parsed cleanly");

        // 4. CleanDropInfoText contract (extracted from EtgMultiplayerDropInfoPanel.cs by test_dropinfo_layout.ps1)
        Check(CleanDropInfoTextCheck.Run("普通文本") == "普通文本", "CleanDropInfoText plain text");
        Check(CleanDropInfoTextCheck.Run("[sprite \"ammo\"]  多  个   空格\n折行转空格\n\n第二段   文字\r\n\r\n第三段\n") == "多 个 空格 折行转空格\n第二段 文字\n第三段",
            "CleanDropInfoText strips tags, collapses single newlines/spaces, and preserves paragraph breaks");
        Check(CleanDropInfoTextCheck.Run("舰对舰作战。完整图鉴") == "舰对舰作战。完整图鉴", "CleanDropInfoText single line untouched");

        Console.WriteLine("DROP-INFO-LAYOUT checks=" + checks + " failures=0");
    }
}
