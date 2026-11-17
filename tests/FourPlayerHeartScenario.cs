using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

// P5-11（生命分配器 / HealthDispenser）四端端到端：这是该项此前**缺失的 C 级证据**
// （台账里它的证据只到 A 级：`HeartStorageWire.cs` 布局 + `HeartStorage.cs` 实现）。
//
// 链条（真实原生入口 + 真实网络化地面拾取物，不 mock 任何产品代码）：
//   1. 分配器在场：`HeartDispenser.DispenserOnFloor` 是**静态**事实（原生 `Awake` 会置位；本层没有
//      分配器时夹具直接置位，等价于"本层有分配器"）；
//   2. 地面心：**主机**按散弹夹具的同一手法造一颗真实 `HealthPickup` 并 `RegisterOwnedHostPickup`
//      （`LootEngine.SpawnItem` 的后缀只登记币，心走的是"共享地面拾取物"这条注册通道）；
//   3. 存入：指定端（C）在自己的**复制体**上调原生交互入口 `HealthPickup.Interact(player)`
//      —— 产品的 Harmony prefix（`WorldHeartStoragePrefix`）把它拦成 0x99 上行，主机加表后回 0x98；
//   4. 取出：本端静态按**原生语义**减 1（原生 `Interact` 的取出分支就是
//      `HeartDispenser.CurrentHalfHeartsStored--`），观测环据此发 0x9A。
//
// 本场景同时是**回归门**：修复前取出请求永不出队（`HeartStorageResolvePending` 的
// `!pending.withdraw` 把它挡在门外）⇒ 每 0.35s 重发到 5s 超时，而主机当时没有 txn 去重
// ⇒ 主机把同一次取出算约 14 遍（把该槽掏空）、且 `heartRequestExpired` 把成功记成超时。
// 因此断言取"**恰好一次**"：主机 `withdrawsApplied` 增量 == 1 且取出端 `requestExpired` 增量 == 0。
public sealed partial class FourPlayerScenario
{
    // 跑批实测槽位映射：A=slot0, B=1, C=2, D=3（与 `FourPlayerCurrencyScenario` 的散弹探针同一口径）。
    private const string HeartDepositorRole = "C";
    private const int HeartDepositorSlot = 2;
    private const int HeartWholeUnits = 2;

    private static HealthPickup FindWholeHeartTemplate()
    {
        foreach (PickupObject candidate in PickupObjectDatabase.Instance.Objects)
        {
            HealthPickup heart = candidate as HealthPickup;
            if (heart != null && heart.healAmount > 0.5f && heart.armorAmount <= 0f) return heart;
        }
        return null;
    }

    // 静态字段要另开一条反射路径：`Field<T>` 用的是 `Instance | NonPublic`（`FourPlayerScenario.cs:933`）。
    private bool HeartStaticBool(string name)
    {
        FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name,
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        return field != null && (bool)field.GetValue(null);
    }

    private object HeartRegistryEntry(int pickupObjectId)
    {
        IDictionary registry = PickupRegistryById();
        if (registry == null) return null;
        foreach (DictionaryEntry entry in registry)
        {
            object value = entry.Value;
            if (value == null) continue;
            object pickup = value.GetType().GetField("pickup").GetValue(value);
            if (!(pickup is HealthPickup)) continue;
            object id = value.GetType().GetField("pickupObjectId").GetValue(value);
            if (id != null && Convert.ToInt32(id, CultureInfo.InvariantCulture) == pickupObjectId) return value;
        }
        return null;
    }

    private HealthPickup SharedHeart(int pickupObjectId)
    {
        object entry = HeartRegistryEntry(pickupObjectId);
        if (entry == null) return null;
        return entry.GetType().GetField("pickup").GetValue(entry) as HealthPickup;
    }

    private int HeartSlotValue(int slot)
    {
        int[] table = Field<int[]>("heartHalfHearts");
        if (table == null || slot < 0 || slot >= table.Length) return -1;
        return table[slot];
    }

    private IEnumerator RunHeartScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");

