# 收口进度 J 轮（2026-10-17 23:30– ）：W7 批次的系统性漏登记

## 结论先说

W7 那 30 个 worktree 里，**凡是写成了驱动的那几张票，一个都没有登记进夹具**，
所以它们**一张都还没真正被测过**。离线编译报的 `exit=0` 是**假的**——
驱动根本没进编译命令行。

这是 W7 批次的中断原因，也是我下面要先修的东西。

## W7 批次实际状态（机械核对，非 workflow 自述）

批次基线：`w7-trunk` @ `5121886`，30 个 worktree（`etgm-w7w01`..`w7w30`），
票↔worktree 对应见 `docs/current/w7-30/plan.json`。

| 结局 | 数 | 明细 |
|---|---:|---|
| 有提交 | 4 | w09/#68 `34008d5`、w13/#72 `f0833bf`、w19/#80 `1e875ad`、w22/#50 `c62cde0` |
| 有半成品未提交 | 6 | w06/#58、w11/#70、w16/#77、w17/#78、w21/#82、w24 |
| 没动 | 19 | 停在 `5121886` |
| 另有提交 | 1 | w23/#61 `fdd2e80` |

workflow journal：`started 45 / result 8 / failed 14`。
**那 14 个 `failed` 不是 agent 出错**——transcript 结尾是
`[Request interrupted by user]`，即 21:39 那次 Ctrl+C 打断。所以「14 个失败」是记账口径，
不是 14 个技术故障。

8 个 result：`#49`（无改动，0/10）、`#52`（无改动，0/8）、`#68`（7/8）、
`#72`（8/8 与 12/12 两次）、`#70`（8/8）、`#80`（16/16）、`#50`（5/5）。
result 里「acceptancePoints satisfied」是**写码 agent 自述**，只作线索，不作证据。

## 系统性缺陷：四处登记，一处没做

`_hpcheck/scan-w7-registration.ps1` 扫出来的（`compileList` = 驱动 .cs 是否在
runner 的 `$inputs` 里；`runnerWhitelist` = 实例 id 是否在 id 数组里；`arena` = 竞技场分派）：

```
w06 gatlinggull-rocket          lines=2020 compileList=0 runnerWhitelist=0 arena=0
w09 metalgearrat-laser-hold     lines=2076 compileList=0 runnerWhitelist=0 arena=0
w11 helicopter-lightning-chain  lines=1980 compileList=0 runnerWhitelist=0 arena=0
w13 circleburst-challenge       lines=1671 compileList=0 runnerWhitelist=0 arena=0
w16 bossintro-bulletking        lines=1805 compileList=0 runnerWhitelist=0 arena=0
w17 bossintro-oldking           lines=2165 compileList=0 runnerWhitelist=0 arena=0
w19 bossintro-gatlinggull       lines=2338 compileList=0 runnerWhitelist=0 arena=0
w21 bossintro-beholster         lines=2520 compileList=0 runnerWhitelist=0 arena=0
--- 对照（登记齐全的旧票）---
dragun-negative-wiggle          compileList=2 runnerWhitelist=3 arena=1
rat-cheese-wedge                compileList=2 runnerWhitelist=3 arena=1
```

**为什么 `exit=0` 骗人**：`_hpcheck/build2.ps1` 的源清单是从该 worktree 自己的
`run_real_play_probe.ps1` 里正则抽 `Join-Path $inputs '<name>'` 得来的。
驱动不在清单里 → 不参与编译 → `w7w19chk exit=0 sources=64 errors=0`，
而 2435 行的驱动**一个字节都没编**：

```
Select-String -Path _hpcheck\ps_w7w19chk.txt -SimpleMatch 'BossIntroGatlingGullInstance.cs'  ->  0 命中
```

**原生会更早就炸**：wrapper 传 `-ProjectileInstance bossintro-gatlinggull
-ProjectileInstanceArena`，而 runner 的守卫
（`run_real_play_probe.ps1:131`）是
`$ProjectileInstance -cnotin @(...30 个已登记 id...)` → 直接
`throw 'The deterministic fixture arena requires an admitted original projectile instance.'`。
**在驱动被调用之前就抛**，所以现象是「wrapper 一跑就 exit 1」，不是驱动内断言失败。

四处登记 = ① 编译清单（`run_real_play_probe.ps1` 的 `$inputs` 与 `Join-Path`）
② runner 白名单（`:118`／`:131`／`:668` **三处** id 数组）
③ 竞技场常量与分派（`RealPlayProjectileInstanceArena.cs`）
④ 驱动 `.cs` + 实例 `.json` + wrapper `.ps1` 三个文件。

## 本轮处置

按「一个 worktree 一个编辑器」派 8 路（每个 worktree 有自己的一份 runner，
**文件不冲突**，符合 [[parallel-fanout-expectation]]）：

| 票 | worktree | 实例 id | 已知缺件 |
|---:|---|---|---|
| #58 | w06 | `gatlinggull-rocket` | wrapper + 实例 json |
| #68 | w09 | `metalgearrat-laser-hold` | 齐全（已提交） |
| #70 | w11 | `helicopter-lightning-chain` | 齐全（未提交） |
| #72 | w13 | `circleburst-challenge` | 齐全（已提交） |
| #77 | w16 | `bossintro-bulletking` | 齐全（未跟踪） |
| #78 | w17 | `bossintro-oldking` | 实例 json + wrapper |
| #80 | w19 | `bossintro-gatlinggull` | 齐全（已提交） |
| #82 | w21 | `bossintro-beholster` | 实例 json + wrapper |

验收口径写死在派单里：**必须 `driverInCompileCmd=true` 且 `errors=0`**，
只看 exit code 不算数。

## 抬头

- 并发：先前 41 个 agent 全部 idle（W7 fan-out 已排空），本轮派 8 路 ≤ 上限 10。
- `verify-fix62b` 要的 `30a0330` 收据已落盘
  （`_hpcheck/fix62-receipt-30a0330/`：`status.txt` 0 字节、
  `diff-fc83e94-30a0330.patch` 10104 字节、driver sha256 `61316095…`），已发回给它。
  #62 本身**已按原生证据判通过并 closed**，这次是补静态复核。

## 下一步

1. 8 路登记回来后，**逐票**核对 `driverInCompileCmd`，再按 W7 顺序原生跑测（一次一票）。
2. #49/#52 没改动（0/10、0/8），需要重新在意实现，不是收口。
3. 收口满 5 张时写总账并同步 Gitea。
