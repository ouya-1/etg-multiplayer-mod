using System;
using System.Collections.Generic;
using System.Text;

// 左侧图鉴卡片的结构化视觉模型与纯解析器（零 Unity 渲染依赖，C# 5 可独立离线单测）。
// 从现有 `DropInfoRow` 字符串（type/stats/synergy/description/note/itemNote）解析出徽章、
// 一句话简介、主/次属性双栏项、按激活置顶的协同列表与完整图鉴，不改动 `DropInfoRow` 字段与
// `BuildDropInfoRow` / `test_dropinfo_details.ps1` 的任何契约。
namespace EtgMultiplayer
{
    internal enum DropInfoBadgeTone
    {
        Quality,
        Neutral,
        Accent,
        Muted,
        Gold
    }

    internal enum DropInfoStatTone
    {
        Normal,
        Emphasis,
        Gold,
        Muted
    }

    internal sealed class DropInfoBadge
    {
        public string text = "";
        public DropInfoBadgeTone tone;
    }

    internal sealed class DropInfoStatItem
    {
        public string label = "";
        public string value = "";
        public DropInfoStatTone tone;
    }

    internal sealed class DropInfoSynergyItem
    {
        public string name = "";
        public string needs = "";
        public bool active;
        public string teammateBadge = "";

        public bool IsTeammateExchange
        {
            get { return !active && !string.IsNullOrEmpty(teammateBadge); }
        }
    }

    internal sealed class DropInfoVisualLabels
    {
        public string typeLabel = "类型";
        public string qualityLabel = "品质";
        public string summaryLabel = "简介";
        public string gunSummaryLabel = "摘要";
        public string descriptionLabel = "图鉴";
        public string estimatedLabel = "基础估算";
        public string damageLabel = "伤害";
        public string magazineLabel = "弹匣";
        public string reserveAmmoLabel = "弹药上限";
        public string reloadLabel = "换弹";
        public string fireIntervalLabel = "射速间隔";
        public string burstLabel = "连射";
        public string burstIntervalLabel = "弹间隔";
        public string chargeLabel = "蓄力";
        public string projectileSpeedLabel = "弹速";
        public string rangeLabel = "射程";
        public string knockbackLabel = "击退";
        public string spreadLabel = "散布";
        public string modulesLabel = "射击模块";
        public string priceLabel = "买价";
        public string saleLabel = "售价";
        public string unsellableLabel = "不可出售";
        public string usesLabel = "使用次数";
        public string roomCooldownLabel = "房间冷却";
        public string timeCooldownLabel = "时间冷却";
        public string damageCooldownLabel = "所需伤害";
        public string synergyLabel = "协同";
        public string synergyMoreLabel = "更多协同";
        public string synergyActiveLabel = "已激活";
    }

    internal sealed class DropInfoVisualModel
    {
        public List<DropInfoBadge> badges = new List<DropInfoBadge>();
        public string summaryTitle = "";
        public string summaryText = "";
        public bool hasEstimatedDps;
        public List<DropInfoStatItem> primaryStats = new List<DropInfoStatItem>();
        public List<DropInfoStatItem> secondaryStats = new List<DropInfoStatItem>();
        public List<DropInfoSynergyItem> synergies = new List<DropInfoSynergyItem>();
        public string synergyMoreText = "";
        public string fullEntryTitle = "";
        public string fullEntryText = "";
        public string ownerNote = "";
        public string itemNote = "";

        public bool HasStats
        {
            get { return primaryStats.Count > 0 || secondaryStats.Count > 0; }
        }

        public bool HasSynergies
        {
            get { return synergies.Count > 0 || !string.IsNullOrEmpty(synergyMoreText); }
        }
    }

    internal static class DropInfoVisualParser
    {
        private const string BuiltinQualityLabel = "品质";
        private const string BuiltinClassPrefix = "类别 ";

        internal static DropInfoVisualModel Parse(string quality, string type, string stats, string synergy,
            string description, string note, string itemNote, DropInfoVisualLabels labels)
        {
            DropInfoVisualLabels safeLabels = labels ?? new DropInfoVisualLabels();
            DropInfoVisualModel model = new DropInfoVisualModel();
            ParseBadges(model, quality, type, safeLabels);
            ParseStats(model, stats, safeLabels);
            ParseSynergies(model, synergy, safeLabels);
            ParseDescription(model, description, safeLabels);
            model.ownerNote = SafeTrim(note);
            model.itemNote = SafeTrim(itemNote);
            return model;
        }

