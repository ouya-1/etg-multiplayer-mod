# 收口进度 L 轮（2026-10-18 01:20 – 02:30）

用户指令链：先「不要派发新的 issues，收个尾」→ 收尾途中报了两件事
（boss 测试新要求、**客机不播 boss 动画且画面冻结**）→ 「关掉的 boss 票拉回来重跑」
→ 「记录下来，然后收尾，我要换新会话」。

**本轮未新增任何「通过」。** 新收口 4 张票，全部**退回修正**；重开 4 张票准备重跑。

---

## 一、本轮收口的四张票（全部退回修正）

| 票 | 实例 | 被测身份（HEAD） | 原生结果 | 判定 |
|---:|---|---|---|---|
| #70 | `helicopter-lightning-chain` | `9c959df3c6b302cefa6362701118754e50be0d7b` | A 侧 53 条断言 False | **退回修正** |
| #78 | `bossintro-oldking` | `61f1a374063d851f8777cf5754e3f1295ea49192` | `TimeoutException: oldking-intro-done` | **退回修正** |
| #80 | `bossintro-gatlinggull` | `6103e3d55d07c0e052bb6da2eceefd3b1c38c0e5` | `FAIL_HARNESS` 角色发现全灭 | **退回修正** |
| #82 | `bossintro-beholster` | `9550f42877af689c9d1f8edeb85bca8a3236248b` | `TimeoutException: beholster-intro-done` | **退回修正** |

四票产品身份相同（同一冻结 DLL）：
`EtgMultiplayerMod.dll` SHA256 `73828BD785B9DEA8290179C505A4B8BF80760067C208C0D14E4A2FEC545FAC30`，
`productSourceCommit 4d05422341476a75d0aeb92b2f36847719315422`。

**证据指针**（Gitea 评论时间戳，全部为 2026-10-17 UTC）：

| 票 | 评论 | 内容 |
|---:|---|---|
| #70 | 18:09:03 | 退回修正收据 |
| #70 | **18:11:09** | **更正**（我自己的一条转写错误 + 一条推论被复核推翻） |
| #78 | 18:09:04 | 退回修正收据 |
| #80 | 18:14:05 | 退回修正收据 |
| #82 | 18:21:04 | 退回修正收据 |

标签统一 `待验收 / 证据与范围 / 部分覆盖`（= 退回修正；仓里没有「退回修正」这个标签）。

### #70：夹具侧，三条证据（**其中一条已撤回**）

A 侧 2242 条断言里 **53 条 False**，B 侧 19 条全 True。分布：
25 条 reset counter / 9 条 sign flipped / 6 条 true position / 6 条 lateral /
3 条 turn guard / 4 条根节点 sign+turn。

**成立的两条**：
1. **根节点 `turn` 断言与驱动自己的生成日志矛盾**：生成行 `turn=4`，断言读到 `observed 0`。
2. **`trueResidualWorst` 与逐条 residual 断言矛盾**：`:161` 声明字段、**唯一赋值在 `:528` 写死 `0f`**，
   `:1416-1417` 用它算 worst → 恒为 0；而 `:1682-1686` 的断言在**另一个局部变量**里现算 → 报 77/78。

**撤回的一条**：我原先主张 lateral 的 50.7 对应约 57–63 单位逐帧位移。
复核给出反例，我确认成立：父节点 `(30.5,46.5)`、子节点 `(30.2119,45.7426)`，
**实际间距只有 0.81**；真正的缺陷是 `expectedTrue` 存了**局部坐标**、**没加父节点世界位置**。
**该推论撤回。**

**另修正一处我自己的转写错误**：我把 chain 2/3 的 sign 写反了
（实际 chain 2 `sign=-1`、chain 3 `sign=1`）。sign 列生成时是对的，矛盾只在 `turn` 列。

**未定项**：A 侧 `hostIds` 135 vs B 侧 131、差集 `[124,129,131,132]`，**无法判定**是漏发还是截断；
「采样窗口与 round 错配」这一解释复核判 UNVERIFIABLE，已撤回；「53 条全为夹具侧」这个更强的说法
复核判不成立，**不予宣称**。

### #78 / #82：同一处夹具缺陷（barrier 落在 `role=="A"` 块内）

- #78 `BossIntroOldKingInstance.cs:1050` 的 `Barrier("oldking-intro-done")`
  在 `:1040` 的 `if (role == "A")` 块内。
