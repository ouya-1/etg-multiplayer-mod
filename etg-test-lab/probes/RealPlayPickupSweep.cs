// #239 plan v5 §8.1: "pickup-sweep-2p" -- controlled two-peer coin sweep.
// NOT a full-run acceptance: the host clears the first combat room, drops the pinned native death
// reward (10 coins, real enemy reward path), the client stands 1.5 s (AC1 attraction window) and then
// force-walks every coin it sees.  Both peers sample 4 Hz; the analyzer judges AC1/AC2/AC3 from the
// samples plus the peers' player.log lines.  No product logic is simulated here.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using HarmonyLib;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string PickupSweepEnemyGuid = "01972dee89fc4404a5c408d50007dad5"; // BulletMan
    private const int PickupSweepCurrencyTotal = 10;
    private const float PickupSweepSampleSeconds = 0.25f;
    private const float PickupSweepStandSeconds = 1.5f;
    private const float PickupSweepSettleSeconds = 2f;

    // #375「主机、客机各自靠近」要一件**两端都看得见**的非货币地面拾取物。主机丢弃出来的东西在产品里
    // 默认是**私有**的（`Ground pickup … owner=<host guid>`），客机看不到；只有主机按共享键（原生 `F`）
    // 把它发布出去，客机才会收到 0x51 副本。这里用与 `FourPlayerEquipmentChecks.cs:42` 相同的手法
    // 拦 `ReadShareKey`（只拦这一个私有方法，且只在 armed 帧为真），产品一行不改。
    private int planGunId = -1;
    private DebrisObject neighborDebris;    // 本段摆出来的地面物件（下一段开始前收走）
    private static bool pickupSweepShareArmed;
    private static int pickupSweepShareFrames = -1;

    private void InstallPickupSweepShareKey()
    {
        if (!PickupSweepRequested()) return;
        try
        {
            MethodInfo readShareKey = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ReadShareKey");
            if (readShareKey == null) { Log("PICKUP-SWEEP share-key hook missing"); return; }
            new Harmony("com.local.etg.realplay.pickupsweepshare").Patch(readShareKey,
                prefix: new HarmonyMethod(typeof(RealPlayProbe).GetMethod("PickupSweepShareKeyInput")));
            Log("PICKUP-SWEEP share-key hook installed");
        }
        catch (Exception e) { Log("PICKUP-SWEEP share-key hook FAILED " + e.GetType().Name); }
    }

    private object PickupSweepNearestPrivate()
    {
        try
        {
            return AccessTools.Method(typeof(EtgMultiplayerPlugin), "NearestPrivatePickup")
                .Invoke(mod, null);
        }
        catch (Exception) { return null; }
    }

    private bool PickupSweepShareReady()
    {
        try
        {
            return AccessTools.Method(typeof(EtgMultiplayerPlugin), "NearestPrivatePickup")
                .Invoke(mod, null) != null;
        }
        catch (Exception) { return false; }
    }

    // 左侧卡片这一行（产品 `DropInfoRow`）：判据里的"显示对应名称/品质/说明"就是读它。
    // 它与 `pickupHighlightSelection` 同刻读，所以"卡片与选中一致"这一条可以直接核对。
    private string PickupSweepRowText()
    {
        try
        {
            FieldInfo field = AccessTools.Field(typeof(EtgMultiplayerPlugin), "dropInfoRow");
            if (field == null) return "no-field";
            object row = field.GetValue(mod);
            if (row == null) return "none";
            return PickupSweepMember<int>(row, "pickupId", -1) + "/"
                + PickupSweepMember<string>(row, "name", "-") + "/"
                + PickupSweepMember<string>(row, "quality", "-");
        }
        catch (Exception e) { return "ERR:" + e.GetType().Name; }
    }

    // 靠近后等"真的有候选"再读，最多 `timeout` 秒：客机那份副本要走 0x51 过来，
    // 定长 2 s 会读到 `candidates=0` 而看起来像"没进候选"（实测 `native-376e` B 端地面段）。
    private IEnumerator PickupSweepWaitCandidate(float timeout)
    {
        float end = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < end)
        {
            if (PickupSweepCandidateCount() > 0) { yield return new WaitForSeconds(0.6f); yield break; }
            yield return null;
        }
        yield return new WaitForSeconds(0.6f);
    }

    private int PickupSweepCandidateCount()
    {
        try
        {
            IList list = AccessTools.Field(typeof(EtgMultiplayerPlugin), "pickupHighlightCandidates")
                .GetValue(mod) as IList;
            return list == null ? 0 : list.Count;
        }
        catch (Exception) { return 0; }
    }

    // 2.5f 内真的有活的币几枚：配合同一行的 `candidates=` 才能说明"货币被本通道排除"而不是
    // "附近根本没有币"。只读世界币表。
    private int PickupSweepCoinsWithin(float radius)
    {
        try
        {
            IDictionary coins = PickupSweepCoins();
            if (coins == null) return -1;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (player == null) return -1;
            Vector2 here = player.CenterPosition;
            float squared = radius * radius;
            int count = 0;
            foreach (DictionaryEntry entry in coins)
            {
                object world = entry.Value;
                Vector2 shared;
                // 不要求 `phase == 1`：被吸引中的币 phase 会变，但它仍然"就在玩家旁边"，
                // 正是判据要证明"在附近却不进候选"的那种。只要求表项还在、有 pickup、坐标有效。
                if (!PickupSweepSharedPosition(world, out shared)) continue;
                CurrencyPickup pickup = PickupSweepMember<CurrencyPickup>(world, "pickup", null);
                if (pickup == null) continue;
                // 用**共享坐标**判距离：客机副本的 `transform` 会随吸引/落地动，而高亮扫描判的是
                // "本端看得见的那一处"，与夹具要证明的"币在附近但不在候选里"是同一件事。
                if ((shared - here).sqrMagnitude <= squared) count++;
            }
            return count;
        }
        catch (Exception) { return -1; }
    }

    // 共享键没生效时，先看产品自己那道门是哪一条没说通过（`CanUsePickupSharing` 的逐条条件），
    // 以及 `NearestPrivatePickup` 有没有找到那件。只读，不改判定。
    private string PickupSweepShareGate()
    {
        try
        {
            GameManager gm = GameManager.Instance;
            PlayerController player = gm != null ? gm.PrimaryPlayer : null;
            object nearest = null;
            try { nearest = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NearestPrivatePickup").Invoke(mod, null); } catch (Exception) { }
            return "sessionStarted=" + PickupSweepField<bool>("sessionStarted", false)
                + " paused=" + (gm != null && gm.IsPaused)
                + " bossIntro=" + GameManager.IsBossIntro
                + " downed=" + PickupSweepField<bool>("localDowned", false)
                + " pending=" + PickupSweepField<bool>("settlementPending", false)
                + " finalized=" + PickupSweepField<bool>("settlementFinalized", false)
                + " inputState=" + (player != null ? player.CurrentInputState.ToString() : "-")
                + " overridden=" + (player != null && player.IsInputOverridden)
                + " nearest=" + (nearest != null ? "yes(" + PickupSweepMember<int>(nearest, "netId", -1) + ")" : "no")
                + " shareKeyConsumed=" + PickupSweepField<bool>("shareKeyConsumed", false);
        }
        catch (Exception e) { return "ERROR=" + e.GetType().Name; }
    }

    public static bool PickupSweepShareKeyInput(bool pressedThisFrame, ref bool __result)
    {
        if (pickupSweepShareFrames < 0 || Time.frameCount != pickupSweepShareFrames) return true;
        __result = pressedThisFrame;
        return false;
    }

    private bool PickupSweepRequested()
    {
        return Arg("-etgm-pickup-sweep") == "true";
    }

    private string PickupSweepDirectory()
    {
        string dir = Path.Combine(root, "pickup-sweep");
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
        return dir;
    }

    private int PickupSweepItems()
    {
        string raw = Arg("-etgm-pickup-sweep-items");
        int value;
        return !String.IsNullOrEmpty(raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : PickupSweepCurrencyTotal;
    }

    // Native death reward: a real enemy, its reward pinned to the fixture total, killed through the
    // normal health path (same template as tests/FourPlayerCurrencyScenario.cs:100-128).
    private IEnumerator PickupSweepDropReward()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        RoomHandler room = player.CurrentRoom;
        Check(room != null, "pickup sweep needs the first combat room");
        yield return PickupSweepClearRoom(room);
        AIActor prefab = EnemyDatabase.GetOrLoadByGuid(PickupSweepEnemyGuid);
        Check(prefab != null, "pickup sweep resolves a real enemy prefab");
        IntVector2? cell = room.GetNearestAvailableCell(player.CenterPosition + new Vector2(6f, 0f), IntVector2.One, CellTypes.FLOOR);
        Check(cell.HasValue, "pickup sweep finds a spawn cell in the room");
        AIActor actor = AIActor.Spawn(prefab, cell.Value, room, false, AIActor.AwakenAnimationType.Default, false);
        Check(actor != null, "pickup sweep spawns a real enemy on the host");
        if (actor.healthHaver != null)
        {
            actor.healthHaver.SetHealthMaximum(60f);
            actor.healthHaver.ForceSetCurrentHealth(60f);
        }
        actor.CanDropCurrency = true;
        actor.AssignedCurrencyToDrop = PickupSweepItems();
        Vector2 deathPosition = actor.transform.position;
        File.WriteAllText(Path.Combine(PickupSweepDirectory(), "death.tsv"),
            deathPosition.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
            + deathPosition.y.ToString("R", CultureInfo.InvariantCulture));
        yield return new WaitForSeconds(1f);
        actor.healthHaver.ApplyDamage(9999f, Vector2.zero, "pickup-sweep", CoreDamageTypes.None, DamageCategory.Normal, true);
        Log("PICKUP-SWEEP death at " + deathPosition);
    }

    private IEnumerator PickupSweepClearRoom(RoomHandler room)
    {
        float deadline = Time.realtimeSinceStartup + 20f;
        while (Time.realtimeSinceStartup < deadline)
        {
            List<AIActor> alive = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            bool any = false;
            if (alive != null)
                foreach (AIActor actor in alive)
                {
                    if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                    any = true;
                    actor.healthHaver.ApplyDamage(9999f, Vector2.zero, "pickup-sweep-clear",
                        CoreDamageTypes.None, DamageCategory.Normal, true);
                }
            if (!any) break;
            yield return new WaitForSeconds(0.25f);
        }
        List<AIActor> remaining = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        int live = 0;
        if (remaining != null)
            foreach (AIActor actor in remaining)
                if (actor != null && actor.healthHaver != null && !actor.healthHaver.IsDead) live++;
        Check(live == 0, "pickup sweep room is empty before the reward drops (live=" + live + ")");
        Log("PICKUP-SWEEP room cleared");
    }

    // #239 A / RED-baseline safety: the RED product has no `WorldCoin.attractSlot` (and future fields can
    // disappear again), so every reflection read in this scenario is null-safe. A missing field is recorded
    // as "absent" and sampling continues; nothing here throws for a shape difference between products.
    private static bool PickupSweepTryMember<T>(object target, string name, out T value)
    {
        value = default(T);
        if (target == null) return false;
        try
        {
            FieldInfo field = target.GetType().GetField(name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null) return false;
            object raw = field.GetValue(target);
            if (raw == null || !(raw is T)) return false;
            value = (T)raw;
            return true;
        }
        catch (Exception) { return false; }
    }

    private static T PickupSweepMember<T>(object target, string name, T fallback)
    {
        T value;
        return PickupSweepTryMember<T>(target, name, out value) ? value : fallback;
    }

    private T PickupSweepField<T>(string name, T fallback)
    {
        try { return Field<T>(name); } catch (Exception) { return fallback; }
    }

    private IDictionary PickupSweepCoins()
    {
        // Meta 诊断不能把字典读取异常静默解释为“没有币”；Currency 旧路径仍保留原 fallback。
        if (Arg("-etgm-pickup-sweep-kind") != "Meta") return PickupSweepField<IDictionary>("worldCoins", null);
        FieldInfo field = AccessTools.Field(typeof(EtgMultiplayerPlugin), "worldCoins");
        if (field == null) throw new MissingFieldException("worldCoins unavailable");
        // UnityEngine.Object 的 == null 是重载的，产品对象必须按 CLR null 判断。
        object owner = mod;
        if (ReferenceEquals(owner, null)) throw new MissingFieldException("plugin owner unavailable");
        object raw = field.GetValue(owner);
        IDictionary table = raw as IDictionary;
        if (table == null) throw new InvalidOperationException("worldCoins is not IDictionary: " + (raw == null ? "null" : raw.GetType().FullName));
        return table;
    }

    private static bool PickupSweepGrounded(object world)
    {
        byte phase;
        return world != null && PickupSweepTryMember<byte>(world, "phase", out phase) && phase == 1;
    }

    private static bool PickupSweepSharedPosition(object world, out Vector2 position)
    {
        return PickupSweepTryMember<Vector2>(world, "position", out position);
    }

    // RED (5d909b0) has no WorldCoin.attractSlot at all: the column must say so instead of throwing or
    // pretending the value is -1 (which is a real "native magnet owns it" state in the candidate).
    private static string PickupSweepAttractSlot(object world)
    {
        int slot;
        return PickupSweepTryMember<int>(world, "attractSlot", out slot)
            ? slot.ToString(CultureInfo.InvariantCulture) : "absent";
    }

    private int PickupSweepLiveCoins(Vector2 center, float radius, List<uint> ids)
    {
        int count = 0;
        float radiusSq = radius * radius;
        IDictionary coins = PickupSweepCoins();
        if (coins == null) return 0;
        foreach (DictionaryEntry entry in coins)
        {
            object world = entry.Value;
            Vector2 shared;
            if (!PickupSweepGrounded(world) || !PickupSweepSharedPosition(world, out shared)) continue;
            if ((shared - center).sqrMagnitude > radiusSq) continue;
            count++;
            if (ids != null) ids.Add((uint)entry.Key);
        }
        return count;
    }

    private int PickupSweepCoinSum(Vector2 center, float radius)
    {
        int total = 0;
        float radiusSq = radius * radius;
        IDictionary coins = PickupSweepCoins();
        if (coins == null) return 0;
        foreach (DictionaryEntry entry in coins)
        {
            object world = entry.Value;
            Vector2 shared;
            if (!PickupSweepGrounded(world) || !PickupSweepSharedPosition(world, out shared)) continue;
            if ((shared - center).sqrMagnitude > radiusSq) continue;
            total += PickupSweepMember<int>(world, "amount", 0);
        }
        return total;
    }

    private int PickupSweepPreventResidual(Vector2 center, float radius)
    {
        int residual = 0;
        float radiusSq = radius * radius;
        IDictionary coins = PickupSweepCoins();
        if (coins == null) return 0;
        foreach (DictionaryEntry entry in coins)
        {
            object world = entry.Value;
            Vector2 shared;
            if (!PickupSweepGrounded(world) || !PickupSweepSharedPosition(world, out shared)) continue;
            if ((shared - center).sqrMagnitude > radiusSq) continue;
            CurrencyPickup pickup = PickupSweepMember<CurrencyPickup>(world, "pickup", null);
            if (pickup != null && PickupSweepMember<bool>(pickup, "PreventPickup", false)) residual++;
        }
        return residual;
    }

    private bool PickupSweepNearestCoin(Vector2 center, float radius, out Vector2 target)
    {
        target = Vector2.zero;
        float best = radius * radius;
        bool found = false;
        IDictionary coins = PickupSweepCoins();
        if (coins == null) return false;
        foreach (DictionaryEntry entry in coins)
        {
            object world = entry.Value;
            if (!PickupSweepGrounded(world)) continue;
            CurrencyPickup pickup = PickupSweepMember<CurrencyPickup>(world, "pickup", null);
            if (pickup == null) continue;
            Vector2 replica = pickup.transform.position;
            float distance = (replica - center).sqrMagnitude;
            if (distance <= best)
            {
                best = distance;
                target = replica;
                found = true;
            }
        }
        return found;
    }

    private int PickupSweepClaimCount()
    {
        IDictionary claims = PickupSweepField<IDictionary>("clientClaims", null);
        return claims == null ? 0 : claims.Count;
    }

    // #375 双端靠近取证：主机放一件非货币地面拾取物 → 两端各自走到它旁边 → 各读一次产品读数。
    // 只读产品字段并写日志，不参与 #239 的任何判定。
    //
    // 落点**不能用自己写的坐标**：`DropPassiveItem` 出来的碎片由原生定位，我设的 `(183.81,21.00)` 与
    // 产品报的实际地面位置 `(175.3,21.1)` 差了 8.5 单位，玩家 warp 到前者，2.5f 内什么都没有
    // （实测 `candidates=0`）。所以主机放完读**实际**位置写盘，两端都按那份坐标走。
    private IEnumerator PickupSweepHighlightProximity(PlayerController player, Vector2 deathPosition,
        StreamWriter samples, float startedAt)
    {
        string planPath = Path.Combine(PickupSweepDirectory(), "highlight-item.tsv");
        if (role == "A")
        {
            try { if (File.Exists(planPath)) File.Delete(planPath); } catch (Exception) { }
            PickupObject template = null;
            try
            {
                List<PickupObject> all = PickupObjectDatabase.Instance.Objects;
                for (int i = 0; i < all.Count; i++)
                {
                    PickupObject candidate = all[i];
                    if (candidate == null || !(candidate is PassiveItem)) continue;
                    if (candidate.name.Contains("(Clone)") || candidate.PickupObjectId <= 0) continue;
                    if (template == null || candidate.PickupObjectId < template.PickupObjectId) template = candidate;
                }
            }
            catch (Exception e) { Log("PICKUP-HIGHLIGHT-SWEEP spawn role=A ERROR=" + e.GetType().Name); }
            if (template != null)
            {
                // 必须走**产品接管的原生丢出路径**：`LootEngine.SpawnItem` 不接 `ObserveLocalDrop`，
                // 主机放下的东西客机收不到（实测客机 `PICKUP-RX` 一条都没有）。
                // 另外 `GivePrefabToPlayer` 自己再 Instantiate 一份，进背包的是列表里新加的那个。
                GameObject clone = UnityEngine.Object.Instantiate(template.gameObject,
                    player.CenterPosition, Quaternion.identity) as GameObject;
                int before = player.passiveItems.Count;
                LootEngine.GivePrefabToPlayer(clone, player);
                PassiveItem owned = player.passiveItems.Count > before
                    ? player.passiveItems[player.passiveItems.Count - 1] : null;
                DebrisObject debris = owned != null ? player.DropPassiveItem(owned) : null;
                neighborDebris = debris;
                // 丢弃出来的东西在产品里是**私有**的（`Ground pickup … owner=<host guid>`），客机看不见；
                // 必须再按一次原生共享键发布出去，客机才会收到 0x51 副本（`RequestPickupSharing`）。
                // 共享键的有效半径与高亮半径同为 2.5f，所以先站到它旁边再按。
                yield return new WaitForSeconds(0.5f);
                if (debris != null)
                {
                    Vector2 near = debris.sprite != null
                        ? debris.sprite.WorldCenter : (Vector2)debris.transform.position;
                    player.WarpToPoint(near + new Vector2(-0.8f, 0f), false, true);
                    // 丢弃到产品登记成私有地面拾取物（`Ground pickup … owner=<host>`）要等它落地：
                    // 实测 0.4 s 后 `NearestPrivatePickup` 还是 `no`（那一刻产品还没登记），
                    // 得等到出现为止，而不是定长等待。
                    float readyEnd = Time.realtimeSinceStartup + 8f;
                    while (Time.realtimeSinceStartup < readyEnd && !PickupSweepShareReady()) yield return null;
                    Log("PICKUP-HIGHLIGHT-SWEEP share-gate " + PickupSweepShareGate());
                    pickupSweepShareFrames = Time.frameCount + 1;
                    yield return null;
                    pickupSweepShareFrames = -1;
                    yield return new WaitForSeconds(1.2f);
                    Log("PICKUP-HIGHLIGHT-SWEEP share role=A at=" + near.ToString());
                }
                Vector2 actual = debris != null
                    ? (debris.sprite != null ? debris.sprite.WorldCenter : (Vector2)debris.transform.position)
                    : deathPosition;
                File.WriteAllText(planPath, actual.x.ToString("R", CultureInfo.InvariantCulture) + "	"
                    + actual.y.ToString("R", CultureInfo.InvariantCulture));
                Log("PICKUP-HIGHLIGHT-SWEEP spawn role=A item=" + template.name + "(" + template.PickupObjectId
                    + ") granted=" + (owned != null) + " debris=" + (debris != null ? debris.name : "-")
                    + " plan=" + actual.ToString());
            }
            else Log("PICKUP-HIGHLIGHT-SWEEP spawn role=A template=-");
        }
        else
        {
            float waitEnd = Time.realtimeSinceStartup + 15f;
            while (Time.realtimeSinceStartup < waitEnd && !File.Exists(planPath)) yield return null;
        }
        // 客机要多等一会儿：副本要走 0x51 过来。
        yield return new WaitForSeconds(role == "A" ? 2.5f : 3.5f);
        Vector2 spot = deathPosition;
        if (File.Exists(planPath))
        {
            string[] parts = File.ReadAllText(planPath).Split('	');
            float px, py;
            if (parts.Length == 2
                && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out px)
                && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out py))
                spot = new Vector2(px, py);
        }
        else Log("PICKUP-HIGHLIGHT-SWEEP plan-missing role=" + role);
        player.WarpToPoint(spot + new Vector2(-1.0f, 0f), false, true);
        // 客机那份副本由产品异步建立（`PICKUP-CREATE`），比主机这边晚；8 s 有时仍读不到
        // （实测 `native-376i` B 端 `srcGround=0 candidates=0`，而同轮 `PICKUP-CREATE net=1 item=102`
        // 确实发生了）。等长一点，等到就立刻读；等不到就如实读 0。
        yield return PickupSweepWaitCandidate(role == "A" ? 8f : 20f);
        PickupSweepHighlight("proximity", startedAt);
        // **必须等客机读完再收走**：主机销毁会被产品广播成 0x53，客机那份副本随即
        // `PICKUP-OUTCOME winner=255` → 移除。主机先收的话，客机这一段永远是 `candidates=0`
        // （实测 `native-376i/j`：B 段 t≈19 读，而 A 段 t≈10 就销毁了）。
        yield return Barrier("pickup-sweep-highlight-ground");
        // 这一段的地面物件留在场上会把后面几段的"选中"顶掉，两端都收（客机那份是产品按 0x51
        // 自己造的，不收走它就一直是最近那件）。
        try { if (neighborDebris != null) UnityEngine.Object.Destroy(neighborDebris.gameObject); } catch (Exception) { }
        yield return new WaitForSeconds(0.8f);

        // #295 / #296 的双端读数：奖励台与商店都是**本端**表现来源（产品在这两端各读自己的
        // `room.GetRoomInteractables()`，不走网络），所以两端各自按原生入口摆一个，再各自靠近读一次。
        yield return PickupSweepPedestalProximity(player, spot, startedAt);
        yield return PickupSweepShopProximity(player, spot, startedAt);
        // #294 判据点名的形态是**枪**（父级碎片 + 子级 Gun），前两段是被动道具，覆盖不到它。
        yield return PickupSweepThrownGunProximity(player, spot, startedAt);
    }

    // 丢枪（#294）：主机走原生 `PlayerController.ForceDropGun`（产品在 `Gun.DropGun` 上装同步钩子），
    // 再按原生共享键发布；两端各自靠近读一次。落点同样由原生决定，主机读**实际**位置写盘。
    private IEnumerator PickupSweepThrownGunProximity(PlayerController player, Vector2 near, float startedAt)
    {
        string planPath = Path.Combine(PickupSweepDirectory(), "highlight-gun.tsv");
        if (role == "A")
        {
            try { if (File.Exists(planPath)) File.Delete(planPath); } catch (Exception) { }
            DebrisObject debris = null;
            try
            {
                Gun gun = null;
                if (player.inventory != null && player.inventory.AllGuns != null)
                    for (int i = 0; i < player.inventory.AllGuns.Count; i++)
                    {
                        Gun candidate = player.inventory.AllGuns[i];
                        // 开局枪一律不可丢：`CanActuallyBeDropped` 对 `startingGunIds` /
                        // `startingAlternateGunIds` 里的枪返回 `!PreventStartingOwnerFromDropping`
                        // （`decompiled/PickupObject.cs:114-140`）。实测前厅那把 `Knav3` 就是这种
                        //（`droppable=False locked=False`），所以自己要先把一把普通枪给到手上。
                        if (candidate == null || !candidate.CanActuallyBeDropped(player)) continue;
                        gun = candidate;
                        break;
                    }
                if (gun == null)
                {
                    // 原生给予路径（与 `RewardPedestal.DoPickup` 同一个 `GivePrefabToPlayer`）；
                    // 枪那一支会 `inventory.AddGunToInventory`，不经过 `PickupObject.Pickup`，
                    // 所以不受"开局枪"闸限制。
                    Gun template = null;
                    try
                    {
                        for (int i = 0; i < PickupObjectDatabase.Instance.Objects.Count; i++)
                        {
                            Gun candidate = PickupObjectDatabase.Instance.Objects[i] as Gun;
                            if (candidate == null || candidate.name.Contains("(Clone)") || candidate.PickupObjectId <= 0) continue;
                            if (template == null || candidate.PickupObjectId < template.PickupObjectId) template = candidate;
                        }
                    }
                    catch (Exception e) { Log("PICKUP-HIGHLIGHT-SWEEP gun template ERROR=" + e.GetType().Name); }
                    if (template != null)
                    {
                        GameObject clone = UnityEngine.Object.Instantiate(template.gameObject,
                            player.CenterPosition, Quaternion.identity) as GameObject;
                        LootEngine.GivePrefabToPlayer(clone, player);
                        for (int i = 0; i < player.inventory.AllGuns.Count; i++)
                        {
                            Gun candidate = player.inventory.AllGuns[i];
                            if (candidate != null && candidate.PickupObjectId == template.PickupObjectId)
                            {
                                gun = candidate;
                                break;
                            }
                        }
                        Log("PICKUP-HIGHLIGHT-SWEEP gun-grant template=" + template.name
                            + "(" + template.PickupObjectId + ") found=" + (gun != null));
                    }
                }
                if (gun != null)
                {
                    // `ForceDropGun` 有两道原生闸：`CanActuallyBeDropped` 与 `inventory.GunLocked`
                    // （`decompiled/PlayerController.cs:2936-2956`）。实测前厅开局两轮都返回 null 且
                    // 没有抛异常，所以这里把两道闸的读数写出来，并在 null 时回退到同一个原生出口
                    // `Gun.DropGun`（产品在它上面装了 `GunDroppedPostfix`，同步照样成立）。
                    bool droppable = true;
                    try { droppable = gun.CanActuallyBeDropped(player); } catch (Exception) { }
                    bool locked = player.inventory != null && player.inventory.GunLocked != null
                        && player.inventory.GunLocked.Value;
                    debris = player.ForceDropGun(gun);
                    Log("PICKUP-HIGHLIGHT-SWEEP gun-gate role=A gun=" + gun.name
                        + " droppable=" + droppable + " locked=" + locked + " forceDrop=" + (debris != null));
                    if (debris == null) debris = gun.DropGun(1f);
                }
                else Log("PICKUP-HIGHLIGHT-SWEEP gun role=A no gun in inventory");
            }
            catch (Exception e) { Log("PICKUP-HIGHLIGHT-SWEEP gun ERROR=" + e.GetType().Name + " " + e.Message); }
            yield return new WaitForSeconds(0.6f);
            if (debris != null)
            {
                PickupObject child = debris.GetComponentInChildren<PickupObject>();
                Log("PICKUP-HIGHLIGHT-SWEEP gun role=A debris=" + debris.name + " self="
                    + (debris.GetComponent<PickupObject>() != null ? debris.GetComponent<PickupObject>().name : "-")
                    + " child=" + (child != null ? child.name + "(" + child.PickupObjectId + ")" : "-"));
                Vector2 at = debris.sprite != null ? debris.sprite.WorldCenter : (Vector2)debris.transform.position;
                player.WarpToPoint(at + new Vector2(-0.5f, 0f), false, true);
                // 共享键发布的是**最近那件私有物**，而这时台面上已经有别的私有物（前几段摆的东西）。
                // 必须确认"最近的一件就是这把枪"，否则按下去发布的是别人、枪仍私有
                // （实测客机 `hitChildGun=0`、候选里没有 Winchester）。
                PickupObject gunPickup = debris.GetComponentInChildren<PickupObject>();
                int gunId = gunPickup != null ? gunPickup.PickupObjectId : -1;
                float readyEnd = Time.realtimeSinceStartup + 10f;
                while (Time.realtimeSinceStartup < readyEnd)
                {
                    object nearest = PickupSweepNearestPrivate();
                    if (nearest != null && PickupSweepMember<int>(nearest, "pickupObjectId", -2) == gunId) break;
                    // 站着别动（不要再往枪上踩，踩上去就被自己捡走了），只等产品重排一次。
                    yield return new WaitForSeconds(0.2f);
                }
                Log("PICKUP-HIGHLIGHT-SWEEP gun-share-gate " + PickupSweepShareGate());
                pickupSweepShareFrames = Time.frameCount + 1;
                yield return null;
                pickupSweepShareFrames = -1;
                yield return new WaitForSeconds(1.2f);
                File.WriteAllText(planPath, at.x.ToString("R", CultureInfo.InvariantCulture) + "	"
                    + at.y.ToString("R", CultureInfo.InvariantCulture) + "	" + gunId.ToString(CultureInfo.InvariantCulture));
                Log("PICKUP-HIGHLIGHT-SWEEP gun-plan role=A at=" + at.ToString() + " gunId=" + gunId);
            }
            else Log("PICKUP-HIGHLIGHT-SWEEP gun-plan role=A debris=-");
        }
        else
        {
            float waitEnd = Time.realtimeSinceStartup + 15f;
            while (Time.realtimeSinceStartup < waitEnd && !File.Exists(planPath)) yield return null;
        }
        yield return new WaitForSeconds(role == "A" ? 2.5f : 3.5f);
        if (!File.Exists(planPath)) { Log("PICKUP-HIGHLIGHT-SWEEP gun-plan-missing role=" + role); yield break; }
        string[] parts = File.ReadAllText(planPath).Split('	');
        float px, py;
        if (parts.Length < 2
            || !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out px)
            || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out py)) yield break;
        planGunId = parts.Length >= 3 ? int.Parse(parts[2], CultureInfo.InvariantCulture) : -1;
        Vector2 planAt = new Vector2(px, py);
        player.WarpToPoint(planAt + new Vector2(-1.0f, 0f), false, true);
        yield return PickupSweepWaitCandidate(8f);
        // 客机那份枪副本的落点与主机不同（实测客机这边地面那件更近，0.26 对 0.76），
        // 所以靠近之后按**产品自己的候选坐标**再站一次：谁在候选表里、它画在哪，都是产品给的。
        // 找不到（还没同步过来）就按主机那份坐标读，读数会如实显示没选中它。
        if (PickupSweepWarpToCandidate(planGunId))
        {
            yield return PickupSweepWaitCandidate(6f);
            PickupSweepWarpToCandidate(planGunId);
            yield return PickupSweepWaitCandidate(4f);
        }
        else Log("PICKUP-HIGHLIGHT-SWEEP gun-candidate-missing role=" + role + " id=" + planGunId);
        PickupSweepHighlight("proximity-gun", startedAt);
    }

    // 站到"候选表里 pickupObjectId 等于这一件"的那件旁边 1.0f。产品候选自带展示 sprite 与距离，
    // 所以这是与房间内容、与两端副本落点差异都无关的写法。
    private bool PickupSweepWarpToCandidate(int pickupObjectId)
    {
        try
        {
            IList list = AccessTools.Field(typeof(EtgMultiplayerPlugin), "pickupHighlightCandidates")
                .GetValue(mod) as IList;
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                PickupObject pickup = PickupSweepMember<PickupObject>(list[i], "pickup", null);
                if (pickup == null || pickup.PickupObjectId != pickupObjectId) continue;
                tk2dBaseSprite sprite = PickupSweepMember<tk2dBaseSprite>(list[i], "sprite", null);
                if (sprite == null) continue;
                Vector2 where = sprite.WorldCenter;
                GameManager.Instance.PrimaryPlayer.WarpToPoint(where + new Vector2(-0.05f, 0f), false, true);
                return true;
            }
        }
        catch (Exception e) { Log("PICKUP-HIGHLIGHT-SWEEP warp-candidate ERROR=" + e.GetType().Name); }
        return false;
    }

    // 奖励台：原生 `RewardPedestal.Spawn` + 自己决定的 `contents`（`decompiled/RewardPedestal.cs:111-122`
    // / `:538-541`），与 `tests/DropInfoVisualHarness.cs` 的 `PreparePedestal` 同一条路径。
    private IEnumerator PickupSweepPedestalProximity(PlayerController player, Vector2 near, float startedAt)
    {
        RewardPedestal view = null;
        try
        {
            RewardPedestal prefab = PedestalPrefabForSweep();
            PickupObject template = SweepPassiveTemplate(1);
            if (prefab != null && template != null && player.CurrentRoom != null)
            {
                // 台子建在**本端玩家脚下**：`near` 是前一段（地面件）的位置，两端房间内容不完全一致，
                // 客机那边那个格子可能不可行走，台子的展示 sprite 就不在房间内、产品
                // `PickupHighlightSameRoom` 直接判掉（实测 `native-376m` B 端 `srcPedestal=0`）。
                // 用玩家当前格则与房间内容无关；玩家随后原地不动即可（台子就在他身上）。
                IntVector2 cell = player.CenterPosition.ToIntVector2(VectorConversions.Floor);
                view = RewardPedestal.Spawn(prefab, cell, player.CurrentRoom);
                if (view != null)
                {
                    // `SpawnsTertiarySet` 默认 true（`decompiled/RewardPedestal.cs:27`），
                    // `HandleSpawnBehavior` 会**顺带**按三级奖励表撒一组钱
                    //（`:210-234`）。实测这组钱落在 `(173.0,22.1)` 并变成一枚 50 的 World coin，
                    // 直接让 #239 的币数断言从 2 变 3（`ag2-accepted-*` 红）。
                    // 本段要证明的是"台子上的东西进候选"，不涉及三级奖励，所以把它关掉再配置。
                    view.SpawnsTertiarySet = false;
                    view.contents = template;
                    view.ForceConfiguration();
                }
            }
            else Log("PICKUP-HIGHLIGHT-SWEEP pedestal could not build (prefab=" + (prefab != null)
                + " template=" + (template != null) + ")");
        }
        catch (Exception e) { Log("PICKUP-HIGHLIGHT-SWEEP pedestal ERROR=" + e.GetType().Name + " " + e.Message); }
        if (view == null) { yield return new WaitForSeconds(0.2f); yield break; }
        Vector2 where = Vector2.zero;
        tk2dBaseSprite display = AccessTools.Field(typeof(RewardPedestal), "m_itemDisplaySprite")
            .GetValue(view) as tk2dBaseSprite;
        if (display != null) where = display.WorldCenter;
        else if (view.sprite != null) where = view.sprite.WorldCenter;
        Log("PICKUP-HIGHLIGHT-SWEEP expect-pedestal id="
            + (view.contents != null ? view.contents.PickupObjectId.ToString(CultureInfo.InvariantCulture) : "-"));
        try
        {
            RoomHandler room = player.CurrentRoom;
            bool registered = room != null && room.IsRegistered(view);
            Log("PICKUP-HIGHLIGHT-SWEEP pedestal-reg role=" + role + " registered=" + registered
                + " sameRoom=" + (room == view.GetAbsoluteParentRoom())
                + " inRoomList=" + PickupSweepPedestalInRoom(room)
                + " playerRoom=" + (room != null ? room.GetRoomName() : "-"));
            if (!registered && room != null) { room.RegisterInteractable(view); Log("PICKUP-HIGHLIGHT-SWEEP pedestal-reg-fix role=" + role); }
        }
        catch (Exception e) { Log("PICKUP-HIGHLIGHT-SWEEP pedestal-reg ERROR=" + e.GetType().Name + " " + e.Message); }
        Log("PICKUP-HIGHLIGHT-SWEEP pedestal role=" + role + " contents="
            + (view.contents != null ? view.contents.name + "(" + view.contents.PickupObjectId + ")" : "-")
            + " display=" + where.ToString());
        yield return PickupSweepWaitCandidate(8f);
        PickupSweepHighlight("proximity-pedestal", startedAt);
        // 同理：主机先收会把客机那段清掉（`native-376k` B 端台子段 `candidates=0`）。
        yield return Barrier("pickup-sweep-highlight-pedestal");
        try { if (view != null) UnityEngine.Object.Destroy(view.gameObject); } catch (Exception) { }
        yield return new WaitForSeconds(0.8f);
    }

    // 商店货位：`ShopItemController` 自己摆（`decompiled/ShopItemController.cs:130-190` 的形状），
    // 与 `tests/DropInfoVisualHarness.cs` 的 `PrepareShop` 同一套字段。
    private IEnumerator PickupSweepShopProximity(PlayerController player, Vector2 near, float startedAt)
    {
        GameObject shelf = null;
        // 先让玩家站定，再把货位摆到**玩家当前所在格**：这样"货位↔玩家"的距离与房间内容、
        // 传送到哪一格都无关。试过三种"站到货位旁边"的写法，两端都不成立：
        //   站在货位旁 1.0 → 地面那件更近；站正上方 0.55 → 客机另有原生物件近 0.06；
        //   站货位正中 → 玩家被推到相邻可行走格，货位距离仍是 1.00，客机那件 0.77 更近。
        player.WarpToPoint(near + new Vector2(3f, 3f), false, true);
        yield return new WaitForSeconds(0.8f);
        try
        {
            PickupObject template = SweepPassiveTemplate(2);
            RoomHandler room = player.CurrentRoom;
            if (template != null && room != null)
            {
                shelf = new GameObject("Pickup sweep shop item");
                Transform transform = shelf.transform;
                Vector2 at = player.CenterPosition;
                transform.position = at.ToVector3ZUp();
                transform.parent = room.hierarchyParent;
                ShopItemController controller = shelf.AddComponent<ShopItemController>();
                controller.item = template;
                tk2dSprite sprite = shelf.AddComponent<tk2dSprite>();
                controller.sprite = sprite;
                tk2dSprite source = template.GetComponent<tk2dSprite>();
                if (source == null) source = template.GetComponentInChildren<tk2dSprite>();
                if (source == null) { UnityEngine.Object.Destroy(shelf); shelf = null; }
                else
                {
                    sprite.SetSprite(source.Collection, source.spriteId);
                    sprite.PlaceAtPositionByAnchor(transform.position, tk2dBaseSprite.Anchor.MiddleCenter);
                    sprite.HeightOffGround = 1f;
                    sprite.UpdateZDepth();
                    if (!room.IsRegistered(controller)) room.RegisterInteractable(controller);
                }
            }
            else Log("PICKUP-HIGHLIGHT-SWEEP shop could not build (template=" + (template != null) + ")");
        }
        catch (Exception e) { Log("PICKUP-HIGHLIGHT-SWEEP shop ERROR=" + e.GetType().Name + " " + e.Message); shelf = null; }
        if (shelf == null) { yield return new WaitForSeconds(0.2f); yield break; }
        Vector2 where = shelf.GetComponent<ShopItemController>().sprite.WorldCenter;
        Log("PICKUP-HIGHLIGHT-SWEEP expect-shop id="
            + shelf.GetComponent<ShopItemController>().item.PickupObjectId.ToString(CultureInfo.InvariantCulture));
        Log("PICKUP-HIGHLIGHT-SWEEP shop role=" + role + " shelf=" + where.ToString()
            + " player=" + player.CenterPosition.ToString()
            + " dist=" + Vector2.Distance(player.CenterPosition, where).ToString("F2"));
        // 这一段要证明的是「**货位**成为选中那件」，所以站位必须让货位是最近的。两次都不是：
        //   * 站在 `shelf + (-1,0)`：那里离地面那件更近（`sel=[0:SmallHeart@0.30;1:Scope@0.69]`）；
        //   * 站在 `shelf + (0,0.55)`：主机侧够了（`sel=[0:Scope@1.40]`），但客机房间里另有一件
        //     原生地面拾取物只近了 0.06（`sel=[0:SmallHeart@1.34;1:Scope@1.40]`）——两端房间内容
        //     不完全一样，靠"站得够近"这种相对位置治不了。
        // 已经站在它上面：不再传送（传送会把人推开一格）。
        yield return PickupSweepWaitCandidate(8f);
        PickupSweepHighlight("proximity-shop", startedAt);
        yield return Barrier("pickup-sweep-highlight-shop");
        try { if (shelf != null) UnityEngine.Object.Destroy(shelf); } catch (Exception) { }
        yield return new WaitForSeconds(0.8f);
    }

    private int PickupSweepPedestalInRoom(RoomHandler room)
    {
        try
        {
            if (room == null) return -1;
            System.Collections.Generic.IList<IPlayerInteractable> items = room.GetRoomInteractables();
            if (items == null) return -1;
            int count = 0;
            for (int i = 0; i < items.Count; i++) if (items[i] as RewardPedestal != null) count++;
            return count;
        }
        catch (Exception) { return -1; }
    }

    private static RewardPedestal PedestalPrefabForSweep()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.Dungeon == null || gm.Dungeon.sharedSettingsPrefab == null) return null;
        WeightedGameObjectCollection table = gm.Dungeon.sharedSettingsPrefab.ChestsForBosses;
        if (table == null || table.elements == null) return null;
        for (int i = 0; i < table.elements.Count; i++)
        {
            WeightedGameObject entry = table.elements[i];
            if (entry == null || entry.gameObject == null) continue;
            RewardPedestal pedestal = entry.gameObject.GetComponent<RewardPedestal>();
            if (pedestal != null) return pedestal;
        }
        return null;
    }

    // 确定性被动道具：按 PickupObjectId 升序取第 `rank` 个（不抽掉落表）。
    // **三种来源必须用不同的内容**：先前都用同一件 `Scope(102)`，卡片读数就分不清"选中的是
    // 台子上的"还是"地面残留的那件"——三段的 row 一模一样，等于没读数。
    // 用不同 id 之后，`row=<pickupId>/<name>/<quality>` 直接指认是哪一件。
    private PickupObject SweepPassiveTemplate(int rank = 0)
    {
        try
        {
            List<PickupObject> all = PickupObjectDatabase.Instance.Objects;
            List<PickupObject> fits = new List<PickupObject>();
            for (int i = 0; i < all.Count; i++)
            {
                PickupObject candidate = all[i];
                if (candidate == null || !(candidate is PassiveItem)) continue;
                if (candidate.name.Contains("(Clone)") || candidate.PickupObjectId <= 0) continue;
                fits.Add(candidate);
            }
            fits.Sort(delegate(PickupObject a, PickupObject b)
            { return a.PickupObjectId.CompareTo(b.PickupObjectId); });
            return rank < fits.Count ? fits[rank] : (fits.Count > 0 ? fits[0] : null);
        }
        catch (Exception e) { Log("PICKUP-HIGHLIGHT-SWEEP template ERROR=" + e.GetType().Name); return null; }
    }

    private void PickupSweepSample(StreamWriter file, string phase, float startedAt, Vector2 deathPosition)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (player == null || file == null) return;
        Vector2 here = player.CenterPosition;
        IDictionary coins = PickupSweepCoins();
        if (coins == null) return;
        float now = Time.realtimeSinceStartup - startedAt;
        foreach (DictionaryEntry entry in coins)
        {
            object world = entry.Value;
            Vector2 shared;
            if (!PickupSweepGrounded(world) || !PickupSweepSharedPosition(world, out shared)) continue;
            CurrencyPickup pickup = PickupSweepMember<CurrencyPickup>(world, "pickup", null);
            if (pickup == null) continue;
            Vector2 replica = pickup.transform.position;
            float dRep = Vector2.Distance(here, replica);
            if (dRep > 12f) continue;
            PickupMover mover = pickup.GetComponent<PickupMover>();
            int claimState = 0;
            IDictionary claims = PickupSweepField<IDictionary>("clientClaims", null);
            if (claims != null)
                foreach (DictionaryEntry claim in claims)
                    if (PickupSweepMember<uint>(claim.Value, "CoinId", 0u) == (uint)entry.Key)
                        claimState = PickupSweepMember<byte>(claim.Value, "State", 0) + 1;
            file.WriteLine(string.Join("\t", new string[]
            {
                phase,
                now.ToString("F2", CultureInfo.InvariantCulture),
                role,
                Convert.ToString(entry.Key, CultureInfo.InvariantCulture),
                shared.x.ToString("F2", CultureInfo.InvariantCulture),
                shared.y.ToString("F2", CultureInfo.InvariantCulture),
                replica.x.ToString("F2", CultureInfo.InvariantCulture),
                replica.y.ToString("F2", CultureInfo.InvariantCulture),
                here.x.ToString("F2", CultureInfo.InvariantCulture),
                here.y.ToString("F2", CultureInfo.InvariantCulture),
                dRep.ToString("F2", CultureInfo.InvariantCulture),
                Vector2.Distance(replica, shared).ToString("F2", CultureInfo.InvariantCulture),
                mover != null && mover.enabled ? "1" : "0",
                mover != null ? "1" : "0",
                PickupSweepMember<bool>(pickup, "PreventPickup", false) ? "1" : "0",
                claimState.ToString(CultureInfo.InvariantCulture),
                PickupSweepAttractSlot(world)
            }));
        }
    }

    private static long PickupScanReading(object scan, string name)
    {
        if (scan == null) throw new MissingMemberException(typeof(EtgMultiplayerPlugin).FullName, "pickupHighlightScanCore");
        PropertyInfo query = scan.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
        if (query == null || !query.CanRead || query.PropertyType != typeof(long))
            throw new MissingMemberException(scan.GetType().FullName, name);
        return (long)query.GetValue(scan, null);
    }

    // #375「主机、客机**各自**靠近」判据的只读出口：两端都按产品自己的窗口读数
    //（`PICKUP-HIGHLIGHT win=…` 那一行）与选中候选记一笔。夹具只读字段，不碰任何判定。
    private void PickupSweepHighlight(string phase, float startedAt)
    {
        try
        {
            object scan = StateField<object>("pickupHighlightController", "pickupHighlightScanCore");
            long ground = PickupScanReading(scan, "GroundSeen");
            long pedestal = PickupScanReading(scan, "PedestalSeen");
            long shop = PickupScanReading(scan, "ShopSeen");
            long childGun = PickupScanReading(scan, "ChildGunHits");
            long scans = PickupScanReading(scan, "Scans");
            int selection = PickupSweepField<int>("pickupHighlightSelection", -1);
            bool manual = PickupSweepField<bool>("pickupHighlightManual", false);
            string selected = "-";
            // `pickupHighlightCandidates` 是 `List<PickupHighlightCandidate>`（结构体列表），不是字典；
            // 用 `IDictionary` 做泛型收窄会永远拿到 null（第一版就是这样，读数全是 -1）。
            IList list = null;
            try
            {
                FieldInfo field = AccessTools.Field(typeof(EtgMultiplayerPlugin), "pickupHighlightCandidates");
                if (field != null && !ReferenceEquals(mod, null)) list = field.GetValue(mod) as IList;
            }
            catch (Exception) { }
            if (list != null && selection >= 0 && selection < list.Count)
            {
                PickupObject pickup = PickupSweepMember<PickupObject>(list[selection], "pickup", null);
                if (pickup != null) selected = pickup.name + "(" + pickup.PickupObjectId + ")";
            }
            StringBuilder names = new StringBuilder("sel=[");
            if (list != null)
                for (int i = 0; i < list.Count && i < 6; i++)
                {
                    PickupObject entryPickup = PickupSweepMember<PickupObject>(list[i], "pickup", null);
                    float squared = PickupSweepMember<float>(list[i], "distanceSquared", -1f);
                    if (i > 0) names.Append(';');
                    names.Append(i).Append(':').Append(entryPickup != null
                        ? entryPickup.name + "(" + entryPickup.PickupObjectId + ")" : "-")
                        .Append('@').Append(Math.Sqrt(Math.Max(0f, squared)).ToString("F2", CultureInfo.InvariantCulture));
                }
            names.Append(']');
            Log("PICKUP-HIGHLIGHT-SWEEP " + phase + " t=" + (Time.realtimeSinceStartup - startedAt).ToString("F2", CultureInfo.InvariantCulture)
                + " role=" + role + " scans=" + scans + " srcGround=" + ground + " srcPedestal=" + pedestal
                + " srcShop=" + shop + " hitPedestal=" + PickupScanReading(scan, "PedestalHits")
                + " hitShop=" + PickupScanReading(scan, "ShopHits")
                + " hitChildGun=" + childGun + " candidates=" + (list == null ? -1 : list.Count)
                + " selection=" + selection + " manual=" + manual + " selected=" + selected
                + " nearCoins=" + PickupSweepCoinsWithin(2.5f)
                + " row=" + PickupSweepRowText()
                + " " + names.ToString());
        }
        catch (Exception e) { Log("PICKUP-HIGHLIGHT-SWEEP " + phase + " role=" + role + " ERROR=" + e.GetType().Name); }
    }

    // #239 F5-2: AC2/AC3 assertions must not abort before the evidence is on disk.  Every condition is
    // recorded here, the result/alive files are written and flushed, and only the summary at the end throws.
    private void PickupSweepRecord(List<string> failures, bool ok, string text)
    {
        if (ok) { Log("PICKUP-SWEEP CHECK " + text); return; }
        failures.Add(text);
        Log("PICKUP-SWEEP FAIL " + text);
    }

    private IEnumerator PickupSweepChecks()
    {
        // #355：不传 kind 的既有普通金币入口仍逐字走原分支。
        if (Arg("-etgm-pickup-sweep-kind") == "Meta")
        {
            yield return MetaCoinSweepChecks();
            yield break;
        }
        string sweepCase = "pickup-sweep-2p";
        Log("PICKUP-SWEEP scenario=" + sweepCase + " role=" + role + " items=" + PickupSweepItems());
        if (role != "A" && role != "B")
        {
            Check(false, "pickup sweep needs the two-peer roles A,B");
            yield break;
        }
        yield return Wait("pickup sweep session", delegate { return PickupSweepField<bool>("sessionStarted", false); }, 60f);
        GameManager gm = GameManager.Instance;
        Check(gm != null && gm.PrimaryPlayer != null, "pickup sweep needs a native player");
        PlayerController player = gm.PrimaryPlayer;
        string sweepRoot = PickupSweepDirectory();
        int walletBefore = player.carriedConsumables.Currency;
        long rejectsBefore = PickupSweepField<long>("coinCollectRejects", 0L);
        long starvedBefore = PickupSweepField<long>("coinClaimStarved", 0L);
        int items = PickupSweepItems();
        List<string> sweepFailures = new List<string>();

        if (role == "A") yield return PickupSweepDropReward();

        yield return Wait("pickup sweep death plan", delegate
        { return File.Exists(Path.Combine(sweepRoot, "death.tsv")); }, 30f);
        string[] deathFields = File.ReadAllText(Path.Combine(sweepRoot, "death.tsv")).Split('\t');
        Vector2 deathPosition = new Vector2(float.Parse(deathFields[0], CultureInfo.InvariantCulture),
            float.Parse(deathFields[1], CultureInfo.InvariantCulture));

        int pieces = 0;
        yield return Wait("pickup sweep reward pieces", delegate
        { return PickupSweepLiveCoins(deathPosition, 7f, null) > 0; }, 45f,
            delegate { return "pieces=" + PickupSweepLiveCoins(deathPosition, 7f, null) + " expected=" + items; });
        pieces = PickupSweepLiveCoins(deathPosition, 7f, null);
        int pieceSum = PickupSweepCoinSum(deathPosition, 7f);
        Check(pieces > 0, "pickup sweep sees the shared reward coins (pieces=" + pieces + ")");
        Check(pieceSum == items, "the shared reward pieces sum to the pinned total (sum=" + pieceSum + " expected=" + items + ")");

        string samplesPath = Path.Combine(output, "pickup-sweep-samples-" + role + ".tsv");
        string eventsPath = Path.Combine(output, "pickup-sweep-events-" + role + ".tsv");
        StreamWriter samples = new StreamWriter(samplesPath, false, Encoding.UTF8);
        StreamWriter events = new StreamWriter(eventsPath, false, Encoding.UTF8);
        samples.WriteLine("phase\tt\trole\tcoinId\tsharedX\tsharedY\treplicaX\treplicaY\tplayerX\tplayerY\tdRep\tdShared\tmover\tpm\tpreventPickup\tclaimState\tattractSlot");
        events.WriteLine("phase\tt\trole\tevent\tdetail");
        float startedAt = Time.realtimeSinceStartup;
        events.WriteLine("start\t0\t" + role + "\tsetup\tpieces=" + pieces + " total=" + items + " death=" + deathPosition);
        try
        {
            // AC1 window: the client stands still next to the heap; only the coin may move.
            yield return Barrier("pickup-sweep-ready");
            if (role == "B")
            {
                player.WarpToPoint(deathPosition + Vector2.up * 4.6f, false, true);
                events.WriteLine("window\t" + (Time.realtimeSinceStartup - startedAt).ToString("F2", CultureInfo.InvariantCulture)
                    + "\t" + role + "\twarp\t" + (deathPosition + Vector2.up * 4.6f));
            }
            PickupSweepHighlight("window", startedAt);
            float windowEnd = Time.realtimeSinceStartup + PickupSweepStandSeconds;
            while (Time.realtimeSinceStartup < windowEnd)
            {
                PickupSweepSample(samples, "window", startedAt, deathPosition);
                yield return new WaitForSeconds(PickupSweepSampleSeconds);
            }
            // F5-5: approach the nearest coin to 1.2 units and hold 1.0 s before touching it, so first
            // contact is not an instantaneous reject on either product.  The AC1 window above is unchanged.
            if (role == "B")
            {
                Vector2 approachTarget;
                if (PickupSweepNearestCoin(player.CenterPosition, 12f, out approachTarget))
                {
                    Vector2 away = player.CenterPosition - approachTarget;
                    if (away.sqrMagnitude < 0.0001f) away = Vector2.up;
                    Vector2 stand = approachTarget + away.normalized * 1.2f;
                    float approachEnd = Time.realtimeSinceStartup + 6f;
                    while (Time.realtimeSinceStartup < approachEnd)
                    {
                        if (Vector2.Distance(player.CenterPosition, stand) <= 0.35f) break;
                        player.ForceMoveToPoint(stand, 0f, 0.9f);
                        PickupSweepSample(samples, "approach", startedAt, deathPosition);
                        yield return new WaitForSeconds(PickupSweepSampleSeconds);
                    }
                    float holdEnd = Time.realtimeSinceStartup + 1f;
                    while (Time.realtimeSinceStartup < holdEnd)
                    {
                        PickupSweepSample(samples, "hold", startedAt, deathPosition);
                        yield return new WaitForSeconds(PickupSweepSampleSeconds);
                    }
                    // #294 判据里「货币仍直接吸取且不出现货币信息卡」这一条**本轮没有在双端取证**。
                    // 试过把它放在这里（客机站在一枚活币旁 1.2f 时读 `nearCoins` 与候选数），两次都
                    // 把 #239 自己的断言弄红：客机会顺手把这枚币捡走，`claimAccepted` 从 2 变 3、
                    // `ac2-wallet` 与 `ag2-accepted-not-duplicated` 同时失败（`native-375u/375z4b`）。
                    // 换句话说，"证明币在附近却不进候选"与"币被客机全部吸走"在同一窗里互斥，
                    // 不能靠调站位同时满足。这里如实不取这一条，不用"附近没有币"冒充"货币被排除"。
                    events.WriteLine("approach\t" + (Time.realtimeSinceStartup - startedAt).ToString("F2", CultureInfo.InvariantCulture)
                        + "\t" + role + "\tstand\t" + stand);
                }
            }
            events.WriteLine("walk\t" + (Time.realtimeSinceStartup - startedAt).ToString(CultureInfo.InvariantCulture)
                + "\t" + role + "\tbegin\tcoins=" + PickupSweepLiveCoins(deathPosition, 12f, null));
            // Collection: the client walks onto every coin it sees; the host stays put (negative control).
            float walkEnd = Time.realtimeSinceStartup + 30f;
            while (Time.realtimeSinceStartup < walkEnd)
            {
                if (role == "B")
                {
                    Vector2 target;
                    if (PickupSweepNearestCoin(player.CenterPosition, 12f, out target))
                        player.ForceMoveToPoint(target, 0f, 0.9f);
                }
                PickupSweepSample(samples, "walk", startedAt, deathPosition);
                int left = PickupSweepLiveCoins(deathPosition, 8f, null);
                if (left == 0 && Time.realtimeSinceStartup > windowEnd + 1f) break;
                yield return new WaitForSeconds(PickupSweepSampleSeconds);
            }
            events.WriteLine("settle\t" + (Time.realtimeSinceStartup - startedAt).ToString("F2", CultureInfo.InvariantCulture)
                + "\t" + role + "\tbegin\tleft=" + PickupSweepLiveCoins(deathPosition, 8f, null));
            yield return new WaitForSeconds(PickupSweepSettleSeconds);
            PickupSweepSample(samples, "settle", startedAt, deathPosition);
            PickupSweepHighlight("settle", startedAt);
        }
        finally
        {
            samples.Flush();
            samples.Close();
            events.Flush();
            events.Close();
        }

        // F5-1/F5-2/F5-3: per-role facts are written into THIS role's directory (same place as the
        // samples) before any assertion, then judged without aborting, so RED still leaves complete files.
        int walletAfter = player.carriedConsumables.Currency;
        long rejectsAfter = PickupSweepField<long>("coinCollectRejects", rejectsBefore);
        long starvedAfter = PickupSweepField<long>("coinClaimStarved", starvedBefore);
        long rejectDelta = rejectsAfter - rejectsBefore;
        long starvedDelta = starvedAfter - starvedBefore;
        int walletDelta = walletAfter - walletBefore;
        List<uint> aliveIds = new List<uint>();
        int survivors = PickupSweepLiveCoins(deathPosition, 8f, aliveIds);
        int preventResidual = PickupSweepPreventResidual(deathPosition, 8f);
        int claims = PickupSweepClaimCount();
        long cumulative = 0L;
        object ledger = PickupSweepField<object>("incomeLedger", null);
        if (ledger != null) cumulative = PickupSweepMember<long>(ledger, "TotalCommitted", 0L);
        byte slotNow = PickupSweepField<byte>("mySlot", 0);

        string alivePath = Path.Combine(output, "alive-" + role + ".txt");
        string resultPath = Path.Combine(output, "pickup-sweep-result-" + role + ".tsv");
        File.WriteAllText(alivePath, string.Join(",", aliveIds.ConvertAll(delegate(uint id) { return id.ToString(CultureInfo.InvariantCulture); }).ToArray()));
        File.WriteAllText(resultPath, string.Join("\t", new string[]
        {
            "role\tslot\twalletBefore\twalletAfter\twalletDelta\trejectsBefore\trejectsAfter\trejectDelta\tstarvedBefore\tstarvedAfter\tstarvedDelta\tsurvivors\tpreventResidual\tclaims\tincomeCommitted\tpieces\tpieceSum"
        }) + Environment.NewLine + string.Join("\t", new string[]
        {
            role, slotNow.ToString(CultureInfo.InvariantCulture),
            walletBefore.ToString(CultureInfo.InvariantCulture), walletAfter.ToString(CultureInfo.InvariantCulture),
            walletDelta.ToString(CultureInfo.InvariantCulture),
            rejectsBefore.ToString(CultureInfo.InvariantCulture), rejectsAfter.ToString(CultureInfo.InvariantCulture),
            rejectDelta.ToString(CultureInfo.InvariantCulture),
            starvedBefore.ToString(CultureInfo.InvariantCulture), starvedAfter.ToString(CultureInfo.InvariantCulture),
            starvedDelta.ToString(CultureInfo.InvariantCulture),
            survivors.ToString(CultureInfo.InvariantCulture),
            preventResidual.ToString(CultureInfo.InvariantCulture), claims.ToString(CultureInfo.InvariantCulture),
            cumulative.ToString(CultureInfo.InvariantCulture), pieces.ToString(CultureInfo.InvariantCulture),
            pieceSum.ToString(CultureInfo.InvariantCulture)
        }) + Environment.NewLine);
        Log("PICKUP-SWEEP result role=" + role + " slot=" + slotNow + " wallet=" + walletBefore + "->" + walletAfter
            + " rejectDelta=" + rejectDelta + " starvedDelta=" + starvedDelta + " survivors=" + survivors
            + " prevent=" + preventResidual + " claims=" + claims + " committed=" + cumulative);

        // #375「主机、客机各自靠近」——**必须放在上面全部断言之后**。
        //   * 放在 AC1 窗口之前会破坏「客机原地不动」：失败条目 1 → 8（`native-375k/l`）；
        //   * 放在 settle 之后、断言之前也不行：这一段会让玩家**捡走**摆出来的东西，
        //     钱包 delta 从 +10 变成 +60、`ag2-accepted-not-duplicated` 也变红（`native-375u`）。
        // 断言已在上面的 `walletAfter` 里取过，所以放在这里再也影响不到任何 #239 判定；
        // 这个 barrier 让两端互相等，客机不会像早先那样提前退出。
        yield return PickupSweepHighlightProximity(player, deathPosition, samples, startedAt);
        yield return Barrier("pickup-sweep-collected");
        PickupSweepSample(samples, "final", startedAt, deathPosition);
        if (role == "B")
        {
            int aliveA = 0;
            // Path.Combine(a, b, c) is not in the Unity 3.5 mscorlib this probe compiles against.
            string otherAlive = Path.Combine(Path.Combine(root, "A"), "alive-A.txt");
            if (File.Exists(otherAlive))
            {
                string rawAlive = File.ReadAllText(otherAlive).Trim();
                aliveA = rawAlive.Length == 0 ? 0 : rawAlive.Split(',').Length;
            }
            PickupSweepRecord(sweepFailures, aliveA == 0 && aliveIds.Count == 0,
                "both processes agree no coin survives the sweep (A=" + aliveA + " B=" + aliveIds.Count + ")");
        }
        PickupSweepRecord(sweepFailures, walletDelta == items,
            "the " + role + " wallet gained exactly +" + items + " (delta=" + walletDelta + ")");
        // F5-3: only a *new* refusal fails the sweep; the before/after/delta readings stay in the row.
        PickupSweepRecord(sweepFailures, rejectDelta == 0,
            "no claim was rejected on the " + role + " side (before=" + rejectsBefore + " after=" + rejectsAfter + " delta=" + rejectDelta + ")");
        PickupSweepRecord(sweepFailures, survivors == 0, "no coin piece survives on the " + role + " process (survivors=" + survivors + ")");
        PickupSweepRecord(sweepFailures, preventResidual == 0, "no PreventPickup residual on the " + role + " process (residual=" + preventResidual + ")");
        PickupSweepRecord(sweepFailures, claims == 0, "no open client claim is left on the " + role + " process (claims=" + claims + ")");
        PickupSweepRecord(sweepFailures, starvedDelta == 0,
            "no claim starved on the " + role + " side (before=" + starvedBefore + " after=" + starvedAfter + " delta=" + starvedDelta + ")");
        if (role == "A")
            PickupSweepRecord(sweepFailures, cumulative >= items, "the host income ledger holds the team income (cumulative=" + cumulative + ")");
        Check(sweepFailures.Count == 0, "pickup sweep failed " + sweepFailures.Count + " check(s): " + string.Join(" | ", sweepFailures.ToArray()));
        Log("PICKUP-SWEEP PASS " + sweepCase + " role=" + role);
    }

    // #355 独立受控诊断：只观测产品；不把 #239 的普通钱包断言继承给档案 meta。
    // 标记 BulletMan 仍由 ApplyDamage -> HandleRewards -> HandleLootPinata -> SpawnCurrency 死亡掉落。
    // 原生 additionalMetas 仅在 IsBoss 分支使用，因此只在标记演员的 LootPinata 调用栈中临时
    // 使用 SubbossBar，并在该栈内 pin 原生 SpawnCurrency 的数量；不是杀真实 Boss、手造币或余额。
    private const int MetaSweepCount = 3;
    private const string MetaSweepOwner = "com.local.etg.realplay.meta355";
    private Harmony metaSweepHarmony;
    private StreamWriter metaSweepEvents, metaSweepSamples;
    private FieldInfo metaTraceField;
    private string metaOldTrace, metaOwnedTrace;
    private AIActor metaSweepActor;
    private HealthHaver.BossBarType metaOldBossBar;
    private bool metaLootScope, metaDropArmed, metaFinished, metaBaselineObserved;
    private bool metaEndObserved, metaCounterStartObserved, metaCounterEndObserved;
    private float metaStarted, metaStartBalance, metaEndBalance, metaNextSampleAt;
    private int metaWalletStart, metaWalletEnd, metaLastFrame = -1, metaEventCount, metaSampleCount;
    private long metaRegisteredStart, metaReplicasStart, metaClaimsStart, metaServedStart, metaNativeStart;
    private long metaRegisteredEnd, metaReplicasEnd, metaClaimsEnd, metaServedEnd, metaNativeEnd;
    private string metaPhase = "setup";
    private Vector2 metaDropPosition;
    private MetaSweepPlan metaSweepPlan;
    private MetaSweepCoin[] metaStableCoins = new MetaSweepCoin[0];
    private readonly HashSet<uint> metaOldIds = new HashSet<uint>();
    private int metaTableReads, metaEntryReads;
    private readonly Dictionary<uint, CurrencyPickup> metaSeenEntities = new Dictionary<uint, CurrencyPickup>();
    private readonly List<string> metaErrors = new List<string>();
    private readonly List<string> metaFailures = new List<string>();
    // #382 受控变体：B 端丢弃已知币的 0x40 重播（等同重播窗口内全部丢失或晚加入），
    // 主机 20s 重播窗口关闭后由 B 请求一次 income 基线；只有基线能让已有副本跟到主机落点。
    private static readonly bool meta382LateBaseline = Environment.GetEnvironmentVariable("ETGM_META382_LATE_BASELINE") == "1";
    private int meta382DroppedResends;
    private bool meta382BaselineInstalled;
    private long meta382InstallsBefore, meta382InstallsAfter;

    [Serializable] public sealed class MetaSweepSprite
    {
        public bool observed, enabled, active, rendererObserved, rendererEnabled, rendererVisible, animatorObserved, animatorEnabled;
        public int spriteId, animationFrame;
        public string spriteName, shader, material, clip, defaultClip;
        public float x, y, z;
    }
    [Serializable] public sealed class MetaSweepCoin
    {
        public uint id;
        public bool worldObserved, pickupObserved, metaObserved, isMeta, amountObserved, positionObserved;
        public int pickupId, amount, instanceId, nativeAmount;
        public byte phase;
        public float sharedX, sharedY, x, y, z;
        public bool currencyEnabled, currencyActive, preventPickup, latch;
        public MetaSweepSprite sprite, target;
        public bool holoObserved, holoEnabled, holoActive, automatic, notAHologram, arcObserved, arcEnabled;
        public string arcShader;
        public bool debrisObserved, debrisEnabled, debrisActive, debrisStatic, debrisSrbMotion;
        public float debrisX, debrisY, debrisZ, height;
    }
    [Serializable] public sealed class MetaSweepPlayer
    {
        public int instanceId;
        public bool primary, inRoom, inputReady;
        public float x, y, distance;
        public string room;
        // #355 步行诊断：只读原生状态，判断"走不动"是输入、碰撞、定身还是被传送回位。
        public bool usingForcedInput, isGhost, isFalling, isDodgeRolling, isInputOverridden;
        public string inputState;
        public float velocityX, velocityY, impartedX, impartedY;
    }
    [Serializable] public sealed class MetaSweepPlan
    {
        public int schema = 1, expected = MetaSweepCount;
        public string caseId = "meta-coin-sweep-2p", role = "A", room;
        public float dropX, dropY, parkX, parkY;
        public MetaSweepCoin[] targets = new MetaSweepCoin[0];
    }
    [Serializable] public sealed class MetaSweepFrame
    {
        public int schema = 1, frame, tableCount;
        public uint[] tableIds = new uint[0];
        public string role, phase, utc;
        public float t;
        public bool worldObserved;
        public MetaSweepPlayer[] players;
        public MetaSweepCoin[] coins;
    }
    [Serializable] public sealed class MetaSweepEvent
    {
        public int schema = 1, frame, instanceId, pickupId, amount;
        public uint id;
        public string role, kind, phase, utc, origin, detail, coinRoom, playerRoom;
        public bool walking, playerInCoinRoom;
        public float t, x, y, playerX, playerY, distance, balanceBefore, balanceAfter;
        public bool playerPrimary, anyPlayerInRoom, balanceBeforeObserved, balanceAfterObserved;
    }
    [Serializable] public sealed class MetaSweepResult
    {
        public int schema = 1, expected = MetaSweepCount, samples, events, walletStart, walletEnd;
        public string caseId = "meta-coin-sweep-2p", role, verdict, boundary, tracePath, screenshot;
        public bool completed, baselineObserved, endObserved, counterStartObserved, counterEndObserved, traceRestored;
        public float metaStart, metaEnd;
        public long registeredStart, registeredEnd, replicasStart, replicasEnd, claimsStart, claimsEnd;
        public long servedStart, servedEnd, nativeStart, nativeEnd;
        public MetaSweepPlan plan;
        public MetaSweepCoin[] visibleCoins;
        public uint[] observedEntityIds, survivingWorldIds, survivingEntityIds;
        public string[] failures, errors, diagnostics;
        public bool lateBaseline, lateBaselineInstalled;
        public int droppedResends;
        public long lateBaselineInstallsBefore, lateBaselineInstallsAfter;
    }

    private static string MetaSweepJson(object value)
    {
        return MetaSweepDtoJson.Write(value);
    }
    private static T MetaSweepFromJson<T>(string path) where T : new()
    {
        return (T)MetaSweepReadValue(TinyJson.Parse(File.ReadAllText(path)), typeof(T));
    }
    private static object MetaSweepReadValue(object node, Type type)
    {
        if (node == null) return null;
        Dictionary<string, object> fields = node as Dictionary<string, object>;
        if (fields != null)
        {
            object value = Activator.CreateInstance(type);
            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public))
                if (!field.IsStatic)
                {
                    object raw;
                    if (fields.TryGetValue(field.Name, out raw)) field.SetValue(value, MetaSweepReadValue(raw, field.FieldType));
                }
            return value;
        }
        if (type.IsArray)
        {
            List<object> list = node as List<object>;
            if (list == null) throw new InvalidDataException("Expected JSON array for " + type.Name);
            Type itemType = type.GetElementType();
            Array values = Array.CreateInstance(itemType, list.Count);
            for (int i = 0; i < list.Count; i++) values.SetValue(MetaSweepReadValue(list[i], itemType), i);
            return values;
        }
        if (type == typeof(string)) return node as string;
        if (type == typeof(bool)) return Convert.ToBoolean(node, CultureInfo.InvariantCulture);
        if (type == typeof(int)) return Convert.ToInt32(node, CultureInfo.InvariantCulture);
        if (type == typeof(uint)) return Convert.ToUInt32(node, CultureInfo.InvariantCulture);
        if (type == typeof(long)) return Convert.ToInt64(node, CultureInfo.InvariantCulture);
        if (type == typeof(byte)) return Convert.ToByte(node, CultureInfo.InvariantCulture);
        if (type == typeof(float)) return Convert.ToSingle(node, CultureInfo.InvariantCulture);
        if (type == typeof(double)) return Convert.ToDouble(node, CultureInfo.InvariantCulture);
        throw new InvalidDataException("Unsupported Meta JSON type " + type.FullName);
    }
    private static string MetaSweepClean(string text)
    {
        return text == null ? null : text.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
    }
    private static bool MetaSweepBalance(out float value)
    {
        value = 0f;
        try
        {
            if (GameStatsManager.Instance == null) return false;
            value = GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.META_CURRENCY);
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
        catch { return false; }
    }
    private bool MetaSweepLong(string name, out long value)
    {
        value = 0L;
        try
        {
            FieldInfo field = AccessTools.Field(typeof(EtgMultiplayerPlugin), name);
            if (field == null || mod == null) return false;
            object raw = field.GetValue(mod);
            if (!(raw is long)) return false;
            value = (long)raw;
            return true;
        }
        catch { return false; }
    }
    private bool MetaSweepCounters(bool end)
    {
        long registered, replicas, claims, served, native;
        bool ok = MetaSweepLong("metaCoinsRegistered", out registered);
        ok = MetaSweepLong("metaReplicasMade", out replicas) && ok;
        ok = MetaSweepLong("metaCoinClaimsSent", out claims) && ok;
        ok = MetaSweepLong("metaCoinClaimsServed", out served) && ok;
        ok = MetaSweepLong("metaCoinsCollectedNative", out native) && ok;
        if (end)
        {
            metaRegisteredEnd = registered; metaReplicasEnd = replicas; metaClaimsEnd = claims;
            metaServedEnd = served; metaNativeEnd = native;
        }
        else
        {
            metaRegisteredStart = registered; metaReplicasStart = replicas; metaClaimsStart = claims;
            metaServedStart = served; metaNativeStart = native;
        }
        return ok;
    }
    private static MetaSweepSprite MetaSweepReadSprite(tk2dBaseSprite sprite)
    {
        MetaSweepSprite row = new MetaSweepSprite();
        row.observed = sprite != null;
        if (!row.observed) return row;
        row.enabled = sprite.enabled; row.active = sprite.gameObject.activeInHierarchy;
        row.spriteId = sprite.spriteId;
        row.spriteName = sprite.GetCurrentSpriteDef() == null ? null : sprite.GetCurrentSpriteDef().name;
        Vector3 center = sprite.WorldCenter;
        row.x = center.x; row.y = center.y; row.z = center.z;
        Renderer renderer = sprite.GetComponent<Renderer>();
        row.rendererObserved = renderer != null;
        if (renderer != null)
        {
            row.rendererEnabled = renderer.enabled; row.rendererVisible = renderer.isVisible;
            Material material = renderer.sharedMaterial; // 只读，不实例化/替换材质。
            row.material = material == null ? null : material.name;
            row.shader = material == null || material.shader == null ? null : material.shader.name;
        }
        tk2dSpriteAnimator animator = sprite.spriteAnimator;
        row.animatorObserved = animator != null;
        if (animator != null)
        {
            row.animatorEnabled = animator.enabled;
            // CreateCoinReplica postfix 可能早于 tk2d animator 的内部初始化；CurrentFrame 会 NRE。
            // 将未初始化与已观察到的 0 帧分开，不能在这里丢掉整枚币的 renderer/holo/debris 证据。
            try { row.animationFrame = animator.CurrentFrame; }
            catch (NullReferenceException) { row.animationFrame = -1; }
            row.clip = animator.CurrentClip == null ? null : animator.CurrentClip.name;
            row.defaultClip = animator.DefaultClip == null ? null : animator.DefaultClip.name;
        }
        return row;
    }
    private MetaSweepCoin MetaSweepReadCoin(uint id, object world)
    {
        MetaSweepCoin row = new MetaSweepCoin(); row.id = id; row.worldObserved = world != null;
        ushort pickupId;
        if (PickupSweepTryMember<ushort>(world, "pickupObjectId", out pickupId)) row.pickupId = pickupId;
        row.amountObserved = PickupSweepTryMember<int>(world, "amount", out row.amount);
        row.metaObserved = PickupSweepTryMember<bool>(world, "isMeta", out row.isMeta);
        Vector2 shared;
        row.positionObserved = PickupSweepSharedPosition(world, out shared);
        row.sharedX = shared.x; row.sharedY = shared.y;
        PickupSweepTryMember<byte>(world, "phase", out row.phase);
        CurrencyPickup pickup = null;
        // 产品可能把 Unity 对象存成非 CurrencyPickup 字段；null-safe TryMember 会吞类型差异。
        if (world != null) PickupSweepTryMember<CurrencyPickup>(world, "pickup", out pickup);
        row.pickupObserved = pickup != null;
        row.sprite = new MetaSweepSprite(); row.target = new MetaSweepSprite();
        if (pickup == null) return row;
        metaSeenEntities[id] = pickup;
        row.instanceId = pickup.GetInstanceID(); row.nativeAmount = pickup.currencyValue;
        row.currencyEnabled = pickup.enabled; row.currencyActive = pickup.gameObject.activeInHierarchy;
        row.preventPickup = pickup.PreventPickup;
        row.latch = false;
        try
        {
            FieldInfo latch = AccessTools.Field(typeof(CurrencyPickup), "m_hasBeenPickedUp");
            if (latch != null) row.latch = (bool)latch.GetValue(pickup);
        }
        catch (Exception e) { metaErrors.Add("pickup latch: " + e.Message); }
        Vector3 point = pickup.transform.position; row.x = point.x; row.y = point.y; row.z = point.z;
        row.sprite = MetaSweepReadSprite(pickup.sprite);
        HologramDoer holo = pickup.GetComponent<HologramDoer>();
        row.holoObserved = holo != null;
        if (holo != null)
        {
            row.holoEnabled = holo.enabled; row.holoActive = holo.gameObject.activeInHierarchy;
            row.automatic = holo.Automatic; row.notAHologram = holo.NotAHologram;
            row.target = MetaSweepReadSprite(holo.TargetAutomaticSprite);
            row.arcObserved = holo.ArcRenderer != null;
            if (holo.ArcRenderer != null)
            {
                row.arcEnabled = holo.ArcRenderer.enabled;
                Material arc = holo.ArcRenderer.sharedMaterial;
                row.arcShader = arc == null || arc.shader == null ? null : arc.shader.name;
            }
        }
        DebrisObject debris = pickup.GetComponent<DebrisObject>();
        row.debrisObserved = debris != null;
        if (debris != null)
        {
            row.debrisEnabled = debris.enabled; row.debrisActive = debris.gameObject.activeInHierarchy;
            row.debrisStatic = debris.Static; row.debrisSrbMotion = debris.shouldUseSRBMotion;
            Vector3 dp = debris.transform.position; row.debrisX = dp.x; row.debrisY = dp.y; row.debrisZ = dp.z;
            row.height = pickup.sprite == null ? 0f : pickup.sprite.HeightOffGround;
        }
        return row;
    }
    private MetaSweepCoin[] MetaSweepReadCoins()
    {
        List<MetaSweepCoin> rows = new List<MetaSweepCoin>();
        IDictionary coins = PickupSweepCoins();
        if (coins == null) return rows.ToArray();

        foreach (DictionaryEntry entry in coins)
        {
            if (!(entry.Key is uint)) { if (metaErrors.Count < 16) metaErrors.Add("world key type=" + (entry.Key == null ? "null" : entry.Key.GetType().FullName)); continue; }
            uint id = (uint)entry.Key; ushort pickupId;
            bool old = metaOldIds.Contains(id);
            bool idRead = PickupSweepTryMember<ushort>(entry.Value, "pickupObjectId", out pickupId);
            if (old || !idRead || pickupId != 297) continue;
            try { rows.Add(MetaSweepReadCoin(id, entry.Value)); }
            catch (Exception e)
            {
                // 组件缺失/尚未 Start 也要留下 id 与错误，不能把整批观测当成“只有一枚”。
                MetaSweepCoin partial = new MetaSweepCoin(); partial.id = id;
                rows.Add(partial);
                if (metaErrors.Count < 16) metaErrors.Add("coin " + id + " read: " + MetaSweepClean(e.ToString()));
            }
        }
        rows.Sort(delegate(MetaSweepCoin a, MetaSweepCoin b) { return a.id.CompareTo(b.id); });
        return rows.ToArray();
    }
    private MetaSweepPlayer[] MetaSweepPlayers()
    {
        List<MetaSweepPlayer> rows = new List<MetaSweepPlayer>();
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.AllPlayers == null) return rows.ToArray();
        foreach (PlayerController player in gm.AllPlayers)
        {
            if (player == null) continue;
            MetaSweepPlayer row = new MetaSweepPlayer(); row.instanceId = player.GetInstanceID();
            row.primary = player == gm.PrimaryPlayer; row.inputReady = player.AcceptingAnyInput && !player.IsInputOverridden;
            Vector2 p = player.CenterPosition; row.x = p.x; row.y = p.y;
            row.distance = Vector2.Distance(p, metaDropPosition);
            row.inRoom = player.CurrentRoom != null && player.CurrentRoom == metaDropPosition.GetAbsoluteRoom();
            row.room = player.CurrentRoom == null ? null : player.CurrentRoom.GetRoomName();
            row.usingForcedInput = player.usingForcedInput;
            row.isGhost = player.IsGhost; row.isFalling = player.IsFalling; row.isDodgeRolling = player.IsDodgeRolling;
            row.isInputOverridden = player.IsInputOverridden; row.inputState = player.CurrentInputState.ToString();
            if (player.specRigidbody != null)
            {
                Vector2 v = player.specRigidbody.Velocity; row.velocityX = v.x; row.velocityY = v.y;
            }
            Vector2 imp = player.ImpartedVelocity; row.impartedX = imp.x; row.impartedY = imp.y;
            rows.Add(row);
        }
        return rows.ToArray();
    }
    private void MetaSweepSample()
    {
        float now = Time.realtimeSinceStartup;
        if (!metaDropArmed || metaSweepSamples == null || metaLastFrame == Time.frameCount || now < metaNextSampleAt) return;
        metaLastFrame = Time.frameCount;
        // 出生/拾取钩子保留瞬时事件；状态快照限 10Hz，避免序列化本身拖慢原生窗口。
        metaNextSampleAt = now + 0.1f;
        try
        {
            if (++metaSampleCount > 6000) { if (metaSampleCount == 6001) metaErrors.Add("sample budget exhausted"); return; }
            MetaSweepFrame row = new MetaSweepFrame(); row.frame = Time.frameCount; row.role = role;
            row.phase = metaPhase; row.utc = DateTime.UtcNow.ToString("o"); row.t = Time.realtimeSinceStartup - metaStarted;
            IDictionary table = PickupSweepCoins(); row.worldObserved = table != null;
            row.tableCount = table == null ? -1 : table.Count;
            List<uint> tableIds = new List<uint>();
            if (table != null) foreach (object key in table.Keys) if (key is uint) tableIds.Add((uint)key);
            row.tableIds = tableIds.ToArray();
            row.players = MetaSweepPlayers();
            row.coins = MetaSweepReadCoins();
            if (row.players == null) row.players = new MetaSweepPlayer[0];
            if (row.coins == null) row.coins = new MetaSweepCoin[0];
            metaSweepSamples.WriteLine(MetaSweepJson(row));
            if (metaSampleCount % 30 == 0) metaSweepSamples.Flush();
        }
        catch (Exception e) { if (metaErrors.Count < 16) metaErrors.Add("sample: " + MetaSweepClean(e.ToString())); }
    }
    private void MetaSweepWriteEvent(MetaSweepEvent row)
    {
        if (metaSweepEvents == null) return;
        try
        {
            if (++metaEventCount > 2048) { if (metaEventCount == 2049) metaErrors.Add("event budget exhausted"); return; }
            row.role = role; row.phase = metaPhase; row.frame = Time.frameCount;
            row.utc = DateTime.UtcNow.ToString("o"); row.t = Time.realtimeSinceStartup - metaStarted;
            row.detail = MetaSweepClean(row.detail);
            metaSweepEvents.WriteLine(MetaSweepJson(row)); metaSweepEvents.Flush();
        }
        catch (Exception e) { if (metaErrors.Count < 16) metaErrors.Add("event: " + e.Message); }
    }
    private uint MetaSweepId(CurrencyPickup pickup)
    {
        if (pickup == null) return 0u;
        IDictionary map = PickupSweepField<IDictionary>("coinIdByObject", null);
        if (map != null && map.Contains(pickup.GetInstanceID())) return (uint)map[pickup.GetInstanceID()];
        foreach (KeyValuePair<uint, CurrencyPickup> pair in metaSeenEntities)
            if (ReferenceEquals(pair.Value, pickup)) return pair.Key;
        return 0u;
    }
    public static void MetaSweepPickupPrefix(CurrencyPickup __instance, PlayerController player, out MetaSweepEvent __state)
    {
        __state = null;
        RealPlayProbe p = instance;
        if (p == null || !p.metaDropArmed || __instance == null || !__instance.IsMetaCurrency) return;
        try
        {
            MetaSweepEvent row = new MetaSweepEvent(); row.kind = "native-pickup-prefix";
            row.id = p.MetaSweepId(__instance); row.instanceId = __instance.GetInstanceID();
            row.pickupId = __instance.PickupObjectId; row.amount = __instance.currencyValue;
            Vector2 point = __instance.transform.position; row.x = point.x; row.y = point.y;
            row.playerPrimary = player != null && player == GameManager.Instance.PrimaryPlayer;
            RoomHandler coinRoom = point.GetAbsoluteRoom();
            row.coinRoom = coinRoom == null ? null : coinRoom.GetRoomName();
            row.playerRoom = player == null || player.CurrentRoom == null ? null : player.CurrentRoom.GetRoomName();
            row.playerInCoinRoom = player != null && coinRoom != null && player.CurrentRoom == coinRoom;
            row.walking = p.metaPhase == "walk" && p.role == "B";
            if (player != null)
            {
                row.playerX = player.CenterPosition.x; row.playerY = player.CenterPosition.y;
                row.distance = Vector2.Distance(player.CenterPosition, point);
            }
            row.anyPlayerInRoom = GameManager.Instance.IsAnyPlayerInRoom(point.GetAbsoluteRoom());
            string stack = Environment.StackTrace;
            row.origin = stack.Contains("OnPreCollision") ? "collision" : stack.Contains("CurrencyPickup.Update") ? "update-auto" : "other";
            row.detail = stack; row.balanceBeforeObserved = MetaSweepBalance(out row.balanceBefore);
            p.MetaSweepWriteEvent(row); __state = row;
        }
        catch (Exception e) { if (p.metaErrors.Count < 16) p.metaErrors.Add("pickup prefix: " + e.Message); }
    }
    public static void MetaSweepPickupPostfix(MetaSweepEvent __state)
    {
        RealPlayProbe p = instance;
        if (p == null || __state == null) return;
        try
        {
            __state.kind = "native-pickup-postfix";
            __state.balanceAfterObserved = MetaSweepBalance(out __state.balanceAfter);
            p.MetaSweepWriteEvent(__state);
        }
        catch (Exception e) { if (p.metaErrors.Count < 16) p.metaErrors.Add("pickup postfix: " + e.Message); }
    }
    private static void MetaSweepPacket(byte[] packet, string kind)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.metaDropArmed || packet == null || packet.Length < 38 || packet[4] != 0x40) return;
        try
        {
            if (BitConverter.ToUInt16(packet, 10) != 297) return;
            MetaSweepEvent row = new MetaSweepEvent(); row.kind = kind;
            row.id = BitConverter.ToUInt32(packet, 6); row.pickupId = BitConverter.ToUInt16(packet, 10);
            row.amount = BitConverter.ToUInt16(packet, 12); row.x = BitConverter.ToSingle(packet, 14); row.y = BitConverter.ToSingle(packet, 18);
            row.detail = "bytes=" + packet.Length + " revision=" + BitConverter.ToUInt32(packet, 22);
            p.MetaSweepWriteEvent(row);
        }
        catch (Exception e) { if (p.metaErrors.Count < 16) p.metaErrors.Add("packet: " + e.Message); }
    }
    public static void MetaSweepBuildPostfix(byte[] __result) { MetaSweepPacket(__result, "0x40-built"); }
    public static void MetaSweepSendPrefix(byte[] __0) { MetaSweepPacket(__0, "0x40-send-attempt"); }
    public static void MetaSweepReceivePrefix(byte[] __0) { MetaSweepPacket(__0, "0x40-receive"); }
    // #382：只吞已知币的重播；首包照常建副本（入世位姿），因此副本只能靠之后的基线跟位。
    public static bool Meta382DropResendPrefix(byte[] __0)
    {
        RealPlayProbe p = instance;
        if (p == null || !meta382LateBaseline || p.role != "B" || !p.metaDropArmed
            || __0 == null || __0.Length < 38 || __0[4] != 0x40) return true;
        try
        {
            if (BitConverter.ToUInt16(__0, 10) != 297) return true;
            IDictionary coins = p.PickupSweepCoins();
            if (coins == null || !coins.Contains(BitConverter.ToUInt32(__0, 6))) return true;
            p.meta382DroppedResends++;
            return false;
        }
        catch (Exception e) { if (p.metaErrors.Count < 16) p.metaErrors.Add("meta382 drop: " + e.Message); return true; }
    }
    public static void MetaSweepReplicaPostfix(object __0)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.metaDropArmed) return;
        try
        {
            ushort pickupId; uint id;
            if (!PickupSweepTryMember<ushort>(__0, "pickupObjectId", out pickupId) || pickupId != 297
                || !PickupSweepTryMember<uint>(__0, "coinId", out id)) return;
            object world = __0;
            try
            {
                FieldInfo field = AccessTools.Field(typeof(EtgMultiplayerPlugin), "worldCoins");
                object coins = field == null || p.mod == null ? null : field.GetValue(p.mod);
                IDictionary table = coins as IDictionary;
                if (table != null && table.Contains(id)) world = table[id];
            }
            catch (Exception e) { p.metaErrors.Add("world lookup: " + e.Message); }
            MetaSweepCoin coin = p.MetaSweepReadCoin(id, world);
            MetaSweepEvent row = new MetaSweepEvent(); row.kind = "create-replica-postfix";
            row.id = id; row.pickupId = pickupId; row.instanceId = coin.instanceId;
            row.detail = MetaSweepJson(coin); p.MetaSweepWriteEvent(row);
        }
        catch (Exception e) { if (p.metaErrors.Count < 16) p.metaErrors.Add("replica: " + MetaSweepClean(e.ToString())); }
    }
    public static void MetaSweepNativeMetaPrefix(CurrencyPickup __0, PlayerController __1)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.metaDropArmed || __0 == null) return;
        try
        {
            MetaSweepEvent row = new MetaSweepEvent(); row.kind = "on-native-meta-pickup";
            row.id = p.MetaSweepId(__0); row.instanceId = __0.GetInstanceID(); row.pickupId = __0.PickupObjectId;
            row.playerPrimary = __1 != null && __1 == GameManager.Instance.PrimaryPlayer;
            p.MetaSweepWriteEvent(row);
        }
        catch (Exception e) { if (p.metaErrors.Count < 16) p.metaErrors.Add("native meta: " + e.Message); }
    }
    public static void MetaSweepLootPrefix(AIActor __instance, ref int __0)
    {
        RealPlayProbe p = instance;
        if (p == null || !ReferenceEquals(__instance, p.metaSweepActor)) return;
        p.metaOldBossBar = __instance.healthHaver.bossHealthBar;
        p.metaLootScope = true;
        __instance.healthHaver.bossHealthBar = HealthHaver.BossBarType.SubbossBar;
        __0 = MetaSweepCount - 1;
    }
    public static void MetaSweepLootFinalizer(AIActor __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.metaLootScope || !ReferenceEquals(__instance, p.metaSweepActor)) return;
        if (__instance.healthHaver != null) __instance.healthHaver.bossHealthBar = p.metaOldBossBar;
        p.metaLootScope = false;
    }
    public static void MetaSweepSpawnPrefix(Vector2 __0, ref int __1, bool __2)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.metaLootScope || !__2) return;
        __1 = MetaSweepCount; // 仅数量控制；方向、位置、原生 prefab/Trigger/生产拾取保持不变。
        p.metaDropPosition = __0;
        MetaSweepEvent row = new MetaSweepEvent(); row.kind = "native-meta-drop";
        row.amount = __1; row.pickupId = 297; row.x = __0.x; row.y = __0.y;
        row.detail = Environment.StackTrace; p.MetaSweepWriteEvent(row);
    }
    private void MetaSweepPatch(Type type, string method, string prefix, string postfix, string finalizer)
    {
        MethodInfo target = AccessTools.Method(type, method);
        if (target == null) throw new MissingMethodException(type.FullName, method);
        HarmonyMethod pre = prefix == null ? null : new HarmonyMethod(AccessTools.Method(typeof(RealPlayProbe), prefix));
        HarmonyMethod post = postfix == null ? null : new HarmonyMethod(AccessTools.Method(typeof(RealPlayProbe), postfix));
        HarmonyMethod fin = finalizer == null ? null : new HarmonyMethod(AccessTools.Method(typeof(RealPlayProbe), finalizer));
        if (pre != null) pre.priority = Priority.First;
        if (post != null) post.priority = Priority.Last;
        metaSweepHarmony.Patch(target, prefix: pre, postfix: post, finalizer: fin);
    }
    private void MetaSweepInstall()
    {
        metaStarted = Time.realtimeSinceStartup;
        metaSweepEvents = new StreamWriter(Path.Combine(output, "meta-coin-events.jsonl"), false, Encoding.UTF8);
        metaSweepSamples = new StreamWriter(Path.Combine(output, "meta-coin-frames.jsonl"), false, Encoding.UTF8);
        metaTraceField = AccessTools.Field(typeof(EtgMultiplayerPlugin), "groundLootTracePath");
        if (metaTraceField == null || !metaTraceField.IsStatic || metaTraceField.FieldType != typeof(string))
            throw new MissingFieldException("public static groundLootTracePath unavailable");
        metaOldTrace = (string)metaTraceField.GetValue(null);
        metaOwnedTrace = Path.Combine(output, "meta-coin-product-trace.log");
        metaTraceField.SetValue(null, metaOwnedTrace); // A/B 各自 output，掉落前设置，不再混写。
        metaSweepHarmony = new Harmony(MetaSweepOwner);
        MetaSweepPatch(typeof(CurrencyPickup), "Pickup", "MetaSweepPickupPrefix", "MetaSweepPickupPostfix", null);
        MetaSweepPatch(typeof(EtgMultiplayerPlugin), "BuildCoinSpawn", null, "MetaSweepBuildPostfix", null);
        MetaSweepPatch(typeof(EtgMultiplayerPlugin), "BroadcastWorldPacket", "MetaSweepSendPrefix", null, null);
        MetaSweepPatch(typeof(EtgMultiplayerPlugin), "SendWorldPacket", "MetaSweepSendPrefix", null, null);
        MetaSweepPatch(typeof(EtgMultiplayerPlugin), "HandleCoinSpawn", "MetaSweepReceivePrefix", null, null);
        if (meta382LateBaseline && role == "B")
            MetaSweepPatch(typeof(EtgMultiplayerPlugin), "HandleCoinSpawn", "Meta382DropResendPrefix", null, null);
        MetaSweepPatch(typeof(EtgMultiplayerPlugin), "CreateCoinReplica", null, "MetaSweepReplicaPostfix", null);
        MetaSweepPatch(typeof(EtgMultiplayerPlugin), "OnNativeMetaPickup", "MetaSweepNativeMetaPrefix", null, null);
        MetaSweepPatch(typeof(AIActor), "HandleLootPinata", "MetaSweepLootPrefix", null, "MetaSweepLootFinalizer");
        MethodInfo spawn = AccessTools.Method(typeof(LootEngine), "SpawnCurrency", new Type[] {
            typeof(Vector2), typeof(int), typeof(bool), typeof(Vector2?), typeof(float?), typeof(float), typeof(float) });
        if (spawn == null) throw new MissingMethodException("native SpawnCurrency seven-argument overload");
        metaSweepHarmony.Patch(spawn, prefix: new HarmonyMethod(typeof(RealPlayProbe), "MetaSweepSpawnPrefix"));
    }
    private void MetaSweepAssert(bool ok, string message) { if (!ok) metaFailures.Add(message); }
    private string MetaSweepShared(string leaf) { return Path.Combine(root, "meta355-" + leaf); }
    private void MetaSweepWriteShared(string leaf, object value)
    {
        string path = MetaSweepShared(leaf);
        File.WriteAllText(path + ".tmp", MetaSweepJson(value)); File.Move(path + ".tmp", path);
    }
    private void MetaSweepPark(MetaSweepPlan plan)
    {
        Vector2 drop = new Vector2(plan.dropX, plan.dropY), park = new Vector2(plan.parkX, plan.parkY);
        GameManager gm = GameManager.Instance;
        foreach (PlayerController player in gm.AllPlayers)
        {
            if (player == null) continue;
            // `WarpToPoint` 直接写 `transform.position`，而玩家碰撞中心相对 transform 有偏移
            // （实测夹具里 X +0.75 / Y +0.625）。按格子中心传送会让碰撞体骑在格子边界上，
            // 之后速度非零但 27 秒零位移——那是夹具把角色卡进几何，不是产品问题。
            Vector3 origin = player.transform.position;
            Vector2 center = player.CenterPosition;
            Vector2 past = (Vector2)origin;
            player.WarpToPoint(park + (past - center), false, true);
            if (player.specRigidbody != null) player.specRigidbody.Reinitialize();
        }
        foreach (PlayerController player in gm.AllPlayers)
        {
            if (player == null) continue;
            Check(player.CurrentRoom != null && player.CurrentRoom == drop.GetAbsoluteRoom(), "meta355 all local players share the native coin room");
            Check(Vector2.Distance(player.CenterPosition, drop) >= 5f, "meta355 all local players start away from the drop");
        }
    }
    private IEnumerator MetaSweepCore()
    {
        Check(role == "A" || role == "B", "meta355 requires roles A/B");
        yield return Wait("meta355 session", delegate { return PickupSweepField<bool>("sessionStarted", false); }, 60f);
        GameManager gm = GameManager.Instance;
        Check(gm != null && gm.PrimaryPlayer != null && gm.PrimaryPlayer.CurrentRoom != null, "meta355 native player and room");
        PlayerController player = gm.PrimaryPlayer;
        if (role == "A")
        {
            RoomHandler room = player.CurrentRoom;
            List<AIActor> actors = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (actors != null) foreach (AIActor actor in actors)
                if (actor != null) { actor.CanDropCurrency = false; actor.AssignedCurrencyToDrop = 0; actor.AdditionalSingleCoinDropChance = 0f; actor.CanDropItems = false; }
            yield return PickupSweepClearRoom(room);
            yield return new WaitForSecondsRealtime(2f);
            Vector2 center = room.area.basePosition.ToVector2() + room.area.dimensions.ToVector2() * 0.5f;
            IntVector2? dropCell = room.GetNearestAvailableCell(center, IntVector2.One * 2, CellTypes.FLOOR);
            Check(dropCell.HasValue, "meta355 native drop cell");
            AIActor prefab = EnemyDatabase.GetOrLoadByGuid(PickupSweepEnemyGuid);
            Check(prefab != null, "meta355 real BulletMan prefab");
            metaSweepActor = AIActor.Spawn(prefab, dropCell.Value, room, false, AIActor.AwakenAnimationType.Default, false);
            Check(metaSweepActor != null && metaSweepActor.healthHaver != null, "meta355 marked actor spawned");
            if (metaSweepActor.behaviorSpeculator != null) metaSweepActor.behaviorSpeculator.enabled = false;
            metaSweepActor.CanDropCurrency = false; metaSweepActor.AssignedCurrencyToDrop = 0;
            metaSweepActor.AdditionalSingleCoinDropChance = 0f; metaSweepActor.CanDropItems = false;
            metaSweepActor.SetsFlagOnDeath = false; metaSweepActor.SetsCharacterSpecificFlagOnDeath = false;
            metaSweepActor.healthHaver.SetHealthMaximum(60f); metaSweepActor.healthHaver.ForceSetCurrentHealth(60f);
            metaDropPosition = metaSweepActor.specRigidbody != null ? metaSweepActor.specRigidbody.UnitCenter : (Vector2)metaSweepActor.transform.position;
            // 停车点必须是本房间内、与掉落点直线寻路可达的位置；只按距离选会落在中央平台或雕像
            // 后方（实测客机速度 -7 却 27 秒零位移），那种位置不能证明"走过去拾取"。
            Vector2 best = Vector2.zero; float bestDistance = 0f;
            Pathfinding.Pathfinder pathfinder = Pathfinding.Pathfinder.Instance;
            Check(pathfinder != null, "meta355 native pathfinder available");
            for (int x = room.area.basePosition.x; pathfinder != null && x < room.area.basePosition.x + room.area.dimensions.x; x++)
                for (int y = room.area.basePosition.y; y < room.area.basePosition.y + room.area.dimensions.y; y++)
                {
                    IntVector2 cell = new IntVector2(x, y);
                    if (!pathfinder.IsPassable(cell, IntVector2.One, CellTypes.FLOOR)) continue;
                    Vector2 point = cell.ToCenterVector2();
                    if (point.GetAbsoluteRoom() != room) continue;
                    float distance = Vector2.Distance(metaDropPosition, point);
                    if (distance < 5f || distance <= bestDistance) continue;
                    Pathfinding.Path path;
                    if (!pathfinder.GetPath(metaDropPosition.ToIntVector2(VectorConversions.Floor),
                        cell, out path, IntVector2.One, CellTypes.FLOOR)) continue;
                    best = point; bestDistance = distance;
                }
            Check(bestDistance >= 5f, "meta355 room has a safe remote parking cell");
            metaSweepPlan = new MetaSweepPlan(); metaSweepPlan.room = room.GetRoomName();
            metaSweepPlan.dropX = metaDropPosition.x; metaSweepPlan.dropY = metaDropPosition.y;
            metaSweepPlan.parkX = best.x; metaSweepPlan.parkY = best.y;
            MetaSweepWriteShared("setup.json", metaSweepPlan);
        }
        yield return Wait("meta355 setup", delegate { return File.Exists(MetaSweepShared("setup.json")); }, 45f);
        metaSweepPlan = MetaSweepFromJson<MetaSweepPlan>(MetaSweepShared("setup.json"));
        Check(metaSweepPlan != null && metaSweepPlan.caseId == "meta-coin-sweep-2p", "meta355 setup identity");
        metaDropPosition = new Vector2(metaSweepPlan.dropX, metaSweepPlan.dropY);
        MetaSweepPark(metaSweepPlan);
        yield return Barrier("meta355-parked");
        yield return new WaitForSecondsRealtime(1f);
        metaBaselineObserved = MetaSweepBalance(out metaStartBalance);
        metaWalletStart = player.carriedConsumables.Currency; metaCounterStartObserved = MetaSweepCounters(false);
        IDictionary old = PickupSweepCoins();
        Check(old != null, "meta355 worldCoins input observed");
        foreach (DictionaryEntry entry in old) metaOldIds.Add((uint)entry.Key);
        metaPhase = "drop"; metaDropArmed = true;
        yield return Barrier("meta355-armed");
        if (role == "A")
        {
            metaSweepActor.healthHaver.ApplyDamage(9999f, Vector2.zero, "meta355-controlled-native-death", CoreDamageTypes.None, DamageCategory.Normal, true);
            // 不要求 B 先看到实体：立即每帧记录，才能区分没生成和一闪后原生自动拾取。
            float deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline && MetaSweepReadCoins().Length < MetaSweepCount) yield return null;
            metaSweepPlan.dropX = metaDropPosition.x; metaSweepPlan.dropY = metaDropPosition.y;
            metaSweepPlan.targets = MetaSweepReadCoins();
            MetaSweepWriteShared("targets.json", metaSweepPlan);
        }
        yield return Wait("meta355 targets", delegate { return File.Exists(MetaSweepShared("targets.json")); }, 15f);
        metaSweepPlan = MetaSweepFromJson<MetaSweepPlan>(MetaSweepShared("targets.json"));
        Check(metaSweepPlan != null && metaSweepPlan.targets != null, "meta355 target manifest observed");
        metaDropPosition = new Vector2(metaSweepPlan.dropX, metaSweepPlan.dropY);
        if (meta382LateBaseline)
        {
            // 主机重播只在入世后 CoinSpawnResendWindowSeconds（20s）内进行；等窗口确实关闭再装基线。
            metaPhase = "late-baseline";
            float windowEnd = Time.realtimeSinceStartup + 23f;
            while (Time.realtimeSinceStartup < windowEnd) yield return null;
            if (role == "B")
            {
                MetaSweepAssert(MetaSweepLong("liveBaselineInstalls", out meta382InstallsBefore), "meta382 liveBaselineInstalls unreadable");
                MethodInfo request = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RequestIncomeBaseline");
                MetaSweepAssert(request != null && mod != null, "meta382 RequestIncomeBaseline unavailable");
                if (request != null && mod != null) request.Invoke(mod, new object[] { "meta382-late-baseline" });
                float installEnd = Time.realtimeSinceStartup + 15f;
                while (Time.realtimeSinceStartup < installEnd)
                {
                    long installs;
                    if (MetaSweepLong("liveBaselineInstalls", out installs) && installs > meta382InstallsBefore)
                    { meta382InstallsAfter = installs; break; }
                    yield return null;
                }
                meta382BaselineInstalled = meta382InstallsAfter > meta382InstallsBefore;
                MetaSweepAssert(meta382BaselineInstalled, "meta382 late baseline was not installed within 15s");
                MetaSweepAssert(meta382DroppedResends > 0, "meta382 dropped no 0x40 resend; replicas could have followed without the baseline");
                MetaSweepEvent late = new MetaSweepEvent(); late.kind = "meta382-late-baseline";
                late.detail = "dropped=" + meta382DroppedResends + " installs=" + meta382InstallsBefore + "->" + meta382InstallsAfter;
                MetaSweepWriteEvent(late);
                // 跟位要等本地副本落地（Static），基线装完后再给 2s。
                float settle = Time.realtimeSinceStartup + 2f;
                while (Time.realtimeSinceStartup < settle) yield return null;
            }
            yield return Barrier("meta382-late-baseline");
        }
        metaPhase = "visible";
        float visibleEnd = Time.realtimeSinceStartup + 4f;
        while (Time.realtimeSinceStartup < visibleEnd) yield return null;
        metaStableCoins = MetaSweepReadCoins();
        MetaSweepAssert(metaStableCoins.Length == MetaSweepCount, "visible target count is not N=3");
        foreach (MetaSweepPlayer body in MetaSweepPlayers())
            MetaSweepAssert(body.inRoom && body.distance >= 3f, "a local body left the coin room or stood near the heap before walk");
        foreach (MetaSweepCoin coin in metaStableCoins)
            MetaSweepAssert(coin.pickupObserved && coin.amountObserved && coin.amount == 1 && coin.nativeAmount == 1
                && coin.currencyEnabled && coin.currencyActive && !coin.preventPickup && coin.holoObserved
                && coin.holoEnabled && coin.holoActive && coin.automatic && !coin.notAHologram
                && coin.sprite.observed && coin.sprite.rendererObserved && coin.sprite.rendererEnabled
                && coin.target.observed && coin.target.rendererObserved && coin.target.rendererEnabled
                && coin.target.active && coin.target.shader == "Brave/Internal/HologramShader" && coin.debrisObserved && coin.debrisStatic,
                "target not natively visible/grounded: " + coin.id);
        CaptureProbeScreenshot(Path.Combine(output, "meta-coin-visible.png"));
        float photoEnd = Time.realtimeSinceStartup + 3f;
        while (Time.realtimeSinceStartup < photoEnd && !File.Exists(Path.Combine(output, "meta-coin-visible.png"))) yield return null;
        MetaSweepAssert(File.Exists(Path.Combine(output, "meta-coin-visible.png")), "Unity visible screenshot missing");
        yield return Barrier("meta355-visible");
        metaPhase = "walk";
        if (role == "B")
        {
            // 逐个主机 ID，目标用当前本端原生 sprite 中心；不移动币、改部件、直接 Pickup 或清输入锁。
            bool canWalk = player.AcceptingAnyInput && !player.IsInputOverridden;
            MetaSweepAssert(canWalk, "native collector input is not ready; forced walking was not started");
            if (canWalk) for (int leg = 0; leg < metaSweepPlan.targets.Length; leg++)
            {
                MetaSweepCoin target = metaSweepPlan.targets[leg];
                // 只在**上没有强制移动**时补发：`HandleForcedMove` 用共享的 usingForcedInput，
                // 两个协程重叠会互相把对方停掉（PlayerController.cs:7945-8007）。补发是为了
                // 覆盖"上一条到点后只走完一段路"的情况，不是每帧叠加。
                float walkEnd = Time.realtimeSinceStartup + 20f;
                while (Time.realtimeSinceStartup < walkEnd)
                {
                    CurrencyPickup current;
                    if (!metaSeenEntities.TryGetValue(target.id, out current) || current == null) break;
                    Vector2 live = current.sprite == null ? (Vector2)current.transform.position : current.sprite.WorldCenter;
                    if (Vector2.Distance(player.CenterPosition, live) <= 0.6f) break;
                    if (!player.usingForcedInput) player.ForceMoveToPoint(live, 0f, 1.2f);
                    yield return null;
                }
            }
        }
        // 主机不提前结束采样；与 B 完成屏障同时采集 host 实体撤除。
        yield return Barrier("meta355-walked");
        metaPhase = "settle";
        float settleEnd = Time.realtimeSinceStartup + 4f;
        while (Time.realtimeSinceStartup < settleEnd) yield return null;
        metaFinished = true;
    }

    private void MetaSweepTeardown()
    {
        // 恢复前缀造成的短栈状态也覆盖异常；只卸载自己的 owner，不动产品 Harmony。
        if (metaLootScope && metaSweepActor != null && metaSweepActor.healthHaver != null)
            metaSweepActor.healthHaver.bossHealthBar = metaOldBossBar;
        metaLootScope = false;
        if (metaSweepHarmony != null) { metaSweepHarmony.UnpatchSelf(); metaSweepHarmony = null; }
        if (metaTraceField != null && metaOwnedTrace != null)
        {
            if ((string)metaTraceField.GetValue(null) == metaOwnedTrace) metaTraceField.SetValue(null, metaOldTrace);
            else metaErrors.Add("trace owner changed; did not overwrite another owner's setting");
        }
    }
    private void MetaSweepWriteResult()
    {
        MetaSweepResult result = new MetaSweepResult(); result.role = role;
        result.completed = metaFinished; result.samples = metaSampleCount; result.events = metaEventCount;
        result.baselineObserved = metaBaselineObserved; result.endObserved = metaEndObserved;
        result.counterStartObserved = metaCounterStartObserved; result.counterEndObserved = metaCounterEndObserved;
        result.metaStart = metaStartBalance; result.metaEnd = metaEndBalance;
        result.walletStart = metaWalletStart; result.walletEnd = metaWalletEnd;
        result.registeredStart = metaRegisteredStart; result.registeredEnd = metaRegisteredEnd;
        result.replicasStart = metaReplicasStart; result.replicasEnd = metaReplicasEnd;
        result.claimsStart = metaClaimsStart; result.claimsEnd = metaClaimsEnd;
        result.servedStart = metaServedStart; result.servedEnd = metaServedEnd;
        result.nativeStart = metaNativeStart; result.nativeEnd = metaNativeEnd;
        result.plan = metaSweepPlan; result.visibleCoins = metaStableCoins;
        result.tracePath = metaOwnedTrace; result.screenshot = Path.Combine(output, "meta-coin-visible.png");
        result.lateBaseline = meta382LateBaseline; result.lateBaselineInstalled = meta382BaselineInstalled;
        result.droppedResends = meta382DroppedResends;
        result.lateBaselineInstallsBefore = meta382InstallsBefore; result.lateBaselineInstallsAfter = meta382InstallsAfter;
        result.traceRestored = metaTraceField != null && metaOwnedTrace != null && (string)metaTraceField.GetValue(null) == metaOldTrace;
        List<uint> observed = new List<uint>(), worldAlive = new List<uint>(), entityAlive = new List<uint>();
        IDictionary coins = PickupSweepCoins();
        if (coins == null) metaFailures.Add("final worldCoins missing (not zero survivors)");
        if (metaSweepPlan != null && metaSweepPlan.targets != null)
            foreach (MetaSweepCoin target in metaSweepPlan.targets)
            {
                CurrencyPickup pickup;
                if (metaSeenEntities.TryGetValue(target.id, out pickup))
                { observed.Add(target.id); if (pickup != null) entityAlive.Add(target.id); }
                if (coins != null && coins.Contains(target.id)) worldAlive.Add(target.id);
            }
        result.observedEntityIds = observed.ToArray(); result.survivingWorldIds = worldAlive.ToArray(); result.survivingEntityIds = entityAlive.ToArray();
        MetaSweepAssert(metaFinished, "scenario did not finish");
        MetaSweepAssert(metaBaselineObserved && metaEndObserved, "native META_CURRENCY start/end missing");
        MetaSweepAssert(metaCounterStartObserved && metaCounterEndObserved, "product counter start/end missing");
        MetaSweepAssert(metaWalletEnd == metaWalletStart, "ordinary wallet changed");
        MetaSweepAssert(metaEndBalance - metaStartBalance == (role == "B" ? MetaSweepCount : 0), "native META_CURRENCY delta differs from collector-only N");
        MetaSweepAssert(observed.Count == MetaSweepCount && worldAlive.Count == 0 && entityAlive.Count == 0, "target observation or corresponding entity removal incomplete");
        MetaSweepAssert(result.traceRestored, "trace setting not restored");
        result.failures = metaFailures.ToArray(); result.errors = metaErrors.ToArray();
        // 这里只给本端事实；跨端同位置/同形态/碰撞原生拾取由独立 analyzer 判断，不能用 trace 计数当 PASS。
        result.verdict = metaFailures.Count == 0 && metaErrors.Count == 0 ? "recorded-observation" : "FAIL";
        result.boundary = "controlled marked BulletMan native reward; not a natural boss kill, not audio, not persisted-save durability acceptance";
        File.WriteAllText(Path.Combine(output, "meta-coin-result.json"), MetaSweepJson(result));
        File.WriteAllText(Path.Combine(output, "meta-coin-result.tsv"),
            "case\trole\tverdict\tcompleted\tmetaStart\tmetaEnd\twalletStart\twalletEnd\tobserved\tworldAlive\tentityAlive\n"
            + "meta-coin-sweep-2p\t" + role + "\t" + result.verdict + "\t" + metaFinished + "\t"
            + metaStartBalance.ToString("R", CultureInfo.InvariantCulture) + "\t" + metaEndBalance.ToString("R", CultureInfo.InvariantCulture)
            + "\t" + metaWalletStart + "\t" + metaWalletEnd + "\t" + observed.Count + "\t" + worldAlive.Count + "\t" + entityAlive.Count + "\n");
    }
    private IEnumerator MetaCoinSweepChecks()
    {
        // 共用 Start 的旧 trampoline 在子迭代器异常时不 Dispose 父迭代器；本用例自己展开，
        // 捕获所有子失败并逐层 Dispose，因此 finally/观测输出先完成，再向外 Check/throw。
        Stack<IEnumerator> stack = new Stack<IEnumerator>();
        Exception failure = null;
        try
        {
            try { MetaSweepInstall(); stack.Push(MetaSweepCore()); }
            catch (Exception e) { failure = e; }
            while (failure == null && stack.Count > 0)
            {
                object next = null; bool nested = false;
                try
                {
                    IEnumerator top = stack.Peek();
                    if (!top.MoveNext()) { stack.Pop(); IDisposable done = top as IDisposable; if (done != null) done.Dispose(); continue; }
                    next = top.Current; IEnumerator child = next as IEnumerator;
                    if (child != null) { stack.Push(child); nested = true; }
                    MetaSweepSample();
                }
                catch (Exception e) { failure = e; }
                if (failure == null && !nested) yield return next;
            }
        }
        finally
        {
            while (stack.Count > 0) { IDisposable disposable = stack.Pop() as IDisposable; if (disposable != null) { try { disposable.Dispose(); } catch (Exception e) { metaErrors.Add("dispose: " + e.Message); } } }
            if (failure != null) metaFailures.Add(failure.ToString());
            try
            {
                metaEndObserved = MetaSweepBalance(out metaEndBalance); metaCounterEndObserved = MetaSweepCounters(true);
                GameManager gm = GameManager.Instance;
                if (gm != null && gm.PrimaryPlayer != null) metaWalletEnd = gm.PrimaryPlayer.carriedConsumables.Currency;
                else metaFailures.Add("final native player missing");
            }
            catch (Exception e) { metaErrors.Add("end: " + e.Message); }
            try { MetaSweepTeardown(); } catch (Exception e) { metaErrors.Add("teardown: " + e.Message); }
            if (metaSweepSamples != null) { metaSweepSamples.Flush(); metaSweepSamples.Close(); metaSweepSamples = null; }
            if (metaSweepEvents != null) { metaSweepEvents.Flush(); metaSweepEvents.Close(); metaSweepEvents = null; }
            MetaSweepWriteResult();
        }
        Check(metaFailures.Count == 0 && metaErrors.Count == 0, "meta355 diagnostic failed; see independent role JSON/TSV and raw frames/events");
        Log("META355 recorded-observation role=" + role + "; independent analyzer required");
    }
}


