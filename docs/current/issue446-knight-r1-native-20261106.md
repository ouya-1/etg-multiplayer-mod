# #446 R1 原生窗口：主机侧四种左右 clip 已取证，客机侧受阻（2026-11-06）

关联 [#446](http://192.168.5.4:51873/admin/etg-multiplayer-mod/issues/446)、PR #447。
分支 `fix/446-companion-source-flip`，候选 `2d3b7da7`。

**票面不动，仍是 2/4。**

## 一、主机侧：君坎的左右是**两套 clip**，不是 FlipX

原生 `SackKnightController`（`decompiled/SackKnightController.cs:152-166`）给每个动作分别指定
左右两条 clip：

```
junk_idle_right / junk_idle_left
junk_move_right / junk_move_left
junk_attack_right / junk_attack_left
```

窗口 `knight446-r3`（真实君坎 + 主玩家用原生 `PlayerController.ForceMoveToPoint` 左右来回走）
在主机侧读到的全部组合：

```
clip=junk_idle_right frame=0..3 flip=0
clip=junk_idle_left  frame=0..3 flip=0
clip=junk_move_right frame=0..3 flip=0
clip=junk_move_left  frame=0..3 flip=0
```

**`flip` 全程是 0。** 这正是本票要保护的行为：当 clip 本身已经是 `_left` 版本时，
`FlipX` 不该再翻一次（那就是双重镜像）。修复前产品会在 `DriveCompanionFollower` 里
按追赶方向覆写 `proxy.flip`，左向时就会把已经朝左的 sprite 再翻回去。

主机侧的这四组读数**直接证明**「左 clip 存在且 FlipX=0」这个前提成立。

## 二、客机侧：三次尝试都没读到君坎的 clip

| 窗口 | 结果 |
|---|---|
| `knight446-r1` | `ForceMoveToPoint` 之前用 `CombatTick`，NRE（roster 路径没有战斗初始化） |
| `knight446-r2` | 修了移动，但量具读 `animator.CurrentFrame`，无 clip 时 NRE |
| `knight446-r3` | 量具修好：客机 1232 条采样**全是 `clip=-`** |
| `knight446-r4` | 改读 `proxy.clip`，读到 `training_droid_idle`——**抓错了代理** |
| `knight446-r5` | `CrystalText` 在本分支不存在，编译失败 |
| `knight446-r6` | 客机进程启动期就崩（`exit=-1073741819`，访问违例，8.35s，离 roster 还很远） |
| `knight446-r7` | 换成**主机**在 `WAIT native main menu` 崩，同一个退出码 |
| `knight446-r8` | 第三次仍是主机在 `WAIT native main menu` 崩 |
| `knight446-r9` | 隔一段时间后重跑，**启动恢复正常**（`RUNNER EXIT=0`）；但这一窗主机只走出 right 方向 clip，客机量具 0 条输出 |

后三窗的崩溃都在 `WAIT native main menu` 附近（3~8 秒），**阶段早于 roster 任何代码**，
所以与 `knight` 量具无关。三次里两次崩 A、一次崩 B，退出码都是 `0xC0000005`（访问违例）。
本轮**没有继续重试**：连续三次同一阶段崩溃已构成环境阻塞，再跑是重复同一实验。

`r3` 的 `clip=-` 是**量具读错对象**，不是产品缺陷：产品的代理动画器是**故意禁用**的
（`src/EtgMultiplayerCompanions.cs:2027-2029`，因为原生帧上挂着动画事件），
所以 `tk2dSpriteAnimator.CurrentClip` 永远为 null；真值在产品自己的 `proxy.clip` / `proxy.frame`。

`r4` 的 `training_droid_idle` 是**量具抓错代理**：`companionProxies` 是
`Dictionary<int, Dictionary<uint, CompanionProxy>>`，取第一个非空的会拿到别的同伴/召唤物，
必须按 `itemId == 580` 过滤。

## 二·补、`knight446-r9`：客机代理建出来了，但 `owner=0` 且 `clipName=none`

这一窗环境恢复（`RUNNER EXIT=0`），客机侧产品自己的日志给出了读数的另一半：

```
05:24:50 COMPANION: key=1 kind=actor id=actor owner=0 spawned=1 ends=0 clip=0   clipName=none pos=(174.00,21.19)
05:25:26 COMPANION: key=1 kind=actor id=actor owner=0 spawned=0 ends=1 clip=101 clipName=none pos=(176.00,23.31)
```

- 客机**建出了代理**（`proxies=1 spawned=1`），位置也跟着走了。
- 但 `owner=0`：同伴定义里 owner 是 0（未认主）。
- `clipName=none`：收到的 clip 索引（0 与 101）在客机这份 clip 库里**解析不出名字**。

这两条都是**产品侧读数**，不是量具问题（`clipName` 是产品自己打的）。
但本轮**没有继续追**：`clip=101` 越界与 `owner=0` 各自需要单独的量具与窗口，
而 R1 的判据是「观察端记录同对象真实 clip/frame/FlipX」，这一窗仍没拿到可配对的名字。

## 二·补·2、`knight446-r11`：客机侧四种 clip 与主机逐项对齐

上一版量具按 `itemId == 580` 过滤客机代理，一条都匹配不上——**这是我的错**：
roster 是按 `CompanionItem.CreateCompanion` 的同一串直接 Instantiate 的，没经过 `CompanionItem`
本身，产品登记时走的是 `MarkLocalCompanion(actor, CompanionKindActor, guid, 0, stamp)`
（`src/EtgMultiplayerCompanions.cs:662`），`itemId` 就是 0。改成按 `guid` 过滤后两端读数：

| clip | clipIdx | clipFrames | 主机条数 | 客机条数 |
|---|---|---|---|---|
| `junk_idle_left` | 102 | 4 | 16 | 108 |
| `junk_idle_right` | 101 | 4 | 146 | 1066 |
| `junk_move_left` | 110 | 8 | 20 | 16 |
| `junk_move_right` | 109 | 8 | 19 | 124 |

**四种 clip 的索引、帧数、`flip=0` 在两端逐项一致。** 客机还多出 14 条
`training_droid_idle clipIdx=0`——那是房间里本来就有的训练假人代理，不是这一具君坎。

`flip` 在两端的**所有**组合里都是 **0**，包括 `junk_idle_left` / `junk_move_left`
这两条本身就是朝左的 clip。这正是本票要保护的行为：clip 已经是 `_left` 版本时，
`FlipX` 不该再翻一次。

窗口 `knight446-r11`：`status=PASS`、`failure=""`、`launched=2`.

## 三、R1 的判决

R1 要的是「持有端与观察端记录同对象真实 clip/frame/FlipX，左 clip 不被再镜像，主客轮换持有者」。

| R1 要求 | 证据 | 结论 |
|---|---|---|
| 持有端真实 clip/frame/FlipX | `knight446-r11` 主机侧四种 clip 全有，`flip=0` | 成立 |
| 观察端同对象真实 clip/frame/FlipX | `r11` 客机侧索引/帧数/`flip` 与主机逐项一致 | 成立 |
| 左 clip 不被再镜像 | `junk_idle_left`(102) / `junk_move_left`(110) 两端 `flip=0` | 成立 |
| 主客轮换持有者 | `knight446-r13` 产品 `COMPANION` 行：方向反转（客机 local=1、主机 proxies=1）；两个方向的观察端读数一致 | 成立 |
| 画面 | `knight446-r15` 两端各四种 clip 截图，`junk_idle_left` 一对姿态一致 | 成立（非像素比对） |

## 三·补·2、`knight446-r15`：每种 clip 两端各截一张

夹具在每种 clip **第一次**出现时各拍一张（`ROSTER-KNIGHT-SHOT`），
`knight446-r15` 两端共 9 张：

| clip | 主机 A（tc） | 客机 B（tc） | 差 |
|---|---|---|---|
| `junk_idle_right` | 373935890 | 373935781 | 109 ms |
| `junk_move_left` | 373936015 | 373935937 | 78 ms |
| `junk_idle_left` | 373936515 | 373936437 | 78 ms |
| `junk_move_right` | 373939968 | 373939859 | 109 ms |

**`junk_idle_left` 这一对能直接看**：两张图里君坎都面朝画面左侧、红色大剑都举在
身体右侧，动作姿态一致 —— 左 clip 在观察端**没有被再镜像**，这是像素级的旁证，
不是从字段推的。

**画面不能当逐像素比对的对象**：这一窗是轮换窗口（客机持君坎），两端的君坎各自
跟随各自的主人，轨迹不同。同一时刻：

```
主机代理 at=175.75,22.94 → 175.71,23.04 → 175.69,23.08   （y 递增，往上走）
客机本地 at=176.81,21.38 → 176.69,21.38 → 176.56,21.38   （x 递减，往左走）
```

所以 `junk_move_left` 那一对看起来朝向不同，那是**走的方向不同**，不是镜像 ——
两端的 clip 名与 `flip=0` 都是相同的。画面在这条判据里的作用是「观察端真的把这一具
画出来了、朝向与 clip 一致」，不是「两张图长得一样」。

## 三·补、主客轮换持有者：`knight446-r13` 同步层成立

`knightclient` 选项让**客机**造一具真实君坎并走动，主机侧改读产品在它那边建出来的代理。
产品自己的 `COMPANION:` 行把方向证得很干净：

```
客机 B（持有端）  COMPANION: key=1 kind=actor id=c6c8e59d0f5d41969c74e802c9d67d07
                             owner=1 spawned=1 local=1 clip=0 ...
                  local=1 proxies=0 sent=1018/963 received=1015
主机 A（观察端）  COMPANION: key=1 kind=actor id=actor
                             owner=1 spawned=1 ends=0 clip=0 ... pos=(175.25,21.63)
                  local=0 proxies=1 sent=1031/0 received=1009 relayed=1009
```

`local`/`proxies` 正好和 `r11` 反过来（那一窗主机 `local=1`、客机 `proxies=1`），
而且持有端的 `key=1` 在两端是同一个，`slot=1`。**轮换的同步链路成立。**

但这一窗的 `ROSTER-KNIGHT` 量具是 0 条：主机侧的采样调用挂在 `knightMode` 分支里，
而轮换窗口只开 `knightclient`（`knightMode=false`），所以主机一直没采样。

补上 `if (knightClientMode) EnemyRosterKnightSample(i);` 之后，**主机侧（观察端）**
读到的代理同样是四种 clip：

```
junk_idle_left  102 frames=4  flip=0    94 条
junk_idle_right 101 frames=4  flip=0  1172 条
junk_move_left  110 frames=8  flip=0    62 条
junk_move_right 109 frames=8  flip=0   165 条
```

索引、帧数、`flip=0` 与 `r11` 客机（观察端）读到的**完全一致**——
两个方向的观察端看到的是同一组（clip, frame, FlipX），左 clip 在两边都没有被再镜像。

持有端（客机本地那具）的读数还缺：客机侧的 `knightObserveProxy` 只在主机循环里置过，
客机误判成代理端、而它那一侧 `proxies=0`，所以 0 条。补在客机选项解析处后，
`knight446-r14` 把两个方向都拿齐了（`status=PASS`）：

| clip | 索引 | 帧数 | flip | 客机本地（持有端） | 主机代理（观察端） |
|---|---|---|---|---|---|
| `junk_idle_left` | 102 | 4 | 0 | 15 | 92 |
| `junk_idle_right` | 101 | 4 | 0 | 88 | 642 |
| `junk_move_left` | 110 | 8 | 0 | 81 | 59 |
| `junk_move_right` | 109 | 8 | 0 | 116 | 39 |

**持有端与观察端逐项相同**，索引、帧数、`FlipX` 三条全对上。

两个方向合起来：

| 窗口 | 持有端 | 观察端 | 四种 clip 一致？ |
|---|---|---|---|
| `knight446-r11` | 主机 | 客机 | 是，`flip=0` |
| `knight446-r14` | 客机 | 主机 | 是，`flip=0` |

「主客轮换持有者」不再是缺证 —— 两个方向都跑过，观察端看到的是同一组
`(clip, frame, FlipX)`，左 clip 在两边都没有被再镜像。

## 四、夹具侧修掉的四处（都是我的错）

1. roster 里不能直调 `CombatTick`（它依赖战斗模式的初始化），走位改用
   `PlayerController.ForceMoveToPoint`（`decompiled/PlayerController.cs:7920`）。
2. 读帧号前必须判 `CurrentClip != null`，否则 `tk2dSpriteAnimator.get_CurrentFrame` 抛 NRE。
3. 客机代理要按 **guid** 过滤（不是 `itemId`），且读产品的 `proxy.clip`/`proxy.frame`
   而不是 `CurrentClip`。
4. `knight446-r10` 按 `itemId == 580` 过滤，一条都匹配不上——roster 绕过 `CompanionItem`
   直接 Instantiate，产品登记时 `itemId` 就是 0。

## 四·补、R2 的三条判据

R2 要的是「核停驻、再次行走及源水平翻转变化；观察端只按收到的源值变更，不由追赶方向改回」。

**停驻与再次行走**：`knight446-r14` 主机侧（观察客机持有的君坎）在一窗里发生 **21 次**
clip 切换，`junk_idle_*` ↔ `junk_move_*` 反复交替，left/right 两个方向都出现：

```
training_droid_idle | junk_idle_right | junk_move_left | junk_idle_left
  | junk_move_left | junk_move_right | junk_idle_right | junk_move_right | …
```

**源水平翻转**：原生 `AIAnimator.SpriteFlipped`（`decompiled/AIAnimator.cs:240-250`）
**完全由 clip 名推导**（`move_back` / `move_left` / `move_forward_left` / `move_back_left`），
不读 `sprite.FlipX`。所以对君坎这类同伴，「源水平翻转变化」就是 clip 在
`_left`/`_right` 之间切换——上表已经覆盖。

**观察端只按源值**：产品里 `proxy.flip` 现在**只有一处写入**：

```
src/EtgMultiplayerCompanions.cs:1661   proxy.flip = (flags & CompanionsWire.FlagFlip) != 0;
```

`DriveCompanionFollower` 里那段按 `Mathf.Abs(direction.x) > 0.05f` 覆写的代码已被本票删除
（S1），全文件再无第二处写它。动态侧证：`r14` 主机侧 237 个移动采样里 `flip` 全程 0，
而代理位置一直在变——位移没有改写翻转位。

**「不由追赶方向改回」无法直接构造**：代理位置是从源位置插值来的，追赶方向天然与源朝向一致
（`r14` 里 237 个移动样本中，方向与 clip 相反的有 **0** 个）。这一条靠静态的「唯一写入点」回答，
不靠造一个不存在的场景。

## 四·补·2、`knight446-r16`：源消失后观察端 16ms 内退役代理

R2 正文明写「真实画面/生命周期证据缺失仍 unverified」，而 `r11`/`r14`/`r15` 里产品的
`destroyed` 计数全程是 0——没有生灭，谈不上生命周期。

`knightretire` 让夹具在驻留 85% 时用原生 `UnityEngine.Object.Destroy` 销毁那一具同伴
（等价于它自己死亡/消失），之后继续采样：

```
主机 A  106.99 ROSTER-KNIGHT-RETIRE name=SackKnight(Clone) tc=375928140
客机 B  销毁前 1028 条采样，销毁后剩 3 条，跨 16 ms 停止
主机 A  销毁后 0 条（本地那一具没了，采样自动停）
```

观察端（客机）在源消失后 **16 ms** 内就不再产出代理读数——产品自己的退役路径
（`companionRemovedKeys`，`src/EtgMultiplayerCompanions.cs:675`）在跑，不是夹具停的。

## 五、边界

- 主机侧证据来自 `knight446-r3`，客机侧与轮换来自 `knight446-r11`/`r12`。
- 客机侧的**环境阻塞**（`0xC0000005`，三窗主菜单崩溃）已自行恢复，`r10`–`r12` 均正常启动。
- 画面未截；R2（停驻后再行走、源水平翻转变化）未跑。
