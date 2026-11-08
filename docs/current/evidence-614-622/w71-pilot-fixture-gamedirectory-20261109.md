# w71：Pilot 夹具缺 GameDirectory，窗口根本起不来（2026-11-09）

## 现象

启动即失败：

```
OWNED A PID=34136
REJECTED STARTUP_NO_FRAME_HEARTBEAT A
```

`A/player.log` 完全没有生成，`frame-heartbeat.txt` 也不存在。

## 根因

`build/native-619-w71/A/launch.json` 里的可执行文件路径是：

```json
"executable": "...\\multiplayer_mod\\.claude\\worktrees\\EtG.exe"
```

`.claude/worktrees/` 里没有游戏，进程根本没起来。
`tests/run_real_play_probe.ps1` 在没收到 `-GameDirectory` 时会把可执行文件
解析成 worktree 的父目录，而
`tests/fixtures/boss-presentation-pilot-past-room/run.ps1` 的参数字典里
**根本没有 `GameDirectory` 这一项**。

robot 夹具此前踩过同一个坑（`09ceed4a` 修的，症状是
`exit=-1073741515` = `0xC0000135`），pilot 这份漏了。

## 修法（`2936c297`）

在 pilot 夹具的参数字典里补：

```powershell
GameDirectory = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon'
```

修复后同一窗口重跑，`launch.json` 的 `executable` 变成：

```json
"executable": "G:\\SteamLibrary\\steamapps\\common\\Enter the Gungeon\\EtG.exe"
```

两端进程正常起来（A 日志 531 KB 时仍在写），窗口进入观察期。

## 边界

- 这是测试夹具缺陷，与产品无关。
- 本文件只证明「窗口能起来」，不构成任何产品验收。
- `STARTUP_NO_FRAME_HEARTBEAT` 这个判据本身是对的：它确实抓到了「进程没起」。
