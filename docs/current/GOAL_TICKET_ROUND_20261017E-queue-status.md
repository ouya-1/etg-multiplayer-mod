# 队列 6 票首轮实机全部收口（2026-10-17）

## 一、被测身份（六票共用，未变）

| 项 | 值 |
| --- | --- |
| 候选目录 | `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-batch-int` |
| 候选提交 | `03298eba9a4ebe24996b8097f5a2f002ebe446a3`（工作区干净） |
| 产品 DLL | `631935319FAE897FEF38FBC2B6FEB12FE02F1F571AB8E21FBB6DC32C88C60C53` |
| 产品 DLL 路径 | `local\issue4-20261017-045839877-539ff3e5\EtgMultiplayerMod.dll` |
| 不变式 | `src/` 在 `a330223`→`9e5da04`→`03298eb` 之间**逐字未变**，故上一冻结身份仍有效 |
| 测试运行 | **一次一张**（顺序执行，无并发游戏实例） |

## 二、六票判定（全部「退回修正」，第一次退回；票均保持 open）

| 票 | 状态 | 判定 | 证据指针 | 未覆盖 |
| --- | --- | --- | --- | --- |
| #42 | open | 退回修正 | 评论 3868 + 3887 | 全部关闭条件；`tachyonLaneScans` |
| #43 | open | 退回修正 | 评论 3873 + 3888 + 3890(勘误) | 全部关闭条件 |
| #44 | open | 退回修正 | 评论 3871 | 主客机逐 ID、性能分位 |
| #46 | open | 退回修正 | 评论 3878 + 3885 | 全部关闭条件 |
| #47 | open | 退回修正 | 评论 3875 + 3889 + 3892(勘误) | 全部关闭条件 |
| #48 | open | 退回修正 | 评论 3877 | 主客机逐 ID、性能分位 |

## 三、三条独立根因（互不相同）

1. **#42/#43/#47 —— 净空几何上界**（同一道闸门，系统性）
   arena 40×30、候选原点限中心 ±1 ⇒ 净空硬上界 `≈23.6`（实测 23.592，自报 23.333）。
   三票需求 `32 / 28.833 / 31` **全部越界** ⇒ **构造上不可满足，重跑无意义**。
2. **#44 —— 夹具证据写入器重复字典键**（`"oneFrameLife"` 在 `:1523` 与 `:1538` 各一次）
   ⇒ `Dictionary.Add` 抛 `ArgumentException`，**在 finally 里**，全部检查跑完后才炸 ⇒ 证据全丢。
3. **#46 —— 探针帧心跳未建立**（`STARTUP_NO_FRAME_HEARTBEAT`），**可复现 2/2**；
   但 `player.log` 有 600 帧完整剖面 ⇒ **游戏跑起来了，是外壳层面的失败**，非产品非夹具逻辑。
4. **#48 —— 终局判据未过**：A 侧 42/42 zone 全链路跑通但变体不匹配；B 侧两条客户端失败归因未定。

## 四、`rowsDropped` 缺陷：本轮**一次都没触发**

| 票 | 实测 |
| --- | --- |
| #48 | `rowsDropped=0 frameDrops=0` → True（与「该判据是空的」一致） |
| #44 | `frameDrops=0` → True |
| #42/#43/#47 | **未测**（没走到采样阶段） |

⇒ 该机制**仍是静态确认**，**没有取得运行时触发证据**。详见
`GOAL_TICKET_ROUND_20261017E-rowsdropped-mechanism.md`。

## 五、票据盘点（**注意先前的计数错误**）

先前用 `-ApiPath ".../issues?state=open&limit=300"` 得到 `50`，**那是被静默截断的错误值**。
按 `limit=50` 逐页翻（page1–4 各 50、page5 为 1），实际为：

| 状态 | 数量 |
| --- | --- |
| **open** | **201** |
| closed | 13 |

⇒ 收口进度：**7 / 201**（#36–#48 这一批 + #45）。
⚠️ 上一会话「93 张待办」的记账**同样偏低**，应以 **201** 为准。
教训：任何单次 `limit=N` 的票数都不可信，必须逐页翻到不足一页为止。

## 六、未做 / 未决

- **未裁定** #42/#43/#47 该改哪一侧（放宽需求 vs 扩大 arena）——**需业务决定**。
- **未修**任何夹具（本轮只测不改）。
- **未跑** #36/#37/#41/#45（不在本队列）。
- **#38/#39 未编、未跑、未冻入本批身份**（业务决定）。
- 扫描 workflow 的 **12 个 agent 全部 `unverifiable`**，理由统一为「缺候选 diff/身份回执」；
  该缺口已在 `...rowsdropped-mechanism.md` 第九节补齐（提交号 + 文件哈希）。若需重验，带上该节内容即可。