// #355 evidence only: DTO JSON independent of Unity JsonUtility and product state.
// Arrays and nested objects are emitted even when empty.
internal static class MetaSweepDtoJson
{
    internal static string Write(object value)
    {
        StringBuilder text = new StringBuilder(512); WriteValue(text, value); return text.ToString();
    }
    private static void WriteValue(StringBuilder text, object value)
    {
        if (value == null) { text.Append("null"); return; }
        if (value is string) { Quote(text, (string)value); return; }
        if (value is bool) { text.Append((bool)value ? "true" : "false"); return; }
        if (value is int || value is uint || value is long || value is byte || value is float || value is double)
        {
            text.Append(Convert.ToString(value, CultureInfo.InvariantCulture)); return;
        }
        Array array = value as Array;
        if (array != null)
        {
            text.Append('[');
            for (int i = 0; i < array.Length; i++) { if (i != 0) text.Append(','); WriteValue(text, array.GetValue(i)); }
            text.Append(']'); return;
        }
        text.Append('{'); bool first = true;
        foreach (FieldInfo field in value.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public))
        {
            if (field.IsStatic) continue;
            if (!first) text.Append(','); first = false;
            Quote(text, field.Name); text.Append(':'); WriteValue(text, field.GetValue(value));
        }
        text.Append('}');
    }
    private static void Quote(StringBuilder text, string value)
    {
        text.Append('"');
        foreach (char c in value)
        {
            if (c == '"' || c == '\\') text.Append('\\').Append(c);
            else if (c == '\r') text.Append("\\r");
            else if (c == '\n') text.Append("\\n");
            else if (c == '\t') text.Append("\\t");
            else if (c < ' ') text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            else text.Append(c);
        }
        text.Append('"');
    }
}
