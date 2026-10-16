# 逐票收尾进度（2026-10-16 暂停点）

本文件是**暂停点的进度落盘**，供后续会话用同一份 Goal 提示词接手。内容只记录事实与指针，不代替票面贴纸。

## 0. 接手须知（与 Goal 原文一致，不新增条件）

- Goal 原文与 ultracode 补充：`docs/current/GOAL_TICKET_SETTLEMENT.md`；补丁位置 `docs/current/NEXT_GOAL.md` 顶部「Goal 补充：必须使用 ultracode 工作流（2026-10-16）」。
- 三态只有：**通过**（关闭票）/ **退回修正**（保持 open，同一票只退回一次）/ **卡住了**（外部条件缺失，保持 open）。
- 业务命令一律用 `C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe -NoProfile`；动 git/Gitea 前清 `GIT_CONFIG_KEY_0` / `GIT_CONFIG_VALUE_0` / `GIT_CONFIG_COUNT`。
- 原生实机同一时间只跑一票；实现与跑测分离；跑前冻结身份（源码提交 / DLL SHA256 / -ProductPath / 全新 build 子目录）。
- 仓库：`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod`；Gitea `http://192.168.5.4:51873/admin/etg-multiplayer-mod`，读写用 `./tools/gitea_api.ps1`。

## 1. 当前基线

- HEAD = origin/main = `95002217ba0001e259243b830f7ccd075a323879`（`feat: 以运行时原版绑定构造回旋弹返还专项 refs #37`），**已同步，无未推送提交**。
- 工作区只有 **#33 的 WIP 三件**未提交（不属于本轮任何票，原字节保留，不要动）：
  `tests/RealPlayBashelliskPressure.cs`、`tests/RealPlayProjectileInstance.cs`、`tests/projectile-instances/bashellisk-side-wave.json`。
  其余未跟踪项为既有 docs/tools 产物。

## 2. 票面状态（截至暂停点，已实时复核）

| 票 | 状态 | 说明 |
| --- | --- | --- |
| #31 BulletKing HomingRing1 | **closed** | 通过，comment 2387；身份 8c3237c9 之前的专项候选 |
| #32 BulletKing CrazySpin1 | **closed** | 通过，comment 2525（2026-10-16 14:25）；结算记录 `build/goal-20261016-receipts/issue32-freeze/settlement.json` |
| #33 Bashellisk SideWave1 | open | WIP 在上表三文件里，本轮未跑，**未结算** |
| #34 Chancebulon BouncingRing1 | open | 未验收；#35 的贴纸明确写了不代其通过 |
| #35 Chancebulon bouncingMouth | **closed** | 通过，comment 2521；`issue35-freeze/` 全套（identity / comment35 / settlement） |
| #36 RedBasicAttack1 散射 | **open** | 已退回修正（唯一一次），comment 2524 + 2527 + 2785 + **2939（本次独立核验，见下）** |
| #37 BoomerangProjectile | **open** | 实现已合入并冻结，**原生两轮均失败**，尚未贴三态 |
| #38 CerebralBoreProjectile | open | 未领取（票面 `planned_not_implemented`，test_id `cerebral-bore-attach`） |
| #39 HelixProjectile / #40 InputGuidedProjectile | open | 未领取 |

- 跳票：#17（按 Goal 明确跳过）。
- 伞票 #4 / #8 / #23 / #25 **不是独立轮次**，只在专项票结果直接改善它们时追加结论。

## 3. 本轮（暂停前）做完的事

### 3.1 #36 退回结论的独立核验 —— 已贴票（comment 2939）

只读核验员从两个角度反驳 2524/2527/2785 的退回定位，**两路反驳均不成立**，故退回维持。核验正文与指针见该评论；关键事实：

- 客机读的是产品自己的 `remoteProjectileIds`（`tests/RealPlayRedShotgunInstance.cs` 读该字段；`src/EtgMultiplayerProjectiles.cs` 声明并只在该文件的副本创建路径写入），不是夹具替身；同一字段在可用的客机运行里确实非空。
- 两条失败检查消费同一个空集；A 端五发真实生成且严格 6° 步长，说明捕获/登记侧真的跑过，缺口在副本创建侧下游。
- 冻结哈希与 `case-result.json` 两端全部一致，无身份矛盾。
- 如实披露：Performance 轮是**未完成的运行**（日志中途截断、无 schedule-end / 无 load-complete-exchange / 两端无 INSTANCE-CHECK），不作为该诊断的佐证；`issue36-freeze/commands.txt` 的 EXIT=129 记录是**过期冻结记录**（哈希仍一致）。