        private static void ParseBadges(DropInfoVisualModel model, string quality, string type,
            DropInfoVisualLabels labels)
        {
            string cleanQuality = SafeTrim(quality);
            if (cleanQuality.Length > 0)
            {
                string customQualityPrefix = SafeTrim(labels.qualityLabel);
                string badgeText = customQualityPrefix.Length > 0 && customQualityPrefix != BuiltinQualityLabel
                    ? customQualityPrefix + " " + cleanQuality
                    : cleanQuality;
                AddBadge(model, badgeText, DropInfoBadgeTone.Quality);
            }
            string rawType = SafeTrim(type);
            if (rawType.Length == 0) return;
            string strippedType = StripLeadingLabel(rawType, labels.typeLabel);
            string[] parts = strippedType.Split(new string[] { " | " }, StringSplitOptions.None);
            for (int i = 0; i < parts.Length; i++)
            {
                string part = SafeTrim(parts[i]);
                if (part.Length == 0) continue;
                AddBadge(model, part, i == 0 ? DropInfoBadgeTone.Neutral : DropInfoBadgeTone.Accent);
            }
        }

        private static void ParseStats(DropInfoVisualModel model, string stats, DropInfoVisualLabels labels)
        {
            if (string.IsNullOrEmpty(stats)) return;
            string[] lines = stats.Split('\n');
            for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
            {
                string line = SafeTrim(lines[lineIndex]);
                if (line.Length == 0) continue;
                string[] tokens = line.Split(new string[] { " | " }, StringSplitOptions.None);
                for (int tokenIndex = 0; tokenIndex < tokens.Length; tokenIndex++)
                {
                    string token = SafeTrim(tokens[tokenIndex]);
                    if (token.Length == 0) continue;
                    ParseStatToken(model, token, lineIndex, tokenIndex, labels);
                }
            }
        }

