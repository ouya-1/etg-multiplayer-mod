# w6（Robot Past）：set_layer NRE 归零，但窗口被判 WINDOW_OUTSIDE_TEST_CELL

## 窗口

`build/native-621-robot-w6`，候选 `build/EtgMultiplayerMod.dll`（21:49，含 `40931263`），
夹具 `boss-presentation-robot-past-room`（#112），`Seconds=900`。

**最终判定：`FAIL WINDOW_OUTSIDE_TEST_CELL B`，本轮不作为验收证据。**

## 唯一可用的正向读数：`set_layer` NRE 从 41720 降到 0

```
A  GameObject.set_layer NRE = 0
B  GameObject.set_layer NRE = 0
```

对照 w4（`40931263` 提交前，DLL 05:06 vs 修复 09:52）：B 端 41,720 次。
`PastSceneVisual.IsAlive()` 重建（`src/EtgMultiplayerPastScene.cs:926-934`）在这个窗口生效。

这一条只证明「客机 Past view 换层销毁后能重建、不再逐帧抛 NRE」，
**不**证明 Robot Past 表现正确——窗口本身没跑完。

## 为什么被判 WINDOW_OUTSIDE_TEST_CELL

`tests/run_real_play_probe.ps1:907`：`done.txt` 还不存在、`<role>-selected.ok` 已存在时，
立刻调 `Get-ProbeWindowEvidence`；B 端返回 `null`（枚举不到窗口），直接抛错。

```
A  window-layout.json: {"fits":true,"left":0,"right":982,"top":0,"bottom":596,"clientWidth":960,"clientHeight":540}
B  window-layout.json: null
```

这是**测试基础设施的时序问题**：客机窗口在 `-selected.ok` 写出后、首次布局检查前还没被枚举到。
与本票的产品行为无关，但它会让每一轮 Robot Past 窗口都在开局被判失败。

两端 `BOSS-FIXTURE done` 都没写出，`ROBOT-OBSERVE status=` 也没有 ⇒ 无产品判据。

## 用户当轮报告的三条，逐条对读数

| 报告 | 读数 | 结论 |
|---|---|---|
| 客机看不到 boss 血条 | 主机 `BOSS-SEND-NOBAR ... bar=None` 200 条、`bar=MainBar` 16 条 | 主机侧这些对象本身 `bossHealthBar == None`（普通敌人），不是同步丢失 |
| 客机能看到 boss 弹幕 | 客机 `PAST-SCENE rx=180664`、`views=332` | 弹幕走 0x77 通；与血条是两条独立路径 |
| 客机卡在开始任务对话 | 客机已推进到 `client wait ... hp=113 → hp=9`、`replica boss gone frame=24685`、`post-kill hold=420` | 不是对话锁，战斗已结束 |

**血条那条值得继续查**：`MainBar` 只出现 16 次，说明确实有对象带血条。
`UpdateClientBossBars`（`src/EtgMultiplayerBosses.cs:1846`）只在
`(frame.flags & 2) != 0 && actor.healthHaver != null` 时才把 health 加进 `visible`
（`:901`）。客机 `BOSS-ANIM flags=70` 说明 bit1 到了，但 `actor.healthHaver` 是否为 null
本轮无读数——需要下一轮带这条诊断。

## 两端楼层号不一致

```
A  floorCounter=1 currentFloor=1
B  floorCounter=1 currentFloor=2
```

与你截图里左右两端场景完全不同步吻合（左 `最后的人类`，右 `破水管` 存档点）。
B 端 `FLOOR-TRANSITION ... target=fs_robot stage=native-ready ... room=Robot_End_Room
roomInDungeon=True overrides=[etgm-host-past-scene]` 说明客机**本地场景已经切过去了**，
但被产品的 `etgm-host-past-scene`（`src/EtgMultiplayerPastScene.cs:13`）接管呈现。
这是「客机看到的是主机 Past 的远端呈现，不是本地场景」的设计，不是加载失败；
但 `currentFloor` 读数不一致仍是需要解释的点。
