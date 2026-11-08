# w11：boss 血条两处修复双端验证通过（2026-11-09）

## 窗口

`build/native-621-robot-w11`，候选含 `9384e06b`（不清空 `m_healthHavers`）
与 `60456708`（bit1 去掉 `HasBeenEngaged`）。夹具 `boss-presentation-robot-past-room`。

## 客机读数（逐条，值变化时打印）

```
1  BOSS-BAR rebuild visible=0 active=0/0/0 reg=0 dereg=0 clear=0 skipNoFlag=0
   ctrl=1/1 go=1 havers=0 bars=1 sprites=1
2  BOSS-BAR rebuild visible=0 active=0/0/0 reg=0 dereg=0 clear=0 skipNoFlag=1
   ctrl=1/1 go=1 havers=0 bars=1 sprites=1
3  BOSS-BAR rebuild visible=1 active=0/0/0 reg=1 dereg=0 clear=0 skipNoFlag=3266
   hp=1195.0/1200.0 alive=1 ctrl=1/1 go=1 havers=1 bars=1 sprites=1
4  BOSS-BAR prune   visible=0 active=1/0/0 reg=1 dereg=1 clear=0 skipNoFlag=3266
   ctrl=1/1 go=1 havers=0 bars=1 sprites=1
```

主机同期：

```
A  BOSS-BAR-HOST id=0 ui=1 active=1 engaged=1 bar=MainBar hp=108.0/1200.0
A  BOSS-BAR-HOST id=0 ui=1 active=1 engaged=1 bar=MainBar hp=4.0/1200.0
```

客机战斗进程：

```
B  client wait boss=1 alive=1 hp=56.0
B  client replica boss gone frame=26805
B  post-kill hold role=B seconds=420
```

## 两处修复各自的证据

**修复一（`9384e06b`，不再清空 `m_healthHavers`）**：
第 3 条里 `havers=1`，而 `clear=0` 全程为 0。
修复前 w9/w10 的 `clear` 会增长、`havers` 反复归零。

**修复二（`60456708`，bit1 去掉 `HasBeenEngaged`）**：
第 4 条 `active=1/0/0` —— 这是 w9、w10 两窗口从未出现过的值。
客机 `flags=70`（`64+4+2`，bit1=1）共 76 帧，说明带血条位的帧确已到达并被接受。

## 窗口最终判定

```
result.json  status=PASS   failure=(空)
A  BOSS-FIXTURE done role=A stage=combat        problem=- elapsed=657.0
B  BOSS-FIXTURE done role=B stage=combat-client problem=- elapsed=657.0
A  BOSS-FIXTURE evidence line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1
B  BOSS-FIXTURE evidence line1Room=1 line2Gather=1 line3IntroCardBar=1 line4Kill=1 all=1
```

这是第一个同时含两处血条修复的完整通过窗口，两端四项夹具判据全部成立。

## 两处修复各自的证据

**修复一（`9384e06b`，不再清空 `m_healthHavers`）**：
第 3 条里 `havers=1`，而 `clear=0` 全程为 0。
修复前 w9/w10 的 `clear` 会增长、`havers` 反复归零。

**修复二（`60456708`，bit1 去掉 `HasBeenEngaged`）**：
第 4 条 `active=1/0/0` —— 这是 w9、w10 两窗口从未出现过的值。
客机 `flags=70`（`64+4+2`，bit1=1）共 76 帧，说明带血条位的帧确已到达并被接受。

## 一个必须写清楚的边界

`active=1` **只被记录到一次**（第 4 条），而那一刻 `havers` 已归 0。
诊断只在「值变化」时打印，所以这条读数**不能证明血条在整个 boss 战期间持续点亮**，
只能证明「它曾经被点亮过」。

要证明持续点亮，需要逐帧记录 `active`（或记录 `active` 为真期间的主机血量跨度）。
已加 `lit=<亮着帧>/<该有帧>`（`a6e67c3e`），窗口 w12 判定。
**本文件不据此宣称「客机全程可见 boss 血条」。**

## 结论

| 命题 | 判定 |
|---|---|
| 产品的每帧路径不再清空原生 `m_healthHavers` | **成立**（`clear=0`、`havers=1`） |
| 客机能收到并接受带 bit1 的 boss 帧 | **成立**（`flags=70` 76 帧、`reg=1`） |
| 客机 `bossController.IsActive` 曾变为真 | **成立**（`active=1/0/0` 一次） |
| 客机在整个 boss 战期间持续显示血条 | **未证**（只有一次采样，需逐帧记录） |

## 边界

- 血条名称、位置、多段血条的视觉细节不在本轮范围。
- 弹幕可见与血条无关（走 0x77 / PAST-SCENE）。
- 静态编译通过不等于原生验收；本文件的结论以 w11 日志读数为准。
