# #614–#622 第 3 项（真实双端）：启动环境缺陷与绕过（2026-11-08）

## 结论

本轮启动 `boss-presentation-pilot-past-room`（#619 的现役夹具）原生双端窗，
前两次在游戏启动阶段失败、没有产生任何双端读数；定位到启动目录缺 DLL 后显式传
`-GameDirectory`，游戏正常启动并进入 w3 窗口。

这是**运行环境缺陷**，不是产品失败，也不是夹具缺陷。

## 运行记录

| 窗口 | 输出目录 | 结果 |
|---|---|---|
| w1 | `build/native-619-w1` | `status=FAIL` / `failure=STARTUP_NO_FRAME_HEARTBEAT A` |
| w2 | `build/native-619-w2` | 同上，结果逐项一致 |

w1 首次尝试时机器上另有两个 `EtG.exe`（非本会话启动，未擅自停止），runner 主动拒绝并报
`Existing EtG detected; nothing stopped or launched.`——那是**没启动**，不是失败。
清空后重跑得到 w1/w2 两次 `STARTUP_NO_FRAME_HEARTBEAT A`。

## 根因（已定位并绕过）

`build/native-619-w2/A/launch.json` 里的可执行文件是
`G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\.claude\worktrees\EtG.exe`。
该目录只有 `EtG.exe`、`EtG_Data`（指向真实数据的符号链接）、`doorstop_config.ini`、`BepInEx`，
**缺 `UnityPlayer.dll` 与 `winhttp.dll`**：

```
$ ls <game root>/UnityPlayer.dll      -> 22357960 bytes, 存在于真实安装目录
$ ls <game root>/winhttp.dll          -> 25088 bytes,   存在于真实安装目录
$ ls .claude/worktrees/ | grep -iE 'UnityPlayer|winhttp'  -> 无
```

原因是 `tests/run_real_play_probe.ps1:418` 的默认游戏目录：
`$game = if ($GameDirectory) { … } else { Split-Path -Parent $project }`，
即 worktree 的父目录 `.claude/worktrees/`——那里没有这两个 DLL。
夹具包装 `tests/fixtures/boss-presentation-pilot-past-room/run.ps1` **没有传 `-GameDirectory`**，
所以默认落到了那个残缺目录。

**绕过方式**：显式传 `-GameDirectory 'G:\SteamLibrary\steamapps\common\Enter the Gungeon'`。
`build/run-619-with-game-dir.ps1` 就是照夹具参数复刻、只多传这一个参数；
用它跑出的 w3 窗口里 `A/player.log` 正常生成（11869 B）、游戏进程存活，
证明这是环境问题而不是产品问题。

（未改动共享的 `.claude/worktrees/`，也没有改夹具包装脚本本身——
只在本轮的 `build/` 下放了一份带 `-GameDirectory` 的调用脚本。）

## 本轮没做什么

- 没有复制 `UnityPlayer.dll` / `winhttp.dll` 到那块残缺目录，也没有改夹具包装脚本：
  共享的 `.claude/worktrees/` 不属本轮独占，其它会话可能依赖它当前形态。
- 没有因此判定产品有问题，也没有据此勾任何验收。

## 下一步（需要时）

后续跑 Past 窗都用 `build/run-619-with-game-dir.ps1`（或在自己的调用里显式传 `-GameDirectory`）。
在此之前，#614/#615/#616/#619/#620/#621/#622 的第 3 项一律保持未勾。

> 注：#622 的夹具 `boss-presentation-bullet-past-room` 与 #616 的双体窗同样需要这个参数，
> 修好后可一并推进。
