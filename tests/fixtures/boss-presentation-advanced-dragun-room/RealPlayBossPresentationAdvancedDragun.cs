// Boss-specific native presentation observer (issue 93, Advanced Dragun). Read-only.
// The shared fixture owns the native elevator, the gathering, the real boss door, the original
// character attack, native damage and the HealthHaver lifecycle. This observer only records what
// the native plan does: engaged normal body + HasConvertedBaby -> near-death MaybeConvertToGold ->
// ConvertToGold spawns AdvancedDraGunPrefab in the same ParentRoom -> advanced intro/PreGold ->
// advanced body's own death. It never spawns, warps, teleports, clears rooms, writes health or
// touches the save, and it has no PASS branch.
using System;
using System.Collections;
using System.Globalization;
using HarmonyLib;
using Dungeonator;
using UnityEngine;

// ================= pure-observer:begin
public struct AdvPureFacts
{
    public bool hostSeen, normalBodySeen, convertedBaby, advancedSeen, oldBodyGone, advancedIntroEnded;
    public bool advancedDeathPresent, advancedAlive, advancedDeathView, advancedRetired;
    public bool clientSeen, clientBodySeen, clientRetired;
    public int samples, clientBodyOnFrames, clientChildrenParts;
    // #93：GO-93-P 判据④「弹幕数量与原生一致」。`StaticReferenceManager.AllProjectiles.Count`
    // 是原生自己的全表，两端各读各的；不另建计数机制，也不改产品。
    public int liveProjectiles, liveProjectilesMax;
    // #93 N1/N3/N4 附属对象：2026-11-06 静态普查把这三格判成「缺量具(K)」——原生有产出，
    // 但夹具没有对应读数，所以先补读数再开窗。三格各要什么见下面 SampleAdvanced* 的注释。
    //   N1：`AdvancedDraGunIntroDoer` 的三个替身（IntroDummy / IntroDummy/baby / IntroDummy/vfx）
    //       —— `decompiled/AdvancedDraGunIntroDoer.cs:41-43` 建，`:55` 关本体 renderer。
    //   N3：换体前旧体的子精灵数，以及客机上旧体那张 0xAD 镜像表是否随换体退役。
    //   N4：死亡演出里三具独立动画器（LeftHand / RightHand / head）各自实播的剪辑
    //       —— `decompiled/AdvancedDraGunDeathController.cs:66-75/:110-119`。
    public int introDummyParts, introDummyLit, oldBodyParts;
    public int clientIntroDummyParts, clientIntroDummyLit, clientNormalParts;
    public bool clientAdvancedSeen, clientNormalChildrenDropped;
    public string armClips;
    // 三具动画器的**变化序列**。单帧快照只能证明它们各自播的是不同剪辑，
    // 而这一格要问的是「拆分」——左臂先炸、右臂晚 2 秒、头部最后。只记去重后的变化点。
    // 同一条里带 spriteId：0xAD 只传 spriteId + collection，不传剪辑名，
    // 所以跨端只能比帧号，不能比 clip 名。
    public System.Collections.Generic.List<string> armSteps, clientArmSteps;
    public string advancedClip, deathClip, crackChar, crackAmount;
}

public static class AdvPureObserver
{
    private static string T(string v) { return String.IsNullOrEmpty(v) ? "MISSING(field-absent)" : v; }
    private static string F(bool v) { return v ? "1" : "0"; }
    public static string[] Summarize(AdvPureFacts f)
    {
        string[] r = new string[7];
        r[0] = "normalBodySeen=" + F(f.normalBodySeen) + " convertedBaby=" + F(f.convertedBaby)
            + " advancedClip=" + T(f.advancedClip) + " samples=" + f.samples;
        r[1] = "advancedSeen=" + F(f.advancedSeen) + " oldBodyGone=" + F(f.oldBodyGone)
            + " crackChar=" + T(f.crackChar) + " crackAmount=" + T(f.crackAmount)
            + " advancedIntroEnded=" + F(f.advancedIntroEnded);
        r[2] = "advancedDeathPresent=" + F(f.advancedDeathPresent) + " advancedAlive=" + F(f.advancedAlive)
            + " deathClip=" + T(f.deathClip) + " deathView=" + F(f.advancedDeathView);
        r[3] = "advancedRetired=" + F(f.advancedRetired) + " clientSeen=" + F(f.clientSeen)
            + " clientBodyOnFrames=" + f.clientBodyOnFrames + " clientChildrenParts=" + f.clientChildrenParts;
        r[4] = "clientBodySeen=" + F(f.clientBodySeen) + " clientRetired=" + F(f.clientRetired)
            + " hostSeen=" + F(f.hostSeen);
        r[5] = "INCOMPLETE(native-readings-recorded; n1..n5 need per-cell judgment)";
        r[6] = "samples=" + f.samples + " hostSeen=" + F(f.hostSeen) + " clientSeen=" + F(f.clientSeen)
            + " projectiles=" + f.liveProjectiles + " projectilesMax=" + f.liveProjectilesMax;
        return r;
    }

    // #93 N1/N3/N4 附属对象三行。单独一行发布，不改上面 r[0..6] 的既有语义
    // （observation-gate 与既有窗口读数都按那七行解析）。
    public static string ChildrenSummary(AdvPureFacts f)
    {
        return "introDummy=" + f.introDummyParts + "/" + f.introDummyLit
            + " oldBodyParts=" + f.oldBodyParts
            + " clientIntroDummy=" + f.clientIntroDummyParts + "/" + f.clientIntroDummyLit
            + " clientNormalParts=" + f.clientNormalParts
            + " clientAdvancedSeen=" + F(f.clientAdvancedSeen)
            + " clientNormalDropped=" + F(f.clientNormalChildrenDropped)
            + " armClips=" + T(f.armClips)
            + " armSteps=" + (f.armSteps == null ? 0 : f.armSteps.Count)
            + " clientArmSteps=" + (f.clientArmSteps == null ? 0 : f.clientArmSteps.Count);
    }
}
// ================= pure-observer:end

public sealed partial class RealPlayProbe
{
    private static readonly BossPresentationFixtureObservation AdvancedDragunObservation = new BossPresentationFixtureObservation();
    private AdvPureFacts AdvFacts;
    private string AdvLastHost = "", AdvLastClient = "";
    private float AdvProjectileSampleAt;
    private float AdvClientArmSampleAt;
    private readonly bool AdvBaby613Observe = Environment.GetEnvironmentVariable("ETGM_BABY613_OBSERVE") == "1";
    private readonly string AdvBaby613GrantRole = Environment.GetEnvironmentVariable("ETGM_BABY613_OWNER") ?? "A";
    private string AdvBaby613OwnersLast = "";
    private float AdvBaby613SampleAt;
    private uint AdvBaby613Instance, AdvBaby613Sequence;
    private bool AdvBaby613AbsentLogged, AdvBaby613RootAlive;
    private GameObject AdvBaby613LastRoot;
    private static RealPlayProbe AdvBaby613Probe;
    private bool AdvBaby613HooksBound;
    private int AdvBaby613PrefixCalls, AdvBaby613PostfixCalls, AdvBaby613Conversions;
    private int AdvBaby613OwnerSamples, AdvBaby613OwnerTick, AdvBaby613OwnerFrame;

