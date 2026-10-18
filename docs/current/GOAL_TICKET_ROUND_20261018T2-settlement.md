# 票收口 T2 轮 — 结构性夹具血量修复落地；#52 两轴原生跑测退回修正（2026-10-18，用户中途要求暂停）

本轮从 T 轮接续。用户在本轮中途要求「当前的几个完成，就先不跑了，全部先暂停」，「我之后会使用相同的提示词继续任务」。
因此本文件是**暂停点交接**，不是终点。

## 一、本轮票结论

| 票 | 状态 | 关键证据 |
|---|---|---|
| **#52** | **退回修正（第 1 次，票保持 open）** | 冻结身份 754fa90 / DLL `38FC36B6…8140`；Motion 与 Performance 两轴均 exit 1 / FAIL_NATIVE，失败集中在 large 样本（瞄准只动了 7.47°，未达原版 30° 重瞄阈值 → 第二波中心与第一波相同）。票面评论 **5004** |
| #57 | 本轮未收口 | 冻结身份与命令齐备，两轴**未跑**（用户暂停）；无贴纸历史 |
| #59 | 本轮未收口 | 同上；票面唯一评论是 2026-10-16 的边界说明（id 2781），非判定贴纸 |
| #49 | 上一轮已通过关闭 | 本轮未动其结论；但其夹具血量路径已被本轮改动覆盖，读数需重审（见四） |

## 二、本轮落地：结构性夹具血量修复（commit 754fa90）

问题（T 轮实测）：驱动各在 setup 一次性 `SetHealthMaximum(1000f)`，游戏在 session epoch 变更 / 楼层重置 /
合作角色初始化时把角色改回真实 3 血，角色被打倒后逐帧钩子停止，观测窗口提前结束 —— 症状看起来像产品丢包。

改法（先捕获后抬高成为构造性事实）：
- `tests/RealPlayProbe.cs:107` Awake 内 `InstanceCaptureFixtureHealth()`（任何驱动 setup 之前，只捕获不抬高）；
- `tests/RealPlayProbe.cs:214` LateUpdate 逐帧无条件 `InstanceApplyFixtureHealth()`（**不**用 instancePhase 门禁）；
- `tests/RealPlayProbe.cs:644` Finish 内 `if (fixtureHealthArmed) InstanceRestoreFixtureHealth()`；
- `tests/RealPlayProjectileInstance.cs:1397-1405` 新增唯一抬高入口 `RequestFixtureHealth()`；`:1412-1427` apply 先 adopt 再抬高。
- 26 处驱动（25 个 RealPlay*.cs + `BossIntroBlobulordInstance.cs`）的裸抬血全部改走该入口，共 28 个调用点。

独立核验（T10，只读复核 + 隔离 worktree 编译 `CSC_EXIT=0`）：不变量成立、两个已知坑都不存在、
未转换的玩家抬血点 = 0；保留的裸调用全部是被测对象（MineFlayer actor 100、6 处 target 100000）或 finally 还原。

