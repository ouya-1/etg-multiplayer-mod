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
            new InteractableInfoEntry { key = "heartdispenser", title = "存心机（心形分配器）", titleEn = "Heart Dispenser", category = "设施", categoryEn = "Station", summary = "满血时地面红心可按交互键存进这里，受伤后随时回来取出回血（联机各自独立槽位）。", summaryEn = "Stores spare red hearts picked up at full HP for later use (each player has a separate balance in co-op)." },
            new InteractableInfoEntry { key = "mirror", title = "魔法镜子", titleEn = "Magic Mirror", category = "设施", categoryEn = "Station", summary = "照镜子可立刻免费生成 1 个黑/红品质隐藏宝箱，但会增加诅咒值且镜子破碎。", summaryEn = "Reflects a hidden Red/Black chest inside; opening it shatters the mirror and adds Curse." },
            new InteractableInfoEntry { key = "crestdoor", title = "旧王冠祭坛门", titleEn = "Old Crest Altar", category = "设施", categoryEn = "Station", summary = "在第 2 层将第一隐藏层取得的「古老盾徽」放置于此，可开启通往修道院的隐藏通道。", summaryEn = "Place the Old Crest from the Oubliette here in Chamber 2 to open the Abbey of the True Gun." },
            new InteractableInfoEntry { key = "fireplace", title = "壁炉机关", titleEn = "Fireplace Switch", category = "设施", categoryEn = "Station", summary = "推水桶或用液体武器熄灭壁炉火焰后可进入内部按开关，开启第 1.5 隐藏层入口。", summaryEn = "Extinguish the fire with a water barrel or liquid gun, then press the switch inside to reveal the Oubliette." },
            new InteractableInfoEntry { key = "babydragunjail", title = "幼龙囚笼", titleEn = "Weird Egg / Baby Dragun Jail", category = "设施", categoryEn = "Station", summary = "在第 4 隐藏层（老鼠关）用老鼠钥匙开门后，喂食 4 件道具可收养幼龙随从。", summaryEn = "Unlock with a Rat Key in the Resourceful Rat's Lair and feed 4 pickups to adopt the Baby Dragun." },
            new InteractableInfoEntry { key = "secretfloor", title = "隐藏层入口", titleEn = "Secret Floor Trapdoor", category = "设施", categoryEn = "Station", summary = "通往隐藏楼层的入口机关（需钥匙或特定条件解锁开启）。", summaryEn = "Trapdoor leading to a secret chamber (requires keys or floor-specific activation)." },
            new InteractableInfoEntry { key = "shrine_hero", title = "英雄祭坛", titleEn = "Hero Shrine", category = "祭坛", categoryEn = "Shrine", summary = "祈祷将诅咒值直接提升至 9 点（仅击杀过该角色过去后可用）。", summaryEn = "Sets Curse to 9 immediately (available only if this character has killed their Past)." },
            new InteractableInfoEntry { key = "shrine_ammo", title = "弹药祭坛", titleEn = "Ammo Shrine", category = "祭坛", categoryEn = "Shrine", summary = "回复全部枪械弹药，但会增加 3.5 点诅咒值。", summaryEn = "Refills ammo for all held guns at the cost of +3.5 Curse." },
            new InteractableInfoEntry { key = "shrine_angel", title = "天使祭坛", titleEn = "Angel Shrine", category = "祭坛", categoryEn = "Shrine", summary = "献祭 1 格心之容器（机器人为 2 护甲），换取永久伤害 +25% 并增加诅咒。", summaryEn = "Sacrifice 1 Heart Container (2 Armor as Robot) for +25% permanent damage and +1.5 Curse." },
            new InteractableInfoEntry { key = "shrine_blood", title = "鲜血祭坛", titleEn = "Blood Shrine", category = "祭坛", categoryEn = "Shrine", summary = "献祭 1 格心之容器（机器人为 2 护甲），获得周期性吸取周围敌人生命值的光环效果。", summaryEn = "Sacrifice 1 Heart Container (2 Armor as Robot) to gain an aura that periodically drains HP from nearby enemies." },
            new InteractableInfoEntry { key = "shrine_cleanse", title = "净化祭坛", titleEn = "Cleanse Shrine", category = "祭坛", categoryEn = "Shrine", summary = "按每点诅咒 5 子弹壳清除当前所有诅咒值。", summaryEn = "Removes all Curse for 5 Shells per point of Curse." },
            new InteractableInfoEntry { key = "shrine_companion", title = "同伴祭坛", titleEn = "Companion Shrine", category = "祭坛", categoryEn = "Shrine", summary = "献祭 1 格心之容器（机器人为 2 护甲），随机获得 1 名随从伙伴。", summaryEn = "Sacrifice 1 Heart Container (2 Armor as Robot) to gain a random companion." },
            new InteractableInfoEntry { key = "shrine_dice", title = "骰子祭坛", titleEn = "Dice Shrine", category = "祭坛", categoryEn = "Shrine", summary = "同时触发一个随机正面效果和一个随机负面效果（高风险高回报）。", summaryEn = "Grants one random positive effect and one random negative effect (rare 0.1% explosion)." },
            new InteractableInfoEntry { key = "shrine_glass", title = "玻璃祭坛", titleEn = "Glass Shrine", category = "祭坛", categoryEn = "Shrine", summary = "免费获得 3 个环绕护身的玻璃石。", summaryEn = "Grants 3 orbital Glass Guon Stones for free." },
            new InteractableInfoEntry { key = "shrine_peace", title = "和平祭坛", titleEn = "Peace Shrine", category = "祭坛", categoryEn = "Shrine", summary = "献祭当前手持的非无限弹药枪械，立刻恢复 1 颗红心。", summaryEn = "Sacrifice your held finite-ammo gun to heal 1 full red heart." },
            new InteractableInfoEntry { key = "shrine_yv", title = "Y.V. 祭坛", titleEn = "Y.V. Shrine", category = "祭坛", categoryEn = "Shrine", summary = "花费子弹壳祈祷，获得射击时有概率额外连发 2~4 发的祝福（可叠加）。", summaryEn = "Pay Shells for a stackable chance to fire extra pop-pop bursts." },
            new InteractableInfoEntry { key = "shrine_junk", title = "垃圾祭坛", titleEn = "Junk Shrine", category = "祭坛", categoryEn = "Shrine", summary = "献祭 1 块普通垃圾，换取 1 点护甲。", summaryEn = "Sacrifice 1 piece of Junk to gain +1 Armor." },
            new InteractableInfoEntry { key = "shrine_blank", title = "空响弹祭坛", titleEn = "Blank Shrine", category = "祭坛", categoryEn = "Shrine", summary = "在祭坛附近使用空响弹，有概率直接召唤一个奖励宝箱。", summaryEn = "Trigger a Blank nearby for a chance to spawn a bonus chest." },
            new InteractableInfoEntry { key = "shrine_challenge", title = "战斗祭坛（挑战神龛）", titleEn = "Challenge Shrine", category = "祭坛", categoryEn = "Shrine", summary = "祈祷后会封锁房间并刷新 3 波敌人，全部击败后奖励 1 个宝箱。", summaryEn = "Locks the room for 3 enemy waves; clearing them spawns a reward chest." },
            new InteractableInfoEntry { key = "shrine_beholster", title = "眼魔祭坛（Beholster）", titleEn = "Beholster Shrine", category = "祭坛", categoryEn = "Shrine", summary = "跨局依次上交 6 把特定眼魔枪械，集齐后可一次免费领取全部 6 把并触发强力协同。", summaryEn = "Feed all 6 Beholster guns across runs to summon them all at once with their synergy." },
            new InteractableInfoEntry { key = "shrine_altgun", title = "武器外观祭坛", titleEn = "Alternate Gun Shrine", category = "祭坛", categoryEn = "Shrine", summary = "在裂隙切换当前角色初始武器的特殊外观皮肤。", summaryEn = "Switches your character's starter gun alternate skin in the Breach." },
            new InteractableInfoEntry { key = "shrine_simple", title = "通用祭坛", titleEn = "Shrine", category = "祭坛", categoryEn = "Shrine", summary = "祈祷可触发该祭坛的一次性效果（如回复、属性加成或净化等）。", summaryEn = "Praying triggers this shrine's one-time effect (such as healing, stat bonuses, or cleansing)." }
        };

        private sealed class InteractableInfoState
        {
            public int interactableInfoLastId;
            public int interactableInfoLastState;
            public bool interactableInfoLastEnglish;
            public string interactableInfoTitle = "";
            public string interactableInfoCategory = "";
            public string interactableInfoSummary = "";
            public float interactableInfoScanAt;
        }

        private readonly InteractableInfoState interactableInfo = new InteractableInfoState();

        private const float InteractableInfoRadius = 2.8f;

        private bool DrawInteractableInfoPanel(float scale)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            if (player == null || player.CurrentRoom == null || player.IsGhost) return false;

            float now = Time.unscaledTime;
            if (now >= interactableInfo.interactableInfoScanAt)
            {
                interactableInfo.interactableInfoScanAt = now + 0.1f;
                RefreshNearestInteractableInfo(player);
            }
            if (string.IsNullOrEmpty(interactableInfo.interactableInfoTitle)) return false;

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
            float badgeW = !string.IsNullOrEmpty(interactableInfo.interactableInfoCategory)
                ? MeasureDropInfoWidth(dropInfoBadgeStyle, interactableInfo.interactableInfoCategory) + 12f * scale : 0f;
            float titleW = Mathf.Max(40f, textWidth - badgeW - 6f * scale);
            string displayTitle = FitDropInfoMultiline(interactableInfo.interactableInfoTitle, titleW, titleH);
            float summaryH = DropInfoTextHeight(dropInfoSummaryStyle, interactableInfo.interactableInfoSummary, textWidth);
            float headerH = pad + titleH + 6f * scale;
            string hideHint = DropInfoHideHintText();
            float hintH = !string.IsNullOrEmpty(hideHint) ? DropInfoLineHeight(dropInfoHintStyle) : 0f;
            float footerH = hintH > 0f ? hintH + 8f * scale : 0f;
            float totalH = Mathf.Min(available, headerH + 6f * scale + summaryH + footerH + pad);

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
                    interactableInfo.interactableInfoCategory, dropInfoBadgeStyle);
            }
            float bodyH = Mathf.Max(0f, totalH - headerH - 6f * scale - footerH - pad * 0.5f);
            UiSkin.ShadowLabel(new Rect(panel.x + pad, panel.y + headerH + 6f * scale, textWidth, bodyH),
                interactableInfo.interactableInfoSummary, dropInfoSummaryStyle);
            if (footerH > 0f)
            {
                float footerY = panel.yMax - footerH;
                UiTheme.Fill(new Rect(panel.x + pad, footerY, textWidth, unit), UiTheme.Line);
                dropInfoHintStyle.normal.textColor = UiTheme.Muted;
                UiSkin.ShadowLabel(new Rect(panel.x + pad, footerY + 4f * scale, textWidth, hintH),
                    hideHint, dropInfoHintStyle);
            }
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
                interactableInfo.interactableInfoLastId = 0;
                interactableInfo.interactableInfoLastState = 0;
                interactableInfo.interactableInfoTitle = "";
                interactableInfo.interactableInfoCategory = "";
                interactableInfo.interactableInfoSummary = "";
                return;
            }
            int id = bestMb.GetInstanceID();
            bool english = !UiLanguageIsChinese();
            if (id == interactableInfo.interactableInfoLastId && bestState == interactableInfo.interactableInfoLastState
                && english == interactableInfo.interactableInfoLastEnglish
                && !string.IsNullOrEmpty(interactableInfo.interactableInfoTitle)) return;
            interactableInfo.interactableInfoLastId = id;
            interactableInfo.interactableInfoLastState = bestState;
            interactableInfo.interactableInfoLastEnglish = english;
            interactableInfo.interactableInfoTitle = bestTitle;
            interactableInfo.interactableInfoCategory = bestCategory;
            interactableInfo.interactableInfoSummary = bestSummary;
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
                case ShrineKind.Simple: return "shrine_simple";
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
                FillNpcWikiById(muncher.RequiredNumberOfGuns > 2 ? "evilmuncher" : "muncher",
                    out title, out category, out summary);
                return;
            }
            if (mb.GetComponentInParent<WitchCauldronController>() != null)
            {
                FillNpcWikiById("witches", out title, out category, out summary);
                return;
            }
            if (mb.GetComponentInParent<SellCellController>() != null)
            {
                FillNpcWikiById("sellcreep", out title, out category, out summary);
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
                string key = KnownInteractableInfos[i].key;
                if (key == "shrine_simple") continue;
                if (normalized.Contains(key.Replace("_", "")))
                {
                    FillKnownInteractableEntry(KnownInteractableInfos[i], out title, out category, out summary);
                    return;
                }
            }
            // 商店类 NPC 优先通过 BaseShopController 枚举精准识别，避免被通用对象名误判。
            BaseShopController shop = mb as BaseShopController ?? mb.GetComponentInParent<BaseShopController>();
            if (shop != null && (mb is TalkDoerLite || mb is TalkDoer || mb is BaseShopController))
            {
                string shopNpcId = ResolveShopNpcWikiId(shop);
                if (!string.IsNullOrEmpty(shopNpcId) && FillNpcWikiById(shopNpcId, out title, out category, out summary))
                    return;
            }
            NpcWikiEntry wikiByName = NpcWikiCatalog.FindByRawName(rawName);
            if (wikiByName != null)
            {
                FillNpcWikiEntry(wikiByName, out title, out category, out summary);
                return;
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
                // 尝试父节点名匹配（部分 NPC 对话节点挂在子节点上，真实名称在父对象上）。
                if (mb.transform != null && mb.transform.parent != null)
                {
                    NpcWikiEntry parentWiki = NpcWikiCatalog.FindByRawName(mb.transform.parent.name);
                    if (parentWiki != null)
                    {
                        FillNpcWikiEntry(parentWiki, out title, out category, out summary);
                        return;
                    }
                }
                title = CleanInteractableName(rawName, MenuText("Dungeon NPC", "地牢 NPC"));
                category = "NPC";
                summary = MenuText("Interact to speak, trade, or start a quest or special event.", "靠近按交互键与其对话，可触发交易、任务或特殊事件。");
            }
        }

        private static string ResolveShopNpcWikiId(BaseShopController shop)
        {
            if (shop == null) return null;
            if (shop.IsBeetleMerchant) return "doug";
            switch (shop.baseShopType)
            {
                case BaseShopController.AdditionalShopType.CURSE: return "cursula";
                case BaseShopController.AdditionalShopType.KEY: return "flynt";
                case BaseShopController.AdditionalShopType.GOOP: return "goopton";
                case BaseShopController.AdditionalShopType.TRUCK: return "trorc";
                case BaseShopController.AdditionalShopType.BLANK: return "oldred";
                case BaseShopController.AdditionalShopType.BLACKSMITH: return "blacksmith";
                case BaseShopController.AdditionalShopType.FOYER_META: return "oxcadence";
                case BaseShopController.AdditionalShopType.RESRAT_SHORTCUT: return "resrat";
                case BaseShopController.AdditionalShopType.NONE: return "shopkeep";
                default: return null;
            }
        }

        private static bool FillNpcWikiById(string id, out string title, out string category, out string summary)
        {
            NpcWikiEntry entry = NpcWikiCatalog.FindById(id);
            if (entry == null)
            {
                title = "";
                category = "";
                summary = "";
                return false;
            }
            FillNpcWikiEntry(entry, out title, out category, out summary);
            return true;
        }

        private static void FillNpcWikiEntry(NpcWikiEntry entry,
            out string title, out string category, out string summary)
        {
            bool english = !UiLanguageIsChinese();
            title = english && !string.IsNullOrEmpty(entry.titleEn) ? entry.titleEn : entry.title;
            category = english && !string.IsNullOrEmpty(entry.categoryEn) ? entry.categoryEn : entry.category;
            summary = english && !string.IsNullOrEmpty(entry.summaryEn) ? entry.summaryEn : entry.summary;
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