    private struct AdvBaby613Call
    {
        public int call, babyId, itemId, pickupId, passiveCount;
        public uint key;
        public byte sourceSlot;
        public bool wasEnemy;
        public PlayerOrbital orbital;
        public PlayerController owner;
    }

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(new BossPresentationFixtureIdentity {
            testId = "boss-presentation-advanced-dragun-room", issue = 93, bossGuid = "465da2bb086a4a88a803f79fe3a27677",
            // #93：换体会把普通体换成另一具 AIActor（AdvancedDraGun），guid 不同。
            // 两个都登记，客机复制体查找才能在换体后继续命中；主 guid 必须是击杀目标。
            bossGuids = new string[] { "465da2bb086a4a88a803f79fe3a27677", "05b8afe0b6cc4fffa9dc6036fa24c8ec" },
            targetFloor = 5, expectedRoom = "DraGunRoom01",
            // 换体后目标是另一具 5199.6 血的高级体（普通体 3817.8）。共享的 180s 击杀预算
            // 按普通体算，实测 180s 只打到一半 ⇒ 高级体活着但 N3 死亡表现永远观测不到。
            // 实测：从进入战斗到高级体血量归零用了 185.1s（窗口 adv93-death-20261105a），
            // 所以击杀预算 360s 有近一倍余量。
            // B 的战斗等待预算覆盖允许的 360s 战斗及 30s 死亡末段；与 fixture.json 一致。
            // 观察协程本身跟随共享 fixture 的 finalize，不从 gather 前倒计时锁死摘要。
            observationSeconds = 420f,
            killBudgetSeconds = 360f
        },
        delegate(RealPlayProbe probe, RoomHandler room) { return probe.ObserveAdvancedDragunPresentation(room); },
        AdvancedDragunObservation,
        // 共享 fixture 的 teardown 采最后一个生命周期点，再发布既有七行纯观察摘要。
        delegate(RealPlayProbe probe) {
            probe.SampleAdvancedDragun(probe.BossFixtureRoom, "teardown");
            probe.SummarizeAdvancedDragun();
            // 此行只在 teardown 发，不复用早期摘要。
            if (probe.AdvBaby613Observe)
                probe.BossFixtureLogBoth("BABY613-CALLS-END tick=" + Environment.TickCount + " frame=" + Time.frameCount
                    + " role=" + probe.role + " bound=" + (probe.AdvBaby613HooksBound ? 1 : 0)
                    + " prefixCalls=" + probe.AdvBaby613PrefixCalls + " postfixCalls=" + probe.AdvBaby613PostfixCalls
                    + " conversions=" + probe.AdvBaby613Conversions + " ownerSamples=" + probe.AdvBaby613OwnerSamples
                    + " ownerLastTick=" + probe.AdvBaby613OwnerTick + " ownerLastFrame=" + probe.AdvBaby613OwnerFrame
                    + " lastOwners=[" + probe.AdvBaby613OwnersLast + "]");
        });
    }

    private IEnumerator ObserveAdvancedDragunPresentation(RoomHandler room)
    {
        BossFixtureLogBoth("ADVDRAGUN-BEGIN role=" + role + " room="
            + (room == null || room.area == null ? "no-room" : room.GetRoomName())
            + " bossGuid=" + BossFixtureRegistrationIdentity.bossGuid
            + " targetFloor=" + BossFixtureRegistrationIdentity.targetFloor);
        // #93：换体链没有旁路 —— `DraGunController` 每 1s 找一次 `BabyDragunController`，
        // 找到才置 `HasConvertedBaby = true`，`MaybeConvertToGold` 也只在它成立时才起协程
        // （`decompiled/DraGunController.cs:249-261`、`:407-415`）。场上有幼龙才可能换体，
        // 没有则换体永不发生、高级体的一切表现无从判定。本观察在 gather/入场之前启动
        // （`tests/RealPlayBossPresentationFixture.cs`），所以在这里交付幼龙来得及。
        if (AdvBaby613Observe)
        {
            AdvBaby613Probe = this;
            string owner = "com.local.etg.realplay.baby613";
            Harmony observation = new Harmony(owner);
            System.Reflection.MethodInfo method = AccessTools.Method(typeof(BabyDragunController), "BecomeEnemy",
                new Type[] { typeof(DraGunController) });
            observation.Patch(method,
                prefix: new HarmonyMethod(AccessTools.Method(typeof(RealPlayProbe), "AdvBaby613BecomePrefix")) { priority = Priority.First },
                postfix: new HarmonyMethod(AccessTools.Method(typeof(RealPlayProbe), "AdvBaby613BecomePostfix")) { priority = Priority.Last });
            Patches patches = Harmony.GetPatchInfo(method);
            int prefixes = 0, postfixes = 0;
            foreach (Patch patch in patches.Prefixes)
                if (patch.owner == owner && patch.PatchMethod.Name == "AdvBaby613BecomePrefix") prefixes++;
            foreach (Patch patch in patches.Postfixes)
                if (patch.owner == owner && patch.PatchMethod.Name == "AdvBaby613BecomePostfix") postfixes++;
            AdvBaby613HooksBound = prefixes == 1 && postfixes == 1;
            BossFixtureLogBoth("BABY613-CALLS-INSTALL tick=" + Environment.TickCount + " frame=" + Time.frameCount
                + " role=" + role + " method=" + method.DeclaringType.FullName + "." + method.Name
                + " prefixes=" + prefixes + " postfixes=" + postfixes);
        }
        // 默认只交付给 A；#613 可指定另一端真实领取，不能两端各造一具。
        if (role == AdvBaby613GrantRole) AdvGrantBabyDragun(room);
        while (!AdvSummaryEmitted)
        {
            // 每帧更新真实对象生命周期；日志仅保留变化点和死亡段 20Hz 读数。
            SampleAdvancedDragun(room, "fight");
            yield return null;
        }
    }

    private static void AdvBaby613BecomePrefix(BabyDragunController __instance, DraGunController __0,
        out AdvBaby613Call __state)
    {
        RealPlayProbe probe = AdvBaby613Probe;
        __state = new AdvBaby613Call();
        __state.call = ++probe.AdvBaby613PrefixCalls;
        __state.sourceSlot = probe.Field<byte>("mySlot");
        __state.babyId = __instance.GetInstanceID();
        __state.wasEnemy = __instance.IsEnemy;
        __state.orbital = __instance.GetComponent<PlayerOrbital>();
        __state.owner = __state.orbital == null ? null : __state.orbital.Owner;
        __state.itemId = -1;
        __state.pickupId = __state.orbital == null || __state.orbital.SourceItem == null
            ? -1 : __state.orbital.SourceItem.PickupObjectId;
        __state.passiveCount = -1;
        if (__state.orbital != null)
            foreach (object entry in probe.Field<System.Collections.IEnumerable>("companionLocalLive"))
            {
                if (Member<UnityEngine.Object>(entry, "target") != __state.orbital) continue;
                __state.key = Member<uint>(entry, "key");
                __state.itemId = Member<int>(entry, "itemId");
                break;
            }
        if (__state.key == 0)
            foreach (System.Collections.IDictionary slots in probe.Field<System.Collections.IDictionary>("companionProxies").Values)
                foreach (object proxy in slots.Values)
                {
                    if (Member<GameObject>(proxy, "go") != __instance.gameObject) continue;
                    __state.key = Member<uint>(proxy, "key");
                    __state.itemId = Member<int>(proxy, "itemId");
                    __state.sourceSlot = (byte)Member<int>(proxy, "slot");
                }
        if (__state.owner != null && __state.pickupId >= 0)
        {
            __state.passiveCount = 0;
            foreach (PassiveItem item in __state.owner.passiveItems)
                if (item.PickupObjectId == __state.pickupId) __state.passiveCount++;
        }
        probe.BossFixtureLogBoth("BABY613-CONVERT-PRE tick=" + Environment.TickCount + " frame=" + Time.frameCount
            + " role=" + probe.role + " call=" + __state.call + " baby=" + __state.babyId
            + " slot=" + probe.Field<byte>("mySlot") + " sourceSlot=" + __state.sourceSlot + " key=" + __state.key
            + " item=" + __state.itemId + " sourcePickup=" + __state.pickupId
            + " ownerPrimary=" + (__state.owner != null && __state.owner == GameManager.Instance.PrimaryPlayer ? 1 : 0)
            + " isEnemy=" + (__state.wasEnemy ? 1 : 0) + " orbital=" + (__state.orbital != null ? 1 : 0)
            + " listed=" + (__state.owner != null && __state.owner.orbitals.Contains(__state.orbital) ? 1 : 0)
            + " passiveCount=" + __state.passiveCount
            + " dragun=" + (__0 == null ? 0 : __0.GetInstanceID())
            + " engaged=" + (__0 == null || __0.aiActor == null ? -1 : (__0.aiActor.HasBeenEngaged ? 1 : 0))
            + " converted=" + (__0 == null ? -1 : (__0.HasConvertedBaby ? 1 : 0)));
    }

    private static void AdvBaby613BecomePostfix(BabyDragunController __instance, AdvBaby613Call __state)
    {
        RealPlayProbe probe = AdvBaby613Probe;
        probe.AdvBaby613PostfixCalls++;
        bool isEnemy = __instance != null && __instance.IsEnemy;
        if (!__state.wasEnemy && isEnemy) probe.AdvBaby613Conversions++;
        int passiveCount = -1;
        if (__state.owner != null && __state.pickupId >= 0)
        {
            passiveCount = 0;
            foreach (PassiveItem item in __state.owner.passiveItems)
                if (item.PickupObjectId == __state.pickupId) passiveCount++;
        }
        probe.BossFixtureLogBoth("BABY613-CONVERT-POST tick=" + Environment.TickCount + " frame=" + Time.frameCount
            + " role=" + probe.role + " call=" + __state.call + " baby=" + __state.babyId
            + " key=" + __state.key + " sourceSlot=" + __state.sourceSlot + " sourcePickup=" + __state.pickupId
            + " ownerPresentAfter=" + (__state.orbital != null && __state.orbital.Owner != null ? 1 : 0)
            + " wasEnemy=" + (__state.wasEnemy ? 1 : 0) + " isEnemy=" + (isEnemy ? 1 : 0)
            + " orbital=" + (__state.orbital != null ? 1 : 0)
            + " listed=" + (__state.owner != null && __state.owner.orbitals.Contains(__state.orbital) ? 1 : 0)
            + " passiveBefore=" + __state.passiveCount + " passiveAfter=" + passiveCount
            + " parent=" + (__instance == null || __instance.Parent == null ? 0 : __instance.Parent.GetInstanceID()));
    }

    // #93：幼龙道具（`BabyDragunItem`）的 id。取自真实 prefab 的
    // `GungeonEggItem.BabyDragunItemId` 字段（UnityPy 直读
    // `EtG_Data/StreamingAssets/Assets/brave_resources_001`，实测值 735），
    // 不是按名字猜的。交付后由原生 `PlayerOrbital` 自行生成
    // `BabyDragunController`，再被 `DraGunController` 找到并转换。
    private const int AdvBabyDragunItemId = 735;

    private void AdvGrantBabyDragun(RoomHandler room)
    {
        try
        {
            if (GameManager.Instance == null || GameManager.Instance.PrimaryPlayer == null)
            {
                BossFixtureLogBoth("ADVDRAGUN-BABY grant=skipped reason=no-primary-player");
                return;
            }
            PickupObject item = PickupObjectDatabase.GetById(AdvBabyDragunItemId);
            if (item == null)
            {
                BossFixtureLogBoth("ADVDRAGUN-BABY grant=failed reason=no-such-item id=" + AdvBabyDragunItemId);
                return;
            }
            item.Pickup(GameManager.Instance.PrimaryPlayer);
            BossFixtureLogBoth("ADVDRAGUN-BABY grant=ok id=" + AdvBabyDragunItemId
                + " role=" + role + " slot=" + Field<byte>("mySlot")
                + " prefab=" + item.name + " type=" + item.GetType().Name);
        }
        catch (Exception error)
        {
            BossFixtureLogBoth("ADVDRAGUN-BABY grant=failed " + error.GetType().Name + ": " + error.Message);
        }
    }

    internal void SampleAdvancedDragun(RoomHandler room, string phase)
    {
        AdvFacts.samples++;
        // GO-93-P ④「弹幕数量与原生一致（不得减弹/降特效换性能）」。
        // 两端各读一次原生全表，只读不干预。按 0.5s 节流写时序行：
        // 逐帧写会有两万多行，而 0.5s 足以看清峰值与分布，
        // 也不至于把日志变成新的性能负担（那正是本判据要排除的事）。
        try
        {
            var shots = StaticReferenceManager.AllProjectiles;
            AdvFacts.liveProjectiles = shots == null ? -1 : shots.Count;
            if (AdvFacts.liveProjectiles > AdvFacts.liveProjectilesMax)
                AdvFacts.liveProjectilesMax = AdvFacts.liveProjectiles;
            float now = Time.realtimeSinceStartup;
            if (now - AdvProjectileSampleAt >= 0.5f)
            {
                AdvProjectileSampleAt = now;
                BossFixtureLogBoth("ADVDRAGUN-PROJ t=" + now.ToString("0.0", CultureInfo.InvariantCulture)
                    + " n=" + AdvFacts.liveProjectiles);
            }
        }
        catch (Exception) { AdvFacts.liveProjectiles = -1; }
        try
        {
            // #613 opt-in：原生 sprite / 客机实际绘制件，加主机最近一次采样的 pose 缓存；不写产品或原生状态。
            if (AdvBaby613Observe && Time.realtimeSinceStartup >= AdvBaby613SampleAt)
            {
                AdvBaby613SampleAt = Time.realtimeSinceStartup + 0.05f;
                PlayerController sourcePlayer = GameManager.Instance.PrimaryPlayer;
                System.Text.StringBuilder owners = new System.Text.StringBuilder(256);
                owners.Append("slot=").Append(Field<byte>("mySlot"))
                    .Append(" hosting=").Append(Field<bool>("hosting") ? 1 : 0);
                int heldBaby = 0;
                foreach (PassiveItem item in sourcePlayer.passiveItems)
                    if (item.PickupObjectId == AdvBabyDragunItemId) heldBaby++;
                owners.Append(" held735=").Append(heldBaby);
                System.Collections.IEnumerable locals = Field<System.Collections.IEnumerable>("companionLocalLive");
                foreach (object entry in locals)
                {
                    PlayerOrbital orbital = Member<UnityEngine.Object>(entry, "target") as PlayerOrbital;
                    if (orbital == null) continue;
                    BabyDragunController localBaby = orbital.GetComponent<BabyDragunController>();
                    if (localBaby == null) continue;
                    int pickupId = orbital.SourceItem != null ? orbital.SourceItem.PickupObjectId : -1;
                    bool mimic = false;
                    if (orbital.SourceItem == null)
                        foreach (PassiveItem passive in sourcePlayer.passiveItems)
                        {
                            CompanionItem companion = passive as CompanionItem;
                            if (companion == null || companion.ExtantCompanion != orbital.gameObject) continue;
                            pickupId = companion.PickupObjectId;
                            mimic = companion.BabyGoodMimicOrbitalOverridden;
                            break;
                        }
                    owners.Append(" local=").Append(Member<uint>(entry, "key"))
                        .Append(',').Append(Member<int>(entry, "itemId")).Append(',').Append(pickupId)
                        .Append(',').Append(mimic ? 1 : 0).Append(',').Append(orbital.Owner == sourcePlayer ? 1 : 0)
                        .Append(',').Append(localBaby.IsEnemy ? 1 : 0).Append(',').Append(localBaby.Segments.Count);
                }
                System.Collections.IDictionary allProxies = Field<System.Collections.IDictionary>("companionProxies");
                foreach (System.Collections.IDictionary slotProxies in allProxies.Values)
                    foreach (object proxy in slotProxies.Values)
                    {
                        if (Member<int>(proxy, "itemId") != AdvBabyDragunItemId) continue;
                        GameObject proxyRoot = Member<GameObject>(proxy, "go");
                        owners.Append(" proxy=").Append(Member<int>(proxy, "slot"))
                            .Append(',').Append(Member<uint>(proxy, "key")).Append(',').Append(Member<int>(proxy, "itemId"))
                            .Append(',').Append(Member<bool>(proxy, "hasDefinition") ? 1 : 0)
                            .Append(',').Append(proxyRoot != null ? 1 : 0)
                            .Append(',').Append(proxyRoot != null && proxyRoot.GetComponent<BabyDragunController>() != null ? 1 : 0)
                            .Append(',').Append(proxyRoot != null && proxyRoot.GetComponent<PlayerOrbital>() != null ? 1 : 0);
                    }
                AIActor observedBoss = role == "A" ? BossFixtureFindBoss(room) : BossFixtureFindReplicaBoss();
                DraGunController observedDragun = observedBoss == null ? null : observedBoss.GetComponent<DraGunController>();
                if (observedDragun == null) owners.Append(" dragun=none");
                else owners.Append(" dragun=").Append(observedDragun.GetInstanceID())
                    .Append(',').Append(observedDragun.enabled ? 1 : 0)
                    .Append(',').Append(observedDragun.gameObject.activeInHierarchy ? 1 : 0)
                    .Append(',').Append(observedBoss.HasBeenEngaged ? 1 : 0)
                    .Append(',').Append(observedDragun.HasConvertedBaby ? 1 : 0)
                    .Append(',').Append(observedDragun.isAdvanced ? 1 : 0);
                string ownerState = owners.ToString();
                AdvBaby613OwnerSamples++;
                AdvBaby613OwnerTick = Environment.TickCount;
                AdvBaby613OwnerFrame = Time.frameCount;
                if (ownerState != AdvBaby613OwnersLast)
                {
                    AdvBaby613OwnersLast = ownerState;
                    BossFixtureLogBoth("BABY613-OWNERS tick=" + Environment.TickCount + " frame=" + Time.frameCount
                        + " role=" + role + " " + ownerState);
                }
                object state = Field<object>(role == "A" ? "babyDragunHost" : "babyDragunView");
                if (state == null)
                {
                    bool rootAlive = AdvBaby613LastRoot != null;
                    if (!AdvBaby613AbsentLogged || rootAlive != AdvBaby613RootAlive)
                    {
                        BossFixtureLogBoth("BABY613-ABSENT tick=" + Environment.TickCount + " frame=" + Time.frameCount
                            + " role=" + role + " lastInstance=" + AdvBaby613Instance + " lastSeq=" + AdvBaby613Sequence
                            + " rootAlive=" + (rootAlive ? 1 : 0));
                        AdvBaby613AbsentLogged = true;
                    }
                    AdvBaby613RootAlive = rootAlive;
                }
                else
                {
                    AdvBaby613AbsentLogged = false;
                    AdvBaby613Instance = Member<uint>(state, "instanceKey");
                    AdvBaby613Sequence = Member<uint>(state, "sequence");
                    uint key = Member<uint>(state, "companionKey");
                    int slot = Member<byte>(state, "ownerSlot");
                    BabyDragunController baby = role == "A" ? Member<BabyDragunController>(state, "controller") : null;
                    tk2dBaseSprite[] sprites;
                    Array sent = null;
                    GameObject root;
                    if (role == "A")
                    {
                        sprites = new tk2dBaseSprite[baby == null || baby.Segments == null ? 0 : baby.Segments.Count + 1];
                        if (sprites.Length > 0)
                        {
                            sprites[0] = baby.HeadAnimator == null ? null : baby.HeadAnimator.sprite;
                            for (int i = 1; i < sprites.Length; i++)
                                sprites[i] = baby.Segments[i - 1] == null ? null : baby.Segments[i - 1].GetComponent<tk2dBaseSprite>();
                        }
                        sent = Member<Array>(state, "parts");
                        root = baby == null ? null : baby.gameObject;
                    }
                    else
                    {
                        sprites = Member<tk2dSprite[]>(state, "sprites");
                        root = Member<GameObject>(state, "root");
                    }
                    AdvBaby613LastRoot = root;
                    AdvBaby613RootAlive = root != null;
                    System.Collections.IDictionary proxies = Field<System.Collections.IDictionary>("companionProxies");
                    System.Collections.IDictionary ownerProxies = proxies[slot] as System.Collections.IDictionary;
                    bool oldProxy = ownerProxies != null && ownerProxies.Contains(key);
                    System.Text.StringBuilder row = new System.Text.StringBuilder(2048);
                    row.Append("BABY613-SAMPLE tick=").Append(Environment.TickCount).Append(" frame=").Append(Time.frameCount)
                        .Append(" role=").Append(role).Append(" instance=").Append(AdvBaby613Instance)
                        .Append(" companion=").Append(key).Append(" owner=").Append(slot).Append(" seq=").Append(AdvBaby613Sequence)
                        .Append(" count=").Append(sprites.Length).Append(" rootActive=").Append(root != null && root.activeInHierarchy ? 1 : 0)
                        .Append(" oldProxy=").Append(oldProxy ? 1 : 0);
                    for (int i = 0; i < sprites.Length; i++)
                    {
                        tk2dBaseSprite sprite = sprites[i];
                        if (sprite == null || sprite.renderer == null) { row.Append(" missingPart=").Append(i); continue; }
                        Vector3 position = sprite.transform.position, scale = sprite.transform.lossyScale;
                        Color color = sprite.color;
                        Material material = sprite.renderer.sharedMaterial;
                        string shader = material == null || material.shader == null ? "MISSING" : material.shader.name;
                        string texture = material == null || material.mainTexture == null ? "MISSING" : material.mainTexture.name;
                        int flags = (sprite.renderer.enabled && sprite.gameObject.activeInHierarchy ? 1 : 0)
                            | (sprite.FlipX ? 2 : 0) | (sprite.FlipY ? 4 : 0);
                        row.AppendFormat(CultureInfo.InvariantCulture,
                            " part={0},{1},{2:R},{3:R},{4:R},{5:R},{6:R},{7:R},{8:R},{9},{10},{11:R},{12:R},{13:R},{14:R},{15},{16},{17}",
                            i, sprite.spriteId, position.x, position.y, position.z, sprite.transform.eulerAngles.z,
                            scale.x, scale.y, sprite.HeightOffGround, flags, sprite.gameObject.layer,
                            color.r, color.g, color.b, color.a, Uri.EscapeDataString(shader), Uri.EscapeDataString(texture),
                            Uri.EscapeDataString(material == null ? "MISSING" : material.name));
                        if (sent != null)
                        {
                            object part = sent.GetValue(i);
                            row.AppendFormat(CultureInfo.InvariantCulture,
                                " tx={0},{1},{2:R},{3:R},{4:R},{5:R},{6:R},{7:R},{8:R},{9}",
                                Member<byte>(part, "Index"), Member<ushort>(part, "SpriteId"), Member<float>(part, "X"),
                                Member<float>(part, "Y"), Member<float>(part, "Z"), Member<float>(part, "Angle"),
                                Member<float>(part, "ScaleX"), Member<float>(part, "ScaleY"), Member<float>(part, "HeightOffGround"),
                                Member<byte>(part, "Flags"));
                        }
                    }
                    BossFixtureLogBoth(row.ToString());
                }
            }
            if (role == "A") SampleAdvancedHost(room, phase); else SampleAdvancedClient(room, phase);
        }
        catch (Exception error) { BossFixtureLogBoth("ADVDRAGUN-SAMPLE-FAILED role=" + role + " " + error.Message); }
    }

    private static float AdvMaterialFloat(Material material, string property)
    {
        if (material == null) return -1f;
        try { if (!material.HasProperty(property)) return -1f; return material.GetFloat(property); }
        catch (Exception) { return -1f; }
    }

    private static bool AdvAlive(HealthHaver health) { return health != null && health.IsAlive; }

    // #93 N1：入场替身的计数。原生 `AdvancedDraGunIntroDoer.PlayerWalkedIn` 把
    // `IntroDummy` / `IntroDummy/baby` / `IntroDummy/vfx` 三个子物件 SetActive(true)、
    // 并把本体 renderer 关掉（`decompiled/AdvancedDraGunIntroDoer.cs:41-43/:55`）。
    // 夹具只回答「这三具在不在、亮不亮」，不替产品判 PASS。
    private static void AdvCountIntroDummies(AIActor actor, out int parts, out int lit)
    {
        parts = 0; lit = 0;
        if (actor == null) return;
        string[] names = { "IntroDummy", "IntroDummy/baby", "IntroDummy/vfx" };
        for (int i = 0; i < names.Length; i++)
        {
            Transform node = actor.transform.Find(names[i]);
            if (node == null || !node.gameObject.activeInHierarchy) continue;
            parts++;
            tk2dBaseSprite sprite = node.GetComponent<tk2dBaseSprite>();
            if (sprite != null && sprite.renderer != null && sprite.renderer.enabled) lit++;
        }
    }

    // #93 N4：死亡演出里三具独立动画器各自的实播剪辑（`AdvancedDraGunDeathController.cs:66-75`
    // 给 LeftHand/RightHand 播 `predeath`、`:110` 给 head 播 `predeath`、`:113` 再播 `death`）。
    // 手臂上的 `Animation`（Unity 内置）不是 tk2d，夹具读不到它的剪辑名，只读 tk2d 侧。
    // 同时带 spriteId：0xAD 只传 spriteId + collection，跨端比对只能靠帧号。
    private static string AdvArmClips(AIActor actor)
    {
        if (actor == null) return "MISSING(field-absent)";
        DraGunController controller = actor.GetComponent<DraGunController>();
        if (controller == null || controller.leftArm == null || controller.rightArm == null) return "no-controller";
        return AdvClipOf(controller.leftArm.transform.Find("LeftHand"))
            + ">" + AdvClipOf(controller.rightArm.transform.Find("RightHand"))
            + ">" + (controller.head != null && controller.head.aiAnimator != null
                ? AdvClipOf(controller.head.aiAnimator.transform) : "head:none");
    }

    private static string AdvClipOf(Transform node)
    {
        if (node == null) return "none";
        tk2dSpriteAnimator animator = node.GetComponent<tk2dSpriteAnimator>();
        if (animator == null || animator.CurrentClip == null) return node.name + ":-";
        tk2dBaseSprite sprite = animator.Sprite;
        return node.name + ":" + animator.CurrentClip.name
            + "#" + (sprite != null ? sprite.spriteId : -1);
    }

    // 去重只看**剪辑名**。帧号每帧都在变，拿整行去重会让缓冲区在 idle 段就填满
    // （窗口 `go93-clientarm-native-c` 实测：24 条全落在 305–308 秒，头还没到 explode）。
    private static string AdvClipKey(string row)
    {
        if (row == null) return null;
        System.Text.StringBuilder text = new System.Text.StringBuilder(row.Length);
        bool skipping = false;
        for (int i = 0; i < row.Length; i++)
        {
            char c = row[i];
            if (c == '#') { skipping = true; continue; }
            if (c == '>') { skipping = false; text.Append(c); continue; }
            if (!skipping) text.Append(c);
        }
        return text.ToString();
    }

    // #93：把「已死但还没销毁」的高级体捞回来。`BossFixtureFindBoss` 只认 IsAlive，
    // 死亡那一帧它立刻返回 null，deathClip/deathView 永远采不到。
    private AIActor AdvFindDyingAdvancedBoss(RoomHandler room)
    {
        if (room == null) return null;
        try
        {
            var enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies == null) return null;
            for (int i = 0; i < enemies.Count; i++)
            {
                AIActor enemy = enemies[i];
                if (enemy == null || enemy.healthHaver == null) continue;
                if (!BossFixtureIsTargetGuid(enemy.EnemyGuid)) continue;
                if (enemy.healthHaver.IsAlive) continue;
                DraGunController controller = enemy.GetComponent<DraGunController>();
                if (controller != null && controller.isAdvanced) return enemy;
            }
        }
        catch (Exception) { }
        return null;
    }

    // `AdvancedDraGunDeathController.Start()` 把 RoarDummy 的 animator 缓存起来
    // （decompiled/AdvancedDraGunDeathController.cs:18），死亡时由它播 "death"。
    private static tk2dSpriteAnimator AdvFindRoarDummyAnimator(AIActor actor)
    {
        if (actor == null) return null;
        try
        {
            Transform roar = actor.transform.Find("RoarDummy");
            return roar == null ? null : roar.GetComponent<tk2dSpriteAnimator>();
        }
        catch (Exception) { return null; }
    }

    // #623：缓存实际观察过的对象，离表/health=0 不代表 Unity root 已销毁。
    private AIActor Adv623Actor;
    private GameObject Adv623SourceRoot, Adv623DrawnRoot;
    private tk2dBaseSprite Adv623Source, Adv623Drawn;
    private int Adv623ActorId, Adv623SourceRootId, Adv623SourceId, Adv623DrawnId, Adv623DrawnRootId;
    private int Adv623Entity = -1, AdvMirrorEntity = -1;
    private uint Adv623PartKey;
    private string Adv623PartPath = "MISSING", Adv623Last = "";
    private readonly System.Collections.Generic.List<GameObject> Adv623DrawnRoots = new System.Collections.Generic.List<GameObject>();
    private float Adv623DeathAt = -1f, Adv623SampleAt;
    private int Adv623ShotStage, Adv623AlphaStage;
    private bool Adv623RootGoneShot;
    // 即使 B 的 alpha 未变，也在预登记的末段时间点取图，不能只让“变化的一端”有像素输入。
    private readonly float[] Adv623ShotTimes = { 0f, 12.5f, 13.25f, 14f, 16.5f };

    private void AdvSampleRoarDummyOverride(bool deathObserved)
    {
        AIActor actor = Adv623Actor;
        if (actor != null)
        {
            Adv623ActorId = actor.GetInstanceID();
            Adv623SourceRoot = actor.gameObject;
            Adv623SourceRootId = Adv623SourceRoot.GetInstanceID();
            Transform roar = actor.transform.Find("RoarDummy");
            if (roar != null) Adv623Source = roar.GetComponent<tk2dBaseSprite>();
            System.Collections.IDictionary parts = AdvMirrorParts(actor);
            if (parts != null)
            {
                Adv623Entity = AdvMirrorEntity;
                foreach (System.Collections.DictionaryEntry part in parts)
                {
                    tk2dBaseSprite source = Member<tk2dBaseSprite>(part.Value, "source");
                    tk2dBaseSprite drawn = Member<tk2dBaseSprite>(part.Value, "sprite");
                    if (role != "A" && drawn != null && !Adv623DrawnRoots.Contains(drawn.gameObject))
                        Adv623DrawnRoots.Add(drawn.gameObject);
                    if (source == null || source != Adv623Source) continue;
                    Adv623PartKey = Member<uint>(part.Value, "key");
                    Adv623PartPath = Member<string>(part.Value, "path");
                    if (role != "A" && drawn != null) Adv623Drawn = drawn;
                }
            }
            if (role == "A") Adv623Drawn = Adv623Source;
            if (Adv623Source != null) Adv623SourceId = Adv623Source.GetInstanceID();
            if (Adv623Drawn != null)
            {
                Adv623DrawnId = Adv623Drawn.GetInstanceID();
                Adv623DrawnRoot = Adv623Drawn.gameObject;
                Adv623DrawnRootId = Adv623DrawnRoot.GetInstanceID();
            }
        }
        if (Adv623SourceRootId == 0) return; // 尚未观察到高级体，不补造身份/退休。
        float now = Time.realtimeSinceStartup;
        string utc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        int tick = Environment.TickCount, frame = Time.frameCount;
        if (deathObserved && Adv623DeathAt < 0f)
        {
            Adv623DeathAt = now;
            BossFixtureLogBoth("ADVDRAGUN-623-DEATH role=" + role + " tick=" + tick + " frame=" + frame
                + " utc=" + utc + " entity=" + Adv623Entity + " actor=" + Adv623ActorId
                + " evidence=" + (role == "A" ? "native-health-death" : "replica-death-retained"));
        }
        bool sourceRootAlive = Adv623SourceRoot != null, drawnRootAlive = Adv623DrawnRoot != null;
        int drawnRootsAlive = 0;
        foreach (GameObject root in Adv623DrawnRoots) if (root != null) drawnRootsAlive++;
        if (role == "A")
        {
            if (!sourceRootAlive)
            {
                AdvFacts.advancedRetired = true;
                AdvFacts.advancedAlive = false;
            }
        }
        else if (!sourceRootAlive && Adv623DrawnRoots.Count > 0 && drawnRootsAlive == 0)
            AdvFacts.clientRetired = true;

        // B 必须读 source->sprite 对应的实际镜像 renderer.material；source 只用来绑定挂点。
        Renderer renderer = Adv623Drawn == null ? null : Adv623Drawn.renderer;
        Material material = renderer == null ? null : renderer.material;
        bool hasOverride = material != null && material.HasProperty("_OverrideColor");
        Color value = hasOverride ? material.GetColor("_OverrideColor") : new Color(-1f, -1f, -1f, -1f);
        string rgba = hasOverride ? String.Format(CultureInfo.InvariantCulture, "{0:R},{1:R},{2:R},{3:R}",
            value.r, value.g, value.b, value.a) : "MISSING";
        string text = "entity=" + Adv623Entity + " actor=" + Adv623ActorId
            + " binding=RoarDummy partKey=" + Adv623PartKey + " path=" + Uri.EscapeDataString(Adv623PartPath)
            + " sourceRoot=" + Adv623SourceRootId + " source=" + Adv623SourceId
            + " drawnRoot=" + Adv623DrawnRootId + " drawn=" + Adv623DrawnId
            + " drawnSpriteId=" + (Adv623Drawn == null ? -1 : Adv623Drawn.spriteId)
            + " sourcePresent=" + (Adv623Source != null ? 1 : 0) + " drawnPresent=" + (Adv623Drawn != null ? 1 : 0)
            + " sourceRootAlive=" + (sourceRootAlive ? 1 : 0) + " drawnRootAlive=" + (drawnRootAlive ? 1 : 0)
            + " drawnRoots=" + drawnRootsAlive + "/" + Adv623DrawnRoots.Count
            + " sourceRootActive=" + (sourceRootAlive && Adv623SourceRoot.activeInHierarchy ? 1 : 0)
            + " drawnRootActive=" + (drawnRootAlive && Adv623DrawnRoot.activeInHierarchy ? 1 : 0)
            + " renderer=" + (renderer == null ? 0 : renderer.GetInstanceID())
            + " rendererOn=" + (renderer != null && renderer.enabled ? 1 : 0)
            + " rendererVisible=" + (renderer != null && renderer.isVisible ? 1 : 0)
            + " material=" + (material == null ? 0 : material.GetInstanceID())
            + " shader=" + Uri.EscapeDataString(material == null || material.shader == null ? "MISSING" : material.shader.name)
            + " keywords=" + Uri.EscapeDataString(material == null ? "MISSING" : String.Join(",", material.shaderKeywords))
            + " hasOverride=" + (hasOverride ? 1 : 0) + " override=" + rgba
            + " deathObserved=" + (Adv623DeathAt >= 0f ? 1 : 0)
            + " retired=" + (role == "A" ? (AdvFacts.advancedRetired ? 1 : 0) : (AdvFacts.clientRetired ? 1 : 0));

        string shotReason = "";
        if (Adv623DeathAt >= 0f)
        {
            float elapsed = now - Adv623DeathAt;
            if (Adv623ShotStage < Adv623ShotTimes.Length && elapsed >= Adv623ShotTimes[Adv623ShotStage])
                shotReason = "death-offset-" + Adv623ShotTimes[Adv623ShotStage++].ToString("0.00", CultureInfo.InvariantCulture);
            if (hasOverride && Adv623AlphaStage < 2 && value.a >= (Adv623AlphaStage == 0 ? 0.5f : 1f))
                shotReason += "-alpha-" + (++Adv623AlphaStage);
            if (!sourceRootAlive && !Adv623RootGoneShot)
            {
                Adv623RootGoneShot = true;
                shotReason += "-source-root-gone";
            }
        }
        bool logSample = text != Adv623Last || (Adv623DeathAt >= 0f && sourceRootAlive && now >= Adv623SampleAt);
        if (logSample || shotReason.Length > 0)
        {
            Adv623Last = text;
            Adv623SampleAt = now + 0.05f;
            BossFixtureLogBoth("ADVDRAGUN-ROAR-OVERRIDE role=" + role + " tick=" + tick + " frame=" + frame
                + " utc=" + utc + " realtime=" + now.ToString("R", CultureInfo.InvariantCulture) + " " + text);
        }
        if (shotReason.Length > 0)
        {
            string name = "adv623-" + role + "-f" + frame + ".png";
            CaptureProbeScreenshot(System.IO.Path.Combine(System.IO.Path.Combine(output, "screenshots"), name));
            // ScreenCapture 异步取帧：这是请求时刻，不冒充文件已完成/实际像素已判定。
            BossFixtureLogBoth("ADVDRAGUN-623-SHOT role=" + role + " tick=" + tick + " frame=" + frame
                + " requestedUtc=" + utc + " realtime=" + now.ToString("R", CultureInfo.InvariantCulture)
                + " name=" + name + " reason=" + shotReason + " drawn=" + Adv623DrawnId + " override=" + rgba);
        }
    }

    private void SampleAdvancedHost(RoomHandler room, string phase)
    {
        // #93：`BossFixtureFindBoss` 只返回 IsAlive 的 boss，一旦高级体血量归零就立刻返回 null，
        // 于是死亡那一帧的 animator 永远采不到 ⇒ 摘要里 deathClip 恒为 MISSING。
        // 这里先用同一套家族判定把**已死但还没被销毁**的那具也捞回来，采完再走原逻辑。
        AIActor boss = BossFixtureFindBoss(room);
        DraGunController liveController = boss == null ? null : boss.GetComponent<DraGunController>();
        if (liveController != null && liveController.isAdvanced) Adv623Actor = boss;
        // 已观察引用不依赖 GetActiveEnemies：死亡导演离表后仍继续采真实 root。
        AIActor dying = Adv623Actor != null && !AdvAlive(Adv623Actor.healthHaver)
            ? Adv623Actor : AdvFindDyingAdvancedBoss(room);
        if (dying != null) Adv623Actor = dying;
        if (dying != null && AdvFacts.advancedSeen)
        {
            AdvFacts.advancedAlive = false;
            // #93：高级体的死亡表现不在本体上。`decompiled/AdvancedDraGunDeathController.cs:53-58`
            // 先 `ToggleRenderers(false)` 把本体藏掉，再让 **RoarDummy** 播 "death"
            // （`:57-61`），之后才是左右臂的 `DraGunLeftAdvancedDeath` / 右手 `predeath`
            // （`:66-75`）。所以读本体的 animator 只能读到死前的 body_idle——
            // 那是判据读错了对象，不是死亡剪辑不存在。
            tk2dSpriteAnimator roar = AdvFindRoarDummyAnimator(dying);
            if (roar != null && roar.CurrentClip != null && !String.IsNullOrEmpty(roar.CurrentClip.name))
                AdvFacts.deathClip = roar.CurrentClip.name;
            else
            {
                tk2dSpriteAnimator own = dying.sprite == null ? null
                    : dying.sprite.GetComponent<tk2dSpriteAnimator>();
                if (own != null && own.CurrentClip != null && !String.IsNullOrEmpty(own.CurrentClip.name))
                    AdvFacts.deathClip = own.CurrentClip.name;
            }
            // #93 N4：死亡演出里三具独立动画器（leftHand / rightHand / head）。死亡前它们
            // 各播各的（`AdvancedDraGunDeathController.cs:66-75/:110-119`），只看本体 clip
            // 会把整段当成「一个动画」。仍只有一次性的峰值日志，逐帧比对留给后续窗口。
            AdvFacts.armClips = AdvArmClips(dying);
            // 逐帧采样只保留**变化点**：同一具动画器换剪辑才记一条。
            // 30 具子精灵 × 每帧采样会把日志撑爆，而去重后这一段实际只有个位数条。
            if (AdvFacts.armSteps == null) AdvFacts.armSteps = new System.Collections.Generic.List<string>();
            if (AdvFacts.armSteps.Count < 24)
            {
                string step = AdvFacts.armClips;
                if (AdvFacts.armSteps.Count == 0
                    || AdvClipKey(AdvFacts.armSteps[AdvFacts.armSteps.Count - 1]) != AdvClipKey(step))
                { AdvFacts.armSteps.Add(step); BossFixtureLogBoth("ADVDRAGUN-ARMSTEP " + step); }
            }
            // 本体 renderer 被关掉就是 `ToggleRenderers(false)` 生效的证据。
            if (dying.sprite != null && dying.sprite.renderer != null && !dying.sprite.renderer.enabled)
                AdvFacts.advancedDeathView = true;
        }
        AdvSampleRoarDummyOverride(dying != null);
        if (boss == null) return;
        AdvFacts.hostSeen = true;
        DraGunController controller = boss.GetComponent<DraGunController>();
        if (controller != null && !controller.isAdvanced)
        {
            AdvFacts.normalBodySeen = true;
            if (controller.HasConvertedBaby) AdvFacts.convertedBaby = true;
            // #93 N3：旧体的子精灵数。换体后这具被 `Object.Destroy`（`DraGunController.cs:505`），
            // 所以只能在其存活期间累计最大值；换体后夹具再看客机的镜像表还在不在。
            int normalParts = 0;
            foreach (tk2dBaseSprite part in boss.GetComponentsInChildren<tk2dBaseSprite>(true))
                if (part != null && part.renderer != null && part.renderer.enabled) normalParts++;
            if (normalParts > AdvFacts.oldBodyParts) AdvFacts.oldBodyParts = normalParts;
            string normalLine = "ADVDRAGUN-HOST phase=" + phase + " advanced=0 convertedBaby=" + (AdvFacts.convertedBaby ? "1" : "0");
            if (normalLine != AdvLastHost) { AdvLastHost = normalLine; BossFixtureLogBoth(normalLine); }
            return;
        }
        if (controller == null || !controller.isAdvanced)
        {
            string unknownLine = "ADVDRAGUN-HOST phase=" + phase + " advanced=unknown";
            if (unknownLine != AdvLastHost) { AdvLastHost = unknownLine; BossFixtureLogBoth(unknownLine); }
            return;
        }
        AdvFacts.advancedSeen = true;
        // #93 N1：入场替身三具（只在入场段存在，见 `AdvancedDraGunIntroDoer.DoIntro` 末尾
        // `SetActive(false)`）。记最大值，摘要读峰值。
        int dummyParts, dummyLit;
        AdvCountIntroDummies(boss, out dummyParts, out dummyLit);
        if (dummyParts > AdvFacts.introDummyParts) AdvFacts.introDummyParts = dummyParts;
        if (dummyLit > AdvFacts.introDummyLit) AdvFacts.introDummyLit = dummyLit;
        // #93：`advancedIntroEnded` 以前是个**死字段**——只出现在结构体和格式串里，
        // 从没有一处赋值，于是每一轮都印 0，被当成「入场没走完」的产品缺口。
        // 真正的产品信号是 `DraGunController.HasDoneIntro`：只有
        // `decompiled/AdvancedDraGunIntroDoer.cs:120`（EndIntro）会置 true。
        if (controller.HasDoneIntro) AdvFacts.advancedIntroEnded = true;
        if (AdvFacts.normalBodySeen) AdvFacts.oldBodyGone = true;
        if (boss.GetComponent<AdvancedDraGunDeathController>() != null) AdvFacts.advancedDeathPresent = true;
        HealthHaver health = boss.healthHaver;
        AdvFacts.advancedAlive = AdvAlive(health);
        tk2dSpriteAnimator animator = boss.sprite == null ? null : boss.sprite.GetComponent<tk2dSpriteAnimator>();
        if (animator != null && animator.CurrentClip != null && !String.IsNullOrEmpty(animator.CurrentClip.name))
        {
            AdvFacts.advancedClip = animator.CurrentClip.name;
            if (!AdvAlive(health)) AdvFacts.deathClip = animator.CurrentClip.name;
        }
        if (boss.sprite != null && boss.sprite.renderer != null)
        {
            Material material = boss.sprite.renderer.material;
            float crack = AdvMaterialFloat(material, "_CrackAmount");
            float charAmount = AdvMaterialFloat(material, "_CharAmount");
            // #93：裂纹是**衰减**的（实测 0.45 → 0.32 → 0.19 → 0.06 → 0.00），
            // 覆盖写会在记账时只剩末尾的 0.00，读起来像"从未金化"。记峰值。
            if (crack >= 0f && crack > AdvCrackAmountMax) AdvCrackAmountMax = crack;
            if (charAmount >= 0f && charAmount > AdvCrackCharMax) AdvCrackCharMax = charAmount;
            AdvFacts.crackAmount = AdvCrackAmountMax.ToString("0.00", CultureInfo.InvariantCulture);
            AdvFacts.crackChar = AdvCrackCharMax.ToString("0.00", CultureInfo.InvariantCulture);
            if (!AdvAlive(health) && boss.sprite.renderer.enabled) AdvFacts.advancedDeathView = true;
        }
        string line = "ADVDRAGUN-HOST phase=" + phase + " advanced=1 clip=" + AdvFacts.advancedClip
            + " alive=" + (AdvAlive(health) ? "1" : "0") + " crack=" + AdvFacts.crackAmount;
        if (line != AdvLastHost) { AdvLastHost = line; BossFixtureLogBoth(line); }
    }

    private void SampleAdvancedClient(RoomHandler room, string phase)
    {
        AIActor replica = BossFixtureFindReplicaBoss();
        // #93 N4 客机侧：死亡后复制体已离开 `enemyStates`（产品把它交给
        // `bossChildrenRetirements` 保留），`BossFixtureFindReplicaBoss` 因此返回 null。
        // 之前这里直接 return ⇒ 客机的死亡演出整段没被采样（窗口 `go93-retain-native-e`：
        // 主机 14 条 ARMSTEP、客机 0 条）。保留期里仍要从保留表里拿同一具复制体继续采。
        if (replica == null) replica = AdvRetainedReplica();
        DraGunController controller = replica == null ? null : replica.GetComponent<DraGunController>();
        if (controller != null && controller.isAdvanced) Adv623Actor = replica;
        bool deathRetained = AdvReplicaDeathRetained(Adv623Actor);
        AdvSampleRoarDummyOverride(deathRetained);
        if (replica == null) replica = Adv623Actor;
        if (replica == null) return;
        AdvFacts.clientSeen = true;
        // #93：客机画的是产品的 0xAD 镜像件，不是复制体自己的 renderer。产品在
        // `src/EtgMultiplayerBossChildren.cs:641` 显式把 `part.source.renderer.enabled = false`
        // 交给镜像件接管（`:640` 画自建精灵）。所以读 `replica.sprite.renderer` 永远是 0，
        // 那是判据读错了对象，不是产品没画。这里按镜像表判：
        // 任一 part 的 sprite renderer 亮，就算这具 boss 在客机上可见。
        AdvFacts.clientBodySeen = AdvMirrorBodyDrawn(replica);
        if (AdvFacts.clientBodySeen) AdvFacts.clientBodyOnFrames++;
        int visible = AdvMirrorVisibleParts(replica);
        AdvFacts.clientChildrenParts = visible;
        // #93 N1 客机侧：产品按 0xAD 给替身也建了镜像件（`BossChildSources` 走
        // `GetComponentsInChildren<tk2dBaseSprite>(true)` 全子树），所以替身节点在客机上
        // 应当有自己的 part。这里只数**替身路径**的 part 与其中被点亮几个。
        int dummyParts, dummyLit;
        AdvCountMirrorParts(replica, out dummyParts, out dummyLit);
        if (dummyParts > AdvFacts.clientIntroDummyParts) AdvFacts.clientIntroDummyParts = dummyParts;
        if (dummyLit > AdvFacts.clientIntroDummyLit) AdvFacts.clientIntroDummyLit = dummyLit;
        // #93 N3 客机侧：换体后旧体那张镜像表必须退役。镜像表按敌人 id 分表
        // （`bossChildren[id]`），所以不能只看高级体那张表——要扫全表挑「actor 仍是普通体」的那些。
        // 产品在换体时把旧体摘出 `enemyStates` 并 `DropBossChildren`。
        // 「曾见过 29 → 现在 0」才是退役；从没见过就记 0/0，不当成已退役。
        int normalParts = AdvMirrorNormalParts();
        if (normalParts > AdvFacts.clientNormalParts) AdvFacts.clientNormalParts = normalParts;
        if (AdvFacts.clientAdvancedSeen && AdvFacts.clientNormalParts > 0 && normalParts == 0)
            AdvFacts.clientNormalChildrenDropped = true;
        string line = "ADVDRAGUN-CLIENT phase=" + phase + " body=" + (AdvFacts.clientBodySeen ? "1" : "0")
            + " parts=" + visible + " intros=" + BossFixtureClientIntroSprites.Count;
        if (line != AdvLastClient) { AdvLastClient = line; BossFixtureLogBoth(line); }
        // #93 N4 客机侧：0xAD 不传剪辑名，所以「客机也按同一时序播」只能比帧号。
        // 读产品镜像表里三个部件的 spriteId 序列，与主机那条 `armSteps` 逐项对照。
        // 三道限制都是实测逼出来的：
        //   * **不能**用 `!replica.healthHaver.IsAlive` 当死亡门：客机血量只由带 health 位的
        //     0x70 帧写入（`src/EtgMultiplayerBosses.cs:902`），主机的死亡帧不带血量，
        //     于是客机复制的 `GetCurrentHealth()` 永远停在最后一次 >0 的值
        //     （窗口 `go93-abrsplit-native-d` 实测：`clientArmSteps=0`、`advancedRetired=0`）。
        //     客机的死亡信号是「移除包 + 产品保留退休」，所以门改读产品自己的
        //     `bossChildrenRetirements` 里有没有这具复制体。
        //   * 空闲时左右手本来就在循环换帧，从入场起记会在几秒内把缓冲填满。
        //   * 按 0.25 秒节流——死亡演出约 11 秒，逐帧记同样会填满。
        if (!AdvReplicaDeathRetained(replica)) return;
        if (Time.realtimeSinceStartup - AdvClientArmSampleAt < 0.25f) return;
        AdvClientArmSampleAt = Time.realtimeSinceStartup;
        string armRow = AdvClientArmSprites(replica);
        if (AdvFacts.clientArmSteps == null)
            AdvFacts.clientArmSteps = new System.Collections.Generic.List<string>();
        if (AdvFacts.clientArmSteps.Count < 60)
        {
            AdvFacts.clientArmSteps.Add(armRow);
            BossFixtureLogBoth("ADVDRAGUN-CLIENTARM " + armRow);
        }
    }

    // 产品在死亡终端把复制体登记进 `bossChildrenRetirements`（`RetainBossChildrenForDeath`），
    // 客机的死亡演出是在那之后由 `DropBossChildren` 的 `lifetime.Finished` 收尾的。
    // 这里只读那张表，用来当「死亡演出正在进行」的门，不用血量推断。
    private bool AdvReplicaDeathRetained(AIActor replica)
    {
        return replica != null && AdvRetainedReplica() == replica;
    }

    // 保留表里的那具复制体；没有就返回 null。
    private AIActor AdvRetainedReplica()
    {
        try
        {
            System.Collections.IDictionary retirements =
                Field<System.Collections.IDictionary>("bossChildrenRetirements");
            if (retirements == null) return null;
            foreach (System.Collections.DictionaryEntry entry in retirements)
            {
                object value = entry.Value;
                if (value == null) continue;
                AIActor actor = Member<AIActor>(value, "actor");
                if (actor != null) return actor;
            }
        }
        catch (Exception) { }
        return null;
    }

    // 产品镜像表里三个关键部件的 spriteId。两条都按**身份**，不按路径名：
    //   * 用 `source` 的**变换**去认「这是哪一具」——主机侧 `AdvArmClips` 读的就是
    //     `leftArm/LeftHand`、`rightArm/RightHand`、`head.aiAnimator` 这三个变换；
    //   * 读出来的帧号必须取 `sprite`（产品自建的镜像件），**不能取 `source`**：
    //     `source` 是复制体 prefab 上那具被产品关掉的原件，它的 animator 是冻结的，
    //     帧号永远停在初始值（窗口 `go93-id-native-g` 实测 60 条全是 `46>87>43`，
    //     而那三个数正是 prefab 的初始 spriteId）。
    private string AdvClientArmSprites(AIActor replica)
    {
        DraGunController controller = replica == null ? null : replica.GetComponent<DraGunController>();
        if (controller == null || controller.leftArm == null || controller.rightArm == null) return "no-controller";
        Transform leftHand = controller.leftArm.transform.Find("LeftHand");
        Transform rightHand = controller.rightArm.transform.Find("RightHand");
        Transform head = controller.head != null && controller.head.aiAnimator != null
            ? controller.head.aiAnimator.transform : null;
        System.Collections.IDictionary table = AdvMirrorParts(replica);
        if (table == null) return "none";
        int left = -1, right = -1, headId = -1;
        foreach (System.Collections.DictionaryEntry part in table)
        {
            tk2dBaseSprite source = Member<tk2dBaseSprite>(part.Value, "source");
            tk2dBaseSprite drawn = Member<tk2dBaseSprite>(part.Value, "sprite");
            if (source == null || drawn == null) continue;
            if (left < 0 && source.transform == leftHand) left = drawn.spriteId;
            else if (right < 0 && source.transform == rightHand) right = drawn.spriteId;
            else if (headId < 0 && source.transform == head) headId = drawn.spriteId;
        }
        return left.ToString(CultureInfo.InvariantCulture) + ">"
            + right.ToString(CultureInfo.InvariantCulture) + ">"
            + headId.ToString(CultureInfo.InvariantCulture);
    }

    // 产品镜像表里，路径以 `IntroDummy` 开头的 part 属于入场替身。
    // 只读 `bossChildren[key].parts`，与 `AdvMirrorBodyDrawn` 同一张表。
    private void AdvCountMirrorParts(AIActor replica, out int dummyParts, out int dummyLit)
    {
        dummyParts = 0; dummyLit = 0;
        System.Collections.IDictionary table = AdvMirrorParts(replica);
        if (table == null) return;
        foreach (System.Collections.DictionaryEntry part in table)
        {
            string path = Member<string>(part.Value, "path");
            if (path == null || path.IndexOf("IntroDummy", StringComparison.Ordinal) < 0) continue;
            dummyParts++;
            tk2dBaseSprite sprite = Member<tk2dBaseSprite>(part.Value, "sprite");
            if (sprite != null && sprite.renderer != null && sprite.renderer.enabled) dummyLit++;
        }
    }

    // 镜像表按敌人 id 分表（`bossChildren[id]`）。换体后普通体是**另一个 id**，
    // 所以要扫全表、挑「actor 不是高级体」的那些，数它们还剩多少 part。
    private int AdvMirrorNormalParts()
    {
        int parts = 0;
        try
        {
            System.Collections.IDictionary children = Field<System.Collections.IDictionary>("bossChildren");
            if (children == null) return 0;
            foreach (System.Collections.DictionaryEntry entry in children)
            {
                object value = entry.Value;
                if (value == null) continue;
                AIActor actor = Member<AIActor>(value, "actor");
                if (actor == null) continue;
                DraGunController controller = actor.GetComponent<DraGunController>();
                if (controller != null && controller.isAdvanced) { AdvFacts.clientAdvancedSeen = true; continue; }
                System.Collections.IDictionary table = Member<System.Collections.IDictionary>(value, "parts");
                if (table != null) parts += table.Count;
            }
        }
        catch (Exception) { }
        return parts;
    }

    // 产品镜像表：`bossChildren[key].parts`，每个 part 有 `sprite` 与 `path`。
    // 与 `tests/RealPlayBossPresentationDragun.cs` 的 `BpDrBodyDrawn` 同一读法。
    private System.Collections.IDictionary AdvMirrorParts(AIActor replica)
    {
        if (replica == null) return null;
        try
        {
            System.Collections.IDictionary children = Field<System.Collections.IDictionary>("bossChildren");
            if (children == null) return null;
            foreach (System.Collections.DictionaryEntry entry in children)
            {
                object value = entry.Value;
                if (value == null) continue;
                System.Reflection.FieldInfo actorField = value.GetType().GetField("actor",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (actorField == null || !ReferenceEquals(actorField.GetValue(value), replica)) continue;
                AdvMirrorEntity = Convert.ToInt32(entry.Key);
                System.Reflection.FieldInfo partsField = value.GetType().GetField("parts",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                return partsField == null ? null : partsField.GetValue(value) as System.Collections.IDictionary;
            }
        }
        catch (Exception) { }
        return null;
    }

    private bool AdvMirrorBodyDrawn(AIActor replica)
    {
        System.Collections.IDictionary parts = AdvMirrorParts(replica);
        if (parts == null) return false;
        foreach (System.Collections.DictionaryEntry part in parts)
        {
            tk2dBaseSprite sprite = Member<tk2dBaseSprite>(part.Value, "sprite");
            if (sprite != null && sprite.renderer != null && sprite.renderer.enabled) return true;
        }
        return false;
    }

    private int AdvMirrorVisibleParts(AIActor replica)
    {
        System.Collections.IDictionary parts = AdvMirrorParts(replica);
        if (parts == null) return 0;
        int visible = 0;
        foreach (System.Collections.DictionaryEntry part in parts)
        {
            tk2dBaseSprite sprite = Member<tk2dBaseSprite>(part.Value, "sprite");
            if (sprite != null && sprite.renderer != null && sprite.renderer.enabled) visible++;
        }
        return visible;
    }


    private bool AdvSummaryEmitted;
    // 裂纹/炭化是衰减曲线，记峰值而不是末值。
    private float AdvCrackAmountMax = -1f;
    private float AdvCrackCharMax = -1f;

    internal void SummarizeAdvancedDragun()
    {
        // 协程自然结束与 teardown 的 finalize 都会调这里，只让第一次生效。
        if (AdvSummaryEmitted) return;
        AdvSummaryEmitted = true;
        string[] rows = AdvPureObserver.Summarize(AdvFacts);
        AdvancedDragunObservation.N1 = rows[0];
        AdvancedDragunObservation.N2 = rows[1];
        AdvancedDragunObservation.N3 = rows[2];
        AdvancedDragunObservation.N4 = rows[3];
        AdvancedDragunObservation.N5 = rows[4];
        AdvancedDragunObservation.status = rows[5];
        AdvancedDragunObservation.notes = rows[6] + " introSeen=" + (BossFixtureIntroSeen ? 1 : 0)
            + " introStart=" + BossFixtureIntroStartFrame + " introEnd=" + BossFixtureIntroEndFrame
            + " clientPhases=" + BossFixtureClientPhases.Count;
        BossFixtureLogBoth("ADVDRAGUN-N1 " + AdvancedDragunObservation.N1);
        BossFixtureLogBoth("ADVDRAGUN-N2 " + AdvancedDragunObservation.N2);
        BossFixtureLogBoth("ADVDRAGUN-N3 " + AdvancedDragunObservation.N3);
        BossFixtureLogBoth("ADVDRAGUN-N4 " + AdvancedDragunObservation.N4);
        BossFixtureLogBoth("ADVDRAGUN-N5 " + AdvancedDragunObservation.N5);
        BossFixtureLogBoth("ADVDRAGUN-CHILDREN " + AdvPureObserver.ChildrenSummary(AdvFacts));
        BossFixtureLogBoth("ADVDRAGUN-RESULT " + AdvancedDragunObservation.notes);
    }
}