核验来源：`C:\Users\17559\.claude\projects\G--SteamLibrary-steamapps-common-Enter-the-Gungeon-multiplayer-mod\0915d7d3-8f86-497f-93db-c5a5f681fcc6\subagents\workflows\wf_a1f646dc-876\journal.jsonl`。

### 3.2 #37 实现合入 + 冻结 + 原生跑测 —— 跑测失败，**根因在夹具**

- 实现提交：`95002217ba0001e259243b830f7ccd075a323879`（`refs #37`，无关闭关键字）。新增/改动：`tests/RealPlayBoomerangInstance.cs`、`tests/test_boomerang_return_native.ps1`、`tests/test_boomerang_return_options.ps1`、`tests/projectile-instances/boomerang-return.json`、`tests/RealPlayProjectileInstanceArena.cs`、`tests/run_real_play_probe.ps1`、`tests/RealPlayProbe.cs`（4 增 1 删）。
- 冻结身份：`build/goal-20261016-receipts/issue37-freeze/identity.json`
  - snapshot `G:\SteamLibrary\steamapps\common\Enter the Gungeon\etgm-native-candidate-95002217-20261016-223837`
  - ProductPath `...\multiplayer_mod\local\issue4-20261016-223820255-4abb78b8\EtgMultiplayerMod.dll`
  - DLL SHA256 `B9ADD4D1772669E43E3E58DA030F6E01299831B62B842F31FD7ABE04FCEEE5CF`（manifest `46BEEF69…`，304 源 compiled / RETAINED）
- 两条命令（各执行一次，verbatim 存 `issue37-freeze/cmd1-motion.command.txt`、`cmd2-performance.command.txt`）：
  ```
  pwsh -NoProfile -File tests/test_boomerang_return_native.ps1 -Measurement Motion -Throws 6 -Seconds 20 -ProductPath <冻结DLL> -Out <snapshot>\build\issue37-round1-20261016-223837-motion
  pwsh -NoProfile -File tests/test_boomerang_return_native.ps1 -Measurement Performance -Throws 6 -Seconds 20 -ProductPath <冻结DLL> -Out <snapshot>\build\issue37-round1-20261016-223837-performance
  ```
  工作目录 = 冻结 snapshot。
- 结果：**两轮都 exit=1 / childExit=1**，`case-result.json` `status=FAIL_NATIVE`。
  - Motion：`REJECTED FRAME_HEARTBEAT_STALLED A`（stdout 原始行见 `cmd1-motion.stdout.txt`）
  - Performance：`REJECTED FRAME_HEARTBEAT_STALLED B`
- 原始指针：`issue37-freeze/cmd1-motion.{exit,stdout,stderr,times}.txt`、`cmd2-performance.{…}.txt`、两棵 `native/` 树、`case-result.json`。
- 注意：`issue37-freeze/cmd1-motion.attempt0-harness-abort.*` 是**包装器调用被拒**（`A positional parameter cannot be found that accepts argument 'the'`，0.4 s，未启动游戏）的记录，不算一次原生跑测。

### 3.3 已定位的根因（夹具侧，两条独立线均指向它）

`tests/RealPlayProjectileCases.cs` 里 `projectileCaseFrames` 声明为**无初始化**字段，只有**旧 `-ProjectileCase` 驱动**和 BulletKing / CrazySpin / Chancebulon / BashelliskPressure / TeammateProjectileCase 这些入口会分配它；**共享的 projectile-INSTANCE 路径（RedShotgun、Boomerang 都走它）从不分配**，却调用了 `BeginProjectileCasePhase(...)`。于是 `ObserveProjectileCaseFrame` 每帧解引用空列表抛 NullReferenceException；而它在 `tests/RealPlayProbe.cs` 的 `LateUpdate` 里排在 `ObserveProjectileInstanceFrame()` 和心跳写入**之前**，所以第一帧异常就把 LateUpdate 的余下部分永久打断：