        int mySlot = Field<byte>("mySlot");
        bool depositor = role == HeartDepositorRole;
        // 分配器在场（静态事实，原生 `Awake` 同样置位；见文件头第 1 条）。主机侧 `ApplyHostHeartDeposit`
        // 与客户端侧 `HeartStorageDepositApplies` 都查这一位 ⇒ 四端都要置位。
        HeartDispenser.DispenserOnFloor = true;
        yield return YieldUnscaled(0.5f);

        long depositsSentBefore = Field<long>("heartDepositsSent");
        long depositsAppliedBefore = Field<long>("heartDepositsApplied");
        long depositsNoNetBefore = Field<long>("heartDepositsWithoutNetId");
        long withdrawsSentBefore = Field<long>("heartWithdrawsSent");
        long withdrawsAppliedBefore = Field<long>("heartWithdrawsApplied");
        long expiredBefore = Field<long>("heartRequestExpired");
        long duplicateBefore = Field<long>("heartRequestsDuplicate");
        int slotBefore = HeartSlotValue(mySlot);
        int slotAfterDeposit = slotBefore;
        int slotAfterWithdraw = slotBefore;
        int netId = 0;
        int pickupId = 0;
        string stage = "skipped";
        string path = "none";

        // 主机按散弹夹具的同一手法造一颗真实地面心，并放在**存入者上报的位置**上
        // （`remotePlayers[slot].netPos`；客户端因此不必走位）。
        if (role == "A")
        {
            HealthPickup template = FindWholeHeartTemplate();
            Check(template != null, "the heart fixture finds a real whole-heart pickup template");
            if (template == null) yield break;
            pickupId = template.PickupObjectId;
            Vector2 spot = Vector2.zero;
            bool hasSpot = false;
            yield return WaitFor("the host knows where the depositor stands", delegate
            {
                IDictionary remotes = Map("remotePlayers");
                object peer = remotes != null && remotes.Contains(HeartDepositorSlot)
                    ? remotes[HeartDepositorSlot] : null;
                if (peer == null || !Value<bool>(peer, "hasPos")) return false;
                spot = (Vector2)Value<Vector3>(peer, "netPos");
                hasSpot = true;
                return true;
            }, 30f);
            Check(hasSpot, "the host resolved the depositor position before spawning the heart");
            if (!hasSpot) yield break;
            HealthPickup ground = UnityEngine.Object.Instantiate(template.gameObject).GetComponent<HealthPickup>();
            Check(ground != null, "the heart fixture instantiates a native HealthPickup");
            if (ground == null) yield break;
            ground.transform.position = spot;
            MethodInfo register = typeof(EtgMultiplayerPlugin).GetMethod("RegisterOwnedHostPickup", Hidden);
            Check(register != null, "the heart fixture can reach the host pickup registrar");
            if (register == null) yield break;
            register.Invoke(mod, new object[] { pickupId, ground, Guid.Empty, null });
            File.WriteAllText(Path.Combine(root, "hearts-pickup.tsv"),
                pickupId.ToString(CultureInfo.InvariantCulture) + "\n");
            Log("HEART-FIXTURE id=" + pickupId + " at " + spot);
        }

        // 主机登记完把 id 写进标记文件（散弹夹具的同一手法）：客户端那份是复制体，netId 与主机一致。
        string pickupFile = Path.Combine(root, "hearts-pickup.tsv");
        yield return WaitFor("the heart fixture published its pickup id", delegate { return File.Exists(pickupFile); }, 30f);
        if (failed) yield break;
        if (role != "A")
        {
            string[] rows = File.ReadAllLines(pickupFile);
            if (rows.Length > 0) int.TryParse(rows[0].Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out pickupId);
        }

        // 四端都等这颗心进入各自的地面拾取物登记表（客户端那份要等 `pendingPickupSpawns` 物化）。
        yield return WaitFor("the shared heart is registered on every end", delegate
        {
            return HeartRegistryEntry(pickupId) != null;
        }, 20f);

        // 读数：这一端的地面拾取物表里到底有什么（网络化路径走不通时，这里就是判据）。
        Log("HEART-REGISTRY role=" + role + " id=" + pickupId
            + " entries=" + PickupRegistryById().Count
            + " pendingSpawns=" + Map("pendingPickupSpawns").Count
            + " found=" + (HeartRegistryEntry(pickupId) != null));

