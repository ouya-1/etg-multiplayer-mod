# #355 霸权币客机掉落：落点跟随与原生拾取取证（2026-10-28）

## 结论

缺陷属实，是**产品**缺陷，不是夹具观察问题：客机确实生成了三枚形态完全一致的霸权币副本，
但三枚永远重叠在同一个点上，而主机侧的 claim 校验用本地 pickup 的真实位置、半径 4 单位，
偏差再大就变成用户说的「看得见却捡不到」。

修复已合入候选（`src/EtgMultiplayerCurrency.cs` +51/−5），同一夹具下修前 FAIL 3/47、
修后 PASS 47/47，客机三枚币全部由原生碰撞拾取、`META_CURRENCY 3→6`。

## 根因

`0x40 MsgCoinSpawn`（38 B）只带 `coin.position`，那是 `RegisterHostWorldCoin` 记录的**入世位姿**。
原生 `LootEngine.SpawnCurrency` 给每枚币不同的初速，`DebrisObject.Trigger(vector2.WithZ(startingZForce), startingHeight)`
把它们弹开——实测三枚落点相距 1.5–3.1 单位。客机首包就 `CreateCoinReplica`，之后每 0.6 s 的重播
又被 `HandleCoinSpawn` 的 `if (worldCoins.TryGetValue(coinId, out known)) return;` 直接丢弃，
于是客机的副本永远停在入世点。

修前 native-r26 同帧读数：

| coin | 主机 (A) | 客机 (B) | 客机上报位姿 |
|---|---|---|---|
| 1 | 176.75, 22.25 | 174.50, 20.06 | 174.50, 20.12 |
| 2 | 175.31, 18.81 | 174.50, 20.06 | 174.50, 20.12 |
| 3 | 173.69, 18.81 | 174.50, 20.06 | 174.50, 20.12 |

## 修改

`src/EtgMultiplayerCurrency.cs`

- 新增 `CoinWirePose(coin)`：有显示副本时读它的实时 transform，否则退回记录的位姿；
  `BuildCoinSpawn` 改用它，因此重播带的是「现在在哪」。
- `HandleCoinSpawn` 对已存在的币不再 early-return，改为 `FollowCoinWirePose(known, position)`。
- `FollowCoinWirePose` 的守卫：`phase == CoinPhaseGrounded`、位姿有限、超出 0.25 单位死区、
  不在 `coinFlights` 的收集动画里、本地 `DebrisObject` 已落地（`Static`）。移动后重初始化刚体。
  **权威状态、金额、终态一律不动**，只修落点这项表现与可达性。

## 验证（真机双端，同一夹具 `meta-coin-sweep-2p`）

受控标记 BulletMan 原生奖励（`AIActor.HandleLootPinata` → `LootEngine.SpawnCurrency(..., isMetaCurrency: true)`），
不是自然 Boss 战。

| | 修前 native-r26（`81D5A27A…`） | 修后 native-r25（`3F5582DF…`） |
|---|---|---|
| 分析结论 | `FAIL checks=47 failedOrBlocked=3` | `PASS checks=47 failedOrBlocked=0` |
| 失败项 | `ac1-position-and-form-1/2/3` | — |
| 客机三枚落点 | 全部 (174.50, 20.06) | 176.50/22.25、175.31/18.88、173.69/18.88（与主机逐枚 ≤0.25） |
| 客机拾取 | 3 枚 `origin=collision`，但距离全是 1.24059（站在重叠点上连捡三枚） | 3 枚 `origin=collision`，距离 1.24/1.51/0.97，对应三个不同落点 |
| 客机 `META_CURRENCY` | 3→6 | 3→6 |
| 主机 | `registered=3`、`served=3`、`native=0` | 同 |
| 形态 | — | 两端 `Currency/tk2d/Hologram/TargetAutomaticSprite/Debris` 一致，shader `Brave/Internal/HologramShader`、clip `hbux_base_on` 相同 |

**修前确实是 3/47 只挂三条落点检查**：修前的余额、拾取、撤除都通过，因为夹具把角色走到
「客机币实际所在的那一点」就把三枚一起捡了（三枚距离读数完全相同 1.24059）。所以只看
余额或只看「捡到没有」会得出「本来就没问题」的错结论；本轮判据是
`ac1-position-and-form-{1,2,3}`——**两端同位置**。

### 关于用户原话「客机无」

在 `main@4bf01f49` 上用本夹具**没有复现**「客机完全不掉落」：客机 `create-replica-postfix` 3 次、
`pickupObserved/holoObserved` 全真、截图里可见。能复现并已修的是「客机三枚叠在入世点、
与主机落点相差 1.5–3.1 单位」。用户看到的「没有」可能来自更早的插件版本或另一条掉落路径，
本轮**不声称已复现并解释该原始描述**；自然 Boss 战掉落的复核仍待补。

