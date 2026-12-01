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
            public string titleEn;
            public string category;
            public string categoryEn;
            public string summary;
            public string summaryEn;
        }

        private static readonly InteractableInfoEntry[] KnownInteractableInfos = new InteractableInfoEntry[]
        {
            new InteractableInfoEntry { key = "evilmuncher", title = "邪恶吞枪怪", titleEn = "Evil Muncher", category = "NPC", categoryEn = "NPC", summary = "喂食多把枪械后吐出高品质枪械（每位玩家独立计算，首次解锁需累计喂食 10 把）。", summaryEn = "Feed multiple guns to receive a high-tier gun (tracked per player; feeding 10 total first unlocks the reward)." },
            new InteractableInfoEntry { key = "muncher", title = "吞枪怪", titleEn = "Gun Muncher", category = "NPC", categoryEn = "NPC", summary = "喂食 2 把枪械后吐出 1 把新枪械，新枪品质与所喂枪械品质相关。", summaryEn = "Feed 2 guns to spit out 1 new gun whose quality scales with what you fed." },
            new InteractableInfoEntry { key = "blacksmith", title = "铁匠", titleEn = "Blacksmith", category = "NPC", categoryEn = "NPC", summary = "售卖锻造层商品；集齐四件「过去的子弹」材料后可在此免费锻造「抹杀过去的子弹」。", summaryEn = "Sells Forge goods and forges the Bullet That Can Kill The Past for free once all 4 parts are gathered." },
            new InteractableInfoEntry { key = "shopkeep", title = "贝洛（商店老板）", titleEn = "Bello (Shopkeeper)", category = "NPC", categoryEn = "NPC", summary = "出售心、护甲、钥匙、空响弹与武器/道具。在店内开火会惹怒老板并涨价或关店。", summaryEn = "Sells hearts, armor, keys, blanks, and gear. Firing inside angers him, raising prices or closing the shop." },
            new InteractableInfoEntry { key = "cursula", title = "诅咒女巫（Cursula）", titleEn = "Cursula", category = "NPC", categoryEn = "NPC", summary = "低价出售诅咒系强力武器与道具，但购买每件商品都会增加 2.5 点诅咒值。", summaryEn = "Sells strong cursed items at a steep discount, adding +2.5 Curse per purchase." },
            new InteractableInfoEntry { key = "flynt", title = "钥匙商人（Flynt）", titleEn = "Flynt", category = "NPC", categoryEn = "NPC", summary = "用钥匙而非子弹壳交易，出售宝箱与钥匙相关稀有道具。", summaryEn = "Trades in Keys instead of Shells, stocking chest and key-related gear." },
            new InteractableInfoEntry { key = "goopton", title = "史莱姆商人（Goopton）", titleEn = "Professor Goopton", category = "NPC", categoryEn = "NPC", summary = "出售毒液、火焰、冰冻等元素与液体主题武器和道具。", summaryEn = "Sells poison, fire, ice, goop, and status-themed guns and items." },
            new InteractableInfoEntry { key = "trorc", title = "军火商（Trorc）", titleEn = "Trorc", category = "NPC", categoryEn = "NPC", summary = "出售现代枪械、火箭筒与军事主题装备。", summaryEn = "Sells modern firearms, launchers, and military-themed gear." },
            new InteractableInfoEntry { key = "oldred", title = "老红（Old Red）", titleEn = "Old Red", category = "NPC", categoryEn = "NPC", summary = "出售空响弹与空响弹强化类道具。", summaryEn = "Sells Blanks and ammolet / Blank-synergy items." },
            new InteractableInfoEntry { key = "vampire", title = "吸血鬼", titleEn = "Vampire", category = "NPC", categoryEn = "NPC", summary = "消耗半颗红心换取子弹壳，可多次交易。", summaryEn = "Buys half a red heart in exchange for Shells; repeatable." },
            new InteractableInfoEntry { key = "sellcreep", title = "回收怪（地下商人）", titleEn = "Sell Creep", category = "NPC", categoryEn = "NPC", summary = "把武器或道具扔进格栅可换取子弹壳；第 4 层喂满 1 把精通弹 + 2 件道具可开启隐藏层。", summaryEn = "Drop guns or items onto the grate for Shells. In Chamber 4, feeding 1 Master Round + 2 pickups opens the secret floor." },
            new InteractableInfoEntry { key = "synergrace", title = "协同女神（Synergrace）", titleEn = "Synergrace", category = "NPC", categoryEn = "NPC", summary = "花费子弹壳召唤一个协同宝箱，极高概率开出与你现有装备触发协同的道具。", summaryEn = "Pay Shells to spawn a Synergy Chest likely to yield an item that synergizes with your loadout." },
            new InteractableInfoEntry { key = "winchester", title = "温彻斯特（射击小游戏）", titleEn = "Winchester", category = "NPC", categoryEn = "NPC", summary = "付费参加靶场挑战，击中全部 4 个靶子可获得黑/红品质奖励宝箱。", summaryEn = "Pay to play his target minigame; hit all 4 targets to earn a Red or Black chest." },
            new InteractableInfoEntry { key = "gunslingking", title = "枪斗之王", titleEn = "Gunsling King", category = "NPC", categoryEn = "NPC", summary = "接受特殊挑战（如无伤、不翻滚、指定武器清房），完成后领取武器或道具奖励。", summaryEn = "Offers room challenges (no damage, no dodge roll, specific weapon) for a gear reward." },
            new InteractableInfoEntry { key = "patches", title = "补丁与门迪（医生）", titleEn = "Patches & Mendy", category = "NPC", categoryEn = "NPC", summary = "对话可免费恢复全部红心生命值（每局遇到一次）。", summaryEn = "Talk to fully restore your red hearts for free (once per encounter)." },
            new InteractableInfoEntry { key = "witch", title = "女巫坩埚", titleEn = "Witches' Cauldron", category = "NPC", categoryEn = "NPC", summary = "将手持枪械投入锅中，随机炼出一把同品质或更高品质的新枪（附带少许诅咒）。", summaryEn = "Toss your held gun in to transmute a random gun of equal or higher tier (adds +2 Curse)." },
            new InteractableInfoEntry { key = "albern", title = "阿尔伯恩兄弟", titleEn = "Brother Albern", category = "NPC", categoryEn = "NPC", summary = "回答他的问题后可免费开启身旁的真相宝箱。", summaryEn = "Answer his question to unlock his Lies/Truth Chest beside him." },
            new InteractableInfoEntry { key = "lostadventurer", title = "迷路冒险家", titleEn = "Lost Adventurer", category = "NPC", categoryEn = "NPC", summary = "探索完本层除隐藏房外的全部房间后与他对话，可领取一份装备奖励。", summaryEn = "Talk after mapping every non-secret room on the floor to claim a free item reward." },
            new InteractableInfoEntry { key = "frifle", title = "弗里弗与灰毛瑟（狩猎任务）", titleEn = "Frifle & Mauser", category = "NPC", categoryEn = "NPC", summary = "在裂隙接取悬赏狩猎任务，击杀指定数量的特定怪物后回来汇报可解锁强力武器/道具。", summaryEn = "In the Breach, accept hunting quests to unlock strong gear by defeating target enemies." },
            new InteractableInfoEntry { key = "mauser", title = "弗里弗与灰毛瑟（狩猎任务）", titleEn = "Frifle & Mauser", category = "NPC", categoryEn = "NPC", summary = "在裂隙接取悬赏狩猎任务，击杀指定数量的特定怪物后回来汇报可解锁强力武器/道具。", summaryEn = "In the Breach, accept hunting quests to unlock strong gear by defeating target enemies." },
            new InteractableInfoEntry { key = "cadence", title = "凯登丝与奥克斯（商店升级）", titleEn = "Cadence & Ox", category = "NPC", categoryEn = "NPC", summary = "在裂隙使用霸权币购买新武器/道具并加入地牢掉落池。", summaryEn = "In the Breach, spend Hegemony Credits to unlock new items in the Gungeon drop pool." },
            new InteractableInfoEntry { key = "ox", title = "凯登丝与奥克斯（商店升级）", titleEn = "Cadence & Ox", category = "NPC", categoryEn = "NPC", summary = "在裂隙使用霸权币购买新武器/道具并加入地牢掉落池。", summaryEn = "In the Breach, spend Hegemony Credits to unlock new items in the Gungeon drop pool." },
            new InteractableInfoEntry { key = "ledgegoblin", title = "崖边哥布林", titleEn = "Ledge Goblin", category = "NPC", categoryEn = "NPC", summary = "在地牢中被踢下深渊 3 次后回到裂隙，可在裂隙与其对话解锁道具并领取霸权币。", summaryEn = "Kick her helmet into the pit 3 times across runs to unlock items and Hegemony Credits in the Breach." },
            new InteractableInfoEntry { key = "monstermanuel", title = "怪物曼努埃尔（教学NPC）", titleEn = "Ser Manuel", category = "NPC", categoryEn = "NPC", summary = "教程关卡的指引者，可重复挑战基础地牢教学并击败布洛克纳。", summaryEn = "Tutorial guide in the Halls of Knowledge where you can replay training and face Blockner." },
            new InteractableInfoEntry { key = "manservantes", title = "仆从（Manservantes）", titleEn = "Manservantes", category = "NPC", categoryEn = "NPC", summary = "枪斗之王的随从，协助说明当前房间的特殊挑战规则。", summaryEn = "The Gunsling King's attendant explaining the current wager's rules." },
            new InteractableInfoEntry { key = "bowler", title = "彩虹模式 NPC（Bowler）", titleEn = "Bowler (Rainbow Mode)", category = "NPC", categoryEn = "NPC", summary = "在裂隙开启或关闭彩虹模式（每层开局给一个彩虹箱，其余箱子不可开）。", summaryEn = "Toggles Rainbow Mode in the Breach (1 Rainbow Chest per floor; other chests give nothing)." },
            new InteractableInfoEntry { key = "daisuke", title = "大辅（挑战模式）", titleEn = "Daisuke (Challenge Mode)", category = "NPC", categoryEn = "NPC", summary = "在裂隙开启或关闭挑战模式，为每个战斗房间附带随机词缀。", summaryEn = "Toggles Challenge Mode in the Breach, adding random room modifiers to combat." },
            new InteractableInfoEntry { key = "tonic", title = "高速刺猬（Tonic）", titleEn = "Tonic (Turbo Mode)", category = "NPC", categoryEn = "NPC", summary = "在裂隙开启或关闭加速模式（Turbo Mode），大幅提升整体移动与战斗节奏。", summaryEn = "Toggles Turbo Mode in the Breach, noticeably speeding up gameplay." },
            new InteractableInfoEntry { key = "sorceress", title = "女巫（祝福模式）", titleEn = "The Sorceress (Blessed Run)", category = "NPC", categoryEn = "NPC", summary = "在裂隙开启祝福模式：手持枪械会随输出随机切换为地牢中的任意枪械。", summaryEn = "Toggles Blessed Mode in the Breach: your gun randomly morphs as you deal damage." },
            new InteractableInfoEntry { key = "heartdispenser", title = "存心机（心形分配器）", titleEn = "Heart Dispenser", category = "设施", categoryEn = "Station", summary = "满血时地面红心可按交互键存进这里，受伤后随时回来取出回血（联机各自独立槽位）。", summaryEn = "Stores spare red hearts picked up at full HP for later use (each player has a separate balance in co-op)." },
            new InteractableInfoEntry { key = "mirror", title = "魔法镜子", titleEn = "Magic Mirror", category = "设施", categoryEn = "Station", summary = "照镜子可立刻免费生成 1 个黑/红品质隐藏宝箱，但会增加诅咒值且镜子破碎。", summaryEn = "Reflects a hidden Red/Black chest inside; opening it shatters the mirror and adds Curse." },
            new InteractableInfoEntry { key = "crestdoor", title = "旧王冠祭坛门", titleEn = "Old Crest Altar", category = "设施", categoryEn = "Station", summary = "在第 2 层将第一隐藏层取得的「古老盾徽」放置于此，可开启通往修道院的隐藏通道。", summaryEn = "Place the Old Crest from the Oubliette here in Chamber 2 to open the Abbey of the True Gun." },
            new InteractableInfoEntry { key = "fireplace", title = "壁炉机关", titleEn = "Fireplace Switch", category = "设施", categoryEn = "Station", summary = "推水桶或用液体武器熄灭壁炉火焰后可进入内部按开关，开启第 1.5 隐藏层入口。", summaryEn = "Extinguish the fire with a water barrel or liquid gun, then press the switch inside to reveal the Oubliette." },
            new InteractableInfoEntry { key = "babydragunjail", title = "幼龙囚笼", titleEn = "Weird Egg / Baby Dragun Jail", category = "设施", categoryEn = "Station", summary = "在第 4 隐藏层（老鼠关）用老鼠钥匙开门后，喂食 4 件道具可收养幼龙随从。", summaryEn = "Unlock with a Rat Key in the Resourceful Rat's Lair and feed 4 pickups to adopt the Baby Dragun." },
            new InteractableInfoEntry { key = "secretfloor", title = "隐藏层入口", titleEn = "Secret Floor Trapdoor", category = "设施", categoryEn = "Station", summary = "通往隐藏楼层的入口机关（需钥匙或特定条件解锁开启）。", summaryEn = "Trapdoor leading to a secret chamber (requires keys or floor-specific activation)." },
            new InteractableInfoEntry { key = "shrine_hero", title = "英雄祭坛", titleEn = "Hero Shrine", category = "祭坛", categoryEn = "Shrine", summary = "祈祷将诅咒值直接提升至 9 点（仅击杀过该角色过去后可用）。", summaryEn = "Sets Curse to 9 immediately (available only if this character has killed their Past)." },
            new InteractableInfoEntry { key = "shrine_ammo", title = "弹药祭坛", titleEn = "Ammo Shrine", category = "祭坛", categoryEn = "Shrine", summary = "回复全部枪械弹药，但会增加 3.5 点诅咒值。", summaryEn = "Refills ammo for all held guns at the cost of +3.5 Curse." },
            new InteractableInfoEntry { key = "shrine_angel", title = "天使祭坛", titleEn = "Angel Shrine", category = "祭坛", categoryEn = "Shrine", summary = "献祭 1 格心之容器（机器人为 2 护甲），换取永久伤害 +25% 并增加诅咒。", summaryEn = "Sacrifice 1 Heart Container (2 Armor as Robot) for +25% permanent damage and +1.5 Curse." },
            new InteractableInfoEntry { key = "shrine_blood", title = "鲜血祭坛", titleEn = "Blood Shrine", category = "祭坛", categoryEn = "Shrine", summary = "献祭 1 颗红心（机器人为 2 护甲），获得周期性吸取周围敌人生命值的光环效果。", summaryEn = "Pay 1 Heart (2 Armor as Robot) to gain an aura that periodically drains HP from nearby enemies." },
            new InteractableInfoEntry { key = "shrine_cleanse", title = "净化祭坛", titleEn = "Cleanse Shrine", category = "祭坛", categoryEn = "Shrine", summary = "按每点诅咒 5 子弹壳清除当前所有诅咒值。", summaryEn = "Removes all Curse for 5 Shells per point of Curse." },
            new InteractableInfoEntry { key = "shrine_companion", title = "同伴祭坛", titleEn = "Companion Shrine", category = "祭坛", categoryEn = "Shrine", summary = "献祭 1 颗红心（机器人为 2 护甲），随机获得 1 名随从伙伴。", summaryEn = "Pay 1 Heart (2 Armor as Robot) to gain a random companion." },
            new InteractableInfoEntry { key = "shrine_dice", title = "骰子祭坛", titleEn = "Dice Shrine", category = "祭坛", categoryEn = "Shrine", summary = "同时触发一个随机正面效果和一个随机负面效果（高风险高回报）。", summaryEn = "Grants one random positive effect and one random negative effect (rare 0.1% explosion)." },
            new InteractableInfoEntry { key = "shrine_glass", title = "玻璃祭坛", titleEn = "Glass Shrine", category = "祭坛", categoryEn = "Shrine", summary = "免费获得 3 个环绕护身的玻璃石。", summaryEn = "Grants 3 orbital Glass Guon Stones for free." },
            new InteractableInfoEntry { key = "shrine_peace", title = "和平祭坛", titleEn = "Peace Shrine", category = "祭坛", categoryEn = "Shrine", summary = "献祭当前手持的非无限弹药枪械，立刻恢复 1 颗红心。", summaryEn = "Sacrifice your held finite-ammo gun to heal 1 full red heart." },
            new InteractableInfoEntry { key = "shrine_yv", title = "Y.V. 祭坛", titleEn = "Y.V. Shrine", category = "祭坛", categoryEn = "Shrine", summary = "花费子弹壳祈祷，获得射击时有概率额外连发 2~4 发的祝福（可叠加）。", summaryEn = "Pay Shells for a stackable chance to fire extra pop-pop bursts." },
            new InteractableInfoEntry { key = "shrine_junk", title = "垃圾祭坛", titleEn = "Junk Shrine", category = "祭坛", categoryEn = "Shrine", summary = "献祭 1 块普通垃圾，换取 1 点护甲。", summaryEn = "Sacrifice 1 piece of Junk to gain +1 Armor." },
            new InteractableInfoEntry { key = "shrine_blank", title = "空响弹祭坛", titleEn = "Blank Shrine", category = "祭坛", categoryEn = "Shrine", summary = "在祭坛附近使用空响弹，有概率直接召唤一个奖励宝箱。", summaryEn = "Trigger a Blank nearby for a chance to spawn a bonus chest." },
            new InteractableInfoEntry { key = "shrine_challenge", title = "战斗祭坛（挑战神龛）", titleEn = "Challenge Shrine", category = "祭坛", categoryEn = "Shrine", summary = "祈祷后会封锁房间并刷新 3 波敌人，全部击败后奖励 1 个宝箱。", summaryEn = "Locks the room for 3 enemy waves; clearing them spawns a reward chest." },
            new InteractableInfoEntry { key = "shrine_beholster", title = "眼魔祭坛（Beholster）", titleEn = "Beholster Shrine", category = "祭坛", categoryEn = "Shrine", summary = "跨局依次上交 6 把特定眼魔枪械，集齐后可一次免费领取全部 6 把并触发强力协同。", summaryEn = "Feed all 6 Beholster guns across runs to summon them all at once with their synergy." },
            new InteractableInfoEntry { key = "shrine_altgun", title = "武器外观祭坛", titleEn = "Alternate Gun Shrine", category = "祭坛", categoryEn = "Shrine", summary = "在裂隙切换当前角色初始武器的特殊外观皮肤。", summaryEn = "Switches your character's starter gun alternate skin in the Breach." }
        };

        private int interactableInfoLastId;
        private int interactableInfoLastState;
        private bool interactableInfoLastEnglish;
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
            float available = Mathf.Max(0f, Screen.height - pad - top);
            float width = Mathf.Min(DropInfoPanelMaxWidth * scale, Mathf.Max(0f, Screen.width - x - pad));
            if (width < 180f * scale || available < 72f * scale) return false;

            float textWidth = Mathf.Max(40f, width - pad * 2f);
            float titleH = DropInfoLineHeight(dropInfoNameStyle);
            float badgeW = !string.IsNullOrEmpty(interactableInfoCategory)
                ? MeasureDropInfoWidth(dropInfoBadgeStyle, interactableInfoCategory) + 12f * scale : 0f;
            float titleW = Mathf.Max(40f, textWidth - badgeW - 6f * scale);
            string displayTitle = FitDropInfoMultiline(interactableInfoTitle, titleW, titleH);
            float summaryH = DropInfoTextHeight(dropInfoSummaryStyle, interactableInfoSummary, textWidth);
            float headerH = pad + titleH + 6f * scale;
            float totalH = Mathf.Min(available, headerH + 6f * scale + summaryH + pad);

            Rect panel = new Rect(x, top, width, totalH);
            UiTheme.Panel(panel, UiTheme.WithAlpha(UiTheme.Surface, 0.94f), UiTheme.Border, unit);
            UiTheme.Fill(new Rect(panel.x + unit, panel.y + unit, panel.width - unit * 2f, headerH - unit),
                UiTheme.WithAlpha(UiTheme.Band, 0.96f));
            UiTheme.Fill(new Rect(panel.x + unit, panel.y + headerH, panel.width - unit * 2f, unit),
                UiTheme.WithAlpha(UiTheme.Brass, 0.72f));

            Color prevNameColor = dropInfoNameStyle.normal.textColor;
            dropInfoNameStyle.normal.textColor = UiTheme.BrassBright;
            UiSkin.ShadowLabel(new Rect(panel.x + pad, panel.y + pad * 0.85f, titleW, titleH),
                displayTitle, dropInfoNameStyle);
            dropInfoNameStyle.normal.textColor = prevNameColor;
            if (badgeW > 0f)
            {
                Rect chip = new Rect(panel.xMax - pad - badgeW, panel.y + pad * 0.85f,
                    badgeW, DropInfoLineHeight(dropInfoBadgeStyle) + 2f * scale);
                UiTheme.Fill(chip, UiTheme.WithAlpha(UiTheme.Brass, 0.25f));
                UiSkin.ShadowLabel(new Rect(chip.x + 6f * scale, chip.y + 1f * scale, badgeW - 12f * scale, chip.height),
                    interactableInfoCategory, dropInfoBadgeStyle);
            }
            UiSkin.ShadowLabel(new Rect(panel.x + pad, panel.y + headerH + 6f * scale, textWidth,
                Mathf.Max(0f, totalH - headerH - 6f * scale - pad * 0.5f)),
                interactableInfoSummary, dropInfoSummaryStyle);
            RecordDropInfoRect(Mathf.RoundToInt(panel.x), Mathf.RoundToInt(panel.y),
                Mathf.RoundToInt(panel.width), Mathf.RoundToInt(panel.height), scale);
            return true;
        }

        private void ConsiderInteractableCandidate(IPlayerInteractable item, Vector2 pos,
            ref float bestDist, ref MonoBehaviour bestMb, ref int bestState,
            ref string bestTitle, ref string bestCategory, ref string bestSummary)
        {
            if (item == null || item is PickupObject || item is ShopItemController
                || item is RewardPedestal || item is FlippableCover
                || item is KickableObject || item is DungeonDoorController
                || item is DungeonDoorSubsidiaryBlocker || item is TeleporterController
                || item is NoteDoer || item is BrazierController || item is InteractableLock) return;
            MonoBehaviour mb = item as MonoBehaviour;
            if (mb == null || mb.gameObject == null || !mb.gameObject.activeInHierarchy) return;
            HeartDispenser hd = mb as HeartDispenser ?? mb.GetComponent<HeartDispenser>();
            if (hd != null && (hd.renderer == null || !hd.renderer.enabled)) return;
            float d = item.GetDistanceToPoint(pos);
            if (d < 0f || d >= bestDist) return;
            string title, category, summary;
            int stateHash;
            ResolveInteractableInfo(mb, out title, out category, out summary, out stateHash);
            if (string.IsNullOrEmpty(title)) return;
            bestDist = d;
            bestMb = mb;
            bestState = stateHash;
            bestTitle = title;
            bestCategory = category;
            bestSummary = summary;
        }

        private void RefreshNearestInteractableInfo(PlayerController player)
        {
            MonoBehaviour bestMb = null;
            float bestDist = InteractableInfoRadius;
            int bestState = 0;
            string bestTitle = "", bestCategory = "", bestSummary = "";
            try
            {
                Vector2 pos = player.CenterPosition;
                RoomHandler room = player.CurrentRoom;
                if (room != null)
                {
                    System.Collections.ObjectModel.ReadOnlyCollection<IPlayerInteractable> list = room.GetRoomInteractables();
                    if (list != null)
                        for (int i = 0; i < list.Count; i++)
                            ConsiderInteractableCandidate(list[i], pos, ref bestDist, ref bestMb,
                                ref bestState, ref bestTitle, ref bestCategory, ref bestSummary);
                }
                List<IPlayerInteractable> unassigned = RoomHandler.unassignedInteractableObjects;
                if (unassigned != null)
                    for (int i = 0; i < unassigned.Count; i++)
                        ConsiderInteractableCandidate(unassigned[i], pos, ref bestDist, ref bestMb,
                            ref bestState, ref bestTitle, ref bestCategory, ref bestSummary);
            }
            catch (Exception) { bestMb = null; }

            if (bestMb == null)
            {
                interactableInfoLastId = 0;
                interactableInfoLastState = 0;
                interactableInfoTitle = "";
                interactableInfoCategory = "";
                interactableInfoSummary = "";
                return;
            }
            int id = bestMb.GetInstanceID();
            bool english = !UiLanguageIsChinese();
            if (id == interactableInfoLastId && bestState == interactableInfoLastState
                && english == interactableInfoLastEnglish
                && !string.IsNullOrEmpty(interactableInfoTitle)) return;
            interactableInfoLastId = id;
            interactableInfoLastState = bestState;
            interactableInfoLastEnglish = english;
            interactableInfoTitle = bestTitle;
            interactableInfoCategory = bestCategory;
            interactableInfoSummary = bestSummary;
        }

        private static string ShrineKeyForKind(ShrineKind kind)
        {
            switch (kind)
            {
                case ShrineKind.Ammo: return "shrine_ammo";
                case ShrineKind.Blood: return "shrine_blood";
                case ShrineKind.Cleanse: return "shrine_cleanse";
                case ShrineKind.Dice: return "shrine_dice";
                case ShrineKind.YV: return "shrine_yv";
                case ShrineKind.Peace: return "shrine_peace";
                case ShrineKind.Junk: return "shrine_junk";
                case ShrineKind.Companion: return "shrine_companion";
                case ShrineKind.Glass: return "shrine_glass";
                case ShrineKind.Hero: return "shrine_hero";
                case ShrineKind.Blank: return "shrine_blank";
                case ShrineKind.Challenge: return "shrine_challenge";
                case ShrineKind.FallenAngel: return "shrine_angel";
                case ShrineKind.AlternateGun: return "shrine_altgun";
                case ShrineKind.Beholster: return "shrine_beholster";
                default: return null;
            }
        }

        private void ResolveInteractableInfo(MonoBehaviour mb, out string title, out string category,
            out string summary, out int stateHash)
        {
            title = "";
            category = "";
            summary = "";
            stateHash = 0;
            if (mb == null || mb.gameObject == null) return;

            string rawName = mb.gameObject.name ?? "";
            string normalized = rawName.Replace("_", "").Replace(" ", "").ToLowerInvariant();
            if (mb is HeartDispenser || mb.GetComponent<HeartDispenser>() != null)
            {
                FillKnownInteractable("heartdispenser", out title, out category, out summary);
                return;
            }
            GunberMuncherController muncher = mb.GetComponent<GunberMuncherController>()
                ?? mb.GetComponentInParent<GunberMuncherController>();
            if (muncher != null)
            {
                FillKnownInteractable(muncher.RequiredNumberOfGuns > 2 ? "evilmuncher" : "muncher",
                    out title, out category, out summary);
                return;
            }
            if (mb.GetComponentInParent<WitchCauldronController>() != null)
            {
                FillKnownInteractable("witch", out title, out category, out summary);
                return;
            }
            if (mb.GetComponentInParent<SellCellController>() != null)
            {
                FillKnownInteractable("sellcreep", out title, out category, out summary);
                return;
            }
            if (mb is MirrorController || mb.GetComponentInParent<MirrorController>() != null)
            {
                FillKnownInteractable("mirror", out title, out category, out summary);
                return;
            }
            if (mb is CrestDoorController || mb.GetComponentInParent<CrestDoorController>() != null)
            {
                FillKnownInteractable("crestdoor", out title, out category, out summary);
                return;
            }
            if (mb is FireplaceController || mb.GetComponentInParent<FireplaceController>() != null)
            {
                FillKnownInteractable("fireplace", out title, out category, out summary);
                return;
            }
            if (mb is BabyDragunJailController || mb.GetComponentInParent<BabyDragunJailController>() != null)
            {
                FillKnownInteractable("babydragunjail", out title, out category, out summary);
                return;
            }
            if (mb is SecretFloorInteractableController || mb.GetComponentInParent<SecretFloorInteractableController>() != null)
            {
                FillKnownInteractable("secretfloor", out title, out category, out summary);
                return;
            }
            Chest chest = mb as Chest;
            if (chest != null)
            {
                if (chest.IsOpen || chest.IsBroken) return;
                stateHash = (chest.IsLocked ? 1 : 0) | (chest.IsLockBroken ? 2 : 0)
                    | (chest.IsRainbowChest ? 4 : 0) | (chest.IsGlitched ? 8 : 0)
                    | (((int)chest.ChestIdentifier) << 4);
                category = MenuText("Chest", "宝箱");
                if (chest.IsRainbowChest || chest.ChestIdentifier == Chest.SpecialChestIdentifier.SECRET_RAINBOW)
                {
                    title = MenuText("Rainbow Chest", "彩虹宝箱");
                    summary = MenuText("Drops 8 items across tiers (all pickable unless Rainbow Mode is active).", "开启后喷出 8 件多品质道具（非彩虹模式下全部可拾取）。");
                    return;
                }
                if (chest.IsGlitched)
                {
                    title = MenuText("Glitch Chest", "故障宝箱");
                    summary = MenuText("Warps directly to a glitched chamber with a double Beholster boss fight.", "开启后直接传送至隐藏故障层，同时面对双倍眼魔 Boss。");
                    return;
                }
                if (normalized.Contains("synergy"))
                {
                    title = MenuText("Synergy Chest", "协同宝箱");
                    summary = MenuText("High chance to drop an item that synergizes with your current gear.", "有较高概率开出与当前持有装备触发协同的道具。");
                    return;
                }
                if (chest.ChestIdentifier == Chest.SpecialChestIdentifier.RAT)
                {
                    title = MenuText("Rat Chest", "老鼠宝箱");
                    summary = MenuText("Requires 1 Rat Key and guarantees an item from the Resourceful Rat set.", "需要花费 1 把老鼠钥匙开启，固定掉落老鼠专属套装装备。");
                    return;
                }
                if (chest.IsLockBroken)
                {
                    title = MenuText("Damaged-Lock Chest", "锁已损坏的宝箱");
                    summary = MenuText("The lock is broken and keys cannot open it; destroy it for Junk or minor drops.", "锁芯已被破坏，无法再使用钥匙开启；只能破坏获取垃圾或低保掉落。");
                    return;
                }
                title = chest.IsLocked ? MenuText("Locked Chest", "上锁的宝箱") : MenuText("Chest", "宝箱");
                summary = chest.IsLocked
                    ? MenuText("Costs 1 Key to open, or destroy it for Junk (watch out for Mimics).", "需要消耗 1 把钥匙开启；也可破坏宝箱获取垃圾/低保掉落（注意辨别宝箱怪）。")
                    : MenuText("Unlocked — interact to open for a gun or item.", "已解锁，直接交互即可开启获取装备或武器。");
                return;
            }
            if (mb is AdvancedShrineController || mb is ShrineController
                || mb is BeholsterShrineController || mb is ChallengeShrineController
                || mb is FoyerAlternateGunShrineController)
            {
                string shrineKey = ShrineKeyForKind(ShrineRules.Classify(ShrineMarkersOf(mb)));
                if (!string.IsNullOrEmpty(shrineKey))
                {
                    FillKnownInteractable(shrineKey, out title, out category, out summary);
                    if (!string.IsNullOrEmpty(title)) return;
                }
            }
            for (int i = 0; i < KnownInteractableInfos.Length; i++)
            {
                if (normalized.Contains(KnownInteractableInfos[i].key))
                {
                    FillKnownInteractableEntry(KnownInteractableInfos[i], out title, out category, out summary);
                    return;
                }
            }
            if (mb is AdvancedShrineController || mb is ShrineController
                || mb is BeholsterShrineController || mb is ChallengeShrineController)
            {
                title = CleanInteractableName(rawName, MenuText("Mysterious Shrine", "神秘祭坛"));
                category = MenuText("Shrine", "祭坛");
                summary = MenuText("Interact to pray for this shrine's blessing, sacrifice, or curse effect.", "交互可向祭坛祈祷，触发对应的增益、献祭或诅咒效果。");
                return;
            }
            if (mb is TalkDoerLite || mb is TalkDoer)
            {
                title = CleanInteractableName(rawName, MenuText("Dungeon NPC", "地牢 NPC"));
                category = "NPC";
                summary = MenuText("Interact to speak, trade, or start a quest or special event.", "靠近按交互键与其对话，可触发交易、任务或特殊事件。");
            }
        }

        private static void FillKnownInteractableEntry(InteractableInfoEntry entry,
            out string title, out string category, out string summary)
        {
            bool english = !UiLanguageIsChinese();
            title = english && !string.IsNullOrEmpty(entry.titleEn) ? entry.titleEn : entry.title;
            category = english && !string.IsNullOrEmpty(entry.categoryEn) ? entry.categoryEn : entry.category;
            summary = english && !string.IsNullOrEmpty(entry.summaryEn) ? entry.summaryEn : entry.summary;
        }

        private static void FillKnownInteractable(string key, out string title, out string category, out string summary)
        {
            for (int i = 0; i < KnownInteractableInfos.Length; i++)
            {
                if (KnownInteractableInfos[i].key == key)
                {
                    FillKnownInteractableEntry(KnownInteractableInfos[i], out title, out category, out summary);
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
