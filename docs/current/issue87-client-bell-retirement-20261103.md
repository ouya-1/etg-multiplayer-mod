# #87 Mine Flayer：客机铃铛退役判据被一个恒真的截止计数卡死（2026-11-03）

关联 [#87](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/87)。

## 缺陷

客机判据 `client bell replicas retired` 是两者的与：

```
residual == 0  &&  mineflayerClientBellRemovalMisses == 0
```

而 `mineflayerClientBellRemovalMisses` 在「铃铛被移除的那一帧 − **阶段起点**帧
> `ReplicaDeadlineFrames * 8`（=120×8=960）」时自增。壳牌游戏阶段本身跑
`MineflayerRoundSeconds = 30 s`（≈1800 帧），客机侧还等 `+6 s`、再加 3 秒收尾窗。
也就是说，铃铛被正常移除时，距阶段起点**必然**超过 960 帧 —— 这个计数器在自然轮里对
每一只铃铛都触发，携带不了任何产品信息。

实测两个既有窗口（`native1`、`native4`）读数完全一致：

```
replicas=18 residual=0 deadlineMisses=18   passed=false
```

18 只铃铛**全部已退役**（`residual=0`），却因为 18 次全命中那个恒真阈值而被判失败。

## 修法

判据只保留 `residual == 0`，即「客机有没有留下没被清掉的复制体」——这才是这条判据
要问的事。存活时长改为读数发布（`lifetimeFrames`），不参与判定。计数器字段删除。

## 窗口 `i87-mf2-20261103-235413`

候选 `local/issue4-20261103-225639052-45caaf90`（`stage=compiled`，构建于 `head=af0a4278`），
两个真实 `EtG.exe`，`-Seconds 120 -Repeats 1 -Observation Motion`。

```
A: status=FAIL_HARNESS（early 轮超时，既有缺口）
B: status=PASS  checks=6  false=0
   client bell replicas retired | replicas=18 residual=0 lifetimeFrames=1122..1728
analyzer: checks=28  incomplete=1
```

`lifetimeFrames=1122..1728` 全部 **大于 960**，实测坐实了「旧阈值在正常轮次必然触发」这一判断。

## 没有洗掉的部分

主机 `early` 轮整轮仍不返回 `Finished`（`MINEFLAYER-ROUND kind=early … end=-1`），
导致 `host correct-bell hit drove Reappear=False` 与 `early round left Gone sooner than the
natural round`（两轮 `goneFrames` 取到同一个 901）。这是上一轮已判定「两轮无进展、停手」的
同一缺口，本轮未动，`#87` 仍不勾。

独立核验（Opus）：`confirmed`，四项逐条成立；结论为「删除的这个条件在 18 只全部退役时
仍然为真，因此它什么都没检测到，不可能把真实失败变成通过」。

## 清理

窗口 `i87-mf-20261103-235114`（首个跑通窗）与 `i87-mf2-20261103-235413` 已删除。
