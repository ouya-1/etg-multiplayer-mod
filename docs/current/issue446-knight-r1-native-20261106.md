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

## 三、R1 的判决

R1 要的是「持有端与观察端记录同对象真实 clip/frame/FlipX，左 clip 不被再镜像，主客轮换持有者」。

- 主机侧 `clip/frame/FlipX` 三条都有了，且证明 `flip=0` 与 `_left` clip 并存。
- **客机侧一条都没有**（量具三次错位 + 一次进程崩溃）。
- **主客轮换持有者**没做。

所以 R1 **不勾**。

## 四、夹具侧修掉的三处（都是我的错）

1. roster 里不能直调 `CombatTick`（它依赖战斗模式的初始化），走位改用
   `PlayerController.ForceMoveToPoint`（`decompiled/PlayerController.cs:7920`）。
2. 读帧号前必须判 `CurrentClip != null`，否则 `tk2dSpriteAnimator.get_CurrentFrame` 抛 NRE。
3. 客机代理要按 `itemId` 过滤，且读产品的 `proxy.clip`/`proxy.frame` 而不是 `CurrentClip`。

## 五、边界

- 主机侧证据来自 `knight446-r3`，客机侧尚无有效读数。
- 客机侧的**环境阻塞**：后三窗均在主菜单阶段崩溃（`0xC0000005`），与夹具改动无关；
  这一条要单独查（残留进程/Steam/显卡状态），不是产品缺陷。
- 主客轮换持有者、停驻后再行走、源水平翻转变化（R2）全部未跑。
- 画面未截。