- 临时产物：`build/nat4*-20261017*`、`build/nat46-retry*`、`build/run-queue.sh`、`build/run-queue` 日志待清。

## 七、补跑：#45（本批身份内、先前未跑）

| 项 | 值 |
| --- | --- |
| 夹具 | `tests/RealPlayInstantRoomInstance.cs`（1975 行，合并新并入） |
| 判定 | **退回修正**（第一次退回） |
| 证据指针 | 评论 **3904** |
| 结果 | `created=0`，A 侧 10 True / 13 False，终局聚合判据 False |
| 关键区分 | **不是 FAIL_ARENA**：`scans=8 positive=14.731 negative=14.000`，场地筹备通过 |
| 归因 | `vfx-harness unavailable: the running prefab carries no DamagedEnemyVFX object` ⇒ 夹具替身未建立 ⇒ 按 #36 口径**不得**记为产品缺陷 |

⇒ 收口进度更新为 **7 / 201**。

## 八、第二批：#36 / #37 / #41（同一冻结身份）

| 票 | 判定 | 证据 | 关键结果 |
| --- | --- | --- | --- |
| #37 | 退回修正 | 评论 3907 | **A 侧 12 True / 0 False**，四项新口径全过（`rowsDropped=138` 不阻断、`endedAt=6 of 6 terminations=0`、`unbound=0 playerIdentified=6 enemyClaimed=0`）；B 侧唯一失败是**夹具读错映射**（读 `remoteProjectileIds`，而客户端复制玩家弹在 `teammateShots`/`localPlayerShots`） |
| #36 | 退回修正 | 评论 3908 | **`instanceSelfSpawned=5 total=5` ⇒ 不是 FAIL_HARNESS**；两类失败：`teleports=6`（4 发，FAIL_SCRIPT_PROFILE）+ 越界 1.9~2.3（FAIL_ARENA，且有 `lane-blocked ... layer=EnemyBulletBlocker`）；⚠️ **未生成 case-result.json** |
| #41 | 退回修正 | 评论 3909 | **载体已能创建 `created=12`**；三项事实全为肯定值（`gunEnteredFire=True` / `prefabNull=False` / `ammoDelta=-2`）；载体 = Yari id 16（3 候选取 quality 最高）；A 侧 11/1、**B 侧 7/0 全绿**；唯一 False 是 `rowsDropped=723 stateDropped=1011 frameDrops=0` 自判 |

**收口进度：11 / 201**（#36 #37 #40 #41 #42 #43 #44 #45 #46 #47 #48，全部「退回修正」，票均保持 open）

## 九、累计的四类夹具/外壳根因（互不相同）

| 类型 | 波及 | 说明 |
| --- | --- | --- |
| **净空几何上界** | #42 #43 #47 | arena 40×30 ⇒ 上界 ≈23.6 < 需求 32 / 28.833 / 31 ⇒ **构造上不可满足，重跑无意义** |
| **重复字典键** | #44（**全仓仅此一处**，脚本核对） | `"oneFrameLife"` 在同一 `ObjectRecord` 内出现两次 ⇒ `Dictionary.Add` 抛异常，且在 `finally` 里 ⇒ 证据全丢 |
| **探针帧心跳未建立** | #46（可复现 2/2） | `STARTUP_NO_FRAME_HEARTBEAT`，但 `player.log` 有 600 帧剖面 ⇒ 游戏跑了，外壳没建成 |
| **写入崩溃 / 读错映射** | #36（无 case-result）· #37（B 侧） | #36：`teleports` 是第一个 FAIL ⇒ `InstanceCheck` 抛在写收据前；#37：B 侧读 `remoteProjectileIds`，与产品实际通道不符 |

## 十、待你裁定（我不擅自定）

1. **#42/#43/#47 该改哪一侧**：放宽需求口径，还是扩大 arena？（几何证明只说明二者不相容）
2. **#41 是否判通过**：产品侧 12 项检查全绿、B 侧 7/7，唯一 False 是夹具自判；
   若把 #37 的「`rowsDropped` 不阻断」同样适用则应通过 —— 但 `stateDropped` 是 #41 独有计数器，你尚未表态。
3. **#37 是否判通过**：A 侧四项全绿，B 侧唯一失败是夹具读错映射。
   按字面「`endedAt` 与 0x77 满足即按事实判通过」可通；但客户端证据本轮**实际上没被真正检验**。