        if (depositor)
        {
            HealthHaver vitals = player.healthHaver;
            vitals.ForceSetCurrentHealth(vitals.GetMaxHealth());
            yield return null;
            object entry = HeartRegistryEntry(pickupId);
            netId = entry != null ? Convert.ToInt32(entry.GetType().GetField("netId").GetValue(entry),
                CultureInfo.InvariantCulture) : 0;
            HealthPickup shared = SharedHeart(pickupId);
            if (shared != null && netId != 0)
            {
                path = "networked";
            }
            else
            {
                // 退路：**未登记**的地面心走原生分支（prefix 返回 true）⇒ 静态 +2 ⇒ 观测环发 0x99
                // 且带 `pickupNetId = 0`（`heartDepositsWithoutNetId`）。这条同样是 0x99 的完整链，
                // 只是主机不会去移除那颗地面心。
                HealthPickup template = FindWholeHeartTemplate();
                Check(template != null, "the depositor can build a native (unregistered) ground heart");
                if (template == null) yield break;
                HealthPickup local = UnityEngine.Object.Instantiate(template.gameObject)
                    .GetComponent<HealthPickup>();
                Check(local != null, "the depositor instantiates a native HealthPickup");
                if (local == null) yield break;
                local.transform.position = player.CenterPosition;
                shared = local;
                path = "native-fallback";
                Log("HEART-PATH fallback: the shared heart never materialised on this end, "
                    + "using the native ground-heart branch (netId stays 0)");
            }
            stage = "spawned";

            // 分配器在场是**静态**事实，原生 `ClearPerLevelData()` 会在换层时清掉它 ⇒ 交互前再置一次，
            // 并把门禁逐条打出来（原生分支与产品分支都查这一位）。
            HeartDispenser.DispenserOnFloor = true;
            Log("HEART-GATE role=" + role + " dispenser=" + HeartDispenser.DispenserOnFloor
                + " healthPct=" + player.healthHaver.GetCurrentHealthPercentage().ToString("0.###", CultureInfo.InvariantCulture)
                + " stored=" + HeartDispenser.CurrentHalfHeartsStored
                + " armor=" + shared.armorAmount.ToString("0.##", CultureInfo.InvariantCulture)
                + " heal=" + shared.healAmount.ToString("0.##", CultureInfo.InvariantCulture)
                + " path=" + path);

            // 原生交互入口（产品的 prefix 就在这个方法上）。
            shared.Interact(player);
            yield return null;
            Log("HEART-POST-INTERACT role=" + role + " stored=" + HeartDispenser.CurrentHalfHeartsStored
                + " sent=" + Field<long>("heartDepositsSent")
                + " nativeDep=" + Field<long>("heartNativeObservedDeposits"));
            yield return WaitFor("the host applied the deposit and its state came back",
                delegate
                {
                    return HeartSlotValue(mySlot) == slotBefore + HeartWholeUnits
                        && Field<long>("heartDepositsSent") > depositsSentBefore;
                }, 20f);
            slotAfterDeposit = HeartSlotValue(mySlot);
            stage = "deposited";
            Log("HEART-DEPOSIT slot=" + mySlot + " netId=" + netId + " value=" + slotAfterDeposit
                + " sent=" + Field<long>("heartDepositsSent")
                + " expired=" + Field<long>("heartRequestExpired"));

            // 取出：原生语义的静态减 1（原生 `Interact` 的取出分支同一句）⇒ 观测环发 0x9A。
            int mirror = HeartDispenser.CurrentHalfHeartsStored;
            HeartDispenser.CurrentHalfHeartsStored = mirror - 1;
            yield return WaitFor("the authority confirmed exactly one withdrawal",
                delegate
                {
                    return HeartSlotValue(mySlot) == slotAfterDeposit - 1
                        && Field<long>("heartWithdrawsSent") > withdrawsSentBefore;
                }, 20f);
            slotAfterWithdraw = HeartSlotValue(mySlot);
            stage = "withdrawn";
            Log("HEART-WITHDRAW slot=" + mySlot + " value=" + slotAfterWithdraw
                + " sent=" + Field<long>("heartWithdrawsSent")
                + " expired=" + Field<long>("heartRequestExpired"));
        }