- 逐帧实例观察器（含客机副本观察）整段不再运行；
- 逐帧轨迹序列只剩表头（`projectile-instance-frames.tsv` 只有 1 行）；
- `frame-heartbeat.txt` 停止刷新 → 跑测器 20 s 判 `FRAME_HEARTBEAT_STALLED`；
- `frame-times.tsv` 仍在增长（写在异常点之前）。

四端实测对照：`issues36 A/B` 与 `37m A/B` 的 `player.log` 里 NRE 堆栈**全部**是
`RealPlayProbe.ObserveProjectileCaseFrame` ← `RealPlayProbe.LateUpdate`，#36 A 5254 次、B 5101 次，#37m A 1225 次、B 1231 次。心跳冻结时刻与各自 phase 2 入口同刻。

**这一根因同时推翻我先前在 #36 上贴出的 2785 里的机理读法**：原始事件表显示 A 端五发**真的飞了**并在 0.94–4.08 s 因真实瓦片命中终止（`native_termination` ord2 HitRigidbody tick=56 axis=0.93；ord0/1/3/4 HitTile tick=195/201/222/239，axis 6.49/5.05/1.79/−0.15），不是 2785 所写的「生成帧即被阻挡终止、initialTick=0/firstTick=0/lastTick=0」——那个读法来自被 NRE 打断的逐帧序列（本身只剩表头），**必须更正**。

独立反驳核验：工作流 `wf_a901398c-701`（两名只读核验员，CODE PATH / RAW EVIDENCE 两个视角）。

## 4. 暂停点的未决事项（接手后从这里继续）

1. **更正 #36 票面 2785 的机理读法**（不是撤回退回结论；退回本身由于客机 0 副本**证据不足**也需重新表述为「夹具缺陷导致本轮不构成产品判定」），并说明客机 0 副本的成因尚未由本轮证据确定。
2. **修夹具**：让共享 instance 路径分配/清空 `projectileCaseFrames`（或把 `ObserveProjectileCaseFrame` 对空列表做安全处理并把心跳移到不受其影响的位置），**新开候选提交**（`refs #36 refs #37`，无关闭关键字），再各自重跑原命令。
   - #36：这是**唯一一次**退回，第二次仍不通过即转「卡住了」，写两点失败与需用户决策项。
   - #37：原生尚未得出任何产品结论。
3. 之后继续升序领取 #38（`cerebral-bore-attach`），再到 #39、#40；伞票 #4/#8/#23/#25 不单独成轮；#17 跳过。
4. 每关闭 5 张票：把票号、状态、被测身份、证据指针、未覆盖项写入 docs/current 并同步 Gitea。

## 5. 本暂停点未做/未覆盖

- #37 未有原生结论；#36 未有产品结论；#33/#34/#38/#39/#40 未跑。
- 本轮所有原生均在同一台机器双端，不构成跨机网络独立性证据。
- `local/` 未动（未用 `tools/prune_local.ps1`）；`identity.json` 未改；冻结源与 DLL 未改。
- 无新增长期未清理产物：本轮新增仅 `build/goal-20261016-receipts/` 下的回执/证据与冻结 snapshot 内的 build 子目录。

## 6. 根因的对照证据（暂停点补录，可独立复核）

同一提交 `8c3237c9` 的 #35 运行（Chancebulon 入口，**自己分配了** `projectileCaseFrames`）四个 peer：
`build/…/etgm-native-candidate-8c3237c9-20261016-215934/build/issue35-round1-20261016-215934-{motion,performance}/native/{A,B}/player.log` → `NullReferenceException` 计数 **0/0/0/0**，两轮均 EXIT=0 并已通过结算。

同一提交走共享 instance 路径的 #36：四个 peer 计数 **5254 / 5101**（Motion），两处心跳冻结于 phase 2 入口同刻。
`95002217` 的 #37：**1225 / 1231**（Motion）、**1182 / 1201**（Performance）。

即：**是否有入口自己分配该列表**，与是否出现 NRE、是否被心跳判停、是否能跑完，完全一致。这排除了「产品/环境偶发」的解释。

