using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private bool reconnectHoldReceipts, reconnectLostConfirmation;
    private int reconnectLostDropReceipts, reconnectLostGrantReceipts;
    private int reconnectGroundId;
    private int reconnectNativeFloorEvents;
    private int reconnectFloorEventBlanks;
    private int reconnectFloorEventGuns;
    private int reconnectFloorEventAmmo;
    private int reconnectFloorEventsWithEquipment;
    private bool reconnectBlackout;
    private int reconnectBlockedIncoming, reconnectBlockedOutgoing;
    private bool reconnectHoldUnacceptedDrop;
    private int reconnectUnacceptedRequests;

    private bool ReconnectDowned
    {
        get { return Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") == "reconnect"
            && Argument(Environment.GetCommandLineArgs(), "-etgm-reconnect-mode") == "downed"; }
    }

    private bool ReconnectOutage
    {
        get
        {
            string mode = Argument(Environment.GetCommandLineArgs(), "-etgm-reconnect-mode");
            return mode != null && mode.StartsWith("outage");
        }
    }

    private bool ReconnectChangesFloor
    {
        get
        {
            string mode = Argument(Environment.GetCommandLineArgs(), "-etgm-reconnect-mode");
            return mode == "next-floor" || mode == "outage-next-floor" || mode == "wrong-character-next-floor";
        }
    }

    private int ReconnectDestination
    {
        get { return ReconnectChangesFloor ? 2 : 1; }
    }

    private bool RejoiningTest
    {
        get { return Array.IndexOf(Environment.GetCommandLineArgs(), "-etgm-four-rejoining") >= 0; }
    }

    // R12（计划 14.3.2）：这一档把"另一个人来坐这张椅子"做成真实场景——C 被中断之后，
    // 重启的进程用**全新的 participantId** 走普通加入（不是走原生菜单里的重连），于是它
    // 面对的是"座位被原来那个人留着"这件事。判据：权威端拒绝（会话满）、座位还是原来那个
    // 参与者的、这一局里没有第二个身份出现在任何一条统计记录上。
    private bool ReconnectFreshIdentity
    {
        get { return Argument(Environment.GetCommandLineArgs(), "-etgm-reconnect-mode") == "fresh-id"; }
    }

    private Guid reconnectIdentityBefore, reconnectFreshIdentity;
    private double reconnectDealtBefore, reconnectTakenBefore;
    private int reconnectKillsBefore, reconnectDeathsBefore;
    // V-5①：中断前的钱包读数（与统计同样的理由：重启的进程没有这段内存）。
    private int reconnectCurrencyBefore = -1, reconnectKeysBefore = -1;

    // 被中断的那个 C 是"换了个身份回来的新参与者"（重启时带着这个旗标）：它走的是**普通加入**
    // 路径，而不是原生菜单里的重连。它自己那一侧的判据是"被拒绝"这件事。
    private bool ReconnectFreshJoiner
    {
        get { return Array.IndexOf(Environment.GetCommandLineArgs(), "-etgm-four-fresh-join") >= 0; }
    }

    // ---- P5-29（重连 → 大厅重选角色 → 重新加载）的实机复现 -------------------------------
    // 缺陷的第二条线（F.115/F.118 (B)）：`SelectRecoveredCharacter()` 的旧写法只在
    // "`Foyer.Instance.CurrentSelectedCharacterFlag == null`" 时才自动选回断线前的角色 —— 玩家
    // 在大厅里**先高亮/先选了一个别的角色**之后，自动选角就被跳过，进关时角色与存档不符 ⇒
    // 整包中止（旧代码是"先毁后立"，装备因此全空且只留在日志里）。
    //
    // 这一档把那个输入**确定性地**造出来：主菜单与选人界面共用同一个 `Foyer` 实例
    // （`MainMenuFoyerController.NewGameInternal()` 只把 `Foyer.DoMainMenu` 置假，**不重载场景**），
    // 所以在点"重连"之前把 `CurrentSelectedCharacterFlag` 指向**另一面可选的旗标**，它就会一直
    // 留到自动选角那一刻（原生选人协程要 0.25s 后才第一次写这个字段）。判据是"被纠正回断线前
    // 角色 + 库存逐字节复原"，而不是"没有崩"。
    private bool ReconnectWrongCharacter
    {
        get
        {
            string mode = Argument(Environment.GetCommandLineArgs(), "-etgm-reconnect-mode");
            return mode == "wrong-character" || mode == "wrong-character-next-floor";
        }
    }

    private string reconnectSavedPath = "";
    private string reconnectWrongPath = "";
    private int reconnectSavedIdentity = -1, reconnectWrongIdentity = -1;
    private int reconnectWrongWindowFrames, reconnectWrongHoldFrames, reconnectWrongSelectFrames;
    private int reconnectWrongSelectedWhileHeld;

    private void InstallReconnectTestHooks()
    {
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") != "reconnect") return;
        Harmony harmony = new Harmony("com.local.etg.multiplayer.fourtest.reconnect");
        InstallLobbyBeginReconnectHooks(harmony);
        InstallLobbyReturnHooks(harmony);
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("SendTo", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropReconnectGrantReceipt")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropReconnectDropReceipt")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("HandleRecoveryHandshake", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropReconnectConfirmation")));
        harmony.Patch(typeof(PlayerController).GetMethod("BraveOnLevelWasLoaded"),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveReconnectFloorEvent")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("HandlePacket", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("BlockReconnectIncoming")));
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("RescueActionHeld", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("InjectedRescueAction")));
        // P5-29 复现计划②：只在 `ApplyRecoveryInventory` 前后**只读**打点，回答"应用时刻落在原生
        // 加载/生成的哪一侧"。`RecoveryInventory` 是产品里的 private 嵌套类型，夹具无法命名，
        // 因此第二个参数按**名字**注入为 `object`（Harmony 的名称匹配）。
        // 三条调用点（`Reconnect:334` 预加载、`RecoveryJournal:240` 世界就绪后、`HostContinuation:292`
        // 主机检查点）都由这一个补丁覆盖；`prepared/applied` 两个产品字段用来区分是哪一条路径进的。
        harmony.Patch(typeof(EtgMultiplayerPlugin).GetMethod("ApplyRecoveryInventory", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveRecoveryApplyPrefix")),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveRecoveryApplyPostfix")));
    }

    private static void ObserveRecoveryApply(FourPlayerScenario test, string phase, PlayerController player)
    {
        if (test == null) return;
        test.Log("RECOVERY-APPLY phase=" + phase + " loading=" + GameManager.Instance.IsLoadingLevel
            + " generating=" + Dungeon.IsGenerating + " floor="
            + (test.role == "A" ? test.Field<int>("hostFloorCounter") : test.Field<int>("myFloor"))
            + " prepared=" + test.Field<bool>("clientRecoveryInventoryPrepared")
            + " applied=" + test.Field<bool>("clientRecoveryApplied")
            + " guns=" + (player == null || player.inventory == null
                ? -1 : player.inventory.AllGuns.Count));
    }

    public static void ObserveRecoveryApplyPrefix(PlayerController player, object inventory)
    {
        FourPlayerScenario test = activeScenario;
        if (test != null)
            test.Log("RECOVERY-APPLY phase=before loading=" + GameManager.Instance.IsLoadingLevel
                + " generating=" + Dungeon.IsGenerating + " floor="
                + (test.role == "A" ? test.Field<int>("hostFloorCounter") : test.Field<int>("myFloor"))
                + " prepared=" + test.Field<bool>("clientRecoveryInventoryPrepared")
                + " applied=" + test.Field<bool>("clientRecoveryApplied")
                + " character=" + (player == null ? "none" : ((int)player.characterIdentity).ToString(
                    CultureInfo.InvariantCulture))
                + " saved=" + (inventory == null ? "none" : Value<byte>(inventory, "character").ToString(
                    CultureInfo.InvariantCulture)));
    }

    public static void ObserveRecoveryApplyPostfix(PlayerController player, object inventory)
    {
        ObserveRecoveryApply(activeScenario, "after", player);
    }

    public static bool BlockReconnectIncoming()
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !test.reconnectBlackout) return true;
        test.reconnectBlockedIncoming++;
        return false;
    }

    public static void ObserveReconnectFloorEvent(PlayerController __instance)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !test.ReconnectChangesFloor
            || test.mod == null || !GameManager.HasInstance || GameManager.Instance.IsFoyer
            || GameManager.Instance.PrimaryPlayer != __instance
            || test.Field<int>(test.role == "A" ? "hostFloorCounter" : "myFloor") != 2) return;
        test.reconnectNativeFloorEvents++;
        test.reconnectFloorEventBlanks = __instance.Blanks;
        test.reconnectFloorEventGuns = __instance.inventory.AllGuns.Count;
        foreach (Gun gun in __instance.inventory.AllGuns)
            if (gun.PickupObjectId == 38) test.reconnectFloorEventAmmo = gun.ammo;
        if (test.reconnectFloorEventGuns == 2 && test.reconnectFloorEventAmmo == 17
            && test.reconnectFloorEventBlanks >= 2) test.reconnectFloorEventsWithEquipment++;
        test.Log("RECOVERY NATIVE FLOOR inventory=" + test.reconnectFloorEventGuns
            + " savedGunAmmo=" + test.reconnectFloorEventAmmo + " blanks=" + test.reconnectFloorEventBlanks);
    }

    // This hook sits on SendTo, so the datagram is usually a *wrapped* world
    // envelope: the recorded 12B protocol-17 header or the 36B protocol-18/19
    // one.  Reading the inner message at a fixed offset 16 matched only the old
    // layout, which is why the reconnect precondition stayed red after the
    // envelope change (see docs/r3-closeout-2026-09-14.md).  The layout is now
    // derived from the datagram itself, the same way R1PacketFacts does it.
    private static int ReconnectInnerOffset(byte[] packet)
    {
        if (packet == null || packet.Length < 6 || packet[4] != 0x0F) return -1;
        if (packet.Length >= 42 && packet[5] <= 2
            && BitConverter.ToUInt16(packet, 32) == packet.Length - 36
            && BitConverter.ToUInt16(packet, 34) == 0
            && packet[36] == 69 && packet[37] == 84 && packet[38] == 71 && packet[39] == 77)
            return 36;
        if (packet.Length >= 18 && packet[12] == 69 && packet[13] == 84
            && packet[14] == 71 && packet[15] == 77)
            return 12;
        return -1;
    }

    public static bool DropReconnectGrantReceipt(byte[] __0)
    {
        byte[] packet = __0;
        FourPlayerScenario test = activeScenario;
        if (test != null && test.reconnectBlackout)
        {
            test.reconnectBlockedOutgoing++;
            return false;
        }
        int inner = ReconnectInnerOffset(packet);
        if (test != null && test.reconnectHoldUnacceptedDrop && inner >= 0
            && inner + 44 <= packet.Length
            && packet[inner + 4] == 0x50 && BitConverter.ToUInt16(packet, inner + 40) == 38)
        {
            test.reconnectUnacceptedRequests++;
            return false;
        }
        if (test == null || test.role != "C" || !test.reconnectHoldReceipts || inner < 0
            || inner + 5 > packet.Length || packet[inner + 4] != 0x55) return true;
        test.reconnectLostGrantReceipts++;
        return false;
    }

    public static bool DropReconnectDropReceipt(byte[] data)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role != "C" || !test.reconnectHoldReceipts || data[4] != 0x56) return true;
        test.reconnectLostDropReceipts++;
        return false;
    }

    public static bool DropReconnectConfirmation(byte[] packet)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role != "C" || !test.RejoiningTest || packet[6] != 2 || test.reconnectLostConfirmation)
            return true;
        test.reconnectLostConfirmation = true;
        test.Log("TEST DROP first recovery confirmation");
        return false;
    }

    private static object ReconnectStatic(string name, params object[] arguments)
    {
        return typeof(EtgMultiplayerPlugin).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, arguments);
    }

    // ---- R12（计划 14.3.2）参与者历史：统计记录归**身份**，槽位只是显示位置 ----

    // 读数一律走产品自己的记录对象（`runStats` 里那一条），不另算一份：四端各自读自己那份。
    private void ReadReconnectSlotStats(int slot, out Guid identity, out double dealt, out int kills,
        out double taken, out bool departed)
    {
        object record = Map("runStats")[slot];
        identity = record == null ? Guid.Empty : Value<Guid>(record, "participantId");
        dealt = record == null ? -1d : Value<double>(record, "damageDealt");
        kills = record == null ? -1 : Value<int>(record, "kills");
        taken = record == null ? -1d : Value<double>(record, "damageTaken");
        departed = record != null && Value<bool>(record, "departed");
    }

    private void CaptureReconnectSlotStats()
    {
        double taken;
        bool departed;
        ReadReconnectSlotStats(2, out reconnectIdentityBefore, out reconnectDealtBefore,
            out reconnectKillsBefore, out taken, out departed);
        reconnectTakenBefore = taken;
        reconnectDeathsBefore = Value<int>(Map("runStats")[2], "deaths");
        // 中断前的这一份要落盘：被中断的那个进程重启之后**没有**这段内存，只能从自己上一个
        // 进程留下的文件里读回"我当时有多少"——不然"重启之后没被清零"这句话在它自己的
        // 进程里没法比（实测 `20260918-045334-182`：C 拿空的基准去比，三条断言全红）。
        File.WriteAllText(Path.Combine(directory, "reconnect-stats-before.txt"),
            reconnectIdentityBefore.ToString("N") + "\t"
            + reconnectDealtBefore.ToString("R", CultureInfo.InvariantCulture) + "\t"
            + reconnectKillsBefore.ToString(CultureInfo.InvariantCulture) + "\t"
            + reconnectTakenBefore.ToString("R", CultureInfo.InvariantCulture) + "\t"
            + reconnectDeathsBefore.ToString(CultureInfo.InvariantCulture)
            + "\t" + GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency.ToString(CultureInfo.InvariantCulture)
            + "\t" + GameManager.Instance.PrimaryPlayer.carriedConsumables.KeyBullets.ToString(CultureInfo.InvariantCulture)
            + "\n");
        Log("RECONNECT STATS BEFORE identity=" + reconnectIdentityBefore.ToString("N")
            + " dealt=" + reconnectDealtBefore.ToString("F2", CultureInfo.InvariantCulture)
            + " kills=" + reconnectKillsBefore
            + " taken=" + reconnectTakenBefore.ToString("F2", CultureInfo.InvariantCulture)
            + " departed=" + departed);
    }

    // 重启之后的进程把自己中断前的读数读回来（只有它自己没有那段内存）。
    private void LoadReconnectStatsBefore()
    {
        if (reconnectIdentityBefore != Guid.Empty) return;
        string path = Path.Combine(directory, "reconnect-stats-before.txt");
        if (!File.Exists(path)) return;
        string[] parts = File.ReadAllText(path).Trim().Split('\t');
        if (parts.Length < 5) return;
        try
        {
            reconnectIdentityBefore = new Guid(parts[0]);
            reconnectDealtBefore = double.Parse(parts[1], CultureInfo.InvariantCulture);
            reconnectKillsBefore = int.Parse(parts[2], CultureInfo.InvariantCulture);
            reconnectTakenBefore = double.Parse(parts[3], CultureInfo.InvariantCulture);
            reconnectDeathsBefore = int.Parse(parts[4], CultureInfo.InvariantCulture);
            if (parts.Length >= 7)
            {
                reconnectCurrencyBefore = int.Parse(parts[5], CultureInfo.InvariantCulture);
                reconnectKeysBefore = int.Parse(parts[6], CultureInfo.InvariantCulture);
            }
            Log("RECONNECT STATS RELOAD identity=" + reconnectIdentityBefore.ToString("N")
                + " dealt=" + reconnectDealtBefore.ToString("F2", CultureInfo.InvariantCulture)
                + " kills=" + reconnectKillsBefore);
        }
        catch (Exception error) { Log("RECONNECT STATS RELOAD failed: " + error.Message); }
    }

    // 参与者历史里那一份（按身份存，和此刻谁坐在槽位上无关）。
    private bool TryReadParticipantHistory(Guid identity, out double dealt)
    {
        dealt = -1d;
        IDictionary history = Map("participantHistory");
        if (history == null || identity == Guid.Empty || !history.Contains(identity)) return false;
        dealt = Value<double>(history[identity], "damageDealt");
        return true;
    }

    // 三个存活端各自的"离局保留"证据。`offline` 取中断之后、`online` 取重连之后。
    // 先按**有界**等待让对方那一份快照先到（记录内容变了才算变化，所以标记位会随下一拍过来），
    // 到了再断言——不然量的是"包还没到"，不是产品行为。
    private IEnumerator WaitForReconnectRetention(string stage, bool offline, float seconds)
    {
        yield return WaitFor("the retained record for the interrupted participant reaches " + role
            + " " + stage, delegate
            {
                Guid identity;
                double dealt, taken;
                int kills;
                bool departed;
                ReadReconnectSlotStats(2, out identity, out dealt, out kills, out taken, out departed);
                // F.37（同上一条）：`outage*` 模式里主机始终认为那个人在线（`peers=3`、`lastRx` 新鲜），
                // 于是 `departed` 不该翻、也就**没有任何记录变更会被广播**——在这里等"记录到达"必然超时。
                // 断流模式下只等"记录仍然认得出这个人"；`departed` 的期望只在非断流模式成立。
                return identity == reconnectIdentityBefore && identity != Guid.Empty
                    && (ReconnectOutage ? true : departed == offline);
            }, seconds);
        CheckReconnectRetention(stage, offline);
    }

    private void CheckReconnectRetention(string stage, bool offline)
    {
        Guid identity;
        double dealt, taken;
        int kills;
        bool departed;
        ReadReconnectSlotStats(2, out identity, out dealt, out kills, out taken, out departed);
        // 槽位解析只有权威端手上还有那一份参与者表（客户端手上只有"最后收到的那条记录"），
        // 所以"记录与该槽位的参与者解析一致"只在权威端断言；每一端都断言的是"身份没变"。
        Guid resolved = (Guid)InvokeEquipment("ParticipantForSlot", 2);
        Check(identity != Guid.Empty && identity == reconnectIdentityBefore
            && (role != "A" || identity == resolved),
            "the record still names its participant " + stage + " (identity="
            + identity.ToString("N") + " resolved=" + resolved.ToString("N")
            + " before=" + reconnectIdentityBefore.ToString("N") + ")");
        Check(identity == reconnectIdentityBefore
            && dealt >= reconnectDealtBefore - 0.01d && kills >= reconnectKillsBefore
            && taken >= reconnectTakenBefore - 0.01d
            && Value<int>(Map("runStats")[2], "deaths") >= reconnectDeathsBefore,
            "the participant's own contribution is neither reset nor doubled " + stage
            + " (dealt=" + dealt.ToString("F2", CultureInfo.InvariantCulture) + " before="
            + reconnectDealtBefore.ToString("F2", CultureInfo.InvariantCulture) + " kills=" + kills
            + " taken=" + taken.ToString("F2", CultureInfo.InvariantCulture) + ")");
        // V-5①b（F.37 定论）：`outage*` 模式模拟的是**传输断流**，不是"这个人真的没了"——
        // 主机的 peer 计时器在整个窗口里仍然认为他在线（实测 `20260920-040421-024`：A 端 diag
        // 收尾仍是 `peers=3 remotes=3 ghosts=3`，`lastRx < PeerTimeout(8s)`），于是 `departed`
        // **按设计**保持 false、也就没有任何记录变更可广播（B/D 的 `timeout: … reaches B/D` 同因）。
        // 杀进程模式（`same-floor` 等）里 peer 真的过期 ⇒ 同一断言通过。因此这条断言只在
        // **非断流**模式求值；断流模式改为断言"记录仍认得出这个人"（上面两条已覆盖）。
        Check(offline && ReconnectOutage || departed == offline,
            "the retained record is flagged departed=" + (offline ? "1" : "0") + " " + stage
            + " (departed=" + departed + (offline && ReconnectOutage ? ", peer still live during a simulated outage" : "") + ")");
        double historyDealt;
        Check(TryReadParticipantHistory(identity, out historyDealt)
            && Math.Abs(historyDealt - dealt) < 0.01d,
            "the participant history keeps the same person's totals " + stage + " (history="
            + historyDealt.ToString("F2", CultureInfo.InvariantCulture) + " live="
            + dealt.ToString("F2", CultureInfo.InvariantCulture) + ")");
        // 身份是唯一的：两条记录不会都声称是同一个人（那正是"跟着槽位走"会有的样子）。
        Guid first = Guid.Empty;
        bool unique = true;
        int records = 0;
        foreach (DictionaryEntry entry in Map("runStats"))
        {
            Guid other = Value<Guid>(entry.Value, "participantId");
            if (other == Guid.Empty) continue;
            records++;
            if (first == Guid.Empty) first = other;
            else if (other == first) unique = false;
        }
        Check(unique && first != Guid.Empty,
            "each live seat names a different participant " + stage + " (records=" + records + ")");
        long blocked = (long)CounterOrZero("statsInheritanceBlocked");
        Check(blocked == 0,
            "no seat was ever handed to a different participant " + stage
            + " (inheritanceBlocked=" + blocked + ")");
    }

    // 这一局里有没有第二个身份出现在任何一条记录上（现役表 + 历史表）。
    private int ReconnectParticipantsNamed(Guid identity)
    {
        int named = 0;
        foreach (DictionaryEntry entry in Map("runStats"))
            if (Value<Guid>(entry.Value, "participantId") == identity) named++;
        IDictionary history = Map("participantHistory");
        if (history != null && identity != Guid.Empty && history.Contains(identity)) named++;
        return named;
    }

    private byte[] ReconnectInventory()
    {
        return (byte[])ReconnectStatic("EncodeRecoveryInventory",
            ReconnectStatic("CaptureRecoveryInventory", GameManager.Instance.PrimaryPlayer));
    }

    private object ReconnectGround(int pickupId)
    {
        foreach (object entry in Map("netPickupsById").Values)
            if (Value<int>(entry, "pickupObjectId") == pickupId) return entry;
        return null;
    }

    private void SpawnReconnectGift(int pickupId, Vector2 position)
    {
        object state = ReconnectStatic("CapturePickupState", PickupObjectDatabase.GetById(pickupId));
        int id = Field<int>("nextPickupNetId");
        typeof(EtgMultiplayerPlugin).GetField("nextPickupNetId", Hidden).SetValue(mod, id + 1);
        object entry = InvokeEquipment("CreateOwnedSharedPickup", id, state, position,
            InvokeEquipment("ParticipantForSlot", 2));
        Check(entry != null, "the host creates one identity-owned native recovery fixture " + pickupId);
        if (entry != null) InvokeEquipment("PublishPickupDefinition", entry);
    }

    private IEnumerator ReceiveReconnectGift(int pickupId)
    {
        yield return WaitFor("private recovery gift " + pickupId, delegate { return ReconnectGround(pickupId) != null; }, 20f);
        if (failed) yield break;
        object entry = ReconnectGround(pickupId);
        PickupObject pickup = Value<PickupObject>(entry, "pickup");
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.WarpToPoint((Vector2)pickup.transform.position + Vector2.down, false, true);
        yield return YieldUnscaled(0.8f);
        pickup.Pickup(player);
        yield return WaitFor("native recovery inventory receives " + pickupId,
            delegate { return FindOwnedEquipment(pickupId) != null; }, 20f);
    }

    // ---- P5-29 夹具：把"玩家在大厅手动选了另一个角色"这一步做实，并逐帧记录它 ---------------------------------

    // 断线前那一局的角色：重启的进程没有内存，只能从**产品自己**写下的恢复日志里读（`availableClientJournal`
    // 是它在主菜单就绪之前从恢复文件解出来的那一份）。`pendingClientJournal` 在连上主机之前是 null。
    private int ReconnectSavedCharacter()
    {
        object journal = Field<object>("pendingClientJournal");
        if (journal == null) journal = Field<object>("availableClientJournal");
        if (journal == null) return -1;
        object inventory = Value<object>(journal, "inventory");
        return inventory == null ? -1 : (int)Value<byte>(inventory, "character");
    }

    // 大厅里"可以被选中"的旗标：与产品 `RecoveredCharacterFlag` 同一个判据（非替换外观 +
    // `CanBeSelected()` + `PrerequisitesFulfilled()`），这样夹具挑出来的那面旗标是**产品也认可**
    // 玩家能选的角色，而不是把没解锁的雕像当成"另一个角色"。
    private static List<FoyerCharacterSelectFlag> ReconnectSelectableFlags()
    {
        List<FoyerCharacterSelectFlag> flags = new List<FoyerCharacterSelectFlag>();
        foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
            if (flag != null && !flag.IsAlternateCostume && flag.CanBeSelected() && flag.PrerequisitesFulfilled())
                flags.Add(flag);
        return flags;
    }

    // `CharacterSelectController.GetCharacterPathFromIdentity` 是"身份 ⇒ prefab 路径"的单向表；
    // 这里按同一张表反查，只为把证据写成人类可读的身份号（**判同一角色用的是路径**，与产品一致）。
    private static readonly PlayableCharacters[] ReconnectCharacterIdentities = new PlayableCharacters[] {
        PlayableCharacters.Pilot, PlayableCharacters.Convict, PlayableCharacters.Robot, PlayableCharacters.Ninja,
        PlayableCharacters.Cosmonaut, PlayableCharacters.Soldier, PlayableCharacters.Guide,
        PlayableCharacters.CoopCultist, PlayableCharacters.Bullet, PlayableCharacters.Eevee,
        PlayableCharacters.Gunslinger };

    private static int ReconnectIdentityForPath(string path)
    {
        foreach (PlayableCharacters identity in ReconnectCharacterIdentities)
            if (CharacterSelectController.GetCharacterPathFromIdentity(identity) == path) return (int)identity;
        return -1;
    }

    private void InjectWrongCharacterSelection()
    {
        int saved = ReconnectSavedCharacter();
        string savedPath = saved < 0 ? null
            : CharacterSelectController.GetCharacterPathFromIdentity((PlayableCharacters)saved);
        List<FoyerCharacterSelectFlag> flags = ReconnectSelectableFlags();
        bool playerExists = GameManager.Instance.PrimaryPlayer != null;
        FoyerCharacterSelectFlag wrong = null;
        // 先挑一个**基础角色**（不是 Coop 那张"合作教徒"旗标），挑不到再退而求其次：
        // 玩家真正会去点的是雕像牌位，而不是合作模式专用的那一面。
        foreach (FoyerCharacterSelectFlag flag in flags)
            if (flag.CharacterPrefabPath != savedPath && !flag.IsCoopCharacter) { wrong = flag; break; }
        if (wrong == null)
            foreach (FoyerCharacterSelectFlag flag in flags)
                if (flag.CharacterPrefabPath != savedPath) { wrong = flag; break; }
        Check(!playerExists && Foyer.Instance != null && savedPath != null && wrong != null,
            "the rejoined client can name the interrupted character and another selectable flag"
                + " (player=" + (playerExists ? "spawned" : "none") + " saved="
                + (savedPath == null ? "unknown" : savedPath) + " selectable=" + flags.Count + ")");
        if (wrong == null) return;
        // "玩家手动先选了一个别的角色"那一步：改的是大厅**当时高亮**的那面旗标
        // （`HandleCharacterSelect` 每帧把光标所在的旗标写进这个字段，产品读的也是它）。
        Foyer.Instance.CurrentSelectedCharacterFlag = wrong;
        reconnectSavedPath = savedPath;
        reconnectWrongPath = wrong.CharacterPrefabPath;
        reconnectSavedIdentity = saved;
        reconnectWrongIdentity = ReconnectIdentityForPath(wrong.CharacterPrefabPath);
        Log("RECONNECT-WRONG injected saved=" + savedPath + "(" + saved + ") highlighted="
            + reconnectWrongPath + "(" + reconnectWrongIdentity + ") selectable=" + flags.Count
            + " player=" + (playerExists ? "spawned" : "none"));
    }

    // 逐帧看"那个被手动高亮的角色"在自动选角那一刻是不是还在：产品的纠正（`recoverySelectingCharacter`
    // 置真）必须**在有别的角色高亮的时候**发生，否则这一跑就没有真的走到 P5-29 那条线上。
    private IEnumerator ObserveWrongCharacterWindow()
    {
        float deadline = Time.realtimeSinceStartup + 75f;
        while (Time.realtimeSinceStartup < deadline)
        {
            reconnectWrongWindowFrames++;
            Foyer foyer = Foyer.Instance;
            string highlighted = foyer == null || foyer.CurrentSelectedCharacterFlag == null
                ? "none" : foyer.CurrentSelectedCharacterFlag.CharacterPrefabPath;
            bool stillWrong = highlighted == reconnectWrongPath;
            if (stillWrong) reconnectWrongHoldFrames++;
            bool selecting = Field<bool>("recoverySelectingCharacter");
            if (selecting)
            {
                reconnectWrongSelectFrames++;
                if (stillWrong) reconnectWrongSelectedWhileHeld++;
            }
            if (reconnectWrongWindowFrames <= 3 || stillWrong || selecting)
                Log("RECONNECT-WRONG frame=" + reconnectWrongWindowFrames + " mainMenu=" + Foyer.DoMainMenu
                    + " highlighted=" + highlighted + " recoverySelecting=" + selecting
                    + " recoveryRequired=" + Field<bool>("clientRecoveryRequired"));
            // 先采样再退出：产品是在**某一帧的 Update 里**完成纠正（`OnSelectedCharacter` 同步建出玩家），
            // 纠正那一帧必须被记到，否则"纠正时那面被手动高亮的旗标还在不在"就没有读数。
            if (GameManager.Instance.PrimaryPlayer != null) break;
            yield return null;
        }
        Log("RECONNECT-WRONG window frames=" + reconnectWrongWindowFrames + " heldFrames=" + reconnectWrongHoldFrames
            + " selectingFrames=" + reconnectWrongSelectFrames + " selectingWhileHeld=" + reconnectWrongSelectedWhileHeld
            + " player=" + (GameManager.Instance.PrimaryPlayer == null ? "none" : "spawned"));
    }

    // 读自己的日志只为**旁证**：日志写入句柄在**本进程内**再开一个读者不保证成功（实测 2026-09-20：
    // 行为断言全过、进程退出后同一份日志里那行确实存在，但进程内读拿不到内容 ⇒ 不能当判据）。
    // 权威的那一次检查放在 runner 侧：进程退出之后再 grep 同一份 `player-reconnected.log`。
    private string reconnectLogRead = "not attempted";

    private string ReconnectOwnLog()
    {
        string path = Argument(Environment.GetCommandLineArgs(), "-logFile");
        if (string.IsNullOrEmpty(path)) { reconnectLogRead = "no -logFile argument"; return ""; }
        try
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
            {
                reconnectLogRead = "ok";
                return reader.ReadToEnd();
            }
        }
        catch (Exception error)
        {
            reconnectLogRead = error.GetType().Name + ": " + error.Message;
            return "";
        }
    }

    private IEnumerator CheckWrongCharacterCorrection()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        int actual = player == null ? -1 : (int)player.characterIdentity;
        // 日志行是**旁证**（`recoverySelectingCharacter` 无法区分"从空选择"与"纠正别人已选的角色"：
        // 只有后者才写这行）；等待是为了不把"日志还没落盘"误判成"没有纠正"。等待用帧推进，
        // 不能在主线程上 Sleep —— 那会把这一端自己停住，主机 8 秒后就把它当成掉线。
        bool logged = false;
        for (int attempt = 0; attempt < 20 && !logged; attempt++)
        {
            logged = ReconnectOwnLog().IndexOf("Recovery: 强制回到断线前角色") >= 0;
            if (!logged) yield return YieldUnscaled(0.5f);
        }
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, "reconnect-wrong-character.txt"),
            false, Encoding.UTF8))
        {
            file.WriteLine("saved\t" + reconnectSavedPath + "\nforced\t" + reconnectWrongPath
                + "\nsavedIdentity\t" + reconnectSavedIdentity + "\nforcedIdentity\t" + reconnectWrongIdentity
                + "\nactualIdentity\t" + actual + "\nwindowFrames\t" + reconnectWrongWindowFrames
                + "\nheldFrames\t" + reconnectWrongHoldFrames + "\nselectingFrames\t" + reconnectWrongSelectFrames
                + "\nselectingWhileHeld\t" + reconnectWrongSelectedWhileHeld
                + "\ncorrectionLog\t" + (logged ? 1 : 0) + "\nlogRead\t" + reconnectLogRead + "\ncorrected\t"
                + (actual == reconnectSavedIdentity && actual >= 0 ? 1 : 0) + "\n");
        }
        Check(reconnectWrongPath.Length > 0 && reconnectWrongPath != reconnectSavedPath,
            "the fixture really highlighted a different character than the interrupted one (saved="
                + reconnectSavedPath + " highlighted=" + reconnectWrongPath + ")");
        // 判据是**行为**：纠正发生时那一面别的旗标仍然高亮（`selectingWhileHeld`）且玩家真的是断线前那个角色。
        // 日志那一行只是旁证（进程内读不可靠，权威检查在 runner 侧对退出后的日志做）。
        Check(actual == reconnectSavedIdentity && actual >= 0 && reconnectWrongSelectedWhileHeld >= 1,
            "the recovered client is back on the interrupted character after a manual different pick (saved="
                + reconnectSavedPath + "(" + reconnectSavedIdentity + ") actual=" + actual
                + " framesSelectingWhileHeld=" + reconnectWrongSelectedWhileHeld + " correction log=" + logged
                + " logRead=" + reconnectLogRead + ")");
        Check(player != null && player.inventory.AllGuns.Count > 0 && player.CurrentGun != null
            && player.passiveItems.Count > 0 && player.activeItems.Count > 0,
            "the reloaded client is not empty-handed (guns="
                + (player == null ? -1 : player.inventory.AllGuns.Count) + " passives="
                + (player == null ? -1 : player.passiveItems.Count) + " actives="
                + (player == null ? -1 : player.activeItems.Count) + " currentGun="
                + (player == null || player.CurrentGun == null ? "none"
                    : player.CurrentGun.PickupObjectId.ToString(CultureInfo.InvariantCulture)) + " health="
                + (player == null ? "none" : Number(player.healthHaver.GetCurrentHealth())) + ")");
    }

    // 四端对照：槽位 2（被中断、重连回来的那一端）的**装备编码** —— 产品自己复刻给远端的那一份
    // （vitals 记录的 `equipText` = 枪/主动/被动的 pickupId 串，按库存顺序去重）在每个端各读一份。
    // 主机侧读的是它替槽位 2 存下的那一份，客户端侧读的是它收到的那一份 ⇒ 四端逐字段可比。
    private void WriteReconnectSlot2Evidence()
    {
        string equip = "";
        IDictionary vitals = Map("playerVitals");
        if (vitals != null && vitals.Contains(2) && vitals[2] != null)
            equip = (string)Value<string>(vitals[2], "equipText");
        int character = -1;
        if (role == "C")
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if (player != null) character = (int)player.characterIdentity;
        }
        else
        {
            IDictionary remotes = Map("remotePlayers");
            if (remotes != null && remotes.Contains(2) && remotes[2] != null)
                character = Value<byte>(remotes[2], "charIdentity");
        }
        string encoded = role == "C" ? Convert.ToBase64String(ReconnectInventory()) : "";
        using (StreamWriter file = new StreamWriter(Path.Combine(directory, "reconnect-slot2.tsv"),
            false, Encoding.UTF8))
        {
            file.WriteLine("role\tequip\tcharacter\tinventory");
            file.WriteLine(role + "\t" + equip + "\t" + character + "\t" + encoded);
        }
        Log("RECONNECT-SLOT2 role=" + role + " character=" + character + " equip=" + equip
            + " inventory=" + (encoded.Length == 0 ? "-" : encoded));
    }

    // ---- R12（计划 14.3.2）参与者历史：统计归身份、离局保留、slot 换人不继承 ----
    // 这一档把"另一个人来坐这张椅子"做成真实场景：四个端打完同一场真实战斗（每一条统计记录里
    // 都有真数字），C 被中断之后换一个**全新的 participantId** 走普通加入回来。权威端的答案只能
    // 是拒绝——座位留给原来那个人（离局保留），拒绝之外不许发生任何事：统计里不能多出一个身份，
    // 原来那一份也不能变成新人的数字。
    private IEnumerator RunFreshIdentityScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        yield return RunCombatScenario();
        if (failed) yield break;
        if (role == "C")
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.healthHaver.Armor = 0f;
            player.healthHaver.IsVulnerable = true;
            player.healthHaver.ApplyDamage(0.5f, Vector2.zero, "reconnect-fixture", CoreDamageTypes.None,
                DamageCategory.Normal, true, null, true);
            yield return WaitFor("native damage reaches the authoritative run statistics",
                delegate { return Value<double>(Map("runStats")[2], "damageTaken") >= 0.5d; }, 15f);
            if (failed) yield break;
            Mark("reconnect-kill-ready");
            while (true) yield return null;
        }
        yield return WaitFor("client C publishes its durable interruption checkpoint",
            delegate { return File.Exists(Path.Combine(root, "C/reconnect-kill-ready.ok")); }, 90f);
        if (failed) yield break;
        CaptureReconnectSlotStats();
        // 这一段要有真东西可保留：这一局里 C 真的打过（不然"保住了多少"没有意义）。
        Check(reconnectIdentityBefore != Guid.Empty && reconnectDealtBefore > 0d,
            "the interrupted participant owns real damage before the interruption (identity="
            + reconnectIdentityBefore.ToString("N") + " dealt="
            + reconnectDealtBefore.ToString("F2", CultureInfo.InvariantCulture) + " kills="
            + reconnectKillsBefore + ")");
        if (failed) yield break;
        if (role == "A")
        {
            yield return WaitFor("the interrupted participant's transport expires while its seat is held",
                delegate { return !Map("remotePlayers").Contains(2); }, 25f);
            if (failed) yield break;
            Mark("reconnect-transport-expired");
            // 这个标记放行的是"用新身份重启 C"那一步；权威端自己已经量过离局保留了。
            Mark("reconnect-offline-observed");
        }
        else
        {
            yield return WaitFor("the authority observed the interruption while holding the seat",
                delegate { return File.Exists(Path.Combine(root, "A/reconnect-transport-expired.ok")); }, 90f);
            if (failed) yield break;
        }
        yield return WaitForReconnectRetention("while the participant is absent", true, 20f);
        if (failed) yield break;
        yield return WaitFor("the fresh identity's join attempt is answered", delegate
        {
            return File.Exists(Path.Combine(root, "C/fresh-id-refused.ok"));
        }, 120f);
        if (failed) yield break;
        string fresh = File.Exists(Path.Combine(root, "C/fresh-identity.txt"))
            ? File.ReadAllText(Path.Combine(root, "C/fresh-identity.txt")).Trim() : "";
        if (role == "A")
        {
            string launched = File.Exists(Path.Combine(root, "fresh-participant-id.txt"))
                ? File.ReadAllText(Path.Combine(root, "fresh-participant-id.txt")).Trim() : "";
            Check(launched.Length == 32 && fresh == launched,
                "the restarted process really used a different participant identity (launched="
                + launched + " reported=" + fresh + ")");
            if (fresh.Length == 32)
            {
                reconnectFreshIdentity = new Guid(fresh);
                Check(reconnectFreshIdentity != reconnectIdentityBefore,
                    "the fresh identity is a different participant from the one holding the seat");
                Check(ReconnectParticipantsNamed(reconnectFreshIdentity) == 0,
                    "the refused participant owns no record anywhere on the authority");
            }
            long rejections = (long)CounterOrZero("sessionFullRejections");
            // `peers` 少一条是正常的：被中断的那个**端点**已经过期回收，留下的是**参与者**
            // （`participants` 三条）。座位归参与者，不归端点。
            Check(rejections > 0 && Map("participants").Count == 3,
                "a new participant on a run whose seats are held gets a refusal, not a seat"
                + " (rejections=" + rejections + " participants=" + Map("participants").Count
                + " peers=" + Map("peers").Count + ")");
        }
        else if (fresh.Length == 32)
        {
            reconnectFreshIdentity = new Guid(fresh);
            Check(ReconnectParticipantsNamed(reconnectFreshIdentity) == 0,
                "the refused participant owns no record on " + role);
        }
        yield return WaitForReconnectRetention("after the refusal", true, 20f);
        if (role == "B" || role == "D")
        {
            // 线上那一半：离局标记是**广播出来的**，所以每一端都能读到"这个人还在账上、只是离局"。
            long identities = (long)CounterOrZero("statsIdentitiesApplied");
            long retained = (long)CounterOrZero("statsRetainedRecords");
            Check(identities > 0,
                "the snapshot really carried participant identities to " + role + " (applied="
                + identities + " retained=" + retained + ")");
        }
        WriteFreshIdentityEvidence(fresh);
        Log("FRESH IDENTITY REFUSED stage=complete role=" + role);
    }

    // 三个存活端各写一份自己看到的结论（被拒的身份、座位数、原来那个人还留着多少）。runner 只校验
    // 三份互相一致的那几列：拒绝真的发生了、被拒的就是启动时那一个新身份、还是三个座位三个人
    // （没有多出第四个参与者）。
    private void WriteFreshIdentityEvidence(string fresh)
    {
        Guid identity;
        double dealt, taken;
        int kills;
        bool departed;
        ReadReconnectSlotStats(2, out identity, out dealt, out kills, out taken, out departed);
        StringBuilder text = new StringBuilder();
        text.Append("fresh\t").Append(fresh).Append('\n');
        text.Append("slot2\t").Append(identity.ToString("N")).Append('\t')
            .Append(dealt.ToString("R", CultureInfo.InvariantCulture)).Append('\t').Append(kills).Append('\t')
            .Append(taken.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
            .Append(departed ? "departed" : "present").Append('\n');
        text.Append("slot2state\t").Append(departed ? "departed" : "present").Append('\n');
        // `participants` 是权威端的表（客户端没有这一张）；四端都能报的是"这一端说得上名字的
        // 参与者有几个"，它必须都是 4：场上三个人 + 被保留的那一个，而被拒的新身份不在其中。
        text.Append("named\t").Append(NamedParticipants()).Append('\n');
        text.Append("rejections\t").Append((long)CounterOrZero("sessionFullRejections")).Append('\n');
        text.Append("role\t").Append(role).Append('\n');
        File.WriteAllText(Path.Combine(directory, "fresh-identity-refused.txt"), text.ToString());
    }

    private int NamedParticipants()
    {
        if (role == "A") return 1 + Map("participants").Count;
        HashSet<string> names = new HashSet<string>();
        foreach (DictionaryEntry entry in Map("runStats"))
        {
            string name = Value<Guid>(entry.Value, "participantId").ToString("N");
            if (name != Guid.Empty.ToString("N")) names.Add(name);
        }
        return names.Count;
    }

    private IEnumerator RunFreshIdentityJoinAttempt()
    {
        yield return WaitFor("restarted native main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        Check(Field<byte>("mySlot") == 0 || Field<byte>("mySlot") == 255,
            "the fresh process starts out without a seat (slot=" + Field<byte>("mySlot") + ")");
        yield return WaitFor("the authority refuses this new participant instead of handing over a seat",
            delegate
            {
                string error = Field<string>("linkError");
                return Field<byte>("mySlot") == 0 && error != null
                    && error.StartsWith("Session full", StringComparison.Ordinal);
            }, 120f);
        if (failed) yield break;
        Guid identity = Field<Guid>("participantId");
        // 被拒绝这一端自己的读数：没槽位、没进过任何一层、理由是"会话满"，而它在**这一局**里
        // 一条记录都没有——权威端不是把它塞进了某个座位，也不是把别人的数字记到了它头上。
        Check(identity != Guid.Empty && GameManager.Instance.PrimaryPlayer == null,
            "the refused participant never entered the run (primary="
            + (GameManager.Instance.PrimaryPlayer == null ? "none" : "spawned") + ")");
        Check(ReconnectParticipantsNamed(identity) == 0,
            "the refused participant holds no statistics record of its own (identity="
            + identity.ToString("N") + ")");
        Log("FRESH JOIN linkError=" + Field<string>("linkError") + " slot=" + Field<byte>("mySlot")
            + " identity=" + identity.ToString("N") + " link=" + Field<object>("link"));
        File.WriteAllText(Path.Combine(directory, "fresh-identity.txt"), identity.ToString("N"));
        File.WriteAllText(Path.Combine(directory, "fresh-id-refused.ok"), DateTime.UtcNow.ToString("O"));
    }

    private IEnumerator RunReconnectScenario()
    {
        if (ReconnectLobbyExpiry)
        {
            yield return RunLobbyReturnExpiryScenario();
            yield break;
        }
        if (ReconnectLobbyReturn)
        {
            yield return RunLobbyReturnScenario();
            yield break;
        }
        if (ReconnectLobbyBegin)
        {
            yield return RunLobbyBeginReconnectScenario();
            yield break;
        }
        if (RejoiningTest)
        {
            yield return RunRejoinedMenuEntry();
            if (failed) yield break;
            yield return RunAfterReconnect();
            yield break;
        }
        if (ReconnectFreshJoiner)
        {
            yield return RunFreshIdentityJoinAttempt();
            yield break;
        }
        if (ReconnectFreshIdentity)
        {
            yield return RunFreshIdentityScenario();
            yield break;
        }
        yield return RunFoyerScenario();
        if (failed) yield break;
        yield return RunCombatScenario();
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (role == "C") reconnectHoldReceipts = true;
        yield return BossBarrier("recovery-receipts-held");
        if (role == "A")
        {
            Vector2 position;
            Check(FindFormationSpot(5, out position), "recovery fixtures have a native floor cell");
            if (failed) yield break;
            SpawnReconnectGift(38, position);
            SpawnReconnectGift(5, position);
        }
        if (role == "C")
        {
            yield return ReceiveReconnectGift(38);
            if (failed) yield break;
            yield return ReceiveReconnectGift(5);
            if (failed) yield break;
            PickupObject passive = UnityEngine.Object.Instantiate(EquipmentTemplate(2).gameObject,
                player.CenterPosition, Quaternion.identity).GetComponent<PickupObject>();
            passive.Pickup(player);
            player.RemoveAllActiveItems();
            PlayerItem active = UnityEngine.Object.Instantiate(EquipmentTemplate(3).gameObject,
                player.CenterPosition, Quaternion.identity).GetComponent<PlayerItem>();
            active.ForceAsExtant = true;
            active.Pickup(player);
            active.CurrentDamageCooldown = 37f; active.CurrentRoomCooldown = 2; active.CurrentTimeCooldown = 0f;
            active.numberOfUses = 3;
            player.carriedConsumables.Currency = 37; player.carriedConsumables.KeyBullets = 4; player.Blanks = 1;
            player.healthHaver.Armor = 0f;
            player.healthHaver.ForceSetCurrentHealth(2f);
            player.healthHaver.IsVulnerable = true;
            player.healthHaver.ApplyDamage(0.5f, Vector2.zero, "reconnect-fixture", CoreDamageTypes.None,
                DamageCategory.Normal, true, null, true);
            Gun kept = FindOwnedEquipment(38) as Gun;
            kept.ammo = 17; kept.ClipShotsRemaining = 2;
            Gun dropping = FindOwnedEquipment(5) as Gun;
            dropping.ammo = 9; dropping.ClipShotsRemaining = 1;
            Log("RECONNECT PRE-DROP nativeAllowed=" + dropping.CanActuallyBeDropped(player)
                + " gunLocked=" + player.inventory.GunLocked.Value + " airborne=" + Map("pendingLocalDrops").Count
                + " pending=" + Map("pendingDrops").Count + " floor=" + Field<int>("myFloor")
                + " followed=" + Field<int>("lastFollowedFloor") + " sinceRx=" + Field<float>("sinceLastRx"));
            Check(player.ForceDropGun(dropping) != null, "the client drops a real nine-round gun before interruption");
            yield return WaitFor("host accepts the drop while its receipt is deliberately lost",
                delegate { return Map("pendingDrops").Count == 1 && reconnectLostDropReceipts > 0; }, 20f);
            if (failed) yield break;
            yield return WaitFor("native damage reaches the authoritative run statistics",
                delegate { return Value<double>(Map("runStats")[2], "damageTaken") >= 0.5d; }, 15f);
            if (failed) yield break;
            if (ReconnectDowned)
            {
                player.ClearInputOverride("etgm-four-test");
                player.healthHaver.IsVulnerable = true;
                player.healthHaver.ApplyDamage(10f, Vector2.zero, "reconnect-downing", CoreDamageTypes.None,
                    DamageCategory.Unstoppable, true, null, true);
                yield return WaitFor("the native lethal hit reaches the host before process termination", delegate
                {
                    return Field<bool>("localDowned") && LifeDown("C")
                        && Value<int>(Map("coopLives")[2], "deaths") == 1;
                }, 15f);
                if (failed) yield break;
            }
            if (ReconnectOutage && ReconnectChangesFloor)
            {
                reconnectHoldUnacceptedDrop = true;
                Check(player.ForceDropGun(kept) != null, "a second real drop enters escrow while every request is lost");
                yield return WaitFor("the second drop is durable but never reaches the host", delegate
                {
                    return Map("pendingDrops").Count == 2 && reconnectUnacceptedRequests > 0;
                }, 15f);
                if (failed) yield break;
            }
            byte[] expected = ReconnectInventory();
            // V-5①：商店是**纯本地扣款、不经网络事务**。这里在**恢复日志写入之前**做一次"购买式"扣款，
            // 之后重连的余额断言（`carriedConsumables.Currency == before.currency`）就等价于
            // "购买 → 断线 → 重连后余额 = 购买后余额"：若这次纯本地扣款没有及时落盘，恢复出来的
            // 余额会回到扣款前（凭空多钱），断言会失败。
            // F.38 收尾：这条实验**只在杀进程模式**做 —— 它的断言（`RunRejoinedMenuEntry` 的
            // "pure local purchase survives the interruption"）本来只跑在那条路径上；
            // 在 `outage*` 里做会与那一段的"恢复日志快照期望"纠缠（实测 `got=25 want=37`：快照取自扣款前）。
            if (!ReconnectOutage)
            {
                int reconnectPrice = 12;
                player.carriedConsumables.Currency -= reconnectPrice;
                Log("RECONNECT-PURCHASE price=" + reconnectPrice + " balance=" + player.carriedConsumables.Currency
                    + " (pure local deduction, no network transaction)");
            }
            yield return WaitFor("automatic recovery journal commits inventory and the unconfirmed operation", delegate
            {
                object journal = Field<object>("availableClientJournal");
                return journal != null && Value<IList>(journal, "drops").Count == (ReconnectOutage && ReconnectChangesFloor ? 2 : 1)
                    && Field<long>("clientRecoveryWrites") > 0
                    && Convert.ToBase64String((byte[])ReconnectStatic("EncodeRecoveryInventory",
                        Value<object>(journal, "inventory"))) == Convert.ToBase64String(expected);
            }, 12f);
            if (failed) yield break;
            File.WriteAllBytes(Path.Combine(directory, "reconnect-inventory-before.bin"), expected);
            File.WriteAllText(Path.Combine(directory, "reconnect-before.tsv"),
                "slot\tcharacter\tepoch\tx\ty\thit\tdrop\n" + Field<byte>("mySlot") + "\t"
                + (int)player.characterIdentity + "\t" + Field<uint>("sessionEpoch") + "\t"
                + Number(player.transform.position.x) + "\t" + Number(player.transform.position.y) + "\t"
                + Field<uint>("nextHitSequence") + "\t" + Field<int>("nextDropId") + "\n");
            Check(reconnectLostGrantReceipts > 0 && reconnectLostDropReceipts > 0,
                "both pickup acknowledgements and the accepted drop receipt were actually lost before interruption");
            yield return Capture("reconnect-before");
            // 它自己那一份要先落盘：这个进程马上会被强制终止，重启的那个没有这段内存。
            CaptureReconnectSlotStats();
            Mark("reconnect-kill-ready");
            if (ReconnectOutage)
            {
                yield return RunCorpseOutageProbe();
                if (failed) yield break;
                yield return RunReconnectOutage(expected);
                if (!failed) yield return RunAfterReconnect();
                yield break;
            }
            while (true) yield return null;
        }
        yield return WaitFor("client C publishes its durable interruption checkpoint",
            delegate { return File.Exists(Path.Combine(root, "C/reconnect-kill-ready.ok")); }, 90f);
        if (failed) yield break;
        // R12（计划 14.3.2）：中断之前先把这一张椅子上的数字抄下来——之后每一端都要证明
        // "这个人自己的贡献既没被清零、也没被别人接手"。
        CaptureReconnectSlotStats();
        if (role != "C")
        {
            yield return RunCorpseOutageProbe();
            if (failed) yield break;
            yield return RunCorpseFloorProbe();
            if (failed) yield break;
        }
        if (role == "A")
        {
            object ground = ReconnectGround(5);
            Check(ground != null && Value<Guid>(ground, "owner") == (Guid)InvokeEquipment("ParticipantForSlot", 2),
                "the host holds exactly one private accepted drop before client interruption");
            if (failed) yield break;
            reconnectGroundId = Value<int>(ground, "netId");
            object participant = Map("participants")[(Guid)InvokeEquipment("ParticipantForSlot", 2)];
            yield return WaitFor("the terminated client's old transport expires",
                delegate { return !Map("remotePlayers").Contains(2); }, 25f);
            if (failed) yield break;
            Check(Map("participants").Contains(Value<Guid>(participant, "participantId"))
                && Value<int>(participant, "assignedSlot") == 2,
                "termination reserves the original participant and slot rather than creating a replacement player");
            Mark("reconnect-transport-expired");
        }
        if (ReconnectChangesFloor)
        {
            yield return RunReconnectFloorChange();
            if (failed) yield break;
            yield return RunCorpseFloorCheck();
            if (failed) yield break;
        }
        // 离局保留（中断期间）：三个存活端各自读自己那一份——记录还在、身份没变、数字没被清零，
        // 只是被标成了"这个人不在场上"。
        yield return WaitFor("the authority observed the interruption",
            delegate { return File.Exists(Path.Combine(root, "A/reconnect-transport-expired.ok")); }, 60f);
        if (failed) yield break;
        yield return WaitForReconnectRetention("while the participant is absent", true, 20f);
        if (failed) yield break;
        if (role == "A") Mark("reconnect-offline-observed");
        yield return RunAfterReconnect();
    }

    // ---- R10（计划 13.5「延迟销毁/交互尸体」·特殊反例：演出中断连）----
    // 断连期间丢掉的移除：四端都持有同一具真实尸体之后，让客户端 C 断流（双向、8 秒以上），
    // 由权威端**在 C 断流期间**原生销毁那一具。在线两端（B/D）会收到移除，C 收不到——
    // 这条反例量的是"客户端恢复之后手里是否还留着权威端已经销毁的尸体"。
    // 断言本体在 `RunCorpseOutageCheck`（恢复之后），这里只负责造现场、在断流窗口内触发销毁、
    // 并把两端的读数写进日志。
    private DebrisObject corpseOutageTarget;
    private Vector2 corpseOutageAt;

    // 这一具必须是**四端同一具**：不用实例 id（进程间无意义），改用"注册表里第一具体 + 四端坐标一致"
    // 来做身份判定——四端各自写下自己选中的那一具的坐标，坐标对不上就判红（run 无效），
    // 而不是默认它们选中了同一具。
    private float CorpseOutagePickSpread()
    {
        return CorpsePickSpread("corpse-outage-pick.txt", Roles);
    }

    private float CorpsePickSpread(string fileName, string[] ends)
    {
        List<Vector2> picks = new List<Vector2>();
        foreach (string end in ends)
        {
            string path = Path.Combine(root, end + "/" + fileName);
            if (!File.Exists(path)) return -1f;
            string[] parts = File.ReadAllText(path).Trim().Split(' ');
            if (parts.Length < 2) return -1f;
            float x, y;
            if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)) return -1f;
            if (!float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y)) return -1f;
            picks.Add(new Vector2(x, y));
        }
        float worst = 0f;
        for (int i = 0; i < picks.Count; i++)
            for (int j = i + 1; j < picks.Count; j++)
                worst = Mathf.Max(worst, Vector2.Distance(picks[i], picks[j]));
        return worst;
    }

    // ---- R10（计划 13.5「延迟销毁/交互尸体」·特殊反例：演出中换层）----
    // 换层这一格量的是"楼层级状态有没有跟着走"：过层的三个存活端（A/B/D）在离开前各自记下
    // 同一具旧层尸体与注册表规模，到达新层之后必须满足三件事——
    //   1) 那一具不在注册表里了（旧层尸体不跟过来）；
    //   2) 注册表里没有**已销毁**的条目（`AllCorpses` 被尸体玩法直接遍历，悬空条目就是缺陷）；
    //   3) 尸体同步的六个容器全空（认领/绑定/跟随者/待移除/墓碑/扫描），旧层状态不跨层。
    // C 这一轮是**进程重启**后重新入场的（不是过层），所以这一格只对过层的那三个端断言；
    // C 走的是 T08-02/03 的重新入场路径，不在这里冒充"过层"。
    private DebrisObject corpseFloorTarget;
    private long corpseFloorRegistryBefore;

    private IEnumerator RunCorpseFloorProbe()
    {
        if (!ReconnectChangesFloor || role == "C") yield break;
        corpseFloorTarget = FirstRegisteredCorpse();
        corpseFloorRegistryBefore = CorpseRegistryCount();
        Vector2 at = corpseFloorTarget != null ? (Vector2)corpseFloorTarget.transform.position : Vector2.zero;
        File.WriteAllText(Path.Combine(directory, "corpse-floor-pick.txt"),
            at.x.ToString("F3", CultureInfo.InvariantCulture) + " "
            + at.y.ToString("F3", CultureInfo.InvariantCulture));
        Log("CORPSE-FLOOR " + role + " pick=" + (corpseFloorTarget != null ? 1 : 0) + " at="
            + at.x.ToString("F1", CultureInfo.InvariantCulture) + "," + at.y.ToString("F1", CultureInfo.InvariantCulture)
            + " registry=" + corpseFloorRegistryBefore);
    }


    // V-5①f：把编码里**所有枪**的 `clip`（弹匣余弹）清零后再比较。理由：原生装填/换弹会**合法**改变它
    // （换层分支的归一化注释 "entry reloads the selected gun and permits only native timed stow reloads on
    // other guns" 就是这个语义），而弹匣余弹另有专门断言覆盖；`same-floor` 分支不做那套归一化，
    // 于是拿原始编码直接把这条"9→10"判成红（F.39 已逐字段定性）。头部固定 38 字节，
    // 之后 `guns 数(ushort)` + 每把 `stateLen(ushort) + state + mergedCount(byte) + mergedIds`，
    // `state` 内 `pickupId(2) kind(1) flags(1) ammo(4) clip(4) …` ⇒ clip 落在 state 偏移 8。
    private static byte[] WithoutGunClips(byte[] encoded)
    {
        byte[] copy = (byte[])encoded.Clone();
        if (copy.Length < 42) return copy;
        int countOffset = 38;
        int count = BitConverter.ToUInt16(copy, countOffset);
        int cursor = countOffset + 2;
        for (int i = 0; i < count; i++)
        {
            if (cursor + 2 > copy.Length) break;
            int length = BitConverter.ToUInt16(copy, cursor);
            int body = cursor + 2;
            if (body + 12 <= copy.Length)
                for (int b = 0; b < 4; b++) copy[body + 8 + b] = 0;
            int next = body + length;
            if (next + 1 > copy.Length) break;
            cursor = next + 1 + 2 * copy[next];
        }
        return copy;
    }

    private IEnumerator RunCorpseFloorCheck()
    {
        if (!ReconnectChangesFloor || role == "C") yield break;
        string[] survivors = new string[] { "A", "B", "D" };
        float pickSpread = CorpsePickSpread("corpse-floor-pick.txt", survivors);
        Check(pickSpread >= 0f && pickSpread < 0.5f,
            "the surviving ends selected the same old-floor corpse before departure (spread="
            + pickSpread.ToString("F3", CultureInfo.InvariantCulture) + ")");
        bool referenced = corpseFloorTarget != null;
        bool registered = InCorpseRegistry(corpseFloorTarget);
        long registry = CorpseRegistryCount();
        long dangling = CorpseRegistryDangling();
        long claims = Field<IList>("corpseClaims").Count;
        long bound = Map("corpseBoundObjects").Count;
        long followers = Map("corpseFollowers").Count;
        long pending = Field<IList>("corpseRemovals").Count;
        long journal = Field<IList>("corpseRemovalJournal").Count;
        long scan = Field<IList>("corpseScan").Count;
        Log("CORPSE-FLOOR " + role + " after: present=" + (referenced ? 1 : 0) + " inRegistry=" + (registered ? 1 : 0)
            + " registry=" + registry + " dangling=" + dangling + " claims=" + claims + " bound=" + bound
            + " followers=" + followers + " pending=" + pending + " journal=" + journal + " scan=" + scan);
        // F.38：`outage-next-floor` 下两条尸体探针**抢同一具**开局战斗的尸体，`outage` 探针先跑并在
        // A 端把它销毁（实测 `20260920-040930-175`：`CORPSE-OUTAGE A after=0/0` 之后
        // `CORPSE-FLOOR A pick=0 registry=1 dangling=1`、B `registry=0`）⇒ 这里必然 `before=0`。
        // 这是**夹具资源冲突**，不是尸体同步缺陷；且夹具特意不现场造尸体（会污染 T08 的伤害判据），
        // 所以这一组合下**显式豁免**该前置并打日志说明，下面的"旧层尸体不跟过来"仍然照常断言。
        bool corpseSharedWithOutageProbe = ReconnectOutage && ReconnectChangesFloor;
        if (corpseSharedWithOutageProbe && corpseFloorRegistryBefore < 1)
            Log("CORPSE-FLOOR " + role + " precondition waived: the shared opening-fight corpse was consumed by"
                + " the outage probe on the same run (F.38)");
        Check(corpseSharedWithOutageProbe || corpseFloorRegistryBefore >= 1,
            "the departing floor really held a registered corpse on " + role + " (before=" + corpseFloorRegistryBefore + ")");
        Check(!referenced && !registered,
            "the old floor's corpse does not follow the party onto the new floor on " + role
            + " (present=" + (referenced ? 1 : 0) + " inRegistry=" + (registered ? 1 : 0) + ")");
        // 注册表里的**已销毁条目**只记读数、不断言：这是原生的行为，不是本模块的缺陷。
        // 反编译核对（`decompiled/`）：`AIActor.ForceDeath` 只往 `StaticReferenceManager.AllCorpses`
        // 里 Add（3075 行），全树只有 `FreezeOnDeath` 的碎裂路径 Remove 自己，楼层级的
        // `ClearPerLevelData` 不碰这份表（只有回主菜单/开新局走的 `ForceClearAllStaticMemory` 才 Clear）。
        // 也就是说换层之后原生那张表本来就会留下已销毁的条目，而唯一的玩法消费者
        // `CorpseExplodeActiveItem.DoEffect` 自己会 null 检查（`if (!gameObject || ...) continue;`）。
        // 本模块的所有遍历（`FillCorpseScan` / `TickCorpseSync` 的采样循环）同样逐项 null 过滤，
        // 所以这一条对四端的同步毫无影响——如实记，而不是拿它去判原生有罪。
        Check(claims == 0 && bound == 0 && followers == 0 && pending == 0 && journal == 0 && scan == 0,
            "every corpse sync container is empty after the floor change on " + role
            + " (claims=" + claims + " bound=" + bound + " followers=" + followers
            + " pending=" + pending + " journal=" + journal + " scan=" + scan + ")");
    }

    private IEnumerator RunCorpseOutageProbe()
    {
        if (!ReconnectOutage) yield break;
        // 复用开局战斗留下的那具真实尸体。**不现场杀敌人**：伤害入口会把这一下算进某个参与者的
        // `runStats.damageDealt`，污染 T08 既有的"真实施加过的伤害"判据（实测 `r1-20260917-195325-447`：
        // `TotalDamage() == 60` 在 A/B/D 三个端直接变红）；而 `AIActor.ForceDeath` 又不改血量，
        // 产品看不到这次死亡（客户端根本没建尸体，实测 `-195904-851`）。开局战斗的击杀是真实伤害
        // 造成的真实死亡，四端本来就持有它的尸体，正是这条反例要用的对象。
        corpseOutageTarget = FirstRegisteredCorpse();
        corpseOutageAt = corpseOutageTarget != null ? (Vector2)corpseOutageTarget.transform.position : Vector2.zero;
        File.WriteAllText(Path.Combine(directory, "corpse-outage-pick.txt"),
            corpseOutageAt.x.ToString("F3", CultureInfo.InvariantCulture) + " "
            + corpseOutageAt.y.ToString("F3", CultureInfo.InvariantCulture));
        Log("CORPSE-OUTAGE " + role + " pick=" + (corpseOutageTarget != null ? 1 : 0) + " at="
            + corpseOutageAt.x.ToString("F1", CultureInfo.InvariantCulture) + ","
            + corpseOutageAt.y.ToString("F1", CultureInfo.InvariantCulture));
        yield return BossBarrier("reconnect-corpse-picked");
        if (failed) yield break;
        float pickSpread = CorpseOutagePickSpread();
        Check(pickSpread >= 0f && pickSpread < 0.5f,
            "all four ends selected the same registered corpse for the outage probe (spread="
            + pickSpread.ToString("F3", CultureInfo.InvariantCulture) + ")");
        Log("CORPSE-OUTAGE " + role + " before=" + (corpseOutageTarget != null ? 1 : 0)
            + "/" + (InCorpseRegistry(corpseOutageTarget) ? 1 : 0));
        yield return BossBarrier("reconnect-corpse-held");
        if (failed) yield break;
        // 客户端 C 从这里直接进入断流（`RunReconnectOutage` 会写下断流标记）；A 等到标记之后才
        // 销毁尸体，保证销毁发生在断流窗口**之内**。C 自己在这里必须立刻返回——它等的是"恢复之后
        // 的读数"，等在断流之前会把整段卡死（第一版就是这么错的：C 也去等 A 的销毁标记，
        // 而 A 在等 C 的断流标记，四端一起超时）。
        if (role == "C") yield break;
        if (role == "A")
        {
            yield return WaitFor("the outage is really in effect before the authority destroys its corpse",
                delegate { return File.Exists(Path.Combine(root, "C/reconnect-corpse-blackout.ok")); }, 60f);
            if (failed) yield break;
            yield return YieldUnscaled(2f);
            if (corpseOutageTarget != null)
            {
                try { corpseOutageTarget.ForceDestroyAndMaybeRespawn(); }
                catch (Exception e) { Log("CORPSE-OUTAGE driver error: " + e.Message); }
            }
            yield return YieldUnscaled(2f);
            Mark("reconnect-corpse-destroyed");
            Log("CORPSE-OUTAGE " + role + " after=" + (corpseOutageTarget != null ? 1 : 0)
                + "/" + (InCorpseRegistry(corpseOutageTarget) ? 1 : 0));
            yield break;
        }
        // B/D 在线：它们应当收到移除；C 断流中，收不到（读数在恢复后的断言里取）。
        yield return WaitFor("the authority destroyed the corpse while the client was dark",
            delegate { return File.Exists(Path.Combine(root, "A/reconnect-corpse-destroyed.ok")); }, 60f);
        if (failed) yield break;
        yield return YieldUnscaled(2.5f);
        Log("CORPSE-OUTAGE " + role + " after=" + (corpseOutageTarget != null ? 1 : 0)
            + "/" + (InCorpseRegistry(corpseOutageTarget) ? 1 : 0));
    }

    // 恢复之后的那一条：权威端在 C 断流期间销毁的尸体，必须在**四端**都不再存在。
    // 在线两端靠 `MsgCorpseRemove` 当场删掉；断流那一端如果只是"没收到就永远留着"，
    // 这里就会读到 `present=1 inRegistry=1`——那正是本批要消掉的反例读数。
    private IEnumerator RunCorpseOutageCheck()
    {
        if (!ReconnectOutage) yield break;
        yield return WaitFor("the authority destroyed the corpse while the client was dark",
            delegate { return File.Exists(Path.Combine(root, "A/reconnect-corpse-destroyed.ok")); }, 60f);
        if (failed) yield break;
        yield return YieldUnscaled(3f);
        bool referenced = corpseOutageTarget != null;
        bool registered = InCorpseRegistry(corpseOutageTarget);
        Log("CORPSE-OUTAGE-FINAL " + role + " present=" + (referenced ? 1 : 0) + " inRegistry=" + (registered ? 1 : 0));
        Check(!referenced && !registered, "the corpse the authority destroyed during the client outage is gone on "
            + role + " (present=" + (referenced ? 1 : 0) + " inRegistry=" + (registered ? 1 : 0) + ")");
    }

    private IEnumerator RunReconnectOutage(byte[] expected)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Vector2 position = player.transform.position;
        player.ClearInputOverride("etgm-four-test");
        reconnectBlackout = true;
        Mark("reconnect-corpse-blackout");
        float started = Time.realtimeSinceStartup;
        yield return WaitFor("the missing-host grace period enters protected recovery", delegate
        {
            return Field<float>("sinceLastRx") > 2f && player.healthHaver.PreventAllDamage && player.IsInputOverridden;
        }, 6f);
        if (failed) yield break;
        byte[] file = File.ReadAllBytes(Field<string>("clientRecoveryPath"));
        long writes = Field<long>("clientRecoveryWrites");
        File.WriteAllBytes(Path.Combine(directory, "reconnect-outage-frozen.bin"), file);
        yield return WaitFor("both transports expire during an actual bidirectional outage", delegate
        {
            return Field<byte>("mySlot") == 0
                && File.Exists(Path.Combine(root, "A/reconnect-offline-observed.ok"));
        }, ReconnectChangesFloor ? 120f : 30f);
        if (failed) yield break;
        yield return YieldUnscaled(3f);
        Check(Time.realtimeSinceStartup - started >= 8f
            && reconnectBlockedIncoming > 0 && reconnectBlockedOutgoing > 0,
            "the outage discards traffic in both directions beyond the native eight-second transport timeout");
        Log("OUTAGE seconds=" + (Time.realtimeSinceStartup - started).ToString("F2", CultureInfo.InvariantCulture)
            + " incoming=" + reconnectBlockedIncoming + " outgoing=" + reconnectBlockedOutgoing
            + " suppressedDropRequests=" + reconnectUnacceptedRequests);
        Check(player == GameManager.Instance.PrimaryPlayer && player.IsInputOverridden
            && player.healthHaver.PreventAllDamage && player.specRigidbody.Velocity.sqrMagnitude == 0f
            && ((Vector2)player.transform.position - position).sqrMagnitude < 0.01f,
            "a disconnected live player is protected and holds position while automatic reconnection waits");
        Check(writes == Field<long>("clientRecoveryWrites")
            && Convert.ToBase64String(file) == Convert.ToBase64String(File.ReadAllBytes(Field<string>("clientRecoveryPath"))),
            "protected offline waiting cannot replace the durable journal with an unassigned or default inventory");
        byte[] liveBeforeReconnect = ReconnectInventory();
        File.WriteAllBytes(Path.Combine(directory, "reconnect-inventory-outage.bin"), liveBeforeReconnect);
        reconnectHoldReceipts = false;
        reconnectHoldUnacceptedDrop = false;
        reconnectBlackout = false;
        yield return WaitFor("the original process automatically rejoins and releases only its recovery lock", delegate
        {
            return RoutesFloorReady(ReconnectDestination, ReconnectChangesFloor
                ? GlobalDungeonData.ValidTilesets.GUNGEON : GlobalDungeonData.ValidTilesets.CASTLEGEON)
                && Field<byte>("mySlot") == 2 && Field<float>("sinceLastRx") < 1f
                && !player.healthHaver.PreventAllDamage && !Field<bool>("clientRecoveryRequired");
        }, ReconnectChangesFloor ? 90f : 25f);
        if (failed) yield break;
        player.SetInputOverride("etgm-four-test");
        yield return WaitFor("pending transactions finish after the outage", delegate { return Map("pendingDrops").Count == 0; }, 15f);
        if (ReconnectChangesFloor)
        {
            object before = ReconnectStatic("DecodeRecoveryInventory", expected);
            Gun refund = FindOwnedEquipment(38) as Gun;
            // V-5①c（F.38）：这一条原本是**聚合断言**（红了看不出是哪项），拆成逐项并把实参/期望写进消息，
            // 一次跑批即可定位"期望错"还是"产品错"。条件与原聚合断言**逐项一一对应**，没有放宽。
            int wantGuns = Value<IList>(before, "guns").Count + 1;
            int wantPassives = Value<IList>(before, "passives").Count;
            int wantActives = Value<IList>(before, "actives").Count;
            int wantKeys = Value<int>(before, "keys");
            int wantCurrency = Value<int>(before, "currency");
            float wantHealth = Value<float>(before, "health");
            Check(player == GameManager.Instance.PrimaryPlayer && Field<long>("clientRecoveryRestores") == 0,
                "cross-floor outage preserves the live player (primary=" + (player == GameManager.Instance.PrimaryPlayer)
                    + " recoveryRestores=" + Field<long>("clientRecoveryRestores") + ")");
            Check(refund != null && refund.ammo == 17
                && (refund.ClipShotsRemaining == 2 || refund.ClipShotsRemaining == Math.Min(17, refund.ClipCapacity)),
                "the never-accepted drop returns with its actual ammunition (ammo="
                    + (refund != null ? refund.ammo : -1) + " clip="
                    + (refund != null ? refund.ClipShotsRemaining : -1) + " capacity="
                    + (refund != null ? refund.ClipCapacity : -1) + ")");
            Check(player.inventory.AllGuns.Count == wantGuns,
                "cross-floor outage gun count matches the snapshot (got=" + player.inventory.AllGuns.Count
                    + " want=" + wantGuns + ")");
            Check(player.passiveItems.Count == wantPassives && player.activeItems.Count == wantActives,
                "cross-floor outage item counts match the snapshot (passives=" + player.passiveItems.Count
                    + " want=" + wantPassives + " actives=" + player.activeItems.Count + " want=" + wantActives + ")");
            Check(player.carriedConsumables.KeyBullets == wantKeys,
                "cross-floor outage keys match the snapshot (got=" + player.carriedConsumables.KeyBullets
                    + " want=" + wantKeys + ")");
            Check(player.carriedConsumables.Currency == wantCurrency,
                "cross-floor outage wallet matches the snapshot (got=" + player.carriedConsumables.Currency
                    + " want=" + wantCurrency + ")");
            Check(player.healthHaver.GetCurrentHealth() == wantHealth,
                "cross-floor outage health matches the snapshot (got=" + player.healthHaver.GetCurrentHealth()
                    + " want=" + wantHealth + ")");
            Check(player.Blanks >= player.stats.NumBlanksPerFloor && FindOwnedEquipment(5) == null,
                "cross-floor outage blanks hold a floor's worth and the dropped gun is still gone (blanks="
                    + player.Blanks + " floorBlanks=" + player.stats.NumBlanksPerFloor
                    + " droppedGunStillHeld=" + (FindOwnedEquipment(5) != null) + ")");
        }
        else
            Check(player == GameManager.Instance.PrimaryPlayer && Field<long>("clientRecoveryRestores") == 0
                && Convert.ToBase64String(liveBeforeReconnect) == Convert.ToBase64String(ReconnectInventory()),
                "same-process reconnection preserves the live native inventory without loading a stale snapshot");
        Mark("reconnect-outage-verified");
        Mark("reconnect-client-restored");
        yield return Capture("reconnect-outage-restored");
    }

    private IEnumerator ReconnectSurvivorBarrier(string stage)
    {
        Mark(stage);
        yield return WaitFor("the three connected players reach " + stage, delegate
        {
            foreach (string who in Roles)
                if (who != "C" && !File.Exists(Path.Combine(root, who + "/" + stage + ".ok"))) return false;
            return true;
        }, 30f);
    }

    private IEnumerator RunReconnectFloorChange()
    {
        yield return WaitFor("the host observes C's expired transport before departure", delegate
        {
            return File.Exists(Path.Combine(root, "A/reconnect-transport-expired.ok"));
        }, 35f);
        if (failed) yield break;
        ElevatorDepartureController elevator = FindRunElevator();
        Check(elevator != null && elevator.spawnTransform != null, "the remaining party has a native departure elevator");
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        int slot = Field<byte>("mySlot");
        Vector2 platform = elevator.spawnTransform.position;
        player.ClearInputOverride("etgm-four-test");
        player.WarpToPoint(platform + new Vector2((slot % 2) * 0.8f - 0.4f, (slot / 2) * 0.6f - 0.3f), false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        yield return ReconnectSurvivorBarrier("reconnect-survivors-aboard");
        if (failed) yield break;
        yield return WaitFor("the native elevator moves the connected party while C remains offline", delegate
        {
            return RoutesFloorReady(2, GlobalDungeonData.ValidTilesets.GUNGEON);
        }, 90f);
        if (failed) yield break;
        Vector2 position;
        Check(FindFormationSpot(slot, out position), "the next floor has a valid survivor formation cell");
        if (failed) yield break;
        player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");
        player.WarpToPoint(position, false, true);
        File.WriteAllText(Path.Combine(directory, "reconnect-native-floor-events.txt"),
            reconnectNativeFloorEvents.ToString(CultureInfo.InvariantCulture));
        yield return ReconnectSurvivorBarrier("reconnect-next-floor-ready");
    }

    private IEnumerator OpenRejoinedMenu()
    {
        Check(role == "C" && Array.IndexOf(Environment.GetCommandLineArgs(), "-etgm-connect") < 0,
            "the restarted client has no CLI auto-connect");
        yield return WaitFor("restarted native main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        Check(Field<object>("availableClientJournal") != null, "a new process reads the previous durable recovery file");
        if (failed) yield break;
        MainMenuFoyerController main = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        GameManager.Options.CurrentLanguage = StringTableManager.GungeonSupportedLanguages.CHINESE;
        main.UpdateMainMenuText();
        main.XboxLiveButton.DoClick();
        yield return WaitFor("rejoin menu title reveal", delegate
        {
            return (bool)typeof(MainMenuFoyerController).GetMethod("IsDioramaRevealed", Hidden)
                .Invoke(main, new object[] { false });
        }, 15f);
        yield return YieldUnscaled(0.3f);
        if (Field<dfPanel>("networkMenu") == null || !Field<dfPanel>("networkMenu").IsVisible)
            main.XboxLiveButton.DoClick();
        yield return WaitFor("rejoin transport tab", delegate
        {
            dfButton tab = Field<dfButton>("menuIpTab");
            return tab != null && tab.IsVisible && tab.IsEnabled;
        }, 10f);
        if (failed) yield break;
        Field<dfButton>("menuIpTab").DoClick();
        yield return WaitFor("native rejoin control", delegate
        {
            dfButton button = Field<dfButton>("networkReconnectButton");
            return button != null && button.IsVisible && button.IsEnabled;
        }, 10f);
        if (failed) yield break;
        yield return CaptureLobbyPage("menu-rejoin");
        // P5-29：在"重连"按下去之前，把大厅当时高亮的那面旗标换成**另一个角色**（见文件头的说明）。
        if (ReconnectWrongCharacter) InjectWrongCharacterSelection();
        if (failed) yield break;
        Field<dfButton>("networkReconnectButton").DoClick();
        if (ReconnectWrongCharacter) yield return ObserveWrongCharacterWindow();
    }

    private IEnumerator RunRejoinedMenuEntry()
    {
        yield return OpenRejoinedMenu();
        if (failed) yield break;
        yield return WaitFor("saved character, floor and recovery confirmation finish automatically", delegate
        {
            bool nativeReady = RoutesFloorReady(ReconnectDestination, ReconnectChangesFloor
                ? GlobalDungeonData.ValidTilesets.GUNGEON : GlobalDungeonData.ValidTilesets.CASTLEGEON);
            PlayerController current = GameManager.Instance.PrimaryPlayer;
            if (ReconnectDowned && current != null && Field<bool>("localDowned"))
                nativeReady = current.healthHaver.IsDead && Field<int>("lastFollowedFloor") == 1
                    && !GameManager.Instance.IsLoadingLevel && current.CurrentRoom != null
                    && GameManager.Instance.Dungeon.data.rooms.Contains(current.CurrentRoom);
            return nativeReady && !Field<bool>("clientRecoveryRequired") && Field<long>("clientRecoveryRestores") == 1;
        }, 75f);
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        if (!ReconnectDowned) player.SetInputOverride("etgm-four-test");
        // P5-29：角色是不是被纠正回断线前那一个、以及"至少不空手"（库存的逐字节比对在下面那段）。
        if (ReconnectWrongCharacter) yield return CheckWrongCharacterCorrection();
        yield return WaitFor("the old pending drop receives its existing host receipt",
            delegate { return Map("pendingDrops").Count == 0; }, 15f);
        if (failed) yield break;
        byte[] before = File.ReadAllBytes(Path.Combine(directory, "reconnect-inventory-before.bin"));
        byte[] after = ReconnectInventory();
        File.WriteAllBytes(Path.Combine(directory, "reconnect-inventory-after.bin"), after);
        if (ReconnectChangesFloor)
        {
            object expected = ReconnectStatic("DecodeRecoveryInventory", before);
            int minimumBlanks = player.stats.NumBlanksPerFloor
                + Mathf.FloorToInt(player.stats.GetStatValue(PlayerStats.StatType.AdditionalBlanksPerFloor));
            int expectedBlanks = Math.Max(Value<int>(expected, "blanks"), minimumBlanks);
            expected.GetType().GetField("blanks", BindingFlags.Instance | BindingFlags.Public).SetValue(expected, expectedBlanks);
            IList guns = Value<IList>(expected, "guns");
            int selected = Value<int>(expected, "selectedGun");
            bool reloaded = player.inventory.AllGuns.Count == guns.Count;
            for (int index = 0; index < Math.Min(guns.Count, player.inventory.AllGuns.Count); index++)
            {
                Gun nativeGun = player.inventory.AllGuns[index];
                int clip = Math.Min(nativeGun.ammo, nativeGun.ClipCapacity);
                object gunState = Value<object>(guns[index], "state");
                bool valid = nativeGun.ClipShotsRemaining == clip
                    || (index != selected && nativeGun.ClipShotsRemaining == Value<int>(gunState, "clip"));
                reloaded &= valid;
                gunState.GetType().GetField("clip", BindingFlags.Instance | BindingFlags.Public)
                    .SetValue(gunState, valid ? nativeGun.ClipShotsRemaining : clip);
            }
            Check(reloaded, "entry reloads the selected gun and permits only native timed stow reloads on other guns");
            before = (byte[])ReconnectStatic("EncodeRecoveryInventory", expected);
            File.WriteAllBytes(Path.Combine(directory, "reconnect-inventory-expected.bin"), before);
            int nativeEvents = int.Parse(File.ReadAllText(Path.Combine(root, "A/reconnect-native-floor-events.txt")),
                CultureInfo.InvariantCulture);
            Check(nativeEvents > 0 && reconnectNativeFloorEvents == nativeEvents
                && reconnectFloorEventsWithEquipment == nativeEvents && reconnectFloorEventGuns == guns.Count
                && reconnectFloorEventAmmo == 17 && reconnectFloorEventBlanks == expectedBlanks,
                "saved equipment receives the same native floor callbacks as the connected host, including normal refills");
        }
        // V-5①d：夹具的 `before/expected` 来自**扣款之前**的日志快照，而产品恢复的是**扣款之后**的余额
        // （产品行为正确，见 F.38 附的字段级解码）。购买实验只在杀进程模式跑 ⇒ 该模式下比较时把
        // `currency` 这 4 字节（偏移 22..25）置零，**其余字节照旧逐一比较**，并在消息里写明。
        LoadReconnectStatsBefore();   // 先拿到中断前读数（含钱包），下面的排除判断要用
        byte[] afterCmp = (byte[])after.Clone();
        byte[] beforeCmp = (byte[])before.Clone();
        bool currencyExcluded = !ReconnectOutage && reconnectCurrencyBefore >= 0
            && afterCmp.Length >= 26 && beforeCmp.Length >= 26;
        if (currencyExcluded)
            for (int i = 22; i < 26; i++) { afterCmp[i] = 0; beforeCmp[i] = 0; }
        bool clipsExcluded = !ReconnectChangesFloor;
        if (clipsExcluded)
        {
            afterCmp = WithoutGunClips(afterCmp);
            beforeCmp = WithoutGunClips(beforeCmp);
        }
        Check(Convert.ToBase64String(afterCmp) == Convert.ToBase64String(beforeCmp),
            "native inventory matches the saved equipment and resources with only legitimate new-floor replenishment"
                + (currencyExcluded ? " (wallet byte range 22..25 excluded: the fixture snapshot predates the purchase)" : "")
                + (clipsExcluded ? " (gun clip fields excluded: native reloads change them legitimately; see F.39)" : ""));
        // V-5①：商店是**纯本地扣款**。中断前的"购买"把钱包从 37 扣到 25；如果这次扣款没有
        // 随恢复日志落盘，重启后读回来的会是扣款前的余额（凭空多钱）——这条断言就是那句话的判据。
        LoadReconnectStatsBefore();
        Check(reconnectCurrencyBefore < 0
            || (player.carriedConsumables.Currency == reconnectCurrencyBefore
                && player.carriedConsumables.KeyBullets == reconnectKeysBefore),
            "a pure local purchase survives the interruption (wallet back at the post-purchase balance: expected "
                + reconnectCurrencyBefore + "/" + reconnectKeysBefore + " got "
                + player.carriedConsumables.Currency + "/" + player.carriedConsumables.KeyBullets + ")");
        string[] saved = File.ReadAllLines(Path.Combine(directory, "reconnect-before.tsv"))[1].Split('\t');
        Vector2 position = new Vector2(float.Parse(saved[3], CultureInfo.InvariantCulture),
            float.Parse(saved[4], CultureInfo.InvariantCulture));
        Check(Field<byte>("mySlot") == byte.Parse(saved[0]) && (int)player.characterIdentity == int.Parse(saved[1])
            && Field<uint>("sessionEpoch") == uint.Parse(saved[2])
            && (ReconnectChangesFloor
                ? player.CurrentRoom == GameManager.Instance.Dungeon.data.Entrance
                : ((Vector2)player.transform.position - position).sqrMagnitude < 0.1f),
            "rejoining restores the same participant and uses the old position only on the same floor");
        Check(FindOwnedEquipment(5) == null && (ReconnectChangesFloor ? ReconnectGround(5) == null : ReconnectGround(5) != null),
            "an already-accepted old drop never returns to recovered inventory or appears on a different floor");
        Check(reconnectLostConfirmation && Field<long>("clientRecoveryRestores") == 1,
            "losing the first recovery confirmation retries without reapplying the inventory snapshot");
        if (ReconnectDowned)
        {
            Check(Field<bool>("localDowned") && player.healthHaver.IsDead && player.IsInputOverridden
                && player.healthHaver.PreventAllDamage && player.DeathsThisRun == 1
                && Value<int>(Map("coopLives")[2], "deaths") == 1,
                "a restarted downed player remains downed without an extra death or a free revival");
            // R10.1 (plan 13.2): the restarted process receives the authority's phase machine as it
            // stands - Downed/lethal for the ordinal it died on - and must not replay an expired
            // revival or hand itself the free health a ReviveCommitted record would imply.
            object restarted = Map("coopLives")[2];
            Check((int)Value<byte>(restarted, "phase") == 1 && (int)Value<byte>(restarted, "reason") == 1
                && Value<uint>(restarted, "lifeRevision") > 0u
                && Value<int>(restarted, "revivedDeaths") == 0
                && Field<bool>("localDowned") && Field<long>("coopReviveCameraFeedback") == 0L,
                "the restarted end adopts the live Downed phase without replaying a revival"
                + " (phase=" + Value<byte>(restarted, "phase") + " reason=" + Value<byte>(restarted, "reason")
                + " rev=" + Value<uint>(restarted, "lifeRevision") + " revived="
                + Value<int>(restarted, "revivedDeaths") + " feedback="
                + Field<long>("coopReviveCameraFeedback") + ")");
        }
        if (failed) yield break;
        player.PostProcessProjectile += ObserveCombatProjectile;
        Mark("reconnect-client-restored");
        yield return Capture("reconnect-restored");
    }

    private IEnumerator RunAfterReconnect()
    {
        yield return WaitFor("C rejoins through the native menu and confirms recovery",
            delegate { return File.Exists(Path.Combine(root, "C/reconnect-client-restored.ok")); }, 120f);
        if (failed) yield break;
        yield return RunCorpseOutageCheck();
        if (failed) yield break;
        // 重连之后的那一半：同一个人接着记，数字从原来那里长出来（不重置、不翻倍）。
        // 重启之后的进程先把自己中断前的读数读回来（它没有那段内存）。
        LoadReconnectStatsBefore();
        if (!ReconnectOutage) yield return WaitForReconnectRetention("after the participant returns", false, 25f);
        if (failed) yield break;
        yield return WaitFor("three rendered teammates return on the original floor",
            delegate { return ReadyPlayers(ReconnectDestination) && GhostVisualsReady(); }, 25f);
        if (failed) yield break;
        Check(Math.Abs(TotalDamage() - 60d) < 0.001d && Value<double>(Map("runStats")[2], "damageTaken") >= 0.5d,
            "process restart preserves the authoritative pre-interruption damage and native damage-taken statistics");
        if (role == "A")
        {
            object drop = ReconnectGround(5);
            int copies = 0;
            foreach (object entry in Map("netPickupsById").Values)
                if (Value<int>(entry, "pickupObjectId") == 5) copies++;
            Check(ReconnectChangesFloor ? drop == null && copies == 0
                : drop != null && copies == 1 && Value<int>(drop, "netId") == reconnectGroundId,
                "pending drop replay cannot duplicate the host entity or respawn it on the new floor");
            Check(Map("peers").Count == 3 && Map("participants").Count == 3,
                "a restarted client replaces its endpoint without duplicating a participant");
            if (ReconnectOutage && ReconnectChangesFloor)
            {
                string[] saved = File.ReadAllLines(Path.Combine(root, "C/reconnect-before.tsv"))[1].Split('\t');
                string key = ((Guid)InvokeEquipment("ParticipantForSlot", 2)).ToString("N") + ":"
                    + (int.Parse(saved[6], CultureInfo.InvariantCulture) - 1);
                Check(Map("seenDropKeys").Contains(key) && (int)Map("seenDropKeys")[key] == 0
                    && ReconnectGround(38) == null,
                    "the host rejects a previously unseen old-floor operation instead of spawning it into the new floor");
            }
        }
        if (failed) yield break;
        yield return BossBarrier("reconnect-roster-restored");
        if (ReconnectChangesFloor)
        {
            if (role == "C")
            {
                PlayerController current = GameManager.Instance.PrimaryPlayer;
                current.CurrentGun.HandleAimRotation(current.CenterPosition + Vector2.right * 12f);
                Log("RECOVERY ARRIVAL gunBlocked=" + current.CurrentGun.IsGunBlocked()
                    + " position=" + current.transform.position);
                Vector2 position;
                Check(FindFormationSpot(2, out position), "the recovered shooter has an open native floor cell outside the elevator");
                if (failed) yield break;
                current.WarpToPoint(position, false, true);
            }
            yield return BossBarrier("reconnect-combat-formation");
            yield return YieldUnscaled(0.8f);
        }
        if (ReconnectDowned)
        {
            Check(LifeDown("C") && Value<int>(Map("runStats")[2], "deaths") == 1,
                "all peers retain the original downing until a real rescue completes");
            if (role == "B")
            {
                object remote = Map("remotePlayers")[2];
                Vector2 target = Value<Vector3>(remote, "netPos");
                GameManager.Instance.PrimaryPlayer.WarpToPoint(target + Vector2.right * 0.75f, false, true);
            }
            yield return BossBarrier("reconnect-rescuer-near");
            yield return YieldUnscaled(0.8f);
            HoldRescue("B", true);
            yield return WaitFor("post-restart rescue advances through held native input",
                delegate { return LifeProgress("C") >= 0.5f; }, 10f);
            if (failed) yield break;
            long reconnectFeedback = Field<long>("coopReviveCameraFeedback");
            yield return WaitFor("post-restart rescue is committed once",
                delegate { return !LifeDown("C") && Value<int>(Map("runStats")[1], "revives") == 1; }, 15f);
            if (failed) yield break;
            // R10.1: the same phase the fresh run uses, on a process that was restarted in the middle
            // of the episode - commit, local recovery, then Alive - and the camera feedback stays on
            // the end that owns the body.
            yield return WaitFor("the restarted episode commits as a readable phase", delegate
            {
                object life = Map("coopLives")[2];
                return life != null && (int)Value<byte>(life, "phase") >= 4;
            }, 5f);
            object committed = Map("coopLives")[2];
            Check(committed != null && (int)Value<byte>(committed, "phase") >= 4
                && (int)Value<byte>(committed, "profile") == 3,
                "the restarted rescue commits as a phase the ends can read (phase="
                + (committed == null ? "none" : ((int)Value<byte>(committed, "phase")).ToString())
                + " profile=" + (committed == null ? "none" : ((int)Value<byte>(committed, "profile")).ToString()) + ")");
            Check(role == "C" ? Field<long>("coopReviveCameraFeedback") > reconnectFeedback
                    : Field<long>("coopReviveCameraFeedback") == reconnectFeedback,
                "the restarted rescue's recovery feedback is local to the revived end (role=" + role
                + " own=" + Field<long>("coopReviveCameraFeedback") + " before=" + reconnectFeedback + ")");
            yield return WaitFor("the restarted episode closes in Alive", delegate
            {
                object life = Map("coopLives")[2];
                return life != null && (int)Value<byte>(life, "phase") == 0 && !LifeDown("C")
                    && Value<int>(life, "revivedDeaths") == Value<int>(life, "deaths");
            }, 8f);
            Check(!LifeDown("C"), "the restarted episode ends in Alive on every end");
            HoldRescue("B", false);
            if (role == "C")
            {
                PlayerController current = GameManager.Instance.PrimaryPlayer;
                Check(!Field<bool>("localDowned") && current.healthHaver.GetCurrentHealth() == 1f
                    && !current.healthHaver.PreventAllDamage && current.CurrentInputState == PlayerInputState.AllInput,
                    "rescue after restart restores real health, damage eligibility and native controls");
                current.SetInputOverride("etgm-four-test");
            }
            yield return BossBarrier("reconnect-downed-rescued");
        }
        if (role == "C")
        {
            GameManager.Instance.PrimaryPlayer.PostProcessProjectile += ObserveVisualShot;
            observeVisualFlight = true;
            FireVisualShot();
        }
        yield return WaitFor("the recovered player's new bullet is visible on every process", delegate
        {
            return role == "C" ? observedPlayerShot != null : VisibleTeammateShot(2) != null;
        }, 12f);
        if (failed) yield break;
        yield return YieldUnscaled(0.6f);
        yield return CheckPlayerShotPixels(2);
        yield return Capture("reconnect-new-bullet");
        yield return BossBarrier("reconnect-bullet-visible");
        if (role == "C")
        {
            observeVisualFlight = false;
            GameManager.Instance.PrimaryPlayer.PostProcessProjectile -= ObserveVisualShot;
            if (observedPlayerShot != null) UnityEngine.Object.Destroy(observedPlayerShot.gameObject);
        }
        yield return WaitFor("post-recovery observation bullet retires", delegate
        {
            return role == "C" ? observedPlayerShot == null : VisibleTeammateShot(2) == null;
        }, 12f);
        yield return BossBarrier("reconnect-bullet-ended");
        if (role == "A")
        {
            Vector2 position;
            Check(FindFormationSpot(4, out position), "post-recovery combat has a native floor cell");
            if (failed) yield break;
            ownedCombatTarget = AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid(CombatEnemyGuid), position,
                GameManager.Instance.Dungeon.data.Entrance, false, AIActor.AwakenAnimationType.Default, false);
            ownedCombatTarget.enabled = false;
            if (ownedCombatTarget.behaviorSpeculator != null) ownedCombatTarget.behaviorSpeculator.enabled = false;
            if (ownedCombatTarget.aiShooter != null) ownedCombatTarget.aiShooter.enabled = false;
            ownedCombatTarget.State = AIActor.ActorState.Normal;
            ownedCombatTarget.IsGone = false;
            ownedCombatTarget.healthHaver.SetHealthMaximum(30f);
            ownedCombatTarget.healthHaver.ForceSetCurrentHealth(30f);
            ownedCombatTarget.healthHaver.PreventAllDamage = false;
            ownedCombatTarget.healthHaver.IsVulnerable = true;
            ownedCombatTarget.specRigidbody.enabled = ownedCombatTarget.specRigidbody.CollideWithOthers = true;
            ownedCombatTarget.specRigidbody.Reinitialize();
            ownedCombatTarget.healthHaver.Update();
        }
        yield return WaitFor("new host combat target after recovery", delegate { return FindCombatTarget() != null; }, 15f);
        if (failed) yield break;
        yield return BossBarrier("reconnect-target-ready");
        if (role == "C")
        {
            // 这一枪的判据是"只被接受一次"，不是"这一枪在什么地形下都打得中"：新楼层是**程序生成**的，
            // 夹具的格子级视线检查看不出小道具/电梯边这类非格子碰撞体，实测 `r1-20260917-204050-574`：
            // 子弹从枪口（33.6,64.5）飞了 0.9 单位就没了，而目标在 3.9 单位外、`losBlocked=False`——
            // 伤害自然没发生，判据超时。所以按"**确实没打中**才补一枪"重试，每次射击都记读数：
            // 一旦有伤害发生就立刻停手（多补一枪会让总量变成 72，判据照样判红——"重复接受"依然会被抓到）。
            bool dealt = false;
            for (int attempt = 0; attempt < 3 && !dealt; attempt++)
            {
                AIActor shotTarget = FindCombatTarget();
                if (shotTarget == null) break;
                double before = TotalDamage();
                yield return FireCombatShot(shotTarget, 6f);
                float until = Time.realtimeSinceStartup + 4f;
                while (Time.realtimeSinceStartup < until && Math.Abs(TotalDamage() - before) < 0.001d
                    && Map("pendingEnemyHits").Count == 0) yield return null;
                dealt = Math.Abs(TotalDamage() - before) >= 0.001d || Map("pendingEnemyHits").Count > 0;
                Log("RECOVERY SHOT attempt=" + (attempt + 1) + " dealt=" + (dealt ? 1 : 0)
                    + " total=" + TotalDamage().ToString("F1", CultureInfo.InvariantCulture));
            }
        }
        yield return WaitFor("the recovered client's next shot is accepted exactly once",
            delegate { return Math.Abs(TotalDamage() - 66d) < 0.001d; }, 15f);
        if (failed) yield break;
        if (role == "C")
        {
            yield return WaitFor("post-recovery hit acknowledgement", delegate { return Map("pendingEnemyHits").Count == 0; }, 12f);
            Check(Field<uint>("nextHitSequence") > uint.Parse(
                File.ReadAllLines(Path.Combine(directory, "reconnect-before.tsv"))[1].Split('\t')[5]),
                "post-recovery hit sequencing advances beyond the interrupted process");
        }
        WriteState("reconnect-complete");
        yield return Capture("reconnect-complete");
        yield return BossBarrier("reconnect-complete");
        // P5-29 的四端库存对照：槽位 2 的装备编码在每个端各读一份（见 `WriteReconnectSlot2Evidence`），
        // 由 runner 比对四端是否逐字段一致、以及是否等于 C 中断前写下的角色。放在最后一道屏障之后，
        // 是因为这一格的读数要等四端都恢复完（`reconnect-complete`）才稳定。
        WriteReconnectSlot2Evidence();
        yield return BossBarrier("reconnect-slot2");
    }
}
