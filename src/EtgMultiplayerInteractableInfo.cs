using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class InteractableInfoEntry
        {
            public string key;
            public string title;
            public string category;
            public string summary;
        }

        private static readonly InteractableInfoEntry[] KnownInteractableInfos = new InteractableInfoEntry[]
        {
            new InteractableInfoEntry { key = "evilmuncher", title = "邪恶吞枪怪", category = "NPC", summary = "喂食多把枪械后吐出高品质枪械（每位玩家独立计算，首次解锁需累计喂食 10 把）。" },
            new InteractableInfoEntry { key = "muncher", title = "吞枪怪", category = "NPC", summary = "喂食 2 把枪械后吐出 1 把新枪械，新枪品质与所喂枪械品质相关。" },
            new InteractableInfoEntry { key = "blacksmith", title = "铁匠", category = "NPC", summary = "售卖锻造层商品；集齐四件「过去的子弹」材料后可在此免费锻造「抹杀过去的子弹」。" },
            new InteractableInfoEntry { key = "shopkeep", title = "贝洛（商店老板）", category = "NPC", summary = "出售心、护甲、钥匙、空响弹与武器/道具。在店内开火会惹怒老板并涨价或关店。" },
            new InteractableInfoEntry { key = "cursula", title = "诅咒女巫（Cursula）", category = "NPC", summary = "低价出售诅咒系强力武器与道具，但购买每件商品都会增加 2.5 点诅咒值。" },
            new InteractableInfoEntry { key = "flynt", title = "钥匙商人（Flynt）", category = "NPC", summary = "用钥匙而非子弹壳交易，出售宝箱与钥匙相关稀有道具。" },
            new InteractableInfoEntry { key = "goopton", title = "史莱姆商人（Goopton）", category = "NPC", summary = "出售毒液、火焰、冰冻等元素与液体主题武器和道具。" },
            new InteractableInfoEntry { key = "trorc", title = "军火商（Trorc）", category = "NPC", summary = "出售现代枪械、火箭筒与军事主题装备。" },
            new InteractableInfoEntry { key = "oldred", title = "老红（Old Red）", category = "NPC", summary = "出售空响弹与空响弹强化类道具。" },
            new InteractableInfoEntry { key = "vampire", title = "吸血鬼", category = "NPC", summary = "消耗半颗红心换取子弹壳，可多次交易。" },
            new InteractableInfoEntry { key = "sellcreep", title = "回收怪（地下商人）", category = "NPC", summary = "把武器或道具扔进格栅可换取子弹壳；第 4 层喂满 1 把精通弹 + 2 件道具可开启隐藏层。" },
            new InteractableInfoEntry { key = "synergrace", title = "协同女神（Synergrace）", category = "NPC", summary = "花费子弹壳召唤一个协同宝箱，极高概率开出与你现有装备触发协同的道具。" },
            new InteractableInfoEntry { key = "winchester", title = "温彻斯特（射击小游戏）", category = "NPC", summary = "付费参加靶场挑战，击中全部 4 个靶子可获得黑/红品质奖励宝箱。" },
            new InteractableInfoEntry { key = "gunslingking", title = "枪斗之王", category = "NPC", summary = "接受特殊挑战（如无伤、不翻滚、指定武器清房），完成后领取武器或道具奖励。" },
            new InteractableInfoEntry { key = "patches", title = "补丁与门迪（医生）", category = "NPC", summary = "对话可免费恢复全部红心生命值（每局遇到一次）。" },
            new InteractableInfoEntry { key = "witch", title = "女巫坩埚", category = "NPC", summary = "将手持枪械投入锅中，随机炼出一把同品质或更高品质的新枪（附带少许诅咒）。" },
            new InteractableInfoEntry { key = "albern", title = "阿尔伯恩兄弟", category = "NPC", summary = "回答他的问题后可免费开启身旁的真相宝箱。" },
            new InteractableInfoEntry { key = "lostadventurer", title = "迷路冒险家", category = "NPC", summary = "探索完本层除隐藏房外的全部房间后与他对话，可领取一份装备奖励。" },
            new InteractableInfoEntry { key = "bowler", title = "彩虹模式 NPC（Bowler）", category = "NPC", summary = "在裂隙开启或关闭彩虹模式（每层开局给一个彩虹箱，其余箱子不可开）。" },
            new InteractableInfoEntry { key = "daisuke", title = "大辅（挑战模式）", category = "NPC", summary = "在裂隙开启或关闭挑战模式，为每个战斗房间附带随机词缀。" },
            new InteractableInfoEntry { key = "tonic", title = "高速刺猬（Tonic）", category = "NPC", summary = "在裂隙开启或关闭加速模式（Turbo Mode），大幅提升整体移动与战斗节奏。" },
            new InteractableInfoEntry { key = "sorceress", title = "女巫（祝福模式）", category = "NPC", summary = "在裂隙开启祝福模式：手持枪械会随输出随机切换为地牢中的任意枪械。" },
            new InteractableInfoEntry { key = "heartdispenser", title = "存心机（心形分配器）", category = "设施", summary = "满血时地面红心可按交互键存进这里，受伤后随时回来取出回血（联机全队同步）。" },
            new InteractableInfoEntry { key = "shrine_hero", title = "英雄祭坛", category = "祭坛", summary = "祈祷将诅咒值直接提升至 9 点（仅击杀过该角色过去后可用）。" },
            new InteractableInfoEntry { key = "shrine_ammo", title = "弹药祭坛", category = "祭坛", summary = "回复全部枪械弹药，但会增加诅咒值。" },
            new InteractableInfoEntry { key = "shrine_angel", title = "天使祭坛", category = "祭坛", summary = "献祭 1 格心之容器，换取永久伤害大幅提升并增加诅咒。" },
            new InteractableInfoEntry { key = "shrine_blood", title = "鲜血祭坛", category = "祭坛", summary = "献祭 1 颗红心，获得周期性吸取周围敌人生命值的光环效果。" },
            new InteractableInfoEntry { key = "shrine_cleanse", title = "净化祭坛", category = "祭坛", summary = "花费子弹壳彻底清除当前所有诅咒值。" },
            new InteractableInfoEntry { key = "shrine_companion", title = "同伴祭坛", category = "祭坛", summary = "花费子弹壳随机获得 1 名随从伙伴。" },
            new InteractableInfoEntry { key = "shrine_dice", title = "骰子祭坛", category = "祭坛", summary = "同时触发一个随机正面效果和一个随机负面效果（高风险高回报）。" },
            new InteractableInfoEntry { key = "shrine_glass", title = "玻璃祭坛", category = "祭坛", summary = "免费获得 2 个环绕护身的玻璃石。" },
            new InteractableInfoEntry { key = "shrine_peace", title = "和平祭坛", category = "祭坛", summary = "献祭当前手持的枪械，立刻恢复 1 颗红心。" },
            new InteractableInfoEntry { key = "shrine_yv", title = "Y.V. 祭坛", category = "祭坛", summary = "花费子弹壳祈祷，获得射击时有概率额外连发 2~4 发的祝福（可叠加）。" },
            new InteractableInfoEntry { key = "shrine_junk", title = "垃圾祭坛", category = "祭坛", summary = "献祭 1 块垃圾，换取 1 点护甲。" },
            new InteractableInfoEntry { key = "shrine_blank", title = "空响弹祭坛", category = "祭坛", summary = "在祭坛附近使用空响弹，有概率直接召唤一个奖励宝箱。" }
        };

        private int interactableInfoLastId;
        private string interactableInfoTitle = "";
        private string interactableInfoCategory = "";
        private string interactableInfoSummary = "";
        private float interactableInfoScanAt;
        private const float InteractableInfoRadius = 2.8f;

        private bool DrawInteractableInfoPanel(float scale)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || player.CurrentRoom == null || player.IsGhost) return false;

            float now = Time.unscaledTime;
            if (now >= interactableInfoScanAt)
            {
                interactableInfoScanAt = now + 0.1f;
                RefreshNearestInteractableInfo(player);
            }
            if (string.IsNullOrEmpty(interactableInfoTitle)) return false;

            float pad = DropInfoPanelPad * scale;
            float unit = Mathf.Max(1f, Mathf.Round(scale));
            Vector2 origin = HudOrigin();
            float x = origin.x + pad;
            float top = origin.y + DropInfoPanelTopOffset * scale;
            float teamBottom = TeamVitalsBottom();
            if (teamBottom > 0f) top = origin.y + teamBottom + DropInfoPanelGap * scale;
            float width = Mathf.Min(DropInfoPanelMaxWidth * scale, Mathf.Max(0f, Screen.width - x - pad));
            if (width < 180f * scale) return false;

            float textWidth = Mathf.Max(40f, width - pad * 2f);
            float titleH = DropInfoLineHeight(dropInfoNameStyle);
            float badgeW = !string.IsNullOrEmpty(interactableInfoCategory)
                ? MeasureDropInfoWidth(dropInfoBadgeStyle, interactableInfoCategory) + 12f * scale : 0f;
            float summaryH = DropInfoTextHeight(dropInfoSummaryStyle, interactableInfoSummary, textWidth);
            float headerH = pad + titleH + 6f * scale;
            float totalH = headerH + 6f * scale + summaryH + pad;

            Rect panel = new Rect(x, top, width, totalH);
            UiTheme.Panel(panel, UiTheme.WithAlpha(UiTheme.Surface, 0.94f), UiTheme.Border, unit);
            UiTheme.Fill(new Rect(panel.x + unit, panel.y + unit, panel.width - unit * 2f, headerH - unit),
                UiTheme.WithAlpha(UiTheme.Band, 0.96f));
            UiTheme.Fill(new Rect(panel.x + unit, panel.y + headerH, panel.width - unit * 2f, unit),
                UiTheme.WithAlpha(UiTheme.Brass, 0.72f));

            UiSkin.ShadowLabel(new Rect(panel.x + pad, panel.y + pad * 0.85f,
                Mathf.Max(40f, textWidth - badgeW - 6f * scale), titleH),
                interactableInfoTitle, dropInfoNameStyle);
            if (badgeW > 0f)
            {
                Rect chip = new Rect(panel.xMax - pad - badgeW, panel.y + pad * 0.85f,
                    badgeW, DropInfoLineHeight(dropInfoBadgeStyle) + 2f * scale);
                UiTheme.Fill(chip, UiTheme.WithAlpha(UiTheme.Brass, 0.25f));
                UiSkin.ShadowLabel(new Rect(chip.x + 6f * scale, chip.y + 1f * scale, badgeW - 12f * scale, chip.height),
                    interactableInfoCategory, dropInfoBadgeStyle);
            }
            UiSkin.ShadowLabel(new Rect(panel.x + pad, panel.y + headerH + 6f * scale, textWidth, summaryH),
                interactableInfoSummary, dropInfoSummaryStyle);
            RecordDropInfoRect(Mathf.RoundToInt(panel.x), Mathf.RoundToInt(panel.y),
                Mathf.RoundToInt(panel.width), Mathf.RoundToInt(panel.height), scale);
            return true;
        }

        private void RefreshNearestInteractableInfo(PlayerController player)
        {
            IPlayerInteractable target = null;
            float bestDist = InteractableInfoRadius;
            try
            {
                RoomHandler room = player.CurrentRoom;
                if (room != null)
                {
                    System.Collections.ObjectModel.ReadOnlyCollection<IPlayerInteractable> list = room.GetRoomInteractables();
                    if (list != null)
                    {
                        Vector2 pos = player.CenterPosition;
                        for (int i = 0; i < list.Count; i++)
                        {
                            IPlayerInteractable item = list[i];
                            if (item == null || item is PickupObject || item is ShopItemController
                                || item is RewardPedestal || item is FlippableCover
                                || item is KickableObject || item is DungeonDoorController
                                || item is DungeonDoorSubsidiaryBlocker) continue;
                            MonoBehaviour mb = item as MonoBehaviour;
                            if (mb == null || mb.gameObject == null || !mb.gameObject.activeInHierarchy) continue;
                            float d = item.GetDistanceToPoint(pos);
                            if (d < bestDist)
                            {
                                bestDist = d;
                                target = item;
                            }
                        }
                    }
                }
            }
            catch (Exception) { target = null; }

            MonoBehaviour targetMb = target as MonoBehaviour;
            if (targetMb == null)
            {
                interactableInfoLastId = 0;
                interactableInfoTitle = "";
                interactableInfoCategory = "";
                interactableInfoSummary = "";
                return;
            }
            int id = targetMb.GetInstanceID();
            if (id == interactableInfoLastId && !string.IsNullOrEmpty(interactableInfoTitle)) return;
            interactableInfoLastId = id;
            ResolveInteractableInfo(targetMb, out interactableInfoTitle, out interactableInfoCategory, out interactableInfoSummary);
        }

        private static void ResolveInteractableInfo(MonoBehaviour mb, out string title, out string category, out string summary)
        {
            title = "";
            category = "";
            summary = "";
            if (mb == null || mb.gameObject == null) return;

            string rawName = mb.gameObject.name ?? "";
            string lower = rawName.ToLowerInvariant();
            if (mb is HeartDispenser || mb.GetComponent<HeartDispenser>() != null)
            {
                FillKnownInteractable("heartdispenser", out title, out category, out summary);
                return;
            }
            GunberMuncherController muncher = mb.GetComponent<GunberMuncherController>();
            if (muncher != null)
            {
                FillKnownInteractable(muncher.RequiredNumberOfGuns > 2 ? "evilmuncher" : "muncher",
                    out title, out category, out summary);
                return;
            }
            if (mb.GetComponent<WitchCauldronController>() != null)
            {
                FillKnownInteractable("witch", out title, out category, out summary);
                return;
            }
            if (mb.GetComponent<SellCellController>() != null)
            {
                FillKnownInteractable("sellcreep", out title, out category, out summary);
                return;
            }
            Chest chest = mb as Chest;
            if (chest != null)
            {
                if (chest.IsOpen || chest.IsBroken) return;
                title = chest.IsLocked ? "上锁的宝箱" : "宝箱";
                category = "宝箱";
                summary = chest.IsLocked
                    ? "需要消耗 1 把钥匙开启；也可破坏宝箱获取垃圾/低保掉落（注意辨别宝箱怪）。"
                    : "已解锁，直接交互即可开启获取装备或武器。";
                return;
            }
            for (int i = 0; i < KnownInteractableInfos.Length; i++)
            {
                if (lower.Contains(KnownInteractableInfos[i].key))
                {
                    title = KnownInteractableInfos[i].title;
                    category = KnownInteractableInfos[i].category;
                    summary = KnownInteractableInfos[i].summary;
                    return;
                }
            }
            if (mb is AdvancedShrineController || mb is ShrineController)
            {
                title = CleanInteractableName(rawName, "神秘祭坛");
                category = "祭坛";
                summary = "交互可向祭坛祈祷，触发对应的增益、献祭或诅咒效果。";
                return;
            }
            if (mb is TalkDoerLite)
            {
                title = CleanInteractableName(rawName, "地牢 NPC");
                category = "NPC";
                summary = "靠近按交互键与其对话，可触发交易、任务或特殊事件。";
            }
        }

        private static void FillKnownInteractable(string key, out string title, out string category, out string summary)
        {
            for (int i = 0; i < KnownInteractableInfos.Length; i++)
            {
                if (KnownInteractableInfos[i].key == key)
                {
                    title = KnownInteractableInfos[i].title;
                    category = KnownInteractableInfos[i].category;
                    summary = KnownInteractableInfos[i].summary;
                    return;
                }
            }
            title = "";
            category = "";
            summary = "";
        }

        private static string CleanInteractableName(string raw, string fallback)
        {
            if (string.IsNullOrEmpty(raw)) return fallback;
            string s = raw.Replace("(Clone)", "").Replace("NPC_", "").Replace("Shrine_", "").Replace("_", " ").Trim();
            return s.Length > 0 ? s : fallback;
        }
    }
}