**行为变化（必须记入重审）**：
1. 4 个驱动抬血数值 100f → 1000f：`RealPlayBashelliskPressure.cs`(#33)、`RealPlayProjectileCases.cs`(#23-#29)、
   `RealPlayRedShotgunInstance.cs`(#36)、`RealPlayTeammateProjectileCase.cs`(#23)。
2. 全部 26 处由「只抬 PrimaryPlayer」变为「抬本进程全部 AllPlayers（含后加入的合作角色）并每帧补满」。
3. 证据里的 `fixtureHealth` 数值与共享常量一致；24 个驱动仍写死字面量 1000f（数值相同，未改为常量）。

## 三、#52 两条确认缺陷修复（同 commit）

- 波簇间隔阈值 `Math.Max(1, WaitTicks*2)`=80 → `/2`=20（原值会把两波并成一个 9 发簇，正确实现也被包装脚本拒）；
- 第一波期望中心不再自比自（`bullets[2].direction` → `waves[0].aimAtFire`，即原版 `base.AimDirection` 的只读镜像），
  包装脚本 first 分支同改并补 NaN/未覆盖守卫（`[Math]::Abs(NaN) -gt 0.01` 为 False，不补会静默放行）。

## 四、需要用新夹具行为重审的已通过票

- **A 类（窗口可能曾被倒地截断，最该重审）**：#49 LeadMaiden、#52 BlueShotgun、#57 GatlingGull、#59 MineFlayer、#60 TankTreader、#50/#51 Shotgrub。
- **B 类（抬血口径 100f→1000f）**：#33、#36、#23/#24-#29、#23 TeammateCase。
- **C 类（数值不变，覆盖范围由单人扩到全部玩家且每帧重断言）**：#37/#40/#41/#42/#43/#44/#45/#46/#47/#48、#30/#31、#32、#34/#35、#53-#56、#64/#65、#66/#67、#81。

## 五、下一个会话的接续动作（按此顺序）

1. **修 #52 large 样本的瞄准位移不足**（夹具缺陷：45 s / 4 组下只推动 7.47°，需要 >30°；精确位置在
   `tests/RealPlayBlueShotgunInstance.cs` 的 large 样本 staging 与 `run.aimAfter` 路径）。改完新提交 → 新冻结 → 重跑两轴。
   #52 还剩 2 次退回机会（第 4 次失败即贴「卡住了」）。
2. **#57 / #59 两轴未跑**。命令与参数（T6 已核准入全 True）：
   - `tests\test_gatlinggull_bigshot_death_ring_native.ps1 -ProductPath <冻结DLL> -Out build\issue57-motion-<stamp> -Measurement Motion -Groups 1 -Seconds 20`；Performance 用 `-Groups 8`。
   - `tests\test_mineflayer_seeking_mine_convert_native.ps1 -ProductPath <冻结DLL> -Out build\issue59-motion-<stamp> -Measurement Motion -Groups 2 -Seconds 40`；Performance 用 `-Groups 8`（`-Seconds` 上限 90）。
   - 原生同时只跑一票；跑测期间禁止改 tests/、src/、tools/、BepInEx/plugins。
3. **#37 跑测前必须先修包装脚本**：`tests/test_boomerang_return_native.ps1:74` 读的是顶层 `$peer.rows`，「该字段被
   `tests/RealPlayBoomerangInstance.cs:1579` 填成弹数」，Performance 轴只要真的生成了弹就必然 throw（正确实现必被拒）。
   修法（未动手）：改读逐弹 `$peer.shots[].rows`。
4. **#40 / #41 审计状态**：#41 已完成（4 条确认缺陷 D1-D4，见 `local/ttmp/t14-robotech-audit.md`）；
   #40 审计在暂停时仍在进行，未交付。
5. **A 档 40 张可直接跑测的票**（#37/#40-#48/#51/#52/#56/#57/#59/#60/#66/#67/#81 + #215-#235 枪械）清单见
   `local/ttmp/t8-readiness.md` 与 `local/ttmp/t8_tiers.json`；C 档 21 张卡住票维持原状、不自动恢复。

## 六、冻结身份与产物（本轮保留）

- 源码提交 `754fa90703e9b5858f5f4932e9c51dfc89705334`（=origin/main，已 SYNCED）。
- 候选 DLL `local/issue4-20261018-152631651-e07e91c3/EtgMultiplayerMod.dll`，SHA256 `38FC36B6CE260A29B209E2750CAFAA88088539CA0732ADD7BBC2E0A729698140`，
  manifest 同目录 `result.json`（ok=true / RETAINED / baseline.head=754fa90）。
- 原生证据：`build/issue52-motion-20261018T1535`、`build/issue52-perf-20261018T1535`（各含 case-result.json、native/result.json、native/A/projectile-instance.json）。
- 上一轮 #49 证据 `build/native49p`、`build/native49o` 未动。

## 七、清理

见本轮提交内的 `docs/current/PROJECT_STATUS.md` 同名小节（清理范围、前后占用、未清理项与原因）。

## 八、本轮并发派发（全部已停手）

T1 夹具血量（写）→ 已交付；T2/T3/T4 #52/#57/#59 静态审计（只读）→ 已交付；T5 Gitea 盘点（只读）→ 已交付；
T6 原生前置与准入（隔离 worktree）→ 已交付；T7 抬血点基线盘点（只读）→ 已交付；T8 开放票就绪度分档（只读）→ 已交付；
T9 #52 两条缺陷修复（写）→ 已交付；T10 夹具血量独立复核（核验）→ 已交付；T11 原生跑测 → 只跑了 #52 两轴，其余 4 条按用户暂停未跑；
T12 #37 审计 → 已交付；T13 #40 审计 → 未交付（暂停）；T14 #41 审计 → 已交付。