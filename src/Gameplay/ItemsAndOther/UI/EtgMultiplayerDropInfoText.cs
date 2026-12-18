using System;

namespace EtgMultiplayer
{
    // Bilingual copy only. The plugin retains the per-instance hot-reload state
    // and the original private JSON document; these arrays are made only when
    // the corresponding built-in document is first requested.
    internal static class DropInfoText
    {
        internal static string Title(bool english)
        {
            return english ? "Drop" : "掉落物";
        }

        internal static string QualityLabel(bool english)
        {
            return english ? "Tier" : "品质";
        }

        internal static string StyleLabel(bool english)
        {
            return english ? "Style" : "风格";
        }

        internal static string StyleSeparator()
        {
            return " · ";
        }

        internal static string CycleHint(bool english)
        {
            return english ? "{0} Cycle · Auto" : "{0} 切换 · 循环回自动";
        }

        internal static string Ellipsis()
        {
            return "…";
        }

        internal static string[] QualityKeys()
        {
            return new string[]
            {
                "EXCLUDED", "SPECIAL", "COMMON", "D", "C", "B", "A", "S",
            };
        }

        internal static string[] QualityTexts(bool english)
        {
            if (english) return new string[]
            {
                "Excluded", "Special", "Common", "D", "C", "B", "A", "S",
            };
            return new string[]
            {
                "不列入掉落", "特殊", "普通", "D级", "C级", "B级", "A级", "S级",
            };
        }

        internal static string[] StyleKeys()
        {
            return new string[]
            {
                "Automatic", "Beam", "Burst", "Charged", "SemiAutomatic",
            };
        }

        internal static string[] StyleTexts(bool english)
        {
            if (english) return new string[]
            {
                "Automatic", "Beam", "Burst", "Charged", "Semi-Auto",
            };
            return new string[]
            {
                "全自动的", "光束", "点射", "蓄力", "半自动的",
            };
        }

        internal static string OwnerPendingShare(bool english)
        {
            return english ? "Sharing" : "共享中";
        }

        internal static string OwnerMineShared(bool english)
        {
            return english ? "{0} Share" : "{0} 共享";
        }

        internal static string OwnerSharedAnyone(bool english)
        {
            return english ? "Shared · Anyone can pick up" : "已共享 · 任何人都能捡";
        }

        internal static string OwnerTeammate(bool english)
        {
            return english ? "Teammate's Drop" : "队友掉落物";
        }

        internal static string OwnerMine(bool english)
        {
            return english ? "My Drop" : "我的掉落物";
        }

        internal static string[] Labels(bool english)
        {
            if (english) return new string[]
            {
                "Type", "Gun", "Active", "Passive", "Pickup", "Summary", "Ammonomicon", "Estimated", "Damage",
                "Explosion", "/s", "Magazine", "Max Ammo", "Reload", "Fire Rate", "Burst", "Burst Delay", "Charge",
                "Shot Speed", "Range", "Knockback", "Spread", "Module", "Infinite", "Price", "Sell", "Unsellable",
                "Uses", "Room Cooldown", "Time Cooldown", "Damage Cooldown", "Scroll / Drag for Full Entry",
                "Overview", "Synergy", "Any", "More Synergies", "Active",
            };
            return new string[]
            {
                "类型", "枪械", "主动", "被动", "拾取物", "简介", "图鉴", "基础估算", "伤害",
                "爆炸", "/秒", "弹匣", "弹药上限", "换弹", "射速间隔", "连射", "弹间隔", "蓄力",
                "弹速", "射程", "击退", "散布", "射击模块", "无限", "买价", "售价", "不可出售",
                "使用次数", "房间冷却", "时间冷却", "所需伤害", "滚轮 / 拖动查看完整图鉴",
                "摘要", "协同", "任选", "更多协同", "已激活",
            };
        }

        internal static string[] ClassKeys()
        {
            return new string[]
            {
                "NONE", "PISTOL", "SHOTGUN", "FULLAUTO", "RIFLE", "BEAM", "POISON", "FIRE",
                "ICE", "CHARM", "EXPLOSIVE", "SILLY", "SHITTY", "CHARGE",
            };
        }

        internal static string[] ClassTexts(bool english)
        {
            if (english) return new string[]
            {
                "Class Other", "Class Pistol", "Class Shotgun", "Class Full-Auto", "Class Rifle", "Class Beam", "Class Poison",
                "Class Fire", "Class Ice", "Class Charm", "Class Explosive", "Class Silly", "Class Shitty", "Class Charge",
            };
            return new string[]
            {
                "类别 其他", "类别 手枪", "类别 霰弹", "类别 全自动", "类别 步枪", "类别 光束", "类别 毒",
                "类别 火", "类别 冰", "类别 魅惑", "类别 爆炸", "类别 特殊", "类别 特殊", "类别 蓄力",
            };
        }

        internal static string[] CurrencyKeys()
        {
            return new string[] { "COINS", "META_CURRENCY", "KEYS", "BLANKS" };
        }

        internal static string[] CurrencyTexts(bool english)
        {
            if (english) return new string[] { "Shells", "Hegemony Credits", "Keys", "Blanks" };
            return new string[] { "金币", "霸权币", "钥匙", "空响弹" };
        }

        internal static string Label(string[] labels, int index, string[] defaults)
        {
            string text = labels != null && index < labels.Length ? labels[index] : "";
            return TextOr(text, defaults[index]);
        }

        internal static string TextOr(string custom, string fallback)
        {
            return string.IsNullOrEmpty(custom) ? fallback : custom;
        }

        internal static string HideHint(bool english, string key)
        {
            return english ? "[" + key + "] Hide Info" : "[" + key + "] 隐藏图鉴";
        }

        internal static string ToggleNotice(bool english, bool enabled, string key)
        {
            if (enabled) return english ? "Left Info Panel: ON (" + key + ")" : "左侧图鉴：已开启（按 " + key + " 隐藏）";
            return english ? "Left Info Panel: OFF (Press " + key + " to show)" : "左侧图鉴：已关闭（按 " + key + " 重新开启）";
        }
    }
}