- #82 `BossIntroBeholsterInstance.cs` 的 `:1542/:1546/:1549` **三处**都在 `:1537` 的 A-only 块内。

`RealPlayProbe.cs:502-510` 的 `Barrier` 语义：**先写自己这侧 `<role>-<label>.ok`，
再等全部 peer 的文件，超时 150 秒**。B 侧不执行 → A 侧必然等满 150 秒。

**机械判据（两份都吻合）**：
- 盘上 `.ok`：成对的 barrier 都有 A/B 两个文件，**唯独出问题的那条只有 A 侧**。
- 时间线：#78 `47.41 WAIT → 197.42 FAIL`；#82 `43.14 WAIT → 193.15 FAIL`，均 **150.01 秒**。

**#78 的关键旁证**：A 侧超时前已跑完并截图成功三阶段（intro-running / intro-complete / boss-attack，
四张 PNG 全 `landed=True`）——**被测的原生表现本身跑通了，卡住的只是收尾同步**。
#82 因卡在第一个 barrier，后续断言与证据写入从未执行，**不能对 Beholster 表现给任何结论**。

### #80：夹具侧，角色发现谓词全灭（**与本族 barrier 缺陷相互独立**）

失败更早，**根本没走到 barrier**：

| 计数 | 值 |
|---|---:|
| `bankScanned` | 257 |
| `bankNoIntro` | **256** |
| `bankNoResources` | **1** |
| `bankMatches` | **0** |

全库只有 **1** 个 prefab 带 `GatlingGullIntroDoer`，被 `:1142-1147` 的 **11 子句合并门禁**拒掉。
探针从未生成 GatlingGull（`GULL` 日志计数 **0**）。

**扫描结论**：`:1142-1147` 把 11 个独立谓词塌进一个 `noResources++` 计数器，
**没有逐子句计数、没有位掩码、没有记录被拒条目的名字或 GUID** →
**重跑必然复现同一个不透明数字**。这一条**已证实**（不是猜测）。

**排除了 `gullAnimator != null` 这条子句**：`decompiled/GatlingGullIntroDoer.cs:232-237`
显示该字段**只在 `== null` 分支里被创建**（`gull_placeholder` 就在那儿生成），
prefab 设计上就是 null，本来就通过。**具体哪条失败 = UNDETERMINED**，不予猜测。

**兄弟票对照**：#77（Bullet King）用**按 GUID 直接解析**（`EnemyDatabase.GetOrLoadByGuid`，
`decompiled/EnemyDatabase.cs:82` 存在）；#82 虽用扫描但**不按资源做门禁**、且**绑定并断言 GUID 身份**。

---

## 二、我此前关掉的 Boss 主题票：重开 4 张（用户指定）

**事实厘清**：严格叫「[Boss表现]」的票（**#77–#121**）**一张都没被关闭过**，全部仍是 open。
我关闭过、主题属 Boss 的是 6 张；用户指定**只重跑其中 4 张**：

| 票 | 主题 | 原关闭时间 | 处置 |
|---:|---|---|---|
| #75 | Boss Door Mimic / Puke1 / PulseBullet | 10-17 10:50 | **已重开为 open**，待重跑 |
| #76 | Boss Door Mimic / Puke1 / SnakeBullet | 10-17 10:51 | **已重开为 open**，待重跑 |
| #62 | Resourceful Rat / CheeseWheel1 | 10-17 14:52 | **已重开为 open**，待重跑 |
| #63 | Resourceful Rat / CheeseWheel1 三波四壁 | 10-17 15:12 | **已重开为 open**，待重跑 |
| #31 | Bullet King / HomingRing1 | 10-16 14:18 | 用户明确**不动** |
| #32 | Bullet King / CrazySpin1 | 10-16 14:25 | 用户明确**不动** |

**顺带纠正我自己的一个流程疏漏**：#62 此前被标成「卡住了」却**没有重开**，
而规则要求「卡住了」必须保持 open。本次重开已一并修正。

**重跑手段已就位（工作区均干净）**：

| 票 | worktree | wrapper | HEAD |
|---:|---|---|---|
| #75/#76 | `etgm-w1-75-76` | `test_doormimic_puke_pulse_native.ps1`、`test_doormimic_puke_snake_native.ps1` | `56bd89d` |
| #62/#63 | `etgm-w1-61-63-integ2` | `test_rat_cheese_wheel_burst_native.ps1`、`test_rat_cheese_wheel_pattern_native.ps1` | `adb29e1` |

