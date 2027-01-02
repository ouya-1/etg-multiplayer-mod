using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly HashSet<RoomHandler> bossRewardRooms = new HashSet<RoomHandler>();
        private readonly HashSet<RoomHandler> adoptedSecretRooms = new HashSet<RoomHandler>();
        private struct SecretRoomSpawnRecord
        {
            public Vector2 position;
            public int pickupObjectId;
        }
        private readonly List<SecretRoomSpawnRecord> clientSecretRoomSpawns = new List<SecretRoomSpawnRecord>();
        private readonly HashSet<RoomHandler> clientSweptSecretRooms = new HashSet<RoomHandler>();
        private static readonly FieldInfo HealthPickedUpField = AccessTools.Field(typeof(HealthPickup), "m_pickedUp");
        private static readonly FieldInfo KeyPickedUpField = AccessTools.Field(typeof(KeyBulletPickup), "m_hasBeenPickedUp");
        private readonly HashSet<int> convertedBossPedestals = new HashSet<int>();
        private readonly Dictionary<string, Dictionary<int, int>> personalRewardRolls = new Dictionary<string, Dictionary<int, int>>();
        private readonly Dictionary<int, HashSet<int>> personalSlotSeenPickups = new Dictionary<int, HashSet<int>>();
        partial void CollectPersonalSlotOwnedIds(int slot, HashSet<int> owned);
        private long personalBossLootCreated;
        private long personalWorldLootCreated;

        // P2-5 (H4): a world-loot authoring template, kept so a participant that registers
        // AFTER the loot was authored still gets its own personal copy.  Before this only the
        // slots known at authoring time got a copy, so a late joiner's native drop was private
        // but had no netPickupsById entry - invisible to and unshareable by the team.
        private sealed class PersonalLootTemplate
        {
            public PickupState state;
            public PickupObject original;   // slot 0's live host pickup (never a late-join case)
            public string token;
            public Vector2 position;
            public bool bossReward;
            public RewardPedestal pedestal;
            public byte pedestalVariant;
            public float pedestalPlacementRetryAt;
            public RainbowLootGroup rainbowGroup;
            public LootData ratChestLoot;
            public Chest ratChestSource;
            public Dictionary<Guid, PickupState> ratRewards;
            public Dictionary<Guid, float> ratRollRetryAt;
            public int rewardQualityOverride = -1;
            public bool creatingCopy;
            public readonly HashSet<Guid> materializedOwners = new HashSet<Guid>();
        }

        private readonly List<PersonalLootTemplate> personalLootTemplates = new List<PersonalLootTemplate>();
        private readonly PersonalLootTemplateCountersCore personalLootCounters = new PersonalLootTemplateCountersCore();
        private const int PersonalLootTemplateCapacity = 256;
        private long personalLootBackfilled;
        private long personalLootTemplateDrops { get { return personalLootCounters.TemplateDrops; } }

        // Per-player independent reward rolls.  Deterministic per (session,
        // reward token, slot) so a re-publish or recovery replay never re-rolls;
        // only the host ever calls this because clients receive their own
        // owner-scoped definition through the existing pickup protocol.
        // The Boss Rush pedestal hook intercepts this three-argument settlement entry.
        private PickupState RollPersonalRewardState(PickupState original, int slot, string token)
        {
            return ResolvePersonalRewardState(original, slot, token, recordSeen: true);
        }

        private PickupState ResolvePersonalRewardState(PickupState original, int slot, string token, bool recordSeen,
            int qualityOverride = -1)
        {
            if (original == null || slot <= 0 || slot > MaxPeers) return original;
            // World consumables (hearts, keys, ammo, currency) are exact-copy
            // shares; only equipment kinds get an independent per-player draw.
            if (original.kind == 4) return original;
            if (original.pickupId == GlobalItemIds.Spice) return original;
            if (PersonalLootDedupRules.IsStackableExactCopyPassive(original.pickupId)) return original;
            if (PersonalLootDedupRules.IsRatChestExactCopyItem(original.pickupId)) return original;
            // 老板房的 **Master Round**（`Dungeon.BossMasteryTokenItemId`）不走个人重掷：
            // 原生 `RoomHandler.HandleBossClearReward`（`decompiled/Dungeonator/RoomHandler.cs:1431-1436`）
            // **只生成一个**共享基座、把 Master Round 作为其内容，而无伤判定是**房间级共享**的
            // `PlayerHasTakenDamageInThisRoom`（同文件 :1376）。按 `D23`/`D5`，条件满足时**每人各自结算
            // 自己那份** Master Round；若把它当作普通装备重掷，槽位 1..3 会拿到"同类别的另一个物品"，
            // 等于把 Master Round 悄悄判给主机。
            if (GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && original.pickupId == GameManager.Instance.Dungeon.BossMasteryTokenItemId) return original;
            Dictionary<int, int> rolled;
            if (!personalRewardRolls.TryGetValue(token, out rolled))
            {
                rolled = new Dictionary<int, int>();
                personalRewardRolls[token] = rolled;
            }
            int pickupId;
            if (!rolled.TryGetValue(slot, out pickupId))
            {
                pickupId = RollRewardPickupId(original, slot, token, rolled, qualityOverride);
                rolled[slot] = pickupId;
            }
            // An unopened chest reserves its own roll, but isn't yet part of the player's loot history.
            if (recordSeen && pickupId > 0)
            {
                HashSet<int> seenBySlot;
                if (!personalSlotSeenPickups.TryGetValue(slot, out seenBySlot))
                {
                    seenBySlot = new HashSet<int>();
                    personalSlotSeenPickups[slot] = seenBySlot;
                }
                if (seenBySlot.Count < 1024) seenBySlot.Add(pickupId);
            }
            if (pickupId == original.pickupId) return original;
            PickupObject template = PickupObjectDatabase.GetById(pickupId);
            if (template == null || EquipmentKind(template) != original.kind) return original;
            try
            {
                PickupState fresh = CapturePickupState(template);
                if (fresh != null) fresh.bonusCurse = original.bonusCurse;
                return fresh != null ? fresh : original;
            }
            catch (Exception e)
            {
                LogBoth("Personal reward roll fell back to the original: " + e.Message);
                return original;
            }
        }

        // Test entry: returns the rolled pickup id for a reward token without
        // exposing the private state type; replaying must return the same id.
        public int RollPersonalRewardIdForTest(int templateId, byte kind, int slot, string token)
        {
            PickupState original = new PickupState { pickupId = templateId, kind = kind };
            return RollPersonalRewardState(original, slot, token).pickupId;
        }

        private static bool RolledForAnySlot(Dictionary<int, int> rolled, int pickupId)
        {
            foreach (int value in rolled.Values)
                if (value == pickupId) return true;
            return false;
        }

        private int RollRewardPickupId(PickupState original, int slot, string token, Dictionary<int, int> rolled,
            int qualityOverride = -1)
        {
            PickupObject source = PickupObjectDatabase.GetById(original.pickupId);
            if (source == null || !PickupObjectDatabase.HasInstance) return original.pickupId;
            PickupObject.ItemQuality baseQuality = qualityOverride >= 0
                ? (PickupObject.ItemQuality)qualityOverride : source.quality;
            if (baseQuality == PickupObject.ItemQuality.SPECIAL
                || baseQuality == PickupObject.ItemQuality.EXCLUDED) return original.pickupId;
            int qualityValue = Mathf.Clamp((int)baseQuality, (int)PickupObject.ItemQuality.COMMON,
                (int)PickupObject.ItemQuality.S);
            unchecked
            {
                uint seed = sessionEpoch * 31u + (uint)slot * 7919u + (uint)Math.Abs(token.GetHashCode());
                System.Random random = new System.Random((int)(seed & 0x7fffffff));
                // Strict same-tier personal draw: a Black chest (S) always rolls S,
                // Red (A) always rolls A, Green (B) always rolls B, Blue (C) always rolls C,
                // Brown (D) always rolls D (never dipping into COMMON), etc.
                List<int> pool = new List<int>();
                List<int> freshPool = new List<int>();
                List<int> unowned = new List<int>();
                List<int> freshUnowned = new List<int>();
                List<int> unseenUnowned = new List<int>();
                List<int> freshUnseenUnowned = new List<int>();
                HashSet<int> owned = new HashSet<int>();
                CollectPersonalSlotOwnedIds(slot, owned);
                HashSet<int> seenBySlot;
                personalSlotSeenPickups.TryGetValue(slot, out seenBySlot);
                RewardManager rewards = GameManager.Instance.RewardManager;
                GenericLootTable table = original.kind == 1 ? rewards.GunsLootTable : rewards.ItemsLootTable;
                List<WeightedGameObject> compiled = table.GetCompiledRawItems();
                int activeQuality = qualityValue;
                foreach (WeightedGameObject entry in compiled)
                {
                    if (entry.weight <= 0f || entry.gameObject == null) continue;
                    PickupObject candidate = entry.gameObject.GetComponent<PickupObject>();
                    if (candidate == null || candidate.PickupObjectId < 0
                        || candidate.PickupObjectId > ushort.MaxValue) continue;
                    if (candidate.contentSource == ContentSource.EXCLUDED
                        || candidate is ContentTeaserGun || candidate is ContentTeaserItem) continue;
                    PickupObject.ItemQuality candidateQuality = candidate.quality;
                    if (candidate.PickupObjectId == GlobalItemIds.UnfinishedGun
                        && GameStatsManager.HasInstance && GameStatsManager.Instance != null
                        && GameStatsManager.Instance.GetFlag(GungeonFlags.ITEMSPECIFIC_AMMONOMICON_COMPLETE))
                    {
                        PickupObject finished = PickupObjectDatabase.GetById(GlobalItemIds.FinishedGun);
                        if (finished != null) candidate = finished;
                        else continue;
                    }
                    if (EquipmentKind(candidate) != original.kind) continue;
                    if (candidate is SpiceItem) continue;
                    if (candidateQuality == PickupObject.ItemQuality.EXCLUDED
                        || candidateQuality == PickupObject.ItemQuality.SPECIAL) continue;
                    if ((int)candidateQuality != activeQuality) continue;
                    EncounterTrackable trackable = candidate.GetComponent<EncounterTrackable>();
                    if (trackable != null && !trackable.PrerequisitesMet()) continue;
                    bool prerequisitesMet = true;
                    if (entry.additionalPrerequisites != null)
                        foreach (DungeonPrerequisite prerequisite in entry.additionalPrerequisites)
                            if (!prerequisite.CheckConditionsFulfilled())
                            {
                                prerequisitesMet = false;
                                break;
                            }
                    if (!prerequisitesMet) continue;
                    int candidateId = candidate.PickupObjectId;
                    bool stackable = PersonalLootDedupRules.IsStackableExactCopyPassive(candidateId);
                    bool isFresh = !RolledForAnySlot(rolled, candidateId);
                    bool isUnowned = stackable || !owned.Contains(candidateId);
                    bool isUnseen = stackable || seenBySlot == null || !seenBySlot.Contains(candidateId);
                    pool.Add(candidateId);
                    if (isFresh) freshPool.Add(candidateId);
                    if (isUnowned)
                    {
                        unowned.Add(candidateId);
                        if (isFresh) freshUnowned.Add(candidateId);
                        if (isUnseen)
                        {
                            unseenUnowned.Add(candidateId);
                            if (isFresh) freshUnseenUnowned.Add(candidateId);
                        }
                    }
                }
                List<int> selection = PersonalLootDedupRules.SelectCandidatePool(
                    freshUnseenUnowned, freshUnowned, unseenUnowned, unowned, freshPool, pool);
                if (selection == null || selection.Count == 0) return original.pickupId;
                return selection[random.Next(selection.Count)];
            }
        }

        // 安装期自证：每步一行，写文件而不是日志（安装期 LogBoth 不安全）。第一次调用时截断。
        private static int worldLootInstallLines;
        private static string WorldLootInstallFile()
        {
            try
            {
                return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(
                    UnityEngine.Application.dataPath), "etgm-worldloot-install.tsv");
            }
            catch (Exception) { return null; }
        }

        private static void InstallTrace(string line)
        {
            string file = WorldLootInstallFile();
            if (file == null || worldLootInstallLines > 200) return;
            worldLootInstallLines++;
            try { System.IO.File.AppendAllText(file, line + System.Environment.NewLine); }
            catch (Exception) { }
        }

        // 每个钩子单独包：装不上就记下来继续装后面的，不让整块安装静默中断（"金币钩子一个都没命中"
        // 这种症状正是整块中断的形状）。目标与钩子都在 try 内按名字解析——参数求值发生在 try 之外时，
        // 解析失败会连一行 ERR 都留不下（v1 实测就是这样）。
        private static void InstallPatch(Harmony harmony, string what, MethodInfo target,
            string prefixName, string postfixName)
        {
            try
            {
                if (target == null)
                {
                    InstallTrace("ERR " + what + ": target method not found");
                    return;
                }
                const BindingFlags any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                HarmonyMethod prefix = null, postfix = null;
                if (prefixName != null)
                {
                    MethodInfo m = typeof(EtgMultiplayerPlugin).GetMethod(prefixName, any);
                    if (m == null) { InstallTrace("ERR " + what + ": prefix " + prefixName + " missing"); return; }
                    prefix = new HarmonyMethod(m);
                }
                if (postfixName != null)
                {
                    MethodInfo m = typeof(EtgMultiplayerPlugin).GetMethod(postfixName, any);
                    if (m == null) { InstallTrace("ERR " + what + ": postfix " + postfixName + " missing"); return; }
                    postfix = new HarmonyMethod(m);
                }
                harmony.Patch(target, prefix: prefix, postfix: postfix);
                InstallTrace("OK " + what);
            }
            catch (Exception e)
            {
                InstallTrace("ERR " + what + ": " + e.GetType().Name + ": " + e.Message);
            }
        }

        private static void InstallPatch(Harmony harmony, string what, Type owner, string targetName,
            string prefixName, string postfixName)
        {
            MethodInfo target = null;
            try
            {
                target = owner != null && targetName != null ? AccessTools.Method(owner, targetName) : null;
            }
            catch (Exception e) { InstallTrace("ERR " + what + ": target resolve " + e.GetType().Name); return; }
            InstallPatch(harmony, what, target, prefixName, postfixName);
        }

        private void InstallWorldLootHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            worldLootInstallLines = -1;
            InstallTrace("---- install begin pid=" + System.Diagnostics.Process.GetCurrentProcess().Id);
            InstallPatch(harmony, "SpawnItem", typeof(LootEngine), "SpawnItem",
                null, "WorldLootSpawnPostfix");
            // Enemy shell drops do NOT go through SpawnItem: they come from
            // LootEngine.SpawnCurrency, whose coins are built by
            // SpawnManager.SpawnDebris and returned as void.  Snapshot-diffing
            // the live pickup set around the call cannot work here because the
            // 3-argument SpawnCurrency overload calls the 7-argument one, so
            // the inner call clears the outer snapshot and the outer postfix
            // then mistakes every nearby pickup for a fresh drop.  Instead the
            // SpawnCurrency entry points only raise a depth flag, and the
            // SpawnDebris postfix reports the exact objects they created.
            int currencyHooks = 0;
            foreach (MethodInfo method in typeof(LootEngine).GetMethods(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance))
            {
                if (method.Name != "SpawnCurrency" && method.Name != "SpawnCurrencyManual") continue;
                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length == 0 || parameters[0].ParameterType != typeof(Vector2)) continue;
                bool personal = method.Name == "SpawnCurrencyManual";
                string label = method.Name + (personal ? "/personal/" : "/") + parameters.Length + "/" + currencyHooks;
                try
                {
                    HarmonyMethod transpiler = (!personal && parameters.Length == 7)
                        ? new HarmonyMethod(hooks, "WorldRewardPassiveTranspiler")
                        : null;
                    harmony.Patch(method,
                        prefix: new HarmonyMethod(hooks.GetMethod(personal ? "PersonalCurrencySpawnPrefix" : "CurrencySpawnPrefix")),
                        transpiler: transpiler,
                        finalizer: new HarmonyMethod(hooks.GetMethod(personal ? "PersonalCurrencySpawnFinalizer" : "CurrencySpawnFinalizer")));
                    InstallTrace("OK " + label);
                }
                catch (Exception error)
                {
                    InstallTrace("ERR " + label + ": " + error.GetType().Name + ": " + error.Message);
                }
                currencyHooks++;
            }
            MethodInfo spawnDebris = AccessTools.Method(typeof(SpawnManager), "SpawnDebris",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) });
            InstallPatch(harmony, "SpawnDebris", spawnDebris,
                null, "CurrencyDebrisPostfix");
            // C1: ordinary enemy death rewards build their coins directly in
            // AIActor.HandleLootPinata -> SpawnManager.SpawnDebris without ever
            // entering LootEngine.SpawnCurrency, so the depth flag above missed
            // the most common source.  The source context (a re-entrant depth)
            // also covers boss coins and any other direct SpawnDebris path.
            // R10.3 (13.5 带掉落行, 真反例): 一次击杀掉出来的三枚币在权威端场上，而产品的金币钩子**一个都没
            // 命中**（`coins=` 计数为 0），三个接收端一件都看不到——说明这些币的生成路径既不是
            // `SpawnCurrency`/`HandleLootPinata`，也不经过 `SpawnManager.SpawnDebris`（Boss / 终点死亡
            // 控制器可以自己实例化）。观察点因此前移到"币真的出现在世界里"的那一刻：`CurrencyPickup.Start`。
            // `ObserveWorldCoin` 自带按 instance id / 已宣告 token 的去重与端侧分流（权威端登记、
            // 客户端宣告），所以多一条观察入口不会重复入账。
            // 池化/复用的币不会重跑 `Start`（本轮实测：三枚活的、已落地的币 `Start` 钩子一次都没触发，
            // 而它们确实在世界上）。所以观察入口挂在**每一次入世**都会发生的地方：
            //   * `DebrisObject.Trigger`：任何一次"把东西扔进世界"都会调用它（含池化对象复用）；
            //   * `CurrencyPickup.OnEnable`：对象被激活时（池化取出的另一条路径）。
            // `ObserveWorldCoin` 按 instance id 去重，多入口不会重复入账。
            int debrisTriggerHooks = 0;
            foreach (MethodInfo method in AccessTools.GetDeclaredMethods(typeof(DebrisObject)))
            {
                if (method.Name != "Trigger") continue;
                InstallPatch(harmony, "DebrisObject.Trigger/" + method.GetParameters().Length,
                    method, null, "DebrisTriggerPostfix");
                debrisTriggerHooks++;
            }
            // 本版没有 `CurrencyPickup.OnEnable`（AccessTools 会报一次"未找到"），所以激活入口不挂；
            // 入世入口是 `CurrencyPickup.Start`（新对象）与 `DebrisObject.Trigger`（每次扔进世界）。
            LogBoth("Coin entry hooks: debrisTrigger=" + debrisTriggerHooks);
            MethodInfo maybeRespawn = AccessTools.Method(typeof(DebrisObject), "MaybeRespawnIfImportant");
            if (maybeRespawn != null)
            {
                try
                {
                    harmony.Patch(maybeRespawn,
                        prefix: new HarmonyMethod(hooks.GetMethod("ClientDebrisRespawnPrefix")),
                        finalizer: new HarmonyMethod(hooks.GetMethod("ClientDebrisRespawnFinalizer")));
                    InstallTrace("OK DebrisObject.MaybeRespawnIfImportant");
                }
                catch (Exception error)
                {
                    InstallTrace("ERR DebrisObject.MaybeRespawnIfImportant: " + error.GetType().Name + ": " + error.Message);
                }
            }
            MethodInfo coinStart = AccessTools.Method(typeof(CurrencyPickup), "Start");
            if (coinStart != null)
            {
                InstallPatch(harmony, "CurrencyPickup.Start", coinStart,
                    null, "CoinStartPostfix");
            }
            else LogBoth("WorldLoot: CurrencyPickup.Start not found; coins outside the debris path stay unobserved");
            MethodInfo pinata = AccessTools.Method(typeof(AIActor), "HandleLootPinata");
            if (pinata != null)
            {
                harmony.Patch(pinata,
                    prefix: new HarmonyMethod(hooks.GetMethod("DeathRewardPrefix")),
                    transpiler: new HarmonyMethod(hooks.GetMethod("CoopBossRewardPlayerTranspiler")),
                    finalizer: new HarmonyMethod(hooks.GetMethod("DeathRewardFinalizer")));
                harmony.Patch(pinata, transpiler: new HarmonyMethod(hooks, "WorldRewardPassiveTranspiler"));
            }
            harmony.Patch(AccessTools.Method(typeof(AIActor), "HandleRewards"),
                transpiler: new HarmonyMethod(hooks.GetMethod("CoopBossRewardPlayerTranspiler")));
            // C2: networked team coins never take the native credit path; the
            // touch becomes a claim and the grant credits every wallet.
            MethodInfo currencyPickup = AccessTools.Method(typeof(CurrencyPickup), "Pickup");
            if (currencyPickup != null)
                InstallPatch(harmony, "CurrencyPickup.Pickup(prefix+postfix)", currencyPickup,
                    "CurrencyPickupPrefix", "CurrencyPickupPostfix");
            InstallPersonalLootDedupHooks(harmony);
            InstallTrace("---- install end lines=" + worldLootInstallLines);
            LogBoth("Currency drop hooks applied: " + currencyHooks + " LootEngine entry points, debris="
                + (spawnDebris != null) + ", pinata=" + (pinata != null) + ", pickupPrefix="
                + (currencyPickup != null) + ".");
            MethodInfo bossClear = AccessTools.Method(typeof(RoomHandler), "HandleBossClearReward");
            harmony.Patch(bossClear,
                prefix: new HarmonyMethod(hooks.GetMethod("BossRewardPrefix")),
                transpiler: new HarmonyMethod(hooks.GetMethod("CoopBossRewardPlayerTranspiler")));
            harmony.Patch(bossClear, transpiler: new HarmonyMethod(hooks, "BossRoomRewardTranspiler"));
            harmony.Patch(bossClear, transpiler: new HarmonyMethod(hooks, "BossRewardChestTranspiler"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(RewardPedestal), "SpawnBehavior_CR")),
                transpiler: new HarmonyMethod(hooks, "BossPedestalRevivalTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(PlayerController), "ResurrectFromBossKill"),
                transpiler: new HarmonyMethod(hooks, "BossResurrectionTranspiler"));
            harmony.Patch(typeof(RoomHandler).GetMethod("HandleRoomClearReward"),
                prefix: new HarmonyMethod(hooks.GetMethod("ClientWorldRewardGuard")),
                transpiler: new HarmonyMethod(hooks.GetMethod("RoomRewardCoolnessTranspiler")));
            harmony.Patch(AccessTools.Method(typeof(RoomHandler), "HandleRoomClearReward"),
                transpiler: new HarmonyMethod(hooks, "WorldRewardPassiveTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(RoomHandler), "HandleRoomClearReward"),
                transpiler: new HarmonyMethod(hooks, "RoomClearRewardChestTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(LootEngine), "DoAmmoClipCheck", new Type[] { typeof(float) }),
                transpiler: new HarmonyMethod(hooks, "RoomAmmoEligibilityTranspiler"));
            MethodInfo challengeFinalCleared = AccessTools.Method(typeof(ChallengeShrineController), "HandleFinalEnemiesCleared");
            if (challengeFinalCleared != null)
                harmony.Patch(challengeFinalCleared,
                    transpiler: new HarmonyMethod(hooks, "ChallengeShrineRewardChestTranspiler"));
            InstallPedestalHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(Chest), "HandleRainbowRunLootProcessing"),
                prefix: new HarmonyMethod(hooks, "RainbowLootProcessingPrefix"));
            harmony.Patch(AccessTools.Method(typeof(Chest), "PredictContents", new Type[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(hooks, "ChestPreviewPrefix"));
            harmony.Patch(typeof(RewardPedestal).GetMethod("MaybeBecomeMimic"),
                prefix: new HarmonyMethod(hooks.GetMethod("ConvertedPedestalMimicGuard")),
                postfix: new HarmonyMethod(hooks.GetMethod("BossPedestalContentsPostfix")));
            // P4-4（D34）：Mimic 判定改用四人 Curse 的**均值**（主机权威，客户端照旧只做视觉重放）。
            // 原版 `SharedDungeonSettings.RandomShouldBecomeMimic`/`RandomShouldBecomePedestalMimic`
            // 读的是 `PlayerStats.GetTotalCurse()`，在本 mod 拓扑下就是**主机自己**的 Curse；前缀用
            // 四人均值重掷，前提不满足/overrideChance 分支/非主机时原样交回原版。
            MethodInfo chestMimic = AccessTools.Method(typeof(SharedDungeonSettings), "RandomShouldBecomeMimic");
            if (chestMimic != null)
                harmony.Patch(chestMimic,
                    prefix: new HarmonyMethod(hooks.GetMethod("MimicChanceAverageCursePrefix")));
            MethodInfo pedestalMimic = AccessTools.Method(typeof(SharedDungeonSettings), "RandomShouldBecomePedestalMimic");
            if (pedestalMimic != null)
                harmony.Patch(pedestalMimic,
                    prefix: new HarmonyMethod(hooks.GetMethod("PedestalMimicChanceAverageCursePrefix")));
            // These native callers set consumed flags or Destroy after Pickup.
            // Arbitration must therefore happen before entering the caller.
            foreach (Type type in new Type[] { typeof(HealthPickup), typeof(FragileGunItemPiece) })
            {
                MethodInfo prePickup = AccessTools.Method(type, "PrePickupLogic");
                if (prePickup != null)
                    harmony.Patch(prePickup, prefix: new HarmonyMethod(hooks.GetMethod("WorldConsumableCollisionPrefix")));
            }
            foreach (Type type in new Type[] { typeof(KeyBulletPickup), typeof(CurrencyPickup) })
                harmony.Patch(AccessTools.Method(type, "OnPreCollision"),
                    prefix: new HarmonyMethod(hooks.GetMethod("WorldConsumableCollisionPrefix")));
            MethodInfo keyBulletUpdate = AccessTools.Method(typeof(KeyBulletPickup), "Update", Type.EmptyTypes);
            if (keyBulletUpdate != null)
                harmony.Patch(keyBulletUpdate, prefix: new HarmonyMethod(hooks.GetMethod("KeyBulletUpdatePrefix")));
            harmony.Patch(typeof(HealthPickup).GetMethod("Interact"),
                prefix: new HarmonyMethod(hooks.GetMethod("WorldHeartStoragePrefix")));
            MethodInfo dogDrop = AccessTools.Method(typeof(DogItemFindBehavior), "DelayedSpawnItem");
            harmony.Patch(dogDrop, postfix: new HarmonyMethod(hooks, "CaptureDogRoomClear"));
            harmony.Patch(AccessTools.EnumeratorMoveNext(dogDrop),
                transpiler: new HarmonyMethod(hooks, "OwnerRoomClearDropTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(SpawnItemOnRoomClearItem), "RoomCleared"),
                transpiler: new HarmonyMethod(hooks, "OwnerRoomClearDropTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(ShovelGunModifier), "HandleDig"),
                postfix: new HarmonyMethod(hooks, "OwnerDigPostfix"));
            harmony.Patch(AccessTools.Method(typeof(EmptyBottleItem), "ThrowContainedItem"),
                prefix: new HarmonyMethod(hooks, "BottleThrowPrefix"), finalizer: new HarmonyMethod(hooks, "BottleThrowFinalizer"));
            InstallPatch(harmony, "PuzzleBoxItem.Open", typeof(PuzzleBoxItem), "Open",
                null, "PuzzleBoxRewardPostfix");
        }

        public static bool KeyBulletUpdatePrefix(KeyBulletPickup __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || !__instance.IsRatKey) return true;
            if (plugin.ClientRecoveryBlocked || plugin.CheckpointLocalBlocked) return false;
            return true;
        }

        private sealed class OwnerRoomClear
        {
            public RoomHandler room;
            public Guid participant;
            public byte stamp;
            public uint firstSequence;
            public float until;
            public readonly HashSet<int> held = new HashSet<int>();
            public readonly HashSet<int> awarded = new HashSet<int>();
        }

        private readonly List<OwnerRoomClear> recentOwnerClears = new List<OwnerRoomClear>();

        public static bool ClientWorldRewardGuard(RoomHandler __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient;
        }

        private void RecordRoomClearOwners(RoomHandler room, byte stamp, uint firstSequence)
        {
            float now = Time.unscaledTime;
            for (int index = recentOwnerClears.Count - 1; index >= 0; index--)
            {
                OwnerRoomClear previous = recentOwnerClears[index];
                if (previous.until <= now || previous.room == room) recentOwnerClears.RemoveAt(index);
            }
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                if ((stamp & (1 << slot)) == 0) continue;
                OwnerRoomClear clear = new OwnerRoomClear { room = room, until = now + PickupWaitTtl,
                    participant = ParticipantForSlot(slot), stamp = stamp, firstSequence = firstSequence };
                CollectPersonalSlotOwnedIds(slot, clear.held);
                recentOwnerClears.Add(clear);
            }
        }

        private const int CompanionClearDrop = -1678002;
        private const int PassiveClearDrop = -1678003;
        private const int ShovelDrop = -1678004;
        private const int BottleReturn = -1678005;
        private const int DispenserReturn = -1678006;
        private const int NpcPersonalKeyDrop = -1678007;

        private Gun diggingGun;
        private EmptyBottleItem throwingBottle;
        private readonly Dictionary<EmptyBottleItem, uint> dispenserBottles = new Dictionary<EmptyBottleItem, uint>();
        private sealed class DigBudget
        {
            public Guid run;
            public uint? pose;
            public RoomHandler lastGoodRoom;
            public int used;
        }
        private readonly Dictionary<Guid, DigBudget> digBudgets = new Dictionary<Guid, DigBudget>();

        private static void OwnerDigPostfix(Gun __0, ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || __0 == null || __0.PickupObjectId != 550
                || __0.ClipShotsRemaining != 0 || __0.CurrentOwner != GameManager.Instance.PrimaryPlayer) return;
            __result = plugin.ObserveDig(__result, __0);
        }

        private IEnumerator ObserveDig(IEnumerator original, Gun gun)
        {
            while (true)
            {
                diggingGun = gun;
                bool running;
                try { running = original.MoveNext(); }
                finally { diggingGun = null; }
                if (!running) yield break;
                yield return original.Current;
            }
        }

        private static void BottleThrowPrefix(EmptyBottleItem __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && __0 == GameManager.Instance.PrimaryPlayer
                && __0.activeItems.Contains(__instance)) plugin.throwingBottle = __instance;
        }

        private static void BottleThrowFinalizer(EmptyBottleItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.throwingBottle != __instance) return;
            plugin.throwingBottle = null;
            plugin.dispenserBottles.Remove(__instance);
            plugin.sharedKeysLocalState.sharedKeyBottles.Remove(__instance);
        }

        private bool RegisterGeneratedLoot(PickupObject pickup, DebrisObject debris)
        {
            if (throwingBottle == null && diggingGun == null) return false;
            PickupState request = new PickupState { pickupId = pickup.PickupObjectId, kind = EquipmentKind(pickup) };
            if (throwingBottle != null)
            {
                EmptyBottleItem.EmptyBottleContents contents = GroundBottleContents(pickup);
                if (contents != throwingBottle.Contents || !SharedKeyBottleBook.Returnable((int)contents)) return false;
                SharedKeyPacket receipt;
                bool tracked = sharedKeysLocalState.sharedKeyBottles.TryGetValue(throwingBottle, out receipt);
                if (!IsClient)
                {
                    if (tracked) sharedKeysLocalState.sharedKeyBottleBook.Retire(receipt.TargetId);
                    RegisterOwnedHostPickup(request.pickupId, pickup, participantId);
                    return true;
                }
                uint transaction;
                if (tracked)
                {
                    request.extra.Add(BottleReturn);
                    request.extra.Add((int)(receipt.TargetId >> 32));
                    request.extra.Add((int)receipt.TargetId);
                }
                else if (dispenserBottles.TryGetValue(throwingBottle, out transaction))
                {
                    request.extra.Add(DispenserReturn);
                    request.extra.Add(unchecked((int)transaction));
                }
                else return false;
            }
            else
            {
                if (diggingGun.CurrentOwner != GameManager.Instance.PrimaryPlayer || request.kind != 4) return false;
                request.extra.Add(ShovelDrop);
                request.extra.Add(diggingGun.GetComponent<ShovelGunModifier>().m_goodDigsUsed);
            }
            if (clientGameplayReadiness != ClientGameplayReadiness.Ready || mySlot == 0 || !CanAdmitLocalPickupDrop()) return false;
            QueueOwnerLootDrop(request, pickup.transform.position);
            DestroyGroundPickup(pickup, "owner-generated", debris);
            return true;
        }

        private bool ResolveGeneratedLoot(Peer peer, PickupState request, int source, PickupObject reward, Vector2 position,
            out PickupState state, out Guid owner, out Action commit)
        {
            state = null;
            commit = null;
            owner = peer.participantId;
            Vector2 holder;
            int slot = peer.assignedSlot;
            RoomHandler room = position.GetAbsoluteRoom();
            PlayerVitals vitals;
            if (peer.recoveryRequired || peer.loadedFloor != hostFloorCounter || room == null || !TryCoopPosition(slot, out holder)
                || !playerVitals.TryGetValue(slot, out vitals) || (vitals.flags & 1) != 0 || Time.unscaledTime - vitals.lastPacket > 3f
                || holder.GetAbsoluteRoom() != room || (position - holder).sqrMagnitude > 25f) return false;
            if (request.kind != 4 || reward is CurrencyPickup || reward is NPCCellKeyItem
                || request.extra.Count < 2 || !(request.extra[1] is int)) return true;
            int value = (int)request.extra[1];
            if (source == NpcPersonalKeyDrop)
            {
                if ((position - holder).sqrMagnitude > 9f) return false;
                if (request.extra.Count != 2 || !IsOrdinarySharedKey(reward)
                    || request.clip != ((KeyBulletPickup)reward).numberKeyBullets
                    || value != NetworkRoomKey(room.area.basePosition)) return true;
                if (room.IsWinchesterArcadeRoom)
                {
                    // A new operation cannot redeem the same player's arcade prize again.
                    Dictionary<int, int> claimed = dropReceiptWindows[owner].winchesterKeyFloors;
                    int floor;
                    if (claimed.TryGetValue(value, out floor) && floor == hostFloorCounter) return true;
                    commit = delegate { claimed[value] = hostFloorCounter; };
                }
                else if (!HasNpcPersonalKeySource(room, vitals.equipText)) return false;
            }
            else if (source == ShovelDrop)
            {
                Peer remote;
                RemoteGunVfxLease lease;
                if (!remotePlayers.TryGetValue(slot, out remote) || remote.remoteGunId != 550
                    || !weaponsState.remoteGunVfxLeases.TryGetValue(slot, out lease) || !lease.lastReloadSceneDigPoseSequence.HasValue) return false;
                ShovelGunModifier shovel = PickupObjectDatabase.GetById(550).GetComponent<ShovelGunModifier>();
                bool synergy = RemoteHasLoadoutSynergy(slot, CustomSynergyType.TWO_KINDS_OF_PEOPLE);
                DigBudget budget;
                if (!digBudgets.TryGetValue(owner, out budget) || budget.run != sharedKeyRun)
                    digBudgets[owner] = budget = new DigBudget { run = sharedKeyRun };
                if (budget.pose == lease.lastReloadSceneDigPoseSequence) return true;
                int limit = shovel.NumberOfGoodDigs + (synergy ? shovel.NumberOfGoodDigsAddedBySynergy : 0);
                if (value < budget.used || value > limit || request.extra.Count != 2) return true;
                bool good = value > budget.used;
                if (good && budget.lastGoodRoom == room) return true;
                GenericLootTable table = good ? (synergy ? shovel.SynergyGoodDigLootTable : shovel.GoodDigLootTable)
                    : (synergy ? shovel.SynergyBadDigLootTable : shovel.BadDigLootTable);
                bool listed = false;
                foreach (WeightedGameObject entry in table.GetCompiledRawItems())
                    if (entry.weight > 0 && entry.gameObject == reward.gameObject) { listed = true; break; }
                if (!listed) return true;
                commit = delegate {
                    budget.pose = lease.lastReloadSceneDigPoseSequence;
                    budget.used = value;
                    if (good) budget.lastGoodRoom = room;
                };
                if (IsOrdinarySharedKey(reward)) owner = Guid.Empty;
            }
            else
            {
                EmptyBottleItem.EmptyBottleContents contents = GroundBottleContents(reward);
                if (!SharedKeyBottleBook.Returnable((int)contents)) return true;
                if (string.IsNullOrEmpty(vitals.equipText) || Array.IndexOf(vitals.equipText.Split(','), "558") < 0) return false;
                if (source == BottleReturn)
                {
                    if (request.extra.Count != 3 || !(request.extra[2] is int)) return true;
                    long original = SharedKeyBottleBook.Source(value, (int)request.extra[2]);
                    if (!sharedKeysLocalState.sharedKeyBottleBook.CanReturn(original, peer.participantId, (ushort)contents)) return true;
                    commit = delegate { sharedKeysLocalState.sharedKeyBottleBook.Retire(original); };
                }
                else
                {
                    HealthPickup heart = reward as HealthPickup;
                    if (source != DispenserReturn || request.extra.Count != 2 || heart == null || !HeartStorageOn()) return true;
                    Dictionary<uint, int> ledger = HeartLedger(peer, currentEnvelopeBinding);
                    uint last = unchecked((uint)value);
                    int result;
                    if (ledger == null || !ledger.TryGetValue(last, out result)) return false;
                    if (result != HeartDropPaid) return true;
                    if (heart.healAmount == 1f)
                    {
                        if (!ledger.TryGetValue(last - 1, out result)) return false;
                        if (result != HeartDropPaid) return true;
                    }
                    commit = delegate {
                        if (heart.healAmount == 1f) ledger[last - 1] = 0;
                        ledger[last] = 0;
                    };
                }
            }
            state = CapturePickupState(reward);
            return true;
        }

        private sealed class OwnerRoomClearDrop
        {
            public int operation;
            public PickupObject personalKey;
            public byte[] packet;
            public PickupWait retry;
        }

        private readonly List<OwnerRoomClearDrop> pendingRoomClearDrops = new List<OwnerRoomClearDrop>();

        private static void CaptureDogRoomClear(ref IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.notifyingRoomClear != null)
                __result = plugin.RunDogRoomClear(__result, plugin.notifyingRoomClear);
        }

        private IEnumerator RunDogRoomClear(IEnumerator routine, NetworkRoom source)
        {
            while (true)
            {
                NetworkRoom previous = notifyingRoomClear;
                notifyingRoomClear = source;
                try { if (!routine.MoveNext()) yield break; }
                finally { notifyingRoomClear = previous; }
                yield return routine.Current;
            }
        }

        private static IEnumerable<CodeInstruction> OwnerRoomClearDropTranspiler(
            IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            MethodInfo spawn = AccessTools.Method(typeof(LootEngine), "SpawnItem");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SpawnOwnerRoomClearDrop");
            int source = __originalMethod.DeclaringType == typeof(SpawnItemOnRoomClearItem)
                ? PassiveClearDrop : CompanionClearDrop;
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(spawn))
                {
                    instruction.opcode = OpCodes.Ldc_I4;
                    instruction.operand = source;
                    yield return instruction;
                    yield return new CodeInstruction(OpCodes.Call, replacement);
                }
                else yield return instruction;
            }
        }

        private static DebrisObject SpawnOwnerRoomClearDrop(GameObject item, Vector3 position, Vector2 direction,
            float force, bool invalidUntilGrounded, bool doDefaultItemPoof, bool disableHeightBoost, int source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            PickupObject pickup = item != null ? item.GetComponent<PickupObject>() : null;
            byte kind = EquipmentKind(pickup);
            if (plugin == null || !plugin.sessionStarted || !plugin.IsClient || kind == 0 || pickup is CurrencyPickup)
                return LootEngine.SpawnItem(item, position, direction, force,
                    invalidUntilGrounded, doDefaultItemPoof, disableHeightBoost);

            if (plugin.clientGameplayReadiness != ClientGameplayReadiness.Ready || plugin.mySlot == 0
                || !plugin.CanAdmitLocalPickupDrop()) return null;
            RoomHandler room = position.GetAbsoluteRoom();
            NetworkRoom snapshot = plugin.notifyingRoomClear;
            if (room == null || snapshot == null || NetworkRoomKey(room.area.basePosition) != NetworkRoomKey(snapshot.origin)
                || RoomCombatPending(snapshot)) return null;
            PickupState request = new PickupState { pickupId = pickup.PickupObjectId, kind = kind };
            request.extra.Add(source);
            plugin.QueueOwnerLootDrop(request, position, snapshot);
            return null;
        }

        private const byte EnvironmentRoomClearDrop = 25;
        private NetworkRoom incomingRoomClear;

        private void HandleRoomClearDrop(byte[] packet, Peer peer)
        {
            if (packet[5] != peer.assignedSlot || packet[6] < 1 || packet[6] > 4
                || currentEnvelopeBinding == 0 || currentEnvelopeBinding != peer.originBinding) return;
            int source = BitConverter.ToInt32(packet, 28);
            if (source != CompanionClearDrop && source != PassiveClearDrop) return;
            int id = pickupWireMap.FromWirePickupId(BitConverter.ToUInt16(packet, 26));
            if (id < 0) return;
            int operation = BitConverter.ToInt32(packet, 8);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            PickupState request = new PickupState { pickupId = id, kind = packet[6] };
            request.extra.Add(source);
            byte[] drop = BuildPickupMessage(MsgPickupDrop, operation, request, position, peer.participantId, packet[5]);
            if (drop == null) return;
            PickupWireBytes.Write(drop, 5, (ushort)hostFloorCounter);
            incomingRoomClear = new NetworkRoom { sequence = BitConverter.ToUInt32(packet, 12), clearStamp = packet[24],
                origin = new IntVector2(BitConverter.ToInt16(packet, 32), BitConverter.ToInt16(packet, 34)) };
            try { HandlePickupDrop(drop, peer.handle); }
            finally { incomingRoomClear = null; }
        }

        private void QueueOwnerLootDrop(PickupState request, Vector2 position, NetworkRoom clear = null,
            KeyBulletPickup personalKey = null, int keyOperation = 0)
        {
            int operation = personalKey != null ? keyOperation : nextDropId;
            byte[] packet;
            if (clear == null)
            {
                packet = BuildPickupMessage(MsgPickupDrop, operation, request, position, participantId, mySlot);
                if (packet == null) return;
                PickupWireBytes.Write(packet, 5, (ushort)myFloor);
            }
            else
            {
                int wireId = pickupWireMap.ToWirePickupId(request.pickupId);
                if (wireId < 0) return;
                packet = new byte[EnvironmentPacketSize];
                PickupWireBytes.Write(packet, 0, unchecked((int)Magic));
                packet[4] = MsgEnvironmentState;
                packet[5] = mySlot;
                packet[6] = request.kind;
                packet[7] = ProtocolRevision;
                PickupWireBytes.Write(packet, 8, operation);
                PickupWireBytes.Write(packet, 12, unchecked((int)clear.sequence));
                PickupWireBytes.Write(packet, 16, position.x);
                PickupWireBytes.Write(packet, 20, position.y);
                packet[24] = clear.clearStamp;
                packet[25] = EnvironmentRoomClearDrop;
                PickupWireBytes.Write(packet, 26, (ushort)wireId);
                PickupWireBytes.Write(packet, 28, (int)request.extra[0]);
                PickupWireBytes.Write(packet, 32, (ushort)clear.origin.x);
                PickupWireBytes.Write(packet, 34, (ushort)clear.origin.y);
            }
            if (personalKey == null) pickupGrantAndIdentity.CommitPreparedDrop();
            OwnerRoomClearDrop drop = new OwnerRoomClearDrop { operation = operation, packet = packet, personalKey = personalKey };
            float now = Time.unscaledTime;
            drop.retry.until = now + PickupWaitTtl;
            drop.retry.Retry(now, PickupSpawnRetryLimit);
            pendingRoomClearDrops.Add(drop);
            if (clear != null) SendWorldPacket(packet, manualPeer);
            else SendRunPacket(packet, manualPeer);
        }

        private void RetryOwnerRoomClearDrops()
        {
            for (int index = pendingRoomClearDrops.Count - 1; index >= 0; index--)
            {
                OwnerRoomClearDrop drop = pendingRoomClearDrops[index];
                float now = Time.unscaledTime;
                if (now >= drop.retry.until)
                {
                    LogBoth("Owner loot drop timed out operation=" + drop.operation);
                    pendingRoomClearDrops.RemoveAt(index);
                    continue;
                }
                if (now < drop.retry.due) continue;
                drop.retry.Retry(now, PickupSpawnRetryLimit);
                if (drop.packet[4] == MsgEnvironmentState) SendWorldPacket(drop.packet, manualPeer);
                else SendRunPacket(drop.packet, manualPeer);
            }
        }

        private bool ResolveOwnerRoomClearDrop(Peer peer, int source, PickupObject reward, Vector2 position,
            out PickupState state, out Guid owner)
        {
            state = null;
            owner = peer.participantId;
            RoomHandler room = position.GetAbsoluteRoom();
            NetworkRoom sourceRoom = incomingRoomClear;
            if (reward is CurrencyPickup || reward is NPCCellKeyItem || room == null || sourceRoom == null
                || NetworkRoomKey(sourceRoom.origin) != NetworkRoomKey(room.area.basePosition)) return true;
            byte doors;
            if (!IsNetworkRoomAuthoritativelyCleared(room)
                || (remoteEntryDoorRevisions.TryGetValue(room, out doors) && (doors & 1) != 0)) return false;
            foreach (OwnerRoomClear clear in recentOwnerClears)
            {
                if (clear.room != room || clear.participant != peer.participantId || clear.until <= Time.unscaledTime) continue;
                if (sourceRoom.clearStamp != clear.stamp || unchecked((int)(sourceRoom.sequence - clear.firstSequence)) < 0) return true;
                CollectPersonalSlotOwnedIds(peer.assignedSlot, clear.held);
                foreach (int itemId in clear.held)
                {
                    if (!MatchesRoomClearReward(PickupObjectDatabase.GetById(itemId), source, reward)) continue;
                    if (!clear.awarded.Add(itemId)) return true;
                    state = CapturePickupState(reward);
                    if (IsOrdinarySharedKey(reward)) owner = Guid.Empty;
                    return true;
                }
            }
            return false;
        }

        private static bool MatchesRoomClearReward(PickupObject item, int source, PickupObject reward)
        {
            if (source == PassiveClearDrop)
            {
                SpawnItemOnRoomClearItem passive = item as SpawnItemOnRoomClearItem;
                return passive != null && passive.spawnItemId == reward.PickupObjectId;
            }
            CompanionItem companion = item as CompanionItem;
            if (companion == null || string.IsNullOrEmpty(companion.CompanionGuid)) return false;
            AIActor prefab = EnemyDatabase.GetOrLoadByGuid(companion.CompanionGuid);
            DogItemFindBehavior find = prefab == null ? null
                : EnemyFormReplication.FindBehavior<DogItemFindBehavior>(prefab.behaviorSpeculator);
            if (find == null || find.ItemFindLootTable == null) return false;
            foreach (WeightedGameObject entry in find.ItemFindLootTable.GetCompiledRawItems())
                if (entry.weight > 0f && entry.gameObject == reward.gameObject) return true;
            return false;
        }

        public static bool WorldRewardPassiveFlag(Type flagType)
        {
            bool held = PassiveItem.IsFlagSetAtAll(flagType);
            EtgMultiplayerPlugin plugin = Instance;
            if (held || plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.IsClient) return held;
            HashSet<int> owned = flagType == typeof(ChamberOfEvilItem) ? new HashSet<int>() : null;
            foreach (Peer peer in plugin.peers.Values)
            {
                if (peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout || peer.recoveryRequired || peer.transportRecoveryPending) continue;
                if ((flagType == typeof(AmazingChestAheadItem) && peer.hasChestFriendship)
                    || (flagType == typeof(BankBagItem) && peer.hasBankBag)) return true;
                if (owned != null && !peer.hostResumeRequired) plugin.CollectPersonalSlotOwnedIds(peer.assignedSlot, owned);
            }
            if (owned != null)
                foreach (int id in owned)
                    if (PickupObjectDatabase.GetById(id) is ChamberOfEvilItem) return true;
            return false;
        }

        public static IEnumerable<CodeInstruction> WorldRewardPassiveTranspiler(
            IEnumerable<CodeInstruction> original, MethodBase __originalMethod)
        {
            MethodInfo getter = AccessTools.Method(typeof(PassiveItem), "IsFlagSetAtAll");
            MethodInfo typeFromHandle = AccessTools.Method(typeof(Type), "GetTypeFromHandle");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "WorldRewardPassiveFlag");
            List<CodeInstruction> instructions = new List<CodeInstruction>(original);
            for (int index = 2; index < instructions.Count; index++)
            {
                if (instructions[index].Calls(getter) && instructions[index - 1].Calls(typeFromHandle)
                    && instructions[index - 2].opcode == OpCodes.Ldtoken)
                {
                    Type operandType = instructions[index - 2].operand as Type;
                    if (operandType != null
                        && (typeof(BankBagItem).IsAssignableFrom(operandType)
                            || typeof(AmazingChestAheadItem).IsAssignableFrom(operandType)
                            || operandType == typeof(ChamberOfEvilItem)))
                    {
                        instructions[index].operand = replacement;
                    }
                }
            }
            return instructions;
        }

        // Seed only the native eligibility accumulator; the original loop can still set it to one.
        // Chance modifiers, null-AllPlayers behavior and Unity's single roll stay in LootEngine.
        public static IEnumerable<CodeInstruction> RoomAmmoEligibilityTranspiler(IEnumerable<CodeInstruction> original)
        {
            List<CodeInstruction> code = new List<CodeInstruction>(original);
            MethodInfo players = AccessTools.PropertyGetter(typeof(GameManager), "AllPlayers");
            for (int i = 2; i < code.Count; i++)
                if (code[i - 2].Calls(players)
                    && (code[i - 1].opcode == OpCodes.Brfalse || code[i - 1].opcode == OpCodes.Brfalse_S)
                    && code[i].opcode == OpCodes.Ldc_R4 && (float)code[i].operand == 0f)
                {
                    code[i].opcode = OpCodes.Call;
                    code[i].operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RemoteAmmoEligibility");
                    return code;
                }
            throw new InvalidOperationException("DoAmmoClipCheck(float): finite-ammo accumulator not found");
        }

        public static float RemoteAmmoEligibility()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.IsClient) return 0f;
            foreach (Peer peer in plugin.peers.Values)
            {
                PlayerVitals vitals;
                if (peer.assignedSlot > 0 && peer.lastRx < PeerTimeout && !peer.recoveryRequired
                    && !peer.hostResumeRequired && !peer.transportRecoveryPending
                    && plugin.playerVitals.TryGetValue(peer.assignedSlot, out vitals)
                    && vitals.hasFiniteAmmoGun && Time.unscaledTime - vitals.lastPacket <= 3f)
                    return 1f;
            }
            return 0f;
        }

        public static float RoomRewardCoolness(PlayerStats stats, PlayerStats.StatType stat)
        {
            float value = stats.GetStatValue(stat);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.IsClient
                || stats != GameManager.Instance.PrimaryPlayer.stats) return value;
            for (int slot = 1; slot <= MaxPeers; slot++)
            {
                if (!plugin.CoopSlotConnected(slot)) continue;
                if (stat == PlayerStats.StatType.Curse)
                {
                    PlayerVitals vitals;
                    if (plugin.playerVitals.TryGetValue(slot, out vitals) && vitals != null)
                        value += vitals.roomRewardCurse;
                }
                else
                {
                    float[] values = plugin.statsTable.ValuesFor(slot);
                    if (values != null) value += values[4];
                }
            }
            return value;
        }

        public static IEnumerable<CodeInstruction> RoomRewardCoolnessTranspiler(
            IEnumerable<CodeInstruction> original)
        {
            MethodInfo getter = AccessTools.Method(typeof(PlayerStats), "GetStatValue");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RoomRewardCoolness");
            List<CodeInstruction> instructions = new List<CodeInstruction>(original);
            for (int index = 1; index < instructions.Count; index++)
                if (instructions[index].Calls(getter) && (instructions[index - 1].opcode == OpCodes.Ldc_I4_4
                    || (instructions[index - 1].opcode == OpCodes.Ldc_I4_S
                        && Convert.ToInt32(instructions[index - 1].operand) == (int)PlayerStats.StatType.Curse)))
                {
                    instructions[index].opcode = OpCodes.Call;
                    instructions[index].operand = replacement;
                }
            return instructions;
        }

        public static IEnumerable<CodeInstruction> RoomClearRewardChestTranspiler(
            IEnumerable<CodeInstruction> original)
        {
            MethodInfo spawn = AccessTools.Method(typeof(RoomHandler), "SpawnRoomRewardChest",
                new Type[] { typeof(WeightedGameObjectCollection), typeof(IntVector2) });
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RoomClearRewardChestSpawn");
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (copy.Calls(spawn))
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = replacement;
                }
                yield return copy;
            }
        }

        public static Chest RoomClearRewardChestSpawn(RoomHandler room, WeightedGameObjectCollection chestCollection, IntVector2 pos)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || room == null)
                return room == null ? null : room.SpawnRoomRewardChest(chestCollection, pos);
            EtgMultiplayerShrineChestCaptureCore capture = plugin.shrineChestCapture;
            bool previousAuthoring = capture.IsAuthoring;
            byte previousPrefab = capture.PrefabKind;
            capture.Begin();
            Chest chest;
            byte kind;
            try
            {
                chest = room.SpawnRoomRewardChest(chestCollection, pos);
                kind = capture.PrefabKind;
            }
            finally
            {
                capture.Restore(previousAuthoring, previousPrefab);
            }
            if (chest != null && kind >= 1 && kind <= 7 && GameManager.HasInstance && GameManager.Instance.RewardManager != null)
                plugin.RecordBossRewardChest(ShrineChestPrefab(GameManager.Instance.RewardManager, kind), chest, chest.transform.position);
            return chest;
        }

        public static IEnumerable<CodeInstruction> ChallengeShrineRewardChestTranspiler(
            IEnumerable<CodeInstruction> original)
        {
            MethodInfo spawn = AccessTools.Method(typeof(RewardManager), "SpawnRewardChestAt",
                new Type[] { typeof(IntVector2), typeof(float), typeof(PickupObject.ItemQuality) });
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ChallengeShrineRewardChestSpawn");
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (copy.Calls(spawn))
                {
                    copy.opcode = OpCodes.Call;
                    copy.operand = replacement;
                }
                yield return copy;
            }
        }

        public static Chest ChallengeShrineRewardChestSpawn(RewardManager rewards, IntVector2 position,
            float overrideGunVsItemChance, PickupObject.ItemQuality excludedQuality)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || rewards == null)
                return rewards == null ? null : rewards.SpawnRewardChestAt(position, overrideGunVsItemChance, excludedQuality);
            EtgMultiplayerShrineChestCaptureCore capture = plugin.shrineChestCapture;
            bool previousAuthoring = capture.IsAuthoring;
            byte previousPrefab = capture.PrefabKind;
            capture.Begin();
            Chest chest;
            byte kind;
            try
            {
                chest = rewards.SpawnRewardChestAt(position, overrideGunVsItemChance, excludedQuality);
                kind = capture.PrefabKind;
            }
            finally
            {
                capture.Restore(previousAuthoring, previousPrefab);
            }
            if (chest != null && kind >= 1 && kind <= 7)
            {
                chest.ForceUnlock();
                plugin.RecordBossRewardChest(ShrineChestPrefab(rewards, kind), chest, chest.transform.position);
            }
            return chest;
        }

        public static bool BossRewardPrefix(RoomHandler __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.IsClient) return false;
            plugin.bossRewardRooms.Add(__instance);
            return true;
        }

        public static PlayerController CoopBossRewardPlayer(GameManager manager, AIActor actor)
        {
            if (actor == null || actor.healthHaver == null || !actor.healthHaver.IsBoss)
                return manager.BestActivePlayer;
            return CoopBossRoomRewardPlayer(manager, actor.GetAbsoluteParentRoom());
        }

        public static PlayerController CoopBossRoomRewardPlayer(GameManager manager, RoomHandler room)
        {
            PlayerController native = manager.BestActivePlayer;
            EtgMultiplayerPlugin plugin = Instance;
            if (native != null || manager != GameManager.Instance || plugin == null
                || !plugin.CoopBossHasLivingSurvivor(room)) return native;
            // Reward metadata still belongs to the host's native run. This does not revive it.
            return manager.PrimaryPlayer;
        }

        public static IEnumerable<CodeInstruction> CoopBossRewardPlayerTranspiler(
            IEnumerable<CodeInstruction> original, MethodBase __originalMethod)
        {
            bool actor = __originalMethod.DeclaringType == typeof(AIActor);
            int expected = actor && __originalMethod.Name == "HandleLootPinata" ? 3
                : actor && __originalMethod.Name == "HandleRewards" ? 1
                : __originalMethod.DeclaringType == typeof(RoomHandler) && __originalMethod.Name == "HandleBossClearReward" ? 1 : 0;
            if (expected == 0) throw new InvalidOperationException("Unsupported cooperative boss reward caller");
            MethodInfo getter = AccessTools.PropertyGetter(typeof(GameManager), "BestActivePlayer");
            MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin),
                actor ? "CoopBossRewardPlayer" : "CoopBossRoomRewardPlayer");
            List<CodeInstruction> result = new List<CodeInstruction>();
            int changed = 0;
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction copy = new CodeInstruction(instruction);
                if (copy.Calls(getter))
                {
                    CodeInstruction load = new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(copy.labels);
                    copy.labels.Clear();
                    for (int b = copy.blocks.Count - 1; b >= 0; b--)
                        if (copy.blocks[b].blockType != ExceptionBlockType.EndExceptionBlock)
                        {
                            load.blocks.Insert(0, copy.blocks[b]);
                            copy.blocks.RemoveAt(b);
                        }
                    result.Add(load);
                    copy.opcode = OpCodes.Call;
                    copy.operand = replacement;
                    changed++;
                }
                result.Add(copy);
            }
            if (changed != expected) throw new InvalidOperationException("Cooperative boss reward player call sites changed");
            return result;
        }

        // Non-zero while a LootEngine currency spawner is running.  Counted
        // rather than flagged because the 3-argument SpawnCurrency overload
        // nests the 7-argument one.
        private static int currencySpawnDepth;
        private static int personalWalletCoinDepth;

        public static void CurrencySpawnPrefix()
        {
            currencySpawnDepth++;
        }

        public static Exception CurrencySpawnFinalizer(Exception __exception)
        {
            if (currencySpawnDepth > 0) currencySpawnDepth--;
            return __exception;
        }

        public static void PersonalCurrencySpawnPrefix()
        {
            currencySpawnDepth++;
            personalWalletCoinDepth++;
        }

        public static Exception PersonalCurrencySpawnFinalizer(Exception __exception)
        {
            if (personalWalletCoinDepth > 0) personalWalletCoinDepth--;
            if (currencySpawnDepth > 0) currencySpawnDepth--;
            return __exception;
        }
        // 币"入世"入口的归因：Start / Trigger 各命中多少；`coinEntryErrors` 是兜底捕到的异常数。
        public long coinEntriesByStart, coinEntriesByTrigger;
        public long coinEntryErrors;

        // 关卡装载期间不做任何入世观察（与 `ObserveWorldCoin` 内的守卫同一意图，但在更外层，
        // 避免走到发包路径）。
        public bool IsLoadingLevelForCoins()
        {
            try
            {
                GameManager gm = GameManager.Instance;
                return gm == null || gm.IsFoyer || gm.IsLoadingLevel;
            }
            catch (Exception) { return true; }
        }

        // C1: non-zero while AIActor.HandleLootPinata builds death-reward
        // coins.  The finalizer rethrows the original exception, so the depth
        // cannot swallow native failures and cannot leak on a throw.
        private static int deathRewardDepth;

        public static bool DeathRewardPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.IsClient)
                return false;
            deathRewardDepth++;
            return true;
        }

        public static bool ClientDebrisRespawnPrefix(DebrisObject __instance, out PersonalCoinRespawnGuard __state)
        {
            __state = default(PersonalCoinRespawnGuard);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null)
                return true;
            CurrencyPickup coin = __instance.GetComponentInChildren<CurrencyPickup>();
            if (ReferenceEquals(coin, null))
                return true;
            if (coin == null)
                return !PersonalCoinPitfallRespawnScope.IsRetiredInstance(coin.GetInstanceID());
            if (coin.IsMetaCurrency)
                return true;
            if (plugin.IsClient)
                return false;
            return WorldCoinPresentation.BeginHostCoinPitfallRespawn(new WorldCoinViewPort(plugin), coin, out __state);
        }

        public static Exception ClientDebrisRespawnFinalizer(Exception __exception, PersonalCoinRespawnGuard __state)
        {
            if (__state.Entered)
                PersonalCoinPitfallRespawnScope.Leave(__state.Previous);
            return __exception;
        }

        public static Exception DeathRewardFinalizer(Exception __exception)
        {
            if (deathRewardDepth > 0) deathRewardDepth--;
            return __exception;
        }

        // Open returns the exact native roll. Gun.DropGun has already registered its shell,
        // but DoEffect will append the curse only after Open returns.
        private static void PuzzleBoxRewardPostfix(PlayerController __0, PickupObject __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __result == null
                || __0 != GameManager.Instance.PrimaryPlayer) return;

            int instanceId = __result.GetInstanceID();
            LocalDrop drop;
            if (plugin.pendingLocalDrops.TryGetValue(instanceId, out drop))
                drop.puzzleBoxReward = true;
            if (plugin.IsClient)
            {
                __result.IgnoredByRat = true;
                __result.ClearIgnoredByRatFlagOnPickup = true;
            }
            plugin.LogBoth("PuzzleBox reward item=" + __result.PickupObjectId + " instance=" + instanceId
                + " client=" + plugin.IsClient + " pending=" + (drop != null)
                + " floor=" + (plugin.IsClient ? plugin.myFloor : plugin.hostFloorCounter));
        }

        // 通用 loot 入口（`LootEngine.SpawnItem`）产出的币：这条路径不走 `SpawnCurrency`，
        // 也不带死亡深度，装备过滤还会把 `CurrencyPickup` 当成 kind 4 的消耗品丢掉（
        // docs/r3-closeout-2026-09-14.md 第 8 行）。所以在这里、在装备过滤之前把币交给
        // `ObserveCurrencyNow`：权威端登记，客户端走宣告（本端自造的币由主机定价）。
        // 接收端的复制品走 `SpawnManager.SpawnDebris`（`CreateCoinReplica`），不经过这里，
        // 所以不会把自己的复制品再宣告一遍。
        public static void WorldLootSpawnPostfix(GameObject __0, DebrisObject __result)
        {
            try
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || !plugin.sessionStarted || plugin.spawningSharedPickup) return;
                if (__result == null) return;
                PickupObject pickup = __result.GetComponent<PickupObject>();
                if (pickup == null || pickup.gameObject == null) return;
                if (plugin.IsLoadingLevelForCoins()) return;
                if (pickup is CurrencyPickup)
                {
                    plugin.ObserveCurrencyNow(pickup);
                    return;
                }
                if (plugin.RegisterGeneratedLoot(pickup, __result)) return;
                if (plugin.IsClient || pickup is Gun) return;
                // PlayerItem.Drop calls LootEngine.SpawnItem(base.gameObject) before setting
                // m_pickedUpThisRun and CopyStateFrom; EquipmentDroppedPostfix observes it after Drop finishes.
                PlayerItem sourceActive = __0 != null ? __0.GetComponent<PlayerItem>() : null;
                if (sourceActive != null
                    && (sourceActive.LastOwner != null || (bool)ActivePickedThisRun.GetValue(sourceActive)))
                    return;
                DebrisObject debris;
                if (plugin.EvaluateGroundLootVerdict(pickup, out debris) == null)
                    plugin.ObserveLocalDrop(pickup, debris);
            }
            catch (Exception e)
            {
                EtgMultiplayerPlugin plugin2 = Instance;
                if (plugin2 != null && plugin2.coinEntryErrors < 4)
                {
                    plugin2.coinEntryErrors++;
                    plugin2.LogBoth("spawn-item loot entry failed: " + e.Message);
                }
            }
        }

        // 币"入世"的统一点：来源只作为归因计数，去重与端侧分流都在 `ObserveWorldCoin` 里。
        private static void NoteCoinEntry(CurrencyPickup coin, int source)
        {
            // 同 `CurrencyDebrisPostfix`：热路径补丁只记归因计数，观察整体兜底，绝不外抛。
            try
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || coin == null) return;
                if (source == 0) plugin.coinEntriesByStart++;
                else plugin.coinEntriesByTrigger++;
                if (!plugin.sessionStarted || plugin.spawningSharedPickup) return;
                if (plugin.IsLoadingLevelForCoins()) return;
                if (plugin.IsClient && currencySpawnDepth <= 0 && deathRewardDepth <= 0) return;
                plugin.NoteCoinSource(currencySpawnDepth, deathRewardDepth);
                plugin.ObserveWorldCoin(coin);
            }
            catch (Exception e)
            {
                EtgMultiplayerPlugin plugin2 = Instance;
                if (plugin2 != null && plugin2.coinEntryErrors < 4)
                {
                    plugin2.coinEntryErrors++;
                    plugin2.LogBoth("coin entry (" + source + ") failed: " + e.Message);
                }
            }
        }

        private sealed class WorldLootTailState
        {
            internal float clientSecretRoomSweepTimer;
            // 金币来源归因（R10.3 带掉落行）：带深度的（死亡奖励 / SpawnCurrency 系列）与**深度之外**
            // 被观察到的各多少。后者正是"控制器自己造币"那类路径，出问题时靠这两个数定位。
            internal long coinsObservedInDepth, coinsObservedOutsideDepth;
            internal readonly List<PickupObject> triggeredGroundLootCandidates = new List<PickupObject>();
            internal readonly HashSet<int> triggeredGroundLootSeen = new HashSet<int>();
            internal readonly HashSet<int> groundLootSweepDedup = new HashSet<int>();
            internal float groundLootSweepTimer;
            internal long groundLootSweepErrors;
            // 实例字段（夹具用 FieldOr 读实例字段，静态字段读不到）。
            internal long metaCoinsAdopted;
        }

        private readonly WorldLootTailState worldLootTail = new WorldLootTailState();

        public static void DebrisTriggerPostfix(DebrisObject __instance)
        {
            if (__instance == null) return;
            CurrencyPickup coin = __instance.GetComponent<CurrencyPickup>();
            if (coin != null) NoteCoinEntry(coin, 2);
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && !plugin.IsClient)
            {
                PickupObject pickup = coin != null ? (PickupObject)coin : __instance.GetComponent<PickupObject>();
                if (pickup != null && plugin.worldLootTail.triggeredGroundLootSeen.Add(pickup.GetInstanceID()))
                    plugin.worldLootTail.triggeredGroundLootCandidates.Add(pickup);
            }
        }

        // 任何路径生成的币都会在 `CurrencyPickup.Start` 被看到（见安装处的注释）；局外货币
        // 一样进世界共享路径，只有收入账本把它排除（`WorldCoin.isMeta`）。
        public static void CoinStartPostfix(CurrencyPickup __instance)
        {
            if (__instance == null) return;
            NoteCoinEntry(__instance, 0);
        }

        // 由 `CurrencyDebrisPostfix`/`CoinStartPostfix` 调用：把这一枚币的来源深度记成归因读数（不改变行为）。
        public void NoteCoinSource(int spawnDepth, int rewardDepth)
        {
            if (spawnDepth > 0 || rewardDepth > 0) worldLootTail.coinsObservedInDepth++;
            else worldLootTail.coinsObservedOutsideDepth++;
        }

        // Every coin from SpawnCurrency/SpawnCurrencyManual and every ordinary
        // enemy death reward (HandleLootPinata) is built here, and the coin
        // prefab already carries its CurrencyPickup, so this is the exact set
        // to share - no scene scan and no position heuristic.  Meta currency
        // (Hegemony credits) is not run income and stays native.
        public static void CurrencyDebrisPostfix(GameObject __result)
        {
            if (__result == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            if (!plugin.sessionStarted || plugin.spawningSharedPickup) return;
            // R10.3（13.5 带掉落行）：这条 postfix 挂在原生热路径上，**每个**碎屑生成都会经过它，
            // 包括关卡生成期的 `SurfaceDecorator.Decorate`。那段时间里 `LogBoth`/观察路径会踩到还没建好的
            // 状态（本轮实测：在一次房间装饰里抛 NullReferenceException，异常传回原生生成代码，房间
            // 生成被破坏，四端随后在早期阶段超时）。所以：装载期直接返回，观察整体兜底，绝不外抛。
            if (plugin.IsLoadingLevelForCoins()) return;
            CurrencyPickup coin = __result.GetComponent<CurrencyPickup>();
            if (coin == null) return;
            // 客户端维持原来那条门槛：客户端本地造出来的币走"宣告→采纳"，放开它会在早期把连接从 3 掉到 1。
            // 权威端任何路径都观察——这正是本行要修的那个真反例（Boss 死亡控制器自造的币原先没人登记）。
            if (plugin.IsClient && currencySpawnDepth <= 0 && deathRewardDepth <= 0) return;
            try
            {
                plugin.NoteCoinSource(currencySpawnDepth, deathRewardDepth);
                plugin.ObserveWorldCoin(coin);
            }
            catch (Exception e)
            {
                if (plugin.coinEntryErrors < 4)
                {
                    plugin.coinEntryErrors++;
                    plugin.LogBoth("coin debris postfix failed: " + e.Message);
                }
            }
        }

        // ---- 权威端地面掉落对账（R10.3 / 计划 13.5「带掉落」行）-----------------
        // 真反例（运行 `20260917-012212-537` 等）：一次击杀掉出来的地面掉落（金币 297，还有另一件 67）
        // 只存在于权威端，三个接收端一件都没有——而它的铸造路径 **不在任何已知钩子里**：夹具在
        // `SpawnManager.SpawnDebris` 上打的同一个补丁有时命中、有时完全不命中（Boss 死亡控制器可以直接
        // 实例化自己的奖励）。与其继续追每一条原生铸币路径，正确做法是让"权威端必须共享场上的地面掉落"
        // 成为一条**兜底义务**：每秒一次，凡是**可见、已落地**、而产品还没登记过的地面拾取物，一律按
        // 既有入口登记（金币走 `ObserveWorldCoin`，装备/消耗品走 `ObserveLocalDrop`）。
        // 所有入口都按 instance id 去重，所以这条路只是兜底，不会与已观察过的对象重复入账。
        private long groundLootSweeps, groundLootSweepAdopted;
        // 诊断用（夹具设置路径）：把对账循环里**每一件的第一个失败条件**写文件。夹具与产品对同一批
        // 地面拾取物的判定互相矛盾（夹具逐条通过、对账全跳过），所以需要逐条记录判定的分叉点。
        // 只写文件、不打日志：热路径/加载期里 `LogBoth`→`ProfileLog` 会抛空引用（§11.57 第 1 节）。
        public static string groundLootTracePath;
        private static long groundLootTraceLines;
        private static void SweepTrace(string line)
        {
            if (groundLootTraceLines >= 600) return;
            string path = groundLootTracePath;
            if (string.IsNullOrEmpty(path)) return;
            if (groundLootTraceLines == 0)
            {
                // 通道自证：产品这一侧看到的落盘路径与夹具设的静态字段值（首行只写一次）。
                try
                {
                    System.IO.File.AppendAllText(path, "channel path=" + path + " field="
                        + (groundLootTracePath == null ? "null" : groundLootTracePath)
                        + System.Environment.NewLine);
                }
                catch (Exception) { }
            }
            groundLootTraceLines++;
            try { System.IO.File.AppendAllText(path, line + System.Environment.NewLine); }
            catch (Exception) { }
        }
        // 这一轮对账到底迭代到了多少件（区分"扫不到对象"与"全被过滤"）。
        private static long groundLootTracePickups;

        private static bool IsOwnedOrNonGroundPickup(PickupObject pickup)
        {
            if (pickup == null || pickup.gameObject == null || !pickup.gameObject.activeInHierarchy
                || pickup.IsBeingSold)
                return true;
            Vector3 pos = pickup.transform.position;
            if (pos.sqrMagnitude <= 0.0001f) return true;
            if (pickup.GetComponentInParent<PlayerController>() != null
                || pickup.GetComponentInParent<AIActor>() != null
                || pickup.GetComponentInParent<RewardPedestal>() != null
                || pickup.GetComponentInParent<ShopItemController>() != null
                || pickup.GetComponentInParent<Chest>() != null
                || pickup.GetComponentInParent<GunHandController>() != null)
                return true;
            PlayerController primary = GameManager.HasInstance && GameManager.Instance != null
                ? GameManager.Instance.PrimaryPlayer : null;
            Gun gun = pickup as Gun;
            if (gun != null)
            {
                if (gun.CurrentOwner != null || NativeEnemyGuns.ContainsKey(gun)) return true;
                if (!gun.IsInWorld && gun.HasBeenPickedUp
                    && gun.GetComponent<DebrisObject>() == null && gun.transform.parent == null)
                    return true;
                if (primary != null && primary.inventory != null && primary.inventory.AllGuns != null
                    && primary.inventory.AllGuns.Contains(gun))
                    return true;
                return false;
            }
            PassiveItem passive = pickup as PassiveItem;
            if (passive != null)
            {
                if (passive.PickedUp || passive.Owner != null) return true;
                if (primary != null && primary.passiveItems != null && primary.passiveItems.Contains(passive))
                    return true;
                return false;
            }
            PlayerItem active = pickup as PlayerItem;
            if (active != null)
            {
                if (active.PickedUp) return true;
                if (primary != null && primary.activeItems != null && primary.activeItems.Contains(active))
                    return true;
                return false;
            }
            HealthPickup health = pickup as HealthPickup;
            if (health != null && HealthPickedUpField != null && Equals(HealthPickedUpField.GetValue(health), true))
                return true;
            KeyBulletPickup key = pickup as KeyBulletPickup;
            if (key != null && KeyPickedUpField != null && Equals(KeyPickedUpField.GetValue(key), true))
                return true;
            AmmoPickup ammo = pickup as AmmoPickup;
            if (ammo != null && ammo.pickedUp)
                return true;
            return false;
        }

        private string EvaluateGroundLootVerdict(PickupObject pickup, out DebrisObject debris)
        {
            debris = null;
            if (RegisterNpcPersonalMimicDrop(pickup)) return "npc-personal";
            if (IsOwnedOrNonGroundPickup(pickup)) return "owned-or-non-ground";
            if (pickup.sprite == null) return "no-sprite";
            if (!pickup.sprite.enabled) return "sprite-off";
            debris = pickup.GetComponent<DebrisObject>();
            if (debris == null) return "no-debris";
            if (!debris.HasBeenTriggered) return "not-triggered";
            int instance = pickup.GetInstanceID();
            if (PersonalCoinPitfallRespawnScope.IsRetiredInstance(instance)) return "retired-personal";
            if (currencyState.coinIdByObject.ContainsKey(instance) || netPickupsByObject.ContainsKey(instance)
                || pendingLocalDrops.ContainsKey(instance) || ContainsAnnouncedCoin(instance))
                return "already-known";
            if (!(pickup is CurrencyPickup) && EquipmentKind(pickup) == 0) return "not-equipment";
            return null;
        }

        private void TickGroundLootSweep()
        {
            if (!sessionStarted || spawningSharedPickup) return;
            if (IsClient)
            {
                if (worldLootTail.clientSecretRoomSweepTimer > 0f)
                {
                    worldLootTail.clientSecretRoomSweepTimer -= Time.unscaledDeltaTime;
                    return;
                }
                worldLootTail.clientSecretRoomSweepTimer = 0.5f;
                GameManager clientGm = GameManager.Instance;
                if (clientGm != null && !clientGm.IsFoyer && !clientGm.IsLoadingLevel)
                    SweepOpenedClientSecretRooms(clientGm);
                return;
            }
            // P2-5: fill in personal copies for participants that registered after the loot
            // was authored.  Runs before the early timer return so it is not gated on the
            // 1Hz sweep cadence.
            BackfillPersonalLootForLateJoins();
            if (worldLootTail.groundLootSweepTimer > 0f)
            {
                worldLootTail.groundLootSweepTimer -= Time.unscaledDeltaTime;
                return;
            }
            worldLootTail.groundLootSweepTimer = 1f;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsFoyer || gm.IsLoadingLevel) return;
            groundLootSweeps++;
            try
            {
                int swept = 0;
                if (!string.IsNullOrEmpty(groundLootTracePath))
                {
                    foreach (PickupObject pickup in UnityEngine.Object.FindObjectsOfType<PickupObject>())
                    {
                        groundLootTracePickups++;
                        swept++;
                        if (pickup == null || pickup.gameObject == null) continue;
                        DebrisObject debris;
                        string verdict = EvaluateGroundLootVerdict(pickup, out debris);
                        CurrencyPickup coin = pickup as CurrencyPickup;
                        if (verdict == null)
                        {
                            if (coin != null && coin.IsMetaCurrency) worldLootTail.metaCoinsAdopted++;
                            if (coin != null) ObserveWorldCoin(coin);
                            else ObserveLocalDrop(pickup, debris);
                            groundLootSweepAdopted++;
                            verdict = "adopted";
                        }
                        if (groundLootTraceLines < 600)
                            SweepTrace("pickup id=" + pickup.PickupObjectId + " name=" + pickup.name
                                + " coin=" + (coin != null ? 1 : 0) + " verdict=" + verdict
                                + " active=" + (pickup.gameObject.activeInHierarchy ? 1 : 0)
                                + " sprite=" + (pickup.sprite != null && pickup.sprite.enabled ? 1 : 0)
                                + " debris=" + (debris != null ? (debris.HasBeenTriggered ? 2 : 1) : 0)
                                + " pos=" + pickup.transform.position);
                    }
                    if (groundLootTraceLines < 600)
                        SweepTrace("sweep found=" + swept + " adopted=" + groundLootSweepAdopted
                            + " sweeps=" + groundLootSweeps);
                }
                else
                {
                    // #2003: EvaluateGroundLootVerdict strictly requires a triggered DebrisObject.
                    // Sweep DebrisTriggerPostfix candidates + StaticReferenceManager.AllDebris
                    // instead of scanning the entire Unity heap via FindObjectsOfType<PickupObject>().
                    worldLootTail.groundLootSweepDedup.Clear();
                    for (int i = worldLootTail.triggeredGroundLootCandidates.Count - 1; i >= 0; i--)
                    {
                        PickupObject pickup = worldLootTail.triggeredGroundLootCandidates[i];
                        if (pickup == null || pickup.gameObject == null)
                        {
                            worldLootTail.triggeredGroundLootCandidates.RemoveAt(i);
                            continue;
                        }
                        int pid = pickup.GetInstanceID();
                        worldLootTail.groundLootSweepDedup.Add(pid);
                        groundLootTracePickups++;
                        swept++;
                        DebrisObject debris;
                        string verdict = EvaluateGroundLootVerdict(pickup, out debris);
                        if (verdict == null)
                        {
                            CurrencyPickup coin = pickup as CurrencyPickup;
                            if (coin != null && coin.IsMetaCurrency) worldLootTail.metaCoinsAdopted++;
                            if (coin != null) ObserveWorldCoin(coin);
                            else ObserveLocalDrop(pickup, debris);
                            groundLootSweepAdopted++;
                            worldLootTail.triggeredGroundLootCandidates.RemoveAt(i);
                            worldLootTail.triggeredGroundLootSeen.Remove(pid);
                        }
                        else if (verdict == "already-known" || verdict == "npc-personal" || verdict == "retired-personal"
                            || verdict == "no-debris" || verdict == "not-equipment")
                        {
                            worldLootTail.triggeredGroundLootCandidates.RemoveAt(i);
                            worldLootTail.triggeredGroundLootSeen.Remove(pid);
                        }
                    }
                    if (worldLootTail.triggeredGroundLootCandidates.Count == 0 && worldLootTail.triggeredGroundLootSeen.Count > 0)
                        worldLootTail.triggeredGroundLootSeen.Clear();
                    List<DebrisObject> allDebris = StaticReferenceManager.AllDebris;
                    if (allDebris != null)
                    {
                        for (int i = 0; i < allDebris.Count; i++)
                        {
                            DebrisObject d = allDebris[i];
                            if (d == null || !d.HasBeenTriggered) continue;
                            PickupObject pickup = d.GetComponent<PickupObject>();
                            if (pickup == null || pickup.gameObject == null) continue;
                            if (!worldLootTail.groundLootSweepDedup.Add(pickup.GetInstanceID())) continue;
                            groundLootTracePickups++;
                            swept++;
                            DebrisObject debris;
                            if (EvaluateGroundLootVerdict(pickup, out debris) == null)
                            {
                                CurrencyPickup coin = pickup as CurrencyPickup;
                                if (coin != null && coin.IsMetaCurrency) worldLootTail.metaCoinsAdopted++;
                                if (coin != null) ObserveWorldCoin(coin);
                                else ObserveLocalDrop(pickup, debris);
                                groundLootSweepAdopted++;
                            }
                        }
                    }
                }
                AdoptOpenedSecretRoomPrePlacedPickups(gm);
            }
            catch (Exception e)
            {
                if (worldLootTail.groundLootSweepErrors < 2)
                {
                    worldLootTail.groundLootSweepErrors++;
                    LogBoth("ground loot sweep failed: " + e.Message);
                }
                if (!string.IsNullOrEmpty(groundLootTracePath) && groundLootTraceLines < 600)
                    SweepTrace("sweep threw: " + e.GetType().Name + ": " + e.Message);
            }
        }

        private void AdoptOpenedSecretRoomPrePlacedPickups(GameManager gm)
        {
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null || gm.Dungeon.data.rooms == null) return;
            List<RoomHandler> newlyOpened = null;
            List<RoomHandler> rooms = gm.Dungeon.data.rooms;
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomHandler room = rooms[i];
                if (IsOpenedSecretRoom(room) && !adoptedSecretRooms.Contains(room))
                {
                    if (newlyOpened == null) newlyOpened = new List<RoomHandler>();
                    newlyOpened.Add(room);
                    adoptedSecretRooms.Add(room);
                }
            }
            if (newlyOpened == null) return;
            PickupObject[] all = UnityEngine.Object.FindObjectsOfType<PickupObject>();
            for (int i = 0; i < all.Length; i++)
            {
                PickupObject pickup = all[i];
                if (pickup is NPCCellKeyItem || IsOwnedOrNonGroundPickup(pickup)) continue;
                int instance = pickup.GetInstanceID();
                if (currencyState.coinIdByObject.ContainsKey(instance) || netPickupsByObject.ContainsKey(instance)
                    || pendingLocalDrops.ContainsKey(instance) || retiredPickupObjects.Contains(instance)
                    || ContainsAnnouncedCoin(instance)) continue;
                RoomHandler pRoom = pickup.transform.position.GetAbsoluteRoom();
                if (pRoom == null || !newlyOpened.Contains(pRoom)) continue;
                CurrencyPickup coin = pickup as CurrencyPickup;
                if (coin != null)
                {
                    if (coin.IsMetaCurrency) worldLootTail.metaCoinsAdopted++;
                    ObserveWorldCoin(coin);
                    groundLootSweepAdopted++;
                }
                else if (EquipmentKind(pickup) != 0)
                {
                    PickupState state = CapturePickupState(pickup);
                    if (state != null)
                    {
                        RegisterPersonalWorldLoot(pickup, state, false);
                        groundLootSweepAdopted++;
                    }
                }
            }
        }

        private bool IsPersonalBossDrop(PickupObject pickup, PickupState state)
        {
            return (state.flags & 1) == 0 && bossRewardRooms.Contains(pickup.transform.position.GetAbsoluteRoom());
        }

        private void RecordClientSecretRoomSpawn(Vector2 position, int pickupObjectId)
        {
            if (clientSecretRoomSpawns.Count >= 64) return;
            for (int i = 0; i < clientSecretRoomSpawns.Count; i++)
            {
                SecretRoomSpawnRecord existing = clientSecretRoomSpawns[i];
                if (existing.pickupObjectId == pickupObjectId
                    && (existing.position - position).sqrMagnitude <= 0.04f)
                    return;
            }
            clientSecretRoomSpawns.Add(new SecretRoomSpawnRecord
            {
                position = position,
                pickupObjectId = pickupObjectId
            });
        }

        private bool TryDestroySecretRoomDuplicateCandidate(PickupObject localDup, Vector2 position,
            int pickupObjectId, PickupObject excludePickup, bool allowInactive)
        {
            if (localDup == null || localDup.gameObject == null || ReferenceEquals(localDup, excludePickup)
                || localDup is CurrencyPickup || localDup.IsBeingSold) return false;
            if (allowInactive)
            {
                if (!localDup.gameObject.activeSelf || localDup.transform.position.sqrMagnitude <= 0.0001f
                    || localDup.GetComponentInParent<PlayerController>() != null
                    || localDup.GetComponentInParent<AIActor>() != null
                    || localDup.GetComponentInParent<RewardPedestal>() != null
                    || localDup.GetComponentInParent<ShopItemController>() != null
                    || localDup.GetComponentInParent<Chest>() != null
                    || localDup.GetComponentInParent<GunHandController>() != null)
                    return false;
                Gun gun = localDup as Gun;
                if (gun != null && (gun.CurrentOwner != null || NativeEnemyGuns.ContainsKey(gun)
                    || (!gun.IsInWorld && gun.HasBeenPickedUp
                        && gun.GetComponent<DebrisObject>() == null && gun.transform.parent == null)))
                    return false;
                PassiveItem passive = localDup as PassiveItem;
                if (passive != null && (passive.PickedUp || passive.Owner != null)) return false;
                PlayerItem active = localDup as PlayerItem;
                if (active != null && active.PickedUp) return false;
                HealthPickup health = localDup as HealthPickup;
                if (health != null && HealthPickedUpField != null && Equals(HealthPickedUpField.GetValue(health), true))
                    return false;
                KeyBulletPickup key = localDup as KeyBulletPickup;
                if (key != null && KeyPickedUpField != null && Equals(KeyPickedUpField.GetValue(key), true))
                    return false;
                AmmoPickup ammo = localDup as AmmoPickup;
                if (ammo != null && ammo.pickedUp) return false;
            }
            else if (IsOwnedOrNonGroundPickup(localDup)) return false;
            int localId = localDup.GetInstanceID();
            if (netPickupsByObject.ContainsKey(localId) || pendingLocalDrops.ContainsKey(localId)
                || retiredPickupObjects.Contains(localId) || currencyState.coinIdByObject.ContainsKey(localId)
                || ContainsAnnouncedCoin(localId)) return false;
            float distSq = ((Vector2)localDup.transform.position - position).sqrMagnitude;
            if ((localDup.PickupObjectId == pickupObjectId && distSq <= 4.0f) || distSq <= 1.0f)
            {
                DestroyGroundPickup(localDup, "secret-room-preplaced");
                return true;
            }
            return false;
        }

        private void CleanupClientSecretRoomPrePlacedDuplicates(Vector2 position, int pickupObjectId,
            PickupObject excludePickup, PickupObject[] preloadedLocals = null, RoomHandler room = null)
        {
            if (!IsClient) return;
            if (room == null && GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && GameManager.Instance.Dungeon.data != null)
                room = position.GetAbsoluteRoom();
            if (room != null && room.hierarchyParent != null)
            {
                PickupObject[] roomLocals = room.hierarchyParent.GetComponentsInChildren<PickupObject>(true);
                for (int i = 0; i < roomLocals.Length; i++)
                    TryDestroySecretRoomDuplicateCandidate(roomLocals[i], position, pickupObjectId, excludePickup, true);
            }
            PickupObject[] locals = preloadedLocals ?? UnityEngine.Object.FindObjectsOfType<PickupObject>();
            for (int i = 0; i < locals.Length; i++)
                TryDestroySecretRoomDuplicateCandidate(locals[i], position, pickupObjectId, excludePickup, false);
        }

        private void SweepOpenedClientSecretRooms(GameManager gm)
        {
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null || gm.Dungeon.data.rooms == null) return;
            List<RoomHandler> newlyOpened = null;
            List<RoomHandler> rooms = gm.Dungeon.data.rooms;
            for (int i = 0; i < rooms.Count; i++)
            {
                RoomHandler room = rooms[i];
                if (IsOpenedSecretRoom(room) && !clientSweptSecretRooms.Contains(room))
                {
                    if (newlyOpened == null) newlyOpened = new List<RoomHandler>();
                    newlyOpened.Add(room);
                }
            }
            if (newlyOpened == null) return;
            PickupObject[] locals = null;
            for (int i = 0; i < clientSecretRoomSpawns.Count; i++)
            {
                SecretRoomSpawnRecord rec = clientSecretRoomSpawns[i];
                RoomHandler spawnRoom = rec.position.GetAbsoluteRoom();
                if (spawnRoom != null && newlyOpened.Contains(spawnRoom))
                {
                    if (locals == null) locals = UnityEngine.Object.FindObjectsOfType<PickupObject>();
                    CleanupClientSecretRoomPrePlacedDuplicates(rec.position, rec.pickupObjectId, null, locals, spawnRoom);
                    clientSweptSecretRooms.Add(spawnRoom);
                }
            }
            foreach (NetPickup entry in netPickupsById.Values)
            {
                if (entry == null) continue;
                RoomHandler entryRoom = entry.position.GetAbsoluteRoom();
                if (entryRoom != null && newlyOpened.Contains(entryRoom))
                {
                    if (locals == null) locals = UnityEngine.Object.FindObjectsOfType<PickupObject>();
                    CleanupClientSecretRoomPrePlacedDuplicates(entry.position, entry.pickupObjectId, entry.pickup, locals, entryRoom);
                    clientSweptSecretRooms.Add(entryRoom);
                }
            }
        }

        // Chest.Open and the grounded-drop callback can be many frames apart.
        // Link by the actual chest and spawned object, never by proximity or item ID alone.
        private readonly Dictionary<Chest, int> pendingRatChests = new Dictionary<Chest, int>();
        private readonly Dictionary<Chest, PersonalLootTemplate> previewedChests = new Dictionary<Chest, PersonalLootTemplate>();
        private readonly Dictionary<PickupObject, PersonalLootTemplate> chestDrops = new Dictionary<PickupObject, PersonalLootTemplate>();

        private static int ChestFinishedGunQualityOverride(Chest chest, int pickupId)
        {
            if (chest == null || pickupId != GlobalItemIds.FinishedGun
                || chest.IsRainbowChest || chest.IsGlitched || chest.lootTable == null)
                return -1;
            LootData table = chest.lootTable;
            if (table.D_Chance > 0f && table.C_Chance == 0f && table.B_Chance == 0f
                && table.A_Chance == 0f && table.S_Chance == 0f)
                return (int)PickupObject.ItemQuality.D;
            return -1;
        }

        private void TrackPersonalChestDrop(Chest chest, List<DebrisObject> spawned)
        {
            if (chest == null || spawned == null) return;
            int pieceId;
            PersonalLootTemplate preview = null;
            bool isRat = pendingRatChests.TryGetValue(chest, out pieceId);
            if (!isRat)
            {
                if (chest.IsBroken) return;
                if (previewedChests.TryGetValue(chest, out preview))
                    pieceId = preview.state.pickupId;
                else
                    pieceId = GlobalItemIds.FinishedGun;
            }
            foreach (DebrisObject debris in spawned)
            {
                PickupObject pickup = debris == null ? null : debris.GetComponentInChildren<PickupObject>();
                if (pickup == null || pickup.PickupObjectId != pieceId) continue;
                if (preview != null)
                {
                    if (preview.rewardQualityOverride < 0)
                        preview.rewardQualityOverride = ChestFinishedGunQualityOverride(chest, pickup.PickupObjectId);
                    previewedChests.Remove(chest);
                    chestDrops[pickup] = preview;
                    return;
                }
                if (!isRat)
                {
                    int qualityOverride = ChestFinishedGunQualityOverride(chest, pickup.PickupObjectId);
                    if (qualityOverride < 0) return;
                    chestDrops[pickup] = new PersonalLootTemplate { rewardQualityOverride = qualityOverride };
                    return;
                }
                pendingRatChests.Remove(chest);
                // Keep Rat provenance even if the chest's loot data isn't available yet.
                PersonalLootTemplate drop = new PersonalLootTemplate { ratChestLoot = chest.lootTable };
                if (drop.ratChestLoot == null) drop.ratChestSource = chest;
                chestDrops[pickup] = drop;
                return;
            }
        }

        private PickupState RatChestRewardForOwner(PersonalLootTemplate template, int slot, Guid owner)
        {
            PickupState reward;
            if (template.ratRewards.TryGetValue(owner, out reward)) return reward;
            float retryAt;
            bool retry = template.ratRollRetryAt.TryGetValue(owner, out retryAt);
            if (retry && Time.unscaledTime < retryAt) return null;

            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController primary = gm == null ? null : gm.PrimaryPlayer;
            if (!retry)
            {
                // Shadows do not contain authoritative inventories. Don't treat
                // a missing host player as evidence that the host lacks the piece.
                if (slot == 0 && primary == null) return null;
                HashSet<int> owned = new HashSet<int>();
                if (slot == 0) CollectLocalPlayerOwnedIds(primary, owned);
                else CollectPersonalSlotOwnedIds(slot, owned);
                if (!owned.Contains(template.state.pickupId))
                {
                    template.ratRewards[owner] = template.state;
                    return template.state;
                }
            }

            // Backfill runs every frame. Remember the confirmed duplicate by
            // beneficiary even if equipment reports change before a retry.
            template.ratRollRetryAt[owner] = Time.unscaledTime + 1f;
            try
            {
                if (primary == null) return null;
                RewardManager rewards = gm.RewardManager;
                if (rewards == null) return null;
                if (template.ratChestLoot == null && template.ratChestSource != null)
                {
                    template.ratChestLoot = template.ratChestSource.lootTable;
                    if (template.ratChestLoot != null) template.ratChestSource = null;
                }
                if (template.ratChestLoot == null) return null;
                bool guns = UnityEngine.Random.value < 0.5f;
                // PrimaryPlayer is only the native roll context, not the beneficiary.
                // Passing the table explicitly leaves the original chest untouched.
                for (int i = 0; i < 2; i++, guns = !guns)
                {
                    GenericLootTable table = guns ? rewards.GunsLootTable : rewards.ItemsLootTable;
                    if (table == null) continue;
                    GameObject item = template.ratChestLoot.GetItemForPlayer(primary, table,
                        new List<GameObject>(), 0, false, null, null);
                    PickupObject candidate = item != null ? item.GetComponent<PickupObject>() : null;
                    if (candidate == null || candidate.PickupObjectId == template.state.pickupId) continue;
                    PickupState replacement = CapturePickupState(candidate);
                    if (replacement == null || replacement.kind == 4) continue;
                    template.ratRewards[owner] = replacement; // Stable if pickup creation later fails.
                    template.ratRollRetryAt.Remove(owner);
                    return replacement;
                }
            }
            catch (Exception e)
            {
                if (!retry) LogBoth("Rat chest duplicate roll deferred: " + e.Message);
            }
            return null;
        }

        internal void RegisterRainbowOption(PickupObject pickup, RainbowLootGroup group)
        {
            PickupState state = CapturePickupState(pickup);
            if (state == null) return;
            pendingLocalDrops.Remove(pickup.GetInstanceID());
            RegisterPersonalWorldLoot(pickup, state, false, group);
        }

        private void RegisterPersonalWorldLoot(PickupObject original, PickupState state, bool bossReward,
            RainbowLootGroup rainbowGroup = null)
        {
            if (original == null || netPickupsByObject.ContainsKey(original.GetInstanceID())) return;
            if (state == null)
            {
                LogPickupStateBlockThrottled(original);
                return;
            }
            if (IsOwnedOrNonGroundPickup(original)) return;
            if (IsPendingPersonalLoot(original)) return;
            // One public ground object. Never leave a template for late-join backfill.
            // Blanks and the rat/jail keys keep their existing personal paths.
            if (IsOrdinarySharedKey(original))
            {
                if (HasHostPickupCapacity())
                {
                    chestDrops.Remove(original);
                    RegisterOwnedHostPickup(state.pickupId, original, Guid.Empty, rainbowGroup);
                }
                return;
            }
            NPCCellKeyItem jailKey = original as NPCCellKeyItem;
            if (jailKey != null && jailKey.IsBeingDestroyed) return;
            Vector2 position = original.transform.position;
            string token = (bossReward ? "boss:" : "world:") + hostFloorCounter + ":" + personalLootCounters.NextSequence();
            if (state.kind == 4)
                LogBoth("Personal world loot id=" + state.pickupId + " value=" + state.ammo + " at " + position
                    + " authored for slots: " + ParticipantSlots());
            // P2-5: remember the template so a later-registering participant can still be given
            // its personal copy (the host is the only author of personal copies).
            PersonalLootTemplate template;
            if (chestDrops.TryGetValue(original, out template))
            {
                // Keep the ordinary world sequence for later drops, even for a reserved chest.
                if (template.token != null) token = template.token;
                else if (rainbowGroup == null && template.rewardQualityOverride < 0)
                {
                    template.ratRewards = new Dictionary<Guid, PickupState>();
                    template.ratRollRetryAt = new Dictionary<Guid, float>();
                }
            }
            else template = new PersonalLootTemplate();
            template.state = state;
            template.original = original;
            template.token = token;
            template.position = position;
            template.bossReward = bossReward;
            template.rainbowGroup = rainbowGroup;
            // If every slot is pinned, keep this grounded Rat drop in its existing
            // provenance entry. Backfill admits it when a slot becomes evictable.
            if (!TryRememberPersonalLootTemplate(template) && template.ratRewards != null) return;
            chestDrops.Remove(original);
            for (int slot = 0; slot <= MaxPeers; slot++)
                MaterializePersonalLoot(template, slot);
        }

        private bool HasPendingRatReward(PersonalLootTemplate template)
        {
            if (template.ratRewards == null) return false;
            // Retain a failed roll or a cached but uncreated reward even across disconnects.
            if (template.ratRollRetryAt.Count != 0 || template.ratRewards.Count > template.materializedOwners.Count)
                return true;
            // Capacity or missing host context can defer even the first ownership decision.
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                Guid owner = ParticipantForSlot(slot);
                if (owner != Guid.Empty && !template.materializedOwners.Contains(owner)) return true;
            }
            return false;
        }

        private bool TryRememberPersonalLootTemplate(PersonalLootTemplate template)
        {
            if (personalLootTemplates.Count >= PersonalLootTemplateCapacity)
            {
                int oldest = 0;
                while (oldest < personalLootTemplates.Count && HasPendingRatReward(personalLootTemplates[oldest]))
                    oldest++;
                if (oldest == personalLootTemplates.Count)
                {
                    // Ordinary loot still materializes for current owners without late-join history.
                    if (template.ratRewards == null) personalLootCounters.RecordTemplateDrop();
                    return false;
                }
                personalLootTemplates.RemoveAt(oldest);
                personalLootCounters.RecordTemplateDrop();
            }
            personalLootTemplates.Add(template);
            return true;
        }

        private bool IsPendingPersonalLoot(PickupObject pickup)
        {
            PersonalLootTemplate waiting;
            if (chestDrops.TryGetValue(pickup, out waiting) && waiting.ratRewards != null) return true;
            foreach (PersonalLootTemplate template in personalLootTemplates)
                if (template.original == pickup && !template.materializedOwners.Contains(participantId)) return true;
            return false;
        }

        private void MaterializePersonalLoot(PersonalLootTemplate template, int slot)
        {
            if (template == null || template.creatingCopy || slot < 0 || slot > MaxPeers) return;
            Guid owner = ParticipantForSlot(slot);
            if (owner == Guid.Empty || template.materializedOwners.Contains(owner)) return;
            if (template.rainbowGroup != null && template.rainbowGroup.HasSelected(owner))
            {
                template.materializedOwners.Add(owner);
                if (slot == 0) DestroyGroundPickup(template.original, "rainbow-not-selected");
                return;
            }
            if (!HasHostPickupCapacity()) return;
            PickupState ratReward = null;
            if (template.ratRewards != null)
            {
                ratReward = RatChestRewardForOwner(template, slot, owner);
                if (ratReward == null) return; // Pending, not an ordinary exact-copy reward.
            }
            PickupState state = template.state;
            if (template.pedestalVariant != 0)
            {
                template.materializedOwners.Add(owner);
                Vector2 position = template.position;
                if (slot != 0 && Time.unscaledTime < template.pedestalPlacementRetryAt)
                {
                    template.materializedOwners.Remove(owner);
                    return;
                }
                if (slot != 0 && !TryPersonalPedestalPosition(template, out position))
                {
                    template.materializedOwners.Remove(owner);
                    if (template.pedestalPlacementRetryAt == 0f)
                        LogBoth("PEDESTAL-PLACEMENT-WAIT slot=" + slot + " origin=" + template.position);
                    template.pedestalPlacementRetryAt = Time.unscaledTime + 1f;
                    return;
                }
                PickupState personal = slot == 0 ? state
                    : (template.rewardQualityOverride >= 0
                        ? ResolvePersonalRewardState(state, slot, template.token, recordSeen: true,
                            qualityOverride: template.rewardQualityOverride)
                        : RollPersonalRewardState(state, slot, template.token));
                personal = personal.CopyForAcquisition();
                NetPickup copy = CreatePedestalPickup(pickupGrantAndIdentity.TakePickupNetId(), personal, position, owner,
                    template.pedestalVariant, slot == 0 ? template.pedestal : null);
                if (copy == null) { template.materializedOwners.Remove(owner); return; }
                PublishPickupDefinition(copy);
            }
            else if (slot == 0 && (ratReward == null || ratReward == state))
            {
                // Slot 0 is the host itself: its copy is the live host pickup.  A late join is
                // never slot 0, so the original can be gone by the time a backfill runs - guard.
                template.materializedOwners.Add(owner);
                if (template.original != null)
                    RegisterOwnedHostPickup(state.pickupId, template.original, owner, template.rainbowGroup);
            }
            else
            {
                PickupState personal = ratReward ?? (template.rainbowGroup != null
                    ? state
                    : (template.rewardQualityOverride >= 0
                        ? ResolvePersonalRewardState(state, slot, template.token, recordSeen: true,
                            qualityOverride: template.rewardQualityOverride)
                        : RollPersonalRewardState(state, slot, template.token)));
                personal = personal.CopyForAcquisition();
                int id = pickupGrantAndIdentity.TakePickupNetId();
                // Native creation can re-enter pickup hooks or throw. Keep the original
                // blocked and the cached roll pending until a tracked copy exists.
                NetPickup copy;
                template.creatingCopy = true;
                try { copy = CreateOwnedSharedPickup(id, personal, template.position, owner); }
                finally { template.creatingCopy = false; }
                if (copy == null) return;
                template.materializedOwners.Add(owner);
                // Only retire the live host duplicate after its new pickup exists.
                // The template still holds the exact set piece for peers and late joins.
                if (slot == 0) DestroyGroundPickup(template.original, "rat-chest-duplicate");
                copy.rainbowGroup = template.rainbowGroup;
                if (personal.pickupId != state.pickupId)
                    LogBoth("Personal world reward rolled slot=" + slot + " from=" + state.pickupId
                        + " to=" + personal.pickupId);
                PublishPickupDefinition(copy);
            }
            if (template.bossReward) personalBossLootCreated++;
            else personalWorldLootCreated++;
        }

        // P2-5 (H4): when a participant registers after the world loot was authored, give it
        // the personal copies it missed.  Runs on the host tick; cheap because a template with
        // no un-materialized registered slot is a no-op.
        private void BackfillPersonalLootForLateJoins()
        {
            if (IsClient || !sessionStarted) return;
            if (chestDrops.Count != 0)
            {
                PersonalLootTemplate waiting = null;
                foreach (PersonalLootTemplate drop in chestDrops.Values)
                    if (drop.ratRewards != null) { waiting = drop; break; }
                if (waiting != null && TryRememberPersonalLootTemplate(waiting))
                    chestDrops.Remove(waiting.original);
            }
            for (int t = 0; t < personalLootTemplates.Count; t++)
            {
                PersonalLootTemplate template = personalLootTemplates[t];
                for (int slot = 0; slot <= MaxPeers; slot++)
                {
                    Guid owner = ParticipantForSlot(slot);
                    if (owner == Guid.Empty || template.materializedOwners.Contains(owner)) continue;
                    MaterializePersonalLoot(template, slot);
                    if (template.materializedOwners.Contains(owner)) personalLootBackfilled++;
                }
            }
        }

        public static void BossPedestalContentsPostfix(RewardPedestal __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || __instance == null
                || __instance.contents == null || __instance.pickedUp) return;
            RoomHandler room = __instance.GetAbsoluteParentRoom();
            // V-3b（D23/D5）：**无伤清场的 Master Round 基座**也必须走个人化分发 ——
            // 线上实测：它不带 `IsBossRewardPedestal`（原生只给主基座设了这个标志，
            // `decompiled/Dungeonator/RoomHandler.cs:1496` 与 :1499 是两次独立 spawn），
            // 于是四人看到的是同一个共享基座 ⇒ 只有主机自己的 run 记录能到 1，其余三人 `masteries=0`。
            bool masteryPedestal = __instance.contents != null && GameManager.HasInstance
                && GameManager.Instance.Dungeon != null
                && __instance.contents.PickupObjectId == GameManager.Instance.Dungeon.BossMasteryTokenItemId;
            if (!__instance.IsBossRewardPedestal && !masteryPedestal && !plugin.bossRewardRooms.Contains(room)) return;
            if (plugin.configuringPedestalView || plugin.convertedBossPedestals.Contains(__instance.GetInstanceID())) return;
            PickupState state = CapturePickupState(__instance.contents);
            if (state == null) return;
            byte variant = plugin.PedestalVariant(__instance);
            if (variant == 0)
            {
                plugin.LogBoth("PEDESTAL-WAIT unknown native prefab " + __instance.name);
                return;
            }
            plugin.convertedBossPedestals.Add(__instance.GetInstanceID());
            if (__instance.majorBreakable != null)
                plugin.environmentState.environmentFrozenIdByInstance.Remove(__instance.majorBreakable.GetInstanceID());
            Vector2 position = __instance.transform.position;
            if (__instance.IsMimic)
            {
                state.pedestalMimic = true;
                NetPickup trap = plugin.CreatePedestalPickup(plugin.pickupGrantAndIdentity.TakePickupNetId(),
                    state, position, Guid.Empty, variant, __instance);
                plugin.PublishPickupDefinition(trap);
                return;
            }
            // The pedestal's native item selection already ran for the host.
            // Every remote identity receives its own independently rolled
            // reward with a deterministic per-(session, reward, slot) draw.
            string token = "pedestal:" + plugin.hostFloorCounter + ":" + plugin.personalLootCounters.NextSequence();
            PersonalLootTemplate template = new PersonalLootTemplate { state = state, token = token,
                position = position, bossReward = true,
                pedestal = __instance, pedestalVariant = variant };
            plugin.TryRememberPersonalLootTemplate(template);
            for (int slot = 0; slot <= MaxPeers; slot++) plugin.MaterializePersonalLoot(template, slot);
            plugin.LogBoth("Boss pedestal distributed id=" + state.pickupId + " at " + position);
        }

        public static bool ConvertedPedestalMimicGuard(RewardPedestal __instance)
        {
            return Instance == null || __instance == null || !Instance.sessionStarted
                || !Instance.IsReplicaOrConvertedPedestal(__instance);
        }

        // ---- P4-4（D19 + D34）Mimic 判定：四人 Curse 均值，判定四人一致 ----
        // 原版 `SharedDungeonSettings.RandomShouldBecomeMimic`（宝箱）与
        // `RandomShouldBecomePedestalMimic`（基座）结构完全相同，只是字段集不同：
        //   1) 逐个检查 prerequisites，任一不满足 -> false
        //   2) overrideChance >= 0 -> 用它当概率（**与 Curse 无关**，交回原版）
        //   3) 否则 chance = MimicChance + MimicChancePerCurseLevel * PlayerStats.GetTotalCurse()
        //      （D34：这里的 GetTotalCurse() 在本 mod 拓扑下就是**主机自己**的 Curse，必须换成四人均值）
        //   4) 持有 MimicToothNecklace -> chance += 10
        //   5) return Random.value <= chance
        // 判定只在主机发生（客户端走 `EtgMultiplayerEnvironment` 的视觉重放，见那里的注释），
        // 所以"四人一致"由主机单点决策保证；前缀只替换第 3 步的 Curse 输入。
        private static long mimicRolls, mimicRollsAveraged, mimicDecisionsChest, mimicDecisionsPedestal;

        private static string DescribeMimicAuthority()
        {
            return mimicRolls + "/avg" + mimicRollsAveraged + ":c" + mimicDecisionsChest
                + ":p" + mimicDecisionsPedestal;
        }

        // 返回 true 表示"本次判定用均值接管了"，此时 __result 已写好、调用方必须跳过原版。
        private static bool TryRollMimicWithAverageCurse(bool pedestal, float overrideChance,
            List<DungeonPrerequisite> prerequisites, float baseChance, float perCurseChance,
            out bool result)
        {
            result = false;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient) return false;
            if (overrideChance >= 0f) return false;      // 原版这条分支不读 Curse
            if (prerequisites == null || baseChance <= 0f) return false;
            if (!plugin.sessionStarted) return false;
            for (int i = 0; i < prerequisites.Count; i++)
            {
                DungeonPrerequisite prerequisite = prerequisites[i];
                if (prerequisite == null) continue;
                if (!prerequisite.CheckConditionsFulfilled())
                {
                    // 前提不满足是**确定性的 false**，与 Curse 无关，原版也一样：直接接管。
                    result = false;
                    mimicRolls++;
                    return true;
                }
            }
            int average = plugin.AverageCurse();
            int local = 0;
            try { local = PlayerStats.GetTotalCurse(); } catch (Exception) { }
            float chance = baseChance + perCurseChance * average;
            if (PassiveItem.IsFlagSetAtAll(typeof(MimicToothNecklaceItem))) chance += 10f;
            mimicRolls++;
            if (average != local) mimicRollsAveraged++;
            result = UnityEngine.Random.value <= chance;
            // 掷骰很稀疏（每箱/每基座一次），逐次记一行才有实证：`D34` 的均值是否真的参与了判定。
            plugin.LogBoth("Mimic roll " + (pedestal ? "pedestal" : "chest") + " avgCurse=" + average
                + " localCurse=" + local + " chance=" + chance.ToString("0.###") + " -> " + result);
            if (pedestal) mimicDecisionsPedestal++;
            else mimicDecisionsChest++;
            return true;
        }

        public static bool MimicChanceAverageCursePrefix(SharedDungeonSettings __instance,
            float overrideChance, ref bool __result)
        {
            if (__instance == null) return true;
            bool result;
            if (!TryRollMimicWithAverageCurse(false, overrideChance, __instance.MimicPrerequisites,
                __instance.MimicChance, __instance.MimicChancePerCurseLevel, out result))
                return true;
            __result = result;
            return false;
        }

        public static bool PedestalMimicChanceAverageCursePrefix(SharedDungeonSettings __instance,
            float overrideChance, ref bool __result)
        {
            if (__instance == null) return true;
            bool result;
            if (!TryRollMimicWithAverageCurse(true, overrideChance, __instance.PedestalMimicPrerequisites,
                __instance.PedestalMimicChance, __instance.PedestalMimicChancePerCurseLevel, out result))
                return true;
            __result = result;
            return false;
        }

        private bool IsNetworkGroundPickup(PickupObject pickup)
        {
            return pickup != null && (netPickupsByObject.ContainsKey(pickup.GetInstanceID())
                || pendingLocalDrops.ContainsKey(pickup.GetInstanceID()) || retiredPickupObjects.Contains(pickup.GetInstanceID()));
        }

        public static bool WorldConsumableCollisionPrefix(PickupObject __instance, SpeculativeRigidbody __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.applyingPickupGrant) return true;
            CurrencyPickup metaCoin = __instance as CurrencyPickup;
            if (metaCoin != null && metaCoin.IsMetaCurrency)
            {
                PlayerController toucher = __0 != null ? __0.GetComponent<PlayerController>() : null;
                if (toucher != null && toucher.IsGhost) return false;
                GameManager gm = GameManager.Instance;
                if (MetaCoinRules.ShouldBlockMetaCollision(
                    toucher != null,
                    gm != null && toucher == gm.PrimaryPlayer,
                    gm == null || gm.IsFoyer,
                    gm == null || gm.IsLoadingLevel,
                    plugin.IsClient && (plugin.pendingStartSeen || plugin.followLoadTimer >= 0f
                        || plugin.clientLoadingFloor != null)))
                {
                    plugin.currencyState.coinIncomeProgress.RecordMetaGhostTouch();
                    return false;
                }
                return true;
            }
            if (metaCoin != null)
            {
                int instId = metaCoin.GetInstanceID();
                if (plugin.currencyState.rejectedCoinObjects.Contains(instId) || plugin.ContainsAnnouncedCoin(instId))
                    return false;
                return true;
            }
            if (!plugin.IsNetworkGroundPickup(__instance))
            {
                if (plugin.spawningSharedPickup) return false;
                if (__instance is FragileGunItemPiece && (plugin.ClientRecoveryBlocked || plugin.CheckpointLocalBlocked))
                    return false;
                if (plugin.IsClient && !__instance.IsBeingSold && __instance.transform != null
                    && IsOpenedSecretRoom(__instance.transform.position.GetAbsoluteRoom()))
                    return false;
                if (!plugin.IsClient || !IsOrdinarySharedKey(__instance) || plugin.directPrefabGrantDepth > 0
                    || NpcPersonalSource(__instance) != null) return true;
            }
            PlayerController player = __0 != null ? __0.GetComponent<PlayerController>() : null;
            if (player != null) EquipmentPickupPrefix(__instance, player);
            return false;
        }

        public static bool WorldHeartStoragePrefix(HealthPickup __instance, PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !plugin.IsNetworkGroundPickup(__instance)) return true;
            // P5-11（分配器权威）：满血 + 本层有分配器 + 这一枚心可存（`armorAmount <= 0`）⇒ 走**主机事务**：
            // 原生存入被拦下（否则它只改本端静态，四端各存一份且地面心留在世界里），
            // 改成带上 `pickupNetId` 上行，主机加表后复用既有的权威移除广播（无受让人）。
            // 门禁逐条对应 `decompiled/HealthPickup.cs:283`：`!m_pickedUp && DispenserOnFloor
            // && armorAmount <= 0 && GetCurrentHealthPercentage() >= 1f`。
            if (__0 != null && (__0.IsGhost || plugin.localDowned
                || (__0.healthHaver != null && (__0.healthHaver.IsDead
                    || (__0.healthHaver.GetMaxHealth() <= 0f && __instance.armorAmount <= 0f)))))
                return false;
            if (plugin.HeartStorageDepositApplies(__instance, __0))
            {
                plugin.RequestHeartDeposit(__instance, __0);
                return false;
            }
            // Shared hearts stay in the world until a recipient needs them.
            // The native dispenser is local-only and would bypass ownership.
            EquipmentPickupPrefix(__instance, __0);
            return false;
        }

        private static bool CanCollectWorldConsumable(PickupObject pickup, PlayerController player)
        {
            if (player == null || player.IsGhost || player.healthHaver == null || player.healthHaver.IsDead) return false;
            NPCCellKeyItem jailKey = pickup as NPCCellKeyItem;
            if (jailKey != null) return !jailKey.IsBeingDestroyed;
            HealthPickup health = pickup as HealthPickup;
            if (health != null)
                return player.HealthAndArmorSwapped ? health.healAmount > 0f
                    || player.healthHaver.GetCurrentHealth() < player.healthHaver.GetMaxHealth()
                    : health.armorAmount > 0 || player.healthHaver.GetCurrentHealth() < player.healthHaver.GetMaxHealth()
                        || player.HasActiveBonusSynergy(CustomSynergyType.COIN_KING_OF_HEARTS);
            AmmoPickup ammo = pickup as AmmoPickup;
            if (ammo != null)
                return player.CurrentGun != null && player.CurrentGun.CanGainAmmo && !player.CurrentGun.InfiniteAmmo
                    && player.CurrentGun.ammo < player.CurrentGun.AdjustedMaxAmmo;
            return true;
        }

        private bool TryAcquireWorldConsumable(PickupState state, PickupObject pickup, PlayerController player)
        {
            bool created = pickup == null;
            if (created)
            {
                PickupObject source = PickupObjectDatabase.GetById(state.pickupId);
                if (source == null || EquipmentKind(source) != 4 || !CanCollectWorldConsumable(source, player)) return false;
                pickup = UnityEngine.Object.Instantiate(source.gameObject, player.CenterPosition, Quaternion.identity)
                    .GetComponent<PickupObject>();
                ApplyPickupState(pickup, state, false);
            }
            if (!CanCollectWorldConsumable(pickup, player))
            {
                if (created) DestroyGroundPickup(pickup);
                return false;
            }
            bool previous = applyingPickupGrant;
            pickupGrantAndIdentity.BeginGrant();
            try
            {
                pickup.gameObject.SetActive(true);
                HealthPickup health = pickup as HealthPickup;
                if (health != null && !player.HealthAndArmorSwapped && health.armorAmount == 0
                    && player.healthHaver.GetCurrentHealth() == player.healthHaver.GetMaxHealth()
                    && player.HasActiveBonusSynergy(CustomSynergyType.COIN_KING_OF_HEARTS))
                {
                    // The native pre-pickup path owns heart-to-coin conversion, not Pickup itself.
                    health.OnTrigger(player.specRigidbody, health.specRigidbody, null);
                    return true;
                }
                SilencerItem blank = pickup as SilencerItem;
                if (blank != null) blank.ForceAsExtant = true;
                NPCCellKeyItem jailKey = pickup as NPCCellKeyItem;
                if (jailKey != null && !player.additionalItems.Contains(jailKey)) jailKey.DropLogic();
                if (jailKey != null) jailKey.enabled = false;
                KeyBulletPickup key = pickup as KeyBulletPickup;
                if (key != null && key.IsRatKey)
                {
                    // 727 grants a personal rat key. The numeric key HUD tracks the shared wallet.
                    int before = player.carriedConsumables.ResourcefulRatKeys;
                    key.Pickup(player);
                    int after = player.carriedConsumables.ResourcefulRatKeys;
                    if (after <= before)
                    {
                        if (created) DestroyGroundPickup(key);
                        return false;
                    }
                    ShowLayoutNotice(MenuText("Your rat keys: ", "个人鼠钥匙数量：") + after, 2f);
                    return true;
                }
                pickup.Pickup(player);
                if (jailKey != null) return player.additionalItems.Contains(jailKey);
                AmmoPickup ammo = pickup as AmmoPickup;
                return ammo == null || ammo.pickedUp;
            }
            finally { pickupGrantAndIdentity.RestoreGrant(previous); }
        }

        private void ClearWorldLootState()
        {
            dispenserBottles.Clear();
            foreach (DigBudget budget in digBudgets.Values) { budget.lastGoodRoom = null; budget.pose = null; }
            currencySpawnDepth = 0;
            pendingRoomClearDrops.Clear();
            recentOwnerClears.Clear();
            bossRewardRooms.Clear();
            adoptedSecretRooms.Clear();
            clientSecretRoomSpawns.Clear();
            clientSweptSecretRooms.Clear();
            worldLootTail.clientSecretRoomSweepTimer = 0f;
            convertedBossPedestals.Clear();
            personalRewardRolls.Clear();
            pendingRatChests.Clear();
            previewedChests.Clear();
            chestDrops.Clear();
            clientChestPreview = null;
            personalLootCounters.ResetWorldSequence();
            // P2-5: the templates describe loot authored on the floor that just ended; a new
            // floor authors its own.
            personalLootTemplates.Clear();
        }
    }
}