        private static void ParseStatToken(DropInfoVisualModel model, string token, int lineIndex, int tokenIndex,
            DropInfoVisualLabels labels)
        {
            if (token.StartsWith(BuiltinClassPrefix, StringComparison.Ordinal))
            {
                string gunClass = SafeTrim(token.Substring(BuiltinClassPrefix.Length));
                if (gunClass.Length > 0) AddBadge(model, gunClass, DropInfoBadgeTone.Muted);
                return;
            }
            string value;
            if (MatchLabel(token, "DPS", out value))
            {
                string cleanEst = SafeTrim(labels.estimatedLabel);
                if (cleanEst.Length > 0)
                {
                    string suffix = " (" + cleanEst + ")";
                    if (value.EndsWith(suffix, StringComparison.Ordinal))
                    {
                        value = SafeTrim(value.Substring(0, value.Length - suffix.Length));
                        model.hasEstimatedDps = true;
                    }
                }
                model.primaryStats.Add(new DropInfoStatItem
                {
                    label = "DPS",
                    value = value,
                    tone = DropInfoStatTone.Gold
                });
                return;
            }
            if (MatchLabel(token, labels.priceLabel, out value))
            {
                // 商店价格带货币单位（如 `45 金币`）：提升到顶部金色徽章，避免和地面 `买价 65` 混在列表里。
                if (value.IndexOf(' ') >= 0)
                    AddBadge(model, SafeTrim(labels.priceLabel) + " " + value, DropInfoBadgeTone.Gold);
                else
                    model.primaryStats.Add(new DropInfoStatItem
                    {
                        label = SafeTrim(labels.priceLabel),
                        value = value,
                        tone = DropInfoStatTone.Gold
                    });
                return;
            }
            if (!string.IsNullOrEmpty(labels.unsellableLabel) && token == SafeTrim(labels.unsellableLabel))
            {
                model.primaryStats.Add(new DropInfoStatItem
                {
                    label = SafeTrim(labels.saleLabel),
                    value = token,
                    tone = DropInfoStatTone.Muted
                });
                return;
            }
            if (MatchLabel(token, labels.damageLabel, out value))
            {
                model.primaryStats.Add(new DropInfoStatItem
                {
                    label = SafeTrim(labels.damageLabel),
                    value = value,
                    tone = DropInfoStatTone.Emphasis
                });
                return;
            }
            if (TryAddKnownStat(model.primaryStats, token, labels.magazineLabel, DropInfoStatTone.Normal)
                || TryAddKnownStat(model.primaryStats, token, labels.reserveAmmoLabel, DropInfoStatTone.Normal)
                || TryAddKnownStat(model.primaryStats, token, labels.reloadLabel, DropInfoStatTone.Normal)
                || TryAddKnownStat(model.primaryStats, token, labels.usesLabel, DropInfoStatTone.Normal)
                || TryAddKnownStat(model.primaryStats, token, labels.roomCooldownLabel, DropInfoStatTone.Normal)
                || TryAddKnownStat(model.primaryStats, token, labels.timeCooldownLabel, DropInfoStatTone.Normal)
                || TryAddKnownStat(model.primaryStats, token, labels.damageCooldownLabel, DropInfoStatTone.Normal)
                || TryAddKnownStat(model.primaryStats, token, labels.saleLabel, DropInfoStatTone.Muted))
            {
                return;
            }
            if (TryAddKnownStat(model.secondaryStats, token, labels.fireIntervalLabel, DropInfoStatTone.Normal)
                || TryAddKnownStat(model.secondaryStats, token, labels.burstLabel, DropInfoStatTone.Normal)
                || TryAddKnownStat(model.secondaryStats, token, labels.burstIntervalLabel, DropInfoStatTone.Normal)
                || TryAddKnownStat(model.secondaryStats, token, labels.chargeLabel, DropInfoStatTone.Normal)
                || TryAddKnownStat(model.secondaryStats, token, labels.projectileSpeedLabel, DropInfoStatTone.Normal)
                || TryAddKnownStat(model.secondaryStats, token, labels.rangeLabel, DropInfoStatTone.Normal)
                || TryAddKnownStat(model.secondaryStats, token, labels.knockbackLabel, DropInfoStatTone.Normal)
                || TryAddKnownStat(model.secondaryStats, token, labels.spreadLabel, DropInfoStatTone.Normal)
                || TryAddKnownStat(model.secondaryStats, token, labels.modulesLabel, DropInfoStatTone.Normal))
            {
                return;
            }
            // 用户 JSON 把 classTexts 改写成无“类别 ”前缀时，首行首项无数字文本也提升为徽章。
            if (lineIndex == 0 && tokenIndex == 0 && !ContainsDigit(token))
            {
                AddBadge(model, token, DropInfoBadgeTone.Muted);
                return;
            }
            int space = token.IndexOf(' ');
            if (space > 0 && space + 1 < token.Length)
            {
                model.secondaryStats.Add(new DropInfoStatItem
                {
                    label = SafeTrim(token.Substring(0, space)),
                    value = SafeTrim(token.Substring(space + 1)),
                    tone = DropInfoStatTone.Normal
                });
            }
            else
            {
                model.secondaryStats.Add(new DropInfoStatItem
                {
                    label = token,
                    value = "",
                    tone = DropInfoStatTone.Muted
                });
            }
        }

        private static bool TryAddKnownStat(List<DropInfoStatItem> target, string token, string label,
            DropInfoStatTone tone)
        {
            string value;
            if (!MatchLabel(token, label, out value)) return false;
            target.Add(new DropInfoStatItem
            {
                label = SafeTrim(label),
                value = value,
                tone = tone
            });
            return true;
        }

        private static bool MatchLabel(string token, string label, out string value)
        {
            value = "";
            string cleanLabel = SafeTrim(label);
            if (cleanLabel.Length == 0 || token.Length <= cleanLabel.Length + 1) return false;
            if (!token.StartsWith(cleanLabel, StringComparison.Ordinal)) return false;
            if (token[cleanLabel.Length] != ' ') return false;
            value = SafeTrim(token.Substring(cleanLabel.Length + 1));
            return value.Length > 0;
        }