**本轮未跑**（用户要求收尾）。下一轮直接在这两个 worktree 上依次跑，实机一次一票。

---

## 三、【最重要】客机不播 boss 动画且画面冻结（用户实机确认）

**用户原话**：「目前客机是完全不会播放boss动画的，画面也是卡住的」。
追问确认：**实机确认过**（非推断）；范围是**所有 boss 都不播**、**整体画面冻结**、
**只有 boss 有问题**（普通小怪/弹幕同步正常）。

**这是产品侧真缺陷，且它推翻任何此前以「boss 表现通过」结案的结论。**

**首要嫌疑（本轮未坐实，交接下一会话）**：
`src/EtgMultiplayerBosses.cs` 的 `BeginClientBossIntro()`（约 `:548-573`）在客机侧执行：

```csharp
GameManager.IsBossIntro = true;                                  // :557
BraveTime.RegisterTimeScaleMultiplier(0f, gameObject);           // :562  <-- 时标压到 0
```

由 `EndClientBossIntro()`（约 `:575-601`）的 `BraveTime.ClearMultiplier(gameObject)` 解除。

**若 End 路径没跑到（早退 / 信号丢失 / 换房 / 退出），客机就永久冻结**——
这**同时解释**「画面卡住」和「不播动画」（时标 0 下动画不推进）。

**待查清单**（已派出只读扫描，本轮未取回结论）：
1. `BeginClientBossIntro()` / `EndClientBossIntro()` 的**全部调用点**及各自条件。
2. 是否存在 **Begin 跑了而 End 永不跑**的分支（早退、需等一个永不到来的包、换房、退出）。
3. 客机的 boss 入场**开始/结束信号是否成对必达**（对应的网络消息/wire 类型）。
4. `BraveTime.ClearMultiplier` 语义（清全部还是清一条）。
5. 其他读 `GameManager.IsBossIntro` 的客机侧点：
   `EtgMultiplayerSharing.cs:29`、`EtgMultiplayerHud.cs:163`、`EtgMultiplayerFoyerGate.cs:134`、
   `EtgMultiplayerBossDeathView.cs:111`。

**已排除的一种误读**：这是**产品**缺陷，不是夹具缺陷。夹具是单机探针，本来就照不到客机画面——
所以本轮 4 张 boss 票判「退回修正」**不代表**这条已修，两者是不同层的问题。

---

## 四、boss 测试的新要求（用户 2026-10-18 提出，尚未实施）

boss 表现类票的夹具需要：**① 角色走起来；② 角色攻击；③ 血量由 1000 改回 100。**

已查明的实施前提（下一轮不用重查）：

- 血量**不是全局常量**：`SetHealthMaximum(1000f)` 各驱动**各自硬编码**，全仓 93 处，
  `etgm-w7w16/tests/` 下 21 个文件。**没有共享夹具血量助手**——逐驱动改动，不是一个开关。
- 写入点形如 `BossIntroBulletKingInstance.cs:1116-1117`，
  证据 payload 里另有 `"fixtureHealth", 1000f` 键（同文件 `:1725`）要一起改。
- **走动/攻击属新增能力**：探针里目前只有 `WarpToPoint`，
  没有 `FakeInput` / `SimulateInput` / `ForceFire` 任何现成通路。
- 降血同样要覆盖**全部** `PlayerController`（历史教训：只改 `PrimaryPlayer`
  会让客机自己的合作角色保持真实血量），要逐帧重扫 `AllPlayers`。
- 死亡路径仍须由**真实伤害**触发，不许调 `Die()` 或伪造终态。

---

## 五、抬头

- 并发：本轮实机跑测**一次只跑一票**（#80 完了才跑 #82），远低于上限 10。
- 方法修正：本轮两次被独立复核抓到问题（#70 一条转写错误 + 一条推论被推翻），
  都已发**更正评论**而非悄悄改口。凡是够不到的边界一律记**未定**。
- 未被穷尽的：#82 复核与「客机冻结」扫描在收尾时**仍在跑**，结论未取回——
  这是下一会话的第一件事，不要让它们被当成已完成。
