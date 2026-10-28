# #382 霸权币基线包落点：基线带当前落点，已有副本按基线跟位（2026-10-28）

## 结论

#355 只修了 `0x40 MsgCoinSpawn` 重播路径；基线（`0x4B` income/live-coin baseline）路径上同族缺陷仍在，
本票已修并取得修前/修后同夹具原生对照：**修前 FAIL 51/3（三条落点检查），修后 PASS 51/0**。

触发条件：客机的币副本在重播窗口（`CoinSpawnResendWindowSeconds = 20s`）内没跟上主机落点，
之后只能靠基线纠正——后加入、恢复、命名空间轮换，或重播在窗口内全部丢失。修前两处缺陷叠加：

1. `BuildCoinBaseline` 写的是 `coin.position`（`RegisterHostWorldCoin` 记的入世位姿），不是主机币弹开后的当前落点；
2. `ApplyLiveCoinBaseline` 对「已有、已落地、带副本」的币直接 `continue`，基线装进来也不移动错位副本。

## 修改

- `src/EtgMultiplayerCurrency.cs`（提交 `71194087` 与本轮收尾提交）：
  - `BuildCoinBaseline` 改用 `CoinWirePose(coin)`，与重播同源（有显示副本且坐标有限时读实时 transform，否则退回记录位姿）。
  - `ApplyLiveCoinBaseline` 对已有的 grounded 副本调用 `FollowCoinWirePose`，沿用 #355 的守卫：grounded、坐标有限、
    0.25 死区、不在收集动画、本地 `DebrisObject` 已落定；**权威状态、金额、终态、账本一律不动**，不销毁重建副本。
  - `FollowCoinWirePose` 的死区改按「副本现在显示在哪」判断（独立核验发现的同族潜在缺陷）：原写法在本地副本
    还在弹跳时就把记录位姿改成目标、却不移动副本，落地后同一位姿的重播/基线会被死区挡掉，副本永远停在本地落点。
    现在记录位姿照常跟新，副本落地后同一位姿仍能把它拉到位；#355 的重播路径同样受益。
- 测试（提交 `6a307cf0`）：
  - `tests/test_coin_baseline_pose.ps1` + `tests/CoinBaselinePoseTests.cs`：从产品切出 `BuildCoinBaseline` /
    `ApplyLiveCoinBaseline` / `FollowCoinWirePose` / `CoinWirePose`，与真实 `EtgMultiplayerIncome.cs`（账本）一起编译；
    只桩 Unity 表面与副本工厂。输出落 `build/`，不写 `local/`。
  - 原生夹具变体：`ETGM_META382_LATE_BASELINE=1`（wrapper `-LateBaseline`）时 B 端吞掉**已知币**的 0x40 重播
    （首包照常建副本），等主机 20s 重播窗口关闭（23s）后请求一次 income 基线，结果 JSON 记 `droppedResends` 与
    `liveBaselineInstalls` 前后值；analyzer 在变体下另核「确有重播被吞、基线确实装上」，同位置仍由
    `ac1-position-and-form-*` 判。默认路径不变。
  - `tests/run_real_play_probe.ps1`：两份币离线套件列入 offline suite 排除表（由各自 runner 编译，不进探针程序集）。

## 验证

### 离线

| 运行 | 结果 |
|---|---|
| `test_coin_baseline_pose.ps1 -Mutations`（候选源码） | `PASS checks=19 failures=0`；7 个变异全拒：`builder-entry-pose`、`apply-skips-existing-copy`、`no-deadzone`、`moves-bouncing-copy`、`drags-collect-flight`、`no-reinit`、`deadzone-on-recorded-pose`（还原旧死区写法，只被新增的「落地晚于来包的副本仍跟位」拒） |
| 同测试切修前源码（`origin/main` 的 `EtgMultiplayerCurrency.cs`） | `FAIL checks=19 failures=7`：`builder-baseline-carries-current-landing`、`builder-baseline-is-not-entry-pose`、`apply-existing-landed-replica-follows-baseline-pose`、`apply-recorded-pose-follows-baseline`、`apply-collider-reinitialized-after-move`、`apply-dead-zone-jitter-does-not-move`、`apply-copy-that-landed-later-follows-the-same-pose` |
| `test_coin_wire_pose.ps1 -Mutations`（#355 重播路径回归） | `PASS 10/0`，4 个变异全拒（`no-deadzone` 锚点随新死区写法更新） |
| `tools/sync_implementation.ps1 -Action recovery-coin-snapshot`（上一轮，修前/修后同为 80/0） | 无回归；该 80 条不覆盖新行为，只作回归 |
| `test_meta_coin_sweep_options.ps1` / `test_meta_coin_json.ps1` | 67/0、15/0 |
| 探针 `-Mode Compile` | `errors=0`，136 源 |

输入身份以提交为准（见下方提交号）；上表离线结果均在最终源码上重跑。

### 原生双端（同机 UDP，受控标记 BulletMan 原生奖励，`meta-coin-sweep-2p`）

| 运行 | DLL | 结论 | 客机三枚落点 |
|---|---|---|---|
| `native-pre-late1`（变体） | 修前 `9D79067D…`（main `b8a85a9d`） | `FAIL 51/3`：仅 `ac1-position-and-form-1/2/3` | 全部 174.50, 20.06（入世点） |
| `native-fix-late1`（变体） | 中间候选 `07AFF0C8…`（死区改动前） | `PASS 51/0` | 176.75/22.25、175.31/18.88、173.69/18.88 |
| `native-fix-default1`（默认） | 中间候选 `07AFF0C8…` | `PASS 47/0` | 与主机一致 |
| `native-fix2-late1`（变体） | **最终候选 `4151792C…`** | `PASS 51/0` | 176.75/22.25、175.31/18.81、173.69/18.81，与主机逐枚一致 |
| `native-fix2-default1`（默认） | **最终候选 `4151792C…`** | `PASS 47/0` | 176.81/22.31、175.31/18.88、173.69/18.88，与主机一致（#355 重播路径） |

变体运行都满足前提：B 吞掉 99 条 0x40 重播、A 吞 0 条，B 的 `liveBaselineInstalls` 1→2。
修后客机三枚均 `origin=collision` 原生拾取，`META_CURRENCY 3→6`。
analysis SHA256 前缀：修前 `b6a2d19a…`、最终变体 `65568ced…`、最终默认 `59fe8cb9…`。
五次运行正式存档前后哈希一致（`formalSaveChanges=0`），无残留 EtG 进程。

独立静态核验（Opus 只读，不执行命令）：C1–C4 confirmed；fixture 变体门控 confirmed；analyzer 变体检查在**任一**端
报告变体时即加入（比原描述更严）；另指出上面的死区潜在缺陷，已在本轮修复并补测。

## 边界

- 变体用夹具吞重播来**构造**「重播窗口后才装基线」，覆盖的是基线安装路径本身；真实的后加入、断线恢复、
  命名空间轮换三条入口各自的握手没有逐一原生复现。
- 受控标记 BulletMan 奖励，不是自然 Boss 战；不含音频；不证明存档跨重启持久性；同机双端，非四端/Steam。
- 正式插件未部署。