另：`build/goal-20261016-receipts/issue32-freeze/evidence-motion/{A,B}` 等 #32 证据目录是**裁剪后的保留集**（只留 crazyspin-*/frame-times/projectile-instance/floor1.png），不含 `player.log`，故不能用它比对 NRE；但 #32 的 8 项检查 0 失败、`crazyspin-frames.tsv` 681 行、frame-times 到 frame 5512，是完整跑完的运行。

## 7. 冻结身份的现时可用性（暂停点核对）

- **#36 freeze**（`build/goal-20261016-receipts/issue36-freeze/identity.json`，commit `8c3237c9`，DLL `7AC4F91D…527A492` 现算一致）：
  `tests/RealPlayRedShotgunInstance.cs`、`tests/test_red_shotgun_spread_native.ps1`、`tests/projectile-instances/red-shotgun-spread.json` **主工作区现仍与冻结哈希一致**；
  `tests/run_real_play_probe.ps1` 与 `tests/RealPlayProjectileInstance.cs` 在主工作区**已变**（前者随 #37 提交 `95002217`，后者是 #33 的未提交 WIP）。
  → **重跑必须在冻结 snapshot `etgm-native-candidate-8c3237c9-20261016-215934` 内进行**，那里是原字节；主工作区不得当作该身份。
- **#37 freeze**（`issue37-freeze/identity.json`，commit `95002217`，DLL `B9ADD4D1…EEE5CF`）：snapshot `etgm-native-candidate-95002217-20261016-223837` 检出 `95002217`、无本地改动、无 `build/` 残留（跑测前），7 个输入哈希已逐一登记。
- 两个 snapshot 均**未改动**，只在其 `build/` 下新增了跑测输出。

## 8. 暂停点新增的两张票面贴纸（2026-10-16 23:1x）

- **#36 comment 2940**（更正贴纸，**不改退回本身**，票仍 open）：
  撤回 2785 中「A 端五发在生成帧被 `EnemyBulletBlocker` 阻挡、没有飞出」的机理读法，以及 2939 第一节「观察窗口完整 / 两条失败检查消费同一空集」的相应说法。
  依据收窄为：`native/B` 副本为空（`bullets=0`、`replicas=[]`），但客机副本观察器因夹具缺陷在 phase 2 全程未运行，故该空集**不能**判为产品未复制——本轮对产品侧**不构成判定**。
  文件：`build/goal-20261016-receipts/issue36-comment-correction.md`。
- **#37 三态文本已草拟**（未贴，等独立核验回来定稿）：`build/goal-20261016-receipts/issue37-freeze/comment37-DRAFT.md`，判定为**卡住了**（外部条件缺失：当前冻结身份下无法取得产品判定）。

## 9. 暂停点仍需用户决策的一点

#37 与 #36 走**同一条**共享 instance 观察路径、受**同一**夹具缺陷影响（`tests/RealPlayProjectileCases.cs` 的 `projectileCaseFrames` 在共享 instance 路径未分配，却由 `BeginProjectileRun` 之外的 `BeginProjectileCasePhase` 触发解引用）。

- 修复方式（分配/清空该列表，或让 `ObserveProjectileCaseFrame` 判空并使心跳不受其影响）属「恢复既有观察面」还是「扩大改动范围」，**由用户定**。
- 若同意修：另开候选提交（`refs #36 refs #37`，无关闭关键字）→ 各自按原票原命令重跑。
  **注意**：#36 的退回只有**一次**机会，第二次仍不通过即按 Goal 转「卡住了」并写两点失败与决策项。

## 10. 接手第一步建议

1. 读 `build/goal-20261016-receipts/issue37-freeze/comment37-DRAFT.md` 与 `issue36-comment-correction.md`，与本文件第 4/9 节对齐。
2. 确认用户对「是否修共享夹具」的决定；同意即修夹具 → 新候选 → 重跑 #37 两条命令（原生位空闲，同时只跑一票）→ 独立核验 → 贴 #37 三态。
3. #36 同法，但只剩最后一次退回机会。
4. 之后升序领 #38（`cerebral-bore-attach`）→ #39 → #40。