离线门（全部通过）：

- `tests/test_coin_wire_pose.ps1` — 10 检查 / 0 失败；四个变异（`entry-pose-only`、`no-deadzone`、
  `no-reinit`、`move-collected`）全部被拒。
- `tests/test_meta_coin_json.ps1` — 15/0（`MetaSweepDtoJson` ↔ `TinyJson` 往返）。
- `tests/test_meta_coin_sweep_options.ps1` — 67/0（准入真值表 + 静态接线）。
- `tests/test_coin_claim_recovery.ps1` — 58/0（回归）。

## 四项验收对照

1. **两端同数量、同位置、同形态（含全息）** — 通过。`ac1-target-set-A/B`、`ac1-visible-form-A/B`、
   `ac1-position-and-form-1/2/3` 全 passed；落点容差 0.35、高差 0.125、形态按部件/renderer/shader/clip 比。
2. **客机真实拾取且档案余额增加** — 通过（就本夹具而言）。三枚 `native-pickup-prefix` 均为
   `origin=collision`、`distance ≤ 1.52`、`playerPrimary=True`；`META_CURRENCY 3→6`。
3. **主机对应实体撤除** — 通过。`ac3-observed-before-removal-A/B`、`ac3-corresponding-removal-A/B`、
   `ac3-meta-claim-served` 全 passed；主机 `served=3`。
4. **可独立选择、独立出结果的测试** — 通过。`tests/test_meta_coin_sweep_native.ps1 -Case meta-coin-sweep-2p
   -Mode Native|Analyze|Compile`，保留真实退出码，`-Out` 必须落在候选 `build` 子目录。

## 边界（未证明的部分）

- 受控标记 BulletMan 原生奖励，**不是**自然 Boss 战掉落；自然 `HandleLootPinata` 之外的货币路径未覆盖。
- 不含音频。
- 不证明存档跨重启持久性（`wallet 0→0` 是设计，meta 余额未做重启动验收）。
- 未做外部四人客户端验收；只用同机双端。
- 正式插件未部署，候选测试与正式部署分开记录。
- `FollowCoinWirePose` 在客机本地弹跳未结束时不抢位置，最坏情况下落点跟随最多延迟到该币落地；
  本夹具所有币都在 <2 s 内落地，长时弹跳场景未取证。

## 清理（2026-10-28 收尾）

- 移除两个已合并 worktree：`etgm-355-check-20261028-a`（144 MB，60 个 build 子目录）与
  `.claude/worktrees/agent-adaa87b783d5bcfbe`（126 MB，提交 `3c1e506a` 已在 main 中、无未提交内容），
  连同本地分支 `worktree-agent-adaa87b783d5bcfbe`。合计约 **270 MB**。
- 会话目录 `build/issue355-20261028-133417` 17,882,642 B → 13,893,374 B；删除 35 项共 **3,993,562 B**
  （`editor-sync.index`、`r20-two-file.patch`、`fixture-r1/r2.patch`、`finished-runs-cleanup-plan.json`、
  `finished-runs-inventory.json`、`baseline-check/`、`fixture-r1-check/`、`tmp/`、`native-r1..r26.log`），
  清单见 `cleanup-round-4-items.json`，总账见 `cleanup-round-5.json`。
- **保留**：`evidence/`（20 个文件、2.66 MB，r25 修后与 r26 修前的 analysis/result/frames/events/
  product-trace/截图）、`baseline-product` 与 `fixed-product` 两个候选 DLL 及身份、
  `save-inputs/`（夹具输入）、`fixture-r*-application.json` 与 `native-r*-{launch,receipt,formal-*}.json`、编排脚本。
- **未清理**：`local/` 记为 BLOCKED——本轮没有需要删除的 local 生成物，按规则只能走
  `tools/prune_local.ps1` schema 3 两段式，未执行任何绕过操作。
- 早前三轮已回收 1,064,785,175 B（40 目录）、120,819,549 B、408,718,046 B，合计 437.1 MB → 28.4 MB。

## 证据位置

- 修后：`etgm-355-check-20261028-a/build/issue355-20261028-native-r25/`
  （`meta-coin-analysis.{json,tsv}`、`A|B/meta-coin-result.json`、`A|B/meta-coin-frames.jsonl`、
  `A|B/meta-coin-events.jsonl`、`A|B/meta-coin-visible.png`）。
- 修前负控：同目录 `issue355-20261028-native-r26/`。
- 证据身份：`build/issue355-20261028-133417/native-r25-*.json`、`native-r26-*.json`、
  `baseline-product/EtgMultiplayerMod.dll`（`81D5A27A…`）、`fixed-product/EtgMultiplayerMod.dll`（`3F5582DF…`）。
