# #456 R1/R2 原生窗口：量具已补，但窗口没跑到 roster 阶段（2026-11-06）

关联 [#456](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/456)、
PR [#460](http://192.168.5.4:51873/admin/etg-multiplayer-mod/pulls/460)。

**结论先说：R1/R2 仍未取得读数。** 本轮只补上了量具，原生窗口没有跑到 roster 阶段。
票面仍是 2/4（C1/C2），不改。

## 一、这轮做完了什么

1. **量具**（已提交 `2150b17d`）：`tests/RealPlayEnemyRoster.cs` 加 `stun=秒` 选项，
   驻留 1/4 处调原生 `BehaviorSpeculator.Stun(duration, true)`；两端只读私有的
   `m_extantStunVFX`（`decompiled/BehaviorSpeculator.cs:58`，由 `UpdateStunVFX` `:361-372` 退休）。
   夹具不建环、不碰计时器、不改副本。
2. **名单** `tests/fixtures/enemy-roster/roster-456-stun.tsv`：GunNut
   （`ec8ea75b…`，`maximumHealth=100`、`bossHealthBar=0`、`ImmuneToAllEffects=0`），
   `stun=6;dwell=14`。
3. **候选构建**：#456 的候选（PR 460，`5fbeb3fd`）在独立 worktree
   `etgm-456-cand` 里构建通过（389 源、0 错误）。

## 二、窗口为什么没跑到

跑了三轮，都是同一类问题：

| 轮 | 结果 |
|---|---|
| `roster456-stun`（首次） | 忘了 `-FullRun`：roster 根本不在这条路径上，跑完 2 层就退出 |
| `roster456-stun`（加了 `-FullRun`） | `FullRun` 要求 `-FloorCount 5`，参数互斥被 runner 拒掉 |
| `roster456-stun`（`-FullRun -FloorCount 5`） | 跑到第 2 层，日志里**没有任何 `ROSTER` 行**；最终 `PROBE_FAILED A: FAIL combat progression incomplete; FAIL System.TimeoutException: FullRun walk to roll launch` |

第三轮的关键事实：第 1 层 `READY native floor 1`（t=47.12）之后直接进战斗，
`floor == 1 && EnemyRosterRequested` 那个分支**没有进**。

我已经核对过、可以排除的：

- 代码确实在编译输入里（`build/roster456-stun/inputs/RealPlayFloorProgressionInstance.cs`
  有 `if (floor == 1 && EnemyRosterRequested)`，`inputs/RealPlayEnemyRoster.cs` 有本轮的 `stun` 改动）；
- runner 启动子进程用的是普通 `Start-Process`，没有 `-UseNewEnvironment`；
- 启动脚本里 `$env:ETGM_PROBE_ENEMY_ROSTER` 确实被设上了（日志第一行回显了路径）。

**尚未排除的**：环境变量有没有真的到达 `EtG.exe` 进程。本轮没有做进程内的回显，
所以不能断言是哪一环节断的——**这一条留作下一轮的第一个检查点**，不猜。

## 三、这一轮不能声称的东西

- R1（主机正常命中生成星环、两端同归属/数量/资源/位置）：**未取到**。
- R2（计时结束/死亡/换层/会话复位、客机本地命中对照）：**未取到**。
- 「量具可用」本身也只是**编译级**证据（`COMPILE_OK`），不是原生读数。

## 四、下一轮的第一步

在 `RunEnemyRoster()` 入口加一行无条件回显
（`ROSTER-GATE requested=0/1 path=…`），先确认进程内到底读没读到环境变量；
若没读到，再往上传（启动脚本 → runner → 子进程）。不先修这个，再跑多少轮都到不了 roster。

窗口产物 `build/roster456-stun` 保留到诊断完成；候选 worktree `etgm-456-cand` 保留。