        private static void ParseSynergies(DropInfoVisualModel model, string synergy, DropInfoVisualLabels labels)
        {
            if (string.IsNullOrEmpty(synergy)) return;
            List<DropInfoSynergyItem> active = new List<DropInfoSynergyItem>();
            List<DropInfoSynergyItem> inactive = new List<DropInfoSynergyItem>();
            string moreLabel = SafeTrim(labels.synergyMoreLabel);
            string activeLabel = SafeTrim(labels.synergyActiveLabel);
            string[] lines = synergy.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = SafeTrim(lines[i]);
                if (line.Length == 0) continue;
                if (moreLabel.Length > 0 && (line == moreLabel
                    || line.StartsWith(moreLabel + " ", StringComparison.Ordinal)))
                {
                    model.synergyMoreText = line;
                    continue;
                }
                line = StripLeadingLabel(line, labels.synergyLabel);
                bool isActive = false;
                if (activeLabel.Length > 0)
                {
                    if (line == activeLabel)
                    {
                        isActive = true;
                        line = "";
                    }
                    else if (line.EndsWith(" " + activeLabel, StringComparison.Ordinal))
                    {
                        isActive = true;
                        line = SafeTrim(line.Substring(0, line.Length - activeLabel.Length - 1));
                    }
                }
                DropInfoSynergyItem item = new DropInfoSynergyItem();
                item.active = isActive;
                int openParen = line.IndexOf('(');
                if (openParen >= 0 && line.EndsWith(")", StringComparison.Ordinal))
                {
                    item.name = SafeTrim(line.Substring(0, openParen));
                    item.needs = SafeTrim(line.Substring(openParen + 1, line.Length - openParen - 2));
                }
                else
                {
                    item.name = line;
                }
                if (item.name.Length == 0 && item.needs.Length == 0 && !item.active) continue;
                if (item.active) active.Add(item);
                else inactive.Add(item);
            }
            for (int i = 0; i < active.Count; i++) model.synergies.Add(active[i]);
            for (int i = 0; i < inactive.Count; i++) model.synergies.Add(inactive[i]);
        }

        private static void ParseDescription(DropInfoVisualModel model, string description,
            DropInfoVisualLabels labels)
        {
            string raw = SafeTrim(description);
            if (raw.Length == 0) return;
            string descLabel = SafeTrim(labels.descriptionLabel);
            string summaryBlock = "";
            string detailBlock = "";
            if (descLabel.Length > 0)
            {
                string separator = "\n\n" + descLabel + " ";
                int split = raw.IndexOf(separator, StringComparison.Ordinal);
                if (split >= 0)
                {
                    summaryBlock = SafeTrim(raw.Substring(0, split));
                    detailBlock = SafeTrim(raw.Substring(split + separator.Length));
                    model.fullEntryTitle = descLabel;
                    model.fullEntryText = detailBlock;
                }
            }
            if (summaryBlock.Length > 0)
            {
                AssignSummary(model, summaryBlock, labels);
                return;
            }
            string body;
            if (MatchLabel(raw, labels.gunSummaryLabel, out body))
            {
                model.summaryTitle = SafeTrim(labels.gunSummaryLabel);
                model.summaryText = body;
                return;
            }
            if (MatchLabel(raw, labels.summaryLabel, out body))
            {
                model.summaryTitle = SafeTrim(labels.summaryLabel);
                model.summaryText = body;
                return;
            }
            if (MatchLabel(raw, labels.descriptionLabel, out body))
            {
                model.fullEntryTitle = descLabel;
                model.fullEntryText = body;
                return;
            }
            model.fullEntryTitle = descLabel;
            model.fullEntryText = raw;
        }

        private static void AssignSummary(DropInfoVisualModel model, string summaryBlock, DropInfoVisualLabels labels)
        {
            string body;
            if (MatchLabel(summaryBlock, labels.gunSummaryLabel, out body))
            {
                model.summaryTitle = SafeTrim(labels.gunSummaryLabel);
                model.summaryText = body;
                return;
            }
            if (MatchLabel(summaryBlock, labels.summaryLabel, out body))
            {
                model.summaryTitle = SafeTrim(labels.summaryLabel);
                model.summaryText = body;
                return;
            }
            model.summaryTitle = SafeTrim(labels.summaryLabel);
            model.summaryText = summaryBlock;
        }

        private static string StripLeadingLabel(string text, string label)
        {
            string cleanLabel = SafeTrim(label);
            if (cleanLabel.Length > 0 && text.StartsWith(cleanLabel + " ", StringComparison.Ordinal))
                return SafeTrim(text.Substring(cleanLabel.Length + 1));
            return text;
        }

        private static void AddBadge(DropInfoVisualModel model, string text, DropInfoBadgeTone tone)
        {
            if (string.IsNullOrEmpty(text)) return;
            model.badges.Add(new DropInfoBadge { text = text, tone = tone });
        }

        private static bool ContainsDigit(string text)
        {
            for (int i = 0; i < text.Length; i++)
                if (text[i] >= '0' && text[i] <= '9') return true;
            return false;
        }

        private static string SafeTrim(string value)
        {
            return string.IsNullOrEmpty(value) ? "" : value.Trim();
        }
    }
}