        using (StreamWriter file = new StreamWriter(Path.Combine(root, "hearts-" + role + ".tsv"), false, Encoding.UTF8))
        {
            file.WriteLine("role\tslot\tdepositor\ton\tstage\tpath\tnetId\tpickupId\tslotBefore\tslotAfterDeposit\tslotAfterWithdraw"
                + "\tdepositsSent\tdepositsApplied\tdepositsRejected\tdepositsNoNet\twithdrawsSent"
                + "\twithdrawsApplied\twithdrawsRejected\trequestExpired\trequestsDuplicate\tmirrorWrites\tmirror");
            file.WriteLine(string.Join("\t", new string[] {
                role,
                mySlot.ToString(CultureInfo.InvariantCulture),
                depositor ? "1" : "0",
                HeartStaticBool("HeartStorageAuthorityEnabled") ? "1" : "0",
                stage,
                path,
                netId.ToString(CultureInfo.InvariantCulture),
                pickupId.ToString(CultureInfo.InvariantCulture),
                slotBefore.ToString(CultureInfo.InvariantCulture),
                slotAfterDeposit.ToString(CultureInfo.InvariantCulture),
                slotAfterWithdraw.ToString(CultureInfo.InvariantCulture),
                (Field<long>("heartDepositsSent") - depositsSentBefore).ToString(CultureInfo.InvariantCulture),
                (Field<long>("heartDepositsApplied") - depositsAppliedBefore).ToString(CultureInfo.InvariantCulture),
                Field<long>("heartDepositsRejected").ToString(CultureInfo.InvariantCulture),
                (Field<long>("heartDepositsWithoutNetId") - depositsNoNetBefore).ToString(CultureInfo.InvariantCulture),
                (Field<long>("heartWithdrawsSent") - withdrawsSentBefore).ToString(CultureInfo.InvariantCulture),
                (Field<long>("heartWithdrawsApplied") - withdrawsAppliedBefore).ToString(CultureInfo.InvariantCulture),
                Field<long>("heartWithdrawsRejected").ToString(CultureInfo.InvariantCulture),
                (Field<long>("heartRequestExpired") - expiredBefore).ToString(CultureInfo.InvariantCulture),
                (Field<long>("heartRequestsDuplicate") - duplicateBefore).ToString(CultureInfo.InvariantCulture),
                Field<long>("heartMirrorWrites").ToString(CultureInfo.InvariantCulture),
                HeartDispenser.CurrentHalfHeartsStored.ToString(CultureInfo.InvariantCulture) }));
        }

        // 所有端都等这一段走完（`Mark`/`AllMarked` 是既有夹具约定：每端在自己的目录里落 `<stage>.ok`）。
        Log("HEART-STAGE role=" + role + " stage=" + stage);
        Mark("hearts-stage");
        yield return WaitFor("all four heart stages", delegate { return AllMarked("hearts-stage"); }, 40f);

        if (depositor)
        {
            Check(stage == "withdrawn", "the depositor finished the deposit and the withdrawal (stage=" + stage + ")");
            Check(Field<long>("heartDepositsSent") - depositsSentBefore == 1,
                "the depositor sent exactly one deposit request");
            Check(Field<long>("heartWithdrawsSent") - withdrawsSentBefore == 1,
                "the depositor sent exactly one withdrawal request");
            Check(Field<long>("heartRequestExpired") - expiredBefore == 0,
                "no heart request timed out (the pending latch resolved on the authority's state)");
            CheckProduct(slotAfterWithdraw == slotBefore + HeartWholeUnits - 1,
                "the authority table ends at +1 half heart (deposit 2, withdraw 1) on the depositor (path=" + path + ")");
        }

        Mark("complete");
        yield return WaitFor("all four completions", delegate { return AllMarked("complete"); }, 20f);
    }
}
