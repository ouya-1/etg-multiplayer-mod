using System;

namespace EtgMultiplayer
{
    // 基于中文 Wiki「分类-NPC」（35 个条目）及地牢吞枪怪提炼的实战要点数据表。
    // 每条控制在 3~4 行要点，便于在左侧图鉴卡片中一眼扫完而不遮挡视野。
    internal sealed class NpcWikiEntry
    {
        public string id;
        public string title;
        public string titleEn;
        public string category;
        public string categoryEn;
        public string summary;
        public string summaryEn;
        public string[] aliases;
    }

    internal static class NpcWikiCatalog
    {
        internal static readonly NpcWikiEntry[] Entries = new NpcWikiEntry[]
        {
            new NpcWikiEntry
            {
                id = "evilmuncher",
                title = "邪恶吞枪怪",
                titleEn = "Evil Muncher",
                category = "特殊NPC",
                categoryEn = "Special NPC",
                summary = "• 喂食多把枪械吐出高品质新枪，首次解锁需累计喂满 10 把。\n• 联机模式下每位玩家独立计数，不会互相抢占进度。\n• 尽量切到淘汰枪或空弹枪再投喂，避免误吞主力武器。",
                summaryEn = "• Feed multiple guns for a high-tier gun (10 total first unlocks reward).\n• Progress is tracked per player independently in co-op.\n• Switch to a spare or empty gun first so you do not lose your main weapon.",
                aliases = new string[] { "evilmuncher", "evilgunmuncher", "gunbermuncherevil" }
            },
            new NpcWikiEntry
            {
                id = "muncher",
                title = "吞枪怪",
                titleEn = "Gun Muncher",
                category = "特殊NPC",
                categoryEn = "Special NPC",
                summary = "• 喂食 2 把枪械后吐出 1 把新枪，品质与所喂枪械相关。\n• 适合处理空弹或低实用度的旧枪，换取新战力。\n• 喂完两把后需等动画吐枪，切勿把协同核心枪误投进去。",
                summaryEn = "• Feed 2 guns to spit out 1 new gun scaled by their quality.\n• Ideal for recycling empty or unwanted guns into a fresh weapon.\n• Avoid feeding key synergy pieces by mistake.",
                aliases = new string[] { "muncher", "gunmuncher" }
            },
            new NpcWikiEntry
            {
                id = "blacksmith",
                title = "女铁匠",
                titleEn = "Blacksmith",
                category = "商人/任务",
                categoryEn = "Shop / Quest",
                summary = "• 锻造厂固定商人，替代常规商店；店内开枪不会激怒她。\n• 收集优良底漆/神秘火药/平面铅弹/黑曜石弹壳交付（可跨局分批）。\n• 锻造完成后每局仍需找她对话领取「抹杀过去的子弹」。\n• 运来损坏的电视可解锁机器人；交出红宝石手链可永久升级。",
                summaryEn = "• Fixed Forge merchant (firing inside will not anger her).\n• Deliver the 4 Bullet parts across runs to forge the Bullet That Can Kill The Past.\n• After forging, talk to her each run to claim the Bullet (not auto-equipped).\n• Bring the Busted Television to unlock The Robot.",
                aliases = new string[] { "blacksmith", "forgeblacksmith" }
            },
            new NpcWikiEntry
            {
                id = "blockner",
                title = "布洛克纳",
                titleEn = "Blockner",
                category = "隐藏首领/NPC",
                categoryEn = "Boss / NPC",
                summary = "• 在知识大厅隐藏房拿到老骑士头盔与盾并和曼努埃尔深聊后开启任务。\n• 活体在黑火药矿井隐藏战出现（带枪械狂护卫）；击败后鬼魂仍会随机遭遇。\n• 击败后务必回知识大厅向曼努埃尔回报，才能解锁背弃者护罩与警徽。",
                summaryEn = "• Trigger his quest by finding the Old Knight's Helm & Shield in the tutorial secret room.\n• Appears in Black Powder Mine; after defeat, his ghost can still ambush you later.\n• Report back to Ser Manuel in the Halls of Knowledge to claim unlocks.",
                aliases = new string[] { "blockner", "manfredrival" }
            },
            new NpcWikiEntry
            {
                id = "bowler",
                title = "虹帽侠",
                titleEn = "Bowler",
                category = "模式NPC",
                categoryEn = "Mode NPC",
                summary = "• 裂隙右上免费开关彩虹模式：每层起点给 1 个彩虹箱（多选一）。\n• 代价：普通宝箱、常规首领装备等会被他的纸条替代，别白花钥匙开普通箱。\n• 仅救出女巫后才可能在地牢牢房遇见他；不想受限时回营地关闭。",
                summaryEn = "• Toggles Rainbow Mode for free in the Breach (1 pick-one Rainbow Chest per floor).\n• Trade-off: normal chests and boss pedestals give nothing—save your keys.\n• Appears in cells only after rescuing the Sorceress.",
                aliases = new string[] { "bowler", "rainbowmode" }
            },
            new NpcWikiEntry
            {
                id = "albern",
                title = "艾尔伯恩修士",
                titleEn = "Brother Albern",
                category = "隐藏房NPC",
                categoryEn = "Secret NPC",
                summary = "• 藏在隐藏房（真枪修道院固定有一间），对话答题即可免费解锁真理宝箱。\n• 选任意答案都能开箱，不必担心答错；切勿直接砸箱，否则只给「谎言」。\n• 钥匙/电钻/AKEY-47 都不能跳过问答，务必先对话再开箱。",
                summaryEn = "• Found in secret rooms (guaranteed in Abbey); answer any option to unlock his chest.\n• Never smash the Truth Chest or you will only receive Lies.\n• Keys or drills cannot bypass talking—always speak to him first.",
                aliases = new string[] { "truthknower", "albern", "brotheralbern" }
            },
            new NpcWikiEntry
            {
                id = "challengemode",
                title = "挑战模式",
                titleEn = "Challenge Mode",
                category = "模式规则",
                categoryEn = "Mode Rules",
                summary = "• 由大佐开启，为每个战斗房叠加随机词缀，期间封闭营地捷径。\n• 进房先看词缀提示：如国王优先击杀、最后击杀、区域内开火等。\n• 留意死亡反击/自爆/幽灵/碎罐发弹等词缀，不要按常规习惯硬冲。",
                summaryEn = "• Activated via Daisuke; adds random combat modifiers per room and disables shortcuts.\n• Read each room's modifier banner before engaging (target order, zone limits, etc.).\n• Watch for death bullets, explosions, and cursed pots.",
                aliases = new string[] { "challengemode" }
            },
            new NpcWikiEntry
            {
                id = "cursula",
                title = "诅咒商人卡苏拉",
                titleEn = "Cursula",
                category = "诅咒商人",
                categoryEn = "Curse Shop",
                summary = "• 低价售卖魔法、魅惑、生命容器等强力装备（存档曾获诅咒后才出现牢房）。\n• 每次正常购买都会额外 +2.5 诅咒，独立于装备自带诅咒，两者会叠加。\n• 买前注意当前总诅咒值，避免意外召出亡枪族长；偷窃同样有后果。",
                summaryEn = "• Sells magic, charm, and heart items at steep discounts.\n• Every purchase adds +2.5 Curse on top of any curse the item itself carries.\n• Watch your total Curse to avoid summoning the Lord of the Jammed.",
                aliases = new string[] { "cursula", "cursemarket", "curceshop", "cursedshop", "npccurse" }
            },
            new NpcWikiEntry
            {
                id = "daisuke",
                title = "大佐",
                titleEn = "Daisuke",
                category = "模式NPC",
                categoryEn = "Mode NPC",
                summary = "• 裂隙右上付费（霸权信用点）开启挑战模式，为每间战斗房添加随机规则。\n• 费用仅作用于本轮探索，不会永久加属性；多次失败后开启费用会降低。\n• 通关挑战枪龙后可二次付费开启进阶挑战（无额外专属解锁）。",
                summaryEn = "• Spend Hegemony Credits in the Breach to enable Challenge Mode for the next run.\n• Adds random combat modifiers per room; cost drops after repeated attempts.\n• Double Challenge unlocks after beating Dragun (no extra unlock rewards).",
                aliases = new string[] { "daisuke" }
            },
            new NpcWikiEntry
            {
                id = "doug",
                title = "道格",
                titleEn = "Doug",
                category = "裂隙商人",
                categoryEn = "Breach Shop",
                summary = "• 裂隙下方用霸权信用点售卖永久装备解锁（非本轮现货，买完才进掉落池）。\n• 不会每次常驻营地：击败较深常规楼层首领后返回更容易见到他。\n• 必须把当前货架全部买空，下次才会刷新下一批；买完全部库存解锁镀金子弹。",
                summaryEn = "• Spends Hegemony Credits in the Breach for permanent unlocks (not immediate loadout).\n• Appears more often after defeating deeper chamber bosses.\n• Buy out his entire current stock to refresh the next batch; clearing all unlocks Gilded Bullets.",
                aliases = new string[] { "beetlemerchant", "doug", "beetle" }
            },
            new NpcWikiEntry
            {
                id = "dragunfirecultists",
                title = "龙焰教徒",
                titleEn = "Dragunfire Cultists",
                category = "隐藏房NPC",
                categoryEn = "Secret NPC",
                summary = "• 地牢本部罕见隐藏房中的友善教徒，围着装有「高龙枪之火」的特殊红箱。\n• 关键在正常开启宝箱完成解锁，切勿随手打碎宝箱否则无法解锁。\n• 彩虹模式下仍受普通箱规则影响，进房前注意留意箱子状态与拟身怪。",
                summaryEn = "• Rare Gungeon Proper secret room guarding the High Dragunfire chest.\n• Open the chest normally to unlock the gun—do not destroy it.\n• Beware Rainbow Mode restrictions or mimics.",
                aliases = new string[] { "dragunfirecultist", "highdragunfire", "dragunfire" }
            },
            new NpcWikiEntry
            {
                id = "drunkard",
                title = "醉汉",
                titleEn = "Drunkard",
                category = "裂隙NPC",
                categoryEn = "Breach NPC",
                summary = "• 裂隙左下角常驻角色，专门吐槽并评论你的首领击杀与探索里程碑。\n• 免费对话，不提供商店、治疗或任务；悲观讽刺台词不影响真实存档进度。",
                summaryEn = "• Permanent Breach resident who comments on your boss kills and milestones.\n• Flavor dialogue only—no shop, healing, or quests; sarcastic lines do not affect progress.",
                aliases = new string[] { "drunkard", "foyerdrunk", "drunk" }
            },
            new NpcWikiEntry
            {
                id = "empr0r",
                title = "EMP-R0R 机器皇帝",
                titleEn = "EMP-R0R",
                category = "剧情NPC",
                categoryEn = "Story NPC",
                summary = "• 机器人过去关卡中的剧情统筹者，负责交代背景并下达击败「最后的人类」的命令。\n• 不是隐藏首领，也无交易或宠物投喂功能，专心应对竞技场战斗即可。",
                summaryEn = "• Story figure in The Robot's Past who commands you to defeat the Last Human.\n• Not a fightable boss and offers no shop or pet interaction—focus on the arena fight.",
                aliases = new string[] { "empr0r", "empror", "robotemperor" }
            },
            new NpcWikiEntry
            {
                id = "flynt",
                title = "钥匙商人弗林特",
                titleEn = "Flynt",
                category = "钥匙商人",
                categoryEn = "Key Shop",
                summary = "• 地牢随机商店，只收钥匙不收弹壳，售卖宝箱、开锁与钥匙主题装备。\n• 选购前先权衡本层未开宝箱与隐藏层钥匙需求，不必见店必买。\n• 看清道具说明，区分「直接开锁」与「改变宝箱规则（如拟身怪项链）」。",
                summaryEn = "• Trades exclusively in Keys (not Shells) for chest and lock-themed gear.\n• Weigh his stock against unopened chests and secret-floor key needs first.\n• Read item effects carefully before spending scarce keys.",
                aliases = new string[] { "flynt", "keymerchant", "keyshop", "npckey" }
            },
            new NpcWikiEntry
            {
                id = "frifle",
                title = "弗莱福和格雷毛瑟",
                titleEn = "Frifle & Grey Mauser",
                category = "狩猎任务",
                categoryEn = "Hunt Quests",
                summary = "• 裂隙右下接取狩猎委托，击杀指定怪物后务必回来汇报领取信用点与装备解锁。\n• 狩猎进度跨轮保留；全部固定任务完成后转为只给信用点的随机重复任务。\n• 注意变体判定：分裂小史莱姆、冰箱铅处女、强化枪龙等不计入常规目标。",
                summaryEn = "• Breach hunting quests: defeat target enemies and return to claim credits & unlocks.\n• Progress persists across runs; repeatable bounties grant credits after fixed quests.\n• Watch variant rules: small split blobs and certain alt-variants do not count.",
                aliases = new string[] { "frifle", "mauser", "greymauser", "hunting" }
            },
            new NpcWikiEntry
            {
                id = "gunknights",
                title = "地牢守卫",
                titleEn = "Gunknights",
                category = "裂隙NPC",
                categoryEn = "Breach NPC",
                summary = "• 站在裂隙地牢入口旁提醒新手先去知识大厅完成基础教学。\n• 挡路仅是提示，仍可直接绕过进入地牢；不提供商店或随从服务。",
                summaryEn = "• Guards at the Breach entrance reminding new players to visit the Halls of Knowledge.\n• Advisory only—you can still enter the Gungeon directly; no shop or companion service.",
                aliases = new string[] { "gunknight", "foyerguard", "tutorialguard", "entranceguard", "npcguardian" }
            },
            new NpcWikiEntry
            {
                id = "gunslingking",
                title = "枪王与曼瑟万特斯",
                titleEn = "Gunsling King & Manservantes",
                category = "赌约NPC",
                categoryEn = "Wager NPC",
                summary = "• 付押金接受邻房挑战（无伤、不翻滚、指定枪械等），成功退押金并奖装备。\n• 失败没收押金且无奖励；禁翻滚不锁按键，联机时队友乱换枪也会导致失败。\n• 完成足够次数赌约后，回裂隙找枪王对话可解锁随从「猫头鹰」。",
                summaryEn = "• Pay a wager to clear the next combat room under a constraint for a gear reward.\n• Failing forfeits the deposit; in co-op, teammates breaking the gun rule also fails it.\n• Complete enough wagers and talk in the Breach to unlock the Owl.",
                aliases = new string[] { "gunslingking", "manservantes" }
            },
            new NpcWikiEntry
            {
                id = "ledgegoblin",
                title = "悬崖哥布林",
                titleEn = "Ledge Goblin",
                category = "裂隙任务",
                categoryEn = "Breach Quest",
                summary = "• 裂隙右下平台 NPC：与她身旁的头盔互动将其踢下深渊即可推进任务。\n• 每次踢落她会去更深楼层找头盔（正厅→矿井→空心层），需再次从牢房救回。\n• 累计救回并等她把头盔拴住后对话，可解锁「爆炸头盔」与霸权币。",
                summaryEn = "• Kick her helmet into the pit in the Breach to advance her rescue chain.\n• Each kick sends her to a deeper chamber cell (Proper -> Mine -> Hollow) to rescue again.\n• Finish the chain and talk once she tethers the helmet to unlock Blast Helmet.",
                aliases = new string[] { "ledgegoblin", "goblinhelmet" }
            },
            new NpcWikiEntry
            {
                id = "oldred",
                title = "老红",
                titleEn = "Old Red",
                category = "空响弹商人",
                categoryEn = "Blank Shop",
                summary = "• 地牢随机商人，用弹壳出售空响弹、护甲及空响弹护符/强化类装备。\n• 存档曾攒够空响弹后才出现牢房；不会在裂隙常驻开店。\n• 购买时注意区分一次性消耗品与强化空响弹效果的被动装备。",
                summaryEn = "• Dungeon merchant selling Blanks, Armor, Ammolets, and Blank-synergy items for Shells.\n• Does not stay in the Breach; check whether stock is consumable or passive.",
                aliases = new string[] { "oldred", "blankshop", "blankmerchant", "npcblank" }
            },
            new NpcWikiEntry
            {
                id = "oxcadence",
                title = "奥克斯与凯登丝",
                titleEn = "Ox & Cadence",
                category = "裂隙商店",
                categoryEn = "Breach Shop",
                summary = "• 裂隙采购部：找奥克斯花霸权信用点购买永久装备解锁（买空同排重载营地换新货）。\n• 替换手臂任务：击败枪龙后在女铁匠旁拿更换臂，刷本层敌人掉红气球逐层送回营地。\n• 运送途中慎用击退，拿气球/手臂的敌人掉坑会导致本层交付丢失；完成后解锁克隆人。",
                summaryEn = "• Spend Hegemony Credits with Ox to permanently unlock gear into the drop pool.\n• Buy out a shelf and reload the Breach to restock new items.\n• Replacement Arm quest: send the arm up floor by floor via red balloons to unlock Clone.",
                aliases = new string[] { "cadence", "npcox", "oxandcadence", "metashop", "metashopkeeper", "acquisition" }
            },
            new NpcWikiEntry
            {
                id = "patches",
                title = "帕奇丝与曼迪",
                titleEn = "Patches & Mendy",
                category = "治疗NPC",
                categoryEn = "Healer NPC",
                summary = "• 无需救援随机出现：残血时与右侧曼迪对话可免费回满红心（每遇限 1 次）。\n• 满血时不提供治疗，不能当作无限补给点；机器人会获得护甲/垃圾等替代奖励。\n• 联机异教徒也可接受治疗；治疗动画期间若被亡枪族长追击仍有危险。",
                summaryEn = "• Talk to Mendy on the right when injured to fully restore red hearts once for free.\n• Does not heal at full HP; The Robot receives armor, junk, or bottles instead.\n• Co-op Cultist can heal here too; not a safe haven from the Lord of the Jammed.",
                aliases = new string[] { "patches", "mendy", "npcdoctor", "doctor" }
            },
            new NpcWikiEntry
            {
                id = "goopton",
                title = "黏顿教授",
                titleEn = "Professor Goopton",
                category = "元素商人",
                categoryEn = "Goop Shop",
                summary = "• 专卖毒液、火焰、冰冻、黏液与生物主题装备，地牢标价通常比普通商店优惠。\n• 地牢里用弹壳买本轮现货；消费后还会进驻裂隙右上，改用霸权币卖永久解锁。\n• 外星文字不影响正常交易（持有海绵可看懂）；买前留意油/毒/水地形风险。",
                summaryEn = "• Sells liquid, goop, poison, fire, and status-themed gear at discounted Shell prices.\n• After buying in the Gungeon, he also opens a Breach shop for Hegemony unlocks.\n• Alien font does not block shopping (Sponge translates his dialogue).",
                aliases = new string[] { "goopton", "professorgoopton", "goopshop", "goopmerchant", "jellyfish" }
            },
            new NpcWikiEntry
            {
                id = "resrat",
                title = "机智大鼠",
                titleEn = "Resourceful Rat",
                category = "特殊NPC",
                categoryEn = "Special NPC",
                summary = "• 离开房间后会偷走地面留下的枪械、道具、护甲与战后弹药（血/钥匙/空响弹/精通弹不偷）。\n• 千万别把「抹杀过去的子弹」丢在地上；离房后立刻折返可吓退老鼠。\n• 走捷径开局时他会免费提供起始枪械，切勿对其偷窃否则加诅咒并终止领取。",
                summaryEn = "• Steals unattended guns, items, armor, and dropped ammo when you leave a room.\n• Never steals hearts, keys, blanks, or Master Rounds—but WILL steal the Past Bullet.\n• Offers free starter guns on Shortcut runs; do not steal from him.",
                aliases = new string[] { "resourcefulrat", "resrat", "ratmerchant", "ratshop", "npcrat" }
            },
            new NpcWikiEntry
            {
                id = "savebutton",
                title = "冷冻存档按钮",
                titleEn = "Save Button",
                category = "层间存档",
                categoryEn = "Floor Save",
                summary = "• 位于楼层电梯旁，用于层间暂停存档（不是随时记录当前房间的快捷存档）。\n• 对话选保存后，必须实际走进变色的冷冻出口才会存档并退回标题页。\n• 再次对话可取消恢复普通出口；老鼠关、研发部与首领连战不提供该按钮。",
                summaryEn = "• Found by floor exits to suspend your run between chambers.\n• After activating it, you must walk into the frozen exit to actually save and quit.\n• Talk again to cancel; unavailable in Rat Lair, R&G Dept, and Boss Rush.",
                aliases = new string[] { "savebutton", "cryobutton", "redbutton" }
            },
            new NpcWikiEntry
            {
                id = "sellcreep",
                title = "收购怪",
                titleEn = "Sell Creep",
                category = "回收/隐藏层",
                categoryEn = "Sell / Secret",
                summary = "• 把不需要的枪或道具扔到格栅上换取弹壳（被动可在地图界面丢弃；部分任务物不可卖）。\n• 第 4 层（空心层）专属房内，献售 1 个胜者之弹 + 2 件枪/道具可打开研发部入口。\n• 入口打开后收购点即关闭，建议先卖完多余装备再交胜者之弹。",
                summaryEn = "• Drop unwanted guns or items onto the grate for Shells (drop passives via map).\n• In Hollow's special room, sell 1 Master Round + 2 pickups to open R&G Dept.\n• Sell spare gear first—opening the grate closes the Sell Creep for that floor.",
                aliases = new string[] { "sellcreep", "sellcell", "pitdweller" }
            },
            new NpcWikiEntry
            {
                id = "sermanuel",
                title = "曼努埃尔爵士",
                titleEn = "Ser Manuel",
                category = "教学/任务",
                categoryEn = "Tutorial / Quest",
                summary = "• 知识大厅幽灵导师，完成基础教学并击败他可解锁「射豆枪」。\n• 用空响弹炸开教程裂墙找到老骑士头盔与盾，战后继续对话可开启布洛克纳复仇任务。\n• 击败布洛克纳后务必回来汇报解锁警徽与背弃者护罩；之后可能伪装成猫头鹰怪现身隐藏房。",
                summaryEn = "• Tutorial mentor in the Halls of Knowledge; finishing training unlocks the Pea Shooter.\n• Blank the secret tutorial wall for Old Knight gear, then talk after his duel to start Blockner's quest.\n• Return after defeating Blockner to claim your unlocks.",
                aliases = new string[] { "sermanuel", "monstermanuel", "manuel", "tutorialknight" }
            },
            new NpcWikiEntry
            {
                id = "shopkeep",
                title = "商店与贝洛",
                titleEn = "Bello (Shop)",
                category = "常规商店",
                categoryEn = "Main Shop",
                summary = "• 用弹壳购买本轮补给（心/护甲/钥匙/空响弹）及随机枪械道具，货架不会自动补货。\n• 严禁在店内开枪：先警告，继续开火会涨价、反击并永久关闭本轮后续常规商店。\n• 偷窃被抓也会逼走老板；第 2 层玻璃柜随进度售卖优良底漆或被咬的钥匙。",
                summaryEn = "• Spend Shells on hearts, armor, keys, blanks, and gear (stock does not auto-refill).\n• Do not fire inside: repeated shots raise prices, aggro Bello, and close future shops.\n• Chamber 2's glass case stocks the Prime Primer or Gnawed Key.",
                aliases = new string[] { "shopkeep", "bello", "shopkeeper" }
            },
            new NpcWikiEntry
            {
                id = "sorceress",
                title = "女巫",
                titleEn = "Sorceress",
                category = "模式NPC",
                categoryEn = "Mode NPC",
                summary = "• 裂隙右上付霸权币开启祝福模式：手持枪械会随伤害、击杀或空弹随机变形。\n• 拾取新枪会立刻触发随机换枪而非扩充库存；商店不卖枪、首领不掉信用点且封闭捷径。\n• 完成祝福模式通关可解锁「成长之枪」；祝福不会带进角色过去关卡。",
                summaryEn = "• Spend Hegemony Credits in the Breach to toggle Blessed Run (gun morphs randomly in combat).\n• Shops sell no guns, bosses drop no credits, and shortcuts close during a Blessed Run.\n• Clearing a Blessed Run unlocks Gunther.",
                aliases = new string[] { "sorceress", "blessing", "enchantress" }
            },
            new NpcWikiEntry
            {
                id = "synergrace",
                title = "协同师格蕾丝",
                titleEn = "Synergrace",
                category = "宝箱NPC",
                categoryEn = "Chest NPC",
                summary = "• 花费弹壳召唤 1 个协同宝箱，高概率开出与你现有装备触发协同的道具（不保底 100%）。\n• 反复消费可推进「强制锻炼器」解锁进度。\n• 彩虹模式下她召唤的协同箱仍受彩虹规则限制，不会掉常规装备，切勿白花钱。",
                summaryEn = "• Pay Shells to spawn a Synergy Chest likely (not guaranteed) to synergize with your gear.\n• Repeated purchases advance the Unlock for the Synergy chest item.\n• In Rainbow Mode her chest still yields nothing—save your Shells.",
                aliases = new string[] { "synergrace" }
            },
            new NpcWikiEntry
            {
                id = "tailor",
                title = "修补匠",
                titleEn = "Tailor",
                category = "捷径任务",
                categoryEn = "Shortcut Quest",
                summary = "• 负责修理各层电梯开通捷径，需先在正厅起点对话合作，再回裂隙推进。\n• 之后跳进各层入口电梯下方维修间按要求交付钥匙/弹壳/心/无伤弹等资源。\n• 修好一段后回营地确认领取解锁并开启下一段；规划好资源别提前花光。",
                summaryEn = "• Repairs chamber elevators to unlock floor shortcuts (talk in Proper, then in Breach).\n• Drop down the empty elevator shaft on each chamber to deliver his requested resources.\n• Return to the Breach after each completion to unlock rewards and start the next stage.",
                aliases = new string[] { "tailor", "sherpa", "shortcut", "tinker" }
            },
            new NpcWikiEntry
            {
                id = "lostadventurer",
                title = "迷路的冒险者",
                titleEn = "The Lost Adventurer",
                category = "探索任务",
                categoryEn = "Map Quest",
                summary = "• 探索完本层除首领房与普通隐藏房外的所有房间后，回来对话领取免费装备。\n• 捡到地图或全图揭示道具可直接完成；若本层有黑市则需连黑市一并探索。\n• 在全部 5 个主线楼层帮过他后，他会现身裂隙并解锁「亚瑟王的神剑」。",
                summaryEn = "• Map every normal room on the floor (boss & regular secret rooms excluded) for a free item.\n• Map pickups count immediately; Black Markets must still be visited if present.\n• Helping him on all 5 main chambers unlocks Excaliber in the Breach.",
                aliases = new string[] { "lostadventurer", "adventurer" }
            },
            new NpcWikiEntry
            {
                id = "tonic",
                title = "汤力水",
                titleEn = "Tonic",
                category = "模式NPC",
                categoryEn = "Mode NPC",
                summary = "• 裂隙右上免费开关极速模式（Turbo Mode），大幅加快角色与敌人整体战斗节奏。\n• 并非单方面加速玩家，弹幕与出手同样变快；不适应随时回营地关闭。\n• 霸权信用点极高时会触发高价换金色外观彩蛋（纯外观，无战斗加成）。",
                summaryEn = "• Toggles Turbo Mode for free in the Breach, speeding up both players and enemies.\n• Turn it off anytime in the Breach if bullet speeds feel too fast.\n• High Hegemony Credits unlock an optional golden cosmetic skin (no stat bonus).",
                aliases = new string[] { "tonic", "turbomode" }
            },
            new NpcWikiEntry
            {
                id = "trorc",
                title = "特洛",
                titleEn = "Trorc",
                category = "军火商人",
                categoryEn = "Arms Shop",
                summary = "• 专卖现代枪械、火箭筒、空袭、口粮等军用装备，地牢内用弹壳购本轮现货且更优惠。\n• 在地牢消费后进驻裂隙左下角，改用霸权信用点售卖永久装备解锁。\n• 注意区分进攻武器与控制/保命道具（如干扰手榴弹、口粮）；粗鲁台词不影响交易。",
                summaryEn = "• Sells modern firearms, rockets, airstrikes, and rations at discounted Shell prices.\n• After shopping in the Gungeon, opens a Breach stall for Hegemony Credit unlocks.\n• Gruff dialogue is just flavor—does not block purchases.",
                aliases = new string[] { "trorc", "truck", "armsmerchant" }
            },
            new NpcWikiEntry
            {
                id = "unionmimic",
                title = "宝箱怪工会代表",
                titleEn = "Union Mimic",
                category = "特殊NPC",
                categoryEn = "Special NPC",
                summary = "• 仅在携带拟身怪牙齿项链进入老鼠奖励房时出现，解释为何不能替换老鼠宝箱。\n• 纯规则说明与彩蛋角色，无法帮开锁也不可打醒，开箱仍需老鼠钥匙。",
                summaryEn = "• Appears in the Rat reward room when holding Mimic Tooth Necklace.\n• Explains why Rat Chests aren't Mimics; cannot be fought and won't unlock chests for you.",
                aliases = new string[] { "unionmimic", "mimicunion" }
            },
            new NpcWikiEntry
            {
                id = "vampire",
                title = "吸血鬼",
                titleEn = "Vampire",
                category = "交易NPC",
                categoryEn = "Trade NPC",
                summary = "• 主动卖血换弹壳（每次消耗半颗红心，可重复交易，报酬随楼层变化）。\n• 卖血不算普通受伤，不会打碎玻璃滚石，也不会重置节拍器连击。\n• 只收红心不收护甲，机器人无法交易；累计交易可推进「木棍」解锁。",
                summaryEn = "• Trade half a red heart for Shells (repeatable; payout scales by chamber).\n• Does not count as damage—won't break Glass Guon Stones or reset Metronome.\n• Accepts red hearts only (The Robot cannot trade); advances Wood Beam unlock.",
                aliases = new string[] { "vampire", "vamp" }
            },
            new NpcWikiEntry
            {
                id = "winchester",
                title = "温彻斯特",
                titleEn = "Winchester",
                category = "小游戏NPC",
                categoryEn = "Minigame NPC",
                summary = "• 付弹壳用奖品手枪打 4 个移动靶（善用反弹与挡板节奏），全中奖红/黑宝箱。\n• 严禁切其他枪或中途离房，否则立刻判负无奖励；飞行道具可越坑贴脸射击。\n• 完美过关推进「七叶幸运草」解锁；奖励宝箱仍可能是拟身怪，开箱前先确认。",
                summaryEn = "• Pay Shells to shoot 4 moving targets with the provided pistol; 4/4 awards Red/Black chest.\n• Switching guns or leaving cancels with no reward; flight lets you fly right up to targets.\n• Perfect clears unlock Seven-Leaf Clover; check the reward chest for Mimics.",
                aliases = new string[] { "winchester", "artfuldodger", "dodger" }
            },
            new NpcWikiEntry
            {
                id = "witches",
                title = "女巫团",
                titleEn = "Witches",
                category = "隐藏房NPC",
                categoryEn = "Secret NPC",
                summary = "• 隐藏房大锅 NPC（不同于裂隙女巫）：投入当前手持枪械，换取同品质或更高品质新枪。\n• 每次炼枪会附带额外诅咒，且同次遭遇不能无限重抽；务必先切到愿意放弃的枪。\n• 彩虹模式下仍可正常使用换枪，不受普通宝箱限制。",
                summaryEn = "• Secret room cauldron: toss your held gun in for a random gun of equal or higher tier.\n• Adds extra Curse and cannot be rerolled endlessly—switch to a spare gun first.\n• Still works normally during Rainbow Mode.",
                aliases = new string[] { "witch", "witches", "cauldron" }
            }
        };

        internal static string NormalizeName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            char[] buf = new char[raw.Length];
            int len = 0;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) buf[len++] = c;
                else if (c >= 'A' && c <= 'Z') buf[len++] = (char)(c + 32);
            }
            return new string(buf, 0, len);
        }

        internal static NpcWikiEntry FindById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < Entries.Length; i++)
            {
                if (Entries[i].id == id) return Entries[i];
            }
            return null;
        }

        // 优先命中更长的别名，避免短别名（例如 "ox" / "witch"）误抢长别名。
        internal static NpcWikiEntry FindByRawName(string rawName)
        {
            string normalized = NormalizeName(rawName);
            if (normalized.Length == 0) return null;
            NpcWikiEntry best = null;
            int bestLen = 0;
            for (int i = 0; i < Entries.Length; i++)
            {
                string[] aliases = Entries[i].aliases;
                if (aliases == null) continue;
                for (int j = 0; j < aliases.Length; j++)
                {
                    string alias = aliases[j];
                    if (string.IsNullOrEmpty(alias) || alias.Length <= bestLen) continue;
                    if (normalized.Contains(alias))
                    {
                        best = Entries[i];
                        bestLen = alias.Length;
                    }
                }
            }
            return best;
        }
    }
}
